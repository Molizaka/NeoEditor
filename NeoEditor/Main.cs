using NeoEditor.Core;
using UnityModManagerNet;
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NeoEditor
{
    /// <summary>
    /// UMM 入口（Info.json 的 EntryMethod = NeoEditor.Main.Load）。
    /// 加载顺序在 ADOStartup.Startup 之前，因此这里只做"准备"，
    /// 真正挂载面板在 Harmony Postfix scnEditor.Start 里做。
    /// </summary>
    public static class Main
    {
        internal static UnityModManager.ModEntry ModEntry { get; private set; }
        internal static Settings Settings { get; private set; }
        internal static Harmony HarmonyInstance { get; private set; }

        /// <summary>UMM 里开关模组时置位，所有补丁都用它做总开关。</summary>
        internal static bool Enabled;

        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            ModEntry = modEntry;
            Log.Init(modEntry);

            try
            {
                Settings = UnityModManager.ModSettings.Load<Settings>(modEntry);
            }
            catch (Exception ex)
            {
                Log.Exception("读取 Settings.xml 失败，回退到默认设置", ex);
                Settings = new Settings();
            }

            // 从旧版（窄面板）升级上来时，把窗口尺寸拉到新布局的最小值，避免"大窗口"变小窗
            if (Settings.PanelWidth < 620f) Settings.PanelWidth = 780f;
            if (Settings.PanelHeight < 420f) Settings.PanelHeight = 560f;

            L.Chinese = Settings.Chinese;

            modEntry.OnToggle = OnToggle;
            modEntry.OnGUI = OnGUI;
            modEntry.OnSaveGUI = OnSaveGUI;
            modEntry.OnUnload = OnUnload;

            try
            {
                HarmonyInstance = new Harmony(modEntry.Info.Id);
                Assembly self = typeof(Main).Assembly;
                HarmonyInstance.PatchAll(self);
                Patches.Patch_UserIsEditingAnInputField.Apply(HarmonyInstance);
                Enabled = true;
                Log.Info("NeoEditor " + modEntry.Info.Version + " loaded, patches applied.");
            }
            catch (Exception ex)
            {
                Log.Exception("Harmony 补丁应用失败", ex);
                return false;
            }

            return true;
        }

        private static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
        {
            Enabled = value;
            if (!value)
            {
                PanelHost.Destroy();
            }
            else if (scnEditor.instance != null)
            {
                // 已经在编辑器里（例如运行中重新启用），立刻补挂面板
                PanelHost.Attach(scnEditor.instance);
            }

            Log.Info("NeoEditor " + (value ? "enabled" : "disabled") + ".");
            return true;
        }

        private static bool OnUnload(UnityModManager.ModEntry modEntry)
        {
            Enabled = false;
            PanelHost.Destroy();
            if (HarmonyInstance != null)
            {
                HarmonyInstance.UnpatchAll(HarmonyInstance.Id);
                HarmonyInstance = null;
            }

            Log.Info("NeoEditor unloaded.");
            return true;
        }

        private static void OnSaveGUI(UnityModManager.ModEntry modEntry)
        {
            if (Settings != null) Settings.Save(modEntry);
        }

        /// <summary>
        /// UMM 设置页。这里用英文：UMM 自身的 IMGUI 皮肤没有中文字形，
        /// 中文只出现在游戏内悬浮面板（那边会加载系统中文字体）。
        /// </summary>
        private static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            GUILayout.BeginVertical();
            GUILayout.Label("NeoEditor " + modEntry.Info.Version + "  (shape multiply / batch edit)");
            GUILayout.Space(6f);

            bool show = GUILayout.Toggle(Settings.ShowPanel, " Show floating panel when entering the editor");
            if (show != Settings.ShowPanel)
            {
                Settings.ShowPanel = show;
                PanelWindow window = PanelWindow.Instance;
                if (window != null && show) window.Show();
            }

            GUILayout.Space(6f);
            GUILayout.Label("Panel size (also draggable from the bottom-right corner)");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Width", GUILayout.Width(60f));
            float width = GUILayout.HorizontalSlider(Settings.PanelWidth, 320f, 900f, GUILayout.Width(200f));
            GUILayout.Label(Mathf.RoundToInt(width).ToString(), GUILayout.Width(40f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Height", GUILayout.Width(60f));
            float height = GUILayout.HorizontalSlider(Settings.PanelHeight, 300f, 950f, GUILayout.Width(200f));
            GUILayout.Label(Mathf.RoundToInt(height).ToString(), GUILayout.Width(40f));
            GUILayout.EndHorizontal();

            if (!Mathf.Approximately(width, Settings.PanelWidth) || !Mathf.Approximately(height, Settings.PanelHeight))
            {
                Settings.PanelWidth = Mathf.Round(width);
                Settings.PanelHeight = Mathf.Round(height);
                PanelWindow window = PanelWindow.Instance;
                if (window != null) window.ApplySettings();
            }

            bool floating = GUILayout.Toggle(Settings.ShowFloatingButton, " Show the blue badge when the panel is collapsed");
            Settings.ShowFloatingButton = floating;

            bool collapsed = GUILayout.Toggle(Settings.Collapsed, " Start collapsed (badge only)");
            Settings.Collapsed = collapsed;

            GUILayout.Space(6f);
            GUILayout.Label("Toggle hotkey: " + Settings.Hotkey);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("F7", GUILayout.Width(60f))) Settings.Hotkey = KeyCode.F7;
            if (GUILayout.Button("F8", GUILayout.Width(60f))) Settings.Hotkey = KeyCode.F8;
            if (GUILayout.Button("F9", GUILayout.Width(60f))) Settings.Hotkey = KeyCode.F9;
            if (GUILayout.Button("F10", GUILayout.Width(60f))) Settings.Hotkey = KeyCode.F10;
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            bool chinese = GUILayout.Toggle(Settings.Chinese, " 中文界面 (Chinese UI)");
            if (chinese != Settings.Chinese)
            {
                Settings.Chinese = chinese;
                L.Chinese = chinese;
            }

            bool includeDecorations = GUILayout.Toggle(Settings.IncludeDecorations, " List tile-attached decorations as candidates");
            Settings.IncludeDecorations = includeDecorations;

            GUILayout.Space(8f);
            if (GUILayout.Button("Reset panel position/size"))
            {
                Settings.PanelX = 40f;
                Settings.PanelY = 90f;
                Settings.PanelWidth = 360f;
                Settings.PanelHeight = 560f;
                PanelWindow window = PanelWindow.Instance;
                if (window != null) window.ApplySettings();
            }

            GUILayout.Space(8f);
            GUILayout.Label("Angle label style (Advanced tab)");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Size", GUILayout.Width(80f));
            Settings.LabelFontSize = Mathf.RoundToInt(
                GUILayout.HorizontalSlider(Settings.LabelFontSize, 24f, 110f, GUILayout.Width(220f)));
            GUILayout.Label(Settings.LabelFontSize.ToString(), GUILayout.Width(36f));
            GUILayout.EndHorizontal();

            Settings.LabelShadow = GUILayout.Toggle(Settings.LabelShadow, " Text shadow");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Color", GUILayout.Width(80f));
            Settings.LabelR = GUILayout.HorizontalSlider(Settings.LabelR, 0f, 1f, GUILayout.Width(70f));
            Settings.LabelG = GUILayout.HorizontalSlider(Settings.LabelG, 0f, 1f, GUILayout.Width(70f));
            Settings.LabelB = GUILayout.HorizontalSlider(Settings.LabelB, 0f, 1f, GUILayout.Width(70f));
            GUILayout.EndHorizontal();

            GUILayout.Space(8f);
            GUILayout.Label("Shape tab: select 2+ consecutive tiles, pick BPM / multiplier / angle, press the button.");
            GUILayout.Label("Batch tab: click a tile, tick its events, repeat, then delete them in one undo step.");
            GUILayout.EndVertical();
        }
    }
}
