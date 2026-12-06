using System;
using System.Collections.Generic;
using ADOFAI;
using NeoEditor.Core;
using UnityEngine;

namespace NeoEditor.Modules.MagicShape
{
    /// <summary>
    /// 实时半透明轨道预览 —— 逐行照搬 MagicShapeStandalone 2.2.0 的 PreviewManager。
    ///
    /// 除了命名空间/日志/错误上报以外，几何计算、对象创建顺序、字段赋值顺序
    /// 与原实现完全一致（不要"优化"这里的任何一行，改一处预览就会错位）。
    /// </summary>
    internal static class ShapePreview
    {
        private const string RootName = "NeoEditorPreview";

        internal static bool Enabled;
        internal static bool Playing;

        internal static int Start;
        internal static int End;
        internal static int Vertices = 2;
        internal static bool Inverse;
        internal static bool FollowEnd;

        internal static readonly List<scrFloor> FakeFloors = new List<scrFloor>();

        /// <summary>最近一次构建失败的原因（面板上直接显示，方便定位）。</summary>
        internal static string LastError;

        /// <summary>面板上显示的这行调试信息（截图就能定位问题）。</summary>
        internal static string DebugLine;

        private static int _lastSignature;
        private static float _nextCheckTime;
        private static float _retryAfter;
        private static bool _building;
        private static bool _dirty = true;
        private static int _loggedSignature;

        // ------------------------------------------------------------------

        internal static bool Enable(int start, int end, int vertices, bool inverse, bool followEnd, out string error)
        {
            error = null;
            LastError = null;

            if (scnEditor.instance == null || scrLevelMaker.instance == null)
            {
                error = L.T("请先进入关卡编辑器。", "Enter the level editor first.");
                return false;
            }

            if (scnEditor.instance.levelData.isOldLevel)
            {
                error = L.T("预览只支持角度数据格式的关卡。", "Preview only supports angle-data levels.");
                return false;
            }

            if (vertices < 2)
            {
                error = L.T("顶点数必须至少为 2。", "Vertices must be at least 2.");
                return false;
            }

            int count = scrLevelMaker.instance.listFloors.Count;
            if (count == 0)
            {
                error = L.T("谱面还没有格子。", "The chart has no tiles yet.");
                return false;
            }

            FollowEnd = followEnd;
            Start = Mathf.Clamp(start, 0, count - 1);
            End = followEnd ? count - 1 : Mathf.Clamp(end, 0, count - 1);

            if (Start > End)
            {
                int swap = Start;
                Start = End;
                End = swap;
            }

            Vertices = vertices;
            Inverse = inverse;
            Enabled = true;
            Playing = false;
            _lastSignature = 0;
            _dirty = true;
            _retryAfter = 0f;

            TryBuild();
            return true;
        }

        internal static void Disable()
        {
            Enabled = false;
            FollowEnd = false;
            _lastSignature = 0;
            ClearFakeFloors();
        }

        /// <summary>轨道被改动后调用：只打标记，下一帧再重建（避免在 MakeLevel 中途构造对象）。</summary>
        internal static void MarkDirty()
        {
            _dirty = true;
        }

        internal static void Rebuild()
        {
            if (scnEditor.instance == null || Playing) return;
            _dirty = true;
            TryBuild();
        }

        private static void TryBuild()
        {
            if (_building) return;

            try
            {
                Build();
                _dirty = false;
                if (LastError != null) LastError = null;
            }
            catch (Exception ex)
            {
                // 关键：失败不再关掉预览，只记录并在 1 秒后重试。
                // 否则只要有一次在轨道重建中途构建失败，预览就永久消失（表现就是"改了轨道预览就没了"）。
                _dirty = false;
                _retryAfter = Time.unscaledTime + 0.75f;
                LastError = ex.GetType().Name + ": " + ex.Message;
                Log.Exception("构建形状预览失败（保留旧预览并自动重试）", ex);
            }
        }

        internal static void Tick()
        {
            if (!Enabled || Playing || _building) return;
            if (Time.unscaledTime < _retryAfter) return;
            if (Time.unscaledTime < _nextCheckTime) return;

            _nextCheckTime = Time.unscaledTime + 0.05f;

            if (scrLevelMaker.instance == null) return;
            List<scrFloor> floors = scrLevelMaker.instance.listFloors;
            if (floors == null || floors.Count == 0) return;

            if (FollowEnd) End = floors.Count - 1;

            if (!_dirty && ComputeSignature() == _lastSignature) return;

            TryBuild();
        }

        internal static int CurrentEnd()
        {
            if (scrLevelMaker.instance == null) return End;
            List<scrFloor> floors = scrLevelMaker.instance.listFloors;
            if (floors == null || floors.Count == 0) return End;
            return FollowEnd ? floors.Count - 1 : Mathf.Clamp(End, 0, floors.Count - 1);
        }

