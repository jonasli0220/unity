using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Dragon.UI.TalentTree.Editor
{
    public enum TalentTreeLineResolution
    {
        Full = 0,
        Half = 1,
        Quarter = 2
    }

    public enum TalentTreeGuideMode
    {
        SixSectors = 0,
        Horizontal1080 = 1
    }

    public static class TalentTreeHorizontalCanvas
    {
        public const float Height = 1080f;
        public const float SafeInset = 120f;
        public const float HalfHeight = Height * 0.5f;
        public const float SafeHalfHeight = HalfHeight - SafeInset;
    }

    [Serializable]
    public sealed class TalentTreeNodeLayout
    {
        public string key;
        public Vector2 position;
        public Sprite icon;
    }

    [Serializable]
    public sealed class TalentTreeEdgeLayout
    {
        public string fromKey;
        public string toKey;
        public Vector2 fromHandle;
        public Vector2 toHandle;
    }

    public sealed class TalentTreeLayout : ScriptableObject
    {
        public TalentTreeDefinition definition;
        public TalentTreeGuideMode guideMode = TalentTreeGuideMode.SixSectors;
        [FormerlySerializedAs("showAlignmentReference")]
        public bool showAlignmentGrid = true;
        [FormerlySerializedAs("alignmentReferenceScale"), Range(0.1f, 4f)]
        public float alignmentGridScale = 1f;
        [FormerlySerializedAs("alignmentReferenceOffset")]
        public Vector2 alignmentGridOffset = Vector2.zero;
        [FormerlySerializedAs("alignmentReferenceOpacity"), Range(0f, 1f)]
        public float alignmentGridOpacity = 0.8f;
        [HideInInspector] public float boardSize = 4096f; // Legacy migration value; export sizes itself from content.
        [Min(24f)] public float smallNodeSize = 72f;
        [Min(32f)] public float coreNodeSize = 124f;
        [Min(1f)] public float lineWidth = 5f;
        public TalentTreeLineResolution lineTextureResolution = TalentTreeLineResolution.Full;
        public Color lineColor = new Color(0.65f, 0.55f, 0.36f, 1f);
        [Min(0.1f)] public float activeLineWidthMultiplier = 1.25f;
        public Color activeLineColor = new Color(1f, 0.8f, 0.35f, 1f);
        public Color smallFillColor = new Color(0.12f, 0.2f, 0.29f, 1f);
        public Color coreFillColor = new Color(0.25f, 0.18f, 0.24f, 1f);
        public Color nodeRimColor = new Color(0.71f, 0.59f, 0.37f, 1f);
        public Sprite smallFrame;
        public Sprite coreFrame;
        public List<TalentTreeNodeLayout> nodes = new List<TalentTreeNodeLayout>();
        public List<TalentTreeEdgeLayout> edges = new List<TalentTreeEdgeLayout>();

        public TalentTreeNodeLayout FindNode(string key) => nodes.Find(node => node != null && node.key == key);
        public TalentTreeEdgeLayout FindEdge(string fromKey, string toKey) =>
            edges.Find(edge => edge != null && edge.fromKey == fromKey && edge.toKey == toKey);

        public float LineTextureScale => lineTextureResolution == TalentTreeLineResolution.Half ? 0.5f :
            lineTextureResolution == TalentTreeLineResolution.Quarter ? 0.25f : 1f;
    }
}
