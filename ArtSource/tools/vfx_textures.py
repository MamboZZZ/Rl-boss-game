# Effect textures for the arena (student asked for better effects, 2026-12-05; view only). Run inside Blender:
#   runpy.run_path(".../vfx_textures.py")["make_all"](out_dir)
# Each texture is white/grey on transparent; Unity tints it per event (particle colour) and the Sprites/Default material's
# tint > 1 feeds the bloom, as for the old soft dot. Built from simple shapes with numpy so every shape is a few lines:
#   fx_star    impact star: 4 long + 4 short tapered spikes and a hot core (hits, blocks, guard break)
#   fx_spark   spark: small hot core with a soft halo; stretched along its velocity in Unity, so it reads as a streak
#   fx_ring    shockwave ring with a bright inner edge (heavy hits, guard break, KO)
#   fx_slash   sword arc, u = along the swing (1 = leading edge), v = inner -> outer radius: soft glow, bright edge, streaks
#   fx_puff    2x2 sheet of toon dust puffs (overlapping discs, light top, darker bottom) for dodges and KO
#   fx_shard   sharp shard (guard break)
#   fx_leaf    2x2 sheet of small leaves (ambient leaf fall in the forest)
# Shapes and sizes are (proposed), set by eye; no published source.
import bpy, math
import numpy as np

rng = np.random.default_rng(11)

def grid(w, h):
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    return (x + 0.5) / w, (y + 0.5) / h                     # 0..1, y up (Blender image rows start at the bottom)

def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)

def star(n=256):
    x, y = grid(n, n); dx, dy = x - 0.5, y - 0.5; r = np.hypot(dx, dy) * 2; th = np.arctan2(dy, dx)
    a = np.zeros_like(r)
    for k in range(8):
        ang = k * math.pi / 4 + 0.12; length = 0.98 if k % 2 == 0 else 0.55
        d = np.abs((th - ang + math.pi) % (2 * math.pi) - math.pi)          # angular distance to the spike
        width = 0.16 * (1 - np.clip(r / length, 0, 1)) + 1e-3               # tapers to a point at its tip
        a = np.maximum(a, np.exp(-(d * np.maximum(r, 0.05) / (width * 0.35)) ** 2) * (r < length))
    a = np.maximum(a, np.exp(-(r / 0.22) ** 2))                                # core
    a = np.maximum(a, 0.35 * np.exp(-(r / 0.5) ** 2))                          # soft halo
    return np.dstack([np.ones_like(a)] * 3 + [np.clip(a, 0, 1)])

def spark(n=64):
    x, y = grid(n, n); r = np.hypot(x - 0.5, y - 0.5) * 2
    a = np.clip(np.exp(-(r / 0.25) ** 2) + 0.4 * np.exp(-(r / 0.6) ** 2), 0, 1) * smooth(1.0, 0.85, r)
    return np.dstack([np.ones_like(a)] * 3 + [a])

def ring(n=256):
    x, y = grid(n, n); r = np.hypot(x - 0.5, y - 0.5) * 2
    a = np.exp(-((r - 0.86) / 0.045) ** 2) + 0.5 * np.exp(-((r - 0.8) / 0.1) ** 2) * (r < 0.86)
    a *= smooth(1.0, 0.94, r)
    return np.dstack([np.ones_like(a)] * 3 + [np.clip(a, 0, 1)])

def slash(w=512, h=128):
    u, v = grid(w, h)
    a = 0.55 * smooth(0.05, 0.85, v) * smooth(1.0, 0.9, v)                     # soft body, densest near the outer edge
    a = np.maximum(a, np.exp(-((v - 0.86) / 0.035) ** 2))                       # bright cutting edge
    for _ in range(9):                                                         # brush streaks from the leading edge back
        vc = rng.uniform(0.3, 0.95); start = rng.uniform(0.0, 0.6); wdt = rng.uniform(0.008, 0.02)
        a = np.maximum(a, rng.uniform(0.5, 0.9) * np.exp(-((v - vc) / wdt) ** 2) * smooth(start, start + 0.25, u))
    a *= smooth(0.0, 0.25, u)                                                  # the tail end thins out
    a *= smooth(0.0, 0.08, v)
    rgb = np.dstack([np.ones_like(a)] * 3)
    return np.dstack([rgb, np.clip(a, 0, 1)])

