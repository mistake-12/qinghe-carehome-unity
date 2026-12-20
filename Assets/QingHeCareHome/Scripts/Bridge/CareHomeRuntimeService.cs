using System;
using System.IO;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using QingHeCareHome.Core;
using QingHeCareHome.Simulation;
using UnityEngine;

namespace QingHeCareHome.Bridge
{
    [DefaultExecutionOrder(-500)]
    [DisallowMultipleComponent]
    public sealed partial class CareHomeRuntimeService : MonoBehaviour, ICareHomeRuntimeService
    {
        [SerializeField] private CareHomeRuntimeConfig config;
        public CareHomeEventBus Events { get; } = new CareHomeEventBus();
        public SimulationClock Clock { get; } = new SimulationClock();
        public RoomManifestDto RoomManifest { get; private set; }
        public QoderDreamStore Dreams { get; private set; }
        public CohortManifestDto Cohort => Dreams?.Cohort;
        public CowComparisonReportDto Comparison => Dreams?.Comparison;
        public TraceMetadataDto Metadata => source?.Metadata;
        public SimulationFrameDto CurrentFrame => source?.CurrentFrame;
        public bool IsPlaying => source?.IsPlaying ?? false;
        public float Speed => source?.Speed ?? 1;
        public DataSourceMode ActiveMode { get; private set; }
        public ConnectionState State { get; private set; }
        public ABMLiveClient Live => live;
        private readonly ConcurrentDictionary<string, TraceIndex> indexes = new ConcurrentDictionary<string, TraceIndex>(StringComparer.OrdinalIgnoreCase);
        private ISimulationDataSource source;
        private ABMLiveClient live;
        private Task<LocalPlaybackSource> loading;
        private CancellationTokenSource cancellation;
        private string arm, publishedArm, publishedRegime;
        private float speed;
        private bool triedReplay, ownsConfig;
        private DataSourceMode requestedMode;

        private void Awake()
        {
            if (config == null)
            {
                config = CareHomeRuntimeConfig.CreateRuntimeDefaults();
                ownsConfig = true;
            }
            speed = config.defaultSpeed;
            arm = config.defaultRegime == RegimeId.regime_2_stratified && config.defaultArm == ArmId.DirectionA_Full ? ArmId.R2_FieldStratified : config.defaultArm;
            RoomManifest = RoomManifestLoader.Load();
            var offline = new OfflineSimulationSource(RoomManifest,arm);
            Dreams = string.IsNullOrWhiteSpace(config.dreamsDirectory) ? new QoderDreamStore(offline.Metadata) : new QoderDreamStore(offline.Metadata, config.dreamsDirectory);
            Dreams.CohortUpdated += Events.RaiseCohortUpdated;
            Dreams.DreamUpdated += Events.RaiseDreamUpdated;
            Events.RaiseRoomManifestLoaded(RoomManifest);
            Events.RaiseCohortUpdated(Cohort);
            Activate(offline, DataSourceMode.Offline);
            offline.SetSpeed(speed);
            offline.Play();
            SetMode(config.mode);
        }

        private void Update()
        {
            live?.PumpMainThread(Time.unscaledDeltaTime);
            FinishLoad();
            if (source != live)
            {
                try { source?.PumpMainThread(Time.unscaledDeltaTime); }
                catch (Exception ex) when (ReplayFailure(ex)) { HandleReplayFailure(ex); }
            }
            Clock.Sync(CurrentFrame, IsPlaying, Speed);
        }

        public void SetMode(DataSourceMode mode)
        {
            CancelLoad();
            if (source != null && source == live) StartOffline();
            StopLive();
            triedReplay = false;
            requestedMode = mode;
            if (source == null || mode == DataSourceMode.Offline && ActiveMode != mode) StartOffline();
            if (mode == DataSourceMode.Live || mode == DataSourceMode.Auto)
            {
                try
                {
                    live = new ABMLiveClient(config.httpUrl, config.wsUrl);
                    live.ExpectedManifestVersion = RoomManifest.schema_version;
                    live.ConnectionChanged += OnConnection;
                    live.DreamReceived += Dreams.ApplyUpdate;
                    live.ErrorRaised += Events.RaiseErrorRaised;
                    ChangeState(ConnectionState.Connecting);
                }
                catch (ArgumentException ex)
                {
                    RaiseError("VALIDATION_ERROR", ex.Message);
                    Fallback();
                }
            }
            else if (mode == DataSourceMode.Replay) StartReplay();
            else ChangeState(ConnectionState.Disconnected);
        }

        private void OnConnection(ConnectionState state)
        {
            if (state == ConnectionState.Connected)
            {
                CancelLoad();
                triedReplay = false;
                Activate(live, DataSourceMode.Live, false);
                ChangeState(state);
                // MetadataChanged selects the correct live memory stream.
            }
            else if (state == ConnectionState.Fallback) Fallback();
            else ChangeState(state);
        }

        private void Fallback()
        {
            ChangeState(ConnectionState.Fallback);
            if (!triedReplay && ActiveMode != DataSourceMode.Replay) StartReplay();
        }

