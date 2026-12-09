using System.Collections.Generic;
using NeoEditor.UI;
using UnityEngine;

namespace NeoEditor.Core
{
    /// <summary>模块注册表 + 页签渲染。面板只跟这里打交道，不直接认识任何模块。</summary>
    internal sealed class ModuleHost
    {
        private readonly List<IEditorModule> _modules = new List<IEditorModule>();
        private int _current;

        internal IEditorModule Current
        {
            get { return _modules.Count == 0 ? null : _modules[_current]; }
        }

        internal int Count
        {
            get { return _modules.Count; }
        }

        internal int CurrentIndex
        {
            get { return _current; }
        }

        internal string GetDisplayName(int index)
        {
            return index >= 0 && index < _modules.Count ? _modules[index].DisplayName : string.Empty;
        }

        /// <summary>重新绑定编辑器时清空并重建（避免重复页签）。</summary>
        internal void Reset()
        {
            CloseAll();
            _modules.Clear();
            _current = 0;
        }

        internal IEditorModule Register(IEditorModule module)
        {
            if (module != null) _modules.Add(module);
            return module;
        }

        internal void StartAll(scnEditor editor)
        {
            for (int i = 0; i < _modules.Count; i++)
            {
                _modules[i].OnEditorStart(editor);
            }
        }

        internal void CloseAll()
        {
            for (int i = 0; i < _modules.Count; i++)
            {
                _modules[i].OnEditorClose();
            }
        }

        internal void Select(int index)
        {
            if (index == _current || index < 0 || index >= _modules.Count) return;

            IEditorModule previous = Current;
            if (previous != null) previous.OnDeactivate();

            _current = index;
        }

        internal void DeactivateCurrent()
        {
            IEditorModule module = Current;
            if (module != null) module.OnDeactivate();
        }

        /// <summary>左侧分类栏：模块列表 + 底部"收起"按钮。</summary>
        internal void DrawSidebar(float width, System.Action onCollapse)
        {
            GUILayout.BeginVertical(UITheme.Sidebar, GUILayout.Width(width), GUILayout.ExpandHeight(true));

            for (int i = 0; i < _modules.Count; i++)
            {
                bool active = i == _current;
                GUILayout.Space(2f);
                if (GUILayout.Button(_modules[i].DisplayName,
                        active ? UITheme.SidebarOn : UITheme.SidebarOff,
                        GUILayout.Height(34f), GUILayout.Width(width - 14f)))
                {
                    Select(i);
                }
            }

            GUILayout.FlexibleSpace();

            if (GUILayout.Button(L.T("收起面板", "Collapse"), UITheme.SidebarOff,
                    GUILayout.Height(30f), GUILayout.Width(width - 14f)))
            {
                if (onCollapse != null) onCollapse();
            }

            GUILayout.Space(2f);
            GUILayout.EndVertical();
        }

        internal void DrawTabs()
        {
            if (_modules.Count == 0) return;

            GUILayout.BeginHorizontal();
            int clicked = -1;
            for (int i = 0; i < _modules.Count; i++)
            {
                bool active = i == _current;
                string label = _modules[i].DisplayName;
                if (GUILayout.Button(label, active ? UITheme.TabOn : UITheme.TabOff, GUILayout.Height(26f)))
                {
                    clicked = i;
                }
            }

            GUILayout.EndHorizontal();

            if (clicked >= 0) Select(clicked);
        }

        internal void DrawCurrent()
        {
            IEditorModule module = Current;
            if (module != null) module.Draw();
        }
    }
}
