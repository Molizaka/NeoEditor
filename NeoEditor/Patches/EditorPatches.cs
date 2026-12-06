using System;
using HarmonyLib;
using UnityEngine;

namespace NeoEditor.Patches
{
    /// <summary>
    /// 注入点 1：scnEditor.Start（private）。
    /// 这里所有编辑器组件（levelEventsPanel / propertyControl* / decPivot）都已就绪，
    /// keybindManager 也已创建，是挂载模组 UI 的最早安全时机。
    /// </summary>
    [HarmonyPatch(typeof(scnEditor), "Start")]
    public static class Patch_scnEditor_Start
    {
        [HarmonyPostfix]
        private static void Postfix(scnEditor __instance)
        {
            if (!Main.Enabled) return;
            try
            {
                PanelHost.Attach(__instance);
            }
            catch (Exception ex)
            {
                Log.Exception("挂载 NeoEditor 面板失败", ex);
            }
        }
    }

    /// <summary>
    /// 预览注入点 1：scnEditor.Awake —— 进入编辑器场景时清掉上一次残留的预览对象。
    /// </summary>
    [HarmonyPatch(typeof(scnEditor), "Awake")]
    internal static class Patch_scnEditor_Awake
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            NeoEditor.Modules.MagicShape.ShapePreview.Playing = false;
            NeoEditor.Modules.MagicShape.ShapePreview.Enabled = false;
            NeoEditor.Modules.MagicShape.ShapePreview.ClearFakeFloors();
        }
    }

    /// <summary>
    /// 预览注入点 2：scrLevelMaker.MakeLevel —— 每次重建轨道后重画预览，
    /// 这样加/删格子、旋转、撤销之后预览都会自动跟上。
    /// </summary>
    [HarmonyPatch(typeof(scrLevelMaker), "MakeLevel")]
    internal static class Patch_scrLevelMaker_MakeLevel
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            if (!Main.Enabled) return;
            if (!NeoEditor.Modules.MagicShape.ShapePreview.Enabled) return;
            // 只打标记：MakeLevel 返回时楼层对象可能还没完全初始化，
            // 在这里直接 Instantiate 会偶发异常并让预览永久消失。
            NeoEditor.Modules.MagicShape.ShapePreview.MarkDirty();
        }
    }

    /// <summary>
    /// 预览注入点 3：scnEditor.Play —— 开始试玩前必须清掉预览，否则假格子会被当成真实轨道。
    /// </summary>
    [HarmonyPatch(typeof(scnEditor), "Play")]
    internal static class Patch_scnEditor_Play
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            PanelWindow.EditorPlaying = true;
            NeoEditor.Modules.MagicShape.ShapePreview.Playing = true;
            NeoEditor.Modules.MagicShape.ShapePreview.ClearFakeFloors();
            NeoEditor.Modules.TrackAdvanced.PastePreview.Disable();
            NeoEditor.Modules.TrackAdvanced.AngleLabels.Clear();
        }
    }

    /// <summary>
    /// 预览注入点 4：scnEditor.SwitchToEditMode —— 退出试玩后允许重新生成预览。
    /// </summary>
    [HarmonyPatch(typeof(scnEditor), "SwitchToEditMode")]
    internal static class Patch_scnEditor_SwitchToEditMode
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            PanelWindow.EditorPlaying = false;
            NeoEditor.Modules.MagicShape.ShapePreview.Playing = false;
            NeoEditor.Modules.MagicShape.ShapePreview.MarkDirty();
        }
    }

    /// <summary>
    /// 注入点 6：scnEditor.MultiCopyFloors —— 官方 Ctrl+C 之后同步一份到高级轨道模块的剪贴板
    /// （原 AdvancedTrackEditor 的 OfficialCopyPatch 同做法；官方 Ctrl+V 不受影响）。
    /// </summary>
    [HarmonyPatch(typeof(scnEditor), "MultiCopyFloors")]
    internal static class Patch_scnEditor_MultiCopyFloors
    {
        [HarmonyPostfix]
        private static void Postfix(bool cut)
        {
            if (!Main.Enabled || cut) return;

            NeoEditor.Modules.TrackAdvanced.TrackAdvancedModule module =
                NeoEditor.Modules.TrackAdvanced.TrackAdvancedModule.Instance;
            if (module != null) module.CopyFromOfficial();
        }
    }

    /// <summary>
    /// 注入点 2：scnEditor.HandleMouseActions（private，每帧在 Update 里调用，仅 !playMode）。
    /// IMGUI 不会被 EventSystem.IsPointerOverGameObject() 识别，如果不拦，
    /// 点面板会同时"点穿"到场景（选中格子 / 拖相机 / 拖事件指示器）。
    /// </summary>
    [HarmonyPatch(typeof(scnEditor), "HandleMouseActions")]
    public static class Patch_scnEditor_HandleMouseActions
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            return !Main.Enabled || !PanelWindow.PointerOverPanel;
        }
    }

    /// <summary>
    /// 注入点 3：scnEditor.HandleKeyboardActions（private，每帧在 Update 里调用）。
    /// 面板里的输入框获得焦点时，必须屏蔽编辑器的数字/退格/删除等快捷键，
    /// 否则在"目标 BPM"里打 180 会一路触发编辑器操作。
    /// </summary>
    [HarmonyPatch(typeof(scnEditor), "HandleKeyboardActions")]
    internal static class Patch_scnEditor_HandleKeyboardActions
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            return !Main.Enabled || !PanelWindow.BlocksEditorKeyboard;
        }
    }

    /// <summary>
    /// 注入点 4：scnEditor.get_userIsEditingAnInputField（属性 getter）。
    /// 这是两个参考模组（MagicShape / AdvancedTrackEditor）都用的做法：
    /// 让编辑器自己"以为"正在输入，从而关闭一切键盘快捷键与数字输入。
    /// 比逐个 patch 快捷键更可靠，且官方后续新增的快捷键也自动生效。
    /// </summary>
    internal static class Patch_UserIsEditingAnInputField
    {
        internal static void Apply(Harmony harmony)
        {
            try
            {
                System.Reflection.MethodInfo getter = AccessTools.PropertyGetter(
                    typeof(scnEditor), "userIsEditingAnInputField");
                if (getter == null)
                {
                    Log.Warn("找不到 scnEditor.userIsEditingAnInputField，输入框焦点保护未启用。");
                    return;
                }

                harmony.Patch(getter, postfix: new HarmonyMethod(
                    typeof(Patch_UserIsEditingAnInputField).GetMethod(
                        "Postfix",
                        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
            }
            catch (Exception ex)
            {
                Log.Exception("patch userIsEditingAnInputField 失败（其余功能不受影响）", ex);
            }
        }

        [HarmonyPostfix]
        private static void Postfix(ref bool __result)
        {
            if (__result) return;
            if (Main.Enabled && PanelWindow.BlocksEditorKeyboard) __result = true;
        }
    }

    /// <summary>
    /// 注入点 5：scnEditor.ZoomCamera（public，仅被滚轮路径调用）。
    /// 在面板内滚列表时不要同时缩放镜头。
    /// </summary>
    [HarmonyPatch(typeof(scnEditor), "ZoomCamera")]
    public static class Patch_scnEditor_ZoomCamera
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            return !Main.Enabled || !PanelWindow.PointerOverPanel;
        }
    }
}