        private void StartOffline()
        {
            var next = new OfflineSimulationSource(RoomManifest,arm);
            if (CurrentFrame?.arm_id == arm && CurrentFrame.tick > 0) next.Seek(CurrentFrame.tick);
            next.SetSpeed(speed);
            if (source == null || IsPlaying) next.Play();
            Activate(next, DataSourceMode.Offline);
        }

        private void StartReplay()
        {
            CancelLoad();
            triedReplay = true;
            var paths = ABMReplayLoader.SearchPaths(config.replayDirectory);
            var target = arm;
            cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            bool recoverLive = source != null && source == live;
            int lastTick = CurrentFrame?.arm_id == target ? CurrentFrame.tick : 0;
            loading = Task.Run<LocalPlaybackSource>(() =>
            {
                try { return new ABMReplayLoader(paths, target, token, indexes, RoomManifest.schema_version); }
                catch (Exception ex) when (recoverLive && (ex is IOException || ex is InvalidDataException || ex is FormatException || ex is UnauthorizedAccessException))
                {
                    var fallback = new OfflineSimulationSource(RoomManifest,target);
                        int restoreTick = Math.Min(lastTick, fallback.Metadata.total_ticks - 1);
                        for (int tick = 0; tick < restoreTick; tick += 240)
                    {
                        token.ThrowIfCancellationRequested();
                            fallback.Seek(Math.Min(restoreTick, tick + 240));
                    }
                    return fallback;
                }
            }, token);
            if (requestedMode == DataSourceMode.Replay) ChangeState(ConnectionState.Connecting);
        }

        private void FinishLoad()
        {
            if (loading == null || !loading.IsCompleted) return;
            var task = loading;
            loading = null;
            cancellation.Dispose();
            cancellation = null;
            try
            {
                var next = task.GetAwaiter().GetResult();
                if (next is ABMReplayLoader && CurrentFrame?.arm_id == next.Metadata.arm_id) next.Seek(CurrentFrame.tick);
                next.SetSpeed(speed);
                if (IsPlaying) next.Play();
                Activate(next, next is ABMReplayLoader ? DataSourceMode.Replay : DataSourceMode.Offline);
                ChangeState(requestedMode == DataSourceMode.Replay && ActiveMode == DataSourceMode.Replay ? ConnectionState.Disconnected : ConnectionState.Fallback);
            }
            catch (Exception ex)
            {
                if (!(ex is FileNotFoundException) || requestedMode == DataSourceMode.Replay)
                    RaiseError("REPLAY_UNAVAILABLE", ex.Message);
                if (ActiveMode != DataSourceMode.Offline || Metadata?.arm_id != arm) StartOffline();
                ChangeState(ConnectionState.Fallback);
            }
        }

        private void CancelLoad()
        {
            if (loading == null) return;
            var cts = cancellation;
            cts.Cancel();
            loading.ContinueWith(task =>
            {
                if (task.Status == TaskStatus.RanToCompletion) task.Result.Dispose();
                else if (task.IsFaulted) task.Exception.Handle(_ => true);
                cts.Dispose();
            }, TaskScheduler.Default);
            cancellation = null;
            loading = null;
        }

        private void Activate(ISimulationDataSource next, DataSourceMode mode, bool publish = true)
        {
            if (!ReferenceEquals(next, source))
            {
                Events.RaiseTimelineSeek(next.CurrentFrame?.tick ?? 0);
                Detach();
                source = next;
                source.MetadataChanged += OnMetadata;
                source.FrameUpdated += OnFrame;
            }
            ActiveMode = mode;
            if (mode != DataSourceMode.Live) lastMemoryTick = -1;
            if (publish) { OnMetadata(next.Metadata); OnFrame(next.CurrentFrame); }
        }

        private void Detach()
        {
            if (source == null) return;
            source.MetadataChanged -= OnMetadata;
            source.FrameUpdated -= OnFrame;
            if (source != live) source.Dispose();
            source = null;
        }

        private void StopLive()
        {
            if (live == null) return;
            if (source == live) Detach();
            live.Dispose();
            live = null;
        }

        private string memoryRun;
        private int lastMemoryTick = -1, memoryQuery;
        private void LoadVisitMemory()
        {
            var client = live;
            if (client == null || source != client) return;
            int query = ++memoryQuery;
            StartCoroutine(client.Rest.Memories(data =>
            {
                if (query != memoryQuery || live != client || data?.run_id != Metadata?.run_id) return;
                foreach (var update in data.records ?? Array.Empty<DreamUpdateDto>()) Dreams.ApplyUpdate(update);
                foreach (var visit in data.visits ?? Array.Empty<VisitStatusDto>()) Dreams.ApplyVisit(visit);
                foreach (var failure in data.failures ?? Array.Empty<VisitStatusDto>()) Dreams.ApplyVisit(failure);
            }, Events.RaiseErrorRaised));
        }

