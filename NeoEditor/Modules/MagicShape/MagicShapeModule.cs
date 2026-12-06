using NeoEditor.Core;
using NeoEditor.UI;
using UnityEngine;

namespace NeoEditor.Modules.MagicShape
{
    /// <summary>形状模块：轨道相乘 + 创建形状（含实时预览）。</summary>
    internal sealed class MagicShapeModule : IEditorModule
    {
        private scnEditor _editor;

        private int _page;              // 0 = 轨道相乘, 1 = 创建形状
        private int _mode;
        private int _output;
        private int _direction;
        private int _order;
        private bool _correction;
        private int _correctionDir = 1;

        private string _valueText = "180";
        private string _startText;
        private string _endText;
        private string _verticesText = "3";
        private bool _inverse;
        private bool _autoRange = true;
        private bool _followEnd;
        private bool _preview = true;
        private int _previewSig;

        private int _rangeStamp = int.MinValue;

        public string Id
        {
            get { return "magicshape"; }
        }

        public string DisplayName
        {
            get { return L.T("形状", "Shape"); }
        }

        public void OnEditorStart(scnEditor editor)
        {
            _editor = editor;
            SyncRange(true);
        }

        public void OnDeactivate()
        {
            ShapePreview.Disable();
            _previewSig = 0;
        }

        public void OnEditorClose()
        {
            ShapePreview.Disable();
            _preview = false;
            _editor = null;
        }

        public void Draw()
        {
            if (_editor == null)
            {
                UiKit.Hint(L.T("编辑器未就绪。", "Editor is not ready."));
                return;
            }

            GUILayout.BeginHorizontal();
            _page = Tab(_page, L.T("轨道相乘", "Multiply"), 0);
            _page = Tab(_page, L.T("创建形状", "Create"), 1);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            if (_page == 0) DrawMultiply();
            else DrawShape();
        }

        private static int Tab(int current, string label, int index)
        {
            bool active = current == index;
            if (GUILayout.Button(label, active ? UITheme.TabOn : UITheme.TabOff, GUILayout.Height(26f)))
            {
                return index;
            }

            return current;
        }

        // ------------------------------------------------------------------
        // 轨道相乘
        // ------------------------------------------------------------------

        private void DrawMultiply()
        {
            int start;
            int end;
            string error;
            bool hasRange = ShapeOperations.TryGetRange(_editor, out start, out end, out error);

            UiKit.Row(L.T("选区", "Selection"),
                hasRange
                    ? string.Format(L.T("#{0} → #{1}   {2} 格", "#{0} -> #{1}  {2} tiles"), start, end, end - start + 1)
                    : L.T("未选中", "none"),
                hasRange ? UITheme.TextMain : UITheme.AccentColor);

            if (!hasRange)
            {
                UiKit.Hint(error);
            }

            UiKit.Section(L.T("相乘方式", "MODE"));
            _mode = UiKit.Segment(_mode,
                new[] { L.T("按 BPM", "BPM"), L.T("按倍率", "Ratio"), L.T("改角度", "Angle") }, 78f);

            _valueText = UiKit.FieldRow(
                _mode == 0 ? L.T("目标 BPM", "Target BPM") :
                _mode == 1 ? L.T("倍数", "Ratio") : L.T("角度倍数", "Angle ratio"),
                "value", _valueText, 76f);

            if (_mode != 2)
            {
                UiKit.Section(L.T("速度事件写法", "SPEED EVENT"));
                _output = UiKit.Segment(_output, new[] { L.T("BPM 值", "BPM"), L.T("倍率", "Ratio") }, 78f);

                UiKit.Section(L.T("轨道方向", "DIRECTION"));
                _direction = UiKit.Segment(_direction,
                    new[] { L.T("不改", "Keep"), L.T("内侧", "Inner"), L.T("外侧", "Outer") }, 74f);

                UiKit.Section(L.T("同格事件顺序", "EVENT ORDER"));
                _order = UiKit.Segment(_order,
                    new[] { L.T("速度在前", "Speed"), L.T("旋转在前", "Twirl") }, 90f);
            }
            else
            {
                UiKit.Section(L.T("角度校正", "ANGLE CORRECTION"));
                _correction = UiKit.Cycle(L.T("启用角度校正", "Correction"), _correction);
                _correctionDir = UiKit.Segment(_correctionDir > 0 ? 0 : 1,
                    new[] { L.T("向前", "Forward"), L.T("向后", "Backward") }, 66f) == 0 ? 1 : -1;
            }

            GUILayout.Space(2f);
            if (!hasRange) GUI.enabled = false;
            if (UiKit.Primary(L.T("执行相乘", "Multiply")))
            {
                ExecuteMultiply();
            }

            GUI.enabled = true;
        }

        private void ExecuteMultiply()
        {
            double value;
            if (!UiKit.TryParseDouble(_valueText, out value))
            {
                PanelWindow.Notify(L.T("数值格式不正确。", "Invalid number."));
                return;
            }

            string message;
            ShapeOperations.Multiply(
                _editor,
                (MultiplyMode)_mode,
                value,
                (SpeedOutput)_output,
                (DirectionMode)_direction,
                (SpeedEventOrder)_order,
                _correction,
                _correctionDir,
                out message);

            PanelWindow.Notify(message);
            SyncRange(true);
        }

        // ------------------------------------------------------------------
        // 创建形状
        // ------------------------------------------------------------------

