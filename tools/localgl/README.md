# localgl —— 本地离线渲染原版 shader(不需要 GPU / PC / 真机)

原理: Mesa llvmpipe(软件 GL 4.5) + EGL surfaceless, 把 `shader_extract/glsl_exact/*_PS.glsl`
(原版 DXBC 反编译出的精确 GLSL)直接编译执行, 渲到 FBO 后读回 PNG。

## 用法
```
python3 tools/localgl/render.py shader_extract/glsl_exact/Custom__CardBackShader__16_PS.glsl out.png --size 512
# 只看 albedo(跳过光照合成):
python3 tools/localgl/render.py <ps.glsl> out.png --override "vec4(_202,_203,_204,1.0)"
# 指定材质 uniform / 贴图:
python3 tools/localgl/render.py <ps.glsl> out.png --tex icon.png --set cb0._m5=1,1,1,1
```

## glsl2gl.py 做的四件事
1. `#version 450`→`core`, 去 `GL_EXT_*` 扩展
2. std140 块去 `set=/binding=`
3. 删分离式 `sampler sN` / `texture2D tN` 声明(GL 不合法)
4. `sampler2D(tN, sM)` → 独立 `sampler2D u_tN_sM`; `spvNMin/Max/Clamp`→`min/max/clamp`; `demote`→`discard`

## render.py
- 按 PS 的 `in` 声明合成 VS(loc 里第一个 vec2=uv, vec3 依次=法线/世界坐标)
- std140 偏移自己按规则算(PyOpenGL 的 glGetActiveUniformsiv/Blockiv 签名不兼容)
- 默认: 材质乘子=白、相机=(0,0,-6)、`cb4._m0.x=0`(原版的灯光门控)

## 已验证
`Custom__CardBackShader__16_PS.glsl` 的 albedo: 10 条 0.8/1.0 斜纹 + 内缩边框(0.13677685/0.86322314/0.05/0.95) 全部正确复现。
