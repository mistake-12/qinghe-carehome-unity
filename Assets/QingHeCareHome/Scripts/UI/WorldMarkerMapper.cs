using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using QingHeCareHome.World;
using UnityEngine;
using CorePose = QingHeCareHome.Core.Pose;

namespace QingHeCareHome.UI
{
    /// <summary>
    /// V2.1 View-Mode-Aware & Floor-Filtered World Marker Mapper:
    /// - FullBuilding: ONLY exterior open-air landmarks (疗愈庭院 / 4F 阳光花房 / 前庭广场), 0 interior X-ray bleed.
    /// - SoloFloor & StackedCutaway: strictly active floor only, showcasing V2.1 enlarged public halls
    ///   (厨房 / 大餐厅 / 庭院大客厅 / 护士站 / 2F 康复疗养室 / 3F 大型活动室 / 4F 阳光花房) in wide plan view
    ///   and compact bedroom tags + live character speech pills at Mid/Close zoom.
    /// - ExplodedDeck: 4 crisp architectural deck tags gliding live with each floor slab + active deck highlights.
    /// </summary>
    public static class WorldMarkerMapper
    {
        public const int AllFloorsIndex = -1;
        public const int GroundFixedFloorIndex = -1;

        private static readonly string[] ExplodedDeckTitles =
        {
            "1F ±0.0m · 厨餐大堂与庭院",
            "2F +3.2m · 南向康复疗养厅",
            "3F +6.4m · 南向大型活动厅",
            "4F +9.6m · 阳光花房与天台"
        };

