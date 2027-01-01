using UnityEngine;

namespace Siltline
{
    internal enum HullPart : byte { None, Cab, LeftTrack, RightTrack, Turret, FirstWheel }

    // One bit per paid crew member. Passengers keep their own section and wounds.
    internal struct VehicleCrew
    {
        internal int SmokeSpent, NextSmoke, InterceptorsSpent, NextIntercept;
        internal const int TrophyLoad=2, InterceptorCost=12;
        // One dispenser of 30 cartridges, thrown six at a time.
        internal int FlaresSpent;
        internal const int FlareBurst=6, FlareLoad=30/FlareBurst, FlareCost=6;
        internal const float TrophyRange=10/VehicleLibrary.RangeScale;
        internal byte Wounds { get; private set; }
        byte gunSeat, relief;
        int passage; // Ticks to the gun when positive, back to the wheel when negative.
        internal int CabHits;
        // The order they had when the hull caught fire, plus one. Zero while it doesn't burn, negative once they pull up to get out.
        internal int FireOrder;
        internal HullPart Drive;
        internal static bool Track(HullPart part) => part is HullPart.LeftTrack or HullPart.RightTrack;
        internal bool TrackBroken => Track(Drive);
        // The wheel index follows the model's hub order and travels in the existing drive report.
        internal static int WheelIndex(HullPart part) => (int)part-(int)HullPart.FirstWheel;
        internal bool GearBroken => TrackBroken || WheelIndex(Drive)>=0;
        internal bool Disabled
        {
            get => Drive!=HullPart.None;
            set => Drive=value ? HullPart.Cab : HullPart.None;
        }
        internal bool Hurt(int seat) => (Wounds & (1<<seat))!=0;
        internal int Repairs(int damage) => Mathf.Max(damage,GearBroken ? Wounded+1 :
            Mathf.Max(Wounded,CabHits>0 || Disabled ? 1 : 0));
        internal bool DriverHurt => Hurt(0);
        internal bool DriverAway => gunSeat!=0 && relief==0;
        internal bool GunnerHurt => Hurt(1);
        internal int Wounded
        {
            get
            {
                int count=0;
                for (int left=Wounds;left!=0;left&=left-1) ++count;
                return count;
            }
        }

        internal static string Station(Role role,int seat) => Profile.Roster[(int)role] switch
        {
            var unit when seat==0=>unit.Helicopter ? "Pilot" : "Driver",
            { Lift:true }=>seat==1 ? "Copilot" : "Crew chief",
            { Medical:true, Human:false }=>"Medic",
            { Family:Role.SPG9 }=>seat==1 ? "Gunner" : "Loader",
            { DirectArmor:false } when !Profile.Battery(role)=>"Assistant",
            _=>seat switch { 1=>"Gunner", 2=>"Chief", _=>"Loader" }
        };

        internal string Report(Profile stats,System.Func<int,string> who=null)
        {
            if (TrackBroken) return Drive==HullPart.LeftTrack ? "Left track broken" : "Right track broken";
            if (WheelIndex(Drive)>=0) return "Wheel broken";
            if (Disabled) return "Cab disabled / repair or tow";
            if (Wounds==0) return "Crew fit";
            string names=null;
            for (int i=0;(Wounds>>i)!=0;i++)
                if (Hurt(i)) names+=(names==null ? "" : ", ")+Station(stats.Family,i)+(who==null ? "" : " "+who(i));
            return names+" hurt";
        }

        // Seat number (0 driver, 1 gunner), not a mount index. A man in transit occupies neither seat.
        internal int Occupant(int seat)
        {
            if (gunSeat!=0 && seat==gunSeat) return passage==0 ? relief : -1;
            if (gunSeat!=0 && seat==relief) return -1;
            return Hurt(seat) ? -1 : seat;
        }

        internal void HashRelief(ref Skirmish.LanHash h)
        {
            if (gunSeat==0) return;
            h.Add(gunSeat); h.Add(relief); h.Add(passage);
        }

        void LeaveGun()
        {
            gunSeat=relief=0;
            passage=0;
        }

