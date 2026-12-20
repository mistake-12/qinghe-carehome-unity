using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QingHeCareHome.Core
{
    // One resident with mobility equipment per cab. A cab stays docked until its
    // passenger finishes the threshold crossing in either direction.
    public sealed class TwinElevatorController
    {
        public enum Phase { Waiting, Boarding, Riding, Alighting, Complete }
        public sealed class Ride
        {
            public Cab Cab { get; internal set; }
            public int From { get; internal set; }
            public int To { get; internal set; }
            public Phase State { get; internal set; }
            public Vector2 Pickup { get; internal set; }
            internal bool Arrived, Boarded, Exited;
            public void AtPickup() => Arrived = true;
            public void Inside() { if (State == Phase.Boarding) Boarded = true; }
            public void Outside() { if (State == Phase.Alighting) Exited = true; }
        }

        public sealed class Cab
        {
            public ElevatorSpecDto Spec { get; internal set; }
            public float WorldY { get; internal set; }
            public float DoorOpen01 { get; internal set; }
            internal readonly List<Ride> Queue = new List<Ride>();
        }

        private readonly Dictionary<int,float> heights;
        private readonly Dictionary<(int,int),List<Vector2>> waitingPlaces = new Dictionary<(int,int),List<Vector2>>();
        public IReadOnlyList<Cab> Cabs { get; }
        public TwinElevatorController(RoomManifestDto manifest)
        {
            heights = manifest.floors.ToDictionary(f=>f.floor_index,f=>(float)f.y_offset_m);
            Cabs = (manifest.elevators ?? Array.Empty<ElevatorSpecDto>()).OrderBy(s=>s.shaft_index)
                .Select(s=>new Cab { Spec=s, WorldY=heights[s.floors[0]] }).ToArray();
            foreach (var cab in Cabs)
            foreach (int floor in cab.Spec.floors)
            {
                var room=manifest.rooms?.FirstOrDefault(r=>r.room_id==FloorRouteGraph.OnFloor(floor,"elevator_lobby"));
                var edge=room?.inner_bounds ?? room?.bounds;
                var wait=FloorRouteGraph.XZ(cab.Spec.lobby_wait_pos);
                var places=new List<Vector2>();
                if (edge!=null)
                {
                    // A shared physical grid keeps both queues separated. Stay on the public side
                    // of the landing and keep cab-door approach/departure lanes unobstructed.
                    var outward=(wait-FloorRouteGraph.XZ(cab.Spec.door_pos)).normalized;
                    for (double z=edge.z_min+.24;z<edge.z_max-.23;z+=.48)
                    for (double x=edge.x_min+.24;x<edge.x_max-.23;x+=.48)
                    {
                        var p=new Vector2((float)x,(float)z);
                        if (Vector2.Dot(p-wait,outward)<-.01f) continue;
                        if (Cabs.Any(c=>Vector2.Distance(p,FloorRouteGraph.XZ(c.Spec.lobby_wait_pos))<.45f)) continue;
                        if (room.anchors?.Any(a=>a.asset_key!=null && Vector2.Distance(p,FloorRouteGraph.XZ(a.pos))<.45f)==true) continue;
                        places.Add(p);
                    }
                }
                if (places.Count==0) places.Add(wait);
                waitingPlaces[(floor,cab.Spec.shaft_index)]=places.OrderBy(p=>(p-wait).sqrMagnitude).ToList();
            }
        }

        private TwinElevatorController(TwinElevatorController source, Dictionary<Ride, Ride> tickets)
        {
            heights = source.heights;
            waitingPlaces = source.waitingPlaces;
            Cabs = source.Cabs.Select(original =>
            {
                var cab = new Cab { Spec = original.Spec, WorldY = original.WorldY, DoorOpen01 = original.DoorOpen01 };
                foreach (var passenger in original.Queue)
                {
                    var copy = new Ride
                    {
                        Cab = cab, From = passenger.From, To = passenger.To, State = passenger.State,
                        Pickup = passenger.Pickup, Arrived = passenger.Arrived, Boarded = passenger.Boarded, Exited = passenger.Exited
                    };
                    tickets.Add(passenger, copy);
                    cab.Queue.Add(copy);
                }
                return cab;
            }).ToArray();
        }

        public TwinElevatorController Copy(out Dictionary<Ride, Ride> tickets)
        {
            tickets = new Dictionary<Ride, Ride>();
            return new TwinElevatorController(this, tickets);
        }

        public Ride Request(int from,int to,int? preferredShaft = null)
        {
            var cab = Cabs.Where(c=>c.Spec.floors.Contains(from) && c.Spec.floors.Contains(to))
                .OrderBy(c=>c.Spec.shaft_index==preferredShaft ? 0 : 1).ThenBy(c=>c.Queue.Count).ThenBy(c=>Math.Abs(c.WorldY-heights[from])).FirstOrDefault();
            if (cab == null) return null;
            var places=waitingPlaces[(from,cab.Spec.shaft_index)];
            int place=places.FindIndex(p=>!Cabs.Any(c=>c.Queue.Any(r=>r.From==from && !r.Boarded && r.Pickup==p)));
            if (place<0) return null;
            var ride = new Ride { Cab=cab, From=from, To=to, Pickup=places[place] };
            cab.Queue.Add(ride);
            return ride;
        }

        public Ride RestorePassenger(int shaft,int floor,float worldY)
        {
            var cab=Cabs.FirstOrDefault(c=>c.Spec.shaft_index==shaft);
            if (cab==null || cab.Queue.Count!=0) return null;
            var ride=Request(floor,floor,shaft);
            if (ride==null) return null;
            ride.Arrived=true; ride.Boarded=true; ride.State=Phase.Riding;
            cab.WorldY=worldY; cab.DoorOpen01=0;
            return ride;
        }

        public void Cancel(Ride ride)
        {
            if (ride == null) return;
            ride.Cab.Queue.Remove(ride);
            ride.State = Phase.Complete;
        }

        private static float Move(float current,float target,float step) =>
            current < target ? Math.Min(target,current+step) : Math.Max(target,current-step);

        public void Advance(float dt)
        {
            if (dt <= 0) return;
            foreach (var cab in Cabs)
            {
                var trip = cab.Queue.FirstOrDefault();
                if (trip == null) { cab.DoorOpen01 = Move(cab.DoorOpen01,0,dt*2); continue; }
                bool departing = trip.Boarded;
                float destination = heights[departing ? trip.To : trip.From];
                if (cab.WorldY != destination || trip.Exited)
                {
                    if (cab.DoorOpen01 > 0) { cab.DoorOpen01 = Move(cab.DoorOpen01,0,dt*2); continue; }
                    if (trip.Exited) { Cancel(trip); continue; }
                    if (departing) trip.State = Phase.Riding;
                    cab.WorldY = Move(cab.WorldY,destination,dt*2.2f);
                }
                else if (trip.Arrived)
                {
                    cab.DoorOpen01 = Move(cab.DoorOpen01,1,dt*2);
                    if (cab.DoorOpen01 == 1) trip.State = departing ? Phase.Alighting : Phase.Boarding;
                }
            }
        }
    }
}
