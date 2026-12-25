"""Index Unity text prefabs locally. Only reads the source tree, never runs Unity."""
import argparse
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import sqlite3
import sys

DOC = re.compile(r"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n(\w+):\r?$", re.M)
FIELD = re.compile(r"^  ([\w]+):[ \t]*([^\r\n]*)", re.M)
EXTERNAL = re.compile(r"\{fileID: (-?\d+), guid: ([a-fA-F0-9]{32}), type: \d+\}")
FID = re.compile(r"\{fileID: (-?\d+)")
GUID = re.compile(rb"^guid:\s*([a-fA-F0-9]{32})\b", re.M)
OVERRIDE = re.compile(
    r"^    - target: \{fileID: (-?\d+), guid: ([a-f0-9A-F]{32}), type: \d+\}\r?\n"
    r"      propertyPath: ([^\r\n]*)\r?\n      value: ([^\r\n]*)", re.M)
ASSET_EXT = {".prefab", ".controller", ".anim", ".overridecontroller"}
SCHEMA = """
CREATE TABLE asset(path TEXT PRIMARY KEY, guid TEXT, kind TEXT);
CREATE TABLE prefab(path TEXT PRIMARY KEY, guid TEXT, bytes INTEGER, sha256 TEXT, docs INTEGER,
    nodes INTEGER, instances INTEGER, stripped INTEGER);
CREATE TABLE node(prefab TEXT, id TEXT, name TEXT, path TEXT, active INTEGER, tag TEXT,
    transform_id TEXT, parent_transform TEXT, sibling INTEGER, anchor_min TEXT,
    anchor_max TEXT, position TEXT, size TEXT, pivot TEXT, scale TEXT, PRIMARY KEY(prefab,id));
CREATE TABLE component(prefab TEXT,id TEXT,node_id TEXT,type TEXT,script_guid TEXT,
    enabled INTEGER, fields TEXT);
CREATE TABLE instance(prefab TEXT,id TEXT,source_guid TEXT,parent_transform TEXT);
CREATE TABLE override_value(prefab TEXT,instance_id TEXT,target_id TEXT,target_guid TEXT,
    property TEXT,value TEXT);
CREATE TABLE stripped(prefab TEXT,id TEXT,instance_id TEXT,source_guid TEXT,source_id TEXT,type TEXT);
CREATE TABLE reference(asset TEXT,object_id TEXT,target_guid TEXT,target_id TEXT,uses INTEGER);
CREATE TABLE binding(asset TEXT,path TEXT,uses INTEGER);
CREATE TABLE issue(asset TEXT,reason TEXT);
"""
INDEXES = """
CREATE INDEX asset_guid ON asset(guid);
CREATE INDEX component_type ON component(type,prefab);
CREATE INDEX component_node ON component(prefab,node_id);
CREATE INDEX node_path ON node(prefab,path);
CREATE INDEX instance_source ON instance(source_guid);
CREATE INDEX instance_parent ON instance(prefab,id);
CREATE INDEX reference_target ON reference(target_guid);
CREATE INDEX reference_asset ON reference(asset);
CREATE INDEX override_instance ON override_value(prefab,instance_id);
CREATE INDEX stripped_object ON stripped(prefab,id);
"""
SKIP_FIELDS = {"m_ObjectHideFlags","m_GameObject","m_CorrespondingSourceObject",
               "m_PrefabInstance","m_PrefabAsset","m_Script","m_EditorClassIdentifier",
               "m_Enabled","m_Name","m_material","m_text","m_Text"}


def walk(root):
    for base, folders, files in os.walk(root, onerror=raise_error):
        folders[:] = sorted(d for d in folders if d not in {".git", ".svn", ".hg"})
        for f in sorted(files):
            yield Path(base) / f


def raise_error(error):
    raise error


def read_meta(p):
    with p.open("rb") as f:
        match = GUID.search(f.read(2048))
    return match[1].decode().lower() if match else None


def scalar(s):
    if len(s) > 1 and s[0] == s[-1] == '"':
        try:
            return json.loads(s)
        except ValueError:
            return s
    if len(s) > 1 and s[0] == s[-1] == "'":
        return s[1:-1].replace("''", "'")
    return s


def file_id(s):
    m = FID.match(s or "")
    return m[1] if m else None


def link(s):
    m = EXTERNAL.match(s or "")
    return (m[2].lower(), m[1]) if m else (None, None)


def store(con, data):
    for table, rows in data.items():
        if rows:
            marks = ",".join("?" for _ in rows[0])
            con.executemany(f"INSERT INTO {table} VALUES ({marks})", rows)