        internal void Relieve(Section team,bool parked,bool sheltered=false)
        {
            var spec=team.Vehicle;
            // A shared sight inside the turret needs a replacement too. Finish a change already under way.
            int seat=gunSeat;
            var hull=team.Leader;
            if (seat==0 && GunnerHurt && hull.Stations!=null)
                for (int i=0;i<hull.Stations.Length;i++)
                {
                    ref readonly var gun=ref spec.Secondary[i];
                    if (!gun.Shared || hull.WeaponHeld(gun.Id) || !hull.Stations[i].Supplied(gun,hull.SpareMissiles)) continue;
                    seat=1;
                    break;
                }
            if (seat==0 && spec.OpenSeats.Length>0) seat=spec.OpenSeats[0].Seat;
            if (seat==0 || !Hurt(seat)) return;
            // A passing round stops a change in the open. The way back to the wheel stays open.
            if (sheltered && !DriverAway && (seat!=1 || spec.OpenGun)) return;
            if (gunSeat!=0)
            {
                if (DriverAway && (sheltered || !parked) && passage>=0) passage=-team.Stats.PassageTicks;
                if (passage<0 && ++passage==0) LeaveGun();
                else if (passage>0) --passage;
                return;
            }

            // Leave the main gunner in place. Only a stopped vehicle can spare its driver for the main gun.
            int man=2;
            while (man<team.CrewSize && Hurt(man)) ++man;
            if (man==team.CrewSize)
            {
                if (!spec.OpenGun || !parked || DriverHurt) return;
                man=0;
            }
            gunSeat=(byte)seat;
            relief=(byte)man;
            passage=team.Stats.PassageTicks;
            // Secondary stations and tank hunters already time their own aim after the seat fills.
            if (spec.OpenGun && !Profile.TankHunter(team.Role)) passage+=spec.Gun.SettleTicks;
        }

        internal int HitSeat(int seats,int damage,int seat,uint roll)
        {
            // Small hits can stop at the plate. A penetration exposes one station.
            const uint penetration=5;
            if (roll%penetration>=damage) return -1;
            int man=(uint)seat<seats ? Occupant(seat) : -1;
            return man>=0 ? man : (int)(roll/penetration%(uint)seats);
        }

        internal void Wound(int seat)
        {
            if (gunSeat!=0 && relief==seat) LeaveGun();
            Wounds|=(byte)(1<<seat);
        }

        // The repair detail treats one casualty per paid point, driver first.
        internal void Treat()
        {
            if (GearBroken) { Drive=HullPart.None; return; }
            Wounds=(byte)(Wounds & (Wounds-1));
            if (gunSeat!=0 && !Hurt(gunSeat)) LeaveGun();
            CabHits=0;
            Disabled=false;
        }

        internal int Reload(int ticks) => Wounds==0 ? ticks : ReloadTicks(ticks,Wounded-(DriverHurt ? 1 : 0));
        internal static int ReloadTicks(int ticks,int missing) => ticks+ticks*missing/2;
    }

