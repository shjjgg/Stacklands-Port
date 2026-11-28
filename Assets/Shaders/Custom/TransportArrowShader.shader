// 逐指令还原 Custom__TransportArrowShader__03_PS / 04_PS。
// 形状 = 二次贝塞尔(_Start/_Middle/_End)按 t=0..1 step 0.1 拆 10 段后的折线距离; 颜色按弧长取:
//   中心线且 fract(弧长*8)>0.8  -> _LineColor 虚线;
//   距中心 0.01..0.03 的环带(车标) -> _CarColor;
//   其余 -> _Color; 外圈向 _OutlineColor 过渡, 再按 2*outline+line 淡出。
// 槽位: _m4=_Color, _m5=_OutlineColor, _m6=_LineColor, _m7=_CarColor,
//       _m8=_Start, _m10=_End, _m12=_Middle, _m14=(line,outline,noise,side), _m15.x=车标间距。
// _m2 无证据取恒等 1。
Shader "Custom/TransportArrowShader"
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
        _LineColor ("Line Color", Color) = (1,1,1,1)
        _LineThickness ("Line Thickness", Float) = 0.1
        _OutlineThickness ("Outline Thickness", Float) = 0.1
        _CarColor ("Car Color", Color) = (1,1,1,1)
        _HighlightAmount ("Highlight Amount", Float) = 1
        _ZTestCable ("ZTest Cable", Float) = 4
        _IsBehind ("Is Behind", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            ZTest LEqual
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
            float4 _OutlineColor; float4 _LineColor;
            float _LineThickness; float _OutlineThickness;
            float4 _CarColor; float _HighlightAmount; float _ZTestCable; float _IsBehind;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos  = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float wx = i.wpos.x, wz = i.wpos.z;
                float h1 = SdfFractSin(wx * 1000.0);
                float z1 = wz + h1 * _Noise * 0.005;
                float h2 = SdfFractSin(z1 * 500.0);
                float x1 = wx + h2 * _Noise * 0.005;

                float best, arc;
                SdfBezierPolyline(float2(x1, z1), _Start.xy, _Middle.xy, _End.xy, best, arc);

                float a  = abs(best);                                   // _212
                float aa = abs(ddx(a)) + abs(ddy(a));                   // _217

                bool dash  = (frac(arc * 8.0) > 0.8) && (a < _LineThickness * 0.5);   // _218/_227
                float ph   = frac(arc * 2.5);                           // _219.._221
                float ph2  = (arc * 2.5 >= 0.0) ? ph : (-ph);           // _247
                float b0   = (best < 0.0) ? (4.0 - ph2 * 4.0) : (ph2 * 4.0);   // _258 前半
                float b1   = b0 - (frac(_HighlightAmount * 0.5) * 4.0 + 2.0);
                float b2   = b1 + 4.0;                                  // _259
                bool car   = (min(abs(b2), abs(b1)) < 0.3) && (a > 0.01) && (a < 0.03);  // _267

                float4 base = car ? _CarColor : (dash ? _LineColor : _Color);   // _274.._277

                float r1   = _OutlineThickness + _LineThickness;         // _280
                float cov1 = SdfBand(a, r1, aa);                         // _287
                float4 col = lerp(base, _OutlineColor, cov1);            // _298.._301

                float r2   = _OutlineThickness * 2.0 + _LineThickness;   // _302
                float cov2 = SdfBand(a, r2, aa);                         // _308
                float fade = 1.0 - cov2;
                return float4(col.rgb * fade, col.a * fade);
            }
            ENDCG
        }
        Pass
        {
            ZTest LEqual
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
            float4 _OutlineColor; float4 _LineColor;
            float _LineThickness; float _OutlineThickness;
            float4 _CarColor; float _HighlightAmount; float _ZTestCable; float _IsBehind;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos  = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float wx = i.wpos.x, wz = i.wpos.z;
                float h1 = SdfFractSin(wx * 1000.0);
                float z1 = wz + h1 * _Noise * 0.005;
                float h2 = SdfFractSin(z1 * 500.0);
                float x1 = wx + h2 * _Noise * 0.005;

                float best, arc;
                SdfBezierPolyline(float2(x1, z1), _Start.xy, _Middle.xy, _End.xy, best, arc);

                float a  = abs(best);
                float aa = abs(ddx(a)) + abs(ddy(a));

                bool dash = (frac(arc * 8.0) > 0.8) && (a < _LineThickness * 0.5);
                float ph   = frac(arc * 2.5);
                float ph2  = (arc * 2.5 >= 0.0) ? ph : (-ph);
                float b0   = (best < 0.0) ? (4.0 - ph2 * 4.0) : (ph2 * 4.0);
                float b1   = b0 - (frac(_HighlightAmount * 0.5) * 4.0 + 2.0);
                float b2   = b1 + 4.0;
                bool car = (min(abs(b2), abs(b1)) < 0.3) && (a > 0.01) && (a < 0.03);

                float4 base = car ? _CarColor : (dash ? _LineColor : _Color);

                float r1   = _OutlineThickness + _LineThickness;
                float cov1 = SdfBand(a, r1, aa);
                float4 col = lerp(base, _OutlineColor, cov1);
                float r2   = _OutlineThickness * 2.0 + _LineThickness;
                float cov2 = SdfBand(a, r2, aa);
                float fade = 1.0 - cov2;
                return float4(col.rgb * fade, col.a * fade);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