def read_prefab(con, file, path, guid, scripts):
    raw = file.read_bytes()
    digest = sha256(raw).hexdigest()
    text = raw.decode("utf-8-sig")
    docs = list(DOC.finditer(text))
    rows = defaultdict(list)
    names, transforms, owners = {}, {}, {}
    if not docs or len(docs) != text.count("--- !u!"):
        rows["issue"].append((path, "Check document headers or binary serialization"))
    if not guid:
        rows["issue"].append((path, "Prefab has no indexed GUID"))
    for i, m in enumerate(docs):
        _, oid, stub, kind = m.groups()
        body = text[m.end():docs[i+1].start() if i+1 < len(docs) else len(text)]
        fields = dict(FIELD.findall(body))
        refs = Counter(EXTERNAL.findall(body))
        rows["reference"].extend((path,oid,g.lower(),fid,n) for (fid,g),n in refs.items())
        if stub:
            g, source = link(fields.get("m_CorrespondingSourceObject"))
            rows["stripped"].append((path,oid,file_id(fields.get("m_PrefabInstance")),g,source,kind))
        elif kind == "GameObject":
            names[oid] = (scalar(fields.get("m_Name","")),fields.get("m_IsActive"),fields.get("m_TagString"))
        elif kind == "PrefabInstance":
            source = link(fields.get("m_SourcePrefab"))[0]
            parent = re.search(r"^    m_TransformParent: \{fileID: (-?\d+)", body, re.M)
            rows["instance"].append((path,oid,source,parent[1] if parent else None))
            rows["override_value"].extend((path,oid,t,g.lower(),prop,scalar(v))
                                           for t,g,prop,v in OVERRIDE.findall(body))
            if not source:
                rows["issue"].append((path, "Unresolved instance source " + oid))
        else:
            owner = file_id(fields.get("m_GameObject"))
            if kind in ("Transform","RectTransform"):
                transforms[oid] = (owner,fields)
                owners[owner] = oid
            script = link(fields.get("m_Script"))[0]
            if kind == "MonoBehaviour":
                kind = scripts.get(script, "MonoBehaviour")
            attrs = {k:scalar(v) for k,v in fields.items()
                     if k not in SKIP_FIELDS and v and len(v) < 300}
            rows["component"].append((path,oid,owner,kind,script,fields.get("m_Enabled"),
                                      json.dumps(attrs,ensure_ascii=False,separators=(",",":"))))
    for nid, (name, active, tag) in names.items():
        tid = owners.get(nid)
        tf = transforms.get(tid, (None,{}))[1]
        parent = current = file_id(tf.get("m_Father"))
        segments, seen = [name], set()
        while current and current != "0":
            if current not in transforms or current in seen:
                segments.append("@" + current)
                break
            seen.add(current)
            obj, ancestor = transforms[current]
            segments.append(names.get(obj,("@"+obj,))[0])
            current = file_id(ancestor.get("m_Father"))
        rows["node"].append((path,nid,name,"/".join(reversed(segments)),active,tag,tid,parent,
                             *(tf.get("m_"+k) for k in ("RootOrder","AnchorMin","AnchorMax",
                                                       "AnchoredPosition","SizeDelta","Pivot","LocalScale"))))
    rows["prefab"].append((path,guid,len(raw),digest,len(docs),len(names),len(rows["instance"]),
                            len(rows["stripped"])))
    store(con,rows)

def read_animation(con, file, path):
    text = file.read_bytes().decode("utf-8-sig")
    if not text.startswith("%YAML"):
        con.execute("INSERT INTO issue VALUES (?,?)", (path,"No text animation header"))
        return
    refs = Counter(EXTERNAL.findall(text))
    paths = Counter(scalar(p) for p in re.findall(r"^ +path: ([^\r\n]*)", text, re.M))
    store(con, {"reference":[(path,None,g.lower(),f,n) for (f,g),n in refs.items()],
                "binding":[(path,p,n) for p,n in paths.items()]})


def scan(project, root, dest):
    if not (project/"Assets").is_dir() or not root.is_dir() or not root.is_relative_to(project/"Assets"):
        raise ValueError("Source must be a directory in the project's Assets folder")
    if dest.is_relative_to(project) or dest.exists():
        raise ValueError("Choose a new output file outside the Unity project")
    files = list(walk(root))
    inputs = [f for f in files if f.suffix.lower() in ASSET_EXT]
    metas = {p for p in files if p.suffix.lower()==".meta"}
    for base in ("Assets","Packages","Library/PackageCache"):
        if (project/base).is_dir():
            metas.update(p for p in walk(project/base) if p.name.lower().endswith(".cs.meta"))
    dest.parent.mkdir(parents=True,exist_ok=True)
    with dest.open("xb"):
        pass
    con = sqlite3.connect(dest)
    try:
        con.execute("PRAGMA cache_size=-96000")
        con.executescript(SCHEMA)
        print(f"{len(inputs)} serialized assets, {len(metas)} metadata files", flush=True)
        assets = {}
        with ThreadPoolExecutor(max_workers=8) as pool:
            ordered = sorted(metas)
            for p, guid in zip(ordered,pool.map(read_meta,ordered)):
                a = p.with_suffix("").relative_to(project).as_posix()
                assets[a] = guid
        scripts = {g:Path(a).stem for a,g in assets.items() if g and a.lower().endswith(".cs")}
        con.executemany("INSERT INTO asset VALUES (?,?,?)",
                        ((path,g,Path(path).suffix.lower()) for path,g in assets.items()))
        con.commit()
        for index,f in enumerate(inputs,1):
            path = f.relative_to(project).as_posix()
            if f.suffix.lower()==".prefab":
                read_prefab(con,f,path,assets.get(path),scripts)
            else:
                read_animation(con,f,path)
            if index % 300 == 0:
                con.commit()
                print(f"{index}/{len(inputs)}",flush=True)
        con.commit()
        con.executescript(INDEXES)
        for table in ("prefab","node","component","instance","issue"):
            print(table,con.execute("SELECT count(*) FROM "+table).fetchone()[0])
        if con.execute("PRAGMA quick_check").fetchone()[0] != "ok":
            raise RuntimeError("SQLite integrity check failed")
        if con.execute("SELECT 1 FROM issue LIMIT 1").fetchone():
            print("Review issue table before interpreting totals",file=sys.stderr)
    finally:
        con.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project",type=Path,help="Unity project directory")
    parser.add_argument("source",type=Path,help="Directory under Assets to inventory")
    parser.add_argument("output",type=Path,help="New SQLite file outside project")
    args = parser.parse_args()
    scan(args.project.resolve(),args.source.resolve(),args.output.resolve())
