using System.Collections.Generic;
using System;
using QingHeCareHome.Core;
using UnityEngine;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Subscribes to ICareHomeRuntimeService.Events and drives all 3D World components:
    /// WardDioramaAssembler, DioramaLightingController, DioramaCameraController,
    /// and DioramaInteractionEffects. Zero simulation logic inside World layer.
    /// </summary>
    public sealed class WorldBridgeBinder : MonoBehaviour
    {
        [SerializeField] private MonoBehaviour _runtimeServiceBehaviour = null;
        [SerializeField] private WardDioramaAssembler _assembler = null;
        [SerializeField] private DioramaCameraController _cameraController = null;
        [SerializeField] private DioramaLightingController _lightingController = null;
        [SerializeField] private DioramaInteractionEffects _interactionEffects = null;
        [SerializeField] private MetropolisEmpathySpectacleController _spectacleController = null;

        public MetropolisEmpathySpectacleController SpectacleController => _spectacleController;

        private readonly List<RoomDynamicState> _dynamicRoomBuffer = new List<RoomDynamicState>(32);

        private ICareHomeRuntimeService _runtime;
        private WeatherAtmosphereController weather;
        private AmbientSoundscapeController soundscape;
        private RoleplayController roleplay;
        private DreamscapeTheaterController theater;
        private CinemaDirectorController cinema;
        private Camera viewCamera;
        private ExperienceMode experience;
        [System.NonSerialized] private bool _subscribed;

        private T Resolve<T>() where T : Component => FindObjectOfType<T>() ?? gameObject.AddComponent<T>();

        private void BindWorldSystems()
        {
            if (!_assembler) _assembler=FindObjectOfType<WardDioramaAssembler>();
            if (!_cameraController) _cameraController=FindObjectOfType<DioramaCameraController>();
            if (!_lightingController) _lightingController=FindObjectOfType<DioramaLightingController>();
            if (!_interactionEffects) _interactionEffects=FindObjectOfType<DioramaInteractionEffects>();
            var library = _assembler ? _assembler.GetComponent<WardAssetLibrary>() : null;
            if (!library) library = FindObjectOfType<WardAssetLibrary>();
            _assembler?.ResolveMissingDependencies(library,_cameraController,_lightingController,_interactionEffects);
            viewCamera=_cameraController ? _cameraController.ControlledCamera : Camera.main;
            weather=Resolve<WeatherAtmosphereController>();
            soundscape=Resolve<AmbientSoundscapeController>();
            roleplay=Resolve<RoleplayController>();
            theater=Resolve<DreamscapeTheaterController>();
            cinema=Resolve<CinemaDirectorController>();
            var cityRenderer = Resolve<InfiniteWhiteCityRenderer>();
            cityRenderer.Initialize(library);
            if (cityRenderer != null)
            {
                WardLayoutBuilder.ConfigureLookDev(library ? library.LookDevMaterialMap : null);
                WardLayoutBuilder.EnsureBuiltInStandardMaterials(cityRenderer.gameObject, library);
            }
            if (!_spectacleController)
            {
                _spectacleController = FindObjectOfType<MetropolisEmpathySpectacleController>()
                    ?? (cityRenderer != null
                        ? cityRenderer.gameObject.AddComponent<MetropolisEmpathySpectacleController>()
                        : gameObject.AddComponent<MetropolisEmpathySpectacleController>());
            }
            _spectacleController?.Configure(_runtime, cityRenderer, _assembler, _lightingController, theater, roleplay);
            weather.SetLightingController(_lightingController);
            weather.OnWeatherChanged+=WeatherChanged;
            _runtime.Events.ExperienceModeChanged+=ExperienceChanged;
            experience=roleplay.IsActive ? ExperienceMode.EmbodiedRoleplay : theater.IsActive ? ExperienceMode.QoderDreamscape :
                cinema.IsTourActive ? ExperienceMode.CinemaTour : ExperienceMode.Diorama;
            ExperienceChanged(experience);
            WeatherChanged(weather.ActiveWeather);
        }
        private void WeatherChanged(WeatherPreset preset)
        {
            _lightingController?.SetWeatherMood(preset);
            soundscape?.SetWeather(preset);
            _runtime?.Events.RaiseWeatherChanged(preset);
        }
        private void ExperienceChanged(ExperienceMode mode)
        {
            experience=mode;
            if (_interactionEffects) _interactionEffects.DioramaPickingEnabled = mode == ExperienceMode.Diorama;
        }
        private bool _hasAssembled;

        public FloorRouteGraph FloorRouteGraph { get; private set; }
        public FurnitureSlotRegistry FurnitureSlotRegistry { get; private set; }
        public TwinElevatorController TwinElevatorController { get; private set; }
        private bool HasRuntime => _runtime != null && !(_runtime is UnityEngine.Object obj && obj == null);
        public float ActivePlaybackSpeed => HasRuntime ? _runtime.Speed : 1;
        public WardDioramaAssembler Assembler => _assembler;
        public ICareHomeRuntimeService Runtime => HasRuntime ? _runtime : null;
        internal readonly Dictionary<string,AgentStateDto> Samples = new Dictionary<string,AgentStateDto>();
        private readonly HashSet<string> previous = new HashSet<string>();
        private int lastTick = -1;
        private bool seek;
        private float manualStepSeconds;
        internal static readonly Dictionary<WardDioramaAssembler,WorldBridgeBinder> Owners = new Dictionary<WardDioramaAssembler,WorldBridgeBinder>();

        private void Update()
        {
            if (HasRuntime && soundscape)
                soundscape.SetExperienceContext(experience,_runtime.CurrentFrame?.minute_of_day ?? 720,viewCamera ? viewCamera.transform.position.y : 0);
            if (!HasRuntime || TwinElevatorController == null || _assembler == null) return;
            float dt=Time.unscaledDeltaTime;
            float speed=ActivePlaybackSpeed;
            if (!_runtime.IsPlaying)
            {
                dt=Math.Min(dt,manualStepSeconds/Math.Max(.01f,ActivePlaybackSpeed));
                manualStepSeconds=Math.Max(0,manualStepSeconds-dt*ActivePlaybackSpeed);
            }
            else manualStepSeconds=0;
            bool manualRide = roleplay && roleplay.IsUsingElevator;
            TwinElevatorController.Advance(manualRide ? Time.unscaledDeltaTime : dt*speed);
            foreach (var cab in TwinElevatorController.Cabs)
                _assembler.SetElevatorCabHeight(cab.Spec.shaft_index,cab.WorldY,cab.DoorOpen01);
            foreach (var pair in _assembler.Agents)
            {
                if (pair.Value == null) continue;
                if (!Samples.ContainsKey(pair.Key))
                {
                    // A floor cutaway can reveal a cached presenter from the previous shift.
                    if (pair.Value.gameObject.activeSelf) pair.Value.gameObject.SetActive(false);
                    continue;
                }
                if (manualRide && pair.Value.HasElevatorTicket) pair.Value.Advance(Time.unscaledDeltaTime,1f);
                else pair.Value.Advance(dt,speed);
                // LateUpdate resolves visibility after this frame's floor animation and UI events.
            }
        }

        private void LateUpdate()
        {
            if (_assembler == null) return;
            foreach (var pair in _assembler.Agents)
            {
                var presenter = pair.Value;
                if (presenter == null) continue;
                bool visible = Samples.ContainsKey(pair.Key) && _assembler.IsFloorVisible(presenter.VisualFloorIndex);
                if (presenter.gameObject.activeSelf != visible) presenter.gameObject.SetActive(visible);
                if (Samples.ContainsKey(pair.Key)) presenter.RefreshVisualPosition();
            }
        }

        private void OnDestroy() { if (_assembler != null) Owners.Remove(_assembler); }
        private void HandleSeek(int tick)
        {
            seek = true;
            manualStepSeconds = 0;
            roleplay?.InterruptElevatorForSeek();
        }

        private void OnEnable()
        {
            TryBind();
        }

        private void Start()
        {
            TryBind();
        }

        private void OnDisable()
        {
            Unbind();
        }

        public void Configure(
            ICareHomeRuntimeService runtime,
            WardDioramaAssembler assembler,
            DioramaCameraController cameraController,
            DioramaLightingController lightingController,
            DioramaInteractionEffects interactionEffects)
        {
            Unbind();
            if (!ReferenceEquals(_runtime,runtime) || _assembler != assembler) _hasAssembled=false;
            _runtime = runtime;
            _assembler = assembler;
            _cameraController = cameraController;
            _lightingController = lightingController;
            _interactionEffects = interactionEffects;
            TryBind();
        }

        public void SetActiveFloor(int floorIndex)
        {
            if (_assembler != null) _assembler.SetActiveFloor(floorIndex);
        }

        private void TryBind()
        {
            if (_subscribed)
            {
                return;
            }

            if (!HasRuntime && _runtimeServiceBehaviour != null)
            {
                _runtime = _runtimeServiceBehaviour as ICareHomeRuntimeService;
            }

            if (!HasRuntime)
            {
                MonoBehaviour[] all = FindObjectsOfType<MonoBehaviour>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] is ICareHomeRuntimeService found)
                    {
                        _runtime = found;
                        break;
                    }
                }
            }

            if (!HasRuntime || _runtime.Events == null)
            {
                return;
            }

            BindWorldSystems();
            _runtime.Events.RoomManifestLoaded += HandleRoomManifestLoaded;
            _runtime.Events.TimelineSeek += HandleSeek;
            _runtime.Events.FrameUpdated += HandleFrameUpdated;
            _runtime.Events.ArmChanged += HandleArmChanged;
            _runtime.Events.AgentSelected += HandleAgentSelected;
            _runtime.Events.RoomFocusRequested += HandleRoomFocusRequested;

            if (_interactionEffects != null)
            {
                _interactionEffects.OnRoomHovered += HandleWorldRoomHovered;
                _interactionEffects.OnRoomClicked += HandleWorldRoomClicked;
                _interactionEffects.OnAgentClicked += HandleWorldAgentClicked;
            }

            _subscribed = true;

            if (_runtime.RoomManifest != null && !_hasAssembled)
            {
                HandleRoomManifestLoaded(_runtime.RoomManifest);
            }

            if (_runtime.CurrentFrame != null)
            {
                ApplyFrame(_runtime.CurrentFrame, true);
            }
        }

        private void Unbind()
        {
            if (!_subscribed)
            {
                return;
            }

            if (HasRuntime && _runtime.Events != null)
            {
                _runtime.Events.ExperienceModeChanged -= ExperienceChanged;
                _runtime.Events.RoomManifestLoaded -= HandleRoomManifestLoaded;
                _runtime.Events.TimelineSeek -= HandleSeek;
                _runtime.Events.FrameUpdated -= HandleFrameUpdated;
                _runtime.Events.ArmChanged -= HandleArmChanged;
                _runtime.Events.AgentSelected -= HandleAgentSelected;
                _runtime.Events.RoomFocusRequested -= HandleRoomFocusRequested;
            }

            if (_interactionEffects != null)
            {
                _interactionEffects.OnRoomHovered -= HandleWorldRoomHovered;
                _interactionEffects.OnRoomClicked -= HandleWorldRoomClicked;
                _interactionEffects.OnAgentClicked -= HandleWorldAgentClicked;
            }

            if (weather) weather.OnWeatherChanged-=WeatherChanged;
            _subscribed = false;
        }

        private void HandleRoomManifestLoaded(RoomManifestDto manifest)
        {
            if (manifest == null || _assembler == null)
            {
                return;
            }

            Owners[_assembler] = this;
            FloorRouteGraph = new FloorRouteGraph(manifest);
            TwinElevatorController = new TwinElevatorController(manifest);
            FurnitureSlotRegistry = new FurnitureSlotRegistry(manifest);
            Samples.Clear(); previous.Clear(); lastTick=-1;
            _assembler.AssembleFromManifest(manifest);
            weather?.ConfigureSanctuaryBounds(_assembler.FootprintBounds,_assembler.FloorCount * WardSpatialConstants.FloorHeightMeters);
            _hasAssembled = true;
        }

        private void HandleFrameUpdated(SimulationFrameDto frame)
        {
            if (frame == null) return;
            ApplyFrame(frame, seek || lastTick < 0 || frame.tick < lastTick);
            seek=false;
        }

        private void HandleArmChanged(string armId)
        {
            if (HasRuntime && _runtime.CurrentFrame != null)
            {
                ApplyFrame(_runtime.CurrentFrame, true);
            }
        }

        private void HandleAgentSelected(string agentId)
        {
            if (string.IsNullOrEmpty(agentId))
            {
                if (_interactionEffects != null) _interactionEffects.SetSelectedAgent(null);
                if (_cameraController != null) _cameraController.ClearAgentFollow();
                return;
            }

            Transform agentTf = _assembler != null ? _assembler.GetAgentTransform(agentId) : null;
            if (_interactionEffects != null) _interactionEffects.SetSelectedAgent(agentTf);
            if (agentTf != null)
            {
                if (_cameraController != null) _cameraController.FocusAgent(agentTf);
            }
        }

        private void HandleRoomFocusRequested(string roomId)
        {
            if (string.IsNullOrEmpty(roomId))
            {
                return;
            }

            if (_cameraController != null) _cameraController.FocusRoom(roomId);
            if (_interactionEffects != null) _interactionEffects.PulseRoomHighlight(roomId);
        }

        private void HandleWorldRoomHovered(string roomId)
        {
            if (HasRuntime) _runtime.HoverRoom(roomId);
        }

        private void HandleWorldRoomClicked(string roomId)
        {
            if (!string.IsNullOrEmpty(roomId))
            {
                if (HasRuntime) _runtime.FocusRoom(roomId);
            }
        }

        private void HandleWorldAgentClicked(string agentId)
        {
            if (!string.IsNullOrEmpty(agentId))
            {
                if (HasRuntime) _runtime.SelectAgent(agentId);
            }
        }

        private void ApplyFrame(SimulationFrameDto frame, bool snapAgents)
        {
            if (frame == null)
            {
                return;
            }

            if (_lightingController != null) _lightingController.ApplyTimeOfDay(frame.minute_of_day);
            if (_assembler != null) _assembler.SyncRoomStates(frame.rooms, _dynamicRoomBuffer);
            if (snapAgents) manualStepSeconds=0;
            else if (HasRuntime && !_runtime.IsPlaying && lastTick>=0)
                manualStepSeconds+=Math.Max(0,frame.tick-lastTick);
            lastTick=frame.tick;
            previous.Clear();
            foreach (var id in Samples.Keys) previous.Add(id);
            Samples.Clear();
            foreach (var dto in frame.agents ?? Array.Empty<AgentStateDto>())
                if (dto?.agent_id != null) Samples[dto.agent_id]=dto;
            foreach (var id in previous)
                if (snapAgents || !Samples.ContainsKey(id))
                {
                    FurnitureSlotRegistry?.Release(id);
                    if (_assembler != null && _assembler.Agents.TryGetValue(id,out var old) && old != null) old.ClearJourney();
                }
            if (_assembler != null)
            {
                _assembler.SyncAgents(frame.agents, snapAgents);
                // Restored passengers may reposition a cab during SyncAgents. Commit
                // the new pose before rendering even when the playback clock is paused.
                if (snapAgents && TwinElevatorController != null)
                    foreach (var cab in TwinElevatorController.Cabs)
                        _assembler.SetElevatorCabHeight(cab.Spec.shaft_index,cab.WorldY,cab.DoorOpen01);
            }
        }
    }
}
