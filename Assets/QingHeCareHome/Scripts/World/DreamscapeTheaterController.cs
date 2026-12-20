using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using UnityEngine;

namespace QingHeCareHome.World
{
    [DisallowMultipleComponent]
    public sealed class DreamscapeTheaterController : MonoBehaviour
    {
        [NonSerialized] private ICareHomeRuntimeService runtime;
        private sealed class Ribbon
        {
            public DreamRibbonNodeDto Node;
            public MeshRenderer Surface;
            public MeshCollider Hit;
            public Mesh Mesh;
            public int Floor;
            public Vector3 Base;
            public bool IsRipple;
            public bool IsLiveMemory;
        }

        [NonSerialized] private readonly List<Ribbon> ribbons = new List<Ribbon>();
        [NonSerialized] private MaterialPropertyBlock block;
        [NonSerialized] private WardDioramaAssembler assembler;
        [NonSerialized] private DioramaLightingController lightingRig;
        [NonSerialized] private WeatherAtmosphereController weather;
        [NonSerialized] private DioramaInteractionEffects effects;
        [NonSerialized] private DioramaCameraController cameraRig;
        [NonSerialized] private Camera rayCamera;
        [NonSerialized] private WardAssetLibrary assets;
        [NonSerialized] private float nextPeerLookup;
        [NonSerialized] private float nextBindLookup;
        [NonSerialized] private ExperienceMode mode;
        [NonSerialized] private bool cinematic, dirty, lastNight, autoOwned;
        [NonSerialized] private float blend;
        [NonSerialized] private string selected;
        [NonSerialized] private Material ink;
        [field: NonSerialized] public bool IsActive { get; private set; }

        [field: NonSerialized] public bool AutoTriggerAtNight { get; set; }

        [field: NonSerialized] public event Action<bool> OnDreamscapeChanged;
        [field: NonSerialized] public event Action<DreamRibbonNodeDto> OnRibbonClicked;
        private void Awake() => block = new MaterialPropertyBlock();
        private void Start() { ResolvePeers(true); Bind(); }
        private void OnEnable() { ResolvePeers(true); Bind(); }
        private void Bind()
        {
            if (runtime != null)
                return;
            if (Time.unscaledTime < nextBindLookup) return;
            nextBindLookup = Time.unscaledTime + 2f;
            runtime = WorldRuntimeLookup.Resolve();
            if (runtime == null)
                return;
            runtime.Events.FrameUpdated += HandleFrame;
            runtime.Events.ExperienceModeChanged += HandleMode;
            runtime.Events.TimelineSeek += SeekChanged;
            runtime.Events.ArmChanged += ArmChanged;
            runtime.Events.DreamUpdated += DreamChanged;
            runtime.Events.CohortUpdated += CohortChanged;
        }

        private void SeekChanged(int _) => dirty = true;
        private void ArmChanged(string _) => dirty = true;
        private void DreamChanged(AgentDreamBundleDto _) => dirty = true;
        private void CohortChanged(CohortManifestDto _) => dirty = true;
        private void OnDisable()
        {
            SetDreamscapeActive(false);
            cinematic = false;
            ApplyBlend(0);
            Clear();
            if (runtime == null)
                return;
            runtime.Events.FrameUpdated -= HandleFrame;
            runtime.Events.ExperienceModeChanged -= HandleMode;
            runtime.Events.TimelineSeek -= SeekChanged;
            runtime.Events.ArmChanged -= ArmChanged;
            runtime.Events.DreamUpdated -= DreamChanged;
            runtime.Events.CohortUpdated -= CohortChanged;
            runtime = null;
            nextBindLookup = 0f;
            lastNight = false;
        }

        private void OnDestroy()
        {
            if (ink)
                Destroy(ink);
        }

        private void HandleFrame(SimulationFrameDto frame)
        {
            if (frame == null || !AutoTriggerAtNight)
            {
                lastNight = false;
                return;
            }

            bool night = frame.minute_of_day >= 1380 || frame.minute_of_day < 300;
            if (night && !lastNight && mode == ExperienceMode.Diorama)
            {
                SetDreamscapeActive(true);
                autoOwned = true;
            }

            if (!night && autoOwned)
                SetDreamscapeActive(false);
            lastNight = night;
        }

        private void HandleMode(ExperienceMode next)
        {
            mode = next;
            if (next != ExperienceMode.QoderDreamscape && IsActive)
                Change(false, false);
        }

        public void SetDreamscapeActive(bool active) => Change(active, true);
        private void Change(bool active, bool publish)
        {
            if (IsActive == active)
                return;
            Bind();
            IsActive = active;
            dirty = true;
            autoOwned = false;
            if (publish)
                runtime?.Events.RaiseExperienceModeChanged(active ? ExperienceMode.QoderDreamscape : ExperienceMode.Diorama);
            OnDreamscapeChanged?.Invoke(active);
        }

        internal void SetCinematicAtmosphere(bool active)
        {
            cinematic = active;
            dirty = true;
        }