    // Measurements in the level rig, in metres. The ring follows its turret, the man follows the gun.
    internal readonly struct OpenSeat
    {
        enum Post { Hatch, Shield, Screen, Seat, Bed, Rail }
        readonly Post post;
        readonly Vector2 ring, shoulder;
        readonly float helmet, edge;
        internal readonly int Seat;
        internal bool Passenger => post==Post.Rail;
        internal const int OpenTicks=14;
        internal int Travel => post is Post.Hatch or Post.Shield or Post.Screen ? Production.TicksPerSecond : OpenTicks;
        internal ulong Pose(int ticks) => (ulong)(Travel==OpenTicks ? ticks : 128+ticks)<<(8*Seat);

        internal readonly string Joint;
        internal readonly Vector2 GunOffset;
        internal Vector2 Anchor => ring+GunOffset;
        // The lid he stands under, in the model.
        internal string Lid => post==Post.Hatch ? Joint.Substring(4)+"Hatch" : null;

        OpenSeat(int seat,Post post,string joint,float helmet,float edge=0,Vector2 shoulder=default,Vector2 berth=default)
        {
            Seat=seat;
            this.post=post;
            Joint=joint;
            this.shoulder=shoulder;
            ring=berth;
            GunOffset=default;
            this.helmet=helmet;
            this.edge=edge;
        }

        // A place on its model. The shoulders turn with the gun around its own pivot, and the edge of a hatch
        // is as high as the hinge of its lid, to the centimetre.
        internal OpenSeat(in OpenSeat place,Vector2 ring,Vector2 joint,float hinge)
        {
            this=place;
            if (post==Post.Hatch) edge=Mathf.Round(hinge*100)/100;
            this.ring=ring;
            GunOffset=joint-ring+shoulder;
        }

        // The top of the helmet and the edge it comes up over, in metres above the ground. Then forward and left from the
        // joint to the shoulders, including the lean to the grips.
        internal static OpenSeat[] Places(string build) => build switch
        {
            "Tank"=>new[]{new OpenSeat(3,Post.Hatch,"SeatLoader",3.29f,shoulder:new(-.16f,0))},
            "FreeTank"=>new[]{new OpenSeat(3,Post.Hatch,"SeatLoader",3.14f,shoulder:new(-.12f,0))},
            "ChinaTank"=>new[]{new OpenSeat(2,Post.Hatch,"SeatCommander",3.33f,shoulder:new(-.13f,0))},
            "Badger"=>new[]{new OpenSeat(2,Post.Hatch,"SeatCommander",2.87f,shoulder:new(-.13f,0))},
            "ChinaBadger"=>new[]{new OpenSeat(2,Post.Hatch,"SeatLoader",3.58f,shoulder:new(-.13f,0))},
            "AFV"=>new[]{new OpenSeat(1,Post.Screen,"SeatGunner",4.27f,3.88f,new(.12f,0))},
            "ChinaAFV"=>new[]{new OpenSeat(1,Post.Shield,"SeatGunner",3.04f,2.21f,new(-.17f,0))},
            "FreeIFV"=>new[]{new OpenSeat(1,Post.Seat,"SeatGunner",2.94f,1.72f,new(.08f,0)),
                              new OpenSeat(2,Post.Seat,"SeatLoader",2.94f,1.72f,new(.08f,0))},
            "FreeSPG9"=>new[]{new OpenSeat(1,Post.Bed,"SeatGunner",2.55f,1.19f,new(.06f,-.10f)),
                               new OpenSeat(2,Post.Bed,"SeatLoader",2.55f,1.19f,new(-.42f,-.08f))},
            "FreeWarden"=>Pickup(),
            _=>System.Array.Empty<OpenSeat>()
        };

        static OpenSeat[] Pickup()
        {
            var places=new OpenSeat[7];
            places[0]=new(1,Post.Bed,"SeatGunner",2.54f,1.19f,new(-.10f,0));
            for (int i=0;i<6;i++)
                places[i+1]=new(i+2,Post.Rail,null,2.07f,1.21f,berth:new(
                    (i%3) switch { 0=>-.98f, 1=>-1.93f, _=>-2.47f },i<3 ? .83f : -.83f));
            return places;
        }

        // Measured on the HZJ79 and the squad that rides on it: where its cab and its bed end, the roof of the cab, how far
        // their legs hang outside the wall, the soles of their boots, and their hips on the rail.
        const float CabBack=-.46f, Tail=-2.78f, CabRoof=1.99f, Legs=.45f, Boots=.70f, Hips=1.30f;

        // Where a rider has his hips, in the axes of the model: its left is +X, its front -Z.
        internal Vector3 Perch => new(ring.y,Hips,-ring.x);

        internal float Exposure(Person hull,Vector2 from,out Vector2 centre,out float top)
        {
            if (hull.CrewPresent(Seat))
                return Visible(hull,from,Person.ReadRise(hull.CrewPositions,Seat),out centre,out top);
            centre=default;
            top=0;
            return 0;
        }

        internal static (Vector2 axis,Vector2 gun,float slope) Aim(Person hull)
        {
            var spec=hull.Team.Vehicle;
            var axis=hull.TurretAxis;
            var gun=axis;
            float slope=hull.GunSlope;
            if (spec.OpenStation>=0)
            {
                ref readonly var state=ref hull.Stations[spec.OpenStation];
                if (spec.Secondary[spec.OpenStation].OnHull) axis=hull.Facing;
                gun=state.Facing==default ? axis : state.Facing;
                slope=state.Slope;
            }
            return (axis,gun,slope);
        }

        internal float Visible(Person hull,Vector2 from,float rise,out Vector2 centre,out float top)
        {
            var (axis,gun,slope)=Aim(hull);
            return Visible(hull.Team.Vehicle,hull.Position,hull.Facing,axis,gun,slope,from,rise,out centre,out top);
        }

        // The cab hides whoever is behind it. The thin bed wall masks legs on the far side.
        internal float Visible(VehicleSpec spec,Vector2 position,Vector2 facing,Vector2 axis,Vector2 gun,
            float slope,Vector2 from,float rise,out Vector2 centre,out float top)
        {
            // Only a secondary station mounted on a turret travels around a second pivot.
            var pivot=spec.OpenStation>=0 && !spec.Secondary[spec.OpenStation].OnHull ? spec.Plates.Pivot : ring;
            static Vector2 Place(Vector2 dir,Vector2 v) => dir*v.x+Vector2.Perpendicular(dir)*v.y;
            var local=GunOffset;
            if (post==Post.Seat) local.x+=.25f*(1-rise);
            centre=position+Place(facing,pivot)+Place(axis,ring-pivot)+Place(gun,local);
            var toward=(from-centre).normalized;
            float front=Vector2.Dot(toward,gun);
            float lip=edge;
            top=helmet;
            if (post is Post.Bed or Post.Rail)
            {
                var side=Vector2.Perpendicular(facing);
                float forward=Vector2.Dot(toward,facing);
                if (Passenger)
                {
                    // The wall is in the way of his legs only where the line from them crosses it.
                    float inward=-Vector2.Dot(toward,side)*Mathf.Sign(ring.y);
                    if (inward<=0 || ring.x+forward*Legs/inward is <Tail or >CabBack) lip=Boots;
                }
                if (forward>0)
                {
                    var localPoint=centre-position;
                    float toCab=CabBack-Vector2.Dot(localPoint,facing);
                    if (toCab>0 && Mathf.Abs(Vector2.Dot(localPoint+toward*(toCab/forward),side))<spec.HalfTrack)
                        lip=CabRoof;
                }
                top=Mathf.Lerp(Passenger ? 1.65f : 1.59f,helmet,rise);
            }
            else if (post==Post.Seat)
            {
                if (front>.64f) lip=2.57f;
                top-=.15f*(1-rise);
            }
            else
            {
                float rim=.43f;
                if (post==Post.Screen) { rim=.70f; if (front>.64f) lip=3.99f; }
                if (post==Post.Shield && front>.64f) { rim=.73f; lip=2.74f; }
                if (rise<rim) return 0;
                top=Mathf.Lerp(lip,helmet,(rise-rim)/(1-rim));
                if (post==Post.Hatch && Vector2.Dot(toward,spec.Build=="Tank" ? axis : gun)<-.7071f) lip+=.55f;
            }
            if (!Passenger && post!=Post.Seat) top-=.25f*Mathf.Clamp01(slope)*rise;
            return Mathf.Max(0,top-lip);
        }
    }

