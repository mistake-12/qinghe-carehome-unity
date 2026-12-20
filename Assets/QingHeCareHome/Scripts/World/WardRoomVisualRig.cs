using System;
using System.Collections.Generic;
using UnityEngine;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Per-room architectural visual rig binding a room's spatial layout to
    /// cutaway-aligned hover picking, warm 2700K bedside night lighting, and emissive
    /// Blender sub-meshes (MemoryCard_Glow*, DoorLamp_Bulb, LampShade/Sconce/Lantern)
    /// through cached instanced properties or renderer property blocks.
    /// </summary>
    public sealed class WardRoomVisualRig : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_Color");

        [NonSerialized] private readonly List<Renderer> _memoryCardRenderers = new List<Renderer>(4);
        [NonSerialized] private readonly List<Renderer> _doorLampRenderers = new List<Renderer>(2);
        [NonSerialized] private readonly List<Renderer> _warmLampRenderers = new List<Renderer>(6);

        internal enum EmissiveKind { None, MemoryCard, DoorLamp, WarmLamp }

        [NonSerialized] private readonly List<WardDioramaAssembler.InstancedPropBatcher.Instance> _memoryInstances = new List<WardDioramaAssembler.InstancedPropBatcher.Instance>();
        [NonSerialized] private readonly List<WardDioramaAssembler.InstancedPropBatcher.Instance> _doorInstances = new List<WardDioramaAssembler.InstancedPropBatcher.Instance>();
        [NonSerialized] private readonly List<WardDioramaAssembler.InstancedPropBatcher.Instance> _warmInstances = new List<WardDioramaAssembler.InstancedPropBatcher.Instance>();

        internal EmissiveKind GetEmissiveKind(Renderer renderer)
        {
            if (_memoryCardRenderers.Contains(renderer)) return EmissiveKind.MemoryCard;
            if (_doorLampRenderers.Contains(renderer)) return EmissiveKind.DoorLamp;
            return _warmLampRenderers.Contains(renderer) ? EmissiveKind.WarmLamp : EmissiveKind.None;
        }

        [NonSerialized] private readonly HashSet<Renderer> _instancedRenderers = new HashSet<Renderer>();

        internal void AddInstancedFixture(Renderer renderer, EmissiveKind kind, WardDioramaAssembler.InstancedPropBatcher.Instance instance)
        {
            _instancedRenderers.Add(renderer);
            switch (kind)
            {
                case EmissiveKind.MemoryCard: _memoryInstances.Add(instance); break;
                case EmissiveKind.DoorLamp: _doorInstances.Add(instance); break;
                case EmissiveKind.WarmLamp: _warmInstances.Add(instance); break;
            }
        }

        [NonSerialized] private MaterialPropertyBlock _memoryPropBlock;
        [NonSerialized] private MaterialPropertyBlock _lampPropBlock;
        [NonSerialized] private MaterialPropertyBlock _warmGlowPropBlock;

        [NonSerialized] private RoomLayoutSpec _layout;
        [NonSerialized] private RoomDynamicState _state;
        [NonSerialized] private BoxCollider _pickCollider;
        [NonSerialized] private Light _bedsideLamp;
        [NonSerialized] private float _pulsePhase;
        [NonSerialized] private float _nightWarmGlow01;
        [NonSerialized] private float _lastAppliedWarmGlow = -1f;

        public string RoomId => _layout != null ? _layout.RoomId : name;
        public int FloorIndex => _layout != null ? _layout.FloorIndex : 0;
        public RoomLayoutSpec Layout => _layout;
        public RoomDynamicState State => _state;
        public Light BedsideLamp => _bedsideLamp;
        public float NightWarmGlow01 => _nightWarmGlow01;
        public IReadOnlyList<Renderer> WarmLampRenderers => _warmLampRenderers;

        private void Awake()
        {
            _memoryPropBlock = new MaterialPropertyBlock();
            _lampPropBlock = new MaterialPropertyBlock();
            _warmGlowPropBlock = new MaterialPropertyBlock();
        }

        private void Update()
        {
            _pulsePhase += Time.deltaTime * 2.6f;
            UpdateEmissiveVisuals();
        }

        public void Configure(
            RoomLayoutSpec layout,
            Transform roomHierarchyRoot = null,
            bool spawnBedsideLight = true,
            float floorYOffset = -1f)
        {
            _layout = layout;
            enabled = NeedsPulseAnimation;
            if (_memoryPropBlock == null) _memoryPropBlock = new MaterialPropertyBlock();
            if (_lampPropBlock == null) _lampPropBlock = new MaterialPropertyBlock();
            if (_warmGlowPropBlock == null) _warmGlowPropBlock = new MaterialPropertyBlock();

            float resolvedFloorY = floorYOffset >= 0f
                ? floorYOffset
                : (layout != null ? layout.FloorIndex * WardSpatialConstants.FloorHeightMeters : 0f);

            EnsurePickCollider(resolvedFloorY);
            DiscoverEmissiveRenderers(roomHierarchyRoot != null ? roomHierarchyRoot : transform);

            if (spawnBedsideLight && layout != null && layout.HasBedsideLamp && _bedsideLamp == null)
            {
                GameObject lampGo = new GameObject($"BedsideLamp_{layout.RoomId}");
                lampGo.transform.SetParent(transform, false);
                // Keep lamp local to room/floor root so architectural cutaway lift carries it cleanly
                Vector3 localAnchor = new Vector3(
                    layout.BedsideLampAnchor.x,
                    Mathf.Max(0.45f, layout.BedsideLampAnchor.y - resolvedFloorY) + 0.32f,
                    layout.BedsideLampAnchor.z);
                lampGo.transform.localPosition = localAnchor;

                _bedsideLamp = lampGo.AddComponent<Light>();
                _bedsideLamp.type = LightType.Point;
                _bedsideLamp.range = 4.8f;
                _bedsideLamp.color = new Color(1.000f, 0.775f, 0.486f, 1f);
                _bedsideLamp.intensity = 0f;
                _bedsideLamp.shadows = LightShadows.None;
                _bedsideLamp.renderMode = LightRenderMode.ForceVertex;
                _bedsideLamp.enabled = false;
            }
        }

        public void RegisterMemoryCardRenderer(Renderer renderer)
        {
            if (renderer == null || _memoryCardRenderers.Contains(renderer))
            {
                return;
            }

            EnableEmissionKeyword(renderer);
            _memoryCardRenderers.Add(renderer);
        }

        public void RegisterDoorLampRenderer(Renderer renderer)
        {
            if (renderer == null || _doorLampRenderers.Contains(renderer))
            {
                return;
            }

            EnableEmissionKeyword(renderer);
            _doorLampRenderers.Add(renderer);
        }

        public void RegisterWarmLampRenderer(Renderer renderer)
        {
            if (renderer == null || _warmLampRenderers.Contains(renderer))
            {
                return;
            }

            EnableEmissionKeyword(renderer);
            _warmLampRenderers.Add(renderer);
        }

        [NonSerialized] private bool _emissivesInitialized;
        private bool NeedsPulseAnimation => _state.MemoryCardLit
            || _state.DoorLight is "critical_bell" or "call_bell" or "proactive_round";

        public void ApplyState(RoomDynamicState dynamicState)
        {
            bool changed = _state.MemoryCardLit != dynamicState.MemoryCardLit || _state.DoorLight != dynamicState.DoorLight;
            _state = dynamicState;
            enabled = NeedsPulseAnimation;
            if (changed || !_emissivesInitialized)
            {
                _emissivesInitialized = true;
                UpdateEmissiveVisuals();
            }
        }

        /// <summary>
        /// Drives warm 2700K HDR glow on room table lamps, wall sconces, and lantern shades
        /// during Golden-Hour Dusk, Blue Hour, and Night so rooms glow like a miniature jewel-box.
        /// </summary>
        public void SetNightWarmGlow(float warmGlow01)
        {
            _nightWarmGlow01 = Mathf.Clamp01(warmGlow01);
            if (Mathf.Abs(_nightWarmGlow01 - _lastAppliedWarmGlow) < 0.001f) return;
            _lastAppliedWarmGlow = _nightWarmGlow01;
            if (_warmLampRenderers.Count == 0)
            {
                return;
            }

            if (_warmGlowPropBlock == null) _warmGlowPropBlock = new MaterialPropertyBlock();

            Color warmHdr = new Color(1.000f, 0.745f, 0.408f, 1f) * (_nightWarmGlow01 * 2.35f);
            foreach (var instance in _warmInstances) instance.SetEmission(null, warmHdr);
            for (int i = 0; i < _warmLampRenderers.Count; i++)
            {
                if (_warmLampRenderers[i] && !_instancedRenderers.Contains(_warmLampRenderers[i]))
                {
                    _warmLampRenderers[i].GetPropertyBlock(_warmGlowPropBlock);
                    _warmGlowPropBlock.SetColor(EmissionColorId, warmHdr);
                    _warmLampRenderers[i].SetPropertyBlock(_warmGlowPropBlock);
                }
            }
        }

        private void EnsurePickCollider(float floorY)
        {
            if (_layout == null)
            {
                return;
            }

            _pickCollider = GetComponent<BoxCollider>();
            if (_pickCollider == null)
            {
                _pickCollider = gameObject.AddComponent<BoxCollider>();
            }

            // Local center relative to parent floor transform (floor transform sits at y = floorY)
            Vector3 localCenter = new Vector3(
                (_layout.Bounds.XMin + _layout.Bounds.XMax) * 0.5f,
                0.06f,
                (_layout.Bounds.ZMin + _layout.Bounds.ZMax) * 0.5f);

            _pickCollider.center = localCenter;
            _pickCollider.size = new Vector3(
                Mathf.Max(0.5f, _layout.Bounds.Width - 0.16f),
                0.12f,
                Mathf.Max(0.5f, _layout.Bounds.Depth - 0.16f));
            _pickCollider.isTrigger = true;
        }

        private void DiscoverEmissiveRenderers(Transform searchRoot)
        {
            _emissivesInitialized = false;
            _lastAppliedWarmGlow = -1f;
            _memoryCardRenderers.Clear();
            _doorLampRenderers.Clear();
            _warmLampRenderers.Clear();

            Renderer[] renderers = searchRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                string objName = r.gameObject.name;

                if (objName.IndexOf("MemoryCard_Glow", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    RegisterMemoryCardRenderer(r);
                }
                else if (objName.IndexOf("DoorLamp_Bulb", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    RegisterDoorLampRenderer(r);
                }
                else if (objName.IndexOf("LampShade", StringComparison.OrdinalIgnoreCase) >= 0
                         || objName.IndexOf("Lamp_Glow", StringComparison.OrdinalIgnoreCase) >= 0
                         || objName.IndexOf("Sconce", StringComparison.OrdinalIgnoreCase) >= 0
                         || objName.IndexOf("Lantern", StringComparison.OrdinalIgnoreCase) >= 0
                         || objName.IndexOf("TableLamp", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    RegisterWarmLampRenderer(r);
                }
            }
        }

        private void UpdateEmissiveVisuals()
        {
            float breath = 0.5f + 0.5f * Mathf.Sin(_pulsePhase);

            // 1. Bedside Memory Card Stand warm Terracotta-Gold glow
            if (_memoryCardRenderers.Count > 0)
            {
                Color baseTint = _state.MemoryCardLit
                    ? new Color(1.0f, 0.91f, 0.78f, 1f)
                    : new Color(0.92f, 0.89f, 0.84f, 1f);
                Color emission = _state.MemoryCardLit
                    ? WardSpatialConstants.TerracottaAccent * Mathf.Lerp(1.25f, 2.15f, breath)
                    : Color.black;

                foreach (var instance in _memoryInstances) instance.SetEmission(baseTint, emission);
                for (int i = 0; i < _memoryCardRenderers.Count; i++)
                {
                    if (_memoryCardRenderers[i] && !_instancedRenderers.Contains(_memoryCardRenderers[i]))
                    {
                        _memoryCardRenderers[i].GetPropertyBlock(_memoryPropBlock);
                        _memoryPropBlock.SetColor(BaseColorId, baseTint);
                        _memoryPropBlock.SetColor(EmissionColorId, emission);
                        _memoryCardRenderers[i].SetPropertyBlock(_memoryPropBlock);
                    }
                }
            }

            // 2. Corridor-side Door Status Indicator Lamp
            if (_doorLampRenderers.Count > 0)
            {
                ResolveDoorLampEmission(_state.DoorLight, breath, out Color lampBase, out Color lampEmission);
                foreach (var instance in _doorInstances) instance.SetEmission(lampBase, lampEmission);
                for (int i = 0; i < _doorLampRenderers.Count; i++)
                {
                    if (_doorLampRenderers[i] && !_instancedRenderers.Contains(_doorLampRenderers[i]))
                    {
                        _doorLampRenderers[i].GetPropertyBlock(_lampPropBlock);
                        _lampPropBlock.SetColor(BaseColorId, lampBase);
                        _lampPropBlock.SetColor(EmissionColorId, lampEmission);
                        _doorLampRenderers[i].SetPropertyBlock(_lampPropBlock);
                    }
                }
            }
        }

        private static void ResolveDoorLampEmission(
            string doorLight,
            float breath,
            out Color baseColor,
            out Color emissionColor)
        {
            switch (doorLight)
            {
                case "critical_bell":
                    baseColor = WardSpatialConstants.TerracottaAccent;
                    emissionColor = WardSpatialConstants.TerracottaAccent * Mathf.Lerp(1.3f, 2.9f, breath);
                    break;
                case "call_bell":
                    baseColor = new Color(0.95f, 0.65f, 0.34f, 1f);
                    emissionColor = baseColor * Mathf.Lerp(1.0f, 2.15f, breath);
                    break;
                case "proactive_round":
                    baseColor = WardSpatialConstants.SageAccent;
                    emissionColor = WardSpatialConstants.SageAccent * Mathf.Lerp(0.85f, 1.65f, breath);
                    break;
                case "care_in_progress":
                    baseColor = WardSpatialConstants.WarmAmberLamp;
                    emissionColor = WardSpatialConstants.WarmAmberLamp * 0.90f;
                    break;
                default:
                    baseColor = new Color(0.85f, 0.83f, 0.79f, 1f);
                    emissionColor = Color.black;
                    break;
            }
        }

        private static void EnableEmissionKeyword(Renderer r)
        {
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null && mats[i].HasProperty(EmissionColorId))
                {
                    mats[i].EnableKeyword("_EMISSION");
                }
            }
        }
    }
}
