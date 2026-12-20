using System;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace QingHeCareHome.World
{
    public readonly struct PlacedLandmarkRecord
    {
        public readonly string LandmarkId;
        public readonly string ArchetypeKey;
        public readonly Vector3 WorldPosition;
        public readonly float HeightMeters;
        public readonly float FootprintRadiusMeters;

        public PlacedLandmarkRecord(
            string landmarkId,
            string archetypeKey,
            Vector3 worldPosition,
            float heightMeters,
            float footprintRadiusMeters)
        {
            LandmarkId = landmarkId;
            ArchetypeKey = archetypeKey;
            WorldPosition = worldPosition;
            HeightMeters = heightMeters;
            FootprintRadiusMeters = footprintRadiusMeters;
        }
    }

    [DisallowMultipleComponent]
    public sealed class InfiniteWhiteCityRenderer : MonoBehaviour
    {
        private static readonly int ColorPropId = Shader.PropertyToID("_Color");
        private static readonly int EmpathyTintPropId = Shader.PropertyToID("_EmpathyTint");
        private static readonly int WindowSeedPropId = Shader.PropertyToID("_WindowSeed");
        private static readonly int BeaconIntensityPropId = Shader.PropertyToID("_BeaconIntensity");
        private static readonly int InstanceMetaPropId = Shader.PropertyToID("_InstanceMeta");
        private static readonly int IsFoliageOrPropId = Shader.PropertyToID("_IsFoliageOrProp");

        private sealed class Batch
        {
            public Mesh Mesh;
            public Matrix4x4[] Transforms;
            public MaterialPropertyBlock Properties;
            public float[] BeaconIntensities;
            public ShadowCastingMode ShadowMode;
            public Bounds VisualBounds;
            public Bounds CullingBounds;
            public bool BeaconDirty;
            public bool HasActiveBeacons;
            public bool IsNonBridgeFoliageOrProp;
            public bool IsFarHorizonRing;
        }

        private readonly struct LandmarkSlotRef
        {
            public readonly int BatchIndex;
            public readonly int SlotIndex;

            public LandmarkSlotRef(int batchIndex, int slotIndex)
            {
                BatchIndex = batchIndex;
                SlotIndex = slotIndex;
            }
        }

        [NonSerialized] private readonly List<Batch> batches = new List<Batch>();
        [NonSerialized] private readonly List<Batch> panoramaBatches = new List<Batch>();
        [NonSerialized] private readonly List<Mesh> owned = new List<Mesh>();
        [NonSerialized] private readonly Dictionary<string, PlacedLandmarkRecord> landmarkRecords =
            new Dictionary<string, PlacedLandmarkRecord>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly Dictionary<string, LandmarkSlotRef> landmarkSlots =
            new Dictionary<string, LandmarkSlotRef>(StringComparer.OrdinalIgnoreCase);
        [NonSerialized] private readonly Dictionary<string, LandmarkSlotRef> panoramaLandmarkSlots =
            new Dictionary<string, LandmarkSlotRef>(StringComparer.OrdinalIgnoreCase);

        [NonSerialized] private Material plaster;
        [NonSerialized] private WardAssetLibrary boundAssets;
        [NonSerialized] private readonly Plane[] _frustumPlanes = new Plane[6];
        [NonSerialized] private Camera _cachedMainCamera;
        [NonSerialized] private int _lastSubmittedDrawCalls;
        [NonSerialized] private int _smallestBatchIndex;
        [NonSerialized] private int _smallestPanoramaBatchIndex;

        public int ActiveDrawCallCount => isActiveAndEnabled && SystemInfo.supportsInstancing
            ? (_lastSubmittedDrawCalls > 0 ? _lastSubmittedDrawCalls : panoramaBatches.Count)
            : 0;
        public int TotalInstanceCount { get; private set; }
        public float MaxCoverageRadiusMeters { get; private set; }
        public bool IsInitialized { get; private set; }
        public WardAssetLibrary BoundAssets => boundAssets;
        public IReadOnlyDictionary<string, PlacedLandmarkRecord> PlacedLandmarks => landmarkRecords;

        private void Start() => Initialize(FindObjectOfType<WardAssetLibrary>());

        public void Initialize(WardAssetLibrary assets)
        {
            if (IsInitialized)
            {
                return;
            }

            boundAssets = assets;
            foreach (Renderer renderer in transform.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.name is "WhiteCity_GroundPlinth" or "WhiteCity_RoadGrid" or "Canal_WaterSurface")
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = true;
                }
            }
            Shader shader = assets ? assets.InfiniteWhiteCityFogShader : Shader.Find("QingHe/InfiniteWhiteCityFog");
            plaster = new Material(shader && shader.isSupported ? shader : Shader.Find("Standard"))
            {
                enableInstancing = true
            };

            if (TryLoadCity(assets))
            {
                CacheSmallestBatchIndex();
                IsInitialized = true;
                return;
            }

            BuildProceduralFallbackDistricts(assets);
            CacheSmallestBatchIndex();
            IsInitialized = true;
        }

        private void CacheSmallestBatchIndex()
        {
            _smallestBatchIndex = 0;
            int minLen = int.MaxValue;
            for (int i = 0; i < batches.Count; i++)
            {
                if (batches[i].IsFarHorizonRing) continue;
                int len = batches[i].Transforms != null ? batches[i].Transforms.Length : int.MaxValue;
                if (len < minLen)
                {
                    minLen = len;
                    _smallestBatchIndex = i;
                }
            }

            _smallestPanoramaBatchIndex = 0;
            int minPanoLen = int.MaxValue;
            for (int i = 0; i < panoramaBatches.Count; i++)
            {
                int len = panoramaBatches[i].Transforms != null ? panoramaBatches[i].Transforms.Length : int.MaxValue;
                if (len < minPanoLen)
                {
                    minPanoLen = len;
                    _smallestPanoramaBatchIndex = i;
                }
            }

            _lastSubmittedDrawCalls = 0;
        }

        public bool TryGetPlacedLandmark(string landmarkId, out PlacedLandmarkRecord record)
        {
            if (!string.IsNullOrEmpty(landmarkId) && landmarkRecords.TryGetValue(landmarkId, out record))
            {
                return true;
            }

            record = default;
            return false;
        }

        public void ClearAllLandmarkBeacons()
        {
            ClearBeaconList(batches);
            ClearBeaconList(panoramaBatches);
        }

        private static void ClearBeaconList(List<Batch> targetList)
        {
            for (int i = 0; i < targetList.Count; i++)
            {
                Batch b = targetList[i];
                if (!b.HasActiveBeacons || b.BeaconIntensities == null)
                {
                    continue;
                }

                Array.Clear(b.BeaconIntensities, 0, b.BeaconIntensities.Length);
                b.HasActiveBeacons = false;
                b.BeaconDirty = true;
            }
        }

        public void SetLandmarkBeaconIntensity(string landmarkId, float intensity)
        {
            if (string.IsNullOrEmpty(landmarkId)) return;
            float clamped = Mathf.Clamp(intensity, 0f, 2.2f);
            SetBeaconOnSlotMap(landmarkId, clamped, landmarkSlots, batches);
            SetBeaconOnSlotMap(landmarkId, clamped, panoramaLandmarkSlots, panoramaBatches);
        }

        private static void SetBeaconOnSlotMap(
            string landmarkId,
            float clamped,
            Dictionary<string, LandmarkSlotRef> slotMap,
            List<Batch> batchList)
        {
            if (!slotMap.TryGetValue(landmarkId, out LandmarkSlotRef slot)) return;
            if (slot.BatchIndex < 0 || slot.BatchIndex >= batchList.Count) return;
            Batch b = batchList[slot.BatchIndex];
            if (b.BeaconIntensities == null || slot.SlotIndex < 0 || slot.SlotIndex >= b.BeaconIntensities.Length) return;

            if (Mathf.Abs(b.BeaconIntensities[slot.SlotIndex] - clamped) > 0.002f)
            {
                b.BeaconIntensities[slot.SlotIndex] = clamped;
                if (clamped > 0.001f)
                {
                    b.HasActiveBeacons = true;
                }
                b.BeaconDirty = true;
            }
        }

        public void CommitLandmarkBeacons()
        {
            CommitBeaconList(batches);
            CommitBeaconList(panoramaBatches);
        }

        private static void CommitBeaconList(List<Batch> targetList)
        {
            for (int i = 0; i < targetList.Count; i++)
            {
                Batch b = targetList[i];
                if (!b.BeaconDirty || b.Properties == null || b.BeaconIntensities == null)
                {
                    continue;
                }

                b.Properties.SetFloatArray(BeaconIntensityPropId, b.BeaconIntensities);
                b.BeaconDirty = false;
            }
        }

        [Serializable]
        private sealed class Layout
        {
            public Placement[] instances = null;
        }

        [Serializable]
        private sealed class Placement
        {
            public string archetype = null;
            public string ring = null;
            public string tint_hex = null;
            public string landmark_id = null;
            public float[] pos_unity = null;
            public float[] scale = null;
            public float rot_y_deg = 0f;
        }

        private sealed class DistrictBatch
        {
            public string Key;
            public Mesh Mesh;
            public float KindCode;
            public float MinRadius = float.MaxValue;
            public readonly List<Matrix4x4> Matrices = new List<Matrix4x4>();
            public readonly List<Vector4> Colors = new List<Vector4>();
            public readonly List<Vector4> EmpathyTints = new List<Vector4>();
            public readonly List<float> WindowSeeds = new List<float>();
            public readonly List<string> LandmarkIds = new List<string>();
        }

        private static float ClassifyArchetypeKind(string key)
        {
            if (key == "modeltree")
            {
                return 1.0f;
            }

            if (key == "archedbridge" || key == "streetlamp" || key == "streetblock" || key == "moderncar")
            {
                return 2.0f;
            }

            return 0.0f;
        }

        private static Vector4 ComputeInstanceEmpathyTint(string key, float kindCode, int hashSeed)
        {
            float roll = Hash01(hashSeed * 37 + 17);
            if (Mathf.Abs(kindCode - 1.0f) < 0.1f)
            {
                // Fluffy ivory street & canal trees blossom into soft Sakura-Rose, Ginkgo-Gold, & Warm Apricot!
                if (roll < 0.44f)
                {
                    return new Vector4(0.905f, 0.479f, 0.552f, 1.00f); // Sakura-Rose Blush
                }
                if (roll < 0.80f)
                {
                    return new Vector4(0.888f, 0.552f, 0.145f, 0.96f); // Ginkgo-Honey Gold
                }
                return new Vector4(0.935f, 0.715f, 0.465f, 0.88f);     // Warm Apricot-Cream
            }

            if (kindCode > 1.5f)
            {
                // Bridges, streetlamps & sidewalk plinths catch a gentle warm travertine wash
                float sens = key == "archedbridge" ? 0.68f : 0.45f;
                return new Vector4(0.945f, 0.815f, 0.650f, sens);
            }

            // Contemporary white-model buildings warm gently toward honey-limestone + cozy amber corner windows
            return Vector4.Lerp(
                new Vector4(0.945f, 0.785f, 0.595f, 0.74f),
                new Vector4(0.930f, 0.735f, 0.540f, 0.84f),
                roll);
        }

        private static float Hash01(int n)
        {
            uint u = (uint)n * 747796405u + 2891336453u;
            uint w = ((u >> (int)((u >> 28) + 4)) ^ u) * 277803737u;
            return ((w >> 22) ^ w) / (float)uint.MaxValue;
        }

        private bool TryLoadCity(WardAssetLibrary assets)
        {
            if (!assets)
            {
                return false;
            }

            TextAsset layout = assets.WhiteCityLayout;
            if (layout && TryBuildLayout(layout.text, assets))
            {
                return true;
            }

            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, "QingHeCareHome", "WhiteCityLayout.json");
                return File.Exists(path) && TryBuildLayout(File.ReadAllText(path), assets);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private bool TryBuildLayout(string text, WardAssetLibrary assets)
        {
            Layout layout;
            try
            {
                layout = JsonUtility.FromJson<Layout>(text);
            }
            catch (ArgumentException)
            {
                return false;
            }

            if (layout?.instances == null || layout.instances.Length == 0)
            {
                return false;
            }

            var groups = new Dictionary<string, DistrictBatch>(StringComparer.OrdinalIgnoreCase);
            var orderedGroups = new List<DistrictBatch>(16);
            var customMeshes = new List<Mesh>();
            bool committed = false;

            try
            {
                float maxRadius = 0f;
                var rings = new HashSet<string>();
                bool isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;

                for (int idx = 0; idx < layout.instances.Length; idx++)
                {
                    Placement placement = layout.instances[idx];
                    if (placement == null
                        || !TryVector(placement.pos_unity, out Vector3 position)
                        || !TryVector(placement.scale, out Vector3 scale)
                        || !Finite(placement.rot_y_deg)
                        || scale.x <= 0f || scale.y <= 0f || scale.z <= 0f)
                    {
                        continue;
                    }

                    string key = WardAssetLibrary.CityKey(placement.archetype);
                    if (key.Length == 0)
                    {
                        continue;
                    }

                    if (!groups.TryGetValue(key, out DistrictBatch group))
                    {
                        Mesh mesh = ResolveCityMesh(assets, key, customMeshes);
                        if (!mesh)
                        {
                            mesh = MakeProceduralFallbackMesh(key);
                            if (!mesh)
                            {
                                return false;
                            }
                            customMeshes.Add(mesh);
                        }

                        group = new DistrictBatch
                        {
                            Key = key,
                            Mesh = mesh,
                            KindCode = ClassifyArchetypeKind(key)
                        };
                        groups.Add(key, group);
                        orderedGroups.Add(group);
                    }

                    Matrix4x4 matrix = Matrix4x4.TRS(position, Quaternion.Euler(0f, placement.rot_y_deg, 0f), scale);
                    Bounds bounds = group.Mesh.bounds;
                    Vector3 center = matrix.MultiplyPoint3x4(bounds.center);
                    Vector3 ex = matrix.MultiplyVector(Vector3.right * bounds.extents.x);
                    Vector3 ez = matrix.MultiplyVector(Vector3.forward * bounds.extents.z);
                    float halfExtentX = Mathf.Abs(ex.x) + Mathf.Abs(ez.x);
                    float halfExtentZ = Mathf.Abs(ex.z) + Mathf.Abs(ez.z);

                    if (ShouldExcludeFromSanctuary(key, group.KindCode, center, halfExtentX, halfExtentZ))
                    {
                        continue;
                    }

                    if (!ColorUtility.TryParseHtmlString(placement.tint_hex ?? string.Empty, out Color tint))
                    {
                        tint = new Color32(246, 243, 236, 255);
                    }

                    float dist = new Vector2(position.x, position.z).magnitude;
                    group.MinRadius = Mathf.Min(group.MinRadius, dist);
                    group.Matrices.Add(matrix);
                    group.Colors.Add(isLinear ? tint.linear : tint);
                    group.EmpathyTints.Add(ComputeInstanceEmpathyTint(key, group.KindCode, idx + 1));
                    group.WindowSeeds.Add(Hash01(idx * 97 + 31));
                    group.LandmarkIds.Add(placement.landmark_id);

                    if (!string.IsNullOrEmpty(placement.landmark_id))
                    {
                        float worldHeight = Mathf.Max(2.2f, bounds.size.y * scale.y);
                        float footprintR = Mathf.Max(4.5f, Mathf.Max(halfExtentX, halfExtentZ));
                        landmarkRecords[placement.landmark_id] = new PlacedLandmarkRecord(
                            placement.landmark_id,
                            key,
                            position,
                            worldHeight,
                            footprintR);
                    }

                    maxRadius = Mathf.Max(maxRadius, dist);
                    if (!string.IsNullOrEmpty(placement.ring))
                    {
                        rings.Add(placement.ring);
                    }
                }

                int draws = 0;
                for (int i = 0; i < orderedGroups.Count; i++)
                {
                    draws += (orderedGroups[i].Matrices.Count + 1022) / 1023;
                }

                if (draws <= 0 || draws > 36 || maxRadius < 950f
                    || !rings.Contains("ring_1") || !rings.Contains("ring_2") || !rings.Contains("ring_3"))
                {
                    landmarkRecords.Clear();
                    return false;
                }

                for (int i = 0; i < orderedGroups.Count; i++)
                {
                    AddDistrictBatches(orderedGroups[i]);
                }

                MaxCoverageRadiusMeters = maxRadius;
                owned.AddRange(customMeshes);
                committed = true;
                return true;
            }
            finally
            {
                if (!committed)
                {
                    landmarkRecords.Clear();
                    landmarkSlots.Clear();
                    panoramaLandmarkSlots.Clear();
                    for (int i = 0; i < customMeshes.Count; i++)
                    {
                        if (customMeshes[i])
                        {
                            Destroy(customMeshes[i]);
                        }
                    }
                }
            }
        }

        private static bool ShouldExcludeFromSanctuary(
            string key,
            float kindCode,
            Vector3 center,
            float halfExtentX,
            float halfExtentZ)
        {
            if (key == "archedbridge")
            {
                // V3.6 sleek flat canal bridges (~30.4m L) span Z = +78.0m across Z in [+68, +88];
                // only exclude QingHe's inner sanctuary park south of Z = +62.0m.
                return Mathf.Abs(center.x) < 92.0f + halfExtentX
                    && center.z > -76.0f - halfExtentZ
                    && center.z < 62.0f;
            }

            if (kindCode >= 0.9f)
            {
                // V3.6 strict 2.8ha Sanctuary Park exclusion [-95.5, +95.5] x [-79.5, +70.0]:
                // ZERO white street trees, lamps, or plinths inside the colored Waterfront Park & Eco-Parking estate!
                return Mathf.Abs(center.x) < 95.5f
                    && center.z > -79.5f
                    && center.z < 70.0f;
            }

            // Architectural buildings stay strictly outside the 184x152m Sanctuary Park [-95.5,+95.5]x[-79.5,+70.0]
            // AND outside the North Modern Urban Canal Z in [+66.5, +90.0].
            bool insideSanctuaryCampus = Mathf.Abs(center.x) < 95.5f + halfExtentX
                && center.z > -79.5f - halfExtentZ
                && center.z < 70.0f + halfExtentZ;
            if (insideSanctuaryCampus)
            {
                return true;
            }

            bool insideCanalChannel = center.z + halfExtentZ > 66.5f && center.z - halfExtentZ < 90.0f;
            return insideCanalChannel;
        }

        private void AddDistrictBatches(DistrictBatch group)
        {
            int total = group.Matrices.Count;
            if (total == 0) return;

            // White street trees (KindCode==1), lamps & street plinths already have baked spherical/crevice AO & analytical shading;
            // only nearby Ring 1 architectural buildings & canal bridges need directional shadow-map casting!
            bool eligibleForShadowMap = group.KindCode < 0.5f || group.Key == "archedbridge";

            var nearIndices = new List<int>(total);
            var midIndices = new List<int>(total);
            var farIndices = new List<int>(total);
            var panoNorthIndices = new List<int>(total);
            var panoSouthIndices = new List<int>(total);
            const float nearRadiusSq = 225f * 225f;
            const float midRadiusSq = 360f * 360f;
            for (int i = 0; i < total; i++)
            {
                Vector4 position = group.Matrices[i].GetColumn(3);
                float rSq = position.x * position.x + position.z * position.z;
                if (eligibleForShadowMap && rSq <= nearRadiusSq)
                {
                    nearIndices.Add(i);
                }
                else
                {
                    if (position.z >= 0f) panoNorthIndices.Add(i);
                    else panoSouthIndices.Add(i);

                    if (rSq <= nearRadiusSq) nearIndices.Add(i);
                    else if (rSq <= midRadiusSq) midIndices.Add(i);
                    else farIndices.Add(i);
                }
            }

            // Track 1: Panorama batches (<= 27 total <= 36 static audit gate) with 1x2 North/South hemisphere frustum culling.
            if (eligibleForShadowMap && nearIndices.Count > 0)
            {
                int[] nearShadowArr = nearIndices.ToArray();
                EmitChunkedBatches(group, nearShadowArr, 0, nearShadowArr.Length, ShadowCastingMode.On, false, panoramaBatches, panoramaLandmarkSlots);
            }
            if (panoNorthIndices.Count > 0)
            {
                int[] northArr = panoNorthIndices.ToArray();
                EmitChunkedBatches(group, northArr, 0, northArr.Length, ShadowCastingMode.Off, false, panoramaBatches, panoramaLandmarkSlots);
            }
            if (panoSouthIndices.Count > 0)
            {
                int[] southArr = panoSouthIndices.ToArray();
                EmitChunkedBatches(group, southArr, 0, southArr.Length, ShadowCastingMode.Off, false, panoramaBatches, panoramaLandmarkSlots);
            }

            // Track 2: 4x4 sector batches across 3 radial rings (R6 proven 237-352 Batches / 3.83-7.34 ms across 02..09).
            if (nearIndices.Count > 0)
            {
                int[] nearArr = nearIndices.ToArray();
                AddDistrictSlice(group, nearArr, 0, nearArr.Length,
                    eligibleForShadowMap ? ShadowCastingMode.On : ShadowCastingMode.Off, false, 240f);
            }
            if (midIndices.Count > 0)
            {
                int[] midArr = midIndices.ToArray();
                AddDistrictSlice(group, midArr, 0, midArr.Length, ShadowCastingMode.Off, false, 380f);
            }
            if (farIndices.Count > 0)
            {
                int[] farArr = farIndices.ToArray();
                AddDistrictSlice(group, farArr, 0, farArr.Length, ShadowCastingMode.Off, true, 1200f);
            }
            TotalInstanceCount += total;
        }

        private void AddDistrictSlice(
            DistrictBatch group,
            int[] indices,
            int start,
            int end,
            ShadowCastingMode shadowMode,
            bool isFarHorizonRing,
            float gridHalfSpan)
        {
            int sliceLen = end - start;
            if (sliceLen <= 0) return;

            if (sliceLen <= 8)
            {
                EmitChunkedBatches(group, indices, start, end, shadowMode, isFarHorizonRing, batches, landmarkSlots);
                return;
            }

            const int GridDim = 4;
            const int SectorCount = GridDim * GridDim;
            float invCell = GridDim / (2f * gridHalfSpan);
            int[] counts = new int[SectorCount];
            int[] sectors = new int[sliceLen];
            for (int k = 0; k < sliceLen; k++)
            {
                Vector4 pos = group.Matrices[indices[start + k]].GetColumn(3);
                int sx = Mathf.Clamp((int)((pos.x + gridHalfSpan) * invCell), 0, GridDim - 1);
                int sz = Mathf.Clamp((int)((pos.z + gridHalfSpan) * invCell), 0, GridDim - 1);
                int sec = sz * GridDim + sx;
                sectors[k] = sec;
                counts[sec]++;
            }

            int[] offsets = new int[SectorCount];
            int running = 0;
            for (int s = 0; s < SectorCount; s++)
            {
                offsets[s] = running;
                running += counts[s];
            }

            int[] cursor = new int[SectorCount];
            Array.Copy(offsets, cursor, SectorCount);
            int[] sorted = new int[sliceLen];
            for (int k = 0; k < sliceLen; k++)
            {
                int sec = sectors[k];
                sorted[cursor[sec]++] = indices[start + k];
            }

            for (int s = 0; s < SectorCount; s++)
            {
                if (counts[s] > 0)
                {
                    EmitChunkedBatches(group, sorted, offsets[s], offsets[s] + counts[s], shadowMode, isFarHorizonRing, batches, landmarkSlots);
                }
            }
        }

        private void EmitChunkedBatches(
            DistrictBatch group,
            int[] indices,
            int start,
            int end,
            ShadowCastingMode shadowMode,
            bool isFarHorizonRing,
            List<Batch> targetBatches,
            Dictionary<string, LandmarkSlotRef> targetLandmarks)
        {
            Bounds localBounds = group.Mesh ? group.Mesh.bounds : new Bounds(Vector3.zero, Vector3.one * 2f);
            Vector3 lc = localBounds.center;
            Vector3 le = localBounds.extents;
            bool isNonBridgeFoliageOrProp = group.KindCode > 0.5f && group.Mesh.name.IndexOf("Bridge", StringComparison.OrdinalIgnoreCase) < 0;

            for (int offset = start; offset < end; offset += 1023)
            {
                int count = Math.Min(1023, end - offset);
                var transforms = new Matrix4x4[count];
                var colors = new Vector4[count];
                var empathyTints = new Vector4[count];
                var seeds = new float[count];
                var beacons = new float[count];
                var metas = new Vector4[count];
                Vector3 bMin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 bMax = new Vector3(float.MinValue, float.MinValue, float.MinValue);

                for (int k = 0; k < count; k++)
                {
                    int i = indices[offset + k];
                    Matrix4x4 m = group.Matrices[i];
                    transforms[k] = m;
                    colors[k] = group.Colors[i];
                    empathyTints[k] = group.EmpathyTints[i];
                    seeds[k] = group.WindowSeeds[i];
                    metas[k] = new Vector4(seeds[k], 0f, group.KindCode, empathyTints[k].w);
                    string lmId = group.LandmarkIds[i];
                    if (!string.IsNullOrEmpty(lmId))
                        targetLandmarks[lmId] = new LandmarkSlotRef(targetBatches.Count, k);

                    Vector3 wc = m.MultiplyPoint3x4(lc);
                    float wx = Mathf.Abs(m.m00) * le.x + Mathf.Abs(m.m01) * le.y + Mathf.Abs(m.m02) * le.z;
                    float wy = Mathf.Abs(m.m10) * le.x + Mathf.Abs(m.m11) * le.y + Mathf.Abs(m.m12) * le.z;
                    float wz = Mathf.Abs(m.m20) * le.x + Mathf.Abs(m.m21) * le.y + Mathf.Abs(m.m22) * le.z;
                    Vector3 wExt = new Vector3(wx, wy, wz);
                    bMin = Vector3.Min(bMin, wc - wExt);
                    bMax = Vector3.Max(bMax, wc + wExt);
                }

                Bounds visualBounds = new Bounds((bMin + bMax) * 0.5f, bMax - bMin);
                Bounds cullingBounds = visualBounds;
                if (shadowMode == ShadowCastingMode.On && !isNonBridgeFoliageOrProp)
                {
                    cullingBounds.Expand(new Vector3(160f, 70f, 160f));
                }

                var block = new MaterialPropertyBlock();
                block.SetVectorArray(ColorPropId, colors);
                block.SetVectorArray(EmpathyTintPropId, empathyTints);
                block.SetFloatArray(WindowSeedPropId, seeds);
                block.SetVectorArray(InstanceMetaPropId, metas);
                block.SetFloat(IsFoliageOrPropId, group.KindCode);
                block.SetFloatArray(BeaconIntensityPropId, beacons);

                targetBatches.Add(new Batch
                {
                    Mesh = group.Mesh,
                    Transforms = transforms,
                    Properties = block,
                    BeaconIntensities = beacons,
                    ShadowMode = shadowMode,
                    VisualBounds = visualBounds,
                    CullingBounds = cullingBounds,
                    IsNonBridgeFoliageOrProp = isNonBridgeFoliageOrProp,
                    IsFarHorizonRing = isFarHorizonRing
                });
            }
        }

        private void BuildProceduralFallbackDistricts(WardAssetLibrary assets)
        {
            var random = new System.Random(27183);
            string[] districtModels =
            {
                "courtyardhouse", "lowslab", "steppedpavilion", "midrisebar",
                "slendertower", "skylinemonolith", "streetblock", "archedbridge"
            };
            bool isLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;

            for (int kind = 0; kind < districtModels.Length; ++kind)
            {
                string key = districtModels[kind];
                Mesh mesh = ResolveCityMesh(assets, key, owned);
                if (!mesh)
                {
                    mesh = MakeArchetype(kind);
                    owned.Add(mesh);
                }

                var group = new DistrictBatch
                {
                    Key = key,
                    Mesh = mesh,
                    KindCode = ClassifyArchetypeKind(key)
                };

                Bounds bounds = mesh.bounds;
                Vector3 size = bounds.size;

                void Place(float x, float z, float width, float height, float depth)
                {
                    if (Mathf.Abs(x) < 96f + width * 0.5f && Mathf.Abs(z) < 82f + depth * 0.5f)
                    {
                        return;
                    }

                    Vector3 scale = new Vector3(
                        width / Mathf.Max(0.001f, size.x),
                        height / Mathf.Max(0.001f, size.y),
                        depth / Mathf.Max(0.001f, size.z));
                    Vector3 pivot = Vector3.Scale(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z), scale);
                    group.Matrices.Add(Matrix4x4.TRS(new Vector3(x, -0.38f, z) - pivot, Quaternion.identity, scale));

                    Color tint = Color.Lerp(new Color32(246, 243, 236, 255), new Color32(229, 224, 214, 255), (float)random.NextDouble());
                    group.Colors.Add(isLinear ? tint.linear : tint);
                    int seedIdx = group.Matrices.Count;
                    group.EmpathyTints.Add(ComputeInstanceEmpathyTint(key, group.KindCode, seedIdx));
                    group.WindowSeeds.Add(Hash01(seedIdx * 73));
                    group.LandmarkIds.Add(null);

                    float dist = new Vector2(x, z).magnitude;
                    group.MinRadius = Mathf.Min(group.MinRadius, dist);
                    MaxCoverageRadiusMeters = Mathf.Max(MaxCoverageRadiusMeters, dist);
                }

                if (kind < 6)
                {
                    for (int ring = 0; ring < 3; ++ring)
                    {
                        float spacing = ring == 0 ? 17f : ring == 1 ? 35f : 74f;
                        float inner = ring == 0 ? 52f : ring == 1 ? 165f : 440f;
                        float outer = ring == 0 ? 165f : ring == 1 ? 440f : 1280f;
                        int extent = Mathf.CeilToInt(outer / spacing);
                        for (int i = -extent; i <= extent; ++i)
                        {
                            for (int j = -extent; j <= extent; ++j)
                            {
                                float x = i * spacing;
                                float z = j * spacing;
                                float r = new Vector2(x, z).magnitude;
                                int style = Math.Abs(i * 17 + j * 31 + i * j * 7) % (ring == 0 ? 3 : 6);
                                if (style != kind || r < inner || r > outer || (Mathf.Abs(x) < 170f && z > 30f && z < 54f))
                                {
                                    continue;
                                }

                                float factor = (float)random.NextDouble();
                                Place(
                                    x,
                                    z,
                                    spacing * (0.42f + 0.24f * factor),
                                    (ring == 0 ? 6f : ring == 1 ? 14f : 32f) + (ring == 0 ? 11f : ring == 1 ? 28f : 82f) * factor,
                                    spacing * (0.68f - 0.20f * factor));
                            }
                        }
                    }
                }
                else if (kind == 6)
                {
                    for (int i = -8; i <= 8; ++i)
                    {
                        Place(i * 19f, 31.5f, 18.95f, 0.48f, 3.8f);
                        Place(i * 19f, 52.5f, 18.95f, 0.48f, 3.8f);
                    }
                }
                else
                {
                    Place(-34f, 78f, 9.0f, 1.8f, 30.4f);
                    Place(42f, 78f, 9.4f, 1.8f, 30.4f);
                }

                AddDistrictBatches(group);
            }
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool TryVector(float[] values, out Vector3 vector)
        {
            vector = Vector3.zero;
            if (values?.Length != 3 || !Finite(values[0]) || !Finite(values[1]) || !Finite(values[2]))
            {
                return false;
            }

            vector = new Vector3(values[0], values[1], values[2]);
            return true;
        }

        internal static Mesh ResolveCityMesh(WardAssetLibrary assets, string key, List<Mesh> generated)
        {
            if (!assets || string.IsNullOrEmpty(key))
            {
                return null;
            }

            Mesh baked = assets.GetBakedCityMesh(key);
            if (baked)
            {
                return baked;
            }

            foreach (WardAssetLibrary.KeyedPrefab entry in assets.GetWhiteCityPrefabs())
            {
                if (!entry.Prefab
                    || (WardAssetLibrary.CityKey(entry.Key) != key
                        && WardAssetLibrary.CityKey(entry.Prefab.name) != key))
                {
                    continue;
                }

                Mesh mesh = CombineCityMesh(entry.Prefab);
                if (mesh)
                {
                    generated?.Add(mesh);
                }
                return mesh;
            }

            return null;
        }

        internal static Mesh CombineCityMesh(GameObject prefab)
        {
            // Flatten all FBX child transforms and triangle submeshes into one instanced mesh
            // while preserving Vertex Colors (baked 3D crevice AO & tree wind/canopy channels) and UV0.
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            Matrix4x4 root = Matrix4x4.TRS(Vector3.zero, prefab.transform.localRotation, prefab.transform.localScale)
                * prefab.transform.worldToLocalMatrix;

            foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh source = filter.sharedMesh;
                if (!source)
                {
                    continue;
                }

                Matrix4x4 xform = root * filter.transform.localToWorldMatrix;
                Matrix4x4 normalMatrix = xform.inverse.transpose;
                int first = vertices.Count;

#if UNITY_EDITOR
                using var buffer = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(source);
#else
                if (!source.isReadable) return null;
                using var buffer = Mesh.AcquireReadOnlyMeshData(source);
#endif
                Mesh.MeshData data = buffer[0];
                int vCount = data.vertexCount;
                if (vCount <= 0)
                {
                    continue;
                }

                using var points = new NativeArray<Vector3>(vCount, Allocator.Temp);
                data.GetVertices(points);
                for (int i = 0; i < vCount; ++i)
                {
                    vertices.Add(xform.MultiplyPoint3x4(points[i]));
                }

                if (data.HasVertexAttribute(VertexAttribute.Normal))
                {
                    data.GetNormals(points);
                    for (int i = 0; i < vCount; ++i)
                    {
                        normals.Add(normalMatrix.MultiplyVector(points[i]).normalized);
                    }
                }
                else
                {
                    for (int i = 0; i < vCount; ++i)
                    {
                        normals.Add(Vector3.up);
                    }
                }

                if (data.HasVertexAttribute(VertexAttribute.Color))
                {
                    using var vCols = new NativeArray<Color>(vCount, Allocator.Temp);
                    data.GetColors(vCols);
                    for (int i = 0; i < vCount; ++i)
                    {
                        colors.Add(vCols[i]);
                    }
                }
                else
                {
                    for (int i = 0; i < vCount; ++i)
                    {
                        colors.Add(Color.white);
                    }
                }

                if (data.HasVertexAttribute(VertexAttribute.TexCoord0))
                {
                    using var vUvs = new NativeArray<Vector2>(vCount, Allocator.Temp);
                    data.GetUVs(0, vUvs);
                    for (int i = 0; i < vCount; ++i)
                    {
                        uvs.Add(vUvs[i]);
                    }
                }
                else
                {
                    for (int i = 0; i < vCount; ++i)
                    {
                        uvs.Add(Vector2.zero);
                    }
                }

                bool mirrored = xform.determinant < 0f;
                for (int sub = 0; sub < data.subMeshCount; ++sub)
                {
                    SubMeshDescriptor desc = data.GetSubMesh(sub);
                    if (desc.topology != MeshTopology.Triangles)
                    {
                        continue;
                    }

                    using var indices = new NativeArray<int>(desc.indexCount, Allocator.Temp);
                    data.GetIndices(indices, sub, true);
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        triangles.Add(first + indices[i]);
                        triangles.Add(first + indices[i + (mirrored ? 2 : 1)]);
                        triangles.Add(first + indices[i + (mirrored ? 1 : 2)]);
                    }
                }
            }

            if (triangles.Count == 0)
            {
                return null;
            }

            var mesh = new Mesh
            {
                name = prefab.name,
                indexFormat = vertices.Count > 65534 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            if (normals.Count == vertices.Count)
            {
                mesh.SetNormals(normals);
            }
            else
            {
                mesh.RecalculateNormals();
            }

            if (colors.Count == vertices.Count)
            {
                mesh.SetColors(colors);
            }

            if (uvs.Count == vertices.Count)
            {
                mesh.SetUVs(0, uvs);
            }

            mesh.RecalculateBounds();
            return mesh;
        }

        internal static Mesh MakeProceduralFallbackMesh(string key)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var indices = new List<int>();

            void AddBox(Vector3 center, Vector3 size, float aoBottom, float aoTop, float alpha = 1f)
            {
                Vector3 h = size * 0.5f;
                Color cBot = new Color(aoBottom, aoBottom, aoBottom, alpha);
                Color cTop = new Color(aoTop, aoTop, aoTop, alpha);

                Vector3 p000 = center + new Vector3(-h.x, -h.y, -h.z);
                Vector3 p100 = center + new Vector3(h.x, -h.y, -h.z);
                Vector3 p101 = center + new Vector3(h.x, -h.y, h.z);
                Vector3 p001 = center + new Vector3(-h.x, -h.y, h.z);

                Vector3 p010 = center + new Vector3(-h.x, h.y, -h.z);
                Vector3 p110 = center + new Vector3(h.x, h.y, -h.z);
                Vector3 p111 = center + new Vector3(h.x, h.y, h.z);
                Vector3 p011 = center + new Vector3(-h.x, h.y, h.z);

                void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd)
                {
                    int start = vertices.Count;
                    vertices.Add(a); colors.Add(ca);
                    vertices.Add(b); colors.Add(cb);
                    vertices.Add(c); colors.Add(cc);
                    vertices.Add(d); colors.Add(cd);
                    indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
                    indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
                }

                Quad(p010, p011, p111, p110, cTop, cTop, cTop, cTop); // +Y
                Quad(p000, p100, p101, p001, cBot, cBot, cBot, cBot); // -Y
                Quad(p001, p101, p111, p011, cBot, cBot, cTop, cTop); // +Z
                Quad(p100, p000, p010, p110, cBot, cBot, cTop, cTop); // -Z
                Quad(p101, p100, p110, p111, cBot, cBot, cTop, cTop); // +X
                Quad(p000, p001, p011, p010, cBot, cBot, cTop, cTop); // -X
            }

            if (key == "streetblock")
            {
                // 10m x 10m x 0.18m raised urban sidewalk plinth
                AddBox(new Vector3(0f, 0.09f, 0f), new Vector3(10.0f, 0.18f, 10.0f), 0.72f, 1.0f);
            }
            else if (key == "streetlamp")
            {
                // Sleek 5.6m white architectural boulevard streetlamp facing +Z
                AddBox(new Vector3(0f, 0.22f, 0f), new Vector3(0.26f, 0.44f, 0.26f), 0.65f, 0.85f);
                AddBox(new Vector3(0f, 2.85f, 0f), new Vector3(0.11f, 5.10f, 0.11f), 0.78f, 0.98f);
                AddBox(new Vector3(0f, 5.42f, 0.52f), new Vector3(0.10f, 0.09f, 1.15f), 0.92f, 1.00f);
                AddBox(new Vector3(0f, 5.34f, 0.94f), new Vector3(0.24f, 0.08f, 0.42f), 1.00f, 1.00f);
            }
            else if (key == "moderncar")
            {
                // Sleek contemporary 1.84m W x 4.42m L x 1.44m H miniature white vehicle facing +Z
                AddBox(new Vector3(0f, 0.44f, 0f), new Vector3(1.82f, 0.56f, 4.38f), 0.68f, 0.96f);
                AddBox(new Vector3(0f, 0.98f, -0.18f), new Vector3(1.56f, 0.54f, 2.42f), 0.88f, 1.00f);
                AddBox(new Vector3(-0.78f, 0.22f, 1.32f), new Vector3(0.22f, 0.42f, 0.66f), 0.52f, 0.72f);
                AddBox(new Vector3(0.78f, 0.22f, 1.32f), new Vector3(0.22f, 0.42f, 0.66f), 0.52f, 0.72f);
                AddBox(new Vector3(-0.78f, 0.22f, -1.32f), new Vector3(0.22f, 0.42f, 0.66f), 0.52f, 0.72f);
                AddBox(new Vector3(0.78f, 0.22f, -1.32f), new Vector3(0.22f, 0.42f, 0.66f), 0.52f, 0.72f);
            }
            else if (key == "archedbridge")
            {
                // Flat minimalist modern white canal bridge (9.8m W x 24.0m L, deck Y = +0.18m)
                AddBox(new Vector3(0f, 0.06f, 0f), new Vector3(9.8f, 0.26f, 24.0f), 0.82f, 1.00f);
                AddBox(new Vector3(-4.68f, 0.62f, 0f), new Vector3(0.26f, 0.88f, 23.8f), 0.88f, 1.00f);
                AddBox(new Vector3(4.68f, 0.62f, 0f), new Vector3(0.26f, 0.88f, 23.8f), 0.88f, 1.00f);
                AddBox(new Vector3(-3.2f, -0.72f, -5.8f), new Vector3(0.85f, 1.35f, 1.1f), 0.58f, 0.82f);
                AddBox(new Vector3(3.2f, -0.72f, -5.8f), new Vector3(0.85f, 1.35f, 1.1f), 0.58f, 0.82f);
                AddBox(new Vector3(-3.2f, -0.72f, 5.8f), new Vector3(0.85f, 1.35f, 1.1f), 0.58f, 0.82f);
                AddBox(new Vector3(3.2f, -0.72f, 5.8f), new Vector3(0.85f, 1.35f, 1.1f), 0.58f, 0.82f);
            }
            else if (key == "modeltree")
            {
                // Multi-cluster sculptural cloud-frond model tree fallback (zero spheres/cones)
                AddBox(new Vector3(0f, 1.15f, 0f), new Vector3(0.24f, 2.30f, 0.24f), 0.58f, 0.78f, 0.0f);
                AddBox(new Vector3(0f, 2.75f, 0f), new Vector3(2.90f, 1.35f, 2.85f), 0.72f, 0.96f, 0.88f);
                AddBox(new Vector3(-0.55f, 3.45f, 0.35f), new Vector3(2.10f, 1.15f, 2.05f), 0.80f, 1.00f, 0.95f);
                AddBox(new Vector3(0.52f, 3.60f, -0.32f), new Vector3(1.95f, 1.10f, 1.90f), 0.82f, 1.00f, 0.96f);
                AddBox(new Vector3(0f, 4.25f, 0f), new Vector3(1.55f, 0.95f, 1.55f), 0.88f, 1.00f, 1.00f);
            }
            else
            {
                return MakeArchetype(3);
            }

            var mesh = new Mesh { name = "QingHe_Fallback_" + key };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh MakeArchetype(int kind)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();

            void Face(params Vector3[] points)
            {
                int first = vertices.Count;
                vertices.AddRange(points);
                for (int i = 1; i + 1 < points.Length; ++i)
                {
                    indices.AddRange(new[] { first, first + i, first + i + 1 });
                }
            }

            void Slab(float x, float z, float y, float width, float depth, float height)
            {
                float a = width * 0.5f;
                float b = depth * 0.5f;
                float c = Mathf.Min(a, b) * 0.08f;
                Vector2[] outline =
                {
                    new Vector2(-a + c, -b), new Vector2(-a, -b + c), new Vector2(-a, b - c), new Vector2(-a + c, b),
                    new Vector2(a - c, b), new Vector2(a, b - c), new Vector2(a, -b + c), new Vector2(a - c, -b)
                };
                var top = new Vector3[8];
                for (int k = 0; k < 8; ++k)
                {
                    top[k] = new Vector3(x + outline[k].x, y + height, z + outline[k].y);
                }

                Face(top);
                for (int k = 0; k < 8; ++k)
                {
                    Vector3 p = top[k];
                    Vector3 q = top[(k + 1) % 8];
                    Vector3 down = Vector3.down * height;
                    Face(q, p, p + down, q + down);
                }
            }

            if (kind == 7)
            {
                // Sleek flat modern canal bridge fallback (ZERO classical arch!)
                Slab(0f, 0f, 0.78f, 1f, 1f, 0.14f);
                Slab(-0.46f, 0f, 0.92f, 0.06f, 0.99f, 0.18f);
                Slab(0.46f, 0f, 0.92f, 0.06f, 0.99f, 0.18f);
                Slab(0f, -0.32f, 0f, 0.72f, 0.08f, 0.78f);
                Slab(0f, 0.32f, 0f, 0.72f, 0.08f, 0.78f);
            }
            else if (kind == 2)
            {
                // Cylindrical SANAA civic rotunda fallback
                Slab(0f, 0f, 0f, 1f, 1f, 0.16f);
                const int segs = 16;
                var top = new Vector3[segs];
                for (int s = 0; s < segs; s++)
                {
                    float ang = (s / (float)segs) * Mathf.PI * 2f;
                    top[s] = new Vector3(Mathf.Cos(ang) * 0.44f, 0.96f, Mathf.Sin(ang) * 0.44f);
                }
                Face(top);
                for (int s = 0; s < segs; s++)
                {
                    Vector3 p = top[s];
                    Vector3 q = top[(s + 1) % segs];
                    Vector3 down = Vector3.down * 0.80f;
                    Face(q, p, p + down, q + down);
                }
            }
            else
            {
                Slab(0f, 0f, 0f, 1f, 1f, 0.14f);
                if (kind != 6)
                {
                    float w = kind == 4 ? 0.52f : 0.86f;
                    Slab(0f, 0f, 0.14f, w, 0.86f, 0.58f);
                    Slab((kind % 2) * 0.06f, 0f, 0.72f, w * 0.76f, 0.74f, 0.20f);
                    Slab(0f, 0.02f, 0.92f, w * 0.56f, 0.58f, kind == 5 ? 0.32f : 0.10f);
                }
            }

            var mesh = new Mesh { name = "QingHe plaster archetype " + kind };
            mesh.SetVertices(vertices);
            var cols = new Color[vertices.Count];
            for (int i = 0; i < cols.Length; i++)
            {
                float ao = Mathf.Lerp(0.68f, 1.0f, Mathf.Clamp01(vertices[i].y));
                cols[i] = new Color(ao, ao, ao, 1f);
            }
            mesh.SetColors(cols);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        [NonSerialized] private int submittedFrame = -1;

        private void OnEnable() => Camera.onPreCull += HandleCameraPreCull;

        private void OnDisable()
        {
            Camera.onPreCull -= HandleCameraPreCull;
            submittedFrame = -1;
        }

        private void LateUpdate() => SubmitForCurrentFrame();

        private void HandleCameraPreCull(Camera camera) => SubmitForCamera(camera);

        internal void SubmitForCurrentFrame() => SubmitForCamera(null);

        private void SubmitForCamera(Camera camera)
        {
            if (!isActiveAndEnabled || !IsInitialized || !SystemInfo.supportsInstancing) return;
            Camera cullCam = camera;
            if (Application.isPlaying)
            {
                if (submittedFrame == Time.frameCount) return;
                submittedFrame = Time.frameCount;
                if (!cullCam || !cullCam.isActiveAndEnabled)
                {
                    if (!_cachedMainCamera || !_cachedMainCamera.isActiveAndEnabled)
                        _cachedMainCamera = Camera.main;
                    cullCam = _cachedMainCamera;
                }
                camera = null;
            }
            else if (!camera) return;
            CommitLandmarkBeacons();

            bool hasFrustum = cullCam != null;
            if (hasFrustum)
            {
                GeometryUtility.CalculateFrustumPlanes(cullCam, _frustumPlanes);
            }

            int layer = gameObject.layer;
            Vector3 camPos = cullCam ? cullCam.transform.position : Vector3.zero;
            bool isHighPanorama = cullCam && !cullCam.orthographic && camPos.y > 18f;
            bool isIndoor = !isHighPanorama && cullCam && !cullCam.orthographic && camPos.y <= 15f
                && Mathf.Abs(camPos.x) < 37f && Mathf.Abs(camPos.z) < 28f;
            bool isTightOrtho = cullCam && cullCam.orthographic && cullCam.orthographicSize <= 35f;
            bool skipFarHorizon = !isHighPanorama && (isIndoor || isTightOrtho);
            bool suppressCityShadows = isIndoor || isTightOrtho;
            const float IndoorBuildingRangeSq = 235f * 235f;
            const float IndoorDetailRangeSq = 150f * 150f;

            List<Batch> activeBatches = isHighPanorama ? panoramaBatches : batches;
            int fallbackIndex = isHighPanorama ? _smallestPanoramaBatchIndex : _smallestBatchIndex;

            int drawn = 0;
            for (int i = 0; i < activeBatches.Count; i++)
            {
                Batch batch = activeBatches[i];
                if (skipFarHorizon && batch.IsFarHorizonRing)
                    continue;
                if (hasFrustum)
                {
                    Bounds testBounds = suppressCityShadows ? batch.VisualBounds : batch.CullingBounds;
                    if (isIndoor && !batch.HasActiveBeacons)
                    {
                        float maxRangeSq = batch.IsNonBridgeFoliageOrProp ? IndoorDetailRangeSq : IndoorBuildingRangeSq;
                        if (testBounds.SqrDistance(camPos) > maxRangeSq)
                            continue;
                    }
                    if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, testBounds))
                        continue;
                }
                DrawInstancedBatch(batch, layer, camera, suppressCityShadows);
                drawn++;
            }

            if (drawn == 0 && activeBatches.Count > 0)
            {
                DrawInstancedBatch(activeBatches[fallbackIndex], layer, camera, suppressCityShadows);
                drawn = 1;
            }
            _lastSubmittedDrawCalls = drawn;
        }

        private void DrawInstancedBatch(Batch batch, int layer, Camera camera, bool suppressShadows)
        {
            ShadowCastingMode effectiveShadow = (suppressShadows || batch.IsNonBridgeFoliageOrProp)
                ? ShadowCastingMode.Off
                : batch.ShadowMode;
            Graphics.DrawMeshInstanced(
                batch.Mesh,
                0,
                plaster,
                batch.Transforms,
                batch.Transforms.Length,
                batch.Properties,
                effectiveShadow,
                true,
                layer,
                camera,
                LightProbeUsage.Off);
        }

        private void OnDestroy()
        {
            if (plaster)
            {
                Destroy(plaster);
            }

            for (int i = 0; i < owned.Count; i++)
            {
                if (owned[i])
                {
                    Destroy(owned[i]);
                }
            }
        }
    }
}
