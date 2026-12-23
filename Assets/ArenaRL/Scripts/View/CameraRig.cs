using UnityEngine;

namespace ArenaRL
{
    /// Cameras for humans only (docs/game-plan.md §2, D-021). Nothing here touches game logic or what any brain observes.
    ///   Player vs AI: mouse look, no lock-on. The mouse turns the camera and the player's fighter faces where it looks
    ///   (PlayerBrain.AimYaw). C switches third / first person, the wheel zooms.
    ///   AI vs AI: overview that keeps both fighters in frame (0), or behind fighter 1 / 2 looking at the opponent (1 / 2).
    ///   First-person: at head height; the fighter's own head and body are hidden from that camera.
    /// Fighters are followed at their interpolated render pose ([121], [122]), so the camera does not judder with the 50 Hz physics.
    public class CameraRig : MonoBehaviour
    {
        public MatchManager match;
        [Tooltip("Layers the FighterViews put their own body on, so a first-person camera can hide it.")]
        public int hideLayerA = -1, hideLayerB = -1;

        [Header("Third-person (proposed)")]
        public float followDistance = 5f;
        public float followHeight = 1.0f;      // pivot above the fighter's centre
        public float followPitch = 20f;
        public float shoulderOffset = 0.9f;    // camera sits right of the fighter, so the fighter does not hide the opponent
        [Header("Mouse look, Player vs AI (proposed)")]
        [Tooltip("Degrees per unit of the Input Manager's Mouse X / Y axis (0.1 per pixel by default).")]
        public float mouseSensitivity = 2f;
        public bool invertY;
        [Header("Overview (proposed)")]
        public float overviewPitch = 52f;
        [Header("Keep follow cameras inside the clearing (proposed)")]
        [Tooltip("For each metre the boom is shortened, the camera rises this much, so it looks over the fighter.")]
        public float liftPerMeter = 0.3f;
        [Tooltip("When the boom is shortened, the camera tilts down until the followed fighter's centre is this many degrees below the screen centre (vertical field of view is 60°).")]
        public float fighterBelowCentre = 20f;
        [Tooltip("Steepest downward tilt allowed for that, in degrees.")]
        public float maxPitch = 75f;
        [Tooltip("In the forest clearing (D-031) the camera may go past the rope up to this radius: the ground is flat to 15 m and nothing inside 12 m is taller than 1.6 m (lanterns 10.2 m, bushes 10-14 m). In the player's camera only the boom shortens there; no lift or tilt.")]
        public float openSceneryRadius = 12f;

        Camera cam;
        ArenaUI menu;
        int target = -1;                       // -1 overview, 0 fighter A, 1 fighter B
        CameraView kind = CameraView.ThirdPerson;
        float yawOff, pitchOff, zoom = 1f, overviewYaw, yawSmooth;
        bool hasYaw, wasRunning;
        float aimYaw, aimPitch;                // Player vs AI mouse look
        float shake, shakeT, punch;
        FighterView framedActor;
        float sweepRoom, sweepVelocity;
        Vector3 shakeDir = Vector3.up;
        Vector3 lastMouse;
        int fullMask;
        float standardNear;
        FighterView handOwner;

        void Awake()
        {
            cam = GetComponent<Camera>();
            fullMask = cam.cullingMask;
            standardNear = cam.nearClipPlane;
        }

        void FirstPersonHands(Fighter owner)
        {
            if (owner && handOwner && handOwner.gameObject == owner.gameObject) return;
            if (handOwner) handOwner.ShowHands(false);
            handOwner = owner ? owner.GetComponent<FighterView>() : null;
            if (handOwner) handOwner.ShowHands(true);
            cam.nearClipPlane = handOwner ? .088f : standardNear;
        }

        void OnDisable()
        {
            if (cam && handOwner) FirstPersonHands(null);
        }

        [HideInInspector] public Material forestMargin;
        [HideInInspector] public MeshFilter[] forestShapes;
        [HideInInspector] public Material[] forestSurfaces;
        [HideInInspector] public UnityEngine.Rendering.Universal.ScriptableRendererFeature ambientShadows;
        ArenaPresentation presentation;