        internal static void ClearFakeFloors()
        {
            for (int i = 0; i < FakeFloors.Count; i++)
            {
                if (FakeFloors[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(FakeFloors[i].gameObject);
                }
            }

            FakeFloors.Clear();

            GameObject root = GameObject.Find(RootName);
            if (root != null)
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // ------------------------------------------------------------------

        private static void Build()
        {
            if (_building) return;
            _building = true;

            try
            {
                if (!Enabled || Playing || scnEditor.instance == null || scrLevelMaker.instance == null) return;

                scrLevelMaker lm = scrLevelMaker.instance;
                List<scrFloor> listFloors = lm.listFloors;
                if (listFloors == null || listFloors.Count == 0) return;
                if (scnEditor.instance.levelData.isOldLevel) return;

                if (FollowEnd) End = listFloors.Count - 1;

                int num = Mathf.Clamp(Start, 0, listFloors.Count - 1);
                int num2 = Mathf.Clamp(End, 0, listFloors.Count - 1);
                if (num > num2)
                {
                    int swap = num;
                    num = num2;
                    num2 = swap;
                }

                GameObject root = new GameObject(RootName + "_tmp");
                Vector3 position = listFloors[num2].transform.position;
                scrFloor previous = null;
                int sorting = 100 + listFloors.Count + (num2 - num + 1) * (Vertices - 1);
                int sign = Inverse ? -1 : 1;
                List<scrFloor> pending = new List<scrFloor>();

                for (int layer = 1; layer < Vertices; layer++)
                {
                    for (int j = num; j <= num2; j++)
                    {
                        float direction = j == 0 ? 0f : listFloors[j].floatDirection;

                        double angle = direction != 999f
                            ? (0f - direction + 90f + 360f / Vertices * layer * sign) * Math.PI / 180.0
                            : (previous != null ? previous.entryangle : listFloors[num2].entryangle);

                        position += scrMisc.getVectorFromAngle(angle, scrController.instance.tileSize);

                        GameObject go = UnityEngine.Object.Instantiate(lm.meshFloor, position, Quaternion.identity);
                        go.name = "NeoEditor Preview #" + j;
                        go.transform.SetParent(root.transform, true);

                        scrFloor floor = go.GetComponent<scrFloor>();
                        floor.entryangle = (angle + Math.PI) % (Math.PI * 2.0);
                        floor.exitangle = angle;
                        floor.prevfloor = previous;

                        if (previous != null)
                        {
                            previous.exitangle = angle;
                            previous.nextfloor = floor;
                            previous.midSpin = direction == 999f;
                            previous.UpdateAngle(true);
                        }

                        previous = floor;

                        floor.floorRenderer.color = new Color(1f, 1f, 1f, 0.42f);

                        if (floor.editorNumText != null && floor.editorNumText.letterText != null)
                        {
                            floor.editorNumText.letterText.gameObject.SetActive(false);
                        }

                        floor.SetSortingOrder(sorting * 5);
                        sorting--;

                        pending.Add(floor);
                    }
                }

                if (previous != null)
                {
                    previous.nextfloor = null;
                    previous.midSpin = false;
                    previous.exitangle = (previous.entryangle + Math.PI) % (Math.PI * 2.0);
                    previous.UpdateAngle(true);
                }

                // 构建成功才替换旧预览：失败时旧预览继续留在场景里，不会"改一次轨道就没了"
                ClearFakeFloors();
                root.name = RootName;
                FakeFloors.AddRange(pending);

                _lastSignature = ComputeSignature();

                if (FakeFloors.Count > 0)
                {
                    Vector3 first = FakeFloors[0].transform.position;
                    Vector3 lastPos = FakeFloors[FakeFloors.Count - 1].transform.position;
                    DebugLine = string.Format(
                        "{0} tiles | #{1}->#{2} V={3} inv={4} | tileSize={5:0.###} | first=({6:0.##},{7:0.##}) last=({8:0.##},{9:0.##}) | base=({10:0.##},{11:0.##})",
                        FakeFloors.Count, num, num2, Vertices, Inverse,
                        scrController.instance.tileSize,
                        first.x, first.y, lastPos.x, lastPos.y,
                        listFloors[num2].transform.position.x, listFloors[num2].transform.position.y);

                    if (_lastSignature != _loggedSignature)
                    {
                        _loggedSignature = _lastSignature;
                        Log.Info("ShapePreview: " + DebugLine);
                    }
                }
                else
                {
                    DebugLine = "0 tiles (start/end out of range?)";
                }
            }
            catch
            {
                // 半成品临时根节点要清掉，但旧预览必须保留
                CleanupTempRoot();
                throw;
            }
            finally
            {
                _building = false;
            }
        }

        private static void CleanupTempRoot()
        {
            GameObject temp = GameObject.Find(RootName + "_tmp");
            if (temp != null) UnityEngine.Object.DestroyImmediate(temp);
        }

        private static int ComputeSignature()
        {
            List<scrFloor> listFloors = scrLevelMaker.instance.listFloors;

            int num = Mathf.Clamp(Start, 0, listFloors.Count - 1);
            int num2 = Mathf.Clamp(CurrentEnd(), 0, listFloors.Count - 1);
            if (num > num2)
            {
                int swap = num;
                num = num2;
                num2 = swap;
            }

            int hash = 17;
            hash = hash * 31 + listFloors.Count;
            hash = hash * 31 + num;
            hash = hash * 31 + num2;
            hash = hash * 31 + Vertices;
            hash = hash * 31 + Inverse.GetHashCode();
            hash = hash * 31 + scrController.instance.tileSize.GetHashCode();

            for (int i = num; i <= num2; i++)
            {
                scrFloor floor = listFloors[i];
                Vector3 pos = floor.transform.position;
                hash = hash * 31 + floor.floatDirection.GetHashCode();
                hash = hash * 31 + floor.entryangle.GetHashCode();
                hash = hash * 31 + floor.exitangle.GetHashCode();
                hash = hash * 31 + floor.midSpin.GetHashCode();
                hash = hash * 31 + pos.x.GetHashCode();
                hash = hash * 31 + pos.y.GetHashCode();
            }

            return hash;
        }
    }
}
