using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What fired a round, for how it looks and sounds: a tank's main gun is
    // the Cannon, the lighter armour's quick-firing gun the Autocannon, and an
    // anti-tank team's shot at a vehicle a Launcher.
    public enum Weapon { Rifle, Marksman, Machinegun, Cannon, Autocannon, Launcher, MountedGun }
    // A round leaving the field through open air has no landing effect.
    public enum Strike { Ground, Wall, Person, Armor, Pass }

    internal enum FireMode : byte { Measured, Single, FollowUp, Rapid, Dump, Grazing, Suppress }

    // The load is part of personal Ammo. A shared belt limits barrel use,
    // while each crew member still pays for their own rounds.
    internal struct Magazine
    {
        internal int Loaded, ReloadUntil;
        internal FireMode Mode;
        internal int Fired;
        internal float Accuracy => Mode==FireMode.Dump && Fired>3 ? 1/(1+.32f*(Fired-3)) : 1;

        internal static (int capacity,int swap) Size(Role role,bool gun) =>
            gun ? (60,100) : role==Role.Sniper ? (10,60) : (30,48);

        internal int Reload(int tick,int swap,bool dry)
        {
            Loaded=0;
            ReloadUntil=dry ? -1 : tick+swap;
            return tick+swap;
        }

        internal void Advance(int tick,int stock,Role role,bool gun)
        {
            // A mortar mission or a different post can also draw from this stock.
            if (Loaded>stock) Loaded=stock;
            if (Loaded>0) return;
            var (capacity,swap)=Size(role,gun);
            if (stock==0) { ReloadUntil=-1; return; }
            if (ReloadUntil<0) ReloadUntil=tick+swap;
            if (tick<ReloadUntil) return;
            Loaded=Mathf.Min(capacity,stock);
            ReloadUntil=0;
        }
    }

    // The core knocks people off their feet. Fragments and pressure travel farther.
    internal sealed class BlastCharge
    {
        internal static readonly BlastCharge Autocannon=new(scale:.3f,core:1.5f,fragments:2,radius:3.5f,reach:4,severity:.32f);
        internal static readonly BlastCharge Grenade=new(scale:1,core:2,fragments:5,radius:4.5f,reach:8,severity:.87f);
        internal static readonly BlastCharge Mortar=new(scale:1.4f,core:6,fragments:81,radius:40,reach:55,severity:.6f);
        internal static readonly BlastCharge Howitzer=new(scale:1.7f,core:6,fragments:72,radius:32,reach:44,severity:.68f);
        internal static readonly BlastCharge Rocket=new(scale:1.15f,core:3,fragments:18,radius:13,reach:20,severity:.4f);
        internal static readonly BlastCharge Tank=new(scale:1.85f,core:7,fragments:81,radius:40,reach:55,severity:.75f,shock:280);
        internal static readonly BlastCharge Hellfire=new(scale:3.25f,core:14,fragments:216,radius:45,reach:65,severity:1,shock:720);

        internal readonly float Scale,Core,Fragments,FragmentRadius,PressureRadius,Severity,Shock;

        BlastCharge(float scale,float core,float fragments,float radius,float reach,float severity,float shock=0)
        {
            Scale=scale; Core=core; Fragments=fragments; FragmentRadius=radius;
            PressureRadius=reach; Severity=severity; Shock=shock;
        }
    }

    public readonly struct Shot
    {
        // One simulation clock for the travelling effect, sound and impact.
        internal const int MaxFlight=26, RetentionTicks=MaxFlight+10;
        internal readonly int FlightTicks;
        internal int LandingTick => Tick+FlightTicks;
        internal float Flight => FlightTicks*Skirmish.Step;
        public readonly Vector3 Muzzle, Impact;
        public readonly int Side, Tick;
        public readonly bool Hit, Sniper, BlastRound;
        readonly byte flank;
        internal BlastCharge Charge => Weapon==Weapon.Autocannon ? BlastCharge.Autocannon :
            Weapon==Weapon.Cannon && BlastRound ? BlastCharge.Tank : null;
        // Whether any of our people can see who fired. A round from out of
        // sight shows only where it lands and is heard only as it goes by.
        public readonly bool Seen;
        public readonly Weapon Weapon;
        internal bool Travelling => Weapon is Weapon.Cannon or Weapon.Autocannon or Weapon.Launcher or Weapon.MountedGun;
        public readonly Strike Strike;
        internal int ArmorDamage => Strike!=Strike.Armor || !Hit ? 0 :
            Weapon==Weapon.Cannon ? (BlastRound ? 2 : 8) : Weapon==Weapon.Launcher ? 7+flank : Weapon==Weapon.Autocannon ? 1 : 0;
        // Measure the incoming bearing against the hull, independent of turret traverse.
        static byte Flank(Weapon weapon,Person plate,Vector3 muzzle,Vector3 impact)
        {
            if (weapon!=Weapon.Launcher || plate==null || !Profile.Armored(plate.Team.Role)) return 0;
            var incoming=(muzzle-impact).Ground();
            float dot=Vector2.Dot(plate.Facing,incoming);
            bool side=2*dot*dot<incoming.sqrMagnitude;
            if (!side && dot>=0) return 0;
            // Light armour protects the front. An exposed side can lose the hull in one hit.
            if (plate.Team.Role!=Role.Tank) return 5;
            return side ? (byte)3 : (byte)6;
        }

        internal bool SameArmorDamage(in ShotPath path) => flank==Flank(Weapon,path.Contact,Muzzle,path.Point);

        // Rendering handles only. Resolve the two ends independently against
        // our roster or this frame's visible figures, never hidden actors.
        internal readonly int Shooter, Slot, StruckVehicle, StruckSide;
        internal int Vehicle => Slot<0 ? Shooter : -1;
        // The scenery index keeps wall effects on the intended facade.
        internal readonly int WallId;
        internal readonly CoverMaterial Material;
        internal readonly Vector3 ImpactNormal, Bend;
        // One spent round, never a second launch. Only observers of both ends get the path.
        internal readonly Vector3 Deflection;
        internal readonly bool Deflected, DeflectionStopped;
        // With no visible trajectory, fit impact marks along the witnessed face.
        internal Vector3 ImpactTangent => Impact.Equals(Muzzle) ? -ImpactNormal : Impact-Muzzle-Bend;
        internal readonly bool Anchored, DepartureOnly;
        internal readonly int Restart;
        internal readonly float Progress;

        internal Shot(Vector3 muzzle,Vector3 impact,int side,int tick,bool hit,bool seen,Weapon weapon,Strike strike,
            int shooter=-1,bool sniper=false,int wallId=-1,bool blastRound=false,int struckVehicle=-1,int slot=-1,
            ShotPath? path=null,int? struckSide=null)
        {
            StruckVehicle=struckVehicle;
            // Only staged two-army shots can supply a hull handle without a recipient.
            StruckSide=path?.Contact?.Team.Side ?? struckSide ?? (struckVehicle>=0 ? -side : 0);
            Muzzle=muzzle; Impact=impact; Side=side; Tick=tick; Hit=hit; Seen=seen; Weapon=weapon; Strike=strike;
            Shooter=shooter;
            Slot=slot;
            Sniper=sniper; BlastRound=blastRound;
            flank=Flank(weapon,path?.Contact,muzzle,impact);
            WallId=wallId;
            Material=path?.Material ?? default;
            ImpactNormal=path?.Normal ?? default;
            Deflection=default;
            Deflected=DeflectionStopped=false;
            // A simulated chassis contact is already on the incoming face.
            // Pose-only replays can still provide the centre for the rig to resolve.
            Anchored=path.HasValue && (path.Value.Anchored || strike==Strike.Armor);
            DepartureOnly=false;
            Restart=0;
            Progress=0;
            Bend=path?.Bend ?? (weapon==Weapon.Launcher ? ShotPath.Arc(impact-muzzle) : default);
            FlightTicks=Duration(weapon,Vector3.Distance(muzzle,impact));
        }

        static int Duration(Weapon weapon,float span) => weapon switch
        {
            Weapon.Launcher => Mathf.Clamp(Mathf.RoundToInt(4+span*.15f),5,MaxFlight),
            Weapon.Cannon => Mathf.Clamp(Mathf.RoundToInt(2+span*.075f),3,MaxFlight),
            Weapon.Autocannon => Mathf.Clamp(Mathf.RoundToInt(2+span*.036f),2,MaxFlight),
            Weapon.MountedGun => Mathf.Clamp(Mathf.RoundToInt(1+span*.03f),1,MaxFlight),
            _ => Mathf.Clamp(Mathf.RoundToInt(1+span*.03f),1,3)
        };

        internal float Fraction(float elapsed)
        {
            if (elapsed<Restart && Restart>0) return Progress*Mathf.Clamp01(elapsed/Restart);
            float t=Mathf.Clamp01((elapsed-Restart)/(FlightTicks-Restart));
            if (Weapon is Weapon.Cannon or Weapon.Autocannon) t*=1+.13f*(1-t);
            return Mathf.Lerp(Progress,1,t);
        }

        // Change the contact, never the launch. Carry the distance already
        // flown into the new clock so the tracer cannot jump backwards.
        internal Shot(in Shot source,in ShotPath path,Strike strike,int vehicle,int elapsed,float after,bool transferred)
        {
            this=source;
            Impact=path.Point;
            Bend=path.Bend;
            Anchored=true;
            Strike=strike;
            Hit=strike is Strike.Armor or Strike.Person;
            StruckVehicle=vehicle;
            StruckSide=path.Contact?.Team.Side ?? 0;
            flank=Flank(Weapon,path.Contact,Muzzle,Impact);
            WallId=path.Wall?.Id ?? -1;
            Material=path.Material;
            ImpactNormal=path.Normal;
            if (source.Strike==strike && source.Impact.Equals(Impact)) return;
            Restart=elapsed;
            Progress=path.Time>0 ? Mathf.Clamp01(after/path.Time) : 0;
            // Small movements change the contact without continually postponing it.
            if (path.Time<=after) FlightTicks=elapsed+1;
            else if (source.Strike!=strike || !Hit || transferred)
                FlightTicks=Mathf.Max(elapsed+1,Duration(Weapon,Vector3.Distance(Muzzle,Impact)));
        }

        // Only the launch direction survives. No plate position, normal, handle or impact cue.
        internal Shot(in Shot launch,Vector3 aim) : this(launch.Muzzle,launch.Muzzle+(aim-launch.Muzzle).normalized,
            launch.Side,launch.Tick,false,launch.Seen,launch.Weapon,Strike.Pass,launch.Shooter,launch.Sniper,
            blastRound:launch.BlastRound,slot:launch.Slot)
        {
            DepartureOnly=true;
        }

        // Reuse the physical flight clock even if this viewer missed the previous contact.
        internal Shot(in Shot flight,in Shot launch,int vehicle)
        {
            this=flight;
            Seen=launch.Seen;
            Shooter=launch.Shooter;
            StruckVehicle=vehicle;
        }

        // An unseen launch has no rig or trajectory. Keep the event clock
        // and any witnessed impact, even after a moving plate changes the hit.
        internal Shot(in Shot report)
        {
            this=report;
            Muzzle=Impact=report.DepartureOnly ? default : report.Impact;
            flank=0;
            Shooter=Slot=-1;
            Deflection=default;
            DeflectionStopped=false;
            Bend=default;
            Restart=0;
            Progress=0;
        }

        internal Shot(in Shot shot,Vector3 deflection,bool stopped)
        {
            this=shot;
            Hit=false;
            Deflected=true;
            Deflection=deflection.sqrMagnitude>=.08f*.08f ? deflection : default;
            DeflectionStopped=stopped;
        }

        // Moving the ends onto the rendered meshes must not change flight time.
        internal Shot(in Shot source,Vector3 muzzle,Vector3 impact)
        {
            this=source;
            Muzzle=muzzle;
            Impact=impact;
            if (!Anchored && Weapon==Weapon.Launcher) Bend=ShotPath.Arc(impact-muzzle);
        }
    }

    public readonly struct Grenade
    {
        public const int Flight=20, Fuse=30;
        internal const int RetentionTicks=50;
        internal const float Radius=.06f;
        internal static readonly Vector3 Arc=Vector3.up*14;
        public readonly Vector3 From, Landing;
        public readonly int Side, Tick;
        internal readonly int Release, ThrowerKey;
        internal readonly int SupportStage;
        readonly Vector3 origin,aim;
        readonly float contact,descent,ledge,resume,lift;
        readonly int dropTick;
        internal bool LostSupport => dropTick!=0;
        public int Explosion => Tick+Fuse;

        internal Grenade(Vector3 from,Vector3 landing,int side,int tick,Vector3? aim=null,float contact=1,int throwerKey=-1,
            int stage=0,float? bend=null)
        {
            From=from; Landing=landing; Side=side; Tick=tick;
            origin=from;
            resume=0;
            lift=bend ?? Arc.y;
            SupportStage=stage;
            ThrowerKey=throwerKey;
            // Art/rig.py raises the throwing hand over the first 40% of the clip.
            Release=tick+Flight*2/5;
            this.aim=aim ?? landing;
            this.contact=contact;
            dropTick=0;
            ledge=0;
            // A clear arc can end over a hatch. Continue down at its arrival speed within the same flight.
            descent=contact==1 ? Mathf.Max(0,this.aim.y-landing.y)/Mathf.Max(1,lift+from.y-this.aim.y) : 0;
        }

        internal Grenade(in Grenade prior,in Grenade tail,int now)
        {
            this=tail;
            From=prior.From;
            Release=prior.Release;
            resume=Mathf.InverseLerp(Release,Tick+Flight,now);
            origin=prior.At(Tick+resume*Flight);
        }

        internal void Remaining(int now,out Vector3 from,out Vector3 to,out Vector3 bend)
        {
            float t=Mathf.InverseLerp(Release,Tick+Flight,now);
            from=At(Tick+t*Flight);
            float phase=Mathf.InverseLerp(resume,1,t)*(1+descent);
            // A grenade already sliding down a wall cannot resume its forward arc.
            to=phase>=contact ? from : aim;
            bend=phase>=contact ? default : Vector3.up*(lift*(1-phase)*(1-phase));
        }

        internal Grenade(in Grenade round,int release)
        {
            this=round;
            Release=release;
        }

        internal Grenade(in Grenade round,int tick,float stop)
        {
            this=round;
            dropTick=tick;
            ledge=round.Landing.y;
            // The fuse can expire in midair, before the grenade reaches the rubble.
            Landing=round.Landing.Ground().World(Mathf.Max(stop,FallHeight(Explosion)));
            if (Side==0) From=Landing;
        }

        float FallHeight(float tick)
        {
            float seconds=(tick-dropTick)*Skirmish.Step;
            return ledge-.5f*Shell.Gravity*seconds*seconds;
        }

        public Vector3 At(float tick)
        {
            var rest=Landing;
            if (LostSupport)
            {
                if (tick>=dropTick) return Landing.Ground().World(Mathf.Max(Landing.y,FallHeight(tick)));
                rest.y=ledge;
            }
            float t=Mathf.Clamp01((tick-Tick)/Flight);
            if (t>=1 || Side==0) return rest;
            if (t<resume) return ShotPath.At(From,origin,Arc*(resume*resume),t/resume);
            t=Mathf.InverseLerp(resume,1,t)*(1+descent);
            if (t>=1) return descent>0 ? Vector3.Lerp(aim,rest,(t-1)/descent) : rest;
            if (t<contact) return ShotPath.At(origin,aim,Vector3.up*lift,t);
            // A wall stops forward travel. Show the drop onto the nearest ledge or ground.
            float fall=(t-contact)/(1-contact);
            return Vector3.Lerp(ShotPath.At(origin,aim,Vector3.up*lift,contact),rest,fall*fall);
        }
    }

    public readonly struct VisibleEnemy
    {
        public readonly int Key, Side;
        readonly int orderId;
        internal Profile Stats => Profile.Orders[orderId];
        public readonly Role Role;
        public readonly Motion Motion;

        internal VisibleEnemy(Person p,float fraction,int tick)
        {
            Key=p.Key; Side=p.Team.Side; Role=p.Team.Role; orderId=p.Team.Stats.Member(p.Slot).OrderId;
            Motion=new Motion(p,fraction,tick,forView:true);
        }
    }

    // Local targeting and the camera use the same window apertures and terrain
    // test. People notice what is in front of them and what gives itself away:
    // someone standing in the open is picked out at the full sight radius,
    // someone crouched, prone or dug in only closer, and anyone firing from
    // much further. The camera (overall) shows what is in plain sight of any of
    // our people, all round them, and a hidden figure a little further out than
    // they would pick it out themselves; their own targets and reports still
    // come from what each of them notices. A command-post report is never a firing cue.
    internal readonly struct Look
    {
        public readonly Vector2 Eye;
        public readonly float Radius;
        internal readonly Vector2 Recon;
        internal const float ReleaseMargin=.06f, Close=12, CloseSquared=Close*Close;
        readonly Person observer;
        internal Person Observer => observer;
        readonly Structure window;
        readonly int tick;
        readonly bool overall;

        public Look(Person p,int tick,bool overall=false)
        {
            observer=p;
            this.tick=tick;
            this.overall=overall;
            window=p.Inside ? p.Building : null;
            Eye=p.Aperture;
            Recon=p.MemberRole==Role.Scout ? p.ReconDirection(tick) : default;
            Radius=Reach(p,window,p.Lift)+(Recon.sqrMagnitude>0 ? Person.ReconBonus : 0);
        }

        // Radius bounds the search. Only rays down the optic get its extra reach.
        float ReachToward(Vector2 delta) => Recon.sqrMagnitude==0 ||
            Vector2.Dot(Recon,delta)>=Person.ReconCos*delta.magnitude ? Radius : Radius-Person.ReconBonus;

        internal static float Reach(Person p,Structure window,float lift)
        {
            float radius=p.Sight;
            if (window!=null)
                radius+=(window.CanAdapt ? 20+4*lift : 8+2.4f*window.Floor)+4*window.Fortification;
            return p.Spotter ? radius+22 : radius;
        }

        internal static bool InReach(float distanceSquared,float reach,Structure into=null,int post=-1) =>
            distanceSquared<=reach*reach*(into==null ? 1 : into.IsRoof(post) ? .72f : .38f);

        internal bool TryWitness(Battlefield map,Person enemy,ref Person.SightMemory sight,Vector2 point,ref float? exposure)
        {
            if (observer==sight.LiveWitness) return false;
            // FindWitness already tested the only observer with a release margin.
            var delta=point-Eye;
            float distanceSquared=delta.sqrMagnitude,reach=ReachToward(delta);
            if (!InReach(distanceSquared,reach)) return false;
            if (!exposure.HasValue)
            {
                exposure=Conspicuous(enemy);
                Debug.Assert(overall && !observer.Ducked && exposure.Value<=1);
            }
            if (window==null && !enemy.Inside)
            {
                float share=Exposure(enemy,delta,distanceSquared,exposure);
                if (share!=1 && !InReach(distanceSquared,reach*share)) return false;
                if (!GroundSight(map,enemy,point)) return false;
            }
            else if (!Spot(map,enemy,point,exposure,false,out _)) return false;
            sight.Witness=observer;
            return true;
        }

        bool GroundSight(Battlefield map,Person subject,Vector2 point) =>
            map.ClearGroundSight(Eye,observer.Team.Stats.Eye,observer.SightGround(map,Eye),
                point,subject.Team.Stats.Eye+subject.Lift,subject.SightGround(map,point),
                ref Person.SightBlocker(observer,subject),!Eye.Equals(observer.Previous) || !point.Equals(subject.Previous));

        public bool Sees(Battlefield map,Person p,bool retainWitness=true) =>
            Spot(map,p,p.Aperture,null,retainWitness,out bool blocked) && !blocked;

        // A visible contact can warrant a report even when the weapon
        // cannot clear the sill. Keep both results from the same look.
        internal bool Spot(Battlefield map,Person p,out bool blocked,Skirmish game=null) =>
            Spot(map,p,p.Aperture,out blocked,game);

        // No sight into the hallway. A brief duck can preserve a lock on
        // the same opening, but cannot expose anyone new to the camera.
        internal static bool Hidden(Person p,bool tracking=false) => p.Aboard || (p.Inside && !p.AtPost
            ? !p.CrossingDoor || p.Building.Contains(p.Position) : p.Ducked && !tracking);

        bool Spot(Battlefield map,Person p,Vector2 point,float? exposure,bool retainWitness,out bool blocked)
        {
            blocked=false;
            bool tracking=p==observer.Target && tick<observer.LookUntil;
            if (!exposure.HasValue && Hidden(p,!overall && tracking)) return false;
            // A doorway crossing uses ordinary point sight, even for a tracked contact.
            bool doorway=p.Inside && !p.AtPost;
            var delta=point-Eye;
            float d=delta.sqrMagnitude;
            if (!InArc(delta,d,tracking && !doorway)) return false;
            var into=p.Inside && !doorway ? p.Building : null;
            float reach=ReachToward(delta), limit=doorway ? 1 : 1+ReleaseMargin;
            if (!InReach(d,reach*limit,into,p.Post)) return false;
            float share=Exposure(p,delta,d,exposure);
            Debug.Assert(share<=1);
            // Memory only extends recognition beyond the unaided range.
            if (share<limit && !InReach(d,reach*share,into,p.Post))
            {
                bool following=overall ? retainWitness && observer==p.SightFor(observer.Team.Side).Witness : tracking ||
                    observer.Seen is Sighting last && last.Key==p.Key && tick-last.At<Person.ContactMemory &&
                    (last.Position-p.Position).sqrMagnitude<64;
                if (!following || !InReach(d,reach*(Mathf.Lerp(share,1,.75f)+ReleaseMargin),into,p.Post)) return false;
            }
            if (doorway) return TracePoint(map,point,p.Team.Stats.Eye,null,-1,null,out _);
            if (window==null && into==null) return GroundSight(map,p,point);
            var launch=!overall && window!=null ? LaunchAt(observer,p.Team.Stats,p.Facing) : null;
            float height=window!=null && !p.Inside ?
                Skirmish.BodyHeight(map,p,tick) : p.Team.Stats.Eye+p.Lift;
            return TracePoint(map,point,height,into,p.Post,launch,out blocked,target:p);
        }

        internal static (Role role,Vector2 facing)? LaunchAt(Person watcher,Profile stats,Vector2 facing) =>
            watcher.Launcher && stats is { Human:false } ? (stats.Family,facing) : null;

        // Only live fire control checks moving plates. Sight and reports remain independent.
        internal bool Spot(Battlefield map,Person p,Vector2 point,out bool blocked,Skirmish game)
        {
            if (!Spot(map,p,point,null,true,out blocked)) return false;
            if (!blocked && game!=null && !observer.Ducked && !p.Ducked &&
                window?.Model is "MGNest" or "Bunker" && (observer.Gunner || observer.Launcher && !p.Team.Stats.Human))
                blocked=game.MountBlocked(observer,p);
            return true;
        }

        // Only posture is shared between witnesses. A flank for one can be in plain view of another.
        float Exposure(Person p,Vector2 delta,float d,float? posture)
        {
            if (observer.Target==p) return 1;
            float share=posture ?? Conspicuous(p);
            if (d<=CloseSquared || !p.Team.Stealth || p.Stance==Stance.Stand || p.Exposed || !p.Sneaking(tick) ||
                p.AtPost && p.Building.IsRoof(p.Post) || p.Team.Side==observer.Team.Side) return share;
            bool cover=p.Sheltered || p.CrossingDoor || p.Building!=null && (p.Position-p.Building.Door).sqrMagnitude<=4;
            var facing=observer.TurretFacing!=Vector2.zero ? observer.TurretFacing : observer.Facing;
            float advantage=cover ? 1 : Mathf.InverseLerp(.7f,0,Vector2.Dot(facing,delta)/delta.magnitude);
            float concealment=p.Team.Role is Role.Scout or Role.Sniper ? .42f : .26f;
            return share*(1-concealment*advantage*(1-p.FlareLight));
        }

        // How far off someone can be picked out, as a share of the sight radius.
        float Conspicuous(Person p)
        {
            if (!p.Team.Stats.Human || p.Inside) return 1;
            float share=p.Stance==Stance.Prone ? .55f : p.Stance==Stance.Crouch ? .8f : 1;
            if (p.FlareLight>0) share=Mathf.Lerp(share,1,p.FlareLight);
            if (p.Sheltered) share*=.72f;
            if (p.Velocity.sqrMagnitude>.25f) share=Mathf.Min(1,share*1.25f);
            // The flash and the report give a firer away.
            if (p.RecentlyFired(tick)) share=Mathf.Max(share,.9f);
            return overall ? Mathf.Lerp(share,1,.6f) : share;
        }

        public bool Sees(Battlefield map,Vector2 point,float height,Structure into=null,float share=1,bool tracking=false,int post=-1,
            Battlefield.SurveyMask survey=null) =>
            InView(point,into,share,tracking,post) && TracePoint(map,point,height,into,post,null,out _,survey);

        internal bool InSurvey(Vector2 point) => InView(point,null,1,false,-1);

        bool InView(Vector2 point,Structure into,float share,bool tracking,int post)
        {
            var delta=point-Eye;
            float d=delta.sqrMagnitude;
            if (!InReach(d,ReachToward(delta)*share,into,post) || !InArc(delta,d,tracking)) return false;
            return into==null || post>=0 || Vector2.Dot(point-into.Center,delta)<0;
        }

        bool InArc(Vector2 delta,float d,bool tracking)
        {
            if (window!=null && !observer.WatchingPost) return false;
            if (observer.Ducked && (overall || !tracking || observer.Pinned)) return false;
            // Foot travel and attention can diverge while sidestepping or backing
            // away. Only a known contact can use the last observed bearing.
            if (!overall && window==null && d>CloseSquared && !Profile.Armored(observer.Team.Role))
            {
                float forward=Vector2.Dot(observer.Facing,delta);
                if (forward<0 && forward<-.18f*Mathf.Sqrt(d) &&
                    (!tracking || Vector2.Dot(observer.LookFacing,delta)<=0)) return false;
            }
            return true;
        }

        bool TracePoint(Battlefield map,Vector2 point,float height,Structure into,int post,
            (Role role,Vector2 facing)? launch,out bool blocked,Battlefield.SurveyMask survey=null,Person target=null)
        {
            blocked=false;
            if (window!=null) return Trace(map,window,observer.Post,point,height,into,post,launch,0,out blocked,
                !overall && observer.MountedNest!=null,survey,target);
            if (into!=null && post>=0)
                return Through(map,into,post,Eye,Skirmish.BodyHeight(map,observer,tick));
            return map.ClearSight(Eye,observer.Team.Stats.Eye,point,height+(into?.Floor ?? 0),null,into,survey);
        }

        // Terrain exempts endpoint buildings. Trace their shells from the
        // inset position. Public planning uses static terrain without smoke.
        internal static bool Through(Battlefield map,Structure room,int post,Vector2 point,float height,
            Structure into=null,int other=-1,(Role role,Vector2 facing)? launch=null,float planning=0,bool fixedGun=false) =>
            Trace(map,room,post,point,height,into,other,launch,planning,out bool blocked,fixedGun) && !blocked;

        static bool Trace(Battlefield map,Structure room,int post,Vector2 point,float height,
            Structure into,int other,(Role role,Vector2 facing)? launch,float planning,out bool blocked,bool fixedGun=false,
            Battlefield.SurveyMask survey=null,Person target=null)
        {
            blocked=false;
            if (!room.HasPort(post)) return false;
            var start=room.PortOrigin(post);
            bool opening=into!=null && other>=0;
            if (opening)
            {
                if (!into.Faces(other,start,survey!=null)) return false;
                point=into.PortOrigin(other);
                height=into.PortHeight(other)+into.Storey(other);
            }
            if (!room.Faces(post,point,survey!=null)) return false;
            if (map==null) return planning>0;
            float eye=room.Floor+room.Storey(post)+room.PortHeight(post);
            height+=into?.Floor ?? 0;
            bool clear=planning>0 ? map.ClearView(start,eye,point,height,planning,OnMap(room),OnMap(into)) :
                map.ClearSight(start,eye,point,height,room,into,survey);
            if (!clear) return false;
            var a=start.World(map.SightBase(start,room,survey)+eye);
            var b=point.World(map.SightBase(point,into,survey)+height);
            bool Obstructed(Vector3 from) => ShotPath.Crosses(map,room,from,b) ||
                opening && ShotPath.Crosses(map,into,from,b);
            if (Obstructed(a)) return false;
            // A flank guard can see past the bags while the shared barrel points back through them.
            if (fixedGun && room.Model=="MGNest") blocked=Obstructed(room.NestMuzzle.World(a.y));
            // Sight is to the center. A hit lands on the near hull and can
            // need a much steeper launch over the same parapet.
            else if (launch is { } tank)
            {
                var aim=target!=null ? Skirmish.HullPoint(map,target,a,b) : Skirmish.HullPoint(tank.role,tank.facing,a,b);
                blocked=ShotPath.Crosses(map,room,a,aim,true);
            }
            return true;

            // The commander's public map has its own wall references. Only
            // the terrain exemptions use those, not the current board cuts.
            Structure OnMap(Structure b)
            {
                if (b==null || (uint)b.Id>=(uint)map.Structures.Count) return b;
                var twin=map.Structures[b.Id];
                return twin==b || twin.Center==b.Center && twin.Model==b.Model && twin.Yaw==b.Yaw ? twin : b;
            }
        }
    }

    internal sealed partial class Person
    {
        public Person NextInSector, Target;
        internal Person NextHull;
        internal const float BodyReach=Skirmish.ProneRear+Skirmish.BodyGap*.5f;
        internal float ShotReach => Team.Stats.Human ? BodyReach :
            Team.Vehicle.Plates?.Reach ?? Routes.WreckSize(Team.Role).magnitude;
        internal int DamageTick = -1;
        internal int PendingArmorDamage;
        internal bool LethalHitPending => PendingArmorDamage>0 && Injuries+PendingArmorDamage>=Profile.Durability(Team.Role);
        internal int ThreatenedKey=-1, ThreatUntil;
        internal const int ThreatMemory=180;
        internal Weapon ImpactWeapon;
        const int PressureMemory=66;
        internal int FlinchTick = -1000, LastImpact = -1000, StartleTick = -1000;
        // Cosmetic directions sampled on a direct observation or a gesture.
        // Neither the renderer nor a missed observation follows a live actor.
        internal const int ContactInterval=12, ContactMemory=ContactInterval*2;
        internal const int FireGestureTicks=12, FlashMemory=40;
        internal Vector2 LookFacing, ShotFacing;
        internal Vector2 TurretFacing, PreviousTurret;
        internal float GunSlope;

        // World-space bearing: steering never consumes traverse or restarts aiming.
        internal bool Traverse(int tick)
        {
            if (TurretFacing==Vector2.zero) TurretFacing=Facing;
            PreviousTurret=TurretFacing;
            if (!Mobile || CrewLost) return false;
            var role=Team.Role;
            bool tracking=Target!=null && tick<LookUntil;
            float angle;
            if (tracking)
                angle=Vector2.SignedAngle(TurretFacing,LookFacing);
            else if (DirectedTarget is Sighting order)
                angle=Vector2.SignedAngle(TurretFacing,order.Position-Position);
            else
            {
                float sweep=tick*Skirmish.Step*(role==Role.AFV ? 1.08f : role==Role.Tank ? .52f : .77f)+Key;
                float range=role==Role.AFV ? 51 : role==Role.Warden ? 29 : 20;
                float scan=(Mathf.Sin(sweep)+.27f*Mathf.Sin(sweep*2.37f))*range/(1+Velocity.magnitude*.57f);
                angle=Vector2.SignedAngle(TurretFacing,Rotate(Facing,scan));
            }
            float step=Team.Vehicle.Gun.Traverse*Skirmish.Step;
            if (Crew.GunnerHurt) step*=.5f;
            TurretFacing=Rotate(TurretFacing,Mathf.Clamp(angle,-step,step));
            return tracking && Mathf.Abs(angle)<=step;
        }
        internal int LookUntil;
        internal struct SightMemory
        {
            // A camera preview can change Witness but never LiveWitness.
            internal Person Witness, LiveWitness;
            internal int NextLook;
        }

        // One slot per opposing army in match order, skipping our own.
        SightMemory firstSight, secondSight, thirdSight;
        internal static int SightSlot(int viewer,int owner)
        {
            int i=MatchRules.IndexOf(viewer);
            return i>MatchRules.IndexOf(owner) ? i-1 : i;
        }

        internal ref SightMemory SightFor(int side) => ref SightAt(SightSlot(side,Team.Side));
        internal ref SightMemory SightAt(int i)
        {
            if (i==0) return ref firstSight;
            if (i==1) return ref secondSight;
            return ref thirdSight;
        }

        // The original two-army diagnostics address the only opposing observer.
        public ref Person Witness => ref firstSight.Witness;
        internal ref Person LiveWitness => ref firstSight.LiveWitness;
        internal ref int NextLook => ref firstSight.NextLook;
        public Stance Stance;
        public int FireUntil, ThrowUntil, DiveUntil, NextThrow, Grenades, NextRound, Burst, Bleeding;
        internal int RevealUntil;
        internal bool RecentlyFired(int tick)
        {
            int fired=Mathf.Max(FireUntil,MortarFireUntil);
            return fired>0 && tick<fired+FlashMemory || Team.Stealth && tick<RevealUntil;
        }

        internal bool ThrowInterrupted;
        internal bool ThrowingAt(int tick) => tick<ThrowUntil && !ThrowInterrupted && Mobile &&
            tick>=DiveUntil && (!Inside || AtPost);
        internal const int BurstInterval=3, PauseVariation=22;
        const int DumpReserve=6;
        internal static (int burst,int pause) Cadence(Role role,bool guard,bool distant) =>
            guard ? (distant ? 3 : 7,50) : (role==Role.Sniper ? 1 : 2,33);
        internal static int BurstPause(int pause,float distance,float roll) =>
            (int)((pause+(int)(roll*PauseVariation))*(1+Mathf.Max(0,distance-30)/50));

        internal Magazine PersonalFeed, PostBelt;
        ref Magazine Feed
        {
            get
            {
                if (Emplacement is { } mount) return ref mount.GunBelt;
                if (Gunner && MemberRole!=Role.Guard) return ref PostBelt;
                return ref PersonalFeed;
            }
        }

        internal void AdvanceReload(int tick)
        {
            if (Burst>0 && tick>=FireUntil) BreakBurst(tick);
            if (PersonalFeed.ReloadUntil!=0 || PersonalFeed.Loaded>Ammo || MemberRole==Role.Mortar && Ammo==0)
                PersonalFeed.Advance(tick,Ammo,MemberRole,MemberRole==Role.Guard || Team.Stats.MountedGun);
            if (PostBelt.ReloadUntil!=0 || PostBelt.Loaded>Ammo) PostBelt.Advance(tick,Ammo,MemberRole,true);
            if (Emplacement is { } mount && mount.GunBelt.ReloadUntil!=0)
                mount.GunBelt.Advance(tick,mount.GunStock,MemberRole,true);
        }

        float SingleShotRange => RifleRange*(Temper==Disposition.Careful ? .4f : .5f);

        internal bool SettlingOnMarch(float distanceSquared) =>
            steadyTicks<ContactInterval && MemberRole is Role.Line or Role.Engineer && !Gunner && !Pinned && ActiveBurst==0 &&
            distanceSquared>SingleShotRange*SingleShotRange && Walking && Duty==Duty.Moving && OnMarch;

        FireMode SelectFire(Person enemy,int tick,float distance,bool gun,bool suppressing)
        {
            if (suppressing) return FireMode.Suppress;
            bool moving=enemy.Velocity.sqrMagnitude>.25f;
            if (gun) return distance>45 && moving ? FireMode.Grazing : FireMode.Measured;
            if (Ammo<Refill) return FireMode.Single;
            if (MemberRole==Role.Sniper)
                return distance<18 ? FireMode.FollowUp : FireMode.Measured;
            bool covered=enemy.AtPost || enemy.InTrench || enemy.Sheltered || enemy.Stance==Stance.Prone;
            bool careful=Temper==Disposition.Careful;
            bool alarmed=tick<glanceUntil || Strain>=.4f && !Pinned;
            if (distance<18 || distance<=24 && (alarmed || Temper==Disposition.Impulsive || enemy.InTrench || enemy.AtPost))
                return FireMode.Dump;
            // Beyond half rifle range, settle each shot instead of pairing rounds.
            if (distance>SingleShotRange || covered && (careful || Experience>=Profile.Grades[2].xp))
                return FireMode.Single;
            if (distance<=45 && !careful &&
                (moving || enemy.Exposed || !covered && (tick<enemy.FireUntil || Temper==Disposition.Impulsive)))
                return FireMode.Rapid;
            return FireMode.Measured;
        }

        internal FireMode Cycle(int tick,float distance,float roll,Person enemy,bool suppressing=false)
        {
            bool mounted=Team.Stats.MountedGun;
            bool gun=mounted || MemberRole==Role.Guard || Gunner;
            var mount=Emplacement;
            int stock=mount?.GunStock ?? Ammo;
            ref var feed=ref Feed;
            var (capacity,swap)=Magazine.Size(MemberRole,gun);
            if (feed.Loaded==0) feed.Loaded=Mathf.Min(capacity,stock+1);
            int burst=mount?.GunBurst ?? Burst;
            if (burst==0 || suppressing!=(feed.Mode==FireMode.Suppress))
            {
                feed.Mode=SelectFire(enemy,tick,distance,gun,suppressing);
                feed.Fired=0;
                if (mount==null) burst=0;
            }
            var (count,pause)=Cadence(MemberRole,gun,distance>45);
            int interval=BurstInterval;
            switch (feed.Mode)
            {
                case FireMode.Single: count=1; break;
                case FireMode.FollowUp: count=2; interval=5; break;
                case FireMode.Grazing: count=5; pause=42; break;
                case FireMode.Rapid: count=3+(int)(roll*3); interval=2; pause=23; break;
                case FireMode.Suppress: count=gun ? 12 : 5; interval=gun ? BurstInterval : 2; pause=24; break;
                case FireMode.Dump:
                    count=Strain>=.4f || Temper==Disposition.Impulsive ? feed.Loaded : 15;
                    interval=2;
                    break;
            }
            if (mounted)
            {
                var station=Team.Vehicle.Gun;
                interval=station.IntervalTicks;
                count=distance>station.Range*.6f ? station.Burst/2 : station.Burst;
                pause=33;
            }
            if (burst==0) burst=count;
            ++feed.Fired;
            feed.Loaded=Mathf.Min(feed.Loaded-1,stock);
            burst=Mathf.Min(burst-1,feed.Loaded);
            FireUntil=tick+FireGestureTicks;
            NextRound=tick+(burst>0 ? interval : BurstPause(pause,distance,roll));
            if (feed.Loaded==0 || burst==0 && feed.Mode==FireMode.Dump && feed.Loaded<DumpReserve)
                NextRound=Mathf.Max(NextRound,feed.Reload(tick,swap,stock==0));
            if (mount!=null)
            {
                mount.GunBurst=burst;
                mount.GunReadyAt=NextRound;
            }
            else Burst=burst;
            return feed.Mode;
        }

        internal void BreakBurst(int tick)
        {
            // Losing sight mid-burst still requires settling the rifle.
            if (Burst>0 && PersonalFeed.Mode==FireMode.Dump && PersonalFeed.Fired>=6)
                NextRound=Mathf.Max(NextRound,PersonalFeed.Loaded<DumpReserve ?
                    PersonalFeed.Reload(tick,Magazine.Size(MemberRole,false).swap,Ammo==0) : tick+FireGestureTicks);
            Burst=PersonalFeed.Fired=PostBelt.Fired=0;
        }

        internal bool SpendRound()
        {
            if (Ammo<=0) return false;
            LastBlast=BlastAmmo>0 && (Ammo==BlastAmmo || Target?.Team.Stats.Human==true);
            if (LastBlast) --BlastAmmo;
            --Ammo;
            return true;
        }

        public bool Dragging;
        public Vector2 Aperture => AtPost ? Building.Window(Post) : Position;
        Battlefield sightMap;
        Vector2 sightPoint;
        int sightCuts;
        float sightGround;

        // Both directions try the last blocking cell first. Aliases only change which cell is retested.
        readonly Battlefield.SightHint[] sightBlockers=new Battlefield.SightHint[128];
        internal static ref Battlefield.SightHint SightBlocker(Person a,Person b)
        {
            if (a.Key<b.Key) (a,b)=(b,a);
            return ref a.sightBlockers[b.Key & (a.sightBlockers.Length-1)];
        }

        // Ground elevations change only with excavation. Smoke and obstructions stay live per ray.
        internal float SightGround(Battlefield map,Vector2 point)
        {
            if (!Team.Stats.Human && point.Equals(Position)) return PhysicalBed(map).Height;
            if (sightMap!=map || sightCuts!=map.PhysicalRevision || !sightPoint.Equals(point))
            {
                sightMap=map;
                sightCuts=map.PhysicalRevision;
                sightPoint=point;
                sightGround=map.PhysicalHeight(point);
            }
            return sightGround;
        }

        internal float FloorHeight => Inside ? Building.Floor+Lift : 0;
        // How far a person picks out someone standing in the open by day; vehicle
        // optics see further.
        internal const float NormalSight=130, SniperSight=220;
        public float Sight => Team.Vehicle!=null ? Team.Vehicle.Sight : Gunner ? FixedGunRange :
            MemberRole==Role.Sniper ? SniperSight : Team.Role==Role.Sniper ? 170 :
            MemberRole==Role.Guard ? GunRange+10 : NormalSight;

        // Infantry point targets use four reference metres per district metre.
        // The launcher can attempt a longer shot than its effective distance.
        internal const float FootScale=4, RifleRange=500/FootScale, GunRange=600/FootScale,
            FixedGunRange=800/FootScale, SniperRange=800/FootScale,
            AntiArmorEffective=300/FootScale, AntiArmorRange=500/FootScale;
        public float Range => Profile.Armored(MemberRole) ? Team.Vehicle.Gun?.Range ?? 0 :
            Launcher ? AntiArmorRange : RangeAgainstInfantry(MemberRole,Gunner);

        // A reported infantry slot can cover a lane only with its own direct weapon.
        internal static float RangeAgainstInfantry(Role member,bool gunner=false)
        {
            if (gunner && member!=Role.AntiArmor) return FixedGunRange;
            return member switch
            {
                Role.Line or Role.Engineer => RifleRange, Role.Guard => GunRange,
                Role.Sniper => SniperRange,
                // Support crews carry rifles to defend themselves close in.
                Role.Medic or Role.Mortar or Role.Drone or Role.Scout => 40, _ => 0
            };
        }
        internal float RangeSquared
        {
            get { float range=Range; return range*range; }
        }
        internal bool WatchingPost => AtPost && Building.HasPort(Post) && Duty is Duty.Holding or Duty.Working;
        internal bool Launcher => MemberRole==Role.AntiArmor;
        bool HasAim => Target!=null || Team.SuppressArea is { } area && Ammo>0 && !Pinned &&
            (area.at-Aperture).sqrMagnitude<=RangeSquared && (!Inside || AtPost && Building.Faces(Post,area.at,readOnly:true));
        public bool CanShoot => HasAim && WeaponAvailable;
        internal bool WeaponAvailable => Mobile && !Team.Isolated && patient==null &&
            !(Serving && Team.Mission!=null && Team.CanFireMortar || Team.Flight>0 && Team.Leader==this) &&
            Duty is not (Duty.Working or Duty.SeekingShelter or Duty.Returning or Duty.Carrying) &&
            (!Inside || WatchingPost && Duty==Duty.Holding) && Helper==null;

        int nextCover, alarmUntil, readyAt;
        internal int KneelingUntil;
        internal bool CanKneel(int tick) => Stance==Stance.Prone && !Walking && !Pinned && CanSetPosture &&
            !Team.OrderedStance.HasValue && tick>=DiveUntil && tick>=ThrowUntil && !Sheltered && !Inside && !Launcher;

        internal void KneelToFire(int tick)
        {
            Stance=Stance.Crouch;
            readyAt=Mathf.Max(readyAt,tick+5);
            KneelingUntil=tick+Production.TicksPerSecond;
        }
        int steadyTicks, pauseUntil, moveUntil, fallBackAt;
        const int KneelTicks=12;
        internal float GuardFocus => Mathf.Lerp(.26f,.62f,(steadyTicks-6*BurstInterval)/50f);
        internal int AimTicks => steadyTicks;
        // Marksmen already wait for a settled shot in ReadyToFire.
        internal float RifleFocus => MemberRole==Role.Sniper ? 1 : Mathf.Lerp(.25f,1,steadyTicks/36f);
        internal int BurstRound => Feed.Fired;

        // Smooth fit to the PEO Soldier stressed-fire estimates at 200, 300 and
        // 600 reference metres. An aimed first shot, before movement and cover.
        internal static float RifleChance(float distance)
        {
            float ratio=distance*(FootScale/96);
            return .03f+.79f/(1+ratio*ratio);
        }
        bool MovingAway(int tick) => Walking && (Team.RunOrder==LastOrder || Withdrawing(tick));

        // Keep the route intact. Walking members take a short turn at rest,
        // then make progress even if contacts keep changing.
        bool PauseToAim(int tick)
        {
            if (Duty!=Duty.Moving || !OnMarch || InPassage || pendingFoot ||
                Team.Overwatch || MovingAway(tick) || TrenchDuty) return false;
            if (tick<FireUntil || tick<ThrowUntil) return true;
            if (!CanShoot || Ammo==0 || Pinned || tick+(Launcher ? KneelTicks : 4)<RoundAt) return false;
            if (tick<pauseUntil) return true;
            if (tick<moveUntil) return false;
            pauseUntil=tick+30;
            moveUntil=pauseUntil+30+Key%9;
            return true;
        }

        bool CanAim(int tick)
        {
            if (!CanShoot || Ducked || Target?.Ducked==true ||
                Inside && (Building.CanAdapt || Building.Model=="Bunker") &&
                (tick>=LookUntil || Vector2.Dot(Facing,LookFacing)<.95f)) return false;
            return !Team.Stats.Human || tick>=DiveUntil && tick>=ThrowUntil && !MovingAway(tick) &&
                Velocity.sqrMagnitude<=.04f && (Position-Previous).sqrMagnitude<=.0001f &&
                (!Launcher || Inside || Team.OrderedStance!=null || Stance==Stance.Crouch) &&
                (!Pinned || !Launcher && MemberRole!=Role.Sniper);
        }

        internal bool ReadyToFire(int tick)
        {
            if (!CanAim(tick))
            {
                steadyTicks=0;
                return false;
            }
            if (!Team.Stats.Human) return Ready(tick);
            ++steadyTicks;
            int settle=Launcher ? KneelTicks : MemberRole==Role.Sniper ? 8 : Walking ? 3 : 1;
            return steadyTicks>=settle && Ready(tick);
        }

        internal void Launched(int tick,Vector2 contact)
        {
            armorAt=contact;
            fallBackAt=tick+5;
            FireUntil=fallBackAt;
            // A nearby teammate reacts without taking suppression or changing orders.
            foreach (var other in Team.People)
                if (other!=this && other.Building==Building && other.FloorHeight==FloorHeight &&
                    (other.Position-Position).sqrMagnitude<16) other.StartleTick=tick;
        }

        internal Structure Emplacement => OnGun && Gunner ? Building : null;
        internal Structure MountedNest => Building?.Model=="MGNest" && Gunner ? Building : null;
        int RoundAt
        {
            get
            {
                int reload=Feed.ReloadUntil;
                // A dry soldier can still throw a grenade. New stock must wait for the change.
                if (reload<0 && Ammo>0) return int.MaxValue;
                return Mathf.Max(Mathf.Max(NextRound,reload),Emplacement?.GunReadyAt ?? 0);
            }
        }
        internal int ActiveBurst => Emplacement?.GunBurst ?? Burst;
        internal bool Ready(int tick) => tick>=readyAt && tick>=RoundAt && tick>=ThrowUntil && tick>=DiveUntil;
        internal const float ArmorRadius=90;
        Vector2 armorAt;
        int armorUntil, pressureUntil, bearingUntil, lowUntil, glanceUntil;

        // A snapshot, never a link to a unit moving in fog. Radio transit
        // consumes the same short memory as a personal sighting.
        internal void NoteArmor(Vector2 point,int at)
        {
            if (!Team.Stats.Human || at+48<=armorUntil ||
                (point-Position).sqrMagnitude>ArmorRadius*ArmorRadius) return;
            armorAt=point;
            armorUntil=at+48;
        }

        internal bool ArmorAlert(int tick) => tick<armorUntil &&
            (armorAt-Position).sqrMagnitude<=ArmorRadius*ArmorRadius;
        bool UnderPressure => Strain>=.25f && Mobile;
        // Shot at, suppressed or alarmed by a sighting just now.
        internal bool UnderFire(int tick) => UnderPressure || tick<alarmUntil;

        internal int LastSuppression=-1;
        internal bool SuppressiveBurst;
        internal bool Suppressing(int tick) => SuppressiveBurst && tick<FireUntil && Mobile;

        // RestThreshold already accounts for temperament, experience, fatigue and injury.
        // Give someone else a turn while the previous volunteer recovers.
        float Willingness(int tick)
        {
            float recent=LastSuppression<0 ? 0 : Mathf.Clamp01(1-(tick-LastSuppression)*Skirmish.Step/5);
            return RestThreshold-Strain-.25f*recent;
        }

        bool CanVolunteer(int pressured) => Health!=Condition.Exhausted && Strain<RestThreshold &&
            (Covering || pressured>(UnderPressure ? 1 : 0));

        internal bool ShouldSuppress(Person contact,int tick)
        {
            if (Team.ForcedTarget.HasValue) return false;
            if (Team.SuppressionOrdered) return true;
            if (!Team.CanSuppress || Pinned || !contact.Team.Stats.Human) return false;
            var mount=Emplacement;
            bool continuing=(mount?.GunBurst ?? Burst)>0;
            if (continuing && Feed.Mode!=FireMode.Suppress) return false;

            int pressured=0;
            foreach (var member in Team.People)
            {
                if (member!=this && member.Suppressing(tick) && (mount==null || member.Emplacement!=mount)) return false;
                if (member.UnderPressure) ++pressured;
            }
            if (!CanVolunteer(pressured)) return false;
            if (continuing) return true;

            // Compare only people who could take this turn. Waiting on an unavailable
            // volunteer would leave a gap when the squad is short handed.
            float score=Willingness(tick);
            foreach (var other in Team.People)
            {
                if (other==this || other.ActiveBurst>0 || !other.Ready(tick) || other.Ammo==0 ||
                    !other.CanAim(tick) || other.Target?.Mobile!=true || !other.Target.Team.Stats.Human ||
                    !other.CanVolunteer(pressured)) continue;
                float alternative=other.Willingness(tick);
                if (alternative>score || alternative==score && other.LastSuppression<LastSuppression) return false;
            }
            return true;
        }

        // Glances are staggered. Pressure shortens each look, pinning stops
        // it entirely. A distant contact keeps a calm lookout at the opening.
        public bool Ducked, Exposed;
        internal int GrenadeCoverUntil { get; private set; }

        internal void DuckForGrenade(int tick,int explosion)
        {
            if (!Inside || !Mobile || !Team.Stats.Human || explosion<tick) return;
            GrenadeCoverUntil=Mathf.Max(GrenadeCoverUntil,explosion+1);
            // End the visible gesture, keeping the launched round and reload intact.
            FireUntil=Mathf.Min(FireUntil,tick);
            ThrowUntil=Mathf.Min(ThrowUntil,tick);
            DropContact(tick);
            Ducked=true;
            Exposed=false;
        }

        internal void Cover(int tick)
        {
            if (tick<GrenadeCoverUntil) return;
            if (GrenadeCoverUntil!=0)
            {
                GrenadeCoverUntil=0;
                NextCheck=Mathf.Min(NextCheck,tick+1);
            }
            if (!AtPost || !Building.HasPort(Post)) { Ducked=Exposed=false; return; }
            bool pressed=Strain>=.3f, alert=tick<alarmUntil || pressed;
            bool firing=tick<FireUntil || tick<ThrowUntil;
            if (!firing && tick<sillUntil && Building.HasSill(Post))
            {
                Ducked=true;
                Exposed=false;
                return;
            }
            // Reload below a real sill, then take a fresh look before settling the next shot.
            bool reload=Launcher && FireUntil>0 && !firing && tick<NextRound && Building.HasSill(Post);
            if (reload && tick+KneelTicks<NextRound)
            {
                Ducked=true;
                Exposed=false;
                return;
            }
            bool aiming=reload && Ammo>0 && !Team.HoldFire ||
                HasAim && Mathf.Max(RoundAt,readyAt)-tick<=(pressed ? 3 : Launcher ? KneelTicks : 8);
            bool look=(tick+Key*13)%(pressed ? 24 : alert ? 16 : 100)<(pressed ? 8 : alert ? 9 : 32);
            if (!alert && seen.HasValue && tick-seen.Value.At<ContactMemory) look=true;
            Exposed=!Pinned && tick>=DiveUntil && (firing || aiming || look);
            if (Ducked && Exposed) NextCheck=Mathf.Min(NextCheck,tick+1);
            Ducked=!Exposed && alert;
        }
        float lastAid;
        Vector2 danger;
        internal Vector2 DiveGoal { get; private set; }
        bool Withdrawing(int tick) => Walking && (BreakingContact || Duty==Duty.Returning || Duty==Duty.Carrying ||
            (Duty==Duty.Moving && tick<alarmUntil && Vector2.Dot(Goal-Position,danger-Position)<0));

        internal static bool InThrowRange(float distanceSquared) => distanceSquared>=8*8 && distanceSquared<=24*24;

        internal bool CanThrow(int tick,float distanceSquared) =>
            !Team.SuppressionOrdered && Grenades>0 && !Launcher && !Pinned && tick>=NextThrow && tick>=Team.NextAreaEvent &&
            InThrowRange(distanceSquared);

        internal bool NeedsGrenade(Profile enemy) => Profile.Armored(enemy.Family) && Team.Stats.Human && !Launcher;

        internal bool DirectWeapon(Profile enemy) => Launcher ? !enemy.Human :
            Team.Stats.MountedGun ? !Profile.Armored(enemy.Family) : !NeedsGrenade(enemy);

        internal Sighting? DirectedTarget => Ammo>0 && Team.ForcedTarget is Sighting target &&
            DirectWeapon(target.Stats) ? target : null;

        // Remember each firer's last witnessed attack separately so alternating
        // shots don't keep replacing one another as the only threat.
        internal bool Threatens(Person observer,int tick) => ThreatenedKey==observer.Key && tick<ThreatUntil;

        internal void NoticeFire(Battlefield map,Person shooter,int tick)
        {
            bool foot=Team.Stats.Human;
            if (foot)
            {
                if (!shooter.Team.Stats.Human || !Mobile || Team.Isolated || Ducked) return;
            }
            else if (!Profile.Armored(Team.Role)) return;
            if (!CanEngage(shooter,(shooter.Aperture-Aperture).sqrMagnitude,tick,RangeSquared,attacked:true) ||
                !new Look(this,tick).Sees(map,shooter)) return;
            // Infantry weigh the threat on their normal scan. Don't restart aim on every round.
            if (!foot && Target!=shooter && (!shooter.Threatens(this,tick) || Target?.Threatens(this,tick)!=true))
                NextCheck=Mathf.Min(NextCheck,tick+1);
            shooter.ThreatenedKey=Key;
            // Vehicle memory spans a tank reload. Foot contacts last only two looks.
            shooter.ThreatUntil=tick+(foot ? ContactMemory : ThreatMemory);
        }

        bool CanEngage(Person enemy,float distanceSquared,int tick,float rangeSquared,bool attacked=false)
        {
            if (rangeSquared==0 || distanceSquared>rangeSquared || Team.HoldFire || Team.SuppressArea.HasValue ||
                enemy.Team.Side==Team.Side ||
                Team.ForcedTarget is Sighting target && target.Key!=enemy.Key) return false;
            if (Team.SuppressionOrdered) return enemy.Team.Stats.Human;
            if (Team.Stealth && !Team.ForcedTarget.HasValue && !attacked && distanceSquared>Look.CloseSquared &&
                !enemy.Threatens(this,tick)) return false;
            if (!DirectWeapon(enemy.Team.Stats)) return CanThrow(tick,distanceSquared);
            return !Launcher || Ammo>0;
        }

        internal float TargetScore(Person p,float distanceSquared,int tick) =>
            TargetScore(p,distanceSquared,tick,RangeSquared);

        internal float TargetScore(Person p,float distanceSquared,int tick,float rangeSquared)
        {
            if (!CanEngage(p,distanceSquared,tick,rangeSquared)) return float.MaxValue;
            float distance=distanceSquared*(p==Target ? .68f : 1);
            if (Profile.Armored(Team.Role))
            {
                // Distance and contact persistence break ties within a preferred class.
                var role=p.Team.Role;
                bool armor=Profile.Armored(role);
                int rank=Team.Role switch
                {
                    Role.Tank => role==Role.Tank ? 0 : armor ? 1 : p.Launcher ? 2 : 3,
                    Role.IFV => p.Launcher ? 0 : armor ? 1 : 2,
                    _ => p.Launcher ? 0 : p.MemberRole==Role.Guard || p.Gunner ? 1 : 2
                };
                if (p.Team.Party>=0) rank=5;
                else if (role==Role.Medic || !armor && !p.Team.Stats.Human) rank=4;
                // A visible attacker joins the preferred class, never above it:
                // a tank keeps its duel with a tank over a pestering IFV unless
                // the IFV is the nearer of the two.
                else if (p.Threatens(this,tick)) rank=0;
                return rank*(rangeSquared+1)+distance;
            }
            // A truck is a fallback even if we were already tracking it.
            if (Launcher) return Profile.Armored(p.Team.Role) ? distance : rangeSquared+1+distance;
            // Prefer an existing contact and spread the section's attention.
            // Engage the escort before the evacuees it is bringing home.
            float priority=p.Team.Party>=0 ? 6 : p.Team.Role==Role.Medic ? 2 : 1;
            bool answering=false;
            if (p.Team.Party<0 && p.Team.Stats.Human)
            {
                answering=p.Threatens(this,tick) && (p==Target || ActiveBurst==0);
                if (MemberRole==Role.Sniper && (p.Gunner || p.Spotter ||
                    p.MemberRole is Role.Sniper or Role.Guard or Role.AntiArmor)) priority*=.35f;
                else
                {
                    bool crossing=(Gunner || MemberRole==Role.Guard) && !p.Inside && !p.Sheltered &&
                        p.Velocity.sqrMagnitude>.25f;
                    // One preference, even if a moving gunner is also firing at us.
                    if (crossing || answering) priority*=.45f;
                }
            }
            // Only one soldier can answer this attacker. Spreading squad fire here just biases the duel by ID.
            return distance*priority*(p==Target || answering ? 1 : 1+.09f*((p.Key*7+Key*3)%5));
        }

        // The decorative window point can extend beyond a passing character.
        // In that strip, animate from the post so a glance never turns indoors.
        internal Vector2 ContactPoint(Vector2 other)
        {
            var at=Aperture;
            return AtPost && Vector2.Dot(other-at,Building.Facing(Post))<.1f ? Position : at;
        }

        public void Acquire(Person target,int tick)
        {
            // While either person is below the sill, retain only the last
            // confirmed bearing until it expires. Never renew it from cover.
            if (target==null) LookUntil=0;
            else if (!Ducked && !target.Ducked)
            {
                var at=ContactPoint(target.Aperture);
                LookFacing=(target.ContactPoint(at)-at).normalized;
                LookUntil=tick+ContactInterval;
            }
            if (Target==target) return;
            if (target!=null)
            {
                // A new close contact can shorten an unfinished reaction.
                // Never shorten recovery from an action already taken.
                float d=(target.Aperture-Aperture).sqrMagnitude;
                bool familiar=Seen is Sighting last && last.Key==target.Key && tick-last.At<ContactMemory;
                // Use a different bit from the staggered observation pass.
                int delay=d<=Look.CloseSquared ? 1+((Key>>1)&1) : d<35*35 ? 3+Key%5 : 5+Key*7%18;
                if (Team.Vehicle?.Gun is VehicleGun gun) delay=Mathf.Max(delay,gun.SettleTicks);
                if (Target==null)
                {
                    if (!familiar) readyAt=tick+delay;
                    if (!Profile.Armored(target.Team.Role))
                        NextThrow=Mathf.Max(NextThrow,tick+25+Key*17%73);
                }
                else readyAt=Mathf.Min(readyAt,tick+delay);
            }
            steadyTicks=0;
            BreakBurst(tick);
            Target=target;
        }

        internal void DropContact(int tick)
        {
            Acquire(null,tick);
            NextCheck=tick+1;
        }

        internal void See(Person other,int tick) =>
            See(new Sighting(other,tick,ReportName));

        internal (Look look,float distanceSquared) Track(Battlefield map,int tick,Skirmish game=null)
        {
            if (Target==null || !Mobile) return default;
            if (!Target.Mobile || Target.Team.Isolated)
            {
                DropContact(tick);
                return default;
            }
            var look=new Look(this,tick);
            var point=Target.Aperture;
            float d=(point-look.Eye).sqrMagnitude;
            if (!CanEngage(Target,d,tick,RangeSquared) || !look.Spot(map,Target,point,out bool blocked,game))
                DropContact(tick);
            else if (blocked)
            {
                if (!Ducked) See(Target,tick);
                DropContact(tick);
            }
            else
            {
                Acquire(Target,tick);
                if (Team.Stats.MountedGun && !Target.Ducked && game!=null)
                    GunSlope=game.MountSlope(this,Target);
            }
            return (look,d);
        }

        internal float MovementAccuracy()
        {
            float steady=Stance==Stance.Prone ? 1.22f : Stance==Stance.Crouch ? 1.1f : 1;
            // A shuffle costs little, a normal walk some, a sprint the full penalty.
            float pace=Mathf.Clamp01(Velocity.magnitude/(Team.Stats.Speed+RunBonus));
            return Mathf.SmoothStep(steady,.35f,pace);
        }

        public void Suppress(Vector2 from,float amount,int tick)
        {
            if (!Mobile || !Team.Stats.Human) return;
            // Stay braced through a burst. Only a lull rearms the startle.
            if (amount>.056f+.005f*(Key&7))
            {
                if (tick-LastImpact>22+(Key&15))
                {
                    FlinchTick=tick;
                    if (Inside) SillHit(from,tick);
                }
                LastImpact=tick;
            }
            Strain=Mathf.Clamp01(Strain+amount*(Sheltered ? .38f : Stance==Stance.Prone ? .74f : 1));
            if (amount<=.01f && tick<pressureUntil) return;
            // Nearby shooters sustain one bearing. Crossfire adds pressure but
            // can't pull a soldier back across the open on every other round.
            if (tick>=bearingUntil || amount>.01f && tick>=pressureUntil) danger=from;
            if ((from-danger).sqrMagnitude<=.16f*(danger-Position).sqrMagnitude)
                bearingUntil=tick+ContactInterval;
            alarmUntil=tick+PressureMemory;
            if (amount>.01f)
            {
                if (tick>=pressureUntil)
                {
                    if (tick>=committedUntil) nextCover=Mathf.Min(nextCover,tick+1);
                    if (Target==null)
                    {
                        NextCheck=Mathf.Min(NextCheck,tick+1);
                        if (!Inside && Vector2.Dot(Facing,from-Position)<0) glanceUntil=tick+18;
                    }
                }
                pressureUntil=alarmUntil;
                // Fresh pressure can sustain an existing reaction even when
                // the original sighting has faded. It cannot renew that sighting.
                if (tick<lowUntil) lowUntil=pressureUntil;
            }
            if (!Walking && !Inside && patient==null && (danger-Position).sqrMagnitude>.1f)
                face=(danger-Position).normalized;
        }

        public void Wound(bool severe,int tick=-1,int damage=1,int crewSeat=-1)
        {
            if (!Mobile) return;
            int strength=Profile.Durability(Team.Role);
            if (Team.Stats.Human)
            {
                if (++Injuries<strength) return;
            }
            else
            {
                if (damage<=0) return;
                DamageTick=tick;
                ImpactWeapon=default;
                ImpactDirection=default;
                // Damage prompts a fresh look and report, never a bearing.
                if (tick>=0)
                {
                    Team.NextReport=Mathf.Min(Team.NextReport,tick+1);
                    NextCheck=Mathf.Min(NextCheck,tick+1);
                }
                Injuries+=Mathf.Min(damage,strength-Injuries);
                if (Injuries<strength)
                {
                    Crew.Hit(Team.Stats.Personnel,damage,crewSeat,
                        PersonalKit.MixKey(unchecked((uint)(Key*31+tick*997+Injuries))));
                    return;
                }
                Team.Reserve=0;
            }
            SetInjuryCue();
            Health=!Team.Stats.Human ? Condition.Dead : severe || Health==Condition.Injured ? Condition.Unable : Condition.Injured;
            needsInjuryRest=Team.Stats.Human;
            Aid=lastAid=0;
            Release();
            if (Mobile) return;
            Target=null;
            steps.Clear();
            Velocity=Vector2.zero;
            Duty=Duty.Recovering;
            if (!Inside) Abandon();
        }

        // Choose the visual endpoint and pose together, independently of the outcome rolls.
        internal bool DirectHitCue(int tick, ref Vector3 endpoint)
        {
            if (!Team.Stats.Human || !Mobile) return false;
            uint variant=unchecked((uint)(tick+Key*31)*2654435761u);
            if ((variant >> 29)!=0) return false;
            endpoint.y+=Stance==Stance.Prone || Ducked ? .12f : .24f;
            if (!Inside && Stance==Stance.Prone) endpoint+=Facing.World(0)*.4f;
            return true;
        }

        internal void ResolveInjury(Battlefield map,bool severe,float fate,int tick=-1,
            Vector2 direction=default,bool head=false,bool blast=false)
        {
            if (!Mobile) return;
            Wound(severe,tick);
            if (!Team.Stats.Human) return;
            // A fatal indoor hit moves the casualty outside before the view samples it.
            if (tick>=0) SetInjuryCue(tick,direction,head);
            if (Injuries>=4 || (severe && fate<.32f) || (Health==Condition.Unable && Injuries>=2 && fate<.18f))
                Die(map);
            // Presentation only. Never consume another simulation roll, or
            // leave a limb behind for someone who could receive aid and walk.
            if (tick>=0 && blast && severe && !head && Health==Condition.Dead)
            {
                uint variation=PersonalKit.MixKey(unchecked((uint)(Key*31+tick)));
                LimbLoss=(LostLimb)(1+(variation&3));
            }
        }

        // Someone who dies at a window is carried out to the door, not left
        // inside the walls.
        void Die(Battlefield map)
        {
            Helper?.Release();
            Release();
            Target=null;
            steps.Clear();
            Velocity=Vector2.zero;
            Health=Condition.Dead;
            if (Inside) Eject(map);
            else Abandon();
            Duty=Duty.Recovering;
        }

        void UpdateCover(Battlefield map,int tick)
        {
            if (Inside)
            {
                InTrench=false;
                Sheltered=true;
                return;
            }
            bool cover=map.Sheltered(Position,out bool onFloor);
            InTrench=onFloor && (!Walking || AwaitingPostRoute);
            Sheltered=InTrench || (cover || !Walking && map.NearBarrier(Position)) &&
                CoveredHere(map,Position,tick,onFloor);
        }

        bool React(Battlefield map,int tick)
        {
            // A sighting far off is watched, not ducked from; fire is another matter (Suppress).
            if (tick<pressureUntil)
            {
                // A different sighting must not erase the direction of incoming pressure.
                if (ArmorAlert(tick)) lowUntil=pressureUntil;
            }
            else if (ArmorAlert(tick))
            {
                danger=armorAt;
                alarmUntil=Mathf.Max(alarmUntil,armorUntil);
            }
            else if (Seen is Sighting seen && tick-seen.At<8 && seen.CloseTo(Position))
            {
                danger=seen.Position;
                alarmUntil=tick+48;
            }
            bool alert=tick<alarmUntil || Strain>=.3f;
            // Like a window lookout, turn toward the last report. Only a
            // personal observation can confirm someone is still there.
            if (DirectedTarget is Sighting priority && !Walking && CanSetPosture &&
                Target?.Key!=priority.Key && tick>=DiveUntil && tick>=FireUntil)
                face=(priority.Position-Position).normalized;
            else if (MemberRole==Role.Scout && ReconWatch(tick))
                FaceWatch(ScanBearing(tick));
            else if (!alert && Target==null && Duty==Duty.Waiting && !Walking && CanSetPosture &&
                !Serving && Team.Work==null && Team.ArrivalOrder!=LastOrder && tick>=DiveUntil &&
                RecentReport(tick) is Sighting report)
                face=(report.Position-Position).normalized;
            UpdateCover(map,tick);
            bool stayLow=tick<lowUntil && !CommittedRun && !Sheltered && patient==null && Helper==null &&
                Building==null && Team.Work==null && Team.Party<0 && !Serving;
            Stance=Inside ? Stance.Crouch : (Pinned || stayLow) && !Withdrawing(tick) ? Stance.Prone :
                alert || Sheltered || patient!=null || Health==Condition.Injured || Serving || Sneaking(tick) ? Stance.Crouch : Stance.Stand;
            if (alert && !Sheltered && !Inside && !Walking && !Pinned && patient==null && Team.Work==null &&
                Building==null && Team.Party<0 && tick>=DiveUntil) Stance=Stance.Prone;
            if (tick<KneelingUntil && CanKneel(tick)) Stance=Stance.Crouch;
            return alert;
        }

        // The same test when choosing, travelling to and occupying a refuge.
        // Strain alone (e.g. exhaustion) supplies no direction.
        internal bool CoveredHere(Battlefield map,Vector2 at,int tick,bool? onFloor=null) =>
            tick>=alarmUntil || (onFloor ?? map.CutWeight(at)>=Battlefield.TrenchFloor) ||
            Screens(map,at,danger,at==Position ? 0 : Team.Side);

        internal static bool Screens(Battlefield map,Vector2 at,Vector2 threat,int side=0)
        {
            var delta=threat-at;
            if (delta.sqrMagnitude<.0001f) return false;
            var ahead=Vector2.ClampMagnitude(delta,1.55f);
            return map.KnownCraters(side).Screens(at,delta) || map.CrossesRail(at,ahead) ||
                !map.Routes.OpenSegment(at,at+ahead,Travel.Foot) ||
                !map.Routes.Free(at+ahead*.75f+Vector2.Perpendicular(ahead)*.55f,Travel.Foot) ||
                !map.Routes.Free(at+ahead*.75f-Vector2.Perpendicular(ahead)*.55f,Travel.Foot);
        }

        const int DiveTicks=14;
        internal const float DiveReach=3.1f, DiveGap=.78f;

        public void Dive(Battlefield map,Vector2 landing,int tick,Skirmish game=null)
        {
            if (!Mobile || !Team.Stats.Human || Inside || tick<DiveUntil || Duty==Duty.Carrying) return;
            var away=(Position-landing).normalized;
            if (away==Vector2.zero) away=-Facing;
            for (int i=0;i<6;i++)
            {
                var dir=Rotate(away,i%3==0 ? 0 : i%3==1 ? 48 : -48);
                var end=Position+dir*(i<3 ? DiveReach : 1.65f);
                if (!CanLand(map,end,dir,tick,game)) continue;
                Blast=default;
                DiveGoal=end;
                DiveUntil=tick+DiveTicks;
                face=(end-Position).normalized;
                return;
            }
            FlinchTick=LastImpact=tick;
        }

        // Leave room for the leading shoulder and hands, especially against
        // the closed end of a trench. Never push through a rail or vehicle.
        bool CanLand(Battlefield map,Vector2 end,Vector2 dir,int tick,Skirmish game)
        {
            var front=end+dir*.72f;
            // InTrench clears during a march, and a second cut can hide a bank between samples.
            if (map.CutWeight(Position)>=Battlefield.TrenchFloor &&
                !TrenchWalk.OnFloor(map,Position,front+dir*Battlefield.TrenchFloorRadius)) return false;
            float height=map.PhysicalHeight(Position);
            if (Mathf.Abs(map.PhysicalHeight(end)-height)>.45f ||
                Mathf.Abs(map.PhysicalHeight((Position+end)*.5f)-height)>.45f ||
                !ClearStep(Position,front,map.Routes) || map.CrossesRail(Position,front-Position)) return false;
            var path=new DivePath(this,front,tick);
            if (game!=null) return game.DiveClear(path);
            // Standalone movement checks have a battlefield without combat sectors.
            foreach (var team in map.Residents)
                foreach (var other in team.People)
                    if (path.BlockedBy(other)) return false;
            return true;
        }

        internal readonly struct DivePath
        {
            internal readonly Vector2 Start,Front;
            readonly Vector2 low,high;
            readonly Person diver;
            readonly int tick;

            internal DivePath(Person diver,Vector2 front,int tick)
            {
                this.diver=diver;
                this.tick=tick;
                Start=diver.Position;
                Front=front;
                // Round outward only for rejection. The actual clearance stays strict.
                var pad=Vector2.one*(DiveGap+.001f);
                low=Vector2.Min(Start,front)-pad;
                high=Vector2.Max(Start,front)+pad;
            }

            bool Within(Vector2 p) => p.x>=low.x && p.x<=high.x && p.y>=low.y && p.y<=high.y;

            internal bool BlockedBy(Person other)
            {
                bool body=Within(other.Position);
                bool goal=tick<other.DiveUntil && Within(other.DiveGoal);
                if ((!body && !goal) || other==diver || other.Recovered || other.Inside || !other.Team.Stats.Human ||
                    other.Team!=diver.Team && (!other.Mobile || other.Team.Isolated)) return false;
                return body && Battlefield.DistanceToLine(other.Position,Start,Front)<DiveGap ||
                    goal && Battlefield.DistanceToLine(other.DiveGoal,Start,Front)<DiveGap;
            }
        }

        // Unlike an evasive dive the impulse can't steer around an obstacle.
        // If the landing is blocked the person still goes down in place.
        internal void KnockDown(Battlefield map,Vector2 away,float push,int tick,Skirmish game=null)
        {
            ImpactDirection=away;
            var end=Position+away*push;
            if (Inside || !CanLand(map,end,away,tick,game)) end=Position;
            if (!Mobile)
            {
                // Keep the pickup point independent of the visible tumble.
                var start=Position;
                var resting=Vector2.MoveTowards(Position,end,.55f);
                if (Previous==Position || ClearStep(Previous,resting,map.Routes)) Position=resting;
                Blast=new BlastImpulse(tick,push,Vector2.Distance(start,Position));
                return;
            }
            if (Duty==Duty.Carrying) Release();
            Blast=new BlastImpulse(tick,push,end==Position ? 0 : push);
            DiveGoal=end;
            DiveUntil=Mathf.Max(DiveUntil,tick+DiveTicks);
            NextRound=Mathf.Max(NextRound,DiveUntil+6);
            BreakBurst(tick);
            FireUntil=Mathf.Min(FireUntil,tick);
            Velocity=Vector2.zero;
            Stance=Stance.Prone;
        }

        void DiveStep(Battlefield map,int tick)
        {
            Stance=Stance.Prone;
            Velocity=Vector2.zero;
            if (Inside) return;
            TurnOnFoot(DiveGoal-Position);
            if (Position!=DiveGoal && ClearStep(Position,DiveGoal,map.Routes))
                Position=Vector2.MoveTowards(Position,DiveGoal,.36f);
            if (tick+1==DiveUntil && Walking) Route(map,destination,Duty);
        }
    }

    public sealed partial class Skirmish
    {
        const float FloorTolerance=Structure.Upstairs*.5f;
        // This coarse index includes windows and vehicles, unlike the
        // much finer foot-traffic grid. Pad queries for movement within a tick.
        const int Sector=24;
        const float SectorPad=3;
        readonly int Columns, Rows;
        readonly Person[] sectors;
        // Skip whole cells of healthy allies on short glances and on routine
        // observations. A casualty still needs a friendly visitor.
        const byte NeedsAid=1<<4;
        static byte SideBit(int side) => (byte)(1<<MatchRules.IndexOf(side));
        static byte Opponents(int side) => (byte)((NeedsAid-1)&~SideBit(side));
        readonly byte[] occupants;
        // A short glance spans less than a sector, including movement and
        // window offsets. Flag the surrounding sectors once per occupied side.
        readonly byte[] nearbySides;
        int SectorAt(Vector2 at) => (int)at.y/Sector*Columns+(int)at.x/Sector;
        int indexed=-1, visibleAt=-1, visibleSide;
        List<Person> visible => Picture(Viewer).Contacts;
        Look[] observers;
        (Vector2 min,Vector2 max,float radiusSquared,int first,int end,ulong columns)[] observerBounds;
        int[] observerRows;
        (int count,ulong columns)[] observerBands;
        bool observersReady;
        // Remember the sight and sound of an event when it happens, even if
        // several ticks pass before the next frame. Solo only needs Alder.
        sealed class BattlePicture
        {
            internal readonly List<Person> Contacts=new(64);
            internal int ObserverSlots;
            internal int SampledAt=-1;
            internal readonly List<Section> Drones=new();
            internal readonly List<Shot> Shots=new(512);
            internal readonly List<Grenade> Grenades=new(32);
            internal readonly List<Shell> Shells=new(64);
            internal IReadOnlyList<Shell> Reports;
            internal readonly List<Emplacement> Emplacements=new(8);
            internal readonly List<VisibleEnemy> Wrecks=new(16);
            internal int UnseenLosses, UnseenBursts;

            internal bool WitnessedLoss(int key,int tick)
            {
                foreach (var wreck in Wrecks)
                    if (wreck.Key==key && wreck.Motion.DamageTick==tick) return true;
                return false;
            }
        }

        readonly BattlePicture alderView=new(), thornView;
        (int side,BattlePicture view)[] pictures;
        void InitExtraPictures()
        {
            // Cache only the fielded models before the first tick, including headless matches.
            foreach (var side in sides)
            foreach (var profile in Profile.Orders)
                if (!profile.Human && !Profile.Retired(profile.Family))
                    VehicleLibrary.For(profile,side.Faction).LoadPlates();
            pictures=new (int,BattlePicture)[thornView==null ? 1 : sides.Length];
            for (int i=0;i<pictures.Length;i++)
                pictures[i]=(sides[i].Side,i==0 ? alderView : i==1 ? thornView : new BattlePicture());
        }

        BattlePicture Picture(int side)
        {
            int i=MatchRules.IndexOf(side);
            return (uint)i<pictures.Length ? pictures[i].view : null;
        }

        struct Witnesses
        {
            byte mask;
            internal bool Includes(int side) => (mask&SideBit(side))!=0;
            internal void Add(int side) => mask|=SideBit(side);
            internal void Remove(int side) => mask=(byte)(mask&~SideBit(side));
            // WatchGrenade stages an incoming round with a flag for Alder.
            public static implicit operator Witnesses(bool spotted) => new() { mask=spotted ? SideBit(1) : (byte)0 };
        }

        List<Shot> shots => alderView.Shots;
        struct Flight
        {
            internal Shot shot;
            internal Person shooter, target, recipient;
            internal Structure wall, window;
            internal bool head;
            internal int index;
            internal Vector3 aim;
            internal Strike intended;
            internal float time, range;
        }
        readonly List<Flight> travelling=new(32);
        readonly List<(Grenade round,Structure building,Witnesses spotted)> live=new(32);
        readonly List<(Person actor,Grenade round,Witnesses witnesses,bool atPost)> windups=new(8);
        public IReadOnlyList<Shot> Shots => Picture(Viewer).Shots;
        // Unfiltered visual replay is available only in solo play, like AllGrenades.
        internal readonly List<Shot> AllShots;
        public IReadOnlyList<Grenade> Grenades => Picture(Viewer).Grenades;
        // Visual replay includes the original path, even when observers only
        // heard the blast. Audio and normal views still use Grenades.
        internal readonly List<Grenade> AllGrenades=new(32);

        // Observation sectors can predate motion. Snapshot only the chassis,
        // after ResolveHulls, and recheck live wreck status on every query.
        Person[] hullCells;
        readonly List<int> occupiedHullCells=new(32);
        int hullTick=-1, hullCount;
        float hullReach;
        readonly List<Person> shotHulls=new();

        // A blast asks for the whole rectangle. A grenade can also drop beside its first contact.
        internal List<Person> ShotHulls(Vector2 a,Vector2 b,bool alongShot=false)
        {
            if (hullTick!=Ticks || hullCount!=vehicles.Count)
            {
                hullCells??=new Person[sectors.Length];
                foreach (int cell in occupiedHullCells) hullCells[cell]=null;
                occupiedHullCells.Clear();
                foreach (var p in vehicles)
                {
                    if (!p.HullPresent(Ticks)) continue;
                    int cell=SectorAt(p.Position);
                    p.NextHull=hullCells[cell];
                    if (p.NextHull==null) occupiedHullCells.Add(cell);
                    hullCells[cell]=p;
                    hullReach=Mathf.Max(hullReach,p.ShotReach);
                }
                hullTick=Ticks;
                hullCount=vehicles.Count;
            }
            shotHulls.Clear();
            if (occupiedHullCells.Count==0) return shotHulls;
            var margin=Vector2.one*(hullReach+.01f);
            var low=Vector2.Min(a,b)-margin;
            var high=Vector2.Max(a,b)+margin;
            var (x0,x1,y0,y1)=ShotCells(low,high);
            double slope=alongShot ? ShotSlope(b-a) : 0;
            for (int y=y0;y<=y1;y++)
            {
                var (first,last)=ShotRow(y,x0,x1,a,slope,margin.x+SectorPad);
                for (int cell=first;cell<=last;cell++)
                for (var p=hullCells[cell];p!=null;p=p.NextHull)
                {
                    if (p.Position.x<low.x || p.Position.x>high.x || p.Position.y<low.y || p.Position.y>high.y ||
                        !p.HullPresent(Ticks)) continue;
                    if (alongShot)
                    {
                        // Rockets curve vertically. Their ground track still follows the unflown segment.
                        float radius=p.ShotReach+.01f;
                        if ((p.Position-Battlefield.NearestOnLine(p.Position,a,b)).sqrMagnitude>radius*radius) continue;
                    }
                    shotHulls.Add(p);
                }
            }
            return shotHulls;
        }

        (int,int,int,int) ShotCells(Vector2 low,Vector2 high) =>
            (Mathf.Max(0,(int)low.x/Sector),Mathf.Min(Columns-1,(int)high.x/Sector),
             Mathf.Max(0,(int)low.y/Sector),Mathf.Min(Rows-1,(int)high.y/Sector));

        static double ShotSlope(Vector2 delta) => Mathf.Abs(delta.y)<Sector ? 0 : (double)delta.x/delta.y;

        // Project the padded row onto the line, rounding outwards inside the original bounds.
        (int first,int last) ShotRow(int y,int left,int right,Vector2 a,double slope,float pad)
        {
            if (slope!=0 && left<right)
            {
                double center=a.x+(y*Sector+Sector*.5-a.y)*slope;
                double margin=pad+.01;
                double half=margin+(Sector*.5+margin)*System.Math.Abs(slope);
                left=Mathf.Max(left,(int)(center-half)/Sector);
                right=Mathf.Min(right,(int)(center+half)/Sector);
            }
            return (y*Columns+left,y*Columns+right);
        }

        // Before firing, only a personally visible friendly can veto the lane.
        // After firing, a crossing body stops the round even in smoke.
        internal void Intercept(ref ShotPath path,Vector3 from,Vector3 aim,Vector2 a,Vector2 b,
            Person shooter,Person target,in Look look=default)
        {
            bool friendlyOnly=look.Observer!=null;
            Debug.Assert(!friendlyOnly || look.Observer==shooter);
            int side=friendlyOnly ? shooter.Team.Side : 0;
            var delta=b-a;
            double slope=ShotSlope(delta);
            foreach (var hull in ShotHulls(a,b,alongShot:true))
                if (hull!=target && hull!=shooter && (!friendlyOnly || hull.Team.Side==side) &&
                    path.CheckInterceptor(this,hull,from,aim,look)) return;

            if (indexed!=Ticks) IndexPeople();
            var pad=Vector2.one*(SectorPad+ProneRear+BodyGap);
            var (x0,x1,y0,y1)=ShotCells(Vector2.Min(a,b)-pad,Vector2.Max(a,b)+pad);
            int mask=friendlyOnly ? SideBit(side) : NeedsAid-1;
            float reach=friendlyOnly ? ProneRear+BodyGap : Person.BodyReach;
            float reachSquared=reach*reach;
            // Match NearestOnLine's division even at a grazing shoulder.
            float lengthSquared=Mathf.Max(.0001f,delta.sqrMagnitude);
            for (int y=y0;y<=y1;y++)
            {
                var (first,last)=ShotRow(y,x0,x1,a,slope,pad.x);
                for (int cell=first;cell<=last;cell++)
                for (var p=(occupants[cell]&mask)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
                {
                    if (p==shooter || p==target || friendlyOnly && p.Team.Side!=side) continue;
                    float t=Mathf.Clamp01(Vector2.Dot(p.Position-a,delta)/lengthSquared);
                    if ((p.Position-(a+delta*t)).sqrMagnitude>reachSquared ||
                        !p.Team.Stats.Human || !p.Mobile || p.Team.Isolated) continue;
                    if (path.CheckInterceptor(this,p,from,aim,look)) return;
                }
            }
        }

        internal void IndexPeople()
        {
            System.Array.Clear(sectors,0,sectors.Length);
            System.Array.Clear(occupants,0,occupants.Length);
            System.Array.Clear(nearbySides,0,nearbySides.Length);
            foreach (var p in people)
            {
                if (p.Team.Safe || p.Team.Isolated || p.Aboard) continue;
                int i=SectorAt(p.Position);
                byte side=SideBit(p.Team.Side);
                if ((occupants[i]&side)==0)
                {
                    occupants[i]|=side;
                    int x=i%Columns, y=i/Columns;
                    for (int row=Mathf.Max(y-1,0);row<=Mathf.Min(y+1,Rows-1);row++)
                    for (int col=Mathf.Max(x-1,0);col<=Mathf.Min(x+1,Columns-1);col++)
                        nearbySides[row*Columns+col]|=side;
                }
                if (p.Health is not (Condition.Fit or Condition.Exhausted)) occupants[i]|=NeedsAid;
                p.NextInSector=sectors[i];
                sectors[i]=p;
            }
            indexed=Ticks;
        }

        RectInt Nearby(Vector2 center,float radius)
        {
            if (indexed!=Ticks) IndexPeople();
            radius+=SectorPad;
            int x=Mathf.Max(0,(int)(center.x-radius)/Sector), y=Mathf.Max(0,(int)(center.y-radius)/Sector);
            return new RectInt(x,y,Mathf.Min(Columns,1+(int)(center.x+radius)/Sector)-x,
                Mathf.Min(Rows,1+(int)(center.y+radius)/Sector)-y);
        }

        // Walk the same rows and linked lists in order, including for blast damage rolls.
        (int first,int stop,int width) SectorRows(Vector2 center,float radius)
        {
            var area=Nearby(center,radius);
            int left=area.xMin;
            return (area.yMin*Columns+left,area.yMax*Columns+left,area.xMax-left);
        }

        // Presentation memory, never a live contact. Check at the actual loss
        // tick, not at the next rendered frame (which can skip several ticks).
        internal List<VisibleEnemy> WitnessedWrecks => Picture(Viewer).Wrecks;
        internal bool WitnessedLoss(int key,int tick) => Picture(Viewer).WitnessedLoss(key,tick);

        // Audio-only totals: no hidden actors, positions or intel leave the sim.
        internal int UnseenLosses => Picture(Viewer).UnseenLosses;
        internal int UnseenBursts => Picture(Viewer).UnseenBursts;
        int countedLossTick=-1;

        internal void RecordWrecks()
        {
            foreach (var (side,picture) in pictures) RecordWrecks(picture,side);
            countedLossTick=Ticks;
        }

        void RecordWrecks(BattlePicture picture,int side)
        {
            for (int i=picture.Wrecks.Count-1;i>=0;i--)
            {
                var wreck=picture.Wrecks[i];
                // Hidden construction must not erase a remembered hull until
                // a witness sees the site again. Vehicle keys are roster indices.
                var hull=people[wreck.Key];
                if (Ticks-wreck.Motion.DamageTick>=Person.WreckTicks || hull.Scrapped && Visible(hull,side))
                    picture.Wrecks.RemoveAt(i);
            }
            foreach (var p in vehicles)
            {
                if (p.DamageTick!=Ticks || p.Health!=Condition.Dead || p.Team.Side==side ||
                    p.Team.Isolated || p.Team.Safe || p.WreckExpired(Ticks)) continue;
                if (picture.WitnessedLoss(p.Key,Ticks)) continue;
                if (Visible(p,side)) picture.Wrecks.Add(new VisibleEnemy(p,1,Ticks));
                else if (countedLossTick!=Ticks) ++picture.UnseenLosses;
            }
        }

        // Events and live contacts share one uninterrupted witness history.
        bool Visible(Person enemy,int side,bool record=true) =>
            Visible(enemy,side,ref enemy.SightFor(side),null,record);

        bool Visible(Person enemy,int side,ref Person.SightMemory sight,BattlePicture batch,bool record)
        {
            var preview=sight.Witness;
            bool seen=FindWitness(enemy,side,batch,ref sight);
            if (record) sight.LiveWitness=sight.Witness;
            else if (batch==null) sight.Witness=preview;
            return seen;
        }

        int ObserverRow(float y) => Mathf.Clamp((int)y/Sector,0,Rows-1);
        // Columns beyond the mask share its last bit and still get exact range checks.
        static int ObserverColumn(float x) => Mathf.Clamp((int)x/Sector,0,63);

        // A whole side can converge on one row, each in a separate range.
        void ReserveObservers(int side,List<Section> teams)
        {
            foreach (var (viewer,picture) in pictures)
                if (viewer!=side && picture.Contacts.Capacity<people.Count) picture.Contacts.Capacity=people.Capacity;
            var own=Picture(side);
            if (own==null) return;
            own.ObserverSlots+=teams[^1].People.Length;
            if (observers!=null && own.ObserverSlots<=observers.Length) return;
            int capacity=Mathf.NextPowerOfTwo(Mathf.Max(32,own.ObserverSlots));
            observers=new Look[capacity];
            observerBounds=new (Vector2,Vector2,float,int,int,ulong)[capacity];
            observerRows=new int[Rows*capacity];
            observerBands ??= new (int,ulong)[Rows];
        }

        void IndexObservers(int group,int first,int end,Vector2 min,Vector2 max)
        {
            float reach=observers[first].Radius+.01f; // Round the search bounds outwards.
            int left=ObserverColumn(min.x-reach), right=ObserverColumn(max.x+reach);
            ulong columns=ulong.MaxValue<<left & ulong.MaxValue>>(63-right);
            observerBounds[group]=(min,max,reach*reach,first,end,columns);
            int last=ObserverRow(max.y+reach);
            for (int row=ObserverRow(min.y-reach);row<=last;row++)
            {
                ref var band=ref observerBands[row];
                band.columns|=columns;
                observerRows[row*observerBounds.Length+band.count++]=group;
            }
        }

        // A single clear view is sufficient. Try the previous witness first.
        // Sorting by distance used to exclude a farther, unobstructed observer.
        bool FindWitness(Person enemy,int side,BattlePicture sweep,ref Person.SightMemory sight)
        {
            var prior=sight.LiveWitness;
            sight.Witness=prior;
            if (prior!=null && prior.Mobile && !prior.Team.Isolated && new Look(prior,Ticks,true).Sees(Map,enemy)) return true;
            sight.Witness=null;
            foreach (var drone in (sweep ?? Picture(side)).Drones)
                if (DroneSees(drone,enemy)) return true;
            // All remaining ground witnesses see the same posture at this instant.
            if (Look.Hidden(enemy)) return false;
            float? exposure=null;
            var point=enemy.Aperture;
            // Only the camera's uninterrupted sweep can share observers.
            // Events between moves still need a fresh look at that instant.
            bool batch=sweep!=null;
            if (!batch || !observersReady)
            {
                int groups=0,count=0;
                if (batch)
                {
                    // Only the live row prefixes can reach this pass's observers.
                    Debug.Assert(observers.Length>=sweep.ObserverSlots);
                    System.Array.Clear(observerBands,0,Rows);
                }
                foreach (var team in Teams(side))
                {
                    if (team.Isolated || team.Safe || team.Stats==Profile.Runner) continue;
                    int start=count;
                    Vector2 min=default,max=default;
                    foreach (var p in team.People)
                    {
                        // Overall sight never tracks through a duck or an unwatched opening.
                        if (!p.Mobile || p.Ducked || p.Inside && !p.WatchingPost) continue;
                        var look=new Look(p,Ticks,true);
                        if (batch)
                        {
                            // A straggler or a marksman mustn't enlarge the whole squad's search.
                            if (count>start && (look.Radius!=observers[start].Radius ||
                                DistanceSquared(look.Eye,observers[start].Eye)>Sector*Sector))
                            {
                                IndexObservers(groups++,start,count,min,max);
                                start=count;
                            }
                            if (count==start) min=max=look.Eye;
                            else
                            {
                                min=Vector2.Min(min,look.Eye);
                                max=Vector2.Max(max,look.Eye);
                            }
                            observers[count++]=look;
                        }
                        else if (look.TryWitness(Map,enemy,ref sight,point,ref exposure)) return true;
                    }
                    if (count>start) IndexObservers(groups++,start,count,min,max);
                }
                if (batch) observersReady=true;
            }
            if (batch)
            {
                int row=ObserverRow(point.y), offset=row*observerBounds.Length;
                ref readonly var band=ref observerBands[row];
                if (band.count==0) return false;
                ulong column=1UL<<ObserverColumn(point.x);
                if ((band.columns & column)==0) return false;
                for (int j=0;j<band.count;j++)
                {
                    ref readonly var group=ref observerBounds[observerRows[offset+j]];
                    if ((group.columns & column)==0) continue;
                    // The nearest point in the eye bounds is at least as close as any eye.
                    float dx=point.x-Mathf.Clamp(point.x,group.min.x,group.max.x);
                    float dx2=dx*dx;
                    if (dx2>group.radiusSquared) continue;
                    float dy=point.y-Mathf.Clamp(point.y,group.min.y,group.max.y);
                    if (dx2+dy*dy>group.radiusSquared) continue;
                    for (int i=group.first;i<group.end;i++)
                        if (observers[i].TryWitness(Map,enemy,ref sight,point,ref exposure)) return true;
                }
            }
            return false;
        }

        // Only a simulation step advances the live picture. The opening
        // formation and pose replays can also be sampled before a step exists.
        // Those samples provide an immediate witness but no retained sight.
        void SampleContacts(BattlePicture picture,int side,bool record)
        {
            picture.Contacts.Clear();
            observersReady=false;
            foreach (var force in sides)
            {
                if (force.Side==side) continue;
                int slot=Person.SightSlot(side,force.Side);
                foreach (var team in Teams(force.Side))
                {
                    if (team.Isolated || team.Safe) continue;
                    foreach (var p in team.People)
                    {
                        if (p.Recovered || p.WreckExpired(Ticks)) continue;
                        ref var sight=ref p.SightAt(slot);
                        if (Ticks<sight.NextLook) continue;
                        if (Visible(p,side,ref sight,picture,record)) picture.Contacts.Add(p);
                        // A new view need not produce a target or even a report.
                        else if (record) sight.NextLook=Ticks+1;
                    }
                }
            }
            picture.SampledAt=Ticks;
            // Only a simulation sample can refresh an order. Camera previews and
            // hidden movement must never change where a squad is looking.
            if (!record) return;
            Person seen=null;
            foreach (var team in Teams(side))
            {
                if (team.ForcedTarget is not Sighting target) continue;
                // A group order can direct several teams at the same contact in this sample.
                if (seen==null || seen.Key!=target.Key) seen=ContactByKey(picture.Contacts,target.Key);
                if (seen!=null && seen.Mobile)
                    team.ForcedTarget=new Sighting(seen,Ticks,target.Source);
                else if (seen!=null || !Sighting.Recent(target.At,-1,Ticks))
                    team.DirectFire(Ticks);
            }
        }

        static Person ContactByKey(List<Person> contacts,int key)
        {
            foreach (var p in contacts)
                if (p.Key==key) return p;
            return null;
        }

        internal bool Stealthy(Group g) => Registered(g) && Team(g).Stealth;

        internal string StealthOrder(Group unit,bool enabled)
        {
            if (!Orderable(unit) || !unit.Stats.Human) return "Select infantry on foot";
            var team=Team(unit);
            if (team.Stealth==enabled) return null;
            team.Stealth=enabled;
            foreach (var p in team.People)
            {
                if (enabled && p.Target is Person enemy &&
                    p.TargetScore(enemy,(enemy.Aperture-p.Aperture).sqrMagnitude,Ticks)==float.MaxValue) p.DropContact(Ticks);
                else p.NextCheck=Mathf.Min(p.NextCheck,Ticks+1);
            }
            // A same-tick camera query or target order must take a fresh look, without erasing a live lock.
            foreach (var (side,picture) in pictures)
            {
                picture.SampledAt=-1;
                if (side==team.Side) continue;
                foreach (var p in team.People)
                {
                    ref var sight=ref p.SightFor(side);
                    if (sight.NextLook>Ticks) sight.NextLook=Ticks;
                }
            }
            visibleAt=-1;
            return null;
        }

        List<Person> GroundContacts(int side)
        {
            var picture=Picture(side);
            if (picture.SampledAt!=Ticks) SampleContacts(picture,side,record:false);
            return picture.Contacts;
        }

        public void VisibleEnemies(float fraction,List<VisibleEnemy> samples)
        {
            // VisibleHelper resolves a pair against the exact list just sampled.
            visibleAt=Ticks;
            visibleSide=Viewer;
            samples.Clear();
            fraction=Mathf.Clamp01(fraction);
            foreach (var p in GroundContacts(Viewer))
                samples.Add(new VisibleEnemy(p,p.SightFor(Viewer).NextLook==Ticks ? 1 : fraction,Ticks));
        }

        // Independent of rendering and UnityEngine.Random, including in captures.
        uint seed=0x5e71b9;
        float Roll()
        {
            seed^=seed<<13; seed^=seed>>17; seed^=seed<<5;
            return (seed&0xffffff)/16777216f;
        }

        void ExpireGrenades(List<Grenade> records)
        {
            for (int i=records.Count-1;i>=0;--i)
                if (Ticks-records[i].Explosion>Grenade.RetentionTicks) records.RemoveAt(i);
        }

        void CombatStep()
        {
            hullTick=-1;
            int expired=0;
            while (expired<shots.Count && Ticks-shots[expired].Tick>Shot.RetentionTicks) ++expired;
            if (expired>0)
            {
                foreach (var (_,picture) in pictures) picture.Shots.RemoveRange(0,expired);
                AllShots?.RemoveRange(0,expired);
            }
            // Flights overlap. A later tracer can arrive ahead of a rocket.
            for (int i=travelling.Count-1;i>=0;--i)
            {
                var round=travelling[i];
                round.index-=expired;
                if (Ticks>round.shot.Tick) AdvanceFlight(ref round);
                if (Ticks<round.shot.LandingTick) { travelling[i]=round; continue; }
                travelling.RemoveAt(i);
                round.recipient.PendingArmorDamage-=round.shot.ArmorDamage;
                Impact(round.shot,round.recipient,round.wall,round.head && round.recipient==round.target,index:round.index);
            }
            foreach (var (_,picture) in pictures) ExpireGrenades(picture.Grenades);
            ExpireGrenades(AllGrenades);
            for (int i=live.Count-1;i>=0;--i)
            {
                var (round,building,spotted)=live[i];
                bool landed=Ticks==round.Tick+Grenade.Flight;
                if (!landed && Ticks<round.Explosion) continue;
                foreach (var (side,picture) in pictures)
                {
                    if (side==round.Side || spotted.Includes(side)) continue;
                    // Check the object before its witnesses duck. Never replay an unseen throw.
                    if (SeenBlast(landed ? round.Landing : round.Landing+Vector3.up,side,building))
                    {
                        picture.Grenades.Add(new Grenade(round.Landing,round.Landing,0,round.Tick));
                        spotted.Add(side);
                    }
                    else if (!landed) ++picture.UnseenBursts;
                }
                if (landed)
                {
                    live[i]=(round,building,spotted);
                    Scatter(round,building);
                    continue;
                }
                Blast(round,building);
                live.RemoveAt(i);
            }
            foreach (var p in people)
            {
                if (Ticks<=1) p.NextCheck=Ticks+1+p.Key%6;
                if (p.Team.Stats==Profile.Runner || Profile.Battery(p.Team.Role)) continue;
                if (p.Team.Stats.Human || p.Team.Stats.MountedGun) p.AdvanceReload(Ticks);
                p.Cover(Ticks);
                if (p.Team.SuppressArea is { } area && SuppressPosition(p,area)) continue;
                var (look,d)=p.Track(Map,Ticks,this);
                if (Profile.Armored(p.Team.Role) && !p.Traverse(Ticks)) continue;
                // Cover already governs the time spent below the sill.
                if (!p.ReadyToFire(Ticks)) continue;
                var enemy=p.Target;
                // Keep tracking until impact, but save the next round if the
                // hits already on their way will finish this vehicle.
                if (enemy.LethalHitPending) continue;
                // Traverse changes the live bearing, not either aperture.
                Debug.Assert(look.Observer==p && d==(p.Aperture-enemy.Aperture).sqrMagnitude);
                if (p.Pinned && Roll()>.12f) { p.NextRound=Ticks+16; continue; }
                bool suppressing=p.ShouldSuppress(enemy,Ticks);
                if (!suppressing && p.SettlingOnMarch(d)) continue;
                if (suppressing && p.Burst>0 && p.PersonalFeed.Mode==FireMode.Dump)
                {
                    p.BreakBurst(Ticks);
                    if (!p.Ready(Ticks)) continue;
                }
                if (!suppressing && p.CanThrow(Ticks,d) && TryThrow(look,enemy)) continue;
                if (p.NeedsGrenade(enemy.Team.Stats))
                { p.DropContact(Ticks); continue; }
                Vector3? firingPoint=null;
                if (FriendlyBlocks(look,enemy,ref firingPoint,commit:true)) continue;
                if (!p.SpendRound()) { p.NextRound=Ticks+10; continue; }
                Shoot(p,enemy,Mathf.Sqrt(d),suppressing);
            }
            MortarStep();
            foreach (var force in sides)
                if (force.Air.Active) StepAir(force);
            RecordWrecks();
            foreach (var (side,picture) in pictures) SampleContacts(picture,side,record:true);
        }

        internal static float TorsoHeight(bool human,Stance stance) =>
            !human ? 2.1f : stance==Stance.Prone ? .37f : stance==Stance.Crouch ? 1.02f : 1.38f;

        // A report can locate a target without retaining a live person.
        internal static float BodyHeight(Battlefield map,Vector2 at,bool human,Stance stance) =>
            TorsoHeight(human,stance)+(human && map!=null ? map.BoardLift(at) : 0);

        internal static bool Peeking(in Motion pose,bool trench,bool moving) =>
            trench && (pose.Exposed || pose.Aiming) && pose.Stance!=Stance.Prone && !moving && !pose.Low;

        internal static float BodyHeight(Battlefield map,Person p,int tick=-1) => BodyHeight(map,p,tick,out _);

        static float BodyHeight(Battlefield map,Person p,int tick,out Stance stance)
        {
            bool human=p.Team.Stats.Human;
            stance=p.Inside ? p.Stance : BodyStance(map,p,tick);
            if (p.Inside) return p.FloorHeight+(human && p.Ducked ? .62f : TorsoHeight(human,stance));
            return BodyHeight(map,p.Position,human,stance);
        }

        internal static Stance BodyStance(Battlefield map,Person p,int tick)
        {
            var stance=p.Stance;
            if (p.Team.Stats.Human && tick>=0 && stance==Stance.Crouch && map!=null &&
                (tick<p.FireUntil || tick<p.LookUntil || p.Vigil>=Vigil.Watching) && map.CutWeight(p.Position)>Battlefield.TrenchBank)
            {
                var pose=new Motion(p,0,tick);
                if (Peeking(pose,true,pose.Speed>.22f)) stance=Stance.Stand;
            }
            return stance;
        }

        void UpdateThrows()
        {
            // Siege runs after combat. Resolve a lost floor once, without replaying the landing warning.
            for (int i=0;i<live.Count;i++)
            {
                if (live[i].building==null) continue;
                var (round,building,spotted)=live[i];
                Grenade next;
                if (Ticks<round.Tick+Grenade.Flight)
                {
                    if (building.Stage==round.SupportStage) continue;
                    round.Remaining(Ticks,out var from,out var aim,out var bend);
                    var room=!building.Collapsed && building.Contains(aim.Ground()) ? building : null;
                    if (bend==default)
                    {
                        float floor=room is { CanAdapt:true } ? Map.Natural(room.Center)+room.Floor : Map.CollisionFloor(from.Ground());
                        aim.y=Mathf.Min(from.y,floor+Grenade.Radius);
                    }
                    var tail=TraceGrenade(from,aim,bend,room,true,round.Side,round.Tick,round.ThrowerKey,out building);
                    next=new Grenade(round,tail,Ticks);
                }
                else
                {
                    if (!building.Collapsed) continue;
                    var at=round.Landing.Ground();
                    var drop=ShotPath.Toss(Map,round.Landing,at.World(Map.CollisionFloor(at)),default);
                    float stop=Mathf.Min(round.Landing.y,drop.Point.y+Grenade.Radius);
                    next=new Grenade(round,Ticks,stop);
                    building=null;
                }
                live[i]=(next,building,spotted);
                Revise(AllGrenades,round,next);
                foreach (var (side,picture) in pictures)
                    if (side==round.Side || spotted.Includes(side)) Revise(picture.Grenades,round,next);
            }
            for (int i=windups.Count-1;i>=0;i--)
            {
                var (actor,round,witnesses,atPost)=windups[i];
                if (Ticks<round.Release)
                {
                    bool throwing=actor.AtPost==atPost && actor.ThrowingAt(Ticks);
                    // Losing sight ends only that viewer's windup. A later hidden injury cannot retime it.
                    foreach (var (side,picture) in pictures)
                    {
                        if (!witnesses.Includes(side) || throwing && picture.Contacts.Contains(actor)) continue;
                        Revise(picture.Grenades,round);
                        witnesses.Remove(side);
                    }
                    if (throwing)
                    {
                        windups[i]=(actor,round,witnesses,atPost);
                        continue;
                    }
                    actor.ThrowInterrupted=true;
                    Revise(AllGrenades,round);
                    Revise(Picture(round.Side)?.Grenades,round);
                }
                windups.RemoveAt(i);
            }

            void Revise(List<Grenade> records,in Grenade round,Grenade next=default)
            {
                if (records==null) return;
                int match=-1;
                for (int j=records.Count-1;j>=0;j--)
                {
                    var seen=records[j];
                    if (seen.Tick!=round.Tick || seen.LostSupport) continue;
                    if (seen.Side==round.Side && seen.ThrowerKey==round.ThrowerKey) { match=j; break; }
                    // Anonymous landings publish in reverse order. Rubble can leave their positions identical.
                    if (match<0 && seen.Side==0 && next.LostSupport &&
                        seen.Landing.Equals(round.Landing)) match=j;
                }
                if (match<0) return;
                var prior=records[match];
                records[match]=next.Side==0 ? new Grenade(prior,Mathf.Max(prior.Tick,Ticks-1)) :
                    next.LostSupport ? new Grenade(prior,Ticks,next.Landing.y) : new Grenade(prior,next,Ticks);
            }
        }

        // Single shots have a higher chance than each round in a burst.
        // Target size and distance are accounted for before shared cover and evasion.
        internal float VehicleEngagementChance(Person p,Person enemy,float distance)
        {
            bool launcher=p.Launcher;
            var gun=p.Team.Vehicle?.Gun;
            float accuracy=launcher ? .84f : gun.Accuracy;
            if (p.Crew.GunnerHurt) accuracy*=.65f;
            float size=enemy.Team.Vehicle?.TargetSize ?? .55f;
            float range=distance/(launcher ? Person.AntiArmorEffective : gun.Range);
            float motion=launcher ? p.MovementAccuracy() :
                1-gun.MovementPenalty*Mathf.Clamp01(p.Velocity.magnitude/p.Team.Speed);
            // Vehicles don't accumulate suppression. A recent hit briefly disrupts aim.
            float pressure=!launcher && p.DamageTick>=0 && Ticks-p.DamageTick<40 ? .85f : 1-.6f*p.Strain;
            float skill=1+Mathf.Min(p.Experience,80)*.002f;
            // A smaller silhouette also loses more angular width as the range opens.
            return Mathf.Min(.95f,accuracy*size*skill*motion*pressure/(1+.9f*range*range/(size*size)));
        }

        Vector3 DirectPoint(Person p) => DirectPoint(p,out _);

        Vector3 DirectPoint(Person p,out Stance stance)
        {
            if (!p.AtPost)
            {
                float ground=p.Inside ? Map.SightBase(p.Position,p.Building) : p.SightGround(Map,p.Position);
                return p.Position.World(ground+BodyHeight(Map,p,Ticks,out stance));
            }
            stance=p.Stance;
            var b=p.Building;
            var at=b.PortOrigin(p.Post);
            float height=p.Ducked ? .62f : b.PortHeight(p.Post);
            return at.World(Map.SightBase(at,b)+p.FloorHeight+height);
        }


        Vector3 RoofCradle(Person p,Vector2 aim)
        {
            var plates=p.Team.Vehicle.Plates;
            var pivot=p.Position+p.Facing*plates.Pivot.x+Vector2.Perpendicular(p.Facing)*plates.Pivot.y;
            var cradle=plates.Cradle;
            var at=pivot+aim*cradle.x+Vector2.Perpendicular(aim)*cradle.z;
            var bed=p.PhysicalBed(Map);
            return at.World(bed.Height+cradle.y+Vector2.Dot(bed.Slope,at-p.Position));
        }

        // Sample only on a confirmed sighting. The rig never follows a hidden target.
        internal float MountSlope(Person p,Person target)
        {
            var delta=DirectPoint(target)-RoofCradle(p,p.LookFacing);
            return delta.y/Mathf.Max(.1f,delta.Ground().magnitude);
        }

        Vector3 GunTip(Person p) => p.Building.NestMuzzle.World(Map.Natural(p.Building.Center)+p.Building.PortHeight(p.Post));

        Vector3 Muzzle(Person p,ref Vector3 start,Vector3 end,Vector2 aim,out float barrel)
        {
            barrel=Profile.Armored(p.Team.Role) ? 2 : .68f;
            if (p.MountedNest!=null) return GunTip(p);
            if (p.AtPost) return start;
            if (p.Team.Stats.MountedGun)
            {
                start=RoofCradle(p,aim);
                barrel=p.Team.Vehicle.Plates.Barrel;
            }
            return start+Vector3.ClampMagnitude((end-start)*.35f,barrel);
        }

        internal bool FriendlyInLane(Person shooter,Vector3 from,Vector3 aim,bool rocket=false) =>
            FriendlyInLane(new Look(shooter,Ticks),from,aim,rocket);

        bool FriendlyInLane(in Look look,Vector3 from,Vector3 aim,bool rocket=false)
        {
            var path=new ShotPath { Time=1, Bend=rocket ? ShotPath.Arc(aim-from) : default };
            Intercept(ref path,from,aim,from.Ground(),aim.Ground(),look.Observer,null,look);
            return path.Contact!=null;
        }

        bool FriendlyBlocks(in Look look,Person target,ref Vector3? firingPoint,bool commit=false)
        {
            var p=look.Observer;
            if (p.NeedsGrenade(target.Team.Stats)) return false;
            // Only the unmodified origin is common to the scan. Kneeling and mounts move it.
            firingPoint??=DirectPoint(p);
            var start=firingPoint.Value;
            var end=DirectPoint(target);
            if (target.Team.Stats.Human && p.MountedNest==null && !p.Team.Stats.MountedGun)
            {
                if (!FriendlyInLane(look,start,end)) return false;
                // A prone rifle can take a knee over another prone soldier.
                // Selection only tests the lane. The actual rise costs aim time.
                if (!p.CanKneel(Ticks)) return true;
                start.y+=TorsoHeight(true,Stance.Crouch)-TorsoHeight(true,Stance.Prone);
                if (FriendlyInLane(look,start,end) || ShotPath.First(Map,start,end).Blocked) return true;
                if (commit) p.KneelToFire(Ticks);
                return commit;
            }
            var aim=p.Team.Stats.MountedGun ? (end-start).Ground().normalized : default;
            var muzzle=Muzzle(p,ref start,end,aim,out _);
            if (!target.Team.Stats.Human) end=HullPoint(Map,target,muzzle,end);
            return start!=muzzle && FriendlyInLane(look,start,muzzle) || FriendlyInLane(look,muzzle,end,p.Launcher);
        }

        internal bool MountBlocked(Person p,Person target)
        {
            var start=DirectPoint(p);
            var tip=p.MountedNest!=null ? GunTip(p) : start;
            if (tip!=start && FirstVisible(start,tip) is Person guard) return guard!=target;
            var end=DirectPoint(target);
            if (p.Launcher && !target.Team.Stats.Human) end=HullPoint(Map,target,tip,end);
            return FirstVisible(tip,end,p.Launcher) is Person plate && plate!=target;

            // An unseen hull still catches a committed round. It cannot change the crew's choice.
            Person FirstVisible(Vector3 from,Vector3 to,bool rocket=false)
            {
                Person first=null;
                float time=1;
                Vector2 a=from.Ground(), b=to.Ground();
                foreach (var hull in ShotHulls(a,b,alongShot:true))
                {
                    if (!ShotPath.Crosses(Map,hull,from,to,out float t,rocket) || t>time) continue;
                    if (hull!=target && !new Look(p,Ticks,true).Sees(Map,hull,retainWitness:false)) continue;
                    first=hull;
                    time=t;
                }
                return first;
            }
        }

        internal static Vector3 HullPoint(Battlefield map,Person enemy,Vector3 from,Vector3 center)
        {
            var plates=enemy.Team.Vehicle.Plates;
            if (plates==null) return HullPoint(enemy.Team.Role,enemy.Facing,from,center);
            // Keep a successful roll on the fixed body even when an empty bed
            // or a low deck leaves air at the usual aim height.
            var bed=enemy.PhysicalBed(map);
            center.y=bed.Height+Mathf.Min(TorsoHeight(false,default),plates.Hull.max.y-.08f);
            from.y=center.y+Vector2.Dot(bed.Slope,from.Ground()-enemy.Position);
            if (!ShotPath.Crosses(map,enemy,from,center,out float t)) return center;
            // Aim just inside the face so the launch trace also owns its exact normal.
            return Vector3.MoveTowards(Vector3.Lerp(from,center,t),center,.01f);
        }

        // A remembered report has a chassis role and heading, but no live model.
        internal static Vector3 HullPoint(Role role,Vector2 forward,Vector3 from,Vector3 center)
        {
            var half=Routes.WreckSize(role);
            var d=(from-center).Ground();
            float span=Mathf.Max(Mathf.Abs(Vector2.Dot(d,forward))/half.x,
                Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(forward)))/half.y);
            return span<=1 ? center : center+d.World(0)/span;
        }

        Shot Shoot(Person p,Person enemy,float distance,bool? suppress=null)
        {
            bool suppressing=suppress ?? p.ShouldSuppress(enemy,Ticks);
            bool heavy=Profile.Armored(p.Team.Role);
            // A tank's main gun fires one heavy round at a time, then reloads.
            bool tank=p.Team.Role==Role.Tank;
            bool launcher=p.Launcher;
            bool guard=p.MemberRole==Role.Guard || p.Gunner;
            bool sniper=p.MemberRole==Role.Sniper && !guard;
            float sightScale=sniper ? .42f : 1;
            float pauseRoll=Roll();
            var mode=FireMode.Measured;
            bool mounted=p.Team.Stats.MountedGun;
            if (mounted || !heavy && !launcher) mode=p.Cycle(Ticks,distance,pauseRoll,enemy,suppressing);
            else
            {
                var gun=p.Team.Vehicle?.Gun;
                if (p.Burst==0) p.Burst=launcher ? 1 : gun.Burst;
                p.Burst=Mathf.Min(p.Burst-1,p.Ammo);
                p.NextRound=Ticks+(p.Burst>0 ? gun.IntervalTicks :
                    tank ? gun.ReloadTicks+(int)(Roll()*gun.ReloadSpread) : launcher ? 100 :
                    Person.BurstPause(33,distance,pauseRoll));
            }
            if (launcher) p.Launched(Ticks,enemy.Aperture);
            else if (heavy)
            {
                p.FireUntil=Ticks+Person.FireGestureTicks;
                if (p.Burst==0) p.NextRound=Ticks+p.Crew.Reload(p.NextRound-Ticks);
            }
            p.SuppressiveBurst=suppressing;
            if (suppressing) p.LastSuppression=Ticks;
            float chance;
            if (heavy || launcher) chance=VehicleEngagementChance(p,enemy,distance);
            else
            {
                float movement=p.MovementAccuracy();
                // A snap shot has less time to settle. Losing the target resets focus.
                float focus=guard ? p.GuardFocus : p.RifleFocus;
                chance=Person.RifleChance(distance*sightScale)*focus;
                chance*=movement*(1-.78f*p.Strain)*(.88f+Mathf.Min(p.Experience,80)*.005f);
                // At arm's length the target fills the sight even during a short rush.
                if (distance<2*Look.Close)
                {
                    float clear=(guard ? focus : .82f)*(.66f+.34f*Mathf.Clamp01(movement))*(1-.62f*p.Strain);
                    float ratio=distance/Look.Close;
                    chance=Mathf.Lerp(chance,clear,Mathf.SmoothStep(1,0,ratio*.5f)/(1+1.5f*ratio*ratio));
                }
            }
            bool atWindow=enemy.AtPost;
            if (atWindow)
            {
                float exposure=enemy.Ducked ? .025f : enemy.Building.IsRoof(enemy.Post) ? .2f : enemy.Exposed ? .14f : .085f;
                chance*=exposure/(1+.7f*enemy.Building.Fortification);
            }
            else if (enemy.Team.Stats.Human && Map.Sheltered(enemy.Position,out bool floor))
            {
                if (floor || Person.Screens(Map,enemy.Position,p.Aperture)) chance*=.13f;
            }
            else if (enemy.Team.Stats.Human && enemy.Sheltered && Person.Screens(Map,enemy.Position,p.Aperture)) chance*=.32f;
            if (enemy.Stance==Stance.Prone) chance*=.51f;
            if (enemy.DiveUntil>Ticks) chance*=.8f;
            else if (enemy.Velocity.sqrMagnitude>.25f && distance>0)
            {
                // Running across the sight is harder to follow than closing straight in.
                float crossing=Mathf.Abs(Vector2.Dot(enemy.Velocity,Vector2.Perpendicular(enemy.Aperture-p.Aperture)))/distance;
                chance*=1-.12f*Mathf.Clamp01(enemy.Velocity.magnitude/4)-.23f*Mathf.Clamp01(crossing/4);
            }
            if (mode==FireMode.Dump) chance*=p.PersonalFeed.Accuracy;
            else if ((!heavy || mounted) && !launcher)
            {
                int fired=p.BurstRound;
                if (fired>1) chance/=1+(fired-1)*(guard || mounted ? .18f : .55f);
            }
            bool hit=Roll()<Mathf.Min(.95f,chance*(suppressing ? .2f : 1));
            var start=DirectPoint(p);
            var impact=DirectPoint(enemy,out var stance);
            var origin=start.Ground();
            var end=impact.Ground();
            var offset=end-origin;
            var aim=offset.normalized;
            p.ShotFacing=aim;
            float span=offset.magnitude;
            // A fixed gun has one barrel for the entire crew. The guarded
            // aperture still owns incoming shots and the clearance to the tip.
            bool fixedGun=p.MountedNest!=null;
            var muzzle=Muzzle(p,ref start,impact,aim,out float barrel);
            // A truck across the gun rest still blocks the barrel when the crew aims at that truck.
            bool checkTarget=hit && !enemy.Inside;
            var path=muzzle==start ? default : ShotPath.Remaining(Map,start,muzzle,false,0,0,this,p,fixedGun ? null : enemy,
                !fixedGun && checkTarget && span<=barrel+enemy.ShotReach,stance);
            bool head=hit && enemy.DirectHitCue(Ticks,ref impact);
            bool overshoot=false;
            if (hit && !enemy.Team.Stats.Human) impact=HullPoint(Map,enemy,muzzle,impact);
            if (!hit)
            {
                // Scale the miss cloud with the same sight picture as the shot.
                float spread=Mathf.Min(.7f*span,atWindow ? 2 : 4.7f+distance*.05f*sightScale);
                if (mounted && !atWindow)
                {
                    float motion=Mathf.Clamp01(p.Velocity.magnitude/p.Team.Speed);
                    spread*=.46f+.45f*motion+.035f*p.PersonalFeed.Fired;
                }
                var miss=end+new Vector2(Roll()-.5f,Roll()-.5f)*spread;
                if (atWindow)
                {
                    impact=miss.World(impact.y+Roll()-.5f);
                    impact=muzzle+(impact-muzzle).normalized*p.Range;
                }
                else
                {
                    // Long small-arms misses pass above the sight line. Forcing
                    // them all into the dirt clips the next rifleman's ankles.
                    float depth=Vector2.Dot(miss-end,aim);
                    overshoot=depth>0 && !heavy && !launcher && enemy.Team.Stats.Human;
                    if (!overshoot && !heavy && !launcher && enemy.Team.Stats.Human)
                        miss-=aim*Mathf.Min(span*.2f,ProneRear);
                    impact=miss.World(overshoot ? impact.y+depth : Map.CollisionFloor(miss)+.08f);
                }
            }
            var intended=hit ? (enemy.Team.Stats.Human ? Strike.Person : Strike.Armor) :
                atWindow ? Strike.Pass : Strike.Ground;
            var destination=impact;
            bool obstructed=path.Blocked || path.Contact!=null || path.Outside;
            if (obstructed) muzzle=start;
            if (!fixedGun || !obstructed)
                path=ShotPath.Remaining(Map,muzzle,impact,launcher,0,0,this,p,enemy,checkTarget,stance);
            bool pass=path.Outside || (overshoot || checkTarget || atWindow && !hit) && path.Passed;
            if (path.Blocked || pass) hit=false;
            var recipient=path.Contact ?? enemy;
            if (recipient!=enemy) hit=!path.Hull || heavy || launcher || !Profile.Armored(recipient.Team.Role);
            var role=p.Team.Role;
            var weapon=mounted ? Weapon.MountedGun : heavy ? (role==Role.Tank ? Weapon.Cannon : Weapon.Autocannon) :
                launcher ? Weapon.Launcher :
                guard ? Weapon.Machinegun : sniper ? Weapon.Marksman : Weapon.Rifle;
            var strike=path.Hull ? Strike.Armor : hit ? Strike.Person :
                path.Wall!=null ? Strike.Wall : pass ? Strike.Pass : Strike.Ground;
            var shot=PublishShot(p,muzzle,destination,path,weapon,strike,hit,recipient);
            var wall=path.ImpactWall(strike,recipient);
            if (heavy || launcher)
            {
                QueueFlight(shot,enemy,wall,head,destination,intended,path.Time,p.Range,atWindow ? enemy.Building : null,p,recipient);
                enemy.NoticeFire(Map,p,Ticks);
            }
            else
            {
                // Check the recipient's view before pressure can turn them toward the sound.
                if (recipient.Team.Stats.Human && recipient.Team.Side!=p.Team.Side && !path.Blocked)
                    recipient.NoticeFire(Map,p,Ticks);
                shot=Impact(shot,recipient,wall,head && recipient==enemy,mode,shots.Count-1);
            }
            return shot;
        }

        Shot PublishShot(Person p,Vector3 muzzle,Vector3 destination,ShotPath path,Weapon weapon,Strike strike,
            bool hit,Person recipient)
        {
            // Accepting a move ends the firing gesture, but cannot conceal a recent shot.
            if (p.Team.Stats.Human) p.RevealUntil=p.FireUntil+Person.FlashMemory;
            bool heavy=Profile.Armored(p.Team.Role);
            bool vehicle=strike==Strike.Armor && (heavy || p.Launcher);
            Shot ForSide(int side) => new Shot(muzzle,path.Point,p.Team.Side,Ticks,hit,p.Team.Side==side || Visible(p,side),
                weapon,strike,p.Team.Side==side ? p.Team.Id : p.Key,weapon==Weapon.Marksman,
                path.Wall?.Id ?? -1,weapon==Weapon.Cannon && p.LastBlast,
                vehicle ? (recipient.Team.Side==side ? recipient.Team.Id : recipient.Key) : -1,heavy ? -1 : p.Slot,
                path,hit ? recipient.Team.Side : 0);
            var shot=ForSide(1);
            AllShots?.Add(shot);
            foreach (var (side,picture) in pictures)
                picture.Shots.Add(ShotReport(side==1 ? shot : ForSide(side),recipient,side,destination));
            return shot;
        }

        Shot ShotReport(in Shot shot,Person recipient,int side,Vector3 aim)
        {
            bool bystander=sides.Length>2 && shot.Side!=side;
            bool seen=recipient==null ? shot.Side==side || SeenBlast(shot.Impact,side) :
                recipient.Team.Side==side || !bystander && shot.Strike is not (Strike.Armor or Strike.Person) || (shot.Strike switch
            {
                Strike.Armor or Strike.Person => !recipient.Team.Isolated && !recipient.Team.Safe &&
                    Visible(recipient,side,record:false),
                Strike.Pass => shot.Seen,
                _ => SeenBlast(shot.Impact,side)
            });

            // A bystander can see one end without learning the other end.
            var report=seen && (shot.Seen || shot.Strike!=Strike.Pass) ? shot : new Shot(shot,aim);
            return shot.Seen ? report : new Shot(report);
        }

        void QueueFlight(in Shot shot,Person target,Structure wall,bool head,Vector3 aim,Strike intended,
            float time,float range,Structure window=null,Person shooter=null,Person recipient=null)
        {
            recipient??=target;
            travelling.Add(new Flight { shot=shot,shooter=shooter,target=target,recipient=recipient,wall=wall,head=head,index=shots.Count-1,
                aim=aim,intended=intended,time=time,range=range,window=window });
            recipient.PendingArmorDamage+=shot.ArmorDamage;
        }

        void AdvanceFlight(ref Flight round)
        {
            var shot=round.shot;
            var target=round.target;
            int elapsed=Ticks-shot.Tick-1;
            float after=round.time*shot.Fraction(elapsed);
            // Trace to the incoming face even when the chassis now overlaps
            // the old aim point. A wreck remains solid until it is removed.
            bool armor=round.intended==Strike.Armor;
            bool person=round.intended==Strike.Person;
            bool body=person && round.window==null && target.Mobile && !target.Inside && !target.Team.Isolated;
            bool continueRay=armor || person && (round.window==null || after>1 || !target.Mobile ||
                !target.AtPost || target.Building!=round.window || target.Ducked ||
                (round.window.PortOrigin(target.Post)-round.aim.Ground()).sqrMagnitude>.0001f);
            var path=ShotPath.Remaining(Map,shot.Muzzle,round.aim,shot.Weapon==Weapon.Launcher,after,
                continueRay ? round.range : 0,this,round.shooter,target,body || armor && target.HullPresent(Ticks));
            var recipient=path.Contact ?? target;
            bool through=continueRay || round.intended==Strike.Pass;
            bool pass=path.Outside || through && path.Passed;
            var strike=path.Wall!=null ? Strike.Wall : path.Hull ? Strike.Armor : pass ? Strike.Pass :
                path.Contact!=null ? Strike.Person : through || path.Ground ? Strike.Ground : round.intended;
            // Ignore sub-millimetre jitter in flight, then publish the exact face.
            bool unchanged=recipient==round.recipient && strike==shot.Strike && shot.WallId==(path.Wall?.Id ?? -1) &&
                shot.SameArmorDamage(path) &&
                (Ticks<shot.LandingTick ? (shot.Impact-path.Point).sqrMagnitude<.000001f :
                    shot.Impact.Equals(path.Point) && shot.ImpactNormal==path.Normal && shot.Material==path.Material);
            if (unchanged && strike is not (Strike.Armor or Strike.Person) && (sides.Length==2 || Ticks<shot.LandingTick)) return;

            // Sight can break or return even when the same plate stays on the ray.
            int Vehicle(int side) => strike!=Strike.Armor ? -1 : recipient.Team.Side==side ? recipient.Team.Id : recipient.Key;
            int index=round.index;
            bool transferred=round.recipient!=recipient;
            var next=unchanged ? shot : new Shot(shot,path,strike,Vehicle(1),elapsed,after,transferred);
            if (AllShots!=null && !unchanged) AllShots[index]=next;
            foreach (var (side,picture) in pictures)
            {
                var cue=side==1 ? next : new Shot(next,picture.Shots[index],Vehicle(side));
                picture.Shots[index]=ShotReport(cue,recipient,side,round.aim);
            }
            if (unchanged) return;
            round.recipient.PendingArmorDamage-=shot.ArmorDamage;
            round.recipient=recipient;
            recipient.PendingArmorDamage+=next.ArmorDamage;
            round.shot=next;
            round.time=path.Time;
            round.wall=path.ImpactWall(strike,recipient);
        }

        // The cutoff is a game envelope, not a universal angle. Rough masonry
        // sheds speed and scatters more than plate. A functioning explosive
        // charge bursts at contact. Only a grazing, failed rocket can skid.
        Shot Deflect(in Shot shot,Person recipient,int index)
        {
            if (shot.Deflected || shot.Charge!=null || shot.ImpactNormal==default ||
                shot.Strike is Strike.Pass or Strike.Person) return shot;
            bool plate=shot.Strike==Strike.Armor && recipient!=null && Profile.Armored(recipient.Team.Role);
            bool metal=plate || shot.Material==CoverMaterial.Metal;
            if (!metal && shot.Material!=CoverMaterial.Stone) return shot;
            var normal=shot.ImpactNormal;
            var incoming=shot.ImpactTangent.normalized;
            float closing=-Vector3.Dot(incoming,normal);
            bool rocket=shot.Weapon==Weapon.Launcher, solid=shot.Weapon==Weapon.Cannon;
            if ((rocket || solid) && !plate || closing<=0) return shot;
            // Physical inputs only. A local variation never advances the battle
            // RNG or depends on the spectator, the frame rate or the firing rig.
            var at=shot.Impact;
            uint grain=PersonalKit.MixKey(unchecked((uint)(shot.Tick*7919+(int)(at.x*31)*397+(int)(at.z*31))));
            float limit=(rocket ? .105f : solid ? .19f : metal ? .34f : .18f)*(.67f+.33f*(grain&255)/255f);
            if (closing>=limit) return shot;
            float skim=1-closing/limit;
            var tangent=incoming+normal*closing;
            var drift=Vector3.Cross(normal,tangent)*(((grain>>8)&255)/127.5f-1);
            var away=(tangent+normal*(.025f+closing*(metal ? .52f : .78f))+drift*(metal ? .045f : .14f)).normalized;
            float reach=(rocket ? 4 : solid ? 24 : metal ? 16 : 8)*(.38f+.62f*skim);
            var start=at+normal*.012f;
            var tail=ShotPath.Remaining(Map,start,start+away*reach,false,0,0,this);
            var end=tail.Point;
            // The same nearest-contact test handles people, vehicles and cover on the second leg.
            var next=tail.Contact;
            var result=new Shot(shot,end-at,next!=null || tail.Blocked);
            if (index>=0)
            {
                if (AllShots!=null) AllShots[index]=result;
                foreach (var (side,picture) in pictures)
                {
                    var cue=picture.Shots[index];
                    if (cue.DepartureOnly) continue;
                    bool shown=cue.Seen && (next!=null
                        ? next.Team.Side==side || Visible(next,side,record:false)
                        : !tail.Blocked || SeenBlast(end+tail.Normal*.025f,side,tail.Wall));
                    picture.Shots[index]=new Shot(cue,shown ? result.Deflection : default,shown && result.DeflectionStopped);
                }
            }
            if (next is { } victim && victim.Team.Stats.Human)
            {
                victim.Suppress(at.Ground(),.27f,Ticks);
                float remaining=skim*(1-.75f*(end-at).magnitude/reach);
                if (!rocket && (solid || ((grain>>16)&255)<remaining*190))
                {
                    if (!victim.Inside) freshCasualties.Add(victim);
                    victim.ResolveInjury(Map,false,1,Ticks,away.Ground().normalized);
                }
            }
            return result;
        }

        internal Shot Impact(in Shot incoming,Person enemy,Structure wall,bool head,FireMode mode=FireMode.Measured,int index=-1)
        {
            var shot=Deflect(incoming,enemy,index);
            bool suppressing=mode==FireMode.Suppress;
            bool heavy=shot.Weapon is Weapon.Cannon or Weapon.Autocannon;
            var charge=shot.Charge;
            bool guard=shot.Weapon is Weapon.Machinegun or Weapon.MountedGun, sniper=shot.Sniper;
            var impact=shot.Impact;
            var at=impact.Ground();
            var from=shot.Muzzle.Ground();
            bool hit=shot.Hit;
            // Only an explosive round damages the room on a clean hit through a window.
            if (!suppressing && !shot.Deflected && wall!=null && (charge!=null || !hit))
            {
                float damage=shot.Weapon switch
                {
                    Weapon.Cannon => charge==BlastCharge.Tank ? .16f : .049f,
                    Weapon.Autocannon => .015f,
                    _ => .0002f
                };
                Damage(wall,damage,impact);
            }
            if (hit && enemy.Mobile && !enemy.Team.Isolated &&
                !(shot.ArmorDamage==0 && Profile.Armored(enemy.Team.Role)))
            {
                var aim=(at-from).normalized;
                bool hull=!enemy.Team.Stats.Human;
                if (Profile.Armored(enemy.Team.Role) || shot.Weapon==Weapon.Launcher && shot.Strike==Strike.Armor)
                {
                    // Spend the reserved damage even on a soft launcher target.
                    // Wound caps it at durability and ignores a second hit on a wreck.
                    enemy.Wound(false,Ticks,shot.ArmorDamage,enemy.StruckSeat(Map,impact));
                }
                else if (charge==BlastCharge.Tank && enemy.Team.Stats.Human)
                {
                    BlastPerson(charge,at,enemy,0,aim,direct:true,head:head);
                }
                else
                {
                    if (!hull && !enemy.Inside) freshCasualties.Add(enemy);
                    enemy.ResolveInjury(Map,Roll()<(heavy ? .24f : .065f),Roll(),Ticks,aim,head,
                        blast:shot.Weapon==Weapon.Autocannon);
                }
                if (hull)
                {
                    enemy.ImpactDirection=aim;
                    enemy.ImpactWeapon=shot.Weapon;
                }
            }
            if (charge!=null && shot.Strike!=Strike.Pass)
            {
                if (shot.Strike==Strike.Ground) Map.Routes.MarkImpact(at);
                // Skip only a confirmed hit. A miss affects the intended
                // target just like anybody else at that distance.
                Explode(charge,impact,wall,hit ? enemy : null,shot.Muzzle,screen:enemy);
                return shot;
            }
            float pressure=suppressing ? .29f : heavy ? .47f : guard ? .21f : mode==FireMode.Dump ? .19f : .116f;
            const float reach=SuppressionRadius;
            // A near miss still affects the contact. Count it only once, even
            // when the contact also falls inside the impact area.
            // A round aimed at masonry can suppress bystanders without a designated victim.
            bool reached=enemy!=null && (hit || wall==null && shot.ImpactNormal==default);
            if (!reached && enemy is { AtPost:true } && enemy.Building==wall)
            {
                var offset=DirectPoint(enemy)-impact;
                reached=offset.sqrMagnitude<reach*reach && Mathf.Abs(offset.y)<FloorTolerance;
            }
            bool direct=(sniper || suppressing) && reached;
            bool felt=direct;
            if (direct) enemy.Suppress(from,suppressing ? .42f : hit ? .8f : .46f,Ticks);
            // A high miss has no landing effect, but nearby soldiers still hear
            // the crack. Window exits and rounds leaving the map may end far away.
            bool overhead=shot.Strike==Strike.Pass && !heavy && charge==null && enemy is { Inside:false } &&
                (impact-DirectPoint(enemy)).sqrMagnitude<reach*reach;
            if (shot.Strike==Strike.Pass && !overhead)
            {
                if (!felt) enemy?.Suppress(from,pressure*.5f,Ticks);
                return shot;
            }
            bool areaFire=suppressing && enemy==null;
            int mask=hit && enemy?.Team.Side==shot.Side ? NeedsAid-1 : Opponents(shot.Side);
            var (first,stop,width)=SectorRows(at,reach);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var q=(occupants[cell]&mask)!=0 ? sectors[cell] : null;q!=null;q=q.NextInSector)
            {
                if (direct && q==enemy || q.Team.Side==shot.Side && !(hit && q==enemy)) continue;
                float d=DistanceSquared(q.Aperture,at);
                if (d>=reach*reach) continue;
                if (q.Inside && (overhead || !q.AtPost || wall!=null && q.Building!=wall)) continue;
                bool checkFloor=wall!=null || q.Inside;
                if (overhead || checkFloor || areaFire)
                {
                    var body=DirectPoint(q);
                    float dy=body.y-impact.y;
                    if (overhead)
                    {
                        d+=dy*dy;
                        if (d>=reach*reach) continue;
                    }
                    if (checkFloor && Mathf.Abs(dy)>FloorTolerance) continue;
                    if (areaFire && !Map.ClearViewAt(at,impact.y,body.Ground(),body.y)) continue;
                }
                q.Suppress(from,pressure*(1-d/(reach*reach)),Ticks);
                felt|=q==enemy;
            }
            // A round that cracks past its target still keeps their head down.
            if (!felt && !hit && reached) enemy.Suppress(from,pressure*.5f,Ticks);
            return shot;
        }

        internal bool TryThrow(Person p,Person enemy) => TryThrow(new Look(p,Ticks),enemy);

        bool TryThrow(in Look look,Person enemy)
        {
            var p=look.Observer;
            var at=enemy.Aperture;
            p.NextThrow=Ticks+80+KeyDelay(p);
            if (!enemy.Sheltered && !Profile.Armored(enemy.Team.Role))
            {
                bool cluster=false;
                foreach (var q in enemy.Team.People)
                    if (q!=enemy && q.Mobile && DistanceSquared(q.Aperture,at)<16 && look.Sees(Map,q))
                    { cluster=true; break; }
                if (!cluster) return false;
            }
            if (!Clear(at,Map.SightBase(at,enemy.Inside ? enemy.Building : null)+enemy.FloorHeight)) return false;
            float angle=Roll()*Mathf.PI*2;
            at=Map.Size.Clamp(at+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(.8f+Roll()*3.8f));
            var round=GrenadeFlight(p,enemy,at,out var building);
            // The arc can clip a wall or settle on a different floor after scatter.
            if (!Clear(round.Landing.Ground(),round.Landing.y)) return false;
            LaunchGrenade(p,at,round,building);
            return true;

            bool Clear(Vector2 point,float height)
            {
                foreach (var active in live)
                    if (active.round.Side==p.Team.Side && DistanceSquared(active.round.Landing.Ground(),point)<81) return false;
                foreach (var team in Teams(p.Team.Side))
                {
                    if (team.Isolated || team.Safe || team.Riding!=null) continue;
                    foreach (var mate in team.People)
                    {
                        if (mate.Health==Condition.Dead) continue;
                        float d2=DistanceSquared(mate.Position,point);
                        if (d2>=25) continue;
                        float floor=Map.SightBase(mate.Position,mate.Inside ? mate.Building : null)+mate.FloorHeight;
                        if (Mathf.Abs(floor-height)<FloorTolerance) return false;
                        // A trench lip can separate floors without putting the soldier beyond fragments.
                        float dy=height-BlastBody(mate,floor);
                        float radius=BlastCharge.Grenade.FragmentRadius;
                        if (d2+dy*dy<=radius*radius) return false;
                    }
                }
                return true;
            }
        }

        internal void LaunchGrenade(Person p,Person enemy,Vector2 at)
        {
            var round=GrenadeFlight(p,enemy,at,out var building);
            LaunchGrenade(p,at,round,building);
        }

        void LaunchGrenade(Person p,Vector2 at,Grenade round,Structure building)
        {
            p.Team.NextAreaEvent=Ticks+400+KeyDelay(p);
            Witnesses spotted=default;
            foreach (var (side,picture) in pictures)
            {
                if (side!=round.Side)
                {
                    if (!Visible(p,side)) continue;
                    spotted.Add(side);
                }
                picture.Grenades.Add(round);
            }
            live.Add((round,building,spotted));
            windups.Add((p,round,spotted,p.AtPost));
            AllGrenades.Add(round);
            --p.Grenades;
            p.ShotFacing=(at-p.Aperture).normalized;
            p.ThrowInterrupted=false;
            p.ThrowUntil=Ticks+Grenade.Flight;
            p.NextThrow=Ticks+260+p.Key%65;
            p.NextRound=Ticks+26;
            p.BreakBurst(Ticks);
        }

        internal Grenade GrenadeFlight(Person thrower,Person enemy,Vector2 at,out Structure building)
        {
            var from=DirectPoint(thrower);
            var room=enemy.Inside && enemy.Building.Contains(at) ? enemy.Building : null;
            var aim=at.World((room==null ? Map.CollisionFloor(at) : Map.SightBase(at,room)+enemy.FloorHeight)+.12f);
            return TraceGrenade(from,aim,Grenade.Arc,room,room is { CanAdapt:true } && enemy.Lift>0,
                thrower.Team.Side,Ticks,thrower.Key,out building);
        }

        Grenade TraceGrenade(Vector3 from,Vector3 aim,Vector3 bend,Structure room,bool settle,int side,int tick,
            int key,out Structure building)
        {
            var hulls=ShotHulls(from.Ground(),aim.Ground());
            var path=ShotPath.Toss(Map,from,aim,bend,hulls:hulls);
            building=path.Hull ? null : path.Wall ?? room;
            var landing=Rest(path);
            bool aboveFloor=path.Passed && settle;
            if (aboveFloor || path.Normal!=default && path.Normal.y<=0)
            {
                var below=landing.Ground();
                float floor=aboveFloor && room is { CanAdapt:true } ? Map.Natural(room.Center)+room.Floor : Map.CollisionFloor(below);
                var ground=below.World(floor+Grenade.Radius);
                if (ground.y<landing.y)
                {
                    var drop=ShotPath.Toss(Map,landing,ground,default,hulls:hulls);
                    building=drop.Hull ? null : drop.Wall ?? building;
                    landing=Rest(drop);
                }
            }
            // A blind gun recess is inside the footprint, but outside the crew compartment.
            if (building!=null && (building.Collapsed || !building.Contains(landing.Ground()) ||
                !building.CanAdapt && building.Overhead>0)) building=null;
            return new Grenade(from,landing,side,tick,aim,path.Time,key,building?.Stage ?? 0,bend.y);

            Vector3 Rest(in ShotPath hit)
            {
                var center=hit.Point+hit.Normal*Grenade.Radius;
                // The downhill offset on a tilted bag can bury the grenade in an adjoining course.
                if (hit.Ground && hit.Normal.y>0 && hit.Normal.y<1 &&
                    (!Map.Size.Inside(center.Ground()) || !Map.ClearWalls(center,center)))
                    return hit.Point+Vector3.up*Grenade.Radius;
                return center;
            }
        }

        static int KeyDelay(Person p) => p.Key*17%91;

        internal bool SeenBlast(Vector3 point,int side,Structure building=null)
        {
            var at=point.Ground();
            float height=point.y-Map.SightBase(at,building)-(building?.Floor ?? 0);
            foreach (var team in Teams(side))
                if (!team.Isolated && !team.Safe)
                    foreach (var p in team.People)
                    {
                        if (!p.Mobile) continue;
                        // A guard can see the room behind their port. The floor and partitions still count.
                        if (building!=null && p.Inside && p.Building==building)
                        {
                            float eye=p.FloorHeight+team.Stats.Eye;
                            if (!p.Ducked && Map.ClearSight(p.Position,eye,at,height+building.Floor,building,building) &&
                                !ShotPath.Crosses(Map,building,p.Position.World(Map.SightBase(p.Position,building)+eye),point))
                                return true;
                        }
                        else if (new Look(p,Ticks,true).Sees(Map,at,height,building) &&
                            (building==null || !ShotPath.Crosses(Map,building,DirectPoint(p),point))) return true;
                    }
            return false;
        }

        internal bool DiveClear(in Person.DivePath path)
        {
            // A diver in the next sector can already have claimed a landing in this one.
            var (first,stop,width)=SectorRows(path.Start,(path.Front-path.Start).magnitude+Person.DiveReach+Person.DiveGap);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=sectors[cell];p!=null;p=p.NextInSector)
                if (path.BlockedBy(p)) return false;
            return true;
        }

        internal void Scatter(Grenade round,Structure building) =>
            Explode(BlastCharge.Grenade,round.Landing,building,warningUntil:round.Explosion);

        internal void Blast(Grenade round,Structure building)
        {
            var at=round.Landing.Ground();
            Damage(building,.02f,round.Landing);
            if (building==null) DamageFreight(at);
            Explode(BlastCharge.Grenade,round.Landing,building);
        }

        static bool OpenPosition(Structure room) => !room.CanAdapt && room.Overhead==0;

        float BlastBody(Person p,float floor)
        {
            if (!p.Team.Stats.Human) return floor+1.5f;
            if (!p.Inside && Map.CutWeight(p.Position)>Battlefield.TrenchBank) return floor+BodyHeight(Map,p,Ticks);
            if (p.Inside && p.Building.Model=="Outpost")
                return floor+TorsoHeight(true,p.Ducked ? Stance.Prone : p.Exposed ? Stance.Stand : p.Stance);
            return floor+(p.Stance==Stance.Prone ? .37f : p.AtPost && !p.Ducked ? 1.02f : .8f);
        }

        void Explode(BlastCharge charge,Vector3 impact,Structure building,Person struck=null,
            Vector3? muzzle=null,Person screen=null,int? warningUntil=null)
        {
            var at=impact.Ground();
            if (!warningUntil.HasValue)
            {
                CutPhone(impact,charge);
                BlastEquipment(charge,impact);
            }
            var origin=impact;
            if (building!=null && struck!=null && muzzle.HasValue)
                origin=Vector3.MoveTowards(impact,muzzle.Value,.1f);
            bool overhead=charge==BlastCharge.Mortar || charge==BlastCharge.Hellfire ||
                charge==BlastCharge.Howitzer || charge==BlastCharge.Rocket;
            if (overhead) origin.y+=.01f;
            // Backing up along a grazing shot can clear a timber return or the next bag.
            bool onCover=struck==null && (building!=null ? muzzle.HasValue :
                (overhead || muzzle.HasValue) && Map.WallTop(at)>=impact.y);
            Vector3 FragmentStart(Vector3 end) => onCover ? Vector3.MoveTowards(impact,end,.001f) : origin;
            var sourceRoom=building is { CanAdapt:true, Collapsed:false } &&
                (overhead || building.Contains(origin.Ground())) ? building : null;
            // A built gun position can share a sight cell with a burst just outside its face.
            if (sourceRoom==null)
                foreach (var work in Map.ShotCandidates(at,at))
                    if (work.Model is "Bunker" or "MGNest" && !work.Collapsed && work.Contains(at,.1f))
                    { sourceRoom=work; break; }
            // Any vehicle or wreck can screen a burst, regardless of the intended target.
            float radius=warningUntil.HasValue ? charge.FragmentRadius : charge.PressureRadius;
            var reach=Vector2.one*radius;
            var hulls=ShotHulls(at-reach,at+reach);
            screen??=struck;
            var burst=overhead ? origin : impact;
            var hullOrigin=burst;
            // A hull can slide over the impact. Only an embedded burst starts at the incoming face.
            if (muzzle is Vector3 from && screen?.HullPresent(Ticks)==true &&
                (screen==struck || ShotPath.Crosses(Map,screen,impact,impact,out _)) &&
                ShotPath.Crosses(Map,screen,from,impact,out float time))
                hullOrigin=Vector3.MoveTowards(Vector3.Lerp(from,impact,time),from,.01f);
            float reach2=radius*radius;
            var (first,stop,width)=SectorRows(at,radius);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=sectors[cell];p!=null;p=p.NextInSector)
            {
                if (p==struck || !p.Mobile || p.Team.Isolated) continue;
                var delta=p.Position-at;
                float d2=delta.sqrMagnitude;
                if (d2>reach2) continue;
                var room=p.Inside ? p.Building : null;
                float floor=room==null ? p.SightGround(Map,p.Position) : Map.SightBase(p.Position,room)+p.FloorHeight;
                bool human=p.Team.Stats.Human;
                float body=BlastBody(p,floor);
                float dy=impact.y-body;
                float distance2=d2+dy*dy;
                if (warningUntil.HasValue ? distance2>reach2 : distance2>=reach2) continue;
                // Landing and burst test the same physical openings against current cover and occupants.
                if (warningUntil is int until)
                {
                    if (!human || OpenToBlast(p,room,body)==BlastPath.Blocked) continue;
                    // Smoke hides the warning without stopping fragments or pressure.
                    if (Map.Smoke.Count>0 && !Map.ClearSmoke(p.AtPost ? DirectPoint(p) :
                        p.Position.World(floor+p.Team.Stats.Eye),impact)) continue;
                    if (room!=null) p.DuckForGrenade(Ticks,until);
                    else p.Dive(Map,at,Ticks,this);
                    continue;
                }
                float d=Mathf.Sqrt(distance2);
                var away=d2>.000001f ? delta.normalized : -p.Facing;
                if (!human)
                {
                    var end=p.Position.World(body);
                    if (!CrossesHull(end,p)) BlastVehicle(charge,FragmentStart(end),p,d,end,sourceRoom);
                    continue;
                }
                BlastPerson(charge,at,p,d,away,OpenToBlast(p,room,body));
            }

            // Resolve the blast against the surface that existed when the round landed.
            if (!warningUntil.HasValue)
            {
                DamageBridges(charge,impact);
                if (building==null && struck==null) Crater(impact,charge);
            }

            bool CrossesHull(Vector3 end,Person receiver=null)
            {
                foreach (var hull in hulls)
                    if (hull!=receiver && ShotPath.Crosses(Map,hull,hull==screen ? hullOrigin : burst,end,out _)) return true;
                return false;
            }

            BlastPath OpenToBlast(Person p,Structure room,float body)
            {
                var end=p.Position.World(body);
                if (room!=null)
                {
                    // A nest, ruin or trench ring has no enclosed room. Its surviving
                    // walls can screen a burst inside the footprint, even at the same post.
                    bool open=OpenPosition(room);
                    // Keep the real impact height. A surviving roof or floor can stop the burst.
                    if (!open && room==building && overhead && room.Contains(at))
                    {
                        if (!room.CanAdapt || CrossesHull(end) || ShotPath.Crosses(Map,room,origin,end))
                            return BlastPath.Blocked;
                        float deck=room.HasTerrace ? Structure.RoofLevel : Structure.Upstairs;
                        if (room.TwoStorey && p.Lift<deck && origin.y>=Map.Natural(room.Center)+room.Floor+deck)
                            return BlastPath.Blocked;
                        return BlastPath.SameBay;
                    }
                    bool raised=p.AtPost && !p.Ducked && p.Stance!=Stance.Prone && room.HasPort(p.Post);
                    // A guard in the hall can be exposed through a breached door without occupying a firing port.
                    bool inHall=room.CanAdapt && !p.AtPost;
                    // A smashed firing post can't be assigned again, but it can't shield the
                    // occupant either. Trace the remaining wall until they get clear.
                    if (room!=building && !inHall && room.Model!="Outpost" && (!open || warningUntil.HasValue) &&
                        (!raised || room.Model!="Bunker" && !room.WindowLost(p.Post) && !room.Faces(p.Post,at)))
                        return BlastPath.Blocked;
                    // A lookout can be exposed through a narrow slot even when the torso is below it.
                    if (raised && room.Model=="Bunker")
                    {
                        // The muzzle protrudes beyond the lip. Trace to the lookout just inside the recess.
                        var slit=room.ToLocal(room.Port(p.Post));
                        slit.y=ShotPath.BunkerBack*Blueprint.ModelScale(room.Model)+.01f;
                        end=room.ToWorld(slit).World(Map.Natural(room.Center)+p.FloorHeight+room.PortHeight(p.Post));
                    }
                    else if (raised && (room.CanAdapt || room.Model=="MGNest" && room.Faces(p.Post,at))) end=DirectPoint(p);
                }
                var start=FragmentStart(end);
                if (room!=null && ShotPath.Crosses(Map,room,start,end)) return BlastPath.Blocked;
                if (CrossesHull(end)) return BlastPath.Blocked;
                if (!(room!=null && room==building && room.FixedDeck) && !BlastLine(start,end,sourceRoom,room))
                    return BlastPath.Blocked;
                return FragmentCover(p,room,impact);
            }
        }

        internal enum BlastPath : byte { Blocked, Slit, Lip, Window, Rest, SameBay }

        // Only classify partial exposure after the trace has cleared the actual opening.
        internal BlastPath FragmentCover(Person p,Structure room,Vector3 impact)
        {
            var at=impact.Ground();
            if (room?.Model=="Bunker") return BlastPath.Slit;
            if (room?.Model=="MGNest")
            {
                // Project the clear ray down onto the horseshoe to distinguish its open rear.
                float low=Map.Natural(room.Center)+room.Floor+.37f;
                if (ShotPath.Crosses(Map,room,at.World(low),p.Position.World(low)))
                    return p.Ducked ? BlastPath.Lip : BlastPath.Rest;
            }
            else if (room?.CanAdapt==true)
            {
                if (room.Contains(at))
                    return BlastPath.SameBay;
                return room.Fortification>=Structure.Fortified ? BlastPath.Window : BlastPath.Rest;
            }
            else if (room==null || room.Model=="Outpost")
            {
                bool cover=Map.Sheltered(p.Position,out bool floor);
                if (floor)
                    return impact.y<Map.Natural(at) && TrenchWalk.OnFloor(Map,at,p.Position) ?
                        BlastPath.SameBay : BlastPath.Lip;
                if ((cover || p.Sheltered) && Person.Screens(Map,p.Position,at))
                    return p.Sheltered ? BlastPath.Lip : BlastPath.Rest;
            }
            return BlastPath.SameBay;
        }

        // Only exempt a footprint from the terrain trace after testing the actual walls.
        bool BlastLine(Vector3 origin,Vector3 end,Structure source,Structure room=null) =>
            (source==null || source==room || !ShotPath.Crosses(Map,source,origin,end)) &&
            Map.ClearViewAt(origin.Ground(),origin.y,end.Ground(),end.y,from:source,into:room);

        void BlastPerson(BlastCharge charge,Vector2 at,Person p,float distance,Vector2 away,
            BlastPath path=BlastPath.SameBay,bool direct=false,bool head=false)
        {
            float d=Mathf.Max(1.2f,distance);
            float impulse=Mathf.Max(0,1-distance/charge.Core);
            bool inside=p.Inside;
            float fraction=distance/charge.PressureRadius;
            bool light=charge==BlastCharge.Autocannon;
            float pressure=light ? .47f*(1-fraction*fraction) : (1.5f+.5f*impulse)*(1-fraction);
            bool clear=path!=BlastPath.Blocked;
            p.Suppress(at,clear ? pressure : pressure*.2f,Ticks);
            if (!light && distance<25) p.Team.Spacing=Mathf.Min(1,p.Team.Spacing+.25f);
            if (!clear || distance>charge.FragmentRadius) return;

            // Sample posture before the pressure front knocks the person flat.
            float posture=p.Ducked || p.Stance==Stance.Prone || p.DiveUntil>Ticks ? .26f :
                inside ? .5f : p.Stance==Stance.Crouch ? .66f : 1;
            float exposure=path switch
            {
                BlastPath.Slit => .012f,
                BlastPath.Lip => .024f,
                BlastPath.Window => .04f,
                BlastPath.Rest => .06f,
                _ => posture
            };
            // An occupied opening fills more of the blast as the burst approaches its mouth.
            if (path is BlastPath.Rest or BlastPath.Window && p.AtPost && p.Building.CanAdapt && p.Building.HasPort(p.Post))
            {
                float width=2*p.Building.PortHalfWidth(p.Post);
                float gap=DistanceSquared(at,p.Building.Port(p.Post));
                exposure=Mathf.Lerp(exposure,posture,width*width/Mathf.Max(.01f,gap));
            }
            // Pressure still knocks exposed bodies down. Only an unscreened burst adds shock to wounds.
            float strength=charge.Fragments+(path==BlastPath.SameBay ? charge.Shock*impulse : 0);
            float chance=1-Mathf.Exp(-exposure*strength/(d*d));
            float roll=direct ? 0 : Roll();
            if (direct || roll<chance)
            {
                bool severe=direct || roll<chance*(impulse>0 ? charge.Severity : .25f);
                if (!inside) freshCasualties.Add(p);
                p.ResolveInjury(Map,severe,Roll(),Ticks,away,head,blast:true);
            }
            // An indoor loss may already have been moved to the door.
            if (impulse>0 && (!inside || p.Mobile))
                p.KnockDown(Map,away,impulse*charge.Scale*.62f*Mathf.Sqrt(posture),Ticks,this);
        }

        void BlastVehicle(BlastCharge charge,Vector3 origin,Person p,float distance,Vector3 end,Structure source)
        {
            bool openRoof=p.Team.Role==Role.Badger && (p.Team.LaidAt>=0 || Ticks<p.Team.PackUntil);
            bool armored=Profile.Armored(p.Team.Role) && !openRoof;
            if (charge==BlastCharge.Autocannon && armored) return;
            // A low burst hits the MRAP's raised floor. Direct penetrations and blasts up at the cab bypass it.
            if (p.Team.Role==Role.AFV && origin.y<p.PhysicalBed(Map).Height+p.Team.Vehicle.Plates.Hull.min.y)
            {
                var offset=origin.Ground()-p.Position;
                var hull=p.Team.Vehicle.Plates.Hull;
                if (hull.Contains(new Vector3(Vector2.Dot(offset,p.Facing),hull.center.y,
                    Vector2.Dot(offset,Vector2.Perpendicular(p.Facing)))))
                {
                    if (charge==BlastCharge.Grenade) return;
                    distance*=1.5f;
                }
            }
            float range=charge==BlastCharge.Grenade || charge==BlastCharge.Autocannon ? charge.FragmentRadius :
                armored ? 2.5f : 8;
            if (distance>=range || !BlastLine(origin,end,source)) return;
            if (charge==BlastCharge.Grenade)
            {
                if (armored || Roll()<(distance<2 ? .96f : .68f)) p.Wound(false,Ticks);
                return;
            }
            float d=Mathf.Max(1.2f,distance);
            if (Roll()<(armored ? .18f : .7f)*(1-d/range)) p.Wound(false,Ticks);
        }
    }
}
