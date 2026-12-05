#!/usr/bin/env python3
"""本地(llvmpipe, 无 GPU)渲染原版 shader 的 PS, 输出 PNG。

用法:
  python3 tools/localgl/render.py <glsl_exact/xxx_PS.glsl> <out.png> [--size 512] [--tex a.png]
                                 [--set cb0._m6=1,1,1 ...] [--albedo <uniform>]
"""
import ctypes as C, os, re, sys, argparse
os.environ.setdefault('LIBGL_ALWAYS_SOFTWARE', '1')
os.environ.setdefault('MESA_LOADER_DRIVER_OVERRIDE', 'swrast')

def egl_ctx():
    egl = C.CDLL('libEGL.so.1')
    egl.eglGetProcAddress.argtypes = [C.c_char_p]; egl.eglGetProcAddress.restype = C.c_void_p
    f = C.CFUNCTYPE(C.c_void_p, C.c_uint, C.c_void_p, C.c_void_p)(egl.eglGetProcAddress(b'eglGetPlatformDisplayEXT'))
    dpy = f(0x31DD, None, None)
    ma, mi = C.c_int(), C.c_int(); egl.eglInitialize(C.c_void_p(dpy), C.byref(ma), C.byref(mi))
    egl.eglBindAPI(0x30A2)
    attrs = [0x3033, 1, 0x3040, 0x0008, 0x3024, 8, 0x3023, 8, 0x3022, 8, 0x3021, 8, 0x3025, 24, 0x3026, 8, 0x3038]
    ca = C.c_int(); cfg = C.c_void_p()
    egl.eglChooseConfig(C.c_void_p(dpy), (C.c_int*len(attrs))(*attrs), C.byref(cfg), 1, C.byref(ca))
    ctx = egl.eglCreateContext(C.c_void_p(dpy), cfg, None, (C.c_int*7)(0x3098, 4, 0x30FB, 5, 0x30FD, 1, 0x3038))
    surf = egl.eglCreatePbufferSurface(C.c_void_p(dpy), cfg, (C.c_int*5)(0x3057, 32, 0x3056, 32, 0x3038))
    egl.eglMakeCurrent(C.c_void_p(dpy), surf, surf, ctx)

ALIGN = {'vec4': (16, 16), 'uvec4': (16, 16), 'ivec4': (16, 16), 'vec3': (16, 12), 'uvec3': (16, 12),
         'vec2': (8, 8), 'uvec2': (8, 8), 'ivec2': (8, 8), 'float': (4, 4), 'uint': (4, 4), 'int': (4, 4)}

def parse_blocks(src):
    """返回 (block 名 -> 总字节数, {实例.字段: (偏移, 字节)}); 按 std140 自己算, 不查 GL。"""
    sizes, offs, order = {}, {}, []
    for m in re.finditer(r'uniform (\w+)\s*\{([^}]*)\}\s*(\w+);', src, re.S):
        blockname, body, inst = m.group(1), m.group(2), m.group(3)
        off = 0
        for decl in body.split(';'):
            parts = decl.split()
            if len(parts) < 2: continue
            ty, nm = parts[0], parts[-1]
            al, sz = ALIGN.get(ty, (4, 4))
            off = (off + al - 1) // al * al
            offs['%s.%s' % (inst, nm)] = (off, sz)
            off += sz
        sizes[inst] = (off + 15) // 16 * 16
        order.append((blockname, inst))
    return sizes, offs, order

