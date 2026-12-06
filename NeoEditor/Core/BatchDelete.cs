using System.Collections.Generic;
using ADOFAI;

namespace NeoEditor.Core
{
    /// <summary>
    /// 阶段 1 的核心能力：批量删除事件/装饰。
    ///
    /// 与官方实现保持一致的三条硬规则：
    /// 1) 整批只产生一个撤销点 —— 用 SaveStateScope 包住（构造时快照整份 LevelData；
    ///    changingState != 0 时嵌套的 SaveState 会直接 return，所以内部 RemoveEvent
    ///    不会重复压栈）。
    /// 2) 事件删除后必须 ApplyEventsToFloors()，否则楼层上挂的 ffx 组件不会更新。
    /// 3) 装饰走 scrDecorationManager，用 UpdateDecorationObjects()/OnDecorationUpdate()
    ///    刷新视觉与右侧列表。
    /// </summary>
    internal static class BatchDelete
    {
        /// <summary>删除给定事件/装饰。返回是否执行成功，并给出实际删除的条目。</summary>
        internal static bool Execute(
            scnEditor editor,
            IList<LevelEvent> targets,
            out List<LevelEvent> removed,
            out string error)
        {
            removed = new List<LevelEvent>();
            error = null;

            if (editor == null)
            {
                error = "编辑器未就绪";
                return false;
            }

            if (!editor.initialized)
            {
                error = "编辑器尚未初始化完成（initialized == false）";
                return false;
            }

            if (targets == null || targets.Count == 0)
            {
                error = "选区为空";
                return false;
            }

            // 过滤掉已经不存在的对象（被官方 UI 删掉、或被撤销整体替换掉）
            HashSet<LevelEvent> live = new HashSet<LevelEvent>(editor.levelData.levelEvents);
            foreach (LevelEvent deco in editor.levelData.decorations)
            {
                live.Add(deco);
            }

            HashSet<LevelEvent> seen = new HashSet<LevelEvent>();
            List<LevelEvent> list = new List<LevelEvent>(targets.Count);
            for (int i = 0; i < targets.Count; i++)
            {
                LevelEvent e = targets[i];
                if (e == null || !live.Contains(e) || !seen.Add(e)) continue;
                list.Add(e);
            }

            if (list.Count == 0)
            {
                error = "选区中的事件已不存在";
                return false;
            }

            bool touchesDecoration = false;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].IsDecoration)
                {
                    touchesDecoration = true;
                    break;
                }
            }

            // ---- 唯一撤销点 ----
            using (new SaveStateScope(editor))
            {
                editor.RemoveEvents(list);

                // 事件 → 楼层 ffx 组件（整批只重建一次）
                editor.ApplyEventsToFloors();

                // 右侧 Inspector / 列表同步
                if (touchesDecoration && editor.propertyControlDecorationsList != null)
                {
                    editor.propertyControlDecorationsList.OnDecorationUpdate();
                }

                if (editor.propertyControlEventsList != null)
                {
                    editor.propertyControlEventsList.OnEventsUpdate();
                }

                // 被删掉的正好是 inspector 正在展示的那条 → 收回面板
                if (editor.levelEventsPanel != null
                    && editor.levelEventsPanel.selectedEvent != null
                    && list.Contains(editor.levelEventsPanel.selectedEvent))
                {
                    if (editor.SelectionIsSingle())
                    {
                        editor.DecideInspectorTabsAtSelected();
                    }
                    else
                    {
                        editor.levelEventsPanel.ShowPanel(LevelEventType.None);
                    }
                }

                // 事件指示器（EventIndicator）是瞬建瞬销毁的，重建一下当前层
                if (!editor.SelectionIsEmpty())
                {
                    editor.ShowEventIndicators(editor.selectedFloors[0]);
                }
            }

            removed = list;
            return true;
        }
    }
}
