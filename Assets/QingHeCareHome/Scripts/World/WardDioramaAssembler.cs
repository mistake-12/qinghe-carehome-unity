using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace QingHeCareHome.World
{
    public enum FloorCutawayMode
    {
        AllFloors = 0,
        SingleFloorCutaway = 1
    }

    public enum FloorViewMode
    {
        FullBuilding = 0,
        SoloFloor = 1,
        StackedCutaway = 2,
        ExplodedDeck = 3
    }

    [Serializable]
    public readonly struct FloorDisplayInfo
    {
        public readonly int FloorIndex;
        public readonly string FloorCode;
        public readonly string LabelZh;
        public readonly float YOffsetMeters;

        public FloorDisplayInfo(int floorIndex, string floorCode, string labelZh, float yOffsetMeters)
        {
            FloorIndex = floorIndex;
            FloorCode = floorCode;
            LabelZh = labelZh;
            YOffsetMeters = yOffsetMeters;
        }
    }

    /// <summary>
    /// Assembles the 4-floor U-shaped Courtyard QingHe CareHome architectural maquette from
    /// RoomManifestDto and Blender FBXs, manages smooth damped floor cutaway transitions
    /// (AllFloors / 1F–4F), travertine plinth, roof parapet, animated twin elevator cabs,
    /// grounded furniture & character AO contact shadows, and room/lighting bindings.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class WardDioramaAssembler : MonoBehaviour
    {
        private bool autoFrontWallHalfDrop;
        public bool AutoFrontWallHalfDrop
        {
            get => autoFrontWallHalfDrop;
            set => SetAutoFrontWallHalfDrop(value);
        }
        public event Action<bool> OnAutoFrontWallHalfDropChanged;
        public void SetAutoFrontWallHalfDrop(bool enabled)
        {
            if (enabled == autoFrontWallHalfDrop) return;
            autoFrontWallHalfDrop = enabled;
            if (_floorLayers.TryGetValue(_selectedFloorIndex, out var floor) &&
                (_viewMode == FloorViewMode.SoloFloor || _viewMode == FloorViewMode.StackedCutaway))
                UpdateSectionShellVisibility(floor);
            UpdateArchitectureVisibility();
            OnAutoFrontWallHalfDropChanged?.Invoke(enabled);
        }
        public bool PaperLanternMode { get; private set; }
        public float PaperLanternBlend { get; private set; }
        public void SetPaperLanternMode(bool enabled, float blend01)
        {
            bool changed = PaperLanternMode != enabled;
            PaperLanternMode = enabled;
            PaperLanternBlend = Mathf.Clamp01(blend01);
            if (changed) UpdateArchitectureVisibility();
        }

        public const int AllFloorsIndex = -1;

        private const float CutawayLiftMeters = 4.20f;
        
        private const float ExplodedFloorSpacingY = 11.50f;
        private const float ExplodedDrawerSlideX = -9.50f;
        private const float ExplodedDrawerSlideZ = -6.80f;
        
        private const float FloorAnimSmoothTime = 0.21f;
        private const float HiddenDeactivateEpsilon = 0.38f;

        [SerializeField] private WardAssetLibrary _assetLibrary = null;
        [SerializeField] private DioramaCameraController _cameraController = null;
        [SerializeField] private DioramaLightingController _lightingController = null;
        [SerializeField] private DioramaInteractionEffects _interactionEffects = null;

        public event Action<FloorViewMode, int> OnFloorViewModeChanged;
        public event Action<FloorCutawayMode, int> OnFloorCutawayChanged;
        public event Action OnManifestAssembled;

        internal sealed class SectionSurface
        {
            public Renderer Renderer;
            public Material[] Original;
            public Material[] Dithered;
            public bool UsingDither;
            public bool HasFixtureProperties;
            public int Direction;
        }

        [NonSerialized] private readonly Dictionary<Material, Material> ditherVariants = new Dictionary<Material, Material>();
        private SectionSurface[] CaptureSectionSurfaces(FloorLayerRig layer)
        {
            var renderers = layer.Root.GetComponentsInChildren<Renderer>(true);
            var result = new List<SectionSurface>(renderers.Length);
            var shader = _assetLibrary ? _assetLibrary.StylizedGouacheLitShader : Shader.Find("QingHe/StylizedGouacheLit");
            for (int i = 0; i < renderers.Length; ++i)
            {
                var renderer = renderers[i];
                Transform surfaceTransform = renderer.transform;
                if (renderer.forceRenderingOff || surfaceTransform == layer.ContactShadowsRoot
                    || (layer.MergedWholeShellRoot && surfaceTransform.IsChildOf(layer.MergedWholeShellRoot.transform))
                    || (layer.MergedOpenCutawayShellRoot && surfaceTransform.IsChildOf(layer.MergedOpenCutawayShellRoot.transform))) continue;
                var slots = renderer.sharedMaterials;
                var surface = new SectionSurface
                {
                    Renderer = renderer,
                    Original = slots,
                    Direction = layer.Facades.TryGetValue(renderer, out int direction) ? direction : -1,
                    HasFixtureProperties = renderer.HasPropertyBlock()
                };
                for (int k = 0; shader && shader.isSupported && k < slots.Length; ++k)
                {
                    var mat = slots[k];
                    if (!mat || mat.HasProperty("_WallFadeAlpha") || mat.shader.name == "QingHe/ContactShadow") continue;
                    if (!ditherVariants.TryGetValue(mat,out var variant))
                    {
                        variant = new Material(mat) { shader = shader, enableInstancing = true };
                        ditherVariants.Add(mat,variant);
                    }
                    if (surface.Dithered == null) surface.Dithered = (Material[])slots.Clone();
                    surface.Dithered[k] = variant;
                }
                result.Add(surface);
            }
            return result.ToArray();
        }

        internal sealed class FloorLayerRig
        {
            public int FloorIndex;
            public FloorDisplayInfo Info;
            public GameObject Root;
            public Transform ContactShadowsRoot;
            public readonly List<ContactShadow> ContactShadows = new List<ContactShadow>();
            public readonly List<Renderer> UnbatchedIndoorRenderers = new List<Renderer>();
            public readonly List<StaticSource> StaticIndoorProps = new List<StaticSource>();
            public readonly List<StaticSource> StaticConservatoryProps = new List<StaticSource>();
            public GameObject MergedPropsRoot;
            public GameObject MergedConservatoryPropsRoot;
            public Transform Shell;
            public GameObject MergedRoot;
            [NonSerialized] public GameObject MergedWholeShellRoot;
            [NonSerialized] public GameObject MergedOpenCutawayShellRoot;
            [NonSerialized] public GameObject MergedStackedCutawayShellRoot;
            [NonSerialized] public GameObject MergedCumulativeLowerShellRoot;
            public bool IndoorRenderersCulled;
            public readonly List<GameObject> UpperFacadeObjects = new List<GameObject>(4);
            public SectionSurface[] Surfaces;
            public readonly Dictionary<Renderer,int> Facades = new Dictionary<Renderer,int>();
            public readonly float[] FrontAlpha = {1,1,1,1};
            public float Fade = 1f;
            public bool RefreshSurfaces = true;
            public readonly List<GameObject> SolidFacades = new List<GameObject>();
            public readonly List<GameObject> InteriorTops = new List<GameObject>();
            public float BaseY;
            public Vector3 CurrentPos;
            public Vector3 TargetPos;
            public Vector3 Velocity;
            public bool TargetVisible;
        }

        private sealed class ElevatorCabRig
        {
            public int ShaftIndex;
            public Transform Root;
            public Transform DoorL;
            public Transform DoorR;
            public Vector3 DoorLClosedPos;
            public Vector3 DoorRClosedPos;
            public Vector3 BaseXZ;
            public float CurrentY;
            public float TargetY;
            public float DoorOpen01;
            public Light CabLight;
        }

        [NonSerialized] private readonly Dictionary<string, WardRoomVisualRig> _roomRigs = new Dictionary<string, WardRoomVisualRig>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly Dictionary<string, RoomLayoutSpec> _roomLayouts = new Dictionary<string, RoomLayoutSpec>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly Dictionary<string, CharacterMotionPresenter> _agents = new Dictionary<string, CharacterMotionPresenter>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly HashSet<string> _seenAgentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly List<CharacterMotionPresenter> _agentPresenters = new List<CharacterMotionPresenter>(40);
        private const int MaxGouacheArraySlices = 96;
        [NonSerialized] private readonly List<Mesh> _generatedArchitectureMeshes = new List<Mesh>();
        [NonSerialized] private Material _uberSolidGouacheMat;
        [NonSerialized] private Material _uberFoliageArrayMat;
        [NonSerialized] private Texture2DArray _gouacheTexArray;
        [NonSerialized] private RenderTexture _gouacheArrayBlitRt;
        [NonSerialized] private readonly Dictionary<Texture, int> _gouacheTexSlices = new Dictionary<Texture, int>();
        [NonSerialized] private readonly InstancedPropBatcher _propBatcher = new InstancedPropBatcher();
        [NonSerialized] private readonly Matrix4x4[] _agentShadowMatrices = new Matrix4x4[128];
        [NonSerialized] private MaterialPropertyBlock _agentShadowProperties;
        [NonSerialized] private Mesh _agentShadowMesh;
        [NonSerialized] private GameObject _canonicalBuildingMergedRoot;
        [NonSerialized] private Camera _cachedCamera;
        [NonSerialized] private Func<int, Vector3> _cachedGetFloorOffsetDelegate;
        [NonSerialized] private Func<int, bool> _cachedIsFloorVisibleDelegate;
        [NonSerialized] private Func<int, float> _cachedGetFloorYOffsetDelegate;
        [NonSerialized] private Action<int> _cachedOnExplodedFloorClickedDelegate;
        [NonSerialized] private bool _anyFloorMoving;
        [NonSerialized] private int _lastSubmittedFrame = -1;
        private static readonly int WallFadeAlphaId = Shader.PropertyToID("_WallFadeAlpha");
        [NonSerialized] private readonly Dictionary<int, FloorLayerRig> _floorLayers = new Dictionary<int, FloorLayerRig>();
        [NonSerialized] private readonly List<FloorDisplayInfo> _floorInfos = new List<FloorDisplayInfo>(4);
        [NonSerialized] private readonly List<ElevatorCabRig> _elevatorCabs = new List<ElevatorCabRig>(2);

        [NonSerialized] private Transform _architectureRoot;
        [NonSerialized] private Transform _plinthRoot;
        [NonSerialized] private Transform _campusRoot;
        [NonSerialized] private Transform _soloStageRoot;
        [NonSerialized] private Transform _elevatorsRoot;
        [NonSerialized] private Transform _agentsRoot;


        [NonSerialized] private FloorLayerRig _roofParapetRig;
        [NonSerialized] private RoomManifestDto _manifest;
        private Bounds _footprintBounds = new Bounds(
            new Vector3(0f, 6.4f, 0.6f),
            new Vector3(72f, 12.8f, 52f));
        private Bounds _campusBounds = new Bounds(
            new Vector3(0f, 6.4f, 0.0f),
            new Vector3(104f, 14.0f, 84f));
        private float _floorHeightMeters = WardSpatialConstants.FloorHeightMeters;
        private float _plinthBottomY = -1.25f;

        [NonSerialized] private Material _fallbackFloorMat;
        [NonSerialized] private Material _fallbackWallMat;
        [NonSerialized] private Material _fallbackAccentMat;
        [NonSerialized] private Material _contactShadowMat;

        private FloorViewMode _viewMode = FloorViewMode.FullBuilding;
        private int _selectedFloorIndex = 0;

        public IReadOnlyDictionary<string, WardRoomVisualRig> RoomRigs => _roomRigs;
        public IReadOnlyDictionary<string, RoomLayoutSpec> RoomLayouts => _roomLayouts;
        public IReadOnlyDictionary<string, CharacterMotionPresenter> Agents => _agents;
        public RoomManifestDto CurrentManifest => _manifest;
        public IReadOnlyList<FloorDisplayInfo> Floors => _floorInfos;
        public Bounds FootprintBounds => _footprintBounds;
        public Bounds CampusBounds => _campusBounds;

        public int FloorCount => Math.Max(1, _floorInfos.Count);
        public FloorViewMode ActiveViewMode => _viewMode;
        public int SelectedFloorIndex => _selectedFloorIndex;
        public FloorCutawayMode CutawayMode => _viewMode == FloorViewMode.FullBuilding
            ? FloorCutawayMode.AllFloors
            : FloorCutawayMode.SingleFloorCutaway;
        public bool IsAllFloors => _viewMode == FloorViewMode.FullBuilding || _viewMode == FloorViewMode.ExplodedDeck;
        public int ActiveFloorIndex => _viewMode == FloorViewMode.FullBuilding ? AllFloorsIndex : _selectedFloorIndex;
        public int ActiveFloorNumber => _viewMode == FloorViewMode.FullBuilding ? 0 : (_selectedFloorIndex + 1);
        public int LowestVisibleFloorIndex => 0;
        public int HighestVisibleFloorIndex => (_viewMode == FloorViewMode.FullBuilding || _viewMode == FloorViewMode.ExplodedDeck)
            ? (FloorCount - 1)
            : _selectedFloorIndex;

        [NonSerialized] private MaterialPropertyBlock surfaceBlock;
        private static readonly Vector3[] Directions = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
        [NonSerialized] private Vector3 toCamera;
        private void Update()
        {
            if (!_cameraController || !_cameraController.ExternalCameraControl) HandleFloorKeyboardShortcuts();
            Camera cam = GetRenderCamera();
            if (cam) toCamera = Vector3.ProjectOnPlane(-cam.transform.forward, Vector3.up).normalized;

            float dt = Time.unscaledDeltaTime;
            UpdateFloorViewAnimation(dt);
            UpdateSealedMacroIndoorOcclusion(cam);
            UpdateArchitectureVisibility();
            if (_anyFloorMoving) _lightingController?.UpdateAnimatedLightOffsets(_cachedGetFloorOffsetDelegate ??= GetFloorCurrentWorldOffset);
            _lightingController?.RefreshBedsideLampBudget(cam, _anyFloorMoving);
            UpdateElevatorCabs(dt);
        }

        private void OnDestroy()
        {
            if (_cameraController && _cameraController.PresetSectionRequested == SelectPresetSection) _cameraController.PresetSectionRequested = null;
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowDistance = 320f;
            _lightingController?.SetTightSingleCascadeShadowResolution(false);
            DestroyGeneratedArchitectureMeshes();
            ReleaseGouacheArrayBlitRt();
            WardLayoutBuilder.SafeDestroy(_uberSolidGouacheMat);
            WardLayoutBuilder.SafeDestroy(_uberFoliageArrayMat);
            WardLayoutBuilder.SafeDestroy(_uberGlassConservatoryMat);
            WardLayoutBuilder.SafeDestroy(_gouacheTexArray);
            _gouacheTexSlices.Clear();
            WardLayoutBuilder.SafeDestroy(_agentShadowMesh);
            WardLayoutBuilder.SafeDestroy(skylightGlass);
            WardLayoutBuilder.SafeDestroy(skylightMesh);
            foreach (var material in ditherVariants.Values) WardLayoutBuilder.SafeDestroy(material);
            WardLayoutBuilder.SafeDestroy(_fallbackFloorMat);
            WardLayoutBuilder.SafeDestroy(_fallbackWallMat);
            WardLayoutBuilder.SafeDestroy(_fallbackAccentMat);
            WardLayoutBuilder.SafeDestroy(_contactShadowMat);
        }

        internal void ResolveMissingDependencies(WardAssetLibrary library,DioramaCameraController cameraController,
            DioramaLightingController lightingController,DioramaInteractionEffects effects)
        {
            ConfigureDependencies(_assetLibrary ? _assetLibrary : library,_cameraController ? _cameraController : cameraController,
                _lightingController ? _lightingController : lightingController,_interactionEffects ? _interactionEffects : effects);
        }

        public void ConfigureDependencies(
            WardAssetLibrary library,
            DioramaCameraController cameraController,
            DioramaLightingController lightingController,
            DioramaInteractionEffects interactionEffects)
        {
            _assetLibrary = library;
            WardLayoutBuilder.ConfigureLookDev(library ? library.LookDevMaterialMap : null);
            _cameraController = cameraController;
            _cachedCamera = cameraController ? cameraController.ControlledCamera : null;
            _lightingController = lightingController;
            _interactionEffects = interactionEffects;

            if (_assetLibrary != null)
            {
                _cameraController?.SetPostFxShader(_assetLibrary.PostFxShader);
                _lightingController?.SetCycloramaShader(_assetLibrary.CycloramaShader);
            }

            if (_cameraController) _cameraController.PresetSectionRequested = SelectPresetSection;
            _cameraController?.SetLightingController(_lightingController);
            _cameraController?.SetFloorOffsetResolver(_cachedGetFloorOffsetDelegate ??= GetFloorCurrentWorldOffset);
            _interactionEffects?.SetFloorResolvers(_cachedIsFloorVisibleDelegate ??= IsFloorVisible,
                _cachedGetFloorYOffsetDelegate ??= GetFloorYOffset, _cachedGetFloorOffsetDelegate ??= GetFloorCurrentWorldOffset,
                _cachedOnExplodedFloorClickedDelegate ??= OnExplodedFloorClicked);
        }

        private void SelectPresetSection(int index, bool immediate)
        {
            if (!_floorLayers.ContainsKey(index)) return;
            var mode = _viewMode == FloorViewMode.SoloFloor ? FloorViewMode.SoloFloor : FloorViewMode.StackedCutaway;
            if (_viewMode != mode || _selectedFloorIndex != index) SetViewMode(mode,index,immediate);
        }

        public void AssembleFromManifest(RoomManifestDto manifest)
        {
            if (manifest == null || manifest.rooms == null || manifest.rooms.Length == 0)
            {
                return;
            }

            _manifest = manifest;
            ClearExistingWard();
            EnsureRootsAndMaterials();
            EnsureAgentShadowMesh();

            // Resolve architectural footprint & story height dynamically from manifest
            _floorHeightMeters = manifest.architecture != null && manifest.architecture.floor_height_m > 0.5
                ? (float)manifest.architecture.floor_height_m
                : WardSpatialConstants.FloorHeightMeters;

            FloorManifestDto[] floors = manifest.floors != null && manifest.floors.Length > 0
                ? manifest.floors
                : new[]
                {
                    new FloorManifestDto
                    {
                        floor_index = 0,
                        floor_code = "1F",
                        label_zh = "一层 公共与庭院",
                        y_offset_m = 0.0
                    }
                };

            _footprintBounds = ComputeFootprintBounds(manifest, floors.Length, _floorHeightMeters);

            // 1. Travertine Architectural Plinth Base, Living Exterior Campus & SoloFloor Floating Stage Tray
            BuildCourtyardPlinth(manifest);
            BuildExteriorCampus(manifest);
            BuildSoloStagePlinth(manifest);

            // 2. Floor Shells (1F..4F)
            for (int f = 0; f < floors.Length; f++)
            {
                BuildFloorShell(floors[f]);
            }

            // 3. Rooms, Furniture Props, Grounded AO Contact Shadows & Room Visual Rigs
            for (int i = 0; i < manifest.rooms.Length; i++)
            {
                BuildRoom(manifest.rooms[i], manifest.asset_catalog);
            }

            // 4. Roof Parapet / Solarium Overhang (visible in FullBuilding, lifts away in Solo/Cutaway/Exploded)
            BuildRoofParapet(manifest, floors);

            EnsureConservatorySkylight();
            BuildMergedArchitecture();
            _propBatcher.AllocateChunks();
            foreach (var layer in _floorLayers.Values)
            {
                BuildFloorContactShadows(layer);
                layer.Surfaces = CaptureSectionSurfaces(layer);
            }
            if (_roofParapetRig != null) _roofParapetRig.Surfaces = CaptureSectionSurfaces(_roofParapetRig);
            var city = FindObjectOfType<InfiniteWhiteCityRenderer>() ?? gameObject.AddComponent<InfiniteWhiteCityRenderer>();
            city.Initialize(_assetLibrary);

            // 5. Animated Twin Elevator Cabs
            BuildTwinElevatorCabs(manifest);

            // 6. Sync Camera framing, Multi-Floor + Campus 2700K Lighting & Studio Cyclorama
            _cameraController?.SetFloorOffsetResolver(_cachedGetFloorOffsetDelegate ??= GetFloorCurrentWorldOffset);
            _cameraController?.ConfigureFootprintBounds(_footprintBounds, _campusBounds, _floorHeightMeters, FloorCount, _roomLayouts);
            _lightingController?.RebuildMultiFloorArchitecturalPools(_footprintBounds, _campusBounds, _floorInfos, _roomLayouts, _plinthBottomY);
            _interactionEffects?.SetFloorResolvers(_cachedIsFloorVisibleDelegate ??= IsFloorVisible,
                _cachedGetFloorYOffsetDelegate ??= GetFloorYOffset, _cachedGetFloorOffsetDelegate ??= GetFloorCurrentWorldOffset,
                _cachedOnExplodedFloorClickedDelegate ??= OnExplodedFloorClicked);

            // Default to FullBuilding panorama when multi-floor manifest is loaded; 1F SoloFloor when single-floor
            if (FloorCount > 1)
            {
                SetViewMode(FloorViewMode.FullBuilding, 0, true);
            }
            else
            {
                SetViewMode(FloorViewMode.SoloFloor, 0, true);
            }
            _cameraController?.ApplyPreset(DioramaCameraPreset.OverviewPanorama, true);

            OnManifestAssembled?.Invoke();
        }

        public void SetViewMode(FloorViewMode mode, int? floorIndex = null, bool immediate = false)
        {
            _viewMode = mode;
            if (floorIndex.HasValue && floorIndex.Value >= 0)
            {
                _selectedFloorIndex = Mathf.Clamp(floorIndex.Value, 0, FloorCount - 1);
            }
            else
            {
                _selectedFloorIndex = Mathf.Clamp(_selectedFloorIndex, 0, FloorCount - 1);
            }

            // The campus stays at grade in every architectural section.
            const bool showCampusAndPlinth = true;
            const bool showSoloStage = false;

            if (_plinthRoot != null && _plinthRoot.gameObject.activeSelf != showCampusAndPlinth)
            {
                _plinthRoot.gameObject.SetActive(showCampusAndPlinth);
            }
            if (_campusRoot != null && _campusRoot.gameObject.activeSelf != showCampusAndPlinth)
            {
                _campusRoot.gameObject.SetActive(showCampusAndPlinth);
            }
            if (_soloStageRoot != null && _soloStageRoot.gameObject.activeSelf != showSoloStage)
            {
                _soloStageRoot.gameObject.SetActive(showSoloStage);
            }

            if (immediate)
            {
                Camera camForDir = GetRenderCamera();
                if (camForDir) toCamera = Vector3.ProjectOnPlane(-camForDir.transform.forward, Vector3.up).normalized;
            }

            foreach (KeyValuePair<int, FloorLayerRig> kvp in _floorLayers)
            {
                int fIdx = kvp.Key;
                FloorLayerRig layer = kvp.Value;
                if (layer == null || layer.Root == null) continue;

                bool shouldShow = IsFloorVisible(fIdx);
                layer.TargetVisible = shouldShow;
                layer.TargetPos = ComputeFloorTargetPos(fIdx, layer.BaseY);

                UpdateSectionShellVisibility(layer);
                if (immediate)
                {
                    layer.CurrentPos = layer.TargetPos;
                    layer.Velocity = Vector3.zero;
                    layer.Root.transform.localPosition = layer.CurrentPos;
                    layer.Fade = shouldShow ? 1f : 0f;
                    bool half = !PaperLanternMode && AutoFrontWallHalfDrop && (_viewMode == FloorViewMode.FullBuilding ||
                        (_viewMode != FloorViewMode.ExplodedDeck && fIdx == _selectedFloorIndex));
                    for (int d = 0; d < Directions.Length; d++)
                    {
                        layer.FrontAlpha[d] = (half && Vector3.Dot(Directions[d], toCamera) > 0.25f) ? 0.18f : 1f;
                    }
                    layer.RefreshSurfaces = true;
                    layer.Root.SetActive(shouldShow);
                }
                else if (shouldShow && !layer.Root.activeSelf)
                {
                    layer.CurrentPos = layer.CurrentPos.y >= layer.BaseY ? layer.CurrentPos : layer.TargetPos + Vector3.up * CutawayLiftMeters;
                    layer.Velocity = Vector3.zero;
                    layer.Root.transform.localPosition = layer.CurrentPos;
                    layer.Root.SetActive(true);
                }
            }

            if (_roofParapetRig != null && _roofParapetRig.Root != null)
            {
                bool showRoof = _viewMode == FloorViewMode.FullBuilding;
                _roofParapetRig.TargetVisible = showRoof;
                _roofParapetRig.TargetPos = new Vector3(0f, _roofParapetRig.BaseY + (showRoof ? 0f : CutawayLiftMeters), 0f);

                if (immediate)
                {
                    _roofParapetRig.CurrentPos = _roofParapetRig.TargetPos;
                    _roofParapetRig.Velocity = Vector3.zero;
                    _roofParapetRig.Root.transform.localPosition = _roofParapetRig.CurrentPos;
                    _roofParapetRig.Fade = showRoof ? 1f : 0f;
                    for (int d = 0; d < Directions.Length; d++) _roofParapetRig.FrontAlpha[d] = 1f;
                    _roofParapetRig.RefreshSurfaces = true;
                    _roofParapetRig.Root.SetActive(showRoof);
                }
                else if (showRoof && !_roofParapetRig.Root.activeSelf)
                {
                    _roofParapetRig.CurrentPos = new Vector3(0f, _roofParapetRig.BaseY + CutawayLiftMeters * 0.80f, 0f);
                    _roofParapetRig.Velocity = Vector3.zero;
                    _roofParapetRig.Root.transform.localPosition = _roofParapetRig.CurrentPos;
                    _roofParapetRig.Root.SetActive(true);
                }
            }

            if (immediate) UpdateFloorViewAnimation(0f);
            UpdateArchitectureVisibility();
            UpdateSealedMacroIndoorOcclusion(GetRenderCamera());
            RefreshAgentVisibilityForCutaway();

            Vector3 focusOrigin = _viewMode == FloorViewMode.FullBuilding
                ? Vector3.zero
                : ComputeFloorTargetPos(_selectedFloorIndex, GetFloorYOffset(_selectedFloorIndex));
            float totalH = FloorCount * _floorHeightMeters;
            _cameraController?.SetFloorViewFraming(_viewMode, ActiveFloorIndex, focusOrigin, totalH);
            _lightingController?.SyncFloorLightingForViewMode(
                _cachedIsFloorVisibleDelegate ??= IsFloorVisible,
                _cachedGetFloorOffsetDelegate ??= GetFloorCurrentWorldOffset,
                showCampusAndPlinth,
                _viewMode == FloorViewMode.FullBuilding);
            _interactionEffects?.NotifyFloorCutawayChanged();

            OnFloorViewModeChanged?.Invoke(_viewMode, ActiveFloorIndex);
            OnFloorCutawayChanged?.Invoke(CutawayMode, ActiveFloorIndex);
        }

        public void CycleViewMode(bool immediate = false)
        {
            FloorViewMode next = (FloorViewMode)(((int)_viewMode + 1) % 4);
            SetViewMode(next, _selectedFloorIndex, immediate);
        }

        public void StepFloor(int delta, bool immediate = false)
        {
            if (delta == 0) return;
            if (_viewMode == FloorViewMode.FullBuilding)
            {
                int startIdx = delta > 0 ? 0 : (FloorCount - 1);
                SetViewMode(FloorViewMode.SoloFloor, startIdx, immediate);
                return;
            }

            int nextFloor = Mathf.Clamp(_selectedFloorIndex + delta, 0, FloorCount - 1);
            SetViewMode(_viewMode, nextFloor, immediate);
        }

        public void SetActiveFloor(int floorIndex)
        {
            SetActiveFloor(floorIndex, false);
        }

        public void SetActiveFloor(int floorIndex, bool immediate)
        {
            if (floorIndex < 0)
            {
                SetViewMode(FloorViewMode.FullBuilding, null, immediate);
            }
            else
            {
                int clamped = Mathf.Clamp(floorIndex, 0, FloorCount - 1);
                FloorViewMode targetMode = _viewMode == FloorViewMode.FullBuilding
                    ? FloorViewMode.SoloFloor
                    : _viewMode;
                SetViewMode(targetMode, clamped, immediate);
            }
        }

        public void SetFloorSelection(int floorNumberOrZeroForAll, bool immediate = false)
        {
            if (floorNumberOrZeroForAll <= 0)
            {
                SetViewMode(FloorViewMode.FullBuilding, null, immediate);
            }
            else
            {
                int idx = Mathf.Clamp(floorNumberOrZeroForAll - 1, 0, FloorCount - 1);
                SetActiveFloor(idx, immediate);
            }
        }

        public void SetCutawayMode(FloorCutawayMode mode, int floorIndex = 0, bool immediate = false)
        {
            if (mode == FloorCutawayMode.AllFloors)
            {
                SetViewMode(FloorViewMode.FullBuilding, null, immediate);
            }
            else
            {
                int clamped = Mathf.Clamp(floorIndex, 0, FloorCount - 1);
                SetViewMode(FloorViewMode.StackedCutaway, clamped, immediate);
            }
        }

        public bool IsFloorVisible(int floorIndex)
        {
            switch (_viewMode)
            {
                case FloorViewMode.FullBuilding:
                case FloorViewMode.ExplodedDeck:
                    return true;
                case FloorViewMode.SoloFloor:
                    return floorIndex <= _selectedFloorIndex;
                case FloorViewMode.StackedCutaway:
                default:
                    return floorIndex <= _selectedFloorIndex;
            }
        }

        /// <summary>
        /// Logical static manifest Y elevation of the given floor (0.0, 3.2, 6.4, 9.6).
        /// </summary>
        public float GetFloorYOffset(int floorIndex)
        {
            if (_floorLayers.TryGetValue(floorIndex, out FloorLayerRig rig) && rig != null)
            {
                return rig.BaseY;
            }

            return Mathf.Max(0, floorIndex) * _floorHeightMeters;
        }

        /// <summary>
        /// Absolute live world-space origin of Floor_&lt;code&gt; during SoloFloor/ExplodedDeck transitions.
        /// </summary>
        public Vector3 GetFloorCurrentOrigin(int floorIndex)
        {
            if (_floorLayers.TryGetValue(floorIndex, out FloorLayerRig rig) && rig != null && rig.Root != null)
            {
                return rig.Root.transform.position;
            }

            return new Vector3(0f, GetFloorYOffset(floorIndex), 0f);
        }

        /// <summary>
        /// Live world-space delta relative to logical (0, GetFloorYOffset(floorIndex), 0).
        /// Callers compute: visualPos = logicalPos + assembler.GetFloorCurrentWorldOffset(floorIndex).
        /// </summary>
        public Vector3 GetFloorCurrentWorldOffset(int floorIndex)
        {
            Vector3 origin = GetFloorCurrentOrigin(floorIndex);
            return new Vector3(origin.x, origin.y - GetFloorYOffset(floorIndex), origin.z);
        }

        public float GetFloorCurrentWorldY(int floorIndex)
        {
            return GetFloorCurrentOrigin(floorIndex).y;
        }

        /// <summary>
        /// Maps a logical elevator shaft position (0..9.6m) into live visual world coordinates
        /// across FullBuilding, SoloFloor, StackedCutaway, and ExplodedDeck so cabs and riders stay glued.
        /// </summary>
        public Vector3 MapLogicalElevatorPosToVisual(float logicalWorldY, Vector3 logicalBaseXZ)
        {
            if (_viewMode == FloorViewMode.SoloFloor)
            {
                Vector3 soloOffset = GetFloorCurrentWorldOffset(_selectedFloorIndex);
                return new Vector3(
                    logicalBaseXZ.x + soloOffset.x,
                    logicalWorldY + soloOffset.y,
                    logicalBaseXZ.z + soloOffset.z);
            }

            if (_viewMode == FloorViewMode.ExplodedDeck && FloorCount > 1)
            {
                float maxIdx = FloorCount - 1;
                float tFloor = Mathf.Clamp(logicalWorldY / Mathf.Max(0.5f, _floorHeightMeters), 0f, maxIdx);
                int f0 = Mathf.FloorToInt(tFloor);
                int f1 = Mathf.Min(FloorCount - 1, f0 + 1);
                float frac = tFloor - f0;
                Vector3 origin = Vector3.Lerp(GetFloorCurrentOrigin(f0), GetFloorCurrentOrigin(f1), frac);
                return new Vector3(logicalBaseXZ.x + origin.x, origin.y, logicalBaseXZ.z + origin.z);
            }

            return new Vector3(logicalBaseXZ.x, logicalWorldY, logicalBaseXZ.z);
        }

        /// <summary>
        /// Smoothly positions one of the twin architectural elevator cabs vertically across 1F–4F
        /// using logical un-offset floor Y (0..9.6); mapped visually across all 4 FloorViewModes.
        /// </summary>
        public void SetElevatorCabHeight(int shaftIndex, float logicalWorldY, float doorOpen01 = 0f)
        {
            ElevatorCabRig cab = null;
            for (int i = 0; i < _elevatorCabs.Count; i++)
            {
                if (_elevatorCabs[i] != null && _elevatorCabs[i].ShaftIndex == shaftIndex)
                {
                    cab = _elevatorCabs[i];
                    break;
                }
            }

            if (cab == null && shaftIndex >= 0 && shaftIndex < _elevatorCabs.Count)
            {
                cab = _elevatorCabs[shaftIndex];
            }

            if (cab == null) return;

            float maxFloorY = GetFloorYOffset(Mathf.Max(0, FloorCount - 1));
            float clampedY = Mathf.Clamp(logicalWorldY, 0f, maxFloorY);
            cab.TargetY = clampedY;
            cab.CurrentY = clampedY;
            cab.DoorOpen01 = Mathf.Clamp01(doorOpen01);
            if (cab.Root != null)
            {
                cab.Root.position = MapLogicalElevatorPosToVisual(clampedY, cab.BaseXZ);
            }
        }

        public void SyncRoomStates(RoomStateDto[] roomStates, List<RoomDynamicState> dynamicOut)
        {
            dynamicOut.Clear();
            if (roomStates == null) return;

            for (int i = 0; i < roomStates.Length; i++)
            {
                RoomStateDto dto = roomStates[i];
                if (dto == null) continue;

                RoomDynamicState st = new RoomDynamicState
                {
                    RoomId = dto.room_id,
                    FloorIndex = dto.floor_index,
                    CallBell = dto.call_bell,
                    CallBellPriority = dto.call_bell_priority,
                    DoorLight = dto.door_light ?? DoorLight.off,
                    Occupancy = dto.occupancy,
                    MemoryCardLit = dto.memory_card_lit,
                    ActiveEventType = dto.active_event_type
                };

                dynamicOut.Add(st);
                if (_roomRigs.TryGetValue(dto.room_id, out WardRoomVisualRig rig))
                {
                    rig.ApplyState(st);
                }
            }

            _interactionEffects?.SyncRoomRipples(dynamicOut);
        }

        public void SyncAgents(AgentStateDto[] agentStates, bool snapImmediately = false)
        {
            if (agentStates == null) return;

            _seenAgentIds.Clear();
            for (int i = 0; i < agentStates.Length; i++)
            {
                AgentStateDto dto = agentStates[i];
                if (dto == null || string.IsNullOrEmpty(dto.agent_id)) continue;

                _seenAgentIds.Add(dto.agent_id);
                CharacterMotionPresenter presenter = GetOrSpawnAgent(dto);
                if (presenter == null) continue;

                Vector2 xz = dto.world_pos != null && dto.world_pos.Length >= 2
                    ? new Vector2((float)dto.world_pos[0], (float)dto.world_pos[1])
                    : Vector2.zero;

                presenter.ApplyState(new AgentVisualState
                {
                    AgentId = dto.agent_id,
                    Name = dto.name,
                    Role = dto.role,
                    Archetype = dto.archetype,
                    RoomId = dto.room_id,
                    FloorIndex = dto.floor_index,
                    WorldPosXZ = xz,
                    FacingDeg = (float)dto.facing_deg,
                    Pose = dto.pose,
                    Action = dto.action,
                    MemoryCardActive = dto.memory_card_active,
                    BubbleText = dto.bubble_text,
                    BubbleChannel = dto.bubble_channel,
                    BubbleSeverity = dto.bubble_severity
                }, snapImmediately);

                int visFloor = presenter.VisualFloorIndex;
                presenter.gameObject.SetActive(IsFloorVisible(visFloor));
            }

            foreach (KeyValuePair<string, CharacterMotionPresenter> kvp in _agents)
            {
                if (!_seenAgentIds.Contains(kvp.Key) && kvp.Value != null)
                {
                    kvp.Value.gameObject.SetActive(false);
                }
            }
        }

        public Transform GetAgentTransform(string agentId)
        {
            return !string.IsNullOrEmpty(agentId) && _agents.TryGetValue(agentId, out CharacterMotionPresenter p)
                ? p.transform
                : null;
        }

        private void BuildCourtyardPlinth(RoomManifestDto manifest)
        {
            string plinthPath = null;
            manifest.asset_catalog?.TryGetValue("arch_courtyard_plinth", out plinthPath);
            GameObject plinthPrefab = _assetLibrary != null ? _assetLibrary.ResolveCourtyardPlinthPrefab(plinthPath) : null;

            GameObject plinthGo;
            if (plinthPrefab != null)
            {
                plinthGo = Instantiate(plinthPrefab, _plinthRoot, false);
                plinthGo.name = "CourtyardPlinth";
                plinthGo.transform.localPosition = Vector3.zero;
                plinthGo.transform.localRotation = Quaternion.identity;
                WardLayoutBuilder.EnsureBuiltInStandardMaterials(plinthGo, _assetLibrary);
                _lightingController?.RegisterArchitecturalEmissiveLanterns(plinthGo, 0, false, true);
            }
            else
            {
                plinthGo = WardLayoutBuilder.CreateTravertinePlinthFallback(_plinthRoot, _footprintBounds, 1.75f, 0.72f);
            }

            // Compute exact plinth bottom Y so StudioCyclorama sits flush beneath it with crisp contact shadow
            Bounds plinthBounds = CalculateCombinedRendererBounds(plinthGo);
            if (manifest.architecture != null && manifest.architecture.plinth_bounds != null && manifest.architecture.plinth_bounds.y_min < -0.1)
            {
                _plinthBottomY = (float)manifest.architecture.plinth_bounds.y_min;
            }
            else
            {
                _plinthBottomY = plinthBounds.size.sqrMagnitude > 0.01f
                    ? Mathf.Min(-0.15f, plinthBounds.min.y)
                    : -0.85f;
            }
        }

        private void BuildExteriorCampus(RoomManifestDto manifest)
        {
            string campusPath = null;
            manifest.asset_catalog?.TryGetValue("arch_exterior_campus", out campusPath);
            GameObject campusPrefab = _assetLibrary != null ? _assetLibrary.ResolveExteriorCampusPrefab(campusPath) : null;

            if (campusPrefab != null)
            {
                GameObject campusGo = Instantiate(campusPrefab, _campusRoot, false);
                campusGo.name = "ExteriorCampus";
                campusGo.transform.localPosition = Vector3.zero;
                campusGo.transform.localRotation = Quaternion.identity;
                WardLayoutBuilder.EnsureBuiltInStandardMaterials(campusGo, _assetLibrary);

                Bounds b = CalculateCombinedRendererBounds(campusGo);
                if (b.size.x >= 145f && b.size.z >= 120f)
                {
                    PopulateV36SanctuaryParkBotanicals(campusGo.transform, manifest);
                    b = CalculateCombinedRendererBounds(campusGo);
                }

                _lightingController?.RegisterArchitecturalEmissiveLanterns(campusGo, 0, false, true);
                if (b.size.x > _footprintBounds.size.x && b.size.z > _footprintBounds.size.z)
                {
                    float totalH = Mathf.Max(b.size.y, FloorCount * _floorHeightMeters);
                    _campusBounds = new Bounds(
                        new Vector3(b.center.x, totalH * 0.5f, b.center.z),
                        new Vector3(b.size.x, totalH, b.size.z));
                }
                else
                {
                    _campusBounds = ComputeFallbackCampusBounds();
                }

                if (b.size.sqrMagnitude > 0.01f && b.min.y < _plinthBottomY)
                {
                    _plinthBottomY = b.min.y;
                }
            }
            else
            {
                _campusBounds = ComputeFallbackCampusBounds();
            }
        }

        private readonly struct ParkBotanicalPlacement
        {
            public readonly string AssetKey;
            public readonly float X;
            public readonly float Z;
            public readonly float YawDeg;
            public readonly float Scale;

            public ParkBotanicalPlacement(string assetKey, float x, float z, float yawDeg, float scale)
            {
                AssetKey = assetKey;
                X = x;
                Z = z;
                YawDeg = yawDeg;
                Scale = scale;
            }
        }

        // 121 zero-collision botanical trees, dense bamboo screens, floral shrubs & teak benches curated for V3.6 R2 2.8ha Park Estate
        private static readonly ParkBotanicalPlacement[] V36ParkPlacements =
        {
            // 1. Safe Eco-Parking Tree-Island Centers (exact island centers X=42.6, 57.8, 74.2, -41.0; generous car bumper clearance!)
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 42.6f, -49.8f, 15f, 0.80f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 42.6f, -48.6f, 40f, 0.76f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 42.6f, -62.6f, 110f, 0.78f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 42.6f, -63.8f, 195f, 0.74f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 57.8f, -49.8f, 72f, 0.82f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 57.8f, -48.6f, 125f, 0.76f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 57.8f, -62.6f, 205f, 0.80f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 57.8f, -63.8f, 280f, 0.74f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 74.2f, -49.8f, 45f, 0.80f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 74.2f, -48.6f, 160f, 0.76f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 74.2f, -62.6f, 155f, 0.82f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 74.2f, -63.8f, 35f, 0.76f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", -41.0f, -49.8f, 35f, 0.82f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -41.0f, -48.6f, 150f, 0.76f),
            new ParkBotanicalPlacement("foliage_tree_sakura", -41.0f, -62.6f, 130f, 0.78f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -41.0f, -63.8f, 245f, 0.74f),

            // 2. South Ceremonial Border & Southeast Meadow Groves (cleanly behind Z=-65.6 parking stalls!)
            new ParkBotanicalPlacement("foliage_tree_ginkgo", -52.5f, -71.5f, 25f, 0.94f),
            new ParkBotanicalPlacement("foliage_tree_sakura", -27.2f, -71.5f, 140f, 0.90f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 27.2f, -71.5f, 60f, 0.90f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 50.5f, -71.6f, 190f, 0.96f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 68.5f, -71.6f, 285f, 0.94f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", 82.5f, -69.8f, 40f, 1.05f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 85.8f, -56.0f, 115f, 0.96f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 80.5f, -42.5f, 230f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -46.5f, -71.6f, 80f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -29.8f, -71.5f, 175f, 0.88f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 29.8f, -71.5f, 25f, 0.88f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 44.0f, -71.6f, 115f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 61.0f, -71.6f, 210f, 0.92f),

            // 2b. V3.6 R2 Dense Bamboo & Floral Screen framing West Clean-Logistics Yard (clear of Logistics_Link & WalkTrack!)
            new ParkBotanicalPlacement("foliage_bamboo_grove", -59.5f, -66.5f, 15f, 1.10f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -59.8f, -61.2f, 105f, 1.12f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -59.8f, -50.8f, 195f, 1.12f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -59.5f, -42.5f, 285f, 1.10f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -59.5f, -35.8f, 45f, 1.08f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -59.2f, -63.8f, 70f, 0.94f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -59.6f, -51.8f, 160f, 0.94f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -59.2f, -46.5f, 250f, 0.94f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -59.2f, -39.0f, 320f, 0.94f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -79.5f, -36.5f, 60f, 1.12f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -73.5f, -36.5f, 150f, 1.15f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -67.0f, -36.5f, 240f, 1.12f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -62.0f, -36.5f, 330f, 1.08f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", -62.0f, -24.2f, 85f, 0.96f),
            new ParkBotanicalPlacement("foliage_tree_sakura", -54.0f, -25.2f, 210f, 0.94f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -65.0f, -71.0f, 25f, 1.08f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -74.0f, -71.0f, 115f, 1.12f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -82.5f, -70.8f, 205f, 1.08f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -87.8f, -60.0f, 95f, 1.12f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -87.8f, -46.0f, 275f, 1.12f),

            // 3. East Rehabilitation Park Lawns & Softened Tai-Chi Meadow Borders (clear of Tai-Chi R=14m, Link, Chess & Track)
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 44.5f, -24.0f, 48f, 1.04f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 43.8f, -9.5f, 165f, 0.96f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 52.5f, -15.5f, 240f, 0.96f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 73.5f, -3.5f, 75f, 0.96f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 45.0f, 26.5f, 85f, 1.06f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 54.0f, 29.5f, 130f, 0.95f),
            new ParkBotanicalPlacement("foliage_tree_willow", 70.5f, 25.5f, 270f, 0.98f),
            new ParkBotanicalPlacement("foliage_tree_willow", 48.5f, 41.0f, 210f, 1.02f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 44.0f, 52.0f, 310f, 0.95f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 75.5f, -10.5f, 135f, 1.02f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", 77.2f, 28.5f, 20f, 1.00f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", 76.8f, 45.5f, 75f, 1.08f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", 74.5f, 53.0f, 195f, 1.02f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 45.5f, -16.5f, 50f, 0.95f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 48.5f, -5.5f, 110f, 0.95f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 44.2f, 1.5f, 140f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 50.5f, 21.5f, 185f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 46.8f, 33.5f, 225f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 50.2f, 47.5f, 305f, 0.94f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 74.5f, 18.5f, 40f, 0.95f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 75.0f, -15.0f, 260f, 0.94f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 76.2f, 36.5f, 95f, 0.94f),
            new ParkBotanicalPlacement("furniture_garden_bench", 45.5f, 10.6f, 180f, 1.00f),
            new ParkBotanicalPlacement("furniture_garden_bench", 62.0f, 23.2f, 180f, 1.00f),
            new ParkBotanicalPlacement("furniture_garden_bench", 78.2f, 10.6f, 180f, 1.00f),

            // 4. West Horticulture Perimeter Floral Borders & NW Bamboo Stroll Park
            new ParkBotanicalPlacement("foliage_tree_sakura", -46.5f, -23.5f, 65f, 0.98f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", -52.5f, -11.0f, 175f, 1.04f),
            new ParkBotanicalPlacement("foliage_tree_sakura", -60.5f, -3.6f, 110f, 0.94f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -71.5f, -20.5f, 30f, 1.10f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", -74.0f, -10.5f, 250f, 0.98f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -72.0f, -1.5f, 25f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -64.0f, -1.5f, 115f, 0.98f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -56.0f, -1.5f, 205f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -48.5f, -1.5f, 295f, 0.94f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -72.5f, 35.4f, 45f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -64.5f, 35.4f, 135f, 0.98f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -55.5f, 35.4f, 225f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -48.0f, 35.4f, 315f, 0.94f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -79.2f, 8.0f, 90f, 0.95f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -79.2f, 17.0f, 180f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -79.2f, 26.0f, 270f, 0.95f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -76.5f, 41.5f, 15f, 1.15f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -74.8f, 52.5f, 125f, 1.12f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -68.5f, 40.5f, 215f, 1.06f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -53.5f, 53.5f, 85f, 1.10f),
            new ParkBotanicalPlacement("foliage_tree_ginkgo", -46.0f, 42.5f, 145f, 1.02f),
            new ParkBotanicalPlacement("foliage_tree_sakura", -43.5f, 53.0f, 295f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -44.0f, -16.5f, 35f, 0.94f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -55.0f, -6.5f, 120f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -68.0f, -15.5f, 210f, 0.95f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -76.0f, 47.0f, 75f, 0.96f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -50.0f, 47.5f, 165f, 0.94f),
            new ParkBotanicalPlacement("furniture_garden_bench", -41.8f, 19.8f, 180f, 1.00f),
            new ParkBotanicalPlacement("furniture_garden_bench", -55.0f, 41.5f, 315f, 1.00f),
            new ParkBotanicalPlacement("furniture_garden_bench", -48.5f, -17.5f, 0f, 1.00f),

            // 5. North Waterfront Lotus Koi Pond Flanks + Shot 09 Waterside Foreground Framing (clear of NorthPath & WalkTrack!)
            new ParkBotanicalPlacement("foliage_tree_willow", -27.5f, 38.5f, 40f, 1.06f),
            new ParkBotanicalPlacement("foliage_tree_willow", 29.5f, 38.5f, 315f, 1.08f),
            new ParkBotanicalPlacement("foliage_tree_willow", 9.2f, 55.4f, 20f, 1.08f),
            new ParkBotanicalPlacement("foliage_tree_sakura", -35.0f, 44.5f, 120f, 0.96f),
            new ParkBotanicalPlacement("foliage_tree_sakura", 38.5f, 45.0f, 240f, 0.98f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", -28.5f, 55.8f, 55f, 0.98f),
            new ParkBotanicalPlacement("foliage_bamboo_grove", 29.8f, 55.8f, 165f, 0.98f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -18.5f, 41.5f, 65f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -19.2f, 51.5f, 145f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 20.6f, 41.5f, 235f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 21.6f, 52.0f, 315f, 0.92f),
            new ParkBotanicalPlacement("foliage_garden_shrub", -33.0f, 36.0f, 20f, 0.95f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 35.0f, 35.5f, 110f, 0.95f),
            new ParkBotanicalPlacement("foliage_garden_shrub", 13.70f, 66.85f, 45f, 0.78f),
            new ParkBotanicalPlacement("furniture_garden_bench", 14.35f, 66.95f, 0f, 0.96f),
            new ParkBotanicalPlacement("furniture_garden_bench", -19.2f, 46.8f, 90f, 1.00f),
            new ParkBotanicalPlacement("furniture_garden_bench", 21.8f, 46.8f, 270f, 1.00f)
        };

        private void PopulateV36SanctuaryParkBotanicals(Transform campusParent, RoomManifestDto manifest)
        {
            if (campusParent == null || _assetLibrary == null)
            {
                return;
            }

            Transform existing = campusParent.Find("SanctuaryParkBotanicals");
            if (existing != null)
            {
                WardLayoutBuilder.SafeDestroy(existing.gameObject);
            }

            GameObject grovesRoot = new GameObject("SanctuaryParkBotanicals");
            grovesRoot.transform.SetParent(campusParent, false);
            grovesRoot.transform.localPosition = Vector3.zero;
            grovesRoot.transform.localRotation = Quaternion.identity;
            grovesRoot.transform.localScale = Vector3.one;

            Dictionary<string, string> catalog = manifest?.asset_catalog;
            for (int i = 0; i < V36ParkPlacements.Length; i++)
            {
                ParkBotanicalPlacement item = V36ParkPlacements[i];
                string path = null;
                catalog?.TryGetValue(item.AssetKey, out path);
                GameObject prefab = _assetLibrary.ResolveFurniturePrefab(item.AssetKey, path);
                if (prefab == null)
                {
                    continue;
                }

                bool onNorthBoardwalk = Mathf.Abs(item.X) <= 50.2f && item.Z >= 62.6f && item.Z <= 68.1f;
                float groundY = onNorthBoardwalk ? 0.09f : 0f;
                GameObject inst = Instantiate(prefab, grovesRoot.transform, false);
                inst.name = $"ParkGrove_{i:D2}_{item.AssetKey}";
                inst.transform.localPosition = new Vector3(item.X, groundY, item.Z);
                inst.transform.localRotation = Quaternion.Euler(0f, item.YawDeg, 0f);
                inst.transform.localScale = Vector3.one * Mathf.Max(0.5f, item.Scale);

                Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++)
                {
                    WardLayoutBuilder.SafeDestroy(cols[c]);
                }
            }

            WardLayoutBuilder.EnsureBuiltInStandardMaterials(grovesRoot, _assetLibrary);
        }

        private void BuildSoloStagePlinth(RoomManifestDto manifest)
        {
            if (_soloStageRoot == null) return;
            CourtyardBoundsDto courtyardBounds = manifest.courtyard_restricted_bounds
                ?? manifest.architecture?.courtyard_restricted_bounds;
            WardLayoutBuilder.CreateSoloFloorStagePlinth(_soloStageRoot, _footprintBounds, courtyardBounds);
            _soloStageRoot.gameObject.SetActive(false);
        }

        private Bounds ComputeFallbackCampusBounds()
        {
            float totalH = Mathf.Max(3.2f, FloorCount * _floorHeightMeters);
            if (_footprintBounds.size.x >= 48f)
            {
                return new Bounds(new Vector3(0f, totalH * 0.5f, 0f), new Vector3(86.0f, totalH, 68.0f));
            }
            return new Bounds(
                _footprintBounds.center,
                new Vector3(_footprintBounds.size.x + 12f, totalH, _footprintBounds.size.z + 12f));
        }

        private void BuildFloorShell(FloorManifestDto floor)
        {
            string code = string.IsNullOrEmpty(floor.floor_code) ? $"{floor.floor_index + 1}F" : floor.floor_code;
            string label = !string.IsNullOrEmpty(floor.label_zh) ? floor.label_zh : DefaultFloorLabelZh(floor.floor_index);
            float baseY = (float)floor.y_offset_m;
            if (floor.floor_index > 0 && Mathf.Abs(baseY) < 0.01f)
            {
                baseY = floor.floor_index * _floorHeightMeters;
            }

            GameObject floorRoot = new GameObject($"Floor_{code}");
            floorRoot.transform.SetParent(_architectureRoot, false);
            floorRoot.transform.localPosition = new Vector3(0f, baseY, 0f);

            Transform shadowsRoot = new GameObject("ContactShadows").transform;
            shadowsRoot.SetParent(floorRoot.transform, false);
            shadowsRoot.localPosition = Vector3.zero;

            FloorDisplayInfo info = new FloorDisplayInfo(floor.floor_index, code, label, baseY);
            _floorInfos.Add(info);
            Vector3 initialPos = new Vector3(0f, baseY, 0f);
            _floorLayers[floor.floor_index] = new FloorLayerRig
            {
                FloorIndex = floor.floor_index,
                Info = info,
                Root = floorRoot,
                ContactShadowsRoot = shadowsRoot,
                BaseY = baseY,
                CurrentPos = initialPos,
                TargetPos = initialPos,
                Velocity = Vector3.zero,
                TargetVisible = true
            };

            GameObject shellPrefab = _assetLibrary != null
                ? _assetLibrary.ResolveFloorShellPrefab(floor.floor_index, code, floor.shell_prefab_path)
                : null;

            if (shellPrefab != null)
            {
                GameObject shell = Instantiate(shellPrefab, floorRoot.transform, false);
                shell.name = $"WardShell_{code}";
                shell.transform.localPosition = Vector3.zero;
                shell.transform.localRotation = Quaternion.identity;
                WardLayoutBuilder.EnsureBuiltInStandardMaterials(shell, _assetLibrary);
                _floorLayers[floor.floor_index].Shell = shell.transform;
                CollectUpperFacadeNodes(shell.transform, _floorLayers[floor.floor_index]);
                _lightingController?.RegisterArchitecturalEmissiveLanterns(shell, floor.floor_index, false);
            }
            else
            {
                WardLayoutBuilder.CreateFallbackFloorSlab(floorRoot.transform, _footprintBounds, _fallbackFloorMat);
            }
        }

        private void BuildRoofParapet(RoomManifestDto manifest, FloorManifestDto[] floors)
        {
            string roofPath = null;
            manifest.asset_catalog?.TryGetValue("arch_roof_parapet", out roofPath);
            GameObject roofPrefab = _assetLibrary != null ? _assetLibrary.ResolveRoofParapetPrefab(roofPath) : null;
            if (roofPrefab == null)
            {
                _roofParapetRig = null;
                return;
            }

            int topIdx = floors != null && floors.Length > 0 ? floors[floors.Length - 1].floor_index : 0;
            float topFloorY = GetFloorYOffset(topIdx);
            // If RoofParapet.fbx is authored at its own local floor origin (Y=0), place at topFloorY + floorHeight;
            // if authored already in world-space top height (minY > topFloorY), keep baseY = 0!
            GameObject roofRoot = new GameObject("RoofParapetRoot");
            roofRoot.transform.SetParent(_architectureRoot, false);

            GameObject roof = Instantiate(roofPrefab, roofRoot.transform, false);
            roof.name = "RoofParapet";
            roof.transform.localPosition = Vector3.zero;
            roof.transform.localRotation = Quaternion.identity;
            WardLayoutBuilder.EnsureBuiltInStandardMaterials(roof, _assetLibrary);
            _lightingController?.RegisterArchitecturalEmissiveLanterns(roof, FloorCount, true);

            Bounds roofBounds = CalculateCombinedRendererBounds(roof);
            float expectedRoofY = manifest.architecture != null && manifest.architecture.roof_y_offset_m > 1.0
                ? (float)manifest.architecture.roof_y_offset_m
                : (topFloorY + _floorHeightMeters);
            float baseY = (roofBounds.size.sqrMagnitude > 0.01f && roofBounds.min.y > topFloorY + 0.5f)
                ? 0f
                : expectedRoofY;

            Vector3 roofInitPos = new Vector3(0f, baseY, 0f);
            roofRoot.transform.localPosition = roofInitPos;
            _roofParapetRig = new FloorLayerRig
            {
                FloorIndex = FloorCount,
                Root = roofRoot,
                Shell = roof.transform,
                BaseY = baseY,
                CurrentPos = roofInitPos,
                TargetPos = roofInitPos,
                Velocity = Vector3.zero,
                TargetVisible = true
            };
        }

        [NonSerialized] private Mesh skylightMesh;
        [NonSerialized] private Material skylightGlass;

        private void EnsureConservatorySkylight()
        {
            if (!_floorLayers.TryGetValue(3,out var top)) return;
            foreach (var node in _architectureRoot.GetComponentsInChildren<Transform>(true))
            {
                if (!ContainsAny(node.name,"Skylight","RoofGlass","Roof_Glass","RoofGlazing","GlassRoof")) continue;
                // Old ward roots are pending deferred destruction during a manifest reload.
                if (node.IsChildOf(top.Root.transform) ||
                    (_roofParapetRig != null && node.IsChildOf(_roofParapetRig.Root.transform))) return;
            }
            RoomLayoutSpec garden=null;
            foreach (var room in _roomLayouts.Values)
            {
                if (room.FloorIndex!=3) continue;
                if (ContainsAny(room.RoomType,"conservatory","solarium")) { garden=room; break; }
                if (room.RoomId=="F4_living_room") garden=room;
            }
            if (garden==null) return;
            var canopy=new GameObject("Conservatory_Skylight");
            canopy.transform.SetParent(top.Root.transform,false);
            canopy.transform.localPosition=garden.Bounds.CenterOnFloor(_floorHeightMeters);
            float x=garden.Bounds.Width*.45f,z=garden.Bounds.Depth*.45f;
            Vector3 left=new Vector3(-x,0,0),right=new Vector3(x,0,0);
            Vector3 north=Vector3.forward*z,ridge=Vector3.up*2.8f;
            WardLayoutBuilder.SafeDestroy(skylightMesh);
            skylightMesh=new Mesh {name="Conservatory pitched glazing",
                vertices=new[]{left-north,right-north,left+ridge,right+ridge,left+north,right+north},
                triangles=new[]{0,2,1,1,2,3,2,4,3,3,4,5}};
            skylightMesh.RecalculateNormals();
            skylightMesh.RecalculateBounds();
            canopy.AddComponent<MeshFilter>().sharedMesh=skylightMesh;
            if(!skylightGlass)
            {
                var glass=_assetLibrary?_assetLibrary.GlassConservatoryShader:Shader.Find("QingHe/GlassConservatory");
                skylightGlass=new Material(glass && glass.isSupported?glass:Shader.Find("Standard"));
                skylightGlass.color=new Color(.79f,.91f,.92f,.38f);
            }
            var skylightRenderer = canopy.AddComponent<MeshRenderer>();
            skylightRenderer.sharedMaterial = skylightGlass;
            skylightRenderer.shadowCastingMode = ShadowCastingMode.Off;
            skylightRenderer.receiveShadows = false;
            void Mullion(Vector3 start,Vector3 end)
            {
                var beam=GameObject.CreatePrimitive(PrimitiveType.Cube);
                WardLayoutBuilder.SafeDestroy(beam.GetComponent<Collider>());
                beam.name="Cedar mullion";
                beam.transform.SetParent(canopy.transform,false);
                beam.transform.localPosition=(start+end)*.5f;
                beam.transform.localRotation=Quaternion.LookRotation(end-start);
                beam.transform.localScale=new Vector3(.075f,.09f,Vector3.Distance(start,end));
                beam.GetComponent<MeshRenderer>().sharedMaterial=_fallbackFloorMat;
            }
            Mullion(left+ridge,right+ridge);
            Mullion(left+north,right+north);
            Mullion(left-north,right-north);
            int bays=Mathf.Max(2,Mathf.CeilToInt(x*2/2.6f));
            for(int i=0;i<=bays;++i)
            {
                var line=Vector3.Lerp(left,right,i/(float)bays);
                Mullion(line-north,line+ridge);
                Mullion(line+ridge,line+north);
            }
            top.InteriorTops.Add(canopy);
        }

        private void BuildTwinElevatorCabs(RoomManifestDto manifest)
        {
            if (FloorCount <= 1)
            {
                return;
            }

            List<(int shaftIndex, Vector2 centerXZ, float facingDeg)> shafts = new List<(int, Vector2, float)>(2);
            if (manifest.elevators != null && manifest.elevators.Length > 0)
            {
                for (int i = 0; i < manifest.elevators.Length; i++)
                {
                    ElevatorSpecDto ev = manifest.elevators[i];
                    if (ev == null || ev.cab_center == null || ev.cab_center.Length < 2) continue;
                    shafts.Add((ev.shaft_index, new Vector2((float)ev.cab_center[0], (float)ev.cab_center[1]), (float)ev.door_facing_deg));
                }
            }

            if (shafts.Count == 0)
            {
                foreach (KeyValuePair<string, RoomLayoutSpec> kvp in _roomLayouts)
                {
                    RoomLayoutSpec r = kvp.Value;
                    if (r == null || r.FloorIndex != 0) continue;
                    string rt = r.RoomType ?? string.Empty;
                    string id = r.RoomId ?? string.Empty;
                    if (rt.IndexOf("elevator", StringComparison.OrdinalIgnoreCase) >= 0
                        || id.IndexOf("elevator", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (r.Bounds.XMin <= -13.0f && r.Bounds.XMax >= -9.0f && r.Bounds.ZMin <= -12.0f)
                        {
                            shafts.Add((0, new Vector2(-12.3f, -10.25f), 180f));
                            shafts.Add((1, new Vector2(-10.0f, -10.25f), 180f));
                            break;
                        }

                        if (r.Bounds.Width >= 3.2f)
                        {
                            float offset = Mathf.Min(1.15f, r.Bounds.Width * 0.24f);
                            float cz = (r.Bounds.ZMin + r.Bounds.ZMax) * 0.5f;
                            float cx = (r.Bounds.XMin + r.Bounds.XMax) * 0.5f;
                            shafts.Add((0, new Vector2(cx - offset, cz), 180f));
                            shafts.Add((1, new Vector2(cx + offset, cz), 180f));
                            break;
                        }
                    }
                }
            }

            if (shafts.Count == 0)
            {
                return;
            }

            string cabPath = null;
            manifest.asset_catalog?.TryGetValue("arch_elevator_cab", out cabPath);
            GameObject cabPrefab = _assetLibrary != null ? _assetLibrary.ResolveElevatorCabPrefab(cabPath) : null;

            for (int i = 0; i < shafts.Count; i++)
            {
                int shaftIdx = shafts[i].shaftIndex;
                Vector2 xz = shafts[i].centerXZ;
                float facingDeg = shafts[i].facingDeg;
                GameObject cabGo;
                Light cabLight = null;

                if (cabPrefab != null)
                {
                    cabGo = Instantiate(cabPrefab, _elevatorsRoot, false);
                    cabGo.name = $"ElevatorCab_{shaftIdx}";
                    WardLayoutBuilder.EnsureBuiltInStandardMaterials(cabGo, _assetLibrary);
                    cabLight = cabGo.GetComponentInChildren<Light>();
                    if (cabLight == null)
                    {
                        GameObject lGo = new GameObject("CabWarmLight");
                        lGo.transform.SetParent(cabGo.transform, false);
                        lGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);
                        cabLight = lGo.AddComponent<Light>();
                        cabLight.type = LightType.Point;
                        cabLight.range = 3.8f;
                        cabLight.color = WardSpatialConstants.WarmAmberLamp;
                        cabLight.intensity = 0.45f;
                        cabLight.shadows = LightShadows.None;
                    }
                }
                else
                {
                    cabGo = WardLayoutBuilder.CreateFallbackElevatorCab(_elevatorsRoot, shaftIdx, out _, out cabLight);
                }

                if (cabLight) cabLight.renderMode = LightRenderMode.ForceVertex;
                cabGo.transform.position = new Vector3(xz.x, 0f, xz.y);
                cabGo.transform.rotation = Quaternion.Euler(0f, facingDeg, 0f);

                Transform doorL = FindDescendantByToken(cabGo.transform, "ElevatorDoor_L");
                Transform doorR = FindDescendantByToken(cabGo.transform, "ElevatorDoor_R");

                _elevatorCabs.Add(new ElevatorCabRig
                {
                    ShaftIndex = shaftIdx,
                    Root = cabGo.transform,
                    DoorL = doorL,
                    DoorR = doorR,
                    DoorLClosedPos = doorL != null ? doorL.localPosition : Vector3.zero,
                    DoorRClosedPos = doorR != null ? doorR.localPosition : Vector3.zero,
                    BaseXZ = new Vector3(xz.x, 0f, xz.y),
                    CurrentY = 0f,
                    TargetY = 0f,
                    CabLight = cabLight
                });
            }
        }

        private void BuildRoom(RoomDefinitionDto room, Dictionary<string, string> assetCatalog)
        {
            if (room == null || string.IsNullOrEmpty(room.room_id) || room.bounds == null)
            {
                return;
            }

            float floorY = GetFloorYOffset(room.floor_index);
            FloorLayerRig floorRig = _floorLayers.TryGetValue(room.floor_index, out FloorLayerRig found) ? found : null;
            Transform parentFloor = floorRig != null && floorRig.Root != null ? floorRig.Root.transform : _architectureRoot;

            GameObject roomGo = new GameObject($"Room_{room.room_id}");
            roomGo.transform.SetParent(parentFloor, false);
            roomGo.transform.localPosition = Vector3.zero;
            roomGo.transform.localRotation = Quaternion.identity;

            RoomLayoutSpec layout = WardLayoutBuilder.BuildLayoutSpec(room, floorY);
            _roomLayouts[room.room_id] = layout;

            if (room.anchors != null)
            {
                for (int i = 0; i < room.anchors.Length; i++)
                {
                    SpawnAnchorProp(
                        room.anchors[i],
                        roomGo.transform,
                        floorRig,
                        assetCatalog);
                }
            }

            WardRoomVisualRig rig = roomGo.AddComponent<WardRoomVisualRig>();
            rig.Configure(layout, roomGo.transform, layout.HasBedsideLamp, floorY);
            _roomRigs[room.room_id] = rig;

            if (floorRig != null)
            {
                bool conservatory = string.Equals(room.room_id, "F4_living_room", StringComparison.OrdinalIgnoreCase);
                List<StaticSource> staticProps = conservatory ? floorRig.StaticConservatoryProps : floorRig.StaticIndoorProps;
                foreach (Renderer source in roomGo.GetComponentsInChildren<Renderer>())
                {
                    if (!source.enabled || source.forceRenderingOff) continue;
                    if (rig.GetEmissiveKind(source) == WardRoomVisualRig.EmissiveKind.None
                        && !source.HasPropertyBlock() && source is MeshRenderer renderer
                        && renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh)
                    {
                        Material[] materials = renderer.sharedMaterials;
                        if (materials.Length > 0 && materials.Length <= filter.sharedMesh.subMeshCount)
                        {
                            staticProps.Add(new StaticSource(renderer, filter.sharedMesh, materials, ShadowCastingMode.Off));
                            continue;
                        }
                    }
                    _propBatcher.Capture(source, parentFloor, floorRig, rig, conservatory, ShadowCastingMode.Off);
                }
                rig.ApplyState(default);
                rig.SetNightWarmGlow(0f);
            }

            if (rig.BedsideLamp != null)
            {
                _lightingController?.RegisterBedsideLamp(rig.BedsideLamp, room.floor_index);
            }
            _lightingController?.RegisterRoomVisualRig(rig);
            _cameraController?.RegisterRoomCenter(room.room_id, layout.Bounds.CenterOnFloor(floorY), room.floor_index);
            _interactionEffects?.RegisterRoom(rig);
        }

        private void SpawnAnchorProp(
            FurnitureAnchorDto anchor,
            Transform roomParent,
            FloorLayerRig floorRig,
            Dictionary<string, string> catalog)
        {
            if (anchor == null || string.IsNullOrEmpty(anchor.asset_key) || anchor.pos == null || anchor.pos.Length < 3)
            {
                return;
            }

            string path = null;
            catalog?.TryGetValue(anchor.asset_key, out path);
            GameObject prefab = _assetLibrary != null ? _assetLibrary.ResolveFurniturePrefab(anchor.asset_key, path) : null;
            if (prefab == null)
            {
                return;
            }

            // CRITICAL V2 FIX: Place props in floor-local space so cutaway lift moves all furniture cleanly with its floor!
            GameObject prop = Instantiate(prefab, roomParent, false);
            prop.name = $"{anchor.slot_id}_{anchor.asset_key}";
            prop.transform.localPosition = new Vector3((float)anchor.pos[0], (float)anchor.pos[1], (float)anchor.pos[2]);
            prop.transform.localRotation = Quaternion.Euler(0f, (float)anchor.facing_deg, 0f);
            if (anchor.asset_key == "foliage_indoor_monstera")
            {
                // The indoor corner slots have space for a 0.6 m wide potted plant.
                Bounds canopy = CalculateCombinedRendererBounds(prop);
                float width = Mathf.Max(canopy.size.x, canopy.size.z);
                if (width > 0.6f) prop.transform.localScale *= 0.6f / width;
            }
            else if (anchor.asset_key == "prop_hanging_planter" && _manifest.architecture != null)
            {
                float ceiling = roomParent.TransformPoint(Vector3.up * (float)_manifest.architecture.floor_height_m).y;
                float protrusion = CalculateCombinedRendererBounds(prop).max.y - ceiling;
                if (protrusion > 0f) prop.transform.position -= Vector3.up * protrusion;
            }
            WardLayoutBuilder.EnsureBuiltInStandardMaterials(prop, _assetLibrary);

            // Indoor furniture/props use grounded AO contact-shadow quads and never need to cast 4-cascade outdoor sun shadows
            Renderer[] propRenderers = prop.GetComponentsInChildren<Renderer>(true);
            for (int rIdx = 0; rIdx < propRenderers.Length; rIdx++)
            {
                if (propRenderers[rIdx] != null)
                {
                    propRenderers[rIdx].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            // Spawn grounded AO contact shadow into sibling ContactShadows root (keeps Room_<id> bounds pure for spatial audits!)
            if (floorRig != null
                && _contactShadowMat != null
                && ShouldHaveFloorContactShadow(anchor))
            {
                Bounds propBounds = CalculateCombinedRendererBounds(prop);
                if (propBounds.size.x > 0.22f && propBounds.size.z > 0.22f)
                {
                    Vector3 localCenter = floorRig.ContactShadowsRoot.InverseTransformPoint(propBounds.center);
                    localCenter.y = 0.008f;
                    // Inset slightly (0.94x) so soft AO grounds the base without bleeding outside walls
                    Vector2 shadowSize = new Vector2(propBounds.size.x * 0.94f, propBounds.size.z * 0.94f);
                    bool isRound = IsRoundFurniture(anchor.asset_key);
                    floorRig.ContactShadows.Add(new ContactShadow(localCenter, shadowSize, isRound ? 0.95f : 0.42f, 0.30f));
                }
            }
        }

        private CharacterMotionPresenter GetOrSpawnAgent(AgentStateDto dto)
        {
            if (_agents.TryGetValue(dto.agent_id, out CharacterMotionPresenter existing) && existing != null)
            {
                return existing;
            }

            GameObject root = new GameObject($"Agent_{dto.agent_id}");
            root.transform.SetParent(_agentsRoot, false);

            string path = null;
            if (_manifest?.character_catalog != null && !string.IsNullOrEmpty(dto.archetype))
            {
                _manifest.character_catalog.TryGetValue(dto.archetype, out path);
            }

            GameObject prefab = _assetLibrary != null ? _assetLibrary.ResolveCharacterPrefab(dto.archetype, path) : null;
            Transform visualRoot;
            if (prefab != null)
            {
                GameObject model = Instantiate(prefab, root.transform, false);
                model.name = "Visual";
                WardLayoutBuilder.EnsureBuiltInStandardMaterials(model, _assetLibrary);
                visualRoot = model.transform;
            }
            else
            {
                visualRoot = WardLayoutBuilder.CreateFallbackCharacterVisual(root.transform, dto.role, _fallbackAccentMat, _fallbackWallMat);
            }

            CharacterMotionPresenter presenter = root.AddComponent<CharacterMotionPresenter>();
            presenter.Initialize(dto.agent_id, dto.role, visualRoot);

            if (_assetLibrary != null)
            {
                AnimationClip[] clips = _assetLibrary.ResolveCharacterClips(dto.archetype, path);
                if (clips != null && clips.Length > 0)
                {
                    presenter.BindAnimationClips(clips);
                }
            }

            if (_manifest != null)
            {
                presenter.BindSpatialContext(_manifest, this);
            }

            _agents[dto.agent_id] = presenter;
            _agentPresenters.Add(presenter);
            return presenter;
        }

        private Vector3 ComputeFloorTargetPos(int floorIndex, float baseY)
        {
            if (_viewMode == FloorViewMode.ExplodedDeck)
                return floorIndex * new Vector3(ExplodedDrawerSlideX, ExplodedFloorSpacingY, ExplodedDrawerSlideZ);
            return Vector3.up * (baseY + (IsFloorVisible(floorIndex) ? 0f : CutawayLiftMeters));
        }

        private void OnExplodedFloorClicked(int floorIndex)
        {
            if (_viewMode != FloorViewMode.ExplodedDeck) return;
            int clamped = Mathf.Clamp(floorIndex, 0, FloorCount - 1);
            if (clamped != _selectedFloorIndex)
            {
                SetViewMode(FloorViewMode.ExplodedDeck, clamped, false);
            }
        }

        private void HandleFloorKeyboardShortcuts()
        {
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)
                || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0))
            {
                SetViewMode(FloorViewMode.FullBuilding, null, false);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1))
            {
                SetActiveFloor(0, false);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2))
            {
                if (FloorCount > 1) SetActiveFloor(1, false);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3))
            {
                if (FloorCount > 2) SetActiveFloor(2, false);
            }
            else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.Keypad4))
            {
                if (FloorCount > 3) SetActiveFloor(3, false);
            }
            else if (Input.GetKeyDown(KeyCode.PageUp))
            {
                StepFloor(+1, false);
            }
            else if (Input.GetKeyDown(KeyCode.PageDown))
            {
                StepFloor(-1, false);
            }
            else if (Input.GetKeyDown(KeyCode.Tab))
            {
                CycleViewMode(false);
            }
        }

        private void UpdateSealedMacroIndoorOcclusion(Camera cam)
        {
            Vector3 cameraPosition = cam ? cam.transform.position : Vector3.zero;
            bool isNearBuilding = cam && (cam.orthographic ? cam.orthographicSize < 31f
                : _footprintBounds.SqrDistance(cameraPosition) <= 14f * 14f);
            bool sealedBuilding = _viewMode == FloorViewMode.FullBuilding && !AutoFrontWallHalfDrop;
            bool nearRoleplay = isNearBuilding && !cam.orthographic
                && _cameraController && _cameraController.ExternalCameraControl;
            bool withinBuilding = nearRoleplay && _footprintBounds.Contains(cameraPosition);
            int sealedFloors = 0;

            foreach (FloorLayerRig rig in _floorLayers.Values)
            {
                bool cullFloorIndoor = (_viewMode == FloorViewMode.StackedCutaway || _viewMode == FloorViewMode.SoloFloor)
                    && rig.FloorIndex < _selectedFloorIndex;
                if (sealedBuilding || withinBuilding)
                {
                    cullFloorIndoor = !isNearBuilding;
                    if (nearRoleplay)
                    {
                        float floorMidY = rig.CurrentPos.y + _floorHeightMeters * 0.5f;
                        float floorDistance = Mathf.Abs(cameraPosition.y - floorMidY);
                        // Inside the footprint the next slab already blocks the adjacent storey.
                        cullFloorIndoor = floorDistance > _floorHeightMeters * (withinBuilding ? 0.5f : 1.15f);
                    }
                }
                if (cullFloorIndoor) sealedFloors |= 1 << rig.FloorIndex;
                if (rig.IndoorRenderersCulled == cullFloorIndoor) continue;
                rig.IndoorRenderersCulled = cullFloorIndoor;
                if (rig.ContactShadowsRoot) rig.ContactShadowsRoot.gameObject.SetActive(!cullFloorIndoor);
                if (rig.MergedPropsRoot) rig.MergedPropsRoot.SetActive(!cullFloorIndoor);
                foreach (Renderer renderer in rig.UnbatchedIndoorRenderers)
                    if (renderer) renderer.forceRenderingOff = cullFloorIndoor;
            }

            _lightingController?.SetCloseIndoorView(isNearBuilding);
            _lightingController?.SetSealedIndoorFloors(sealedFloors);

            bool isOrthoCutaway = cam && cam.orthographic && cam.orthographicSize <= 35f;
            bool tightSingleCascade = withinBuilding || isOrthoCutaway;
            int targetCascades = tightSingleCascade ? 1 : 2;
            float targetShadowDist = withinBuilding ? 75f : (isOrthoCutaway ? 218f : 320f);
            _lightingController?.SetTightSingleCascadeShadowResolution(tightSingleCascade);
            if (QualitySettings.antiAliasing != 0)
            {
                QualitySettings.antiAliasing = 0;
            }
            if (QualitySettings.shadowCascades != targetCascades)
            {
                QualitySettings.shadowCascades = targetCascades;
            }
            if (Mathf.Abs(QualitySettings.shadowDistance - targetShadowDist) > 0.5f)
            {
                QualitySettings.shadowDistance = targetShadowDist;
            }
        }

        private void UpdateFloorViewAnimation(float dt)
        {
            _anyFloorMoving = false;
            float clampedDt = Mathf.Clamp(dt, 0.001f, 0.08f);

            foreach (KeyValuePair<int, FloorLayerRig> kvp in _floorLayers)
            {
                AnimateFloorRig(kvp.Value, clampedDt);
            }

            if (_roofParapetRig != null)
            {
                AnimateFloorRig(_roofParapetRig, clampedDt);
            }
        }

        private void AnimateFloorRig(FloorLayerRig rig, float dt)
        {
            if (rig == null || rig.Root == null || !rig.Root.activeSelf) return;
            bool half = !PaperLanternMode && AutoFrontWallHalfDrop && (_viewMode == FloorViewMode.FullBuilding ||
                (_viewMode != FloorViewMode.ExplodedDeck && rig.FloorIndex == _selectedFloorIndex));
            float fade = Mathf.MoveTowards(rig.Fade, rig.TargetVisible ? 1f : 0f, dt * 2.8f);
            bool changed = fade != rig.Fade || rig.RefreshSurfaces;
            for (int i = 0; i < Directions.Length; ++i)
            {
                float target = half && Vector3.Dot(Directions[i],toCamera) > .25f ? .18f : 1f;
                float alpha = Mathf.MoveTowards(rig.FrontAlpha[i],target,dt * 3f);
                changed |= alpha != rig.FrontAlpha[i];
                rig.FrontAlpha[i] = alpha;
            }
            if (changed && rig.Surfaces != null)
            {
                surfaceBlock ??= new MaterialPropertyBlock();
                foreach (var entry in rig.Surfaces)
                {
                    var surface = entry.Renderer;
                    if (!surface) continue;
                    float alpha = fade;
                    if (entry.Direction >= 0) alpha *= rig.FrontAlpha[entry.Direction];
                    bool dither = alpha < 0.999f && entry.Dithered != null;
                    if (entry.UsingDither != dither)
                    {
                        surface.sharedMaterials = dither ? entry.Dithered : entry.Original;
                        entry.UsingDither = dither;
                    }
                    if (alpha >= 0.999f && !entry.HasFixtureProperties)
                    {
                        surface.SetPropertyBlock(null);
                        continue;
                    }
                    if (entry.HasFixtureProperties) surface.GetPropertyBlock(surfaceBlock);
                    else surfaceBlock.Clear();
                    surfaceBlock.SetFloat(WallFadeAlphaId, alpha >= 0.999f ? 1f : alpha);
                    surface.SetPropertyBlock(surfaceBlock);
                }
            }
            rig.RefreshSurfaces = false;
            rig.Fade = fade;

            Vector3 delta = rig.TargetPos - rig.CurrentPos;
            _anyFloorMoving |= delta.sqrMagnitude > 0f;
            if (delta.sqrMagnitude > 0.0001f)
            {
                rig.CurrentPos = Vector3.SmoothDamp(
                    rig.CurrentPos,
                    rig.TargetPos,
                    ref rig.Velocity,
                    FloorAnimSmoothTime,
                    Mathf.Infinity,
                    dt);
                rig.Root.transform.localPosition = rig.CurrentPos;
            }
            else if (delta.sqrMagnitude > 0f)
            {
                rig.CurrentPos = rig.TargetPos;
                rig.Velocity = Vector3.zero;
                rig.Root.transform.localPosition = rig.TargetPos;
            }

            if (!rig.TargetVisible && rig.Fade == 0f && rig.Root.activeSelf
                && (rig.TargetPos - rig.CurrentPos).sqrMagnitude <= HiddenDeactivateEpsilon * HiddenDeactivateEpsilon)
            {
                rig.Root.SetActive(false);
            }
        }

        private void UpdateElevatorCabs(float dt)
        {
            if (_elevatorCabs.Count == 0) return;

            float alpha = 1f - Mathf.Exp(-7.5f * Mathf.Clamp(dt, 0.001f, 0.1f));
            float maxVisibleY = GetFloorYOffset(HighestVisibleFloorIndex);


            for (int i = 0; i < _elevatorCabs.Count; i++)
            {
                ElevatorCabRig cab = _elevatorCabs[i];
                if (cab == null || cab.Root == null) continue;

                cab.CurrentY = Mathf.Lerp(cab.CurrentY, cab.TargetY, alpha);
                bool visible;
                if (_viewMode == FloorViewMode.ExplodedDeck || _viewMode == FloorViewMode.FullBuilding)
                {
                    visible = true;
                }
                else
                {
                    visible = cab.CurrentY <= maxVisibleY + 0.55f;
                }

                if (cab.Root.gameObject.activeSelf != visible)
                {
                    cab.Root.gameObject.SetActive(visible);
                }

                if (!visible && cab.CabLight && cab.CabLight.enabled) cab.CabLight.enabled = false;
                if (visible)
                {
                    cab.Root.position = MapLogicalElevatorPosToVisual(cab.CurrentY, cab.BaseXZ);
                    float slide = cab.DoorOpen01 * 0.34f;
                    if (cab.DoorL != null)
                    {
                        cab.DoorL.localPosition = cab.DoorLClosedPos + new Vector3(-slide, 0f, 0f);
                    }
                    if (cab.DoorR != null)
                    {
                        cab.DoorR.localPosition = cab.DoorRClosedPos + new Vector3(slide, 0f, 0f);
                    }
                    if (cab.CabLight != null)
                    {
                        float baseWarm = _lightingController != null
                            ? Mathf.Lerp(0.18f, 1.05f, _lightingController.CurrentNightFactor)
                            : 0.45f;
                        cab.CabLight.intensity = baseWarm + cab.DoorOpen01 * 0.55f;
                        cab.CabLight.enabled = cab.CabLight.intensity > 0.02f;
                    }
                }
            }
        }

        private Camera GetRenderCamera()
        {
            if (!_cachedCamera)
                _cachedCamera = _cameraController ? _cameraController.ControlledCamera : Camera.main;
            return _cachedCamera;
        }

        private void OnEnable() => Camera.onPreCull += HandleCameraPreCull;

        private void OnDisable()
        {
            Camera.onPreCull -= HandleCameraPreCull;
            _lastSubmittedFrame = -1;
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowDistance = 320f;
            _lightingController?.SetTightSingleCascadeShadowResolution(false);
        }

        private void LateUpdate() => SubmitInstancedBatchesForCurrentFrame();

        private void HandleCameraPreCull(Camera camera) => SubmitInstancedBatches(camera);

        internal void SubmitInstancedBatchesForCurrentFrame() => SubmitInstancedBatches(null);

        private void SubmitInstancedBatches(Camera camera)
        {
            if (!isActiveAndEnabled || !_architectureRoot) return;
            if (Application.isPlaying)
            {
                int frame = Time.frameCount;
                if (_lastSubmittedFrame == frame) return;
                _lastSubmittedFrame = frame;
                camera = null;
            }
            else if (!camera) return;

            UpdateSealedMacroIndoorOcclusion(camera ? camera : GetRenderCamera());
            bool useInstancing = SystemInfo.supportsInstancing;
            if (useInstancing) _propBatcher.Submit(_campusRoot, camera);

            int count = 0;
            foreach (CharacterMotionPresenter presenter in _agentPresenters)
            {
                if (!presenter || !presenter.isActiveAndEnabled) continue;
                string room = presenter.CurrentRoomId;
                int floorIndex = presenter.VisualFloorIndex;
                bool indoorRoom = _roomLayouts.TryGetValue(room ?? string.Empty, out var layout)
                    && layout.RoomType?.IndexOf("courtyard", StringComparison.OrdinalIgnoreCase) < 0;
                bool sealedRoom = indoorRoom && !presenter.IsRidingElevator
                    && !string.Equals(room, "F4_living_room", StringComparison.OrdinalIgnoreCase)
                    && _floorLayers.TryGetValue(floorIndex, out var floor) && floor.IndoorRenderersCulled;
                presenter.SetIndoorVisualCulled(sealedRoom);
                bool cullCharShadow = sealedRoom || (indoorRoom
                    && !string.Equals(room, "F4_living_room", StringComparison.OrdinalIgnoreCase));
                presenter.SetIndoorShadowCulled(cullCharShadow);
                if (sealedRoom || !useInstancing) continue;

                string pose = presenter.CurrentPose;
                if (!_contactShadowMat || !_agentShadowMesh || presenter.ActiveClipName == "LieInBed"
                    || string.Equals(pose, "lying", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(pose, "LieInBed", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(pose, "lie_bed", StringComparison.OrdinalIgnoreCase)) continue;
                Vector3 position = presenter.transform.position + Vector3.up * 0.012f;
                _agentShadowMatrices[count++] = Matrix4x4.Translate(position);
                if (count != _agentShadowMatrices.Length) continue;
                DrawAgentShadows(count, camera);
                count = 0;
            }
            if (count != 0) DrawAgentShadows(count, camera);
        }

        private void DrawAgentShadows(int count, Camera camera)
        {
            Graphics.DrawMeshInstanced(_agentShadowMesh, 0, _contactShadowMat, _agentShadowMatrices,
                count, _agentShadowProperties, ShadowCastingMode.Off, false, gameObject.layer,
                camera, LightProbeUsage.Off);
        }

        internal readonly struct ContactShadow
        {
            public readonly Vector3 Center;
            public readonly Vector2 Size;
            public readonly float Roundness;
            public readonly float Opacity;

            public ContactShadow(Vector3 center, Vector2 size, float roundness, float opacity)
            {
                Center = center;
                Size = size;
                Roundness = roundness;
                Opacity = opacity;
            }
        }

        private static void WriteContactQuad(ContactShadow shadow, Vector3[] vertices, Vector2[] uvs, int[] triangles, int index)
        {
            int v = index * 4, t = index * 6;
            float x = Mathf.Max(0.28f, shadow.Size.x) * 0.5f, z = Mathf.Max(0.28f, shadow.Size.y) * 0.5f;
            vertices[v] = shadow.Center + new Vector3(-x, 0f, -z);
            vertices[v + 1] = shadow.Center + new Vector3(-x, 0f, z);
            vertices[v + 2] = shadow.Center + new Vector3(x, 0f, z);
            vertices[v + 3] = shadow.Center + new Vector3(x, 0f, -z);
            uvs[v] = Vector2.zero;
            uvs[v + 1] = Vector2.up;
            uvs[v + 2] = Vector2.one;
            uvs[v + 3] = Vector2.right;
            triangles[t] = v;
            triangles[t + 1] = v + 1;
            triangles[t + 2] = v + 2;
            triangles[t + 3] = v;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }

        private void BuildFloorContactShadows(FloorLayerRig layer)
        {
            int count = layer.ContactShadows.Count;
            if (count == 0 || !_contactShadowMat) return;
            var verts = new Vector3[count * 4];
            var uv = new Vector2[verts.Length];
            var settings = new Vector4[verts.Length];
            var indices = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                ContactShadow shadow = layer.ContactShadows[i];
                WriteContactQuad(shadow, verts, uv, indices, i);
                Vector4 parameters = new Vector4(shadow.Roundness, 0.42f, 1f, shadow.Opacity);
                for (int j = 0; j < 4; j++) settings[i * 4 + j] = parameters;
            }

            var mesh = new Mesh
            {
                name = "Furniture contact shadows",
                indexFormat = verts.Length > 65534 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                vertices = verts,
                uv = uv,
                triangles = indices
            };
            mesh.SetUVs(1, settings);
            _generatedArchitectureMeshes.Add(mesh);
            layer.ContactShadowsRoot.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = layer.ContactShadowsRoot.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _contactShadowMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            layer.ContactShadows.Clear();
        }

        private void EnsureAgentShadowMesh()
        {
            if (!_contactShadowMat || _agentShadowMesh) return;
            var vertices = new Vector3[4];
            var uv = new Vector2[4];
            var triangles = new int[6];
            WriteContactQuad(new ContactShadow(Vector3.zero, new Vector2(0.76f, 0.76f), 1f, 0.38f),
                vertices, uv, triangles, 0);
            _agentShadowMesh = new Mesh { name = "Character contact shadow", vertices = vertices, uv = uv, triangles = triangles };
            _agentShadowProperties = new MaterialPropertyBlock();
            _agentShadowProperties.SetFloat("_Opacity", 0.38f);
            _agentShadowProperties.SetFloat("_Roundness", 1f);
        }

        internal sealed class InstancedPropBatcher
        {
            private const int Capacity = 1023;
            private static readonly int ColorId = Shader.PropertyToID("_Color");
            private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

            internal sealed class Instance
            {
                internal Matrix4x4 LocalMatrix;
                internal Vector4 Color;
                internal Vector4 Emission;
                internal Vector4 MaterialColor;
                internal Chunk PackedChunk;
                internal int PackedSlot;
                internal int FloorSlot;
                internal bool Conservatory;

                internal void SetEmission(Color? color, Color emission)
                {
                    Color = color.HasValue ? ShaderColor(color.Value) : MaterialColor;
                    Emission = ShaderColor(emission);
                    if (PackedChunk == null) return;
                    PackedChunk.Colors[PackedSlot] = Color;
                    PackedChunk.Emissions[PackedSlot] = Emission;
                    PackedChunk.Dirty = true;
                }

                internal static Vector4 ShaderColor(Color value) =>
                    QualitySettings.activeColorSpace == ColorSpace.Linear ? value.linear : value;
            }

            internal sealed class Chunk
            {
                internal readonly Matrix4x4[] Matrices;
                internal readonly float[] Fades;
                internal readonly Vector4[] Colors;
                internal readonly Vector4[] Emissions;
                internal readonly MaterialPropertyBlock Properties = new MaterialPropertyBlock();
                internal int Count;
                internal bool Dirty;

                internal Chunk(int size, bool dynamic, bool fade)
                {
                    Matrices = new Matrix4x4[size];
                    if (fade) Fades = new float[size];
                    if (!dynamic) return;
                    Colors = new Vector4[size];
                    Emissions = new Vector4[size];
                }
            }

            private sealed class Bucket
            {
                internal readonly List<Instance> Instances = new List<Instance>();
                internal readonly List<Chunk> Chunks = new List<Chunk>();
            }

            private struct FloorState
            {
                internal FloorLayerRig Floor;
                internal Matrix4x4 ToWorld;
                internal float Fade;
                internal bool Active;
                internal bool Culled;
            }

            [NonSerialized] private readonly Dictionary<(Mesh mesh, int sub, Material material, ShadowCastingMode shadow,
                bool receive, int layer, bool dynamic, bool fade), Bucket> _buckets =
                new Dictionary<(Mesh, int, Material, ShadowCastingMode, bool, int, bool, bool), Bucket>();
            [NonSerialized] private readonly List<FloorState> _floors = new List<FloorState>(5) { default };
            [NonSerialized] private bool _repack = true;

            internal void Clear()
            {
                _buckets.Clear();
                _floors.Clear();
                _floors.Add(default);
                _repack = true;
            }

            private int GetFloorSlot(FloorLayerRig floor)
            {
                if (floor == null) return 0;
                for (int i = 1; i < _floors.Count; i++)
                {
                    if (_floors[i].Floor == floor) return i;
                }
                _floors.Add(new FloorState { Floor = floor });
                return _floors.Count - 1;
            }

            internal void Capture(Renderer source, Transform space, FloorLayerRig floor, WardRoomVisualRig rig,
                bool conservatory, ShadowCastingMode shadow)
            {
                if (SystemInfo.supportsInstancing && source is MeshRenderer renderer
                    && renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh
                    && CaptureRenderer(renderer, filter.sharedMesh, space, GetFloorSlot(floor), rig, conservatory, shadow))
                {
                    renderer.forceRenderingOff = true;
                }
                else if (!conservatory)
                {
                    floor.UnbatchedIndoorRenderers.Add(source);
                }
            }

            private bool CaptureRenderer(MeshRenderer renderer, Mesh mesh, Transform space, int floorSlot,
                WardRoomVisualRig rig, bool conservatory, ShadowCastingMode shadow)
            {
                Material[] materials = renderer.sharedMaterials;
                if (materials.Length == 0 || materials.Length > mesh.subMeshCount) return false;
                var kind = rig ? rig.GetEmissiveKind(renderer) : WardRoomVisualRig.EmissiveKind.None;

                foreach (Material material in materials)
                {
                    if (!material) continue;
                    if (!material.enableInstancing || !material.shader.isSupported) return false;
                    if (floorSlot != 0 && !material.HasProperty(WallFadeAlphaId)) return false;
                    if (kind != WardRoomVisualRig.EmissiveKind.None && material.shader.name != "QingHe/StylizedGouacheLit") return false;
                }

                Matrix4x4 localMatrix = space.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int sub = 0; sub < materials.Length; sub++)
                {
                    Material material = materials[sub];
                    if (!material) continue;
                    bool dynamic = kind != WardRoomVisualRig.EmissiveKind.None;
                    bool fade = floorSlot != 0 && material.HasProperty(WallFadeAlphaId);
                    var key = (mesh, sub, material, shadow, renderer.receiveShadows, renderer.gameObject.layer, dynamic, fade);
                    if (!_buckets.TryGetValue(key, out Bucket bucket))
                    {
                        bucket = new Bucket();
                        _buckets.Add(key, bucket);
                    }

                    var instance = new Instance { LocalMatrix = localMatrix, FloorSlot = floorSlot, Conservatory = conservatory };
                    if (dynamic)
                    {
                        instance.MaterialColor = instance.Color = Instance.ShaderColor(material.GetColor(ColorId));
                        instance.Emission = Instance.ShaderColor(material.GetColor(EmissionId));
                        rig.AddInstancedFixture(renderer, kind, instance);
                    }
                    bucket.Instances.Add(instance);
                }
                _repack = true;
                return true;
            }

            internal void Submit(Transform campus, Camera camera)
            {
                if (_buckets.Count == 0) return;
                for (int i = 0; i < _floors.Count; i++)
                {
                    FloorState state = _floors[i];
                    FloorLayerRig floor = state.Floor;
                    Transform root = floor == null ? campus : floor.Root.transform;
                    bool active = root && root.gameObject.activeInHierarchy;
                    float fade = floor == null ? 1f : floor.Fade;
                    bool culled = floor != null && floor.IndoorRenderersCulled;
                    Matrix4x4 matrix = root ? root.localToWorldMatrix : Matrix4x4.identity;
                    if (state.Active == active && state.Fade == fade && state.Culled == culled && state.ToWorld == matrix) continue;
                    state.Active = active;
                    state.Fade = fade;
                    state.Culled = culled;
                    state.ToWorld = matrix;
                    _floors[i] = state;
                    _repack = true;
                }

                foreach (var pair in _buckets)
                {
                    var key = pair.Key;
                    Bucket bucket = pair.Value;
                    if (_repack) Repack(bucket, key.dynamic, key.fade);
                    for (int i = 0; i < bucket.Chunks.Count; i++)
                    {
                        Chunk chunk = bucket.Chunks[i];
                        if (chunk.Count == 0) break;
                        if (chunk.Dirty)
                        {
                            if (key.fade) chunk.Properties.SetFloatArray(WallFadeAlphaId, chunk.Fades);
                            if (key.dynamic)
                            {
                                chunk.Properties.SetVectorArray(ColorId, chunk.Colors);
                                chunk.Properties.SetVectorArray(EmissionId, chunk.Emissions);
                            }
                            chunk.Dirty = false;
                        }
                        Graphics.DrawMeshInstanced(key.mesh, key.sub, key.material, chunk.Matrices, chunk.Count,
                            chunk.Properties, key.shadow, key.receive, key.layer, camera, LightProbeUsage.Off);
                    }
                }
                _repack = false;
            }

            internal void AllocateChunks()
            {
                foreach (var pair in _buckets)
                {
                    Bucket bucket = pair.Value;
                    for (int start = 0; start < bucket.Instances.Count; start += Capacity)
                        bucket.Chunks.Add(new Chunk(Math.Min(Capacity, bucket.Instances.Count - start),
                            pair.Key.dynamic, pair.Key.fade));
                }
            }

            private void Repack(Bucket bucket, bool dynamic, bool fade)
            {
                foreach (Chunk chunk in bucket.Chunks) chunk.Count = 0;

                int count = 0;
                foreach (Instance instance in bucket.Instances)
                {
                    instance.PackedChunk = null;
                    FloorState state = _floors[instance.FloorSlot];
                    if (!state.Active || state.Fade <= 0.004f || state.Culled && !instance.Conservatory) continue;
                    Chunk chunk = bucket.Chunks[count++ / Capacity];
                    int slot = chunk.Count++;
                    chunk.Matrices[slot] = state.ToWorld * instance.LocalMatrix;
                    if (fade) chunk.Fades[slot] = state.Fade;
                    if (dynamic)
                    {
                        chunk.Colors[slot] = instance.Color;
                        chunk.Emissions[slot] = instance.Emission;
                        instance.PackedChunk = chunk;
                        instance.PackedSlot = slot;
                    }
                    chunk.Dirty = true;
                }
            }
        }

        internal readonly struct StaticSource
        {
            internal readonly MeshRenderer Renderer;
            internal readonly Mesh Mesh;
            internal readonly Material[] Materials;
            internal readonly ShadowCastingMode Shadows;

            internal StaticSource(MeshRenderer renderer, Mesh mesh, Material[] materials, ShadowCastingMode shadows)
            {
                Renderer = renderer;
                Mesh = mesh;
                Materials = materials;
                Shadows = shadows;
            }
        }

        private sealed class StaticGeometry
        {
            internal readonly List<Vector3> Vertices = new List<Vector3>();
            internal readonly List<Vector3> Normals = new List<Vector3>();
            internal readonly List<Vector4> Tangents = new List<Vector4>();
            internal readonly List<Color> Colors = new List<Color>();
            internal readonly List<Vector2> TextureCoordinates = new List<Vector2>();
            [NonSerialized] internal readonly List<Vector4> SurfaceData = new List<Vector4>();
            [NonSerialized] internal readonly List<Vector2> ArraySlices = new List<Vector2>();
            internal readonly List<int> Triangles = new List<int>();
            internal bool HasSurfaceData;
            internal bool HasArraySlices;
        }

