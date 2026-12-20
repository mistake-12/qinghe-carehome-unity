using System;
using System.Collections.Generic;
using UnityEngine;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Serializable prefab and shader registry populated by QingHeSceneBuilder from
    /// Assets/QingHeCareHome/Art/ so both Editor Play Mode and Standalone Builds instantiate
    /// all 4-floor architectural FBXs, plinth/roof/elevator assets, furniture, characters,
    /// and Built-in RP shaders cleanly with zero pink materials.
    /// </summary>
    public sealed class WardAssetLibrary : MonoBehaviour
    {
        [Serializable]
        public struct KeyedPrefab
        {
            public string Key;
            public GameObject Prefab;
        }

        [Serializable]
        public struct KeyedAnimationClipSet
        {
            public string Key;
            public AnimationClip[] Clips;
        }

        [Serializable]
        public struct KeyedTexture
        {
            public string Key;
            public Texture2D Texture;
        }

        [SerializeField] private List<KeyedTexture> _materialTextures = new List<KeyedTexture>();
        [NonSerialized] private Dictionary<string, Texture2D> textureLookup;

        public void SetMaterialTextures(List<KeyedTexture> textures)
        {
            _materialTextures = textures ?? new List<KeyedTexture>();
            textureLookup = null;
        }

        internal static string CleanMaterialName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            const string instanceSuffix = " (Instance)";
            if (name.IndexOf(instanceSuffix, StringComparison.Ordinal) >= 0)
                name = name.Replace(instanceSuffix, string.Empty);
            name = name.Trim();
            int end = name.Length;
            while (end > 0)
            {
                int i = end - 1;
                while (i >= 0 && char.IsDigit(name[i])) i--;
                if (i < 0 || name[i] != '.' || end - i < 4) break;
                end = i;
            }
            return end == name.Length ? name : name.Substring(0, end);
        }

        public Texture2D ResolveMaterialTexture(string materialName)
        {
            if (textureLookup == null)
            {
                textureLookup = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in _materialTextures)
                    if (!string.IsNullOrEmpty(item.Key) && item.Texture) textureLookup[item.Key] = item.Texture;
            }
            string name = CleanMaterialName(materialName);
            if (textureLookup.TryGetValue("Tex_" + name, out var tex) || textureLookup.TryGetValue(name, out tex))
                return tex;
            return LoadEditorMaterialTexture(name);
        }

        internal static Texture2D LoadEditorMaterialTexture(string cleanName)
        {
#if UNITY_EDITOR
            string textureName = cleanName.StartsWith("Tex_", StringComparison.OrdinalIgnoreCase) ? cleanName : "Tex_" + cleanName;
            return UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/QingHeCareHome/Art/Textures/{textureName}.png");
#else
            return null;
#endif
        }

        [Header("Architecture Prefabs")]
        [SerializeField] private GameObject _wardFloor1FPrefab = null;
        [SerializeField] private List<KeyedPrefab> _floorShellPrefabs = new List<KeyedPrefab>();
        [SerializeField] private GameObject _courtyardPlinthPrefab = null;
        [SerializeField] private GameObject _exteriorCampusPrefab = null;
        [SerializeField] private GameObject _roofParapetPrefab = null;
        [SerializeField] private GameObject _elevatorCabPrefab = null;

        [Header("Catalog Prefabs")]
        [SerializeField] private List<KeyedPrefab> _furniturePrefabs = new List<KeyedPrefab>();
        [SerializeField] private List<KeyedPrefab> _characterPrefabs = new List<KeyedPrefab>();
        [SerializeField] private List<KeyedAnimationClipSet> _characterClipSets = new List<KeyedAnimationClipSet>();

        [Header("Built-in RP LookDev Shaders")]
        [SerializeField] private Shader _postFxShader = null;
        [SerializeField] private Shader _cycloramaShader = null;
        [SerializeField] private Shader _contactShadowShader = null;

        [NonSerialized] private Dictionary<string, GameObject> _floorShellLookup;
        [NonSerialized] private Dictionary<string, GameObject> _furnitureLookup;
        [NonSerialized] private Dictionary<string, GameObject> _characterLookup;
        [NonSerialized] private Dictionary<string, AnimationClip[]> _characterClipLookup;

        public GameObject WardFloor1FPrefab => _wardFloor1FPrefab;
        public GameObject CourtyardPlinthPrefab => _courtyardPlinthPrefab;
        public GameObject ExteriorCampusPrefab => _exteriorCampusPrefab;
        public GameObject RoofParapetPrefab => _roofParapetPrefab;
        public GameObject ElevatorCabPrefab => _elevatorCabPrefab;

        [SerializeField] private TextAsset _lookDevMaterialMap = null;
        internal TextAsset LookDevMaterialMap
        {
            get
            {
#if UNITY_EDITOR
                if (!_lookDevMaterialMap)
                    return UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/QingHeCareHome/Art/Materials/QingHeLookDevMaterialMap.json");
#endif
                return _lookDevMaterialMap;
            }
        }
        [SerializeField] private Shader _StylizedGouacheLit = null;
        public Shader StylizedGouacheLitShader => _StylizedGouacheLit != null ? _StylizedGouacheLit : Shader.Find("QingHe/StylizedGouacheLit");
        [SerializeField] private Shader _StylizedFoliage = null;
        public Shader StylizedFoliageShader => _StylizedFoliage != null ? _StylizedFoliage : Shader.Find("QingHe/StylizedFoliage");
        [SerializeField] private Shader _InfiniteWhiteCityFog = null;
        public Shader InfiniteWhiteCityFogShader => _InfiniteWhiteCityFog != null ? _InfiniteWhiteCityFog : Shader.Find("QingHe/InfiniteWhiteCityFog");
        [SerializeField] private Shader _GlassConservatory = null;
        public Shader GlassConservatoryShader => _GlassConservatory != null ? _GlassConservatory : Shader.Find("QingHe/GlassConservatory");
        [SerializeField] private Shader _DreamRibbon = null;
        public Shader DreamRibbonShader => _DreamRibbon != null ? _DreamRibbon : Shader.Find("QingHe/DreamRibbon");
        [SerializeField] private Shader _StylizedCanalWater = null;
        public Shader StylizedCanalWaterShader => _StylizedCanalWater != null ? _StylizedCanalWater : Shader.Find("QingHe/StylizedCanalWater");
        [SerializeField] private Material _canalWaterMaterial = null;
        public Material CanalWaterMaterial
        {
            get
            {
#if UNITY_EDITOR
                if (!_canalWaterMaterial)
                    return UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/QingHeCareHome/Art/Materials/Mat_QingHeCanalWater.mat");
#endif
                return _canalWaterMaterial;
            }
        }
        [SerializeField] private List<KeyedPrefab> _whiteCityPrefabs = new List<KeyedPrefab>();
        private const string CityFolder = "Assets/QingHeCareHome/Art/WhiteCity";
        [SerializeField] private TextAsset _whiteCityLayout = null;
        [Serializable]
        private struct CityMesh
        {
            public string Key;
            public Mesh Mesh;
            public CityMesh(string key, Mesh mesh) { Key = key; Mesh = mesh; }
        }
        [SerializeField] private CityMesh[] _cityBuildMeshes = Array.Empty<CityMesh>();
        internal TextAsset WhiteCityLayout
        {
            get
            {
#if UNITY_EDITOR
                if (!_whiteCityLayout) return UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(CityFolder + "/WhiteCityLayout.json");
#endif
                return _whiteCityLayout;
            }
        }
        internal static string CityKey(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            string name = System.IO.Path.GetFileNameWithoutExtension(raw).ToLowerInvariant();
            if (name.StartsWith("whitecity_")) name = name.Substring(10);
            else if (name.StartsWith("wc_")) name = name.Substring(3);
            return name.Replace("_", string.Empty);
        }
        internal Mesh GetBakedCityMesh(string key)
        {
            foreach (var model in _cityBuildMeshes)
                if (CityKey(model.Key) == key && model.Mesh) return model.Mesh;
            return null;
        }
