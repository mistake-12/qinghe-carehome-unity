using System.Collections.Generic;
using System;
using QingHeCareHome.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Helper responsible for converting RoomManifestDto geometry into RoomLayoutSpec,
    /// building warm architectural maquette plinth/slab/elevator fallbacks, grounded AO
    /// contact shadow quads, and safeguarding Built-in RP Standard materials (zero pink shaders).
    /// </summary>
    public static class WardLayoutBuilder
    {
        private static readonly int GlossinessId = Shader.PropertyToID("_Glossiness");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");
        private static readonly int ModeId = Shader.PropertyToID("_Mode");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int ShadowOpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int ShadowRoundnessId = Shader.PropertyToID("_Roundness");

        public static RoomLayoutSpec BuildLayoutSpec(RoomDefinitionDto room, float floorY)
        {
            RoomBoundsSpec bounds = new RoomBoundsSpec
            {
                XMin = (float)room.bounds.x_min,
                XMax = (float)room.bounds.x_max,
                ZMin = (float)room.bounds.z_min,
                ZMax = (float)room.bounds.z_max
            };

            Vector3 center = bounds.CenterOnFloor(floorY);
            bool isResidentRoom = !string.IsNullOrEmpty(room.room_type)
                && (room.room_type.StartsWith("resident_", StringComparison.OrdinalIgnoreCase)
                    || room.room_type.IndexOf("bedroom", StringComparison.OrdinalIgnoreCase) >= 0
                    || room.room_type.IndexOf("suite", StringComparison.OrdinalIgnoreCase) >= 0);

            RoomLayoutSpec spec = new RoomLayoutSpec
            {
                RoomId = room.room_id,
                DisplayName = string.IsNullOrEmpty(room.display_name) ? room.room_id : room.display_name,
                RoomType = room.room_type,
                Wing = room.wing,
                FloorIndex = room.floor_index,
                Capacity = room.capacity,
                Bounds = bounds,
                CenterXZ = new Vector2(center.x, center.z),
                PlaqueAnchor = new Vector3(center.x, floorY + 1.45f, center.z),
                DoorLampAnchor = new Vector3(center.x, floorY + 1.25f, center.z),
                BedsideLampAnchor = new Vector3(center.x, floorY + 0.88f, center.z),
                CallBellAnchor = new Vector3(center.x, floorY + 0.10f, center.z),
                HasBedsideLamp = isResidentRoom
            };

            if (room.anchors != null)
            {
                for (int i = 0; i < room.anchors.Length; i++)
                {
                    FurnitureAnchorDto a = room.anchors[i];
                    if (a == null || a.pos == null || a.pos.Length < 3) continue;
                    Vector3 pos = new Vector3((float)a.pos[0], (float)a.pos[1] + floorY, (float)a.pos[2]);
                    string slot = a.slot_id ?? string.Empty;

                    if (string.Equals(slot, "room_plaque", StringComparison.OrdinalIgnoreCase))
                    {
                        spec.PlaqueAnchor = pos + new Vector3(0f, 0.30f, 0f);
                    }
                    else if (string.Equals(slot, "door_lamp", StringComparison.OrdinalIgnoreCase))
                    {
                        spec.DoorLampAnchor = pos;
                    }
                    else if (slot.StartsWith("nightstand", StringComparison.OrdinalIgnoreCase)
                             || slot.StartsWith("bedside_lamp", StringComparison.OrdinalIgnoreCase))
                    {
                        spec.BedsideLampAnchor = pos + new Vector3(0f, 0.72f, 0f);
                        spec.HasBedsideLamp = true;
                    }
                    else if (slot.StartsWith("call_bell", StringComparison.OrdinalIgnoreCase))
                    {
                        spec.CallBellAnchor = new Vector3(pos.x, floorY + 0.08f, pos.z);
                    }
                }
            }

            return spec;
        }

        public static GameObject CreateFallbackFloorSlab(Transform parent, Material floorMat)
        {
            Bounds fallbackBounds = new Bounds(
                new Vector3(0f, 0f, 1.7f),
                new Vector3(49.6f, 0.2f, 19.4f));
            return CreateFallbackFloorSlab(parent, fallbackBounds, floorMat);
        }

        public static GameObject CreateFallbackFloorSlab(Transform parent, Bounds footprintBounds, Material floorMat)
        {
            GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "FallbackFloorSlab";
            slab.transform.SetParent(parent, false);
            slab.transform.localPosition = new Vector3(footprintBounds.center.x, -0.10f, footprintBounds.center.z);
            slab.transform.localScale = new Vector3(
                Mathf.Max(6f, footprintBounds.size.x),
                0.20f,
                Mathf.Max(6f, footprintBounds.size.z));
            Renderer r = slab.GetComponent<Renderer>();
            r.sharedMaterial = floorMat;
            r.receiveShadows = true;
            r.shadowCastingMode = ShadowCastingMode.On;
            SafeDestroy(slab.GetComponent<Collider>());
            return slab;
        }

        public static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        /// <summary>
        /// Creates a museum-grade stepped warm travertine plinth beneath the diorama
        /// when CourtyardPlinth.fbx is not yet supplied.
        /// </summary>
        public static GameObject CreateTravertinePlinthFallback(
            Transform parent,
            Bounds footprintBounds,
            float marginMeters = 1.65f,
            float plinthHeight = 0.72f)
        {
            GameObject root = new GameObject("ArchitecturalTravertinePlinth");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;

            Shader standard = Shader.Find("Standard");
            Material travertineTopMat = new Material(standard)
            {
                name = "Mat_TravertinePlinthTop",
                color = new Color(0.878f, 0.835f, 0.757f, 1f)
            };
            travertineTopMat.SetFloat(MetallicId, 0f);
            travertineTopMat.SetFloat(GlossinessId, 0.18f);

            Material travertineEdgeMat = new Material(standard)
            {
                name = "Mat_TravertinePlinthEdge",
                color = new Color(0.796f, 0.745f, 0.659f, 1f)
            };
            travertineEdgeMat.SetFloat(MetallicId, 0f);
            travertineEdgeMat.SetFloat(GlossinessId, 0.15f);

            Material revealMat = new Material(standard)
            {
                name = "Mat_PlinthShadowReveal",
                color = new Color(0.247f, 0.255f, 0.271f, 1f)
            };
            revealMat.SetFloat(MetallicId, 0f);
            revealMat.SetFloat(GlossinessId, 0.12f);

            float outerW = Mathf.Max(8f, footprintBounds.size.x + marginMeters * 2f);
            float outerD = Mathf.Max(8f, footprintBounds.size.z + marginMeters * 2f);
            float cx = footprintBounds.center.x;
            float cz = footprintBounds.center.z;

            // Upper bevel deck flush under floor slab
            float deckH = plinthHeight * 0.56f;
            CreatePlinthBox(
                root.transform,
                "PlinthUpperDeck",
                new Vector3(cx, -0.06f - deckH * 0.5f, cz),
                new Vector3(outerW, deckH, outerD),
                travertineTopMat);

            // Subtle architectural shadow-reveal groove
            float grooveH = plinthHeight * 0.14f;
            CreatePlinthBox(
                root.transform,
                "PlinthRevealGroove",
                new Vector3(cx, -0.06f - deckH - grooveH * 0.5f, cz),
                new Vector3(outerW - 0.36f, grooveH, outerD - 0.36f),
                revealMat);

            // Lower grounded travertine skirt
            float skirtH = plinthHeight * 0.30f;
            CreatePlinthBox(
                root.transform,
                "PlinthLowerSkirt",
                new Vector3(cx, -0.06f - deckH - grooveH - skirtH * 0.5f, cz),
                new Vector3(outerW + 0.16f, skirtH, outerD + 0.16f),
                travertineEdgeMat);

            return root;
        }

        /// <summary>
        /// Creates a museum-grade stepped U-shaped travertine stage tray beneath Y=0 for
        /// SoloFloor inspection of 2F–4F (hides ground-floor campus clutter while framing the
        /// signature U-courtyard architecture with a crisp dark shadow reveal).
        /// </summary>
        public static GameObject CreateSoloFloorStagePlinth(
            Transform parent,
            Bounds footprintBounds,
            CourtyardBoundsDto courtyardBounds = null)
        {
            GameObject root = new GameObject("SoloFloorStagePlinth");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;

            Shader standard = Shader.Find("Standard");
            Material deckMat = new Material(standard)
            {
                name = "Mat_SoloStageTravertine",
                color = new Color(0.892f, 0.858f, 0.798f, 1f)
            };
            deckMat.SetFloat(MetallicId, 0f);
            deckMat.SetFloat(GlossinessId, 0.16f);

            Material revealMat = new Material(standard)
            {
                name = "Mat_SoloStageReveal",
                color = new Color(0.242f, 0.254f, 0.274f, 1f)
            };
            revealMat.SetFloat(MetallicId, 0f);
            revealMat.SetFloat(GlossinessId, 0.12f);

            float margin = 0.85f;
            float xMin = footprintBounds.min.x - margin;
            float xMax = footprintBounds.max.x + margin;
            float zMin = footprintBounds.min.z - margin;
            float zMax = footprintBounds.max.z + margin;

            bool hasUOpening = courtyardBounds != null
                && (courtyardBounds.x_max - courtyardBounds.x_min) > 6.0
                && (courtyardBounds.z_max - courtyardBounds.z_min) > 6.0;

            if (hasUOpening)
            {
                float cXMin = (float)courtyardBounds.x_min + 0.35f;
                float cXMax = (float)courtyardBounds.x_max - 0.35f;
                float cZMin = (float)courtyardBounds.z_min + 0.35f;

                // 3 stepped travertine wings hugging the U-shaped floor slab cleanly
                AddSteppedStageSegment(root.transform, "SouthSpine", xMin, xMax, zMin, cZMin, deckMat, revealMat);
                AddSteppedStageSegment(root.transform, "WestWing", xMin, cXMin, cZMin, zMax, deckMat, revealMat);
                AddSteppedStageSegment(root.transform, "EastWing", cXMax, xMax, cZMin, zMax, deckMat, revealMat);
            }
            else
            {
                AddSteppedStageSegment(root.transform, "FullTray", xMin, xMax, zMin, zMax, deckMat, revealMat);
            }

            return root;
        }

        private static void AddSteppedStageSegment(
            Transform parent,
            string segName,
            float xMin,
            float xMax,
            float zMin,
            float zMax,
            Material deckMat,
            Material revealMat)
        {
            float w = Mathf.Max(1.0f, xMax - xMin);
            float d = Mathf.Max(1.0f, zMax - zMin);
            float cx = (xMin + xMax) * 0.5f;
            float cz = (zMin + zMax) * 0.5f;

            CreatePlinthBox(parent, $"SoloDeck_{segName}", new Vector3(cx, -0.22f, cz), new Vector3(w, 0.34f, d), deckMat);
            CreatePlinthBox(parent, $"SoloReveal_{segName}", new Vector3(cx, -0.47f, cz), new Vector3(Mathf.Max(0.6f, w - 0.32f), 0.16f, Mathf.Max(0.6f, d - 0.32f)), revealMat);
        }

        public static GameObject CreateFallbackElevatorCab(
            Transform parent,
            int shaftIndex,
            out Renderer ceilingGlowRenderer,
            out Light cabLight)
        {
            GameObject root = new GameObject($"ElevatorCab_{shaftIndex}");
            root.transform.SetParent(parent, false);

            Shader standard = Shader.Find("Standard");
            Material oakCabMat = new Material(standard)
            {
                name = "Mat_ElevatorOakCab",
                color = new Color(0.76f, 0.62f, 0.45f, 1f)
            };
            oakCabMat.SetFloat(MetallicId, 0.05f);
            oakCabMat.SetFloat(GlossinessId, 0.24f);

            Material brassFrameMat = new Material(standard)
            {
                name = "Mat_ElevatorBrassTrim",
                color = new Color(0.79f, 0.67f, 0.43f, 1f)
            };
            brassFrameMat.SetFloat(MetallicId, 0.48f);
            brassFrameMat.SetFloat(GlossinessId, 0.55f);

            Material ceilingGlowMat = new Material(standard)
            {
                name = "Mat_ElevatorCeilingLight",
                color = new Color(1.0f, 0.94f, 0.82f, 1f)
            };
            ceilingGlowMat.EnableKeyword("_EMISSION");
            ceilingGlowMat.SetColor(EmissionColorId, new Color(1.0f, 0.82f, 0.52f, 1f) * 1.45f);

            // Floor platform
            CreatePlinthBox(root.transform, "CabFloor", new Vector3(0f, 0.06f, 0f), new Vector3(1.55f, 0.12f, 1.55f), oakCabMat);
            // Back & side wainscot walls (cutaway front open toward corridor)
            CreatePlinthBox(root.transform, "CabBackWall", new Vector3(0f, 0.95f, -0.72f), new Vector3(1.55f, 1.75f, 0.08f), oakCabMat);
            CreatePlinthBox(root.transform, "CabWallL", new Vector3(-0.74f, 0.95f, 0f), new Vector3(0.08f, 1.75f, 1.52f), oakCabMat);
            CreatePlinthBox(root.transform, "CabWallR", new Vector3(0.74f, 0.95f, 0f), new Vector3(0.08f, 1.75f, 1.52f), oakCabMat);
            // Brass top rim frame
            CreatePlinthBox(root.transform, "CabTopFrame", new Vector3(0f, 1.84f, 0f), new Vector3(1.62f, 0.07f, 1.62f), brassFrameMat);

            // Warm translucent top light strip
            GameObject lightPanel = CreatePlinthBox(
                root.transform,
                "CabCeilingGlow",
                new Vector3(0f, 1.79f, -0.15f),
                new Vector3(1.18f, 0.04f, 0.85f),
                ceilingGlowMat);
            ceilingGlowRenderer = lightPanel.GetComponent<Renderer>();
            ceilingGlowRenderer.shadowCastingMode = ShadowCastingMode.Off;

            GameObject lightGo = new GameObject("CabWarmLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.55f, 0.10f);
            cabLight = lightGo.AddComponent<Light>();
            cabLight.type = LightType.Point;
            cabLight.range = 3.8f;
            cabLight.color = WardSpatialConstants.WarmAmberLamp;
            cabLight.intensity = 0.45f;
            cabLight.shadows = LightShadows.None;
            cabLight.renderMode = LightRenderMode.ForceVertex;

            return root;
        }

        public static Transform CreateFallbackCharacterVisual(Transform parent, string role, Material residentMat, Material staffMat)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Visual";
            body.transform.SetParent(parent, false);
            body.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            body.transform.localScale = new Vector3(0.42f, 0.62f, 0.42f);
            UnityEngine.Object.Destroy(body.GetComponent<Collider>());
            body.GetComponent<Renderer>().sharedMaterial = role == Role.resident ? residentMat : staffMat;
            return body.transform;
        }

        /// <summary>
        /// Spawns a grounded soft AO contact shadow quad under furniture or characters.
        /// Uses MaterialPropertyBlock so all shadows share a single instanced material.
        /// </summary>
        public static GameObject CreateContactShadowQuad(
            Transform parent,
            string quadName,
            Vector3 localPos,
            Vector2 sizeXZ,
            float roundness,
            float opacity,
            Material sharedContactShadowMat)
        {
            if (parent == null || sharedContactShadowMat == null)
            {
                return null;
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = quadName;
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = localPos;
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            quad.transform.localScale = new Vector3(
                Mathf.Max(0.28f, sizeXZ.x),
                Mathf.Max(0.28f, sizeXZ.y),
                1f);
            SafeDestroy(quad.GetComponent<Collider>());

            Renderer r = quad.GetComponent<Renderer>();
            r.sharedMaterial = sharedContactShadowMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetFloat(ShadowOpacityId, Mathf.Clamp01(opacity));
            mpb.SetFloat(ShadowRoundnessId, Mathf.Clamp(roundness, 0.05f, 1.0f));
            r.SetPropertyBlock(mpb);
            return quad;
        }

        [Serializable]
        private sealed class LookDevMap
        {
            public string default_shader = null;
            public Profile[] rules = null;
        }
        [Serializable]
        private sealed class Profile
        {
            public string shader;
            public string[] match_any;
            public float smoothness, grain, dream_lantern, metallic;
            public Profile(string name,float smooth,float grainValue,float lantern,float metal,params string[] tokens)
            {
                shader = name;
                match_any = tokens;
                smoothness = smooth;
                grain = grainValue;
                dream_lantern = lantern;
                metallic = metal;
            }
        }

        // Serialized scenes from earlier versions have no map reference.
        private static readonly Profile[] DefaultProfiles = {
            new Profile("QingHe/StylizedCanalWater", 0.92f, 0f, 0f, 0f, "CanalWater", "Canal_Water", "Pool_Water", "PondWater", "Pond_Water", "LotusPond", "KoiPond", "ParkPond", "RiverWater", "WaterSurface", "Lotus_Water", "Mat_Water", "Mat_Canal"),
            new Profile("QingHe/InfiniteWhiteCityFog", 0f, 0f, 0f, 0f, "WhiteCity", "AlabasterCity", "CityBlock", "PorcelainCity"),
            new Profile("QingHe/StylizedGouacheLit", .14f, .055f, 0f, 0f, "Moss", "Lawn", "Meadow", "Grass", "Soil", "Ground", "EcoPaver", "TurfCell"),
            new Profile("QingHe/StylizedGouacheLit", .18f, .048f, 0f, 0f, "Plinth", "Courtyard_", "Roof_", "Paver", "Curb", "Sidewalk", "Driveway", "Track", "TerracottaTrack", "Track_Terracotta", "TerracottaSand", "Asphalt", "Boulder", "Rock", "Gravel", "Promenade", "Quay", "Parking", "EstateWall", "Monument", "Medallion", "Turf", "WheelStop"),
            new Profile("QingHe/GlassConservatory", 0f, 0f, 0f, 0f, "CarportSolar", "SolarGlass", "SolarPanel"),
            new Profile("QingHe/StylizedGouacheLit", .58f, .012f, 0f, 0f, "Veh_Gouache", "ParkCar", "GouacheCar", "VisitorCar", "Shuttle", "Sedan", "CarBody", "AutoPaint", "Vehicle_"),
            new Profile("QingHe/StylizedGouacheLit", .14f, .025f, 0f, 0f, "Tire", "Rubber", "CarWheel"),
            new Profile("QingHe/StylizedFoliage", 0f, 0f, 0f, 0f, "Foliage", "Leaf", "Sakura", "Ginkgo", "Willow", "BambooLeaf", "Plant_Foliage", "Flower_", "Shrub", "Bonsai", "Monstera", "Fiddle", "IndoorDeep"),
            new Profile("QingHe/GlassConservatory", 0f, 0f, 0f, 0f, "Glass", "Conservatory", "Skylight", "WindowGlass", "CourtyardRail", "SolarCeladon", "CabinGlass"),
            new Profile("QingHe/DreamRibbon", 0f, 0f, 0f, 0f, "DreamRibbon", "MemoryRibbon"),
            new Profile("QingHe/StylizedGouacheLit", 0.18f, 0.048f, 0.80f, 0f, "Wall_", "Plaster"),
            new Profile("QingHe/StylizedGouacheLit", 0.44f, 0.036f, 0.45f, 0f, "Wood_", "Birch", "Oak", "Walnut", "Cedar"),
            new Profile("QingHe/StylizedGouacheLit", 0.72f, 0.018f, 0.3f, 0f, "Ceramic", "Celadon", "Tile_"),
            new Profile("QingHe/StylizedGouacheLit", 0.94f, 0.005f, 0.15f, 0.92f, "Mirror"),
            new Profile("QingHe/StylizedGouacheLit", 0.7f, 0.012f, 0.2f, 0.78f, "Brass", "Bronze", "Steel", "Metal_"),
            new Profile("QingHe/StylizedGouacheLit", 0.12f, 0.052f, 0.25f, 0f, "Fabric_", "Rug_", "Char_", "Pillow", "Curtain", "Apron"),
            new Profile("QingHe/StylizedGouacheLit", 0.55f, 0.01f, 0.95f, 0f, "Emissive", "Lantern", "Lamp_", "MemoryCard_Glow", "DoorLamp", "Sconce", "Footlight", "CallBell", "Window_WarmGlow", "Taillight", "Headlight"),
        };
        [NonSerialized] private static Profile[] profiles = DefaultProfiles;
        private static string defaultShader = "QingHe/StylizedGouacheLit";
        [NonSerialized] private static TextAsset loadedMap;
        private readonly struct CanonicalMaterialKey : IEquatable<CanonicalMaterialKey>
        {
            private readonly string CleanName;
            private readonly Shader TargetShader;
            private readonly Profile Profile;
            private readonly WardAssetLibrary Library;
            private readonly Texture MainTex;
            private readonly Vector4 MainTexST;
            private readonly Color32 BaseColor;
            private readonly Color32 EmissionColor;
            private readonly byte StandardFlags;

            internal CanonicalMaterialKey(string cleanName, Shader shader, Profile profile, WardAssetLibrary library,
                Texture texture, Vector4 textureST, Color32 baseColor, Color32 emissionColor, byte standardFlags)
            {
                CleanName = cleanName;
                TargetShader = shader;
                Profile = profile;
                Library = library;
                MainTex = texture;
                MainTexST = textureST;
                BaseColor = baseColor;
                EmissionColor = emissionColor;
                StandardFlags = standardFlags;
            }

            public bool Equals(CanonicalMaterialKey other) =>
                string.Equals(CleanName, other.CleanName, StringComparison.Ordinal)
                && TargetShader == other.TargetShader && ReferenceEquals(Profile, other.Profile)
                && Library == other.Library && MainTex == other.MainTex && MainTexST.Equals(other.MainTexST)
                && BaseColor.Equals(other.BaseColor) && EmissionColor.Equals(other.EmissionColor)
                && StandardFlags == other.StandardFlags;

            public override bool Equals(object obj) => obj is CanonicalMaterialKey other && Equals(other);

            public override int GetHashCode()
            {
                var hash = new HashCode();
                hash.Add(CleanName, StringComparer.Ordinal);
                hash.Add(TargetShader);
                hash.Add(Profile);
                hash.Add(Library);
                hash.Add(MainTex);
                hash.Add(MainTexST);
                hash.Add(BaseColor);
                hash.Add(EmissionColor);
                hash.Add(StandardFlags);
                return hash.ToHashCode();
            }
        }

        private const byte StandardGlassObject = 1;
        private const byte StandardLampObject = 2;
        [NonSerialized] private static readonly Dictionary<CanonicalMaterialKey, Material> Remapped =
            new Dictionary<CanonicalMaterialKey, Material>();
        [NonSerialized] private static Material _fallbackCanalWater;

        public static void ConfigureLookDev(TextAsset asset)
        {
            if (!asset || loadedMap == asset) return;
            var map = JsonUtility.FromJson<LookDevMap>(asset.text);
            if (map?.rules == null || map.rules.Length == 0) return;
            profiles = Array.FindAll(map.rules,r => r != null && !string.IsNullOrEmpty(r.shader) && r.match_any != null);
            defaultShader = string.IsNullOrEmpty(map.default_shader) ? "QingHe/StylizedGouacheLit" : map.default_shader;
            loadedMap = asset;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetMappedMaterials()
        {
            foreach (var material in Remapped.Values) if (material != null) UnityEngine.Object.Destroy(material);
            Remapped.Clear();
            if (_fallbackCanalWater) UnityEngine.Object.Destroy(_fallbackCanalWater);
            _fallbackCanalWater = null;
            profiles = DefaultProfiles;
            defaultShader = "QingHe/StylizedGouacheLit";
            loadedMap = null;
        }
        public static void EnsureBuiltInStandardMaterials(GameObject root) => EnsureBuiltInStandardMaterials(root, null);

        public static void EnsureBuiltInStandardMaterials(GameObject root, WardAssetLibrary library)
        {
            if (root == null) return;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; ++i)
                {
                    var source = slots[i];
                    bool isCanalOrPondWater = IsWaterSurfaceSlot(source, renderer);
                    if (isCanalOrPondWater)
                    {
                        Material sharedCanalMat = library != null ? library.CanalWaterMaterial : null;
                        if (sharedCanalMat != null && sharedCanalMat.shader != null && sharedCanalMat.shader.isSupported)
                        {
                            ConfigureInstancing(sharedCanalMat);
                            slots[i] = sharedCanalMat;
                            continue;
                        }
                        Shader canalShader = library != null ? library.StylizedCanalWaterShader : Shader.Find("QingHe/StylizedCanalWater");
                        if (canalShader != null && canalShader.isSupported)
                        {
                            if (!_fallbackCanalWater)
                            {
                                _fallbackCanalWater = new Material(canalShader)
                                {
                                    name = "Mat_QingHeCanalWater_Runtime",
                                    enableInstancing = true
                                };
                            }
                            slots[i] = _fallbackCanalWater;
                            continue;
                        }
                    }

                    bool alreadyMapped = source && source.shader && source.shader.isSupported && source.shader.name.StartsWith("QingHe/", StringComparison.Ordinal);
                    if (alreadyMapped && !source.HasProperty("_MainTex"))
                    {
                        ConfigureInstancing(source);
                        continue;
                    }
                    string sourceName = source ? source.name : "Default";
                    string cleanName = WardAssetLibrary.CleanMaterialName(sourceName);
                    int index = source ? FindProfile(cleanName) : -1;
                    if (index < 0) index = FindProfile(renderer.name);
                    Profile profile = index >= 0 ? profiles[index] : null;
                    Shader shader = alreadyMapped ? source.shader : Shader.Find(profile?.shader ?? defaultShader);
                    if (!shader || !shader.isSupported) shader = Shader.Find("Standard");
                    bool targetHasMainTex = shader.FindPropertyIndex("_MainTex") >= 0;
                    bool sourceHasMainTex = source && source.HasProperty("_MainTex");
                    Texture tex = null;
                    if (targetHasMainTex)
                    {
                        Texture embeddedTex = sourceHasMainTex ? source.GetTexture("_MainTex") : null;
                        Texture sharedTex = library ? library.ResolveMaterialTexture(cleanName) : WardAssetLibrary.LoadEditorMaterialTexture(cleanName);
                        if (!sharedTex && library && source && sourceName != cleanName)
                            sharedTex = library.ResolveMaterialTexture(sourceName);
                        if (!sharedTex && embeddedTex)
                        {
                            string cleanTexName = WardAssetLibrary.CleanMaterialName(embeddedTex.name);
                            sharedTex = library ? library.ResolveMaterialTexture(cleanTexName) : WardAssetLibrary.LoadEditorMaterialTexture(cleanTexName);
                        }
                        tex = sharedTex ? sharedTex : embeddedTex;
                    }

                    Vector2 scale = sourceHasMainTex ? source.mainTextureScale : Vector2.one;
                    Vector2 offset = sourceHasMainTex ? source.mainTextureOffset : Vector2.zero;
                    byte standardFlags = 0;
                    if (shader.name == "Standard")
                    {
                        if (ContainsAnyIgnoreCase(renderer.name, "glass", "windowpane", "glazing")) standardFlags |= StandardGlassObject;
                        if (ContainsAnyIgnoreCase(renderer.name, "lamp", "bulb", "glow", "lantern", "sconce")) standardFlags |= StandardLampObject;
                    }
                    var key = new CanonicalMaterialKey(cleanName.ToLowerInvariant(), shader, profile, library, tex,
                        new Vector4(scale.x, scale.y, offset.x, offset.y),
                        source && source.HasProperty(ColorId) ? source.GetColor(ColorId) : Color.white,
                        source && source.HasProperty(EmissionColorId) ? source.GetColor(EmissionColorId) : Color.black,
                        standardFlags);
                    if (!Remapped.TryGetValue(key, out var material) || !material)
                    {
                        material = source ? new Material(source) : new Material(shader);
                        material.shader = shader;
                        if (source) material.name = source.name;
                        ConfigureInstancing(material);
                        if (!alreadyMapped && profile != null && shader.name == "QingHe/StylizedGouacheLit")
                        {
                            material.SetFloat("_Smoothness", profile.smoothness);
                            material.SetFloat("_Metallic", profile.metallic);
                            material.SetFloat("_GrainStrength", profile.grain);
                            material.SetFloat("_DreamLanternFactor", profile.dream_lantern);
                        }
                        if (shader.name == "QingHe/InfiniteWhiteCityFog" && material.HasProperty("_Color"))
                        {
                            // Keep architectural white-model boulevards pale slate-alabaster (#D5D1CB) rather than dark asphalt,
                            // while crisp crosswalk markings stay pure ivory (#FAF8F4) per Art Bible Sec 3.1.
                            if (ContainsAnyIgnoreCase(material.name, "WhiteCity_Road", "CityRoad"))
                            {
                                material.SetColor("_Color", new Color(0.835f, 0.820f, 0.796f, 1f));
                            }
                            else if (ContainsAnyIgnoreCase(material.name, "WhiteCity_Marking", "Crosswalk"))
                            {
                                material.SetColor("_Color", new Color(0.985f, 0.978f, 0.962f, 1f));
                            }
                        }
                        if (shader.name == "Standard") RefineArchitecturalStandardMaterial(material, standardFlags);
                        if (targetHasMainTex)
                        {
                            if (tex) material.SetTexture("_MainTex", tex);
                            material.mainTextureScale = scale;
                            material.mainTextureOffset = offset;
                            if (shader.name == "QingHe/StylizedFoliage")
                            {
                                material.SetFloat("_Cutoff", .38f);
                                if (tex && tex.name.StartsWith("Tex_Mat_", StringComparison.OrdinalIgnoreCase))
                                    material.SetColor("_Color", Color.white);
                            }
                        }
                        Remapped[key] = material;
                    }
                    slots[i] = material;
                }
                renderer.sharedMaterials = slots;
            }
        }

        internal static void ConfigureInstancing(Material material)
        {
            material.enableInstancing = true;
            if (material.shader.name == "QingHe/StylizedGouacheLit")
                material.SetColor("_LanternGlowColor", new Color(1f, 0.83f, 0.52f, 1f));
        }

        private static int FindProfile(string name)
        {
            for (int i = 0; i < profiles.Length; i++)
                if (ContainsAnyIgnoreCase(name, profiles[i].match_any)) return i;
            return -1;
        }

        public static bool IsWaterSurfaceSlot(Material mat, Renderer renderer)
        {
            string matName = mat != null ? mat.name : string.Empty;
            string objName = renderer != null ? renderer.gameObject.name : string.Empty;
            if (ContainsAnyIgnoreCase(matName, "CanalWater", "Canal_Water", "WhiteCity_River", "ReflectingPool", "Pool_Water", "PondWater", "Pond_Water", "LotusPond", "KoiPond", "ParkPond", "RiverWater", "WaterSurface", "Lotus_Water", "Mat_Water", "Mat_Canal", "CreekWater"))
            {
                return true;
            }
            if (ContainsAnyIgnoreCase(objName, "Canal_WaterSurface", "Campus_NorthLotusPondWater", "NorthLotusPondWater", "LotusPondWater", "Garden_ReflectingPool", "ReflectingPool", "Pool_WaterSurface", "LotusPond_Water", "KoiPond_Water", "NorthPond_Water", "River_WaterSurface", "Pond_WaterSurface", "Creek_Water", "WaterSurface"))
            {
                return true;
            }
            return false;
        }

        private static void RefineArchitecturalStandardMaterial(Material mat, byte standardFlags)
        {
            string matName = mat.name ?? string.Empty;
            bool isMetal = ContainsAnyIgnoreCase(matName, "metal", "brass", "chrome", "steel", "copper", "gold", "silver", "rail");
            bool isGlass = ContainsAnyIgnoreCase(matName, "glass", "window_pane", "glazing", "crystal")
                           || (standardFlags & StandardGlassObject) != 0;
            bool isWater = ContainsAnyIgnoreCase(matName, "water", "pond", "pool", "creek", "river", "canal", "lotus_water");
            bool isLampOrGlow = ContainsAnyIgnoreCase(matName, "lamp", "bulb", "glow", "emissive", "lantern", "sconce", "screen")
                                || (standardFlags & StandardLampObject) != 0;
            bool isCutCap = ContainsAnyIgnoreCase(matName, "cutaway", "wall_top", "wallcap", "section_cap", "slate_top");

            if (isGlass && mat.HasProperty(ColorId))
            {
                Color c = mat.GetColor(ColorId);
                if (c.a > 0.55f)
                {
                    c.a = 0.34f;
                    mat.SetColor(ColorId, c);
                }
                ConfigureStandardTransparent(mat);
                if (mat.HasProperty(GlossinessId)) mat.SetFloat(GlossinessId, 0.82f);
                if (mat.HasProperty(MetallicId)) mat.SetFloat(MetallicId, 0.08f);
            }
            else if (isCutCap)
            {
                if (mat.HasProperty(MetallicId)) mat.SetFloat(MetallicId, 0f);
                if (mat.HasProperty(GlossinessId)) mat.SetFloat(GlossinessId, 0.14f);
            }
            else if (!isMetal && !isWater)
            {
                // Clamp glossy plastic imports into tactile architectural matte/satin finishes
                if (mat.HasProperty(GlossinessId))
                {
                    float g = mat.GetFloat(GlossinessId);
                    if (g > 0.42f)
                    {
                        mat.SetFloat(GlossinessId, Mathf.Min(g, 0.28f));
                    }
                }
                if (mat.HasProperty(MetallicId))
                {
                    float met = mat.GetFloat(MetallicId);
                    if (met > 0.15f)
                    {
                        mat.SetFloat(MetallicId, 0.02f);
                    }
                }
            }

            if (isLampOrGlow && mat.HasProperty(EmissionColorId))
            {
                mat.EnableKeyword("_EMISSION");
            }
        }

        private static void ConfigureStandardTransparent(Material mat)
        {
            if (mat.HasProperty(ModeId)) mat.SetFloat(ModeId, 3f); // Standard Transparent
            if (mat.HasProperty(SrcBlendId)) mat.SetInt(SrcBlendId, (int)BlendMode.One);
            if (mat.HasProperty(DstBlendId)) mat.SetInt(DstBlendId, (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty(ZWriteId)) mat.SetInt(ZWriteId, 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHABLEND_ON");
            mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        private static GameObject CreatePlinthBox(
            Transform parent,
            string boxName,
            Vector3 localPos,
            Vector3 localScale,
            Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = boxName;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPos;
            box.transform.localScale = localScale;
            Renderer r = box.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
            SafeDestroy(box.GetComponent<Collider>());
            return box;
        }

        private static bool ContainsAnyIgnoreCase(string text, params string[] tokens)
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
