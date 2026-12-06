using System.Collections.Generic;
using ADOFAI;
using NeoEditor.Core;
using NeoEditor.UI;
using UnityEngine;

namespace NeoEditor.Modules.BatchEdit
{
    /// <summary>
    /// 批量编辑模块（阶段 1 已有的能力：手动多选 tile 事件 → 批量删除）。
    /// 阶段 2 会在这里加"批量改参数 + 表达式"。
    /// </summary>
    internal sealed class BatchEditModule : IEditorModule
    {
        private scnEditor _editor;
        private readonly EditorSelection _selection = new EditorSelection();

        private readonly List<LevelEvent> _candidates = new List<LevelEvent>();
        private readonly List<LevelEvent> _selectedRows = new List<LevelEvent>();

        private Vector2 _scrollCandidates;
        private Vector2 _scrollSelected;

        private int _floorStamp = int.MinValue;
        private int _eventStamp = -1;
        private bool _includeDecorations = true;

        public string Id
        {
            get { return "batchedit"; }
        }

        public string DisplayName
        {
            get { return L.T("批量", "Batch"); }
        }

        public void OnEditorStart(scnEditor editor)
        {
            _editor = editor;
            _includeDecorations = Main.Settings.IncludeDecorations;
            RefreshSelected();
            RefreshLists(true);
        }

        public void OnDeactivate()
        {
            // 批量页没有预览类临时对象
        }

        public void OnEditorClose()
        {
            _editor = null;
            _selection.Clear();
        }

        public void Draw()
        {
            if (_editor == null)
            {
                UiKit.Hint(L.T("编辑器未就绪。", "Editor is not ready."));
                return;
            }

            if (Event.current.type == EventType.Layout)
            {
                if (_selection.Sync(_editor)) RefreshSelected();
                RefreshLists(false);
            }

            // ---------- 工具行 ----------
            UiKit.Row(L.T("当前楼层", "Tile"), DescribeFloors());
            UiKit.Row(L.T("已选事件", "Selected"), _selection.Count.ToString());

            bool include = UiKit.Cycle(L.T("列出装饰物", "Include decorations"), _includeDecorations);
            if (include != _includeDecorations)
            {
                _includeDecorations = include;
                Main.Settings.IncludeDecorations = include;
                RefreshLists(true);
            }

            // ---------- 候选 ----------
            UiKit.Section(string.Format(L.T("本层事件 {0}", "EVENTS ON TILE  {0}"), _candidates.Count));

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(L.T("全选本层", "All on tile"), UITheme.SmallButton, GUILayout.Width(84f), GUILayout.Height(22f)))
            {
                SelectAllCandidates();
            }

            if (GUILayout.Button(L.T("清空选区", "Clear"), UITheme.SmallButton, GUILayout.Width(84f), GUILayout.Height(22f)))
            {
                _selection.Clear();
                RefreshSelected();
                PanelWindow.Notify(L.T("选区已清空", "Selection cleared"));
            }

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.BeginVertical(UITheme.Box, GUILayout.Height(168f));
            _scrollCandidates = GUILayout.BeginScrollView(
                _scrollCandidates, false, true, GUIStyle.none, GUI.skin.verticalScrollbar);

