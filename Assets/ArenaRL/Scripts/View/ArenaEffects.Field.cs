using UnityEngine;

namespace ArenaRL
{
    public partial class ArenaEffects
    {
        // Physics resolves both hits before it raises GuardBroken. Keep one pending blow per
        // attacker, then sample both final poses after IK. A guard break emits only one flash.
        struct Impact
        {
            internal bool queued, blocked, heavy, broken;
            internal int step;
            internal Vector3 tangent, guardAxis, hands;
            internal float guardPoint;
            // How hard the blow should look: 1 for an opening cut, more for the last cut of a combo and a heavy (proposed).
            internal float Force => broken ? 1.5f : heavy ? 1.42f : step==3 ? 1.2f : 1;
        }

        Impact fromA, fromB;
        void StrikeA(Fighter target, float damage, bool blocked) => Queue(ref fromA, match.fighterA, blocked);
        void StrikeB(Fighter target, float damage, bool blocked) => Queue(ref fromB, match.fighterB, blocked);
        void BreakA() { if (!MatchManager.Seeking) fromB.broken = true; }
        void BreakB() { if (!MatchManager.Seeking) fromA.broken = true; }

        static void Queue(ref Impact hit, Fighter attacker, bool blocked)
        {
            if (MatchManager.Seeking) return;
            hit = new Impact { queued = true, heavy = attacker.AttackIsHeavy, blocked = blocked,
                step = attacker.ComboStep, tangent = FighterView.CuttingDirection(attacker) };
        }

        static Vector3 Closest(Vector3 a, Vector3 b, Vector3 p)
        {
            var segment = b-a;
            return a + segment*Mathf.Clamp01(Vector3.Dot(p-a,segment)/Mathf.Max(.0001f,segment.sqrMagnitude));
        }

        static Vector3 Contact(FighterView source, FighterView guard, Vector3 chest, ref Impact hit)
        {
            hit.guardPoint=.32f;
            if (!source || !source.SwordBase || !source.SwordTip) return chest;
            var tip = source.SwordTip.position;
            var start = Vector3.Lerp(source.SwordBase.position,tip,.15f);
            var at = Closest(start,tip,chest);
            if ((hit.blocked || hit.broken) && guard && guard.SwordTip && guard.SwordBase)
            {
                var end = guard.SwordTip.position;
                var hilt = Vector3.Lerp(guard.SwordBase.position,end,.12f);
                // Shortest line between the two edges, bounded by each hilt
                // and tip. The spark fan and the ring use this same crossing.
                var a=tip-start;
                var b=end-hilt;
                var normal=Vector3.Cross(a,b);
                if (normal.sqrMagnitude>.0001f)
                {
                    float along=Vector3.Dot(Vector3.Cross(hilt-start,b),normal)/normal.sqrMagnitude;
                    at=start+a*Mathf.Clamp01(along);
                }
                at=Closest(start,tip,Closest(hilt,end,at));
                var counter=Closest(hilt,end,at);
                hit.guardAxis=b.normalized;
                hit.guardPoint=Vector3.Dot(counter-hilt,b)/Mathf.Max(.0001f,b.sqrMagnitude);
                return (at+counter)*.5f;
            }
            // At the edge of the combat cone the visual edge may not intersect the torso.
            // The effect stays on the target. This never decides if an attack lands.
            return chest + Vector3.ClampMagnitude(at-chest,.28f);
        }

        readonly System.Random variation = new System.Random(143);
        float Pick(float lo, float hi) => Mathf.Lerp(lo,hi,(float)variation.NextDouble());
        ParticleSystem grit, motes, embers, slashes, rims, bursts;
        Vector3 priorTipA, priorTipB;
        int previousStep, nextPrint;
        readonly Vector4[] prints = new Vector4[8];
        static readonly int Prints = Shader.PropertyToID("_ArenaPrints");
        static readonly int FlashPoint = Shader.PropertyToID("_ArenaFlash");
        static readonly int FlashTint = Shader.PropertyToID("_ArenaFlashTint");
        static readonly int Figures = Shader.PropertyToID("_ArenaFigures");
        readonly Vector4[] figures = new Vector4[4];            // head and hips of each fighter, radius in w
        Vector4 lightPoint;
        float lightAge;
        const float LightDuration = .137f;

