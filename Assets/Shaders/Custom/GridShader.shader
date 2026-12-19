// 还原自 shader_extract/glsl_exact/Custom__GridShader__03_PS.glsl (FORWARDBASE)
//        + Custom__GridShader__04_PS.glsl (FORWARDADD) + 00_VS.glsl。
//
// 原版就是 Unity Standard 表面着色器改编 (alpha:premul):
//   surf 里算覆盖度 a = (1 - interior) * _GridAlpha * 0.5 (= 03_PS 的 _215), 其余交给 Standard BRDF:
//     Albedo=_Color.rgb, Smoothness=_Glossiness, Metallic=_Metallic, Normal=顶点法线, Alpha=a
//   v1.91 之前的端口把这里简化成 "rgb = _Color.rgb * 顶点色; return float4(rgb*a, a)"
//     —— 完全不走光照: 白光直出 + 预乘, 叠在绿板上就是满屏亮青白线 (PC 参考帧实测线像素
//     ΔR 只有 +1~+4, ΔG +6~+9, ΔB +3~+7; 端口旧实现 ΔR+50 级别)。这就是"颜色怎么变了"。
//   现在改走 Common/SokpopLit.cginc 的 SokpopShadeBasePremul / SokpopShadeAddPremul:
//     与 03_PS/04_PS 同一套 BRDF1_Unity_PBS + SH9 环境光 + 探针盒投影环境反射,
//     并照 PreMultiplyAlpha 的口径: diffColor *= a, 输出 alpha = 1 - oneMinusReflectivity + a*oneMinusReflectivity
//     (= _215*0.96+0.04, metallic=0 时)。
//   注意: 原版顶点色不参与着色 (03_PS 里 COLOR 输入完全没用到), 旧端口乘 i.color.rgb 属于自造。
Shader "Custom/GridShader"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Glossiness ("Smoothness", Range(0.0, 1.0)) = 0.5
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.0
        _LineWidth ("Line Width", Float) = 0.1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Opaque" }
        LOD 200

        Pass
        {
            Tags { "LightMode"="FORWARDBASE" }
            ZTest LEqual
            ZWrite Off
            Blend One OneMinusSrcAlpha
            // 原版 pass_state color_mask=14(GBA): 锁死板面 R 通道, 只提亮 G/B/A。
            ColorMask GBA

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION UNITY_HDR_ON
            #include "UnityCG.cginc"
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ UNITY_HDR_ON
            #include "../Common/SokpopLit.cginc"

            float4 _Color;
            float _Glossiness;
            float _Metallic;
            float _LineWidth;
            // 原版这三个是 Shader.SetGlobalFloat 喂进来的全局量 (WorldManager L790/791/799)
            float _GridWidth;
            float _GridHeight;
            float _GridAlpha;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                // ---- 逐指令照 03_PS L163~L215 ----
                //   _163 = worldX / _GridWidth ; _164 = worldZ / _GridHeight
                //   _167 = frac(cell) + 0.5 ; _176 = frac(_167)  (符号保留)
                //   _181 = _LineWidth - 0.01
                //   上沿: saturate((m-_181)*50) 三次 smooth ; 下沿: saturate((1-(_181+m))*50)
                //   内部 = 两轴四段 smooth 连乘 ; _214 = (1-内部)*_GridAlpha ; _215 = _214*0.5
                float2 cell = i.worldPos.xz / float2(_GridWidth, _GridHeight);
                float2 f = frac(cell) + 0.5;
                float2 fr = frac(f);
                float2 m = float2(f.x >= 0.0 ? fr.x : -fr.x, f.y >= 0.0 ? fr.y : -fr.y);

                float hw = _LineWidth - 0.01;
                float2 up = saturate((m - hw) * 50.0);
                float2 dn = saturate((1.0 - (hw + m)) * 50.0);
                float2 su = up * up * (3.0 - 2.0 * up);
                float2 sd = dn * dn * (3.0 - 2.0 * dn);
                float interior = su.x * su.y * sd.x * sd.y;
                float cov = (1.0 - interior) * _GridAlpha * 0.5;   // 原版 _215

                // 03_PS L240~L443: 法线归一化 → Standard BRDF(主光 + SH 环境光 + 探针盒投影环境反射)
                //   输出色 = diffColor*a 的漫反射 + specColor 的高光/环境项; alpha = a*0.96+0.04(metallic=0)
                return SokpopShadeBasePremul(_Color.rgb, cov, _Glossiness, _Metallic, normalize(i.worldNormal), i.worldPos);
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode"="FORWARDADD" }
            ZTest LEqual
            ZWrite Off
            Blend One One
            // 同 base pass: 原版 color_mask=14(GBA)
            ColorMask GBA

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION UNITY_HDR_ON
            #include "UnityCG.cginc"
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #include "../Common/SokpopLit.cginc"

            float4 _Color;
            float _Glossiness;
            float _Metallic;
            float _LineWidth;
            float _GridWidth;
            float _GridHeight;
            float _GridAlpha;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float3 worldNormal : TEXCOORD0; float3 worldPos : TEXCOORD1; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                // 04_PS 与 03_PS 用同一套覆盖度 (_218/_219) 和同一套 Standard BRDF, 只是逐附加光(无环境项)。
                // v1.90 曾把这里改成 return float4(0,0,0,0) 去掉"自造叠色" —— 但也把原版附加光贡献一并删了;
                // 现在按原版口径用 SokpopShadeAddPremul 还原。
                float2 cell = i.worldPos.xz / float2(_GridWidth, _GridHeight);
                float2 f = frac(cell) + 0.5;
                float2 fr = frac(f);
                float2 m = float2(f.x >= 0.0 ? fr.x : -fr.x, f.y >= 0.0 ? fr.y : -fr.y);

                float hw = _LineWidth - 0.01;
                float2 up = saturate((m - hw) * 50.0);
                float2 dn = saturate((1.0 - (hw + m)) * 50.0);
                float2 su = up * up * (3.0 - 2.0 * up);
                float2 sd = dn * dn * (3.0 - 2.0 * dn);
                float interior = su.x * su.y * sd.x * sd.y;
                float cov = (1.0 - interior) * _GridAlpha * 0.5;   // 原版 _219

                return SokpopShadeAddPremul(_Color.rgb, cov, _Glossiness, _Metallic, normalize(i.worldNormal), i.worldPos);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}