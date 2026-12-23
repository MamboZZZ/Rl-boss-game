using UnityEngine;

namespace ArenaRL
{
    public partial class FighterView
    {
        // Render-only sword choreography. The normal action graph still supplies
        // the stance, fingers, breathing and transitions. Each stroke has a plane
        // and two independent angles on either side of the real contact tick.
        readonly struct Stroke
        {
            internal readonly float side, slope, draw, exit, meet, elevation, reach, stance, carry;
            internal Stroke(float side, float slope, float draw, float exit, float meet,
                float elevation, float reach, float stance, float carry)
            {
                this.side=side; this.slope=slope; this.draw=draw; this.exit=exit;
                this.meet=meet; this.elevation=elevation; this.reach=reach;
                this.stance=stance; this.carry=carry;
            }
        }

        static readonly Stroke[] strikes = {
            // Steep cut from the right shoulder, flat return from the left, waist sweep that rises, reverse high cleave.
            // The player's camera stands behind the right shoulder. With slopes of 28, -29 and 4 the first two cuts lay in
            // the plane of its view and showed as one and the same thin line. These four cross its screen at about
            // 50, 10, -5 and -50 degrees (computed from the camera placement in CameraRig; the values are proposed).
            new Stroke( 1,  50, 116, 118, 1.41f,  9, 1.73f, .219f, 72),
            new Stroke(-1, -17, 109, 117, 1.32f,  6, 1.74f, .204f, 81),
            new Stroke( 1,  -6, 126, 138, 1.20f,  5, 1.77f, .242f, 88),
            new Stroke(-1,  53, 129, 122, 1.52f, 13, 1.82f, .282f, 51),
            // Long raised heavy, alternate low opener and a shoulder-led heavy.
            new Stroke( 1,  66, 143, 124, 1.57f, 15, 1.86f, .320f, 56),
            new Stroke( 1, -13, 113, 123, 1.28f,  6, 1.72f, .20f,  72),
            new Stroke( 1,  42, 139, 133, 1.49f, 12, 1.84f, .295f, 51)
        };

        static int StrokeFor(Fighter attacker)
        {
            if (attacker.AttackIsHeavy) return attacker.HeavyAttacks%2==0 ? 6 : 4;
            int index=Mathf.Clamp(attacker.ComboStep,0,3);
            return index==0 && attacker.LightAttacks%2==0 ? 5 : index;
        }

        // Available to the receiver as soon as the simulation reports a hit,
        // even when its own view is evaluated before the attacking actor.
        internal static Vector3 CuttingDirection(Fighter attacker)
        {
            var cut=strikes[StrokeFor(attacker)];
            float rad=cut.slope*Mathf.Deg2Rad;
            var tangent=new Vector3(-cut.side*Mathf.Cos(rad),-Mathf.Sin(rad),0);
            var view=attacker.GetComponent<FighterView>();
            float angle=view ? view.cutBearing : 0;
            return attacker.RenderRotation*Quaternion.AngleAxis(angle,Vector3.up)
                * Quaternion.AngleAxis(-cut.elevation,Vector3.right)*tangent;
        }

        // Swing and twist are separate. Interpolating the wrists directly can
        // make the tip dive under a guard when the knuckles roll to the other side.
        static Quaternion EdgeBlend(Quaternion from, Quaternion to, float t)
        {
            if (t<=0) return from;
            if (t>=1) return to;
            var swing=Quaternion.FromToRotation(from*Vector3.forward,to*Vector3.forward);
            var twist=Quaternion.Inverse(swing*from)*to;
            return Quaternion.Slerp(Quaternion.identity,swing,t)*from*Quaternion.Slerp(Quaternion.identity,twist,t);
        }

