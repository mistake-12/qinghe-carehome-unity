Shader "QingHe/DreamRibbon"
{
    Properties
    {
        [HDR] _Color ("Primary Ribbon HDR Color", Color) = (1.75, 1.20, 0.44, 1)
        [HDR] _SecondaryColor ("Secondary Accent HDR Color", Color) = (2.35, 1.88, 1.05, 1)
        _Intensity ("Glow Multiplier", Float) = 1.28
        _FlowSpeed ("Calligraphy Flow Speed", Float) = 0.65
        _RibbonFreq ("Brushstroke Frequency", Float) = 3.2
        _WaveAmplitude ("Levitation Wave Amplitude", Float) = 0.16
        _EdgeSoftness ("Edge Feather", Range(0.05, 0.5)) = 0.28
        _FadeEnds ("End Taper", Range(0.05, 0.45)) = 0.16
        _HighlightPulse ("Selection Pulse", Range(0.0, 2.0)) = 0.0
    }

    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        LOD 150

        Pass
        {
            Name "DREAM_RIBBON_ADDITIVE"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "UnityCG.cginc"

            float _Intensity;
            float _FlowSpeed;
            float _RibbonFreq;
            float _WaveAmplitude;
            float _EdgeSoftness;
            float _FadeEnds;

            float _QingHeDreamscapeBlend;
            float _QingHeNightFactor;
            float _QingHeEmpathyWarmth;

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(half4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(half4, _SecondaryColor)
                UNITY_DEFINE_INSTANCED_PROP(float, _HighlightPulse)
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
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                fixed4 vColor : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;

                // Ethereal calligraphic levitation sway along ribbon length (uv.x)
                float phase = v.uv.x * 6.28318 * 1.35 - _Time.y * _FlowSpeed * 2.1 + dot(wp.xz, float2(0.14, 0.11));
                float taper = sin(saturate(v.uv.x) * 3.14159);
                wp.y += sin(phase) * _WaveAmplitude * taper;
                wp.x += cos(phase * 0.72) * _WaveAmplitude * 0.42 * taper;
                wp.z += sin(phase * 0.85 + 1.1) * _WaveAmplitude * 0.42 * taper;

                o.worldPos = wp;
                o.pos = UnityWorldToClipPos(float4(wp, 1.0));
                o.uv = v.uv;
                o.vColor = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                half4 primaryCol = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                half4 secondaryCol = UNITY_ACCESS_INSTANCED_PROP(Props, _SecondaryColor);
                float highlight = UNITY_ACCESS_INSTANCED_PROP(Props, _HighlightPulse);

                float u = i.uv.x;
                float v = i.uv.y;

                // Gossamer dual-strand silk calligraphy cross-section:
                // delicate luminous inner filament + gently braided harmonic whisper strand + restrained aura veil
                float distCenter = abs(v - 0.5) * 2.0;
                float aura = smoothstep(1.0, max(0.02, 1.0 - _EdgeSoftness * 2.0), distCenter);
                float silkCore = exp(-distCenter * distCenter * 15.0);

                float braidOffset = 0.22 * sin(u * 18.8495 - _Time.y * _FlowSpeed * 3.2);
                float distBraid = abs((v - 0.5) * 2.0 - braidOffset);
                float braidThread = exp(-distBraid * distBraid * 32.0) * 0.52;

                // Taper cleanly at start & end of memory / landmark stream
                float endFade = smoothstep(0.0, _FadeEnds, u) * smoothstep(1.0, 1.0 - _FadeEnds, u);

                // Flowing ink-gold energy pulses travelling gracefully from suite to memory/landmark
                float flowU = u * _RibbonFreq - _Time.y * _FlowSpeed;
                float waveA = 0.5 + 0.5 * sin(flowU * 6.28318);
                float waveB = 0.5 + 0.5 * sin((u * _RibbonFreq * 2.25 - _Time.y * _FlowSpeed * 1.55) * 6.28318 + v * 3.6);
                float shimmer = pow(waveA * 0.64 + waveB * 0.36, 1.5);

                // Delicate traveling memory pulse bead (reads vividly in both Dusk and Night/Dreamscape!)
                float beadPos = frac(_Time.y * (_FlowSpeed * 0.32));
                float beadDist = abs(u - beadPos);
                beadDist = min(beadDist, 1.0 - beadDist);
                float memoryBead = exp(-beadDist * beadDist * 140.0) * exp(-distCenter * distCenter * 7.5);

                // Sparkling memory stardust knots along the silk core
                float dust = pow(saturate(sin(u * 46.0 - _Time.y * 2.4) * sin(v * 20.0 + u * 13.0)), 7.0);

                float pulseBoost = 1.0 + highlight * (0.58 + 0.24 * sin(_Time.y * 4.8));
                float duskVisibility = lerp(1.14, 1.0, saturate(max(_QingHeNightFactor, _QingHeDreamscapeBlend)));
                float empathyBoost = 1.0 + saturate(_QingHeEmpathyWarmth) * 0.12;

                float coreMix = saturate(silkCore * 0.56 + braidThread * 0.40 + shimmer * 0.24 + memoryBead * 0.50);
                float3 col = lerp(primaryCol.rgb, secondaryCol.rgb, coreMix);
                col += secondaryCol.rgb * (dust * 1.15 + memoryBead * 0.85);
                col *= _Intensity * pulseBoost * duskVisibility * empathyBoost;
                // Gentle HDR roll-off keeps converging additive arcs rich champagne-gold instead of blowing out flat white!
                col = col / (1.0 + col * 0.16);

                // Subtle vertex color multiplier (defaults to white 1,1,1,1 when unset)
                col *= i.vColor.rgb;
                float shape = aura * 0.24 + silkCore * 0.66 + braidThread * 0.28 + memoryBead * 0.26;
                float alpha = saturate(shape * (0.54 + 0.46 * shimmer) * endFade * i.vColor.a * primaryCol.a);

                return fixed4(col, alpha);
            }
            ENDCG
        }
    }

    Fallback Off
}
