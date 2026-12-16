using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ArenaRL
{
    // Opt-in player captures at a fixed simulation rate. This tool never starts in normal play.
    public partial class AutoShot
    {
        bool motion, stills;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void MotionInit()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-motionReview");
            bool still = i < 0;
            if (still) i = System.Array.IndexOf(args, "-reviewStills");
            if (i < 0 || i + 1 >= args.Length) return;
            Application.runInBackground = true;
            Time.captureFramerate = 30;
            var review = new GameObject("MotionReview").AddComponent<AutoShot>();
            review.folder = Path.GetFullPath(args[i + 1]);
            review.motion = true;
            review.stills = still;
        }

        // Install both test inputs before the first FixedUpdate. Otherwise a Random brain
        // can start a dodge or an attack that carries through into the next test.
        static void Stage(MatchManager match, float gap, bool player = false, float yaw = 0)
        {
            match.BeginSet(new GameSetup { mode = player ? GameMode.PvAI : GameMode.AIvAI,
                aiA = player ? BrainType.FSM : BrainType.Random, aiB = BrainType.Random, matches = 0, writeLogs = false });
            Vector3 offset = Quaternion.Euler(0, yaw, 0) * Vector3.forward * (.5f * gap);
            match.fighterA.ResetFighter(-offset, yaw);
            match.fighterB.ResetFighter(offset, 180f + yaw);
            if (!player) match.fighterA.Brain = new HoldBrain(FighterAction.Idle);
            match.fighterB.Brain = new HoldBrain(FighterAction.Idle);
        }

        // Exercise the same GameSetup and availability checks as the menu. Never substitutes a Random bot for an unavailable model.
        IEnumerator CheckSelections(MatchManager match)
        {
            using var log = new StreamWriter(Path.Combine(folder,"selection.csv"));
            log.WriteLine("requested,mode,left,right,brainLeft,brainRight,steps,status");
            foreach (var type in Brains.AiList)
            {
                if (!Brains.Available(type))
                {
                    log.WriteLine($"{type},Unavailable,,,,,0,no_model");
                    continue;
                }
                for (int slot=0;slot<3;slot++)
                {
                    var mode = slot<2 ? GameMode.PvAI : GameMode.AIvAI;
                    match.BeginSet(new GameSetup { mode=mode, playerSide=slot%2, aiA=type, aiB=type, matches=0, writeLogs=false });
                    for(int n=0;n<140 && match.Step<32;n++) yield return null;
                    var left=slot==0 ? BrainType.Player : type;
                    var right=slot==1 ? BrainType.Player : type;
                    bool ok=match.Step>=32 && match.brainA==left && match.brainB==right &&
                        match.BrainNameA==Brains.Label(left) && match.BrainNameB==Brains.Label(right);
                    log.WriteLine($"{type},{mode},{match.brainA},{match.brainB},{match.BrainNameA},{match.BrainNameB},{match.Step},{(ok ? "ok" : "check")}");
                    if (slot==2 || type==BrainType.FSM) yield return Shot($"live_{type}_{slot}");
                }
            }
        }

        IEnumerator Stills(MatchManager match, CameraRig rig)
        {
            for (int frame = 0; frame < 24; frame++) yield return null;
            yield return Shot("menu");
            Stage(match, 5f, true, 66);
            for (int frame = 0; frame < 78; frame++) { rig.AimAt(match.fighterB.transform.position); yield return null; }
            yield return Shot("player");

            foreach (var sample in new[] { ("middle", -1.45f, 1.45f), ("edge", -7.4f, -3.6f) })
            {
                var axis = Quaternion.Euler(0, 66, 0) * Vector3.forward;
                match.fighterA.ResetFighter(axis * sample.Item2, 66);
                match.fighterB.ResetFighter(axis * sample.Item3, 246);
                for (int j = 0; j < 20; j++) { rig.AimAt(match.fighterB.transform.position); yield return null; }
                yield return Shot(sample.Item1);
            }
            Stage(match, 4.4f, false, 66);
            rig.Follow(0, CameraView.ThirdPerson);
            for (int frame = 0; frame < 72; frame++) yield return null;
            yield return Shot("follow");
            var cam = rig.GetComponent<Camera>();
            rig.enabled = false;
            var document = FindAnyObjectByType<UnityEngine.UIElements.UIDocument>();
            if (document) document.rootVisualElement.style.visibility = UnityEngine.UIElements.Visibility.Hidden;
            cam.fieldOfView = 35;
            foreach (var subject in new[] { match.fighterA, match.fighterB })
            {
                var key = subject == match.fighterA ? "blue" : "red";
                var t = subject.transform;
                var look = subject.RenderPosition - .065f * Vector3.up;
                cam.transform.position = look + t.TransformDirection(new Vector3(2.25f, .35f, 3.88f));
                cam.transform.LookAt(look);
                yield return null;
                yield return Shot("body_" + key);
                look = FindDeep(t, "Head").position + Vector3.up * .085f;
                cam.transform.position = look + t.TransformDirection(new Vector3(.54f, .055f, 1.16f));
                cam.transform.LookAt(look);
                yield return null;
                yield return Shot("face_" + key);
                look = subject.RenderPosition - .08f * Vector3.up;
                cam.transform.position = look + t.TransformDirection(new Vector3(-1.45f, .35f, -3.44f));
                cam.transform.LookAt(look);
                yield return null;
                yield return Shot("back_" + key);
                cam.transform.position = look + t.TransformDirection(new Vector3(-1.25f, .16f, 3.61f));
                cam.transform.LookAt(look);
                yield return null;
                yield return Shot("front_" + key);
            }
            if (document) document.rootVisualElement.style.visibility = UnityEngine.UIElements.Visibility.Visible;
            rig.enabled = true;
            Stage(match, 3.8f, false, 238);
            rig.Follow(0, CameraView.ThirdPerson);
            for (int frame = 0; frame < 74; frame++) yield return null;
            yield return Shot("backlight");
        }

        IEnumerator RecordMotion(MatchManager match, CameraRig rig)
        {
            if (stills)
            {
                yield return Stills(match, rig);
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-reviewBots") >= 0) yield return CheckSelections(match);
                yield return null;
                Application.Quit();
                yield break;
            }
            var end = new WaitForEndOfFrame();
            var sample = new Mesh();
            var verts = new List<Vector3>();
            foreach (var key in new[] { "guard", "hit", "break", "run", "dodge", "walk", "duel", "strafe", "reverse", "turn" })
            {
                bool combat = key == "guard" || key == "hit" || key == "break";
                bool duel = key == "duel";
                Stage(match, combat ? 1.84f : duel ? 5.2f : 7f, false, 66);
                var a = match.fighterA;
                var b = match.fighterB;
                if (duel) rig.Follow(0, CameraView.ThirdPerson);
                else rig.Side(combat ? 1 : 0);
                var subject = combat ? b : a;
                var leftFoot = FindDeep(subject.transform, "foot_l");
                var handL = FindDeep(a.transform, "hand_l");
                var handR = FindDeep(a.transform, "hand_r");
                var neck = FindDeep(subject.transform, "neck_01");
                var pelvis = FindDeep(subject.transform, "pelvis");
                var blade = FindDeep(a.transform, "Katana");
                var rightFoot = FindDeep(subject.transform, "foot_r");
                var body = subject.GetComponentInChildren<SkinnedMeshRenderer>();
                string dir = Path.Combine(folder, key);
                Directory.CreateDirectory(dir);
                using var log = new StreamWriter(Path.Combine(dir, "pose.csv"));
                log.WriteLine("frame,attacker,subject,leftY,rightY,leftStep,rightStep,soleY,speed,blocked,landed,breaks,grip,hipY,leanF,hipX,hipZ,bladeX,bladeY,bladeZ,footLX,footLZ,footRX,footRZ");
                for (int settle = 0; settle < 64; settle++) yield return null;
                Vector3 lastL = leftFoot.position, lastR = rightFoot.position;
                for (int frame = 0; frame < (duel ? 144 : combat ? 96 : 60); frame++)
                {
                    if (duel && frame == 6)
                    {
                        a.Brain = new ScriptBrain(match.config, Combat.Attack, false, true);
                        b.Brain = new ScriptBrain(match.config, Combat.None, true);
                    }
                    if (duel && frame == 79) a.Brain = new ScriptBrain(match.config, Combat.Heavy, false);
                    if (combat)
                    {
                        if (frame == 6 && key != "hit") b.Brain = new ScriptBrain(match.config, Combat.None, true);
                        if (frame == 17) a.Brain = new HoldBrain(new FighterAction(Move.None, Strafe.None, Turn.None,
                            key == "break" ? Combat.Heavy : Combat.Attack));
                        if (frame == 23) a.Brain = new HoldBrain(FighterAction.Idle);
                        if (frame == 47) b.Brain = new HoldBrain(FighterAction.Idle);
                    }
                    else if (key == "turn")
                {
                    if (frame == 6 || frame == 23) a.Brain = new HoldBrain(new FighterAction(Move.None, Strafe.None,
                        frame == 6 ? Turn.Right : Turn.Left, Combat.None));
                    if (frame == 18 || frame == 36) a.Brain = new HoldBrain(FighterAction.Idle);
                }
                else if (!duel)
                    {
                        if (frame == 6) a.Brain = new HoldBrain(new FighterAction(key == "strafe" ? Move.None : key == "reverse" ? Move.Back : Move.Forward,
                            key == "strafe" ? Strafe.Right : Strafe.None, Turn.None,
                            key == "dodge" ? Combat.Dodge : key == "walk" ? Combat.Block : Combat.None));
                        if (frame == (key == "dodge" ? 12 : 30)) a.Brain = new HoldBrain(FighterAction.Idle);
                    }
                    yield return end;
                    var l = leftFoot.position;
                    var r = rightFoot.position;
                    body.BakeMesh(sample, true);
                    sample.GetVertices(verts);
                    var matrix = body.transform.localToWorldMatrix;
                    float sole = float.PositiveInfinity;
                    foreach (var v in verts) sole = Mathf.Min(sole, matrix.MultiplyPoint3x4(v).y);
                    if (frame == 0)
                    {
                        float top = float.NegativeInfinity;
                        foreach (var v in verts) top = Mathf.Max(top, matrix.MultiplyPoint3x4(v).y);
                        Debug.Log($"[Review] {key} scale={body.transform.lossyScale} sole={sole} top={top} foot={l.y:F3}");
                    }
                    var core = subject.transform.InverseTransformPoint(pelvis.position);
                    var axis = subject.transform.InverseTransformVector(neck.position - pelvis.position);
                    var edge = a.transform.InverseTransformPoint(blade.position);
                    log.WriteLine(System.FormattableString.Invariant($"{frame},{a.State},{subject.State},{l.y:F4},{r.y:F4},{(l-lastL).magnitude:F4},{(r-lastR).magnitude:F4},{sole:F4},{subject.Velocity.magnitude:F3},{a.HitsBlocked},{a.HitsLanded},{a.GuardBreaks},{(handL.position-handR.position).magnitude:F4},{pelvis.position.y:F4},{axis.z:F4},{core.x:F4},{core.z:F4},{edge.x:F4},{edge.y:F4},{edge.z:F4},{l.x:F4},{l.z:F4},{r.x:F4},{r.z:F4}"));
                    lastL = l; lastR = r;
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(dir, $"{frame:D3}.jpg"), tex.EncodeToJPG(94));
                    Destroy(tex);
                }
            }
            Destroy(sample);
            // Release the capture texture on the render thread before terminating the QA player.
            yield return null;
            yield return new WaitForEndOfFrame();
            yield return null;
            Application.Quit();
        }
    }
}
