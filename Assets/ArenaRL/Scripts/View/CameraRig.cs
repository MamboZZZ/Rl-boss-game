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
        [Header("Keep follow cameras inside the arena (proposed)")]
        [Tooltip("The boom is shortened so the camera stays this far inside the arena wall (metres).")]
        public float wallMargin = 0.35f;
        [Tooltip("For each metre the boom is shortened, the camera rises this much, so it looks over the fighter.")]
        public float liftPerMeter = 0.3f;
        [Tooltip("When the boom is shortened, the camera tilts down until the followed fighter's centre is this many degrees below the screen centre (vertical field of view is 60°).")]
        public float fighterBelowCentre = 20f;
        [Tooltip("Steepest downward tilt allowed for that, in degrees.")]
        public float maxPitch = 75f;
        [Tooltip("With the colosseum off (forest clearing, D-031) the camera may go past the rope up to this radius: the ground is flat to 15 m and nothing inside 12 m is taller than 1.6 m (lanterns 10.2 m, bushes 10-14 m). In the player's camera only the boom shortens there; no lift or tilt.")]
        public float openSceneryRadius = 12f;
        bool walled = true;                    // the colosseum is active: keep the camera inside its wall

        Camera cam;
        ArenaUI menu;
        int target = -1;                       // -1 overview, 0 fighter A, 1 fighter B
        CameraView kind = CameraView.ThirdPerson;
        float yawOff, pitchOff, zoom = 1f, overviewYaw, yawSmooth;
        bool hasYaw, wasRunning;
        float aimYaw, aimPitch;                // Player vs AI mouse look
        float shake, shakeT;
        Vector3 shakeDir = Vector3.up;
        Vector3 lastMouse;
        int fullMask;

        void Awake()
        {
            cam = GetComponent<Camera>();
            fullMask = cam.cullingMask;
        }

        void Start()
        {
            if (match != null) match.SetStarted += Configure;
            menu = match != null ? match.GetComponent<ArenaUI>() : null;
            walled = GameObject.Find("Colosseum") != null;   // Find returns active objects only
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

        void LateUpdate()
        {
            if (match == null || match.fighterA == null) return;
            float dt = Time.unscaledDeltaTime;
            bool paused = menu != null && menu.Paused;

            if (match.InMenu) { target = -1; overviewYaw += dt * 4f; Unlock(); }   // slow orbit behind the menu
            else if (PlayerMode) PlayerLook(paused);
            else { Unlock(); if (!paused) SpectatorInput(); }

            Place(dt);

            // Screen shake after hits (visual only): a damped swing along the hit direction instead of random jitter ([118]).
            if (shake > 0f)
            {
                shakeT += dt;
                float a = shake * shake;
                cam.transform.position += shakeDir * (a * 0.45f * Mathf.Cos(shakeT * Mathf.PI * 2f * 14f));
                shake = Mathf.MoveTowards(shake, 0f, dt * 2.5f);
            }
        }

        /// Called by ArenaEffects on hits (direction = the way the blow travels) and knock-outs (straight down).
        public void AddShake(float amount, Vector3 direction)
        {
            shake = Mathf.Clamp01(Mathf.Max(shake, amount * 2f));
            shakeDir = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.up;
            shakeT = 0f;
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

        void Place(float dt)
        {
            float k = 1f - Mathf.Exp(-10f * dt);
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
                cam.cullingMask = hide >= 0 ? fullMask & ~(1 << hide) : fullMask;
                cam.fieldOfView = 75f;
                float yawFp = mouse ? aimYaw : f.RenderRotation.eulerAngles.y + yawOff;
                float pitchFp = mouse ? aimPitch : 5f + pitchOff;
                cam.transform.position = fp + Vector3.up * 0.82f + Quaternion.Euler(0f, yawFp, 0f) * Vector3.forward * 0.15f;
                cam.transform.rotation = Quaternion.Euler(pitchFp, yawFp, 0f);
                return;
            }

            cam.cullingMask = fullMask;
            cam.fieldOfView = 60f;
            Vector3 pivot = fp + Vector3.up * followHeight;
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
            if (mouse)
            {
                // Over the shoulder; the screen centre looks where the fighter will face. Near the wall the boom is shorter
                // and the camera tilts down (yaw unchanged, so the aim stays the same) to keep the fighter in frame.
                var r = Quaternion.Euler(followPitch * 0.5f + aimPitch, aimYaw, 0f);
                // In the open forest only the boom shortens and the mouse keeps the pitch, as Cinemachine's third-person rig
                // pulls the camera in front of obstacles ([150]); lift and tilt stay for the colosseum wall.
                Vector3 mp = KeepInArena(pivot, pivot + r * new Vector3(shoulderOffset, 0f, -followDistance * zoom), out float cutM, walled);
                cam.transform.position = mp;
                cam.transform.rotation = walled ? KeepFighterInFrame(r, mp, fp, cutM) : r;
                return;
            }

            // AI vs AI follow camera: looks past the fighter at the opponent.
            Vector3 toOpp = o.RenderPosition - fp; toOpp.y = 0f;
            float baseYaw = toOpp.sqrMagnitude > 0.09f ? Quaternion.LookRotation(toOpp).eulerAngles.y : (hasYaw ? yawSmooth : f.RenderRotation.eulerAngles.y);
            yawSmooth = hasYaw ? Mathf.LerpAngle(yawSmooth, baseYaw, k) : baseYaw;
            hasYaw = true;

            float yaw = yawSmooth + yawOff;
            float pitchDeg = Mathf.Clamp(followPitch + pitchOff, -10f, 75f);
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            Vector3 camPos = pivot + Quaternion.Euler(pitchDeg, yaw, 0f) * new Vector3(0f, 0f, -followDistance * zoom) + right * shoulderOffset;
            camPos = KeepInArena(pivot, camPos, out float cut);
            Vector3 ahead = pivot + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 2.5f + right * (shoulderOffset * 0.5f);
            cam.transform.position = camPos;
            cam.transform.rotation = KeepFighterInFrame(Quaternion.LookRotation(ahead - camPos), camPos, fp, cut);
        }

        // ---------- keep the camera inside the arena (plain geometry; the colosseum decor has no colliders) ----------

        float ArenaLimit() => walled ? Mathf.Max(0.5f, match.config.arenaRadius - wallMargin) : Mathf.Max(match.config.arenaRadius, openSceneryRadius);

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// The arena is a circle around the origin. If `want` lies outside it (seen from above), the camera is moved back
        /// along the line pivot -> want to where that line meets the circle, and lifted a little for each metre removed.
        /// Solves |pivot.xz + s * d.xz| = R for the s in (0, 1] where the line leaves the circle.
        Vector3 KeepInArena(Vector3 pivot, Vector3 want) => KeepInArena(pivot, want, out _);

        /// cut = the part of the boom that was removed, 0 (none) .. 1 (all of it).
        Vector3 KeepInArena(Vector3 pivot, Vector3 want, out float cut, bool lift = true)
        {
            cut = 0f;
            float R = ArenaLimit();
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
