using System;
using System.Collections.Generic;
using System.Linq;
using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    public sealed partial class OfflineSimulationSource : LocalPlaybackSource
    {
        private readonly RoomDefinitionDto[] zones;
        private readonly RoomDefinitionDto hub;
        private readonly int seed;
        private readonly BaselineReferenceKpisDto baseline;
        private static readonly Lazy<RoomManifestDto> DefaultLayout = new Lazy<RoomManifestDto>(OfflineWardTopology.BuildDefaultRoomManifest);
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RoomManifestDto,
            System.Collections.Concurrent.ConcurrentDictionary<int, Lazy<BaselineReferenceKpisDto>>> References = new();
        private readonly RoomManifestDto manifest;
        private readonly FloorRouteGraph graph;
        private TwinElevatorController lifts;
        private bool V2 => graph.IsV2;
        private Dictionary<string, OfflineStaff[]> rosters = new Dictionary<string, OfflineStaff[]>();
        private readonly List<SimulationEventDto> events = new List<SimulationEventDto>();
        private OfflineStaff[] active;
        private OfflineResident[] residents;
        private OfflinePlanner planner;
        private OfflineMetrics metrics;
        private ReplayRandom random;
        private int tick, elapsed;

        public OfflineSimulationSource(string armId = ArmId.DirectionA_Full,int seed = 1000)
            : this(armId,seed,DefaultLayout.Value,true) { }

        public OfflineSimulationSource(RoomManifestDto manifest,string armId = ArmId.DirectionA_Full,int seed = 1000)
            : this(armId,seed,manifest ?? DefaultLayout.Value,true) { }

        public OfflineSimulationSource(string armId,int seed,RoomManifestDto manifest)
            : this(armId,seed,manifest ?? DefaultLayout.Value,true) { }

        private OfflineSimulationSource(string armId, int seed, RoomManifestDto layout, bool withBaseline)
        {
            manifest = layout;
            graph = new FloorRouteGraph(layout);
            baseline = withBaseline ? References.GetOrCreateValue(layout).GetOrAdd(seed,
                value => new Lazy<BaselineReferenceKpisDto>(() => MeasureBaseline(value,layout))).Value : null;
            this.seed = seed;
            zones = manifest.rooms;
            hub = Array.Find(zones, r => r.room_id == "nurse_station");
            SwitchArm(armId);
        }

        // Use the same seed, horizon, shift accounting and population as the intervention arms.
        private static BaselineReferenceKpisDto MeasureBaseline(int seed, RoomManifestDto layout)
        {
            using (var run = new OfflineSimulationSource(ArmId.Baseline, seed, layout, false))
            {
                run.Seek(run.LastTick);
                var stats = run.CurrentFrame.kpis;
                return new BaselineReferenceKpisDto
                {
                    deadheading_distance_m_per_shift = stats.deadheading_distance_m_per_shift,
                    random_call_bells_per_day = stats.random_call_bells_per_day,
                    effective_comm_min_per_resident_day = stats.effective_comm_min_per_resident_day,
                    mean_loneliness = stats.mean_loneliness, caregiver_burnout_index = stats.caregiver_burnout_index,
                    rtc_incidence_rate = stats.rtc_incidence_rate, default_comm_rate = stats.default_comm_rate
                };
            }
        }

        public override void SwitchArm(string armId)
        {
            planner = new OfflinePlanner(armId);
            Reset(armId);
            PublishMetadata();
            Publish(BuildFrame());
        }

        public void SetRegime2Params(Regime2ParamsDto parameters)
        {
            if (!planner.Stratified || parameters?.silence_burnout == null || !parameters.enabled ||
                (parameters.stratified_floors != 3 && !(V2 && parameters.stratified_floors == 4)) || parameters.floor_supervisors != 1 || parameters.day_caregivers < 1 || parameters.day_caregivers > 30 ||
                parameters.rotation_period_days < 0 || parameters.floor_acuity_map == null ||
                !Enumerable.Range(0,parameters.stratified_floors).All(f=>parameters.floor_acuity_map.ContainsKey(f.ToString())) ||
                !new[] { "independent", "semi_dependent", "high_dependent_dementia" }.All(parameters.floor_acuity_map.ContainsValue))
                throw new ArgumentException("Expected a complete Regime 2 floor configuration.", nameof(parameters));
            var copy = ContractJsonMapper.Read<Regime2ParamsDto>(ContractJsonMapper.Write(parameters));
            string armId = Metadata.arm_id;
            planner = new OfflinePlanner(armId, copy);
            Reset(armId);
            PublishMetadata();
            Publish(BuildFrame());
        }

        private void Reset(string arm)
        {
            checkpoints.Clear();
            history.Clear();
            timeline.Clear();
            indexedThrough = -1;
            random = new ReplayRandom(seed);
            metrics = new OfflineMetrics();
            lifts = new TwinElevatorController(manifest);
            residents = OfflineResident.Create(zones, planner.Stratified, V2, manifest.schema_version == "3.0.0");
            if (V2)
            {
                planner.Floors = manifest.floors;
                foreach (var resident in residents) resident.ConfigureRoutine(manifest,graph,lifts);
            }
            rosters.Clear();
            if (planner.Stratified && !V2)
            {
                foreach (var resident in residents)
                {
                    string acuity = resident.Profile.adl_level == "high_dependent" ? "high_dependent_dementia" : resident.Profile.adl_level;
                    resident.Profile.floor_index = int.Parse(planner.Parameters.floor_acuity_map.First(p => p.Value == acuity).Key);
                }
                if (planner.Mixed)
                {
                    // Exchange adjoining cohorts in pairs to retain the same number of beds on each floor.
                    var a = residents[0].Profile;
                    var b = residents[2].Profile;
                    (a.floor_index, b.floor_index) = (b.floor_index, a.floor_index);
                }
            }
            CreateRoster(Shift.Day, planner.Stratified ? planner.Parameters.day_caregivers : 4);
            CreateRoster(Shift.Evening, 3);
            CreateRoster(Shift.Night, 2);
            var staticRooms = new List<RoomStaticDto>();
            for (int floor = 0; floor < (!V2 && planner.Stratified ? 3 : 1); floor++)
            foreach (var r in zones)
                staticRooms.Add(new RoomStaticDto
                {
                    room_id = r.room_id, porbeagle_node_id = r.porbeagle_node_id, room_type = r.room_type, display_name = r.display_name,
                    wing = r.wing, capacity = r.capacity, floor_index = V2 ? r.floor_index : floor
                });
            Metadata = new TraceMetadataDto
            {
                type = "metadata", schema_version = "1.0.0", generated_at = DateTime.UtcNow.ToString("o"),
                arm_id = arm, regime_id = planner.Stratified ? RegimeId.regime_2_stratified : RegimeId.regime_1_scarcity,
                seed = seed, sim_days = 14, warmup_days = 0, tick_min = 1, total_ticks = 20160, sample_interval_ticks = 1,
                shift_duration_min = 480, shift_boundaries_min = new ShiftBoundariesDto { Day = 420, Evening = 900, Night = 1380 },
                room_manifest_version = manifest.schema_version, layout_id = manifest.LayoutId, manifest_sha256 = manifest.ContentSha256, baseline_reference_kpis = baseline, rooms_static = staticRooms.ToArray(),
                agents_static = residents.Select(r => r.Profile).Concat(rosters.Values.SelectMany(s => s).Select(s => s.Profile)
                    .GroupBy(s => s.agent_id).Select(g => g.First())).ToArray()
            };
            // At midnight the night roster has already worked one hour. Reconstruct that hour from the seed.
            tick = -60;
            elapsed = 0;
            active = rosters[Shift.Night];
            foreach (var staff in active) staff.BeginShift(planner.Stratified);
            while (tick < 0) Advance();
            if (baseline != null)
            {
                IndexTick();
                // Build once per arm/configuration, so the first user seek also has a bounded cost.
                var initial = checkpoints[0];
                MoveTo(LastTick);
                Restore(initial);
            }
        }

        private void CreateRoster(string shift, int caregivers)
        {
            var roster = Enumerable.Range(0, caregivers).Select(i => new OfflineStaff(shift, i, false, hub)).ToList();
            if (planner.Stratified) roster.Add(new OfflineStaff(shift, caregivers, true, hub));
            if (V2) foreach (var staff in roster) staff.ConfigureJourney(graph,lifts,manifest.floors);
            rosters.Add(shift, roster.ToArray());
        }

        public override void Seek(int target)
        {
            target = Math.Max(0, Math.Min(LastTick, target));
            MoveTo(target);
            Publish(BuildFrame());
        }

        private void Advance()
        {
            events.Clear();
            lifts.Advance(3.6f);
            foreach (var person in residents)
            {
                if (V2) person.UpdateRoutine(tick);
                if (!person.Advance(tick, random)) continue;
                metrics.Bells++;
                metrics.BellsToday++;
                if (active.All(s => s.Action != "idle")) metrics.BusyBells++;
                Record(EventType.call_bell_triggered, null, person);
            }
            foreach (var roster in rosters.Values)
            {
                if (roster == active)
                {
                    foreach (var staff in active) staff.Advance(residents, planner, metrics, tick, random, Record);
                }
                else foreach (var staff in roster) staff.Recover(planner);
            }
            elapsed++;
            tick++;
            int minute = tick % 1440;
            if (minute == 420 || minute == 690 || minute == 1020 || minute == 1410)
            {
                bool dream = minute == 1410;
                events.Add(new SimulationEventDto
                {
                    event_id = "EVT_" + tick + (dream ? "_dream" : "_meal"),
                    tick = tick, timestamp = Timestamp(tick), type = dream ? EventType.dream_consolidated : "meal_peak",
                    severity = Severity.info, room_id = dream ? null : "dining_room",
                    summary = dream ? "夜间记忆整合时段开始。" : "餐厅进入集中用餐时段。"
                });
            }
            if (tick % 1440 == 0) metrics.BellsToday = 0;
            if (elapsed < 480) return;
            metrics.CloseShift(active);
            foreach (var staff in active) staff.EndShift();
            active = rosters[SimulationClock.ShiftAt(tick % 1440)];
            foreach (var staff in active) staff.BeginShift(planner.Stratified);
            elapsed = 0;
            events.Add(new SimulationEventDto
            {
                event_id = "EVT_" + tick + "_handoff", tick = tick, room_id = hub.room_id, type = EventType.shift_handoff, severity = Severity.info,
                summary = "护士站交接班，核对待响应的呼叫与住户偏好。", actors = active.Select(s => s.Profile.agent_id).ToArray(), timestamp = Timestamp(tick)
            });
        }

        private static string Timestamp(int value) => "Day " + (value / 1440 + 1) + " " + SimulationClock.Format((value % 1440 + 1440) % 1440);

        private void Record(string kind, OfflineStaff staff, OfflineResident person)
        {
            var actors = staff == null ? new[] { person.Profile.agent_id } : new[] { staff.Profile.agent_id, person.Profile.agent_id };
            var description = kind == EventType.call_bell_triggered ? "按下床旁呼叫铃" : kind == EventType.call_bell_answered ? "的呼叫得到回应" :
                kind == EventType.cue_card_used ? "和护工聊起了" + person.Profile.cue_card.soothing_topics[0] :
                kind == EventType.proactive_round ? "迎来主动探访" : kind == EventType.rtc_triggered ? "暂时抗拒照护" : "逐渐安定下来";
            events.Add(new SimulationEventDto
            {
                event_id = "EVT_" + (tick + 1) + "_" + events.Count, type = kind, room_id = person.Room.room_id, floor_index = person.CurrentFloor,
                actors = actors, summary = person.Profile.name + description + "。", severity = kind == EventType.rtc_triggered ? Severity.alert :
                    kind == EventType.call_bell_triggered ? Severity.warn : Severity.warm, tick = tick + 1, timestamp = Timestamp(tick + 1)
            });
        }

        private SimulationFrameDto BuildFrame()
        {
            var people = residents.ToDictionary(r => r.Profile.agent_id, r => r.Snapshot());
            foreach (var staff in active)
            {
                var snapshot = staff.Snapshot(zones);
                people.Add(snapshot.agent_id, snapshot);
                if (staff.Contact == null) continue;
                var person = people[staff.Contact.Profile.agent_id];
                person.memory_card_active = staff.Card;
                person.action = "adl_care";
                person.target_agent_id = snapshot.agent_id;
                person.bubble_channel = snapshot.bubble_channel;
                person.bubble_severity = snapshot.bubble_severity;
                person.bubble_text = staff.Contact.VerbalAbility < 0.2 ? "（轻轻握住护理员的手）" :
                    staff.Card ? "您还记得我喜欢的事呀，那就坐下来聊两句吧。" : "嗯，等我把手放好。";
                if (staff.Contact.Rtc)
                {
                    person.bubble_text = "等一等，让我缓口气。";
                    person.bubble_channel = BubbleChannel.rtc_alert;
                    person.bubble_severity = Severity.alert;
                }
            }
            var occupancy = people.Values.ToLookup(p => (p.floor_index, p.room_id));
            var rooms = Metadata.rooms_static.Select(r =>
            {
                var occupants = occupancy[(r.floor_index, r.room_id)].ToArray();
                int priority = occupants.Where(p => p.bubble_channel == BubbleChannel.call_bell).Select(p => p.agitation > 0.45 ? 2 : 1).DefaultIfEmpty().Max();
                bool busy = occupants.Any(p => p.target_agent_id != null);
                bool visit = active.Any(s => s.Proactive && s.Contact?.Room.room_id == r.room_id && s.Floor == r.floor_index);
                return new RoomStateDto
                {
                    room_id = r.room_id, floor_index = r.floor_index, call_bell = priority > 0, call_bell_priority = priority,
                    door_light = priority == 2 ? DoorLight.critical_bell : priority == 1 ? DoorLight.call_bell :
                        visit ? DoorLight.proactive_round : busy ? DoorLight.care_in_progress : DoorLight.off,
                    occupant_ids = occupants.Select(p => p.agent_id).ToArray(), occupancy = occupants.Length,
                    memory_card_lit = occupants.Any(p => p.memory_card_active),
                    active_event_type = events.LastOrDefault(e => e.room_id == r.room_id && e.floor_index == r.floor_index)?.type
                };
            }).ToArray();
            SimulationClock.FromTick(tick, out int day, out int minute);
            return new SimulationFrameDto
            {
                type = "frame", tick = tick, day = day, minute_of_day = minute, clock_str = SimulationClock.Format(minute),
                shift = SimulationClock.ShiftAt(minute), arm_id = Metadata.arm_id, regime_id = Metadata.regime_id,
                conservation = metrics.Conservation(active, elapsed), kpis = metrics.Summary(active, residents, tick, elapsed, Metadata.baseline_reference_kpis),
                rooms = rooms, agents = people.Values.ToArray(), events = events.ToArray()
            };
        }
    }
}
