using System;
using System.Collections.Generic;
using Dragon.UI.TalentTree;
using UnityEngine;

namespace Dragon.UI.TalentTree.Editor
{
    // Mutates the two source assets together; the caller owns the Undo group and dirty flags.
    internal static class TalentTreeGraphEdit
    {
        public static TalentTreeAuthorNode InsertNode(TalentTreeDefinition definition, TalentTreeLayout layout,
            int edgeIndex, TalentNodeType type)
        {
            if (definition == null || layout == null || edgeIndex < 0 || edgeIndex >= definition.edges.Count)
                throw new InvalidOperationException("请先选择有表现配置的连线。");
            var old = definition.edges[edgeIndex];
            Vector2 start = Position(definition, layout, old.fromKey);
            Vector2 end = Position(definition, layout, old.toKey);
            Vector2 middle = start * 0.5f + end * 0.5f;

            var node = new TalentTreeAuthorNode
            {
                key = Guid.NewGuid().ToString("N"), id = definition.NextId(), type = type
            };
            var first = new TalentTreeAuthorEdge { fromKey = old.fromKey, toKey = node.key };
            var second = new TalentTreeAuthorEdge { fromKey = node.key, toKey = old.toKey };
            definition.nodes.Add(node);
            definition.edges[edgeIndex] = first;
            definition.edges.Insert(edgeIndex + 1, second);
            layout.nodes.Add(new TalentTreeNodeLayout { key = node.key, position = middle });
            return node;
        }

        public static int DeleteNodes(TalentTreeDefinition definition, TalentTreeLayout layout,
            HashSet<string> removedKeys)
        {
            if (definition == null || removedKeys == null || removedKeys.Count == 0) return 0;
            var outgoing = new Dictionary<string, List<TalentTreeAuthorEdge>>();
            foreach (var edge in definition.edges)
            {
                if (!outgoing.TryGetValue(edge.fromKey, out var list))
                    outgoing.Add(edge.fromKey, list = new List<TalentTreeAuthorEdge>());
                list.Add(edge);
            }
            var existing = new HashSet<string>();
            foreach (var edge in definition.edges)
                if (!removedKeys.Contains(edge.fromKey) && !removedKeys.Contains(edge.toKey))
                    existing.Add(Pair(edge.fromKey, edge.toKey));
            var bridges = new List<TalentTreeAuthorEdge>();
            foreach (var start in definition.edges)
            {
                if (removedKeys.Contains(start.fromKey) || !removedKeys.Contains(start.toKey)) continue;
                var pending = new Stack<string>();
                pending.Push(start.toKey);
                var visited = new HashSet<string>();
                while (pending.Count > 0)
                {
                    var current = pending.Pop();
                    if (!visited.Add(current) || !outgoing.TryGetValue(current, out var next)) continue;
                    foreach (var edge in next)
                    {
                        if (removedKeys.Contains(edge.toKey))
                        {
                            pending.Push(edge.toKey);
                            continue;
                        }
                        if (start.fromKey == edge.toKey || !existing.Add(Pair(start.fromKey, edge.toKey))) continue;
                        var bridge = new TalentTreeAuthorEdge { fromKey = start.fromKey, toKey = edge.toKey };
                        bridges.Add(bridge);
                    }
                }
            }
            int removed = definition.nodes.RemoveAll(node => removedKeys.Contains(node.key));
            definition.edges.RemoveAll(edge => removedKeys.Contains(edge.fromKey) || removedKeys.Contains(edge.toKey));
            definition.edges.AddRange(bridges);
            if (layout != null) layout.nodes.RemoveAll(node => removedKeys.Contains(node.key));
            return removed;
        }

        private static string Pair(string from, string to) => from.Length + ":" + from + to;

        private static Vector2 Position(TalentTreeDefinition definition, TalentTreeLayout layout, string key)
        {
            var visual = layout.FindNode(key);
            if (visual != null) return visual.position;
            var node = definition.FindNode(key);
            if (node == null) throw new InvalidOperationException("连线引用了不存在的节点。");
            return TalentTreeLayoutUtility.SuggestPosition(node.id);
        }
    }
}
