using System;
using System.Collections.Generic;
using System.Linq;
using QingHeCareHome.Core;

namespace QingHeCareHome.Simulation
{
    public sealed partial class OfflineSimulationSource
    {
        // The shared stream retains the platform's seeded Random sequence; each checkpoint
        // needs only a cursor. Replaying a prefix never advances the generator twice.
        private sealed class ReplayRandom : Random
        {
            private readonly Random generator;
            private readonly List<double> samples = new List<double>();
            public int Cursor;
            public ReplayRandom(int seed) { generator = new Random(seed); }
            public override double NextDouble()
            {
                if (Cursor == samples.Count) samples.Add(generator.NextDouble());
                return samples[Cursor++];
            }
        }

        private sealed class Checkpoint
        {
            public int Tick, Elapsed, Cursor;
            public string Shift;
            public OfflineMetrics Metrics;
            public TwinElevatorController Lifts;
            public OfflineResident[] Residents;
            public Dictionary<string, OfflineStaff[]> Rosters;
            public SimulationEventDto[] Events;

            public Checkpoint Copy()
            {
                var copy = (Checkpoint)MemberwiseClone();
                copy.Metrics = Metrics.Copy();
                copy.Lifts = Lifts.Copy(out var tickets);
                var people = Residents.ToDictionary(r => r, r => r.Copy(copy.Lifts, tickets));
                copy.Residents = Residents.Select(r => people[r]).ToArray();
                copy.Rosters = Rosters.ToDictionary(p => p.Key,
                    p => p.Value.Select(s => s.Copy(people, copy.Lifts, tickets)).ToArray());
                return copy;
            }
        }

        private readonly SortedList<int, Checkpoint> checkpoints = new SortedList<int, Checkpoint>();
        private readonly SortedList<int, SimulationFrameDto> history = new SortedList<int, SimulationFrameDto>();
        private readonly List<TimelineAnchorDto> timeline = new List<TimelineAnchorDto>();
        private int indexedThrough;

        private Checkpoint Capture() => new Checkpoint
        {
            Tick = tick, Elapsed = elapsed, Cursor = random.Cursor, Shift = SimulationClock.ShiftAt(tick % 1440),
            Metrics = metrics, Lifts = lifts, Residents = residents, Rosters = rosters, Events = events.ToArray()
        }.Copy();

        private void Restore(Checkpoint saved)
        {
            var state = saved.Copy();
            tick = state.Tick;
            elapsed = state.Elapsed;
            random.Cursor = state.Cursor;
            metrics = state.Metrics;
            lifts = state.Lifts;
            residents = state.Residents;
            rosters = state.Rosters;
            active = rosters[state.Shift];
            events.Clear();
            events.AddRange(state.Events);
        }

        private void MoveTo(int target)
        {
            if (baseline == null)
            {
                while (tick < target) Advance();
                return;
            }
            int low = 0, high = checkpoints.Count - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (checkpoints.Keys[middle] <= target) low = middle;
                else high = middle - 1;
            }
            var nearest = checkpoints.Values[low];
            if (target < tick || nearest.Tick > tick) Restore(nearest);
            while (tick < target)
            {
                Advance();
                if (tick > indexedThrough) IndexTick();
            }
        }

        private void IndexTick()
        {
            indexedThrough = tick;
            if (tick % (tick <= 4320 ? 12 : 48) == 0) checkpoints[tick] = Capture();
            if (tick % 48 == 0) history[tick] = BuildFrame();
            timeline.AddRange(TimelineEvents.At(tick, events));
        }

        public IReadOnlyList<TimelineAnchorDto> BuildTimelineAnchors(int minTick = 360, int maxTick = 4320)
        {
            if (maxTick < minTick) return Array.Empty<TimelineAnchorDto>();
            if (indexedThrough < Math.Min(maxTick, LastTick))
            {
                var saved = Capture();
                MoveTo(Math.Min(maxTick, LastTick));
                Restore(saved);
            }
            return timeline.Where(a => a.tick >= minTick && a.tick <= maxTick).ToArray();
        }

        public IReadOnlyList<SimulationFrameDto> SampleHistorySlice(int upToTick, int maxPoints = 96)
        {
            if (maxPoints <= 0 || upToTick < 0) return Array.Empty<SimulationFrameDto>();
            int end = Math.Min(LastTick, upToTick);
            var saved = tick == end ? null : Capture();
            MoveTo(end);
            var last = history.TryGetValue(end, out var exact) ? exact : BuildFrame();
            if (saved != null) Restore(saved);
            return TimelineEvents.Sample(history.Values.TakeWhile(f => f.tick < end).Append(last), maxPoints);
        }

        public RoleplayDialogueOutcomeDto ApplyRoleplayDialogue(RoleplayDialogueChoiceDto choice)
        {
            var resident = Array.Find(residents, r => r.Profile.agent_id == choice?.resident_agent_id);
            if (resident == null) return null;
            var state = resident.Snapshot();
            var outcome = DialogueEffects.Apply(choice, state, resident.Profile);
            if (outcome == null) return null;
            resident.Agitation = state.agitation.Value;
            resident.Loneliness = state.loneliness.Value;
            // Editing a past tick starts a new branch at that exact tick.
            while (checkpoints.Keys[checkpoints.Count - 1] > tick) checkpoints.RemoveAt(checkpoints.Count - 1);
            while (history.Count > 0 && history.Keys[history.Count - 1] > tick) history.RemoveAt(history.Count - 1);
            timeline.RemoveAll(a => a.tick > tick);
            indexedThrough = tick;
            checkpoints[tick] = Capture();
            history[tick] = BuildFrame();
            Publish(history[tick]);
            return outcome;
        }
    }
}