def synth_vs(fs_src, plane=0.0, wpname=None):
    """按 PS 的 in 声明合成 VS: 第一个 vec2=uv, 后面 vec3 依次=法线/世界坐标。"""
    ins = re.findall(r'layout\(location = (\d+), component = 0\) in (\w+) (\w+);', fs_src)
    outs, body, seen3 = [], [], 0
    names3 = [nm for loc, ty, nm in ins if ty == 'vec3']
    if wpname and wpname not in names3:
        wpname = names3[0] if names3 else None   # 指定的 varying 不存在时回落到第一个 vec3
    for loc, ty, nm in ins:
        outs.append('layout(location = %s) out %s %s;' % (loc, ty, nm))
        if ty == 'vec2':
            v = 'uv'
        elif ty == 'vec3':
            seen3 += 1
            if plane:
                q = 'vec2((uv.x - 0.5) * %.6f, (uv.y - 0.5) * %.6f)' % (plane, plane)
                # wpname 指定哪个 vec3 varying 拿世界平面坐标(各 shader 放法不同, GridShader 是 TEXCOORD1)
                if wpname:
                    pick = (nm == wpname)
                else:
                    pick = (seen3 == 1)
                v = 'vec3(%s.x, 0.0, %s.y)' % (q, q) if pick else 'vec3(0.0, 0.0, 0.0)'
            else:
                v = 'vec3(0.0, 0.0, 1.0)' if seen3 == 1 else 'vec3(uv * 2.0 - 1.0, 0.0)'
        else:
            v = '%s(0.0)' % ty
        body.append('    %s = %s;' % (nm, v))
    return '\n'.join(['#version 450 core'] + outs + [
        'void main() {',
        '    vec2 p = vec2((gl_VertexID == 1) ? 3.0 : -1.0, (gl_VertexID == 2) ? 3.0 : -1.0);',
        '    vec2 uv = (p + 1.0) * 0.5;',
        '    gl_Position = vec4(p, 0.0, 1.0);'] + body + ['}'])

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('ps'); ap.add_argument('out'); ap.add_argument('--size', type=int, default=512)
    ap.add_argument('--tex', default=None)
    ap.add_argument('--set', action='append', default=[])
    ap.add_argument('--override', action='append', default=[], help='把 SV_Target 替换成该表达式')
    ap.add_argument('--plane', type=float, default=0.0, help='把 uv 映射成世界平面, 参数为总跨度')
    ap.add_argument('--wpname', default=None, help='指定拿世界平面的 vec3 varying 名(如 TEXCOORD1)')
    a = ap.parse_args()
    egl_ctx()
    from OpenGL import GL
    import numpy as np
    from PIL import Image
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    from glsl2gl import convert

    fs_src = convert(open(a.ps, encoding='utf-8').read())
    for ov in a.override:
        fs_src = re.sub(r'SV_Target\.[xyz] = [^;]*;', '', fs_src)
        if 'SV_Target.w = 1.0;' in fs_src:
            fs_src = fs_src.replace('SV_Target.w = 1.0;', 'SV_Target = %s;' % ov)
        else:
            # 有的 shader 逐分量写 x/y/z 且没有 .w 赋值(如 GridShader), 这时把截取插到 main 末尾
            head, tail = fs_src.rsplit('}', 1)
            fs_src = head + '\n    SV_Target = %s;\n}' % ov + tail
        # 端口 mirror 是 `vec3 frag(...) { ... return albedo; }`，中间量在函数内，
        # 只能靠替换 return 语句来截取(之前 --override 对 mirror 静默失效就是这个原因)。
        if 'return albedo;' in fs_src:
            expr = ov.strip()
            if expr.startswith('vec4('):
                expr = '(%s).rgb' % expr
            fs_src = fs_src.replace('return albedo;', 'return %s;' % expr)
    vs_src = synth_vs(fs_src, a.plane, a.wpname)

    def mk(src, kind):
        sh = GL.glCreateShader(kind); GL.glShaderSource(sh, src); GL.glCompileShader(sh)
        if not GL.glGetShaderiv(sh, GL.GL_COMPILE_STATUS):
            print('编译失败(%s):\n%s' % (kind, GL.glGetShaderInfoLog(sh).decode())); sys.exit(1)
        return sh
    prog = GL.glCreateProgram()
    GL.glAttachShader(prog, mk(vs_src, GL.GL_VERTEX_SHADER))
    GL.glAttachShader(prog, mk(fs_src, GL.GL_FRAGMENT_SHADER))
    GL.glLinkProgram(prog)
    if not GL.glGetProgramiv(prog, GL.GL_LINK_STATUS):
        print('链接失败:\n' + GL.glGetProgramInfoLog(prog).decode()); sys.exit(1)

    GL.glUseProgram(prog)
    sizes, offs, order = parse_blocks(fs_src)
    data = {inst: np.zeros(sizes[inst] // 4, dtype=np.float32) for _, inst in order}
    def setv(name, vals):
        if name not in offs:                      # 普通 uniform（mirror 脚本用）
            loc = GL.glGetUniformLocation(prog, name.encode())
            if loc < 0: print('  [warn] 无此 uniform', name); return
            v = (C.c_float * 4)(*[float(x) for x in vals] + [0.0] * (4 - len(vals)))
            if len(vals) == 1: GL.glUniform1f(loc, v[0])
            elif len(vals) == 2: GL.glUniform2f(loc, v[0], v[1])
            elif len(vals) == 3: GL.glUniform3f(loc, v[0], v[1], v[2])
            else: GL.glUniform4f(loc, v[0], v[1], v[2], v[3])
            return
        blk = name.split('.')[0]
        off, sz = offs[name]
        v = np.zeros(sz // 4, dtype=np.float32)
        k = min(len(vals), len(v)); v[:k] = np.array(vals[:k], dtype=np.float32)
        data[blk][off//4: off//4 + sz//4] = v

    # 默认: 材质乘子=白, 相机位=(0,0,-6), 关掉灯(cb4._m0.x=0 是原版的门控)
    for k in ('cb0._m5', 'cb0._m6'): setv(k, [1, 1, 1, 1])
    setv('cb1._m4', [0, 0, -6, 0]); setv('cb4._m0', [0, 0, 0, 0])
    for s in a.set:
        k, v = s.split('='); setv(k.strip(), [float(x) for x in v.split(',')])

    bufs = {}
    for i, (blockname, inst) in enumerate(order):
        buf = GL.glGenBuffers(1); GL.glBindBuffer(GL.GL_UNIFORM_BUFFER, buf)
        GL.glBufferData(GL.GL_UNIFORM_BUFFER, sizes[inst], data[inst].tobytes(), GL.GL_DYNAMIC_DRAW)
        bi = GL.glGetUniformBlockIndex(prog, blockname.encode())
        GL.glUniformBlockBinding(prog, bi, i); GL.glBindBufferBase(GL.GL_UNIFORM_BUFFER, i, buf)

    # 纹理
    if a.tex:
        img = Image.open(a.tex).convert('RGBA').transpose(Image.FLIP_TOP_BOTTOM)
    else:
        n = 256; yy, xx = np.mgrid[0:n, 0:n]
        ch = (((xx // 32) + (yy // 32)) % 2).astype(np.float32)
        img = Image.fromarray((np.dstack([0.15+0.8*ch, 0.25+0.6*ch, 0.45+0.4*ch, np.ones_like(ch)])*255).astype(np.uint8))
    tex = GL.glGenTextures(1); GL.glBindTexture(GL.GL_TEXTURE_2D, tex)
    GL.glPixelStorei(GL.GL_UNPACK_ALIGNMENT, 1)
    GL.glTexImage2D(GL.GL_TEXTURE_2D, 0, GL.GL_RGBA8, img.width, img.height, 0, GL.GL_RGBA, GL.GL_UNSIGNED_BYTE,
                    np.asarray(img, dtype=np.uint8).tobytes())
    GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MIN_FILTER, GL.GL_LINEAR)
    GL.glTexParameteri(GL.GL_TEXTURE_2D, GL.GL_TEXTURE_MAG_FILTER, GL.GL_LINEAR)
    for w in (GL.GL_TEXTURE_WRAP_S, GL.GL_TEXTURE_WRAP_T):
        GL.glTexParameteri(GL.GL_TEXTURE_2D, w, GL.GL_CLAMP_TO_EDGE)

    GL.glUseProgram(prog)
    unit = 0
    for name in re.findall(r'uniform sampler2D (\w+);', fs_src):
        loc = GL.glGetUniformLocation(prog, name)
        GL.glActiveTexture(GL.GL_TEXTURE0 + unit); GL.glBindTexture(GL.GL_TEXTURE_2D, tex)
        GL.glUniform1i(loc, unit); unit += 1

    for name in re.findall(r'uniform sampler(?:3D|Cube) (\w+);', fs_src):
        GL.glUniform1i(GL.glGetUniformLocation(prog, name), unit); unit += 1

    W = H = a.size
    fbo = GL.glGenFramebuffers(1); GL.glBindFramebuffer(GL.GL_FRAMEBUFFER, fbo)
    rb = GL.glGenRenderbuffers(1); GL.glBindRenderbuffer(GL.GL_RENDERBUFFER, rb)
    GL.glRenderbufferStorage(GL.GL_RENDERBUFFER, GL.GL_RGBA8, W, H)
    GL.glFramebufferRenderbuffer(GL.GL_FRAMEBUFFER, GL.GL_COLOR_ATTACHMENT0, GL.GL_RENDERBUFFER, rb)
    assert GL.glCheckFramebufferStatus(GL.GL_FRAMEBUFFER) == GL.GL_FRAMEBUFFER_COMPLETE
    GL.glViewport(0, 0, W, H); GL.glDisable(GL.GL_DEPTH_TEST)
    GL.glClearColor(0, 0, 0, 1); GL.glClear(GL.GL_COLOR_BUFFER_BIT)
    vao = GL.glGenVertexArrays(1); GL.glBindVertexArray(vao)
    GL.glDrawArrays(GL.GL_TRIANGLES, 0, 3); GL.glFinish()
    px = GL.glReadPixels(0, 0, W, H, GL.GL_RGBA, GL.GL_UNSIGNED_BYTE)
    arr = np.frombuffer(px, dtype=np.uint8).reshape(H, W, 4)[::-1]
    Image.fromarray(arr).save(a.out)
    print('渲染完成:', a.out, '均值', arr[..., :3].mean(axis=(0, 1)).round(1))

if __name__ == '__main__':
    main()
