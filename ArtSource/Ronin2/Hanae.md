# Hanae · Ronin 10

> The live Arena scene uses [Hanae R11](R11.md). The notes below document the R10 release and the shared base mesh.

Both team variants use the same adult character, fitted skeleton and animation set. The source of truth is the editable Blender file together with its construction scripts. The Windows Player uses the exported FBX, per-surface maps and the Hanae URP shader. Animation is in place. FighterView is responsible for support-foot placement, two-handed constraints, gaze, blinking, hair and garment response at runtime.

## Source and license

The starting topology in `tools/r10_head.json.gz` is the head and eyes from **Body Female - Realistic** by **Dan Ulrich**. The collection in Blender Studio's [Human Base Meshes 1.4.1](https://download.blender.org/demo/asset-bundles/human-base-meshes/) is marked CC0 in its Blender asset metadata. See the [Blender source notice](https://projects.blender.org/blender/blender/commit/4c4293010c2e21122b54681cd22556b727efbb11) and the [CC0 dedication](https://creativecommons.org/publicdomain/zero/1.0/). The asset bundle has SHA-256 `811f43accbb31a88266d932f8f5563b2d13586fca0ba2693aad1f5fe582b3515`. The derived geometry input has SHA-256 `5207dff3fc902d54729107f7e3dfe7ed6dfa0d070acfbe0ed45e3e820a75afed`.

The scripts resculpt that geometry, build facial and hair controls, produce the skin, eyes, hair and fur maps, fit the project's original costume and armature and bake the hand constraints on the attack clips. No footage, textures, animations or models from the visual reference are included. The license statement above applies to the CC0 source geometry.

## Rebuild from the Unity repository root

Use Blender 5.3 in background mode. Choose an unused output directory. The script opens R8 as a starting file and saves a new R10 file. Unused legacy geometry is hidden from export.

```powershell
$actor = Join-Path $PWD 'ArtSource/Ronin2'
$out = Join-Path $PWD 'Builds/Hanae-export'
& 'D:/blender/blender.exe' -b --factory-startup --disable-autoexec -t 5 "$actor/Ronin2_r8.blend" --python-exit-code 1 -P "$actor/tools/r10_build.py" -- $out
```

Check the new `Ronin2_r10.blend`, `animation.json`, `anthropometry.json`, `Ronin_r10.fbx` and 14 TGA maps in the export directory. Keep the Unity .meta files with their existing GUIDs. The FBX belongs under `Assets/ArenaRL/Art/Ronin` and the maps under its `Textures` subfolder. The active Arena scene already references these files. When intentionally refreshing a staged scene in Unity 6000.3.29f1, `ArenaRL.EditorTools.RoninImport.UseRoninInScene` remaps materials and clips and reapplies the light settings from `ForestScenery.ApplyPortraitLighting`. It saves Arena.unity. Use the ordinary ArenaBuild.BuildWindows method when building without changing scene inputs.

