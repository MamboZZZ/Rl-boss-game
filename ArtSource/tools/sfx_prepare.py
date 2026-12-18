# Prepare recorded CC0 clips for the game (D-033 addendum, student chose recorded sounds 2026-12-05). Run in Blender (aud +
# numpy):  runpy.run_path(".../sfx_prepare.py")["prepare"](download_root, out_dir)
# For each clip: mono, leading silence trimmed (with 5 ms kept before the first sound), short fade-out, peak-normalised so
# every event plays at a similar level (ambience is normalised by RMS instead), 16-bit WAV. Hits were first layered from two
# recordings (a blade slice and a body impact); since 2026-12-05 they are wet-towel body hits (body_set, below).
# Sources (all CC0, pages checked 2026-12-05; see Assets/ArenaRL/Art/Audio/Recorded/SOURCES.txt):
#   SN  StarNinjas, "20 Sword Sound Effects (Attacks and Clashes)", opengameart.org/content/20-sword-sound-effects-attacks-and-clashes
#   TWs TinyWorlds, "Different steps on wood, stone, leaves, gravel and mud", opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud
#   TWf TinyWorlds, "Forest Ambience", opengameart.org/content/forest-ambience
#   UP  untamedpixels, "150 Combat Sound Effects" (a CC0 compilation; its melee hits are Kenney's), opengameart.org/content/100-combat-sound-effects
#   SNM Still North Media (Ben Jaszczak & Brian Nelson), "Medieval sound effects - Weapon impacts" / "- Weapon Textures", opengameart.org
#   QT  qubodup (Iwan Gabovitch), "40 wet towel club/pound/hit/attack sounds", opengameart.org/content/40-wet-towel-clubpoundhitattack-sounds
# Levels and trims are (proposed), chosen by measurement (peak / RMS), not by listening tests.
import aud, glob, os, wave
import numpy as np

def load(path):
    s = aud.Sound(path); a = s.data(); sr = int(s.specs[0])
    return (a.mean(axis=1) if a.ndim > 1 else a).astype(np.float64), sr

def trim(x, sr, rel=0.08, keep=0.005, max_len=None):
    env = np.abs(x); i = int(np.argmax(env > env.max() * rel)); i = max(0, i - int(keep * sr))
    y = x[i:]
    if max_len: y = y[: int(max_len * sr)]
    # cut the tail once it stays under -50 dB of the peak
    loud = np.where(np.abs(y) > np.abs(y).max() * 10 ** (-50 / 20))[0]
    if len(loud): y = y[: loud[-1] + int(0.02 * sr)]
    n = min(len(y), int(0.03 * sr)); y[-n:] *= np.linspace(1, 0, n)
    return y

def peak(x, db): return x * (10 ** (db / 20) / max(np.abs(x).max(), 1e-9))
def rms(x, db): return x * (10 ** (db / 20) / max(np.sqrt((x ** 2).mean()), 1e-9))

def mix(a, b, offset_s, sr, gb=1.0):
    k = int(offset_s * sr); n = max(len(a), k + len(b)); y = np.zeros(n); y[:len(a)] += a; y[k:k + len(b)] += gb * b; return y

def write(path, x, sr):
    pcm = (np.clip(x, -1, 1) * 32767).astype('<i2')
    with wave.open(path, 'wb') as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr); w.writeframes(pcm.tobytes())

