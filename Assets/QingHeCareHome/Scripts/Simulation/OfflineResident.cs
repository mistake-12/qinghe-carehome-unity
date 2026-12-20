using System;
using System.Collections.Generic;
using System.Linq;
using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    internal sealed class OfflineResident
    {
        private static readonly string[] Names =
        {
            "张阿姨", "李大爷", "王奶奶", "赵伯伯", "陈阿姨", "刘爷爷", "周奶奶", "吴伯伯", "沈奶奶", "孙阿姨",
            "徐爷爷", "林阿姨", "高奶奶", "许伯伯", "唐爷爷", "严阿姨", "白奶奶", "姚爷爷", "梁阿姨", "袁爷爷",
            "宋奶奶", "郑伯伯", "顾阿姨", "邹爷爷", "何奶奶", "朱伯伯", "胡阿姨", "陆爷爷", "叶奶奶", "田伯伯"
        };
        private static readonly string[] Models =
        {
            Archetype.res_intact_elder_f, Archetype.res_mci_walker, Archetype.res_dementia_wheelchair, Archetype.res_intact_cane,
            Archetype.res_intact_elder_m, Archetype.res_high_dep_bed, Archetype.res_dementia_wheelchair
        };
        public AgentStaticDto Profile;
        public RoomDefinitionDto Room;
        public double[] Bed;
        public double[] Stand;
        public int BellTick = int.MaxValue;
        public int LastVisit = -90;
        public bool Assigned;
        public bool Rtc;
        public double Loneliness, Agitation;
        public double VerbalAbility => Profile.archetype == Archetype.res_high_dep_bed ? 0.1 :
            Profile.archetype == Archetype.res_dementia_wheelchair ? 0.35 : 0.9;

        public static OfflineResident[] Create(RoomDefinitionDto[] rooms, bool stratified, bool v2 = false, bool singleSuites = false)
        {
            var result = new List<OfflineResident>();
            var bedrooms=rooms.Where(r=>r.anchors?.Any(a=>a.slot_id=="bed_0") == true);
            // Alternating wings within each room number preserves nearby paired beds.
            var ordered=v2 ? bedrooms.OrderBy(r=>r.porbeagle_node_id.Substring(2),StringComparer.Ordinal)
                .ThenBy(r=>r.floor_index).ThenBy(r=>r.room_id,StringComparer.Ordinal) :
                bedrooms.OrderBy(r=>r.room_id,StringComparer.Ordinal);
            IEnumerable<RoomDefinitionDto> suites = ordered;
            if (singleSuites)
            {
                suites = bedrooms.Where(r => r.capacity == 1).GroupBy(r => r.floor_index)
                    .SelectMany(floor => floor.OrderBy(r => r.room_id, StringComparer.Ordinal)
                        .Select((room, index) => new { room, index }))
                    .OrderBy(item => item.index).ThenBy(item => item.room.floor_index).Select(item => item.room);
            }
            foreach (var room in suites)
            for (int slot = 0; slot < room.capacity; slot++)
            {
                int i = result.Count;
                if (i == 30) return result.ToArray();
                string id = "RES_" + (i + 1).ToString("00");
                string model = Models[i % Models.Length];
                bool high = model == Archetype.res_high_dep_bed || model == Archetype.res_dementia_wheelchair;
                bool mild = model == Archetype.res_mci_walker;
                bool sentinel = i < 7 && i != 4;
                result.Add(new OfflineResident
                {
                    Profile = new AgentStaticDto
                    {
                        agent_id = id, name = Names[i], archetype = model, role = Role.resident,
                        home_room_id = room.room_id, wing = room.wing, bed_slot = slot,
                        floor_index = v2 ? room.floor_index : stratified ? (high ? 2 : mild ? 1 : 0) : 0,
                        adl_level = high ? "high_dependent" : mild ? "semi_dependent" : "independent",
                        cognitive_stage = model == Archetype.res_high_dep_bed ? "severe_dementia" : high ? "moderate_dementia" : mild ? "mci" : "intact",
                        dining_table_id = "T" + (i % 5 + 1), is_sentinel = sentinel, qoder_agent_id = sentinel ? "mock_agent_" + id : null
                    },
                    Room = room, Bed = Anchor(room, "bed_" + slot), Stand = Anchor(room, "caregiver_stand_" + slot),
                    Loneliness = 0.3 + i % 9 * 0.04, Agitation = 0.08 + i % 4 * 0.03
                });
                result[i].Profile.cue_card = OfflineCueCards.ForResident(result[i].Profile, i);
            }
            return result.ToArray();
        }

        internal static double[] Anchor(RoomDefinitionDto room, string slot)
        {
            var p = Array.Find(room.anchors, a => a.slot_id == slot).pos;
            return new[] { p[0], p[2] };
        }

        private WardJourney journey;
        private RoomDefinitionDto home, destination;
        private FurnitureAnchorDto goal;
        private readonly RoomDefinitionDto[] stops = new RoomDefinitionDto[3];
        private readonly FurnitureAnchorDto[] seats = new FurnitureAnchorDto[3];
        private int routine = -1;
        internal OfflineResident Copy(TwinElevatorController elevators,
            Dictionary<TwinElevatorController.Ride, TwinElevatorController.Ride> tickets)
        {
            var copy = (OfflineResident)MemberwiseClone();
            copy.journey = journey?.Copy(elevators, tickets);
            return copy;
        }

        public int CurrentFloor => journey?.Floor ?? Profile.floor_index;
        public bool Traveling => journey?.InTransit == true;
        public string Slot => goal?.slot_id;
        public void ConfigureRoutine(RoomManifestDto manifest,FloorRouteGraph graph,TwinElevatorController lifts)
        {
            home = destination = Room;
            int number = int.Parse(Profile.agent_id.Substring(4))-1;
            goal = Room.anchors.First(a=>a.slot_id=="bed_"+Profile.bed_slot);
            journey = new WardJourney(graph,lifts,i=>(float)manifest.floors[i].y_offset_m);
            journey.Reset(Room.floor_index, Room.room_id, FloorRouteGraph.XZ(Bed));
            string lounge = number % 3 == 0 ? "activity_room" : number % 3 == 1 ? "living_room" : "F4_living_room";
            stops[0]=home;
            stops[1]=manifest.rooms.First(r=>r.room_id=="dining_room");
            stops[2]=manifest.rooms.First(r=>r.room_id==lounge);
            if (manifest.schema_version=="2.1.0")
            {
                string hall = (number%4) switch { 0=>"F2_activity_room", 1=>"F3_activity_room", 2=>"living_room", _=>"F4_living_room" };
                stops[2]=manifest.rooms.First(r=>r.room_id==hall);
                seats[2]=hall=="F2_activity_room" || hall=="F3_activity_room"
                    ? stops[2].anchors.First(a=>a.slot_id=="activity_seat_"+(number/4))
                    : OfflineWardAnchors.Seat(stops[2],number/4,false);
                seats[0]=goal;
                seats[1]=OfflineWardAnchors.Seat(stops[1],number,true);
                Profile.dining_table_id="T"+(number/4+1);
                return;
            }
            seats[0]=goal;
            seats[1]=OfflineWardAnchors.Seat(stops[1],number%15,true);
            seats[2]=OfflineWardAnchors.Seat(stops[2],number/3,false);
        }

        public void UpdateRoutine(int tick)
        {
            int minute=(tick%1440+1440)%1440;
            int number=int.Parse(Profile.agent_id.Substring(4))-1;
            int wave=number/15*50;
            bool meal=(minute>=420+wave && minute<470+wave) || (minute>=690+wave && minute<740+wave) ||
                (minute>=1020+wave && minute<1070+wave);
            int next=Profile.archetype==Archetype.res_high_dep_bed ? 0 : meal && seats[1] != null ? 1 :
                (minute>=540 && minute<680 || minute>=800 && minute<1000) && seats[2]!=null ? 2 : 0;
            if (!Assigned && next!=routine)
            {
                if (journey.Go(stops[next].floor_index,stops[next].room_id,FloorRouteGraph.XZ(seats[next].pos)))
                {
                    destination=stops[next]; goal=seats[next]; routine=next;
                }
            }
            if (!journey.InTransit && Room==destination) return;
            journey.Advance(8);
            if (journey.InTransit) return;
            Room=destination;
            Bed=new[] {goal.pos[0],goal.pos[2]};
            Stand=Room==home ? Anchor(home,"caregiver_stand_"+Profile.bed_slot) :
                new[] {Bed[0],Math.Min(Room.bounds.z_max-0.2,Bed[1]+0.55)};
        }

        public bool Advance(int tick, Random random)
        {
            Loneliness = Clip(Loneliness + 0.00055);
            Agitation = Clip(Agitation + (BellTick < tick ? 0.002 : -0.0001));
            if (Assigned || BellTick != int.MaxValue || tick - LastVisit < 18) return false;
            if (random.NextDouble() > 0.00045 + 0.0024 * Loneliness + Agitation * 0.001) return false;
            BellTick = tick;
            return true;
        }

        public static double Clip(double value) => Math.Max(0, Math.Min(1, value));

        public AgentStateDto Snapshot()
        {
            bool waiting = BellTick != int.MaxValue;
            return new AgentStateDto
            {
                agent_id = Profile.agent_id, name = Profile.name, role = Role.resident, archetype = Profile.archetype,
                room_id = journey?.Room ?? Room.room_id, floor_index = CurrentFloor,
                world_pos = Traveling ? new double[] { journey.Position.x,journey.Position.y } : Bed,
                destination_floor_index = destination?.floor_index, destination_room_id = destination?.room_id,
                destination_pos = goal == null ? null : new[] {goal.pos[0],goal.pos[2]}, destination_slot_id = Slot,
                slot_id = Traveling ? null : Slot, posture_type = Traveling ? null : goal?.posture_type, world_y_m = journey?.Y, elevator_shaft = journey?.Ticket?.Cab.Spec.shaft_index,
                elevator_phase = journey?.Ticket?.State.ToString(), mood = Clip(1 - (Agitation + Loneliness) / 2),
                loneliness = Loneliness, agitation = Agitation, facing_deg = goal?.facing_deg ?? (Room.center[1] > 0 ? 180 : 0),
                action = waiting ? "waiting_for_care" : "resting", pose = Traveling ? Pose.walk : goal?.posture_type=="lie_bed" || Slot?.StartsWith("bed_")==true ? Pose.lying : Rtc ? Pose.agitated : Profile.archetype == Archetype.res_high_dep_bed ?
                    Pose.lying : Profile.archetype == Archetype.res_dementia_wheelchair ? Pose.wheelchair_sit : Pose.sit,
                memory_card_id = Profile.cue_card.memory_card_id, bubble_text = waiting ? "有人方便的时候，来帮我一把好吗？" : "",
                bubble_channel = waiting ? BubbleChannel.call_bell : BubbleChannel.none, bubble_severity = waiting ? Severity.warn : Severity.info
            };
        }
    }
}
