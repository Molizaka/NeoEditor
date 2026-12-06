using System.Collections.Generic;
using ADOFAI;
using UnityEngine;

namespace NeoEditor.Modules.TrackAdvanced
{
    internal sealed class AngleLabel
    {
        internal GameObject Root;
        internal TextMesh Text;
        internal TextMesh Shadow;
    }

    /// <summary>
    /// 轨道角度标注（移植自 AdvancedTrackEditor 的 TextMesh 方案）。
    /// 世界空间 TextMesh，跟着格子位置走，排序取格子上 SpriteRenderer 的层 +80。
    /// </summary>
    internal static class AngleLabels
    {
        /// <summary>"显示全部" 时的上限，避免上万格时创建几万个 TextMesh 卡死。</summary>
        private const int MaxLabels = 800;

        private static GameObject _root;
        private static Font _font;
        private static readonly Dictionary<int, AngleLabel> Labels = new Dictionary<int, AngleLabel>();

        internal static int Count
        {
            get { return Labels.Count; }
        }

        internal static bool Capped
        {
            get { return _capped; }
        }

        private static bool _capped;

        internal static void Refresh(
            scnEditor editor,
            List<scrFloor> selected,
            bool showSelected,
            bool showAll,
            int fontSize,
            Color color,
            bool shadow)
        {
            if (editor == null || (!showSelected && !showAll))
            {
                Clear();
                return;
            }

            List<scrFloor> source = selected;
            if (showAll && scrLevelMaker.instance != null)
            {
                source = scrLevelMaker.instance.listFloors;
            }

            if (_root == null) _root = new GameObject("NeoEditorAngleLabels");

            _capped = false;
            HashSet<int> desired = new HashSet<int>();

            for (int i = 0; i < source.Count; i++)
            {
                scrFloor floor = source[i];
                if (floor == null || floor.nextfloor == null || floor.midSpin) continue;

                if (desired.Count >= MaxLabels)
                {
                    _capped = true;
                    break;
                }

                desired.Add(floor.seqID);

                AngleLabel label;
                if (!Labels.TryGetValue(floor.seqID, out label) || label.Root == null)
                {
                    label = Create(floor.seqID);
                    Labels[floor.seqID] = label;
                }

                Update(label, floor, fontSize, color, shadow, showAll);
            }

            if (Labels.Count > desired.Count)
            {
                List<int> stale = new List<int>();
                foreach (KeyValuePair<int, AngleLabel> pair in Labels)
                {
                    if (!desired.Contains(pair.Key)) stale.Add(pair.Key);
                }

                for (int i = 0; i < stale.Count; i++)
                {
                    AngleLabel label = Labels[stale[i]];
                    if (label.Root != null) Object.Destroy(label.Root);
                    Labels.Remove(stale[i]);
                }
            }
        }

        internal static void Clear()
        {
            foreach (KeyValuePair<int, AngleLabel> pair in Labels)
            {
                if (pair.Value.Root != null) Object.Destroy(pair.Value.Root);
            }

            Labels.Clear();

            if (_root != null)
            {
                Object.Destroy(_root);
                _root = null;
            }

            _capped = false;
        }

        private static AngleLabel Create(int seqId)
        {
            GameObject root = new GameObject("Angle_" + seqId);
            root.transform.SetParent(_root.transform, false);

            AngleLabel label = new AngleLabel();
            label.Root = root;
            label.Shadow = CreateWorldText(root.transform, new Color(0.02f, 0.025f, 0.03f, 0.95f), 0);
            label.Text = CreateWorldText(root.transform, Color.white, 1);
            return label;
        }

        private static void Update(AngleLabel label, scrFloor floor, int fontSize, Color color, bool shadow, bool showAll)
        {
            string text = TrackOps.Format(TrackOps.GetTravelAngle(floor)) + "°";
            label.Text.text = text;
            label.Shadow.text = text;

            float size = Mathf.Clamp(fontSize, 24, 110) / 750f;
            label.Text.characterSize = size;
            label.Shadow.characterSize = size;
            label.Text.color = color;
            label.Shadow.gameObject.SetActive(shadow);
            label.Shadow.transform.localPosition = new Vector3(size * 0.4f, -size * 0.4f, 0f);

            label.Root.transform.position = floor.transform.position + new Vector3(0f, 0f, -2f);

            SpriteRenderer sprite = floor.GetComponentInChildren<SpriteRenderer>();
            if (sprite != null)
            {
                MeshRenderer[] renderers = label.Root.GetComponentsInChildren<MeshRenderer>();
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].sortingLayerID = sprite.sortingLayerID;
                    renderers[i].sortingOrder = sprite.sortingOrder + 80;
                }
            }
        }

        private static TextMesh CreateWorldText(Transform parent, Color color, int orderOffset)
        {
            GameObject go = new GameObject("Text", typeof(TextMesh));
            go.transform.SetParent(parent, false);

            TextMesh text = go.GetComponent<TextMesh>();
            text.font = EnsureFont();
            text.fontSize = 64;
            text.characterSize = 64f / 750f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontStyle = FontStyle.Normal;
            text.color = color;

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = text.font.material;
            renderer.sortingOrder = 3000 + orderOffset;
            return text;
        }

        private static Font EnsureFont()
        {
            if (_font == null)
            {
                _font = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 18);
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            return _font;
        }
    }
}
