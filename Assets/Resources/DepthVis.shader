Shader "Port/DepthVis"
{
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

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            // 把相机眼的线性深度打成颜色: R = 整数米/255, G = 小数米。
            // 解码: eye = R * 255 + G  (分辨率约 0.004 m)
            float4 frag(v2f i) : SV_Target
            {
                float raw = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv);
                float eye = LinearEyeDepth(raw);
                if (raw <= 0.0) eye = 255.0;
                float hi = floor(eye);
                float lo = frac(eye);
                return float4(hi / 255.0, lo, 0.0, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
