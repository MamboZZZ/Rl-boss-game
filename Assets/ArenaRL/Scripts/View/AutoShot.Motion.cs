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

        // Optional QA for the actual post-IK pose. Binary little-endian triangle groups followed by
        // frame numbers and deformed mesh-local XYZ positions. No extra mesh bake or live game writes.
        sealed class FitTrace : System.IDisposable
        {
            readonly List<int> vertices = new List<int>();
            readonly BinaryWriter writer;

            public FitTrace(SkinnedMeshRenderer skin, string output)
            {
                var weights = skin.sharedMesh.boneWeights;
                var bones = skin.bones;
                var kind = new int[bones.Length];
                for (int i=0; i<bones.Length; i++)
                {
                    var name = bones[i].name;
                    if (name == "tress_l") kind[i] = 5;
                    if (name == "tress_r") kind[i] = 6;
                    if (name.StartsWith("upperarm_")) kind[i] = 1;
                    if (name.StartsWith("lowerarm_") || name.StartsWith("hand_") || name.StartsWith("thumb_")
                        || name.StartsWith("index_") || name.StartsWith("middle_") || name.StartsWith("pinky_")
                        || name.StartsWith("ring_")) kind[i] = 2;
                }
                int Region(int i)
                {
                    var w=weights[i];
                    int id=kind[w.boneIndex0];
                    if (w.weight1>.15f) id=Mathf.Max(id,kind[w.boneIndex1]);
                    if (w.weight2>.15f) id=Mathf.Max(id,kind[w.boneIndex2]);
                    return id;
                }
                var groups=new List<int>[7];
                for (int j=0;j<groups.Length;j++) groups[j]=new List<int>();
                var mats=skin.sharedMaterials;
                var lookup=new Dictionary<int,int>();
                for (int j=0; j<skin.sharedMesh.subMeshCount;j++)
                {
                    var mat=mats[j].name;
                    int id=mat.StartsWith("R10_Visage") ? 0 : mat.StartsWith("R10_Iris") ? 3 :
                        mat.StartsWith("R10_Fringe") ? 4 : mat.StartsWith("R10_Mane") ? -2 : -1;
                    if (id==-1 && !mat.StartsWith("R8_Craft") && !mat.StartsWith("Armor_Brocade")) continue;
                    var indexes=skin.sharedMesh.GetTriangles(j);
                    for (int k=0;k<indexes.Length;k+=3)
                    {
                        int part=id<0 ? Mathf.Max(Region(indexes[k]),Mathf.Max(Region(indexes[k+1]),Region(indexes[k+2]))) : id;
                        if (id==-1 && part==0) continue;
                        if (id==-2 || id==4)
                        {
                            int lockId=Mathf.Min(Region(indexes[k]),Mathf.Min(Region(indexes[k+1]),Region(indexes[k+2])));
                            if (lockId>=5) part=lockId;
                            else if (id==-2) continue;
                        }
                        for (int n=0;n<3;n++)
                        {
                            int v=indexes[k+n];
                            if (!lookup.TryGetValue(v,out int local))
                            {
                                local=vertices.Count;
                                lookup.Add(v,local);
                                vertices.Add(v);
                            }
                            groups[part].Add(local);
                        }
                    }
                }
                writer=new BinaryWriter(new FileStream(Path.Combine(output,"fit.bin"),FileMode.CreateNew));
                writer.Write(vertices.Count);
                foreach (var tris in groups)
                {
                    writer.Write(tris.Count);
                    foreach (int index in tris) writer.Write(index);
                }
            }

            public void Frame(int frame, List<Vector3> deformed)
            {
                if (frame%3!=0) return;
                writer.Write(frame);
                foreach (int index in vertices)
                {
                    var p=deformed[index];
                    writer.Write(p.x); writer.Write(p.y); writer.Write(p.z);
                }
            }
            public void Dispose() => writer.Dispose();
        }

        // Offline only. Track the same skinned sole vertices on consecutive frames in world space.
        // Both samples must be within 15 mm of the floor. -1 means no continuous contact to measure.
        sealed class SoleTrace
        {
            readonly List<int> indices = new List<int>();
            readonly Vector3[] previous;
            bool primed;
            public float Lowest { get; private set; }

            public SoleTrace(SkinnedMeshRenderer skin, Transform foot)
            {
                var bones = skin.bones;
                var weights = skin.sharedMesh.boneWeights;
                for (int i = 0; i < weights.Length; i++)
                {
                    var bone = bones[weights[i].boneIndex0];
                    if (bone && bone.IsChildOf(foot)) indices.Add(i);
                }
                if (indices.Count == 0) throw new System.InvalidOperationException("Missing boot vertices");
                previous = new Vector3[indices.Count];
            }

            public float Displacement(List<Vector3> vertices, Matrix4x4 matrix)
            {
                int count = 0;
                float sum = 0;
                Lowest = float.PositiveInfinity;
                for (int i = 0; i < indices.Count; i++)
                {
                    Vector3 p = matrix.MultiplyPoint3x4(vertices[indices[i]]);
                    Lowest = Mathf.Min(Lowest, p.y);
                    Vector3 last = previous[i];
                    previous[i] = p;
                    if (!primed || p.y > .015f || last.y > .015f) continue;
                    Vector3 delta = p - last;
                    sum += delta.x * delta.x + delta.z * delta.z;
                    count++;
                }
                primed = true;
                return count == 0 ? -1f : Mathf.Sqrt(sum / count);
            }
        }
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

        IEnumerator PortraitStudy(MatchManager match, CameraRig rig)
        {
            bool sequence = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-portraitFrames") >= 0;
            for (int j = 0; j < 24; j++) yield return null;
            yield return Shot("menu");
            Stage(match, 5f, false, 66);
            var cam = rig.GetComponent<Camera>();
            rig.enabled = false;
            var document = FindAnyObjectByType<UnityEngine.UIElements.UIDocument>();
            if (document) document.rootVisualElement.style.visibility = UnityEngine.UIElements.Visibility.Hidden;
            var end = new WaitForEndOfFrame();
            for (int j = 0; j < 30; j++) yield return null;
            foreach (var subject in new[] { match.fighterA, match.fighterB })
            {
                var key = subject == match.fighterA ? "blue" : "red";
                var t = subject.transform;
                var head = FindDeep(t, "Head");
                void Frame(float yaw, float distance, float ly)
                {
                    var rotation = t.rotation * Quaternion.Euler(0,yaw,0);
                    var look = head.position + Vector3.up * ly;
                    cam.fieldOfView = 24f;
                    cam.transform.position = look + rotation * new Vector3(0, .038f, distance);
                    cam.transform.LookAt(look);
                    rig.PortraitDepth(distance);
                }
                int n = 0;
                foreach (float yaw in new[] { 1f, -32f, 41f, 78f, -90f, 150f })
                {
                    Frame(yaw, 1.12f, .082f);
                    yield return null;
                    yield return Shot(key + "_" + n++);
                }
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-likenessStudy") >= 0)
                {
                    var view = subject.GetComponent<FighterView>();
                    // Head angle, lens elevation and roll are independent of the actor's bones.
                    var samples = new[] {
                        ("rest", 3.6f, .042f, -3.5f, 0f, 0f),
                        ("inhale", 3.6f, .042f, -3.5f, 1f, 0f),
                        ("up", -38f, -.23f, 14.2f, 0f, 0f),
                        ("profile", -83f, .016f, 1f, 0f, 1f),
                        ("three", -32f, .038f, 0f, 0f, 0f)
                    };
                    foreach (var pose in samples)
                    {
                        view.SampleFace(pose.Item5,pose.Item6);
                        yield return null;
                        var pivot = head.position + Vector3.up * .078f + t.forward * .067f;
                        var rot = t.rotation * Quaternion.Euler(0,pose.Item2,0);
                        cam.fieldOfView = 22.78f;
                        cam.transform.position = pivot + rot * new Vector3(0,pose.Item3,1.05f);
                        cam.transform.rotation = Quaternion.LookRotation(pivot-cam.transform.position)
                            * Quaternion.Euler(0,0,pose.Item4);
                        rig.PortraitDepth(1.116f);
                        yield return null;
                        yield return Shot(key+"_"+pose.Item1);
                    }
                    view.SampleFace();
                }
                if (!sequence) continue;
                string dir = Path.Combine(folder,key);
                Directory.CreateDirectory(dir);
                for (int frame = 0; frame < 150; frame++)
                {
                    float u = frame/149f;
                    float yaw = Mathf.SmoothStep(-52f, 58f, u);
                    float pull = Mathf.SmoothStep(0,1, Mathf.InverseLerp(.54f,1f,u));
                    Frame(yaw, 1.15f + 1.3f*pull, .087f - .224f*pull);
                    yield return end;
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(dir, $"{frame:D3}.jpg"), tex.EncodeToJPG(96));
                    Destroy(tex);
                }
            }
            yield return null;
            yield return end;
        }

        IEnumerator RecordMotion(MatchManager match, CameraRig rig)
        {
            if (stills)
            {
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-inspectionStudy") >= 0)
                {
                    yield return InspectMenu(match);
                    yield break;
                }
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-pictureStudy") >= 0)
                {
                    yield return PictureStudy(match, rig);
                    yield break;
                }
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-portraitStudy") >= 0)
                {
                    yield return PortraitStudy(match, rig);
                    yield return null;
                    Application.Quit();
                    yield break;
                }
                yield return Stills(match, rig);
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-reviewBots") >= 0) yield return CheckSelections(match);
                yield return null;
                Application.Quit();
                yield break;
            }
            var end = new WaitForEndOfFrame();
            var sample = new Mesh();
            var verts = new List<Vector3>();
            var cases = new List<string> { "guard", "hit", "break", "run", "dodge", "walk", "duel", "strafe", "reverse", "turn" };
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-extendedMotion") >= 0)
                cases.AddRange(new[] { "combo", "heavy", "sidestep", "cutback", "backstep" });
            foreach (var key in cases)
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
                var soleL = new SoleTrace(body, leftFoot);
                var soleR = new SoleTrace(body, rightFoot);
                string dir = Path.Combine(folder, key);
                Directory.CreateDirectory(dir);
                using var fit = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-inspectRig") >= 0
                    ? new FitTrace(body, dir) : null;
                using var log = new StreamWriter(Path.Combine(dir, "pose.csv"));
                log.WriteLine("frame,attacker,subject,leftY,rightY,leftStep,rightStep,soleY,speed,blocked,landed,breaks,grip,hipY,leanF,hipX,hipZ,bladeX,bladeY,bladeZ,footLX,footLZ,footRX,footRZ,soleL,soleR,travelL,travelR,phase,combo,heavy,renderX,renderZ,yaw,neckY");
                for (int settle = 0; settle < 64; settle++) yield return null;
                Vector3 lastL = leftFoot.position, lastR = rightFoot.position;
                for (int frame = 0; frame < (duel || key == "combo" ? 144 : combat || key == "cutback" ? 96 : 60); frame++)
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
                    else if (key == "combo" || key == "heavy")
                    {
                        if (frame == 6) a.Brain = new HoldBrain(new FighterAction(Move.None, Strafe.None, Turn.None,
                            key == "combo" ? Combat.Attack : Combat.Heavy));
                        if (frame == (key == "combo" ? 96 : 12)) a.Brain = new HoldBrain(FighterAction.Idle);
                    }
                    else if (key == "sidestep" || key == "backstep")
                    {
                        if (frame == 6) a.Brain = new HoldBrain(new FighterAction(key == "backstep" ? Move.Back : Move.None,
                            key == "sidestep" ? Strafe.Right : Strafe.None, Turn.None, Combat.Dodge));
                        if (frame == 12) a.Brain = new HoldBrain(FighterAction.Idle);
                    }
                    else if (key == "cutback")
                    {
                        if (frame == 6 || frame == 24) a.Brain = new HoldBrain(new FighterAction(
                            frame == 6 ? Move.Forward : Move.Back, Strafe.None, Turn.None, Combat.None));
                        if (frame == 42 || frame == 57) a.Brain = new HoldBrain(new FighterAction(Move.None,
                            frame == 42 ? Strafe.Left : Strafe.Right, Turn.None, Combat.None));
                        if (frame == 69) a.Brain = new HoldBrain(FighterAction.Idle);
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
                    fit?.Frame(frame, verts);
                    var matrix = body.transform.localToWorldMatrix;
                    float sole = float.PositiveInfinity;
                    foreach (var v in verts) sole = Mathf.Min(sole, matrix.MultiplyPoint3x4(v).y);
                    if (frame == 0)
                    {
                        float top = float.NegativeInfinity;
                        foreach (var v in verts) top = Mathf.Max(top, matrix.MultiplyPoint3x4(v).y);
                        Debug.Log($"[Review] {key} scale={body.transform.lossyScale} sole={sole} top={top} foot={l.y:F3}");
                    }
                    float slideL = soleL.Displacement(verts, matrix);
                    float slideR = soleR.Displacement(verts, matrix);
                    var core = subject.transform.InverseTransformPoint(pelvis.position);
                    var axis = subject.transform.InverseTransformVector(neck.position - pelvis.position);
                    var edge = a.transform.InverseTransformPoint(blade.position);
                    log.WriteLine(System.FormattableString.Invariant($"{frame},{a.State},{subject.State},{l.y:F4},{r.y:F4},{(l-lastL).magnitude:F4},{(r-lastR).magnitude:F4},{sole:F4},{subject.Velocity.magnitude:F3},{a.HitsBlocked},{a.HitsLanded},{a.GuardBreaks},{(handL.position-handR.position).magnitude:F4},{pelvis.position.y:F4},{axis.z:F4},{core.x:F4},{core.z:F4},{edge.x:F4},{edge.y:F4},{edge.z:F4},{l.x:F4},{l.z:F4},{r.x:F4},{r.z:F4},{soleL.Lowest:F5},{soleR.Lowest:F5},{slideL:F5},{slideR:F5},{subject.RenderProgress:F4},{a.ComboStep},{(a.AttackIsHeavy ? 1 : 0)},{subject.RenderPosition.x:F4},{subject.RenderPosition.z:F4},{subject.RenderRotation.eulerAngles.y:F3},{neck.position.y:F4}"));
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
