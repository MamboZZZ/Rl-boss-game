using UnityEngine;

namespace ArenaRL
{
    public partial class FighterView
    {
        float guardAngle, guardDraw;
        int breaksAtDraw;
        Vector3 braceHand;
        Quaternion braceTurn;
        float braceWeight, braceAge;
        bool braceSet, braceBroken;

        // Let a held guard start to come back up as the stagger clip settles.
        // Only a confirmed block can stop the cut or start its rebound.
        static float BraceReadiness(Fighter actor)
        {
            if (actor.State==CombatState.Blocking) return 1;
            if (actor.State!=CombatState.Staggered || actor.CurrentAction.combat!=Combat.Block) return 0;
            return Range(actor.RenderProgress,.72f,.98f);
        }

        // Only the visible motion responds to the raised sword. The actual
        // block and break are still supplied by the simultaneous combat step.
        void PrepareContact(bool start, bool lift, bool touching, float dt)
        {
            if (start)
            {
                guardAngle=guardDraw=0;
                breaksAtDraw=f.GuardBreaks;
            }
            if (!lift && (!touching || previousAction==CombatState.Active)) return;
            var other=f.Opponent;
            if (!other) return;
            Vector3 line=other.RenderPosition-f.RenderPosition;
            line.y=0;
            float gap=line.magnitude;
            float ready=BraceReadiness(other);
            bool raised=lift ? ready>0 && gap<=f.config.attackRange
                && Vector3.Angle(interp.forward,line)<=.5f*f.config.attackConeDegrees
                && Vector3.Angle(other.RenderRotation*Vector3.forward,-line)<=.5f*f.config.blockConeDegrees
                : turnedAside || f.GuardBreaks>breaksAtDraw;
            float angle=raised ? Mathf.Atan2(.29f,Mathf.Max(.82f,gap))*Mathf.Rad2Deg : 0;
            float draw=raised ? .148f*(1-Range(gap,.87f,1.42f)) : 0;
            guardAngle=lift ? Mathf.MoveTowards(guardAngle,angle*ready,dt*190) : angle;
            guardDraw=lift ? Mathf.MoveTowards(guardDraw,draw*ready,dt*1.49f) : draw;
        }

        // Stage the brace while a cut is being wound up. At contact use the
        // actual blade after arm constraints, including near both range limits.
        void CatchLine(bool contact, out Vector3 root, out Vector3 tip)
        {
            if (contact)
            {
                tip=SwordTip.position;
                root=Vector3.Lerp(SwordBase.position,tip,.15f);
                return;
            }
            var pose=Arc(strikes[strokeIndex],0,f.AttackIsHeavy ? 21 : 16);
            var basis=interp.rotation*pose.blade;
            tip=interp.TransformPoint(pose.hand)+basis*gripFromEdge*edgeFromWrist;
            root=tip-basis*Vector3.forward*(.85f*Vector3.Distance(SwordBase.position,SwordTip.position));
        }

        void BraceFor(FighterView attacker,bool contact)
        {
            attacker.CatchLine(contact,out var root,out var tip);
            var line=attacker.interp.position-interp.position;
            line.y=0;
            float gap=line.magnitude;
            Vector3 toward=gap>.05f ? line/gap : interp.forward;
            float standOff=Mathf.Lerp(.23f,.41f,Range(gap,.86f,1.49f));
            var span=tip-root;
            float along=Vector3.Dot(span,toward);
            float t=Mathf.Abs(along)<.01f ? .5f :
                Mathf.Clamp((standOff-Vector3.Dot(root-interp.position,toward))/along,.02f,.95f);
            var meet=root+span*t;
            var incoming=strikes[attacker.strokeIndex];
            float slope=incoming.slope;
            // The flat waist sweep meets a more upright guard than the other cuts.
            float lift=(slope>40 ? 19 : attacker.strokeIndex==2 ? 56 : slope<0 ? 22 : 41)*Mathf.Deg2Rad;
            var across=Vector3.Cross(toward,Vector3.up)*incoming.side;
            var path=across*Mathf.Cos(lift)+Vector3.up*Mathf.Sin(lift);
            Vector3 aim=(path+toward*Mathf.Lerp(-.21f,.18f,Range(gap,.87f,1.42f))).normalized;
            var turn=Quaternion.FromToRotation(SwordTip.position-SwordBase.position,aim)*gripR.rotation;
            float offset=Vector3.Distance(SwordBase.position,SwordTip.position)*.68f;
            var hand=meet+aim*offset-turn*edgeFromWrist;
            // Keep the grip on both palms. If a shoulder reaches its limit,
            // roll the edge about the constrained wrist to stay on the crossing.
            for(int i=0;i<4;i++)
            {
                var grip=turn*gripSpan;
                hand=Reach(gripR,Reach(gripL,hand+grip)-grip);
                var dir=turn*Quaternion.Inverse(gripFromEdge)*Vector3.forward;
                float length=Mathf.Clamp(Vector3.Dot(hand+turn*edgeFromWrist-meet,dir),.08f,offset+.07f);
                var pivot=turn*edgeFromWrist-dir*length;
                if(pivot.sqrMagnitude>.001f && (meet-hand).sqrMagnitude>.001f)
                    turn=Quaternion.FromToRotation(pivot,meet-hand)*turn;
            }
            braceHand=interp.InverseTransformPoint(hand);
            braceTurn=Quaternion.Inverse(interp.rotation)*turn;
        }

        internal void ReceiveBlade(FighterView attacker, bool contact, bool broken)
        {
            if (!arcBound || !attacker.arcBound || !f || !attacker.f || f.IsDead || MatchManager.Seeking ||
                f.IsAttacking || f.State==CombatState.Dodging)
            {
                braceWeight=0;
                braceSet=false;
                return;
            }
            float readiness=BraceReadiness(f);
            bool ready=readiness>0 && attacker.f.State==CombatState.Windup
                && attacker.guardAngle>0;
            if (contact || ready)
            {
                BraceFor(attacker,contact);
                braceSet=contact;
                braceBroken=broken;
                braceAge=0;
                float strength=Range(attacker.f.RenderProgress,.04f,.83f)*readiness;
                braceWeight=contact ? 1 : Mathf.MoveTowards(braceWeight,strength,Time.deltaTime*9);
            }
            else if (braceSet)
            {
                braceAge+=Time.deltaTime;
                braceWeight=1-Range(braceAge,.033f,braceBroken ? .155f : .207f);
                if (braceWeight<=0) braceSet=false;
            }
            else braceWeight=Mathf.MoveTowards(braceWeight,0,Time.deltaTime*10);
            if (braceWeight<.001f) return;
            var turn=Quaternion.Slerp(gripR.rotation,interp.rotation*braceTurn,braceWeight);
            var hand=Vector3.Lerp(gripR.position,interp.TransformPoint(braceHand),braceWeight);
            var span=turn*gripSpan;
            for(int i=0;i<4;i++) hand=Reach(gripR,Reach(gripL,hand+span)-span);
            BendArm(gripR,hand,turn);
            BendArm(gripL,hand+span,turn*gripTwist);
            // A counter starts with this final wrist pose, including the brace.
            SaveWrist();
            FitSleeves();
        }
    }
}
