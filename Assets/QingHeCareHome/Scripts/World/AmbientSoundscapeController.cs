using System.Collections.Generic;
using QingHeCareHome.Core;
using UnityEngine;

namespace QingHeCareHome.World
{
    /// <summary>
    /// Procedural spatialized ambient soundscape controller for QingHe CareHome V3.0 / V4.0.
    /// Zero external audio asset dependencies: synthesizes 5 seamless looping PCM AudioClip beds
    /// at startup and crossfades smoothly by camera elevation, time of day, weather, and V4.0 mode:
    /// 1. High-elevation white-model metropolis wind & distant city hush
    /// 2. Courtyard birdsong & gentle leaf rustle
    /// 3. Intimate QingHe interior warmth (porcelain tea ceramics & soft social murmur)
    /// 4. Gentle rain patter & skylight droplet shimmer
    /// 5. Nocturnal soft clock pendulum & pentatonic felt-piano / celesta pad (peaks in Qoder Dreamscape)
    /// </summary>
    public sealed class AmbientSoundscapeController : MonoBehaviour
    {
        private const int SampleRate = 22050;

        [SerializeField] private bool _isMuted;
        [Range(0f, 1f)]
        [SerializeField] private float _masterVolume = 0.42f;
        [SerializeField] private float _fadeSpeed = 2.2f;

        private readonly List<AudioClip> _runtimeClips = new List<AudioClip>(6);

        private AudioSource _cityWindSource;
        private AudioSource _courtyardNatureSource;
        private AudioSource _interiorLifeSource;
        private AudioSource _gentleRainSource;
        private AudioSource _nightPianoSource;

        private WeatherPreset _activeWeather = WeatherPreset.Sunny;
        private ExperienceMode _experienceMode = ExperienceMode.Diorama;
        private float _minuteOfDay = 600f;
        private float _cameraElevationMeters = 32f;
        [System.NonSerialized] private bool _initialized;

        private float _targetCityWind;
        private float _targetCourtyardNature;
        private float _targetInteriorLife;
        private float _targetGentleRain;
        private float _targetNightPiano;

        public bool IsMuted => _isMuted;
        public WeatherPreset ActiveWeather => _activeWeather;
        public ExperienceMode ActiveExperienceMode => _experienceMode;

        private void Awake()
        {
            EnsureInitialized();
            RecomputeTargetMix();
        }

        private void Update()
        {
            if (!_initialized) return;
            float step = Time.unscaledDeltaTime * _fadeSpeed;
            float master = _isMuted ? 0f : _masterVolume;

            UpdateSourceVolume(_cityWindSource, _targetCityWind * master, step);
            UpdateSourceVolume(_courtyardNatureSource, _targetCourtyardNature * master, step);
            UpdateSourceVolume(_interiorLifeSource, _targetInteriorLife * master, step);
            UpdateSourceVolume(_gentleRainSource, _targetGentleRain * master, step);
            UpdateSourceVolume(_nightPianoSource, _targetNightPiano * master, step);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _runtimeClips.Count; i++)
            {
                if (_runtimeClips[i] != null)
                {
                    Destroy(_runtimeClips[i]);
                }
            }
            _runtimeClips.Clear();
        }

        public void SetMuted(bool muted)
        {
            _isMuted = muted;
            RecomputeTargetMix();
        }

        public void SetWeather(WeatherPreset preset)
        {
            _activeWeather = preset;
            RecomputeTargetMix();
        }

        public void SetExperienceContext(ExperienceMode mode, float minuteOfDay, float cameraElevationMeters)
        {
            _experienceMode = mode;
            _minuteOfDay = Mathf.Repeat(minuteOfDay, 1440f);
            _cameraElevationMeters = Mathf.Max(0f, cameraElevationMeters);
            RecomputeTargetMix();
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            _cityWindSource = CreateLoopingLayer("Audio_CityWindHush", BuildCityWindClip(5.0f));
            _courtyardNatureSource = CreateLoopingLayer("Audio_CourtyardNature", BuildCourtyardBirdsClip(5.0f));
            _interiorLifeSource = CreateLoopingLayer("Audio_InteriorTeaLife", BuildInteriorTeaClip(5.0f));
            _gentleRainSource = CreateLoopingLayer("Audio_GentleRain", BuildGentleRainClip(4.0f));
            _nightPianoSource = CreateLoopingLayer("Audio_NightPianoPendulum", BuildNightPianoPendulumClip(6.0f));
        }

