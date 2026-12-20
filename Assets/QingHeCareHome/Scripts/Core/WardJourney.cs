using System;
using System.Collections.Generic;
using UnityEngine;

namespace QingHeCareHome.Core
{
    /// <summary>A continuous route cursor. The same cursor drives offline travel and presentation.</summary>
    public sealed class WardJourney
    {
        private enum Leg { Rest, Approach, Wait, Board, Ride, Exit, Walk }
        private Leg leg;
        private readonly FloorRouteGraph graph;
        private TwinElevatorController lifts;
        private readonly Func<int,float> height;
        private List<Vector2> path = new List<Vector2>(), departure = new List<Vector2>();
        private int index, targetFloor;
        private string targetRoom;
        private Vector2 target;
        private bool planned;
        private bool startsOnSofa,endsOnSofa;
        public bool TransferringAtSofa { get; private set; }
        private int? preferredShaft;
        public TwinElevatorController.Ride Ticket { get; private set; }
        public string Room { get; private set; }
        public int Floor { get; private set; }
        public float Y { get; private set; }
        public Vector2 Position { get; private set; }
        public bool InTransit => leg != Leg.Rest;
        public bool InCab => leg == Leg.Ride;

        public WardJourney(FloorRouteGraph graph,TwinElevatorController lifts,Func<int,float> height)
        { this.graph=graph; this.lifts=lifts; this.height=height; }

        public WardJourney Copy(TwinElevatorController elevatorCopy,
            Dictionary<TwinElevatorController.Ride, TwinElevatorController.Ride> tickets)
        {
            var copy = (WardJourney)MemberwiseClone();
            copy.path = new List<Vector2>(path);
            copy.departure = new List<Vector2>(departure);
            copy.lifts = elevatorCopy;
            copy.Ticket = Ticket == null ? null : tickets[Ticket];
            return copy;
        }

        public void Reset(int floor,string room,Vector2 point)
        {
            lifts.Cancel(Ticket);
            Ticket=null;
            Position=graph.ResolveStandingPoint(room,point); Room=room; Floor=floor; Y=height(floor);
            leg=Leg.Rest; planned=false;
            TransferringAtSofa=false;
        }

        public bool RestoreCab(int shaft,float worldY)
        {
            Ticket=lifts.RestorePassenger(shaft,Floor,worldY);
            if (Ticket==null) return false;
            targetFloor=Floor; targetRoom=Room; target=FloorRouteGraph.XZ(Ticket.Cab.Spec.lobby_wait_pos);
            leg=Leg.Ride; Y=worldY; planned=true;
            return true;
        }

        public bool Go(int floor,string room,Vector2 point,int? shaft=null)
        {
            point=graph.ResolveStandingPoint(room,point);
            if (planned && floor==targetFloor && room==targetRoom && point.Equals(target)) return true;
            targetFloor=floor; targetRoom=room; target=point; preferredShaft=shaft;
            if (leg==Leg.Board || leg==Leg.Ride || leg==Leg.Exit ||
                ((leg==Leg.Approach || leg==Leg.Wait) && Ticket.To==floor)) return true;
            return Plan();
        }

        private bool Plan()
        {
            lifts.Cancel(Ticket);
            Ticket=null;
            index=0;
            leg=Leg.Rest;
            planned=false;
            if (Floor==targetFloor || !graph.IsV2)
            {
                if (!graph.TryBuildSameFloorPath(Floor,Room,Position,targetRoom,target,path)) return false;
                leg=Leg.Walk;
            }
            else
            {
                Ticket=lifts.Request(Floor,targetFloor,preferredShaft);
                if (!graph.TryBuildMultiFloorRoute(Floor,Room,Position,targetFloor,targetRoom,target,
                    Ticket?.Cab.Spec,path,departure,Ticket?.Pickup))
                { lifts.Cancel(Ticket); Ticket=null; return false; }
                leg=Leg.Approach;
            }
            planned=true;
            startsOnSofa=graph.InsideSofa(Room,Position);
            endsOnSofa=leg==Leg.Walk && graph.InsideSofa(targetRoom,target);
            return true;
        }

        private void Threshold(bool entering)
        {
            var spec=Ticket.Cab.Spec;
            path.Clear();
            if (entering) path.Add(FloorRouteGraph.XZ(spec.lobby_wait_pos));
            path.Add(FloorRouteGraph.XZ(spec.door_pos));
            path.Add(FloorRouteGraph.XZ(entering ? spec.cab_center : spec.lobby_wait_pos));
            index=0; leg=entering ? Leg.Board : Leg.Exit;
        }

        public void Advance(float distance)
        {
            TransferringAtSofa=false;
            if (leg==Leg.Rest || distance<=0) return;
            if (leg==Leg.Wait)
            {
                if (Ticket.State==TwinElevatorController.Phase.Boarding) Threshold(true);
                return;
            }
            if (leg==Leg.Ride)
            {
                Y=Ticket.Cab.WorldY;
                Floor=Math.Abs(Y-height(Ticket.To)) < Math.Abs(Y-height(Ticket.From)) ? Ticket.To : Ticket.From;
                Room=FloorRouteGraph.OnFloor(Floor,"elevator_lobby");
                if (Ticket.State==TwinElevatorController.Phase.Alighting) Threshold(false);
                return;
            }
            // Stop at the next turn so a rendered frame never cuts across it.
            while (index<path.Count && Position.Equals(path[index])) index++;
            if (index<path.Count)
            {
                TransferringAtSofa=(leg==Leg.Walk || leg==Leg.Approach) &&
                    ((startsOnSofa && index==1) || (endsOnSofa && index==path.Count-1));
                Position=Vector2.MoveTowards(Position,path[index],distance);
                Room=graph.Locate(Floor,Position,Room) ?? Room;
                if (!Position.Equals(path[index]) || ++index<path.Count) return;
            }
            switch (leg)
            {
                case Leg.Approach: Ticket.AtPickup(); leg=Leg.Wait; break;
                case Leg.Board: Ticket.Inside(); leg=Leg.Ride; break;
                case Leg.Exit:
                    Ticket.Outside(); Ticket=null; Plan(); break;
                default:
                    Floor=targetFloor; Y=height(Floor); Room=targetRoom; leg=Leg.Rest; break;
            }
        }
    }
}
