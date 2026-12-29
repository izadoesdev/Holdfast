using UnityEngine;

namespace Siltline
{
    // Names match the joints on the vehicle rigs. Main is the existing turret and cradle.
    internal enum VehicleMount : byte { Main, Coax, Roof, Loader, BowL, BowR, Aux, MissileL, MissileR, SmokeL, SmokeR, Tube, Twin }

    internal readonly struct MountSpec
    {
        internal readonly VehicleMount Id, Exit;
        internal readonly VehicleGun Gun;
        internal readonly Weapon Weapon;
        internal readonly int Seat;
        internal readonly bool Exposed, OnHull;
        internal readonly float HalfArc, MinSlope, MaxSlope;
        internal bool CanElevate(float slope) => slope>=MinSlope && slope<=MaxSlope;
        internal bool Shared => Id is VehicleMount.Coax or VehicleMount.Aux or VehicleMount.MissileL or VehicleMount.MissileR or VehicleMount.Tube;
        internal bool CoversAir => Id is VehicleMount.Roof or VehicleMount.Loader;
        // Any machine gun can fire at an aircraft it can be raised to. CanElevate says how far that is.
        internal bool CanEngage(bool armored,bool airborne=false) => (!airborne || Weapon is not (Weapon.Cannon or Weapon.Launcher)) && Weapon switch
        {
            Weapon.MountedGun or Weapon.Cannon => !armored,
            Weapon.Launcher => armored,
            Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun or Weapon.Autocannon => true
        };
        internal int RoundCost => Weapon switch
        {
            Weapon.Launcher => Person.MissileCost,
            Weapon.Cannon => Profile.Roster[(int)Role.Tank].RoundCost,
            Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun or Weapon.Autocannon or Weapon.MountedGun => 1
        };

        MountSpec(VehicleMount id,Weapon weapon,VehicleGun gun,int seat=1,bool exposed=false,
            float arc=180,float low=-10,float high=45,bool onHull=false,VehicleMount? exit=null)
        {
            Id=id; Exit=exit ?? id; Weapon=weapon; Gun=gun; Seat=seat; Exposed=exposed;
            OnHull=onHull || id is VehicleMount.BowL or VehicleMount.BowR;
            HalfArc=arc;
            MinSlope=BattleMath.Tan(low*Mathf.Deg2Rad);
            MaxSlope=BattleMath.Tan(high*Mathf.Deg2Rad);
        }

        // Ready rounds and traverse are game settings for the weapon class.
        // Fixed guns take their bearing from the main cradle. Bow stations require passengers.
        internal static MountSpec[] Fit(string model)
        {
            var heavy=new VehicleGun(52,5,elevation:36,recoil:.026f,recovery:.11f,
                machine:FireClass.Heavy,capacity:160,range:VehicleLibrary.MountedRange,rpm:VehicleLibrary.HeavyRpm(model));
            var coax=new MountSpec(VehicleMount.Coax,Weapon.MountedGun,light);
            var remote=new MountSpec(VehicleMount.Roof,Weapon.MountedGun,heavy,2,high:60);
            var left=new MountSpec(VehicleMount.MissileL,Weapon.Launcher,rail,high:20);
            var right=new MountSpec(VehicleMount.MissileR,Weapon.Launcher,rail,high:20);
            return model switch
            {
                "Apache" or "Z10"=>WingStores(4,38),
                "Ka52"=>WingStores(6,40),
                "Gazelle"=>WingStores(2,0),
                "Tank"=>new[]{coax,remote,new MountSpec(VehicleMount.Loader,Weapon.MountedGun,light,3,true,110)},
                "RivalTank"=>new[]{coax,remote,new MountSpec(VehicleMount.Tube,Weapon.Launcher,tube,exit:VehicleMount.Main)},
                "ChinaTank"=>new[]{coax,new MountSpec(VehicleMount.Roof,Weapon.MountedGun,heavy,2,true)},
                "FreeTank"=>new[]{coax,new MountSpec(VehicleMount.Loader,Weapon.MountedGun,heavy,3,true)},
                "IFV" or "ChinaIFV"=>new[]{coax,left,right},
                "RivalIFV"=>new[]{coax,new MountSpec(VehicleMount.Aux,Weapon.Cannon,lowPressure),
                    new MountSpec(VehicleMount.BowL,Weapon.MountedGun,light,-1,arc:25,high:15),
                    new MountSpec(VehicleMount.BowR,Weapon.MountedGun,light,-1,arc:25,high:15),
                    new MountSpec(VehicleMount.Tube,Weapon.Launcher,tube,exit:VehicleMount.Aux)},
                "Badger" or "ChinaBadger"=>new[]{new MountSpec(VehicleMount.Roof,Weapon.MountedGun,heavy,2,true,onHull:model=="Badger")},
                "FreeIFV"=>new[]{new MountSpec(VehicleMount.Roof,Weapon.MountedGun,light,2,arc:100,onHull:true)},
                _=>System.Array.Empty<MountSpec>()
            };
        }

        static MountSpec[] WingStores(int missilesPerSide,int rockets)
        {
            var rack=new VehicleGun(0,rail.SettleTicks,burst:1,reload:rail.ReloadTicks,capacity:missilesPerSide,range:rail.Range);
            var left=new MountSpec(VehicleMount.MissileL,Weapon.Launcher,rack,arc:10,low:-30,onHull:true);
            var right=new MountSpec(VehicleMount.MissileR,Weapon.Launcher,rack,arc:10,low:-30,onHull:true);
            if (rockets==0) return new[]{left,right};
            // Nothing to load. The next pair waits for the impact of the last, as a gun does.
            var pods=new VehicleGun(0,10,burst:4,interval:0,capacity:rockets,range:VehicleLibrary.AutocannonRange);
            return new[]{left,right,new MountSpec(VehicleMount.Aux,Weapon.Cannon,pods,arc:2,low:-30,onHull:true)};
        }

        static readonly VehicleGun light=new(66,4,elevation:40,recoil:.012f,recovery:.08f,
            machine:FireClass.Medium,rpm:750,capacity:240,range:1200/VehicleLibrary.RangeScale);
        static readonly VehicleGun rail=new(0,45,burst:1,reload:293,capacity:1,range:VehicleLibrary.ArmorRange);
        static readonly VehicleGun tube=new(0,45,burst:1,reload:160,capacity:1,range:VehicleLibrary.ArmorRange);
        static readonly VehicleGun lowPressure=new(0,10,burst:1,reload:120,capacity:12,range:VehicleLibrary.AutocannonRange);
    }

