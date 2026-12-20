Shader "QingHe/StylizedFoliage"
{
    Properties
    {
        _WallFadeAlpha ("Cutaway / Front-Wall Alpha", Range(0.0, 1.0)) = 1.0
        _Color ("Base Leaf Color", Color) = (0.43, 0.58, 0.41, 1)
        _TipColor ("Sunlit Crown Tip Lift", Color) = (1.0, 0.99, 0.94, 1)
        _ShadowColor ("Canopy Shadow Tint", Color) = (0.24, 0.32, 0.36, 1)
        _MainTex ("Leaf Cluster Albedo & Alpha", 2D) = "white" {}
        [Toggle] _UseAlbedoArray ("Use Albedo Array & UV2 Tint/Slice", Float) = 0
        _AlbedoArray ("Leaf Albedo Array (RGBA)", 2DArray) = "" {}
        _Cutoff ("Alpha Cutoff", Range(0.0, 1.0)) = 0.38

        [Header(Backlit Subsurface Scattering)]
        _SSSColor ("SSS Transmission Color", Color) = (1.0, 0.88, 0.52, 1)
        _SSSStrength ("SSS Strength", Range(0.0, 2.0)) = 0.82
        _SSSPower ("SSS Power", Range(1.0, 8.0)) = 3.2
        _SSSDistortion ("SSS Normal Distortion", Range(0.0, 1.0)) = 0.45

        [Header(Gentle Breeze Sway)]
        _WindStrength ("Wind Sway Amplitude", Float) = 0.085
        _WindSpeed ("Wind Speed", Float) = 1.45
        _WindTurbulence ("Leaf Flutter Frequency", Float) = 2.6

        [Header(Painterly Canopy Volume)]
        _NormalFlatten ("Spherical Canopy Up-Bias", Range(0.0, 1.0)) = 0.48
        _AutumnTint ("Autumn Ginkgo Shift", Color) = (0.91, 0.68, 0.25, 1)
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "IgnoreProjector"="True" }
        Cull Off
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
            #pragma target 3.5

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _UseAlbedoArray;
            UNITY_DECLARE_TEX2DARRAY(_AlbedoArray);
            float _Cutoff;

            fixed4 _TipColor;
            fixed4 _ShadowColor;
            fixed4 _SSSColor;
            float _SSSStrength;
            float _SSSPower;
            float _SSSDistortion;

            float _WindStrength;
            float _WindSpeed;
            float _WindTurbulence;
            float _NormalFlatten;
            fixed4 _AutumnTint;

            // Global uniforms synced by DioramaLightingController, WeatherAtmosphereController & MetropolisEmpathySpectacleController
            float4 _QingHeGlobalShadowTint;
            float4 _QingHeHorizonColor;
            float4 _QingHeFogParams;
            float4 _QingHeWindParams;
            float _QingHeAutumnFactor;
            float _QingHeGlobalWetness;
            float _QingHeDreamscapeBlend;
            float4 _QingHeSanctuaryCenter;
            float _QingHeNightFactor;
            float _QingHeEmpathyWarmth;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _WallFadeAlpha)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 uv2 : TEXCOORD1;
                fixed4 color : COLOR; // R=wind weight, G=cluster phase, B=canopy AO, A=tip blend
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
                float4 arrayTintSlice : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float3 ApplyBreezeSway(float3 worldPos, fixed4 vColor)
            {
                float2 windDir = _QingHeWindParams.xy;
                float windDirLen = length(windDir);
                windDir = windDirLen > 0.001 ? (windDir / windDirLen) : float2(0.82, 0.57);

                float globalStrength = _QingHeWindParams.z > 0.001 ? _QingHeWindParams.z : 1.0;
                float globalSpeed = _QingHeWindParams.w > 0.001 ? _QingHeWindParams.w : 1.0;

                // Protect low roots even if vertex color is default white
                float heightGuard = saturate((worldPos.y - 0.30) * 0.45);
                float weight = vColor.r * heightGuard;
                float phase = vColor.g * 6.28318 + dot(worldPos.xz, float2(0.37, 0.29));
                float t = _Time.y * _WindSpeed * globalSpeed + phase;

                float primaryWave = sin(t) * 0.68 + sin(t * 0.47 + 1.3) * 0.32;
                float flutter = sin(t * _WindTurbulence + worldPos.y * 2.1) * 0.22;
                float amp = _WindStrength * globalStrength * weight;

                worldPos.x += (windDir.x * primaryWave + windDir.y * flutter) * amp;
                worldPos.z += (windDir.y * primaryWave - windDir.x * flutter) * amp;
                worldPos.y += cos(t * 1.15) * amp * 0.22;
                return worldPos;
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                wp = ApplyBreezeSway(wp, v.color);

                o.worldPos = wp;
                o.pos = UnityWorldToClipPos(float4(wp, 1.0));
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);

                // Spherical canopy smoothing: blend outward mesh normal with gentle upward sky normal
                float3 wn = normalize(UnityObjectToWorldNormal(v.normal));
                o.worldNormal = normalize(lerp(wn, float3(0.0, 1.0, 0.0), _NormalFlatten * 0.55));
                o.vColor = v.color;
                o.arrayTintSlice = v.uv2;

                UNITY_TRANSFER_SHADOW(o, v.uv);
                return o;
            }

            void ApplyWallFade(float2 pixelPos)
            {
                float alpha = UNITY_ACCESS_INSTANCED_PROP(Props, _WallFadeAlpha);
                if (alpha >= 0.995) return;
                float2 a = fmod(floor(pixelPos), 2.0);
                float2 b = fmod(floor(pixelPos * 0.5), 2.0);
                float first = 2.0 * abs(a.x - a.y) + a.y;
                float second = 2.0 * abs(b.x - b.y) + b.y;
                clip(alpha - (first * 4.0 + second + 0.5) / 16.0);
            }

            fixed4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                ApplyWallFade(i.pos.xy);

                fixed4 tex = (_UseAlbedoArray > 0.5)
                    ? UNITY_SAMPLE_TEX2DARRAY(_AlbedoArray, float3(i.uv, round(i.arrayTintSlice.w)))
                    : tex2D(_MainTex, i.uv);
                clip(tex.a - _Cutoff);

                fixed4 instColor = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                float3 matTint = (_UseAlbedoArray > 0.5) ? (instColor.rgb * i.arrayTintSlice.rgb) : instColor.rgb;
                float tipBlend = saturate(i.vColor.a * 0.55 + saturate(i.worldNormal.y) * 0.45);
                // Preserve species hue (blush sakura, jade willow/bamboo, golden ginkgo) with gentle sunlit crown lift
                float3 baseTint = matTint * tex.rgb;
                float3 crownLift = saturate(baseTint * 1.18 + float3(0.035, 0.035, 0.015)) * _TipColor.rgb;
                float3 leafBase = lerp(baseTint, crownLift, tipBlend * 0.42);

                // Seasonal Ginkgo Autumn shift
                float autumnT = saturate(_QingHeAutumnFactor);
                leafBase = lerp(leafBase, leafBase * 0.45 + _AutumnTint.rgb * 0.68, autumnT * 0.72);

                // Rain freshness slightly saturates & darkens wet leaves
                leafBase *= lerp(1.0, 0.88, saturate(_QingHeGlobalWetness) * 0.6);

                float canopyAO = lerp(0.52, 1.0, saturate(i.vColor.b));

                float3 N = normalize(i.worldNormal) * (facing >= 0 ? 1.0 : -1.0);
                // Re-soften back-face normal slightly upward so two-sided leaf cards never go pitch black
                N = normalize(lerp(N, float3(0.0, 1.0, 0.0), 0.30));

                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float wrapped = saturate((dot(N, L) + 0.48) / 1.48);
                float lit = smoothstep(0.04, 0.72, wrapped) * lerp(0.32, 1.0, atten);

                float3 globalShadow = _QingHeGlobalShadowTint.a > 0.001
                    ? lerp(_ShadowColor.rgb, _QingHeGlobalShadowTint.rgb, _QingHeGlobalShadowTint.a * 0.65)
                    : _ShadowColor.rgb;
                float3 shAmbient = max(0.0, ShadeSH9(float4(N, 1.0)));

                float3 shadedCol = leafBase * lerp(globalShadow * 1.12, shAmbient * 1.12, 0.48);
                float3 sunlitCol = leafBase * (_LightColor0.rgb * 1.08 + shAmbient * 0.44);
                float3 col = lerp(shadedCol, sunlitCol, lit);