    internal sealed partial class Person
    {
        internal Person[] Bench;
        // A man who got out of a lost vehicle: his place in it, 0 for the driver, and the tick his boots reach the ground at
        // Doorway. Until then he is aboard. Everybody else has -1.
        internal int CrewSeat=-1, Lands;
        // The hull he left. The picture shows him climbing out of it.
        internal Person LeftHull;
        // Who gets a mate out of the cab of this lost vehicle, until he has him outside or gives it up.
        internal Person Rescuer;
        internal bool Rescues => LeftHull?.Rescuer==this;
        // A hull in flames, lost or not.
        internal bool OnFire => Health==Condition.Dead ? Laws.Kindling(ImpactWeapon) : Team.Vehicle.Burning(Injuries);
        // The way a man faces who jumps down from this hull to there: straight away from his door.
        internal Vector2 ExitFacing(Vector2 foot) => (foot-Position-Facing*Team.Vehicle.Plates.CabDoor).normalized;
        internal int ShelterCrewUntil;
        bool manGun;
        // Each byte holds the seat's travel in ticks. The high bit marks a slower hatch.
        internal ulong CrewPositions, PreviousCrewPositions;

        internal static float ReadRise(ulong poses,int seat)
        {
            int value=(byte)(poses>>(8*seat));
            return (value&127)/(value>=128 ? (float)Production.TicksPerSecond : OpenSeat.OpenTicks);
        }

        // A rider counts from the moment he is aboard, whatever has become of the crew.
        internal bool CrewPresent(int seat)
        {
            if (seat<1 || !Mobile) return false;
            int rider=seat-Team.CrewSize;
            return rider<0 ? !CrewLost && Crew.Occupant(seat)>=0 : Bench!=null && rider<Bench.Length &&
                Bench[rider] is { Aboard:true, Health:not (Condition.Unable or Condition.Dead) };
        }

        // The cannon comes first. The loader looks out again when the gun at his hatch has work, or once the cannon
        // has been loaded for a while.
        internal bool LoadsCannon(int tick) => Stations!=null && FireUntil>0 &&
            tick<NextRound+(Stations[Team.Vehicle.OpenStation].Target==null ? 60 : 0);

        internal void FitOpenSeats()
        {
            var seats=Team.Vehicle.OpenSeats;
            if (Team.Vehicle.Ride.Kerb || Team.Stats.Lift || seats.Length>0 && seats[^1].Passenger)
                Bench=new Person[Team.Stats.SeatsFor(Team.Equipment)];
            foreach (var place in seats)
                if (!place.Passenger) CrewPositions|=place.Pose(place.Travel);
            PreviousCrewPositions=CrewPositions;
        }

        internal bool AtGun()
        {
            manGun=true;
            var place=Team.Vehicle.OpenSeats[0];
            return CrewPresent(place.Seat) && ReadRise(CrewPositions,place.Seat)==1;
        }

        // He gets up while the gun swings round and in time for the next string. In between he is behind his armour.
        internal void RiseToGun(int tick)
        {
            if (Team.Vehicle.OpenGun && WeaponAvailable && tick>=RoundAt-Team.Vehicle.OpenSeats[0].Travel) AtGun();
        }

