using UnityEngine;

namespace ArenaRL
{
    /// Minimal on-screen info with OnGUI (no UI setup needed). Press H to hide.
    public class ArenaHud : MonoBehaviour
    {
        public MatchManager match;
        bool show = true;

        void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame) show = !show;
#else
            if (Input.GetKeyDown(KeyCode.H)) show = !show;
#endif
        }

        void OnGUI()
        {
            if (!show || match == null || match.fighterA == null) return;
            var cfg = match.config;
            Bar(new Rect(20, 20, 300, 22), match.fighterA.Hp / cfg.maxHp, new Color(0.25f, 0.5f, 1f), $"A: {match.BrainNameA}  {match.fighterA.Hp:0}");
            Bar(new Rect(Screen.width - 320, 20, 300, 22), match.fighterB.Hp / cfg.maxHp, new Color(1f, 0.3f, 0.25f), $"B: {match.BrainNameB}  {match.fighterB.Hp:0}");
            float secondsLeft = (match.MaxSteps - match.Step) * Time.fixedDeltaTime;
            GUI.Label(new Rect(Screen.width / 2 - 60, 20, 200, 22), $"Match {match.MatchIndex + 1}   {secondsLeft:0}s");
            if (!match.Running && match.LastResult != "")
                GUI.Label(new Rect(Screen.width / 2 - 60, 50, 300, 30), match.LastResult);
            GUI.Label(new Rect(20, Screen.height - 30, 900, 22),
                "W/S move  A/D strafe  Q/E turn  J attack  K block (hold)  Space dodge  H hide");
        }

        static void Bar(Rect r, float frac, Color c, string label)
        {
            GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c; GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(frac), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(new Rect(r.x + 6, r.y + 2, r.width, r.height), label);
        }
    }
}
