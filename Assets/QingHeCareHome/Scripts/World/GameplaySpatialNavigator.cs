using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using QingHeCareHome.Core;
using UnityEngine;

namespace QingHeCareHome.World
{
    /// <summary>Logical campus coordinates. No visual floor offsets or manifest mutations enter collision queries.</summary>
    public sealed class GameplaySpatialNavigator
    {
        public const string Courtyard = "@courtyard";
        private static readonly ConditionalWeakTable<RoomManifestDto, GameplaySpatialNavigator> Navigators =
            new ConditionalWeakTable<RoomManifestDto, GameplaySpatialNavigator>();
        private static GameplaySpatialNavigator latest;

        private readonly struct Box
        {
            public readonly float Left, Right, South, North;

            public Box(float left, float right, float south, float north)
            {
                Left = left;
                Right = right;
                South = south;
                North = north;
            }

            public Box(RoomBoundsDto dto, float padding = 0)
                : this((float)dto.x_min - padding, (float)dto.x_max + padding,
                    (float)dto.z_min - padding, (float)dto.z_max + padding) { }

            public bool Contains(Vector2 p) => p.x >= Left && p.x <= Right && p.y >= South && p.y <= North;
            public Vector2 Clamp(Vector2 p) => new Vector2(Mathf.Clamp(p.x, Left, Right), Mathf.Clamp(p.y, South, North));
            public Vector2 Center => new Vector2((Left + Right) * .5f, (South + North) * .5f);
        }

        private readonly struct DoorPortal
        {
            public readonly string OtherRoom;
            public readonly Vector2 Center;
            public readonly bool AcrossX;
            private readonly float halfWidth;

            public DoorPortal(string otherRoom, Vector2 center, bool acrossX, float width)
            {
                OtherRoom = otherRoom;
                Center = center;
                AcrossX = acrossX;
                halfWidth = Mathf.Max(.20f, width * .5f - .13f);
            }

            public bool Contains(Vector2 p)
            {
                var offset = p - Center;
                return AcrossX
                    ? Mathf.Abs(offset.x) <= .43f && Mathf.Abs(offset.y) <= halfWidth
                    : Mathf.Abs(offset.y) <= .43f && Mathf.Abs(offset.x) <= halfWidth;
            }
        }

        private readonly struct FurnitureBox
        {
            private readonly Vector2 center, half;
            private readonly float cosine, sine;
            private readonly bool round;

            public FurnitureBox(FurnitureAnchorDto anchor, float width, float depth, float padding, bool round)
            {
                center = FloorRouteGraph.XZ(anchor.pos);
                half = new Vector2(width * .5f + padding, depth * .5f + padding);
                float angle = (float)anchor.facing_deg * Mathf.Deg2Rad;
                cosine = Mathf.Cos(angle);
                sine = Mathf.Sin(angle);
                this.round = round;
            }

            public bool Contains(Vector2 p)
            {
                p -= center;
                float x = Mathf.Abs(p.x * cosine - p.y * sine);
                float z = Mathf.Abs(p.x * sine + p.y * cosine);
                return x <= half.x && z <= half.y && (!round || x + z <= half.x * 1.414214f);
            }
        }

        private sealed class RoomNavCell
        {
            public string Id, Name, Type;
            public int Floor;
            public Box Bounds, Inner;
            public Box[] BathPartitions;
            public FurnitureBox[] Furniture;
            public DoorPortal[] Doors;
            public bool IsLiftLobby;
        }

