Shader "QingHe/InfiniteWhiteCityFog"
{
    Properties
    {
        _Color ("Alabaster Plaster Color", Color) = (0.945, 0.933, 0.905, 1)
        _ShadowColor ("Plaster Shadow Tint", Color) = (0.408, 0.392, 0.604, 1)
        _CreaseAO ("Vertical Crease AO", Range(0.0, 1.0)) = 0.32

        [Header(Museum Plaster Architectural Micro Relief)]
        _FacadeBandStrength ("Micro Cornice Rhythm", Range(0.0, 0.25)) = 0.11
        _FacadeFloorHeight ("Story Band Height (m)", Float) = 3.25
        _ReliefStrength ("Procedural Facade Window Relief", Range(0.0, 1.0)) = 0.78
        _VertexAOStrength ("Baked 3D Vertex AO Strength", Range(0.0, 1.0)) = 0.85
        _PlasterGrain ("Gypsum Plaster Micro Grain", Range(0.0, 0.15)) = 0.032

        [Header(Batch Class and Per Instance Spectacle Controls)]
        _IsFoliageOrProp ("Batch Class (0=Building, 0.5=Prop, 1=Tree)", Float) = 0.0
        _EmpathyTint ("Per-Instance Empathy Tint", Color) = (0.95, 0.78, 0.72, 1)
        _WindowSeed ("Per-Instance Window Seed", Float) = 0.0
        _BeaconIntensity ("Per-Instance Landmark Beacon", Range(0.0, 2.0)) = 0.0
        _InstanceMeta ("Instance Meta (Seed, Beacon, Tree, Sens)", Vector) = (0, 0, 0, 1)

        [Header(Atmospheric Horizon Melt)]
        _FogStartDist ("Horizon Fog Start (m)", Float) = 170.0
        _FogEndDist ("Horizon Fog End (m)", Float) = 1080.0
        _FogHeightFalloff ("Height Mist Falloff", Float) = 0.008
        _HorizonColor ("Fallback Horizon Color", Color) = (0.957, 0.804, 0.722, 1)

        [Header(Restrained Night and Dual Tempo Micro Lights)]
        [HDR] _NightWindowColor ("Distant Micro-Window HDR", Color) = (1.65, 1.12, 0.52, 1)
        _NightWindowStrength ("Night Micro-Window Weight", Range(0.0, 1.0)) = 0.22
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 160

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

            fixed4 _ShadowColor;
            float _CreaseAO;
            float _FacadeBandStrength;
            float _FacadeFloorHeight;
            float _ReliefStrength;
            float _VertexAOStrength;
            float _PlasterGrain;
            float _IsFoliageOrProp;

            float _FogStartDist;
            float _FogEndDist;
            float _FogHeightFalloff;
            fixed4 _HorizonColor;
            half4 _NightWindowColor;
            float _NightWindowStrength;

            // V3.0 / V4.0 Global atmosphere uniforms
            float4 _QingHeGlobalShadowTint;
            float4 _QingHeHorizonColor;
            float4 _QingHeFogParams;
            float4 _QingHeWindParams;
            float _QingHeNightFactor;
            float _QingHeDreamscapeBlend;
            float _QingHeGlobalWetness;
            float _QingHeAutumnFactor;
            float4 _QingHeSanctuaryCenter;

            // V3.5 Global Spectacle uniforms (Art Bible 6.1 + MetropolisEmpathySpectacleController)
            float4 _QingHeEmpathyBloomOrigin;
            float _QingHeEmpathyBloomRadius;
            float _QingHeEmpathyWarmth;
            float4 _QingHeEmpathyWaveParams;
            float4 _QingHeEmpathyPaletteA;
            float4 _QingHeEmpathyPaletteB;
            float4 _QingHeLandmarkBeaconPos;
            float4 _QingHeLandmarkBeaconColor;
            float4 _QingHeLandmarkBeaconParams;
            float4 _QingHeUrbanPulsePhase;
            float _QingHeUrbanPulse;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _EmpathyTint)
                UNITY_DEFINE_INSTANCED_PROP(float, _WindowSeed)
                UNITY_DEFINE_INSTANCED_PROP(float, _BeaconIntensity)
                UNITY_DEFINE_INSTANCED_PROP(float4, _InstanceMeta)
            UNITY_INSTANCING_BUFFER_END(Props)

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
                float3 worldPos : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float3 localPos : TEXCOORD2;
                fixed4 vColor : TEXCOORD3;
                float4 metaFlags : TEXCOORD4; // x=isTree, y=isProp, z=seed, w=geomRecessSupport
                UNITY_SHADOW_COORDS(5)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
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

            // Organic washi-paper FBM for painterly Chromatic Empathy Bloom edge feathering
            float WashiFbm(float2 p)
            {
                float v = 0.0;
                v += 0.55 * ValueNoise2D(p);
                v += 0.30 * ValueNoise2D(p * 2.17 + float2(7.3, 13.1));
                v += 0.15 * ValueNoise2D(p * 4.53 + float2(19.7, 3.9));
                return v;
            }

            float PlasterGrain(float3 wp)
            {
                float3 p = wp * 2.35;
                float n1 = sin(p.x * 1.9 + sin(p.z * 2.3 + p.y * 1.4));
                float n2 = cos(p.y * 3.1 - sin(p.x * 2.5 - p.z * 2.1));
                return (n1 * 0.55 + n2 * 0.45);
            }

            // High-frequency feathery porcelain blossom petal dapple for close white street trees
            float BlossomDapple(float3 wp, float3 lp)
            {
                float3 p = wp * 3.6 + lp * 4.2;
                float d1 = sin(p.x * 2.7 + cos(p.z * 3.1 + p.y * 2.9));
                float d2 = cos(p.y * 4.3 - sin(p.x * 3.9 - p.z * 3.4));
                float d3 = sin((p.x - p.z) * 6.2 + p.y * 5.4);
                return (d1 * 0.45 + d2 * 0.35 + d3 * 0.20);
            }

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float4 instMeta = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceMeta);
                float instSeed = UNITY_ACCESS_INSTANCED_PROP(Props, _WindowSeed);

                // Detect organic white street trees cleanly via batch uniform (1.0=Tree) or explicit instance meta (instMeta.z>=0.5).
                // Never allow fallback vertex color (e.g. (0,0,1,1)) to misclassify building batches (_IsFoliageOrProp<0.25) as trees!
                float batchTree = step(0.75, _IsFoliageOrProp) * (1.0 - step(1.50, _IsFoliageOrProp));
                float metaTree = step(0.50, instMeta.z);
                float batchProp = saturate(step(0.25, _IsFoliageOrProp) * (1.0 - step(0.75, _IsFoliageOrProp)) + step(1.50, _IsFoliageOrProp));
                float isTree = saturate(batchTree + metaTree) * (1.0 - batchProp);

                float vColProp = step(0.32, v.color.a) * (1.0 - step(0.68, v.color.a)) * (1.0 - isTree);
                float isProp = saturate(batchProp + vColProp);

                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;

                // Subtle museum-model breeze sway on fluffy white street tree canopies (trunk R=0 stays anchored)
                if (isTree > 0.5)
                {
                    float2 windDir = _QingHeWindParams.xy;
                    float wLen = length(windDir);
                    windDir = wLen > 0.001 ? (windDir / wLen) : float2(0.82, 0.57);
                    float wStr = _QingHeWindParams.z > 0.001 ? _QingHeWindParams.z : 0.75;
                    float wSpd = _QingHeWindParams.w > 0.001 ? _QingHeWindParams.w : 0.90;
                    float swayW = v.color.r * saturate((v.vertex.y - 0.65) * 0.45);
                    float phase = v.color.g * 6.28318 + dot(wp.xz, float2(0.23, 0.19));
                    float t = _Time.y * 1.25 * wSpd + phase;
                    float amp = 0.065 * wStr * swayW;
                    wp.x += windDir.x * sin(t) * amp;
                    wp.z += windDir.y * cos(t * 0.87) * amp;
                }

                o.worldPos = wp;
                o.pos = UnityWorldToClipPos(float4(wp, 1.0));
                o.worldNormal = normalize(UnityObjectToWorldNormal(v.normal));
                o.localPos = v.vertex.xyz;
                o.vColor = v.color;

                float combinedSeed = frac(instSeed + instMeta.x);
                o.metaFlags = float4(isTree, isProp, combinedSeed, 0.0);

                UNITY_TRANSFER_SHADOW(o, v.uv);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                fixed4 instColor = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                fixed4 instEmpathyTint = UNITY_ACCESS_INSTANCED_PROP(Props, _EmpathyTint);
                float instBeacon = UNITY_ACCESS_INSTANCED_PROP(Props, _BeaconIntensity);
                float4 instMeta = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceMeta);

                float isTree = i.metaFlags.x;
                float isProp = i.metaFlags.y;
                float isBuilding = saturate(1.0 - max(isTree, isProp));
                float seed = i.metaFlags.z;

                float3 alabaster = instColor.rgb;
                float3 N = normalize(i.worldNormal);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);

                float2 sanctuaryCenter = _QingHeSanctuaryCenter.xz;
                float radialDist = length(i.worldPos.xz - sanctuaryCenter);
                float nightT = saturate(_QingHeNightFactor);
                float dreamT = saturate(_QingHeDreamscapeBlend);
                float wetT = saturate(_QingHeGlobalWetness);

                // Subtle gypsum plaster micro-grain (extended radius for 2.8ha V3.6 estate aerial framing!)
                float grainFade = 1.0 - smoothstep(160.0, 340.0, radialDist);
                float grain = PlasterGrain(i.worldPos) * _PlasterGrain * grainFade;
                alabaster = saturate(alabaster * (1.0 + grain));

                // -----------------------------------------------------------------
                // 1. Baked 3D Vertex AO + Multi-Scale Architectural Facade Relief
                // -----------------------------------------------------------------
                // Defensive safety guard: if a mesh carries unbaked fallback (R<0.02, B>0.95), treat AO as 1.0!
                // Also clamp valid baked AO to [0.46, 1.0] so white bridges, cars, lamps & plinths NEVER collapse to dark charcoal!
                float brokenFallbackCol = step(i.vColor.r, 0.02) * step(0.95, i.vColor.b);
                float rawBldgAO = lerp(clamp(i.vColor.r, 0.48, 1.0), 1.0, brokenFallbackCol);
                // Keep white tree undersides light & airy (prevent heavy dark umbrella shadows!)
                float rawTreeAO = clamp(i.vColor.b, 0.58, 1.0);
                float bakedAO = lerp(1.0, lerp(rawBldgAO, rawTreeAO, isTree), _VertexAOStrength);

                // Detect 3D geometric recessed windows (Art Bible: G=0 on recessed panes while R>=0.45)
                float geomWindowRecess = isBuilding * (1.0 - brokenFallbackCol) * saturate((0.52 - i.vColor.g) * 2.6) * step(0.14, i.vColor.r - i.vColor.g);

                // Crisp architectural ground crease AO ONLY on vertical building walls & tree bases
                // (never darkens flat horizontal WhiteCity_GroundPlinth / WhiteCity_RoadGrid surfaces at Y=-0.38m!)
                float verticalWall = saturate(1.0 - abs(N.y) * 1.35);
                float groundCrease = lerp(1.0 - _CreaseAO * lerp(1.0, 0.55, isTree), 1.0, smoothstep(-0.32, 3.6, i.worldPos.y));
                float groundAO = lerp(1.0, groundCrease, saturate(verticalWall + isTree * 0.65));

                // Procedural multi-scale modern facade micro-relief (extended radius for 2.8ha V3.6 urban ring!)
                float reliefFade = 1.0 - smoothstep(260.0, 580.0, radialDist);
                float storyH = max(1.8, _FacadeFloorHeight);
                float wallY = max(0.0, i.worldPos.y + 0.38);
                float storyFrac = frac(wallY / storyH);

                // Horizontal floor-slab / balcony cornice groove
                float slabGroove = smoothstep(0.0, 0.11, storyFrac) * smoothstep(1.0, 0.90, storyFrac);
                float corniceMod = lerp(1.0 - _FacadeBandStrength, 1.0, slabGroove);

                // Contemporary East Asian recessed window bay grid + vertical pilaster/louver rhythm
                float wallU = abs(N.x) > 0.5 ? i.worldPos.z : i.worldPos.x;
                float bayWidth = 2.65;
                float2 bayCoord = float2(wallU / bayWidth, wallY / storyH);
                float2 bayCell = floor(bayCoord);
                float2 bayUV = frac(bayCoord);

                float winX = smoothstep(0.14, 0.22, bayUV.x) * (1.0 - smoothstep(0.78, 0.86, bayUV.x));
                float winY = smoothstep(0.22, 0.30, bayUV.y) * (1.0 - smoothstep(0.74, 0.82, bayUV.y));
                float procWinMask = winX * winY * step(2.6, wallY); // Keep ground retail lobby band clean
                // Soft recessed lintel drop-shadow at top of each window opening
                float lintelShade = lerp(1.0, lerp(0.84, 0.94, saturate((0.76 - bayUV.y) * 2.2)), procWinMask);
                // Delicate vertical louver micro-shadowing between bays
                float pilasterHighlight = 1.0 + (1.0 - procWinMask) * 0.035 * smoothstep(0.08, 0.0, abs(bayUV.x - 0.5) - 0.42);
                // Combined architectural window recess mask (3D geometry + procedural grid)
                float windowRecessMask = saturate(max(geomWindowRecess, procWinMask * reliefFade));

                float facadeRelief = corniceMod * lerp(1.0, lintelShade * pilasterHighlight, _ReliefStrength * reliefFade);
                facadeRelief = lerp(1.0, facadeRelief, verticalWall * isBuilding);
                // Slight recessed plaster tone inside 3D/procedural window bays so facades read with museum depth
                float recessDarken = lerp(1.0, 0.85, windowRecessMask * isBuilding * verticalWall * _ReliefStrength);

                // -----------------------------------------------------------------
                // 2. Luminous Split-Toned Sun vs Lavender-Periwinkle Shadow
                //    (ZERO flat beige or muddy grey!)
                // -----------------------------------------------------------------
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                float rawNdotL = dot(N, L);

                // Crisp gypsum plane separation on buildings vs soft fluffy snow-cloud wrap on white street trees
                float bldgLit = smoothstep(-0.08, 0.44, rawNdotL) * lerp(0.18, 1.0, atten);
                float treeLit = smoothstep(-0.34, 0.56, rawNdotL) * lerp(0.36, 1.0, atten);
                float lit = lerp(bldgLit, treeLit, isTree);

                // Crisp top-roof ivory highlight (SANAA plaster clarity) + fluffy tree crown tip lift
                float roofBoost = lerp(1.0, 1.08, saturate(N.y)) * lerp(1.0, 1.06, isTree * saturate(i.vColor.a * 0.5 + N.y * 0.5));

                float3 shadowTint = _QingHeGlobalShadowTint.a > 0.001
                    ? lerp(_ShadowColor.rgb, _QingHeGlobalShadowTint.rgb, _QingHeGlobalShadowTint.a)
                    : _ShadowColor.rgb;
                float3 shAmbient = max(0.0, ShadeSH9(float4(N, 1.0)));

                // Keep shadows luminous pastel lavender-periwinkle at Dusk (#68649A lifted cleanly)
                // and deep velvety cobalt-indigo at Night — NEVER muddied by warm orange equator fill!
                float3 shadedEnv = lerp(
                    shadowTint * 2.15 + shAmbient * 0.20,
                    shadowTint * 1.38 + shAmbient * 0.44,
                    nightT
                );
                float3 shaded = alabaster * shadedEnv;

                // Warm rose-gold / apricot sunlit plaster with cool sky bounce so sunlit faces stay creamy (0.88-0.95)
                float3 skyBounce = lerp(shAmbient, shadowTint * 1.45, 0.38);
                float3 sunlit = alabaster * (_LightColor0.rgb * 0.72 + skyBounce * 0.44);

                float3 col = lerp(shaded, sunlit, lit) * roofBoost * bakedAO * groundAO * facadeRelief * recessDarken;

                // Soft fluffy backlit snow-blossom translucency, porcelain petal dapple & airy underside bounce on white street trees
                if (isTree > 0.5)
                {
                    float dappleFade = 1.0 - smoothstep(155.0, 310.0, radialDist);
                    float petalDapple = BlossomDapple(i.worldPos, i.localPos) * dappleFade;
                    col *= (1.0 + petalDapple * 0.075);

                    float sssBack = pow(saturate(dot(V, normalize(-L + N * 0.38))), 2.6) * lerp(0.40, 1.0, atten);
                    float treeRim = pow(1.0 - saturate(dot(N, V)), 2.4) * (0.42 + 0.58 * lit);
                    float underLift = saturate(-N.y * 0.55 + 0.35) * 0.12 * (1.0 - nightT * 0.72);
                    col += alabaster * (_LightColor0.rgb * (sssBack * 0.32 + treeRim * 0.16) + skyBounce * underLift) * bakedAO;
                }

                // Subtle wet overcast rooftop darkening & soft specular sheen during Gentle Rain
                if (wetT > 0.005)
                {
                    float upMask = saturate(N.y * 0.85 + 0.15);
                    col *= lerp(1.0, 0.89, wetT * 0.55 * upMask);
                    float3 H = normalize(L + V);
                    float wetSpec = pow(saturate(dot(N, H)), 38.0) * wetT * upMask * 0.24;
                    col += _LightColor0.rgb * wetSpec;
                }

                // Subtle Ginkgo Autumn tint drift on close white street trees if autumn mood active
                if (_QingHeAutumnFactor > 0.01 && isTree > 0.5)
                {
                    float autTreeMask = (1.0 - smoothstep(65.0, 190.0, radialDist)) * saturate(_QingHeAutumnFactor) * 0.28;
                    col = lerp(col, col * float3(1.08, 0.96, 0.74), autTreeMask);
                }

                // -----------------------------------------------------------------
                // 3. SPECTACLE 1: Chromatic Empathy Bloom ("善意染境 · 情绪水彩晕染")
                // -----------------------------------------------------------------
                float empathyWarmth = saturate(_QingHeEmpathyWarmth);
                float empathySens = instMeta.w > 0.001 ? instMeta.w : (instEmpathyTint.a > 0.001 ? instEmpathyTint.a : 1.0);
                float2 bloomOriginXZ = _QingHeEmpathyBloomOrigin.xz;
                float bloomDist = length(i.worldPos.xz - bloomOriginXZ);

                // Baseline cool silvery-lavender porcelain isolation tint (makes 12a vs 12b contrast unmistakable!)
                float baselineCoolT = (1.0 - smoothstep(0.12, 0.45, empathyWarmth)) * smoothstep(78.0, 108.0, radialDist);
                col = lerp(col, col * float3(0.92, 0.95, 1.06), baselineCoolT * 0.65 * (1.0 - nightT * 0.55));

                if (empathyWarmth > 0.005 || _QingHeEmpathyWaveParams.z > 0.005)
                {
                    // Organic washi-paper watercolor edge feathering (NEVER a hard sci-fi circle!)
                    float washi = WashiFbm(i.worldPos.xz * 0.036 + float2(1.7, -2.3));
                    float organicDist = bloomDist + (washi - 0.5) * 28.0;
                    float bloomRadius = max(68.0, _QingHeEmpathyBloomRadius);

                    float bloomMask = (1.0 - smoothstep(bloomRadius - 34.0, bloomRadius + 22.0, organicDist)) * empathyWarmth * empathySens;

                    // Watercolor bloom palette (Sakura-Rose Blush & Ginkgo-Honey Gold with Art Bible fallbacks)
                    float3 palA = _QingHeEmpathyPaletteA.a > 0.001 ? _QingHeEmpathyPaletteA.rgb : float3(0.905, 0.479, 0.552);
                    float3 palB = _QingHeEmpathyPaletteB.a > 0.001 ? _QingHeEmpathyPaletteB.rgb : float3(0.888, 0.552, 0.127);

                    // Clearly readable organic rose-gold washi watercolor wavefront halo across streets & facades (scaled for 82m->320m V3.6!)
                    float frontDelta = (organicDist - bloomRadius) / 15.0;
                    float frontWave = exp(-frontDelta * frontDelta) * empathyWarmth * smoothstep(86.0, 114.0, bloomRadius);

                    // Secondary expanding care-event empathy ripple ring from _QingHeEmpathyWaveParams
                    float rippleRadius = _QingHeEmpathyWaveParams.x;
                    float rippleWidth = max(3.5, _QingHeEmpathyWaveParams.y > 0.5 ? _QingHeEmpathyWaveParams.y : 10.0);
                    float rippleInt = saturate(_QingHeEmpathyWaveParams.z);
                    float secDelta = (organicDist - rippleRadius) / rippleWidth;
                    float secWave = exp(-secDelta * secDelta) * rippleInt * step(8.0, rippleRadius);

                    if (isTree > 0.5)
                    {
                        // Vivid translucent watercolor Sakura-Rose & Ginkgo-Gold blossom clouds across 2.8ha aerial scale (R in [92m, 300m])!
                        float treeHash = frac(seed + Hash21(floor(i.worldPos.xz * 0.22)));
                        float3 sakuraVivid = lerp(palA, float3(0.95, 0.34, 0.48), 0.38);
                        float3 ginkgoVivid = lerp(palB, float3(0.96, 0.54, 0.08), 0.35);
                        float3 treeWaterCol = treeHash < 0.54 ? sakuraVivid : (treeHash < 0.88 ? ginkgoVivid : float3(0.96, 0.64, 0.44));
                        if (abs(instEmpathyTint.r - instEmpathyTint.b) > 0.26)
                        {
                            treeWaterCol = lerp(treeWaterCol, instEmpathyTint.rgb, 0.32);
                        }
                        // Delicate sunlit translucent sakura-cream rim while mid/upper clusters clearly bloom pink & gold at 2.8ha scale!
                        float crownTip = saturate(i.vColor.a * 0.55 + N.y * 0.45);
                        float3 watercolorWash = lerp(treeWaterCol, float3(0.99, 0.88, 0.86), crownTip * 0.18);
                        float3 bloomedTree = col * lerp(float3(1.0, 1.0, 1.0), watercolorWash * 1.32, bloomMask * 0.88)
                                           + watercolorWash * bloomMask * (0.24 * lerp(0.80, 1.22, crownTip) * (0.45 + 0.55 * lit));
                        col = bloomedTree;
                    }
                    else
                    {
                        // White-model buildings & stone bridges gently warm into honey-limestone alabaster
                        float3 warmAlabaster = col * float3(1.10, 0.99, 0.86) + float3(0.055, 0.032, 0.015) * (0.35 + 0.65 * lit);
                        col = lerp(col, warmAlabaster, bloomMask * 0.58);

                        // Awaken 14-18% cozy 2700K corner/balcony windows on Ring 1 neighborhood blocks inside the bloom!
                        if (isBuilding > 0.5 && verticalWall > 0.5 && wallY > 2.6 && bloomMask > 0.08)
                        {
                            float wRnd = Hash21(bayCell + floor(i.worldPos.xz * 0.04) + seed * 17.0);
                            float awakeWin = step(0.83, wRnd) * windowRecessMask;
                            float warmIntensity = lerp(0.78, 1.18, saturate(nightT + 0.35)) * bloomMask;
                            col += float3(1.95, 1.02, 0.28) * awakeWin * warmIntensity * 0.88;
                        }
                    }

                    // Vivid painterly rose-gold watercolor wave crests across canal banks, avenues & facades
                    float innerWaveRad = max(92.0, rippleRadius * 0.46);
                    float iDelta = (organicDist - innerWaveRad) / 13.0;
                    float innerWave = exp(-iDelta * iDelta) * empathyWarmth * smoothstep(120.0, 180.0, bloomRadius) * 0.68;
                    float waveGlow = saturate(frontWave * 0.82 + secWave * 0.98 + innerWave) * (0.58 + 0.42 * washi);
                    col += lerp(palA, palB, 0.46) * waveGlow * lerp(0.54, 0.68, isTree);
                }

                // -----------------------------------------------------------------
                // 4. SPECTACLE 2: Past-Life Memory Landmark 2700K Amber Beacon
                //    & Dual-Tempo Urban Window Pulse
                // -----------------------------------------------------------------
                float globalBeaconRad = _QingHeLandmarkBeaconPos.w;
                float globalBeaconInt = max(_QingHeLandmarkBeaconColor.a, _QingHeLandmarkBeaconParams.x);
                float instBeaconInt = max(instBeacon, instMeta.y);

                float worldBeaconMask = 0.0;
                if (globalBeaconRad > 0.5 && globalBeaconInt > 0.005)
                {
                    float bDist = length(i.worldPos.xz - _QingHeLandmarkBeaconPos.xz);
                    worldBeaconMask = (1.0 - smoothstep(globalBeaconRad * 0.42, globalBeaconRad * 1.06, bDist)) * globalBeaconInt;
                }

                float totalBeacon = saturate(max(worldBeaconMask, instBeaconInt));
                if (totalBeacon > 0.005 && isTree < 0.5)
                {
                    float breath = 0.84 + 0.16 * sin(_Time.y * 1.65 + _QingHeLandmarkBeaconParams.z);
                    float3 beaconCol = (_QingHeLandmarkBeaconColor.r + _QingHeLandmarkBeaconColor.g + _QingHeLandmarkBeaconColor.b) > 0.01
                        ? _QingHeLandmarkBeaconColor.rgb
                        : float3(2.05, 1.12, 0.32);

                    float fresnelRim = pow(1.0 - saturate(dot(N, V)), 2.5);
                    float heightGrad = saturate(wallY / max(8.0, _QingHeLandmarkBeaconParams.y > 2.0 ? _QingHeLandmarkBeaconParams.y : 18.0));

                    // Recessed window bays glow richly from within in 2700K amber porcelain!
                    float beaconWindows = max(windowRecessMask * verticalWall, isProp * 0.45);
                    float warmWash = (0.14 + 0.24 * fresnelRim + 0.12 * heightGrad) * totalBeacon * breath;
                    float winEmit = beaconWindows * totalBeacon * breath * lerp(0.85, 1.35, saturate(nightT + dreamT));

                    // Warm the alabaster body softly & ignite window bays with HDR 2700K lantern warmth
                    col = lerp(col, col * float3(1.16, 0.96, 0.72), totalBeacon * 0.48);
                    col += beaconCol * (warmWash * 0.36 + winEmit * 0.72);
                }

                // Restrained Dual-Tempo Urban Micro-Windows (Ring 1-3 outside QingHe, dusk/night ONLY)
                float pulseTempo = _QingHeUrbanPulsePhase.x > 0.001
                    ? _QingHeUrbanPulsePhase.x
                    : _Time.y * max(0.55, _QingHeEmpathyWaveParams.w > 0.01 ? _QingHeEmpathyWaveParams.w : 1.0);
                float pulseWeight = max(_QingHeUrbanPulsePhase.y, max(_QingHeUrbanPulse, saturate(_QingHeEmpathyWaveParams.w * 0.5)));
                float nightWinWeight = saturate(nightT * 1.05 + smoothstep(0.25, 0.65, nightT) * 0.25)
                                     * _NightWindowStrength * smoothstep(95.0, 215.0, radialDist);

                if (nightWinWeight > 0.005 && isBuilding > 0.5 && verticalWall > 0.5 && wallY > 3.2)
                {
                    float rnd = Hash21(bayCell + floor(i.worldPos.xz * 0.03) + seed * 9.7);
                    // Sparse <5% lit office/apartment windows so QingHe remains the sole bright hearth!
                    float winCell = step(0.952, rnd) * windowRecessMask;
                    float urbanFlicker = lerp(1.0, 0.65 + 0.35 * sin(pulseTempo * (1.8 + rnd * 2.5) + rnd * 31.4), saturate(pulseWeight) * 0.65);
                    col += _NightWindowColor.rgb * winCell * nightWinWeight * urbanFlicker * (1.0 - dreamT * 0.55);
                }

                // V4.0 Qoder Dreamscape: outer white city dissolves softly into deep cobalt starry mist
                // (while keeping active Past-Life Landmark beacons glowing warmly!)
                if (dreamT > 0.001)
                {
                    float3 starCol = float3(0.05, 0.11, 0.28);
                    float dreamKeep = 1.0 - totalBeacon * 0.75;
                    col = lerp(col, col * float3(0.46, 0.64, 1.18) + starCol * 0.20, dreamT * 0.74 * dreamKeep);
                }

                // -----------------------------------------------------------------
                // 5. Seamless Infinite Distance + Height Atmospheric Horizon Melt
                // -----------------------------------------------------------------
                float fogStart = _QingHeFogParams.x > 0.1 ? _QingHeFogParams.x : _FogStartDist;
                float fogEnd = _QingHeFogParams.y > fogStart ? _QingHeFogParams.y : _FogEndDist;
                float fogDensity = _QingHeFogParams.z > 0.001 ? _QingHeFogParams.z : 1.0;
                float hFalloff = _QingHeFogParams.w > 0.0001 ? _QingHeFogParams.w : _FogHeightFalloff;

                float distT = saturate((radialDist - fogStart) / max(1.0, fogEnd - fogStart));
                float smoothFog = smoothstep(0.0, 1.0, distT);
                float heightAtten = exp(-max(0.0, i.worldPos.y) * hFalloff);
                float finalFog = saturate(smoothFog * lerp(0.74, 1.0, heightAtten) * fogDensity);
                // Force 100% seamless melt well before outer horizon clip plane
                finalFog = max(finalFog, smoothstep(fogEnd * 0.76, fogEnd, radialDist));

                float3 horizonRgb = _QingHeHorizonColor.a > 0.001 ? _QingHeHorizonColor.rgb : _HorizonColor.rgb;
                col = lerp(col, horizonRgb, saturate(finalFog));

                return fixed4(col, 1.0);
            }
            ENDCG
        }

        // Cast crisp raking directional shadows for Ring 1-2 white-model buildings & trees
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

            float _IsFoliageOrProp;
            float4 _QingHeWindParams;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _InstanceMeta)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdataShadow
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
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

                float4 instMeta = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceMeta);
                float batchTree = step(0.75, _IsFoliageOrProp) * (1.0 - step(1.50, _IsFoliageOrProp));
                float isTree = saturate(batchTree + step(0.50, instMeta.z));
                if (isTree > 0.5)
                {
                    float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                    float2 windDir = _QingHeWindParams.xy;
                    float wLen = length(windDir);
                    windDir = wLen > 0.001 ? (windDir / wLen) : float2(0.82, 0.57);
                    float wStr = _QingHeWindParams.z > 0.001 ? _QingHeWindParams.z : 0.75;
                    float wSpd = _QingHeWindParams.w > 0.001 ? _QingHeWindParams.w : 0.90;
                    float swayW = v.color.r * saturate((v.vertex.y - 0.65) * 0.45);
                    float phase = v.color.g * 6.28318 + dot(wp.xz, float2(0.23, 0.19));
                    float t = _Time.y * 1.25 * wSpd + phase;
                    float amp = 0.065 * wStr * swayW;
                    wp.x += windDir.x * sin(t) * amp;
                    wp.z += windDir.y * cos(t * 0.87) * amp;
                    v.vertex = mul(unity_WorldToObject, float4(wp, 1.0));
                }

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
