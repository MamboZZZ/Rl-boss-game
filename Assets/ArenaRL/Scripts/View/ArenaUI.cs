using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UIElements;

namespace ArenaRL
{
    /// Menu, HUD, pause, match summary, replay browser and end-of-set screens in UI Toolkit (D-017, D-038), styled by
    /// Assets/ArenaRL/UI/Arena.uss. Also owns the flow keys: Esc pause, - / = speed (AI vs AI and replays), H hide HUD,
    /// F1 show controls; in replays Space pause, Left / Right 5 s back / forward, R restart.
    /// Game feel (D-038, view only): a short slow motion after a knock-out ([118] III-C.2), and cooldown bars ([118] III-B.4).
    [RequireComponent(typeof(UIDocument))]
    public partial class ArenaUI : MonoBehaviour
    {
        public MatchManager match;
        public StyleSheet styleSheet;

        [Header("Knock-out slow motion, menu modes only (D-038, proposed)")]
        [Range(0.05f, 1f)] public float koSlowScale = 0.3f;
        [Tooltip("Real seconds of slow motion after a knock-out.")]
        public float koSlowSeconds = 1.2f;
        [Tooltip("Real seconds after a match ends before its summary appears (the result banner shows first).")]
        public float summaryDelay = 1.6f;
        [Tooltip("AI vs AI sets: the next match starts by itself after this many seconds of summary.")]
        public float aiAutoNext = 6f;

        readonly GameSetup setup = new GameSetup();
        static readonly int[] MatchChoices = { 1, 3, 5, 0 };
        static readonly float[] Speeds = { 1f, 2f, 4f };
        static readonly float[] ReplaySpeeds = { 0.25f, 0.5f, 1f, 2f, 4f };
        const int ReplayJumpSteps = 250;       // 5 s at 0.02 s per step
        int speedIndex, replaySpeedIndex = 2;
        bool paused, hudHidden, browsing, replayPaused;
        float hintUntil, bannerUntil, trailA = 1f, trailB = 1f, endedAt = -1f, summaryShownAt;
        bool wasRunning, flowWasRunning, summaryBuilt;
        string browseRun;
        string browserMessage = "";
        string browseFilter = "All";          // replay browser: show only runs / matches with this brain on either side

        VisualElement root, menuLayer, menuCard, pauseLayer, overLayer, overCard, summaryLayer, summaryCard, browserLayer, hud, divider;
        Label nameA, nameB, brainA, brainB, hpTextA, hpTextB, timer, setLine, score, speedLabel, banner, hint;
        VisualElement fillA, fillB, trailElA, trailElB;
        readonly VisualElement[] cdRow = new VisualElement[2], atkFill = new VisualElement[2], dodgeFill = new VisualElement[2];
        readonly int[] atkTotal = { 1, 1 }, lastAtkCd = { 0, 0 };

        public bool Paused => paused;
        internal bool ShowPortrait { get; private set; } = true;
        internal bool PreviewRed => setup.mode == GameMode.PvAI && setup.playerSide == 1;

        void Start()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            if (styleSheet != null) root.styleSheets.Add(styleSheet);
            root.pickingMode = PickingMode.Ignore;
            BuildHud();
            menuLayer = Layer("layer menu-overlay");
            browserLayer = Layer("layer overlay");
            pauseLayer = Layer("layer overlay");
            summaryLayer = Layer("layer overlay");
            overLayer = Layer("layer overlay");
            BuildMenu();
            BuildPause();
            overCard = new VisualElement(); overCard.AddToClassList("card"); overCard.AddToClassList("summary");
            overLayer.Add(overCard);
            summaryCard = new VisualElement(); summaryCard.AddToClassList("card"); summaryCard.AddToClassList("summary");
            summaryLayer.Add(summaryCard);
            if (match != null)
            {
                match.HoldBetweenMatches = match.useMenu;
                match.SetStarted += _ => { hintUntil = Time.unscaledTime + 8f; };
            }
        }

        // ---------- flow ----------

        void Update()
        {
            if (match == null || root == null) return;
            if (!match.useMenu) { root.style.display = DisplayStyle.None; return; }   // headless / quick tests: no UI

            if (graphicsOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) CloseGraphics(false);
                return;
            }