        void OnDestroy()
        {
            presentation?.Dispose();
            if (menu && menu.Presentation == presentation) menu.Presentation = null;
        }

        void Start()
        {
            if (match != null) match.SetStarted += Configure;
            menu = match != null ? match.GetComponent<ArenaUI>() : null;
            if (match && match.useMenu && !Application.isBatchMode &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                presentation = new ArenaPresentation(forestMargin,ambientShadows,forestShapes,forestSurfaces);
                if (menu) menu.Presentation = presentation;
            }
        }

        bool PlayerMode => match.Setup != null && match.Setup.mode == GameMode.PvAI && !match.InMenu;

        void Configure(GameSetup s)
        {
            hasYaw = false; yawOff = pitchOff = 0f; zoom = 1f; wasRunning = false; side = false;
            if (s.mode == GameMode.PvAI) { target = s.playerSide; kind = s.view; }
            else { target = -1; kind = CameraView.ThirdPerson; }
        }

        /// For tools (AutoShot): follow a fighter (-1 = overview) with the camera.
        public void Follow(int t, CameraView k) { target = t; kind = k; hasYaw = false; side = false; }

        /// For tools (AutoShot): a side view of one fighter, so its pose is not hidden behind the other one.
        public void Side(int t) { target = t; kind = CameraView.ThirdPerson; side = true; }
        bool side;

        /// For tools (AutoShot): in Player vs AI, set the mouse aim (and so the camera and the player's facing) toward a
        /// point, as a player would turn to the opponent. Without it the aim stays at the spawn yaw and the AI can walk into
        /// the over-the-shoulder view from behind.
        public void AimAt(Vector3 worldPos)
        {
            if (target < 0) return;
            var f = target == 0 ? match.fighterA : match.fighterB;
            Vector3 d = worldPos - f.transform.position; d.y = 0f;
            if (d.sqrMagnitude > 1e-4f) aimYaw = Quaternion.LookRotation(d).eulerAngles.y;
            aimPitch = 0f;
        }

        void LateUpdate()
        {
            if (match == null || match.fighterA == null) return;
            float dt = Time.unscaledDeltaTime;
            bool paused = menu != null && menu.Paused;

            if (match.InMenu) { target = -1; overviewYaw += dt * 4f; Unlock(); }   // slow orbit behind the menu
            else if (PlayerMode) PlayerLook(paused);
            else { Unlock(); if (!paused) SpectatorInput(); }

            if (!match.InMenu) PortraitDepth(0);
            Place(dt);

            // Screen shake after hits (visual only): a damped swing along the hit direction instead of random jitter ([118]).
            if (shake > 0f)
            {
                shakeT += dt;
                float a = shake * shake;
                float kick = Mathf.Cos(shakeT * Mathf.PI * 2f * 7.5f);
                float rise = Mathf.Sin(shakeT * Mathf.PI * 2f * 5f);
                float amount = kind == CameraView.FirstPerson ? .35f : 1f;
                cam.transform.position += amount*a*(shakeDir*(.24f*kick)+Vector3.up*(.07f*rise));
                shake = Mathf.MoveTowards(shake, 0f, dt * 2.1f);
            }
            // A short push of the lens towards the blow, at most about 1.6 degrees and gone in 0.15 s (proposed).
            // Place() sets the field of view again on every frame, so nothing can add up.
            if (punch > 0f)
            {
                if (!match.InMenu) cam.fieldOfView -= (PlayerMode && kind == CameraView.FirstPerson ? 2.4f : 5.2f) * punch;
                punch = Mathf.MoveTowards(punch, 0f, dt * 1.9f);
            }
        }

        /// Called by ArenaEffects on hits (direction = the way the blow travels) and knock-outs (straight down).
        public void AddShake(float amount, Vector3 direction)
        {
            shake = Mathf.Clamp01(Mathf.Max(shake, amount * 2f));
            shakeDir = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.up;
            shakeT = 0f;
            punch = Mathf.Max(punch, Mathf.Min(amount, .31f));
        }

