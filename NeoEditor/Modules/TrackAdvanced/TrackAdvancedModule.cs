using System.Collections.Generic;
using System.Globalization;
using ADOFAI;
using NeoEditor.Core;
using NeoEditor.UI;
using UnityEngine;

namespace NeoEditor.Modules.TrackAdvanced
{
    /// <summary>
    /// 高级轨道模块（移植自 AdvancedTrackEditor 1.6.1）：
    /// 选区统计、角度标注、0–360 实时旋转、X/Y 镜像、复制/镜像粘贴（含锚点预览）。
    /// </summary>
    internal sealed class TrackAdvancedModule : IEditorModule
    {
        internal static TrackAdvancedModule Instance;

        private scnEditor _editor;

        private readonly List<scrFloor> _selection = new List<scrFloor>();
        private string _selectionKey = string.Empty;

        private readonly List<int> _baselineIds = new List<int>();
        private readonly List<float> _baselineAngles = new List<float>();
        private bool _rotationSaved;

        private float _rotation;
        private string _rotationText = "0";

        private bool _axisX = true;
        private bool _showSelectedAngles;
        private bool _showAllAngles;

        private readonly List<float> _clipboard = new List<float>();
        private int _anchorId = -1;
        private string _pasteCountText = "1";
        private bool _pasteMirror;
        private bool _pasteAxisX = true;
        private bool _pasteConnect;
        private bool _pastePreview;
        private int _previewSig;

        public string Id
        {
            get { return "trackadvanced"; }
        }

        public string DisplayName
        {
            get { return L.T("高级轨道", "Advanced"); }
        }

        public void OnEditorStart(scnEditor editor)
        {
            _editor = editor;
            Instance = this;
            RefreshSelection(true);
        }

        public void OnDeactivate()
        {
            PastePreview.Disable();
            _previewSig = 0;
        }

        public void OnEditorClose()
        {
            Instance = null;
            AngleLabels.Clear();
            PastePreview.Disable();
            _editor = null;
        }

        public void Draw()
        {
            if (_editor == null)
            {
                UiKit.Hint(L.T("编辑器未就绪。", "Editor is not ready."));
                return;
            }

            bool layout = Event.current.type == EventType.Layout;

            if (layout)
            {
                RefreshSelection(false);
                PastePreview.Tick();
                RefreshPreviewIfNeeded();
            }

            DrawStats();
            UiKit.Divider();
            DrawAngleToggles(layout);
            UiKit.Divider();
            DrawRotation();
            UiKit.Divider();
            DrawMirror();
            UiKit.Divider();
            DrawClipboard();
        }

        // ------------------------------------------------------------------

        private void RefreshSelection(bool force)
        {
            _selection.Clear();
            _selection.AddRange(TrackOps.GetSelection(_editor));

            string key = TrackOps.SelectionKey(_selection);
            if (!force && key == _selectionKey) return;

            _selectionKey = key;
            TrackOps.CaptureBaseline(_editor, _selection, _baselineIds, _baselineAngles);
            _rotationSaved = false;
            _rotation = 0f;
            _rotationText = "0";

            if (_selection.Count > 0) _anchorId = _selection[_selection.Count - 1].seqID;
        }

        private void DrawStats()
        {
            UiKit.Row(L.T("选中", "Selected"), _selection.Count + L.T(" 格", " tiles"));

            if (_selection.Count >= 2)
            {
                scrFloor first = _selection[0];
                scrFloor last = _selection[_selection.Count - 1];
                UiKit.Row(L.T("时长", "Duration"),
                    TrackOps.Format(last.entryBeat - first.entryBeat) + L.T(" 拍 / ", " beats / ")
                    + TrackOps.Format(last.entryTime - first.entryTime) + L.T(" 秒", " s"));
            }
            else
            {
                UiKit.Row(L.T("时长", "Duration"), "0");
            }
        }

