# Contact sheet helper: sheet(paths, out, cell=400, cols=4). Uses bpy images + numpy.
import bpy, numpy as np, os
def _load(p, cell):
    im = bpy.data.images.load(p, check_existing=False)
    im.scale(cell, cell)
    a = np.array(im.pixels[:], dtype=np.float32).reshape(cell, cell, im.channels)[:, :, :3]
    bpy.data.images.remove(im)
    return a
def sheet(paths, out, cell=400, cols=4):
    rows = (len(paths) + cols - 1) // cols
    W = np.ones((rows * cell, cols * cell, 3), np.float32)
    for i, p in enumerate(paths):
        r, c = i // cols, i % cols
        if not os.path.exists(p):
            continue
        a = _load(p, cell)
        y0 = (rows - 1 - r) * cell
        W[y0:y0 + cell, c * cell:(c + 1) * cell] = a
    img = bpy.data.images.new("sheet_tmp", cols * cell, rows * cell, alpha=False)
    rgba = np.concatenate([W, np.ones(W.shape[:2] + (1,), np.float32)], axis=2)
    img.pixels[:] = rgba.ravel()
    img.filepath_raw = out
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)
    return out
