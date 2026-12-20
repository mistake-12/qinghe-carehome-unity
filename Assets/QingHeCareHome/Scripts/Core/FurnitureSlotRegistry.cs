using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QingHeCareHome.Core
{
    public sealed class FurnitureSlotRegistry
    {
        private readonly Dictionary<string,RoomDefinitionDto> rooms;
        private readonly Dictionary<(int,string,Vector2),string> owners = new Dictionary<(int,string,Vector2),string>();
        private readonly Dictionary<string,(int,string,Vector2)> leases = new Dictionary<string,(int,string,Vector2)>();
        private readonly Dictionary<string,(int,string,Vector2)> occupied = new Dictionary<string,(int,string,Vector2)>();
        private readonly Dictionary<string, FloorRouteGraph.Solid[]> obstacles;
        public FurnitureSlotRegistry(RoomManifestDto manifest)
        {
            rooms = manifest.rooms.ToDictionary(r=>r.room_id);
            obstacles = manifest.rooms.ToDictionary(r=>r.room_id,r=>FloorRouteGraph.Solid.ForRoom(r).ToArray());
        }
        public void Vacate(string id)
        {
            if (occupied.TryGetValue(id,out var key))
            {
                occupied.Remove(id);
                if (!leases.TryGetValue(id,out var pending) || pending != key) owners.Remove(key);
            }
        }
        public void Arrive(string id)
        {
            Vacate(id);
            if (leases.TryGetValue(id,out var key)) occupied[id] = key;
        }
        public void Release(string id)
        {
            Vacate(id);
            DropReservation(id);
        }
        private void DropReservation(string id)
        {
            if (!leases.TryGetValue(id,out var key)) return;
            leases.Remove(id);
            if (!occupied.TryGetValue(id,out var held) || key != held) owners.Remove(key);
        }

        private bool Taken(string id,int floor,Vector2 p) =>
            owners.Any(pair=>pair.Value!=id && pair.Key.Item1==floor &&
                (pair.Key.Item3-p).sqrMagnitude<.16f);

        // An explicit seek may sample multiple travelers at the same route vertex.
        // Reserve their starting positions before continuous presentation resumes.
        public FurnitureAnchorDto ReserveArrival(string id,int floor,string room,Vector2 point,float facing,FloorRouteGraph graph)
        {
            room=graph.Locate(floor,point,room);
            if (room==null) return null;
            Vector2 start=point;
            if (Taken(id,floor,point))
            {
                var path=new List<Vector2>();
                bool found=false;
                for (int ring=1;ring<=12 && !found;ring++)
                for (int i=0;i<8*ring;i++)
                {
                    float angle=i*Mathf.PI/(4*ring);
                    var p=start+.44f*ring*new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    if (Taken(id,floor,p) || rooms[room].anchors.Any(a=>a.asset_key!=null &&
                        (FloorRouteGraph.XZ(a.pos)-p).sqrMagnitude<.16f)) continue;
                    if (!graph.TryBuildSameFloorPath(floor,room,start,room,p,path) || path.Count!=2) continue;
                    point=p; found=true; break;
                }
                if (!found) return null;
            }
            DropReservation(id);
            var key=(floor,room,point);
            owners[key]=id;
            leases[id]=key;
            return new FurnitureAnchorDto {slot_id="arrival",facing_deg=facing,pos=new[]{(double)point.x,0,(double)point.y}};
        }

        public FurnitureAnchorDto Resolve(string id,int floor,string room,string slot,string posture,Vector2 near)
        {
            if (room == null || !rooms.TryGetValue(room,out var r)) return null;
            var preferred = Array.Find(r.anchors,a=>a.slot_id==slot);
            string desired = preferred?.posture_type ?? posture;
            foreach (var a in r.anchors.Where(a=>a.posture_type != null &&
                (a.slot_id == slot || a.posture_type == desired))
                .OrderBy(a=>a.slot_id == slot ? 0 : 1)
                .ThenBy(a=>(FloorRouteGraph.XZ(a.pos)-near).sqrMagnitude))
            {
                var key = (floor,room,FloorRouteGraph.XZ(a.pos));
                if (Taken(id,floor,key.Item3)) continue;
                DropReservation(id);
                owners[key] = id;
                leases[id] = key;
                return a;
            }
            // A full room keeps its occupants standing at distinct reachable positions.
            if (preferred != null || desired!=null && r.anchors.Any(a=>a.posture_type==desired))
            {
                var bounds=r.inner_bounds ?? r.bounds;
                for (double z=bounds.z_min+.4;z<bounds.z_max-.3;z+=.65)
                for (double x=bounds.x_min+.4;x<bounds.x_max-.3;x+=.65)
                {
                    var p=new Vector2((float)x,(float)z);
                    var bath=r.ensuite_bath_bounds;
                    if (bath!=null && x>=bath.x_min-.2 && x<=bath.x_max+.2 && z>=bath.z_min-.2 && z<=bath.z_max+.2) continue;
                    if (Taken(id,floor,p) || r.anchors.Any(a=>(FloorRouteGraph.XZ(a.pos)-p).sqrMagnitude<.49f) ||
                        obstacles[room].Any(s=>s.Hits(p,p))) continue;
                    var key=(floor,room,p);
                    DropReservation(id);
                    owners[key]=id; leases[id]=key;
                    return new FurnitureAnchorDto {pos=new[]{x,0.0,z},slot_id="waiting",posture_type="stand_idle"};
                }
            }
            DropReservation(id);
            return null;
        }
    }
}
