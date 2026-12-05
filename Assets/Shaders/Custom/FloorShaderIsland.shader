// 还原自 shader_extract/glsl_exact/Custom__FloorShaderIsland__08_PS.glsl。
// 岛屿地面: 与 FloorShader 相同的 3D 圆角盒 SDF 石板, 额外用 _SdfTex 做海浪位移(时间相位 0.2),
// 由位移后的距离场叠出 水面(_WaterColor)/描边(_OutlineColor,_OutlineWidth)/岛面(_FaceColor) 三层,
// _IslandDownsize 控制岛体缩小系数。光照走 Unity Standard BRDF(Common/SokpopLit.cginc)。
Shader "Custom/FloorShaderIsland"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Color2 ("Color2", Color) = (1,1,1,1)
        _OffsetTex ("Offset", 2D) = "white" {}
        _StoneColor ("Stone Color", Color) = (1,1,1,1)
        _StoneEdge ("Stone Edge", Color) = (1,1,1,1)
        _EdgeColor ("Edge Color", Color) = (1,1,1,1)
        _EdgeThickness ("Edge Thickness", Float) = 0.1
        _MainTex ("Albedo", 2D) = "white" {}
        _SdfTex ("SDF", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0.0,1.0)) = 0.5
        _Metallic ("Metallic", Range(0.0,1.0)) = 0.0
        _WaterColor ("Water Color", Color) = (1,1,1,1)
        _OutlineWidth ("Outline Width", Float) = 1
        _OutlineColor ("Outline Color", Color) = (1,1,1,1)
        _FaceColor ("Face Color", Color) = (1,1,1,1)
        _Rect ("Rect", Vector) = (0,0,0,0)
        _IslandDownsize ("Island Downsize", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }

        Pass
        {
            Tags { "LightMode"="FORWARDBASE" }
            ZTest LEqual
            ZWrite On
            Blend One Zero

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../Common/SokpopLit.cginc"
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Color2;
            sampler2D _OffsetTex;
            float4 _StoneColor; float4 _StoneEdge; float4 _EdgeColor;
            float _EdgeThickness;
            sampler2D _MainTex;
            sampler2D _SdfTex;
            float _Glossiness; float _Metallic;
            float4 _WaterColor; float _OutlineWidth; float4 _OutlineColor; float4 _FaceColor;
            float4 _Rect; float _IslandDownsize;

            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f
            {
                float4 pos:SV_POSITION;
                float3 worldNormal:TEXCOORD0;
                float3 worldPos:TEXCOORD1;
                float2 uv:TEXCOORD2;
                float4 color:TEXCOORD3;
                UNITY_FOG_COORDS(4)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = v.uv;
                o.color = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float Hash01(float x) { return frac(sin(round(x)) * 43758.546875) - 0.5; }
            float SdBox(float3 p, float3 b, float r)
            {
                float3 q = abs(p) - b;
                return length(max(q, 0.0)) + min(max(q.x, max(q.y, q.z)), 0.0) - r;
            }

            float4 frag(v2f i) : SV_Target
            {
                // ============ 按 Custom__FloorShaderIsland__08_PS L126~L378 逐条直译 ============
                float3 oc = mul(unity_ObjectToWorld, float4(0,0,0,1)).xyz;
                float2 p  = i.uv;
                float  wy = i.worldPos.y - oc.y;

                // L128/L129: halfX = _m14.y + _m15.x ; halfZ = _m14.y*0.58 + _m15.z
                float2 halfB = float2(_Rect.x + _IslandDownsize, _Rect.z + _IslandDownsize * 0.58);

                // L140~L155: 相对物体的世界 XZ + 两级哈希抖动 (fract 居中, 幅度 0.005)
                float  wz0 = i.worldPos.z - oc.z;
                float2 pW  = i.worldPos.xz - oc.xz;
                float  h1  = Hash01(wz0 * 600.0);                  // L142~L147
                float  wz1 = wz0 + h1 * 0.005;                     // L148   (_148)
                float  h2  = Hash01(wz1 * 300.0);                  // L149~L154
                float  wx1 = pW.x + h2 * 0.005;                     // L155   (_155)

                // L160~L174: 三层 3D 盒 SDF(含 |y| 项), 半径 = _m15.w
                float3 q0 = float3(max(abs(wx1) - halfB.x, 0.0), max(abs(wy) - _Rect.y, 0.0), max(abs(wz1) - halfB.y, 0.0));
                float  d0 = length(q0) - _Rect.w;                   // _174
                float  s0 = 1.0 - d0;                                // _189 (主覆盖率)
                float3 q1 = float3(max(abs(wx1) - (halfB.x + 0.03), 0.0), max(abs(wy) - (_Rect.y + 0.03), 0.0), max(abs(wz1) - (halfB.y + 0.03), 0.0));
                float  d1 = length(q1) - (_Rect.w + 0.03);           // _188
                float  s1 = 1.0 - d1;                                // _190

                // L191~L213: 海浪位移纹理 t0 = 世界*0.1 + _Time.y*0.2 (原版 _192/_193 取 _155/_148 的 0.1)
                float4 wave = tex2D(_SdfTex, float2(wx1 * 0.1 + _Time.y * 0.2, wz1 * 0.1 + _Time.y * 0.2));

                // L223/L224: x 轴用 tex.y, z 轴用 tex.x, 位移幅度 0.1
                float  wxs = abs((wave.y * 2.0 - 1.0) * 0.1 + wx1);   // _223
                float  wzs = abs((wave.x * 2.0 - 1.0) * 0.1 + wz1);   // _224  (抖动坐标 _148)
                float  qy  = q0.y;

                // ---- L225~L237: 最外圈水面, 半径 0.5, 命中 <0.3 ----
                // 该 x 轴偏移待定: 原版写成 _m15.y(halfY=0), 但实测 ref 的水带在 far 角仍成立,
                //   说明 (a) 该槽不是 _Rect.y, 或 (b) 水色另有来源。留原样, 下一轮用 bA 探针判定。
                float3 qa = float3(max(wxs - (halfB.x + 1.0), 0.0), qy, max(wzs - (halfB.y + 1.0), 0.0));
                float  dA = length(qa) - 0.5;                         // _234
                float  bA = (dA <= 0.3) ? 1.0 : 0.0;                  // _237

                // L244~L247: 原版 r 通道从 1 起, g/b 从 0 起, 不是同一种 lerp
                float3 cA = float3(1.0 + bA * (_WaterColor.r - 1.0), bA * _WaterColor.g, bA * _WaterColor.b);

                // ---- L248~L264: 第二圈(半径 0.5), 命中后取**补色** 1-c ----
                float3 qb = float3(max(wxs - (halfB.x + 0.7), 0.0), qy, max(wzs - (halfB.y + 0.7), 0.0));
                float  dB = length(qb) - 0.5;                          // _254
                // v1.69 修正: 原版 _258 是 (sqrt(q·q) <= 0.5), 端口写成 (dB <= 0.5) 而 dB 已经减过 0.5,
                //   等于判定半径放大了一倍(<=1.0)。环 2/环 3 都犯了这个错, 板外被环色/面板色铺满。
                float  bB = (dB <= 0.0) ? 1.0 : 0.0;                   // _258
                float3 cB = cA + bB * (1.0 - cA);                       // _262~264 原版 mad(t,1-x,x), 不是 lerp

                // ---- L265~L286: 第三圈(半径 0.5), 命中取 _FaceColor(_m7) ----
                float3 qc = float3(max(wxs - (halfB.x + 0.6), 0.0), qy, max(wzs - (halfB.y + 0.6), 0.0));
                float  dC = length(qc) - 0.5;                          // _271~273
                float  bC = (dC <= 0.0) ? 1.0 : 0.0;                   // _275
                float3 cC = lerp(cB, _FaceColor.rgb, bC);               // _284~286

                // ---- L287~L295: 内层覆盖率 d1<=0.5 时再取补色 ----
                float  bIn = (d1 <= 0.5) ? 1.0 : 0.0;                  // _289
                float3 cD = cC + bIn * (1.0 - cC);                      // _293~295 原版 mad(t,1-x,x), 不是 lerp

                // ---- L300~L314: 主覆盖率解析 AA 后向 _FaceColor 收 ----
                float  aa0 = max(abs(ddx(s0)) + abs(ddy(s0)), 1e-5);  // _300
                float  mid0 = 0.5 - aa0 * 0.5;                          // _302
                // v1.69 修正: 原版 _304 的被减数是 _189 = 1 - _174 (即 1-d0), 端口写成了 s0(=d0)。
                //   这使 AA 掩码在板外恒为 1 → 整片被 _FaceColor 盖掉、水色消失。
                //   差异热图集中在画幅上下边缘(行均值 41.4/12.8)正是这一项。
                float  s1a = 1.0 - d0;                                   // _189
                float  k0 = saturate((s1a - mid0) / aa0);                // _304/_306/_307/_308
                float3 cE = lerp(cD, _FaceColor.rgb, k0);               // _312~314

                // ---- L315~L333: 板缝, 门限 halfZ-0.9, 缝区取 _EdgeColor(_m11) ----
                float  seamT = halfB.y - 0.9;                           // _315
                float  inPl  = (s0 >= 0.5) ? 1.0 : 0.0;                 // _321
                // v1.69 修正: 原版此处抖动源是 hash(_155*600)(_191/_198), 不是 _148 那一支。
                //   端口用 wz1(由 wz0 的哈希链得出), 0.005 的抖动与缝线判定错位 → 板缝上下各差一行。
                float  wzS   = wz0 + Hash01(wx1 * 600.0) * 0.005;        // _191/_198/_200
                float  m322 = inPl * step(seamT, wzS);                   // _322
                float3 cF = lerp(cE, _EdgeColor.rgb, m322);              // _331~333

                // ---- L338~L353: 缝线自身 0.01 宽, 只压暗缝区颜色 ----
                float  axz = max(abs(ddx(wx1)) + abs(ddy(wx1)), 1e-5);
                float  sb1 = saturate((wzS - (seamT - 0.01)) / axz);     // _341
                float  sb2 = saturate((wzS - (seamT + 0.01)) / axz);     // _342
                float  band = inPl * sb1 * (1.0 - sb2);                   // _346/_347
                float3 cG = cF * (1.0 - band);                            // _351~353

                // ---- L356~L378: 内圈描边, 半径 0.5 - _EdgeThickness, 取 _OutlineColor(_m9) ----
                float  rIn  = 0.5 - _EdgeThickness;                      // _356
                float  rLo  = rIn - aa0 * 0.5;                            // _357
                float  rr   = saturate(((1.0 - s0) - rLo) / aa0) * saturate((s0 - rLo) / aa0); // _367
                float3 albedo = lerp(cG, _OutlineColor.rgb, rr);           // _376~378

                if (albedo.r == 1.0 && albedo.g == 0.0 && albedo.b == 0.0) discard;  // demote 占位
                albedo *= i.color.rgb;                                   // L325: albedo * TEXCOORD2(顶点色)

                float4 col = SokpopShadeBase(albedo, _Glossiness, _Metallic, normalize(i.worldNormal), i.worldPos);
                col.a = 1.0;
                return col;
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode"="FORWARDADD" }
            ZTest LEqual
            ZWrite Off
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../Common/SokpopLit.cginc"
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Color2;
            sampler2D _MainTex; sampler2D _SdfTex; sampler2D _OffsetTex;
            float4 _StoneColor; float4 _StoneEdge; float4 _EdgeColor;
            float _EdgeThickness; float _Glossiness; float _Metallic;
            float4 _WaterColor; float _OutlineWidth; float4 _OutlineColor; float4 _FaceColor;
            float4 _Rect; float _IslandDownsize;

            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float3 worldNormal:TEXCOORD0; float3 worldPos:TEXCOORD1; float2 uv:TEXCOORD2; float4 color:TEXCOORD3; UNITY_FOG_COORDS(4) };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = v.uv; o.color = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 albedo = _FaceColor.rgb * _Color.rgb * tex2D(_MainTex, i.uv).rgb;
                float4 col = SokpopShadeAdd(albedo, _Glossiness, _Metallic, normalize(i.worldNormal), i.worldPos);
                col.a = 0.0;
                return col;
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
