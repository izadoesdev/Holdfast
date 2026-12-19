using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal FieldFoley Foley;

        partial void CourseLanded(Assignment work,Vector3 at,bool complete)
        {
            if (complete)
            {
                float radius=work.Building?.Radius ?? work.Plan.Radius;
                effects.SiteComplete(at,radius,work.Type);
                Foley?.ConstructionComplete(at,work.Type);
            }
            else if (work.Excavating)
                effects.CourseDust(at,work.Type);
        }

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
            public bool Soil, AudibleStride, Building;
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
            int frame=Time.frameCount;
            bool seen=f.Placed && beat.Frame==frame-1 && f.RejoinOffset==Vector2.zero &&
                f.Opacity>.5f && (pose.Position-f.Point).sqrMagnitude<1.44f;
            beat.Frame=frame;
            beat.Pending=Beat.None;
            beat.Building=pose.BuildingWork;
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
            bool level=LevelTake(take);
            beat.Depth=level ? f.Depth : Depth(take);
            bool moving=f.Speed>.1f && GaitSpeed(take)>0;
            bool work=(f.Helping || pose.Pose==Duty.Working) && TaskPose(take);
            bool listen=seen && dt>0 && !f.Hit.Fallen && f.Hit.Contact<=0 &&
                (moving || contactBlend>0 && (work || level || take is "Dive" or "Vault"));
            float before=listen ? f.Clip.normalizedTime : 0;
            f.Blend.Advance(f,dt);
            bool audible=listen && f.Clip.weight>=.5f;
            beat.AudibleStride=audible && moving && f.Flat<=.15f;
            if (!audible) return;
            if (level)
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
            Vector3 at;
            var tone=FoleyTone.Cloth;
            float volume=.52f;
            switch (beat)
            {
                case Beat.Brace:
                case Beat.Pull:
                    at=bones[7].position;
                    if (at.y-surface.Floor(at)>.18f*f.Stature) return;
                    if (f.LastRoom<0 && land.Snow!=null)
                        DragSnow(f,at,bones[1].position);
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
                    f.Upper.Spade.GetPositionAndRotation(out var spade,out var shovelTurn);
                    at=spade-shovelTurn*Vector3.up*(.724f*f.Stature);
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
                    if (f.Upper.Mallet)
                    {
                        f.Upper.Mallet.GetPositionAndRotation(out var mallet,out var turn);
                        at=mallet+turn*Vector3.up*(.278f*f.Stature);
                    }
                    else at=Palm(bones,9);
                    tone=FoleyTone.Knock;
                    volume=.79f;
                    break;
                default:
                    at=Palm(bones,9);
                    if (beat==Beat.Handle) volume=.65f;
                    else if (beat==Beat.Press) volume=.37f;
                    break;
            }
            if (f.Action.Building && f.LastRoom<0 && beat is Beat.Knock or Beat.Handle)
                effects.CraftDust(at,beat==Beat.Knock ? FieldEffects.Sawdust : FieldEffects.Silt,
                    game.Ticks+tickFraction,f.Contact.Detail*f.Opacity*.56f);
            Foley?.Offer(tone,at,volume*f.Opacity,f.Phase);
        }

        internal static FoleyTone Tread(Battlefield map,Vector2 point,bool onStructure)
        {
            if (onStructure || map.CutWeight(point)>Battlefield.TrenchBank) return FoleyTone.Boards;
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
        internal static readonly Color Sawdust=new(.74f,.51f,.26f), Silt=new(.62f,.48f,.32f);
        static Color SiteDust(Works type) => type switch
        {
            Works.ForwardBase or Works.Bunkhouse or Works.Clinic or Works.Outpost=>Sawdust,
            Works.Bunker or Works.TankTraps=>new Color(.55f,.51f,.44f),
            _=>Silt
        };

        // Retain each observed line for one update. Finish removes it in the tick
        // that cuts the last metre, before the next render can see the job list.
        readonly List<(Assignment work,int dug)> lineProgress=new(16);

        internal static bool Advanced(Assignment work,int viewer,int before,int now) =>
            work.Side==viewer && before>=0 && now-before<=Production.TicksPerSecond &&
            work.LastWorkTick>before && work.LastWorkTick<=now;

        // Mesh courses land before the field camera and the current effect clock are available.
        readonly List<(Vector3 at,float radius,Color tint,bool complete)> landings=new(16);
        internal void CourseDust(Vector3 at,Works type) => landings.Add((at,0,SiteDust(type),false));
        public void SiteCommit(Vector3 at,float radius) => landings.Add((at,radius,Silt,false));
        public void SiteComplete(Vector3 at,float radius,Works type) => landings.Add((at,radius,SiteDust(type),true));

        void SiteActivity(Skirmish game,FieldView field,in AirView air)
        {
            foreach (var (at,radius,tint,complete) in landings)
            {
                if (!air.Contains(at,radius+1)) continue;
                if (radius>0) SettleSite(at,radius,tint,complete,game.Ticks);
                else CraftDust(at,tint,game.Ticks,1);
            }
            landings.Clear();
            if (game.Ticks==firedThrough) return;
            foreach (var (work,dug) in lineProgress)
            {
                if (!Advanced(work,game.Viewer,firedThrough,game.Ticks)) continue;
                if (work.Type==Works.Trench)
                {
                    for (int metre=dug;metre<work.Dug;metre++)
                    {
                        float end=Mathf.Min(metre+1,work.Length);
                        var point=work.Along((metre+end)*.5f);
                        var at=GroundPoint(map,point);
                        if (Particles<=0 || !air.Contains(at,2)) continue;
                        var along=(work.Along(end)-work.Along(metre)).normalized;
                        Excavate(at,along,work.LastWorkTick,metre);
                    }
                }
                else if (work.Excavating && work.LastWorkTick/8>firedThrough/8)
                {
                    var at=GroundPoint(map,work.Focus);
                    if (air.Contains(at,1)) CraftDust(at,SiteDust(work.Type),work.LastWorkTick,.84f);
                }
                if (work.Progress<1) continue;
                var finish=GroundPoint(map,work.End);
                if (air.Contains(finish,2))
                    SettleSite(finish,work.Plan.Radius,SiteDust(work.Type),true,work.LastWorkTick);
                field.Foley?.ConstructionComplete(finish,work.Type);
            }
            lineProgress.Clear();
            foreach (var work in game.WorksInProgress)
                if (work.Line) lineProgress.Add((work,work.Dug));
        }

        // Independently seed each contact. A different view or frame rate must
        // neither move the next handful of soil nor advance the combat sequence.
        uint SiteSeed(Vector3 at,int tick)
        {
            uint previous=noise;
            noise=unchecked((uint)(tick*73856093 ^ Mathf.RoundToInt(at.x*32)*19349663 ^
                Mathf.RoundToInt(at.z*32)*83492791))|1u;
            return previous;
        }

        internal static Vector3 BankThrow(Vector3 start,Vector3 end,float seconds) =>
            (end-start)/seconds+Vector3.up*(4.9f*seconds);

        void Excavate(Vector3 floor,Vector2 along,int tick,int metre)
        {
            if (along==Vector2.zero || InRiver(floor)) return;
            var outward=Vector2.Perpendicular(along)*((metre&1)==0 ? 1 : -1);
            var bank=floor.Ground()+outward*(Blueprint.Of(Works.Trench).Radius*.88f);
            if (!map.Size.Inside(bank)) return;
            var rim=GroundPoint(map,bank);
            if (InRiver(rim)) return;
            uint previous=SiteSeed(floor,tick);
            var start=floor+Vector3.up*.86f;
            var dust=SurfaceDust(bank,tick,Soil(.57f));
            var earth=Color.Lerp(new Color(.14f,.092f,.047f),new Color(.36f,.226f,.105f),dust.a*1.75f);
            for (int i=0;i<5;i++)
            {
                float flight=.48f+.16f*Noise();
                var target=rim+along.World(0)*(.67f*(Noise()-.5f))+outward.World(0)*(.37f*(Noise()-.5f));
                Clod(start,BankThrow(start,target,flight),tick,floor.y,.026f+.046f*Noise(),earth,.48f,Kind.Clump);
            }
            if (dust.a>HalfAlphaStep)
            {
                Cloud(start,outward.World(.57f)*1.7f,tick,.68f,.18f,.61f,2.3f,dust);
                Cloud(rim,outward.World(.64f),tick+.5f/Skirmish.Step,.9f,.21f,.64f,2.6f,dust);
            }
            noise=previous;
        }

        internal void CraftDust(Vector3 at,Color tint,float tick,float strength)
        {
            if (Particles<=0 || strength<=0 || !map.Size.Inside(at.Ground()) || InRiver(at)) return;
            tint.a=.36f*strength;
            tint=SurfaceDust(at.Ground(),tick,tint);
            if (tint.a<=HalfAlphaStep) return;
            uint previous=SiteSeed(at,(int)tick);
            Cloud(at+Vector3.up*.05f,Spread()*.52f+Vector3.up*.48f,tick,.57f,.11f,.45f,2.5f,tint);
            noise=previous;
        }

        void SettleSite(Vector3 at,float radius,Color tint,bool complete,float tick)
        {
            if (Particles<=0 || radius<=0 || !map.Size.Inside(at.Ground())) return;
            uint previous=SiteSeed(at,(int)tick);
            int count=complete ? 12 : 8;
            float turn=Noise()*2*Mathf.PI;
            for (int i=0;i<count;i++)
            {
                var dir=Turn(turn+i*(2*Mathf.PI/count));
                var spot=at.Ground()+dir*(radius*(.68f+.19f*Noise()));
                if (!map.Size.Inside(spot)) continue;
                var foot=GroundPoint(map,spot);
                if (InRiver(foot)) continue;
                tint.a=complete ? .43f : .29f;
                var dust=SurfaceDust(spot,tick,tint);
                if (dust.a<=HalfAlphaStep) continue;
                float size=Mathf.Clamp(radius*.13f,.14f,.54f);
                ref var puff=ref Add(Kind.Dust,foot,dir.World(.32f)*(1.1f+Noise()),tick,
                    complete ? .9f : .54f,size,dust);
                puff.Grow=size*1.65f;
                puff.Drag=3;
            }
            noise=previous;
        }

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
