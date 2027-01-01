using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Section
    {
        [LanLocal("Only the tone of nearby conversation")]
        internal int LastLossAt=-100000;
        internal Force Company;
        internal bool CanSuppress => Party<0 && Stats.AssaultSquad;
        internal bool ChargeSpent;
        internal bool SuppressionOrdered;
        internal bool HoldFire;
        // Holding it of its own accord until the enemy is close: the resident commander's ambush, never a player's order.
        internal bool Lying;
        internal float LyingClosest;
        // While this lasts a squad that holds its fire has somebody where the first shots would bite.
        internal int SightsUntil=-100000;
        internal bool InSights(int tick) => HoldFire && tick<SightsUntil;
        // A helicopter hugs the roofs until told otherwise.
        internal bool StayLow;
        // An ambush opens with the missile: the others hold their first shot for him until this tick.
        internal Person Opener;
        internal int OpenBy;
        internal Sighting? ForcedTarget;
        // A fresh focus may arrive while a previous attack is still on the radio.
        internal bool Pursuing;
        // The order on the radio ends the fire order that stood when it was sent, never one given since.
        internal bool FireEnds;
        // Keep player intent separate from the temporary commander's orders and timers.
        internal sealed class PlayerOrders
        {
            internal Stance? stance;
            internal Tempo tempo;
            internal bool hold, suppress, pursue;
            internal Sighting? target;
            internal AreaFire? area;

            internal PlayerOrders(Section team)
            {
                stance=team.OrderedStance;
                tempo=team.Tempo;
                hold=team.HoldFire;
                suppress=team.SuppressionOrdered;
                pursue=team.Pursuing;
                target=team.ForcedTarget;
                area=team.SuppressArea;
            }
        }
        internal PlayerOrders OnReturn;

        internal bool HasFireOrder => HoldFire || ForcedTarget.HasValue || SuppressionOrdered || SuppressArea.HasValue;

        internal void LieInWait(int tick)
        {
            if (HasFireOrder) return;
            DirectFire(tick,hold:true);
            (Lying,LyingClosest)=(true,float.MaxValue);
        }

        // How near the nearest man on foot is that one of them has in view just now.
        internal float NearestSeen(int tick)
        {
            float nearest=float.MaxValue;
            foreach (var p in People)
                if (p.Mobile && p.Seen is Sighting seen && seen.Stats.Human && tick-seen.At<Person.ContactInterval)
                    nearest=Mathf.Min(nearest,Vector2.Distance(seen.Position,p.Position));
            return nearest;
        }

        // Rounds coming in at one of them, or him pressed down. The mere sight of an enemy, which alarms him too, is not it.
        internal bool TakingFire(int tick)
        {
            foreach (var p in People) if (p.Mobile && (p.UnderPressure || p.ShotFrom(tick).HasValue)) return true;
            return false;
        }

        internal bool Shooting(int tick)
        {
            foreach (var p in People) if (p.Mobile && p.FireUntil>0 && tick<p.FireUntil+Person.ContactInterval) return true;
            return false;
        }

        internal const string NoWeaponForIt="We can't hurt it from here";
        internal bool Hurts(in Sighting mark)
        {
            foreach (var p in People) if (p.Hurts(mark)) return true;
            return false;
        }
        // Sent at a vehicle none of them can hurt, they keep it in sight and fire at whoever gets out.
        internal bool Watching => Stats.Human && ForcedTarget is Sighting { Armored:true, Airborne:false } mark && !Hurts(mark);

        // Fire discipline is independent of route, stance and garrison orders.
        internal void DirectFire(int tick,Sighting? target=null,bool hold=false,bool advance=false)
        {
            FireEnds=false;
            HoldFire=hold;
            Lying=false;
            Opener=null;
            OpenBy=0;
            ForcedTarget=target;
            Pursuing=advance && target.HasValue;
            SuppressionOrdered=false;
            SuppressArea=null;
            foreach (var member in People)
            {
                if (hold || target.HasValue && member.Target?.Key!=target.Value.Key) member.DropContact(tick);
                else member.NextCheck=tick+1;
            }
        }
    }

    public sealed partial class Skirmish
    {
        public const float Step = .05f;
        public readonly Battlefield Map;
        public CommandPost Headquarters => desks[0];
        public IReadOnlyList<Group> Groups => Headquarters.Units;
        public int Ticks { get; internal set; }
        public float Seconds => Ticks * Step;
        public readonly MatchRules Rules;
        public Ending Result { get; internal set; }
        int winningSide;
        public int Winner => winningSide!=0 ? winningSide : Result switch
        {
            Ending.None => 0,
            Ending.Held or Ending.ThornTaken or Ending.BasesTaken or Ending.TownsWon => 1,
            _ => -1
        };
        // Local presentation only. Orders carry their own seat and simulation
        // steps always resolve a side from the acting force or section.
        internal int Viewer=1;
        internal int Relative(int side) => side==0 ? 0 : Rules.Hostile(side,Viewer) ? -1 : 1;
        internal IReadOnlyList<Force> Armies => sides;
        internal int Opposing(int side) => Map.Layout.Opposing(side);
        internal Radio RadioFor(int side) => radios[MatchRules.IndexOf(side)];
        internal Force Own => Of(Viewer);
        internal Force Foe => Of(Opposing(Viewer));
        internal CommandPost OwnDesk => Desk(Viewer);
        internal IReadOnlyList<Group> OwnGroups => OwnDesk.Units;

        bool PlayerSide(int side) => !Rules.IsAI(side);
        bool Hostile(int a,int b) => Rules.Hostile(a,b);
        // The squads of a whole alliance, army by army. For orders, stores and seats ask Teams instead: those stay with one army.
        AllySquads Allies(int side) => new(this,side);
        readonly struct AllySquads
        {
            readonly Skirmish game;
            readonly int side;
            internal AllySquads(Skirmish game,int side) { this.game=game; this.side=side; }
            public Enumerator GetEnumerator() => new(game,side);
            internal struct Enumerator
            {
                readonly Skirmish game;
                readonly int side;
                int seat, at;
                internal Enumerator(Skirmish game,int side) { this.game=game; this.side=side; seat=at=-1; }
                public Section Current => game.rosters[seat][at];
                public bool MoveNext()
                {
                    if (seat>=0 && ++at<game.rosters[seat].Count) return true;
                    while (++seat<game.rosters.Length)
                        if (!game.Hostile(MatchRules.SideAt(seat),side) && game.rosters[seat].Count>0) { at=0; return true; }
                    return false;
                }
            }
        }
        Section Team(Group g) => Teams(g.Side)[g.Id];

        internal CommandPost ResidentDesk => desks[1];
        public IReadOnlyList<Dispatch> ResidentLog => Winner == 0 ? null : ResidentDesk.Log;
        readonly Commander resident;
        bool residentActive;
        List<Section> blue => rosters[0];
        internal readonly List<Person> people = new List<Person>();
        internal readonly Force[] sides;
        // Where two armies reach for the same thing in one step, one has to be first. The match draws their order, and each
        // step takes it from either end by another draw. Whoever is player one never decides it.
        readonly Force[] drawn, turns;
        // An army's lot in this match, from the seed and the place of its yard.
        internal static uint Lot(int seed,Vector2 yard) =>
            PersonalKit.MixKey(PersonalKit.MixKey(unchecked((uint)seed))^(uint)(yard.x*4096+yard.y));
        readonly List<Section>[] rosters;
        readonly CommandPost[] desks;
        internal readonly Radio[] radios;
        readonly Commander[] extraPlanners;

        // The four clear aprons reserved by each district survey.
        internal static Vector2 Home(Vale layout,int side)
        {
            int index=MatchRules.IndexOf(side);
            if (index<0) throw new System.ArgumentOutOfRangeException(nameof(side));
            return layout.homes[index];
        }

        public int OpeningCount { get; }

        public Skirmish(Vale layout) : this(layout,new MatchRules(BattleMode.Conquest)) {}

        // Keep the setup value for a replay even after combat has drawn its first roll.
        internal int MatchSeed { get; private set; }
        // The field and the planner read one forecast.
        void SetWeather()
        {
            Map.SetWeather(MatchSeed,Rules.Sky,Started==BattleStart.Storm);
            StartingGround.SetWeather(MatchSeed,Rules.Sky,Started==BattleStart.Storm);
        }

        // Only the planner's starting survey can cross matches. Each desk gets fresh search state.
        internal Battlefield StartingGround => resident.PlanningMap;

        public Skirmish(Vale layout, MatchRules rules, int seed = 0) : this(layout,rules,seed,null) {}

        // A battle of a war: its armies are what the war brings, and no commander picks another.
        [LanLocal("Read only while the armies are set out")] internal readonly bool Campaign;

        internal Skirmish(Vale layout, MatchRules rules, int seed, Battlefield startingGround,bool regroup=false,
            Action<Skirmish,Force,Town> deploy=null,bool campaign=false)
        {
            Campaign=campaign;
            MatchSeed=seed;
            Rules = rules;
            layout=startingGround?.Layout ?? layout.WithArmies(rules.TeamCount,rules.Pairs);
            residentActive=rules.IsAI(-1);
            Map = new Battlefield(layout,out var survey,startingGround);
            if (layout.houses!=null) scout=new CityScout(layout);
            Map.Routes.PrepareFoot();
            Map.Routes.Game=this;
            Map.SetWeather(seed,rules.Sky);
            survey.SetWeather(seed,rules.Sky);
            Helicopters=new Aviation(this);
            Decks=new TemporaryBridges(this);
            Mines=new Minefields(this);
            Deployed=new Deployments(this);
            Engineering=new FieldEngineering(this);
            Salvage=new SalvageCrews(this);
            Wards=new Medbays(this);
            Canisters=new SmokeFlights(this);
            History=new BattleTraces(this);
            SupplyNetwork=new SupplyRoutes(this);
            CraterWatch=new CraterSurvey(this);
            Phones=new Switchboard(this);
            Interference=new Jamming(this);
            Light=new Illumination(this);
            Towing=new VehicleRecovery(this);
            CellWidth=Map.Width/3+4;
            cells=new Person[CellWidth*(Map.Height/3+4)];
            roadGrid=new RoadGrid(Map.Size);
            Columns=Map.Width/Sector+1;
            Rows=Map.Height/Sector+1;
            sectors=new Person[Columns*Rows];
            occupants=new byte[sectors.Length];
            nearbySides=new byte[sectors.Length];
            towns=new Town[rules.TownCount(layout)];
            for (int i=0;i<towns.Length;++i)
                towns[i]=new Town(Map,i+rules.FirstTown,rules.Contest.EndsAtGate && i==towns.Length-1);
            sides=new Force[rules.TeamCount];
            rosters=new List<Section>[sides.Length];
            desks=new CommandPost[sides.Length];
            radios=new Radio[sides.Length];
            extraPlanners=new Commander[sides.Length];
            pictures=new (int,BattlePicture)[rules.Versus ? sides.Length : 1];
            for (int i=0;i<sides.Length;i++)
            {
                int side=MatchRules.SideAt(i);
                sides[i]=new Force(side,layout,rules) { Battle=this };
                Map.Routes.Reserve(sides[i].Inbound);
                rosters[i]=new List<Section>();
                desks[i]=new CommandPost(layout.Size);
                sides[i].Known=new KnownFire(Map,sides[i],desks[i],sides);
                sides[i].Heavy=new HeavyWeapons(this,sides[i]);
                if (i<pictures.Length)
                {
                    pictures[i]=(side,new BattlePicture());
                    desks[i].Net=new RadioNet();
                }
                // Headless matches also need the plates of every vehicle this army can field.
                foreach (var profile in Profile.Orders)
                    if (!profile.Human && sides[i].Offers(profile))
                        VehicleLibrary.For(profile,sides[i].Faction).LoadPlates();
            }
            Map.Routes.Prepare();
            // Every other seat stands on the same side of the map.
            if (rules.Pairs) for (int i=0;i<desks.Length;i++) desks[i].Ally=desks[(i+2)%4];
            drawn=(Force[])sides.Clone();
            System.Array.Sort(drawn,(a,b)=>Lot(seed,a.Yard).CompareTo(Lot(seed,b.Yard)));
            for (int i=0;i<drawn.Length;i++) drawn[i].Turn=i;
            turns=(Force[])drawn.Clone();
            SupplyNetwork.Warm();
            resident = new Commander(Rival,survey,Map.Structures,seed,
                rules.Contest.EndsAtGate ? new[]{towns[^1]} : towns.Length>0 ? towns : null,ResidentDesk,rules.Deadline) { OpeningTown=rules.PreviousOpening };
            foreach (var f in sides)
            {
                f.Supplies=rules.Supplies;
                f.Personnel=rules.OpeningRecruits;
                var desk=Desk(f.Side);
                foreach (var enemy in sides)
                    if (Hostile(enemy.Side,f.Side)) desk.BaseReport(SiteKey(enemy.Side,0),enemy.Yard,true,0,main:true);
                radios[MatchRules.IndexOf(f.Side)]=new Radio(desk,f.Yard,this);
                if (f!=Rival && rules.IsAI(f.Side)) Handover(f.Side);
            }
            foreach (var f in drawn)
            {
                var home=f.Sites[0];
                Map.AddService(home,f.Faction,main:true);
                // Timed missions start in the field. Every reinforcement still comes from a real base.
                if (regroup && f==Rival && rules.Towns && !rules.Versus) DigIn(f,deploy);
                else if (deploy!=null) deploy(this,f,null);
                else rules.Contest.Deploy(this,f,rules.OpeningSquads(f.Side));
            }
            OpeningCount=Company.Count;
            // Conquest's scripted embarkation needs the default pair of transports and squads.
            if (deploy==null || rules.Mode!=BattleMode.Conquest) rules.Contest.Begin(this);
            foreach (var f in sides) Desk(f.Side).LogAt(0,DeskUpdate.Info,deploy==null ?
                rules.Contest.OpeningReport(rules,f.Side,layout) : rules.ObjectiveFor(f.Side,layout));
        }

        internal Section Add(int side,Role role,string call,Vector2 at,int party=-1) =>
            Add(side,Profile.Roster[(int)role],call,at,party);

        internal Section Add(int side, Profile stats, string call, Vector2 at, int party = -1, Production order=null,
            Vector2 leg=default,Person captured=null,Section carrier=null,Vector2 yardFront=default,Faction? equipment=null,int damage=0,VehicleCrew crew=default,
            int vacant=0,int wounded=0,string name=null)
        {
            var f = Of(side);
            var teams = Teams(side);
            var desk = Desk(side);
            // Muster patrols on the street network. A gap between two houses can be empty but sealed.
            bool patrol=stats.Human && party<0 && order==null && carrier==null;
            if (patrol && Map.Routes.NearestReachable(Map.Apron(side),at,Travel.Foot,out var open) ||
                Map.Routes.Nearest(at,stats.Travel,out open,8)) at=open;
            // A captured vehicle stays the machine it was. Its new crew gets its places in that one, not in their own army's.
            var team = new Section(teams.Count,side,stats,call,at,party,Map,people.Count,order,
                captured?.Team.Equipment ?? equipment ?? f.Faction,Ticks,MatchSeed,yardFront,name);
            team.Company=f;
            team.History=battleEvents;
            team.Radio = f.NetworkTier;
            if (!stats.Attached) { ++f.Count; ++f.Enlisted; }
            teams.Add(team);
            if (team.Role==Role.Drone) Picture(side)?.Drones.Add(team);
            people.AddRange(team.People);
            ReserveObservers(side,teams);
            if (team.Stats.Travel==Travel.Wheel) vehicles.Add(team.Leader);
            // Register a moving arrival on its first roll call. Neither
            // command post should see a freshly arrived unit idle at the edge.
            if (order!=null && !stats.Helicopter)
            {
                team.Destination=team.Position+leg;
                foreach (var person in team.People)
                    person.Accept(Map,person.Position+leg,person.LastOrder);
            }
            if (damage!=0 || crew.Wounds!=0 || crew.Disabled || crew.CabHits!=0)
            {
                team.Leader.Injuries=damage;
                team.Leader.Crew=crew;
                team.LocalReports[0]=new PersonReport(team.Leader,Ticks);
            }
            // Empty places come back as paid replacement vacancies, never as new casualties.
            if ((vacant|wounded)!=0)
                foreach (var p in team.People)
                {
                    if ((vacant & (1<<p.Slot))!=0) { p.Health=Condition.Dead; p.Recovered=true; }
                    else if ((wounded & (1<<p.Slot))!=0) p.ApplyWound(false,-1,1,-1,default);
                    team.LocalReports[p.Slot]=new PersonReport(p,Ticks);
                }
            if (captured!=null) TransferHull(team,captured);
            if (carrier!=null) SeatAboard(team,carrier);
            desk.Register(team,PlayerSide(side) && !stats.Attached ? f.Enlisted : 0);
            var group=desk.Units[team.Id];
            group.Radio=team.Radio;
            desk.Receive(new RollCall(team,Ticks,FieldStation(team)),Ticks,fromRadio:true);
            team.NextReport=Ticks+4+team.Id%13;
            return team;
        }

        static float DistanceSquared(Vector2 a, Vector2 b)
        {
            float x=a.x-b.x,y=a.y-b.y;
            return x*x+y*y;
        }

        // A wired terminal bypasses interference. Elsewhere the normal mast
        // and vehicle ranges apply unless the receiver itself is jammed.
        internal bool? RadioOverride(int side,Vector2 at) =>
            Phones.Wired(side,at) ? true : Interference.Jammed(side,at) ? false : null;

        // Radios work best near a side's own FOBs and the forward bases its trucks reach.
        bool Supported(Section s) =>
            RadioOverride(s.Side,s.Position) ?? (Of(s.Side).InRadioReach(s.Position) || MobileRelay(s));

        // Test the near face, not the opaque core. An unseen source never
        // exposes a carrier, and a witness can arrive after the cloud formed.
        internal bool VisibleSmoke(in SmokeCloud cloud,bool air=false)
        {
            if (air) return AirSeesPoint(cloud.Center(Ticks)+Vector3.up*cloud.Radius(Ticks));
            if (!Hostile(cloud.Side,Viewer)) return true;
            var center=cloud.Center(Ticks);
            var at=center.Ground();
            float radius=cloud.Radius(Ticks);
            foreach (var team in Allies(Viewer))
            {
                if (team.Safe || team.Isolated) continue;
                foreach (var observer in team.People)
                {
                    if (!observer.Mobile) continue;
                    var look=new Look(observer,Ticks,true);
                    var delta=look.Eye-at;
                    if (delta.sqrMagnitude>(look.Radius+radius)*(look.Radius+radius)) continue;
                    var rim=at+Vector2.ClampMagnitude(delta,radius);
                    if (look.Sees(Map,rim,Mathf.Max(.45f,center.y-Map.Elevation(rim)))) return true;
                }
            }
            foreach (var drone in Drones)
                if (OwnGroups[drone.Id].Scouting && DroneSeesPoint(drone.DronePoint,at,center.y+radius)) return true;
            return false;
        }

        // One byte per sector. Overlap already checked cells to keep the last read inside the row.
        int SkipEmptySectors(int row,int width,ulong mask)
        {
            if (width<sizeof(ulong)) return row;
            int end=row+width;
            for (int cell=row;cell<end;cell+=sizeof(ulong))
            {
                int word=Math.Min(cell,end-sizeof(ulong));
                if ((BinaryPrimitives.ReadUInt64LittleEndian(occupants.AsSpan(word))&mask)!=0) return cell;
            }
            return end;
        }

        // A launcher may use a radio report only while another unit still sees the vehicle.
        // Never use a player's presentation picture to resolve simulation hits.
        internal bool MissileObserver(Person carrier,Person target)
        {
            int side=carrier.Team.Side;
            var desk=Desk(side);
            // A fresh call starts the track. Radio gaps alone do not break continuous observation.
            if (carrier.Target!=target && (!desk.Contacts.TryGetValue(target.Key,out var report) || !desk.IsContact(report,Ticks))) return false;
            foreach (var team in Allies(side))
            {
                if (team==carrier.Team || team.Safe || team.Isolated || team.Role==Role.AFT10) continue;
                if (team.Role==Role.Drone && DroneSees(team,target)) return true;
                if (!team.Stats.Human && !team.Stats.DirectArmor) continue;
                foreach (var p in team.People)
                    if (p.Mobile && (!p.Crew.Disabled || p.ArmedAtRest) && new Look(p,Ticks).Sees(Map,target,false)) return true;
            }
            return false;
        }

        // A witnessed load outranks automatic choices, but never a designated shot.
        static float ObservedScore(Person target,float score) =>
            score>=0 && score<float.MaxValue && target.Team.Evacuating ? -1 : score;

        void SelectMissileTarget(Person carrier)
        {
            Person chosen=null;
            float best=float.MaxValue;
            foreach (var hull in vehicles)
            {
                if (!hull.Team.Hostile(carrier.Team) || !hull.Mobile || hull.Team.Isolated || hull.LethalHitPending) continue;
                float score=carrier.TargetScore(hull,DistanceSquared(carrier.Position,hull.Position),Ticks);
                if (score==float.MaxValue || score>=best && hull.Team.Role!=Role.Hauler || !MissileObserver(carrier,hull)) continue;
                score=ObservedScore(hull,score);
                if (score>=best) continue;
                chosen=hull;
                best=score;
            }
            if (chosen!=null && carrier.Target!=chosen) carrier.Hear(Desk(carrier.Team.Side).Contacts[chosen.Key]);
            carrier.Acquire(chosen,Ticks,witnessed:true);
        }

        // Only a live steering link holds the sight and the march. A seeker flies independently.
        internal bool SteeringMissile(Person p)
        {
            if (p.Target==null || p.Team.Vehicle==null && (!p.Launcher || p.Seeker)) return false;
            foreach (var round in travelling)
                if (round.guided && round.shooter==p && round.target==p.Target) return true;
            return false;
        }

        // An ambush is sprung when the first shots would mostly hit, when the squad or a friend it can see is in a fight,
        // or when the enemy it has in view draws away again: it never lies quiet beside a fight.
        void KeepAmbush(Section team)
        {
            float near=team.NearestSeen(Ticks);
            bool spring=near<=Commander.CloseReach || near<Person.RifleRange && near>team.LyingClosest+10 || team.TakingFire(Ticks);
            if (!spring)
                foreach (var mate in Teams(team.Side))
                    if (mate!=team && (mate.Leader.Position-team.Leader.Position).sqrMagnitude<Person.RifleRange*Person.RifleRange &&
                        (mate.TakingFire(Ticks) || mate.Shooting(Ticks)) && Map.ClearView(team.Leader.Position,1.6f,mate.Leader.Position,1.6f)) { spring=true; break; }
            if (spring) team.DirectFire(Ticks);
            else team.LyingClosest=Mathf.Min(team.LyingClosest,near);
        }

        // A squad of yours that holds its fire says when the computer's ambush would open. The order stays yours.
        // Launcher teams choose their own moment.
        void CueAmbush(Section team)
        {
            if (Profile.TankHunter(team.Role) || team.NearestSeen(Ticks)>Commander.CloseReach) return;
            // Once, until nobody has been that near for ten seconds.
            if (Ticks>team.SightsUntil+10*Production.TicksPerSecond)
                Desk(team.Side).LogAt(Ticks,DeskUpdate.Info,$"{team.Call} / Enemy in our sights",true,team.Leader.Position,unit:team.Id);
            team.SightsUntil=Ticks+2*Production.TicksPerSecond;
        }

        // A soldier keeps his own target in sight while calling in gaps on the map.
        void ReportSight(Person observer,Person target,Person report)
        {
            if (target!=null && !target.Ducked) observer.See(target,Ticks);
            if (report==null || report.Ducked || Ticks<observer.NextBroadcast) return;
            var contact=target==report ? observer.DirectReport : new Sighting.Snapshot(new Sighting(report,Ticks,observer.ReportName));
            RadioFor(observer.Team.Side).Share(observer,contact,Supported(observer.Team));
        }

        int LastFix(Person observer,Person enemy) =>
            Desk(observer.Team.Side).Contacts.TryGetValue(enemy.Key,out var seen) && !seen.ByEar ? seen.At : -1;

        internal void Observe(Person observer,bool local=false)
        {
            var s = observer.Team;
            if (!observer.Mobile || s.Isolated || SteeringMissile(observer)) return;
            if (s.Role==Role.AFT10) { SelectMissileTarget(observer); return; }
            if (observer.Building is { Contested:true } && (observer.Inside || observer.Storming) && LookInside(observer)) return;
            // Indoor walkers have no view. Track maintains existing contacts
            // between glances, and Cover schedules a scan on rising.
            if (observer.Inside && (!observer.WatchingPost || observer.Ducked)) return;
            var look = new Look(observer,Ticks);
            if (!local) observer.Empty=Abandoned(look);
            Vector3? firingPoint=null;
            bool available=!local && !observer.Inside && observer.AvailableForAid(Ticks);
            float bestTarget=float.MaxValue, nearestReport=float.MaxValue;
            float bestAid=float.PositiveInfinity;
            Person other = null, casualty = null, target = null, masked = null;
            float nearestMasked=float.MaxValue;
            bool kneel=false;
            Person armor=null;
            float nearestArmor=Person.ArmorRadius*Person.ArmorRadius;
            // Reuse a hit or miss only within this scan. An ineligible target
            // still needs consideration for a report or armor warning.
            Person tested=null, update=null;
            int oldest=local || Ticks<observer.NextBroadcast ? -1 : Ticks;
            float footRange=observer.RangeSquaredTo(null,false);
            float RangeSquaredTo(Person p) => p.Team.Vehicle==null || !observer.Team.Stats.Human ? footRange : observer.RangeSquaredTo(p);
            var current=observer.Target;
            if (current!=null && current.Mobile && !current.Team.Isolated)
            {
                var point=current.Aperture;
                float d=DistanceSquared(look.Eye,point);
                if (local && d<=Look.CloseSquared) return;
                float score=observer.TargetScore(current,d,Ticks,RangeSquaredTo(current));
                if (local) bestTarget=score;
                else if (score<float.MaxValue) tested=current;
                if (tested!=null && look.Spot(Map,current,point,out bool blocked,this))
                {
                    if (oldest>=0 && !current.Ducked)
                    {
                        oldest=LastFix(observer,current);
                        update=current;
                    }
                    if (!blocked && FriendlyBlocks(look,current,ref firingPoint,out _,out kneel)) { blocked=true; masked=current; nearestMasked=score; }
                    if (blocked) { other=current; nearestReport=d; }
                    else
                    {
                        // Keep the window as a fallback, but don't let a target below the sill
                        // beat someone the soldier can actually engage.
                        target=current;
                        bestTarget=current.Ducked && s.Stats.Human ? float.MaxValue : ObservedScore(current,score);
                    }
                    if (s.Stats.Human && d<nearestArmor && Person.AlarmsInfantry(current.Team.Vehicle,current.Airborne) &&
                    s.Threatening(current.Key,current.InAction(Ticks)))
                    {
                        armor=current;
                        nearestArmor=d;
                    }
                }
            }
            // Match the small margin used to retain a recently seen contact.
            float search=local ? Look.Close : look.SearchRadius;
            if (!local && observer.Seen is Sighting recent && Ticks-recent.At<Person.ContactMemory)
                search=Mathf.Max(search,look.Radius*(1+Look.ReleaseMargin));
            bool human=s.Stats.Human, gunned=s.Vehicle?.Gun!=null;
            bool prefersSpecialTargets=observer.MemberRole is Role.Guard or Role.Sniper || observer.Gunner;
            float searchSquared=search*search;
            if (indexed!=Ticks) IndexPeople();
            int relevant=Opponents(s.Side);
            // An aircraft shows from farther off. Look out that far only while one of theirs is up.
            float sky=!local && (aloft&relevant)!=0 ? Mathf.Max(search,look.SkyRadius) : search;
            var area = Nearby(look.Eye,sky);
            if (available) relevant|=NeedsAid;
            ulong mask=0x0101010101010101UL*(uint)relevant;
            int left=area.x, width=area.width, end=left+area.yMax*Columns;
            Debug.Assert(left>=0 && left+width<=Columns && area.y>=0 && area.yMax<=Rows);
            for (int row=left+area.y*Columns;row<end;row+=Columns)
            for (int cell=SkipEmptySectors(row,width,mask);cell<row+width;++cell)
            for (var p=(occupants[cell]&relevant)!=0 ? sectors[cell] : null; p!=null; p=p.NextInSector)
            {
                if (p == observer) continue;
                bool friendly = !p.Team.Hostile(s);
                if (friendly)
                {
                    // Who sees to a man of this squad is settled in HelpOwn, for the squad as a whole.
                    if (!available || p.Health is Condition.Fit or Condition.Exhausted || p.Team==s && p.Health!=Condition.Dead) continue;
                    float cost=observer.AidCost(p,DistanceSquared(p.Position,look.Eye),Ticks);
                    if (!float.IsFinite(cost) || cost>bestAid || (cost==bestAid && p.Key>=casualty.Key)) continue;
                    if (p.Team!=s && p.Team.HasNearer(p,cost,Ticks)) continue;
                    if (!Map.ClearSight(look.Eye,observer.EyeHeight(Map,Ticks),p.Position,p.EyeHeight(Map,Ticks,target:true))) continue;
                    bestAid=cost;
                    casualty=p;
                    continue;
                }
                if (p==tested || !p.Mobile) continue;
                var point=p.Aperture;
                float d=DistanceSquared(look.Eye,point);
                if (d>(p.Airborne ? sky*sky : searchSquared) || !p.OffersTarget(look.Eye) && s.ForcedTarget?.Key!=p.Key) continue;
                bool nearerArmor=human && d<nearestArmor && Person.AlarmsInfantry(p.Team.Vehicle,p.Airborne) &&
                    s.Threatening(p.Key,p.InAction(Ticks));
                bool nearerReport=!local && target==null && d<nearestReport;
                // Look first. A truck's passengers are only known on sight.
                bool truck=p.Team.Role==Role.Hauler && Rules.Contest.Pickup;
                int fix=!p.Ducked && (oldest>=0 || update!=null && nearerArmor) ? LastFix(observer,p) : oldest;
                bool gap=fix<oldest || fix==oldest && update!=null && nearerArmor && !p.Ducked;
                bool report=nearerReport || nearerArmor || truck || gap;
                float rangeSquared=RangeSquaredTo(p);
                bool competitive=d<=rangeSquared &&
                    (truck || d<bestTarget || prefersSpecialTargets || p==current || p.Airborne || s.ForcedTarget?.Key==p.Key || p.Threatens(observer,Ticks));
                if (!competitive)
                {
                    Debug.Assert(d>rangeSquared || observer.TargetScore(p,d,Ticks,rangeSquared)>=bestTarget);
                    if (!report) continue;
                }
                float score=report ? float.MaxValue : observer.TargetScore(p,d,Ticks,rangeSquared);
                if (!report && score>=bestTarget) continue;
                if (!look.Spot(Map,p,point,out bool blocked,this) ||
                    (gunned || p.Sneaking(Ticks)) && !observer.Finds(p,observer.TurretFacing,Ticks,current==null ? Person.ScanInterval : Person.ContactInterval)) continue;
                if (gap) (oldest,update)=(fix,p);
                if (report && !blocked && competitive) score=observer.TargetScore(p,d,Ticks,rangeSquared);
                if (truck) score=ObservedScore(p,score);
                bool over=false;
                if (!blocked && score<bestTarget && FriendlyBlocks(look,p,ref firingPoint,out _,out over))
                {
                    blocked=true;
                    if (score<nearestMasked) { masked=p; nearestMasked=score; }
                }
                if (nearerArmor)
                {
                    armor=p;
                    nearestArmor=d;
                }
                if (!blocked && score<bestTarget)
                {
                    target=p;
                    bestTarget=score;
                    kneel=over;
                }
                else if (nearerReport || local && blocked && d<nearestReport)
                {
                    nearestReport=d;
                    other=p;
                }
            }
            if (armor!=null) observer.NoteArmor(armor.Position,Ticks,armor.Airborne);
            if (local && target==null)
            {
                // Remember a blocked close approach without replacing a
                // current target or transmitting an extra radio report.
                if (other!=null && observer.Target==null) observer.See(other,Ticks);
                return;
            }
            // Whoever the sweep turned up outside the sector is already found. Only the gun has to come round.
            observer.Acquire(target,Ticks,witnessed:target!=null && gunned && !observer.Watches(target.Aperture-observer.Aperture,observer.TurretFacing));
            if (kneel) observer.KneelToFire(Ticks);
            if (casualty!=null) observer.SetOutFor(Map,casualty,Ticks);
            LookPast(observer,target!=null,masked);
            ReportSight(observer,target ?? other,update ?? target ?? other);
        }

        // Whoever is in a house that is being fought for, or at its open door, looks for the others in there first. A man at
        // his window turns to them once he sees one. Those already fighting have no eyes for the street.
        bool LookInside(Person observer)
        {
            var house=observer.Building;
            var look=new Look(observer,Ticks);
            Vector3? firingPoint=null;
            Person target=null, update=null;
            int oldest=Ticks<observer.NextBroadcast ? -1 : Ticks;
            bool kneel=false;
            float nearest=float.MaxValue;
            for (int i=0;i<house.Places;i++)
            {
                if (house.Occupant(i) is not { Mobile:true } other || !observer.Team.Hostile(other.Team) ||
                    !(other.Inside || observer.Inside && other.Storming) ||
                    house.Secluded(observer,other) || !house.InSight(Map,observer,other)) continue;
                observer.TurnIn();
                other.TurnIn();
                if (oldest>=0 && !other.Ducked)
                {
                    int fix=LastFix(observer,other);
                    if (fix<oldest) (oldest,update)=(fix,other);
                }
                float score=observer.TargetScore(other,DistanceSquared(observer.Position,other.Position),Ticks);
                if (score>=nearest || FriendlyBlocks(look,other,ref firingPoint,out _,out bool over)) continue;
                nearest=score;
                target=other;
                kneel=over;
            }
            if (target==null && !observer.Fighting)
            {
                ReportSight(observer,null,update);
                return false;
            }
            observer.Acquire(target,Ticks);
            if (kneel) observer.KneelToFire(Ticks);
            ReportSight(observer,target,update ?? target);
            return true;
        }

        // The nearest marker beside him that nobody has confirmed for seconds, if he has its place in view and sees nobody around it.
        (int key,int at)? Abandoned(in Look look)
        {
            var at=look.Observer.Position;
            var desk=Desk(look.Observer.Team.Side);
            float best=Look.CloseSquared;
            (int key,int at)? empty=null;
            foreach (var report in desk.Contacts.Values)
            {
                float gap=DistanceSquared(report.Position,at);
                if (gap>best || gap==best && report.Key>empty?.key || desk.IsContact(report,Ticks) ||
                    !look.Covers(Map,report) || SeesAnyone(look,report.Position)) continue;
                best=gap;
                empty=(report.Key,report.At);
            }
            return empty;
        }

        bool SeesAnyone(in Look look,Vector2 around)
        {
            int opponents=Opponents(look.Observer.Team.Side);
            foreach (var p in PeopleNear(around,Look.Close,opponents))
                if (p.Mobile && (opponents&SideBit(p.Team.Side))!=0 && DistanceSquared(p.Position,around)<=Look.CloseSquared &&
                    look.Sees(Map,p,retainWitness:false)) return true;
            return false;
        }

        // One local warning, delivered with the original call. A neighbouring
        // lookout turns to check it, never acquiring a target from hearsay.
        internal void CallAcross(Person caller,Sighting.Snapshot contact)
        {
            float reach=Siltline.Radio.VoiceReach;
            foreach (var p in PeopleNear(caller.Position,reach,Friends(caller.Team.Side)))
            {
                var team=p.Team;
                if (team==caller.Team || team.Hostile(caller.Team) || team.ArrivalOrder==p.LastOrder ||
                    !Siltline.Radio.HearsCall(p,caller.Position,Ticks) ||
                    (p.InTrench ? p.Vigil!=Vigil.Watching : p!=team.Leader) || !p.QuietGuard(Ticks)) continue;
                if (Map.ClearSight(caller.Position,caller.EyeHeight(Map,Ticks),p.Position,p.EyeHeight(Map,Ticks,target:true)))
                    p.Hear(contact);
            }
        }

        // Finish applying all hits before deciding who is still able to respond.
        readonly List<Person> freshCasualties=new(8);
        internal void StepDanger()
        {
            if (freshCasualties.Count==0) return;
            foreach (var casualty in freshCasualties)
            {
                casualty.Team.NextReport=Mathf.Min(casualty.Team.NextReport,Ticks+1);
                NearbyWarning(casualty);
            }
            freshCasualties.Clear();
        }

        internal void NearbyWarning(Person casualty,bool loss=false)
        {
            float reach=Siltline.Radio.VoiceReach;
            var at=casualty.Position;
            foreach (var p in PeopleNear(at,reach,Friends(casualty.Team.Side)))
            {
                if (p==casualty || p.Team.Hostile(casualty.Team) || !p.Mobile || !p.Team.Stats.Human ||
                    p.Team.Isolated || p.Inside || DistanceSquared(p.Position,at)>=reach*reach ||
                    !new Look(p,Ticks).Sees(Map,casualty,retainWitness:false)) continue;
                if (loss) p.Team.LastLossAt=Ticks;
                else p.WitnessCasualty(Map,at,Ticks);
            }
        }

        void FinishArrival(Section s)
        {
            // Fire missions use their own radio path and can supersede a rally.
            if (s.ExitPost?.Lost==true || Desk(s.Side).Units[s.Id].Issued!=0)
            {
                s.ExitRally=null;
                s.ExitPost=null;
                return;
            }
            if (!s.Leader.Mobile || s.MembersInTransit) return;
            if (s.ExitPost!=null) HoldPosition(s,s.ExitPost.Host,staffing:Desk(s.Side).Units[s.Id].Staffing);
            else
            {
                var rally=s.ExitRally.Value;
                s.ExitRally=null;
                MoveOrder(Desk(s.Side).Units[s.Id],rally,false,default,null);
            }
        }

        void NearbyTrench(Section s,Group g)
        {
            var place=s.Destination;
            float best=float.PositiveInfinity;
            Vector2 line=default;
            foreach (var cut in Map.Cuts)
            {
                if (cut.side!=s.Side) continue;
                var point=Battlefield.NearestOnLine(place,cut.a,cut.b);
                float gap=DistanceSquared(place,point);
                if (gap>=best || !NearPlace(place,point) || !Map.Routes.OpenSegment(s.Position,point,Travel.Foot)) continue;
                best=gap;
                line=point;
            }
            if (line==default) return;
            trenchGuard.Clear();
            trenchGuard.Add(g);
            FindPosts(trenchGuard,line,guardPosts);
            foreach (var p in s.People)
            {
                if (!p.Mobile || p.Sheltered || p.OnLocalStep) continue;
                for (int i=0;i<guardPosts.Count;i++)
                    if (p.TakeLocalStep(Map,guardPosts[i],Ticks,OwnStep.Trench))
                    {
                        guardPosts.RemoveAt(i);
                        break;
                    }
            }
        }

        // The sight must clear the crest while the centre of the hull stays hidden.
        bool HullView(Person p,Sighting contact,int skip)
        {
            var place=p.Place;
            int reach=Mathf.CeilToInt(LocalReach);
            // Sweep the whole square within one report lifetime, nearest ring first.
            int ticks=Sighting.ReportLife-p.Team.ReportInterval;
            int slice=(4*reach*(reach+1)+ticks-1)/ticks;
            int first=1;
            while (4*first*(first+1)<=skip) ++first;
            int index=4*first*(first-1);
            for (int r=first;r<=reach;r++)
            for (int y=-r;y<=r;y++)
            for (int x=-r;x<=r;x+=Mathf.Abs(y)==r ? 1 : 2*r)
            {
                if (index++<skip) continue;
                var at=place+new Vector2(x,y);
                if (!NearPlace(place,at) || !Map.Routes.Free(at,Travel.Wheel) ||
                    !Map.Routes.OpenSegment(p.Position,at,Travel.Wheel)) continue;
                if (slice--==0)
                {
                    p.Team.WatchNext=index-1;
                    return false;
                }
                if (!p.CanSeeFrom(Map,at,contact,Ticks) || Map.ClearSight(at,p.Team.Vehicle.Plates.Hull.center.y,
                        contact.Position,contact.Stats.Eye+contact.FlightHeight,smoke:false)) continue;
                if (p.TakeLocalStep(Map,at,Ticks,OwnStep.Look)) return true;
            }
            return false;
        }

        static bool Answers(Section s,in Sighting report)
        {
            foreach (var p in s.People)
                if (p.Mobile && (p.Ammo>0 || p.HasTube) && p.DirectWeapon(report.Vehicle,airborne:report.Airborne)) return true;
            return false;
        }

        // For a look or a shot at them he goes no more than half way from where he was sent. A worn squad stays there: it
        // waits for its wounded and for recruits.
        internal static float WatchReach(Section s,Vector2 from,in Sighting contact) =>
            s.Worn ? LocalReach : Mathf.Max(LocalReach,Vector2.Distance(from,contact.Position)*.5f);

        // To the nearest cover with a view of the place, or else open ground if they can't hurt him much there.
        bool StepToSee(Person p,Sighting contact,int skip)
        {
            bool foot=p.Team.Stats.Human;
            float reach=WatchReach(p.Team,p.Place,contact);
            if (foot ? Map.Refuge(p,Ticks,out var detour,view:contact) is var cover && cover!=p.Position &&
                p.TakeLocalStep(Map,cover,Ticks,OwnStep.Look,detour:detour,reach:reach) : HullView(p,contact,skip)) return true;
            if (p.Team.WatchNext!=0) return false;
            return (foot ? !contact.Armored : !Person.DirectWeapon(contact.Stats,p.Team.Vehicle)) &&
                StepPlace(p,contact.Position,reach,spot => p.CanSeeFrom(Map,spot,contact,Ticks)) is Vector2 open &&
                (!foot || !p.InReachOf(contact,open)) && p.TakeLocalStep(Map,open,Ticks,OwnStep.Look,reach:reach);
        }

        // The desk gives a bearing. Only a personal sighting can start a shot.
        void LocalWatch(Section s)
        {
            int next=s.WatchNext;
            s.WatchNext=0;
            var desk=Desk(s.Side);
            var g=desk.Units[s.Id];
            if (!g.Ready || g.Pending || g.Busy || g.EnRoute && !System.Array.Exists(s.People,static p => p.Aside==OwnStep.Look) ||
                g.Reserved || g.Posted || g.OnMission || s.Party>=0 ||
                s.Holding || s.PausedFor!=OrderPause.None || s.InboundOrder || s.AwaitingOrder(g) ||
                s.PendingAssignment.HasValue || s.Overwatch || s.ForcedTarget.HasValue || s.SuppressArea.HasValue || s.Mission!=null ||
                s.Garrison!=null || s.Work!=null || Profile.Indirect(s.Role) ||
                s.Stats.Medical || s.Stats.Helicopter || s.Stats.Attached || s.Stats.DirectRange<=0 || !s.Stats.Human && HasRiders(s)) return;
            bool taking=s.Claim!=null;
            var place=s.Leader.Place;
            Sighting? nearest=null;
            float reach=Laws.Square(s.Stats.DirectRange+2*LocalReach), limit=reach;
            bool known=false, fresh=false;
            if (!s.HoldFire && RadioOverride(s.Side,s.Position)!=false)
                foreach (var report in desk.Contacts.Values)
                {
                    float d=DistanceSquared(place,report.Position);
                    if (d>reach || !Answers(s,report)) continue;
                    known=true;
                    // Without news of anybody they look where one was last.
                    bool news=desk.IsContact(report,Ticks);
                    if (!news && (fresh || !report.Located(Ticks)) || news==fresh && (d>limit || d==limit && nearest is Sighting last && report.Key>=last.Key)) continue;
                    nearest=report;
                    limit=d;
                    fresh=news;
                }
            if (nearest is not Sighting contact)
            {
                if (!known)
                {
                    foreach (var p in s.People) p.TurnBack(Map);
                    // Nobody left there to deal with, they go back to where they were sent. Whoever is as good as there stays.
                    if (s.ShotOrder==s.LastOrder && DistanceSquared(s.Position,s.SentTo)>Laws.Square(s.Stats.Human ? OpenInterval : 4*Routes.WreckSize(s).x)) MoveOrder(g,s.SentTo,false,default,null,attack:true);
                }
                if (!taking && s.Stats.Human && Map.Cuts.Count>0 && (Ticks+s.ScanStart)%Sighting.ReportLife<s.ReportInterval) NearbyTrench(s,g);
                return;
            }
            if (s.WatchKey!=contact.Key) next=0;
            s.WatchKey=contact.Key;
            bool answered=false, tried=false, aiming=false;
            foreach (var p in s.People)
            {
                aiming|=p.Target!=null;
                if (p.Target!=null || !p.WeaponAvailable || p.Ammo==0 && !p.HasTube || p.UnderFire(Ticks) || !p.DirectWeapon(contact.Vehicle,airborne:contact.Airborne) ||
                    limit>Laws.Square(p.RangeTo(contact.Vehicle,contact.Airborne)+LocalReach)) continue;
                if (!p.CanSeeFrom(Map,p.Position,contact,Ticks))
                {
                    // Whoever is taking a vehicle keeps at it and looks from where he stands.
                    if (taking || p.InTrench || p.OnLocalStep || !p.CanStepAside(Ticks)) continue;
                    // A ground position cannot see into a reported room (Look.Covers).
                    if (Ticks<s.OutOfReachUntil || contact.Post>=0) { tried=true; continue; }
                    if (s.Stats.Human)
                    {
                        if (p.Slot<next) continue;
                        if (tried)
                        {
                            if (s.WatchNext==0) s.WatchNext=p.Slot;
                            continue;
                        }
                    }
                    tried=true;
                    // Positive cursors sweep the immediate cover, negative ones continue the firing rings.
                    if (next<0 || !StepToSee(p,contact,next)) continue;
                }
                p.Hear(contact);
                answered=true;
            }
            s.CoversUntil=answered && !aiming ? Ticks+s.ReportInterval+1 : 0;
            if (aiming) s.OutOfReachUntil=0;
            else if ((answered || tried) && s.WatchNext==0 && Ticks>=s.OutOfReachUntil)
            {
                bool ready=taking ? answered : fresh && HaveShot(g,s,contact,Mathf.Max(0,-next));
                s.OutOfReachUntil=ready || s.WatchNext!=0 ? 0 : Ticks+Sighting.ReportLife;
            }
        }

        bool WithinWatch(Vector2 sent,Vector2 at,float reach) => DistanceSquared(sent,at)<=reach*reach && KeepsBlock(sent,at);

        // Somebody has a shot at him from where he stands, or they are on their way to one. They all go to the
        // nearest ground they can fire from, in the street they were sent to, or else no more than half way from there to him.
        // A front the player drew they keep, and whoever he pulled back stays back until he says otherwise. Only a tank goes after a tank, and nobody on foot goes into the open for a shot at
        // somebody who can hit him there.
        bool HaveShot(Group g,Section s,in Sighting contact,int firstRing)
        {
            if (PersonIndex(contact.Key) is not (>=0 and var index) || people[index] is not { Mobile:true } enemy) return false;
            if (ShotFromHere(g,s,enemy,contact,false,out var shooter,out float reach,out _)) return true;
            var sent=s.OrderedPlace;
            float far=WatchReach(s,sent,contact);
            if (shooter==null || s.Stats.SharedObserver || g.Damaged ||
                PlayerSide(s.Side) && (s.ArrivalOrder==s.LastOrder && s.ShotOrder!=s.LastOrder || s.Accepted.Purpose==MovePurpose.Withdraw) ||
                s.MembersInTransit || !s.Stats.Human && contact.Shape==Role.Tank && s.Role!=Role.Tank) return false;
            var scan=s.Stats.Human ? null : new Routes.RingSearch { First=firstRing, Reach=far, Within=at=>WithinWatch(sent,at,far) };
            if (FiringPosition(g,shooter,enemy,reach,out _,scan:scan) is not Vector2 spot)
            {
                if (scan!=null) s.WatchNext=-scan.Next;
                return false;
            }
            if (!WithinWatch(sent,spot,far) ||
                // A report that will be stale even by the shortest drive is no reason to leave the post.
                s.Vehicle is { } hull && !contact.Located(Ticks+Mathf.CeilToInt(
                    hull.DriveTime(Map.Routes.Least(s.Position,spot,hull))*Production.TicksPerSecond)) ||
                // Don't inch forward behind a passing friend or each time a report moves.
                !s.Stats.Human && DistanceSquared(s.Position,spot)<Laws.Square(2*Routes.WreckSize(s).x) &&
                    (s.ShotOrder==s.LastOrder || shooter.Driver!=null && Passing(shooter,enemy)) ||
                s.Stats.Human && !Map.RefugeGround(spot,out _,out _,s.Side) && shooter.InReachOf(contact,spot) ||
                MoveOrder(g,spot,false,s.Stats.Human ? default : (contact.Position-spot).normalized,null,attack:true)!=null) return false;
            (s.ShotOrder,s.SentTo)=(g.Issued,sent);
            return true;
        }

        void LookOut(Section s)
        {
            if (s.Isolated || s.Safe || s.Wiped || s.Stats.Unarmed) return;
            // Nobody hears the street from inside a transport.
            if (s.Stats.Human && (s.Riding==null || s.Landings!=null) && (Ticks+s.ScanStart)%Production.TicksPerSecond==0) Listen(s);
            if (s.WatchNext!=0 || (Ticks+s.ScanStart)%s.ReportInterval==0) LocalWatch(s);
            int opponents=Opponents(s.Side);
            foreach (var person in s.People)
            {
                if (person.Health==Condition.Dead || person.Aboard || person.Descent!=null ||
                    person.Crew.Disabled && !person.ArmedAtRest) continue;
                // Interleave short looks without postponing the next full
                // observation or running a second aid search.
                bool due=person.NextCheck<=Ticks;
                if (!due && !(s.Stats.Human && ((Ticks+person.ScanTurn)&1)==0 && person.Mobile &&
                    (indexed!=Ticks || (nearbySides[SectorAt(person.Position)]&opponents)!=0))) continue;
                long sight = Timings.Now;
                Observe(person,!due);
                Timings.Lap(Timings.Part.Sight,sight);
                if (due) person.NextCheck = person.NextTurn(Ticks);
            }
        }

        void StepSection(Section s, Radio radio)
        {
            // A transport can leave with part of the squad still aboard after an interrupted drop.
            if (s.Riding!=null && s.Landings==null &&
                !Array.Exists(s.People,static p=>!p.Aboard && p.Health!=Condition.Dead)) return;
            s.Drone?.Step(this,s,radio);
            if (s.Isolated || s.Safe || s.Wiped) return;
            if (s.PausedFor==OrderPause.Minefield && !Array.Exists(s.People,static p=>p.HasTeamOrder && p.BlockedByMines))
                s.ResumeOrder(OrderPause.Minefield,Ticks);
            if (s.Stats.Unarmed)
            {
                var p=s.Leader;
                if (s.Stats==Profile.Crewman && (Ticks+s.Id)%5==0 && CheckSurrender(s)) return;
                if (p.Health is Condition.Injured or Condition.Unable && !p.UnderFire(Ticks)) BaseCare(s.Company,p);
                if (s.Stats==Profile.Crewman && (Ticks+s.Id)%Person.ContactInterval==0) SeeToCrew(p);
                p.Step(Map,Ticks);
                if (s.NextReport<=Ticks) radio.Report(s,Supported(s));
                return;
            }
            bool human=s.Stats.Human;
            if (human && s.Party<0 && (Ticks+s.Id)%5==0 && Planner(s.Company)!=null && CheckSurrender(s)) return;
            if (s.InboundOrder) FinishArrival(s);
            if (s.Role==Role.Scout && PlayerSide(s.Side) && s.Accepted.Kind==Intent.Move && s.LastOrder==s.MarchOrder &&
                s.Accepted.Purpose is MovePurpose.Direct or MovePurpose.Other && s.ReconBearing==default &&
                s.PausedFor==OrderPause.None && !s.Leader.Short && s.Heading!=default && Orderable(Desk(s.Side).Units[s.Id]))
                WatchSector(Desk(s.Side).Units[s.Id],s.Heading,true);
            if (!human && !s.Leader.Mobile)
            {
                Retire(s,radio);
                return;
            }
            bool wasHeldUp=s.Leader.HeldUp;
            if (human)
            {
                s.ChooseTurns(this);
                s.HelpOwn(Ticks);
                s.PaceEscort(Map.Routes,Ticks);
            }
            bool quiet=human && s.Party<0 && !s.Overwatch && !s.SuppressArea.HasValue && s.Garrison==null;
            if (!human && Ticks%100==0 && s.Leader.CanStepAside(Ticks) && LaneToClear(s) is { } passer) s.Leader.MakeWay(Map,passer);
            foreach (var person in s.People)
            {
                if (person.Health==Condition.Dead || person.Aboard || person.Descent!=null) continue;
                if (person.Crew.Disabled && person.Flight is not { Rotor: >0 })
                {
                    // Finish any winch movement. Observation and firing still run separately.
                    if (person.TravelPending || person.Duty==Duty.Moving) person.Immobilize(Ticks);
                    else if (person.Flight==null && person.Velocity!=default) person.RunOut(Map);
                    continue;
                }
                if (person.Crew.DriverAway && !DoorStationary(s)) continue;
                if (person.Health is Condition.Injured or Condition.Unable && !person.UnderFire(Ticks))
                    BaseCare(s.Company,person);
                var passenger=person.Passenger;
                long t0 = Timings.Now;
                bool aiming=person.Flight==null && person.Walking && StopsForMissile(s) && SteeringMissile(person);
                if (aiming)
                {
                    person.Headway=0;
                    // Neighbour separation can still add a sidestep after the march has stopped.
                    if (person.Team.Stats.Human) person.Steering=default;
                    // Count the interval between braking manoeuvres from release of the sight.
                    if (person.Stations!=null) person.MissileStopUntil=Ticks;
                }
                else if (person.Flight!=null)
                {
                    Helicopters.Fly(person);
                    if (person.Airborne) Helicopters.Blow(person);
                }
                else if (person.Stations!=null) aiming=BrakeForMissile(person);
                if (aiming && !human) s.PauseOrder(OrderPause.Guiding,Ticks);
                else if (s.PausedFor==OrderPause.Guiding) s.ResumeOrder(OrderPause.Guiding,Ticks);
                if (person.Flight==null) person.Step(Map,Ticks);
                long end = Timings.Lap(Timings.Part.Walking,t0);
                if (t0!=0 && end-t0>slowStep.ns)
                    slowStep=(end-t0,$"{(end-t0)*Timings.ToMs:F1} ms at tick {Ticks} for {person.ReportName} ({s.Role}): {person.Trace(Map.Routes)}");
                // A retired section cannot send another roll call. The
                // returning medic reports just this person's recovery.
                if (passenger is { Recovered:true } && passenger.Team.Wiped)
                    radio.ReportRecovery(s,passenger,Supported(s));
#if UNITY_EDITOR
                // Reuse the measured interval. Another clock call per member
                // would itself affect the load check.
                if (t0!=0) WalkingSample.Record(person,end-t0);
#endif
                if (quiet && !person.QuietAt(Ticks)) quiet=false;
            }
            if (human)
            {
                s.ReviewHandover(Ticks,quiet);
                s.BreakStep(Ticks,quiet);
                s.WatchStep(Ticks);
            }
            s.TakeBackShort(Ticks);
            if (s.NextReport<=Ticks || wasHeldUp!=s.Leader.HeldUp) radio.Report(s,Supported(s));
        }

        // The front follows recent reports and friendly units in contact, not
        // the position of unseen opponents or a fixed line across the map.
        internal MarchGround GroundFor(Section s)
        {
            bool InContact(Person p) => p.UnderFire(Ticks) || p.HasNews(Ticks) || p.Target!=null;
            const int support=24, nearby=32;
            bool supported=false;
            var leader=s.Leader;
            var at=leader.Position;
            foreach (var contact in Desk(s.Side).Contacts.Values)
                if (Ticks-contact.At<240 && DistanceSquared(at,contact.Position)<45*45)
                    return MarchGround.Cover;
            // Own reports still count even if the section is strung out.
            // Other teams need only the existing local spatial index.
            foreach (var p in s.People)
            {
                if (!p.Mobile) continue;
                if (InContact(p)) return MarchGround.Cover;
                if (p!=leader && DistanceSquared(at,p.Position)<support*support) supported=true;
            }
            foreach (var p in PeopleNear(at,nearby,Friends(s.Side)))
            {
                var team=p.Team;
                if (team==s || team.Hostile(s) || team.Wiped || !p.Mobile) continue;
                float gap=DistanceSquared(at,p.Position);
                if (gap>=nearby*nearby || DistanceSquared(at,team.Position)>50*50) continue;
                if (InContact(p)) return MarchGround.Cover;
                if (gap<support*support) supported=true;
            }
            return supported ? MarchGround.Road : MarchGround.Direct;
        }

        // Vehicles can retire on the next step. A foot section has to be
        // checked as a whole: an incapacitated person can still be rescued.
        void Retire(Section s,Radio radio)
        {
            s.Wiped=!s.Safe;
            if (!s.Stats.Attached) --Of(s.Side).Count;
            s.Respond(s.Surrendered ? "Surrendered" : s.Safe ? "Home" : s.Stats.Human ? "No survivors" :
                s.Leader.Health==Condition.Unable ? "Abandoned" : "Destroyed");
            radio.Report(s,Supported(s));
        }

        void Reap()
        {
            if (Ticks%Production.TicksPerSecond != 3) return;
            // Whoever sees a hull burn or stand there without its crew stops watching for it, also when the smoke clears later.
            foreach (var hull in vehicles)
                if (!hull.Mobile && !hull.Team.Safe && !hull.Team.Isolated && !hull.Cleared) ReportLoss(hull);
            foreach (var roster in rosters)
                foreach (var s in roster)
                {
                    if (s.Wiped || s.Safe || s.Isolated) continue;
                    if (!Array.Exists(s.People,static p=>p.Health!=Condition.Dead && (p.Team.Stats.Human || p.Mobile))) Retire(s,RadioFor(s.Side));
                }
        }

        internal int LastCommandTick { get; private set; }

#if UNITY_EDITOR
        // Keep normal time, perception and combat while the editor stages
        // both sides: whoever is riding out already stops. Another trial is another match seed for everybody who arrives from here on.
        bool stagedEncounter;
        internal void StageEncounter(int skip)
        {
            stagedEncounter=true;
            MatchSeed+=skip;
            SetWeather();
            if (Ticks==0)
                foreach (var f in sides)
                    foreach (var team in Teams(f.Side)) if (team.Riding is {} ride) Halt(Desk(f.Side).Units[ride.Id]);
        }
#endif
        internal const int CommandInterval=100;

        // A new field report can trigger a second pass after movement,
        // but each army reviews at most once per tick.
        int Command(bool afterMovement,int reviewed=0)
        {
#if UNITY_EDITOR
            if (stagedEncounter) return 0;
#endif
            if (!afterMovement && (Ticks-1)%CommandInterval!=0) return reviewed;
            foreach (var f in turns)
            {
                int i=MatchRules.IndexOf(f.Side);
                if ((reviewed & (1<<i))!=0 || f.Beaten) continue;
                var desk=desks[i];
                if (afterMovement && !desk.ReviewPending) continue;
                reviewed|=1<<i;
                if (Planner(f) is not Commander ai)
                {
                    desk.ReviewPending=false;
                    Part((f,desk),static (g,x) => x.f.Heavy.Read(x.desk,g.Map,g.Ticks));
                    continue;
                }
                if (i==1) LastCommandTick=Ticks;
                Part((ai,f,desk,i,afterMovement),static (g,x) => g.ExecuteOrders(x.ai,x.f,x.desk,g.rosters[x.i],periodic:!x.afterMovement));
            }
            return reviewed;
        }

        // Applied on the same tick by every peer. Leave pending orders and
        // reports intact for the incoming commander.
        internal void Handover(int side)
        {
            if (side==-1) residentActive=true;
            else if (Rules.HasSide(side)) extraPlanners[MatchRules.IndexOf(side)]??=resident.Opponent(Of(side),Desk(side));
            else throw new System.ArgumentOutOfRangeException(nameof(side));
            Planner(Of(side))?.TakeOver(Desk(side),Ticks);
            foreach (var team in Teams(side))
            {
                if (!Rules.IsAI(side) && !team.Wiped && !team.Safe && !team.Isolated) team.OnReturn??=new Section.PlayerOrders(team);
                if (team.Leader.AtGunControls) team.Leader.ReleaseControls(Map);
                team.OrderedStance=null;
                team.Tempo=Tempo.Auto;
                if (team.HasFireOrder) team.DirectFire(Ticks);
            }
        }

        internal void Reclaim(int side)
        {
            if (side==-1 && Rules.Versus) residentActive=false;
            else if (side==1 || Rules.HasSide(side) && !Rules.IsAI(side)) extraPlanners[MatchRules.IndexOf(side)]=null;
            else throw new System.ArgumentOutOfRangeException(nameof(side));
            foreach (var team in Teams(side))
            {
                if (team.OnReturn is not { } saved) continue;
                team.OnReturn=null;
                if (team.Safe || team.Wiped || team.Isolated) continue;
                var target=saved.target;
                if (target is Sighting mark)
                {
                    // Validate the original person without revealing a newer position.
                    int slot=PersonIndex(mark.Key);
                    if (slot<0 || !people[slot].Mobile || people[slot].Team.Isolated ||
                        !Hostile(side,people[slot].Team.Side)) target=null;
                }
                team.OrderedStance=saved.stance;
                team.Tempo=saved.tempo;
                team.DirectFire(Ticks,target,saved.hold,saved.pursue);
                team.SuppressionOrdered=saved.suppress;
                if (saved.area is { } area && area.target?.Open(this,side)!=false)
                    team.SuppressArea=area;
            }
        }

        Commander companyAI => extraPlanners[0];
        internal Commander CompanyAI => companyAI;
        internal void EnableDuel() => extraPlanners[0]=resident.Opponent(Company,Headquarters);

        internal Commander Planner(Force force) => force.Beaten ? null : Assigned(force);

        Commander Assigned(Force force) =>
            force==Rival ? (residentActive ? resident : null) : extraPlanners[MatchRules.IndexOf(force.Side)];

        // A defeated army keeps its name in the report. A stand-in for a human seat has no public name.
        internal (Commander planner,string surname) NamedCommander(Force force)
        {
            if (!Rules.IsAI(force.Side) || Assigned(force) is not Commander ai) return default;
            string name=ai.Name;
            return (ai,name.Substring(name.LastIndexOf(' ')+1));
        }

        // The other side's buildings show once one of a side's people has seen
        // them. Each site is looked for once a second, each on its own tick of
        // the second, so a field full of works doesn't all look in one tick.
        // Each look tries a few of the people near the site, starting further
        // round the roster each time, so a crowd round an unseen site takes its
        // turns over a few seconds.
        const int ScoutLooks = 4;

        void Scout()
        {
            foreach (var f in sides)
                for (int index = 0; index < f.Sites.Count; ++index)
                {
                    if ((Ticks+index*7)%Production.TicksPerSecond != 11) continue;
                    var site=f.Sites[index];
                    if (site.Gone) continue;
                    int key=SiteKey(f.Side,index);
                    foreach (var scout in sides)
                    {
                        if (!Hostile(scout.Side,f.Side))
                        {
                            // Allies know each other's works without looking.
                            if (scout!=f) site.ReportedTo|=SideBit(scout.Side);
                            continue;
                        }
                        if (site.ReportingTo(scout.Side)) continue;
                        var desk=Desk(scout.Side);
                        if (site.SeenBy(scout.Side) && desk.SiteTaken(key)==site.Lost) continue;
                        var teams=Teams(scout.Side);
                        int looks=0, start=Ticks/Production.TicksPerSecond;
                        for (int k=0,slot=0;k<teams.Count && looks<ScoutLooks;)
                        {
                            var team=teams[(start+k)%teams.Count];
                            var p=team.People[slot++];
                            if (slot==team.People.Length) { ++k; slot=0; }
                            if (!p.Mobile || team.Safe || team.Isolated) continue;
                            var look=new Look(p,Ticks,true);
                            if (!Facing(look,site,out var edge)) continue;
                            ++looks;
                            if (!look.Sees(Map,edge,RoofEdge,site.Host)) continue;
                            ReportSite(p.Team,site,key);
                            break;
                        }
                    }
                }
        }

        // A building's own near wall can hide its centre.
        // Trace to the facing roof edge, not through the roof.
        const float RoofEdge=3.3f;
        static bool Facing(in Look look,Site site,out Vector2 edge)
        {
            var delta=look.Eye-site.Position;
            edge=default;
            if (!Look.InReach(delta.sqrMagnitude,look.Radius+site.Plan.Width+site.Plan.Depth)) return false;
            var local=Footprint.ToLocal(look.Eye,site.Position,site.Yaw);
            float scale=Mathf.Max(Mathf.Abs(local.x)/(site.Plan.Width*.5f+.7f),
                                  Mathf.Abs(local.y)/(site.Plan.Depth*.5f+.7f));
            edge=site.Position+delta/Mathf.Max(1,scale);
            return Look.InReach(DistanceSquared(look.Eye,edge),look.Radius);
        }

        // Somebody of this side has the site in view right now. The picture asks, no rule does.
        internal bool Watched(Site site,int side)
        {
            foreach (var team in Allies(side))
                if (!team.Safe && !team.Isolated)
                    foreach (var p in team.People)
                        if (p.Mobile)
                        {
                            var look=new Look(p,Ticks,true);
                            if (Facing(look,site,out var edge) && look.Sees(Map,edge,RoofEdge,site.Host)) return true;
                        }
            return false;
        }

        // Only allocate a radio callback when a report actually goes out.
        void ReportSite(Section team,Site site,int index)
        {
            int mask=1<<MatchRules.IndexOf(team.Side);
            site.PendingReports|=mask;
            int at=Ticks;
            var location=site.Position;
            bool occupied=!site.Lost;
            var payload=new LanHash(RadioEvent.Site);
            payload.Add(index); payload.Add((int)site.Type); payload.Add(location); payload.Add(occupied); payload.Add(at);
            RadioFor(team.Side).Report(team,Supported(team),payload,() =>
            {
                site.PendingReports&=~mask;
                if (site.TakenDown) return;
                site.ReportedTo|=Friends(team.Side);
                foreach (var force in sides)
                {
                    if (Hostile(force.Side,team.Side)) continue;
                    var desk=Desk(force.Side);
                    if (desk.SiteReport(index,site.Type,location,occupied,at,site.MainYard))
                        desk.LogAt(Ticks,DeskUpdate.EnemySite,"Enemy "+site.Plan.Name.ToLowerInvariant()+" seen at "+Map.Size.Grid(location),true,location,at);
                }
            });
        }

        internal IReadOnlyList<Person> People => people;
        internal IReadOnlyList<Section> Sections(int side) => Teams(side);
        internal Commander Resident => resident;

        internal ulong StateHash() => BattleState(true).Full;

        // For the log: who took longest over one step since the last report, and what he was at. Steps this short nobody notices.
        const long Brief=2_000_000;
        [LanLocal("Diagnostics")] (long ns,string what) slowStep=(Brief,null);
        internal string SlowStep()
        {
            var what=slowStep.what;
            slowStep=(Brief,null);
            return what;
        }

#if UNITY_EDITOR
        internal struct StepSample
        {
            int count;
            (long ns,string name,Role role,Duty duty,Vector2 at) slowest;

            internal double Milliseconds => slowest.ns*1e-6;
            internal void Record(Person p,long ns)
            {
                ++count;
                if (ns>slowest.ns) slowest=(ns,p.ReportName,p.Team.Role,p.Duty,p.Position);
            }

            public override string ToString() =>
                $"slowest of {count} steps {Milliseconds:F3} ms ({slowest.name}, {slowest.role}, {slowest.duty} at {slowest.at})";
        }
        internal StepSample WalkingSample;
#endif

        internal Vector2? ForwardObjective(int side) => Rules.Contest.Approach(this,side);

        // A part of the step that fails costs only that part, where somebody is there to name it. In a check nobody is, and the
        // error ends the run. Three things always run. The clock goes first. The other player's orders and the fingerprint both
        // machines compare are not in the step at all. Both play the same step from the same state and leave out the same part,
        // so two players stay in the same battle. If they ever didn't, the fingerprint would say so within a second.
        internal Action<Section,Delegate,Exception> Fault;

        void Part(Action<Skirmish> step)
        {
            try { step(this); }
            catch (Exception error) when (Fault!=null) { Fault(null,step,error); }
        }

        void Part<T>(T who,Action<Skirmish,T> step)
        {
            try { step(this,who); }
            catch (Exception error) when (Fault!=null) { Fault((object)who as Section,step,error); }
        }

        [LanLocal("Works out ahead what follows from the survey")] readonly CityScout scout;
        // Somebody looks into this house, so the ways through it are wanted soon.
        internal void LookInto(Structure house) => scout?.Enter(house.City);

        // Whoever draws the battle calls this after the last tick of a picture. Until the next one the field stands still, and the
        // roads for the orders that arrive with it can be looked for meanwhile.
        internal void LookAhead()
        {
            if (Winner!=0) return;
            Map.Routes.Forget();
            foreach (var f in drawn) RadioFor(f.Side).Foresee(Map.Routes);
            foreach (var hull in vehicles)
            {
                hull.Foresee(Map.Routes);
                ForeseeRepair(hull);
            }
            Map.Routes.LookAhead(Map);
        }

        public void Tick()
        {
            if (Winner != 0) return;
#if UNITY_EDITOR
            WalkingSample=default;
#endif
            ++Ticks;
            Timings.Clock = Ticks;
            long start = Timings.Start(), t = start;
            drawn.CopyTo(turns,0);
            if ((PersonalKit.MixKey(PersonalKit.MixKey(unchecked((uint)MatchSeed))+(uint)Ticks)&1)!=0) System.Array.Reverse(turns);
            Part(static g => g.Map.Routes.NewTick(g.Ticks,g.people.Count));
            Part(static g => g.Map.AdvanceSmoke(g.Ticks));
            Part(static g => g.PrepareMotion());
            if (scout!=null)
                foreach (var f in drawn)
                    if (Teams(f.Side) is { Count:>0 } teams)
                    {
                        var s=teams[Ticks/2%teams.Count];
                        scout.Look(Ticks%2==0 ? s.Position : s.Destination);
                        scout.Enter((Desk(f.Side).Units[s.Id].Assault?.House ?? s.Garrison)?.City);
                    }
            t = Timings.Lap(Timings.Part.Motion,t);
            foreach (var f in turns) Part(f,static (g,f) => g.RadioFor(f.Side).Advance(g.Ticks));
            t = Timings.Lap(Timings.Part.Radios,t);
            // Spend before production. Capture ticks never coincide.
            int reviewed=Command(false);
            t = Timings.Lap(Timings.Part.Commander,t);
            // Everybody looks before anybody moves: a meeting shows both sides the same moment.
            foreach (var f in turns)
            {
                foreach (var s in Teams(f.Side)) Part(s,static (g,s) => g.LookOut(s));
                t = Timings.Lap(f==Company ? Timings.Part.Company : Timings.Part.Resident,t);
            }
            if (Ticks%Production.TicksPerSecond==0) Part(static g => g.SightDust());
            scoutGuns.Clear();
            foreach (var f in turns)
            {
                foreach (var s in Teams(f.Side)) Part(s,static (g,s) => g.StepSection(s,g.RadioFor(s.Side)));
                t = Timings.Lap(f==Company ? Timings.Part.Company : Timings.Part.Resident,t);
            }
            Part(static g => g.ResolveBodies());
            if (Map.Layout.river!=null)
                foreach (var p in people)
                    if (p.Team.Stats.Human) p.CrossBank(Map);
            Part(static g => g.ResolveHulls());
            Part(static g => g.MovePassengers());
            Part(static g => g.Towing.Step());
            Part(static g => g.StepBridge());
            Part(static g => g.Decks.Step());
            Part(static g => g.Phones.Step());
            Part(static g => g.Interference.Step());
            Part(static g => g.Light.Step());
            Part(static g => g.Canisters.Step());
            Part(static g => g.StepAssaults());
            Part(static g => g.Deployed.Step());
            Part(static g => g.Salvage.Step());
            Part(static g => g.StepTrips());
            Part(static g => g.CraterWatch.Step());
            Part(static g => g.StepVeterans());
            t = Timings.Lap(Timings.Part.Bodies,t);
            Part(static g => g.Mines.Step());
            Part(static g => g.CombatStep());
            Part(static g => g.StepDanger());
            Part(static g => g.StepCrew());
            Part(static g => g.StepCapture());
            Part(static g => g.StepWitnesses());
            Part(static g => g.KeepFieldWatch());
            t = Timings.Lap(Timings.Part.Combat,t);
            Part(static g => g.Siege());
            Part(static g => g.Engineering.Step());
            t = Timings.Lap(Timings.Part.Siege,t);
            foreach (var force in turns) Part(force,static (g,f) => g.AdvanceWork(f));
            t = Timings.Lap(Timings.Part.Dispatch,t);
            foreach (var force in turns) Part(force,static (g,f) => g.ClearSites(f));
            t = Timings.Lap(Timings.Part.Sites,t);
            foreach (var force in turns) Part(force,static (g,f) => g.ReceiveDeliveries(f));
            t = Timings.Lap(Timings.Part.Deliveries,t);
            Part(static g => g.Bastions());
            // Update one army per tick, with every report map ready at the scoring boundary.
            if (ground!=null)
            {
                int army=(ControlHistory.SurveyTicks-Ticks%ControlHistory.SurveyTicks)%ControlHistory.SurveyTicks;
                if (army<drawn.Length) Part(drawn[army],static (g,f) => g.SurveyControl(g.ground[MatchRules.IndexOf(f.Side)],f.Side));
            }
            // Captures and timed objectives settle on the same one-second boundary.
            if (Ticks%Production.TicksPerSecond==0) Part(static g => g.Settle());
            Part(static g => g.Crews());
            t = Timings.Lap(Timings.Part.Bastions,t);
            if (Winner==0) Command(true,reviewed);
            t = Timings.Lap(Timings.Part.Commander,t);
            Part(static g => g.Reap());
            Part(static g => g.Wards.Step());
            Part(static g => g.UpdateThrows());
            t = Timings.Lap(Timings.Part.Reap,t);
            Part(static g => g.Scout());
            Part(static g => g.WatchStreets());
            Part(static g => g.History.Step());
            t = Timings.Lap(Timings.Part.Scout,t);
            Timings.Lap(Timings.Part.Tick,start);
            Timings.Close(Timings.Part.Tick,Timings.Part.Routes);
        }

        void Settle()
        {
            Result=Rules.Contest.Settle(this);
            if (Result!=Ending.None) Over();
        }

        // Nothing flies on over a finished battle.
        void Over()
        {
            foreach (var f in sides)
                if (f.Air.Active) EndFlight(f,f.Aircraft.Name+" / Battle over");
        }
    }
}
