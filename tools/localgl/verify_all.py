#!/usr/bin/env python3
"""一键对照: 原版 GLSL(glsl_exact) vs 端口实现(GLSL 镜像), 逐像素 diff。
用法: python3 tools/localgl/verify_all.py [--size 384]
"""
import subprocess, sys, os, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cases import CASES

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
R = 'python3 tools/localgl/render.py'
D = 'python3 tools/shot_diff.py'
S = int(sys.argv[sys.argv.index('--size')+1]) if '--size' in sys.argv else 384

<<<<<<< HEAD
CASES = [
  # 名字, 原版 PS, 原版 override, 原版 --set, 端口镜像, 端口 --set
  dict(name='CardBackShader',
       ref='shader_extract/glsl_exact/Custom__CardBackShader__16_PS.glsl',
       ref_ov='vec4(_202,_203,_204,1.0)', ref_set=['cb0._m6=1,1,1'],
       por='tools/localgl/mirror/CardBackShader.frag', por_set=['u_color=1,1,1']),
  dict(name='CardShaderTest(frame)',
       ref='shader_extract/glsl_exact/Custom__CardShaderTest__16_PS.glsl',
       ref_ov='vec4(_435,_435,_435,1.0)', ref_set=[],
       por='tools/localgl/mirror/card_frame.frag', por_set=['_Color=0.85,0.75,0.55,1','_Color2=0.25,0.45,0.85,1','_IconColor=0.08,0.07,0.06,1',
                '_BorderColor=0,0,0,1','_IconUV=1,1,0,0','_Time=0,0,0,0','_WorldSpaceCameraPos=0,0,-6']),
  dict(name='CardShaderTest(albedo)',
       ref='shader_extract/glsl_exact/Custom__CardShaderTest__16_PS.glsl',
       tex='tools/localgl/assets/grad.png',
       ref_ov='vec4(_486,_487,_488,1.0)',
       ref_set=['cb0._m6=0.85,0.75,0.55','cb0._m8=0.25,0.45,0.85','cb0._m10=0,0,0','cb0._m13=0.08,0.07,0.06'],
       por='tools/localgl/mirror/card_albedo.frag',
       por_set=['_Color=0.85,0.75,0.55,1','_Color2=0.25,0.45,0.85,1','_IconColor=0.08,0.07,0.06,1',
                '_BorderColor=0,0,0,1','_IconUV=1,1,0,0','_Time=0,0,0,0','_WorldSpaceCameraPos=0,0,-6']),
  dict(name='FloorShader',
       plane=9.0,
       ref='shader_extract/glsl_exact/Custom__FloorShader__08_PS.glsl',
       ref_ov='vec4(_313,_314,_315,1.0)',
       ref_set=['cb0._m15=0,0,0,0','cb0._m16=4.3,0,3.2,-0.43','cb0._m6=0.604,0.804,0.596',
                'cb0._m8=0.65,0.85,0.64','cb0._m10=0,0,0','cb0._m12=0.604,0.804,0.596',
                'cb0._m18=0.06,0,0,0','cb2._m3=0,0,0'],
       por='tools/localgl/mirror/FloorShader.frag',
       por_set=['_WorldSizeIncrease=0','_Color=0.604,0.804,0.596,1','_Color2=0.65,0.85,0.64,1',
                '_StoneColor=0.604,0.804,0.596,1','_StoneEdge=0.396,0.396,0.396,1','_EdgeColor=0,0,0,1',
                '_EdgeThickness=0.06','_Rect=4.3,0,3.2,-0.43']),
  dict(name='StatusBar',
       ref='shader_extract/glsl_exact/Custom__StatusBar__08_PS.glsl',
       ref_ov='vec4(_270,_271,_272,1.0)',
       ref_set=['cb0._m6=0.2,0.4,0.3','cb0._m8=0.7,0.9,0.7','cb0._m10=0.9,0.5,0.2',
                'cb0._m12=0.5,0.5,0.9','cb0._m14=0,0.35,0,0'],
       por='tools/localgl/mirror/StatusBar.frag',
       por_set=['_Color=0.2,0.4,0.3,1','_Color2=0.7,0.9,0.7,1','_Color3=0.9,0.5,0.2,1',
                '_PauseColor=0.5,0.5,0.9,1','_FillAmount=0.35','_Pause=0']),
  dict(name='BoosterShader(albedo)',
       ref='shader_extract/glsl_exact/Custom__BoosterShader__08_PS.glsl',
       ref_ov='vec4(_321,_322,_323,1.0)',
       ref_set=['cb0._m6=1,1,1','cb0._m8=0.5,0.5,0.5','cb0._m11=0,0,0','cb1._m4=0,0,-6'],
       tex='tools/localgl/assets/white.png',
       por='tools/localgl/mirror/BoosterShader.frag',
       por_set=['_Color=1,1,1,1','_Color2=0.5,0.5,0.5,1','_IconColor=0,0,0,0','_IconUV=1,1,0,0',
                '_HasIcon=1','_Foil=0','_WorldSpaceCameraPos=0,0,-6']),
  dict(name='FloorShaderForest',
       plane=9.0,
       ref='shader_extract/glsl_exact/Custom__FloorShaderForest__08_PS.glsl',
       ref_ov='vec4(_260,_261,_262,1.0)',
       ref_set=['cb0._m14=0,0,0,0','cb0._m15=4.3,0,3.2,-0.43','cb0._m6=0.4,0.6,0.4',
                'cb0._m8=0.7,0.9,0.7','cb0._m10=0,0,0','cb0._m17=0.06,0,0,0','cb2._m3=0,0,0'],
       tex='tools/localgl/assets/white.png',
       por='tools/localgl/mirror/FloorShaderForest.frag',
       por_set=['_WorldSizeIncrease=0','_Color=0.4,0.6,0.4,1','_Color2=0.7,0.9,0.7,1',
                '_EdgeColor=0,0,0,1','_EdgeThickness=0.06','_Rect=4.3,0,3.2,-0.43']),
  dict(name='FloorShaderIsland',
       plane=9.0,
       ref='shader_extract/glsl_exact/Custom__FloorShaderIsland__08_PS.glsl',
       ref_ov='vec4(_376,_377,_378,1.0)',
       ref_set=['cb0._m14=0,0,0,0','cb0._m15=4.3,0,3.2,-0.43','cb0._m20=0.2,0.5,0.7',
                'cb0._m7=0.6,0.8,0.6','cb0._m11=0,0,0','cb0._m9=0.9,0.3,0.3',
                'cb0._m17=0.06,0,0,0','cb3._m3=0,0,0','cb1.m=0,0,0,0'],
       tex='tools/localgl/assets/white.png',
       por='tools/localgl/mirror/FloorShaderIsland.frag',
       por_set=['_Rect=4.3,0,3.2,-0.43','_IslandDownsize=0','_WaterColor=0.2,0.5,0.7,1',
                '_FaceColor=0.6,0.8,0.6,1','_EdgeColor=0,0,0,1','_OutlineColor=0.9,0.3,0.3,1',
                '_EdgeThickness=0.06','_Time=0,0,0,0']),
  dict(name='TransportArrowShader',
       plane=9.0, wp='TEXCOORD1',
       ref='shader_extract/glsl_exact/Custom__TransportArrowShader__03_PS.glsl',
       ref_ov='vec4(_313,_314,_315,1.0)',
       ref_set=['cb0._m4=0.9,0.2,0.2','cb0._m5=0.1,0.1,0.1','cb0._m6=0.9,0.9,0.2','cb0._m7=0.2,0.6,0.9',
                'cb0._m8=-3,0','cb0._m10=3,0','cb0._m12=0,2.4','cb0._m14=0.12,0.06,0.5','cb0._m15=0.6'],
       por='tools/localgl/mirror/TransportArrowShader.frag',
       por_set=['_Color=0.9,0.2,0.2,1','_OutlineColor=0.1,0.1,0.1,1','_LineColor=0.9,0.9,0.2,1',
                '_CarColor=0.2,0.6,0.9,1','_Start=-3,0,0,0','_Middle=0,2.4,0,0','_End=3,0,0,0',
                '_LineThickness=0.12','_OutlineThickness=0.06','_HighlightAmount=0.6','_Noise=0.5','_Time=0,0,0,0']),
  dict(name='TransportArrowMainland',
       plane=9.0, wp='TEXCOORD1',
       ref='shader_extract/glsl_exact/Custom__TransportArrowMainlandShader__03_PS.glsl',
       ref_ov='vec4(_322,_323,_324,1.0)',
       ref_set=['cb0._m4=0.9,0.2,0.2','cb0._m5=0.1,0.1,0.1','cb0._m6=0.9,0.9,0.2',
                'cb0._m7=-3,0','cb0._m9=3,0','cb0._m11=0,2.4',
                'cb0._m13=0.12,0.06,0.5','cb0._m14=0.5,0'],
       por='tools/localgl/mirror/TransportArrowMainlandShader.frag',
       por_set=['_Color=0.9,0.2,0.2,1','_OutlineColor=0.1,0.1,0.1,1','_CircleColor=0.9,0.9,0.2,1',
                '_Start=-3,0,0,0','_Middle=0,2.4,0,0','_End=3,0,0,0',
                '_LineThickness=0.12','_OutlineThickness=0.06','_CircleNoise=0.5',
                '_IsBehind=0','_Noise=0.5','_Time=0,0,0,0']),
  dict(name='SewerPipeShader',
       plane=9.0, wp='TEXCOORD1',
       ref='shader_extract/glsl_exact/Custom__SewerPipeShader__03_PS.glsl',
       ref_ov='vec4(_290,_291,_292,1.0)',
       ref_set=['cb0._m4=0.9,0.2,0.2','cb0._m5=1','cb0._m6=0.1,0.1,0.1',
                'cb0._m7=0.8,0.8,0.2','cb0._m9=-3,0','cb0._m11=3,0',
                'cb0._m13=0.12,0.06,0.5,1.2'],
       por='tools/localgl/mirror/SewerPipeShader.frag',
       por_set=['_Color=0.9,0.2,0.2,1','_OutlineColor=0.1,0.1,0.1,1','_ThickColor=0.8,0.8,0.2,1',
                '_Start=-3,0,0,0','_End=3,0,0,0','_LineThickness=0.12','_OutlineThickness=0.06',
                '_Noise=0.5','_HighlightAmount=1.2','_BaseAlpha=1']),
  dict(name='ConflictOutlineSdf',
       plane=9.0, wp='TEXCOORD1',
       ref='shader_extract/glsl_exact/Custom__ConflictOutlineSdfShader__03_PS.glsl',
       ref_ov='vec4(_211,_212,_213,1.0)',
       ref_set=['cb0._m4=0.9,0.2,0.2','cb0._m5=0.1,0.2,0.9','cb0._m6=1.4,2.2,0,0','cb0._m8=0.08'],
       por='tools/localgl/mirror/ConflictOutlineSdfShader.frag',
       por_set=['_Color=0.9,0.2,0.2,1','_OutlineColor=0.1,0.2,0.9,1','_Size=1.4,2.2,0,0',
                '_OutlineThickness=0.08','_Time=0,0,0,0']),
  dict(name='SpiritImageEffect',
       tex='tools/localgl/assets/grad.png',
       ref='shader_extract/glsl_exact/Custom__SpiritImageEffect__01_PS.glsl',
       ref_ov='vec4(_62.x,_62.y,_62.z,1.0)',
       ref_set=['cb1.m=0,0,0,0','cb0._m2=40,0,0,0'],
       por='tools/localgl/mirror/SpiritImageEffect.frag',
       por_set=['_Weight=40','_Time=0,0,0,0']),
  dict(name='SpiritTransition',
       tex='tools/localgl/assets/grad.png',
       ref='shader_extract/glsl_exact/Custom__SpiritTransitionEffect__01_PS.glsl',
       ref_set=['cb0._m2=40,0,0,0'],
       por='tools/localgl/mirror/SpiritTransitionEffect.frag',
       por_set=['_Weight=40']),
  dict(name='SuperSampled',
       tex='tools/localgl/assets/stripe.png',
       ref='shader_extract/glsl_exact/Custom__SuperSampled_Texture__02_PS.glsl',
       ref_ov='vec4(_58,_59,_60,1.0)',
       ref_set=['cb0._m2=0,0,0,0','cb0._m3=0.8,0.6,0.4,1'],
       por='tools/localgl/mirror/SuperSampledTexture.frag',
       por_set=['_Color=0.8,0.6,0.4,1','_Bias=0']),
  dict(name='ConveyorArrowShader',
       plane=9.0, wp='TEXCOORD1',
       ref='shader_extract/glsl_exact/Custom__ConveyorArrowShader__03_PS.glsl',
       ref_ov='vec4(_254,_255,_256,1.0)',
       ref_set=['cb0._m4=0.9,0.2,0.2','cb0._m5=0.1,0.1,0.1','cb0._m6=-3,0','cb0._m8=3,0',
                'cb0._m10=0.12,0.06,0.35,0.5'],
       por='tools/localgl/mirror/ConveyorArrowShader.frag',
       por_set=['_Color=0.9,0.2,0.2,1','_OutlineColor=0.1,0.1,0.1,1','_Start=-3,0,0,0','_End=3,0,0,0',
                '_LineThickness=0.12','_OutlineThickness=0.06','_SideLength=0.35','_Noise=0.5','_Time=0,0,0,0']),
  dict(name='EnergyCableShader',
       plane=9.0, wp='TEXCOORD1',
       ref='shader_extract/glsl_exact/Custom__EnergyCableShader__03_PS.glsl',
       ref_ov='vec4(_361,_362,_363,1.0)',
       ref_set=['cb0._m4=0.9,0.2,0.2','cb0._m5=0.1,0.1,0.1','cb0._m7=-3,0','cb0._m9=3,0','cb0._m11=0,2.4',
                'cb0._m13=0.12,0.06,0.5','cb0._m14=0,0'],
       por='tools/localgl/mirror/EnergyCableShader.frag',
       por_set=['_Color=0.9,0.2,0.2,1','_OutlineColor=0.1,0.1,0.1,1','_Start=-3,0,0,0','_Middle=0,2.4,0,0',
                '_End=3,0,0,0','_LineThickness=0.12','_OutlineThickness=0.06','_Noise=0.5',
                '_DrawCircle=0','_IsBehind=0','_Time=0,0,0,0']),
  dict(name='ArrowSdfShader',
       plane=9.0, wp='TEXCOORD1',
       ref='shader_extract/glsl_exact/Custom__ArrowSdfShader__03_PS.glsl',
       ref_ov='vec4(_266,_267,_268,1.0)',
       ref_set=['cb0._m4=0.9,0.2,0.2','cb0._m5=0.1,0.1,0.1','cb0._m6=-3,0','cb0._m8=3,0',
                'cb0._m10=0.12,0.06,0.35,0.5'],
       por='tools/localgl/mirror/ArrowSdfShader.frag',
       por_set=['_Color=0.9,0.2,0.2,1','_OutlineColor=0.1,0.1,0.1,1','_Start=-3,0,0,0','_End=3,0,0,0',
                '_LineThickness=0.12','_OutlineThickness=0.06','_SideLength=0.35','_Noise=0.5','_Time=0,0,0,0']),
  dict(name='GridShader(cov)',
       plane=9.0, wp='TEXCOORD1',
       ref='shader_extract/glsl_exact/Custom__GridShader__03_PS.glsl',
       ref_ov='vec4(_215,_215,_215,1.0)',
       ref_set=['cb0._m9=0.75,0.85','cb0._m8=0.1','cb0._m10=1'],
       por='tools/localgl/mirror/GridShader.frag',
       por_set=['_GridWidth=0.75','_GridHeight=0.85','_LineWidth=0.1','_GridAlpha=1']),
  dict(name='GenericCardShader',
       ref='shader_extract/glsl_exact/Custom__GenericCardShader__16_PS.glsl',
       ref_ov='vec4(_216,_217,_218,1.0)', ref_set=['cb0._m6=1,1,1','cb0._m8=0.5,0.5,0,0','cb0._m10=0.02,0,0,0'],
       por='tools/localgl/mirror/GenericCardShader.frag', por_set=['_Color=1,1,1,1','_Size=0.5,0.5,0,0','_BorderThickness=0.02']),
]

