using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal FieldFoley Foley;

        [System.Flags]
        internal enum Beat : ushort
        {
            None=0, Left=1, Right=2, Knee=4, Brace=8, Pull=16, Press=32,
            Dig=64, Cast=128, Knock=256, Handle=512, Land=1024, Breath=2048
        }

        struct ActionBeat
        {
            public int Frame;
            public float Depth, Inhale;
            public Beat Pending;
            public bool Soil, AudibleStride;
        }

        // Half-open intervals: pause on the contact frame, wrap a clip or skip
        // a few frames at high speed without missing or doubling the contact.
        internal static bool Crossed(float before,float after,float mark) =>
            after>before && Mathf.FloorToInt(after-mark)>Mathf.FloorToInt(before-mark);

        // Braking and pivots outlast the walk clip. The extra swing lift
        // is below 15 mm here; Step checks the solved boot against the floor.
        internal static Beat PlantBeat(float before,float after,bool right) =>
            before<.93f && after>=.93f ? (right ? Beat.Right : Beat.Left) : Beat.None;

        // Carriage raises the chest with sin(BreathPhase). Give the start
        // of its release a voice only when the individual is working hard.
        internal static bool Exhale(float before,float after,float effort) =>
            effort>=.36f && before<Mathf.PI*.5f && after>=Mathf.PI*.5f;

        internal static Beat ContactsIn(string take,float before,float after)
        {
            if (GaitSpeed(take)>0 && take!="Crawl")
            {
                // Art/rig.py: the heel has rolled down at .23 of stance.
                var result=Crossed(before,after,.23f*StanceTime(take,false)) ? Beat.Left : Beat.None;
                if (Crossed(before,after,.5f+.23f*StanceTime(take,true))) result|=Beat.Right;
                return result;
            }
            return take switch
            {
                "Dive" when Crossed(before,after,.718f)=>Beat.Brace,
                "Crawl" when Crossed(before,after,.5f)=>Beat.Pull,
                "Help" when Crossed(before,after,.35f)=>Beat.Press,
                "Work" when Crossed(before,after,.48f)=>Beat.Handle,
                "Build" when Crossed(before,after,.746f)=>Beat.Knock,
                "Dig" when Crossed(before,after,.316f)=>Beat.Dig,
                "Dig" when Crossed(before,after,.67f)=>Beat.Cast,
                "Vault" when Crossed(before,after,.937f)=>Beat.Land,
                _=>Beat.None
            };
        }

        void AdvanceStride(Figure f,in Motion pose,float dt)
        {
            ref var beat=ref f.Action;
            bool seen=f.Placed && beat.Frame==Time.frameCount-1 && f.RejoinOffset==Vector2.zero &&
                f.Opacity>.5f && (pose.Position-f.Point).sqrMagnitude<1.44f;
            beat.Frame=Time.frameCount;
            beat.Pending=Beat.None;
            if (seen && dt>0 && Foley is { Breathing:true } && groundBlend>0 && f.MotionDetail.Effort>.08f &&
                !f.Hit.Fallen && f.Hit.Contact<=0 && !f.Shouldered && f.MotionDetail.Detail>0)
            {
                // Sample() advances the individual's breath between this
                // pose and the late pass that has the final head position.
                beat.Inhale=f.MotionDetail.BreathPhase;
                beat.Pending=Beat.Breath;
            }
            string take=f.ClipName;
            if (!seen || take!="Dig" || pose.Pose!=Duty.Working || contactBlend<=0) beat.Soil=false;
            float from=beat.Depth;
            beat.Depth=LevelTake(take) ? f.Depth : Depth(take);
            bool moving=f.Speed>.1f && GaitSpeed(take)>0;
            bool work=pose.Pose is Duty.Assisting or Duty.Working && TaskPose(take);
            bool listen=seen && dt>0 && !f.Hit.Fallen && f.Hit.Contact<=0 &&
                (moving || contactBlend>0 && (work || LevelTake(take) || take is "Dive" or "Vault"));
            float before=listen ? f.Clip.normalizedTime : 0;
            f.Blend.Advance(f,dt);
            beat.AudibleStride=listen && moving && f.Clip.weight>=.5f && f.Flat<=.15f;
            if (!listen || f.Clip.weight<.5f) return;
            if (LevelTake(take))
            {
                // A reversed take is still scrubbed through depth. Release on
                // the way up is silent; don't invent a second landing.
                if (from<.564f && beat.Depth>=.564f) beat.Pending|=Beat.Brace;
                else if (from<.315f && beat.Depth>=.315f) beat.Pending|=Beat.Knee;
                return;
            }
            float after=f.Clip.normalizedTime;
            if (after<before-.5f) after+=Mathf.Ceil(before-after);
            if (moving && take!="Crawl" && f.Flat>.15f) return;
            beat.Pending|=ContactsIn(take,before,after);
            if (groundBlend>0 || beat.Pending==Beat.None) return;
            // Beyond the IK range don't resolve the skeleton just for a print.
            // Still use each named foot's own stance, offset and landing lead.
            if ((beat.Pending&Beat.Left)!=0) DistantStep(f,after,false);
            if ((beat.Pending&Beat.Right)!=0) DistantStep(f,after,true);
            beat.Pending=Beat.None;
        }

        // Snow follows observed movement, even without a skeleton or a visible
        // ground texture. Keep only a stride cursor per actor between frames.
        struct SnowPath
        {
            public Vector2 Point;
            public int Pass;
            public float Travel;
            public bool Right;
            public void Land(bool right) { Travel=0; Right=!right; }
        }

        static float StepLength(in Motion pose,bool low,float stature) =>
            stature*(low ? .24f : pose.Stance==Stance.Crouch ? .43f :
                Mathf.Lerp(.57f,1.18f,Mathf.InverseLerp(1.36f,5.15f,pose.Speed)));

        void ObserveSnow(Figure f,in Motion pose,bool draw,float dt)
        {
            var snow=land.Snow;
            if (snow==null || pose.Dead || pose.Shouldered || pose.Recovered) return;
            bool low=pose.BeingDragged || pose.Stance==Stance.Prone || pose.Diving;
            if (pose.Indoors && (!pose.CrossingDoor || low)) return;
            ref var path=ref f.Prints;
            Vector2 from=path.Point,delta=pose.Position-from;
            bool begin=path.Pass==0 || path.Pass!=wearPass-1;
            path.Point=pose.Position;
            path.Pass=wearPass;
            if (f.Vehicle is VehicleRig rig)
            {
                var axis=pose.Facing.normalized;
                if (axis==Vector2.zero) return;
                rig.LeftTrail.Roll(snow,rig,pose.Position,axis,-1,begin);
                rig.RightTrail.Roll(snow,rig,pose.Position,axis,1,begin);
                return;
            }
            // Never stitch positions across an unseen interval or a relocation.
            if (begin || delta.sqrMagnitude>9) { path.Travel=0; return; }
            if (dt<=0 || delta==Vector2.zero || pose.Health==Condition.Unable && !pose.BeingDragged) return;
            float step=StepLength(pose,low,f.Stature);
            float distance=delta.magnitude;
            // Drawn feet land at the exact animation contacts. Carry their
            // progress out of frame without replaying completed footsteps.
            if (draw && f.Placed)
            {
                path.Travel=Mathf.Min(step,path.Travel+distance);
                return;
            }
            Vector2 along=delta/distance;
            for (float left=Mathf.Max(0,step-path.Travel);left<=distance;left+=step)
            {
                Vector2 point=from+along*left;
                if (low) snow.Stamp(SnowMark.Body,point,along,.43f*f.Stature,.64f*f.Stature,.65f);
                else
                {
                    point+=Vector2.Perpendicular(along)*((path.Right ? -1 : 1)*.092f*f.Stature);
                    if (!StepRun.OnStructure(game.Map,point,pose.Building,pose.Storey))
                        snow.Boot(point,along,f.Stature);
                    path.Right=!path.Right;
                }
            }
            path.Travel=(Mathf.Min(path.Travel,step)+distance)%step;
        }

        void DistantStep(Figure f,float time,bool right)
        {
            float phase=Mathf.Repeat(time+(right ? .5f : 0),1);
            float lead=(.5f*StanceTime(f.ClipName,right)-phase)*f.Speed*f.Clip.length/Mathf.Max(.01f,f.Pace);
            float width=f.ClipName=="Drag" ? .141f : .092f;
            var foot=(f.DisplayPoint+f.Feet.Course*lead+f.Bearing*new Vector3(right ? width : -width,0,-.052f)*f.Stature).Ground();
            f.Prints.Land(right);
            if (StepRun.OnStructure(game.Map,foot,f.LastRoom,f.LastFloor)) return;
            effects.Bootprint(foot,(f.Bearing*Vector3.back).Ground(),f.Stature,null,f.Feet.Course.Ground());
        }

        // Consume once, after animation, steering, support and glove IK. A
        // remembered figure may retain its pose, never a live contact event.
        void OnContact(Figure f)
        {
            var beat=f.Action.Pending;
            f.Action.Pending=Beat.None;
            if (f.Action.Frame!=Time.frameCount || f.Missing>0) return;
            if ((beat&Beat.Breath)!=0)
            {
                if (f.Upper is { Valid:true })
                {
                    float effort=f.MotionDetail.Effort;
                    Foley.Breathe(f.Upper.Bones[3],effort,f.Opacity,f.Phase,
                        Exhale(f.Action.Inhale,f.MotionDetail.BreathPhase,effort));
                }
                beat&=~Beat.Breath;
                if (beat==Beat.None) return;
            }
            if ((beat&Beat.Left)!=0) Step(f,f.Left,false);
            if ((beat&Beat.Right)!=0) Step(f,f.Right,true);
            if (f.Contact.Detail<=0 || (beat&(Beat.Left|Beat.Right))!=0 || !f.Upper.Valid) return;
            var bones=f.Upper.Bones;
            var surface=f.Fall.Surface;
            var at=Reach.Glove(bones[10],bones[11]);
            var tone=FoleyTone.Cloth;
            float volume=.52f;
            switch (beat)
            {
                case Beat.Brace:
                case Beat.Pull:
                    at=bones[7].position;
                    if (at.y-surface.Floor(at)>.18f*f.Stature) return;
                    if (f.LastRoom<0 && land.Snow!=null)
                        DragSnow(f,at,f.Upper.Bones[1].position);
                    volume=f.ClipName=="Dive" ? .94f : .48f;
                    break;
                case Beat.Knee:
                    at=f.Right.knee.position;
                    if (at.y-surface.Floor(at)>.18f*f.Stature) return;
                    if (f.LastRoom<0) land.Snow?.Stamp(SnowMark.Body,at.Ground(),(f.Bearing*Vector3.back).Ground(),.19f,.28f,.56f);
                    break;
                case Beat.Land:
                    Step(f,f.Left,false);
                    return;
                case Beat.Dig:
                case Beat.Cast:
                    if (f.LastRoom>=0 || !f.Upper.Spade) return;
                    at=f.Upper.Spade.position-f.Upper.Spade.up*(.724f*f.Stature);
                    float floor=surface.Floor(at);
                    if (beat==Beat.Cast)
                    {
                        if (f.Action.Soil && at.y>floor)
                            effects.Soil(at,floor,f.Bearing,game.Ticks+tickFraction,f.Contact.Detail);
                        f.Action.Soil=false;
                        return;
                    }
                    f.Action.Soil=Mathf.Abs(at.y-floor)<.18f*f.Stature;
                    if (!f.Action.Soil) return;
                    tone=FoleyTone.Spade;
                    volume=.87f;
                    break;
                case Beat.Knock:
                    if (f.Upper.Mallet) at=f.Upper.Mallet.position+f.Upper.Mallet.up*(.278f*f.Stature);
                    tone=FoleyTone.Knock;
                    volume=.79f;
                    break;
                case Beat.Handle: volume=.65f; break;
                case Beat.Press: volume=.37f; break;
            }
            Foley?.Offer(tone,at,volume*f.Opacity,f.Phase);
        }

        internal static FoleyTone Tread(Battlefield map,Vector2 point,bool onStructure)
        {
            if (onStructure || map.Bridge(point) || map.CutWeight(point)>1.09f) return FoleyTone.Boards;
            if (map.Shore(point)<1.38f) return FoleyTone.Bank;
            return map.OnRoad(point) ? FoleyTone.Grit : map.Layout.Winter ? FoleyTone.Snow : FoleyTone.Turf;
        }

        void Step(Figure f,Leg leg,bool right)
        {
            var surface=f.Contact.Detail>0 ? f.Fall.Surface : null;
            var ankle=leg.boot.position;
            var forward=leg.toe ? (leg.toe.position-ankle).Ground().normalized : (f.Bearing*Vector3.back).Ground();
            if (forward.sqrMagnitude<.5f) return;
            var foot=ankle.Ground()+forward*(.052f*f.Stature);
            var map=game.Map;
            bool solved=f.Contact.Tread(f,foot.World(ankle.y),out var tread,out bool onStructure);
            float floor=solved ? tread.y :
                surface!=null ? surface.Floor(ankle) : f.LastRoom>=0 ? f.DisplayPoint.y : map.Elevation(foot);
            bool settling=RestFeet(f.ClipName);
            if (ankle.y-floor>(settling ? .135f : .177f)*f.Stature) return;
            if (!solved) onStructure=StepRun.OnStructure(map,foot,f.LastRoom,f.LastFloor);
            var tone=Tread(map,foot,onStructure);
            f.Prints.Land(right);
            // The room's cached plane follows the pelvis up the step. Keep
            // a trailing yard print on the terrain underneath.
            if (tone!=FoleyTone.Boards)
                effects.Bootprint(foot,forward,f.Stature,f.LastRoom<0 ? surface : null,f.Feet.Course.Ground());
            if (surface==null) return;
            // A running catch is heavier than a quiet pivot or follow step.
            float load=settling ? .35f+.43f*Mathf.InverseLerp(.4f,3,f.Feet.Drive.Gait) : f.ClipName switch
            {
                "Limp"=>right ? .36f : .84f, "Carry"=>.88f, "Drag"=>.74f,
                "CrouchWalk"=>.41f, "Vault"=>1, _=>.51f+.4f*Mathf.InverseLerp(1.45f,5,f.Speed)
            };
            var at=foot.World(floor);
            var (sound,scuff)=effects.Footfall(foot,tone,wearWeather.phase);
            Foley?.Offer(sound,at,load*f.Opacity,f.Phase+(right ? .39f : 0));
            float drag=scuff*(load-(tone==FoleyTone.Snow ? .36f : .63f));
            if (tone!=FoleyTone.Boards && drag>0)
                effects.Scuff(at,f.Feet.Course,tone,game.Ticks+tickFraction,drag*f.Contact.Detail);
        }
    }

    public sealed partial class FieldEffects
    {
        // Wet ground sounds like the riverbank. Moisture binds loose grit
        // but a boot can still turn up a clod of wet turf.
        internal (FoleyTone sound,float scuff) Footfall(Vector2 foot,FoleyTone surface,float phase)
        {
            if (surface is not (FoleyTone.Grit or FoleyTone.Turf)) return (surface,1);
            float loose=LooseDust(ContactWeather(foot,phase));
            return (loose<.5f ? FoleyTone.Bank : surface,surface==FoleyTone.Grit ? loose : 1);
        }

        internal void Scuff(Vector3 at,Vector3 course,FoleyTone surface,float tick,float force)
        {
            if (Particles<=0) return;
            if (surface==FoleyTone.Snow)
                Powder(at,-course,tick,force);
            else if (surface==FoleyTone.Grit)
                Cloud(at+Vector3.up*.035f,-course*.31f+Vector3.up*.26f,tick,.47f,.051f,.37f,2,
                    new Color(.67f,.57f,.42f,force*.68f));
            else if (surface==FoleyTone.Bank || force>.19f)
                Clod(at+Vector3.up*.024f,-course*.53f+Vector3.up*(.43f+force)+Scatter()*.18f,tick,at.y,.014f,
                    new Color(.28f,.21f,.125f,.62f),.18f);
        }

        internal void Soil(Vector3 at,float floor,Quaternion bearing,float tick,float detail)
        {
            if (Particles<=0 || map.Bridge(at.Ground())) return;
            var cast=bearing*new Vector3(-.79f,.46f,-.33f);
            for (int i=0;i<5;i++)
            {
                var flight=cast*(.62f+Noise())+Scatter()*.46f;
                Clod(at,flight,tick,floor,.013f+Noise()*.023f,
                    new Color(.32f,.224f,.13f,.86f*detail),.42f);
            }
        }
    }
}