def prepare(root, out, use_stillnorth=False, use_body=False, use_cut=False, kenney_dir="D:/Unity/Rl boss game/Assets/ArenaRL/Art/Audio"):
    os.makedirs(out, exist_ok=True); made = {}
    def put(name, x, sr, src): write(f"{out}/{name}.wav", x, sr); made[name] = src
    # block: knife-on-knife clashes (SN) unless the Still North katana blade-on-blade takes over
    sn_clash = sorted(glob.glob(f"{root}/starninjas/x_sword_clash/**/*.ogg", recursive=True), key=lambda p: int(p.split('.')[-2]))
    if not use_stillnorth:
        for i, p in enumerate(sn_clash[:6]):
            x, sr = load(p); put(f"clash_{i}", peak(trim(x, sr, max_len=1.2), -3), sr, "SN " + os.path.basename(p))
    # footsteps on the forest floor (TWs): mud and leaves
    for i, n in enumerate(["mud02", "leaves01", "leaves02"]):
        x, sr = load(f"{root}/tinyworlds_steps/x_DifferentSteps/{n}.ogg"); put(f"step_{i}", peak(trim(x, sr), -6), sr, f"TWs {n}.ogg")
    # forest ambience (TWf): whole seamless loop, gain only (trimming would break the seam)
    x, sr = load(f"{root}/tinyworlds_forest/Forest_Ambience.mp3"); put("ambience_forest", rms(x, -24), sr, "TWf Forest_Ambience.mp3 (gain only)")
    # hits (UP): blade slice + body impact, the impact 25 ms after the slice starts
    mel = f"{root}/untamedpixels/x_150gameeffectsounds"
    def g(pat): return sorted(glob.glob(f"{mel}/**/{pat}", recursive=True))
    slices = g("knife_slice*.wav"); med = g("impact_punch_medium_*.wav"); hev = g("impact_punch_heavy_*.wav")
    for i in range(4):
        a, sr = load(slices[i % len(slices)]); b, _ = load(med[i % len(med)])
        put(f"hit_{i}", peak(mix(trim(a, sr), trim(b, sr), 0.025, sr, 0.9), -3), sr,
            f"UP {os.path.basename(slices[i % len(slices)])} + {os.path.basename(med[i % len(med)])}")
        a, sr = load(slices[(i + 1) % len(slices)]); b, _ = load(hev[i % len(hev)])
        put(f"heavy_{i}", peak(mix(trim(a, sr), trim(b, sr), 0.03, sr, 1.2), -1.5), sr,
            f"UP {os.path.basename(slices[(i + 1) % len(slices)])} + {os.path.basename(hev[i % len(hev)])}")
    for i, p in enumerate(hev[:3]):                                  # KO: the heaviest body impacts, a little lower
        x, sr = load(p); put(f"ko_{i}", peak(trim(x, sr), -2), sr, "UP " + os.path.basename(p))
    if use_stillnorth: made.update(stillnorth(root, out, put)); sekiro_set(root, out, put)
    if use_body: body_set(root, out, put, kenney_dir)              # replaces hit_ and heavy_ (2026-12-05)
    if use_cut: katana_cut_set(root, out, put, kenney_dir)        # body hits + cut layer (2026-12-05)
    return made

def load48(path):
    """Still North files are 192 kHz mono takes; resample to 48 kHz."""
    s = aud.Sound(path).resample(48000, True); a = s.data()
    return (a.mean(axis=1) if a.ndim > 1 else a).astype(np.float64), 48000

def takes(x, sr, gap=0.6, rel=0.25, max_len=1.2):
    """Split a file of several takes at its onsets (5 ms RMS above rel x the loudest), longest max_len each."""
    w = int(sr * 0.005); env = np.sqrt(np.convolve(x ** 2, np.ones(w) / w, 'same')); above = env > env.max() * rel
    on = []
    for k in np.where(above[1:] & ~above[:-1])[0]:
        if not on or k - on[-1] > gap * sr: on.append(int(k))
    segs = []
    for j, o in enumerate(on):
        end = min(on[j + 1] - int(0.02 * sr) if j + 1 < len(on) else len(x), o + int(max_len * sr))
        segs.append(x[max(0, o - int(0.005 * sr)):end].copy())
    return segs

