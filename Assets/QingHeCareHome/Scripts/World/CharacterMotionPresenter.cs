using System;
using System.Collections.Generic;
using Unity.Collections;
using QingHeCareHome.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;

namespace QingHeCareHome.World
{
    public sealed class CharacterMotionPresenter : MonoBehaviour
    {
        [SerializeField] private Transform _visualRoot;
        [SerializeField] private float _headAnchorHeight = 1.62f;
        private const float WalkSpeed = 1.25f;
        [NonSerialized] private WorldBridgeBinder binder;
        [NonSerialized] private WardDioramaAssembler assembler;
        [NonSerialized] private FloorRouteGraph graph;
        [NonSerialized] private FurnitureSlotRegistry slots;
        [NonSerialized] private TwinElevatorController lifts;
        [NonSerialized] private WardJourney journey;
        private AgentVisualState state;
        [NonSerialized] private FurnitureAnchorDto anchor;
        private Vector2 occupiedAt;
        private bool occupied, initialized, reached;
        private Vector2 requested;
        private int requestedFloor;
        private float clock;
        [NonSerialized] private PlayableGraph animationGraph;
        [NonSerialized] private AnimationMixerPlayable mixer;
        [NonSerialized] private readonly Dictionary<string,int> clips = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly Dictionary<string,Transform> bones = new Dictionary<string,Transform>();
        [NonSerialized] private readonly Dictionary<string,Quaternion> rest = new Dictionary<string,Quaternion>();
        private Vector3 hipsRest;
        [NonSerialized] private Transform _propAid;
        private Vector3 propAidRestPos;
        private Quaternion propAidRestRot;
        [NonSerialized] private Renderer[] wheelchairRenderers;
        [NonSerialized] private string parkingRoom;
        [NonSerialized] private FurnitureAnchorDto wheelchairPark;
        private bool hasParkedProp;
        private float parkingProgress;
        [NonSerialized] private string _archetype;
        private float _aidScale=1f;
        [NonSerialized] private float[] weights, blendStart;
        private float blendTime;
        [NonSerialized]
        private int selected = -1;
        private static readonly string[] Names = { "Idle","Walk","WalkCane","WalkWalker","SitChair","SitSofa",
            "SitWheelchair","LieInBed","BedsideCare","Converse","Agitated" };

        private sealed class CollapsedMeshVariant
        {
            internal Material[] Materials;
            internal Mesh Mesh;
        }

        [NonSerialized] private static readonly Dictionary<Mesh, List<CollapsedMeshVariant>> CollapsedMeshes =
            new Dictionary<Mesh, List<CollapsedMeshVariant>>();
        [NonSerialized] private static readonly Dictionary<Texture, Color> CachedTextureAverageColors =
            new Dictionary<Texture, Color>();
        [NonSerialized] private static Material _collapsedCharacterMaterial;
        [NonSerialized] private static Material[] _collapsedMaterialSlots;
        [NonSerialized] private Renderer[] _bedDuvetRenderers;
        [NonSerialized] private Renderer[] _characterRenderers;
        [NonSerialized] private ShadowCastingMode[] _originalShadowModes;
        [NonSerialized] private bool? _duvetVisible;
        [NonSerialized] private bool _shadowCulled;
        [NonSerialized] private bool _visualCulled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCollapsedMeshes()
        {
            foreach (var variants in CollapsedMeshes.Values)
                foreach (var variant in variants)
                    WardLayoutBuilder.SafeDestroy(variant.Mesh);
            CollapsedMeshes.Clear();
            CachedTextureAverageColors.Clear();
            WardLayoutBuilder.SafeDestroy(_collapsedCharacterMaterial);
            _collapsedCharacterMaterial = null;
            _collapsedMaterialSlots = null;
        }

        private static void CollapseSkinnedMaterials(SkinnedMeshRenderer renderer)
        {
            Mesh source = renderer.sharedMesh;
            if (!source || source.subMeshCount <= 1 || source.blendShapeCount != 0) return;
            Material[] slots = renderer.sharedMaterials;
            if (slots.Length != source.subMeshCount) return;
            foreach (Material slot in slots)
            {
                if (!slot || !slot.shader || slot.shader.name is not
                    ("QingHe/StylizedGouacheLit" or "Standard" or "QingHe/GlassConservatory")) return;
                if (slot.shader.name == "Standard" && slot.GetTag("RenderType", false) != "Opaque") return;
            }

            if (!CollapsedMeshes.TryGetValue(source, out var variants))
            {
                variants = new List<CollapsedMeshVariant>(1);
                CollapsedMeshes.Add(source, variants);
            }
            foreach (CollapsedMeshVariant variant in variants)
            {
                bool match = true;
                for (int i = 0; i < slots.Length; i++) match &= slots[i] == variant.Materials[i];
                if (!match) continue;
                ApplyCollapsedMesh(renderer, variant.Mesh);
                return;
            }

            if (!_collapsedCharacterMaterial)
            {
                Shader shader = Shader.Find("QingHe/StylizedGouacheLit");
                if (!shader || !shader.isSupported) return;
                _collapsedCharacterMaterial = new Material(shader)
                {
                    name = "Character solid vertex materials",
                    color = Color.white
                };
                WardLayoutBuilder.ConfigureInstancing(_collapsedCharacterMaterial);
                _collapsedCharacterMaterial.SetFloat("_UseVertexAlbedo", 1f);
                _collapsedCharacterMaterial.SetFloat("_GrainStrength", 0.052f);
                _collapsedCharacterMaterial.SetFloat("_DreamLanternFactor", 0.25f);
                _collapsedMaterialSlots = new[] { _collapsedCharacterMaterial };
            }

            Mesh mesh = null;
            try
            {
                mesh = BuildCollapsedMesh(renderer, source, slots);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or UnityException)
            {
                // Some imported meshes do not expose skinning data in the current runtime.
            }
            variants.Add(new CollapsedMeshVariant { Materials = slots, Mesh = mesh });
            ApplyCollapsedMesh(renderer, mesh);
        }

