using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace QingHeCareHome.World
{
    public enum DioramaLightingPreset
    {
        FollowSimulation = 0,
        Morning = 1,
        BrightDay = 2,
        GoldenDusk = 3,
        BlueHour = 4,
        WarmNight = 5
    }

    public struct DioramaPostFxParams
    {
        public float Exposure;
        public float TonemapStrength;
        public float Saturation;
        public float BloomThreshold;
        public float BloomSoftKnee;
        public float BloomIntensity;
        public Color BloomTint;
        public Color ShadowTintColor;
        public Color HighlightTintColor;
        public float SplitToneStrength;
        public float VignetteStrength;
        public Color VignetteColor;
    }

    /// <summary>
    /// Built-in RP Linear-space V3.0/V4.0 cinematic architectural diorama lighting controller.
    /// Features:
    /// - Seamless 1800m x 1800m infinite alabaster horizon studio sweep synchronized with
    ///   QingHe/InfiniteWhiteCityFog, QingHe/StylizedGouacheLit, QingHe/StylizedFoliage,
    ///   and QingHe/GlassConservatory via _QingHe* global shader uniforms (ZERO world edge!).
    /// - Handcrafted color-script keyframes (Dawn, Morning, Bright Noon, Golden Dusk, Blue Hour,
    ///   2700K Night Lantern) plus Weather Mood modifiers (Gentle Rain, Morning Mist, Ginkgo Autumn)
    ///   and V4.0 Qoder Dreamscape translucent paper-lantern cobalt-starry mood.
    /// - True-elevation multi-floor 2700K interior warm pools & sanctuary garden lanterns keeping
    ///   QingHe CareHome as the sole warm glowing lantern in the infinite white-model metropolis.
    /// </summary>
    public sealed class DioramaLightingController : MonoBehaviour
    {
        private struct TimeKeyframe
        {
            public float Minute;
            public Color KeyColor;
            public float KeyIntensity;
            public float KeyElevation;
            public float KeyAzimuth;
            public float ShadowStrength;

            public Color FillColor;
            public float FillIntensity;
            public Color RimColor;
            public float RimIntensity;

            public Color AmbientSky;
            public Color AmbientEquator;
            public Color AmbientGround;

            public Color BackdropTop;
            public Color BackdropHorizon;
            public Color BackdropCenter;
            public Color BackdropShadowTint;
            public float BackdropShadowOpacity;
            public Color GlobalShaderShadowTint;

            public float InteriorWarmFactor;
            public float CourtyardLanternFactor;
            public float NightFactor;

            public DioramaPostFxParams PostFx;
        }

        private sealed class FloorLightEntry
        {
            public Light Light;
            public int FloorIndex;
            public Vector3 BaseWorldPos;
            public float DayIntensity;
            public float NightIntensity;
            public bool IsCourtyard;
            public bool IsCampusLight;
            public bool IsRooftopOnly;
            public bool IsConservatory;
        }

        private static readonly Color WarmHdrBase = new Color(1.000f, 0.780f, 0.440f, 1f) * 2.80f;

        private static readonly int TopColorId = Shader.PropertyToID("_TopColor");
        private static readonly int HorizonColorId = Shader.PropertyToID("_HorizonColor");
        private static readonly int CenterColorId = Shader.PropertyToID("_CenterColor");
        private static readonly int ShadowTintId = Shader.PropertyToID("_ShadowTint");
        private static readonly int ShadowOpacityId = Shader.PropertyToID("_ShadowOpacity");
        private static readonly int FocusCenterXZId = Shader.PropertyToID("_FocusCenterXZ");
        private static readonly int CenterGlowRadiusId = Shader.PropertyToID("_CenterGlowRadius");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // Shared V3.0 / V4.0 global shader uniforms (Art Bible Section E.1)
        private static readonly int GlobalShadowTintId = Shader.PropertyToID("_QingHeGlobalShadowTint");
        private static readonly int GlobalHorizonColorId = Shader.PropertyToID("_QingHeHorizonColor");
        private static readonly int GlobalFogParamsId = Shader.PropertyToID("_QingHeFogParams");
        private static readonly int GlobalRainAmountId = Shader.PropertyToID("_QingHeRainAmount");
        private static readonly int GlobalWetnessId = Shader.PropertyToID("_QingHeGlobalWetness");
        private static readonly int GlobalAutumnFactorId = Shader.PropertyToID("_QingHeAutumnFactor");
        private static readonly int GlobalNightFactorId = Shader.PropertyToID("_QingHeNightFactor");
        private static readonly int GlobalDreamscapeBlendId = Shader.PropertyToID("_QingHeDreamscapeBlend");
        private static readonly int GlobalSanctuaryCenterId = Shader.PropertyToID("_QingHeSanctuaryCenter");
        private static readonly int GlobalSunDirectionId = Shader.PropertyToID("_QingHeSunDirection");
        private static readonly int GlobalSunColorId = Shader.PropertyToID("_QingHeSunColor");

        [Header("Scene References")]
        [SerializeField] private Light _keyDirectionalLight;
        [SerializeField] private Light _fillDirectionalLight;
        [SerializeField] private Light _rimDirectionalLight;
        [SerializeField] private Camera _dioramaCamera;
        [SerializeField] private Shader _cycloramaShader;
        [SerializeField] private bool _autoSpawnArchitecturalLights = true;

        public event Action<DioramaLightingPreset, float, string> OnLightingStateChanged;

        [NonSerialized] private readonly List<FloorLightEntry> _architecturalLights = new List<FloorLightEntry>(64);
        [NonSerialized] private readonly List<FloorLightEntry> _bedsideLamps = new List<FloorLightEntry>(128);
        [NonSerialized] private readonly List<WardRoomVisualRig> _roomRigs = new List<WardRoomVisualRig>(160);
        [NonSerialized] private readonly List<Material> _emissiveLanternMaterials = new List<Material>(96);
        [NonSerialized] private float _lastLanternGlow = -1f;
        [NonSerialized] private int _sealedIndoorFloors;
        private bool _isRebuildingPools;

        [NonSerialized] private Transform _lightRigRoot;
        [NonSerialized] private Transform _dynamicPoolsRoot;
        [NonSerialized] private GameObject _cycloramaGo;
        [NonSerialized] private Material _cycloramaMaterial;
        private Bounds _footprintBounds = new Bounds(new Vector3(0f, 6.4f, 1.0f), new Vector3(72f, 12.8f, 52f));
        private Bounds _campusBounds = new Bounds(new Vector3(0f, 6.4f, 0.0f), new Vector3(184f, 16f, 152f));
        private float _plinthBottomY = -0.36f;

        private DioramaLightingPreset _activePreset = DioramaLightingPreset.FollowSimulation;
        private WeatherPreset _activeWeatherMood = WeatherPreset.Sunny;
        private bool _dreamscapeActive;
        private float _dreamscapeBlend;
        private float? _manualMinuteOverride;
        private float _simMinuteOfDay = 570f;
        private float _effectiveMinuteOfDay = 570f;
        private float _currentNightFactor;
        private float _currentInteriorWarmFactor;
        private float _currentCourtyardLanternFactor;
        private string _currentPeriodLabelZh = "晴昼";
        private int _highestVisibleFloor = 99;
        private bool _isAllFloorsMode = true;
        private bool _isCampusVisible = true;
        private bool _isRoofVisible = true;
        [NonSerialized] private Func<int, bool> _floorVisibilityOverride;
        [NonSerialized] private Func<int, Vector3> _floorOffsetProvider;

        private Color _currentBackdropTopColor;
        private Color _currentBackdropHorizonColor;
        private DioramaPostFxParams _currentPostFx;

        private static readonly TimeKeyframe[] Keyframes = BuildColorScriptKeyframes();

        public DioramaLightingPreset ActivePreset => _activePreset;
        public WeatherPreset ActiveWeatherMood => _activeWeatherMood;
        public bool IsDreamscapeActive => _dreamscapeActive;
        public float DreamscapeBlend => _dreamscapeBlend;
        public bool IsTimeOverrideActive => _activePreset != DioramaLightingPreset.FollowSimulation || _manualMinuteOverride.HasValue;
        public float CurrentMinuteOfDay => _effectiveMinuteOfDay;
        public float SimulationMinuteOfDay => _simMinuteOfDay;
        public float CurrentNightFactor => _currentNightFactor;
        public string CurrentPeriodLabelZh => _currentPeriodLabelZh;
        public Color EffectiveBackdropTopColor => _currentBackdropTopColor;
        public Color EffectiveBackdropHorizonColor => _currentBackdropHorizonColor;
        public DioramaPostFxParams CurrentPostFx => _currentPostFx;
        public bool IsAllFloorsMode => _isAllFloorsMode;

        private void Awake()
        {
            ConfigureBuiltInQualitySettings();
            EnsureLightRig();
            EnsureStudioCyclorama();
            if (_autoSpawnArchitecturalLights && _architecturalLights.Count == 0)
            {
                RebuildMultiFloorArchitecturalPools(_footprintBounds, _campusBounds, null, null, _plinthBottomY);
            }
            EvaluateAndApplyEffectiveLighting(true);
        }

        private void OnEnable()
        {
            ConfigureBuiltInQualitySettings();
            if (_fillDirectionalLight != null) _fillDirectionalLight.renderMode = LightRenderMode.ForceVertex;
            if (_rimDirectionalLight != null) _rimDirectionalLight.renderMode = LightRenderMode.ForceVertex;
            if (_architecturalLights.Count > 0 || _bedsideLamps.Count > 0)
            {
                EvaluateAndApplyEffectiveLighting(false);
            }
        }

        private void OnDestroy()
        {
            if (_cycloramaMaterial != null)
            {
                Destroy(_cycloramaMaterial);
            }
        }

        public void SetCamera(Camera cam)
        {
            _dioramaCamera = cam;
            EvaluateAndApplyEffectiveLighting(false);
        }

        public void SetCycloramaShader(Shader shader)
        {
            if (shader != null)
            {
                _cycloramaShader = shader;
                if (_cycloramaMaterial != null)
                {
                    _cycloramaMaterial.shader = shader;
                }
            }
        }

        public void SetLightingPreset(DioramaLightingPreset preset)
        {
            _activePreset = preset;
            if (preset != DioramaLightingPreset.FollowSimulation)
            {
                _manualMinuteOverride = null;
            }
            EvaluateAndApplyEffectiveLighting(true);
        }

        /// <summary>
        /// Applies V3.0 / V4.0 weather lighting & atmospheric fog tinting (Sunny, GentleRain, MorningMist, GinkgoAutumn).
        /// </summary>
        public void SetWeatherMood(WeatherPreset preset)
        {
            if (_activeWeatherMood == preset)
            {
                EvaluateAndApplyEffectiveLighting(false);
                return;
            }

            _activeWeatherMood = preset;
            EvaluateAndApplyEffectiveLighting(true);
        }

        /// <summary>
        /// Activates or blends V4.0 Qoder Dreamscape poetic lighting (cobalt starry mist + translucent lantern glow).
        /// </summary>
        public void SetDreamscapeMode(bool active, float blend01 = 1f)
        {
            _dreamscapeActive = active;
            _dreamscapeBlend = active ? Mathf.Clamp01(blend01) : 0f;
            EvaluateAndApplyEffectiveLighting(true);
        }

        public void SetManualTimeOfDayOverride(float? minuteOfDay)
        {
            if (minuteOfDay.HasValue)
            {
                _manualMinuteOverride = Mathf.Repeat(minuteOfDay.Value, 1440f);
                _activePreset = DioramaLightingPreset.FollowSimulation;
            }
            else
            {
                _manualMinuteOverride = null;
            }
            EvaluateAndApplyEffectiveLighting(true);
        }

        public void ClearTimeOverride()
        {
            _activePreset = DioramaLightingPreset.FollowSimulation;
            _manualMinuteOverride = null;
            EvaluateAndApplyEffectiveLighting(true);
        }

        /// <summary>
        /// Updates lighting from the simulation clock (0..1439). If a user lighting preset
        /// or manual time override is active, preserves the override while storing simulation time.
        /// </summary>
        public void ApplyTimeOfDay(float minuteOfDay)
        {
            _simMinuteOfDay = Mathf.Repeat(minuteOfDay, 1440f);
            if (!IsTimeOverrideActive)
            {
                EvaluateAndApplyEffectiveLighting(false);
            }
        }

        /// <summary>
        /// Immediately forces lighting to a specific time of day (clearing any active preset),
        /// useful for scripted verification shot capture.
        /// </summary>
        public void ForceApplyTimeOfDay(float minuteOfDay)
        {
            _activePreset = DioramaLightingPreset.FollowSimulation;
            _manualMinuteOverride = null;
            _simMinuteOfDay = Mathf.Repeat(minuteOfDay, 1440f);
            EvaluateAndApplyEffectiveLighting(true);
        }

        public void SetHighestVisibleFloor(int highestFloorIndex, bool isAllFloorsMode = true)
        {
            _highestVisibleFloor = highestFloorIndex;
            _isAllFloorsMode = isAllFloorsMode;
            _isRoofVisible = isAllFloorsMode;
            _isCampusVisible = true;
            _floorVisibilityOverride = null;
            ApplyInteriorAndCourtyardFixtures(_currentInteriorWarmFactor, _currentCourtyardLanternFactor);
        }

        /// <summary>
        /// Synchronizes per-floor warm pools, bedside lamps, courtyard/campus lanterns, and
        /// live animated light positions across FullBuilding, TrueSection (1F–4F), and ExplodedDeck.
        /// </summary>
        public void SyncFloorLightingForViewMode(
            Func<int, bool> isFloorVisible,
            Func<int, Vector3> getFloorOffset,
            bool campusVisible,
            bool roofVisible)
        {
            _floorVisibilityOverride = isFloorVisible;
            _floorOffsetProvider = getFloorOffset;
            _isCampusVisible = campusVisible;
            _isRoofVisible = roofVisible;
            _isAllFloorsMode = roofVisible;
            if (roofVisible)
            {
                _highestVisibleFloor = 99;
            }
            else if (isFloorVisible != null)
            {
                int topFloor = 3;
                while (topFloor > 0 && !isFloorVisible(topFloor)) topFloor--;
                _highestVisibleFloor = topFloor;
            }
            ApplyInteriorAndCourtyardFixtures(_currentInteriorWarmFactor, _currentCourtyardLanternFactor);
        }

        public void UpdateAnimatedLightOffsets(Func<int, Vector3> getFloorOffset)
        {
            _floorOffsetProvider = getFloorOffset;
            if (getFloorOffset == null) return;

            for (int i = 0; i < _architecturalLights.Count; i++)
            {
                FloorLightEntry entry = _architecturalLights[i];
                if (entry.Light == null || entry.IsCampusLight || entry.IsCourtyard || entry.IsRooftopOnly) continue;
                Vector3 targetPos = entry.BaseWorldPos + getFloorOffset(entry.FloorIndex);
                if ((entry.Light.transform.position - targetPos).sqrMagnitude > 0.00001f)
                {
                    entry.Light.transform.position = targetPos;
                }
            }
        }

        public void RegisterArchitecturalEmissiveLanterns(GameObject root, int floorIndex,
            bool isRooftopOnly = false, bool isCampusOnly = false)
        {
            if (!root) return;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] slots = renderer.sharedMaterials;
                bool registered = false;
                foreach (Material material in slots)
                {
                    if (!material || !material.HasProperty(EmissionColorId)
                        || (!IsEmissiveLanternMaterial(material)
                            && (slots.Length != 1 || !IsEmissiveLanternRenderer(renderer)))) continue;
                    material.EnableKeyword("_EMISSION");
                    if (!_emissiveLanternMaterials.Contains(material))
                    {
                        _emissiveLanternMaterials.Add(material);
                        _lastLanternGlow = -1f;
                    }
                    registered = true;
                }
                if (registered) renderer.SetPropertyBlock(null);
            }
        }

        internal static bool IsEmissiveLanternMaterial(Material material) =>
            material && ContainsAny(material.name, "emissive", "lamp_glow", "lantern", "bulb",
                "warm_glow", "streetlamp", "window_glow", "window_warmglow", "headlight", "taillight",
                "footlight", "sconce");

        internal static bool IsEmissiveLanternRenderer(Renderer renderer) =>
            renderer && ContainsAny(renderer.name, "bollard", "lantern", "streetlamp", "lamp_glow",
                "lampbulb", "bulb", "pergola_light", "sconce", "skylight_glow", "canopy_light",
                "sign_glow", "globe", "gazebo_light", "bridge_light", "gatehouse_light",
                "conservatory_glow", "headlight", "taillight", "corridorglow", "roof_glow");

        public void UpdateFootprint(Bounds footprintBounds, float plinthBottomY)
        {
            UpdateFootprint(footprintBounds, footprintBounds, plinthBottomY);
        }

        public void UpdateFootprint(Bounds footprintBounds, Bounds campusBounds, float plinthBottomY)
        {
            _footprintBounds = footprintBounds;
            _campusBounds = campusBounds.size.sqrMagnitude > footprintBounds.size.sqrMagnitude
                ? campusBounds
                : new Bounds(footprintBounds.center, new Vector3(footprintBounds.size.x + 32f, footprintBounds.size.y, footprintBounds.size.z + 32f));
            _plinthBottomY = plinthBottomY;
            EnsureStudioCyclorama();
            PositionStudioCyclorama();
            if (!_isRebuildingPools)
            {
                EvaluateAndApplyEffectiveLighting(false);
            }
        }

        public void RegisterBedsideLamp(Light lamp)
        {
            RegisterBedsideLamp(lamp, 0);
        }

        public void RegisterBedsideLamp(Light lamp, int floorIndex, float nightIntensity = 1.12f)
        {
            if (lamp == null) return;
            for (int i = 0; i < _bedsideLamps.Count; i++)
            {
                if (_bedsideLamps[i].Light == lamp) return;
            }

            lamp.renderMode = LightRenderMode.ForceVertex;
            lamp.enabled = false;
            _bedsideLamps.Add(new FloorLightEntry
            {
                Light = lamp,
                FloorIndex = floorIndex,
                DayIntensity = 0.04f,
                NightIntensity = nightIntensity,
                IsCourtyard = false
            });
        }

        public void RegisterRoomVisualRig(WardRoomVisualRig rig)
        {
            if (rig != null && !_roomRigs.Contains(rig))
            {
                _roomRigs.Add(rig);
            }
        }

        public void ClearRegisteredBedsideLamps()
        {
            _bedsideLamps.Clear();
            _roomRigs.Clear();
            _emissiveLanternMaterials.Clear();
            _lastLanternGlow = -1f;
            _sealedIndoorFloors = 0;
        }

        /// <summary>
        /// Rebuilds curated 2700K multi-floor interior warm pools and central courtyard pergola/bollard
        /// garden lanterns for the expanded 72m x 52m V3.0 QingHe Sanctuary.
        /// </summary>
        public void RebuildMultiFloorArchitecturalPools(
            Bounds footprintBounds,
            IReadOnlyList<FloorDisplayInfo> floors,
            IReadOnlyDictionary<string, RoomLayoutSpec> roomLayouts,
            float plinthBottomY)
        {
            RebuildMultiFloorArchitecturalPools(footprintBounds, footprintBounds, floors, roomLayouts, plinthBottomY);
        }

        public void RebuildMultiFloorArchitecturalPools(
            Bounds footprintBounds,
            Bounds campusBounds,
            IReadOnlyList<FloorDisplayInfo> floors,
            IReadOnlyDictionary<string, RoomLayoutSpec> roomLayouts,
            float plinthBottomY)
        {
            if (_isRebuildingPools)
            {
                return;
            }

            _isRebuildingPools = true;
            try
            {
                EnsureLightRig();
                UpdateFootprint(footprintBounds, campusBounds, plinthBottomY);
                ClearDynamicArchitecturalPools();

                if (!_autoSpawnArchitecturalLights)
                {
                    return;
                }

                int floorCount = floors != null && floors.Count > 0 ? floors.Count : 4;
                Color warmHub = new Color(1.000f, 0.795f, 0.515f, 1f);
                Color warmChef = new Color(1.000f, 0.875f, 0.695f, 1f);
                Color warmCorridor = new Color(1.000f, 0.735f, 0.425f, 1f);
                Color warmGarden = new Color(1.000f, 0.760f, 0.435f, 1f);

                // 1. Place warm architectural pools at key public hubs per floor from actual V3.0 room bounds
                HashSet<int> floorsWithHubLights = new HashSet<int>();
                if (roomLayouts != null)
                {
                    foreach (KeyValuePair<string, RoomLayoutSpec> kvp in roomLayouts)
                    {
                        RoomLayoutSpec room = kvp.Value;
                        if (room == null) continue;
                        string rt = room.RoomType ?? string.Empty;
                        string id = room.RoomId ?? string.Empty;

                        float floorY = ResolveFloorY(floors, room.FloorIndex);
                        Vector3 center = room.Bounds.CenterOnFloor(floorY);

                        if (ContainsAny(rt, "nurse", "reception") || ContainsAny(id, "nurse", "reception"))
                        {
                            AddDynamicPoolLight($"Hub_Nurse_{room.FloorIndex}F", center + new Vector3(0f, 2.15f, 0f), 14.5f, warmHub, room.FloorIndex, 0.0f, 2.05f, false);
                            floorsWithHubLights.Add(room.FloorIndex);
                        }
                        else if (ContainsAny(rt, "kitchen") || ContainsAny(id, "kitchen"))
                        {
                            AddDynamicPoolLight($"Hub_Kitchen_{room.FloorIndex}F", center + new Vector3(0f, 2.20f, 0f), 12.0f, warmChef, room.FloorIndex, 0.0f, 1.85f, false);
                            floorsWithHubLights.Add(room.FloorIndex);
                        }
                        else if (ContainsAny(rt, "dining") || ContainsAny(id, "dining"))
                        {
                            if (room.Bounds.Width >= 8.5f)
                            {
                                float dx = room.Bounds.Width * 0.25f;
                                AddDynamicPoolLight($"Hub_DiningW_{room.FloorIndex}F", center + new Vector3(-dx, 2.20f, 0f), 13.0f, warmHub, room.FloorIndex, 0.0f, 1.90f, false);
                                AddDynamicPoolLight($"Hub_DiningE_{room.FloorIndex}F", center + new Vector3(dx, 2.20f, 0f), 13.0f, warmHub, room.FloorIndex, 0.0f, 1.85f, false);
                            }
                            else
                            {
                                AddDynamicPoolLight($"Hub_Dining_{room.FloorIndex}F", center + new Vector3(0f, 2.15f, 0f), 12.0f, warmHub, room.FloorIndex, 0.0f, 1.85f, false);
                            }
                            floorsWithHubLights.Add(room.FloorIndex);
                        }
                        else if (ContainsAny(rt, "rehab", "therapy", "wellness") || ContainsAny(id, "rehab", "therapy", "wellness"))
                        {
                            if (room.Bounds.Width >= 14.0f)
                            {
                                float dx = room.Bounds.Width * 0.27f;
                                AddDynamicPoolLight($"Hub_RehabW_{room.RoomId}", center + new Vector3(-dx, 2.20f, 0f), 14.5f, warmHub, room.FloorIndex, 0.0f, 1.95f, false);
                                AddDynamicPoolLight($"Hub_RehabE_{room.RoomId}", center + new Vector3(dx, 2.20f, 0f), 14.5f, warmHub, room.FloorIndex, 0.0f, 1.85f, false);
                            }
                            else
                            {
                                AddDynamicPoolLight($"Hub_Rehab_{room.RoomId}", center + new Vector3(0f, 2.20f, 0f), 13.5f, warmHub, room.FloorIndex, 0.0f, 1.90f, false);
                            }
                            floorsWithHubLights.Add(room.FloorIndex);
                        }
                        else if (ContainsAny(rt, "living", "lounge", "atrium", "conservatory", "solarium", "tea")
                                 || ContainsAny(id, "living", "lounge", "atrium", "conservatory", "solarium"))
                        {
                            bool isTopConservatory = room.FloorIndex >= 3 || ContainsAny(rt, "conservatory", "solarium");
                            float nightPeak = isTopConservatory ? 1.85f : 1.80f;
                            float poolRange = isTopConservatory ? 16.5f : 14.5f;
                            if (room.Bounds.Width >= 26.0f)
                            {
                                float dx = room.Bounds.Width * 0.30f;
                                AddDynamicPoolLight($"Hub_LoungeW_{room.RoomId}", center + new Vector3(-dx, 2.15f, 0f), poolRange, warmHub, room.FloorIndex, 0.0f, nightPeak, false, isConservatory: isTopConservatory);
                                AddDynamicPoolLight($"Hub_LoungeC_{room.RoomId}", center + new Vector3(0f, 2.25f, 0f), poolRange, warmHub, room.FloorIndex, 0.0f, nightPeak * 1.05f, false, isConservatory: isTopConservatory);
                                AddDynamicPoolLight($"Hub_LoungeE_{room.RoomId}", center + new Vector3(dx, 2.15f, 0f), poolRange, warmHub, room.FloorIndex, 0.0f, nightPeak, false, isConservatory: isTopConservatory);
                            }
                            else if (room.Bounds.Width >= 14.0f)
                            {
                                float dx = room.Bounds.Width * 0.26f;
                                AddDynamicPoolLight($"Hub_LoungeW_{room.RoomId}", center + new Vector3(-dx, 2.15f, 0f), poolRange, warmHub, room.FloorIndex, 0.0f, nightPeak, false, isConservatory: isTopConservatory);
                                AddDynamicPoolLight($"Hub_LoungeE_{room.RoomId}", center + new Vector3(dx, 2.15f, 0f), poolRange, warmHub, room.FloorIndex, 0.0f, nightPeak, false, isConservatory: isTopConservatory);
                            }
                            else
                            {
                                AddDynamicPoolLight($"Hub_Lounge_{room.RoomId}", center + new Vector3(0f, 2.15f, 0f), poolRange, warmHub, room.FloorIndex, 0.0f, nightPeak, false, isConservatory: isTopConservatory);
                            }
                            floorsWithHubLights.Add(room.FloorIndex);
                        }
                        else if (ContainsAny(rt, "activity", "mahjong", "library", "craft") || ContainsAny(id, "activity", "mahjong", "library", "craft"))
                        {
                            if (room.Bounds.Width >= 14.0f)
                            {
                                float dx = room.Bounds.Width * 0.27f;
                                AddDynamicPoolLight($"Hub_ActivityW_{room.RoomId}", center + new Vector3(-dx, 2.15f, 0f), 14.5f, warmHub, room.FloorIndex, 0.0f, 1.90f, false);
                                AddDynamicPoolLight($"Hub_ActivityE_{room.RoomId}", center + new Vector3(dx, 2.15f, 0f), 14.5f, warmHub, room.FloorIndex, 0.0f, 1.85f, false);
                            }
                            else
                            {
                                AddDynamicPoolLight($"Hub_Activity_{room.RoomId}", center + new Vector3(0f, 2.15f, 0f), 13.0f, warmHub, room.FloorIndex, 0.0f, 1.85f, false);
                            }
                            floorsWithHubLights.Add(room.FloorIndex);
                        }
                        else if (ContainsAny(rt, "courtyard", "garden") || ContainsAny(id, "courtyard", "garden"))
                        {
                            AddDynamicPoolLight("Courtyard_PergolaGlow", center + new Vector3(0f, 2.45f, 0.50f), 18.0f, warmGarden, 0, 0.0f, 2.10f, true, false, false);
                            float dx = Mathf.Max(5.5f, room.Bounds.Width * 0.34f);
                            float dz = Mathf.Max(4.5f, room.Bounds.Depth * 0.30f);
                            AddDynamicPoolLight("Courtyard_Bollard_NW", center + new Vector3(-dx, 0.92f, dz), 9.0f, warmGarden, 0, 0.0f, 1.35f, true);
                            AddDynamicPoolLight("Courtyard_Bollard_NE", center + new Vector3(dx, 0.92f, dz), 9.0f, warmGarden, 0, 0.0f, 1.35f, true);
                            AddDynamicPoolLight("Courtyard_Bollard_SW", center + new Vector3(-dx, 0.92f, -dz), 9.0f, warmGarden, 0, 0.0f, 1.25f, true);
                            AddDynamicPoolLight("Courtyard_Bollard_SE", center + new Vector3(dx, 0.92f, -dz), 9.0f, warmGarden, 0, 0.0f, 1.25f, true);
                        }
                    }
                }

                // 2. Balanced West/East 30-suite wing corridor warm pools across all 4 stories
                float spanX = Mathf.Max(24f, footprintBounds.size.x);
                float spanZ = Mathf.Max(20f, footprintBounds.size.z);
                float wingOffsetX = spanX * 0.398f; // Aligns cleanly over 3.2m corridors (X ≈ ±28.6m for 72m footprint)
                float southZ = footprintBounds.min.z + spanZ * 0.25f;
                float midZ = footprintBounds.center.z;
                float northZ = footprintBounds.max.z - spanZ * 0.24f;

                for (int f = 0; f < floorCount; f++)
                {
                    float fy = ResolveFloorY(floors, f);
                    AddDynamicPoolLight($"WingWestSouth_{f}F", new Vector3(footprintBounds.center.x - wingOffsetX, fy + 1.65f, southZ), 13.5f, warmCorridor, f, 0.0f, 1.45f, false);
                    AddDynamicPoolLight($"WingWestMid_{f}F", new Vector3(footprintBounds.center.x - wingOffsetX, fy + 1.65f, midZ), 13.5f, warmCorridor, f, 0.0f, 1.45f, false);
                    AddDynamicPoolLight($"WingWestNorth_{f}F", new Vector3(footprintBounds.center.x - wingOffsetX, fy + 1.65f, northZ), 13.5f, warmCorridor, f, 0.0f, 1.45f, false);

                    AddDynamicPoolLight($"WingEastSouth_{f}F", new Vector3(footprintBounds.center.x + wingOffsetX, fy + 1.65f, southZ), 13.5f, warmCorridor, f, 0.0f, 1.45f, false);
                    AddDynamicPoolLight($"WingEastMid_{f}F", new Vector3(footprintBounds.center.x + wingOffsetX, fy + 1.65f, midZ), 13.5f, warmCorridor, f, 0.0f, 1.45f, false);
                    AddDynamicPoolLight($"WingEastNorth_{f}F", new Vector3(footprintBounds.center.x + wingOffsetX, fy + 1.65f, northZ), 13.5f, warmCorridor, f, 0.0f, 1.45f, false);

                    if (!floorsWithHubLights.Contains(f))
                    {
                        AddDynamicPoolLight($"SpineCenter_{f}F", new Vector3(footprintBounds.center.x, fy + 2.10f, footprintBounds.min.z + spanZ * 0.16f), 15.0f, warmHub, f, 0.0f, 1.80f, false);
                    }
                }

                // Central Healing Garden fallback pergola + 4 bollards
                bool hasCourtyardLight = false;
                for (int i = 0; i < _architecturalLights.Count; i++)
                {
                    if (_architecturalLights[i].IsCourtyard) { hasCourtyardLight = true; break; }
                }
                if (!hasCourtyardLight)
                {
                    Vector3 gardenCenter = new Vector3(footprintBounds.center.x, 0.0f, footprintBounds.center.z + spanZ * 0.16f);
                    AddDynamicPoolLight("Courtyard_PergolaGlow", gardenCenter + new Vector3(0f, 2.45f, 0.4f), 18.5f, warmGarden, 0, 0.0f, 2.10f, true, false, false);
                    AddDynamicPoolLight("Courtyard_Bollard_NW", gardenCenter + new Vector3(-9.0f, 0.92f, 7.5f), 9.5f, warmGarden, 0, 0.0f, 1.35f, true);
                    AddDynamicPoolLight("Courtyard_Bollard_NE", gardenCenter + new Vector3(9.0f, 0.92f, 7.5f), 9.5f, warmGarden, 0, 0.0f, 1.35f, true);
                    AddDynamicPoolLight("Courtyard_Bollard_SW", gardenCenter + new Vector3(-9.0f, 0.92f, -6.5f), 9.5f, warmGarden, 0, 0.0f, 1.25f, true);
                    AddDynamicPoolLight("Courtyard_Bollard_SE", gardenCenter + new Vector3(9.0f, 0.92f, -6.5f), 9.5f, warmGarden, 0, 0.0f, 1.25f, true);
                }

                // 3. Inner Warm Sanctuary Perimeter ONLY (R <= 52m — leaving the infinite white-model city hushed & moonlit!)
                float cx = footprintBounds.center.x;
                float innerSouthZ = footprintBounds.min.z - 6.8f;
                float innerWestX = footprintBounds.min.x - 7.5f;
                float innerEastX = footprintBounds.max.x + 7.5f;
                float innerNorthZ = footprintBounds.max.z + 5.8f;

                AddDynamicPoolLight("Sanctuary_SouthPorticoGlow", new Vector3(cx - 4.0f, 3.15f, footprintBounds.min.z - 2.4f), 18.0f, warmHub, 0, 0.0f, 2.55f, true, false, true);
                AddDynamicPoolLight("Sanctuary_SouthPlazaLampW", new Vector3(cx - spanX * 0.28f, 3.20f, innerSouthZ), 15.0f, warmGarden, 0, 0.0f, 1.70f, true, false, true);
                AddDynamicPoolLight("Sanctuary_SouthPlazaLampE", new Vector3(cx + spanX * 0.28f, 3.20f, innerSouthZ), 15.0f, warmGarden, 0, 0.0f, 1.70f, true, false, true);
                AddDynamicPoolLight("Sanctuary_WestBambooDeckLamp", new Vector3(innerWestX, 2.85f, 1.0f), 15.0f, warmGarden, 0, 0.0f, 1.90f, true, false, true);
                AddDynamicPoolLight("Sanctuary_EastTaiChiTerraceLamp", new Vector3(innerEastX, 2.85f, 1.0f), 15.0f, warmGarden, 0, 0.0f, 1.90f, true, false, true);
                AddDynamicPoolLight("Sanctuary_NorthGardenEdgeLamp", new Vector3(cx, 2.65f, innerNorthZ), 15.5f, warmGarden, 0, 0.0f, 1.85f, true, false, true);

                // 3b. V3.6 2.8-Hectare (184m x 152m) Waterfront Sanctuary Park, Arrival Loop & Eco-Parking 2700K Garden Pools
                if (_campusBounds.size.x >= 145f && _campusBounds.size.z >= 120f)
                {
                    // South Ceremonial Gate, Teardrop Drop-Off Loop, Welcome Botanical Island & Ginkgo-Shaded Eco-Parking Carports
                    AddDynamicPoolLight("Park_SouthCeremonialGateGlow", new Vector3(0.0f, 3.30f, -73.5f), 22.0f, warmHub, 0, 0.0f, 2.15f, true, false, true);
                    AddDynamicPoolLight("Park_SouthWelcomeIslandGlow", new Vector3(0.0f, 2.95f, -45.5f), 24.0f, warmGarden, 0, 0.0f, 2.20f, true, false, true);
                    AddDynamicPoolLight("Park_SouthShuttleLayByGlow", new Vector3(20.5f, 3.05f, -31.5f), 17.5f, warmHub, 0, 0.0f, 1.85f, true, false, true);
                    AddDynamicPoolLight("Park_EastEcoParkingCarportW", new Vector3(41.5f, 2.75f, -56.0f), 22.5f, warmGarden, 0, 0.0f, 1.80f, true, false, true);
                    AddDynamicPoolLight("Park_EastEcoParkingCarportE", new Vector3(68.0f, 2.75f, -56.0f), 22.5f, warmGarden, 0, 0.0f, 1.80f, true, false, true);
                    AddDynamicPoolLight("Park_WestEcoParkingCarport", new Vector3(-43.0f, 2.75f, -56.0f), 22.5f, warmGarden, 0, 0.0f, 1.80f, true, false, true);
                    AddDynamicPoolLight("Park_WestLogisticsTrellisGlow", new Vector3(-72.5f, 2.60f, -50.5f), 17.0f, warmGarden, 0, 0.0f, 1.35f, true, false, true);

                    // North Waterfront Lotus Koi Pond, Curved Cedar Footbridge, Twin Tea Pergolas & Canal Overlook Boardwalk
                    AddDynamicPoolLight("Park_NorthLotusFootbridgeGlow", new Vector3(2.0f, 2.70f, 45.0f), 24.0f, warmHub, 0, 0.0f, 2.25f, true, false, true);
                    AddDynamicPoolLight("Park_NorthTeaPergolaWest", new Vector3(-28.5f, 2.95f, 48.0f), 20.5f, warmGarden, 0, 0.0f, 1.95f, true, false, true);
                    AddDynamicPoolLight("Park_NorthTeaPergolaEast", new Vector3(32.5f, 2.95f, 48.0f), 20.5f, warmGarden, 0, 0.0f, 1.95f, true, false, true);
                    AddDynamicPoolLight("Park_NorthOverlookBoardwalkC", new Vector3(0.0f, 2.55f, 64.5f), 23.0f, warmGarden, 0, 0.0f, 2.10f, true, false, true);
                    AddDynamicPoolLight("Park_NorthWaterfrontPromW", new Vector3(-56.0f, 2.65f, 60.5f), 21.0f, warmGarden, 0, 0.0f, 1.70f, true, false, true);
                    AddDynamicPoolLight("Park_NorthWaterfrontPromE", new Vector3(56.0f, 2.65f, 60.5f), 21.0f, warmGarden, 0, 0.0f, 1.70f, true, false, true);

                    // East Rehabilitation Park (280m Walking Track, Sunlit Tai-Chi Medallion Lawn & Chess Pavilion)
                    AddDynamicPoolLight("Park_EastTaiChiMedallionGlow", new Vector3(62.5f, 3.15f, 7.5f), 25.0f, warmGarden, 0, 0.0f, 2.15f, true, false, true);
                    AddDynamicPoolLight("Park_EastChessPavilionGlow", new Vector3(66.0f, 2.95f, 35.5f), 20.5f, warmHub, 0, 0.0f, 1.95f, true, false, true);
                    AddDynamicPoolLight("Park_EastTrackSouthBend", new Vector3(64.0f, 2.60f, -23.0f), 19.5f, warmGarden, 0, 0.0f, 1.60f, true, false, true);

                    // West Horticultural Therapy Planters & Northwest Bamboo Stroll Grove
                    AddDynamicPoolLight("Park_WestHorticultureBedsGlow", new Vector3(-61.5f, 2.95f, 16.5f), 24.0f, warmGarden, 0, 0.0f, 2.10f, true, false, true);
                    AddDynamicPoolLight("Park_WestBambooGroveNorth", new Vector3(-64.0f, 2.85f, 46.5f), 21.0f, warmGarden, 0, 0.0f, 1.75f, true, false, true);
                    AddDynamicPoolLight("Park_WestTrackSouthGarden", new Vector3(-59.0f, 2.60f, -18.0f), 19.0f, warmGarden, 0, 0.0f, 1.55f, true, false, true);
                }

                // 4. 4F Glass Conservatory Skylight & Rooftop Sky Garden Cedar Pergolas (Y = 12.8m)
                if (floorCount > 1)
                {
                    float roofY = ResolveFloorY(floors, floorCount - 1) + 3.2f;
                    float roofDeckX = spanX * 0.39f;
                    float roofDeckZ = footprintBounds.center.z + spanZ * 0.05f;
                    AddDynamicPoolLight("Rooftop_SkyGardenEastGlow", new Vector3(cx + roofDeckX, roofY + 1.95f, roofDeckZ), 15.5f, warmGarden, floorCount, 0.0f, 2.50f, true, true, false);
                    AddDynamicPoolLight("Rooftop_SkyGardenWestGlow", new Vector3(cx - roofDeckX, roofY + 1.95f, roofDeckZ), 15.5f, warmGarden, floorCount, 0.0f, 2.50f, true, true, false);
                    AddDynamicPoolLight("Rooftop_ConservatorySkylightW", new Vector3(cx - 10.5f, roofY + 1.45f, footprintBounds.min.z + spanZ * 0.30f), 16.0f, warmHub, floorCount, 0.0f, 2.05f, false, true, false);
                    AddDynamicPoolLight("Rooftop_ConservatorySkylightE", new Vector3(cx + 10.5f, roofY + 1.45f, footprintBounds.min.z + spanZ * 0.30f), 16.0f, warmHub, floorCount, 0.0f, 2.05f, false, true, false);
                }
            }
            finally
            {
                _isRebuildingPools = false;
            }

            EvaluateAndApplyEffectiveLighting(false);
        }

        private void ConfigureBuiltInQualitySettings()
        {
            // Disable main-camera 2x MSAA (saves ~88.5 MB/frame HDR resolve at QHD; offscreen exhibition captures allocate 4x MSAA explicitly).
            QualitySettings.antiAliasing = 0;
            // Reserve pixel lighting for the shadow-casting sun or moon.
            QualitySettings.pixelLightCount = 1;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.shadowCascades = 2;
            QualitySettings.shadowDistance = 340f;
        }

        private void EnsureLightRig()
        {
            if (_lightRigRoot == null)
            {
                Transform existing = transform.Find("ArchitecturalLightRig");
                if (existing != null)
                {
                    _lightRigRoot = existing;
                }
                else
                {
                    GameObject go = new GameObject("ArchitecturalLightRig");
                    go.transform.SetParent(transform, false);
                    _lightRigRoot = go.transform;
                }
            }

            if (_dynamicPoolsRoot == null)
            {
                Transform existingPools = _lightRigRoot.Find("MultiFloorWarmPools");
                if (existingPools != null)
                {
                    _dynamicPoolsRoot = existingPools;
                }
                else
                {
                    GameObject go = new GameObject("MultiFloorWarmPools");
                    go.transform.SetParent(_lightRigRoot, false);
                    _dynamicPoolsRoot = go.transform;
                }
            }

            if (_keyDirectionalLight == null)
            {
                GameObject sunGo = new GameObject("KeySunDirectional");
                sunGo.transform.SetParent(_lightRigRoot, false);
                _keyDirectionalLight = sunGo.AddComponent<Light>();
                _keyDirectionalLight.type = LightType.Directional;
                _keyDirectionalLight.shadows = LightShadows.Soft;
                _keyDirectionalLight.shadowResolution = LightShadowResolution.High;
                _keyDirectionalLight.shadowBias = 0.022f;
                _keyDirectionalLight.shadowNormalBias = 0.18f;
                _keyDirectionalLight.shadowNearPlane = 0.25f;
            }

            if (_fillDirectionalLight == null)
            {
                GameObject fillGo = new GameObject("SkyBounceFill");
                fillGo.transform.SetParent(_lightRigRoot, false);
                fillGo.transform.rotation = Quaternion.Euler(34f, -125f, 0f);
                _fillDirectionalLight = fillGo.AddComponent<Light>();
                _fillDirectionalLight.type = LightType.Directional;
                _fillDirectionalLight.shadows = LightShadows.None;
                _fillDirectionalLight.renderMode = LightRenderMode.ForceVertex;
            }

            if (_rimDirectionalLight == null)
            {
                GameObject rimGo = new GameObject("SculpturalRimBounce");
                rimGo.transform.SetParent(_lightRigRoot, false);
                rimGo.transform.rotation = Quaternion.Euler(26f, 45f, 0f);
                _rimDirectionalLight = rimGo.AddComponent<Light>();
                _rimDirectionalLight.type = LightType.Directional;
                _rimDirectionalLight.shadows = LightShadows.None;
                _rimDirectionalLight.renderMode = LightRenderMode.ForceVertex;
            }
        }

        private void EnsureStudioCyclorama()
        {
            if (_cycloramaGo == null)
            {
                Transform existing = transform.Find("StudioCycloramaSweep");
                if (existing != null)
                {
                    _cycloramaGo = existing.gameObject;
                }
                else
                {
                    _cycloramaGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
                    _cycloramaGo.name = "StudioCycloramaSweep";
                    _cycloramaGo.transform.SetParent(transform, false);
                    WardLayoutBuilder.SafeDestroy(_cycloramaGo.GetComponent<Collider>());
                }
            }

            Shader shader = _cycloramaShader != null ? _cycloramaShader : Shader.Find("QingHe/StudioCyclorama");
            if (shader != null)
            {
                if (_cycloramaMaterial == null || _cycloramaMaterial.shader != shader)
                {
                    if (_cycloramaMaterial != null) WardLayoutBuilder.SafeDestroy(_cycloramaMaterial);
                    _cycloramaMaterial = new Material(shader) { name = "Mat_StudioCyclorama_Runtime", enableInstancing = true };
                }
            }
            else if (_cycloramaMaterial == null)
            {
                _cycloramaMaterial = new Material(Shader.Find("Standard")) { name = "Mat_StudioCyclorama_Fallback" };
            }

            Renderer r = _cycloramaGo.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = _cycloramaMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
            }

            PositionStudioCyclorama();
        }

        private void PositionStudioCyclorama()
        {
            if (_cycloramaGo == null) return;
            _cycloramaGo.transform.position = new Vector3(_footprintBounds.center.x, _plinthBottomY - 0.02f, _footprintBounds.center.z);
            // 1800m x 1800m infinite alabaster horizon ground plane (Plane is 10m x 10m -> scale 180 = 1800m!)
            _cycloramaGo.transform.localScale = new Vector3(180f, 1f, 180f);
        }

        private void ClearDynamicArchitecturalPools()
        {
            _architecturalLights.Clear();
            if (_dynamicPoolsRoot != null)
            {
                for (int i = _dynamicPoolsRoot.childCount - 1; i >= 0; i--)
                {
                    WardLayoutBuilder.SafeDestroy(_dynamicPoolsRoot.GetChild(i).gameObject);
                }
            }
        }

        private void AddDynamicPoolLight(
            string lightName,
            Vector3 worldPos,
            float range,
            Color color,
            int floorIndex,
            float dayIntensity,
            float nightIntensity,
            bool isCourtyard,
            bool isRooftopOnly = false,
            bool isCampusLight = false,
            bool isConservatory = false)
        {
            GameObject go = new GameObject(lightName);
            go.transform.SetParent(_dynamicPoolsRoot, false);
            go.transform.position = worldPos;

            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.color = color;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            l.renderMode = LightRenderMode.ForceVertex;
            l.enabled = false;

            _architecturalLights.Add(new FloorLightEntry
            {
                Light = l,
                FloorIndex = floorIndex,
                BaseWorldPos = worldPos,
                DayIntensity = dayIntensity,
                NightIntensity = nightIntensity,
                IsCourtyard = isCourtyard,
                IsCampusLight = isCampusLight,
                IsRooftopOnly = isRooftopOnly,
                IsConservatory = isConservatory
            });
        }

        private void EvaluateAndApplyEffectiveLighting(bool notifyEvent)
        {
            EnsureLightRig();
            EnsureStudioCyclorama();

            float targetMinute = ResolveEffectiveMinuteOfDay();
            string prevLabel = _currentPeriodLabelZh;
            _effectiveMinuteOfDay = targetMinute;
            _currentPeriodLabelZh = ResolveEffectivePeriodLabelZh(targetMinute);

            TimeKeyframe k = SampleColorScript(targetMinute);
            k = ApplyWeatherMoodOverlay(k, _activeWeatherMood, out float fogStart, out float fogEnd, out float fogDensity, out float rainAmt, out float wetness, out float autumnFactor);

            if (_dreamscapeActive && _dreamscapeBlend > 0.001f)
            {
                k = ApplyDreamscapeOverlay(k, _dreamscapeBlend, ref fogStart, ref fogEnd, ref fogDensity);
            }

            // Ease warm interior fill & dusk exposure when roof is sliced open in StackedCutaway / SoloFloor
            // so 2F/3F honey-oak floors stay tactile & balanced (~0.85x) while FullBuilding windows keep rich 2700K glow!
            float appliedInteriorWarm = _isAllFloorsMode ? k.InteriorWarmFactor : k.InteriorWarmFactor * 0.42f;
            if (!_isAllFloorsMode && k.InteriorWarmFactor > 0.35f)
            {
                float cutAtten = Mathf.Clamp01((k.InteriorWarmFactor - 0.35f) * 2.0f);
                k.PostFx.Exposure *= Mathf.Lerp(1.0f, 0.87f, cutAtten);
            }

            _currentNightFactor = k.NightFactor;
            _currentInteriorWarmFactor = appliedInteriorWarm;
            _currentCourtyardLanternFactor = k.CourtyardLanternFactor;
            _currentBackdropTopColor = k.BackdropTop;
            _currentBackdropHorizonColor = k.BackdropHorizon;
            _currentPostFx = k.PostFx;

            if (_keyDirectionalLight != null)
            {
                _keyDirectionalLight.color = k.KeyColor;
                _keyDirectionalLight.intensity = k.KeyIntensity;
                _keyDirectionalLight.transform.rotation = Quaternion.Euler(k.KeyElevation, k.KeyAzimuth, 0f);
                _keyDirectionalLight.shadowStrength = k.ShadowStrength;
            }

            if (_fillDirectionalLight != null)
            {
                _fillDirectionalLight.color = k.FillColor;
                _fillDirectionalLight.intensity = k.FillIntensity;
                _fillDirectionalLight.transform.rotation = Quaternion.Euler(34f, k.KeyAzimuth + 145f, 0f);
            }

            if (_rimDirectionalLight != null)
            {
                _rimDirectionalLight.color = k.RimColor;
                _rimDirectionalLight.intensity = k.RimIntensity;
                _rimDirectionalLight.transform.rotation = Quaternion.Euler(24f, k.KeyAzimuth - 135f, 0f);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = false; // Handled artistically by QingHe/InfiniteWhiteCityFog & Cyclorama
            RenderSettings.ambientSkyColor = k.AmbientSky;
            RenderSettings.ambientEquatorColor = k.AmbientEquator;
            RenderSettings.ambientGroundColor = k.AmbientGround;

            PushGlobalAtmosphereUniforms(k, fogStart, fogEnd, fogDensity, rainAmt, wetness, autumnFactor);
            ApplyStudioCycloramaAndCameraClear(k);
            ApplyInteriorAndCourtyardFixtures(appliedInteriorWarm, k.CourtyardLanternFactor);

            if (notifyEvent || !string.Equals(prevLabel, _currentPeriodLabelZh, StringComparison.Ordinal))
            {
                OnLightingStateChanged?.Invoke(_activePreset, _effectiveMinuteOfDay, _currentPeriodLabelZh);
            }
        }

        private void PushGlobalAtmosphereUniforms(
            TimeKeyframe k,
            float fogStart,
            float fogEnd,
            float fogDensity,
            float rainAmt,
            float wetness,
            float autumnFactor)
        {
            Color shadowLin = k.GlobalShaderShadowTint.linear;
            shadowLin.a = Mathf.Lerp(0.76f, 0.92f, Mathf.Max(k.NightFactor, k.InteriorWarmFactor * 0.85f));
            Shader.SetGlobalColor(GlobalShadowTintId, shadowLin);

            Color horizonLin = k.BackdropHorizon.linear;
            horizonLin.a = 1.0f;
            Shader.SetGlobalColor(GlobalHorizonColorId, horizonLin);

            float heightFalloff = Mathf.Lerp(0.008f, 0.011f, Mathf.Max(k.NightFactor, rainAmt));
            Shader.SetGlobalVector(GlobalFogParamsId, new Vector4(fogStart, fogEnd, fogDensity, heightFalloff));
            Shader.SetGlobalFloat(GlobalRainAmountId, rainAmt);
            Shader.SetGlobalFloat(GlobalWetnessId, wetness);
            Shader.SetGlobalFloat(GlobalAutumnFactorId, autumnFactor);
            Shader.SetGlobalFloat(GlobalNightFactorId, k.NightFactor);
            Shader.SetGlobalFloat(GlobalDreamscapeBlendId, _dreamscapeActive ? _dreamscapeBlend : 0f);
            float sanctuaryRadius = Mathf.Max(52f, Mathf.Max(_campusBounds.extents.x, _campusBounds.extents.z));
            Shader.SetGlobalVector(GlobalSanctuaryCenterId, new Vector4(_footprintBounds.center.x, 0f, _footprintBounds.center.z, sanctuaryRadius));

            Vector3 toSun = _keyDirectionalLight != null
                ? -_keyDirectionalLight.transform.forward.normalized
                : new Vector3(0.75f, 0.33f, -0.58f).normalized;
            Shader.SetGlobalVector(GlobalSunDirectionId, new Vector4(toSun.x, toSun.y, toSun.z, k.KeyIntensity));
            Color sunLin = k.KeyColor.linear;
            sunLin.a = k.KeyIntensity;
            Shader.SetGlobalColor(GlobalSunColorId, sunLin);
        }

        private void ApplyStudioCycloramaAndCameraClear(TimeKeyframe k)
        {
            if (_cycloramaMaterial != null)
            {
                if (_cycloramaMaterial.HasProperty(TopColorId)) _cycloramaMaterial.SetColor(TopColorId, k.BackdropTop);
                if (_cycloramaMaterial.HasProperty(HorizonColorId)) _cycloramaMaterial.SetColor(HorizonColorId, k.BackdropHorizon);
                if (_cycloramaMaterial.HasProperty(CenterColorId)) _cycloramaMaterial.SetColor(CenterColorId, k.BackdropCenter);
                if (_cycloramaMaterial.HasProperty(ShadowTintId)) _cycloramaMaterial.SetColor(ShadowTintId, k.BackdropShadowTint);
                if (_cycloramaMaterial.HasProperty(ShadowOpacityId)) _cycloramaMaterial.SetFloat(ShadowOpacityId, k.BackdropShadowOpacity);
                if (_cycloramaMaterial.HasProperty(FocusCenterXZId))
                {
                    _cycloramaMaterial.SetVector(FocusCenterXZId, new Vector4(_footprintBounds.center.x, _footprintBounds.center.z, 0f, 0f));
                }
                if (_cycloramaMaterial.HasProperty(CenterGlowRadiusId))
                {
                    float rad = Mathf.Max(68f, Mathf.Max(_footprintBounds.size.x, _footprintBounds.size.z) * 1.15f);
                    _cycloramaMaterial.SetFloat(CenterGlowRadiusId, rad);
                }
            }

            Camera cam = _dioramaCamera != null ? _dioramaCamera : Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = k.BackdropHorizon;
                if (cam.farClipPlane < 1500f)
                {
                    cam.farClipPlane = 1800f;
                }
            }
        }

        private bool IsFloorLightVisible(int floorIndex)
        {
            return _floorVisibilityOverride != null
                ? _floorVisibilityOverride(floorIndex)
                : floorIndex <= _highestVisibleFloor;
        }

        [NonSerialized] private readonly Light[] _nearestBedsideLights = new Light[4];
        [NonSerialized] private readonly float[] _nearestBedsideDistances = new float[4];
        [NonSerialized] private bool _closeIndoorView;
        [NonSerialized] private bool _wasNearBedsideLamps;
        [NonSerialized] private Vector3 _lastBedsideCameraPosition;

        internal void SetCloseIndoorView(bool close)
        {
            if (_closeIndoorView == close) return;
            _closeIndoorView = close;
            ApplyInteriorAndCourtyardFixtures(_currentInteriorWarmFactor, _currentCourtyardLanternFactor);
        }

        internal void SetSealedIndoorFloors(int floorMask)
        {
            if (floorMask == _sealedIndoorFloors) return;
            _sealedIndoorFloors = floorMask;
            ApplyInteriorAndCourtyardFixtures(_currentInteriorWarmFactor, _currentCourtyardLanternFactor);
        }

        internal void SetTightSingleCascadeShadowResolution(bool tightSingleCascade)
        {
            if (_keyDirectionalLight == null) return;
            LightShadowResolution target = tightSingleCascade ? LightShadowResolution.Medium : LightShadowResolution.High;
            if (_keyDirectionalLight.shadowResolution != target)
            {
                _keyDirectionalLight.shadowResolution = target;
            }
        }

        private bool IsIndoorFloorLightVisible(int floorIndex) =>
            (_sealedIndoorFloors & (1 << floorIndex)) == 0 && IsFloorLightVisible(floorIndex);

        internal void RefreshBedsideLampBudget(Camera camera, bool refresh = false)
        {
            if (_bedsideLamps.Count == 0) return;
            bool near = camera && (camera.orthographic ? camera.orthographicSize <= 22f
                : _footprintBounds.SqrDistance(camera.transform.position) <= 22f * 22f);
            Vector3 position = near ? camera.transform.position : Vector3.zero;
            if (!refresh && near == _wasNearBedsideLamps
                && (!near || (position - _lastBedsideCameraPosition).sqrMagnitude < 0.0001f)) return;
            _wasNearBedsideLamps = near;
            _lastBedsideCameraPosition = position;

            int count = 0;
            if (near)
            {
                foreach (FloorLightEntry entry in _bedsideLamps)
                {
                    Light lamp = entry.Light;
                    if (!lamp || !IsIndoorFloorLightVisible(entry.FloorIndex)
                        || Mathf.Lerp(entry.DayIntensity, entry.NightIntensity, _currentInteriorWarmFactor) <= 0.02f) continue;
                    float distance = (lamp.transform.position - position).sqrMagnitude;
                    if (distance > 22f * 22f) continue;
                    int index = count;
                    while (index > 0 && distance < _nearestBedsideDistances[index - 1]) index--;
                    if (index >= _nearestBedsideLights.Length) continue;
                    count = Mathf.Min(count + 1, _nearestBedsideLights.Length);
                    for (int j = count - 1; j > index; j--)
                    {
                        _nearestBedsideLights[j] = _nearestBedsideLights[j - 1];
                        _nearestBedsideDistances[j] = _nearestBedsideDistances[j - 1];
                    }
                    _nearestBedsideLights[index] = lamp;
                    _nearestBedsideDistances[index] = distance;
                }
            }

            foreach (FloorLightEntry entry in _bedsideLamps)
            {
                Light lamp = entry.Light;
                if (!lamp) continue;
                int slot = 0;
                while (slot < count && _nearestBedsideLights[slot] != lamp) slot++;
                float intensity = slot < count ? Mathf.Lerp(entry.DayIntensity, entry.NightIntensity, _currentInteriorWarmFactor) : 0f;
                if (lamp.intensity != intensity) lamp.intensity = intensity;
                bool enabled = intensity > 0.02f;
                if (lamp.enabled != enabled) lamp.enabled = enabled;
                if (lamp.renderMode != LightRenderMode.ForceVertex) lamp.renderMode = LightRenderMode.ForceVertex;
            }
        }

        private void ApplyInteriorAndCourtyardFixtures(float interiorWarmFactor, float courtyardLanternFactor)
        {
            for (int i = 0; i < _architecturalLights.Count; i++)
            {
                FloorLightEntry entry = _architecturalLights[i];
                if (entry.Light == null) continue;

                bool isSealedFloor = (_sealedIndoorFloors & (1 << entry.FloorIndex)) != 0;
                bool visible;
                if (entry.IsRooftopOnly) visible = _isRoofVisible;
                else if (entry.IsCampusLight || entry.IsCourtyard) visible = _isCampusVisible;
                else if (isSealedFloor) visible = false;
                else if (entry.IsConservatory) visible = IsFloorLightVisible(entry.FloorIndex);
                else if (_isAllFloorsMode && !_closeIndoorView && entry.FloorIndex < 3) visible = false; // Sealed 1F-3F rooms use analytical 2700K window shader in FullBuilding
                else visible = IsIndoorFloorLightVisible(entry.FloorIndex);

                if (visible && !entry.IsCampusLight && !entry.IsCourtyard && !entry.IsRooftopOnly && _floorOffsetProvider != null)
                {
                    Vector3 targetPos = entry.BaseWorldPos + _floorOffsetProvider(entry.FloorIndex);
                    if ((entry.Light.transform.position - targetPos).sqrMagnitude > 0.00001f)
                    {
                        entry.Light.transform.position = targetPos;
                    }
                }

                float t = entry.IsCourtyard ? courtyardLanternFactor : interiorWarmFactor;
                float intensity = visible ? Mathf.Lerp(entry.DayIntensity, entry.NightIntensity, t) : 0f;
                entry.Light.intensity = intensity;
                entry.Light.enabled = intensity > 0.05f;
            }

            RefreshBedsideLampBudget(_dioramaCamera, true);

            for (int i = 0; i < _roomRigs.Count; i++)
            {
                WardRoomVisualRig rig = _roomRigs[i];
                if (rig == null) continue;
                bool visible = IsIndoorFloorLightVisible(rig.FloorIndex)
                    || (string.Equals(rig.RoomId, "F4_living_room", StringComparison.OrdinalIgnoreCase)
                        && IsFloorLightVisible(rig.FloorIndex));
                rig.SetNightWarmGlow(visible ? interiorWarmFactor : 0f);
            }

            float glow = _isCampusVisible ? Mathf.Lerp(0.08f, 1.0f, courtyardLanternFactor) : 0f;
            if (Mathf.Abs(glow - _lastLanternGlow) <= 0.001f) return;
            _lastLanternGlow = glow;
            Color emission = WarmHdrBase * glow;
            foreach (Material material in _emissiveLanternMaterials)
                if (material) material.SetColor(EmissionColorId, emission);
        }

        private float ResolveEffectiveMinuteOfDay()
        {
            switch (_activePreset)
            {
                case DioramaLightingPreset.Morning: return 465f;     // 07:45
                case DioramaLightingPreset.BrightDay: return 750f;   // 12:30
                case DioramaLightingPreset.GoldenDusk: return 1065f; // 17:45
                case DioramaLightingPreset.BlueHour: return 1185f;   // 19:45
                case DioramaLightingPreset.WarmNight: return 1290f;  // 21:30
                default:
                    return _manualMinuteOverride ?? _simMinuteOfDay;
            }
        }

        private string ResolveEffectivePeriodLabelZh(float minuteOfDay)
        {
            if (_dreamscapeActive && _dreamscapeBlend > 0.4f)
            {
                return "织梦";
            }

            float hour = Mathf.Repeat(minuteOfDay, 1440f) / 60f;
            int period = hour >= 6f && hour < 9.5f ? 0
                : hour >= 9.5f && hour < 16f ? 1
                : hour >= 16f && hour < 19f ? 2
                : hour >= 19f && hour < 20.5f ? 3 : 4;
            int weather = _activeWeatherMood switch
            {
                WeatherPreset.GentleRain => 1,
                WeatherPreset.MorningMist => 2,
                WeatherPreset.GinkgoAutumn => 3,
                _ => 0
            };
            return PeriodLabels[weather, period];
        }

        private static readonly string[,] PeriodLabels =
        {
            { "晨光", "晴昼", "暖昏", "蓝调", "暖夜" },
            { "晨光·细雨", "晴昼·细雨", "暖昏·细雨", "蓝调·细雨", "暖夜·细雨" },
            { "晨光·晨雾", "晴昼·晨雾", "暖昏·晨雾", "蓝调·晨雾", "暖夜·晨雾" },
            { "晨光·秋杏", "晴昼·秋杏", "暖昏·秋杏", "蓝调·秋杏", "暖夜·秋杏" }
        };

        private static TimeKeyframe ApplyWeatherMoodOverlay(
            TimeKeyframe k,
            WeatherPreset weather,
            out float fogStart,
            out float fogEnd,
            out float fogDensity,
            out float rainAmt,
            out float wetness,
            out float autumnFactor)
        {
            fogStart = 170f;
            fogEnd = 1080f;
            fogDensity = 0.96f;
            rainAmt = 0f;
            wetness = 0f;
            autumnFactor = 0f;

            switch (weather)
            {
                case WeatherPreset.GentleRain:
                    // Cool poetic mist rain; indoor 2700K lamps turn up warmly so CareHome glows & shimmers in the North Canal!
                    rainAmt = 0.96f;
                    wetness = 0.94f;
                    fogStart = 96f;
                    fogEnd = 620f;
                    fogDensity = 1.0f;

                    float dayWeight = 1f - k.NightFactor * 0.74f;
                    k.KeyColor = Color.Lerp(k.KeyColor, new Color(0.745f, 0.808f, 0.878f, 1f), 0.68f * dayWeight);
                    k.KeyIntensity *= Mathf.Lerp(0.82f, 0.66f, dayWeight);
                    k.ShadowStrength *= 0.56f;
                    k.AmbientSky = Color.Lerp(k.AmbientSky, new Color(0.510f, 0.580f, 0.675f, 1f), 0.58f * dayWeight);
                    k.AmbientEquator = Color.Lerp(k.AmbientEquator, new Color(0.655f, 0.706f, 0.769f, 1f), 0.55f * dayWeight);
                    k.BackdropTop = Color.Lerp(k.BackdropTop, new Color(0.635f, 0.698f, 0.769f, 1f), 0.65f * dayWeight);
                    k.BackdropHorizon = Color.Lerp(k.BackdropHorizon, new Color(0.788f, 0.827f, 0.875f, 1f), 0.68f * dayWeight);
                    k.BackdropCenter = Color.Lerp(k.BackdropCenter, new Color(0.824f, 0.851f, 0.886f, 1f), 0.55f * dayWeight);
                    k.GlobalShaderShadowTint = Color.Lerp(k.GlobalShaderShadowTint, new Color(0.286f, 0.345f, 0.451f, 1f), 0.65f);
                    k.InteriorWarmFactor = Mathf.Clamp01(Mathf.Max(k.InteriorWarmFactor, 0.78f));
                    k.CourtyardLanternFactor = Mathf.Clamp01(Mathf.Max(k.CourtyardLanternFactor, 0.82f));
                    k.PostFx.Saturation *= 0.96f;
                    k.PostFx.BloomIntensity = Mathf.Max(k.PostFx.BloomIntensity, 0.38f);
                    k.PostFx.BloomThreshold = Mathf.Min(k.PostFx.BloomThreshold, 1.15f);
                    break;

                case WeatherPreset.MorningMist:
                    // Soft luminous pearl morning haze wrapping the distant white city
                    fogStart = 68f;
                    fogEnd = 460f;
                    fogDensity = 1.0f;
                    wetness = 0.22f;

                    float mistDay = 1f - k.NightFactor * 0.65f;
                    k.KeyColor = Color.Lerp(k.KeyColor, new Color(0.961f, 0.894f, 0.800f, 1f), 0.45f * mistDay);
                    k.ShadowStrength *= 0.74f;
                    k.BackdropTop = Color.Lerp(k.BackdropTop, new Color(0.855f, 0.878f, 0.886f, 1f), 0.52f * mistDay);
                    k.BackdropHorizon = Color.Lerp(k.BackdropHorizon, new Color(0.918f, 0.918f, 0.902f, 1f), 0.66f * mistDay);
                    k.GlobalShaderShadowTint = Color.Lerp(k.GlobalShaderShadowTint, new Color(0.424f, 0.447f, 0.490f, 1f), 0.45f);
                    k.InteriorWarmFactor = Mathf.Clamp01(k.InteriorWarmFactor + 0.18f);
                    k.PostFx.BloomIntensity = Mathf.Max(k.PostFx.BloomIntensity, 0.22f);
                    break;

                case WeatherPreset.GinkgoAutumn:
                    // Crisp golden autumn sunlight + gilded ginkgo canopy shift
                    autumnFactor = 0.86f;
                    fogStart = 140f;
                    fogEnd = 840f;

                    float autDay = 1f - k.NightFactor * 0.60f;
                    k.KeyColor = Color.Lerp(k.KeyColor, new Color(1.000f, 0.820f, 0.549f, 1f), 0.52f * autDay);
                    k.AmbientEquator = Color.Lerp(k.AmbientEquator, new Color(0.882f, 0.745f, 0.569f, 1f), 0.42f * autDay);
                    k.BackdropHorizon = Color.Lerp(k.BackdropHorizon, new Color(0.949f, 0.855f, 0.753f, 1f), 0.48f * autDay);
                    k.GlobalShaderShadowTint = Color.Lerp(k.GlobalShaderShadowTint, new Color(0.416f, 0.357f, 0.420f, 1f), 0.50f);
                    k.PostFx.Saturation *= 1.06f;
                    k.PostFx.HighlightTintColor = Color.Lerp(k.PostFx.HighlightTintColor, new Color(1.06f, 0.97f, 0.86f, 1f), 0.5f);
                    break;

                default:
                    break;
            }

            return k;
        }

        private static TimeKeyframe ApplyDreamscapeOverlay(
            TimeKeyframe k,
            float blend,
            ref float fogStart,
            ref float fogEnd,
            ref float fogDensity)
        {
            float t = Mathf.Clamp01(blend);
            fogStart = Mathf.Lerp(fogStart, 72f, t);
            fogEnd = Mathf.Lerp(fogEnd, 540f, t);
            fogDensity = 1.0f;

            k.KeyColor = Color.Lerp(k.KeyColor, new Color(0.400f, 0.533f, 0.839f, 1f), t);
            k.KeyIntensity = Mathf.Lerp(k.KeyIntensity, 0.38f, t);
            k.ShadowStrength = Mathf.Lerp(k.ShadowStrength, 0.28f, t);

            k.AmbientSky = Color.Lerp(k.AmbientSky, new Color(0.055f, 0.086f, 0.188f, 1f), t);
            k.AmbientEquator = Color.Lerp(k.AmbientEquator, new Color(0.106f, 0.173f, 0.349f, 1f), t);
            k.AmbientGround = Color.Lerp(k.AmbientGround, new Color(0.067f, 0.098f, 0.204f, 1f), t);

            k.BackdropTop = Color.Lerp(k.BackdropTop, new Color(0.055f, 0.086f, 0.188f, 1f), t);
            k.BackdropHorizon = Color.Lerp(k.BackdropHorizon, new Color(0.106f, 0.173f, 0.349f, 1f), t);
            k.BackdropCenter = Color.Lerp(k.BackdropCenter, new Color(0.137f, 0.204f, 0.384f, 1f), t);
            k.GlobalShaderShadowTint = Color.Lerp(k.GlobalShaderShadowTint, new Color(0.086f, 0.125f, 0.251f, 1f), t);

            k.InteriorWarmFactor = Mathf.Lerp(k.InteriorWarmFactor, 0.82f, t);
            k.CourtyardLanternFactor = Mathf.Lerp(k.CourtyardLanternFactor, 0.72f, t);
            k.NightFactor = Mathf.Lerp(k.NightFactor, 1.0f, t);

            k.PostFx.Exposure = Mathf.Lerp(k.PostFx.Exposure, 0.96f, t);
            k.PostFx.BloomThreshold = Mathf.Lerp(k.PostFx.BloomThreshold, 1.16f, t);
            k.PostFx.BloomIntensity = Mathf.Lerp(k.PostFx.BloomIntensity, 0.44f, t);
            k.PostFx.BloomTint = Color.Lerp(k.PostFx.BloomTint, new Color(1.00f, 0.85f, 0.56f, 1f), t);
            k.PostFx.VignetteStrength = Mathf.Lerp(k.PostFx.VignetteStrength, 0.16f, t);
            k.PostFx.VignetteColor = Color.Lerp(k.PostFx.VignetteColor, new Color(0.04f, 0.07f, 0.18f, 1f), t);
            return k;
        }

        private static TimeKeyframe SampleColorScript(float minute)
        {
            float m = Mathf.Repeat(minute, 1440f);
            for (int i = 0; i < Keyframes.Length - 1; i++)
            {
                TimeKeyframe a = Keyframes[i];
                TimeKeyframe b = Keyframes[i + 1];
                if (m >= a.Minute && m <= b.Minute)
                {
                    float span = Mathf.Max(0.001f, b.Minute - a.Minute);
                    float rawT = Mathf.Clamp01((m - a.Minute) / span);
                    float t = rawT * rawT * (3f - 2f * rawT);
                    return LerpKeyframe(a, b, t);
                }
            }

            return Keyframes[0];
        }

        private static TimeKeyframe LerpKeyframe(TimeKeyframe a, TimeKeyframe b, float t)
        {
            return new TimeKeyframe
            {
                Minute = Mathf.Lerp(a.Minute, b.Minute, t),
                KeyColor = Color.Lerp(a.KeyColor, b.KeyColor, t),
                KeyIntensity = Mathf.Lerp(a.KeyIntensity, b.KeyIntensity, t),
                KeyElevation = Mathf.Lerp(a.KeyElevation, b.KeyElevation, t),
                KeyAzimuth = Mathf.LerpAngle(a.KeyAzimuth, b.KeyAzimuth, t),
                ShadowStrength = Mathf.Lerp(a.ShadowStrength, b.ShadowStrength, t),

                FillColor = Color.Lerp(a.FillColor, b.FillColor, t),
                FillIntensity = Mathf.Lerp(a.FillIntensity, b.FillIntensity, t),
                RimColor = Color.Lerp(a.RimColor, b.RimColor, t),
                RimIntensity = Mathf.Lerp(a.RimIntensity, b.RimIntensity, t),

                AmbientSky = Color.Lerp(a.AmbientSky, b.AmbientSky, t),
                AmbientEquator = Color.Lerp(a.AmbientEquator, b.AmbientEquator, t),
                AmbientGround = Color.Lerp(a.AmbientGround, b.AmbientGround, t),

                BackdropTop = Color.Lerp(a.BackdropTop, b.BackdropTop, t),
                BackdropHorizon = Color.Lerp(a.BackdropHorizon, b.BackdropHorizon, t),
                BackdropCenter = Color.Lerp(a.BackdropCenter, b.BackdropCenter, t),
                BackdropShadowTint = Color.Lerp(a.BackdropShadowTint, b.BackdropShadowTint, t),
                BackdropShadowOpacity = Mathf.Lerp(a.BackdropShadowOpacity, b.BackdropShadowOpacity, t),
                GlobalShaderShadowTint = Color.Lerp(a.GlobalShaderShadowTint, b.GlobalShaderShadowTint, t),

                InteriorWarmFactor = Mathf.Lerp(a.InteriorWarmFactor, b.InteriorWarmFactor, t),
                CourtyardLanternFactor = Mathf.Lerp(a.CourtyardLanternFactor, b.CourtyardLanternFactor, t),
                NightFactor = Mathf.Lerp(a.NightFactor, b.NightFactor, t),

                PostFx = new DioramaPostFxParams
                {
                    Exposure = Mathf.Lerp(a.PostFx.Exposure, b.PostFx.Exposure, t),
                    TonemapStrength = Mathf.Lerp(a.PostFx.TonemapStrength, b.PostFx.TonemapStrength, t),
                    Saturation = Mathf.Lerp(a.PostFx.Saturation, b.PostFx.Saturation, t),
                    BloomThreshold = Mathf.Lerp(a.PostFx.BloomThreshold, b.PostFx.BloomThreshold, t),
                    BloomSoftKnee = Mathf.Lerp(a.PostFx.BloomSoftKnee, b.PostFx.BloomSoftKnee, t),
                    BloomIntensity = Mathf.Lerp(a.PostFx.BloomIntensity, b.PostFx.BloomIntensity, t),
                    BloomTint = Color.Lerp(a.PostFx.BloomTint, b.PostFx.BloomTint, t),
                    ShadowTintColor = Color.Lerp(a.PostFx.ShadowTintColor, b.PostFx.ShadowTintColor, t),
                    HighlightTintColor = Color.Lerp(a.PostFx.HighlightTintColor, b.PostFx.HighlightTintColor, t),
                    SplitToneStrength = Mathf.Lerp(a.PostFx.SplitToneStrength, b.PostFx.SplitToneStrength, t),
                    VignetteStrength = Mathf.Lerp(a.PostFx.VignetteStrength, b.PostFx.VignetteStrength, t),
                    VignetteColor = Color.Lerp(a.PostFx.VignetteColor, b.PostFx.VignetteColor, t)
                }
            };
        }

        private static TimeKeyframe[] BuildColorScriptKeyframes()
        {
            // 1. 2700K Deep Indigo Night Lantern (21:00 - 05:00) — Sole glowing warm jewel-box sanctuary in a hushed #1D2C54 indigo metropolis
            TimeKeyframe night = new TimeKeyframe
            {
                Minute = 0f,
                KeyColor = new Color(0.431f, 0.565f, 0.831f, 1f), // #6E90D4
                KeyIntensity = 0.48f,
                KeyElevation = 38f,
                KeyAzimuth = 308f,
                ShadowStrength = 0.40f,

                FillColor = new Color(0.165f, 0.247f, 0.439f, 1f),
                FillIntensity = 0.25f,
                RimColor = new Color(0.980f, 0.745f, 0.455f, 1f),
                RimIntensity = 0.16f,

                AmbientSky = new Color(0.094f, 0.141f, 0.275f, 1f),     // #182446
                AmbientEquator = new Color(0.125f, 0.180f, 0.329f, 1f),
                AmbientGround = new Color(0.078f, 0.110f, 0.204f, 1f),

                BackdropTop = new Color(0.067f, 0.102f, 0.212f, 1f),     // #111A36 deep midnight indigo
                BackdropHorizon = new Color(0.114f, 0.173f, 0.329f, 1f), // #1D2C54 deep indigo night horizon
                BackdropCenter = new Color(0.133f, 0.196f, 0.357f, 1f),
                BackdropShadowTint = new Color(0.32f, 0.38f, 0.58f, 1f),
                BackdropShadowOpacity = 0.48f,
                GlobalShaderShadowTint = new Color(0.094f, 0.133f, 0.267f, 1f), // #182244 deep indigo shadow

                InteriorWarmFactor = 1.00f,
                CourtyardLanternFactor = 1.00f,
                NightFactor = 1.00f,

                PostFx = new DioramaPostFxParams
                {
                    Exposure = 1.05f,
                    TonemapStrength = 0.86f,
                    Saturation = 1.14f,
                    BloomThreshold = 1.08f,
                    BloomSoftKnee = 0.48f,
                    BloomIntensity = 0.48f,
                    BloomTint = new Color(1.000f, 0.792f, 0.447f, 1f), // #FFCA72
                    ShadowTintColor = new Color(0.84f, 0.90f, 1.12f, 1f),
                    HighlightTintColor = new Color(1.08f, 0.96f, 0.84f, 1f),
                    SplitToneStrength = 0.22f,
                    VignetteStrength = 0.15f,
                    VignetteColor = new Color(0.04f, 0.07f, 0.15f, 1f)
                }
            };

            // 2. Morning Dawn (06:15 = 375m) — Peach-apricot awakening over misty white city
            TimeKeyframe dawn = new TimeKeyframe
            {
                Minute = 375f,
                KeyColor = new Color(1.000f, 0.784f, 0.588f, 1f), // #FFC896
                KeyIntensity = 0.92f,
                KeyElevation = 21f,
                KeyAzimuth = 104f,
                ShadowStrength = 0.48f,

                FillColor = new Color(0.722f, 0.800f, 0.902f, 1f), // #B8CCE6
                FillIntensity = 0.34f,
                RimColor = new Color(1.000f, 0.843f, 0.686f, 1f),
                RimIntensity = 0.16f,

                AmbientSky = new Color(0.722f, 0.800f, 0.902f, 1f),
                AmbientEquator = new Color(0.965f, 0.871f, 0.784f, 1f),
                AmbientGround = new Color(0.659f, 0.580f, 0.522f, 1f),

                BackdropTop = new Color(0.843f, 0.824f, 0.804f, 1f),
                BackdropHorizon = new Color(0.965f, 0.871f, 0.784f, 1f), // #F6DEC8
                BackdropCenter = new Color(0.976f, 0.914f, 0.851f, 1f),
                BackdropShadowTint = new Color(0.62f, 0.58f, 0.66f, 1f),
                BackdropShadowOpacity = 0.40f,
                GlobalShaderShadowTint = new Color(0.420f, 0.380f, 0.478f, 1f), // #6B617A

                InteriorWarmFactor = 0.40f,
                CourtyardLanternFactor = 0.36f,
                NightFactor = 0.28f,

                PostFx = new DioramaPostFxParams
                {
                    Exposure = 1.02f,
                    TonemapStrength = 0.80f,
                    Saturation = 1.08f,
                    BloomThreshold = 1.05f,
                    BloomSoftKnee = 0.44f,
                    BloomIntensity = 0.28f,
                    BloomTint = new Color(1.00f, 0.88f, 0.72f, 1f),
                    ShadowTintColor = new Color(0.94f, 0.94f, 1.05f, 1f),
                    HighlightTintColor = new Color(1.05f, 0.98f, 0.90f, 1f),
                    SplitToneStrength = 0.14f,
                    VignetteStrength = 0.08f,
                    VignetteColor = new Color(0.24f, 0.22f, 0.24f, 1f)
                }
            };

            // 3. Crisp Morning (07:45 = 465m)
            TimeKeyframe morning = new TimeKeyframe
            {
                Minute = 465f,
                KeyColor = new Color(1.000f, 0.918f, 0.788f, 1f),
                KeyIntensity = 0.90f,
                KeyElevation = 31f,
                KeyAzimuth = 122f,
                ShadowStrength = 0.56f,

                FillColor = new Color(0.741f, 0.835f, 0.914f, 1f),
                FillIntensity = 0.20f,
                RimColor = new Color(1.000f, 0.922f, 0.820f, 1f),
                RimIntensity = 0.06f,

                AmbientSky = new Color(0.659f, 0.745f, 0.816f, 1f),
                AmbientEquator = new Color(0.761f, 0.714f, 0.647f, 1f),
                AmbientGround = new Color(0.561f, 0.506f, 0.447f, 1f),

                BackdropTop = new Color(0.918f, 0.902f, 0.867f, 1f),
                BackdropHorizon = new Color(0.953f, 0.933f, 0.894f, 1f),
                BackdropCenter = new Color(0.969f, 0.953f, 0.918f, 1f),
                BackdropShadowTint = new Color(0.63f, 0.60f, 0.62f, 1f),
                BackdropShadowOpacity = 0.38f,
                GlobalShaderShadowTint = new Color(0.424f, 0.392f, 0.451f, 1f),

                InteriorWarmFactor = 0.05f,
                CourtyardLanternFactor = 0.02f,
                NightFactor = 0.02f,

                PostFx = new DioramaPostFxParams
                {
                    Exposure = 0.92f,
                    TonemapStrength = 0.80f,
                    Saturation = 1.10f,
                    BloomThreshold = 1.60f,
                    BloomSoftKnee = 0.32f,
                    BloomIntensity = 0.07f,
                    BloomTint = new Color(1.00f, 0.94f, 0.82f, 1f),
                    ShadowTintColor = new Color(0.96f, 0.97f, 1.03f, 1f),
                    HighlightTintColor = new Color(1.02f, 0.99f, 0.94f, 1f),
                    SplitToneStrength = 0.10f,
                    VignetteStrength = 0.06f,
                    VignetteColor = new Color(0.32f, 0.30f, 0.28f, 1f)
                }
            };

            // 4. Bright Noon (10:00 - 15:30) — SANAA museum alabaster clarity + rich warm QingHe sanctuary
            TimeKeyframe brightDayStart = new TimeKeyframe
            {
                Minute = 600f,
                KeyColor = new Color(1.000f, 0.957f, 0.878f, 1f), // #FFF4E0
                KeyIntensity = 1.02f,
                KeyElevation = 46f,
                KeyAzimuth = 148f,
                ShadowStrength = 0.54f,

                FillColor = new Color(0.722f, 0.816f, 0.871f, 1f), // #B8D0DE
                FillIntensity = 0.24f,
                RimColor = new Color(0.980f, 0.941f, 0.871f, 1f),
                RimIntensity = 0.08f,

                AmbientSky = new Color(0.722f, 0.816f, 0.871f, 1f),
                AmbientEquator = new Color(0.812f, 0.776f, 0.722f, 1f),
                AmbientGround = new Color(0.620f, 0.573f, 0.514f, 1f),

                BackdropTop = new Color(0.922f, 0.906f, 0.875f, 1f),
                BackdropHorizon = new Color(0.953f, 0.933f, 0.894f, 1f), // #F3EEE4
                BackdropCenter = new Color(0.969f, 0.957f, 0.925f, 1f),
                BackdropShadowTint = new Color(0.63f, 0.61f, 0.63f, 1f),
                BackdropShadowOpacity = 0.36f,
                GlobalShaderShadowTint = new Color(0.431f, 0.408f, 0.451f, 1f), // #6E6873

                InteriorWarmFactor = 0.03f,
                CourtyardLanternFactor = 0.00f,
                NightFactor = 0.00f,

                PostFx = new DioramaPostFxParams
                {
                    Exposure = 0.93f,
                    TonemapStrength = 0.78f,
                    Saturation = 1.09f,
                    BloomThreshold = 1.62f,
                    BloomSoftKnee = 0.32f,
                    BloomIntensity = 0.06f,
                    BloomTint = new Color(1.00f, 0.95f, 0.86f, 1f),
                    ShadowTintColor = new Color(0.96f, 0.98f, 1.03f, 1f),
                    HighlightTintColor = new Color(1.02f, 1.00f, 0.96f, 1f),
                    SplitToneStrength = 0.09f,
                    VignetteStrength = 0.05f,
                    VignetteColor = new Color(0.34f, 0.32f, 0.30f, 1f)
                }
            };

            TimeKeyframe brightDayEnd = brightDayStart;
            brightDayEnd.Minute = 930f; // 15:30
            brightDayEnd.KeyElevation = 36f;
            brightDayEnd.KeyAzimuth = 205f;
            brightDayEnd.KeyColor = new Color(1.000f, 0.922f, 0.800f, 1f);

            // 5. Golden Dusk (17:45 = 1065m) — HERO V3.5 TGA SIGNATURE SHOT! Raking 19.5° rose-gold/apricot sun (#FFBC8A) vs luminous lavender-periwinkle shadows (#68649A)
            TimeKeyframe goldenDusk = new TimeKeyframe
            {
                Minute = 1065f,
                KeyColor = new Color(1.000f, 0.737f, 0.541f, 1f), // #FFBC8A warm rose-gold/apricot raking dusk key
                KeyIntensity = 1.24f,
                KeyElevation = 19.5f,
                KeyAzimuth = 308f,
                ShadowStrength = 0.66f,

                FillColor = new Color(0.561f, 0.557f, 0.769f, 1f), // #8F8EC4 luminous lavender-periwinkle sky fill
                FillIntensity = 0.34f,
                RimColor = new Color(1.000f, 0.784f, 0.588f, 1f),
                RimIntensity = 0.16f,

                AmbientSky = new Color(0.561f, 0.557f, 0.769f, 1f),     // #8F8EC4
                AmbientEquator = new Color(0.894f, 0.733f, 0.635f, 1f),
                AmbientGround = new Color(0.557f, 0.471f, 0.502f, 1f),

                BackdropTop = new Color(0.780f, 0.729f, 0.820f, 1f),     // #C7BADO soft lavender-rose zenith
                BackdropHorizon = new Color(0.957f, 0.804f, 0.722f, 1f), // #F4CDB8 luminous rose-apricot horizon mist
                BackdropCenter = new Color(0.969f, 0.878f, 0.812f, 1f),
                BackdropShadowTint = new Color(0.45f, 0.44f, 0.68f, 1f),
                BackdropShadowOpacity = 0.48f,
                GlobalShaderShadowTint = new Color(0.408f, 0.392f, 0.604f, 1f), // #68649A luminous lavender-periwinkle shadow planes

                InteriorWarmFactor = 0.82f,
                CourtyardLanternFactor = 0.84f,
                NightFactor = 0.38f,

                PostFx = new DioramaPostFxParams
                {
                    Exposure = 0.95f,
                    TonemapStrength = 0.85f,
                    Saturation = 1.13f,
                    BloomThreshold = 1.18f,
                    BloomSoftKnee = 0.45f,
                    BloomIntensity = 0.34f,
                    BloomTint = new Color(1.000f, 0.792f, 0.478f, 1f),
                    ShadowTintColor = new Color(0.87f, 0.88f, 1.13f, 1f),
                    HighlightTintColor = new Color(1.07f, 0.96f, 0.86f, 1f),
                    SplitToneStrength = 0.24f,
                    VignetteStrength = 0.09f,
                    VignetteColor = new Color(0.22f, 0.18f, 0.28f, 1f)
                }
            };

            // 6. Blue Hour (19:45 = 1185m) — Cobalt velvet city vs glowing 2700K amber CareHome windows
            TimeKeyframe blueHour = new TimeKeyframe
            {
                Minute = 1185f,
                KeyColor = new Color(0.486f, 0.627f, 0.902f, 1f), // #7CA0E6
                KeyIntensity = 0.54f,
                KeyElevation = 34f,
                KeyAzimuth = 206f,
                ShadowStrength = 0.38f,

                FillColor = new Color(0.212f, 0.298f, 0.510f, 1f),
                FillIntensity = 0.28f,
                RimColor = new Color(1.000f, 0.722f, 0.424f, 1f),
                RimIntensity = 0.16f,

                AmbientSky = new Color(0.212f, 0.298f, 0.510f, 1f), // #364C82
                AmbientEquator = new Color(0.325f, 0.376f, 0.588f, 1f),
                AmbientGround = new Color(0.165f, 0.192f, 0.310f, 1f),

                BackdropTop = new Color(0.145f, 0.196f, 0.341f, 1f),
                BackdropHorizon = new Color(0.325f, 0.376f, 0.588f, 1f), // #536096
                BackdropCenter = new Color(0.227f, 0.278f, 0.451f, 1f),
                BackdropShadowTint = new Color(0.42f, 0.45f, 0.64f, 1f),
                BackdropShadowOpacity = 0.45f,
                GlobalShaderShadowTint = new Color(0.204f, 0.243f, 0.420f, 1f), // #343E6B

                InteriorWarmFactor = 0.94f,
                CourtyardLanternFactor = 0.96f,
                NightFactor = 0.84f,

                PostFx = new DioramaPostFxParams
                {
                    Exposure = 1.04f,
                    TonemapStrength = 0.84f,
                    Saturation = 1.13f,
                    BloomThreshold = 0.92f,
                    BloomSoftKnee = 0.48f,
                    BloomIntensity = 0.54f,
                    BloomTint = new Color(1.00f, 0.83f, 0.55f, 1f),
                    ShadowTintColor = new Color(0.86f, 0.92f, 1.12f, 1f),
                    HighlightTintColor = new Color(1.08f, 0.95f, 0.82f, 1f),
                    SplitToneStrength = 0.22f,
                    VignetteStrength = 0.15f,
                    VignetteColor = new Color(0.07f, 0.10f, 0.22f, 1f)
                }
            };

            TimeKeyframe nightLate = night;
            nightLate.Minute = 1275f; // 21:15

            TimeKeyframe nightPreDawn = night;
            nightPreDawn.Minute = 290f; // 04:50

            TimeKeyframe nightEnd = night;
            nightEnd.Minute = 1440f; // 24:00

            return new[]
            {
                night,
                nightPreDawn,
                dawn,
                morning,
                brightDayStart,
                brightDayEnd,
                goldenDusk,
                blueHour,
                nightLate,
                nightEnd
            };
        }

        private static float ResolveFloorY(IReadOnlyList<FloorDisplayInfo> floors, int floorIndex)
        {
            if (floors != null)
            {
                for (int i = 0; i < floors.Count; i++)
                {
                    if (floors[i].FloorIndex == floorIndex)
                    {
                        return floors[i].YOffsetMeters;
                    }
                }
            }

            return Mathf.Max(0, floorIndex) * WardSpatialConstants.FloorHeightMeters;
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
