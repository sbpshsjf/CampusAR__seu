// 影院放映厅高质感着色器（v2）：
// - 程序化微表面细节（编织吸音布、胡桃木纹理、丝绒各向异性光泽、真皮颗粒、地毯纤维、拉丝暗铜），零额外贴图内存且近看锐利；
// - 逐像素 IES 双头洗墙壁灯柔和光锥、吊顶暗藏灯槽漫射、阶梯防滑灯带；
// - 实时采样巨幕 _ScreenTex 实现全场动态环境漫反射（Ambilight）及胡桃木舞台地板的真实立体模糊倒影；
// - 原生支持 PICO Vulkan Single-Pass Instanced 双目立体渲染与 Linear 色彩空间。
Shader "SRTP/CinemaHall"
{
    Properties
    {
        _ScreenTex ("Screen Texture", 2D) = "black" {}
        _ScreenActive ("Screen Active", Float) = 0
        _ScreenAspect ("Screen Aspect", Float) = 1.777778
        _ContentAspect ("Content Aspect", Float) = 1.777778
        _HouseLight ("House Light", Range(0, 1.5)) = 0.9
        _ScreenGlow ("Screen Glow", Range(0, 1.5)) = 0.85
        _WarmColor ("Warm Sconce Color", Color) = (1.0, 0.73, 0.38, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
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

            sampler2D _ScreenTex;
            float _ScreenActive;
            float _ScreenAspect;
            float _ContentAspect;
            half _HouseLight;
            half _ScreenGlow;
            fixed4 _WarmColor;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 localPos : TEXCOORD0;
                float3 localNormal : TEXCOORD1;
                float2 surfUv : TEXCOORD2;
                float2 matAo : TEXCOORD3;
                half3 baseCol : TEXCOORD4;
                half emit : TEXCOORD5;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // 按巨幕宽高比采样 _ScreenTex（支持横纵异向模糊，真实模拟缎面木地板纵向拉丝倒影）
            half3 SampleScreenFitted(float2 rawUv, float2 blurRadius)
            {
                float sa = max(0.01, _ScreenAspect);
                float ca = max(0.01, _ContentAspect);
                float halfW = 0.5 * min(1.0, ca / sa);
                float halfH = 0.5 * min(1.0, sa / ca);

                float2 d = abs(rawUv - 0.5) - float2(halfW, halfH);
                float mask = 1.0 - smoothstep(-0.02, 0.035, max(d.x, d.y));
                if (mask <= 0.001) return half3(0, 0, 0);

                float2 cuv = float2(
                    (rawUv.x - 0.5) / max(1e-4, 2.0 * halfW) + 0.5,
                    (rawUv.y - 0.5) / max(1e-4, 2.0 * halfH) + 0.5
                );

                half3 acc = tex2D(_ScreenTex, saturate(cuv)).rgb * 0.26h;
                float2 o1 = blurRadius;
                float2 o2 = float2(blurRadius.x * 1.9, blurRadius.y * 2.1);
                acc += tex2D(_ScreenTex, saturate(cuv + float2( o1.x,  o1.y))).rgb * 0.125h;
                acc += tex2D(_ScreenTex, saturate(cuv + float2(-o1.x,  o1.y))).rgb * 0.125h;
                acc += tex2D(_ScreenTex, saturate(cuv + float2( o1.x, -o1.y))).rgb * 0.125h;
                acc += tex2D(_ScreenTex, saturate(cuv + float2(-o1.x, -o1.y))).rgb * 0.125h;
                acc += tex2D(_ScreenTex, saturate(cuv + float2( o2.x,  0.0))).rgb * 0.06h;
                acc += tex2D(_ScreenTex, saturate(cuv + float2(-o2.x,  0.0))).rgb * 0.06h;
                acc += tex2D(_ScreenTex, saturate(cuv + float2( 0.0,  o2.y))).rgb * 0.06h;
                acc += tex2D(_ScreenTex, saturate(cuv + float2( 0.0, -o2.y))).rgb * 0.06h;
                return acc * mask;
            }

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.localPos = v.vertex.xyz;
                o.localNormal = v.normal;
                o.surfUv = v.uv;
                o.matAo = v.uv2;
                half3 c = v.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(c);
                #endif
                o.baseCol = c;
                o.emit = v.color.a;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 P = i.localPos;
                float3 N = normalize(i.localNormal);
                int matId = (int)round(i.matAo.x);
                half ao = saturate(i.matAo.y);

                #if defined(USING_STEREO_MATRICES)
                float3 worldCam = unity_StereoWorldSpaceCameraPos[unity_StereoEyeIndex];
                #else
                float3 worldCam = _WorldSpaceCameraPos;
                #endif
                float3 camLocal = mul(unity_WorldToObject, float4(worldCam, 1.0)).xyz;
                float3 V = normalize(camLocal - P);
                half ndv = saturate(dot(N, V));

                // 自发光灯芯（壁灯发光口、吊顶灯带、台阶地脚灯、排号牌、放映机镜头）
                if (i.emit > 0.02h)
                {
                    half houseScale = lerp(0.42h, 1.25h, saturate(_HouseLight));
                    half3 lampCol = i.baseCol * _WarmColor.rgb * (1.6h + i.emit * 1.4h) * houseScale;
                    return fixed4(lampCol, 1.0);
                }

                // ---------------- 1. 程序化材质微表面细节与粗糙度 ----------------
                half3 albedo = i.baseCol;
                half specStrength = 0.06h;
                half shininess = 16.0h;
                half velvetRim = 0.0h;

                // Filter fade 免得远处摩尔纹
                float2 fw = fwidth(i.surfUv);
                float detailFade = 1.0 - saturate(max(fw.x, fw.y) * 18.0);

                if (matId == 0) // MAT_FABRIC_WALL: 吸音软包编织纹理 + 软包暗缝
                {
                    float weave = (sin(i.surfUv.x * 160.0) * sin(i.surfUv.y * 160.0)) * 0.045 * detailFade;
                    float n = (ValueNoise(i.surfUv * 12.0) - 0.5) * 0.06;
                    albedo *= (1.0 + weave + n);
                    specStrength = 0.03h;
                    velvetRim = 0.06h;
                }
                else if (matId == 1) // MAT_WALNUT_WOOD: 黑胡桃木格栅与立柱纹理
                {
                    float grainCoord = i.surfUv.x * 26.0 + ValueNoise(float2(i.surfUv.x * 4.0, i.surfUv.y * 1.8)) * 2.6;
                    float grain = sin(grainCoord) * 0.5 + 0.5;
                    float fine = (ValueNoise(float2(i.surfUv.x * 90.0, i.surfUv.y * 6.0)) - 0.5) * 0.08 * detailFade;
                    albedo *= lerp(0.76, 1.18, grain) + fine;
                    specStrength = 0.22h;
                    shininess = 36.0h;
                }
                else if (matId == 2) // MAT_VELVET_CURTAIN: 舞台深绛红丝绒大幕（强丝绒掠射光泽）
                {
                    float thread = sin(i.surfUv.y * 120.0) * 0.03 * detailFade;
                    float nap = (ValueNoise(i.surfUv * 22.0) - 0.5) * 0.07;
                    albedo *= (1.0 + thread + nap);
                    specStrength = 0.04h;
                    velvetRim = 0.52h;
                }
                else if (matId == 3) // MAT_SEAT_PLUSH: 影院座椅高密丝绒软垫 + 横向缝线暗槽
                {
                    float stitch = smoothstep(0.0, 0.04, abs(frac(i.surfUv.y * 3.5) - 0.5));
                    float nap = (ValueNoise(i.surfUv * 35.0) - 0.5) * 0.07 * detailFade;
                    albedo *= lerp(0.74, 1.04, stitch) + nap;
                    specStrength = 0.05h;
                    velvetRim = 0.38h;
                }
                else if (matId == 4) // MAT_SEAT_LEATHER_DARK: 真皮头枕、背壳与扶手（柔光皮纹高光）
                {
                    float pebble = (ValueNoise(i.surfUv * 55.0) - 0.5) * 0.06 * detailFade;
                    albedo *= (1.0 + pebble);
                    specStrength = 0.28h;
                    shininess = 28.0h;
                }
                else if (matId == 5) // MAT_STAGE_FLOOR: 舞台深胡桃木地板（木板拼缝 + 银幕倒影）
                {
                    float plankId = floor(P.x * 4.5);
                    float seamX = smoothstep(0.0, 0.035, abs(frac(P.x * 4.5) - 0.5));
                    float seamZ = smoothstep(0.0, 0.025, abs(frac(P.z * 0.8 + plankId * 0.37) - 0.5));
                    float grain = ValueNoise(float2(P.x * 32.0 + plankId * 7.1, P.z * 3.2));
                    albedo *= lerp(0.80, 1.16, grain) * lerp(0.62, 1.0, seamX * seamZ);
                    specStrength = 0.34h;
                    shininess = 48.0h;
                }
                else if (matId == 6) // MAT_CARPET: 吸音簇绒地毯
                {
                    float tuft = (ValueNoise(P.xz * 42.0) - 0.5) * 0.14 * detailFade;
                    float macro = (ValueNoise(P.xz * 3.5) - 0.5) * 0.08;
                    albedo *= (1.0 + tuft + macro);
                    specStrength = 0.02h;
                }
                else // MAT_METAL_DARK_BRASS: 拉丝暗古铜 / 香槟金五金
                {
                    specStrength = 0.65h;
                    shininess = 64.0h;
                }

                // ---------------- 2. 柔和建筑漫射基底（兼顾 Linear 空间暗部层次与影院对比度） ----------------
                half house = saturate(_HouseLight);
                half hemi = 0.58h + 0.42h * (half)N.y;
                half3 skyAmb = (half3(0.11h, 0.13h, 0.19h) * hemi + _WarmColor.rgb * 0.045h * (1.0h - abs((half)N.y))) * lerp(0.42h, 1.05h, house);
                half3 totalLight = skyAmb;
                half3 totalSpec = half3(0, 0, 0);
                half3 warmCol = _WarmColor.rgb;

                // ---------------- 3. 逐像素 IES 双头洗墙壁灯（左右各 5 盏，按半区裁剪仅算 5 盏） ----------------
                float sconceSideX = P.x < 0.0 ? -6.56 : 6.56;
                float sconceZs[5] = { -3.50, -1.35, 0.80, 2.95, 5.00 };
                half sconcePower = lerp(0.36h, 1.28h, house);

                [unroll]
                for (int k = 0; k < 5; k++)
                {
                    float3 S = float3(sconceSideX, 1.68, sconceZs[k]);
                    float3 dVec = P - S;
                    float d2 = dot(dVec, dVec);
                    if (d2 < 22.0)
                    {
                        float invD = rsqrt(max(0.015, d2));
                        float3 L = -dVec * invD;
                        // IES 上下双向扇形洗墙光锥 + 环境柔光晕
                        float absY = abs(dVec.y * invD);
                        float iesCone = pow(saturate((absY - 0.20) * 1.32), 1.55);
                        float nearHalo = exp(-d2 * 2.4) * 0.48 + exp(-d2 * 0.35) * 0.14;
                        float falloff = (iesCone * 1.45 + nearHalo) / (1.0 + d2 * 0.92) * saturate(1.0 - d2 / 22.0);

                        float wallGrazing = abs(P.x) > 6.28 ? 0.44 : 0.0;
                        float ndl = max(wallGrazing, saturate(dot(N, L) * 0.85 + 0.15));
                        half3 lCol = warmCol * (half)(falloff * sconcePower * 1.95);
                        totalLight += lCol * (half)ndl;

                        float3 H = normalize(L + V);
                        float spec = pow(saturate(dot(N, H)), shininess) * ndl;
                        totalSpec += lCol * (half)spec * specStrength;
                    }
                }

                // ---------------- 4. 吊顶暗藏暖金灯带漫射、后排矮墙灯槽 & 过道台阶地脚灯 ----------------
                float coveDistX = abs(abs(P.x) - 5.62);
                float coveDistY = abs(P.y - 4.32);
                float coveZMask = smoothstep(-4.8, -3.8, P.z) * (1.0 - smoothstep(5.5, 6.4, P.z));
                float coveFalloff = exp(-(coveDistX * coveDistX * 0.65 + coveDistY * coveDistY * 1.15)) * coveZMask;
                totalLight += warmCol * (half)(coveFalloff * lerp(0.28, 0.95, house) * saturate(0.60 - 0.40 * N.y + 0.35 * (1.0 - abs(N.x))));

                // 两侧阶梯过道暖色地脚灯漫射（x ≈ ±3.30）
                float aisleX = abs(abs(P.x) - 3.30);
                if (aisleX < 1.45 && P.z > -4.6 && P.z < 5.0 && P.y < -0.2)
                {
                    float stepZ = sin(P.z * 4.5) * 0.22 + 0.78;
                    float aisleGlow = exp(-aisleX * aisleX * 2.2) * stepZ * 0.65;
                    totalLight += warmCol * (half)(aisleGlow * lerp(0.38, 1.0, house) * (0.45 + 0.55 * saturate(N.y)));
                }

                // 舞台前沿暗藏暖金地脚灯槽微光（z ≈ 4.68）
                if (abs(P.z - 4.66) < 0.75 && P.y < -1.35 && abs(P.x) < 6.4)
                {
                    float stageLipGlow = exp(-pow((P.z - 4.66) * 3.8, 2.0)) * exp(-pow((P.y + 1.56) * 3.2, 2.0));
                    totalLight += warmCol * (half)(stageLipGlow * lerp(0.35, 0.85, house));
                }

                // ---------------- 5. 巨幕实时色彩漫反射（Ambilight）与缎面胡桃木舞台立体倒影 ----------------
                half3 screenRefl = half3(0, 0, 0);
                if (_ScreenActive > 0.01)
                {
                    half3 scLeft  = SampleScreenFitted(float2(0.20, 0.48), float2(0.055, 0.055));
                    half3 scMid   = SampleScreenFitted(float2(0.50, 0.50), float2(0.055, 0.055));
                    half3 scRight = SampleScreenFitted(float2(0.80, 0.48), float2(0.055, 0.055));
                    half3 scCol = lerp(scLeft, scRight, saturate(P.x * 0.08 + 0.5)) * 0.65h + scMid * 0.35h;
                    scCol = max(scCol, half3(0.035h, 0.045h, 0.068h) * (half)_ScreenActive);

                    float3 screenPos = float3(clamp(P.x * 0.55, -3.8, 3.8), clamp(P.y, -1.0, 3.3), 6.68);
                    float3 toSc = screenPos - P;
                    float scDist2 = dot(toSc, toSc);
                    float3 Lsc = toSc * rsqrt(max(0.25, scDist2));
                    // 半包裹漫反射使前排座椅背壳与头枕轮廓也呈现柔和立体层次
                    float scNdl = saturate(dot(N, Lsc) * 0.58 + 0.42);
                    float scAtten = saturate(1.0 - scDist2 / 135.0) / (1.0 + scDist2 * 0.048);
                    half3 ambCol = scCol * (half)(scAtten * scNdl * _ScreenGlow * 1.72);
                    totalLight += ambCol;

                    // 座椅真皮头枕、扶手杯架与胡桃木格栅对银幕的柔和高光
                    float3 Hsc = normalize(Lsc + V);
                    float scSpec = pow(saturate(dot(N, Hsc)), shininess * 0.60) * saturate(dot(N, Lsc) * 0.7 + 0.3);
                    totalSpec += scCol * (half)(scSpec * scAtten * _ScreenGlow) * specStrength * 1.55h;

                    // 丝绒材质掠射光泽（舞台大幕与丝绒座椅边缘）
                    if (velvetRim > 0.01h)
                    {
                        half rim = pow(1.0h - ndv, 2.7h) * velvetRim;
                        totalSpec += (scCol * 0.78h + warmCol * lerp(0.10h, 0.28h, house)) * rim * (half)(0.42 + scAtten);
                    }

                    // 缎面胡桃木舞台地板：双目立体视角平面异向模糊倒影（PICO 影院核心质感）
                    if (matId == 5 && N.y > 0.8)
                    {
                        float3 R = reflect(-V, N);
                        if (R.z > 0.04)
                        {
                            float tHit = (6.72 - P.z) / R.z;
                            if (tHit > 0.0 && tHit < 14.0)
                            {
                                float3 hit = P + R * tHit;
                                float uHit = hit.x / 8.68 + 0.5;
                                float vHit = (hit.y - (1.18 - 2.475)) / 4.95;
                                if (uHit > -0.04 && uHit < 1.04 && vHit > -0.04 && vHit < 1.04)
                                {
                                    float fresnel = 0.15 + 0.36 * pow(1.0 - ndv, 2.8);
                                    float distFade = saturate(1.0 - (6.74 - P.z) / 2.35);
                                    float woodMod = 0.88 + 0.24 * ValueNoise(float2(P.x * 24.0, P.z * 2.5));
                                    screenRefl = SampleScreenFitted(float2(uHit, vHit), float2(0.016, 0.040))
                                        * (half)(fresnel * distFade * woodMod * 1.12);
                                }
                            }
                        }
                    }
                }
                else if (velvetRim > 0.01h)
                {
                    half rim = pow(1.0h - ndv, 2.7h) * velvetRim;
                    totalSpec += warmCol * lerp(0.08h, 0.26h, house) * rim;
                }

                // 银幕边框背墙柔和暖光背光灯带（烘托弧幕悬浮立体层次）
                if (P.z > 6.35 && abs(P.x) < 5.0 && P.y > -1.6 && P.y < 4.2)
                {
                    float dx = max(0.0, abs(P.x) - 4.30);
                    float dy = max(0.0, abs(P.y - 1.18) - 2.46);
                    float haloDist = sqrt(dx * dx + dy * dy);
                    float halo = exp(-haloDist * 4.8) * step(0.01, haloDist);
                    totalLight += warmCol * (half)(halo * lerp(0.32, 0.72, house));
                }

                half3 color = (albedo * totalLight + totalSpec) * ao + screenRefl;
                return fixed4(color, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