#if UNITY_EDITOR
        [NonSerialized] private List<KeyedPrefab> discoveredCityPrefabs;
#endif
        public IReadOnlyList<KeyedPrefab> GetWhiteCityPrefabs()
        {
#if UNITY_EDITOR
            if (discoveredCityPrefabs != null) return discoveredCityPrefabs;
            discoveredCityPrefabs = new List<KeyedPrefab>(_whiteCityPrefabs);
            if (UnityEditor.AssetDatabase.IsValidFolder(CityFolder))
            {
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:Model", new[] {CityFolder}))
                {
                    string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                    string name = System.IO.Path.GetFileNameWithoutExtension(path);
                    if (!name.StartsWith("WhiteCity_",StringComparison.OrdinalIgnoreCase) || CityKey(name) == "groundandriver") continue;
                    if (discoveredCityPrefabs.Exists(p => p.Prefab && CityKey(p.Key) == CityKey(name))) continue;
                    var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab) discoveredCityPrefabs.Add(new KeyedPrefab { Key = name, Prefab = prefab });
                }
            }
            return discoveredCityPrefabs;
#else
            return _whiteCityPrefabs;
#endif
        }
#if UNITY_EDITOR
        // Called on the build's scene copy. Embedded meshes let the player draw
        // non-readable, multi-part FBXs without modifying source import settings.
        internal void PrepareWhiteCityBuild()
        {
            _whiteCityLayout = WhiteCityLayout;
            _InfiniteWhiteCityFog = InfiniteWhiteCityFogShader;
            var baked = new List<CityMesh>();
            foreach (var entry in GetWhiteCityPrefabs())
            {
                if (!entry.Prefab) continue;
                var mesh = InfiniteWhiteCityRenderer.CombineCityMesh(entry.Prefab);
                if (mesh) baked.Add(new CityMesh(string.IsNullOrEmpty(entry.Key) ? entry.Prefab.name : entry.Key, mesh));
            }
            _cityBuildMeshes = baked.ToArray();
        }