    // Only the interpolated axes and shot clock cross into the display, never a target handle.
    internal struct MountPose
    {
        internal VehicleMount Id;
        internal Vector2 Facing;
        internal float Slope;
        internal int FiredAt,Stores;
    }

    [LanState]
    internal struct MountState
    {
        [LanLocal("Where it pointed the tick before, for the picture")] internal Vector2 Previous;
        internal Vector2 Facing;
        internal float Slope;
        internal GunDrive Turn;
        internal float Lift; // degrees a second
        internal int FiredAt,Ammo,Ready,AimTicks,Burst,BarrelLoad;

        internal readonly bool Supplied(in MountSpec gun,int spares) => Ammo>0 || gun.Weapon==Weapon.Launcher && spares>0;

        // Secondary mounts have one continuous feed. Service at the end of the pull.
        internal void Service(FireClock clock)
        {
            BarrelLoad+=clock.Wear;
            if (Burst!=0 || BarrelLoad<FireClock.Barrel) return;
            BarrelLoad-=FireClock.Barrel;
            Ready=Mathf.Max(Ready,FiredAt+FireClock.ServiceTicks);
        }
        // As Person.RakeWindow, for this gun.
        internal int Window;
        internal Person Target;
    }

    internal sealed partial class Person
    {
        internal MountState[] Stations;
        internal int MissileStopUntil, MissileStopAt, SpareMissiles, LoadingMissile;
        // The target and the order he last stopped for.
        internal (int target,int order) MissileStop;
        // One loader works on the empty launcher. Movement pauses the work, never creates a round.
        internal void LoadMissiles(int tick)
        {
            if (SpareMissiles==0 || Stations==null || !Mobile || CrewLost || Crew.Occupant(1)<0 ||
                Velocity.sqrMagnitude>.04f || TravelPending) return;
            var spec=Team.Vehicle;
            for (int i=0;i<Stations.Length;i++)
                if (spec.Secondary[i].Weapon==Weapon.Launcher && Stations[i].Ammo!=0) return;
            if (++LoadingMissile<spec.MissileLoadTicks) return;
            LoadingMissile=0;
            for (int i=0;i<Stations.Length && SpareMissiles>0;i++)
                if (spec.Secondary[i].Weapon==Weapon.Launcher)
                {
                    Stations[i].Ammo=1;
                    --SpareMissiles;
                }
            Team.NextReport=Mathf.Min(Team.NextReport,tick+1);
        }
        MountPose[] displayed;

