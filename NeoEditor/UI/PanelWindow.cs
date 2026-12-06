using System;
using System.Collections.Generic;
using NeoEditor.Core;
using NeoEditor.Modules.BatchEdit;
using NeoEditor.Modules.MagicShape;
using NeoEditor.Modules.TrackAdvanced;
using NeoEditor.UI;
using UnityEngine;

namespace NeoEditor
{
    /// <summary>
    /// 编辑器内悬浮面板（IMGUI 外壳）。
    ///
    /// 这里只负责：窗口框、页签、状态栏、显隐热键、鼠标/键盘拦截标志；
    /// 具体功能全部由 IEditorModule 实现（形状 / 批量 …）。
    /// </summary>
    internal class PanelWindow : MonoBehaviour
    {
        internal static PanelWindow Instance;
        internal static bool PointerOverPanel;

        private const int WindowId = 0x4E45;

        private scnEditor _editor;
        private readonly ModuleHost _host = new ModuleHost();

        private Rect _rect = new Rect(40f, 90f, 380f, 580f);
        private Rect _savedRect;
        private Rect _buttonRect = new Rect(24f, 220f, 46f, 46f);
        private bool _buttonDragging;
        private bool _buttonMoved;
        private bool _resizing;
        private Vector2 _resizeStart;
        private Vector2 _resizeOrigin;
        private Vector2 _buttonDragStart;
        private Vector2 _buttonOrigin;
        private bool _visible = true;

        /// <summary>由 Harmony 补丁维护的"正在试玩"标志（比 playMode 可靠：playMode 在暂停时会返回 false）。</summary>
        internal static bool EditorPlaying;

        private string _status = string.Empty;
        private float _statusUntil;
        private bool _editingText;
        private bool _deactivatedForPlay;

        internal bool Visible
        {
            get { return _visible; }
        }

        /// <summary>面板里有输入框正在获得焦点 —— 编辑器自己的数字/退格快捷键必须让路。</summary>
        internal static bool BlocksEditorKeyboard
        {
            get
            {
                PanelWindow window = Instance;
                return window != null && window._visible && window._editingText;
            }
        }

        internal static void Notify(string text)
        {
            PanelWindow window = Instance;
            if (window != null) window.SetStatus(text);
        }

        internal void Bind(scnEditor editor)
        {
            _editor = editor;
            Instance = this;

            L.Chinese = Main.Settings.Chinese;

            _host.Reset();
            _host.Register(new MagicShapeModule());
            _host.Register(new TrackAdvancedModule());
            _host.Register(new BatchEditModule());
            _host.StartAll(editor);

            ApplySettings();
            _visible = Main.Settings.ShowPanel;
        }

        internal void ApplySettings()
        {
            _rect = new Rect(
                Main.Settings.PanelX,
                Main.Settings.PanelY,
                Main.Settings.PanelWidth,
                Main.Settings.PanelHeight);
            ClampRect();
            _savedRect = _rect;

            _buttonRect = new Rect(Main.Settings.ButtonX, Main.Settings.ButtonY, 46f, 46f);
            ClampButton();
        }

        internal void Show()
        {
            _visible = true;
            Main.Settings.ShowPanel = true;
        }

        internal void Hide()
        {
            _visible = false;
            Main.Settings.ShowPanel = false;
            PointerOverPanel = false;
            _host.DeactivateCurrent();
        }

        internal void Toggle()
        {
            if (_visible) Hide();
            else Show();
        }

        // ------------------------------------------------------------------
        // 生命周期
        // ------------------------------------------------------------------

        private void Update()
        {
            if (_editor == null)
            {
                Destroy(gameObject);
                return;
            }

            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                _visible = false;
                PointerOverPanel = false;
                Log.Exception("NeoEditor 面板 Update 异常，已自动隐藏面板", ex);
            }
        }

        private void Tick()
        {
            if (!Main.Enabled)
            {
                _visible = false;
                PointerOverPanel = false;
                return;
            }

            if (Input.GetKeyDown(Main.Settings.Hotkey) && !IsTypingInInputField())
            {
                Toggle();
            }

            if (!_visible || IsPlaying())
            {
                Vector2 buttonMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                PointerOverPanel = !IsPlaying() && Main.Settings.ShowFloatingButton && _buttonRect.Contains(buttonMouse);

                if (!_deactivatedForPlay)
                {
                    _deactivatedForPlay = true;
                    _host.DeactivateCurrent();
                }

                return;
            }

            _deactivatedForPlay = false;

            // 预览由外壳驱动（模块只在可见时才画 UI）
            Modules.MagicShape.ShapePreview.Tick();

            Vector2 guiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            PointerOverPanel = _visible
                ? _rect.Contains(guiMouse)
                : Main.Settings.ShowFloatingButton && _buttonRect.Contains(guiMouse);
        }

        private void OnGUI()
        {
            if (_editor == null || !Main.Enabled || IsPlaying())
            {
                PointerOverPanel = false;
                _editingText = false;
                return;
            }

            if (!_visible)
            {
                _editingText = false;
                try
                {
                    UITheme.Ensure();
                    DrawFloatingButton();
                }
                catch (Exception ex)
                {
                    Log.Exception("NeoEditor 浮动按钮绘制异常", ex);
                }

                return;
            }

            try
            {
                UITheme.Ensure();

                HandleResize();
                _rect = GUILayout.Window(WindowId, _rect, DrawWindow, "NeoEditor", UITheme.Window);

                if (Event.current.type == EventType.Repaint)
                {
                    GUI.DrawTexture(GripRect, UITheme.GripTexture);
                }
                _editingText = UiKit.IsEditingText;

                if (Event.current.type == EventType.MouseUp && _rect != _savedRect)
                {
                    SaveRect();
                }
            }
            catch (Exception ex)
            {
                PointerOverPanel = false;
                _editingText = false;
                _visible = false;
                Log.Exception("NeoEditor 面板绘制异常，已自动隐藏面板", ex);
            }
        }