        private static readonly Box Estate = new Box(-87.6f, 87.6f, -73f, 67.15f);
        private static readonly Box Shell = new Box(-36.35f, 36.35f, -25.35f, 27.2f);
        private static readonly Box OpenCourtyard = new Box(-20.9f, 20.9f, -5.9f, 27.5f);
        private static readonly Box[] ParkObstacles =
        {
            new Box(-86.5f, -61.2f, -68.8f, -35.4f), new Box(-19.5f, -14.1f, -73.1f, -69.3f),
            new Box(14.6f, 21.8f, -73.1f, -71.9f), new Box(17.4f, 23f, -32.8f, -30.2f),
            Car(32f,-49.8f), Car(38f,-49.8f), Car(47.2f,-49.8f), Car(53.2f,-49.8f), Car(65.4f,-49.8f),
            Car(35f,-62.6f), Car(47.2f,-62.6f), Car(50.2f,-62.6f), Car(62.4f,-62.6f), Car(68.4f,-62.6f),
            Car(-31.5f,-49.8f), Car(-46.8f,-49.8f), Car(-35.2f,-62.6f), Car(-50.5f,-62.6f),
            Footprint(-28f,49f,.65f,.65f), Footprint(31f,49f,.65f,.65f),
            Footprint(-28f,47.7f,.87f,.39f), Footprint(-28f,50.3f,.87f,.39f),
            Footprint(31f,47.7f,.87f,.39f), Footprint(31f,50.3f,.87f,.39f),
            Footprint(64f,-20f,.65f,.65f),
            Footprint(-70f,6.5f,2.1f,.86f), Footprint(-70f,13.5f,2.1f,.86f),
            Footprint(-70f,20.5f,2.1f,.86f), Footprint(-70f,27.5f,2.1f,.86f),
            Footprint(-52f,6.5f,2.1f,.86f), Footprint(-52f,13.5f,2.1f,.86f),
            Footprint(-52f,20.5f,2.1f,.86f), Footprint(-52f,27.5f,2.1f,.86f),
            Footprint(-61f,14.8f,1.32f,.57f), Footprint(-61f,19.2f,1.32f,.57f)
        };
        private static readonly Vector2[] Pond =
        {
            new Vector2(-15.5f,44.5f), new Vector2(-14.2f,48.8f), new Vector2(-9.8f,52.2f), new Vector2(-3.5f,53f),
            new Vector2(1.8f,50.8f), new Vector2(7.5f,52.8f), new Vector2(14.2f,52f), new Vector2(18.8f,48.5f),
            new Vector2(19.6f,44f), new Vector2(17.5f,39.2f), new Vector2(12.2f,37.2f), new Vector2(6f,38f),
            new Vector2(1.2f,39.8f), new Vector2(-4.2f,37.5f), new Vector2(-10.8f,38f), new Vector2(-14.8f,40.8f)
        };
        private static readonly Vector2[] Track =
        {
            new Vector2(24f,-33.5f), new Vector2(42f,-34.2f), new Vector2(62f,-34f), new Vector2(76f,-31.5f),
            new Vector2(82.5f,-22.5f), new Vector2(83.5f,0f), new Vector2(83.5f,28f), new Vector2(82f,50f),
            new Vector2(74f,59.5f), new Vector2(46f,60f), new Vector2(0f,59.5f), new Vector2(-46f,60f),
            new Vector2(-74f,59.5f), new Vector2(-82.5f,50f), new Vector2(-83.5f,24f), new Vector2(-83.5f,-4f),
            new Vector2(-80f,-24f), new Vector2(-68f,-30.5f), new Vector2(-46f,-31.5f), new Vector2(-22f,-33f)
        };
        private static readonly float[] SlideAngles = { 25f, -25f, 50f, -50f, 72f, -72f };
        private static readonly Vector2[] SearchDirections = BuildSearchDirections();
        private static readonly string[] FloorNames = { "1F", "2F", "3F", "4F" };

        private readonly Dictionary<string, RoomNavCell> rooms = new Dictionary<string, RoomNavCell>(StringComparer.Ordinal);
        private readonly List<RoomNavCell>[] floors;
        private readonly Box[] shafts;
        private readonly FloorRouteGraph routeGraph;
        private readonly DoorPortal[] exteriorDoors;
        private readonly Box legacyCourtyard;
        private readonly bool hasLegacyCourtyard, waterfront;

        public static GameplaySpatialNavigator ForManifest(RoomManifestDto manifest, FloorRouteGraph routeGraph, float campusSizeZ)
        {
            if (manifest == null) return null;
            if (!Navigators.TryGetValue(manifest, out var navigator))
            {
                navigator = new GameplaySpatialNavigator(manifest, routeGraph, campusSizeZ);
                Navigators.Add(manifest, navigator);
            }
            latest = navigator;
            return navigator;
        }

        public GameplaySpatialNavigator(RoomManifestDto manifest, FloorRouteGraph routeGraph, float campusSizeZ)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            this.routeGraph = routeGraph;
            waterfront = campusSizeZ >= 120f;
            var garden = manifest.courtyard_restricted_bounds;
            hasLegacyCourtyard = garden != null;
            if (garden != null)
                legacyCourtyard = new Box((float)garden.x_min + .14f, (float)garden.x_max - .14f, (float)garden.z_min + .14f,
                    (float)(garden.north_fence_z > garden.z_min ? garden.north_fence_z : garden.z_max) - .35f);

