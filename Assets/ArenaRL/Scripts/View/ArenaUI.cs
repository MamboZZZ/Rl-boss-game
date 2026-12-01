using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ArenaRL
{
    /// Menu, HUD, pause and end-of-set screens in UI Toolkit (D-017), styled by Assets/ArenaRL/UI/Arena.uss.
    /// Also owns the flow keys: Esc pause, - / = speed (AI vs AI), H hide HUD, F1 show controls.
    [RequireComponent(typeof(UIDocument))]
    public class ArenaUI : MonoBehaviour
    {
        public MatchManager match;
        public StyleSheet styleSheet;

        readonly GameSetup setup = new GameSetup();
        static readonly int[] MatchChoices = { 1, 3, 5, 0 };
        static readonly float[] Speeds = { 1f, 2f, 4f };
        int speedIndex;
        bool paused, hudHidden;
        float hintUntil, bannerUntil, trailA = 1f, trailB = 1f;
        bool wasRunning;

        VisualElement root, menuLayer, menuCard, pauseLayer, overLayer, overCard, hud, divider;
        Label nameA, nameB, brainA, brainB, hpTextA, hpTextB, timer, setLine, score, speedLabel, banner, hint;
        VisualElement fillA, fillB, trailElA, trailElB;

        public bool Paused => paused;

        void Start()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            if (styleSheet != null) root.styleSheets.Add(styleSheet);
            root.pickingMode = PickingMode.Ignore;
            BuildHud();
            menuLayer = Layer("layer menu-overlay");
            pauseLayer = Layer("layer overlay");
            overLayer = Layer("layer overlay");
            BuildMenu();
            BuildPause();
            overCard = new VisualElement(); overCard.AddToClassList("card"); overCard.AddToClassList("small");
            overLayer.Add(overCard);
            if (match != null) match.SetStarted += _ => { hintUntil = Time.unscaledTime + 8f; };
        }

        // ---------- flow ----------

        void Update()
        {
            if (match == null || root == null) return;
            if (!match.useMenu) { root.style.display = DisplayStyle.None; return; }   // headless / quick tests: no UI

            if (!match.InMenu)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) SetPaused(!paused);
                if (Input.GetKeyDown(KeyCode.H)) hudHidden = !hudHidden;
                if (Input.GetKeyDown(KeyCode.F1)) hintUntil = Time.unscaledTime > hintUntil ? Time.unscaledTime + 8f : 0f;
                if (IsAiOnly && !paused)
                {
                    if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) speedIndex = Mathf.Max(0, speedIndex - 1);
                    if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) speedIndex = Mathf.Min(Speeds.Length - 1, speedIndex + 1);
                }
                Time.timeScale = paused ? 0f : IsAiOnly ? Speeds[speedIndex] : 1f;
            }

            Show(menuLayer, match.InMenu);
            Show(pauseLayer, !match.InMenu && paused);
            bool over = !match.InMenu && !paused && match.SetOver;
            if (over && overLayer.style.display == DisplayStyle.None) BuildSetOver();
            Show(overLayer, over);
            Show(hud, !match.InMenu && !hudHidden);
            if (!match.InMenu) UpdateHud();
        }

        bool IsAiOnly => match.Setup != null && match.Setup.mode == GameMode.AIvAI;

        void SetPaused(bool p)
        {
            paused = p;
            Time.timeScale = p ? 0f : IsAiOnly ? Speeds[speedIndex] : 1f;
            BlurFocus();
        }

        void StartSet()
        {
            speedIndex = 0; paused = false;
            BlurFocus();                       // so Space / Tab in the fight do not press a hidden button
            match.BeginSet(setup);
        }

        void BlurFocus() => root?.focusController?.focusedElement?.Blur();

        // ---------- menu ----------

        void BuildMenu()
        {
            menuLayer.Clear();
            menuCard = new VisualElement(); menuCard.AddToClassList("card");
            menuLayer.Add(menuCard);
            menuCard.Add(Text("ARENA", "title"));
            menuCard.Add(Text("1v1 boss AI testbed: self-play RL vs hand-authored bots", "subtitle"));

            menuCard.Add(Text("MODE", "section"));
            menuCard.Add(Segmented(new[] { "Player vs Player", "Player vs AI", "AI vs AI" }, (int)setup.mode,
                i => { setup.mode = (GameMode)i; BuildMenu(); }));

            if (setup.mode == GameMode.PvAI)
            {
                menuCard.Add(Text("YOU PLAY", "section"));
                menuCard.Add(Segmented(new[] { "Blue", "Red" }, setup.playerSide, i => { setup.playerSide = i; BuildMenu(); }, null, new[] { "blue", "red" }));
                menuCard.Add(Text("OPPONENT", "section"));
                menuCard.Add(AiPicker(setup.aiA, t => { setup.aiA = t; BuildMenu(); }));
            }
            else if (setup.mode == GameMode.AIvAI)
            {
                menuCard.Add(Text("BLUE", "section"));
                menuCard.Add(AiPicker(setup.aiA, t => { setup.aiA = t; BuildMenu(); }));
                menuCard.Add(Text("RED", "section"));
                menuCard.Add(AiPicker(setup.aiB, t => { setup.aiB = t; BuildMenu(); }));
            }

            if (setup.mode != GameMode.AIvAI)
            {
                menuCard.Add(Text("CAMERA", "section"));
                menuCard.Add(Segmented(new[] { "Third-person", "First-person" }, (int)setup.view, i => { setup.view = (CameraView)i; BuildMenu(); }));
            }

            menuCard.Add(Text("BEST OF", "section"));
            int mi = Array.IndexOf(MatchChoices, setup.matches);
            menuCard.Add(Segmented(new[] { "1", "3", "5", "Endless" }, mi < 0 ? 1 : mi, i => { setup.matches = MatchChoices[i]; BuildMenu(); }));
            menuCard.Add(Text("MATCH LOGS", "section"));
            menuCard.Add(Segmented(new[] { "On", "Off" }, setup.writeLogs ? 0 : 1, i => { setup.writeLogs = i == 0; BuildMenu(); }));

            menuCard.Add(Text(ControlsText(setup.mode), "controls"));
            bool ok = setup.mode == GameMode.PvP || (Brains.Available(setup.aiA) && (setup.mode != GameMode.AIvAI || Brains.Available(setup.aiB)));
            var start = Button("START", "primary", StartSet);
            start.SetEnabled(ok);
            menuCard.Add(start);
#if !UNITY_EDITOR
            menuCard.Add(Button("Quit", "ghost", Application.Quit));
#endif
        }

        VisualElement AiPicker(BrainType current, Action<BrainType> pick)
        {
            var list = Brains.AiList;
            var labels = new string[list.Length];
            var enabled = new bool[list.Length];
            int sel = 0;
            for (int i = 0; i < list.Length; i++)
            {
                enabled[i] = Brains.Available(list[i]);
                labels[i] = enabled[i] ? Brains.Label(list[i]) : Brains.Label(list[i]) + "\n<size=11>not trained yet</size>";
                if (list[i] == current) sel = i;
            }
            var seg = Segmented(labels, sel, i => pick(list[i]), enabled);
            seg.AddToClassList("wrap");
            return seg;
        }

        // ---------- pause and end of set ----------

        void BuildPause()
        {
            var card = new VisualElement(); card.AddToClassList("card"); card.AddToClassList("small");
            card.Add(Text("PAUSED", "card-title"));
            card.Add(Button("Resume", "primary", () => SetPaused(false)));
            card.Add(Button("Restart set", "ghost", () => { SetPaused(false); match.RestartSet(); }));
            card.Add(Button("Main menu", "ghost", () => { SetPaused(false); match.ShowMenu(); }));
            pauseLayer.Add(card);
        }

        void BuildSetOver()
        {
            overCard.Clear();
            string title = match.WinsA > match.WinsB ? "BLUE WINS" : match.WinsB > match.WinsA ? "RED WINS" : "DRAW";
            var t = Text(title, "card-title");
            t.style.color = match.WinsA > match.WinsB ? new Color(0.47f, 0.67f, 1f) : match.WinsB > match.WinsA ? new Color(1f, 0.49f, 0.43f) : new Color(0.96f, 0.77f, 0.39f);
            overCard.Add(t);
            overCard.Add(Text($"{match.BrainNameA}  {match.WinsA} : {match.WinsB}  {match.BrainNameB}" + (match.Draws > 0 ? $"\n{match.Draws} draw(s)" : ""), "card-sub"));
            overCard.Add(Button("Play again", "primary", () => { BlurFocus(); match.RestartSet(); }));
            overCard.Add(Button("Main menu", "ghost", match.ShowMenu));
        }

        // ---------- HUD ----------

        void BuildHud()
        {
            hud = Layer("layer");
            hud.pickingMode = PickingMode.Ignore;
            divider = new VisualElement(); divider.AddToClassList("divider"); hud.Add(divider);

            var top = new VisualElement(); top.AddToClassList("topbar"); top.pickingMode = PickingMode.Ignore; hud.Add(top);
            top.Add(FighterCard(true, out nameA, out brainA, out fillA, out trailElA, out hpTextA));
            var center = new VisualElement(); center.AddToClassList("centerbox");
            timer = Text("60", "timer"); setLine = Text("", "setline"); score = Text("", "score"); speedLabel = Text("", "speed");
            center.Add(timer); center.Add(setLine); center.Add(score); center.Add(speedLabel);
            top.Add(center);
            top.Add(FighterCard(false, out nameB, out brainB, out fillB, out trailElB, out hpTextB));

            banner = Text("", "banner"); hud.Add(banner);
            hint = Text("", "hint"); hud.Add(hint);
        }

        VisualElement FighterCard(bool left, out Label name, out Label brain, out VisualElement fill, out VisualElement trail, out Label hp)
        {
            var card = new VisualElement(); card.AddToClassList("fcard"); card.AddToClassList(left ? "left" : "right");
            name = Text("", "fname"); brain = Text("", "fbrain");
            var bar = new VisualElement(); bar.AddToClassList("hpbar");
            trail = new VisualElement(); trail.AddToClassList("hp-trail");
            fill = new VisualElement(); fill.AddToClassList("hp-fill"); fill.AddToClassList(left ? "blue" : "red");
            bar.Add(trail); bar.Add(fill);
            hp = Text("", "hptext");
            card.Add(name); card.Add(brain); card.Add(bar); card.Add(hp);
            return card;
        }

        void UpdateHud()
        {
            var cfg = match.config;
            bool pvp = match.Setup != null && match.Setup.mode == GameMode.PvP;
            divider.style.display = pvp ? DisplayStyle.Flex : DisplayStyle.None;

            float a = match.fighterA.Hp / cfg.maxHp, b = match.fighterB.Hp / cfg.maxHp;
            float k = Time.unscaledDeltaTime * 0.9f;                  // the light "damage" trail catches up slowly
            trailA = a > trailA ? a : Mathf.MoveTowards(trailA, a, k);
            trailB = b > trailB ? b : Mathf.MoveTowards(trailB, b, k);
            fillA.style.width = Length.Percent(a * 100f); trailElA.style.width = Length.Percent(trailA * 100f);
            fillB.style.width = Length.Percent(b * 100f); trailElB.style.width = Length.Percent(trailB * 100f);
            nameA.text = DisplayName(match.BrainNameA, "BLUE"); brainA.text = "BLUE";
            nameB.text = DisplayName(match.BrainNameB, "RED"); brainB.text = "RED";
            hpTextA.text = $"{match.fighterA.Hp:0} / {cfg.maxHp:0}";
            hpTextB.text = $"{match.fighterB.Hp:0} / {cfg.maxHp:0}";

            float secondsLeft = Mathf.Max(0f, (match.MaxSteps - match.Step) * Time.fixedDeltaTime);
            timer.text = Mathf.CeilToInt(secondsLeft).ToString();
            timer.EnableInClassList("low", secondsLeft <= 10f && match.Running);
            setLine.text = match.matchesToRun > 1 ? $"BEST OF {match.matchesToRun} · MATCH {Mathf.Min(match.MatchIndex + 1, match.matchesToRun)}"
                         : match.matchesToRun == 1 ? "SINGLE MATCH" : $"MATCH {match.MatchIndex + 1}";
            score.text = $"{match.WinsA} : {match.WinsB}";
            speedLabel.text = IsAiOnly ? $"SPEED {Speeds[speedIndex]:0}x   (- / =)" : "";

            // Banner: FIGHT at the start of each match, the result at the end.
            if (match.Running && !wasRunning) bannerUntil = Time.unscaledTime + 0.9f;
            wasRunning = match.Running;
            banner.RemoveFromClassList("blue"); banner.RemoveFromClassList("red"); banner.RemoveFromClassList("gold");
            if (!match.Running && match.LastResult != "" && !match.SetOver)
            {
                bool blue = match.LastWinner == "A", red = match.LastWinner == "B";
                banner.text = (match.LastByTimeout ? "TIME · " : "") + (blue ? "BLUE WINS" : red ? "RED WINS" : "DRAW");
                banner.AddToClassList(blue ? "blue" : red ? "red" : "gold");
                banner.style.opacity = 1f;
            }
            else if (match.Running && Time.unscaledTime < bannerUntil)
            {
                banner.text = "FIGHT"; banner.AddToClassList("gold"); banner.style.opacity = 1f;
            }
            else banner.style.opacity = 0f;

            var mode = match.Setup != null ? match.Setup.mode : GameMode.PvAI;
            hint.text = ControlsText(mode) + "   ·   H hide HUD   F1 controls";
            hint.style.opacity = Time.unscaledTime < hintUntil ? 1f : 0f;
        }

        static string DisplayName(string brain, string side) =>
            brain == "Player" ? "YOU" : brain == "Player1" ? "PLAYER 1" : brain == "Player2" ? "PLAYER 2" : Pretty(brain);

        static string Pretty(string brain)
        {
            foreach (var t in Brains.AiList) if (t.ToString() == brain || Brains.Label(t) == brain) return Brains.Label(t).ToUpperInvariant();
            return brain.ToUpperInvariant();
        }

        public static string ControlsText(GameMode m)
        {
            switch (m)
            {
                case GameMode.PvP:
                    return "P1  " + KeyMap.P1.Describe() + "\nP2  " + KeyMap.P2.Describe() + "\nEsc pause";
                case GameMode.PvAI:
                    return KeyMap.Solo.Describe() + "\nTab lock-on / free   C third / first person   right mouse orbit   wheel zoom   Esc pause";
                default:
                    return "0 overview   1 / 2 follow blue / red   C third / first person   right mouse orbit   wheel zoom   - / = speed   Esc pause";
            }
        }

        // ---------- small builders ----------

        VisualElement Layer(string classes)
        {
            var v = new VisualElement();
            foreach (var c in classes.Split(' ')) v.AddToClassList(c);
            v.style.display = DisplayStyle.None;
            root.Add(v);
            return v;
        }

        static void Show(VisualElement v, bool on) => v.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        static Label Text(string s, string cls)
        {
            var l = new Label(s) { enableRichText = true, pickingMode = PickingMode.Ignore };
            l.AddToClassList(cls);
            return l;
        }

        static Button Button(string label, string cls, Action onClick)
        {
            var b = new Button(onClick) { text = label };
            b.AddToClassList(cls);
            return b;
        }

        static VisualElement Segmented(string[] labels, int selected, Action<int> pick, bool[] enabled = null, string[] extraClass = null)
        {
            var seg = new VisualElement(); seg.AddToClassList("seg");
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var b = new Button(() => pick(idx)) { text = labels[i] };
                b.AddToClassList("seg-btn");
                if (extraClass != null) b.AddToClassList(extraClass[i]);
                if (i == selected) b.AddToClassList("selected");
                if (enabled != null && !enabled[i]) b.SetEnabled(false);
                seg.Add(b);
            }
            return seg;
        }
    }
}