        // Attack aircraft share a role, but the sight on a missile-only fit has no magazine.
        internal bool OutOfFlightAmmo => Stations!=null && Ammo==0 && !System.Array.Exists(Stations,s=>s.Ammo>0);

        float MountedRange => StationRange();

        // Without a main round, only a loaded station can claim a target for the sight.
        internal float StationRange(bool? armored=null,bool airborne=false)
        {
            var spec=Team.Vehicle;
            bool secondaryOnly=armored.HasValue ? Ammo==0 || WeaponHeld(VehicleMount.Main) : Ammo==0 && Stations!=null;
            float range=secondaryOnly ? 0 : spec.Gun?.Range ?? 0;
            if (Stations==null || !secondaryOnly && range>=spec.ArmedRange) return range;
            for (int i=0;i<Stations.Length;i++)
            {
                ref readonly var gun=ref spec.Secondary[i];
                if (gun.Seat<0 || Crew.Occupant(gun.Seat)<0) continue;
                bool usable=secondaryOnly ? Stations[i].Ammo>0 && !WeaponHeld(gun.Id) &&
                    (!armored.HasValue || gun.CanEngage(armored.Value,airborne)) :
                    gun.Weapon==Weapon.Launcher && Stations[i].Supplied(gun,SpareMissiles);
                if (usable) range=Mathf.Max(range,gun.Gun.Range);
            }
            return range;
        }

        internal void FitStations()
        {
            FitOpenSeats();
            var fit=Team.Vehicle?.Secondary;
            if (fit==null || fit.Length==0) return;
            SpareMissiles=Team.Vehicle.SpareMissiles;
            Stations=new MountState[fit.Length];
            displayed=new MountPose[fit.Length];
            for (int i=0;i<fit.Length;i++)
                Stations[i]=new MountState { Ammo=fit[i].Gun.Capacity, FiredAt=-1 };
        }

        internal void TakeStations(Person source)
        {
            UnsafeUntil=source.UnsafeUntil;
            ShelterCrewUntil=source.ShelterCrewUntil;
            CrewPositions=PreviousCrewPositions=source.CrewPositions;
            SpareMissiles=source.SpareMissiles;
            LoadingMissile=source.LoadingMissile;
            source.SpareMissiles=source.LoadingMissile=0;
            Stations=source.Stations;
            displayed=source.displayed;
            source.Stations=null;
            source.displayed=null;
            if (Stations==null) return;
            for (int i=0;i<Stations.Length;i++)
            {
                Stations[i].Target=null;
                Stations[i].AimTicks=Stations[i].Burst=0;
            }
        }

        internal MountPose[] DisplayMounts(float fraction,Vector2 turret,float slope)
        {
            if (Stations==null) return null;
            for (int i=0;i<Stations.Length;i++)
            {
                ref readonly var gun=ref Team.Vehicle.Secondary[i];
                ref readonly var state=ref Stations[i];
                var axis=gun.OnHull ? Facing : turret;
                displayed[i]=new MountPose {
                    Id=gun.Id, FiredAt=state.FiredAt, Stores=state.Ammo,
                    Facing=gun.Shared || state.Facing==default ? axis :
                        Vector2.Lerp(state.Previous,state.Facing,fraction).normalized,
                    Slope=gun.Shared && !gun.OnHull ? slope : state.Slope
                };
            }
            return displayed;
        }

        internal Vector2 TurretAxis => Team.Vehicle.Artillery && Team.LaidAt>=0 && Team.Lay!=default
            ? (Team.Vehicle.FacesAft ? -Team.Lay : Team.Lay) : TurretFacing==default ? Facing : TurretFacing;