        // Whoever stands in the open at his gun hears from which of the eight sides a round came. Under armour nobody does.
        internal Vector2 HearsCrack(Vector2 from) =>
            Team.Vehicle.OpenGun && CrewPresent(1) ? Group.Bearing(Group.Octant(from-Position)) : default;

        internal void TakeCover(int tick,Person shooter=null,Vector2 struck=default,bool deadly=false)
        {
            ShelterCrewUntil=UnsafeUntil=tick+QuietTicks;
            if (!Mobile || CrewLost) return;
            IncomingRound(tick);
            Person seenFiring=null;
            // A passing round identifies no one. Keep only a bearing the crew saw for itself.
            if (shooter!=null && Seen is Sighting seen && seen.Key==shooter.Key && tick-seen.At<ContactMemory &&
                (seen.Action==Sighting.Activity.Firing || shooter.Threatens(this,tick)))
            {
                danger=seen.Position;
                pressureUntil=alarmUntil;
                struck=danger-Position;
                seenFiring=shooter;
            }
            // Struck by somebody unseen, they know the side it came from.
            else if (struck!=default)
            {
                danger=Position+struck*Skirmish.FarAlarm;
                pressureUntil=alarmUntil;
            }
            Alert(tick,struck,shooter);
            if (deadly) Reaction.Struck=Mathf.Max(1,tick);
            if (seenFiring==null) return;
            Reaction.Shooter=seenFiring;
            if (deadly) Reaction.Menace=new Sighting(seenFiring,tick,ReportName);
            if (Target==seenFiring) readyAt=Mathf.Min(readyAt,tick+FlashTicks);
        }

        internal void AdvanceCrew(int tick)
        {
            var spec=Team.Vehicle;
            if (spec.OpenSeats.Length==0) return;
            if (DamageTick==tick) ShelterCrewUntil=tick+QuietTicks;
            bool danger=tick<ShelterCrewUntil;
            bool burst=spec.OpenGun ? ActiveBurst>0 && tick<RoundAt :
                Stations!=null && Stations[spec.OpenStation].Burst>0 && tick<Stations[spec.OpenStation].Ready;
            PreviousCrewPositions=CrewPositions;
            foreach (var place in spec.OpenSeats)
            {
                int seat=place.Seat, shift=seat*8;
                int value=(int)(CrewPositions>>shift)&127;
                bool loading=seat==3 && !place.Passenger && LoadsCannon(tick);
                bool up=!loading && (!danger || !place.Passenger && (manGun || burst));
                int next=up ? Mathf.Min(value+1,place.Travel) : Mathf.Max(0,value-1);
                CrewPositions&=~(255UL<<shift);
                if (CrewPresent(seat)) CrewPositions|=place.Pose(next);
            }
            manGun=false;
        }

        internal bool ArmedAtRest => Team.Vehicle?.Gun!=null && (!Team.Vehicle.OpenGun || Crew.Occupant(1)>=0) ||
            Profile.Battery(Team.Role);
        internal bool OffersTarget(Vector2 from) => !Crew.Disabled || ArmedAtRest || Bench!=null && HasOpenTarget(from);

        internal bool HasOpenTarget(Vector2 from) => OpenArea(from,firstOnly:true)>0;

        internal float OpenArea(Vector2 from,bool firstOnly=false)
        {
            if (Team.Vehicle==null) return 0;
            float area=0;
            foreach (var place in Team.Vehicle.OpenSeats)
            {
                float height=place.Exposure(this,from,out _,out _);
                if (height<=0) continue;
                area+=ShotPath.VisibleArea(height);
                if (firstOnly) break;
            }
            return area;
        }

        internal int PickSeat(Battlefield map,Vector2 from,float area,ref Vector3 impact)
        {
            foreach (var place in Team.Vehicle.OpenSeats)
            {
                float height=place.Exposure(this,from,out var centre,out float top);
                if (height<=0) continue;
                area-=ShotPath.VisibleArea(height);
                if (area>=0) continue;
                var bed=PhysicalBed(map);
                impact=centre.World(bed.Height+Vector2.Dot(bed.Slope,centre-Position)+top-height*.5f);
                return place.Seat;
            }
            return -1;
        }

        internal bool StillExposed(Battlefield map,int seat,Vector2 from,Vector3 impact)
        {
            if (Team.Vehicle==null) return false;
            foreach (var place in Team.Vehicle.OpenSeats)
            {
                if (place.Seat!=seat) continue;
                float height=place.Exposure(this,from,out var centre,out float top);
                if (height<=0 || (impact.Ground()-centre).sqrMagnitude>.25f*.25f) return false;
                var bed=PhysicalBed(map);
                float below=bed.Height+Vector2.Dot(bed.Slope,centre-Position)+top-impact.y;
                return below>=0 && below<=height;
            }
            return false;
        }