        void UpdateField()
        {
            if (match.Step < previousStep || (match.IsReplay && match.Step > previousStep+8))
            {
                if (fieldEffects) ClearField();
                ResetSound();
                fromA = fromB = default;
                lastA = lastB = CombatState.Idle;
                deadA = deadB = false;
                walkA = walkB = 0;
            }
            previousStep = match.Step;
            if (fieldEffects)
            {
                lightAge += Time.deltaTime;
                float heat = Mathf.Clamp01(1-lightAge/LightDuration);
                Shader.SetGlobalVector(FlashPoint,new Vector4(lightPoint.x,lightPoint.y,lightPoint.z,lightPoint.w*heat*heat));
                var quality = ArenaPresentation.Current;
                Drift(motes, quality.wind > 0 && quality.plants > 0);
                Drift(leaves, quality.wind > 0);
            }
            // Both animation graphs and the attacking arm IK have now finished.
            // Set the defender's grip before sampling the steel for sparks.
            if (viewA && viewB)
            {
                viewA.ReceiveBlade(viewB,fromB.blocked || fromB.broken,fromB.broken);
                viewB.ReceiveBlade(viewA,fromA.blocked || fromA.broken,fromA.broken);
            }
            if (fieldEffects)
            {
                if (viewA) viewA.Outline(figures,0);
                if (viewB) viewB.Outline(figures,2);
                Shader.SetGlobalVectorArray(Figures,figures);
            }
            if (fromA.queued) ShowHit(match.fighterA,match.fighterB,viewA,viewB,priorTipA,fromA);
            if (fromB.queued) ShowHit(match.fighterB,match.fighterA,viewB,viewA,priorTipB,fromB);
            fromA = fromB = default;
            if (viewA && viewA.SwordTip) priorTipA = viewA.SwordTip.position;
            if (viewB && viewB.SwordTip) priorTipB = viewB.SwordTip.position;
        }

