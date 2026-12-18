using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Sounds on ArenaEffects, edited in Arena.unity in place (D-021 rule). Recorded CC0 clips (D-033 addendum, sources in
    /// Art/Audio/Recorded/SOURCES.txt) for every event; the dodge uses the Kenney cloth clips [128] (Art/Audio/LICENSE.txt).
    /// The wind-up has no sound, only the glint (student, 2026-12-05). The synthesised and other Kenney sets were removed on
    /// 2026-12-18 (git history). Sound only: ArenaEffects is off in batch mode.
    public static class SfxSetup
    {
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

        static void Import(string dir)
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

        /// Batch: -executeMethod ArenaRL.EditorTools.SfxSetup.UseRecordedSounds
        [MenuItem("ArenaRL/Sound/Use recorded sounds")]
        public static void UseRecordedSounds()
        {
            Import(Rec);
            var all = Effects(out var scene);
            foreach (var e in all)
            {
                e.hitClips = Clips(Rec, "hit_"); e.heavyHitClips = Clips(Rec, "heavy_");
                e.blockClips = Clips(Rec, "clash_"); e.swingClips = Clips(Rec, "swing_");
                e.stepClips = Clips(Rec, "step_"); e.koClips = Clips(Rec, "ko_");
                e.dodgeClips = Clips(Kenney, "cloth");
                e.windupClips = new AudioClip[0]; e.windupVolume = 0f; e.windupPitch = 1f;
                var amb = Clips(Rec, "ambience_");
                e.ambientLoop = amb.Length > 0 ? amb[0] : null;
                EditorUtility.SetDirty(e);
                Debug.Log($"[ArenaRL] recorded sounds: hit {e.hitClips.Length} | heavy {e.heavyHitClips.Length} | block {e.blockClips.Length} | " +
                          $"swing {e.swingClips.Length} | step {e.stepClips.Length} | ko {e.koClips.Length} | dodge {e.dodgeClips.Length} | " +
                          $"ambience {(e.ambientLoop != null ? e.ambientLoop.name : "none")}");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
