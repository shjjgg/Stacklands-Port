// 自动抽取自 BoosterShader.shader 的共享 albedo (FORWARDBASE 与 FORWARDADD 共用)
// 卡包封面: 逐指令还原 Custom__BoosterShader__08_PS.glsl 的 albedo 段
//   t0 = _IconTex(卡包图标/线稿, 带 alpha), t1 = _RainbowTex(箔片), circle r=0.400390625
//   albedo = lerp(_Color,_Color2,circle) + iconA*inRect*(lerp(_Color,_IconColor,1-R*inRect) - 圆盘) + 0.5*foil
// 依赖外部声明: _Color _Color2 _IconColor _IconTex _IconUV _HasIcon _RainbowTex
float4 BoosterIcon(float2 rc)
{
    float2 f = clamp(rc, 0.0, 1.0);
    return tex2D(_IconTex, _IconUV.zw + f * _IconUV.xy);
}

float HashRaw(float x) { return frac(sin(round(x)) * 43758.546875); }

float3 BoosterAlbedo(float2 uv, float3 worldPos)
{
    // L178~L194: 双层 hash 抖动(R 通道参与的 150 倍频位移, 幅度 0.005)
    float d1 = HashRaw(uv.y * 150.0);
    float ux = uv.x + d1 * 0.005;
    float d2 = HashRaw(ux * 150.0);
    float uy = uv.y + d2 * 0.005;

    float aaU = max(abs(ddx(ux)) + abs(ddy(ux)), 1e-5);
    float aaV = max(abs(ddx(uy)) + abs(ddy(uy)), 1e-5);

    // L202~L205 图坐标重映射; L217~L218 矩形内掩码
    float2 packUv = float2((uv.x - 0.5) * 1.75 + 0.5, (uv.y - 0.4) * 1.75 + 0.4);
    float  inRect = step(0.0, packUv.x) * step(packUv.x, 1.0) * step(0.0, packUv.y) * step(packUv.y, 1.0);

    // t0: 图标(我们这边是图集亚矩形 → 用 _IconUV 一次映射); 取原始 RGBA, 不预乘
    float2 f = clamp(packUv, 0.0, 1.0);
    float4 ic = tex2D(_IconTex, _IconUV.zw + f * _IconUV.xy);
    float  r0 = ic.r;
    float  a0 = ic.a * _HasIcon;

    // L261~L267: 圆盘(中心 (0.5,0.4)+0.1 偏移, 半径 0.400390625, 用 ddx 解析 AA)
    float2 cp = float2((uv.x - 0.5) * 1.75, (uv.y - 0.4) * 1.75 - 0.1);
    float  T  = 1.0 - saturate((length(cp) - 0.400390625) / aaU);

    // L233~L250: 箔片按视方向扭曲采样(5 倍位移 + sin/cos 0.02)
    // L233~L235: 原版 _233.._235 = TEXCOORD2 - cb1._m4, 即 (世界坐标 - 相机位置)。
    //   v1.69 修正: 端口之前读反了(camPos - worldPos), 符号相反 → 箔片采样坐标 fy 整体偏移 10,
    //   有真实 _RainbowTex 时整张卡包的箔片纹理会错位(白图测不出来, 梯度图下 R 通道差 127)。
    float3 viewDir = normalize(worldPos - _WorldSpaceCameraPos);
    float  fy = 2.0 * uv.y - 5.0 * viewDir.z;
    float  fx = (uv.x + uv.y) - 5.0 * viewDir.x + 0.02 * sin(fy * 10.0);
    float3 foil = tex2D(_RainbowTex, float2(fx, fy + 0.02 * cos(fx * 30.0))).rgb;

    float3 ccol = lerp(_Color.rgb, _Color2.rgb, T);              // L279~L284
    float  w    = 1.0 - r0 * inRect;                             // L285 原版: 1 - fma(_228,-_225,_225) = 1 - r0*inRect
    float3 ink  = lerp(_Color.rgb, _IconColor.rgb, w);           // L291~L293
    float3 albedo = ccol + (a0 * inRect) * (ink - ccol) + 0.5 * foil;   // L294~L296 / L318~L320

    // L303~L317: 0.11677685/0.88322314 × 0.03/0.97 四边裁切
    float frame = saturate((ux - 0.11677685) / aaU) * saturate((0.88322314 - ux) / aaU)
                * saturate((uy - 0.03)        / aaV) * saturate((0.97 - uy)       / aaV);
    // L628~L635: 原版 _632 = 0.96 - 0.96*_m5.y 是 Unity 的 oneMinusReflectivity,
    // 由 BRDF(DiffuseAndSpecularFromMetallic) 统一施加一次。v1.69 修正:
    // 这里原来又乘了一遍 (0.96-0.96*_Foil) → 卡包封面被双重压暗 ~4%(Foil=0 时合计 ~8%)。
    return albedo * frame;
}