        struct CutPose
        {
            public Quaternion blade;
            public Vector3 hand;
            public float chest, pelvis, lean, bank, weight;
            public static CutPose Blend(CutPose a, CutPose b, float t) => new CutPose {
                blade = EdgeBlend(a.blade,b.blade,t),
                hand = Vector3.Lerp(a.hand,b.hand,t),
                chest = Mathf.Lerp(a.chest,b.chest,t),
                pelvis = Mathf.Lerp(a.pelvis,b.pelvis,t),
                lean = Mathf.Lerp(a.lean,b.lean,t),
                bank = Mathf.Lerp(a.bank,b.bank,t),
                weight = Mathf.Lerp(a.weight,b.weight,t)
            };
        }

        CutPose edgePose, priorCut;
        Quaternion gripFromEdge;
        Vector3 edgeFromWrist;
        float cutWeight, entryWeight, cutBearing, launchBearing, reachBias, launchReach, contactClock;
        int strokeIndex;
        CombatState previousAction;
        bool arcBound, hadContact, savedGrip, drawFromGrip;
        Vector3 priorHand, startHand;
        Quaternion priorWrist, startWrist;

        // The ordinary locomotion pose lags by one physics sample. Damage is
        // resolved on entry to Active, so that lag would skip the fastest part
        // of a cut. Recover this step's fractional progress for the sword only.
        static float ReleasePoint(int cut) => cut<0 ? .51f : cut==3 ? .505f : cut==0 ? .46f : .39f;
        int CutTicks(CombatState state)
        {
            var cfg=f.config;
            bool heavy=f.AttackIsHeavy;
            int step=f.ComboStep;
            float duration=state==CombatState.Windup ? (heavy ? cfg.heavyWindup : cfg.LightWindup(step))
                : state==CombatState.Active ? (heavy ? cfg.heavyActive : cfg.LightActive(step))
                : heavy ? cfg.heavyRecovery : cfg.LightRecovery(step)+(hadContact ? 0 : cfg.missRecoveryExtra);
            return cfg.Steps(duration);
        }

        float BladeClock(CombatState state, float delayed)
        {
            if (state!=CombatState.Windup && state!=CombatState.Active && state!=CombatState.Recovery) return delayed;
            int ticks=CutTicks(state);
            // The phase stays at contact through hit stop. The wrists absorb the
            // shock separately. One tick less is left to finish this phase.
            if (state==CombatState.Active && hadContact)
                return Mathf.Clamp01(delayed*ticks/Mathf.Max(1,ticks-1));
            float a=f.RenderAlpha, current=f.StateProgress;
            if (a>=1) return delayed;
            // The opening strike has randomized wind-up. Read the observed
            // increment when available so we don't need the combat RNG.
            float increment=state==CombatState.Windup && current>0 && a<.999f
                ? (current-delayed)/(1-a) : 1f/ticks;
            return Mathf.Clamp01(current+increment*a);
        }

        void SaveWrist()
        {
            savedGrip = gripBound && !resetFeet && !MatchManager.Seeking;
            if (!savedGrip) return;
            priorHand=interp.InverseTransformPoint(gripR.position);
            priorWrist=Quaternion.Inverse(interp.rotation)*gripR.rotation;
        }
        internal float SweepSide => cutWeight*edgePose.weight;
        internal float SweepWeight => cutWeight;
        internal int CutIndex => strokeIndex;

        void CalibrateEdge()
        {
            if (!gripBound || !SwordBase || !SwordTip) return;
            var dir = SwordTip.position - SwordBase.position;
            if (dir.sqrMagnitude < .25f) return;
            var frame = Quaternion.LookRotation(dir,Vector3.up);
            gripFromEdge = Quaternion.Inverse(frame)*gripR.rotation;
            edgeFromWrist = Quaternion.Inverse(gripR.rotation)*(SwordTip.position-gripR.position);
            arcBound = true;
        }