        private void ResolvePeers(bool immediate)
        {
            if (!immediate && Time.unscaledTime < nextPeerLookup) return;
            nextPeerLookup = Time.unscaledTime + 2f;
            if (!assembler) assembler = FindObjectOfType<WardDioramaAssembler>();
            if (!lightingRig) lightingRig = FindObjectOfType<DioramaLightingController>();
            if (!weather) weather = FindObjectOfType<WeatherAtmosphereController>();
            if (!effects) effects = FindObjectOfType<DioramaInteractionEffects>();
            if (!assets) assets = FindObjectOfType<WardAssetLibrary>();
            if (!cameraRig) cameraRig = FindObjectOfType<DioramaCameraController>();
            if (cameraRig) rayCamera = cameraRig.ControlledCamera;
            else if (!rayCamera) rayCamera = Camera.main;
        }

        private void LateUpdate()
        {
            if (runtime == null) Bind();
            if (runtime != null)
                HandleFrame(runtime.CurrentFrame);
            bool active = IsActive || cinematic;
            if (!active && blend <= 0)
                return;
            if (!assembler || !lightingRig || !weather || !effects || !rayCamera) ResolvePeers(false);
            if (dirty && active && assembler && runtime != null)
            {
                Build();
                dirty = false;
            }

            float next = Mathf.MoveTowards(blend, active ? 1 : 0, Time.unscaledDeltaTime / 1.2f);
            if (next != blend)
                ApplyBlend(next);
            if (!active && blend == 0)
            {
                Clear();
                return;
            }

            foreach (var ribbon in ribbons)
            {
                var offset = assembler ? assembler.GetFloorCurrentWorldOffset(ribbon.Floor) : Vector3.zero;
                if (ribbon.IsRipple)
                    offset.y += .10f * Mathf.Sin(Time.unscaledTime * .8f + ribbon.Base.x * .2f);
                ribbon.Surface.transform.position = ribbon.Base + offset;
            }
            if (!IsActive || !Input.GetMouseButtonUp(0) || (effects && effects.IsPointerOverUi) || !rayCamera)
                return;
            var ray = rayCamera.ScreenPointToRay(Input.mousePosition);
            float nearest = float.MaxValue;
            string id = null;
            foreach (var ribbon in ribbons)
                if (ribbon.Hit.Raycast(ray, out var hit, nearest))
                {
                    nearest = hit.distance;
                    id = ribbon.Node.agent_id;
                }

            if (id != null)
                SelectRibbon(id);
        }

        private void ApplyBlend(float value)
        {
            bool toggle = (blend > 0) != (value > 0);
            blend = value;
            if (toggle && weather)
                weather.SetDreamscapeAtmosphere(value > 0);
            if (lightingRig)
                lightingRig.SetDreamscapeMode(value > 0, value);
            if (assembler)
                assembler.SetPaperLanternMode(value > 0, value);
            if (ink && ink.HasProperty("_Intensity"))
                ink.SetFloat("_Intensity", 2.65f * value);
        }

        private void Clear()
        {
            foreach (var ribbon in ribbons)
            {
                ribbon.Surface.gameObject.SetActive(false);
                Destroy(ribbon.Surface.gameObject);
                Destroy(ribbon.Mesh);
            }

            ribbons.Clear();
        }

        private void Build()
        {
            Clear();
            var nodes = runtime?.GetDreamscapeNodes();
            if (nodes == null || !assembler)
                return;
            if (!ink)
            {
                var shader = assets ? assets.DreamRibbonShader : Shader.Find("QingHe/DreamRibbon");
                ink = new Material(shader && shader.isSupported ? shader : Shader.Find("Sprites/Default"));
            }

            var dreams = (runtime as Bridge.CareHomeRuntimeService)?.Dreams;
            foreach (var node in nodes)
            {
                if (node == null)
                    continue;
                var profile = Array.Find(runtime.Metadata?.agents_static ?? Array.Empty<AgentStaticDto>(), a => a.agent_id == node.agent_id);
                var roomId = profile?.home_room_id ?? node.room_id;
                if (roomId == null || !assembler.RoomLayouts.TryGetValue(roomId, out var room))
                    continue;
                Vector3 start = room.HasBedsideLamp ? room.BedsideLampAnchor : room.Bounds.CenterOnFloor(0);
                start.y = assembler.GetFloorYOffset(room.FloorIndex) + 1.2f;
                float trust = Mathf.Clamp01((float)node.trust_gain_01);
                bool live = dreams?.HasLiveRoleplayTrace(node.agent_id) == true;
                float launchHeight = live ? 17f : 16f;
                float arcHeight = Mathf.Lerp(16.5f, 24.5f, trust) + (live ? 3.2f : 0f);
                Vector3 launch = new Vector3(start.x, launchHeight, start.z);
                Vector3 destination = assembler.RoomLayouts.TryGetValue("nurse_station", out var station)
                    ? station.Bounds.CenterOnFloor(launchHeight) : new Vector3(0, launchHeight, 9);
                destination.y = launchHeight;
                Vector3 span = destination - launch;
                Vector3 side = Vector3.Cross(Vector3.up, span).normalized;
                BuildStroke(node, room.FloorIndex, start, Stroke.Stem, live,
                    t => Vector3.up * ((launchHeight - start.y) * t), t => .14f);
                BuildStroke(node, room.FloorIndex, launch, Stroke.Trust, live,
                    t => span * t + side * (1.4f * Mathf.Sin(t * 2f * Mathf.PI)) +
                        Vector3.up * ((arcHeight - launchHeight) * Mathf.Sin(t * Mathf.PI)),
                    t => Mathf.Lerp(.26f, .54f, Mathf.Sin(t * Mathf.PI)));
                if (node.loneliness_intensity_01 > .02)
                {
                    float strength = Mathf.Clamp01((float)node.loneliness_intensity_01);
                    for (int ring = 0; ring < 2; ring++)
                    {
                        float radius = 1.05f + strength + ring * .65f;
                        BuildStroke(node, room.FloorIndex, launch + Vector3.up * (.25f + ring * .12f), Stroke.Ripple, false,
                            t => new Vector3(Mathf.Cos(t * Mathf.PI * 2), 0, Mathf.Sin(t * Mathf.PI * 2)) * radius,
                            t => .11f);
                    }
                }
            }
        }

