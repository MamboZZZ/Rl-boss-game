# Notes for Codex

## Removed on 2026-12-22: do not bring these back

These 27 materials in `Assets/ArenaRL/Art/Ronin/Materials/` were left over from earlier Ronin rounds and were removed because nothing uses them:

ArmorDark_GiLining, Armor_Gi, Armor_Panels, Katana_Blade, Katana_Brass, Katana_Iron, Katana_Ito, Katana_Same, R8_Face, R8_Mantle, Ronin_Cloth, Ronin_Fur, Ronin_Hair, Ronin_Hakama, Ronin_Hakama_In, Ronin_Hakama_dk, Ronin_Hakama_dk_In, Ronin_Kit, Ronin_Tabi, Ronin_Tie, Ronin_Visage, Ronin_White, Ronin_Wood, Saya_Cord, Saya_Horn, Saya_Lacquer, Skin

- `Ronin_r11.fbx` and the R12 work copy `Ronin_r12.fbx` contain the same 9 materials: Armor_Brocade, R10_Fringe, R10_Iris, R10_Mane, R10_Mantle, R10_Visage, R11_Blade, R8_Craft, Ronin_Props.
- The only other references were 27 old `externalObjects` entries in `Ronin_r11.fbx.meta`. They were removed too.
- When you bring R12 into this folder, do not copy these 27 `.mat` files back. Also remove the same 27 `externalObjects` entries from `Ronin_r12.fbx.meta`.

## Still needed: do not delete

- **The 23 older textures in `Assets/ArenaRL/Art/Ronin/Textures/`:** Armor_Gi_\*, Armor_Panels_\*, R8_Face_\*, R8_Mantle_\*, Ronin_Cloth_\*, Ronin_Fur_\*, Ronin_Hair_\*, Ronin_Kit_\*, Ronin_Visage_\* and Skin_\*. `ArtSource/Ronin2/Ronin2_r8.blend` links them, and `ArtSource/Ronin2/tools/r10_build.py` stops with `FileNotFoundError` if any is missing.
- **`Assets/ArenaRL/Art/Forest/Loam.tga`:** it sits in the `_MainTex` slot of `Forest_Earth.mat` and `Forest_EarthDark.mat`. R12 adds `Loam.shader`, which has a `_MainTex` "Fallback sheet" property. Keep the texture until it is clear whether R12 uses it.

## Checks after the removal

- The build has 0 errors.
- The rules v42 bot matches are identical byte for byte to the build before: 7 pairs, 40 matches each, and every replay matched (40/40).
- `Tools/Test-ReplayExamples.ps1` passes all 10 examples.
