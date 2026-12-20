Shader "QingHe/StylizedCanalWater"
{
    Properties
    {
        [Header(Canal and Courtyard Pond Palette)]
        _ShallowColor ("Shallow Celadon-Teal (Day/Dusk)", Color) = (0.245, 0.498, 0.529, 1)
        _DeepColor ("Deep Canal Slate-Blue (Day/Dusk)", Color) = (0.130, 0.324, 0.415, 1)
        _NightShallowColor ("Night Shallow Indigo-Teal", Color) = (0.095, 0.195, 0.295, 1)
        _NightDeepColor ("Night Deep Cobalt", Color) = (0.045, 0.098, 0.195, 1)
        _ShoreFoamColor ("Shoreline Meniscus Porcelain", Color) = (0.90, 0.93, 0.92, 1)

        [Header(Procedural Micro Wave Ripples)]
        _WaveScale ("Wave Tiling Scale", Float) = 0.56
        _WaveSpeed ("Canal Flow Speed", Float) = 0.40
        _NormalStrength ("Wave Normal Perturbation", Range(0.02, 0.55)) = 0.082
        _FresnelPower ("Fresnel Reflection Power", Range(1.0, 6.0)) = 4.2
        _SunGlintStrength ("Sun Path Sparkle Strength", Range(0.0, 2.5)) = 0.92

        [Header(Sanctuary 2700K Reflections and Canal Geometry)]
        [HDR] _SanctuaryReflectColor ("QingHe 2700K Window Reflection", Color) = (1.48, 0.72, 0.16, 1)
        _SanctuaryReflectStrength ("QingHe Reflection Intensity", Range(0.0, 2.0)) = 0.88
        _CanalZMin ("North Canal South Quay Z (m)", Float) = 68.0
        _CanalZMax ("North Canal North Quay Z (m)", Float) = 88.0
        _ShoreAOStrength ("Quay Contact Shadow AO", Range(0.0, 0.7)) = 0.42
        _ShoreFoamWidth ("Shoreline Meniscus Width (m)", Float) = 0.26

        [Header(Gentle Rain Ripple Rings)]
        _RainAmount ("Local Rain Override", Range(0.0, 1.0)) = 0.0
        _RainRippleScale ("Rain Ripple Density", Float) = 0.75
        _RainRippleStrength ("Rain Ripple Normal Boost", Range(0.0, 1.5)) = 0.85

        [Header(Atmospheric Horizon Melt)]
        _FogStartDist ("Horizon Fog Start (m)", Float) = 170.0
        _FogEndDist ("Horizon Fog End (m)", Float) = 1080.0
        _HorizonColor ("Fallback Horizon Color", Color) = (0.957, 0.804, 0.722, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+5" }
        LOD 220

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            fixed4 _ShallowColor;
            fixed4 _DeepColor;
            fixed4 _NightShallowColor;
            fixed4 _NightDeepColor;
            fixed4 _ShoreFoamColor;

            float _WaveScale;
            float _WaveSpeed;
            float _NormalStrength;
            float _FresnelPower;
            float _SunGlintStrength;

            half4 _SanctuaryReflectColor;
            float _SanctuaryReflectStrength;
            float _CanalZMin;
            float _CanalZMax;
            float _ShoreAOStrength;
            float _ShoreFoamWidth;

            float _RainAmount;
            float _RainRippleScale;
            float _RainRippleStrength;

            float _FogStartDist;
            float _FogEndDist;
            fixed4 _HorizonColor;

            // V3.0 / V4.0 Global uniforms
            float4 _QingHeGlobalShadowTint;
            float4 _QingHeHorizonColor;
            float4 _QingHeFogParams;
            float _QingHeRainAmount;
            float _QingHeGlobalWetness;
            float _QingHeNightFactor;
            float _QingHeDreamscapeBlend;
            float4 _QingHeSanctuaryCenter;

            // V3.5 Global Spectacle uniforms
            float4 _QingHeEmpathyBloomOrigin;
            float _QingHeEmpathyBloomRadius;
            float _QingHeEmpathyWarmth;
            float4 _QingHeEmpathyWaveParams;
            float4 _QingHeEmpathyPaletteA;
            float4 _QingHeEmpathyPaletteB;
            float4 _QingHeLandmarkBeaconPos;
            float4 _QingHeLandmarkBeaconColor;
            float4 _QingHeLandmarkBeaconParams;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                fixed4 vColor : TEXCOORD3;
                UNITY_SHADOW_COORDS(4)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.17);
                return frac(p.x * p.y);
            }

            float2 Hash22(float2 p)
            {
                float n = sin(dot(p, float2(41.0, 289.0)));
                return frac(float2(262144.0, 32768.0) * n);
            }

            float ValueNoise2D(float2 p)
            {
                float2 id = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(id);
                float b = Hash21(id + float2(1.0, 0.0));
                float c = Hash21(id + float2(0.0, 1.0));
                float d = Hash21(id + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Dual-scrolling silky horizontal-elongated micro-wave height field (serene glass-canal feel, zero crumpled foil!)
            float SampleWaveHeight(float2 xz, float t)
            {
                // Stretch along E-W canal axis (x * 0.45) and tighten across N-S (z * 1.45) for crisp painterly horizontal water lines
                float2 aniso = float2(xz.x * 0.46, xz.y * 1.48);
                float2 p1 = aniso * _WaveScale + float2(-t * 0.32, t * 0.10);
                float2 p2 = aniso * (_WaveScale * 1.95) + float2(t * 0.22, -t * 0.24);
                float2 p3 = aniso * (_WaveScale * 3.80) + float2(-t * 0.45, -t * 0.14);

                float w1 = sin(p1.x * 1.10 + p1.y * 2.15 + ValueNoise2D(p1 * 0.55) * 1.35) * 0.44;
                float w2 = cos(p2.x * 1.65 - p2.y * 2.85 + sin(p2.x * 0.75)) * 0.26;
                float w3 = (ValueNoise2D(p3) - 0.5) * 0.16;
                return w1 + w2 + w3;
            }

            // Procedural expanding concentric raindrop ripple rings (3 staggered cellular layers)
            float3 ComputeRainRipples(float2 xz, float t)
            {
                float2 grad = float2(0.0, 0.0);
                float glint = 0.0;

                // Layer 1
                {
                    float2 g = xz * _RainRippleScale;
                    float2 id = floor(g);
                    float2 f = frac(g);
                    float2 rnd = Hash22(id);
                    float life = frac(t * 0.82 + rnd.x);
                    float2 delta = f - (0.22 + 0.56 * rnd);
                    float dist = length(delta);
                    float radius = life * 0.48;
                    float ringDist = dist - radius;
                    float env = (1.0 - life) * exp(-ringDist * ringDist * 145.0) * smoothstep(0.48, 0.05, dist);
                    float wave = sin(ringDist * 42.0) * env;
                    float2 dir = delta / max(0.001, dist);
                    grad += dir * wave;
                    glint += abs(wave);
                }

                // Layer 2 (offset & higher frequency)
                {
                    float2 g = xz * (_RainRippleScale * 1.48) + float2(11.3, 5.7);
                    float2 id = floor(g);
                    float2 f = frac(g);
                    float2 rnd = Hash22(id + 17.1);
                    float life = frac(t * 1.05 + rnd.y);
                    float2 delta = f - (0.20 + 0.60 * rnd);
                    float dist = length(delta);
                    float radius = life * 0.46;
                    float ringDist = dist - radius;
                    float env = (1.0 - life) * exp(-ringDist * ringDist * 165.0) * smoothstep(0.46, 0.04, dist);
                    float wave = sin(ringDist * 46.0) * env;
                    float2 dir = delta / max(0.001, dist);
                    grad += dir * wave * 0.85;
                    glint += abs(wave) * 0.85;
                }

                // Layer 3 (fine misty droplets)
                {
                    float2 g = xz * (_RainRippleScale * 2.15) + float2(-4.9, 21.2);
                    float2 id = floor(g);
                    float2 f = frac(g);
                    float2 rnd = Hash22(id + 43.7);
                    float life = frac(t * 1.28 + rnd.x * 0.73);
                    float2 delta = f - (0.24 + 0.52 * rnd);
                    float dist = length(delta);
                    float radius = life * 0.42;
                    float ringDist = dist - radius;
                    float env = (1.0 - life) * exp(-ringDist * ringDist * 190.0) * smoothstep(0.42, 0.04, dist);
                    float wave = sin(ringDist * 50.0) * env;
                    float2 dir = delta / max(0.001, dist);
                    grad += dir * wave * 0.65;
                    glint += abs(wave) * 0.65;
                }

                return float3(grad.x, grad.y, saturate(glint));
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = normalize(UnityObjectToWorldNormal(v.normal));
                o.vColor = v.color;
                UNITY_TRANSFER_SHADOW(o, v.uv);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                float3 wp = i.worldPos;
                float2 sanctuaryCenter = _QingHeSanctuaryCenter.xz;
                float radialDist = length(wp.xz - sanctuaryCenter);

                float nightT = saturate(_QingHeNightFactor);
                float dreamT = saturate(_QingHeDreamscapeBlend);
                float rainAmt = saturate(max(_RainAmount, _QingHeRainAmount));
                float empathyWarmth = saturate(_QingHeEmpathyWarmth);

                // Unambiguous Sanctuary Ponds (wp.z < 64.0: BOTH inner U-courtyard pool at Z~16.2 AND
                // V3.6 North Waterfront Lotus Koi Pond at X in [-16,+20], Z in [+37,+53]) vs Wide North Urban Canal (wp.z >= 64.0)!
                float isSanctuaryPond = step(wp.z, 64.0);
                float isNorthLotusPond = isSanctuaryPond * step(29.0, wp.z);
                float isInnerCourtPool = isSanctuaryPond * (1.0 - isNorthLotusPond);

                // -----------------------------------------------------------------
                // 1. Procedural Dual-Layer Wave Normal + Expanding Raindrop Ripples
                // -----------------------------------------------------------------
                float t = _Time.y * _WaveSpeed;
                float eps = lerp(0.18, 0.11, isSanctuaryPond);
                float hC = SampleWaveHeight(wp.xz, t);
                float hX = SampleWaveHeight(wp.xz + float2(eps, 0.0), t);
                float hZ = SampleWaveHeight(wp.xz + float2(0.0, eps), t);

                float normalScale = _NormalStrength * lerp(1.0, 0.52, isSanctuaryPond) * (1.0 - smoothstep(260.0, 720.0, radialDist) * 0.55);
                float2 waveGrad = float2(hC - hX, hC - hZ) / eps * normalScale;

                // Gate rain ripples cleanly by (1.0 - dreamT) so rain NEVER leaks into Dreamscape (Shot 11)!
                float rainGlint = 0.0;
                float effRainAmt = rainAmt * (1.0 - dreamT);
                if (effRainAmt > 0.01)
                {
                    float3 rainRip = ComputeRainRipples(wp.xz, _Time.y);
                    float rainFade = 1.0 - smoothstep(140.0, 360.0, radialDist);
                    waveGrad += rainRip.xy * (_RainRippleStrength * effRainAmt * 0.36 * rainFade);
                    rainGlint = rainRip.z * effRainAmt * rainFade;
                }

                float3 N = normalize(float3(waveGrad.x, 1.0, waveGrad.y));
                float3 V = normalize(_WorldSpaceCameraPos.xyz - wp);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 H = normalize(L + V);

                // -----------------------------------------------------------------
                // 2. Analytical Shoreline Depth, Quay Shadow AO & Under-Bridge Shadow
                // -----------------------------------------------------------------
                float bankDist = 4.0;
                float southBankDist = abs(wp.z - _CanalZMin);
                float northBankDist = abs(wp.z - _CanalZMax);
                float depthT = 0.5;
                float underBridgeMask = 0.0;
                float bridgeShadow = 1.0;

                if (isInnerCourtPool > 0.5)
                {
                    // Inner U-Courtyard Reflecting Pool centered around X=10.4, Z=16.2 (~4.7 x 8.5m water)
                    float2 poolDelta = abs(wp.xz - float2(10.4, 16.2));
                    float dx = max(0.0, 2.42 - poolDelta.x);
                    float dz = max(0.0, 4.32 - poolDelta.y);
                    float insidePond = step(poolDelta.x, 3.2) * step(poolDelta.y, 5.2);
                    bankDist = lerp(1.2, min(dx, dz), insidePond);
                    depthT = smoothstep(0.0, 0.95, bankDist);
                }
                else if (isNorthLotusPond > 0.5)
                {
                    // V3.6 Organic Kidney/Lotus Koi Pond: X in [-16,+20], Z in [+37,+53], center~(2.0, 45.0)
                    // Smooth elliptical radial depth prevents any shoreline foam blowout on curved organic edges!
                    float2 lotusNorm = (wp.xz - float2(2.0, 45.0)) / float2(17.6, 7.8);
                    float lotusR = length(lotusNorm);
                    bankDist = max(0.0, (1.02 - lotusR) * 6.5);
                    depthT = smoothstep(1.02, 0.24, lotusR);
                    // Gentle shadow under curved smoked-cedar garden footbridge crossing the pond waist near X~2.0
                    float footBridge = exp(-pow((wp.x - 2.0) / 1.9, 2.0)) * smoothstep(54.0, 48.0, wp.z) * smoothstep(36.0, 42.0, wp.z);
                    underBridgeMask = footBridge * 0.45;
                    bridgeShadow = lerp(1.0, 0.58, underBridgeMask);
                }
                else
                {
                    bankDist = min(southBankDist, northBankDist);
                    depthT = smoothstep(0.0, 5.2, bankDist);

                    // Crisp analytical bridge-deck shadow darkening under V3.6 flat white bridges:
                    // Hero scenic bridges X=-34m, +42m + avenue bridges X=±100m, ±180m, ±276m, ±390m!
                    float bHeroW  = 1.0 - smoothstep(4.2, 6.4, abs(wp.x + 34.0));
                    float bHeroE  = 1.0 - smoothstep(4.2, 6.4, abs(wp.x - 42.0));
                    float bAveW   = 1.0 - smoothstep(4.6, 6.8, abs(wp.x + 100.0));
                    float bAveE   = 1.0 - smoothstep(4.6, 6.8, abs(wp.x - 100.0));
                    float bMidW   = 1.0 - smoothstep(4.6, 6.8, abs(wp.x + 180.0));
                    float bMidE   = 1.0 - smoothstep(4.6, 6.8, abs(wp.x - 180.0));
                    float bOutW   = 1.0 - smoothstep(4.6, 6.8, abs(wp.x + 276.0));
                    float bOutE   = 1.0 - smoothstep(4.6, 6.8, abs(wp.x - 276.0));
                    underBridgeMask = saturate(max(
                        max(max(bHeroW, bHeroE), max(bAveW, bAveE)),
                        max(max(bMidW, bMidE), max(bOutW, bOutE))
                    ));
                    bridgeShadow = lerp(1.0, 0.36, underBridgeMask);
                }

                // Soft stone quay & pond coping contact shadow along edges
                float quayAO = lerp(1.0 - _ShoreAOStrength, 1.0, smoothstep(0.0, lerp(1.95, 0.48, isSanctuaryPond), bankDist));
                // Delicate porcelain waterline contact meniscus ONLY on crisp canal quay / inner pool rim (zero milky blowout on organic lotus pond!)
                float meniscusWidth = lerp(_ShoreFoamWidth, lerp(0.11, 0.08, isNorthLotusPond), isSanctuaryPond);
                float meniscus = (1.0 - smoothstep(0.02, meniscusWidth, bankDist + hC * 0.05))
                               * (0.45 + 0.55 * saturate(0.5 + hC * 1.2))
                               * (1.0 - isNorthLotusPond * 0.65);

                // -----------------------------------------------------------------
                // 3. Base Jewel Celadon-Teal (Canal) / Emerald-Celadon (Sanctuary Ponds)
                // -----------------------------------------------------------------
                float nightDeepT = saturate(max(nightT, dreamT));
                float3 canalShallow = lerp(_ShallowColor.rgb, _NightShallowColor.rgb, nightDeepT);
                float3 canalDeep = lerp(_DeepColor.rgb, _NightDeepColor.rgb, nightDeepT);
                // Sanctuary ponds (Inner Courtyard + North Park Lotus Koi Pond): serene jewel emerald-celadon jade!
                float3 pondShallow = lerp(float3(0.038, 0.205, 0.180), float3(0.008, 0.036, 0.054), nightDeepT);
                float3 pondDeep = lerp(float3(0.012, 0.088, 0.105), float3(0.003, 0.013, 0.030), nightDeepT);

                float3 shallowRgb = lerp(canalShallow, pondShallow, isSanctuaryPond);
                float3 deepRgb = lerp(canalDeep, pondDeep, isSanctuaryPond);
                float3 waterBody = lerp(shallowRgb, deepRgb, depthT);

                // Baseline (cool slate-cerulean) vs Direction A (richer jewel celadon) canal undertone contrast
                float3 baselineCoolShift = lerp(float3(0.84, 0.94, 1.08), float3(1.0, 1.0, 1.0), smoothstep(0.12, 0.55, empathyWarmth));
                waterBody *= lerp(baselineCoolShift, float3(1.0, 1.0, 1.0), isSanctuaryPond);

                // Subtle shallow caustic dapples near stone banks & lotus pond boulders
                float caustic = pow(saturate(0.5 + 0.5 * sin(wp.x * 1.6 + wp.z * 1.9 + t * 2.0) * cos(wp.x * 2.1 - wp.z * 1.4 - t * 1.6)), 3.2);
                waterBody += shallowRgb * caustic * (1.0 - depthT) * (1.0 - nightDeepT * 0.78) * lerp(0.18, 0.15, isSanctuaryPond);

                // Real Unity directional shadows cast onto water surface (trees, QingHe, bridges, pergolas)
                UNITY_LIGHT_ATTENUATION(atten, i, wp);
                float shadowTerm = lerp(0.56, 1.0, atten);
                float3 shadowTint = _QingHeGlobalShadowTint.a > 0.001 ? _QingHeGlobalShadowTint.rgb : float3(0.14, 0.13, 0.32);
                waterBody *= lerp(shadowTint * 1.55 + 0.18, float3(1.0, 1.0, 1.0), shadowTerm) * quayAO * bridgeShadow;

                // -----------------------------------------------------------------
                // 4. Luminous Stylized Reflections (Deep Jewel Water + Warm Park Lanterns
                //    + Crisp 2700K Sanctuary Window Strokes + Bridge Reflection Cutoff!)
                // -----------------------------------------------------------------
                float NdotV = saturate(dot(N, V));
                float fresnel = pow(1.0 - NdotV, _FresnelPower);

                float3 horizonRgb = _QingHeHorizonColor.a > 0.001 ? _QingHeHorizonColor.rgb : _HorizonColor.rgb;
                float3 zenithSky = lerp(float3(0.06, 0.18, 0.28), float3(0.006, 0.014, 0.042), nightDeepT);
                float3 skyRefl = lerp(zenithSky, horizonRgb * lerp(0.68, 0.76, nightDeepT), saturate(fresnel * 1.35 + 0.22));
                float sunWarmth = saturate((_LightColor0.r - _LightColor0.b) * 1.5);
                float duskMask = saturate(sunWarmth * (1.0 - nightT * 0.5) + smoothstep(0.15, 0.50, nightT) * (1.0 - smoothstep(0.60, 0.90, nightT)));

                float reflOccl = lerp(1.0, 0.22, underBridgeMask);
                float3 col = lerp(waterBody, skyRefl, saturate(fresnel * lerp(0.62, 0.38, isSanctuaryPond)) * reflOccl);

                // SIGNATURE NORTH STAR REFLECTION 1: Sanctuary Ponds vs Wide North Urban Canal
                float reflStrength = _SanctuaryReflectStrength * saturate(0.45 + duskMask * 0.62 + nightDeepT * 0.92 + rainAmt * 0.25 + empathyWarmth * 0.28);
                if (isSanctuaryPond > 0.5)
                {
                    // Warm golden shimmer from courtyard windows, waterside tea pergolas & garden lanterns + soft sakura/willow blush!
                    float rippleShimmer = pow(saturate(0.5 + 0.5 * sin(wp.x * 3.2 + wp.z * 6.4 + waveGrad.x * 8.0 + t * 1.55)), 3.0);
                    float3 pondWarm = _SanctuaryReflectColor.rgb * (0.06 + 0.22 * rippleShimmer) * reflStrength * (0.28 + 0.72 * fresnel) * reflOccl;
                    float blossomRefl = isNorthLotusPond > 0.5
                        ? (0.5 + 0.5 * sin(wp.x * 0.35 + wp.z * 0.28)) * (1.0 - depthT * 0.65)
                        : smoothstep(14.5, 19.5, wp.z) * smoothstep(12.8, 8.2, wp.x);
                    float3 gardenCanopyTint = lerp(float3(0.86, 0.52, 0.58), float3(0.76, 0.64, 0.24), saturate(0.5 + 0.5 * sin(wp.x * 0.22)));
                    col += pondWarm * 0.45 + gardenCanopyTint * blossomRefl * 0.085 * (1.0 - nightDeepT * 0.72);
                }
                else
                {
                    // V3.6 North Urban Canal (Z in [+68,+88]):
                    // (a) Subtle warm 2700K park-lantern & cantilevered boardwalk shoreline reflections across the 184m park front (|X|<90m)
                    float inParkFrontX = 1.0 - smoothstep(84.0, 95.0, abs(wp.x));
                    float lanternCols = pow(saturate(0.5 + 0.5 * cos((wp.x + waveGrad.x * 3.2) * 0.56)), 4.0);
                    float shoreLanternZ = exp(-southBankDist * 0.22) * smoothstep(0.0, 0.55, southBankDist);
                    float lanternStrokes = pow(saturate(0.5 + 0.5 * sin(wp.z * 6.4 + waveGrad.y * 18.0 - t * 1.45)), 3.6);
                    float parkLanternRefl = inParkFrontX * lanternCols * shoreLanternZ * (0.35 + 0.65 * lanternStrokes);

                    // (b) Crisp separated vertical 2700K golden window-bay reflections from QingHe's luminous 4-story hearth (|X|<42m)
                    float inSanctuaryX = 1.0 - smoothstep(35.0, 43.0, abs(wp.x));
                    float wingMask = saturate(
                        (1.0 - smoothstep(5.5, 9.5, abs(abs(wp.x) - 28.5))) * 1.00 +
                        (1.0 - smoothstep(11.0, 18.0, abs(wp.x))) * 0.85
                    );
                    float zReach = exp(-southBankDist * 0.125) * smoothstep(0.0, 0.75, southBankDist);
                    float distortedX = wp.x + waveGrad.x * 3.8;
                    float bayCol = pow(saturate(0.5 + 0.5 * cos(distortedX * 1.15)), 2.8);
                    float horizStroke = pow(saturate(0.5 + 0.5 * sin(wp.z * 5.2 + waveGrad.y * 16.0 - t * 1.35)), 3.8);
                    float fineGlint = pow(saturate(0.5 + 0.5 * sin(wp.z * 9.8 + waveGrad.y * 24.0 + sin(wp.x * 0.85) * 1.4)), 5.2);
                    float windowRefl = inSanctuaryX * wingMask * zReach * bayCol * (0.34 * horizStroke + 0.66 * fineGlint);

                    float3 richAmber = lerp(float3(1.25, 0.50, 0.08), _SanctuaryReflectColor.rgb, saturate(fineGlint * 0.85 + 0.20));
                    col += richAmber * (windowRefl * 0.70 + parkLanternRefl * 0.62) * reflStrength * reflOccl;

                    // SIGNATURE NORTH STAR REFLECTION 2: South Bank Colored Park Trees (|X|<92) vs Fluffy Ivory White City Trees!
                    float bankReflBand = exp(-bankDist * 0.54);
                    float treeRowWave = pow(saturate(0.5 + 0.5 * sin((wp.x + waveGrad.x * 2.8) * 0.62)), 1.6);
                    float onSouthParkBank = step(southBankDist, northBankDist) * (1.0 - smoothstep(86.0, 94.0, abs(wp.x)));

                    float3 ivoryTreeRefl = lerp(float3(0.84, 0.82, 0.84), horizonRgb * 0.68, nightDeepT * 0.74);
                    float bloomDistTrees = length(wp.xz - _QingHeEmpathyBloomOrigin.xz);
                    float treeBloom = (1.0 - smoothstep(_QingHeEmpathyBloomRadius - 32.0, _QingHeEmpathyBloomRadius + 20.0, bloomDistTrees)) * empathyWarmth;
                    float3 palA = _QingHeEmpathyPaletteA.a > 0.001 ? _QingHeEmpathyPaletteA.rgb : float3(0.905, 0.479, 0.552);
                    float3 palB = _QingHeEmpathyPaletteB.a > 0.001 ? _QingHeEmpathyPaletteB.rgb : float3(0.888, 0.552, 0.127);
                    float3 warmTreeRefl = lerp(palA, palB, 0.5 + 0.5 * sin(wp.x * 0.19));
                    ivoryTreeRefl = lerp(ivoryTreeRefl, warmTreeRefl, treeBloom * 0.75);

                    // Lush colored South Park foliage reflection (willow jade + golden ginkgo + sakura blush)
                    float3 parkFoliageRefl = lerp(float3(0.16, 0.34, 0.18), float3(0.68, 0.46, 0.14), saturate(0.5 + 0.5 * sin(wp.x * 0.14)))
                                           * lerp(1.0, 0.28, nightDeepT);
                    float3 bankTreeRefl = lerp(ivoryTreeRefl, parkFoliageRefl, onSouthParkBank);
                    col = lerp(col, bankTreeRefl, bankReflBand * treeRowWave * 0.20 * reflOccl * (1.0 - nightDeepT * 0.50));
                }

                // SIGNATURE NORTH STAR REFLECTION 3: Crisp Anisotropic Golden Dusk Sun Path Glitter
                float specPower = lerp(135.0, 58.0, rainAmt);
                float sunSpec = pow(saturate(dot(N, H)), specPower) * _SunGlintStrength * atten * reflOccl;
                float broadGlint = pow(saturate(dot(N, H)), 24.0) * 0.09 * _SunGlintStrength * atten * reflOccl;
                col += _LightColor0.rgb * (sunSpec * 0.90 + broadGlint) * (1.0 - nightDeepT * 0.58);

                // Raindrop expanding ring specular catchlights
                if (rainGlint > 0.005)
                {
                    float3 rainSparkleCol = lerp(float3(0.86, 0.93, 1.0), _SanctuaryReflectColor.rgb * 0.78, 0.32 + 0.35 * nightDeepT);
                    col += rainSparkleCol * rainGlint * (0.28 + 0.44 * fresnel) * reflOccl;
                }

                // -----------------------------------------------------------------
                // 5. SPECTACLE 1 & 2 RESPONSES ON CANAL WATER
                // -----------------------------------------------------------------
                // Chromatic Empathy Bloom: warm golden-celadon water awakening + vivid organic rose-gold wavefront!
                if ((empathyWarmth > 0.005 || _QingHeEmpathyWaveParams.z > 0.005) && isSanctuaryPond < 0.5)
                {
                    float bloomDist = length(wp.xz - _QingHeEmpathyBloomOrigin.xz);
                    float washi = ValueNoise2D(wp.xz * 0.048) * 20.0 - 10.0;
                    float organicDist = bloomDist + washi;
                    float bloomRadius = max(68.0, _QingHeEmpathyBloomRadius);
                    float insideBloom = (1.0 - smoothstep(bloomRadius - 32.0, bloomRadius + 20.0, organicDist)) * empathyWarmth;

                    float3 palA = _QingHeEmpathyPaletteA.a > 0.001 ? _QingHeEmpathyPaletteA.rgb : float3(0.905, 0.479, 0.552);
                    float3 palB = _QingHeEmpathyPaletteB.a > 0.001 ? _QingHeEmpathyPaletteB.rgb : float3(0.888, 0.552, 0.127);

                    // Rich golden-celadon luminous reflection warmth inside Direction A Empathy Bloom (dramatic 12a vs 12b!)
                    float goldenRipple = 0.52 + 0.48 * sin(wp.z * 4.5 + waveGrad.y * 14.0 - t * 1.2);
                    col += lerp(palB, _SanctuaryReflectColor.rgb, 0.42) * insideBloom * (0.16 + 0.24 * fresnel) * goldenRipple * reflOccl;

                    // Clearly readable organic rose-gold watercolor wavefront ribbons gliding across the visible canal & outer ring!
                    float fDelta = (organicDist - bloomRadius) / 14.0;
                    float primaryWave = exp(-fDelta * fDelta) * empathyWarmth * smoothstep(86.0, 112.0, bloomRadius);

                    float secRad = _QingHeEmpathyWaveParams.x;
                    float secW = max(5.0, _QingHeEmpathyWaveParams.y > 0.5 ? _QingHeEmpathyWaveParams.y : 12.0);
                    float secInt = saturate(_QingHeEmpathyWaveParams.z);
                    float sDelta = (organicDist - secRad) / secW;
                    float secWave = exp(-sDelta * sDelta) * secInt * step(8.0, secRad);

                    // Inner canal-crossing harmonic washi watercolor crest (sweeps visibly across Z in [68,88] & bridges in 12b!)
                    float innerCrestRad = max(86.0, secRad * 0.45);
                    float iDelta = (organicDist - innerCrestRad) / 11.0;
                    float innerWave = exp(-iDelta * iDelta) * empathyWarmth * saturate(secInt + 0.65) * smoothstep(120.0, 180.0, bloomRadius);

                    float waveShimmer = (0.78 + 0.52 * abs(waveGrad.x + waveGrad.y) * 5.0);
                    col += lerp(palA, palB, 0.46) * saturate(primaryWave * 0.95 + secWave * 1.15 + innerWave * 0.85) * waveShimmer * 1.10 * reflOccl;
                }

                // Past-Life Landmark Beacon vertical golden reflection column in the canal!
                float beaconInt = max(_QingHeLandmarkBeaconColor.a, _QingHeLandmarkBeaconParams.x);
                if (_QingHeLandmarkBeaconPos.w > 0.5 && beaconInt > 0.005 && isSanctuaryPond < 0.5)
                {
                    float dxBeacon = abs((wp.x + waveGrad.x * 5.0) - _QingHeLandmarkBeaconPos.x);
                    float colWidth = max(5.5, _QingHeLandmarkBeaconPos.w * 0.65);
                    float beaconColMask = exp(-(dxBeacon * dxBeacon) / (colWidth * colWidth * 0.52));
                    float rippleBreak = pow(saturate(0.5 + 0.5 * sin(wp.z * 4.2 + waveGrad.y * 18.0 - t * 2.0)), 2.2);
                    float3 beaconRgb = (_QingHeLandmarkBeaconColor.r + _QingHeLandmarkBeaconColor.g + _QingHeLandmarkBeaconColor.b) > 0.01
                        ? _QingHeLandmarkBeaconColor.rgb
                        : float3(2.05, 1.12, 0.32);
                    col += beaconRgb * beaconColMask * rippleBreak * beaconInt * 0.52 * reflOccl;
                }

                // Delicate shoreline porcelain meniscus highlight (restrained on sanctuary ponds!)
                float3 foamTint = lerp(_ShoreFoamColor.rgb * (0.42 + 0.58 * _LightColor0.rgb), horizonRgb * 0.65, nightDeepT * 0.65);
                col = lerp(col, foamTint, meniscus * lerp(0.28, 0.14, isSanctuaryPond) * reflOccl);

                // Dreamscape silky liquid-obsidian moonlight sheen (ZERO regular sin*cos dot grid!)
                if (dreamT > 0.001)
                {
                    float silkSheen = pow(saturate(0.5 + 0.5 * sin(wp.z * 2.6 + waveGrad.y * 10.0 - t * 0.9)), 3.0) * fresnel;
                    col += float3(0.18, 0.32, 0.62) * silkSheen * dreamT * 0.24 * reflOccl;
                }

                // -----------------------------------------------------------------
                // 6. Seamless Infinite Distance Atmospheric Horizon Melt
                // -----------------------------------------------------------------
                float fogStart = _QingHeFogParams.x > 0.1 ? _QingHeFogParams.x : _FogStartDist;
                float fogEnd = _QingHeFogParams.y > fogStart ? _QingHeFogParams.y : _FogEndDist;
                float fogDensity = _QingHeFogParams.z > 0.001 ? _QingHeFogParams.z : 1.0;

                float distT = saturate((radialDist - fogStart) / max(1.0, fogEnd - fogStart));
                float finalFog = saturate(smoothstep(0.0, 1.0, distT) * fogDensity);
                finalFog = max(finalFog, smoothstep(fogEnd * 0.76, fogEnd, radialDist));
                col = lerp(col, horizonRgb, finalFog);

                return fixed4(col, 1.0);
            }
            ENDCG
        }

        // Depth/ShadowCaster pass required by Built-in RP cascaded screen-space directional shadows
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "UnityCG.cginc"

            struct appdataShadow
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2fShadow vertShadow(appdataShadow v)
            {
                v2fShadow o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);
                return o;
            }

            float4 fragShadow(v2fShadow i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                SHADOW_CASTER_FRAGMENT(i);
            }
            ENDCG
        }
    }

    Fallback Off
}
