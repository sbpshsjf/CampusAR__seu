// 影院放映机房头顶丁达尔柔和体积光束着色器（高机位单面柔和体积锥，全程高于银幕上沿，不干扰银幕纯黑对比度）。
Shader "SRTP/CinemaBeam"
{
    Properties
    {
        _BeamColor ("Beam Color", Color) = (0.88, 0.91, 1.0, 0.058)
        _Intensity ("Intensity", Range(0, 2)) = 1.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }
        Cull Back
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _BeamColor;
            half _Intensity;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float3 worldNormal : TEXCOORD2;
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
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #if defined(USING_STEREO_MATRICES)
                float3 worldCam = unity_StereoWorldSpaceCameraPos[unity_StereoEyeIndex];
                #else
                float3 worldCam = _WorldSpaceCameraPos;
                #endif
                float3 V = normalize(worldCam - i.worldPos);
                float3 N = normalize(i.worldNormal);

                // 高次幂法线边缘柔化，彻底消除多边形折痕感
                half edgeSoft = pow(saturate(dot(N, V)), 2.8h);
                // 从放映口亮核平滑扩散并在到达银幕前自然消隐
                half nearCore = exp(-i.uv.y * 5.5h) * 0.85h;
                half lenFade = smoothstep(0.0h, 0.04h, i.uv.y) * (pow(1.0h - saturate(i.uv.y), 2.2h) + nearCore);
                half alpha = _BeamColor.a * _Intensity * edgeSoft * lenFade;
                return fixed4(_BeamColor.rgb, saturate(alpha));
            }
            ENDCG
        }
    }
    FallBack Off
}