        internal void HitOpenSeat(int seat,int tick,in HitSource source)
        {
            if (!CrewPresent(seat)) return;
            if (seat<Team.CrewSize) WoundCrew(Crew.Occupant(seat),tick,source);
            else HurtRider(seat-Team.CrewSize,false,tick,source);
            Struck(tick,source);
        }

        internal void HurtRider(int seat,bool severe,int tick,in HitSource source)
        {
            var rider=Bench[seat];
            rider.ApplyWound(severe,tick,1,-1,source);
            rider.Record(tick,BattleOutcome.Wounded,source);
        }
        internal VehicleCrew Crew;

        internal void WoundCrew(int seat,int tick,in HitSource source)
        {
            if (Crew.Hurt(seat)) return;
            Record(tick,BattleOutcome.Wounded,source,seat);
            Crew.Wound(seat);
            if (Airborne && CrewLost) Fall(tick,source);
        }
        // A solo operator can limp home with a cab wound. A cab hit never keeps an empty crew in service.
        internal bool CrewLost => Crew.Wounds!=0 && Crew.Wounds==(1<<Team.CrewSize)-1 &&
            (Team.CrewSize>1 || Crew.CabHits==0);

        // Cabin injuries on impact are settled before the aircraft becomes a wreck.
        internal bool CrewSurvives => !LoadedSideLoss && Crew.Wounds!=(1<<Team.CrewSize)-1;
        // A vehicle that will not go on, or has nobody fit to drive it.
        internal bool HullFinished => !Team.Stats.Human && (Health is Condition.Dead or Condition.Unable || CrewLost);
        // Until the first man is on the ground somebody is still at the radio, wounded or not.
        internal bool LeavingHull(int now) => HullFinished && !LoadedSideLoss && (Flight==null || CrewSurvives) && now-DamageTick<Skirmish.FirstOut*Production.TicksPerSecond;

        internal int RepairPoints => Crew.Repairs(Injuries);

        internal void Immobilize(int tick)
        {
            if (ArmedAtRest) StopApproach(retiring:true);
            else StandDown(tick);
            face=default;
            Team.Destination=Position;
        }

        internal int LoadCannon(int tick,int ticks)
        {
            var gun=Team.Vehicle.Gun;
            // The reserve changes the loading method only on a three-man tank.
            if (Team.Vehicle.Autoloader)
                return Ammo>0 && Ammo<=gun.Capacity-gun.ReadyRounds ? VehicleLibrary.ManualCycle : ticks;
            if (Crew.Hurt(3)) return VehicleCrew.ReloadTicks(ticks,1);
            int station=Team.Vehicle.OpenStation;
            int fired=station<0 ? -1 : Stations[station].FiredAt;
            return fired>=0 && tick-fired<2*FireGestureTicks ? ticks+Production.TicksPerSecond : ticks;
        }

        internal int StruckSeat(Battlefield map,Vector3 point)
        {
            if (Team.Vehicle?.Plates is not { } plates) return -1;
            if (plates.Crew!=null)
            {
                var hit=Local(point.Ground()-Position);
                int nearest=0;
                for (int i=1;i<plates.Crew.Length;i++)
                    if ((plates.Crew[i]-hit).sqrMagnitude<(plates.Crew[nearest]-hit).sqrMagnitude) nearest=i;
                return nearest;
            }
            if (Team.Vehicle.Gun!=null && point.y>=map.Natural(Position)+plates.Turret.min.y) return 1;
            return Vector2.Dot(point.Ground()-Position,Facing)>plates.Hull.center.x ? 0 : -1;
        }
    }

    public sealed partial class Skirmish
    {
        void WarnCrew(Person gunner)
        {
            var hull=gunner.Target;
            if (hull.CrewLost || gunner.Threatens(hull,Ticks) || !new Look(hull,Ticks,true).Sees(Map,gunner,retainWitness:false)) return;
            Desk(hull.Team.Side).Incoming(hull.Team,Ticks);
            hull.NoticeFire(Map,gunner,Ticks);
            hull.Meet(gunner,Ticks,gunner.ATWeapon?.SettleTicks ?? 0);
        }

        // Count confirmed hits, not rounds fired. Heavy hits still go through hull damage.
        internal void HitCab(Person hull,HitSource source=default)
        {
            if (hull.Team.Armored || hull.Crew.Disabled) return;
            if (hull.Airborne) { hull.Wound(false,Ticks,source:source); return; }
            var team=hull.Team;
            hull.Struck(Ticks,source);
            if (hull.Crew.Occupant(0)>=0) hull.WoundCrew(0,Ticks,source);
            if (++hull.Crew.CabHits<team.Vehicle.CabHitsToDisable) return;
            StopDrive(hull,HullPart.Cab);
        }