#if !UNITY_EDITOR
        [NonSerialized] private readonly Dictionary<Mesh, Mesh> _architectureReadbackMeshes = new Dictionary<Mesh, Mesh>();
#endif

        private void BuildMergedArchitecture()
        {
#if UNITY_EDITOR
            MergeArchitecture();
#else
            try
            {
                MergeArchitecture();
            }
            finally
            {
                foreach (Mesh mesh in _architectureReadbackMeshes.Values)
                    if (mesh) WardLayoutBuilder.SafeDestroy(mesh);
                _architectureReadbackMeshes.Clear();
            }
#endif
        }

        private void MergeArchitecture()
        {
            var grounds = new List<StaticSource>();
            CollectStaticSources(_plinthRoot, grounds, true);
            CollectStaticSources(_campusRoot, grounds, true);
            if (grounds.Count > 0)
            {
                Transform mergedGrounds = new GameObject("Merged_CampusAndPlinth").transform;
                mergedGrounds.SetParent(_campusRoot, false);
                var coreSlabs = new List<StaticSource>();
                var quadrants = new[]
                {
                    new List<StaticSource>(),
                    new List<StaticSource>(),
                    new List<StaticSource>(),
                    new List<StaticSource>()
                };
                foreach (StaticSource src in grounds)
                {
                    Bounds b = src.Renderer.bounds;
                    if (b.extents.x > 28f || b.extents.z > 24f)
                    {
                        coreSlabs.Add(src);
                    }
                    else
                    {
                        Vector3 c = b.center;
                        int q = (c.x >= 0f ? 1 : 0) | (c.z >= 0f ? 2 : 0);
                        quadrants[q].Add(src);
                    }
                }
                if (coreSlabs.Count > 0)
                {
                    Transform coreRoot = new GameObject("Merged_CampusCoreSlabs").transform;
                    coreRoot.SetParent(mergedGrounds, false);
                    CombineStaticRenderersByMaterial(coreRoot, coreSlabs, true, null, -1);
                }
                for (int q = 0; q < 4; q++)
                {
                    if (quadrants[q].Count == 0) continue;
                    Transform quadRoot = new GameObject("Merged_CampusQuad_" + q).transform;
                    quadRoot.SetParent(mergedGrounds, false);
                    CombineStaticRenderersByMaterial(quadRoot, quadrants[q], true, null, -1);
                }
            }

            var canonical = new List<StaticSource>();
            var cumulativeLowerWholeShell = new List<StaticSource>();
            var stackedCutawaySources = new List<StaticSource>();
            var orderedLayers = new List<FloorLayerRig>(_floorLayers.Values);
            orderedLayers.Sort((a, b) => a.FloorIndex.CompareTo(b.FloorIndex));
            foreach (FloorLayerRig layer in orderedLayers)
            {
                layer.MergedPropsRoot = MergeFloorProps(layer, layer.StaticIndoorProps, false);
                layer.MergedConservatoryPropsRoot = MergeFloorProps(layer, layer.StaticConservatoryProps, true);
                var sources = new List<StaticSource>();
                CollectStaticSources(layer.Shell, sources, false);
                foreach (GameObject top in layer.InteriorTops)
                {
                    // The procedural 4F skylight is a sibling of the imported shell.
                    if (!layer.Shell || !top.transform.IsChildOf(layer.Shell))
                        CollectStaticSources(top.transform, sources, false);
                }
                if (sources.Count == 0) continue;
                layer.MergedRoot = new GameObject("Merged_FloorShell");
                layer.MergedRoot.transform.SetParent(layer.Root.transform, false);

                var groups = new Dictionary<(int visibility, int direction), List<StaticSource>>();
                foreach (StaticSource source in sources)
                {
                    Transform renderer = source.Renderer.transform;
                    int visibility = IsUnder(renderer, layer.InteriorTops) ? 1
                        : IsUnder(renderer, layer.SolidFacades) ? 2
                        : IsUnder(renderer, layer.UpperFacadeObjects) ? 3 : 0;
                    int direction = layer.Facades.TryGetValue(source.Renderer, out int d) ? d : -1;
                    var key = (visibility, direction);
                    if (!groups.TryGetValue(key, out var group))
                    {
                        group = new List<StaticSource>();
                        groups.Add(key, group);
                    }
                    group.Add(source);
                }

                foreach (var pair in groups)
                {
                    var (visibility, direction) = pair.Key;
                    string groupName = visibility switch
                    {
                        1 => "Merged_InteriorTops",
                        2 => "Merged_SolidFacade",
                        3 => "Merged_UpperFacade",
                        _ => "Merged_FloorBase"
                    };
                    var group = new GameObject(direction < 0 ? groupName : groupName + "_" + direction);
                    group.transform.SetParent(layer.MergedRoot.transform, false);
                    CombineStaticRenderersByMaterial(group.transform, pair.Value, true, layer, direction);
                    if (visibility == 1) layer.InteriorTops.Add(group);
                    else if (visibility == 2) layer.SolidFacades.Add(group);
                    else if (visibility == 3) layer.UpperFacadeObjects.Add(group);
                }

                var wholeShell = new List<StaticSource>(sources.Count);
                var openShell = new List<StaticSource>();
                foreach (var pair in groups)
                {
                    bool open = pair.Key.visibility == 0 || pair.Key.visibility == 3;
                    foreach (StaticSource source in pair.Value)
                    {
                        if (!source.Renderer.forceRenderingOff) continue;
                        wholeShell.Add(source);
                        if (open) openShell.Add(source);
                    }
                }
                canonical.AddRange(wholeShell);
                layer.MergedWholeShellRoot = BuildStaticShellRoot("Merged_FloorWholeShell", layer.Root.transform, wholeShell);
                layer.MergedOpenCutawayShellRoot = BuildStaticShellRoot("Merged_FloorOpenCutawayShell", layer.Root.transform, openShell);
                if (layer.FloorIndex >= 2 && cumulativeLowerWholeShell.Count > 0)
                {
                    layer.MergedCumulativeLowerShellRoot = BuildStaticShellRoot(
                        $"Merged_CumulativeLowerShells_Below{layer.FloorIndex + 1}F",
                        _architectureRoot,
                        cumulativeLowerWholeShell);
                }
                if (layer.FloorIndex >= 1 && cumulativeLowerWholeShell.Count > 0 && openShell.Count > 0)
                {
                    stackedCutawaySources.Clear();
                    stackedCutawaySources.AddRange(cumulativeLowerWholeShell);
                    stackedCutawaySources.AddRange(openShell);
                    layer.MergedStackedCutawayShellRoot = BuildStaticShellRoot(
                        $"Merged_StackedCutawayShell_{layer.FloorIndex + 1}F",
                        _architectureRoot,
                        stackedCutawaySources);
                }
                cumulativeLowerWholeShell.AddRange(wholeShell);
            }

            if (_roofParapetRig != null)
            {
                var roof = new List<StaticSource>();
                CollectStaticSources(_roofParapetRig.Shell, roof, false);
                _roofParapetRig.MergedRoot = new GameObject("Merged_Roof");
                _roofParapetRig.MergedRoot.transform.SetParent(_roofParapetRig.Root.transform, false);
                CombineStaticRenderersByMaterial(_roofParapetRig.MergedRoot.transform, roof, true, null, -1);
                foreach (StaticSource source in roof)
                    if (source.Renderer.forceRenderingOff) canonical.Add(source);
            }
            _canonicalBuildingMergedRoot = BuildStaticShellRoot("Merged_CanonicalBuilding", _architectureRoot, canonical);
            ReleaseGouacheArrayBlitRt();
        }

        private GameObject BuildStaticShellRoot(string name, Transform parent, List<StaticSource> sources)
        {
            if (sources.Count == 0) return null;
            var root = new GameObject(name);
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            if (CombineStaticRenderersByMaterial(root.transform, sources, false, null, -1) == sources.Count)
                return root;

            WardLayoutBuilder.SafeDestroy(root);
            return null;
        }

        private static bool IsUnder(Transform renderer, List<GameObject> roots)
        {
            foreach (GameObject root in roots)
                if (renderer == root.transform || renderer.IsChildOf(root.transform)) return true;
            return false;
        }

        private GameObject MergeFloorProps(FloorLayerRig layer, List<StaticSource> sources, bool conservatory)
        {
            if (sources.Count == 0) return null;
            var merged = new GameObject(conservatory ? "Merged_ConservatoryProps" : "Merged_FloorProps");
            Transform floor = layer.Root.transform;
            merged.transform.SetParent(floor, false);
            CombineStaticRenderersByMaterial(merged.transform, sources, suppressSources: true, null, -1);
            foreach (StaticSource source in sources)
                if (!source.Renderer.forceRenderingOff)
                    _propBatcher.Capture(source.Renderer, floor, layer, null, conservatory, ShadowCastingMode.Off);
            sources.Clear();
            return merged;
        }

        private static void CollectStaticSources(Transform root, List<StaticSource> output, bool grade)
        {
            if (!root) return;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || renderer.forceRenderingOff || renderer.HasPropertyBlock()
                    || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                Mesh mesh = filter.sharedMesh;
                Material[] materials = renderer.sharedMaterials;
                if (materials.Length == 0 || materials.Length > mesh.subMeshCount) continue;
                string n = renderer.name;
                bool flat = grade && (renderer.bounds.max.y <= 0.16f || ContainsAny(n,
                    "Plinth_TravertineBase", "Garden_StonePromenade", "Garden_ReflectingPool",
                    "Campus_PlinthAndHardscape", "Campus_ManicuredLawn", "Campus_DrivewayAndPaths", "Campus_NorthLotusPondWater"));
                bool softInterior = !grade && ContainsAny(n, "Shell_FloorRugs", "Shell_CurtainsAndDecor",
                    "Shell_Handrail", "Shell_CorridorGlow");
                bool parkDetail = grade && IsFineParkDetail(renderer.transform, root);
                bool transparentGlass = IsTransparentGlassRenderer(n, materials);
                if (transparentGlass)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                else if (softInterior || parkDetail)
                {
                    renderer.receiveShadows = true;
                }
                ShadowCastingMode shadows = (flat || softInterior || parkDetail || transparentGlass)
                    ? ShadowCastingMode.Off
                    : renderer.shadowCastingMode;
                output.Add(new StaticSource(renderer, mesh, materials, shadows));
            }
        }

        private static bool IsTransparentGlassRenderer(string rendererName, Material[] materials)
        {
            if (ContainsAny(rendererName, "WindowGlass", "Skylight", "RoofGlass", "Roof_Glass", "RoofGlazing", "GlassRoof"))
                return true;
            bool hasAny = false;
            for (int i = 0; i < materials.Length; i++)
            {
                Material mat = materials[i];
                if (!mat) continue;
                hasAny = true;
                if (mat.renderQueue < 2900 && (!mat.shader || mat.shader.name != "QingHe/GlassConservatory"))
                    return false;
            }
            return hasAny;
        }

        private static bool IsFineParkDetail(Transform node, Transform root)
        {
            // ParkGrove names are assigned to the prefab instance above its imported meshes.
            for (Transform current = node; current; current = current.parent)
            {
                if (ContainsAny(current.name, "foliage_garden_shrub", "furniture_garden_bench", "Garden_Benches"))
                    return true;
                if (current == root) break;
            }
            return false;
        }

        private int CombineStaticRenderersByMaterial(Transform target, List<StaticSource> sources, bool suppressSources,
            FloorLayerRig layer, int direction)
        {
            var buckets = new Dictionary<(Material material, ShadowCastingMode shadows, bool receive, int layer), StaticGeometry>();
            var absorbed = new List<MeshRenderer>(sources.Count);
            foreach (StaticSource source in sources)
            {
                if (AppendStaticSource(target, source, buckets)) absorbed.Add(source.Renderer);
            }

            foreach (var pair in buckets)
            {
                StaticGeometry geometry = pair.Value;
                if (geometry.Triangles.Count == 0) continue;
                var key = pair.Key;
                var mesh = new Mesh
                {
                    name = target.name + " " + key.material.name,
                    indexFormat = geometry.Vertices.Count > 65534 ? IndexFormat.UInt32 : IndexFormat.UInt16
                };
                mesh.SetVertices(geometry.Vertices);
                mesh.SetNormals(geometry.Normals);
                mesh.SetTangents(geometry.Tangents);
                mesh.SetColors(geometry.Colors);
                mesh.SetUVs(0, geometry.TextureCoordinates);
                if (geometry.HasSurfaceData) mesh.SetUVs(1, geometry.SurfaceData);
                if (geometry.HasArraySlices) mesh.SetUVs(2, geometry.ArraySlices);
                mesh.SetTriangles(geometry.Triangles, 0);
                _generatedArchitectureMeshes.Add(mesh);
                var child = new GameObject(key.material.name) { layer = key.layer };
                child.transform.SetParent(target, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = key.material;
                renderer.shadowCastingMode = key.shadows;
                renderer.receiveShadows = key.receive;
                if (layer != null && direction >= 0) layer.Facades[renderer] = direction;
            }

            if (suppressSources)
                foreach (MeshRenderer source in absorbed) source.forceRenderingOff = true;
            return absorbed.Count;
        }

#if !UNITY_EDITOR
        internal static Mesh CopyUnreadableMeshFromGpu(Mesh source)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            var staging = new Mesh();
            bool complete = false;
            try
            {
                staging.SetVertexBufferParams(source.vertexCount, source.GetVertexAttributes());
                for (int stream = 0; stream < source.vertexBufferCount; stream++)
                {
                    if (staging.GetVertexBufferStride(stream) != source.GetVertexBufferStride(stream)) return null;
                    using GraphicsBuffer vertexBuffer = source.GetVertexBuffer(stream);
                    var vertices = new byte[vertexBuffer.count * vertexBuffer.stride];
                    vertexBuffer.GetData(vertices);
                    staging.SetVertexBufferData(vertices, 0, 0, vertices.Length, stream,
                        MeshUpdateFlags.DontRecalculateBounds);
                }

                using GraphicsBuffer indexBuffer = source.GetIndexBuffer();
                const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
                if (source.indexFormat == IndexFormat.UInt16)
                {
                    var indices = new ushort[indexBuffer.count * indexBuffer.stride / sizeof(ushort)];
                    indexBuffer.GetData(indices);
                    staging.SetIndexBufferParams(indices.Length, source.indexFormat);
                    staging.SetIndexBufferData(indices, 0, 0, indices.Length, flags);
                }
                else
                {
                    var indices = new uint[indexBuffer.count * indexBuffer.stride / sizeof(uint)];
                    indexBuffer.GetData(indices);
                    staging.SetIndexBufferParams(indices.Length, source.indexFormat);
                    staging.SetIndexBufferData(indices, 0, 0, indices.Length, flags);
                }

                staging.subMeshCount = source.subMeshCount;
                for (int sub = 0; sub < source.subMeshCount; sub++)
                    staging.SetSubMesh(sub, source.GetSubMesh(sub), flags);
                complete = true;
                return staging;
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or UnityException)
            {
                return null;
            }
            finally
            {
                if (!complete) WardLayoutBuilder.SafeDestroy(staging);
            }
        }
