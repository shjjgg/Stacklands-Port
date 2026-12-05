// Port/Solid.shader — 隔离渲染判定用的纯色 Unlit 材质(v1.53)
// 只被 PortStackProbe.IsolatedDraw 通过 CommandBuffer.DrawRenderer 用到, 不进任何正式画面。
// 放 Resources 下保证不被剔除; ZTest Always / ZWrite Off / Cull Off 让"几何是否覆盖某像素"变得可判。
Shader "Port/Solid"
{
    Properties { _Color ("Color", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off ZTest Always ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; };
            v2f vert(appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); return o; }
            float4 frag(v2f i) : SV_Target { return _Color; }
            ENDCG
        }
    }
}