        // Project a possible meeting point while loading the shoulders. This is
        // only a pose in actor space. Never rotate either fighter or modify aim,
        // hit tests, targeting, timing or movement. No tracking during a dodge.
        void ReadLine(bool starting, bool contact, float progress, float dt)
        {
            if (starting) cutBearing=launchBearing=reachBias=launchReach=0;
            var target=f.Opponent;
            if (!target || target.State==CombatState.Dodging) return;
            Vector3 line=target.RenderPosition-f.RenderPosition;
            if (contact) line=target.transform.position-f.transform.position;
            else
            {
                float remaining=(1-progress)*CutTicks(CombatState.Windup)*Time.fixedDeltaTime;
                line+=Vector3.ClampMagnitude(target.Velocity*Mathf.Min(remaining,.12f),.48f);
            }
            line.y=0;
            float yaw=Vector3.SignedAngle(interp.forward,line,Vector3.up);
            float cone=f.config.attackConeDegrees*.5f;
            if (line.sqrMagnitude<.01f || (!contact && (Mathf.Abs(yaw)>cone ||
                line.sqrMagnitude>f.config.attackRange*f.config.attackRange))) return;
            float wanted=Mathf.Clamp(yaw,-cone,cone);
            // At close quarters let the middle of the blade do the work.
            // At maximum distance the planted foot and both shoulders
            // contribute, without scaling the weapon or stretching the elbows.
            float range=f.config.attackRange;
            float distance=line.magnitude;
            float extend=Mathf.Clamp(range-.119f-strikes[strokeIndex].reach,0,.15f);
            float extra=extend*Range(distance,.92f*range,range)-.112f*(1-Range(distance,.44f*range,.74f*range));
            if (starting)
            {
                cutBearing=launchBearing=wanted;
                reachBias=launchReach=extra;
            }
            else
            {
                cutBearing=Mathf.MoveTowards(cutBearing,wanted,dt*390f);
                reachBias=Mathf.MoveTowards(reachBias,extra,dt*1.36f);
            }
        }

        // Progress about the swing plane is angular, so the tip follows a circle
        // even when the frame rate drops. Both hands move inside the cutting edge.
        CutPose Arc(Stroke stroke, float degrees, float lead)
        {
            // A raised guard catches the edge on its way in, not after the tip
            // has already passed through the defender's centreline.
            float catchWeight=1-Range(Mathf.Abs(degrees),0,84);
            degrees+=guardAngle*catchWeight;
            float side = stroke.side;
            float tilt = stroke.slope*Mathf.Deg2Rad;
            Vector3 high = new Vector3(side*Mathf.Cos(tilt),Mathf.Sin(tilt),0);
            var axis = Vector3.Cross(Vector3.forward,high);
            float roll = -side*(90-stroke.slope)*.71f;
            var direction = Quaternion.AngleAxis(-stroke.elevation,Vector3.right)
                * Quaternion.AngleAxis(degrees,axis)*Quaternion.AngleAxis(roll,Vector3.forward);
            var edge = direction*gripFromEdge*edgeFromWrist;
            float rad = degrees*Mathf.Deg2Rad;
            float extension = Mathf.Sin(rad);
            float turn = Mathf.Clamp(degrees*.73f,-86,85);
            float angle = turn*Mathf.Deg2Rad;
            float flank = Mathf.Sin(angle);
            float flankWeight = side*flank;
            float crown = Mathf.Sin(tilt);
            float overhead = Mathf.Abs(crown);
            float gather = Range(Mathf.Abs(degrees),0,94);
            float body = side*Mathf.Clamp((degrees-lead)*.657f,-72,70)*(1-.22f*overhead);
            float low = Range(-degrees,0,86);
            var centre = Quaternion.AngleAxis(-stroke.elevation,Vector3.right)
                * Quaternion.AngleAxis(roll,Vector3.forward)*gripFromEdge*edgeFromWrist;
            float handHeight = stroke.meet - 1f - centre.y;
            handHeight += crown*extension*(degrees>0 ? .49f : .32f) - .065f*low;
            // Clear the floor with the edge of a low sweeping cut.
            handHeight = Mathf.Max(handHeight,-.905f-edge.y);
            float reach = Mathf.Lerp(stroke.reach+reachBias-centre.z,.554f,gather);
            float right = .70f * flankWeight * (1-.395f*overhead);
            var hand = new Vector3(right-centre.x*(1-gather),handHeight,reach*Mathf.Cos(angle));
            hand.z-=guardDraw*catchWeight;
            hand.z += .078f*gather*overhead;
            float clear=overhead*Window(-degrees,31,74,88,130);
            hand.x += .082f*clear*flankWeight;
            hand.z += .047f*clear;
            // Lead with the shoulders. The far ends of the swing stay around
            // the outside of the stance, even when the contact is off-centre.
            float bearing=cutBearing*(1f-.48f*Range(Mathf.Abs(degrees),0,135));
            var aim=Quaternion.AngleAxis(bearing,Vector3.up);
            direction=aim*direction;
            hand=aim*hand;
            body=Mathf.Clamp(body+bearing*.89f,-83,83);
            return new CutPose {
                blade=direction, hand=hand, chest=body,
                pelvis=Mathf.Clamp(side*Mathf.Clamp((degrees-lead-17f)*.24f,-26,23)+.48f*bearing,-33,31),
                lean=low*(7+overhead*9)-gather*crown*4.5f,
                bank=flankWeight*(4+4*overhead),weight=flankWeight
            };
        }

