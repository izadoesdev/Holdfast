using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        // The gun or tank hunter whose missions raise our odds at their target most for every second until the first round,
        // and how many men's worth they should take there. Tanks, launchers and the scout drone earn their place without
        // one. A flight that beats every gun is called at once.
        internal (Role? role,float effect) SupportOffer(int depot,int funds,int reserved,System.Func<Role,float,bool> competes)
        {
            var pad=depot<0 ? home : own.Sites[depot].Position;
            bool air=!map.WeatherAt(now).Grounded && !own.Air.Active && own.Air.UntilReady(now)==0 && funds-reserved>=own.Aircraft.Price;
            if (depot<0 && !air) return default;
            (Role? role,float effect,float value,Vector2 at) best=default;
            void Bid(Role? role,float take,float ours,float theirs,float travel,Sighting c,bool exact=false)
            {
                bool bound=!exact && role is Role kind && Profile.Indirect(kind);
                float seconds=travel, arrival=travel;
                if (role is Role gun)
                {
                    var (cost,staff,_)=own.RecruitOffer(gun);
                    float ready=Skirmish.Duration(gun), queue=QueueSeconds(own.Sites[depot]);
                    seconds+=ready+Mathf.Max(queue,own.SecondsFor(cost,staff));
                    // Stores already on hand do not age a sighting.
                    arrival+=ready+Mathf.Max(queue,own.SecondsFor(cost-funds,staff-own.Personnel));
                    take=MissionEffect(Profile.Roster[(int)gun],c,pad,now,out float setup,wait:Mathf.CeilToInt(arrival/Skirmish.Step),bound:bound);
                    seconds+=setup;
                    arrival+=setup;
                }
                if (arrival>=ForecastLeft) return;
                int hit=now+Mathf.CeilToInt(arrival/Skirmish.Step);
                float effect=take;
                take*=Laws.ReportChance(c,hit,Laws.MarkerRadius);
                if (role is Role tube && Profile.Indirect(tube))
                {
                    int until=Mathf.Min(now+AdvanceTicks,Laws.MarkerReview(c));
                    var crew=Profile.Roster[(int)tube];
                    var plan=MissionPlan(crew,Vector2.Distance(pad,c.Position),c.Position);
                    int cycle=plan.Cycle;
                    int loaded=crew.RoundCapacityFor(own.Faction)/(plan.Rounds+(plan.Ranging ? 1 : 0));
                    for (int i=1;i<loaded && hit+i*cycle<=until;i++)
                        take+=effect*Laws.ReportChance(c,hit+i*cycle,Laws.MarkerRadius);
                    take=Mathf.Min(take,c.Stats.Human ? theirs : Laws.GunVehicle);
                }
                float value=(Laws.Odds(ours,Mathf.Max(0,theirs-take))-Laws.Odds(ours,theirs))/seconds;
                if (value<=best.value) return;
                if (role is Role candidate && !competes(candidate,take)) return;
                // Only integrate if hitting everyone could beat the best mission so far.
                if (bound) Bid(role,0,ours,theirs,travel,c,exact:true);
                else best=(role,take,value,c.Position);
            }

            float Strength(Vector2 point,float unseen)
            {
                foreach (var g in desk.Units)
                {
                    if (!g.Ready || g.Party>=0 || g.Safe || now-g.ReportedAt>=CommandPost.Expiry) continue;
                    float men=g.Stats.CanCapture ? g.Present : g.Stats.DirectArmor && !g.EmptyAmmo ? Laws.GunVehicle : 0;
                    if ((g.Position-point).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius) unseen+=men;
                    else if (g.EnRoute && (g.Destination-point).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius)
                        unseen+=Laws.OnTheWay*men;
                }
                return unseen;
            }
            void Mission(Sighting c)
            {
                var job=Job(c,now,trackVehicles:true);
                if (job is FireJob.None or FireJob.Screen || !c.Stats.Human && !c.ObservedEquipment.HasValue) return;
                float safe=float.PositiveInfinity;
                foreach (var unit in desk.Units)
                {
                    if (!unit.Ready) continue;
                    safe=Mathf.Min(safe,(unit.Position-c.Position).sqrMagnitude);
                    if (unit.OnMission && (unit.MissionTarget-c.Position).sqrMagnitude<30*30) return;
                    if (Profile.Indirect(unit.Role) && Heard(unit) && !unit.EmptyAmmo && !unit.OnMission && unit.AllowsDispatch &&
                        Section.GunReady(unit.EnRoute,unit.Reports[unit.LeaderSlot].GunReadyAt,now) &&
                        InReach(unit.Stats,unit.Position,c.Position) && (!unit.Stats.FootMortar || job==FireJob.Open && c.Stats.Human) &&
                        c.Action!=Sighting.Activity.Moving) return;
                }
                bool fly=air && own.Size.Inside(c.Position) && safe>=Skirmish.DangerClose*Skirmish.DangerClose &&
                    !Skirmish.ProtectedYard(map.Layout,own,c.Position);
                int bodies=1,exposed=1;
                foreach (var seen in picture.Contacts.Values)
                {
                    if (seen.Key==c.Key || !seen.Stats.Human) continue;
                    var other=picture.Latest(seen);
                    float distance=(other.Position-c.Position).sqrMagnitude;
                    if (distance>=30*30 || Job(other,now)==FireJob.None) continue;
                    if (fly && other.Post<0 && other.Action!=Sighting.Activity.DugIn &&
                        distance<=BlastCharge.Hellfire.Core*BlastCharge.Hellfire.Core &&
                        !Skirmish.ProtectedYard(map.Layout,own,other.Position)) ++exposed;
                    ++bodies;
                }
                var point=c.Position;
                float longer=Vector2.Distance(point,home)-Vector2.Distance(point,EnemyYard(point));
                float theirs=(c.Stats.Human ? Mathf.Max(Laws.Quarter,bodies) : Laws.GunVehicle)+Laws.Unseen(-longer);
                for (int i=0;i<towns.Count;i++)
                    if (towns[i].Contains(point)) { point=towns[i].Center; longer=views[i].Exposed; theirs=views[i].Against; break; }
                float ours=Strength(point,Laws.Unseen(longer));
                if (fly && (!c.Stats.Human || exposed>=Skirmish.StrikeGroup))
                    Bid(null,c.Stats.Human ? exposed : Laws.GunVehicle,ours,theirs,(Sortie.Travel+Sortie.Delay)*Skirmish.Step,c);
                if (depot<0) return;
                foreach (var gun in Profile.Roster)
                {
                    var role=gun.Family;
                    if (!Profile.Indirect(role) && !Profile.TankHunter(role) || !own.Offers(role) || Count(role)>0 ||
                        now<purchaseAfter[(int)role]) continue;
                    if (Profile.Indirect(role))
                    {
                        if (c.Action==Sighting.Activity.Moving) continue;
                        float warning=Skirmish.DangerClose+MissionPlan(gun,Vector2.Distance(pad,c.Position),c.Position).Spread().Radius;
                        if (safe<warning*warning) continue;
                    }
                    Bid(role,0,ours,theirs,0,c);
                }
            }
            foreach (var seen in picture.Contacts.Values) Mission(picture.Latest(seen));
            if (best.value==0) return default;
            if (best.role==null) Orders.Add(Direction.CallAir(best.at));
            return (best.role,best.effect);
        }

        float QueueSeconds(Site source)
        {
            int ticks=0;
            foreach (var item in own.Queue)
                if (item.At(source) && !Force.ReliefCancelled(item)) ticks+=item.Left;
            return ticks*Skirmish.Step;
        }

        bool InTime(Site source,int seconds) => seconds+QueueSeconds(source)<ForecastLeft;

        int Count(Role role) => roster[(int)role];

        // Count the men depending on unreported blocks. One crew covers its link and camera reach.
        internal float ScoutWork(int covered,out int target,int depot=-1)
        {
            target=-1;
            if (towns.Count==0) return 0;
            System.Span<float> work=stackalloc float[towns.Count];
            work.Clear();
            foreach (var place in townPlan.Army)
            {
                int i=place.Town;
                var squad=place.Squad;
                if (i<0 || squad==null || !Heard(squad) || squad.LowAmmo ||
                    !squad.ActiveOrder && AtBase(squad.Position) ||
                    Quiet(i) && views[i].Report.SecureFor(own.Alliance)) continue;
                // A plan alone carries the usual travel discount. Count the whole committed column.
                work[i]+=place.Men*(place.At[i]==0 || place.Start==i ? 1 : Laws.OnTheWay);
            }
            var lost=depot>=0 ? SearchSector() : null;
            float reach=ScoutReach;
            for (int i=0;i<towns.Count;i++)
            {
                if (work[i]<=0) continue;
                float unknown=0;
                for (int b=0;b<Town.BlockCount;b++) unknown+=UnseenShare(i,b);
                work[i]*=unknown;
                if (depot>=0 && (!lost.HasValue || !towns[i].Contains(lost.Value)))
                {
                    float way=Vector2.Distance(own.Sites[depot].Position,towns[i].Center);
                    if (way>reach) work[i]*=reach/way;
                }
            }
            bool AtBase(Vector2 point)
            {
                foreach (var site in own.Sites)
                    if (site.Plan.Base && !site.Lost && Skirmish.At(point,site.Position)) return true;
                return false;
            }
            while (true)
            {
                target=-1;
                for (int i=0;i<towns.Count;i++)
                    if (work[i]>0 && (target<0 || work[i]>work[target])) target=i;
                if (target<0) return 0;
                if (covered--==0) return work[target];
                for (int i=0;i<towns.Count;i++)
                    if ((towns[i].Center-towns[target].Center).sqrMagnitude<=reach*reach) work[i]=0;
            }
        }

        // A gun can start supporting a flag before relief reaches it on foot. Count that
        // part of the flag's expected life for the men still without an escort at one town.
        internal float EscortWork(Role role,Vector2 from,float ready)
        {
            System.Span<float> exposed=stackalloc float[towns.Count];
            exposed.Clear();
            foreach (var g in desk.Units)
            {
                if (!g.Ready || g.Party>=0) continue;
                if (g.Stats.CanCapture)
                {
                    int post=TownOf(g);
                    if (post>=0) exposed[post]+=Men(g);
                }
                else if (g.Stats.DirectArmor && !g.Disabled && !g.EmptyAmmo)
                {
                    int post=SupportingTown(g);
                    if (post<0) post=TownOf(g);
                    if (post>=0) exposed[post]-=Laws.GunVehicle;
                }
            }
            var vehicle=Profile.Roster[(int)role].VehicleFor(own.Faction);
            float best=0;
            for (int i=0;i<towns.Count;i++)
            {
                if (exposed[i]<=0 || views[i].Report.SecureFor(own.Alliance)) continue;
                float way=Vector2.Distance(from,towns[i].Center);
                float drive=Mathf.Max(0,DriveTime(vehicle,from,towns[i].Center)-vehicle.DriveTime(vehicle.Gun.Range));
                float walk=Laws.MarchTime(Profile.Roster[(int)Role.Line].Speed,way);
                best=Mathf.Max(best,exposed[i]*(TownPlan.Pay(ready+drive,ForecastLeft)-TownPlan.Pay(ready+walk,ForecastLeft))/TownPlan.FlagLife);
            }
            return best;
        }

        // Cover successive squads crossing and claiming blocks, counting each block's defenders at most once.
        internal static float GunCover(Faction issue,float light,int squads)
        {
            var team=Profile.Roster[(int)Role.IFV];
            var hull=team.VehicleFor(issue);
            if (!hull.Armored) return 0;
            float reach=Mathf.Min(Town.SearchRadius,hull.Optics.Reach(light));
            float hits=0;
            for (int i=0;i<Barrel.Count(team,issue);i++)
                hits+=Laws.Hits(new Barrel(team,issue,i,false),null,false,Town.SearchRadius);
            var line=Profile.Roster[(int)Role.Line];
            float seconds=squads*Laws.MarchTime(line.Speed,2*reach)+(squads-1)*Town.Seconds*reach/Town.SearchRadius;
            int blocks=Mathf.Min(Town.BlockCount,squads*Town.FrontBlocks);
            return Mathf.Min(blocks*Laws.Quarter,hits*Laws.LostPerHit*seconds);
        }

        // Jobs count whole vehicles. Set each class's unit once from the fixed roster.
        static float BestDaylightCover(Role role)
        {
            var team=Profile.Roster[(int)role];
            float best=0;
            for (int i=0;i<MatchRules.FactionCount;i++)
                best=Mathf.Max(best,CrossingCover(team,(Faction)i,1));
            return best;
        }

        static readonly float ifvCover=BestDaylightCover(Role.IFV), tankCover=BestDaylightCover(Role.Tank);

        internal static float GroundCover(Profile team,Faction issue,float light) =>
            CrossingCover(team,issue,light)/(team.Family==Role.IFV ? ifvCover : tankCover);

        // A crossing can be light or heavy armour. Average the public roster without assuming
        // which army is there. Our gun faces the road, so return fire meets our front plate.
        static float CrossingCover(Profile team,Faction issue,float light)
        {
            const float range=Town.SearchRadius;
            var hull=team.VehicleFor(issue);
            float reach=Mathf.Min(2*range,hull.Optics.Reach(light)*Laws.VehicleScale);
            float visible=reach/(2*range);
            var main=new Barrel(team,issue,0,false);
            float missileTime=float.PositiveInfinity;
            foreach (var mount in hull.Secondary)
            {
                if (mount.Weapon!=Weapon.Launcher || range>mount.Gun.Range) continue;
                missileTime=(Shot.MissileDuration(range,hull.MissileTicksAt150)+mount.Gun.SettleTicks)*Skirmish.Step;
                break;
            }

            float Against(Role role)
            {
                var target=Profile.Roster[(int)role];
                float share=0;
                for (int i=0;i<MatchRules.FactionCount;i++)
                {
                    var peer=target.VehicleFor((Faction)i);
                    float seconds=peer.DriveTime(reach);
                    var back=new Barrel(target,(Faction)i,0,false);
                    float incoming=Laws.Hits(back,hull,false,range)*
                        Shot.HullDamage(back.Kind,back.Caliber,back.Blast,team.Family,hull,true,false,range);
                    if (incoming>0) seconds=Mathf.Min(seconds,hull.Durability/incoming);
                    // One damaging hit can cover only the visible part of the crossing.
                    float hits=Shot.HullDamage(main.Kind,main.Caliber,main.Blast,role,peer,false,true,range)>0 ?
                        Laws.Hits(main,peer,true,range)*Mathf.Max(0,seconds-main.Gun.SettleTicks*Skirmish.Step) : 0;
                    if (missileTime<=seconds) hits=Mathf.Max(hits,LauncherSpec.Reliability);
                    share+=Mathf.Min(visible,hits);
                }
                return share/MatchRules.FactionCount;
            }
            return (Against(Role.IFV)+Against(Role.Tank))*.5f;
        }

        internal enum Lesson { None, Air, Armour, Artillery, Infantry }
        [LanLocal("Previous solo battle only. No war opening in network matches.")]
        internal Lesson Learned;
        internal static Role? Counter(Lesson lesson) => lesson switch
        {
            Lesson.Air=>Role.AirDefense, Lesson.Armour=>Role.AntiArmor,
            Lesson.Artillery=>Role.Specialist, Lesson.Infantry=>Role.Guard, _=>null
        };

        // A quote determines when the crew can help. The equipment determines what it can do.
        internal float PurchaseBid(Role role,float work,(int cost,int staff,bool mounted) offer,int depot,
            bool fleet=false,float extra=0,int squadWork=0) =>
            Bids(role,work,offer,depot,fleet,extra,squadWork).value;

        internal (float value,float escort) Bids(Role role,float work,(int cost,int staff,bool mounted) offer,int depot,
            bool fleet=false,float extra=0,int squadWork=0)
        {
            var unit=Profile.Roster[(int)role];
            var inbound=own.Inbound;
            if (fleet)
            {
                // Only faster trips bring extra recruits. Count those after the truck pays for itself.
                int next=inbound.Fleet+1;
                float gain=inbound.StoresPerSecond(next)-inbound.StoresPerSecond(inbound.Fleet);
                if (gain<=0) return default;
                float paid=TownPlan.Pay(offer.cost/gain,Mathf.Min(ForecastLeft,15*inbound.IntervalFor(1)));
                float trips=paid*(1f/inbound.IntervalFor(next)-1f/inbound.Interval);
                work*=trips*own.Draft/DeliverySchedule.FirstRecruits;
            }
            else if (unit.EscortsTown) work*=GroundCover(unit,own.Faction,map.SightShare(now));
            work+=extra;
            if (work<=0) return default;
            float seconds=own.SecondsFor(offer.cost,offer.staff)+
                (fleet ? Production.ConvoySeconds : Skirmish.Duration(role));
            float escort=towns.Count>0 && unit.EscortsTown ? EscortWork(role,own.Sites[depot].Position,seconds) : 0;
            work+=escort;
            if (offer.mounted) work+=squadWork;
            float value=work/seconds;
            float paired=Style==Habit.Voss ? value+Preference*escort/seconds : value;
            if (Learned!=Lesson.None && (Counter(Learned)==role || Learned==Lesson.Armour && role==Role.Tank ||
                Learned==Lesson.Infantry && role==Role.IFV))
                return (value*(1+Preference),paired*(1+Preference));
            return (value,paired);
        }

        // Count the posts and reported threats each new team could cover.
        // Subtract the work already covered, including teams on order.
        // Price stores and people in delivery time, plus time to muster.
        // A convoy truck competes on the extra squads its faster deliveries can fund.
        // Keep the winning order's stores and crew until it can leave, even across deliveries.
        (Role? role,int stores,int people,bool needsPad,(Role?,int,int) groundOrder,(Role? role,int stores,int people) squad,(Role? role,int stores,int people) answer) Purchase(int posts,int required,int casualties,int shortages,
            int sawArmor,bool sawAir,int depot,int funds,bool needsBuilder)
        {
            var inbound=own.Inbound;
            bool townMatch=towns.Count>0;
            int line=Count(Role.Line), guard=Count(Role.Guard), launchers=Count(Role.AntiArmor);
            int carriers=Count(own.LightTransport), tanks=Count(Role.Tank), fighting=Count(Role.IFV);
            Role? recruit=null;
            int price=0,crew=0;
            float best=0,ifvEscort=0,bestSquad=0,bestAnswer=0;
            // The squad worth most, or riflemen where none is worth anything by itself.
            (Role? role,int stores,int people) squad=default;
            // What answers a gun vehicle nobody can get at and can be paid for at once: the one worth most.
            var (gun,held)=ArmourToAnswer();
            (Role? role,int stores,int people) answer=default;
            if (own.Offers(Role.Line) && now>=purchaseAfter[(int)Role.Line])
            {
                var (stores,people,_)=own.RecruitOffer(Role.Line);
                squad=(Role.Line,stores,people);
            }
            // A driver never comes out in front of a gun.
            int quiet=ReinforcementBase(Profile.Roster[(int)Role.Hauler]);
            // The first helicopter has to bring its pad along, until somebody builds one.
            var field=Landing.NearestPad(own,home);
            bool needsPad=field==null, padComes=needsPad && own.Works.Exists(static w=>w.Plan.Pad && !w.Stalled);
            var pad=needsPad && !padComes ? Blueprint.Of(Works.Helipad) : null;
            // What the work is worth for every second until the unit stands there, or nothing if it cannot come.
            (float value,float escort) Worth(Role role,float work,bool fleet=false,float extra=0,int squadWork=0)
            {
                if (work<=0 && extra<=0 || !own.Offers(role) || now<purchaseAfter[(int)role]) return default;
                var unit=Profile.Roster[(int)role];
                if (!fleet && (Unarmoured(role) ? quiet : depot)<0) return default;
                if (!unit.Helicopter && !InTime(own.Sites[fleet ? 0 : Unarmoured(role) ? quiet : depot],
                    fleet ? Production.ConvoySeconds : Skirmish.Duration(role))) return default;
                var offer=own.RecruitOffer(role,fleet,own.CanMount(role));
                if (own.Sites[0].Lost && (funds<offer.cost || own.Personnel<offer.staff)) return default;
                if (unit.Helicopter && pad!=null) offer=(offer.cost+pad.Cost,offer.staff+pad.Staff,offer.mounted);
                var bid=Bids(role,work,offer,depot,fleet,extra,squadWork);
                // Affording riders adds an option. It cannot make the gun itself less desirable.
                if (!offer.mounted) return bid;
                var bare=Bids(role,work,own.RecruitOffer(role),depot,extra:extra);
                return (Mathf.Max(bid.value,bare.value),Mathf.Max(bid.escort,bare.escort));
            }
            void Consider(Role role,float work,bool fleet=false,float extra=0,int squadWork=0)
            {
                var (value,escort)=Worth(role,work,fleet,extra,squadWork);
                if (role is Role.Line or Role.Guard && value>bestSquad)
                {
                    bestSquad=value;
                    var (stores,people,_)=own.RecruitOffer(role);
                    squad=(role,stores,people);
                }
                if (gun!=null && !fleet && FightsTanks(Profile.Roster[(int)role]) && role!=Role.Apache && value>bestAnswer &&
                    own.RecruitOffer(role) is var quote && funds>=quote.cost && own.Personnel>=quote.staff &&
                    Reaches(role,quote.cost,quote.staff) is var due &&
                    // Launchers have it in their sights, and it has stood there longer than this one takes to come: they aren't enough.
                    (!held || gun.Seen-gun.Since>=due*Production.TicksPerSecond) &&
                    // A raid team only sets out for what will likely still stand there.
                    (role!=Role.Specialist || There(gun,due)>=.5f))
                {
                    bestAnswer=value;
                    answer=(role,quote.cost,quote.staff);
                }
                // Only decide between two legal escorts. Other jobs compete against the original best bid.
                bool pair=role==Role.Tank && recruit==Role.IFV;
                bool wins=pair ? escort>ifvEscort : value>best;
                best=Mathf.Max(best,value);
                if (!wins) return;
                if (role==Role.IFV) ifvEscort=escort;
                recruit=fleet ? null : role;
                (price,crew,_)=own.RecruitOffer(role,fleet,own.CanMount(role));
            }

            // Cover the last battle's threat once, before waiting for a new sighting. Pay the ordinary quote.
            if (Counter(Learned) is Role counter && own.Serials[(int)counter]==0 && Count(counter)==0 &&
                Worth(counter,Town.FrontBlocks).value>0)
            {
                var offer=own.RecruitOffer(counter);
                return (counter,offer.cost,offer.staff,false,default,squad,default);
            }

            // Cover each stop, the home guard and the assault, or every town if there are more.
            // An empty post needs a holder and relief. A team hunting a vehicle cannot hold its block.
            int front=Mathf.Max(stops.Length+2,towns.Count);
            int hunting=Mathf.Min(launchers,sawArmor);
            // Each secured stop ties up another squad behind the advance.
            int open=Mathf.Max(0,Mathf.Max(front+Secured,required+hunting)-posts);
            int advance=Mathf.Min(front,posts);
            // A tank at the repair clears nobody's way.
            // A raid team brings two launchers and one air missile, half of what the teams made for it have.
            int raids=Count(Role.Specialist), armourGap=Mathf.Max(0,sawArmor-launchers-tanks-raids);
            // Until we can deploy at the front, vehicle crews need escorts for the approach.
            int escorts=depot==0 ? Mathf.Min(open,fighting+tanks) : 0;
            int foot=2*open+Mathf.Max(0,front-posts)+escorts;
            int rifleWork=foot+Mathf.Max(0,2-line)*front+Mathf.Max(0,2+guard-line);
            Consider(Role.Line,rifleWork);
            Consider(Role.Guard,foot+line-2*guard);
            // The first launcher covers an unseen opening vehicle. After that, cover only reported gaps.
            int launcherWork=foot+(townMatch ? (advance+1)/(launchers+1) : 0)-3*launchers+armourGap*(open+3*front);
            bool firstLauncher=launchers==0 && own.Serials[(int)Role.AntiArmor]==0;
            if (armourGap>0 || firstLauncher) Consider(Role.AntiArmor,launcherWork);

            bool staffed=posts>=front;
            bool supported=staffed && armourGap==0 && (tanks>0 || fighting>0 && sawArmor==0);
            int approaches=0,houses=0;
            foreach (var view in views)
            {
                if (view.Seen.approach.HasValue) ++approaches;
                if (view.Seen.house!=null) ++houses;
            }
            // Only trucks promise seats every trip. An escort stays where the fighting is.
            int trucks=Count(Role.Hauler);
            int walking=townMatch ? Mathf.Max(0,Mathf.Min(front-1,posts)-2*trucks) : 0;
            int rideWork=3*walking;
            // The first gun can cover relief. Only a mounted order brings the relief too.
            bool firstGun=walking>0 && trucks>0 && carriers+fighting==0 && armourGap==0 && now>=purchaseAfter[(int)Role.IFV];
            int escorted=firstGun && own.CanMount(Role.IFV) ? rideWork : 0;
            // A carrier covers the approach. A cannon also covers the assault and the blocks beyond the flag.
            // Against reported armour, shift that work from the IFV to the tank.
            // On the way to a headquarters the first cannon opens every stop for the squads that attack it, whatever roof guns
            // drive along. So does the first tank, also after an IFV, and whoever replaces the last one lost.
            int breach=townMatch ? 0 : stops.Length*advance;
            int guns=Mathf.Min(advance,picture.Threats.Count);
            int support=2*advance+Mathf.Min(required,advance);
            // A roof gun can escort relief through a watched street and fire on a diving drone.
            bool drones=activeGuns.Exists(static g=>g.current && !g.seen.ByEar && g.seen.Stats.PilotsDrone);
            // Value all three support jobs after the work still waiting for infantry.
            int spare=Mathf.Max(0,support-foot);
            int roofWork=supported && carriers==0 && fieldShortages==0 && (approaches>0 || drones) ? spare : 0;
            int screen=carriers==0 && HasScoutReport(now) ? spare : 0;
            Consider(own.LightTransport,advance+(townMatch ? roofWork-fighting : 0)-front*carriers,extra:screen);
            int escortWork=support-2*(carriers+sawArmor)-3*front*fighting+(fighting+tanks==0 ? breach : 0);
            // Allow for one unseen crossing. Further relief needs a reported approach.
            float cover=firstGun ? GunCover(own.Faction,map.SightShare(now),Mathf.Min(walking,1+approaches)) : 0;
            // A cannon covers less sky than a missile, by the area each reaches.
            float share=Profile.Roster[(int)Role.IFV].DirectRange/Profile.Roster[(int)Role.AirDefense].DirectRange;
            float roof=share*share, sky=SkyWork(foot+3*front,fighting*roof+raids*.5f);
            Consider(Role.IFV,fighting==0 ? Mathf.Max(0,escortWork) : escortWork,
                extra:cover+roof*sky,squadWork:rifleWork+escorted);
            // Two people with a missile cover the same sky.
            Consider(Role.AirDefense,sky);
            int foes=townMatch ? 0 : picture.Heavy.Tanks(desk);
            int tankWork=support+2*guns-5*front*Mathf.Max(0,tanks-foes);
            Consider(Role.Tank,tankWork+(tanks==0 ? breach : 0));
            // A marksman relieves an established line. A raid team can take the reported house.
            if (!townMatch)
                foreach (var seen in picture.Contacts.Values)
                {
                    var contact=picture.Latest(seen);
                    if (!contact.Stats.Human) continue;
                    var task=Job(contact,now);
                    if (task==FireJob.House) houses=1;
                    else if (task==FireJob.Open) approaches=1;
                }
            if (Count(Role.Sniper)==0 && approaches>0) Consider(Role.Sniper,guard+approaches);
            // It holds ground like any squad, and takes on the held house, the reported gun, armour or aircraft as well.
            // A second team only for as much work again.
            // What will likely still stand there once it is ready and has walked up is its own work, however many others watch the roads.
            // A single report doesn't say whether it has stopped.
            int standing=0;
            var raiders=Profile.Roster[(int)Role.Specialist];
            foreach (var t in picture.Heavy.Seen)
                if (t.Seen>t.Since && There(t,Skirmish.Duration(Role.Specialist)+Laws.MarchTime(raiders.Speed,Vector2.Distance(own.Depot.Position,t.At)))>=.5f) ++standing;
            if (houses+standing+guns>0 || sawAir)
                Consider(Role.Specialist,foot+advance+houses+guns+Mathf.Max(0,standing-raids)*(open+3*front)+(sawAir ? .5f*sky : 0)-3*front*raids);
            fireRequest=Requested(now,out var request) ? request : null;
            float Fire(Role gun,float effect)
            {
                if (Profile.Roster[(int)gun].FootMortar) return support*effect/(1+effect);
                if (Profile.TankHunter(gun)) return sawArmor>0 ? advance+guns : 0;
                return (support+advance*houses)*effect;
            }

            // A headquarters is always held, so a mortar crew has its target there before anyone has seen it.
            if (!townMatch && Count(Role.Mortar)==0) Consider(Role.Mortar,Fire(Role.Mortar,Laws.Quarter));
            // A scout can keep renewing a fix while the crew musters. Bid for the exposed advance,
            // but leave the gun idle until an actual report passes the ordinary mission checks.
            if (townMatch && Fought && Count(Role.Mortar)==0 && desk.Units.Exists(g=>g.Scouting && Heard(g)))
            {
                float exposed=ScoutWork(0,out int watch);
                if (watch>=0) Consider(Role.Mortar,exposed*views[watch].Against/(1+views[watch].Against));
            }
            // A stalled advance still needs eyes on reported guns. Price the better of the two jobs once.
            int crews=Count(Role.Drone);
            float scouting=townMatch && !firstLauncher && fieldShortages==0 && fieldPatients==0
                ? ScoutWork(crews,out _,depot) : 0;
            Consider(Role.Drone,Mathf.Max(guns-front*crews,scouting));
            Consider(Role.Scout,advance/2-front*Count(Role.Scout));
            int engineers=Count(Role.Engineer);
            int barrier=engineers==0 && traffic is Sighting lane && Covered(lane.Position,null) &&
                !picture.UnderGuns(lane.Position) && own.Serials[(int)Role.Engineer]==0 ? spare : 0;
            Consider(Role.Engineer,advance/2-front*engineers,extra:barrier);

            Consider(Role.Hauler,rideWork-escorted+Mathf.Clamp(front*(fieldShortages-trucks)+shortages,0,front));
            Consider(Role.Medic,.5f*(Mathf.Min(advance,fieldPatients+casualties)-3*Count(Role.Medic)));
            Consider(Role.Ambulance,Mathf.Min(advance,front*fieldPatients)-front*Count(Role.Ambulance));
            if (needsBuilder) Consider(Role.Mole,own.Count);

            if (!own.Sites[0].Lost && own.PlannedFleet==inbound.Fleet)
                Consider(Role.Hauler,advance,fleet:true);

            // A new pad competes with its first flight. Leave the convoy and capture squads funded.
            var groundOrder=(recruit,price,crew);
            bool flight=false;
            if (Count(Role.Apache)+Count(Role.BlackHawk)==0)
            {
                bool missiles=Profile.Roster[(int)Role.Apache].VehicleFor(own.Faction).MissilesOnly;
                int prey=Mathf.Min(advance,Prey(missiles));
                if (!missiles || sawArmor>0) prey=Mathf.Max(prey,guns);
                bool strike=prey>0 || sawArmor>0;
                // Extra armour is a target for the funded flight. Don't spend its stores on a separate strike.
                bool first=needsPad ? padComes :
                    own.QueueDepth(field)==0 && own.Serials[(int)Role.Apache]==0;
                if (first && strike && !needsBuilder && ForecastLeft>Skirmish.Duration(Role.Apache) && Worth(Role.Apache,support).value>0)
                {
                    var (cost,staff,_)=own.RecruitOffer(Role.Apache);
                    if (funds>=cost && own.Personnel>=staff) return (Role.Apache,cost,staff,needsPad,groundOrder,squad,default);
                }
                bool padAvailable=needsPad ? !own.Sites[0].Lost && (!Ready(Works.Helipad) || first) &&
                    !needsBuilder : own.QueueDepth(field)==0;
                // It saves for one as for a tank: whatever is worth more meanwhile still comes first.
                bool InTime(Role role) => ForecastLeft>Skirmish.Duration(role)+(needsPad ? StandsIn(Works.Helipad,PadSite) : 0)+
                    own.SecondsFor(Mathf.Max(0,own.UnitCost(role)+(pad?.Cost ?? 0)-funds),
                        Mathf.Max(0,own.UnitPersonnel(role)+(pad?.Staff ?? 0)-own.Personnel));
                if (padAvailable && strike && InTime(Role.Apache))
                {
                    // It opens the way past his tank as another tank of ours would.
                    Consider(Role.Apache,support*(1+prey)+(foes>0 ? breach : 0));
                    flight=funds>=own.UnitCost(Role.Apache)+(pad?.Cost ?? 0) && own.Personnel>=own.UnitPersonnel(Role.Apache)+(pad?.Staff ?? 0);
                }
                // Only buy a lift for a real departure from headquarters.
                // A raid team with something to hit is one, wherever it stands now: the way there is most of its work.
                int flights=raids>0 && standing>0 ? open+3*front : 0;
                if (padAvailable && InTime(Role.BlackHawk) && (flights>0 || walking>0 &&
                    own.Queue.Exists(job=>job.Source==own.Sites[0] && !job.Fleet && job.Stats.CanCapture)))
                    Consider(Role.BlackHawk,support+foot+flights);
            }
            // His tank beats ours as often as ours beats his. An assault on a headquarters needs one more than he has, unless
            // the stores for a gunship are in hand to go after it.
            if (tanks>0 && tanks<=foes && !flight) Consider(Role.Tank,tankWork+breach);
            // Only uncommitted stores can pay for a one-off strike.
            if (SupportOffer(depot,funds,price,(gun,effect)=>Worth(gun,Fire(gun,effect)).value>best) is (Role heavy,var hits))
                Consider(heavy,Fire(heavy,hits));
            // Whatever he saves for may be the better answer and still be there first, as a gunship is once its price is nearly in.
            if (answer.role is Role sent && recruit is Role wanted && FightsTanks(Profile.Roster[(int)wanted]) &&
                Reaches(wanted,price,crew)<=Reaches(sent,answer.stores,answer.people)) answer=default;
            return (recruit,price,crew,needsPad && recruit is Role.Apache or Role.BlackHawk,groundOrder,squad,answer);

            // Seconds until one ordered now stands before that gun.
            float Reaches(Role role,int stores,int people)
            {
                var unit=Profile.Roster[(int)role];
                bool brings=unit.Helicopter && pad!=null;
                var from=!unit.Helicopter ? own.Sites[Mathf.Max(0,depot)].Position : field?.Position ?? PadSite;
                return own.SecondsFor(Mathf.Max(0,stores+(brings ? pad.Cost : 0)-funds),Mathf.Max(0,people+(brings ? pad.Staff : 0)-own.Personnel))+
                    Skirmish.Duration(role)+(unit.Helicopter && needsPad ? StandsIn(Works.Helipad,PadSite) : 0)+
                    (unit.Human ? Laws.MarchTime(unit.Speed,Vector2.Distance(from,gun.At)) : DriveTime(unit.VehicleFor(own.Faction),from,gun.At));
            }
        }
    }
}