def stillnorth(root, out, put, which=("impacts", "textures")):
    """Katana clashes (Sabre-on-Katana and Norse-sword-on-Katana takes, the 8 loudest) and katana swings, Still North Media."""
    made = {}
    def path(sub, name):
        fs = glob.glob(f"{root}/stillnorth_{sub}/x/**/{name}.wav", recursive=True); return fs[0] if fs else None
    if "impacts" in which and False:                                   # replaced by sekiro_set (below), 2026-12-05
        segs = []
        for n in ("Sabre Katana Blade on Blade", "Norse Sword Katana Blade on Blade"):
            p = path("impacts", n)
            if p: x, sr = load48(p); segs += [(np.abs(s).max(), s, n) for s in takes(x, sr)]
        segs.sort(key=lambda t: -t[0])
        for i, (_, s, n) in enumerate(segs[:8]):
            put(f"clash_{i}", peak(trim(s, 48000, max_len=1.2), -3), 48000, f"SNM {n}.wav (take, loudest {i + 1})")
    if "textures" in which:
        p = path("textures", "Katana Swing")
        if p:
            x, sr = load48(p); segs = sorted(takes(x, sr, gap=0.4, rel=0.3, max_len=0.7), key=lambda s: -np.abs(s).max())
            for i, s in enumerate(segs[:6]):
                put(f"swing_{i}", peak(trim(s, sr, max_len=0.7), -6), sr, f"SNM Katana Swing.wav (take {i + 1})")
    return made

# ---- Sekiro-style clash (student, 2026-12-05: "the katana clash should sound like Sekiro") ----
# The Still North takes are damped (ring decays 30 dB in about 0.2 s). Analysis pieces on Sekiro describe its deflect as a
# loud clang with a different pitch from the flat block (Medium essay by gatherer286, year not checked; analysis, not the developer), and a
# freely hanging struck metal piece rings longer (David Dumais, sound-design article). So each clash keeps the real take
# for the hit and adds a ring made from that take's own strongest partials (1.5-9 kHz), each a pair of slightly detuned
# decaying sines (blades beat), plus a short synthetic room tail. Ring length, level and room are (proposed), by ear.
def partials(s, sr, n=6, lo=1500, hi=9000, min_gap=180):
    ip = int(np.argmax(np.abs(s))); tail = s[ip + int(0.01 * sr): ip + int(0.25 * sr)]
    F = np.abs(np.fft.rfft(tail * np.hanning(len(tail)))); f = np.fft.rfftfreq(len(tail), 1 / sr)
    band = (f > lo) & (f < hi); order = np.argsort(F * band)[::-1]; picked = []
    for k in order:
        if not band[k]: break
        if all(abs(f[k] - p[0]) > min_gap for p in picked): picked.append((float(f[k]), float(F[k])))
        if len(picked) == n: break
    m = max(a for _, a in picked); return [(fr, a / m) for fr, a in picked]

def sekiro_clash(s, sr, ring_s=1.1, ring_db=-7, room_wet=0.18, seed=0):
    r = np.random.default_rng(seed); ip = int(np.argmax(np.abs(s)))
    n = ip + int((ring_s + 0.4) * sr); t = np.arange(n - ip) / sr; ring = np.zeros(n - ip)
    for fr, a in partials(s, sr):
        tau = ring_s * 0.32 * (3000 / fr) ** 0.5                       # higher partials die out sooner
        beat = r.uniform(1.5, 4.0)
        ring += a * (np.sin(2 * np.pi * fr * t + r.uniform(0, 6)) + 0.6 * np.sin(2 * np.pi * (fr + beat) * t + r.uniform(0, 6))) * np.exp(-t / tau)
    ring *= np.minimum(t / 0.002, 1)
    y = np.zeros(n); y[:len(s)] += s
    y[ip:] += ring * (np.abs(s).max() * 10 ** (ring_db / 20) / max(np.abs(ring).max(), 1e-9))
    L = int(0.5 * sr); ir = r.standard_normal(L) * np.exp(-np.arange(L) / (0.12 * sr))   # small room / plate
    ir = np.convolve(ir, np.ones(6) / 6, 'same'); wet = np.convolve(y, ir)[:n]
    y = y + room_wet * wet * (np.abs(y).max() / max(np.abs(wet).max(), 1e-9))
    k = int(0.05 * sr); y[-k:] *= np.linspace(1, 0, k)
    return y