        internal void LayStation(ref MountState state,in MountSpec gun,Vector2 direction,float slope)
        {
            var axis=gun.OnHull ? Facing : TurretAxis;
            if (state.Facing==default) state.Facing=axis;
            state.Previous=state.Facing;
            state.Turn.Turn(ref state.Facing,direction,gun.Gun.Traverse,gun.Gun.Traverse/gun.Gun.SpinUp);
            if (gun.HalfArc<180)
            {
                float angle=BattleMath.SignedAngle(axis,state.Facing);
                if (Mathf.Abs(angle)>gun.HalfArc) state.Facing=Rotate(axis,Mathf.Sign(angle)*gun.HalfArc);
            }
            float elevation=BattleMath.Atan(state.Slope)*Mathf.Rad2Deg;
            float target=BattleMath.Atan(Mathf.Clamp(slope,gun.MinSlope,gun.MaxSlope))*Mathf.Rad2Deg;
            state.Lift=Laws.Slew(state.Lift,target-elevation,0,gun.Gun.Elevation,gun.Gun.Elevation/gun.Gun.SpinUp,Skirmish.Step);
            state.Slope=BattleMath.Tan((elevation+state.Lift*Skirmish.Step)*Mathf.Deg2Rad);
        }
    }

    public sealed partial class Skirmish
    {
        const float StationAlignment=.9994f;

        Vector3 StationCradle(Person hull,int index,Vector2 bearing)
        {
            var spec=hull.Team.Vehicle;
            var plates=spec.Plates;
            var rig=plates.Stations[index];
            bool fixedBase=spec.Secondary[index].OnHull;
            var axis=fixedBase ? hull.Facing : hull.TurretAxis;
            static Vector2 Offset(Vector2 forward,Vector3 position) =>
                forward*position.x+Vector2.Perpendicular(forward)*position.z;
            var offset=Offset(axis,rig.Base)+Offset(bearing,rig.Cradle);
            if (!fixedBase) offset+=Offset(hull.Facing,plates.Pivot.World(0));
            var bed=hull.PhysicalBed(Map);
            return (hull.Position+offset).World(bed.Height+Vector2.Dot(bed.Slope,offset)+rig.Base.y+rig.Cradle.y);
        }

        internal Vector3 StationMuzzle(Person hull,int index)
        {
            ref readonly var state=ref hull.Stations[index];
            var tip=hull.Team.Vehicle.Plates.Stations[index].Tip;
            var axis=state.Facing;
            var bore=axis.World(state.Slope).normalized;
            var side=Vector2.Perpendicular(axis).World(0);
            return StationCradle(hull,index,axis)+bore*tip.x+Vector3.Cross(side,bore)*tip.y+side*tip.z;
        }

        // A crew gives up neither a run nor a way out for one shot, nor an appointment.
        static bool StopsForMissile(Section team) => !team.Leader.AtGunControls && team.PausedFor is OrderPause.None or OrderPause.Guiding && team.RunOrder!=team.LastOrder &&
            team.Accepted.Purpose is not (MovePurpose.Withdraw or MovePurpose.Board or MovePurpose.Unload);

        // The driver keeps the route and stops while the gunner takes one shot.
        bool BrakeForMissile(Person hull)
        {
            var team=hull.Team;
            if (!hull.Walking || !StopsForMissile(team) || team.HoldFire || team.InboundOrder ||
                team.Supply!=null || team.Work!=null || hull.Target==null || !hull.Target.Mobile ||
                hull.Target.LethalHitPending || hull.Crew.Occupant(1)<0 || !hull.WeaponAvailable) return false;
            for (int i=0;i<hull.Stations.Length;i++)
            {
                ref readonly var gun=ref team.Vehicle.Secondary[i];
                if (gun.Weapon!=Weapon.Launcher || gun.Exit==VehicleMount.Main && Ticks<hull.NextRound) continue;
                ref readonly var state=ref hull.Stations[i];
                if (state.Target!=hull.Target || Ticks<state.Ready || state.Ammo==0) continue;
                const float brake=VehicleLibrary.ServiceBrake;
                if (Ticks>=hull.MissileStopUntil)
                {
                    // He stood still for this one before and never got the shot.
                    if (hull.MissileStop==(hull.Target.Key,team.LastOrder) && state.FiredAt<hull.MissileStopAt) return false;
                    if (hull.MissileStopUntil!=0 && Ticks-hull.MissileStopUntil<gun.Gun.SettleTicks) return false;
                    int stop=Mathf.CeilToInt(hull.Velocity.magnitude/(brake*Step));
                    hull.MissileStop=(hull.Target.Key,team.LastOrder);
                    hull.MissileStopAt=Ticks;
                    hull.MissileStopUntil=Ticks+stop+2*gun.Gun.SettleTicks;
                }
                float speed=Mathf.Max(0,hull.Velocity.magnitude-brake*Step);
                hull.Headway=Mathf.Min(hull.Headway,speed/team.Speed);
                return true;
            }
            return false;
        }

