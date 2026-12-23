using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ArenaRL
{
    public partial class AutoShot
    {
        // Record the actual sound selections at render time. Offline screenshot writes
        // can take longer than one frame, so the wall-clock mixer is metered separately.
        sealed class ReviewMix : IDisposable
        {
            readonly ArenaEffects effects;
            readonly StreamWriter events, levels;
            readonly List<(string name, float level, float pan, float pitch)> notes = new();
            readonly float[] left = new float[2048], right = new float[2048];
            float peak;
            int frame, count;

            public ReviewMix(string folder)
            {
                effects = UnityEngine.Object.FindAnyObjectByType<ArenaEffects>();
                events = new StreamWriter(Path.Combine(folder,"sounds.csv"));
                levels = new StreamWriter(Path.Combine(folder,"listener.csv"));
                events.WriteLine("frame,clip,volume,pan,pitch");
                levels.WriteLine("frame,leftPeak,rightPeak");
                effects.SoundPlayed += Observe;
            }

            void Observe(AudioSource voice) => notes.Add((voice.clip.name,voice.volume,voice.panStereo,voice.pitch));

            static float Peak(float[] scratch,int channel)
            {
                AudioListener.GetOutputData(scratch,channel);
                float high = 0;
                for (int j=0; j<scratch.Length; ++j) high = Mathf.Max(high,Mathf.Abs(scratch[j]));
                return high;
            }

            internal void Frame(bool save)
            {
                if (save)
                {
                    foreach (var e in notes)
                    {
                        events.WriteLine(FormattableString.Invariant($"{frame},{e.name},{e.level:F5},{e.pan:F5},{e.pitch:F5}"));
                        ++count;
                    }
                    float l = Peak(left,0);
                    float r = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? l : Peak(right,1);
                    levels.WriteLine(FormattableString.Invariant($"{frame},{l:F6},{r:F6}"));
                    peak = Mathf.Max(peak,Mathf.Max(l,r));
                    ++frame;
                }
                notes.Clear();
            }
            public void Dispose()
            {
                if (effects) effects.SoundPlayed -= Observe;
                events.Dispose();
                levels.Dispose();
                Debug.Log($"[FieldReel] {count} sounds in {frame} frames, listener peak {peak:F5}");
            }
        }
    }
}
