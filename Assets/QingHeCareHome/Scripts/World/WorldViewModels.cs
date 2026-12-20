using System;
using UnityEngine;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Canonical architectural constants and presentation DTOs aligned with
    /// docs/bridge_contract.md v1.0.0 §1 & §4.
    /// </summary>
    public static class WardSpatialConstants
    {
        public const float FootprintMinX = -27f;
        public const float FootprintMaxX = 27f;
        public const float FootprintMinZ = -18f;
        public const float FootprintMaxZ = 19.2f;
        public const float FloorHeightMeters = 3.20f;
        public const float CorridorFootlightHeight = 0.30f;
        public const float CorridorFootlightSpacing = 3.60f;

        public static readonly Vector3 DefaultOverviewTarget = new Vector3(0.0f, 0.0f, 1.5f);

        // Synchronized §4.7 diorama accents
        public static readonly Color SageAccent = new Color(0.239f, 0.478f, 0.388f, 1.0f);
        public static readonly Color TerracottaAccent = new Color(0.788f, 0.427f, 0.231f, 1.0f);
        public static readonly Color SlateIndigoAccent = new Color(0.290f, 0.376f, 0.478f, 1.0f);
        public static readonly Color WarmAmberLamp = new Color(1.000f, 0.788f, 0.541f, 1.0f);
    }

    [Serializable]
    public struct RoomBoundsSpec
    {
        public float XMin;
        public float XMax;
        public float ZMin;
        public float ZMax;

        public float Width => XMax - XMin;
        public float Depth => ZMax - ZMin;
        public Vector3 CenterOnFloor(float y) => new Vector3((XMin + XMax) * 0.5f, y, (ZMin + ZMax) * 0.5f);
    }

    [Serializable]
    public struct RoomAnchorSpec
    {
        public string SlotId;
        public string AssetKey;
        public Vector3 Position;
        public float FacingDeg;
        public string EmissiveMesh;
    }

    [Serializable]
    public class RoomLayoutSpec
    {
        public string RoomId;
        public string DisplayName;
        public string RoomType;
        public string Wing;
        public int FloorIndex;
        public int Capacity;
        public RoomBoundsSpec Bounds;
        public Vector2 CenterXZ;
        public Vector3 PlaqueAnchor;
        public Vector3 DoorLampAnchor;
        public Vector3 BedsideLampAnchor;
        public Vector3 CallBellAnchor;
        public bool HasBedsideLamp;
    }

    [Serializable]
    public struct RoomDynamicState
    {
        public string RoomId;
        public int FloorIndex;
        public bool CallBell;
        public int CallBellPriority;
        public string DoorLight;
        public int Occupancy;
        public bool MemoryCardLit;
        public string ActiveEventType;
    }

    [Serializable]
    public struct AgentVisualState
    {
        public string AgentId;
        public string Name;
        public string Role;
        public string Archetype;
        public string RoomId;
        public int FloorIndex;
        public Vector2 WorldPosXZ;
        public float FacingDeg;
        public string Pose;
        public string Action;
        public bool MemoryCardActive;
        public string BubbleText;
        public string BubbleChannel;
        public string BubbleSeverity;
    }
}