        private static void ApplyCollapsedMesh(SkinnedMeshRenderer renderer, Mesh mesh)
        {
            if (!mesh) return;
            Bounds bounds = renderer.localBounds;
            renderer.sharedMesh = mesh;
            renderer.sharedMaterials = _collapsedMaterialSlots;
            renderer.localBounds = bounds;
        }

        private static Mesh BuildCollapsedMesh(SkinnedMeshRenderer renderer, Mesh source, Material[] slots)
        {
#if UNITY_EDITOR
            using var buffer = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(source);
            return BuildCollapsedMesh(renderer, source, slots, buffer[0]);
#else
            Mesh staging = source.isReadable ? null : WardDioramaAssembler.CopyUnreadableMeshFromGpu(source);
            if (!source.isReadable && !staging) return null;
            try
            {
                using var buffer = Mesh.AcquireReadOnlyMeshData(staging ? staging : source);
                return BuildCollapsedMesh(renderer, source, slots, buffer[0]);
            }
            finally
            {
                if (staging) WardLayoutBuilder.SafeDestroy(staging);
            }
#endif
        }

        private static Mesh BuildCollapsedMesh(SkinnedMeshRenderer renderer, Mesh source, Material[] slots,
            Mesh.MeshData data)
        {
            int count = data.vertexCount;
            if (count == 0) return null;
            for (int i = 0; i < slots.Length; i++)
                if (data.GetSubMesh(i).topology != MeshTopology.Triangles) return null;

            NativeArray<byte> boneCounts = default;
            NativeArray<BoneWeight1> weights = default;
            if (source.isReadable)
            {
                try
                {
                    boneCounts = source.GetBonesPerVertex();
                    weights = source.GetAllBoneWeights();
                }
                catch (UnityException)
                {
                    boneCounts = default;
                    weights = default;
                }
            }

            var weightStarts = new int[count];
            int totalWeights = 0;
            BoneWeight[] vertexWeights = null;
            if (boneCounts.Length == count && weights.Length != 0)
            {
                for (int i = 0; i < count; i++)
                {
                    weightStarts[i] = totalWeights;
                    totalWeights += boneCounts[i];
                }
                if (totalWeights != weights.Length) return null;
            }
            else if (!TryDecodeVertexWeights(data, out vertexWeights) && renderer.bones.Length != 0)
            {
                return null;
            }

            using var inputPositions = new NativeArray<Vector3>(count, Allocator.Temp);
            using var inputNormals = new NativeArray<Vector3>(count, Allocator.Temp);
            using var inputTangents = new NativeArray<Vector4>(count, Allocator.Temp);
            using var inputUV = new NativeArray<Vector2>(count, Allocator.Temp);
            using var inputColors = new NativeArray<Color>(count, Allocator.Temp);
            data.GetVertices(inputPositions);
            bool hasNormals = data.HasVertexAttribute(VertexAttribute.Normal);
            bool hasTangents = data.HasVertexAttribute(VertexAttribute.Tangent);
            bool hasColors = data.HasVertexAttribute(VertexAttribute.Color);
            if (hasNormals) data.GetNormals(inputNormals);
            if (hasTangents) data.GetTangents(inputTangents);
            if (hasColors) data.GetColors(inputColors);
            if (data.HasVertexAttribute(VertexAttribute.TexCoord0)) data.GetUVs(0, inputUV);

            var positions = new List<Vector3>(count);
            var normals = new List<Vector3>(count);
            var tangents = new List<Vector4>(count);
            var uv = new List<Vector2>(count);
            var surfaceData = new List<Vector4>(count);
            var colors = new List<Color>(count);
            var triangles = new List<int>();
            var outputCounts = new List<byte>(count);
            var outputWeights = new List<BoneWeight1>(totalWeights);
            var outputVertexWeights = vertexWeights == null ? null : new List<BoneWeight>(count);
            var remap = new int[count];
            for (int sub = 0; sub < slots.Length; sub++)
            {
                Array.Fill(remap, -1);
                var material = slots[sub];
                bool glass = material.shader.name == "QingHe/GlassConservatory";
                Color tint = material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
                if (QualitySettings.activeColorSpace == ColorSpace.Linear) tint = tint.linear;
                bool hasMainTex = material.HasProperty("_MainTex");
                Texture colorMap = hasMainTex ? material.GetTexture("_MainTex") : null;
                if (colorMap && colorMap != Texture2D.whiteTexture) tint *= GetTextureAverageColor(colorMap);
                float smoothness = glass ? 0.90f : material.GetFloat(
                    material.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness");
                float metallic = material.HasProperty("_Metallic") ? material.GetFloat("_Metallic") : 0f;
                float grain = material.HasProperty("_GrainStrength") ? material.GetFloat("_GrainStrength") : 0.052f;
                float dream = material.HasProperty("_DreamLanternFactor") ? material.GetFloat("_DreamLanternFactor") : 0.25f;
                Vector4 surface = new Vector4(smoothness, metallic, grain, dream);
                Vector2 scale = hasMainTex ? material.GetTextureScale("_MainTex") : Vector2.one;
                Vector2 offset = hasMainTex ? material.GetTextureOffset("_MainTex") : Vector2.zero;
                using var indices = new NativeArray<int>(data.GetSubMesh(sub).indexCount, Allocator.Temp);
                data.GetIndices(indices, sub, true);
                for (int i = 0; i < indices.Length; i++)
                {
                    int index = indices[i];
                    int mapped = remap[index];
                    if (mapped < 0)
                    {
                        remap[index] = mapped = positions.Count;
                        positions.Add(inputPositions[index]);
                        normals.Add(hasNormals ? inputNormals[index] : Vector3.up);
                        tangents.Add(hasTangents ? inputTangents[index] : new Vector4(1f, 0f, 0f, 1f));
                        uv.Add(Vector2.Scale(inputUV[index], scale) + offset);
                        surfaceData.Add(surface);
                        Color ao = hasColors ? inputColors[index] : Color.white;
                        colors.Add(new Color(tint.r, tint.g, tint.b,
                            Mathf.Clamp01(ao.r * 0.3333f + ao.g * 0.3334f + ao.b * 0.3333f)));
                        if (outputVertexWeights != null)
                        {
                            outputVertexWeights.Add(vertexWeights[index]);
                        }
                        else if (totalWeights != 0)
                        {
                            byte influenceCount = boneCounts[index];
                            outputCounts.Add(influenceCount);
                            for (int j = 0; j < influenceCount; j++) outputWeights.Add(weights[weightStarts[index] + j]);
                        }
                    }
                    triangles.Add(mapped);
                }
            }
            if (triangles.Count == 0) return null;

            Matrix4x4[] bindposes = source.bindposes;
            if (bindposes.Length == 0)
            {
                Transform[] bones = renderer.bones;
                bindposes = new Matrix4x4[bones.Length];
                Matrix4x4 meshToWorld = renderer.transform.localToWorldMatrix;
                for (int i = 0; i < bones.Length; i++)
                    bindposes[i] = bones[i] ? bones[i].worldToLocalMatrix * meshToWorld : Matrix4x4.identity;
            }
            var mesh = new Mesh
            {
                name = source.name + " (solid vertex materials)",
                indexFormat = positions.Count > 65534 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                bindposes = bindposes
            };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, surfaceData);
            mesh.SetTriangles(triangles, 0, false);
            if (outputVertexWeights != null)
            {
                mesh.boneWeights = outputVertexWeights.ToArray();
            }
            else if (outputCounts.Count != 0 && outputWeights.Count != 0)
            {
                using var newCounts = new NativeArray<byte>(outputCounts.ToArray(), Allocator.Temp);
                using var newWeights = new NativeArray<BoneWeight1>(outputWeights.ToArray(), Allocator.Temp);
                mesh.SetBoneWeights(newCounts, newWeights);
            }
            mesh.bounds = source.bounds;
            return mesh;
        }