        void PlayerLook(bool paused)
        {
            var f = target == 0 ? match.fighterA : match.fighterB;
            var pb = match.PlayerBrainOf(target);
            // A new match starts looking the way the player's fighter was spawned.
            if (match.Running && !wasRunning) { aimYaw = f.transform.eulerAngles.y; aimPitch = 0f; }
            wasRunning = match.Running;

            bool look = !paused && !match.SetOver;
            Cursor.lockState = look ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !look;
            if (look)
            {
                aimYaw = Mathf.Repeat(aimYaw + Input.GetAxisRaw("Mouse X") * mouseSensitivity, 360f);
                float dy = Input.GetAxisRaw("Mouse Y") * mouseSensitivity * (invertY ? 1f : -1f);
                aimPitch = Mathf.Clamp(aimPitch + dy, -30f, 45f);
                float wheel = Input.mouseScrollDelta.y;
                if (wheel != 0f) zoom = Mathf.Clamp(zoom * (1f - wheel * 0.1f), 0.5f, 2f);
                if (Input.GetKeyDown(KeyCode.C)) kind = kind == CameraView.ThirdPerson ? CameraView.FirstPerson : CameraView.ThirdPerson;
            }
            if (pb != null)
            {
                pb.autoFace = false;
                if (match.Running) pb.AimYaw = aimYaw;
                if (look) pb.Latch();
            }
        }