        private AudioSource CreateLoopingLayer(string layerName, AudioClip clip)
        {
            GameObject go = new GameObject(layerName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;

            if (!Application.isBatchMode)
            {
                src.Play();
            }

            return src;
        }

        private void RecomputeTargetMix()
        {
            float hour = _minuteOfDay / 60f;
            bool isDaytime = hour >= 6.5f && hour < 18.5f;
            float nightFactor = (hour >= 20.0f || hour < 5.5f)
                ? 1.0f
                : (hour >= 18.0f ? Mathf.InverseLerp(18.0f, 20.0f, hour) : (hour < 7.0f ? 1f - Mathf.InverseLerp(5.5f, 7.0f, hour) : 0f));

            // Proximity blend: 0 = high aerial over infinite white city, 1 = intimate courtyard / corridor
            float intimacy = 1f - Mathf.Clamp01(Mathf.InverseLerp(8f, 44f, _cameraElevationMeters));
            if (_experienceMode == ExperienceMode.EmbodiedRoleplay)
            {
                intimacy = 1.0f;
            }

            bool isRain = _activeWeather == WeatherPreset.GentleRain;
            bool isDream = _experienceMode == ExperienceMode.QoderDreamscape;

            _targetCityWind = Mathf.Lerp(0.42f, 0.10f, intimacy) * (isDream ? 0.65f : 1.0f);
            _targetCourtyardNature = (isDaytime && !isRain && !isDream) ? Mathf.Lerp(0.10f, 0.44f, intimacy) : 0.02f;
            _targetInteriorLife = (!isDream) ? Mathf.Lerp(0.05f, 0.48f, intimacy) * Mathf.Lerp(1.0f, 0.25f, nightFactor) : 0.04f;
            _targetGentleRain = isRain && !isDream ? Mathf.Lerp(0.55f, 0.36f, intimacy * 0.4f) : 0f;
            _targetNightPiano = isDream ? 0.62f : (nightFactor * 0.46f + (isRain ? 0.14f : 0f));
        }

        private static void UpdateSourceVolume(AudioSource source, float targetVol, float maxStep)
        {
            if (source == null) return;
            source.volume = Mathf.MoveTowards(source.volume, Mathf.Clamp01(targetVol), maxStep);
        }

        private AudioClip BuildCityWindClip(float seconds)
        {
            int count = Mathf.Max(1024, Mathf.RoundToInt(seconds * SampleRate));
            float[] data = new float[count];
            uint state = 0x41C64E6Du;
            float lp1 = 0f;
            float lp2 = 0f;
            for (int i = 0; i < count; i++)
            {
                float white = NextWhite(ref state);
                lp1 = lp1 * 0.975f + white * 0.025f;
                lp2 = lp2 * 0.992f + lp1 * 0.008f;
                float t = (float)i / SampleRate;
                float breezeSwell = 0.72f + 0.28f * Mathf.Sin(t * (2f * Mathf.PI / seconds));
                data[i] = lp2 * 6.2f * breezeSwell;
            }
            ApplyLoopCrossfade(data, SampleRate / 4);
            return CreateClip("QH_CityWindHush", data);
        }

        private AudioClip BuildCourtyardBirdsClip(float seconds)
        {
            int count = Mathf.Max(1024, Mathf.RoundToInt(seconds * SampleRate));
            float[] data = new float[count];
            uint state = 0x9E3779B9u;
            float leafLp = 0f;

            // Gentle leaf breeze base + 4 airy pentatonic bird chirps spaced musically across the loop
            float[] chirpStarts = { 0.45f, 1.75f, 3.10f, 4.15f };
            float[] chirpBaseHz = { 2350f, 2820f, 2100f, 2640f };

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float white = NextWhite(ref state);
                leafLp = leafLp * 0.92f + white * 0.08f;
                float sample = leafLp * 0.14f;

                for (int c = 0; c < chirpStarts.Length; c++)
                {
                    float dt = t - chirpStarts[c];
                    if (dt > 0f && dt < 0.24f)
                    {
                        float env = Mathf.Sin((dt / 0.24f) * Mathf.PI);
                        env *= env;
                        float freq = chirpBaseHz[c] + 420f * Mathf.Sin(dt * 34f) + dt * 650f;
                        sample += Mathf.Sin(2f * Mathf.PI * freq * dt) * env * 0.09f;
                    }
                }
                data[i] = Mathf.Clamp(sample, -0.8f, 0.8f);
            }
            ApplyLoopCrossfade(data, SampleRate / 5);
            return CreateClip("QH_CourtyardNature", data);
        }

        private AudioClip BuildInteriorTeaClip(float seconds)
        {
            int count = Mathf.Max(1024, Mathf.RoundToInt(seconds * SampleRate));
            float[] data = new float[count];
            uint state = 0x7F4A7C15u;
            float roomLp = 0f;

            // Soft cozy interior room tone + 2 delicate celadon teacup porcelain chimes
            float[] clinkTimes = { 1.15f, 3.65f };
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float white = NextWhite(ref state);
                roomLp = roomLp * 0.965f + white * 0.035f;
                float warmRoom = roomLp * 0.55f * (0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * t / seconds));

