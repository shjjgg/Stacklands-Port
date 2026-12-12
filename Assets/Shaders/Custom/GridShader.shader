// 还原自 shader_extract/glsl_exact/Custom__GridShader__03_PS.glsl。
// 棋盘格地面: uv 空间按 _LineWidth 画网格线, 线与格子用 _Color 与其乘子色, 受环境光/主光影响,
// 混合为 One OneMinusSrcAlpha(premultiplied)。第二 pass 为 FORWARDADD(Blend One One) 逐光叠加。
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

        Pass
        {
            Tags { "LightMode"="FORWARDBASE" }
            ZTest LEqual
            ZWrite Off
            Blend One OneMinusSrcAlpha
            // 原版 pass_state color_mask=14(GBA): 锁死板面 R 通道, 只提亮 G/B。
            //   v1.86 复核: PC 参考帧实测线像素 ΔR≈+1~+4 / ΔG≈+6~+9 / ΔB≈+3~+7, 与"R 不动"一致;
            //   早前"三通道同步提亮"的判断来自压缩噪点, 已纠正, 不再偏离。
            ColorMask GBA

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION UNITY_HDR_ON
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON
            #pragma multi_compile __ UNITY_HDR_ON

            float4 _Color;
            float _Glossiness;
            float _Metallic;
            float _LineWidth;
            // 原版这三个是 Shader.SetGlobalFloat 喂进来的全局量(WorldManager L790/791/799)
            float _GridWidth;
            float _GridHeight;
            float _GridAlpha;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldNormal : TEXCOORD1;
                float4 color : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                // ---- 逐指令照 03_PS L163~L215 重写 (此前这里是自造的 0.55/0.45 与 max(lineCov,0.35)) ----
                //   _163 = worldX / _GridWidth ; _164 = worldZ / _GridHeight
                //   _167 = frac(cell) + 0.5 ; _176 = frac(_167)  (符号保留)
                //   _181 = _LineWidth - 0.01
                //   上沿: saturate((m-_181)*50) 三次 smooth ; 下沿: saturate((1-(_181+m))*50)
                //   内部 = 两轴四段 smooth 连乘 ; _214 = (1-内部)*_GridAlpha ; _215 = _214*0.5
                //   alpha = _215*0.96 + 0.04  (0.96 = 1-_EmissionColor.g, _EmissionColor=(0,0,0,1))
                // UV 那一套已删, 原版根本不看 uv, 只看世界坐标 xz。
                float2 cell = i.worldPos.xz / float2(_GridWidth, _GridHeight);
                float2 f = frac(cell) + 0.5;
                float2 fr = frac(f);
                float2 m = float2(f.x >= 0.0 ? fr.x : -fr.x, f.y >= 0.0 ? fr.y : -fr.y);

                float hw = _LineWidth - 0.01;                 // 0.02 -> 0.01
                float2 up = saturate((m - hw) * 50.0);
                float2 dn = saturate((1.0 - (hw + m)) * 50.0);
                float2 su = up * up * (3.0 - 2.0 * up);
                float2 sd = dn * dn * (3.0 - 2.0 * dn);
                float interior = su.x * su.y * sd.x * sd.y;   // 格子内部 = 1, 线附近 = 0
                float cov = (1.0 - interior) * _GridAlpha * 0.5;
                float alpha = cov * 0.96 + 0.04;

                float3 rgb = _Color.rgb * i.color.rgb;
                // 原版尾段把线色乘进 albedo 后走 BRDF1_Unity_PBS; 这条 overlay 只闪 0.3 秒,
                // 这里保留 albedo 直出 + 预乘, 不再叠自造的 0.55/0.45 与 0.5+0.5*_Glossiness。
                return float4(rgb * alpha, alpha);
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
            #include "Lighting.cginc"
            #pragma multi_compile __ STEREO_INSTANCING_ON UNITY_SINGLE_PASS_STEREO STEREO_MULTIVIEW_ON STEREO_CUBEMAP_RENDER_ON INSTANCING_ON

            float4 _Color;
            float _Glossiness;
            float _Metallic;
            float _LineWidth;
            float _GridWidth;
            float _GridHeight;
            float _GridAlpha;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 worldNormal : TEXCOORD1; float4 color : TEXCOORD2; float3 worldPos : TEXCOORD3; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                // v1.88 修正: 这里之前错误地用了 uv 相位画线, 而 uv 是跟着"跟随相机的格线面"走的,
                //   于是叠加光那一层格线钉在屏幕上、与卡片所在世界格点错位(表现为格线整体偏上/不随世界动)。
                //   按 04_PS: 原版同样用 TEXCOORD1(worldPos).xz / (_GridWidth,_GridHeight) 算格子, 与 base pass 同相位。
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
                float cov = (1.0 - interior) * _GridAlpha * 0.5;

                float3 n = normalize(i.worldNormal);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float atten = 1.0;
                #ifdef POINT
                    atten = 1.0 / (1.0 + 0.15 * dot(_WorldSpaceLightPos0.xyz, _WorldSpaceLightPos0.xyz));
                #endif
                float ndl = saturate(dot(n, L));
                float3 add = _LightColor0.rgb * ndl * atten * _Color.rgb * i.color.rgb;
                return float4(add * cov, 0.0);
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
