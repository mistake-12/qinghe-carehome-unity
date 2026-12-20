using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using QingHeCareHome.Core;
using QingHeCareHome.Simulation;
using UnityEngine;

namespace QingHeCareHome.Bridge
{
    public sealed partial class CareHomeRuntimeService
    {
        private readonly SortedDictionary<int, SimulationFrameDto> receivedFrames = new SortedDictionary<int, SimulationFrameDto>();
        private readonly HashSet<int> recentTicks = new HashSet<int>();
        private readonly Queue<int> recentArrivals = new Queue<int>();
        private readonly Dictionary<string, TimelineAnchorDto> liveAnchors = new Dictionary<string, TimelineAnchorDto>();
        private readonly string sessionId = Guid.NewGuid().ToString("N");
        public TimelineRangeDto TimelineRange { get; private set; } = new TimelineRangeDto { anchors = Array.Empty<TimelineAnchorDto>() };
        public IReadOnlyList<TimelineAnchorDto> TimelineAnchors => TimelineRange.anchors;

        private void ResetTimeline(TraceMetadataDto meta)
        {
            liveAnchors.Clear();
            recentArrivals.Clear();
            recentTicks.Clear();
            int max = Math.Min(4320, Math.Max(360, meta.total_ticks - 1));
            IReadOnlyList<TimelineAnchorDto> anchors = source is OfflineSimulationSource offline ? offline.BuildTimelineAnchors(360, max) :
                source is ABMReplayLoader replay ? replay.Anchors : Array.Empty<TimelineAnchorDto>();
            TimelineRange = new TimelineRangeDto
            {
                min_tick = 360, max_tick = max, current_tick = CurrentFrame?.tick ?? 0,
                anchors = anchors.Where(a => a.tick >= 360 && a.tick <= max).OrderBy(a => a.tick).ToArray()
            };
            Events.RaiseTimelineAnchorsUpdated(TimelineRange);
        }

        private void ObserveTimeline(SimulationFrameDto frame)
        {
            TimelineRange.current_tick = frame.tick;
            if (ActiveMode != DataSourceMode.Live) return;
            receivedFrames[frame.tick] = frame;
            // Keep recent arrivals even when a server seek skips whole ranges of ticks.
            if (frame.tick % 48 != 0)
            {
                if (recentTicks.Add(frame.tick)) recentArrivals.Enqueue(frame.tick);
                if (recentArrivals.Count > 96)
                {
                    int expired = recentArrivals.Dequeue();
                    recentTicks.Remove(expired);
                    receivedFrames.Remove(expired);
                }
            }
            bool updated = false;
            foreach (var anchor in TimelineEvents.At(frame.tick, frame.events))
            {
                if (anchor.tick < TimelineRange.min_tick || anchor.tick > TimelineRange.max_tick) continue;
                updated |= !liveAnchors.ContainsKey(anchor.anchor_id);
                liveAnchors[anchor.anchor_id] = anchor;
            }
            if (!updated) return;
            TimelineRange.anchors = liveAnchors.Values.OrderBy(a => a.tick).ThenBy(a => a.anchor_id, StringComparer.Ordinal).ToArray();
            Events.RaiseTimelineAnchorsUpdated(TimelineRange);
        }

        public IReadOnlyList<SimulationFrameDto> GetHistorySlice(int upToTick, int maxPoints = 96)
        {
            if (source is OfflineSimulationSource offline) return offline.SampleHistorySlice(upToTick, maxPoints);
            if (source is ABMReplayLoader replay) return replay.History(upToTick, maxPoints);
            return TimelineEvents.Sample(receivedFrames.Values.TakeWhile(f => f.tick <= upToTick), maxPoints);
        }

        public void SeekNormalized(float t01)
        {
            if (float.IsNaN(t01)) return;
            Seek(Mathf.RoundToInt(Mathf.Lerp(TimelineRange.min_tick, TimelineRange.max_tick, t01)));
        }

        public void JumpToAnchor(string anchorId, bool focusRoom = true)
        {
            var anchor = TimelineAnchors.FirstOrDefault(a => a.anchor_id == anchorId);
            if (anchor == null) return;
            Seek(anchor.tick);
            if (focusRoom && !string.IsNullOrEmpty(anchor.room_id)) FocusRoom(anchor.room_id);
        }