=======
>>>>>>> develop
def run(cmd):
    subprocess.run(cmd, shell=True, cwd=ROOT, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

rows = []
for c in CASES:
    a = '/tmp/va_ref.png'; b = '/tmp/va_por.png'
    # 镜像缺失(历史上手工生成在 /tmp, 非持久)时跳过而不是整表崩掉
    _missing = [x for x in (c['ref'], c['por']) if not os.path.exists(os.path.join(ROOT, x))]
    if _missing:
        print('SKIP %-32s 缺文件: %s' % (c['name'], ', '.join(_missing)))
        continue
    tex = f" --tex {c['tex']}" if c.get('tex') else ''
    pl = f" --plane {c['plane']}" if c.get('plane') else ''
    wp = f" --wpname {c['wp']}" if c.get('wp') else ''
    ov = f" --override \"{c['ref_ov']}\"" if c.get('ref_ov') else ''
    pov = f" --override \"{c['por_ov']}\"" if c.get('por_ov') else ''
    run(f"{R} {c['ref']} {a} --size {S}{tex}{pl}{wp}{ov} " + ' '.join(f'--set {s}' for s in c['ref_set']))
    run(f"{R} {c['por']} {b} --size {S}{tex}{pl}{wp}{pov} " + ' '.join(f'--set {s}' for s in c['por_set']))
    out = subprocess.run(f"{D} {a} {b} --out /tmp/va_diff", shell=True, cwd=ROOT, capture_output=True, text=True).stdout
    j = json.loads(out.split('\n')[0])
    rows.append((c['name'], j['mean'], j['p95'], j['max'], j['over12_pct']))

print('%-26s %8s %8s %6s %8s' % ('对照项', '均值差', 'p95', '最大', '>12占比%'))
for n, m, p, mx, pct in rows:
    print('%-26s %8.2f %8.0f %6.0f %8.2f' % (n, m, p, mx, pct))
