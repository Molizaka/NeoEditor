using UnityEngine;

namespace NeoEditor.Core
{
    /// <summary>
    /// 功能模块接口（阶段 3 的框架雏形，先服务于"轨道相乘 / 创建形状"）。
    ///
    /// 约定：
    /// - OnEditorStart 在 scnEditor.Start 之后调用一次，此时所有面板字段可用；
    /// - Draw 在面板的 OnGUI 里被调用，模块自己负责 GUILayout 布局；
    /// - 模块之间不互相引用，只通过 ModuleHost 共享 scnEditor。
    /// </summary>
    internal interface IEditorModule
    {
        /// <summary>稳定标识（用于设置保存、日志）。</summary>
        string Id { get; }

        /// <summary>面板页签显示名（已本地化）。</summary>
        string DisplayName { get; }

        void OnEditorStart(scnEditor editor);

        void Draw();

        /// <summary>切到别的页签 / 收起面板 / 开始试玩时调用：收起本模块的预览等临时对象。</summary>
        void OnDeactivate();

        void OnEditorClose();
    }

    /// <summary>极简本地化：中文优先，英文兜底。没有 key 表，调用处直接写双语。</summary>
    internal static class L
    {
        internal static bool Chinese = true;

        internal static string T(string zh, string en)
        {
            return Chinese ? zh : en;
        }

        internal static void DetectFromSystem()
        {
            SystemLanguage lang = Application.systemLanguage;
            Chinese = lang == SystemLanguage.Chinese
                      || lang == SystemLanguage.ChineseSimplified
                      || lang == SystemLanguage.ChineseTraditional;
        }
    }
}