        internal void StopDrive(Person hull,HullPart part)
        {
            if (hull.Crew.Disabled || !hull.Mobile) return;
            var team=hull.Team;
            var velocity=hull.Velocity;
            hull.Crew.Drive=part;
            StopWork(team);
            if (team.Supply!=null) LostTruck(team,team.Supply);
            team.ExitPost=null;
            team.ExitRally=null;
            team.Accepted=default;
            hull.Immobilize(Ticks);
            if (hull.Flight==null) hull.Velocity=velocity;
            team.Respond(hull.Crew.Report(team.Stats));
            team.NextReport=Ticks+1;
        }

        bool InterceptMissile(Person hull,in Flight round,float after,ref ShotPath path)
        {
            if (hull.Team.Vehicle?.Build!="Tank" ||
                !hull.Mobile || hull.CrewLost || hull.Crew.InterceptorsSpent>=VehicleCrew.TrophyLoad ||
                Ticks<hull.Crew.NextIntercept) return false;
            ++hull.Crew.InterceptorsSpent;
            hull.Crew.NextIntercept=Ticks+3*Production.TicksPerSecond;
            var muzzle=round.shot.Muzzle;
            var from=(muzzle-path.Point).Ground();
            hull.InterceptTick=Ticks;
            hull.InterceptFrom=from.normalized;

            // Trim the actual arc at the standoff, without going back over a part already flown.
            var travel=round.aim-muzzle;
            float span=travel.Ground().magnitude;
            float u=span>0 ? Mathf.Max(0,from.magnitude-VehicleCrew.TrophyRange)/span : 0;
            float t=Mathf.Clamp(ShotPath.Clock(u),after,path.Time);
            var bend=ShotPath.Arc(travel,round.lofted);
            path=new ShotPath { Point=ShotPath.At(muzzle,round.aim,bend,t), Bend=bend*(t*t), Time=t, Anchored=true };
            hull.Team.NextReport=Mathf.Min(hull.Team.NextReport,Ticks+1);
            Desk(hull.Team.Side).LogAt(Ticks,DeskUpdate.Info,$"{hull.Team.Call} / Trophy intercepted a missile",position:hull.Position,unit:hull.Team.Id);
            return true;
        }

        void StepCrew()
        {
            foreach (var hull in vehicles)
            {
                if (hull.DamageTick==Ticks || hull.MortarFireUntil>Ticks)
                    hull.UnsafeUntil=Ticks+Person.QuietTicks;
                else if (hull.UnsafeUntil<=Ticks && (hull.TravelPending || hull.Velocity.sqrMagnitude>.04f))
                    hull.UnsafeUntil=Ticks+1;
                hull.AdvanceCrew(Ticks);
                if (!hull.AtGunControls) React(hull);
                MindFire(hull);
                if (hull.Team.Wiped && !hull.Team.CrewOut) BailOut(hull);
                if (hull.Rescuer is { Aboard:false, Passenger:null } mate) TakeHold(mate);
                if (hull.SpareMissiles>0) hull.LoadMissiles(Ticks);
                if (hull.CrewLost && !hull.Airborne && hull.Mobile && !hull.Team.Wiped) AbandonVehicle(hull);
                else if (hull.DamageTick==Ticks && hull.Injuries>0) ScreenThreat(hull,-hull.ImpactDirection);
            }
        }

        // Seconds from the loss to the ground for the first man, and between one man and the next. A fire hurries them.
        internal const float FirstOut=3, NextOut=2.4f, NextFromFire=1;

