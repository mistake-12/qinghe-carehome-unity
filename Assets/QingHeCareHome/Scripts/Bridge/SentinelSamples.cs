using System.Collections.Generic;
using System.Linq;
using QingHeCareHome.Core;

namespace QingHeCareHome.Bridge
{
    internal sealed class SentinelSamples
    {
        internal readonly Dictionary<string, AgentDreamBundleDto> Bundles = new Dictionary<string, AgentDreamBundleDto>();
        internal readonly CohortManifestDto Cohort;
        internal readonly CowComparisonReportDto Comparison;
        private const string Mode = "deterministic_mock";
        private const string Epoch = "2026-12-10T00:00:00Z";

        internal SentinelSamples(TraceMetadataDto metadata)
        {
            foreach (var actor in metadata.agents_static.Where(a => a.is_sentinel))
            {
                bool staff = actor.role == Role.caregiver;
                var profile = new SentinelProfileDto
                {
                    agent_id = actor.agent_id, name = actor.name, role = actor.role, archetype = actor.archetype, room_id = actor.home_room_id,
                    adl_level = actor.adl_level, cognitive_stage = actor.cognitive_stage, qoder_agent_id = actor.qoder_agent_id,
                    persona_summary = staff ? (actor.agent_id == "CG_Day_1" ? "熟悉东翼住户的资深日班护工" : "正在熟悉西翼住户偏好的新护工") : actor.cue_card.biographical_anchors[0]
                };
                string before = staff ? "铃声挨得很近，我总担心漏听隔壁的声音。" : "早上人来人往，我想说的话还没说完。";
                string after = staff ? "我坐下听她讲了几句，离开时她还记得我的名字。" : "有人坐下来陪我聊" + actor.cue_card.soothing_topics[0] + "，我心里安稳多了。";
                var records = new[] { Interview(profile, 7, "base", before), Interview(profile, 14, "baseline", before), Interview(profile, 14, "direction_a", after) };
                var dreams = new[]
                {
                    Dream(profile, 3, "base", null, "初来时还不熟悉。", before),
                    Dream(profile, 7, "base", Store(profile, 3, "base"), before, before),
                    Dream(profile, 14, "baseline", Store(profile, 7, "base"), before, before),
                    Dream(profile, 14, "direction_a", Store(profile, 7, "base"), before, after)
                };
                var comparison = new PerAgentComparisonDto
                {
                    agent_id = actor.agent_id, name = actor.name, role = actor.role, archetype = actor.archetype,
                    base_memory_store_id = records[0].memory_store_id, baseline_memory_store_id = records[1].memory_store_id,
                    direction_a_memory_store_id = records[2].memory_store_id, cow_lineage_verified = true,
                    day7_ucla3 = records[0].ucla3?.total, day14_baseline_ucla3 = records[1].ucla3?.total, day14_direction_a_ucla3 = records[2].ucla3?.total,
                    day7_senses = records[0].senses_6d, day14_baseline_senses = records[1].senses_6d, day14_direction_a_senses = records[2].senses_6d,
                    baseline_quote = before, direction_a_quote = after, baseline_diff_summary = dreams[2].diff_summary,
                    direction_a_diff_summary = dreams[3].diff_summary, narrative_divergence_summary = "离线示例展示同一段记忆分支后的不同叙述。"
                };
                Bundles.Add(actor.agent_id, new AgentDreamBundleDto
                {
                    agent_id = actor.agent_id, cohort_profile = profile, consolidations = dreams, interviews = records, comparison = comparison
                });
            }
            var profiles = Bundles.Values.Select(b => b.cohort_profile).ToArray();
            Cohort = new CohortManifestDto
            {
                schema_version = "1.0.0", generated_at = Epoch, seed = metadata.seed, mode = Mode, shared_base_days = new[] { 1, 7 },
                divergent_branch_days = new[] { 8, 14 }, dream_schedule_days = new[] { 3, 7, 14 }, sentinels = profiles
            };
            Comparison = new CowComparisonReportDto
            {
                schema_version = "1.0.0", experiment_id = "OFFLINE_ILLUSTRATIVE_SAMPLE", generated_at = Epoch, seed = metadata.seed, mode = Mode,
                shared_base_days = Cohort.shared_base_days, divergent_branch_days = Cohort.divergent_branch_days, branches = new[] { "baseline", "direction_a" },
                per_agent_comparisons = Bundles.Values.Select(b => b.comparison).ToArray(),
                cohort_summary = new CohortSummaryDto
                {
                    sentinel_count = profiles.Length, resident_sentinel_count = profiles.Count(p => p.role == Role.resident),
                    caregiver_sentinel_count = profiles.Count(p => p.role == Role.caregiver), mean_ucla3_day7_base = 7,
                    mean_ucla3_day14_baseline = 7, mean_ucla3_day14_direction_a = 4, ucla3_delta_direction_a_vs_baseline = -3,
                    mean_senses_day7_base = Senses(false), mean_senses_day14_baseline = Senses(false), mean_senses_day14_direction_a = Senses(true),
                    blinding_audit_all_passed = true
                }
            };
        }

