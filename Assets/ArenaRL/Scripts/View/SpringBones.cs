using System.Collections.Generic;
using UnityEngine;

namespace ArenaRL
{
    /// Secondary motion for loose parts (view only): ponytail, sleeves and the lower haori panels drag behind the body and
    /// settle after it stops ("follow through and overlapping action", Lasseter 1987). Update rule: the Verlet reference
    /// implementation of the VRMC_springBone 1.0 spec (inertia with drag, stiffness back toward the animated direction,
    /// gravity, fixed bone length), applied on top of the clip pose every frame, with an angle limit so cloth does not swing
    /// into the legs. Run Step() after the pose is final (after the PlayableGraph and the pelvis fix). Values (proposed).
    public class SpringBones
    {
        class Joint
        {
            public Transform bone; public Vector3 axis; public float length;   // axis: local direction to the child (or tail)
            public Vector3 cur, prev; public bool init;
            public float stiffness, drag, gravity, maxAngle;
        }
        readonly List<Joint> joints = new List<Joint>();

        /// Adds a chain parent-first. tailLength: length past the last bone (it has no child), along its own axis.
        public void AddChain(Transform first, float stiffness, float drag, float gravity, float maxAngle, float tailLength)
        {
            for (var b = first; b != null;)
            {
                Transform child = b.childCount > 0 ? b.GetChild(0) : null;
                Vector3 axis; float len;
                if (child != null) { axis = child.localPosition.normalized; len = Vector3.Distance(b.position, child.position); }
                else
                {
                    // a leaf: continue in the direction from its parent to it, in its own local space
                    axis = b.parent != null ? Quaternion.Inverse(b.rotation) * (b.position - b.parent.position).normalized : Vector3.up;
                    len = tailLength;
                }
                if (axis.sqrMagnitude < 1e-6f) axis = Vector3.up;
                joints.Add(new Joint { bone = b, axis = axis, length = Mathf.Max(0.02f, len), stiffness = stiffness, drag = drag, gravity = gravity, maxAngle = maxAngle });
                b = child;
            }
        }

        public void Reset() { foreach (var j in joints) j.init = false; }

        public void Step(float dt)
        {
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, 1f / 30f);                            // a long frame (load, pause) must not throw the cloth
            foreach (var j in joints)
            {
                Transform b = j.bone;
                Vector3 animDir = b.rotation * j.axis;                 // where the clip pose points this frame (world)
                Vector3 head = b.position;
                Vector3 target = head + animDir * j.length;
                if (j.init && (target - j.cur).sqrMagnitude > 1f) j.init = false;   // teleport (new round): start again from the pose
                if (!j.init) { j.cur = j.prev = target; j.init = true; }
                Vector3 inertia = (j.cur - j.prev) * (1f - j.drag);
                Vector3 next = j.cur + inertia + animDir * (j.stiffness * dt) + Vector3.down * (j.gravity * dt);
                Vector3 dir = (next - head).normalized;
                float ang = Vector3.Angle(animDir, dir);
                if (ang > j.maxAngle) dir = Vector3.Slerp(animDir, dir, j.maxAngle / ang);
                next = head + dir * j.length;
                j.prev = j.cur; j.cur = next;
                b.rotation = Quaternion.FromToRotation(animDir, dir) * b.rotation;   // children follow, so the chain bends
            }
        }
    }
}