        static void Drift(ParticleSystem system, bool on)
        {
            if (!system || system.isEmitting == on) return;
            if (on) system.Play();
            else system.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void ClearField(bool disposing = false)
        {
            System.Array.Clear(prints,0,prints.Length);
            System.Array.Clear(boots,0,boots.Length);
            lightPoint = Vector4.zero;
            Shader.SetGlobalVector(FlashPoint,lightPoint);
            Shader.SetGlobalVectorArray(Prints,prints);
            if (disposing)
            {
                foreach (var surface in lights) if (surface) Destroy(surface);
                return;
            }
            priorTipA = priorTipB = Vector3.zero;
            sparks.Clear(); puffs.Clear(); flash.Clear(); grit.Clear();
            embers.Clear(); slashes.Clear(); rims.Clear(); bursts.Clear();
            glintA.Clear(); glintB.Clear();
            if (shards) shards.Clear();
            if (loose) loose.Clear();
        }

        void ShowHit(Fighter attacker, Fighter target, FighterView source, FighterView guard, Vector3 previous, Impact hit)
        {
            bool block = hit.blocked, heavy = hit.heavy;
            var away = target.RenderPosition-attacker.RenderPosition;
            away.y=0;
            away = away.sqrMagnitude < .001f ? attacker.transform.forward : away.normalized;
            var chest = target.RenderPosition - away*.24f + Vector3.up*.27f;
            var at = Contact(source,guard,chest,ref hit);
            if (guard && !block) guard.ContactAt(at);
            hit.hands = source && source.SwordBase ? source.SwordBase.position : attacker.RenderPosition;
            var sweep = source && source.SwordTip ? source.SwordTip.position-previous : Vector3.zero;
            var tangent=hit.tangent;
            sweep=sweep.sqrMagnitude < .0001f || sweep.sqrMagnitude > 5 ? tangent :
                Vector3.Lerp(sweep.normalized,tangent,.52f).normalized;
            Color tint = block ? new Color(.48f,.84f,1) : heavy ? new Color(1,.53f,.12f) : new Color(1,.79f,.41f);
            if (fieldEffects)
            {
                lightAge = 0;
                lightPoint = new Vector4(at.x,at.y,at.z,hit.broken ? 1.6f : heavy ? 1.36f : .89f);
                Shader.SetGlobalVector(FlashPoint,lightPoint);
                Shader.SetGlobalColor(FlashTint,Color.Lerp(tint,Color.white,.38f).linear);
                Flare(at,tangent,tint,hit);
                Spatter(at,sweep,away,tint,hit);
                if (!block) ShakeLoose(at, sweep, away, hit);
                if (heavy || hit.broken)
                {
                    Scuff(target.RenderPosition, away,.78f);
                    Shock(target.RenderPosition,away,hit.broken ? 1.1f : .9f);
                }
            }
            else
            {
                Burst(sparks,at,-away,block ? 6 : heavy ? 21 : 14,tint);
                Pop(flash,at,.63f,tint);
                Pop(hitBursts && !block ? hitBursts : stars,at,block ? .46f : .86f,tint);
                if (hit.broken) Pop(rings,at,.9f,tint);
            }
            if (rig) rig.AddShake(hit.broken ? .31f : block ? .11f : heavy ? .27f : hit.step==3 ? .23f : .17f,away+.61f*sweep);
            ContactSound(at,hit);
        }

        /// The light of the blow itself: a slash along the cut, a burst where the edge landed and, when a guard breaks,
        /// one ring. The slash lies along the cut as the camera sees it, so it stays readable from the side as well.
        const float SlashWidth = .27f, SlashLength = 4.3f;            // metres, and length over width (proposed)
        void Flare(Vector3 at, Vector3 tangent, Color tint, Impact hit)
        {
            var eye = rig ? rig.transform : transform;
            var toEye = eye.position-at;
            // Lift the light off the armour. Anything standing closer to the camera still covers it.
            var front = at + toEye.normalized*Mathf.Min(.24f,toEye.magnitude*.12f);
            var line = Vector3.ProjectOnPlane(tangent,toEye.normalized);
            if (line.sqrMagnitude < .16f) line += eye.right*(.6f*Mathf.Sign(Vector3.Dot(tangent,eye.right)+.001f))-eye.up*.35f;
            line = line.normalized;
            bool steel = hit.blocked && !hit.broken;
            float force = hit.Force;
            var emit = new ParticleSystem.EmitParams { position=front, applyShapeToPosition=false,
                velocity=line*.42f, startColor=tint };
            if (!steel)
            {
                // Open the crescent the way the blade travels: its back faces away from the hands.
                Vector3 hands = hit.hands-at;
                bool flip = Vector3.Dot(hands,Vector3.Cross(toEye,line)) > 0;
                var glow = hit.broken ? new Color(.71f,.89f,1) : tint;
                glow.a = flip ? .8f : 1;
                emit.startColor = glow;
                emit.startSize = SlashWidth*force;
                emit.startLifetime = .14f+.06f*(force-1);
                // A stretched particle hangs behind its position. Centre it on the wound.
                emit.position = front+line*(.5f*SlashLength*emit.startSize);
                slashes.Emit(emit,1);
            }
            emit.position = front;
            emit.velocity = Vector3.zero;
            emit.startSize = (steel ? .86f : .74f)*force;
            emit.startLifetime = steel ? .118f : .1f+.035f*force;
            emit.startColor = steel || hit.broken ? new Color(.79f,.93f,1) : Color.Lerp(tint,Color.white,.22f);
            emit.rotation = Pick(0,360);
            bursts.Emit(emit,1);
            if (!hit.broken) return;
            emit.startSize = 1.7f;
            emit.startLifetime = .2f;
            emit.startColor = new Color(.51f,.79f,1);
            rims.Emit(emit,1);
        }

        /// Dust driven out along the ground around the feet by a heavy blow or a broken guard.
        void Shock(Vector3 p, Vector3 away, float force)
        {
            p.y=.05f;
            const int n=15;
            float turn=Pick(0,360);
            Kick(p,away*.5f,force*1.25f);
            for (int i=0; i<n; ++i)
            {
                var way = Quaternion.AngleAxis(turn+(i+Pick(-.4f,.4f))*360f/n,Vector3.up)*Vector3.forward;
                float lead = 1+.34f*Vector3.Dot(way,away);
                puffs.Emit(new ParticleSystem.EmitParams {
                    position=p+way*.19f, applyShapeToPosition=false,
                    velocity=way*(Pick(2.1f,3.7f)*force*lead)+Vector3.up*Pick(.05f,.34f),
                    startSize=Pick(.29f,.51f)*force, startLifetime=Pick(.42f,.74f),
                    startColor=new Color(.7f,.6f,.46f,Pick(.15f,.29f))
                },1);
            }
        }

        void ShakeLoose(Vector3 at, Vector3 sweep, Vector3 away, Impact hit)
        {
            // A grazing blow sheds lint along the blade. Heavier contact dislodges
            // dirt from the leather and a few fragments that tumble outwards.
            int n = hit.broken ? 16 : hit.heavy ? 12 : 7;
            for (int i=0; i<n; i++)
            {
                Vector3 drift = new Vector3(Pick(-1,1),Pick(-.41f,1),Pick(-1,1));
                Vector3 scatter = drift + sweep*.71f - away*.54f;
                var dust = new ParticleSystem.EmitParams {
                    position=at+drift*.047f,applyShapeToPosition=false,
                    velocity=scatter*Pick(.37f,1.1f)+Vector3.up*.14f,
                    startSize=Pick(.23f,.39f)*(hit.heavy ? 1.43f : 1),
                    startColor=new Color(.73f,.61f,.46f,Pick(.14f,.26f)),
                    startLifetime=Pick(.21f,.49f)
                };
                if (i%2==0) puffs.Emit(dust,1);
                dust.velocity=scatter*Pick(.88f,2.93f)+Vector3.up*Pick(.41f,1.36f);
                dust.startSize=Pick(.014f,hit.heavy ? .062f : .045f);
                dust.startColor=Color.Lerp(new Color(.19f,.12f,.09f),new Color(.55f,.4f,.23f),Pick(0,1));
                dust.startLifetime=Pick(.19f,.49f);
                grit.Emit(dust,1);
            }
        }

        void Spatter(Vector3 at, Vector3 sweep, Vector3 away, Color tint, Impact hit)
        {
            // Many thin filaments instead of a few thick ones. Three in five leave in a narrow fan along
            // the cut, the rest spray back off the surface. Steel on steel also throws them down the other blade.
            bool steel = hit.blocked || hit.broken;
            float force = hit.Force;
            int n = hit.broken ? 84 : hit.heavy ? 62 : steel ? 58 : hit.step==3 ? 44 : 32;
            // Iron burns yellow to orange whatever it hits. Only the flash is tinted by the kind of hit.
            var iron = hit.blocked && !hit.broken ? new Color(1,.83f,.57f) : Color.Lerp(tint,new Color(1,.71f,.33f),.5f);
            for (int i=0; i<n; ++i)
            {
                bool fan = i%5 < 3, hot = i%7 == 0;
                var direction = new Vector3(Pick(-1,1),Pick(-1,1),Pick(-1,1));
                direction = fan ? direction*.37f+sweep*Pick(.72f,1.4f)+away*Pick(-.42f,.17f)
                    : direction*.94f+sweep*.21f-away*Pick(.07f,.86f);
                if (steel && i%3==1)
                    direction=direction*.35f+hit.guardAxis*(i%2==0 ? -.91f : 1.13f);
                if (i%3==0) direction.y = Mathf.Abs(direction.y)+.21f;
                var c = hit.broken && i%3==0 ? new Color(.47f,.81f,1) : iron;
                var emit = new ParticleSystem.EmitParams {
                    position=at+direction*.012f, applyShapeToPosition=false,
                    velocity=direction.normalized*(Pick(fan ? 4.3f : 1.8f,fan ? 14.6f : 8.3f)*Mathf.Lerp(1,force,.6f)),
                    startSize=hot ? Pick(.015f,.024f) : Pick(.0066f,.0142f),
                    startLifetime=Pick(.11f,hot ? .27f : fan ? .37f : .52f),
                    startColor=Color.Lerp(c,Color.white,hot ? .69f : Pick(0,.33f))
                };
                sparks.Emit(emit,1);
                // A few cinders outlive the hit and sink slowly through the air.
                if (i%5==2)
                {
                    emit.velocity=direction.normalized*Pick(.5f,3.1f)+Vector3.up*Pick(.2f,1.3f);
                    emit.startSize=Pick(.009f,.019f);
                    emit.startLifetime=Pick(.42f,.97f);
                    emit.startColor=Color.Lerp(iron,new Color(1,.47f,.16f),Pick(.2f,.8f));
                    embers.Emit(emit,1);
                }
                if (hit.broken && i<9 && shards)
                {
                    emit.velocity=direction.normalized*Pick(2.6f,6.2f);
                    emit.startLifetime=Pick(.16f,.37f);
                    emit.startSize=Pick(.035f,.085f);
                    emit.startColor=new Color(.67f,.83f,1,.82f);
                    shards.Emit(emit,1);
                }
            }
        }

        struct Boot
        {
            internal bool lifted;
            internal float speed, last;
            internal Vector3 travel;
        }
        readonly Boot[] boots = new Boot[4];

        void TrackFeet(Fighter fighter, FighterView view, int index)
        {
            if (fighter.IsDead || !view.enabled || !match.Running || Time.deltaTime<=0) return;
            for (int i=0;i<2;++i)
            {
                ref var boot = ref boots[index+i];
                Vector3 p = view.Sole(i==0);
                if (p.y > .037f)
                {
                    boot.lifted=true;
                    if (fighter.Velocity.magnitude > boot.speed)
                    {
                        boot.speed=fighter.Velocity.magnitude;
                        boot.travel=fighter.Velocity.normalized;
                    }
                }
                if (!boot.lifted || p.y > .018f) continue;
                bool strike = i==0 && (fighter.State==CombatState.Windup || fighter.State==CombatState.Active);
                bool slam = strike && (fighter.AttackIsHeavy || fighter.ComboStep==3);
                float force = Mathf.Max(slam ? .72f : strike ? .43f : .18f, Mathf.InverseLerp(0,8,boot.speed));
                if (Time.time-boot.last>.15f)
                {
                    var push = strike && boot.speed<.6f ? fighter.RenderRotation*Vector3.back : -boot.travel;
                    Scuff(p,push,force);
                    if (strike)
                    {
                        // The fighter's world velocity is zero during a planted cut.
                        SoundAt(gravelClips,p,slam ? .33f : .19f,slam ? .81f : 1.03f);
                        if (slam) Gear(fighter,.18f);
                    }
                    else if (boot.speed>.6f)
                    {
                        SoundAt(stepClips,p,.18f+.31f*force);
                        if (force>.4f) Gear(fighter,.11f+.17f*force);
                        if (force>.74f) SoundAt(gravelClips,p,.28f,.91f);
                    }
                    boot.last=Time.time;
                }
                boot.speed=0; boot.lifted=false; boot.travel=Vector3.zero;
            }
        }

        void Scuff(Vector3 p, Vector3 direction, float force)
        {
            p.y=.025f;
            prints[nextPrint] = new Vector4(p.x,p.z,Time.time,force);
            nextPrint = (nextPrint+1)%prints.Length;
            Shader.SetGlobalVectorArray(Prints,prints);
            int n = 2+Mathf.RoundToInt(9*force);
            Kick(p,direction,force);
            for(int i=0; i<n; ++i)
            {
                var drift = new Vector3(Pick(-1,1),0,Pick(-1,1));
                var emit = new ParticleSystem.EmitParams {
                    position=p+drift*.071f, applyShapeToPosition=false,
                    velocity=(drift+.81f*direction)*(.28f+.77f*force)+Vector3.up*Pick(.12f,.35f+force*.24f),
                    startSize=Pick(.21f,.4f)*(.67f+force*.92f),
                    startLifetime=Pick(.31f,.56f)+.21f*force,
                    startColor=new Color(.68f,.57f,.43f,.15f+.24f*force)
                };
                puffs.Emit(emit,1);
                emit.velocity=(drift+direction)*Pick(.54f,2.34f)*force+Vector3.up*Pick(.44f,2.62f)*force;
                emit.startColor=Color.Lerp(new Color(.22f,.16f,.11f),new Color(.56f,.44f,.29f),Pick(0,1));
                emit.startSize=Pick(.013f,.047f)*(.68f+force*.45f);
                emit.startLifetime=Mathf.Max(.09f,emit.velocity.y*.19f);
                grit.Emit(emit,1);
            }
        }

        /// A few of the leaves on the ground go up with the dust. A walking step leaves them where they are.
        void Kick(Vector3 p, Vector3 push, float force)
        {
            if (!loose || ArenaPresentation.Current.plants == 0) return;
            int n = Mathf.FloorToInt(8f*(force-.3f)+Pick(0,1));
            for (int i=0; i<n; ++i)
            {
                var way = new Vector3(Pick(-1,1),0,Pick(-1,1));
                loose.Emit(new ParticleSystem.EmitParams {
                    position=new Vector3(p.x,.04f,p.z)+way*.34f, applyShapeToPosition=false,
                    velocity=(way*1.3f+push*1.7f)*Pick(.6f,1.7f)*force+Vector3.up*(Pick(1.5f,4.1f)*Mathf.Sqrt(force))
                },1);
            }
        }

        static void Rebound(ParticleSystem system, Transform floor, float bounce)
        {
            var hit=system.collision;
            hit.enabled=true;
            hit.type=ParticleSystemCollisionType.Planes;
            hit.AddPlane(floor);
            hit.bounce=bounce; hit.dampen=.36f; hit.lifetimeLoss=.14f; hit.radiusScale=.2f;
        }

        /// A single flat light drawn by ForgeSpark, which reads the particle's age and its random number.
        /// stretch: length over width along the velocity, 0 = a plain billboard.
        ParticleSystem Glare(string name, float shape, float stretch)
        {
            var surface=new Material(sparkMaterial) { name=name+" (runtime)" };
            surface.SetFloat("_Shape",shape);
            lights.Add(surface);
            var system=MakeSystem(name,1,1,.15f,.15f,0,0,0,0,surface);
            var main=system.main;
            main.maxParticles=12;
            var size=system.sizeOverLifetime; size.enabled=false;
            var tone=system.colorOverLifetime; tone.enabled=false;
            var r=system.GetComponent<ParticleSystemRenderer>();
            r.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream> {
                ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Color, ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.AgePercent, ParticleSystemVertexStream.StableRandomX });
            r.maxParticleSize=4;
            if (stretch>0)
            {
                r.renderMode=ParticleSystemRenderMode.Stretch;
                r.velocityScale=0; r.cameraVelocityScale=0; r.lengthScale=stretch;
            }
            return system;
        }
        readonly System.Collections.Generic.List<Material> lights = new System.Collections.Generic.List<Material>(3);