        private static Color GetTextureAverageColor(Texture texture)
        {
            if (CachedTextureAverageColors.TryGetValue(texture, out Color average)) return average;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return Color.white;

            RenderTexture previous = RenderTexture.active;
            bool previousSrgbWrite = GL.sRGBWrite;
            var target = RenderTexture.GetTemporary(1, 1, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D pixel = null;
            try
            {
                bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                GL.sRGBWrite = linear;
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                pixel.ReadPixels(new Rect(0f, 0f, 1f, 1f), 0, 0, false);
                average = pixel.GetPixel(0, 0);
                if (linear) average = average.linear;
                CachedTextureAverageColors.Add(texture, average);
                return average;
            }
            finally
            {
                RenderTexture.active = previous;
                GL.sRGBWrite = previousSrgbWrite;
                RenderTexture.ReleaseTemporary(target);
                if (pixel) WardLayoutBuilder.SafeDestroy(pixel);
            }
        }

        private static bool TryDecodeVertexWeights(Mesh.MeshData data, out BoneWeight[] result)
        {
            result = null;
            if (!data.HasVertexAttribute(VertexAttribute.BlendWeight)
                || !data.HasVertexAttribute(VertexAttribute.BlendIndices)) return false;

            int weightStream = data.GetVertexAttributeStream(VertexAttribute.BlendWeight);
            int indexStream = data.GetVertexAttributeStream(VertexAttribute.BlendIndices);
            int weightOffset = data.GetVertexAttributeOffset(VertexAttribute.BlendWeight);
            int indexOffset = data.GetVertexAttributeOffset(VertexAttribute.BlendIndices);
            int weightStride = data.GetVertexBufferStride(weightStream);
            int indexStride = data.GetVertexBufferStride(indexStream);
            int weightCount = data.GetVertexAttributeDimension(VertexAttribute.BlendWeight);
            int indexCount = data.GetVertexAttributeDimension(VertexAttribute.BlendIndices);
            VertexAttributeFormat weightFormat = data.GetVertexAttributeFormat(VertexAttribute.BlendWeight);
            VertexAttributeFormat indexFormat = data.GetVertexAttributeFormat(VertexAttribute.BlendIndices);
            int weightSize = weightFormat switch
            {
                VertexAttributeFormat.Float32 => 4,
                VertexAttributeFormat.Float16 or VertexAttributeFormat.UNorm16 => 2,
                VertexAttributeFormat.UNorm8 => 1,
                _ => 0
            };
            int indexSize = indexFormat switch
            {
                VertexAttributeFormat.UInt32 or VertexAttributeFormat.SInt32 => 4,
                VertexAttributeFormat.UInt16 or VertexAttributeFormat.SInt16 => 2,
                VertexAttributeFormat.UInt8 or VertexAttributeFormat.SInt8 => 1,
                _ => 0
            };
            if (weightSize == 0 || indexSize == 0 || weightCount < 1 || weightCount > 4
                || indexCount < weightCount || indexCount > 4) return false;

            NativeArray<byte> weightBytes = data.GetVertexData<byte>(weightStream);
            NativeArray<byte> indexBytes = data.GetVertexData<byte>(indexStream);
            result = new BoneWeight[data.vertexCount];
            for (int i = 0; i < result.Length; i++)
            {
                int w = i * weightStride + weightOffset;
                int b = i * indexStride + indexOffset;
                float w0 = ReadVertexWeight(weightBytes, w, weightFormat, weightSize);
                float w1 = weightCount > 1 ? ReadVertexWeight(weightBytes, w + weightSize, weightFormat, weightSize) : 0f;
                float w2 = weightCount > 2 ? ReadVertexWeight(weightBytes, w + weightSize * 2, weightFormat, weightSize) : 0f;
                float w3 = weightCount > 3 ? ReadVertexWeight(weightBytes, w + weightSize * 3, weightFormat, weightSize) : 0f;
                float sum = w0 + w1 + w2 + w3;
                float normalize = sum > 0f ? 1f / sum : 1f;
                result[i] = new BoneWeight
                {
                    weight0 = w0 * normalize, weight1 = w1 * normalize,
                    weight2 = w2 * normalize, weight3 = w3 * normalize,
                    boneIndex0 = w0 > 0f ? ReadBoneIndex(indexBytes, b, indexFormat, indexSize) : 0,
                    boneIndex1 = w1 > 0f ? ReadBoneIndex(indexBytes, b + indexSize, indexFormat, indexSize) : 0,
                    boneIndex2 = w2 > 0f ? ReadBoneIndex(indexBytes, b + indexSize * 2, indexFormat, indexSize) : 0,
                    boneIndex3 = w3 > 0f ? ReadBoneIndex(indexBytes, b + indexSize * 3, indexFormat, indexSize) : 0
                };
            }
            return true;
        }

        private static float ReadVertexWeight(NativeArray<byte> bytes, int offset, VertexAttributeFormat format, int size)
        {
            uint bits = ReadVertexBits(bytes, offset, size);
            return format switch
            {
                VertexAttributeFormat.Float32 => BitConverter.Int32BitsToSingle(unchecked((int)bits)),
                VertexAttributeFormat.Float16 => Mathf.HalfToFloat((ushort)bits),
                VertexAttributeFormat.UNorm16 => bits / 65535f,
                _ => bits / 255f
            };
        }

        private static int ReadBoneIndex(NativeArray<byte> bytes, int offset, VertexAttributeFormat format, int size)
        {
            uint bits = ReadVertexBits(bytes, offset, size);
            return format switch
            {
                VertexAttributeFormat.SInt8 => unchecked((sbyte)bits),
                VertexAttributeFormat.SInt16 => unchecked((short)bits),
                _ => unchecked((int)bits)
            };
        }

        private static uint ReadVertexBits(NativeArray<byte> bytes, int offset, int size)
        {
            uint value = bytes[offset];
            if (size >= 2) value |= (uint)bytes[offset + 1] << 8;
            if (size == 4) value |= (uint)bytes[offset + 2] << 16 | (uint)bytes[offset + 3] << 24;
            return value;
        }

        internal void SetIndoorVisualCulled(bool culled)
        {
            if (_visualCulled == culled || _characterRenderers == null) return;
            _visualCulled = culled;
            if (!culled)
            {
                if (animationGraph.IsValid()) animationGraph.Evaluate(0);
                UpdateMobilityAid(0f, true);
            }
            foreach (Renderer renderer in _characterRenderers)
            {
                if (!renderer) continue;
                bool duvetHidden = _duvetVisible != true && Array.IndexOf(_bedDuvetRenderers, renderer) >= 0;
                bool aidHidden = hasParkedProp && parkingProgress >= 1f
                    && Array.IndexOf(wheelchairRenderers, renderer) >= 0;
                renderer.forceRenderingOff = culled || duvetHidden || aidHidden;
            }
        }

        internal void SetIndoorShadowCulled(bool culled)
        {
            if (_shadowCulled == culled || _characterRenderers == null) return;
            _shadowCulled = culled;
            for (int i = 0; i < _characterRenderers.Length; i++)
                if (_characterRenderers[i])
                    _characterRenderers[i].shadowCastingMode = culled ? ShadowCastingMode.Off : _originalShadowModes[i];
        }

        private void SetDuvetVisible(bool visible)
        {
            if (_duvetVisible == visible || _bedDuvetRenderers == null) return;
            _duvetVisible = visible;
            foreach (Renderer duvet in _bedDuvetRenderers)
                if (duvet) duvet.forceRenderingOff = _visualCulled || !visible;
        }

        public string AgentId { get; private set; }
        public string Role { get; private set; }
        public string CurrentPose => state.Pose;
        public Vector3 OverheadAnchor => transform.position + Vector3.up*_headAnchorHeight;
        public int VisualFloorIndex => journey?.Floor ?? state.FloorIndex;
        public string CurrentRoomId => journey?.Room ?? state.RoomId;
        public string ActiveClipName { get; private set; } = "Idle";
        internal bool HasElevatorTicket => journey?.Ticket != null;
        public bool IsRidingElevator => journey?.InCab == true;
        public bool IsInTransit => journey?.InTransit == true;
        public bool IsTransferringAtSofa => journey?.TransferringAtSofa == true;
        public float LastFrameHorizontalStepMeters { get; private set; }
        public int TotalTeleportCount { get; private set; }
        public float MaxObservedHorizontalSpeedMps { get; private set; }
        public Vector3 LogicalPosition { get; private set; }
        private Vector2 XZ => new Vector2(LogicalPosition.x,LogicalPosition.z);

        internal void RefreshVisualPosition()
        {
            if (!initialized) return;
            var p = LogicalPosition;
            transform.position = assembler == null ? p : IsRidingElevator
                ? assembler.MapLogicalElevatorPosToVisual(p.y,new Vector3(p.x,0f,p.z))
                : p + assembler.GetFloorCurrentWorldOffset(VisualFloorIndex);
        }

        private void LateUpdate()
        {
            if (binder == null) RefreshVisualPosition();
        }

        public void Initialize(string agentId,string role,Transform visualRoot=null)
        {
            AgentId=agentId; Role=role;
            _visualRoot=visualRoot != null ? visualRoot : (transform.childCount>0 ? transform.GetChild(0) : transform);
            if (!TryGetComponent<CapsuleCollider>(out var collider))
            {
                collider=gameObject.AddComponent<CapsuleCollider>();
                collider.center=new Vector3(0,.72f,0); collider.radius=.36f; collider.height=1.48f; collider.isTrigger=true;
            }
            _characterRenderers = _visualRoot.GetComponentsInChildren<Renderer>(true);
            _originalShadowModes = new ShadowCastingMode[_characterRenderers.Length];
            var duvets = new List<Renderer>();
            var wheelchair = new List<Renderer>();
            for (int i = 0; i < _characterRenderers.Length; i++)
            {
                Renderer renderer = _characterRenderers[i];
                _originalShadowModes[i] = renderer.shadowCastingMode;
                if (renderer.name.IndexOf("BedDuvet", StringComparison.OrdinalIgnoreCase) >= 0)
                    duvets.Add(renderer);
                if (Application.isPlaying && renderer is SkinnedMeshRenderer skinned)
                    CollapseSkinnedMaterials(skinned);
            }
            _bedDuvetRenderers = duvets.ToArray();
            SetDuvetVisible(false);

            foreach (var bone in _visualRoot.GetComponentsInChildren<Transform>(true))
            {
                bones[bone.name]=bone;
                if (string.Equals(bone.name,"Prop_Aid",StringComparison.OrdinalIgnoreCase))
                {
                    _propAid = bone;
                    propAidRestPos = bone.localPosition;
                    propAidRestRot = bone.localRotation;
                    foreach (Renderer renderer in _characterRenderers)
                    {
                        if (renderer.transform.IsChildOf(bone) || renderer.name.EndsWith("_Prop_Wheelchair", StringComparison.OrdinalIgnoreCase))
                            wheelchair.Add(renderer);
                    }
                }
                rest[bone.name]=bone.localRotation;
                if (bone.name=="Hips") hipsRest=bone.localPosition;
            }
            wheelchairRenderers = wheelchair.ToArray();
        }

        public void BindSpatialContext(RoomManifestDto manifest,WardDioramaAssembler assembler)
        {
            this.assembler=assembler;
            WorldBridgeBinder.Owners.TryGetValue(assembler,out binder);
            graph=(binder != null ? binder.FloorRouteGraph : null) ?? new FloorRouteGraph(manifest);
            slots=(binder != null ? binder.FurnitureSlotRegistry : null) ?? new FurnitureSlotRegistry(manifest);
            lifts=(binder != null ? binder.TwinElevatorController : null) ?? new TwinElevatorController(manifest);
            journey=new WardJourney(graph,lifts,assembler.GetFloorYOffset);
        }

        public void BindAnimationClips(AnimationClip[] animations)
        {
            if (animationGraph.IsValid()) animationGraph.Destroy();
            clips.Clear(); selected=-1;
            if (animations==null || _visualRoot==null) return;
            var bound=new List<AnimationClip>();
            foreach (var clip in animations)
            {
                if (clip==null) continue;
                string name=clip.name.Substring(clip.name.LastIndexOf('|')+1);
                if (Array.IndexOf(Names,name)<0 || clips.ContainsKey(name)) continue;
                clips[name]=bound.Count; bound.Add(clip);
            }
            if (bound.Count==0) return;
            if (!_visualRoot.TryGetComponent<Animator>(out var animator))
                animator=_visualRoot.gameObject.AddComponent<Animator>();
            animator.applyRootMotion=false;
            animationGraph=PlayableGraph.Create("Ward character "+AgentId);
            animationGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output=AnimationPlayableOutput.Create(animationGraph,"Pose",animator);
            mixer=AnimationMixerPlayable.Create(animationGraph,bound.Count);
            weights=new float[bound.Count]; blendStart=new float[bound.Count];
            for (int i=0;i<bound.Count;i++)
            {
                var playable=AnimationClipPlayable.Create(animationGraph,bound[i]);
                animationGraph.Connect(playable,0,mixer,i);
            }
            output.SetSourcePlayable(mixer);
            animationGraph.Play();
        }

        internal void ClearJourney()
        {
            if (initialized) journey?.Reset(VisualFloorIndex,CurrentRoomId,XZ);
            initialized=false; occupied=false;
        }

        public void ApplyState(AgentVisualState next,bool snapImmediately=false)
        {
            state=next;
            _archetype=next.Archetype;
            AgentId=next.AgentId; Role=next.Role;
            AgentStateDto dto=null;
            if (binder != null) binder.Samples.TryGetValue(AgentId,out dto);
            bool snap=snapImmediately || !initialized;
            bool useGoal=dto?.destination_pos!=null && (!snap || dto.slot_id!=null && dto.elevator_phase==null);
            int floor=useGoal ? dto.destination_floor_index ?? next.FloorIndex : next.FloorIndex;
            string room=useGoal ? dto.destination_room_id : next.RoomId;
            Vector2 point=useGoal ? FloorRouteGraph.XZ(dto.destination_pos) : next.WorldPosXZ;
            string slot=useGoal ? dto.destination_slot_id : dto?.slot_id;
            TwinElevatorController.Cab shaft = null;
            if (dto?.elevator_shaft is int shaftIndex && lifts != null)
            {
                for (int i = 0; i < lifts.Cabs.Count; i++)
                {
                    var cab = lifts.Cabs[i];
                    if (cab.Spec.shaft_index != shaftIndex) continue;
                    shaft = cab;
                    break;
                }
            }
            bool dockSample = !useGoal && shaft!=null && dto.elevator_phase!=null;
            bool restorePassenger = snap && dockSample && (dto.elevator_phase=="travel" || dto.elevator_phase=="Riding");
            // Waiting includes the walk to the lift. A seek restores the recorded
            // walkable point instead of stacking the whole queue at the door.
            bool waitingOnSeek = snap && (dto?.elevator_phase is "Waiting" or "wait");
            if (dockSample && !restorePassenger && !waitingOnSeek)
            {
                // A position in a moving shaft is not a walkable corridor goal.
                // Approach the recorded landing, then let the shared cab own boarding.
                if (dto.elevator_phase=="travel" && !snap) floor=VisualFloorIndex;
                room=FloorRouteGraph.OnFloor(floor,"elevator_lobby");
                point=FloorRouteGraph.XZ(shaft.Spec.lobby_wait_pos);
            }
            string posture=next.Pose switch
            {
                "lying" or "lie_bed"=>"lie_bed","sit" or "sit_chair"=>"sit_chair","sit_sofa"=>"sit_sofa",
                "wheelchair_sit" or "sit_wheelchair"=>"sit_wheelchair","bedside_care"=>"bedside_care",
                "idle" when next.Role!="resident"=>"stand_idle", _=>null
            };
            if (graph?.IsV2==true)
            {
                point=graph.ResolveStandingPoint(room,point);
                anchor=slots.Resolve(AgentId,floor,room,slot,dockSample ? null : dto?.posture_type ?? posture,point);
                if (snap && !restorePassenger && anchor==null)
                    anchor=slots.ReserveArrival(AgentId,floor,room,point,next.FacingDeg,graph);
                if (anchor!=null) point=FloorRouteGraph.XZ(anchor.pos);
                else if (posture!=null && !snap && slot!=null) return;
            }
            requested=point; requestedFloor=floor;
            if (snap)
            {
                journey?.Reset(floor,room,point);
                float y=assembler!=null ? assembler.GetFloorYOffset(floor) : floor*3.2f;
                if (restorePassenger && journey!=null)
                {
                    float sampleY=(float)(dto.world_y_m ?? y);
                    if (journey.RestoreCab(shaft.Spec.shaft_index,sampleY)) y=sampleY;
                    else
                    {
                        point=FloorRouteGraph.XZ(shaft.Spec.lobby_wait_pos);
                        anchor=slots.ReserveArrival(AgentId,floor,room,point,next.FacingDeg,graph);
                        if (anchor!=null) point=FloorRouteGraph.XZ(anchor.pos);
                        journey.Reset(floor,room,point);
                    }
                }
                if (journey!=null) point=journey.Position;
                LogicalPosition=new Vector3(point.x,y,point.y);
                transform.rotation=Quaternion.Euler(0,Yaw,0);
                initialized=true; RefreshVisualPosition(); reached=true; LastFrameHorizontalStepMeters=0;
                MarkArrival();
                Animate(0,0,true);
            }
            else if (journey!=null)
            {
                if (journey.Position.Equals(point) && journey.Floor==floor && !journey.InTransit)
                {
                    reached=Quaternion.Angle(transform.rotation,Quaternion.Euler(0,Yaw,0))<.1f;
                    if (reached) MarkArrival();
                }
                else reached=journey.Go(floor,room,point,dto?.elevator_shaft) && !journey.InTransit;
            }
        }

        private float Yaw => anchor!=null ? (float)anchor.facing_deg : state.FacingDeg;

        private void MarkArrival()
        {
            slots?.Arrive(AgentId);
            occupied=anchor!=null; occupiedAt=XZ;
        }

        private void Update()
        {
            if (binder!=null) return;
            lifts?.Advance(Time.deltaTime);
            Advance(Time.deltaTime,1);
        }

        internal void Advance(float dt,float speed)
        {
            if (!initialized || journey==null) return;
            float seconds=dt*speed;
            var before=XZ;
            float budget=Math.Min(WalkSpeed*seconds,.30f);
            journey.Advance(budget);
            var p=journey.Position;
            LogicalPosition=new Vector3(p.x,journey.Y,p.y);
            RefreshVisualPosition();
            LastFrameHorizontalStepMeters=Vector2.Distance(before,p);
            if (dt>0) MaxObservedHorizontalSpeedMps=Math.Max(MaxObservedHorizontalSpeedMps,LastFrameHorizontalStepMeters/dt);
            if (LastFrameHorizontalStepMeters>budget+.001f) TotalTeleportCount++;
            if (occupied && Vector2.Distance(occupiedAt,p)>.35f) { slots.Vacate(AgentId); occupied=false; }
            float yaw=LastFrameHorizontalStepMeters>.00001f ? Mathf.Atan2(p.x-before.x,p.y-before.y)*Mathf.Rad2Deg : Yaw;
            transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.Euler(0,yaw,0),360*seconds);
            if (!IsInTransit && !reached && p.Equals(requested) && requestedFloor==VisualFloorIndex &&
                Quaternion.Angle(transform.rotation,Quaternion.Euler(0,Yaw,0))<.1f)
            {
                transform.rotation=Quaternion.Euler(0,Yaw,0);
                reached=true;
                MarkArrival();
            }
            Animate(seconds,seconds>0 ? LastFrameHorizontalStepMeters/seconds : 0,false);
        }