            var definitions = manifest.rooms ?? Array.Empty<RoomDefinitionDto>();
            int count = Mathf.Max(1, manifest.floors?.Length ?? 0);
            for (int i = 0; i < definitions.Length; i++)
                count = Mathf.Max(count, definitions[i].floor_index + 1);
            floors = new List<RoomNavCell>[count];
            for (int i = 0; i < count; i++) floors[i] = new List<RoomNavCell>();
            var doors = new Dictionary<string, List<DoorPortal>>(StringComparer.Ordinal);
            foreach (var definition in definitions)
            {
                if (definition.bounds == null || string.IsNullOrEmpty(definition.room_id)) continue;
                var cell = new RoomNavCell
                {
                    Id = definition.room_id,
                    Type = definition.room_type,
                    Name = $"{definition.floor_index + 1}F · {definition.display_name ?? definition.room_id}",
                    Floor = definition.floor_index,
                    Bounds = new Box(definition.bounds),
                    Inner = new Box(definition.inner_bounds ?? definition.bounds, -.07f),
                    BathPartitions = BuildBathPartitions(definition),
                    Furniture = BuildFurniture(definition, routeGraph?.IsV2 == true || manifest.IsMultiFloorLayout),
                    IsLiftLobby = definition.room_id.EndsWith("elevator_lobby", StringComparison.Ordinal)
                };
                rooms.Add(cell.Id, cell);
                floors[cell.Floor].Add(cell);
                doors.Add(cell.Id, new List<DoorPortal>());
            }

            var shaftList = new List<Box>();
            foreach (var cab in manifest.elevators ?? Array.Empty<ElevatorSpecDto>())
                if (cab.shaft_bounds != null) shaftList.Add(new Box(cab.shaft_bounds, .08f));
            shafts = shaftList.ToArray();

            foreach (var definition in definitions)
            {
                if (definition.room_id == null || !rooms.TryGetValue(definition.room_id, out var from)) continue;
                foreach (var door in definition.doors ?? Array.Empty<DoorAnchorDto>())
                {
                    if (door.pos == null || door.connects_to == null || !rooms.TryGetValue(door.connects_to, out var to) || to.Floor != from.Floor)
                        continue;
                    var center = FloorRouteGraph.XZ(door.pos);
                    bool acrossX = Mathf.Min(Mathf.Abs(center.x - from.Bounds.Left), Mathf.Abs(center.x - from.Bounds.Right)) <
                        Mathf.Min(Mathf.Abs(center.y - from.Bounds.South), Mathf.Abs(center.y - from.Bounds.North));
                    AddPortal(doors[from.Id], new DoorPortal(to.Id, center, acrossX, (float)door.width_m));
                    AddPortal(doors[to.Id], new DoorPortal(from.Id, center, acrossX, (float)door.width_m));
                }
            }

            var exterior = new List<DoorPortal>(4);
            if (waterfront)
            {
                AddExterior(doors, exterior, "lobby_vestibule", new Vector2(-14.8f, -25f), false, 5.6f);
                if (rooms.TryGetValue("lobby_vestibule", out var lobby) && lobby.Bounds.Left <= 0f && lobby.Bounds.Right >= 0f)
                    AddExterior(doors, exterior, "lobby_vestibule", new Vector2(0f, lobby.Bounds.South), false, 5.6f);
                AddExterior(doors, exterior, "living_room", new Vector2(0f, -6.2f), false, 6.4f);
                string westVestibule = rooms.ContainsKey("garden_vestibule") ? "garden_vestibule" : "west_vestibule";
                AddExterior(doors, exterior, westVestibule, new Vector2(-21.2f, 19.1f), true, 2.4f);
            }
            exteriorDoors = exterior.ToArray();
            foreach (var cell in rooms.Values) cell.Doors = doors[cell.Id].ToArray();
        }

        private static void AddPortal(List<DoorPortal> portals, DoorPortal portal)
        {
            foreach (var existing in portals)
                if (existing.OtherRoom == portal.OtherRoom && (existing.Center - portal.Center).sqrMagnitude < .0001f) return;
            portals.Add(portal);
        }

        private void AddExterior(Dictionary<string, List<DoorPortal>> doors, List<DoorPortal> exterior,
            string roomId, Vector2 center, bool acrossX, float width)
        {
            if (!rooms.TryGetValue(roomId, out var cell) || !cell.Bounds.Contains(center)) return;
            doors[roomId].Add(new DoorPortal(Courtyard, center, acrossX, width));
            exterior.Add(new DoorPortal(roomId, center, acrossX, width));
        }

