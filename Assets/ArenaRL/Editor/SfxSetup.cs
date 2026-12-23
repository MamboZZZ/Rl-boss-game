using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// Recorded sources and field edits are credited beside the clips. The opening
    /// glint stays silent. Wind noise begins with the actual forward swing.
    public static class SfxSetup
    {
        const string Kenney = "Assets/ArenaRL/Art/Audio";
        const string Rec = "Assets/ArenaRL/Art/Audio/Recorded";
        const string Field = "Assets/ArenaRL/Art/Audio/Field";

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

        public static void BuildFieldReview()
        {
            UseRecordedSounds();
            RoninImport.BuildRoninReview();
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.SfxSetup.UseRecordedSounds
        [MenuItem("ArenaRL/Sound/Use recorded sounds")]
        public static void UseRecordedSounds()
        {
            Import(Rec);
            Import(Field);
            var all = Effects(out var scene);
            foreach (var e in all)
            {
                e.hitClips = Clips(Field,"cut_"); e.heavyHitClips = Clips(Field,"cleave_");
                e.blockClips = Clips(Field,"parry_"); e.swingClips = Clips(Field,"draw_");
                e.stepClips = Clips(Rec, "step_"); e.koClips = Clips(Field,"fall_");
                e.breakClips = Clips(Field,"rupture_");
                e.kitClips = Clips(Field,"tackle_");
                e.gravelClips = Clips(Field,"gravel_");
                if (e.hitClips.Length != 4 || e.heavyHitClips.Length != 4 || e.blockClips.Length != 4 ||
                    e.breakClips.Length != 4 || e.kitClips.Length != 3 || e.gravelClips.Length != 3 ||
                    e.koClips.Length != 3 || e.swingClips.Length != 3)
                    throw new System.InvalidOperationException("Incomplete field sound set");
                e.dodgeClips = Clips(Kenney, "cloth");
                e.windupClips = new AudioClip[0]; e.windupVolume = 0f; e.windupPitch = 1f;
                var amb = Clips(Rec, "ambience_");
                e.ambientLoop = amb.Length > 0 ? amb[0] : null;
                EditorUtility.SetDirty(e);
                Debug.Log($"[ArenaRL] recorded sounds: hit {e.hitClips.Length} | heavy {e.heavyHitClips.Length} | block {e.blockClips.Length} | " +
                          $"swing {e.swingClips.Length} | step {e.stepClips.Length} | ko {e.koClips.Length} | dodge {e.dodgeClips.Length} | " +
                          $"break {e.breakClips.Length} | kit {e.kitClips.Length} | gravel {e.gravelClips.Length} | ambience {(e.ambientLoop != null ? e.ambientLoop.name : "none")}");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