        private string SelectClip(float velocity)
        {
            if (reached && ((anchor?.posture_type ?? state.Pose) is "lie_bed" or "lying" ||
                anchor==null && state.Archetype==Archetype.res_high_dep_bed)) return "LieInBed";
            if (state.Archetype==Archetype.res_dementia_wheelchair) return "SitWheelchair";
            if (journey?.TransferringAtSofa==true || (anchor?.posture_type=="sit_sofa" &&
                journey?.InTransit==false && XZ==FloorRouteGraph.XZ(anchor.pos))) return "SitSofa";
            if (velocity>.001f)
                return state.Archetype==Archetype.res_mci_walker ? "WalkWalker" :
                    state.Archetype==Archetype.res_intact_cane ? "WalkCane" : "Walk";
            if (!reached) return "Idle";
            if (state.Pose=="conversation" && anchor?.posture_type=="bedside_care") return "Converse";
            if (state.Pose=="agitated") return "Agitated";
            return (anchor?.posture_type ?? state.Pose) switch
            {
                "sit_sofa"=>"SitSofa","sit" or "sit_chair"=>"SitChair","wheelchair_sit" or "sit_wheelchair"=>"SitWheelchair",
                "bedside_care"=>"BedsideCare","conversation"=>"Converse","agitated"=>"Agitated", _=>"Idle"
            };
        }