#endif

        private bool AppendStaticSource(Transform target, StaticSource source,
            Dictionary<(Material material, ShadowCastingMode shadows, bool receive, int layer), StaticGeometry> buckets)
        {
#if UNITY_EDITOR
            using var buffer = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(source.Mesh);
#else
            Mesh readable = source.Mesh;
            if (!readable.isReadable && !_architectureReadbackMeshes.TryGetValue(source.Mesh, out readable))
            {
                readable = CopyUnreadableMeshFromGpu(source.Mesh);
                _architectureReadbackMeshes.Add(source.Mesh, readable);
            }
            if (!readable) return false;
            using var buffer = Mesh.AcquireReadOnlyMeshData(readable);
#endif
            Mesh.MeshData data = buffer[0];
            int count = data.vertexCount;
            if (count == 0) return false;
            bool geometryFound = false;
            for (int sub = 0; sub < source.Materials.Length; sub++)
            {
                if (!source.Materials[sub]) continue;
                SubMeshDescriptor descriptor = data.GetSubMesh(sub);
                if (descriptor.topology != MeshTopology.Triangles) return false;
                geometryFound |= descriptor.indexCount != 0;
            }
            if (!geometryFound) return false;

            Matrix4x4 matrix = target.worldToLocalMatrix * source.Renderer.localToWorldMatrix;
            Matrix4x4 normalMatrix = matrix.inverse.transpose;
            bool mirrored = matrix.determinant < 0f;
            using var positions = new NativeArray<Vector3>(count, Allocator.Temp);
            using var normals = new NativeArray<Vector3>(count, Allocator.Temp);
            using var tangents = new NativeArray<Vector4>(count, Allocator.Temp);
            using var colors = new NativeArray<Color>(count, Allocator.Temp);
            using var uv = new NativeArray<Vector2>(count, Allocator.Temp);
            data.GetVertices(positions);
            bool hasNormals = data.HasVertexAttribute(VertexAttribute.Normal);
            bool hasTangents = data.HasVertexAttribute(VertexAttribute.Tangent);
            bool hasColors = data.HasVertexAttribute(VertexAttribute.Color);
            if (hasNormals) data.GetNormals(normals);
            if (hasTangents) data.GetTangents(tangents);
            if (hasColors) data.GetColors(colors);
            if (data.HasVertexAttribute(VertexAttribute.TexCoord0)) data.GetUVs(0, uv);
            var remap = new int[count];

            for (int sub = 0; sub < source.Materials.Length; sub++)
            {
                Material material = source.Materials[sub];
                int indexCount = data.GetSubMesh(sub).indexCount;
                if (!material || indexCount == 0) continue;
                bool useSolidGouache = TryGetUberGouacheSlice(material, out int arraySlice);
                bool useUberFoliage = !useSolidGouache && TryGetUberFoliageSlice(material, out arraySlice);
                bool useUberGlass = !useSolidGouache && !useUberFoliage && IsUberGlassMaterial(material);
                Material bucketMaterial = useSolidGouache
                    ? GetSolidGouacheMaterial(material.shader)
                    : (useUberFoliage ? GetUberFoliageMaterial(material)
                        : (useUberGlass ? GetUberGlassMaterial(material) : material));
                bool hasSurfaceData = useSolidGouache || useUberFoliage;
                bool hasArraySlices = useSolidGouache && _gouacheTexArray != null;
                ShadowCastingMode effectiveShadows = (useUberGlass || material.renderQueue >= 2900)
                    ? ShadowCastingMode.Off
                    : source.Shadows;
                bool receiveShadows = !useUberGlass && material.renderQueue < 2900
                    && (useSolidGouache || useUberFoliage || source.Renderer.receiveShadows);
                var key = (bucketMaterial, effectiveShadows, receiveShadows, source.Renderer.gameObject.layer);
                if (!buckets.TryGetValue(key, out StaticGeometry geometry))
                {
                    geometry = new StaticGeometry { HasSurfaceData = hasSurfaceData, HasArraySlices = hasArraySlices };
                    buckets.Add(key, geometry);
                }
                Color tint = Color.white;
                Vector4 surfaceData = Vector4.zero;
                Vector2 uvScale = Vector2.one;
                Vector2 uvOffset = Vector2.zero;
                Vector2 sliceUv = new Vector2(arraySlice, 0f);
                if (useSolidGouache)
                {
                    tint = material.GetColor("_Color");
                    if (QualitySettings.activeColorSpace == ColorSpace.Linear) tint = tint.linear;
                    surfaceData = new Vector4(material.GetFloat("_Smoothness"), material.GetFloat("_Metallic"),
                        material.GetFloat("_GrainStrength"), material.GetFloat("_DreamLanternFactor"));
                    uvScale = material.mainTextureScale;
                    uvOffset = material.mainTextureOffset;
                }
                else if (useUberFoliage)
                {
                    tint = material.GetColor("_Color");
                    if (QualitySettings.activeColorSpace == ColorSpace.Linear) tint = tint.linear;
                    surfaceData = new Vector4(tint.r, tint.g, tint.b, arraySlice);
                    uvScale = material.mainTextureScale;
                    uvOffset = material.mainTextureOffset;
                }
                else if (useUberGlass)
                {
                    Color glassCol = material.HasProperty("_Color") ? material.GetColor("_Color") : new Color(0.85f, 0.93f, 0.94f, 1f);
                    if (QualitySettings.activeColorSpace == ColorSpace.Linear) glassCol = glassCol.linear;
                    float glassOpacity = material.HasProperty("_Opacity") ? material.GetFloat("_Opacity") : 0.28f;
                    tint = new Color(glassCol.r, glassCol.g, glassCol.b, Mathf.Clamp01(glassOpacity));
                }
                Array.Fill(remap, -1);
                using var indices = new NativeArray<int>(indexCount, Allocator.Temp);
                data.GetIndices(indices, sub, true);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    AppendVertex(indices[i]);
                    AppendVertex(indices[i + (mirrored ? 2 : 1)]);
                    AppendVertex(indices[i + (mirrored ? 1 : 2)]);
                }

                void AppendVertex(int index)
                {
                    int mapped = remap[index];
                    if (mapped < 0)
                    {
                        remap[index] = mapped = geometry.Vertices.Count;
                        Vector3 normal = normalMatrix.MultiplyVector(hasNormals ? normals[index] : Vector3.up).normalized;
                        Vector4 t = hasTangents ? tangents[index] : new Vector4(1f, 0f, 0f, 1f);
                        Vector3 tangent = matrix.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized;
                        geometry.Vertices.Add(matrix.MultiplyPoint3x4(positions[index]));
                        geometry.Normals.Add(normal);
                        geometry.Tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, mirrored ? -t.w : t.w));
                        Color color = hasColors ? colors[index] : Color.white;
                        Vector2 texCoord = uv[index];
                        if (useSolidGouache)
                        {
                            float ao = Mathf.Clamp01(color.r * 0.3333f + color.g * 0.3334f + color.b * 0.3333f);
                            color = new Color(tint.r, tint.g, tint.b, ao);
                            texCoord = Vector2.Scale(texCoord, uvScale) + uvOffset;
                        }
                        else if (useUberFoliage)
                        {
                            texCoord = Vector2.Scale(texCoord, uvScale) + uvOffset;
                        }
                        else if (useUberGlass)
                        {
                            color = tint;
                        }
                        geometry.Colors.Add(color);
                        geometry.TextureCoordinates.Add(texCoord);
                        geometry.SurfaceData.Add(surfaceData);
                        if (geometry.HasArraySlices) geometry.ArraySlices.Add(sliceUv);
                    }
                    geometry.Triangles.Add(mapped);
                }
            }
            return true;
        }

        private static bool CanUseGouacheTexArray() =>
            SystemInfo.supports2DArrayTextures
            && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null
            && (SystemInfo.copyTextureSupport & CopyTextureSupport.RTToTexture) != 0;

        private void EnsureGouacheTexArrayInitialized()
        {
            if (_gouacheTexArray || !CanUseGouacheTexArray()) return;
            if (!_gouacheArrayBlitRt)
            {
                _gouacheArrayBlitRt = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _gouacheArrayBlitRt.Create();
            }
            _gouacheTexArray = new Texture2DArray(512, 512, MaxGouacheArraySlices, _gouacheArrayBlitRt.graphicsFormat, TextureCreationFlags.None)
            {
                name = "QingHe_GouacheAlbedoArray_512",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 2
            };
            BlitTextureToGouacheSlice(Texture2D.whiteTexture, 0);
        }

        private void BlitTextureToGouacheSlice(Texture src, int slice)
        {
            if (!_gouacheTexArray) return;
            if (!_gouacheArrayBlitRt)
            {
                _gouacheArrayBlitRt = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                _gouacheArrayBlitRt.Create();
            }
            RenderTexture prev = RenderTexture.active;
            bool prevSrgb = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                RenderTexture.active = _gouacheArrayBlitRt;
                GL.Clear(false, true, Color.clear);
                Graphics.Blit(src ? src : Texture2D.whiteTexture, _gouacheArrayBlitRt);
                Graphics.CopyTexture(_gouacheArrayBlitRt, 0, 0, _gouacheTexArray, slice, 0);
            }
            finally
            {
                GL.sRGBWrite = prevSrgb;
                RenderTexture.active = prev;
            }
        }

        private void ReleaseGouacheArrayBlitRt()
        {
            if (!_gouacheArrayBlitRt) return;
            _gouacheArrayBlitRt.Release();
            WardLayoutBuilder.SafeDestroy(_gouacheArrayBlitRt);
            _gouacheArrayBlitRt = null;
        }

        private int RegisterOrGetTexArraySlice(Texture mainTex)
        {
            if (!mainTex || mainTex == Texture2D.whiteTexture)
            {
                EnsureGouacheTexArrayInitialized();
                return _gouacheTexArray ? 0 : -1;
            }

            EnsureGouacheTexArrayInitialized();
            if (!_gouacheTexArray) return -1;
            if (_gouacheTexSlices.TryGetValue(mainTex, out int existing))
            {
                return existing;
            }

            int nextSlice = _gouacheTexSlices.Count + 1;
            if (nextSlice >= MaxGouacheArraySlices) return -1;
            BlitTextureToGouacheSlice(mainTex, nextSlice);
            _gouacheTexSlices[mainTex] = nextSlice;
            return nextSlice;
        }

        private bool TryGetUberGouacheSlice(Material material, out int sliceIndex)
        {
            sliceIndex = 0;
            if (!material.shader || material.shader.name != "QingHe/StylizedGouacheLit" || material.renderQueue >= 2900
                || material.GetFloat("_UseVertexAlbedo") > 0.5f || DioramaLightingController.IsEmissiveLanternMaterial(material))
                return false;
            Texture bumpTex = material.GetTexture("_BumpMap");
            if (bumpTex && bumpTex != Texture2D.normalTexture)
                return false;
            if (material.HasProperty("_EmissionColor") && material.GetColor("_EmissionColor").maxColorComponent > 0.0005f)
                return false;

            Texture mainTex = material.GetTexture("_MainTex");
            if (!mainTex || mainTex == Texture2D.whiteTexture)
            {
                EnsureGouacheTexArrayInitialized();
                sliceIndex = 0;
                return true;
            }

            int resolved = RegisterOrGetTexArraySlice(mainTex);
            if (resolved < 0) return false;
            sliceIndex = resolved;
            return true;
        }

        private bool TryGetUberFoliageSlice(Material material, out int sliceIndex)
        {
            sliceIndex = 0;
            if (!material.shader || material.shader.name != "QingHe/StylizedFoliage"
                || material.GetFloat("_UseAlbedoArray") > 0.5f)
                return false;

            int resolved = RegisterOrGetTexArraySlice(material.GetTexture("_MainTex"));
            if (resolved < 0) return false;
            sliceIndex = resolved;
            return true;
        }

        [NonSerialized] private Material _uberGlassConservatoryMat;

        private static bool IsUberGlassMaterial(Material material) =>
            material && material.shader && material.shader.name == "QingHe/GlassConservatory"
            && material.GetFloat("_UseVertexColor") < 0.5f;

        private Material GetUberGlassMaterial(Material template)
        {
            if (_uberGlassConservatoryMat) return _uberGlassConservatoryMat;
            _uberGlassConservatoryMat = new Material(template)
            {
                name = "QingHe_GlassConservatory_Uber",
                enableInstancing = true
            };
            _uberGlassConservatoryMat.SetColor("_Color", Color.white);
            _uberGlassConservatoryMat.SetFloat("_UseVertexColor", 1f);
            return _uberGlassConservatoryMat;
        }

        private Material GetUberFoliageMaterial(Material template)
        {
            EnsureGouacheTexArrayInitialized();
            if (_uberFoliageArrayMat) return _uberFoliageArrayMat;
            _uberFoliageArrayMat = new Material(template)
            {
                name = "QingHe_StylizedFoliage_TexArray",
                enableInstancing = true
            };
            _uberFoliageArrayMat.SetColor("_Color", Color.white);
            _uberFoliageArrayMat.SetFloat("_Cutoff", 0.38f);
            if (_gouacheTexArray)
            {
                _uberFoliageArrayMat.SetFloat("_UseAlbedoArray", 1f);
                _uberFoliageArrayMat.SetTexture("_AlbedoArray", _gouacheTexArray);
            }
            return _uberFoliageArrayMat;
        }

        private Material GetSolidGouacheMaterial(Shader shader)
        {
            EnsureGouacheTexArrayInitialized();
            if (_uberSolidGouacheMat) return _uberSolidGouacheMat;
            _uberSolidGouacheMat = new Material(shader) { name = "QingHe_SolidGouache_VertexAlbedo" };
            _uberSolidGouacheMat.SetColor("_Color", Color.white);
            _uberSolidGouacheMat.SetFloat("_UseVertexAlbedo", 1f);
            _uberSolidGouacheMat.SetFloat("_AOStrength", 0.65f);
            if (_gouacheTexArray)
            {
                _uberSolidGouacheMat.SetFloat("_UseAlbedoArray", 1f);
                _uberSolidGouacheMat.SetTexture("_AlbedoArray", _gouacheTexArray);
            }
            WardLayoutBuilder.ConfigureInstancing(_uberSolidGouacheMat);
            return _uberSolidGouacheMat;
        }

        private void UpdateArchitectureVisibility()
        {
            bool canonical = _canonicalBuildingMergedRoot && _viewMode == FloorViewMode.FullBuilding && !AutoFrontWallHalfDrop
                && (_roofParapetRig == null || IsSettledCanonical(_roofParapetRig));
            if (canonical)
                foreach (FloorLayerRig floor in _floorLayers.Values) canonical &= IsSettledCanonical(floor);
            SetActiveIfChanged(_canonicalBuildingMergedRoot, canonical);

            GameObject activeStackedCutawayRoot = null;
            if (!canonical && _viewMode == FloorViewMode.StackedCutaway && _selectedFloorIndex >= 1 && !AutoFrontWallHalfDrop
                && _floorLayers.TryGetValue(_selectedFloorIndex, out FloorLayerRig selectedFloor)
                && selectedFloor != null && selectedFloor.MergedStackedCutawayShellRoot)
            {
                bool allCutawaySettled = true;
                foreach (FloorLayerRig floor in _floorLayers.Values)
                {
                    if (floor.FloorIndex <= _selectedFloorIndex && !IsSettledAtBaseY(floor))
                    {
                        allCutawaySettled = false;
                        break;
                    }
                }
                if (allCutawaySettled) activeStackedCutawayRoot = selectedFloor.MergedStackedCutawayShellRoot;
            }

            // Decoupled from AutoFrontWallHalfDrop: in StackedCutaway/SoloFloor, lower floors 0..selectedFloor-1
            // never half-drop their front walls (half == false), so 1F+2F (in 3F cutaway) and 1F+2F+3F (in 4F cutaway)
            // collapse into 1 single merged base shell regardless of AutoFrontWallHalfDrop!
            GameObject activeCumulativeLowerRoot = null;
            if (!canonical && activeStackedCutawayRoot == null
                && (_viewMode == FloorViewMode.StackedCutaway || _viewMode == FloorViewMode.SoloFloor)
                && _selectedFloorIndex >= 2
                && _floorLayers.TryGetValue(_selectedFloorIndex, out FloorLayerRig selForLower)
                && selForLower != null && selForLower.MergedCumulativeLowerShellRoot)
            {
                bool allLowerSettled = true;
                foreach (FloorLayerRig floor in _floorLayers.Values)
                {
                    if (floor.FloorIndex < _selectedFloorIndex && !IsSettledAtBaseY(floor))
                    {
                        allLowerSettled = false;
                        break;
                    }
                }
                if (allLowerSettled) activeCumulativeLowerRoot = selForLower.MergedCumulativeLowerShellRoot;
            }

            foreach (FloorLayerRig floor in _floorLayers.Values)
            {
                SetActiveIfChanged(floor.MergedStackedCutawayShellRoot,
                    floor.MergedStackedCutawayShellRoot && floor.MergedStackedCutawayShellRoot == activeStackedCutawayRoot);
                SetActiveIfChanged(floor.MergedCumulativeLowerShellRoot,
                    floor.MergedCumulativeLowerShellRoot && floor.MergedCumulativeLowerShellRoot == activeCumulativeLowerRoot);
                bool coveredBySuperShell = (activeStackedCutawayRoot != null && floor.FloorIndex <= _selectedFloorIndex)
                    || (activeCumulativeLowerRoot != null && floor.FloorIndex < _selectedFloorIndex);
                bool settledOpaque = !canonical && !coveredBySuperShell && IsSettledOpaque(floor);
                bool open = settledOpaque && floor.MergedOpenCutawayShellRoot && IsSelectedCutawayFloor(floor) && !AutoFrontWallHalfDrop;
                bool whole = settledOpaque && floor.MergedWholeShellRoot && (_viewMode == FloorViewMode.ExplodedDeck
                    || (_viewMode == FloorViewMode.StackedCutaway && floor.FloorIndex < _selectedFloorIndex)
                    || (_viewMode == FloorViewMode.FullBuilding && !AutoFrontWallHalfDrop));
                SetActiveIfChanged(floor.MergedRoot, !canonical && !coveredBySuperShell && !open && !whole);
                SetActiveIfChanged(floor.MergedWholeShellRoot, whole);
                SetActiveIfChanged(floor.MergedOpenCutawayShellRoot, open);
            }
            SetActiveIfChanged(_roofParapetRig?.MergedRoot, !canonical);
        }

        private static bool IsSettledAtBaseY(FloorLayerRig floor) =>
            IsSettledOpaque(floor) && (floor.CurrentPos - new Vector3(0f, floor.BaseY, 0f)).sqrMagnitude <= 0.00001f;

        private static bool IsSettledCanonical(FloorLayerRig floor) =>
            IsSettledOpaque(floor) && (floor.CurrentPos - floor.TargetPos).sqrMagnitude <= 0.00001f;

        private static bool IsSettledOpaque(FloorLayerRig floor) =>
            floor.TargetVisible && floor.Fade >= 0.999f
            && floor.FrontAlpha[0] >= 0.999f && floor.FrontAlpha[1] >= 0.999f
            && floor.FrontAlpha[2] >= 0.999f && floor.FrontAlpha[3] >= 0.999f;

        private void DestroyGeneratedArchitectureMeshes()
        {
            foreach (Mesh mesh in _generatedArchitectureMeshes) WardLayoutBuilder.SafeDestroy(mesh);
            _generatedArchitectureMeshes.Clear();
        }

        private void RefreshAgentVisibilityForCutaway()
        {
            foreach (KeyValuePair<string, CharacterMotionPresenter> kvp in _agents)
            {
                CharacterMotionPresenter presenter = kvp.Value;
                if (presenter == null) continue;
                presenter.gameObject.SetActive(_seenAgentIds.Contains(kvp.Key) && IsFloorVisible(presenter.VisualFloorIndex));
            }
        }

        private static Transform FindDescendantByToken(Transform root, string token)
        {
            if (root == null || string.IsNullOrEmpty(token)) return null;
            Transform[] nodes = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return nodes[i];
                }
            }
            return null;
        }

        private void EnsureRootsAndMaterials()
        {
            if (_architectureRoot == null)
            {
                _architectureRoot = new GameObject("WardArchitectureRoot").transform;
                _architectureRoot.SetParent(transform, false);
            }

            if (_plinthRoot == null)
            {
                _plinthRoot = new GameObject("WardPlinthRoot").transform;
                _plinthRoot.SetParent(transform, false);
            }

            if (_campusRoot == null)
            {
                _campusRoot = new GameObject("WardExteriorCampusRoot").transform;
                _campusRoot.SetParent(transform, false);
            }

            if (_soloStageRoot == null)
            {
                _soloStageRoot = new GameObject("WardSoloStageRoot").transform;
                _soloStageRoot.SetParent(transform, false);
            }

            if (_elevatorsRoot == null)
            {
                _elevatorsRoot = new GameObject("WardElevatorsRoot").transform;
                _elevatorsRoot.SetParent(transform, false);
            }

            if (_agentsRoot == null)
            {
                _agentsRoot = new GameObject("WardAgentsRoot").transform;
                _agentsRoot.SetParent(transform, false);
            }

            if (_fallbackFloorMat == null)
            {
                Shader std = _assetLibrary ? _assetLibrary.StylizedGouacheLitShader : Shader.Find("QingHe/StylizedGouacheLit");
                if (!std || !std.isSupported) std = Shader.Find("Standard");
                _fallbackFloorMat = new Material(std) { color = new Color(0.851f, 0.745f, 0.608f, 1f) };
                _fallbackWallMat = new Material(std) { color = new Color(0.953f, 0.929f, 0.886f, 1f) };
                _fallbackAccentMat = new Material(std) { color = WardSpatialConstants.SageAccent };
                WardLayoutBuilder.ConfigureInstancing(_fallbackFloorMat);
                WardLayoutBuilder.ConfigureInstancing(_fallbackWallMat);
                WardLayoutBuilder.ConfigureInstancing(_fallbackAccentMat);
            }

            if (_contactShadowMat == null)
            {
                Shader shadowShader = _assetLibrary != null
                    ? _assetLibrary.ContactShadowShader
                    : Shader.Find("QingHe/ContactShadow");
                if (shadowShader != null)
                {
                    _contactShadowMat = new Material(shadowShader)
                    {
                        name = "Mat_ContactShadow_Shared",
                        enableInstancing = true
                    };
                }
            }
        }

        private void ClearExistingWard()
        {
            if (!_architectureRoot) _architectureRoot = transform.Find("WardArchitectureRoot");
            if (!_plinthRoot) _plinthRoot = transform.Find("WardPlinthRoot");
            if (!_campusRoot) _campusRoot = transform.Find("WardExteriorCampusRoot");
            if (!_soloStageRoot) _soloStageRoot = transform.Find("WardSoloStageRoot");
            if (!_elevatorsRoot) _elevatorsRoot = transform.Find("WardElevatorsRoot");
            if (!_agentsRoot)
            {
                _agentsRoot = transform.Find("WardAgentsRoot");
                ClearChildren(_agentsRoot);
            }
            _propBatcher.Clear();
            _lastSubmittedFrame = -1;
            _canonicalBuildingMergedRoot = null;
            DestroyGeneratedArchitectureMeshes();
            ReleaseGouacheArrayBlitRt();
            WardLayoutBuilder.SafeDestroy(_uberSolidGouacheMat);
            _uberSolidGouacheMat = null;
            WardLayoutBuilder.SafeDestroy(_uberFoliageArrayMat);
            _uberFoliageArrayMat = null;
            WardLayoutBuilder.SafeDestroy(_gouacheTexArray);
            _gouacheTexArray = null;
            _gouacheTexSlices.Clear();
            _roomRigs.Clear();
            _roomLayouts.Clear();
            _floorLayers.Clear();
            _floorInfos.Clear();
            _elevatorCabs.Clear();
            _roofParapetRig = null;

            _cameraController?.ClearRoomCenters();
            _lightingController?.ClearRegisteredBedsideLamps();
            _interactionEffects?.ClearRooms();

            ClearChildren(_architectureRoot);
            ClearChildren(_plinthRoot);
            ClearChildren(_campusRoot);
            ClearChildren(_soloStageRoot);
            ClearChildren(_elevatorsRoot);
        }

        private static void ClearChildren(Transform root)
        {
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                GameObject child = root.GetChild(i).gameObject;
                child.SetActive(false);
                WardLayoutBuilder.SafeDestroy(child);
            }
        }

        private static Bounds ComputeFootprintBounds(RoomManifestDto manifest, int floorCount, float floorHeight)
        {
            if (manifest.architecture != null && manifest.architecture.footprint_bounds != null)
            {
                RoomBoundsDto b = manifest.architecture.footprint_bounds;
                float cx = (float)(b.x_min + b.x_max) * 0.5f;
                float cz = (float)(b.z_min + b.z_max) * 0.5f;
                float sx = Mathf.Max(8f, (float)(b.x_max - b.x_min));
                float sz = Mathf.Max(8f, (float)(b.z_max - b.z_min));
                float sy = Mathf.Max(3.2f, floorCount * floorHeight);
                return new Bounds(new Vector3(cx, sy * 0.5f, cz), new Vector3(sx, sy, sz));
            }

            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            if (manifest.rooms != null)
            {
                for (int i = 0; i < manifest.rooms.Length; i++)
                {
                    RoomBoundsDto rb = manifest.rooms[i]?.bounds;
                    if (rb == null) continue;
                    minX = Mathf.Min(minX, (float)rb.x_min);
                    maxX = Mathf.Max(maxX, (float)rb.x_max);
                    minZ = Mathf.Min(minZ, (float)rb.z_min);
                    maxZ = Mathf.Max(maxZ, (float)rb.z_max);
                }
            }

            if (minX < maxX && minZ < maxZ)
            {
                float sy = Mathf.Max(3.2f, floorCount * floorHeight);
                return new Bounds(
                    new Vector3((minX + maxX) * 0.5f, sy * 0.5f, (minZ + maxZ) * 0.5f),
                    new Vector3(maxX - minX, sy, maxZ - minZ));
            }

            return new Bounds(
                WardSpatialConstants.DefaultOverviewTarget,
                new Vector3(49.6f, Mathf.Max(3.2f, floorCount * floorHeight), 19.4f));
        }

        private static Bounds CalculateCombinedRendererBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds combined = new Bounds();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                if (!hasBounds)
                {
                    combined = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(renderers[i].bounds);
                }
            }
            return combined;
        }

        private static bool ShouldHaveFloorContactShadow(FurnitureAnchorDto anchor)
        {
            if (anchor.pos != null && anchor.pos.Length >= 2 && anchor.pos[1] > 0.14)
            {
                return false; // Tabletop or wall-mounted prop
            }

            string key = anchor.asset_key ?? string.Empty;
            string slot = anchor.slot_id ?? string.Empty;
            if (ContainsAny(key, "door_lamp", "plaque", "call_bell", "memory_card", "sconce", "painting", "curtain", "rug", "carpet", "rehab_bars")
                || ContainsAny(slot, "door_lamp", "plaque", "call_bell", "memory_card", "rug", "carpet", "rehab_bars"))
            {
                return false;
            }

            return true;
        }

        private static bool IsRoundFurniture(string assetKey)
        {
            return ContainsAny(assetKey, "plant", "tree", "round", "stool", "coffee", "dining_table", "lamp");
        }

        private static string DefaultFloorLabelZh(int floorIndex)
        {
            switch (floorIndex)
            {
                case 0: return "一层 公共与庭院";
                case 1: return "二层 介助记忆区";
                case 2: return "三层 专护失智区";
                case 3: return "四层 阳光花房";
                default: return $"{floorIndex + 1}F 照护区";
            }
        }

        private static void CollectUpperFacadeNodes(Transform shellRoot, FloorLayerRig layer)
        {
            if (shellRoot == null || layer == null) return;
            layer.UpperFacadeObjects.Clear();

            Transform[] nodes = shellRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < nodes.Length; i++)
            {
                string n = nodes[i].name;
                if (ContainsAny(n,"CeilingCap","Skylight") || (ContainsAny(n,"UpperWall") && !ContainsAny(n,"Facade","Exterior")))
                {
                    layer.InteriorTops.Add(nodes[i].gameObject);
                    continue;
                }
                bool solid = ContainsAny(n,"SolidFacade","WindowGlass_","UpperWall","UpperFacade");
                if (solid)
                {
                    string[] suffixes = { "_N","_S","_E","_W" };
                    foreach (var mesh in nodes[i].GetComponentsInChildren<Renderer>(true))
                    {
                        Vector3 p = mesh.bounds.center - shellRoot.position;
                        int d = Mathf.Abs(p.x)/36f > Mathf.Abs(p.z)/26f ? (p.x > 0 ? 2 : 3) : (p.z > 0 ? 0 : 1);
                        for (int k = 0; k < suffixes.Length; ++k)
                            if (n.EndsWith(suffixes[k],StringComparison.OrdinalIgnoreCase) || n.IndexOf(suffixes[k]+"_",StringComparison.OrdinalIgnoreCase)>=0) d=k;
                        layer.Facades[mesh] = d;
                    }
                }
                if (ContainsAny(n,"SolidFacade","WindowGlass_")) layer.SolidFacades.Add(nodes[i].gameObject);
                else if (solid)
                {
                    layer.UpperFacadeObjects.Add(nodes[i].gameObject);
                }
            }
        }

        private bool IsSelectedCutawayFloor(FloorLayerRig layer) => layer.FloorIndex == _selectedFloorIndex
            && (_viewMode == FloorViewMode.SoloFloor || _viewMode == FloorViewMode.StackedCutaway);

        private void UpdateSectionShellVisibility(FloorLayerRig layer)
        {
            bool selectedCutaway = IsSelectedCutawayFloor(layer);
            foreach (var exterior in layer.UpperFacadeObjects) SetActiveIfChanged(exterior, true);
            foreach (var exterior in layer.SolidFacades) SetActiveIfChanged(exterior, !selectedCutaway || AutoFrontWallHalfDrop);
            foreach (var cap in layer.InteriorTops) SetActiveIfChanged(cap, !selectedCutaway);
        }

        private static void SetActiveIfChanged(GameObject go, bool active)
        {
            if (go && go.activeSelf != active) go.SetActive(active);
        }

        private static bool ContainsAny(string text, params string[] tokens)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < tokens.Length; i++)
            {
                if (text.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
