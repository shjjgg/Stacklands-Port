// 逐指令还原 Custom__SewerPipeShader__03_PS / 04_PS。
// 形状 = 两段折线(Start→中点(_Start+_End)/2→End), 循环 3 次取最近段距离 + 弧长累加;
// 纹: fract(arc*3.5)>0.8 为"深槽段", 槽段颜色取 _ThickColor 且距离压缩 0.8,
//     边缘还有一圈按 r1(0.3~1.1) / 非槽段(0.3~0.8) 判定的提亮带。
// 槽位: _m4=_Color, _m6=_OutlineColor, _m7=_ThickColor, _m9=_Start, _m11=_End,
//       _m13=(line,outline,noise,highlight)。_m5 为标量、无属性可对 → 取 1.0(文件内注明)。_m2 取恒等 1。
Shader "Custom/SewerPipeShader"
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
        _LineThickness ("Line Thickness", Float) = 0.003
        _OutlineThickness ("Outline Thickness", Float) = 0.01
        _ThickColor ("Thick Color", Color) = (1,1,1,1)
        _HighlightAmount ("Highlight Amount", Float) = 1
        _ZTestCable ("_ZTestCable", Float) = 0
        _IsBehind ("Is Behind", Float) = 0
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
            float4 _ThickColor; float _HighlightAmount; float _ZTestCable; float _IsBehind;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos  = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            // 两段折线: A=Start, M=(Start+End)/2, B=End (对应原版 3 次循环)
            void SewerPolyline(float2 p, float2 a, float2 m, float2 b, out float dOut, out float arcOut)
            {
                float best = 1e5f, arc = 0.0f;
                float2 pts[3] = { a, m, b };
                float acc = 0.0f;
                for (int i = 0; i < 2; i++)
                {
                    float2 s = pts[i], e = pts[i+1];
                    float2 seg = e - s;
                    float2 rel = p - s;
                    float len2 = dot(seg, seg);
                    float t    = clamp(dot(rel, seg) / len2, 0.0f, 1.0f);
                    float2 res = rel - t * seg;
                    float dist = length(res) * (dot(float2(seg.y, -seg.x), rel) > 0.0f ? 1.0f : -1.0f);
                    float len  = sqrt(len2);
                    if (abs(dist) < abs(best)) { best = dist; arc = acc + t * len; }
                    acc += len;
                }
                dOut = abs(best);
                arcOut = arc;
            }

            float4 frag (v2f i) : SV_Target
            {
                float2 p; SdfJitter(i.wpos.x, i.wpos.z, _Noise, _Time.y, p);
                float d, arc;
                SewerPolyline(p, _Start.xy, (_Start.xy + _End.xy) * 0.5f, _End.xy, d, arc);

                float a   = abs(d);                                    // _202
                float aa  = abs(ddy(a)) + abs(ddx(a));                 // _207
                float st  = arc * 3.5f;                                // _208
                bool  groove = frac(st) > 0.8f;                        // _210
                float dS  = groove ? a * 0.8f : a;                     // _213
                float r1  = _OutlineThickness + _LineThickness;        // _218

                float cov1 = SdfBand(dS, r1, aa);                      // _225
                float4 base = groove ? _ThickColor : _Color;           // _237.._239
                // 边缘提亮带 _258
                float dd = -d;                                         // _244: 原版用带符号距离取反, 带在"内侧"
                bool edge = groove ? (dd < r1 * 1.1f && dd > r1 * 0.5f)
                                   : (dd < r1 * 0.8f && dd > r1 * 0.3f);
                float4 lit = edge ? float4(base.r * _HighlightAmount, base.g * _HighlightAmount, base.b * _HighlightAmount, base.a) : base;

                float4 col2 = lerp(lit, _OutlineColor, cov1);          // _275.._277 (+alpha 1→_OutlineColor.a)
                float  a2   = lerp(1.0f, _OutlineColor.a, cov1);       // _278

                float r2   = _OutlineThickness * 2.0f + _LineThickness; // _279
                float cov2 = SdfBand(dS, r2, aa);                        // _285
                float fade = 1.0f - cov2;                               // _290.._292
                return float4(col2.rgb * fade, a2 * fade);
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
            float4 _ThickColor; float _HighlightAmount; float _ZTestCable; float _IsBehind;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos  = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            void SewerPolyline(float2 p, float2 a, float2 m, float2 b, out float dOut, out float arcOut)
            {
                float best = 1e5f, arc = 0.0f;
                float2 pts[3] = { a, m, b };
                float acc = 0.0f;
                for (int i = 0; i < 2; i++)
                {
                    float2 s = pts[i], e = pts[i+1];
                    float2 seg = e - s;
                    float2 rel = p - s;
                    float len2 = dot(seg, seg);
                    float t    = clamp(dot(rel, seg) / len2, 0.0f, 1.0f);
                    float2 res = rel - t * seg;
                    float dist = length(res) * (dot(float2(seg.y, -seg.x), rel) > 0.0f ? 1.0f : -1.0f);
                    float len  = sqrt(len2);
                    if (abs(dist) < abs(best)) { best = dist; arc = acc + t * len; }
                    acc += len;
                }
                dOut = abs(best);
                arcOut = arc;
            }

            float4 frag (v2f i) : SV_Target
            {
                float2 p; SdfJitter(i.wpos.x, i.wpos.z, _Noise, _Time.y, p);
                float d, arc;
                SewerPolyline(p, _Start.xy, (_Start.xy + _End.xy) * 0.5f, _End.xy, d, arc);

                float a  = abs(d);
                float aa = abs(ddy(a)) + abs(ddx(a));
                bool  groove = frac(arc * 3.5f) > 0.8f;
                float dS = groove ? a * 0.8f : a;
                float r1 = _OutlineThickness + _LineThickness;
                float cov1 = SdfBand(dS, r1, aa);
                float4 base = groove ? _ThickColor : _Color;
                float dd = -d;                                         // _244: 原版用带符号距离取反, 带在"内侧"
                bool edge = groove ? (dd < r1 * 1.1f && dd > r1 * 0.5f)
                                   : (dd < r1 * 0.8f && dd > r1 * 0.3f);
                float4 lit = edge ? float4(base.r * _HighlightAmount, base.g * _HighlightAmount, base.b * _HighlightAmount, base.a) : base;
                float4 col2 = lerp(lit, _OutlineColor, cov1);
                float  a2   = lerp(1.0f, _OutlineColor.a, cov1);
                float r2 = _OutlineThickness * 2.0f + _LineThickness;
                float cov2 = SdfBand(dS, r2, aa);
                float fade = 1.0f - cov2;
                return float4(col2.rgb * fade, a2 * fade);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