                float ceramic = 0f;
                for (int c = 0; c < clinkTimes.Length; c++)
                {
                    float dt = t - clinkTimes[c];
                    if (dt > 0f && dt < 0.42f)
                    {
                        float decay = Mathf.Exp(-dt * 11.5f);
                        ceramic += (Mathf.Sin(2f * Mathf.PI * 1980f * dt) * 0.6f + Mathf.Sin(2f * Mathf.PI * 3310f * dt) * 0.4f) * decay * 0.065f;
                    }
                }
                data[i] = Mathf.Clamp(warmRoom + ceramic, -0.8f, 0.8f);
            }
            ApplyLoopCrossfade(data, SampleRate / 4);
            return CreateClip("QH_InteriorTeaLife", data);
        }

        private AudioClip BuildGentleRainClip(float seconds)
        {
            int count = Mathf.Max(1024, Mathf.RoundToInt(seconds * SampleRate));
            float[] data = new float[count];
            uint state = 0x243F6A88u;
            float lp = 0f;
            float bp = 0f;

            for (int i = 0; i < count; i++)
            {
                float white = NextWhite(ref state);
                lp = lp * 0.84f + white * 0.16f;
                bp = bp * 0.60f + (white - lp) * 0.40f;
                // Delicate skylight droplet sparkle
                float dropSparkle = (NextWhite(ref state) > 0.9965f) ? 0.18f : 0f;
                data[i] = Mathf.Clamp(lp * 0.58f + bp * 0.18f + dropSparkle, -0.85f, 0.85f);
            }
            ApplyLoopCrossfade(data, SampleRate / 4);
            return CreateClip("QH_GentleRain", data);
        }

        private AudioClip BuildNightPianoPendulumClip(float seconds)
        {
            int count = Mathf.Max(1024, Mathf.RoundToInt(seconds * SampleRate));
            float[] data = new float[count];

            // Warm C-major pentatonic felt-piano pad (C4, G4, A4, D5, E5) + hushed wooden pendulum ticks (every 1.0s)
            float[] padFreqs = { 261.63f, 392.00f, 440.00f, 587.33f };
            float[] noteTriggers = { 0.20f, 2.20f, 4.10f };
            float[] noteFreqs = { 523.25f, 659.25f, 587.33f };

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float pad = 0f;
                for (int p = 0; p < padFreqs.Length; p++)
                {
                    float slowLfo = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * (t / seconds) + p * 1.1f);
                    pad += Mathf.Sin(2f * Mathf.PI * padFreqs[p] * t) * slowLfo * 0.045f;
                }

                // Soft felt-piano melody droplets
                float piano = 0f;
                for (int n = 0; n < noteTriggers.Length; n++)
                {
                    float dt = t - noteTriggers[n];
                    if (dt > 0f && dt < 1.85f)
                    {
                        float attack = Mathf.Clamp01(dt / 0.035f);
                        float decay = Mathf.Exp(-dt * 2.1f);
                        float f = noteFreqs[n];
                        piano += (Mathf.Sin(2f * Mathf.PI * f * dt) * 0.72f + Mathf.Sin(2f * Mathf.PI * f * 2f * dt) * 0.18f) * attack * decay * 0.12f;
                    }
                }

                // Gentle grandfather wooden pendulum tick every 1.0s
                float fracSec = t - Mathf.Floor(t);
                float tick = 0f;
                if (fracSec < 0.045f)
                {
                    float tickDecay = Mathf.Exp(-fracSec * 85f);
                    tick = Mathf.Sin(2f * Mathf.PI * 540f * fracSec) * tickDecay * 0.045f;
                }

                data[i] = Mathf.Clamp(pad + piano + tick, -0.85f, 0.85f);
            }
            ApplyLoopCrossfade(data, SampleRate / 3);
            return CreateClip("QH_NightPianoPendulum", data);
        }

        private AudioClip CreateClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            _runtimeClips.Add(clip);
            return clip;
        }

        private static void ApplyLoopCrossfade(float[] samples, int fadeSamples)
        {
            int n = samples.Length;
            int f = Mathf.Min(fadeSamples, n / 4);
            for (int i = 0; i < f; i++)
            {
                float w = (float)i / f;
                float smooth = 0.5f - 0.5f * Mathf.Cos(w * Mathf.PI);
                samples[i] = Mathf.Lerp(samples[n - f + i], samples[i], smooth);
                samples[n - f + i] = samples[i];
            }
        }

        private static float NextWhite(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return ((state & 0xFFFFu) / 32768f) - 1f;
        }
    }
}
