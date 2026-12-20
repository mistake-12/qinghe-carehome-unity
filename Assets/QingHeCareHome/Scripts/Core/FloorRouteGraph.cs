using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QingHeCareHome.Core
{
    /// <summary>Manifest spines meet only at authored door thresholds. Floor graphs share no edges.</summary>
    public sealed class FloorRouteGraph
    {
        private sealed class Vertex
        {
            public Vector2 Position;
            public readonly List<Vertex> Neighbors = new List<Vertex>();
        }

        private readonly RoomManifestDto manifest;
        private readonly Dictionary<string,Solid[]> solids;
        private readonly Dictionary<string, RoomDefinitionDto> rooms;
        private readonly Dictionary<string, List<Vertex>> local = new Dictionary<string, List<Vertex>>();
        private readonly CourtyardBoundsDto garden;
        public bool IsV2 => manifest.IsMultiFloorLayout;
        public static Vector2 XZ(double[] p) => new Vector2((float)p[0], (float)p[p.Length - 1]);
        public static string OnFloor(int floor, string id) => floor == 0 ? id : "F" + (floor + 1) + "_" + id;

        public FloorRouteGraph(RoomManifestDto manifest)
        {
            this.manifest = manifest;
            rooms = manifest.rooms.ToDictionary(r => r.room_id);
            solids=manifest.rooms.ToDictionary(r=>r.room_id,r=>IsV2 ? Solid.ForRoom(r).ToArray() : Array.Empty<Solid>());
            garden = manifest.courtyard_restricted_bounds;
            foreach (var room in rooms.Values) local.Add(room.room_id, new List<Vertex>());
            foreach (var floor in manifest.floors) BuildFloor(floor.floor_index);
        }

        private void BuildFloor(int floor)
        {
            var graph = manifest.corridor_graph;
            var spines = new Dictionary<string, Vertex>();
            foreach (var n in graph?.nodes ?? Array.Empty<CorridorNodeDto>())
            {
                var v = new Vertex { Position = XZ(n.pos) };
                spines.Add(n.id, v);
                local[OnFloor(floor, n.zone)].Add(v);
            }
            // Cross-zone edges are split at the matching architectural door, including
            // openings whose authored graph chord would otherwise clip the wall.
            foreach (var edge in graph?.edges ?? Array.Empty<CorridorEdgeDto>())
            {
                var a = spines[edge.from];
                var b = spines[edge.to];
                if (rooms.Values.Any(r => r.floor_index == floor && local[r.room_id].Contains(a) && local[r.room_id].Contains(b) && Clear(r,a.Position,b.Position)))
                    Link(a, b);
            }

            var thresholds = new Dictionary<Vector2, Vertex>();
            foreach (var room in rooms.Values.Where(r => r.floor_index == floor))
            foreach (var door in room.doors)
            {
                if (!local.ContainsKey(door.connects_to)) continue;
                var pos = XZ(door.pos);
                if (!thresholds.TryGetValue(pos, out var v))
                    thresholds[pos] = v = new Vertex { Position = pos };
                foreach (var id in new[] { room.room_id, door.connects_to })
                    if (!local[id].Contains(v)) local[id].Add(v);
            }

            foreach (var room in rooms.Values.Where(r => r.floor_index == floor))
            {
                var vertices = local[room.room_id];
                var spine = vertices.Where(spines.ContainsValue).ToArray();
                var obstacles = Obstacles(room).ToArray();
                var furniture=solids[room.room_id];
                bool openRoom=obstacles.Length==0 && furniture.Length==0;
                foreach (var solid in furniture)
                foreach (var p in solid.Corners())
                    if (Contains(room.inner_bounds ?? room.bounds,p) && !furniture.Any(s=>s.Hits(p,p)))
                        vertices.Add(new Vertex {Position=p});
                foreach (var box in obstacles)
                foreach (var x in new[] { box.x_min - 0.02, box.x_max + 0.02 })
                foreach (var z in new[] { box.z_min - 0.02, box.z_max + 0.02 })
                {
                    var p = new Vector2((float)x,(float)z);
                    if (Contains(room.bounds, p)) vertices.Add(new Vertex { Position = p });
                }
                foreach (var v in vertices)
                {
                    if (spine.Contains(v) && openRoom) continue;
                    var candidates = spine.Length == 0 || !openRoom ? vertices.AsEnumerable() : spine;
                    var visible = candidates.Where(w => w != v && Clear(room, v.Position, w.Position));
                    if (openRoom && spine.Length > 0)
                        visible = visible.OrderBy(w => Vector2.Distance(v.Position,w.Position)).Take(1);
                    foreach (var w in visible) Link(v,w);
                }
            }
        }

        private IEnumerable<RoomBoundsDto> Obstacles(RoomDefinitionDto room)
        {
            if (room.ensuite_bath_bounds != null) yield return room.ensuite_bath_bounds;
            if (room.room_id.EndsWith("elevator_lobby", StringComparison.Ordinal))
                foreach (var shaft in manifest.elevators) yield return shaft.shaft_bounds;
        }

        private static bool Contains(RoomBoundsDto b, Vector2 p) =>
            p.x >= (float)b.x_min && p.x <= (float)b.x_max && p.y >= (float)b.z_min && p.y <= (float)b.z_max;

        public string Locate(int floor, Vector2 point, string preferred = null)
        {
            if (preferred != null && rooms.TryGetValue(preferred, out var r) && (!IsV2 || r.floor_index == floor) && Contains(r.bounds,point)) return preferred;
            return rooms.Values.FirstOrDefault(x => (!IsV2 || x.floor_index == floor) && Contains(x.bounds,point))?.room_id;
        }

        public bool IsPointInsideCourtyard(Vector2 point) => garden != null && Contains(garden, point);
        public bool SegmentCrossesCourtyard(Vector2 a, Vector2 b) => garden != null && Intersects(garden,a,b);
        internal bool InsideSofa(string roomId,Vector2 point) =>
            roomId!=null && solids.TryGetValue(roomId,out var furniture) && furniture.Any(s=>s.Sofa && s.Hits(point,point));
        public bool CrossesSofa(string roomId,Vector2 from,Vector2 to) =>
            roomId!=null && solids.TryGetValue(roomId,out var furniture) && furniture.Any(s=>s.Sofa && s.Hits(from,to));

        // Legacy snapshots can place a care point at a fixed offset from a chair,
        // inside its table. Choose adjacent free floor before allocating a journey.
        public Vector2 ResolveStandingPoint(string roomId,Vector2 point)
        {
            if (roomId==null || !solids.TryGetValue(roomId,out var furniture) || !furniture.Any(s=>s.Hits(point,point))) return point;
            var room=rooms[roomId];
            if (room.anchors.Any(a=>a.posture_type!=null && XZ(a.pos)==point)) return point;
            for (int ring=1;ring<=20;ring++)
            for (int i=0;i<16;i++)
            {
                double angle=i*Math.PI/8;
                var p=point+new Vector2((float)Math.Cos(angle),(float)Math.Sin(angle))*(ring*.12f);
                if (Contains(room.inner_bounds ?? room.bounds,p) && Clear(room,p,p) &&
                    !room.anchors.Any(a=>a.posture_type!=null && (XZ(a.pos)-p).sqrMagnitude<.09f)) return p;
            }
            return point;
        }

        private static bool Intersects(RoomBoundsDto box, Vector2 a, Vector2 b,float diagonal=float.PositiveInfinity)
        {
            float lo = 0, hi = 1;
            bool Clip(float start, float delta, float min, float max)
            {
                if (delta == 0) return start >= min && start <= max;
                float t0 = (min-start)/delta, t1 = (max-start)/delta;
                lo = Math.Max(lo, Math.Min(t0,t1));
                hi = Math.Min(hi, Math.Max(t0,t1));
                return lo <= hi;
            }
            if (!Clip(a.x,b.x-a.x,(float)box.x_min,(float)box.x_max) ||
                !Clip(a.y,b.y-a.y,(float)box.z_min,(float)box.z_max)) return false;
            if (float.IsPositiveInfinity(diagonal)) return true;
            float cx=(float)(box.x_min+box.x_max)*.5f, cz=(float)(box.z_min+box.z_max)*.5f;
            return Clip(a.x+a.y-cx-cz,b.x+b.y-a.x-a.y,-diagonal,diagonal) &&
                Clip(a.x-a.y-cx+cz,b.x-b.y-a.x+a.y,-diagonal,diagonal);
        }

        private bool Clear(RoomDefinitionDto room, Vector2 a, Vector2 b) =>
            !SegmentCrossesCourtyard(a,b) && !Obstacles(room).Any(box => Intersects(box,a,b)) &&
            !solids[room.room_id].Any(s=>s.Hits(a,b));

        internal sealed class Solid
        {
            public RoomBoundsDto Box;
            public bool Sofa, Round;
            public string ContactPosture;
            public Vector2 Center, Half;
            public bool Hits(Vector2 a,Vector2 b) => Intersects(Box,a,b,Round ? Half.x*1.414214f : float.PositiveInfinity);
            public IEnumerable<Vector2> Corners()
            {
                var h=Half+Vector2.one*.025f;
                foreach (int i in new[]{-1,1})
                foreach (int j in new[]{-1,1})
                {
                    if (Round)
                    {
                        yield return Center+new Vector2(i*h.x,j*h.y*.414214f);
                        yield return Center+new Vector2(i*h.x*.414214f,j*h.y);
                    }
                    else yield return Center+new Vector2(i*h.x,j*h.y);
                }
            }
            public static IEnumerable<Solid> ForRoom(RoomDefinitionDto room)
            {
                foreach (var a in room.anchors ?? Array.Empty<FurnitureAnchorDto>())
                {
                    // Locked Blender catalog dimensions, in metres at zero yaw.
                    (float w,float d) = a.asset_key switch {
                        "furniture_lounge_sofa" => (2.14f,.86f), "furniture_dining_table" => (1.24f,1.24f),
                        "furniture_coffee_table" => (1.04f,1.04f), "furniture_mahjong_table" => (.94f,.94f),
                        "furniture_therapy_bed" => (1.20f,2.02f), "furniture_rehab_bars" => (2.82f,.98f),
                        "furniture_kitchen_island" => (2.42f,1.02f), "furniture_kitchen_stove" => (2.22f,.80f),
                        "furniture_commercial_fridge" => (1.22f,.74f), "furniture_wellness_chair" => (.80f,1.18f),
                        "furniture_craft_table" => (2.62f,1.08f), "furniture_bookshelf_tv" => (2.20f,.44f), _ => (0f,0f) };
                    if (w==0) continue;
                    float cs=(float)Math.Abs(Math.Cos(a.facing_deg*Math.PI/180));
                    float sn=(float)Math.Abs(Math.Sin(a.facing_deg*Math.PI/180));
                    var h=new Vector2(w*cs+d*sn,w*sn+d*cs)*.5f+Vector2.one*.15f;
                    // Include the TV sofa's reserved lateral approach area as well as its rotated mesh.
                    if (a.slot_id=="dining_tv_sofa") h.x=Math.Max(h.x,w*.5f+.15f);
                    var p=XZ(a.pos);
                    yield return new Solid {Center=p,Half=h,Sofa=a.asset_key=="furniture_lounge_sofa",
                        ContactPosture=a.posture_type, Round=a.asset_key=="furniture_dining_table",
                        Box=new RoomBoundsDto{x_min=p.x-h.x,x_max=p.x+h.x,z_min=p.y-h.y,z_max=p.y+h.y}};
                }
            }
        }

        private void Link(Vertex a, Vertex b)
        {
            if (a == b || a.Neighbors.Contains(b) || SegmentCrossesCourtyard(a.Position,b.Position)) return;
            a.Neighbors.Add(b);
            b.Neighbors.Add(a);
        }

        public bool TryBuildSameFloorPath(int floorIndex, string fromRoomId, Vector2 startXZ,
            string toRoomId, Vector2 endXZ, List<Vector2> outWaypoints)
        {
            outWaypoints.Clear();
            if (!SeatApproach(fromRoomId,startXZ,out var start) || !SeatApproach(toRoomId,endXZ,out var end)) return false;
            if (startXZ==endXZ && fromRoomId==toRoomId && rooms[fromRoomId].floor_index==floorIndex &&
                Contains(rooms[fromRoomId].bounds,startXZ) && (start!=startXZ || Clear(rooms[fromRoomId],startXZ,startXZ)))
            {
                outWaypoints.Add(startXZ); outWaypoints.Add(endXZ);
                return true;
            }
            // Enter the TV nook through its south aisle and reach the armchair along
            // the north aisle. Keep the final chair position distinct from its approach.
            if (toRoomId==OnFloor(floorIndex,"dining_room"))
            {
                var room=rooms[toRoomId];
                var chair=Array.Find(room.anchors,a=>a.slot_id=="dining_tv_chair");
                if (chair!=null && XZ(chair.pos)==endXZ)
                {
                    var sofa=Array.Find(room.anchors,a=>a.slot_id=="dining_tv_sofa");
                    if (sofa!=null)
                    {
                        var center=XZ(sofa.pos);
                        var north=new Vector2(center.x-.95f,endXZ.y);
                        if (Contains(room.inner_bounds ?? room.bounds,north) && Clear(room,north,endXZ)) end=north;
                        if (fromRoomId==toRoomId && room.doors.Any(d=>XZ(d.pos)==startXZ))
                        {
                            var south=center+new Vector2(-.95f,-1.70f);
                            var next=new List<Vector2>();
                            if (BuildAislePath(floorIndex,fromRoomId,start,toRoomId,south,outWaypoints) &&
                                BuildAislePath(floorIndex,toRoomId,south,toRoomId,end,next))
                            {
                                outWaypoints.AddRange(next.Skip(1));
                                if (end!=endXZ) outWaypoints.Add(endXZ);
                                return true;
                            }
                        }
                    }
                }
            }
            if (!BuildAislePath(floorIndex,fromRoomId,start,toRoomId,end,outWaypoints)) return false;
            if (start!=startXZ) outWaypoints.Insert(0,startXZ);
            if (end!=endXZ) outWaypoints.Add(endXZ);
            return true;
        }

        // A seat inside a sofa has a short ingress/egress leg. The visibility graph
        // itself contains no edges inside the body, even when re-planning mid-transfer.
        private bool SeatApproach(string roomId,Vector2 p,out Vector2 approach)
        {
            approach=p;
            if (roomId==null || !solids.TryGetValue(roomId,out var furniture)) return false;
            foreach (var sofa in furniture)
            {
                if (!sofa.Hits(p,p)) continue;
                if (sofa.ContactPosture==null) return false;
                var r=rooms[roomId];
                foreach (var seat in r.anchors.Where(a=>a.posture_type==sofa.ContactPosture))
                {
                    var center=XZ(seat.pos);
                    if (!sofa.Hits(center,center)) continue;
                    double yaw=seat.facing_deg*Math.PI/180;
                    var forward=new Vector2((float)Math.Sin(yaw),(float)Math.Cos(yaw));
                    foreach (var edge in new[]{new Vector2((float)sofa.Box.x_min-.025f,center.y),
                        new Vector2((float)sofa.Box.x_max+.025f,center.y),new Vector2(center.x,(float)sofa.Box.z_min-.025f),
                        new Vector2(center.x,(float)sofa.Box.z_max+.025f)}.OrderByDescending(e=>Vector2.Dot((e-center).normalized,forward)))
                    {
                        if (!Contains(r.inner_bounds ?? r.bounds,edge) || furniture.Any(s=>s!=sofa && s.Hits(center,edge))) continue;
                        if (Vector2.Distance(center,p)+Vector2.Distance(p,edge)>Vector2.Distance(center,edge)+.0001f) continue;
                        approach=edge;
                        return true;
                    }
                }
                return false;
            }
            return true;
        }

        private bool BuildAislePath(int floorIndex, string fromRoomId, Vector2 startXZ,
            string toRoomId, Vector2 endXZ, List<Vector2> outWaypoints)
        {
            outWaypoints.Clear();
            if (fromRoomId == null || toRoomId == null || !rooms.TryGetValue(fromRoomId,out var from) ||
                !rooms.TryGetValue(toRoomId,out var to) || (IsV2 && (from.floor_index != floorIndex || to.floor_index != floorIndex)) ||
                !Contains(from.bounds,startXZ) || !Contains(to.bounds,endXZ)) return false;
            if (from == to && Clear(from,startXZ,endXZ))
            {
                outWaypoints.Add(startXZ);
                outWaypoints.Add(endXZ);
                return true;
            }

            var start = new Vertex { Position = startXZ };
            var end = new Vertex { Position = endXZ };
            var goals = new HashSet<Vertex>(local[toRoomId].Where(v => Clear(to,v.Position,endXZ)));
            start.Neighbors.AddRange(local[fromRoomId].Where(v => Clear(from,startXZ,v.Position)));
            var open = new List<Vertex> { start };
            var costs = new Dictionary<Vertex,float> { [start] = 0 };
            var previous = new Dictionary<Vertex,Vertex>();
            while (open.Count != 0)
            {
                int best = 0;
                float score = float.PositiveInfinity;
                for (int i = 0; i < open.Count; i++)
                {
                    float f = costs[open[i]] + Vector2.Distance(open[i].Position,endXZ);
                    if (f < score) { best = i; score = f; }
                }
                var v = open[best];
                open.RemoveAt(best);
                if (v == end)
                {
                    while (v != start) { outWaypoints.Add(v.Position); v = previous[v]; }
                    outWaypoints.Add(startXZ);
                    outWaypoints.Reverse();
                    return true;
                }
                void Relax(Vertex w)
                {
                    float g = costs[v] + Vector2.Distance(v.Position,w.Position);
                    if (costs.TryGetValue(w,out var old) && g >= old) return;
                    costs[w] = g;
                    previous[w] = v;
                    if (!open.Contains(w)) open.Add(w);
                }
                foreach (var w in v.Neighbors) Relax(w);
                if (goals.Contains(v)) Relax(end);
            }
            return false;
        }

        public bool TryBuildMultiFloorRoute(int fromFloor,string fromRoom,Vector2 start,int toFloor,
            string toRoom,Vector2 end,ElevatorSpecDto shaft,List<Vector2> approach,List<Vector2> departure,
            Vector2? pickup = null)
        {
            approach.Clear();
            departure.Clear();
            if (shaft == null || !shaft.floors.Contains(fromFloor) || !shaft.floors.Contains(toFloor)) return false;
            var wait = XZ(shaft.lobby_wait_pos);
            return TryBuildSameFloorPath(fromFloor,fromRoom,start,OnFloor(fromFloor,"elevator_lobby"),pickup ?? wait,approach)
                && TryBuildSameFloorPath(toFloor,OnFloor(toFloor,"elevator_lobby"),wait,toRoom,end,departure);
        }
    }
}
