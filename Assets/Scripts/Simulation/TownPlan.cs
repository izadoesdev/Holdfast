using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        // Which squad goes to which town. The whole army has one plan: of all plans the one that brings the most points
        // until the match is over. Staying is a choice like any other, it only costs no way.
        internal sealed class TownPlan
        {
            // A squad's place in the plan. One still in training has a place as well, so nobody else hurries there for it.
            internal sealed class Place
            {
                internal Group Squad;
                // Where the plan has it, and where it stood or was bound for before.
                internal int Town, Start;
                // Vehicles add to the strength of a town, but only a squad holds a quarter of it.
                internal bool Fixed, Holds, Launcher;
                internal float Men;
                // Seconds until it is there, for every town, and the seconds of pay left from then on.
                internal float[] At, Pay;
            }

            // Seconds a flag between the yards flies on average before it falls (96 games, both maps).
            internal const float FlagLife=770;
            // What one squad brings in ten minutes where it takes two, while it waits for a truck to close the ring round
            // the town: .36 to .43 of the pay (80 games, both maps).
            const float RingOpenPay=.4f;
            // Of the men sent to a town so many tell from the minute they should be there. Where somebody of theirs is known to
            // be, half of them arrive (213 trips in 96 games). Elsewhere half are sent on somewhere else before (714 trips).
            internal const float GetThere=.5f;
            // How far the lead wanders from what the flags promise, in points per root second (64 games, both maps).
            const float LeadSpread=25;

            readonly TownView[] views;
            readonly int alliance, rear, middle;
            // The town where one of their vehicles was reported.
            int vehicle=-1;
            internal readonly List<Place> Army=new();
            readonly List<Place> idle=new();
            readonly List<(Place squad,int from)> party=new(), chosen=new();
            // Seconds until the match is over, and the seconds of pay one flag still brings.
            float left, whole;
            // How many alliances are against us. What one of them loses puts us ahead of that one only.
            int rivals=1;
            // What a point squared of uncertainty is worth: something to whoever is behind, less than nothing to whoever leads.
            float nerve;
#if UNITY_EDITOR
            internal int Preferred=-1;
#endif

            // `rear` is the town by our own yard, `middle` the one both armies reach first.
            internal TownPlan(TownView[] views,int alliance,int rear,int middle)
            {
                this.views=views;
                this.alliance=alliance;
                this.rear=rear;
                this.middle=middle;
            }

            internal void Begin(int rivals,float left,int vehicle)
            {
                idle.AddRange(Army);
                Army.Clear();
                foreach (var view in views) view.Arrivals.Clear();
                this.rivals=rivals;
                this.left=left;
                this.vehicle=vehicle;
                whole=Pay(0,left);
            }

            internal Place Enlist(Group g,int town,bool settled,float men,bool holds,bool launcher)
            {
                var place=idle.Count>0 ? idle[^1] : new Place { At=new float[views.Length], Pay=new float[views.Length] };
                if (idle.Count>0) idle.RemoveAt(idle.Count-1);
                (place.Squad,place.Town,place.Start,place.Fixed,place.Men,place.Holds)=(g,town,town,settled,men,holds);
                place.Launcher=launcher;
                Army.Add(place);
                return place;
            }

            // It could be at this town in so many seconds.
            internal void Reach(Place place,int i,float at)
            {
                place.At[i]=at;
                place.Pay[i]=Pay(at,left);
                var arrivals=views[i].Arrivals;
                int k=arrivals.Count;
                while (k>0 && arrivals[k-1].At[i]>at) --k;
                arrivals.Insert(k,place);
            }

            // Settles who goes where. `lead` is how many points we are in front.
            internal void Settle(float lead,bool opening,int target)
            {
                // Only Town Control pays points to weigh. Where there is one goal, whoever is free belongs there.
                if (views.Length==1)
                {
                    foreach (var p in Army) if (!p.Fixed && !float.IsInfinity(p.At[0])) p.Town=0;
                    return;
                }
                // The plan is for the best chance to be in front at the end, and that is the expected lead over its spread
                // (Skinner 2011, eq. 4 and 5; Stern 1994 for the spread).
                nerve=0;
                float expected=lead;
                for (int i=0;i<views.Length;i++) expected+=Worth(i);
                nerve=Mathf.Max(0,-expected)/(2*LeadSpread*LeadSpread*Mathf.Max(60,left));
                if (opening && (rivals==1 || target>=0)) OpeningPatrol(target>=0 ? target : middle);
                if (Army.Exists(p => !p.Fixed)) Assign();
            }

            // The squad this vehicle comes in with: the first on its way to the town, as long as the vehicle would be there
            // before it even if it set out with the next order, not this one. Nobody waits for a squad still to be bought.
            internal Group Awaits(Group g,int i)
            {
                float mine=(Army.Find(p=>p.Squad==g)?.At[i] ?? 0)+OrderGap(g)/(float)Production.TicksPerSecond;
                return views[i].Arrivals.Find(p=>p.Holds && p.Town==i) is { } first && first.At[i]>mine ? first.Squad : null;
            }

            internal int Of(Group g) => Army.Find(p=>p.Squad==g)?.Town ?? -1;

            // What another gun changes in a town with so many men of ours, in points a second.
            internal float GunWorth(int i,float men) =>
                Rate(i,Flags(i,Town.BlockCount,men,Laws.GunVehicle))-Rate(i,Flags(i,Town.BlockCount,men,0));

            // How much of its pay a town brings with that many quarters of ours. The yard closes the ring round its own town.
            float Share(int i,int posts) => posts>=(i==rear ? views[i].Needed : views[i].Report.Required(alliance)) ? 1 :
                posts>0 ? RingOpenPay : 0;

            // Seconds of pay from then until the match is over. The longer a flag flies, the likelier it has fallen since.
            internal static float Pay(float from,float left) => FlagLife*Mathf.Max(0,BattleMath.Exp(-from/FlagLife)-BattleMath.Exp(-left/FlagLife));

            // How likely each side's flag flies. A vehicle by itself keeps nobody out of a house.
            (float ours,float theirs) Flags(int i,int posts,float men,float guns)
            {
                if (posts>0) men+=guns;
                return (Share(i,posts)*views[i].Chance(men),views[i].Chance(men,theirs:true));
            }

            // Points a second, ours less theirs.
            float Rate(int i,(float ours,float theirs) flags)
            {
                float rate=flags.ours-flags.theirs/rivals;
#if UNITY_EDITOR
                if (i==Preferred) rate*=2;
#endif
                return rate;
            }

            // Points the town brings us less what it brings them, from now to the end, as its squads come in one by one.
            float Worth(int i,bool onArrival=false)
            {
                float points=0, pay=whole, men=0, guns=0, exposed=0;
                int posts=0;
                foreach (var p in views[i].Arrivals)
                {
                    if (p.Town!=i)
                    {
                        // Whoever leaves while one of theirs is about is shot at as much as whoever comes.
                        if (p.At[i]<=0 && !views[i].Empty) exposed+=p.Men;
                        continue;
                    }
                    if (pay!=p.Pay[i]) points+=(pay-p.Pay[i])*Rate(i,Flags(i,posts,men,guns));
                    pay=p.Pay[i];
                    if (p.At[i]>0) exposed+=p.Men;
                    if (!p.Holds) { guns+=p.Men; continue; }
                    men+=p.At[i]>0 && !onArrival ? GetThere*p.Men : p.Men;
                    // It answers the vehicle that was reported there as one of ours would.
                    if (p.Launcher && i==vehicle) guns+=Laws.GunVehicle;
                    if (posts<Town.BlockCount) ++posts;
                }
                var (ours,theirs)=Flags(i,posts,men,guns);
                points+=pay*Rate(i,(ours,theirs));
                points+=nerve*pay*pay*(ours+theirs/(rivals*rivals)-(ours-theirs/rivals)*(ours-theirs/rivals));
                // People are what an army is short of. A squad holds one quarter and two quarters bring a point a second:
                // whoever falls costs his side that until the end.
                float strength=posts>0 ? men+guns : men, man=whole/(Town.FrontBlocks*DeliverySchedule.FirstRecruits);
                return points+man*((strength>0 ? views[i].Chance(strength)*views[i].Known/rivals : 0)-theirs*exposed);
            }

            // Points gained per second to get a patrol onto the flag and take it. Worth includes the gun’s own road time.
            internal int OpeningTarget(int previous,uint draw,int crossing,Habit style)
            {
                int squads=0;
                foreach (var p in Army)
                {
                    if (p.Start>=0) return -1;
                    if (p.Holds && !p.Fixed && p.Squad!=null) ++squads;
                }
                if (middle<0 || squads==0) return -1;
                int best=-1;
                float gain=0;
                for (int i=0;i<views.Length;i++)
                {
                    if (i==previous || i==rear && rivals==1 && squads>=Town.FrontBlocks || !CanOpen(i)) continue;
                    int needed=Mathf.Min(squads,PatrolSize(i));
                    float before=Worth(i);
                    float arrival=0;
                    int foot=0;
                    foreach (var p in views[i].Arrivals)
                    {
                        if (p.Fixed || p.Squad==null || p.Holds && foot==needed || float.IsInfinity(p.At[i])) continue;
                        p.Town=i;
                        if (p.Holds && ++foot==needed) arrival=p.At[i];
                    }
                    // A one-order sortie is judged on arrival. A sustained push must allow for reinforcements diverted en route.
                    float more=(Worth(i,onArrival:rivals>1)-before)/(arrival+Town.Seconds);
                    foreach (var p in Army) p.Town=p.Start;
                    if (foot<needed || more<=0) continue;
                    // If the gun covers a flank, send the patrol up the middle when it can take the flag.
                    if (crossing>=0 && crossing!=middle && i==middle) return i;
                    // A sustained pair still earns one squad's share if the second is delayed. A sortie can lose the whole gain.
                    if (views[i].Report.Seen!=Town.AllBlocks)
                    {
                        float share=rivals==1 && needed>1 ? RingOpenPay : 0;
                        more*=Mathf.Lerp(1,share,Dice.Roll(ref draw));
                    }
                    if (style==Habit.Vale && i==middle) more+=more*Preference;
                    if (more>gain) (best,gain)=(i,more);
                }
                return best;
            }

            // Never plan a march the patrol would refuse because it leaves a threat behind.
            bool CanOpen(int target)
            {
                foreach (var view in views) if (view.Exposed<views[target].Exposed && !view.Empty) return false;
                return true;
            }

            // A guard under the yard's protection can leave the other squad free.
            int PatrolSize(int i) => i==rear ? views[i].Needed : Town.FrontBlocks;

            void OpeningPatrol(int target)
            {
                if (target<0 || !CanOpen(target)) return;
                int pair=0, needed=PatrolSize(target);
                foreach (var p in Army) if (p.Holds && p.Fixed && p.Town==target) ++pair;
                foreach (var p in Army) if (p.Holds && !p.Fixed && p.Town==target && ++pair<=needed) p.Fixed=true;
                for (;pair<needed;pair++)
                {
                    int next=Least<float>(Army.Count,i=>Army[i] is { Holds:true, Fixed:false, Town:<0 } p && !float.IsInfinity(p.At[target]) ? p.At[target] : null);
                    if (next<0) return;
                    (Army[next].Town,Army[next].Fixed)=(target,true);
                }
            }

            // The squads that gain the most between them go first, as many together as gain the most for each of them.
            void Assign()
            {
                System.Span<float> worth=stackalloc float[views.Length], trial=stackalloc float[views.Length];
                while (true)
                {
                    for (int i=0;i<views.Length;i++) worth[i]=Worth(i);
                    // Less than a point is not worth an order.
                    float best=1;
                    int goal=-1;
                    for (int i=0;i<views.Length;i++)
                    {
                        worth.CopyTo(trial);
                        party.Clear();
                        float gain=0;
                        // One for every quarter, and a vehicle.
                        while (party.Count<=Town.BlockCount && Next(i,trial,ref gain) is Place next)
                        {
                            int from=next.Town;
                            party.Add((next,from));
                            next.Town=i;
                            trial[i]=Worth(i);
                            if (from>=0) trial[from]=Worth(from);
                            if (gain/party.Count<=best) continue;
                            best=gain/party.Count;
                            goal=i;
                            chosen.Clear();
                            chosen.AddRange(party);
                        }
                        foreach (var (squad,from) in party) squad.Town=from;
                    }
                    if (goal<0 && !Swap(worth)) return;
                    if (goal>=0) foreach (var (squad,_) in chosen) squad.Town=goal;
                }
            }

            // Whether a quiet town of ours has nobody in it once this squad is gone. Relief on the road holds nothing yet: a flag
            // left alone is gone in Town.Grace, and most rides take longer.
            bool Deserts(Place p,int town) => town>=0 && p.Holds && p.At[town]<=0 && views[town].Empty &&
                views[town].Report.SecureFor(alliance) && !views[town].Arrivals.Exists(q=>q.Holds && q.Town==town && q.At[town]<=0);

            // Whoever gains the most by going to this town as well. Of two equals the one who came last.
            Place Next(int i,System.Span<float> worth,ref float gain)
            {
                Place pick=null;
                float most=float.NegativeInfinity;
                foreach (var p in Army)
                {
                    if (p.Fixed || p.Town==i || float.IsInfinity(p.At[i])) continue;
                    int from=p.Town;
                    p.Town=i;
                    bool deserts=Deserts(p,from);
                    float more=Worth(i)-worth[i]+(from>=0 ? Worth(from)-worth[from] : 0);
                    p.Town=from;
                    if (deserts || more<most) continue;
                    most=more;
                    pick=p;
                }
                if (pick!=null) gain+=most;
                return pick;
            }

            // Two squads change places if that brings more, or one takes the place of another that has nothing to do.
            bool Swap(System.Span<float> worth)
            {
                float best=1;
                Place first=null, second=null;
                for (int k=0;k<Army.Count;k++)
                for (int j=k+1;j<Army.Count;j++)
                {
                    var a=Army[k];
                    var b=Army[j];
                    if (a.Fixed || b.Fixed || a.Town==b.Town ||
                        a.Town>=0 && float.IsInfinity(b.At[a.Town]) || b.Town>=0 && float.IsInfinity(a.At[b.Town])) continue;
                    (a.Town,b.Town)=(b.Town,a.Town);
                    float more=0;
                    if (a.Town>=0) more+=Worth(a.Town)-worth[a.Town];
                    if (b.Town>=0) more+=Worth(b.Town)-worth[b.Town];
                    if (Deserts(a,b.Town) || Deserts(b,a.Town)) more=0;
                    (a.Town,b.Town)=(b.Town,a.Town);
                    if (more<=best) continue;
                    best=more;
                    first=a;
                    second=b;
                }
                if (first==null) return false;
                (first.Town,second.Town)=(second.Town,first.Town);
                return true;
            }
        }

        // On the first review this holds the previous battle’s objective. Thereafter it holds this patrol’s.
        internal int OpeningTown=-1;
        readonly TownPlan townPlan;
        // Who has his post for this decision, and who gives his up.
        readonly Dictionary<Group,(int town,int block)> placed=new();
        readonly List<Group> leaving=new();

        void Enlist(Group g,int town,bool settled,Vector2 from,float wait,Profile who,float men,bool holds=true,Group ride=null)
        {
            var place=townPlan.Enlist(g,town,settled,men,holds,g!=null && LauncherReady(g));
            int failed=g==null ? -1 : FailedTown(g).index;
            for (int i=0;i<towns.Count;i++)
                townPlan.Reach(place,i,i==failed || g?.Vehicle!=null && picture.Outgunned(g,towns[i]) ? float.PositiveInfinity :
                    g!=null && towns[i].Contains(g.Position) ? 0 :
                    (i==town ? 0 : wait)+Journey(g,from,towns[i].Center,who,ride));
        }

        // On foot, in the truck it has a seat in, or with one that stands by.
        float Journey(Group g,Vector2 from,Vector2 to,Profile who,Group ride)
        {
            if (ride!=null) return DriveTime(ride,from,to);
            float way=Vector2.Distance(from,to), time=Laws.MarchTime(who.Speed,way,g?.Tired ?? 0);
            if (g==null) return time;
            if (SeatOf(g) is { } lift) return RideTime(from,lift.Who,to,PassengerCount(lift));
            if (!FitToRide(g) || g.Riding!=null) return time;
            foreach (var v in desk.Units)
                if (v.Seats>=Mathf.Max(1,g.Present)) time=Mathf.Min(time,PickupTime(g,from,v,to));
            return time;
        }

        // The town a squad stands in or is bound for.
        int TownOf(Group g)
        {
            int town=g.EnRoute ? IncomingTown(g) : -1;
            var at=g.EnRoute ? g.Destination : g.Position;
            for (int i=0;i<towns.Count && town<0;i++) if (towns[i].Contains(at)) town=i;
            return town>=0 ? town : IncomingTown(g);
        }

        // In a fight, or going into a house.
        bool Tied(Group g) => !CanRelieve(g,now) || g.Entry.Active || Engaged(g);

        // Whoever the plan may send elsewhere: on guard where nobody disturbs him, or not yet where he was sent.
        bool Movable(Group g,int town) => !Tied(g) && !Riding(g) && g.Riding==null && g.AllowsDispatch &&
            (g.EnRoute || g.Pending ? town<0 || !towns[town].Contains(g.Position) : !g.Posted || StalledEntry(g) || ReportedTask(g,out _));

        // Nobody gets orders by the second. So many ticks lie between two of them.
        static int OrderGap(Group g) => !g.Stats.CanCapture ? 500 : g.EnRoute ? 300 : 200;
        // A gun asked to engage may find no firing position. Only dispatch advances Issued.
        bool OrderDue(Group g) => CanTask(g,OrderGap(g),false) ||
            g.Stats.DirectArmor && !g.EnRoute && g.AllowsDispatch && Notes(g).Last is { } last &&
            last.tick<now && last.serial>g.Issued;
        float Wait(Group g) => OrderDue(g) || Notes(g).Last is not { } last ? 0 :
            (last.tick+OrderGap(g)-now)/(float)Production.TicksPerSecond;

        bool Advancing(Group g,int town)
        {
            if (!g.EnRoute || g.Pending || Incoming(g) is not { } trip || trip.town!=town ||
                FailedMove(g).HasValue || g.Reports[g.LeaderSlot].HeldUp) return false;
            float left=(g.Position-trip.point).sqrMagnitude;
            if (left<trip.remaining)
            {
                (trip.remaining,trip.progressAt)=(left,g.ReportedAt);
                Notes(g).Last=trip;
            }
            return g.ReportedAt-trip.progressAt<Patience;
        }

        void PlanTowns(int crossing)
        {
            int rivals=0;
            // An alliance goes by the side of its first army.
            for (int i=0;i<layout.Armies;i++)
                if (Enemy(i) && layout.Alliance(MatchRules.SideAt(i))==MatchRules.SideAt(i)) ++rivals;
            townPlan.Begin(Mathf.Max(1,rivals),ForecastLeft,reportedTown);
            if (desk.Ally!=null)
                for (int i=0;i<towns.Count;i++)
                {
                    if (!Quiet(i) || !views[i].Report.SecureFor(own.Alliance)) continue;
                    foreach (var ally in desk.Ally.Units)
                    {
                        int block=AlliedPost(ally,towns[i],now);
                        if (block<0 || (views[i].Taken & 1<<block)!=0) continue;
                        if (desk.Units.Exists(g=>KeepsPost(g,ally,towns[i],block,now))) continue;
                        views[i].Taken|=1<<block;
                        townPlan.Reach(townPlan.Enlist(ally,i,true,Men(ally),true,ally.ArmedLauncher),i,0);
                    }
                }
            // A recruit can take a post only after reporting for duty.
            foreach (var g in desk.Units)
            {
                if (!g.Stats.CanCapture || !g.Ready || g.Party>=0) continue;
                bool posted=placed.TryGetValue(g,out var post), aboard=MountedArrival(g);
                if (!posted && !aboard && !available.Contains(g)) continue;
                int town=posted ? post.town : TownOf(g);
                bool movable=aboard || (!posted || g.Pending) && Movable(g,town);
                if (movable && town>=0 && FailedTown(g).index==town) town=-1;
                // Let the opening guard finish its march while the patrol rides, and whoever is about to go in.
                if (movable && town>=0 && Advancing(g,town) && towns[town].Owner!=own.Alliance &&
                    (g.OrderedAt==1 || AtTownEdge(g.Position,town))) movable=false;
                if (town>=0 || movable) Enlist(g,town,!movable,Departure(g),Wait(g),g.Stats,Men(g),ride:aboard ? g.Riding : null);
            }
            foreach (var g in armour)
            {
                int town=SupportingTown(g);
                // An arrival report doesn't release the gun while it still covers a squad at an unsecured flag.
                bool covering=town>=0 && towns[town].Contains(g.Position) && views[town].Arrivals.Exists(p=>p.Holds && p.Town==town);
                bool settled=g.Pending || town>=0 && (g.EnRoute || Screening(g,town)) || covering || Engaged(g) || !g.AllowsDispatch;
                if (g.Pending) for (int i=0;i<towns.Count;i++) if (towns[i].BlockAt(g.Destination)>=0) town=i;
                for (int i=0;i<towns.Count && town<0;i++)
                    if ((g.Position-towns[i].Center).sqrMagnitude<Town.SearchRadius*Town.SearchRadius) town=i;
                if (town>=0 || !settled) Enlist(g,town,settled,g.Position,Wait(g),g.Stats,Laws.GunVehicle,holds:false,ride:g);
            }
            if (now==1 && towns.Count>1)
                OpeningTown=townPlan.OpeningTarget(OpeningTown,Skirmish.Lot(seed,home),crossing,Style);
            townPlan.Settle(Lead,now==1 || rivals==1 && now<600*Production.TicksPerSecond,OpeningTown);
        }

        // The town the fight is about: where another gun would change the odds the most. None while nobody of theirs is known.
        int Front() => Least<float>(towns.Count,i=>
        {
            if (views[i].Empty) return null;
            float men=0;
            foreach (var g in desk.Units)
                if (g.Stats.CanCapture && g.Ready && TownOf(g)==i)
                    men+=Men(g)*(towns[i].Contains(g.Position) ? 1 : Laws.OnTheWay);
            return men>0 && townPlan.GunWorth(i,men) is >0 and var more ? -more : null;
        });

        // Fit to hold a block, and not on its way to a medic or for ammunition.
        bool Holding(Group g) => g.Reports.Length-g.Wounded-g.Dead>=Town.MinimumGuard && !Notes(g).Recovering.HasValue;

        // Fewer blocks than a town of ours or one we are sending to needs, and not enough squads there, on the road or on order
        // to make up for it. One that still has to get there counts for what the plan gives it.
        bool ShortOfSquads()
        {
            float missing=0;
            for (int i=0;i<towns.Count;i++)
            {
                float there=0, coming=0;
                foreach (var g in desk.Units)
                    if (g.Stats.CanCapture && g.Ready && Holding(g) && TownOf(g)==i)
                        if (towns[i].Contains(g.Position)) ++there; else coming+=TownPlan.GetThere;
                if (there+coming==0 && towns[i].Owner!=own.Alliance) continue;
                missing+=Mathf.Max(0,views[i].Needed-Mathf.Max(there,views[i].Report.Held(own.Alliance))-coming);
            }
            foreach (var job in own.Queue) if (job.Stats.CanCapture || job.Mounted) missing-=TownPlan.GetThere;
            return missing>0;
        }

        // The town being fought over, or else the one furthest forward that a squad of ours holds or is bound for.
        int ForwardTown()
        {
            int front=Front();
            if (front>=0) return front;
            front=rearTown;
            foreach (var p in townPlan.Army) if (p.Holds && p.Town>=0 && views[p.Town].Exposed>views[front].Exposed) front=p.Town;
            return front;
        }
    }
}