            if (_candidates.Count == 0)
            {
                UiKit.Hint(_editor.SelectionIsEmpty()
                    ? L.T("点场景里的格子开始", "Click a tile to start")
                    : L.T("该楼层没有可操作的事件", "No events on this tile"));
            }
            else
            {
                for (int i = 0; i < _candidates.Count; i++)
                {
                    LevelEvent evnt = _candidates[i];
                    if (evnt == null) continue;

                    bool selected = _selection.Contains(evnt);
                    string label = (selected ? "✔  " : "　  ") + DescribeEvent(evnt);
                    if (GUILayout.Button(label, selected ? UITheme.RowSelected : UITheme.Row))
                    {
                        _selection.Toggle(evnt);
                        RefreshSelected();
                    }
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            // ---------- 已选 ----------
            UiKit.Section(string.Format(L.T("已选事件 {0}", "SELECTED  {0}"), _selection.Count));

            GUILayout.BeginVertical(UITheme.Box, GUILayout.Height(132f));
            _scrollSelected = GUILayout.BeginScrollView(
                _scrollSelected, false, true, GUIStyle.none, GUI.skin.verticalScrollbar);

            if (_selectedRows.Count == 0)
            {
                UiKit.Hint(L.T("（还没有选中任何事件）", "(nothing selected yet)"));
            }
            else
            {
                LevelEvent pendingRemove = null;
                for (int i = 0; i < _selectedRows.Count; i++)
                {
                    LevelEvent evnt = _selectedRows[i];
                    if (evnt == null) continue;

                    GUILayout.BeginHorizontal();
                    GUILayout.Label(DescribeEvent(evnt), UITheme.RowLabel);
                    if (GUILayout.Button("×", UITheme.SmallButton, GUILayout.Width(22f)))
                    {
                        pendingRemove = evnt;
                    }

                    GUILayout.EndHorizontal();
                }

                if (pendingRemove != null)
                {
                    _selection.Remove(pendingRemove);
                    RefreshSelected();
                }
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(6f);

            GUI.enabled = _selection.Count > 0;
            if (UiKit.Primary(string.Format(L.T("删除选中事件（{0}）", "Delete selected ({0})"), _selection.Count), 34f))
            {
                DoDelete();
            }

            GUI.enabled = true;
        }

        // ------------------------------------------------------------------

        private void DoDelete()
        {
            if (_editor == null) return;

            List<LevelEvent> targets = _selection.Snapshot(_editor);
            List<LevelEvent> removed;
            string error;

            if (!BatchDelete.Execute(_editor, targets, out removed, out error))
            {
                PanelWindow.Notify(L.T("删除失败：", "Delete failed: ") + error);
                return;
            }

            for (int i = 0; i < removed.Count; i++) _selection.Remove(removed[i]);

            RefreshLists(true);
            RefreshSelected();
            PanelWindow.Notify(string.Format(
                L.T("已删除 {0} 条事件（Ctrl+Z 可整批撤销）", "Removed {0} event(s); Ctrl+Z undoes the batch"),
                removed.Count));
            Log.Info("BatchEdit removed " + removed.Count + " events.");
        }

        private void RefreshLists(bool force)
        {
            if (_editor == null) return;

            int floorStamp = ComputeFloorStamp();
            int eventStamp = _editor.levelData.levelEvents.Count * 31 + _editor.levelData.decorations.Count;

            if (!force && floorStamp == _floorStamp && eventStamp == _eventStamp) return;

            _floorStamp = floorStamp;
            _eventStamp = eventStamp;

            _candidates.Clear();

            List<scrFloor> floors = new List<scrFloor>(_editor.selectedFloors.Count);
            for (int i = 0; i < _editor.selectedFloors.Count; i++)
            {
                scrFloor floor = _editor.selectedFloors[i];
                if (floor != null) floors.Add(floor);
            }

            floors.Sort((a, b) => a.seqID.CompareTo(b.seqID));

            List<LevelEvent> all = _editor.levelData.levelEvents;
            for (int fi = 0; fi < floors.Count; fi++)
            {
                int seq = floors[fi].seqID;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].floor == seq) _candidates.Add(all[i]);
                }
            }

            if (_includeDecorations)
            {
                HashSet<int> seqs = new HashSet<int>();
                for (int i = 0; i < floors.Count; i++) seqs.Add(floors[i].seqID);

                List<LevelEvent> decos = _editor.levelData.decorations;
                for (int i = 0; i < decos.Count; i++)
                {
                    if (seqs.Contains(decos[i].floor)) _candidates.Add(decos[i]);
                }
            }
        }

        private void RefreshSelected()
        {
            _selectedRows.Clear();
            if (_editor != null) _selectedRows.AddRange(_selection.Snapshot(_editor));
        }

        private int ComputeFloorStamp()
        {
            if (_editor == null) return int.MinValue;

            int stamp = 17;
            List<scrFloor> floors = _editor.selectedFloors;
            for (int i = 0; i < floors.Count; i++)
            {
                if (floors[i] == null) continue;
                stamp = stamp * 31 + floors[i].seqID;
            }

            return stamp;
        }

        private void SelectAllCandidates()
        {
            if (_candidates.Count == 0)
            {
                PanelWindow.Notify(L.T("当前楼层没有可选事件", "No events on this tile"));
                return;
            }

            for (int i = 0; i < _candidates.Count; i++) _selection.Add(_candidates[i]);

            RefreshSelected();
            PanelWindow.Notify(string.Format(L.T("已加入 {0} 条", "Added {0}"), _candidates.Count));
        }

        private string DescribeFloors()
        {
            List<scrFloor> floors = _editor.selectedFloors;
            scrFloor first = null;
            scrFloor last = null;
            int valid = 0;

            for (int i = 0; i < floors.Count; i++)
            {
                if (floors[i] == null) continue;
                if (first == null) first = floors[i];
                last = floors[i];
                valid++;
            }

            if (first == null) return L.T("（未选中）", "(none)");
            if (valid == 1) return "#" + first.seqID;
            return "#" + first.seqID + " → #" + last.seqID + string.Format(L.T("（{0} 层）", " ({0} tiles)"), valid);
        }

        private static string DescribeEvent(LevelEvent evnt)
        {
            if (evnt == null) return "?";

            string label = evnt.eventType.ToString();

            if (evnt.IsDecoration) label = L.T("[装饰] ", "[deco] ") + label;
            if (evnt.floor >= 0) label = "#" + evnt.floor + "  " + label;

            if (evnt.ContainsKey("angleOffset"))
            {
                label += "   ∠" + evnt.Get<float>("angleOffset").ToString("0.##");
            }

            if (!evnt.active) label += L.T("   (禁用)", "   (off)");

            return label;
        }
    }
}
