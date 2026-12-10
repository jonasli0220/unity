using System;
using System.IO;
using System.Linq;
using Dragon.UI.TalentTree;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Dragon.UI.TalentTree.Editor
{
    internal static class TalentTreeExample
    {
        [Serializable] private sealed class ExportSummary
        {
            public int version;
            public Vector2 contentSize;
            public Vector2 contentCenter;
            public ExportNodeSummary[] nodes;
            public ExportEdgeSummary[] edges;
            public string linePrefabPath;
            public string startBackgroundAssetPath;
        }

        [Serializable] private sealed class ExportNodeSummary
        {
            public int id;
            public string type;
            public Vector2 position;
            public float size;
            public Vector2 startBackgroundSize;
            public int[] prerequisiteIds;
        }

        [Serializable] private sealed class ExportEdgeSummary
        {
            public int fromId;
            public int toId;
        }

        private const string PathToDefinition = "Assets/Content/UI/Editor/TalentTree/Definitions/ExampleTalentTree.asset";
        private const string PathToLayout = "Assets/Content/UI/Editor/TalentTree/Layouts/ExampleTalentTreeLayout.asset";
        private const string PathToPrefab = "Assets/Content/UI/Prefab/talent_tree/ExampleTalentTree.prefab";
        private const string PathToJson = "Assets/Content/UI/Prefab/talent_tree/ExampleTalentTree.json";
        private const string StressName = "__TalentTreeStress";
        private const string GraphCheckName = "__TalentTreeGraphEditCheck";

        [MenuItem("Tools/UI/Talent Tree/Create Example Tree", false, 2331)]
        public static void CreateExample()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Content/UI/Editor/TalentTree/Definitions"))
                AssetDatabase.CreateFolder("Assets/Content/UI/Editor/TalentTree", "Definitions");
            if (!AssetDatabase.IsValidFolder("Assets/Content/UI/Editor/TalentTree/Layouts"))
                AssetDatabase.CreateFolder("Assets/Content/UI/Editor/TalentTree", "Layouts");
            if (AssetDatabase.LoadAssetAtPath<TalentTreeDefinition>(PathToDefinition) != null)
            {
                RebuildExample();
                return;
            }

            var definition = ScriptableObject.CreateInstance<TalentTreeDefinition>();
            var layout = ScriptableObject.CreateInstance<TalentTreeLayout>();
            layout.definition = definition;
            layout.guideMode = TalentTreeGuideMode.Horizontal1080;
            AddNode(definition, layout, 1, TalentNodeType.Core, Vector2.zero);
            for (int sector = 0; sector < 6; sector++)
            {
                float y = (sector - 2.5f) * 120f;
                AddNode(definition, layout, sector + 2, TalentNodeType.Core,
                    new Vector2(330f + sector * 180f, y));
                AddNode(definition, layout, sector + 8, TalentNodeType.Small,
                    new Vector2(900f + sector * 180f, y));
            }
            AddNode(definition, layout, 14, TalentNodeType.Small, new Vector2(2000f, 0f));
            for (int sector = 0; sector < 6; sector++)
            {
                AddEdge(definition, 1, sector + 2);
                AddEdge(definition, sector + 2, sector + 8);
            }
            AddEdge(definition, 8, 14);
            AddEdge(definition, 9, 14);
            var errors = TalentTreeValidator.Validate(definition, layout);
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
            AssetDatabase.CreateAsset(definition, PathToDefinition);
            AssetDatabase.CreateAsset(layout, PathToLayout);
            AssetDatabase.SaveAssets();
            RebuildExample();
        }

        [MenuItem("Tools/UI/Talent Tree/Rebuild Example Prefab", false, 2334)]
        public static void RebuildExample()
        {
            var definition = AssetDatabase.LoadAssetAtPath<TalentTreeDefinition>(PathToDefinition);
            if (definition == null) throw new InvalidOperationException("Create Example Tree first.");
            var layout = TalentTreeLayoutUtility.Find(definition) ?? TalentTreeLayoutUtility.Create(definition);
            if (!TalentTreeExporter.Export(definition, layout, out string message)) throw new InvalidOperationException(message);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PathToPrefab);
            var json = JsonUtility.FromJson<ExportSummary>(File.ReadAllText(Path.GetFullPath(PathToJson)));
            if (prefab == null || json == null || json.nodes == null || json.edges == null ||
                json.nodes.Length != 14 || json.edges.Length != 14)
                throw new InvalidOperationException("Example prefab or JSON graph is incomplete.");
            var merge = json.nodes.First(node => node.id == 14);
            if (!merge.prerequisiteIds.SequenceEqual(new[] { 8, 9 }))
                throw new InvalidOperationException("Merge-node AND prerequisites were exported incorrectly.");
            if (json.nodes.Any(node => Mathf.Abs(node.size -
                (node.type == nameof(TalentNodeType.Core) ? layout.coreNodeSize : layout.smallNodeSize)) > 0.01f))
                throw new InvalidOperationException("Exported node sizes differ from the authoring layout.");
            var bounds = TalentTreeBoundsUtility.CalculateHorizontal(definition, layout);
            if (Vector2.Distance(merge.position, layout.FindNode("example-14").position) > 0.01f)
                throw new InvalidOperationException("Example layout position was not merged into the prefab.");
            var content = prefab.transform.Find("Content") as RectTransform;
            if (content == null || Vector2.Distance(content.sizeDelta, bounds.Size) > 0.01f ||
                Vector2.Distance(json.contentSize, bounds.Size) > 0.01f ||
                json.contentCenter != Vector2.zero || content.anchoredPosition != Vector2.zero ||
                content.pivot != new Vector2(0.5f, 0.5f))
                throw new InvalidOperationException("Example prefab did not keep the authored origin centered.");
            AssertPatchSafe(prefab, json);
            Debug.Log("Talent Tree example validated: 14 nodes, 14 straight edges. " + message);
        }

        [MenuItem("Tools/UI/Talent Tree/Run Validation Checks", false, 2332)]
        public static void RunValidationChecks()
        {
            var source = AssetDatabase.LoadAssetAtPath<TalentTreeDefinition>(PathToDefinition);
            if (source == null) throw new InvalidOperationException("Create Example Tree first.");
            var sourceLayout = TalentTreeLayoutUtility.Find(source) ?? TalentTreeLayoutUtility.Create(source);
            var layout = UnityEngine.Object.Instantiate(sourceLayout);
            try
            {
            // Old six-sector examples can extend above 1080; normalize a disposable copy for the checks.
            foreach (var node in layout.nodes) node.position.y *= 0.25f;
            if (TalentTreeValidator.Validate(source, layout).Count != 0) throw new InvalidOperationException("Valid horizontal example was rejected.");

            var translated = UnityEngine.Object.Instantiate(layout);
            try
            {
                Vector2 offset = new Vector2(10000f, -20000f);
                var originalBounds = TalentTreeBoundsUtility.Calculate(source, layout);
                foreach (var node in translated.nodes) node.position += offset;
                if (!TalentTreeValidator.Validate(source, translated).Any(error => error.Contains("横向画布高度")))
                    throw new InvalidOperationException("Vertically translated nodes were not rejected by the 1080 canvas.");
                var translatedBounds = TalentTreeBoundsUtility.Calculate(source, translated);
                if (Vector2.Distance(translatedBounds.Center, originalBounds.Center + offset) > 0.05f ||
                    Vector2.Distance(translatedBounds.Size, originalBounds.Size) > 0.05f)
                    throw new InvalidOperationException("Automatic content crop depends on the old board origin.");
            }
            finally { UnityEngine.Object.DestroyImmediate(translated); }

            var duplicate = UnityEngine.Object.Instantiate(source);
            try
            {
                duplicate.nodes[1].id = duplicate.nodes[0].id;
                if (!TalentTreeValidator.Validate(duplicate).Any(error => error.Contains("重复节点 ID")))
                    throw new InvalidOperationException("Duplicate ID was not rejected.");
            }
            finally { UnityEngine.Object.DestroyImmediate(duplicate); }

            var cycle = UnityEngine.Object.Instantiate(source);
            try
            {
                var from = cycle.nodes.Find(node => node.id == 14);
                var to = cycle.nodes.Find(node => node.id == 1);
                cycle.edges.Add(new TalentTreeAuthorEdge { fromKey = from.key, toKey = to.key });
                if (!TalentTreeValidator.Validate(cycle).Any(error => error.Contains("存在环")))
                    throw new InvalidOperationException("Cycle was not rejected.");
            }
            finally { UnityEngine.Object.DestroyImmediate(cycle); }

            var incomplete = UnityEngine.Object.Instantiate(layout);
            try
            {
                incomplete.nodes.RemoveAt(0);
                if (!TalentTreeValidator.Validate(source, incomplete).Any(error => error.Contains("缺少 1 个节点位置")))
                    throw new InvalidOperationException("Missing UI layout was not rejected.");
                string before = File.ReadAllText(Path.GetFullPath(PathToJson));
                if (TalentTreeExporter.Export(source, incomplete, out _))
                    throw new InvalidOperationException("Incomplete UI layout was exported.");
                if (File.ReadAllText(Path.GetFullPath(PathToJson)) != before)
                    throw new InvalidOperationException("Failed export changed the generated JSON.");
            }
            finally { UnityEngine.Object.DestroyImmediate(incomplete); }
            Debug.Log("Talent Tree validation checks passed: 1080 canvas, unbounded X coordinates, translation-invariant geometry, duplicate ID, directed cycle, missing UI layout, unchanged output after failed export.");
            }
            finally { UnityEngine.Object.DestroyImmediate(layout); }
        }

        [MenuItem("Tools/UI/Talent Tree/Run 1000 Node Stress Check", false, 2333)]
        public static void RunStressCheck()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Content/UI/Editor/TalentTree/Definitions"))
                AssetDatabase.CreateFolder("Assets/Content/UI/Editor/TalentTree", "Definitions");
            if (!AssetDatabase.IsValidFolder("Assets/Content/UI/Editor/TalentTree/Layouts"))
                AssetDatabase.CreateFolder("Assets/Content/UI/Editor/TalentTree", "Layouts");
            string definitionPath = "Assets/Content/UI/Editor/TalentTree/Definitions/" + StressName + ".asset";
            string layoutPath = "Assets/Content/UI/Editor/TalentTree/Layouts/" + StressName + "Layout.asset";
            string prefabPath = "Assets/Content/UI/Prefab/talent_tree/" + StressName + ".prefab";
            string jsonPath = "Assets/Content/UI/Prefab/talent_tree/" + StressName + ".json";
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(definitionPath) != null ||
                AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(layoutPath) != null ||
                AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(prefabPath) != null ||
                File.Exists(Path.GetFullPath(jsonPath)))
                throw new InvalidOperationException("Stress-check paths already exist; remove them manually after inspection.");

            var definition = ScriptableObject.CreateInstance<TalentTreeDefinition>();
            var layout = ScriptableObject.CreateInstance<TalentTreeLayout>();
            layout.definition = definition;
            layout.guideMode = TalentTreeGuideMode.Horizontal1080;
            for (int id = 1; id <= 1000; id++)
            {
                float y = Mathf.Sin(id * 2.39996323f) * 250f;
                AddNode(definition, layout, id, id % 50 == 0 ? TalentNodeType.Core : TalentNodeType.Small,
                    new Vector2(id * 10f, y));
                if (id > 1) AddEdge(definition, id - 1, id);
            }
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                AssetDatabase.CreateAsset(definition, definitionPath);
                AssetDatabase.CreateAsset(layout, layoutPath);
                if (!TalentTreeExporter.Export(definition, layout, out string message)) throw new InvalidOperationException(message);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                var json = JsonUtility.FromJson<ExportSummary>(File.ReadAllText(Path.GetFullPath(jsonPath)));
                if (prefab == null || json == null || json.nodes.Length != 1000 || json.edges.Length != 999 ||
                    json.version != TalentTreeExporter.ExportVersion)
                    throw new InvalidOperationException("Stress-check prefab or JSON graph is incomplete.");
                AssertPatchSafe(prefab, json);
                timer.Stop();
                Debug.Log("Talent Tree 1000-node stress check passed: 1000 JSON nodes, 999 JSON edges, " + timer.ElapsedMilliseconds + " ms.");
            }
            finally
            {
                AssetDatabase.DeleteAsset(prefabPath);
                AssetDatabase.DeleteAsset(jsonPath);
                AssetDatabase.DeleteAsset(layoutPath);
                AssetDatabase.DeleteAsset(definitionPath);
                AssetDatabase.Refresh();
            }
        }

        [MenuItem("Tools/UI/Talent Tree/Run Graph Edit Checks", false, 2335)]
        public static void RunGraphEditChecks()
        {
            string definitionPath = "Assets/Content/UI/Editor/TalentTree/Definitions/" + GraphCheckName + ".asset";
            string layoutPath = "Assets/Content/UI/Editor/TalentTree/Layouts/" + GraphCheckName + "Layout.asset";
            string prefabPath = "Assets/Content/UI/Prefab/talent_tree/" + GraphCheckName + ".prefab";
            string jsonPath = "Assets/Content/UI/Prefab/talent_tree/" + GraphCheckName + ".json";
            string resultPath = "Library/Dragon/TalentTree/GraphEditCheck.result";
            foreach (string path in new[] { definitionPath, layoutPath, prefabPath, jsonPath })
                if (File.Exists(Path.GetFullPath(path)))
                    throw new InvalidOperationException("临时测试路径已存在，请先检查：" + path);
            if (File.Exists(resultPath)) File.Delete(resultPath);
            var definition = ScriptableObject.CreateInstance<TalentTreeDefinition>();
            var layout = ScriptableObject.CreateInstance<TalentTreeLayout>();
            layout.definition = definition;
            bool definitionSaved = false;
            bool layoutSaved = false;
            try
            {
                AddNode(definition, layout, 1, TalentNodeType.Small, new Vector2(0f, 0f));
                AddNode(definition, layout, 2, TalentNodeType.Small, new Vector2(300f, 100f));
                AddNode(definition, layout, 3, TalentNodeType.Core, new Vector2(600f, 0f));
                AddNode(definition, layout, 4, TalentNodeType.Small, new Vector2(0f, 400f));
                AddNode(definition, layout, 5, TalentNodeType.Small, new Vector2(650f, 350f));
                AddEdge(definition, 1, 2);
                AddEdge(definition, 4, 2);
                AddEdge(definition, 2, 3);
                AddEdge(definition, 2, 5);
                AddEdge(definition, 1, 3); // Existing shortcut must not be duplicated on deletion.
                var original = definition.edges[0];
                Vector2 start = layout.FindNode(original.fromKey).position;
                Vector2 end = layout.FindNode(original.toKey).position;
                var inserted = TalentTreeGraphEdit.InsertNode(definition, layout, 0, TalentNodeType.Small);
                if (definition.edges.Count != 6 || definition.edges[0].toKey != inserted.key ||
                    definition.edges[1].fromKey != inserted.key || definition.edges[1].toKey != "example-2")
                    throw new InvalidOperationException("插入节点后的有向连线不正确。");
                if (Vector2.Distance(layout.FindNode(inserted.key).position, (start + end) * 0.5f) > 0.01f)
                    throw new InvalidOperationException("插入节点没有对齐直线中点。");
                if (TalentTreeValidator.Validate(definition, layout).Count != 0)
                    throw new InvalidOperationException("插入节点后的图无效。");
                TalentTreeGraphEdit.DeleteNodes(definition, layout, new System.Collections.Generic.HashSet<string>
                    { inserted.key, "example-2" });
                string[] pairs = { "example-1>example-3", "example-1>example-5",
                    "example-4>example-3", "example-4>example-5" };
                foreach (string pair in pairs)
                    if (!definition.edges.Any(edge => edge.fromKey + ">" + edge.toKey == pair))
                        throw new InvalidOperationException("删除节点后缺少前后补连：" + pair);
                if (definition.edges.Count != 4 ||
                    layout.nodes.Any(node => node.key == inserted.key || node.key == "example-2") ||
                    TalentTreeValidator.Validate(definition, layout).Count != 0)
                    throw new InvalidOperationException("批量删除后存在重复或遗留数据。");
                layout.guideMode = TalentTreeGuideMode.Horizontal1080;
                if (TalentTreeValidator.Validate(definition, layout).Count != 0)
                    throw new InvalidOperationException("横向 1080 画布错误地拒绝了合法布局。");
                var boundaryNode = layout.FindNode("example-4");
                Vector2 originalBoundaryPosition = boundaryNode.position;
                boundaryNode.position = new Vector2(originalBoundaryPosition.x, 480f);
                if (TalentTreeValidator.Validate(definition, layout).Count != 0)
                    throw new InvalidOperationException("安全区之外、画布之内的节点不应被拦截。");
                boundaryNode.position = new Vector2(originalBoundaryPosition.x, 600f);
                if (!TalentTreeValidator.Validate(definition, layout).Any(error => error.Contains("横向画布高度")))
                    throw new InvalidOperationException("横向画布没有拦截上下越界的节点。");
                boundaryNode.position = originalBoundaryPosition;
                var startBackground = layout.FindNode("example-1");
                startBackground.showStartBackground = TalentTreeStartBackground.LoadSprite() != null;

                AssetDatabase.CreateAsset(definition, definitionPath);
                definitionSaved = true;
                AssetDatabase.CreateAsset(layout, layoutPath);
                layoutSaved = true;
                if (!TalentTreeExporter.Export(definition, layout, out string message))
                    throw new InvalidOperationException(message);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                var json = JsonUtility.FromJson<ExportSummary>(File.ReadAllText(Path.GetFullPath(jsonPath)));
                if (prefab == null || json == null || json.nodes.Length != 4 || json.edges.Length != 4 ||
                    json.contentSize.x < 256f ||
                    Mathf.Abs(json.contentSize.y - TalentTreeHorizontalCanvas.Height) > 0.01f ||
                    json.contentCenter != Vector2.zero)
                    throw new InvalidOperationException("临时树导出的 Prefab 或 JSON 数据不正确。");
                AssertPatchSafe(prefab, json);
                var exportedStart = json.nodes.First(node => node.id == 1);
                if ((exportedStart.startBackgroundSize != Vector2.zero) != startBackground.showStartBackground)
                    throw new InvalidOperationException("起点背景勾选状态没有写入 JSON。");
                foreach (var node in json.nodes)
                {
                    Vector2 authored = layout.FindNode("example-" + node.id).position;
                    if (Vector2.Distance(node.position, authored) > 0.01f)
                        throw new InvalidOperationException("JSON 节点坐标与编辑器不一致：" + node.id);
                }
                if (json.version != TalentTreeExporter.ExportVersion ||
                    json.contentCenter != Vector2.zero || json.nodes == null ||
                    json.nodes.Any(node => Vector2.Distance(node.position, layout.FindNode("example-" + node.id).position) > 0.01f))
                    throw new InvalidOperationException("临时树 JSON 画布数据不正确。");
                string beforeOutOfBounds = File.ReadAllText(Path.GetFullPath(jsonPath));
                boundaryNode.position = new Vector2(originalBoundaryPosition.x, 600f);
                if (TalentTreeExporter.Export(definition, layout, out _) ||
                    File.ReadAllText(Path.GetFullPath(jsonPath)) != beforeOutOfBounds)
                    throw new InvalidOperationException("越界导出修改了已有 JSON。");
                boundaryNode.position = originalBoundaryPosition;
                var nodeToMove = layout.FindNode("example-" + json.edges[0].fromId);
                nodeToMove.position += new Vector2(41f, -17f);
                startBackground.showStartBackground = false;
                if (!TalentTreeExporter.Export(definition, layout, out string updatedMessage))
                    throw new InvalidOperationException(updatedMessage);
                var updated = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                var updatedJson = JsonUtility.FromJson<ExportSummary>(File.ReadAllText(Path.GetFullPath(jsonPath)));
                if (updatedJson.nodes.First(item => item.id == json.edges[0].fromId).position != nodeToMove.position)
                    throw new InvalidOperationException("移动后的节点坐标没有写入 JSON。");
                AssertPatchSafe(updated, updatedJson);
                if (updatedJson.nodes.Any(node => node.startBackgroundSize != Vector2.zero))
                    throw new InvalidOperationException("取消勾选后仍导出了起点背景。");
                Directory.CreateDirectory(Path.GetDirectoryName(resultPath));
                File.WriteAllText(resultPath, "PASS: straight edge edits, endpoint IDs, node positions and centered prefab bounds");
                Debug.Log("Talent Tree graph edit checks passed. " + message);
            }
            finally
            {
                foreach (string path in new[] { prefabPath, jsonPath, layoutPath, definitionPath })
                    if (File.Exists(Path.GetFullPath(path))) AssetDatabase.DeleteAsset(path);
                if (!layoutSaved) UnityEngine.Object.DestroyImmediate(layout);
                if (!definitionSaved) UnityEngine.Object.DestroyImmediate(definition);
            }
        }

        private static void AssertPatchSafe(GameObject prefab, ExportSummary json)
        {
            if (prefab == null || json == null || json.version != TalentTreeExporter.ExportVersion ||
                json.linePrefabPath != TalentTreeExporter.LinePrefabPath)
                throw new InvalidOperationException("缺少直线 Prefab 导出数据。");
            var backgrounds = prefab.transform.Find("Content/StartBackgrounds");
            var marked = json.nodes.Where(node => node.startBackgroundSize != Vector2.zero).ToArray();
            int backgroundTransforms = marked.Length > 0 ? marked.Length + 1 : 0;
            if (marked.Length > 0 ? json.startBackgroundAssetPath != TalentTreeStartBackground.AssetPath :
                !string.IsNullOrEmpty(json.startBackgroundAssetPath))
                throw new InvalidOperationException("JSON 起点背景图片路径不正确。");
            if (prefab.GetComponentsInChildren<MonoBehaviour>(true).Any(component => !(component is Image)) ||
                prefab.GetComponentsInChildren<RectTransform>(true).Length != 4 + backgroundTransforms ||
                (marked.Length == 0 ? backgrounds != null : backgrounds == null || backgrounds.GetSiblingIndex() != 0))
                throw new InvalidOperationException("Prefab 画布、挂点或背景层结构不正确。");
            foreach (var node in marked)
            {
                var rect = backgrounds.Find("StartBackground " + node.id) as RectTransform;
                var image = rect != null ? rect.GetComponent<Image>() : null;
                if (image == null || image.sprite == null || image.raycastTarget || rect.anchoredPosition != node.position ||
                    rect.sizeDelta != node.startBackgroundSize || node.startBackgroundSize != image.sprite.rect.size ||
                    AssetDatabase.GetAssetPath(image.sprite) != TalentTreeStartBackground.AssetPath)
                    throw new InvalidOperationException("起点背景图片的资源、位置或尺寸不正确。");
            }
            var nodeLayer = prefab.transform.Find("Content/Nodes");
            var edgeLayer = prefab.transform.Find("Content/Edges");
            if (nodeLayer == null || edgeLayer == null || nodeLayer.childCount != 0 || edgeLayer.childCount != 0)
                throw new InvalidOperationException("Prefab 缺少空的节点或连线层。");
            var ids = json.nodes.Select(node => node.id).ToHashSet();
            if (json.edges.Any(edge => !ids.Contains(edge.fromId) || !ids.Contains(edge.toId)))
                throw new InvalidOperationException("JSON 连线找不到对应端点。");
        }

        private static void AddNode(TalentTreeDefinition definition, TalentTreeLayout layout, int id, TalentNodeType type, Vector2 position)
        {
            string key = "example-" + id;
            definition.nodes.Add(new TalentTreeAuthorNode { key = key, id = id, type = type });
            layout.nodes.Add(new TalentTreeNodeLayout { key = key, position = position });
        }

        private static void AddEdge(TalentTreeDefinition definition, int fromId, int toId)
        {
            var from = definition.nodes.Find(node => node.id == fromId);
            var to = definition.nodes.Find(node => node.id == toId);
            definition.edges.Add(new TalentTreeAuthorEdge { fromKey = from.key, toKey = to.key });
        }
    }
}
