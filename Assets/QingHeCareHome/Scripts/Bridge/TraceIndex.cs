using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using QingHeCareHome.Core;

namespace QingHeCareHome.Bridge
{
    internal sealed class TraceIndex
    {
        private readonly string file;
        private readonly DateTime modified;
        private readonly long size;
        internal bool IsCurrent
        {
            get
            {
                var info = new FileInfo(file);
                return info.Exists && info.Length == size && info.LastWriteTimeUtc == modified;
            }
        }
        private readonly List<long> offsets = new List<long>();
        private bool regular = true;
        private readonly List<int> ticks = new List<int>();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        internal TraceMetadataDto Metadata { get; }
        internal readonly List<TimelineAnchorDto> Anchors = new List<TimelineAnchorDto>();
        private readonly Dictionary<int, SimulationFrameDto> sampledFrames = new Dictionary<int, SimulationFrameDto>();

        internal IReadOnlyList<SimulationFrameDto> History(int upToTick, int maxPoints)
        {
            int end = ticks.BinarySearch(upToTick);
            if (end < 0) end = ~end - 1;
            int count = Math.Min(end + 1, maxPoints);
            if (count <= 0) return Array.Empty<SimulationFrameDto>();
            var frames = new SimulationFrameDto[count];
            for (int i = 0; i < count; i++)
            {
                int tick = ticks[count == 1 ? end : (int)((long)i * end / (count - 1))];
                if (!sampledFrames.TryGetValue(tick, out frames[i]))
                {
                    if (sampledFrames.Count >= 512) sampledFrames.Clear();
                    frames[i] = sampledFrames[tick] = Read(tick);
                }
            }
            return frames;
        }

        internal int LastTick => ticks[ticks.Count - 1];

        internal static TraceMetadataDto Header(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var reader = new StreamReader(stream, Utf8, false))
            {
                var metadata = ContractJsonMapper.Read<TraceMetadataDto>(reader.ReadLine());
                if (metadata?.type != "metadata" || !RoomManifestLoader.Accepts(metadata.schema_version) || !RoomManifestLoader.Accepts(metadata.room_manifest_version)) throw new InvalidDataException("Invalid replay metadata.");
                return metadata;
            }
        }

        internal TraceIndex(string path, CancellationToken token)
        {
            file = path;
            var info = new FileInfo(file);
            size = info.Length;
            modified = info.LastWriteTimeUtc;
            Metadata = Header(path);
            // Keep only offsets and actual tick IDs. Exporters may sample irregularly and include Chinese text.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
            using (var line = new MemoryStream())
            {
                var block = new byte[65536];
                long offset = 0, lineStart = 0;
                int count;
                while ((count = stream.Read(block, 0, block.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    int start = 0;
                    for (int i = 0; i < count; i++)
                    {
                        if (block[i] != 10) continue;
                        line.Write(block, start, i - start);
                        if (lineStart != 0) IndexLine(line, lineStart);
                        line.SetLength(0);
                        lineStart = offset + i + 1;
                        start = i + 1;
                    }
                    line.Write(block, start, count - start);
                    offset += count;
                }
                if (lineStart != 0 && line.Length > 0) IndexLine(line, lineStart);
            }
            if (ticks.Count == 0) throw new InvalidDataException("Replay contains no frames.");
        }

        private void IndexLine(MemoryStream line, long offset)
        {
            // Fast path for the standard exporter prefix. An alternative key order uses the full decoder.
            var buffer = line.GetBuffer();
            int length = checked((int)line.Length);
            var prefix = Encoding.ASCII.GetString(buffer, 0, Math.Min(length, 128));
            var match = TickPrefix.Match(prefix);
            int tick;
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out tick))
                tick = Frame(Utf8.GetString(buffer, 0, length)).tick;
            if (tick < 0 || (ticks.Count > 0 && tick <= LastTick)) throw new InvalidDataException("Replay ticks must increase.");
            if (ticks.Count != 0 && tick - LastTick != Metadata.sample_interval_ticks) regular = false;
            if (tick >= 360 && tick <= 4320)
            {
                var frame = Frame(Utf8.GetString(buffer, 0, length));
                Anchors.AddRange(TimelineEvents.At(tick, frame.events));
            }
            offsets.Add(offset);
            ticks.Add(tick);
        }

        private static readonly Regex TickPrefix = new Regex(
            "^\\s*\\{\\s*\"type\"\\s*:\\s*\"frame\"\\s*,\\s*\"tick\"\\s*:\\s*(\\d+)\\s*,", RegexOptions.CultureInvariant);

        private static SimulationFrameDto Frame(string json)
        {
            var frame = ContractJsonMapper.Read<SimulationFrameDto>(json);
            if (frame?.type != "frame" || frame.agents == null || frame.rooms == null || frame.conservation == null)
                throw new InvalidDataException("Invalid replay frame.");
            return frame;
        }

        internal SimulationFrameDto Read(int targetTick)
        {
            int position = regular && Metadata.sample_interval_ticks > 0
                ? Math.Max(0, Math.Min(ticks.Count - 1, (targetTick - ticks[0]) / Metadata.sample_interval_ticks))
                : ticks.BinarySearch(targetTick);
            if (position < 0) position = Math.Max(0, ~position - 1);
            using (var stream = File.OpenRead(file))
            {
                stream.Position = offsets[position];
                using (var reader = new StreamReader(stream, Utf8, false)) return Frame(reader.ReadLine());
            }
        }
    }
}
