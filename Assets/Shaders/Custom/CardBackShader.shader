// 还原自 shader_extract/glsl_exact/Custom__CardBackShader__08_PS.glsl(基础 pass)。
// 卡背: _MainTex 按 uv 直采 × _Color, Standard BRDF 光照。pass 拓扑: FORWARDBASE/FORWARDADD/DEFERRED(共 3)。
Shader "Custom/CardBackShader"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0.0,1.0)) = 0.5
        _Metallic ("Metallic", Range(0.0,1.0)) = 0.0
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
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE SHADOWS_SOFT UNITY_HDR_ON

            float4 _Color; sampler2D _MainTex; float _Glossiness; float _Metallic;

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
                // 逐指令: Custom__CardBackShader__23_PS.glsl L236/L241
                //   L236 对角斜纹 _225 = min(round(frac((u+v)*10.0))+0.8, 1.0) 调制贴图(0.8/1.0 交替, 共 10 条)
                //   L241 内缩边框 _237 = (u<0.13677685 || u>0.86322314 || v<0.05 || v>0.95) → albedo 置 0
                float2 cbUv = i.uv;
                // v1.85: 原版是 roundEven(frac(x)) —— 恰好 0.5 的斜纹像素取 **0**(band 0.8),
                //   floor(f+0.5) 却是半数进位(取 1), 384² 下正好在一条 1px 对角线上出现亮带差。
                float  cbBand = min(((frac((cbUv.x + cbUv.y) * 10.0) > 0.5) ? 1.0 : 0.0) + 0.8, 1.0);
                float3 cbTex  = tex2D(_MainTex, cbUv).rgb * _Color.rgb * cbBand;
                bool   cbOut  = (cbUv.x < 0.13677685) || (cbUv.x > 0.86322314) || (cbUv.y < 0.05) || (cbUv.y > 0.95);
                float3 albedo = cbOut ? float3(0, 0, 0) : cbTex;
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
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE SHADOWS_SOFT UNITY_HDR_ON

            float4 _Color; sampler2D _MainTex; float _Glossiness; float _Metallic;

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
                float2 cbUv = i.uv;
                // v1.85: 原版是 roundEven(frac(x)) —— 恰好 0.5 的斜纹像素取 **0**(band 0.8),
                //   floor(f+0.5) 却是半数进位(取 1), 384² 下正好在一条 1px 对角线上出现亮带差。
                float  cbBand = min(((frac((cbUv.x + cbUv.y) * 10.0) > 0.5) ? 1.0 : 0.0) + 0.8, 1.0);
                float3 cbTex  = tex2D(_MainTex, cbUv).rgb * _Color.rgb * cbBand;
                bool   cbOut  = (cbUv.x < 0.13677685) || (cbUv.x > 0.86322314) || (cbUv.y < 0.05) || (cbUv.y > 0.95);
                float3 albedo = cbOut ? float3(0, 0, 0) : cbTex;
                float4 col = SokpopShadeAdd(albedo, _Glossiness, _Metallic, normalize(i.worldNormal), i.worldPos);
                col.a = 0.0;
                return col;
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
    }
    Fallback "Diffuse"
}