        private static Box[] BuildBathPartitions(RoomDefinitionDto room)
        {
            var bath = room.ensuite_bath_bounds;
            if (bath == null) return Array.Empty<Box>();
            var b = new Box(bath);
            bool corridorWest = Mathf.Abs(b.Left - (float)room.bounds.x_min) < .05f;
            float partitionX = corridorWest ? b.Right : b.Left;
            float showerX = corridorWest ? b.Left + .84f : b.Right - .84f;
            float doorZ = b.South + .58f;
            const float clearance = .105f;
            return new[]
            {
                new Box(b.Left - .055f, b.Right + .055f, b.South - clearance, b.South + clearance),
                new Box(partitionX - clearance, partitionX + clearance, b.South, doorZ - .36f),
                new Box(partitionX - clearance, partitionX + clearance, doorZ + .36f, b.North),
                new Box(showerX - .058f, showerX + .058f, b.South, b.South + .64f)
            };
        }

        private static FurnitureBox[] BuildFurniture(RoomDefinitionDto room, bool graphFootprints)
        {
            var result = new List<FurnitureBox>();
            foreach (var anchor in room.anchors ?? Array.Empty<FurnitureAnchorDto>())
            {
                if (anchor.pos == null || anchor.pos.Length < 2) continue;
                var (width, depth, padding) = anchor.asset_key switch
                {
                    "furniture_lounge_sofa" => (2.14f, .86f, .115f),
                    "furniture_dining_table" => (1.24f, 1.24f, .115f),
                    "furniture_coffee_table" => (1.04f, 1.04f, .115f),
                    "furniture_mahjong_table" => (.94f, .94f, .115f),
                    "furniture_therapy_bed" => (1.2f, 2.02f, .115f),
                    "furniture_rehab_bars" => (2.82f, .98f, .115f),
                    "furniture_kitchen_island" => (2.42f, 1.02f, .115f),
                    "furniture_kitchen_stove" => (2.22f, .8f, .115f),
                    "furniture_commercial_fridge" => (1.22f, .74f, .115f),
                    "furniture_wellness_chair" => (.8f, 1.18f, .115f),
                    "furniture_craft_table" => (2.62f, 1.08f, .115f),
                    "furniture_bookshelf_tv" => (2.2f, .44f, .115f),
                    "furniture_nursing_bed" => (1.02f, 2.06f, .08f),
                    "furniture_nightstand" => (.48f, .44f, .055f),
                    "furniture_ensuite_vanity" => (.78f, .46f, .04f),
                    "furniture_ensuite_toilet" => (.54f, .68f, .035f),
                    "furniture_ensuite_shower_stool" => (.48f, .38f, .035f),
                    "furniture_armchair" => (.68f, .70f, .075f),
                    "furniture_dining_chair" => (.50f, .50f, .045f),
                    "furniture_sideboard" => (1.24f, .44f, .065f),
                    "furniture_nurse_desk" => (4.40f, 2.5f, .09f),
                    "furniture_assisted_tub" => (1.76f, .94f, .08f),
                    "furniture_kitchen_counter_pass" => (2.8f, .76f, .075f),
                    "furniture_conservatory_potting_table" => (1.60f, .72f, .08f),
                    "furniture_garden_bench" => (1.44f, .54f, .06f),
                    "prop_nursing_cart" => (.78f, .48f, .075f),
                    "prop_med_cart" => (.76f, .50f, .075f),
                    "prop_walker" => (.54f, .46f, .045f),
                    "prop_wheelchair" => (.64f, .86f, .045f),
                    _ => (0f, 0f, 0f)
                };
                if (width > 0f)
                    result.Add(new FurnitureBox(anchor, width, depth, graphFootprints ? padding : .045f,
                        anchor.asset_key == "furniture_dining_table"));
            }
            return result.ToArray();
        }

        private static Box Car(float x, float z) => Footprint(x, z, 1.05f, 2.35f);
        private static Box Footprint(float x, float z, float halfWidth, float halfDepth) =>
            new Box(x - halfWidth, x + halfWidth, z - halfDepth, z + halfDepth);
        private static bool OnBridge(Vector2 p) =>
            (p.y >= 36.5f && p.y <= 53.5f && p.x >= .38f && p.x <= 2.62f) ||
            (p.x >= -.4f && p.x <= 3.4f && ((p.y >= 36.5f && p.y <= 37.8f) || (p.y >= 52.2f && p.y <= 53.5f)));

