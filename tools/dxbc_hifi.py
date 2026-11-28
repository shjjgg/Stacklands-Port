#!/usr/bin/env python3
"""高保真还原链: DXBC -> (K0bin dxbc-spirv 独立解码) IR / SPIR-V -> spirv-cross Vulkan GLSL.

所有产物均由工具直出, 不做人工阅读式手抄:
  shader_extract/ir_asm/<key>.ir.txt  独立解码器 IR (SSA, 操作数与 cbuffer dword 偏移直接来自 token 流)
  shader_extract/spv/<key>.spv        SPIR-V 二进制
  shader_extract/glsl_hifi/<key>.glsl spirv-cross 直出 Vulkan GLSL (buffer_reference 保留精确 dword 偏移)
"""
import os, subprocess, sys, glob

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BIN_DEC = os.path.join(ROOT, 'tools/bin/dxbc_compiler')
BIN_X = os.path.join(ROOT, 'tools/bin/spirv-cross')
OUT_DIRS = ('ir_asm', 'spv', 'glsl_hifi')

def main():
    pat = sys.argv[1] if len(sys.argv) > 1 else '*_PS'
    out = {k: os.path.join(ROOT, 'shader_extract', k) for k in OUT_DIRS}
    for d in out.values():
        os.makedirs(d, exist_ok=True)
    files = sorted(glob.glob(os.path.join(ROOT, 'shader_extract/dxbc/%s.dxbc' % pat)))
    ok = fail = 0
    for f in files:
        key = os.path.basename(f)[:-5]
        spv = os.path.join(out['spv'], key + '.spv')
        r = subprocess.run([BIN_DEC, '--no-colors', '--spv', spv, '--ir-asm', f],
                           capture_output=True, text=True)
        if r.returncode != 0 or not os.path.exists(spv):
            fail += 1
            print('DEC FAIL', key, (r.stderr or '')[:80])
            continue
        open(os.path.join(out['ir_asm'], key + '.ir.txt'), 'w').write(r.stdout)
        r2 = subprocess.run([BIN_X, spv, '--vulkan-semantics'], capture_output=True, text=True)
        if r2.returncode != 0 or not r2.stdout.strip():
            fail += 1
            print('XC FAIL', key, (r2.stderr or '')[:80])
        else:
            open(os.path.join(out['glsl_hifi'], key + '.glsl'), 'w').write(r2.stdout)
        ok += 1
    print('done: ok=%d fail=%d (files=%d)' % (ok, fail, len(files)))

if __name__ == '__main__':
    main()