        // Bow guns draw from the same passengers, one per available station in mount order.
        bool ManStation(Person hull,in MountSpec gun,ref int riders)
        {
            if (gun.Seat>=0)
                return hull.Crew.Occupant(gun.Seat)>=0 && (gun.Id!=VehicleMount.Loader || Ticks>=hull.NextRound);
            if (!transporting) return false;
            if (riders<0)
            {
                riders=0;
                foreach (var squad in Teams(hull.Team.Side))
                    if (squad.Riding==hull.Team)
                        foreach (var p in squad.People)
                            if (p.Aboard && p.Health is Condition.Fit or Condition.Exhausted) ++riders;
            }
            if (riders==0) return false;
            --riders;
            return true;
        }

        void AimStations(Person hull)
        {
            var team=hull.Team;
            var stations=hull.Stations;
            if (stations==null || !hull.Mobile || hull.CrewLost || team.Isolated || team.Safe || team.Wiped) return;
            var look=new Look(hull,Ticks);
            bool engage=hull.WeaponAvailable && !team.HoldFire;
            var turret=hull.TurretAxis;
            bool clear=ClearsDeck(hull);
            bool closeCover=false;
            int riders=-1;
            for (int i=0;i<stations.Length;i++)
            {
                ref var state=ref stations[i];
                ref readonly var gun=ref team.Vehicle.Secondary[i];
                var axis=gun.OnHull ? hull.Facing : turret;
                bool available=engage && !hull.WeaponHeld(gun.Id) && (!gun.Shared || clear) &&
                    state.Supplied(gun,hull.SpareMissiles) && ManStation(hull,gun,ref riders);
                var target=available ? state.Target : null;
                // The coax can cover infantry in the bore line while the cannon tracks armour.
                bool follow=hull.AtGunControls || gun.Shared && (gun.Id!=VehicleMount.Coax || hull.Target==null ||
                    gun.CanEngage(hull.Target.Team.Armored));
                // A shared sight cannot give a mount a target before the gunner finds it.
                if (follow) target=available && Ticks>=hull.AcquiredAt ? hull.Target : null;
                else if (!clear && available && hull.Target is { } close && InSector(hull,close,gun,axis))
                    target=close;
                else if (available && (Ticks+hull.ScanTurn+i*3)%Person.ContactInterval==0)
                    target=StationTarget(look,i,axis);
                if (target!=null && (!InSector(hull,target,gun,axis) || !look.Sees(Map,target,false) ||
                    hull.Strays(target,(target.Aperture-hull.Aperture).sqrMagnitude,Ticks,false))) target=null;
                if (target!=state.Target) state.AimTicks=state.Burst=0;
                state.Target=target;
                // With nobody to aim at, a machine gun rakes the place the crew was told to keep under fire.
                Vector3? mark=null;
                if (!hull.AtGunControls && target==null && available && team.FireMark is { } order && CanRake(hull,i))
                {
                    if (gun.Shared) mark=hull.Raking;
                    else if (CrewAim(look,order,StationCradle(hull,i,state.Facing==default ? axis : state.Facing),
                        gun.Gun.Range,i+1,ref state.Window,out var spot)) mark=spot;
                }
                Section drone=null;
                if (!hull.AtGunControls && (dives.Count>0 || scoutGuns.Count>0) && available && target==null && !mark.HasValue &&
                    gun.CoversAir && gun.CanEngage(false,true) &&
                    (drone=IncomingDrone(hull,out var air,station:true))!=null) mark=air;
                var bearing=axis;
                float slope=0;
                if (target!=null || mark.HasValue)
                {
                    var from=StationCradle(hull,i,gun.Shared || state.Facing==default ? axis : state.Facing);
                    var delta=(mark ?? DirectPoint(target))-from;
                    bearing=delta.Ground().normalized;
                    slope=delta.y/Mathf.Max(.1f,delta.Ground().magnitude);
                }
                if (gun.Shared)
                {
                    state.Previous=hull.PreviousTurret;
                    state.Facing=axis;
                    state.Slope=gun.OnHull ? slope : hull.GunSlope;
                }
                else hull.LayStation(ref state,gun,bearing,slope);
                if (!clear && target!=null && target==hull.Target && gun.CanElevate(slope))
                    closeCover=true;
                if (target==null && !mark.HasValue || gun.Weapon==Weapon.Launcher && hull.Flight==null && hull.Velocity.sqrMagnitude>.04f ||
                    Vector2.Dot(bearing,state.Facing)<StationAlignment || Mathf.Abs(state.Slope-slope)>.045f ||
                    !gun.CanElevate(slope))
                    state.AimTicks=0;
                else
                {
                    if (state.AimTicks<gun.Gun.SettleTicks) ++state.AimTicks;
                    // To keep heads down it needn't have come to rest.
                    bool raking=mark.HasValue && drone==null;
                    if (state.Ammo==0 || !raking && state.AimTicks<gun.Gun.SettleTicks || Ticks<state.Ready) continue;
                    if (!hull.Triggered(target)) continue;
                    if (gun.Exposed && !hull.AtGun()) continue;
                    if (drone!=null)
                    {
                        if (!DroneInSights(drone)) continue;
                        var muzzle=StationMuzzle(hull,i);
                        var path=ShotPath.Remaining(Map,muzzle,mark.Value,false,0,0,this,hull);
                        if (!path.Passed) continue;
                        --state.Ammo;
                        state.FiredAt=Ticks;
                        state.Ready=Ticks+gun.Gun.Wait(0,false,FireClock.For(gun.Gun.Machine).Period(1),out byte offset);
                        state.Service(FireClock.For(gun.Gun.Machine));
                        var shot=PublishShot(hull,muzzle,mark.Value,path,Weapon.MountedGun,Strike.Pass,false,null,gun.Exit,offset,airDefence:true);
                        DroneShot(drone,hull,shot,mount:gun);
                    }
                    else if (mark is { } end) RakeFromStation(look,i,end,team.FireMark.Value);
                    else if (!target.LethalHitPending) FireStation(look,i,target);
                }
            }
            if (!clear && !closeCover) MakeRoomForGun(hull);
            // Sustained fire keeps a replacement below the rim. Give the crew a chance to change seats.
            if (engage && team.Vehicle.OpenGun && hull.Crew.Occupant(1)<0 && Ticks<hull.ShelterCrewUntil &&
                Ticks-hull.DamageTick>=Person.QuietTicks && (Ticks+hull.ScanTurn)%PlaceTurn==0 &&
                hull.Target is { Ducked:false } threat && !System.Array.Exists(stations,s=>s.Target!=null))
                StepForShot(hull,threat);
        }