        private void Animate(float dt, float velocity, bool snap)
        {
            ActiveClipName=SelectClip(velocity);
            SetDuvetVisible(ActiveClipName == "LieInBed");
            float reference=ActiveClipName switch
            {
                "LieInBed"=>.54f,"SitSofa"=>.43f,"SitWheelchair"=>.48f,
                "SitChair"=>anchor?.slot_id.StartsWith("dining_chair", StringComparison.Ordinal)==true ? .45f : .44f,_=>0
            };
            if (_visualRoot!=transform)
                _visualRoot.localPosition=Vector3.up*(reached && reference>0 && anchor?.surface_height_m>0 ?
                    (float)anchor.surface_height_m-reference : 0);
            if (animationGraph.IsValid() && clips.TryGetValue(ActiveClipName,out int input))
            {
                if (input!=selected || snap)
                {
                    Array.Copy(weights,blendStart,weights.Length);
                    blendTime=selected<0 || snap ? .18f : 0;
                    selected=input;
                }
                blendTime+=dt;
                mixer.GetInput(input).SetSpeed(ActiveClipName.StartsWith("Walk", StringComparison.Ordinal) ? velocity/WalkSpeed : 1);
                for (int i=0;i<weights.Length;i++)
                {
                    weights[i]=Mathf.Lerp(blendStart[i],i==input ? 1 : 0,blendTime/.18f);
                    mixer.SetInputWeight(i,weights[i]);
                    if (weights[i]<=0) continue;

                    var playable=(AnimationClipPlayable)mixer.GetInput(i);
                    double length=playable.GetAnimationClip().length;
                    double time=playable.GetTime()+dt*playable.GetSpeed();
                    playable.SetTime(length>0 ? time%length : 0);
                }
                // Sample both sides of the crossfade at their manually wrapped phases.
                if (!_visualCulled || snap)
                {
                    animationGraph.Evaluate(0);
                    UpdateMobilityAid(dt, snap);
                }
                return;
            }
            clock+=dt;
            if (_visualCulled && !snap) return;
            bool sitting=ActiveClipName.StartsWith("Sit", StringComparison.Ordinal);
            bool lying=ActiveClipName=="LieInBed", care=ActiveClipName=="BedsideCare";
            float stride=ActiveClipName.StartsWith("Walk", StringComparison.Ordinal) ? Mathf.Sin(clock*6)*28 : 0;
            if (bones.TryGetValue("Hips",out var hips))
            {
                Vector3 p=hipsRest;
                if (sitting || lying) p.y=reference+.11f;
                hips.localPosition=p;
            }
            Bend("Hips",lying ? -90 : 0);
            Bend("Spine",care ? 22 : 0); Bend("Chest",care ? 8 : 0);
            Bend("Head",care ? 10 : 0);
            for (int side = 0; side < SideBones.Length; side++)
            {
                string[] names = SideBones[side];
                float swing = side == 0 ? stride : -stride;
                Bend(names[0], sitting ? -90 : swing);
                Bend(names[1], sitting ? 90 : Mathf.Max(0, -swing));
                Bend(names[2], 0);
                Bend(names[3], care ? -42 : -swing * 0.6f);
                Bend(names[4], care || sitting ? -38 : 0);
            }
            UpdateMobilityAid(dt,snap);
        }

