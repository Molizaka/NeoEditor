using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using ADOFAI;
using HarmonyLib;
using NeoEditor.Core;

namespace NeoEditor.Modules.TrackAdvanced
{
    /// <summary>
    /// 轨道高级操作核心（移植自 AdvancedTrackEditor 1.6.1 的 EditorWindow 计算部分）。
    ///
    /// 全部只改 levelData.angleData（新版角度格式），然后 RemakePath。
    /// 旧版 pathData 关卡一律拒绝 —— 与原模组一致。
    /// </summary>
    internal static class TrackOps
    {
        internal static List<scrFloor> GetSelection(scnEditor editor)
        {
            List<scrFloor> result = new List<scrFloor>();
            if (editor == null) return result;

            List<scrFloor> selected = editor.selectedFloors;
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] != null) result.Add(selected[i]);
            }

            result.Sort((a, b) => a.seqID.CompareTo(b.seqID));
            return result;
        }

        internal static string SelectionKey(List<scrFloor> selection)
        {
            // 只拼 seqID，避免每次分配大字符串
            if (selection.Count == 0) return string.Empty;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(selection.Count * 4);
            for (int i = 0; i < selection.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(selection[i].seqID);
            }

            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // 旋转（实时滑杆）
        // ------------------------------------------------------------------

        /// <summary>记录选区基线（angleData 中每格旋转前的值）。</summary>
        internal static void CaptureBaseline(scnEditor editor, List<scrFloor> selection, List<int> ids, List<float> angles)
        {
            ids.Clear();
            angles.Clear();

            List<float> angleData = editor.levelData.angleData;
            for (int i = 0; i < selection.Count; i++)
            {
                int seq = selection[i].seqID;
                int index = seq - 1;
                if (seq <= 0 || index < 0 || index >= angleData.Count) continue;
                ids.Add(seq);
                angles.Add(angleData[index]);
            }
        }

        internal static void ApplyRotation(scnEditor editor, List<int> ids, List<float> baseline, float degrees)
        {
            List<float> angleData = editor.levelData.angleData;
            for (int i = 0; i < ids.Count && i < baseline.Count; i++)
            {
                int index = ids[i] - 1;
                if (index < 0 || index >= angleData.Count) continue;

                float value = baseline[i];
                angleData[index] = value == 999f ? 999f : Normalize(value - degrees);
            }

            editor.RemakePath(true, true);
        }

        // ------------------------------------------------------------------
        // 镜像
        // ------------------------------------------------------------------

        internal static bool Mirror(scnEditor editor, List<scrFloor> selection, bool axisX, out string message)
        {
            message = null;
            if (!CanTransform(editor, selection, out message)) return false;

            using (new SaveStateScope(editor))
            {
                List<float> angleData = editor.levelData.angleData;
                for (int i = 0; i < selection.Count; i++)
                {
                    int seq = selection[i].seqID;
                    if (seq <= 0) continue;

                    int index = seq - 1;
                    if (index < 0 || index >= angleData.Count) continue;
                    angleData[index] = MirrorAngle(angleData[index], axisX);
                }

                editor.RemakePath(true, true);
            }

            message = L.T("已沿 ", "Mirrored along ") + (axisX ? "X" : "Y") + L.T(" 轴镜像选区。", " axis.");
            return true;
        }

        internal static float MirrorAngle(float angle, bool axisX)
        {
            if (angle == 999f) return angle;
            return Normalize(axisX ? 180f - angle : 0f - angle);
        }

        // ------------------------------------------------------------------
        // 复制 / 粘贴
        // ------------------------------------------------------------------

        internal static bool Copy(scnEditor editor, List<scrFloor> selection, List<float> clipboard, out int anchorId, out string message)
        {
            clipboard.Clear();
            anchorId = -1;
            message = null;

            for (int i = 0; i < selection.Count; i++)
            {
                if (selection[i].seqID <= 0) continue;
                clipboard.Add(selection[i].floatDirection);
            }

            if (clipboard.Count == 0)
            {
                message = L.T("请先选择至少一个普通轨道格。", "Select at least one normal tile first.");
                return false;
            }

            anchorId = selection[selection.Count - 1].seqID;
            message = string.Format(L.T("已复制 {0} 格轨道。", "Copied {0} tiles."), clipboard.Count);
            return true;
        }

        internal static bool Paste(
            scnEditor editor,
            List<float> unit,
            ref int anchorId,
            int count,
            bool mirror,
            bool axisX,
            bool connect,
            out string message)
        {
            message = null;

            if (unit == null || unit.Count == 0)
            {
                message = L.T("请先复制一段轨道。", "Copy a track segment first.");
                return false;
            }

            if (editor == null || editor.levelData.isOldLevel)
            {
                message = L.T("粘贴只支持新版角度数据关卡。", "Paste only supports angle-data levels.");
                return false;
            }

            if (count < 1) count = 1;

            List<float> angles = mirror
                ? BuildMirrorAngles(unit, axisX, connect)
                : new List<float>(unit);
            angles = BuildRepeatedAngles(angles, count);

            int index = anchorId >= 0 ? anchorId : editor.levelData.angleData.Count;
            if (index < 0) index = 0;
            if (index > editor.levelData.angleData.Count) index = editor.levelData.angleData.Count;

            using (new SaveStateScope(editor))
            {
                OffsetFloorIds(editor, index, angles.Count);
                editor.levelData.angleData.InsertRange(index, angles);
                anchorId = index + angles.Count;
                editor.RemakePath(true, true);
            }

            message = string.Format(mirror
                    ? L.T("已镜像粘贴 {0} 格轨道。", "Mirrored-pasted {0} tiles.")
                    : L.T("已批量粘贴 {0} 格轨道。", "Pasted {0} tiles."),
                angles.Count);

            // 选中刚粘贴出来的部分（RemakePath 会复用旧对象，floors 列表此时有效）
            try
            {
                if (index + 1 < editor.floors.Count && index + angles.Count < editor.floors.Count)
                {
                    editor.MultiSelectFloors(editor.floors[index + 1], editor.floors[index + angles.Count], false);
                }
            }
            catch (Exception ex)
            {
                Log.Exception("粘贴后选中新轨道失败（不影响已写入数据）", ex);
            }

            return true;
        }

        internal static List<float> BuildMirrorAngles(List<float> source, bool axisX, bool connect)
        {
            List<float> result = new List<float>(source.Count);

            if (!connect)
            {
                for (int i = 0; i < source.Count; i++) result.Add(MirrorAngle(source[i], axisX));
                return result;
            }

            // 连续连接：反序 + 旋转 180°，让首尾与原方向衔接
            for (int i = source.Count - 1; i >= 0; i--)
            {
                float angle = source[i];
                result.Add(angle == 999f ? 999f : MirrorAngle(angle + 180f, axisX));
            }

            return result;
        }

        internal static List<float> BuildRepeatedAngles(List<float> unit, int count)
        {
            if (count < 1) count = 1;
            List<float> result = new List<float>(unit.Count * count);
            for (int i = 0; i < count; i++) result.AddRange(unit);
            return result;
        }

        /// <summary>scnEditor.OffsetFloorIDsInEvents 是 private，用反射调（原模组同做法）。</summary>
        internal static void OffsetFloorIds(scnEditor editor, int startFloorId, int offset)
        {
            MethodInfo method = AccessTools.Method(typeof(scnEditor), "OffsetFloorIDsInEvents",
                new[] { typeof(int), typeof(int) });
            if (method == null)
            {
                Log.Warn("找不到 scnEditor.OffsetFloorIDsInEvents，粘贴后事件楼层号可能错位。");
                return;
            }

            method.Invoke(editor, new object[] { startFloorId, offset });
        }

        // ------------------------------------------------------------------
        // 数学 / 显示
        // ------------------------------------------------------------------

        internal static bool CanTransform(scnEditor editor, List<scrFloor> selection, out string message)
        {
            message = null;
            if (editor == null || !editor.initialized)
            {
                message = L.T("请先进入关卡编辑器。", "Enter the level editor first.");
                return false;
            }

            if (editor.levelData.isOldLevel)
            {
                message = L.T("变换功能仅支持新版角度数据关卡。", "Transforms only support angle-data levels.");
                return false;
            }

            if (selection == null || selection.Count == 0)
            {
                message = L.T("请先选择至少一个普通轨道格。", "Select at least one normal tile first.");
                return false;
            }

            return true;
        }

        internal static double GetTravelAngle(scrFloor floor)
        {
            if (floor == null || floor.nextfloor == null) return 0.0;

            double direction = GetDirection(floor);
            double next = GetDirection(floor.nextfloor);
            bool old = scnEditor.instance.levelData.isOldLevel;

            double angle = old
                ? (floor.isCCW ? direction - next : 0.0 - direction + next)
                : (floor.isCCW ? 0.0 - direction + next : direction - next);

            angle += 180.0;

            if (floor.numPlanets > 2 && floor.prevfloor != null && !floor.prevfloor.midSpin)
            {
                angle -= 180f * (floor.numPlanets - 2) / floor.numPlanets;
            }

            angle %= 360.0;
            if (angle < 0.0) angle += 360.0;
            return angle == 0.0 ? 360.0 : angle;
        }

        internal static double GetDirection(scrFloor floor)
        {
            if (floor == null) return 0.0;

            if (scnEditor.instance.levelData.isOldLevel) return floor.floatDirection;
            if (floor.seqID == 0) return 0.0;

            if (floor.prevfloor != null && floor.prevfloor.midSpin)
            {
                return Normalize((float)GetDirection(floor.prevfloor) + 180f);
            }

            int index = floor.seqID - 1;
            List<float> angleData = scnEditor.instance.levelData.angleData;
            return index >= 0 && index < angleData.Count
                ? Normalize(angleData[index])
                : Normalize(floor.floatDirection);
        }

        internal static float Normalize(float value)
        {
            value %= 360f;
            if (value < 0f) value += 360f;
            return value;
        }

        internal static string Format(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
