using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QingHeCareHome.Core;
using UnityEngine;

namespace QingHeCareHome.Bridge
{
    public sealed class QoderDreamStore
    {
        private readonly Dictionary<string, AgentDreamBundleDto> bundles = new Dictionary<string, AgentDreamBundleDto>();
        private readonly string root;
        private sealed class LiveMemories
        {
            public SentinelProfileDto Profile;
            public readonly List<DreamConsolidationDto> Records = new List<DreamConsolidationDto>();
            public PerAgentComparisonDto LastAppliedComparison;
            public double SecurityBoost;
        }

        private readonly Dictionary<string, LiveMemories> liveMemories = new Dictionary<string, LiveMemories>();
        public CohortManifestDto Cohort { get; private set; }
        public CowComparisonReportDto Comparison { get; private set; }
        public event Action<CohortManifestDto> CohortUpdated;
        public event Action<AgentDreamBundleDto> DreamUpdated;

        public QoderDreamStore(TraceMetadataDto seedMetadata)
            : this(seedMetadata, Path.Combine(Application.streamingAssetsPath, "QingHeCareHome", "qoder_dreams")) { }

        public QoderDreamStore(TraceMetadataDto seedMetadata, string directory)
        {
            root = directory ?? throw new ArgumentNullException(nameof(directory));
            var samples = new SentinelSamples(seedMetadata);
            Cohort = samples.Cohort;
            Comparison = samples.Comparison;
            foreach (var sample in samples.Bundles) bundles.Add(sample.Key, sample.Value);
            var cohort = Read<CohortManifestDto>(Path.Combine(root, "cohort_manifest.json"));
            if (cohort?.sentinels == null) return;
            ApplyCatalog(new DreamCatalogDto
            {
                cohort_manifest = cohort, cow_comparison_report = Read<CowComparisonReportDto>(Path.Combine(root, "cow_comparison_report.json"))
            });
        }

        private DreamCatalogDto savedCatalog;
        private Dictionary<string, AgentDreamBundleDto> savedBundles;

        public void BeginLive(TraceMetadataDto meta)
        {
            if (savedCatalog == null)
            {
                savedCatalog = new DreamCatalogDto { cohort_manifest = Cohort, cow_comparison_report = Comparison };
                savedBundles = new Dictionary<string, AgentDreamBundleDto>(bundles);
            }
            bundles.Clear();
            liveMemories.Clear();
            Comparison = null;
            Cohort = new CohortManifestDto { mode = meta.inference_mode, sentinels = meta.agents_static
                .Where(a => a.role == Role.resident).Select(a => new SentinelProfileDto
                { agent_id = a.agent_id, name = a.name, room_id = a.home_room_id, role = Role.resident }).ToArray() };
            foreach (var profile in Cohort.sentinels)
                bundles[profile.agent_id] = new AgentDreamBundleDto { agent_id = profile.agent_id, cohort_profile = profile,
                    visit = new VisitStatusDto { agent_id = profile.agent_id, reason = "empty" },
                    consolidations = Array.Empty<DreamConsolidationDto>(), interviews = Array.Empty<InterviewRecordDto>() };
            CohortUpdated?.Invoke(Cohort);
        }

        public void EndLive()
        {
            if (savedCatalog == null) return;
            bundles.Clear();
            liveMemories.Clear();
            foreach (var pair in savedBundles) bundles[pair.Key] = pair.Value;
            Cohort = savedCatalog.cohort_manifest;
            Comparison = savedCatalog.cow_comparison_report;
            savedCatalog = null;
            savedBundles = null;
            CohortUpdated?.Invoke(Cohort);
        }

        public void ApplyCatalog(DreamCatalogDto catalog)
        {
            if (catalog?.cohort_manifest?.sentinels == null) return;
            Cohort = catalog.cohort_manifest;
            Comparison = catalog.cow_comparison_report;
            bundles.Clear();
            foreach (var pair in liveMemories)
            {
                EnsureSentinel(pair.Value.Profile);
                var bundle = GetAgent(pair.Key);
                if (bundle != null) MergeLiveMemories(bundle, pair.Value);
            }
            CohortUpdated?.Invoke(Cohort);
        }

        public AgentDreamBundleDto GetAgent(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (bundles.TryGetValue(id, out var bundle)) return bundle;
            var profile = Array.Find(Cohort?.sentinels ?? Array.Empty<SentinelProfileDto>(), p => p?.agent_id == id);
            if (profile == null || !id.All(c => char.IsLetterOrDigit(c) || c == '_')) return null;
            bundle = new AgentDreamBundleDto
            {
                agent_id = id, cohort_profile = profile,
                comparison = Comparison?.per_agent_comparisons?.FirstOrDefault(c => c.agent_id == id),
                consolidations = ReadFolder<DreamConsolidationDto>("consolidations", id, "dream_day*.json"),
                interviews = ReadFolder<InterviewRecordDto>("interviews", id, "interview_day*.json")
            };
            bundles[id] = bundle;
            return bundle;
        }

