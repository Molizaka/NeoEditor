using UnityEngine;

namespace NeoEditor.UI
{
    /// <summary>
    /// 运行时 IMGUI 主题：深色底 + 浅蓝强调的简约风格。
    /// 卡片分区、细边框、行内"标签 ←→ 值"，只有主操作是实心色块。
    /// 所有 GUIStyle 都是新建的，不修改全局 GUI.skin。
    /// </summary>
    internal static class UITheme
    {
        internal static GUIStyle Window;
        internal static GUIStyle Label;
        internal static GUIStyle Section;
        internal static GUIStyle Hint;
        internal static GUIStyle Value;
        internal static GUIStyle Box;
        internal static GUIStyle Row;
        internal static GUIStyle RowSelected;
        internal static GUIStyle RowLabel;
        internal static GUIStyle SmallButton;
        internal static GUIStyle DangerButton;
        internal static GUIStyle Toggle;
        internal static GUIStyle TabOn;
        internal static GUIStyle TabOff;
        internal static GUIStyle SegmentOn;
        internal static GUIStyle SegmentOff;
        internal static GUIStyle TextField;
        internal static GUIStyle Divider;
        internal static GUIStyle FloatButton;
        internal static GUIStyle Sidebar;
        internal static GUIStyle SidebarOn;
        internal static GUIStyle SidebarOff;
        internal static GUIStyle VDivider;
        internal static GUIStyle Badge;

        internal static Font UiFont;
        internal static Texture2D GripTexture;
        internal static Texture2D BadgeTexture;

        // 深色 + 浅蓝
        internal static readonly Color TextMain = new Color32(230, 234, 239, 255);
        internal static readonly Color TextDim = new Color32(138, 147, 160, 255);
        internal static readonly Color AccentColor = new Color32(90, 169, 230, 255);
        internal static readonly Color AccentSoft = new Color32(34, 48, 63, 255);
        internal static readonly Color DangerColor = new Color32(198, 90, 84, 255);

        private static Texture2D _panel;
        private static Texture2D _surface;
        private static Texture2D _field;
        private static Texture2D _accent;
        private static Texture2D _ghost;
        private static Texture2D _ghostHover;
        private static Texture2D _ghostActive;
        private static Texture2D _rowHover;
        private static Texture2D _rowActive;
        private static Texture2D _selected;
        private static Texture2D _danger;
        private static Texture2D _dangerHover;
        private static Texture2D _line;
        private static Texture2D _clear;
        private static Texture2D _sideBg;
        private static Texture2D _sideOn;
        private static Texture2D _sideOff;
        private static Texture2D _vline;

