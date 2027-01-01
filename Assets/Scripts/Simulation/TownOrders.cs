using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        void TownDamage(Structure b)
        {
            if (!Rules.Towns) return;
            Commander.TownDamage(b,Ticks);
        }
    }

    public sealed partial class Commander
    {
        // What this army has heard of one town and plans there.
        internal sealed class TownView
        {
            internal readonly List<Structure> Buildings=new();
            // Street reports stay fixed for a decision.
            internal Town.Observation Report;
            internal bool Challenged;
            // How many quarters it takes.
            internal int Needed;
            // Where the enemy was last seen, and the house and window if he was in one.
            internal (Vector2? approach,Structure house,int window) Seen;
            // In men: theirs that we know of, theirs with those nobody has seen yet, and ours nobody has counted.
            internal float Known, Against, Unseen;
            // How much closer their yard is than ours, in metres. Positive on their half of the map.
            internal float Exposed;
            // The army in the order in which it could be here.
            internal readonly List<TownPlan.Place> Arrivals=new();
            internal Group Guard;
            // Quarters somebody has his post in, and those a tired squad waits to be relieved in, a bit each.
            internal int Taken, Relief;
            internal int FortifyAfter;

            internal int Posts
            {
                get
                {
                    int count=0;
                    for (int b=0;b<Town.BlockCount;b++) count+=Taken>>b&1;
                    return count;
                }
            }

            // Not one man of theirs is likely to be there. A report fades with its age.
            internal bool Empty => Known<1;

            // The chance that we hold more of a town than they in five minutes with so many men of ours in it, or they
            // more than we. Whoever still has to get there counts for Laws.OnTheWay.
            internal float Chance(float men,bool theirs=false)
            {
                men+=Unseen;
                return theirs ? Laws.Odds(Against,men) : Laws.Odds(men,Against);
            }
        }

        readonly IReadOnlyList<Town> towns;
        readonly TownView[] views;
        readonly List<Sighting> townApproaches=new();
        readonly List<(Vector2 point,float radius)> mortarWarnings=new(4);
        const string WaitForMortars="Wait for mortar fire";
        const float FireMargin=9;
        int reportedTown;
        readonly int rearTown=-1;
        Threat reportedVehicle;
        int indexedBuildings;
        readonly Dictionary<Works,(Vector2 at,int until)> failedPlots=new();
        // A site given up waits two minutes. The next job goes to another town meanwhile.
        internal void AvoidPlot(Assignment job,int tick)
        {
            int until=tick+120*Production.TicksPerSecond;
            failedPlots[job.Type]=(job.Start,until);
            if (job.Type==Works.Trench && job.Dug==0 && trenches.Count==0) approachDug=false;
            if (job.Type==Works.Outpost && AtHome(job.Start)) homePost=false;
            for (int i=0;i<towns.Count;i++)
                if (towns[i].Contains(job.Start)) views[i].FortifyAfter=until;
        }

        internal Vector2? FailedSite(Works type) =>
            failedPlots.TryGetValue(type,out var spot) && now<spot.until ? spot.at : null;

        int TownSite(Works type,out Vector2 point)
        {
            var spot=home;
            int choice=Least<float>(towns.Count,i=>
            {
                // The rear town is already served by headquarters. Establish
                // the forward queue where it shortens the walk to the front.
                float distance=(towns[i].Center-home).sqrMagnitude;
                return !views[i].Report.SecureFor(own.Alliance) || now<views[i].FortifyAfter || views[i].Seen.approach.HasValue ||
                    type==Works.ForwardBase && distance<(towns[i].Center-middle).sqrMagnitude ? null : distance;
            },fits:i=>
            {
                var center=towns[i].Center;
                if (picture.ArmourCovers(center) || !CrewCanReach(center)) return false;
                // An outpost stands by the town's base. For a base the crew digs out of sight of the road the enemy comes down.
                var at=Blueprint.Of(type).Ring ? own.Sites.Find(site=>site!=own.Sites[0] && site.Plan.Base && !site.Lost && site.Capture==0 &&
                    (site.Position-center).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius)?.Position :
                    Hidden(Vector2.MoveTowards(center,home,15),home,75);
                spot=at ?? spot;
                return at.HasValue;
            });
            point=spot;
            return choice;
        }

        // Map each remembered contact to one public objective: the town it is in, or else the town next to it, for from
        // there it shoots at whoever comes or goes. Before its own yard it is nobody's until it has a town in its sights.
        // Do not use current enemy positions or infer a unit type from a changing flag.
        int ReportedTown()
        {
            reportedVehicle=null;
            int index=-1;
            var best=(inside:false,seen:-1,near:0f);
            foreach (var contact in picture.Threats)
            {
                if (!contact.Armour || TownNextTo(contact) is not (>=0 and var found)) continue;
                float gap=(towns[found].Center-contact.At).sqrMagnitude;
                bool inside=towns[found].Contains(contact.At);
                // In the towns the last report counts, outside them whichever is closest.
                var rank=(inside,seen:inside ? contact.Seen : 0,near:inside ? -found : -gap);
                if (index>=0 && rank.CompareTo(best)<=0) continue;
                best=rank;
                reportedVehicle=contact;
                index=found;
            }
            return index;
        }

        int TownNextTo(Threat gun)
        {
            int found=Least<float>(towns.Count,i=>(towns[i].Center-gun.At).sqrMagnitude);
            return towns[found].Contains(gun.At) || (EnemyYard(gun.At)-gun.At).sqrMagnitude>=(towns[found].Center-gun.At).sqrMagnitude ||
                picture.Covers(gun,towns[found]) ? found : -1;
        }

        static bool FightsTanks(Profile unit) => unit.AntiTankLauncher || unit.Raid || unit.Family==Role.Tank || unit.Gunship;

        // A gun vehicle reported at a town of ours that nobody answers, or else the one that has stood there longest while only
        // launchers have it in their sights (held). Nothing while something against it is on order.
        (Threat gun,bool held) ArmourToAnswer()
        {
            Threat longest=null;
            if (towns.Count==0 || own.Queue.Exists(static job=>!job.Fleet && FightsTanks(job.Stats))) return default;
            foreach (var gun in picture.Threats)
            {
                if (!gun.Armour || TownNextTo(gun) is not (>=0 and var town) || towns[town].Owner!=own.Alliance ||
                    desk.Units.Exists(g=>GoesAfter(g,gun))) continue;
                if (!desk.Units.Exists(g=>Aims(g,gun))) return (gun,false);
                if (longest==null || gun.Seen-gun.Since>longest.Seen-longest.Since) longest=gun;
            }
            return (longest,longest!=null);
        }

        // Somebody fit to go wherever it stands: a gunship, a gun that is sent at such a vehicle, a raid team that gets there
        // while it likely still stands.
        bool GoesAfter(Group g,Threat gun) => g.Stats.Human ?
            g.Stats.Raid && LauncherReady(g) && There(gun,Journey(g,g.Position,gun.At,g.Stats,null))>=.5f :
            (g.Stats.Gunship || Outguns(g,gun)) && g.Ready && !g.Damaged && Heard(g);

        // A launcher that takes it on from where its squad is or goes.
        bool Aims(Group g,Threat gun) => LauncherReady(g) && (picture.Takes(g.Reports[0].Position,Indoors(g),gun,g.ATWeapon) ||
            (g.EnRoute || g.Pending) && picture.Takes(g.Destination,
                g.Order==Intent.Garrison && g.Target>=0 && g.Target<buildings.Count ? buildings[g.Target] : null,gun,g.ATWeapon));

        // A tank is sent at anything, the other guns at what is no tank.
        static bool Outguns(Group g,Threat gun) => g.Stats.DirectArmor && !g.Stats.MountedGun && (g.Role==Role.Tank || !gun.Tank);

        static bool MarchOrder(Group g) => g.Order==Intent.Move || g.Order==Intent.Garrison && g.Target>=0;

        int OnPost(Group g,Town town,int tick)
        {
            int post=town.HeldBlock(g,tick,out bool marching);
            // A straggler still heading for the door does not displace the
            // sentries already at the assigned windows across a block edge.
            if (post<0 || !g.EnRoute || g.Reply==OrderReply.HeldUp || !marching && OnDuty(g) ||
                g.Order==Intent.Garrison && AtTarget(g)) return post;
            return MarchOrder(g) && town.BlockAt(g.Destination)==post ? post : -1;
        }

        bool CanRelieve(Group g,int tick,bool allowLow=false) => g.Party<0 && g.Ready && !g.Reserved && !g.Busy &&
            (!g.Stats.CanCapture || g.Reports.Length-g.Wounded-g.Dead>=2) &&
            g.ReportedAt>=0 && tick-g.ReportedAt<CommandPost.Expiry && !Notes(g).Recovering.HasValue &&
            g.Reports[g.LeaderSlot].CanReport && !g.PinnedDown && (allowLow || !g.LowAmmo) && !OnDuty(g);

        bool Challenged(Town.Observation report)
        {
            for (int b=0;b<Town.BlockCount;b++)
            {
                var block=report.Block(b);
                if (block==null) continue;
                if (block.Contested || block.Owner==own.Alliance && block.Claimant!=0) return true;
            }
            return false;
        }

        static Vector2 TownApproach(Town town,Vector2 point) => town.Contains(point) ? point :
            town.BlockCenter(Least<float>(Town.BlockCount,b=>(town.BlockCenter(b)-point).sqrMagnitude));

        // Repair restores the opening. Evicted guards still have to report back.
        internal static void TownDamage(Structure b,int tick)
        {
            for (int i=0;i<b.Holders.Length;++i)
            {
                if (b.Available(i)) continue;
                b.PostLostAt??=new int[b.Holders.Length];
                b.PostLostAt[i]=tick;
            }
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
                    if ((b.Center-towns[i].Center).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius) views[i].Buildings.Add(b);
            }
            for (int i=0;i<towns.Count;i++)
            {
                var view=views[i];
                view.Report=towns[i].Reported(own.Side,now);
                view.Challenged=towns[i].Contested || Challenged(view.Report);
                var center=towns[i].Center;
                var approach=ReportedApproach(center,i);
                // The yard soon closes the ring round its nearest town, and a truck on hand closes it elsewhere.
                // One squad then holds it.
                bool closing=towns[i].Owner==0 && !view.Challenged && !approach.HasValue &&
                    (Patrolled(i) || i==rearTown && now<180*Production.TicksPerSecond);
                view.Needed=closing ? 1 : view.Report.Required(own.Alliance);
                view.Known=Known(i);
                view.Exposed=Exposed(center);
                view.Unseen=Laws.Unseen(view.Exposed);
                view.Against=view.Known+Laws.Unseen(-view.Exposed);
                view.Seen=(approach,null,-1);
                if (!approach.HasValue) continue;
                var best=(int.MaxValue,int.MaxValue,int.MaxValue);
                Structure house=null;
                int window=-1;
                foreach (var b in view.Buildings)
                {
                    if (b.BuiltBy!=0 || !b.Holdable) continue;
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
                    }
                }
                if (house==null) continue;
                if (window<0)
                {
                    view.Seen.approach=null;
                    continue;
                }
                var outside=house.Port(window)+house.Facing(window)*9;
                view.Seen=(TownApproach(towns[i],outside),house,window);
            }
        }

        internal static int ReportedWindow(Structure house,in Sighting seen)
        {
            // Preserve the witnessed floor even after damage. Through will
            // reject a lost opening instead of crediting the room below it.
            if (seen.Post>=0) return house.HasPort(seen.Post) && house.Post(seen.Post)==seen.Position ? seen.Post : -1;
            var at=seen.Position;
            return Least<float>(house.Holders.Length,i=>(house.Post(i)-at).sqrMagnitude);
        }

        int NextBlock(Group g,int i)
        {
            if (towns[i].Gate) return towns[i].Approach(g,views[i].Taken,views[i].Report);
            var town=towns[i];
            if (i==rearTown && views[i].Taken==0 && town.Owner==0 && views[i].Needed==1) return town.Keystone(own.Side);
            return Least<(int,bool,float)>(Town.BlockCount,b=>
            {
                if ((views[i].Taken&(1<<b))!=0) return null;
                var block=views[i].Report.Block(b);
                int priority=(views[i].Relief&(1<<b))!=0 ? 0 : block==null ? 3 :
                    block.Owner==own.Alliance || block.Claimant==own.Alliance ? 1 :
                    block.Owner!=0 && block.Owner==town.Owner ? 2 :
                    block.Contested || block.Owner!=0 || block.Claimant!=0 ? 4 : 3;
                // When taking new ground, avoid sending the next squad where the last one was hit.
                var center=town.BlockCenter(b);
                return (priority,priority==3 && picture.Bled(center),((intercept ?? g.Position)-center).sqrMagnitude);
            });
        }

        // An intermediate stop reserves the destination, never the flag itself.
        Errand? Incoming(Group g) => MarchOrder(g) && g.Purpose!=MovePurpose.Direct &&
            Notes(g).Last is { } trip && trip.serial==g.Issued && trip.tick==g.OrderedAt &&
            (g.Pending || g.Reply!=OrderReply.Refused) ? trip : null;

        int IncomingTown(Group g) => Incoming(g)?.town ?? -1;

        // The quarter it was sent to hold, if it is still on its way there or there.
        (int town,int block) Bound(Group g) => Incoming(g) is { } trip ? (trip.town,trip.block) : (-1,-1);

        (int index,Vector2 goal) FailedTown(Group g)
        {
            if (FailedMove(g) is Vector2 goal)
            {
                var (assigned,block)=Bound(g);
                if (assigned>=0 && OnPost(g,towns[assigned],now)!=block) return (assigned,goal);
                for (int i=0;i<towns.Count;++i)
                    if (towns[i].Contains(goal) && !towns[i].Contains(g.Position)) return (i,goal);
            }
            return (-1,default);
        }

        // Keep the rest of the formation clear as well as the reported leader.
        void WarnOfFire(Group crew)
        {
            if (!crew.Ready || !crew.OnMission || !Profile.Indirect(crew.Role)) return;
            float radius=Skirmish.DangerClose+8+Skirmish.Barrage(crew.Role,crew.Equipment,
                Vector2.Distance(crew.Position,crew.MissionTarget),true,0).Radius;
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
                    if (gap>=standOff*standOff) continue;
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
            Notes(g).Post=null;
            var back=from-danger.point;
            float standOff=danger.radius+FireMargin;
            if (back.sqrMagnitude>=danger.radius*danger.radius && back.sqrMagnitude<=standOff*standOff) return from;
            back=Back(danger.point,from);
            if (!map.Routes.Nearest(from,Travel.Foot,out var start,4)) return from;
            for (int i=0;i<5;i++)
            {
                var dir=Turn(back,((i+1)/2)*(i%2==0 ? 45 : -45));
                var at=own.Size.Clamp(danger.point+dir*standOff);
                if (!Ground(at,start,out at) || CrossesFire(from,at,out _,nearest:false) || picture.ArmourCovers(at)) continue;
                return at;
            }
            return from;
        }

        // A correction can beat the order's acknowledgement back to the desk.
        bool DivertMarch(Group g) => g.Stats.Human && (g.Pending || g.EnRoute) && mortarWarnings.Count>0 &&
            Incoming(g).HasValue && DivertFromFire(g);

        bool DivertFromFire(Group g)
        {
            var (assigned,block)=Bound(g);
            if (mortarWarnings.Count==0 || g.Entry.Active || towns.Count>0 &&
                (assigned<0 || OnPost(g,towns[assigned],now)==block)) return false;
            var from=Departure(g);
            if (!CrossesFire(from,g.Destination,out var danger) ||
                assigned>=0 && towns[assigned].Contains(danger.point)) return false;
            // The leader reports a formation slot. Keep the ordered stop while that approach is still clear.
            if (Incoming(g) is { waiting:true } wait && SameGoal(g.Destination,wait.point) &&
                (g.Destination-danger.point).sqrMagnitude>=danger.radius*danger.radius &&
                !CrossesFire(from,wait.point,out _)) return true;
            var stop=WaitForFire(g,from,danger);
            if (stop!=g.Destination)
                QueueTask(g,new Direction(g.Id,stop,WaitForMortars),town:assigned,block:block,waiting:true);
            return true;
        }

        bool Defended(Group g,int index,int block) => views[index].Seen.approach.HasValue ||
            // A launcher still has to get within range of the reported gun.
            (LauncherReady(g) ? index==reportedTown : picture.Swept(towns[index].BlockCenter(block)));

        // The sides of a town that squads on their way in were bled from, and when. Not operations of its own: the
        // after-battle page reads those.
        readonly List<(int town,int side,int at)> bled=new();

        void NoteBloodied(Group g)
        {
            if (!g.EnRoute || Incoming(g) is not { town:>=0 and int town }) return;
            int side=Sector(towns[town].Center,g.Position);
            bled.RemoveAll(b=>b.town==town && b.side==side);
            bled.Add((town,side,now));
        }

        // What that costs a way in from there: as much as a failed attack on that side, and fading the same.
        float Bled(int town,Vector2 at)
        {
            int side=Sector(towns[town].Center,at);
            float cost=0;
            foreach (var b in bled)
                if (b.town==town && Mathf.Abs(b.side-side)<=1) cost+=1.3f*Mathf.Clamp01(1-(now-b.at)/12000f);
            return cost;
        }

        // One wide leg, then a screened position inside scoring range. Use the
        // same terrain and fire estimates as a flank without changing the attack plan.
        Vector2? TownFlank(Group g,int index,int block,Vector2 from,Vector2? failed=null)
        {
            var town=towns[index];
            var (approach,house,window)=views[index].Seen;
            var center=town.BlockCenter(block);
            bool launcher=LauncherReady(g);
            var vehicle=launcher && index==reportedTown ? reportedVehicle : null;
            var origin=vehicle?.At ?? intercept ?? town.Center;
            var back=from-origin;
            // Stage the launcher within firing distance, under cover on the flank, where nobody at the target makes out a man lying still.
            // The dark hides him from everybody but a reported thermal sight.
            float hidden=Laws.Eye.Still*(vehicle?.Report?.Vehicle?.Optics.Thermal==true ? 1 : ViewLeft(Faction.Union));
            float reach=launcher ? Mathf.Min(g.ATWeapon.Effective,hidden) : Town.SearchRadius+12;
            bool ambush=launcher && vehicle==null && intercept.HasValue;
            bool wide=back.sqrMagnitude>(reach+12)*(reach+12);
            back=Back(origin,from);
            if (!map.Routes.Nearest(from,Travel.Foot,out var start,4)) return null;
            var armour=launcher ? null : picture.CoveringArmour(center);
            var threat=vehicle?.At ?? approach ?? armour?.At ?? origin;
            float best=float.NegativeInfinity;
            Vector2? chosen=null;
            // At a pickup a sheltered side street can serve as the flank itself.
            bool pickup=wide && !launcher && evacuationDriver!=null && own.EvacuationTruck<0;
            for (int i=wide && vehicle==null && !pickup ? 1 : 0;i<=4;i++)
            {
                float angle=i==0 ? 0 : (i<=2 ? 45 : 75)*(i%2==0 ? 1 : -1);
                bool street=pickup && i==0;
                var at=street ? town.OuterPost(block) : own.Size.Clamp((wide ? origin : center)+Turn(back,angle)*(wide ? reach : 12));
                if (!Ground(at,start,out at) || failed.HasValue && SameGoal(at,failed.Value) ||
                    CrossesFire(from,at,out _,nearest:false) ||
                    (wide && !street ? picture.ArmourCovers(at) : town.BlockAt(at)!=block || !OpenStation(at,null)) ||
                    street && (!picture.OutOfSight(at) || !Road(evacuationDriver,at).HasValue) ||
                    ambush && (!picture.InView(at,origin) || (at-origin).sqrMagnitude>g.ATWeapon.Effective*g.ATWeapon.Effective)) continue;
                // The dangerous stretch is between the gun's reach and the launcher's,
                // even when the midpoint of a reinforcement march is far outside both.
                var mid=vehicle==null ? Vector2.Lerp(from,at,.5f) :
                    Vector2.MoveTowards(at,from,Mathf.Max(0,map.SightLimit(now,vehicle.Reach)-g.ATWeapon.Range));
                float score=-(picture.Danger(at)+picture.Danger(mid))*25-Mathf.Abs(angle)*.12f;
                if (wide) score-=Vector2.Distance(at,center)*.2f+25*Bled(index,at);
                if (score+60<=best) continue;
                float cover=vehicle!=null ? FlankCover(threat,at,armour:vehicle) : FlankCover(threat,at,house,window);
                if (score+10*(cover+3)<=best) continue;
                score+=10*(cover+(vehicle!=null ? FlankCover(threat,mid,armour:vehicle) : FlankCover(threat,mid,house,window)));
                if (score<=best) continue;
                best=score;
                chosen=at;
            }
            if (launcher) return chosen ?? center;
            if (chosen.HasValue || armour==null) return chosen;
            // No screened angle. Close only to the edge of the reported gun's reach.
            var hold=Vector2.MoveTowards(armour.At,from,map.SightLimit(now,armour.Reach)+12);
            if (!Ground(hold,start,out hold) || failed.HasValue && SameGoal(hold,failed.Value) ||
                picture.ArmourCovers(hold)) return null;
            return hold;
        }

        bool CloseTo(Vector2 at,int index,int block) => (at-towns[index].BlockCenter(block)).sqrMagnitude<80*80;

        bool AtTownEdge(Vector2 point,int i) =>
            (point-towns[i].Center).sqrMagnitude<=Laws.Square(Town.SearchRadius+Skirmish.SmokeRange);

        // Smoke goes up between a squad on its way into a town and whoever was reported there.
        Vector2? CrossingThreat(Group g,Vector2 goal,Vector2 crossing) =>
            Notes(g).Last is { town:>=0 and int i, waiting:false } && views[i].Seen.approach is Vector2 threat &&
            g.Garrison<0 && g.Stats.CanCapture && !map.Sheltered(crossing) && AtTownEdge(crossing,i) &&
            Vector2.Dot(goal-g.Position,threat-g.Position)>0 ? threat : null;

        bool SendToTown(Group g,int index,int block,Vector2? station=null,bool walk=false)
        {
            if (!walk && !station.HasValue && Ride(g,index,block)) return true;
            var town=towns[index];
            string reason=town.Owner==own.Alliance ? "Reinforce town" : town.Owner!=0 ? "Retake town" : "Secure town";
            var from=Departure(g);
            bool defended=Defended(g,index,block);
            // Squads go into a defended town together. It finishes its way to the edge, and waits there.
            if (!station.HasValue && defended && town.Owner!=own.Alliance && AwaitsPartner(g,index,from))
            {
                if (g.EnRoute && !town.Contains(g.Destination) && !picture.ArmourCovers(g.Destination)) return true;
                if (!g.EnRoute)
                {
                    if (g.Garrison<0 && g.Task!=WaitForOthers)
                        QueueTask(g,new Direction(g.Id,g.Position,WaitForOthers,front:(town.Center-g.Position).normalized),town:index,block:block,waiting:true);
                    return true;
                }
            }
            // From close by, go straight into a house of the quarter. A squad that stops at the corner
            // first is still in the street when the other side turns up, or in view of its windows.
            if (!station.HasValue && g.Stats.CanCapture && (!defended || index!=reportedTown || !LauncherReady(g)) &&
                CloseTo(from,index,block) &&
                TownShelter(g,index,block:block,watched:FarRoad(index),unseen:defended) is Structure post &&
                !CrossesFire(from,post.Door,out _))
            {
                if (!AtOrHeadingTo(g,post.Door)) QueueTask(g,new Direction(g.Id,post.Door,reason,post.Id),town:index,block:block);
                return true;
            }
            var goal=station ?? (defended ?
                TownFlank(g,index,block,from) ?? from : town.BlockCenter(block));
            if (!town.Contains(goal)) reason="Approach town from cover";
            // The barrage on that town itself holds nobody up. The crew ends it when they come close.
            bool waiting=CrossesFire(from,goal,out var danger) && !town.Contains(danger.point);
            if (waiting)
            {
                goal=WaitForFire(g,from,danger);
                reason=WaitForMortars;
            }
            // Nobody walks up to a town in front of a tank he can do nothing to, one squad after another. That is for the guns and
            // the launchers, and they wait for them close by. One that shifts a little there is no safer than one that stands.
            if (!waiting && g.Stats.CanCapture)
                foreach (var t in picture.Threats)
                    if (t.Armour && ShortOfSight(g,t,goal) is Vector2 hidden)
                    {
                        if (Hides(g)) return true;
                        goal=hidden;
                        reason=OutOfSight;
                    }
            if (!g.EnRoute && goal==from) return false;
            if (!AtOrHeadingTo(g,goal)) QueueTask(g,new Direction(g.Id,goal,reason),town:index,block:block,waiting:waiting);
            return true;
        }

        const string WaitForOthers="Wait for the others";

        // Whether another squad bound for this town is still on its way up, far enough behind to be worth waiting for. Only
        // at the town's edge and out of their guns, only while it gets on, and never with a fight going on for one of ours.
        bool AwaitsPartner(Group g,int index,Vector2 from)
        {
            var town=towns[index];
            if (!g.Stats.CanCapture || LauncherReady(g) || Engaged(g) || town.Contains(from) ||
                (from-town.Center).sqrMagnitude>Laws.Square(Town.SearchRadius+40) || picture.UnderGuns(from)) return false;
            // Closer behind than this they arrive as one.
            float mine=Walk(g,from,town.Center)+5;
            bool coming=false;
            foreach (var other in desk.Units)
            {
                if (other==g || !other.Ready) continue;
                bool bound=IncomingTown(other)==index;
                // A fight in the town, on the way to it or beside the one waiting, whoever of ours is in it.
                if (!bound && !town.Contains(other.Position) &&
                    (other.Position-g.Position).sqrMagnitude>=Person.RifleRange*Person.RifleRange) continue;
                if (Engaged(other)) return false;
                coming|=bound && other.Stats.CanCapture && !town.Contains(other.Position) && other.Riding==null && !LauncherReady(other) &&
                    (other.Pending || Advancing(other,index) || Notes(other).Last is { waiting:true }) &&
                    Walk(other,other.Position,town.Center)>mine;
            }
            return coming;
        }

        bool OpenStation(Vector2 point,Vector2? failed) =>
            (!failed.HasValue || !SameGoal(point,failed.Value)) && !picture.ArmourCovers(point) && ClearOfBuildings(point,0);

        bool ClearOfBuildings(Vector2 point,float margin)
        {
            // The planning map predates new works. Only exclude known footprints.
            for (int i=0;i<buildings.Count;i++)
            {
                var b=buildings[i];
                if ((b.BuiltBy==0 || b.BuiltBy==own.Side || b.Service?.SeenBy(own.Side)==true) &&
                    b.Contains(point,margin)) return false;
            }
            return true;
        }

        Vector2? RetryStation(Group g,Town town,Vector2 failed,int block)
        {
            var center=town.BlockCenter(block);
            var step=(failed==center ? g.Position-center :
                Vector2.Perpendicular(failed-center)).normalized*12;
            if (step==Vector2.zero) step=Vector2.up*12;
            for (int i=0;i<8;++i)
            {
                var point=center+Turn(step,i*45);
                if (!map.Routes.NearestReachable(Departure(g),point,Travel.Foot,out point,5)) continue;
                if (town.BlockAt(point)==block && !AtOrHeadingTo(g,point) && OpenStation(point,failed)) return point;
            }
            return null;
        }

        // Allied squad numbers overlap ours. Use only their roll call, never our squad notes.
        static int AlliedPost(Group ally,Town town,int tick)
        {
            if (!ally.Stats.CanCapture || !ally.Ready || ally.Pending || ally.EnRoute || ally.Busy || ally.Entry.Active ||
                ally.PinnedDown || ally.LowAmmo || OnDuty(ally)) return -1;
            int block=town.HeldBlock(ally,tick,out bool marching);
            return marching ? -1 : block;
        }

        // Fresh relief takes over. Between two fit guards the higher yard draw stays, whichever seat it has.
        bool KeepsPost(Group guard,Group other,Town town,int block,int tick)
        {
            uint Lot(Group g) => Skirmish.Lot(seed,Skirmish.Home(layout,g.Side));
            return AlliedPost(guard,town,tick)==block && (AlliedPost(other,town,tick)!=block || Lot(guard)>Lot(other));
        }

        bool YieldsToAlly(Group guard,CommandPost reports,Town town,int block,int tick) =>
            reports.Ally!=null && reports.Ally.Units.Exists(ally=>KeepsPost(ally,guard,town,block,tick));

        // A section waiting for relief still holds the flag. Leave its post
        // open in the plan until another section actually reports in there.
        (int town,int block)? UnrelievedPost(Group guard,CommandPost reports,int tick,Structure destination=null,Town staying=null)
        {
            if (towns.Count==0 || !guard.Stats.CanCapture) return null;
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                if (town==staying) continue;
                int block=OnPost(guard,town,tick);
                // An accepted march commits the guard, but only a reported arrival can relieve it.
                if (block<0 && guard.EnRoute && !guard.Pending && Incoming(guard) is { } trip && trip.town==i &&
                    guard.Reply is not (OrderReply.HeldUp or OrderReply.Unreachable) && !FailedMove(guard).HasValue)
                    block=trip.block;
                if (block<0 || destination!=null && TownPost(town,destination,block)) continue;
                if (YieldsToAlly(guard,reports,town,block,tick)) continue;
                // If both sections are short, send one back at a time.
                if (!reports.Units.Exists(g=>g!=guard && g.Stats.CanCapture && !g.Pending && !g.Entry.Active && !StalledEntry(g) &&
                    CanRelieve(g,tick,guard.LowAmmo && g.Id<guard.Id) && !PlayerOrder(g) && OnPost(g,town,tick)==block &&
                    (!NeedsRest(g) || g.Id<guard.Id && NeedsRest(guard)))) return (i,block);
            }
            return null;
        }

        // Whether going there leaves a post open that nobody else holds.
        bool LeavesPost(Group g,Vector2 at) => UnrelievedPost(g,desk,now) is { } post && towns[post.town].BlockAt(at)!=post.block;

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

        bool Watches(int index,Vector2 from,Group unit)
        {
            var (point,house,window)=views[index].Seen;
            if (!point.HasValue) return true;
            var stance=from==unit.Position ? unit.Reports[unit.LeaderSlot].Stance : Stance.Stand;
            float height=Skirmish.BodyHeight(map,from,unit.Stats.Human,stance);
            if (house!=null) return Look.Through(map,house,window,from,height,planning:Planning);
            return map.ClearView(from,height,point.Value,Skirmish.BodyHeight(map,point.Value,true,Stance.Stand),Planning);
        }

        bool Watches(int index,Structure b)
        {
            var (point,house,window)=views[index].Seen;
            if (!point.HasValue) return true;
            float height=house==null ? Skirmish.BodyHeight(map,point.Value,true,Stance.Stand) : 0;
            for (int i=0;i<b.Holders.Length;++i)
                if (Look.Through(map,b,i,point.Value,height,house,window,planning:Planning)) return true;
            return false;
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

        bool NearbyCover(Group g,Vector2 at) => (at-g.Position).sqrMagnitude<=Laws.Square(Skirmish.BuildingStandoff) &&
            !picture.UnderGuns(at) && Unseen(g.Position,at);

        Structure TownShelter(Group g,int index,bool postOnly=false,int block=-1,Vector2? watched=null,bool unseen=false,bool nearby=false)
        {
            var town=towns[index];
            var rooms=views[index].Buildings;
            if (!map.Routes.Nearest(Departure(g),Travel.Foot,out var start,4)) return null;
            int best=Least<(int,int,float)>(rooms.Count,i=>
            {
                var b=rooms[i];
                bool post=b.CrewWork && b.BuiltBy==own.Side;
                if (!post && (postOnly || b.BuiltBy!=0 || !Structure.Enterable(b.Model))) return null;
                float distance=(b.Door-(nearby ? g.Position : town.Center)).sqrMagnitude;
                if (nearby && b.Capacity<g.Present) return null;
                return (CrewOverflow(g,b),post ? 0 : 1,distance);
            },fits:i=>rooms[i] is var b &&
                !(watched is Vector2 road && (picture.InView(road,b.Door) || picture.InView(town.Center,b.Door))) &&
                TownPost(town,b,block) && !Blocked(g,b) && !picture.ArmourCovers(b.Door) && map.Routes.Reachable(start,b.Door,Travel.Foot) &&
                !Hostile(b) && (nearby ? NearbyCover(g,b.Door) : !unseen || !picture.UnderGuns(b.Door)) &&
                ((unseen || nearby) && g.Role!=Role.Sniper || Watches(index,b)));
            return best<0 ? null : rooms[best];
        }

        // A fresh guard with nobody about holds its fire for whoever comes, once for each post it takes. Launcher
        // teams choose their own moment.
        void LieInWait(Group g)
        {
            var notes=Notes(g);
            if (g.Garrison<0 && g.TrenchPosts==null || g.Pending || notes.Lain==g.Issued+1 || !g.Stats.CanCapture ||
                Profile.TankHunter(g.Role) || g.ArmedLauncher || Engaged(g)) return;
            notes.Lain=g.Issued+1;
            Ambushes.Add(g.Id);
        }

        void HoldTown(Group g,int index,int block)
        {
            bool stalled=StalledEntry(g);
            var blocked=FailedMove(g);
            if (g.Entry.Active || g.PinnedDown || OnDuty(g) || !CanTask(g,300,false) ||
                g.Order==Intent.Move && !ReportedTask(g,out _)) return;
            var town=towns[index];
            if (!views[index].Seen.approach.HasValue) LieInWait(g);
            // Finish our own trip to the block in cover instead of waiting in the street for
            // the last marcher's roll call. Leave other destinations and active fights alone.
            bool arriving=g.EnRoute && !stalled && !blocked.HasValue;
            bool engaged=views[index].Seen.house==null ? Engaged(g) : g.RecentFire(now);
            bool nearby=arriving || engaged;
            if (nearby)
            {
                if (g.Posted || engaged && (!g.UnderFire || arriving)) return;
                if (arriving && (Bound(g)!=(index,block) || g.Destination!=town.BlockCenter(block))) return;
                foreach (ref readonly var p in g.Reports)
                    if (p.CanReport && (p.Firing || p.Sheltered || p.InTrench ||
                        !arriving && p.Duty!=Duty.Waiting)) return;
            }
            bool contact=views[index].Seen.approach.HasValue;
            if ((!g.Posted || !contact) && GuardTrench(g,index,block,nearby)) return;
            // Leave window changes to the occupants. With the enemy about nobody leaves a house for a better one:
            // they are shot on the way. Only the town's own outpost is worth the walk, and only on a street that is ours.
            bool posted=g.Posted && !stalled;
            if (posted && (contact || !ReportedTask(g,out _) || g.Garrison<0 || g.Garrison>=buildings.Count ||
                buildings[g.Garrison].CrewWork || !views[index].Report.SecureFor(own.Alliance))) return;
            if (TownShelter(g,index,postOnly:posted,block:block,nearby:nearby) is Structure best)
            {
                var order=new Direction(g.Id,best.Door,best.CrewWork ? NamedTask("Man ",best.Name) : "Hold town",best.Id);
                // A member still there does not cancel the rest of the squad's blocked trip.
                if (stalled && g.Garrison==best.Id) QueueTask(g,order);
                else Task(g,order,300);
                return;
            }
            if (nearby || posted || !stalled && !contact && !views[index].Report.SecureFor(own.Alliance)) return;

            var center=town.BlockCenter(block);
            var toward=((views[index].Seen.approach ?? EnemyYard(center))-center).normalized;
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
                    (map.OnRoad(at)?8:0)-picture.Danger(at)*4;
                if (score<=top || !OpenStation(at,blocked) || !Watches(index,at,g)) continue;
                top=score;
                station=at;
            }
            if (station.HasValue) Task(g,new Direction(g.Id,station.Value,"Hold town"),300);
        }

        // Who keeps his post or his way there comes first, then the plan for the whole army, then whoever is free.
        // Orders reserve a destination for planning. Only reports release a guard.
        void TownOrders()
        {
            foreach (var view in views) view.Taken=0;
            placed.Clear();
            RunLifts();
            EscortRelief();
            KeepPending();
            HuntAtTown();
            KeepRiders();
            SendRaiders();
            KeepResting();
            int crossing=now==1 && armour.Count>0 && towns.Count>1 ? MeetingPoint() : -1;
            PlanTowns(crossing);
            ExploitOpening();
            Release();
            for (int i=0;i<towns.Count;++i) GuardTown(i);
            KeepTravellers();
            available.AddRange(leaving);
            RideOn();
            StaffOutposts();
            // Let a fresh section take over first, regardless of roster order.
            // Without relief, try another approach to the same flag.
            FillTowns(retry:false);
            FillTowns(retry:true);
            StageExcavator();
            // The capture lift has first call on seats. Send one remaining gun to watch the crossing.
            Group screen=crossing>=0 && OpeningTown>=0 ? ScreenCrossing(crossing) : null;
            foreach (var g in armour)
                if (g!=screen && !g.Pending && !Attacking(g)) SupportTown(g);
            // The guns soften the town the fight is about.
            if (Front() is >=0 and var front && towns[front].Owner!=own.Alliance) Repulsed(front);
        }

        void Post(Group g,int i,int block)
        {
            if (block<0) return;
            views[i].Taken|=1<<block;
            placed[g]=(i,block);
        }

        // The same for one of those still free, who then isn't any more.
        void PostFree(int j,int i,int block)
        {
            Post(available[j],i,block);
            available.RemoveAt(j);
        }

        void KeepRiders()
        {
            foreach (var trip in trips)
                if (trip is Lift lift)
                    foreach (var (squad,block) in lift.Riders)
                    {
                        Post(squad,lift.Town,block);
                        available.Remove(squad);
                    }
        }

        void KeepPending()
        {
            foreach (var g in desk.Units)
            {
                if (!g.Pending || !MarchOrder(g) || !CanRelieve(g,now) || NeedsRest(g) || Riding(g)) continue;
                var (assigned,block)=Bound(g);
                DivertFromFire(g);
                if (!g.Stats.CanCapture) continue;
                if (assigned>=0) Post(g,assigned,block);
                else for (int i=0;i<towns.Count;++i) Post(g,i,towns[i].BlockAt(g.Destination));
            }
        }

        void HuntAtTown()
        {
            if (reportedTown<0) return;
            firingLines.Clear();
            for (int j=0;j<available.Count && firingLines.Count<2;j++)
            {
                var g=available[j];
                if (!LauncherReady(g) || !CanRelieve(g,now)) continue;
                // A seat in a truck still on its way is no reason to miss a local shot.
                var lift=SeatOf(g);
                if (lift is { Leg:not Leg.Meet } || g.Riding!=null || g.Boarding!=null) continue;
                // Whoever holds the town, and whoever is near.
                int block=OnPost(g,towns[reportedTown],now);
                if (block<0 && (g.Position-reportedVehicle.At).sqrMagnitude>HuntRange*HuntRange) continue;
                if (block<0 && Notes(g).Last is { } sent && sent.town==reportedTown) block=sent.block;
                if (block<0) block=Mathf.Max(0,NextBlock(g,reportedTown));
                if (!Hunt(g,reportedVehicle,out var order)) continue;
                lift?.Riders.RemoveAll(r=>r.squad==g);
                if (order is Direction go)
                {
                    if (go.Building>=0 && towns[reportedTown].BlockAt(go.Point) is >=0 and int held) block=held;
                    QueueTask(g,go,town:reportedTown,block:block);
                }
                PostFree(j--,reportedTown,block);
            }
            // While somebody sees it the guns no town needs just now get the order to attack it together, a tank for anything,
            // the others for what is no tank. Each crew finds its own place to fire from.
            if (!picture.Contacts.TryGetValue(reportedVehicle.Key,out var seen) || !desk.IsContact(seen,now)) return;
            bool Free(Group g) => Outguns(g,reportedVehicle) && !Attacking(g) &&
                !g.Pending && !g.Damaged && !Engaged(g) && CanTask(g,300,true) &&
                (SupportingTown(g) is var post && (post<0 || post==reportedTown || !views[post].Seen.approach.HasValue));
            var guns=armour.FindAll(g=>!Stranded(g) && (Attacking(g) || Free(g)));
            float together=Together(guns,seen.Position,1);
            foreach (var g in guns)
                if (!Attacking(g) && DriveTime(g,g.Position,seen.Position) is var drive && drive<=together && drive>=together-5)
                    QueueTask(g,Direction.Engage(g.Id,seen),town:reportedTown);
        }

        // A raid team goes after what is parked anywhere, not only at a town: the gun, vehicle or grounded helicopter that
        // is likeliest still within reach of its launchers by the time it gets there, and at least as likely as not. Whoever
        // has dug in stays longest, and a ride makes the way short.
        void SendRaiders()
        {
            for (int j=available.Count-1;j>=0;j--)
            {
                var g=available[j];
                if (!g.Stats.Raid || !LauncherReady(g) || !CanRelieve(g,now)) continue;
                raidTargets.Clear();
                foreach (var t in picture.Heavy.Seen)
                    if (There(t,Journey(g,g.Position,t.At,g.Stats,null)) is >=.5f and var there)
                        raidTargets.Add((t,Style==Habit.Nadir && t.Still ? there*(1+Preference) : there));
                raidTargets.Sort(static (a,b)=>(-a.rank,a.target.Key).CompareTo((-b.rank,b.target.Key)));
                bool engaged=Engaged(g);
                foreach (var (target,_) in raidTargets)
                {
                    // Who has it in his sights already stays and fires, even with others about.
                    if (!picture.Takes(g.Reports[0].Position,Indoors(g),target,g.ATWeapon) || !desk.Contacts.TryGetValue(target.Key,out var seen) || !desk.IsContact(seen,now))
                    {
                        firingLines.Clear();
                        if (engaged || !Hunt(g,target,out var order)) continue;
                        if (order is Direction go && !RideToRaid(g,go))
                        {
                            // On foot it may be too far.
                            if (There(target,Laws.MarchTime(g.Stats.Speed,Vector2.Distance(g.Position,go.Point),g.Tired))<.5f) continue;
                            QueueTask(g,go);
                        }
                    }
                    available.RemoveAt(j);
                    break;
                }
            }
        }

        readonly List<(Threat target,float rank)> raidTargets=new();

        // The chance that a raid team which needs so many seconds still finds it within reach of its launchers.
        float There(Threat t,float seconds)
        {
            var launcher=InfantryKit.For(own.Faction).LightLauncher;
            return t.Report is Sighting { ByEar: false } seen && launcher.Suits(seen.Vehicle,seen.Airborne) ?
                Laws.ReportChance(seen,now+Mathf.CeilToInt(seconds*Production.TicksPerSecond),launcher.Effective) : 0;
        }

        // Under way to where it can fire at somebody.
        static bool Attacking(Group g) => g.EnRoute && g.Purpose==MovePurpose.Attack;

        // A patrol resting partway through another town still has a destination.
        // Reserve its assigned block until it resumes, without claiming the stop.
        void KeepResting()
        {
            for (int j=available.Count-1;j>=0;j--)
            {
                var g=available[j];
                if (g.EnRoute || g.Reply!=OrderReply.Acknowledged || g.Reports[g.LeaderSlot].Duty!=Duty.Resting ||
                    !CanRelieve(g,now) || Engaged(g)) continue;
                var (assigned,block)=Bound(g);
                if (assigned>=0 && !towns[assigned].Contains(g.Position)) PostFree(j,assigned,block);
            }
        }

        // Whoever the plan sends elsewhere no longer counts where he stands or was bound for.
        void Release()
        {
            leaving.Clear();
            foreach (var p in townPlan.Army)
            {
                if (p.Squad==null || !p.Holds || p.Town<0) continue;
                bool turns=p.Squad.EnRoute && p.Start>=0 && p.Town!=p.Start;
                if (Hesitates(p.Squad,turns) || p.Town==p.Start || !OrderDue(p.Squad) ||
                    !available.Remove(p.Squad)) continue;
                leaving.Add(p.Squad);
                if (turns) NoteTurn(p.Squad);
            }
        }

        void GuardTown(int i)
        {
            // Guard selection and pairing read the same roll call.
            // Only removals can change the candidate list within one town.
            System.Span<sbyte> reportedBlock=stackalloc sbyte[desk.Units.Count];
            var town=towns[i];
            bool quiet=views[i].Report.SecureFor(own.Alliance);
            // A house they hold is left to whoever has its windows in view. Only people in the open are gone to see.
            var approach=views[i].Seen.approach;
            var spotted=views[i].Seen.house==null ? approach : null;
            Group guard=null,checking=null;
            int guardBlock=-1;
            var best=(int.MaxValue,int.MaxValue,int.MaxValue);
            for (int j=0;j<available.Count;++j)
            {
                var g=available[j];
                bool respondingHere=spotted is Vector2 at && SentTo(g,at) && !FailedMove(g).HasValue;
                if (respondingHere) checking??=g;
                int block=OnPost(g,town,now);
                if (block>=0 && quiet && !approach.HasValue && YieldsToAlly(g,desk,town,block,now)) block=-1;
                reportedBlock[g.Id]=(sbyte)block;
                if (block<0) continue;
                // A local garrison order moves even a separated patrol.
                if (UnrelievedPost(g,desk,now,staying:town) is { } other)
                {
                    if (!town.Contains(g.Position)) continue;
                    views[other.town].Relief|=1<<other.block;
                    PostFree(j--,i,block);
                }
                bool keep=g.Posted || quiet && Notes(g).LightDuty ||
                    approach.HasValue && !g.EnRoute && !CanCheckApproach(g);
                bool spare=approach.HasValue && g.EnRoute || reportedTown>=0 && reportedTown!=i && LauncherReady(g);
                // Don't swap the guard and reserve as they spread out.
                var rank=(g.PinnedDown ? 2 : respondingHere ? 1 : 0,keep ? 0 : spare ? 2 : 1,g.Id);
                if (rank.CompareTo(best)>=0) continue;
                guard=g;
                guardBlock=block;
                best=rank;
            }
            views[i].Guard=guard;
            if (guard==null) return;
            if (available.Remove(guard))
            {
                Post(guard,i,guardBlock);
                HoldTown(guard,i,guardBlock);
            }
            // A guard can investigate within its own block.
            int guarded=1<<guardBlock;
            for (int j=0;j<available.Count;j++)
            {
                var g=available[j];
                int block=reportedBlock[g.Id];
                if (block<0 || (guarded&(1<<block))!=0 || !town.Contains(g.Position)) continue;
                guarded|=1<<block;
                PostFree(j--,i,block);
                if (g==checking) continue;
                if (checking==null && spotted is Vector2 at && town.BlockAt(at)==block && CheckApproach(g,at)) checking=g;
                else HoldTown(g,i,block);
            }
            if (spotted is Vector2 point)
            {
                // Keep an accepted response ahead of a newly arrived spare.
                if (checking!=null)
                {
                    if (available.Remove(checking)) Post(checking,i,town.BlockAt(checking.Destination));
                    return;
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
                    int block=town.BlockAt(point);
                    if (block<0 || views[i].Posts<views[i].Needed && (views[i].Taken&(1<<block))!=0 || !CheckApproach(spare,point)) continue;
                    PostFree(j,i,block);
                    break;
                }
            }
        }

        // Account for accepted trips before assigning anyone who is free.
        // Otherwise a fresh group can take an existing destination just
        // because its report is earlier in the list.
        void KeepTravellers()
        {
            for (int j=available.Count-1;j>=0;j--)
            {
                var g=available[j];
                var (assigned,block)=Bound(g);
                if (g.EnRoute && DivertFromFire(g)) { PostFree(j,assigned,block); continue; }
                if (!CanRelieve(g,now) || g.Entry.Active || Engaged(g) || g.EnRoute && !MarchOrder(g) && !Arriving(g))
                {
                    // Held up on the way, it may never get there. Close by its own quarter it is there, shooting or not.
                    if (assigned>=0 && CloseTo(g.Position,assigned,block)) Post(g,assigned,block);
                    available.RemoveAt(j);
                    continue;
                }
                if (assigned>=0 && !g.EnRoute && !towns[assigned].Contains(g.Destination) &&
                    !FailedMove(g).HasValue && (!CanTask(g,200,false) ||
                    assigned==reportedTown && LauncherReady(g) && SendToTown(g,assigned,block)))
                {
                    PostFree(j,assigned,block);
                    continue;
                }
                if (!g.EnRoute || Arriving(g) || g.Reply==OrderReply.HeldUp || FailedTown(g).index>=0) continue;
                if (assigned>=0 && !towns[assigned].Contains(g.Position) && CanTask(g,100,true) &&
                    (Notes(g).Last.Value.point==towns[assigned].BlockCenter(block) &&
                        Defended(g,assigned,block) || !LauncherReady(g) && picture.ArmourCovers(g.Destination)))
                {
                    SendToTown(g,assigned,block);
                    PostFree(j,assigned,block);
                    continue;
                }
                for (int i=0;i<towns.Count;i++)
                {
                    if (assigned>=0 && assigned!=i) continue;
                    int there=assigned>=0 ? block : towns[i].BlockAt(g.Destination);
                    if (assigned<0 && there<0) continue;
                    if (!g.Posted && views[i].Guard!=null && views[i].Report.SecureFor(own.Alliance) &&
                        (views[i].Taken&(1<<there))!=0 && !views[i].Seen.approach.HasValue) continue;
                    PostFree(j,i,there);
                    break;
                }
            }
        }

        // A squad that came in its own carrier rides on in it.
        void RideOn()
        {
            foreach (var g in desk.Units)
            {
                if (!MountedArrival(g)) continue;
                int index=townPlan.Of(g), block=index<0 ? -1 : NextBlock(g,index);
                if (block>=0 && Ride(g,index,block)) Post(g,index,block);
            }
        }

        void FillTowns(bool retry)
        {
            foreach (var g in available)
            {
                if (!CanTask(g,200,false) || g.Posted && !StalledEntry(g) && (g.EnRoute || !ReportedTask(g,out _))) continue;
                var (failed,goal)=FailedTown(g);
                if (retry!=(failed>=0)) continue;
                int index=townPlan.Of(g);
                Vector2? station=null;
                // After a second blocked entry, prefer another unstaffed
                // objective. If none is open, give the route time to clear.
                int block=index<0 ? -1 : NextBlock(g,index);
                if (retry && views[failed].Posts<views[failed].Needed)
                {
                    var missed=towns[failed];
                    int target=NextBlock(g,failed);
                    if (target>=0 && (goal==missed.BlockCenter(target) || index<0 && CanTask(g,600,false)))
                    {
                        station=Defended(g,failed,target) ? TownFlank(g,failed,target,Departure(g),goal) :
                            RetryStation(g,missed,goal,target);
                        if (station.HasValue) { index=failed; block=target; }
                    }
                }
                if (index<0) continue;
                var town=towns[index];
                if (block<0)
                {
                    // Cover the pickup road from separate houses or the near edge, leaving the occupied blocks alone.
                    if (towns.Count==1 && !town.Gate && !g.EnRoute && !g.Posted && !Tied(g) &&
                        !UnrelievedPost(g,desk,now).HasValue)
                        Reserve(g,town);
                    continue;
                }
                if (OnPost(g,town,now)==block) HoldTown(g,index,block);
                else if (!SendToTown(g,index,block,station))
                {
                    // Nobody could get there now. Until then he stays on the post he has.
                    index=TownOf(g);
                    block=index<0 ? -1 : OnPost(g,towns[index],now);
                }
                Post(g,index,block);
            }
        }

        void Reserve(Group g,Town town)
        {
            if (TownShelter(g,0,unseen:true) is Structure room && !CrossesFire(g.Position,room.Door,out _))
            {
                Task(g,new Direction(g.Id,room.Door,"Cover the pickup",room.Id),200);
                return;
            }
            var road=intercept ?? town.Center;
            var rear=Vector2.MoveTowards(town.Center,home,Town.SearchRadius);
            bool Free(Vector2 point) => !Taken(g,point) && !Orders.Exists(order=>order.Group>=0 &&
                (order.Point-point).sqrMagnitude<Laws.Square(Skirmish.Camp(g.Stats)+Skirmish.Camp(desk.Units[order.Group].Stats))) &&
                !picture.UnderGuns(point) && !CrossesFire(g.Position,point,out _);
            if (map.Routes.NearestReachable(Departure(g),rear,Travel.Foot,out var at,accept:Free))
                Task(g,new Direction(g.Id,at,"Stand by for relief",front:(road-at).normalized),200);
        }

        // Stage the excavator behind the first patrol approaching the centre.
        // Construction itself still needs a secure town and a real crew.
        void StageExcavator()
        {
            if (MachineJobs!=0 || Ready(Works.ForwardBase) ||
                picture.Contacts.Count!=0 || Orders.Exists(d=>d.Kind is Directive.Refit or Directive.Build or Directive.Line)) return;
            for (int i=0;i<towns.Count;i++)
            {
                var town=towns[i];
                if (views[i].Posts<views[i].Needed || !Crossroads(i) || town.Owner!=0 ||
                    views[i].Challenged || views[i].Seen.approach.HasValue) continue;
                var rear=Vector2.MoveTowards(town.Center,home,Town.SearchRadius);
                foreach (var g in desk.Units)
                    if (g.Stats.Excavates && g.Ready && !g.ActiveOrder && !PlayerOrder(g) &&
                        (g.Position-rear).sqrMagnitude>25*25 && CanTask(g,600,false) &&
                        map.Routes.NearestReachable(g.Position,rear,Travel.Wheel,out var at,12))
                    {
                        Task(g,new Direction(g.Id,at,"Follow town patrol"),600);
                        break;
                    }
            }
        }

        int MeetingPoint()
        {
            // Compare the quickest approaches on opposite sides of the line between the yards.
            // A public lot per approach, discounted by the farther yard's drive. No enemy orders enter the choice.
            var across=Vector2.Perpendicular(OpponentYard-home);
            float Flank(Vector2 at) => Vector2.Dot(at-home,across);
            float Approach(Vector2 at) => Mathf.Max(Vector2.Distance(home,at),Vector2.Distance(OpponentYard,at));
            int other=Least<float>(towns.Count,j=>Flank(towns[j].Center)*Flank(middle)<0 &&
                j!=rearTown && !TheirRear(j) && Quiet(j) && towns[j].Owner==0 ? Approach(towns[j].Center) : null);
            return Least<float>(towns.Count,i=>
            {
                if (i!=other && !Crossroads(i) || !Quiet(i) || towns[i].Owner!=0) return null;
                var at=towns[i].Center;
                uint draw=Skirmish.Lot(seed,at);
                return -(1-Dice.Roll(ref draw))/Approach(at);
            });
        }

        // Pair free reserves only where the reported opposition is lighter than the pair.
        void ExploitOpening()
        {
            if (available.Count==0 || armour.Count==0) return;
            foreach (var c in picture.Contacts.Values)
            {
                if (c.Airborne || !DroneReport(c,now)) continue;
                for (int i=0;i<towns.Count;i++)
                {
                    if (!towns[i].Contains(c.Position) || towns[i].Owner==own.Alliance) continue;
                    TownPlan.Place foot=null,gun=null;
                    foreach (var p in views[i].Arrivals)
                    {
                        var g=p.Squad;
                        if (g==null || p.Fixed || float.IsInfinity(p.At[i]) || g.ActiveOrder || !Spared(g) || Engaged(g)) continue;
                        if (p.Holds && available.Contains(g) && CanScout(g)) foot??=p;
                        if (!p.Holds && armour.Contains(g) && !g.HasPassengers && !g.EmptyAmmo) gun??=p;
                        if (foot==null || gun==null) continue;
                        float men=foot.Men+gun.Men;
                        if (views[i].Chance(men)>views[i].Chance(men,theirs:true))
                        {
                            foot.Town=gun.Town=i;
                            return;
                        }
                        break;
                    }
                }
            }
        }

        void EscortScout(Vector2 lookout,int town)
        {
            var escort=Nearest(armour,lookout,g=>(g.Role==Role.IFV || g.Role==own.LightTransport) &&
                !g.ActiveOrder && !g.HasPassengers && !g.Damaged && !g.EmptyAmmo && g.Details.Pause==OrderPause.None &&
                Spared(g) && Heard(g) && !Engaged(g) && CanTask(g,200,false));
            if (escort==null || !map.Routes.NearestReachable(escort.Position,lookout,Travel.Wheel,out var at,12) ||
                picture.UnderGuns(at) || !ClearArmourStation(at,town) || CrossesFire(escort.Position,at,out _)) return;
            if (Task(escort,Park(escort,at,"Cover patrol"),200,response:true)) armour.Remove(escort);
        }

        Group ScreenCrossing(int i)
        {
            foreach (var g in armour)
            {
                if (!g.AllowsDispatch || g.HasPassengers || g.ActiveOrder || !Spared(g) || Engaged(g)) continue;
                // At our own junction look out from the far side. Otherwise take the near approach.
                var town=towns[i];
                int block=Least<float>(Town.BlockCount,b=>(town.BlockCenter(b)-g.Position).sqrMagnitude*(i==rearTown ? -1 : 1));
                if (!map.Routes.NearestReachable(g.Position,town.BlockCenter(block),Travel.Wheel,out var at,12) ||
                    !ClearArmourStation(at,i) || picture.UnderGuns(at) || CrossesFire(g.Position,at,out _)) continue;
                QueueTask(g,Park(g,at,"Screen crossing"),town:i);
                return g;
            }
            return null;
        }

        bool Screening(Group g,int i) => OpeningTown>=0 && Notes(g).Last is { tick:1 } && Quiet(i) &&
            !views[i].Report.SecureFor(own.Alliance) && views[i].Guard==null && g.LastFireReport<0 &&
            (g.EnRoute || Look.InReach((g.Position-towns[i].Center).sqrMagnitude,map.WeatherAt(now).Sight));

        // An accepted post keeps the gun out of the delivery pool until the town is quiet.
        int SupportingTown(Group g)
        {
            if (!ReportedTask(g,out var trip) || trip.town<0 || FailedMove(g).HasValue) return -1;
            int i=trip.town;
            return intercept.HasValue || i==reportedTown || views[i].Seen.approach.HasValue || !views[i].Report.SecureFor(own.Alliance) ? i : -1;
        }

        void SupportTown(Group g)
        {
            int assigned=SupportingTown(g), index=townPlan.Of(g);
            bool Screened(Vector2 at)
            {
                foreach (var s in desk.Units)
                    if (s.Stats.CanCapture && s.Ready && s.Party<0 && !s.PinnedDown && !s.EmptyAmmo &&
                        s.Riding==null && Heard(s) && Skirmish.At(s.Position,at)) return true;
                return false;
            }
            if (index<0) return;
            var town=towns[index];
            var (approach,house,window)=views[index].Seen;
            if (intercept.HasValue) { approach=null; house=null; }
            bool vehicle=intercept.HasValue || !approach.HasValue && index==reportedTown;
            var target=intercept ?? (house!=null ? house.Port(window) : approach ?? (vehicle ? reportedVehicle.At : town.Center));
            bool Covers(Vector2 at) => Look.InReach((at-target).sqrMagnitude,map.WeatherAt(now).Sight) &&
                InReach(g.Stats,at,target) && !picture.Outgunned(g,at) &&
                (approach.HasValue ? Watches(index,at,g) : map.ClearView(at,g.Stats.Eye,target,Skirmish.BodyHeight(map,target,!vehicle,Stance.Stand),Planning));

            // A lingering dispatch can still say en route when the crew has stopped at the crossing.
            bool stopped=!g.EnRoute || SameGoal(g.Position,g.Destination) || g.Reply==OrderReply.HeldUp;
            ref readonly var crew=ref g.Reports[0];
            if (stopped && assigned>=0 && g.UnderFire && crew.UnderFire && !crew.Sheltered &&
                !crew.Firing && !Screened(g.Position) && CanTask(g,100,true))
            {
                int bearing=crew.FireFrom;
                var back=bearing!=0 ? -Group.Bearing(bearing-1) : Back(g.Position,home);
                // Keep the gun in the fight if a step off the road still covers the target.
                foreach (float angle in soloAngles)
                {
                    var verge=g.Position+Turn(back,angle)*Look.Close;
                    if (!map.Routes.NearestReachable(g.Position,verge,Travel.Wheel,out verge,6) ||
                        map.OnRoad(verge) || !ClearArmourStation(verge,index) || !Covers(verge) || AtOrHeadingTo(g,verge)) continue;
                    QueueTask(g,Park(g,verge,"Break contact"));
                    return;
                }
                BreakContact(g,back);
                return;
            }
            if (assigned>=0 && assigned==index && Screening(g,index)) return;
            // On its way up behind a squad it has no post yet, and goes on from there without stopping when it can.
            bool closing=g.Task==ClosingUp;
            if (assigned>=0 && g.EnRoute && !closing || Engaged(g) || !OrderDue(g)) return;
            // Take the near-side shot on the approach, without circling a blind corner to find one.
            bool hostile=g.Vehicle.OpenGun && town.Owner!=0 && town.Owner!=own.Alliance;
            bool standOff=hostile && !Screened(town.Center) && (assigned!=index || !Screened(g.Position));
            if (!g.EnRoute && (town.Contains(g.Position) || assigned==index && !closing && (!hostile || standOff)) &&
                Covers(g.Position) && ClearArmourStation(g.Position,index)) return;
            var failed=FailedMove(g);
            // Where walls stand closer than his corners swing, he couldn't turn his front to them.
            float swing=Routes.WreckSize(g).magnitude;
            bool PostAt(Vector2 at,int radius,bool outside=false,bool roomy=false)
            {
                if (!map.Routes.NearestReachable(g.Position,at,Travel.Wheel,out at,radius) ||
                    outside && town.Contains(at) || failed.HasValue && SameGoal(at,failed.Value) ||
                    roomy && !map.Routes.Open(at,swing) || !ClearArmourStation(at,index) || !Covers(at)) return false;
                if (!AtOrHeadingTo(g,at)) QueueTask(g,Park(g,at,"Support town"),town:index);
                return true;
            }
            if (standOff)
            {
                var edge=Back(town.Center,g.Position)*Town.SearchRadius;
                if (PostAt(town.Center+edge,12,outside:true)) return;
            }
            // It sets out late enough to come in with the squads. By itself it is a target for every launcher on the road.
            // Once they fight where its gun reaches from there they need it. Whoever is beyond the town already comes back in.
            if (!town.Contains(g.Position) && (g.Position-home).sqrMagnitude<(town.Center-home).sqrMagnitude &&
                townPlan.Awaits(g,index) is { } squad && !((squad.UnderFire || Engaged(squad)) && InReach(g.Stats,squad.Position,town.Center)))
            {
                CloseUp(g,squad,index);
                return;
            }
            // If the edge is blind, keep looking for a shot at the window or across the flag.
            // Places with that room come first, halfway in to the crossing too.
            if (house!=null)
                for (int i=0;i<6;i++)
                    if (PostAt(house.Port(window)+Turn(house.Facing(window),i%3==0 ? 0 : i%3==1 ? 45 : -45)*32,6,roomy:i<3)) return;
            var offset=(home-town.Center).normalized*13;
            for (int i=0;i<24;i++)
                if (PostAt(town.Center+Turn(offset,i*45)*(i is >=8 and <16 ? .5f : 1),12,roomy:i<16)) return;
        }

        const string ClosingUp="Close up";

        // Up its own road to the town as far as the squad has got on its way, never past it and into no town alone. In bounds of
        // a rifle shot: at the pace of a man it would stop and start all the way. It halts as it came, because it soon goes on.
        void CloseUp(Group g,Group squad,int index)
        {
            var goal=towns[index].Center;
            if ((g.Position-goal).magnitude-(squad.Position-goal).magnitude<Person.RifleRange) return;
            var road=new List<Vector2>();
            if (!map.Routes.Plan(g.Position,goal,Travel.Wheel,road,false,null,hull:g.Vehicle)) return;
            float left=(squad.Position-goal).sqrMagnitude;
            bool Behind(Vector2 p)
            {
                foreach (var town in towns) if (town.Owner!=own.Alliance && town.Contains(p)) return false;
                return (p-goal).sqrMagnitude>left;
            }
            var at=g.Position;
            foreach (var turn in road)
            {
                Vector2 next=at;
                while (next!=turn && Behind(next=Vector2.MoveTowards(at,turn,Look.Close))) at=next;
                if (at!=turn) break;
            }
            if ((at-(g.EnRoute ? g.Destination : g.Position)).sqrMagnitude>=Person.RifleRange*Person.RifleRange && !picture.Outgunned(g,at))
                QueueTask(g,new(g.Id,at,ClosingUp),town:index);
        }

        bool ClearArmourStation(Vector2 at,int index)
        {
            // A new pit can open behind a vehicle already on station. Leave a lane to its door.
            const float access=Production.VehicleRadius+RoadUser.HalfWidth;
            foreach (var b in views[index].Buildings)
                if (b.BuiltBy==own.Side && b.CrewWork && !b.Collapsed && (b.Door-at).sqrMagnitude<access*access) return false;
            foreach (var site in own.Sites)
            {
                if (site.Lost) continue;
                float gap=site.Plan.Radius+Production.VehicleRadius;
                if (site.Plan.Base) gap+=Production.VehicleRadius;
                if ((site.Position-at).sqrMagnitude<gap*gap) return false;
            }
            return ClearOfBuildings(at,RoadUser.HalfWidth);
        }

#if UNITY_EDITOR
        // The editor duel may favour one public flag. Its pay counts twice. Ordinary matches leave this unset.
        internal int PreferredTown { set => townPlan.Preferred=value; }
#endif

        // Seconds until the match is over at what the flags pay now, or at what one of them would pay.
        internal int ForecastLeft=Town.Standard;
        // Points in front of the best of the others.
        internal int Lead;
    }
}
