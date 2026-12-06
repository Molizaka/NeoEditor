using System;
using System.Collections.Generic;
using System.Text;
using ADOFAI;
using NeoEditor.Core;

namespace NeoEditor.Modules.MagicShape
{
    internal enum MultiplyMode
    {
        Bpm,
        Multiplier,
        Angle
    }

    internal enum SpeedOutput
    {
        Bpm,
        Multiplier
    }

    internal enum DirectionMode
    {
        None,
        Internal,
        External
    }

    internal enum SpeedEventOrder
    {
        SpeedFirst,
        TwirlFirst
    }

    /// <summary>
    /// 轨道相乘 / 创建形状 的核心算法。
    ///
    /// 逻辑参考 MagicShapeStandalone 2.2.0 的 MagicShapeCore（作者：启辰），
    /// 但在新版游戏（r150）API 上重写：
    ///   - 用 SaveStateScope 取代反射调用 private SaveState；
    ///   - 事件属性统一通过 LevelEvent 索引器写入，且枚举值用游戏自己的类型
    ///     （SpeedType / AngleCorrectionDirection），避免装箱类型不匹配；
    ///   - 不再反射修改 unsavedChanges（SaveState 内部已经置脏）。
    /// </summary>
    internal static class ShapeOperations
    {
        internal const string PathChars = "UoTEJpRAMCBYDVFZNxLWHQGq";

        /// <summary>暂停 / 长按 / 自由漫游会让"每格角度 ↔ BPM"的换算失真，直接拒绝。</summary>
        private static readonly LevelEventType[] Incompatible =
        {
            LevelEventType.Hold,
            LevelEventType.Pause,
            LevelEventType.FreeRoam
        };

        // ------------------------------------------------------------------
        // 选区
        // ------------------------------------------------------------------

        internal static bool TryGetRange(scnEditor editor, out int start, out int end, out string error)
        {
            start = 0;
            end = 0;
            error = null;

            if (editor == null || !editor.initialized)
            {
                error = L.T("请先进入关卡编辑器。", "Enter the level editor first.");
                return false;
            }

            List<scrFloor> selection = Selection(editor);
            if (selection == null || selection.Count < 2)
            {
                error = L.T("请至少选中两个连续格子。", "Select at least two consecutive tiles.");
                return false;
            }

            start = selection[0].seqID;
            end = selection[selection.Count - 1].seqID;
            return true;
        }

