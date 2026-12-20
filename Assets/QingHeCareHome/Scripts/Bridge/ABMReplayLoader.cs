using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using QingHeCareHome.Core;
using QingHeCareHome.Simulation;
using UnityEngine;

namespace QingHeCareHome.Bridge
{
    public sealed class ABMReplayLoader : LocalPlaybackSource
    {
        private readonly string[] roots;
        private readonly ConcurrentDictionary<string, TraceIndex> cache;
        private TraceIndex index;
        private int cursor;
        private readonly List<(int tick, string agent, double mood, double loneliness, double agitation)> conversations =
            new List<(int, string, double, double, double)>();
        private readonly string expectedVersion;

        public ABMReplayLoader(string overridePath = null, string armId = ArmId.DirectionA_Full)
            : this(SearchPaths(overridePath), armId, CancellationToken.None) { }

        public static ABMReplayLoader OpenDirectory(string path, string armId = ArmId.DirectionA_Full) =>
            new ABMReplayLoader(new[] { Path.GetFullPath(path) }, armId, CancellationToken.None);

        internal ABMReplayLoader(string[] paths, string armId, CancellationToken token, ConcurrentDictionary<string, TraceIndex> indexes = null, string expectedVersion = null)
        {
            this.expectedVersion = expectedVersion;
            cache = indexes ?? new ConcurrentDictionary<string, TraceIndex>(StringComparer.OrdinalIgnoreCase);
            roots = paths;
            Load(armId, token);
        }

        // Resolve Unity properties on the main thread before building an index in a background task.
        internal static string[] SearchPaths(string configured)
        {
            var roots = new List<string>();
            if (!string.IsNullOrWhiteSpace(configured)) roots.Add(Path.GetFullPath(configured));
            roots.Add(Path.Combine(Application.streamingAssetsPath, "QingHeCareHome"));
    #if UNITY_EDITOR
            for (var dir = Directory.GetParent(Application.dataPath); dir != null; dir = dir.Parent)
                roots.Add(Path.Combine(dir.FullName, "porbeagle", "outputs", "unity_bridge"));
    #endif
            return roots.Distinct().ToArray();
        }

        internal IReadOnlyList<TimelineAnchorDto> Anchors => index.Anchors;
        internal IReadOnlyList<SimulationFrameDto> History(int upToTick, int maxPoints)
        {
            var history = index.History(upToTick, maxPoints);
            if (conversations.Count == 0) return history;
            return history.Select(f => f.tick < conversations[0].tick ? f : WithDialogues(index.Read(f.tick))).ToArray();
        }

        internal RoleplayDialogueOutcomeDto ApplyDialogue(RoleplayDialogueChoiceDto choice)
        {
            var frame = WithDialogues(index.Read(cursor));
            var resident = frame.agents.FirstOrDefault(a => a.agent_id == choice?.resident_agent_id);
            var profile = Metadata.agents_static?.FirstOrDefault(a => a.agent_id == choice?.resident_agent_id);
            double agitation = resident?.agitation ?? 0;
            var outcome = DialogueEffects.Apply(choice, resident, profile);
            if (outcome == null) return null;
            conversations.RemoveAll(c => c.tick > frame.tick);
            conversations.Add((frame.tick, resident.agent_id, outcome.mood_delta, outcome.loneliness_delta, outcome.new_agitation - agitation));
            Seek(cursor);
            return outcome;
        }

        private SimulationFrameDto WithDialogues(SimulationFrameDto frame)
        {
            static double Clip(double value) => Math.Max(0, Math.Min(1, value));
            double lonelinessChange = 0;
            foreach (var edit in conversations)
            {
                if (edit.tick > frame.tick) break;
                var resident = Array.Find(frame.agents, a => a.agent_id == edit.agent);
                if (resident == null) continue;
                double before = resident.loneliness ?? 0;
                resident.mood = Clip(resident.mood + edit.mood);
                resident.agitation = Clip((resident.agitation ?? 0) + edit.agitation);
                resident.loneliness = Clip(before + edit.loneliness);
                lonelinessChange += resident.loneliness.Value - before;
            }
            if (lonelinessChange != 0 && frame.kpis != null)
                frame.kpis.mean_loneliness += lonelinessChange / Math.Max(1, frame.agents.Count(a => a.role == Role.resident));
            return frame;
        }

        protected override int LastTick => index.LastTick;
        public override void SwitchArm(string armId) => Load(armId, CancellationToken.None);

        private void Load(string armId, CancellationToken token)
        {
            if (string.IsNullOrEmpty(armId) || !armId.All(c => char.IsLetterOrDigit(c) || c == '_'))
                throw new ArgumentException("Invalid arm identifier.");
            foreach (var root in roots)
            {
                foreach (var file in Candidates(root, armId))
                {
                    token.ThrowIfCancellationRequested();
                    if (!File.Exists(file)) continue;
                    if (!cache.TryGetValue(file, out var next) || !next.IsCurrent)
                    {
                        var header = TraceIndex.Header(file);
                        if (header.arm_id != armId || expectedVersion != null && (header.room_manifest_version != expectedVersion || RoomManifestLoader.LoadedSha256 != null && header.manifest_sha256 != RoomManifestLoader.LoadedSha256)) continue;
                        next = new TraceIndex(file, token);
                        cache[file] = next;
                    }
                    if (next.Metadata.arm_id != armId || expectedVersion != null && next.Metadata.room_manifest_version != expectedVersion) continue;
                    var frame = next.Read(0);
                    conversations.Clear();
                    index = next;
                    Metadata = next.Metadata;
                    cursor = frame.tick;
                    PublishMetadata();
                    Publish(frame);
                    return;
                }
            }
            throw new FileNotFoundException("No matching replay for " + armId);
        }

        private static IEnumerable<string> Candidates(string root, string arm)
        {
            bool direct = string.Equals(Path.GetExtension(root), ".jsonl", StringComparison.OrdinalIgnoreCase);
            if (direct) yield return root;
            string folder = direct ? Path.GetDirectoryName(root) : root;
            string indexPath = Path.Combine(folder, "bridge_manifest.json");
            if (File.Exists(indexPath))
            {
                var manifest = ContractJsonMapper.Read<BridgeManifestDto>(File.ReadAllText(indexPath));
                foreach (var entry in manifest.traces ?? Array.Empty<BridgeManifestEntryDto>())
                {
                    if (entry.arm_id == arm && entry.file != null && Path.GetFileName(entry.file) == entry.file &&
                        entry.file.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)) yield return Path.Combine(folder, entry.file);
                }
            }
            yield return Path.Combine(folder, "replay_trace_" + arm + ".jsonl");
            yield return Path.Combine(folder, "replay_trace.jsonl");
        }

        public override void Step(int ticks = 1)
        {
            if (ticks < 1 || ticks > 1440) throw new ArgumentOutOfRangeException(nameof(ticks));
            Seek(Math.Min(LastTick, cursor + ticks));
        }

        public override void Seek(int tick)
        {
            cursor = Math.Max(0, Math.Min(LastTick, tick));
            Publish(WithDialogues(index.Read(cursor)));
        }
    }
}
