// 叮东吉祥物（2026-10-20）的卡通着色：两阶明暗 + 轻微边缘光，主色乘顶点色（顶点色是 sRGB，线性色彩空间下转线性）。
// Built-in 管线 ForwardBase 单 Pass，支持单通道实例化立体；不写 ShadowCaster（叮东不投影）。
Shader "SRTP/DingdongToon"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _ShadowTint ("Shadow Tint", Color) = (0.82, 0.74, 0.80, 1)
        _ShadowThreshold ("Shadow Threshold", Range(0, 1)) = 0.35
        _ShadowSoftness ("Shadow Softness", Range(0.001, 0.5)) = 0.08
        _RimColor ("Rim Color (A = strength)", Color) = (1, 1, 1, 0.12)
        _RimPower ("Rim Power", Range(0.5, 8)) = 3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            fixed4 _ShadowTint;
            half _ShadowThreshold;
            half _ShadowSoftness;
            fixed4 _RimColor;
            half _RimPower;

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
                float3 worldNormal : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                half3 color : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                half3 c = v.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(c);
                #endif
                o.color = c;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.worldNormal);
                half3 l = normalize(_WorldSpaceLightPos0.xyz);
                half lit = smoothstep(_ShadowThreshold - _ShadowSoftness, _ShadowThreshold + _ShadowSoftness, dot(n, l) * 0.5 + 0.5);
                half3 albedo = tex2D(_MainTex, i.uv).rgb * _Color.rgb * i.color;
                half3 light = lerp(_ShadowTint.rgb, half3(1, 1, 1), lit) * (_LightColor0.rgb * 0.6 + 0.4) + ShadeSH9(half4(n, 1)) * 0.35;
                half3 view = normalize(_WorldSpaceCameraPos - i.worldPos);
                half rim = pow(1 - saturate(dot(n, view)), _RimPower) * _RimColor.a;
                return fixed4(albedo * light + rim * _RimColor.rgb, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