        private void OnMetadata(TraceMetadataDto meta)
        {
            if (meta == null) return;
            if (ActiveMode == DataSourceMode.Live && !string.IsNullOrEmpty(meta.run_id))
            {
                if (memoryRun != meta.run_id)
                {
                    memoryRun = meta.run_id;
                    Dreams.BeginLive(meta);
                }
                LoadVisitMemory();
            }
            else if (memoryRun != null)
            {
                memoryRun = null;
                Dreams.EndLive();
            }
            receivedFrames.Clear();
            ResetTimeline(meta);
            arm = meta.arm_id;
            Events.RaiseMetadataChanged(meta);
            if (publishedArm != arm) { publishedArm = arm; Events.RaiseArmChanged(arm); }
            if (publishedRegime != meta.regime_id) { publishedRegime = meta.regime_id; Events.RaiseRegimeChanged(meta.regime_id); }
        }

        private void OnFrame(SimulationFrameDto frame)
        {
            if (frame == null) return;
            if (ActiveMode == DataSourceMode.Live && memoryRun != null)
            {
                bool rewind = frame.tick < lastMemoryTick;
                if (rewind) Dreams.BeginLive(Metadata);
                if (rewind || frame.tick - lastMemoryTick > 1 || frame.minute_of_day == 1439)
                    LoadVisitMemory();
                lastMemoryTick = frame.tick;
            }
            ObserveTimeline(frame);
            Clock.Sync(frame, IsPlaying, Speed);
            Events.RaiseFrameUpdated(frame);
        }

        private void ChangeState(ConnectionState value)
        {
            if (State == value) return;
            State = value;
            Events.RaiseConnectionStateChanged(value);
        }

        private void RaiseError(string code, string message) => Events.RaiseErrorRaised(new BridgeErrorDto { code = code, message = message });

        public void Play() { source?.Play(); Clock.Sync(CurrentFrame, IsPlaying, Speed); }
        public void Pause() { source?.Pause(); Clock.Sync(CurrentFrame, IsPlaying, Speed); }
        public void Step(int ticks = 1)
        {
            try { source?.Step(ticks); }
            catch (Exception ex) when (ReplayFailure(ex)) { HandleReplayFailure(ex); }
        }

        public void Seek(int tick)
        {
            Events.RaiseTimelineSeek(tick);
            try { source?.Seek(tick); }
            catch (Exception ex) when (ReplayFailure(ex)) { HandleReplayFailure(ex); }
        }

        private bool ReplayFailure(Exception ex) => ActiveMode == DataSourceMode.Replay &&
            (ex is IOException || ex is InvalidDataException || ex is FormatException || ex is UnauthorizedAccessException || ex is ArgumentNullException);

        private void HandleReplayFailure(Exception ex)
        {
            RaiseError("REPLAY_UNAVAILABLE", ex.Message);
            StartOffline();
            ChangeState(ConnectionState.Fallback);
        }
        public void SetSpeed(float value)
        {
            source?.SetSpeed(value);
            speed = Speed;
            Clock.Sync(CurrentFrame, IsPlaying, speed);
        }

        public void SwitchArm(string armId)
        {
            if (!ArmId.IsKnown(armId)) { RaiseError("UNKNOWN_ARM", "Unknown experimental arm."); return; }
            if (ActiveMode == DataSourceMode.Replay || loading != null)
            {
                arm = armId;
                StartReplay();
            }
            else source?.SwitchArm(armId);
        }

        public void SwitchRegime(string regimeId)
        {
            if (ActiveMode == DataSourceMode.Live) live.SwitchRegime(regimeId);
            else if (regimeId == RegimeId.regime_1_scarcity) SwitchArm(ArmId.DirectionA_Full);
            else if (regimeId == RegimeId.regime_2_stratified) SwitchArm(ArmId.R2_FieldStratified);
            else RaiseError("VALIDATION_ERROR", "Unknown regime.");
        }

        public AgentDreamBundleDto GetDream(string agentId) => Dreams?.GetAgent(agentId);
        public void RequestDreamDiff(string agentId, int day = 14)
        {
            if (ActiveMode == DataSourceMode.Live)
            {
                LoadVisitMemory();
                if (GetDream(agentId) is AgentDreamBundleDto current) Events.RaiseDreamUpdated(current);
            }
            else if (GetDream(agentId) is AgentDreamBundleDto bundle) Events.RaiseDreamUpdated(bundle);
        }

        public void SelectAgent(string id) => Events.RaiseAgentSelected(id);
        public void HoverRoom(string id) => Events.RaiseRoomHovered(id);
        public void FocusRoom(string id) => Events.RaiseRoomFocusRequested(id);

        private void OnDestroy()
        {
            CancelLoad();
            StopLive();
            Detach();
            if (Dreams != null)
            {
                Dreams.CohortUpdated -= Events.RaiseCohortUpdated;
                Dreams.DreamUpdated -= Events.RaiseDreamUpdated;
            }
            Events.ClearAllSubscribers();
            if (ownsConfig) Destroy(config);
        }
    }
}
