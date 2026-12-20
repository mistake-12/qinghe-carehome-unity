Shader "QingHe/StylizedGouacheLit"
{
    Properties
    {
        _Color ("Base Color", Color) = (0.94, 0.91, 0.86, 1)
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        [NoScaleOffset] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0.0, 2.0)) = 0.65

        [Header(Ceramic and Cedar Finish)]
        [Toggle] _UseVertexAlbedo ("Use Vertex Albedo & UV2 Surface", Float) = 0
        [Toggle] _UseAlbedoArray ("Use Albedo Array & UV3 Slice", Float) = 0
        _AlbedoArray ("Albedo Array (RGB)", 2DArray) = "" {}
        _Smoothness ("Smoothness", Range(0.0, 1.0)) = 0.28
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.0
        _SpecularTint ("Specular Tint", Color) = (1.0, 0.96, 0.90, 1)

        [Header(Painterly Gouache Shading)]
        _ShadowColor ("Local Shadow Tint", Color) = (0.42, 0.37, 0.45, 1)
        _ShadowWrap ("Diffuse Wrap", Range(0.0, 0.6)) = 0.24
        _ShadowStep ("Shadow Softness", Range(0.05, 1.0)) = 0.58
        _GrainStrength ("Gouache Paper Grain", Range(0.0, 0.25)) = 0.045
        _GrainScale ("Grain Scale", Float) = 6.5
        _AOStrength ("Vertex AO Strength", Range(0.0, 1.0)) = 0.65

        [Header(Grazing Ceramic Rim)]
        _RimColor ("Rim Color", Color) = (1.0, 0.94, 0.84, 1)
        _RimPower ("Rim Power", Range(1.0, 8.0)) = 3.6
        _RimStrength ("Rim Strength", Range(0.0, 1.0)) = 0.16

        [Header(Emission)]
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionMap ("Emission Map", 2D) = "white" {}

        [Header(Weather Cutaway and V4 Dreamscape)]
        _Wetness ("Local Wetness Override", Range(0.0, 1.0)) = 0.0
        _WallFadeAlpha ("Cutaway / Front-Wall Alpha", Range(0.0, 1.0)) = 1.0
        _DreamLanternFactor ("Dream Paper-Lantern Sensitivity", Range(0.0, 1.0)) = 0.65
        [HDR] _LanternGlowColor ("Dream Lantern Glow", Color) = (1.0, 0.78, 0.44, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 250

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
            sampler2D _BumpMap;
            float _BumpScale;
            sampler2D _EmissionMap;

            float _UseVertexAlbedo;
            float _UseAlbedoArray;
            UNITY_DECLARE_TEX2DARRAY(_AlbedoArray);
            float _Smoothness;
            float _Metallic;
            fixed4 _SpecularTint;

            fixed4 _ShadowColor;
            float _ShadowWrap;
            float _ShadowStep;
            float _GrainStrength;
            float _GrainScale;
            float _AOStrength;

            fixed4 _RimColor;
            float _RimPower;
            float _RimStrength;

            float _Wetness;
            float _DreamLanternFactor;
            half4 _LanternGlowColor;

            // Global uniforms synchronized by DioramaLightingController, WeatherAtmosphereController & MetropolisEmpathySpectacleController
            float4 _QingHeGlobalShadowTint;
            float4 _QingHeHorizonColor;
            float4 _QingHeFogParams;
            float _QingHeGlobalWetness;
            float _QingHeNightFactor;
            float _QingHeDreamscapeBlend;
            float4 _QingHeSanctuaryCenter;
            float _QingHeEmpathyWarmth;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(half4, _EmissionColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _WallFadeAlpha)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float2 uv : TEXCOORD0;
                float4 uv2 : TEXCOORD1;
                float2 uv3 : TEXCOORD2;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                float3 worldTangent : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                fixed4 vColor : TEXCOORD5;
                float4 screenPos : TEXCOORD6;
                UNITY_SHADOW_COORDS(7)
                float4 surfaceData : TEXCOORD8;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // Screen-door 4x4 Bayer dither for artifact-free Sims front-wall drop & Dreamscape paper translucency
            float Bayer4x4(float2 pixelPos)
            {
                int2 p = int2(fmod(abs(pixelPos), 4.0));
                int idx = p.y * 4 + p.x;
                static const float m[16] = {
                    0.0625, 0.5625, 0.1875, 0.6875,
                    0.8125, 0.3125, 0.9375, 0.4375,
                    0.2500, 0.7500, 0.1250, 0.6250,
                    1.0000, 0.5000, 0.8750, 0.3750
                };
                return m[idx];
            }

            // Soft world-space gouache & lime-plaster micro-grain
            float GouacheGrain(float3 wp, float scale)
            {
                float3 p = wp * scale;
                float n1 = sin(p.x * 1.73 + sin(p.z * 2.11 + p.y * 1.37));
                float n2 = cos(p.y * 3.17 - sin(p.x * 2.63 - p.z * 1.91));
                float n3 = sin((p.x + p.z) * 5.2 + p.y * 4.1);
                return (n1 * 0.45 + n2 * 0.35 + n3 * 0.20);
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = float3(TRANSFORM_TEX(v.uv, _MainTex), v.uv3.x);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;

                float3 wn = UnityObjectToWorldNormal(v.normal);
                float3 wt = UnityObjectToWorldDir(v.tangent.xyz);
                float signBit = v.tangent.w * unity_WorldTransformParams.w;
                o.worldNormal = normalize(wn);
                o.worldTangent = normalize(wt);
                o.worldBitangent = normalize(cross(o.worldNormal, o.worldTangent) * signBit);
                o.vColor = v.color;
                o.surfaceData = v.uv2;
                o.screenPos = ComputeScreenPos(o.pos);

                UNITY_TRANSFER_SHADOW(o, v.uv);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                float wallAlpha = UNITY_ACCESS_INSTANCED_PROP(Props, _WallFadeAlpha);
                float dreamBlend = saturate(_QingHeDreamscapeBlend) * (_UseVertexAlbedo > 0.5 ? i.surfaceData.w : _DreamLanternFactor);

                // Bayer 4x4 screen-door dither ONLY for Sims cutaway / floor sectioning — NEVER polka-dot Dreamscape!
                if (wallAlpha < 0.995)
                {
                    float2 screenUV = i.screenPos.xy / max(0.0001, i.screenPos.w);
                    float2 pixelPos = screenUV * _ScreenParams.xy;
                    clip(wallAlpha - Bayer4x4(pixelPos));
                }

                fixed4 instColor = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                fixed4 texCol = (_UseAlbedoArray > 0.5)
                    ? UNITY_SAMPLE_TEX2DARRAY(_AlbedoArray, float3(i.uv.xy, round(i.uv.z)))
                    : tex2D(_MainTex, i.uv.xy);
                float3 albedo = texCol.rgb * instColor.rgb;
                if (_UseVertexAlbedo > 0.5) albedo *= i.vColor.rgb;
                float metallic = _UseVertexAlbedo > 0.5 ? i.surfaceData.y : _Metallic;
                float baseSmoothness = _UseVertexAlbedo > 0.5 ? i.surfaceData.x : _Smoothness;

                // Tactile gouache / handcrafted plaster micro-grain
                float grain = GouacheGrain(i.worldPos, _GrainScale) * (_UseVertexAlbedo > 0.5 ? i.surfaceData.z : _GrainStrength);
                albedo = saturate(albedo * (1.0 + grain));

                // Baked vertex AO + soft floor-junction grounding crease
                float vAo = _UseVertexAlbedo > 0.5 ? saturate(i.vColor.a) : saturate(dot(i.vColor.rgb, float3(0.3333, 0.3334, 0.3333)));
                float floorMod = frac(max(0.0, i.worldPos.y) / 3.20);
                float floorSeamAo = lerp(0.91, 1.0, smoothstep(0.0, 0.08, floorMod));
                float ao = lerp(1.0, vAo, _AOStrength) * floorSeamAo;

                // Normal map perturbation
                float3 nMap = UnpackScaleNormal(tex2D(_BumpMap, i.uv.xy), _BumpScale);
                float3 N = normalize(
                    i.worldTangent * nMap.x +
                    i.worldBitangent * nMap.y +
                    i.worldNormal * nMap.z
                );
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 H = normalize(L + V);

                // Rain wetness subtly deepens wood/stone and raises satin sheen on upward-facing exteriors
                float wetness = saturate(max(_Wetness, _QingHeGlobalWetness * saturate(N.y * 0.85 + 0.25)));
                albedo *= lerp(1.0, 0.84, wetness * 0.7);
                float smoothness = saturate(lerp(baseSmoothness, max(baseSmoothness, 0.76), wetness * 0.75));

                // Painterly wrapped diffuse + unity real soft shadows
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float rawNdotL = dot(N, L);
                float wrapped = saturate((rawNdotL + _ShadowWrap) / (1.0 + _ShadowWrap));
                float litBand = smoothstep(0.0, max(0.05, _ShadowStep), wrapped) * atten;

                // Blend local shadow tint with global atmospheric shadow script (plum-grey / twilight violet / cobalt)
                float3 globalShadow = _QingHeGlobalShadowTint.a > 0.001
                    ? lerp(_ShadowColor.rgb, _QingHeGlobalShadowTint.rgb, _QingHeGlobalShadowTint.a)
                    : _ShadowColor.rgb;

                // Ambient SH9 from DioramaLightingController Trilight
                float3 shAmbient = max(0.0, ShadeSH9(float4(N, 1.0)));

                // Luminous shaded base: keep QingHe 2.8ha sanctuary estate limestone warm against cool lavender-periwinkle outer city shadows
                float sanctuaryDistPre = length(i.worldPos.xz - _QingHeSanctuaryCenter.xz);
                float parkRadius = max(108.0, _QingHeSanctuaryCenter.w);
                float insideSanctuaryPre = 1.0 - smoothstep(parkRadius * 0.78, parkRadius * 1.12, sanctuaryDistPre);
                float shWeight = _QingHeGlobalShadowTint.a > 0.001 ? lerp(0.46, 0.54, saturate(_QingHeNightFactor)) : 0.58;
                float3 warmSanctuaryShadow = lerp(globalShadow * 1.18, float3(0.48, 0.41, 0.45), insideSanctuaryPre * 0.26 * (1.0 - saturate(_QingHeNightFactor)));
                float3 shadowColor = albedo * lerp(warmSanctuaryShadow, shAmbient * 1.04, shWeight);
                float3 directDiffuse = albedo * _LightColor0.rgb * (1.0 - metallic * 0.65);
                float3 litCol = lerp(shadowColor, directDiffuse + shAmbient * albedo * 0.42, litBand);

                // Restrained smoked-cedar & honey-oak timber richness (calm on rooftop pergolas y>12m so undersides stay natural!)
                float woodWarmth = saturate((albedo.r - albedo.b) * 2.2) * (1.0 - metallic) * saturate(albedo.r * 1.3);
                float rooftopCalm = lerp(1.0, 0.45, smoothstep(12.2, 13.4, i.worldPos.y));
                float timberBoost = woodWarmth * (0.065 + 0.045 * saturate(_QingHeEmpathyWarmth)) * (0.35 + 0.65 * litBand) * rooftopCalm;
                litCol *= float3(1.0 + timberBoost * 0.85, 1.0 + timberBoost * 0.35, 1.0 - timberBoost * 0.35);

                // Soft ceramic / cedar / brushed brass specular highlight
                float specPower = exp2(2.0 + smoothness * 7.5);
                float NdotH = saturate(dot(N, H));
                float specNorm = (specPower + 2.0) * 0.048;
                float specTerm = pow(NdotH, specPower) * specNorm * lerp(0.18, 0.94, smoothness);
                float3 specColor = lerp(_SpecularTint.rgb * 0.48, albedo, metallic);
                float3 specContrib = specColor * _LightColor0.rgb * specTerm * litBand;

                // Soft grazing rim sheen (catches edges of ceramics, smoked cedar louvers, oak chamfers & textiles)
                float fresnel = pow(1.0 - saturate(dot(N, V)), _RimPower);
                float rimMask = fresnel * _RimStrength * (0.38 + 0.62 * litBand);
                float3 rimContrib = _RimColor.rgb * _LightColor0.rgb * rimMask * (0.58 + woodWarmth * 0.28);

                // Subtle 2700K sanctuary hearth & garden lantern bounce across QingHe 2.8ha estate during Dusk/Night
                float sanctuaryDist = length(i.worldPos.xz - _QingHeSanctuaryCenter.xz);
                float insideSanctuary = 1.0 - smoothstep(parkRadius * 0.78, parkRadius * 1.12, sanctuaryDist);
                float hearthSpill = saturate(_QingHeNightFactor) * insideSanctuary * smoothstep(14.5, 0.5, i.worldPos.y)
                                  * (0.045 + 0.030 * saturate(_QingHeEmpathyWarmth)) * (1.0 - _QingHeDreamscapeBlend * 0.6);
                litCol += albedo * float3(1.0, 0.66, 0.30) * hearthSpill;

                #ifdef VERTEXLIGHT_ON
                float3 poolLights = Shade4PointLights(
                    unity_4LightPosX0, unity_4LightPosY0, unity_4LightPosZ0,
                    unity_LightColor[0].rgb, unity_LightColor[1].rgb,
                    unity_LightColor[2].rgb, unity_LightColor[3].rgb,
                    unity_4LightAtten0, i.worldPos, N);
                float roofRollVertex = smoothstep(12.2, 13.2, i.worldPos.y);
                poolLights = lerp(poolLights, poolLights / (1.0 + poolLights * 0.68), roofRollVertex * 0.85);
                litCol += albedo * (1.0 - metallic * 0.65) * poolLights;
                #endif

                // Emissive (lanterns, bedside cue cards, warm window lamps)
                half4 instEmissive = UNITY_ACCESS_INSTANCED_PROP(Props, _EmissionColor);
                float3 emission = tex2D(_EmissionMap, i.uv.xy).rgb * instEmissive.rgb;

                // V4.0 Qoder Dreamscape: silky smooth translucent paper-lantern vertical walls vs serene indigo roof/ground
                if (_QingHeDreamscapeBlend > 0.001)
                {
                    float verticalWall = saturate(1.0 - abs(N.y) * 1.35);
                    float wallLantern = dreamBlend * verticalWall;
                    float edgeFresnel = pow(1.0 - saturate(dot(N, V)), 2.3);
                    float floorGlowBand = lerp(0.55, 1.0, sin(frac(max(0.0, i.worldPos.y) / 3.20) * 3.14159));

                    // Calm horizontal roofs, plinths & courtyard slabs into deep velvety cobalt-indigo
                    float3 indigoNight = litCol * float3(0.46, 0.56, 0.92);
                    litCol = lerp(litCol, indigoNight, saturate(_QingHeDreamscapeBlend) * lerp(0.78, 0.42, wallLantern));

                    // Soft warm honey-washi paper-lantern luminance strictly on architectural walls
                    float warmPaper = (0.24 * floorGlowBand + 0.42 * edgeFresnel) * wallLantern;
                    emission += _LanternGlowColor.rgb * warmPaper * 0.48;
                }

                float3 finalCol = (litCol + specContrib + rimContrib) * ao + emission;

                // Gentle atmospheric horizon veil for outer sanctuary edges
                if (_QingHeFogParams.z > 0.001 && _QingHeHorizonColor.a > 0.001)
                {
                    float dist = length(i.worldPos.xz - _QingHeSanctuaryCenter.xz);
                    float fogT = saturate((dist - _QingHeFogParams.x) / max(1.0, _QingHeFogParams.y - _QingHeFogParams.x));
                    fogT = fogT * fogT * _QingHeFogParams.z * 0.65;
                    finalCol = lerp(finalCol, _QingHeHorizonColor.rgb, fogT);
                }

                return fixed4(finalCol, 1.0);
            }
            ENDCG
        }

        // Additional 2700K point & bedside lamp lights
        Pass
        {
            Name "FORWARD_ADD"
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off

            CGPROGRAM
            #pragma vertex vertAdd
            #pragma fragment fragAdd
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_instancing
            #pragma target 3.5

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _UseVertexAlbedo;
            float _UseAlbedoArray;
            UNITY_DECLARE_TEX2DARRAY(_AlbedoArray);
            float _Smoothness;
            float _Metallic;
            fixed4 _SpecularTint;
            float _ShadowWrap;
            float _AOStrength;
            float _Wetness;
            float _DreamLanternFactor;

            float _QingHeGlobalWetness;
            float _QingHeDreamscapeBlend;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _WallFadeAlpha)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdataAdd
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 uv2 : TEXCOORD1;
                float2 uv3 : TEXCOORD2;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fAdd
            {
                float4 pos : SV_POSITION;
                float3 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
                fixed4 vColor : TEXCOORD3;
                float4 screenPos : TEXCOORD4;
                UNITY_LIGHTING_COORDS(5, 6)
                float4 surfaceData : TEXCOORD7;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Bayer4x4Add(float2 pixelPos)
            {
                int2 p = int2(fmod(abs(pixelPos), 4.0));
                int idx = p.y * 4 + p.x;
                static const float m[16] = {
                    0.0625, 0.5625, 0.1875, 0.6875,
                    0.8125, 0.3125, 0.9375, 0.4375,
                    0.2500, 0.7500, 0.1250, 0.6250,
                    1.0000, 0.5000, 0.8750, 0.3750
                };
                return m[idx];
            }

            v2fAdd vertAdd(appdataAdd v)
            {
                v2fAdd o;
                UNITY_INITIALIZE_OUTPUT(v2fAdd, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = float3(TRANSFORM_TEX(v.uv, _MainTex), v.uv3.x);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = normalize(UnityObjectToWorldNormal(v.normal));
                o.vColor = v.color;
                o.surfaceData = v.uv2;
                o.screenPos = ComputeScreenPos(o.pos);
                UNITY_TRANSFER_LIGHTING(o, v.uv);
                return o;
            }

            fixed4 fragAdd(v2fAdd i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                float wallAlpha = UNITY_ACCESS_INSTANCED_PROP(Props, _WallFadeAlpha);
                if (wallAlpha < 0.995)
                {
                    float2 screenUV = i.screenPos.xy / max(0.0001, i.screenPos.w);
                    clip(wallAlpha - Bayer4x4Add(screenUV * _ScreenParams.xy));
                }

                fixed4 instColor = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                fixed4 texColAdd = (_UseAlbedoArray > 0.5)
                    ? UNITY_SAMPLE_TEX2DARRAY(_AlbedoArray, float3(i.uv.xy, round(i.uv.z)))
                    : tex2D(_MainTex, i.uv.xy);
                float3 albedo = texColAdd.rgb * instColor.rgb;
                if (_UseVertexAlbedo > 0.5) albedo *= i.vColor.rgb;
                float metallic = _UseVertexAlbedo > 0.5 ? i.surfaceData.y : _Metallic;
                float baseSmoothness = _UseVertexAlbedo > 0.5 ? i.surfaceData.x : _Smoothness;
                float vAo = _UseVertexAlbedo > 0.5 ? saturate(i.vColor.a) : saturate(dot(i.vColor.rgb, float3(0.3333, 0.3334, 0.3333)));
                float ao = lerp(1.0, vAo, _AOStrength);

                float3 N = normalize(i.worldNormal);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                #ifdef USING_DIRECTIONAL_LIGHT
                    float3 L = normalize(_WorldSpaceLightPos0.xyz);
                #else
                    float3 L = normalize(_WorldSpaceLightPos0.xyz - i.worldPos);
                #endif
                float3 H = normalize(L + V);

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float ndotl = saturate((dot(N, L) + _ShadowWrap * 0.65) / (1.0 + _ShadowWrap * 0.65));

                float wetness = saturate(max(_Wetness, _QingHeGlobalWetness * saturate(N.y * 0.85 + 0.25)));
                float smoothness = saturate(lerp(baseSmoothness, max(baseSmoothness, 0.76), wetness * 0.75));
                float specPower = exp2(2.0 + smoothness * 7.5);
                float specTerm = pow(saturate(dot(N, H)), specPower) * (specPower + 2.0) * 0.035 * smoothness;

                float3 diffuse = albedo * (1.0 - metallic * 0.65) * ndotl;
                float3 spec = lerp(_SpecularTint.rgb * 0.4, albedo, metallic) * specTerm * ndotl;
                float3 col = (diffuse + spec) * _LightColor0.rgb * atten * ao;
                // Softly tame intense additive orange hotspots on high rooftop pergola undersides (y > 12.2m)
                float roofRoll = smoothstep(12.2, 13.2, i.worldPos.y);
                col = lerp(col, col / (1.0 + col * 0.68), roofRoll * 0.85);

                return fixed4(col, 1.0);
            }
            ENDCG
        }

        // ShadowCaster supporting dithered Sims cutaway fade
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

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float, _WallFadeAlpha)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdataShadow
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
                float4 screenPos : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2fShadow vertShadow(appdataShadow v)
            {
                v2fShadow o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);
                o.screenPos = ComputeScreenPos(o.pos);
                return o;
            }

            float4 fragShadow(v2fShadow i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float wallAlpha = UNITY_ACCESS_INSTANCED_PROP(Props, _WallFadeAlpha);
                if (wallAlpha < 0.5)
                {
                    clip(-1.0);
                }
                SHADOW_CASTER_FRAGMENT(i);
            }
            ENDCG
        }
    }

    Fallback "Standard"
}
