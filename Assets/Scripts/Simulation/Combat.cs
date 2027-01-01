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

    internal enum FireMode : byte { Measured, Single, FollowUp, Rapid, Dump, Suppress }

    internal enum FireClass : byte { Rifle, Marksman, Squad, Medium, Heavy }

    // The period runs from the first round to the next first round. The cyclic
    // clock spends part of it on the pull. The balance is time to observe.
    internal readonly struct FireClock
    {
        internal const int TickMs=1000/Production.TicksPerSecond;

        const int Minute=60*Production.TicksPerSecond;
        internal static int CycleTicks(float roundsPerMinute) => Mathf.RoundToInt(Minute/roundsPerMinute);
        // The qualification gives time for changing both feed and position (FORMULAS).
        const int MagazineTicks=(5-2)*Production.TicksPerSecond, BeltTicks=(10-3)*Production.TicksPerSecond;
        internal const int ServiceTicks=3*Production.TicksPerSecond, Barrel=2000;
        internal readonly int Burst, Rate, Wear;

        FireClock(int rounds,int rate,int minutes=0)
        {
            Burst=rounds;
            Rate=rate;
            // Common denominator of 500, 200, 1000 and 400 rounds per change.
            Wear=minutes==0 ? 0 : Barrel/(minutes*rate);
        }

        // TC 3-22.9 §§8-18–19, TC 3-22.249 §§8-18–21, TC 3-22.240 table C-1, TC 3-22.50 §§8-19–23.
        internal static FireClock For(FireClass kind,FireMode mode=FireMode.Measured,bool steady=false,float roll=.5f)
        {
            // A machine gun opens at its rapid rate, a string and a short look, and settles to the sustained one. `roll` runs
            // through the lengths, at one it is the longest.
            if (kind is FireClass.Heavy or FireClass.Medium or FireClass.Squad)
            {
                int rounds=kind==FireClass.Medium && !steady ? Mathf.Min(12,10+(int)(roll*3)) : Mathf.Min(9,6+(int)(roll*4));
                if (kind==FireClass.Heavy) return new(rounds,75); // so 6–9 rounds come every 5–7 s, the quick end of 5–10
                return new(rounds,(kind==FireClass.Squad ? 50 : 100)*(steady ? 1 : 2),steady ? 10 : 2);
            }
            bool rapid=mode==FireMode.Suppress && !steady;
            if (mode==FireMode.Dump) return new(15,600);
            if (mode==FireMode.FollowUp) return new(2,45);
            if (mode==FireMode.Single || kind==FireClass.Marksman && mode!=FireMode.Suppress) return new(1,15);
            // Suppressing calls for bursts (TC 3-22.9 §8-21), at the rate FM 3-22.9 table 2-1 gives for three rounds.
            if (rapid && kind==FireClass.Rifle) return new(3,90);
            return new(mode==FireMode.Suppress ? 5 : mode==FireMode.Rapid ? 3+(int)(roll*3) : 2,45);
        }

        // Finish a short belt in the current pull if it still fits the published band.
        internal int Pull(int loaded) => Wear>0 && Burst>=6 && loaded<=(Rate==200 ? 12 : 9) ? loaded : Burst;

        internal int Period(int count) => (Minute*count+Rate/2)/Rate;

        // One complete feed. Only the portion of handling that outlasts the last
        // pause costs time. Average barrel work over successive full feeds.
        internal float Sustained((int capacity,int swap) feed,int cyclic)
        {
            int full=(feed.capacity-1)/Burst, last=feed.capacity-full*Burst;
            if (full>0 && Pull(Burst+last)>Burst) { --full; last+=Burst; }
            int span=last==1 ? 0 : cyclic>0 ? (last-1)*60000/cyclic/TickMs : Period(last)/2;
            int pause=Period(last)-span;
            float service=(float)feed.capacity*Wear/Barrel;
            float ticks=full*Period(Burst)+Period(last)+Mathf.Max(0,feed.swap-pause)+
                service*Mathf.Clamp(feed.swap+ServiceTicks-pause,0,ServiceTicks);
            return feed.capacity/(ticks*Skirmish.Step);
        }

        internal static bool IsBelt(int capacity) => capacity>=50;
        internal static (int capacity,int swap) Feed(int capacity,int seconds=0) =>
            (capacity,seconds>0 ? seconds*Production.TicksPerSecond : IsBelt(capacity) ? BeltTicks : MagazineTicks);

        internal static int Wait(int rpm,int round,bool held,int period,out byte offset)
        {
            int ms=round*60000/rpm;
            offset=(byte)(ms%TickMs);
            return held ? (round+1)*60000/rpm/TickMs-ms/TickMs : Mathf.Max(1,period-ms/TickMs);
        }
    }

    internal sealed class LauncherSpec
    {
        internal readonly string Name;
        // Sling the rifle, swing the launcher forward, prepare it and shoulder it.
        internal const int UnslingTicks=52, ShoulderTicks=6, InHandTicks=UnslingTicks-ShoulderTicks;
        internal const float Reliability=14f/15;
        // The share of missiles that go for flares thrown in time by a pilot who flies clear of them. A game choice, not a published figure.
        internal const float Fooled=.7f;
        internal readonly float Effective, Range;
        internal readonly int SettleTicks, ReloadTicks;
        internal readonly byte TicksAt150;
        internal float Sustained => 1/((ReloadTicks+SettleTicks)*Skirmish.Step);
        internal bool Guided => TicksAt150!=0;
        // Flies by itself once it has left.
        internal bool Seeks => Air || this==Javelin;
        // Seconds from the shot until the motor burns behind the round, for the picture and the sound alike. Zero for
        // a round whose motor burns in the tube, that has none, or for which no figure is published (docs/FORMULAS.md).
        internal readonly float LightsAfter;
        // Carried by one man of a rifle squad. One round never finishes a sound armoured vehicle, whichever side it hits.
        internal readonly bool OneMan;
        // Seeks aircraft in flight.
        internal readonly bool Air;
        // What someone with it on his back takes it off for. Nobody spends it on people.
        internal bool Suits(VehicleSpec vehicle,bool airborne) => vehicle!=null &&
            (Air ? airborne : !airborne && (vehicle.Armored || vehicle.Artillery || vehicle.Airframe.Crew>0));
        // A small charge only pushes the missile out. The unguided rounds leave at full speed with all their blast.
        internal bool Soft => Guided && LightsAfter>0;

        // The Strela-2 family covers 5.5 m in the .3 s before its motor lights. Nobody publishes this speed for the
        // Javelin or the Stinger, so their published distances use it too.
        const float Coast=5.5f, CoastSpeed=Coast/.3f;

        // Guided weapons share the vehicle missile envelope. Unguided rounds use the foot scale.
        const float GuidedEffective=220;
        static float MissileRange(float metres) => Mathf.Min(VehicleLibrary.ArmorRange,metres/VehicleLibrary.RangeScale);
        const int UnguidedSeconds=60/5; // Midpoint of the 4–6 rounds/minute range.
        internal const int RocketAim=12; // Bringing a loaded tube on to the target, without a seeker to wait for.
        const int SeekerAim=52;
        internal static readonly LauncherSpec Javelin=new("FGM-148F Javelin",GuidedEffective,MissileRange(2500),SeekerAim,19,56,4.57f/CoastSpeed);
        internal static readonly LauncherSpec Kornet=new("9K135 Kornet",GuidedEffective,MissileRange(5500),40,25,28);
        internal static readonly LauncherSpec PF98=new("PF-98",400/Person.FootScale,Person.AntiArmorRange,18,UnguidedSeconds,lightsAfter:20f/246);
        internal static readonly LauncherSpec RPG7=new("RPG-7",Person.AntiArmorEffective,Person.AntiArmorRange,RocketAim,UnguidedSeconds,lightsAfter:11f/117,oneMan:true);

        // Single-use launchers share the unguided infantry envelope. Only one round is issued.
        static LauncherSpec Light(string name) => new(name,RPG7.Effective,RPG7.Range,RocketAim,UnguidedSeconds,oneMan:true);
        internal static readonly LauncherSpec AT4=Light("M136 AT4"), RPG26=Light("RPG-26"), PF89=Light("PF-89");

        // The four air teams share the existing guided clock. All reach the vehicle map limit.
        static LauncherSpec AirDefense(string name,float metres,float coast=Coast) => new(name,
            GuidedEffective,MissileRange(metres),SeekerAim,Javelin.ReloadTicks/Production.TicksPerSecond,Javelin.TicksAt150,coast/CoastSpeed,air:true);
        internal static readonly LauncherSpec Stinger=AirDefense("FIM-92 Stinger",4000,8.53f), Igla=AirDefense("Igla-S",6000),
            QW2=AirDefense("QW-2",6000), FN6=AirDefense("FN-6",6000);
        internal static LauncherSpec For(Faction equipment,Role role=Role.AntiArmor) =>
            InfantryKit.For(equipment).IssuedLauncher(role);

        LauncherSpec(string name,float effective,float range,int settle,int reloadSeconds,byte ticksAt150=0,float lightsAfter=0,
            bool oneMan=false,bool air=false)
        {
            OneMan=oneMan; Air=air;
            Name=name; Effective=effective; Range=range; SettleTicks=settle;
            ReloadTicks=reloadSeconds*Production.TicksPerSecond; TicksAt150=ticksAt150; LightsAfter=lightsAfter;
        }
    }

    // The load is part of personal Ammo. A shared belt limits barrel use,
    // while each crew member still pays for their own rounds.
    internal struct Magazine
    {
        internal int Loaded, ReloadUntil, ReloadCapacity, BarrelLoad;
        internal FireMode Mode;
        internal int Fired;
        internal float Accuracy => Mode==FireMode.Dump && Fired>3 ? 3f/Fired : 1;

        internal static (int capacity,int swap) Size(Role role,bool gun) =>
            gun ? FireClock.Feed(60) : InfantryKit.For(Faction.Union).Weapon(role,role,0).Feed(int.MaxValue);

        internal bool Belt => FireClock.IsBelt(ReloadCapacity);
        internal int Service => BarrelLoad>=FireClock.Barrel ? FireClock.ServiceTicks : 0;

        internal int Reload(int tick,(int capacity,int swap) feed,bool dry)
        {
            Loaded=0;
            // Resupply can top up the chosen magazine, but cannot turn it into a belt mid-change.
            ReloadCapacity=dry ? 0 : feed.capacity;
            ReloadUntil=dry ? -1 : tick+feed.swap+Service;
            return tick+feed.swap+Service;
        }

        internal void Advance(int tick,int stock,(int capacity,int swap) feed)
        {
            // A mortar mission or a different post can also draw from this stock.
            if (Loaded>stock) Loaded=stock;
            if (Loaded>0) return;
            if (stock==0) { ReloadUntil=-1; ReloadCapacity=0; return; }
            if (ReloadUntil<0) Reload(tick,feed,false);
            if (tick<ReloadUntil) return;
            if (Service>0) BarrelLoad-=FireClock.Barrel;
            Loaded=Mathf.Min(ReloadCapacity,stock);
            ReloadUntil=ReloadCapacity=0;
        }
    }

    // The core knocks people off their feet. Fragments and pressure travel farther. Breach is the harm to a building.
    // Keep these in order of filling: a drone carries half a kilo, an 81 mm bomb nearly one, a tank round three,
    // a 122 mm shell four, a thin-walled Katyusha rocket five, Branik's modern one six and a Hellfire nine.
    internal sealed class BlastCharge
    {
        internal static readonly BlastCharge Autocannon=new(scale:.3f,core:1.5f,fragments:2,radius:3.5f,reach:4,severity:.32f,breach:.015f);
        internal static readonly BlastCharge Recoilless=new(scale:1.1f,core:2.4f,fragments:12,radius:10,reach:16,severity:.5f,breach:.04f);
        internal static readonly BlastCharge Grenade=new(scale:1,core:2,fragments:5,radius:4.5f,reach:8,severity:.87f,breach:.02f);
        internal static readonly BlastCharge Drone=new(scale:1.15f,core:3,fragments:18,radius:13,reach:20,severity:.4f,breach:.05f);
        internal static readonly BlastCharge Mortar=new(scale:1.4f,core:6,fragments:81,radius:40,reach:55,severity:.6f,breach:.14f);
        // 3OF32 has half the fill of 3OF26. Distances scale by its cube root, fragmentation by projectile mass.
        internal static readonly BlastCharge LowPressure=new(scale:1.47f,core:5.56f,fragments:55,radius:32,reach:44,severity:.75f,breach:.08f,shock:140);
        internal static readonly BlastCharge Tank=new(scale:1.85f,core:7,fragments:81,radius:40,reach:55,severity:.75f,breach:.16f,shock:280);
        internal bool DirectShell => this==Tank || this==LowPressure || this==Recoilless;
        internal static readonly BlastCharge Howitzer=new(scale:1.7f,core:7,fragments:85,radius:40,reach:55,severity:.72f,breach:.2f,shock:280);
        // The old rocket is mostly pressure. Its few heavy splinters fall off sooner than a shell's.
        internal static readonly BlastCharge Rocket=new(scale:1.6f,core:6.5f,fragments:70,radius:32,reach:46,severity:.6f,breach:.16f,shock:220);
        internal static readonly BlastCharge HeavyRocket=new(scale:1.9f,core:7.5f,fragments:100,radius:40,reach:55,severity:.7f,breach:.2f,shock:300);
        internal static readonly BlastCharge Thermobaric=new(scale:1.9f,core:8,fragments:9,radius:23,reach:44,severity:.65f,breach:.19f,shock:360);
        internal static readonly BlastCharge Hellfire=new(scale:3.25f,core:14,fragments:216,radius:45,reach:65,severity:1,breach:.24f,shock:720);

        // What bursts where a direct round lands. A bullet, a solid shot or a missile fired from the ground leaves nothing.
        internal static BlastCharge Of(Weapon weapon,byte caliber,bool blast,bool airborne) => weapon switch
        {
            Weapon.Autocannon=>Autocannon,
            Weapon.Launcher when airborne=>Hellfire,
            Weapon.Cannon when blast=>caliber switch { 70=>Rocket, 73=>Recoilless, 100=>LowPressure, _=>Tank },
            _=>null
        };

        internal float FragmentChance(float exposure,float distance,bool pressurePath)
        {
            float d=Mathf.Max(1.2f,distance);
            float impulse=Mathf.Max(0,1-distance/Core);
            float strength=Fragments+(pressurePath ? Shock*impulse : 0);
            return 1-BattleMath.Exp(-exposure*strength/(d*d));
        }

        internal readonly float Scale,Core,Fragments,FragmentRadius,PressureRadius,Severity,Breach,Shock;

        BlastCharge(float scale,float core,float fragments,float radius,float reach,float severity,float breach,float shock=0)
        {
            Scale=scale; Core=core; Fragments=fragments; FragmentRadius=radius;
            PressureRadius=reach; Severity=severity; Breach=breach; Shock=shock;
        }
    }

    public readonly struct Shot
    {
        // One simulation clock for the travelling effect, sound and impact.
        const int StandardFlight=26, LowPressureFlight=53;
        // Four ticks to leave the tube. ShotPath supplies the acceleration within the flight.
        const int Departure=4;
        internal const int MaxFlight=(int)(Departure+.5f+(VehicleSpec.CarrierTicksAt150-Departure)*VehicleLibrary.MissileCarrierRange/150);
        internal const int RetentionTicks=MaxFlight+10;
        internal readonly byte MissileTicksAt150;
        // What a man fired it from. Null for a vehicle, and for anyone who did not see who fired.
        internal readonly LauncherSpec Launcher;
        // Redacted reports lose their tube and calibre. Keep the same history on every desk.
        internal readonly int HistoryTicks;
        internal readonly int FlightTicks;
        internal int LandingTick => Tick+FlightTicks;
        internal float Flight => FlightTicks*Skirmish.Step-OffsetMs*.001f;
        public readonly Vector3 Muzzle, Impact;
        public readonly int Side, Tick;
        public readonly byte OffsetMs;
        internal float LaunchTime => Tick+(float)OffsetMs/FireClock.TickMs;
        public readonly bool Hit, Sniper, BlastRound, Dud, AirDefence;
        internal readonly byte Caliber;
        readonly byte damage;
        internal readonly BlastCharge Charge;
        // An unseen gun can be heard from one of the same sectors used in a fire report.
        public readonly bool Seen;
        [LanLocal("Only the listener’s copy carries a bearing")] internal readonly byte HeardFrom;
        public readonly Weapon Weapon;
        internal readonly VehicleMount Mount;
        readonly byte tube;
        internal int TubeIndex => tube-1;
        internal bool Travelling => Weapon is Weapon.Cannon or Weapon.Autocannon or Weapon.Launcher or Weapon.MountedGun;
        public readonly Strike Strike;
        internal bool Kinetic => Laws.Kinetic(Weapon,Caliber,BlastRound);
        internal int ArmorDamage => Strike==Strike.Armor && Hit ? damage : 0;
        internal readonly HullPart HitPart;

        internal static (bool front,bool side) ArmorFace(Vector2 facing,Weapon weapon,Vector3 muzzle,Vector3 impact,Vector3 normal)
        {
            // Only a missile collision with the roof earns the rear-plate damage.
            if (weapon==Weapon.Launcher && normal.y>.8f) return (false,false);
            var incoming=(muzzle-impact).Ground();
            float dot=Vector2.Dot(facing,incoming);
            bool side=2*dot*dot<incoming.sqrMagnitude;
            return (!side && dot>=0,side);
        }

        internal static byte Damage(Weapon weapon,byte caliber,bool blast,Vector3 muzzle,Vector3 impact,in ShotPath path,
            LauncherSpec launcher=null,BlastCharge charge=null)
        {
            if (weapon is not (Weapon.Cannon or Weapon.Autocannon or Weapon.Launcher)) return 0;
            var plate=path.Contact;
            if (plate?.Team.Vehicle==null) return BaseDamage(weapon,blast);
            bool turret=path.HitPart==HullPart.Turret && Laws.Kinetic(weapon,caliber,blast);
            return HullDamage(weapon,caliber,blast,plate.Team.Role,plate.Team.Vehicle,
                turret ? plate.TurretAxis : plate.Facing,muzzle,impact,path.Normal,turret,launcher,charge);
        }

        // At contact the local normal identifies the face. A report gives only hull aspect.
        internal static byte HullDamage(Weapon weapon,byte caliber,bool blast,Role role,VehicleSpec vehicle,Vector2 facing,
            Vector3 muzzle,Vector3 impact,Vector3 normal,bool turret=false,LauncherSpec launcher=null,BlastCharge charge=null)
        {
            var ray=muzzle-impact;
            var axis=normal!=default && Mathf.Abs(normal.y)<.8f && Laws.Kinetic(weapon,caliber,blast) ? normal : ray;
            var (front,side)=ArmorFace(facing,weapon,axis,default,normal);
            if (normal==default) normal=(side ? Vector2.Perpendicular(facing) : facing).World(0);
            return HullDamage(weapon,caliber,blast,role,vehicle,front,side,ray.Ground().magnitude,
                Mathf.Abs(Vector3.Dot(ray.normalized,normal)),turret,launcher,charge);
        }

        internal static byte BaseDamage(Weapon weapon,bool blast) =>
            weapon switch { Weapon.Launcher=>7, Weapon.Autocannon=>1,
                Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun or Weapon.MountedGun or Weapon.Cannon=>blast ? (byte)2 : (byte)8 };

        internal static byte HullDamage(Weapon weapon,byte caliber,bool blast,Role role,VehicleSpec vehicle,bool front,bool side,
            float range=0,float cosine=1,bool turret=false,LauncherSpec launcher=null,BlastCharge charge=null)
        {
            // One missile, whichever aircraft lets it go: a hit finishes the hull.
            if (charge==BlastCharge.Hellfire) return (byte)vehicle.Durability;
            // A staged impact without a bore has no kinetic round to look up.
            if (!vehicle.Armored || caliber==0 && weapon!=Weapon.Launcher) return BaseDamage(weapon,blast);
            bool tank=vehicle.Armor==VehicleArmor.Tank;
            if (weapon==Weapon.Launcher)
            {
                if (!tank && launcher?.OneMan==true) return BaseDamage(weapon,blast);
                if (side && vehicle.Build=="RivalTank") return 9;
                return (byte)(front ? vehicle.Build=="FreeTank" ? 10 : 7 : !tank ? 12 : side ? 10 : 13);
            }
            if (caliber==73) return (byte)(blast ? 1 : !tank ? 6 : front ? 1 : side ? 3 : 5);
            if (!Laws.Kinetic(weapon,caliber,blast)) return BaseDamage(weapon,true);
            return Laws.ThroughPlate(vehicle,role,caliber,front,side,turret,range,cosine);
        }

        internal bool SameArmorDamage(in ShotPath path) =>
            HitPart==path.HitPart && damage==Damage(Weapon,Caliber,BlastRound,Muzzle,path.Point,path,Launcher,Charge);

        internal static int Handle(Person actor,int side) => actor.Team.Side==side ? actor.Team.Id : actor.Key;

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
            ShotPath? path=null,int? struckSide=null,VehicleMount mount=VehicleMount.Main,byte caliber=0,int tubeIndex=-1,byte offsetMs=0,
            byte missileTicksAt150=0,bool airDefence=false,bool airLaunched=false,LauncherSpec launcher=null)
        {
            Launcher=launcher;
            AirDefence=airDefence;
            Mount=mount;
            tube=(byte)(tubeIndex+1);
            OffsetMs=offsetMs;
            StruckVehicle=struckVehicle;
            // Only staged two-army shots can supply a hull handle without a recipient.
            StruckSide=path?.Contact?.Team.Side ?? struckSide ?? (struckVehicle>=0 ? -side : 0);
            Muzzle=muzzle; Impact=impact; Side=side; Tick=tick; Hit=hit; Seen=seen; Weapon=weapon; Strike=strike;
            HeardFrom=0;
            Shooter=shooter;
            Slot=slot;
            Sniper=sniper; BlastRound=blastRound;
            Caliber=caliber;
            Charge=BlastCharge.Of(weapon,caliber,blastRound,airLaunched);
            HitPart=path?.HitPart ?? default;
            damage=Damage(weapon,caliber,blastRound,muzzle,impact,path ?? default,launcher,Charge);
            WallId=wallId;
            Material=path?.Material ?? default;
            ImpactNormal=path?.Normal ?? default;
            Deflection=default;
            Deflected=DeflectionStopped=false;
            // A simulated chassis contact is already on the incoming face.
            // Pose-only replays can still provide the centre for the rig to resolve.
            Anchored=path.HasValue && (path.Value.Anchored || strike==Strike.Armor);
            DepartureOnly=false;
            Dud=false;
            Restart=0;
            Progress=0;
            Bend=path?.Bend ?? (weapon==Weapon.Launcher ? ShotPath.Arc(impact-muzzle) : default);
            MissileTicksAt150=missileTicksAt150;
            HistoryTicks=10+(tubeIndex>=0 ? MaxFlight : missileTicksAt150!=0 ? MissileDuration(VehicleLibrary.ArmorRange,missileTicksAt150) :
                Charge==BlastCharge.LowPressure ? LowPressureFlight : StandardFlight);
            FlightTicks=Duration(weapon,caliber,Vector3.Distance(muzzle,impact),HistoryTicks-10,missileTicksAt150);
        }

        internal static int MissileDuration(float span,byte ticksAt150) =>
            Mathf.RoundToInt(Departure+span*(ticksAt150==0 ? .15f : (ticksAt150-Departure)/150f));

        internal static int AutocannonTicks(float span) => Mathf.Clamp(Mathf.RoundToInt(2+span*.036f),2,StandardFlight);

        internal static int DirectTicks(Weapon weapon,float span) => Duration(weapon,0,span,StandardFlight,0);

        static int Duration(Weapon weapon,byte caliber,float span,int limit,byte missileTicksAt150) => weapon switch
        {
            Weapon.Launcher => Mathf.Clamp(MissileDuration(span,missileTicksAt150),5,limit),
            // The existing cannon clock represents 850 m/s. The 2A70 takes 53 ticks across its 200 m envelope.
            Weapon.Cannon when caliber==100 => Mathf.Clamp(Mathf.RoundToInt(2+span*.075f*(850f/250)),3,limit),
            Weapon.Cannon => Mathf.Clamp(Mathf.RoundToInt(2+span*.075f),3,StandardFlight),
            Weapon.Autocannon => AutocannonTicks(span),
            Weapon.MountedGun => Mathf.Clamp(Mathf.RoundToInt(1+span*.03f),1,StandardFlight),
            Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun => Mathf.Clamp(Mathf.RoundToInt(1+span*.03f),1,3)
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
        internal Shot(in Shot source,in ShotPath path,Strike strike,int vehicle,int elapsed,float after,bool transferred,float pace=0)
        {
            this=source;
            Impact=path.Point;
            Bend=path.Bend;
            Anchored=true;
            Strike=strike;
            Hit=strike is Strike.Armor or Strike.Person;
            StruckVehicle=vehicle;
            StruckSide=path.Contact?.Team.Side ?? 0;
            HitPart=path.HitPart;
            damage=Damage(Weapon,Caliber,BlastRound,Muzzle,Impact,path,Launcher,Charge);
            WallId=path.Wall?.Id ?? -1;
            Material=path.Material;
            ImpactNormal=path.Normal;
            if (source.Strike==strike && source.Impact.Equals(Impact)) return;
            Restart=elapsed;
            Progress=path.Time>0 ? Mathf.Clamp01(after/path.Time) : 0;
            // Small movements change the contact without continually postponing it.
            if (path.Time<=after) FlightTicks=elapsed+1;
            // One that has turned away keeps its speed. How far its end is from the launcher says nothing any more.
            else if (pace>0) FlightTicks=elapsed+Mathf.Max(1,Mathf.Min(Mathf.RoundToInt((path.Time-after)/pace),HistoryTicks-10-elapsed));
            else if (source.Strike!=strike || !Hit || transferred)
                FlightTicks=Mathf.Max(elapsed+1,Duration(Weapon,Caliber,Vector3.Distance(Muzzle,Impact),HistoryTicks-10,MissileTicksAt150));
        }

        // Only the launch direction survives. No plate position, normal, handle or impact cue.
        internal Shot(in Shot launch,Vector3 aim) : this(launch.Muzzle,launch.Muzzle+(aim-launch.Muzzle).normalized,
            launch.Side,launch.Tick,false,launch.Seen,launch.Weapon,Strike.Pass,launch.Shooter,launch.Sniper,
            blastRound:launch.BlastRound,slot:launch.Slot,mount:launch.Mount,caliber:launch.Caliber,tubeIndex:launch.TubeIndex,offsetMs:launch.OffsetMs,
            missileTicksAt150:launch.MissileTicksAt150,launcher:launch.Launcher)
        {
            Charge=launch.Charge;
            HistoryTicks=launch.HistoryTicks;
            DepartureOnly=true;
        }

        // Reuse the physical flight clock even if this viewer missed the previous contact.
        internal Shot(in Shot flight,in Shot launch,int vehicle)
            : this(flight,launch.Seen,launch.Shooter,vehicle) { }

        internal Shot(in Shot flight,bool seen,int shooter,int vehicle)
        {
            this=flight;
            Seen=seen;
            Shooter=shooter;
            StruckVehicle=vehicle;
        }

        // An unseen launch has no rig or trajectory. Keep the event clock
        // and any witnessed impact, even after a moving plate changes the hit.
        internal Shot(in Shot report)
        {
            this=report;
            // Even a pass carries the incoming direction before both endpoints are erased.
            var incoming=(report.Muzzle-report.Impact).Ground();
            if (incoming!=Vector2.zero) HeardFrom=(byte)(1+Group.Octant(incoming));
            AirDefence=false;
            Muzzle=Impact=report.DepartureOnly ? default : report.Impact;
            Caliber=damage=MissileTicksAt150=0;
            Launcher=null;
            Shooter=Slot=-1;
            Mount=VehicleMount.Main;
            tube=0;
            Deflection=default;
            DeflectionStopped=false;
            Bend=default;
            Restart=0;
            Progress=0;
        }

        internal Shot(in Shot shot,bool dud)
        {
            this=shot;
            Dud=dud;
            Hit=false;
        }

        internal Shot(in Shot shot,Vector3 deflection,bool stopped)
        {
            this=shot;
            Hit=false;
            Charge=null; // A spent round cannot also burst at the first contact.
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

    public readonly struct Grenade : System.IEquatable<Grenade>
    {
        // Art/rig.py raises the throwing hand over the first 40% of the clip. The delay runs from there.
        public const int Gesture=20, WindUp=Gesture*2/5, Fuse=(int)(Laws.FuseSeconds*Production.TicksPerSecond), Life=WindUp+Fuse;
        internal const int RetentionTicks=50;
        internal const float Radius=.06f;

        // One stretch of free fall or of rolling, from so many ticks after the release.
        internal readonly struct Leg
        {
            internal readonly float Start;
            internal readonly Vector3 From, Speed, Pull;

            internal Leg(float start,Vector3 from,Vector3 speed=default,Vector3 pull=default)
            {
                Start=start; From=from; Speed=speed; Pull=pull;
            }

            internal Vector3 At(float after) => From+Speed*Seconds(after)+Pull*(.5f*Seconds(after)*Seconds(after));
            internal Vector3 SpeedAt(float after) => Speed+Pull*Seconds(after);
            float Seconds(float after) => (after-Start)*Skirmish.Step;
        }

        // Where it leaves the hand, and where it lies or goes off in the air.
        public readonly Vector3 From, Landing;
        public readonly int Side, Tick;
        internal readonly int Release;
        // Whose it is. An enemy who only saw it land can't tell.
        readonly int thrower;
        internal int ThrowerKey => Side==0 ? -1 : thrower;
        [LanLocal("Picture and sound of an already resolved burst")] internal readonly BattleCause Cause;
        internal bool HeavyGround => Cause is BattleCause.ATMine or BattleCause.IED;
        internal bool Same(in Grenade other) => Tick==other.Tick && thrower==other.thrower && Cause==other.Cause;
        // The same flight, whichever game worked it out.
        public bool Equals(Grenade other) => Same(other) && Side==other.Side && Release==other.Release && touch==other.touch &&
            rest==other.rest && From.Equals(other.From) && Landing.Equals(other.Landing);
        // One-based within each bank. Negative on the left, zero for a hand throw.
        internal readonly int SmokeTube;
        internal readonly bool AutomaticScreen;
        internal readonly int SupportStage;
        readonly Leg[] legs;
        // Ticks after the release until it first touches something, and until it lies still.
        readonly float touch,rest;
        public int Explosion => Release+Fuse;
        internal int Lands => Release+Mathf.CeilToInt(touch);
        internal float Still => Release+rest;
        internal Vector3 LaunchDirection => legs[0].Speed.normalized;

        // One that lies there, or an order to throw.
        internal Grenade(Vector3 from,Vector3 landing,int side,int tick,int throwerKey=-1,int smokeTube=0,bool automaticScreen=false,int react=0) : this()
        {
            From=from; Landing=landing; Side=side; Tick=tick;
            Cause=BattleCause.Grenade;
            Release=tick+react+WindUp;
            thrower=throwerKey;
            SmokeTube=smokeTube;
            AutomaticScreen=automaticScreen;
        }

        // Only the effect and its position are public. There is no thrower or visible flight.
        internal Grenade(Vector3 at,int explosion,BattleCause cause) : this(at,at,0,explosion-Life) => Cause=cause;

        internal Grenade(in Grenade round,Leg[] legs,float touch,int stage)
        {
            this=round;
            this.legs=legs;
            this.touch=touch;
            rest=legs[^1].Start;
            SupportStage=stage;
            From=legs[0].From;
            Landing=legs[^1].At(Fuse);
        }

        Grenade(in Grenade round,int release,int side,Vector3 from)
        {
            this=round;
            Release=release; Side=side; From=from;
        }

        // It leaves the hand of somebody who is hit before he was done.
        internal Grenade Dropped(int release) => new(this,release,Side,From);

        // The enemy sees it from where it comes down.
        internal Grenade Seen() => new(this,Release,0,At(Lands));
        internal bool Shown(float tick) => tick>=(Side==0 ? Lands : Release);

        internal bool Touched(float after) => legs!=null && after>=touch;

        internal void Flown(float after,List<Leg> into)
        {
            if (legs!=null) foreach (var leg in legs) if (leg.Start<after) into.Add(leg);
        }

        int LegAt(float after)
        {
            int i=legs.Length-1;
            while (i>0 && legs[i].Start>after) i--;
            return i;
        }

        public Vector3 At(float tick)
        {
            if (legs==null) return tick<Release ? From : Landing;
            float after=Mathf.Clamp(tick-Release,0,Fuse);
            return legs[LegAt(after)].At(after);
        }

        internal Vector3 SpeedAt(float tick)
        {
            float after=Mathf.Clamp(tick-Release,0,Fuse);
            return legs[LegAt(after)].SpeedAt(after);
        }
    }

    public readonly struct VisibleEnemy
    {
        public readonly int Key, Side;
        internal readonly int Slot, SeenAt;
        internal readonly bool LauncherWarning;
        readonly int orderId;
        internal Profile Stats => Profile.Orders[orderId];
        public readonly Role Role;
        public readonly Motion Motion;
        internal readonly VehicleSpec Vehicle;
        // Somebody saw the hull being lost, not just the wreck afterwards.
        internal bool Witnessed => Motion.Dead && Motion.DamageTick==SeenAt;

        internal VisibleEnemy(Person p,float fraction,int tick,int viewer=0,int? seenAt=null)
        {
            Key=p.Key; Side=p.Team.Side; Role=p.Team.Role; Slot=p.Slot; orderId=p.Member.OrderId; SeenAt=seenAt??tick;
            Vehicle=p.Team.Vehicle;
            LauncherWarning=viewer!=0 && p.PreparingAttack(tick) && !p.Target.Team.Hostile(viewer);
            Motion=new Motion(p,fraction,tick,forView:true);
        }
    }

    // The same aperture, silhouette and contrast serve personal and shared reports.
    internal readonly struct Look
    {
        public readonly Vector2 Eye;
        public readonly float Radius;
        internal readonly Vector2 Recon;
        internal const float ReleaseMargin=.06f, Close=12, CloseSquared=Close*Close;
        internal readonly Person Observer;
        readonly Structure window;
        readonly int tick;
        readonly bool overall;
        readonly float horizon;
        readonly Sighting.Snapshot cue;
        readonly Laws.Optic optic;
        // How far these eyes find anything on the ground, and the same for what flies.
        internal float SkyRadius => Mathf.Min(horizon,SearchRadius*Laws.SkyShare);
        internal float SearchRadius => Mathf.Min(horizon,(cue==null ? Radius : Mathf.Max(Radius,InfantryKit.GunSight.Clear))*Laws.VehicleScale);

        public Look(Person p,int tick,bool overall=false) : this(p,tick,overall,null) { }

        Look(Person p,int tick,bool overall,Vector2? at)
        {
            Observer=p;
            this.tick=tick;
            this.overall=overall;
            horizon=p.Team.Field.WeatherAt(tick).Sight;
            window=!at.HasValue && p.Inside ? p.Building : null;
            Eye=at ?? p.Aperture;
            Recon=p.Member.Recon ? p.ReconDirection(tick) : default;
            optic=p.Instrument(window);
            Radius=Recon.sqrMagnitude>0 ? Person.ReconRange : optic.Clear;
            cue=!overall && p.SquadGunner && p.SharedReport is { } report && tick-report.Value.At<Person.ContactMemory
                ? report : null;
        }

        // The same pair of eyes at another spot on the ground.
        internal Look(Person p,int tick,Vector2 at) : this(p,tick,true,at) { }

        internal enum Obstruction : byte { Clear, Range, Window, Building, Ground, Cover, Smoke }

        // A report carries a class and an opening, but no live posture.
        internal static float ReportReach(float clear,bool human,Structure room,int post,bool airborne=false) =>
            clear*(human ? Mathf.Sqrt(Laws.Opening(room,post)) : airborne ? Laws.VehicleScale*Laws.SkyShare : Laws.VehicleScale);

        // A move ends a scout's sector watch. Only the destination, the issued kit
        // and the player's survey go into the forecast, never a live observer.
        internal readonly struct Preview
        {
            readonly Battlefield map;
            readonly Battlefield.SurveyMask survey;
            readonly Structure room;
            readonly int post;
            readonly bool human;
            internal readonly Vector2 Eye;
            internal readonly float Height, Radius;
            // A missile team is asked about the sky: how far its launcher reaches, and zero for the man beside it.
            readonly float? sky;

            internal Preview(Battlefield map,Battlefield.SurveyMask survey,Group unit,in Place place,Structure house,Vector2 facing)
            {
                this.map=map;
                this.survey=survey ?? throw new System.ArgumentNullException(nameof(survey));
                human=unit.Stats.Human;
                post=place.Post;
                room=post<0 ? null : house;
                Eye=room==null ? place.At : room.Window(post);
                Height=room!=null ? PortLevel(room,post) : human ?
                    Person.WatchHeight(map,survey,Eye,facing,unit.Stats.Eye) : unit.Stats.Eye;
                int tick=map.Routes.Game?.Ticks ?? 0;
                Radius=map.SightLimit(tick,Person.Instrument(unit.Stats,unit.Equipment,unit.Member(place.Slot).Family,room!=null,
                    room?.GunPost(post)==true).Reach(map.SightShare(tick),
                        InfantryKit.For(unit.Equipment).Night(unit.Stats,place.Slot)));
                sky=!unit.Stats.AirLauncher ? null : unit.Member(place.Slot).AirLauncher ? unit.ATWeapon.Range : 0;
            }

            // A man standing there. For a missile team, a helicopter flying over it as low as its pilot may.
            internal Obstruction Sight(Vector2 point,out Structure blocker)
            {
                if (sky is not float range) return Sight(point,Profile.Roster[(int)Role.Line].Eye,null,-1,Radius,out blocker);
                var craft=Profile.Roster[(int)Role.Apache];
                return Sight(point,map.RotorClearance(point,craft.VehicleFor(Faction.Union).Airframe.Radius)-map.SightBase(point,null,survey)+craft.Eye,
                    null,-1,Mathf.Min(range,ReportReach(Radius,false,null,-1,airborne:true)),out blocker);
            }

            internal Obstruction Sight(in Sighting report,out Structure blocker)
            {
                var point=report.Position;
                var into=report.Post<0 ? null : map.StructureAt(point,0);
                if (report.Post>=0 && (into==null || Commander.ReportedWindow(into,report)<0))
                {
                    blocker=into;
                    return Obstruction.Window;
                }
                float height=(room==null ? report.Stats.Eye : Skirmish.BodyHeight(map,point,report.Stats.Human,Stance.Stand))+
                    report.FlightHeight;
                return Sight(into==null ? point : into.Window(report.Post),height,into,report.Post,
                    ReportReach(Radius,report.Stats.Human,into,report.Post,report.Airborne),out blocker);
            }

            Obstruction Sight(Vector2 point,float height,Structure into,int other,float reach,out Structure blocker)
            {
                blocker=null;
                reach=map.SightLimit(map.Routes.Game?.Ticks ?? 0,reach);
                if (!InReach((point-Eye).sqrMagnitude,reach)) return Obstruction.Range;
                bool clear=room!=null ? Through(map,room,post,point,height,into,other,reach:reach,survey:survey) :
                    GroundView(map,Eye,into==null ? Height : Skirmish.BodyHeight(map,Eye,human,Stance.Stand),
                        point,height,into,other,survey,true,reach);
                if (clear) return Obstruction.Clear;
                blocker=survey.LastBlock.building;
                return survey.LastBlock.reason;
            }
        }

        // Binoculars only cover the ordered sector.
        Laws.Optic Toward(Vector2 delta) => Recon.sqrMagnitude>0 &&
            Vector2.Dot(Recon,delta)>=Person.ReconCos*delta.magnitude ? InfantryKit.Binoculars : optic;

        internal static bool InReach(float distanceSquared,float reach) => distanceSquared<=reach*reach;
        internal static bool InReach(float distanceSquared,float reach,Structure into,int post=-1) =>
            distanceSquared<=reach*reach*Laws.Opening(into,post);

        internal bool TryWitness(Battlefield map,Person enemy,ref Person.SightMemory sight,Vector2 point,ref float? exposure)
        {
            if (Observer==sight.LiveWitness) return false;
            // FindWitness already tested the only observer with a release margin.
            var delta=point-Eye;
            float d=delta.sqrMagnitude;
            if (d>Laws.Square(enemy.Airborne ? SkyRadius : SearchRadius)) return false;
            exposure??=Laws.Silhouette(enemy,tick);
            float reach=Recognise(enemy,delta,d,exposure.Value,false);
            if (d>reach*reach || !TraceSubject(map,enemy,point,out _,reach)) return false;
            sight.Witness=Observer;
            return true;
        }

        public bool Sees(Battlefield map,Person p,bool retainWitness=true) =>
            Spot(map,p,p.Aperture,retainWitness,out bool blocked) && !blocked;

        // The squad knows its own outdoor positions even through smoke.
        internal bool KnowsLane(Battlefield map,Person p) =>
            p.Team==Observer.Team && !p.Inside || Sees(map,p,retainWitness:false);

        // No sight into the hallway. A brief duck can preserve a lock on
        // the same opening, but cannot expose anyone new to the camera.
        // Up on a flat roof there is nothing between him and them but the parapet.
        internal static bool Hidden(Person p,bool tracking=false) => p.Aboard || (p.Inside && !p.AtPost && !p.OnDeck
            ? !p.CrossingDoor || p.Building.Contains(p.Position) : p.Ducked && !p.OnDeck && (!tracking || !p.Inside));

        bool Spot(Battlefield map,Person p,Vector2 point,bool retainWitness,out bool blocked)
        {
            blocked=false;
            if (Observer.Meets(p)) return p.Building.InSight(map,Observer,p);
            bool tracking=!overall && p==Observer.Target && tick<Observer.LookUntil;
            if (Hidden(p,tracking)) return false;
            // A doorway crossing uses ordinary point sight, even for a tracked contact.
            bool doorway=p.Inside && !p.AtPost && !p.OnDeck;
            var delta=point-Eye;
            float d=delta.sqrMagnitude;
            // A lookout dipping below his sill can keep an unchanged contact between glances.
            // Never acquire one this way or follow movement. The ray and light still have to pass.
            bool remembered=overall && retainWitness && Observer.Ducked && Observer.WatchingPost && !Observer.Pinned &&
                Observer.Seen is Sighting seen && seen.Key==p.Key && tick-seen.At<Person.ContactMemory &&
                seen.Position.Equals(p.Position) && seen.Post==p.ReportedPost && Observer==p.SightFor(Observer.Team.Side).LiveWitness;
            if (!remembered && !InArc(delta,d,tracking && !doorway)) return false;
            float reach=Recognise(p,delta,d,Laws.Silhouette(p,tick),tracking);
            if (d>reach*reach)
            {
                if (d>horizon*horizon || doorway || !retainWitness) return false;
                bool following=overall ? Observer==p.SightFor(Observer.Team.Side).Witness :
                    Observer.Seen is Sighting last && last.Key==p.Key && tick-last.At<Person.ContactMemory &&
                    (last.Position-p.Position).sqrMagnitude<64;
                if (!tracking && !following) return false;
                float full=Toward(delta).Reach(p.LightShare(tick),Observer.NightSight);
                reach=Mathf.Lerp(reach,full,tracking ? 1 : .75f)+ReleaseMargin*full;
                if (d>reach*reach) return false;
            }
            return TraceSubject(map,p,point,out blocked,reach);
        }

        bool TraceSubject(Battlefield map,Person p,Vector2 point,out bool blocked,float reach)
        {
            blocked=false;
            var into=p.AtPost || p.OnDeck ? p.Building : null;
            float height=p.EyeHeight(map,tick,target:true)+p.Lift;
            if (p.Inside && into==null) return TracePoint(map,point,height,null,-1,null,out _,reach:reach);
            if (window==null && into==null)
                return map.ClearGroundSight(Eye,Observer.EyeHeight(map,tick),Observer.SightGround(map,Eye),
                    point,height,p.SightGround(map,point),ref Person.SightBlocker(Observer,p),
                    !Eye.Equals(Observer.Previous) || !point.Equals(p.Previous),reach);
            var launch=!overall && window!=null ? LaunchAt(Observer,p.Team.Stats,p.Facing) : null;
            return TracePoint(map,point,height,into,p.Post,launch,out blocked,target:p,reach:reach);
        }

        internal static (Role role,Vector2 facing)? LaunchAt(Person watcher,Profile stats,Vector2 facing) =>
            watcher.ServesLauncher && stats is { Human:false } ? (stats.Family,facing) : null;

        // Only live fire control checks moving plates. Sight and reports remain independent.
        // A visible contact can warrant a report even when the weapon
        // cannot clear the sill. Keep both results from the same look.
        internal bool Spot(Battlefield map,Person p,Vector2 point,out bool blocked,Skirmish game=null)
        {
            if (!Spot(map,p,point,true,out blocked)) return false;
            if (!blocked && game!=null && !Observer.Ducked && !p.Ducked &&
                window?.HasFixedGun==true && (Observer.Gunner || Observer.Launcher && !p.Team.Stats.Human))
                blocked=game.MountBlocked(Observer,p);
            return true;
        }

        // From how far he makes him out where he is, on his feet or as somebody who sneaks up on him.
        internal float Finds(Person p,bool low)
        {
            var delta=p.Aperture-Eye;
            float cover=p.Sheltered ? Laws.HalfContrast : 1;
            return Recognise(p,delta,delta.sqrMagnitude,low ? Laws.OnKnee*cover : cover,false,sneaks:low);
        }

        internal float Recognise(Person p,Vector2 delta,float d,float share,bool tracking,bool search=false,bool? sneaks=null)
        {
            var glass=Toward(delta);
            if (tracking && Observer.SquadGunner || cue!=null && cue.Value.Key==p.Key &&
                cue.Value.Post==p.ReportedPost && (cue.Value.Position-p.Position).sqrMagnitude<64)
                glass=InfantryKit.GunSight;
            float light=p.LightShare(tick);
            var aid=Observer.NightSight;
            bool thermal=glass.Thermal || aid==NightAid.Thermal && glass.Clear*light<=Laws.Eye.Clear;
            if (p.Team.Stats.Human && !thermal && d>CloseSquared && (sneaks ?? p.Team.Quietly && p.Stance!=Stance.Stand && !p.Exposed && p.Sneaking(tick)) &&
                !(p.AtPost && p.Building.IsRoof(p.Post)) && p.Team.Hostile(Observer.Team))
                share*=Laws.Camouflage(p,Observer.TurretFacing!=Vector2.zero ? Observer.TurretFacing : Observer.Facing,
                    delta,Mathf.Sqrt(d));
            float reach=glass.RangeTo(p,delta,d,share,light,aid);
            // The rifle scope helps search within the detected field. A helmet tube cannot magnify it.
            if (search && glass==Laws.Eye && Observer.Team.Stats.Human && Observer.Issue.RiflePower>1)
                reach=Mathf.Max(reach,glass.RangeTo(p,delta,d,share,light)*Observer.Issue.RiflePower);
            return Mathf.Min(horizon,reach);
        }

        internal float SurveyReach(Vector2 point) =>
            Mathf.Min(horizon,Toward(point-Eye).Reach(Observer.Team.Field.SightShare(tick),Observer.NightSight));

        public bool Sees(Battlefield map,Vector2 point,float height,Structure into=null,Battlefield.SurveyMask survey=null) =>
            InSurvey(point,into) && TracePoint(map,point,height,into,-1,null,out _,survey,reach:SurveyReach(point));

        // For what he has in sight already, whichever way he walks: nothing comes between them there either. What flies stays level.
        internal bool Clear(Battlefield map,Person p,Vector2 point) =>
            map.ClearGroundSight(Eye,Observer.EyeHeight(map,tick),Observer.SightGround(map,Eye),point,
                p.EyeHeight(map,tick,target:true)+p.Lift,p.SightGround(map,p.Airborne ? p.Position : point));

        // Smoke hides a known patch or window. It doesn't stop the fire already laid on it.
        internal bool Reaches(Battlefield map,Vector2 point,float height,Structure into=null,int post=-1,
            Battlefield.SurveyMask survey=null) =>
            // Suppression tests the lane he can get by rising to one knee, before he rises.
            InSurvey(point) && (Observer.CanKneel(tick) ?
                GroundView(map,Eye,Laws.KneelingEye+map.BoardLift(Eye),point,height,into,post,survey,false,0) :
                TracePoint(map,point,height,into,post,null,out _,survey,smoke:false));

        // He would see whoever was reported there. A window hides the room from outside, and one storey hides another.
        internal bool Covers(Battlefield map,in Sighting report) => report.Post<0 ?
            Sees(map,report.Position,report.Stats.Eye+report.FlightHeight) :
            window!=null && window==map.StructureAt(report.Position) && window.HasPort(report.Post) &&
            window.Storey(Observer.Post)==window.Storey(report.Post);

        internal bool InSurvey(Vector2 point,Structure into=null)
        {
            var delta=point-Eye;
            float d=delta.sqrMagnitude;
            return InReach(d,SurveyReach(point),into) && InArc(delta,d,false) &&
                (into==null || Vector2.Dot(point-into.Center,delta)<0);
        }

        bool InArc(Vector2 delta,float d,bool tracking)
        {
            if (window!=null && !Observer.WatchingPost) return false;
            if (Observer.Ducked && (overall || !tracking || Observer.Pinned)) return false;
            // Foot travel and attention can diverge while sidestepping or backing
            // away. Only a known contact can use the last observed bearing.
            if (!overall && window==null && d>CloseSquared && !Observer.Team.Stats.DirectArmor && !Observer.Team.Armored)
            {
                float forward=Vector2.Dot(Observer.Facing,delta);
                if (forward<0 && forward<-.18f*Mathf.Sqrt(d) &&
                    (!tracking || Vector2.Dot(Observer.LookFacing,delta)<=0)) return false;
            }
            return true;
        }

        bool TracePoint(Battlefield map,Vector2 point,float height,Structure into,int post,
            (Role role,Vector2 facing)? launch,out bool blocked,Battlefield.SurveyMask survey=null,Person target=null,bool smoke=true,float reach=0)
        {
            blocked=false;
            if (window!=null) return Trace(map,window,Observer.Post,point,height,into,post,launch,0,out blocked,
                !overall && Observer.MountedNest!=null,survey,target,smoke,reach);
            return GroundView(map,Eye,Observer.EyeHeight(map,tick),
                point,height,into,post,survey,smoke,reach,target?.Stance ?? Stance.Crouch);
        }

        internal static bool GroundView(Battlefield map,Vector2 eye,float eyeHeight,Vector2 point,float height,Structure into,int post,
            Battlefield.SurveyMask survey,bool smoke,float reach,Stance stance=Stance.Crouch,bool search=false)
        {
            if (into!=null && post>=0)
                return Through(map,into,post,eye,eyeHeight,smoke:smoke,reach:reach,survey:survey,stance:stance,outside:true);
            return map.ClearSight(eye,eyeHeight,point,height+(into?.Floor ?? 0),null,into,survey,smoke,reach,search);
        }

        // Terrain exempts endpoint buildings. Trace their shells from the
        // inset position. Public planning uses static terrain without smoke.
        internal static bool Through(Battlefield map,Structure room,int post,Vector2 point,float height,
            Structure into=null,int other=-1,(Role role,Vector2 facing)? launch=null,float planning=0,bool fixedGun=false,bool smoke=true,float reach=0,
            Battlefield.SurveyMask survey=null,Stance? stance=null,bool outside=false) =>
            Trace(map,room,post,point,height,into,other,launch,planning,out bool blocked,fixedGun,survey,smoke:smoke,reach:reach,
                stance:stance,outside:outside) && !blocked;

        // Whoever is up there gets up if that is what it takes to see the place.
        static bool Trace(Battlefield map,Structure room,int post,Vector2 point,float height,
            Structure into,int other,(Role role,Vector2 facing)? launch,float planning,out bool blocked,bool fixedGun=false,
            Battlefield.SurveyMask survey=null,Person target=null,bool smoke=true,float reach=0,Stance? stance=null,bool outside=false)
        {
            bool roof=stance==null && room.IsRoof(post);
            return Lane(map,room,post,point,height,into,other,launch,planning,out blocked,fixedGun,survey,target,smoke,reach,stance ?? Stance.Crouch,outside) && !(roof && blocked) ||
                roof && Lane(map,room,post,point,height,into,other,launch,planning,out blocked,fixedGun,survey,target,smoke,reach,Stance.Stand,outside);
        }

        internal static float PortLevel(Structure room,int post) => room.Floor+room.Storey(post)+room.PortHeight(post);

        static bool Lane(Battlefield map,Structure room,int post,Vector2 point,float height,
            Structure into,int other,(Role role,Vector2 facing)? launch,float planning,out bool blocked,bool fixedGun,
            Battlefield.SurveyMask survey,Person target,bool smoke,float reach,Stance stance,bool outside)
        {
            blocked=false;
            bool Closed(Structure wall) => survey?.Reject(Obstruction.Window,wall) ?? false;
            if (!room.HasPort(post)) return Closed(room);
            var start=room.PortOrigin(post);
            bool opening=into!=null && other>=0;
            if (opening)
            {
                if (!into.Faces(other,start,survey!=null)) return Closed(into);
                point=into.PortOrigin(other);
                height=into.PortHeight(other,target?.Stance ?? Stance.Crouch)+into.Storey(other);
            }
            if (!room.Faces(post,point,survey!=null)) return Closed(room);
            if (map==null) return planning>0;
            height+=into?.Floor ?? 0;
            float eye=room.Floor+room.Storey(post)+room.PortHeight(post,stance);
            bool clear=planning>0 ? map.ClearView(start,eye,point,height,planning,OnMap(room),OnMap(into),survey) :
                map.ClearSight(start,eye,point,height,room,into,survey,smoke,reach,eyeAtB:outside);
            if (!clear) return false;
            var a=start.World(map.SightBase(start,room,survey)+eye);
            var b=point.World(map.SightBase(point,into,survey)+height);
            Structure Obstructed(Vector3 from) => ShotPath.Crosses(map,room,from,b) ? room :
                opening && ShotPath.Crosses(map,into,from,b) ? into : null;
            if (Obstructed(a) is { } wall) return Closed(wall);
            // A flank guard can see past the bags while the shared barrel points back through them.
            if (fixedGun && room.Nest) blocked=Obstructed(room.NestMuzzle.World(a.y))!=null;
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
            Team.Vehicle.Plates?.Reach ?? Routes.WreckSize(Team).magnitude;
        internal int DamageTick = -1;
        internal int InterceptTick = -1;
        internal Vector2 InterceptFrom;
        // The killing hit came through the side or the roof of a hull with rounds still in it. Wreck
        // appearance only, including first sight after the hit.
        internal bool LoadedSideLoss;
        internal bool Loaded => Ammo>0 && Team.Role is Role.Tank or Role.IFV;
        internal int PendingArmorDamage;
        internal bool LethalHitPending => PendingArmorDamage>0 && Injuries+PendingArmorDamage>=Team.Durability;
        internal int ThreatenedKey=-1, ThreatUntil;
        internal const int ThreatMemory=180;
        internal Weapon ImpactWeapon;
        internal const int PressureMemory=66;
        internal int FlinchTick = -1000, LastImpact = -1000, StartleTick = -1000;
        // Cosmetic directions sampled on a direct observation or a gesture.
        // Neither the renderer nor a missed observation follows a live actor.
        internal const int ScanInterval=6, ContactInterval=ScanInterval*2, ContactMemory=ContactInterval*2;

        // Pressure can bring a look forward. Return to the original turn afterwards
        // so people who reacted together don't keep looking up together.
        internal int NextTurn(int tick)
        {
            int interval=Target!=null ? ContactInterval : ScanInterval, wait=(ScanTurn+2-tick)%interval;
            return tick+(wait>0 ? wait : wait+interval);
        }

        internal const int FireGestureTicks=12, FlashMemory=40;
        internal Vector2 LookFacing, ShotFacing;
        internal int LookUntil;
        [LanState]
        internal struct SightMemory
        {
            [LanLocal("A camera preview may change the current witness")] internal Person Witness;
            internal Person LiveWitness;
            internal int NextLook;

            internal readonly void State(ref Skirmish.LanHash h)
            {
                h.Add(LiveWitness?.Key ?? -1);
                h.Add(NextLook);
            }
        }

        // One slot per opposing army in match order, skipping our own.
        SightMemory firstSight, secondSight, thirdSight;
        internal static int SightSlot(int viewer,int owner)
        {
            int i=MatchRules.IndexOf(viewer);
            return i>MatchRules.IndexOf(owner) ? i-1 : i;
        }

        internal ref SightMemory SightFor(int side) => ref SightAt(SightSlot(side,Team.Side));
        internal ref SightMemory SightAt(int i) =>
            ref (i==0 ? ref firstSight : ref (i==1 ? ref secondSight : ref thirdSight));

        public Stance Stance;
        public int FireUntil, ThrowUntil, DiveUntil, NextThrow, Grenades, NextRound, Burst, Bleeding;
        internal int RevealUntil;
        bool RecentBurst(int tick)
        {
            int fired=Mathf.Max(FireUntil,MortarFireUntil);
            return fired>0 && tick<fired+FlashMemory;
        }
        internal bool RecentlyFired(int tick) => RecentBurst(tick) || tick<RevealUntil;

        // The pause between two bursts is still a fight.
        internal bool InAction(int tick) => Mobile && RecentBurst(tick);
        internal bool Reloading(int tick) => Mobile && (Feed.ReloadUntil>tick ||
            ChangingTube || BringingTube && Team.People[0].Paired ||
            Team.Role is Role.Tank or Role.SPG9 && FireUntil>0 && tick>=FireUntil && tick<NextRound);

        internal bool ThrowInterrupted;
        internal bool ThrowingAt(int tick) => tick>=ThrowUntil-Grenade.Gesture && tick<ThrowUntil && !ThrowInterrupted && Mobile &&
            tick>=DiveUntil && (!Inside || AtPost || Fighting);
        internal const int BurstInterval=3;
        const int DumpReserve=6;
        internal Magazine PersonalFeed, PostBelt;
        internal ref Magazine Feed => ref (Emplacement is { } mount ? ref mount.GunBelt :
            ref (Gunner ? ref PostBelt : ref PersonalFeed));

        internal InfantryKit Issue => InfantryKit.For(Team.Equipment);
        internal SmallArm PersonalWeapon => Issue.Weapon(Team.Role,MemberRole,Slot);
        (int capacity,int swap) PersonalMagazine(int stock) =>
            Team.Stats.MountedGun ? Team.Vehicle.Gun.Feed : PersonalWeapon.Feed(stock);

        // For the view: how far a change of magazine or belt has come, in seconds.
        internal (float age,float span,bool belt) Reloading(float tick,bool discard=false)
        {
            if (Launcher)
            {
                int span=ChangeTicks;
                // An empty team has no next round. The owner still sees the
                // removal half of the same stroke, timed from release of the sight.
                if (discard && FireUntil>0 && tick>=fallBackAt && tick-fallBackAt<span*.5f)
                    return ((tick-fallBackAt)*Skirmish.Step,span*Skirmish.Step,false);
                float age=span-(NextRound-tick);
                if (!ChangingTube || age<0 || tick>=NextRound) return default;
                return (age*Skirmish.Step,span*Skirmish.Step,false);
            }
            ref readonly var feed=ref Feed;
            if (feed.ReloadUntil<=tick || feed.ReloadCapacity==0) return default;
            int swap=Team.Stats.MountedGun ? Team.Vehicle.Gun.Feed.swap : FireClock.Feed(feed.ReloadCapacity).swap;
            int duration=swap+feed.Service;
            return (Mathf.Max(0,tick-(feed.ReloadUntil-duration))*Skirmish.Step,duration*Skirmish.Step,feed.Belt);
        }

        internal void AdvanceReload(int tick)
        {
            // A deliberate gap between aimed shots can outlast the firing gesture.
            if (Burst>0 && tick>=FireUntil && tick>NextRound) BreakBurst(tick);
            if (PersonalFeed.ReloadUntil!=0 || PersonalFeed.Loaded>Ammo || Member.FootMortar && Ammo==0)
                PersonalFeed.Advance(tick,Ammo,PersonalMagazine(Ammo));
            if (PostBelt.ReloadUntil!=0 || PostBelt.Loaded>Ammo) PostBelt.Advance(tick,Ammo,Magazine.Size(MemberRole,true));
            if (Emplacement is { } mount && mount.GunBelt.ReloadUntil!=0)
                mount.GunBelt.Advance(tick,mount.GunStock,Magazine.Size(MemberRole,true));
        }

        static float SingleRange(bool careful) => RifleRange*(careful ? .4f : .5f);

        static FireMode AimedMode(Weapon weapon,float distance,bool careful)
        {
            if (weapon==Weapon.Machinegun) return FireMode.Measured;
            if (distance<18) return weapon==Weapon.Marksman ? FireMode.FollowUp : FireMode.Dump;
            return weapon!=Weapon.Marksman && distance>SingleRange(careful) ? FireMode.Single : FireMode.Measured;
        }

        static FireClass Kind(Role team,Weapon weapon,bool onGun) => onGun ? FireClass.Medium :
            weapon==Weapon.Machinegun ? team==Role.Line ? FireClass.Squad : FireClass.Medium :
            weapon==Weapon.Marksman ? FireClass.Marksman : FireClass.Rifle;

        internal static FireClock AimedString(Role team,Role member,float distance,bool onGun=false)
        {
            var weapon=onGun ? Weapon.Machinegun : Profile.Find(member)?.HandWeapon ?? Weapon.Rifle;
            return FireClock.For(Kind(team,weapon,onGun),AimedMode(weapon,distance,false),steady:true);
        }

        internal static float Sustained(Role team,Role member,int slot,Faction issue,float distance,bool onGun=false)
        {
            var kit=InfantryKit.For(issue);
            var weapon=Profile.Find(member)?.HandWeapon ?? Weapon.Rifle;
            if (weapon==Weapon.Launcher) return LauncherSpec.For(issue,member).Sustained;
            var clock=AimedString(team,member,distance,onGun);
            if (onGun) return clock.Sustained(Magazine.Size(member,true),750);
            var arm=kit.Weapon(team,member,slot);
            var feed=arm.Feed(int.MaxValue);
            if (AimedMode(weapon,distance,false)==FireMode.Dump)
            {
                int pulls=feed.capacity/clock.Burst, rounds=pulls*clock.Burst;
                int ticks=clock.Period(rounds-pulls)+(pulls-1)*FireGestureTicks+feed.swap;
                return rounds/(ticks*Skirmish.Step);
            }
            return clock.Sustained(feed,weapon==Weapon.Machinegun ? arm.Rpm : 0);
        }

        // He has somebody in front of his rifle and isn't steady on him yet.
        internal bool StillLaying(int tick) => Target is { Ducked:false } && CanShoot && HasRound && !InPassage &&
            (steadyTicks<MinimumAim || !Ready(tick) || SettlingOnMarch((Target.Aperture-Aperture).sqrMagnitude));

        internal bool SettlingOnMarch(float distanceSquared) =>
            steadyTicks<ContactInterval && Member.Sidearm.Family is Role.Line or Role.Engineer && !Gunner && !Pinned && ActiveBurst==0 &&
            distanceSquared>Laws.Square(SingleRange(Temper==Disposition.Careful)) && Walking && Duty==Duty.Moving && OnMarch;

        FireMode SelectFire(Person enemy,int tick,float distance,bool gun,bool suppressing,int stock)
        {
            if (suppressing) return FireMode.Suppress;
            if (gun || enemy==null) return FireMode.Measured; // A gun aimed at a point has no target to read.
            bool moving=enemy.Velocity.sqrMagnitude>.25f;
            if (stock<Refill) return FireMode.Single;
            bool careful=Temper==Disposition.Careful;
            var aimed=AimedMode(Member.Sidearm.HandWeapon,distance,careful);
            if (aimed!=FireMode.Measured || Member.Sidearm.HandWeapon==Weapon.Marksman) return aimed;
            bool covered=enemy.AtPost || enemy.InTrench || enemy.Sheltered || enemy.Stance==Stance.Prone;
            bool alarmed=tick<glanceUntil || UnderPressure && !Pinned;
            if (distance<=24 && (alarmed || Temper==Disposition.Impulsive || enemy.InTrench || enemy.AtPost))
                return FireMode.Dump;
            if (covered && (careful || Experience>=Profile.Grades[2].xp))
                return FireMode.Single;
            if (distance<=45 && !careful &&
                (moving || enemy.Exposed || !covered && (enemy.firingAtStart || Temper==Disposition.Impulsive)))
                return FireMode.Rapid;
            return FireMode.Measured;
        }

        const int UrgentRange=25;
        internal int RifleSince=-1;
        internal bool FiringFromCover => Member.Sidearm.Family is Role.Line or Role.Engineer && !Gunner &&
            !Walking && (Inside ? AtPost && (Building.HasSill(Post) ||
                Building.RoofAccess && Building.IsRoof(Post) && Building.Available(Post)) : Sheltered);

        int ShotDelay(FireClock clock,in Magazine feed,int stock,int remaining,float distance,out byte offset)
        {
            int k=feed.Fired-1, count=feed.Fired+remaining;
            offset=0;
            if (feed.Mode==FireMode.Dump) return remaining>0 ? clock.Period(1) : FireGestureTicks;
            int period=clock.Period(count);
            if (count==1) return period;
            if (feed.Mode==FireMode.FollowUp) return remaining>0 ? 5 : period-5;
            if (Team.Stats.MountedGun)
                return Team.Vehicle.Gun.MachineWait(k,remaining>0,period,feed.Mode==FireMode.Suppress &&
                    Team.FireMark is { steady:false },out offset);
            if (UsesMachineGun)
                return FireClock.Wait(Gunner ? 750 : PersonalWeapon.Rpm,k,remaining>0,period,out offset);

            // One pick for the whole string. Split its time between the issued trigger pulls.
            uint pick=unchecked(((uint)CombatTiming*2654435761u+(uint)(stock+feed.Fired)*2246822519u)>>16);
            int rpm=Issue.Rifle.Rpm, pull=Issue.RifleBurst(pick,feed.Mode,distance);
            bool grouped=(RifleSince>=0 || feed.Mode==FireMode.Suppress) && count>=3;
            if (grouped) pull=Mathf.Min(pull,count-1);
            int groups=(count+pull-1)/pull, group=k/pull;
            int gap;
            if (grouped)
            {
                // Observe between sweeps. Complete each string inside the near-fire refresh window.
                int tail=(count-1)%pull*60000/rpm/FireClock.TickMs;
                int span=Mathf.Min(period/2,Laws.RefreshSeconds*Production.TicksPerSecond)-tail;
                gap=group==groups-1 ? period-span : span*(group+1)/(groups-1)-span*group/(groups-1);
            }
            else gap=period*(group+1)/groups-period*group/groups;
            return FireClock.Wait(rpm,k%pull,remaining>0 && (k+1)%pull!=0,gap,out offset);
        }

        // Preview the same trigger pull without starting the reload or firing gesture.
        internal Magazine NextPull(int tick,float distance,Person enemy,bool suppressing,int stock,out int burst)
        {
            var feed=Feed;
            burst=ActiveBurst;
            if (burst==0 || suppressing!=(feed.Mode==FireMode.Suppress))
            {
                feed.Mode=SelectFire(enemy,tick,distance,Team.Stats.MountedGun || UsesMachineGun,suppressing,stock);
                feed.Fired=0;
                if (Emplacement==null) burst=0;
            }
            ++feed.Fired;
            return feed;
        }

        // Somebody who breaks cover or has just turned up gets the longest string.
        bool Pounces(Person enemy,int tick) => enemy!=null ? enemy.Velocity.sqrMagnitude>.25f || tick-readyAt<Skirmish.SearchedInVain :
            Team.SuppressArea==null && tick-Answering(tick)<Skirmish.SearchedInVain;

        // The first hard burst of fire is over: on an area once its order says so, on whoever shot at the crew after as long,
        // and on somebody in view once he is no longer new and stays where he is. From then on the gun makes its load last.
        internal bool Settled(Person enemy,bool suppressing,int tick) =>
            suppressing ? Team.SuppressArea is { } area ? area.steady : (enemy==null || Team.Vehicle!=null) && tick-Answering(tick)>=Skirmish.HardFire :
            !Pounces(enemy,tick);

        // At a few paces nothing is faster than emptying the magazine, so the order to keep heads down keeps to that.
        internal bool Empties(Person enemy,int tick,float distance,int stock) => enemy!=null &&
            SelectFire(enemy,tick,distance,Team.Stats.MountedGun || UsesMachineGun,false,stock)==FireMode.Dump;

        internal FireMode Cycle(int tick,float distance,float roll,Person enemy,bool suppressing,out byte offset)
        {
            bool mounted=Team.Stats.MountedGun;
            bool gun=mounted || UsesMachineGun;
            var mount=Emplacement;
            int stock=mount?.GunStock ?? Ammo;
            ref var feed=ref Feed;
            feed=NextPull(tick,distance,enemy,suppressing,stock,out int burst);
            if (feed.Loaded==0)
            {
                var initial=Gunner ? Magazine.Size(MemberRole,true) : PersonalMagazine(stock+1);
                feed.Loaded=Mathf.Min(initial.capacity,stock+1);
            }
            var pace=feed;
            if (suppressing && Empties(enemy,tick,distance,stock)) pace.Mode=FireMode.Dump;
            var clock=FireClock.For(mounted ? Team.Vehicle.Gun.Machine : Kind(Team.Role,Member.Sidearm.HandWeapon,Gunner),
                pace.Mode,Settled(enemy,suppressing,tick),Gunner ? .5f : gun && Pounces(enemy,tick) ? 1 : roll);
            if (burst==0)
            {
                int count=pace.Mode==FireMode.Dump && (UnderPressure || Temper==Disposition.Impulsive) ? feed.Loaded : clock.Pull(feed.Loaded);
                // Keep watch between distant, individually aimed shots. Only a
                // string has a rest, and urgent fire never waits for one.
                if (gun || distance<=UrgentRange || !FiringFromCover || pace.Mode is FireMode.Dump or FireMode.Single)
                    RifleSince=-1;
                else
                {
                    if (RifleSince<0 || tick-FireUntil>8*Production.TicksPerSecond) RifleSince=tick;
                    // Group two measured pairs.
                    if (feed.Mode==FireMode.Measured) count*=2;
                }
                burst=count;
            }
            feed.BarrelLoad+=clock.Wear;
            feed.Loaded=Mathf.Min(feed.Loaded-1,stock);
            burst=Mathf.Min(burst-1,feed.Loaded);
            FireUntil=tick+FireGestureTicks;
            NextRound=tick+ShotDelay(clock,pace,stock,burst,distance,out offset);
            if (feed.Loaded==0 || burst==0 && pace.Mode==FireMode.Dump && feed.Loaded<DumpReserve)
                NextRound=Mathf.Max(NextRound,feed.Reload(tick,Gunner ? Magazine.Size(MemberRole,true) : PersonalMagazine(stock),stock==0));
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
                    PersonalFeed.Reload(tick,PersonalMagazine(Ammo),Ammo==0) : tick+FireGestureTicks);
            Burst=PersonalFeed.Fired=PostBelt.Fired=0;
        }

        // Against people the main gun sends a round that bursts for as long as it has any.
        internal bool NextBlast => BlastAmmo>0 && !Team.Stats.Human && (Ammo==BlastAmmo || Target?.Team.Stats.Human==true);
        // The crew keeps its round back until then, for the sake of our own people at the far end.
        internal int HeldUntil;
        // Since when he has had an enemy in view and somebody or something of ours before the muzzle. Zero while he has a shot.
        internal int MaskedSince;

        // Identify the weapon, not the muzzle. A missile can share the cannon's barrel.
        internal int HeldWeapons;
        internal bool WeaponHeld(VehicleMount mount) => (HeldWeapons & (1<<(int)mount))!=0;

        internal bool SpendRound()
        {
            if (Ammo<=0 || WeaponHeld(VehicleMount.Main)) return false;
            LastBlast=NextBlast;
            if (LastBlast) --BlastAmmo;
            --Ammo;
            return true;
        }

        public bool Dragging;
        public Vector2 Aperture => AtPost ? Building.Window(Post) : Position;
        [LanLocal("Ground height cached by terrain revision and sight point.")]
        (Battlefield Map, int Revision, Vector2 Point, float Height) sightBase;

        // Share each pair's last blocking cell. Alternate ownership every table width
        // so people one width apart never evict each other's hint for the same opponent.
        readonly Battlefield.SightHint[] sightBlockers=new Battlefield.SightHint[128];
        internal static ref Battlefield.SightHint SightBlocker(Person a,Person b)
        {
            if (a.Key<b.Key) (a,b)=(b,a);
            if (((a.Key-b.Key)&a.sightBlockers.Length)!=0) (a,b)=(b,a);
            return ref a.sightBlockers[b.Key & (a.sightBlockers.Length-1)];
        }

        // Ground elevations change only with excavation. Smoke and obstructions stay live per ray.
        internal float SightGround(Battlefield map,Vector2 point)
        {
            if (BelowDeck) return map.Bed(point);
            if (!Team.Stats.Human && point.Equals(Position)) return PhysicalBed(map).Height;
            if (sightBase.Map!=map || sightBase.Revision!=map.PhysicalRevision || !sightBase.Point.Equals(point))
                sightBase=(map,map.PhysicalRevision,point,map.PhysicalHeight(point));
            return sightBase.Height;
        }

        [LanLocal("Rifle rest cached by banks, ground, obstructions and pose.")]
        // Seven parts at most: an eighth boxes the last one each time the tuple is made.
        (int Banks, int Ground, int Walls, Vector2 Point, Vector2 Facing, float Step, float Watch) bankRest=
            (-1,0,0,default,default,0,float.NegativeInfinity);
        bool LipFound => !float.IsNegativeInfinity(bankRest.Watch);
        internal const float BoreOverLip=.09f, EyeOverLip=.17f, WatchOverLip=.05f;

        // Brace the rifle on the local crest, even when a full stand would put it far above the wall.
        internal float BankStep(Battlefield map)
        {
            if (!Team.Stats.Human || Inside) return 0;
            if (bankRest.Banks!=map.BankRevision || bankRest.Ground!=map.PhysicalRevision ||
                bankRest.Walls!=map.SightRevision || !bankRest.Point.Equals(Position) || !bankRest.Facing.Equals(Facing))
                bankRest=(map.BankRevision,map.PhysicalRevision,map.SightRevision,Position,Facing,
                    BankStep(map,null,Position,Facing,out _,out float watch),watch);
            return bankRest.Step;
        }

        static float BankStep(Battlefield map,Battlefield.SurveyMask survey,Vector2 at,Vector2 facing,out bool lip,out float watch)
        {
            float top=float.NegativeInfinity;
            watch=top;
            if (map.CutWeight(at)>Battlefield.TrenchBank && map.Banks!=null)
                top=Mathf.Max(map.Natural(at)+.225f,map.Banks.Rim(at,facing,out watch));
            else
            {
                bool wall=map.AtBags(at) && (map.Walled(at,out top,survey) || survey==null);
                if (!wall && map.CraterTileAt(at) && (survey?.Holes ?? map.Craters).Shelters(at))
                    top=map.Natural(at)+.2f;
            }
            lip=!float.IsNegativeInfinity(top);
            if (!lip) return 0;
            float ground=map.SightBase(at,null,survey), chest=Skirmish.BodyHeight(map,at,true,Stance.Stand);
            float Step(float crest) => Mathf.Clamp(crest+BoreOverLip-ground-chest,-.7f,.6f);
            watch=Step(Mathf.Max(top,watch));
            return Step(top);
        }

        // Resting or pinned, he stays down behind them.
        internal float FireStep(Battlefield map) => Climbing || Descent!=null ? ClimbRise :
            Stance==Stance.Prone || Vigil==Vigil.Resting ? 0 :
            Stance==Stance.Crouch ? BankStep(map) : Mathf.Max(0,BankStep(map));

        bool WatchingLip => Target==null && (Exposed || Vigil>=Vigil.Watching);
        // Above the local floor. We see from the eyes, but can see the crown before the eyes.
        internal float EyeHeight(Battlefield map,int tick=-1,bool target=false)
        {
            if (!Team.Stats.Human) return Team.Stats.Eye;
            if (Inside) return Ducked || Stance==Stance.Prone ? Structure.Cowering : Structure.Kneeling;
            if (Duty==Duty.Evacuated && Helper is { Duty:Duty.Carrying, Dragging:false } bearer)
                return bearer.EyeHeight(map,tick,target);
            if (Health is Condition.Dead or Condition.Unable) return target ? ShotPath.ProneHeight : Laws.ProneEye;

            float crown=target ? Laws.EyeToCrown : 0;
            float low=target ? ShotPath.ProneHeight : Laws.ProneEye;
            float step=FireStep(map);
            bool tucked=Vigil==Vigil.Resting;
            // He changes his magazine with head and rifle below the lip.
            if (!tucked && Stance==Stance.Crouch && LipFound && tick>=0 && Reloading(tick) && !Climbing && Descent==null)
                (tucked,step)=(true,0);
            if (!tucked && Stance==Stance.Crouch && LipFound && !Climbing && Descent==null)
                return LipHeight(map,Position,WatchingLip ? bankRest.Watch : step,WatchingLip)+crown;

            float height=Between(Laws.StandingEye+crown,Laws.KneelingEye+crown,low,tick);
            // Off watch he tucks down as he would below a window sill.
            if (tucked) height=Mathf.Min(height,Structure.Cowering+crown);
            return height+step+(InTrench ? map.BoardLift(Position) : 0);
        }

        static float LipHeight(Battlefield map,Vector2 at,float step,bool watching) =>
            Skirmish.BodyHeight(map,at,true,Stance.Stand)+step-BoreOverLip+(watching ? WatchOverLip : EyeOverLip);

        internal static float WatchHeight(Battlefield map,Battlefield.SurveyMask survey,Vector2 at,Vector2 facing,float eye)
        {
            BankStep(map,survey,at,facing,out bool lip,out float watch);
            return lip ? LipHeight(map,at,watch,true) : eye;
        }

        // The bore sits a hand above the chest centre. A lookout drops the shoulders and peers over the lip.
        internal float ShoulderDrop(Battlefield map) => AtLip(map) ? .10f+(WatchingLip ? EyeOverLip-WatchOverLip : 0) : 0;

        // Kneeling behind a lip, asked for where he is now. What the last one to ask found may be from another place,
        // and then a mere glance at him would change the battle.
        bool AtLip(Battlefield map)
        {
            if (Stance!=Stance.Crouch || Inside) return false;
            BankStep(map);
            return LipFound;
        }

        internal float FloorHeight => Inside ? Building.Floor+Lift : 0;
        static bool SquadGun(Profile team,Role member) => team.Family==Role.Line && Profile.Find(member)?.HandWeapon==Weapon.Machinegun;
        internal bool SquadGunner => SquadGun(Team.Stats,MemberRole);
        internal Laws.Optic Instrument(Structure window) =>
            Instrument(Team.Stats,Team.Equipment,LauncherInHand ? MemberRole : Member.Sidearm.Family,window!=null,Gunner,Spotter);
        internal static Laws.Optic Instrument(Profile team,Faction equipment,Role member,bool posted,bool gunner,bool spotter=false)
        {
            if (team.VehicleFor(equipment) is VehicleSpec vehicle) return vehicle.Optics;
            if (gunner && !Profile.IsLauncher(member)) return InfantryKit.Mounted;
            var kit=InfantryKit.For(equipment);
            return kit.Instrument(member,posted,spotter || team.HandWeapon==Weapon.Marksman,SquadGun(team,member));
        }

        // Unaided by a post, against a standing peer of the same class.
        public float Sight => Team.Vehicle!=null ? Team.Vehicle.Optics.Clear*Laws.VehicleScale :
            (Spotter ? Laws.Eye : Instrument(null)).Clear;

        // Infantry point targets use four reference metres per district metre.
        // The launcher can attempt a longer shot than its effective distance.
        // Heights are true, only the ground is short: a drone 40 m overhead is 40 m away. Square of the way to it.
        internal static float SkyWay(float ground,float height) => ground+Laws.Square(height/FootScale);
        internal const float FootScale=4, RifleRange=500/FootScale, GunRange=600/FootScale,
            FixedGunRange=800/FootScale, SniperRange=800/FootScale,
            AntiArmorEffective=300/FootScale, AntiArmorRange=500/FootScale;
        public float Range => Team.Vehicle?.Gun!=null ? MountedRange :
            Launcher ? ATWeapon.Range : RangeAgainstInfantry(Member.Sidearm.Family,Gunner);

        // A reported infantry slot can cover a lane only with its own direct weapon.
        internal static float RangeAgainstInfantry(Role member,bool gunner=false) =>
            gunner && !Profile.IsLauncher(member) ? FixedGunRange : Profile.Find(member)?.InfantryRange ?? 0;
        internal float RangeSquared => Laws.Square(Range);
        // The launcher reaches farther than the rifle, for what it is meant for. A null vehicle is a man on foot.
        internal float RangeTo(VehicleSpec vehicle,bool airborne) => Team.Vehicle!=null ? Range :
            LauncherFor(vehicle,airborne) ? ATWeapon.Range : RangeAgainstInfantry(Member.Sidearm.Family,Gunner);
        internal float RangeSquaredTo(VehicleSpec vehicle,bool airborne) => Laws.Square(RangeTo(vehicle,airborne));
        internal float RangeSquaredTo(Person enemy) => RangeSquaredTo(enemy.Team.Vehicle,enemy.Airborne);
        // Something in the weapon he means to use.
        internal bool HasRound => Launcher ? HasTube : Ammo>0;
        internal bool WatchingPost => AtPost && Building.HasPort(Post) && Duty is Duty.Holding or Duty.Working;
        internal bool HasTube => Team.Stats.Human && BlastAmmo>0;
        internal LauncherSpec OnBack => HasTube ? Team.Stats.ShoulderFor(Team.Equipment,Slot) ?? Issue.LightLauncher : null;
        bool TubeReady => HasTube && !OnGun;
        internal bool UsesMachineGun => Member.HandWeapon==Weapon.Machinegun || Gunner;
        internal bool Launcher => Target!=null ? LauncherFor(Target) : LauncherInHand;
        internal bool LauncherFor(Person target) => target!=null && LauncherFor(target.Team.Vehicle,target.Airborne);
        // Whoever serves the launcher fires it at any vehicle while he has it in his hands. Nobody takes it off his back for a truck.
        internal bool LauncherFor(VehicleSpec vehicle,bool airborne) => LauncherInHand ? DirectWeapon(Member,vehicle,airborne:airborne) :
            TubeReady && OnBack.Suits(vehicle,airborne);
        // For those who serve it the launcher comes first. They keep in their hands what they used last until the other is called for.
        internal bool LauncherInHand => Member.CarriesLauncher && DrawTicks==LauncherSpec.UnslingTicks;
        // Something for it is known to be near (Skirmish.CallsLauncher). Until it is dealt with he leaves people to the others.
        internal bool LauncherCalled;
        // His own launcher stays with him, in his hands or on his back: no machine gun post for him.
        internal bool ServesLauncher => Member.CarriesLauncher || Launcher;
        bool RifleFor(VehicleSpec vehicle) => !Member.CarriesLauncher || !LauncherCalled && (!LauncherInHand || vehicle==null);
        internal LauncherSpec ATWeapon => OnBack ?? Issue.IssuedLauncher(MemberRole);
        internal bool HasMissileFor(in Sighting mark) => Ammo>0 && (Member.CarriesLauncher || TubeReady) && ATWeapon.Suits(mark.Vehicle,mark.Airborne);
        internal bool Seeker => Team.Stats.SharedObserver || Launcher && ATWeapon.Seeks;
        internal byte MissileTicksAt150 => Team.Vehicle?.MissileTicksAt150 ?? (Launcher ? ATWeapon.TicksAt150 : (byte)0);
        internal bool GuidedLauncher => MissileTicksAt150!=0;
        internal bool FiresLauncher(in MountSpec mount) => Launcher || Team.Stats.SharedObserver || mount.Weapon==Weapon.Launcher;
        bool GuidesFromPost => Launcher && GuidedLauncher && !Seeker;
        internal bool Guiding(int tick) => tick<fallBackAt && GuidesFromPost;
        bool HasAim => Target!=null || Raking.HasValue || OnMark && !Pinned;
        public bool CanShoot => HasAim && WeaponAvailable;
        internal bool WeaponAvailable => Descent==null && Mobile && (Flight==null || Airborne && !Flight.Falling) && !Climbing && PassageStart<=0 && !Team.Isolated && patient==null &&
            !TakingTube && !BringingTube && !(LauncherInHand && Member.LauncherDown(Team.OrderedStance,Inside)) &&
            !(Serving && Team.Mission!=null && Team.CanFireMortar || Team.Flight>0 && Team.Leader==this) &&
            Duty is not (Duty.Working or Duty.SeekingShelter or Duty.Returning or Duty.Carrying) &&
            (!Inside || Fighting || WatchingPost && Duty==Duty.Holding) && Helper==null;

        int nextCover, alarmUntil, readyAt;
        internal int BearsAt, VolleyUntil;
        internal int KneelingUntil;
        internal bool CanKneel(int tick) => (Stance==Stance.Prone || tick<KneelingUntil) && FreeToKneel(tick);
        bool FreeToKneel(int tick) => !Walking && !Pinned && CanSetPosture &&
            !Team.OrderedStance.HasValue && tick>=DiveUntil && tick>=ThrowUntil && !Sheltered && !Inside && !Launcher;

        // Up on a knee, he has a second to fire over his neighbour. True once he is there.
        internal bool KneelToFire(int tick)
        {
            KneelingUntil=Mathf.Max(tick,Held(Stance.Crouch,tick))+Production.TicksPerSecond;
            return Stance==Stance.Crouch;
        }

        // What he leaves, what he takes and the tick he set out. `Posture` says how long that takes.
        internal struct Shift
        {
            internal Stance From, To;
            internal int Since;

            internal Posture.Pivot Pivot;
            internal Shift(Stance held) { From=To=held; Since=0; Pivot=default; }

            internal int End => Since+(Pivot.Total>0 ? Pivot.Total : Posture.ChangeTicks(From,To));
            internal bool Over(int tick) => tick<0 || tick>=End;
            internal float Share(int tick) => Over(tick) ? 1 : Pivot.Total>0 ? Pivot.Down(tick-Since) : Posture.Sunk(From,To,tick-Since);

            internal Shift Towards(Stance to,int tick)
            {
                if (to==To) return this;
                if (Over(tick) || To!=Stance.Crouch || to==From)
                    return new Shift { From=To, To=to, Since=Mathf.Max(End,tick) };

                // Continue through the knee at the first tick on the longer curve that reaches this height.
                float knee=Mathf.InverseLerp(Skirmish.TorsoHeight(true,From),Skirmish.TorsoHeight(true,to),
                    Skirmish.TorsoHeight(true,Stance.Crouch));
                float progress=knee*Share(tick);
                var next=new Shift { From=From, To=to, Since=progress==0 ? Since : tick };
                while (next.Share(tick)<progress) --next.Since;
                return next;
            }
        }
        internal Shift Change;

        // The tick from which his rifle is up. It comes up while he points it and sinks as slowly again.
        internal int UpAt;

        // Where he points his rifle, for everybody to see: at his man or his mark, or where he last knew of somebody or the
        // rounds come from. It stays up while anyone may still be there, and comes down when he has his hands full, is down
        // himself or gets away. Behind an opening it comes round with the body.
        internal Vector2 Points(int tick)
        {
            if (!WeaponAvailable || Ducked || Hidden || Braced(tick) || tick<DiveUntil || tick<ThrowUntil) return default;
            var way=tick<LookUntil ? LookFacing : OnMark && (Target==null || Team.SuppressArea.HasValue || Team.Vehicle!=null) ? (Team.FireMark.Value.at-Position).normalized : Expects(tick);
            return way==Vector2.zero || Turned(way) ? way : Facing;
        }

        // The latest he saw or heard of, until it has been quiet since.
        Sighting? LastWord(int tick)
        {
            var last=SharedReport!=null && (!seen.HasValue || SharedReport.Value.At>seen.Value.At) ? SharedReport.Value : seen;
            return last is Sighting word && tick-word.At<QuietTicks ? word : null;
        }

        // Up at a lip or a window he covers whatever was reported, elsewhere only the place where he saw somebody himself.
        Vector2 Expects(int tick)
        {
            if (!Exposed && (Inside || MovingAway(tick) || Running)) return default;
            if ((AtPost ? LastWord(tick) : Exposed ? RecentReport(tick) : seen) is Sighting report &&
                tick-report.At<(AtPost ? QuietTicks : Sighting.ReportLife) &&
                (report.Position-Position).sqrMagnitude<=RangeSquared && Open(report.Position)) return (report.Position-Position).normalized;
            return Exposed && tick<pressureUntil && Open(danger) ? (danger-Position).normalized : default;

            bool Open(Vector2 at) => Inside ? Building.Faces(Post,at) : !Walking || Vector2.Dot(at-Position,Facing)>0;
        }

        bool Turned(Vector2 way) => !Inside || !Building.Walled && !Building.Bunker || Vector2.Dot(Facing,way)>=AimedShare;
        // How far the arms carry the rifle off his body line, as a cosine.
        const float AimedShare=.95f;

        // Pinned below the lip or flat on the ground, unless he dares a shot.
        internal bool Hidden => Pinned && !Exposed;

        // After a near miss he stays down behind his cover until just before his next round. An ordered stance is kept.
        internal bool Braced(int tick,float fraction=0) => Stance==Stance.Crouch && Sheltered && !Inside && !Walking &&
            tick>=FireUntil && Team.OrderedStance==null && StaysDown(tick,fraction);
        bool StaysDown(int tick,float fraction=0) => NextRound-tick>RiseTicks && Startled(tick,fraction);
        // Until there is a lull it is one burst to him.
        bool Startled(int tick,float fraction=0) => (tick-LastImpact+fraction)*Skirmish.Step<Laws.RefreshSeconds*.5f;
        // Rounds that don't press him never keep him from his shot, nor from looking for whoever fires them. While his next round
        // isn't due he goes down if there is time to get down and up again.
        bool PutDown(int tick) => tick<sillUntil || StaysDown(tick) && (Ducked || NextRound-tick>2*RiseTicks);

        // USARIEM June 2003, table 40, less the descent. Equal shares of 16–22 and 16–26 average 20 ticks.
        internal int ProneAimTicks => 16+CombatTiming%((CombatTiming&1)==0 ? 7 : 11);

        // The one place where a change of posture begins. Everything else only says what he wants.
        internal void Settle(int tick)
        {
            if (Change.Pivot.Total>0)
            {
                int age=tick-Change.Since;
                float step=Change.Pivot.Swept(age)-Change.Pivot.Swept(age-1);
                if (step!=0) Facing=Rotate(Facing,step);
            }
            if (Points(tick)==Vector2.zero) UpAt=tick+1+Mathf.Clamp(UpAt-tick+1,1,RiseTicks);
            // Reconsider the latest wish and the player's standing order each tick. Only a reversal waits.
            if (tick<DiveUntil && Blast.Push>0 || Inside && (Ducked || !OnRoof) || Climbing || PassageStart!=0 || !Mobile) Change=new(Stance);
            else if (Stance!=Change.To)
            {
                var next=Change.Towards(Stance,tick);
                if (next.Since>tick) Stance=Change.To;
                // DareShot times the pinned peek. Cover also starts a rise to reacquire between bursts.
                else if (Sheltered && (Pinned || Exposed) && tick>=DiveUntil &&
                    next.From!=Stance.Stand && Stance!=Stance.Stand)
                    Change=new(Stance);
                else Change=next;
            }
            else if (Change.Pivot.Total>0 && Change.Over(tick)) Change=new(Stance);
            // Both hands break the fall. He can shoulder the rifle once he lands.
            if (!Launcher && Stance==Stance.Prone && tick>0 && (tick==Change.End || tick==DiveUntil))
                NextRound=Mathf.Max(NextRound,tick+ProneAimTicks);
            if (Steady(tick)) return;
            // Nobody loads meanwhile. A launcher counts its reload as the wait for the next round.
            if (PersonalFeed.ReloadUntil>tick) ++PersonalFeed.ReloadUntil;
            if (Launcher && Loading!=Tube.Approaching && NextRound>tick) ++NextRound;
        }

        internal bool Upright(int tick) => Team.Stats.Human && Stance!=Stance.Prone && Shape(tick)!=Stance.Prone;

        // Neither changing his posture nor coming round.
        internal bool Steady(int tick) => Change.Over(tick) && tick>=BearsAt;

        // The tick from which he holds that posture, and from which he can throw that way.
        int Held(Stance stance,int tick) => Change.Towards(stance,tick).End;
        internal int BeginThrowTurn(int tick) => Mathf.Max(tick+TurnOnFoot(ShotFacing,tick),Held(Stance,tick));

        // With a clear shot at somebody close he fires as he is, or from the posture he reaches first. He goes down once
        // that costs him no round. A grenade in his hand goes out first too. Getting away from one comes before everything.
        internal void Take(Stance want,int tick)
        {
            if (tick<DiveUntil || tick<ThrowUntil-Grenade.Gesture+Grenade.WindUp && !ThrowInterrupted && !Pinned) return;
            bool fight=!Inside && UrgentShot(tick) && NextRound<Held(want,tick) &&
                tick>=KneelingUntil && (want>Stance || !Walking);
            if (!fight || Team.OrderedStance==want && Change.End==tick) Stance=want;
        }

        // A measure of his body, partway between two postures while he changes.
        internal float Between(float stand,float kneel,float lie,int tick)
        {
            float Of(Stance stance) => stance==Stance.Prone ? lie : stance==Stance.Crouch ? kneel : stand;
            return Change.Over(tick) ? Of(Stance) : Mathf.Lerp(Of(Change.From),Of(Change.To),Change.Share(tick));
        }

        // He keeps an upright shape until he lies, and has one from the moment he gets up.
        internal Stance Shape(int tick) => Change.Over(tick) ? Stance : Change.To==Stance.Prone ? Change.From : Change.To;

        // `shape` can stand taller than his stance, behind a lip.
        internal float Chest(Stance shape,int tick) => Change.Over(tick) ? Skirmish.TorsoHeight(true,shape) :
            Mathf.Lerp(Skirmish.TorsoHeight(true,Change.From),
                Skirmish.TorsoHeight(true,Change.To==Stance.Prone ? Stance.Prone : shape),Change.Share(tick));

        // How high he can hold his rifle, as he is or once he has settled.
        internal float RifleHeight(int tick) => Mathf.Max(Skirmish.TorsoHeight(true,Stance),Chest(Shape(tick),tick));

        // Nothing told him to stop this tick, and he takes his next step, however slow it is.
        int strodeAt=-1;
        internal bool Striding(int tick) => strodeAt==tick;

        // At rest the body follows the aim, and the legs leave that to `Bears`.
        bool Aims(int tick) => CanShoot && tick<LookUntil && tick>=ThrowUntil && tick>=DiveUntil && !Inside && !Striding(tick) && Velocity.sqrMagnitude<=.04f;

        // His rifle or his throw goes that way once he has come round, up or down, and is still.
        internal bool Bears(Vector2 toward,int tick)
        {
            int left=TurnOnFoot(toward,tick);
            if (left>0) BearsAt=tick+left;
            return Ready(tick);
        }
        int steadyTicks, pauseUntil, moveUntil, fallBackAt;
        internal int DrawTicks;
        // Lying in wait with his fire held, he has the missile powered up and shouldered before the word comes. Only the aim is left.
        internal int Primed { get; private set; }
        internal void Prime()
        {
            if (!Member.CarriesLauncher && !HasTube) return;
            if (!HasTube || DrawTicks<LauncherSpec.UnslingTicks || Loading!=Tube.Ready || !Mobile || Member.CarriesLauncher && OnMarch && Duty==Duty.Moving && Velocity!=Vector2.zero) Primed=0;
            else if (Team.HoldFire && Primed<ATWeapon.SettleTicks-LauncherSpec.RocketAim) ++Primed;
        }

        // His launcher is up and only the word is missing.
        internal bool InWait => Primed>0 || HasTube && !Member.CarriesLauncher && DrawTicks==LauncherSpec.UnslingTicks;

        // Rifles first would only warn the crew, and it would be behind its smoke by the time the missile arrives. Whoever is
        // shot at himself, or sees that the launcher can't, waits for nobody.
        internal bool AwaitsOpener(int tick) => tick<Team.OpenBy && Team.Opener is { } gunner && gunner!=this && FireFrom(tick)==0 &&
            gunner.Mobile && !gunner.Pinned && gunner.InWait && gunner.LauncherShot(gunner.Target);

        int KneelTicks => (ATWeapon.SettleTicks-Primed)*(UnderPressure ? 2 : 1)+(HasTube ? LauncherSpec.UnslingTicks-DrawTicks : 0);
        // Until then it is on its way to his back, as long as it was on its way down, and the rifle waits.
        internal int SlungAt;
        void Resling(int tick)
        {
            if (DrawTicks==0) return;
            NextRound=SlungAt=tick+DrawTicks;
            DrawTicks=steadyTicks=0;
        }
        void InterruptDraw(bool lower=false)
        {
            // Whoever serves it puts it back the way it came (PreparingTube).
            if (Member.CarriesLauncher) { if (DrawTicks>0) steadyTicks=0; return; }
            DrawTicks=lower && DrawTicks>=LauncherSpec.InHandTicks ? LauncherSpec.InHandTicks : 0;
            if (DrawTicks>0 || Launcher) steadyTicks=0;
        }

        // A report can start the draw. Only a personal target can start the aim.
        internal bool ArmorClosing(Sighting? news,int tick) =>
            news is Sighting report && Sighting.Recent(report.At,-1,tick) && ForLauncher(report);

        // His launcher is meant for that, and it is within reach or about to be.
        internal bool ForLauncher(in Sighting report)
        {
            if (!ATWeapon.Suits(report.Vehicle,report.Airborne)) return false;
            var delta=Position-report.Position;
            float range=ATWeapon.Range;
            if (delta.sqrMagnitude<=range*range) return true;
            if (report.Action!=Sighting.Activity.Moving) return false;
            float closing=Vector2.Dot(delta.normalized,report.Facing)*report.Vehicle.Speed;
            return delta.magnitude<=range+closing*(LauncherSpec.UnslingTicks*Skirmish.Step);
        }

        internal bool LoweringTube(int tick) => Duty==Duty.SeekingShelter ? Mobile :
            WeaponAvailable && (Pinned || Ducked || tick<DiveUntil || tick<fallBackAt && DrawTicks<LauncherSpec.UnslingTicks);

        internal bool PreparingTube(int tick)
        {
            if (LauncherInHand)
            {
                // Slung again only for what the rifle is for, or once the last missile has gone.
                if (HasTube && (Target==null ? !OnMark : Launcher) || tick<fallBackAt || tick<FireUntil || tick<ThrowUntil || tick<DiveUntil ||
                    Pinned || !WeaponAvailable) return false;
                Resling(tick);
                return true;
            }
            if (Member.CarriesLauncher && !(HasTube && (Launcher || LauncherCalled))) { Resling(tick); return false; }
            bool marching=Duty==Duty.Moving && OnMarch && Velocity.sqrMagnitude>.04f;
            // Duck with the tube in hand. A march or a switch to the rifle puts it back on the pack.
            if (DrawTicks>=LauncherSpec.InHandTicks && !marching && !OnGun && tick>=ThrowUntil && LoweringTube(tick))
            {
                InterruptDraw(lower:true);
                return true;
            }
            bool loading=Launcher && DrawTicks==LauncherSpec.UnslingTicks && tick<NextRound;
            if (marching || !WeaponAvailable || Pinned || OnGun || WeaponHeld(VehicleMount.Main) ||
                !loading && (Reloading(tick) || tick<FireUntil) || tick<ThrowUntil || tick<DiveUntil ||
                !Launcher && !LauncherCalled && (HasAim && (Target!=null || Raking.HasValue || Team.SuppressArea.HasValue) || !ArmorClosing(Seen,tick) && !ArmorClosing(Heard,tick)))
            {
                if (Member.CarriesLauncher) Resling(tick);
                else InterruptDraw();
                return Launcher;
            }
            if (loading)
            {
                steadyTicks=0;
                return true;
            }
            if (DrawTicks==LauncherSpec.UnslingTicks) return false;
            // Called for again on its way to his back, it comes down from where it is.
            if (tick<SlungAt) (DrawTicks,SlungAt,NextRound)=(SlungAt-tick,0,tick);
            ++DrawTicks;
            return true;
        }

        internal bool PreparingAttack(int tick) => Launcher && !ATWeapon.Air &&
            Target is { Team:{ Vehicle:not null }, Mobile:true } && CanShoot && !Pinned && !Ducked && !Team.HoldFire &&
            !WeaponHeld(VehicleMount.Main) && tick>=RoundAt && tick>=FireUntil && tick>=DiveUntil && tick>=ThrowUntil &&
            HasTube && (LauncherInHand ? steadyTicks>0 : DrawTicks>0);

        internal int MinimumAim => Launcher ? KneelTicks : Member.HandWeapon==Weapon.Marksman ? 8 : Walking ? 3 : 1;
        internal int AimTicks => steadyTicks;
        internal int BurstRound => Feed.Fired;

        bool MovingAway(int tick) => Walking && (Team.RunOrder==LastOrder || Withdrawing(tick));

        bool UrgentShot(int tick) => Target is { Ducked:false } && CanShoot && Ammo>0 && !Pinned && !Launcher &&
            !MovingAway(tick) && PersonalFeed.ReloadUntil<=tick && (Target.Aperture-Aperture).sqrMagnitude<=UrgentRange*UrgentRange;

        internal bool LauncherShot(Person target) => target!=null && LauncherFor(target) &&
            DirectWeapon(target.Team.Vehicle,airborne:target.Airborne);

        // Nobody outruns a gunship. Whoever has it in his sights stops for the shot, wherever he is on his way.
        bool HasAircraft => HasRound && Target is { Airborne:true } && CanTargetHeight(true);

        bool PauseToAim(Battlefield map,int tick)
        {
            if (Duty!=Duty.Moving || pendingFoot || MovingAway(tick) ||
                !(HasAircraft && Launcher) && (InPassage || Team.Overwatch || Team.TrenchOrder==LastOrder)) return false;
            if (Team.Stalks!=Section.Stalking.None) return Team.Stalks!=Section.Stalking.Closing && !InPassage;
            if (LauncherShot(Target)) return HoldForLock(map,tick);
            if (!InTheOpen) return false;
            if (tick<FireUntil || tick<ThrowUntil || Guiding(tick)) return true;
            if (!CanShoot || !HasRound || Pinned || tick+(Launcher ? KneelTicks : 4)<RoundAt)
            {
                // Once he sets off, a second round cannot reopen the same halt.
                pauseUntil=0;
                return false;
            }
            if (tick<pauseUntil || Launcher && steadyTicks>0 && steadyTicks<KneelTicks) return true;
            // The burst he owes whoever fires at them ends this halt, and no clock.
            if (AnswerDue) return true;
            return tick>=moveUntil && BeginPause(tick);
        }

        bool HoldForLock(Battlefield map,int tick)
        {
            if (tick<FireUntil || tick<ThrowUntil || Guiding(tick)) return true;
            if (!CanShoot || !HasRound || Pinned || tick+(OnMarch ? KneelTicks : 0)<RoundAt || Team.HoldFire ||
                Team.Accepted.Purpose==MovePurpose.Withdraw || Target.LethalHitPending) return false;
            if (tick<pauseUntil || steadyTicks>0) return true;

            // Selection checked the lane. Project the observed course only before braking, an aircraft at its own height.
            if (Target.Velocity.sqrMagnitude>.0001f)
            {
                var next=Target.Aperture+Target.Velocity*(KneelTicks*Skirmish.Step);
                if (!map.Size.Inside(next) || (next-Aperture).sqrMagnitude>RangeSquared ||
                    !new Look(this,tick).Clear(map,Target,next)) return false;
            }
            return BeginPause(tick);
        }

        // Three to five seconds on his feet, for a man on his own as for one half of a squad.
        internal static int RushTicks(int turn) => 74+turn%15;
        internal int TicksBetweenHalts => RushTicks(ScanTurn);

        bool BeginPause(int tick)
        {
            pauseUntil=tick+(Launcher ? Mathf.Max(30,KneelTicks+8) : 30);
            moveUntil=pauseUntil+TicksBetweenHalts;
            return true;
        }

        bool CanAim(int tick)
        {
            if (!CanShoot || Ducked || Target?.Ducked==true && !Raking.HasValue && !Meets(Target) || !Turned(tick<LookUntil ? LookFacing : default)) return false;
            // A rifleman's aim counts from when he is still. The time a launcher takes to settle includes getting down on one knee.
            return !Team.Stats.Human || tick>=DiveUntil && tick>=ThrowUntil && (Launcher || Steady(tick)) &&
                (!MovingAway(tick) || !Launcher && Covering && !Withdrawing(tick)) &&
                Velocity.sqrMagnitude<=.04f && (Position-Previous).sqrMagnitude<=.0001f &&
                (!Launcher || Inside || Team.OrderedStance!=null || Stance==Stance.Crouch) &&
                (!Pinned || !Launcher && Member.HandWeapon!=Weapon.Marksman);
        }

        internal bool ReadyToFire(int tick)
        {
            if (WeaponHeld(VehicleMount.Main)) return false;
            bool ready=Team.Stats.Human && Aims(tick) ? Bears(LookFacing,tick) : Ready(tick);
            if (!CanAim(tick))
            {
                steadyTicks=0;
                return false;
            }
            if (Profile.TankHunter(Team.Role))
            {
                if (Ammo<=0 || Velocity.sqrMagnitude>.04f || (Position-Previous).sqrMagnitude>.0001f || Crew.Occupant(1)<0)
                    steadyTicks=0;
                else if (steadyTicks<Team.Vehicle.Gun.SettleTicks) ++steadyTicks;
                return steadyTicks>=Team.Vehicle.Gun.SettleTicks && ready && (!Team.Vehicle.OpenGun || AtGun());
            }
            if (!Team.Stats.Human) return ready && (!Team.Vehicle.OpenGun || AtGun());
            int settle=MinimumAim;
            // Nobody aims from below the lip. A pinned man only makes up his mind there to dare it.
            steadyTicks=Points(tick)==Vector2.zero ? Mathf.Min(steadyTicks+1,settle) : steadyTicks+1;
            return steadyTicks>=settle && ready && (Hidden || tick>=UpAt);
        }

        const int LaunchTicks=5;
        internal void SpendMissile()
        {
            Sling=Mathf.Min(Sling,--BlastAmmo);
            // Whoever isn't there for it drops the last empty tube.
            if (BlastAmmo==0 && !Member.CarriesLauncher) DrawTicks=0;
        }

        internal void Launched(int tick,Vector2 contact)
        {
            // Only the dedicated team can call a loader.
            if (Member.CarriesLauncher) Loading=Tube.Spent;
            Primed=0;
            armorAt=contact;
            fallBackAt=tick+LaunchTicks;
            FireUntil=fallBackAt;
            // A nearby teammate reacts without taking suppression or changing orders.
            foreach (var other in Team.People)
                if (other!=this && other.Building==Building && other.FloorHeight==FloorHeight &&
                    (other.Position-Position).sqrMagnitude<16) other.StartleTick=tick;
        }

        internal void GuideThrough(int landing)
        {
            if (GuidesFromPost) fallBackAt=landing+1;
        }
        internal int FallBackAt => fallBackAt;

        internal Structure Emplacement => OnGun && Gunner ? Building : null;
        internal Structure MountedNest => Building?.Nest==true && Gunner ? Building : null;
        internal int RoundAt
        {
            get
            {
                if (Launcher && Loading!=Tube.Ready) return int.MaxValue;
                int reload=Feed.ReloadUntil;
                // A dry soldier can still throw a grenade. New stock must wait for the change.
                if (reload<0 && Ammo>0) return int.MaxValue;
                return Mathf.Max(Mathf.Max(NextRound,reload),Emplacement?.GunReadyAt ?? 0);
            }
        }
        internal int ActiveBurst => Emplacement?.GunBurst ?? Burst;
        internal void Shown(int tick) => readyAt=Mathf.Min(readyAt,tick+FlashTicks);
        // Retain the deadline for a remembered contact, but it cannot delay fire on a ground mark.
        internal int AcquiredAt => Target==null ? 0 : readyAt;
        internal bool CanRaise(int tick) => tick>=RoundAt && tick>=ThrowUntil && tick>=DiveUntil && Steady(tick);
        // Nothing but the rifle in them. Neither the wait for the next aimed shot nor getting to his feet or onto a knee keeps
        // anybody from holding it up. Going down flat or getting up from there takes a hand.
        internal bool HandsReady(int tick) => Launcher ? CanRaise(tick) :
            !TakingTube && (Feed.ReloadUntil>=0 || Ammo<=0) && tick>=Feed.ReloadUntil && tick>=ThrowUntil && tick>=DiveUntil &&
            (Change.Over(tick) || Change.From!=Stance.Prone && Change.To!=Stance.Prone);
        internal bool Ready(int tick) => (Raking.HasValue || tick>=AcquiredAt) && CanRaise(tick);
        internal const float ArmorRadius=90;
        const int AlarmMemory=48;
        Vector2 armorAt;
        int armorUntil, pressureUntil, bearingUntil, lowUntil, glanceUntil;

        // A snapshot, never a link to a unit moving in fog. Radio transit
        // consumes the same short memory as a personal sighting.
        internal static bool AlarmsInfantry(VehicleSpec vehicle,bool airborne) =>
            airborne ? vehicle is { ArmedRange:>0 } : vehicle?.Armored==true;

        void NoteVehicle(in Sighting report)
        {
            // A launcher team turns to check the reported aircraft even on the march.
            if (report.Airborne && Member.AirLauncher && Target==null && report.At>=pressureUntil)
            {
                danger=report.Position;
                glanceUntil=report.At+ContactMemory;
            }
            if (!AlarmsInfantry(report.Vehicle,report.Airborne) || !Team.Threatening(report)) return;
            // A gunship whose nose points this way can already fire, long before it passes overhead.
            bool closing=report.Airborne && !Team.Stats.AirLauncher && Vector2.Dot(report.Facing,Position-report.Position)>0 && InReachOf(report);
            NoteArmor(report.Position,report.At,report.Airborne,closing);
        }

        internal void NoteArmor(Vector2 point,int at,bool airborne=false,bool closing=false)
        {
            int until=at+AlarmMemory;
            if (!Team.Stats.Human || !closing && (point-Position).sqrMagnitude>ArmorRadius*ArmorRadius) return;
            // A gunship can pin men down, but its shadow cannot block a road.
            if (airborne)
            {
                if (until<=alarmUntil || at<pressureUntil) return;
                danger=point;
                alarmUntil=until;
                return;
            }
            if (until<=armorUntil) return;
            armorAt=point;
            armorUntil=until;
        }

        internal bool ArmorAlert(int tick) => tick<armorUntil &&
            (armorAt-Position).sqrMagnitude<=ArmorRadius*ArmorRadius;
        internal Sighting? AirThreat(int tick) =>
            tick<alarmUntil && RecentReport(tick) is { Airborne:true } air && tick-air.At<AlarmMemory &&
            AlarmsInfantry(air.Vehicle,true) &&
            Vector2.Dot(air.Position-Position,danger-Position)>0 ? air : null;
        // Shot at, suppressed or alarmed by a sighting just now.
        internal bool UnderFire(int tick) => UnderPressure || tick<alarmUntil;
        // The place they come from as far as he knows, or somewhere along that line.
        internal Vector2? ShotFrom(int tick) => tick<pressureUntil && !dangerFell ? danger : null;
        // The way rounds are coming in from, 1 to 8, while they are. A sighting alone gives none, and neither does a burst.
        internal byte FireFrom(int tick) => (byte)(Mobile && ShotFrom(tick).HasValue ? 1+Group.Octant(danger-Position) : 0);

        internal int LossTold; // The sides that have reported him lost, one bit each.
        internal int LastSuppression=-1;
        internal bool SuppressiveBurst;
        internal bool Suppressing(int tick) => SuppressiveBurst && tick<FireUntil && Mobile;

        // RestThreshold already accounts for temperament, experience, fatigue and injury.
        // Give someone else a turn while the previous volunteer recovers.
        float Willingness(int tick)
        {
            float recent=LastSuppression<0 ? 0 : Mathf.Clamp01(1-(tick-LastSuppression)*Skirmish.Step/5);
            return RestThreshold-Strain-Laws.Refresh*recent;
        }

        bool CanVolunteer(int pressured) => Health!=Condition.Exhausted && !NeedsShelter &&
            (Covering || pressured>(UnderPressure ? 1 : 0));

        internal bool ShouldSuppress(Person contact,int tick)
        {
            if (Team.ForcedTarget?.Key==contact.Key) return false;
            if (Team.SuppressionOrdered) return true;
            // Across a room nobody fires only to keep heads down.
            if (!Team.CanSuppress || Pinned || !contact.Team.Stats.Human || Meets(contact)) return false;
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

        // Something puts him down: a near miss, a reload or a grenade. Otherwise he stays up while there is anything out there.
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

        // Only a recent contact or the squad's own movement can break the pause.
        // RoundAt still enforces the magazine change when the rifle comes up.
        internal const int RiseTicks=8;

        internal void DareShot(int tick)
        {
            Exposed=Roll()<=.12f && Ammo>0;
            NextRound=tick+(Exposed ? 1+RiseTicks : 16);
            // The next scan precedes the rise. Look again on the following tick.
            if (Exposed && Target==null) NextCheck=tick+2;
        }

        bool RestRifle(int tick)
        {
            if (RifleSince<0 || ActiveBurst!=0 || tick>=NextRound || tick<FireUntil ||
                tick<DiveUntil || tick<ThrowUntil || !Mobile || !FiringFromCover) return false;
            foreach (var mate in Team.People)
            {
                if (!mate.Mobile) continue;
                bool close=mate.RecentReport(tick) is Sighting contact && tick-contact.At<ContactMemory &&
                    (contact.Position-Position).sqrMagnitude<=UrgentRange*UrgentRange;
                if (!mate.Running && !close) continue;
                NextRound=tick;
                RifleSince=-1;
                return false;
            }
            // Start rising before the next shot, leaving time to reacquire.
            return tick+RiseTicks<NextRound && (Inside || Team.OrderedStance==null && CanSetPosture);
        }

        // Sample before anyone shoots. A flash in this step can only prompt return fire next step.
        bool firingAtStart;

        // The gun they ran from can look in at his window. At any other he keeps watch.
        internal bool GunAtWindow;

        internal void Cover(int tick)
        {
            firingAtStart=tick<FireUntil;
            if (Climbing || tick<GrenadeCoverUntil) return;
            if (GrenadeCoverUntil!=0)
            {
                GrenadeCoverUntil=0;
                NextCheck=Mathf.Min(NextCheck,tick+1);
            }
            // Up for the one shot he dared while pinned. The next near miss puts him down again.
            if (Pinned && Exposed && tick<=NextRound) return;
            if (RestRifle(tick))
            {
                if (!Ducked) DropContact(tick);
                Ducked=true;
                Exposed=false;
                if (!Inside) Stance=Stance.Prone;
                return;
            }
            if (!AtPost || !Building.HasPort(Post))
            {
                if (Ducked) NextCheck=Mathf.Min(NextCheck,tick+1);
                Ducked=Fighting && Pinned;
                // Look back over the lip. There is no target lock while down, so waiting for a target before rising deadlocks.
                Exposed=Sheltered && !Walking && Team.OrderedStance==null && CanSetPosture &&
                    tick>=FireUntil && tick>=DiveUntil && tick>=ThrowUntil && tick+RiseTicks>=NextRound &&
                    (RifleSince>=0 && tick<NextRound+ContactInterval || CheckLip(tick));
                return;
            }
            bool alert=UnderFire(tick);
            bool firing=firingAtStart || tick<ThrowUntil || Guiding(tick);
            if (!firing && (PutDown(tick) || Team.Hiding && GunAtWindow))
            {
                Ducked=true;
                Exposed=false;
                return;
            }
            // ChangeTube runs after Cover. Keep the sight up through the tick the tube becomes ready.
            bool reload=Launcher && FireUntil>0 && !firing && tick<=NextRound && Building.HasSill(Post);
            if (reload && tick+KneelTicks<NextRound)
            {
                Ducked=true;
                Exposed=false;
                return;
            }
            bool aiming=reload && HasTube && !Team.HoldFire ||
                HasAim && Mathf.Max(RoundAt,AcquiredAt)-tick<=(Launcher ? KneelTicks : RiseTicks);
            Exposed=!Pinned && tick>=DiveUntil && (firing || aiming || alert || LastWord(tick).HasValue);
            if (Ducked && Exposed) NextCheck=Mathf.Min(NextCheck,tick+1);
            Ducked=!Exposed && alert;
        }

        // A crouched gunner can see the report but cannot clear the lip to
        // acquire the target. He rises and stays up while the report lasts, unless a near miss puts him down.
        bool CheckLip(int tick) => Target==null && Stance==Stance.Crouch && WeaponAvailable &&
            tick>=sillUntil && RecentReport(tick) is Sighting report &&
            (report.Position-Position).sqrMagnitude<=RangeSquared;
        // Where it comes from as far as he knows. A burst alone tells him where it fell and nothing about who fired it.
        Vector2 dangerAt;
        bool dangerFell;
        internal (Vector2 From,int At) LastFire => (dangerAt,pressureUntil>0 ? pressureUntil-PressureMemory : -CommandPost.FightQuiet);
        Vector2 danger { get => dangerAt; set => (dangerAt,dangerFell)=(value,false); }
        internal Vector2 DiveGoal { get; private set; }
        // A step aside for a shot or a look is no retreat, whichever way it goes. Neither is a march that happens to lead away from
        // whoever fires, once he has him in his sights or owes him a burst: only an order to fall back leaves that to others.
        bool Withdrawing(int tick) => Walking && (BreakingContact || Duty==Duty.Returning || Duty==Duty.Carrying ||
            (Duty==Duty.Moving && Aside==OwnStep.None && tick<alarmUntil && !HasAircraft && !AnswerDue &&
                (Target==null || !InTheOpen || Team.Accepted.Purpose==MovePurpose.Withdraw) && !Team.ForcedTarget.HasValue && Vector2.Dot(Goal-Position,danger-Position)<0));

        internal const float LongThrow=24;
        internal static bool InThrowRange(float distanceSquared) => distanceSquared>=8*8 && distanceSquared<=LongThrow*LongThrow;

        internal bool GrenadeReady(int tick) => Grenades>0 && !Climbing && !Team.SuppressionOrdered && !Launcher &&
            !Pinned && tick>=NextThrow && tick>=Team.NextAreaEvent;

        internal bool CanThrow(int tick,float distanceSquared) => GrenadeReady(tick) && InThrowRange(distanceSquared);

        // A launcher and its rifle escort share orders, never target classes.
        internal bool CanTargetHeight(bool airborne) => CanTargetHeight(Member,airborne) || CanTargetHeight(Member.Sidearm,airborne);
        static bool CanTargetHeight(Profile member,bool airborne) =>
            airborne ? member.CanTrackAircraft : !member.AirLauncher;

        // A null vehicle is a man on foot. Use the witnessed rig for reported targets.
        internal bool DirectWeapon(VehicleSpec vehicle,bool exposed=false,bool airborne=false) =>
            Flight!=null && Ammo==0 ? CanTargetHeight(airborne) && StationRange(vehicle?.Armored==true)>0 :
            RifleFor(vehicle) && DirectWeapon(Member.Sidearm,vehicle,exposed,airborne) || LauncherFor(vehicle,airborne);

        internal static bool DirectWeapon(Profile shooter,VehicleSpec vehicle,bool exposed=false,bool airborne=false) =>
            !CanTargetHeight(shooter,airborne) ? false :
            shooter.CarriesLauncher || shooter.SharedObserver ? vehicle!=null :
            exposed || vehicle?.Armored!=true || !shooter.Human && !shooter.MountedGun;

        internal static bool FiringPlatform(Profile shooter,bool flying) =>
            !shooter.Unarmed && (!shooter.Helicopter || flying);

        internal bool CanFireAt(Person enemy) => FiringPlatform(Team.Stats,Airborne) &&
            DirectWeapon(enemy.Team.Vehicle,!enemy.Team.Stats.Human && enemy.HasOpenTarget(Aperture),enemy.Airborne);

        internal float OrderRange(Person enemy)
        {
            if (!Mobile || CrewLost || LauncherInHand && Member.LauncherDown(Team.OrderedStance,Inside)) return 0;
            if (!CanFireAt(enemy))
                return !enemy.Airborne && Grenades>0 && !Launcher ? LongThrow : 0;
            if (Team.Vehicle!=null) return StationRange(enemy.Team.Armored,enemy.Airborne);
            return (LauncherFor(enemy) ? HasTube : Ammo>0) ? RangeTo(enemy.Team.Vehicle,enemy.Airborne) : 0;
        }

        // He has a loaded weapon that goes through it, not only through a man in a hatch.
        internal bool Hurts(in Sighting mark) => Mobile && !CrewLost && DirectWeapon(mark.Vehicle,airborne:mark.Airborne) &&
            (Team.Vehicle!=null ? StationRange(mark.Armored,mark.Airborne)>0 : Ammo>0 || HasTube);

        // Face the reported hatch even while its gunner ducks. Firing still requires a visible occupant.
        internal Sighting? DirectedTarget => (Ammo>0 || HasTube || Stations!=null || Flight!=null) && Team.ForcedTarget is Sighting target &&
            (DirectWeapon(target.Vehicle,target.Vehicle?.OpenSeats.Length>0,target.Airborne) || Team.Watching) ? target : null;

        // Remember each firer's last witnessed attack separately so alternating
        // shots don't keep replacing one another as the only threat.
        internal bool Threatens(Person observer,int tick) => ThreatenedKey==observer.Key && tick<ThreatUntil;

        internal void NoticeFire(Battlefield map,Person shooter,int tick)
        {
            bool foot=Team.Stats.Human;
            if (foot ? !shooter.Team.Stats.Human && !shooter.Airborne || !Mobile || Team.Isolated || Ducked :
                !Team.Stats.DirectArmor && !Team.Armored) return;
            if (!CanEngage(shooter,(shooter.Aperture-Aperture).sqrMagnitude,tick,RangeSquaredTo(shooter),attacked:true) ||
                !new Look(this,tick).Sees(map,shooter)) return;
            // Infantry weigh the threat on their normal scan. Don't restart aim on every round.
            if (!foot && Target!=shooter && (!shooter.Threatens(this,tick) || Target?.Threatens(this,tick)!=true))
                NextCheck=Mathf.Min(NextCheck,tick+1);
            shooter.ThreatenedKey=Key;
            // Vehicle memory spans a tank reload. Foot contacts last only two looks.
            shooter.ThreatUntil=tick+(foot ? ContactMemory : ThreatMemory);
            // The flash ends the search for him.
            if (Target==shooter) readyAt=Mathf.Min(readyAt,tick+FlashTicks);
        }

        // The reported envelope includes missiles. Only armour can be engaged beyond the gun.
        internal bool WithinWeaponRange(VehicleSpec enemy,float distanceSquared,float rangeSquared) =>
            WithinWeaponRange(Team.Stats,Team.Vehicle,enemy,distanceSquared,rangeSquared);

        internal static bool WithinWeaponRange(Profile shooter,VehicleSpec vehicle,VehicleSpec enemy,float distanceSquared,float rangeSquared) =>
            rangeSquared>0 && distanceSquared<=rangeSquared &&
            (!shooter.SharedObserver || distanceSquared>=shooter.MinRange*shooter.MinRange && enemy!=null) &&
            (InGunRange(shooter,vehicle,distanceSquared) || enemy?.Armored==true);

        internal static bool InGunRange(Profile shooter,VehicleSpec vehicle,float squared) =>
            shooter.Family!=Role.IFV && !shooter.Gunship || Look.InReach(squared,vehicle.Gun.Range);

        bool CanEngage(Person enemy,float distanceSquared,int tick,float rangeSquared,bool attacked=false,bool steering=false)
        {
            if (enemy.Team.Stats==Profile.Crewman && Team.ForcedTarget?.Key!=enemy.Key) return false;
            // Across a room no order holds his fire or tells him whom to shoot.
            if (Meets(enemy)) return enemy.Team.Hostile(Team) && CanFireAt(enemy);
            if (Fighting) return false;
            if (AtGunControls && enemy.Key!=GunContact) return false;
            if (!CanTargetHeight(enemy.Airborne) ||
                !WithinWeaponRange(enemy.Team.Vehicle,distanceSquared,rangeSquared) || Team.HoldFire ||
                !enemy.Team.Hostile(Team) || Strays(enemy,distanceSquared,tick,attacked)) return false;
            bool ordered=Team.ForcedTarget?.Key==enemy.Key;
            if (!enemy.OffersTarget(Aperture) && (!ordered ||
                !Launcher && Team.Role is not (Role.Tank or Role.IFV) && !Profile.TankHunter(Team.Role))) return false;
            if (!steering && Ammo==0 && Stations!=null && Flight==null &&
                !Look.InReach(distanceSquared,StationRange(enemy.Team.Armored,enemy.Airborne))) return false;
            if (Team.SuppressionOrdered) return enemy.Team.Stats.Human;
            if (Team.Stealth && !ordered && !attacked && distanceSquared>Look.CloseSquared &&
                !enemy.Threatens(this,tick)) return false;
            if (steering) return true;
            if (!CanFireAt(enemy)) return CanThrow(tick,distanceSquared);
            return !LauncherFor(enemy) || HasTube || Guiding(tick) && enemy==Target;
        }

        // Two of the squad are enough to keep a pinned man down.
        bool KeptDown(Person p)
        {
            if (!p.Pinned) return false;
            int others=0;
            foreach (var mate in Team.People)
                if (mate!=this && mate.Mobile && mate.Target==p) ++others;
            return others>1;
        }

        internal float TargetScore(Person p,float distanceSquared,int tick) =>
            TargetScore(p,distanceSquared,tick,RangeSquaredTo(p));

        internal float TargetScore(Person p,float distanceSquared,int tick,float rangeSquared)
        {
            if (!CanEngage(p,distanceSquared,tick,rangeSquared)) return float.MaxValue;
            float distance=distanceSquared*(p==Target ? .68f : 1);
            if (Team.ForcedTarget?.Key==p.Key && !Meets(p))
            {
                // Leave a vehicle to the launcher while its escort has infantry to engage.
                if (p.Team.Vehicle!=null && Team.Stats.AntiTankLauncher && !Launcher && !p.Threatens(this,tick) &&
                    System.Array.Exists(Team.People,static mate=>mate.Mobile && mate.ServesLauncher && mate.HasTube))
                    return rangeSquared+1+distance;
                return float.MinValue;
            }
            if (Team.Vehicle?.Gun!=null)
            {
                // Distance and contact persistence break ties within a preferred class.
                var role=p.Team.Role;
                bool armor=p.Team.Armored;
                int rank=Team.Stats.MainWeapon switch
                {
                    Weapon.Cannon when Profile.TankHunter(Team.Role) => armor ? 0 : p.Launcher ? 1 : 2,
                    Weapon.Cannon or Weapon.Launcher => role==Role.Tank ? 0 : armor ? 1 : p.Launcher ? 2 : 3,
                    Weapon.Autocannon when Team.Role==Role.IFV => p.Launcher ? 0 : armor ? 1 : 2,
                    _ => p.Launcher || p==Reaction.Shooter ? 0 : p.UsesMachineGun ? 1 : 2
                };
                if (p.Team.Party>=0) rank=5;
                else if (p.Airborne) rank=p.Threatens(this,tick) ? 0 : 1;
                else if (role==Role.Medic || p.Team.Vehicle is { Artillery:false, ArmedRange:0 }) rank=4;
                // A visible attacker joins the preferred class, never above it:
                // a tank keeps its duel with a tank over a pestering IFV unless
                // the IFV is the nearer of the two.
                else if (p.Threatens(this,tick)) rank=0;
                return rank*(rangeSquared+1)+distance;
            }
            // A truck is a fallback even if we were already tracking it.
            if (LauncherInHand && LauncherFor(p)) return p.Team.Armored ? distance : rangeSquared+1+distance;
            // What his launcher is for comes before anybody his rifle can reach.
            if (TubeReady)
            {
                if (LauncherFor(p)) return distance;
                distance+=Laws.Square(Mathf.Max(OnBack.Range,Range))+1;
            }
            // The others take whoever still fires.
            if (KeptDown(p)) return rangeSquared+1+distance;
            // On a roof he first takes those he can fire at from the knee, unless somebody is close.
            if (OnRoof && distanceSquared>UrgentRange*UrgentRange && Building.RoofStance(Post,p.Aperture,
                Skirmish.AimHeight(Team.Field,p,tick,out _)+(p.Inside ? Team.Field.SightBase(p.Position,p.Building) :
                p.SightGround(Team.Field,p.Position))-Building.DeckHeight(Team.Field))==Stance.Stand) return rangeSquared+1+distance;
            // Prefer an existing contact and spread the section's attention.
            // Engage the escort before the evacuees it is bringing home.
            float priority=p.Team.Party>=0 ? 6 : p.Team.Role==Role.Medic ? 2 : 1;
            bool answering=false;
            if (p.Team.Party<0 && p.Team.Stats.Human)
            {
                answering=p.Threatens(this,tick) && (p==Target || ActiveBurst==0);
                if (Member.HandWeapon==Weapon.Marksman && (p.Gunner || p.Spotter ||
                    p.Member.HandWeapon is Weapon.Marksman or Weapon.Machinegun || p.Member.AntiTankLauncher)) priority*=.35f;
                else
                {
                    bool crossing=UsesMachineGun && !p.Inside && !p.Sheltered &&
                        p.Velocity.sqrMagnitude>.25f;
                    // One preference, even if a moving gunner is also firing at us.
                    if (crossing || answering) priority*=.45f;
                }
            }
            // A gunship at work is everybody's business. Volume is all that rifles have against it.
            else if (p.Airborne && p.InAction(tick)) priority*=.45f;
            // Only one soldier can answer this attacker. Spreading squad fire here just biases the duel by ID.
            return distance*priority*(p==Target || answering ? 1 : 1+.09f*((p.CombatTiming*7+CombatTiming*3)%5));
        }

        // The decorative window point can extend beyond a passing character.
        // In that strip, animate from the post so a glance never turns indoors.
        internal Vector2 ContactPoint(Vector2 other) => ContactPoint(Aperture,other);

        Vector2 ContactPoint(Vector2 at,Vector2 other) =>
            AtPost && Vector2.Dot(other-at,Building.Facing(Post))<.1f ? Position : at;

        void RefreshBearing(Person target,int tick,Vector2 eye,Vector2 point)
        {
            // While either person is below the sill, keep the last confirmed bearing until it expires.
            if (Ducked || target.Ducked && !Meets(target)) return;
            var at=ContactPoint(eye,point);
            LookFacing=(target.ContactPoint(point,at)-at).normalized;
            LookUntil=tick+ContactInterval;
        }

        int ReactionTicks => 3+CombatTiming%5;
        // Whoever is seen firing has given his place away: the eye's reaction, and what the gun takes to settle.
        int FlashTicks => Mathf.Max(Laws.ReactionTicks,Team.Vehicle?.Gun?.SettleTicks ?? 0);

        public void Acquire(Person target,int tick,bool witnessed=false)
        {
            if (target==null)
            {
                // Whoever lays on a drone or on a piece of ground goes on aiming while he sees nobody.
                if (Target==null) return;
                LookUntil=0;
            }
            else
            {
                var eye=Aperture;
                var point=target.Aperture;
                RefreshBearing(target,tick,eye,point);
                if (Target==target) return;
                // Reuse the look’s draw so an easier contact can shorten the wait without a reroll.
                bool fresh=Seen is Sighting && tick-Seen.Value.At<ContactMemory;
                bool familiar=fresh && Seen.Value.Key==target.Key;
                if (Target!=null || !familiar)
                {
                    // The observer has already found a relayed target. The gun still has to settle.
                    int delay=0;
                    // Whoever was pointed at him doesn't search for him. Under fire the whole crew looks to the side it comes from.
                    if (Team.ForcedTarget?.Key==target.Key || !Team.Stats.Human && (target.Threatens(this,tick) ||
                        Vector2.Dot(Suspected(tick),(target.Position-Position).normalized)>.7f ||
                        fresh && tick>=readyAt && InPicture(Seen.Value.Position-eye,point-eye))) delay=FlashTicks;
                    else if (!witnessed)
                    {
                        delay=Laws.SearchTicks(this,target,point-eye,tick);
                        if (Target==null) SearchCount++;
                    }
                    if (Team.Vehicle?.Gun is VehicleGun gun) delay=Mathf.Max(delay,gun.SettleTicks);
                    readyAt=Target==null ? tick+delay : Mathf.Min(readyAt,tick+delay);
                }
                if (Target==null && !target.Team.Armored)
                    NextThrow=Mathf.Max(NextThrow,tick+25+CombatTiming*17%73);
            }
            steadyTicks=0;
            if (LauncherShot(target)) pauseUntil=0;
            BreakBurst(tick);
            Target=target;
        }

        internal void DropContact(int tick)
        {
            Acquire(null,tick);
            NextCheck=tick+1;
        }

        // The nearest place out of its sight, straight back with the front towards it before any other. On the way somewhere
        // he only backs up: the rest of the route stays, and he drives on once it is quiet. A round on its way is
        // harder to land on a hull that moves. To hide, a place in full view is no better than this one, nor is one behind
        // him when he is through on his own road before he has stopped and backed up to it.
        internal bool EvadeStrike(Battlefield map,int tick,(Vector2 at,float height,Structure room)? threat=null,bool hide=false,
            System.Predicate<Vector2> avoid=null,float through=float.PositiveInfinity)
        {
            bool driving=TravelPending;
            if (Driver==null || Driver.ReverseStop.HasValue || Driver.YieldingTo!=null || CrewLost ||
                !(driving ? CanBackOff(tick) : CanStepAside(tick))) return false;
            bool ahead=threat is not { } danger || Vector2.Dot(danger.at-Position,Facing)>0;
            if (driving && !ahead) return false;
            // On the road he stops short only behind cover or his own smoke. Without either he is through sooner.
            hide|=driving && threat!=null && tick>=Crew.NextSmoke;
            Vector2? back=null, best=null;
            // Out of his sight, and where the others that were reported can do the least. Once he has moved for this order
            // it takes a better place than this one to move again.
            var fire=driving || threat==null ? null : Fears(Position);
            int Danger(Vector2 at) => fire?.Pace((int)at.x,(int)at.y,0,0) ?? 100;
            int least=threat==null ? int.MaxValue : Danger(Position)+(hide && Reaction.Post.HasValue ? 0 : 1);
            int bestTurn=0;
            var way=ahead ? -Facing : Facing;
            for (int lengths=2;lengths<=6 && (!driving || BackRoad(2*lengths*Driver.HalfLength)<through);lengths++)
            for (int turn=0;turn<(threat==null || driving ? 1 : 8);turn++)
            {
                // Straight on, then further and further to either side.
                var spot=Position+Rotate(way,(turn+1)/2*((turn&1)==0 ? 45 : -45))*(2*lengths*Driver.HalfLength);
                if (!map.Size.Inside(spot) || !Driver.CanReverse(map.Routes,Position,spot)) continue;
                if (threat is not { } eye)
                {
                    if (avoid?.Invoke(spot)!=true) return Leave(spot,turn);
                    continue;
                }
                if (!map.ClearView(spot,Team.Stats.Eye,eye.at,eye.height,null,eye.room) && avoid?.Invoke(spot)!=true)
                {
                    int cost=Danger(spot);
                    if (cost>=least) continue;
                    if (cost<=100) return Leave(spot,turn);
                    (best,bestTurn,least)=(spot,turn,cost);
                }
                if (ahead && turn==0 && !hide) back??=spot;
            }
            return best is { } place ? Leave(place,bestTurn) : back is { } far && Leave(far,0);

            bool Leave(Vector2 to,int turn)
            {
                if (!driving && ahead && turn==0) { ReverseTo(map,to,tick); return true; }
                if (!driving) { Goal=to; return Route(map,to,Duty.Moving); }
                BackOut(to);
                Reaction.BrokeOrder=LastOrder;
                Reaction.LowUntil=tick+QuietTicks;
                Team.NextReport=tick;
                return true;
            }
        }

        // Coming round on the spot takes as long as this many metres of road for each radian.
        internal const float PivotRoad=4.3f;

        // Metres of road he drives in the time it takes him to come round to that direction.
        internal float TurnRoad(Vector2 way) => Tracked ? BattleMath.Angle(Facing,way)*Mathf.Deg2Rad*PivotRoad :
            RoadIn(TurnSeconds(BattleMath.Angle(Facing,way),Position,Facing));
        // Wheels go round on full lock where the half circle has room to one side. Otherwise he goes to and fro, at the pace he
        // backs round a bend.
        float TurnSeconds(float degrees,Vector2 at,Vector2 front)
        {
            if (Tracked) return degrees/Team.Vehicle.PivotRate;
            var nav=Team.Field.Routes;
            float radius=Axles.Radius;
            return degrees*Mathf.Deg2Rad*Axles.SweepRadius/(degrees<90 || Room(1) || Room(-1) ? Axles.LockSpeed : WheelSteer.BendBack);

            bool Room(int side)
            {
                var across=Vector2.Perpendicular(front)*side;
                var top=at+(front+across)*radius;
                return nav.OpenSegment(at,top,Travel.Wheel) && nav.OpenSegment(top,at+across*2*radius,Travel.Wheel);
            }
        }
        float ReverseSpeed => Tracked ? Team.Vehicle.ReverseSpeed : VehicleLibrary.WheelReverseSpeed;

        // The same for backing up that far, with the metres he still rolls on until he stops.
        internal float BackRoad(float metres)
        {
            float speed=Driver.InReverse ? 0 : Velocity.magnitude, stop=speed/VehicleLibrary.ServiceBrake;
            return RoadIn(stop+(metres+.5f*speed*stop)/ReverseSpeed);
        }

        // Off the road he was sent along, or away from the place, by whatever way his hull gets there.
        internal bool CanLeave(int tick) => Driver is { ReverseStop:null, YieldingTo:null } && !CrewLost && GivesGround(tick) &&
            (Duty is Duty.Waiting or Duty.Holding || Walking && Duty==Duty.Moving && Free);

        // Metres of his own road until he is out of sight on it, and the place where he is.
        internal float RoadToCover(System.Predicate<Vector2> hidden,out Vector2 place)
        {
            place=Position;
            if (!TravelPending) return float.PositiveInfinity;
            float road=0;
            var at=Position;
            for (int i=cursor;i<steps.Count;at=steps[i++])
            {
                float leg=(steps[i]-at).magnitude;
                for (float on=Look.Close;on<leg;on+=Look.Close)
                    if (hidden(place=Vector2.MoveTowards(at,steps[i],on))) return road+on;
                road+=leg;
                if (hidden(place=steps[i])) return road;
            }
            return float.PositiveInfinity;
        }

        // Metres of road he drives in so many seconds.
        internal float RoadIn(float seconds) => seconds/Team.Vehicle.DriveTime(1);

        // shotAt: somebody has them in view here, whether he counts as a danger on the way or not.
        internal bool Leave(Battlefield map,Vector2 to,int tick,System.Predicate<Vector2> avoid=null,float seconds=Laws.OpeningSeconds,
            bool shotAt=false)
        {
            // A way that isn't taken leaves him with the road, the gear and the turn he had.
            var road=map.Routes.KeptRoad;
            road.Clear();
            road.AddRange(steps);
            var trip=(Goal,destination,Duty,cursor,leadIn,reversePoint,rearward,weighGear);
            var state=(Short,Stalled,plannedAt,laneTick,tailCursor,shortestRoute,reckoned,detourWalk,wary);
            var place=(Team.Destination,Team.Heading);
            Goal=to;
            bool found=Route(map,to,Duty.Moving,trying:true);
            if (found && (avoid==null || !Passes(avoid)))
            {
                EndTurn();
                turn.SetOut();
                Team.NextReport=tick;
                return true;
            }
            steps.Clear();
            steps.AddRange(road);
            (Goal,destination,Duty,cursor,leadIn,reversePoint,rearward,weighGear)=trip;
            (Short,Stalled,plannedAt,laneTick,tailCursor,shortestRoute,reckoned,detourWalk,wary)=state;
            (Team.Destination,Team.Heading)=place;
            return false;

            // He gets across a gap in the time somebody needs to find him and aim.
            bool Passes(System.Predicate<Vector2> bad)
            {
                const float step=Look.Close/2;
                float gap=RoadIn(seconds), open=0;
                var at=Position;
                // To and fro in front of them takes longer than anybody needs to aim.
                if (cursor<steps.Count && (shotAt || bad(at)) && !RollsOnto(map.Routes,steps,cursor)) return true;
                // Coming round to the new road counts, if they see him do it.
                if (cursor<steps.Count && bad(at)) open=TurnRoad(steps[cursor]-at);
                for (int i=cursor;i<steps.Count;at=steps[i++])
                {
                    float leg=(steps[i]-at).magnitude;
                    for (float on=0;on<leg;on+=step)
                    {
                        open=bad(Vector2.MoveTowards(at,steps[i],on)) ? open+Mathf.Min(step,leg-on) : 0;
                        if (open>gap) return true;
                    }
                }
                return false;
            }
        }

        // He gets onto his road and along it in one go, forwards or backing. For a place inside his turning circle, or round a corner
        // too tight for him as he stands now, he would first have to go to and fro.
        bool RollsOnto(Routes nav,List<Vector2> road,int next)
        {
            // Ordered off in the tick he was made, before he has moved at all, he has no hull on the road to try it with.
            if (Tracked || Driver==null) return true;
            bool back=Vector2.Dot(road[next]-Position,Facing)<0;
            for (int i=next;i<road.Count && nav.OpenSegment(Position,road[i],Travel.Wheel);i++)
                if (!WheelSteer.OffLock(Position,back ? -Facing : Facing,road[i],Axles))
                    return back ? Driver.CanReverse(nav,Position,road[i]) : nav.Turns.Rolls(nav,Driver,road,next);
            return false;
        }

        // Back to where he was sent, after he had to leave it for a while.
        internal bool TakeUpAgain(Battlefield map,Vector2 post,int tick,System.Predicate<Vector2> avoid=null,float seconds=Laws.OpeningSeconds)
        {
            if (!CanLeave(tick) || !Leave(map,post,tick,avoid,seconds)) return false;
            Team.Destination=post;
            return true;
        }

        void ReverseTo(Battlefield map,Vector2 at,int tick)
        {
            Goal=Position;
            Route(map,Position,Duty.Moving);
            Team.ArrivalOrder=-1;
            face=default;
            Team.Destination=Goal=destination=at;
            BackOut(at);
            Team.NextReport=tick;
        }

        internal void See(Person other,int tick) =>
            See(new Sighting(other,tick,ReportName));

        internal (Look look,float distanceSquared) Track(Battlefield map,int tick,Skirmish game=null)
        {
            if (Target==null || !Mobile) return default;
            if (!Target.Mobile || Target.Team.Isolated)
            {
                Team.Answer.Settle(Target.Position-Position);
                DropContact(tick);
                return default;
            }
            var look=new Look(this,tick);
            var point=Target.Aperture;
            float d=(point-look.Eye).sqrMagnitude;
            bool blocked=false;
            // Empty rails still guide the last missile while the crew can see its target.
            bool steering=(Flight!=null || Ammo==0 && Stations!=null) && game?.SteeringMissile(this)==true;
            float rangeSquared=steering ? Team.Vehicle.ArmedRange*Team.Vehicle.ArmedRange : RangeSquaredTo(Target);
            bool visible=CanEngage(Target,d,tick,rangeSquared,steering:steering) && (Team.Stats.SharedObserver ?
                game?.MissileObserver(this,Target)==true : look.Spot(map,Target,point,out blocked,game));
            if (!visible || blocked)
            {
                if (visible && !Ducked) See(Target,tick);
                DropContact(tick);
            }
            else
            {
                // His escort can point out the same aircraft. He still needs his own sight and a settled launcher.
                if (Launcher && ATWeapon.Air && tick<readyAt && Heard is { Airborne:true } cue &&
                    cue.Key==Target.Key && tick-cue.At<ContactMemory && cue.Located(tick))
                    readyAt=Mathf.Min(readyAt,tick+FlashTicks);
                RefreshBearing(Target,tick,look.Eye,point);
                if ((Team.Stats.Human || Team.Vehicle?.Gun!=null) && !Ducked && !Target.Ducked && game!=null)
                    GunSlope=game.MountSlope(this,Target);
            }
            return (look,d);
        }

        internal float MovementAccuracy() => 1/(1+Velocity.sqrMagnitude/Mathf.Max(.01f,Team.Stats.Speed*Team.Stats.Speed));

        // The alarm bearing still guides posture. A new shot can arrive from the open side.
        bool ScreenedFrom(Vector2 from) => !Climbing && Shielded(Team.Field,Position,Inside ? Building : null,!Walking,from);

        // Whether what is there screens a man from somebody at the other place: the walls of his house, a trench unless the fire
        // runs along it, or cover on that side. A wall he only walks past does not. The move preview asks it about the enemy.
        internal static bool Shielded(Battlefield map,Vector2 at,Structure house,bool still,Vector2 from,int side=0)
        {
            if (house!=null) return !house.Contains(from);
            bool cover=map.Sheltered(at,out bool floor,side);
            if (floor) return !TrenchWalk.OnFloor(map,from,at);
            return (cover || still && map.NearBarrier(at)) && Screens(map,at,from,side);
        }

        void IncomingRound(int tick) => alarmUntil=tick+PressureMemory;

        // Where the last round fired straight at him or his neighbours came from. A burst alone says where it went off, not that a
        // gun stands there.
        (Vector2 At,float Eye) shotFrom;
        int shotTick=-1;
        internal void NoteShot(Vector3 muzzle,int tick) =>
            (shotFrom,shotTick)=((muzzle.Ground(),muzzle.y-Team.Field.Natural(muzzle.Ground())),tick);

        // The share of a burst's pressure that gets past an opening.
        internal const float BehindScreen=.38f;

        public void Suppress(Vector2 from,float amount,int tick,bool? screen=null,bool aloft=false,bool fell=false)
        {
            if (!Mobile || !Team.Stats.Human) return;
            // Stay braced through a burst. Only a lull rearms the startle.
            bool lull=!Startled(tick), surprised=lull && !HasAim;
            if (amount>=Laws.Startle)
            {
                if (lull) FlinchTick=tick;
                LastImpact=tick;
                // At a window he stays down for as long as they go on striking it.
                if (Inside) SillHit(from,tick,fell);
            }
            // Blasts supply their own path and keep their existing pressure scale.
            if (screen.HasValue)
                Strain=Mathf.Clamp01(Strain+amount*(screen.Value ? BehindScreen : Stance==Stance.Prone ? .74f : 1));
            else if (strain<1)
            {
                // What he shows, not what he wants: he is upright until he lies. A screen cannot reduce a prone silhouette any further.
                var shape=Shape(tick);
                float share=Laws.ExposedShare(shape,shape!=Stance.Prone && ScreenedFrom(from));
                Strain=Laws.AddStrain(strain,amount*share,pinned);
            }
            // Getting down takes as long as rising. Taken by surprise he is all the way down before he comes up to look.
            if (amount>=Laws.Startle && (surprised || strain>Laws.Pressure))
                sillUntil=tick+(surprised ? 2*RiseTicks : RiseTicks)+Mathf.CeilToInt(Laws.PressedSeconds(strain)*Production.TicksPerSecond);
            // Whoever is down stays down for the refresh interval after each round within a metre.
            if (Ducked && amount>=Laws.Pressure) sillUntil=Mathf.Max(sillUntil,tick+Laws.RefreshSeconds*Production.TicksPerSecond);
            if (amount<=.01f && tick<pressureUntil) return;
            // Nearby shooters sustain one bearing. Crossfire adds pressure but
            // can't pull a soldier back across the open on every other round.
            // Nor does a burst make him forget who is shooting at him, and the first round he hears tells him more than any burst.
            if (tick>=pressureUntil ? tick>=bearingUntil || amount>.01f : fell==dangerFell ? tick>=bearingUntil : dangerFell)
                (dangerAt,dangerFell)=(from,fell);
            if (fell==dangerFell && SameWay(from))
                bearingUntil=tick+ContactInterval;
            if (!fell && amount>.01f && Vector2.Dot(from-Position,danger-Position)<0) Team.WatchBehind(from,tick);
            // Lying hidden they aren't found until somebody aims at them.
            if (!fell && !aloft && amount>.01f && !Team.Stealth) Team.Answer.Hear((from-Position).normalized,tick);
            IncomingRound(tick);
            if (amount>.01f)
            {
                if (Pinned) Exposed=false;
                if (tick>=pressureUntil)
                {
                    if (tick>=committedUntil) nextCover=Mathf.Min(nextCover,tick+1);
                    if (Target==null)
                    {
                        NextCheck=Mathf.Min(NextCheck,tick+ReactionTicks);
                        if (!fell && !Inside && Vector2.Dot(Facing,from-Position)<0) glanceUntil=tick+18;
                    }
                }
                pressureUntil=alarmUntil;
                // Fresh pressure can sustain an existing reaction even when
                // the original sighting has faded. It cannot renew that sighting.
                if (tick<lowUntil) lowUntil=pressureUntil;
            }
            if (!dangerFell && !Walking && !Inside && patient==null && (danger-Position).sqrMagnitude>.1f)
                face=(danger-Position).normalized;
        }

        // For as long as an alarm lasts he leaves the front to the others.
        internal void TurnAbout(Vector2 to,int tick)
        {
            danger=to;
            bearingUntil=tick+QuietTicks;
            face=(to-Position).normalized;
            NextCheck=Mathf.Min(NextCheck,tick+ReactionTicks);
        }

        internal bool FreeToTurn(int tick) => Mobile && Grounded && !Walking && !Pinned && !Suppressing(tick) && patient==null &&
            tick>=ThrowUntil && tick>=DiveUntil;

        internal bool EmptyHull => !Team.Stats.Human && Skirmish.AbandonedHull(this) && HullPresent;

        public void Wound(bool severe,int tick=-1,int damage=1,int crewSeat=-1,HitSource source=default,bool track=false)
        {
            if (!Mobile && !EmptyHull) return;
            ApplyWound(severe,tick,damage,crewSeat,source,track);
            if (Team.Stats.Human) Record(tick,BattleOutcome.Wounded,source);
        }

        // A hull shows what hit it and reports it at once.
        internal void Struck(int tick,in HitSource source)
        {
            DamageTick=tick;
            ImpactWeapon=source.Against;
            if (tick<0) return;
            if (!Mobile) return; // An empty hull has nobody to report the shot.
            IncomingRound(tick);
            Team.NextReport=Mathf.Min(Team.NextReport,tick+1);
        }

        internal void ApplyWound(bool severe,int tick,int damage,int crewSeat,in HitSource source,bool track=false)
        {
            int strength=Team.Durability;
            if (Team.Stats.Human)
            {
                InterruptDraw();
                if (++Injuries<strength) return;
                Change=new(Stance);
                woundedBy=source;
                saved=false;
            }
            else
            {
                if (damage<=0) return;
                if (Airborne && Injuries+damage>=strength)
                {
                    Fall(tick,source);
                    return;
                }
                Struck(tick,source);
                ImpactDirection=default;
                // Damage prompts a fresh look and report, never a bearing.
                if (tick>=0) NextCheck=Mathf.Min(NextCheck,tick+1);
                int running=Flight==null ? 0 : Engines;
                Injuries+=Mathf.Min(damage,strength-Injuries);
                if (Injuries<strength)
                {
                    if (track || !Mobile) return;
                    int seat=Crew.HitSeat(Team.CrewSize,damage,crewSeat,Dice.Next(ref DrawState));
                    if (seat>=0) WoundCrew(seat,tick,source);
                    if (running>0 && Engines<running)
                    {
                        if (!Flight.Falling) Flight.Hit=source;
                        if (Airborne) LosePower(tick,source);
                    }
                    return;
                }
                Record(tick,BattleOutcome.VehicleDestroyed,source);
                Team.Reserve=0;
            }
            SetInjuryCue();
            Health=!Team.Stats.Human ? Condition.Dead : severe || Health==Condition.Injured ? Condition.Unable : Condition.Injured;
            needsInjuryRest=Team.Stats.Human;
            Aid=0;
            Release();
            if (Mobile) return;
            Target=null;
            steps.Clear();
            // A ground hull keeps its momentum even though its crew is out of action.
            if (Team.Stats.Human || Flight!=null) Velocity=Vector2.zero;
            Duty=Duty.Recovering;
            if (!Inside) Abandon();
        }

        // Choose the visual endpoint and pose together, independently of the outcome rolls.
        internal bool DirectHitCue(int tick, ref Vector3 endpoint)
        {
            if (!Team.Stats.Human || !Mobile) return false;
            uint variant=unchecked((uint)(tick+ScanTurn*31)*2654435761u);
            if ((variant >> 29)!=0) return false;
            endpoint=UpperBody(endpoint,Shape(tick));
            return true;
        }

        internal Vector3 UpperBody(Vector3 point,Stance stance)
        {
            point.y+=stance==Stance.Prone || Ducked ? .12f : .24f;
            if (!Inside && stance==Stance.Prone) point+=Facing.World(0)*.4f;
            return point;
        }

        internal void ResolveInjury(Battlefield map,bool severe,float fate,int tick=-1,
            Vector2 direction=default,bool head=false,bool blast=false,HitSource source=default)
        {
            if (!Mobile) return;
            ApplyWound(severe,tick,1,-1,source);
            if (!Team.Stats.Human) return;
            // A fatal indoor hit moves the casualty outside before the view samples it.
            if (tick>=0) SetInjuryCue(tick,direction,head);
            if (Injuries>=4 || (severe && fate<.32f) || (Health==Condition.Unable && Injuries>=2 && fate<.18f))
                Die(map,tick);
            else Record(tick,BattleOutcome.Wounded,source);
            // Presentation only. Never consume another simulation roll, or
            // leave a limb behind for someone who could receive aid and walk.
            if (tick>=0 && blast && severe && !head && Health==Condition.Dead)
            {
                uint variation=PersonalKit.MixKey(unchecked((uint)(ScanTurn*31+tick)));
                LimbLoss=(LostLimb)(1+(variation&3));
            }
        }

        // Someone who dies at a window is carried out to the door, not left
        // inside the walls. While they fight for the house he lies where he fell.
        internal void Die(Battlefield map,int tick)
        {
            if (tick>=0 && map?.Routes.Game is { } game)
            {
                game.ReportLoss(this);
                Team.LastLossAt=tick;
                game.NearbyWarning(this,loss:true);
            }
            Record(tick,BattleOutcome.Killed,woundedBy);
            woundedBy=default;
            Helper?.Release();
            Release();
            Target=null;
            steps.Clear();
            Velocity=Vector2.zero;
            Health=Condition.Dead;
            if (!Inside) Abandon();
            // On a floor he stays where he fell. In the doorway he is brought out of everybody's way.
            else if (Staying) LieStill();
            else if (!Fighting) Eject(map);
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

        bool SameWay(Vector2 from) => (from-danger).sqrMagnitude<=.16f*(danger-Position).sqrMagnitude;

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
            else if (Seen is Sighting seen && tick-seen.At<8 && !seen.Stats.Unarmed && Team.Threatening(seen) &&
                seen.CloseTo(Position,tick) && !(OnMarch && Team.Accepted.Attacking(seen,tick)))
            {
                // One he sees besides doesn't turn him round either, for as long as the first one keeps showing.
                if (tick>=bearingUntil || SameWay(seen.Position)) (danger,bearingUntil)=(seen.Position,tick+AlarmMemory);
                alarmUntil=tick+AlarmMemory;
            }
            bool alert=tick<alarmUntil || UnderPressure;
            // Like a window lookout, turn toward the last report. Only a
            // personal observation can confirm someone is still there.
            if (DirectedTarget is Sighting priority && !Walking && CanSetPosture &&
                Target==null && tick>=DiveUntil && tick>=FireUntil)
                face=(priority.Position-Position).normalized;
            else if (Member.Recon && ReconWatch(tick))
                FaceWatch(ScanBearing(tick));
            else if (!alert && Target==null && Duty==Duty.Waiting && !Walking && CanSetPosture &&
                !Serving && Team.Work==null && Team.ArrivalOrder!=LastOrder && tick>=DiveUntil &&
                (Team.Hiding ? LastReport : RecentReport(tick)) is Sighting report)
                face=(report.Position-Position).normalized;
            UpdateCover(map,tick);
            // Crawl on the same route, including the last stretch to a casualty.
            bool crawl=alert && Walking && Duty is Duty.Moving or Duty.Assisting && !CommittedRun && !Crossing &&
                !CanShoot && !Sheltered && !AtTransport && !Housed && Team.Work==null && Team.Party<0 &&
                // Still on his feet he takes the step for his shot before he lies down there.
                !(OnLocalStep && Stance!=Stance.Prone && CanDash(map,tick,steps[cursor],Remaining()));
            // To cover he runs once that shows less of him than lying still. Until then he goes on his belly, which shows no more.
            crawl|=Walking && Duty==Duty.SeekingShelter && !Pinned && !CanDash(map,tick,steps[cursor],Remaining());
            // Over a wounded man in the open he goes down like that too, and stays down until he is done with him.
            bool tends=Duty==Duty.Assisting && Helping;
            if (crawl || alert && tends) lowUntil=Mathf.Max(lowUntil,alarmUntil);
            bool stayLow=(tick<lowUntil || tends && Stance==Stance.Prone) && !CommittedRun && !Sheltered && (patient==null || Duty==Duty.Assisting) && Helper==null &&
                !Housed && Team.Work==null && Team.Party<0 && !Serving;
            // The charge ends at the same line where the door queue forms, even on a wide approach.
            bool sneak=Sneaking(tick);
            bool filingIn=SeekingEntry && Building!=null && Building.BesideDoor(Position);
            bool upright=Walking && MarchStride && !sneak && !FollowingTrench &&
                (OrderedRun || !Sheltered && !filingIn && (Crossing || Duty==Duty.SeekingShelter || Withdrawing(tick) ||
                    tick<pressureUntil || tick<alarmUntil && Building!=null && Charging(RouteLeft)));
            bool prone=crawl || Recovering || InRefuge || (NailedDown && !(Exposed && Sheltered) || stayLow) && !Withdrawing(tick) &&
                !(upright && Duty==Duty.SeekingShelter);
            // Passing cover on a quiet march is no reason to stoop, unless his way runs along the trench.
            var want=Inside ? OnRoof ? RoofStance(map,tick) : Stance.Crouch :
                prone ? Stance.Prone : upright ? Stance.Stand :
                alert || Sheltered && (!Walking || InTrench || FollowingTrench) || Team.Guard.HasValue && !Walking || patient!=null || FieldLabour!=Labour.None || Health==Condition.Injured || Serving || sneak ||
                tick<washedUntil && !Walking ? Stance.Crouch : Stance.Stand;
            // Look before standing back up.
            if (!Sheltered && !Inside && !Walking && !Pinned && patient==null && Team.Work==null &&
                !Housed && Team.Party<0 && tick>=DiveUntil)
            {
                bool waiting=Stance==Stance.Prone && (HasAim || tick<NextCheck && NextCheck-tick<ScanInterval);
                // For a vehicle he sees he comes up on his knee, and there he waits for it to show again.
                bool sighting=Launcher && Ammo>0 && Dares && (Stance==Stance.Crouch && ArmorAlert(tick) ||
                    Seen is Sighting contact && !contact.Stats.Human && tick-contact.At<ContactInterval);
                if ((alert || OnMark || waiting) && !sighting) want=Stance.Prone;
            }
            if (TakesShot(tick)) want=Dares ? Stance.Crouch : Stance.Prone;
            if (tick<KneelingUntil && FreeToKneel(tick)) want=Stance.Crouch;
            // Whoever covers the others stays down until it is his turn to run, and whoever stopped for a burst until it is out.
            if ((Covering || Walking && (AnswerDue || tick<FireUntil && Velocity==Vector2.zero)) && want<Stance) want=tick<KneelingUntil && FreeToKneel(tick) ? Stance.Crouch : Stance;
            // A place that proved too tight for lying stays so, wherever he looks next, until he leaves it or they pin him.
            if (Walking || Pinned) cramped=false;
            if (want==Stance.Prone && !Inside && Helper==null && (cramped || !(Stance==Stance.Prone && !(CanShoot && Dares) ?
                RoomToLie(map.Routes,Position) : RoomToTurn(map.Routes,Regard(tick)))))
            {
                cramped=true;
                want=Stance.Crouch;
            }
            Take(want,tick);
            return alert;
        }

        // Out of sight of a vehicle they can't hurt they lie still until it has left.
        bool InRefuge => !Walking && Team.BrokenApproach.HasValue && Team.Accepted.Purpose==MovePurpose.Withdraw &&
            Team.OrderedStance==null && HasTeamOrder && Team.MarchOrder==LastOrder && Duty is Duty.Waiting or Duty.Moving or Duty.Resting;

        // A launcher sights from the knee. Down under fire he stays down until it lets up. Once he is up he takes the shot,
        // unless they pin him.
        bool Dares => Stance==Stance.Prone ? !UnderPressure : !Pinned;
        // He has a vehicle to fire at, or guides the round he fired.
        internal bool TakesShot(int tick) => Launcher && !Recovering && !Pinned && !Inside && !Housed && !HoldHere && !AtTransport &&
            !InPassage && !pendingFoot && patient==null && Team.Work==null && Team.Party<0 && tick>=ThrowUntil &&
            Duty is Duty.Waiting or Duty.Moving or Duty.Resting &&
            (tick<fallBackAt || CanShoot && Ammo>0 && tick+KneelTicks>=NextRound && !MovingAway(tick));

        // Where he means to look from here, whichever way he points on his way round.
        Vector2 Regard(int tick) => Walking ? Facing : Aims(tick) ? ShotFacing : CanShoot && tick<LookUntil ? LookFacing :
            tick<alarmUntil ? danger-Position : face;

        // Beside a wall there is room to lie one way and none another. He lies down once he can come round to his mark without
        // sweeping his legs through it, and until then he turns on his knee. Lying already, he gets up for that only to fire.
        bool RoomToTurn(Routes routes,Vector2 toward)
        {
            if (Facing.sqrMagnitude<=4 && routes.ClearStrideArea(Position)) return true;
            float turn=toward.sqrMagnitude<.001f ? 0 : BattleMath.SignedAngle(Facing,toward);
            int steps=1+Mathf.CeilToInt(Mathf.Abs(turn)/Posture.Sweep);
            for (int i=0;i<=steps;i++) if (!RoomToLie(routes,Position,Rotate(Facing,turn*i/steps))) return false;
            return true;
        }

        // He gets up for a mark he can't reach from the knee, and stays up until he could reach it even flat on the ground.
        Stance RoofStance(Battlefield map,int tick)
        {
            if (Ducked || Pinned) return Stance.Crouch;
            bool up=Stance==Stance.Stand;
            var mark=Target?.Aperture ?? (OnMark ? Team.FireMark.Value.at : LastWord(tick)?.Position);
            // Rising takes longer than a close enemy gives him, so for one of those he is up before he sees him.
            if (mark is not Vector2 at || Target==null && !OnMark && !up &&
                (at-Position).sqrMagnitude>UrgentRange*UrgentRange) return Stance.Crouch;
            var room=Target is { Inside:true } ? Target.Building : null;
            float flat=Skirmish.TorsoHeight(true,Stance.Prone);
            float height=Target==null ? flat : Skirmish.AimHeight(map,Target,tick,out _)-(room?.Floor ?? 0);
            bool Clear(Stance stance,float height) => Look.Through(map,Building,Post,at,height,room,
                Target is { AtPost:true } ? Target.Post : -1,smoke:false,stance:stance);
            if (Clear(Stance.Crouch,height) && (!up || room!=null || Clear(Stance.Crouch,flat))) return Stance.Crouch;
            return up || Clear(Stance.Stand,height) ? Stance.Stand : Stance.Crouch;
        }
        bool OnRoof => AtPost && Building.IsRoof(Post);
        internal float RoofRifle(int tick)
        {
            float knee=Building.PortHeight(Post);
            return Between(Building.PortHeight(Post,Stance.Stand),knee,knee,tick);
        }

        // The same test when choosing, travelling to and occupying a refuge.
        // Strain alone (e.g. exhaustion) supplies no direction.
        internal bool CoveredHere(Battlefield map,Vector2 at,int tick,bool? onFloor=null) =>
            AirThreat(tick) is Sighting air ? BelowAircraft(map,at,air.Position,air.FlightHeight) : CoveredFrom(map,Alarm(tick),at,onFloor);

        // A wall beside a man can still leave him exposed from above.
        internal static bool BelowAircraft(Battlefield map,Vector2 at,Vector2 eye,float height) =>
            !map.ClearSight(eye,height,at,Skirmish.BodyHeight(map,at,true,Stance.Crouch),smoke:false);

        internal bool CoveredFrom(Battlefield map,Vector2? alarm,Vector2 at,bool? onFloor=null) =>
            alarm is not Vector2 threat || (onFloor ?? map.CutWeight(at)>=Battlefield.TrenchFloor) ||
            Screens(map,at,threat,at==Position ? 0 : Team.Side);

        internal const float ScreenReach=1.55f;
        internal static bool Screens(Battlefield map,Vector2 at,Vector2 threat,int side=0)
        {
            var delta=threat-at;
            if (delta.sqrMagnitude<.0001f) return false;
            var ahead=Vector2.ClampMagnitude(delta,ScreenReach);
            return map.KnownCraters(side).Screens(at,delta) || map.CrossesRail(at,ahead) ||
                !map.Routes.OpenSegment(at,at+ahead,Travel.Foot) ||
                !map.Routes.Free(at+ahead*.75f+Vector2.Perpendicular(ahead)*.55f,Travel.Foot) ||
                !map.Routes.Free(at+ahead*.75f-Vector2.Perpendicular(ahead)*.55f,Travel.Foot);
        }

        // A blast throws him over for this long.
        internal const int DiveTicks=14;
        internal const float DiveGap=.78f;

        // From the drop or the roll until he lies still, for the picture. The run before it is an ordinary run.
        internal readonly struct Evasion
        {
            internal readonly Stance From;
            internal readonly int Since;
            internal readonly Vector2 Way;
            internal int Total => From==Stance.Prone ? Laws.RollTicks : Posture.ChangeTicks(From,Stance.Prone);
            internal Evasion(Stance from,int since,Vector2 way) { From=from; Since=since; Way=way; }
        }
        // The latest one he can still go down at and lie before the burst. Zero once he is on his way down.
        internal int DropBy { get; private set; }
        internal Evasion Evade { get; private set; }

        // He runs from it while the time lasts and lies before it bursts. From a knee he gets up first, if that leaves him time
        // to run. Lying he stays flat, or rolls once if that puts something between him and it.
        public void Dive(Battlefield map,Vector2 landing,int burst,int tick,Skirmish game=null)
        {
            if (!Mobile || !Team.Stats.Human || Inside || Climbing || tick<DiveUntil || Duty==Duty.Carrying || burst<=tick) return;
            var away=(Position-landing).normalized;
            if (away==Vector2.zero) away=-Facing;
            Blast=default;
            Evade=default;
            DropBy=0;
            DiveGoal=Position;
            FireUntil=Mathf.Min(FireUntil,tick);
            if (HoldHere || InTrench)
            {
                if (Stance==Stance.Prone) DiveUntil=burst+1;
                else Drop(map,burst,tick);
                return;
            }
            if (Stance==Stance.Prone)
            {
                DiveUntil=burst+1;
                if (burst-tick<Laws.RollTicks || !Change.Over(tick) || CoveredFrom(map,landing,Position)) return;
                var side=Vector2.Perpendicular(Facing)*(Vector2.Dot(Vector2.Perpendicular(Facing),away)<0 ? -1 : 1);
                for (int i=0;i<2;i++,side=-side)
                {
                    var end=Position+side*Laws.RollReach;
                    if (!CoveredFrom(map,landing,end) || !RoomToLie(map.Routes,end) || !CanLand(map,end,side,tick,game)) continue;
                    DiveGoal=end;
                    Evade=new(Stance.Prone,tick,end-Position);
                    return;
                }
                return;
            }
            int last=burst-Posture.FlatTicks(Stance.Stand);
            int up=Rising(tick);
            float reach=Laws.Escape((last-tick-up)*Skirmish.Step,up==0 ? Mathf.Max(0,Vector2.Dot(Velocity,away)) : 0,EscapePace(tick));
            // Further to the side, then less far, where the way straight back is blocked.
            for (int i=0;i<9 && reach>=DiveGap;i++)
            {
                if (i>0 && i%3==0) reach*=.5f;
                var dir=Rotate(away,i%3==0 ? 0 : i%3==1 ? 48 : -48);
                if (!CanLand(map,Position+dir*reach,dir,tick,game)) continue;
                DiveGoal=Position+dir*reach;
                face=dir;
                DropBy=last;
                DiveUntil=burst+1;
                return;
            }
            Drop(map,burst,tick);
        }

        // How long he still needs to get on his feet.
        int Rising(int tick) => Mathf.Max(0,Change.Towards(Stance.Stand,tick).End-tick);

        // His pace once he is up. Getting there is Rising.
        internal float EscapePace(int tick) => TravelSpeed(tick,Health==Condition.Fit ? RunShare(Fatigue) : 0,false,onFeet:true);

        // His whole length fits here, the way he faces.
        internal bool RoomToLie(Routes routes,Vector2 at) => Facing.sqrMagnitude<=4 && routes.ClearStrideArea(at) || RoomToLie(routes,at,Facing);

        static bool RoomToLie(Routes routes,Vector2 at,Vector2 facing) =>
            routes.OpenSegment(at,at-facing*Skirmish.ProneRear,Travel.Foot) &&
            routes.OpenSegment(at,at+facing*Skirmish.ProneFront,Travel.Foot);

        void Drop(Battlefield map,int burst,int tick)
        {
            DropBy=0;
            // Close against a wall he can only duck.
            if (!RoomToLie(map.Routes,Position))
            {
                (DiveGoal,DiveUntil,Stance)=(Position,burst+1,Stance.Crouch);
                return;
            }
            var way=Velocity.normalized*Laws.FootStopDistance(Velocity.magnitude);
            DiveGoal=Position+way;
            Evade=new(Stance,tick,way);
            DiveUntil=Mathf.Max(burst+1,tick+Evade.Total);
            Stance=Stance.Prone;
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
            Evade=default;
            DropBy=0;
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
            if (Blast.Push>0) Tumble(map);
            else
            {
                var left=DiveGoal-Position;
                if (DropBy>0 && (tick>=DropBy || left.sqrMagnitude<DiveGap*DiveGap*.25f)) Drop(map,DiveUntil-1,tick);
                if (Evade.From==Stance.Prone)
                {
                    // He turns over sideways and keeps looking where he looked.
                    Velocity=tick>Evade.Since+Laws.RollTicks ? Vector2.zero :
                        Vector2.ClampMagnitude(left,Laws.RollReach/Laws.RollTicks)/Skirmish.Step;
                }
                else if (DropBy>0)
                {
                    Stance=Stance.Stand;
                    TurnOnFoot(left);
                    float peak=EscapePace(tick);
                    Velocity=Rising(tick)>0 ? Vector2.zero : Laws.FootVelocity(Velocity,left.normalized*peak,peak,left.magnitude);
                }
                else Velocity=Laws.FootVelocity(Velocity,Vector2.zero,Laws.RunTransition);
                FootStride=Velocity.magnitude*Skirmish.Step;
                var next=Position+Velocity*Skirmish.Step;
                if (Velocity==Vector2.zero || Inside) { }
                else if (ClearStep(Position,next,map.Routes)) Position=next;
                else Velocity=Vector2.zero;
            }
            if (tick+1==DiveUntil && Walking) Route(map,destination,Duty);
        }

        // Thrown over by a blast.
        void Tumble(Battlefield map)
        {
            Stance=Stance.Prone;
            Velocity=Vector2.zero;
            if (Inside) return;
            TurnOnFoot(DiveGoal-Position);
            FootStride=.36f;
            if (Position!=DiveGoal && ClearStep(Position,DiveGoal,map.Routes))
                Position=Vector2.MoveTowards(Position,DiveGoal,FootStride);
        }
    }

    public sealed partial class Skirmish
    {
        internal const float FloorTolerance=Structure.Upstairs*.5f, DuckedHeight=.62f;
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
        byte Friends(int side) => (byte)Rules.Friends(side);
        byte Opponents(int side) => (byte)((NeedsAid-1)&~Friends(side));
        readonly byte[] occupants;
        // A short glance spans less than a sector, including movement and
        // window offsets. Flag the surrounding sectors once per occupied side.
        readonly byte[] nearbySides;
        int SectorAt(Vector2 at) => (int)at.y/Sector*Columns+(int)at.x/Sector;
        // Which sides have something in the air.
        byte aloft;
        int indexed=-1, visibleAt=-1, visibleSide;
        List<Person> visible => Picture(Viewer).Contacts;
        internal enum BrokenWork { Wire, Barrier, TankTraps, Roadblock, Observation, Camouflage }

        // Remember the sight and sound of an event when it happens, even if
        // several ticks pass before the next frame. Solo only needs Alder.
        internal sealed class BattlePicture
        {
            internal readonly List<(BrokenWork kind,Vector2 start,Vector2 end,int tick)> Breaks=new();
            internal readonly List<Person> Contacts=new(64);
            internal readonly List<BridgeSpan> Reopened=new();
            internal int ObserverSlots;
            internal int SampledAt=-1;
            internal readonly List<Section> Drones=new();
            internal readonly List<(int tick,Faction issue,Vector3 at,Vector3 speed,float yaw,Vector2 lean,
                bool seen,int corner,float turns,int contact)> DroneLosses=new();
            internal readonly List<Shot> Shots=new(512);
            internal readonly List<Grenade> Grenades=new(32);
            internal readonly List<Shell> Shells=new(64);
            internal IReadOnlyList<Shell> Reports;
            internal readonly List<Emplacement> Emplacements=new(8);
            // Every hull without a crew that this army knows of, ours included, as it last saw it.
            internal readonly List<VisibleEnemy> Wrecks=new(16);
            internal int UnseenLosses, UnseenBursts, UnseenHeavy;

            internal int WreckIndex(int key)
            {
                for (int i=0;i<Wrecks.Count;i++) if (Wrecks[i].Key==key) return i;
                return -1;
            }

            internal void Remember(Person hull,int tick)
            {
                int i=WreckIndex(hull.Key);
                if (i<0) Wrecks.Add(new VisibleEnemy(hull,1,tick));
                // Riders still climb out of an abandoned hull.
                else if (!Wrecks[i].Motion.Dead) Wrecks[i]=new VisibleEnemy(hull,1,tick);
            }
        }

        internal readonly (int side,BattlePicture view)[] pictures;
        internal BattlePicture alderView => pictures[0].view;

        internal BattlePicture Picture(int side)
        {
            int i=MatchRules.IndexOf(side);
            return (uint)i<pictures.Length ? pictures[i].view : null;
        }

        internal struct Witnesses
        {
            byte mask;
            internal bool Includes(int side) => (mask&SideBit(side))!=0;
            internal void Add(int side) => mask|=SideBit(side);
        }

        List<Shot> shots => alderView.Shots;
        [LanState]
        struct Flight
        {
            internal Shot shot;
            internal Person shooter, target, recipient;
            internal Structure wall, window;
            // rake: one of many aimed at a place, not at anybody. The target is then only a man the wall protects from it.
            internal bool head,guided,lofted,rake;
            internal int seat;
            [LanLocal("Slot in the viewer shot history")] internal int index;
            internal Vector3 aim;
            internal Strike intended;
            internal float time, range;
            internal int flares; // The tick the flares against it leave the aircraft, zero for none.
            internal Vector3? burning; // Where the brightest of them hangs.
            internal Vector3? course; // Which way it flies since it went for that one, in metres for the whole of its time.
            internal float pace; // How much of that time a tick is.
            internal int turned; // How many ticks after the launch that was.

            internal readonly void State(ref Skirmish.LanHash h)
            {
                h.Add(shot.Side); h.Add(shot.LandingTick); h.Add((int)shot.Weapon); h.Add(shot.Hit); h.Add(shot.BlastRound);
                h.Add((int)shot.Mount); h.Add(shot.TubeIndex); h.Add(shot.Caliber); h.Add((int)shot.Strike); h.Add(shot.ArmorDamage);
                if (shot.HitPart!=HullPart.None) h.Add((int)shot.HitPart);
                if (seat>=0) h.Add(seat);
                h.Add(head); h.Add(guided); h.Add(lofted); h.Add(rake);
                h.Add(shot.Tick); h.Add(shot.OffsetMs); h.Add(shot.Restart); h.Add(shot.Progress);
                if (shot.MissileTicksAt150!=0) h.Add(shot.MissileTicksAt150);
                h.Add(aim); h.Add((int)intended); h.Add(time); h.Add(range); h.Add(flares); h.Add(pace); h.Add(turned);
                if (burning is Vector3 decoy) h.Add(decoy);
                if (course is Vector3 way) h.Add(way);
                h.Add(window?.Id ?? -1);
                h.Add(shot.Muzzle); h.Add(shot.Impact); h.Add(wall?.Id ?? -1);
                h.Add(shot.ImpactNormal); h.Add(shot.Bend); h.Add((int)shot.Material);
                h.Add(shooter?.Key ?? -1); h.Add(target?.Key ?? -1); h.Add(recipient?.Key ?? -1);
            }
        }
        readonly List<Flight> travelling=new(32);
        internal readonly List<(Grenade round,Structure building,Witnesses spotted,Person thrower)> live=new(32);
        readonly List<(Person actor,int release,bool atPost)> windups=new(8);
        public IReadOnlyList<Shot> Shots => Picture(Viewer).Shots;
        // For local rendering without fog, including an eliminated LAN player.
        internal readonly List<Shot> AllShots=new(512);
        public IReadOnlyList<Grenade> Grenades => Picture(Viewer).Grenades;
        // Visual replay includes the original path, even when observers only
        // heard the blast. Audio and normal views still use Grenades.
        internal readonly List<Grenade> AllGrenades=new(32);

        internal void QueueFlight(in Shot shot,Person target,Structure wall,bool head,Vector3 aim,Strike intended,
            float time,float range,Structure window=null,Person shooter=null,Person recipient=null,bool lofted=false,bool rake=false,int seat=-1)
        {
            if (shot.Strike is Strike.Armor or Strike.Person) recipient??=target;
            bool guided=shot.Weapon==Weapon.Launcher && intended==Strike.Armor && shooter?.GuidedLauncher==true;
            if (guided) shooter.GuideThrough(shot.LandingTick);
            travelling.Add(new Flight { shot=shot,shooter=shooter,target=target,recipient=recipient,wall=wall,head=head,index=shots.Count-1,
                guided=guided,lofted=lofted,rake=rake,seat=seat,
                aim=aim,intended=intended,time=time,range=range,window=window });
            if (recipient!=null) recipient.PendingArmorDamage+=shot.ArmorDamage;
        }

        [LanLocal("Hull index rebuilt after movement")] readonly ShotSystem projectiles=new();

        // A blast asks for the whole rectangle. A grenade can also drop beside its first contact.
        internal List<Person> ShotHulls(Vector2 a,Vector2 b,bool alongShot=false,float stray=0) =>
            projectiles.Query(this,a,b,alongShot,stray);

        sealed class ShotSystem
        {
            // Observation sectors can predate motion. Snapshot only the chassis,
            // after ResolveHulls, and recheck live wreck status on every query.
            Person[] cells;
            readonly List<int> occupied=new(32);
            int indexedAt=-1, count;
            ulong columns;
            float reach;
            readonly List<Person> candidates=new();

            void Index(Skirmish game)
            {
                cells??=new Person[game.sectors.Length];
                foreach (int cell in occupied) cells[cell]=null;
                occupied.Clear();
                columns=0;
                foreach (var p in game.vehicles)
                {
                    if (!p.HullPresent) continue;
                    int cell=game.SectorAt(p.Position);
                    p.NextHull=cells[cell];
                    if (p.NextHull==null)
                    {
                        occupied.Add(cell);
                        columns|=1UL<<ObserverColumn(p.Position.x);
                    }
                    cells[cell]=p;
                    reach=Mathf.Max(reach,p.ShotReach);
                }
                indexedAt=game.Ticks;
                count=game.vehicles.Count;
            }

            internal List<Person> Query(Skirmish game,Vector2 a,Vector2 b,bool alongShot,float stray)
            {
                if (indexedAt!=game.Ticks || count!=game.vehicles.Count) Index(game);
                candidates.Clear();
                if (occupied.Count==0) return candidates;
                var margin=Vector2.one*(reach+stray+.01f);
                var low=Vector2.Min(a,b)-margin;
                var high=Vector2.Max(a,b)+margin;
                if ((columns&ColumnMask(low.x,high.x))==0) return candidates;
                var (x0,x1,y0,y1)=game.ShotCells(low,high);
                double slope=alongShot ? ShotSlope(b-a) : 0;
                for (int y=y0;y<=y1;y++)
                {
                    var (first,last)=game.ShotRow(y,x0,x1,a,slope,margin.x+SectorPad);
                    for (int cell=first;cell<=last;cell++)
                    for (var p=cells[cell];p!=null;p=p.NextHull)
                    {
                        if (p.Position.x<low.x || p.Position.x>high.x || p.Position.y<low.y || p.Position.y>high.y ||
                            !p.HullPresent) continue;
                        if (alongShot)
                        {
                            // Rockets curve vertically. Their ground track still follows the unflown segment.
                            float radius=p.ShotReach+stray+.01f;
                            if ((p.Position-Battlefield.NearestOnLine(p.Position,a,b)).sqrMagnitude>radius*radius) continue;
                        }
                        candidates.Add(p);
                    }
                }
                return candidates;
            }

            internal void Advance(Skirmish game)
            {
                indexedAt=-1;
                var history=game.shots;
                int expired=0;
                while (expired<history.Count && game.Ticks-history[expired].Tick>history[expired].HistoryTicks) ++expired;
                if (expired>0)
                {
                    foreach (var (_,picture) in game.pictures) picture.Shots.RemoveRange(0,expired);
                    game.AllShots.RemoveRange(0,expired);
                }
                var flights=game.travelling;
                // Flights overlap. A later tracer can arrive ahead of a rocket.
                for (int i=flights.Count-1;i>=0;--i)
                {
                    var round=flights[i];
                    round.index-=expired;
                    if (game.Ticks<=round.shot.Tick) { flights[i]=round; continue; }
                    AdvanceFlight(game,ref round,out int seat);
                    PassingCrews(game,round.shot,round.shooter);
                    if (game.Ticks<round.shot.LandingTick) { flights[i]=round; continue; }
                    flights.RemoveAt(i);
                    var landed=game.Impact(round.shot,round.recipient,round.wall,round.head && round.recipient==round.target,
                        round.rake && round.shot.Charge==null ? FireMode.Suppress : FireMode.Measured,round.index,shooter:round.shooter,
                        seat:seat);
                    // What a hit has done is counted when everybody has fired. The crew calls it then.
                    if (landed.Strike!=Strike.Armor) game.Shout(round.recipient ?? round.target,landed);
                }
            }

            const float SwingTicks=4; // By eye.

            static void AdvanceFlight(Skirmish game,ref Flight round,out int seat)
            {
                var shot=round.shot;
                var target=round.target;
                int elapsed=game.Ticks-shot.Tick-1;
                float after=round.time*shot.Fraction(elapsed);
                // A broken track leaves the last aim in place. A seeker commits in the final third.
                if (round.guided)
                {
                    var shooter=round.shooter;
                    // The missile's own, for the one who sent it may have his rifle in his hands again.
                    bool seeks=shooter.Team.Stats.SharedObserver || shot.Launcher?.Seeks==true;
                    // An air missile follows the heat it sees. A house or a hill between them hides the aircraft to the last.
                    var nose=ShotPath.At(shot.Muzzle,round.aim,shot.Bend,after);
                    bool seen=shot.Launcher?.Air!=true || target.Airborne && game.Map.ClearViewAt(target.Position,
                        target.Flight.Level+target.Team.Vehicle.Plates.Rotor.y,nose.Ground(),nose.y);
                    round.guided=target.Mobile && seen && (seeks ?
                        elapsed*3>=shot.FlightTicks*2 || game.Map.ClearSmoke(ShotPath.At(shot.Muzzle,round.aim,shot.Bend,after),game.DirectPoint(target)) :
                        shooter.Mobile && shooter.Target==target && (shooter.Flight!=null || shooter.Velocity.sqrMagnitude<=.04f) &&
                        (shooter.Launcher ? shooter.Guiding(game.Ticks) && !shooter.Pinned && !shooter.Ducked : shooter.Crew.Occupant(1)>=0) &&
                        new Look(shooter,game.Ticks).Sees(game.Map,target,false));
                    if (round.flares!=0 && game.Ticks>=round.flares)
                    {
                        round.flares=0;
                        // Once the seeker has committed, flares come too late.
                        if (game.Helicopters.ThrowFlares(target,shot) is Vector3 star && elapsed*3<shot.FlightTicks*2) round.burning=star;
                    }
                    else if (round.burning is Vector3 star && elapsed*3>=shot.FlightTicks*2)
                    {
                        // It commits to one of them. A pilot who has flown clear of his flares by a whole aircraft has the best
                        // chance, one who hovers beside them the worst.
                        float clear=(target.Position-star.Ground()).magnitude/target.Team.Vehicle.Airframe.Length-1;
                        if (round.guided && target.Roll()<LauncherSpec.Fooled*Mathf.Clamp01(clear))
                        {
                            round.guided=seeks=false;
                            // Up to here it swung after the aircraft, and it keeps that speed across its own way too. This is where
                            // it was a tick ago, when the aim was one further back.
                            round.turned=elapsed;
                            round.pace=after-round.time*shot.Fraction(elapsed-1);
                            var swing=HullPoint(game.Map,target,shot.Muzzle,game.DirectPoint(target),round.lofted)-round.aim;
                            round.aim-=swing;
                            round.course=round.aim-shot.Muzzle+shot.Bend/(round.time*round.time)*(1-2*after)+
                                swing*(after/round.pace);
                        }
                        else round.burning=null;
                    }
                    if (round.guided)
                        round.aim=HullPoint(game.Map,target,shot.Muzzle,game.DirectPoint(target),round.lofted);
                    else if (seeks)
                        round.range=0; // End at the last fix instead of extending the ray past the hidden hull.
                }
                Vector3? bend=null;
                if (round.course is Vector3 way && after>0)
                {
                    // From where it is it turns to the flare on one circle at its own speed, flies through it and straight on. It
                    // takes the first ticks to swing its tail out. Its path is drawn from the launcher, so take the one curve from
                    // there that runs through this place in this direction.
                    var from=ShotPath.At(shot.Muzzle,round.aim,shot.Bend/(round.time*round.time),after);
                    float speed=way.magnitude, flown=speed*round.pace;
                    if (round.burning is Vector3 lure)
                    {
                        var to=lure-from;
                        float ahead=Vector3.Dot(to,way)/speed, far2=to.sqrMagnitude;
                        // Half the angle a chord makes with its circle is what the circle turns along it.
                        if (ahead<flown) round.burning=null;
                        else way=(way+(to*speed-way*ahead)*(2*flown/far2*Mathf.Min(1,(elapsed-round.turned)/SwingTicks))).normalized*speed;
                    }
                    round.course=way;
                    var curve=(from-shot.Muzzle-way*after)/(after*after);
                    round.aim=shot.Muzzle+way-curve*(1-2*after);
                    bend=curve;
                }
                // Trace to the incoming face even when the chassis now overlaps
                // the old aim point. A wreck remains solid until it is removed.
                bool armor=round.intended==Strike.Armor;
                bool person=round.intended==Strike.Person;
                bool body=person && round.window==null && target.Mobile && !target.Inside && !target.Team.Isolated;
                bool open=round.seat>=0 && target.StillExposed(game.Map,round.seat,shot.Muzzle.Ground(),round.aim);
                bool continueRay=armor && !open || person && (round.window==null || after>1 || !target.Mobile ||
                    !target.AtPost || target.Building!=round.window || target.Ducked ||
                    (round.window.PortOrigin(target.Post)-round.aim.Ground()).sqrMagnitude>.0001f);
                // One that went for a flare has missed: the way it still points as it begins to turn is not the way it will fly.
                var path=ShotPath.Remaining(game.Map,shot.Muzzle,round.aim,shot.Weapon==Weapon.Launcher,after,
                    continueRay ? round.range : 0,game,round.shooter,target,body || armor && !open && bend==null && target.HullPresent,lofted:round.lofted,bend:bend);
                // A ducking rider can leave the cab on the ray. Only a clear trace to him keeps the seat.
                seat=open && path.ReachedAim ? round.seat : -1;
                if (seat>=0) path.Contact=target;
                bool through=continueRay || round.intended==Strike.Pass;
                bool pass=path.PassesTarget(through);
                var miss=pass ? Strike.Pass : through || path.Ground ? Strike.Ground : round.intended;
                var strike=path.Wall!=null ? Strike.Wall : path.StrikeAt(!pass && path.Contact!=null,miss);
                var recipient=path.Contact ?? (strike==Strike.Person ? target : null);
                if (shot.Weapon==Weapon.Launcher && strike==Strike.Armor && game.Ticks>=shot.LandingTick &&
                    game.InterceptMissile(recipient,round,after,ref path))
                {
                    // Release the plate's reserved damage through the normal change of recipient.
                    recipient=null;
                    strike=Strike.Ground;
                }
                // Ignore sub-millimetre jitter in flight, then publish the exact face.
                bool unchanged=bend==null && recipient==round.recipient && strike==shot.Strike && shot.WallId==(path.Wall?.Id ?? -1) &&
                    shot.SameArmorDamage(path) &&
                    (game.Ticks<shot.LandingTick ? (shot.Impact-path.Point).sqrMagnitude<.000001f :
                        shot.Impact.Equals(path.Point) && shot.ImpactNormal==path.Normal && shot.Material==path.Material);
                if (unchanged && strike is not (Strike.Armor or Strike.Person) && (game.sides.Length==2 || game.Ticks<shot.LandingTick)) return;

                // Sight can break or return even when the same plate stays on the ray.
                int Vehicle(int side) => strike==Strike.Armor ? Shot.Handle(recipient,side) : -1;
                int index=round.index;
                bool transferred=round.recipient!=recipient;
                var next=unchanged ? shot : new Shot(shot,path,strike,Vehicle(1),elapsed,after,transferred,round.pace);
                if (!unchanged) game.AllShots[index]=new Shot(next,game.AllShots[index],Vehicle(game.Viewer));
                foreach (var (side,picture) in game.pictures)
                {
                    var cue=side==1 ? next : new Shot(next,picture.Shots[index],Vehicle(side));
                    picture.Shots[index]=game.ShotReport(cue,recipient,side,round.aim);
                }
                if (unchanged) return;
                if (round.recipient!=null) round.recipient.PendingArmorDamage-=shot.ArmorDamage;
                round.recipient=recipient;
                if (recipient!=null) recipient.PendingArmorDamage+=next.ArmorDamage;
                if (round.guided) round.shooter.GuideThrough(next.LandingTick);
                round.shot=next;
                round.time=path.Time;
                round.wall=path.ImpactWall(strike,recipient);
            }

            // Test only the part flown this tick. A crew reacts at closest approach, once per pass.
            internal static void PassingCrews(Skirmish game,in Shot shot,Person shooter)
            {
                int elapsed=game.Ticks-shot.Tick;
                bool flight=shot.Travelling;
                var a=flight ? ShotPath.At(shot.Muzzle,shot.Impact,shot.Bend,shot.Fraction(elapsed-1)) : shot.Muzzle;
                var b=flight ? ShotPath.At(shot.Muzzle,shot.Impact,shot.Bend,shot.Fraction(elapsed)) : shot.Impact;
                var travel=b-a;
                float length=travel.sqrMagnitude;
                if (length==0) return;
                foreach (var hull in game.ShotHulls(a.Ground(),b.Ground(),true,Laws.PassRadius))
                {
                    if (!game.Hostile(hull.Team.Side,shot.Side) || !hull.Mobile) continue;
                    var centre=game.DirectPoint(hull);
                    float along=Vector3.Dot(centre-a,travel);
                    if (flight && (elapsed>1 && along<=0 || game.Ticks<shot.LandingTick && along>length)) continue;
                    float d=Laws.MissSquared(a,travel,length,centre,out var near);
                    if (d>=Laws.PassRadius*Laws.PassRadius || !game.Map.PressureReaches(near,centre)) continue;
                    // A round as big as that shows the line it came along. A rifle's cracks past the man at an open gun.
                    bool heavy=shot.Weapon is Weapon.Launcher or Weapon.Cannon or Weapon.Autocannon;
                    hull.TakeCover(game.Ticks,shooter,heavy ? -travel.Ground().normalized : hull.HearsCrack(shot.Muzzle.Ground()),heavy);
                }
            }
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

        // Aimed small arms also account for the shooter's own squad.
        // After firing, a crossing body stops the round even in smoke.
        internal void Intercept(ref ShotPath path,Vector3 from,Vector3 aim,Vector2 a,Vector2 b,
            Person shooter,Person target,in Look look=default)
        {
            bool friendlyOnly=look.Observer!=null;
            Debug.Assert(!friendlyOnly || look.Observer==shooter);
            if (path.MissDepth>0 && !path.FootLane(shooter)) b+=(b-a).normalized*path.MissDepth;
            var delta=b-a;
            double slope=ShotSlope(delta);
            foreach (var hull in ShotHulls(a,b,alongShot:true,stray:path.MissRange>0 ? path.Stray : 0))
                if (hull!=target && hull!=shooter && (!friendlyOnly || !hull.Team.Hostile(shooter.Team) &&
                    // A wreck stops the round in the line itself. A miss may well end in it.
                    !(path.Miss && (hull.Health==Condition.Dead || hull.EmptyHull))) &&
                    path.CheckInterceptor(this,hull,from,aim,look)) return;

            if (indexed!=Ticks) IndexPeople();
            float reach=friendlyOnly ? ProneRear+BodyGap+path.Stray : Person.BodyReach;
            var pad=Vector2.one*(SectorPad+ProneRear+BodyGap+path.Stray);
            var low=Vector2.Min(a,b)-pad;
            var high=Vector2.Max(a,b)+pad;
            var (x0,x1,y0,y1)=ShotCells(low,high);
            int mask=friendlyOnly ? Friends(shooter.Team.Side) : NeedsAid-1;
            float reachSquared=reach*reach;
            float lengthSquared=Mathf.Max(.0001f,delta.sqrMagnitude);
            for (int y=y0;y<=y1;y++)
            {
                var (first,last)=ShotRow(y,x0,x1,a,slope,pad.x);
                for (int cell=first;cell<=last;cell++)
                for (var p=(occupants[cell]&mask)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
                {
                    if (p==shooter || p==target || friendlyOnly && p.Team.Hostile(shooter.Team)) continue;
                    var point=p.Position;
                    if (point.x<low.x || point.x>high.x || point.y<low.y || point.y>high.y) continue;
                    if (ShotPath.GapSquared(point,a,delta,lengthSquared)>reachSquared ||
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
            aloft=0;
            foreach (var p in people)
            {
                if (p.Team.Safe || p.Team.Isolated || p.Aboard) continue;
                int i=SectorAt(p.Position);
                byte side=SideBit(p.Team.Side);
                if (p.Airborne) aloft|=side;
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
            var pad=Vector2.one*radius;
            var (left,right,bottom,top)=ShotCells(center-pad,center+pad);
            return new RectInt(left,bottom,right+1-left,top+1-bottom);
        }

        // Everybody near a place, row by row and in the order of each sector's list. A mask skips sectors without those sides.
        // The callers still measure the distance themselves.
        Neighbours PeopleNear(Vector2 center,float radius,int mask=-1) => new(this,Nearby(center,radius),mask);

        struct Neighbours
        {
            readonly Skirmish game;
            readonly int mask, width, stop;
            int row, cell;
            public Person Current { get; private set; }

            internal Neighbours(Skirmish game,RectInt area,int mask)
            {
                this.game=game;
                this.mask=mask;
                width=area.width;
                stop=area.yMax*game.Columns+area.x;
                row=(area.y-1)*game.Columns+area.x;
                cell=row+width;
                Current=null;
            }

            public readonly Neighbours GetEnumerator() => this;

            public bool MoveNext()
            {
                Current=Current?.NextInSector;
                while (Current==null)
                {
                    if (++cell<row+width)
                    {
                        if ((game.occupants[cell]&mask)!=0) Current=game.sectors[cell];
                        continue;
                    }
                    if ((row+=game.Columns)>=stop) return false;
                    cell=row-1;
                }
                return true;
            }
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
        internal bool WitnessedLoss(int key,int tick)
        {
            var picture=Picture(Viewer);
            int i=picture.WreckIndex(key);
            return i>=0 && picture.Wrecks[i].Witnessed && picture.Wrecks[i].Motion.DamageTick==tick;
        }

        // Audio-only totals: no hidden actors, positions or intel leave the sim.
        internal int UnseenLosses => Picture(Viewer).UnseenLosses;
        internal int UnseenBursts => Picture(Viewer).UnseenBursts;
        internal int UnseenHeavy => Picture(Viewer).UnseenHeavy;
        int countedLossTick=-1;

        internal void RecordWrecks()
        {
            foreach (var (side,picture) in pictures) RecordWrecks(picture,side);
            countedLossTick=Ticks;
        }

        void RecordWrecks(BattlePicture picture,int side)
        {
            var contacts=GroundContacts(side);
            for (int i=picture.Wrecks.Count-1;i>=0;i--)
            {
                var wreck=picture.Wrecks[i];
                // Taking the hull or building over it must not erase it until
                // a witness sees the spot again. Vehicle keys are roster indices.
                var hull=people[wreck.Key];
                var at=wreck.Motion.Position;
                // Follow a visible slide without losing the original witness to the kill.
                if (wreck.Motion.Dead && hull.HullPresent && !hull.Team.Isolated &&
                    (hull.Position!=at && (!Hostile(hull.Team.Side,side) || contacts.Contains(hull)) ||
                     wreck.Motion.SalvageStage!=hull.SalvageStage && Observed(side,hull.Position)))
                    picture.Wrecks[i]=new VisibleEnemy(hull,1,Ticks,seenAt:wreck.SeenAt);
                else if ((hull.Scrapped || hull.Position!=at) &&
                    (Observed(side,at) || BuiltOver(at,side))) picture.Wrecks.RemoveAt(i);
            }
            foreach (var p in vehicles)
            {
                if (p.Mobile || p.Team.Isolated || !p.HullPresent) continue;
                bool own=!Hostile(p.Team.Side,side);
                int index=own ? picture.WreckIndex(p.Key) : -1;
                bool seen=!own ? contacts.Contains(p) : index<0 && p.Health==Condition.Dead ||
                    (index<0 || !picture.Wrecks[index].Motion.Dead) && Observed(side,p.Position);
                if (seen) picture.Remember(p,Ticks);
                else if (!own && p.DamageTick==Ticks && p.Health==Condition.Dead && countedLossTick!=Ticks) ++picture.UnseenLosses;
            }
        }

        // A tent hides the ground under it. Whoever knows the site knows that no hull is left there.
        // Where a vehicle can still stand nothing was built, such as on the street beside a converted house.
        bool BuiltOver(Vector2 at,int side)
        {
            if (Map.Routes.Free(at,Travel.Wheel)) return false;
            foreach (var force in sides)
                foreach (var site in force.Sites)
                    if (site.SeenBy(side) && InRect(at,site.Position,site.Yaw,site.Plan.Width,site.Plan.Depth,2.7f)) return true;
            return false;
        }

        [LanLocal("Observer index rebuilt for each contact sweep")] readonly Sight witnesses=new();

        // Take the view before a body is carried from a window to the door. Finder: those who stand over him.
        internal void ReportLoss(Person enemy,Section finder=null)
        {
            foreach (var side in sides)
            {
                int told=1<<(side.Side&31);
                if (!enemy.Team.Hostile(side.Side) || (enemy.LossTold&told)!=0) continue;
                var sight=enemy.SightFor(side.Side);
                var witness=finder?.Side==side.Side ? finder : null;
                if (witness==null && !witnesses.Observe(this,enemy,side.Side,ref sight,null,true)) continue;
                witness??=sight.Witness?.Team;
                if (witness==null)
                    foreach (var team in Allies(side.Side))
                        if (team.Role==Role.Drone && DroneSees(team,enemy)) { witness=team; break; }
                if (witness==null) continue;
                enemy.LossTold|=told;
                int key=enemy.Key, at=Ticks;
                bool tank=enemy.Team.Role==Role.Tank;
                var payload=new LanHash(RadioEvent.Loss);
                payload.Add(key); payload.Add(at);
                RadioFor(witness.Side).Report(witness,Supported(witness),payload,()=>
                {
                    var desk=Desk(witness.Side);
                    desk.ConfirmLoss(key,at,Ticks,tank);
                    desk.Ally?.ConfirmLoss(key,at,Ticks,tank);
                });
                if (Desk(witness.Side).Ally!=null) return;
            }
        }

        // Allied participants are always identified. Only an enemy needs a witness.
        bool ActorVisible(Person actor,int side,bool record=true) =>
            !Hostile(actor.Team.Side,side) || Visible(actor,side,record);

        bool Visible(Person enemy,int side,bool record=true) =>
            witnesses.Observe(this,enemy,side,ref enemy.SightFor(side),null,record);

        // Columns beyond the mask share its last bit and still get exact range checks.
        static int ObserverColumn(float x) => Mathf.Clamp((int)x/Sector,0,63);
        static ulong ColumnMask(float low,float high) =>
            ulong.MaxValue<<ObserverColumn(low) & ulong.MaxValue>>(63-ObserverColumn(high));

        // A whole side can converge on one row, each in a separate range.
        void ReserveObservers(int side,List<Section> teams)
        {
            foreach (var (viewer,picture) in pictures)
            {
                if (!Hostile(viewer,side)) picture.ObserverSlots+=teams[^1].People.Length;
                else if (picture.Contacts.Capacity<people.Count) picture.Contacts.Capacity=people.Capacity;
                // Also for an army that has nobody on the field yet. It is asked what it sees all the same.
                witnesses.Reserve(picture.ObserverSlots,Rows);
            }
        }

        // Shared only during one uninterrupted contact sweep. Events use a fresh look.
        sealed class Sight
        {
            Look[] observers;
            (Vector2 min,Vector2 max,float radiusSquared,int first,int end,ulong columns)[] bounds;
            int[] rows;
            (int count,ulong columns)[] bands;
            bool ready;

            internal void Reserve(int slots,int rowCount)
            {
                if (observers!=null && slots<=observers.Length) return;
                int capacity=Mathf.NextPowerOfTwo(Mathf.Max(32,slots));
                observers=new Look[capacity];
                bounds=new (Vector2,Vector2,float,int,int,ulong)[capacity];
                rows=new int[rowCount*capacity];
                bands ??= new (int,ulong)[rowCount];
            }

            internal bool Observe(Skirmish game,Person enemy,int side,ref Person.SightMemory sight,BattlePicture batch,bool record)
            {
                var previous=sight.Witness;
                bool seen=FindWitness(game,enemy,side,batch,ref sight);
                if (record) sight.LiveWitness=sight.Witness;
                else if (batch==null) sight.Witness=previous; // An event query cannot change a preview.
                return seen;
            }

            int ObserverRow(float y) => Mathf.Clamp((int)y/Sector,0,bands.Length-1);
            void IndexObservers(int group,int first,int end,Vector2 min,Vector2 max)
            {
                float reach=observers[first].SearchRadius+.01f; // Round the search bounds outwards.
                ulong columns=ColumnMask(min.x-reach,max.x+reach);
                bounds[group]=(min,max,reach*reach,first,end,columns);
                int last=ObserverRow(max.y+reach);
                for (int row=ObserverRow(min.y-reach);row<=last;row++)
                {
                    ref var band=ref bands[row];
                    band.columns|=columns;
                    rows[row*bounds.Length+band.count++]=group;
                }
            }

            // A single clear view is sufficient. Try the previous witness first.
            // Sorting by distance used to exclude a farther, unobstructed observer.
            bool FindWitness(Skirmish game,Person enemy,int side,BattlePicture sweep,ref Person.SightMemory sight)
            {
                var prior=sight.LiveWitness;
                sight.Witness=prior;
                if (prior!=null && prior.Mobile && !prior.Team.Isolated && new Look(prior,game.Ticks,true).Sees(game.Map,enemy)) return true;
                sight.Witness=null;
                if (enemy.Storming && enemy.Building.Onlooker(game.Map,enemy,side) is { } inside) { sight.Witness=inside; return true; }
                foreach (var force in game.sides)
                    if (!game.Hostile(force.Side,side))
                        foreach (var drone in game.Picture(force.Side)?.Drones ?? game.Teams(force.Side))
                            if (drone.Role==Role.Drone && game.DroneSees(drone,enemy)) return true;
                // All remaining ground witnesses see the same posture at this instant.
                if (Look.Hidden(enemy)) return false;
                float? exposure=null;
                var point=enemy.Aperture;
                // The bands reach as far as somebody on the ground is seen. The few in the air are asked for one by one.
                bool batch=sweep!=null && !enemy.Airborne;
                if (!batch || !ready)
                {
                    int groups=0,count=0;
                    if (batch)
                    {
                        // Only the live row prefixes can reach this pass's observers.
                        Debug.Assert(observers.Length>=sweep.ObserverSlots);
                        System.Array.Clear(bands,0,bands.Length);
                    }
                    foreach (var team in game.Allies(side))
                    {
                        if (team.Isolated || team.Safe) continue;
                        int start=count;
                        Vector2 min=default,max=default;
                        foreach (var p in team.People)
                        {
                            // A new witness needs an open view, whether or not they carry a weapon.
                            if (!p.Mobile || p.Ducked || p.Inside && !p.WatchingPost) continue;
                            var look=new Look(p,game.Ticks,true);
                            if (batch)
                            {
                                // A straggler or a marksman mustn't enlarge the whole squad's search.
                                if (count>start && (look.Radius!=observers[start].Radius ||
                                    DistanceSquared(look.Eye,observers[start].Eye)>Sector*Sector))
                                {
                                    IndexObservers(groups++,start,count,min,max);
                                    start=count;
                                }
                                min=count==start ? look.Eye : Vector2.Min(min,look.Eye);
                                max=count==start ? look.Eye : Vector2.Max(max,look.Eye);
                                observers[count++]=look;
                            }
                            else if (look.TryWitness(game.Map,enemy,ref sight,point,ref exposure)) return true;
                        }
                        if (count>start) IndexObservers(groups++,start,count,min,max);
                    }
                    if (!batch) return false;
                    ready=true;
                }
                int row=ObserverRow(point.y), offset=row*bounds.Length;
                ref readonly var band=ref bands[row];
                ulong column=1UL<<ObserverColumn(point.x);
                if ((band.columns & column)==0) return false;
                // Use the same lit opening as the individual sight test.
                float factor=enemy.AtPost ? Laws.Square(exposure??=Laws.Silhouette(enemy,game.Ticks)) : 1;
                for (int j=0;j<band.count;j++)
                {
                    ref readonly var group=ref bounds[rows[offset+j]];
                    if ((group.columns & column)==0) continue;
                    // The nearest point in the eye bounds is at least as close as any eye.
                    float dx=point.x-Mathf.Clamp(point.x,group.min.x,group.max.x);
                    float dx2=dx*dx;
                    float limit=group.radiusSquared*factor;
                    if (dx2>limit) continue;
                    float dy=point.y-Mathf.Clamp(point.y,group.min.y,group.max.y);
                    if (dx2+dy*dy>limit) continue;
                    for (int i=group.first;i<group.end;i++)
                        if (observers[i].TryWitness(game.Map,enemy,ref sight,point,ref exposure)) return true;
                }
                return false;
            }

            // Opening formations and replays may sample a picture without retaining sight.
            internal void SampleContacts(Skirmish game,BattlePicture picture,int side,bool record)
            {
                picture.Contacts.Clear();
                ready=false;
                foreach (var force in game.sides)
                {
                    if (!game.Hostile(force.Side,side)) continue;
                    int slot=Person.SightSlot(side,force.Side);
                    foreach (var team in game.Teams(force.Side))
                    {
                        if (team.Isolated || team.Safe) continue;
                        foreach (var p in team.People)
                        {
                            if (p.Recovered || p.Cleared) continue;
                            ref var sight=ref p.SightAt(slot);
                            if (game.Ticks<sight.NextLook) continue;
                            if (Observe(game,p,side,ref sight,picture,record)) picture.Contacts.Add(p);
                            // A new view need not produce a target or even a report.
                            else if (record) sight.NextLook=game.Ticks+1;
                        }
                    }
                }
                picture.SampledAt=game.Ticks;
                // Camera previews must never redirect a squad.
                if (!record) return;
                Person seen=null;
                foreach (var team in game.Teams(side))
                {
                    // Whoever is after a vehicle hears where it stands by now.
                    if (team.Accepted.Quarry is Sighting prey && ContactByKey(picture.Contacts,prey.Key) is { Mobile:true } found)
                        team.Accepted.Quarry=new Sighting(found,game.Ticks,prey.Source);
                    if (team.ForcedTarget is not Sighting target) continue;
                    // A group order can direct several teams at the same contact in this sample.
                    if (seen==null || seen.Key!=target.Key) seen=ContactByKey(picture.Contacts,target.Key);
                    if (seen!=null && seen.Mobile)
                    {
                        team.ForcedTarget=new Sighting(seen,game.Ticks,target.Source);
                        if (team.Pursuing) game.CloseIn(team,seen);
                    }
                    // The walk to a firing place may still be on the radio. Both end once it is heard.
                    else if (seen!=null) { if (!team.AwaitingOrder(game.Desk(side).Units[team.Id])) game.EndTarget(team); }
                    // Their own way there may lead behind a house for a while, and a gunship comes round for the next run.
                    else if (!Sighting.Recent(target.At,-1,game.Ticks) && !(team.Pursuing && team.Leader.Flight is { Running:true }) &&
                        !(team.Pursuing && team.Accepted.Purpose==MovePurpose.Attack && team.MembersInTransit)) game.LoseTarget(team);
                }
            }
        }

        static Person ContactByKey(List<Person> contacts,int key)
        {
            foreach (var p in contacts)
                if (p.Key==key) return p;
            return null;
        }

        internal Tempo TempoOf(Group g) => Registered(g) ? Team(g).Tempo : Tempo.Auto;
        bool Stealthy(Group g) => TempoOf(g)==Tempo.Quiet;

        internal string TempoOrder(Group unit,Tempo tempo)
        {
            if (tempo>Tempo.Quiet) return BattleOrder.Failed;
            if (!Orderable(unit) || !unit.Stats.Human) return "Select infantry on foot";
            var team=Team(unit);
            bool enabled=tempo==Tempo.Quiet, was=team.Stealth;
            team.SetTempo(tempo);
            if (was==enabled) return null;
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
                if (!Hostile(side,team.Side)) continue;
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
            if (picture.SampledAt!=Ticks) witnesses.SampleContacts(this,picture,side,record:false);
            return picture.Contacts;
        }

        internal bool ObservedCrew(int key,Vector2 from) =>
            ContactByKey(GroundContacts(Viewer),key)?.HasOpenTarget(from)==true;

        public void VisibleEnemies(float fraction,List<VisibleEnemy> samples)
        {
            // VisibleHelper resolves a pair against the exact list just sampled.
            visibleAt=Ticks;
            visibleSide=Viewer;
            samples.Clear();
            fraction=Mathf.Clamp01(fraction);
            foreach (var p in GroundContacts(Viewer))
                samples.Add(new VisibleEnemy(p,p.SightFor(Viewer).NextLook==Ticks ? 1 : fraction,Ticks,Viewer));
            // Nobody has to find an ally first.
            foreach (var team in Allies(Viewer))
                if (team.Side!=Viewer && !team.Isolated && !team.Safe)
                    foreach (var p in team.People)
                        if (!p.Recovered && !p.Aboard && !p.Cleared) samples.Add(new VisibleEnemy(p,fraction,Ticks));
        }

        void ExpireGrenades(List<Grenade> records)
        {
            for (int i=records.Count-1;i>=0;--i)
                if (Ticks-records[i].Explosion>Grenade.RetentionTicks) records.RemoveAt(i);
        }

        void CombatStep()
        {
            // Movement just ran. A driver who has pulled away must be back at the wheel before anyone fires.
            foreach (var hull in vehicles)
                if (hull.Crew.Wounds!=0 && hull.Mobile && !hull.CrewLost && hull.Flight==null &&
                    (hull.Team.Vehicle.OpenSeats.Length!=0 || hull.Stations!=null))
                    hull.Crew.Relieve(hull.Team,DoorStationary(hull.Team),Ticks<hull.ShelterCrewUntil);
            wounds.Choosing=true;
            projectiles.Advance(this);
            ReviewSuppression();
            foreach (var p in people)
            {
                if (Ticks<=1) p.NextCheck=p.NextTurn(Ticks);
                if (p.Team.Stats.Unarmed || Profile.Battery(p.Team.Role)) continue;
                if (p.Team.Stats.Human || p.Team.Stats.MountedGun) p.AdvanceReload(Ticks);
                p.Cover(Ticks);
                if (p.Team.Stats.Human) { p.Settle(Ticks); p.Prime(); }
            }
            if (Ticks%Person.ScanInterval==0)
                foreach (var f in turns)
                foreach (var team in Teams(f.Side))
                    if (team.Lying) KeepAmbush(team);
                    else if (team.HoldFire) CueAmbush(team);
            foreach (var f in turns)
            foreach (var team in Teams(f.Side))
            foreach (var p in team.People)
            {
                if (p.Team.Stats.Unarmed || Profile.Battery(p.Team.Role)) continue;
                if (p.Loading!=Person.Tube.Ready) p.ChangeTube(Map,Ticks);
                if (p.TakingTube || p.BringingTube) continue;
                if (p.Member.CarriesLauncher && (Ticks+p.ScanTurn)%Person.ScanInterval==0) p.LauncherCalled=CallsLauncher(p);
                var (look,d)=p.Track(Map,Ticks,this);
                bool drawing=(p.HasTube || p.Member.CarriesLauncher) && p.PreparingTube(Ticks);
                if (p.PreparingAttack(Ticks)) WarnCrew(p);
                if (drawing) continue;
                if (p.Raking.HasValue) p.Raking=null;
                else if (p.Team.Stats.Human && p.Target==null && Ticks>=p.LookUntil) p.GunSlope=0;
                if (FollowsDown(p)) continue;
                if (!p.AtGunControls && (dives.Count>0 || scoutGuns.Count>0) && DefendFromDrone(p)) continue;
                // Keep the thrower's turn toward the report between assault reviews.
                if (Ticks<p.VolleyUntil) continue;
                if (!p.AtGunControls && p.Rakes(Ticks) && p.Team.FireMark is { } area)
                {
                    if (p.Team.Vehicle!=null) { RakeFromHull(p,area); continue; }
                    if (p.OnMark) { SuppressPosition(p,area); continue; }
                }
                if (p.Team.Vehicle?.Gun!=null)
                {
                    // Until the gunner has made out the one he was told to hit, the round goes where the player points.
                    if (p.AtGunControls && p.Trigger && (p.GunContact<0 || p.Target?.Key==p.GunContact && Ticks<p.AcquiredAt)) { AimAtPoint(p); continue; }
                    if (p.Target!=null) p.RiseToGun(Ticks);
                    if (!p.AtGunControls && p.PicksSector(Ticks)) WatchSector(p);
                    if (!p.Traverse(Ticks,p.AtGunControls ? p.GunPoint-p.Position : default) || p.Ammo==0) continue;
                    if (!p.Triggered(p.Target) || p.Aside==OwnStep.Fire && p.Walking && !p.AtGunControls) continue;
                    if (!ClearsDeck(p))
                    {
                        if (p.Stations==null) MakeRoomForGun(p);
                        continue;
                    }
                }
                // They come closer first.
                if (p.Team.Stalks==Section.Stalking.Closing) continue;
                // A just-seen man across a wall need not offer a clear rifle shot.
                if (p.Target==null && p.Grenades>0 && p.Seen is Sighting seen && Ticks-seen.At<Person.ScanInterval &&
                    seen.Stats.Human && seen.Post<0 &&
                    ShortThrow(p,seen.Position) && TryLob(p,seen.Position)) continue;
                // Below the bank he can risk a look on his last sighting. He must see the target again to fire.
                if (p.Target==null && p.Hidden && p.Sheltered && !p.Team.HoldFire && !p.Inside && !p.Walking && p.Team.OrderedStance==null &&
                    !p.Launcher && p.Member.HandWeapon!=Weapon.Marksman && p.WeaponAvailable && p.Ready(Ticks) &&
                    p.Seen is Sighting last && Ticks-last.At<Person.ContactMemory && (last.Position-p.Position).sqrMagnitude<=p.RangeSquared)
                {
                    p.DareShot(Ticks);
                    continue;
                }
                // Cover already governs the time spent below the sill.
                if (!p.ReadyToFire(Ticks) || p.AwaitsOpener(Ticks) || p.Team.Stalks==Section.Stalking.Aiming) continue;
                var enemy=p.Target;
                // Keep tracking until impact, but save the next round if the
                // hits already on their way will finish this vehicle.
                if (enemy.LethalHitPending) continue;
                if (!Person.InGunRange(p.Team.Stats,p.Team.Vehicle,d)) continue;
                int tube=p.Team.Role==Role.Tank ? p.Team.Vehicle.TubeIndex : -1;
                if (tube>=0 && !p.WeaponHeld(VehicleMount.Tube) &&
                    p.Stations[tube].Target==enemy && p.Stations[tube].AimTicks>=p.Team.Vehicle.Secondary[tube].Gun.SettleTicks &&
                    p.Stations[tube].Ready<=Ticks) continue;
                // A dart is for armour. A machine gun will do for a man it reaches.
                if (p.Team.Role==Role.Tank && !p.NextBlast && enemy.Team.Stats.Human && MachineGunReaches(p,enemy)) continue;
                // Traverse changes the live bearing, not either aperture.
                Debug.Assert(look.Observer==p && d==(p.Aperture-enemy.Aperture).sqrMagnitude);
                // Now and then a pinned man dares it. From the next tick he comes up like anyone else, and he fires if he still can.
                if (p.Pinned && !p.Exposed)
                {
                    p.DareShot(Ticks);
                    continue;
                }
                bool suppressing=p.ShouldSuppress(enemy,Ticks);
                if (!suppressing && p.SettlingOnMarch(d)) continue;
                if (suppressing && p.Burst>0 && p.PersonalFeed.Mode==FireMode.Dump)
                {
                    p.BreakBurst(Ticks);
                    if (!p.Ready(Ticks)) continue;
                }
                if (!suppressing && p.GrenadeReady(Ticks) && (Person.InThrowRange(d) ||
                    enemy.Team.Stats.Human && !enemy.Inside && !p.Inside && ShortThrow(p,enemy.Aperture)) &&
                    TryThrow(look,enemy)) continue;
                if (!p.CanFireAt(enemy))
                { p.DropContact(Ticks); continue; }
                Vector3? firingPoint=null;
                if (FriendlyBlocks(look,enemy,ref firingPoint,out var groundAim,out bool kneel,commit:true) ||
                    kneel && !p.KneelToFire(Ticks)) continue;
                // A wounded or pinned soldier flat on a trench floor has only earth in front of the barrel.
                if (!groundAim.Checked && p.Stance==Stance.Prone && p.Sheltered && firingPoint is { } muzzle && ShotPath.First(Map,muzzle,
                    muzzle+Vector3.ClampMagnitude(DirectPoint(enemy)-muzzle,3)).Blocked) { p.NextRound=Ticks+10; continue; }
                float distance=Mathf.Sqrt(d);
                Shoot(p,enemy,distance,suppressing,exit:PrimaryExit(p),groundAim:groundAim);
                if (p.Pinned) p.Exposed=false;
                // The twin 23 mm feed releases the other barrel 30 ms later.
                // It checks its own bore.
                if (p.Burst>0 && p.NextRound==Ticks && !enemy.LethalHitPending &&
                    !FriendlyBlocks(look,enemy,ref firingPoint,out groundAim,out kneel,commit:true) && !kneel)
                    Shoot(p,enemy,distance,suppressing,exit:PrimaryExit(p),groundAim:groundAim);
            }
            foreach (var f in turns)
            foreach (var team in Teams(f.Side))
                if (team.Leader.Stations!=null) AimStations(team.Leader);
            MortarStep();
            wounds.Resolve(this);
            ResolveGrenades();
            ResolveShells();
            foreach (var force in sides)
                if (force.Air.Active) StepAir(force);
            foreach (var (side,picture) in pictures)
            {
                witnesses.SampleContacts(this,picture,side,record:true);
                ReportWork(side,picture);
            }
            RecordWrecks();
        }

        // Armour or an aircraft within reach of his launcher, or soon to be, seen by himself or reported. Not across a room,
        // and as ordered while he is told what to fire at.
        bool CallsLauncher(Person p)
        {
            if (!p.HasTube || p.Fighting) return false;
            if (p.Team.ForcedTarget is { } mark && (mark.Stats.Human || p.ATWeapon.Suits(mark.Vehicle,mark.Airborne))) return !mark.Stats.Human;
            if (p.ArmorClosing(p.Seen,Ticks) || p.ArmorClosing(p.Heard,Ticks)) return true;
            if (RadioOverride(p.Team.Side,p.Position)==false) return false;
            var desk=Desk(p.Team.Side);
            foreach (var report in desk.Contacts.Values)
                if (Ticks-report.At<CommandPost.Expiry && !desk.Withdrawn(report) && p.ForLauncher(report)) return true;
            return false;
        }

        void ResolveGrenades()
        {
            foreach (var (_,picture) in pictures) ExpireGrenades(picture.Grenades);
            ExpireGrenades(AllGrenades);
            for (int i=live.Count-1;i>=0;--i)
            {
                var (round,building,spotted,thrower)=live[i];
                bool landed=Ticks==round.Lands;
                if (!landed && Ticks<round.Explosion) continue;
                // Keep the result of our own throw through the volley, even after it leaves the live list.
                if (assaults.Count!=0 && Ticks==Mathf.Min(round.Lands,round.Explosion) &&
                    Desk(thrower.Team.Side).Units[thrower.Team.Id].Assault is { Step:AssaultStep.Grenades } plan &&
                    plan.Runners.Id==thrower.Team.Id && round.Tick>=plan.Since)
                    (plan.Landings??=new()).Add(round.Landing.Ground());
                var at=round.At(Ticks);
                var room=building?.Contains(at.Ground())==true ? building : null;
                foreach (var (side,picture) in pictures)
                {
                    if (!Hostile(side,round.Side) || spotted.Includes(side)) continue;
                    // Check the object before its witnesses duck. Never replay an unseen throw.
                    if (SeenBlast(landed ? at : at+Vector3.up,side,room))
                    {
                        picture.Grenades.Add(round.Seen());
                        spotted.Add(side);
                    }
                    else if (Ticks>=round.Explosion) ++picture.UnseenBursts;
                }
                if (Ticks<round.Explosion)
                {
                    live[i]=(round,building,spotted,thrower);
                    Scatter(round,building);
                    continue;
                }
                Blast(round,building,new HitSource(thrower,BattleCause.Grenade));
                live.RemoveAt(i);
            }
        }

        internal static float TorsoHeight(bool human,Stance stance) =>
            !human ? 2.1f : stance==Stance.Prone ? .37f : stance==Stance.Crouch ? 1.02f : 1.38f;

        // A report can locate a target without retaining a live person.
        internal static float BodyHeight(Battlefield map,Vector2 at,bool human,Stance stance) =>
            TorsoHeight(human,stance)+(human && map!=null ? map.BoardLift(at) : 0);

        internal static bool Peeking(in Motion pose,bool trench,bool moving) =>
            trench && (pose.Exposed || pose.Aiming) && pose.Stance!=Stance.Prone && !moving && !pose.Low;

        internal static float BodyHeight(Battlefield map,Person p,int tick=-1) => PostureHeight(map,p,tick,out _)+p.ClimbRise;

        static float PostureHeight(Battlefield map,Person p,int tick,out Stance stance)
        {
            bool human=p.Team.Stats.Human;
            stance=p.Inside ? p.Stance : BodyStance(map,p,tick);
            if (p.Inside) return p.FloorHeight+(human && p.Ducked ? DuckedHeight : TorsoHeight(human,stance));
            return BodyHeight(map,p.Position,human,stance)+(human ? p.Chest(stance,tick)-TorsoHeight(true,stance) : 0);
        }

        // Where a rifle is fired from, and what an enemy can aim at.
        internal static float AimHeight(Battlefield map,Person p,int tick,out Stance stance)
        {
            float height=PostureHeight(map,p,tick,out stance);
            return stance==Stance.Stand ? height+p.FireStep(map) : height;
        }

        // Down on one knee there he is hidden, and rises to look or fire.
        static bool LooksOver(Battlefield map,Vector2 at) => map.CutWeight(at)>Battlefield.TrenchBank || map.AtBags(at) ||
            map.CraterTileAt(at) && map.Craters.Shelters(at);

        internal static Stance BodyStance(Battlefield map,Person p,int tick)
        {
            var stance=p.Shape(tick);
            if (p.Team.Stats.Human && tick>=0 && stance==Stance.Crouch && map!=null &&
                (p.Exposed || tick<p.FireUntil || tick<p.LookUntil || p.Vigil>=Vigil.Watching) &&
                LooksOver(map,p.Position))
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
                var (round,building,spotted,thrower)=live[i];
                if (building==null || !building.Collapsed && building.Stage==round.SupportStage) continue;
                float after=Mathf.Max(0,Ticks-round.Release);
                Revise(i,Fly(round,round.At(Ticks),round.SpeedAt(Ticks),after,ref building),building);
            }
            for (int i=windups.Count-1;i>=0;i--)
            {
                var (actor,release,atPost)=windups[i];
                if (Ticks<release)
                {
                    if (actor.AtPost==atPost && actor.ThrowingAt(Ticks)) continue;
                    actor.ThrowInterrupted=true;
                    int thrown=live.FindIndex(x => x.thrower==actor && x.round.Release==release);
                    Revise(thrown,live[thrown].round.Dropped(Ticks-1),live[thrown].building);
                }
                windups.RemoveAt(i);
            }

            void Revise(int index,in Grenade next,Structure building)
            {
                var (_,_,spotted,thrower)=live[index];
                live[index]=(next,building,spotted,thrower);
                Replace(AllGrenades,next);
                foreach (var (side,picture) in pictures)
                    if (!Hostile(side,next.Side) || spotted.Includes(side)) Replace(picture.Grenades,next);
            }

            static void Replace(List<Grenade> records,in Grenade next)
            {
                for (int j=records.Count-1;j>=0;j--)
                {
                    var seen=records[j];
                    if (!seen.Same(next)) continue;
                    records[j]=seen.Side==0 ? next.Seen() : next;
                    return;
                }
            }
        }

        internal static Weapon DirectWeapon(Person p,in MountSpec mount) =>
            mount.Gun!=null ? mount.Weapon : p.Team.Stats.MountedGun ? Weapon.MountedGun :
            p.FiresLauncher(mount) ? Weapon.Launcher : p.Team.Vehicle!=null ? p.Team.Stats.MainWeapon :
            p.Gunner ? Weapon.Machinegun : p.Member.Sidearm.HandWeapon;

        float Variance(Person p,Weapon weapon,float distance,int prior,MountSpec station=default,float area=float.PositiveInfinity)
        {
            if (p.Team.Stats.Human)
            {
                int support=p.Gunner || p.AtPost || p.Stance==Stance.Prone ? 3 : p.Stance==Stance.Crouch ? 2 : 1;
                return Laws.Variance(weapon,distance,prior,1/p.MovementAccuracy(),p.Strain,p.Fatigue,
                    Mathf.Max(p.AimTicks,p.MinimumAim),support,weapon==Weapon.Rifle ? p.Issue.AimPower : 1,
                    experience:Mathf.Min(p.Experience,80)/80f,area:area);
            }
            float variance=Laws.Variance(weapon,distance,(station.Gun ?? p.Team.Vehicle.Gun)?.Climb(prior) ?? prior,1/p.MovementAccuracy());
            if (station.Gun==null && p.Crew.GunnerHurt || p.DamageTick>=0 && Ticks-p.DamageTick<2*Production.TicksPerSecond)
                variance*=2;
            return variance;
        }

        // Track drops unseen contacts. Suppression changes the burst here. Only area fire sweeps a mark.
        internal Laws.Pattern ShotPattern(Person p,Person enemy,float distance,Weapon weapon,int prior,
            MountSpec station,GroundAim aim=default,Vector3? muzzle=null)
        {
            var line=(enemy.Aperture-p.Aperture).normalized;
            // Its own way a crew knows. Only where the other one went since the last look is a guess.
            float crossing=Vector2.Dot(enemy.Velocity,Vector2.Perpendicular(line));
            float area;
            if (!enemy.Team.Stats.Human)
                area=Laws.Small(weapon) ? enemy.OpenArea(p.Aperture)+(enemy.Team.Armored ? 0 : ShotPath.ExposedChest) :
                    ShotPath.HullArea(enemy.Team.Vehicle,enemy.Facing,line,enemy.TurretAxis);
            else
            {
                var stance=BodyStance(Map,enemy,Ticks);
                bool sheltered=!enemy.AtPost && !enemy.Climbing &&
                    (enemy.Sheltered || Map.Sheltered(enemy.Position,out bool floor) && floor);
                area=ShotPath.BodyArea(enemy,stance,Ticks,line,aim.Upper && (!sheltered || stance==Stance.Prone));
                if (sheltered)
                {
                    if (aim.Checked) muzzle=aim.From;
                    if (!muzzle.HasValue)
                    {
                        var start=DirectPoint(p);
                        muzzle=Muzzle(p,ref start,DirectPoint(enemy),line,out _,PrimaryExit(p));
                    }
                    area=ShotPath.ShelteredArea(Map,enemy,muzzle.Value,line,stance,Ticks,area);
                }
            }
            return MovingPattern(Variance(p,weapon,distance,prior,station,area),area,crossing);
        }

        static Laws.Pattern MovingPattern(float variance,float area,float crossing,int interval=Person.ContactInterval)
        {
            // Target updates are uniform over one contact interval. Share the
            // transverse variance over two axes when circularising the pattern.
            variance+=Laws.Square(crossing*interval*Step)/24;
            return new Laws.Pattern(variance,area);
        }

        const float HeadOffset=.235f;
        Vector3 DirectPoint(Person p) => DirectPoint(p,out _);

        Vector3 DirectPoint(Person p,out Stance stance)
        {
            if (!p.AtPost)
            {
                float ground=p.Inside ? Map.SightBase(p.Position,p.Building) : p.SightGround(Map,p.Position);
                return p.Position.World(ground+AimHeight(Map,p,Ticks,out stance));
            }
            stance=p.Stance;
            var b=p.Building;
            var at=b.PortOrigin(p.Post);
            float height=p.Ducked ? DuckedHeight : b.IsRoof(p.Post) ? p.RoofRifle(Ticks) : b.PortHeight(p.Post);
            return at.World(Map.SightBase(at,b)+p.FloorHeight+height);
        }


        // The two belts alternate. Check the same bore for friendlies before spending its round.
        static VehicleMount PrimaryExit(Person p) => p.Team.Vehicle is { Plates: { TwinOffset: not 0 } } vehicle &&
            (vehicle.Gun.InFeed(p.PersonalFeed,p.Ammo)&1)!=0 ? VehicleMount.Twin : VehicleMount.Main;

        Vector3 RoofCradle(Person p,Vector2 aim,VehicleMount exit=VehicleMount.Main) =>
            RoofCradle(p.Team.Vehicle.Plates,p.Position,p.Facing,aim,p.PhysicalBed(Map),exit);

        internal static Vector3 RoofCradle(VehiclePlates plates,Vector2 position,Vector2 facing,Vector2 aim,
            (float Height,Vector2 Slope) bed,VehicleMount exit=VehicleMount.Main)
        {
            var pivot=position+facing*plates.Pivot.x+Vector2.Perpendicular(facing)*plates.Pivot.y;
            var cradle=plates.Cradle;
            if (exit==VehicleMount.Twin) cradle.z+=plates.TwinOffset;
            var at=pivot+aim*cradle.x+Vector2.Perpendicular(aim)*cradle.z;
            return at.World(bed.Height+cradle.y+Vector2.Dot(bed.Slope,at-position));
        }

        // Sample only on a confirmed sighting. The rig never follows a hidden target.
        internal float MountSlope(Person p,Person target)
        {
            var delta=DirectPoint(target)-(p.Team.Stats.Human ? DirectPoint(p) : RoofCradle(p,p.LookFacing));
            return delta.y/Mathf.Max(.1f,delta.Ground().magnitude);
        }

        bool ClearsDeck(Person p) =>
            p.Team.Vehicle.ClearsDeck(p.Facing,p.TurretFacing,p.GunSlope,p.PhysicalBed(Map).Slope);

        void MakeRoomForGun(Person hull)
        {
            if (hull.AtGunControls || hull.Target is not Person target || !hull.CanFireAt(target) || target.Ducked ||
                !hull.WeaponAvailable || hull.Team.HoldFire || hull.Team.ForcedTarget.HasValue ||
                hull.Guiding(Ticks) || hull.TravelPending || Ticks>=hull.LookUntil) return;
            var way=(target.Position-hull.Position).normalized;
            if (target.Team.Stats.Human && Vector2.Dot(way,hull.Facing)>0 &&
                hull.EvadeStrike(Map,Ticks,avoid:at=>ExposesHull(hull,at)) || (Ticks+hull.ScanTurn)%PlaceTurn!=0) return;
            // Straight on, or wherever else around here the gun gets down to him. With no way out, or on Hold, tracks bring the
            // front round to him on the spot. Over that the gun dips further than over the engine.
            if (!StepForShot(hull,target) && hull.Tracked &&
                hull.Team.Vehicle.ClearsDeck(way,way,hull.GunSlope,hull.PhysicalBed(Map).Slope)) hull.FaceFront(way);
        }

        Vector3 GunTip(Person p) => p.Building.NestMuzzle.World(Map.Natural(p.Building.Center)+p.Building.PortHeight(p.Post));

        Vector3 Muzzle(Person p,ref Vector3 start,Vector3 end,Vector2 aim,out float barrel,VehicleMount exit)
        {
            barrel=p.Team.Armored ? 2 : RifleBarrel;
            if (p.MountedNest!=null) return GunTip(p);
            if (p.AtPost) return start;
            if (p.Team.Vehicle?.Gun!=null)
            {
                start=RoofCradle(p,aim,exit);
                var plates=p.Team.Vehicle.Plates;
                if (p.Team.Stats.SharedObserver)
                {
                    var tip=plates.Exits[plates.TubeAfter(p.Ammo-1)];
                    float angle=VehicleLibrary.MissileElevation*Mathf.Deg2Rad;
                    float cos=BattleMath.Cos(angle),sin=BattleMath.Sin(angle);
                    var offset=aim*(tip.x*cos-tip.y*sin)+Vector2.Perpendicular(aim)*tip.z;
                    barrel=tip.magnitude;
                    return start+offset.World(tip.x*sin+tip.y*cos);
                }
                barrel=plates.Barrel;
            }
            return start+Vector3.ClampMagnitude((end-start)*.35f,barrel);
        }

        internal bool FriendlyInLane(Person shooter,Vector3 from,Vector3 aim,bool rocket=false) =>
            FriendlyInLane(new Look(shooter,Ticks),from,aim,rocket);

        internal const float ClearTorso=BodyGap*.5f, RifleBarrel=.68f;
        static bool AtMuzzle(float span) => span<=RifleBarrel+ClearTorso;
        internal static float ShortMiss(float span) => Mathf.Min(span*.2f,ProneRear);
        static bool Lofted(Person p) => p.Seeker && !p.ATWeapon.Air && (!p.AtPost || p.Building.IsRoof(p.Post));
        static bool FootShot(Person p,Person target) => SmallArms(p) && p.MountedNest==null && !p.AtPost && !target.AtPost;

        static bool SmallArms(Person p) => p.Team.Stats.Human && !p.Launcher;

        // At contact the rifle points down. A low miss enters the ground short,
        // a high one runs farther along the floor. Neither reverses the bore.
        internal static Vector3 ContactMiss(Vector2 forward,Vector2 feet,float floor,Vector2 error) =>
            (feet+forward*Mathf.Max(0,error.x)+Vector2.Perpendicular(forward)*error.y).World(floor+Mathf.Min(0,error.x));

        // Project the solid plates into the shooter's frame. The turret turns around its own ring.
        readonly struct MissBody
        {
            internal readonly Vector2 Forward;
            internal readonly float Span,Near,Far,Width,Roof;

            internal MissBody(Battlefield map,Person target,Vector3 muzzle)
            {
                var line=target.Aperture-muzzle.Ground();
                var forward=line.normalized;
                var left=Vector2.Perpendicular(forward);
                Forward=forward;
                Span=line.magnitude;
                var bed=target.PhysicalBed(map);
                float near=0,far=0,width=0,roof=0;
                void Include(Bounds box,Vector2 origin,Vector2 axis)
                {
                    var side=Vector2.Perpendicular(axis);
                    var center=origin+axis*box.center.x+side*box.center.z;
                    var half=box.extents;
                    float x=Mathf.Abs(Vector2.Dot(axis,forward)),z=Mathf.Abs(Vector2.Dot(side,forward));
                    float along=Vector2.Dot(center,forward),length=x*half.x+z*half.z;
                    near=Mathf.Min(near,along-length);
                    far=Mathf.Max(far,along+length);
                    width=Mathf.Max(width,Mathf.Abs(Vector2.Dot(center,left))+z*half.x+x*half.z);
                    roof=Mathf.Max(roof,box.max.y+Vector2.Dot(center,bed.Slope)+
                        Mathf.Abs(Vector2.Dot(axis,bed.Slope))*half.x+Mathf.Abs(Vector2.Dot(side,bed.Slope))*half.z);
                }
                var facing=target.Facing;
                if (target.Team.Vehicle.Plates is { } plates)
                {
                    foreach (var part in plates.Fixed) Include(part,default,facing);
                    if (plates.Cargo.size.y>0 && target.Payload>0) Include(plates.Cargo,default,facing);
                    if (plates.Turret.size.y>0)
                        Include(plates.Turret,facing*plates.Pivot.x+Vector2.Perpendicular(facing)*plates.Pivot.y,target.TurretAxis);
                }
                else Include(new Bounds(default,Routes.WreckSize(target.Team).World(target.Team.Stats.Eye)*2),default,facing);
                Near=Span+near-Clearance;
                Far=Span+far+Clearance;
                Width=width+Clearance;
                Roof=bed.Height+roof+Clearance;
            }

            // Clear the near edge on an uphill shot, the far edge on a downhill shot.
            // Rockets accelerate along this same chord with additional lift.
            internal Vector3 Over(Battlefield map,Vector3 muzzle,float range,bool lofted)
            {
                float beyond=Far+8;
                if (lofted)
                {
                    // A diving missile can still finish on the ground beyond the hull.
                    var landing=muzzle.Ground()+Forward*beyond;
                    // A ray ending exactly level with the soil counts as a clear pass.
                    var end=landing.World(map.CollisionFloor(landing)-.01f);
                    var arc=ShotPath.Arc(end-muzzle,true);
                    if (ShotPath.At(muzzle,end,arc,ShotPath.Clock(Near/beyond)).y>=Roof &&
                        ShotPath.At(muzzle,end,arc,ShotPath.Clock(Far/beyond)).y>=Roof) return end;
                }
                float slope=(Roof-muzzle.y)/(Roof>muzzle.y ? Mathf.Max(.1f,Near) : Far);
                return muzzle+Forward.World(slope)*Mathf.Max(range,beyond);
            }

            const float Clearance=.55f;
            internal float Short(float depth) => Near+Clearance-2.05f-depth;
            // Reach the required width before the nearest corner, even at point-blank range.
            internal float Wide(float drift,float travel) => (Width+drift)*travel/Mathf.Max(.1f,Near);
        }

        // Past a man a miss flies on to the end of its range. A hull it passes over, or it lands short of it or beside it.
        Vector3 MissPoint(Person target,Vector3 muzzle,Vector3 aim,Vector2 line,Vector2 error,
            float range,bool lofted,out bool pass,bool atCrew=false)
        {
            if (target.Team.Stats.Human || atCrew)
            {
                pass=true;
                aim+=Vector2.Perpendicular(line).World(0)*error.y+Vector3.up*error.x;
                return muzzle+(aim-muzzle).normalized*range;
            }
            var body=new MissBody(Map,target,muzzle);
            float depth=error.x,drift=error.y;
            bool along=Mathf.Abs(depth)>Mathf.Abs(drift);
            pass=depth>0 && along;
            if (pass) return body.Over(Map,muzzle,range,lofted);

            float width=Mathf.Abs(drift);
            if (along && body.Short(0)>.1f)
            {
                float fall=Mathf.Max(.1f,body.Short(-depth));
                width*=fall/body.Span;
                depth=fall-body.Span;
            }
            else
            {
                depth=Mathf.Abs(depth);
                width=body.Wide(width,body.Span+depth);
            }
            var miss=aim.Ground()+body.Forward*depth+Vector2.Perpendicular(body.Forward)*(drift<0 ? -width : width);
            return miss.World(Map.CollisionFloor(miss)+.08f);
        }

        // Every rocket needs a clear arc. Only a guided one follows a moving target.
        internal bool MissileLane(Person gunner,Vector3 from,Vector3 point,Person target,bool lofted)
        {
            bool Clear(Vector3 to)
            {
                var path=ShotPath.Toss(Map,from,to,ShotPath.Arc(to-from,lofted));
                return path.ReachedAim;
            }
            if (!Clear(point)) return false;
            if (!gunner.GuidedLauncher || target.Velocity.sqrMagnitude<.0001f) return true;
            int ticks=Shot.MissileDuration(Vector3.Distance(from,point),gunner.MissileTicksAt150);
            var next=point.Ground()+target.Velocity*(ticks*Step);
            if (!Map.Size.Inside(next)) return false;
            return Clear(next.World(target.Airborne ? point.y : point.y+Map.Natural(next)-Map.Natural(point.Ground())));
        }

        // The bore, the low edge of the miss cone and the round passing over the roof.
        bool FriendlyAtTarget(in Look look,Vector3 from,Vector3 aim,Person target,bool rocket,bool lofted=false,int station=-1)
        {
            var gunner=look.Observer;
            if (target.Team.Stats.Human)
                return rocket || gunner.Team.Stats.Human ? FriendlyInLane(look,from,aim,rocket,lofted) :
                    FriendNearLane(look,from,aim,station)!=null;
            var point=HullPoint(Map,target,from,aim,lofted);
            if (FriendlyInLane(look,from,point,rocket,lofted)) return true;
            bool guided=rocket && gunner.GuidedLauncher;
            if (rocket && !MissileLane(gunner,from,point,target,lofted)) return true;
            var body=new MissBody(Map,target,from);
            if (body.Near<=.1f) return true; // The bore already reaches the nearest plate.
            var mount=station<0 ? default : gunner.Team.Vehicle.Secondary[station];
            float range=mount.Gun?.Range ?? gunner.Team.Vehicle?.Gun?.Range ?? gunner.Range;
            if (FriendlyInLane(look,from,body.Over(Map,from,range,lofted),rocket,lofted,miss:true)) return true;
            float distance=Vector2.Distance(gunner.Aperture,target.Aperture);
            // Guided rounds track the hull. Their only spread is the swept path already checked above.
            if (guided) return false;
            float depth=Mathf.Sqrt(ShotPath.HullArea(target.Team.Vehicle,target.Facing,body.Forward,target.TurretAxis)/Mathf.PI+
                4*Variance(gunner,DirectWeapon(gunner,mount),distance,
                Mathf.Max(0,(mount.Gun ?? gunner.Team.Vehicle?.Gun)?.Burst-1 ?? 0),station:mount));
            float fall=Mathf.Max(.1f,body.Short(depth)),reach=body.Span+depth;
            var low=from.Ground()+body.Forward*fall;
            return FriendlyInLane(look,from,low.World(Mathf.Min(from.y,Map.CollisionFloor(low))),rocket,lofted,
                body.Wide(depth,reach),reach-fall,reach,miss:true);
        }

        readonly List<(Person who,float share)> reached=new(32);
        (int tick,int crews) weighed;

        // How many steps this gun keeps its next burst back because it would hurt more of ours than of theirs. It lands where a hit lands, or where a miss goes,
        // high, low or to either side, by a little, by half or by far, each as likely as the gun shoots at this range.
        // One distance is not enough: a low miss can come down anywhere on the way. The crew knows where its own people are,
        // and of the others whom it sees. A man counts like any other man, a vehicle like three.
        // Two crews weigh it in one step. Whoever comes after them does so in the next, a twentieth of a second later.
        int KeepsShell(in Look look,Vector3 muzzle,Person target,int station=-1)
        {
            var p=look.Observer;
            var mount=station<0 ? default : p.Team.Vehicle.Secondary[station];
            var weapon=DirectWeapon(p,mount);
            byte caliber=Caliber(p,mount.Exit);
            bool blast=mount.Exit==VehicleMount.Aux || p.NextBlast;
            var charge=BlastCharge.Of(weapon,caliber,blast,p.Flight!=null);
            if (charge==null) return 0;
            if (weighed.tick!=Ticks) weighed=(Ticks,0);
            if (weighed.crews==2) return 1;
            ++weighed.crews;
            bool rocket=weapon==Weapon.Launcher, lofted=Lofted(p), human=target.Team.Stats.Human;
            float range=(mount.Gun ?? p.Team.Vehicle.Gun).Range;
            var body=DirectPoint(target,out var stance);
            var line=(body-muzzle).Ground().normalized;
            var pattern=rocket ? default : ShotPattern(p,target,Vector2.Distance(p.Aperture,target.Aperture),weapon,0,mount,muzzle:muzzle);
            float hit=rocket ? 1 : pattern.Chance, balance=0;
            const int Turns=4,Rings=3,Misses=Turns*Rings;
            for (int i=hit<1 ? Misses : 0;i>=0;--i)
            {
                bool direct=i==0,through=direct && !target.Inside;
                var to=!direct ? MissPoint(target,muzzle,body,line,pattern.Miss(((i-1)/Turns+.5f)/Rings,(float)(i%Turns)/Turns),range,lofted,out through) :
                    human ? body : HullPoint(Map,target,muzzle,body,lofted);
                var path=ShotPath.Remaining(Map,muzzle,to,rocket,0,0,this,p,target,through && direct,stance,lofted);
                if (path.Outside || through && path.Passed) continue;
                reached.Clear();
                var struck=path.Contact ?? (direct && !path.Blocked ? target : null);
                if (struck!=null) reached.Add((struck,path.Hull ?
                    Mathf.Min(1,(float)Shot.Damage(weapon,caliber,blast,muzzle,path.Point,path,charge:charge)/struck.Team.Vehicle.Durability) : 1));
                Explode(charge,path.Point,path.ImpactWall(path.Hull ? Strike.Armor : struck!=null ? Strike.Person : Strike.Ground,struck),
                    struck,muzzle,screen:struck,reached:reached,previewHit:true);
                foreach (var (who,share) in reached)
                {
                    bool ours=!who.Team.Hostile(p.Team);
                    if (ours || who==target || look.Sees(Map,who,retainWitness:false))
                        balance+=(ours ? share : -share)*(who.Team.Stats.Human ? 1 : Laws.GunVehicle)*(direct ? hit : (1-hit)/Misses);
                }
            }
            return balance>0 ? Person.ContactInterval : 0;
        }

        Person FriendNearLane(in Look look,Vector3 from,Vector3 aim,int station=-1)
        {
            float span=(aim-from).Ground().magnitude;
            var p=look.Observer;
            var mount=station<0 ? default : p.Team.Vehicle.Secondary[station];
            int prior=mount.Gun?.Burst-1 ?? (p.Burst>0 ? p.BurstRound : 0);
            float spread=Mathf.Sqrt(2*Variance(p,DirectWeapon(p,mount),span,prior,station:mount));
            // A round starts at the muzzle. Whoever stands beside or behind it is not in its way.
            if (p.Fighting) from=Vector3.MoveTowards(from,aim,RifleBarrel);
            return FriendInLane(look,from,aim,stray:Mathf.Max(ClearTorso,spread),depth:spread);
        }

        bool FriendlyInLane(in Look look,Vector3 from,Vector3 aim,bool rocket=false,bool lofted=false,float stray=0,float depth=0,float reach=0,bool miss=false) =>
            FriendInLane(look,from,aim,rocket,lofted,stray,depth,reach,miss)!=null;

        Person FriendInLane(in Look look,Vector3 from,Vector3 aim,bool rocket=false,bool lofted=false,float stray=0,float depth=0,float reach=0,bool miss=false)
        {
            var path=new ShotPath { Time=1, Bend=rocket ? ShotPath.Arc(aim-from,lofted) : default,
                Stray=stray, MissDepth=depth, MissRange=reach, Miss=miss };
            if (reach>0)
            {
                float t=reach/(aim-from).Ground().magnitude;
                path.Time=rocket ? ShotPath.Clock(t) : t;
            }
            Intercept(ref path,from,aim,from.Ground(),aim.Ground(),look.Observer,null,look);
            return path.Contact;
        }

        // Spotting a contact at eye height does not guarantee a shot past the
        // parapet. Test the posed chest and head on the actual firing line.
        internal readonly struct GroundAim
        {
            internal readonly Vector3 From, To;
            internal readonly bool Checked, Upper, Head;
            internal GroundAim(Vector3 from,Vector3 to,bool upper,bool head=false)
            {
                From=from; To=to; Checked=true; Upper=upper; Head=upper || head;
            }
        }

        GroundAim GroundLine(Person target,Vector3 from,Vector3 body,Stance stance,bool commit)
        {
            bool Clear(Vector3 point) => ShotPath.ReachesBody(Map,target,from,point,stance,Ticks);
            // Behind something that stops a bullet only what shows above it can be hit.
            if (Clear(body) && !(target.Fighting && ShotPath.Crosses(Map,target.Building,from,body+Vector3.down*.4f)))
            {
                var cue=body;
                if (commit && target.DirectHitCue(Ticks,ref cue) && Clear(cue)) return new(from,cue,false,true);
                return new(from,body,false);
            }
            var head=target.UpperBody(body,stance);
            if (stance==Stance.Stand) head.y-=target.ShoulderDrop(Map);
            if (Clear(head)) return new(from,head,true);
            // A narrow strip can be visible above the centre of the head.
            head.y+=stance==Stance.Prone ? .05f : .14f;
            return Clear(head) ? new(from,head,true) : default;
        }

        internal Vector3 FiringPoint(Person p) => DirectPoint(p)+Vector3.up*(p.RifleHeight(Ticks)-p.Chest(p.Shape(Ticks),Ticks));

        // Whoever lies, is going down or knelt for this fires past his comrades lying down. A prone comrade ahead is no
        // obstacle to somebody on one knee.
        bool ClearLane(in Look look,Vector3 start,Vector3 end,bool near,out bool kneel)
        {
            bool Taken(in Look look,Vector3 from) => near ? FriendNearLane(look,from,end)!=null : FriendlyInLane(look,from,end);
            kneel=false;
            var p=look.Observer;
            bool lower=p.CanKneel(Ticks);
            if (lower) start.y+=TorsoHeight(true,Stance.Prone)-p.RifleHeight(Ticks);
            if (!Taken(look,start)) return true;
            if (!lower) return false;
            start.y+=TorsoHeight(true,Stance.Crouch)-TorsoHeight(true,Stance.Prone);
            return kneel=!Taken(look,start);
        }

        // Whether a wall this close stops the round. The house he is in is his cover, and shooting at that is no waste.
        bool WallBefore(Vector3 muzzle,Vector3 aim,Person target,bool foot=false)
        {
            var path=ShotPath.First(Map,muzzle,muzzle+Vector3.ClampMagnitude(aim-muzzle,Look.Close));
            return path.Wall!=null ? path.Wall!=target.Building : foot && path.Ground;
        }

        bool FriendlyBlocks(in Look look,Person target,ref Vector3? firingPoint,out GroundAim groundAim,out bool kneel,bool commit=false,
            Vector3 shift=default)
        {
            groundAim=default;
            kneel=false;
            var p=look.Observer;
            // FireStation checks the lane from the actual rack when only secondary rounds remain.
            if (p.Stations!=null && p.Ammo==0 || !p.CanFireAt(target)) return false;
            // A short rifle may reach a defender but not the centre of the ordered trench.
            // Its aimed shot must lift with the squad's covering fire too.
            if (p.Team.SuppressArea?.target is TrenchLine trench && trench.Contains(target.Position,.5f) &&
                DistanceSquared(look.Eye,target.Position)>Look.CloseSquared &&
                !SafeSuppression(p,look.Eye,target.Position,target.Position)) return true;
            // Only the unmodified origin is common to the scan. Kneeling and mounts move it.
            firingPoint??=FiringPoint(p)+shift;
            var start=firingPoint.Value;
            var end=DirectPoint(target,out var stance);
            bool foot=FootShot(p,target);
            // To shoot into a house or at a vehicle he has to clear his own cover too.
            if ((target.Inside || !target.Team.Stats.Human) && SmallArms(p) && p.MountedNest==null && !p.Inside &&
                WallBefore(start,end,target,foot:true)) return true;
            if (target.Team.Stats.Human && p.Team.Stats.Human && p.MountedNest==null)
            {
                if (foot && (!p.Inside && !target.Inside || p.Meets(target)))
                {
                    groundAim=GroundLine(target,start,end,stance,commit);
                    if (!groundAim.Checked) return true;
                    end=groundAim.To;
                }
                if (!ClearLane(look,start,end,foot,out kneel)) return true;
                if (!kneel) return false;
                start.y+=TorsoHeight(true,Stance.Crouch)-p.RifleHeight(Ticks);
                kneel=!ShotPath.First(Map,start,end).Blocked;
                return !kneel;
            }
            var aim=p.Team.Vehicle?.Gun!=null ? (end-start).Ground().normalized : default;
            var muzzle=Muzzle(p,ref start,end,aim,out _,PrimaryExit(p));
            // A rig's cradle comes from where it stands.
            if (p.Team.Vehicle?.Gun!=null) { start+=shift; muzzle+=shift; }
            bool lofted=Lofted(p), rocket=lofted || p.LauncherFor(target);
            if (start!=muzzle && (FriendlyInLane(look,start,muzzle) ||
                rocket && ShotPath.First(Map,start,muzzle).Blocked) ||
                FriendlyAtTarget(look,muzzle,end,target,rocket,lofted) ||
                p.Team.Vehicle?.Gun!=null && p.Flight==null && !rocket && WallBefore(muzzle,end,target)) return true;
            // Only the shot itself waits. The gun stays on its target, and the machine guns beside it go on firing.
            if (!commit || p.Burst>0) return false;
            if (Ticks>=p.HeldUntil && KeepsShell(look,muzzle,target) is >0 and int steps) p.HeldUntil=Ticks+steps;
            return Ticks<p.HeldUntil;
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

        internal static Vector3 HullPoint(Battlefield map,Person enemy,Vector3 from,Vector3 center,bool top=false)
        {
            var plates=enemy.Team.Vehicle.Plates;
            if (plates==null) return top ? center : HullPoint(enemy.Team.Role,enemy.Facing,from,center);
            var bed=enemy.PhysicalBed(map);
            Vector3 On(Vector2 middle,float height)
            {
                var offset=enemy.Facing*middle.x+Vector2.Perpendicular(enemy.Facing)*middle.y;
                return (enemy.Position+offset).World(bed.Height+height+Vector2.Dot(bed.Slope,offset));
            }
            // Come down on the turret over its ring, which stays put while the turret turns. A dive at the
            // deck below meets the turret's front armour first. Other vehicles take it through the deck.
            if (top) return enemy.Team.Role is Role.Tank or Role.IFV ?
                On(plates.Pivot,plates.Turret.max.y-.02f) : On(plates.Hull.center.Ground(),plates.Hull.max.y-.02f);
            // Keep a successful roll on the fixed body even when an empty bed
            // or a low deck leaves air at the usual aim height.
            center.y=bed.Height+Mathf.Min(TorsoHeight(false,default),plates.Hull.max.y-.08f);
            from.y=center.y+Vector2.Dot(bed.Slope,from.Ground()-enemy.Position);
            if (!ShotPath.Crosses(map,enemy,from,center,out float t))
            {
                // A gun truck is open between its cab and its load. Aim at the cab instead of the gap.
                center=On(plates.Hull.center.Ground(),plates.Hull.center.y);
                from.y=center.y+Vector2.Dot(bed.Slope,from.Ground()-center.Ground());
                ShotPath.Crosses(map,enemy,from,center,out t);
            }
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

        void CyclePrimary(Person p,Person enemy,float distance,bool suppressing,out byte offset,float? pause=null)
        {
            offset=0;
            var gun=p.Team.Vehicle?.Gun;
            bool tank=p.Team.Role==Role.Tank;
            bool launcher=p.Launcher;
            float pauseRoll=pause??p.Roll();
            if (p.Team.Stats.MountedGun || gun==null && !launcher)
                p.Cycle(Ticks,distance,pauseRoll,enemy,suppressing,out offset);
            else
            {
                if (p.Burst==0) p.Burst=launcher ? 1 : gun.Burst;
                int round=launcher ? 0 : gun.Burst-p.Burst;
                bool changeFeed=!launcher && !tank && gun.ChangeFeed(ref p.PersonalFeed,p.Ammo);
                p.Burst=p.Ammo==0 || changeFeed ? 0 : p.Burst-1;
                p.NextRound=Ticks+(tank ? p.LoadCannon(Ticks,gun.ReloadTicks+(int)(p.Roll()*gun.ReloadSpread)) :
                    Profile.TankHunter(p.Team.Role) ? gun.ReloadTicks :
                    // He drops the last empty tube and takes up his rifle.
                    launcher ? p.BlastAmmo==1 && !p.Member.CarriesLauncher ? LauncherSpec.UnslingTicks : p.ATWeapon.ReloadTicks :
                    FireClock.Wait(gun.Rpm,round,p.Burst>0,gun.CannonPeriod(distance),out offset));
                if (changeFeed) p.NextRound=Mathf.Max(p.NextRound,Ticks+gun.Feed.swap);
            }
            if (launcher) p.Launched(Ticks,enemy.Aperture);
            else if (gun!=null)
            {
                p.FireUntil=Ticks+Person.FireGestureTicks;
                if (!tank && p.Burst==0) p.NextRound=Ticks+p.Crew.Reload(p.NextRound-Ticks);
            }
            p.SuppressiveBurst=suppressing;
            if (suppressing) p.LastSuppression=Ticks;
        }

#if UNITY_EDITOR
        [field: LanLocal("Editor observation of committed small-arms fire")]
        internal event System.Action<Section,Laws.Pattern,bool> SmallArmsSample;
#endif

        internal Shot Shoot(Person p,Person enemy,float distance,bool? suppress=null,int station=-1,VehicleMount exit=VehicleMount.Main,GroundAim groundAim=default)
        {
            bool suppressing=suppress ?? (enemy!=null && p.ShouldSuppress(enemy,Ticks));
            bool extra=station>=0;
            var secondary=extra ? p.Team.Vehicle.Secondary[station] : default;
            var gun=extra ? secondary.Gun : p.Team.Vehicle?.Gun;
            if (extra) exit=secondary.Exit;
            float range=gun?.Range ?? p.Range;
            bool launcher=p.FiresLauncher(secondary);
            bool tube=launcher && !extra && p.HasTube;
            // A launch through a firing slit must clear its lintel. Keep this choice after the operator moves.
            bool lofted=Lofted(p);
            Weapon weapon=DirectWeapon(p,secondary);
            bool heavy=p.Team.Vehicle?.Gun!=null;
            bool small=!launcher && (!heavy || weapon==Weapon.MountedGun);
            bool guided=launcher && p.GuidedLauncher;
            bool point=enemy==null;
            bool atWindow=enemy?.AtPost==true;
            // Rounds this burst has already sent. Nothing is spent until it is known where this one goes.
            int left=extra ? p.Stations[station].Burst : p.Burst;
            int prior=left>0 && gun!=null ? gun.Burst-left : 0;
            float pauseRoll=extra ? 0 : p.Roll();
            var mode=FireMode.Measured;
            if (!extra && small)
            {
                var pull=p.NextPull(Ticks,distance,enemy,suppressing,p.Ammo-1,out _);
                mode=pull.Mode;
                prior=pull.Fired-1;
                if (suppressing && p.Empties(enemy,Ticks,distance,p.Ammo-1)) pull.Mode=FireMode.Dump;
                if (pull.Mode==FireMode.Dump) prior=Mathf.RoundToInt(prior/pull.Accuracy);
            }
            // A point has no target area. Only the actual path can score a hit.
            prior=Mathf.Max(0,prior);
            var pattern=guided ? default : point ? new Laws.Pattern(Variance(p,weapon,distance,prior),0) :
                ShotPattern(p,enemy,distance,weapon,prior,secondary,groundAim,extra ? StationMuzzle(p,station) : null);
            Stance stance=default;
            var impact=point ? p.Raking.Value : DirectPoint(enemy,out stance);
            if (groundAim.Checked) impact=groundAim.To;
            // Guided rounds only test their fuse after plate contact.
            float roll=guided ? 0 : p.Roll();
            float threshold=guided ? 1 : pattern.Chance;
            bool hit=!point && roll<threshold;
            int seat=-1;
            if (hit && small && enemy.Team.Vehicle is { OpenSeats:{ Length:>0 } })
            {
                seat=enemy.PickSeat(Map,p.Aperture,pattern.Area*(roll/threshold),ref impact);
                if (seat<0 && enemy.Team.Armored) hit=false;
            }
            var start=groundAim.Checked ? groundAim.From : extra ? StationCradle(p,station,p.Stations[station].Facing) : DirectPoint(p);
            var end=impact.Ground();
            var offset=end-start.Ground();
            var aim=offset.normalized;
            float span=offset.magnitude;
            // A fixed gun has one barrel for the entire crew. The guarded
            // aperture still owns incoming shots and the clearance to the tip.
            bool fixedGun=p.MountedNest!=null;
            float barrel=0;
            var muzzle=extra ? StationMuzzle(p,station) : Muzzle(p,ref start,impact,aim,out barrel,exit);
            if (extra) barrel=Vector3.Distance(start,muzzle);
            // A truck across the gun rest still blocks the barrel when the crew aims at that truck.
            // Ball is meant for somebody aboard. A miss stays beside him, and the vehicle he sits in can stop it.
            bool atCrew=!point && !hit && small && !enemy.Team.Stats.Human;
            bool checkTarget=atCrew || hit && seat<0 && (!enemy.Inside || p.Meets(enemy));
            var path=muzzle==start ? default : ShotPath.Remaining(Map,start,muzzle,false,0,0,this,p,fixedGun ? null : enemy,
                !fixedGun && checkTarget && span<=barrel+enemy.ShotReach,stance);
            bool head=hit && (groundAim.Checked ? groundAim.Head : enemy.DirectHitCue(Ticks,ref impact));
            bool overshoot=false;
            bool contactMiss=!point && !hit && enemy.Team.Stats.Human && AtMuzzle(distance) && FootShot(p,enemy);
            if (hit && seat<0 && !enemy.Team.Stats.Human) impact=HullPoint(Map,enemy,muzzle,impact,lofted);
            bool obstructed=!path.ReachedAim;
            if (obstructed) muzzle=start;
            if (!hit)
            {
                var error=pattern.Miss(p.Roll(),p.Roll());
                if (point)
                    impact=muzzle+(impact-muzzle+(Vector2.Perpendicular(aim)*error.x).World(error.y)).normalized*range;
                else if (contactMiss)
                {
                    overshoot=true;
                    var feet=enemy.Position;
                    float floor=enemy.Inside ? Map.SightBase(feet,enemy.Building)+enemy.FloorHeight : Map.CollisionFloor(feet);
                    // The ray can still travel through an opening in a floor.
                    impact=muzzle+(ContactMiss(aim,end,floor,error)-muzzle).normalized*range;
                }
                else impact=MissPoint(enemy,muzzle,impact,aim,error,range,lofted,out overshoot,atCrew);
            }
            var intended=hit ? (enemy.Team.Stats.Human ? Strike.Person : Strike.Armor) :
                atWindow || overshoot ? Strike.Pass : Strike.Ground;
            var destination=impact;
            if (!fixedGun || !obstructed)
                path=ShotPath.Remaining(Map,muzzle,impact,launcher,0,0,this,p,enemy,checkTarget,stance,lofted);
            if (seat>=0 && path.ReachedAim) path.Contact=enemy;
            if (!point && !hit && !enemy.Team.Stats.Human) path.Anchored=true;
            // Let the shooter settle and try again. No round, flash or load cycle on a blocked bore.
            bool tooClose=path.Blocked && !(contactMiss && path.Ground && path.Material==CoverMaterial.None) &&
                (path.Point-muzzle).sqrMagnitude<=1.5f*1.5f;
            // The trace already ends at the first obstruction. Check the sampled bore here,
            // including beyond the target, without lengthening every search for a contact.
            // That comrades are out there he has from their reports, also when smoke hides them.
            bool masked=heavy && p.Flight==null && (path.Point-muzzle).sqrMagnitude<=Look.CloseSquared &&
                (path.Hull && path.Contact!=enemy && !path.Contact.Mobile ||
                path.Ground && path.Material is not (CoverMaterial.None or CoverMaterial.Sandbag));
            if (masked || path.HitsFriend(p) || groundAim.Checked && (tooClose || hit && path.Contact==null) ||
                !extra && !tube && !p.SpendRound())
            {
                if (!p.AtGunControls && enemy!=null && (masked || path.HitsFriend(p)) &&
                    !(p.Driver!=null && path.Contact?.Team.Stats.Human==true)) StepForShot(p,enemy);
                (extra ? ref p.Stations[station].Ready : ref p.NextRound)=Ticks+5;
                return default;
            }
            byte offsetMs;
            if (p.AtGunControls) p.Trigger=false;
            if (extra) CycleStation(p,station,distance,out offsetMs);
            else
            {
                CyclePrimary(p,enemy,distance,suppressing,out offsetMs,pauseRoll);
                p.ShotFacing=aim;
            }
            bool pass=path.PassesTarget(overshoot || checkTarget || atWindow && !hit);
            if (path.Blocked || pass) hit=false;
            var recipient=path.Contact ?? (hit ? enemy : null);
            if (recipient!=null && recipient!=enemy) hit=!path.Hull || heavy || launcher || !recipient.Team.Armored;
            var strike=path.StrikeAt(hit,pass ? Strike.Pass : Strike.Ground);
            var shot=PublishShot(p,muzzle,destination,path,weapon,strike,hit,recipient,exit,offsetMs);
#if UNITY_EDITOR
            if (small && !point) SmallArmsSample?.Invoke(enemy.Team,pattern,hit && roll>=threshold && recipient.Team==enemy.Team);
#endif
            var wall=path.ImpactWall(strike,recipient);
            // Check sight before pressure turns anyone toward the sound. The person struck gets the last word.
            bool flight=heavy || launcher;
            if (!point && enemy!=recipient && enemy.Team.Stats.Human) enemy.NoticeFire(Map,p,Ticks);
            // However wide it goes, whoever it was meant for hears which side it came from. Nobody takes a gunship for a man at a window.
            if (!point && enemy.Team.Stats.Human && !p.Airborne) enemy.Team.Answer.Hear((muzzle.Ground()-enemy.Position).normalized,Ticks);
            if (recipient!=null && (flight || recipient.Team.Stats.Human && !path.Blocked))
                recipient.NoticeFire(Map,p,Ticks);
            if (flight)
                QueueFlight(shot,enemy,wall,head,destination,intended,path.Time,range,atWindow ? enemy.Building : null,p,recipient,lofted,seat:seat);
            else
                shot=Impact(shot,recipient,wall,head && recipient==enemy,mode,shots.Count-1,p,recipient==enemy ? seat : -1);
            if (tube) p.SpendMissile();
            return shot;
        }

        static byte Caliber(Person p,VehicleMount exit) => exit==VehicleMount.Aux ? p.Team.Stats.AuxCaliber :
            p.Team.Vehicle?.Gun!=null && exit is VehicleMount.Main or VehicleMount.Twin ? p.Team.Vehicle.MainCaliber : (byte)0;

        Shot PublishShot(Person p,Vector3 muzzle,Vector3 destination,ShotPath path,Weapon weapon,Strike strike,
            bool hit,Person recipient,VehicleMount mount=VehicleMount.Main,byte offsetMs=0,bool airDefence=false)
        {
            if (assaults.Count>0 && weapon is Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun or Weapon.MountedGun)
                CoveringPass(p.Team,muzzle,destination);
            if (!p.Team.Stats.Human) p.UnsafeUntil=Ticks+Person.QuietTicks;
            // A secondary mount fires independently of the main gun's gesture.
            p.RevealUntil=Mathf.Max(Ticks,p.FireUntil)+Person.FlashMemory;
            bool heavy=p.Team.Vehicle?.Gun!=null;
            bool vehicle=strike==Strike.Armor && (heavy || p.Launcher);
            int Vehicle(int side) => vehicle ? Shot.Handle(recipient,side) : -1;
            var shot=new Shot(muzzle,path.Point,p.Team.Side,Ticks,hit,ActorVisible(p,1),
                weapon,strike,Shot.Handle(p,1),weapon==Weapon.Marksman,
                path.Wall?.Id ?? -1,weapon==Weapon.Cannon && (mount==VehicleMount.Aux || p.LastBlast),
                Vehicle(1),heavy ? -1 : p.Slot,
                path,hit ? recipient.Team.Side : 0,mount,Caliber(p,mount),
                weapon==Weapon.Launcher && mount==VehicleMount.Main ? p.Team.Vehicle?.Plates.TubeAfter(p.Ammo) ?? -1 : -1,offsetMs,
                weapon==Weapon.Launcher ? p.MissileTicksAt150 : (byte)0,airDefence,p.Flight!=null,
                weapon==Weapon.Launcher && p.Team.Vehicle==null ? p.ATWeapon : null);
            var local=shot;
            foreach (var (side,picture) in pictures)
            {
                var cue=side==1 ? shot : new Shot(shot,ActorVisible(p,side),Shot.Handle(p,side),Vehicle(side));
                // The local rig uses squad ids for friends and person keys for everyone else.
                if (side==Viewer) local=cue;
                picture.Shots.Add(ShotReport(cue,recipient,side,destination));
            }
            AllShots.Add(local);
            return shot;
        }

        Shot ShotReport(in Shot shot,Person recipient,int side,Vector3 aim)
        {
            bool bystander=sides.Length>2 && Hostile(shot.Side,side);
            bool seen=recipient==null ? !Hostile(shot.Side,side) || SeenBlast(shot.Impact,side) :
                !Hostile(recipient.Team.Side,side) || !bystander && shot.Strike is not (Strike.Armor or Strike.Person) || (shot.Strike switch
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

        Shot Deflect(in Shot shot,Person recipient,int index,in HitSource source)
        {
            if (shot.Deflected || shot.ImpactNormal==default ||
                shot.Strike is Strike.Pass or Strike.Person) return shot;
            bool plate=shot.Strike==Strike.Armor && recipient!=null && recipient.Team.Armored;
            // Use the final plate test, including turret, obliquity and range. A staged
            // shot without a bore has no penetration calculation to consult.
            bool kinetic=plate && shot.Kinetic;
            if (kinetic)
            {
                if (!shot.Hit || shot.ArmorDamage!=0) return shot;
            }
            else if (shot.Charge!=null || shot.Weapon==Weapon.Cannon && shot.Caliber!=0) return shot;
            bool metal=plate || shot.Material==CoverMaterial.Metal;
            if (!metal && shot.Material!=CoverMaterial.Stone) return shot;
            var normal=shot.ImpactNormal;
            var incoming=shot.ImpactTangent.normalized;
            bool rocket=shot.Weapon==Weapon.Launcher, solid=shot.Weapon==Weapon.Cannon;
            if ((rocket || solid) && !plate) return shot;
            // Physical inputs only. A local variation never advances the battle
            // RNG or depends on the spectator, the frame rate or the firing rig.
            var at=shot.Impact;
            uint grain=PersonalKit.MixKey(unchecked((uint)(shot.Tick*7919+(int)(at.x*31)*397+(int)(at.z*31))));
            Vector3 away;
            float skim;
            if (kinetic)
            {
                skim=Laws.Glance(incoming,normal,out away);
                if (skim<=0) return shot;
            }
            else
            {
                float closing=-Vector3.Dot(incoming,normal);
                float limit=(rocket ? .105f : solid ? .19f : metal ? .34f : .18f)*(.67f+.33f*(grain&255)/255f);
                if (closing<=0 || closing>=limit) return shot;
                skim=1-closing/limit;
                var tangent=incoming+normal*closing;
                var drift=Vector3.Cross(normal,tangent)*(((grain>>8)&255)/127.5f-1);
                away=(tangent+normal*(.025f+closing*(metal ? .52f : .78f))+drift*(metal ? .045f : .14f)).normalized;
            }
            float reach=(rocket ? 4 : solid ? 24 : metal ? 16 : 8)*(.38f+.62f*skim);
            var start=at+(kinetic ? away : normal)*.012f;
            var tail=ShotPath.Remaining(Map,start,start+away*reach,false,0,0,this);
            var end=tail.Point;
            // The same nearest-contact test handles people, vehicles and cover on the second leg.
            var next=tail.Contact;
            var result=new Shot(shot,end-at,next!=null || tail.Blocked);
            if (index>=0)
            {
                AllShots[index]=new Shot(AllShots[index],result.Deflection,result.DeflectionStopped);
                foreach (var (side,picture) in pictures)
                {
                    var cue=picture.Shots[index];
                    if (cue.DepartureOnly) continue;
                    bool shown=cue.Seen && (next!=null
                        ? ActorVisible(next,side,record:false)
                        : !tail.Blocked || SeenBlast(end+tail.Normal*.025f,side,tail.Wall));
                    picture.Shots[index]=new Shot(cue,shown ? result.Deflection : default,shown && result.DeflectionStopped);
                }
            }
            if (tail.Hull) next.TakeCover(Ticks);
            if (next is { } victim && victim.Team.Stats.Human)
            {
                victim.Suppress(at.Ground(),rocket || solid || shot.Weapon==Weapon.Autocannon ? .27f : Laws.PassStrain(0,victim.Pinned),Ticks);
                float remaining=skim*(1-.75f*(end-at).magnitude/reach);
                if (!rocket && (solid || ((grain>>16)&255)<remaining*190))
                {
                    if (!victim.Inside) freshCasualties.Add(victim);
                    victim.ResolveInjury(Map,false,1,Ticks,away.Ground().normalized,source:source);
                }
            }
            return result;
        }

        [LanLocal("Pending hits drain before the tick ends")] readonly Wounds wounds=new();

        // Damage can interrupt the next shot, never one already due this tick.
        sealed class Wounds
        {
            // Mono boxes the tail of tuples with more than seven fields on every hit.
            internal readonly List<(Shot shot,Person enemy,Structure wall,(bool head,int seat) aim,
                FireMode mode,int index,Person shooter)> Pending=new();
            internal bool Choosing;

            internal void Resolve(Skirmish game)
            {
                Choosing=false;
                foreach (var hit in Pending)
                {
                    // A lethal round still covers its target while this tick's other guns decide.
                    if (hit.enemy!=null) hit.enemy.PendingArmorDamage-=hit.shot.ArmorDamage;
                    game.Shout(hit.enemy,game.Impact(hit.shot,hit.enemy,hit.wall,hit.aim.head,hit.mode,hit.index,hit.shooter,hit.aim.seat));
                }
                Pending.Clear();
            }

            internal static void HitPlate(Skirmish game,Person enemy,in Shot shot,in HitSource source)
            {
                // Wound caps the reserved damage and ignores a second hit on a wreck.
                bool loaded=enemy.Loaded;
                bool track=VehicleCrew.Track(shot.HitPart);
                int station=track ? -1 : shot.HitPart==HullPart.Turret ? 1 : enemy.StruckSeat(game.Map,shot.Impact);
                enemy.Wound(false,game.Ticks,shot.ArmorDamage,station,source,track);
                if (track && shot.ArmorDamage>0) game.StopDrive(enemy,shot.HitPart);
                if (loaded && enemy.Health==Condition.Dead && shot.Weapon is Weapon.Cannon or Weapon.Launcher)
                    enemy.LoadedSideLoss=Shot.ArmorFace(enemy.Facing,shot.Weapon,shot.Muzzle,shot.Impact,shot.ImpactNormal).side;
            }

            internal static void HitBody(Skirmish game,Person enemy,Person shooter,in Shot shot,Vector2 aim,
                bool head,bool heavy,in HitSource source)
            {
                if (enemy.Team.Stats.Human && !enemy.Inside) game.freshCasualties.Add(enemy);
                float severe=heavy ? .24f : .065f;
                if (shooter!=null && shooter.Team.Stats.Human && !shooter.Gunner &&
                    shot.Weapon is Weapon.Rifle or Weapon.Marksman or Weapon.Machinegun)
                {
                    var round=shooter.PersonalWeapon.Round;
                    severe=!head && enemy.Issue.Plates ? round.Plated : round.Bare;
                }
                enemy.ResolveInjury(game.Map,enemy.Roll()<severe,enemy.Roll(),game.Ticks,aim,head,
                    blast:shot.Weapon==Weapon.Autocannon,source:source);
            }
        }

        // The crew calls out how a shell or a rocket ended the moment it knows: through, stopped, or just past.
        internal void Shout(Person hull,in Shot shot)
        {
            bool struck=shot.Strike==Strike.Armor;
            // The hit that finishes a vehicle is the last one its crew calls.
            if (hull==null || hull.Team.Stats.Human || hull.HullFinished && !(struck && hull.DamageTick==Ticks && hull.LeavingHull(Ticks)) || hull.Team.Safe || hull.Aboard || !Hostile(hull.Team.Side,shot.Side) ||
                shot.Weapon is not (Weapon.Cannon or Weapon.Launcher)) return;
            var travel=shot.Impact-shot.Muzzle;
            if (!struck && Laws.MissSquared(shot.Muzzle,travel,Mathf.Max(.0001f,travel.sqrMagnitude),DirectPoint(hull),out _)>=Laws.PassRadius*Laws.PassRadius) return;
            var desk=Desk(hull.Team.Side);
            var g=desk.Units[hull.Team.Id];
            if (struck) desk.Net?.Struck(g,Ticks,shot.Dud || shot.ArmorDamage==0 ? 0 : hull.Injuries,hull.HullFinished);
            else desk.Net?.Passed(g,Ticks,-travel.Ground());
        }

        internal Shot Impact(in Shot incoming,Person enemy,Structure wall,bool head,FireMode mode=FireMode.Measured,int index=-1,Person shooter=null,int seat=-1)
        {
            if (wounds.Choosing)
            {
                wounds.Pending.Add((incoming,enemy,wall,(head,seat),mode,index,shooter));
                return incoming;
            }
            if (!incoming.Travelling) ShotSystem.PassingCrews(this,incoming,shooter);
            if (incoming.Strike==Strike.Armor) enemy?.TakeCover(Ticks,shooter,enemy.StruckFace(incoming),enemy.Deadly(incoming.Weapon));
            if (incoming.Weapon==Weapon.Launcher && incoming.Strike==Strike.Armor && incoming.Hit &&
                shooter?.GuidedLauncher==true && shooter.Roll()>=LauncherSpec.Reliability)
            {
                if (index>=0)
                {
                    AllShots[index]=new Shot(AllShots[index],dud:true);
                    foreach (var (_,picture) in pictures)
                    {
                        var cue=picture.Shots[index];
                        if (!cue.DepartureOnly) picture.Shots[index]=new Shot(cue,dud:true);
                    }
                }
                return new Shot(incoming,dud:true);
            }
            var source=new HitSource(shooter,incoming);
            var shot=Deflect(incoming,enemy,index,source);
            bool suppressing=mode==FireMode.Suppress;
            bool heavy=shot.Weapon is Weapon.Cannon or Weapon.Autocannon;
            var charge=shot.Charge;
            var impact=shot.Impact;
            var at=impact.Ground();
            var from=shot.Muzzle.Ground();
            bool hit=shot.Hit;
            if (hit) enemy?.NoteShot(shot.Muzzle,Ticks);
            // Only an explosive round damages the room on a clean hit through a window.
            if ((!suppressing || shot.Weapon==Weapon.Autocannon) && !shot.Deflected && shot.Strike!=Strike.Pass && wall!=null && (charge!=null || !hit))
            {
                Damage(wall,charge?.Breach ?? (shot.Weapon==Weapon.Cannon ? .049f : .0002f),impact);
            }
            bool directHit=hit && !enemy.Team.Isolated && (enemy.Mobile || shot.ArmorDamage>0 && enemy.EmptyHull);
            if (directHit && shot.ArmorDamage==0 && (enemy.Team.Armored || seat>=0))
            {
                if (seat>=0 && enemy.StillExposed(Map,seat,from,impact))
                {
                    enemy.HitOpenSeat(seat,Ticks,source);
                    enemy.ImpactDirection=(at-from).normalized;
                }
            }
            else if (directHit)
            {
                var aim=(at-from).normalized;
                bool hull=!enemy.Team.Stats.Human;
                if (hull && !heavy && shot.Weapon!=Weapon.Launcher) HitCab(enemy,source);
                else if (hull && shot.Strike==Strike.Armor)
                    Wounds.HitPlate(this,enemy,shot,source);
                else if (charge?.DirectShell==true && enemy.Team.Stats.Human)
                {
                    BlastPerson(charge,at,enemy,0,aim,source,direct:true,head:head);
                }
                else
                    Wounds.HitBody(this,enemy,shooter,shot,aim,head,heavy,source);
                if (hull) enemy.ImpactDirection=aim;
            }
            if (charge!=null && shot.Strike!=Strike.Pass)
            {
                if (shot.Strike==Strike.Ground) Map.Routes.MarkImpact(at);
                // Skip only a confirmed hit. A miss affects the intended
                // target just like anybody else at that distance.
                Explode(charge,impact,wall,hit ? enemy : null,shot.Muzzle,screen:enemy,source:source);
                return shot;
            }
            // A bullet affects everybody along its actual path once, including its intended target.
            // Heavy impacts stay local and keep their own pressure scale.
            // Face to face with whoever fires, across a room, nobody goes to ground. He shoots back.
            bool Faces(Person q) => shooter!=null && q.Meets(shooter) && q.Building.InSight(Map,q,shooter);
            bool trace=!heavy && shot.Weapon!=Weapon.Launcher;
            float reach=trace ? Laws.PassRadius : 4;
            float pressure=heavy ? .47f : .116f;
            if (!trace && shot.Strike==Strike.Pass)
            {
                enemy?.NoteShot(shot.Muzzle,Ticks);
                enemy?.Suppress(from,pressure*.5f,Ticks,aloft:shooter?.Airborne==true);
                return shot;
            }
            bool masonry=enemy==null && wall!=null;
            var start=trace ? shot.Muzzle : impact;
            var travel=impact-start;
            float length=Mathf.Max(.0001f,travel.sqrMagnitude);
            var a=start.Ground();
            var span=at-a;
            float horizontal=Mathf.Max(.0001f,span.sqrMagnitude);
            double slope=ShotSlope(span);
            var pad=Vector2.one*(reach+ProneFront+SectorPad);
            var (left,right,bottom,top)=ShotCells(Vector2.Min(a,at)-pad,Vector2.Max(a,at)+pad);
            int mask=hit && enemy!=null && !Hostile(enemy.Team.Side,shot.Side) ? NeedsAid-1 : Opponents(shot.Side);
            for (int y=bottom;y<=top;y++)
            {
                var (first,last)=ShotRow(y,left,right,a,slope,pad.x);
                for (int cell=first;cell<=last;cell++)
                for (var q=(occupants[cell]&mask)!=0 ? sectors[cell] : null;q!=null;q=q.NextInSector)
                {
                    if (!Hostile(q.Team.Side,shot.Side) && !(hit && q==enemy) ||
                        !q.Mobile || !q.Team.Stats.Human || q.Inside && !q.AtPost && !q.Fighting || Faces(q)) continue;
                    float d=ShotPath.GapSquared(q.Aperture,a,span,horizontal);
                    if (d>=(reach+ProneFront)*(reach+ProneFront)) continue;
                    if (trace)
                    {
                        var centre=DirectPoint(q,out var stance);
                        // Centre of the head hit volume, above the torso or ahead of a prone chest.
                        if (!q.AtPost) centre+=stance==Stance.Prone ? (q.Facing*((ProneFront+.24f)*.5f)).World(.04f) : Vector3.up*HeadOffset;
                        d=Laws.MissSquared(start,travel,length,centre,out var near);
                        if (d>=reach*reach || q.Inside && Mathf.Abs(near.y-centre.y)>FloorTolerance ||
                            !(masonry && q.Building==wall && wall.Faces(q.Post,from,readOnly:true)) &&
                            !Map.PressureReaches(near,centre)) continue;
                    }
                    else if (d>=reach*reach || q.Inside && wall!=null && q.Building!=wall ||
                        (q.Inside || wall!=null) && Mathf.Abs(DirectPoint(q).y-impact.y)>FloorTolerance) continue;
                    q.NoteShot(shot.Muzzle,Ticks);
                    q.Suppress(from,trace ? Laws.PassStrain(Mathf.Sqrt(d),q.Pinned) : pressure*(1-d/(reach*reach)),Ticks,
                        aloft:shooter?.Airborne==true);
                }
            }
            return shot;
        }

        static bool ShortThrow(Person p,Vector2 at) => (p.Aperture-at).sqrMagnitude is >=2*2 and <8*8;

        // The caller supplies a known ground position, never a hidden unit to track.
        internal bool TryLob(Person p,Vector2 at,bool ordered=false) =>
            !p.Inside && p.WeaponAvailable && !p.Walking && !p.Ducked && CanLob(p) &&
            (ordered || p.GrenadeReady(Ticks)) &&
            (Person.InThrowRange((p.Position-at).sqrMagnitude) || !ordered && ShortThrow(p,at)) &&
            p.Bears(at-p.Position,Ticks) && ThrowAt(p,at,null,ordered);

        internal bool TryThrow(in Look look,Person enemy)
        {
            var p=look.Observer;
            var at=enemy.Aperture;
            if (ShortThrow(p,at)) return TryLob(p,at);
            p.NextThrow=Ticks+80+ActionDelay(p);
            if (!enemy.Sheltered && !enemy.Team.Armored)
            {
                bool cluster=false;
                foreach (var q in enemy.Team.People)
                    if (q!=enemy && q.Mobile && DistanceSquared(q.Aperture,at)<16 && look.Sees(Map,q))
                    { cluster=true; break; }
                if (!cluster) return false;
            }
            return ThrowAt(p,at,enemy);
        }

        // The best and the worst anybody throws at full reach.
        const float NearMiss=.8f, MissSpread=3.8f;
        internal const float WideMiss=NearMiss+MissSpread;

        bool ThrowAt(Person p,Vector2 at,Person enemy,bool ordered=false)
        {
            if (!ordered && LeftToAttack(p,enemy?.Position ?? at)) return false;
            bool lob=ShortThrow(p,at);
            if (!Clear(at,enemy==null ? Map.CollisionFloor(at)+Grenade.Radius :
                Map.SightBase(at,enemy.Inside ? enemy.Building : null)+enemy.FloorHeight)) return false;
            float angle=p.Roll()*Mathf.PI*2;
            float scatter=NearMiss+p.Roll()*MissSpread;
            if (lob) scatter*=(p.Aperture-at).magnitude/Person.LongThrow;
            var error=Map.Size.Clamp(at+new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*scatter)-at;
            var round=GrenadeFlight(p,enemy,at,out var building,error);
            // At a man in a room, only one that goes in on his floor.
            if (enemy?.Inside==true && (building!=enemy.Building ||
                Mathf.Abs(round.Landing.y-Map.SightBase(at,building)-enemy.FloorHeight)>=FloorTolerance)) return false;
            // The arc can clip a wall or settle on a different floor after scatter.
            if (!Clear(round.Landing.Ground(),round.Landing.y)) return false;
            LaunchGrenade(p,at,round,building);
            return true;

            bool Clear(Vector2 point,float height)
            {
                bool Shielded(Person mate)
                {
                    var body=mate.Position.World(BlastBody(mate,mate.SightGround(Map,mate.Position)));
                    return !Map.ClearWalls(point.World(height),body);
                }
                if (lob && !Shielded(p)) return false;
                // The assault order coordinates the volley. Only individual throws wait for a clear patch.
                if (!ordered)
                    foreach (var active in live)
                        if (!Hostile(active.round.Side,p.Team.Side) && DistanceSquared(active.round.Landing.Ground(),point)<81) return false;
                foreach (var team in Allies(p.Team.Side))
                {
                    if (team.Isolated || team.Safe) continue;
                    foreach (var mate in team.People)
                    {
                        if (mate.Health==Condition.Dead || mate.Aboard) continue;
                        float d2=DistanceSquared(mate.Position,point);
                        if (d2>=25) continue;
                        if (lob)
                        {
                            if (mate.Inside || !Shielded(mate)) return false;
                            continue;
                        }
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

        internal void LaunchGrenade(Person p,Vector2 at,Grenade round,Structure building)
        {
            p.Team.NextAreaEvent=Ticks+400+ActionDelay(p);
            Witnesses spotted=default;
            foreach (var (side,picture) in pictures)
            {
                if (Hostile(side,round.Side))
                {
                    if (!Visible(p,side)) continue;
                    spotted.Add(side);
                }
                picture.Grenades.Add(round);
            }
            live.Add((round,building,spotted,p));
            windups.Add((p,round.Release,p.AtPost));
            AllGrenades.Add(round);
            --p.Grenades;
            p.ShotFacing=(at-p.Aperture).normalized;
            p.ThrowInterrupted=false;
            p.ThrowUntil=Ticks+Grenade.Gesture;
            p.NextThrow=Ticks+260+p.CombatTiming%65;
            p.NextRound=Ticks+26;
            p.BreakBurst(Ticks);
        }

        internal Grenade GrenadeFlight(Person thrower,Person enemy,Vector2 at,out Structure building,Vector2 error=default)
        {
            // A window belongs to the house, though it lies on the outer face.
            var room=enemy?.Inside==true && (enemy.Building.Contains(at) || enemy.AtPost && enemy.Building.CanAdapt && at==enemy.Aperture) ?
                enemy.Building : null;
            var aim=at.World((room==null ? Map.CollisionFloor(at) : Map.SightBase(at,room)+enemy.FloorHeight)+Grenade.Radius);
            // A man at a window is reached through it, one behind a parapet well over its edge.
            Vector3? opening=room!=null && enemy.AtPost && room.HasPort(enemy.Post) ?
                enemy.Aperture.World(Map.SightBase(at,room)+enemy.FloorHeight+room.PortHeight(enemy.Post,Stance.Stand)) : null;
            return Throw(thrower,aim,room,out building,error,opening:opening);
        }

        float ThrowSpeed(Person thrower) => Laws.GrenadeThrowSpeed*(thrower.Shape(Ticks)==Stance.Stand ? 1 : Laws.KneelingThrow);

        // The slowest throw, then flatter and higher ones, until one comes to rest at the place: through a window, over a wall.
        // Into a trench or at a man at a window he aims at the opening. He allows for how far it rolls on. Otherwise the one that lies nearest to it when it goes off.
        static readonly float[] lofts={ 0,-.5f,-1,.5f,1 };
        Grenade Throw(Person thrower,Vector3 aim,Structure room,out Structure building,Vector2 error=default,int? start=null,Vector3? opening=null)
        {
            var from=DirectPoint(thrower);
            float speed=ThrowSpeed(thrower);
            var order=new Grenade(from,aim,thrower.Team.Side,start ?? Ticks,thrower.Key);
            (Grenade round,Structure building,Vector3 lead,float loft) best=default;
            float nearest=float.PositiveInfinity;
            bool entered=false;
            var mark=opening ?? (room==null ? aim.Ground().World(Mathf.Max(aim.y,Map.Natural(aim.Ground())+Grenade.Radius)) : aim);
            foreach (float loft in lofts)
            {
                var lead=mark;
                for (int i=0;i<3 && (!entered || nearest>NearMiss*NearMiss);i++)
                {
                    var end=room;
                    var round=Fly(order,from,Laws.Throw(from,lead,speed,loft),0,ref end);
                    float miss=(round.Landing-aim).sqrMagnitude;
                    bool enters=(room==null || end==room) && Mathf.Abs(round.Landing.y-aim.y)<FloorTolerance && round.Still<round.Explosion;
                    if (enters==entered ? miss<nearest : enters)
                    {
                        (entered,nearest)=(enters,miss);
                        best=(round,end,lead,loft);
                    }
                    // It rolls on for about the same share of the way.
                    float went=Vector2.Dot((round.Landing-from).Ground(),(aim-from).Ground());
                    if (went<=0) break;
                    lead=Vector3.LerpUnclamped(from,lead,(aim-from).Ground().sqrMagnitude/went).Ground().World(mark.y);
                }
            }
            building=best.building;
            if (error==default) return best.round;
            building=room;
            return Fly(order,from,Laws.Throw(from,best.lead+error.World(0),speed,best.loft),0,ref building);
        }

        readonly List<Grenade.Leg> stretches=new(48);

        // It falls, bounces and rolls until it lies still or goes off. One that is already under way keeps what it has flown.
        internal Grenade Fly(in Grenade round,Vector3 at,Vector3 speed,float after,ref Structure building)
        {
            const int most=48;
            const float stride=.5f, lift=.05f;
            const float second=Production.TicksPerSecond;
            stretches.Clear();
            round.Flown(after,stretches);
            bool touched=round.Touched(after), rolls=false;
            float touch=touched ? round.Lands-round.Release : Grenade.Fuse;
            int key=round.ThrowerKey;
            var wall=building;
            while (after<Grenade.Fuse && stretches.Count<most)
            {
                float left=(Grenade.Fuse-after)/second;
                ShotPath path;
                if (!rolls)
                {
                    // Down to two metres below, in case the ground falls away.
                    float drop=2+Mathf.Max(0,at.y-Map.CollisionFloor(at.Ground()));
                    float time=Mathf.Min(left,(speed.y+Mathf.Sqrt(Mathf.Max(0,speed.y*speed.y+2*Shell.Gravity*drop)))/Shell.Gravity);
                    var pull=Vector3.down*Shell.Gravity;
                    var bend=pull*(-.5f*time*time);
                    path=Trace(at,at+speed*time-bend,bend);
                    stretches.Add(new(after,at,speed,pull));
                    time*=path.Time;
                    after+=time*second;
                    speed+=pull*time;
                    at=path.Passed ? path.Point : Rest(path);
                    if (path.Passed && !path.Outside) continue;
                    if (!touched) touch=after;
                    touched=true;
                    // A smoke tube's round bursts there.
                    if (path.Outside || round.SmokeTube!=0) break;
                    Bounce(path);
                    continue;
                }
                float pace=speed.magnitude;
                var way=speed.Ground().normalized;
                if (pace<.05f)
                {
                    pace=0;
                    if (at.y>Map.CollisionFloor(at.Ground())+2*Grenade.Radius) break;
                    way=Map.GroundNormal(at.Ground(),false).Ground().normalized;
                    if (way==default) break;
                }
                var ahead=at.Ground()+way*stride;
                path=Trace(at+Vector3.up*lift,(ahead+way*Grenade.Radius).World(at.y+lift),default);
                if (path.Outside) break;
                if (!path.Passed && path.Normal.y<.7f)
                {
                    // Up to the wall or the bank, and back from it.
                    if (pace==0) break;
                    float gap=(stride+Grenade.Radius)*path.Time+Grenade.Radius/Mathf.Min(-.2f,Vector2.Dot(way,path.Normal.Ground()));
                    float time=Mathf.Min(left,Mathf.Max(0,gap)/pace);
                    stretches.Add(new(after,at,(way*pace).World(0)));
                    after+=time*second;
                    at=(at.Ground()+way*(pace*time)).World(at.y);
                    speed=(way*pace).World(0);
                    Bounce(path);
                    speed.y=0;
                    rolls=true;
                    continue;
                }
                var next=ahead.World(Under(ahead.World(at.y+stride))+Grenade.Radius);
                var along=next-at;
                // Over an edge it falls.
                if (pace>0 && (along.y<-stride || along.y<-.5f*Shell.Gravity*Laws.Square(stride/pace)-lift))
                {
                    speed=(way*pace).World(0);
                    rolls=false;
                    continue;
                }
                float length=along.magnitude;
                along/=length;
                float gain=-Shell.Gravity*(Footing(path,ahead).Roll*along.Ground().magnitude+along.y);
                if (pace==0 && gain<=0) break;
                float end=pace*pace+2*gain*length;
                float seconds=end>0 ? 2*length/(pace+Mathf.Sqrt(end)) : -pace/gain;
                var leg=new Grenade.Leg(after,at,along*pace,along*gain);
                stretches.Add(leg);
                after+=Mathf.Min(left,seconds)*second;
                at=leg.At(after);
                speed=leg.SpeedAt(after);
            }
            stretches.Add(new(after,at));
            var flown=stretches.ToArray();
            var ended=new Grenade(round,flown,touch,0);
            // A blind gun recess is inside the footprint, but outside the crew compartment.
            building=wall==null || wall.Collapsed || !wall.Contains(ended.Landing.Ground()) || !wall.CanAdapt && wall.Overhead>0 ? null : wall;
            return new Grenade(round,flown,touch,building?.Stage ?? 0);

            ShotPath Trace(Vector3 a,Vector3 b,Vector3 bend) =>
                ShotPath.Toss(Map,a,b,bend,hulls:ShotHulls(a.Ground(),b.Ground()),launchKey:key);

            float Under(Vector3 above)
            {
                var ground=above.Ground();
                float floor=wall is { CanAdapt:true } && wall.Contains(ground) ? Map.Natural(wall.Center)+wall.Floor : Map.CollisionFloor(ground);
                return above.y<=floor ? floor : ShotPath.Toss(Map,above,ground.World(floor),default,verticalToFloor:true).Point.y;
            }

            Laws.Footing Footing(in ShotPath path,Vector2 at) => path.Material switch
            {
                CoverMaterial.Timber => Laws.Planks,
                CoverMaterial.Stone or CoverMaterial.Metal => Laws.Masonry,
                CoverMaterial.Fabric or CoverMaterial.Sandbag => Laws.LooseEarth,
                _ => path.Hull || path.Wall!=null ? Laws.Masonry : Laws.FootingAt(Map,at)
            };

            void Bounce(in ShotPath path)
            {
                if (path.Wall!=null) wall=path.Wall;
                var normal=path.Normal==default ? Vector3.up : path.Normal;
                float into=Vector3.Dot(speed,normal);
                if (into>0) (normal,into)=(-normal,-into);
                var footing=Footing(path,at.Ground());
                var tangent=(speed-normal*into)*footing.Along;
                float back=-into*footing.Into;
                // Once it no longer hops higher than it is thick, it rolls.
                rolls=normal.y>.7f && back*back<2*Shell.Gravity*Grenade.Radius;
                speed=rolls ? tangent : tangent+normal*back;
            }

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

        static int ActionDelay(Person p) => p.ScanTurn*17%91;

        internal bool SeenBlast(Vector3 point,int side,Structure building=null)
        {
            var at=point.Ground();
            float height=point.y-Map.SightBase(at,building)-(building?.Floor ?? 0);
            foreach (var team in Allies(side))
                if (!team.Isolated && !team.Safe)
                    foreach (var p in team.People)
                    {
                        if (!p.Mobile) continue;
                        // A guard can see the room behind their port. The floor and partitions still count.
                        if (building!=null && p.Inside && p.Building==building)
                        {
                            float eye=p.FloorHeight+p.EyeHeight(Map,Ticks);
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
            // Somebody in the next sector can already have claimed a landing in this one. No fuse is long enough to get further.
            foreach (var p in PeopleNear(path.Start,(path.Front-path.Start).magnitude+Sector))
                if (path.BlockedBy(p)) return false;
            return true;
        }

        internal void Scatter(Grenade round,Structure building) =>
            Explode(BlastCharge.Grenade,round.Landing,building,warningUntil:round.Explosion);

        internal void Blast(Grenade round,Structure building,HitSource source=default)
        {
            var at=round.Landing.Ground();
            Damage(building,BlastCharge.Grenade.Breach,round.Landing);
            if (building==null) ShakeGround(at);
            Explode(BlastCharge.Grenade,round.Landing,building,source:source);
        }

        static bool OpenPosition(Structure room) => !room.CanAdapt && room.Overhead==0;

        internal const float VehicleBody=1.5f, FootBody=.8f, LowBody=.37f, BurstLift=.01f;
        float BlastBody(Person p,float floor)
        {
            if (!p.Team.Stats.Human) return floor+VehicleBody;
            if (p.Climbing || !p.Inside && Map.CutWeight(p.Position)>Battlefield.TrenchBank) return floor+BodyHeight(Map,p,Ticks);
            if (p.Inside && p.Building.Ring)
                return floor+TorsoHeight(true,p.Ducked ? Stance.Prone : p.Exposed ? Stance.Stand : p.Stance);
            return floor+(p.AtPost && !p.Ducked ? PostBodyHeight : p.Between(FootBody,FootBody,LowBody,Ticks));
        }

        // With a list for those it reaches nothing happens. It gets everybody and how much of him this burst can be expected to cost.
        internal void Explode(BlastCharge charge,Vector3 impact,Structure building,Person struck=null,
            Vector3? muzzle=null,Person screen=null,int? warningUntil=null,HitSource source=default,
            List<(Person who,float share)> reached=null,bool previewHit=false)
        {
            var at=impact.Ground();
            bool lands=!warningUntil.HasValue && reached==null;
            var cut=previewHit && reached!=null ? building?.AfterHit(impact,charge.Breach) : building;
            if (lands)
            {
                CutPhone(impact,charge);
                Deployed.Blast(charge,impact);
                Helicopters.DamagePad(impact,charge);
                MarkCamp(impact,charge);
                if (assaults.Count>0 && source.By!=null) CoveringBurst(source.By.Team,charge,impact);
            }
            var origin=impact;
            if (building!=null && struck!=null && muzzle.HasValue)
                origin=Vector3.MoveTowards(impact,muzzle.Value,.1f);
            bool overhead=charge!=BlastCharge.Grenade && charge!=BlastCharge.Autocannon && !charge.DirectShell;
            if (overhead) origin.y+=BurstLift;
            // Backing up along a grazing shot can clear a timber return or the next bag.
            bool onCover=struck==null && (building!=null ? muzzle.HasValue :
                (overhead || muzzle.HasValue) && Map.WallTop(at)>=impact.y);
            Vector3 FragmentStart(Vector3 end) => onCover ? Vector3.MoveTowards(impact,end,.001f) : origin;
            var sourceRoom=building is { CanAdapt:true, Collapsed:false } &&
                (overhead || building.Contains(origin.Ground())) ? building : null;
            // A built gun position can share a sight cell with a burst just outside its face.
            if (sourceRoom==null)
                foreach (var work in Map.ShotCandidates(at,at))
                    if (work.HasFixedGun && !work.Collapsed && work.Contains(at,.1f))
                    { sourceRoom=work; break; }
            var sourceSurface=sourceRoom==building ? cut : null;
            // Any vehicle or wreck can screen a burst, regardless of the intended target.
            float radius=lands ? charge.PressureRadius : charge.FragmentRadius;
            var reach=Vector2.one*radius;
            var hulls=ShotHulls(at-reach,at+reach);
            screen??=struck;
            var burst=overhead ? origin : impact;
            var hullOrigin=burst;
            // A hull can slide over the impact. Only an embedded burst starts at the incoming face.
            if (muzzle is Vector3 from && screen?.HullPresent==true &&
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
                if (lands ? distance2>=reach2 : distance2>reach2) continue;
                // Landing and burst test the same physical openings against current cover and occupants.
                if (warningUntil is int until)
                {
                    if (!human || OpenToBlast(p,room,body)==BlastPath.Blocked) continue;
                    // Smoke hides the warning without stopping fragments or pressure.
                    if (Map.Smoke.Count>0 && !Map.ClearSmoke(p.AtPost ? DirectPoint(p) :
                        p.Position.World(floor+p.EyeHeight(Map,Ticks)),impact)) continue;
                    if (room!=null) p.DuckForGrenade(Ticks,until);
                    else p.Dive(Map,at,until,Ticks,this);
                    continue;
                }
                float d=Mathf.Sqrt(distance2);
                var away=d2>.000001f ? delta.normalized : -p.Facing;
                if (!human)
                {
                    var end=p.Position.World(body);
                    float chance=CrossesHull(end,p) ? 0 : HullBlastChance(charge,FragmentStart(end),p,d,end,sourceRoom,sourceSurface);
                    if (reached!=null) reached.Add((p,chance/p.Team.Vehicle.Durability));
                    else if (chance>=1 || chance>0 && p.Roll()<chance) p.Wound(false,Ticks,source:source);
                    continue;
                }
                var open=OpenToBlast(p,room,body);
                if (reached!=null) reached.Add((p,BlastChance(charge,at,p,d,open,out _)));
                else BlastPerson(charge,at,p,d,away,source,open);
            }

            // Resolve the blast against the surface that existed when the round landed.
            if (lands)
            {
                // A direct round was meant for whoever is crossing, not for the deck. What is laid on the place itself counts.
                if (source.Cause!=BattleCause.Gunfire) DamageBridges(charge,impact);
                if (building==null && struck==null) Map.BreachWalls(at,charge,this);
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
                        if (!room.CanAdapt || CrossesHull(end) || ShotPath.Crosses(Map,cut,origin,end))
                            return BlastPath.Blocked;
                        // The roof was tested on the path. The storey below still shelters the ground floor.
                        if (room.TwoStorey && p.Lift<room.RoofLevel-room.Pitch &&
                            origin.y>=Map.Natural(room.Center)+room.Floor+(Mathf.Floor(p.Lift/room.Pitch)+1)*room.Pitch)
                            return BlastPath.Blocked;
                        return BlastPath.SameBay;
                    }
                    bool raised=p.AtPost && !p.Ducked && p.Stance!=Stance.Prone && room.HasPort(p.Post);
                    // A guard in the hall can be exposed through a breached door without occupying a firing port.
                    bool inHall=room.CanAdapt && !p.AtPost;
                    // A smashed firing post can't be assigned again, but it can't shield the
                    // occupant either. Trace the remaining wall until they get clear.
                    if (room!=building && !inHall && !room.Ring && (!open || warningUntil.HasValue) &&
                        (!raised || !room.Bunker && !room.WindowLost(p.Post) && !room.Faces(p.Post,at)))
                        return BlastPath.Blocked;
                    // A lookout can be exposed through a narrow slot even when the torso is below it.
                    if (raised && room.Bunker)
                    {
                        // The muzzle protrudes beyond the lip. Trace to the lookout just inside the recess.
                        var slit=room.ToLocal(room.Port(p.Post));
                        slit.y=ShotPath.BunkerBack+.01f;
                        end=room.ToWorld(slit).World(Map.Natural(room.Center)+p.FloorHeight+room.PortHeight(p.Post));
                    }
                    else if (raised && (room.CanAdapt || room.Nest && room.Faces(p.Post,at))) end=DirectPoint(p);
                }
                var start=FragmentStart(end);
                if (room!=null && ShotPath.Crosses(Map,room==building ? cut : room,start,end)) return BlastPath.Blocked;
                if (CrossesHull(end)) return BlastPath.Blocked;
                var cover=!(room!=null && room==building && room.FixedDeck) && !BlastLine(start,end,sourceRoom,room,sourceSurface) ?
                    BlastPath.Blocked : FragmentCover(p,room,impact);
                // A shell hole turns fragments, but it is too shallow for the pressure front of a heavy round.
                // Only a dug trench, a wall or a hull stops that.
                if (charge.Shock>0 && room==null && cover is BlastPath.Blocked or BlastPath.Lip &&
                    (p.Position-at).sqrMagnitude<charge.Core*charge.Core &&
                    Map.CutWeight(p.Position)==0 && Map.Craters.Weight(p.Position)>.13f &&
                    BlastLine(start+HoleLip,end+HoleLip,sourceRoom,surface:sourceSurface)) return BlastPath.Rim;
                return cover;
            }
        }

        // Clears the thrown-up edge of the deepest shell hole, and nothing as high as a sandbag wall.
        static readonly Vector3 HoleLip=Vector3.up*.7f;

        internal static float BlastExposure(BlastPath path,float posture=CrouchedArea) => path switch
        {
            BlastPath.Slit => .012f,
            BlastPath.Lip or BlastPath.Rim => .024f,
            BlastPath.Window => .04f,
            BlastPath.Rest => .06f,
            _ => posture
        };

        internal const float ProneArea=.26f, PostBodyHeight=1.02f;
        internal const float CrouchedArea=.66f;
        internal enum BlastPath : byte { Blocked, Slit, Lip, Rim, Window, Rest, SameBay, OpenPost }

        // What the walls of a shelter leave open to a burst outside them.
        internal static BlastPath Walls(Structure room) => room.Bunker ? BlastPath.Slit : !room.CanAdapt ? BlastPath.SameBay :
            room.Fortification>=Structure.Fortified ? BlastPath.Window : BlastPath.Rest;

        // Only classify partial exposure after the trace has cleared the actual opening.
        internal BlastPath FragmentCover(Person p,Structure room,Vector3 impact)
        {
            var at=impact.Ground();
            if (room?.Bunker==true) return Walls(room);
            if (room?.Nest==true)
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
                return Walls(room);
            }
            else if (!p.Climbing && (room==null || room.Ring))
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
        bool BlastLine(Vector3 origin,Vector3 end,Structure source,Structure room=null,Structure surface=null) =>
            (source==null || source==room || !ShotPath.Crosses(Map,surface ?? source,origin,end)) &&
            Map.ClearViewAt(origin.Ground(),origin.y,end.Ground(),end.y,from:source,into:room);

        // How likely this burst hurts somebody there, as he stands, lies or ducks before the pressure throws him down.
        float BlastChance(BlastCharge charge,Vector2 at,Person p,float distance,BlastPath path,out float posture)
        {
            posture=p.Ducked ? ProneArea : p.Inside ? .5f : p.Between(1,CrouchedArea,ProneArea,Ticks);
            if (path==BlastPath.Blocked || distance>charge.FragmentRadius) return 0;
            float exposure=BlastExposure(path,posture);
            // An occupied opening fills more of the blast as the burst approaches its mouth.
            if (path is BlastPath.Rest or BlastPath.Window && p.AtPost && p.Building.CanAdapt && p.Building.HasPort(p.Post))
            {
                float width=2*p.Building.PortHalfWidth(p.Post);
                float gap=DistanceSquared(at,p.Building.Port(p.Post));
                exposure=Mathf.Lerp(exposure,posture,width*width/Mathf.Max(.01f,gap));
            }
            // Pressure can follow a clear opening into cover. A sealed wall still stops it above.
            return charge.FragmentChance(exposure,distance,path is BlastPath.SameBay or BlastPath.Rim || charge==BlastCharge.Thermobaric);
        }

        // How hard a burst this far away keeps somebody down.
        static float BlastPressure(BlastCharge charge,float distance)
        {
            float fraction=distance/charge.PressureRadius;
            return charge==BlastCharge.Autocannon ? .47f*(1-fraction*fraction) :
                (1.5f+.5f*Mathf.Max(0,1-distance/charge.Core))*(1-fraction);
        }

        void BlastPerson(BlastCharge charge,Vector2 at,Person p,float distance,Vector2 away,in HitSource source,
            BlastPath path=BlastPath.SameBay,bool direct=false,bool head=false)
        {
            float impulse=Mathf.Max(0,1-distance/charge.Core);
            bool inside=p.Inside;
            bool light=charge==BlastCharge.Autocannon;
            float pressure=BlastPressure(charge,distance);
            bool clear=path!=BlastPath.Blocked;
            // The report of the gun comes with its shell, as it does with a bullet. Whatever else goes off says only where it fell.
            bool heard=source.Cause==BattleCause.Gunfire;
            if (heard) p.NoteShot(source.Muzzle,Ticks);
            // A blocked blast already paid the wall loss. Only a screen on the open path adds protection.
            p.Suppress(heard ? source.Muzzle.Ground() : at,clear ? pressure : pressure*.2f,Ticks,clear && path!=BlastPath.SameBay,
                aloft:source.By?.Airborne==true,fell:!heard);
            if (!light && distance<25) p.Team.Spacing=Mathf.Min(1,p.Team.Spacing+.25f);
            if (!clear || distance>charge.FragmentRadius) return;

            float chance=BlastChance(charge,at,p,distance,path,out float posture);
            float roll=direct ? 0 : p.Roll();
            if (direct || roll<chance)
            {
                bool severe=direct || roll<chance*(impulse>0 ? charge.Severity : .25f);
                if (!inside) freshCasualties.Add(p);
                p.ResolveInjury(Map,severe,p.Roll(),Ticks,away,head,blast:true,source:source);
            }
            // An indoor loss may already have been moved to the door.
            if (impulse>0 && (!inside || p.Mobile))
                p.KnockDown(Map,away,impulse*charge.Scale*.62f*Mathf.Sqrt(posture),Ticks,this);
        }

        float HullBlastChance(BlastCharge charge,Vector3 origin,Person p,float distance,Vector3 end,Structure source,Structure surface=null)
        {
            bool openRoof=p.Team.Role==Role.Badger && (p.Team.LaidAt>=0 || Ticks<p.Team.PackUntil);
            bool armored=p.Team.Armored && !openRoof;
            if (charge==BlastCharge.Autocannon && armored) return 0;
            // A low burst hits the MRAP's raised floor. Direct penetrations and blasts up at the cab bypass it.
            if (p.Team.Role==Role.AFV && origin.y<p.PhysicalBed(Map).Height+p.Team.Vehicle.Plates.Hull.min.y)
            {
                var offset=origin.Ground()-p.Position;
                var hull=p.Team.Vehicle.Plates.Hull;
                if (BattleMath.Contains(hull,new Vector3(Vector2.Dot(offset,p.Facing),hull.center.y,
                    Vector2.Dot(offset,Vector2.Perpendicular(p.Facing)))))
                {
                    if (charge==BlastCharge.Grenade) return 0;
                    distance*=1.5f;
                }
            }
            float range=charge==BlastCharge.Grenade || charge==BlastCharge.Autocannon ? charge.FragmentRadius :
                VehicleBlastRange(armored);
            if (distance>=range || !BlastLine(origin,end,source,surface:surface)) return 0;
            return charge!=BlastCharge.Grenade ? VehicleBlastChance(armored,distance,range) :
                armored ? 1 : distance<2 ? .96f : .68f;
        }

        internal static float VehicleBlastRange(bool armored) => armored ? 2.5f : 8;
        internal static float VehicleBlastChance(bool armored,float distance,float range) =>
            (armored ? .18f : .7f)*(1-Mathf.Max(1.2f,distance)/range);
    }
}
