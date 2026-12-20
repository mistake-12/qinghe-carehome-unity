Shader "QingHe/ContactShadow"
{
    Properties
    {
        _Color ("Shadow Color", Color) = (0.14, 0.11, 0.09, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.34
        _Roundness ("Corner Roundness", Range(0.05, 1.0)) = 0.65
        _Softness ("Edge Softness", Range(0.05, 0.85)) = 0.42
    }

    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -1, -1

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 uv2 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 uv2 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(fixed4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _Opacity)
                UNITY_DEFINE_INSTANCED_PROP(float, _Roundness)
                UNITY_DEFINE_INSTANCED_PROP(float, _Softness)
            UNITY_INSTANCING_BUFFER_END(Props)

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.uv2 = v.uv2;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);

                fixed4 col = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                float opacity = UNITY_ACCESS_INSTANCED_PROP(Props, _Opacity);
                float roundness = clamp(UNITY_ACCESS_INSTANCED_PROP(Props, _Roundness), 0.05, 1.0);
                float softness = clamp(UNITY_ACCESS_INSTANCED_PROP(Props, _Softness), 0.05, 0.85);
                if (i.uv2.z > 0.5)
                {
                    roundness = clamp(i.uv2.x, 0.05, 1.0);
                    softness = clamp(i.uv2.y, 0.05, 0.85);
                    opacity = i.uv2.w;
                }

                // Signed distance to rounded box inside [-1, 1] UV quad
                float2 p = i.uv * 2.0 - 1.0;
                float r = roundness * 0.72;
                float2 halfExt = float2(0.76, 0.76) - r;
                float2 q = abs(p) - max(halfExt, 0.0);
                float sdf = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;

                float alpha = 1.0 - smoothstep(-softness * 0.45, softness * 0.65, sdf);
                alpha = pow(saturate(alpha), 1.45) * opacity;

                return fixed4(col.rgb, alpha);
            }
            ENDCG
        }
    }

    Fallback Off
}
