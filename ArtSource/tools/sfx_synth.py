# Sound effects synthesised in code (student asked for better sound, 2026-12-05; view/audio only, never read by the game).
# Run inside Blender (bundled numpy):  runpy.run_path(".../sfx_synth.py")["make_all"](out_dir)
# Why: the Kenney CC0 set [127], [128] has plate-armour impacts and stone footsteps; the samurai wear cloth and now fight on
# earth in a forest (D-031), and there was no katana ring and no ambience. Each event has 4 variants (random parameters) so
# repeats do not tire the ear, as before ([119]). 44.1 kHz mono 16-bit WAV.
#   clash_  katana on katana (block): a few inharmonic partials with fast-decaying highs + a short click
#   tink_   wind-up onset: a small, short, high version of the clash
#   cut_    light hit: a bright noise "slice" + a low body thump
#   heavy_  heavy hit: longer, lower slice + deeper thump
#   whoosh_ blade swing: noise through a band-pass that sweeps up and down
#   dirt_   footstep on earth: short low-passed crunch with grit
#   fall_   KO body fall: low thud + dirt
#   forest_ambience: 40 s loop of wind (slowly moving low noise) with sparse bird calls; ends cross-faded into its start
# Every frequency, length and level is (proposed), set by ear; no published source.
import math, wave
import numpy as np

SR = 44100
rng = np.random.default_rng(5)

def t_axis(sec): return np.arange(int(sec * SR)) / SR

def env_ad(n, attack, decay_tau):
    t = np.arange(n) / SR
    return np.minimum(t / max(attack, 1e-4), 1.0) * np.exp(-np.maximum(t - attack, 0) / decay_tau)

def bandpass(x, lo, hi, soft=0.15):
    """Static band-pass in the frequency domain with soft (log-frequency) edges."""
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR) + 1e-3
    lf = np.log(f)
    g = 1 / (1 + np.exp(-(lf - math.log(lo)) / soft)) * 1 / (1 + np.exp((lf - math.log(hi)) / soft))
    return np.fft.irfft(X * g, len(x))

def lowpass(x, hi, soft=0.2): return bandpass(x, 5.0, hi, soft)

def sweep_bandpass(x, centre, q=0.5, frame=1024):
    """Band-pass whose centre frequency follows centre[i] (Hz per sample): overlap-add of Hann-windowed frames."""
    hop = frame // 2; win = np.hanning(frame); out = np.zeros(len(x) + frame); f = np.fft.rfftfreq(frame, 1 / SR) + 1e-3
    for s in range(0, len(x), hop):
        seg = np.zeros(frame); chunk = x[s:s + frame]; seg[:len(chunk)] = chunk
        c = centre[min(s + hop, len(centre) - 1)]
        g = np.exp(-(np.log(f / c) / q) ** 2)
        out[s:s + frame] += np.fft.irfft(np.fft.rfft(seg * win) * g, frame)
    return out[:len(x)]

def norm(x, peak=0.9):
    m = np.max(np.abs(x)); return x * (peak / m) if m > 0 else x

def fade(x, a=0.002, b=0.02):
    n = len(x); ia, ib = int(a * SR), int(b * SR)
    if ia: x[:ia] *= np.linspace(0, 1, ia)
    if ib: x[-ib:] *= np.linspace(1, 0, ib)
    return x

def clash(f0, length=1.2, bright=1.0):
    t = t_axis(length); x = np.zeros_like(t)
    ratios = [1.0, 2.76, 5.40, 8.93, 1.51 * rng.uniform(0.97, 1.03)]
    for i, r in enumerate(ratios):
        f = f0 * r * rng.uniform(0.995, 1.005)
        if f > 16000: continue
        tau = length * 0.45 / (1 + 1.6 * i)                          # higher partials die out faster
        beat = 1 + 0.15 * np.sin(2 * math.pi * rng.uniform(2, 6) * t)  # slight shimmer
        x += (0.9 ** i) * bright ** i * np.sin(2 * math.pi * f * t + rng.uniform(0, 6)) * np.exp(-t / tau) * beat
    click = bandpass(rng.standard_normal(len(t)), 2500, 12000) * env_ad(len(t), 0.0005, 0.006)
    return fade(norm(x + 1.2 * click))

def cut(heavy=False):
    L = 0.45 if heavy else 0.3; n = int(L * SR)
    slice_ = bandpass(rng.standard_normal(n), 1800 if heavy else 2500, 7000 if heavy else 9000) * env_ad(n, 0.004, 0.05 if heavy else 0.035)
    t = t_axis(L); f0 = rng.uniform(55, 70) if heavy else rng.uniform(85, 110)
    thump = np.sin(2 * math.pi * (f0 * t + 30 * np.exp(-t / 0.02) * 0.02)) * env_ad(n, 0.002, 0.11 if heavy else 0.07)
    body = lowpass(rng.standard_normal(n), 900) * env_ad(n, 0.002, 0.04)
    x = 0.8 * slice_ + (1.3 if heavy else 0.9) * thump + 0.6 * body
    if heavy: x = np.tanh(2.2 * x / np.max(np.abs(x)))               # a little grit
    return fade(norm(x))