        // Each fit survivor is a man of his own, still aboard until his boots are on the ground.
        void BailOut(Person hull)
        {
            var team=hull.Team;
            team.CrewOut=true;
            bool lost=hull.Health==Condition.Dead;
            if (!hull.CrewSurvives || !hull.HullPresent) return;
            bool burns=hull.OnFire;
            int gone=0, hurt=burns ? -1 : hull.HurtInCab;
            float across=Vector2.Dot(Vector2.Perpendicular(hull.Facing),hull.Reaction.From);
            int covered=across==0 ? 0 : across>0 ? 2 : 1;
            for (int seat=0;seat<team.CrewSize;seat++)
            {
                // Whoever is to get his mate out comes down right at the cab door, his own unless that one is under fire.
                if (hull.Crew.Hurt(seat) || !Beside(hurt<0 || hull.Rescuer!=null ? seat : covered!=0 ? 0 : seat&1,out var foot)) continue;
                var crew=Add(team.Side,Profile.Crewman,$"{team.Call} {VehicleCrew.Station(team.Role,seat).ToLowerInvariant()}",hull.Position,carrier:team,name:team.CrewName(seat));
                var man=crew.Leader;
                (man.CrewSeat,man.LeftHull,man.Doorway)=(seat,hull,foot);
                man.Lands=Ticks+Mathf.RoundToInt((FirstOut+gone*(burns ? NextFromFire : NextOut))*Production.TicksPerSecond);
                if (hurt>=0 && hull.Rescuer==null && BeforeCab(hull,foot)) hull.Rescuer=man;
                ++gone;
            }

            // The driver on the left, the next man on the right, by the cab doors or about the middle, half a metre clear of the
            // plates. All of them on the side away from whoever fires at it, first of all where nobody known sees them.
            bool Beside(int man,out Vector2 foot)
            {
                for (int i=0;i<20;i++)
                {
                    int side=covered!=0 ? i%10<5 ? covered : 3-covered : 1+((man+i)&1);
                    var edge=HullEdge(team,side,.55f,out var normal,out _);
                    foot=edge+hull.Facing*team.Vehicle.Plates.CabDoor+
                        Vector2.Perpendicular(normal)*(Production.Spread((covered!=0 ? man+i : (man+i)/2)%5)*.9f);
                    if (TransportClear(team,foot,escape:true) && Map.RoomFor(hull,foot) &&
                        (i>=10 || !SeenOnFoot(hull,foot))) return true;
                }
                return BesideWreck(hull.Position,p=>Map.RoomFor(hull,p),out foot);
            }
        }

        void HashCrew(ref LanHash h)
        {
            foreach (var force in sides)
            {
                h.Add(force.ReturnedCrew.Count);
                foreach (var man in force.ReturnedCrew) h.Add(man.Key);
            }
            foreach (var hull in vehicles)
            {
                h.Add(hull.Team.CrewOut);
                h.Add((int)hull.Team.Equipment);
                h.Add(hull.UnsafeUntil); h.Add(hull.SupplyFrom); h.Add(hull.SupplyReady); h.Add(hull.SupplySeen);
                if (hull.Team.EquipmentSide!=hull.Team.Side) { h.Add(~hull.Key); h.Add(hull.Team.EquipmentSide); }
                if (hull.Team.Vehicle.OpenSeats.Length!=0)
                {
                    h.Add((int)hull.CrewPositions); h.Add((int)(hull.CrewPositions>>32)); h.Add(hull.ShelterCrewUntil);
                }
                if (hull.Crew.NextSmoke!=0 || hull.Crew.SmokeSpent!=0)
                {
                    h.Add(hull.Key); h.Add(hull.Crew.SmokeSpent); h.Add(hull.Crew.NextSmoke);
                }
                if (hull.Crew.NextIntercept!=0 || hull.Crew.InterceptorsSpent!=0)
                {
                    h.Add(hull.Key); h.Add(hull.Crew.InterceptorsSpent); h.Add(hull.Crew.NextIntercept);
                }
                if (hull.Crew.FlaresSpent!=0) { h.Add(hull.Key); h.Add(hull.Crew.FlaresSpent); }
                hull.Crew.HashRelief(ref h);
                if (hull.Crew.FireOrder!=0) { h.Add(hull.Key); h.Add(hull.Crew.FireOrder); }
                hull.Reaction.State(ref h);
                if (hull.Crew.Wounds!=0) { h.Add(hull.Key); h.Add((int)hull.Crew.Wounds); }
                if (hull.Rescuer!=null) { h.Add(hull.Key); h.Add(hull.Rescuer.Key); }
                if (hull.Crew.CabHits!=0 || hull.Crew.Disabled) { h.Add(hull.Key); h.Add(hull.Crew.CabHits); h.Add((int)hull.Crew.Drive); }
                if (hull.Team.Vehicle?.Gun!=null) h.Add(System.BitConverter.SingleToInt32Bits(hull.GunSlope));
                if (Profile.TankHunter(hull.Team.Role)) h.Add(hull.AimTicks);
                if (hull.Stations==null) continue;
                h.Add(hull.Key); h.Add(hull.Stations.Length); h.Add(hull.MissileStopUntil);
                h.Add(hull.MissileStopAt); h.Add(hull.MissileStop.target); h.Add(hull.MissileStop.order);
                h.Add(hull.SpareMissiles); h.Add(hull.LoadingMissile);
                foreach (var station in hull.Stations)
                {
                    h.Exact(station.Previous); h.Exact(station.Facing);
                    h.Add(System.BitConverter.SingleToInt32Bits(station.Slope));
                    h.Add(station.Target?.Key ?? -1); h.Add(station.AimTicks);
                    h.Add(station.Ammo); h.Add(station.Ready); h.Add(station.FiredAt); h.Add(station.Burst);
                }
            }
        }
    }
}
