using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ArenaRL
{
    /// Cameras for humans only (docs/game-plan.md §2). Nothing here touches game logic or what any brain observes.
    ///   Overview: high view that keeps both fighters in frame (AI vs AI default, menu backdrop).
    ///   Third-person: behind a fighter. Lock-on looks past it at the opponent; free follows the fighter's facing.
    ///   First-person: at head height; the fighter's own head and body are hidden from that camera.
    /// Player vs player: two cameras, left and right half of the screen, both lock-on, no mouse.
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
        [Header("Overview (proposed)")]
        public float overviewPitch = 52f;

        class View
        {
            public Camera cam;
            public int target = -1;            // -1 overview, 0 fighter A, 1 fighter B
            public CameraView kind = CameraView.ThirdPerson;
            public bool lockOn = true;
            public float yawOff, pitchOff, zoom = 1f, overviewYaw;
            public float yawSmooth; public bool hasYaw;
        }

        View vA, vB;
        ArenaUI menu;
        float shake;
        Vector3 lastMouse;
        int fullMask;

        void Awake()
        {
            var main = GetComponent<Camera>();
            fullMask = main.cullingMask;
            vA = new View { cam = main };
            var go = new GameObject("Camera_B");
            var camB = go.AddComponent<Camera>();
            camB.CopyFrom(main);
            camB.enabled = false;
            camB.GetUniversalAdditionalCameraData().renderPostProcessing = true;   // split-screen half gets the same look
            vB = new View { cam = camB, target = 1 };
        }

        void Start()
        {
            if (match != null) match.SetStarted += Configure;
            menu = match != null ? match.GetComponent<ArenaUI>() : null;
        }

        void Configure(GameSetup s)
        {
            vA.hasYaw = vB.hasYaw = false;
            vA.yawOff = vA.pitchOff = 0f; vA.zoom = 1f; vA.lockOn = true;
            vB.yawOff = vB.pitchOff = 0f; vB.zoom = 1f; vB.lockOn = true;
            switch (s.mode)
            {
                case GameMode.PvP:
                    vA.target = 0; vB.target = 1; vA.kind = vB.kind = s.view;
                    vA.cam.rect = new Rect(0f, 0f, 0.5f, 1f);
                    vB.cam.rect = new Rect(0.5f, 0f, 0.5f, 1f);
                    vB.cam.enabled = true;
                    break;
                case GameMode.PvAI:
                    vA.target = s.playerSide; vA.kind = s.view;
                    Single();
                    break;
                default:
                    vA.target = -1; vA.kind = CameraView.ThirdPerson;
                    Single();
                    break;
            }
        }

        /// For tools (AutoShot): follow a fighter (-1 = overview) with the main camera.
        public void Follow(int target, CameraView kind) { vA.target = target; vA.kind = kind; vA.hasYaw = false; }

        void Single()
        {
            vA.cam.rect = new Rect(0f, 0f, 1f, 1f);
            vB.cam.enabled = false;
        }

        void LateUpdate()
        {
            if (match == null || match.fighterA == null) return;
            float dt = Time.unscaledDeltaTime;
            if (match.InMenu) { vA.target = -1; Single(); vA.overviewYaw += dt * 4f; }   // slow orbit behind the menu
            else HandleInput();

            Place(vA, dt);
            if (vB.cam.enabled) Place(vB, dt);

            // Screen shake after hits (visual only), decays in about a quarter second.
            if (shake > 0f)
            {
                float a = shake * shake;
                vA.cam.transform.position += Random.insideUnitSphere * a * 0.6f;
                if (vB.cam.enabled) vB.cam.transform.position += Random.insideUnitSphere * a * 0.6f;
                shake = Mathf.MoveTowards(shake, 0f, dt * 2.5f);
            }
        }

        /// Called by ArenaEffects on hits and knock-outs.
        public void AddShake(float amount) => shake = Mathf.Clamp01(Mathf.Max(shake, amount * 2f));

        void HandleInput()
        {
            var mode = match.Setup != null ? match.Setup.mode : GameMode.PvAI;
            bool paused = menu != null && menu.Paused;
            if (mode == GameMode.PvP || paused) { lastMouse = Input.mousePosition; return; }

            if (mode == GameMode.PvAI)
            {
                if (Input.GetKeyDown(KeyCode.Tab))
                {
                    vA.lockOn = !vA.lockOn;
                    var pb = match.PlayerBrainOf(vA.target);
                    if (pb != null) pb.autoFace = vA.lockOn;      // free camera = the player turns with Q/E
                }
                if (Input.GetKeyDown(KeyCode.C)) vA.kind = vA.kind == CameraView.ThirdPerson ? CameraView.FirstPerson : CameraView.ThirdPerson;
            }
            else
            {
                if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.Keypad0)) vA.target = -1;
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)) { vA.target = 0; vA.hasYaw = false; }
                if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)) { vA.target = 1; vA.hasYaw = false; }
                if (Input.GetKeyDown(KeyCode.C) && vA.target >= 0) vA.kind = vA.kind == CameraView.ThirdPerson ? CameraView.FirstPerson : CameraView.ThirdPerson;
            }

            // Right mouse: orbit (overview keeps the angle; follow cameras spring back when released). Wheel: zoom.
            Vector3 m = Input.mousePosition, d = m - lastMouse; lastMouse = m;
            bool drag = Input.GetMouseButton(1) && !Input.GetMouseButtonDown(1);
            if (drag)
            {
                if (vA.target < 0) vA.overviewYaw += d.x * 0.25f;
                else vA.yawOff += d.x * 0.25f;
                vA.pitchOff = Mathf.Clamp(vA.pitchOff - d.y * 0.2f, -30f, 60f);
            }
            else if (vA.target >= 0)
            {
                float k = 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime);
                vA.yawOff = Mathf.Lerp(vA.yawOff, 0f, k);
                vA.pitchOff = Mathf.Lerp(vA.pitchOff, 0f, k);
            }
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f) vA.zoom = Mathf.Clamp(vA.zoom * (1f - wheel * 0.1f), 0.5f, 2f);
        }

        void Place(View v, float dt)
        {
            var cam = v.cam;
            float k = 1f - Mathf.Exp(-10f * dt);
            if (v.target < 0)
            {
                cam.cullingMask = fullMask;
                cam.fieldOfView = 60f;
                Vector3 a = match.fighterA.transform.position, b = match.fighterB.transform.position;
                Vector3 look = (a + b) * 0.25f; look.y = 0f;                    // halfway between the fighters' midpoint and the centre
                float sep = Vector3.Distance(a, b);
                float dist = Mathf.Clamp((9f + sep * 0.8f) * v.zoom, 6f, 26f);
                float pitch = Mathf.Clamp(overviewPitch + v.pitchOff, 20f, 85f);
                Vector3 pos = look + Quaternion.Euler(pitch, v.overviewYaw, 0f) * new Vector3(0f, 0f, -dist);
                cam.transform.position = Vector3.Lerp(cam.transform.position, pos, k);
                cam.transform.rotation = Quaternion.LookRotation(look - cam.transform.position);
                return;
            }

            var f = v.target == 0 ? match.fighterA : match.fighterB;
            var o = f.Opponent != null ? f.Opponent : (v.target == 0 ? match.fighterB : match.fighterA);
            int hide = v.target == 0 ? hideLayerA : hideLayerB;

            if (v.kind == CameraView.FirstPerson)
            {
                cam.cullingMask = hide >= 0 ? fullMask & ~(1 << hide) : fullMask;
                cam.fieldOfView = 75f;
                cam.transform.position = f.transform.position + Vector3.up * 0.82f + f.transform.forward * 0.15f;
                cam.transform.rotation = Quaternion.Euler(5f + v.pitchOff, f.transform.eulerAngles.y + v.yawOff, 0f);
                return;
            }

            cam.cullingMask = fullMask;
            cam.fieldOfView = 60f;
            Vector3 toOpp = o.transform.position - f.transform.position; toOpp.y = 0f;
            float baseYaw = v.lockOn && toOpp.sqrMagnitude > 0.09f
                ? Quaternion.LookRotation(toOpp).eulerAngles.y
                : (v.lockOn && v.hasYaw ? v.yawSmooth : f.transform.eulerAngles.y);
            v.yawSmooth = v.hasYaw ? Mathf.LerpAngle(v.yawSmooth, baseYaw, k) : baseYaw;
            v.hasYaw = true;

            float yaw = v.yawSmooth + v.yawOff;
            float pitchDeg = Mathf.Clamp(followPitch + v.pitchOff, -10f, 75f);
            Vector3 pivot = f.transform.position + Vector3.up * followHeight;
            Vector3 right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            Vector3 camPos = pivot + Quaternion.Euler(pitchDeg, yaw, 0f) * new Vector3(0f, 0f, -followDistance * v.zoom) + right * shoulderOffset;
            Vector3 ahead = pivot + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 2.5f + right * (shoulderOffset * 0.5f);
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation(ahead - camPos);
        }
    }
}