def puff_cell(n):
    x, y = grid(n, n); inside = np.zeros_like(x); shade = np.zeros_like(x)
    blobs = [(0.5, 0.42, 0.26)] + [(0.5 + rng.uniform(-0.22, 0.22), 0.42 + rng.uniform(-0.12, 0.2), rng.uniform(0.13, 0.2)) for _ in range(5)]
    for cx, cy, rr in blobs:
        d = np.hypot(x - cx, y - cy) / rr
        inside = np.maximum(inside, smooth(1.0, 0.9, d))
        shade = np.maximum(shade, (y - cy) / rr * 0.5 + 0.5)                   # light top of each blob
    g = 0.72 + 0.28 * np.clip(shade, 0, 1)
    edge = smooth(0.0, 0.25, inside) * (1 - smooth(0.25, 1.0, inside)) * 0.15      # thin darker rim (toon)
    g = np.clip(g - edge, 0, 1)
    return np.dstack([g, g, g, inside * 0.9])

def sheet(cell, n=128):
    rows = [np.hstack([cell(n), cell(n)]) for _ in range(2)]
    return np.vstack(rows)

def shard(n=64):
    x, y = grid(n, n)
    # long thin triangle from bottom centre to top: inside if |x-0.5| < half-width shrinking with y
    hw = 0.18 * (1 - y)
    d = np.abs(x - 0.5) - hw
    a = smooth(0.02, -0.01, d) * smooth(0.02, 0.06, y) * smooth(1.0, 0.95, y)
    g = 0.75 + 0.25 * (x < 0.5)                                                # two facets
    return np.dstack([g * np.ones_like(a), g * np.ones_like(a), g * np.ones_like(a), a])

def leaf_cell(n):
    x, y = grid(n, n); ang = rng.uniform(-0.6, 0.6)
    c, s = math.cos(ang), math.sin(ang); px, py = (x - 0.5) * c - (y - 0.5) * s, (x - 0.5) * s + (y - 0.5) * c
    L, W = 0.42, rng.uniform(0.13, 0.2)
    t = np.clip(py / L, -1, 1); hw = W * np.sqrt(np.clip(1 - t * t, 0, 1)) * (1 - 0.3 * t)
    inside = smooth(0.015, -0.01, np.abs(px) - hw) * (np.abs(py) < L)
    stem = smooth(0.012, 0.0, np.abs(px)) * (py < -L * 0.7) * (py > -L * 1.15)
    vein = smooth(0.01, 0.0, np.abs(px)) * (np.abs(py) < L * 0.8)
    g = 0.85 + 0.15 * (px > 0) - 0.25 * vein
    a = np.clip(inside + stem, 0, 1)
    return np.dstack([g, g, g, a])

TEXTURES = {"fx_star": star, "fx_spark": spark, "fx_ring": ring, "fx_slash": slash,
            "fx_puff": lambda: sheet(puff_cell), "fx_shard": shard, "fx_leaf": lambda: sheet(leaf_cell, 64)}

def save(name, arr, out_dir):
    h, w = arr.shape[:2]
    img = bpy.data.images.get(name) or bpy.data.images.new(name, w, h, alpha=True)
    if img.size[0] != w or img.size[1] != h: img.scale(w, h)
    img.pixels.foreach_set(arr.astype(np.float32).ravel())
    img.filepath_raw = f"{out_dir}/{name}.png"; img.file_format = 'PNG'; img.save()
    return img.filepath_raw

def make_all(out_dir):
    return {k: save(k, f(), out_dir) for k, f in TEXTURES.items()}

def contact_sheet(path, out_dir):
    """Every texture on a dark background, for the student to look at."""
    tiles = []
    for k, f in TEXTURES.items():
        arr = f(); h, w = arr.shape[:2]; s = 256 / max(h, w)
        hh, ww = max(1, int(h * s)), max(1, int(w * s))
        yi = (np.arange(hh) / s).astype(int).clip(0, h - 1); xi = (np.arange(ww) / s).astype(int).clip(0, w - 1)
        a = arr[yi][:, xi]; tile = np.zeros((256, 256, 4), np.float32); tile[..., 3] = 1; tile[..., :3] = 0.12
        tile[:hh, :ww, :3] = a[..., :3] * a[..., 3:4] + 0.12 * (1 - a[..., 3:4]); tiles.append(tile)
    row = np.hstack(tiles)
    save("fx_contact", row, out_dir); return path