        public void ApplyBundle(AgentDreamBundleDto bundle)
        {
            if (string.IsNullOrEmpty(bundle?.agent_id)) return;
            if (liveMemories.TryGetValue(bundle.agent_id, out var memories)) MergeLiveMemories(bundle, memories);
            bundles[bundle.agent_id] = bundle;
            DreamUpdated?.Invoke(bundle);
        }

        public bool HasLiveRoleplayTrace(string agentId) =>
            !string.IsNullOrEmpty(agentId) && liveMemories.ContainsKey(agentId);

        public DreamConsolidationDto RecordRoleplayMemoryTrace(string residentAgentId, string residentNameZh, string roomId,
            RoleplayRole playerRole, string topicAnchorZh, string memoryExcerptZh, float moodDelta, float trustDelta, int day = 1)
        {
            if (string.IsNullOrEmpty(residentAgentId) || !residentAgentId.All(c => char.IsLetterOrDigit(c) || c == '_') ||
                string.IsNullOrWhiteSpace(memoryExcerptZh)) return null;

            var bundle = GetAgent(residentAgentId);
            if (!liveMemories.TryGetValue(residentAgentId, out var memories))
            {
                var sentinel = bundle?.cohort_profile ?? new SentinelProfileDto
                {
                    agent_id = residentAgentId, name = residentNameZh ?? residentAgentId, room_id = roomId, role = Role.resident,
                    persona_summary = topicAnchorZh
                };
                memories = new LiveMemories { Profile = sentinel };
                liveMemories.Add(residentAgentId, memories);
            }

            bool cohortChanged = EnsureSentinel(memories.Profile);
            bundle = bundle ?? new AgentDreamBundleDto { agent_id = residentAgentId, cohort_profile = memories.Profile };
            var previous = bundle.consolidations?.LastOrDefault(d => d.branch == "direction_a");
            int ordinal = (bundle.consolidations?.Length ?? 0) + 1;
            string id = $"roleplay_trace_{residentAgentId}_{ordinal}";
            while (bundle.consolidations != null && Array.Exists(bundle.consolidations, d => d?.dream_id == id))
                id = $"roleplay_trace_{residentAgentId}_{++ordinal}";
            string page = $"roleplay_day{day}.md";
            string role = playerRole == RoleplayRole.Caregiver ? "一线护工" : playerRole == RoleplayRole.VisitingFamily ? "探访家属" : "轮椅共情长辈";
            var record = new DreamConsolidationDto
            {
                schema_version = Cohort?.schema_version, dream_id = id, mode = "local", agent_id = residentAgentId,
                qoder_agent_id = memories.Profile.qoder_agent_id, day = day, branch = "local",
                parent_memory_store_id = previous?.new_memory_store_id ?? bundle.comparison?.direction_a_memory_store_id,
                new_memory_store_id = null, qoder_dream_status = "local_only",
                consolidated_at = DateTime.UtcNow.ToString("O"), diff_summary = memoryExcerptZh,
                before_excerpt = previous?.after_excerpt, after_excerpt = memoryExcerptZh, files_touched = new[] { page },
                memory_diff_hunks = new[]
                {
                    new DreamDiffHunkDto
                    {
                        file_path = page, removed_lines = Array.Empty<string>(), added_lines = new[]
                        {
                            memoryExcerptZh, $"{role} · {roomId} · {topicAnchorZh}",
                            FormattableString.Invariant($"情绪 {moodDelta:+0.00;-0.00;0.00} · 信任 {trustDelta:+0.00;-0.00;0.00}")
                        }
                    }
                }
            };
            memories.Records.Add(record);
            double boost = Math.Max(.35d, trustDelta * 3.2d);
            memories.SecurityBoost += boost;
            if (bundle.comparison != null && ReferenceEquals(bundle.comparison, memories.LastAppliedComparison))
                UpdateSenses(bundle.comparison, boost);
            ApplyBundle(bundle);
            if (cohortChanged) CohortUpdated?.Invoke(Cohort);
            return record;
        }

