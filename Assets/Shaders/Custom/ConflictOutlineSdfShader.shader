// 逐指令还原 Custom__ConflictOutlineSdfShader__03_PS / 04_PS。
// 形状 = 以 _Size.xy 为外框尺寸的矩形边框(世界空间), 距离 = length(max(|p-center| - _Size/2, 0));
// 两层半径: r1 = _OutlineThickness, r2 = 2*_OutlineThickness(_200 = _m8.x + _m8.x)。
// 抖动常量与箭头族不同: 800 / 400 / 200, 0.007 / 0.01, 且不乘 _Noise。
// _m2 无证据取恒等 1; 旧版用 i.uv(局部坐标)当 p, 与原版的世界坐标口径不符。
Shader "Custom/ConflictOutlineSdfShader"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Size ("Size", Vector) = (1,1,1,1)
        _OutlineColor ("Outline Color", Color) = (1,1,1,1)
        _OutlineThickness ("Outline Thickness", Float) = 0.03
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
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Size; float4 _OutlineColor; float _OutlineThickness;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos  = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float SdfFractSin(float x) { return frac(sin(round(x)) * 43758.546875) - 0.5; }

            float4 frag (v2f i) : SV_Target
            {
                float wx = i.wpos.x;
                float wz = i.wpos.z;
                float h1 = SdfFractSin(wx * 800.0);                                   // _106
                float z1 = wz + h1 * 0.007;                                           // _109
                float h2 = SdfFractSin(z1 * 400.0);                                   // _117
                float h3 = SdfFractSin((round(z1 * 10.0) + _Time.y) * 200.0);         // _127.._129
                float x1 = wx + h2 * 0.007 + h3 * 0.01;                               // _130
                float h4 = SdfFractSin((round(x1 * 10.0) + _Time.y) * 200.0);         // _137.._139
                float z2 = z1 + h4 * 0.01;                                            // _147

                float3 c = UNITY_MATRIX_M._m03_m13_m23;                               // cb3._m3
                float2 q = max(abs(float2(x1, z2) - c.xz) - _Size.xy * 0.5, 0.0);     // _162
                float  d = length(q);                                                 // _164

                float aa = abs(ddy(d)) + abs(ddx(d));                                 // _169
                float cov1 = saturate((d - (_OutlineThickness - aa * 0.5)) / max(aa, 1e-9));   // _173.._178
                float4 col = lerp(_Color, _OutlineColor, cov1);                       // _192.._199

                float r2   = _OutlineThickness + _OutlineThickness;                   // _200
                float cov2 = saturate((d - (r2 - aa * 0.5)) / max(aa, 1e-9));         // _206

                float fade = 1.0 - cov2;                                             // _211.._213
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
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Size; float4 _OutlineColor; float _OutlineThickness;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 wpos : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos  = UnityObjectToClipPos(v.vertex);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float SdfFractSin(float x) { return frac(sin(round(x)) * 43758.546875) - 0.5; }

            float4 frag (v2f i) : SV_Target
            {
                float wx = i.wpos.x;
                float wz = i.wpos.z;
                float h1 = SdfFractSin(wx * 800.0);
                float z1 = wz + h1 * 0.007;
                float h2 = SdfFractSin(z1 * 400.0);
                float h3 = SdfFractSin((round(z1 * 10.0) + _Time.y) * 200.0);
                float x1 = wx + h2 * 0.007 + h3 * 0.01;
                float h4 = SdfFractSin((round(x1 * 10.0) + _Time.y) * 200.0);
                float z2 = z1 + h4 * 0.01;

                float3 c = UNITY_MATRIX_M._m03_m13_m23;
                float2 q = max(abs(float2(x1, z2) - c.xz) - _Size.xy * 0.5, 0.0);
                float  d = length(q);

                float aa = abs(ddy(d)) + abs(ddx(d));
                float cov1 = saturate((d - (_OutlineThickness - aa * 0.5)) / max(aa, 1e-9));
                float4 col = lerp(_Color, _OutlineColor, cov1);
                float r2 = _OutlineThickness + _OutlineThickness;
                float cov2 = saturate((d - (r2 - aa * 0.5)) / max(aa, 1e-9));
                float fade = 1.0 - cov2;
                return float4(col.rgb * fade, col.a * fade);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