        private static List<scrFloor> Selection(scnEditor editor)
        {
            List<scrFloor> list = new List<scrFloor>();
            List<scrFloor> selected = editor.selectedFloors;
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] != null) list.Add(selected[i]);
            }

            if (list.Count <= 1) return null;
            list.Sort((a, b) => a.seqID.CompareTo(b.seqID));
            return list;
        }

        // ------------------------------------------------------------------
        // 轨道相乘
        // ------------------------------------------------------------------

        internal static bool Multiply(
            scnEditor editor,
            MultiplyMode mode,
            double value,
            SpeedOutput output,
            DirectionMode direction,
            SpeedEventOrder order,
            bool correctionEnabled,
            int correctionDir,
            out string message)
        {
            message = null;

            int start;
            int end;
            string rangeError;
            if (!TryGetRange(editor, out start, out end, out rangeError))
            {
                message = rangeError;
                return false;
            }

            try
            {
                using (new SaveStateScope(editor))
                {
                    bool ok;
                    string detail;
                    switch (mode)
                    {
                        case MultiplyMode.Bpm:
                            ok = MultiplyByBpm(editor, start, end, value, output, direction, order, out detail);
                            break;
                        case MultiplyMode.Multiplier:
                            ok = MultiplyByMultiplier(editor, start, end, value, output, direction, order, out detail);
                            break;
                        default:
                            ok = MultiplyByAngle(editor, start, end, value, output, correctionEnabled, correctionDir, out detail);
                            break;
                    }

                    if (!ok)
                    {
                        message = detail;
                        return false;
                    }

                    editor.RemakePath(true, true);
                    message = L.T("处理完成。", "Done.");
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Exception("轨道相乘失败", ex);
                message = L.T("执行失败，详情已写入 UMM 日志。", "Failed. See the UMM log for details.");
                return false;
            }
        }

        private static bool MultiplyByBpm(
            scnEditor editor, int start, int end, double bpm, SpeedOutput output,
            DirectionMode direction, SpeedEventOrder order, out string error)
        {
            error = null;

            List<LevelEvent> remove = new List<LevelEvent>();
            List<LevelEventType> bad = new List<LevelEventType>();

            List<LevelEvent> events = editor.events;
            for (int i = 0; i < events.Count; i++)
            {
                LevelEvent e = events[i];
                if (!InRange(e, start, end)) continue;

                if (e.eventType == LevelEventType.SetSpeed
                    || (e.eventType == LevelEventType.Twirl && direction != DirectionMode.None))
                {
                    remove.Add(e);
                }
                else if (IsIncompatible(e.eventType) && !bad.Contains(e.eventType))
                {
                    bad.Add(e.eventType);
                }
            }

            if (bad.Count > 0)
            {
                error = IncompatibleMessage();
                return false;
            }

            for (int i = 0; i < remove.Count; i++) events.Remove(remove[i]);

            editor.ApplyEventsToFloors();
            ApplyDirection(editor, direction, start, end);
            editor.ApplyEventsToFloors();

            scrFloor before = GetFloor(start - 1);
            double previous = editor.levelData.bpm * (before != null ? before.speed : 1f);

            for (int i = start; i <= end; i++)
            {
                scrFloor floor = GetFloor(i);
                if (floor == null || floor.nextfloor == null || floor.midSpin) continue;

                double target = bpm * GetAngleLength(floor) / 180.0;
                if (Math.Abs(target - previous) <= 0.001) continue;

                AddSpeedEvent(editor, EventFloor(floor), target, previous, output, order, null);
                previous = target;
            }

            return true;
        }

        private static bool MultiplyByMultiplier(
            scnEditor editor, int start, int end, double multiplier, SpeedOutput output,
            DirectionMode direction, SpeedEventOrder order, out string error)
        {
            error = null;

            if (multiplier <= 0.0)
            {
                error = L.T("倍数必须大于 0。", "The multiplier must be greater than 0.");
                return false;
            }

            Dictionary<int, LevelEvent> speedByFloor = new Dictionary<int, LevelEvent>();
            List<LevelEvent> remove = new List<LevelEvent>();
            List<LevelEventType> bad = new List<LevelEventType>();

            List<LevelEvent> events = editor.events;
            for (int i = 0; i < events.Count; i++)
            {
                LevelEvent e = events[i];
                if (!InRange(e, start, end)) continue;

                if (e.eventType == LevelEventType.SetSpeed)
                {
                    speedByFloor[e.floor] = e;
                }
                else if (e.eventType == LevelEventType.Twirl && direction != DirectionMode.None)
                {
                    remove.Add(e);
                }
                else if (IsIncompatible(e.eventType) && !bad.Contains(e.eventType))
                {
                    bad.Add(e.eventType);
                }
            }

            if (bad.Count > 0)
            {
                error = IncompatibleMessage();
                return false;
            }

            for (int i = 0; i < remove.Count; i++) events.Remove(remove[i]);

            editor.ApplyEventsToFloors();
            ApplyDirection(editor, direction, start, end);
            editor.ApplyEventsToFloors();

            scrFloor before = GetFloor(start - 1);
            double previous = editor.levelData.bpm * (before != null ? before.speed : 1f);

            for (int i = start; i <= end; i++)
            {
                scrFloor floor = GetFloor(i);
                if (floor == null || floor.nextfloor == null || floor.midSpin) continue;

                double target = floor.speed * (double)editor.levelData.bpm * multiplier;
                int eventFloor = EventFloor(floor);

                LevelEvent existing;
                speedByFloor.TryGetValue(eventFloor, out existing);

                if (Math.Abs(target / previous - 1.0) <= 1e-06)
                {
                    if (existing != null) events.Remove(existing);
                    continue;
                }

                if (existing != null) events.Remove(existing);
                AddSpeedEvent(editor, eventFloor, target, previous, output, order, existing);
                previous = target;
            }

            return true;
        }

        private static bool MultiplyByAngle(
            scnEditor editor, int start, int end, double multiplier,
            SpeedOutput output, bool correctionEnabled, int correctionDir, out string error)
        {
            error = null;

            if (multiplier <= 0.0)
            {
                error = L.T("倍数必须大于 0。", "The multiplier must be greater than 0.");
                return false;
            }

            List<LevelEventType> bad = new List<LevelEventType>();
            List<LevelEvent> events = editor.events;
            for (int i = 0; i < events.Count; i++)
            {
                LevelEvent e = events[i];
                if (!InRange(e, start, end)) continue;
                if (IsIncompatible(e.eventType) && !bad.Contains(e.eventType)) bad.Add(e.eventType);
            }

            if (bad.Count > 0)
            {
                error = IncompatibleMessage();
                return false;
            }

            bool oldLevel = editor.levelData.isOldLevel;
            StringBuilder path = new StringBuilder(editor.levelData.pathData);
            List<float> angles = new List<float>(editor.levelData.angleData);

            double accumulated = 0.0;

            for (int i = start; i <= end - 1; i++)
            {
                scrFloor floor = GetFloor(i);
                if (floor == null || floor.nextfloor == null || floor.midSpin || floor.seqID == 0) continue;

                scrFloor next = GetFloor(floor.seqID + 1);
                double angle = GetAngle(next);
                double length = GetAngleLength(floor);

                double delta = FixAngle(
                    (length / multiplier - length)
                    * (floor.isCCW ? -1 : 1)
                    * (oldLevel ? 1 : -1));

                accumulated = FixAngle(accumulated + delta);
                float newAngle = (float)FixAngle(angle + accumulated);

                if (length / multiplier > 360.0)
                {
                    if (!correctionEnabled)
                    {
                        error = string.Format(
                            L.T("第 {0} 格产生超过 360° 的角度，请开启角度校正。",
                                "Tile {0} would exceed 360 degrees; enable angle correction."),
                            floor.seqID);
                        return false;
                    }

                    int duration = (int)(length / multiplier / 360.0) + 1;
                    LevelEvent pause = new LevelEvent(floor.seqID, LevelEventType.Pause);
                    pause["duration"] = (float)duration;
                    pause["angleCorrectionDir"] = correctionDir > 0
                        ? AngleCorrectionDirection.Forward
                        : AngleCorrectionDirection.Backward;
                    events.Add(pause);
                }

                if (oldLevel)
                {
                    int index = (int)newAngle / 15;
                    if (index < 0 || index >= PathChars.Length)
                    {
                        error = string.Format(
                            L.T("第 {0} 格无法转换为旧格式支持的 15° 倍数。",
                                "Tile {0} cannot be expressed as a 15 degree step in legacy format."),
                            floor.seqID + 1);
                        return false;
                    }

                    path.Remove(floor.seqID, 1).Insert(floor.seqID, PathChars[index]);
                }
                else
                {
                    if (floor.seqID < angles.Count) angles[floor.seqID] = newAngle;
                }
            }

            editor.levelData.pathData = path.ToString();
            editor.levelData.angleData = angles;

            return true;
        }

        // ------------------------------------------------------------------
        // 创建形状
        // ------------------------------------------------------------------

        internal static bool CreateShape(scnEditor editor, int start, int end, int vertices, bool inverse, out string message)
        {
            message = null;

            if (editor == null || !editor.initialized || scrLevelMaker.instance == null)
            {
                message = L.T("请先进入关卡编辑器。", "Enter the level editor first.");
                return false;
            }

            if (editor.levelData.isOldLevel)
            {
                message = L.T("创建形状只支持角度数据格式的关卡。", "Shape creation only supports angle-data levels.");
                return false;
            }

            if (vertices < 2)
            {
                message = L.T("顶点数必须至少为 2。", "Vertices must be at least 2.");
                return false;
            }

            try
            {
                List<scrFloor> floors = scrLevelMaker.instance.listFloors;
                int count = floors.Count;
                start = Math.Max(0, Math.Min(start, count - 1));
                end = Math.Max(0, Math.Min(end, count - 1));
                if (start > end)
                {
                    int swap = end;
                    end = start;
                    start = swap;
                }

                using (new SaveStateScope(editor))
                {
                    int sign = inverse ? -1 : 1;
                    List<float> insert = new List<float>();

                    for (int layer = 1; layer < vertices; layer++)
                    {
                        for (int j = start; j <= end; j++)
                        {
                            float direction = j == 0 ? 0f : floors[j].floatDirection;
                            insert.Add(direction == 999f
                                ? 999f
                                : direction - 360f / vertices * layer * sign);
                        }
                    }

                    editor.levelData.angleData.InsertRange(end, insert);
                    editor.RemakePath(true, true);

                    message = string.Format(
                        L.T("已创建 {0} 重形状，共插入 {1} 个格子。",
                            "Created a {0}-fold shape, inserted {1} tiles."),
                        vertices, insert.Count);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Exception("创建形状失败", ex);
                message = L.T("创建失败，详情已写入 UMM 日志。", "Failed. See the UMM log for details.");
                return false;
            }
        }

        // ------------------------------------------------------------------
        // 底层工具（与 MagicShapeCore 等价）
        // ------------------------------------------------------------------

        private static void ApplyDirection(scnEditor editor, DirectionMode direction, int start, int end)
        {
            if (direction == DirectionMode.None) return;

            scrFloor first = GetFloor(start);
            if (first == null) return;

            bool ccw = first.isCCW;

            for (int i = start; i <= end; i++)
            {
                scrFloor floor = GetFloor(i);
                if (floor == null || floor.nextfloor == null || floor.midSpin) continue;

                double length = GetAngleLength(floor, ccw);
                bool internalShorter = length > GetAngleLength(floor, !ccw);
                if ((direction == DirectionMode.Internal) == internalShorter)
                {
                    editor.events.Add(new LevelEvent(EventFloor(floor), LevelEventType.Twirl));
                    ccw = !ccw;
                }
            }
        }

        private static void AddSpeedEvent(
            scnEditor editor, int floor, double bpm, double previous,
            SpeedOutput output, SpeedEventOrder order, LevelEvent existing)
        {
            LevelEvent ev = existing ?? new LevelEvent(floor, LevelEventType.SetSpeed);
            ev.floor = floor;

            if (output == SpeedOutput.Bpm)
            {
                ev["speedType"] = SpeedType.Bpm;
                ev["beatsPerMinute"] = (float)bpm;
            }
            else
            {
                ev["speedType"] = SpeedType.Multiplier;
                ev["bpmMultiplier"] = (float)(bpm / previous);
            }

            if (order == SpeedEventOrder.TwirlFirst)
            {
                editor.events.Add(ev);
            }
            else
            {
                editor.events.Insert(0, ev);
            }
        }

        private static bool IsIncompatible(LevelEventType type)
        {
            for (int i = 0; i < Incompatible.Length; i++)
            {
                if (Incompatible[i] == type) return true;
            }

            return false;
        }

        private static string IncompatibleMessage()
        {
            return L.T("选区中包含暂停、长按或自由漫游等不兼容事件，请先移除后重试。",
                "The selection contains Pause / Hold / FreeRoam events. Remove them and try again.");
        }

        private static bool InRange(LevelEvent e, int start, int end)
        {
            return e.floor >= start && e.floor <= end;
        }

        private static int EventFloor(scrFloor floor)
        {
            int id = floor.seqID;
            while (id > 0)
            {
                scrFloor previous = GetFloor(id - 1);
                if (previous == null || !previous.midSpin) break;
                id--;
            }

            return id;
        }

        internal static double GetAngleLength(scrFloor floor)
        {
            return GetAngleLength(floor, null);
        }

        internal static double GetAngleLength(scrFloor floor, bool? ccw)
        {
            double angle = GetAngle(floor);
            bool useCcw = ccw ?? floor.isCCW;

            angle = scnEditor.instance.levelData.isOldLevel
                ? (useCcw ? angle - GetAngle(floor.nextfloor) : -angle + GetAngle(floor.nextfloor))
                : (useCcw ? -angle + GetAngle(floor.nextfloor) : angle - GetAngle(floor.nextfloor));

            angle += 180.0;

            if (floor.numPlanets > 2 && floor.prevfloor != null && !floor.prevfloor.midSpin)
            {
                angle -= 180f * (floor.numPlanets - 2) / floor.numPlanets;
            }

            angle = FixAngle(angle);
            return angle == 0.0 ? 360.0 : angle;
        }

        internal static double GetAngle(scrFloor floor)
        {
            if (floor == null) return 0.0;

            LevelData data = scnEditor.instance.levelData;

            if (data.isOldLevel)
            {
                if (floor.seqID == 0) return 90.0;

                char c = data.pathData[floor.seqID - 1];
                if (c == '!')
                {
                    return FixAngle(GetAngle(GetFloor(floor.seqID - 1)) + 180.0);
                }

                double angle = PathChars.IndexOf(c) * 15.0;
                if (angle == -15.0)
                {
                    scrFloor previous = GetFloor(floor.seqID - 1);
                    angle = c == '7' ? GetAngle(previous) - 52.0 : GetAngle(previous) - 72.0;
                }

                return FixAngle(angle);
            }

            if (floor.seqID == 0) return 0.0;

            scrFloor prev = GetFloor(floor.seqID - 1);
            if (prev != null && prev.midSpin)
            {
                return FixAngle(GetAngle(prev) + 180.0);
            }

            if (floor.seqID - 1 < data.angleData.Count)
            {
                return FixAngle(data.angleData[floor.seqID - 1]);
            }

            return 0.0;
        }

        internal static scrFloor GetFloor(int id)
        {
            List<scrFloor> floors = scrLevelMaker.instance != null ? scrLevelMaker.instance.listFloors : null;
            if (floors == null || id < 0 || id >= floors.Count) return null;
            return floors[id];
        }

        internal static double FixAngle(double angle)
        {
            if (angle == 999.0) return angle;
            while (angle >= 360.0) angle -= 360.0;
            while (angle < 0.0) angle += 360.0;
            return angle;
        }
    }
}
