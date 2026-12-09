using UnityModManagerNet;
using UnityEngine;

namespace NeoEditor
{
    /// <summary>
    /// UMM 设置（保存为 Mods/NeoEditor/Settings.xml）。
    /// 只放"跨会话需要记住"的东西；一次性的 UI 状态不要放进来。
    /// </summary>
    public class Settings : UnityModManager.ModSettings
    {
        /// <summary>进入编辑器时是否自动显示悬浮面板。</summary>
        public bool ShowPanel = true;

        /// <summary>面板显隐热键（默认 F8）。</summary>
        public KeyCode Hotkey = KeyCode.F8;

        /// <summary>是否以"收起"状态启动（只显示小标志）。</summary>
        public bool Collapsed = false;

        /// <summary>收起后是否显示可拖动的蓝色小标志。</summary>
        public bool ShowFloatingButton = true;

        /// <summary>小标志的位置。</summary>
        public float BadgeX = 24f;
        public float BadgeY = 220f;

        /// <summary>面板位置与尺寸（屏幕像素，左上角原点）。</summary>
        public float PanelX = 60f;
        public float PanelY = 80f;
        public float PanelWidth = 780f;
        public float PanelHeight = 560f;

        /// <summary>界面语言：true = 简体中文，false = English。</summary>
        public bool Chinese = true;

        // ---- 角度标注（高级轨道模块） ----
        public int LabelFontSize = 64;
        public bool LabelShadow = true;
        public float LabelR = 0.2f;
        public float LabelG = 0.78f;
        public float LabelB = 0.72f;

        public Color LabelColorValue
        {
            get { return new Color(LabelR, LabelG, LabelB, 1f); }
        }

        /// <summary>候选列表是否同时列出挂在该层上的装饰物。</summary>
        public bool IncludeDecorations = true;

        public override void Save(UnityModManager.ModEntry modEntry)
        {
            UnityModManager.ModSettings.Save<Settings>(this, modEntry);
        }
    }
}
