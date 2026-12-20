using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Procedural 3D Built-in RP ground visuals for diorama spatial feedback:
    /// - Crisp Sage hover room outline frame (cutaway floor-aware)
    /// - Breathing concentric selected character ground halo
    /// - Pooled expanding floor ripples for call bells (Terracotta) & micro-rounds (Sage)
    /// </summary>
    public sealed class DioramaGroundVisuals
    {
        private const int MaxRippleCount = 16;
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [System.NonSerialized] private readonly Transform _parent;
        [System.NonSerialized] private readonly List<RippleInstance> _ripples = new List<RippleInstance>(MaxRippleCount);

        [System.NonSerialized] private LineRenderer _hoverOutline;
        [System.NonSerialized] private GameObject _selectionHaloGo;
        [System.NonSerialized] private Texture2D _ringTexture;
        [System.NonSerialized] private Material _unlitAlphaMaterial;
        [System.NonSerialized] private Material _outlineMaterial;

        private sealed class RippleInstance
        {
            public GameObject Root;
            public Renderer Renderer;
            public MaterialPropertyBlock Props;
            public Color BaseColor;
            public float PhaseOffset;
            public float LastAppliedAlpha;
            public bool Active;
        }

        public DioramaGroundVisuals(Transform parent, float outlineWidth)
        {
            _parent = parent;
            CreateProceduralRingMaterial();
            CreateHoverOutline(outlineWidth);
            CreateSelectionHalo();
            CreateRipplePool();
        }

        public void Dispose()
        {
            if (_ringTexture != null) Object.Destroy(_ringTexture);
            if (_unlitAlphaMaterial != null) Object.Destroy(_unlitAlphaMaterial);
            if (_outlineMaterial != null) Object.Destroy(_outlineMaterial);
        }

        public void ShowHoverRoomOutline(RoomBoundsSpec bounds, float y)
        {
            if (_hoverOutline == null)
            {
                return;
            }

            const float inset = 0.14f;
            _hoverOutline.positionCount = 4;
            _hoverOutline.SetPosition(0, new Vector3(bounds.XMin + inset, y, bounds.ZMin + inset));
            _hoverOutline.SetPosition(1, new Vector3(bounds.XMax - inset, y, bounds.ZMin + inset));
            _hoverOutline.SetPosition(2, new Vector3(bounds.XMax - inset, y, bounds.ZMax - inset));
            _hoverOutline.SetPosition(3, new Vector3(bounds.XMin + inset, y, bounds.ZMax - inset));
            _hoverOutline.enabled = true;
        }

        public void HideHoverRoomOutline()
        {
            if (_hoverOutline != null)
            {
                _hoverOutline.enabled = false;
            }
        }

        public void UpdateSelectionHalo(Transform selectedTransform, float animTime)
        {
            if (_selectionHaloGo == null)
            {
                return;
            }

            if (selectedTransform == null || !selectedTransform.gameObject.activeInHierarchy)
            {
                if (_selectionHaloGo.activeSelf) _selectionHaloGo.SetActive(false);
                return;
            }

            if (!_selectionHaloGo.activeSelf) _selectionHaloGo.SetActive(true);
            Vector3 p = selectedTransform.position;
            _selectionHaloGo.transform.position = new Vector3(p.x, p.y + 0.032f, p.z);

            float scale = 1.02f + 0.11f * Mathf.Sin(animTime * 2.8f);
            _selectionHaloGo.transform.localScale = new Vector3(scale, scale, 1f);

        }

        public void ClearRipples()
        {
            for (int i = 0; i < _ripples.Count; i++)
            {
                _ripples[i].Active = false;
                _ripples[i].Root.SetActive(false);
            }
        }

        public bool ActivateRipple(int slotIndex, Vector3 anchor, Color baseColor)
        {
            if (slotIndex < 0 || slotIndex >= _ripples.Count)
            {
                return false;
            }

            RippleInstance r = _ripples[slotIndex];
            r.BaseColor = baseColor;
            r.LastAppliedAlpha = -1f;
            r.PhaseOffset = slotIndex * 0.37f;
            r.Active = true;
            r.Root.transform.position = anchor;
            r.Root.SetActive(true);
            return true;
        }

        public void AnimateRipples(float animTime)
        {
            for (int i = 0; i < _ripples.Count; i++)
            {
                RippleInstance r = _ripples[i];
                if (!r.Active) continue;

                float t = Mathf.Repeat(animTime * 0.72f + r.PhaseOffset, 1f);
                float diameter = Mathf.Lerp(0.45f, 2.25f, t);
                r.Root.transform.localScale = new Vector3(diameter, diameter, 1f);

                Color c = r.BaseColor;
                c.a = (1f - t) * (1f - t) * 0.82f;
                if (Mathf.Abs(r.LastAppliedAlpha - c.a) < 0.0001f) continue;
                r.LastAppliedAlpha = c.a;
                r.Props.SetColor(ColorId, c);
                r.Renderer.SetPropertyBlock(r.Props);
            }
        }

        private void CreateHoverOutline(float width)
        {
            GameObject go = new GameObject("HoverRoomOutline");
            go.transform.SetParent(_parent, false);
            _hoverOutline = go.AddComponent<LineRenderer>();
            _hoverOutline.loop = true;
            _hoverOutline.useWorldSpace = true;
            _hoverOutline.widthMultiplier = Mathf.Clamp(width, 0.04f, 0.14f);
            _hoverOutline.numCornerVertices = 4;
            _hoverOutline.shadowCastingMode = ShadowCastingMode.Off;
            _hoverOutline.receiveShadows = false;

            Shader spriteShader = Shader.Find("Sprites/Default");
            _outlineMaterial = new Material(spriteShader);
            Color sageHighlight = new Color(
                WardSpatialConstants.SageAccent.r,
                WardSpatialConstants.SageAccent.g,
                WardSpatialConstants.SageAccent.b,
                0.86f);
            _outlineMaterial.color = sageHighlight;
            _hoverOutline.sharedMaterial = _outlineMaterial;
            _hoverOutline.startColor = sageHighlight;
            _hoverOutline.endColor = sageHighlight;
            _hoverOutline.enabled = false;
        }

        private void CreateSelectionHalo()
        {
            _selectionHaloGo = CreateGroundRingQuad("SelectedAgentHalo");
            Color color = WardSpatialConstants.SageAccent;
            color.a = 0.80f;
            var props = new MaterialPropertyBlock();
            props.SetColor(ColorId, color);
            _selectionHaloGo.GetComponent<Renderer>().SetPropertyBlock(props);
            _selectionHaloGo.SetActive(false);
        }

        private void CreateRipplePool()
        {
            for (int i = 0; i < MaxRippleCount; i++)
            {
                GameObject quad = CreateGroundRingQuad($"FloorRipple_{i}");
                quad.SetActive(false);
                _ripples.Add(new RippleInstance
                {
                    Root = quad,
                    Renderer = quad.GetComponent<Renderer>(),
                    Props = new MaterialPropertyBlock()
                });
            }
        }

        private GameObject CreateGroundRingQuad(string quadName)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = quadName;
            quad.transform.SetParent(_parent, false);
            quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            Object.Destroy(quad.GetComponent<Collider>());

            Renderer r = quad.GetComponent<Renderer>();
            r.sharedMaterial = _unlitAlphaMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return quad;
        }

        private void CreateProceduralRingMaterial()
        {
            const int size = 128;
            _ringTexture = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            _ringTexture.wrapMode = TextureWrapMode.Clamp;
            _ringTexture.filterMode = FilterMode.Bilinear;

            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    float outerRing = Mathf.Exp(-Mathf.Pow((dist - 0.84f) / 0.055f, 2f));
                    float innerRing = 0.50f * Mathf.Exp(-Mathf.Pow((dist - 0.62f) / 0.048f, 2f));
                    float softFill = dist < 0.80f ? 0.12f * (1f - dist / 0.80f) : 0f;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(outerRing + innerRing + softFill));
                }
            }

            _ringTexture.SetPixels(pixels);
            _ringTexture.Apply(false, false);

            _unlitAlphaMaterial = new Material(Shader.Find("Sprites/Default"))
            {
                mainTexture = _ringTexture,
                enableInstancing = true
            };
        }
    }
}
