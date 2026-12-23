"""Rebuild the game's frame-locked review soundtrack from AutoShot's actual cues.

Pass --frames <fieldReel folder> --audio <Art/Audio> --out <mix.wav>.
Requires Python 3, NumPy and FFmpeg. The listener meter is a separate record of
live playback. Capture can run much slower than real time, so no desktop audio
is used in the movie.
"""
import csv
from argparse import ArgumentParser
from functools import lru_cache
from pathlib import Path
import subprocess
import wave

import numpy as np

parser = ArgumentParser(description=__doc__)
parser.add_argument('--frames', type=Path, required=True)
parser.add_argument('--audio', type=Path, required=True)
parser.add_argument('--out', type=Path, required=True)
parser.add_argument('--ffmpeg', default='ffmpeg')
parser.add_argument('--ambient-gain', type=float, default=.28)
opt = parser.parse_args()
RATE = 48000
TICK = RATE // 60


def rows(name):
    with (opt.frames / (name + '.csv')).open(encoding='utf-8-sig', newline='') as f:
        return list(csv.DictReader(f))


clips = {}
for path in opt.audio.rglob('*'):
    if path.suffix.lower() in ('.wav', '.ogg', '.aif', '.aiff', '.mp3'):
        if path.stem in clips:
            raise ValueError('Duplicate sound name ' + path.stem)
        clips[path.stem] = path


@lru_cache(maxsize=64)
def source(name, channels=1):
    cmd = [opt.ffmpeg, '-nostdin', '-v', 'error', '-i', str(clips[name]),
           '-ac', str(channels), '-ar', str(RATE), '-f', 'f32le', 'pipe:1']
    return np.frombuffer(subprocess.check_output(cmd), dtype='<f4').reshape((-1, channels))


frames = rows('frames')
events = rows('sounds')
if not events or len(frames) != len(list(opt.frames.glob('*.jpg'))):
    raise ValueError('Incomplete capture folder')
end = len(frames) * TICK
stops = {}
for i, frame in reversed(list(enumerate(frames))):
    if int(frame['frame']) != i:
        raise ValueError('Frame sequence broken at ' + str(i))
    stops.setdefault(frame['scene'], (i + 1) * TICK)
bed = source('ambience_forest') * np.sqrt(.5)
mix = np.zeros((end, 2), dtype=np.float64)
for p in range(0, end, len(bed)):
    mix[p:p+len(bed)] = bed[:end-p] * opt.ambient_gain
for event in events:
    frame = int(event['frame'])
    first = frame * TICK
    stop = stops[frames[frame]['scene']]
    mono = source(event['clip'])[:, 0]
    played = np.arange(0, len(mono)-1, float(event['pitch']))[:stop-first]
    y = np.interp(played, np.arange(len(mono)), mono) * float(event['volume'])
    pan = (float(event['pan'])+1) * np.pi / 4
    if first + len(y) == stop:
        fade = min(len(y), round(.025 * RATE))
        y[-fade:] *= np.linspace(1, 0, fade)
    mix[first:first+len(y)] += y[:, None] * np.array([np.cos(pan), np.sin(pan)])
fade = round(RATE * .09)
mix[:fade] *= np.linspace(0, 1, fade)[:, None]
mix[-fade:] *= np.linspace(1, 0, fade)[:, None]
peak = abs(mix).max()
if not np.isfinite(peak) or peak <= 1.e-4:
    raise ValueError('No usable samples')
gain = min(1.45, .87/peak)
mix *= gain
with wave.open(str(opt.out), 'wb') as f:
    f.setparams((2, 2, RATE, end, 'NONE', 'not compressed'))
    f.writeframes(np.rint(mix*32767).astype('<i2').tobytes())
print(f'{len(events)} game cues in {end/RATE:.2f}s. Gain {gain:.3f}, '
      f'peak {20*np.log10(abs(mix).max()):.1f} dBFS, '
      f'RMS {10*np.log10((mix**2).mean()):.1f} dBFS')