        public static void BuildWorldMarkers(
            RoomManifestDto manifest,
            SimulationFrameDto frame,
            string hoveredRoomId,
            int activeFloorIndex,
            List<WorldMarkerData> output,
            string selectedAgentId = null,
            Func<int, float> floorYResolver = null,
            Func<string, Transform> agentTransformResolver = null,
            HudFloorViewMode viewMode = HudFloorViewMode.FullBuilding,
            int selectedFloorIndex = 0,
            HudCameraPreset cameraPreset = HudCameraPreset.OverviewPanorama)
        {
            output.Clear();

            // Resolve mode cleanly when callers use legacy activeFloorIndex=-1 convention
            bool isFullBuilding = viewMode == HudFloorViewMode.FullBuilding || activeFloorIndex < 0;
            if (viewMode == HudFloorViewMode.ExplodedDeck)
            {
                isFullBuilding = false;
            }

            int targetFloor = activeFloorIndex >= 0 ? activeFloorIndex : Math.Max(0, selectedFloorIndex);

            // 1. ExplodedDeck Mode: 4 crisp deck labels riding each animated floor slab + active deck hero highlights
            if (viewMode == HudFloorViewMode.ExplodedDeck)
            {
                BuildExplodedDeckMarkers(manifest, hoveredRoomId, targetFloor, output, floorYResolver);
                return;
            }

            bool hasCourtyardAnchor = false;
            bool hasFrontPlazaAnchor = false;

            if (manifest != null && manifest.rooms != null)
            {
                for (int i = 0; i < manifest.rooms.Length; i++)
                {
                    RoomDefinitionDto room = manifest.rooms[i];
                    if (room == null || IsHiddenStructuralType(room.room_type))
                    {
                        continue;
                    }

                    bool isHovered = string.Equals(room.room_id, hoveredRoomId, StringComparison.OrdinalIgnoreCase);
                    bool isHeroLandmark = IsHeroZoneAnchor(room, out int landmarkPriority, out string cleanZoneTitle);
                    if (ContainsCI(room.room_type, "courtyard") || ContainsCI(room.room_type, "garden")
                        || ContainsCI(room.room_id, "courtyard") || ContainsCI(room.room_id, "garden"))
                    {
                        hasCourtyardAnchor = true;
                    }

                    if (ContainsCI(room.room_type, "plaza") || ContainsCI(room.room_id, "plaza"))
                    {
                        hasFrontPlazaAnchor = true;
                    }

                    if (isFullBuilding)
                    {
                        // FullBuilding exterior panorama: ONLY open-air / roof-visible landmarks
                        if (!isHovered && !IsExteriorVisibleLandmark(room))
                        {
                            continue;
                        }
                    }
                    else
                    {
                        // Strict single-floor filter for SoloFloor & StackedCutaway: NEVER bleed hidden floors!
                        if (room.floor_index != targetFloor)
                        {
                            continue;
                        }
                    }

                    float floorY = ResolveFloorY(manifest, room.floor_index, floorYResolver);
                    Vector3 anchor = ResolvePlaquePosition(room, floorY);

                    WorldMarkerKind kind = isHeroLandmark
                        ? WorldMarkerKind.ZoneAnchor
                        : WorldMarkerKind.RoomPlaque;

                    string title = isHeroLandmark
                        ? cleanZoneTitle
                        : FormatCompactRoomLabel(room);

                    output.Add(new WorldMarkerData
                    {
                        Key = (isHeroLandmark ? "zone_" : "plaque_") + room.room_id,
                        Kind = kind,
                        WorldPosition = anchor,
                        FloorIndex = room.floor_index,
                        Title = title,
                        IsHighlighted = isHovered,
                        IsPriority = isHeroLandmark,
                        Priority = isHeroLandmark ? landmarkPriority : 36
                    });
                }
            }

            // Synthesize open-air Healing Garden anchor (skip when framed tightly on 4F Conservatory rooftop so it never bleeds through glass)
            bool suppressOccludedCourtyard = isFullBuilding && cameraPreset == HudCameraPreset.ConservatorySkyGarden;
            if (!hasCourtyardAnchor && !suppressOccludedCourtyard && IsMultiFloorCourtyardManifest(manifest))
            {
                float groundY = ResolveFloorY(manifest, 0, floorYResolver);
                Vector3 courtyardPos = ResolveCourtyardAnchorPosition(manifest, groundY);
                output.Add(new WorldMarkerData
                {
                    Key = "zone_healing_garden",
                    Kind = WorldMarkerKind.ZoneAnchor,
                    WorldPosition = courtyardPos,
                    FloorIndex = GroundFixedFloorIndex,
                    Title = "疗愈庭院",
                    IsHighlighted = false,
                    IsPriority = true,
                    Priority = 69
                });
            }

            // Synthesize V3.6 2.8-Hectare (184x152m) Expanded Sanctuary Park & Arrival Landmarks:
            // - South Ceremonial Arrival Loop & Eco-Parking (SouthSideOnly so it never bleeds through South roof from North)
            // - North Waterfront Lotus Park (NorthSideOnly so it frames cleanly over the North garden without roof overlap)
            // - East Rehab Tai-Chi Lawn & West Horticultural Therapy Garden (clear of building footprint on both sides)
            bool showExteriorCampusAnchors = isFullBuilding || viewMode == HudFloorViewMode.SoloFloor || targetFloor == 0;
            if (!hasFrontPlazaAnchor && showExteriorCampusAnchors && HasExteriorCampusAsset(manifest))
            {
                float groundY = ResolveFloorY(manifest, 0, floorYResolver);

                output.Add(new WorldMarkerData
                {
                    Key = "zone_south_arrival_park",
                    Kind = WorldMarkerKind.ZoneAnchor,
                    WorldPosition = new Vector3(0.0f, groundY + 0.8f, -50.0f),
                    FloorIndex = GroundFixedFloorIndex,
                    Title = "礼仪落客环岛 · 林荫停车区",
                    IsHighlighted = false,
                    IsPriority = true,
                    CameraSide = WorldMarkerCameraSide.SouthSideOnly,
                    Priority = 65
                });

                output.Add(new WorldMarkerData
                {
                    Key = "zone_north_lotus_park",
                    Kind = WorldMarkerKind.ZoneAnchor,
                    WorldPosition = new Vector3(2.0f, groundY + 0.8f, 48.0f),
                    FloorIndex = GroundFixedFloorIndex,
                    Title = "北侧滨水荷池公园",
                    IsHighlighted = false,
                    IsPriority = true,
                    CameraSide = WorldMarkerCameraSide.NorthSideOnly,
                    Priority = 66
                });

                output.Add(new WorldMarkerData
                {
                    Key = "zone_east_rehab_park",
                    Kind = WorldMarkerKind.ZoneAnchor,
                    WorldPosition = new Vector3(62.0f, groundY + 0.8f, 8.0f),
                    FloorIndex = GroundFixedFloorIndex,
                    Title = "东翼阳光太极坪 · 健步环道",
                    IsHighlighted = false,
                    IsPriority = true,
                    CameraSide = WorldMarkerCameraSide.Any,
                    Priority = 64
                });

                output.Add(new WorldMarkerData
                {
                    Key = "zone_west_horticulture_park",
                    Kind = WorldMarkerKind.ZoneAnchor,
                    WorldPosition = new Vector3(-62.0f, groundY + 0.8f, 16.0f),
                    FloorIndex = GroundFixedFloorIndex,
                    Title = "西翼适老园艺疗愈园",
                    IsHighlighted = false,
                    IsPriority = true,
                    CameraSide = WorldMarkerCameraSide.Any,
                    Priority = 63
                });
            }

            // In FullBuilding exterior panorama, strictly suppress ALL interior room/agent micro-badges
            if (frame == null || isFullBuilding)
            {
                return;
            }

            // Room-level alert/round micro-badges (strictly filtered to active floor)
            if (frame.rooms != null && manifest != null && manifest.rooms != null)
            {
                for (int i = 0; i < frame.rooms.Length; i++)
                {
                    RoomStateDto rs = frame.rooms[i];
                    if (rs == null || rs.floor_index != targetFloor) continue;

                    bool isBell = rs.call_bell || rs.door_light == DoorLight.call_bell || rs.door_light == DoorLight.critical_bell;
                    bool isRound = !isBell && rs.door_light == DoorLight.proactive_round;
                    if (!isBell && !isRound) continue;

                    float floorY = ResolveFloorY(manifest, rs.floor_index, floorYResolver);
                    Vector3 center = FindRoomCenter(manifest, rs.room_id, floorY + 1.95f);
                    output.Add(new WorldMarkerData
                    {
                        Key = "room_fx_" + rs.room_id,
                        Kind = isBell ? WorldMarkerKind.CallBell : WorldMarkerKind.ProactiveRound,
                        WorldPosition = center,
                        FloorIndex = rs.floor_index,
                        Title = FormatLocalizedRoomCode(manifest, rs.room_id),
                        Severity = isBell ? Severity.alert : Severity.warm,
                        Priority = isBell ? 92 : 48
                    });
                }
            }

            // Agent overhead compact speech pills & RTC emotion alerts (active floor only)
            if (frame.agents != null)
            {
                for (int i = 0; i < frame.agents.Length; i++)
                {
                    AgentStateDto ag = frame.agents[i];
                    if (ag == null || ag.world_pos == null || ag.world_pos.Length < 2) continue;
                    if (ag.floor_index != targetFloor) continue;

                    bool isSelected = !string.IsNullOrEmpty(selectedAgentId)
                        && string.Equals(ag.agent_id, selectedAgentId, StringComparison.OrdinalIgnoreCase);

                    float floorY = ResolveFloorY(manifest, ag.floor_index, floorYResolver);
                    Vector3 headPos = ResolveAgentHeadPosition(ag, floorY);
                    Transform agentTf = agentTransformResolver != null ? agentTransformResolver(ag.agent_id) : null;
                    string cleanSpeakerName = HudDtoMapper.FormatAgentDisplayName(ag.name ?? ag.agent_id, ag.role);

                    if (ag.bubble_channel == BubbleChannel.rtc_alert || ag.pose == CorePose.agitated)
                    {
                        output.Add(new WorldMarkerData
                        {
                            Key = "rtc_" + ag.agent_id,
                            Kind = WorldMarkerKind.RtcAlert,
                            WorldPosition = headPos,
                            FollowTransform = agentTf,
                            FollowHeightOffset = 1.90f,
                            FloorIndex = ag.floor_index,
                            Title = cleanSpeakerName,
                            Severity = Severity.alert,
                            IsSelectedAgent = isSelected,
                            Priority = 95
                        });
                    }
                    else if (!string.IsNullOrWhiteSpace(ag.bubble_text) && ag.bubble_channel != BubbleChannel.none)
                    {
                        output.Add(new WorldMarkerData
                        {
                            Key = "bubble_" + ag.agent_id,
                            Kind = WorldMarkerKind.DialogueBubble,
                            WorldPosition = headPos,
                            FollowTransform = agentTf,
                            FollowHeightOffset = 1.90f,
                            FloorIndex = ag.floor_index,
                            Title = cleanSpeakerName,
                            Body = ag.bubble_text,
                            Severity = ag.bubble_severity ?? Severity.info,
                            IsSelectedAgent = isSelected,
                            Priority = isSelected ? 110 : 72
                        });
                    }
                }
            }
        }

