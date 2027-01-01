using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum BattleOutcome { Wounded, Killed, VehicleDestroyed, Saved }
    internal enum BattleCause
    {
        Unknown, Gunfire, Grenade, Mortar, Artillery, Drone, AirStrike,
        APMine, ATMine, IED, Demolition, Treatment, Evacuation, Fuel, Crash, Fire
    }

    // Keys identify people across replacements. A crew has the hull's key and call sign.
    internal readonly struct BattleActor
    {
        public readonly int Side, Unit, Key, Slot;
        public readonly string Name, Call, Build;
        public readonly Role? Role;
        public readonly Faction Equipment;
        // What a vehicle is, whatever its crew is called.
        internal string Model => Build!=null ? VehicleLibrary.Reference(Build).Call : Profile.Roster[(int)Role.Value].OrderName(Equipment);

        internal BattleActor(Person p)
        {
            Side=p.Team.Side; Unit=p.Team.Id; Key=p.Key; Slot=p.Slot;
            Name=p.Team.History!=null && p.Team.History.Identities.TryGetValue(p.Key,out var veteran) ? veteran.name : p.Name;
            Call=p.Team.Call; Role=p.Team.Role; Equipment=p.Team.Equipment;
            Build=p.Team.Vehicle?.Build;
        }

        // Off-map aircraft have an owner but no roster slot.
        internal BattleActor(Force owner,string name,Role? role=null)
        {
            Side=owner?.Side ?? 0; Unit=Key=Slot=-1;
            Name=Call=name; Role=role; Equipment=owner?.Faction ?? default; Build=null;
        }
    }

    // Keep the original firer through flight, replacement, capture and bleeding.
    internal readonly struct HitSource
    {
        internal readonly Person By;
        internal readonly Force Air;
        internal readonly BattleCause Cause;
        internal readonly Weapon? Weapon;
        internal readonly VehicleMount Mount;
        internal readonly bool BlastRound;
        internal readonly byte Caliber;
        // Where a direct round struck and the push it brought along, N s. Zero for everything else.
        internal readonly Vector3 At, Push;
        // Where it was fired from.
        internal readonly Vector3 Muzzle;

        internal HitSource(Person by,BattleCause cause) : this() { By=by; Cause=cause; }
        internal HitSource(Force air) : this() { Air=air; Cause=BattleCause.AirStrike; }
        internal HitSource(Person by,Weapon weapon,Vector3 muzzle,Vector3 impact,byte caliber=0,bool blast=false) : this(by,BattleCause.Gunfire)
        {
            Weapon=weapon; Caliber=caliber; BlastRound=blast;
            (At,Muzzle)=(impact,muzzle);
            var way=impact-muzzle;
            Push=way.normalized*(1000*(weapon==Siltline.Weapon.Launcher ? Laws.MissileMomentum :
                Laws.Momentum(caliber,blast,Laws.Kilometres(weapon,way.magnitude))));
        }
        internal HitSource(Person by,in Shot shot) : this(by,shot.Weapon,shot.Muzzle,shot.Impact,shot.Caliber,shot.BlastRound) => Mount=shot.Mount;

        // What it does to a hull. A warhead from the air burns through like a missile, and a shell or a
        // mine hits like a heavy gun.
        internal Weapon Against => Weapon ?? Cause switch
        {
            BattleCause.Drone or BattleCause.AirStrike => Siltline.Weapon.Launcher,
            BattleCause.Mortar or BattleCause.Artillery or BattleCause.ATMine or BattleCause.IED or
                BattleCause.Demolition => Siltline.Weapon.Cannon,
            _ => default
        };
    }

    internal readonly struct BattleEvent
    {
        public readonly int Tick, Building, Seat;
        internal readonly Vector2 At;
        public readonly BattleOutcome Kind;
        public readonly BattleActor Victim, Actor;
        public readonly BattleCause Cause;
        public readonly Weapon? Weapon;
        public readonly byte CrewWounds;
        internal readonly string LossWeapon;
        // The plate the round that finished a hull came through, and where it left from. Null without a round.
        internal readonly string Face;
        internal readonly Vector2 From;

        internal BattleEvent(int tick,BattleOutcome kind,BattleActor victim,Vector2 at,in HitSource source,
            int building=-1,int seat=-1,byte crewWounds=0,Vector2 facing=default)
        {
            From=source.Muzzle.Ground();
            Face=kind==BattleOutcome.VehicleDestroyed && source.Muzzle!=default ? LossReport.FaceOf(facing,From-at) : null;
            Tick=tick; Kind=kind; Victim=victim; At=at; Building=building; Seat=seat; CrewWounds=crewWounds;
            Actor=source.By!=null ? new BattleActor(source.By) :
                new BattleActor(source.Air,source.Air?.Aircraft.Name);
            Cause=source.Cause; Weapon=source.Weapon;
            // The replay can name the firer even if the last crew never got a report out.
            LossWeapon=kind is BattleOutcome.Killed or BattleOutcome.VehicleDestroyed
                ? LossReport.Source(source.By,Cause,Weapon) : null;
        }
    }

    // What a side saw of the hit that cost it a unit: the weapon, where it came from, how far and what cover there was.
    // From is empty unless somebody saw who fired.
    internal readonly struct LossReport
    {
        internal readonly int Tick;
        internal readonly Vector2 At;
        internal readonly Vector2? From;
        internal readonly string Weapon, Face, Text;

        internal static string Source(Person shooter,BattleCause cause,Weapon? weapon,LauncherSpec launcher=null)
        {
            if (shooter?.Team.Vehicle!=null) return new BattleActor(shooter).Model;
            if (shooter==null || cause!=BattleCause.Gunfire) return Unnamed(cause,weapon);
            // A rifleman has spent his disposable tube by the time its round strikes.
            if (weapon==Siltline.Weapon.Launcher)
                return (launcher ?? (shooter.MemberRole==Role.Line ? shooter.Issue.LightLauncher : shooter.ATWeapon)).Name;
            if (weapon==Siltline.Weapon.MountedGun) return Unnamed(cause,weapon);
            return shooter.PersonalWeapon.Name;
        }

        // What the people who were hit can tell by the sound and the hole.
        static string Unnamed(BattleCause cause,Weapon? weapon) => cause switch
        {
            BattleCause.Gunfire => weapon switch
            {
                Siltline.Weapon.Launcher => "Anti-tank round", Siltline.Weapon.Cannon => "Cannon", Siltline.Weapon.Autocannon => "Autocannon",
                Siltline.Weapon.Machinegun or Siltline.Weapon.MountedGun => "Machine gun", _ => "Rifle fire"
            },
            BattleCause.Grenade => "Grenade", BattleCause.Mortar => "Mortar", BattleCause.Artillery => "Artillery",
            BattleCause.Drone => "Drone", BattleCause.AirStrike => "Air strike", BattleCause.APMine => "Anti-personnel mine",
            BattleCause.ATMine => "Anti-tank mine", BattleCause.IED => "Roadside bomb", BattleCause.Demolition => "Demolition charge",
            BattleCause.Fuel or BattleCause.Fire => "Fire", BattleCause.Crash => "Crash", _ => null
        };

        internal static string FaceOf(Vector2 facing,Vector2 incoming)
        {
            var (front,flank)=Shot.ArmorFace(facing,default,incoming.World(0),default,default);
            return front ? "front" : !flank ? "rear" : Vector2.Dot(Vector2.Perpendicular(facing),incoming)>0 ? "left flank" : "right flank";
        }

        // Without ground it is what our own round did to theirs.
        internal LossReport(int tick,Vector2 at,Vector2? from,string weapon,string face,string ground)
        {
            Tick=tick; At=at; From=from; Weapon=weapon; Face=face;
            string how=from is { } shooter ? $"{weapon}, {face}, {Mathf.RoundToInt((shooter-at).magnitude)} m" : face==null ? weapon : $"{weapon}, {face}";
            Text=ground==null ? how : $"{how}, {ground}";
        }
    }

    internal sealed class BattleLog : System.Collections.ObjectModel.ReadOnlyCollection<BattleEvent>
    {
        // Only the local roll call reads these. A new service key can belong to a rescued crew member.
        internal readonly Dictionary<int,(string name,int rank,int joined,int face)> Identities=new();
        // The number his face and build are drawn from: a veteran keeps the one of his first battle.
        internal int Face(int key) => Identities.TryGetValue(key,out var man) && man.face>=0 ? man.face : key;
        internal Dictionary<int,int> Rejoined;
        // Veterans posted to a seat in a vehicle, by its hull's key.
        internal readonly Dictionary<(int key,int seat),string> Seats=new();
        // A replay has no roster of its own: its people keep the names and faces they fought under.
        internal void NameAfter(BattleLog fought)
        {
            foreach (var (key,man) in fought.Identities) Identities[key]=man;
            foreach (var (seat,name) in fought.Seats) Seats[seat]=name;
        }
        internal BattleLog() : base(new List<BattleEvent>()) {}
        internal void Append(BattleEvent entry) => Items.Add(entry);
    }

    internal sealed partial class Section
    {
        internal BattleLog History;

        // Who has that seat: the veteran the roster posted there, or else the next name of the army that mans it.
        internal string CrewName(int seat) => History!=null && History.Seats.TryGetValue((Leader.Key,seat),out var veteran) ? veteran :
            Surname(Company?.Faction ?? Equipment,ScanStart+seat);
    }

    internal sealed partial class Person
    {
        HitSource woundedBy;
        bool saved;

        internal void Record(int tick,BattleOutcome kind,in HitSource source,int seat=-1)
        {
            Team.History?.Append(new BattleEvent(tick,kind,new BattleActor(this),Position,source,
                Inside ? Building.Id : -1,seat,Crew.Wounds,Facing));
        }

        // Whoever does it: a mate's dressing counts as much as a medic's.
        void SavedBy(Person helper,int tick,BattleCause cause)
        {
            if (saved || Health!=Condition.Unable || helper==null || helper==this) return;
            saved=true;
            Record(tick,BattleOutcome.Saved,new HitSource(helper,cause));
        }

        internal const int FieldExperienceLimit=80;

        // Recovery and replacement keep or discard the timer with the person.
        internal int NextFieldExperience { get; private set; }

        internal void FieldExperience(int tick)
        {
            if (tick<NextFieldExperience || Experience>=FieldExperienceLimit || !Mobile ||
                Team.Isolated || Team.Wiped || Team.Party>=0 || Team.Stats.Unarmed) return;
            Experience=Mathf.Min(FieldExperienceLimit,Experience+4);
            NextFieldExperience=tick+30*Production.TicksPerSecond;
        }

        internal void ShareExperience(int tick)
        {
            if (!Mobile || Team.People[Slot]!=this) return;
            foreach (var p in Team.People)
                if ((p.Position-Position).sqrMagnitude<Radio.VoiceReach*Radio.VoiceReach)
                    p.FieldExperience(tick);
        }
    }

    internal sealed partial class Radio
    {
        // A fresh call about a new or moving enemy, or one still being engaged.
        // Impacts never award experience or disclose what a blind round hit.
        void CreditContact(Person observer,in Sighting report)
        {
            if (game==null || !game.HostileReport(observer.Team.Side,report,now)) return;
            if (desk.Contacts.TryGetValue(report.Key,out var old) && (old.At>=report.At ||
                observer.Target?.Key!=report.Key && (old.Position-report.Position).sqrMagnitude<4*4)) return;
            observer.ShareExperience(now);
        }
    }

    public sealed partial class Skirmish
    {
        // After-action history. A desk hears only of what its own people saw (Witness below), and no decision ever does.
        readonly BattleLog battleEvents=new();
        internal BattleLog BattleEvents => battleEvents;

        // What the people of one player saw, told to that player's desk alone. Nothing in the battle asks for it.
        [LanLocal("Reports to the players")] Witness[] witnessed;
        [LanLocal("Reports to the players")] int eventsTold;

        internal void StepWitnesses()
        {
            witnessed??=System.Array.ConvertAll(pictures,p => new Witness(this,p.side,p.view));
            foreach (var witness in witnessed) witness.Step(eventsTold);
            eventsTold=battleEvents.Count;
        }

        sealed class Witness
        {
            // Smoke and dust hang over the impacts for a moment before anybody can judge them.
            const int Settling=3*Production.TicksPerSecond;
            readonly Skirmish game;
            readonly int side;
            readonly BattlePicture picture;
            readonly Dictionary<int,DeskUpdate> told=new();
            readonly Dictionary<FireMission,Salvo> salvos=new();
            readonly List<(FireMission mission,Vector2 at)> landing=new();
            readonly List<FireMission> finished=new();
            // Enemy soldiers each of our units has been seen to bring down, told when none has fallen to it for a while.
            // One man alone is no news: told one by one, a firefight would be a line every few seconds.
            const int Lull=10*Production.TicksPerSecond, Several=2;
            readonly Dictionary<int,(int count,int last,Vector2 at)> tallies=new();
            readonly HashSet<int> fallen=new();
            readonly List<int> settled=new();

            sealed class Salvo
            {
                internal Section Crew;
                internal Vector2 From, Sum;
                internal int Seen, Last;
                internal readonly HashSet<int> Down=new();
            }

            internal Witness(Skirmish game,int side,BattlePicture picture) => (this.game,this.side,this.picture)=(game,side,picture);

            internal void Step(int first)
            {
                Hulls();
                Duels();
                for (int i=first;i<game.battleEvents.Count;i++)
                    if (game.battleEvents[i] is var e && e.Victim.Side==side && e.Kind is BattleOutcome.Killed or BattleOutcome.VehicleDestroyed) Lost(e);
                Vehicles(first);
                Shells(first);
                Soldiers(first);
            }

            // Rifles, machine guns and grenades. Only a man one of us has in sight counts, and each only once.
            void Soldiers(int first)
            {
                for (int i=first;i<game.battleEvents.Count;i++)
                {
                    var e=game.battleEvents[i];
                    if (e.Actor.Side!=side || e.Actor.Unit<0 || e.Cause is not (BattleCause.Gunfire or BattleCause.Grenade) ||
                        !game.Hostile(e.Victim.Side,side) || Known(e.Victim.Key) is not { Health:Condition.Unable or Condition.Dead } hurt ||
                        !hurt.Team.Stats.Human || !picture.Contacts.Contains(hurt) || !fallen.Add(hurt.Key)) continue;
                    tallies.TryGetValue(e.Actor.Unit,out var tally);
                    tallies[e.Actor.Unit]=(tally.count+1,game.Ticks,hurt.Position);
                }
                foreach (var (unit,tally) in tallies)
                    if (game.Ticks-tally.last>=Lull) settled.Add(unit);
                foreach (var unit in settled)
                {
                    tallies.Remove(unit,out var tally);
                    if (tally.count<Several) continue;
                    var desk=game.Desk(side);
                    desk.Witness(game.Ticks,DeskUpdate.EnemyDown,$"{desk.Units[unit].Call} / {tally.count} down",tally.at,unit);
                }
                settled.Clear();
            }

            Person Known(int key) => key>=0 && game.PersonIndex(key) is >=0 and var i ? game.people[i] : null;

            // Rounds that struck our own vehicles, whatever came of it. The crew can leave its vehicle much later.
            void Hulls()
            {
                bool struck=false;
                foreach (var p in game.vehicles) struck|=p.DamageTick==game.Ticks && p.Team.Side==side;
                if (!struck) return;
                foreach (var shot in picture.Shots)
                    if (shot.LandingTick==game.Ticks && shot.Hit && shot.Strike==Strike.Armor && shot.StruckVehicle>=0 && shot.StruckSide==side)
                        Explain(game.Teams(side)[shot.StruckVehicle].Leader,shot.Side,Known(shot.Seen ? shot.Shooter : -1),BattleCause.Gunfire,shot.Weapon);
            }

            // Heavy rounds that left for one of our armoured hulls this tick, if its own crew can see who fired. A shot from
            // out of sight stays unannounced until it lands.
            void Duels()
            {
                foreach (var round in game.travelling)
                {
                    if (round.shot.Tick!=game.Ticks || round.rake || round.shot.Weapon is not (Weapon.Launcher or Weapon.Cannon or Weapon.Autocannon) ||
                        round.target is not { Mobile:true, CrewLost:false } hull || hull.Team.Side!=side || !hull.Team.Armored ||
                        round.shooter is not { } gunner || !game.Hostile(gunner.Team.Side,side)) continue;
                    bool missile=round.shot.Weapon==Weapon.Launcher;
                    if (!missile && !gunner.Team.Armored || !new Look(hull,game.Ticks,true).Sees(game.Map,gunner,retainWitness:false)) continue;
                    game.Desk(side).Duel(hull.Team,game.Ticks,new Sighting(gunner,game.Ticks,hull.Team.Call),
                        gunner.Position-hull.Position,missile,round.shot.LandingTick);
                }
            }

            void Lost(in BattleEvent e)
            {
                var victim=Known(e.Victim.Key);
                if (victim==null || e.Cause is BattleCause.Unknown or BattleCause.Treatment or BattleCause.Evacuation) return;
                if (victim.Bleeding<victim.AidDeadline)
                {
                    Explain(victim,e.Actor.Side,Known(e.Actor.Key),e.Cause,e.Weapon);
                    return;
                }
                // Nobody fired now. The round that wounded him came long before he died of it.
                string weapon=LossReport.Source(null,e.Cause,e.Weapon);
                if (e.Actor.Side!=0 && !game.Hostile(e.Actor.Side,side)) weapon="Own "+weapon;
                game.Desk(side).Explain(victim.Team.Id,new LossReport(game.Ticks,victim.Position,null,"Bled out",
                    "wounded by "+weapon.ToLowerInvariant(),Ground(victim)));
            }

            void Explain(Person victim,int by,Person shooter,BattleCause cause,Weapon? weapon)
            {
                var at=victim.Position;
                Vector2? from=null;
                LauncherSpec launcher=null;
                if (shooter!=null)
                {
                    // Where the flash was. He may have ducked since.
                    int handle=Shot.Handle(shooter,side);
                    foreach (var shot in picture.Shots)
                        if (shot.Seen && shot.Side==by && shot.Shooter==handle && shot.LandingTick==game.Ticks) (from,launcher)=(shot.Muzzle.Ground(),shot.Launcher);
                    if (from==null && game.ActorVisible(shooter,side,record:false)) from=shooter.Position;
                }
                string name=LossReport.Source(from==null ? null : shooter,cause,weapon,launcher);
                if (by!=0 && !game.Hostile(by,side)) name="Own "+name;
                bool fired=cause is BattleCause.Gunfire or BattleCause.Grenade or BattleCause.Mortar or BattleCause.Artillery;
                string face=from is not { } flash ? fired ? "shooter not seen" : null :
                    victim.Team.Vehicle!=null ? LossReport.FaceOf(victim.Facing,flash-at) : "from the "+Group.Compass[Group.Octant(flash-at)];
                game.Desk(side).Explain(victim.Team.Id,new LossReport(game.Ticks,at,from,name,face,Ground(victim)));
            }

            string Ground(Person p)
            {
                if (p.Inside) return "inside a house";
                if (p.InTrench) return "in a trench";
                if (p.Sheltered) return "behind cover";
                foreach (var town in game.towns) if (town.BlockAt(p.Position)>=0) return "in the street";
                return "open ground";
            }

            // An enemy hull each time it gets worse, once, and only when one of us has it in sight.
            void Vehicles(int first)
            {
                foreach (var wreck in picture.Wrecks)
                {
                    if (!game.Hostile(wreck.Side,side)) continue;
                    if (wreck.Motion.Health==Condition.Unable) Tell(wreck.Key,DeskUpdate.EnemyAbandoned,"abandoned / Can be taken",wreck.Motion.Position,first);
                    else if (wreck.Witnessed && wreck.Motion.DamageTick==game.Ticks)
                        Tell(wreck.Key,DeskUpdate.EnemyDestroyed,"destroyed",wreck.Motion.Position,first);
                }
                foreach (var p in picture.Contacts)
                    if (p.Team.Vehicle!=null && p.Mobile && p.Crew.Disabled)
                        Tell(p.Key,DeskUpdate.EnemyDisabled,p.Crew.TrackBroken ? "immobilized / Track broken" : "immobilized",p.Position,first);
            }

            void Tell(int key,DeskUpdate kind,string what,Vector2 at,int first)
            {
                if (told.TryGetValue(key,out var before) && Outcome(before)>=Outcome(kind)) return;
                told[key]=kind;
                int by=-1;
                foreach (var shot in picture.Shots)
                    if (shot.Side==side && shot.LandingTick==game.Ticks && shot.StruckVehicle==key && shot.StruckSide!=side) by=shot.Shooter;
                LossReport? how=null;
                for (int i=first;i<game.battleEvents.Count;i++)
                    if (game.battleEvents[i] is var e && e.Victim.Key==key && e.Actor.Side==side && e.Actor.Unit>=0)
                    {
                        by=e.Actor.Unit;
                        // Our own crew knows where it fired from, and whoever saw it die saw which way it stood.
                        if (kind==DeskUpdate.EnemyDestroyed && e.Face!=null)
                        {
                            // His call sign already names a vehicle, so the line names its gun.
                            string weapon=e.Actor.Role is { } role && !Profile.Roster[(int)role].Human ? LossReport.Source(null,e.Cause,e.Weapon) : e.LossWeapon;
                            how=new LossReport(game.Ticks,at,e.From,weapon,e.Face,null);
                        }
                    }
                var desk=game.Desk(side);
                var hull=Known(key);
                string model=new BattleActor(hull).Model;
                bool big=kind!=DeskUpdate.EnemyDisabled && (hull.Team.Armored || hull.Team.Stats.Helicopter);
                string line=by<0 ? $"{model} {what}" : $"{desk.Units[by].Call} / {model} {what}";
                desk.Witness(game.Ticks,kind,how is { } fatal ? $"{line} / {fatal.Text}" : line,at,by,how,big ? model : null);
            }

            static int Outcome(DeskUpdate kind) => kind switch { DeskUpdate.EnemyDisabled => 1, DeskUpdate.EnemyAbandoned => 2, _ => 3 };

            // The crew of a gun hears how its salvo fell from whoever could see the ground there. If nobody could, nobody says a word.
            void Shells(int first)
            {
                foreach (var (mission,at) in landing)
                {
                    var salvo=salvos[mission];
                    salvo.Last=game.Ticks;
                    if (game.Observed(side,at)) { salvo.Sum+=at; ++salvo.Seen; }
                    for (int i=first;i<game.battleEvents.Count;i++)
                        if (game.battleEvents[i] is var e && e.Cause is BattleCause.Mortar or BattleCause.Artillery && e.Actor.Side==side &&
                            e.Actor.Unit==salvo.Crew.Id && game.Hostile(e.Victim.Side,side) && Known(e.Victim.Key) is { Health:Condition.Unable or Condition.Dead } hurt &&
                            picture.Contacts.Contains(hurt)) salvo.Down.Add(hurt.Key);
                }
                landing.Clear();
                foreach (var (index,crew,mission,_) in game.inbound)
                {
                    var round=game.shells[index];
                    if (crew==null || crew.Side!=side || round.Smoke || round.Adjusting || mission?.Effect!=true) continue;
                    if (!salvos.TryGetValue(mission,out var salvo)) salvos.Add(mission,salvo=new Salvo { Crew=crew, From=crew.Leader.Position });
                    salvo.Last=game.Ticks;
                    if (round.Explosion==game.Ticks+1) landing.Add((mission,round.Landing.Ground()));
                }
                foreach (var (mission,salvo) in salvos)
                    if (game.Ticks-salvo.Last>=Settling && (salvo.Crew.Mission!=mission || mission.Rounds==0)) finished.Add(mission);
                foreach (var mission in finished)
                {
                    salvos.Remove(mission,out var salvo);
                    if (salvo.Seen==0) continue;
                    var desk=game.Desk(side);
                    desk.Witness(game.Ticks,DeskUpdate.Impact,$"{desk.Units[salvo.Crew.Id].Call} / {Fall(mission.Target,salvo)}",mission.Target,salvo.Crew.Id);
                }
                finished.Clear();
            }

            // Along the line of fire as the crew corrects it, within the same error that lets it fire for effect.
            static string Fall(Vector2 target,Salvo salvo)
            {
                var miss=salvo.Sum/salvo.Seen-target;
                string down=salvo.Down.Count>0 ? $" / {salvo.Down.Count} down" : null;
                if (miss.sqrMagnitude<=MortarAccuracy*MortarAccuracy) return "On target"+(down ?? " / No effect seen");
                var line=(target-salvo.From).normalized;
                float over=Vector2.Dot(miss,line), left=Vector2.Dot(miss,Vector2.Perpendicular(line));
                bool range=Mathf.Abs(over)>=Mathf.Abs(left);
                return $"{(range ? over>0 ? "Over" : "Short" : left>0 ? "Left" : "Right")} {Mathf.RoundToInt((range ? Mathf.Abs(over) : Mathf.Abs(left))/5)*5} m{down}";
            }
        }

        // Check the reporting identity only. Never consult a recipient's live condition or position.
        internal bool HostileReport(int side,in Sighting report,int tick)
        {
            if (report.At>tick || !Desk(side).IsContact(report,tick)) return false;
            int owner=ContactSide(report.Key);
            return owner!=0 && owner!=side;
        }

        internal void StepVeterans()
        {
            // Use the plotted round and the firing side's reports before impact.
            foreach (var (index,crew,_,_) in inbound)
            {
                var round=shells[index];
                if (round.Tick!=Ticks-1 || round.Smoke) continue;
                var at=round.Landing.Ground();
                foreach (var report in Desk(crew.Side).Contacts.Values)
                {
                    if (DistanceSquared(at,report.Position)>MortarAccuracy*MortarAccuracy ||
                        !HostileReport(crew.Side,report,round.Tick)) continue;
                    if (!Endangers(at,crew.Side)) crew.Leader.ShareExperience(Ticks);
                    break;
                }
            }

            // Sample the work just done on the half-second supply pass.
            if (Ticks%10!=1) return;
            foreach (var teams in rosters)
            foreach (var team in teams)
            {
                if (team.Supply is { Stage:SupplyStage.Unloading, Delivered:>0 } && Ticks<team.TransferUntil)
                    team.Leader.FieldExperience(Ticks);
                if (team.Work?.LastWorkTick!=Ticks-1) continue;
                foreach (var p in team.People)
                    if (p.Duty==Duty.Working) p.FieldExperience(Ticks);
            }
        }
    }

    internal enum Milestone : byte
    {
        None, Joined, Replaced, Working, Aided, Carried, ReceivedAid, Evacuated,
        Wounded, Down, Mobile, Returned, Promoted, Lost, Recovered, Home
    }

    internal readonly struct ServiceEntry
    {
        public readonly int At;
        public readonly Milestone What;
        public readonly string Who;

        public ServiceEntry(int at,Milestone what,string who) => (At,What,Who)=(at,what,who);
    }

    // Only the receiving desk knows this history. Three recent events, plus
    // travel between confirmed reports. No live Person, route or clock.
    internal struct ServiceRecord
    {
        internal static int VeteranXP => Profile.Grades[^1].xp;

        public int Key, Through;
        public ServiceEntry Latest, Previous, Earlier;
        public float Metres;
        Vector2 point;
        string name,partner;
        Condition health;
        Duty duty;
        int grade;

        public void Receive(in PersonReport p,int packet,bool home)
        {
            if (name!=null && p.At<Through) return;
            bool same=name!=null && Key==p.Key;
            bool final=p.Recovered && Latest.What!=Milestone.Recovered ||
                p.Condition==Condition.Dead && health!=Condition.Dead;
            if (same && p.At==Through && !home && !final) return;

            int rank=p.GradeIndex;
            if (!same)
            {
                var former=name;
                this=default;
                Key=p.Key;
                name=p.Name;
                grade=rank;
                // A new member's first local sample can predate the section.
                Note(packet,former==null ? Milestone.Joined : Milestone.Replaced,former);
            }
            else if (health is not (Condition.Unable or Condition.Dead) &&
                duty!=Duty.Evacuated && p.Duty!=Duty.Evacuated)
                Metres+=Vector2.Distance(point,p.Position);

            Through=Mathf.Max(p.At,Latest.At);
            if (rank>grade) Note(Through,Milestone.Promoted,Profile.Grades[rank].name);
            if (health!=p.Condition)
            {
                if (p.Condition==Condition.Dead) Note(Through,Milestone.Lost);
                else if (p.Condition==Condition.Unable) Note(Through,Milestone.Down);
                else if (p.Condition==Condition.Injured) Note(Through,health==Condition.Unable ? Milestone.Mobile : Milestone.Wounded);
                else if (health is Condition.Unable or Condition.Injured) Note(Through,Milestone.Returned);
            }
            if (duty!=Duty.Working && p.Duty==Duty.Working) Note(Through,Milestone.Working);
            bool newPartner=partner!=p.CarePartner;
            if (p.CarePartner!=null && (newPartner || duty!=p.Duty))
            {
                if (p.Duty==Duty.Carrying) Note(Through,Milestone.Carried,p.CarePartner);
                else if (p.Duty==Duty.Assisting) Note(Through,Milestone.Aided,p.CarePartner);
                else if (p.Duty==Duty.Evacuated) Note(Through,Milestone.Evacuated,p.CarePartner);
                else if (newPartner) Note(Through,Milestone.ReceivedAid,p.CarePartner);
            }
            if (p.Recovered && Latest.What!=Milestone.Recovered) Note(Through,Milestone.Recovered);
            if (home && p.Condition!=Condition.Dead) Note(packet,Milestone.Home);
            point=p.Position;
            duty=p.Duty;
            partner=p.CarePartner;
            health=p.Condition;
            grade=rank;
        }

        void Note(int at,Milestone what,string who=null)
        {
            Earlier=Previous;
            Previous=Latest;
            Latest=new ServiceEntry(at,what,who);
        }
    }
}