        internal static void Ensure()
        {
            if (Window != null) return;

            UiFont = LoadCjkFont();

            _panel = Rounded(64, 12, new Color32(18, 21, 26, 252), new Color32(44, 51, 61, 255), 1f);
            _surface = Rounded(48, 10, new Color32(27, 31, 38, 255), new Color32(38, 45, 54, 255), 1f);
            _field = Rounded(32, 8, new Color32(32, 37, 45, 255), new Color32(46, 53, 63, 255), 1f);
            _accent = Rounded(32, 8, new Color32(90, 169, 230, 255), new Color32(118, 190, 244, 255), 1f);
            _ghost = Rounded(32, 8, new Color32(31, 36, 43, 255), new Color32(46, 53, 63, 255), 1f);
            _ghostHover = Rounded(32, 8, new Color32(40, 47, 57, 255), new Color32(62, 72, 85, 255), 1f);
            _ghostActive = Rounded(32, 8, new Color32(26, 31, 38, 255), new Color32(46, 53, 63, 255), 1f);
            _rowHover = Rounded(32, 6, new Color32(255, 255, 255, 14), new Color32(0, 0, 0, 0), 0f);
            _rowActive = Rounded(32, 6, new Color32(90, 169, 230, 40), new Color32(0, 0, 0, 0), 0f);
            _selected = Rounded(32, 6, new Color32(34, 48, 63, 255), new Color32(51, 80, 107, 255), 1f);
            _danger = Rounded(32, 8, new Color32(140, 60, 56, 255), new Color32(166, 74, 68, 255), 1f);
            _dangerHover = Rounded(32, 8, new Color32(166, 74, 68, 255), new Color32(190, 92, 86, 255), 1f);
            _line = Flat(4, new Color32(38, 44, 52, 255));
            _clear = Flat(4, new Color32(0, 0, 0, 0));
            GripTexture = MakeGrip(18);
            _sideBg = Rounded(40, 10, new Color32(22, 26, 32, 255), new Color32(38, 45, 54, 255), 1f);
            _sideOn = Rounded(32, 8, new Color32(56, 132, 208, 255), new Color32(86, 166, 232, 255), 1f);
            _sideOff = Rounded(32, 8, new Color32(0, 0, 0, 0), new Color32(0, 0, 0, 0), 0f);
            _vline = Flat(4, new Color32(38, 44, 52, 255));
            BadgeTexture = GradientBadge(72, 18, new Color32(86, 176, 244, 255), new Color32(36, 104, 198, 255), new Color32(140, 205, 255, 255));

            Window = MakeStyle(GUI.skin.window, _panel, _panel, _panel, TextMain, 13);
            Window.border = new RectOffset(12, 12, 32, 12);
            Window.padding = new RectOffset(14, 14, 32, 12);
            Window.alignment = TextAnchor.UpperLeft;
            Window.fontStyle = FontStyle.Bold;

            Section = MakeStyle(GUI.skin.label, null, null, null, AccentColor, 10);
            Section.fontStyle = FontStyle.Bold;

            Label = MakeStyle(GUI.skin.label, null, null, null, TextMain, 13);
            Hint = MakeStyle(GUI.skin.label, null, null, null, TextDim, 11);
            Hint.wordWrap = true;

            Value = MakeStyle(GUI.skin.label, null, null, null, TextMain, 12);
            Value.alignment = TextAnchor.MiddleRight;

            Box = MakeStyle(GUI.skin.box, _surface, _surface, _surface, TextMain, 12);
            Box.border = new RectOffset(10, 10, 10, 10);
            Box.padding = new RectOffset(8, 8, 6, 6);

            Row = MakeStyle(GUI.skin.button, _clear, _rowHover, _rowActive, TextMain, 12);
            Row.border = new RectOffset(6, 6, 6, 6);
            Row.alignment = TextAnchor.MiddleLeft;
            Row.padding = new RectOffset(8, 6, 3, 3);

            RowSelected = MakeStyle(GUI.skin.button, _selected, _selected, _selected, TextMain, 12);
            RowSelected.border = new RectOffset(6, 6, 6, 6);
            RowSelected.alignment = TextAnchor.MiddleLeft;
            RowSelected.padding = new RectOffset(8, 6, 3, 3);

            RowLabel = MakeStyle(GUI.skin.label, null, null, null, TextMain, 12);

            SmallButton = MakeStyle(GUI.skin.button, _ghost, _ghostHover, _ghostActive, TextMain, 12);
            SmallButton.border = new RectOffset(8, 8, 8, 8);
            SmallButton.padding = new RectOffset(6, 6, 3, 3);

            DangerButton = MakeStyle(GUI.skin.button, _danger, _dangerHover, _danger, Color.white, 13);
            DangerButton.border = new RectOffset(8, 8, 8, 8);
            DangerButton.fontStyle = FontStyle.Bold;

            TabOn = MakeStyle(GUI.skin.button, _clear, _clear, _clear, AccentColor, 13);
            TabOn.border = new RectOffset(4, 4, 4, 4);
            TabOn.fontStyle = FontStyle.Bold;

            TabOff = MakeStyle(GUI.skin.button, _clear, _clear, _clear, TextDim, 13);
            TabOff.border = new RectOffset(4, 4, 4, 4);

            SegmentOn = MakeStyle(GUI.skin.button, _accent, _accent, _accent, Color.white, 12);
            SegmentOn.border = new RectOffset(8, 8, 8, 8);
            SegmentOn.padding = new RectOffset(4, 4, 2, 2);
            SegmentOn.fontStyle = FontStyle.Bold;

            SegmentOff = MakeStyle(GUI.skin.button, _ghost, _ghostHover, _ghostActive, TextDim, 12);
            SegmentOff.border = new RectOffset(8, 8, 8, 8);
            SegmentOff.padding = new RectOffset(4, 4, 2, 2);

            TextField = MakeStyle(GUI.skin.textField, _field, _field, _field, TextMain, 12);
            TextField.border = new RectOffset(8, 8, 8, 8);
            TextField.padding = new RectOffset(8, 8, 4, 4);
            TextField.alignment = TextAnchor.MiddleLeft;

            Divider = MakeStyle(GUI.skin.box, _line, _line, _line, TextDim, 1);
            Divider.border = new RectOffset(0, 0, 0, 0);
            Divider.margin = new RectOffset(0, 0, 6, 6);

            Toggle = new GUIStyle(GUI.skin.toggle);
            Toggle.font = UiFont;
            Toggle.fontSize = 12;

            FloatButton = MakeStyle(GUI.skin.button, _accent, _accent, _accent, Color.white, 16);
            FloatButton.border = new RectOffset(10, 10, 10, 10);
            FloatButton.fontStyle = FontStyle.Bold;

            Sidebar = MakeStyle(GUI.skin.box, _sideBg, _sideBg, _sideBg, TextMain, 12);
            Sidebar.border = new RectOffset(10, 10, 10, 10);
            Sidebar.padding = new RectOffset(6, 6, 6, 6);

            SidebarOn = MakeStyle(GUI.skin.button, _sideOn, _sideOn, _sideOn, Color.white, 13);
            SidebarOn.border = new RectOffset(8, 8, 8, 8);
            SidebarOn.fontStyle = FontStyle.Bold;
            SidebarOn.alignment = TextAnchor.MiddleLeft;
            SidebarOn.padding = new RectOffset(14, 8, 4, 4);

            SidebarOff = MakeStyle(GUI.skin.button, _sideOff, _rowHover, _rowActive, TextDim, 13);
            SidebarOff.border = new RectOffset(8, 8, 8, 8);
            SidebarOff.alignment = TextAnchor.MiddleLeft;
            SidebarOff.padding = new RectOffset(14, 8, 4, 4);

            VDivider = MakeStyle(GUI.skin.box, _vline, _vline, _vline, TextDim, 1);
            VDivider.border = new RectOffset(0, 0, 0, 0);
            VDivider.margin = new RectOffset(0, 0, 0, 0);

            Badge = MakeStyle(GUI.skin.box, BadgeTexture, BadgeTexture, BadgeTexture, Color.white, 22);
            Badge.border = new RectOffset(18, 18, 18, 18);
            Badge.fontStyle = FontStyle.Bold;
            Badge.alignment = TextAnchor.MiddleCenter;
        }

