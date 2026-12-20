using System;
using System.Linq;
using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    internal sealed class OfflinePlanner
    {
        private readonly string arm;
        public readonly bool Batching, Rounding, Cards, Stratified;

        internal Regime2ParamsDto Parameters { get; }
        internal bool PeerSupport => arm == ArmId.Int_RoleBridge || !Parameters.peer_talk_restricted;
        internal bool Mixed => arm == ArmId.Int_MicroHybridCohort;

        internal FloorManifestDto[] Floors;
        internal int FloorFor(int index, int tick)
        {
            int period = Parameters.rotation_period_days;
            int rotations = period > 0 ? Math.Max(0, tick) / 1440 / period : 0;
            return (index + rotations) % (Floors?.Length ?? Parameters.stratified_floors);
        }

        public OfflinePlanner(string arm, Regime2ParamsDto parameters = null)
        {
            this.arm = arm;
            Parameters = parameters ?? RegimeDefaults.Create(arm);
            switch (arm)
            {
                case ArmId.Baseline: break;
                case ArmId.DirectionA_Full: Batching = Rounding = Cards = true; break;
                case ArmId.Ablation_NoBatching: Rounding = Cards = true; break;
                case ArmId.Ablation_NoRounding: Batching = Cards = true; break;
                case ArmId.Ablation_NoCueCard: Batching = Rounding = true; break;
                case ArmId.R2_FieldStratified:
                case ArmId.Int_CrossFloorRotation:
                case ArmId.Int_MicroHybridCohort:
                case ArmId.Int_RoleBridge:
                case ArmId.Int_SociallyAwareAI:
                    Stratified = Batching = true;
                    Rounding = arm != ArmId.R2_FieldStratified && arm != ArmId.Int_CrossFloorRotation;
                    Cards = arm == ArmId.Int_SociallyAwareAI;
                    break;
                default: throw new ArgumentException("Unknown arm: " + arm);
            }
        }

        public OfflineResident Next(OfflineStaff staff, OfflineResident[] residents, int tick)
        {
            int floor = FloorFor(staff.Index, tick);
            var available = residents.Where(r => !r.Assigned && !r.Traveling &&
                (!Stratified || staff.Supervisor || r.CurrentFloor == floor || staff.Profile.agent_id.StartsWith("CG_Night")));
            var queue = available.Where(r => r.BellTick != int.MaxValue).OrderBy(r => r.BellTick).ToList();
            if (queue.Count == 0 && (Rounding || staff.Supervisor))
            {
                queue = available.Where(r => tick - r.LastVisit >= 85)
                    .OrderByDescending(r => Priority(staff, r, tick)).Take(5).ToList();
            }
            if (queue.Count == 0) return null;
            if (!Batching || queue.Count == 1 || (queue[0].BellTick != int.MaxValue && tick - queue[0].BellTick > 25)) return queue[0];
            // Optimize the oldest batch as an open route, keeping the staff position fixed.
            if (queue.Count > 6) queue.RemoveRange(6, queue.Count - 6);
            for (int left = 0; left < queue.Count - 1; left++)
            for (int right = left + 1; right < queue.Count; right++)
            {
                var a = left == 0 ? staff.Position : queue[left - 1].Stand;
                var b = queue[left].Stand;
                var c = queue[right].Stand;
                var d = right + 1 == queue.Count ? null : queue[right + 1].Stand;
                int fa=left==0 ? staff.Floor : queue[left-1].CurrentFloor;
                int fb=queue[left].CurrentFloor, fc=queue[right].CurrentFloor;
                int fd=d==null ? 0 : queue[right+1].CurrentFloor;
                if (Distance(a,fa,c,fc)+Distance(b,fb,d,fd)<Distance(a,fa,b,fb)+Distance(c,fc,d,fd))
                    queue.Reverse(left,right-left+1);
            }
            return queue[0];
        }

        private double Priority(OfflineStaff staff, OfflineResident resident, int tick)
        {
            int wait = tick - resident.LastVisit;
            if (staff.Supervisor && !Parameters.socially_aware_ai_routing && !PeerSupport)
                return wait * Math.Pow(resident.VerbalAbility, Parameters.supervisor_matthew_beta);
            return wait * (2 - resident.VerbalAbility);
        }

        private double Distance(double[] a,int fa,double[] b,int fb) =>
            b == null ? 0 : Math.Abs(a[0] - b[0]) + Math.Abs(a[1] - b[1]) +
                (Floors==null ? 0 : Math.Abs(Floors[fa].y_offset_m-Floors[fb].y_offset_m));
    }
}
