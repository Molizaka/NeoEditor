using System.Collections.Generic;
using ADOFAI;

namespace NeoEditor.Core
{
    /// <summary>
    /// 自建"事件多选"模型。
    ///
    /// 为什么需要自建：官方编辑器只有 selectedFloors（楼层）和 selectedDecorations（装饰），
    /// tile 上的普通事件没有多选概念（InspectorPanel 只持有单个 selectedEvent）。
    ///
    /// 关键约束：撤销/换谱时 scnEditor.UndoOrRedo 会整体替换 customLevel.levelData
    /// （整份 LevelData 深拷贝），旧 LevelEvent 引用全部作废 —— 所以用 levelData
    /// 的引用相等性做失效检测，一旦变化立即清空选区。
    /// </summary>
    internal sealed class EditorSelection
    {
        private readonly HashSet<LevelEvent> _items = new HashSet<LevelEvent>();
        private LevelData _boundLevelData;

        internal int Count
        {
            get { return _items.Count; }
        }

        internal bool Contains(LevelEvent e)
        {
            return e != null && _items.Contains(e);
        }

        /// <summary>切换选中状态，返回切换后是否处于选中态。</summary>
        internal bool Toggle(LevelEvent e)
        {
            if (e == null) return false;
            if (_items.Remove(e)) return false;
            _items.Add(e);
            return true;
        }

        internal void Add(LevelEvent e)
        {
            if (e != null) _items.Add(e);
        }

        internal void Remove(LevelEvent e)
        {
            if (e != null) _items.Remove(e);
        }

        internal void Clear()
        {
            _items.Clear();
        }

        /// <summary>
        /// 与编辑器当前状态对齐：换谱/撤销后清空，删除掉的条目剔除。
        /// 返回 true 表示选区内容发生了变化（调用方需要刷新 UI）。
        /// </summary>
        internal bool Sync(scnEditor editor)
        {
            if (editor == null) return false;

            if (!ReferenceEquals(_boundLevelData, editor.levelData))
            {
                bool had = _items.Count > 0;
                _items.Clear();
                _boundLevelData = editor.levelData;
                return had;
            }

            int before = _items.Count;
            if (before > 0)
            {
                HashSet<LevelEvent> live = new HashSet<LevelEvent>(editor.levelData.levelEvents);
                foreach (LevelEvent deco in editor.levelData.decorations)
                {
                    live.Add(deco);
                }

                _items.RemoveWhere(e => e == null || !live.Contains(e));
                return before != _items.Count;
            }

            return false;
        }

        /// <summary>
        /// 生成"按谱面顺序"的快照：先 levelEvents 再 decorations。
        /// 顺序很重要 —— ApplyEventsToFloors 是按列表顺序逐条应用的。
        /// </summary>
        internal List<LevelEvent> Snapshot(scnEditor editor)
        {
            List<LevelEvent> result = new List<LevelEvent>(_items.Count);
            if (editor == null) return result;

            List<LevelEvent> ordered = editor.levelData.levelEvents;
            for (int i = 0; i < ordered.Count; i++)
            {
                if (_items.Contains(ordered[i])) result.Add(ordered[i]);
            }

            List<LevelEvent> decos = editor.levelData.decorations;
            for (int i = 0; i < decos.Count; i++)
            {
                if (_items.Contains(decos[i])) result.Add(decos[i]);
            }

            return result;
        }
    }
}