        void PlanCut(CombatState state, float p, bool heavy, float dt)
        {
            if (!arcBound) return;
            drawFromGrip = false;
            bool lift = state==CombatState.Windup;
            bool taking = lift || state==CombatState.Active || state==CombatState.Recovery;
            if (MatchManager.Seeking || dt>.22f || resetFeet)
            {
                cutWeight=entryWeight=0;
                previousAction=CombatState.Idle;
            }
            if (!taking)
            {
                float speed = state==CombatState.Idle ? 3.75f : state==CombatState.Dodging ? 10 : 14;
                cutWeight = Mathf.MoveTowards(cutWeight,0,dt*speed);
                previousAction=state;
                return;
            }
            bool start=(lift && previousAction!=state) || (previousAction!=CombatState.Windup &&
                previousAction!=CombatState.Active && previousAction!=CombatState.Recovery);
            if (start)
            {
                entryWeight = cutWeight;
                priorCut=edgePose;
                startHand=priorHand;
                startWrist=priorWrist;
                strokeIndex = StrokeFor(f);
            }
            bool touching=state==CombatState.Active && hadContact;
            contactClock=touching && previousAction==CombatState.Active ? contactClock+dt : 0;
            if (lift || start || (touching && previousAction!=CombatState.Active))
                ReadLine(start,!lift && hadContact,p,dt);
            PrepareContact(start,lift,touching,dt);
            previousAction=state;
            var stroke=strikes[strokeIndex];
            float release = ReleasePoint(heavy ? -1 : comboShown);
            float lead = heavy ? 21 : 16;
            if (lift && p<release)
            {
                float t = Range(p,0,release);
                drawFromGrip=savedGrip && !resetFeet;
                var load=Arc(stroke,stroke.draw,0);
                edgePose=entryWeight>.015f ? CutPose.Blend(priorCut,load,t) : load;
                if (drawFromGrip)
                {
                    var first=startWrist*Quaternion.Inverse(gripFromEdge);
                    edgePose.blade=EdgeBlend(first,load.blade,t);
                    edgePose.hand=Vector3.Lerp(startHand,load.hand,t);
                }
                cutWeight=Mathf.Lerp(entryWeight,1,t);
                return;
            }
            float arc, delay;
            cutWeight = 1;
            if (lift)
            {
                float q = Mathf.InverseLerp(release,1,p);
                arc=stroke.draw*(1-q*q*(1.94f-.94f*q));
                delay=lead*Range(q,.04f,.89f);
            }
            else if (turnedAside)
            {
                // On steel the blade flexes, stalls and peels back on the near side.
                if (state==CombatState.Recovery)
                {
                    // Roll the flat off the steel, then withdraw the hilt
                    // before changing sides. Do not cross through the guard.
                    var rebound=Arc(stroke,24+24*Range(p,0,.31f),-4);
                    var next=strikes[Mathf.Min(comboShown+1,3)];
                    var ready=Arc(next,comboShown==2 ? 38 : 57,0);
                    ready.hand=Vector3.Lerp(new Vector3(.01f,.11f,.22f),ready.hand,.73f);
                    float turn=Range(p,.265f,1);
                    edgePose=CutPose.Blend(rebound,ready,turn);
                    edgePose.hand.z-=.135f*Lift(turn);
                    edgePose.hand.y+=.089f*Lift(turn);
                    cutWeight=1-(comboShown==3 ? 1 : .1f)*Range(p,.64f,1);
                    return;
                }
                // The flat springs back off the guard before the elbows withdraw.
                arc=Mathf.Lerp(4.7f*Range(contactClock,0,.073f),24,Range(p,.04f,1));
                delay=lead*(1-Range(p,.15f,.76f));
            }
            else
            {
                // Use one velocity curve from the crossing to the far end of
                // the stroke. A change of combat state must not add a second
                // burst of speed. Keep the extra recovery time on a miss.
                bool active=state==CombatState.Active;
                float step=Time.fixedDeltaTime;
                float movingTime=finishAge>0 ? .116f : Mathf.Max(1,CutTicks(CombatState.Active)-(hadContact ? 1 : 0))*step;
                float recovery=finishAge>0 ? .547f : CutTicks(CombatState.Recovery)*step;
                float elapsed=active ? movingTime*p : movingTime+recovery*p;
                float duration=stroke.exit*.00179f;
                float q=Mathf.Clamp01(elapsed/duration);
                float velocity=heavy ? 1.48f : comboShown==3 ? 1.53f : 1.63f;
                float distance=q*(velocity+q*(3-2*velocity+q*(velocity-2)));
                if (hadContact)
                {
                    // The first active frame still meets the exact target. Momentum
                    // carries the edge a few degrees into the yielding armour. Blend
                    // that displacement away as the blade accelerates through it.
                    float give=heavy ? 6.2f : comboShown==3 ? 5.3f : 3.8f;
                    float load=active ? Range(contactClock,0,heavy ? .129f : .097f) : 1;
                    float left=1-q;
                    distance+=left*left*(load*give/stroke.exit-.98f*q*left*left);
                }
                arc=-stroke.exit*distance;
                delay=lead*(1-Range(elapsed,.015f,.104f));
                if (!active)
                {
                    float arrive=Mathf.Clamp((duration-movingTime)/recovery,0,.68f);
                    arc+=(stroke.exit-stroke.carry)*Range(p,arrive+.035f,.98f);
                    delay-=8f*Window(p,.12f,.46f,.5f,.96f);
                    // Hold the edge at the far hip for a linked cut. Only an
                    // unchained strike should complete the return to guard.
                    cutWeight=1-(heavy || comboShown==3 ? 1 : .19f)*Range(p,Mathf.Max(.43f,arrive),1f);
                }
            }
            edgePose=Arc(stroke,arc,delay);
            if (touching)
            {
                float force=Pulse(contactClock/(turnedAside ? .122f : heavy ? .228f : .173f),.38f);
                var line=Quaternion.AngleAxis(cutBearing,Vector3.up)*Vector3.forward;
                edgePose.hand+=line*(force*(turnedAside ? -.038f : heavy ? .044f : .027f));
                edgePose.lean+=force*(turnedAside ? -2.5f : heavy ? 3.8f : 2.3f);
            }
        }