        private static void BuildExplodedDeckMarkers(
            RoomManifestDto manifest,
            string hoveredRoomId,
            int selectedFloorIndex,
            List<WorldMarkerData> output,
            Func<int, float> floorYResolver)
        {
            int floorCount = manifest?.floors != null && manifest.floors.Length > 0
                ? Math.Min(4, manifest.floors.Length)
                : 4;

            float xLeft = -22.0f;
            float zSouth = -14.0f;
            if (manifest?.architecture?.footprint_bounds != null)
            {
                RoomBoundsDto b = manifest.architecture.footprint_bounds;
                xLeft = (float)b.x_min + 2.4f;
                zSouth = (float)b.z_min - 0.5f;
            }

            // 4 crisp deck labels anchored on the south-west front lip of each floating deck
            for (int f = 0; f < floorCount; f++)
            {
                float logicalY = ResolveFloorY(manifest, f, floorYResolver);
                string title = f < ExplodedDeckTitles.Length ? ExplodedDeckTitles[f] : $"{f + 1}F";
                bool isFocused = f == selectedFloorIndex;

                output.Add(new WorldMarkerData
                {
                    Key = $"deck_label_{f}",
                    Kind = WorldMarkerKind.ZoneAnchor,
                    WorldPosition = new Vector3(xLeft, logicalY + 1.65f, zSouth),
                    FloorIndex = f,
                    Title = title,
                    IsHighlighted = isFocused,
                    IsPriority = true,
                    IsDeckLabel = true,
                    Priority = isFocused ? 88 : 78
                });
            }

            // Add up to 2 key highlights on the currently pulled-out deck (plus hovered room)
            if (manifest?.rooms != null)
            {
                for (int i = 0; i < manifest.rooms.Length; i++)
                {
                    RoomDefinitionDto room = manifest.rooms[i];
                    if (room == null || room.floor_index != selectedFloorIndex || IsHiddenStructuralType(room.room_type))
                    {
                        continue;
                    }

                    bool isHovered = string.Equals(room.room_id, hoveredRoomId, StringComparison.OrdinalIgnoreCase);
                    bool isHero = IsHeroZoneAnchor(room, out int pri, out string cleanTitle);
                    if (!isHovered && (!isHero || pri < 66))
                    {
                        continue;
                    }

                    float floorY = ResolveFloorY(manifest, room.floor_index, floorYResolver);
                    output.Add(new WorldMarkerData
                    {
                        Key = "deck_zone_" + room.room_id,
                        Kind = WorldMarkerKind.ZoneAnchor,
                        WorldPosition = ResolvePlaquePosition(room, floorY),
                        FloorIndex = room.floor_index,
                        Title = isHero ? cleanTitle : FormatCompactRoomLabel(room),
                        IsHighlighted = isHovered,
                        IsPriority = true,
                        Priority = isHovered ? 120 : pri
                    });
                }
            }
        }

