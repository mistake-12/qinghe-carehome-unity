using System;
using System.Collections.Generic;
using QingHeCareHome.Core;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// V3.0 Scrub-Safe Non-MonoBehaviour State Buffer:
    /// Caches static metadata lookups, tick-indexed Baseline-vs-Active KPI history (supporting
    /// arbitrary forward & backward timeline scrubbing with zero curve corruption!), per-agent
    /// dialogue history up to the active tick, and narrative timeline anchor fallback synthesis.
    /// </summary>
    public sealed class HudHistoryBuffer
    {
        private const int MaxSeriesPoints = 96;
        private const int MaxDialoguePerAgent = 24;

        private readonly Dictionary<string, AgentStaticDto> _agentsStatic = new Dictionary<string, AgentStaticDto>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CueCardDto> _cueCardsById = new Dictionary<string, CueCardDto>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _roomNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<DialogueEntryData>> _dialogueHistory = new Dictionary<string, List<DialogueEntryData>>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<KpiChartMetric, SortedList<int, KpiSeriesPoint>> _sortedSeriesByMetric
            = new Dictionary<KpiChartMetric, SortedList<int, KpiSeriesPoint>>();
        private readonly Dictionary<KpiChartMetric, List<KpiSeriesPoint>> _projectedSeriesByMetric
            = new Dictionary<KpiChartMetric, List<KpiSeriesPoint>>();

        private BaselineReferenceKpisDto _baselineRef;
        private int _activeTick;

        public HudHistoryBuffer()
        {
            foreach (KpiChartMetric metric in Enum.GetValues(typeof(KpiChartMetric)))
            {
                _sortedSeriesByMetric[metric] = new SortedList<int, KpiSeriesPoint>(256);
                _projectedSeriesByMetric[metric] = new List<KpiSeriesPoint>(MaxSeriesPoints);
            }
        }

        public void ApplyMetadata(TraceMetadataDto meta)
        {
            _agentsStatic.Clear();
            _cueCardsById.Clear();
            _roomNames.Clear();
            _baselineRef = meta?.baseline_reference_kpis;

            if (meta?.rooms_static != null)
            {
                for (int i = 0; i < meta.rooms_static.Length; i++)
                {
                    RoomStaticDto r = meta.rooms_static[i];
                    if (r != null && !string.IsNullOrEmpty(r.room_id))
                    {
                        _roomNames[r.room_id] = r.display_name ?? r.room_id;
                    }
                }
            }

            if (meta?.agents_static != null)
            {
                for (int i = 0; i < meta.agents_static.Length; i++)
                {
                    AgentStaticDto a = meta.agents_static[i];
                    if (a == null || string.IsNullOrEmpty(a.agent_id)) continue;
                    _agentsStatic[a.agent_id] = a;
                    if (a.cue_card != null && !string.IsNullOrEmpty(a.cue_card.memory_card_id))
                    {
                        _cueCardsById[a.cue_card.memory_card_id] = a.cue_card;
                    }
                }
            }
        }

        public void ResetDynamicHistory()
        {
            foreach (SortedList<int, KpiSeriesPoint> map in _sortedSeriesByMetric.Values) map.Clear();
            foreach (List<KpiSeriesPoint> list in _projectedSeriesByMetric.Values) list.Clear();
            _dialogueHistory.Clear();
            _activeTick = 0;
        }

        public void IngestFrame(SimulationFrameDto frame)
        {
            if (frame == null) return;
            _activeTick = frame.tick;
            RecordDialogueEntries(frame);
            RecordKpiHistory(frame);
        }

        /// <summary>
        /// Replaces/hydrates the KPI curve cleanly from a deterministic backend/offline history slice
        /// up to `upToTick` so scrubbing arbitrarily forward or backward never corrupts history.
        /// </summary>
        public void ReplaceHistorySlice(IReadOnlyList<SimulationFrameDto> frames, int upToTick)
        {
            _activeTick = upToTick;
            if (frames == null || frames.Count == 0)
            {
                return;
            }

            for (int i = 0; i < frames.Count; i++)
            {
                SimulationFrameDto f = frames[i];
                if (f != null && f.kpis != null)
                {
                    RecordKpiHistory(f);
                }
            }
        }

        /// <summary>
        /// Returns a cleanly sorted, bounded KPI comparison series strictly up to the current active tick.
        /// </summary>
        public IReadOnlyList<KpiSeriesPoint> GetSeries(KpiChartMetric metric)
        {
            SortedList<int, KpiSeriesPoint> sorted = _sortedSeriesByMetric[metric];
            List<KpiSeriesPoint> dst = _projectedSeriesByMetric[metric];
            dst.Clear();

            IList<int> keys = sorted.Keys;
            IList<KpiSeriesPoint> vals = sorted.Values;

            // Count entries <= _activeTick
            int eligibleCount = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                if (keys[i] <= _activeTick)
                {
                    eligibleCount++;
                }
                else
                {
                    break;
                }
            }

            if (eligibleCount == 0)
            {
                return dst;
            }

            int start = Math.Max(0, eligibleCount - MaxSeriesPoints);
            for (int i = start; i < eligibleCount; i++)
            {
                dst.Add(vals[i]);
            }

            return dst;
        }

        public string GetRoomDisplayName(string roomId)
        {
            if (string.IsNullOrEmpty(roomId)) return string.Empty;
            return _roomNames.TryGetValue(roomId, out string name) ? name : roomId;
        }

        public AgentStaticDto GetAgentStatic(string agentId)
        {
            if (string.IsNullOrEmpty(agentId)) return null;
            return _agentsStatic.TryGetValue(agentId, out AgentStaticDto st) ? st : null;
        }

        public CueCardDto GetCueCardForAgent(AgentStateDto ag)
        {
            if (ag == null) return null;
            if (!string.IsNullOrEmpty(ag.memory_card_id) && _cueCardsById.TryGetValue(ag.memory_card_id, out CueCardDto byId))
            {
                return byId;
            }

            if (_agentsStatic.TryGetValue(ag.agent_id, out AgentStaticDto st))
            {
                return st?.cue_card;
            }

            return null;
        }

        public AgentProfileSnapshot BuildProfile(AgentStateDto ag)
        {
            if (ag == null) return null;
            _agentsStatic.TryGetValue(ag.agent_id, out AgentStaticDto st);
            CueCardDto activeCard = GetCueCardForAgent(ag);
            _roomNames.TryGetValue(ag.room_id ?? string.Empty, out string roomName);

            List<DialogueEntryData> filteredDialogue = new List<DialogueEntryData>(16);
            if (_dialogueHistory.TryGetValue(ag.agent_id, out List<DialogueEntryData> all))
            {
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].Tick <= _activeTick)
                    {
                        filteredDialogue.Add(all[i]);
                    }
                }
            }

            return HudDtoMapper.MapAgentProfile(ag, st, activeCard, roomName, filteredDialogue);
        }

        /// <summary>
        /// Builds canonical thesis chronology anchors (Day 1 06:00 -> Day 3 24:00) as a graceful
        /// fallback whenever live/replay anchor metadata has not yet arrived.
        /// </summary>
        public static List<TimelineAnchorViewModel> BuildFallbackChronologyAnchors(int minTick, int maxTick)
        {
            List<TimelineAnchorViewModel> list = new List<TimelineAnchorViewModel>(10)
            {
                MakeAnchor("a_d1_breakfast", 450, HudTimelineAnchorCategory.MealPeak, "Day 1 早餐高峰", "一楼开放厨房出餐，36 座餐厅温暖聚餐。", "dining_room", 0, "info"),
                MakeAnchor("a_d1_warm", 620, HudTimelineAnchorCategory.WarmCommunication, "床头记忆卡温暖深聊", "护理员借助床头提示卡聊起往事，有效沟通显著延长。", "R105", 0, "warm"),
                MakeAnchor("a_d1_bell", 885, HudTimelineAnchorCategory.CallBell, "午后按铃集中响应", "主动微巡访提前化解多起非紧急按铃。", "R203", 1, "alert"),
                MakeAnchor("a_d1_rtc", 1050, HudTimelineAnchorCategory.RtcDeescalation, "照护阻力 (RTC) 温和化解", "放慢照护节奏与温和非言语安抚化解抗拒情绪。", "R304", 2, "warm"),
                MakeAnchor("a_d1_dream", 1410, HudTimelineAnchorCategory.QoderDream, "Day 1 夜间织梦巩固", "23:30 Qoder /dreams 夜间记忆整合与情感安全感沉淀。", "R105", 0, "info"),
                MakeAnchor("a_d2_rehab", 2040, HudTimelineAnchorCategory.WarmCommunication, "2F 康复疗养厅团体互动", "南向大康复厅午间伸展与护工陪伴交流。", "F2_activity_room", 1, "warm"),
                MakeAnchor("a_d2_activity", 2430, HudTimelineAnchorCategory.MealPeak, "3F 活动厅茶叙与晚餐前奏", "棋牌手工与庭院夕阳微风交织的黄金暮色。", "F3_activity_room", 2, "warm"),
                MakeAnchor("a_d2_dream", 2850, HudTimelineAnchorCategory.QoderDream, "Day 2 夜间织梦巩固", "Copy-on-Write 记忆分支分化加深，信任光丝渐暖。", "R205", 1, "info"),
                MakeAnchor("a_d3_morning", 3420, HudTimelineAnchorCategory.WarmCommunication, "Day 3 晨光花房共话", "4F 阳光玻璃花房与庭院晨间漫步高光时刻。", "F4_living_room", 3, "warm"),
                MakeAnchor("a_d3_dusk", 3945, HudTimelineAnchorCategory.RtcDeescalation, "Day 3 暖昏照护闭环", "480 分钟四桶时间守恒误差 < 1e-9，空跑大幅下降。", "dining_room", 0, "warm")
            };

            list.RemoveAll(a => a.Tick < minTick || a.Tick > maxTick);
            return list;
        }

        private static TimelineAnchorViewModel MakeAnchor(
            string id, int tick, HudTimelineAnchorCategory cat, string title, string summary, string roomId, int floor, string sev)
        {
            int day = tick / 1440 + 1;
            int minOfDay = tick % 1440;
            return new TimelineAnchorViewModel
            {
                AnchorId = id,
                Tick = tick,
                Day = day,
                MinuteOfDay = minOfDay,
                ClockStr = $"{minOfDay / 60:D2}:{minOfDay % 60:D2}",
                Category = cat,
                TitleZh = title,
                SummaryZh = summary,
                RoomId = roomId,
                FloorIndex = floor,
                Severity = sev
            };
        }

        private void RecordDialogueEntries(SimulationFrameDto frame)
        {
            if (frame.agents == null) return;
            for (int i = 0; i < frame.agents.Length; i++)
            {
                AgentStateDto ag = frame.agents[i];
                if (ag == null || string.IsNullOrWhiteSpace(ag.bubble_text) || ag.bubble_channel == BubbleChannel.none) continue;

                string speaker = HudDtoMapper.FormatAgentDisplayName(ag.name ?? ag.agent_id, ag.role);
                AppendDialogue(ag.agent_id, frame.tick, frame.clock_str, speaker, ag.bubble_channel, ag.bubble_severity, ag.bubble_text);
                if (!string.IsNullOrEmpty(ag.target_agent_id))
                {
                    AppendDialogue(ag.target_agent_id, frame.tick, frame.clock_str, speaker, ag.bubble_channel, ag.bubble_severity, ag.bubble_text);
                }
            }
        }

        private void AppendDialogue(string ownerId, int tick, string clock, string speaker, string channel, string severity, string text)
        {
            if (!_dialogueHistory.TryGetValue(ownerId, out List<DialogueEntryData> list))
            {
                list = new List<DialogueEntryData>(MaxDialoguePerAgent);
                _dialogueHistory[ownerId] = list;
            }

            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Tick == tick && list[i].Text == text)
                {
                    return;
                }
            }

            list.Add(new DialogueEntryData
            {
                Tick = tick,
                Timestamp = clock ?? "--:--",
                SpeakerName = speaker ?? ownerId,
                Channel = channel ?? BubbleChannel.person_centered,
                Severity = severity ?? Severity.info,
                Text = text
            });

            if (list.Count > MaxDialoguePerAgent)
            {
                list.RemoveAt(0);
            }
        }

        private void RecordKpiHistory(SimulationFrameDto frame)
        {
            if (frame.kpis == null) return;
            KpiSummaryDto k = frame.kpis;
            float baseDead = (float)(_baselineRef?.deadheading_distance_m_per_shift ?? k.deadheading_distance_m_per_shift);
            float baseBells = (float)(_baselineRef?.random_call_bells_per_day ?? k.random_call_bells_per_day);
            float baseComm = (float)(_baselineRef?.effective_comm_min_per_resident_day ?? k.effective_comm_min_per_resident_day);
            float baseLonely = (float)(_baselineRef?.mean_loneliness ?? k.mean_loneliness);

            UpsertPoint(KpiChartMetric.Deadheading, frame.tick, baseDead, (float)k.deadheading_distance_m_per_shift);
            UpsertPoint(KpiChartMetric.CallBells, frame.tick, baseBells, (float)k.random_call_bells_per_day);
            UpsertPoint(KpiChartMetric.EffectiveComm, frame.tick, baseComm, (float)k.effective_comm_min_per_resident_day);
            UpsertPoint(KpiChartMetric.Loneliness, frame.tick, baseLonely, (float)k.mean_loneliness);
        }

        private void UpsertPoint(KpiChartMetric metric, int tick, float baseVal, float activeVal)
        {
            SortedList<int, KpiSeriesPoint> map = _sortedSeriesByMetric[metric];
            map[tick] = new KpiSeriesPoint
            {
                Tick = tick,
                BaselineValue = baseVal,
                ActiveValue = activeVal
            };

            // Keep memory bounded while retaining broad multi-day coverage
            if (map.Count > 512)
            {
                map.RemoveAt(0);
            }
        }
    }
}