        private bool EnsureSentinel(SentinelProfileDto profile)
        {
            if (Cohort == null) Cohort = new CohortManifestDto();
            var sentinels = Cohort.sentinels ?? Array.Empty<SentinelProfileDto>();
            for (int i = 0; i < sentinels.Length; i++)
                if (sentinels[i]?.agent_id == profile.agent_id) return false;
            Cohort.sentinels = new SentinelProfileDto[sentinels.Length + 1];
            Array.Copy(sentinels, Cohort.sentinels, sentinels.Length);
            Cohort.sentinels[sentinels.Length] = profile;
            return true;
        }

        private void MergeLiveMemories(AgentDreamBundleDto bundle, LiveMemories memories)
        {
            bundle.cohort_profile = bundle.cohort_profile ?? memories.Profile;
            foreach (var record in memories.Records)
                if (bundle.consolidations == null || !Array.Exists(bundle.consolidations, d => d?.dream_id == record.dream_id))
                    bundle.consolidations = Merge(bundle.consolidations, record, d => d.dream_id);

            var latest = memories.Records[memories.Records.Count - 1];
            var comparison = bundle.comparison ?? new PerAgentComparisonDto
            {
                agent_id = bundle.agent_id, name = memories.Profile.name, role = Role.resident, archetype = memories.Profile.archetype
            };
            if (!ReferenceEquals(comparison, memories.LastAppliedComparison))
                UpdateSenses(comparison, memories.SecurityBoost);
            memories.LastAppliedComparison = comparison;
            comparison.direction_a_quote = latest.after_excerpt;
            comparison.direction_a_diff_summary = latest.diff_summary;
            comparison.direction_a_memory_store_id = latest.new_memory_store_id;
            bundle.comparison = comparison;

            if (Comparison == null) Comparison = new CowComparisonReportDto();
            Comparison.per_agent_comparisons = Merge(Comparison.per_agent_comparisons, comparison, d => d.agent_id);
        }

        private static void UpdateSenses(PerAgentComparisonDto comparison, double boost)
        {
            var a = comparison.day14_direction_a_senses ?? comparison.day14_baseline_senses;
            comparison.day14_direction_a_senses = new Senses6DDto
            {
                security = Math.Min(6d, (a?.security ?? 3d) + boost),
                belonging = Math.Min(6d, (a?.belonging ?? 3d) + boost),
                continuity = Math.Min(6d, (a?.continuity ?? 3d) + boost),
                purpose = a?.purpose ?? 3d, achievement = a?.achievement ?? 3d, significance = a?.significance ?? 3d
            };
            if (comparison.day14_baseline_senses == null)
                comparison.day14_baseline_senses = new Senses6DDto { security = 3d, belonging = 3d, continuity = 3d };
        }

        public void ApplyVisit(VisitStatusDto visit)
        {
            if (savedCatalog == null || string.IsNullOrEmpty(visit?.agent_id)) return;
            if (!bundles.TryGetValue(visit.agent_id, out var bundle)) return;
            if (visit.excerpt == null) visit.excerpt = bundle.visit?.excerpt;
            bundle.visit = visit;
            DreamUpdated?.Invoke(bundle);
        }

        public void ApplyUpdate(DreamUpdateDto update)
        {
            if (string.IsNullOrEmpty(update?.agent_id)) return;
            if (savedCatalog != null && update.branch != "live") return;
            var bundle = GetAgent(update.agent_id) ?? new AgentDreamBundleDto { agent_id = update.agent_id };
            if (update.branch == "live") bundle.visit = null;
            bundle.consolidations = Merge(bundle.consolidations, update.dream_record, d => d.dream_id);
            bundle.interviews = Merge(bundle.interviews, update.interview_record, i => i.interview_id);
            if (update.branch_comparison != null) bundle.comparison = update.branch_comparison;
            ApplyBundle(bundle);
        }

        private static T[] Merge<T>(T[] existing, T addition, Func<T, string> key) where T : class
        {
            var items = existing ?? Array.Empty<T>();
            return addition == null ? items : items.Where(item => item != null && key(item) != key(addition)).Concat(new[] { addition }).ToArray();
        }

        private T[] ReadFolder<T>(string group, string id, string pattern) where T : class
        {
            string path = Path.Combine(root, group, id);
            if (!Directory.Exists(path)) return Array.Empty<T>();
            return Directory.GetFiles(path, pattern).OrderBy(f => f, StringComparer.Ordinal)
                .Select(Read<T>).Where(item => item != null).ToArray();
        }

        private static T Read<T>(string file) where T : class
        {
            if (!File.Exists(file)) return null;
            try { return ContractJsonMapper.Read<T>(File.ReadAllText(file)); }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning("Unable to load memory artifact: " + ex.GetType().Name);
                return null;
            }
        }
    }
}