        public IReadOnlyList<DreamRibbonNodeDto> GetDreamscapeNodes()
        {
            var nodes = new List<DreamRibbonNodeDto>();
            foreach (var sentinel in Cohort?.sentinels ?? Array.Empty<SentinelProfileDto>())
            {
                if (sentinel?.role != Role.resident) continue;
                var bundle = GetDream(sentinel.agent_id);
                var comparison = bundle?.comparison ?? Comparison?.per_agent_comparisons?.FirstOrDefault(p => p.agent_id == sentinel.agent_id);
                InterviewRecordDto Interview(string branch) => bundle?.interviews?.FirstOrDefault(i => i.day == 14 && i.branch == branch);
                var baseline = Interview("baseline");
                var direction = Interview("direction_a");
                var state = CurrentFrame?.agents?.FirstOrDefault(a => a.agent_id == sentinel.agent_id);
                var profile = Metadata?.agents_static?.FirstOrDefault(a => a.agent_id == sentinel.agent_id);
                string roomId = state?.room_id ?? profile?.home_room_id ?? sentinel.room_id;
                var room = RoomManifest?.rooms?.FirstOrDefault(r => r.room_id == roomId);
                int? b = comparison?.day14_baseline_ucla3 ?? baseline?.ucla3?.total;
                int? aScore = comparison?.day14_direction_a_ucla3 ?? direction?.ucla3?.total;
                double trust = (comparison?.day14_direction_a_senses?.security ?? direction?.senses_6d?.security ?? 0) -
                    (comparison?.day14_baseline_senses?.security ?? baseline?.senses_6d?.security ?? 0);
                nodes.Add(new DreamRibbonNodeDto
                {
                    agent_id = sentinel.agent_id, agent_name = state?.name ?? sentinel.name, room_id = roomId,
                    floor_index = state?.floor_index ?? room?.floor_index ?? 0, world_pos = state?.world_pos ?? room?.center,
                    trust_gain_01 = Math.Max(0, Math.Min(1, trust / 4)), loneliness_intensity_01 = state?.loneliness ?? Math.Max(0, Math.Min(1, ((b ?? 3) - 3) / 6.0)),
                    baseline_ucla3 = b, direction_a_ucla3 = aScore, baseline_quote_zh = comparison?.baseline_quote ?? baseline?.subjective_quote,
                    direction_a_quote_zh = bundle?.consolidations?.LastOrDefault(c => c.branch == "live")?.after_excerpt ?? comparison?.direction_a_quote ?? direction?.subjective_quote,
                    diff_summary_zh = bundle?.visit?.excerpt ?? bundle?.consolidations?.LastOrDefault(c => c.branch == "live")?.diff_summary ?? comparison?.direction_a_diff_summary ?? bundle?.consolidations?.LastOrDefault(c => c.branch == "direction_a")?.diff_summary,
                    narrative_divergence_zh = comparison?.narrative_divergence_summary
                });
            }
            return nodes;
        }

        public void SubmitLiveChoice(RoleplayDialogueChoiceDto choice, Action<RoleplayDialogueOutcomeDto> done)
        {
            var client = live;
            var meta = Metadata;
            if (client == null || source != client || State != ConnectionState.Connected || meta == null)
            {
                done?.Invoke(null);
                return;
            }
            if (string.IsNullOrEmpty(choice.request_id)) choice.request_id = Guid.NewGuid().ToString("N");
            choice.run_id = meta.run_id ?? "";
            choice.topic_chosen ??= "";
            choice.room_id ??= "";
            StartCoroutine(client.Rest.RoleplayDialogue(choice, result =>
            {
                bool branched = result != null && result.previous_run_id == choice.run_id &&
                    (meta == Metadata || result.run_id == Metadata?.run_id);
                if (client != live || (!branched && meta != Metadata) || result == null ||
                    result.request_id != choice.request_id || result.resident_agent_id != choice.resident_agent_id ||
                    (!branched && result.run_id != choice.run_id))
                {
                    done?.Invoke(null);
                    return;
                }
                // /state and WS frames are authoritative. Never re-apply the mood delta.
                LoadVisitMemory();
                if (done == null) Events.RaiseRoleplayDialogueResolved(result);
                else done(result);
            }, error => { Events.RaiseErrorRaised(error); done?.Invoke(null); }));
        }

        public RoleplayDialogueOutcomeDto SubmitRoleplayDialogue(RoleplayDialogueChoiceDto choice)
        {
            if (CurrentFrame == null || choice == null) return null;
            RoleplayDialogueOutcomeDto outcome;
            if (source is OfflineSimulationSource offline)
            {
                outcome = offline.ApplyRoleplayDialogue(choice);
                if (outcome != null) ResetTimeline(Metadata);
            }
            else if (source is ABMReplayLoader replay)
            {
                outcome = replay.ApplyDialogue(choice);
            }
            else
            {
                SubmitLiveChoice(choice, null);
                return null;
            }
            if (outcome == null) return null;
            try
            {
                var record = new Dictionary<string, object> { ["tick"] = CurrentFrame.tick, ["arm"] = Metadata.arm_id, ["mode"] = ActiveMode,
                    ["choice"] = choice, ["outcome"] = outcome };
                string path = Path.Combine(Application.persistentDataPath, "roleplay_" + sessionId + ".jsonl");
                File.AppendAllText(path, ContractJsonMapper.Write(record) + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException ||
                ex is NotSupportedException || ex is ArgumentException)
            {
                RaiseError("AUDIT_WRITE_FAILED", "本次对话已生效，日志未能保存。");
            }
            Events.RaiseRoleplayDialogueResolved(outcome);
            return outcome;
        }
    }
}
