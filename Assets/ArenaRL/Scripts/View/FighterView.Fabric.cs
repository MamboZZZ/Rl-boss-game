using System;
using UnityEngine;

namespace ArenaRL
{
    public partial class FighterView
    {
        // Each spring works in the plane perpendicular to its rest direction.
        // Project back onto a sphere so no joint can stretch the skinned surface.
        sealed class LooseJoint
        {
            readonly Transform joint;
            readonly Quaternion bind;
            readonly Vector3 axis;
            readonly float length, frequency, damping, drag, limit;
            readonly Transform capsuleA, capsuleB;
            readonly float radius;
            Vector3 last, speed, offset, velocity;
            bool ready;
            internal float Angle { get; private set; }

            internal LooseJoint(Transform bone, Transform child, Vector3 end, float omega,
                float zeta, float inertia, float degrees, Transform a, Transform b, float clearance)
            {
                joint = bone;
                bind = joint.localRotation;
                var stem = child ? child.position-joint.position : end;
                length = Mathf.Max(.025f,stem.magnitude);
                axis = joint.InverseTransformDirection(stem.normalized);
                frequency = omega;
                damping = zeta;
                drag = inertia;
                limit = Mathf.Tan(degrees * Mathf.Deg2Rad);
                capsuleA = a;
                capsuleB = b;
                radius = clearance;
            }

            internal void Solve(float dt, Vector3 breeze, Vector3 hit, bool reset)
            {
                joint.localRotation = bind;
                Vector3 root = joint.position;
                Vector3 rest = joint.TransformDirection(axis);
                Vector3 guide = root + rest*length;
                if (!ready || reset || (guide-last).sqrMagnitude > 1f)
                {
                    ready = true;
                    speed = offset = velocity = Vector3.zero;
                    last = guide;
                }
                if (dt > .0001f)
                {
                    Vector3 travel = Vector3.ClampMagnitude((guide-last)/dt,13f);
                    // A change in speed of the support gives a velocity impulse, not a
                    // force repeated every frame. Cap it during a hard camera cut.
                    Vector3 tug = Vector3.ClampMagnitude((speed-travel)*(drag/length),11.5f);
                    velocity += Vector3.ProjectOnPlane(tug + hit*drag,rest);
                    speed = travel;
                    last = guide;
                    var wind = Vector3.ProjectOnPlane(breeze,rest);
                    int steps = Mathf.Clamp(Mathf.CeilToInt(dt*120f),1,16);
                    float h = Mathf.Min(.12f,dt)/steps;
                    float fade = Mathf.Exp(-2*damping*frequency*h);
                    for (int n=0;n<steps;n++)
                    {
                        velocity += (wind-offset) * (frequency*frequency*h);
                        velocity *= fade;
                        offset += velocity*h;
                    }
                    offset = Vector3.ProjectOnPlane(offset,rest);
                    velocity = Vector3.ProjectOnPlane(velocity,rest);
                    if (offset.sqrMagnitude > limit*limit)
                    {
                        offset = offset.normalized*limit;
                        if (Vector3.Dot(velocity,offset)>0) velocity = Vector3.ProjectOnPlane(velocity,offset);
                    }
                }

                Vector3 dir = (rest+offset).normalized;
                // A soft capsule keeps the ponytail behind the collar and the hem
                // outside the bent knee. No Physics queries or colliders are added.
                if (capsuleA && capsuleB)
                {
                    Vector3 point = root+dir*length;
                    Vector3 ab = capsuleB.position-capsuleA.position;
                    Vector3 from = point-capsuleA.position;
                    Vector3 delta = from-ab*Mathf.Clamp01(Vector3.Dot(ab,from)/Mathf.Max(.0001f,ab.sqrMagnitude));
                    if (delta.sqrMagnitude < radius*radius)
                    {
                        Vector3 push = delta.normalized*radius-delta;
                        dir = Vector3.RotateTowards(rest,(dir+push/length).normalized,Mathf.Atan(limit),0);
                        if (Vector3.Dot(velocity,delta)<0) velocity = Vector3.ProjectOnPlane(velocity,delta);
                    }
                }
                Angle = Vector3.Angle(rest,dir);
                joint.rotation = Quaternion.FromToRotation(rest,dir)*joint.rotation;
            }

            // On a fall, allow a strand or coat plate to fold past its usual
            // swing limit. Pivot at the stitch and spread the free end sideways.
            internal void OnFloor(float plane, Vector3 outward)
            {
                var dir = joint.TransformDirection(axis);
                float clearance = plane-joint.position.y;
                if (dir.y*length >= clearance) return;
                float y = Mathf.Clamp(clearance/length,-.999f,.999f);
                Vector3 across = new Vector3(dir.x,0,dir.z);
                across = (across+outward*(.47f*Mathf.Max(0,1-across.magnitude))).normalized;
                var flat = across*Mathf.Sqrt(1-y*y)+Vector3.up*y;
                joint.rotation = Quaternion.FromToRotation(dir,flat)*joint.rotation;
                if (velocity.y<0) velocity.y=0;
            }
        }