        void PrepareField()
        {
            var streaks = sparks.GetComponent<ParticleSystemRenderer>();
            streaks.renderMode=ParticleSystemRenderMode.Stretch;
            // About 1/50 s of travel, close to a film exposure. Longer streaks looked like straws in the air.
            streaks.velocityScale=.021f;
            streaks.lengthScale=1.4f;
            streaks.minParticleSize=.0014f;
            var shrink=sparks.sizeOverLifetime;
            shrink.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,1,1,.33f));
            var resistance=sparks.limitVelocityOverLifetime;
            resistance.limit=16f;
            resistance.dampen=0;
            resistance.drag=1.85f;
            var main=sparks.main;
            main.gravityModifier=1.5f;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(new Color(1,.88f,.72f),.53f),
                new GradientColorKey(new Color(1,.55f,.29f),1) }, new[] { new GradientAlphaKey(1,0),
                new GradientAlphaKey(.93f,.26f), new GradientAlphaKey(0,1) });
            var cool = sparks.colorOverLifetime;
            cool.color = g;
            // The arena is flat, so one mathematical plane is enough. No physics query and no collider is involved.
            var floor = new GameObject("Spark floor").transform;
            floor.SetParent(transform,false);
            floor.position = new Vector3(0,.012f,0);
            Rebound(sparks,floor,.37f);
            embers=MakeSystem("Embers",.01f,.02f,.4f,.9f,0,0,.19f,0,sparkMaterial);
            var air=embers.limitVelocityOverLifetime;
            air.enabled=true; air.limit=9; air.dampen=0; air.drag=2.7f; air.multiplyDragByParticleSize=false;
            var waft=embers.noise;
            waft.enabled=true; waft.strength=.42f; waft.frequency=1.1f; waft.scrollSpeed=.4f;
            var dying=embers.colorOverLifetime;
            var fadeOut=new Gradient();
            fadeOut.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(new Color(1,.62f,.37f),1) },
                new[] { new GradientAlphaKey(1,0), new GradientAlphaKey(.74f,.55f), new GradientAlphaKey(0,1) });
            dying.color=fadeOut;
            embers.GetComponent<ParticleSystemRenderer>().minParticleSize=.0016f;
            Rebound(embers,floor,.2f);
            slashes=Glare("Slash light",1,SlashLength);
            rims=Glare("Guard ring",2,0);
            bursts=Glare("Contact burst",3,0);
            var sol = puffs.sizeOverLifetime;
            sol.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,.45f,1,1.71f));
            grit=MakeSystem("Grit",.01f,.04f,.1f,.4f,0,0,1,0,shardMaterial ? shardMaterial : dustMaterial);
            var spin=grit.rotationOverLifetime;
            spin.enabled=true;
            spin.z=new ParticleSystem.MinMaxCurve(-12,12);
            Rebound(grit,floor,.24f);
            foreach (var hint in new[] { glintA, glintB })
            {
                var glint=hint.main;
                glint.startSize=new ParticleSystem.MinMaxCurve(glintSize*.25f,glintSize*.34f);
            }
            if (!GameObject.Find("ForestArena")) return;
            motes=MakeSystem("Seed down",.009f,.029f,4,7,.05f,.23f,-.002f,0,fxMaterial);
            motes.GetComponent<ParticleSystemRenderer>().maxParticleSize=.015f;
            motes.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            motes.transform.position=new Vector3(0,1.91f,0);
            var m=motes.main;
            m.maxParticles=224;
            m.prewarm=true;
            m.startColor=new Color(.96f,.84f,.53f,.56f);
            var em=motes.emission;
            em.enabled=true; em.rateOverTime=32;
            var shape=motes.shape;
            shape.enabled=true;
            shape.shapeType=ParticleSystemShapeType.Box;
            shape.scale=new Vector3(19,3.65f,19);
            var wind=motes.velocityOverLifetime;
            wind.enabled=true;
            wind.space=ParticleSystemSimulationSpace.World;
            wind.x=.27f; wind.y=-.07f; wind.z=.12f;
            var noise=motes.noise;
            noise.enabled=true; noise.frequency=.69f; noise.strength=.19f; noise.scrollSpeed=.19f;
            var fade=motes.colorOverLifetime;
            var haze=new Gradient();
            haze.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
                new[] { new GradientAlphaKey(0,0), new GradientAlphaKey(.81f,.25f),
                        new GradientAlphaKey(.69f,.72f),new GradientAlphaKey(0,1) });
            fade.color=haze;
            motes.Play();
        }
    }
}