        private static bool InPond(Vector2 p)
        {
            if (p.x < -16f || p.x > 20f || p.y < 36.9f || p.y > 53.3f) return false;
            bool inside = false;
            for (int i = 0, j = Pond.Length - 1; i < Pond.Length; j = i++)
            {
                Vector2 a = Pond[j], b = Pond[i];
                if (DistanceToSegmentSquared(p, a, b) <= .29f * .29f) return true;
                if ((a.y > p.y) != (b.y > p.y) && p.x < a.x + (p.y - a.y) * (b.x - a.x) / (b.y - a.y))
                    inside = !inside;
            }
            return inside;
        }

        private static float DistanceToSegmentSquared(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 segment = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, segment) / segment.sqrMagnitude);
            return (p - (a + segment * t)).sqrMagnitude;
        }

        private bool ExteriorClear(Vector2 p)
        {
            if (!waterfront) return hasLegacyCourtyard && legacyCourtyard.Contains(p);
            if (!Estate.Contains(p) || (Shell.Contains(p) && !OpenCourtyard.Contains(p)) ||
                (!OnBridge(p) && InPond(p))) return false;
            float islandX = p.x / 11f;
            float islandZ = (p.y + 45.75f) / 8.7f;
            if (islandX * islandX + islandZ * islandZ <= 1f) return false;
            for (int i = 0; i < ParkObstacles.Length; i++)
                if (ParkObstacles[i].Contains(p)) return false;
            return true;
        }

        private bool RoomClear(RoomNavCell cell, Vector2 p)
        {
            for (int i = 0; i < cell.BathPartitions.Length; i++)
                if (cell.BathPartitions[i].Contains(p)) return false;
            for (int i = 0; i < cell.Furniture.Length; i++)
                if (cell.Furniture[i].Contains(p)) return false;
            if (cell.IsLiftLobby)
                for (int i = 0; i < shafts.Length; i++)
                    if (shafts[i].Contains(p)) return false;
            return true;
        }

        private bool WalkableInRoom(RoomNavCell cell, Vector2 p)
        {
            if (cell.Inner.Contains(p)) return RoomClear(cell, p);
            for (int i = 0; i < cell.Doors.Length; i++)
                if (cell.Doors[i].Contains(p)) return RoomClear(cell, p);
            return false;
        }

        public string Locate(int floorIndex, Vector2 p, string preferredRoomId = null)
        {
            if (floorIndex < 0 || floorIndex >= floors.Length) return null;
            if (preferredRoomId != null && rooms.TryGetValue(preferredRoomId, out var preferred) &&
                preferred.Floor == floorIndex && preferred.Inner.Contains(p)) return preferred.Id;
            var cells = floors[floorIndex];
            for (int i = 0; i < cells.Count; i++)
                if (cells[i].Inner.Contains(p)) return cells[i].Id;
            if (floorIndex == 0 && ExteriorClear(p)) return Courtyard;
            if (preferredRoomId != null && rooms.TryGetValue(preferredRoomId, out preferred) &&
                preferred.Floor == floorIndex && WalkableInRoom(preferred, p)) return preferred.Id;
            if (floorIndex == 0)
                for (int i = 0; i < exteriorDoors.Length; i++)
                    if (exteriorDoors[i].Contains(p)) return preferredRoomId == Courtyard ? Courtyard : exteriorDoors[i].OtherRoom;
            for (int i = 0; i < cells.Count; i++)
                if (WalkableInRoom(cells[i], p)) return cells[i].Id;
            return null;
        }

        private DoorPortal[] GetDoors(string room)
        {
            if (room == Courtyard) return exteriorDoors;
            return room != null && rooms.TryGetValue(room, out var cell) ? cell.Doors : Array.Empty<DoorPortal>();
        }

        private bool TryAdvance(int floor, Vector2 start, Vector2 delta, string initialRoom, out string room)
        {
            room = initialRoom;
            int count = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / .075f));
            Vector2 previous = start;
            for (int i = 1; i <= count; i++)
            {
                Vector2 p = start + delta * (i / (float)count);
                string next = Locate(floor, p, room);
                if (next == null) return false;
                if (next != room)
                {
                    if (room != null)
                    {
                        bool linked = false;
                        var portals = GetDoors(room);
                        for (int j = 0; j < portals.Length; j++)
                        {
                            var portal = portals[j];
                            if (portal.OtherRoom != next || !portal.Contains(previous) || !portal.Contains(p)) continue;
                            linked = true;
                            break;
                        }
                        if (!linked) return false;
                    }
                    room = next;
                }

                if (room == Courtyard)
                {
                    if (ExteriorClear(p)) { previous = p; continue; }
                    bool inDoor = false;
                    for (int j = 0; j < exteriorDoors.Length; j++)
                    {
                        var portal = exteriorDoors[j];
                        if (!portal.Contains(p) || !RoomClear(rooms[portal.OtherRoom], p)) continue;
                        inDoor = true;
                        break;
                    }
                    if (!inDoor) return false;
                }
                else if (!WalkableInRoom(rooms[room], p)) return false;
                previous = p;
            }
            return true;
        }

        public bool TryMove(int floorIndex, ref Vector2 position, ref string roomId, Vector2 delta)
        {
            if (delta.sqrMagnitude < .00000001f) return false;
            if (TrySlide(floorIndex, ref position, ref roomId, delta)) return true;

            var doors = GetDoors(roomId);
            for (int i = 0; i < doors.Length; i++)
            {
                var door = doors[i];
                Vector2 toDoor = door.Center - position;
                if (toDoor.sqrMagnitude > .85f * .85f || Vector2.Dot(delta, toDoor) <= 0f) continue;
                Vector2 correction = door.AcrossX ? new Vector2(0, toDoor.y) : new Vector2(toDoor.x, 0);
                Vector2 centered = Vector2.ClampMagnitude(delta + Vector2.ClampMagnitude(correction, delta.magnitude * .65f), delta.magnitude);
                if (TrySlide(floorIndex, ref position, ref roomId, centered)) return true;
            }

            Vector2 x = new Vector2(delta.x, 0), z = new Vector2(0, delta.y);
            bool xFirst = Mathf.Abs(delta.x) >= Mathf.Abs(delta.y);
            if (TrySlide(floorIndex, ref position, ref roomId, xFirst ? x : z) ||
                TrySlide(floorIndex, ref position, ref roomId, xFirst ? z : x)) return true;
            for (int i = 0; i < SlideAngles.Length; i++)
            {
                float angle = SlideAngles[i] * Mathf.Deg2Rad;
                float sine = Mathf.Sin(angle), cosine = Mathf.Cos(angle);
                var slide = new Vector2(cosine * delta.x - sine * delta.y, sine * delta.x + cosine * delta.y);
                if (TrySlide(floorIndex, ref position, ref roomId, slide * cosine)) return true;
            }
            return TrySlide(floorIndex, ref position, ref roomId, delta * .5f);
        }

        private bool TrySlide(int floor, ref Vector2 p, ref string room, Vector2 delta)
        {
            if (delta.sqrMagnitude < .00000001f || !TryAdvance(floor, p, delta, room, out var next)) return false;
            p += delta;
            room = next;
            return true;
        }

        private sealed class PathNode
        {
            public Vector2 Point;
            public string Room;
            public PathNode Parent;
            public int Cost;
            public bool Settled;
        }

        // Route planning is only called by an explicit elevator request. Movement consumes
        // the resulting waypoints without touching the search collections.
        internal bool TryBuildLiftPath(int floor, string startRoom, Vector2 start, string goalRoom, Vector2 goal, List<Vector2> path)
        {
            if (startRoom == null) return false;
            if (startRoom != Courtyard && routeGraph != null &&
                routeGraph.TryBuildSameFloorPath(floor, startRoom, start, goalRoom, goal, path))
            {
                var position = start;
                string room = startRoom;
                bool valid = true;
                for (int i = 0; i < path.Count; i++)
                {
                    if (!TryAdvance(floor, position, path[i] - position, room, out room))
                    {
                        valid = false;
                        break;
                    }
                    position = path[i];
                }
                if (valid) return true;
            }
            path.Clear();

            const float grid = .26f;
            const float heuristicWeight = 1.65f * 10f / grid;
            var startNode = new PathNode { Point = start, Room = startRoom };
            var cells = new Dictionary<Vector2Int, PathNode> { [Vector2Int.zero] = startNode };
            var queued = new SortedSet<(float Score, int Order, PathNode Node)>(
                Comparer<(float Score, int Order, PathNode Node)>.Create((a, b) =>
                    a.Score == b.Score ? a.Order.CompareTo(b.Order) : a.Score.CompareTo(b.Score)));
            int order = 0;
            queued.Add((Vector2.Distance(start, goal) * heuristicWeight, order++, startNode));
            while (queued.Count > 0)
            {
                var item = queued.Min;
                queued.Remove(item);
                PathNode node = item.Node;
                var offset = node.Point - start;
                var key = new Vector2Int(Mathf.RoundToInt(offset.x / grid), Mathf.RoundToInt(offset.y / grid));
                if (cells[key] != node) continue;
                node.Settled = true;
                if ((node.Point - goal).sqrMagnitude < 3f &&
                    TryAdvance(floor, node.Point, goal - node.Point, node.Room, out var arrival) && arrival == goalRoom)
                {
                    path.Add(goal);
                    for (var cursor = node; cursor.Parent != null; cursor = cursor.Parent) path.Add(cursor.Point);
                    path.Reverse();
                    return true;
                }

                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    if (x == 0 && z == 0) continue;
                    var nextKey = key + new Vector2Int(x, z);
                    var next = start + new Vector2(nextKey.x * grid, nextKey.y * grid);
                    Vector2 delta = next - node.Point;
                    int cost = node.Cost + (x == 0 || z == 0 ? 10 : 14);
                    if (cells.TryGetValue(nextKey, out var visited) && (visited.Settled || visited.Cost <= cost)) continue;
                    if (!TryAdvance(floor, node.Point, delta, node.Room, out var nextRoom)) continue;
                    var candidate = new PathNode { Parent = node, Point = next, Room = nextRoom, Cost = cost };
                    cells[nextKey] = candidate;
                    queued.Add((cost + Vector2.Distance(next, goal) * heuristicWeight, order++, candidate));
                }
            }
            return false;
        }

        internal bool IsClearStep(int floor, Vector2 start, Vector2 end, string room) =>
            TryAdvance(floor, start, end - start, room, out _);

        internal bool UseFirstPersonOnly(string room, Vector2 position)
        {
            if (room != null && rooms.TryGetValue(room, out var cell) && cell.Type == "resident_single") return true;
            var doors = GetDoors(room);
            for (int i = 0; i < doors.Length; i++)
                if (doors[i].Contains(position)) return true;
            return false;
        }

        private static Vector2[] BuildSearchDirections()
        {
            var directions = new Vector2[32];
            for (int i = 0; i < directions.Length; i++)
            {
                float angle = i * (2f * Mathf.PI / directions.Length);
                directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            return directions;
        }

        private bool ValidDrop(int floor, Vector2 p, string preferred)
        {
            if (preferred == Courtyard) return floor == 0 && ExteriorClear(p);
            if (preferred != null && rooms.TryGetValue(preferred, out var room))
                return room.Floor == floor && room.Inner.Contains(p) && RoomClear(room, p);
            var id = Locate(floor, p);
            return id == Courtyard || (id != null && WalkableInRoom(rooms[id], p));
        }

        public Vector2 ResolveNearestWalkablePoint(int floorIndex, Vector2 point, string preferredRoomId = null)
        {
            if (ValidDrop(floorIndex, point, preferredRoomId)) return point;
            if (floorIndex == 0 && waterfront && (preferredRoomId == Courtyard || preferredRoomId == null && !Estate.Contains(point)))
            {
                point = Estate.Clamp(point);
                if (ValidDrop(floorIndex, point, preferredRoomId)) return point;
            }
            else if (preferredRoomId != null && rooms.TryGetValue(preferredRoomId, out var room))
            {
                point = room.Inner.Clamp(point);
                if (ValidDrop(floorIndex, point, preferredRoomId)) return point;
            }
            float limit = preferredRoomId == Courtyard ? 40f : 14f;
            for (float radius = .12f; radius <= limit; radius += radius < 2.4f ? .12f : radius < 10f ? .28f : .6f)
                for (int i = 0; i < SearchDirections.Length; i++)
                {
                    Vector2 p = point + SearchDirections[i] * radius;
                    if (ValidDrop(floorIndex, p, preferredRoomId)) return p;
                }
            if (preferredRoomId == null && floorIndex >= 0 && floorIndex < floors.Length)
            {
                float bestDistance = float.PositiveInfinity;
                var cells = floors[floorIndex];
                Vector2 nearest = point;
                for (int i = 0; i < cells.Count; i++)
                {
                    Vector2 candidate = cells[i].Inner.Clamp(point);
                    if (!RoomClear(cells[i], candidate))
                    {
                        candidate = ResolveNearestWalkablePoint(floorIndex, cells[i].Inner.Center, cells[i].Id);
                        if (!ValidDrop(floorIndex, candidate, cells[i].Id)) continue;
                    }
                    float distance = (candidate - point).sqrMagnitude;
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    nearest = candidate;
                }
                return nearest;
            }
            return point;
        }

        public float SampleSurfaceElevation(int floorIndex, float floorBaseY, Vector2 pos, Vector2 forwardXZ, out float slopePitchDeg)
        {
            slopePitchDeg = 0;
            if (floorIndex != 0 || !waterfront) return floorBaseY;
            Vector2 span = forwardXZ.normalized * .45f;
            float derivative = (SurfaceOffset(pos + span) - SurfaceOffset(pos - span)) / .90f;
            slopePitchDeg = -Mathf.Atan(derivative) * Mathf.Rad2Deg;
            return floorBaseY + SurfaceOffset(pos);
        }

        private static bool InTeaPergola(Vector2 p) =>
            Mathf.Abs(p.y - 49f) <= 2.7f && (Mathf.Abs(p.x + 28f) <= 3.8f || Mathf.Abs(p.x - 31f) <= 3.8f);

        private static float SurfaceOffset(Vector2 p)
        {
            float z = p.y;
            if (p.x >= -.4f && p.x <= 3.4f && z >= 35.8f && z <= 54.2f)
            {
                if (z < 37.5f) return Mathf.SmoothStep(0f, .21f, (z - 35.8f) / 1.7f);
                if (z > 52.5f) return Mathf.SmoothStep(.21f, 0f, (z - 52.5f) / 1.7f);
                float t = (z - 45f) / 7.5f;
                return .21f + .78f * (1f - t * t);
            }
            if (Mathf.Abs(p.x) <= 50.4f && z >= 61.4f && z <= 67.5f)
                return Mathf.SmoothStep(0f, .09f, (z - 61.4f) / 1.2f);
            return InTeaPergola(p) ? .04f : 0f;
        }

        public string ResolveZoneDisplayNameZh(int floorIndex, string roomId, Vector2 p)
        {
            if (!waterfront && floorIndex == 0 && (roomId == Courtyard || roomId == null)) return "1F · 中心疗愈中庭";
            if (roomId != null && rooms.TryGetValue(roomId, out var room)) return room.Name;
            return DescribeZoneStatic(floorIndex, roomId, p);
        }

        public static string DescribeZoneStatic(int floorIndex, string roomId, Vector2 p)
        {
            if (roomId != null && latest != null && latest.rooms.TryGetValue(roomId, out var room)) return room.Name;
            if (floorIndex != 0) return FloorNames[Mathf.Clamp(floorIndex, 0, FloorNames.Length - 1)];
            if (Mathf.Abs(p.x) <= 50.4f && p.y >= 61.4f) return "1F · 运河亲水观城栈道";
            if (p.x >= -.4f && p.x <= 3.4f && p.y >= 35.8f && p.y <= 54.2f) return "1F · 北侧荷池木拱桥";
            if (InTeaPergola(p)) return p.x < 0 ? "1F · 荷畔西侧茶亭" : "1F · 荷畔东侧茶亭";
            if ((p - new Vector2(62f, 8f)).sqrMagnitude <= 12f * 12f) return "1F · 东侧银杏太极坪";
            if ((p - new Vector2(64f, -20f)).sqrMagnitude <= 6f * 6f) return "1F · 东侧松风弈棋亭";
            if ((p - new Vector2(-62f, 48f)).sqrMagnitude <= 12f * 12f) return "1F · 西北竹林静思亭";
            if (p.x >= -76f && p.x <= -46f && p.y >= 2f && p.y <= 32f) return "1F · 西侧园艺疗愈花苑";
            if (OpenCourtyard.Contains(p)) return "1F · 中心疗愈中庭";
            for (int i = 1; i < Track.Length; i++)
                if (DistanceToSegmentSquared(p, Track[i - 1], Track[i]) <= 1.6f * 1.6f) return "1F · 280m 康养环形健步道";
            if (p.y < -25f) return "1F · 南侧迎宾落客花园";
            return p.y >= 27f ? "1F · 北侧荷畔疗愈花园" : "1F · 青禾康养花园";
        }
    }
}
