#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""逐指令对照: 原版 glsl_exact 全部 PS 变体 vs 端口 .shader(+cginc)。
口径: 常量多重集(|v|>=5e-4) + 函数算子集 + (*,+) 计数 = 语句指纹。
EXACT 指纹一致 / NEAR 相似度>=0.5 / MISS 无对应。另输出常量库存差(原版有端口无)。
"""
import re, glob, os, collections, json

NUM = re.compile(r'-?\d+\.\d+')
OPS = ('fma','min','max','clamp','lerp','abs','sin','cos','sqrt','length','dot',
       'pow','exp','log','sign','roundEven','floor','ceil','fract','saturate',
       'step','smoothstep','normalize','mod','atan','dp2_f32','dp4_f32',
       'spvNClamp','spvNMax','spvNMin')

def nums(e):
    return tuple(sorted(round(abs(float(m.group())), 4)
                        for m in NUM.finditer(e) if abs(float(m.group())) > 0.0005))
def ops(e):
    return tuple(sorted({o for o in OPS if re.search(r'\b'+o+r'\s*\(', e)}))
def sig(e):
    return (nums(e), ops(e), (e.count('*'), e.count('+')))

def parse_orig(path):
    body = open(path, encoding='utf-8').read().split('void main()', 1)[-1]
    out = []
    for line in body.splitlines():
        m = re.search(r'^\s*(?:precise\s+)?(?:float|vec2|vec3|vec4|u?int|bool)\s+(_\d+)\s*=\s*(.+);\s*$', line)
        if m:
            out.append((m.group(1), m.group(2).strip()))
    return out

def parse_port(path):
    txt = open(path, encoding='utf-8').read()
    out = []
    for m in re.finditer(r'^\s*(?:float|float2|float3|float4|half|half2|half3|half4|bool|int)\s+(\w+)\s*=\s*([^;]+);', txt, re.M):
        out.append((m.group(1), m.group(2).strip()))
    for m in re.finditer(r'^\s*return\s+([^;]+);', txt, re.M):
        out.append(('return', m.group(1).strip()))
    return out

def jac(a, b):
    sa = set(map(str, a[0])) | set(a[1])
    sb = set(map(str, b[0])) | set(b[1])
    if not sa and not sb:
        return 1.0
    return len(sa & sb) / max(1, len(sa | sb))

def main():
    PORT = 'Assets/Shaders/Custom'
    COMMON = ['Assets/Shaders/Common/SdfArrowCommon.cginc']
    names = [os.path.basename(p)[:-7] for p in sorted(glob.glob(PORT+'/*.shader'))]
    report = []
    for name in names:
        gs = sorted(glob.glob('shader_extract/glsl_exact/Custom__%s__*_PS.glsl' % name))
        if not gs:
            report.append({'name': name, 'no_orig': True}); continue
        stmts = collections.OrderedDict()
        for g in gs:
            for vid, e in parse_orig(g):
                stmts.setdefault(sig(e), (vid, e))
        po = parse_port(PORT+'/'+name+'.shader')
        for c in COMMON:
            po += parse_port(c)
        psig = [(n, e, sig(e)) for n, e in po]
        ex = ne = mi = 0; bad = []; co = set(); cp = set()
        for s, (vid, e) in stmts.items():
            co |= set(map(str, s[0]))
            b = None; bj = 0.0
            for n, e2, s2 in psig:
                if s2 == s:
                    b = (n, e2); bj = 1.0; break
                j = jac(s, s2)
                if j > bj:
                    bj = j; b = (n, e2)
            if b and bj >= 0.999:
                ex += 1
            elif b and bj >= 0.5:
                ne += 1; bad.append(['NEAR', vid, e, b[0], round(bj, 2)])
            else:
                mi += 1; bad.append(['MISS', vid, e, b[0] if b else '', round(bj, 2)])
        for n, e, s2 in psig:
            cp |= set(map(str, s2[0]))
        report.append({'name': name, 'n': len(stmts), 'ex': ex, 'ne': ne, 'mi': mi,
                       'ps_files': len(gs), 'bad': bad,
                       'const_missing': sorted(co-cp, key=float)})
    json.dump(report, open('shader_extract/insn_diff.json', 'w'), ensure_ascii=False, indent=1)
    tot = [0, 0, 0, 0]
    md = ['# Shader 逐指令对照（原版全部 PS 变体 → 端口）', '']
    md.append('指纹口径：数值常量多重集（|v|≥5e-4）+ 函数算子集 + （乘,加）计数。')
    md.append('`1:1` 指纹一致；`近似` 相似度 0.50~0.99；`缺` 无对应语句。常量库存差 = 原版出现、端口任何语句里都找不到的数。')
    md.append('')
    md.append('| Shader | PS 变体 | 唯一语句 | 1:1 | 近似 | 缺 | 覆盖率 | 常量库存差 |')
    md.append('|---|---|---|---|---|---|---|---|')
    for r in report:
        if r.get('no_orig'):
            md.append('| %s | - | - | - | - | - | 无原版 PS | - |' % r['name']); continue
        tot[0] += r['n']; tot[1] += r['ex']; tot[2] += r['ne']; tot[3] += r['mi']
        md.append('| %s | %d | %d | %d | %d | %d | %.0f%% | %s |' % (
            r['name'], r['ps_files'], r['n'], r['ex'], r['ne'], r['mi'],
            (r['ex']+r['ne'])/max(1, r['n'])*100,
            (', '.join(r['const_missing']) or '—')))
    md.append('| **合计** | | **%d** | **%d** | **%d** | **%d** | **%.0f%%** | |' % (
        tot[0], tot[1], tot[2], tot[3], (tot[1]+tot[2])/max(1, tot[0])*100))
    md.append('')
    md.append('## 未 1:1 语句明细')
    for r in report:
        if r.get('no_orig') or not r['bad']:
            continue
        md.append('')
        md.append('### %s' % r['name'])
        for kind, vid, e, pn, j in r['bad']:
            md.append('- **%s** `%s` = `%s`%s' % ('近似' if kind == 'NEAR' else '缺', vid, e,
                     ('　→ 端口最近 `%s`（%.2f）' % (pn, j)) if pn else ''))
    open('shader_extract/insn_diff.md', 'w', encoding='utf-8').write('\n'.join(md))
    print('shaders', len(report), 'tot', tot)
    for r in report:
        if r.get('no_orig'):
            print('%-28s NO_ORIG' % r['name'])
        else:
            print('%-28s n=%3d 1:1=%3d near=%3d miss=%3d  const_missing=%s' % (
                r['name'], r['n'], r['ex'], r['ne'], r['mi'], r['const_missing']))

main()
