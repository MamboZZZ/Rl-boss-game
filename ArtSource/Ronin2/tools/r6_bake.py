# Round 6 (art loop extension, 2026-12-15): UVs and baked textures for the r6 meshes.
#   ns = {}; exec(open(r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools\r6_bake.py").read(), ns)
#   ns['unwrap4'](); ns['bake4'](); ns['finals4']()
# Executes r5_bake.py (same sources, slub, AO softening, five materials, texture names and channel layout), writing
# to textures_r6\. The face paint (tools\face.png) is the r6 repaint from r6_build (paint_face5 with the r6 MOUTH_Z
# and NOSTRIL_Z); the r5 paint is kept as tools\face_r5.png. Ronin_Props is copied from textures_r5 (unchanged
# since r3). Re-baked because the head, the hair strands and the hakama gusset changed (new UVs).
import bpy, os

TOOLS = r"D:\Unity\Rl boss game\ArtSource\Ronin2\tools"
exec(open(TOOLS + r"\r5_bake.py").read())
OUT = r"D:\Unity\Rl boss game\ArtSource\Ronin2\textures_r6"
OUT_R3 = r"D:\Unity\Rl boss game\ArtSource\Ronin2\textures_r5"     # props copied from here; finals re-point from here
