using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Dragon.UI.TalentTree;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Dragon.UI.TalentTree.Editor
{
    internal static class TalentTreeExporter
    {
        internal const int ExportVersion = 8;
        internal const string LinePrefabPath = "Assets/Content/UI/Prefab/idle_talent_tree/c_idle_talent_line.prefab";
        private const string OutputFolder = "Assets/Content/UI/Prefab/talent_tree";

        [Serializable] private sealed class ExportDocument
        {
            public int version = ExportVersion;
            public string sourceGuid;
            public string layoutGuid;
            public string name;
            public float boardSize;
            public Vector2 contentSize;
            public Vector2 contentCenter;
            public ExportNode[] nodes;
            public ExportEdge[] edges;
            public string linePrefabPath;
            public string startBackgroundAssetPath;
        }

        [Serializable] private sealed class OutputOwner
        {
            public string sourceGuid;
        }

        [Serializable] private sealed class ExportNode
        {
            public int id;
            public string type;
            public Vector2 position;
            public float size;
            public string iconAssetPath;
            public int[] prerequisiteIds;
            public Vector2 startBackgroundSize;
        }

        [Serializable] private sealed class ExportEdge
        {
            public int fromId;
            public int toId;
        }

        [MenuItem("Tools/UI/Talent Tree/Export Selected Tree", false, 2336)]
        private static void ExportSelectedTree()
        {
            var definition = Selection.activeObject as TalentTreeDefinition;
            var selectedLayout = Selection.activeObject as TalentTreeLayout;
            if (selectedLayout != null) definition = selectedLayout.definition;
            if (definition == null) throw new InvalidOperationException("请在 Project 窗口选中天赋树逻辑或表现 .asset，再运行导出。");
            var layout = selectedLayout != null ? selectedLayout : TalentTreeLayoutUtility.Find(definition);
            if (!Export(definition, layout, out string message)) throw new InvalidOperationException(message);
            Debug.Log(message);
        }

        public static bool Export(TalentTreeDefinition definition, TalentTreeLayout layout, out string message)
        {
            var errors = TalentTreeValidator.Validate(definition, layout);
            if (errors.Count > 0) { message = string.Join("\n", errors); return false; }
            if (definition.edges.Count > 0)
            {
                var linePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LinePrefabPath);
                if (linePrefab == null || !(linePrefab.transform is RectTransform) ||
                    linePrefab.transform.Find("root/bg") == null || linePrefab.transform.Find("root/active") == null)
                {
                    message = "连线 Prefab 缺少 RectTransform、root/bg 或 root/active，请检查：" + LinePrefabPath;
                    return false;
                }
            }
            string sourcePath = AssetDatabase.GetAssetPath(definition);
            string layoutPath = AssetDatabase.GetAssetPath(layout);
            if (string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(layoutPath))
            {
                message = "请先保存逻辑配置和表现配置两个 .asset 文件。";
                return false;
            }
            string sourceGuid = AssetDatabase.AssetPathToGUID(sourcePath);
            string layoutGuid = AssetDatabase.AssetPathToGUID(layoutPath);
            string name = Path.GetFileNameWithoutExtension(sourcePath);
            if (!AssetDatabase.IsValidFolder(OutputFolder))
                AssetDatabase.CreateFolder("Assets/Content/UI/Prefab", "talent_tree");
            string prefabPath = OutputFolder + "/" + name + ".prefab";
            string jsonPath = OutputFolder + "/" + name + ".json";
            if (!CheckExistingOutputs(prefabPath, jsonPath, sourceGuid, out message)) return false;

            TalentTreeContentBounds bounds;
            try
            {
                bounds = TalentTreeBoundsUtility.CalculateHorizontal(definition, layout);
            }
            catch (Exception exception) { message = "无法计算导出范围：" + exception.Message; return false; }

            var orderedNodes = definition.nodes.OrderBy(node => node.id).ToArray();
            var nodeByKey = orderedNodes.ToDictionary(node => node.key);
            var nodeLayoutsByKey = layout.nodes.ToDictionary(node => node.key);
            var orderedEdges = definition.edges.OrderBy(edge => nodeByKey[edge.fromKey].id).ThenBy(edge => nodeByKey[edge.toKey].id).ToArray();
            var exportNodes = new ExportNode[orderedNodes.Length];
            var exportEdges = new ExportEdge[orderedEdges.Length];
            Sprite startBackground = orderedNodes.Any(node => nodeLayoutsByKey[node.key].showStartBackground)
                ? TalentTreeStartBackground.LoadSprite()
                : null;
            var prerequisitesByKey = new Dictionary<string, List<int>>();
            foreach (var edge in orderedEdges)
            {
                if (!prerequisitesByKey.TryGetValue(edge.toKey, out var prerequisites))
                    prerequisitesByKey[edge.toKey] = prerequisites = new List<int>();
                prerequisites.Add(nodeByKey[edge.fromKey].id);
            }

            for (int i = 0; i < orderedNodes.Length; i++)
            {
                var node = orderedNodes[i];
                var visual = nodeLayoutsByKey[node.key];
                int[] prerequisites = prerequisitesByKey.TryGetValue(node.key, out var incoming)
                    ? incoming.OrderBy(id => id).ToArray() : Array.Empty<int>();
                float nodeSize = node.type == TalentNodeType.Core ? layout.coreNodeSize : layout.smallNodeSize;
                exportNodes[i] = new ExportNode { id = node.id, type = node.type.ToString(), position = visual.position,
                    size = nodeSize,
                    iconAssetPath = visual.icon != null ? AssetDatabase.GetAssetPath(visual.icon) : string.Empty,
                    prerequisiteIds = prerequisites,
                    startBackgroundSize = visual.showStartBackground
                        ? TalentTreeStartBackground.GetSize(startBackground, nodeSize)
                        : Vector2.zero };
            }
            for (int i = 0; i < orderedEdges.Length; i++)
            {
                var edge = orderedEdges[i];
                exportEdges[i] = new ExportEdge
                {
                    fromId = nodeByKey[edge.fromKey].id,
                    toId = nodeByKey[edge.toKey].id
                };
            }

            GameObject root = null;
            try
            {
                var document = new ExportDocument
                {
                    sourceGuid = sourceGuid, layoutGuid = layoutGuid, name = name,
                    boardSize = Mathf.Max(bounds.Size.x, bounds.Size.y),
                    contentSize = bounds.Size, contentCenter = bounds.Center,
                    nodes = exportNodes, edges = exportEdges, linePrefabPath = LinePrefabPath,
                    startBackgroundAssetPath = startBackground != null ? TalentTreeStartBackground.AssetPath : string.Empty
                };
                root = BuildPrefab(document, startBackground);
                if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null) throw new InvalidOperationException("Prefab 保存失败。");
                File.WriteAllText(Path.GetFullPath(jsonPath), JsonUtility.ToJson(document, true) + "\n",
                    new UTF8Encoding(false));
                AssetDatabase.ImportAsset(jsonPath);
                string bundleName = "ui/prefabs/talent_tree/" + name.ToLowerInvariant() + ".ab";
                AssignDefaultBundle(prefabPath, bundleName);
                AssignDefaultBundle(jsonPath, bundleName);
                AssetDatabase.SaveAssets();
                message = "已生成 " + prefabPath + "、" + jsonPath + "，客户端将挂接 " +
                    exportEdges.Length + " 条直线。";
                return true;
            }
            catch (Exception exception)
            {
                message = "生成失败：" + exception.Message;
                Debug.LogException(exception);
                return false;
            }
            finally
            {
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void AssignDefaultBundle(string path, string bundleName)
        {
            var importer = AssetImporter.GetAtPath(path);
            if (importer != null && string.IsNullOrEmpty(importer.assetBundleName))
                importer.assetBundleName = bundleName;
        }

        private static bool CheckExistingOutputs(string prefabPath, string jsonPath, string sourceGuid,
            out string message)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            bool jsonExists = File.Exists(Path.GetFullPath(jsonPath));
            if (prefab != null)
            {
                var data = prefab.GetComponent<TalentTreeData>();
                if ((data != null && data.SourceGuid != sourceGuid) || (data == null && !jsonExists))
                {
                    message = "目标 Prefab 已存在，且不属于当前配置：" + prefabPath;
                    return false;
                }
            }
            if (jsonExists)
            {
                try
                {
                    var previous = JsonUtility.FromJson<OutputOwner>(File.ReadAllText(Path.GetFullPath(jsonPath)));
                    if (previous == null || previous.sourceGuid != sourceGuid) throw new InvalidDataException();
                }
                catch
                {
                    message = "目标 JSON 已存在，且不属于当前配置：" + jsonPath;
                    return false;
                }
            }
            message = string.Empty;
            return true;
        }

        private static GameObject BuildPrefab(ExportDocument document, Sprite startBackground)
        {
            var root = new GameObject(document.name, typeof(RectTransform));
            var viewport = (RectTransform)root.transform;
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = Vector2.zero;
            var content = NewRect("Content", viewport, document.contentSize);
            if (startBackground != null)
            {
                var backgrounds = NewStretchRect("StartBackgrounds", content);
                foreach (var node in document.nodes)
                {
                    if (node.startBackgroundSize == Vector2.zero) continue;
                    var rect = NewRect("StartBackground " + node.id, backgrounds, node.startBackgroundSize);
                    rect.anchoredPosition = node.position;
                    var image = rect.gameObject.AddComponent<Image>();
                    image.sprite = startBackground;
                    image.raycastTarget = false;
                }
            }
            NewStretchRect("Edges", content);
            NewStretchRect("Nodes", content);
            return root;
        }

        private static RectTransform NewRect(string name, RectTransform parent, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private static RectTransform NewStretchRect(string name, RectTransform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

    }

    internal readonly struct TalentTreeContentBounds
    {
        public readonly Vector2 Center;
        public readonly Vector2 Size;

        public TalentTreeContentBounds(Vector2 center, Vector2 size)
        {
            Center = center;
            Size = size;
        }
    }

    internal static class TalentTreeBoundsUtility
    {
        private const double Padding = 80d;
        private const double MinimumSide = 256d;

        public static TalentTreeContentBounds Calculate(TalentTreeDefinition definition, TalentTreeLayout layout)
        {
            return Calculate(definition, layout, Padding, MinimumSide);
        }

        private static TalentTreeContentBounds Calculate(TalentTreeDefinition definition,
            TalentTreeLayout layout, double padding, double minimumSide)
        {
            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;
            var nodeLayoutsByKey = new Dictionary<string, TalentTreeNodeLayout>(layout != null ? layout.nodes.Count : 0);
            if (layout != null)
            {
                foreach (var visual in layout.nodes)
                    if (visual != null && !string.IsNullOrEmpty(visual.key)) nodeLayoutsByKey[visual.key] = visual;
            }

            Sprite startBackground = null;
            foreach (var node in definition.nodes)
            {
                if (node == null) continue;
                Vector2 position = NodePosition(node, layout, nodeLayoutsByKey);
                float size = node.type == TalentNodeType.Core
                    ? (layout != null ? layout.coreNodeSize : definition.coreNodeSize)
                    : (layout != null ? layout.smallNodeSize : definition.smallNodeSize);
                double radius = size * 0.5d;
                double halfWidth = radius;
                double halfHeight = radius;
                if (node.key != null && nodeLayoutsByKey.TryGetValue(node.key, out var visual) && visual.showStartBackground)
                {
                    if (startBackground == null)
                        startBackground = TalentTreeStartBackground.LoadSprite();
                    if (startBackground == null)
                        throw new InvalidOperationException("找不到起点背景 Sprite，请检查资源导入设置：" + TalentTreeStartBackground.AssetPath);
                    Vector2 backgroundSize = TalentTreeStartBackground.GetSize(startBackground, size);
                    halfWidth = Math.Max(halfWidth, backgroundSize.x * 0.5d);
                    halfHeight = Math.Max(halfHeight, backgroundSize.y * 0.5d);
                }
                Include(position.x - halfWidth, ref minX, ref maxX);
                Include(position.x + halfWidth, ref minX, ref maxX);
                Include(position.y - halfHeight, ref minY, ref maxY);
                Include(position.y + halfHeight, ref minY, ref maxY);
            }

            if (double.IsPositiveInfinity(minX)) return new TalentTreeContentBounds(Vector2.zero, new Vector2(512f, 512f));
            double margin = padding;
            double centerX = (minX + maxX) * 0.5d;
            double centerY = (minY + maxY) * 0.5d;
            double width = Math.Max(minimumSide, maxX - minX + margin * 2d);
            double height = Math.Max(minimumSide, maxY - minY + margin * 2d);
            if (!IsFiniteFloat(centerX) || !IsFiniteFloat(centerY) || !IsFiniteFloat(width) || !IsFiniteFloat(height))
                throw new InvalidOperationException("节点坐标过大，无法生成有效的 UGUI 画布。");
            return new TalentTreeContentBounds(new Vector2((float)centerX, (float)centerY),
                new Vector2((float)width, (float)height));
        }

        public static TalentTreeContentBounds CalculateOriginCentered(TalentTreeDefinition definition, TalentTreeLayout layout)
        {
            TalentTreeContentBounds tight = Calculate(definition, layout);
            double halfWidth = Math.Abs((double)tight.Center.x) + tight.Size.x * 0.5d;
            double halfHeight = Math.Abs((double)tight.Center.y) + tight.Size.y * 0.5d;
            double width = Math.Max(MinimumSide, halfWidth * 2d);
            double height = Math.Max(MinimumSide, halfHeight * 2d);
            if (!IsFiniteFloat(width) || !IsFiniteFloat(height))
                throw new InvalidOperationException("节点坐标过大，无法生成有效的 UGUI 画布。");
            return new TalentTreeContentBounds(Vector2.zero, new Vector2((float)width, (float)height));
        }

        public static TalentTreeContentBounds CalculateHorizontal(TalentTreeDefinition definition,
            TalentTreeLayout layout)
        {
            TalentTreeContentBounds geometry = Calculate(definition, layout, 0d, 0d);
            double furthestY = Math.Abs((double)geometry.Center.y) + geometry.Size.y * 0.5d;
            if (furthestY > TalentTreeHorizontalCanvas.HalfHeight + 0.01d)
                throw new InvalidOperationException("横向画布高度为 1080，节点或起点背景超出 Y=-540～540。" +
                    "请将越界内容移入画布；上下安全区参考线为 Y=±420。");
            TalentTreeContentBounds padded = CalculateOriginCentered(definition, layout);
            return new TalentTreeContentBounds(Vector2.zero,
                new Vector2(padded.Size.x, TalentTreeHorizontalCanvas.Height));
        }

        private static Vector2 NodePosition(TalentTreeAuthorNode node, TalentTreeLayout layout,
            Dictionary<string, TalentTreeNodeLayout> nodeLayoutsByKey)
        {
            TalentTreeNodeLayout visual = null;
            if (node.key != null) nodeLayoutsByKey.TryGetValue(node.key, out visual);
            if (visual != null) return visual.position;
            if (layout == null && (node.position != Vector2.zero || node.id == 1)) return node.position;
            return TalentTreeLayoutUtility.SuggestPosition(node.id);
        }

        private static void Include(double value, ref double minimum, ref double maximum)
        {
            minimum = Math.Min(minimum, value);
            maximum = Math.Max(maximum, value);
        }

        private static bool IsFiniteFloat(double value) =>
            !double.IsNaN(value) && !double.IsInfinity(value) && value >= -float.MaxValue && value <= float.MaxValue;
    }
}
