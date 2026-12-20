using System;
using System.Collections.Generic;
using System.Linq;

namespace QingHeCareHome.Core
{
    public static class TimelineEvents
    {
        public static IEnumerable<TimelineAnchorDto> At(int frameTick, IEnumerable<SimulationEventDto> events)
        {
            foreach (var e in events ?? Array.Empty<SimulationEventDto>())
            {
                if (e == null) continue;
                (TimelineAnchorCategory category, string title) = e.type switch
                {
                    "meal_peak" => (TimelineAnchorCategory.MealPeak, "用餐高峰"),
                    EventType.call_bell_triggered => (TimelineAnchorCategory.CallBell, "床旁呼叫"),
                    EventType.cue_card_used or "deep_warm_communication" => (TimelineAnchorCategory.WarmCommunication, "温情交流"),
                    EventType.rtc_resolved => (TimelineAnchorCategory.RtcDeescalation, "照护抗拒缓解"),
                    EventType.shift_handoff => (TimelineAnchorCategory.ShiftHandoff, "护理交班"),
                    EventType.dream_consolidated => (TimelineAnchorCategory.QoderDream, "夜间记忆整合"),
                    _ => (default, null)
                };
                if (title == null) continue;
                int tick = e.tick > 0 ? e.tick : frameTick;
                SimulationClock.FromTick(tick, out int day, out int minute);
                yield return new TimelineAnchorDto
                {
                    tick = tick, day = day, minute_of_day = minute, clock_str = SimulationClock.Format(minute),
                    category = category.ToString(), title_zh = title, summary_zh = e.summary,
                    anchor_id = e.event_id ?? $"{tick}_{category}_{e.room_id}_{e.actors?.LastOrDefault()}",
                    room_id = e.room_id, floor_index = e.floor_index, primary_agent_id = e.actors?.LastOrDefault(), severity = e.severity
                };
            }
        }

        public static IReadOnlyList<SimulationFrameDto> Sample(IEnumerable<SimulationFrameDto> ordered, int limit)
        {
            if (limit <= 0) return Array.Empty<SimulationFrameDto>();
            var frames = ordered.ToArray();
            if (frames.Length <= limit) return frames;
            if (limit == 1) return new[] { frames[frames.Length - 1] };
            return Enumerable.Range(0, limit).Select(i => frames[(int)((long)i * (frames.Length - 1) / (limit - 1))]).ToArray();
        }
    }
}
