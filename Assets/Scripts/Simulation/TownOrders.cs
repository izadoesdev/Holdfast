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
        readonly int[] townPosts, townSupport;
        readonly float[] townPressure;
        readonly List<Sighting> townApproaches=new();
        readonly List<Vector2> mortarWarnings=new(4);
        int reportedTown;
        readonly Group[] townGuards;
        readonly List<Structure>[] townBuildings;
        int indexedBuildings;
        readonly (Group unit,int shelter,Vector2 from)[] townEntries;
        readonly bool[] awaitingRelief;
        readonly Dictionary<int,int> reliefSince=new();
        readonly List<(Assignment job,float done,int failures)> townPlots=new();
        readonly Dictionary<int,(int ticket,int serial)> builderTrips=new();
        readonly Dictionary<Works,(Vector2 at,int until)> failedPlots=new();
        readonly (Vector2? approach,Structure house,int window,bool live)[] townReports;
        // Use the first secure town as the next base, with an outpost at its edge.
        static readonly Step[] townProgram =
        {
            new Step(Works.ForwardBase,0,0,5),
            new Step(Works.Outpost,17,6,6),
            new Step(Works.Clinic,-4,13,7,90)
        };

        internal void BookedPlot(Assignment job)
        {
            if (towns.Count==0) return;
            townPlots.Add((job,job.Done,0));
            if (job.Access!=null) townPlots.Add((job.Access,job.Access.Done,0));
        }

        internal void SentBuilder(Group g,Assignment job)
        {
            if (towns.Count>0 && g.Role!=Role.Mole) builderTrips[g.Id]=(job.Ticket,g.Issued);
        }

        // An automatic crew retries after a minute. Count distinct delivered
        // failures against our own booking, never a player job at the same site.
        internal Assignment FailedPlot(CommandPost reports,int tick)
        {
            for (int i=townPlots.Count-1;i>=0;--i)
            {
                var (job,done,failures)=townPlots[i];
                if (!own.Works.Contains(job))
                {
                    townPlots.RemoveAt(i);
                    continue;
                }
                if (job.Done!=done) failures=0;
                foreach (var g in reports.Units)
                {
                    if (g.Pending || g.Busy || g.Order!=Intent.Work || g.ReportedAt<g.OrderedAt ||
                        tick-g.ReportedAt>=CommandPost.Expiry ||
                        g.Reply is not (OrderReply.Unreachable or OrderReply.Short) ||
                        !builderTrips.TryGetValue(g.Id,out var trip) || trip!=(job.Ticket,g.Acknowledged)) continue;
                    builderTrips.Remove(g.Id);
                    ++failures;
                }
                townPlots[i]=(job,job.Done,failures);
                if (failures>=2) return job;
            }
            return null;
        }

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
                if (!town.SecureFor(own.Side) || now<fortifyAfter[i] || townReports[i].approach.HasValue ||
                    ArmourCovers(town.Center)) continue;
                float distance=(town.Center-home).sqrMagnitude;
                if (distance>=nearest) continue;
                if (type==Works.Outpost)
                {
                    Site anchor=null;
                    foreach (var site in own.Sites)
                        if (site!=own.Sites[0] && site.Type==Works.ForwardBase && !site.Lost && site.Capture==0 &&
                            (site.Position-town.Center).sqrMagnitude<=Skirmish.PresenceReach*Skirmish.PresenceReach)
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
            int index=-1, latest=-1;
            foreach (var contact in threats)
            {
                if (!contact.Armour || contact.Seen<latest) continue;
                float nearest=70*70;
                int found=-1;
                for (int i=0;i<towns.Count;i++)
                {
                    float d=(towns[i].Center-contact.At).sqrMagnitude;
                    if (d>=nearest) continue;
                    nearest=d;
                    found=i;
                }
                if (found<0 || contact.Seen==latest && found>=index) continue;
                latest=contact.Seen;
                index=found;
            }
            return index;
        }

        static bool TownSection(Role role) => role is Role.Line or Role.Scout or Role.Guard or Role.AntiArmor or Role.Sniper;

        static bool TownTrip(Group g) => g.Order==Intent.Move || g.Order==Intent.Garrison && g.Target>=0;

        static bool CanHoldFlag(in PersonReport p) => p.OnField && p.Condition!=Condition.Unable;

        static bool OnPost(Group g,Town town,int protectAt=-1)
        {
            bool inside=town.Contains(g.Position);
            if (!inside && protectAt<0) return false;
            // When everyone is down, slot zero reports directly while older
            // member reports can still show survivors.
            if (!CanHoldFlag(g.Reports[g.LeaderSlot])) return false;
            if (inside && (!g.EnRoute || TownTrip(g) && town.Contains(g.Destination))) return true;
            if (protectAt<0) return false;
            // A rescue can be the only movement in a section. The old helper
            // can still hold the flag after handing the patient to a squadmate.
            bool present=false,march=false;
            foreach (ref readonly var p in g.Reports)
            {
                if (p.At<g.OrderedAt || protectAt-p.At is <0 or >=CommandPost.Expiry || !CanHoldFlag(p)) continue;
                if (p.EnRoute && p.Duty is not (Duty.Carrying or Duty.Assisting)) march=true;
                if (!town.Contains(p.Position)) continue;
                if (!g.EnRoute || p.Duty==Duty.Carrying) return true;
                present=true;
            }
            return present && !march;
        }

        bool CanRelieve(Group g,int tick,bool allowLow=false) => g.Party<0 && g.Ready && !g.Reserved && !g.Busy &&
            g.ReportedAt>=0 && tick-g.ReportedAt<CommandPost.Expiry && !recovering.ContainsKey(g.Id) &&
            CanHoldFlag(g.Reports[g.LeaderSlot]) && !g.PinnedDown && (allowLow || !g.LowAmmo) && !OnDuty(g);

        bool Challenged(Town town) => town.Contested || town.Claimant!=0 && town.Claimant!=own.Side;

        bool NeedsSecondSection(int index) => townGuards[index]!=null && townPosts[index]==1 &&
            (Challenged(towns[index]) || townGuards[index].PinnedDown || townReports[index].approach.HasValue);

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
                    if ((b.Center-towns[i].Center).sqrMagnitude<=70*70) townBuildings[i].Add(b);
            }
            for (int i=0;i<towns.Count;i++)
            {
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
                townReports[i]=(Vector2.MoveTowards(center,outside,CheckpointRadius),house,window,live);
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

        bool OpenPost(int index) => townPosts[index]==0 || NeedsSecondSection(index);

        // An intermediate stop reserves the destination, never the flag itself.
        int IncomingTown(Group g) => g.Order==Intent.Move && g.Purpose!=MovePurpose.Direct &&
            lastTask.TryGetValue(g.Id,out var trip) && trip.serial==g.Issued && trip.tick==g.OrderedAt &&
            (g.Pending || g.Reply!=OrderReply.Refused) ? trip.town : -1;

        (int index,Vector2 goal) FailedTown(Group g)
        {
            if (FailedMove(g) is Vector2 goal)
            {
                int assigned=IncomingTown(g);
                if (assigned>=0 && !towns[assigned].Contains(g.Position)) return (assigned,goal);
                for (int i=0;i<towns.Count;++i)
                    if (towns[i].Contains(goal) && !towns[i].Contains(g.Position)) return (i,goal);
            }
            return (-1,default);
        }

        // Keep the rest of the formation clear as well as the reported leader.
        const float FireClearance=Skirmish.DangerClose+8;
        bool CrossesFire(Vector2 from,Vector2 to,out Vector2 danger,bool nearest=true)
        {
            danger=default;
            float closest=float.PositiveInfinity;
            foreach (var point in mortarWarnings)
            {
                float d=(point-from).sqrMagnitude;
                if (d>=closest) continue;
                // A correction can put a marching section inside the warning.
                if (Vector2.Dot(from-point,to-from)>=0 && (to-point).sqrMagnitude>=FireClearance*FireClearance) continue;
                var pass=Battlefield.NearestOnLine(point,from,to);
                float gap=(pass-point).sqrMagnitude;
                if (gap>=FireClearance*FireClearance)
                {
                    if (map==null || gap>=FireReach*FireReach) continue;
                    // A wall near the closest pass can force the march into fire.
                    // shortcut: probe the starting survey near the pass, use route bends if roll calls carry them.
                    float reach=Mathf.Sqrt(FireReach*FireReach-gap);
                    if (map.Routes.OpenSegment(Vector2.MoveTowards(pass,from,reach),
                        Vector2.MoveTowards(pass,to,reach),Travel.Foot)) continue;
                }
                danger=point;
                if (!nearest) return true;
                closest=d;
            }
            return closest<float.PositiveInfinity;
        }

        Vector2 WaitForFire(Vector2 from,Vector2 danger)
        {
            var back=from-danger;
            if (back.sqrMagnitude>=FireClearance*FireClearance && back.sqrMagnitude<=FireReach*FireReach) return from;
            back=back.sqrMagnitude>1 ? back.normalized : -ahead;
            var start=from;
            if (map!=null && !map.Routes.Nearest(from,Travel.Foot,out start,4)) return from;
            for (int i=0;i<5;i++)
            {
                var dir=Turn(back,((i+1)/2)*(i%2==0 ? 45 : -45));
                var at=own.Size.Clamp(danger+dir*FireReach);
                if (map!=null && !Ground(at,start,out at) || CrossesFire(from,at,out _,nearest:false) || ArmourCovers(at)) continue;
                return at;
            }
            return from;
        }

        // A correction can beat the order's acknowledgement back to the desk.
        // IncomingTown matches our serial even while the old reply is still showing.
        bool DivertFromFire(Group g,int assigned)
        {
            if (assigned<0 || mortarWarnings.Count==0 || g.Entry.Active || towns[assigned].Contains(g.Position)) return false;
            var from=Departure(g);
            if (!CrossesFire(from,g.Destination,out var danger)) return false;
            var stop=WaitForFire(from,danger);
            if (stop!=g.Destination)
                QueueTask(g,new Direction(g.Id,stop,"Wait for mortar fire"),now,town:assigned);
            return true;
        }

        bool Defended(Group g,int index) => townReports[index].approach.HasValue ||
            !LauncherReady(g) && Exposure(towns[index].Center)>0;

        // One wide leg, then a screened position inside scoring range. Use the
        // same terrain and fire estimates as a flank without changing the attack plan.
        Vector2? TownFlank(Group g,int index,Vector2 from,Vector2? failed=null)
        {
            var town=towns[index];
            var (approach,house,window,_)=townReports[index];
            var back=from-town.Center;
            bool wide=back.sqrMagnitude>(WideReach+12)*(WideReach+12);
            back=back.sqrMagnitude>1 ? back.normalized : -ahead;
            var start=from;
            if (map!=null && !map.Routes.Nearest(from,Travel.Foot,out start,4)) return null;
            var armour=LauncherReady(g) ? null : CoveringArmour(town.Center);
            var threat=approach ?? armour?.At ?? town.Center;
            float best=float.NegativeInfinity;
            Vector2? chosen=null;
            for (int i=wide ? 1 : 0;i<=4;i++)
            {
                float angle=i==0 ? 0 : (i<=2 ? 45 : 75)*(i%2==0 ? 1 : -1);
                var at=own.Size.Clamp(town.Center+Turn(back,angle)*(wide ? WideReach : 12));
                if (map!=null && !Ground(at,start,out at) || failed.HasValue && SameGoal(at,failed.Value) ||
                    CrossesFire(from,at,out _,nearest:false) ||
                    (wide ? ArmourCovers(at) : !OpenStation(town,at,null))) continue;
                var mid=Vector2.Lerp(from,at,.5f);
                float score=-(Danger(at)+Danger(mid))*25-Mathf.Abs(angle)*.12f;
                if (score+60<=best) continue;
                score+=10*(FlankCover(threat,at,house,window)+FlankCover(threat,mid,house,window));
                if (score<=best) continue;
                best=score;
                chosen=at;
            }
            if (chosen.HasValue || armour==null) return chosen;
            // No screened angle. Close only to the edge of the reported gun's reach.
            var hold=Vector2.MoveTowards(armour.At,from,armour.Reach+12);
            if (map!=null && !Ground(hold,start,out hold) || failed.HasValue && SameGoal(hold,failed.Value) ||
                ArmourCovers(hold)) return null;
            return hold;
        }

        void SendToTown(Group g,int index,Vector2 goal)
        {
            var town=towns[index];
            string reason=town.Owner==own.Side ? "Reinforce town" : town.Owner!=0 ? "Retake town" : "Secure town";
            var from=Departure(g);
            if (goal==town.Center)
                goal=Defended(g,index) ? TownFlank(g,index,from) ?? from : Around(g,goal);
            if (!town.Contains(goal)) reason="Approach town from cover";
            if (CrossesFire(from,goal,out var danger))
            {
                goal=WaitForFire(from,danger);
                reason="Wait for mortar fire";
            }
            if (!g.EnRoute && goal==from) return;
            if (!AtOrHeadingTo(g,goal)) QueueTask(g,new Direction(g.Id,goal,reason),now,town:index);
        }

        bool OpenStation(Town town,Vector2 point,Vector2? failed)
        {
            if (!town.Contains(point) || failed.HasValue && SameGoal(point,failed.Value) || ArmourCovers(point)) return false;
            return ClearOfBuildings(point,0);
        }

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

        Vector2? RetryStation(Group g,Town town,Vector2 failed)
        {
            // Try the near side first, then turn around the flag on each failure.
            var step=(failed==town.Center ? g.Position-town.Center :
                Vector2.Perpendicular(failed-town.Center)).normalized*12;
            if (step==Vector2.zero) step=Vector2.up*12;
            for (int i=0;i<8;++i)
            {
                var point=town.Center+Turn(step,i*45);
                if (map!=null && !map.Routes.NearestReachable(Departure(g),point,Travel.Foot,out point,5)) continue;
                if (!AtOrHeadingTo(g,point) && OpenStation(town,point,failed)) return point;
            }
            return null;
        }

        // A section waiting for relief still holds the flag. Leave its post
        // open in the plan until another section actually reports in there.
        int UnrelievedTown(Group guard,CommandPost reports,int tick,Structure destination=null,Town staying=null)
        {
            if (towns.Count==0 || !TownSection(guard.Role)) return -1;
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                if (town==staying || town.Owner!=own.Side || !OnPost(guard,town,protectAt:tick)) continue;
                // A separated member can still hold another flag. Relief covers only this one.
                if (destination!=null && TownPost(town,destination)) continue;
                var entering=ApproachingHouse(i);
                bool relieved=false;
                foreach (var g in reports.Units)
                {
                    // If both sections are short, send one back at a time.
                    if (g==guard || g==entering || !TownSection(g.Role) || g.Pending || g.Entry.Active || StalledEntry(g) ||
                        !CanRelieve(g,tick,guard.LowAmmo && g.Id<guard.Id)) continue;
                    if (OnPost(g,town) && (!NeedsRest(g) || g.Id<guard.Id && NeedsRest(guard)))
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

        // The leader may take any surviving window. A doorstep inside the
        // circle alone doesn't guarantee that the last guard keeps scoring.
        bool TownPost(Town town,Structure b)
        {
            if (!town.Contains(b.Center) || !town.Contains(b.Door) || b.Capacity==0 ||
                b.Service is { } site && (site.Side==own.Side ? site.Lost : site.SeenBy(own.Side))) return false;
            for (int i=0;i<b.Holders.Length;++i)
                if (b.Available(i) && !town.Contains(b.Post(i))) return false;
            return true;
        }

        bool CanEnter(Group g,Structure b,Town town,ref (bool checkedStart,Vector2? start) route)
        {
            if (!TownPost(town,b) || Blocked(g,b) || ArmourCovers(b.Door)) return false;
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
        static bool CanCover(Group crew,int slot,int tick,float distanceSquared,bool gunner=false)
        {
            ref readonly var p=ref crew.Reports[slot];
            if (!p.CanReport || p.Ammo<=0 || p.Pinned || p.EnRoute || p.At<0 ||
                tick-p.At is <0 or >=CommandPost.Expiry || p.Duty is Duty.Working or Duty.Carrying or Duty.Assisting or Duty.Evacuated)
                return false;
            if (!crew.Stats.Human) return Profile.Armored(crew.Role);
            float reach=Person.RangeAgainstInfantry(crew.Stats.Member(slot).Family,gunner);
            if (crew.Role==Role.Scout && p.Strain<.1f) reach=Mathf.Min(reach,Person.ScoutRestraint);
            return reach>0 && distanceSquared<=reach*reach;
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
                if (CanCover(crew,slot,tick,distance,p.Post>=0 && room.Model=="MGNest")) return true;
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
                if (p.Building>=0 || (p.Position-house.Center).sqrMagnitude>=45*45 ||
                    !CanCover(g,slot,now,(p.Position-target).sqrMagnitude)) continue;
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
            if (TownShelter(g,index,returnTo:shelter) is not Structure post) return false;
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
            var station=shelter<0 && (map==null || map.Routes.NearestReachable(Departure(g),from,Travel.Foot,out from,4)) &&
                OpenStation(town,from,door) ? from : RetryStation(g,town,door);
            // Waiting at the departure point keeps a preference, never a claim.
            QueueTask(g,new Direction(g.Id,station ?? Departure(g),"Break off entry"),now,
                regroup:station.HasValue ? null : shelter);
        }

        // Only dispute an entrance with current evidence and a second unit
        // covering it. A delayed report is reason to watch, not rush a door.
        bool CheckHouse(Group g,int index)
        {
            if (g.EnRoute || g.PinnedDown || g.Role is not (Role.Line or Role.Guard) || g.LowAmmo ||
                lightDuty.Contains(g.Id) || g.RecentFire(now) || OnDuty(g) || g.Entry.Active ||
                g.Posted && !ReportedTask(g,out _)) return false;
            var town=towns[index];
            var (approach,house,_,live)=townReports[index];
            (bool checkedStart,Vector2? start) route=default;
            if (live && house.CanAdapt && CanTask(g,now,200,false) && CanEnter(g,house,town,ref route) && KeepCover(index) &&
                Task(g,new Direction(g.Id,house.Door,"Contest "+house.Name,house.Id),now,200,response:true))
            {
                townEntries[index]=(g,g.Garrison,g.Position);
                return true;
            }
            var point=approach.Value;
            if (map!=null && !map.Routes.NearestReachable(g.Position,point,Travel.Foot,out point,4)) return false;
            return town.Contains(point) && !house.Contains(point) && !ArmourCovers(point) &&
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

        bool StalledEntry(Group g) => g.Order==Intent.Garrison && g.Target>=0 && !AtTarget(g) &&
            !g.Entry.Active && g.ReportedAt-g.OrderedAt>=300 && (!g.EnRoute || g.Reply==OrderReply.HeldUp) &&
            ReportedTask(g,out _);

        internal static int CrewOverflow(Group g,Structure post) => Mathf.Max(0,g.Present-post.Capacity);

        Structure TownShelter(Group g,int index,bool pitOnly=false,int? returnTo=null)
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
                if (!CanEnter(g,b,town,ref route))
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

        void HoldTown(Group g,int index)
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
            if (!WaitingForCover(g,town).HasValue && TownShelter(g,index,pitOnly:posted && !contact) is Structure best)
            {
                if (posted && CrewOverflow(g,best)>CrewOverflow(g,buildings[g.Garrison])) return;
                var order=new Direction(g.Id,best.Door,best.CrewWork ? "Man "+best.Name : "Hold town",best.Id);
                // A member still there does not cancel the rest of the squad's blocked trip.
                if (stalled && g.Garrison==best.Id) QueueTask(g,order,now);
                else Task(g,order,now,300);
                return;
            }
            if (posted || map==null || !stalled && !contact && !town.SecureFor(own.Side) ||
                g.Order==Intent.Move && !ReportedTask(g,out _)) return;

            var front=((townReports[index].approach ?? own.Size.Mirror(home))-town.Center).normalized;
            if (front==Vector2.zero) front=ahead;
            var toward=reserve ? -front : front;
            var guard=townGuards[index];
            var anchor=guard.Posted || guard.EnRoute ? guard.Destination : guard.Position;
            Vector2? station=null;
            float top=float.NegativeInfinity;
            for (int i=0;i<8;i++)
            {
                var offset=Turn(toward,i*45)*11;
                if (!map.Routes.NearestReachable(g.Position,town.Center+offset,Travel.Foot,out var at,4) ||
                    reserve && (at-anchor).sqrMagnitude<9*9) continue;
                float score=Vector2.Dot(offset,toward)+(map.AtEdge(at)?12:0)-
                    (map.OnRoad(at)?8:0)-Danger(at)*4;
                if (score<=top || !OpenStation(town,at,blocked) || !Watches(index,at,g)) continue;
                top=score;
                station=at;
            }
            if (station.HasValue) Task(g,new Direction(g.Id,station.Value,"Hold town"),now,300);
        }

        // Count only our reports and orders against the same public flags the
        // player sees. Keep one section on site, including through a neutralization.
        void TownOrders(CommandPost reports)
        {
            System.Array.Clear(townPosts,0,townPosts.Length);
            System.Array.Clear(townSupport,0,townSupport.Length);
            int reported=reportedTown;
            bool responding=false;
            void Post(Group g,int i)
            {
                ++townPosts[i];
                if (i==reported && LauncherReady(g)) responding=true;
            }
            foreach (var g in reports.Units)
            {
                if (!g.Pending || !TownTrip(g) || !CanRelieve(g,now) || NeedsRest(g)) continue;
                int assigned=IncomingTown(g);
                DivertFromFire(g,assigned);
                for (int i=0;i<towns.Count;++i)
                {
                    if (TownSection(g.Role) && (assigned>=0 ? assigned==i : towns[i].Contains(g.Destination)) &&
                        g!=ApproachingHouse(i)) Post(g,i);
                    if (Profile.Armored(g.Role) && (g.Destination-towns[i].Center).sqrMagnitude<30*30) ++townSupport[i];
                }
            }
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                bool quiet=town.SecureFor(own.Side);
                var (approach,house,_,live)=townReports[i];
                var entering=ApproachingHouse(i);
                if (entering==null) townEntries[i]=default;
                else available.Remove(entering);
                Group guard=null,checking=null;
                var best=(int.MaxValue,int.MaxValue,int.MaxValue,int.MaxValue);
                for (int j=0;j<available.Count;++j)
                {
                    var g=available[j];
                    // A house door can be more than ten metres from the flag.
                    // Finish entering it instead of marching back to the centre.
                    if (!OnPost(g,town)) continue;
                    // Even a local garrison order moves the whole section. Keep
                    // its current watch available while a distant member holds another flag.
                    int other=UnrelievedTown(g,reports,now,staying:town);
                    if (other>=0)
                    {
                        awaitingRelief[other]=true;
                        available.RemoveAt(j--);
                        Post(g,i);
                    }
                    else if (WaitingForCover(g,town) is int shelter && !g.Entry.Active &&
                        (!g.EnRoute || FailedMove(g).HasValue) && !g.RecentFire(now) && CanRelieve(g,now) &&
                        CanTask(g,now,200,false) && ReturnToCover(g,i,shelter))
                    {
                        available.RemoveAt(j--);
                        Post(g,i);
                        continue;
                    }
                    bool respondingHere=house!=null && g.Target==house.Id && !StalledEntry(g) ||
                        (house==null || g.EnRoute) && approach is Vector2 at && SentTo(g,at) && !FailedMove(g).HasValue;
                    if (respondingHere) checking??=g;
                    bool keep=g.Posted || quiet && lightDuty.Contains(g.Id) ||
                        approach.HasValue && !g.EnRoute && !CanCheckApproach(g);
                    bool spare=approach.HasValue && g.EnRoute || reported>=0 && reported!=i && LauncherReady(g);
                    // Don't swap the guard and reserve as they spread out.
                    bool covering=house!=null && !respondingHere && CoveringHouse(g,i);
                    int overflow=quiet && !approach.HasValue && !g.Posted && !g.EnRoute &&
                        TownShelter(g,i,pitOnly:true) is Structure pit ? CrewOverflow(g,pit) : 0;
                    var rank=(g.PinnedDown ? 3 : respondingHere ? 2 : covering ? 0 : 1,keep ? 0 : spare ? 2 : 1,overflow,g.Id);
                    if (rank.CompareTo(best)>=0) continue;
                    guard=g;
                    best=rank;
                }
                townGuards[i]=guard;
                bool canMoveGuard=guard!=null && available.Remove(guard);
                if (canMoveGuard) Post(guard,i);
                if (entering!=null)
                {
                    if (guard!=null && live && house.Id==entering.Target && now-entering.ReportedAt<CommandPost.Expiry &&
                        !ArmourCovers(house.Door) && KeepCover(i))
                        Post(entering,i);
                    else
                    {
                        RecallEntry(entering,i);
                        townEntries[i]=default;
                    }
                    continue;
                }
                if (guard==null) continue;
                if (canMoveGuard) HoldTown(guard,i);
                if (house!=null && claimed.ContainsKey(house.Id)) KeepCover(i);
                if (approach is Vector2 point)
                {
                    // Keep an accepted response ahead of a newly arrived spare.
                    if (checking!=null)
                    {
                        if (available.Remove(checking)) Post(checking,i);
                        continue;
                    }
                    for (int j=0;j<available.Count;j++)
                    {
                        var spare=available[j];
                        if (!OnPost(spare,town)) continue;
                        if (house!=null)
                        {
                            if (!CheckHouse(spare,i)) continue;
                        }
                        else if (!CheckApproach(spare,point)) continue;
                        Post(spare,i);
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
                    Post(g,assigned);
                    available.RemoveAt(j);
                    continue;
                }
                if (!CanRelieve(g,now) || g.Entry.Active || Engaged(g,now) || g.EnRoute && !TownTrip(g))
                {
                    available.RemoveAt(j);
                    continue;
                }
                if (assigned>=0 && !g.EnRoute && !towns[assigned].Contains(g.Destination) &&
                    !FailedMove(g).HasValue && !CanTask(g,now,200,false))
                {
                    Post(g,assigned);
                    available.RemoveAt(j);
                    continue;
                }
                if (!g.EnRoute || g.Reply==OrderReply.HeldUp || FailedTown(g).index>=0) continue;
                if (assigned>=0 && !towns[assigned].Contains(g.Position) && CanTask(g,now,100,true) &&
                    (lastTask[g.Id].point==towns[assigned].Center && Defended(g,assigned) ||
                     !LauncherReady(g) && ArmourCovers(g.Destination)))
                {
                    SendToTown(g,assigned,towns[assigned].Center);
                    Post(g,assigned);
                    available.RemoveAt(j);
                    continue;
                }
                for (int i=0;i<towns.Count;i++)
                {
                    var t=towns[i];
                    if (assigned>=0 ? assigned!=i : !t.Contains(g.Destination)) continue;
                    bool response=i==reported && !responding && LauncherReady(g);
                    if (!g.Posted && townGuards[i]!=null && t.SecureFor(own.Side) && !response && !NeedsSecondSection(i)) continue;
                    Post(g,i);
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
                if (retry && OpenPost(failed) && (goal==towns[failed].Center ||
                    index<0 && CanTask(g,now,600,false)))
                {
                    station=Defended(g,failed) ? TownFlank(g,failed,Departure(g),goal) :
                        RetryStation(g,towns[failed],goal);
                    if (station.HasValue) index=failed;
                }
                if (index<0) continue;
                var town=towns[index];
                if (OnPost(g,town))
                {
                    if (townGuards[index]!=null && (!townReports[index].approach.HasValue || StalledEntry(g))) HoldTown(g,index);
                    Post(g,index);
                    continue;
                }
                SendToTown(g,index,station??town.Center);
                Post(g,index);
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
            float best=float.PositiveInfinity;
            for (int i=0;i<towns.Count;++i)
            {
                var town=towns[i];
                if (failed>=0 && (i==failed || !OpenPost(i))) continue;
                bool ours=town.Owner==own.Side;
                bool relief=townPosts[i]==0 && awaitingRelief[i] || townPosts[i]==1 && townGuards[i]?.PinnedDown==true;
                bool danger=Challenged(town) || relief || (support ? townReports[i].house!=null : NeedsSecondSection(i));
                float cost=Vector2.Distance(g.Position,town.Center);
                if (g.EnRoute && (g.Destination-town.Center).sqrMagnitude<24*24) cost-=100;
                if (danger) cost-=ours ? 210 : 100;
                else if (ours) cost+=town.VacantSeconds>0 ? -90 : 100;
                else if (town.Owner!=0) cost-=35;
                if (support)
                {
                    if (i==reportedTown) cost-=350;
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
                    if (townPosts[i]==1 && ours && !danger && ForecastWinner==own.Side) cost-=100;
                    // Race for the shared flag with a shorter approach. With
                    // no head start, take the open flank first.
                    if (townPosts[i]==0 && town.Owner==0 && !danger)
                    {
                        var other=own.Size.Mirror(home);
                        if (!town.Contains((home+other)*.5f)) cost-=55;
                        else if ((town.Center-home).sqrMagnitude<(town.Center-other).sqrMagnitude) cost-=110;
                    }
                    cost+=townPosts[i]*500;
                    if (townPosts[i]==1 && danger) cost-=ours ? 410 : 260;
                    if (townPosts[i]==1 && ours && !danger && lightDuty.Contains(g.Id)) cost-=500;
                    if (townPosts[i]>0 && ours) cost-=townPressure[i];
                }
                if (cost>=best) continue;
                best=cost;
                choice=i;
            }
            // A spare section reinforcing a quiet flag can crew an empty pit
            // elsewhere. Keep capture, relief and reported threats ahead of it.
            if (support || failed>=0 || choice<0 || !QuietPost(choice) ||
                g.Garrison>=0 && (g.Garrison>=buildings.Count || buildings[g.Garrison].CrewWork)) return choice;
            float nearest=float.PositiveInfinity;
            for (int i=0;i<towns.Count;i++)
            {
                if (!QuietPost(i)) continue;
                float distance=(g.Position-towns[i].Center).sqrMagnitude;
                if (distance>=nearest || TownShelter(g,i,pitOnly:true) is not { Model:"MGNest" } pit ||
                    CrewOverflow(g,pit)>0) continue;
                nearest=distance;
                choice=i;
            }
            return choice;

            bool QuietPost(int i) => townPosts[i]==1 && townGuards[i]!=null && !NeedsSecondSection(i) &&
                towns[i].SecureFor(own.Side);
        }
    }
}
