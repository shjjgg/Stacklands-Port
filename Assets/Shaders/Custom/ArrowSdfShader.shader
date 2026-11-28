// 逐指令还原 Custom__ArrowSdfShader__03_PS / 04_PS (两 pass 数学完全相同, 仅 Blend 不同)。
// 槽位: _m4 = _Color(内), _m5 = _OutlineColor(外), _m6 = _Start.xy, _m8 = _End.xy,
//       _m10 = (_LineThickness, _OutlineThickness, _SideLength, _Noise)。
// _m2 无证据(属性表里没有能对上它的白色项), 取恒等 1; 顶点色 TEXCOORD2 在 VS 里被写成 0。
// 几何 = min(主干段, ±45° 头翼两段), 与端口旧版"单条线段"不同。
Shader "Custom/ArrowSdfShader"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Start ("Start", Vector) = (1,1,1,1)
        _End ("End", Vector) = (1,1,1,1)
        _SideLength ("Side Length", Float) = 0.5
        _Noise ("Noise", Float) = 1
        _OutlineColor ("Outline Color", Color) = (1,1,1,1)
        _LineThickness ("Line Thickness", Float) = 0.1
        _OutlineThickness ("Outline Thickness", Float) = 0.1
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

            float4 _Color;
            float4 _Start;
            float4 _End;
            float _SideLength;
            float _Noise;
            float4 _OutlineColor;
            float _LineThickness;
            float _OutlineThickness;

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
                float d = SdfArrowDist(p, _Start.xy, _End.xy, _SideLength);

                float aa = abs(ddy(d)) + abs(ddx(d));

                float r1   = _OutlineThickness + _LineThickness;        // _226
                float cov1 = SdfBand(d, r1, aa);                        // _233
                float4 col = lerp(_Color, _OutlineColor, cov1);         // _251.._254

                float r2   = _OutlineThickness * 2.0 + _LineThickness;  // _255
                float cov2 = SdfBand(d, r2, aa);                        // _261

                float fade = 1.0 - cov2;                                // _266.._268
                return float4(col.rgb * fade, col.a * fade);            // _246.._248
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

            float4 _Color;
            float4 _Start;
            float4 _End;
            float _SideLength;
            float _Noise;
            float4 _OutlineColor;
            float _LineThickness;
            float _OutlineThickness;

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
                float d = SdfArrowDist(p, _Start.xy, _End.xy, _SideLength);
                float aa = abs(ddy(d)) + abs(ddx(d));
                float r1   = _OutlineThickness + _LineThickness;
                float cov1 = SdfBand(d, r1, aa);
                float4 col = lerp(_Color, _OutlineColor, cov1);
                float r2   = _OutlineThickness * 2.0 + _LineThickness;
                float cov2 = SdfBand(d, r2, aa);
                float fade = 1.0 - cov2;
                return float4(col.rgb * fade, col.a * fade);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
