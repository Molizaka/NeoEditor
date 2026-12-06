using UnityEngine;

namespace NeoEditor
{
    /// <summary>编辑器场景内的面板宿主。面板 GameObject 不开 DontDestroyOnLoad，
    /// 随场景卸载自动销毁，避免在非编辑器场景残留。</summary>
    internal static class PanelHost
    {
        internal static void Attach(scnEditor editor)
        {
            if (editor == null) return;

            PanelWindow existing = PanelWindow.Instance;
            if (existing != null)
            {
                existing.Bind(editor);
                return;
            }

            GameObject go = new GameObject("NeoEditor.PanelWindow");
            go.hideFlags = HideFlags.HideInHierarchy;
            PanelWindow window = go.AddComponent<PanelWindow>();
            window.Bind(editor);
            Log.Info("NeoEditor panel attached to editor scene.");
        }

        internal static void Destroy()
        {
            PanelWindow window = PanelWindow.Instance;
            if (window != null)
            {
                Object.Destroy(window.gameObject);
            }

            PanelWindow.Instance = null;
            PanelWindow.PointerOverPanel = false;
        }
    }
}
