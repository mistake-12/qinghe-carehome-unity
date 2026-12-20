using System;
using System.Collections.Generic;

namespace QingHeCareHome.Core
{
    [Serializable]
    public class Regime2ParamsDto
    {
        public bool enabled;
        public int stratified_floors;
        public Dictionary<string, string> floor_acuity_map;
        public int day_caregivers;
        public int floor_supervisors;
        public double initial_familiarity;
        public bool peer_talk_restricted;
        public int rotation_period_days;
        public double familiarity_switch_decay;
        public SilenceBurnoutParamsDto silence_burnout;
        public double supervisor_matthew_beta;
        public double resident_hierarchy_exclusion;
        public double resident_face_defense_threshold;
        public double safety_redline_autonomy_decay;
        public bool socially_aware_ai_routing;
    }

    [Serializable]
    public class SilenceBurnoutParamsDto
    {
        public double alpha_mono;
        public double beta_recip;
        public double beta_peer;
        public double theta_sil;
        public double gamma_acc;
        public double gamma_rec;
    }

    [Serializable]
    public class HealthStatusDto
    {
        public string status;
        public string service;
        public string schema_version;
        public string engine_mode;
        public string arm_id;
        public string regime_id;
        public int current_tick;
        public int total_ticks;
        public bool is_playing;
        public double speed;
        public bool qoder_dreams_available;
        public int ws_clients;
    }

    [Serializable]
    public class ArmInfoDto
    {
        public string arm_id;
        public string display_name;
        public string regime_id;
        public bool enable_batching;
        public bool enable_rounding;
        public bool enable_cue_card;
        public string description;
        public bool replay_available;
    }

    [Serializable]
    public class RegimeInfoDto
    {
        public string regime_id;
        public string display_name;
        public string description;
    }

    [Serializable]
    public class ArmsCatalogDto
    {
        public string schema_version;
        public string active_arm_id;
        public string active_regime_id;
        public ArmInfoDto[] arms;
        public RegimeInfoDto[] regimes;
    }

    [Serializable]
    public class RuntimeBridgeConfigDto
    {
        public string arm_id;
        public string regime_id;
        public int seed;
        public int sim_days;
        public int day_caregivers;
        public int rounding_interval_min;
        public bool enable_batching;
        public bool enable_rounding;
        public bool enable_cue_card;
        public bool hybrid_llm_enabled;
        public bool dry_run_budget;
        public Regime2ParamsDto regime2_params;
    }

    [Serializable]
    public class WsClientEnvelopeDto
    {
        public string op;
        public string req_id;
        public Dictionary<string, object> payload;
    }

    [Serializable]
    public class WsServerEnvelopeDto
    {
        public string type;
        public string req_id;
        public string ts;
        public Dictionary<string, object> payload;
    }

    [Serializable]
    public class BridgeErrorDto
    {
        public string code;
        public string message;
        public Dictionary<string, object> details;
    }

    [Serializable]
    public class StateResponseDto
    {
        public TraceMetadataDto metadata;
        public SimulationFrameDto frame;
    }

    [Serializable]
    public class ConfigResponseDto : RuntimeBridgeConfigDto
    {
        public SimulationFrameDto initial_frame;
    }

    [Serializable]
    public class VisitMemoryDto
    {
        public string run_id, inference_mode;
        public DreamUpdateDto[] records;
        public VisitStatusDto[] failures;
        public VisitStatusDto[] visits;
    }

    [Serializable]
    public class VisitStatusDto
    {
        public string agent_id, reason, excerpt;
        public int day, tick;
    }

    [Serializable]
    public class DreamCatalogDto
    {
        public string schema_version;
        public CohortManifestDto cohort_manifest;
        public CowComparisonReportDto cow_comparison_report;
    }

    [Serializable]
    public class DreamUpdateDto
    {
        public string agent_id;
        public string branch;
        public int day;
        public DreamConsolidationDto dream_record;
        public InterviewRecordDto interview_record;
        public PerAgentComparisonDto branch_comparison;
    }

    [Serializable]
    public class TimelineAnchorDto
    {
        public string anchor_id;
        public int tick;
        public int day;
        public int minute_of_day;
        public string clock_str;
        public string category;
        public string title_zh;
        public string summary_zh;
        public string room_id;
        public int floor_index;
        public string primary_agent_id;
        public string severity;
    }

    [Serializable]
    public class TimelineRangeDto
    {
        public int min_tick;
        public int max_tick;
        public int current_tick;
        public TimelineAnchorDto[] anchors;
    }

    [Serializable]
    public class RoleplayDialogueChoiceDto
    {
        public string resident_agent_id;
        public string room_id;
        public RoleplayRole player_role;
        public CaregiverDialogueStyle style;
        public string topic_chosen;
        public string request_id = "", run_id = "", session_id = "", player_id = "local";
        public string line_zh = "", tone = "", action = "", intent = "talk";
        public int turn = 1;
    }

    [Serializable]
    public class RoleplayDialogueOutcomeDto
    {
        public string resident_agent_id;
        public string resident_name;
        public string room_id;
        public CaregiverDialogueStyle style;
        public string resident_reply_zh;
        public string request_id, run_id, decision, source, memory_status, cloud_session_id, previous_run_id;
        public double new_trust, new_loneliness;
        public int tick;
        public double mood_delta;
        public double loneliness_delta;
        public double rtc_risk_delta;
        public double new_mood;
        public double new_agitation;
        public string log_entry_id;
        public string summary_zh;
    }

    [Serializable]
    public class DreamRibbonNodeDto
    {
        public string agent_id;
        public string agent_name;
        public string room_id;
        public int floor_index;
        public double[] world_pos;
        public double trust_gain_01;
        public double loneliness_intensity_01;
        public int? baseline_ucla3;
        public int? direction_a_ucla3;
        public string baseline_quote_zh;
        public string direction_a_quote_zh;
        public string diff_summary_zh;
        public string narrative_divergence_zh;
    }
}