        private void UpdateMobilityAid(float dt,bool snap)
        {
            if (!_propAid) return;
            if (_archetype == Archetype.res_dementia_wheelchair)
            {
                UpdateWheelchair(dt, snap);
                return;
            }
            if (!string.Equals(_archetype,Archetype.res_mci_walker,StringComparison.OrdinalIgnoreCase)) return;
            float target=ActiveClipName is "SitChair" or "SitSofa" or "LieInBed" ? .001f : 1f;
            _aidScale=snap ? target : Mathf.MoveTowards(_aidScale,target,dt/.18f);
            _propAid.localScale=Vector3.one*_aidScale;
        }

        private void UpdateWheelchair(float dt, bool snap)
        {
            _propAid.localScale = Vector3.one;
            bool lying = ActiveClipName == "LieInBed";
            if (lying && parkingRoom != CurrentRoomId)
            {
                parkingRoom = CurrentRoomId;
                var rooms = assembler?.CurrentManifest?.rooms;
                wheelchairPark = null;
                if (rooms != null)
                {
                    for (int i = 0; i < rooms.Length; i++)
                    {
                        var room = rooms[i];
                        if (room == null || room.room_id != parkingRoom) continue;
                        if (room.anchors != null)
                        {
                            for (int j = 0; j < room.anchors.Length; j++)
                            {
                                var candidate = room.anchors[j];
                                if (candidate?.slot_id != "wheelchair_park") continue;
                                wheelchairPark = candidate;
                                break;
                            }
                        }
                        break;
                    }
                }
                hasParkedProp = wheelchairPark != null && assembler.RoomRigs.TryGetValue(parkingRoom, out var rig) &&
                    rig.transform.Find(wheelchairPark.slot_id + "_" + wheelchairPark.asset_key) != null;
            }

            parkingProgress = lying ? (snap ? 1f : Mathf.MoveTowards(parkingProgress, 1f, dt / .3f)) : 0f;
            Vector3 position = _propAid.parent.TransformPoint(propAidRestPos);
            Quaternion rotation = _propAid.parent.rotation * propAidRestRot;
            if (lying)
            {
                Vector3 target = position + transform.forward * 1.55f;
                Quaternion facing = rotation;
                if (wheelchairPark?.pos?.Length >= 3)
                {
                    var p = wheelchairPark.pos;
                    target = new Vector3((float)p[0], assembler.GetFloorYOffset(VisualFloorIndex), (float)p[2]) +
                        assembler.GetFloorCurrentWorldOffset(VisualFloorIndex);
                    facing = Quaternion.Euler(0, (float)wheelchairPark.facing_deg, 0) *
                        Quaternion.Inverse(transform.rotation) * rotation;
                }
                float t = Mathf.SmoothStep(0f, 1f, parkingProgress);
                _propAid.SetPositionAndRotation(Vector3.Lerp(position, target, t), Quaternion.Slerp(rotation, facing, t));
            }
            else
            {
                _propAid.localPosition = propAidRestPos;
                _propAid.localRotation = propAidRestRot;
            }
            // The suite already displays a furniture wheelchair at its occupied parking slot.
            foreach (var renderer in wheelchairRenderers)
                renderer.forceRenderingOff = _visualCulled || (hasParkedProp && parkingProgress >= 1f);
        }

        private static readonly string[][] SideBones =
        {
            new[] { "Thigh_L", "Calf_L", "Foot_L", "UpperArm_L", "Forearm_L" },
            new[] { "Thigh_R", "Calf_R", "Foot_R", "UpperArm_R", "Forearm_R" }
        };
        private void Bend(string name,float angle)
        {
            if (bones.TryGetValue(name,out var bone)) bone.localRotation=rest[name]*Quaternion.Euler(angle,0,0);
        }

        private void OnDestroy()
        {
            if (animationGraph.IsValid()) animationGraph.Destroy();
            lifts?.Cancel(journey?.Ticket);
            if (AgentId!=null) slots?.Release(AgentId);
        }
    }
}