        private static Senses6DDto Senses(bool warm) => new Senses6DDto
        {
            security = warm ? 4.4 : 2.8, belonging = warm ? 4.2 : 2.6, continuity = warm ? 4.3 : 2.6,
            purpose = warm ? 3.7 : 2.5, achievement = warm ? 3.8 : 2.6, significance = warm ? 4.5 : 2.5
        };

        private static string Store(SentinelProfileDto p, int day, string branch) => "sample_ms_" + p.agent_id + "_D" + day.ToString("00") + "_" + branch;

        private static DreamConsolidationDto Dream(SentinelProfileDto p, int day, string branch, string parent, string before, string after)
        {
            string file = "memories/daily_rhythm.md";
            return new DreamConsolidationDto
            {
                schema_version = "1.0.0", dream_id = "DRM_" + p.agent_id + "_D" + day + "_" + branch, mode = Mode, agent_id = p.agent_id,
                qoder_agent_id = p.qoder_agent_id, day = day, branch = branch, parent_memory_store_id = parent, new_memory_store_id = Store(p, day, branch),
                qoder_dream_status = "mock_completed", consolidated_at = Epoch, files_touched = new[] { file },
                diff_summary = before == after ? "对日常节奏的感受延续下来。" : "开始记得新的声音和相处的细节。",
                before_excerpt = before, after_excerpt = after,
                memory_diff_hunks = new[] { new DreamDiffHunkDto { file_path = file, removed_lines = new[] { before }, added_lines = new[] { after } } }
            };
        }

        private static InterviewRecordDto Interview(SentinelProfileDto p, int day, string branch, string quote)
        {
            bool resident = p.role == Role.resident, warm = branch == "direction_a";
            int score = warm ? 4 : 7;
            return new InterviewRecordDto
            {
                schema_version = "1.0.0", interview_id = "INT_" + p.agent_id + "_D" + day + "_" + branch,
                agent_id = p.agent_id, role = p.role, day = day, branch = branch, mode = Mode, memory_store_id = Store(p, day, branch),
                qa_pairs = new[] { new InterviewQaDto { question_id = "Q1_rhythm", question_zh = "这几天的生活节奏怎么样？", answer_zh = quote } },
                subjective_quote = quote, emotional_valence = warm ? "positive" : "mixed", senses_6d = Senses(warm),
                ucla3 = resident ? new Ucla3Dto
                {
                    total = score, lack_companionship = warm ? 2 : 3, left_out = warm ? 1 : 2, isolated = warm ? 1 : 2, normalized_0_1 = (score - 3) / 6.0
                } : null,
                abm_ground_truth = new AbmGroundTruthDto
                {
                    loneliness = resident ? (double?)(warm ? 0.24 : 0.55) : null, agitation = resident ? (double?)(warm ? 0.09 : 0.19) : null,
                    burnout = resident ? null : (double?)(warm ? 0.29 : 0.48)
                }
            };
        }
    }
}
