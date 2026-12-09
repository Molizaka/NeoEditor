using System;
using NeoEditor.Core;
using NeoEditor.Modules.BatchEdit;
using NeoEditor.Modules.MagicShape;
using NeoEditor.Modules.TrackAdvanced;
using NeoEditor.UI;
using UnityEngine;

namespace NeoEditor
{
    /// <summary>
    /// 编辑器内的大窗口（IMGUI 外壳）。
    ///
    /// 结构：左侧分类栏（形状 / 高级轨道 / 批量 / 收起）+ 右侧功能内容。
    /// 收起后变成右下角可拖动的蓝色渐变小标志，点一下展开。
    /// </summary>
    internal class PanelWindow : MonoBehaviour
    {
        internal static PanelWindow Instance;
        internal static bool PointerOverPanel;

        /// <summary>由 Harmony 补丁维护的"正在试玩"标志（playMode 在暂停时会返回 false，不可靠）。</summary>
        internal static bool EditorPlaying;

        private const int WindowId = 0x4E45;
        private const float BadgeSize = 56f;
        private const float SidebarWidth = 148f;

        private scnEditor _editor;
        private readonly ModuleHost _host = new ModuleHost();

        private Rect _rect = new Rect(60f, 80f, 780f, 560f);
        private Rect _savedRect;
        private Rect _badgeRect = new Rect(24f, 220f, BadgeSize, BadgeSize);
        private bool _collapsed;

        private bool _resizing;
        private Vector2 _resizeStart;
        private Vector2 _resizeOrigin;

        private bool _badgeDragging;
        private bool _badgeMoved;
        private Vector2 _badgeDragStart;
        private Vector2 _badgeOrigin;

        private string _status = string.Empty;
        private float _statusUntil;
        private bool _editingText;
        private bool _deactivatedForPlay;

        internal bool Visible
        {
            get { return !_collapsed; }
        }

        /// <summary>面板里有输入框正在获得焦点 —— 编辑器自己的数字/退格快捷键必须让路。</summary>
        internal static bool BlocksEditorKeyboard
        {
            get
            {
                PanelWindow window = Instance;
                return window != null && !window._collapsed && window._editingText;
            }
        }

        internal static void Notify(string text)
        {
            PanelWindow window = Instance;
            if (window != null) window.SetStatus(text);
        }

        // ------------------------------------------------------------------
        // 绑定 / 设置
        // ------------------------------------------------------------------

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
            _collapsed = Main.Settings.Collapsed;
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

            _badgeRect = new Rect(Main.Settings.BadgeX, Main.Settings.BadgeY, BadgeSize, BadgeSize);
            ClampBadge();
        }

        internal void Show()
        {
            Expand();
        }

        internal void Hide()
        {
            Collapse();
        }

        internal void Toggle()
        {
            if (_collapsed) Expand();
            else Collapse();
        }

        private void Expand()
        {
            _collapsed = false;
            Main.Settings.Collapsed = false;
            SaveSettings();
        }

        private void Collapse()
        {
            _collapsed = true;
            Main.Settings.Collapsed = true;
            PointerOverPanel = false;
            _host.DeactivateCurrent();
            SaveSettings();
        }