        private enum Stroke { Trust, Stem, Ripple }

        private void BuildStroke(DreamRibbonNodeDto node, int floor, Vector3 start, Stroke stroke, bool live,
            Func<float, Vector3> point, Func<float, float> width)
        {
            const int segments = 64;
            const int stride = 4;
            var vertices = new Vector3[(segments + 1) * stride];
            var uv = new Vector2[vertices.Length];
            var colors = new Color32[vertices.Length];
            var triangles = new List<int>(segments * 12);
            for (int i = 0; i <= segments; ++i)
            {
                float t = i / (float)segments;
                var center = point(t);
                var tangent = (point(t + .001f) - point(t - .001f)).normalized;
                var normal = Vector3.Cross(tangent, stroke == Stroke.Stem ? Vector3.forward : Vector3.up).normalized;
                if (stroke == Stroke.Trust) normal = Quaternion.AngleAxis(150f * t, tangent) * normal;
                // Two intersecting strips share a centerline. The ink shader renders both faces.
                for (int strip = 0; strip < 2; strip++)
                {
                    var axis = strip == 0 ? normal : Vector3.Cross(tangent, normal);
                    var brush = axis * (.5f * width(t));
                    int k = i * stride + strip * 2;
                    vertices[k] = center - brush;
                    vertices[k + 1] = center + brush;
                    float u = stroke == Stroke.Ripple ? Mathf.Lerp(.2f, .8f, t) : t;
                    uv[k] = new Vector2(u, 0);
                    uv[k + 1] = new Vector2(u, 1);
                    colors[k] = colors[k + 1] = new Color32(255, 255, 255, stroke == Stroke.Stem ? (byte)125 : (byte)255);
                    if (i < segments)
                    {
                        triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + stride);
                        triangles.Add(k + stride); triangles.Add(k + 1); triangles.Add(k + stride + 1);
                    }
                }
            }
            var mesh = new Mesh { name = stroke.ToString(), vertices = vertices, uv = uv,
                colors32 = colors, triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject(mesh.name);
            go.transform.SetParent(transform, false);
            go.transform.position = start;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ink;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Color tint = stroke == Stroke.Ripple ? new Color32(106, 168, 238, 255) :
                live ? (Color)new Color32(255, 177, 91, 255) : (Color)new Color32(247, 201, 106, 255);
            block.Clear();
            block.SetColor("_Color", tint);
            block.SetColor("_SecondaryColor", live ? new Color(1.12f, .54f, .38f, 1f) : Color.Lerp(tint, Color.white, .45f));
            block.SetFloat("_HighlightPulse", live ? 2.2f : selected == node.agent_id ? 1.8f : 0f);
            renderer.SetPropertyBlock(block);
            var hit = go.AddComponent<MeshCollider>();
            hit.sharedMesh = mesh;
            ribbons.Add(new Ribbon{Node = node, Surface = renderer, Hit = hit, Mesh = mesh, Floor = floor, Base = start, IsRipple = stroke == Stroke.Ripple, IsLiveMemory = live});
        }

        public void SelectRibbon(string agentId)
        {
            if (!IsActive || string.IsNullOrEmpty(agentId))
                return;
            var nodes = runtime?.GetDreamscapeNodes();
            if (nodes == null)
                return;
            foreach (var node in nodes)
            {
                if (node.agent_id != agentId)
                    continue;
                selected = agentId;
                foreach (var ribbon in ribbons)
                {
                    ribbon.Surface.GetPropertyBlock(block);
                    block.SetFloat("_HighlightPulse", ribbon.IsLiveMemory ? 2.2f : ribbon.Node.agent_id == agentId ? 1.8f : 0f);
                    ribbon.Surface.SetPropertyBlock(block);
                }

                runtime.Events.RaiseDreamRibbonSelected(node);
                OnRibbonClicked?.Invoke(node);
                break;
            }
        }
    }
}