        private void DrawAngleToggles(bool layout)
        {
            UiKit.Section(L.T("角度标注", "ANGLE LABELS"));

            int mode = _showAllAngles ? 2 : (_showSelectedAngles ? 1 : 0);
            int next = UiKit.Segment(mode,
                new[] { L.T("关闭", "Off"), L.T("选中", "Selected"), L.T("全部", "All") }, 64f);

            if (next != mode)
            {
                _showSelectedAngles = next == 1;
                _showAllAngles = next == 2;
            }

            if (layout && !PanelWindow.EditorPlaying)
            {
                AngleLabels.Refresh(
                    _editor,
                    _selection,
                    _showSelectedAngles,
                    _showAllAngles,
                    Main.Settings.LabelFontSize,
                    Main.Settings.LabelColorValue,
                    Main.Settings.LabelShadow);

                if (_showAllAngles && AngleLabels.Capped)
                {
                    UiKit.Hint(L.T("格数过多，仅标注前 800 格。", "Only the first 800 tiles are labelled."));
                }
            }
        }

        private void DrawRotation()
        {
            UiKit.Section(L.T("旋转", "ROTATE"));

            GUILayout.BeginHorizontal();
            float slider = GUILayout.HorizontalSlider(_rotation, 0f, 360f, GUILayout.Height(16f));
            if (Mathf.Abs(slider - _rotation) > 0.01f)
            {
                _rotation = slider;
                _rotationText = TrackOps.Format(slider);
                ApplyRotation();
            }

            string text = UiKit.TextField("rot", _rotationText, 54f);
            if (text != _rotationText)
            {
                _rotationText = text;
                float parsed;
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    _rotation = Mathf.Clamp(parsed, 0f, 360f);
                    ApplyRotation();
                }
            }

            if (GUILayout.Button(L.T("归零", "Reset"), UITheme.SmallButton, GUILayout.Width(48f), GUILayout.Height(22f)))
            {
                _rotation = 0f;
                _rotationText = "0";
                ApplyRotation();
            }

            GUILayout.EndHorizontal();
        }

        private void ApplyRotation()
        {
            string message;
            if (!TrackOps.CanTransform(_editor, _selection, out message))
            {
                PanelWindow.Notify(message);
                return;
            }

            // 一段旋转只产生一个撤销点（与原模组一致）
            if (!_rotationSaved)
            {
                _editor.SaveState(true, true);
                _rotationSaved = true;
            }

            TrackOps.ApplyRotation(_editor, _baselineIds, _baselineAngles, _rotation);
        }

        private void DrawMirror()
        {
            UiKit.Section(L.T("镜像", "MIRROR"));

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("X", _axisX ? UITheme.SegmentOn : UITheme.SegmentOff, GUILayout.Width(34f), GUILayout.Height(24f))) _axisX = true;
            if (GUILayout.Button("Y", !_axisX ? UITheme.SegmentOn : UITheme.SegmentOff, GUILayout.Width(34f), GUILayout.Height(24f))) _axisX = false;

            GUILayout.FlexibleSpace();

            if (GUILayout.Button(L.T("镜像选区", "Mirror"), UITheme.SmallButton, GUILayout.Width(96f), GUILayout.Height(24f)))
            {
                string message;
                if (TrackOps.Mirror(_editor, _selection, _axisX, out message))
                {
                    RefreshSelection(true);
                }

                PanelWindow.Notify(message);
            }

