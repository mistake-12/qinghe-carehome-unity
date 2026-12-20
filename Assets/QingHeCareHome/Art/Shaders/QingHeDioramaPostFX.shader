Shader "Hidden/QingHe/DioramaPostFX"
{
    Properties
    {
        _MainTex ("Scene Texture", 2D) = "white" {}
        _BloomTex ("Bloom Texture", 2D) = "black" {}
        _TiltBlurTex ("Tilt-Shift Pre-Blur Texture", 2D) = "black" {}
        _BloomThreshold ("Bloom Threshold", Float) = 1.05
        _BloomSoftKnee ("Bloom Soft Knee", Float) = 0.45
        _BloomIntensity ("Bloom Intensity", Float) = 0.25
        _BloomTint ("Bloom Tint", Color) = (1, 0.88, 0.72, 1)
        _BlurSpread ("Blur Spread", Float) = 1.35
        _Exposure ("Exposure", Float) = 1.02
        _TonemapStrength ("Tonemap Strength", Range(0, 1)) = 0.82
        _Saturation ("Saturation", Float) = 1.06
        _ShadowTintColor ("Shadow Tint", Color) = (1, 1, 1, 1)
        _HighlightTintColor ("Highlight Tint", Color) = (1, 1, 1, 1)
        _SplitToneStrength ("Split Tone Strength", Range(0, 1)) = 0.14
        _VignetteStrength ("Vignette Strength", Range(0, 0.5)) = 0.08
        _VignetteColor ("Vignette Color", Color) = (0.14, 0.13, 0.12, 1)
        _TiltShiftParams ("Tilt-Shift (FocusY, BandHalfW, MaxBlurPx, Weight)", Vector) = (0.53, 0.27, 5.5, 0.0)
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    sampler2D _BloomTex;
    sampler2D _TiltBlurTex;
    float4 _TiltBlurTex_TexelSize;

    float _BloomThreshold;
    float _BloomSoftKnee;
    float _BloomIntensity;
    fixed4 _BloomTint;
    float _BlurSpread;

    float _Exposure;
    float _TonemapStrength;
    float _Saturation;
    fixed4 _ShadowTintColor;
    fixed4 _HighlightTintColor;
    float _SplitToneStrength;
    float _VignetteStrength;
    fixed4 _VignetteColor;
    float4 _TiltShiftParams;

    // Global V3/V3.5/V4 atmospheric cues synced by DioramaLightingController & DioramaCameraController
    float _QingHeDreamscapeBlend;
    float _QingHeRainAmount;
    float _QingHeEmpathyWarmth;
    float4 _QingHeTiltShiftParams;

    float LuminanceRec709(float3 c)
    {
        return dot(c, float3(0.2126, 0.7152, 0.0722));
    }

    float3 AcesFilmicNarkowicz(float3 x)
    {
        const float a = 2.51;
        const float b = 0.03;
        const float c = 2.43;
        const float d = 0.59;
        const float e = 0.14;
        return saturate((x * (a * x + b)) / (x * (c * x + d) + e));
    }

    // Creamy photographic highlight shoulder: keeps sunlit alabaster in crisp 0.88..0.95 range
    // instead of clipping flat to 1.0 while preserving 2700K golden window saturation!
    float3 FilmicAlabasterGrade(float3 hdr, float strength)
    {
        float3 softCompressed = hdr / (1.0 + max(0.0, hdr - 0.88) * 0.22);
        float3 aces = AcesFilmicNarkowicz(softCompressed * 0.90);
        // Gentle roll-off prevents pure white blowout on sunlit white-model rooftops
        float3 preserved = softCompressed / (1.0 + softCompressed * 0.16);
        return lerp(saturate(preserved), aces, strength);
    }

    // Golden-angle tripod gather over pre-blurred half-res _TiltBlurTex + sharp center anchor tap.
    float3 SampleTiltShiftBokeh(float2 uv, float coc, float maxBlurPx)
    {
        float3 centerCol = max(0.0, tex2Dlod(_MainTex, float4(uv, 0.0, 0.0)).rgb);
        float resScale = max(0.5, _MainTex_TexelSize.w / 1080.0);
        float radiusPx = coc * maxBlurPx * resScale;

        static const float2 tripod3[3] = {
            float2( 0.8660254,  0.5000000),
            float2(-0.8660254,  0.5000000),
            float2( 0.0000000, -1.0000000)
        };

        float2 blurStep = _MainTex_TexelSize.xy * (radiusPx * 0.72);
        float centerW = 1.15 - coc * 0.55;
        float3 acc = centerCol * centerW;
        float wSum = centerW;

        [unroll]
        for (int k = 0; k < 3; k++)
        {
            float2 sampleUV = saturate(uv + tripod3[k] * blurStep);
            float3 s = max(0.0, tex2Dlod(_TiltBlurTex, float4(sampleUV, 0.0, 0.0)).rgb);
            float bokehW = 1.0 + saturate(LuminanceRec709(s) - 0.72) * 0.52;
            acc += s * bokehW;
            wSum += bokehW;
        }

        float3 discCol = acc / max(0.0001, wSum);
        return lerp(centerCol, discCol, saturate(coc * 3.2));
    }

    // Pass 0: Soft-knee HDR bright prefilter (exact 2x2 hardware bilinear downsample)
    fixed4 FragPrefilter(v2f_img i) : SV_Target
    {
        float3 col = max(0.0, tex2D(_MainTex, i.uv).rgb);

        float br = max(col.r, max(col.g, col.b));
        float knee = max(0.0001, _BloomThreshold * _BloomSoftKnee);
        float soft = clamp(br - _BloomThreshold + knee, 0.0, 2.0 * knee);
        soft = (soft * soft) / (4.0 * knee + 0.00001);
        float contrib = max(soft, br - _BloomThreshold) / max(br, 0.00001);

        // Gently favor warm amber/gold 2700K sanctuary highlights while keeping alabaster crisp
        float3 bloom = col * saturate(contrib) * _BloomTint.rgb;
        return fixed4(bloom, 1.0);
    }

    // Pass 1: Separable horizontal Gaussian via 3 hardware bilinear fetches
    fixed4 FragBlurH(v2f_img i) : SV_Target
    {
        float2 off = float2(_MainTex_TexelSize.x * (_BlurSpread * 1.38461538), 0.0);
        float3 col = tex2D(_MainTex, i.uv).rgb * 0.29411765;
        col += tex2D(_MainTex, i.uv + off).rgb * 0.35294118;
        col += tex2D(_MainTex, i.uv - off).rgb * 0.35294118;
        return fixed4(col, 1.0);
    }

    // Pass 2: Separable vertical Gaussian via 3 hardware bilinear fetches
    fixed4 FragBlurV(v2f_img i) : SV_Target
    {
        float2 off = float2(0.0, _MainTex_TexelSize.y * (_BlurSpread * 1.38461538));
        float3 col = tex2D(_MainTex, i.uv).rgb * 0.29411765;
        col += tex2D(_MainTex, i.uv + off).rgb * 0.35294118;
        col += tex2D(_MainTex, i.uv - off).rgb * 0.35294118;
        return fixed4(col, 1.0);
    }

    // Pass 3: Tilt-Shift Miniature Photography DOF + Filmic ACES tonemap + split toning + studio vignette
    fixed4 FragComposite(v2f_img i) : SV_Target
    {
        float4 ts = (_TiltShiftParams.w > 0.0001) ? _TiltShiftParams : _QingHeTiltShiftParams;
        float tsWeight = saturate(ts.w);
        float focusY = ts.x > 0.001 ? ts.x : 0.53;
        float bandHalf = ts.y > 0.001 ? ts.y : 0.27;
        float maxBlurPx = ts.z > 0.01 ? ts.z : 5.5;

        // Smooth large-format tilt-shift focus wedge: keeps QingHe courtyard & immediate canal razor-sharp
        float distY = abs(i.uv.y - focusY);
        float rampSpan = (i.uv.y > focusY) ? 0.29 : 0.23;
        float coc = smoothstep(bandHalf, bandHalf + rampSpan, distY) * tsWeight;
        coc = saturate(coc * (1.0 + 0.10 * abs(i.uv.x - 0.5)));

        float3 scene;
        [branch]
        if (coc > 0.004)
        {
            scene = SampleTiltShiftBokeh(i.uv, coc, maxBlurPx);
        }
        else
        {
            scene = max(0.0, tex2Dlod(_MainTex, float4(i.uv, 0.0, 0.0)).rgb);
        }

        float3 bloom = max(0.0, tex2D(_BloomTex, i.uv).rgb);
        float3 hdr = (scene + bloom * _BloomIntensity) * _Exposure;

        // Filmic ACES with creamy alabaster highlight roll-off (0.88..0.95 crisp sunlit plaster)
        float3 col = FilmicAlabasterGrade(hdr, _TonemapStrength);

        // Luminous warm-cool architectural split-toning (lavender-periwinkle shadows vs rose-apricot highlights)
        float lum = LuminanceRec709(col);
        float shadowW = smoothstep(0.56, 0.06, lum);
        float highW = smoothstep(0.36, 0.90, lum);
        float3 graded = col * lerp(float3(1.0, 1.0, 1.0), _ShadowTintColor.rgb, shadowW * _SplitToneStrength);
        graded *= lerp(float3(1.0, 1.0, 1.0), _HighlightTintColor.rgb, highW * _SplitToneStrength);

        // Crisp photographic micro-contrast lift on sharp center focal band
        float focusSharpness = 1.0 - coc;
        float midContrast = (lum - 0.48) * 0.035 * focusSharpness;
        graded = saturate(graded + graded * midContrast);

        // Gentle saturation control (slight warmth vitality under Empathy Bloom)
        float luma = LuminanceRec709(graded);
        float effSat = _Saturation * (1.0 + saturate(_QingHeEmpathyWarmth) * 0.045);
        graded = lerp(float3(luma, luma, luma), graded, effSat);

        // Subtle V4.0 Dreamscape luminous cobalt-gold mist aura
        if (_QingHeDreamscapeBlend > 0.001)
        {
            float2 dUv = (i.uv - 0.5) * float2(1.15, 1.0);
            float dreamRim = smoothstep(0.28, 0.92, dot(dUv, dUv));
            graded = lerp(graded, graded * float3(0.76, 0.85, 1.16), dreamRim * _QingHeDreamscapeBlend * 0.30);
            graded += bloom * float3(1.0, 0.84, 0.52) * _QingHeDreamscapeBlend * 0.16;
        }

        // Delicate architectural studio vignette
        float2 centered = (i.uv - 0.5) * float2(1.12, 1.0);
        float vig = smoothstep(0.36, 0.92, dot(centered, centered));
        graded = lerp(graded, graded * _VignetteColor.rgb, vig * _VignetteStrength);

        return fixed4(saturate(graded), 1.0);
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            Name "BrightPrefilter"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragPrefilter
            #pragma target 3.0
            ENDCG
        }

        Pass
        {
            Name "BlurHorizontal"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragBlurH
            #pragma target 3.0
            ENDCG
        }

        Pass
        {
            Name "BlurVertical"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragBlurV
            #pragma target 3.0
            ENDCG
        }

        Pass
        {
            Name "FilmicComposite"
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment FragComposite
            #pragma target 3.0
            ENDCG
        }
    }

    Fallback Off
}
