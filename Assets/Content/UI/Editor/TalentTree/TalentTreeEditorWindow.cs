using System;
using System.Collections.Generic;
using System.IO;
using Dragon.UI.TalentTree;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace Dragon.UI.TalentTree.Editor
{
    public sealed class TalentTreeEditorWindow : EditorWindow
    {
        [Serializable] private sealed class ExportSource { public string sourceGuid; }
        private const float ToolbarHeight = 78f;
        private const float LeftWidth = 230f;
        private const float RightWidth = 280f;
        private const float MinZoom = 0.001f;
        private const float MaxZoom = 2.5f;
        private const float MinEdgeScreenWidth = 2f;
        private const float AlignmentGridCellWidth = 164f;
        private const float AlignmentGridCellHeight = 122f;
        private const float MinGridSpacingOnScreen = 24f;
        private const float GridSnapRadiusOnScreen = 10f;
        private const int DefinitionPickerId = 0x54414C54;
        private static readonly string[] GuideModeLabels = { "六片区", "横向 1080" };
        private static string LastDefinitionGuidKey => "Dragon.TalentTree.LastDefinitionGuid." + Application.dataPath;
        private TalentTreeDefinition definition;
        private TalentTreeLayout layout;
        private string selectedNodeKey;
        private readonly HashSet<string> selectedNodeKeys = new HashSet<string>();
        private readonly Dictionary<string, Vector2> nodeDragStartPositions = new Dictionary<string, Vector2>();
        private readonly HashSet<string> marqueeBaseSelection = new HashSet<string>();
        private int selectedEdge = -1;
        private string pendingSourceKey;
        private Vector2 pan;
        private float zoom = 1f;
        private Vector2 lastMouse;
        private Vector2 rightDown;
        private Vector2 nodeDragStartBoard;
        private Vector2 marqueeStart;
        private Vector2 marqueeCurrent;
        private bool marqueeActive;
        private bool marqueeAdditive;
        private bool rightPanning;
        private string draggedNodeKey;
        private bool nodeSnapped;
        private int dragUndoGroup = -1;
        private string layoutPalettePressKey;
        private Vector2 layoutPalettePressPosition;
        private string status = "新建天赋树，或打开已保存的天赋树";
        private readonly Dictionary<Sprite, Texture> iconCache = new Dictionary<Sprite, Texture>();
        private readonly Dictionary<string, TalentTreeAuthorNode> nodeLookup = new Dictionary<string, TalentTreeAuthorNode>();
        private readonly Dictionary<string, TalentTreeNodeLayout> nodeLayoutLookup = new Dictionary<string, TalentTreeNodeLayout>();

        [MenuItem("Tools/UI/Talent Tree/Open", false, 2330)]
        public static void Open()
        {
            var window = GetWindow<TalentTreeEditorWindow>("Talent Tree");
            window.minSize = new Vector2(1120f, 600f);
            window.Show();
            if (!window.LoadSelectedAsset() && window.definition == null) window.RestoreLastDefinition();
            window.Focus();
        }

        [OnOpenAsset(0)]
        private static bool OnOpenTalentTreeAsset(int instanceId, int line)
        {
            var asset = EditorUtility.InstanceIDToObject(instanceId);
            if (!(asset is TalentTreeDefinition) && !(asset is TalentTreeLayout)) return false;
            OpenAsset(asset);
            return true;
        }

        public static void OpenAsset(UnityEngine.Object asset)
        {
            var window = GetWindow<TalentTreeEditorWindow>("Talent Tree");
            window.minSize = new Vector2(1120f, 600f);
            if (asset is TalentTreeDefinition selected) window.ShowDefinition(selected);
            else if (asset is TalentTreeLayout selectedLayout) window.ShowLayout(selectedLayout);
            window.Show();
            window.Focus();
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
            if (LoadSelectedAsset()) return;
            if (definition == null) RestoreLastDefinition();
            else
            {
                if (layout == null) layout = TalentTreeLayoutUtility.Find(definition);
                RestoreViewport();
            }
        }

        private void OnSelectionChange()
        {
            if (LoadSelectedAsset()) Repaint();
        }

        private bool LoadSelectedAsset()
        {
            if (Selection.activeObject is TalentTreeDefinition selected &&
                (selected != definition || layout == null))
            {
                ShowDefinition(selected);
                return true;
            }
            if (Selection.activeObject is TalentTreeLayout selectedLayout &&
                (selectedLayout != layout || definition != selectedLayout.definition))
            {
                ShowLayout(selectedLayout);
                return true;
            }
            if (Selection.activeObject is GameObject selectedPrefab &&
                !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(selectedPrefab)))
            {
                string prefabPath = AssetDatabase.GetAssetPath(selectedPrefab);
                string jsonPath = Path.ChangeExtension(prefabPath, ".json").Replace('\\', '/');
                string guid = null;
                var legacy = selectedPrefab.GetComponent<TalentTreeData>();
                if (legacy != null) guid = legacy.SourceGuid;
                else if (File.Exists(Path.GetFullPath(jsonPath)))
                {
                    try { guid = JsonUtility.FromJson<ExportSource>(File.ReadAllText(Path.GetFullPath(jsonPath)))?.sourceGuid; }
                    catch (Exception) { /* An unrelated or invalid JSON is not a source link. */ }
                }
                if (!string.IsNullOrEmpty(guid))
                {
                    string sourcePath = AssetDatabase.GUIDToAssetPath(guid);
                    var source = AssetDatabase.LoadAssetAtPath<TalentTreeDefinition>(sourcePath);
                    if (source != null && source != definition) { ShowDefinition(source); return true; }
                }
            }
            return false;
        }

        private void ShowDefinition(TalentTreeDefinition selected)
        {
            SaveViewport();
            definition = selected;
            layout = TalentTreeLayoutUtility.Find(selected);
            string layoutError = null;
            if (selected != null && layout == null && selected.nodes != null && selected.edges != null &&
                selected.nodes.Count == 0 && selected.edges.Count == 0 &&
                !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(selected)))
            {
                try { layout = TalentTreeLayoutUtility.Create(selected); }
                catch (Exception exception) { layoutError = exception.Message; }
            }
            ClearSelection();
            iconCache.Clear();
            if (selected != null)
            {
                string path = AssetDatabase.GetAssetPath(selected);
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (!string.IsNullOrEmpty(guid)) EditorPrefs.SetString(LastDefinitionGuidKey, guid);
            }
            status = selected == null ? "新建天赋树，或打开已保存的天赋树" :
                layoutError != null ? "创建表现配置失败：" + layoutError :
                layout == null ? "已打开 " + selected.name + "，请创建表现配置" : "已打开 " + selected.name;
            RestoreViewport();
            Repaint();
        }

        private void ShowLayout(TalentTreeLayout selected)
        {
            if (selected == null || selected.definition == null)
            {
                status = "这份表现配置没有关联天赋树逻辑文件";
                Repaint();
                return;
            }
            ShowDefinition(selected.definition);
            layout = selected;
            Repaint();
        }

        private void RestoreLastDefinition()
        {
            string guid = EditorPrefs.GetString(LastDefinitionGuidKey, string.Empty);
            if (string.IsNullOrEmpty(guid)) return;
            var saved = AssetDatabase.LoadAssetAtPath<TalentTreeDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (saved != null) ShowDefinition(saved);
            else EditorPrefs.DeleteKey(LastDefinitionGuidKey);
        }

        private void OnDisable()
        {
            SaveViewport();
            FinishNodeDrag();
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        private static string ViewportKey(TalentTreeDefinition source)
        {
            if (source == null) return null;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source));
            return string.IsNullOrEmpty(guid) ? null :
                "Dragon.TalentTree.ViewCenter." + Application.dataPath + "." + guid;
        }

        private void SaveViewport()
        {
            string key = ViewportKey(definition);
            if (key == null || zoom <= 0f || float.IsNaN(zoom) || float.IsInfinity(zoom)) return;
            Vector2 center = new Vector2(-pan.x / zoom, pan.y / zoom);
            if (float.IsNaN(center.x) || float.IsInfinity(center.x) ||
                float.IsNaN(center.y) || float.IsInfinity(center.y)) return;
            EditorPrefs.SetFloat(key + ".x", center.x);
            EditorPrefs.SetFloat(key + ".y", center.y);
        }

        private void RestoreViewport()
        {
            zoom = 1f;
            Vector2 center = Vector2.zero;
            string key = ViewportKey(definition);
            if (key != null && EditorPrefs.HasKey(key + ".x") && EditorPrefs.HasKey(key + ".y"))
            {
                center = new Vector2(EditorPrefs.GetFloat(key + ".x"), EditorPrefs.GetFloat(key + ".y"));
                if (float.IsNaN(center.x) || float.IsInfinity(center.x) ||
                    float.IsNaN(center.y) || float.IsInfinity(center.y)) center = Vector2.zero;
            }
            else if (definition != null && definition.nodes != null && definition.nodes.Count > 0)
            {
                try { center = TalentTreeBoundsUtility.Calculate(definition, layout).Center; }
                catch (InvalidOperationException) { /* A damaged tree can still open at the origin. */ }
            }
            if (float.IsNaN(center.x) || float.IsInfinity(center.x) ||
                float.IsNaN(center.y) || float.IsInfinity(center.y)) center = Vector2.zero;
            pan = new Vector2(-center.x, center.y);
        }
        private void OnUndoRedo()
        {
            if (definition != null && (layout == null || layout.definition != definition))
                layout = TalentTreeLayoutUtility.Find(definition);
            RebuildLookups();
            selectedNodeKeys.RemoveWhere(key => FindNodeFast(key) == null);
            if (definition == null || selectedEdge >= definition.edges.Count) selectedEdge = -1;
            UpdatePrimarySelection();
            Repaint();
        }

        private static int BeginUndoGroup(string name)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(name);
            return group;
        }

        private static void EndUndoGroup(int group)
        {
            Undo.FlushUndoRecordObjects();
            Undo.CollapseUndoOperations(group);
        }

        private void StartDragUndo(string name)
        {
            if (dragUndoGroup >= 0) return;
            dragUndoGroup = BeginUndoGroup(name);
            Undo.RegisterCompleteObjectUndo(layout, name);
        }

        private void FinishNodeDrag()
        {
            if (dragUndoGroup >= 0) EndUndoGroup(dragUndoGroup);
            dragUndoGroup = -1;
            draggedNodeKey = null;
            nodeSnapped = false;
            nodeDragStartPositions.Clear();
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.ExecuteCommand &&
                Event.current.commandName == "ObjectSelectorClosed" &&
                EditorGUIUtility.GetObjectPickerControlID() == DefinitionPickerId)
            {
                var picked = EditorGUIUtility.GetObjectPickerObject() as TalentTreeDefinition;
                if (picked != null) ShowDefinition(picked);
                Event.current.Use();
            }
            RebuildLookups();
            DrawToolbar();
            float height = position.height - ToolbarHeight;
            Rect left = new Rect(0, ToolbarHeight, LeftWidth, height);
            Rect right = new Rect(position.width - RightWidth, ToolbarHeight, RightWidth, height);
            Rect canvas = new Rect(left.xMax, ToolbarHeight, Mathf.Max(0, right.xMin - left.xMax), height);
            DrawLeft(left);
            DrawRight(right);
            if (definition != null)
            {
                HandleKeys();
                HandleCanvas(canvas);
                DrawCanvas(canvas);
            }
            else EditorGUI.DrawRect(canvas, new Color(0.1f, 0.12f, 0.15f));
        }

        private void RebuildLookups()
        {
            nodeLookup.Clear();
            nodeLayoutLookup.Clear();
            if (definition != null && definition.nodes != null)
                foreach (var node in definition.nodes)
                    if (node != null && !string.IsNullOrEmpty(node.key)) nodeLookup[node.key] = node;
            if (layout == null || layout.definition != definition) return;
            if (layout.nodes != null)
                foreach (var visual in layout.nodes)
                    if (visual != null && !string.IsNullOrEmpty(visual.key)) nodeLayoutLookup[visual.key] = visual;
        }

        private TalentTreeAuthorNode FindNodeFast(string key) =>
            key != null && nodeLookup.TryGetValue(key, out var node) ? node : null;

        private TalentTreeNodeLayout FindNodeLayoutFast(string key) =>
            key != null && nodeLayoutLookup.TryGetValue(key, out var visual) ? visual : null;

        private void DrawToolbar()
        {
            using (new GUILayout.VerticalScope(EditorStyles.toolbar, GUILayout.Height(ToolbarHeight)))
            {
                using (new GUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("新建天赋树", EditorStyles.toolbarButton, GUILayout.Width(82))) CreateDefinition();
                    if (GUILayout.Button("打开已有", EditorStyles.toolbarButton, GUILayout.Width(70)))
                        EditorGUIUtility.ShowObjectPicker<TalentTreeDefinition>(definition, false, string.Empty, DefinitionPickerId);
                    GUILayout.Label("逻辑数据", EditorStyles.miniLabel, GUILayout.Width(48));
                    var next = (TalentTreeDefinition)EditorGUILayout.ObjectField(definition, typeof(TalentTreeDefinition), false, GUILayout.Width(205));
                    if (next != definition)
                    {
                        ShowDefinition(next);
                    }
                    GUILayout.Label("表现数据", EditorStyles.miniLabel, GUILayout.Width(48));
                    var nextLayout = (TalentTreeLayout)EditorGUILayout.ObjectField(layout, typeof(TalentTreeLayout), false, GUILayout.Width(205));
                    if (nextLayout != layout)
                    {
                        if (nextLayout != null) ShowLayout(nextLayout);
                        else { layout = null; ClearSelection(); FitContent(); }
                    }
                    using (new EditorGUI.DisabledScope(definition == null))
                    {
                        if (layout == null)
                        {
                            if (GUILayout.Button("创建表现配置", EditorStyles.toolbarButton, GUILayout.Width(96))) CreateLayout();
                        }
                        else if (HasMissingLayoutEntries() &&
                                 GUILayout.Button(new GUIContent("补齐节点位置", "补上缺失的节点位置记录"),
                                     EditorStyles.toolbarButton, GUILayout.Width(110))) SyncLayout();
                    }
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(status, EditorStyles.miniLabel, GUILayout.MaxWidth(240));
                }
                using (new GUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(definition == null))
                    {
                        if (GUILayout.Button("保存", EditorStyles.toolbarButton, GUILayout.Width(55)))
                        {
                            SaveViewport();
                            AssetDatabase.SaveAssets();
                        }
                        if (GUILayout.Button("检查", EditorStyles.toolbarButton, GUILayout.Width(55))) ShowValidation();
                        if (GUILayout.Button("生成 Prefab + JSON", EditorStyles.toolbarButton, GUILayout.Width(140))) Export();
                        if (GUILayout.Button("适应内容", EditorStyles.toolbarButton, GUILayout.Width(75))) FitContent();
                    }
                    if (layout != null)
                    {
                        GUILayout.Space(12f);
                        GUILayout.Label("辅助线", EditorStyles.miniLabel, GUILayout.Width(42f));
                        var nextGuide = (TalentTreeGuideMode)EditorGUILayout.Popup((int)layout.guideMode,
                            GuideModeLabels, EditorStyles.toolbarPopup, GUILayout.Width(100f));
                        if (nextGuide != layout.guideMode)
                        {
                            int group = BeginUndoGroup("切换天赋树辅助线");
                            Undo.RecordObject(layout, "切换天赋树辅助线");
                            layout.guideMode = nextGuide;
                            EditorUtility.SetDirty(layout);
                            EndUndoGroup(group);
                            status = nextGuide == TalentTreeGuideMode.Horizontal1080
                                ? "横向画布：高 1080，上下安全区各留 120" : "六片区辅助线";
                            Repaint();
                        }
                    }
                    GUILayout.FlexibleSpace();
                }
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label("对齐网格", EditorStyles.miniLabel, GUILayout.Width(60f));
                    using (new EditorGUI.DisabledScope(layout == null))
                    {
                        EditorGUI.BeginChangeCheck();
                        bool nextVisible = GUILayout.Toggle(layout != null && layout.showAlignmentGrid,
                            "显示", EditorStyles.toolbarButton, GUILayout.Width(46f));
                        GUILayout.Label("比例", EditorStyles.miniLabel, GUILayout.Width(28f));
                        float nextScale = EditorGUILayout.Slider(
                            layout != null ? layout.alignmentGridScale : 1f, 0.1f, 4f,
                            GUILayout.Width(160f));
                        GUILayout.Label("透明度", EditorStyles.miniLabel, GUILayout.Width(46f));
                        float nextOpacity = EditorGUILayout.Slider(
                            layout != null ? layout.alignmentGridOpacity : 0.8f, 0f, 1f,
                            GUILayout.Width(135f));
                        GUILayout.Label("偏移", EditorStyles.miniLabel, GUILayout.Width(28f));
                        Vector2 nextOffset = EditorGUILayout.Vector2Field(GUIContent.none,
                            layout != null ? layout.alignmentGridOffset : Vector2.zero,
                            GUILayout.Width(170f));
                        if (EditorGUI.EndChangeCheck() && layout != null &&
                            IsFinite(nextScale) && IsFinite(nextOpacity) &&
                            IsFinite(nextOffset.x) && IsFinite(nextOffset.y))
                        {
                            int group = BeginUndoGroup("调整天赋树对齐网格");
                            Undo.RecordObject(layout, "调整天赋树对齐网格");
                            layout.showAlignmentGrid = nextVisible;
                            layout.alignmentGridScale = Mathf.Clamp(nextScale, 0.1f, 4f);
                            layout.alignmentGridOpacity = Mathf.Clamp01(nextOpacity);
                            layout.alignmentGridOffset = nextOffset;
                            EditorUtility.SetDirty(layout);
                            EndUndoGroup(group);
                            Repaint();
                        }
                    }
                    GUILayout.FlexibleSpace();
                }
            }
        }

        private void DrawLeft(Rect rect)
        {
            EditorGUI.DrawRect(rect, new Color(0.17f, 0.18f, 0.21f));
            GUILayout.BeginArea(new Rect(rect.x + 10, rect.y + 10, rect.width - 20, rect.height - 20));
            GUILayout.Label("添加节点", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(definition == null))
            {
                if (GUILayout.Button("新增小节点", GUILayout.Height(36))) AddNode(TalentNodeType.Small);
                if (GUILayout.Button("新增核心节点", GUILayout.Height(36))) AddNode(TalentNodeType.Core);
            }
            if (layout == null)
                GUILayout.Label("创建表现配置后即可摆放节点和编辑图标。", EditorStyles.wordWrappedMiniLabel);
            else if (definition != null)
            {
                int shown = 0;
                foreach (var node in definition.nodes)
                {
                    if (FindNodeLayoutFast(node.key) != null) continue;
                    if (shown++ == 0) GUILayout.Label("待摆放节点（拖入画布）", EditorStyles.miniBoldLabel);
                    if (shown <= 6) DrawUnplacedNode(node);
                }
                if (shown > 6) GUILayout.Label("还有 " + (shown - 6) + " 个，点击上方同步按钮。", EditorStyles.wordWrappedMiniLabel);
            }
            GUILayout.Space(14);
            GUILayout.Label("画布操作", EditorStyles.boldLabel);
            GUILayout.Label("空白处框选；拖动选中节点整体移动", EditorStyles.wordWrappedMiniLabel);
            if (TryGetAlignmentGridCell(out _))
                GUILayout.Label("靠近交点自动吸附，按住 Alt 自由拖动", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("右键节点连接；Delete 删除节点或连线", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("Shift 框选追加；Shift/Ctrl 点击增减节点", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("右键拖动 / 中键拖动：平移", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("滚轮：缩放", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Label("Esc：取消连线", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Space(14);
            if (definition != null)
            {
                GUILayout.Label("节点 " + definition.nodes.Count + "    连线 " + definition.edges.Count, EditorStyles.miniBoldLabel);
                GUILayout.Label("六区仅作位置参考，不写入节点数据。", EditorStyles.wordWrappedMiniLabel);
            }
            GUILayout.EndArea();
        }

        private void DrawUnplacedNode(TalentTreeAuthorNode node)
        {
            Rect row = GUILayoutUtility.GetRect(190f, 28f, GUILayout.ExpandWidth(true));
            GUI.Box(row, "ID " + node.id + "  ·  " + (node.type == TalentNodeType.Core ? "核心" : "小节点"));
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
            {
                layoutPalettePressKey = node.key;
                layoutPalettePressPosition = e.mousePosition;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && layoutPalettePressKey == node.key &&
                     (e.mousePosition - layoutPalettePressPosition).sqrMagnitude > 25f)
            {
                DragAndDrop.PrepareStartDrag();
                DragAndDrop.SetGenericData("DragonTalentLayoutNodeKey", node.key);
                DragAndDrop.StartDrag("摆放节点 " + node.id);
                layoutPalettePressKey = null;
                e.Use();
            }
            else if (e.type == EventType.MouseUp && e.button == 0 && layoutPalettePressKey == node.key)
            {
                PlaceNodeLayout(node.key, TalentTreeLayoutUtility.SuggestPosition(node.id));
                layoutPalettePressKey = null;
                e.Use();
            }
        }

        private void DrawRight(Rect rect)
        {
            EditorGUI.DrawRect(rect, new Color(0.17f, 0.18f, 0.21f));
            GUILayout.BeginArea(new Rect(rect.x + 10, rect.y + 10, rect.width - 20, rect.height - 20));
            if (definition == null) { GUILayout.Label("请先创建配置", EditorStyles.boldLabel); GUILayout.EndArea(); return; }
            if (selectedNodeKeys.Count > 1) { DrawMultiNodeInspector(); GUILayout.EndArea(); return; }
            var node = selectedNodeKeys.Count == 1 ? FindNodeFast(selectedNodeKey) : null;
            if (node != null) DrawNodeInspector(node);
            else if (selectedEdge >= 0 && selectedEdge < definition.edges.Count) DrawEdgeInspector(definition.edges[selectedEdge]);
            else DrawTreeInspector();
            GUILayout.EndArea();
        }

        private void DrawNodeInspector(TalentTreeAuthorNode node)
        {
            GUILayout.Label("节点属性", EditorStyles.boldLabel);
            GUILayout.Label("配表 ID：" + node.id, EditorStyles.miniLabel);
            int id = EditorGUILayout.IntField("配表 ID", node.id);
            var type = (TalentNodeType)EditorGUILayout.EnumPopup("类型", node.type);
            if (id != node.id || type != node.type)
            {
                int group = BeginUndoGroup("编辑天赋节点逻辑");
                Undo.RecordObject(definition, "编辑天赋节点逻辑");
                node.id = id;
                node.type = type;
                EditorUtility.SetDirty(definition);
                EndUndoGroup(group);
                Repaint();
            }
            int previousCount = 0;
            foreach (var edge in definition.edges) if (edge.toKey == node.key) previousCount++;
            GUILayout.Label("直接前置：" + previousCount + " 个（全部满足）", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Space(8);
            var visual = layout != null ? layout.FindNode(node.key) : null;
            if (visual == null)
            {
                EditorGUILayout.HelpBox("这个节点还没有位置记录。可直接拖动摆放；若有多处缺失，点击“补齐节点位置”。", MessageType.Info);
            }
            else
            {
                var icon = (Sprite)EditorGUILayout.ObjectField("图标", visual.icon, typeof(Sprite), false);
                Vector2 location = EditorGUILayout.Vector2Field("画布位置", visual.position);
                bool showStartBackground = EditorGUILayout.ToggleLeft("显示起点背景图片", visual.showStartBackground);
                if (icon != visual.icon || location != visual.position || showStartBackground != visual.showStartBackground)
                {
                    int group = BeginUndoGroup("编辑天赋节点表现");
                    Undo.RecordObject(layout, "编辑天赋节点表现");
                    visual.icon = icon;
                    visual.position = location;
                    visual.showStartBackground = showStartBackground;
                    EditorUtility.SetDirty(layout);
                    EndUndoGroup(group);
                    Repaint();
                }
            }
            GUILayout.Space(8);
            if (GUILayout.Button("删除节点")) DeleteSelection();
        }

        private void DrawMultiNodeInspector()
        {
            GUILayout.Label("已选中 " + selectedNodeKeys.Count + " 个节点", EditorStyles.boldLabel);
            GUILayout.Label("拖动任一选中节点可整体移动，连线会跟随节点更新。", EditorStyles.wordWrappedMiniLabel);
            GUILayout.Space(8);
            if (GUILayout.Button("删除选中节点")) DeleteSelection();
        }

        private void DrawEdgeInspector(TalentTreeAuthorEdge edge)
        {
            GUILayout.Label("连线属性", EditorStyles.boldLabel);
            var from = definition.FindNode(edge.fromKey);
            var to = definition.FindNode(edge.toKey);
            GUILayout.Label((from != null ? from.id.ToString() : "?") + " → " + (to != null ? to.id.ToString() : "?"));
            GUILayout.Space(8);
            if (GUILayout.Button("删除连线")) DeleteSelection();
        }

        private void DrawTreeInspector()
        {
            GUILayout.Label("天赋树概览", EditorStyles.boldLabel);
            GUILayout.Label("节点 " + definition.nodes.Count + "，前置连线 " + definition.edges.Count, EditorStyles.wordWrappedMiniLabel);
            if (layout == null)
            {
                EditorGUILayout.HelpBox("请先创建 UI 表现配置。旧树的坐标和图标会在创建时迁移。", MessageType.Info);
                return;
            }
            GUILayout.Label("画布样式", EditorStyles.boldLabel);
            float smallSize = EditorGUILayout.FloatField("小节点尺寸", layout.smallNodeSize);
            float coreSize = EditorGUILayout.FloatField("核心节点尺寸", layout.coreNodeSize);
            float lineWidth = EditorGUILayout.FloatField("预览线宽", layout.lineWidth);
            Color lineColor = EditorGUILayout.ColorField("预览线色", layout.lineColor);
            Color smallColor = EditorGUILayout.ColorField("小节点底色", layout.smallFillColor);
            Color coreColor = EditorGUILayout.ColorField("核心节点底色", layout.coreFillColor);
            Color rimColor = EditorGUILayout.ColorField("节点边框", layout.nodeRimColor);
            Sprite smallFrame = (Sprite)EditorGUILayout.ObjectField("小节点外框", layout.smallFrame, typeof(Sprite), false);
            Sprite coreFrame = (Sprite)EditorGUILayout.ObjectField("核心节点外框", layout.coreFrame, typeof(Sprite), false);
            if (smallSize != layout.smallNodeSize || coreSize != layout.coreNodeSize ||
                lineWidth != layout.lineWidth || lineColor != layout.lineColor ||
                smallColor != layout.smallFillColor ||
                coreColor != layout.coreFillColor || rimColor != layout.nodeRimColor || smallFrame != layout.smallFrame || coreFrame != layout.coreFrame)
            {
                int group = BeginUndoGroup("编辑天赋树表现样式");
                Undo.RecordObject(layout, "编辑天赋树表现样式");
                layout.smallNodeSize = Mathf.Max(24f, smallSize);
                layout.coreNodeSize = Mathf.Max(32f, coreSize);
                layout.lineWidth = Mathf.Max(1f, lineWidth);
                layout.lineColor = lineColor;
                layout.smallFillColor = smallColor;
                layout.coreFillColor = coreColor;
                layout.nodeRimColor = rimColor;
                layout.smallFrame = smallFrame;
                layout.coreFrame = coreFrame;
                EditorUtility.SetDirty(layout);
                EndUndoGroup(group);
            }
        }

        private void DrawCanvas(Rect rect)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.BeginGroup(rect);
            var local = new Rect(0, 0, rect.width, rect.height);
            EditorGUI.DrawRect(local, new Color(0.075f, 0.09f, 0.12f));
            Handles.BeginGUI();
            if (layout != null && layout.guideMode == TalentTreeGuideMode.Horizontal1080)
                DrawHorizontalGuide(local);
            else
            {
                DrawAlignmentGrid(local);
                DrawSectors(local);
            }
            DrawStartBackgrounds(local);
            DrawEdges(local);
            DrawNodes(local);
            if (marqueeActive)
            {
                Rect marquee = GetMarqueeRect();
                Handles.DrawSolidRectangleWithOutline(marquee, new Color(0.3f, 0.6f, 1f, 0.14f), new Color(0.45f, 0.72f, 1f, 0.9f));
            }
            if (!string.IsNullOrEmpty(pendingSourceKey))
            {
                var source = FindNodeFast(pendingSourceKey);
                if (source != null)
                {
                    Handles.color = Color.yellow;
                    Handles.DrawDottedLine(BoardToCanvas(NodePosition(source), local), Event.current.mousePosition, 4f);
                }
            }
            Handles.EndGUI();
            GUI.EndGroup();
        }

        private bool TryGetAlignmentGridCell(out Vector2 cell)
        {
            cell = Vector2.zero;
            if (layout == null || !layout.showAlignmentGrid ||
                !IsFinite(layout.alignmentGridOpacity) || layout.alignmentGridOpacity <= 0f ||
                !IsFinite(layout.alignmentGridOffset.x) || !IsFinite(layout.alignmentGridOffset.y) ||
                !IsFinite(layout.alignmentGridScale) || !IsFinite(zoom) || zoom <= 0f) return false;

            // Use the same visible intersections for drawing and snapping at every overview level.
            float scale = Mathf.Clamp(layout.alignmentGridScale, 0.1f, 4f);
            while (AlignmentGridCellHeight * scale * zoom < MinGridSpacingOnScreen)
                scale *= 2f;
            cell = new Vector2(AlignmentGridCellWidth, AlignmentGridCellHeight) * scale;
            return true;
        }

        private bool TrySnapToGrid(Vector2 point, out Vector2 snapped)
        {
            snapped = point;
            if (!TryGetAlignmentGridCell(out var cell)) return false;

            // The diagonals also intersect at cell centers, never at a single-axis midpoint.
            Vector2 relative = point - layout.alignmentGridOffset;
            float x = relative.x / cell.x;
            float y = relative.y / cell.y;
            var corner = new Vector2(Mathf.Round(x) * cell.x, Mathf.Round(y) * cell.y);
            var center = new Vector2((Mathf.Floor(x) + 0.5f) * cell.x, (Mathf.Floor(y) + 0.5f) * cell.y);
            Vector2 nearest = (relative - corner).sqrMagnitude <= (relative - center).sqrMagnitude ? corner : center;
            float radius = Mathf.Min(GridSnapRadiusOnScreen / zoom, cell.y * 0.25f);
            if ((relative - nearest).sqrMagnitude > radius * radius) return false;

            snapped = layout.alignmentGridOffset + nearest;
            return true;
        }

        private void DrawAlignmentGrid(Rect canvas)
        {
            if (canvas.width <= 0f || canvas.height <= 0f || !TryGetAlignmentGridCell(out var cell)) return;
            Vector2 origin = BoardToCanvas(layout.alignmentGridOffset, canvas);
            if (!IsFinite(origin.x) || !IsFinite(origin.y)) return;

            float cellWidth = cell.x * zoom;
            float cellHeight = cell.y * zoom;
            float opacity = Mathf.Clamp01(layout.alignmentGridOpacity);
            float xPhase = (float)PositiveRemainder(origin.x, cellWidth);
            float yPhase = (float)PositiveRemainder(origin.y, cellHeight);

            using (new Handles.DrawingScope(new Color(0.59f, 0.75f, 0.9f, 0.19f * opacity)))
            {
                float slope = cellHeight / cellWidth;
                DrawGridDiagonals(canvas, xPhase, yPhase, cellHeight, slope);
                DrawGridDiagonals(canvas, xPhase, yPhase, cellHeight, -slope);

                Handles.color = new Color(0.59f, 0.75f, 0.9f, 0.28f * opacity);
                for (float x = xPhase; x < canvas.width; x += cellWidth)
                    Handles.DrawLine(new Vector3(x, 0f), new Vector3(x, canvas.height));

                Handles.color = new Color(0.59f, 0.75f, 0.9f, 0.45f * opacity);
                for (float y = yPhase; y < canvas.height; y += cellHeight)
                    Handles.DrawLine(new Vector3(0f, y), new Vector3(canvas.width, y));
            }
        }

        private static void DrawGridDiagonals(Rect canvas, float xPhase, float yPhase, float spacing, float slope)
        {
            // y = slope * x + intercept. Visit only intercepts that cross the viewport.
            float minIntercept = Mathf.Min(0f, -slope * canvas.width);
            float maxIntercept = canvas.height + Mathf.Max(0f, -slope * canvas.width);
            float originIntercept = yPhase - slope * xPhase;
            float first = minIntercept + (float)PositiveRemainder(originIntercept - minIntercept, spacing);
            for (float intercept = first; intercept <= maxIntercept; intercept += spacing)
            {
                float topX = -intercept / slope;
                float bottomX = (canvas.height - intercept) / slope;
                float startX = Mathf.Max(0f, Mathf.Min(topX, bottomX));
                float endX = Mathf.Min(canvas.width, Mathf.Max(topX, bottomX));
                if (endX <= startX) continue;

                Handles.DrawLine(
                    new Vector3(startX, Mathf.Clamp(slope * startX + intercept, 0f, canvas.height)),
                    new Vector3(endX, Mathf.Clamp(slope * endX + intercept, 0f, canvas.height)));
            }
        }

        private static double PositiveRemainder(double value, double spacing)
        {
            double remainder = value % spacing;
            return remainder < 0d ? remainder + spacing : remainder;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private void DrawSectors(Rect canvas)
        {
            Vector2 center = BoardToCanvas(Vector2.zero, canvas);
            float radius = (canvas.size.magnitude + Vector2.Distance(center, canvas.center)) * 2f;
            for (int sector = 0; sector < 6; sector++)
            {
                Handles.color = sector % 2 == 0 ? new Color(0.16f, 0.24f, 0.34f, 0.28f) : new Color(0.22f, 0.26f, 0.32f, 0.28f);
                var points = new Vector3[14];
                points[0] = center;
                for (int i = 0; i <= 12; i++)
                {
                    float angle = (sector * 60f + i * 5f) * Mathf.Deg2Rad;
                    points[i + 1] = center + new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * radius;
                }
                Handles.DrawAAConvexPolygon(points);
                Handles.color = new Color(0.58f, 0.55f, 0.44f, 0.35f);
                Handles.DrawLine(center, points[1]);
            }
        }

        private void DrawHorizontalGuide(Rect canvas)
        {
            float top = BoardToCanvas(new Vector2(0f, TalentTreeHorizontalCanvas.HalfHeight), canvas).y;
            float bottom = BoardToCanvas(new Vector2(0f, -TalentTreeHorizontalCanvas.HalfHeight), canvas).y;
            float safeTop = BoardToCanvas(new Vector2(0f, TalentTreeHorizontalCanvas.SafeHalfHeight), canvas).y;
            float safeBottom = BoardToCanvas(new Vector2(0f, -TalentTreeHorizontalCanvas.SafeHalfHeight), canvas).y;
            DrawGuideBand(canvas, top, bottom, new Color(0.13f, 0.18f, 0.24f, 0.55f));
            DrawGuideBand(canvas, safeTop, safeBottom, new Color(0.15f, 0.25f, 0.28f, 0.42f));
            DrawAlignmentGrid(canvas);
            DrawGuideLine(canvas, top, new Color(0.9f, 0.5f, 0.35f, 0.85f), "画布上边界 +540");
            DrawGuideLine(canvas, bottom, new Color(0.9f, 0.5f, 0.35f, 0.85f), "画布下边界 -540");
            DrawGuideLine(canvas, safeTop, new Color(0.55f, 0.85f, 0.72f, 0.85f), "安全区上边界 +420");
            DrawGuideLine(canvas, safeBottom, new Color(0.55f, 0.85f, 0.72f, 0.85f), "安全区下边界 -420");
        }

        private static void DrawGuideBand(Rect canvas, float top, float bottom, Color color)
        {
            float visibleTop = Mathf.Clamp(top, 0f, canvas.height);
            float visibleBottom = Mathf.Clamp(bottom, 0f, canvas.height);
            if (visibleBottom > visibleTop)
                EditorGUI.DrawRect(new Rect(0f, visibleTop, canvas.width, visibleBottom - visibleTop), color);
        }

        private static void DrawGuideLine(Rect canvas, float y, Color color, string label)
        {
            if (y < 0f || y > canvas.height) return;
            Handles.color = color;
            Handles.DrawLine(new Vector2(0f, y), new Vector2(canvas.width, y));
            GUI.Label(new Rect(8f, Mathf.Clamp(y - 18f, 0f, canvas.height - 18f), 160f, 18f),
                label, EditorStyles.whiteMiniLabel);
        }

        private void DrawStartBackgrounds(Rect canvas)
        {
            Sprite sprite = null;
            foreach (var node in definition.nodes)
            {
                if (FindNodeLayoutFast(node.key)?.showStartBackground != true) continue;
                if (sprite == null)
                {
                    sprite = TalentTreeStartBackground.LoadSprite();
                    if (sprite == null) return;
                }

                Vector2 size = sprite.rect.size * zoom;
                Vector2 center = BoardToCanvas(NodePosition(node), canvas);
                var rect = new Rect(center - size * 0.5f, size);
                if (rect.Overlaps(canvas))
                    GUI.DrawTexture(rect, sprite.texture, ScaleMode.ScaleToFit, true);
            }
        }

        private void DrawEdges(Rect canvas)
        {
            float scaledWidth = LineWidth * zoom;
            float halfWidth = (IsFinite(scaledWidth) ? Mathf.Max(MinEdgeScreenWidth, scaledWidth) : MinEdgeScreenWidth) * 0.5f;
            var vertices = new Vector3[4];
            for (int i = 0; i < definition.edges.Count; i++)
            {
                var edge = definition.edges[i];
                var from = FindNodeFast(edge.fromKey);
                var to = FindNodeFast(edge.toKey);
                if (from == null || to == null) continue;

                Vector2 start = BoardToCanvas(NodePosition(from), canvas);
                Vector2 end = BoardToCanvas(NodePosition(to), canvas);
                if (Mathf.Max(start.x, end.x) < -halfWidth || Mathf.Max(start.y, end.y) < -halfWidth ||
                    Mathf.Min(start.x, end.x) > canvas.width + halfWidth ||
                    Mathf.Min(start.y, end.y) > canvas.height + halfWidth) continue;

                Vector2 delta = end - start;
                float length = delta.magnitude;
                if (!IsFinite(length) || length <= 0f) continue;
                Vector2 direction = delta / length;
                Vector2 normal = new Vector2(-direction.y, direction.x);
                Vector2 offset = normal * halfWidth;

                Handles.color = i == selectedEdge ? Color.yellow : LineColor;
                // Fill the stroke so its interior stays visible at fractional zoom and positions.
                vertices[0] = start - offset;
                vertices[1] = end - offset;
                vertices[2] = end + offset;
                vertices[3] = start + offset;
                Handles.DrawAAConvexPolygon(vertices);
                if (length < 1f || (zoom < 0.2f && i != selectedEdge)) continue;

                Vector2 tip = Vector2.Lerp(start, end, 0.84f);
                Handles.DrawAAConvexPolygon(tip + direction * 7f,
                    tip - direction * 5f + normal * 4f, tip - direction * 5f - normal * 4f);
            }
        }

        private void DrawNodes(Rect canvas)
        {
            foreach (var node in definition.nodes)
            {
                Vector2 center = BoardToCanvas(NodePosition(node), canvas);
                float radius = NodeSize(node.type) * zoom * 0.5f;
                if (center.x + radius < 0 || center.y + radius < 0 || center.x - radius > canvas.width || center.y - radius > canvas.height) continue;
                if (nodeSnapped && node.key == draggedNodeKey)
                {
                    Handles.color = new Color(0.3f, 1f, 0.83f);
                    Handles.DrawWireDisc(center, Vector3.forward, radius + 7f, 2f);
                }
                if (radius < 2.5f)
                {
                    float diameter = Mathf.Max(2f, radius * 2f);
                    float offset = diameter * 0.5f;
                    EditorGUI.DrawRect(new Rect(center.x - offset, center.y - offset, diameter, diameter),
                        selectedNodeKeys.Contains(node.key) ? Color.yellow : NodeRimColor);
                    continue;
                }
                Handles.color = node.type == TalentNodeType.Core ? CoreFillColor : SmallFillColor;
                Handles.DrawSolidDisc(center, Vector3.forward, radius);
                Handles.color = NodeRimColor;
                Handles.DrawWireDisc(center, Vector3.forward, radius);
                Sprite frame = node.type == TalentNodeType.Core ? CoreFrame : SmallFrame;
                if (frame != null && GetPreview(frame) is Texture frameTexture)
                {
                    float diameter = radius * 2f;
                    GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, diameter, diameter), frameTexture, ScaleMode.ScaleToFit, true);
                }
                Sprite icon = NodeIcon(node);
                if (icon != null && radius > 12f)
                {
                    Texture texture = GetPreview(icon);
                    if (texture != null)
                    {
                        float iconSize = radius * 1.18f;
                        GUI.DrawTexture(new Rect(center.x - iconSize * 0.5f, center.y - iconSize * 0.5f, iconSize, iconSize), texture, ScaleMode.ScaleToFit, true);
                    }
                }
                if (selectedNodeKeys.Contains(node.key))
                {
                    Handles.color = Color.yellow;
                    Handles.DrawWireDisc(center, Vector3.forward, radius + 3f);
                }
                if (zoom > 0.23f)
                    GUI.Label(new Rect(center.x - 35f, center.y + radius + 2f, 70f, 18f), node.id.ToString(), EditorStyles.centeredGreyMiniLabel);
            }
        }

        private void HandleCanvas(Rect rect)
        {
            Event e = Event.current;
            if (e.type == EventType.DragUpdated || e.type == EventType.DragPerform)
            {
                string key = DragAndDrop.GetGenericData("DragonTalentLayoutNodeKey") as string;
                if (layout != null && !string.IsNullOrEmpty(key) &&
                    definition.FindNode(key) != null && rect.Contains(e.mousePosition))
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                    if (e.type == EventType.DragPerform)
                    {
                        DragAndDrop.AcceptDrag();
                        Vector2 point = CanvasToBoard(e.mousePosition - rect.position, new Rect(0, 0, rect.width, rect.height));
                        PlaceNodeLayout(key, !e.alt && TrySnapToGrid(point, out var snapped) ? snapped : point);
                    }
                    e.Use();
                }
                return;
            }
            if (e.type == EventType.ScrollWheel && rect.Contains(e.mousePosition))
            {
                Vector2 local = e.mousePosition - rect.position;
                Rect localRect = new Rect(0, 0, rect.width, rect.height);
                Vector2 before = CanvasToBoard(local, localRect);
                zoom = Mathf.Clamp(zoom * Mathf.Pow(1.12f, -e.delta.y), MinZoom, MaxZoom);
                pan = local - localRect.center - new Vector2(before.x, -before.y) * zoom;
                e.Use(); Repaint(); return;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && !string.IsNullOrEmpty(pendingSourceKey))
            {
                pendingSourceKey = null; e.Use(); Repaint(); return;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && marqueeActive)
            {
                selectedNodeKeys.Clear();
                selectedNodeKeys.UnionWith(marqueeBaseSelection);
                UpdatePrimarySelection();
                marqueeActive = false;
                e.Use(); Repaint(); return;
            }
            if (e.type == EventType.MouseDown && rect.Contains(e.mousePosition))
            {
                Vector2 local = e.mousePosition - rect.position;
                var localRect = new Rect(0, 0, rect.width, rect.height);
                if (e.button == 2 || e.button == 1)
                {
                    rightDown = e.mousePosition; lastMouse = e.mousePosition; rightPanning = e.button == 2;
                    e.Use(); return;
                }
                if (e.button != 0) return;
                if (!string.IsNullOrEmpty(pendingSourceKey))
                {
                    var target = HitNode(local, localRect);
                    if (target != null) AddEdge(pendingSourceKey, target.key);
                    pendingSourceKey = null; e.Use(); Repaint(); return;
                }
                var node = HitNode(local, localRect);
                if (node != null)
                {
                    selectedEdge = -1;
                    if (e.shift || e.control || e.command)
                    {
                        if (!selectedNodeKeys.Add(node.key)) selectedNodeKeys.Remove(node.key);
                        UpdatePrimarySelection();
                        e.Use(); Repaint(); return;
                    }
                    if (!selectedNodeKeys.Contains(node.key)) SelectSingleNode(node.key);
                    if (layout == null)
                    {
                        e.Use(); Repaint(); return;
                    }
                    draggedNodeKey = node.key;
                    nodeSnapped = false;
                    nodeDragStartBoard = CanvasToBoard(local, localRect);
                    nodeDragStartPositions.Clear();
                    foreach (var selectedNode in definition.nodes)
                        if (selectedNodeKeys.Contains(selectedNode.key))
                            nodeDragStartPositions.Add(selectedNode.key, NodePosition(selectedNode));
                    e.Use(); Repaint(); return;
                }
                selectedEdge = HitEdge(local, localRect);
                if (selectedEdge >= 0)
                {
                    selectedNodeKeys.Clear();
                    selectedNodeKey = null;
                }
                else
                {
                    marqueeActive = true;
                    marqueeStart = local;
                    marqueeCurrent = local;
                    marqueeAdditive = e.shift;
                    marqueeBaseSelection.Clear();
                    if (marqueeAdditive) marqueeBaseSelection.UnionWith(selectedNodeKeys);
                    else selectedNodeKeys.Clear();
                    UpdatePrimarySelection();
                }
                e.Use(); Repaint(); return;
            }
            if (e.type == EventType.MouseDrag)
            {
                if (rightPanning || (e.button == 1 && rightDown != Vector2.zero))
                {
                    if (e.button == 1 && (e.mousePosition - rightDown).sqrMagnitude > 16f) rightPanning = true;
                    if (rightPanning) pan += e.mousePosition - lastMouse;
                    lastMouse = e.mousePosition; e.Use(); Repaint(); return;
                }
                if (e.button == 0 && marqueeActive)
                {
                    marqueeCurrent = e.mousePosition - rect.position;
                    UpdateMarqueeSelection(new Rect(0, 0, rect.width, rect.height));
                    e.Use(); Repaint(); return;
                }
                if (e.button == 0 && draggedNodeKey != null)
                {
                    var localRect = new Rect(0, 0, rect.width, rect.height);
                    Vector2 world = CanvasToBoard(e.mousePosition - rect.position, localRect);
                    MoveDraggedNodes(world - nodeDragStartBoard, e.alt);
                    e.Use(); Repaint(); return;
                }
            }
            if (e.type == EventType.MouseUp)
            {
                if (e.button == 1 && rightDown != Vector2.zero)
                {
                    if (!rightPanning && rect.Contains(e.mousePosition))
                    {
                        var localRect = new Rect(0, 0, rect.width, rect.height);
                        Vector2 local = e.mousePosition - rect.position;
                        var node = HitNode(local, localRect);
                        ShowContextMenu(node, node == null ? HitEdge(local, localRect) : -1,
                            CanvasToBoard(local, localRect));
                    }
                    rightDown = Vector2.zero; rightPanning = false; e.Use(); return;
                }
                if (e.button == 2 && rightPanning) { rightPanning = false; rightDown = Vector2.zero; e.Use(); return; }
                if (e.button == 0 && marqueeActive)
                {
                    marqueeCurrent = e.mousePosition - rect.position;
                    UpdateMarqueeSelection(new Rect(0, 0, rect.width, rect.height));
                    marqueeActive = false;
                    marqueeBaseSelection.Clear();
                    e.Use(); Repaint(); return;
                }
                if (e.button == 0 && draggedNodeKey != null)
                {
                    FinishNodeDrag();
                    e.Use(); Repaint(); return;
                }
            }
        }

        private void MoveDraggedNodes(Vector2 delta, bool freeMove)
        {
            if (!nodeDragStartPositions.TryGetValue(draggedNodeKey, out var anchor)) return;
            // Measure from the original grab, so the group releases without accumulating snap offsets.
            Vector2 target = anchor + delta;
            nodeSnapped = !freeMove && TrySnapToGrid(target, out target);
            if (nodeSnapped) delta = target - anchor;
            var current = FindNodeLayoutFast(draggedNodeKey);
            if (current != null && current.position.Equals(target)) return;

            StartDragUndo(selectedNodeKeys.Count > 1 ? "移动天赋节点组" : "移动天赋节点");
            foreach (var selectedNode in definition.nodes)
            {
                if (!nodeDragStartPositions.TryGetValue(selectedNode.key, out var start)) continue;
                var visual = FindNodeLayoutFast(selectedNode.key);
                if (visual == null)
                {
                    visual = new TalentTreeNodeLayout { key = selectedNode.key, position = start };
                    layout.nodes.Add(visual);
                    nodeLayoutLookup[selectedNode.key] = visual;
                }
                visual.position = selectedNode.key == draggedNodeKey ? target : start + delta;
            }
            EditorUtility.SetDirty(layout);
        }

        private Rect GetMarqueeRect()
        {
            return Rect.MinMaxRect(
                Mathf.Min(marqueeStart.x, marqueeCurrent.x), Mathf.Min(marqueeStart.y, marqueeCurrent.y),
                Mathf.Max(marqueeStart.x, marqueeCurrent.x), Mathf.Max(marqueeStart.y, marqueeCurrent.y));
        }

        private void UpdateMarqueeSelection(Rect canvas)
        {
            Rect marquee = GetMarqueeRect();
            selectedNodeKeys.Clear();
            if (marqueeAdditive) selectedNodeKeys.UnionWith(marqueeBaseSelection);
            foreach (var node in definition.nodes)
                if (marquee.Contains(BoardToCanvas(NodePosition(node), canvas))) selectedNodeKeys.Add(node.key);
            UpdatePrimarySelection();
        }

        private void SelectSingleNode(string key)
        {
            selectedNodeKeys.Clear();
            selectedNodeKeys.Add(key);
            selectedNodeKey = key;
            selectedEdge = -1;
        }

        private void UpdatePrimarySelection()
        {
            selectedNodeKey = null;
            if (selectedNodeKeys.Count != 1) return;
            foreach (var key in selectedNodeKeys) selectedNodeKey = key;
        }

        private void HandleKeys()
        {
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Delete && GUIUtility.keyboardControl == 0)
            {
                DeleteSelection(); e.Use();
            }
        }

        private void ShowContextMenu(TalentTreeAuthorNode node, int clickedEdge, Vector2 world)
        {
            var menu = new GenericMenu();
            if (node != null)
            {
                menu.AddItem(new GUIContent("从此节点连接至..."), false, () => { pendingSourceKey = node.key; status = "点击目标节点完成连接，Esc 取消"; Repaint(); });
                if (layout != null && layout.FindNode(node.key) == null)
                    menu.AddItem(new GUIContent("摆放此节点"), false, () => PlaceNodeLayout(node.key, world));
                bool deleteGroup = selectedNodeKeys.Count > 1 && selectedNodeKeys.Contains(node.key);
                menu.AddItem(new GUIContent(deleteGroup ? "删除选中节点" : "删除节点"), false, () =>
                {
                    if (!deleteGroup) SelectSingleNode(node.key);
                    DeleteSelection();
                });
            }
            else
            {
                int edgeToSplit = clickedEdge >= 0 ? clickedEdge : selectedEdge;
                if (edgeToSplit >= 0 && edgeToSplit < definition.edges.Count)
                {
                    selectedEdge = edgeToSplit;
                    selectedNodeKeys.Clear();
                    selectedNodeKey = null;
                    menu.AddItem(new GUIContent("在连线中点插入小节点"), false,
                        () => InsertNodeOnEdge(edgeToSplit, TalentNodeType.Small));
                    menu.AddItem(new GUIContent("在连线中点插入核心节点"), false,
                        () => InsertNodeOnEdge(edgeToSplit, TalentNodeType.Core));
                    menu.AddSeparator("");
                }
                menu.AddItem(new GUIContent("添加小节点"), false, () => AddNode(TalentNodeType.Small, world));
                menu.AddItem(new GUIContent("添加核心节点"), false, () => AddNode(TalentNodeType.Core, world));
            }
            if (HasMissingLayoutEntries())
                menu.AddItem(new GUIContent("补齐节点位置"), false, SyncLayout);
            menu.ShowAsContext();
        }

        private void AddNode(TalentNodeType type, Vector2? position = null)
        {
            if (definition == null) return;
            if (layout == null)
            {
                CreateLayout();
                if (layout == null) return;
            }
            const string undoName = "添加天赋节点";
            int group = BeginUndoGroup(undoName);
            Undo.RegisterCompleteObjectUndo(definition, undoName);
            Undo.RegisterCompleteObjectUndo(layout, undoName);
            var node = new TalentTreeAuthorNode { key = Guid.NewGuid().ToString("N"), id = definition.NextId(), type = type };
            definition.nodes.Add(node);
            Vector2 visualPosition = position ?? TalentTreeLayoutUtility.SuggestPosition(node.id);
            layout.nodes.Add(new TalentTreeNodeLayout { key = node.key, position = visualPosition });
            SelectSingleNode(node.key);
            status = "已添加节点，可直接拖动";
            EditorUtility.SetDirty(definition);
            EditorUtility.SetDirty(layout);
            EndUndoGroup(group);
            Repaint();
        }

        private void AddEdge(string fromKey, string toKey)
        {
            if (definition == null) return;
            var from = definition.FindNode(fromKey);
            var to = definition.FindNode(toKey);
            if (from == null || to == null || from == to) { status = "请选择另一个节点作为目标"; return; }
            if (definition.edges.Exists(edge => edge.fromKey == fromKey && edge.toKey == toKey)) { status = "这条连线已存在"; return; }
            int group = BeginUndoGroup("连接天赋节点");
            Undo.RecordObject(definition, "连接天赋节点");
            var edge = new TalentTreeAuthorEdge { fromKey = fromKey, toKey = toKey };
            definition.edges.Add(edge);
            var errors = TalentTreeValidator.Validate(definition);
            if (errors.Exists(error => error.Contains("存在环")))
            {
                definition.edges.RemoveAt(definition.edges.Count - 1);
                status = "已阻止成环连接";
            }
            else
            {
                selectedEdge = definition.edges.Count - 1;
                selectedNodeKeys.Clear(); selectedNodeKey = null;
                status = "已连接 " + from.id + " → " + to.id;
            }
            EditorUtility.SetDirty(definition);
            EndUndoGroup(group);
            Repaint();
        }

        private void InsertNodeOnEdge(int edgeIndex, TalentNodeType type)
        {
            if (definition == null || edgeIndex < 0 || edgeIndex >= definition.edges.Count) return;
            if (layout == null)
            {
                CreateLayout();
                if (layout == null) return;
            }
            const string undoName = "在连线中插入天赋节点";
            int group = BeginUndoGroup(undoName);
            Undo.RegisterCompleteObjectUndo(definition, undoName);
            Undo.RegisterCompleteObjectUndo(layout, undoName);
            var node = TalentTreeGraphEdit.InsertNode(definition, layout, edgeIndex, type);
            EditorUtility.SetDirty(definition);
            EditorUtility.SetDirty(layout);
            EndUndoGroup(group);
            SelectSingleNode(node.key);
            status = "已在连线中点插入节点 " + node.id;
            Repaint();
        }

        private void DeleteSelection()
        {
            if (definition == null) return;
            if (selectedNodeKeys.Count == 0 && (selectedEdge < 0 || selectedEdge >= definition.edges.Count)) return;
            int group = BeginUndoGroup(selectedNodeKeys.Count > 1 ? "删除天赋节点组" : "删除天赋节点或连线");
            if (selectedNodeKeys.Count > 0)
            {
                Undo.RecordObject(definition, selectedNodeKeys.Count > 1 ? "删除天赋节点组" : "删除天赋节点");
                if (layout != null) Undo.RecordObject(layout, "删除天赋节点位置");
                int removed = TalentTreeGraphEdit.DeleteNodes(definition, layout, selectedNodeKeys);
                if (selectedNodeKeys.Contains(pendingSourceKey)) pendingSourceKey = null;
                selectedNodeKeys.Clear();
                selectedNodeKey = null;
                selectedEdge = -1;
                if (layout != null) EditorUtility.SetDirty(layout);
                status = "已删除 " + removed + " 个节点，并连接其前后节点";
            }
            else if (selectedEdge >= 0 && selectedEdge < definition.edges.Count)
            {
                Undo.RecordObject(definition, "删除天赋连线");
                definition.edges.RemoveAt(selectedEdge);
                selectedEdge = -1;
            }
            EditorUtility.SetDirty(definition);
            EndUndoGroup(group);
            Repaint();
        }

        private void ShowValidation()
        {
            var errors = TalentTreeValidator.Validate(definition, layout);
            status = errors.Count == 0 ? "检查通过" : "检查发现 " + errors.Count + " 个问题";
            EditorUtility.DisplayDialog("天赋树检查", errors.Count == 0 ? "节点与连线数据有效。" : string.Join("\n", errors), "确定");
        }

        private void Export()
        {
            AssetDatabase.SaveAssets();
            bool success = TalentTreeExporter.Export(definition, layout, out string message);
            status = success ? "生成成功" : "生成失败";
            EditorUtility.DisplayDialog(success ? "天赋树已生成" : "天赋树生成失败", message, "确定");
        }

        private void CreateDefinition()
        {
            const string definitionsFolder = "Assets/Content/UI/Editor/TalentTree/Definitions";
            if (!AssetDatabase.IsValidFolder(definitionsFolder))
                AssetDatabase.CreateFolder("Assets/Content/UI/Editor/TalentTree", "Definitions");
            string path = EditorUtility.SaveFilePanelInProject("新建天赋树", "NewTalentTree", "asset", "请选择配置资产名称",
                definitionsFolder);
            if (string.IsNullOrEmpty(path)) return;
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null || File.Exists(Path.GetFullPath(path)))
                path = AssetDatabase.GenerateUniqueAssetPath(path);
            var asset = CreateInstance<TalentTreeDefinition>();
            try
            {
                AssetDatabase.CreateAsset(asset, path);
                TalentTreeLayoutUtility.Create(asset);
                AssetDatabase.SaveAssets();
            }
            catch (Exception exception)
            {
                if (AssetDatabase.LoadAssetAtPath<TalentTreeDefinition>(path) == asset)
                    AssetDatabase.DeleteAsset(path);
                else DestroyImmediate(asset);
                status = "新建天赋树失败";
                EditorUtility.DisplayDialog("无法新建天赋树", exception.Message, "确定");
                return;
            }
            ShowDefinition(asset);
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            Focus();
            status = "已打开新建天赋树，可添加节点并摆放";
            Repaint();
        }

        private void CreateLayout()
        {
            try
            {
                layout = TalentTreeLayoutUtility.Create(definition);
                ClearSelection();
                FitContent();
                status = "已创建表现配置，旧坐标与图标已尽可能迁移";
                Repaint();
            }
            catch (Exception exception)
            {
                status = "创建表现配置失败";
                EditorUtility.DisplayDialog("无法创建表现配置", exception.Message, "确定");
            }
        }

        private void SyncLayout()
        {
            if (definition == null || layout == null) return;
            var errors = TalentTreeValidator.Validate(definition);
            if (errors.Count > 0)
            {
                EditorUtility.DisplayDialog("请先修正逻辑配置", string.Join("\n", errors), "确定");
                return;
            }
            if (layout.definition != definition) { status = "表现配置未关联当前逻辑配置"; return; }
            int group = BeginUndoGroup("补齐天赋节点位置");
            Undo.RecordObject(layout, "补齐天赋节点位置");
            int added = TalentTreeLayoutUtility.SyncMissingEntries(definition, layout);
            if (added > 0) EditorUtility.SetDirty(layout);
            EndUndoGroup(group);
            status = added > 0 ? "已补齐 " + added + " 个节点位置" : "没有缺失的节点位置";
            Repaint();
        }

        private bool HasMissingLayoutEntries()
        {
            if (definition == null || layout == null || layout.definition != definition) return false;
            if (definition.nodes == null || layout.nodes == null)
                return false;
            foreach (var node in definition.nodes)
                if (node != null && FindNodeLayoutFast(node.key) == null) return true;
            return false;
        }

        private void PlaceNodeLayout(string key, Vector2 position)
        {
            if (definition == null || layout == null || layout.definition != definition) return;
            var node = definition.FindNode(key);
            if (node == null) return;
            int group = BeginUndoGroup("摆放天赋节点");
            Undo.RecordObject(layout, "摆放天赋节点");
            var visual = layout.FindNode(key);
            if (visual == null)
            {
                visual = new TalentTreeNodeLayout { key = key };
                layout.nodes.Add(visual);
            }
            visual.position = position;
            EditorUtility.SetDirty(layout);
            EndUndoGroup(group);
            SelectSingleNode(key);
            status = "已摆放节点 " + node.id;
            Repaint();
        }

        private void ClearSelection()
        {
            FinishNodeDrag();
            selectedNodeKey = null;
            selectedNodeKeys.Clear();
            selectedEdge = -1;
            pendingSourceKey = null;
            marqueeActive = false;
            marqueeBaseSelection.Clear();
            layoutPalettePressKey = null;
        }

        private Texture GetPreview(Sprite sprite)
        {
            if (sprite == null) return null;
            if (iconCache.TryGetValue(sprite, out Texture texture) && texture != null) return texture;
            texture = AssetPreview.GetAssetPreview(sprite) ?? AssetPreview.GetMiniThumbnail(sprite);
            if (texture != null) iconCache[sprite] = texture;
            return texture;
        }

        private float LineWidth => layout != null ? layout.lineWidth : definition.lineWidth;
        private Color LineColor => layout != null ? layout.lineColor : definition.lineColor;
        private Color SmallFillColor => layout != null ? layout.smallFillColor : definition.smallFillColor;
        private Color CoreFillColor => layout != null ? layout.coreFillColor : definition.coreFillColor;
        private Color NodeRimColor => layout != null ? layout.nodeRimColor : definition.nodeRimColor;
        private Sprite SmallFrame => layout != null ? layout.smallFrame : definition.smallFrame;
        private Sprite CoreFrame => layout != null ? layout.coreFrame : definition.coreFrame;

        private float NodeSize(TalentNodeType type) => type == TalentNodeType.Core
            ? (layout != null ? layout.coreNodeSize : definition.coreNodeSize)
            : (layout != null ? layout.smallNodeSize : definition.smallNodeSize);

        private Vector2 NodePosition(TalentTreeAuthorNode node)
        {
            var visual = FindNodeLayoutFast(node.key);
            if (visual != null) return visual.position;
            if (layout == null && (node.position != Vector2.zero || node.id == 1)) return node.position;
            return TalentTreeLayoutUtility.SuggestPosition(node.id);
        }

        private Sprite NodeIcon(TalentTreeAuthorNode node)
        {
            var visual = FindNodeLayoutFast(node.key);
            return visual != null ? visual.icon : layout == null ? node.icon : null;
        }

        private TalentTreeAuthorNode HitNode(Vector2 point, Rect canvas)
        {
            for (int i = definition.nodes.Count - 1; i >= 0; i--)
            {
                var node = definition.nodes[i];
                float radius = NodeSize(node.type) * zoom * 0.5f;
                if (Vector2.Distance(point, BoardToCanvas(NodePosition(node), canvas)) <= Mathf.Max(8f, radius)) return node;
            }
            return null;
        }

        private int HitEdge(Vector2 point, Rect canvas)
        {
            float best = 9f;
            int result = -1;
            for (int i = 0; i < definition.edges.Count; i++)
            {
                var edge = definition.edges[i];
                var from = FindNodeFast(edge.fromKey);
                var to = FindNodeFast(edge.toKey);
                if (from == null || to == null) continue;
                Vector2 start = BoardToCanvas(NodePosition(from), canvas);
                Vector2 end = BoardToCanvas(NodePosition(to), canvas);
                float distance = HandleUtility.DistancePointToLineSegment(point, start, end);
                if (distance < best) { best = distance; result = i; }
            }
            return result;
        }

        private Vector2 BoardToCanvas(Vector2 world, Rect canvas) => canvas.center + pan + new Vector2(world.x, -world.y) * zoom;

        private void FitContent()
        {
            if (definition == null || definition.nodes.Count == 0)
            {
                pan = Vector2.zero;
                zoom = 0.36f;
                Repaint();
                return;
            }
            try
            {
                var bounds = TalentTreeBoundsUtility.Calculate(definition, layout);
                float width = Mathf.Max(1f, position.width - LeftWidth - RightWidth - 48f);
                float height = Mathf.Max(1f, position.height - ToolbarHeight - 48f);
                zoom = Mathf.Clamp(Mathf.Min(width / bounds.Size.x, height / bounds.Size.y), MinZoom, MaxZoom);
                pan = new Vector2(-bounds.Center.x, bounds.Center.y) * zoom;
                Repaint();
            }
            catch (InvalidOperationException exception) { status = exception.Message; }
        }

        private Vector2 CanvasToBoard(Vector2 point, Rect canvas)
        {
            Vector2 value = (point - canvas.center - pan) / zoom;
            return new Vector2(value.x, -value.y);
        }
    }
}