        private Rect GripRect
        {
            get { return new Rect(_rect.xMax - 20f, _rect.yMax - 20f, 18f, 18f); }
        }

        private void HandleResize()
        {
            Event e = Event.current;

            if (_resizing)
            {
                if (e.type == EventType.MouseDrag)
                {
                    Vector2 delta = e.mousePosition - _resizeStart;
                    _rect.width = Mathf.Clamp(_resizeOrigin.x + delta.x, 320f, Mathf.Max(320f, Screen.width));
                    _rect.height = Mathf.Clamp(_resizeOrigin.y + delta.y, 300f, Mathf.Max(300f, Screen.height));
                    e.Use();
                }
                else if (e.type == EventType.MouseUp)
                {
                    _resizing = false;
                    SaveRect();
                    e.Use();
                }

                return;
            }

            if (e.type == EventType.MouseDown && e.button == 0 && GripRect.Contains(e.mousePosition))
            {
                _resizing = true;
                _resizeStart = e.mousePosition;
                _resizeOrigin = new Vector2(_rect.width, _rect.height);
                e.Use();
            }
        }

        private void DrawFloatingButton()
        {
            Event e = Event.current;

            // 手动拖拽：MouseDown 记录、MouseDrag 移动、MouseUp 结束（拖动过就不触发点击）
            if (e.type == EventType.MouseDown && e.button == 0 && _buttonRect.Contains(e.mousePosition))
            {
                _buttonDragging = true;
                _buttonMoved = false;
                _buttonDragStart = e.mousePosition;
                _buttonOrigin = _buttonRect.position;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && _buttonDragging)
            {
                Vector2 delta = e.mousePosition - _buttonDragStart;
                if (delta.magnitude > 4f) _buttonMoved = true;
                _buttonRect.position = _buttonOrigin + delta;
                ClampButton();
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _buttonDragging)
            {
                _buttonDragging = false;
                SaveButtonPosition();

                // 拖动过就不算点击；没拖动才是开面板
                if (!_buttonMoved) Show();
                e.Use();
            }

            // 纯绘制（不参与 IMGUI 交互，点击/拖动全部自己处理）
            GUI.Box(_buttonRect, "形", UITheme.FloatButton);
        }

        private void SaveButtonPosition()
        {
            Main.Settings.ButtonX = _buttonRect.x;
            Main.Settings.ButtonY = _buttonRect.y;
            if (Main.ModEntry != null) Main.Settings.Save(Main.ModEntry);
        }

        private void ClampButton()
        {
            float x = Mathf.Clamp(_buttonRect.x, 0f, Mathf.Max(0f, Screen.width - _buttonRect.width));
            float y = Mathf.Clamp(_buttonRect.y, 0f, Mathf.Max(0f, Screen.height - _buttonRect.height));
            _buttonRect = new Rect(x, y, _buttonRect.width, _buttonRect.height);
        }

        private void DrawWindow(int id)
        {
            GUILayout.Space(2f);

            _host.DrawTabs();
            UiKit.Divider();

            _host.DrawCurrent();

            GUILayout.Space(2f);
            UiKit.Divider();

            if (!string.IsNullOrEmpty(_status) && Time.unscaledTime < _statusUntil)
            {
                UiKit.Hint(_status);
            }
            else
            {
                UiKit.Hint(L.T("F8 收起面板", "F8 hides this panel"));
            }

            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        private void OnDestroy()
        {
            Modules.MagicShape.ShapePreview.Disable();
            AngleLabels.Clear();
            PastePreview.Disable();
            _host.CloseAll();

            if (Instance == this) Instance = null;
            PointerOverPanel = false;
            _editingText = false;
        }

        // ------------------------------------------------------------------

        private void SetStatus(string text)
        {
            _status = text ?? string.Empty;
            _statusUntil = Time.unscaledTime + 4.5f;
        }

        private bool IsTypingInInputField()
        {
            try
            {
                return _editor != null && _editor.userIsEditingAnInputField;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private bool IsPlaying()
        {
            if (EditorPlaying) return true;

            try
            {
                return _editor != null && _editor.playMode;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void SaveRect()
        {
            _savedRect = _rect;
            Main.Settings.PanelX = _rect.x;
            Main.Settings.PanelY = _rect.y;
            Main.Settings.PanelWidth = _rect.width;
            Main.Settings.PanelHeight = _rect.height;

            if (Main.ModEntry != null) Main.Settings.Save(Main.ModEntry);
        }

        private void ClampRect()
        {
            float width = Mathf.Clamp(_rect.width, 320f, Mathf.Max(320f, Screen.width));
            float height = Mathf.Clamp(_rect.height, 300f, Mathf.Max(300f, Screen.height));
            float x = Mathf.Clamp(_rect.x, 0f, Mathf.Max(0f, Screen.width - 100f));
            float y = Mathf.Clamp(_rect.y, 0f, Mathf.Max(0f, Screen.height - 60f));
            _rect = new Rect(x, y, width, height);
        }
    }
}
