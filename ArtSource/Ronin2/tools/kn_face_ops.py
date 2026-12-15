# Face sculpt settings, edited each round. Local armature space: front is -Y, his left is +X.
# (center, radius (rx, ry, rz), displacement, mirror to the other side)
# Original character, from a written brief (round 3 on): straight nose with a clear bridge,
# cheekbones with a plane break below, block chin, angled jaw, fuller lower lip.
OPS = [
    # nose: clear bridge and a tip that reads from the front, nostril wings
    ((0, -0.092, 1.768), (0.009, 0.02, 0.02), (0, -0.018, 0), False),
    ((0, -0.090, 1.740), (0.013, 0.02, 0.010), (0, -0.030, -0.002), False),
    ((0.014, -0.090, 1.732), (0.008, 0.012, 0.006), (0.009, -0.008, 0), True),
    ((0, -0.085, 1.722), (0.008, 0.02, 0.005), (0, 0.003, 0), False),
    # upper jaw forward so the mouth does not sink under the nose
    ((0, -0.078, 1.714), (0.024, 0.02, 0.014), (0, -0.015, 0), False),
    # lips: fuller lower lip, dip under it
    ((0, -0.080, 1.707), (0.016, 0.02, 0.004), (0, -0.006, 0), False),
    ((0, -0.079, 1.693), (0.017, 0.02, 0.006), (0, -0.012, 0), False),
    ((0, -0.075, 1.683), (0.015, 0.02, 0.004), (0, 0.007, 0), False),
    # chin: forward, flat base
    ((0, -0.070, 1.672), (0.02, 0.02, 0.008), (0, -0.008, 0.002), False),
    ((0.017, -0.066, 1.674), (0.008, 0.02, 0.008), (0.006, -0.005, 0), True),
    # cheekbones and the plane below them
    ((0.07, -0.055, 1.765), (0.018, 0.025, 0.014), (0.009, -0.002, 0), True),
    ((0.05, -0.08, 1.762), (0.016, 0.02, 0.007), (0.003, -0.006, 0), True),
    ((0.055, -0.07, 1.728), (0.014, 0.02, 0.012), (-0.004, 0.005, 0), True),
    # brow ridge, glabella
    ((0.035, -0.095, 1.797), (0.016, 0.02, 0.008), (0, -0.006, 0), True),
    ((0, -0.095, 1.79), (0.01, 0.02, 0.008), (0, -0.004, 0), False),
    # temples
    ((0.085, -0.04, 1.80), (0.012, 0.03, 0.02), (-0.003, 0, 0), True),
]
NECK = 1.6
MOUTH_FWD = 0.0
MOUTH_W = 1.25
HEAD_S = 1.2
SMOOTH_IT = 6
EYE_S = 1.2       # eye size
EYE_IN = 0.003    # move eyes toward the nose
BROW_DOWN = 0.003
EYE_Z = 0.56      # eye height scale (almond)
EYE_UP = 0.001
BROW_THICK = 1.9
BROW_SLOPE = 0.12   # brow rises 1.2 cm per 10 cm outward: inner end lower
POST_SMOOTH = 4
# x scale by height (pristine z): jaw (back half of the face) and chin (front)
JAW_S = [(1.655, 1.0), (1.665, 1.3), (1.678, 1.55), (1.69, 1.68), (1.705, 1.48), (1.72, 1.18), (1.745, 1.0)]
CHIN_S = [(1.652, 1.0), (1.66, 1.35), (1.675, 1.35), (1.69, 1.15), (1.70, 1.0)]
