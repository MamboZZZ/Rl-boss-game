using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Synthesised sounds (D-033) from ArtSource/tools/sfx_synth.py on ArenaEffects, edited in Arena.unity in place (D-021
    /// rule). Dodge keeps the Kenney cloth clips [128]. UseKenneySounds puts back the scene builder's CC0 set [127], [128].
    /// Sound only: ArenaEffects is off in batch mode.
    public static class SfxSetup
    {
        const string Synth = "Assets/ArenaRL/Art/Audio/Synth";
        const string Kenney = "Assets/ArenaRL/Art/Audio";
        const string Rec = "Assets/ArenaRL/Art/Audio/Recorded";

        static AudioClip[] Clips(string dir, string prefix)
        {
            var list = new List<AudioClip>();
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip " + prefix, new[] { dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetDirectoryName(p).Replace('\\', '/') == dir && Path.GetFileName(p).StartsWith(prefix))
                    list.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(p));
            }
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list.ToArray();
        }

        static void Import(string dir = Synth)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { dir }))
            {
                var imp = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                bool amb = imp.assetPath.Contains("ambience");
                var s = imp.defaultSampleSettings;
                var want = amb ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;   // short clips: no decode cost
                if (s.loadType == want && imp.forceToMono) continue;
                s.loadType = want; s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = amb ? 0.6f : 0.8f;
                imp.defaultSampleSettings = s; imp.forceToMono = true; imp.loadInBackground = amb;
                imp.SaveAndReimport();
            }
        }

        static IEnumerable<ArenaEffects> Effects(out UnityEngine.SceneManagement.Scene scene)
        {
            scene = EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity")) scene = EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            return Object.FindObjectsByType<ArenaEffects>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.SfxSetup.UseSynthSounds
        [MenuItem("ArenaRL/Sound/Use synthesised sounds")]
        public static void UseSynthSounds()
        {
            Import();
            int n = 0;
            var all = Effects(out var scene);
            foreach (var e in all)
            {
                e.hitClips = Clips(Synth, "cut_"); e.heavyHitClips = Clips(Synth, "heavy_");
                e.blockClips = Clips(Synth, "clash_"); e.windupClips = Clips(Synth, "tink_");
                e.swingClips = Clips(Synth, "whoosh_"); e.stepClips = Clips(Synth, "dirt_"); e.koClips = Clips(Synth, "fall_");
                e.dodgeClips = Clips(Kenney, "cloth");
                e.windupPitch = 1f;                                   // the tink is already high (the Kenney clip was pitched up 1.7x)
                e.windupVolume = 0f;                                  // student, 2026-12-05: the tink sounds odd; no sound, the glint stays
                e.ambientLoop = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Synth}/forest_ambience.wav");
                EditorUtility.SetDirty(e); n++;
                Debug.Log($"[ArenaRL] synth sounds: hit {e.hitClips.Length}, heavy {e.heavyHitClips.Length}, block {e.blockClips.Length}, " +
                          $"tink {e.windupClips.Length}, swing {e.swingClips.Length}, step {e.stepClips.Length}, ko {e.koClips.Length}, " +
                          $"dodge {e.dodgeClips.Length}, ambience {(e.ambientLoop != null ? e.ambientLoop.length.ToString("0.0") + " s" : "none")}");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// Recorded CC0 clips (D-033 addendum; sources in Recorded/SOURCES.txt), chosen per event and copied into
        /// Art/Audio/Recorded with a prefix per event. An event with no recorded clip keeps the synthesised one.
        [MenuItem("ArenaRL/Sound/Use recorded sounds")]
        public static void UseRecordedSounds()
        {
            UseSynthSounds();                                         // fallback for any event without a recorded clip
            Import(Rec);
            var all = Effects(out var scene);
            foreach (var e in all)
            {
                AudioClip[] Pick(string prefix, AudioClip[] fallback) { var c = Clips(Rec, prefix); return c.Length > 0 ? c : fallback; }
                e.hitClips = Pick("hit_", e.hitClips); e.heavyHitClips = Pick("heavy_", e.heavyHitClips);
                e.blockClips = Pick("clash_", e.blockClips); e.swingClips = Pick("swing_", e.swingClips);
                e.stepClips = Pick("step_", e.stepClips); e.koClips = Pick("ko_", e.koClips); e.dodgeClips = Pick("dodge_", e.dodgeClips);
                var amb = Clips(Rec, "ambience_");
                if (amb.Length > 0) e.ambientLoop = amb[0];
                EditorUtility.SetDirty(e);
                Debug.Log($"[ArenaRL] recorded sounds: hit {string.Join(",", System.Array.ConvertAll(e.hitClips, c => c.name))} | " +
                          $"heavy {e.heavyHitClips.Length} | block {e.blockClips.Length} | swing {e.swingClips.Length} | step {e.stepClips.Length} | " +
                          $"ko {e.koClips.Length} | dodge {e.dodgeClips.Length} | ambience {(e.ambientLoop != null ? e.ambientLoop.name : "none")}");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        /// The scene builder's Kenney CC0 set (D-021), no ambience.
        [MenuItem("ArenaRL/Sound/Use Kenney sounds")]
        public static void UseKenneySounds()
        {
            var all = Effects(out var scene);
            foreach (var e in all)
            {
                e.hitClips = Clips(Kenney, "impactPlate_medium_"); e.heavyHitClips = Clips(Kenney, "impactPlate_heavy_");
                e.blockClips = Clips(Kenney, "impactMetal_medium_"); e.windupClips = Clips(Kenney, "impactMetal_medium_");
                e.swingClips = Clips(Kenney, "knifeSlice"); e.stepClips = Clips(Kenney, "footstep"); e.koClips = Clips(Kenney, "impactPunch_heavy_");
                e.dodgeClips = Clips(Kenney, "cloth"); e.windupPitch = 1.7f; e.ambientLoop = null;
                EditorUtility.SetDirty(e);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }
    }
}
