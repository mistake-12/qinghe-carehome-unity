using System;
using System.Collections.Generic;

namespace QingHeCareHome.Core
{
    public static class CorridorTransitUtility
    {
        // Ground coordinates use [x,z]. Waypoints are orthogonal and sampled by distance, not segment count.
        public static double[][] BuildPath(RoomDefinitionDto from, double[] start, RoomDefinitionDto to, double[] end)
        {
            var path = new List<double[]> { start };
            if (from.room_id != to.room_id)
            {
                if ((from.room_id == "activity_room" && to.room_id == "dining_room") ||
                    (to.room_id == "activity_room" && from.room_id == "dining_room"))
                {
                    Add(path, start[0], 7.2);
                    Add(path, 1.2, 7.2);
                    Add(path, end[0], 7.2);
                }
                else
                {
                    Exit(path, from);
                    var reverse = new List<double[]> { end };
                    Exit(reverse, to);
                    reverse.Reverse();
                    foreach (var point in reverse) Add(path, point[0], point[1]);
                }
            }
            Add(path, end[0], path[path.Count - 1][1]);
            Add(path, end[0], end[1]);
            return path.ToArray();
        }

        // V2 segments can run diagonally between a corridor spine and a door.
        public static double[][] BuildPath(FloorRouteGraph graph,int floor,RoomDefinitionDto from,double[] start,
            RoomDefinitionDto to,double[] end)
        {
            var points = new List<UnityEngine.Vector2>();
            if (!graph.TryBuildSameFloorPath(floor,from.room_id,FloorRouteGraph.XZ(start),to.room_id,FloorRouteGraph.XZ(end),points))
                return Array.Empty<double[]>();
            return points.ConvertAll(p=>new double[] { p.x,p.y }).ToArray();
        }

        private static double SegmentLength(double dx,double dz) => Math.Sqrt(dx*dx+dz*dz);

        private static void Exit(List<double[]> path, RoomDefinitionDto room)
        {
            var door = room.doors[0].pos;
            if (room.room_id == "activity_room")
            {
                Add(path, path[0][0], 7.2);
                Add(path, 1.2, 7.2);
                Add(path, -2.2, 7.2);
                door = new[] { -2.2, 3.0 };
            }
            Add(path, door[0], path[path.Count - 1][1]);
            Add(path, door[0], door[1]);
            Add(path, door[0], 0);
        }

        private static void Add(List<double[]> path, double x, double z)
        {
            var last = path[path.Count - 1];
            if (last[0] != x || last[1] != z) path.Add(new[] { x, z });
        }

        public static double Length(double[][] path)
        {
            double length = 0;
            for (int i = 1; i < path.Length; i++)
                length += SegmentLength(path[i][0] - path[i - 1][0],path[i][1] - path[i - 1][1]);
            return length;
        }

        public static double[] Interpolate(double[][] path, double alpha, out double facingDegrees)
        {
            double remaining = Math.Max(0, Math.Min(1, alpha)) * Length(path);
            facingDegrees = 0;
            for (int i = 1; i < path.Length; i++)
            {
                var a = path[i - 1];
                double dx = path[i][0] - a[0], dz = path[i][1] - a[1];
                var length = SegmentLength(dx,dz);
                if (length == 0) continue;
                if (remaining <= length || i == path.Length - 1)
                {
                    facingDegrees = (Math.Atan2(dx, dz) * 180 / Math.PI + 360) % 360;
                    var fraction = Math.Min(remaining / length, 1);
                    return new[] { a[0] + dx * fraction, a[1] + dz * fraction };
                }
                remaining -= length;
            }
            return path[path.Length - 1];
        }
    }
}