#ifdef VERTEXLIGHT_ON
                float3 poolLights = Shade4PointLights(
                    unity_4LightPosX0, unity_4LightPosY0, unity_4LightPosZ0,
                    unity_LightColor[0].rgb, unity_LightColor[1].rgb,
                    unity_LightColor[2].rgb, unity_LightColor[3].rgb,
                    unity_4LightAtten0, i.worldPos, N);
                col += leafBase * poolLights;
#endif

                // Warm backlit subsurface scattering transmission through painterly sakura/ginkgo leaf clusters
                float3 sssDir = normalize(-L + N * _SSSDistortion);
                float sssDot = pow(saturate(dot(V, sssDir)), _SSSPower);
                float sssMask = sssDot * _SSSStrength * (0.38 + 0.62 * atten) * canopyAO;
                float empathyVitality = 1.0 + saturate(_QingHeEmpathyWarmth) * 0.14;
                col += _SSSColor.rgb * _LightColor0.rgb * leafBase * sssMask * 1.48 * empathyVitality;

                // Gentle sunlit crown watercolor rim halo (makes courtyard sakura & ginkgo sing at Golden Dusk!)
                float crownRim = pow(1.0 - saturate(dot(N, V)), 2.8) * tipBlend * (0.35 + 0.65 * lit);
                col += _TipColor.rgb * leafBase * _LightColor0.rgb * crownRim * 0.34 * empathyVitality;

                // Sanctuary 2700K warm garden lantern up-lighting across the entire V3.6 2.8ha park estate (sakura, ginkgo, willow & bamboo!)
                float sanctuaryDist = length(i.worldPos.xz - _QingHeSanctuaryCenter.xz);
                float parkRadius = max(108.0, _QingHeSanctuaryCenter.w);
                float inCourtyard = 1.0 - smoothstep(parkRadius * 0.80, parkRadius * 1.14, sanctuaryDist);
                float underBounce = saturate(-i.worldNormal.y * 0.45 + 0.55) * smoothstep(9.5, 0.8, i.worldPos.y);
                float lanternWarm = saturate(_QingHeNightFactor * 0.95 + 0.18) * inCourtyard * underBounce * (1.0 - _QingHeDreamscapeBlend * 0.55);
                col += leafBase * float3(1.0, 0.72, 0.34) * lanternWarm * 0.24 * empathyVitality;

                // Soft dreamy silver-indigo sheen during Qoder Dreamscape
                if (_QingHeDreamscapeBlend > 0.001)
                {
                    float rim = pow(1.0 - saturate(dot(N, V)), 2.5);
                    col = lerp(col, col * float3(0.70, 0.84, 1.12) + float3(0.10, 0.16, 0.32) * rim, _QingHeDreamscapeBlend * 0.65);
                }

                col *= canopyAO;

                if (_QingHeFogParams.z > 0.001 && _QingHeHorizonColor.a > 0.001)
                {
                    float dist = length(i.worldPos.xz - _QingHeSanctuaryCenter.xz);
                    float fogT = saturate((dist - _QingHeFogParams.x) / max(1.0, _QingHeFogParams.y - _QingHeFogParams.x));
                    col = lerp(col, _QingHeHorizonColor.rgb, fogT * fogT * _QingHeFogParams.z * 0.65);
                }

                return fixed4(col, 1.0);
            }
            ENDCG
        }

        // Dappled swaying leaf shadow caster
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #pragma target 3.5

            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _UseAlbedoArray;
            UNITY_DECLARE_TEX2DARRAY(_AlbedoArray);
            float _Cutoff;
            float _WindStrength;
            float _WindSpeed;
            float _WindTurbulence;
            float4 _QingHeWindParams;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float, _WallFadeAlpha)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdataShadow
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 uv2 : TEXCOORD1;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
                float3 uv : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2fShadow vertShadow(appdataShadow v)
            {
                v2fShadow o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float2 windDir = _QingHeWindParams.xy;
                float wLen = length(windDir);
                windDir = wLen > 0.001 ? (windDir / wLen) : float2(0.82, 0.57);
                float gStr = _QingHeWindParams.z > 0.001 ? _QingHeWindParams.z : 1.0;
                float gSpd = _QingHeWindParams.w > 0.001 ? _QingHeWindParams.w : 1.0;
                float hGuard = saturate((wp.y - 0.30) * 0.45);
                float phase = v.color.g * 6.28318 + dot(wp.xz, float2(0.37, 0.29));
                float t = _Time.y * _WindSpeed * gSpd + phase;
                float amp = _WindStrength * gStr * v.color.r * hGuard;
                wp.x += windDir.x * sin(t) * amp;
                wp.z += windDir.y * sin(t) * amp;

                // Convert displaced world position back to object space for built-in shadow caster offset
                v.vertex = mul(unity_WorldToObject, float4(wp, 1.0));
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);
                o.uv = float3(TRANSFORM_TEX(v.uv, _MainTex), v.uv2.w);
                return o;
            }

            void ApplyWallFade(float2 pixelPos)
            {
                float alpha = UNITY_ACCESS_INSTANCED_PROP(Props, _WallFadeAlpha);
                if (alpha >= 0.995) return;
                float2 a = fmod(floor(pixelPos), 2.0);
                float2 b = fmod(floor(pixelPos * 0.5), 2.0);
                float first = 2.0 * abs(a.x - a.y) + a.y;
                float second = 2.0 * abs(b.x - b.y) + b.y;
                clip(alpha - (first * 4.0 + second + 0.5) / 16.0);
            }

            float4 fragShadow(v2fShadow i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                ApplyWallFade(i.pos.xy);
                fixed a = (_UseAlbedoArray > 0.5)
                    ? UNITY_SAMPLE_TEX2DARRAY(_AlbedoArray, float3(i.uv.xy, round(i.uv.z))).a
                    : tex2D(_MainTex, i.uv.xy).a;
                clip(a - _Cutoff);
                SHADOW_CASTER_FRAGMENT(i);
            }
            ENDCG
        }
    }

    Fallback Off
}