        void TurnPelvis()
        {
            if (cutWeight<=0 || !kHips) return;
            var q=Quaternion.AngleAxis(edgePose.pelvis*cutWeight,interp.up);
            var l=kFootL.rotation; var r=kFootR.rotation;
            kBodyBone.rotation=q*kBodyBone.rotation;
            kHips.rotation=Quaternion.Inverse(q)*kHips.rotation;
            kFootL.rotation=l;
            kFootR.rotation=r;
        }

        void CoilTrunk()
        {
            if (cutWeight<=0 || !kHips || !kSpine3) return;
            var lateral=Vector3.ProjectOnPlane(gripR.parent.parent.position-gripL.parent.parent.position,interp.up);
            float angle=Vector3.SignedAngle(interp.right,lateral,interp.up);
            float sweep=Mathf.DeltaAngle(angle,edgePose.chest)*cutWeight;
            kHips.rotation=Quaternion.AngleAxis(sweep*.62f,interp.up)
                * Quaternion.AngleAxis(edgePose.lean*cutWeight,interp.right)*kHips.rotation;
            kSpine3.rotation=Quaternion.AngleAxis(sweep*.38f,interp.up)
                * Quaternion.AngleAxis(-edgePose.bank*cutWeight,interp.forward)*kSpine3.rotation;
            if (neck) neck.rotation=Quaternion.AngleAxis(-sweep*.61f,interp.up)*neck.rotation;
        }

