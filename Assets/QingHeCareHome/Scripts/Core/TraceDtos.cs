using System;

namespace QingHeCareHome.Core
{
    [Serializable]
    public class TraceMetadataDto
    {
        public string type;
        public string schema_version;
        public string generated_at;
        public string arm_id;
        public string regime_id;
        public int seed;
        public int sim_days;
        public int warmup_days;
        public int total_ticks;
        public int sample_interval_ticks;
        public double tick_min;
        public double shift_duration_min;
        public ShiftBoundariesDto shift_boundaries_min;
        public string layout_id, manifest_sha256, run_id, inference_mode;
        public string room_manifest_version;
        public BaselineReferenceKpisDto baseline_reference_kpis;
        public RoomStaticDto[] rooms_static;
        public AgentStaticDto[] agents_static;
    }

    [Serializable]
    public class ShiftBoundariesDto
    {
        public int Day;
        public int Evening;
        public int Night;
    }

    [Serializable]
    public class BaselineReferenceKpisDto
    {
        public double deadheading_distance_m_per_shift;
        public double random_call_bells_per_day;
        public double effective_comm_min_per_resident_day;
        public double mean_loneliness;
        public double caregiver_burnout_index;
        public double rtc_incidence_rate;
        public double default_comm_rate;
    }

    [Serializable]
    public class RoomStaticDto
    {
        public string room_id;
        public string porbeagle_node_id;
        public string display_name;
        public string room_type;
        public string wing;
        public int floor_index;
        public int capacity;
    }

    [Serializable]
    public class AgentStaticDto
    {
        public string agent_id;
        public string name;
        public string role;
        public string archetype;
        public string home_room_id;
        public int bed_slot;
        public string wing;
        public int floor_index;
        public string adl_level;
        public string cognitive_stage;
        public string dining_table_id;
        public bool is_sentinel;
        public string qoder_agent_id;
        public CueCardDto cue_card;
    }

    [Serializable]
    public class CueCardDto
    {
        public string memory_card_id;
        public string preferred_name;
        public string[] biographical_anchors;
        public string[] soothing_topics;
        public string[] communication_taboos;
        public string care_preferences;
    }

    [Serializable]
    public class SimulationFrameDto
    {
        public string type;
        public int tick;
        public int day;
        public int minute_of_day;
        public string clock_str;
        public string shift;
        public string arm_id;
        public string regime_id;
        public ConservationCountersDto conservation;
        public KpiSummaryDto kpis;
        public RoomStateDto[] rooms;
        public AgentStateDto[] agents;
        public SimulationEventDto[] events;
    }

    [Serializable]
    public class ConservationCountersDto
    {
        public double shift_elapsed_min;
        public double shift_target_min;
        public double walk_min;
        public double care_min;
        public double dedicated_comm_min;
        public double idle_min;
        public double concurrent_comm_min;
        public double conservation_error_min;
        public CompletedShiftAvgDto completed_shift_avg;
    }

    [Serializable]
    public class CompletedShiftAvgDto
    {
        public int shift_count;
        public double shift_target_min;
        public double walk_min;
        public double care_min;
        public double dedicated_comm_min;
        public double idle_min;
        public double concurrent_comm_min;
        public double max_conservation_error_min;
    }

    [Serializable]
    public class KpiSummaryDto
    {
        public double deadheading_distance_m_per_shift;
        public int random_call_bells_today;
        public double random_call_bells_per_day;
        public double effective_comm_min_per_resident_day;
        public double mean_loneliness;
        public double caregiver_burnout_index;
        public double silence_burnout_index;
        public double rtc_incidence_rate;
        public double default_comm_rate;
        public double call_bell_interruption_rate;
        public double mean_call_bell_wait_min;
        public double passive_idle_rate;
        public KpiDeltasDto deltas_vs_baseline;
    }

    [Serializable]
    public class KpiDeltasDto
    {
        public double deadheading_pct;
        public double call_bells_pct;
        public double effective_comm_pct;
        public double loneliness_delta;
        public double burnout_delta;
        public double rtc_delta_pct;
    }

    [Serializable]
    public class RoomStateDto
    {
        public string room_id;
        public int floor_index;
        public bool call_bell;
        public int call_bell_priority;
        public string door_light;
        public int occupancy;
        public string[] occupant_ids;
        public bool memory_card_lit;
        public string active_event_type;
    }

    [Serializable]
    public class AgentStateDto
    {
        public string slot_id, elevator_phase, posture_type;
        public double? world_y_m, surface_height_m;
        public int? elevator_shaft;
        public string destination_room_id, destination_slot_id;
        public double[] destination_pos;
        public int? destination_floor_index;
        public string agent_id;
        public string name;
        public string role;
        public string archetype;
        public string room_id;
        public int floor_index;
        public double[] world_pos;
        public double facing_deg;
        public string pose;
        public string action;
        public double mood;
        public double? loneliness;
        public double? agitation;
        public double? burnout;
        public double? silence_burnout;
        public double? fatigue;
        public double? time_pressure;
        public string memory_card_id;
        public bool memory_card_active;
        public string bubble_text;
        public string bubble_channel;
        public string bubble_severity;
        public string target_agent_id;
    }

    [Serializable]
    public class SimulationEventDto
    {
        public string event_id;
        public string type;
        public string room_id;
        public int floor_index;
        public string[] actors;
        public string summary;
        public string severity;
        public string timestamp;
        public int tick;
    }

    [Serializable]
    public class BridgeManifestDto
    {
        public string schema_version;
        public string generated_at;
        public string default_trace;
        public BridgeManifestEntryDto[] traces;
    }

    [Serializable]
    public class BridgeManifestEntryDto
    {
        public string arm_id;
        public string regime_id;
        public string file;
        public int seed;
        public int sim_days;
        public int total_ticks;
        public int sample_interval_ticks;
        public int frame_count;
        public KpiSummaryDto summary_kpis;
    }
}