def sekiro_set(root, out, put, count=6):
    def path(name):
        fs = glob.glob(f"{root}/stillnorth_impacts/x/**/{name}.wav", recursive=True); return fs[0] if fs else None
    segs = []
    for nm in ("Sabre Katana Blade on Blade", "Norse Sword Katana Blade on Blade", "Sabre Norse Sword Blade on Blade"):
        p = path(nm)
        if p: x, sr = load48(p); segs += [(np.abs(s).max(), s, nm) for s in takes(x, sr)]
    segs.sort(key=lambda t: -t[0])
    for i, (_, s, nm) in enumerate(segs[:count]):
        y = sekiro_clash(trim(s, 48000, max_len=0.5), 48000, seed=i)
        put(f"clash_{i}", peak(y, -2), 48000, f"SNM {nm}.wav take + ring from its own partials (Sekiro-style)")

# ---- Body hits (student, 2026-12-05: "the cut hitting a person doesn't sound like hitting a person") ----
# The old hits had a metallic knife-slice layer (steel, not flesh). New hits are built from qubodup's "40 wet towel
# club/pound/hit/attack sounds" (QT, opengameart.org/content/40-wet-towel-clubpoundhitattack-sounds; a towel hitting a
# person's back), plus a short synthetic low thump (body weight) and a quiet Kenney cloth rustle [128] (the samurai wear
# cloth). No metal layer; the blade is heard on the swing event. Takes are chosen by measurement: the share of spectral
# energy under 300 Hz in the 150 ms after the peak (more = meatier); the 4 meatiest go to heavy, the next 4 to light,
# skipping takes with more than 20 clipped samples. Thump pitch/length, layer levels and offsets are (proposed), by ear.
def low_share(x, sr):
    ip = int(np.argmax(np.abs(x))); seg = x[max(0, ip - int(0.01 * sr)): ip + int(0.15 * sr)]
    F = np.abs(np.fft.rfft(seg * np.hanning(len(seg)))) ** 2; f = np.fft.rfftfreq(len(seg), 1 / sr)
    return float(F[f < 300].sum() / F.sum())

def thump(sr, f0, tau, L=0.35):
    t = np.arange(int(L * sr)) / sr
    ph = 2 * np.pi * (f0 * t + 0.6 * f0 * 0.02 * (1 - np.exp(-t / 0.02)))   # pitch falls from 1.6 f0 to f0 (impact)
    return np.sin(ph) * np.minimum(t / 0.002, 1) * np.exp(-t / tau)

def body_set(root, out, put, kenney_dir, seed=3):
    r = np.random.default_rng(seed)
    fs = sorted(glob.glob(f"{root}/qubodup_towel/x/**/wet_towel_on_body-*.flac", recursive=True))
    cand = []
    for p in fs:
        x, sr = load(p)
        if int((np.abs(x) > 0.995).sum()) > 20: continue
        cand.append((low_share(x, sr), p, x, sr))
    cand.sort(key=lambda c: -c[0])
    cloth = [load(p) for p in sorted(glob.glob(f"{kenney_dir}/cloth*.ogg"))]
    def build(x, sr, heavy, i):
        slap = trim(x, sr, max_len=0.45)
        th = thump(sr, r.uniform(55, 70) if heavy else r.uniform(80, 100), 0.10 if heavy else 0.06)
        c, csr = cloth[i % len(cloth)]; c = trim(c, csr, max_len=0.25)
        y = mix(peak(slap, 0), peak(th, 0), 0.004, sr, 0.75 if heavy else 0.5)
        y = mix(y, peak(c, 0), 0.012, sr, 0.22)
        if heavy: y = np.tanh(1.6 * y / np.abs(y).max())           # a little grit, as the synth heavy (sfx_synth.cut, removed 2026-12-18, in git history)
        return peak(y, -1.5 if heavy else -3)
    made = {}
    for i, (ls, p, x, sr) in enumerate(cand[:4]):
        put(f"heavy_{i}", build(x, sr, True, i), sr, f"QT {os.path.basename(p)} (low share {ls:.2f}) + thump + Kenney cloth")
    for i, (ls, p, x, sr) in enumerate(cand[4:8]):
        put(f"hit_{i}", build(x, sr, False, i), sr, f"QT {os.path.basename(p)} (low share {ls:.2f}) + thump + Kenney cloth")
    return [(os.path.basename(c[1]), round(c[0], 2)) for c in cand[:8]]

