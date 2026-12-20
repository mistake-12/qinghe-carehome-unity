using System;

namespace QingHeCareHome.Core
{
    [Serializable]
    public class CohortManifestDto
    {
        public string schema_version;
        public string generated_at;
        public string mode;
        public int seed;
        public int[] shared_base_days;
        public int[] divergent_branch_days;
        public int[] dream_schedule_days;
        public SentinelProfileDto[] sentinels;
    }

    [Serializable]
    public class SentinelProfileDto
    {
        public string agent_id;
        public string name;
        public string role;
        public string archetype;
        public string room_id;
        public string adl_level;
        public string cognitive_stage;
        public string qoder_agent_id;
        public string persona_summary;
    }

    [Serializable]
    public class DailyLogDto
    {
        public string schema_version;
        public string log_id;
        public string agent_id;
        public string role;
        public int day;
        public string branch;
        public FirstPersonEntryDto[] first_person_entries;
        public BlindingAuditDto blinding_audit;
    }

    [Serializable]
    public class FirstPersonEntryDto
    {
        public string time_str;
        public string location_label;
        public string sensory_event;
        public string interpersonal_tone;
        public string self_feeling;
    }

    [Serializable]
    public class BlindingAuditDto
    {
        public bool passed;
        public string[] banned_terms_found;
    }

    [Serializable]
    public class DreamConsolidationDto
    {
        public string schema_version;
        public string dream_id;
        public string mode;
        public string agent_id;
        public string qoder_agent_id;
        public int day;
        public string branch;
        public string parent_memory_store_id;
        public string new_memory_store_id;
        public string qoder_dream_status;
        public string consolidated_at;
        public string[] files_touched;
        public string diff_summary;
        public string before_excerpt;
        public string after_excerpt;
        public DreamDiffHunkDto[] memory_diff_hunks;
    }

    [Serializable]
    public class DreamDiffHunkDto
    {
        public string file_path;
        public string[] removed_lines;
        public string[] added_lines;
    }

    [Serializable]
    public class InterviewRecordDto
    {
        public string schema_version;
        public string interview_id;
        public string agent_id;
        public string role;
        public int day;
        public string branch;
        public string memory_store_id;
        public string mode;
        public InterviewQaDto[] qa_pairs;
        public string subjective_quote;
        public Ucla3Dto ucla3;
        public Senses6DDto senses_6d;
        public string emotional_valence;
        public AbmGroundTruthDto abm_ground_truth;
    }

    [Serializable]
    public class InterviewQaDto
    {
        public string question_id;
        public string question_zh;
        public string answer_zh;
    }

    [Serializable]
    public class Ucla3Dto
    {
        public int total;
        public int lack_companionship;
        public int left_out;
        public int isolated;
        public double normalized_0_1;
    }

    [Serializable]
    public class Senses6DDto
    {
        public double security;
        public double belonging;
        public double continuity;
        public double purpose;
        public double achievement;
        public double significance;
    }

    [Serializable]
    public class AbmGroundTruthDto
    {
        public double? loneliness;
        public double? agitation;
        public double? burnout;
    }

    [Serializable]
    public class CowComparisonReportDto
    {
        public string schema_version;
        public string experiment_id;
        public string generated_at;
        public string mode;
        public int seed;
        public int[] shared_base_days;
        public int[] divergent_branch_days;
        public string[] branches;
        public CohortSummaryDto cohort_summary;
        public PerAgentComparisonDto[] per_agent_comparisons;
    }

    [Serializable]
    public class CohortSummaryDto
    {
        public int sentinel_count;
        public int resident_sentinel_count;
        public int caregiver_sentinel_count;
        public double mean_ucla3_day7_base;
        public double mean_ucla3_day14_baseline;
        public double mean_ucla3_day14_direction_a;
        public double ucla3_delta_direction_a_vs_baseline;
        public Senses6DDto mean_senses_day7_base;
        public Senses6DDto mean_senses_day14_baseline;
        public Senses6DDto mean_senses_day14_direction_a;
        public double? dual_track_pearson_r;
        public bool blinding_audit_all_passed;
    }

    [Serializable]
    public class PerAgentComparisonDto
    {
        public string agent_id;
        public string name;
        public string role;
        public string archetype;
        public string base_memory_store_id;
        public string baseline_memory_store_id;
        public string direction_a_memory_store_id;
        public bool cow_lineage_verified;
        public int? day7_ucla3;
        public int? day14_baseline_ucla3;
        public int? day14_direction_a_ucla3;
        public Senses6DDto day7_senses;
        public Senses6DDto day14_baseline_senses;
        public Senses6DDto day14_direction_a_senses;
        public string baseline_quote;
        public string direction_a_quote;
        public string baseline_diff_summary;
        public string direction_a_diff_summary;
        public string narrative_divergence_summary;
    }

    [Serializable]
    public class AgentDreamBundleDto
    {
        public VisitStatusDto visit;
        public string agent_id;
        public SentinelProfileDto cohort_profile;
        public DreamConsolidationDto[] consolidations;
        public InterviewRecordDto[] interviews;
        public PerAgentComparisonDto comparison;
    }
}
