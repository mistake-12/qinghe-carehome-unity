using System;
using System.Linq;
using System.Collections.Generic;
using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    internal sealed class OfflineStaff
    {
        internal readonly AgentStaticDto Profile;
        internal readonly int Index;
        internal readonly bool Supervisor;
        internal double[] Buckets = new double[5]; // Walk, physical care, dedicated talk, idle, parallel talk.
        internal RoomDefinitionDto Room;
        internal double[] Position;
        internal int Floor;
        internal double Facing, Burnout = 0.25, Silence, Energy = 0.70;
        internal OfflineResident Contact;
        internal bool Card, Proactive;
        internal string Action = "idle";
        private OfflineResident target;
        private double[][] path;
        private double routeLength, travelled, elevatorDistance;
        private int careLeft, talkLeft;
        private int lastAssignedFloor = -1;
        private double familiarity = 0.9;
        private readonly RoomDefinitionDto hub;

        public OfflineStaff(string shift, int index, bool supervisor, RoomDefinitionDto hub)
        {
            Index = index;
            Supervisor = supervisor;
            this.hub = hub;
            string id = supervisor ? "SUP_F1" : "CG_" + shift + "_" + (index + 1);
            bool sentinel = shift == Shift.Day && !supervisor && (index == 0 || index == 3);
            Profile = new AgentStaticDto
            {
                agent_id = id, name = supervisor ? "组长·方宁" : "护工·" + new[] { "林梅", "小陈", "阿兰", "小周", "阿敏", "小吴", "小何" }[index % 7],
                role = supervisor ? Role.supervisor : Role.caregiver,
                archetype = supervisor ? Archetype.staff_supervisor : index == 3 ? Archetype.staff_caregiver_novice : Archetype.staff_caregiver,
                home_room_id = hub.room_id, bed_slot = -1, wing = index < 2 ? "east" : "west",
                is_sentinel = sentinel, qoder_agent_id = sentinel ? "mock_agent_" + id : null
            };
            BeginShift(false);
        }

        private WardJourney journey;
        internal OfflineStaff Copy(Dictionary<OfflineResident, OfflineResident> residents,
            TwinElevatorController elevators, Dictionary<TwinElevatorController.Ride, TwinElevatorController.Ride> tickets)
        {
            var copy = (OfflineStaff)MemberwiseClone();
            copy.Buckets = (double[])Buckets.Clone();
            copy.target = target == null ? null : residents[target];
            copy.Contact = Contact == null ? null : residents[Contact];
            copy.journey = journey?.Copy(elevators, tickets);
            return copy;
        }

        public void ConfigureJourney(FloorRouteGraph graph,TwinElevatorController lifts,FloorManifestDto[] floors)
        {
            journey=new WardJourney(graph,lifts,i=>(float)floors[i].y_offset_m);
        }

        public void BeginShift(bool stratified)
        {
            Array.Clear(Buckets, 0, Buckets.Length);
            Contact = null;
            target = null;
            Action = "idle";
            Floor = journey==null && stratified ? Index % 3 : 0;
            Room = hub;
            Position = OfflineResident.Anchor(hub, "cg_idle_" + (Index % 7));
            journey?.Reset(Floor,hub.room_id,FloorRouteGraph.XZ(Position));
        }

        public void EndShift()
        {
            if (target != null) { target.Assigned = false; target.Rtc = false; }
            target = null;
            journey?.Reset(Floor,Room.room_id,FloorRouteGraph.XZ(Position));
        }

        public void Advance(OfflineResident[] residents, OfflinePlanner planner, OfflineMetrics metrics,
            int tick, Random random, Action<string, OfflineStaff, OfflineResident> record)
        {
            Contact = null;
            Card = false;
            if (target == null)
            {
                target = planner.Next(this, residents, tick);
                if (target != null)
                {
                    target.Assigned = true;
                    Proactive = target.BellTick == int.MaxValue;
                    PlanRoute(target);
                    careLeft = Supervisor ? 0 : (target.VerbalAbility < 0.5 ? 7 : 4);
                    talkLeft = planner.Cards || Supervisor ? 3 : 1;
                    if (Proactive) record(EventType.proactive_round, this, target);
                }
            }
            double reciprocal = 0, care = 0;
            var parameters = planner.Parameters;
            int assignedFloor = planner.FloorFor(Index, tick);
            bool rotated = planner.Stratified && lastAssignedFloor >= 0 && lastAssignedFloor != assignedFloor;
            if (lastAssignedFloor < 0) familiarity = parameters.initial_familiarity;
            if (rotated) familiarity *= 1 - parameters.familiarity_switch_decay;
            lastAssignedFloor = assignedFloor;
            if (target == null)
            {
                Action = "idle";
                Buckets[3]++;
            }
            else if (journey?.InTransit == true)
            {
                var old=journey.Position;
                journey.Advance(8);
                Position=new double[]{journey.Position.x,journey.Position.y};
                metrics.Distance+=UnityEngine.Vector2.Distance(old,journey.Position);
                Floor=journey.Floor;
                if (!journey.InTransit) Room=target.Room;
                Action="walk"; Buckets[0]++;
            }
            else if (travelled < routeLength)
            {
                Action = "walk";
                double distance = Math.Min(8, routeLength - travelled);
                travelled += distance;
                Position = CorridorTransitUtility.Interpolate(path, travelled / routeLength, out Facing);
                if (travelled >= elevatorDistance) Floor = target.CurrentFloor;
                Room = travelled >= routeLength ? target.Room : Room;
                metrics.Distance += distance;
                Buckets[0]++;
            }
            else
            {
                Contact = target;
                Floor = target.CurrentFloor;
                Room = target.Room;
                Position = journey == null ? target.Stand : new double[]{journey.Position.x,journey.Position.y};
                Facing = target.Bed[0] > Position[0] ? 90 : 270;
                if (target.BellTick != int.MaxValue)
                {
                    metrics.Answers++;
                    metrics.Wait += tick - target.BellTick;
                    target.BellTick = int.MaxValue;
                    record(EventType.call_bell_answered, this, target);
                }
                if (target.LastVisit != tick - 1)
                {
                    metrics.Visits++;
                    target.Rtc = random.NextDouble() < (0.05 + target.Agitation * 0.5 + (1 - target.VerbalAbility) * 0.18) * (planner.Cards ? 0.4 : 1) * (planner.Stratified ? 1.25 - 0.3 * familiarity : 1);
                    if (target.Rtc) { metrics.Refusals++; record(EventType.rtc_triggered, this, target); }
                    if (planner.Cards) record(EventType.cue_card_used, this, target);
                }
                Card = planner.Cards;
                target.LastVisit = tick;
                if (careLeft > 0)
                {
                    Action = "physical_care";
                    careLeft--;
                    care = 1;
                    Buckets[1]++;
                    reciprocal = planner.Cards ? 0.70 : 0.18;
                    Buckets[4] += reciprocal;
                    metrics.Care++;
                    if (!planner.Cards) metrics.TaskOnly++;
                }
                else
                {
                    Action = "dedicated_comm";
                    talkLeft--;
                    Buckets[2]++;
                    reciprocal = 1;
                }
                metrics.Communication += reciprocal;
                target.Loneliness = OfflineResident.Clip(target.Loneliness - 0.016 * reciprocal);
                target.Agitation = OfflineResident.Clip(target.Agitation - 0.009 * (1 + reciprocal));
                if (careLeft == 0 && talkLeft == 0)
                {
                    if (target.Rtc) record(EventType.rtc_resolved, this, target);
                    target.Rtc = false;
                    target.Assigned = false;
                    target = null;
                }
            }
            Burnout = OfflineResident.Clip(Burnout + (Action == "idle" ? -0.0007 : 0.0005));
            if (planner.Stratified)
            {
                var silence = parameters.silence_burnout;
                double verbal = Contact?.VerbalAbility ?? 0;
                double peerTalk = planner.PeerSupport && Action == "idle" && tick % 30 == 0 ? 1 : 0;
                if (Contact != null) familiarity = OfflineResident.Clip(familiarity + 0.001);
                Energy = OfflineResident.Clip(Energy - silence.alpha_mono * (1 - verbal) * care + silence.beta_recip * verbal * reciprocal + silence.beta_peer * peerTalk);
                Silence = OfflineResident.Clip(Silence + silence.gamma_acc * Math.Max(0, silence.theta_sil - Energy) - (rotated ? silence.gamma_rec : 0));
            }
        }

        public void Recover(OfflinePlanner planner)
        {
            Burnout = OfflineResident.Clip(Burnout - 0.0003);
            if (!planner.Stratified) return;
            var silence = planner.Parameters.silence_burnout;
            Silence = OfflineResident.Clip(Silence + silence.gamma_acc * Math.Max(0, silence.theta_sil - Energy) - silence.gamma_rec);
        }

        private void PlanRoute(OfflineResident resident)
        {
            if (journey!=null)
            {
                if (!journey.Go(resident.CurrentFloor,resident.Room.room_id,FloorRouteGraph.XZ(resident.Stand)))
                    throw new InvalidOperationException("Unreachable care position in " + resident.Room.room_id);
                return;
            }
            elevatorDistance = 0;
            if (Floor == resident.Profile.floor_index)
                path = CorridorTransitUtility.BuildPath(Room, Position, resident.Room, resident.Stand);
            else
            {
                var elevator = OfflineResident.Anchor(hub, "elevator_core");
                var exit = CorridorTransitUtility.BuildPath(Room, Position, hub, elevator);
                elevatorDistance = CorridorTransitUtility.Length(exit);
                path = exit.Concat(CorridorTransitUtility.BuildPath(hub, elevator, resident.Room, resident.Stand).Skip(1)).ToArray();
            }
            travelled = 0;
            routeLength = CorridorTransitUtility.Length(path);
        }

        public AgentStateDto Snapshot(RoomDefinitionDto[] zones)
        {
            var person = Contact?.Profile;
            var id = Room.room_id;
            if (journey!=null) id=journey.Room;
            else if (Action == "walk")
            {
                var physical = Array.Find(zones, r => Position[0] >= r.bounds.x_min && Position[0] <= r.bounds.x_max &&
                    Position[1] >= r.bounds.z_min && Position[1] <= r.bounds.z_max);
                if (physical != null) id = physical.room_id;
            }
            string message = person == null ? "" : Card ? person.name + "，今天想聊聊" + person.cue_card.soothing_topics[0] + "吗？我们慢慢来。" :
                Supervisor ? "我坐一会儿，听您说说今天的事。" : Action == "physical_care" ? "我来帮您整理衣袖，先把手放松好吗？" : "水温合适吗？";
            return new AgentStateDto
            {
                agent_id = Profile.agent_id, name = Profile.name, role = Profile.role, archetype = Profile.archetype, room_id = id,
                floor_index = Floor, world_pos = Position, world_y_m=journey?.Y,
                destination_floor_index=target?.CurrentFloor, destination_room_id=target?.Room.room_id,
                destination_pos=target?.Stand, destination_slot_id=target?.Room.room_id==target?.Profile.home_room_id && target!=null ? "caregiver_stand_"+target.Profile.bed_slot : null,
                slot_id=Contact?.Room.room_id==Contact?.Profile.home_room_id && Contact!=null ? "caregiver_stand_"+Contact.Profile.bed_slot : null,
                elevator_shaft=journey?.Ticket?.Cab.Spec.shaft_index,elevator_phase=journey?.Ticket?.State.ToString(), facing_deg = Facing, action = Action, mood = 1 - Burnout,
                pose = Action == "walk" ? Pose.walk : Action == "idle" ? Pose.idle : Action == "physical_care" ? Pose.bedside_care : Pose.conversation,
                burnout = Burnout, silence_burnout = Silence, fatigue = Burnout, time_pressure = target == null ? 0.15 : 0.55,
                memory_card_id = person?.cue_card.memory_card_id, memory_card_active = Card, target_agent_id = person?.agent_id, bubble_text = message,
                bubble_channel = person == null ? BubbleChannel.none : Card ? BubbleChannel.person_centered : Supervisor ? BubbleChannel.supervisor_chat : BubbleChannel.task_only,
                bubble_severity = Card ? Severity.warm : Severity.info
            };
        }
    }
}