        void FireStation(in Look look,int index,Person target)
        {
            var hull=look.Observer;
            ref var state=ref hull.Stations[index];
            ref readonly var gun=ref hull.Team.Vehicle.Secondary[index];
            bool missile=gun.Weapon==Weapon.Launcher;
            if (gun.Id==VehicleMount.Tube && gun.Exit==VehicleMount.Main && Ticks<hull.NextRound) return;
            if ((missile || gun.Id==VehicleMount.Aux) && hull.FireUntil==Ticks+Person.FireGestureTicks) return;
            var cradle=StationCradle(hull,index,state.Facing);
            var muzzle=StationMuzzle(hull,index);
            var end=DirectPoint(target);
            if (cradle!=muzzle && (FriendlyInLane(look,cradle,muzzle) || ShotPath.First(Map,cradle,muzzle).Blocked) ||
                FriendlyAtTarget(look,muzzle,end,target,missile,station:index) || !missile && WallBefore(muzzle,end,target)) return;
            if (state.Burst==0 && KeepsShell(look,muzzle,target,index) is >0 and int steps)
            {
                state.Ready=Ticks+steps;
                return;
            }
            Shoot(hull,target,Vector2.Distance(hull.Aperture,target.Aperture),false,index);
        }

        void CycleStation(Person hull,int index,float distance,out byte offset)
        {
            ref var state=ref hull.Stations[index];
            ref readonly var gun=ref hull.Team.Vehicle.Secondary[index];
            var weapon=gun.Gun;
            --state.Ammo;
            if (state.Burst==0) state.Burst=weapon.Burst;
            int round=weapon.Burst-state.Burst;
            state.Burst=state.Ammo==0 ? 0 : state.Burst-1;
            state.FiredAt=Ticks;
            int pause=state.Burst>0 ? 0 : gun.Exit==VehicleMount.Main ?
                weapon.ReloadTicks : hull.Crew.Reload(weapon.ReloadTicks==0 ? weapon.CannonPeriod(distance) : weapon.ReloadTicks);
            state.Ready=Ticks+weapon.Wait(round,state.Burst>0,pause,out offset);
            if (gun.Weapon==Weapon.MountedGun) state.Service(FireClock.For(weapon.Machine));
            if (gun.Exit==VehicleMount.Main)
            {
                hull.NextRound=state.Ready;
                hull.FireUntil=Ticks+Person.FireGestureTicks;
            }
            if (gun.Exit==VehicleMount.Aux)
                for (int i=0;i<hull.Stations.Length;i++)
                    if (hull.Team.Vehicle.Secondary[i].Exit==VehicleMount.Aux)
                    {
                        hull.Stations[i].Ready=state.Ready;
                        if (hull.Team.Vehicle.Secondary[i].Id==VehicleMount.Aux) hull.Stations[i].FiredAt=Ticks;
                    }
            if (gun.Weapon==Weapon.Launcher)
            {
                hull.MissileStopUntil=Ticks;
                // Both rails use the same sight. The gunner must reacquire before firing again.
                for (int i=0;i<hull.Stations.Length;i++)
                    if (hull.Team.Vehicle.Secondary[i].Weapon==Weapon.Launcher) hull.Stations[i].AimTicks=0;
            }
        }

