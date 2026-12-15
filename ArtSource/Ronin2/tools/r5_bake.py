# Round 5 (art loop, 2026-12-15): UVs and baked textures for the r5 meshes.
#   ns = {}; exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r5_bake.py").read(), ns)
#   ns['unwrap4'](); ns['bake4'](); ns['finals4']()
# Executes r4_bake.py first; same five materials, texture names and channel layout (BaseColor sRGB; Normal OpenGL Y+;
# Mask linear R metallic, G AO, B 0, A smoothness), written to textures_r5\. The face paint (tools\face.png) is the
# r5 repaint from r5_build.paint_face5(). Ronin_Props is copied from textures_r4 (unchanged since r3).
# r5 changes (r4 critic list 5, N3, N8, N10; all proposed):
#  * uneven threads: slub streaks along the warp AND the weft (r4: warp only, bump only), about 3 mm wide and 1-4 cm
#    long, in the bump and as a +-6 % value change in the base colour, so the cloth no longer reads as smooth satin;
#  * pleat shading: the cloth and gi AO (Mask G) is blurred inside the UV islands (sigma 4 px, about 3x the r4
#    falloff) and lifted so the darkest crease is 40 % of the base: ao' = 0.4 + 0.6 * ao.
import bpy, os, math, shutil
import numpy as np

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\r4_bake.py").read())
OUT = r"D:\Unity\Rl boss game\ArtSource\Ronin2\textures_r5"
OUT_R3 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\textures_r4"     # props copied from here; finals re-point from here
SLUB5_SCALE = 350.0      # thin direction: 1/350 m = about 3 mm per streak (proposed)
SLUB5_LONG = 40.0        # long direction: about 2.5 cm (proposed)
SLUB5_COLOUR = 0.12      # base colour x (0.94 .. 1.06) (proposed)
AO_FLOOR = 0.40          # darkest crease = 40 % of the base (critic N8, proposed)
AO_BLUR_PX = 4.0         # gaussian sigma in texels (critic N8: about 3x wider falloff, proposed)
AO_SOFT_GROUPS = ('Ronin_Cloth', 'Armor_Gi')

_make_source4_r4 = make_source4


def add_slub5(nt):
    L = nt.links.new
    b = _principled(nt)
    att = nt.nodes.new('ShaderNodeAttribute'); att.attribute_name = 'rest_pos'
    outs = []
    for scl in ((SLUB5_SCALE, SLUB5_SCALE, SLUB5_LONG), (SLUB5_LONG, SLUB5_LONG, SLUB5_SCALE)):
        sc = nt.nodes.new('ShaderNodeVectorMath'); sc.operation = 'MULTIPLY'
        sc.inputs[1].default_value = scl; L(att.outputs['Vector'], sc.inputs[0])
        nz = nt.nodes.new('ShaderNodeTexNoise'); nz.inputs['Scale'].default_value = 1.0
        nz.inputs['Detail'].default_value = 3.0; nz.inputs['Roughness'].default_value = 0.6
        L(sc.outputs[0], nz.inputs['Vector'])
        outs.append(nz.outputs['Fac'])
    add = nt.nodes.new('ShaderNodeMath'); add.operation = 'ADD'
    L(outs[0], add.inputs[0]); L(outs[1], add.inputs[1])               # 0..2, mean about 1
    bumps = _nodes(nt, 'BUMP')
    if bumps:
        bump = bumps[0]
        h = bump.inputs['Height'].links[0].from_socket
        m = nt.nodes.new('ShaderNodeMath'); m.operation = 'MULTIPLY_ADD'
        L(add.outputs[0], m.inputs[0]); m.inputs[1].default_value = 0.6; L(h, m.inputs[2])
        L(m.outputs[0], bump.inputs['Height'])
    if b.inputs['Base Color'].links:
        src = b.inputs['Base Color'].links[0].from_socket
        f = nt.nodes.new('ShaderNodeMapRange')
        f.inputs['From Min'].default_value = 0.6; f.inputs['From Max'].default_value = 1.4
        f.inputs['To Min'].default_value = 1 - SLUB5_COLOUR / 2; f.inputs['To Max'].default_value = 1 + SLUB5_COLOUR / 2
        L(add.outputs[0], f.inputs['Value'])
        mul = nt.nodes.new('ShaderNodeMix'); mul.data_type = 'RGBA'; mul.blend_type = 'MULTIPLY'
        mul.inputs['Factor'].default_value = 1.0
        L(src, mul.inputs[6]); L(f.outputs['Result'], mul.inputs[7])
        L(mul.outputs[2], b.inputs['Base Color'])


def make_source4(kind):
    c = _make_source4_r4(kind)
    if kind in ('Ronin_Hakama', 'Armor_Gi', 'Ronin_Cloth', 'Tabi'):
        add_slub5(c.node_tree)
    return c


def _blur_masked(a, m, sigma):
    r = int(3 * sigma)
    x = np.arange(-r, r + 1); k = np.exp(-0.5 * (x / sigma) ** 2); k /= k.sum()

    def conv(img):
        out = np.zeros_like(img)
        for i, w in zip(x, k):
            out += w * np.roll(img, i, axis=0)
        img2 = out; out = np.zeros_like(img)
        for i, w in zip(x, k):
            out += w * np.roll(img2, i, axis=1)
        return out
    num = conv(a * m); den = conv(m)
    return np.where(den > 1e-4, num / np.maximum(den, 1e-4), a)


_write_textures4_r4 = write_textures4


def write_textures4(images):
    """r4 writer, after softening the cloth and gi AO in the baked AO images (inside the used texels only)"""
    stats5 = {}
    for g in AO_SOFT_GROUPS:
        im = images['ao'][g]
        px = _px(im)
        ao = px[..., 0]
        alb = _px(images['albedo'][g])
        used = (alb[..., :3].sum(-1) > 1e-4).astype(np.float32)   # new images start black; baked texels + margin are not
        soft = _blur_masked(ao, used, AO_BLUR_PX)
        soft = AO_FLOOR + (1 - AO_FLOOR) * soft
        soft = np.where(used > 0, soft, ao)
        px[..., 0] = soft; px[..., 1] = soft; px[..., 2] = soft
        im.pixels.foreach_set(px.ravel())
        stats5[g] = {'ao_min_used': round(float(soft[used > 0].min()), 3),
                     'ao_p05_used': round(float(np.percentile(soft[used > 0], 5)), 3)}
    res = _write_textures4_r4(images)
    res['ao_soft'] = stats5
    return res
