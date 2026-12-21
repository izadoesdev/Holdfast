using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        void TownDamage(Structure b)
        {
            if (!Rules.Towns) return;
            Commander.TownDamage(b,Ticks,residentActive ? resident : null,companyAI);
            for (int i=2;i<sides.Length;i++) extraPlanners[i]?.ReviewEntry(b.Id);
        }
    }

    public sealed partial class Commander
    {
        readonly IReadOnlyList<Town> towns;
        readonly int[] townPosts, townBlocks, townSupport;
        readonly (Town.Observation report,int needed,bool challenged)[] streets;
        readonly float[] townPressure;
        readonly List<Sighting> townApproaches=new();
        readonly List<(Vector2 point,float radius)> mortarWarnings=new(4);
        int warningsAt=-1;
        const string WaitForMortars="Wait for mortar fire";
        const float FireMargin=9;
        int reportedTown;
        Threat reportedVehicle;
        readonly Group[] townGuards;
        readonly List<Structure>[] townBuildings;
        int indexedBuildings;
        readonly (Group unit,int shelter,Vector2 from)[] townEntries;
        readonly int[] awaitingRelief;
        readonly Dictionary<int,int> reliefSince=new();
        readonly Dictionary<Works,(Vector2 at,int until)> failedPlots=new();
        readonly (Vector2? approach,Structure house,int window,bool live)[] townReports;
        // Establish a forward base by a secure town beyond the rear, then add an outpost.
        static readonly Step[] townProgram =
        {
            OpeningTrench,
            new Step(Works.ForwardBase,0,0,5),
            new Step(Works.Outpost,17,6,6),
            new Step(Works.Clinic,-4,13,7,90)
        };

        internal void AvoidPlot(Assignment job,int tick) =>
            failedPlots[job.Type]=(job.Start,tick+120*Production.TicksPerSecond);

        internal Vector2? FailedSite(Works type) =>
            failedPlots.TryGetValue(type,out var spot) && now<spot.until ? spot.at : null;

        int TownSite(Works type,out Vector2 point)
        {
            point=home;
            int choice=-1;
            float nearest=float.PositiveInfinity;
            for (int i=0;i<towns.Count;i++)
            {
                var town=towns[i];
                if (!town.SecureFor(own.Side) || now<fortifyAfter[i] || townReports[i].approach.HasValue) continue;
                // The rear town is already served by headquarters. Establish
                // the forward queue where it shortens the walk to the front.
                float distance=(town.Center-home).sqrMagnitude;
                if (type==Works.ForwardBase && distance<(town.Center-own.Size.Center).sqrMagnitude) continue;
                if (distance>=nearest || ArmourCovers(town.Center)) continue;
                if (type==Works.Outpost)
                {
                    Site anchor=null;
                    foreach (var site in own.Sites)
                        if (site!=own.Sites[0] && site.Type==Works.ForwardBase && !site.Lost && site.Capture==0 &&
                            (site.Position-town.Center).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius)
                        { anchor=site; break; }
                    if (anchor==null) continue;
                    point=anchor.Position;
                }
                else point=town.Center+(home-town.Center).normalized*15;
                nearest=distance;
                choice=i;
            }
            return choice;
        }

        // Map each remembered contact to one public objective. Do not use
        // current enemy positions or infer a unit type from a changing flag.
        int ReportedTown()
        {
            reportedVehicle=null;
            int index=-1, latest=-1;
            foreach (var contact in threats)
            {
                if (!contact.Armour || contact.Seen<latest) continue;
                float nearest=Town.SearchRadius*Town.SearchRadius;
                int found=-1;
                for (int i=0;i<towns.Count;i++)
                {
                    float d=(towns[i].Center-contact.At).sqrMagnitude;
                    if (d>=nearest || !towns[i].Contains(contact.At)) continue;
                    nearest=d;
                    found=i;
                }
                if (found<0 || contact.Seen==latest && found>=index) continue;
                latest=contact.Seen;
                reportedVehicle=contact;
                index=found;
            }
            return index;
        }

        static bool MarchOrder(Group g) => g.Order==Intent.Move || g.Order==Intent.Garrison && g.Target>=0;

        static bool CanHoldFlag(in PersonReport p) => p.OnField && p.Condition==Condition.Fit;

        // A leader alone cannot take a block. Count only fresh, dismounted
        // reports, including a rescuer but never the passenger.
        int OnPost(Group g,Town town,int tick)
        {
            var reports=g.Reports;
            if (reports.Length<2 || !reports[g.LeaderSlot].CanReport) return -1;
            System.Span<int> count=stackalloc int[Town.BlockCount];
            count.Clear();
            bool marching=false;
            foreach (ref readonly var p in reports)
            {
                if (!CanHoldFlag(p) || tick-p.At is <0 or >=CommandPost.Expiry) continue;
                if (p.EnRoute && p.Duty is not (Duty.Carrying or Duty.Assisting)) marching=true;
                int block=town.BlockAt(p.Position);
                if (block>=0) ++count[block];
            }
            int post=Town.HeldBlock(count);
            // A straggler still heading for the door does not displace the
            // sentries already at the assigned windows across a block edge.
            if (post<0 || !g.EnRoute || g.Reply==OrderReply.HeldUp || !marching && OnDuty(g) ||
                g.Order==Intent.Garrison && AtTarget(g)) return post;
            return MarchOrder(g) && town.BlockAt(g.Destination)==post ? post : -1;
        }

        bool CanRelieve(Group g,int tick,bool allowLow=false) => g.Party<0 && g.Ready && !g.Reserved && !g.Busy &&
            (!g.Stats.CanCapture || g.Reports.Length-g.Wounded-g.Dead>=2) &&
            g.ReportedAt>=0 && tick-g.ReportedAt<CommandPost.Expiry && !recovering.ContainsKey(g.Id) &&
            g.Reports[g.LeaderSlot].CanReport && !g.PinnedDown && (allowLow || !g.LowAmmo) && !OnDuty(g);

        bool Challenged(Town.Observation report)
        {
            for (int b=0;b<Town.BlockCount;b++)
            {
                var block=report.Block(b);
                if (block==null) continue;
                if (block.Contested || block.Claimant!=0 && block.Claimant!=own.Side) return true;
            }
            return false;
        }

        int PostsNeeded(int i) => streets[i].needed;

        bool NeedsReserve(int i) => townPosts[i]==PostsNeeded(i) &&
            (streets[i].challenged || towns[i].Income!=own.Side &&
                (towns[i].Contested || streets[i].report.Held(own.Side)>=PostsNeeded(i) || townGuards[i]?.PinnedDown==true));

        static Vector2 TownApproach(Town town,Vector2 point)
        {
            if (town.Contains(point)) return point;
            var best=town.BlockCenter(0);
            for (int b=1;b<Town.BlockCount;b++)
            {
                var at=town.BlockCenter(b);
                if ((at-point).sqrMagnitude<(best-point).sqrMagnitude) best=at;
            }
            return best;
        }

        // Repair restores the opening. Evicted guards still have to report back.
        internal static void TownDamage(Structure b,int tick,Commander resident,Commander company)
        {
            for (int i=0;i<b.Holders.Length;++i)
            {
                if (b.Available(i)) continue;
                b.PostLostAt??=new int[b.Holders.Length];
                b.PostLostAt[i]=tick;
            }
            resident?.ReviewEntry(b.Id);
            company?.ReviewEntry(b.Id);
        }

        internal void ReviewEntry(int building)
        {
            for (int i=0;i<townEntries.Length;i++)
                if (ApproachingHouse(i) is Group entry && (entry.Target==building || townGuards[i]?.Garrison==building))
                    desk.ReviewPending=true;
        }

        static bool CurrentPost(Structure room,int window,int observed) =>
            room.Available(window) && (room.PostLostAt==null || room.PostLostAt[window]==0 || observed>room.PostLostAt[window]);

        void ReadTownReports()
        {
            reportedTown=ReportedTown();
            // Structure IDs are append-only. Keep survey order and check
            // damage, ownership and reported claims at decision time.
            while (indexedBuildings<buildings.Count)
            {
                var b=buildings[indexedBuildings++];
                if (b.BuiltBy!=0 && b.BuiltBy!=own.Side) continue;
                for (int i=0;i<towns.Count;i++)
                    if ((b.Center-towns[i].Center).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius) townBuildings[i].Add(b);
            }
            for (int i=0;i<towns.Count;i++)
            {
                // Street reports stay fixed for this decision. Planned postings change with each order.
                var report=towns[i].Reported(desk,now);
                streets[i]=(report,report.Required(own.Side),Challenged(report));
                var center=towns[i].Center;
                var approach=ReportedApproach(center,i);
                townReports[i]=(approach,null,-1,false);
                if (!approach.HasValue) continue;
                var best=(int.MaxValue,int.MaxValue,int.MaxValue);
                Structure house=null;
                int window=-1;
                bool live=false;
                foreach (var b in townBuildings[i])
                {
                    if (b.BuiltBy!=0 || b.Collapsed) continue;
                    foreach (var seen in townApproaches)
                    {
                        if (!b.Contains(seen.Position)) continue;
                        // A later packet from a lost window cannot displace a live contact upstairs.
                        int post=ReportedWindow(b,seen);
                        bool current=post>=0 && desk.IsContact(seen,now) && CurrentPost(b,post,seen.At);
                        var rank=(current ? 0 : 1,-seen.At,seen.Key);
                        if (rank.CompareTo(best)>=0) continue;
                        best=rank;
                        house=b;
                        window=post;
                        live=current;
                    }
                }
                if (house==null) continue;
                if (window<0)
                {
                    townReports[i]=(null,null,-1,false);
                    continue;
                }
                var outside=house.Port(window)+house.Facing(window)*9;
                townReports[i]=(TownApproach(towns[i],outside),house,window,live);
            }
        }

        internal static int ReportedWindow(Structure house,in Sighting seen)
        {
            // Preserve the witnessed floor even after damage. Through will
            // reject a lost opening instead of crediting the room below it.
            if (seen.Post>=0) return house.HasPort(seen.Post) && house.Post(seen.Post)==seen.Position ? seen.Post : -1;
            int window=-1;
            float nearest=float.PositiveInfinity;
            for (int j=0;j<house.Holders.Length;j++)
            {
                float d=(house.Post(j)-seen.Position).sqrMagnitude;
                if (d>=nearest) continue;
                nearest=d;
                window=j;
            }
            return window;
        }

        bool OpenPost(int i) => townPosts[i]<PostsNeeded(i) || NeedsReserve(i) || (awaitingRelief[i]&~townBlocks[i])!=0;

        bool QuietPost(int i) => townPosts[i]==PostsNeeded(i) && townGuards[i]!=null && !OpenPost(i) &&
            !townReports[i].approach.HasValue && towns[i].SecureFor(own.Side);

        int OpenPit(Group g,int i)
        {
            if (!QuietPost(i) || TownShelter(g,i,pitOnly:true) is not { Model:"MGNest" } pit || CrewOverflow(g,pit)>0) return -1;
            int block=towns[i].BlockAt(pit.Door);
            return (townBlocks[i]&(1<<block))==0 ? block : -1;
        }

        int NextBlock(Group g,int i)
        {
            int gun=OpenPit(g,i);
            if (gun>=0) return gun;
            var town=towns[i];
            // Returning survivors relieve a fit squad in its own block. They
            // cannot free it by taking a third, empty street.
            if (lightDuty.Contains(g.Id) && QuietPost(i) && townGuards[i] is Group guard &&
                !guard.Posted && !lightDuty.Contains(guard.Id))
                return OnPost(guard,town,now);
            int choice=-1;
            var best=(int.MaxValue,float.PositiveInfinity);
            for (int b=0;b<Town.BlockCount;b++)
            {
                if ((townBlocks[i]&(1<<b))!=0) continue;
                var block=streets[i].report.Block(b);
                int priority=(awaitingRelief[i]&(1<<b))!=0 ? 0 : block==null ? 3 :
                    block.Owner==own.Side || block.Claimant==own.Side ? 1 :
                    block.Owner!=0 && block.Owner==town.Owner ? 2 :
                    block.Contested || block.Owner!=0 || block.Claimant!=0 ? 4 : 3;
                var rank=(priority,(g.Position-town.BlockCenter(b)).sqrMagnitude);
                if (rank.CompareTo(best)>=0) continue;
                best=rank;
                choice=b;
            }
            return choice;
        }

        // An intermediate stop reserves the destination, never the flag itself.
        (bool ours,int town) IncomingMove(Group g) => MarchOrder(g) && g.Purpose!=MovePurpose.Direct &&
            lastTask.TryGetValue(g.Id,out var trip) && trip.serial==g.Issued && trip.tick==g.OrderedAt &&
            (g.Pending || g.Reply!=OrderReply.Refused) ? (true,trip.town) : (false,-1);

        int IncomingTown(Group g) => IncomingMove(g).town;

        (int index,Vector2 goal) FailedTown(Group g)
        {
            if (FailedMove(g) is Vector2 goal)
            {
                int assigned=IncomingTown(g);
                if (assigned>=0 && OnPost(g,towns[assigned],now)!=lastTask[g.Id].block) return (assigned,goal);
                for (int i=0;i<towns.Count;++i)
                    if (towns[i].Contains(goal) && !towns[i].Contains(g.Position)) return (i,goal);
            }
            return (-1,default);
        }

        // Keep the rest of the formation clear as well as the reported leader.
        void WarnOfFire(Group crew)
        {
            if (!crew.Ready || !crew.OnMission || !Profile.Indirect(crew.Role)) return;
            float radius=Skirmish.DangerClose+8+Skirmish.PatternRadius(crew.Role);
            if (!mortarWarnings.Contains((crew.MissionTarget,radius))) mortarWarnings.Add((crew.MissionTarget,radius));
            if (crew.MissionAim!=crew.MissionTarget && !mortarWarnings.Contains((crew.MissionAim,radius)))
                mortarWarnings.Add((crew.MissionAim,radius));
        }

        bool CrossesFire(Vector2 from,Vector2 to,out (Vector2 point,float radius) danger,bool nearest=true)
        {
            danger=default;
            float closest=float.PositiveInfinity;
            foreach (var (point,radius) in mortarWarnings)
            {
                float d=(point-from).sqrMagnitude;
                if (d>=closest) continue;
                // A correction can put a marching section inside the warning.
                if (Vector2.Dot(from-point,to-from)>=0 && (to-point).sqrMagnitude>=radius*radius) continue;
                var pass=Battlefield.NearestOnLine(point,from,to);
                float gap=(pass-point).sqrMagnitude;
                if (gap>=radius*radius)
                {
                    float standOff=radius+FireMargin;
                    if (map==null || gap>=standOff*standOff) continue;
                    // A wall near the closest pass can force the march into fire.
                    // shortcut: probe the starting survey near the pass, use route bends if roll calls carry them.
                    float reach=Mathf.Sqrt(standOff*standOff-gap);
                    if (map.Routes.OpenSegment(Vector2.MoveTowards(pass,from,reach),
                        Vector2.MoveTowards(pass,to,reach),Travel.Foot)) continue;
                }
                danger=(point,radius);
                if (!nearest) return true;
                closest=d;
            }
            return closest<float.PositiveInfinity;
        }

        Vector2 WaitForFire(Group g,Vector2 from,(Vector2 point,float radius) danger)
        {
            // A temporary stop does not fulfil a support posting.
            coverage.Remove(g.Id);
            var back=from-danger.point;
            float standOff=danger.radius+FireMargin;
            if (back.sqrMagnitude>=danger.radius*danger.radius && back.sqrMagnitude<=standOff*standOff) return from;
            back=back.sqrMagnitude>1 ? back.normalized : -ahead;
            var start=from;
            if (map!=null && !map.Routes.Nearest(from,Travel.Foot,out start,4)) return from;
            for (int i=0;i<5;i++)
            {
                var dir=Turn(back,((i+1)/2)*(i%2==0 ? 45 : -45));
                var at=own.Size.Clamp(danger.point+dir*standOff);
                if (map!=null && !Ground(at,start,out at) || CrossesFire(from,at,out _,nearest:false) || ArmourCovers(at)) continue;
                return at;
            }
            return from;
        }

        // Holdout reviews marches between ordinary staff reviews.
        bool FireReported()
        {
            if (warningsAt!=now)
            {
                mortarWarnings.Clear();
                warningsAt=now;
                foreach (var crew in desk.Units)
                    if (crew.ReportedAt>=0 && now-crew.ReportedAt is >=0 and <CommandPost.Expiry) WarnOfFire(crew);
            }
            return mortarWarnings.Count>0;
        }

        // A correction can beat the order's acknowledgement back to the desk.
        bool DivertMarch(Group g) => g.Stats.Human && (g.Pending || g.EnRoute) && FireReported() &&
            IncomingMove(g).ours && DivertFromFire(g,-1);

        bool DivertFromFire(Group g,int assigned)
        {
            if (mortarWarnings.Count==0 || g.Entry.Active || towns.Count>0 &&
                (assigned<0 || OnPost(g,towns[assigned],now)==lastTask[g.Id].block)) return false;
            var from=Departure(g);
            if (!CrossesFire(from,g.Destination,out var danger)) return false;
            var stop=WaitForFire(g,from,danger);
            if (stop!=g.Destination)
                QueueTask(g,new Direction(g.Id,stop,WaitForMortars),now,town:assigned,block:lastTask[g.Id].block,waiting:true);
            return true;
        }

        bool Defended(Group g,int index,int block) => townReports[index].approach.HasValue ||
            // A launcher still has to get within range of the reported gun.
            (LauncherReady(g) ? map!=null && index==reportedTown : Exposure(towns[index].BlockCenter(block))>0);

        // One wide leg, then a screened position inside scoring range. Use the
        // same terrain and fire estimates as a flank without changing the attack plan.
        Vector2? TownFlank(Group g,int index,int block,Vector2 from,Vector2? failed=null)
        {
            var town=towns[index];
            var (approach,house,window,_)=townReports[index];
            var center=town.BlockCenter(block);
            bool launcher=LauncherReady(g);
            var vehicle=launcher && index==reportedTown ? reportedVehicle : null;
            var origin=vehicle?.At ?? town.Center;
            var back=from-origin;
            // Stage the launcher within firing distance, under cover on the flank.
            float reach=launcher ? FireReach : Town.SearchRadius+12;
            bool wide=back.sqrMagnitude>(reach+12)*(reach+12);
            back=back.sqrMagnitude>1 ? back.normalized : -ahead;
            var start=from;
            if (map!=null && !map.Routes.Nearest(from,Travel.Foot,out start,4)) return null;
            var armour=launcher ? null : CoveringArmour(center);
            var threat=vehicle?.At ?? approach ?? armour?.At ?? town.Center;
            float best=float.NegativeInfinity;
            Vector2? chosen=null;
            for (int i=wide && vehicle==null ? 1 : 0;i<=4;i++)
            {
                float angle=i==0 ? 0 : (i<=2 ? 45 : 75)*(i%2==0 ? 1 : -1);
                var at=own.Size.Clamp((wide ? origin : center)+Turn(back,angle)*(wide ? reach : 12));
                if (map!=null && !Ground(at,start,out at) || failed.HasValue && SameGoal(at,failed.Value) ||
                    CrossesFire(from,at,out _,nearest:false) ||
                    (wide ? ArmourCovers(at) : town.BlockAt(at)!=block || !OpenStation(at,null))) continue;
                // The dangerous stretch is between the gun's reach and the launcher's,
                // even when the midpoint of a reinforcement march is far outside both.
                var mid=vehicle==null ? Vector2.Lerp(from,at,.5f) :
                    Vector2.MoveTowards(at,from,Mathf.Max(0,vehicle.Reach-Person.AntiArmorRange));
                float score=-(Danger(at)+Danger(mid))*25-Mathf.Abs(angle)*.12f;
                if (wide) score-=Vector2.Distance(at,center)*.2f;
                if (score+60<=best) continue;
                float cover=vehicle!=null ? FlankCover(threat,at,armour:true) : FlankCover(threat,at,house,window);
                if (score+10*(cover+3)<=best) continue;
                score+=10*(cover+(vehicle!=null ? FlankCover(threat,mid,armour:true) : FlankCover(threat,mid,house,window)));
                if (score<=best) continue;
                best=score;
                chosen=at;
            }
            if (launcher) return chosen ?? center;
            if (chosen.HasValue || armour==null) return chosen;
            // No screened angle. Close only to the edge of the reported gun's reach.
            var hold=Vector2.MoveTowards(armour.At,from,armour.Reach+12);
            if (map!=null && !Ground(hold,start,out hold) || failed.HasValue && SameGoal(hold,failed.Value) ||
                ArmourCovers(hold)) return null;
            return hold;
        }

        bool SendToTown(Group g,int index,int block,Vector2? station=null)
        {
            var town=towns[index];
            string reason=town.Owner==own.Side ? "Reinforce town" : town.Owner!=0 ? "Retake town" : "Secure town";
            var from=Departure(g);
            var goal=station ?? (Defended(g,index,block) ?
                TownFlank(g,index,block,from) ?? from : Around(g,town.BlockCenter(block)));
            if (!town.Contains(goal)) reason="Approach town from cover";
            bool waiting=CrossesFire(from,goal,out var danger);
            if (waiting)
            {
                goal=WaitForFire(g,from,danger);
                reason=WaitForMortars;
            }
            if (!g.EnRoute && goal==from) return false;
            if (!AtOrHeadingTo(g,goal)) QueueTask(g,new Direction(g.Id,goal,reason),now,town:index,block:block,waiting:waiting);
            return true;
        }

        bool OpenStation(Vector2 point,Vector2? failed) =>
            (!failed.HasValue || !SameGoal(point,failed.Value)) && !ArmourCovers(point) && ClearOfBuildings(point,0);

        bool ClearOfBuildings(Vector2 point,float margin)
        {
            // The planning map predates new works. Only exclude known footprints.
            for (int i=0;i<buildings.Count;i++)
            {
                var b=buildings[i];
                if ((b.BuiltBy==0 || b.BuiltBy==own.Side || b.Service?.SeenBy(own.Side)==true) &&
                    !b.Collapsed && b.Contains(point,margin)) return false;
            }
            return true;
        }

        Vector2? RetryStation(Group g,Town town,Vector2 failed,int block)
        {
            if (block<0) return null;
            var center=town.BlockCenter(block);
            var step=(failed==center ? g.Position-center :
                Vector2.Perpendicular(failed-center)).normalized*12;
            if (step==Vector2.zero) step=Vector2.up*12;
            for (int i=0;i<8;++i)
            {
                var point=center+Turn(step,i*45);
                if (map!=null && !map.Routes.NearestReachable(Departure(g),point,Travel.Foot,out point,5)) continue;
                if (town.BlockAt(point)==block && !AtOrHeadingTo(g,point) && OpenStation(point,failed)) return point;
            }
            return null;
        }

        // A section waiting for relief still holds the flag. Leave its post
        // open in the plan until another section actually reports in there.
        int UnrelievedTown(Group guard,CommandPost reports,int tick,Structure destination=null,Town staying=null)
        {
            if (towns.Count==0 || !guard.Stats.CanCapture) return -1;
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                if (town==staying) continue;
                int block=OnPost(guard,town,tick);
                if (block<0 || destination!=null && TownPost(town,destination,block)) continue;
                var entering=ApproachingHouse(i);
                bool low=guard.LowAmmo;
                bool relieved=false;
                foreach (var g in reports.Units)
                {
                    // If both sections are short, send one back at a time.
                    if (g==guard || g==entering || !g.Stats.CanCapture || g.Pending || g.Entry.Active || StalledEntry(g) ||
                        !CanRelieve(g,tick,low && g.Id<guard.Id)) continue;
                    if (!PlayerOrder(g) && OnPost(g,town,tick)==block &&
                        (!NeedsRest(g) || g.Id<guard.Id && NeedsRest(guard)))
                    {
                        relieved=true;
                        break;
                    }
                }
                if (!relieved) return i;
            }
            return -1;
        }

        Vector2 Departure(Group g) => g.Garrison>=0 && g.Garrison<buildings.Count ? buildings[g.Garrison].Door : g.Position;

        // A guard can be posted to any surviving window, regardless of the door.
        bool TownPost(Town town,Structure b,int block=-1)
        {
            int center=town.BlockAt(b.Center);
            if (block<0) block=center;
            if (block<0 || center!=block || town.BlockAt(b.Door)!=block || b.Capacity<2 ||
                b.Service is { } site && (site.Side==own.Side ? site.Lost : site.SeenBy(own.Side))) return false;
            for (int i=0;i<b.Holders.Length;++i)
                if (b.Available(i) && town.BlockAt(b.Post(i))!=block) return false;
            return true;
        }

        bool CanEnter(Group g,Structure b,Town town,ref (bool checkedStart,Vector2? start) route,int block=-1)
        {
            if (!TownPost(town,b,block) || Blocked(g,b) || ArmourCovers(b.Door)) return false;
            if (map==null) return true;
            // Every candidate in this search shares the same departure, even when blocked.
            if (!route.checkedStart)
            {
                route.checkedStart=true;
                if (map.Routes.Nearest(Departure(g),Travel.Foot,out var start,4)) route.start=start;
            }
            return route.start is Vector2 at && map.Routes.Reachable(at,b.Door,Travel.Foot);
        }

        bool Watches(int index,Vector2 from,Group unit,Stance? reported=null)
        {
            var (point,house,window,_)=townReports[index];
            if (!point.HasValue) return true;
            var stance=reported ?? (from==unit.Position ? unit.Reports[unit.LeaderSlot].Stance : Stance.Stand);
            float height=Skirmish.BodyHeight(map,from,unit.Stats.Human,stance);
            if (house!=null) return Look.Through(map,house,window,from,height,planning:Planning);
            return map==null || map.ClearView(from,height,point.Value,Skirmish.BodyHeight(map,point.Value,true,Stance.Stand),Planning);
        }

        // The weapon, rounds and angle have to belong to the same reported member.
        static bool CanCover(Group crew,int slot,int tick,float distanceSquared)
        {
            ref readonly var p=ref crew.Reports[slot];
            if (!p.CanReport || p.Ammo<=0 || p.Pinned || p.EnRoute || p.At<0 ||
                tick-p.At is <0 or >=CommandPost.Expiry || p.Duty is Duty.Working or Duty.Carrying or Duty.Assisting or Duty.Evacuated)
                return false;
            return crew.Stats.Member(slot).Family!=Role.AntiArmor && p.WeaponRange>0 &&
                distanceSquared<=p.WeaponRange*p.WeaponRange;
        }

        internal static bool ReportedWatch(Group crew,Structure room,int window,int tick,Vector2? target=null)
        {
            var point=room.Post(window);
            for (int slot=0;slot<crew.Reports.Length;slot++)
            {
                ref readonly var p=ref crew.Reports[slot];
                if (p.Building>=0 && (p.Building!=room.Id || p.Duty!=Duty.Holding) || p.Post>=0 && p.Post!=window) continue;
                if (crew.EnRoute && (p.Post<0 || p.At<crew.OrderedAt)) continue;
                if (p.Post<0 && slot==crew.LeaderSlot)
                {
                    if (crew.Garrison!=room.Id || crew.Position!=point || tick-crew.ReportedAt is <0 or >=CommandPost.Expiry) continue;
                }
                else if (p.Building!=room.Id || p.Position!=point) continue;
                if (!CurrentPost(room,window,p.At)) continue;
                float distance=target.HasValue ? (target.Value-room.Window(window)).sqrMagnitude : 0;
                if (CanCover(crew,slot,tick,distance)) return true;
            }
            return false;
        }

        bool Watches(int index,Structure b,Group crew=null)
        {
            var (point,house,window,_)=townReports[index];
            if (!point.HasValue) return true;
            float height=house==null ? Skirmish.BodyHeight(map,point.Value,true,Stance.Stand) : 0;
            var target=house==null || crew==null ? point.Value : house.Window(window);
            for (int i=0;i<b.Holders.Length;++i)
            {
                if (crew!=null && !ReportedWatch(crew,b,i,now,target)) continue;
                if (Look.Through(map,b,i,point.Value,height,house,window,planning:Planning,
                    fixedGun:crew!=null && b.Model=="MGNest")) return true;
            }
            return false;
        }

        bool CoveringHouse(Group g,int index)
        {
            if (g.Pending || g.PinnedDown || g.LowAmmo || OnDuty(g) || g.Entry.Active ||
                lastTask.TryGetValue(g.Id,out var sent) && sent.tick==now) return false;
            // EnRoute includes any straggler. A sentry can already be covering the assigned house.
            if (g.EnRoute && (g.Garrison<0 || g.Order!=Intent.Garrison || g.Target!=g.Garrison)) return false;
            if (g.Garrison>=0) return g.Garrison<buildings.Count && Watches(index,buildings[g.Garrison],g);
            var (_,house,window,_)=townReports[index];
            var target=house.Window(window);
            for (int slot=0;slot<g.Reports.Length;slot++)
            {
                ref readonly var p=ref g.Reports[slot];
                if (p.Building>=0 || !CanCover(g,slot,now,(p.Position-target).sqrMagnitude)) continue;
                if (Watches(index,p.Position,g,p.Stance)) return true;
            }
            return false;
        }

        // A vehicle covering an entry cannot leave for a second objective
        // in the support pass of this same decision.
        bool KeepCover(int index)
        {
            if (CoveringHouse(townGuards[index],index)) return true;
            for (int j=0;j<armour.Count;j++)
            {
                if (!CoveringHouse(armour[j],index)) continue;
                armour.RemoveAt(j);
                ++townSupport[index];
                return true;
            }
            return false;
        }

        // A replacement may pass the original order in the radio queue. Only
        // supersede our own trip, and never interrupt a reported door fight.
        Group ApproachingHouse(int index)
        {
            var g=townEntries[index].unit;
            if (g==null || !g.Ready || g.Reserved || g.Busy || g.Order!=Intent.Garrison ||
                g.Target<0 || AtTarget(g) || g.Entry.Active || StalledEntry(g)) return null;
            return lastTask.TryGetValue(g.Id,out var sent) && sent.response && sent.serial==g.Issued &&
                sent.tick==g.OrderedAt && sent.building==g.Target ? g : null;
        }

        bool ReturnToCover(Group g,int index,int shelter)
        {
            int block=towns[index].BlockAt(shelter<0 ? g.Position : buildings[shelter].Door);
            if (TownShelter(g,index,returnTo:shelter,block:block) is not Structure post) return false;
            QueueTask(g,new Direction(g.Id,post.Door,"Return to cover",post.Id),now);
            return true;
        }

        int? WaitingForCover(Group g,Town town) =>
            g.Order==Intent.Move && ReportedTask(g,out var trip) && town.Contains(trip.point) ? trip.regroup : null;

        void RecallEntry(Group g,int index)
        {
            var (_,shelter,from)=townEntries[index];
            var town=towns[index];
            if (shelter>=0 && ReturnToCover(g,index,shelter)) return;
            var door=buildings[g.Target].Door;
            int block=town.BlockAt(shelter<0 ? from : buildings[shelter].Door);
            var station=shelter<0 && (map==null || map.Routes.NearestReachable(Departure(g),from,Travel.Foot,out from,4)) &&
                block>=0 && town.BlockAt(from)==block && OpenStation(from,door) ? from : RetryStation(g,town,door,block);
            // Waiting at the departure point keeps a preference, never a claim.
            QueueTask(g,new Direction(g.Id,station ?? Departure(g),"Break off entry"),now,
                regroup:station.HasValue ? null : shelter);
        }

        // Only dispute an entrance with current evidence and a second unit
        // covering it. A delayed report is reason to watch, not rush a door.
        bool CheckHouse(Group g,int index,int block)
        {
            if (g.EnRoute || g.PinnedDown || g.Role is not (Role.Line or Role.Guard) || g.LowAmmo ||
                lightDuty.Contains(g.Id) || g.RecentFire(now) || OnDuty(g) || g.Entry.Active ||
                g.Posted && !ReportedTask(g,out _)) return false;
            var town=towns[index];
            var (approach,house,_,live)=townReports[index];
            (bool checkedStart,Vector2? start) route=default;
            if (live && house.CanAdapt && CanTask(g,now,200,false) && CanEnter(g,house,town,ref route,block) && KeepCover(index) &&
                Task(g,new Direction(g.Id,house.Door,NamedTask("Contest ",house.Name),house.Id),now,200,response:true))
            {
                townEntries[index]=(g,g.Garrison,g.Position);
                return true;
            }
            var point=approach.Value;
            if (map!=null && !map.Routes.NearestReachable(g.Position,point,Travel.Foot,out point,4)) return false;
            return town.BlockAt(point)==block && !house.Contains(point) && !ArmourCovers(point) &&
                Watches(index,point,g) && CheckApproach(g,point);
        }

        bool ReportedInside(in PersonReport p) =>
            p.Building>=0 && p.OnField && now-p.At is >=0 and <CommandPost.Expiry;

        // A roll call names only the first house when the section is split between two.
        bool AtTarget(Group g)
        {
            if (g.Garrison<0) return false;
            if (g.Garrison==g.Target) return true;
            foreach (ref readonly var p in g.Reports)
                if (p.Building==g.Target && ReportedInside(p)) return true;
            return false;
        }

        bool StalledEntry(Group g) => g.Order==Intent.Garrison && g.Target>=0 &&
            !g.Entry.Active && g.ReportedAt-g.OrderedAt>=300 && (!g.EnRoute || g.Reply==OrderReply.HeldUp) &&
            !AtTarget(g) && ReportedTask(g,out _);

        internal static int CrewOverflow(Group g,Structure post) => Mathf.Max(0,g.Present-post.Capacity);

        Structure TownShelter(Group g,int index,bool pitOnly=false,int? returnTo=null,int block=-1)
        {
            var town=towns[index];
            Structure best=null;
            var rank=(int.MaxValue,int.MaxValue,float.PositiveInfinity);
            (bool checkedStart,Vector2? start) route=default;
            foreach (var b in townBuildings[index])
            {
                bool pit=b.CrewWork && b.BuiltBy==own.Side;
                if (!pit && (pitOnly || b.BuiltBy!=0 || !Structure.Enterable(b.Model))) continue;
                if (returnTo.HasValue && (b.Id==g.Target || b.Capacity<g.Present)) continue;
                var score=(CrewOverflow(g,b),pit ? 0 : 1,(b.Door-town.Center).sqrMagnitude);
                if (b.Id!=returnTo && score.CompareTo(rank)>=0) continue;
                if (!CanEnter(g,b,town,ref route,block))
                {
                    if (route.checkedStart && !route.start.HasValue) return null;
                    continue;
                }
                if (Hostile(b,desk,now) || !returnTo.HasValue && !Watches(index,b)) continue;
                if (b.Id==returnTo) return b;
                best=b;
                rank=score;
            }
            return best;
        }

        void HoldTown(Group g,int index,int block)
        {
            bool stalled=StalledEntry(g);
            var blocked=FailedMove(g);
            if (g.EnRoute && !stalled && !blocked.HasValue || g.Entry.Active || g.PinnedDown || OnDuty(g) ||
                !CanTask(g,now,300,false) || (townReports[index].house==null ? Engaged(g,now) : g.RecentFire(now))) return;
            var town=towns[index];
            bool reserve=g!=townGuards[index];
            bool contact=townReports[index].approach.HasValue;
            // Leave window changes to the occupants. Move our own guard only
            // for a finished pit or a live threat no window here can cover.
            bool posted=g.Posted && !stalled;
            if (posted)
            {
                if (reserve && contact || !ReportedTask(g,out _) || g.Garrison<0 || g.Garrison>=buildings.Count ||
                    buildings[g.Garrison].CrewWork) return;
                if (contact ? !townReports[index].live || Watches(index,buildings[g.Garrison]) :
                    !town.SecureFor(own.Side)) return;
            }
            if (!WaitingForCover(g,town).HasValue && TownShelter(g,index,pitOnly:posted && !contact,block:block) is Structure best)
            {
                if (posted && CrewOverflow(g,best)>CrewOverflow(g,buildings[g.Garrison])) return;
                var order=new Direction(g.Id,best.Door,best.CrewWork ? NamedTask("Man ",best.Name) : "Hold town",best.Id);
                // A member still there does not cancel the rest of the squad's blocked trip.
                if (stalled && g.Garrison==best.Id) QueueTask(g,order,now);
                else Task(g,order,now,300);
                return;
            }
            if (posted || map==null || !stalled && !contact && !town.SecureFor(own.Side) ||
                g.Order==Intent.Move && !ReportedTask(g,out _)) return;

            var center=town.BlockCenter(block);
            var toward=((townReports[index].approach ?? own.Size.Mirror(home))-center).normalized;
            if (toward==Vector2.zero) toward=ahead;
            Vector2? station=null;
            float top=float.NegativeInfinity;
            for (int i=0;i<8;i++)
            {
                var offset=Turn(toward,i*45)*11;
                float facing=Vector2.Dot(offset,toward);
                if (facing+12<=top || !map.Routes.NearestReachable(g.Position,center+offset,Travel.Foot,out var at,4) ||
                    town.BlockAt(at)!=block) continue;
                float score=facing+(map.AtEdge(at)?12:0)-
                    (map.OnRoad(at)?8:0)-Danger(at)*4;
                if (score<=top || !OpenStation(at,blocked) || !Watches(index,at,g)) continue;
                top=score;
                station=at;
            }
            if (station.HasValue) Task(g,new Direction(g.Id,station.Value,"Hold town"),now,300);
        }

        // Orders reserve a destination for planning. Only reports release a guard.
        void TownOrders(CommandPost reports)
        {
            System.Array.Clear(townPosts,0,townPosts.Length);
            System.Array.Clear(townSupport,0,townSupport.Length);
            System.Array.Clear(townBlocks,0,townBlocks.Length);
            int reported=reportedTown;
            bool responding=false;
            void Post(Group g,int i,int block)
            {
                if (block<0) return;
                int bit=1<<block;
                if ((townBlocks[i]&bit)==0) ++townPosts[i];
                townBlocks[i]|=bit;
                if (i==reported && LauncherReady(g)) responding=true;
            }
            foreach (var g in reports.Units)
            {
                if (!g.Pending || !MarchOrder(g) || !CanRelieve(g,now) || NeedsRest(g)) continue;
                int assigned=IncomingTown(g);
                DivertFromFire(g,assigned);
                if (g.Stats.CanCapture && assigned>=0 && g!=ApproachingHouse(assigned))
                    Post(g,assigned,lastTask[g.Id].block);
                bool capture=g.Stats.CanCapture && assigned<0;
                if (!capture && !g.Stats.DirectArmor) continue;
                for (int i=0;i<towns.Count;++i)
                {
                    int block=towns[i].BlockAt(g.Destination);
                    if (block<0) continue;
                    if (capture && g!=ApproachingHouse(i)) Post(g,i,block);
                    if (g.Stats.DirectArmor) ++townSupport[i];
                }
            }
            // A patrol resting partway through another town still has a destination.
            // Reserve its assigned block until it resumes, without claiming the stop.
            for (int j=available.Count-1;j>=0;j--)
            {
                var g=available[j];
                if (g.EnRoute || g.Reply!=OrderReply.Acknowledged || g.Reports[g.LeaderSlot].Duty!=Duty.Resting ||
                    !CanRelieve(g,now) || Engaged(g,now)) continue;
                int assigned=IncomingTown(g);
                if (assigned<0 || towns[assigned].Contains(g.Position)) continue;
                Post(g,assigned,lastTask[g.Id].block);
                available.RemoveAt(j);
            }
            // Guard selection, pairing and relief all read the same roll call.
            // Only removals can change the candidate list within one town.
            System.Span<sbyte> reportedBlock=stackalloc sbyte[reports.Units.Count];
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                bool quiet=town.SecureFor(own.Side);
                var (approach,house,_,live)=townReports[i];
                var entering=ApproachingHouse(i);
                if (entering==null) townEntries[i]=default;
                else available.Remove(entering);
                Group guard=null,checking=null;
                int guardBlock=-1;
                var best=(int.MaxValue,int.MaxValue,int.MaxValue,int.MaxValue);
                // A post needs two fresh reports, so an unseen town has no possible guard.
                for (int j=0;streets[i].report.Seen!=0 && j<available.Count;++j)
                {
                    var g=available[j];
                    bool respondingHere=house!=null && g.Target==house.Id && !StalledEntry(g) ||
                        (house==null || g.EnRoute) && approach is Vector2 at && SentTo(g,at) && !FailedMove(g).HasValue;
                    if (respondingHere) checking??=g;
                    int block=OnPost(g,town,now);
                    reportedBlock[g.Id]=(sbyte)block;
                    if (block<0) continue;
                    // A local garrison order moves even a separated patrol.
                    int other=UnrelievedTown(g,reports,now,staying:town);
                    if (other>=0 && !town.Contains(g.Position)) continue;
                    if (other>=0)
                    {
                        awaitingRelief[other]|=1<<OnPost(g,towns[other],now);
                        available.RemoveAt(j--);
                        Post(g,i,block);
                    }
                    else if (WaitingForCover(g,town) is int shelter && !g.Entry.Active &&
                        (!g.EnRoute || FailedMove(g).HasValue) && !g.RecentFire(now) && CanRelieve(g,now) &&
                        CanTask(g,now,200,false) && ReturnToCover(g,i,shelter))
                    {
                        available.RemoveAt(j--);
                        Post(g,i,block);
                        continue;
                    }
                    bool keep=g.Posted || quiet && lightDuty.Contains(g.Id) ||
                        approach.HasValue && !g.EnRoute && !CanCheckApproach(g);
                    bool spare=approach.HasValue && g.EnRoute || reported>=0 && reported!=i && LauncherReady(g);
                    // Don't swap the guard and reserve as they spread out.
                    bool covering=house!=null && !respondingHere && CoveringHouse(g,i);
                    int overflow=quiet && !approach.HasValue && !g.Posted && !g.EnRoute &&
                        TownShelter(g,i,pitOnly:true,block:block) is Structure pit ? CrewOverflow(g,pit) : 0;
                    var rank=(g.PinnedDown ? 3 : respondingHere ? 2 : covering ? 0 : 1,keep ? 0 : spare ? 2 : 1,overflow,g.Id);
                    if (rank.CompareTo(best)>=0) continue;
                    guard=g;
                    guardBlock=block;
                    best=rank;
                }
                townGuards[i]=guard;
                bool canMoveGuard=guard!=null && available.Remove(guard);
                if (canMoveGuard) Post(guard,i,guardBlock);
                if (canMoveGuard && entering==null) HoldTown(guard,i,guardBlock);
                // Keep the other streets staffed even while a doorway fight is
                // under way. A guard can investigate within its own block.
                int guarded=guard==null ? 0 : 1<<guardBlock;
                bool paired=guard!=null && PostsNeeded(i)==1;
                for (int j=0;guard!=null && j<available.Count;j++)
                {
                    var g=available[j];
                    int block=reportedBlock[g.Id];
                    if (block<0 || (guarded&(1<<block))!=0 || !town.Contains(g.Position)) continue;
                    var street=streets[i].report.Block(block);
                    if (paired && !NeedsReserve(i) && street?.Owner!=own.Side && street?.Claimant!=own.Side) continue;
                    guarded|=1<<block;
                    paired=true;
                    Post(g,i,block);
                    available.RemoveAt(j--);
                    if (entering!=null || g==checking) continue;
                    if (checking==null && approach is Vector2 at &&
                        (house!=null ? CheckHouse(g,i,block) : town.BlockAt(at)==block && CheckApproach(g,at)))
                        checking=g;
                    else HoldTown(g,i,block);
                }
                if (entering!=null)
                {
                    if (guard!=null && live && house.Id==entering.Target && now-entering.ReportedAt<CommandPost.Expiry &&
                        !ArmourCovers(house.Door) && KeepCover(i))
                        Post(entering,i,town.BlockAt(entering.Destination));
                    else
                    {
                        RecallEntry(entering,i);
                        townEntries[i]=default;
                    }
                    continue;
                }
                if (guard==null) continue;
                if (house!=null && townEntries[i].unit==null && claimed.ContainsKey(house.Id)) KeepCover(i);
                if (approach is Vector2 point)
                {
                    // Keep an accepted response ahead of a newly arrived spare.
                    if (checking!=null)
                    {
                        if (available.Remove(checking)) Post(checking,i,town.BlockAt(checking.Destination));
                        continue;
                    }
                    for (int j=0;j<available.Count;j++)
                    {
                        var spare=available[j];
                        if (reportedBlock[spare.Id]<0) continue;
                        if (SentTo(spare,point) && FailedMove(spare).HasValue)
                        {
                            available.RemoveAt(j--);
                            continue;
                        }
                        int block=town.BlockAt(house!=null && live ? house.Door : point);
                        if (block<0 || townPosts[i]<PostsNeeded(i) && (townBlocks[i]&(1<<block))!=0) continue;
                        if (house!=null)
                        {
                            if (!CheckHouse(spare,i,block)) continue;
                        }
                        else if (!CheckApproach(spare,point)) continue;
                        Post(spare,i,block);
                        available.RemoveAt(j);
                        break;
                    }
                }
            }

            // Account for accepted trips before assigning anyone who is free.
            // Otherwise a fresh group can take an existing destination just
            // because its report is earlier in the list.
            for (int j=available.Count-1;j>=0;j--)
            {
                var g=available[j];
                int assigned=IncomingTown(g);
                if (g.EnRoute && DivertFromFire(g,assigned))
                {
                    Post(g,assigned,lastTask[g.Id].block);
                    available.RemoveAt(j);
                    continue;
                }
                if (!CanRelieve(g,now) || g.Entry.Active || Engaged(g,now) || g.EnRoute && !MarchOrder(g))
                {
                    available.RemoveAt(j);
                    continue;
                }
                if (assigned>=0 && !g.EnRoute && !towns[assigned].Contains(g.Destination) &&
                    !FailedMove(g).HasValue && (!CanTask(g,now,200,false) ||
                    assigned==reported && LauncherReady(g) && SendToTown(g,assigned,lastTask[g.Id].block)))
                {
                    Post(g,assigned,lastTask[g.Id].block);
                    available.RemoveAt(j);
                    continue;
                }
                if (!g.EnRoute || g.Reply==OrderReply.HeldUp || FailedTown(g).index>=0) continue;
                // A launcher between towns can answer a new armour report before it reaches its old post.
                if (reported>=0 && !responding && assigned>=0 && assigned!=reported && LauncherReady(g) &&
                    !towns[assigned].Contains(g.Position) && CanTask(g,now,100,true))
                {
                    int responseBlock=NextBlock(g,reported);
                    if (responseBlock>=0 && SendToTown(g,reported,responseBlock))
                    {
                        Post(g,reported,responseBlock);
                        available.RemoveAt(j);
                        continue;
                    }
                }
                int destination=assigned>=0 ? lastTask[g.Id].block : -1;
                if (assigned>=0 && !towns[assigned].Contains(g.Position) && CanTask(g,now,100,true) &&
                    (lastTask[g.Id].point==towns[assigned].BlockCenter(destination) &&
                        Defended(g,assigned,destination) || !LauncherReady(g) && ArmourCovers(g.Destination)))
                {
                    SendToTown(g,assigned,destination);
                    Post(g,assigned,destination);
                    available.RemoveAt(j);
                    continue;
                }
                for (int i=0;i<towns.Count;i++)
                {
                    var t=towns[i];
                    if (assigned>=0 && assigned!=i) continue;
                    int block=assigned>=0 ? destination : t.BlockAt(g.Destination);
                    if (assigned<0 && block<0) continue;
                    bool response=i==reported && !responding && LauncherReady(g);
                    if (!g.Posted && townGuards[i]!=null && t.SecureFor(own.Side) && !response &&
                        (townBlocks[i]&(1<<block))!=0 && !townReports[i].approach.HasValue) continue;
                    Post(g,i,block);
                    available.RemoveAt(j);
                    break;
                }
            }

            // Let a fresh section take over first, regardless of roster order.
            // Without relief, try another approach to the same flag.
            for (int pass=0;pass<2;++pass)
            foreach (var g in available)
            {
                if (!CanTask(g,now,200,false) || g.Posted && !StalledEntry(g) && (g.EnRoute || !ReportedTask(g,out _))) continue;
                var (failed,goal)=FailedTown(g);
                bool retry=failed>=0;
                if (retry!=(pass==1)) continue;
                bool response=reported>=0 && reported!=failed && !responding && LauncherReady(g);
                int index=response ? reported : TownChoice(g,false,failed);
                Vector2? station=null;
                // After a second blocked entry, prefer another unstaffed
                // objective. If none is open, give the route time to clear.
                int block=index<0 ? -1 : NextBlock(g,index);
                if (retry && OpenPost(failed))
                {
                    var missed=towns[failed];
                    int target=NextBlock(g,failed);
                    if (target>=0 && (goal==missed.BlockCenter(target) || index<0 && CanTask(g,now,600,false)))
                    {
                        station=Defended(g,failed,target) ? TownFlank(g,failed,target,Departure(g),goal) :
                            RetryStation(g,missed,goal,target);
                        if (station.HasValue) { index=failed; block=target; }
                    }
                }
                if (index<0 || block<0) continue;
                var town=towns[index];
                if (OnPost(g,town,now)==block) HoldTown(g,index,block);
                else if (!SendToTown(g,index,block,station)) continue;
                Post(g,index,block);
            }
            // Stage the excavator behind the first patrol approaching the centre.
            // Construction itself still needs a secure town and a real crew.
            if (map!=null && own.Works.Count==0 && Ready(Works.Bunkhouse) && !Ready(Works.ForwardBase) &&
                reportedContacts.Count==0 && !Orders.Exists(d=>d.Kind is Directive.Refit or Directive.Build or Directive.Line))
                for (int i=0;i<towns.Count;i++)
                {
                    var town=towns[i];
                    if (townPosts[i]<PostsNeeded(i) || !town.Contains(own.Size.Center) || town.Owner!=0 ||
                        streets[i].challenged || townReports[i].approach.HasValue) continue;
                    var rear=Vector2.MoveTowards(town.Center,home,Town.SearchRadius);
                    foreach (var g in reports.Units)
                        if (g.Role==Role.Mole && g.Ready && !g.ActiveOrder && !PlayerOrder(g) &&
                            (g.Position-rear).sqrMagnitude>25*25 && CanTask(g,now,600,false) &&
                            map.Routes.NearestReachable(g.Position,rear,Travel.Wheel,out var at,12))
                        {
                            Task(g,new Direction(g.Id,at,"Follow town patrol"),now,600);
                            break;
                        }
                }
            foreach (var g in armour)
            {
                if (g.Pending || Engaged(g,now) || !CanTask(g,now,500,false)) continue;
                int index=TownChoice(g,true);
                var town=towns[index];
                var (_,house,window,_)=townReports[index];
                if (house!=null && CoveringHouse(g,index)) { ++townSupport[index]; continue; }
                var failed=FailedMove(g);
                var offset=(home-town.Center).normalized*13;
                // The usual rear station is also where we build the forward base.
                // Try a sighted angle first, then sweep the flag clear of the apron.
                int angles=house!=null ? 3 : 0;
                for (int turn=0;turn<angles+8;turn++)
                {
                    bool watch=turn<angles;
                    var at=watch ? house.Port(window)+Turn(house.Facing(window),turn==0 ? 0 : turn==1 ? 45 : -45)*32 :
                        town.Center+Turn(offset,(turn-angles)*45);
                    if (map!=null && !map.Routes.NearestReachable(g.Position,at,Travel.Wheel,out at,watch ? 6 : 12) ||
                        failed.HasValue && SameGoal(at,failed.Value) || !ClearArmourStation(at) ||
                        g.Stats.MountedGun && ArmourCovers(at) ||
                        watch && !Watches(index,at,g)) continue;
                    ++townSupport[index];
                    Task(g,new Direction(g.Id,at,"Support town"),now,500);
                    break;
                }
            }
        }

        bool ClearArmourStation(Vector2 at)
        {
            foreach (var site in own.Sites)
            {
                if (site.Lost) continue;
                float gap=site.Plan.Radius+Production.VehicleRadius;
                if (site.Type==Works.ForwardBase) gap+=Production.VehicleRadius;
                if ((site.Position-at).sqrMagnitude<gap*gap) return false;
            }
            return ClearOfBuildings(at,RoadUser.HalfWidth);
        }

