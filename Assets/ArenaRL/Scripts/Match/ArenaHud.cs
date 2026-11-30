using UnityEngine;

namespace ArenaRL
{
    /// Minimal on-screen info with OnGUI (no UI setup needed). Press H to hide.
    /// In player vs player the left bar sits over the left (blue) half and the right bar over the right (red) half.
    public class ArenaHud : MonoBehaviour
    {
        public MatchManager match;
        bool show = true;

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.H)) show = !show;
        }

        void OnGUI()
        {
            if (!show || match == null || match.fighterA == null || match.InMenu) return;
            var cfg = match.config;
            Bar(new Rect(20, 20, 300, 22), match.fighterA.Hp / cfg.maxHp, new Color(0.25f, 0.5f, 1f), $"Blue: {match.BrainNameA}  {match.fighterA.Hp:0}");
            Bar(new Rect(Screen.width - 320, 20, 300, 22), match.fighterB.Hp / cfg.maxHp, new Color(1f, 0.3f, 0.25f), $"Red: {match.BrainNameB}  {match.fighterB.Hp:0}");

            float secondsLeft = (match.MaxSteps - match.Step) * Time.fixedDeltaTime;
            string set = match.matchesToRun > 0 ? $"Match {Mathf.Min(match.MatchIndex + 1, match.matchesToRun)}/{match.matchesToRun}" : $"Match {match.MatchIndex + 1}";
            string speed = Time.timeScale > 1.01f ? $"   speed {Time.timeScale:0}x" : "";
            GUI.Label(new Rect(Screen.width / 2 - 110, 20, 260, 22), $"{set}   {match.WinsA} - {match.WinsB}   {secondsLeft:0}s{speed}");
            if (!match.Running && match.LastResult != "")
                GUI.Label(new Rect(Screen.width / 2 - 60, 50, 300, 30), match.LastResult);

            var mode = match.Setup != null ? match.Setup.mode : GameMode.PvAI;
            string controls = MainMenu.ControlsText(mode) + "   H hide";
            GUI.Label(new Rect(20, Screen.height - (mode == GameMode.PvP ? 62 : 44), Screen.width - 40, 60), controls);
        }

        static void Bar(Rect r, float frac, Color c, string label)
        {
            GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c; GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(frac), r.height), Texture2D.whiteTexture);
            GUI.color = Color.white; GUI.Label(new Rect(r.x + 6, r.y + 2, r.width, r.height), label);
        }
    }
}
