// 影院放映厅巨幕着色器：原生分辨率直出视频 RenderTexture 或图册 Texture2D，按原始宽高比等比居中，两侧/上下平滑黑丝绒遮幅。
// 支持 PICO Vulkan Single-Pass Instanced 立体渲染与 Linear 色彩空间；不投射阴影。
Shader "SRTP/CinemaScreen"
{
    Properties
    {
        _MainTex ("Screen Texture", 2D) = "black" {}
        _ScreenAspect ("Screen Aspect", Float) = 1.777778
        _ContentAspect ("Content Aspect", Float) = 1.777778
        _Active ("Active", Range(0, 1)) = 0
        _MaskColor ("Mask Color", Color) = (0.008, 0.009, 0.014, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+10" }
        Cull Back
        ZWrite On
        ZTest LEqual

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _ScreenAspect;
            float _ContentAspect;
            float _Active;
            fixed4 _MaskColor;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float screenAspect = max(0.01, _ScreenAspect);
                float contentAspect = max(0.01, _ContentAspect);
                float halfW = 0.5 * min(1.0, contentAspect / screenAspect);
                float halfH = 0.5 * min(1.0, screenAspect / contentAspect);

                float2 cuv = float2(
                    (i.uv.x - 0.5) / max(1e-4, 2.0 * halfW) + 0.5,
                    (i.uv.y - 0.5) / max(1e-4, 2.0 * halfH) + 0.5
                );
                half3 texCol = tex2D(_MainTex, saturate(cuv)).rgb;

                float2 d = abs(i.uv - 0.5) - float2(halfW, halfH);
                float edge = max(d.x, d.y);
                float fw = max(1e-4, fwidth(edge));
                float inside = 1.0 - smoothstep(-fw, fw, edge);

                half3 col = lerp(_MaskColor.rgb, texCol, inside * saturate(_Active));
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