            GUILayout.EndHorizontal();
        }

        private void DrawClipboard()
        {
            UiKit.Section(L.T("复制 / 粘贴", "COPY / PASTE"));

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(L.T("复制选区", "Copy"), UITheme.SmallButton, GUILayout.Width(84f), GUILayout.Height(24f)))
            {
                CopySelection();
            }

            GUILayout.Label(L.T("次数", "x"), UITheme.Hint, GUILayout.Width(30f));
            string count = UiKit.TextField("pasteCount", _pasteCountText, 40f);
            if (count != _pasteCountText) _pasteCountText = count;

            GUILayout.FlexibleSpace();

            if (GUILayout.Button(L.T("粘贴", "Paste"), UITheme.SegmentOn, GUILayout.Width(84f), GUILayout.Height(24f)))
            {
                PasteSelection();
            }

            GUILayout.EndHorizontal();

            _pasteMirror = UiKit.Cycle(L.T("镜像粘贴", "Mirror paste"), _pasteMirror);
            _pasteConnect = UiKit.Cycle(L.T("连续连接", "Connect"), _pasteConnect);
            _pastePreview = UiKit.Cycle(L.T("粘贴预览", "Paste preview"), _pastePreview);

            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("镜像轴", "Axis"), UITheme.Hint);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("X", _pasteAxisX ? UITheme.SegmentOn : UITheme.SegmentOff, GUILayout.Width(30f), GUILayout.Height(22f)))
            {
                _pasteAxisX = true;
            }

            if (GUILayout.Button("Y", !_pasteAxisX ? UITheme.SegmentOn : UITheme.SegmentOff, GUILayout.Width(30f), GUILayout.Height(22f)))
            {
                _pasteAxisX = false;
            }

            GUILayout.EndHorizontal();

            if (_clipboard.Count > 0)
            {
                UiKit.Hint(string.Format(L.T("剪贴板 {0} 格，锚点 #{1}", "Clipboard {0} tiles, anchor #{1}"),
                    _clipboard.Count, _anchorId));
            }
            else
            {
                UiKit.Hint(L.T("剪贴板为空（官方 Ctrl+C 会同步到这里）", "Clipboard empty (official Ctrl+C syncs here)"));
            }
        }

        // ------------------------------------------------------------------

        private void CopySelection()
        {
            int anchor;
            string message;
            if (TrackOps.Copy(_editor, _selection, _clipboard, out anchor, out message))
            {
                _anchorId = anchor;
                RefreshPastePreview();
            }

            PanelWindow.Notify(message);
        }

        /// <summary>官方 Ctrl+C 的 Postfix 会调这里。</summary>
        internal void CopyFromOfficial()
        {
            if (_editor == null) return;

            List<scrFloor> selection = TrackOps.GetSelection(_editor);
            int anchor;
            string message;
            if (TrackOps.Copy(_editor, selection, _clipboard, out anchor, out message))
            {
                _anchorId = anchor;
                RefreshPastePreview();
                PanelWindow.Notify(L.T("已同步官方复制：", "Synced official copy: ") + message);
            }
        }

        private void PasteSelection()
        {
            int count = ParsePasteCount();
            string message;
            if (TrackOps.Paste(_editor, _clipboard, ref _anchorId, count, _pasteMirror, _pasteAxisX, _pasteConnect, out message))
            {
                RefreshSelection(true);
                RefreshPastePreview();
            }

            PanelWindow.Notify(message);
        }

        private int ParsePasteCount()
        {
            int count;
            if (!int.TryParse(_pasteCountText, NumberStyles.Integer, CultureInfo.InvariantCulture, out count))
            {
                count = 1;
            }

            return Mathf.Clamp(count, 1, 100);
        }

        private void RefreshPreviewIfNeeded()
        {
            if (!_pastePreview) return;

            int sig = PreviewSignature();
            if (sig == _previewSig) return;
            RefreshPastePreview();
        }

        private int PreviewSignature()
        {
            return _clipboard.Count * 397
                   ^ _anchorId * 31
                   ^ ParsePasteCount() * 7
                   ^ (_pasteMirror ? 1 : 0)
                   ^ (_pasteAxisX ? 2 : 0)
                   ^ (_pasteConnect ? 4 : 0);
        }

        private void RefreshPastePreview()
        {
            _previewSig = PreviewSignature();

            if (!_pastePreview || _clipboard.Count == 0 || _editor == null || PanelWindow.EditorPlaying)
            {
                PastePreview.Disable();
                return;
            }

            // 两种预览互斥：开粘贴预览就收起形状预览
            MagicShape.ShapePreview.Disable();

            List<float> angles = _pasteMirror
                ? TrackOps.BuildMirrorAngles(_clipboard, _pasteAxisX, _pasteConnect)
                : new List<float>(_clipboard);
            angles = TrackOps.BuildRepeatedAngles(angles, ParsePasteCount());

            PastePreview.Show(angles, _anchorId);
        }
    }
}