        // The poles travel with the shoulder line to keep the two elbows on
        // opposite sides of the hilt even when the arms cross the centreline.
        void AimElbow(Transform hand, Vector3 point, Quaternion rotation, float side)
        {
            Transform elbow=hand.parent, shoulder=elbow.parent;
            Vector3 arm=elbow.position-shoulder.position;
            Vector3 forearm=hand.position-elbow.position;
            Vector3 axis=point-shoulder.position;
            float length=axis.magnitude;
            if (length<.0001f) return;
            axis/=length;
            float along=(arm.sqrMagnitude-forearm.sqrMagnitude+length*length)/(2*length);
            var outward=Quaternion.AngleAxis(edgePose.chest,interp.up)*interp.right*side;
            var guide=Vector3.ProjectOnPlane(.85f*outward-Vector3.up,axis);
            var pole=Vector3.ProjectOnPlane(arm,axis);
            // Opposite poles have no unique 3D interpolation plane. Keep the
            // elbow on the circle perpendicular to the shoulder-to-wrist axis.
            var normal=Vector3.ProjectOnPlane(Vector3.Slerp(pole.normalized,guide.normalized,.88f*cutWeight),axis);
            if (normal.sqrMagnitude<1e-6f) normal=guide.sqrMagnitude>1e-6f ? guide : Vector3.Cross(axis,interp.forward);
            normal.Normalize();
            var target=axis*along+normal*Mathf.Sqrt(Mathf.Max(0,arm.sqrMagnitude-along*along));
            shoulder.rotation=Quaternion.FromToRotation(arm,target)*shoulder.rotation;
            elbow.rotation=Quaternion.FromToRotation(hand.position-elbow.position,point-elbow.position)*elbow.rotation;
            hand.rotation=rotation;
        }

        void GuideKatana()
        {
            if (cutWeight<=.0001f || !gripBound) { KeepGrip(); return; }
            float amount=drawFromGrip ? 1 : cutWeight;
            var start=gripR.rotation*Quaternion.Inverse(gripFromEdge);
            var rotation=EdgeBlend(start,interp.rotation*edgePose.blade,amount)*gripFromEdge;
            Vector3 point=Vector3.Lerp(gripR.position,interp.TransformPoint(edgePose.hand),amount);
            Vector3 span=rotation*gripSpan;
            for(int j=0;j<5;j++)
            {
                point=Reach(gripL,point+span)-span;
                point=Reach(gripR,point);
            }
            AimElbow(gripR,point,rotation,1);
            AimElbow(gripL,point+span,rotation*gripTwist,-1);
            if ((gripL.position-gripR.position-span).sqrMagnitude>.000001f) KeepGrip();
        }
    }
}