        private void SaveSettings()
        {
            if (Main.ModEntry != null) Main.Settings.Save(Main.ModEntry);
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
                PointerOverPanel = false;
                Log.Exception("NeoEditor 面板 Update 异常", ex);
            }
        }

        private void Tick()
        {
            if (!Main.Enabled)
            {
                PointerOverPanel = false;
                return;
            }

            if (Input.GetKeyDown(Main.Settings.Hotkey) && !IsTypingInInputField())
            {
                Toggle();
            }

            if (IsPlaying())
            {
                PointerOverPanel = false;

                if (!_deactivatedForPlay)
                {
                    _deactivatedForPlay = true;
                    _host.DeactivateCurrent();
                }

                return;
            }

            _deactivatedForPlay = false;

            Vector2 guiMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

            if (_collapsed)
            {
                PointerOverPanel = Main.Settings.ShowFloatingButton && _badgeRect.Contains(guiMouse);
                return;
            }

            PointerOverPanel = _rect.Contains(guiMouse);
            ShapePreview.Tick();
        }

        private void OnGUI()
        {
            if (_editor == null || !Main.Enabled || IsPlaying())
            {
                PointerOverPanel = false;
                _editingText = false;
                return;
            }

            try
            {
                UITheme.Ensure();

                if (_collapsed)
                {
                    _editingText = false;
                    if (Main.Settings.ShowFloatingButton) DrawBadge();
                    return;
                }

                HandleResize();
                _rect = GUILayout.Window(WindowId, _rect, DrawWindow, "NeoEditor", UITheme.Window);
                _editingText = UiKit.IsEditingText;

                if (Event.current.type == EventType.Repaint)
                {
                    GUI.DrawTexture(GripRect, UITheme.GripTexture);
                }

                if (Event.current.type == EventType.MouseUp && _rect != _savedRect)
                {
                    SaveRect();
                }
            }
            catch (Exception ex)
            {
                PointerOverPanel = false;
                _editingText = false;
                Log.Exception("NeoEditor 面板绘制异常", ex);
            }
        }

        private void OnDestroy()
        {
            ShapePreview.Disable();
            PastePreview.Disable();
            AngleLabels.Clear();
            _host.CloseAll();

            if (Instance == this) Instance = null;
            PointerOverPanel = false;
            _editingText = false;
        }

        // ------------------------------------------------------------------
        // 界面
        // ------------------------------------------------------------------

        private void DrawWindow(int id)
        {
            GUILayout.BeginHorizontal();

            _host.DrawSidebar(SidebarWidth, Collapse);

            GUILayout.Box(GUIContent.none, UITheme.VDivider, GUILayout.Width(1f), GUILayout.ExpandHeight(true));

            GUILayout.BeginVertical();
            GUILayout.Space(4f);

            _host.DrawCurrent();

            GUILayout.FlexibleSpace();
            UiKit.Divider();

            if (!string.IsNullOrEmpty(_status) && Time.unscaledTime < _statusUntil)
            {
                UiKit.Hint(_status);
            }
            else
            {
                UiKit.Hint(L.T("F8 收起 / 展开", "F8 collapse / expand"));
            }

            GUILayout.Space(2f);
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            // 只有标题栏可拖动
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        private void DrawBadge()
        {
            Event e = Event.current;

            if (e.type == EventType.MouseDown && e.button == 0 && _badgeRect.Contains(e.mousePosition))
            {
                _badgeDragging = true;
                _badgeMoved = false;
                _badgeDragStart = e.mousePosition;
                _badgeOrigin = _badgeRect.position;
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && _badgeDragging)
            {
                Vector2 delta = e.mousePosition - _badgeDragStart;
                if (delta.magnitude > 4f) _badgeMoved = true;
                _badgeRect.position = _badgeOrigin + delta;
                ClampBadge();
                e.Use();
            }
            else if (e.type == EventType.MouseUp && _badgeDragging)
            {
                _badgeDragging = false;
                SaveBadgePosition();

                if (!_badgeMoved) Expand();
                e.Use();
            }

            GUI.Box(_badgeRect, "N", UITheme.Badge);
        }

        // ------------------------------------------------------------------
        // 窗口缩放
        // ------------------------------------------------------------------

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
                    _rect.width = Mathf.Clamp(_resizeOrigin.x + delta.x, 620f, Mathf.Max(620f, Screen.width));
                    _rect.height = Mathf.Clamp(_resizeOrigin.y + delta.y, 420f, Mathf.Max(420f, Screen.height));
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
            SaveSettings();
        }

        private void SaveBadgePosition()
        {
            Main.Settings.BadgeX = _badgeRect.x;
            Main.Settings.BadgeY = _badgeRect.y;
            SaveSettings();
        }

        private void ClampRect()
        {
            float width = Mathf.Clamp(_rect.width, 620f, Mathf.Max(620f, Screen.width));
            float height = Mathf.Clamp(_rect.height, 420f, Mathf.Max(420f, Screen.height));
            float x = Mathf.Clamp(_rect.x, 0f, Mathf.Max(0f, Screen.width - 160f));
            float y = Mathf.Clamp(_rect.y, 0f, Mathf.Max(0f, Screen.height - 80f));
            _rect = new Rect(x, y, width, height);
        }

        private void ClampBadge()
        {
            float x = Mathf.Clamp(_badgeRect.x, 0f, Mathf.Max(0f, Screen.width - BadgeSize));
            float y = Mathf.Clamp(_badgeRect.y, 0f, Mathf.Max(0f, Screen.height - BadgeSize));
            _badgeRect = new Rect(x, y, BadgeSize, BadgeSize);
        }
    }
}
