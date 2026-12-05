// 逐指令还原 Custom__TransportArrowMainlandShader__03_PS / 04_PS。
// 形状: 二次贝塞尔(_Start/_Middle/_End) 折线, t=0..1 step 0.1 共 11 段, 带符号距离取最近段 + 同步累加弧长。
// 图案: 双级哈希 sin(d*125)/sin(d*31250)*_CircleNoise 交叉 -> sin*sin > 0.15 出"轮/环点"掩码,
//       掩码内取 _CircleColor, 否则 _Color; _IsBehind>0.5 时两者都取 _Color(原版 _m15 槽)。
// 半径: 内层 r1=line+outline 向 _OutlineColor 收(原版 _m5 / behind 时 _m16), 外层 r2=2*outline+line 淡出。
// 槽位: _m4=_Color, _m5=_OutlineColor, _m6=_CircleColor, _m7=Start, _m9=End, _m11=Middle,
//       _m13=(line,outline,noise,highlight), _m14=(CircleNoise,IsBehind,...)。
// _m15/_m16 无属性硬证 → 取 _Color/_OutlineColor 的同值(材质已按 Front/Behind 分色)。_m2 取恒等 1。
Shader "Custom/TransportArrowMainlandShader"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Start ("Start", Vector) = (1,1,1,1)
        _End ("End", Vector) = (1,1,1,1)
        _Middle ("Middle", Vector) = (1,1,1,1)
        _SideLength ("Side Length", Float) = 0.05
        _Noise ("Noise", Float) = 1
        _OutlineColor ("Outline Color", Color) = (1,1,1,1)
        _LineThickness ("Line Thickness", Float) = 0.01
        _OutlineThickness ("Outline Thickness", Float) = 0.02
        _CircleColor ("Circle Color", Color) = (1,1,1,1)
        _CircleNoise ("Circle Noise", Float) = 1
        _HighlightAmount ("Highlight Amount", Float) = 1.2
        _CarColor ("Car Color", Color) = (1,1,1,1)
        _ThickColor ("Thick Color", Color) = (1,1,1,1)
        _ZTestCable ("_ZTestCable", Float) = 0
        _IsBehind ("Is Behind", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask GBA
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../Common/SdfArrowCommon.cginc"
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Start; float4 _End; float4 _Middle;
            float _SideLength; float _Noise;
            float4 _OutlineColor;
            float _LineThickness; float _OutlineThickness;
            float4 _CircleColor; float _CircleNoise; float _HighlightAmount;
            float4 _CarColor; float4 _ThickColor;
            float _ZTestCable; float _IsBehind;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos  = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            // 原版折线: t 从 0 到 >1 步长 0.1, 每段二次贝塞尔 _Start/_Middle/_End
            void MainlandPolyline(float2 p, float2 a, float2 m, float2 b, out float dOut, out float arcOut)
            {
                float best = 1e5f, arc = 0.0f, acc = 0.0f;
                for (int i = 0; i < 11; i++)
                {
                    float t0 = min((float)i * 0.1f, 1.0f);
                    float t1 = min((float)i * 0.1f + 0.1f, 1.0f);
                    float2 p0 = (1.0f - t0) * (1.0f - t0) * a + 2.0f * t0 * (1.0f - t0) * m + t0 * t0 * b;
                    float2 p1 = (1.0f - t1) * (1.0f - t1) * a + 2.0f * t1 * (1.0f - t1) * m + t1 * t1 * b;
                    float2 seg = p1 - p0;
                    float2 rel = p - p0;
                    float len2 = dot(seg, seg);
                    float t    = clamp(dot(rel, seg) / max(len2, 1e-12f), 0.0f, 1.0f);
                    float2 res = rel - t * seg;
                    float dist = length(res) * (dot(float2(seg.y, -seg.x), rel) > 0.0f ? 1.0f : -1.0f);
                    float len  = sqrt(len2);
                    if (abs(dist) < abs(best)) { best = dist; arc = acc + t * len; }
                    acc += len;
                }
                dOut = best;   // v1.69 修正: 原版 _236/_238 用的是**带符号**距离(_134), 之前在这里就 abs 了
                arcOut = arc;
            }

            float4 frag (v2f i) : SV_Target
            {
                float2 p; SdfJitter(i.wpos.x, i.wpos.z, _Noise, _Time.y, p);
                float d, arc;
                MainlandPolyline(p, _Start.xy, _Middle.xy, _End.xy, d, arc);

                float a = abs(d);                                // _210
                float aa = abs(ddy(a)) + abs(ddx(a));            // _215
                bool behind = _IsBehind > 0.5;                   // _218

                float d125   = d * 125.0f;                       // _236  (带符号, 与原版一致)
                float arc125 = arc * 125.0f;                     // _237
                float h1 = SdfFractSin(d * 31250.0f) * _CircleNoise;      // _243/_246
                float u1 = arc125 + h1 * 0.005f;                          // _247
                float h2 = SdfFractSin(u1 * 250.0f) * _CircleNoise;       // _253/_254
                float u2 = (d125 + h2 * 0.005f) * 0.8f;                   // _256
                bool circle = (sin(u1) * sin(u2)) > 0.15f;                // _259/_260

                float4 col = behind ? _Color : (circle ? _CircleColor : _Color);   // _271.._274
                float4 tgt = behind ? _OutlineColor : _OutlineColor;               // _m16/_m5

                float r1   = _OutlineThickness + _LineThickness;                   // _279
                float cov1 = SdfBand(a, r1, aa);                                   // _286
                float4 col2 = lerp(col, tgt, cov1);                                // _307.._310

                float r2   = _OutlineThickness * 2.0f + _LineThickness;            // _311
                float cov2 = SdfBand(a, r2, aa);                                   // _317
                float fade = 1.0f - cov2;                                          // _322.._324
                return float4(col2.rgb * fade, col2.a * fade);
            }
            ENDCG
        }
        Pass
        {
            ZTest Always
            ZWrite Off
            Blend SrcAlpha One
            ColorMask GBA
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../Common/SdfArrowCommon.cginc"
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Start; float4 _End; float4 _Middle;
            float _SideLength; float _Noise;
            float4 _OutlineColor;
            float _LineThickness; float _OutlineThickness;
            float4 _CircleColor; float _CircleNoise; float _HighlightAmount;
            float4 _CarColor; float4 _ThickColor;
            float _ZTestCable; float _IsBehind;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos  = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            void MainlandPolyline(float2 p, float2 a, float2 m, float2 b, out float dOut, out float arcOut)
            {
                float best = 1e5f, arc = 0.0f, acc = 0.0f;
                for (int i = 0; i < 11; i++)
                {
                    float t0 = min((float)i * 0.1f, 1.0f);
                    float t1 = min((float)i * 0.1f + 0.1f, 1.0f);
                    float2 p0 = (1.0f - t0) * (1.0f - t0) * a + 2.0f * t0 * (1.0f - t0) * m + t0 * t0 * b;
                    float2 p1 = (1.0f - t1) * (1.0f - t1) * a + 2.0f * t1 * (1.0f - t1) * m + t1 * t1 * b;
                    float2 seg = p1 - p0;
                    float2 rel = p - p0;
                    float len2 = dot(seg, seg);
                    float t    = clamp(dot(rel, seg) / max(len2, 1e-12f), 0.0f, 1.0f);
                    float2 res = rel - t * seg;
                    float dist = length(res) * (dot(float2(seg.y, -seg.x), rel) > 0.0f ? 1.0f : -1.0f);
                    float len  = sqrt(len2);
                    if (abs(dist) < abs(best)) { best = dist; arc = acc + t * len; }
                    acc += len;
                }
                dOut = best;   // v1.69 修正: 原版 _236/_238 用的是**带符号**距离(_134), 之前在这里就 abs 了
                arcOut = arc;
            }

            float4 frag (v2f i) : SV_Target
            {
                float2 p; SdfJitter(i.wpos.x, i.wpos.z, _Noise, _Time.y, p);
                float d, arc;
                MainlandPolyline(p, _Start.xy, _Middle.xy, _End.xy, d, arc);

                float a = abs(d);                                // _210
                float aa = abs(ddy(a)) + abs(ddx(a));            // _215
                bool behind = _IsBehind > 0.5;

                float d125   = d * 125.0f;
                float arc125 = arc * 125.0f;
                float h1 = SdfFractSin(d * 31250.0f) * _CircleNoise;
                float u1 = arc125 + h1 * 0.005f;
                float h2 = SdfFractSin(u1 * 250.0f) * _CircleNoise;
                float u2 = (d125 + h2 * 0.005f) * 0.8f;
                bool circle = (sin(u1) * sin(u2)) > 0.15f;

                float4 col = behind ? _Color : (circle ? _CircleColor : _Color);
                float4 tgt = _OutlineColor;

                float r1   = _OutlineThickness + _LineThickness;
                float cov1 = SdfBand(a, r1, aa);
                float4 col2 = lerp(col, tgt, cov1);

                float r2   = _OutlineThickness * 2.0f + _LineThickness;
                float cov2 = SdfBand(a, r2, aa);
                float fade = 1.0f - cov2;
                return float4(col2.rgb * fade, col2.a * fade);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
