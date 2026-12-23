using System.Collections.Generic;
using UnityEngine;

namespace ArenaRL
{
    public partial class ArenaEffects
    {
        [Header("Armour and ground detail")]
        public AudioClip[] breakClips, kitClips, gravelClips;
        readonly System.Random soundPick = new System.Random(731);
        readonly Dictionary<AudioClip[],int> lastTake = new Dictionary<AudioClip[],int>(12);
        readonly bool[] bladeReleased = new bool[2];
        readonly bool[] landed = new bool[2];
        readonly bool[] cutLoam = new bool[2];
        readonly float[] nextClink = new float[2];
        internal event System.Action<AudioSource> SoundPlayed;

        void SoundAt(AudioClip[] clips, Vector3 position, float level, float pitch = 1)
        {
            if (clips == null || clips.Length == 0 || voices == null || level <= 0 || MatchManager.Seeking) return;
            int take = soundPick.Next(clips.Length);
            if (clips.Length > 1 && lastTake.TryGetValue(clips,out var last) && take == last)
                take = (take + 1 + soundPick.Next(clips.Length-1)) % clips.Length;
            lastTake[clips] = take;
            var clip = clips[take];
            if (!clip) return;
            var dir = rig ? rig.transform.InverseTransformPoint(position) : Vector3.zero;
            float distance = dir.magnitude;
            float side = Mathf.Clamp(dir.x/Mathf.Max(1.35f,distance)*1.47f,-.67f,.67f);
            float near = 1-.32f*Mathf.InverseLerp(3,15,distance);
            var voice = voices[nextVoice];
            nextVoice = (nextVoice+1)%voices.Length;
            // Separate voices keep a fresh swing from transposing a ringing guard.
            voice.clip = clip;
            voice.panStereo = side;
            voice.pitch = pitch*Mathf.Lerp(.956f,1.044f,(float)soundPick.NextDouble());
            voice.volume = Mathf.Clamp01(level*near*volume);
            voice.Play();
            SoundPlayed?.Invoke(voice);
        }

        AudioSource ambience;
        float hush;

        // The forest steps back for a moment under a hard contact, so the blow does not have to be louder to be heard.
        void Hush(float dt)
        {
            hush = Mathf.MoveTowards(hush,0,dt*2.3f);
            if (ambience) ambience.volume = ambientVolume*volume*(1-.62f*Mathf.SmoothStep(0,1,hush));
        }

        void ContactSound(Vector3 at, Impact hit)
        {
            hush = Mathf.Max(hush,hit.heavy || hit.broken ? 1 : hit.step==3 ? .8f : .52f);
            // A close catch near the tsuba is darker than a glancing
            // ring on the outer blade. Still play only one contact transient.
            float ring=Mathf.Lerp(.91f,1.10f,Mathf.InverseLerp(.075f,.54f,hit.guardPoint));
            if (hit.broken && breakClips != null && breakClips.Length>0)
                SoundAt(breakClips,at,1.03f,Mathf.Lerp(1,ring,.56f));
            else if (hit.blocked) SoundAt(blockClips,at,hit.step==3 ? .99f : .93f,ring*(hit.step==3 ? .93f : 1));
            else if (hit.heavy) SoundAt(heavyHitClips,at,1f);
            else
            {
                // Give the finisher extra low-end while retaining the light hit cue.
                float pitch=hit.step==3 ? .804f : hit.step==2 ? .94f : hit.step==1 ? 1.056f : 1;
                SoundAt(hitClips,at,hit.step==3 ? 1.04f : .89f,pitch);
            }
        }

        void Gear(Fighter fighter, float strength)
        {
            int i = fighter == match.fighterA ? 0 : 1;
            if (Time.time < nextClink[i]) return;
            nextClink[i] = Time.time+.18f;
            SoundAt(kitClips,fighter.RenderPosition,strength,.96f);
        }

        void BladeAndLanding(Fighter f, FighterView view, CombatState last, int i)
        {
            // Start the rush of air with the forward sweep, before the impact transient.
            // There is still no audio cue on entering the wind-up.
            if (f.State != CombatState.Windup && f.State != CombatState.Active) bladeReleased[i] = false;
            bool sweep = f.State == CombatState.Windup && f.RenderProgress > (f.AttackIsHeavy ? .62f : f.ComboStep==0 ? .54f : f.ComboStep==3 ? .59f : .44f);
            if (!bladeReleased[i] && (sweep || f.State == CombatState.Active && last == CombatState.Windup))
            {
                bladeReleased[i] = true;
                Vector3 source = view && view.SwordBase ? view.SwordBase.position : f.RenderPosition;
                float pitch=f.AttackIsHeavy ? .74f : f.ComboStep==3 ? .85f : f.ComboStep==1 ? 1.09f : f.ComboStep==2 ? .92f : 1;
                SoundAt(swingClips,source,f.AttackIsHeavy ? .83f : f.ComboStep==3 ? .73f : .61f,pitch);
            }
            // The trailing edge of a high cut can skim the soil after contact.
            // A rebound never gets low enough, and a single sweep stirs it once.
            if (f.State==CombatState.Windup || !f.IsAttacking) cutLoam[i]=false;
            if (fieldEffects && !cutLoam[i] && !f.IsDead && view && view.SwordTip &&
                (f.State==CombatState.Active || f.State==CombatState.Recovery) &&
                (f.AttackIsHeavy || f.ComboStep==3) && view.SwordTip.position.y<.144f)
            {
                cutLoam[i]=true;
                var drift = f.RenderRotation*new Vector3(f.AttackIsHeavy ? -.65f : .65f,0,-.7f);
                Scuff(view.SwordTip.position,drift,.54f);
                SoundAt(gravelClips,view.SwordTip.position,.23f,1.19f);
            }
            if (!f.IsDead) { landed[i] = false; return; }
            if (landed[i]) return;
            Vector3 seat = view ? view.HipPosition : f.RenderPosition;
            if (view && view.ActorSkin && seat.y > .36f && view.FallAge < 1.15f) return;
            landed[i] = true;
            Vector3 ground = new Vector3(seat.x,.026f,seat.z);
            SoundAt(koClips,ground,.84f);
            if (fieldEffects) Scuff(ground,Vector3.zero,1.24f);
            else Burst(dust,ground,Vector3.up,18,DustColor);
            if (rig) rig.AddShake(.18f,Vector3.down);
        }

        void ResetSound()
        {
            for (int i=0;i<2;i++)
            {
                bladeReleased[i] = landed[i] = cutLoam[i] = false;
                nextClink[i] = 0;
            }
            if (voices != null) foreach (var source in voices) if (source) source.Stop();
        }
    }
}
