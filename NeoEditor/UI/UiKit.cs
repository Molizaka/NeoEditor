using NeoEditor.Core;
using UnityEngine;

namespace NeoEditor.UI
{
    /// <summary>面板里复用的小控件。输入框统一用 neo_ 前缀的 control name，便于判定"正在输入"。</summary>
    internal static class UiKit
    {
        internal const string ControlPrefix = "neo_";

        // ---------------- 结构 ----------------

        internal static void Section(string text)
        {
            GUILayout.Space(2f);
            GUILayout.Label(text, UITheme.Section);
        }

        internal static void Divider()
        {
            GUILayout.Box(GUIContent.none, UITheme.Divider, GUILayout.Height(1f), GUILayout.ExpandWidth(true));
        }

        internal static void Hint(string text)
        {
            GUILayout.Label(text, UITheme.Hint);
        }

        internal static void Title(string text)
        {
            Section(text);
        }

        // ---------------- "标签 ←→ 值" 行 ----------------

        internal static void Row(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, UITheme.Hint);
            GUILayout.FlexibleSpace();
            GUILayout.Label(value, UITheme.Value);
            GUILayout.EndHorizontal();
        }

        internal static void Row(string label, string value, Color valueColor)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, UITheme.Hint);
            GUILayout.FlexibleSpace();

            GUIStyle style = new GUIStyle(UITheme.Value);
            style.normal.textColor = valueColor;
            GUILayout.Label(value, style);
            GUILayout.EndHorizontal();
        }

        /// <summary>整行可点的"标签 — 开/关"循环行（原模组的 AddCycleRow）。</summary>
        internal static bool Cycle(string label, bool value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, UITheme.Hint);

            GUILayout.FlexibleSpace();

            bool clicked = GUILayout.Button(
                value ? L.T("开启", "ON") : L.T("关闭", "OFF"),
                value ? UITheme.SegmentOn : UITheme.SegmentOff,
                GUILayout.Width(56f),
                GUILayout.Height(22f));

            GUILayout.EndHorizontal();
            return clicked ? !value : value;
        }

        // ---------------- 按钮 ----------------

        internal static bool Primary(string text, float height = 36f)
        {
            GUILayout.Space(4f);
            bool clicked = GUILayout.Button(text, UITheme.SegmentOn, GUILayout.Height(height));
            return clicked;
        }

        internal static bool Button(string text, float height = 24f)
        {
            return GUILayout.Button(text, UITheme.SmallButton, GUILayout.Height(height));
        }

        internal static bool Ghost(string text, float width = 0f)
        {
            return width > 0f
                ? GUILayout.Button(text, UITheme.SmallButton, GUILayout.Width(width), GUILayout.Height(24f))
                : GUILayout.Button(text, UITheme.SmallButton, GUILayout.Height(24f));
        }

        internal static bool PrimaryButton(string text, float height = 32f)
        {
            return Primary(text, height);
        }

        /// <summary>分段选择器（药丸组）：返回点击后的值（未点击返回 current）。</summary>
        internal static int Segment(int current, string[] labels, float itemWidth)
        {
            GUILayout.BeginHorizontal();
            int result = current;
            for (int i = 0; i < labels.Length; i++)
            {
                bool active = i == current;
                if (GUILayout.Button(labels[i], active ? UITheme.SegmentOn : UITheme.SegmentOff,
                        GUILayout.Width(itemWidth), GUILayout.Height(24f)))
                {
                    result = i;
                }
            }

            GUILayout.EndHorizontal();
            return result;
        }

        // ---------------- 输入 ----------------

        internal static string TextField(string controlName, string value, float width)
        {
            GUI.SetNextControlName(ControlPrefix + controlName);
            return GUILayout.TextField(value ?? string.Empty, UITheme.TextField, GUILayout.Width(width), GUILayout.Height(22f));
        }

        internal static string TextField(string controlName, string value)
        {
            GUI.SetNextControlName(ControlPrefix + controlName);
            return GUILayout.TextField(value ?? string.Empty, UITheme.TextField, GUILayout.Height(22f));
        }

        /// <summary>"标签 输入框" 的一行（值右对齐到输入框）。</summary>
        internal static string FieldRow(string label, string controlName, string value, float fieldWidth = 72f)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, UITheme.Hint);
            GUILayout.FlexibleSpace();
            value = TextField(controlName, value, fieldWidth);
            GUILayout.EndHorizontal();
            return value;
        }

        internal static bool Toggle(bool value, string label, float width = 0f)
        {
            return width > 0f
                ? GUILayout.Toggle(value, label, UITheme.Toggle, GUILayout.Width(width))
                : GUILayout.Toggle(value, label, UITheme.Toggle);
        }

        // ---------------- 工具 ----------------

        internal static bool IsEditingText
        {
            get
            {
                string focused = GUI.GetNameOfFocusedControl();
                return !string.IsNullOrEmpty(focused) && focused.StartsWith(ControlPrefix);
            }
        }

        internal static bool TryParseDouble(string text, out double value)
        {
            return double.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        internal static bool TryParseInt(string text, out int value)
        {
            return int.TryParse(text, System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out value);
        }

        internal static string Num(double value)
        {
            return value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