#if UNITY_EDITOR
        // The editor duel may favour one public flag. Ordinary matches leave this unset.
        internal int PreferredTown = -1;
#endif

        float Preference(int index)
        {
#if UNITY_EDITOR
            if (index==PreferredTown) return 140;
#endif
            return 0;
        }

        internal int ForecastWinner;

        int TownChoice(Group g,bool support,int failed=-1)
        {
            int choice=-1;
            var best=(int.MaxValue,float.PositiveInfinity);
            // Once the home flag is covered, give distant patrols a head start.
            // The last pair to muster can still reach the nearest open town.
            bool light=!support && lightDuty.Contains(g.Id);
            bool staffed=false;
            if (!support && !light && reportedTown<0)
                for (int j=0;j<towns.Count;j++)
                    if (townPosts[j]>=PostsNeeded(j)) { staffed=true; break; }
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                if (failed>=0 && (i==failed || !OpenPost(i)) || !support && townPosts[i]==Town.BlockCount) continue;
                int needed=PostsNeeded(i);
                bool ours=town.Owner==own.Side;
                bool relief=(awaitingRelief[i]&~townBlocks[i])!=0;
                bool danger=streets[i].challenged || relief || townGuards[i]?.PinnedDown==true ||
                    (support || townPosts[i]<needed) && townReports[i].approach.HasValue;
                float cost=Vector2.Distance(g.Position,town.Center);
                if (g.EnRoute && town.Contains(g.Destination)) cost-=100;
                if (danger) cost-=ours ? 210 : 100;
                else if (ours) cost+=town.VacantSeconds>0 ? -90 : 100;
                else if (town.Owner!=0) cost-=35;
                if (support)
                {
                    if (i==reportedTown && !g.Stats.MountedGun) cost-=350;
                    else if (townPosts[i]==0 && !danger) cost+=400;
                    if (danger) cost-=180;
                    cost+=townSupport[i]*450;
                    cost-=townPressure[i]*2;
                }
                else
                {
                    cost-=Preference(i);
                    if (relief && ours) cost-=210;
                    if (townPosts[i]==0 && ours && !danger) cost-=200;
                    if (townPosts[i]==needed && ours && !danger && ForecastWinner==own.Side) cost-=100;
                    // Race for the shared flag with a shorter approach. With
                    // no head start, take the open flank first.
                    if (townPosts[i]==0 && town.Owner==0 && !danger)
                    {
                        var other=own.Size.Mirror(home);
                        if (staffed) cost-=2*Vector2.Distance(home,town.Center);
                        else if (!town.Contains((home+other)*.5f)) cost-=55;
                        else if ((town.Center-home).sqrMagnitude<(town.Center-other).sqrMagnitude) cost-=110;
                    }
                    cost+=Mathf.Max(0,townPosts[i]-needed+1)*500;
                    if (townPosts[i]==needed && danger) cost-=ours ? 410 : 260;
                    if (townPosts[i]==needed && ours && !danger && light) cost-=500;
                    if (townPosts[i]>0 && ours) cost-=townPressure[i];
                }
                // Finish staffing a town before opening another front. A spare
                // breaks a 2-2 split or replaces one tied up in a firefight.
                int priority=support && g.Stats.MountedGun && ArmourCovers(town.Center) ? 1 :
                    support || relief ? 0 : NeedsReserve(i) ? 1 : townPosts[i]>0 && townPosts[i]<needed ? 2 :
                    !danger && !light && QuietPost(i) ? 4 : 3;
                var rank=(priority,cost);
                if (rank.CompareTo(best)>=0) continue;
                best=rank;
                choice=i;
            }
            // A spare section reinforcing a quiet flag can crew an empty pit
            // elsewhere. Keep capture, relief and reported threats ahead of it.
            if (support || failed>=0 || choice<0 || !QuietPost(choice) ||
                g.Garrison>=0 && (g.Garrison>=buildings.Count || buildings[g.Garrison].CrewWork)) return choice;
            float nearest=float.PositiveInfinity;
            for (int i=0;i<towns.Count;i++)
            {
                float distance=(g.Position-towns[i].Center).sqrMagnitude;
                if (distance>=nearest || OpenPit(g,i)<0) continue;
                nearest=distance;
                choice=i;
            }
            return choice;
        }
    }
}