def whoosh():
    L = rng.uniform(0.28, 0.36); n = int(L * SR); u = np.linspace(0, 1, n)
    centre = 500 + 1500 * np.sin(math.pi * u) ** 1.5 * rng.uniform(0.85, 1.15)
    x = sweep_bandpass(rng.standard_normal(n), centre, q=0.45)
    x *= np.sin(math.pi * u) ** 2
    return fade(norm(x, 0.8))

def dirt():
    L = 0.12; n = int(L * SR)
    crunch = lowpass(rng.standard_normal(n), rng.uniform(1200, 1800)) * env_ad(n, 0.003, 0.025)
    grit = np.zeros(n); idx = rng.integers(0, int(0.05 * SR), 14); grit[idx] = rng.uniform(-1, 1, 14)
    grit = bandpass(grit, 2000, 8000) * env_ad(n, 0.001, 0.03)
    thud = np.sin(2 * math.pi * rng.uniform(70, 95) * t_axis(L)) * env_ad(n, 0.002, 0.02)
    return fade(norm(crunch + 0.5 * grit + 0.5 * thud, 0.7))

def fall():
    L = 0.9; n = int(L * SR); t = t_axis(L)
    thud = np.sin(2 * math.pi * (45 * t + 0.6 * (1 - np.exp(-t / 0.03)))) * env_ad(n, 0.003, 0.18)
    dirt_ = lowpass(rng.standard_normal(n), 1500) * env_ad(n, 0.005, 0.12)
    second = np.zeros(n); k = int(0.16 * SR); second[k:] = (thud[:n - k] * 0.5 + dirt_[:n - k] * 0.4)
    return fade(norm(thud + 0.7 * dirt_ + second))

def bird_call(start, x):
    """3-6 short rising/falling chirps around 2.5-5 kHz."""
    f = rng.uniform(2600, 4800); pos = start
    for _ in range(rng.integers(3, 7)):
        L = rng.uniform(0.05, 0.11); n = int(L * SR); u = np.linspace(0, 1, n)
        fr = f * (1 + rng.choice([-1, 1]) * 0.25 * u + 0.05 * np.sin(2 * math.pi * 30 * u * L))
        ph = 2 * math.pi * np.cumsum(fr) / SR
        c = np.sin(ph) * np.sin(math.pi * u) ** 2
        if pos + n < len(x): x[pos:pos + n] += c * rng.uniform(0.04, 0.08)
        pos += n + int(rng.uniform(0.04, 0.12) * SR)

def forest(L=40.0, xf=3.0):
    n = int((L + xf) * SR); t = np.arange(n) / SR
    wind = lowpass(rng.standard_normal(n), 500, 0.35)
    gust = 0.55 + 0.45 * np.sin(2 * math.pi * t / 11.0) * np.sin(2 * math.pi * t / 4.3 + 1.0)
    leaves = bandpass(rng.standard_normal(n), 2500, 7000) * np.clip(gust - 0.6, 0, None) * 0.5   # leaves rustle in gusts
    x = norm(wind * gust, 0.25) + leaves * 0.05
    for s in np.sort(rng.uniform(1.0, L - 1.0, 9)): bird_call(int(s * SR), x)
    # seamless loop: the last xf seconds are cross-faded into the first xf seconds
    k = int(xf * SR); ramp = np.linspace(0, 1, k)
    head = x[:k] * ramp + x[-k:] * (1 - ramp)
    y = np.concatenate([head, x[k:n - k]])
    return norm(y, 0.5)

def write(path, x):
    pcm = (np.clip(x, -1, 1) * 32767).astype('<i2')
    with wave.open(path, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())

def make_all(out_dir):
    made = []
    for i in range(4):
        jobs = {f"clash_{i}": lambda: clash(rng.uniform(1900, 2600)),
                f"tink_{i}": lambda: clash(rng.uniform(3200, 3900), 0.35, 0.8),
                f"cut_{i}": lambda: cut(False), f"heavy_{i}": lambda: cut(True),
                f"whoosh_{i}": whoosh, f"dirt_{i}": dirt, f"fall_{i}": fall}
        for name, fn in jobs.items():
            write(f"{out_dir}/{name}.wav", fn()); made.append(name)
    write(f"{out_dir}/forest_ambience.wav", forest()); made.append("forest_ambience")
    return made