        LooseJoint[] loose;
        Vector3 clothKick;
        Vector3 lastAnchor;
        bool anchored;
        internal float TailBend => loose == null ? 0 : loose[2].Angle;
        internal float HemBend => loose == null ? 0 : Mathf.Max(loose[6].Angle,loose[11].Angle);
        internal float CuffBend => loose == null ? 0 : Mathf.Max(loose[7].Angle,loose[12].Angle);

        void BindLooseParts(Func<string,Transform> find)
        {
            loose = new LooseJoint[13];
            var collar = find("neck_01");
            Transform near = find("hair_tail_01"), mid = find("hair_tail_02"), end = find("hair_tail_03");
            loose[0] = new LooseJoint(near,mid,default,25f,.66f,.19f,15f,null,null,0);
            loose[1] = new LooseJoint(mid,end,default,21f,.56f,.24f,23f,kSpine3,collar,.188f);
            loose[2] = new LooseJoint(end,null,(end.position-mid.position)*1.15f,18f,.48f,.31f,32f,kSpine3,collar,.22f);
            for(int i=0;i<2;i++)
            {
                string side = i==0 ? "l" : "r";
                var foot = i==0 ? kFootL : kFootR;
                var calf = foot.parent;
                var outer = find("haori_front_"+side+"_01");
                var lip = find("haori_front_"+side+"_02");
                var panel = find("haori_side_"+side+"_01");
                var hem = find("haori_side_"+side+"_02");
                var sleeve = find("sleeve_"+side);
                int n = 3+i*5;
                loose[n] = new LooseJoint(outer,lip,default,29,.76f,.15f,10f,calf.parent,calf,.136f);
                loose[n+1] = new LooseJoint(lip,null,lip.position-outer.position,24,.66f,.21f,16f,calf,foot,.119f);
                loose[n+2] = new LooseJoint(panel,hem,default,24,.68f,.22f,15f,calf.parent,calf,.142f);
                loose[n+3] = new LooseJoint(hem,null,hem.position-panel.position,19,.59f,.29f,24f,calf.parent,calf,.143f);
                loose[n+4] = new LooseJoint(sleeve,null,find("lowerarm_"+side).position-sleeve.position,32,.67f,.16f,9,null,null,0);
            }
        }

        void LooseMotion(float dt)
        {
            if (loose == null) return;
            Vector3 p = interp.position;
            bool reset = !anchored || dt>.17f || (p-lastAnchor).sqrMagnitude>1.44f || MatchManager.Seeking;
            anchored = true;
            lastAnchor = p;
            float d = p.x*1.05f+p.z*.714f;
            float wind = ArenaPresentation.Current.wind;
            float pulse = .43f+.57f*Mathf.Sin(Time.time*1.72f-d)+.32f*Mathf.Sin(d*3.63f-Time.time*3.8f);
            Vector3 air = new Vector3(.87f,0,.49f)*(pulse*wind);
            Vector3 eddy = new Vector3(-.49f,0,.87f)*(.34f*Mathf.Sin(Time.time*3.33f+d)*wind);
            Vector3 kick = reset ? Vector3.zero : clothKick;
            clothKick = Vector3.zero;
            float floor = interp.position.y-1;
            for(int j=0;j<3;j++)
            {
                loose[j].Solve(dt,(air+eddy)*(.047f+j*.036f)+Vector3.down*.035f,kick,reset);
                if (f.IsDead) loose[j].OnFloor(floor+.088f+j*.026f,-interp.right);
            }
            for(int i=0;i<2;i++)
            {
                int n=3+i*5;
                float flick = Mathf.Sin(Time.time*4.5f-d+i*2.17f)*wind;
                Vector3 lift = Vector3.up*(.026f*Mathf.Abs(pulse)*wind);
                loose[n].Solve(dt,air*.021f,kick,reset);
                loose[n+1].Solve(dt,air*.067f+eddy*.039f+lift,kick,reset);
                loose[n+2].Solve(dt,(air+eddy)*.046f,kick,reset);
                if (f.IsDead) loose[n+2].OnFloor(floor+.171f,interp.right*(i==0 ? -1 : 1));
                loose[n+3].Solve(dt,(air+eddy)*.126f+lift+interp.right*(flick*.039f),kick,reset);
                if (f.IsDead) loose[n+3].OnFloor(floor+.188f,interp.right*(i==0 ? -1 : 1));
                loose[n+4].Solve(dt,(air+eddy)*.045f+Vector3.down*.03f,kick,reset);
            }
        }
    }
}
