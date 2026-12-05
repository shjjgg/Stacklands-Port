// 还原自 shader_extract/glsl_exact/Custom__GenericCardShader__08_PS.glsl。
// 通用卡面: 以 _Size.xy 为半尺寸的圆角矩形 (_Size.z 为圆角半径) 作为卡体 alpha/边框,
// 逐指令还原: albedo = _Color*(1-saturate(len(max(|uv|-(_Size-_BorderThickness),0))/aa)), 抖动与 aa 按 16_PS。
Shader "Custom/GenericCardShader"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Size ("Size", Vector) = (0,0,0,0)
        _BorderThickness ("Border Thickness", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }

        Pass
        {
            Tags { "LightMode"="FORWARDBASE" }
            ZTest LEqual
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "../Common/SokpopLit.cginc"
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Size; float _BorderThickness;
            float _Glossiness; float _Metallic;

            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float3 worldNormal:TEXCOORD0; float3 worldPos:TEXCOORD1; float2 uv:TEXCOORD2; float4 color:TEXCOORD3; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = v.uv; o.color = v.color;
                return o;
            }

            // 按 Custom__GenericCardShader__16_PS L163~L218 逐条直译(朝色之前的全部算式)
            float HashSpan(float x) { return frac(sin(round(x)) * 43758.546875) - 0.5; }

            float4 frag(v2f i) : SV_Target
            {
                // L163/L164: v 先做 (uv.y-0.5)*0.33333 压缩, x 保持原 uv
                float  vy0 = (i.uv.y - 0.5) * 0.33333334;
                float  aa  = max(abs(ddx(vy0)) + abs(ddy(vy0)), 1e-5);   // L170 (抖动前)
                float  h1  = HashSpan((i.uv.y - 0.5) * 150.0);             // L165/L173~L175 相位是 (uv-0.5)*150
                float  ux  = i.uv.x + h1 * 0.005;                          // L178
                float  h2  = HashSpan(ux * 150.0);                         // L179~L184
                float  vy  = vy0 + h2 * 0.0016666667;                      // L200

                // L195/L196: 半尺寸 = _Size.xy - _BorderThickness (同一标量)
                float2 halfSize = float2(_Size.x - _BorderThickness, _Size.y - _BorderThickness);
                float  d  = length(max(float2(abs(ux) - halfSize.x, abs(vy) - halfSize.y), 0.0)) / aa; // L199~L206
                float  k  = min(d, 1.0);                                   // L207

                float3 albedo = _Color.rgb * (1.0 - k);                    // L216~L218
                float4 col = SokpopShadeBase(albedo, _Glossiness, _Metallic, normalize(i.worldNormal), i.worldPos);
                col.a = 1.0;                                               // 原版 SV_Target.w = 1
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

            float4 _Color; float4 _Size; float _BorderThickness;
            float _Glossiness; float _Metallic;

            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float3 worldNormal:TEXCOORD0; float3 worldPos:TEXCOORD1; float2 uv:TEXCOORD2; float4 color:TEXCOORD3; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = v.uv; o.color = v.color;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                // 与主 pass 同一 albedo 算式(附加光 pass 的原版同族)
                float  vy0 = (i.uv.y - 0.5) * 0.33333334;
                float  aa  = max(abs(ddx(vy0)) + abs(ddy(vy0)), 1e-5);
                float  ux  = i.uv.x + (frac(sin(round((i.uv.y - 0.5) * 150.0)) * 43758.546875) - 0.5) * 0.005;
                float  vy  = vy0 + (frac(sin(round(ux * 150.0)) * 43758.546875) - 0.5) * 0.0016666667;
                float2 halfSize = float2(_Size.x - _BorderThickness, _Size.y - _BorderThickness);
                float  k = min(length(max(float2(abs(ux) - halfSize.x, abs(vy) - halfSize.y), 0.0)) / aa, 1.0);
                float3 albedo = _Color.rgb * (1.0 - k);
                float3 n = normalize(i.worldNormal);
                float ndl = saturate(dot(n, normalize(UnityWorldSpaceLightDir(i.worldPos))));
                return float4(_LightColor0.rgb * ndl * albedo, 0.0);
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode"="DEFERRED" }
            ZTest LEqual
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; };
            struct v2f { float4 pos:SV_POSITION; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); return o; }
            float4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode"="SHADOWCASTER" }
            ZTest LEqual
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; };
            struct v2f { float4 pos:SV_POSITION; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityClipSpaceShadowCasterPos(v.vertex, v.normal);
                o.pos = UnityApplyLinearShadowBias(o.pos);
                return o;
            }
            float4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
