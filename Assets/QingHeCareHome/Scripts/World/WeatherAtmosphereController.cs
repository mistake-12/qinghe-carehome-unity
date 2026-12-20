using System;
using System.Collections.Generic;
using QingHeCareHome.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Built-in RP V3.0 / V4.0 poetic weather & living sanctuary micro-atmosphere controller.
    /// Drives:
    /// - Weather presets: Sunny (sparse cherry petals), GentleRain (slanted rain streaks & splash mist),
    ///   MorningMist (drifting courtyard pearl ground vapor), GinkgoAutumn (spiraling golden ginkgo leaves).
    /// - V4.0 Qoder Dreamscape stardust / memory fireflies.
    /// - Restrained living sanctuary micro-particles: 1F open-kitchen steam, courtyard tea wisps,
    ///   and 4F sunlit glass conservatory floating dust motes.
    /// - Real-time global wind uniform (_QingHeWindParams) synchronizing QingHe/StylizedFoliage breeze sway.
    /// Zero external texture dependencies; all procedural particle textures & materials disposed cleanly.
    /// </summary>
    public sealed class WeatherAtmosphereController : MonoBehaviour
    {
        private static readonly int GlobalWindParamsId = Shader.PropertyToID("_QingHeWindParams");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private DioramaLightingController _lightingController;
        [SerializeField] private WeatherPreset _activeWeather = WeatherPreset.Sunny;
        [SerializeField] private bool _enableLivingMicroParticles = true;

        public event Action<WeatherPreset> OnWeatherChanged;

        [NonSerialized] private readonly List<Texture2D> _runtimeTextures = new List<Texture2D>(8);
        [NonSerialized] private readonly List<Material> _runtimeMaterials = new List<Material>(8);

        [NonSerialized] private Transform _particlesRoot;
        [NonSerialized] private ParticleSystem _rainStreaksPs;
        [NonSerialized] private ParticleSystem _rainMistPs;
        [NonSerialized] private ParticleSystem _morningMistPs;
        [NonSerialized] private ParticleSystem _autumnGinkgoPs;
        [NonSerialized] private ParticleSystem _cherryPetalPs;
        [NonSerialized] private ParticleSystem _kitchenSteamPs;
        [NonSerialized] private ParticleSystem _teaSteamPs;
        [NonSerialized] private ParticleSystem _conservatoryMotesPs;
        [NonSerialized] private ParticleSystem _dreamFirefliesPs;

        private Bounds _footprintBounds = new Bounds(new Vector3(0f, 6.4f, 1.0f), new Vector3(72f, 12.8f, 52f));
        private float _roofY = 12.8f;
        private bool _isDreamscape;
        [System.NonSerialized] private bool _initialized;

        public WeatherPreset ActiveWeather => _activeWeather;
        public bool IsDreamscapeAtmosphere => _isDreamscape;

        private void Awake()
        {
            EnsureInitialized();
            ApplyAtmosphereState(false);
        }

        private void OnEnable()
        {
            if (_initialized) return;
            EnsureInitialized();
            ApplyAtmosphereState(false);
        }

        private void Update()
        {
            UpdateGlobalBreezeUniform();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _runtimeMaterials.Count; i++)
            {
                if (_runtimeMaterials[i] != null)
                {
                    Destroy(_runtimeMaterials[i]);
                }
            }
            _runtimeMaterials.Clear();

            for (int i = 0; i < _runtimeTextures.Count; i++)
            {
                if (_runtimeTextures[i] != null)
                {
                    Destroy(_runtimeTextures[i]);
                }
            }
            _runtimeTextures.Clear();
        }

        public void SetLightingController(DioramaLightingController lightingController)
        {
            _lightingController = lightingController;
            if (_lightingController != null)
            {
                _lightingController.SetWeatherMood(_activeWeather);
                _lightingController.SetDreamscapeMode(_isDreamscape, _isDreamscape ? 1f : 0f);
            }
        }

        public void ConfigureSanctuaryBounds(Bounds footprintBounds, float roofY = 12.8f)
        {
            _footprintBounds = footprintBounds;
            _roofY = Mathf.Max(6.4f, roofY);
            if (_initialized)
            {
                RepositionEmitterAnchors();
            }
        }

        public void SetWeather(WeatherPreset preset)
        {
            EnsureInitialized();
            bool changed = _activeWeather != preset;
            _activeWeather = preset;
            ApplyAtmosphereState(true);
            if (changed)
            {
                OnWeatherChanged?.Invoke(_activeWeather);
            }
        }

        public void SetDreamscapeAtmosphere(bool active)
        {
            EnsureInitialized();
            _isDreamscape = active;
            ApplyAtmosphereState(true);
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            if (_lightingController == null)
            {
                _lightingController = FindObjectOfType<DioramaLightingController>();
            }

            Transform staleRoot = transform.Find("WeatherAtmosphereParticles");
            if (staleRoot)
            {
                staleRoot.gameObject.SetActive(false);
                WardLayoutBuilder.SafeDestroy(staleRoot.gameObject);
            }
            GameObject rootGo = new GameObject("WeatherAtmosphereParticles");
            rootGo.transform.SetParent(transform, false);
            _particlesRoot = rootGo.transform;

            Material softDiscMat = CreateParticleMaterial(CreateSoftRadialTexture(64, 2.2f), false, new Color(1f, 1f, 1f, 1f));
            Material additiveGlowMat = CreateParticleMaterial(CreateSoftRadialTexture(64, 2.8f), true, new Color(1f, 1f, 1f, 1f));
            Material rainStreakMat = CreateParticleMaterial(CreateRainStreakTexture(16, 64), false, new Color(0.88f, 0.94f, 1.00f, 0.78f));
            Material ginkgoLeafMat = CreateParticleMaterial(CreateGinkgoFanTexture(64), false, new Color(0.95f, 0.78f, 0.34f, 0.92f));
            Material sakuraPetalMat = CreateParticleMaterial(CreatePetalTexture(48), false, new Color(0.96f, 0.80f, 0.82f, 0.86f));

            _rainStreaksPs = BuildRainStreaksSystem(rainStreakMat);
            _rainMistPs = BuildRainMistSystem(softDiscMat);
            _morningMistPs = BuildMorningMistSystem(softDiscMat);
            _autumnGinkgoPs = BuildGinkgoLeavesSystem(ginkgoLeafMat);
            _cherryPetalPs = BuildCherryPetalsSystem(sakuraPetalMat);
            _kitchenSteamPs = BuildKitchenSteamSystem(softDiscMat);
            _teaSteamPs = BuildTeaSteamSystem(softDiscMat);
            _conservatoryMotesPs = BuildConservatoryMotesSystem(additiveGlowMat);
            _dreamFirefliesPs = BuildDreamFirefliesSystem(additiveGlowMat);

            RepositionEmitterAnchors();
            UpdateGlobalBreezeUniform();
        }

        private void ApplyAtmosphereState(bool syncLighting)
        {
            if (syncLighting && _lightingController != null)
            {
                _lightingController.SetWeatherMood(_activeWeather);
                _lightingController.SetDreamscapeMode(_isDreamscape, _isDreamscape ? 1f : 0f);
            }

            bool isRain = _activeWeather == WeatherPreset.GentleRain && !_isDreamscape;
            bool isMist = _activeWeather == WeatherPreset.MorningMist && !_isDreamscape;
            bool isAutumn = _activeWeather == WeatherPreset.GinkgoAutumn && !_isDreamscape;
            bool isSunny = _activeWeather == WeatherPreset.Sunny && !_isDreamscape;

            SetSystemActive(_rainStreaksPs, isRain);
            SetSystemActive(_rainMistPs, isRain);
            SetSystemActive(_morningMistPs, isMist);
            SetSystemActive(_autumnGinkgoPs, isAutumn);
            SetSystemActive(_cherryPetalPs, isSunny && _enableLivingMicroParticles);

            SetSystemActive(_kitchenSteamPs, _enableLivingMicroParticles && !_isDreamscape);
            SetSystemActive(_teaSteamPs, _enableLivingMicroParticles && !_isDreamscape);
            SetSystemActive(_conservatoryMotesPs, _enableLivingMicroParticles && !isRain);
            SetSystemActive(_dreamFirefliesPs, _isDreamscape);

            UpdateGlobalBreezeUniform();
        }

        private void UpdateGlobalBreezeUniform()
        {
            float baseStrength;
            float baseSpeed;
            if (_isDreamscape)
            {
                baseStrength = 0.55f;
                baseSpeed = 0.68f;
            }
            else
            {
                switch (_activeWeather)
                {
                    case WeatherPreset.GentleRain:
                        baseStrength = 1.42f;
                        baseSpeed = 1.28f;
                        break;
                    case WeatherPreset.MorningMist:
                        baseStrength = 0.48f;
                        baseSpeed = 0.72f;
                        break;
                    case WeatherPreset.GinkgoAutumn:
                        baseStrength = 1.24f;
                        baseSpeed = 1.15f;
                        break;
                    default:
                        baseStrength = 0.80f;
                        baseSpeed = 0.95f;
                        break;
                }
            }

            float t = Time.time;
            float gust = 1.0f + 0.18f * Mathf.Sin(t * 0.42f) + 0.08f * Mathf.Sin(t * 1.13f);
            float dirAngle = 0.58f + 0.12f * Mathf.Sin(t * 0.19f);
            Shader.SetGlobalVector(
                GlobalWindParamsId,
                new Vector4(Mathf.Cos(dirAngle), Mathf.Sin(dirAngle), baseStrength * gust, baseSpeed));
        }

        private void RepositionEmitterAnchors()
        {
            Vector3 c = _footprintBounds.center;
            float spanX = Mathf.Max(48f, _footprintBounds.size.x);
            float spanZ = Mathf.Max(36f, _footprintBounds.size.z);

            if (_rainStreaksPs != null)
            {
                _rainStreaksPs.transform.localPosition = new Vector3(c.x, _roofY + 28f, c.z + 12f);
            }
            if (_rainMistPs != null)
            {
                _rainMistPs.transform.localPosition = new Vector3(c.x, 1.2f, c.z + spanZ * 0.12f);
            }
            if (_morningMistPs != null)
            {
                _morningMistPs.transform.localPosition = new Vector3(c.x, 1.4f, c.z + spanZ * 0.18f);
            }
            if (_autumnGinkgoPs != null)
            {
                _autumnGinkgoPs.transform.localPosition = new Vector3(c.x, _roofY + 2.5f, c.z + 2f);
            }
            if (_cherryPetalPs != null)
            {
                _cherryPetalPs.transform.localPosition = new Vector3(c.x, 7.2f, c.z + spanZ * 0.14f);
            }
            if (_kitchenSteamPs != null)
            {
                // 1F NE Open Commercial Kitchen [30.6..36.0] x [17.0..27.0]
                _kitchenSteamPs.transform.localPosition = new Vector3(c.x + spanX * 0.46f, 1.65f, c.z + spanZ * 0.40f);
            }
            if (_teaSteamPs != null)
            {
                // Courtyard tea pergola & atrium tea tables
                _teaSteamPs.transform.localPosition = new Vector3(c.x, 1.15f, c.z - spanZ * 0.18f);
            }
            if (_conservatoryMotesPs != null)
            {
                // 4F Sunlit Glass Conservatory Solarium (Y = 9.6..13.6m, Z ∈ [-13.4, -6.2])
                _conservatoryMotesPs.transform.localPosition = new Vector3(c.x, _roofY - 1.3f, c.z - spanZ * 0.21f);
            }
            if (_dreamFirefliesPs != null)
            {
                _dreamFirefliesPs.transform.localPosition = new Vector3(c.x, 4.5f, c.z);
            }
        }

        private ParticleSystem CreateBaseParticleSystem(string psName, Material mat, int maxParticles)
        {
            GameObject go = new GameObject(psName);
            go.transform.SetParent(_particlesRoot, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.prewarm = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;

            ParticleSystemRenderer renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowRoll = true;
            return ps;
        }

        private ParticleSystem BuildRainStreaksSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("GentleRain_Streaks", mat, 3200);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.7f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(22f, 28f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.11f, 0.22f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.86f, 0.92f, 0.99f, 0.56f),
                new Color(0.95f, 0.98f, 1.00f, 0.76f));
            main.gravityModifier = 0.08f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 1850f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(245f, 6f, 225f);
            shape.rotation = new Vector3(90f, 0f, 0f);

            ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(2.4f);
            vel.y = new ParticleSystem.MinMaxCurve(-2.0f);
            vel.z = new ParticleSystem.MinMaxCurve(1.1f);

            ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 14.5f;
            r.velocityScale = 0.052f;
            return ps;
        }

        private ParticleSystem BuildRainMistSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("GentleRain_Mist", mat, 70);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 7.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
            main.startSize = new ParticleSystem.MinMaxCurve(6.5f, 12.0f);
            main.startColor = new Color(0.82f, 0.86f, 0.90f, 0.10f);

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 8f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(68f, 1.6f, 52f);

            ConfigureSoftFadeAlpha(ps, 0.14f);
            return ps;
        }

        private ParticleSystem BuildMorningMistSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("MorningMist_Vapor", mat, 80);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7.0f, 12.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(8.5f, 16.0f);
            main.startColor = new Color(0.95f, 0.94f, 0.91f, 0.15f);

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 7.5f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(56f, 1.8f, 44f);

            ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            vel.y = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            vel.z = new ParticleSystem.MinMaxCurve(0.10f, 0.30f);

            ConfigureSoftFadeAlpha(ps, 0.18f);
            return ps;
        }

        private ParticleSystem BuildGinkgoLeavesSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("Autumn_GinkgoLeaves", mat, 180);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.5f, 10.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.20f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.42f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.95f, 0.78f, 0.30f, 0.94f),
                new Color(0.88f, 0.58f, 0.24f, 0.90f));
            main.gravityModifier = 0.045f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 18f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(72f, 3.0f, 54f);

            ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            vel.y = new ParticleSystem.MinMaxCurve(-1.25f, -0.75f);
            vel.z = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.55f;
            noise.frequency = 0.45f;
            noise.scrollSpeed = 0.35f;

            ConfigureSoftFadeAlpha(ps, 0.92f);
            return ps;
        }

        private ParticleSystem BuildCherryPetalsSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("Sunny_CherryPetals", mat, 75);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6.0f, 9.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.38f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.96f, 0.80f, 0.82f, 0.85f),
                new Color(0.99f, 0.92f, 0.92f, 0.78f));

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 5.5f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(44f, 3.5f, 34f);

            ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.75f, -0.40f);
            vel.z = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.40f;
            noise.frequency = 0.50f;

            ConfigureSoftFadeAlpha(ps, 0.85f);
            return ps;
        }

        private ParticleSystem BuildKitchenSteamSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("Living_KitchenSteam", mat, 32);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.85f);
            main.startColor = new Color(1.00f, 0.97f, 0.92f, 0.16f);

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 5.0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.8f, 0.3f, 3.6f);

            ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);
            vel.y = new ParticleSystem.MinMaxCurve(0.35f, 0.55f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);

            ConfigureSoftFadeAlpha(ps, 0.16f);
            return ps;
        }

        private ParticleSystem BuildTeaSteamSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("Living_TeaSteam", mat, 24);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.startColor = new Color(0.99f, 0.96f, 0.90f, 0.14f);

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 3.5f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(14f, 0.2f, 3.5f);

            ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);
            vel.y = new ParticleSystem.MinMaxCurve(0.22f, 0.36f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.04f, 0.04f);

            ConfigureSoftFadeAlpha(ps, 0.14f);
            return ps;
        }

        private ParticleSystem BuildConservatoryMotesSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("Living_ConservatoryDustMotes", mat, 90);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.0f, 9.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.92f, 0.70f, 0.48f),
                new Color(1.00f, 0.98f, 0.88f, 0.32f));

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 11f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(36f, 2.6f, 5.8f);

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.18f;
            noise.frequency = 0.35f;

            ConfigureSoftFadeAlpha(ps, 0.48f);
            return ps;
        }

        private ParticleSystem BuildDreamFirefliesSystem(Material mat)
        {
            ParticleSystem ps = CreateBaseParticleSystem("Dreamscape_Fireflies", mat, 160);
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.5f, 10.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.55f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.38f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.00f, 0.82f, 0.42f, 0.88f), // Gold trust motes
                new Color(0.45f, 0.72f, 1.00f, 0.78f)); // Cobalt reflection motes

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 20f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(76f, 8.0f, 56f);

            ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            vel.y = new ParticleSystem.MinMaxCurve(0.45f, 1.05f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.42f;
            noise.frequency = 0.35f;

            ConfigureSoftFadeAlpha(ps, 0.90f);
            return ps;
        }

        private static void ConfigureSoftFadeAlpha(ParticleSystem ps, float peakAlpha)
        {
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(peakAlpha, 0.22f),
                    new GradientAlphaKey(peakAlpha * 0.85f, 0.75f),
                    new GradientAlphaKey(0f, 1f)
                });
            col.color = new ParticleSystem.MinMaxGradient(grad);
        }

        private static void SetSystemActive(ParticleSystem ps, bool active)
        {
            if (ps == null) return;
            if (active)
            {
                if (!ps.isPlaying) ps.Play(true);
            }
            else
            {
                if (ps.isPlaying || ps.particleCount > 0)
                {
                    ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        private Material CreateParticleMaterial(Texture2D tex, bool additive, Color tint)
        {
            Shader shader = Shader.Find(additive ? "Legacy Shaders/Particles/Additive" : "Particles/Standard Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            Material mat = new Material(shader) { name = $"Mat_WeatherParticle_{_runtimeMaterials.Count}" };
            if (mat.HasProperty(MainTexId)) mat.SetTexture(MainTexId, tex);
            if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, tint);

            if (!additive && mat.HasProperty("_Mode"))
            {
                // Standard Unlit Fade/Transparent setup
                mat.SetFloat("_Mode", 2f);
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.renderQueue = 3000;
            }

            _runtimeMaterials.Add(mat);
            return mat;
        }

        private Texture2D CreateSoftRadialTexture(int size, float falloffPow)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    float a = Mathf.Pow(d, falloffPow);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            _runtimeTextures.Add(tex);
            return tex;
        }

        private Texture2D CreateRainStreakTexture(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = (float)y / (height - 1);
                float vFade = Mathf.Sin(v * Mathf.PI) * Mathf.Lerp(0.4f, 1.0f, v);
                for (int x = 0; x < width; x++)
                {
                    float u = ((float)x / (width - 1)) * 2f - 1f;
                    float uFade = Mathf.Exp(-u * u * 5.0f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(uFade * vFade));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            _runtimeTextures.Add(tex);
            return tex;
        }

        private Texture2D CreateGinkgoFanTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (float)y / (size - 1);
                for (int x = 0; x < size; x++)
                {
                    float u = ((float)x / (size - 1)) * 2f - 1f;
                    // Fan wedge centered near bottom stem (0, 0.14) with delicate top center notch
                    float px = u;
                    float py = v - 0.14f;
                    float r = Mathf.Sqrt(px * px + py * py);
                    float ang = Mathf.Atan2(Mathf.Abs(px), Mathf.Max(0.0001f, py));
                    float notch = 1.0f - 0.16f * Mathf.Exp(-ang * ang * 26.0f);
                    float inFan = py > 0f && ang < 0.98f && r < 0.78f * notch ? 1f : 0f;
                    float stem = (Mathf.Abs(u) < 0.045f && v < 0.22f && v > 0.04f) ? 1f : 0f;
                    float alpha = Mathf.Clamp01(Mathf.Max(inFan, stem));
                    float shade = Mathf.Lerp(0.84f, 1.05f, v);
                    pixels[y * size + x] = new Color(shade, shade * 0.96f, shade * 0.84f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            _runtimeTextures.Add(tex);
            return tex;
        }

        private Texture2D CreatePetalTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = ((float)y / (size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float u = ((float)x / (size - 1)) * 2f - 1f;
                    float ellipse = (u * u) / 0.42f + (v * v) / 0.78f;
                    float notch = v > 0.45f ? Mathf.Exp(-u * u * 35f) * 0.25f : 0f;
                    float alpha = Mathf.Clamp01((1.0f - (ellipse + notch)) * 4.0f);
                    pixels[y * size + x] = new Color(1f, 0.95f, 0.96f, alpha);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            _runtimeTextures.Add(tex);
            return tex;
        }
    }
}