        private static GUIStyle MakeStyle(
            GUIStyle baseStyle, Texture2D normal, Texture2D hover, Texture2D active, Color textColor, int fontSize)
        {
            GUIStyle style = new GUIStyle(baseStyle);
            style.font = UiFont;
            style.fontSize = fontSize;
            style.richText = false;
            style.clipping = TextClipping.Clip;

            style.normal = MakeState(normal, textColor);
            style.hover = MakeState(hover, textColor);
            style.active = MakeState(active, textColor);
            style.focused = MakeState(normal, textColor);
            style.onNormal = style.normal;
            style.onHover = style.hover;
            style.onActive = style.active;
            style.onFocused = style.focused;
            return style;
        }

        private static GUIStyleState MakeState(Texture2D background, Color textColor)
        {
            GUIStyleState state = new GUIStyleState();
            state.background = background;
            state.textColor = textColor;
            return state;
        }

        /// <summary>右下角缩放把手的斜纹贴图。</summary>
        private static Texture2D MakeGrip(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color32 line = new Color32(106, 122, 140, 255);
            Color32[] pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(0, 0, 0, 0);

            for (int i = 0; i < size; i++)
            {
                int x = size - 1 - i;
                int y = i;
                for (int t = 0; t < 2; t++)
                {
                    int px = x - t * 3;
                    if (px >= 0 && px < size && y >= 0 && y < size)
                    {
                        pixels[y * size + px] = line;
                    }

                    int py = y - t * 3;
                    if (py >= 0 && py < size && px >= 0 && px < size)
                    {
                        pixels[py * size + px] = line;
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Font LoadCjkFont()
        {
            try
            {
                Font font = UnityEngine.Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC" }, 14);
                if (font != null) return font;
            }
            catch (System.Exception)
            {
                // 系统字体不可用时回退内置字体
            }

            return null;
        }

        private static Texture2D Flat(int size, Color32 color)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>竖直渐变的圆角纹理（用于收起后的小标志）。</summary>
        private static Texture2D GradientBadge(int size, int radius, Color32 top, Color32 bottom, Color32 border)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float t = (float)y / (size - 1);
                Color32 fill = Color32.Lerp(bottom, top, t);

                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(radius - x, 0);
                    dx = Mathf.Max(dx, x - (size - 1 - radius));
                    float dy = Mathf.Max(radius - y, 0);
                    dy = Mathf.Max(dy, y - (size - 1 - radius));
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha = Mathf.Clamp01(radius - distance + 0.5f);
                    if (alpha <= 0.001f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color32 color = (radius - distance) < 1.2f ? border : fill;
                    color.a = (byte)Mathf.RoundToInt(color.a * alpha);
                    pixels[y * size + x] = color;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Texture2D Rounded(int size, int radius, Color32 fill, Color32 border, float borderWidth)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(radius - x, 0);
                    dx = Mathf.Max(dx, x - (size - 1 - radius));
                    float dy = Mathf.Max(radius - y, 0);
                    dy = Mathf.Max(dy, y - (size - 1 - radius));
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha = Mathf.Clamp01(radius - distance + 0.5f);
                    if (alpha <= 0.001f)
                    {
                        pixels[y * size + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    Color32 color = (radius - distance) < borderWidth ? border : fill;
                    color.a = (byte)Mathf.RoundToInt(color.a * alpha);
                    pixels[y * size + x] = color;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
