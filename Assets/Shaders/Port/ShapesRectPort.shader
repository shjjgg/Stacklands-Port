// Shapes/Rect Opaque — 依据原版 DXBC 机器码重建 (Shapes__Rect_Opaque__08..15_PS / 00..07_VS)
// 片元数学逐指令对齐:
//   q = abs(p) - size*0.5 ; sdf = length(max(q,0)) + min(max(q.x,q.y),0)
//   aa = max(length(float2(ddx(sdf), ddy(sdf)), 1e-5))
//   cov = 1 - saturate(sdf/aa + 0.5) ; if (cov*alpha < 0.000061) discard
// 颜色 = lerp(_Color, _ColorEnd, t), t 由 _FillType 决定(径向/线性/纯色)
// 圆角走 CORNER_RADIUS(逐角 _CornerRadii.x/y/z/w), 描边环走 BORDERED(_Thickness)
Shader "Shapes/Rect Opaque"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _ColorEnd ("Color End", Color) = (1,1,1,1)
        _Rect ("Rect", Vector) = (0,0,1,1)
        _ScaleMode ("Scale Mode", Float) = 0
        _Alignment ("Alignment", Vector) = (0,0,0,0)
        _FillType ("Fill Type", Float) = -1
        _FillSpace ("Fill Space", Float) = 0
        _FillStart ("Fill Start", Vector) = (0,0,0,0)
        _FillEnd ("Fill End", Vector) = (0,0,1,0)
        _CornerRadii ("Corner Radii", Vector) = (0,0,0,0)
        _Thickness ("Thickness", Float) = 0
        _AA ("AA", Float) = 0.6
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilOpPass ("Stencil Op", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comp", Float) = 8
        _StencilID ("Stencil ID", Float) = 0
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _ZOffsetFactor ("ZOffset Factor", Float) = 0
        _ZOffsetUnits ("ZOffset Units", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="true" "DisableBatching"="true" }
        Cull Off
        ZTest [_ZTest]
        ZWrite On
        AlphaToMask On
        Stencil {
            Ref [_StencilID]
            Comp [_StencilComp]
            Pass [_StencilOpPass]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Pass
        {
            Offset [_ZOffsetFactor], [_ZOffsetUnits]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ CORNER_RADIUS
            #pragma multi_compile _ BORDERED

            #include "UnityCG.cginc"

            float4 _Color;
            float4 _ColorEnd;
            float4 _Rect;
            float _ScaleMode;
            float4 _Alignment;
            float _FillType;
            float _FillSpace;
            float4 _FillStart;
            float4 _FillEnd;
            float4 _CornerRadii;
            float _Thickness;
            float _AA;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 fill : TEXCOORD0;   // 原版 o1.xyz: 填充参考点(世界或局部)
                float4 p    : TEXCOORD1;   // xy = 矩形局部坐标, zw = 象限符号(逐角圆角选索引)
                float4 r    : TEXCOORD2;   // z = 半尺寸(备用), zw = 矩形全尺寸(世界单位)
                float4 corn : TEXCOORD3;   // 四角半径(已乘物体缩放)
                float  th   : TEXCOORD4;   // 描边厚度(已乘物体缩放)
            };

            v2f vert (appdata v)
            {
                v2f o;
                float2 center = _Rect.xy;
                float2 size   = _Rect.zw;
                float2 uv01   = (v.vertex.xy + 1.0) * 0.5;

                // 原版用「四角→NDC」估像素留白, 但那份推导在透视相机 + 大 rect 下会算出上千单位的 pad,
                // 几何直接爆到 49152x32768(屏幕白板)。这里取 0 留白, 边缘抗锯齿交给片元的 ddx/ddy。
                float2 objScale = float2(length(unity_ObjectToWorld._m00_m10_m20),
                                         length(unity_ObjectToWorld._m01_m11_m21));

                // v1.09 几何修正: 原版 BoosterBuyBox 预制体根节点 localScale=(0.75,0.75,0.5),
                //   Shapes 的 Rect 尺寸(0.81x1.0)要乘这个缩放才是世界尺寸 0.6075x0.75。
                //   v0.64 为了躲开 mesh 的假 bounds(49152x32768) 写成「不乘缩放」, 结果把 0.75 抵消掉了:
                //   盒子画成 0.81 宽, 而相邻盒 pitch=Distance=0.8 ⇒ 盒间只剩 0 缝, 8 个盒子连成一整条黑带。
                //   原版同位置盒宽 0.6075 / pitch 0.8 ⇒ 缝占 24%(截图实测 148px pitch / 113px 盒 / 35px 缝)。
                //   这里恢复「世界尺寸 = _Rect.zw × objScale」, 并把 100 单位上限加在世界尺寸上防炸。
                float2 worldSize = abs(size * objScale);
                float2 clamped  = min(worldSize, float2(100.0, 100.0));
                float2 halfExtW = clamped * 0.5;
                float2 localW   = uv01 * (halfExtW * 2.0) - halfExtW;   // 世界空间偏移

                float3 wp = mul(unity_ObjectToWorld, float4(localW / max(objScale, 1e-6), 0, 1)).xyz;
                o.pos = mul(unity_MatrixVP, float4(wp, 1.0));

                o.p = float4(localW, sign(localW));                   // zw: 象限符号
                o.r = float4(clamped * 0.5, clamped);                 // zw: 世界全尺寸
                // 圆角半径与描边厚度在形状空间里, 乘同一缩放才是世界尺寸
                o.corn = _CornerRadii * min(objScale.x, objScale.y);
                o.th   = _Thickness * 0.5 * (objScale.x + objScale.y);
                float3 refPos = _FillSpace > 0.5 ? wp : float3(localW, 0);
                o.fill = _FillType < -0.5 ? float3(0, 0, 0) : refPos - _FillStart.xyz;
                return o;
            }

            float sdRect(float2 p, float2 h, float r)
            {
                float2 q = abs(p) - h + r;
                return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 size = i.r.zw;
                float2 p = i.p.xy;
                float2 h = size * 0.5;

                // ---- 原版 08_PS 第 7~21 行: SDF + 屏幕导数抗锯齿 ----
                float r = 0.0;
                #ifdef CORNER_RADIUS
                    // 12_PS: 用局部坐标符号选角, 半径按 size 一半截断
                    float rr = 0.0;
                    rr = i.p.z > 0.0 ? (i.p.w > 0.0 ? i.corn.z : i.corn.w)
                                     : (i.p.w > 0.0 ? i.corn.x : i.corn.y);
                    r = min(min(size.x, size.y) * 0.5, rr);
                #endif

                float d = sdRect(p, h, r);

                #ifdef BORDERED
                    float t = max(i.th, 0.0);
                    float band = abs(d + t * 0.5) - abs(t) * 0.5;   // 10_PS 第 17~18 行
                    d = band;
                #endif

                float aa = max(length(float2(ddx(d), ddy(d))), 1e-5);
                float cov = 1.0 - saturate(d / aa + 0.5);

                // ---- 取色 (08_PS 第 22~43 行) ----
                float ft = saturate(_FillType);
                float3 col = _Color.rgb;
                float alpha = _Color.a;
                if (_FillType > -0.5)
                {
                    float g = 0.0;
                    if (ft < 0.5)
                        g = saturate(i.fill.x);                                  // 径向: 沿轴比例
                    else
                        g = saturate(length(i.fill) / max(length(_FillEnd.xyz - _FillStart.xyz), 1e-5));
                    float4 mixedCol = lerp(_Color, _ColorEnd, g);
                    col = mixedCol.rgb;
                    alpha = mixedCol.a;
                }

                // ---- 输出 (08_PS 第 44~47 行: 预乘 + 0.000061 偏置后 cutout) ----
                fixed4 outc;
                outc.rgb = col;
                outc.a = cov * alpha;
                if (cov * alpha - 0.000061 < 0.0) discard;
                return outc;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
