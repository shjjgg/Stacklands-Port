// 逐指令还原 Custom__EnergyCableShader__03_PS / 04_PS。
// 形状 = 二次贝塞尔(_Start/_Middle/_End) 折线距离 best + 沿弧长的正弦摆动 0.02*sin(arc*40);
// _DrawCircle>0.5 时再与端点圆(半径 0.03)取 min。
// 颜色: 40 周期的脉冲条(_299)在 _Color 上叠一层; 外圈按 (line)/(2*outline+line) 两级衰减;
// _IsBehind<0.5 走"带脉冲"那套, 否则走基础那套(_361.._363)。
// 槽位: _m4=_Color, _m5=_OutlineColor, _m7=_Start, _m9=_End, _m11=_Middle,
//       _m13=(line,outline,noise,highlight), _m14=(DrawCircle,IsBehind,...)。_m2 取恒等 1。
Shader "Custom/EnergyCableShader"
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
        _SecondColor ("Second Color", Color) = (1,1,1,1)
        _DrawCircle ("Draw Circle", Float) = 0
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
            float4 _SecondColor; float _DrawCircle; float _ZTestCable; float _IsBehind;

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
                float2 p; SdfJitter(i.wpos.x, i.wpos.z, _Noise, _Time.y, p);
                float best, arc;
                SdfBezierPolyline(p, _Start.xy, _Middle.xy, _End.xy, best, arc);

                float s40    = sin(arc * 40.0);                          // _234.._235
                float dCirc  = length(p - _End.xy) - 0.03;               // _252
                float dWave  = abs(best + s40 * 0.02);                          // _253
                float dWave2 = abs(best - s40 * 0.02);                          // _325 (减号相位)                   // _253
                float d      = (_DrawCircle > 0.5) ? min(dCirc, dWave) : dWave;   // _255
                float aa     = abs(ddy(d)) + abs(ddx(d));                // _260

                float r1     = _OutlineThickness + _LineThickness;        // _268
                float cov1   = SdfBand(d, r1, aa);                       // _275
                float4 colA  = lerp(_Color, _OutlineColor, cov1);        // _293.._296

                bool  pulse  = (-0.5 - d * 40.0) < cos(arc * 40.0);      // _299
                float covL   = SdfBand(d, _LineThickness, aa);           // _305
                float4 colB  = pulse ? lerp(colA, _Color, covL) : colA;  // _314.._317

                float r2     = _OutlineThickness * 2.0 + _LineThickness; // _318
                // v1.85 修正: colC 的混合用的是 **r1 半径上的波线带**(_328 = clamp((_325-_270)/_273),
                //   _270/_273 都是 r1=_268 的 AA 边界), 不是 r2 —— 之前拿 r2 算, 波线到 r1..r2 之间
                //   本该描边的地方被涂成 _Color(红), 真机上表现为电线上多出一条红色内边。
                float cov2   = SdfBand(dWave2, r1, aa);                  // _328
                float4 colC  = lerp(colB, _OutlineColor, cov2);          // _333.._336
                float cov3   = SdfBand(dWave2, r2, aa) * SdfBand(d, r2, aa); // _337.._340

                bool behind  = _IsBehind < 0.5;                          // _263
                if (!behind)                                             // _349.._352: 前景直接 line+in -> out
                    return float4(lerp(_Color.rgb, _OutlineColor.rgb, covL) * (1.0 - cov1), 1.0);
                float fade   = 1.0 - cov3;                               // _361.._363
                return float4(colC.rgb * fade, 1.0);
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
            float4 _SecondColor; float _DrawCircle; float _ZTestCable; float _IsBehind;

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
                float2 p; SdfJitter(i.wpos.x, i.wpos.z, _Noise, _Time.y, p);
                float best, arc;
                SdfBezierPolyline(p, _Start.xy, _Middle.xy, _End.xy, best, arc);

                float s40   = sin(arc * 40.0);
                float dCirc = length(p - _End.xy) - 0.03;
                float dWave = abs(best + s40 * 0.02);
                float dWave2 = abs(best - s40 * 0.02);                     // _325: 减号相位
                float d     = (_DrawCircle > 0.5) ? min(dCirc, dWave) : dWave;
                float aa    = abs(ddy(d)) + abs(ddx(d));

                float r1    = _OutlineThickness + _LineThickness;
                float cov1  = SdfBand(d, r1, aa);
                float4 colA = lerp(_Color, _OutlineColor, cov1);

                bool  pulse = (-0.5 - d * 40.0) < cos(arc * 40.0);         // _299
                float covL  = SdfBand(d, _LineThickness, aa);
                float4 colB = pulse ? lerp(colA, _Color, covL) : colA;

                float r2    = _OutlineThickness * 2.0 + _LineThickness;
                float cov2  = SdfBand(dWave2, r1, aa);                     // _328 用 r1 半径
                float4 colC = lerp(colB, _OutlineColor, cov2);
                float cov3  = SdfBand(dWave2, r2, aa) * SdfBand(d, r2, aa); // _337.._340

                bool behind = _IsBehind < 0.5;
                if (!behind)                                               // _349.._352
                    return float4(lerp(_Color.rgb, _OutlineColor.rgb, covL) * (1.0 - cov1), 1.0);
                float fade  = 1.0 - cov3;
                return float4(colC.rgb * fade, 1.0);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
