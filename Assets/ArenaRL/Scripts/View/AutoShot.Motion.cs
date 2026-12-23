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

        // Also exercise both body culling layers when reviewing a change to gloves or weapons.
        IEnumerator FirstPersonStudy(MatchManager match, CameraRig rig)
        {
            foreach (int side in new[] { 0,1 })
            {
                Stage(match, 1.84f, false, 66);
                var actor = side == 0 ? match.fighterA : match.fighterB;
                var other = side == 0 ? match.fighterB : match.fighterA;
                string team = side == 0 ? "blue_" : "red_";
                rig.Follow(side,CameraView.FirstPerson);
                for (int n=0; n<48; ++n) yield return null;
                yield return Shot(team+"ready");
                other.Brain = new ScriptBrain(match.config,Combat.None,true);
                actor.Brain = new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.None,Combat.Heavy));
                for (int n=0; n<50; ++n)
                {
                    if (n==7) actor.Brain = new HoldBrain(FighterAction.Idle);
                    if (n==9 || n==14 || n==19 || n==24 || n==33) yield return Shot(team+n);
                    yield return null;
                }
                rig.Follow(side,CameraView.ThirdPerson);
                for (int n=0; n<12; ++n) yield return null;
                yield return Shot(team+"returned");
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

        // -motionReview <new folder> -fieldReel. Unobstructed turntable, footwork and
        // blade contact footage from the actual player, with the match clock unchanged.
        IEnumerator FieldReel(MatchManager match, CameraRig rig)
        {
            Time.captureFramerate = 60;
            var cam = rig.GetComponent<Camera>();
            var ui = FindAnyObjectByType<UnityEngine.UIElements.UIDocument>();
            if (ui) ui.rootVisualElement.style.visibility = UnityEngine.UIElements.Visibility.Hidden;
            var eof = new WaitForEndOfFrame();
            int index=0;
            bool impacts = System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-impactStudy") >= 0;
            using var mix = new ReviewMix(folder);
            using var samples = new StreamWriter(Path.Combine(folder,"frames.csv"));
            samples.WriteLine("frame,scene,hits,blocks,breaks,hp,hip,tailDeg,hemDeg,cuffDeg,attacker,target,tipU,tipV,tipSide,tipHeight,tipReach,edgeX,edgeY,edgeZ,guardSide,guardHeight,guardReach,guardX,guardY,guardZ");
            bool kinetics = System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-kinetics") >= 0;
            var baked = kinetics ? new Mesh() : null;
            var vertices = kinetics ? new List<Vector3>() : null;
            BoneWeight[] skinWeights = null;
            Transform[] skinJoints = null;
            using var ground = kinetics ? new StreamWriter(Path.Combine(folder,"ground.csv")) : null;
            ground?.WriteLine("frame,hip,lowest,below1cm,below5cm,head,bladeY,joint");
            bool forms = System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-formsOnly") >= 0;
            bool angles = System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-anglesOnly") >= 0;
            using var contact = angles ? new StreamWriter(Path.Combine(folder,"target.csv")) : null;
            contact?.WriteLine("frame,scene,angle,distance,miss,bladeYaw,grip,combo,heavy,attacker,target,hits,blocks,breaks");
            var chapters = angles ? new[] { "left", "right", "blockLeft", "heavyRight", "cross", "late", "outside", "far", "evade" }
                : forms ? new[] { "combo", "pressure", "power" }
                : impacts ? new[] { "hit", "clash", "break", "fall" }
                : kinetics ? new[] { "gust", "step", "fall" }
                : new[] { "combo", "pressure", "power", "hit", "clash", "break", "duel", "fall",
                    "portrait", "outfit", "gust", "step" };
            foreach (var scene in chapters)
            {
                bool close = scene=="portrait";
                bool gear = scene=="outfit";
                bool gust = scene=="gust";
                bool step = scene=="step";
                bool fight = scene=="duel";
                bool form = scene=="combo" || scene=="power";
                bool chain = scene=="pressure";
                bool strong = scene=="power";
                bool block = scene=="clash";
                bool clean = scene=="hit";
                bool fall = scene=="fall";
                Stage(match, close || gear || step || gust || form ? 6f : fight ? 5.2f : 1.84f,false,66);
                var a=match.fighterA;
                var b=match.fighterB;
                float bearing=scene=="left" ? -39 : scene=="right" ? 43 : scene=="blockLeft" ? -41 :
                    scene=="heavyRight" ? 36 : scene=="cross" ? 21 : scene=="late" ? 58 :
                    scene=="outside" ? 51 : scene=="far" ? -27 : 0;
                bool linked=angles && (scene=="left" || scene=="right");
                if (angles)
                {
                    float gap=scene=="far" ? 2.28f : scene=="cross" || scene=="late" ? 1.56f : 1.84f;
                    var offset=Quaternion.Euler(0,66+bearing,0)*Vector3.forward*(.5f*gap);
                    a.ResetFighter(-offset,66);
                    b.ResetFighter(offset,246+bearing);
                }
                var actor=gear || clean || fall ? b : a;
                var leadView=a.GetComponent<FighterView>();
                var targetView=b.GetComponent<FighterView>();
                var fabric=close || gust || step || form || chain ? a.GetComponent<FighterView>() : targetView;
                Transform head=FindDeep(actor.transform,"Head");
                var facing=actor.transform.rotation;
                var handR=angles ? FindDeep(a.transform,"hand_r") : null;
                var handL=angles ? FindDeep(a.transform,"hand_l") : null;
                rig.Follow(0,CameraView.ThirdPerson);
                rig.enabled=fight || chain;
                rig.PortraitDepth(0);
                if (fall)
                {
                    // Let real attacks resolve so this shot includes the normal death
                    // clip, with no direct changes to HP, match rules or hit detection.
                    a.Brain=new ScriptBrain(match.config,Combat.Heavy,false);
                    int lead=0;
                    while (b.Hp>match.config.heavyDamage && lead++<900)
                    {
                        yield return eof;
                        mix.Frame(false);
                        yield return null;
                    }
                    a.Brain=new HoldBrain(FighterAction.Idle);
                    if (b.IsDead || b.Hp>match.config.heavyDamage)
                        throw new System.InvalidOperationException("Could not stage a normal finishing hit");
                }
                for(int n=0;n<(fall ? 110 : 50);n++)
                {
                    yield return eof;
                    mix.Frame(false);
                    yield return null;
                }
                bool stopped=false;
                int frames=angles ? (linked ? 246 : 96) : form ? (strong ? 180 : 282) : chain ? 258 : close || gear ? 192 : step ? 132 : fight ? 288 : fall ? 168 : 144;
                for (int n=0;n<frames;++n)
                {
                    if (angles)
                    {
                        if (n==2 && (scene=="blockLeft" || scene=="heavyRight"))
                            b.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.None,Combat.Block));
                        if (n==12)
                            a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.None,
                                scene=="heavyRight" ? Combat.Heavy : Combat.Attack));
                        if (n==19 && scene=="cross" || n==27 && scene=="late")
                            b.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.Right,Turn.None,Combat.None));
                        if (n==24 && scene=="evade")
                            b.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.Left,Turn.None,Combat.Dodge));
                        if (n==36 && (scene=="cross" || scene=="late" || scene=="evade"))
                            b.Brain=new HoldBrain(FighterAction.Idle);
                        if (!stopped && (linked ? a.LightAttacks>=4 : n==21))
                        {
                            a.Brain=new HoldBrain(FighterAction.Idle);
                            stopped=true;
                        }
                    }
                    if (form || chain)
                    {
                        if (n==16) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.None,
                            strong ? Combat.Heavy : Combat.Attack));
                        if (!stopped && (strong ? a.HeavyAttacks>=2 : a.LightAttacks>=4))
                        {
                            a.Brain=new HoldBrain(FighterAction.Idle);
                            stopped=true;
                        }
                    }
                    if (gust)
                    {
                        if (n==14) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.Right,Combat.None));
                        if (n==27) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.Left,Turn.None,Combat.Dodge));
                        if (n==37) a.Brain=new HoldBrain(FighterAction.Idle);
                        if (n==84) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.Left,Combat.None));
                        if (n==98) a.Brain=new HoldBrain(FighterAction.Idle);
                    }
                    if (step)
                    {
                        if (n==10) a.Brain=new HoldBrain(new FighterAction(Move.Forward,Strafe.None,Turn.None,Combat.None));
                        if (n==41) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.Right,Turn.None,Combat.Dodge));
                        if (n==51) a.Brain=new HoldBrain(FighterAction.Idle);
                    }
                    if (fight || block || clean || fall || scene=="break")
                    {
                        if (n==4 && !clean && !fall) b.Brain=new ScriptBrain(match.config,Combat.None,true);
                        if (n==16 && fight) a.Brain=new ScriptBrain(match.config,Combat.Attack,false,true);
                        if (n==159 && fight) a.Brain=new ScriptBrain(match.config,Combat.Heavy,false);
                        if (n==33 && !fight) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.None,
                            block || clean ? Combat.Attack : Combat.Heavy));
                        if (n==46 && !fight) a.Brain=new HoldBrain(FighterAction.Idle);
                    }
                    if (angles)
                    {
                        float u=Mathf.SmoothStep(0,1,n/(frames-1f));
                        float angle=bearing+Mathf.Lerp(113,147,u)*(bearing<0 ? -1 : 1);
                        var centre=(a.RenderPosition+b.RenderPosition)*.5f+Vector3.up*.13f;
                        var offset=facing*Quaternion.Euler(0,angle,0)*new Vector3(0,1.87f-.88f*u,3.96f);
                        cam.fieldOfView=44;
                        cam.transform.position=centre+offset;
                        cam.transform.LookAt(centre);
                    }
                    else if (form)
                    {
                        float u=Mathf.SmoothStep(0,1,n/(frames-1f));
                        float rise=strong ? 1f : Mathf.SmoothStep(0,1,Mathf.InverseLerp(151,196,n));
                        float yaw=strong ? Mathf.Lerp(94,129,u) : Mathf.Lerp(16,-35,u);
                        var centre=a.RenderPosition+Vector3.up*(.16f+.24f*rise)+facing*Vector3.forward*.17f;
                        var offset=strong ? new Vector3(0,.87f,4.67f) : new Vector3(0,1.04f-.44f*u,4.09f+.63f*rise);
                        cam.fieldOfView=40+3.6f*rise;
                        cam.transform.position=centre+facing*Quaternion.Euler(0,yaw,0)*offset;
                        cam.transform.LookAt(centre);
                    }
                    else if (!fight && !chain)
                    {
                        float u=n/(frames-1f);
                        float yaw=close ? Mathf.Lerp(-37,27,u) : gear ? Mathf.Lerp(137,212,u) : gust ? Mathf.Lerp(224,148,u) :
                            step ? Mathf.Lerp(-101,-127,u) : clean ? Mathf.Lerp(44,71,u) :
                            fall ? Mathf.Lerp(-89,-114,u) : block ? Mathf.Lerp(66,101,u) : Mathf.Lerp(-95,-59,u);
                        float dist=close ? 1.25f+.29f*u : gear ? 3.02f+.55f*u : gust ? 1.79f+.27f*u : step ? 3.53f :
                            clean ? 2.24f+.55f*u : fall ? 3.85f+.39f*u : 3.33f;
                        var aim=close ? head.position+.076f*Vector3.up :
                            gear ? actor.RenderPosition+Vector3.up*(.35f-.34f*u) :
                            gust ? a.RenderPosition+Vector3.up*(.41f-.075f*u) :
                            step ? a.RenderPosition-Vector3.up*.08f :
                            clean ? b.RenderPosition+Vector3.up*.25f :
                            fall ? Vector3.Lerp((a.RenderPosition+b.RenderPosition)*.5f,targetView.HipPosition,.59f) :
                            (a.RenderPosition+b.RenderPosition)*.5f+Vector3.up*.06f;
                        cam.fieldOfView=close ? 23f : gear || gust ? 32 : 39;
                        var orbit=facing*Quaternion.Euler(0,yaw,0);
                        cam.transform.position=aim+orbit*new Vector3(0,close ? .026f : gear ? .13f : .24f,dist);
                        cam.transform.LookAt(aim);
                        if (close || gear || gust) rig.PortraitDepth(dist);
                    }
                    yield return eof;
                    mix.Frame(true);
                    var edge=leadView.SwordBase.position;
                    var point=leadView.SwordTip.position;
                    var uv=cam.WorldToViewportPoint(point);
                    var local=a.transform.InverseTransformPoint(point);
                    var along=a.transform.InverseTransformDirection(point-edge);
                    // Both sword segments use the same horizontal frame and world
                    // height. Measurements are taken after both wrist solves.
                    var guardTip=targetView.SwordTip.position;
                    var guardLocal=a.transform.InverseTransformPoint(guardTip);
                    var guardEdge=a.transform.InverseTransformDirection(guardTip-targetView.SwordBase.position);
                    samples.WriteLine(System.FormattableString.Invariant($"{index},{scene},{a.HitsLanded},{a.HitsBlocked},{a.GuardBreaks},{b.Hp:F1},{targetView.HipPosition.y:F4},{fabric.TailBend:F3},{fabric.HemBend:F3},{fabric.CuffBend:F3},{a.State},{b.State},{uv.x:F4},{uv.y:F4},{local.x:F4},{point.y:F4},{local.z:F4},{along.x:F4},{along.y:F4},{along.z:F4},{guardLocal.x:F4},{guardTip.y:F4},{guardLocal.z:F4},{guardEdge.x:F4},{guardEdge.y:F4},{guardEdge.z:F4}"));
                    if (angles)
                    {
                        // Horizontal distance from the finite, visible cutting
                        // segment to the target centreline. No collision queries.
                        var root=Vector3.Lerp(edge,point,.15f);
                        Vector3 Flat(Vector3 v)=>new Vector3(v.x,0,v.z);
                        var segment=Flat(point-root);
                        var offset=Flat(b.RenderPosition-root);
                        float fraction=Mathf.Clamp01(Vector3.Dot(segment,offset)/Mathf.Max(.0001f,segment.sqrMagnitude));
                        float miss=(offset-fraction*segment).magnitude;
                        var ray=Flat(b.RenderPosition-a.RenderPosition);
                        float yaw=Vector3.SignedAngle(a.transform.forward,ray,Vector3.up);
                        float swordYaw=Vector3.SignedAngle(a.transform.forward,Flat(point-a.RenderPosition),Vector3.up);
                        float span=(handR.position-handL.position).magnitude;
                        contact.WriteLine(System.FormattableString.Invariant($"{index},{scene},{yaw:F3},{ray.magnitude:F4},{miss:F4},{swordYaw:F3},{span:F4},{a.ComboStep},{(a.AttackIsHeavy?1:0)},{a.State},{b.State},{a.HitsLanded},{a.HitsBlocked},{a.GuardBreaks}"));
                    }
                    if (kinetics && fall && b.IsDead)
                    {
                        var skin = targetView.ActorSkin;
                        skin.BakeMesh(baked,true);
                        baked.GetVertices(vertices);
                        var relative = skin.transform.localToWorldMatrix;
                        skinWeights ??= skin.sharedMesh.boneWeights;
                        skinJoints ??= skin.bones;
                        int deepest = 0;
                        int vertex = 0;
                        float lowest = float.PositiveInfinity;
                        int slight = 0, deep = 0;
                        foreach (var v in vertices)
                        {
                            float y = relative.MultiplyPoint3x4(v).y;
                            if (y < lowest) { lowest = y; deepest = vertex; }
                            ++vertex;
                            if (y < -.01f) ++slight;
                            if (y < -.05f) ++deep;
                        }
                        string joint = skinJoints[skinWeights[deepest].boneIndex0].name;
                        ground.WriteLine(System.FormattableString.Invariant($"{index},{targetView.HipPosition.y:F4},{lowest:F4},{slight},{deep},{head.position.y:F4},{targetView.SwordTip.position.y:F4},{joint}"));
                    }
                    var tex=ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(folder,$"{index++:D4}.jpg"),tex.EncodeToJPG(96));
                    Destroy(tex);
                    yield return null;
                }
                if ((form || chain) && (strong ? a.HeavyAttacks!=2 : a.LightAttacks!=4))
                    throw new System.InvalidOperationException("Incomplete set of strokes in "+scene);
                if (fall && !b.IsDead) throw new System.InvalidOperationException("No KO in the finishing shot");
                Debug.Log($"[FieldReel] {scene} through {index-1}, blocked={a.HitsBlocked} breaks={a.GuardBreaks}");
            }
            if (baked) Destroy(baked);
            yield return eof;
            Application.Quit();
        }

        IEnumerator RecordMotion(MatchManager match, CameraRig rig)
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-fieldReel") >= 0)
            {
                yield return FieldReel(match,rig);
                yield break;
            }
            if (stills)
            {
                if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-firstPersonStudy") >= 0)
                {
                    yield return FirstPersonStudy(match, rig);
                    yield return null;
                    Application.Quit();
                    yield break;
                }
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
            bool cuts = System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-cutsOnly")>=0;
            bool behind = System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-cutsBehind")>=0;
            if (cuts)
            {
                cases.Clear();
                cases.AddRange(new[] { "duel", "parries", "cancel", "combo", "heavy", "pressure", "repeat", "redraw", "hit", "break" });
                var menu = FindAnyObjectByType<UnityEngine.UIElements.UIDocument>();
                if (menu) menu.rootVisualElement.style.visibility = UnityEngine.UIElements.Visibility.Hidden;
            }
            foreach (var key in cases)
            {
                bool combat = key == "guard" || key == "hit" || key == "break";
                bool duel = key == "duel";
                bool pressure = key=="pressure" || key=="parries";
                bool second = key=="repeat" || key=="redraw";
                Stage(match, combat || pressure ? 1.84f : duel ? 5.2f : 7f, false, 66);
                var a = match.fighterA;
                var b = match.fighterB;
                if (duel || pressure) rig.Follow(0, CameraView.ThirdPerson);
                else rig.Side(combat ? 1 : 0);
                if (cuts)
                {
                    rig.enabled = duel || combat || pressure;
                    if (!rig.enabled)
                    {
                        var cam = rig.GetComponent<Camera>();
                        var aim = a.RenderPosition+Vector3.up*.12f;
                        cam.fieldOfView = 45;
                        var offset = behind ? new Vector3(-1.49f,1.13f,-3.55f) : new Vector3(2.65f,1.38f,3.24f);
                        cam.transform.position = aim+Quaternion.Euler(0,66,0)*offset;
                        cam.transform.LookAt(aim);
                    }
                }
                var subject = combat ? b : a;
                var leftFoot = FindDeep(subject.transform, "foot_l");
                var handL = FindDeep(a.transform, "hand_l");
                var handR = FindDeep(a.transform, "hand_r");
                var neck = FindDeep(subject.transform, "neck_01");
                var pelvis = FindDeep(subject.transform, "pelvis");
                var blade = FindDeep(a.transform, "Katana");
                var rightFoot = FindDeep(subject.transform, "foot_r");
                var body = subject.GetComponent<FighterView>().ActorSkin;
                var soleL = new SoleTrace(body, leftFoot);
                var soleR = new SoleTrace(body, rightFoot);
                string dir = Path.Combine(folder, key);
                Directory.CreateDirectory(dir);
                using var fit = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-inspectRig") >= 0
                    ? new FitTrace(body, dir) : null;
                using var log = new StreamWriter(Path.Combine(dir, "pose.csv"));
                var tip = a.GetComponent<FighterView>().SwordTip;
                var springs = subject.GetComponent<FighterView>();
                log.WriteLine("frame,attacker,subject,leftY,rightY,leftStep,rightStep,soleY,speed,blocked,landed,breaks,grip,hipY,leanF,hipX,hipZ,bladeX,bladeY,bladeZ,footLX,footLZ,footRX,footRZ,soleL,soleR,travelL,travelR,phase,combo,heavy,renderX,renderZ,yaw,neckY,tipSide,tipHeight,tipReach,tailDeg,hemDeg,cuffDeg,shoulderYaw,stanceYaw,wristX,wristY,wristZ,attackPhase,stroke,sweep");
                for (int settle = 0; settle < 64; settle++) yield return null;
                Vector3 lastL = leftFoot.position, lastR = rightFoot.position;
                for (int frame = 0; frame < (duel || pressure || key == "combo" ? 144 : second || combat || key == "cutback" || key=="cancel" ? 96 : 60); frame++)
                {
                    if (key=="parries" && frame==1) b.Brain=new ScriptBrain(match.config,Combat.None,true);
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
                    else if (key=="cancel")
                    {
                        if (frame==6) a.Brain=new HoldBrain(new FighterAction(Move.Forward,Strafe.None,Turn.None,Combat.None));
                        if (frame==16) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.None,Combat.Heavy));
                        if (frame==23) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.Left,Turn.None,Combat.Dodge));
                        if (frame==33 || frame==63) a.Brain=new HoldBrain(FighterAction.Idle);
                        if (frame==58) a.Brain=new HoldBrain(new FighterAction(Move.None,Strafe.None,Turn.None,Combat.Attack));
                    }
                    else if (second)
                    {
                        if (frame==6 || frame==52) a.Brain = new HoldBrain(new FighterAction(Move.None,
                            Strafe.None,Turn.None,key=="redraw" ? Combat.Heavy : Combat.Attack));
                        if (frame==13 || frame==59) a.Brain = new HoldBrain(FighterAction.Idle);
                    }
                    else if (pressure || key == "combo" || key == "heavy")
                    {
                        if (frame == 6) a.Brain = new HoldBrain(new FighterAction(Move.None, Strafe.None, Turn.None,
                            key != "heavy" ? Combat.Attack : Combat.Heavy));
                        if (frame == (pressure ? 88 : key == "combo" ? 96 : 12)) a.Brain = new HoldBrain(FighterAction.Idle);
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
                    var point = a.transform.InverseTransformPoint(tip.position);
                    var av = a.GetComponent<FighterView>();
                    var upper = handR.parent.parent.position-handL.parent.parent.position;
                    var lower = rightFoot.parent.parent.position-leftFoot.parent.parent.position;
                    var shoulderYaw = Vector3.SignedAngle(a.transform.right, Vector3.ProjectOnPlane(upper,Vector3.up), Vector3.up);
                    var stanceYaw = Vector3.SignedAngle(subject.transform.right, Vector3.ProjectOnPlane(lower,Vector3.up), Vector3.up);
                    var wrist = a.transform.InverseTransformPoint(handR.position);
                    log.WriteLine(System.FormattableString.Invariant($"{frame},{a.State},{subject.State},{l.y:F4},{r.y:F4},{(l-lastL).magnitude:F4},{(r-lastR).magnitude:F4},{sole:F4},{subject.Velocity.magnitude:F3},{a.HitsBlocked},{a.HitsLanded},{a.GuardBreaks},{(handL.position-handR.position).magnitude:F4},{pelvis.position.y:F4},{axis.z:F4},{core.x:F4},{core.z:F4},{edge.x:F4},{edge.y:F4},{edge.z:F4},{l.x:F4},{l.z:F4},{r.x:F4},{r.z:F4},{soleL.Lowest:F5},{soleR.Lowest:F5},{slideL:F5},{slideR:F5},{subject.RenderProgress:F4},{a.ComboStep},{(a.AttackIsHeavy ? 1 : 0)},{subject.RenderPosition.x:F4},{subject.RenderPosition.z:F4},{subject.RenderRotation.eulerAngles.y:F3},{neck.position.y:F4},{point.x:F4},{tip.position.y:F4},{point.z:F4},{springs.TailBend:F3},{springs.HemBend:F3},{springs.CuffBend:F3},{shoulderYaw:F2},{stanceYaw:F2},{wrist.x:F3},{wrist.y:F3},{wrist.z:F3},{a.RenderProgress:F4},{av.CutIndex},{av.SweepWeight:F3}"));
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
