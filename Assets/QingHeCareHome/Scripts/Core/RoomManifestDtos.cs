using System;
using System.Collections.Generic;

namespace QingHeCareHome.Core
{
    [Serializable]
    public class RoomManifestDto
    {
        public string schema_version;
        public string layout_id;
        // Exact input bytes, computed by the loader. Properties are excluded from wire DTO mapping.
        public string ContentSha256 { get; set; }
        public string LayoutId => layout_id ?? (schema_version == "3.0.0" ? "v3_courtyard_4f_120" : IsMultiFloorLayout ? "v2_courtyard_4f" : null);
        public bool IsMultiFloorLayout => schema_version is "2.0.0" or "2.1.0" or "3.0.0";
        public ExteriorCampusBoundsDto exterior_campus_bounds;
        public ElevatorSpecDto[] elevators;
        public CorridorGraphDto corridor_graph;
        public CourtyardBoundsDto courtyard_restricted_bounds;
        public Dictionary<string, double> surface_heights_m;
        public string units;
        public string coordinate_system;
        public BlenderExportAxesDto blender_export_axes;
        public ArchitectureMetricsDto architecture;
        public FloorManifestDto[] floors;
        public RoomDefinitionDto[] rooms;
        public Dictionary<string, string> asset_catalog;
        public Dictionary<string, string> character_catalog;
    }

    [Serializable]
    public class BlenderExportAxesDto
    {
        public string axis_forward;
        public string axis_up;
        public bool bake_space_transform;
        public double global_scale;
    }

    [Serializable]
    public class ArchitectureMetricsDto
    {
        public PlinthBoundsDto plinth_bounds;
        public CourtyardBoundsDto courtyard_restricted_bounds;
        public double upper_facade_top_m, roof_y_offset_m;
        public int floor_count, beds_per_floor, total_beds;
        public ExteriorCampusBoundsDto exterior_campus_bounds;
        public RoomBoundsDto footprint_bounds;
        public double wall_thickness_m;
        public double interior_wall_height_m;
        public double exterior_wall_height_m;
        public double floor_slab_thickness_m;
        public double floor_height_m;
        public double[] corridor_handrail_heights_m;
    }

    [Serializable]
    public class FloorManifestDto
    {
        public int floor_index;
        public string short_label_zh;
        public string floor_code;
        public string label_zh;
        public string regime2_acuity_tier;
        public double y_offset_m;
        public string shell_prefab_path;
    }

    [Serializable]
    public class RoomDefinitionDto
    {
        public string room_id;
        public string porbeagle_node_id;
        public string display_name;
        public string room_type;
        public string wing;
        public int floor_index;
        public int capacity;
        public RoomBoundsDto inner_bounds;
        public EnsuiteBathBoundsDto ensuite_bath_bounds;
        public RoomBoundsDto bounds;
        public double[] center;
        public DoorAnchorDto[] doors;
        public FurnitureAnchorDto[] anchors;
    }

    [Serializable]
    public class RoomBoundsDto
    {
        public double x_min;
        public double x_max;
        public double z_min;
        public double z_max;
    }

    [Serializable]
    public class DoorAnchorDto
    {
        public string door_id;
        public double[] pos;
        public double width_m;
        public string connects_to;
    }

    [Serializable]
    public class FurnitureAnchorDto
    {
        public string slot_id;
        public string asset_key;
        public double[] pos;
        public double facing_deg;
        public string posture_type, mount_surface;
        public double surface_height_m;
        public string emissive_mesh;
    }

    [Serializable] public class ElevatorSpecDto
    {
        public int shaft_index;
        public string elevator_id;
        public double[] cab_center, door_pos, lobby_wait_pos;
        public RoomBoundsDto shaft_bounds;
        public double door_width_m, door_facing_deg;
        public int[] floors;
    }

    [Serializable] public class CorridorGraphDto { public CorridorNodeDto[] nodes; public CorridorEdgeDto[] edges; }
    [Serializable] public class CorridorNodeDto { public string id, zone; public double[] pos; }
    [Serializable] public class CorridorEdgeDto { public string from, to; public double length_m; }
    [Serializable] public class CourtyardBoundsDto : RoomBoundsDto { public double north_fence_z; public CourtyardDoorDto[] access_doors; }
    [Serializable] public class CourtyardDoorDto : DoorAnchorDto { public bool locked; }
    [Serializable] public class PlinthBoundsDto : RoomBoundsDto { public double y_min, y_max; }
    [Serializable] public class ExteriorCampusBoundsDto : PlinthBoundsDto { public Dictionary<string, CampusZoneDto> zones; }
    [Serializable] public class CampusZoneDto : RoomBoundsDto { public string label_zh; }
    [Serializable] public class EnsuiteBathBoundsDto : RoomBoundsDto { public string door_side; }

    [Serializable]
    public class CatalogEntryDto
    {
        public string key;
        public string path;
    }
}
