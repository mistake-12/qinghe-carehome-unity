Shader "QingHe/GlassConservatory"
{
    Properties
    {
        _WallFadeAlpha ("Cutaway / Front-Wall Alpha", Range(0.0, 1.0)) = 1.0
        _Color ("Glass Base Tint", Color) = (0.85, 0.93, 0.94, 1)
        [Toggle] _UseVertexColor ("Use Vertex Color (RGB=Tint, A=Opacity)", Float) = 0
        _FresnelColor ("Sky Reflection Tint", Color) = (0.98, 0.96, 0.91, 1)
        _FresnelPower ("Fresnel Power", Range(1.0, 6.0)) = 2.8
        _Opacity ("Base Opacity", Range(0.05, 0.85)) = 0.28
        _Smoothness ("Glass Smoothness", Range(0.5, 1.0)) = 0.92

        [Header(Gentle Rain Streak Sheen)]
        _RainAmount ("Local Rain Override", Range(0.0, 1.0)) = 0.0
        _RainStreakScale ("Rain Streak Tiling", Float) = 5.5
        _RainSpeed ("Rain Flow Speed", Float) = 1.65
        [HDR] _RainHighlightColor ("Rain Sheen Color", Color) = (0.92, 0.97, 1.0, 1)

        [Header(Night and Conservatory Volumetric Glow)]
        _InteriorWarmth ("Night Interior Warmth", Range(0.0, 1.0)) = 0.78
        [HDR] _InteriorGlowColor ("2700K Interior Transmission", Color) = (1.55, 1.02, 0.44, 1)
        _DuskInteriorBoost ("Golden Dusk Warmth Boost", Range(0.0, 1.5)) = 0.78
        _VolumetricDepth ("Conservatory Volumetric Depth", Range(0.0, 1.5)) = 0.72
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        LOD 200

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

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _WallFadeAlpha)
            UNITY_INSTANCING_BUFFER_END(Props)
            float _UseVertexColor;
            fixed4 _FresnelColor;
            float _FresnelPower;
            float _Opacity;
            float _Smoothness;

            float _RainAmount;
            float _RainStreakScale;
            float _RainSpeed;
            half4 _RainHighlightColor;

            float _InteriorWarmth;
            half4 _InteriorGlowColor;
            float _DuskInteriorBoost;
            float _VolumetricDepth;

            float4 _QingHeHorizonColor;
            float _QingHeRainAmount;
            float _QingHeNightFactor;
            float _QingHeDreamscapeBlend;
            float _QingHeEmpathyWarmth;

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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // Procedural sliding raindrop streaks & skylight bead glints
            float ComputeRainStreaks(float2 coord, float timeVal)
            {
                float2 grid = coord * float2(_RainStreakScale * 1.6, _RainStreakScale * 0.65);
                float2 id = floor(grid);
                float2 local = frac(grid);

                float colSeed = Hash12(float2(id.x, 19.31));
                float yScroll = frac(local.y + timeVal * (0.45 + colSeed * 0.55) + colSeed * 7.13);
                float xWobble = 0.5 + 0.24 * sin(coord.y * 4.5 + colSeed * 12.0);
                float dx = abs(local.x - xWobble);

                // Elongated falling drop head + slender wet trail
                float head = smoothstep(0.14, 0.02, length(float2(dx * 1.4, (yScroll - 0.14) * 3.0)));
                float trail = smoothstep(0.08, 0.01, dx) * smoothstep(0.14, 0.92, yScroll) * (1.0 - yScroll) * 0.65;

                // Subtle static skylight bead shimmer
                float2 beadCell = floor(coord * _RainStreakScale * 2.4);
                float2 beadUV = frac(coord * _RainStreakScale * 2.4) - 0.5;
                float beadRnd = Hash12(beadCell + 4.7);
                float bead = step(0.62, beadRnd) * smoothstep(0.22, 0.05, length(beadUV)) * 0.45;

                return saturate(head + trail + bead);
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
                return o;
            }

            fixed4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float wallAlpha = UNITY_ACCESS_INSTANCED_PROP(Props, _WallFadeAlpha);
                if (wallAlpha <= 0.01) clip(-1.0);

                float3 N = normalize(i.worldNormal) * (facing >= 0 ? 1.0 : -1.0);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 H = normalize(L + V);

                float NdotV = saturate(dot(N, V));
                float fresnel = pow(1.0 - NdotV, _FresnelPower);

                // Respect scene ambient & time-of-day so glass NEVER looks chalky white at dusk or night!
                float nightT = saturate(_QingHeNightFactor);
                float rainAmt = saturate(max(_RainAmount, _QingHeRainAmount));
                float dreamT = saturate(_QingHeDreamscapeBlend);
                float empathyT = saturate(_QingHeEmpathyWarmth);

                // Detect golden dusk warmth from sun chromaticity & dusk nightFactor band
                float sunWarmth = saturate((_LightColor0.r - _LightColor0.b) * 1.45);
                float duskFactor = saturate(sunWarmth * (1.0 - nightT * 0.55) * 0.85 + smoothstep(0.12, 0.45, nightT) * (1.0 - smoothstep(0.55, 0.88, nightT)));

                float3 shAmb = max(0.0, ShadeSH9(float4(N, 1.0)));
                float3 envLit = saturate(shAmb * 0.65 + _LightColor0.rgb * 0.35 + 0.14);

                float3 horizonTint = _QingHeHorizonColor.a > 0.001
                    ? _QingHeHorizonColor.rgb
                    : _FresnelColor.rgb;
                float3 skyReflect = lerp(_FresnelColor.rgb * envLit, horizonTint * lerp(1.08, 0.72, nightT), 0.62);

                // Deepen base glass body in dusk/night so 2700K interior light reads as rich amber, not washed-out grey
                float3 baseGlassTint = _UseVertexColor > 0.5 ? i.vColor.rgb : UNITY_ACCESS_INSTANCED_PROP(Props, _Color).rgb;
                float baseOpacity = _UseVertexColor > 0.5 ? i.vColor.a : _Opacity;
                float3 dayBody = baseGlassTint * lerp(float3(0.75, 0.82, 0.86), envLit, 0.68);
                float3 eveningBody = float3(0.14, 0.12, 0.14) + horizonTint * 0.18;
                float3 glassBase = lerp(dayBody, eveningBody, saturate(nightT * 0.85 + duskFactor * 0.48 + rainAmt * 0.28));
                float3 glassCol = lerp(glassBase, skyReflect, saturate(fresnel * lerp(0.82, 0.54, nightT)));

                // Sunlit conservatory skylight specular ribbon (warm rose-gold at dusk)
                float specPower = exp2(3.8 + _Smoothness * 7.4);
                float spec = pow(saturate(dot(N, H)), specPower) * 1.65;
                float3 sunSheen = _LightColor0.rgb * spec;

                // Layered 2700K warm sanctuary interior glow (rich golden-amber hearth even at Golden Dusk & Gentle Rain!)
                float isSkylight = smoothstep(0.28, 0.65, abs(N.y)) * smoothstep(10.0, 12.2, i.worldPos.y);
                float isVerticalWindow = 1.0 - smoothstep(0.25, 0.65, abs(N.y));

                // Per-suite gentle lived-in warmth variation & vertical ceiling-lamp interior gradient
                float2 bayCoord = abs(N.x) > 0.5 ? i.worldPos.zy : i.worldPos.xy;
                float2 roomCell = floor(bayCoord / float2(4.2, 3.2));
                float roomSeed = Hash12(roomCell + float2(3.7, 11.9));
                float roomLife = lerp(0.72, 1.18, roomSeed);
                float storyFrac = frac(max(0.0, i.worldPos.y) / 3.20);
                // Warmest in upper-mid interior where 2700K lamps bounce off honey-oak ceilings
                float interiorGrad = lerp(0.62, 1.14, smoothstep(0.10, 0.78, storyFrac));
                // Subtle warm window-sill & curtain edge depth
                float curtainDepth = lerp(0.84, 1.06, 0.5 + 0.5 * sin(bayCoord.x * 1.9 + roomSeed * 6.2831));

                float warmTrigger = saturate(
                    nightT * 1.08 +
                    duskFactor * _DuskInteriorBoost * 0.78 +
                    rainAmt * 0.44 +
                    dreamT * 0.90
                );
                float empathyLift = 1.0 + empathyT * 0.16;
                float glowIntensity = warmTrigger * _InteriorWarmth * empathyLift;

                // Keep BOTH inner U-courtyard safety fence glass (Z∈[24.2,27.8], |X|<21.6, Y<1.62) AND
                // V3.6 North Waterfront Overlook safety glass (Z∈[60.5,69.5], |X|<92.5, Y<2.35) crystal-clear with ZERO interior orange glow!
                float isInnerCourtRail = step(24.2, i.worldPos.z) * step(i.worldPos.z, 28.0) * step(abs(i.worldPos.x), 21.6) * (1.0 - smoothstep(1.18, 1.62, i.worldPos.y));
                float isWaterfrontRail = step(60.5, i.worldPos.z) * step(i.worldPos.z, 69.5) * step(abs(i.worldPos.x), 92.5) * (1.0 - smoothstep(1.85, 2.45, i.worldPos.y));
                float isSafetyRail = saturate(isInnerCourtRail + isWaterfrontRail);

                // Keep parked visitor car / shuttle cabin glass (outside QingHe 72x52m building footprint, Y<2.35m) sleek dark automotive glass
                // AND give Eco-Parking Solar Carport Glass Canopies (outside building, Y in [2.35, 4.6], horizontal/sloped) crisp translucent celadon-teal architectural solar glass!
                float insideMainBuilding = step(abs(i.worldPos.x), 37.2) * step(-26.2, i.worldPos.z) * step(i.worldPos.z, 27.8);
                float isGatePavilion = step(abs(i.worldPos.x), 15.0) * step(-77.0, i.worldPos.z) * step(i.worldPos.z, -70.5);
                float isVehicleGlass = (1.0 - insideMainBuilding) * (1.0 - isGatePavilion) * (1.0 - isSafetyRail) * (1.0 - smoothstep(2.15, 2.45, i.worldPos.y));
                float isCarportSolar = (1.0 - insideMainBuilding) * (1.0 - isGatePavilion) * (1.0 - isSafetyRail) * (1.0 - isVehicleGlass)
                                     * step(24.0, abs(i.worldPos.x)) * step(i.worldPos.z, -40.0)
                                     * smoothstep(2.25, 2.55, i.worldPos.y) * (1.0 - smoothstep(4.2, 5.2, i.worldPos.y)) * step(0.45, abs(N.y));

                // Rich 2700K honey-amber (#FFBE5C) interior warmth (vivid hearth vs cool lavender metropolis!)
                float3 deepAmber = float3(1.32, 0.52, 0.09);
                float3 warmHoney = _InteriorGlowColor.rgb;
                float3 interiorTint = lerp(deepAmber, warmHoney, saturate(0.35 + 0.65 * interiorGrad));

                // Vertical windows: rich glowing sanctuary rooms inside QingHe + subtle warm welcome glow on South Gate concierge pavilion
                float buildingGlowScale = saturate(insideMainBuilding + isGatePavilion * 0.42);
                float verticalGlow = glowIntensity * roomLife * interiorGrad * curtainDepth * (0.52 + 0.48 * NdotV) * isVerticalWindow * lerp(1.28, 1.05, nightT) * buildingGlowScale;

                // 4F Glass Conservatory Skylight: airy, translucent botanical glasshouse so interior greenery gleams cleanly through!
                float ridgeDist = abs(i.worldPos.z + 9.8); // Centered on 4F Conservatory Z ∈ [-13.4, -6.2]
                float vaultCore = exp(-ridgeDist * ridgeDist * 0.085);
                float canopyDapple = 0.88 + 0.12 * sin(i.worldPos.x * 0.55 + _Time.y * 0.35) * cos(i.worldPos.z * 0.85);
                float conservatoryGlow = (glowIntensity * 0.72 + 0.18 * duskFactor) * _VolumetricDepth * lerp(0.58, 1.08, vaultCore) * canopyDapple * (0.42 + 0.58 * NdotV) * isSkylight * insideMainBuilding;

                // Keep indoor floor rails, courtyard/waterfront safety glass, carport solar roofs & parked vehicle windows free of building room glow
                float outsideSanctuaryWindow = saturate(isVerticalWindow + isSkylight) * (1.0 - isSafetyRail) * (1.0 - isVehicleGlass) * (1.0 - isCarportSolar);
                float totalInteriorGlow = (verticalGlow * 0.94 + conservatoryGlow * 0.72) * outsideSanctuaryWindow;

                // Sleek muted slate-blue studio glass tint (#38424D linear) on parked gouache visitor cars / shuttle van
                float3 autoGlassCol = lerp(float3(0.040, 0.054, 0.074), skyReflect * 0.78, saturate(0.24 + fresnel * 0.76));
                glassCol = lerp(glassCol, autoGlassCol, isVehicleGlass);

                // Translucent celadon-teal architectural solar glass (#5A7472 -> subtle PV cell grid + warm sunset Fresnel sheen) on Eco-Parking carports!
                if (isCarportSolar > 0.01)
                {
                    float2 pvCell = abs(frac(i.worldPos.xz * 0.85) - 0.5);
                    float pvGrid = smoothstep(0.45, 0.49, max(pvCell.x, pvCell.y));
                    float3 celadonSolar = lerp(float3(0.11, 0.23, 0.23), float3(0.20, 0.34, 0.33), 1.0 - pvGrid * 0.35);
                    float3 solarLit = celadonSolar * (envLit * 0.75 + 0.32) + skyReflect * saturate(0.22 + fresnel * 0.78) * 0.45 + _LightColor0.rgb * spec * 0.55;
                    glassCol = lerp(glassCol, solarLit, isCarportSolar);
                }

                // Blend warmly over glass base so exterior windows glow rich honey-amber while skylight stays airy & transparent
                float baseBlendW = lerp(0.58, 0.28, isSkylight);
                glassCol = lerp(glassCol, interiorTint * 0.68, saturate(totalInteriorGlow * baseBlendW))
                         + interiorTint * totalInteriorGlow * lerp(0.84, 0.58, isSkylight);

                // Raindrop streak sheen during Gentle Rain preset
                float rainHighlight = 0.0;
                if (rainAmt > 0.005)
                {
                    float2 rainCoord = abs(N.y) > 0.55
                        ? float2(i.worldPos.x + i.worldPos.z * 0.35, i.worldPos.z - i.worldPos.y * 0.5)
                        : float2(abs(N.x) > 0.5 ? i.worldPos.z : i.worldPos.x, i.worldPos.y);
                    float streaks = ComputeRainStreaks(rainCoord, _Time.y * _RainSpeed);
                    rainHighlight = streaks * rainAmt;
                    glassCol += _RainHighlightColor.rgb * rainHighlight * (0.58 + 0.55 * fresnel);
                }

                // Dreamscape prismatic moonlit glass shimmer
                if (dreamT > 0.001)
                {
                    float shimmer = 0.5 + 0.5 * sin(i.worldPos.x * 0.8 + i.worldPos.z * 0.6 + _Time.y * 1.4);
                    glassCol += float3(0.45, 0.70, 1.0) * fresnel * shimmer * dreamT * 0.48;
                }

                glassCol += sunSheen * (1.0 - isCarportSolar * 0.35);
                float railAlpha = saturate(0.10 + fresnel * 0.20 + spec * 0.18 + rainHighlight * 0.16);
                float autoAlpha = saturate(0.68 + fresnel * 0.24 + spec * 0.20);
                float solarAlpha = saturate(0.54 + fresnel * 0.26 + spec * 0.22);
                float skyGlassAlpha = saturate(0.16 + fresnel * 0.30 + spec * 0.28 + rainHighlight * 0.22 + saturate(conservatoryGlow) * 0.16);
                float winAlpha = saturate(baseOpacity + fresnel * 0.36 + spec * 0.32 + rainHighlight * 0.24 + saturate(totalInteriorGlow) * 0.36);
                float alpha = lerp(lerp(lerp(lerp(winAlpha, skyGlassAlpha, isSkylight), solarAlpha, isCarportSolar), autoAlpha, isVehicleGlass), railAlpha, isSafetyRail);
                return fixed4(glassCol, alpha * saturate(wallAlpha));
            }
            ENDCG
        }
    }

    Fallback Off
}