# ---- Katana cut (student, 2026-12-05: "sounds like hitting a person, but not like cutting a person with a katana") ----
# No CC0 recording of a blade cutting flesh (or of foley vegetables) was found on OpenGameArt (search round 9). Film foley
# makes a knife cutting skin by cutting into a vegetable, and wet flesh by crushing tomatoes [142]; so a cut is a sharp
# slice through something fibrous and wet. Built here on top of body_set's towel hit (wet flesh):
#   schwick - noise burst whose band sweeps 7 kHz -> 2.5 kHz in 60-90 ms (the blade edge passing through), leads the
#             slap by 12 ms
#   fibres  - sparse random clicks, 1.5-6 kHz, thinning out over 120-180 ms (fibres parting, as a cut vegetable)
#   edge    - a faint short high ring (two detuned sines near 6 kHz, 40 ms), so it reads as steel without a metal clash
# All frequencies, lengths and levels are (proposed), set without listening tests; the student judges by ear.
def _sweep_noise(r, sr, L, f_hi, f_lo, q=0.5, frame=256):
    n = int(L * sr); x = r.standard_normal(n + frame); hop = frame // 2; win = np.hanning(frame)
    f = np.fft.rfftfreq(frame, 1 / sr) + 1e-3; out = np.zeros(n + frame)
    for s in range(0, n, hop):
        c = f_hi * (f_lo / f_hi) ** min(s / n, 1.0)
        g = np.exp(-(np.log(f / c) / q) ** 2)
        out[s:s + frame] += np.fft.irfft(np.fft.rfft(x[s:s + frame] * win) * g, frame)
    return out[:n]

def _band(x, sr, lo, hi):
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / sr); X[(f < lo) | (f > hi)] = 0; return np.fft.irfft(X, len(x))

def cut_layer(sr, heavy, r):
    L = 0.09 if heavy else 0.06; t = np.arange(int(L * sr)) / sr
    schwick = _sweep_noise(r, sr, L, 7000, 2500) * np.minimum(t / 0.001, 1) * np.exp(-t / (0.035 if heavy else 0.025))
    Lf = 0.18 if heavy else 0.12; nf = int(Lf * sr); fib = np.zeros(nf)
    k = r.integers(0, nf, 60 if heavy else 40); k = k[r.random(len(k)) < np.exp(-k / (0.05 * sr))]   # denser at the start
    fib[k] = r.uniform(-1, 1, len(k)); fib = _band(fib, sr, 1500, 6000) * np.exp(-np.arange(nf) / (0.06 * sr))
    te = np.arange(int(0.08 * sr)) / sr; fe = r.uniform(5600, 6600)
    edge = (np.sin(2 * np.pi * fe * te) + 0.7 * np.sin(2 * np.pi * (fe + r.uniform(20, 40)) * te)) * np.exp(-te / 0.04)
    y = mix(peak(schwick, 0), peak(fib, 0), 0.008, sr, 0.55)
    return mix(y, peak(edge, 0), 0.004, sr, 0.10)

def katana_cut_set(root, out, put, kenney_dir, seed=7):
    """Same takes as body_set; each hit = cut layer, then the towel hit 12 ms later."""
    r = np.random.default_rng(seed); tmp = {}
    def keep(name, x, sr, src): tmp[name] = (x, sr, src)
    body_set(root, out, keep, kenney_dir)
    for name, (x, sr, src) in sorted(tmp.items()):
        heavy = name.startswith("heavy")
        y = mix(peak(cut_layer(sr, heavy, r), 0), peak(x, 0), 0.012, sr, 1.0)
        put(name, peak(y, -1.5 if heavy else -3), sr, src + " + synthetic cut layer (schwick, fibres, faint edge)")
