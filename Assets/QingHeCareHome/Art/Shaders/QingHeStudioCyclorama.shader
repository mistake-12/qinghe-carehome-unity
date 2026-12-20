Shader "QingHe/StudioCyclorama"
{
    Properties
    {
        _TopColor ("Top Studio Color", Color) = (0.93, 0.91, 0.87, 1)
        _HorizonColor ("Horizon Studio Color", Color) = (0.96, 0.94, 0.90, 1)
        _CenterColor ("Center Paper Glow Color", Color) = (0.98, 0.96, 0.93, 1)
        _ShadowTint ("Shadow Tint", Color) = (0.64, 0.60, 0.56, 1)
        _ShadowOpacity ("Shadow Opacity", Range(0, 1)) = 0.42
        _FocusCenterXZ ("Focus Center XZ", Vector) = (0, 0, 0, 0)
        _CenterGlowRadius ("Center Glow Radius", Float) = 64.0
        _HorizonBlendStart ("Horizon Blend Start (m)", Float) = 160.0
        _HorizonBlendEnd ("Horizon Blend End (m)", Float) = 880.0
        _GridStrength ("Subtle Exhibition Grid", Range(0, 0.12)) = 0.025
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-10" }
        LOD 100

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
            #include "AutoLight.cginc"

            fixed4 _TopColor;
            fixed4 _HorizonColor;
            fixed4 _CenterColor;
            fixed4 _ShadowTint;
            float _ShadowOpacity;
            float4 _FocusCenterXZ;
            float _CenterGlowRadius;
            float _HorizonBlendStart;
            float _HorizonBlendEnd;
            float _GridStrength;

            // Synchronized with InfiniteWhiteCityFog, StylizedCanalWater & DioramaLightingController for ZERO horizon seam!
            float4 _QingHeGlobalShadowTint;
            float4 _QingHeHorizonColor;
            float4 _QingHeFogParams;
            float _QingHeDreamscapeBlend;
            float _QingHeNightFactor;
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                SHADOW_COORDS(2)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float StarHash(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            float ValueNoise2D(float2 p)
            {
                float2 id = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = StarHash(id);
                float b = StarHash(id + float2(1.0, 0.0));
                float c = StarHash(id + float2(0.0, 1.0));
                float d = StarHash(id + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.screenPos = ComputeScreenPos(o.pos);
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 screenUV = i.screenPos.xy / max(0.0001, i.screenPos.w);
                float verticalT = saturate(screenUV.y);

                float3 horizonRgb = _QingHeHorizonColor.a > 0.001 ? _QingHeHorizonColor.rgb : _HorizonColor.rgb;

                // Smooth alabaster exhibition studio sweep gradient
                float3 baseCol = lerp(horizonRgb, _TopColor.rgb, smoothstep(0.10, 0.94, verticalT));

                // Gentle warm architectural halo beneath QingHe Sanctuary plinth
                float2 deltaXZ = i.worldPos.xz - _FocusCenterXZ.xy;
                float dist = length(deltaXZ);
                float radial = 1.0 - smoothstep(18.0, max(36.0, _CenterGlowRadius), dist);
                baseCol = lerp(baseCol, _CenterColor.rgb, radial * 0.45);

                // Ultra-refined architectural white-model street-grid hairlines in Ring 1-2 (52m..360m)
                if (_GridStrength > 0.001)
                {
                    float2 gridUV = abs(frac(i.worldPos.xz / 24.0 - 0.5) - 0.5) / max(0.001, fwidth(i.worldPos.xz / 24.0));
                    float lineMask = 1.0 - min(min(gridUV.x, gridUV.y), 1.0);
                    float ringMask = smoothstep(46.0, 72.0, dist) * (1.0 - smoothstep(260.0, 460.0, dist));
                    baseCol = lerp(baseCol, baseCol * 0.90, lineMask * ringMask * _GridStrength);
                }

                // Real Unity directional soft shadow cast by QingHe & white-model Ring 1-2 blocks
                // Uses luminous lavender-periwinkle / twilight indigo tint (ZERO muddy brown!)
                fixed shadowAtten = SHADOW_ATTENUATION(i);
                float shadowFade = 1.0 - smoothstep(170.0, 340.0, dist);
                float shadowMask = (1.0 - shadowAtten) * _ShadowOpacity * shadowFade;
                float3 shadowMul = _QingHeGlobalShadowTint.a > 0.001
                    ? lerp(_ShadowTint.rgb, saturate(_QingHeGlobalShadowTint.rgb * 1.95 + 0.14), _QingHeGlobalShadowTint.a * 0.72)
                    : _ShadowTint.rgb;
                float3 finalCol = lerp(baseCol, baseCol * shadowMul, shadowMask);

                // V3.6 Chromatic Empathy Bloom organic washi-paper warmth wash on white city avenues (82m -> 320m)
                float empathyWarmth = saturate(_QingHeEmpathyWarmth);
                if (empathyWarmth > 0.005 || _QingHeEmpathyWaveParams.z > 0.005)
                {
                    float bloomDist = length(i.worldPos.xz - _QingHeEmpathyBloomOrigin.xz);
                    float washi = ValueNoise2D(i.worldPos.xz * 0.038 + float2(1.7, -2.3));
                    float organicDist = bloomDist + (washi - 0.5) * 28.0;
                    float bloomRad = max(68.0, _QingHeEmpathyBloomRadius);
                    float bloomMask = (1.0 - smoothstep(bloomRad - 34.0, bloomRad + 22.0, organicDist)) * empathyWarmth;

                    float3 palA = _QingHeEmpathyPaletteA.a > 0.001 ? _QingHeEmpathyPaletteA.rgb : float3(0.905, 0.479, 0.552);
                    float3 palB = _QingHeEmpathyPaletteB.a > 0.001 ? _QingHeEmpathyPaletteB.rgb : float3(0.888, 0.552, 0.127);

                    finalCol = lerp(finalCol, finalCol * float3(1.08, 0.98, 0.88), bloomMask * 0.48);

                    float fDelta = (organicDist - bloomRad) / 14.5;
                    float frontWave = exp(-fDelta * fDelta) * empathyWarmth * smoothstep(86.0, 114.0, bloomRad);

                    float secRad = _QingHeEmpathyWaveParams.x;
                    float secW = max(3.5, _QingHeEmpathyWaveParams.y > 0.5 ? _QingHeEmpathyWaveParams.y : 10.0);
                    float secInt = saturate(_QingHeEmpathyWaveParams.z);
                    float sDelta = (organicDist - secRad) / secW;
                    float secWave = exp(-sDelta * sDelta) * secInt * step(8.0, secRad);

                    finalCol += lerp(palA, palB, 0.46) * saturate(frontWave * 0.72 + secWave * 0.92) * (0.58 + 0.42 * washi) * 0.42;
                }

                // V3.5 Past-Life Landmark warm ground plinth lantern halo
                float beaconInt = max(_QingHeLandmarkBeaconColor.a, _QingHeLandmarkBeaconParams.x);
                if (_QingHeLandmarkBeaconPos.w > 0.5 && beaconInt > 0.005)
                {
                    float bDist = length(i.worldPos.xz - _QingHeLandmarkBeaconPos.xz);
                    float halo = exp(-(bDist * bDist) / max(36.0, _QingHeLandmarkBeaconPos.w * _QingHeLandmarkBeaconPos.w * 1.15));
                    float3 beaconRgb = (_QingHeLandmarkBeaconColor.r + _QingHeLandmarkBeaconColor.g + _QingHeLandmarkBeaconColor.b) > 0.01
                        ? _QingHeLandmarkBeaconColor.rgb
                        : float3(1.85, 1.02, 0.30);
                    finalCol += beaconRgb * halo * beaconInt * 0.24;
                }

                // V4.0 Qoder Dreamscape cobalt starry reflection ocean across the white-model ground
                if (_QingHeDreamscapeBlend > 0.001)
                {
                    float2 starCell = floor(i.worldPos.xz * 0.22);
                    float2 starLocal = frac(i.worldPos.xz * 0.22) - 0.5;
                    float rnd = StarHash(starCell);
                    float twinkle = 0.55 + 0.45 * sin(_Time.y * (1.2 + rnd * 2.8) + rnd * 24.0);
                    float starDot = step(0.965, rnd) * smoothstep(0.18, 0.02, length(starLocal)) * twinkle;
                    float starRing = smoothstep(55.0, 120.0, dist) * (1.0 - smoothstep(420.0, 760.0, dist));
                    finalCol += float3(0.76, 0.86, 1.0) * starDot * starRing * _QingHeDreamscapeBlend * 0.65;
                }

                // Seamless radial melt into exact horizon mist color so ground plane NEVER shows an edge!
                float fStart = _QingHeFogParams.x > 0.1 ? _QingHeFogParams.x : _HorizonBlendStart;
                float fEnd = _QingHeFogParams.y > fStart ? _QingHeFogParams.y : _HorizonBlendEnd;
                float horizonMelt = smoothstep(fStart, fEnd, dist);
                finalCol = lerp(finalCol, horizonRgb, horizonMelt);

                return fixed4(finalCol, 1.0);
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

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2fShadow vertShadow(appdata_base v)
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
