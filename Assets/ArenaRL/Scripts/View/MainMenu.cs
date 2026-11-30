using UnityEngine;

namespace ArenaRL
{
    /// Main menu, pause menu (Esc), end-of-set panel and AI vs AI speed (- / =). Drawn with OnGUI, so no UI setup is needed.
    public class MainMenu : MonoBehaviour
    {
        public MatchManager match;

        readonly GameSetup setup = new GameSetup();
        static readonly int[] MatchChoices = { 1, 3, 5, 0 };
        static readonly float[] Speeds = { 1f, 2f, 4f };
        int speedIndex;
        bool paused;

        public bool Paused => paused;
        public float Speed => Speeds[speedIndex];

        void Update()
        {
            if (match == null || !match.useMenu || match.InMenu) return;   // headless runs keep their -timeScale
            if (Input.GetKeyDown(KeyCode.Escape)) SetPaused(!paused);
            if (match.Setup != null && match.Setup.mode == GameMode.AIvAI && !paused)
            {
                if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) speedIndex = Mathf.Max(0, speedIndex - 1);
                if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) speedIndex = Mathf.Min(Speeds.Length - 1, speedIndex + 1);
            }
            ApplyTimeScale();
        }

        void SetPaused(bool p) { paused = p; ApplyTimeScale(); }

        void ApplyTimeScale()
        {
            bool aiOnly = match.Setup != null && match.Setup.mode == GameMode.AIvAI;
            Time.timeScale = paused ? 0f : aiOnly ? Speeds[speedIndex] : 1f;
        }

        void OnGUI()
        {
            if (match == null || !match.useMenu) return;
            float s = Screen.height / 720f;                       // scale the layout with the window
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;

            if (match.InMenu) DrawMain(w, h);
            else if (paused) DrawPause(w, h);
            else if (match.SetOver) DrawSetOver(w, h);
        }

        void DrawMain(float w, float h)
        {
            GUILayout.BeginArea(new Rect(w / 2 - 260, h / 2 - 280, 520, 560), GUI.skin.box);
            GUILayout.Label("<size=24><b>ArenaRL 1v1</b></size>", Rich());
            GUILayout.Space(6);

            Section("Mode");
            setup.mode = (GameMode)GUILayout.Toolbar((int)setup.mode, new[] { "Player vs Player", "Player vs AI", "AI vs AI" });

            if (setup.mode == GameMode.PvAI)
            {
                Section("You play");
                setup.playerSide = GUILayout.Toolbar(setup.playerSide, new[] { "Blue (A)", "Red (B)" });
                Section("Opponent AI");
                setup.aiA = AiPicker(setup.aiA);
            }
            else if (setup.mode == GameMode.AIvAI)
            {
                Section("Blue (A)");
                setup.aiA = AiPicker(setup.aiA);
                Section("Red (B)");
                setup.aiB = AiPicker(setup.aiB);
            }

            if (setup.mode != GameMode.AIvAI)
            {
                Section("Camera");
                setup.view = (CameraView)GUILayout.Toolbar((int)setup.view, new[] { "Third-person", "First-person" });
            }

            Section("Matches");
            int mi = System.Array.IndexOf(MatchChoices, setup.matches);
            mi = GUILayout.Toolbar(mi < 0 ? 1 : mi, new[] { "1", "3", "5", "Endless" });
            setup.matches = MatchChoices[mi];
            setup.writeLogs = GUILayout.Toggle(setup.writeLogs, " Write match logs (MatchLogs/)");

            GUILayout.Space(8);
            GUILayout.Label(ControlsText(setup.mode), Small());
            GUILayout.FlexibleSpace();
            bool ok = setup.mode == GameMode.PvP || (Brains.Available(setup.aiA) && (setup.mode != GameMode.AIvAI || Brains.Available(setup.aiB)));
            GUI.enabled = ok;
            if (GUILayout.Button("Start", GUILayout.Height(40))) { speedIndex = 0; paused = false; match.BeginSet(setup); }
            GUI.enabled = true;
#if !UNITY_EDITOR
            if (GUILayout.Button("Quit")) Application.Quit();
#endif
            GUILayout.EndArea();
        }

        BrainType AiPicker(BrainType current)
        {
            GUILayout.BeginHorizontal();
            foreach (var t in Brains.AiList)
            {
                bool avail = Brains.Available(t);
                GUI.enabled = avail;
                string label = avail ? Brains.Label(t) : Brains.Label(t) + "\n(not trained)";
                if (GUILayout.Toggle(current == t, label, "Button", GUILayout.Height(avail ? 26 : 36)) && avail) current = t;
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            return current;
        }

        void DrawPause(float w, float h)
        {
            GUILayout.BeginArea(new Rect(w / 2 - 140, h / 2 - 110, 280, 220), GUI.skin.box);
            GUILayout.Label("<size=20><b>Paused</b></size>", Rich());
            if (GUILayout.Button("Resume", GUILayout.Height(32))) SetPaused(false);
            if (GUILayout.Button("Restart set", GUILayout.Height(32))) { SetPaused(false); match.RestartSet(); }
            if (GUILayout.Button("Main menu", GUILayout.Height(32))) { SetPaused(false); match.ShowMenu(); }
            GUILayout.EndArea();
        }

        void DrawSetOver(float w, float h)
        {
            GUILayout.BeginArea(new Rect(w / 2 - 160, h / 2 - 100, 320, 200), GUI.skin.box);
            GUILayout.Label("<size=20><b>Set over</b></size>", Rich());
            GUILayout.Label($"Blue ({match.BrainNameA}) {match.WinsA}  –  {match.WinsB} Red ({match.BrainNameB})   draws {match.Draws}");
            if (GUILayout.Button("Play again", GUILayout.Height(32))) match.RestartSet();
            if (GUILayout.Button("Main menu", GUILayout.Height(32))) match.ShowMenu();
            GUILayout.EndArea();
        }

        public static string ControlsText(GameMode m)
        {
            switch (m)
            {
                case GameMode.PvP:
                    return "P1: " + KeyMap.P1.Describe() + "\nP2: " + KeyMap.P2.Describe() + "\nEsc pause";
                case GameMode.PvAI:
                    return KeyMap.Solo.Describe() + "\nTab lock-on/free   C third/first person   right mouse orbit   wheel zoom   Esc pause";
                default:
                    return "0 overview   1 / 2 follow blue / red   C third/first person   right mouse orbit   wheel zoom   - / = speed   Esc pause";
            }
        }

        static void Section(string title) { GUILayout.Space(4); GUILayout.Label("<b>" + title + "</b>", Rich()); }
        static GUIStyle Rich() => new GUIStyle(GUI.skin.label) { richText = true };
        static GUIStyle Small() => new GUIStyle(GUI.skin.label) { wordWrap = true, fontSize = 11 };
    }
}