        private void DrawShape()
        {
            if (Event.current.type == EventType.Layout) SyncRange(false);

            _startText = UiKit.FieldRow(L.T("起始格", "Start tile"), "start", _startText, 64f);
            _endText = UiKit.FieldRow(L.T("结束格", "End tile"), "end", _endText, 64f);
            _verticesText = UiKit.FieldRow(L.T("顶点数", "Vertices"), "vertices", _verticesText, 64f);

            _autoRange = UiKit.Cycle(L.T("跟随选区", "Follow selection"), _autoRange);
            _followEnd = UiKit.Cycle(L.T("结束格跟随终点", "End follows last tile"), _followEnd);
            _inverse = UiKit.Cycle(L.T("反向角度", "Invert angle"), _inverse);

            // 跟随终点：结束格永远是谱面最后一格
            if (_followEnd && Event.current.type == EventType.Layout && scrLevelMaker.instance != null)
            {
                int last = scrLevelMaker.instance.listFloors.Count - 1;
                if (last >= 0) _endText = last.ToString();
            }

            bool preview = UiKit.Cycle(L.T("显示预览", "Show preview"), _preview);

            if (preview != _preview)
            {
                _preview = preview;
                ApplyPreview();
            }
            else if (_preview && PreviewSignature() != _previewSig)
            {
                ApplyPreview();
            }

            if (ShapePreview.Enabled)
            {
                UiKit.Hint(string.Format(
                    L.T("预览中：{0} 个临时格子（#{1} → #{2}，{3} 边）",
                        "Preview: {0} tiles (#{1} -> #{2}, {3} sides)"),
                    ShapePreview.FakeFloors.Count, ShapePreview.Start, ShapePreview.End, ShapePreview.Vertices));
            }
            else if (!string.IsNullOrEmpty(ShapePreview.LastError))
            {
                UiKit.Hint(L.T("预览失败（自动重试中）：", "Preview failed (retrying): ") + ShapePreview.LastError);
            }
            else
            {
                UiKit.Hint(L.T("半透明格子 = 将要插入的位置，不会写入谱面。",
                    "Translucent tiles show where tiles will be inserted."));
            }

            GUILayout.Space(2f);
            if (UiKit.Primary(L.T("创建形状", "Create shape")))
            {
                ExecuteShape();
            }
        }

        private void ApplyPreview()
        {
            if (PanelWindow.EditorPlaying)
            {
                _previewSig = 0;
                return;
            }

            if (!_preview)
            {
                ShapePreview.Disable();
                _previewSig = 0;
                return;
            }

            int start;
            int end;
            int vertices;
            if (!UiKit.TryParseInt(_startText, out start)
                || !UiKit.TryParseInt(_endText, out end)
                || !UiKit.TryParseInt(_verticesText, out vertices))
            {
                _previewSig = PreviewSignature();
                return;
            }

            // 两种预览互斥：开形状预览就收起粘贴预览
            TrackAdvanced.PastePreview.Disable();

            string error;
            if (!ShapePreview.Enable(start, end, vertices, _inverse, _followEnd, out error))
            {
                _previewSig = PreviewSignature();
                PanelWindow.Notify(error);
                return;
            }

            _previewSig = PreviewSignature();
        }

        private int PreviewSignature()
        {
            int start;
            int end;
            int vertices;
            if (!UiKit.TryParseInt(_startText, out start)) start = -1;
            if (!UiKit.TryParseInt(_endText, out end)) end = -1;
            if (!UiKit.TryParseInt(_verticesText, out vertices)) vertices = -1;

            return start * 397 ^ end * 31 ^ vertices * 7 ^ (_inverse ? 1 : 0) ^ (_followEnd ? 131 : 0);
        }

        private void ExecuteShape()
        {
            int start;
            int end;
            int vertices;

            if (!UiKit.TryParseInt(_startText, out start) || !UiKit.TryParseInt(_endText, out end))
            {
                PanelWindow.Notify(L.T("起始格/结束格格式不正确。", "Invalid start/end tile."));
                return;
            }

            if (!UiKit.TryParseInt(_verticesText, out vertices))
            {
                PanelWindow.Notify(L.T("顶点数格式不正确。", "Invalid vertex count."));
                return;
            }

            if (_followEnd && scrLevelMaker.instance != null && scrLevelMaker.instance.listFloors.Count > 0)
            {
                end = scrLevelMaker.instance.listFloors.Count - 1;
            }

            // 点一次"创建形状"就收起预览（与原模组一致）
            ShapePreview.Disable();
            _preview = false;
            _previewSig = 0;

            string message;
            ShapeOperations.CreateShape(_editor, start, end, vertices, _inverse, out message);
            PanelWindow.Notify(message);
            SyncRange(true);
        }

        // ------------------------------------------------------------------

        private void SyncRange(bool force)
        {
            if (_editor == null) return;

            int start;
            int end;
            string error;
            if (!ShapeOperations.TryGetRange(_editor, out start, out end, out error))
            {
                if (force && string.IsNullOrEmpty(_startText)) _startText = "0";
                if (force && string.IsNullOrEmpty(_endText)) _endText = "0";
                return;
            }

            int stamp = start * 397 ^ end;
            if (!force && (!_autoRange || stamp == _rangeStamp)) return;

            _rangeStamp = stamp;
            if (_autoRange || string.IsNullOrEmpty(_startText))
            {
                _startText = start.ToString();
                _endText = end.ToString();
            }
        }
    }
}
