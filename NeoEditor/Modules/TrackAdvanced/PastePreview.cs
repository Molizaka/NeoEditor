using System;
using System.Collections.Generic;
using ADOFAI;
using UnityEngine;

namespace NeoEditor.Modules.TrackAdvanced
{
    /// <summary>
    /// 粘贴锚点半透明预览（移植自 AdvancedTrackEditor 的 TrackPastePreview）。
    /// 从锚点格（选区最后一格）开始，按待粘贴的角度序列依次生成临时格子。
    /// </summary>
    internal static class PastePreview
    {
        private const string RootName = "NeoEditorPastePreview";

        private static readonly List<float> Angles = new List<float>();
        private static readonly List<scrFloor> Floors = new List<scrFloor>();

        private static GameObject _root;
        private static int _signature;
        private static int _anchorId = -1;
        private static bool _building;
        private static float _nextCheck;

        internal static string LastError;

        internal static void Show(IEnumerable<float> angles, int anchorId)
        {
            Angles.Clear();
            Angles.AddRange(angles);
            _anchorId = anchorId;
            _signature = 0;
            Build();
        }

        internal static void Tick()
        {
            if (Angles.Count == 0 || scnEditor.instance == null) return;
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.05f;

            if (Signature() != _signature) Build();
        }

        internal static void Disable()
        {
            Angles.Clear();
            Clear();
            _signature = 0;
            _anchorId = -1;
            LastError = null;
        }

        private static void Build()
        {
            if (_building) return;
            _building = true;

            try
            {
                Clear();

                if (Angles.Count == 0 || scnEditor.instance == null) return;

                scrLevelMaker lm = scrLevelMaker.instance;
                if (lm == null || lm.meshFloor == null || lm.listFloors == null || lm.listFloors.Count == 0) return;
                if (scnEditor.instance.levelData.isOldLevel) return;

                List<scrFloor> floors = lm.listFloors;
                scrFloor anchor = _anchorId >= 0 && _anchorId < floors.Count
                    ? floors[_anchorId]
                    : floors[floors.Count - 1];

                if (anchor == null) return;

                _root = new GameObject(RootName);
                Vector3 position = anchor.transform.position;
                scrFloor previous = anchor;
                int sorting = 100 + floors.Count + Angles.Count;

                for (int i = 0; i < Angles.Count; i++)
                {
                    float angleValue = Angles[i];
                    double angle = angleValue == 999f
                        ? previous.entryangle
                        : (0f - angleValue + 90f) * Math.PI / 180.0;

                    position += scrMisc.getVectorFromAngle(angle, scrController.instance.tileSize);

                    GameObject go = UnityEngine.Object.Instantiate(lm.meshFloor, position, Quaternion.identity);
                    go.name = "NeoEditor Paste Preview #" + i;
                    go.transform.SetParent(_root.transform, true);

                    scrFloor floor = go.GetComponent<scrFloor>();
                    floor.entryangle = (angle + Math.PI) % (Math.PI * 2.0);
                    floor.exitangle = angle;
                    floor.prevfloor = previous;

                    if (previous != anchor)
                    {
                        previous.exitangle = angle;
                        previous.nextfloor = floor;
                        previous.midSpin = angleValue == 999f;
                        previous.UpdateAngle(true);
                    }

                    previous = floor;

                    floor.floorRenderer.color = new Color(0.3f, 0.95f, 0.9f, 0.38f);

                    if (floor.editorNumText != null && floor.editorNumText.letterText != null)
                    {
                        floor.editorNumText.letterText.gameObject.SetActive(false);
                    }

                    floor.SetSortingOrder(sorting * 5);
                    sorting--;

                    Floors.Add(floor);
                }

                if (previous != anchor)
                {
                    previous.nextfloor = null;
                    previous.midSpin = false;
                    previous.exitangle = (previous.entryangle + Math.PI) % (Math.PI * 2.0);
                    previous.UpdateAngle(true);
                }

                _signature = Signature();
            }
            catch (Exception ex)
            {
                LastError = ex.GetType().Name + ": " + ex.Message;
                Log.Exception("构建粘贴预览失败", ex);
                Clear();
            }
            finally
            {
                _building = false;
            }
        }

        private static int Signature()
        {
            int hash = 17;
            hash = hash * 31 + scrController.instance.tileSize.GetHashCode();

            List<scrFloor> floors = scrLevelMaker.instance != null ? scrLevelMaker.instance.listFloors : null;
            scrFloor anchor = floors != null && _anchorId >= 0 && _anchorId < floors.Count ? floors[_anchorId] : null;

            hash = hash * 31 + _anchorId;
            if (anchor != null)
            {
                Vector3 position = anchor.transform.position;
                hash = hash * 31 + position.x.GetHashCode();
                hash = hash * 31 + position.y.GetHashCode();
            }

            for (int i = 0; i < Angles.Count; i++) hash = hash * 31 + Angles[i].GetHashCode();

            return hash;
        }

        private static void Clear()
        {
            for (int i = 0; i < Floors.Count; i++)
            {
                if (Floors[i] != null) UnityEngine.Object.DestroyImmediate(Floors[i].gameObject);
            }

            Floors.Clear();

            if (_root != null)
            {
                UnityEngine.Object.DestroyImmediate(_root);
                _root = null;
            }
        }
    }
}
