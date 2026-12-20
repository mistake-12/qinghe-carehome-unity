using System;
using System.Collections.Generic;
using QingHeCareHome.Core;

namespace QingHeCareHome.Bridge
{
    public sealed class ABMLiveClient : ISimulationDataSource
    {
        private readonly BridgeSocket socket;
        internal string ExpectedManifestVersion { get; set; }
        public TraceMetadataDto Metadata { get; private set; }
        public SimulationFrameDto CurrentFrame { get; private set; }
        public bool IsPlaying { get; private set; }
        public float Speed { get; private set; } = 1;
        public BridgeRest Rest { get; }
        public event Action<TraceMetadataDto> MetadataChanged;
        public event Action<SimulationFrameDto> FrameUpdated;
        public event Action<ConnectionState> ConnectionChanged;
        public event Action<DreamUpdateDto> DreamReceived;
        public event Action<BridgeErrorDto> ErrorRaised;

        public ABMLiveClient(string httpUrl = "http://127.0.0.1:8765", string wsUrl = "ws://127.0.0.1:8765/ws")
        {
            Rest = new BridgeRest(httpUrl);
            socket = new BridgeSocket(LocalBridgeEndpoint.Validate(wsUrl, "ws"));
        }

        public void PumpMainThread(float deltaSeconds = 0)
        {
            for (int i = 0; i < 32 && socket.TryReceive(out string text); i++)
            {
                if (text == "@fallback") { ConnectionChanged?.Invoke(ConnectionState.Fallback); continue; }
                if (text == "@reconnecting") { ConnectionChanged?.Invoke(ConnectionState.Reconnecting); continue; }
                try { Dispatch(ContractJsonMapper.Read<WsServerEnvelopeDto>(text)); }
                catch (Exception ex) when (ex is FormatException || ex is KeyNotFoundException || ex is InvalidCastException || ex is ArgumentException)
                {
                    ErrorRaised?.Invoke(new BridgeErrorDto { code = "VALIDATION_ERROR", message = "Invalid bridge envelope." });
                    if (Metadata == null) ConnectionChanged?.Invoke(ConnectionState.Fallback);
                }
            }
        }

        private void Dispatch(WsServerEnvelopeDto envelope)
        {
            var data = envelope?.payload ?? throw new FormatException();
            switch (envelope.type)
            {
                case "hello":
                case "arm_changed":
                    var meta = ContractJsonMapper.ConvertValue<TraceMetadataDto>(data["metadata"]);
                    var initial = ContractJsonMapper.ConvertValue<SimulationFrameDto>(data["initial_frame"]);
                    if (!RoomManifestLoader.Accepts(meta?.schema_version) || !RoomManifestLoader.Accepts(meta.room_manifest_version) || initial?.agents == null) throw new FormatException();
                    if (ExpectedManifestVersion != null && (meta.room_manifest_version != ExpectedManifestVersion ||
                        (RoomManifestLoader.LoadedSha256 != null && RoomManifestLoader.LoadedSha256 != meta.manifest_sha256)))
                    {
                        ErrorRaised?.Invoke(new BridgeErrorDto { code="LAYOUT_MISMATCH", message="Live trace and loaded room manifest use different floor plans." });
                        ConnectionChanged?.Invoke(ConnectionState.Fallback);
                        return;
                    }
                    Metadata = meta;
                    CurrentFrame = initial;
                    if (data.TryGetValue("is_playing", out var playing)) IsPlaying = ContractJsonMapper.ConvertValue<bool>(playing);
                    if (data.TryGetValue("speed", out var speed)) Speed = (float)ContractJsonMapper.ConvertValue<double>(speed);
                    if (envelope.type == "hello") ConnectionChanged?.Invoke(ConnectionState.Connected);
                    MetadataChanged?.Invoke(meta);
                    FrameUpdated?.Invoke(initial);
                    break;
                case "frame":
                    var frame = ContractJsonMapper.ConvertValue<SimulationFrameDto>(data);
                    if (frame.agents == null || frame.rooms == null || frame.conservation == null) throw new FormatException();
                    CurrentFrame = frame;
                    FrameUpdated?.Invoke(frame);
                    break;
                case "dream_update": DreamReceived?.Invoke(ContractJsonMapper.ConvertValue<DreamUpdateDto>(data)); break;
                case "error": ErrorRaised?.Invoke(ContractJsonMapper.ConvertValue<BridgeErrorDto>(data)); break;
            }
        }

        private bool Send(string op, Dictionary<string, object> payload = null)
        {
            bool queued = socket.Send(ContractJsonMapper.Write(new WsClientEnvelopeDto
            {
                op = op, req_id = Guid.NewGuid().ToString("N"), payload = payload ?? new Dictionary<string, object>()
            }));
            if (!queued) ErrorRaised?.Invoke(new BridgeErrorDto { code = "DISCONNECTED", message = "Local bridge is disconnected." });
            return queued;
        }

        public void SwitchArm(string armId) => Send("set_arm", new Dictionary<string, object> { ["arm_id"] = armId, ["seed"] = Metadata?.seed ?? 1000, ["reset"] = true });
        public void SwitchRegime(string regimeId) => Send("set_regime", new Dictionary<string, object> { ["regime_id"] = regimeId });
        public void SetParams(Dictionary<string, object> values) => Send("set_params", values);
        public void Play() { if (Send("play", new Dictionary<string, object> { ["speed"] = Speed })) IsPlaying = true; }
        public void Pause() { if (Send("pause")) IsPlaying = false; }
        public void Step(int ticks = 1)
        {
            if (ticks < 1 || ticks > 1440) throw new ArgumentOutOfRangeException(nameof(ticks));
            Send("step", new Dictionary<string, object> { ["ticks"] = ticks });
        }
        public void Seek(int tick) => Send("seek", new Dictionary<string, object> { ["tick"] = Math.Max(0, tick) });
        public void SetSpeed(float speed)
        {
            if (float.IsNaN(speed) || float.IsInfinity(speed)) throw new ArgumentOutOfRangeException(nameof(speed));
            speed = Math.Max(0.25f, Math.Min(60, speed));
            if (Send("set_speed", new Dictionary<string, object> { ["speed"] = speed })) Speed = speed;
        }
        public void RequestDreamDiff(string agentId, int day = 14) => Send("request_dream_diff", new Dictionary<string, object>
        {
            ["agent_id"] = agentId, ["compare_branches"] = new[] { "baseline", "direction_a" }, ["day"] = day
        });
        public void Dispose() { socket.Dispose(); Rest.Dispose(); }
    }
}
