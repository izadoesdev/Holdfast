using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal sealed partial class Section
    {
        internal Force Company;
        internal bool CanSuppress => Party<0 && Role is Role.Line or Role.Guard;
        internal bool SuppressionOrdered;
        internal bool HoldFire;
        internal Sighting? ForcedTarget;

        // Fire discipline is independent of route, stance and garrison orders.
        internal void DirectFire(int tick,Sighting? target=null,bool hold=false)
        {
            // A newer fire order wins even while a mortar request is on the radio.
            ResumeOnMission=false;
            HoldFire=hold;
            ForcedTarget=target;
            SuppressionOrdered=false;
            SuppressArea=null;
            foreach (var member in People)
            {
                if (hold || target.HasValue && member.Target?.Key!=target.Value.Key) member.DropContact(tick);
                else member.NextCheck=tick+1;
            }
        }
    }

    // The company starts at FOB Alder and the resident force at FOB Thorn,
    // mirrored across the district centre.
    public sealed partial class Skirmish
    {
        public const float Step = .05f;
        public readonly Battlefield Map;
        public readonly CommandPost Headquarters;
        public IReadOnlyList<Group> Groups => Headquarters.Units;
        public int Ticks { get; private set; }
        public float Seconds => Ticks * Step;
        public readonly MatchRules Rules;
        public Ending Result { get; private set; }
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
        internal int Relative(int side) => side==0 ? 0 : side==Viewer ? 1 : -1;
        internal IReadOnlyList<Force> Armies => sides;
        internal int Opposing(int side) => Rules.HasSide(-side) ? -side : 1;
        internal Radio RadioFor(int side) => radios[MatchRules.IndexOf(side)];
        internal Force Own => Of(Viewer);
        internal Force Foe => Of(Opposing(Viewer));
        internal CommandPost OwnDesk => Desk(Viewer);
        internal IReadOnlyList<Group> OwnGroups => OwnDesk.Units;
        public event System.Action<string> Notice
        {
            add => OwnDesk.Notice+=value;
            remove => OwnDesk.Notice-=value;
        }

        bool PlayerSide(int side) => !Rules.IsAI(side);
        Section Team(Group g) => Teams(g.Side)[g.Id];

        internal readonly CommandPost ResidentDesk;
        public IReadOnlyList<Dispatch> ResidentLog => Winner == 0 ? null : ResidentDesk.Log;
        readonly Commander resident;
        bool residentActive;
        readonly List<Section> blue = new List<Section>(), red = new List<Section>();
        readonly List<Person> people = new List<Person>();
        readonly Force[] sides;
        readonly List<Section>[] rosters;
        readonly CommandPost[] desks;
        readonly Radio[] radios;
        readonly Commander[] extraPlanners;

        // The four clear aprons reserved by each district survey.
        internal static Vector2 Home(Vale layout,int side) => side switch
        {
            1=>layout.home, -1=>layout.Size.Mirror(layout.home),
            2=>new(158,936), -2=>new(1134,80),
            _=>throw new System.ArgumentOutOfRangeException(nameof(side))
        };

        public int OpeningCount { get; }

        public Skirmish(Vale layout) : this(layout,new MatchRules(BattleMode.Conquest)) {}

        // `seed` gives the resident commander's choices their chance; the
        // same seed and orders play the same battle.
        public Skirmish(Vale layout, MatchRules rules, int seed = 0)
        {
            Rules = rules;
            layout=layout.WithArmies(rules.TeamCount);
            Headquarters=new CommandPost(layout.Size) { Net=new RadioNet() };
            ResidentDesk=new CommandPost(layout.Size);
            residentActive=rules.IsAI(-1);
            if (rules.Versus)
            {
                ResidentDesk.Net=new RadioNet();
                thornView=new BattlePicture();
            }
            else AllShots=new(512);
            Map = new Battlefield(layout);
            Map.Routes.PrepareFoot();
            CellWidth=Map.Width/3+4;
            cells=new Person[CellWidth*(Map.Height/3+4)];
            roadGrid=new RoadGrid(Map.Size);
            Columns=Map.Width/Sector+1;
            Rows=Map.Height/Sector+1;
            sectors=new Person[Columns*Rows];
            occupants=new byte[sectors.Length];
            nearbySides=new byte[sectors.Length];
            towns=new Town[rules.TownCount(layout)];
            for (int i=0;i<towns.Length;++i) towns[i]=new Town(Map,i+rules.FirstTown);
            var camp = layout.home;
            var other = Map.Size.Mirror(camp);
            Company = new Force(1,camp,"FOB Alder",-17,layout.OpenCountry,rules.FactionFor(1),Map.Size);
            Rival = new Force(-1,other,"FOB Thorn",163,layout.OpenCountry,rules.FactionFor(-1),Map.Size);
            sides=new Force[rules.TeamCount];
            rosters=new List<Section>[sides.Length];
            desks=new CommandPost[sides.Length];
            radios=new Radio[sides.Length];
            extraPlanners=new Commander[sides.Length];
            sides[0]=Company;
            sides[1]=Rival;
            rosters[0]=blue;
            rosters[1]=red;
            desks[0]=Headquarters;
            desks[1]=ResidentDesk;
            for (int i=2;i<sides.Length;i++)
            {
                int side=MatchRules.SideAt(i);
                sides[i]=new Force(side,Home(layout,side),"FOB "+MatchRules.TeamName(side),side>0 ? -17 : 163,
                    layout.OpenCountry,rules.FactionFor(side),Map.Size);
                rosters[i]=new List<Section>();
                desks[i]=new CommandPost(layout.Size) { Net=new RadioNet() };
            }
            InitExtraPictures();
            WarmNetwork();
            resident = new Commander(Rival,layout.relays,Map.Structures,Map,seed,rules.Towns ? towns : null);
            foreach (var f in sides)
            {
                f.Supplies=rules.Supplies;
                var desk=Desk(f.Side);
                foreach (var enemy in sides)
                    if (enemy!=f) desk.BaseReport(SiteKey(enemy.Side,0),enemy.Yard,true,0);
                radios[MatchRules.IndexOf(f.Side)]=new Radio(desk,f.Yard,this);
                if (f!=Rival && rules.IsAI(f.Side)) Handover(f.Side);
            }
            foreach (var f in sides)
            {
                var home=f.Sites[0];
                Map.AddService(home,f.Faction,main:true);
                void DeployOpening(Role role,Vector2? front=null)
                {
                    if (!FindBay(f,role,out var at,front))
                        throw new System.InvalidOperationException($"No clear starting space for {role} at {home.Name}");
                    Add(f.Side,role,NextCall(f,role),at);
                }
                // Timed missions start in the field. Every reinforcement still comes from a real base.
                if (rules.Mode==BattleMode.Holdout)
                {
                    DeployOpening(Role.Line,Wells.Center+(f==Company ? new Vector2(-33,-66) : new Vector2(87,66)));
                    DeployOpening(Role.Line,f==Company ? null : Wells.Center+new Vector2(-98,45));
                    DeployOpening(Role.Hauler);
                }
                else if (rules.Mode==BattleMode.Breakthrough)
                {
                    // Muster just outside the approach so both sections can clear the gate in the short mission.
                    var muster=towns[1].Center+new Vector2(-72,-32);
                    DeployOpening(Role.Line,f==Company ? muster : EastGate.Center+new Vector2(60,68));
                    DeployOpening(Role.Line,f==Company ? muster : towns[1].Center+new Vector2(95,45));
                    DeployOpening(Role.Hauler,f==Company ? muster : null);
                    if (f==Company) DeployOpening(Role.Line,muster);
                }
                else
                {
                    var approach=ForwardObjective(f.Side);
                    DeployOpening(Role.Line,approach==null ? null :
                        approach.Center+(f.Yard-approach.Center).normalized*105);
                    DeployOpening(Role.Line);
                    DeployOpening(Role.Hauler);
                }
                // Keep the infantry and truck on the same number keys in every mode.
                DeployOpening(Role.Mole);
            }
            OpeningCount=Company.Count;
            if (rules.Towns) InitTownGround();
            foreach (var f in sides)
            {
                var desk=Desk(f.Side);
                if (rules.Towns) desk.LogAt(0,Town.CaptureRule);
                else desk.LogAt(0,rules.ObjectiveFor(f.Side,layout));
            }
        }

        Section Add(int side,Role role,string call,Vector2 at,int party=-1) =>
            Add(side,Profile.Roster[(int)role],call,at,party);

        Section Add(int side, Profile stats, string call, Vector2 at, int party = -1, Production order=null,
            Vector2 leg=default,Person captured=null)
        {
            var f = Of(side);
            var teams = Teams(side);
            var desk = Desk(side);
            if (Map.Routes.Nearest(at,stats.Travel,out var open,8)) at = open;
            var team = new Section(teams.Count,side,stats,call,at,party,Map,people.Count,order,f.Faction,Ticks);
            team.Company=f;
            team.Radio = f.NetworkTier;
            if (stats!=Profile.Runner) { ++f.Count; ++f.Enlisted; }
            teams.Add(team);
            if (team.Role==Role.Drone) Picture(side)?.Drones.Add(team);
            people.AddRange(team.People);
            ReserveObservers(side,teams);
            if (team.Stats.Travel==Travel.Wheel) vehicles.Add(team.Leader);
            // Register a moving arrival on its first roll call. Neither
            // command post should see a freshly arrived unit idle at the edge.
            if (order!=null)
            {
                team.Destination=team.Position+leg;
                foreach (var person in team.People)
                    person.Accept(Map,person.Position+leg,person.LastOrder);
            }
            if (captured!=null) TransferHull(team,captured);
            desk.Register(team,PlayerSide(side) && stats!=Profile.Runner ? f.Enlisted : 0);
            desk.Units[team.Id].Radio = team.Radio;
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
            Wired(side,at) ? true : Jammed(side,at) ? false : null;

        // Radios work best near a side's own FOBs and the forward bases its trucks reach.
        bool Supported(Section s)
        {
            var f = Of(s.Side);
            var at=s.Position;
            if (RadioOverride(s.Side,at) is bool linked) return linked;
            for (int i = 0; i < f.Sites.Count; ++i)
            {
                var site = f.Sites[i];
                if (site.Lost) continue;
                int reach=f.RadioReach(site);
                if (reach > 0 && DistanceSquared(site.Position,at) < reach*reach) return true;
            }
            return MobileRelay(s);
        }

        // Test the near face, not the opaque core. An unseen source never
        // exposes a carrier, and a witness can arrive after the cloud formed.
        internal bool VisibleSmoke(in SmokeCloud cloud,bool air=false)
        {
            if (air) return AirSeesPoint(cloud.Center(Ticks)+Vector3.up*cloud.Radius(Ticks));
            if (cloud.Side==Viewer) return true;
            var center=cloud.Center(Ticks);
            var at=center.Ground();
            float radius=cloud.Radius(Ticks);
            foreach (var team in Teams(Viewer))
            {
                if (team.Safe || team.Isolated) continue;
                foreach (var observer in team.People)
                {
                    if (!observer.Mobile) continue;
                    var look=new Look(observer,Ticks,true);
                    var delta=look.Eye-at;
                    if (delta.sqrMagnitude>(look.Radius+radius)*(look.Radius+radius)) continue;
                    var rim=at+Vector2.ClampMagnitude(delta,radius*.85f);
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

        internal void Observe(Person observer,bool local=false)
        {
            var s = observer.Team;
            if (!observer.Mobile || s.Isolated) return;
            // Indoor walkers have no view. Track maintains existing contacts
            // between glances, and Cover schedules a scan on rising.
            if (observer.Inside && (!observer.WatchingPost || observer.Ducked)) return;
            var look = new Look(observer,Ticks);
            Vector3? firingPoint=null;
            bool available=!local && observer.AvailableForAid(Ticks);
            float bestTarget=float.MaxValue, nearestReport=float.MaxValue;
            float bestAid=float.PositiveInfinity;
            Person other = null, casualty = null, target = null;
            Person armor=null;
            float nearestArmor=Person.ArmorRadius*Person.ArmorRadius;
            // Reuse a hit or miss only within this scan. An ineligible target
            // still needs consideration for a report or armor warning.
            Person tested=null;
            float rangeSquared=observer.RangeSquared;
            if (observer.Target is Person current && current.Mobile && !current.Team.Isolated)
            {
                var point=current.Aperture;
                float d=DistanceSquared(look.Eye,point);
                if (local && d<=Look.CloseSquared) return;
                float score=observer.TargetScore(current,d,Ticks,rangeSquared);
                if (local) bestTarget=score;
                else if (score<float.MaxValue) tested=current;
                if (tested!=null && look.Spot(Map,current,point,out bool blocked,this))
                {
                    if (blocked || FriendlyBlocks(look,current,ref firingPoint)) { other=current; nearestReport=d; }
                    else
                    {
                        // Keep the window as a fallback, but don't let a target below the sill
                        // beat someone the soldier can actually engage.
                        target=current;
                        bestTarget=current.Ducked && s.Stats.Human ? float.MaxValue : score;
                    }
                    if (s.Stats.Human && d<nearestArmor && Profile.Armored(current.Team.Role))
                    {
                        armor=current;
                        nearestArmor=d;
                    }
                }
            }
            // Match the small margin used to retain a recently seen contact.
            float search=local ? Look.Close : observer.Seen is Sighting recent && Ticks-recent.At<Person.ContactMemory ? look.Radius*(1+Look.ReleaseMargin) : look.Radius;
            bool human=s.Stats.Human;
            float searchSquared=search*search;
            var area = Nearby(look.Eye,search);
            int relevant=Opponents(s.Side);
            if (available) relevant|=NeedsAid;
            ulong mask=0x0101010101010101UL*(uint)relevant;
            int left=area.x, width=area.width, end=left+area.yMax*Columns;
            Debug.Assert(left>=0 && left+width<=Columns && area.y>=0 && area.yMax<=Rows);
            for (int row=left+area.y*Columns;row<end;row+=Columns)
            for (int cell=SkipEmptySectors(row,width,mask);cell<row+width;++cell)
            for (var p=(occupants[cell]&relevant)!=0 ? sectors[cell] : null; p!=null; p=p.NextInSector)
            {
                if (p == observer) continue;
                bool friendly = p.Team.Side == s.Side;
                if (friendly)
                {
                    if (!available || p.Health is Condition.Fit or Condition.Exhausted) continue;
                    float cost=observer.AidCost(p,DistanceSquared(p.Position,look.Eye),Ticks);
                    if (!float.IsFinite(cost) || cost>bestAid || (cost==bestAid && p.Key>=casualty.Key)) continue;
                    bool fallen=p.Health==Condition.Dead;
                    if (!Map.ClearSight(look.Eye,fallen ? 1.5f : s.Stats.Eye,p.Position,fallen ? .5f : p.Team.Stats.Eye)) continue;
                    bestAid=cost;
                    casualty=p;
                    continue;
                }
                if (p==tested || !p.Mobile) continue;
                var point=p.Aperture;
                float d=DistanceSquared(look.Eye,point);
                if (d>searchSquared) continue;
                bool nearerArmor=human && d<nearestArmor && Profile.Armored(p.Team.Role);
                bool nearerReport=!local && target==null && d<nearestReport;
                // Reports need sight regardless of rank. Only score those that clear the sill.
                bool report=nearerReport || nearerArmor;
                float score=report || d>rangeSquared ? float.MaxValue : observer.TargetScore(p,d,Ticks,rangeSquared);
                if (!report && score>=bestTarget) continue;
                if (!look.Spot(Map,p,point,out bool blocked,this)) continue;
                if (report && !blocked && d<=rangeSquared) score=observer.TargetScore(p,d,Ticks,rangeSquared);
                if (!blocked && score<bestTarget) blocked=FriendlyBlocks(look,p,ref firingPoint);
                if (nearerArmor)
                {
                    armor=p;
                    nearestArmor=d;
                }
                if (!blocked && score<bestTarget)
                {
                    target=p;
                    bestTarget=score;
                }
                else if (nearerReport || local && blocked && d<nearestReport)
                {
                    nearestReport=d;
                    other=p;
                }
            }
            if (armor!=null) observer.NoteArmor(armor.Position,Ticks);
            if (local && target==null)
            {
                // Remember a blocked close approach without replacing a
                // current target or transmitting an extra radio report.
                if (other!=null && observer.Target==null) observer.See(other,Ticks);
                return;
            }
            observer.Acquire(target,Ticks);
            if (casualty!=null) observer.Assist(Map,casualty,tick:Ticks);
            other = target ?? other;
            if (other==null || other.Ducked) return;
            observer.See(other,Ticks);
            if (Ticks < observer.NextBroadcast) return;
            observer.NextBroadcast = Ticks + (observer.Spotter ? 16 : 64 + observer.Key%17);
            RadioFor(s.Side).Share(observer,Supported(s));
        }

        // One local warning, delivered with the original call. A neighbouring
        // lookout turns to check it, never acquiring a target from hearsay.
        internal void CallAcross(Person caller,Sighting.Snapshot contact)
        {
            const int reach=Siltline.Radio.VoiceReach;
            int friendly=SideBit(caller.Team.Side);
            var (first,stop,width)=SectorRows(caller.Position,reach);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=(occupants[cell]&friendly)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
            {
                var team=p.Team;
                if (team==caller.Team || team.Side!=caller.Team.Side || team.ArrivalOrder==p.LastOrder ||
                    (p.Position-caller.Position).sqrMagnitude>=reach*reach ||
                    (p.InTrench ? p.Vigil!=Vigil.Watching : p!=team.Leader) || !p.QuietGuard(Ticks)) continue;
                if (Map.ClearSight(caller.Position,caller.Team.Stats.Eye,p.Position,team.Stats.Eye))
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

        void NearbyWarning(Person casualty)
        {
            const int reach=Siltline.Radio.VoiceReach;
            var at=casualty.Position;
            int friendly=SideBit(casualty.Team.Side);
            var (first,stop,width)=SectorRows(at,reach);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=(occupants[cell]&friendly)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
            {
                if (p==casualty || p.Team.Side!=casualty.Team.Side || !p.Mobile || !p.Team.Stats.Human ||
                    p.Team.Isolated || p.Inside || DistanceSquared(p.Position,at)>=reach*reach ||
                    !new Look(p,Ticks).Sees(Map,casualty,retainWitness:false)) continue;
                p.WitnessCasualty(Map,at,Ticks);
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
                Move(Desk(s.Side).Units[s.Id],rally);
            }
        }

        void StepSection(Section s, Radio radio)
        {
            if (s.Riding!=null) return;
            if (s.Role==Role.Drone) StepDrone(s,radio);
            if (s.Isolated || s.Safe || s.Wiped) return;
            if (s.Stats==Profile.Runner)
            {
                var p=s.Leader;
                if (p.Health is Condition.Injured or Condition.Unable && !p.UnderFire(Ticks)) BaseCare(s.Company,p);
                p.Step(Map,Ticks);
                if (s.NextReport<=Ticks) radio.Report(s,Supported(s));
                return;
            }
            if (Planner(s.Company)!=null && s.Stats.Human && s.Party<0 && (Ticks+s.Id)%5==0 && CheckSurrender(s)) return;
            if (s.InboundOrder) FinishArrival(s);
            if (!s.Stats.Human && !s.Leader.Mobile)
            {
                Retire(s,radio);
                return;
            }
            var f = Of(s.Side);
            bool wasHeldUp=s.Leader.HeldUp;
            March(s);
            if (s.Stats.Human) s.PaceEscort(Map.Routes,Ticks);
            bool quiet=s.Stats.Human && s.Party<0 && !s.Overwatch &&
                s.Garrison==null && !Desk(s.Side).Units[s.Id].Pending;
            int opponents=Opponents(s.Side);
            foreach (var person in s.People)
            {
                if (person.Health==Condition.Dead) continue;
                // Interleave short looks without postponing the next full
                // observation or running a second aid search.
                bool due=person.NextCheck<=Ticks;
                if (due || s.Stats.Human && ((Ticks+person.Key)&1)==0 && person.Mobile &&
                    (indexed!=Ticks || (nearbySides[SectorAt(person.Position)]&opponents)!=0))
                {
                    long sight = Timings.Now;
                    Observe(person,!due);
                    Timings.Lap(Timings.Part.Sight,sight);
                    if (due) person.NextCheck = Ticks+(person.Target!=null ? Person.ContactInterval : 6);
                }
                if (person.Health is Condition.Injured or Condition.Unable && !person.UnderFire(Ticks))
                    BaseCare(f,person);
                var passenger=person.Passenger;
                long t0 = Timings.Now;
                person.Step(Map,Ticks);
                long end = Timings.Lap(Timings.Part.Walking,t0);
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
            if (s.Stats.Human)
            {
                s.ReviewHandover(Ticks,quiet);
                s.BreakStep(Ticks,quiet);
                s.WatchStep(Ticks);
            }
            if (s.NextReport<=Ticks || wasHeldUp!=s.Leader.HeldUp) radio.Report(s,Supported(s));
        }

        // The front follows recent reports and friendly units in contact, not
        // the position of unseen opponents or a fixed line across the map.
        internal MarchGround GroundFor(Section s)
        {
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
                if (p.UnderFire(Ticks) || p.HasNews(Ticks) || p.Target!=null) return MarchGround.Cover;
                if (p!=leader && DistanceSquared(at,p.Position)<24*24) supported=true;
            }
            int friendly=SideBit(s.Side);
            var (first,stop,width)=SectorRows(at,32);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=(occupants[cell]&friendly)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
            {
                var team=p.Team;
                if (team==s || team.Side!=s.Side || team.Wiped || !p.Mobile) continue;
                float gap=DistanceSquared(at,p.Position);
                if (gap>=32*32 || DistanceSquared(at,team.Position)>50*50) continue;
                if (p.UnderFire(Ticks) || p.HasNews(Ticks) || p.Target!=null) return MarchGround.Cover;
                if (gap<24*24) supported=true;
            }
            return supported ? MarchGround.Road : MarchGround.Direct;
        }

        // Choose ground and schedule handovers from the section's own reports.
        void March(Section s)
        {
            bool wasCovering=s.Overwatch;
            s.Overwatch = false;
            s.Relief=null;
            if (!s.Stats.Human) return;
            s.Spacing=Mathf.Max(0,s.Spacing-Step/180);
            if (s.MarchOrder==s.LastOrder && Ticks>=s.NextGroundCheck)
            {
                s.NextGroundCheck=Ticks+9+s.Id%4;
                foreach (var walker in s.People)
                {
                    if (!walker.Walking || walker.Duty!=Duty.Moving || !walker.OnMarch) continue;
                    var ground=GroundFor(s);
                    if (ground==MarchGround.Cover) s.CautiousUntil=Ticks+60;
                    s.PreferredGround=Ticks<s.CautiousUntil ? MarchGround.Cover : ground;
                    break;
                }
            }
            if (s.RunOrder==s.LastOrder || s.Role is not (Role.Line or Role.Guard)) return;
            int mobile=0, movingHalves=0, watching=0, advancing=0;
            bool handingOver=wasCovering && Ticks<s.NextBound && Ticks+Person.ContactInterval>=s.NextBound;
            bool alert=false;
            foreach (var p in s.People)
            {
                if (!p.Mobile) continue;
                ++mobile;
                if (p.CanBound)
                {
                    int half=1 << (p.Slot&1);
                    movingHalves|=half;
                    if (!wasCovering && p.CanShoot && p.Ammo>0) watching|=half;
                    // One incoming rifle brakes before the others leave, without delaying the swap.
                    if (handingOver && (p.Slot&1)!=s.Bound)
                    {
                        ++advancing;
                        if (p.CanShoot && p.Ammo>0 && Ticks<p.LookUntil && !p.InPassage && p.OnMarch &&
                            p.PersonalFeed.ReloadUntil<=s.NextBound && (s.Relief==null || p.NextRound<s.Relief.NextRound))
                            s.Relief=p;
                    }
                }
                if (!alert && (p.Seen is Sighting seen && Ticks-seen.At<60 || p.Strain>.3f)) alert=true;
            }
            // Don't wait for a handover from a half that can't move.
            s.Overwatch = mobile>=4 && movingHalves==3 && alert;
            if (!s.Overwatch || advancing<2) s.Relief=null;
            if (s.Overwatch && (!wasCovering || Ticks>=s.NextBound))
            {
                // Time each handover from the squad's contact, not a global beat.
                // If only one half has a contact, let it keep watch first.
                var leader=s.Leader;
                s.Bound=wasCovering ? 1-s.Bound : watching==1 ? 0 : watching==2 ? 1 : (leader.Key+s.Id)&1;
                s.NextBound=Ticks+54+(leader.Key+11*s.Bound)%23;
            }
        }

        // A section decides together. A separated member, an active rescue
        // or someone still on the stairs prevents a group surrender.
        Section SurrenderWitness(Section s)
        {
            int mobile=0, shaken=0;
            var leader=s.Leader;
            if (!leader.Mobile) return null;
            foreach (var p in s.People)
            {
                if (p.Health==Condition.Dead) continue;
                if (p.Inside || p.InCare || DistanceSquared(p.Position,leader.Position)>12*12) return null;
                if (!p.Mobile) continue;
                ++mobile;
                if (p.Shaken) ++shaken;
            }
            bool depleted=mobile*2<=s.People.Length;
            if (Ticks<s.EntryLostUntil)
            {
                if (!depleted && shaken*2<mobile) return null;
            }
            else if (!depleted || shaken<mobile || !leader.UnderFire(Ticks)) return null;

            // A radio contact or the player's camera cannot accept a surrender.
            int enemies=Opponents(s.Side);
            var (first,stop,width)=SectorRows(leader.Position,16);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=(occupants[cell]&enemies)!=0 ? sectors[cell] : null;p!=null;p=p.NextInSector)
            {
                if (p.Team.Side==s.Side || !p.Team.Stats.Human || !p.Mobile ||
                    p.Inside && (!p.WatchingPost || p.Ducked) || DistanceSquared(p.Position,leader.Position)>16*16) continue;
                if (new Look(p,Ticks,true).Sees(Map,leader,retainWitness:false)) return p.Team;
            }
            return null;
        }

        bool CheckSurrender(Section s)
        {
            var witness=SurrenderWitness(s);
            if (witness==null) { s.BreakingSince=-1; return false; }
            if (s.BreakingSince<0) s.BreakingSince=Ticks;
            if (Ticks-s.BreakingSince<(Ticks<s.EntryLostUntil ? 1 : 2)*Production.TicksPerSecond) return false;
            Surrender(s,witness);
            return true;
        }

        // Only allocate the final radio message once the decision is final.
        void Surrender(Section s,Section witness)
        {
            var point=s.Position;
            var keys=new List<int>(s.People.Length);
            foreach (var p in s.People)
            {
                if (p.Health!=Condition.Dead) keys.Add(p.Key);
                p.StandDown(Ticks);
            }
            s.Safe=s.Surrendered=true;
            s.BreakingSince=-1;
            s.Garrison=null;
            s.Mission=null;
            s.ExitPost=null;
            s.ExitRally=null;
            s.Accepted=default;
            s.Destination=point;
            var record=Desk(s.Side).Units[s.Id];
            s.LastReceived=record.Issued;
            Retire(s,RadioFor(s.Side));
            foreach (var roster in rosters)
            foreach (var team in roster)
                foreach (var p in team.People)
                    if (p.Target?.Team==s) p.DropContact(Ticks);
            int observedAt=Ticks;
            var payload=new LanHash(RadioEvent.Surrender);
            payload.Add(observedAt); payload.Add(point); payload.Add(keys.Count);
            foreach (int key in keys) payload.Add(key);
            var desk=Desk(witness.Side);
            RadioFor(witness.Side).Send(witness,Supported(witness),payload,()=>
            {
                desk.ConfirmSurrender(keys,point,Ticks,observedAt);
                foreach (var team in Teams(witness.Side))
                    if (team.ForcedTarget is Sighting order && desk.Surrendered(order.Key))
                        team.DirectFire(Ticks);
                if (Picture(witness.Side) is not BattlePicture picture) return;
                foreach (var drone in picture.Drones)
                    if (drone.LastDroneReport is Sighting seen && desk.Surrendered(seen.Key))
                        drone.LastDroneReport=null;
            });
        }

        // Vehicles can retire on the next step. A foot section has to be
        // checked as a whole: an incapacitated person can still be rescued.
        void Retire(Section s,Radio radio)
        {
            s.Wiped=!s.Surrendered;
            if (s.Stats!=Profile.Runner) --Of(s.Side).Count;
            s.Respond(s.Surrendered ? "Surrendered" : s.Stats.Human ? "No survivors" :
                s.Leader.Health==Condition.Unable ? "Abandoned" : "Destroyed");
            radio.Report(s,Supported(s));
        }

        void Reap()
        {
            if (Ticks%20 != 3) return;
            foreach (var f in sides)
                foreach (var s in Teams(f.Side))
                {
                    if (s.Wiped || s.Safe || s.Isolated) continue;
                    bool gone = true;
                    foreach (var p in s.People)
                        if (p.Health != Condition.Dead && (s.Stats.Human || p.Mobile)) { gone = false; break; }
                    if (gone) Retire(s,RadioFor(s.Side));
                }
        }

        internal int LastCommandTick { get; private set; }

        bool ReportsReady(CommandPost desk)
        {
            if (!desk.ReviewPending) return false;
            // Coalesce reports independently, without postponing the first response.
            if (desk.ReactionDue<0) desk.ReactionDue=Ticks+Rules.StaffDelay;
            return Ticks>=desk.ReactionDue;
        }

#if UNITY_EDITOR
        // Keep normal time, perception and combat while the editor stages
        // both sides. The constructor seed only varies commander choices.
        bool stagedEncounter;
        internal void StageEncounter(int skip)
        {
            stagedEncounter=true;
            for (int i=0;i<skip;i++) Roll();
        }
#endif
        // Run Thorn first as in two-player battles. A new field report can trigger
        // a second pass after movement, but each army reviews at most once per tick.
        int Command(bool afterMovement,int reviewed=0)
        {
#if UNITY_EDITOR
            if (stagedEncounter) return 0;
#endif
            bool economy=!afterMovement && (Ticks-1)%100==0;
            bool scheduled=!afterMovement && (Ticks-1)%Rules.ReviewInterval==0;
            for (int slot=0;slot<sides.Length;slot++)
            {
                int i=slot<2 ? 1-slot : slot;
                if ((reviewed & (1<<i))!=0 || Planner(sides[i]) is not Commander ai) continue;
                var desk=desks[i];
                bool review=afterMovement ? ReportsReady(desk) : scheduled && (!desk.ReviewPending || ReportsReady(desk));
                if (!economy && !review) continue;
                if (review)
                {
                    if (i==1) LastCommandTick=Ticks;
                    reviewed|=1<<i;
                    desk.ReactionDue=-1;
                }
                ExecuteOrders(ai,sides[i],desk,rosters[i],economy,review);
            }
            return reviewed;
        }

        // Applied on the same tick by every peer. Leave pending orders and
        // reports intact for the incoming commander.
        internal void Handover(int side)
        {
            if (side==-1) residentActive=true;
            else if (side==1)
            {
                if (companyAI==null) EnableDuel();
            }
            else if (Rules.HasSide(side)) extraPlanners[MatchRules.IndexOf(side)]??=resident.Opponent(Of(side));
            else throw new System.ArgumentOutOfRangeException(nameof(side));
            foreach (var team in Teams(side))
            {
                team.OrderedStance=null;
                team.Stealth=false;
                if (team.HoldFire || team.ForcedTarget.HasValue || team.SuppressionOrdered || team.SuppressArea.HasValue)
                    team.DirectFire(Ticks);
            }
        }

        internal void Reclaim(int side)
        {
            if (side==1) companyAI=null;
            else if (side==-1 && Rules.Versus)
            {
                residentActive=false;
            }
            else if (Rules.HasSide(side) && !Rules.IsAI(side)) extraPlanners[MatchRules.IndexOf(side)]=null;
            else throw new System.ArgumentOutOfRangeException(nameof(side));
            Desk(side).ReactionDue=-1;
        }

        Commander companyAI;
        internal int CompanyCheckpoints => companyAI?.Secured ?? 0;
        internal Commander CompanyAI => companyAI;
        internal void EnableDuel()
        {
            companyAI=resident.Opponent(Company);
        }

        Commander Planner(Force force) => force==Company ? companyAI : force==Rival ? (residentActive ? resident : null) : extraPlanners[MatchRules.IndexOf(force.Side)];

        // Try either side of the original line, stopping on the first fit or shortage.
        internal OrderCheck LayLine(Force force,Direction line)
        {
            var path=line.Path;
            var result=Commission(force,line.Type,line.Point,path,0,shape:TrenchShape.Zigzag);
            if (result.Success || result.Shortage) return result;
            var across=Vector2.Perpendicular(path[path.Count-1]-path[0]).normalized;
            for (int k=1;k<=8;++k)
            {
                var shift=across*((k+1)/2*3.5f*(k%2==0 ? -1 : 1));
                lineEnds.Clear();
                foreach (var p in path) lineEnds.Add(p+shift);
                result=Commission(force,line.Type,lineEnds[0],lineEnds,0,shape:TrenchShape.Zigzag);
                if (result.Success || result.Shortage) break;
            }
            return result;
        }

        void ExecuteOrders(Commander planner,Force force,CommandPost desk,List<Section> teams,bool periodic,bool review=true)
        {
            if (review) desk.ReviewPending=false;
            long t = Timings.Now;
            if (Rules.Mode==BattleMode.Holdout)
                planner.ThinkHoldout(desk,Ticks,Wells,force==Company ? EvacuationTruck : -1,periodic,review,EvacuationDelivered);
            else planner.Think(desk,Ticks,planEconomy:periodic,reviewField:review,
                crossing:Rules.Mode==BattleMode.Breakthrough ? towns : null);
            t = Timings.Lap(Timings.Part.Planning,t);
            foreach (var d in planner.Orders)
            {
                switch (d.Kind)
                {
                    case Directive.Build:
                        t = Timings.Now;
                        var spot = FindSite(force,d.Type,d.Point,d.Yaw,4,planner.Fortifying,planner.FailedSite(d.Type));
                        var result=spot.HasValue ? BuildLinked(force,d.Type,spot.Value,d.Yaw) : new OrderCheck("No room");
                        planner.Placed(result.Success,result.Shortage);
                        t = Timings.Lap(Timings.Part.Siting,t);
                        break;
                    case Directive.Refit:
                        var house=Map.Structures[d.Building];
                        string error=d.Type==Works.Fortify ? Fortify(house,side:force.Side) : Adapt(house,d.Type,side:force.Side);
                        planner.Placed(error==null);
                        break;
                    case Directive.Line:
                        t = Timings.Now;
                        result=LayLine(force,d);
                        planner.Placed(result.Success,result.Shortage);
                        t = Timings.Lap(Timings.Part.Siting,t);
                        break;
                    case Directive.Base:
                        force.SelectBase(d.Building);
                        break;
                    case Directive.Recruit:
                        planner.PurchaseResult(d.Role,OrderUnit(force,d.Role),Ticks);
                        break;
                    case Directive.ExpandFleet:
                        planner.PurchaseResult(Role.Hauler,OrderUnit(force,Role.Hauler,true),Ticks);
                        break;
                    default:
                        if (teams[d.Group].Safe) break;
                        if (d.Kind==Directive.Garrison)
                            HoldPosition(teams[d.Group],Map.Structures[d.Building],d.Reason);
                        else
                        {
                            Transmit(teams[d.Group],Intent.Move,d.Point,d.Reason,purpose:d.Purpose);
                        }
                        break;
                }
            }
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
            if (people.Count == 0) return;
            int start = Ticks/20*7%people.Count;
            foreach (var f in sides)
                for (int index = 0; index < f.Sites.Count; ++index)
                {
                    if ((Ticks+index*7+MatchRules.IndexOf(f.Side)*10)%20 != 11) continue;
                    var site=f.Sites[index];
                    if (site.Host?.Collapsed==true) continue;
                    int key=SiteKey(f.Side,index);
                    foreach (var scout in sides)
                    {
                        if (scout==f || site.ReportingTo(scout.Side)) continue;
                        var desk=Desk(scout.Side);
                        if (site.SeenBy(scout.Side) && desk.SiteTaken(key)==site.Lost) continue;
                        int looks = 0;
                        for (int k = 0; k < people.Count && looks < ScoutLooks; ++k)
                        {
                            var p = people[(start+k)%people.Count];
                            if (p.Team.Side != scout.Side || !p.Mobile || p.Team.Safe || p.Team.Isolated) continue;
                            // Sites are spotted as far as the scout sees, up to 80 m.
                            float reach=Mathf.Min(p.Sight,80);
                            if (DistanceSquared(p.Position,site.Position) > reach*reach) continue;
                            ++looks;
                            // A building's own near wall can hide its centre.
                            // Trace to the facing roof edge, not through the roof.
                            var eye=p.Aperture;
                            var edge=site.Position;
                            if (site.Host==null)
                            {
                                var local=Footprint.ToLocal(eye,site.Position,site.Yaw);
                                float scale=Mathf.Max(Mathf.Abs(local.x)/(site.Plan.Width*.5f+.7f),
                                                      Mathf.Abs(local.y)/(site.Plan.Depth*.5f+.7f));
                                edge+=(eye-site.Position)/Mathf.Max(1,scale);
                            }
                            if (p.Inside ? !new Look(p,Ticks,true).Sees(Map,edge,3.3f,site.Host) :
                                !Map.ClearSight(eye,p.Team.Stats.Eye,edge,3.3f,null,site.Host)) continue;
                            ReportSite(p.Team,desk,site,key);
                            break;
                        }
                    }
                }
        }

        // Only allocate a radio callback when a report actually goes out.
        void ReportSite(Section team,CommandPost desk,Site site,int index)
        {
            int mask=1<<MatchRules.IndexOf(team.Side);
            site.PendingReports|=mask;
            int at=Ticks;
            var location=site.Position;
            bool occupied=!site.Lost;
            var payload=new LanHash(RadioEvent.Site);
            payload.Add(index); payload.Add((int)site.Type); payload.Add(location); payload.Add(occupied); payload.Add(at);
            RadioFor(team.Side).Send(team,Supported(team),payload,() =>
            {
                site.PendingReports&=~mask;
                site.ReportedTo|=mask;
                if (!desk.SiteReport(index,site.Type,location,occupied,at)) return;
                desk.LogAt(Ticks,"Enemy "+site.Plan.Name.ToLowerInvariant()+" seen at "+Map.Size.Grid(location),true,location,at);
            });
        }

        internal IReadOnlyList<Person> People => people;
        internal IReadOnlyList<Section> Sections(int side) => Teams(side);
        internal int Backlog
        {
            get
            {
                int total=0;
                foreach (var radio in radios) total+=radio.Backlog;
                return total;
            }
        }
        internal Commander Resident => resident;

        // A sampled digest of world and command state, not a replay snapshot.
        internal ulong StateHash()
        {
            ulong h = 14695981039346656037;
            void Mix(int v) { h = (h ^ (uint)v) * 1099511628211; }
            void Real(float v) => Mix(System.BitConverter.SingleToInt32Bits(v));
            Mix(Ticks); Mix(Winner); Mix((int)seed); Mix(Map.Routes.ImpactHash);
            var objectives=LanHash.Start;
            ObjectiveState(ref objectives);
            MineState(ref objectives);
            Mix(unchecked((int)objectives.Value));
            foreach (var f in sides)
            {
                if (f.Air.Ticket!=0)
                {
                    Mix(f.Air.Ticket); Mix(f.Air.End); Mix(f.Air.ReadyAt); Mix((int)f.Air.Strike);
                    Mix(f.Air.Contact); Mix(f.Air.Impact); Real(f.Air.Station.x); Real(f.Air.Station.y);
                }
                Real(f.Supplies); Mix(f.Personnel); Mix(f.Count); Mix(f.Works.Count); Mix(f.Sites.Count);
                Mix(f.Reserved); Mix(f.Inbound.Deliveries); Mix(f.Inbound.Fleet); Mix(f.Inbound.Remaining); Mix(f.NextRecruits);
                Mix(f.DeploymentBase);
                foreach (var job in f.Queue)
                {
                    Mix(job.Stats.OrderId); Mix(job.Left); Mix(job.Cost); Mix(f.Sites.IndexOf(job.Source));
                    Mix(f.Sites.IndexOf(job.Destination));
                }
                foreach (var w in f.Works)
                {
                    Mix(w.Ticket); Mix((int)w.Type); Real(w.Done); Mix(w.Dug); Mix(w.LastWorkTick);
                    Mix(w.Sappers?.Id ?? -1); Mix(w.LeadHand?.Key ?? -1); Mix(w.SecondHand?.Key ?? -1);
                    Mix(w.StalledSince); Mix(w.ResumeAt); Mix(w.Contested ? 1 : 0);
                    foreach (var p in w.Path) { Real(p.x); Real(p.y); }
                }
                foreach (var site in f.Sites)
                {
                    Real(site.Capture); Mix(site.Lost ? 1 : 0); Mix(site.Ammo);
                    var run=site.Run;
                    if (run==null) continue;
                    Mix(run.Cargo); Mix((int)run.State); Real(run.Position.x); Real(run.Position.y);
                    var route=LanHash.Start;
                    route.SupplyRoute(f,run);
                    Mix(unchecked((int)route.Value));
                }
                var post=Desk(f.Side);
                Mix(post.Fatalities);
                foreach (var c in post.Contacts.Values) { Mix(c.Key); Mix(c.At); Real(c.Position.x); Real(c.Position.y); }
                foreach (var g in post.Units)
                {
                    if (g.Boarding!=null) { Mix(-6); Mix(g.Boarding.Id); }
                    if (g.Riding!=null) { Mix(-7); Mix(g.Riding.Id); }
                    Mix(g.Issued); Mix(g.Acknowledged); Mix(g.ReportedAt); Mix(g.Garrison); Mix(g.LeaderSlot);
                    Mix(g.Contact?1:0); Mix(g.UnderFire?1:0); Mix(g.PinnedDown?1:0); Mix(g.LastFireReport);
                    Mix(unchecked((int)LanHash.MemberReports(g.Reports)));
                }
                foreach (var s in Teams(f.Side))
                {
                    Mix(s.Stats.OrderId); Mix(s.Reserve); Real(s.Spacing); Mix(s.NextAreaEvent);
                    if (s.Role==Role.Drone)
                    {
                        var hash=LanHash.Start;
                        hash.Drone(s,Desk(f.Side).Units[s.Id]);
                        Mix(unchecked((int)hash.Value));
                    }
                    Mix(s.ActingLeader?.Key ?? -1); Mix(s.HandoverTicks);
                    if (s.Replacement.Base!=null)
                    {
                        Mix(f.Sites.IndexOf(s.Replacement.Base)); Mix(s.Replacement.Key);
                        Mix(s.Replacement.Order); Mix(s.ReplacementDue);
                    }
                    if (s.Riding!=null) { Mix(-8); Mix(s.Riding.Id); }
                    if (s.Holding) Mix(-1);
                    if (s.Surrendered) Mix(-2);
                    if (s.BreakingSince>=0) Mix(s.BreakingSince);
                    if (s.SuppressionOrdered) Mix(-3);
                    if (s.HoldFire) Mix(-4);
                    if (s.Stealth) Mix(-9);
                    if (s.Accepted.Purpose==MovePurpose.Withdraw) Mix(-10);
                    if (s.ForcedTarget is Sighting priority)
                    {
                        var hash=LanHash.Start;
                        hash.Contact(priority);
                        Mix(unchecked((int)hash.Value));
                    }
                    if (!Profile.Indirect(s.Role)) continue;
                    Mix(s.LaidAt); Mix(s.NextMortar);
                    if (Profile.Battery(s.Role))
                    {
                        Mix(s.PackUntil); Mix(s.VolleySpent); Mix(s.VolleyReset);
                        Real(s.MountFacing.x); Real(s.MountFacing.y);
                        Real(s.Baseplate.x); Real(s.Baseplate.y); Real(s.Lay.x); Real(s.Lay.y);
                    }
                    if (s.ResumeOnMission) Mix(-5);
                    if (s.PendingAssignment is Vector2 job) { Real(job.x); Real(job.y); }
                    if (s.Mission is { } mission)
                    {
                        Real(mission.Target.x); Real(mission.Target.y);
                        Real(mission.Offset.x); Real(mission.Offset.y); Mix(mission.Rounds);
                        Mix(mission.Smoke ? 1 : 0); Mix(mission.Adjusted); Mix(mission.Serial);
                    }
                }
            }
            foreach (var flight in inbound)
            {
                var round=shells[flight.index];
                Mix(round.Side); Mix(round.Tick); Mix(round.Explosion); Mix((int)round.Source); Mix(round.Smoke ? 1 : 0);
                Real(round.Landing.x); Real(round.Landing.z);
            }
            foreach (var b in Structures)
            {
                Real(b.Integrity); Real(b.PendingDamage); Mix(b.Inside); Mix(b.Fortification);
                Real(b.BreakOrigin.x); Real(b.BreakOrigin.y);
                Mix(b.FractureCount);
                for (int i=0;i<b.FractureCount;i++)
                {
                    var scar=b.Fracture(i);
                    Real(scar.Point.x); Real(scar.Point.y); Real(scar.Point.z);
                    Mix((int)scar.Face); Real(scar.Wear); Mix(scar.Opened ? 1 : 0);
                }
                if (b.HasFixedGun)
                {
                    Mix(b.GunReadyAt); Mix(b.GunBurst);
                    var belt=LanHash.Start;
                    belt.Add(b.GunBelt);
                    Mix(unchecked((int)belt.Value));
                }
                Mix(b.PostLostAt?.Length ?? 0);
                if (b.PostLostAt!=null)
                    foreach (int lost in b.PostLostAt) Mix(lost);
                if (b.CrewWork) { Mix(b.LinkedEntrance ? 1 : 0); Real(b.Door.x); Real(b.Door.y); Real(b.DoorLift); }
            }
            foreach (var p in people)
            {
                Real(p.Position.x); Real(p.Position.y); Real(p.Facing.x); Real(p.Facing.y);
                Mix((int)p.Health); Mix((int)p.Duty); Real(p.Strain); Mix(p.Grenades); Mix(p.LastOrder);
                Mix((int)p.Kit.Load); Mix((int)p.Kit.Issued); Mix(p.Kit.Spent ? 1 : 0);
                Mix(p.Experience); Mix(p.NextFieldExperience);
                if (p.RevealUntil!=0) Mix(p.RevealUntil);
                if (p.KneelingUntil!=0) Mix(p.KneelingUntil);
                Mix(p.Ammo); Mix(p.BlastAmmo); Mix(p.Injuries); Mix(p.Bleeding); Mix(p.Helper?.Key??-1); Mix(p.Recovered?1:0);
                var fire=LanHash.Start;
                fire.FireControl(p);
                Mix(unchecked((int)fire.Value));
                Mix(unchecked((int)p.ReactionFingerprint(Ticks)));
                Mix(p.GrenadeCoverUntil);
                Real(p.Aid); Mix(unchecked((int)p.AidFingerprint(Ticks)));
                if (p.ReturnTo is { } care)
                {
                    Mix(care.Site==null ? -1 : p.Team.Company.Sites.IndexOf(care.Site));
                    Real(care.Point.x); Real(care.Point.y);
                }
            }
            foreach (var cloud in Map.Smoke)
            {
                Mix(cloud.Tick); Mix(cloud.Side);
                Real(cloud.Origin.x); Real(cloud.Origin.y); Real(cloud.Origin.z);
            }
            foreach (var desk in desks) Mix(desk.Contacts.Count);
            // Use the same radio precision as the peers for in-flight reports.
            foreach (var radio in radios) Mix(unchecked((int)radio.PendingFingerprint()));
            Mix(Map.Routes.Revision); Mix(shots.Count); Mix(live.Count); Mix(shells.Count);
            return h;
        }

#if UNITY_EDITOR
        internal struct StepSample
        {
            int count;
            long slowest;
            string name;
            Role role;
            Duty duty;
            Vector2 at;

            internal double Milliseconds => slowest*1e-6;
            internal void Record(Person p,long ns)
            {
                ++count;
                if (ns<=slowest) return;
                slowest=ns;
                name=p.ReportName;
                role=p.Team.Role;
                duty=p.Duty;
                at=p.Position;
            }

            public override string ToString() =>
                $"slowest of {count} steps {Milliseconds:F3} ms ({name}, {role}, {duty} at {at})";
        }
        internal StepSample WalkingSample;
#endif

        // Each Foundry corner starts with one patrol just outside its nearest district.
        internal Town ForwardObjective(int side) => Rules.Towns && Map.Layout.Id==District.Foundry
            ? towns[side switch { 1=>0, -1=>4, 2=>1, _=>3 }] : null;

        internal Town Wells => towns[0];
        internal Town EastGate => towns[towns.Length-1];
        internal bool IsGate(Town town) => Rules.Mode==BattleMode.Breakthrough && town==EastGate;
        internal int CaptureTowns => Rules.Towns ? towns.Length : Rules.Mode==BattleMode.Breakthrough ? towns.Length-1 : 0;
        internal int AcrossGate { get; private set; }
        internal bool RouteOpen
        {
            get
            {
                for (int i=0;i<towns.Length-1;i++) if (towns[i].RouteHeld) return true;
                return false;
            }
        }

        // The gate is a crossing, not another flag to capture. Troops must
        // still be on the far side when the route is open.
        Ending BreakThrough()
        {
            for (int i=0;i<towns.Length-1;i++) towns[i].Sample(people);
            int previous=AcrossGate;
            AcrossGate=0;
            foreach (var group in blue)
            {
                int through=0;
                foreach (var p in group.People)
                    if (Town.CanHold(p) && EastGate.BeyondGate(p.Position) && ++through==2)
                    {
                        ++AcrossGate;
                        break;
                    }
            }
            if (previous!=AcrossGate)
                foreach (var force in sides)
                    Desk(force.Side).LogAt(Ticks,$"{EastGate.Name} / {AcrossGate} of 2 squads across",true,EastGate.Center);
            if (AcrossGate>=2 && RouteOpen) return Ending.ThornTaken;
            return Ticks>=Rules.Deadline ? Ending.Expired : Ending.None;
        }

        int LastCommand()
        {
            int survivor=0,count=0;
            foreach (var force in sides)
            {
                bool overrun=force.OverrunAt>=0;
                if (!force.InCommand(Ticks)) continue;
                if (!overrun && force.OverrunAt>=0)
                    Desk(force.Side).LogAt(Ticks,"Headquarters lost. Retake it within 90 seconds.",true,force.Yard);
                survivor=force.Side;
                count++;
            }
            // Simultaneous losses leave the field open for a recapture.
            return count==1 ? survivor : 0;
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
            Map.Routes.NewTick(Ticks,people.Count);
            Map.AdvanceSmoke(Ticks);
            PrepareMotion();
            t = Timings.Lap(Timings.Part.Motion,t);
            foreach (var radio in radios) radio.Advance(Ticks);
            t = Timings.Lap(Timings.Part.Radios,t);
            // Spend before production. Capture ticks (multiples of 20) never coincide.
            int reviewed=Command(false);
            t = Timings.Lap(Timings.Part.Commander,t);
            foreach (var s in blue) StepSection(s,radios[0]);
            t = Timings.Lap(Timings.Part.Company,t);
            for (int i=1;i<sides.Length;i++)
                foreach (var s in rosters[i]) StepSection(s,radios[i]);
            t = Timings.Lap(Timings.Part.Resident,t);
            ResolveBodies();
            ResolveHulls();
            MovePassengers();
            StepTow();
            StepBridge();
            StepTemporary();
            StepPhone();
            StepEw();
            StepLight();
            StepSmoke();
            StepEquipment();
            StepSalvage();
            StepCraters();
            StepVeterans();
            t = Timings.Lap(Timings.Part.Bodies,t);
            if (nextField!=0) AdvanceMinefields();
            CombatStep();
            StepDanger();
            StepCrew();
            StepCapture();
            KeepFieldWatch();
            t = Timings.Lap(Timings.Part.Combat,t);
            Siege();
            StepEngineering();
            t = Timings.Lap(Timings.Part.Siege,t);
            foreach (var force in sides) AdvanceWork(force);
            t = Timings.Lap(Timings.Part.Dispatch,t);
            foreach (var force in sides) ClearSites(force);
            t = Timings.Lap(Timings.Part.Sites,t);
            foreach (var force in sides) ReceiveDeliveries(force);
            t = Timings.Lap(Timings.Part.Deliveries,t);
            Bastions();
            // Update one army per tick, with every report map ready at the scoring boundary.
            if (Rules.Towns)
            {
                int army=(ControlHistory.SurveyTicks-Ticks%ControlHistory.SurveyTicks)%ControlHistory.SurveyTicks;
                if (army<ground.Length) SurveyControl(ground[army],sides[army].Side);
            }
            // Captures and timed objectives settle on the same one-second boundary.
            if (Ticks%20==0)
            {
                if (Rules.Mode==BattleMode.Holdout) Result=Evacuate();
                else if (Rules.Mode==BattleMode.Breakthrough) Result=BreakThrough();
                else
                {
                    if (Rules.Towns) ScoreTowns();
                    winningSide=Rules.Towns ? TownWinner() : LastCommand();
                    if (winningSide!=0) Result=Rules.Towns
                        ? (winningSide==1 ? Ending.TownsWon : Ending.TownsLost)
                        : (winningSide==1 ? Ending.BasesTaken : Ending.BasesLost);
                }
                if (Result!=Ending.None)
                    foreach (var f in sides)
                        if (f.Air.Active) EndFlight(f,"Reaper Drone / Battle over");
            }
            Crews();
            t = Timings.Lap(Timings.Part.Bastions,t);
            if (Winner==0) Command(true,reviewed);
            t = Timings.Lap(Timings.Part.Commander,t);
            Reap();
            AdvanceMedbays();
            UpdateThrows();
            t = Timings.Lap(Timings.Part.Reap,t);
            Scout();
            t = Timings.Lap(Timings.Part.Scout,t);
            Timings.Lap(Timings.Part.Tick,start);
            Timings.Close(Timings.Part.Tick,Timings.Part.Routes);
        }
    }
}
