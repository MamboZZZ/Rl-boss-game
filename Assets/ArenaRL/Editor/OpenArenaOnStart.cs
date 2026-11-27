using UnityEditor;
using UnityEditor.SceneManagement;

namespace ArenaRL.EditorTools
{
    /// When the Editor starts on an unsaved, untouched "Untitled" scene, open the Arena scene instead.
    [InitializeOnLoad]
    static class OpenArenaOnStart
    {
        const string ScenePath = "Assets/ArenaRL/Scenes/Arena.unity";

        static OpenArenaOnStart()
        {
            if (SessionState.GetBool("ArenaRL.OpenedOnce", false)) return;
            EditorApplication.delayCall += () =>
            {
                SessionState.SetBool("ArenaRL.OpenedOnce", true);
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                var s = EditorSceneManager.GetActiveScene();
                if (string.IsNullOrEmpty(s.path) && !s.isDirty && AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                    EditorSceneManager.OpenScene(ScenePath);
            };
        }
    }
}
