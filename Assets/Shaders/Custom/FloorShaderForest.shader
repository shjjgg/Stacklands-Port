// 还原自 shader_extract/glsl_exact/Custom__FloorShaderForest__08_PS.glsl(与 FloorShader 同骨架)。
// 差异: 森林地面铺 _EdgeColor 苔色权重更高(_EdgeColor 占 0.6→0.8), 石板纹理采样噪声放大到 0.006。
//   + 光照走 Unity Standard BRDF(与原始 Standard 改编一致, 见 Common/SokpopLit.cginc)。
// 石板: uv 映射到 _Rect 的 3D 圆角盒 SDF 得到格子与 _EdgeThickness 边缘环, 
// 贴图 _OffsetTex 做噪声位移采样得到纹理扰动, 石板色 _StoneColor/_StoneEdge, 边缘色 _EdgeColor。
Shader "Custom/FloorShaderForest"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Color2 ("Color2", Color) = (1,1,1,1)
        _OffsetTex ("Offset", 2D) = "white" {}
        _StoneColor ("Stone Color", Color) = (1,1,1,1)
        _StoneEdge ("Stone Edge", Color) = (1,1,1,1)
        _EdgeColor ("Edge Color", Color) = (1,1,1,1)
        _EdgeThickness ("Edge Thickness", Float) = 0.1
        _MainTex ("Albedo", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0.0,1.0)) = 0.5
        _Metallic ("Metallic", Range(0.0,1.0)) = 0.0
        _Rect ("Rect", Vector) = (0,0,0,0)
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

            float _WorldSizeIncrease;
            float4 _Color;
            float4 _Color2;
            sampler2D _OffsetTex;
            float4 _StoneColor;
            float4 _StoneEdge;
            float4 _EdgeColor;
            float _EdgeThickness;
            sampler2D _MainTex;
            float _Glossiness;
            float _Metallic;
            float4 _Rect;

            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f
            {
                float4 pos:SV_POSITION;
                float3 worldNormal:TEXCOORD0;
                float3 worldPos:TEXCOORD1;
                float2 uv:TEXCOORD2;
                float4 color:TEXCOORD3;
                UNITY_FOG_COORDS(4)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = v.uv;
                o.color = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float Hash01(float x) { return frac(sin(round(x)) * 43758.546875) - 0.5; }

            float4 frag(v2f i) : SV_Target
            {
                // ---- 逐指令还原 08_PS L131~L214 (林地主板 albedo 链) ----
                // 采样坐标是 **世界 XZ**(TEXCOORD1.x - 中心), 再做两级哈希抖动(幅度 0.005, 250/300 频率):
                float3 wc3 = mul(unity_ObjectToWorld, float4(0,0,0,1)).xyz;
                float  wx0 = i.worldPos.x - wc3.x;        // _129
                float  wz0 = i.worldPos.z - wc3.z;        // _130
                float  jz  = wz0 + Hash01(wx0 * 600.0) * 0.005;   // _137
                float  jx  = wx0 + Hash01(jz  * 300.0) * 0.005;   // _144
                float2 pw  = float2(jx, jz);

                // 半尺寸 = _Rect.x + _WorldSizeIncrease / _Rect.z + _WorldSizeIncrease*0.58  (L115/L118)
                float  wsi     = _WorldSizeIncrease;
                float2 halfExt = float2(_Rect.x + wsi, _Rect.z + wsi * 0.58);
                // v1.69 修正: 原版是 `sqrt(q) - cb0._m15.w`, 而 _Rect.w = -0.43 (负),
                //   即 sqrt + 0.43 —— 板是**向外扩 0.43**, 不是向内缩。端口原来取了 abs() 再减,
                //   每边内缩 0.43, 四角整块错位(差异热图最差块正在四个角)。
                float  rr      = _Rect.w;                           // _m15.w
                // v1.69 修正: 原版是 **3D 盒 SDF**(sqrt(max(|x|-hx,0)^2 + max(|y|-hy,0)^2 + max(|z|-hz,0)^2) - r),
                //   不是圆角矩 SDF。端口原来用 length(max(|p|-(h-r),0)) + min(max(qx,qy),0) - r,
                //   把圆角半径从"减 r"变成"内缩 h-r", 四角与直边位置整体错 r。
                // 外层 _178: 盒 SDF(_167/_169/_174)
                float2 q0 = max(abs(pw) - halfExt, 0.0);
                float  d0 = length(q0) - rr;
                // 内层 _193: 三轴与半径统一 +0.03
                float2 q1 = max(abs(pw) - (halfExt + 0.03), 0.0);
                float  d1 = length(q1) - (rr + 0.03);

                float s194 = 1.0 - d0;                    // _194 = 1 - _178
                float s195 = d1;                          // _193=_192 内层盒 SDF; 原版 _195 = 1-_193 = _192, 故此处就是 d1
                float sel  = (s195 <= 0.5) ? 1.0 : 0.0;   // _198
                // _208..210 = sel ? (1-_Color) : _Color   (fma 形式, 原版就是取补)
                float3 base = lerp(_Color.rgb, 1.0 - _Color.rgb, sel);

                float  aa  = max(abs(ddx(s194)) + abs(ddy(s194)), 1e-6);   // _215
                float  mid = 0.5 - aa * 0.5;                                // _217
                float  covIn = saturate((s194 - mid) / aa);                 // _223

                // _235..237 = lerp(base, _Color2.rgb * saturate(tex), covIn)
                // 原版 _m8 是 vec3 颜色槽、材质里对应 _Color2; _MainTex 在 PC 材质里未指派(白)
                // v1.69 修正: 原版 _153 = texture(t0, vec2(_144*1.5, _137*1.5)) —— t0 是 _OffsetTex,
                //   采样坐标是 **世界 XZ 的 1.5 倍平铺**; 端口原来用 _MainTex + i.uv(0..1), 纹理与尺度都不对。
                float3 inner = _Color2.rgb * saturate(tex2D(_OffsetTex, float2(jx, jz) * 1.5).rgb);
                float3 albedo3 = lerp(base, inner, covIn);

                // L215~L229: 边缘环 (_m17.x = _EdgeThickness) 向 _m10(_EdgeColor) 收
                float  r240 = 0.5 - _EdgeThickness;                  // _240
                float  r241 = r240 - aa * 0.5;                        // _241
                float  m245 = saturate((s194 - r241) / aa);           // _245
                float  m249 = saturate(((1.0 - s194) - r241) / aa);   // _249
                float  ring = m245 * m249;                            // _251
                float3 albedo = lerp(albedo3, _EdgeColor.rgb, ring);  // _260..262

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
            #pragma multi_compile __ FOG_LINEAR FOG_EXP FOG_EXP2 DIRECTIONAL LIGHTPROBE_SH DYNAMICLIGHTMAP_ON LIGHTMAP_ON LIGHTMAP_SHADOW_MIXING DIRLIGHTMAP_COMBINED VERTEXLIGHT_ON POINT SPOT POINT_COOKIE DIRECTIONAL_COOKIE EDITOR_VISUALIZATION SHADOWS_SHADOWMASK SHADOWS_SCREEN SHADOWS_DEPTH SHADOWS_CUBE UNITY_HDR_ON

            float4 _Color;
            float4 _Color2;
            sampler2D _OffsetTex;
            float4 _StoneColor;
            float4 _StoneEdge;
            float4 _EdgeColor;
            float _EdgeThickness;
            sampler2D _MainTex;
            float _Glossiness;
            float _Metallic;
            float4 _Rect;

            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct v2f { float4 pos:SV_POSITION; float3 worldNormal:TEXCOORD0; float3 worldPos:TEXCOORD1; float2 uv:TEXCOORD2; float4 color:TEXCOORD3; UNITY_FOG_COORDS(4) };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.uv = v.uv;
                o.color = v.color;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 albedo = lerp(_StoneEdge.rgb, _StoneColor.rgb, saturate(1.0 - _Rect.y));
                albedo *= _Color.rgb;
                albedo *= tex2D(_MainTex, i.uv).rgb;
                float4 col = SokpopShadeAdd(albedo, _Glossiness, _Metallic, normalize(i.worldNormal), i.worldPos);
                col.a = 0.0;
                return col;
            }
            ENDCG
        }
    }
    Fallback "Diffuse"
}
