// 还原自 shader_extract/glsl_exact/Custom__CardShaderTest__16_PS.glsl(基础 pass)。
// 卡面合成: _MainTex 卡底 × _Color; _IconTex 图标 × _IconColor; _HasSecondaryIcon>0.5 时叠 _SecondaryTex;
// _RainbowTex 按 sin/cos 扭曲(±0.02) 作闪膜, 权重 _Foil × _SparkleIntensity;
// _Damaged>0.5 时叠 _DamagedTex(其余为 _DamagedBorderColor 边框);
// _ShineStrength/_BigShineStrength 为对角高光强度(cb0._m15/_m18 分支与 asm 一致)。Standard BRDF 光照。
// pass 拓扑: FORWARDBASE / FORWARDADD / DEFERRED / SHADOWCASTER。
Shader "Custom/CardShaderTest"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Color2 ("Color2", Color) = (1,1,1,1)
        _Foil ("Foil", Float) = 0
        _Damaged ("Damaged", Float) = 0
        _IconColor ("Icon Color", Color) = (1,1,1,1)
        _ShineStrength ("Shine Strength", Float) = 1
        _BigShineStrength ("Big Shine Strength", Float) = 1
        _HasSecondaryIcon ("Has Secondary Icon", Float) = 0
        _HasOutputDir ("Has Output Dir", Float) = 0
        _IsChest ("Is Chest", Float) = 0
        _MainTex ("Albedo", 2D) = "white" {}
        _IconTex ("Icon", 2D) = "white" {}
        // v0.74: 图标/卡面插画在安卓包里可能位于图集, 只采 0..1 会采到整张图集(整卡被插画糊住)。
        // 这里补一个 UV 矩形(scale/offset), 由运行时按 IconRenderer.sprite 的真实矩形注入;
        // 独立贴图时恒为 (1,1,0,0), 行为与原版完全一致。
        _IconUV ("Icon UV xy=scale zw=offset", Vector) = (1,1,0,0)
        _FlipIcon ("Flip Icon X", Float) = 0
        _IconZoom ("Icon Zoom", Float) = 1.75
        _SecondaryTex ("Secondary", 2D) = "white" {}
        _RainbowTex ("Rainbow", 2D) = "white" {}
        _DamagedTex ("Damaged", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0.0,1.0)) = 0.5
        _Metallic ("Metallic", Range(0.0,1.0)) = 0.0
        _SparkleIntensity ("Sparkle Intensity", Float) = 1
        _BorderColor ("Border Color", Color) = (1,1,1,1)
        _DamagedBorderColor ("Damaged Border Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        // v1.66: 卡面顶点处理器要读 unity_ObjectToWorld(算 worldPos/worldNormal)。
        // 一旦被动态合批/GPU 实例化合并, 同材质的多张"同名卡"会共用一个物体矩阵,
        // 卡纸四边形被压到一处或退化 → 只剩 TMP 名字和计数徽标, 就是"同名卡一出现就坏"。
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }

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
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Color2;
            float _Foil; float _Damaged; float4 _IconColor;
            float _ShineStrength; float _BigShineStrength;
            float _HasSecondaryIcon; float _HasOutputDir; float _IsChest;
            sampler2D _MainTex; sampler2D _IconTex; sampler2D _SecondaryTex;
            float _FlipIcon;
            float _IconZoom; float4 _IconUV;
            sampler2D _RainbowTex; sampler2D _DamagedTex;
            float _Glossiness; float _Metallic; float _SparkleIntensity;
            float4 _BorderColor; float4 _DamagedBorderColor;

            #include "../Common/CardAlbedo.cginc"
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

            float Hash01(float x) { return frac(sin(round(x)) * 43758.546875); }

            float4 frag(v2f i) : SV_Target
            {
                // ---- 直译自 glsl_exact/Custom__CardShaderTest__42_PS.glsl ----
                // 几何(原版 _145.._175):
                //   _161 = (1-uv.x) - 0.5        → iconUv.x = (0.5-uv.x)*zoom + 0.5   (X 恒镜像)
                //   _162 = (1-uv.y) - pivot      → iconUv.y = (1-uv.y-pivot)*zoom + pivot
                //   pivot: 双标志 0.55 / 单标志 0.5 / 无标志 0.45;  zoom: 有标志 2.0 / 无标志 1.75
                // 颜色(原版 _182.._333):
                //   卡底 _300 = 1 - t0.x*inside → paper = lerp(_Color,_Color2,_300); _MainTex 运行时恒白 ⇒ paper = _Color
                //   光晕 _277.._299: |iconUv-0.5| 半径 0.4004 的软环 → _Color2
                //   图标 _321 = 1 - t1.x*inside → ink = lerp(_Color, _IconColor, _321)
                //   albedo = lerp(光晕, ink, t1.a*inside)  ← 原版 _315/_331 的 lerp 结构
                float3 albedo = CardAlbedo(i.uv, i.worldPos);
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
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color; float4 _Color2; float4 _IconColor; float4 _BorderColor;
            float _Foil; float _Damaged; float _ShineStrength; float _SparkleIntensity;
            float _HasSecondaryIcon; float _IsChest; float _HasOutputDir;
            float _FlipIcon; float4 _IconUV;
            sampler2D _MainTex; sampler2D _IconTex; sampler2D _SecondaryTex; sampler2D _RainbowTex; sampler2D _DamagedTex;
            float _Glossiness; float _Metallic;

            #include "../Common/CardAlbedo.cginc"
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
                float3 albedo = CardAlbedo(i.uv, i.worldPos);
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
