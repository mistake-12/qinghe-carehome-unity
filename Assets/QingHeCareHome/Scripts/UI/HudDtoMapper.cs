using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using CoreConnectionState = QingHeCareHome.Core.ConnectionState;
using CorePose = QingHeCareHome.Core.Pose;
using UiConnectionState = QingHeCareHome.UI.ConnectionState;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// Pure static 1:1 mapper between Core/Bridge V3.0 & V4.0 contract DTOs and UI Toolkit ViewModels
    /// (frame KPIs, 480-min conservation, 1F-4F true-elevation 120-suite summaries, timeline anchors,
    /// character profiles, Bedside Memory Cards, Qoder Dream diffs & ribbons, and Roleplay dialogue outcomes).
    /// </summary>
    public static class HudDtoMapper
    {
        private static readonly string[] DefaultFloorCodes = { "1F", "2F", "3F", "4F" };
        private static readonly string[] DefaultFloorLabels = { "厨餐大堂·庭院", "南康复疗养厅", "南大活动厅", "阳光花房·天台" };

        // Zero-alloc scratch buffers for BuildFloorSummaries (main-thread UI only)
        private static readonly int[] s_resCountsScratch = new int[4];
        private static readonly int[] s_staffCountsScratch = new int[4];
        private static readonly int[] s_bedCapacitiesScratch = new int[4];
        private static readonly bool[] s_alertsScratch = new bool[4];

        public static UiConnectionState MapConnectionState(DataSourceMode mode, CoreConnectionState state)
        {
            if (mode == DataSourceMode.Live)
            {
                if (state == CoreConnectionState.Connected) return UiConnectionState.LiveConnected;
                if (state == CoreConnectionState.Connecting || state == CoreConnectionState.Reconnecting)
                {
                    return UiConnectionState.LiveReconnecting;
                }
                return UiConnectionState.OfflineFallback;
            }

            if (mode == DataSourceMode.Offline)
            {
                return UiConnectionState.OfflineFallback;
            }

            return UiConnectionState.Replay;
        }

        public static HudFrameSnapshot MapFrame(
            SimulationFrameDto frame,
            bool isPlaying,
            float speed,
            DataSourceMode mode,
            CoreConnectionState connState,
            int floorCount,
            int activeFloor,
            RoomManifestDto manifest = null,
            string periodLabelZh = null,
            HudLightingPreset activeLightingPreset = HudLightingPreset.Auto,
            HudCameraPreset activeCameraPreset = HudCameraPreset.OverviewPanorama,
            HudFloorViewMode activeViewMode = HudFloorViewMode.FullBuilding,
            int selectedFloorIndex = 0,
            bool autoFrontWallHalfDrop = true,
            HudWeatherPreset weatherPreset = HudWeatherPreset.Sunny,
            HudExperienceMode experienceMode = HudExperienceMode.Diorama,
            HudRoleplayRole roleplayRole = HudRoleplayRole.Caregiver,
            int minTick = 360,
            int maxTick = 4320,
            bool tiltShiftEnabled = true,
            HudEmpathyBloomMode empathyBloomMode = HudEmpathyBloomMode.AutoSimulation,
            bool urbanPulseEnabled = true)
        {
            return MapFrameInto(
                null,
                frame,
                isPlaying,
                speed,
                mode,
                connState,
                floorCount,
                activeFloor,
                manifest,
                periodLabelZh,
                activeLightingPreset,
                activeCameraPreset,
                activeViewMode,
                selectedFloorIndex,
                autoFrontWallHalfDrop,
                weatherPreset,
                experienceMode,
                roleplayRole,
                minTick,
                maxTick,
                tiltShiftEnabled,
                empathyBloomMode,
                urbanPulseEnabled);
        }

        public static HudFrameSnapshot MapFrameInto(
            HudFrameSnapshot reusableTarget,
            SimulationFrameDto frame,
            bool isPlaying,
            float speed,
            DataSourceMode mode,
            CoreConnectionState connState,
            int floorCount,
            int activeFloor,
            RoomManifestDto manifest = null,
            string periodLabelZh = null,
            HudLightingPreset activeLightingPreset = HudLightingPreset.Auto,
            HudCameraPreset activeCameraPreset = HudCameraPreset.OverviewPanorama,
            HudFloorViewMode activeViewMode = HudFloorViewMode.FullBuilding,
            int selectedFloorIndex = 0,
            bool autoFrontWallHalfDrop = true,
            HudWeatherPreset weatherPreset = HudWeatherPreset.Sunny,
            HudExperienceMode experienceMode = HudExperienceMode.Diorama,
            HudRoleplayRole roleplayRole = HudRoleplayRole.Caregiver,
            int minTick = 360,
            int maxTick = 4320,
            bool tiltShiftEnabled = true,
            HudEmpathyBloomMode empathyBloomMode = HudEmpathyBloomMode.AutoSimulation,
            bool urbanPulseEnabled = true)
        {
            if (frame == null) return null;

            int resolvedFloorCount = Math.Max(1, floorCount);
            HudFrameSnapshot snap = reusableTarget ?? new HudFrameSnapshot();
            snap.Tick = frame.tick;
            snap.MinTick = minTick;
            snap.MaxTick = Math.Max(minTick + 60, maxTick);
            snap.Day = frame.day;
            snap.MinuteOfDay = frame.minute_of_day;
            snap.ClockStr = frame.clock_str ?? "08:00";
            snap.Shift = frame.shift ?? Shift.Day;
            snap.PeriodLabelZh = periodLabelZh;
            snap.ArmId = frame.arm_id ?? ArmId.DirectionA_Full;
            snap.RegimeId = frame.regime_id ?? RegimeId.regime_1_scarcity;
            snap.IsPlaying = isPlaying;
            snap.Speed = speed;
            snap.Connection = MapConnectionState(mode, connState);
            snap.AvailableFloorCount = resolvedFloorCount;
            snap.ActiveFloorIndex = activeFloor;
            snap.SelectedFloorIndex = Math.Max(0, Math.Min(resolvedFloorCount - 1, selectedFloorIndex));
            snap.AutoFrontWallHalfDrop = autoFrontWallHalfDrop;
            snap.ActiveFloorViewMode = activeViewMode;
            snap.ActiveLightingPreset = activeLightingPreset;
            snap.ActiveWeatherPreset = weatherPreset;
            snap.ActiveExperienceMode = experienceMode;
            snap.ActiveRoleplayRole = roleplayRole;
            snap.ActiveCameraPreset = activeCameraPreset;
            snap.TiltShiftEnabled = tiltShiftEnabled;
            snap.EmpathyBloomMode = empathyBloomMode;
            snap.UrbanPulseEnabled = urbanPulseEnabled;

            snap.Conservation = frame.conservation != null ? MapConservation(frame.conservation) : default;
            snap.Kpis = frame.kpis != null ? MapKpis(frame.kpis) : default;

            BuildFloorSummaries(frame, manifest, resolvedFloorCount, snap.FloorSummaries);

            snap.RecentEvents.Clear();
            if (frame.events != null)
            {
                for (int i = 0; i < frame.events.Length; i++)
                {
                    SimulationEventDto ev = frame.events[i];
                    if (ev == null) continue;
                    snap.RecentEvents.Add(new EventStreamEntry
                    {
                        EventId = ev.event_id,
                        Type = ev.type,
                        RoomId = ev.room_id,
                        FloorIndex = ev.floor_index,
                        Summary = ev.summary,
                        Severity = ev.severity ?? Severity.info,
                        Timestamp = ev.timestamp ?? frame.clock_str,
                        Tick = ev.tick > 0 ? ev.tick : frame.tick
                    });
                }
            }

            return snap;
        }

        public static List<TimelineAnchorViewModel> MapTimelineAnchors(IReadOnlyList<TimelineAnchorDto> dtos)
        {
            List<TimelineAnchorViewModel> result = new List<TimelineAnchorViewModel>(dtos != null ? dtos.Count : 0);
            if (dtos == null) return result;

            for (int i = 0; i < dtos.Count; i++)
            {
                TimelineAnchorDto d = dtos[i];
                if (d == null) continue;
                result.Add(new TimelineAnchorViewModel
                {
                    AnchorId = d.anchor_id,
                    Tick = d.tick,
                    Day = d.day > 0 ? d.day : (d.tick / 1440 + 1),
                    MinuteOfDay = d.minute_of_day >= 0 ? d.minute_of_day : (d.tick % 1440),
                    ClockStr = d.clock_str,
                    Category = ParseAnchorCategory(d.category),
                    TitleZh = d.title_zh,
                    SummaryZh = d.summary_zh,
                    RoomId = d.room_id,
                    FloorIndex = d.floor_index,
                    PrimaryAgentId = d.primary_agent_id,
                    Severity = d.severity ?? Severity.info
                });
            }

            return result;
        }

        public static List<DreamRibbonViewModel> MapDreamRibbonNodes(IReadOnlyList<DreamRibbonNodeDto> dtos)
        {
            List<DreamRibbonViewModel> result = new List<DreamRibbonViewModel>(dtos != null ? dtos.Count : 0);
            if (dtos == null) return result;

            for (int i = 0; i < dtos.Count; i++)
            {
                DreamRibbonViewModel vm = MapDreamRibbonNode(dtos[i]);
                if (vm != null) result.Add(vm);
            }

            return result;
        }

        public static DreamRibbonViewModel MapDreamRibbonNode(DreamRibbonNodeDto d)
        {
            if (d == null) return null;
            return new DreamRibbonViewModel
            {
                AgentId = d.agent_id,
                AgentName = FormatAgentDisplayName(d.agent_name ?? d.agent_id, Role.resident),
                RoomId = d.room_id,
                FloorIndex = d.floor_index,
                TrustGain01 = (float)d.trust_gain_01,
                LonelinessIntensity01 = (float)d.loneliness_intensity_01,
                BaselineUcla3 = d.baseline_ucla3,
                DirectionAUcla3 = d.direction_a_ucla3,
                BaselineQuoteZh = d.baseline_quote_zh,
                DirectionAQuoteZh = d.direction_a_quote_zh,
                DiffSummaryZh = d.diff_summary_zh,
                NarrativeDivergenceZh = d.narrative_divergence_zh
            };
        }

        public static RoleplayOutcomeViewModel MapRoleplayOutcome(RoleplayDialogueOutcomeDto d)
        {
            if (d == null) return null;
            return new RoleplayOutcomeViewModel
            {
                ResidentAgentId = d.resident_agent_id,
                ResidentName = FormatAgentDisplayName(d.resident_name ?? d.resident_agent_id, Role.resident),
                RoomId = d.room_id,
                Style = MapDialogueStyle(d.style),
                ResidentReplyZh = d.resident_reply_zh,
                MoodDelta = (float)d.mood_delta,
                LonelinessDelta = (float)d.loneliness_delta,
                RtcRiskDelta = (float)d.rtc_risk_delta,
                NewMood = (float)d.new_mood,
                NewAgitation = (float)d.new_agitation,
                LogEntryId = d.log_entry_id,
                SummaryZh = d.summary_zh
            };
        }

        public static HudWeatherPreset MapWeather(WeatherPreset p)
        {
            switch (p)
            {
                case WeatherPreset.GentleRain: return HudWeatherPreset.GentleRain;
                case WeatherPreset.MorningMist: return HudWeatherPreset.MorningMist;
                case WeatherPreset.GinkgoAutumn: return HudWeatherPreset.GinkgoAutumn;
                default: return HudWeatherPreset.Sunny;
            }
        }

        public static WeatherPreset MapWeather(HudWeatherPreset p)
        {
            switch (p)
            {
                case HudWeatherPreset.GentleRain: return WeatherPreset.GentleRain;
                case HudWeatherPreset.MorningMist: return WeatherPreset.MorningMist;
                case HudWeatherPreset.GinkgoAutumn: return WeatherPreset.GinkgoAutumn;
                default: return WeatherPreset.Sunny;
            }
        }

        public static HudExperienceMode MapExperienceMode(ExperienceMode m)
        {
            switch (m)
            {
                case ExperienceMode.EmbodiedRoleplay: return HudExperienceMode.EmbodiedRoleplay;
                case ExperienceMode.QoderDreamscape: return HudExperienceMode.QoderDreamscape;
                case ExperienceMode.CinemaTour: return HudExperienceMode.CinemaTour;
                default: return HudExperienceMode.Diorama;
            }
        }

        public static ExperienceMode MapExperienceMode(HudExperienceMode m)
        {
            switch (m)
            {
                case HudExperienceMode.EmbodiedRoleplay: return ExperienceMode.EmbodiedRoleplay;
                case HudExperienceMode.QoderDreamscape: return ExperienceMode.QoderDreamscape;
                case HudExperienceMode.CinemaTour: return ExperienceMode.CinemaTour;
                default: return ExperienceMode.Diorama;
            }
        }

        public static HudRoleplayRole MapRoleplayRole(RoleplayRole r)
        {
            switch (r)
            {
                case RoleplayRole.VisitingFamily: return HudRoleplayRole.VisitingFamily;
                case RoleplayRole.ResidentWheelchair: return HudRoleplayRole.ResidentWheelchair;
                default: return HudRoleplayRole.Caregiver;
            }
        }

        public static RoleplayRole MapRoleplayRole(HudRoleplayRole r)
        {
            switch (r)
            {
                case HudRoleplayRole.VisitingFamily: return RoleplayRole.VisitingFamily;
                case HudRoleplayRole.ResidentWheelchair: return RoleplayRole.ResidentWheelchair;
                default: return RoleplayRole.Caregiver;
            }
        }

        public static HudDialogueStyle MapDialogueStyle(CaregiverDialogueStyle s)
        {
            return s == CaregiverDialogueStyle.PatientReminisce
                ? HudDialogueStyle.PatientReminisce
                : HudDialogueStyle.RushedPrompt;
        }

        public static CaregiverDialogueStyle MapDialogueStyle(HudDialogueStyle s)
        {
            return s == HudDialogueStyle.PatientReminisce
                ? CaregiverDialogueStyle.PatientReminisce
                : CaregiverDialogueStyle.RushedPrompt;
        }

        public static BedsideCueCardData MapCueCard(CueCardDto srcCard, bool isCurrentlyLit = false)
        {
            if (srcCard == null) return null;
            return new BedsideCueCardData
            {
                MemoryCardId = srcCard.memory_card_id,
                PreferredName = srcCard.preferred_name,
                BiographicalAnchors = srcCard.biographical_anchors,
                SoothingTopics = srcCard.soothing_topics,
                CommunicationTaboos = srcCard.communication_taboos,
                CarePreferences = srcCard.care_preferences,
                IsCurrentlyLit = isCurrentlyLit
            };
        }

        public static AgentProfileSnapshot MapAgentProfile(
            AgentStateDto state,
            AgentStaticDto staticInfo,
            CueCardDto activeCueCard,
            string roomDisplayName,
            List<DialogueEntryData> dialogueHistory)
        {
            if (state == null) return null;

            BedsideCueCardData card = MapCueCard(activeCueCard ?? staticInfo?.cue_card, state.memory_card_active);
            int floorIdx = Math.Max(0, state.floor_index);
            string rawName = string.IsNullOrEmpty(state.name) ? (staticInfo?.name ?? state.agent_id) : state.name;
            return new AgentProfileSnapshot
            {
                AgentId = state.agent_id,
                Name = FormatAgentDisplayName(rawName, state.role),
                Role = state.role ?? Role.resident,
                RoleLabelZh = BuildRoleLabel(state.role, staticInfo),
                FloorIndex = floorIdx,
                FloorLabelZh = BuildFloorLabel(floorIdx),
                RoomId = state.room_id,
                RoomDisplayName = string.IsNullOrEmpty(roomDisplayName) ? state.room_id : roomDisplayName,
                ActionLabelZh = TranslateActionAndPose(state.action, state.pose),
                Mood = (float)state.mood,
                Loneliness = state.loneliness.HasValue ? (float?)state.loneliness.Value : null,
                Agitation = state.agitation.HasValue ? (float?)state.agitation.Value : null,
                Burnout = state.burnout.HasValue ? (float?)state.burnout.Value : null,
                SilenceBurnout = state.silence_burnout.HasValue ? (float?)state.silence_burnout.Value : null,
                Fatigue = state.fatigue.HasValue ? (float?)state.fatigue.Value : null,
                IsSentinel = staticInfo != null && staticInfo.is_sentinel,
                CueCard = card,
                DialogueHistory = dialogueHistory ?? new List<DialogueEntryData>()
            };
        }

        public static AgentDreamBundle MapDreamBundle(AgentDreamBundleDto dto)
        {
            if (dto == null) return null;

            PerAgentComparisonDto cmp = dto.comparison;
            AgentDreamBundle bundle = new AgentDreamBundle
            {
                AgentId = dto.agent_id,
                VisitStatus = dto.visit?.reason,
                VisitExcerpt = dto.visit?.excerpt,
                Name = dto.cohort_profile?.name ?? cmp?.name ?? dto.agent_id,
                IsSentinel = true,
                CowLineageVerified = cmp != null && cmp.cow_lineage_verified,
                BaseMemoryStoreId = cmp?.base_memory_store_id,
                BaselineMemoryStoreId = cmp?.baseline_memory_store_id,
                DirectionAMemoryStoreId = cmp?.direction_a_memory_store_id,
                HasUcla3 = cmp != null && cmp.day7_ucla3.HasValue,
                Day7Ucla3 = cmp?.day7_ucla3 ?? 0f,
                Day14BaselineUcla3 = cmp?.day14_baseline_ucla3 ?? 0f,
                Day14DirectionAUcla3 = cmp?.day14_direction_a_ucla3 ?? 0f,
                Day7Senses = MapSenses(cmp?.day7_senses),
                Day14BaselineSenses = MapSenses(cmp?.day14_baseline_senses),
                Day14DirectionASenses = MapSenses(cmp?.day14_direction_a_senses),
                BaselineQuote = cmp?.baseline_quote,
                DirectionAQuote = cmp?.direction_a_quote,
                NarrativeDivergenceSummary = cmp?.narrative_divergence_summary
            };

            if (dto.consolidations != null)
            {
                for (int i = 0; i < dto.consolidations.Length; i++)
                {
                    DreamConsolidationDto c = dto.consolidations[i];
                    if (c == null) continue;
                    DreamConsolidationData mapped = MapConsolidation(c);
                    if (c.branch == "live" || c.branch == "local")
                    {
                        bundle.LatestVisit = mapped;
                        bundle.VisitSource = c.mode;
                    }
                    else if (c.day <= 3 && c.branch == "base") bundle.Day3Base = mapped;
                    else if (c.branch == "base") bundle.Day7Base = mapped;
                    else if (c.branch == "baseline") bundle.Day14Baseline = mapped;
                    else if (c.branch == "direction_a") bundle.Day14DirectionA = mapped;
                }
            }

            return bundle;
        }

        private static HudTimelineAnchorCategory ParseAnchorCategory(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return HudTimelineAnchorCategory.WarmCommunication;
            if (Enum.TryParse(raw, true, out TimelineAnchorCategory parsed))
            {
                switch (parsed)
                {
                    case TimelineAnchorCategory.MealPeak: return HudTimelineAnchorCategory.MealPeak;
                    case TimelineAnchorCategory.CallBell: return HudTimelineAnchorCategory.CallBell;
                    case TimelineAnchorCategory.WarmCommunication: return HudTimelineAnchorCategory.WarmCommunication;
                    case TimelineAnchorCategory.RtcDeescalation: return HudTimelineAnchorCategory.RtcDeescalation;
                    case TimelineAnchorCategory.QoderDream: return HudTimelineAnchorCategory.QoderDream;
                    default: return HudTimelineAnchorCategory.ShiftHandoff;
                }
            }

            string lower = raw.ToLowerInvariant();
            if (lower.Contains("meal") || lower.Contains("dining")) return HudTimelineAnchorCategory.MealPeak;
            if (lower.Contains("bell") || lower.Contains("alert")) return HudTimelineAnchorCategory.CallBell;
            if (lower.Contains("rtc")) return HudTimelineAnchorCategory.RtcDeescalation;
            if (lower.Contains("dream") || lower.Contains("qoder")) return HudTimelineAnchorCategory.QoderDream;
            if (lower.Contains("shift") || lower.Contains("handoff")) return HudTimelineAnchorCategory.ShiftHandoff;
            return HudTimelineAnchorCategory.WarmCommunication;
        }

        private static void BuildFloorSummaries(
            SimulationFrameDto frame,
            RoomManifestDto manifest,
            int floorCount,
            List<FloorSummaryEntry> output)
        {
            output.Clear();
            int count = Math.Max(1, Math.Min(4, floorCount));

            for (int f = 0; f < 4; f++)
            {
                s_resCountsScratch[f] = 0;
                s_staffCountsScratch[f] = 0;
                s_bedCapacitiesScratch[f] = 0;
                s_alertsScratch[f] = false;
            }

            if (manifest?.rooms != null)
            {
                for (int i = 0; i < manifest.rooms.Length; i++)
                {
                    RoomDefinitionDto rm = manifest.rooms[i];
                    if (rm == null || rm.capacity <= 0) continue;
                    string rt = rm.room_type;
                    if (!string.IsNullOrEmpty(rt) && rt.StartsWith("resident_", StringComparison.OrdinalIgnoreCase))
                    {
                        int f = Math.Max(0, Math.Min(count - 1, rm.floor_index));
                        s_bedCapacitiesScratch[f] += rm.capacity;
                    }
                }
            }

            if (frame.agents != null)
            {
                for (int i = 0; i < frame.agents.Length; i++)
                {
                    AgentStateDto ag = frame.agents[i];
                    if (ag == null) continue;
                    int f = Math.Max(0, Math.Min(count - 1, ag.floor_index));
                    if (ag.role == Role.resident) s_resCountsScratch[f]++;
                    else s_staffCountsScratch[f]++;

                    if (ag.bubble_channel == BubbleChannel.rtc_alert || ag.pose == CorePose.agitated)
                    {
                        s_alertsScratch[f] = true;
                    }
                }
            }

            if (frame.rooms != null)
            {
                for (int i = 0; i < frame.rooms.Length; i++)
                {
                    RoomStateDto rs = frame.rooms[i];
                    if (rs == null) continue;
                    if (rs.call_bell || rs.door_light == DoorLight.call_bell || rs.door_light == DoorLight.critical_bell)
                    {
                        int f = Math.Max(0, Math.Min(count - 1, rs.floor_index));
                        s_alertsScratch[f] = true;
                    }
                }
            }

            for (int f = 0; f < count; f++)
            {
                string code = f < DefaultFloorCodes.Length ? DefaultFloorCodes[f] : $"{f + 1}F";
                string label = f < DefaultFloorLabels.Length ? DefaultFloorLabels[f] : $"{f + 1}F";
                float elevM = f * 3.2f;

                if (manifest?.floors != null)
                {
                    for (int m = 0; m < manifest.floors.Length; m++)
                    {
                        FloorManifestDto fm = manifest.floors[m];
                        if (fm != null && fm.floor_index == f)
                        {
                            if (!string.IsNullOrEmpty(fm.floor_code)) code = fm.floor_code;
                            if (!string.IsNullOrEmpty(fm.label_zh)) label = fm.label_zh;
                            if (fm.y_offset_m >= 0.0) elevM = (float)fm.y_offset_m;
                            break;
                        }
                    }
                }

                output.Add(new FloorSummaryEntry
                {
                    FloorIndex = f,
                    FloorCode = code,
                    LabelZh = label,
                    ElevationMeters = elevM,
                    BedCapacity = s_bedCapacitiesScratch[f] > 0 ? s_bedCapacitiesScratch[f] : 30,
                    ResidentCount = s_resCountsScratch[f],
                    StaffCount = s_staffCountsScratch[f],
                    HasAlert = s_alertsScratch[f]
                });
            }
        }

        private static ConservationSnapshot MapConservation(ConservationCountersDto c)
        {
            bool useCompleted = c.shift_elapsed_min < 1.0 && c.completed_shift_avg != null && c.completed_shift_avg.shift_count > 0;
            if (useCompleted)
            {
                CompletedShiftAvgDto avg = c.completed_shift_avg;
                return new ConservationSnapshot
                {
                    ShiftElapsedMin = avg.shift_target_min,
                    ShiftTargetMin = avg.shift_target_min,
                    WalkMin = avg.walk_min,
                    CareMin = avg.care_min,
                    DedicatedCommMin = avg.dedicated_comm_min,
                    IdleMin = avg.idle_min,
                    ConcurrentCommMin = avg.concurrent_comm_min,
                    ConservationErrorMin = avg.max_conservation_error_min
                };
            }

            return new ConservationSnapshot
            {
                ShiftElapsedMin = c.shift_elapsed_min,
                ShiftTargetMin = c.shift_target_min,
                WalkMin = c.walk_min,
                CareMin = c.care_min,
                DedicatedCommMin = c.dedicated_comm_min,
                IdleMin = c.idle_min,
                ConcurrentCommMin = c.concurrent_comm_min,
                ConservationErrorMin = c.conservation_error_min
            };
        }

        private static KpiSnapshot MapKpis(KpiSummaryDto k)
        {
            KpiDeltasSnapshot deltas = default;
            if (k.deltas_vs_baseline != null)
            {
                deltas = new KpiDeltasSnapshot
                {
                    DeadheadingPct = (float)k.deltas_vs_baseline.deadheading_pct,
                    CallBellsPct = (float)k.deltas_vs_baseline.call_bells_pct,
                    EffectiveCommPct = (float)k.deltas_vs_baseline.effective_comm_pct,
                    LonelinessDelta = (float)k.deltas_vs_baseline.loneliness_delta,
                    BurnoutDelta = (float)k.deltas_vs_baseline.burnout_delta,
                    RtcDeltaPct = (float)k.deltas_vs_baseline.rtc_delta_pct
                };
            }

            return new KpiSnapshot
            {
                DeadheadingDistanceMPerShift = (float)k.deadheading_distance_m_per_shift,
                RandomCallBellsToday = k.random_call_bells_today,
                RandomCallBellsPerDay = (float)k.random_call_bells_per_day,
                EffectiveCommMinPerResidentDay = (float)k.effective_comm_min_per_resident_day,
                MeanLoneliness = (float)k.mean_loneliness,
                CaregiverBurnoutIndex = (float)k.caregiver_burnout_index,
                SilenceBurnoutIndex = (float)k.silence_burnout_index,
                RtcIncidenceRate = (float)k.rtc_incidence_rate,
                DeltasVsBaseline = deltas
            };
        }

        private static DreamConsolidationData MapConsolidation(DreamConsolidationDto dto)
        {
            DreamConsolidationData data = new DreamConsolidationData
            {
                DreamId = dto.dream_id,
                AgentId = dto.agent_id,
                Day = dto.day,
                Branch = dto.branch,
                ParentMemoryStoreId = dto.parent_memory_store_id,
                NewMemoryStoreId = dto.new_memory_store_id,
                FilesTouched = dto.files_touched,
                DiffSummary = dto.diff_summary,
                BeforeExcerpt = dto.before_excerpt,
                AfterExcerpt = dto.after_excerpt
            };

            if (dto.memory_diff_hunks != null)
            {
                for (int i = 0; i < dto.memory_diff_hunks.Length; i++)
                {
                    DreamDiffHunkDto h = dto.memory_diff_hunks[i];
                    if (h == null) continue;
                    data.DiffHunks.Add(new DreamDiffHunkData
                    {
                        FilePath = h.file_path,
                        RemovedLines = h.removed_lines,
                        AddedLines = h.added_lines
                    });
                }
            }

            return data;
        }

        private static Senses6DData MapSenses(Senses6DDto s)
        {
            if (s == null) return default;
            return new Senses6DData
            {
                Security = (float)s.security,
                Belonging = (float)s.belonging,
                Continuity = (float)s.continuity,
                Purpose = (float)s.purpose,
                Achievement = (float)s.achievement,
                Significance = (float)s.significance
            };
        }

        public static string FormatAgentDisplayName(string rawName, string role = null)
        {
            if (string.IsNullOrWhiteSpace(rawName))
            {
                return role == Role.nurse ? "值班护士" : (role == Role.caregiver ? "护理员" : "青禾成员");
            }

            string trimmed = rawName.Trim();
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (trimmed[i] >= 0x4E00 && trimmed[i] <= 0x9FFF)
                {
                    return trimmed;
                }
            }

            string[] parts = trimmed.Split(new[] { '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
            string head = parts.Length > 0 ? parts[0].ToUpperInvariant() : trimmed.ToUpperInvariant();
            string tailNum = parts.Length > 1 ? parts[parts.Length - 1] : string.Empty;

            if (head == "CG" || head == "CAREGIVER")
            {
                string shiftZh = string.Empty;
                if (parts.Length >= 2)
                {
                    string mid = parts[1].ToLowerInvariant();
                    if (mid.StartsWith("day", StringComparison.Ordinal)) shiftZh = "白班";
                    else if (mid.StartsWith("eve", StringComparison.Ordinal)) shiftZh = "中班";
                    else if (mid.StartsWith("night", StringComparison.Ordinal)) shiftZh = "夜班";
                }

                string suffix = !string.IsNullOrEmpty(shiftZh)
                    ? shiftZh + (parts.Length >= 3 ? tailNum : string.Empty)
                    : tailNum;
                return string.IsNullOrEmpty(suffix) ? "护理员" : $"护理员 · {suffix}";
            }

            if (head == "RN" || head == "NURSE")
            {
                string shiftZh = parts.Length >= 2 && parts[1].ToLowerInvariant().StartsWith("night", StringComparison.Ordinal)
                    ? "夜班"
                    : (parts.Length >= 2 && parts[1].ToLowerInvariant().StartsWith("eve", StringComparison.Ordinal) ? "中班" : "白班");
                return parts.Length >= 3 ? $"值班护士 · {shiftZh}{tailNum}" : (string.IsNullOrEmpty(tailNum) ? "值班护士" : $"值班护士 · {tailNum}");
            }

            if (head == "SUP" || head == "SUPERVISOR") return string.IsNullOrEmpty(tailNum) ? "楼栋组长" : $"楼栋组长 · {tailNum}";
            if (head == "VIS" || head == "VISITOR") return string.IsNullOrEmpty(tailNum) ? "探访家属" : $"探访家属 · {tailNum}";
            if (head == "RES" || head == "RESIDENT") return string.IsNullOrEmpty(tailNum) ? "住户" : $"住户 · {tailNum}";
            return trimmed;
        }

        private static string BuildFloorLabel(int floorIndex)
        {
            switch (floorIndex)
            {
                case 0: return "1F ±0.0m · 厨餐庭院";
                case 1: return "2F +3.2m · 康复疗养";
                case 2: return "3F +6.4m · 大活动厅";
                case 3: return "4F +9.6m · 阳光花房";
                default: return $"{floorIndex + 1}F";
            }
        }

        private static string BuildRoleLabel(string role, AgentStaticDto info)
        {
            switch (role)
            {
                case Role.caregiver: return "一线护工";
                case Role.nurse: return "值班护士";
                case Role.supervisor: return "楼栋组长";
                case Role.visitor: return "探访家属";
                default:
                    if (info != null && !string.IsNullOrEmpty(info.cognitive_stage))
                    {
                        if (info.cognitive_stage.Contains("severe")) return "重度失智住户";
                        if (info.cognitive_stage.Contains("moderate")) return "中度失智住户";
                        if (info.cognitive_stage.Contains("mci")) return "轻度认知障碍";
                    }
                    return "认知完好住户";
            }
        }

        private readonly struct FallbackLandmarkSpec
        {
            public readonly string LandmarkId;
            public readonly string TitleZh;
            public readonly string SubtitleZh;
            public readonly float WorldX;
            public readonly float WorldZ;

            public FallbackLandmarkSpec(string id, string title, string sub, float x, float z)
            {
                LandmarkId = id;
                TitleZh = title;
                SubtitleZh = sub;
                WorldX = x;
                WorldZ = z;
            }
        }

        private static readonly FallbackLandmarkSpec[] FallbackLandmarks =
        {
            new FallbackLandmarkSpec("LM_ACADEMY_HALL", "青河第一小学教学楼", "执教三十五年", -34f, 120f),
            new FallbackLandmarkSpec("LM_NORTH_BRIDGE", "北岸白桥工程", "曾任铁路高级工程师", 42f, 78f),
            new FallbackLandmarkSpec("LM_TECH_TOWER", "东区工科研究院", "外孙每日求学处", 122f, 126f),
            new FallbackLandmarkSpec("LM_RIVER_HALL", "滨河市民体育馆", "年轻时每日晨跑终点", -124f, 122f),
            new FallbackLandmarkSpec("LM_CRAFT_ATELIER", "老城榫卯工艺坊", "曾以木艺营造半生", -122f, -12f),
            new FallbackLandmarkSpec("LM_CIVIC_ROTUNDA", "市民圆顶音乐厅", "曾任手风琴与合唱伴奏", 36f, 126f)
        };

        public static PastLifeLandmarkViewModel BuildFallbackPastLifeLandmark(string agentId, string displayName = null)
        {
            if (string.IsNullOrEmpty(agentId))
            {
                return null;
            }

            int idx = -1;
            string upper = agentId.ToUpperInvariant();
            if (upper == "RES_01" || (!string.IsNullOrEmpty(displayName) && displayName.Contains("张阿姨"))) idx = 0;
            else if (upper == "RES_02" || (!string.IsNullOrEmpty(displayName) && displayName.Contains("李大爷"))) idx = 1;
            else if (upper == "RES_03" || (!string.IsNullOrEmpty(displayName) && displayName.Contains("王奶奶"))) idx = 2;
            else if (upper == "RES_04" || (!string.IsNullOrEmpty(displayName) && displayName.Contains("赵伯伯"))) idx = 3;
            else if (upper == "RES_06" || (!string.IsNullOrEmpty(displayName) && displayName.Contains("刘爷爷"))) idx = 4;
            else if (upper == "RES_07" || (!string.IsNullOrEmpty(displayName) && displayName.Contains("周奶奶"))) idx = 5;

            if (idx < 0)
            {
                int hash = 17;
                for (int i = 0; i < agentId.Length; i++)
                {
                    hash = hash * 31 + agentId[i];
                }
                idx = Math.Abs(hash) % FallbackLandmarks.Length;
            }

            FallbackLandmarkSpec spec = FallbackLandmarks[idx];
            return new PastLifeLandmarkViewModel
            {
                LandmarkId = spec.LandmarkId,
                TitleZh = $"{spec.TitleZh}（{spec.SubtitleZh}）",
                EchoLineZh = $"城市旧日印记 · {spec.TitleZh}（{spec.SubtitleZh}）",
                CategoryZh = "城市旧日印记",
                WorldPosition = new UnityEngine.Vector3(spec.WorldX, 0f, spec.WorldZ),
                HasWorldPosition = true
            };
        }

        private static string TranslateActionAndPose(string action, string pose)
        {
            switch (pose)
            {
                case CorePose.bedside_care: return "床旁照护中";
                case CorePose.conversation: return "温暖交流中";
                case CorePose.walk:
                case CorePose.walk_cane:
                case CorePose.walk_walker: return "走廊步行中";
                case CorePose.lying: return "卧床休整中";
                case CorePose.agitated: return "情绪波动需安抚";
                case CorePose.wheelchair_sit: return "轮椅静坐";
                case CorePose.sit:
                case CorePose.sit_chair:
                case CorePose.sit_sofa: return "室内静坐";
                default: return string.IsNullOrEmpty(action) ? "日常休整" : action;
            }
        }
    }
}