            // A match just ended: remember when, for the knock-out slow motion and the summary.
            if (flowWasRunning && !match.Running && !match.InMenu) { endedAt = Time.unscaledTime; summaryBuilt = false; }
            if (match.Running) endedAt = -1f;
            flowWasRunning = match.Running;
            bool summaryTime = endedAt >= 0f && Time.unscaledTime >= endedAt + summaryDelay;

            if (!match.InMenu)
            {
                if (match.IsReplay) ReplayKeys();
                else
                {
                    if (Input.GetKeyDown(KeyCode.Escape)) SetPaused(!paused);
                    if (IsAiOnly && !paused)
                    {
                        if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) speedIndex = Mathf.Max(0, speedIndex - 1);
                        if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) speedIndex = Mathf.Min(Speeds.Length - 1, speedIndex + 1);
                    }
                    if (match.AwaitingNext && summaryTime && !paused &&
                        (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
                         (IsAiOnly && summaryBuilt && Time.unscaledTime >= summaryShownAt + aiAutoNext)))
                        Next();
                }
                if (Input.GetKeyDown(KeyCode.H)) hudHidden = !hudHidden;
                if (Input.GetKeyDown(KeyCode.F1)) hintUntil = Time.unscaledTime > hintUntil ? Time.unscaledTime + 8f : 0f;
                Time.timeScale = CurrentTimeScale();
            }

            Show(menuLayer, match.InMenu && !browsing);
            Show(browserLayer, match.InMenu && browsing);
            Show(pauseLayer, !match.InMenu && paused);

            bool over = !match.InMenu && !paused && match.SetOver && summaryTime;
            if (over && overLayer.style.display == DisplayStyle.None) BuildSetOver();
            Show(overLayer, over);

            bool between = !match.InMenu && !paused && summaryTime && (match.AwaitingNext || (match.IsReplay && match.ReplayDone));
            if (between && !summaryBuilt) { BuildSummary(); summaryBuilt = true; summaryShownAt = Time.unscaledTime; }
            Show(summaryLayer, between);

            Show(hud, !match.InMenu && !hudHidden);
            if (!match.InMenu) UpdateHud();
        }

        float CurrentTimeScale()
        {
            if (paused || (match.IsReplay && replayPaused)) return 0f;
            float s = match.IsReplay ? ReplaySpeeds[replaySpeedIndex] : IsAiOnly ? Speeds[speedIndex] : 1f;
            bool ko = endedAt >= 0f && !match.LastByTimeout && Time.unscaledTime < endedAt + koSlowSeconds;
            return ko ? s * koSlowScale : s;
        }

        void ReplayKeys()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { ExitReplay(); return; }
            if (Input.GetKeyDown(KeyCode.Space)) replayPaused = !replayPaused;
            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) replaySpeedIndex = Mathf.Max(0, replaySpeedIndex - 1);
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) replaySpeedIndex = Mathf.Min(ReplaySpeeds.Length - 1, replaySpeedIndex + 1);
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Seek(match.Step - ReplayJumpSteps);
            if (Input.GetKeyDown(KeyCode.RightArrow)) Seek(match.Step + ReplayJumpSteps);
            if (Input.GetKeyDown(KeyCode.R)) Seek(0);
        }

        void Seek(int step)
        {
            match.SeekTo(step);
            endedAt = -1f; flowWasRunning = match.Running; summaryBuilt = false;
            if (match.ReplayDone) endedAt = Time.unscaledTime - summaryDelay;   // jumped to the end: summary at once
        }

        bool IsAiOnly => match.Setup != null && match.Setup.mode == GameMode.AIvAI;

        void SetPaused(bool p)
        {
            paused = p;
            Time.timeScale = CurrentTimeScale();
            BlurFocus();
        }

        void StartSet()
        {
            speedIndex = 0; paused = false;
            BlurFocus();                       // so Space / Tab in the fight do not press a hidden button
            match.BeginSet(setup);
        }

        void Next()
        {
            BlurFocus();
            match.NextMatch();
        }

        void BlurFocus() => root?.focusController?.focusedElement?.Blur();

        // ---------- menu ----------

        // UI Toolkit owns the inspection gesture. A menu control or a graphics
        // overlay on top of this surface keeps the click, wheel and focus.
        internal bool Inspecting { get; private set; }
        internal Vector2 InspectionAngles { get; private set; }
        internal float InspectionZoom { get; private set; } = 1f;
        internal float DefaultInspectionYaw { get; set; } = -36f;

        void ResetInspection()
        {
            Inspecting = false;
            InspectionAngles = Vector2.zero;
            InspectionZoom = 1f;
        }

        void Inspect(Vector2 delta, float wheel)
        {
            var pose = Inspecting ? InspectionAngles : new Vector2(DefaultInspectionYaw, 2.3f);
            pose.x = Mathf.DeltaAngle(0,pose.x + delta.x*.24f);
            pose.y = Mathf.Clamp(pose.y + delta.y*.145f, ShowPortrait ? -19f : -9f, 27f);
            InspectionAngles = pose;
            InspectionZoom = Mathf.Clamp(InspectionZoom * Mathf.Exp(wheel*.042f),
                ShowPortrait ? .65f : .56f, ShowPortrait ? 1.54f : 1.12f);
            Inspecting = true;
        }

        void AddInspectionArea()
        {
            var area = new VisualElement { name = "Inspect fighter" };
            area.AddToClassList("layer");
            menuLayer.Add(area);
            int active = -1;
            Vector2 last = Vector2.zero;
            area.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || active >= 0) return;
                if (e.clickCount >= 2) { ResetInspection(); return; }
                active = e.pointerId;
                last = e.position;
                area.CapturePointer(active);
            });
            area.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (active != e.pointerId || !area.HasPointerCapture(active)) return;
                Vector2 pointer = e.position;
                Vector2 delta = pointer - last;
                last = pointer;
                if (delta.sqrMagnitude > .001f) Inspect(delta,0f);
            });
            area.RegisterCallback<PointerUpEvent>(e =>
            {
                if (active != e.pointerId || e.button != 0) return;
                area.ReleasePointer(active);
                active = -1;
            });
            area.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (active == e.pointerId) active = -1;
            });
            area.RegisterCallback<WheelEvent>(e =>
            {
                if (Mathf.Abs(e.delta.y) < .001f) return;
                Inspect(Vector2.zero,e.delta.y);
                e.StopPropagation();
            });
        }

        void BuildMenu()
        {
            menuLayer.Clear();
            AddInspectionArea();
            menuCard = new VisualElement(); menuCard.AddToClassList("card");
            menuLayer.Add(menuCard);
            var framing = Button(ShowPortrait ? "View outfit" : "Portrait", "ghost", () =>
            {
                ResetInspection();
                ShowPortrait = !ShowPortrait;
                BuildMenu();
            });
            framing.style.position = Position.Absolute;
            framing.style.right = 48f;
            framing.style.bottom = 42f;
            framing.style.width = 188f;
            framing.style.backgroundColor = new Color(.032f, .045f, .059f, .86f);
            menuLayer.Add(framing);
            var guide = Text("Drag to rotate   ·   Scroll to zoom   ·   Double-click to reset", "inspection-guide");
            menuLayer.Add(guide);
            guide.RegisterCallback<GeometryChangedEvent>(_ =>
                guide.style.visibility = menuLayer.resolvedStyle.width >= 1440f ? Visibility.Visible : Visibility.Hidden);

            var heading = new VisualElement();
            heading.AddToClassList("crest-row");
            var crest = new VisualElement { pickingMode = PickingMode.Ignore };
            crest.AddToClassList("crest");
            crest.generateVisualContent += PaintCrest;
            heading.Add(crest);
            heading.Add(Text("ARENA", "title"));
            menuCard.Add(heading);
            menuCard.Add(Text("1v1 boss AI testbed: self-play RL vs hand-authored bots", "subtitle"));

            menuCard.Add(Text("MODE", "section"));
            menuCard.Add(Segmented(new[] { "Player vs AI", "AI vs AI" }, (int)setup.mode,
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
            menuCard.Add(Text("MATCH LOGS (also needed for replays)", "section"));
            menuCard.Add(Segmented(new[] { "On", "Off" }, setup.writeLogs ? 0 : 1, i => { setup.writeLogs = i == 0; BuildMenu(); }));

            menuCard.Add(Text(ControlsText(setup.mode), "controls"));
            bool ok = Brains.Available(setup.aiA) && (setup.mode != GameMode.AIvAI || Brains.Available(setup.aiB));
            var start = Button("START", "primary", StartSet);
            start.SetEnabled(ok);
            menuCard.Add(start);
            var tools = new VisualElement();
            tools.AddToClassList("menu-tools");
            var replayButton = Button("Replays", "ghost", () => OpenBrowser(null));
            replayButton.AddToClassList("first-tool");
            tools.Add(replayButton);
            tools.Add(Button("Graphics", "ghost", OpenGraphics));
            menuCard.Add(tools);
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

        // ---------- replay browser (D-038) ----------

        /// Opens the replay browser on the run list (menu button; AutoShot).
        public void OpenReplays(string brainFilter = "All") { browseFilter = brainFilter; OpenBrowser(null); }

        void OpenBrowser(string run)
        {
            browsing = true; browseRun = run;
            BuildBrowser();
        }

        void BuildBrowser()
        {
            browserLayer.Clear();
            var card = new VisualElement(); card.AddToClassList("card");
            browserLayer.Add(card);
            card.Add(Text(browseRun == null ? "REPLAYS" : RunTitle(browseRun), "card-title"));
            card.Add(Text(browseRun == null
                ? "Recent runs from MatchLogs. A replay re-runs the match from its seed; a human's input is replayed from its recording."
                : "Pick a match.", "card-sub"));
            if (browserMessage != "") { card.Add(Text(browserMessage, "warn")); browserMessage = ""; }

            var filters = ReplayFile.BrainFilters;
            card.Add(Text("BRAIN (either side)", "section"));
            card.Add(Segmented(filters, Mathf.Max(0, Array.IndexOf(filters, browseFilter)), i => { browseFilter = filters[i]; BuildBrowser(); }));
            var list = new ScrollView(); list.AddToClassList("replay-list");
            card.Add(list);
            if (browseRun == null)
            {
                var runs = ReplayFile.Runs(30, browseFilter);
                if (runs.Count == 0) list.Add(Text(browseFilter == "All" ? "No logged runs yet. Play a set with match logs on."
                                                                       : "No logged runs with " + browseFilter + ".", "card-sub"));
                foreach (var r in runs)
                {
                    var rows = ReplayFile.Matches(r);
                    string who = rows.Count > 0 ? $"{rows[0]["brain_a"]} vs {rows[0]["brain_b"]}" : "";
                    string folder = r;
                    list.Add(Button($"{RunTitle(r)}    {who}    {rows.Count} match{(rows.Count == 1 ? "" : "es")}", "list-btn", () => OpenBrowser(folder)));
                }
            }
            else
            {
                foreach (var row in ReplayFile.Matches(browseRun))
                {
                    if (!ReplayFile.HasBrain(row, browseFilter)) continue;
                    var rw = row;
                    string res = row["winner"] == "A" ? "BLUE wins" : row["winner"] == "B" ? "RED wins" : "draw";
                    float secs = row.Int("steps") * Time.fixedDeltaTime;
                    list.Add(Button($"#{row.Index + 1}   {row["brain_a"]} vs {row["brain_b"]}   {res}   {secs:0} s   HP {row["hp_a"]} / {row["hp_b"]}",
                        "list-btn", () => StartReplay(browseRun, rw)));
                }
            }
            card.Add(Button(browseRun == null ? "Back" : "All runs", "ghost", () =>
            {
                if (browseRun == null) { browsing = false; } else OpenBrowser(null);
            }));
        }

        static string RunTitle(string folder) => Path.GetFileName(folder);

        void StartReplay(string folder, ReplayFile.MatchRow row)
        {
            BlurFocus();
            if (!match.BeginReplay(folder, row, out string err)) { browserMessage = err; OpenBrowser(folder); return; }
            browsing = false; replayPaused = false; replaySpeedIndex = 2; paused = false;
            endedAt = -1f; summaryBuilt = false;
        }

        void ExitReplay()
        {
            string run = match.ReplayFolder;
            replayPaused = false;
            match.ShowMenu();
            OpenBrowser(run);
        }

        // ---------- pause, summary and end of set ----------

        void BuildPause()
        {
            var card = new VisualElement(); card.AddToClassList("card"); card.AddToClassList("small");
            card.Add(Text("PAUSED", "card-title"));
            card.Add(Button("Resume", "primary", () => SetPaused(false)));
            card.Add(Button("Graphics", "ghost", OpenGraphics));
            card.Add(Button("Restart set", "ghost", () => { SetPaused(false); match.RestartSet(); }));
            card.Add(Button("Main menu", "ghost", () => { SetPaused(false); match.ShowMenu(); }));
            pauseLayer.Add(card);
        }

        /// Between matches of a set, and at the end of a replay.
        void BuildSummary()
        {
            summaryCard.Clear();
            AddResultTitle(summaryCard, match.LastWinner, match.LastByTimeout);
            if (match.IsReplay)
            {
                string check = match.ReplayMatchesLog == true ? "Same result as the log." : "Differs from the log (the game has changed since).";
                summaryCard.Add(Text("REPLAY · " + check + (match.ReplayWarning != "" ? "\n" + match.ReplayWarning : ""),
                    match.ReplayMatchesLog == true ? "card-sub" : "warn"));
            }
            else summaryCard.Add(Text($"{Side(true)}  {match.WinsA} : {match.WinsB}  {Side(false)}" + (match.Draws > 0 ? $"   ({match.Draws} draw)" : ""), "card-sub"));
            summaryCard.Add(StatsTable());
            if (match.IsReplay)
            {
                summaryCard.Add(Button("Watch again", "primary", () => Seek(0)));
                summaryCard.Add(Button("Back to replays", "ghost", ExitReplay));
            }
            else
            {
                summaryCard.Add(Button(IsAiOnly ? $"Next match (starts in {aiAutoNext:0} s)" : "Next match  (Enter)", "primary", Next));
                summaryCard.Add(Button("Main menu", "ghost", match.ShowMenu));
            }
        }

        void BuildSetOver()
        {
            overCard.Clear();
            string title = match.WinsA > match.WinsB ? "BLUE WINS THE SET" : match.WinsB > match.WinsA ? "RED WINS THE SET" : "DRAWN SET";
            var t = Text(title, "card-title");
            t.style.color = match.WinsA > match.WinsB ? new Color(0.47f, 0.67f, 1f) : match.WinsB > match.WinsA ? new Color(1f, 0.49f, 0.43f) : new Color(0.96f, 0.77f, 0.39f);
            overCard.Add(t);
            overCard.Add(Text($"{Side(true)}  {match.WinsA} : {match.WinsB}  {Side(false)}" + (match.Draws > 0 ? $"\n{match.Draws} draw(s)" : ""), "card-sub"));
            overCard.Add(Text("LAST MATCH · " + (match.LastByTimeout ? "TIME" : "K.O."), "section"));
            overCard.Add(StatsTable());
            overCard.Add(Button("Play again", "primary", () => { BlurFocus(); match.RestartSet(); }));
            string folder = match.LastLogFolder;
            if (folder != null)
                overCard.Add(Button("Watch last match", "ghost", () =>
                {
                    var rows = ReplayFile.Matches(folder);
                    if (rows.Count > 0) StartReplay(folder, rows[rows.Count - 1]);
                }));
            overCard.Add(Button("Main menu", "ghost", match.ShowMenu));
        }

        string Side(bool a) => DisplayName(a ? match.BrainNameA : match.BrainNameB, a ? "BLUE" : "RED");

        void AddResultTitle(VisualElement card, string winner, bool timeout)
        {
            string text = (timeout ? "TIME · " : "K.O. · ") + (winner == "A" ? "BLUE WINS" : winner == "B" ? "RED WINS" : "DRAW");
            var t = Text(text, "card-title");
            t.style.color = winner == "A" ? new Color(0.47f, 0.67f, 1f) : winner == "B" ? new Color(1f, 0.49f, 0.43f) : new Color(0.96f, 0.77f, 0.39f);
            card.Add(t);
        }

        /// Both fighters' numbers from the match that just ended (Fighter counters, D-038).
        VisualElement StatsTable()
        {
            var a = match.fighterA; var b = match.fighterB;
            var table = new VisualElement(); table.AddToClassList("stats");
            void Row(string label, string va, string vb)
            {
                var r = new VisualElement(); r.AddToClassList("stat-row");
                var l1 = Text(va, "stat-val"); l1.AddToClassList("blue");
                var l2 = Text(label, "stat-label");
                var l3 = Text(vb, "stat-val"); l3.AddToClassList("red");
                r.Add(l1); r.Add(l2); r.Add(l3);
                table.Add(r);
            }
            string Acc(Fighter f)
            {
                int n = f.LightAttacks + f.HeavyAttacks;
                return n == 0 ? "0 / 0" : $"{f.HitsLanded} / {n}  ({100f * f.HitsLanded / n:0}%)";
            }
            Row("", Side(true), Side(false));
            Row("HP left", $"{a.Hp:0}", $"{b.Hp:0}");
            Row("Damage dealt", $"{a.DamageDealt:0}", $"{b.DamageDealt:0}");
            Row("Clean hits / attacks", Acc(a), Acc(b));
            Row("Hits blocked by opponent", $"{a.HitsBlocked}", $"{b.HitsBlocked}");
            Row("Heavy attacks", $"{a.HeavyAttacks}", $"{b.HeavyAttacks}");
            Row("Guard breaks", $"{a.GuardBreaks}", $"{b.GuardBreaks}");
            Row("Dodges", $"{a.Dodges}", $"{b.Dodges}");
            Row("Longest combo", a.BestCombo == 0 ? "-" : $"N{a.BestCombo}", b.BestCombo == 0 ? "-" : $"N{b.BestCombo}");
            Row("Match time", $"{match.Step * Time.fixedDeltaTime:0.0} s", "");
            return table;
        }

        // ---------- HUD ----------

        // Six brass leaves repeat the clasp on the back of the coat. Draw at the
        // current panel scale so the menu does not need another raster atlas.
        static void PaintCrest(MeshGenerationContext context)
        {
            var ink = context.painter2D;
            var rect = context.visualElement.contentRect;
            var c = rect.center;
            float r = Mathf.Min(rect.width,rect.height)*.46f;
            ink.strokeColor = new Color(.86f,.71f,.45f);
            ink.lineWidth = 1.45f;
            ink.BeginPath();
            ink.Arc(c,r,0f,360f);
            ink.Stroke();
            ink.BeginPath();
            ink.Arc(c,r*.26f,0f,360f);
            ink.Stroke();
            for (int i=0;i<6;++i)
            {
                float angle = i*Mathf.PI/3;
                var u = r*new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                var w = new Vector2(-u.y,u.x);
                ink.BeginPath();
                ink.MoveTo(c+u*.21f);
                ink.LineTo(c+u*.55f+w*.18f);
                ink.LineTo(c+u*.91f);
                ink.LineTo(c+u*.52f-w*.13f);
                ink.ClosePath();
                ink.Stroke();
            }
        }

        void BuildHud()
        {
            hud = Layer("layer");
            hud.pickingMode = PickingMode.Ignore;
            divider = new VisualElement(); divider.AddToClassList("divider"); hud.Add(divider);

            var top = new VisualElement(); top.AddToClassList("topbar"); top.pickingMode = PickingMode.Ignore; hud.Add(top);
            var ca = FighterCard(true, out nameA, out brainA, out fillA, out trailElA, out hpTextA); ca.Add(CooldownRow(0, true));
            top.Add(ca);
            var center = new VisualElement(); center.AddToClassList("centerbox");
            timer = Text("60", "timer"); setLine = Text("", "setline"); score = Text("", "score"); speedLabel = Text("", "speed");
            center.Add(timer); center.Add(setLine); center.Add(score); center.Add(speedLabel);
            top.Add(center);
            var cb = FighterCard(false, out nameB, out brainB, out fillB, out trailElB, out hpTextB); cb.Add(CooldownRow(1, false));
            top.Add(cb);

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
            for (int i=1;i<4;i++)
            {
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.AddToClassList("hp-mark");
                tick.style.left = Length.Percent(25*i);
                bar.Add(tick);
            }
            hp = Text("", "hptext");
            var row = new VisualElement();
            row.AddToClassList("fighter-line");
            row.Add(name); row.Add(brain); row.Add(hp);
            card.Add(row); card.Add(bar);
            return card;
        }

        /// Attack and dodge cooldown bars (D-038, [118] III-B.4): full and bright when ready.
        VisualElement CooldownRow(int side, bool left)
        {
            var row = new VisualElement(); row.AddToClassList("cdrow"); row.AddToClassList(left ? "left" : "right");
            VisualElement Bar(string label, out VisualElement fill)
            {
                var box = new VisualElement(); box.AddToClassList("cdbox");
                box.Add(Text(label, "cdlabel"));
                var bar = new VisualElement(); bar.AddToClassList("cdbar");
                fill = new VisualElement(); fill.AddToClassList("cdfill");
                bar.Add(fill); box.Add(bar);
                return box;
            }
            row.Add(Bar("ATTACK", out atkFill[side]));
            row.Add(Bar("DODGE", out dodgeFill[side]));
            cdRow[side] = row;
            return row;
        }

        void UpdateCooldowns(int side, Fighter f, bool visible)
        {
            cdRow[side].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible) return;
            int atk = f.AttackCooldownSteps;
            if (atk > lastAtkCd[side]) atkTotal[side] = atk;      // a new attack: its own cooldown length (light or heavy)
            lastAtkCd[side] = atk;
            float a = atk == 0 ? 1f : 1f - atk / (float)Mathf.Max(1, atkTotal[side]);
            float d = 1f - f.DodgeCooldownSteps / (float)match.config.Steps(match.config.dodgeCooldown);
            atkFill[side].style.width = Length.Percent(a * 100f);
            dodgeFill[side].style.width = Length.Percent(d * 100f);
            atkFill[side].EnableInClassList("ready", atk == 0);
            dodgeFill[side].EnableInClassList("ready", f.DodgeCooldownSteps == 0);
        }

        void UpdateHud()
        {
            var cfg = match.config;
            divider.style.display = DisplayStyle.None;                // split-screen was removed (D-021)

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

            // Cooldowns: a human sees only their own (the bots do not see the opponent's either); spectators see both.
            bool pvai = match.Setup != null && match.Setup.mode == GameMode.PvAI && !match.IsReplay;
            int human = match.brainA == BrainType.Player ? 0 : 1;
            UpdateCooldowns(0, match.fighterA, !pvai || human == 0);
            UpdateCooldowns(1, match.fighterB, !pvai || human == 1);

            float secondsLeft = Mathf.Max(0f, (match.MaxSteps - match.Step) * Time.fixedDeltaTime);
            timer.text = Mathf.CeilToInt(secondsLeft).ToString();
            timer.EnableInClassList("low", secondsLeft <= 10f && match.Running);
            if (match.IsReplay)
            {
                setLine.text = $"REPLAY · MATCH {match.MatchIndex + 1}" + (replayPaused ? " · PAUSED" : "");
                score.text = "";
                speedLabel.text = $"SPEED {ReplaySpeeds[replaySpeedIndex]:0.##}x   (- / =)";
            }
            else
            {
                setLine.text = match.matchesToRun > 1 ? $"BEST OF {match.matchesToRun} · MATCH {Mathf.Min(match.MatchIndex + 1, match.matchesToRun)}"
                             : match.matchesToRun == 1 ? "SINGLE MATCH" : $"MATCH {match.MatchIndex + 1}";
                score.text = $"{match.WinsA} : {match.WinsB}";
                speedLabel.text = IsAiOnly ? $"SPEED {Speeds[speedIndex]:0}x   (- / =)" : "";
            }

            // Banner: FIGHT at the start of each match, the result at the end.
            if (match.Running && !wasRunning) bannerUntil = Time.unscaledTime + 0.9f;
            wasRunning = match.Running;
            banner.RemoveFromClassList("blue"); banner.RemoveFromClassList("red"); banner.RemoveFromClassList("gold");
            bool summaryUp = summaryLayer.style.display == DisplayStyle.Flex || overLayer.style.display == DisplayStyle.Flex;
            if (!match.Running && match.LastResult != "" && !summaryUp)
            {
                bool blue = match.LastWinner == "A", red = match.LastWinner == "B";
                banner.text = (match.LastByTimeout ? "TIME · " : "K.O. · ") + (blue ? "BLUE WINS" : red ? "RED WINS" : "DRAW");
                banner.AddToClassList(blue ? "blue" : red ? "red" : "gold");
                banner.style.opacity = 1f;
            }
            else if (match.Running && Time.unscaledTime < bannerUntil && match.Step < 60)
            {
                banner.text = "FIGHT"; banner.AddToClassList("gold"); banner.style.opacity = 1f;
            }
            else banner.style.opacity = 0f;

            var mode = match.Setup != null ? match.Setup.mode : GameMode.PvAI;
            hint.text = match.IsReplay
                ? "Space pause   ← / → 5 s back / forward   R restart   - / = speed   0 overview   1 / 2 follow   Esc back"
                : ControlsText(mode) + "   ·   H hide HUD   F1 controls";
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
                case GameMode.PvAI:
                    return KeyMap.Solo.Describe() + "\nC third / first person   wheel zoom   Esc pause (frees the mouse)";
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