#endif

        public Shader PostFxShader => _postFxShader != null ? _postFxShader : Shader.Find("Hidden/QingHe/DioramaPostFX");
        public Shader CycloramaShader => _cycloramaShader != null ? _cycloramaShader : Shader.Find("QingHe/StudioCyclorama");
        public Shader ContactShadowShader => _contactShadowShader != null ? _contactShadowShader : Shader.Find("QingHe/ContactShadow");

        public void SetShellPrefab(GameObject shellPrefab)
        {
            _wardFloor1FPrefab = shellPrefab;
            InvalidateCaches();
        }

        public void SetArchitecturePrefabs(
            List<KeyedPrefab> floorShells,
            GameObject courtyardPlinth,
            GameObject roofParapet,
            GameObject elevatorCab,
            GameObject exteriorCampus = null)
        {
            _floorShellPrefabs = floorShells ?? new List<KeyedPrefab>();
            _courtyardPlinthPrefab = courtyardPlinth;
            _exteriorCampusPrefab = exteriorCampus;
            _roofParapetPrefab = roofParapet;
            _elevatorCabPrefab = elevatorCab;

            if (_floorShellPrefabs.Count > 0 && _floorShellPrefabs[0].Prefab != null)
            {
                _wardFloor1FPrefab = _floorShellPrefabs[0].Prefab;
            }

            InvalidateCaches();
        }

        public void SetLookDevShaders(Shader postFx, Shader cyclorama, Shader contactShadow)
        {
            _postFxShader = postFx;
            _cycloramaShader = cyclorama;
            _contactShadowShader = contactShadow;
        }

        public void SetCatalogEntries(
            List<KeyedPrefab> furniture,
            List<KeyedPrefab> characters,
            List<KeyedAnimationClipSet> characterClips = null)
        {
            _furniturePrefabs = furniture ?? new List<KeyedPrefab>();
            _characterPrefabs = characters ?? new List<KeyedPrefab>();
            if (characterClips != null)
            {
                _characterClipSets = characterClips;
            }
            InvalidateCaches();
        }

        public AnimationClip[] ResolveCharacterClips(string archetype, string assetPath)
        {
            EnsureCaches();
            if (!string.IsNullOrEmpty(archetype)
                && _characterClipLookup.TryGetValue(archetype, out AnimationClip[] clips)
                && clips != null
                && clips.Length > 0)
            {
                return clips;
            }

            return TryEditorLoadClips(assetPath);
        }

        public GameObject ResolveFurniturePrefab(string assetKey, string assetPath)
        {
            EnsureCaches();
            if (!string.IsNullOrEmpty(assetKey) && _furnitureLookup.TryGetValue(assetKey, out GameObject prefab) && prefab != null)
            {
                return prefab;
            }

            return TryEditorLoad(assetPath);
        }

        public GameObject ResolveCharacterPrefab(string archetype, string assetPath)
        {
            EnsureCaches();
            if (!string.IsNullOrEmpty(archetype) && _characterLookup.TryGetValue(archetype, out GameObject prefab) && prefab != null)
            {
                return prefab;
            }

            return TryEditorLoad(assetPath);
        }

        public GameObject ResolveFloorShellPrefab(string shellPath)
        {
            return ResolveFloorShellPrefab(0, "1F", shellPath);
        }

        public GameObject ResolveFloorShellPrefab(int floorIndex, string floorCode, string shellPath)
        {
            EnsureCaches();

            if (!string.IsNullOrEmpty(floorCode)
                && _floorShellLookup.TryGetValue(floorCode, out GameObject byCode)
                && byCode != null)
            {
                return byCode;
            }

            string idxKey = floorIndex.ToString();
            if (_floorShellLookup.TryGetValue(idxKey, out GameObject byIdx) && byIdx != null)
            {
                return byIdx;
            }

            GameObject loaded = TryEditorLoad(shellPath);
            if (loaded != null)
            {
                return loaded;
            }

            if (!string.IsNullOrEmpty(floorCode))
            {
                loaded = TryEditorLoad($"Assets/QingHeCareHome/Art/Architecture/WardFloor_{floorCode}.fbx");
                if (loaded != null)
                {
                    return loaded;
                }
            }

            return floorIndex == 0 ? _wardFloor1FPrefab : null;
        }

        public GameObject ResolveCourtyardPlinthPrefab(string assetPath = null)
        {
            EnsureCaches();
            if (_courtyardPlinthPrefab != null)
            {
                return _courtyardPlinthPrefab;
            }

            if (_furnitureLookup.TryGetValue("arch_courtyard_plinth", out GameObject fromCatalog) && fromCatalog != null)
            {
                return fromCatalog;
            }

            return TryEditorLoad(string.IsNullOrEmpty(assetPath)
                ? "Assets/QingHeCareHome/Art/Architecture/CourtyardPlinth.fbx"
                : assetPath);
        }

        public GameObject ResolveExteriorCampusPrefab(string assetPath = null)
        {
            EnsureCaches();
            if (_exteriorCampusPrefab != null)
            {
                return _exteriorCampusPrefab;
            }

            if (_furnitureLookup.TryGetValue("arch_exterior_campus", out GameObject fromCatalog) && fromCatalog != null)
            {
                return fromCatalog;
            }

            return TryEditorLoad(string.IsNullOrEmpty(assetPath)
                ? "Assets/QingHeCareHome/Art/Architecture/ExteriorCampus.fbx"
                : assetPath);
        }

        public GameObject ResolveRoofParapetPrefab(string assetPath = null)
        {
            EnsureCaches();
            if (_roofParapetPrefab != null)
            {
                return _roofParapetPrefab;
            }

            if (_furnitureLookup.TryGetValue("arch_roof_parapet", out GameObject fromCatalog) && fromCatalog != null)
            {
                return fromCatalog;
            }

            return TryEditorLoad(string.IsNullOrEmpty(assetPath)
                ? "Assets/QingHeCareHome/Art/Architecture/RoofParapet.fbx"
                : assetPath);
        }

        public GameObject ResolveElevatorCabPrefab(string assetPath = null)
        {
            EnsureCaches();
            if (_elevatorCabPrefab != null)
            {
                return _elevatorCabPrefab;
            }

            if (_furnitureLookup.TryGetValue("arch_elevator_cab", out GameObject fromCatalog) && fromCatalog != null)
            {
                return fromCatalog;
            }

            return TryEditorLoad(string.IsNullOrEmpty(assetPath)
                ? "Assets/QingHeCareHome/Art/Architecture/ElevatorCab.fbx"
                : assetPath);
        }

        private void EnsureCaches()
        {
            if (_floorShellLookup != null
                && _furnitureLookup != null
                && _characterLookup != null
                && _characterClipLookup != null)
            {
                return;
            }

            _floorShellLookup = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _floorShellPrefabs.Count; i++)
            {
                if (!string.IsNullOrEmpty(_floorShellPrefabs[i].Key) && _floorShellPrefabs[i].Prefab != null)
                {
                    _floorShellLookup[_floorShellPrefabs[i].Key] = _floorShellPrefabs[i].Prefab;
                }
            }

            _furnitureLookup = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _furniturePrefabs.Count; i++)
            {
                if (!string.IsNullOrEmpty(_furniturePrefabs[i].Key) && _furniturePrefabs[i].Prefab != null)
                {
                    _furnitureLookup[_furniturePrefabs[i].Key] = _furniturePrefabs[i].Prefab;
                }
            }

            _characterLookup = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _characterPrefabs.Count; i++)
            {
                if (!string.IsNullOrEmpty(_characterPrefabs[i].Key) && _characterPrefabs[i].Prefab != null)
                {
                    _characterLookup[_characterPrefabs[i].Key] = _characterPrefabs[i].Prefab;
                }
            }

            _characterClipLookup = new Dictionary<string, AnimationClip[]>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _characterClipSets.Count; i++)
            {
                if (!string.IsNullOrEmpty(_characterClipSets[i].Key)
                    && _characterClipSets[i].Clips != null
                    && _characterClipSets[i].Clips.Length > 0)
                {
                    _characterClipLookup[_characterClipSets[i].Key] = _characterClipSets[i].Clips;
                }
            }
        }

        private void InvalidateCaches()
        {
            _floorShellLookup = null;
            _furnitureLookup = null;
            _characterLookup = null;
            _characterClipLookup = null;
        }

        private static GameObject TryEditorLoad(string assetPath)
        {
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(assetPath))
            {
                return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            }
#endif
            return null;
        }

        private static AnimationClip[] TryEditorLoadClips(string assetPath)
        {
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(assetPath))
            {
                UnityEngine.Object[] subAssets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(assetPath);
                if (subAssets != null && subAssets.Length > 0)
                {
                    List<AnimationClip> clips = new List<AnimationClip>(12);
                    for (int i = 0; i < subAssets.Length; i++)
                    {
                        AnimationClip clip = subAssets[i] as AnimationClip;
                        if (clip != null && !clip.name.StartsWith("__preview__", StringComparison.OrdinalIgnoreCase))
                        {
                            clips.Add(clip);
                        }
                    }
                    if (clips.Count > 0)
                    {
                        return clips.ToArray();
                    }
                }
            }
#endif
            return Array.Empty<AnimationClip>();
        }
    }
#if UNITY_EDITOR
    internal sealed class WhiteCityBuildProcessor : UnityEditor.Build.IProcessSceneWithReport
    {
        public int callbackOrder => 0;
        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene,UnityEditor.Build.Reporting.BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var assets in root.GetComponentsInChildren<WardAssetLibrary>(true))
                    assets.PrepareWhiteCityBuild();
        }
    }
#endif
}
