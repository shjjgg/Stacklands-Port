// 逐指令还原 Custom__ConveyorArrowShader__03_PS / 04_PS。
// 与 ArrowSdfShader 同几何(主干 + ±45° 头翼), 但只有一层圆角, 半径 = _LineThickness(_m10.x);
// 没有第二层 outline 衰减(_254 = col*(1-cov), alpha 同)。_m2 无证据取恒等 1。
Shader "Custom/ConveyorArrowShader"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Start ("Start", Vector) = (1,1,1,1)
        _End ("End", Vector) = (1,1,1,1)
        _SideLength ("Side Length", Float) = 0.05
        _Noise ("Noise", Float) = 1
        _OutlineColor ("Outline Color", Color) = (1,1,1,1)
        _LineThickness ("Line Thickness", Float) = 0.01
        _OutlineThickness ("Outline Thickness", Float) = 0.02
        _Filled ("Filled", Float) = 0.04
        _Gap ("Gap", Float) = 0.05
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

            float4 _Color; float4 _Start; float4 _End;
            float _SideLength; float _Noise;
            float4 _OutlineColor;
            float _LineThickness; float _OutlineThickness; float _Filled; float _Gap;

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
                float d  = SdfArrowDist(p, _Start.xy, _End.xy, _SideLength);
                float aa = abs(ddy(d)) + abs(ddx(d));
                float cov = SdfBand(d, _LineThickness, aa);
                float4 col = lerp(_Color, _OutlineColor, cov);
                float fade = 1.0 - cov;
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

            float4 _Color; float4 _Start; float4 _End;
            float _SideLength; float _Noise;
            float4 _OutlineColor;
            float _LineThickness; float _OutlineThickness; float _Filled; float _Gap;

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
                float d  = SdfArrowDist(p, _Start.xy, _End.xy, _SideLength);
                float aa = abs(ddy(d)) + abs(ddx(d));
                float cov = SdfBand(d, _LineThickness, aa);
                float4 col = lerp(_Color, _OutlineColor, cov);
                float fade = 1.0 - cov;
                return float4(col.rgb * fade, col.a * fade);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