        static bool InSector(Person hull,Person target,in MountSpec gun,Vector2 axis)
        {
            // Tracking may remember an occupied window while the gunner ducks behind the sill.
            if (target.Team.Stats==Profile.Crewman && hull.Team.ForcedTarget?.Key!=target.Key) return false;
            if (target.Ducked || !gun.CanEngage(target.Team.Armored,target.Airborne) ||
                !target.Mobile || target.Team.Isolated || target.Team.Safe || target.Team.Party>=0 ||
                !target.Team.Hostile(hull.Team) || !target.OffersTarget(hull.Aperture)) return false;
            var delta=target.Aperture-hull.Position;
            // The T-90M keeps sabot in the breech at ordinary fighting distances.
            if (gun.Exit==VehicleMount.Main && hull.Ammo>hull.BlastAmmo &&
                delta.sqrMagnitude<=VehicleLibrary.AutocannonRange*VehicleLibrary.AutocannonRange) return false;
            return InSector(gun,axis,delta);
        }

        static bool InSector(in MountSpec gun,Vector2 axis,Vector2 delta) =>
            delta.sqrMagnitude<=gun.Gun.Range*gun.Gun.Range &&
            (gun.Id!=VehicleMount.Coax || Vector2.Dot(axis,delta.normalized)>=StationAlignment) &&
            (gun.HalfArc>=180 || Mathf.Abs(BattleMath.SignedAngle(axis,delta))<=gun.HalfArc);

        static bool MachineGunReaches(Person hull,Person target)
        {
            for (int i=0;i<hull.Stations?.Length;i++)
            {
                ref readonly var gun=ref hull.Team.Vehicle.Secondary[i];
                if (gun.Weapon==Weapon.MountedGun && gun.Seat>=0 && hull.Stations[i].Ammo>0 && !hull.WeaponHeld(gun.Id) &&
                    hull.Crew.Occupant(gun.Seat)>=0 && InSector(hull,target,gun,gun.OnHull ? hull.Facing : hull.TurretAxis)) return true;
            }
            return false;
        }

        Person StationTarget(in Look look,int index,Vector2 axis)
        {
            var hull=look.Observer;
            ref readonly var gun=ref hull.Team.Vehicle.Secondary[index];
            ref readonly var state=ref hull.Stations[index];
            float best=float.MaxValue;
            Person choice=null;
            foreach (var p in PeopleNear(look.Eye,gun.Gun.Range,Opponents(hull.Team.Side)))
            {
                if (!InSector(hull,p,gun,axis)) continue;
                float score=DistanceSquared(p.Aperture,look.Eye);
                if (hull.Team.ForcedTarget?.Key==p.Key) score=float.MinValue;
                else if (!p.Launcher && !p.Threatens(hull,Ticks)) score+=gun.Gun.Range*gun.Gun.Range;
                if (score>=best || !look.Sees(Map,p,false) ||
                    p!=state.Target && p!=hull.Target && !hull.Finds(p,state.Facing==default ? axis : state.Facing,Ticks,Person.ContactInterval) ||
                    gun.Weapon!=Weapon.Launcher &&
                    WallBefore(StationCradle(hull,index,(p.Aperture-look.Eye).normalized),DirectPoint(p),p)) continue;
                best=score;
                choice=p;
            }
            return choice;
        }
    }
}
