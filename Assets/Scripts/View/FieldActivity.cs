using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal FieldFoley Foley;

        internal sealed partial class Performer
        {
            public bool ChangingFeed => handL.On==On.Load;
            // The same grip touches the seat before and after the trip to the pouch.
            public FoleyTone MagazineSound => feed<.5f ? FoleyTone.MagazineOut : FoleyTone.MagazineIn;
        }

        static bool AudibleContact(Figure f) =>
            f.Advanced && f.Action.Audible && f.Missing<=0 && f.Opacity>.5f && !f.Shouldered;

        internal float HandReload(Person p)
        {
            int id=p.Team.Id;
            if (contactBlend<=0 || Foley==null || (uint)id>=groups.Count || (uint)p.Slot>=groups[id].Length) return 0;
            var f=groups[id][p.Slot];
            return f is { Shown:true, CarryHidden:false } && f.Body && f.Person.Key==p.Key && !HeldContact(f) &&
                AudibleContact(f) && f.Act is { ChangingFeed:true }
                ? contactBlend*Foley.ReloadCoverage(f.Act.Palm(Takes.HandL)) : 0;
        }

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

        internal struct ActionBeat
        {
            public float Effort,Inhale;
            // How far the treatment under his hands has come, and how far it had when they last sounded.
            public float Care,Cared;
            // His hands work on without another sound of their own until this tick.
            public int Quiet;
            public bool Building,Soil,Handle,Audible;
        }

        internal static bool Exhale(float before,float after,float effort) =>
            effort>=.36f && before<Mathf.PI*.5f && after>=Mathf.PI*.5f;

        static float StepLength(in Motion pose,bool low,float stature) =>
            StepLength(pose.Stance,pose.Speed,low,stature);

        internal static float StepLength(Stance stance,float speed,bool low,float stature) =>
            stature*(low ? .24f : stance==Stance.Crouch ? .43f :
                Mathf.Lerp(.57f,1.18f,Mathf.InverseLerp(1.36f,5.15f,speed)));

        // The take reports a change of support, not a guess at a time within a stride.
        void OnContact(Figure f)
        {
            ref var action=ref f.Action;
            action.Handle=false;
            if (!AudibleContact(f)) return;
            if (Foley is { Breathing:true } && !f.Hit.Fallen && action.Effort>.08f)
                Foley.Breathe(f.Act.Bone(Takes.Head),action.Effort,f.Opacity,f.Phase,
                    Exhale(action.Inhale,f.Act.BreathPhase,action.Effort));
            foreach (var hit in f.Act.Beats)
            {
                if (hit.Force<=0) continue;
                var at=hit.What switch
                {
                    Performer.Touch.Hammer when f.Act.Tool==Performer.Kit.Mallet=>f.Act.ToolTip,
                    Performer.Touch.EarthIn or Performer.Touch.EarthOut when f.Act.Tool==Performer.Kit.Spade=>f.Act.ToolTip,
                    Performer.Touch.Handle when f.Act.Tool==Performer.Kit.Wrench=>f.Act.ToolTip,
                    _=>hit.At
                };
                if (hit.What is Performer.Touch.Boot or Performer.Touch.Land)
                {
                    Step(f,at,hit.Left,hit.Force);
                    continue;
                }
                bool handling=hit.What==Performer.Touch.Handle;
                action.Handle|=handling;
                if (contactBlend<=0) continue;
                var tone=FoleyTone.Cloth;
                float force=hit.Force;
                switch (hit.What)
                {
                    case Performer.Touch.EarthIn:
                        action.Soil=f.LastRoom<0 && Mathf.Abs(at.y-f.Fall.Surface.Floor(at))<.18f*f.Stature;
                        if (!action.Soil) continue;
                        tone=Foley?.Blade(at.Ground()) ?? FoleyTone.Spade;
                        break;
                    case Performer.Touch.EarthOut:
                        float floor=f.Fall.Surface.Floor(at);
                        bool cast=action.Soil && at.y>floor;
                        action.Soil=false;
                        if (!cast) continue;
                        effects.Soil(at,floor,f.Act.ToolWay,game.Ticks+tickFraction,contactBlend);
                        tone=FoleyTone.CastSoil;
                        break;
                    case Performer.Touch.Hammer:
                    case Performer.Touch.Handle:
                        if (action.Building && f.LastRoom<0)
                            effects.CraftDust(at,handling ? FieldEffects.Silt : FieldEffects.Sawdust,
                                game.Ticks+tickFraction,contactBlend*f.Opacity*.56f);
                        if (!handling) tone=f.Act.Other==Performer.Kit.Picket ? FoleyTone.Iron : FoleyTone.Knock;
                        else if (f.Helping) tone=Dressing(f);
                        else if (f.Act.Tool==Performer.Kit.Wrench) (tone,force)=Fitting(f);
                        else if (f.Act.Tool==Performer.Kit.Bag) tone=hit.Force>.5f ? FoleyTone.Sandbag : FoleyTone.Canvas;
                        break;
                    case Performer.Touch.Bolt: tone=FoleyTone.Charge; break;
                    case Performer.Touch.Magazine: tone=f.Act.MagazineSound; break;
                    case Performer.Touch.Pouch: tone=FoleyTone.Canvas; break;
                    case Performer.Touch.Weapon: tone=FoleyTone.Detent; break;
                }
                Foley?.Offer(tone,at,force*f.Opacity,f.Phase);
            }
        }

        // He presses on the wound, opens the pouch after a quarter, wraps in the third and pulls it tight twice.
        FoleyTone Dressing(Figure f)
        {
            ref var action=ref f.Action;
            if (game.Ticks<action.Quiet) return FoleyTone.Cloth;
            action.Quiet=game.Ticks+Production.TicksPerSecond/2;
            float now=action.Care, before=now<action.Cared ? 0 : action.Cared;
            action.Cared=now;
            bool Passed(float at) => before<at && now>=at;
            return Passed(.55f) || Passed(.75f) ? FoleyTone.Strap : Passed(.25f) ? FoleyTone.Pouch : FoleyTone.Dress;
        }

        // He turns or strikes, looks, feels for the next bolt: one to five seconds, short pauses oftener.
        (FoleyTone tone,float force) Fitting(Figure f)
        {
            if (game.Ticks<f.Action.Quiet) return (FoleyTone.Cloth,.3f);
            float roll=TrenchBanks.Roll((uint)f.Person.Key,game.Ticks);
            f.Action.Quiet=game.Ticks+(int)(Production.TicksPerSecond*1.2f*Mathf.Pow(4,roll));
            return (f.Act?.Tool==Performer.Kit.Wrench && roll<.6f ? FoleyTone.Ratchet : FoleyTone.Clank,f.Act!=null ? .55f : .9f);
        }

        internal static FoleyTone Tread(Battlefield map,Vector2 point,bool onStructure)
        {
            if (onStructure || map.CutWeight(point)>Battlefield.TrenchBank) return FoleyTone.Boards;
            return map.OnRoad(point) ? FoleyTone.Grit : map.Snow(point) ? FoleyTone.Snow : FoleyTone.Turf;
        }

        void Step(Figure f,Vector3 at,bool left,float load)
        {
            var foot=at.Ground();
            var forward=(f.Act.At(left ? Takes.ToeL : Takes.ToeR)-f.Act.At(left ? Takes.FootL : Takes.FootR)).Ground().normalized;
            var course=f.Velocity.normalized;
            var map=game.Map;
            bool onStructure=StepRun.OnStructure(map,foot,f.LastRoom,f.LastFloor);
            var tone=Tread(map,foot,onStructure);
            if (tone!=FoleyTone.Boards)
                effects.Bootprint(foot,forward,f.Stature,f.LastRoom<0 ? f.Fall.Surface : null,course);
            if (groundBlend<=0) return;
            if (f.QuietSteps) load*=.45f;
            var sound=onStructure ? f.Fall.Surface.Underfoot(map.Structures[f.LastRoom],f.LastFloor) : tone;
            Foley?.Offer(sound,at,load*f.Opacity,f.Phase+(left ? 0 : .39f));
            float drag=load-.63f;
            if (tone!=FoleyTone.Boards && drag>0)
                effects.Scuff(at,course.World(0),tone,game.Ticks+tickFraction,drag*contactBlend);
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
                    for (int i=dug;i<work.Spits.Count;i++)
                    {
                        var (a,b,_)=map.Cuts[work.Spits[i].cut];
                        var at=GroundPoint(map,(a+b)*.5f);
                        if (Particles<=0 || !air.Contains(at,2)) continue;
                        Excavate(at,(b-a).normalized,work.LastWorkTick,i);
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
                if (work.Line) lineProgress.Add((work,work.Spits.Count));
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
            if (along==Vector2.zero) return;
            var outward=Vector2.Perpendicular(along)*((metre&1)==0 ? 1 : -1);
            var bank=floor.Ground()+outward*(Blueprint.Of(Works.Trench).Radius*.88f);
            if (!map.Size.Inside(bank)) return;
            var rim=GroundPoint(map,bank);
            uint previous=SiteSeed(floor,tick);
            var start=floor+Vector3.up*.86f;
            var dust=SurfaceDust(bank,Soil(.57f));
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
            if (Particles<=0 || strength<=0 || !map.Size.Inside(at.Ground())) return;
            tint.a=.36f*strength;
            tint=SurfaceDust(at.Ground(),tint);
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
                tint.a=complete ? .43f : .29f;
                var dust=SurfaceDust(spot,tint);
                if (dust.a<=HalfAlphaStep) continue;
                // Let the settling front reach individual feet at different times.
                float grain=Variation(turn,i);
                float size=Mathf.Clamp(radius*(.1f+.05f*grain),.14f,.54f);
                ref var puff=ref Add(Kind.Dust,foot,dir.World(.32f)*(1.1f+Noise()),tick+2*grain,
                    complete ? .9f : .54f,size,dust);
                puff.Grow=size*1.65f;
                puff.Drag=3;
            }
            noise=previous;
        }

        internal void Scuff(Vector3 at,Vector3 course,FoleyTone surface,float tick,float force)
        {
            if (Particles<=0) return;
            bool snow=map.Snow(at.Ground());
            if (surface==FoleyTone.Grit)
                Cloud(at+Vector3.up*.035f,-course*.31f+Vector3.up*.21f,tick,.4f,.051f,.33f,2,
                    new Color(.67f,.57f,.42f,force*.54f));
            else if (force>.19f)
                Clod(at+Vector3.up*.024f,-course*.53f+Vector3.up*(.43f+force)+Scatter()*.18f,tick,at.y,.014f,
                    snow ? new Color(.8f,.84f,.9f,.62f) : new Color(.28f,.21f,.125f,.62f),.18f);
        }

        internal void Soil(Vector3 at,float floor,Vector3 cast,float tick,float detail)
        {
            if (Particles<=0 || map.Bridge(at.Ground())) return;
            for (int i=0;i<5;i++)
            {
                var flight=cast*(.62f+Noise())+Scatter()*.46f;
                Clod(at,flight,tick,floor,.013f+Noise()*.023f,
                    new Color(.32f,.224f,.13f,.86f*detail),.42f);
            }
        }
    }
}