        private static bool ContainsCI(string source, string value)
        {
            return !string.IsNullOrEmpty(source) && source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsHiddenStructuralType(string roomType)
        {
            if (string.IsNullOrEmpty(roomType)) return false;
            return ContainsCI(roomType, "corridor")
                || ContainsCI(roomType, "hallway")
                || ContainsCI(roomType, "shaft")
                || ContainsCI(roomType, "stair")
                || ContainsCI(roomType, "ensuite")
                || ContainsCI(roomType, "restroom")
                || ContainsCI(roomType, "bathroom_private");
        }

        private static bool IsHeroZoneAnchor(RoomDefinitionDto room, out int priority, out string cleanTitle)
        {
            string id = room.room_id ?? string.Empty;
            string type = room.room_type ?? string.Empty;
            string display = room.display_name ?? room.room_id ?? string.Empty;

            if (ContainsCI(type, "courtyard") || ContainsCI(type, "garden") || ContainsCI(id, "courtyard") || ContainsCI(id, "garden"))
            {
                priority = 69;
                cleanTitle = ShortenLandmarkName(display, "疗愈庭院");
                return true;
            }

            if (ContainsCI(type, "plaza") || ContainsCI(id, "plaza"))
            {
                priority = 62;
                cleanTitle = ShortenLandmarkName(display, "前庭广场");
                return true;
            }

            if (ContainsCI(type, "kitchen") || ContainsCI(id, "kitchen"))
            {
                priority = 67;
                cleanTitle = "厨房";
                return true;
            }

            if (ContainsCI(type, "rehab") || ContainsCI(type, "therapy") || ContainsCI(type, "wellness")
                || ContainsCI(id, "rehab") || ContainsCI(id, "therapy") || ContainsCI(id, "wellness"))
            {
                priority = 67;
                cleanTitle = "康复疗养室";
                return true;
            }

            if (ContainsCI(type, "dining") || ContainsCI(id, "dining"))
            {
                priority = 66;
                cleanTitle = "大餐厅";
                return true;
            }

            if (room.floor_index == 3 && (ContainsCI(type, "living") || ContainsCI(type, "conservatory")
                || ContainsCI(type, "solarium") || ContainsCI(id, "living") || ContainsCI(id, "conservatory")))
            {
                priority = 68;
                cleanTitle = "4F 阳光花房";
                return true;
            }

            if (ContainsCI(type, "living") || ContainsCI(type, "atrium") || ContainsCI(type, "lounge")
                || ContainsCI(id, "living") || ContainsCI(id, "atrium") || ContainsCI(id, "lounge"))
            {
                priority = 65;
                cleanTitle = "庭院大客厅";
                return true;
            }

            if (ContainsCI(type, "nurse") || ContainsCI(id, "nurse_station"))
            {
                priority = 64;
                cleanTitle = "护士站";
                return true;
            }

            if (ContainsCI(type, "conservatory") || ContainsCI(type, "solarium") || ContainsCI(type, "sunroom")
                || ContainsCI(id, "conservatory") || ContainsCI(id, "solarium"))
            {
                priority = 68;
                cleanTitle = ShortenLandmarkName(display, "阳光花房");
                return true;
            }

            if (ContainsCI(type, "activity") || ContainsCI(id, "activity") || ContainsCI(type, "craft") || ContainsCI(type, "mahjong"))
            {
                if (room.floor_index == 1)
                {
                    priority = 67;
                    cleanTitle = "康复疗养室";
                    return true;
                }

                if (room.floor_index == 2)
                {
                    priority = 67;
                    cleanTitle = "大型活动室";
                    return true;
                }

                if (room.floor_index == 3)
                {
                    priority = 63;
                    cleanTitle = "空中茶艺厅";
                    return true;
                }

                priority = 63;
                cleanTitle = ShortenLandmarkName(display, "棋牌茶艺厅");
                return true;
            }

            if (room.floor_index > 0 && (ContainsCI(type, "tea") || ContainsCI(type, "sensory") || ContainsCI(type, "salon")))
            {
                priority = 61;
                cleanTitle = ShortenLandmarkName(display, "阳光茶廊");
                return true;
            }

            priority = 36;
            cleanTitle = StripFloorPrefix(display);
            return false;
        }

        private static bool IsExteriorVisibleLandmark(RoomDefinitionDto room)
        {
            string id = room.room_id ?? string.Empty;
            string type = room.room_type ?? string.Empty;
            return ContainsCI(type, "courtyard")
                || ContainsCI(type, "garden")
                || ContainsCI(id, "courtyard")
                || ContainsCI(id, "garden")
                || ContainsCI(type, "plaza")
                || ContainsCI(id, "plaza")
                || (room.floor_index == 3 && (ContainsCI(id, "living") || ContainsCI(type, "living")))
                || ContainsCI(type, "conservatory")
                || ContainsCI(type, "solarium")
                || ContainsCI(type, "sunroom")
                || ContainsCI(id, "conservatory")
                || ContainsCI(id, "solarium");
        }

        private static bool IsMultiFloorCourtyardManifest(RoomManifestDto manifest)
        {
            if (manifest == null) return false;
            if (!string.IsNullOrEmpty(manifest.schema_version)
                && (manifest.schema_version.StartsWith("2.", StringComparison.Ordinal)
                    || manifest.schema_version.StartsWith("3.", StringComparison.Ordinal)))
            {
                return true;
            }
            return manifest.floors != null && manifest.floors.Length >= 4;
        }

        private static bool HasExteriorCampusAsset(RoomManifestDto manifest)
        {
            if (manifest == null) return false;
            if (manifest.asset_catalog != null && manifest.asset_catalog.ContainsKey("arch_exterior_campus"))
            {
                return true;
            }
            return !string.IsNullOrEmpty(manifest.schema_version)
                && (manifest.schema_version.StartsWith("2.1", StringComparison.Ordinal)
                    || manifest.schema_version.StartsWith("3.", StringComparison.Ordinal));
        }

        private static Vector3 ResolveCourtyardAnchorPosition(RoomManifestDto manifest, float groundY)
        {
            if (manifest?.architecture?.footprint_bounds != null)
            {
                RoomBoundsDto b = manifest.architecture.footprint_bounds;
                float cx = (float)((b.x_min + b.x_max) * 0.5);
                float cz = (float)(b.z_max * 0.54);
                return new Vector3(cx, groundY + 1.85f, cz);
            }

            return new Vector3(0.0f, groundY + 1.85f, 10.2f);
        }

        private static string StripFloorPrefix(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string s = raw.Trim();

            if (s.Length > 3 && (s[0] == 'F' || s[0] == 'f') && char.IsDigit(s[1]) && (s[2] == '_' || s[2] == ' ' || s[2] == '-'))
            {
                s = s.Substring(3).Trim();
            }

            if (s.Length > 3 && (s.StartsWith("一层", StringComparison.Ordinal)
                || s.StartsWith("二层", StringComparison.Ordinal)
                || s.StartsWith("三层", StringComparison.Ordinal)
                || s.StartsWith("四层", StringComparison.Ordinal)))
            {
                s = s.Substring(2).Trim();
            }

            return s;
        }

        private static string FormatLocalizedRoomCode(RoomManifestDto manifest, string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
            {
                return "走廊";
            }

            string core = StripFloorPrefix(roomId);
            string lower = core.ToLowerInvariant();

            // Standard bedroom codes like R101..R430 stay crisp and unambiguous
            if (core.Length >= 3 && (core[0] == 'R' || core[0] == 'r') && char.IsDigit(core[1]))
            {
                return core.ToUpperInvariant();
            }

            if (lower.Contains("corridor_east")) return "东翼走廊";
            if (lower.Contains("corridor_west")) return "西翼走廊";
            if (lower.Contains("corridor_south")) return "南翼走廊";
            if (lower.Contains("corridor_north")) return "北翼走廊";
            if (lower.Contains("corridor") || lower.Contains("hallway")) return "主走廊";
            if (lower.Contains("nurse")) return "护士站";
            if (lower.Contains("kitchen")) return "厨房";
            if (lower.Contains("dining")) return "大餐厅";
            if (lower.Contains("rehab") || lower.Contains("therapy")) return "康复疗养厅";
            if (lower.Contains("conservatory") || lower.Contains("solarium")) return "阳光花房";
            if (lower.Contains("activity")) return "活动厅";
            if (lower.Contains("living") || lower.Contains("atrium") || lower.Contains("lounge")) return "庭院客厅";
            if (lower.Contains("courtyard") || lower.Contains("garden")) return "疗愈庭院";
            if (lower.Contains("elevator")) return "电梯厅";
            if (lower.Contains("stair")) return "楼梯间";

            if (manifest?.rooms != null)
            {
                for (int i = 0; i < manifest.rooms.Length; i++)
                {
                    RoomDefinitionDto r = manifest.rooms[i];
                    if (r != null && string.Equals(r.room_id, roomId, StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(r.display_name))
                    {
                        string disp = StripFloorPrefix(r.display_name);
                        if (!string.IsNullOrWhiteSpace(disp))
                        {
                            return disp.Length > 7 ? disp.Substring(0, 7) : disp;
                        }
                    }
                }
            }

            return core;
        }

        private static string ShortenLandmarkName(string raw, string fallback)
        {
            string s = StripFloorPrefix(raw);
            if (string.IsNullOrWhiteSpace(s)) return fallback;
            if (s.Length <= 6) return s;
            return fallback;
        }

        private static string FormatCompactRoomLabel(RoomDefinitionDto room)
        {
            if (room == null) return string.Empty;
            string type = (room.room_type ?? string.Empty).ToLowerInvariant();
            if (type.StartsWith("resident_", StringComparison.Ordinal))
            {
                return StripFloorPrefix(room.room_id ?? room.display_name ?? string.Empty);
            }

            string name = StripFloorPrefix(string.IsNullOrEmpty(room.display_name) ? room.room_id : room.display_name);
            return name != null && name.Length > 7 ? name.Substring(0, 7) : name;
        }

        private static float ResolveFloorY(RoomManifestDto manifest, int floorIndex, Func<int, float> resolver)
        {
            if (resolver != null)
            {
                return resolver(floorIndex);
            }

            if (manifest?.floors != null)
            {
                for (int i = 0; i < manifest.floors.Length; i++)
                {
                    if (manifest.floors[i] != null && manifest.floors[i].floor_index == floorIndex)
                    {
                        return (float)manifest.floors[i].y_offset_m;
                    }
                }
            }

            return Mathf.Max(0, floorIndex) * WardSpatialConstants.FloorHeightMeters;
        }

        private static Vector3 ResolveAgentHeadPosition(AgentStateDto ag, float floorY)
        {
            if (ag.world_pos.Length >= 3)
            {
                return new Vector3((float)ag.world_pos[0], (float)ag.world_pos[1] + 1.85f, (float)ag.world_pos[2]);
            }

            return new Vector3((float)ag.world_pos[0], floorY + 1.85f, (float)ag.world_pos[1]);
        }

        private static Vector3 ResolvePlaquePosition(RoomDefinitionDto room, float floorY)
        {
            if (room.anchors != null)
            {
                for (int i = 0; i < room.anchors.Length; i++)
                {
                    FurnitureAnchorDto a = room.anchors[i];
                    if (a != null && a.slot_id == "room_plaque" && a.pos != null && a.pos.Length >= 3)
                    {
                        return new Vector3((float)a.pos[0], floorY + 1.55f, (float)a.pos[2]);
                    }
                }
            }

            if (room.center != null && room.center.Length >= 2)
            {
                return new Vector3((float)room.center[0], floorY + 1.55f, (float)room.center[1]);
            }

            return new Vector3(0f, floorY + 1.55f, 0f);
        }

        private static Vector3 FindRoomCenter(RoomManifestDto manifest, string roomId, float y)
        {
            for (int i = 0; i < manifest.rooms.Length; i++)
            {
                RoomDefinitionDto r = manifest.rooms[i];
                if (r != null && string.Equals(r.room_id, roomId, StringComparison.OrdinalIgnoreCase) && r.center != null && r.center.Length >= 2)
                {
                    return new Vector3((float)r.center[0], y, (float)r.center[1]);
                }
            }
            return new Vector3(0f, y, 0f);
        }
    }
}