        static void Unlock()
        {
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void SpectatorInput()
        {
            if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0)) target = -1;
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) { target = 0; hasYaw = false; }
            if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) { target = 1; hasYaw = false; }
            if (Input.GetKeyDown(KeyCode.C) && target >= 0) kind = kind == CameraView.ThirdPerson ? CameraView.FirstPerson : CameraView.ThirdPerson;

            // Right mouse: orbit (overview keeps the angle; follow cameras spring back when released). Wheel: zoom.
            Vector3 m = Input.mousePosition, d = m - lastMouse; lastMouse = m;
            bool drag = Input.GetMouseButton(1) && !Input.GetMouseButtonDown(1);
            if (drag)
            {
                if (target < 0) overviewYaw += d.x * 0.25f;
                else yawOff += d.x * 0.25f;
                pitchOff = Mathf.Clamp(pitchOff - d.y * 0.2f, -30f, 60f);
            }
            else if (target >= 0)
            {
                float k = 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime);
                yawOff = Mathf.Lerp(yawOff, 0f, k);
                pitchOff = Mathf.Lerp(pitchOff, 0f, k);
            }
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f) zoom = Mathf.Clamp(zoom * (1f - wheel * 0.1f), 0.5f, 2f);
        }

        // This lens is restricted to the menu and opt-in portrait recordings.
        UnityEngine.Rendering.Volume portraitLens;
        UnityEngine.Rendering.Universal.DepthOfField portraitFocus;
        internal void PortraitDepth(float distance)
        {
            if (distance <= 0 || ArenaPresentation.Current.lens == 0)
            {
                if (portraitLens && portraitLens.enabled) portraitLens.enabled = false;
                return;
            }
            if (!portraitLens)
            {
                var go = new GameObject("Menu focus");
                go.transform.SetParent(transform, false);
                portraitLens = go.AddComponent<UnityEngine.Rendering.Volume>();
                portraitLens.priority = 110;
                portraitLens.isGlobal = true;
                portraitFocus = portraitLens.profile.Add<UnityEngine.Rendering.Universal.DepthOfField>(true);
                portraitFocus.mode.Override(UnityEngine.Rendering.Universal.DepthOfFieldMode.Bokeh);
                portraitFocus.focalLength.Override(77f);
                portraitFocus.aperture.Override(2.4f);
                portraitFocus.bladeCount.Override(8);
            }
            portraitFocus.focusDistance.Override(Mathf.Max(.35f, distance - .07f));
            if (!portraitLens.enabled) portraitLens.enabled = true;
        }

        FighterView previewBlue, previewRed;
        void FrameMenu()
        {
            cam.cullingMask = fullMask;
            int preview = menu ? menu.Preview : -1;
            if (preview == 2)
            {
                // A fixed repeatable view of the same fighters. No new match is started.
                PortraitDepth(0);
                var a = match.fighterA.RenderPosition;
                var b = match.fighterB.RenderPosition;
                var midpoint = (a+b)*.5f;
                var along = (b-a).normalized;
                if (along.sqrMagnitude < .1f) along = Vector3.forward;
                var across = Vector3.Cross(Vector3.up,along).normalized;
                var eye = midpoint - along*4.8f + across*6.3f + Vector3.up*1.98f;
                var targetPoint = midpoint + Vector3.up*.28f;
                cam.fieldOfView = 40f;
                var right = Quaternion.LookRotation(targetPoint-eye)*Vector3.right;
                cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(targetPoint-eye-right*2.02f));
                return;
            }
            bool portrait = preview >= 0 ? preview == 0 : !menu || menu.ShowPortrait;
            bool red = menu && menu.PreviewRed;
            var fighter = red ? match.fighterB : match.fighterA;
            if (!previewBlue) previewBlue = match.fighterA.GetComponent<FighterView>();
            if (!previewRed) previewRed = match.fighterB.GetComponent<FighterView>();
            var view = red ? previewRed : previewBlue;
            var head = view ? view.PortraitAnchor : null;
            bool inspecting = menu && preview < 0 && menu.Inspecting;
            int other = red ? hideLayerA : hideLayerB;
            if (other >= 0 && hideLayerA != hideLayerB) cam.cullingMask = fullMask & ~(1 << other);
            var focus = portrait && head ? head.position + Vector3.up * .061f :
                fighter.RenderPosition + Vector3.up * (portrait ? .68f : -.102f);
            float sway = preview >= 0 ? 0 : Mathf.Sin(overviewYaw * Mathf.Deg2Rad * 2.1f);
            float azimuth = portrait ? -47.5f + 5.5f*sway : -36f + 7f*sway;
            // In a manual orbit the neck stays neutral. Compensate the 11 degree
            // idle turn when entering that view and rotate around the face.
            if (menu) menu.DefaultInspectionYaw = azimuth + (portrait ? 11f : 0f);
            if (inspecting)
            {
                azimuth = menu.InspectionAngles.x;
                if (portrait) focus += fighter.transform.forward*.038f;
                else focus += Vector3.up*(.9f*Mathf.Max(0,1-menu.InspectionZoom));
            }
            var arm = fighter.transform.rotation * Quaternion.Euler(0,azimuth,0);
            float distance = (portrait ? 1.27f : 3.98f) * (inspecting ? menu.InspectionZoom : 1f);
            cam.fieldOfView = portrait ? 20.75f : 33f;
            float width = distance * Mathf.Tan(.5f * Mathf.Deg2Rad * cam.fieldOfView) * 2 * cam.aspect;
            var offset = arm * Vector3.right * width * Mathf.Clamp(.36f / cam.aspect, .14f, .244f);
            float tilt = inspecting ? menu.InspectionAngles.y * Mathf.Deg2Rad : Mathf.Atan2(portrait ? .047f : .16f,distance);
            var position = focus + arm * new Vector3(0, Mathf.Sin(tilt)*distance, Mathf.Cos(tilt)*distance);
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus + offset - position));
            if (view && portrait && !inspecting) view.PortraitLook(position);
            PortraitDepth(distance);
        }

        void Place(float dt)
        {
            if (handOwner && (match.InMenu || target < 0 || kind != CameraView.FirstPerson))
                FirstPersonHands(null);
            float k = 1f - Mathf.Exp(-10f * dt);
            if (match.InMenu)
            {
                FrameMenu();
                return;
            }
            if (target < 0)
            {
                cam.cullingMask = fullMask;
                cam.fieldOfView = 60f;
                Vector3 a = match.fighterA.RenderPosition, b = match.fighterB.RenderPosition;
                Vector3 look = (a + b) * 0.25f; look.y = 0f;                    // halfway between the fighters' midpoint and the centre
                float sep = Vector3.Distance(a, b);
                float dist = Mathf.Clamp((9f + sep * 0.8f) * zoom, 6f, 26f);
                float pitch = Mathf.Clamp(overviewPitch + pitchOff, 20f, 85f);
                Vector3 pos = look + Quaternion.Euler(pitch, overviewYaw, 0f) * new Vector3(0f, 0f, -dist);
                cam.transform.position = Vector3.Lerp(cam.transform.position, pos, k);
                cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position);
                return;
            }

            var f = target == 0 ? match.fighterA : match.fighterB;
            var o = f.Opponent != null ? f.Opponent : (target == 0 ? match.fighterB : match.fighterA);
            int hide = target == 0 ? hideLayerA : hideLayerB;
            Vector3 fp = f.RenderPosition;
            bool mouse = PlayerMode;

            if (kind == CameraView.FirstPerson)
            {
                if (hide >= 0) FirstPersonHands(f);
                cam.cullingMask = hide >= 0 ? fullMask & ~(1 << hide) : fullMask;
                cam.fieldOfView = 75f;
                float yawFp = mouse ? aimYaw : f.RenderRotation.eulerAngles.y + yawOff;
                float pitchFp = mouse ? aimPitch : 5f + pitchOff;
                // The eyes sit below the top of the tied hair. Keep the grip in the
                // lower frame without changing the player's aim or the combat facing.
                cam.transform.position = fp + Vector3.up * .486f - Quaternion.Euler(0f, yawFp, 0f) * Vector3.forward * .091f;
                cam.transform.rotation = Quaternion.Euler(pitchFp, yawFp, 0f);
                return;
            }

            cam.cullingMask = fullMask;
            cam.fieldOfView = 60f;
            // Lower the horizon and frame the feet at neutral zoom. Side/first-person retain the review optics.
            if (!side)
            {
                // Ease out over a whole cut, with enough room to see both ends.
                // Lock the aim and leave the first-person lens untouched.
                if (!framedActor || framedActor.gameObject!=f.gameObject || MatchManager.Seeking)
                {
                    framedActor=f.GetComponent<FighterView>();
                    sweepRoom=sweepVelocity=0;
                }
                float room=framedActor ? framedActor.SweepWeight*(f.AttackIsHeavy ? 1.19f : 1) : 0;
                if (dt>0 && Time.timeScale>0)
                    sweepRoom=Mathf.SmoothDamp(sweepRoom,room,ref sweepVelocity,room>sweepRoom ? .12f : .28f,8,dt);
                cam.fieldOfView = 46f+1.4f*sweepRoom;
            }
            Vector3 pivot = fp + Vector3.up * (followHeight - .73f);
            if (side)
            {
                // Screenshot side view: from the fighter's right (sword side) if that spot is inside the arena, else from
                // whichever side is nearer the arena centre; then kept inside the wall like the follow cameras.
                Vector3 r = f.RenderRotation * Vector3.right;
                float lim = ArenaLimit();
                Vector3 pr = Flat(fp + r * 4.5f), pl = Flat(fp - r * 4.5f);
                Vector3 off = pr.magnitude <= lim || pr.sqrMagnitude <= pl.sqrMagnitude ? r : -r;
                Vector3 sp = fp + Vector3.up * 0.4f;
                cam.transform.position = KeepInArena(sp, sp + off * 4.5f);
                cam.transform.rotation = Quaternion.LookRotation(fp + Vector3.up * 0.1f - cam.transform.position);
                return;
            }
            // Aim is still driven by the mouse. Only the camera is displaced, looking
            // across the player's aim line at a fixed distance, with no opponent lock.
            float yaw, pitchDeg;
            if (mouse)
            {
                yaw = aimYaw;
                pitchDeg = followPitch * .64f + aimPitch;
            }
            else
            {
                var toOpp = Flat(o.RenderPosition - fp);
                float baseYaw = toOpp.sqrMagnitude > .09f ? Quaternion.LookRotation(toOpp).eulerAngles.y
                    : (hasYaw ? yawSmooth : f.RenderRotation.eulerAngles.y);
                yawSmooth = hasYaw ? Mathf.LerpAngle(yawSmooth, baseYaw, k) : baseYaw;
                hasYaw = true;
                yaw = yawSmooth + yawOff;
                pitchDeg = Mathf.Clamp(followPitch * .72f + pitchOff, -10f, 75f);
            }

            var aim = Quaternion.Euler(pitchDeg, yaw, 0);
            float distance = followDistance * zoom;
            var desired = pivot + aim * new Vector3(shoulderOffset * 3.25f * zoom, 0, -distance * .755f - .265f * sweepRoom * zoom);
            // Lift as the boom crosses the perimeter so that the foreground rope drops
            // below the feet. The mouse still controls yaw and pitch at the wall.
            float nearRope = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(6.2f, match.config.arenaRadius, Flat(fp).magnitude));
            float behindRope = Mathf.InverseLerp(8.4f, 10.6f, Flat(desired).magnitude);
            float lift = nearRope * behindRope;
            desired.y += 3.35f * lift;
            var camPos = KeepInArena(pivot, desired, out float cut, false);
            // The boom can shorten next to the perimeter. Give it a little extra field
            // of view there, while retaining the wheel's full manual zoom in open space.
            cam.fieldOfView += 21f * cut + 3f * lift;
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation(pivot + aim * Vector3.forward * 1.86f - camPos);
        }

        // ---------- keep the camera inside the clearing (plain geometry; the forest decor has no colliders) ----------

        float ArenaLimit() => Mathf.Max(match.config.arenaRadius, openSceneryRadius);

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// The arena is a circle around the origin. If `want` lies outside it (seen from above), the camera is moved back
        /// along the line pivot -> want to where that line meets the circle, and lifted a little for each metre removed.
        /// Solves |pivot.xz + s * d.xz| = R for the s in (0, 1] where the line leaves the circle.
        Vector3 KeepInArena(Vector3 pivot, Vector3 want) => KeepInArena(pivot, want, out _);

        /// cut = the part of the boom that was removed, 0 (none) .. 1 (all of it).
        Vector3 KeepInArena(Vector3 pivot, Vector3 want, out float cut, bool lift = true)
        {
            cut = 0f;
            float R = Mathf.Min(ArenaLimit(), 10.85f);
            if (Flat(want).sqrMagnitude <= R * R) return want;
            Vector3 d = want - pivot;
            float a = d.x * d.x + d.z * d.z;
            float b = 2f * (pivot.x * d.x + pivot.z * d.z);
            float c = pivot.x * pivot.x + pivot.z * pivot.z - R * R;
            if (a < 1e-6f || c >= 0f) return want;        // straight up/down, or the pivot itself is outside: leave it
            float s = Mathf.Clamp01((-b + Mathf.Sqrt(b * b - 4f * a * c)) / (2f * a));
            cut = 1f - s;
            Vector3 p = pivot + d * s;
            if (lift) p.y += cut * d.magnitude * liftPerMeter;
            return p;
        }

        /// After the boom was shortened and lifted, the followed fighter can drop below the bottom of the picture (QA shot
        /// 7_wall_follow_blue, v22). Tilt the camera down, keeping its yaw, until the fighter's centre is `fighterBelowCentre`
        /// degrees below the screen centre; never steeper than `maxPitch`. Blends in over the first 20% of shortening, so
        /// nothing jumps when the camera first touches the wall. Unchanged when the boom was not shortened.
        Quaternion KeepFighterInFrame(Quaternion rot, Vector3 camPos, Vector3 fighter, float cut)
        {
            if (cut <= 0f) return rot;
            Vector3 e = rot.eulerAngles;
            float pitch = Mathf.DeltaAngle(0f, e.x), yaw = e.y;
            Vector3 to = fighter - camPos;
            float down = Mathf.Atan2(-to.y, Mathf.Max(0.05f, Flat(to).magnitude)) * Mathf.Rad2Deg;   // + = fighter below camera
            float need = Mathf.Min(maxPitch, Mathf.Max(pitch, down - fighterBelowCentre));
            return Quaternion.Euler(Mathf.Lerp(pitch, need, Mathf.Clamp01(cut / 0.2f)), yaw, 0f);
        }
    }
}
