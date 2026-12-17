using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum MissingResource : byte { None, Supplies, Personnel }

    // Quotes, confirmations and automatic orders share the same shortage report.
    internal readonly struct OrderCheck
    {
        public readonly string Error;
        public readonly MissingResource Missing;
        public bool Shortage => Missing!=MissingResource.None;
        public bool Success => Error==null;

        public OrderCheck(string error,MissingResource missing=MissingResource.None)
        {
            Error=error;
            Missing=missing;
        }

        public static OrderCheck Cost(Force f,int supplies,int staff=0)
        {
            if (f.Supplies<supplies) return new OrderCheck($"Need {supplies-(int)f.Supplies} more supplies",MissingResource.Supplies);
            if (f.Personnel<staff) return new OrderCheck($"Need {staff-f.Personnel} more personnel",MissingResource.Personnel);
            return default;
        }
    }

    public sealed partial class Skirmish
    {
        static readonly List<Section> nobody = new List<Section>();

        public bool CanOrder(Group g) => g?.Side==Viewer && Orderable(g);

        bool Registered(Group g) => g!=null && PlayerSide(g.Side) &&
            (uint)g.Id<Desk(g.Side).Units.Count && Desk(g.Side).Units[g.Id]==g;

        bool Orderable(Group g) => Winner==0 && Registered(g) && g.Ready && g.Party<0 && g.Riding==null && Team(g).Riding==null;

        public string Location(Vector2 at) => Location(at,Viewer);

        static string KnownSiteName(Site site,int side) =>
            site!=null && (site.Side==side || site.Seen) ? site.Name : null;

        string Location(Vector2 at,int side)
        {
            foreach (var town in towns)
                if ((town.Center-at).sqrMagnitude<9*9) return town.Name;
            foreach (var f in sides)
                foreach (var site in f.Sites)
                    if ((site.Position-at).sqrMagnitude < 9*9 && KnownSiteName(site,side) is string name) return name;
            foreach (var b in Map.Structures)
                if ((b.Door-at).sqrMagnitude<2.5f || b.Contains(at)) return b.Name;
            return Map.Size.Grid(at);
        }

        internal Vector2 MoveGoal(Vector2 at) => Map.Size.Clamp(at,1.5f);

        // A point off the map means its edge; open water is refused.
        public bool Move(Group g, Vector2 at, bool run=false, Vector2 arrival=default) =>
            Move(g,at,run,arrival,null);

        bool Move(Group g,Vector2 at,bool run,Vector2 arrival,StaffRequest staffing)
        {
            if (!Orderable(g)) return false;
            at = MoveGoal(at);
            if (!Map.PassableGoal(at,g.Stats.Travel)) return false;
            run &= g.Stats.Human;
            arrival=arrival.normalized;
            var team=Team(g);
            // Replacing an identical order puts it at the back of the radio queue.
            // Once delivered, allow a retry even if the reply is still in flight.
            if (staffing==null && team.AwaitingOrder(g) && g.PendingMove is { } move &&
                g.Destination.Equals(at) && move.run==run && move.heading.Equals(arrival) &&
                !team.ForcedTarget.HasValue && team.Queue.Count==0 && g.Staffing==null && g.Supply==null)
                return true;
            Transmit(team,Intent.Move,at,run ? "Run" : "Move",run:run,arrival:arrival,
                staffing:staffing,purpose:run ? MovePurpose.Other : MovePurpose.Direct);
            if (staffing==null) g.PendingMove=(run,arrival);
            return true;
        }

        internal bool CanDirectFire(Group g) => Orderable(g) && (g.Stats.Human || Profile.Armored(g.Role));

        internal bool ShouldHoldFire(List<Group> selection)
        {
            if (selection==null) return false;
            foreach (var g in selection)
                if (CanDirectFire(g) && !Team(g).HoldFire) return true;
            return false;
        }

        internal string DirectFire(List<Group> selection,int? key,bool hold,out int accepted)
        {
            accepted=0;
            if (selection==null || selection.Count==0) return "Select an armed unit";
            Sighting? target=null;
            if (key is int id)
            {
                var enemy=ContactByKey(GroundContacts(selection[0].Side),id);
                if (enemy==null || !enemy.Mobile || enemy.Team.Isolated) return "Enemy no longer in sight";
                target=new Sighting(enemy,Ticks,"Fire order");
            }
            foreach (var g in selection)
            {
                if (!CanDirectFire(g)) continue;
                var team=Team(g);
                if (target is Sighting contact)
                {
                    bool compatible=false;
                    foreach (var p in team.People)
                        if (p.Mobile && (p.DirectWeapon(contact.Stats) || p.Grenades>0 && !p.Launcher))
                        { compatible=true; break; }
                    if (!compatible) continue;
                }
                team.DirectFire(Ticks,target,hold);
                ++accepted;
            }
            return accepted>0 ? null : target.HasValue ? "No suitable weapon selected" : "Select an armed unit";
        }

        bool CanSuppress(Group g) => Orderable(g) && Team(g).CanSuppress;

        // No eligible squads means no control. A mixed selection switches on together.
        internal bool? SuppressionOrdered(List<Group> selection)
        {
            bool? active=null;
            foreach (var g in selection)
            {
                if (!CanSuppress(g)) continue;
                if (!Team(g).SuppressionOrdered) return false;
                active=true;
            }
            return active;
        }

        internal bool? ToggleSuppression(List<Group> selection)
        {
            if (SuppressionOrdered(selection) is not bool active) return null;
            foreach (var g in selection)
                if (CanSuppress(g))
                {
                    var team=Team(g);
                    if (team.HoldFire || team.ForcedTarget.HasValue) team.DirectFire(Ticks);
                    team.SuppressionOrdered=!active;
                }
            return !active;
        }

        internal Stance? Posture(Group g) => Team(g).OrderedStance;

        internal bool SetPosture(Group g,Stance? posture)
        {
            if (!Orderable(g) || !g.Stats.Human) return false;
            Team(g).OrderedStance=posture;
            return true;
        }

        internal Assignment CurrentWork(Group g) => g.Pending ? null : Team(g).Work;

        public void Stop(Group g)
        {
            if (!Orderable(g)) return;
            Transmit(Team(g),Intent.Hold,g.Position,"Hold");
        }

        public static string RadioName(int tier) => tier == 0 ? "Voice" : tier == 1 ? "Buffered" : "Data link";

        void HoldPosition(Section s,Structure building,string reason=null,StaffRequest staffing=null)
        {
            var site=building.Service;
            bool post=site is { Type: Works.Outpost, Lost: false } && site.Side==s.Side;
            reason??=post ? "Post at "+site.Name : "Hold "+building.Name;
            Transmit(s,Intent.Garrison,building.Door,reason,building:building,staffing:staffing);
            if (post && PlayerSide(s.Side) && staffing==null)
                RefundTraining(RequestFor(CrewOf(building),s.Role));
        }

        // Headquarters owns replacement, reservations and numbering. A queued
        // job only becomes an order when dispatched, so it keeps its successors.
        int IssueOrder(Section s,Intent intent,Vector2 at,string text,Tasking task,
            Assignment job=null,Structure building=null,Vector2[] posts=null,StaffRequest staffing=null,
            MovePurpose purpose=MovePurpose.Other)
        {
            var desk=Desk(s.Side);
            var record=desk.Units[s.Id];
            record.Boarding=null;
            // A change of assignment releases the standing purchase immediately.
            // A task performed at the current post keeps that assignment.
            bool mission=intent==Intent.Mission;
            bool keepsPost=mission && s.Garrison!=null && s.Accepted.Building==s.Garrison.Id;
            if (!keepsPost && record.Staffing!=staffing) record.Staffing?.Cancel();
            if (intent is not (Intent.Supply or Intent.SupplyWait)) SetSupply(s,null);
            if (intent!=Intent.Work) s.Queue.Clear();
            s.ExitPost=null;
            s.ExitRally=null;
            var previous=record.PendingWork;
            record.PendingWork=job;
            // Taking up posts replaces an unstarted job for the same building.
            if (building!=null && previous?.Building==building && PlayerSide(s.Side) && !Claimed(previous,true))
                CancelJob(previous);
            // An earlier request could already be in effect while its reply travels back.
            if (record.Pending && record.TrenchPosts!=null && record.OrderedAt<Ticks)
                (record.SupersededPosts??=new()).Enqueue((record.Issued,Ticks,record.TrenchPosts));
            if (s.ForcedTarget.HasValue) s.DirectFire(Ticks);
            s.ResumeOnMission=mission && s.HoldFire;
            int serial=++record.Issued;
            record.ApplyOrder(new OrderDetails
            {
                Kind=intent, Purpose=purpose, OrderedAt=Ticks, Place=Location(at,s.Side), Task=text,
                TrenchPosts=posts, Building=keepsPost ? s.Accepted.Building : building?.Id
            },mission ? record.Position : at);
            desk.LogAt(Ticks,$"{record.Call} / {text} / {record.Place}",mission,at);
            desk.Net?.Order(record,Ticks,task);
            return serial;
        }

        // Keep the current activity until delivery. An older message that has
        // not yet started cannot take over once its replacement was sent.
        bool ReceiveOrder(Section s,Group record,int serial,Radio network,bool possible=true,Structure building=null)
        {
            if (serial!=record.Issued || serial<=s.LastReceived) return false;
            s.LastReceived=serial;
            bool cancelled=record.Order==Intent.Work && record.PendingWork==null;
            record.PendingWork=null;
            if (cancelled || building?.Collapsed==true || !possible || !s.Leader.Mobile)
            {
                s.ResumeOnMission=false;
                s.Respond(cancelled ? "Job cancelled" :
                    building?.Collapsed==true ? building.Name+" collapsed" : "Unable to proceed",OrderReply.Refused);
                network.Report(s,Supported(s));
                return false;
            }
            s.LastOrder=serial;
            s.Accepted=record.Details;
            s.Mission=null;
            return true;
        }

        void Transmit(Section s, Intent intent, Vector2 at, string text, Assignment job = null, Structure building = null,
            bool run=false, Vector2 arrival=default,Vector2[] posts=null,StaffRequest staffing=null,
            MovePurpose purpose=MovePurpose.Other,bool finishCare=false)
        {
            var network=s.Side>0 ? outbound : inland;
            var record=Desk(s.Side).Units[s.Id];
            var task=posts!=null ? Tasking.Trench : intent switch
            {
                Intent.Garrison => Tasking.Building, Intent.Work => Tasking.Work,
                Intent.Hold or Intent.SupplyWait => Tasking.Hold, _ => run ? Tasking.Run : Tasking.Move
            };
            int serial=IssueOrder(s,intent,at,text,task,job,building,posts,staffing,purpose);
            var payload=new LanHash(RadioEvent.Order);
            payload.Add(serial); payload.Order(record.Details); payload.Add(job?.Ticket ?? -1);
            payload.Add(at); payload.Add(arrival); payload.Add(run); payload.Add(finishCare);
            int reported=0;
            if (posts!=null)
            {
                // The next roll call can overtake this order. Keep the slots
                // counted in the preview, without retaining a radio buffer.
                for (int i=0;i<record.Reports.Length;i++)
                    if (record.Reports[i].Condition is not (Condition.Dead or Condition.Unable)) reported|=1<<i;
                payload.Add(reported);
            }
            network.Send(s,Supported(s),payload,() =>
            {
                if (!ReceiveOrder(s,record,serial,network,building:building)) return;
                s.Respond("Copy: "+text.ToLowerInvariant(),OrderReply.Acknowledged);
                var prior=s.Work;
                if (prior!=job) Leave(s);
                s.Work=job;
                var post=building ?? job?.Building;
                if (finishCare)
                {
                    // End the dispatch for everyone, retaining the current patient
                    // and replacing the destination they would resume after care.
                    EndApproach(s);
                }
                else if (post!=null && s.Stats.Human)
                {
                    if (building!=null && prior?.Building==building && !Claimed(prior,true)) CancelJob(prior);
                    s.Garrison=post;
                    s.Destination=post.Door;
                    s.Heading=Vector2.zero;
                    if (!s.Leader.Hold(Map,post,serial))
                    {
                        s.Respond("Cannot reach "+post.Name,OrderReply.Unreachable);
                        EndApproach(s,stuck:true);
                    }
                    else for (int i=0;i<s.People.Length;i++)
                    {
                        var person=s.People[i];
                        if (person!=s.Leader) network.Local(person,i,serial,()=>person.Hold(Map,post,serial),post:post);
                    }
                }
                else
                {
                    bool halt=intent is Intent.Hold or Intent.SupplyWait;
                    bool move=intent is Intent.Move or Intent.Supply;
                    var guide=s.Leader;
                    if (move && posts==null && purpose!=MovePurpose.Board) at = Alongside(s,at);
                    s.Destination = halt ? guide.BrakePoint(Map.Routes) : at;
                    s.Garrison=job?.Building;
                    if (halt)
                    {
                        // Halt wherever the order arrives. Only a real, usable
                        // post keeps the section assigned to a building.
                        foreach (var member in s.People)
                            if (member.Mobile && member.Inside && member.Building.Available(member.Post))
                            { s.Garrison=member.Building; break; }
                    }
                    else if (s.Garrison==null) Evacuate(s);
                    Vector2 heading = arrival!=Vector2.zero ? arrival : at-s.Position;
                    s.ArrivalOrder=arrival!=Vector2.zero ? serial : -1;
                    s.Heading = arrival!=Vector2.zero ? arrival :
                        move && heading.sqrMagnitude > 1 ? heading.normalized : Vector2.zero;
                    if (move && s.Stats.Human && s.Party<0)
                    {
                        s.TrenchPaths=trenchPaths;
                        s.MarchOrder=serial;
                        s.RunOrder=run ? serial : -1;
                        var forward=s.Heading==Vector2.zero ? guide.Facing : s.Heading;
                        if (posts==null) AssignMarch(s,forward,at);
                        else
                        {
                            s.TrenchOrder=serial;
                            AssignPosts(s,guide,posts,reported);
                        }
                        if (posts==null || posts.Length>1) UncrossMarch(s,guide,posts!=null);
                    }
                    for (int i = 0; i < s.People.Length; ++i)
                    {
                        Person person = s.People[i];
                        Vector2 point = s.MarchOrder==serial ? person.MarchGoal :
                            person==guide ? s.Destination : halt ? person.Position : at+s.Slot(i,heading,serial);
                        if (job != null) point = WorkSpot(job,s,i);
                        // A halt or an unassigned walker stops wherever the message arrives.
                        bool unassigned=posts!=null && point==default;
                        Vector2? target=(halt && s.Stats.Human || unassigned) ? null : point;
                        if (person == guide)
                        {
                            if (!person.Accept(Map,target ?? person.Position,serial))
                            {
                                s.Respond("Cannot reach destination",OrderReply.Unreachable);
                                EndApproach(s,stuck:true);
                                break;
                            }
                            if (person.Short && !unassigned)
                            {
                                float gap = (person.Destination-(posts==null ? at : point)).magnitude;
                                s.Respond($"Stopping {gap:F0} m short: no way through",OrderReply.Short);
                                if (job != null) { EndApproach(s,stuck:true); break; }
                            }
                        }
                        else network.Local(person,i,serial,() =>
                            person.Accept(Map,target ?? person.Position,serial),point:target);
                    }
                }
                network.Report(s,Supported(s));
            });
        }

        static void AssignPosts(Section s,Person guide,Vector2[] posts,int reported)
        {
            int next=0;
            bool Expected(Person p) => (reported & (1<<p.Slot))!=0;
            void Assign(Person p)
            {
                if (next<posts.Length) p.MarchGoal=posts[next++];
            }
            foreach (var p in s.People) p.MarchOffset=p.MarchGoal=default;
            if (Expected(guide)) Assign(guide);
            foreach (var p in s.People)
                if (p!=guide && p.Mobile && Expected(p)) Assign(p);
            // A returning member can fill a vacancy. Keep any remaining
            // place for a walker who went down while the order travelled.
            if (!Expected(guide)) Assign(guide);
            foreach (var p in s.People)
                if (p!=guide && p.Mobile && !Expected(p)) Assign(p);
            foreach (var p in s.People)
                if (p.Health==Condition.Unable && Expected(p)) Assign(p);
        }

        // Reserve distinct, mutually accessible endpoints before the local
        // messages go out. Fold a blocked wing around the destination rather
        // than snapping several walkers onto the same side of a wall.
        void AssignMarch(Section s,Vector2 forward,Vector2 at)
        {
            var guide=s.Leader;
            guide.MarchGoal=at;
            guide.MarchOffset=Vector2.zero;
            if (Map.Routes.Nearest(at,Travel.Foot,out var free)) at=free;
            int rank=0;
            foreach (var p in s.People)
            {
                if (p==guide) continue;
                p.MarchGoal=at;
                p.MarchOffset=Vector2.zero;
                if (!p.Mobile) continue;
                ++rank;
                float phase=p.Key*2.4f+s.LastOrder*.83f;
                float side=rank%2==1 ? 1 : -1;
                float width=rank==5 ? 0 : side*(rank<=2 ? 2.1f : 3.45f);
                float depth=rank==5 ? 4.45f : rank<=2 ? 1.2f : 3.45f;
                p.MarchOffset=new Vector2(width+.26f*Mathf.Sin(phase),depth+.34f*side+.18f*Mathf.Cos(phase))*(1+.36f*s.Spacing);
                var offset=Vector2.Perpendicular(forward)*p.MarchOffset.x-forward*p.MarchOffset.y;
                for (int k=0;k<32;k++)
                {
                    float angle=phase+k*2.4f;
                    var spot=k==0 ? at+offset : at+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(1.9f+.13f*k);
                    if (!Map.Routes.OpenSegment(at,spot,Travel.Foot)) continue;
                    bool taken=false;
                    foreach (var other in s.People)
                    {
                        if (other==p) break;
                        if (other.Mobile && (spot-other.MarchGoal).sqrMagnitude<3.24f) { taken=true; break; }
                    }
                    if (!taken) { p.MarchGoal=spot; break; }
                }
            }
        }

        readonly List<Vector2> guidePath=new();

        // Measure both sets of stations on the same walk, including anyone
        // already around a corner. The file can extend past either end.
        float AlongTrench(Vector2 from,Vector2 point)
        {
            float length=0, at=0, best=float.PositiveInfinity;
            for (int i=0;i<guidePath.Count;i++)
            {
                var leg=guidePath[i]-from;
                float span=leg.magnitude;
                if (span==0) continue;
                var axis=leg/span;
                float along=Vector2.Dot(point-from,axis);
                if (i>0) along=Mathf.Max(0,along);
                if (i+1<guidePath.Count) along=Mathf.Min(span,along);
                float gap=(point-from-axis*along).sqrMagnitude;
                if (gap<best)
                {
                    best=gap;
                    // A reversal can leave the next walker just past a turn
                    // outside this path. Measure back from the bend there.
                    at=i==0 ? span-(point-guidePath[i]).magnitude :
                        i==guidePath.Count-1 ? length+(point-from).magnitude : length+along;
                }
                length+=span;
                from=guidePath[i];
            }
            return at;
        }

        void UncrossMarch(Section s,Person guide,bool trench)
        {
            int first=trench ? 0 : guide.Slot+1;
            bool Eligible(Person p) => trench ? p.MarchGoal!=default : p.Mobile;
            // The leader may be off the floor, or already standing on the
            // click. Span the file with one walk before assigning any routes.
            bool linked=false;
            float longest=-1;
            Vector2 from=default,to=default;
            if (trench)
                foreach (var p in s.People)
                {
                    if (!Eligible(p) || !p.Mobile || Map.CutWeight(p.Position)<Battlefield.TrenchFloor) continue;
                    float distance=longest;
                    var far=p.Position;
                    foreach (var q in s.People)
                    {
                        if (!Eligible(q)) continue;
                        float gap=(q.MarchGoal-p.Position).sqrMagnitude;
                        // A station closed during delivery still belongs to
                        // its walker, but cannot describe the file's turns.
                        if (gap<=distance || !Map.Routes.Free(q.MarchGoal,Travel.Foot)) continue;
                        distance=gap;
                        far=q.MarchGoal;
                    }
                    if (distance<=longest) continue;
                    if (TrenchWalk.Open(Map,p.Position,far)) { linked=true; continue; }
                    longest=distance;
                    from=p.Position;
                    to=far;
                }
            bool bent=longest>=0 && trenchPaths.Plan(Map,from,to,guidePath);
            linked|=bent;
            int count=bent ? s.People.Length : 0;
            System.Span<float> start=stackalloc float[count], finish=stackalloc float[count];
            if (bent)
                foreach (var p in s.People)
                    if (Eligible(p))
                    {
                        start[p.Slot]=AlongTrench(from,p.Position);
                        finish[p.Slot]=AlongTrench(from,p.MarchGoal);
                    }
            bool swapped;
            do
            {
                swapped=false;
                for (int i=first;i<s.People.Length;i++)
                {
                    var a=s.People[i];
                    if (!Eligible(a) || a==guide && !linked) continue;
                    for (int j=i+1;j<s.People.Length;j++)
                    {
                        var b=s.People[j];
                        if (!Eligible(b) || b==guide && !linked) continue;
                        float order=bent ? (start[i]-start[j])*(finish[i]-finish[j]) :
                            Vector2.Dot(a.Position-b.Position,a.MarchGoal-b.MarchGoal);
                        if (order>=-.01f) continue;
                        if (bent) (finish[i],finish[j])=(finish[j],finish[i]);
                        (a.MarchGoal,b.MarchGoal)=(b.MarchGoal,a.MarchGoal);
                        (a.MarchOffset,b.MarchOffset)=(b.MarchOffset,a.MarchOffset);
                        swapped=true;
                    }
                }
            } while (swapped);
        }

        readonly Dictionary<Group,(int cuts,int foot,int leader,Vector2 from,bool covered)> trenchCourses=new();

        // Project a plan using only the company's own report and public terrain.
        public void UpdateCourse(Group record)
        {
            if (!record.ActiveOrder || record.Party>=0 || record.Order is Intent.Hold or Intent.SupplyWait)
            {
                if (trenchCourses.Count>0) trenchCourses.Remove(record);
                if (record.CourseRevision!=-1 || record.Course.Count!=0) record.ClearCourse();
                return;
            }
            // Only a bend can still need clipping on an unchanged approach.
            if (record.TrenchPosts!=null && record.Course.Count<=1 && record.CourseRevision==Map.Routes.Revision &&
                trenchCourses.TryGetValue(record,out var saved) && saved.cuts==Map.Cuts.Count &&
                saved.leader==record.LeaderSlot && saved.from.Equals(record.Position)) return;
            bool covered=false;
            if (record.TrenchPosts!=null && Map.CutWeight(record.Position)>=Battlefield.TrenchFloor)
            {
                // A roll call can put a new guide on the floor. A fresh cut
                // can join two runs without changing the foot navigation grid.
                int foot=Map.Routes.RevisionOf(Travel.Foot);
                bool cached=trenchCourses.TryGetValue(record,out var prior);
                covered=prior.covered;
                bool moved=prior.from!=record.Position;
                if (!cached || record.CourseRevision<0 || prior.leader!=record.LeaderSlot || prior.foot!=foot ||
                    (covered && record.Course.Count>0
                        ? moved && !TrenchWalk.Open(Map,record.Position,record.Course[0])
                        : prior.cuts!=Map.Cuts.Count || moved && !TrenchWalk.Open(Map,prior.from,record.Position)))
                {
                    // A blocked run keeps an empty course until the way reopens.
                    record.ClearCourse();
                    covered=trenchPaths.PassageTo(Map,record.Position,record.Destination,record.Course)!=TrenchWalk.Passage.Separate;
                    trenchCourses[record]=(Map.Cuts.Count,foot,record.LeaderSlot,record.Position,covered);
                }
                else if (moved) trenchCourses[record]=(prior.cuts,foot,prior.leader,record.Position,covered);
                if (covered) record.CourseRevision=Map.Routes.Revision;
            }
            else if (trenchCourses.Count>0 && trenchCourses.Remove(record)) record.ClearCourse();
            if (record.CourseRevision!=Map.Routes.Revision)
            {
                bool open=record.CourseRevision>=0 && record.Course.Count>0;
                var from=record.Position;
                for (int i=0;open && i<record.Course.Count;i++)
                {
                    open=Map.Routes.OpenSegment(from,record.Course[i],record.Stats.Travel);
                    from=record.Course[i];
                }
                if (!open) Map.Routes.Plan(record.Position,record.Destination,record.Stats.Travel,record.Course,
                    exact:record.TrenchPosts!=null);
                record.CourseRevision=Map.Routes.Revision;
            }
            while (record.Course.Count>1 && (record.Position-record.Course[0]).sqrMagnitude<12 &&
                (covered ? TrenchWalk.Open(Map,record.Position,record.Course[1]) :
                    Map.Routes.OpenSegment(record.Position,record.Course[1],record.Stats.Travel)))
                record.Course.RemoveAt(0);
        }

        // A unit sent where another stands or is heading forms up beside it,
        // ring by ring round the point, instead of on top of it.
        Vector2 Alongside(Section s, Vector2 at)
        {
            // A six-person squad is about seven metres wide at its destination.
            float Size(Section t) => t.Stats.Members >= 6 || t.Stats.Travel == Travel.Wheel ? 3.5f : 2.6f;
            bool Taken(Vector2 p)
            {
                foreach (var other in Teams(s.Side))
                {
                    if (other == s || other.Wiped || other.Safe || other.Isolated || other.Garrison != null ||
                        other.Work != null) continue;
                    float room = Size(s)+Size(other);
                    if ((other.Destination-p).sqrMagnitude < room*room) return true;
                }
                return false;
            }
            if (!Taken(at)) return at;
            float spacing = Size(s)*2+1;
            var travel = s.Stats.Travel;
            for (int ring = 1; ring <= 4; ++ring)
            {
                int count = 6*ring;
                for (int k = 0; k < count; ++k)
                {
                    float angle = (k+.5f*(ring%2))*Mathf.PI*2/count;
                    var p = at+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*spacing*ring;
                    if (!Map.Size.Inside(p,2) || !Map.Routes.Free(p,travel) || Taken(p)) continue;
                    return p;
                }
            }
            return at;
        }

        // Immediate setup for deterministic test and capture fixtures only.
        internal string Deploy(Role role, out Group result)
        {
            result = null;
            string error = Deploy(Company,role,out var s);
            if (error != null) return error;
            result = Groups[s.Id];
            if (Company.HasRally) Move(result,Company.Rally);
            return null;
        }

        internal string Deploy(Force f, Role role, out Section s)
        {
            s = null;
            string error = CheckRecruit(f,role,false,null,out var order).Error;
            if (error != null) return error;
            if (!FindBay(f,role,out Vector2 entry)) return "No open muster space. Select another base.";
            f.Supplies-=order.cost;
            f.Personnel-=order.staff;
            s = Muster(f,role,entry,f.Depot.Name);
            return null;
        }

        public static int Price(Works type, float length = 0)
        {
            var plan = Blueprint.Of(type);
            return plan.Line ? Mathf.CeilToInt(length)*plan.Cost : plan.Cost;
        }

        public static int StaffCost(Works type) => Blueprint.Of(type).Staff;

        // Keep the same distance preference in the placement preview and
        // automatic dispatch. A close generalist can beat a distant specialist.
        static float WorkerScore(Role role,Works type,float distanceSquared)
        {
            bool defence=Blueprint.Of(type).Defence;
            return role switch
            {
                Role.Mole when type==Works.Trench=>distanceSquared*.25f,
                Role.Specialist=>defence ? distanceSquared*.6f+2 : distanceSquared*1.5f+36,
                Role.Engineer=>distanceSquared+(defence && type!=Works.Trench?36:0),
                _=>float.PositiveInfinity
            };
        }

        // Explicit assignments and queued jobs may take a posted crew away.
        // An automatic offer must respect both the report and the accepted post.
        bool AvailableBuilder(Section s,Group g) => g.AvailableForWork(Ticks) &&
            !s.Wiped && !s.Safe && !s.Isolated && !s.InboundOrder && s.Garrison==null &&
            s.Work==null && s.Queue.Count==0 && s.Leader.Mobile &&
            (!s.Stats.Human || !s.Leader.UnderFire(Ticks));

        public Group Worker(Works type, Vector2 at, Group selected = null) => Worker(Own,type,at,selected);

        Group Worker(Force f, Works type, Vector2 at, Group selected)
        {
            var plan = Blueprint.Of(type);
            if (selected?.Side==f.Side && Orderable(selected) && plan.CanBuild(selected.Role)) return selected;
            Group nearest = null;
            float best=float.PositiveInfinity;
            foreach (var g in Desk(f.Side).Units)
            {
                if (!Orderable(g) || !AvailableBuilder(Team(g),g)) continue;
                float score=WorkerScore(g.Role,type,DistanceSquared(g.Position,at));
                if (score<best) { best=score; nearest=g; }
            }
            return nearest;
        }

        static bool WorkInterrupted(Duty duty) =>
            duty is Duty.Resting or Duty.SeekingShelter or Duty.Assisting or Duty.Carrying or Duty.Evacuated;

        float BuilderRate(Force f,Blueprint plan,Role role,Vector2 at,float progress=0,bool conversion=false)
        {
            float rate=plan.Rate(role,progress)*f.WorkRate(plan.Type,role,conversion);
            if (!(role==Role.Mole && plan.Type==Works.Trench) && WorkshopAt(f.Side,at)) rate*=f.WorkshopRate;
            return rate;
        }

        // Roughly how long a crew takes to walk over and build it, for the preview.
        public int BuildSeconds(Works type, float length, Group crew, Vector2 at)
        {
            var plan = Blueprint.Of(type);
            int hands = 0;
            foreach (ref readonly var p in crew.Reports)
                if (p.OnField && p.Condition!=Condition.Unable && !WorkInterrupted(p.Duty) &&
                    !(crew.Stats.Human && (p.UnderFire || p.Pinned))) ++hands;
            float rate = BuilderRate(Of(crew.Side),plan,crew.Role,at)*hands;
            if (rate <= 0) return -1;
            float total = plan.Line ? plan.Work*Mathf.Max(1,length) : plan.Work;
            // An excavator only levels the first part of a building's ground.
            if (crew.Role == Role.Mole && !plan.Line) total *= .4f;
            return Mathf.CeilToInt(total/rate+(crew.Position-at).magnitude/crew.Stats.Speed);
        }

        // Why the company can't start this blueprint at all right now. Work
        // never waits on a free crew: it is planned and picked up when one is.
        public string BuildError(Works type, Group selected = null) => BuildError(Own,type);

        internal string BuildError(Force f, Works type) => CheckBuild(f,type).Error;

        internal OrderCheck CheckBuild(Force f,Works type)
        {
            var plan=Blueprint.Of(type);
            if (Winner!=0) return new OrderCheck("Battle over");
            if (type==Works.Research && f.OpenCountry) return new OrderCheck("Research runs at the main FOB");
            int minimum=plan.Line && type!=Works.Trench ? plan.Cost*3 : plan.Cost;
            var cost=OrderCheck.Cost(f,minimum,plan.Staff);
            if (!cost.Success) return cost;
            if (type == Works.ForwardBase)
            {
                // Forward bases standing or planned, besides the main FOB; a lost
                // one no longer counts.
                int posts = 0;
                for (int i = 1; i < f.Sites.Count; ++i) if (f.Sites[i].Type == Works.ForwardBase && !f.Sites[i].Lost) ++posts;
                foreach (var w in f.Works) if (w.Type == Works.ForwardBase) ++posts;
                if (posts >= 4) return new OrderCheck("Four forward bases at most");
            }
            return default;
        }

        // A building at a point, or a straight line from a to b.
        public string CheckWork(Works type, Vector2 a, Vector2 b, Group selected = null, float yaw = 0)
        {
            string error = BuildError(Own,type);
            if (error != null) return error;
            return Blueprint.Of(type).Line ? PlanLine(Own,type,new List<Vector2>{ a,b },out _,out _,out _) : Placement(Own,type,a,yaw);
        }

        // A dragged line: trenches are checked as they will be dug, zigzag and joined.
        public string CheckPath(Works type, List<Vector2> path)
        {
            string error = BuildError(Own,type);
            if (error != null) return error;
            return PlanLine(Own,type,path,out _,out _,out _);
        }

        static bool InRect(Vector2 p, Vector2 at, float yaw, float width, float depth, float gap)
        {
            float hw=width*.5f+gap, hd=depth*.5f+gap;
            float reach=hw+hd;
            if (DistanceSquared(p,at)>reach*reach) return false;
            var local = Footprint.ToLocal(p,at,yaw);
            return Mathf.Abs(local.x)<=hw && Mathf.Abs(local.y)<=hd;
        }

        // Base areas: research and service buildings go up near a forward base
        // or the HQ, or close to an outpost or depot that keeps them supplied.
        public static float BaseReach(Site site) => site.Type switch
        {
            Works.ForwardBase => site.Run==null ? 60 : 50, Works.Outpost or Works.Depot => 28, _ => 0
        };
        public const float PresenceReach = 30, BuildingStandoff = 25, DefenceStandoff = 8;

        internal bool InBaseArea(Force f, Vector2 p)
        {
            foreach (var site in f.Sites)
            {
                float r = BaseReach(site);
                if (!site.Lost && r > 0 && DistanceSquared(site.Position,p) < r*r) return true;
            }
            return false;
        }

        // Where our people are: a base area, or within reach of any unit on the ground.
        internal bool Present(Force f, Vector2 p)
        {
            if (InBaseArea(f,p)) return true;
            foreach (var team in Teams(f.Side))
                if (!team.Safe && !team.Wiped &&
                    DistanceSquared(team.Leader.Position,p) < PresenceReach*PresenceReach) return true;
            return false;
        }

        // The nearest enemy this side's headquarters has heard of in the last minute.
        internal bool NearestThreat(Force f, Vector2 p, float within, out Vector2 threat,bool nearest=true)
        {
            threat = p;
            float best = within*within;
            bool found = false;
            foreach (var pair in Desk(f.Side).Contacts)
            {
                var c = pair.Value;
                if (Ticks-c.At > 1200) continue;
                float d = DistanceSquared(c.Position,p);
                if (d < best)
                {
                    threat=c.Position;
                    if (!nearest) return true;
                    best=d;
                    found=true;
                }
            }
            return found;
        }

        // Area and enemy rules shared by buildings, lines and the ground tint.
        internal const string OutsideArea="Outside build area";
        internal const string NearEnemy="Enemy too close";

        // Report the nearest *edge*, so the hint also works between overlapping
        // base areas and for units with a smaller construction radius.
        internal (Vector2 center,float radius,string name,int gap) NearestArea(Blueprint plan,Vector2 p)
        {
            float best=float.PositiveInfinity, reach=0;
            string name=null;
            Vector2 center=p;
            void Consider(Vector2 at,float radius,string label)
            {
                float gap=Vector2.Distance(at,p)-radius;
                if (gap>=best) return;
                best=gap;
                reach=radius;
                center=at;
                name=label;
            }
            foreach (var site in Own.Sites)
                if (!site.Lost && BaseReach(site)>0) Consider(site.Position,BaseReach(site),site.Name);
            if (!plan.NeedsBase)
                foreach (var team in Teams(Viewer))
                    if (!team.Safe && !team.Wiped) Consider(team.Leader.Position,PresenceReach,OwnGroups[team.Id].Call);
            return (center,reach,name,name==null ? 0 : Mathf.Max(0,Mathf.FloorToInt(best)+1));
        }

        internal string AreaError(Force f, Blueprint plan, Vector2 p)
        {
            if (plan.NeedsBase ? !InBaseArea(f,p) : !Present(f,p)) return OutsideArea;
            if (NearestThreat(f,p,plan.Defence ? DefenceStandoff : BuildingStandoff,out _,nearest:false)) return NearEnemy;
            return null;
        }

        // The most height a footprint may span: buildings a fifth of their
        // length, dug-in defences nearly a third, never less than 70 cm.
        static float Size(Blueprint plan) => plan.Line ? 2 : Mathf.Max(plan.Width,plan.Depth);
        static float Grade(Blueprint plan) => Mathf.Max(.7f/Size(plan),plan.Defence ? .3f : .2f);
        static float Steepness(Blueprint plan) => Grade(plan)*Size(plan);

        // Why a point of ground can't take work: a building or scenery.
        string Blocker(Force f,Vector2 p)
        {
            foreach (var b in Map.Structures)
                if (!b.Collapsed && b.Contains(p,.3f)) return "Blocked by "+(KnownSiteName(b.Service,f.Side) ?? b.Name);
            return "Blocked by rocks or fences";
        }

        // Whether one point of ground could take this kind of work: the tint
        // under the build tool. The full footprint is checked by Placement.
        public string GroundAt(Works type, Vector2 p)
        {
            var plan = Blueprint.Of(type);
            var f = Own;
            if (!Map.Size.Inside(p,1)) return "Too close to the edge";
            string error = AreaError(f,plan,p);
            if (error != null) return error;
            if (Map.Shore(p) < 1.3f || Map.Bridge(p,4)) return "Too near the water";
            if (!plan.Line && Map.OnRoad(p)) return "On a road";
            if (!Map.Routes.Buildable(p)) return Blocker(f,p);
            if (type != Works.Trench && Map.CutWeight(p) > .45f) return "A trench is in the way";
            if (Company.Inbound.Reserved(p,.2f) || Rival.Inbound.Reserved(p,.2f)) return "Leave the delivery road open";
            const float span = 1.5f;
            float h = Map.Natural(p);
            float rise = Mathf.Max(Mathf.Abs(Map.Natural(p+new Vector2(span,0))-h),Mathf.Abs(Map.Natural(p+new Vector2(0,span))-h));
            return rise > Grade(plan)*span ? "Too steep" : null;
        }

        // Whether a building fits: open, dry, fairly level ground inside the
        // build area, off the roads and clear of other buildings, planned work,
        // trenches and the delivery lanes. People standing on the spot are no
        // obstacle; they step aside when the work is placed.
        internal string Placement(Force f, Works type, Vector2 at, float yaw,bool clearGrowth=true)
        {
            var plan = Blueprint.Of(type);
            float radius=plan.Radius;
            if (!Map.Size.Inside(at,radius+1)) return "Too close to the edge";
            string error = AreaError(f,plan,at);
            if (error != null) return error;
            bool Overlaps(Vector2 center,float angle,Blueprint other)
            {
                const float gap=1.2f;
                // Both rectangles grow on both axes. Bound their corners before rotating either.
                float reach=radius+(other.Width+other.Depth)*.5f+2*gap;
                return DistanceSquared(at,center)<=reach*reach &&
                    Footprint.Overlap(at,yaw,plan.Width,plan.Depth,center,angle,other.Width,other.Depth,gap);
            }
            // Explain the overlapping site before its blocked terrain cells.
            foreach (var side in sides)
                foreach (var site in side.Sites)
                    if (!site.Lost && Overlaps(site.Position,site.Yaw,site.Plan))
                        return "Blocked by "+(KnownSiteName(site,f.Side) ?? "another building");
            float hw = plan.Width*.5f+.4f, hd = plan.Depth*.5f+.4f;
            var right=Footprint.ToWorld(Vector2.right,Vector2.zero,yaw);
            var forward=Vector2.Perpendicular(right);
            float low = float.MaxValue, high = float.MinValue;
            for (float z = -hd; z <= hd+.01f; z += .9f)
            for (float x = -hw; x <= hw+.01f; x += .9f)
            {
                var p = at+(right*x+forward*z);
                if (Map.Shore(p) < 1.48f || Map.Bridge(p,4)) return "Too near the water";
                bool inner = Mathf.Abs(x) <= hw-.4f && Mathf.Abs(z) <= hd-.4f;
                if (inner && Map.OnRoad(p)) return "On a road";
                // Automatic searches only test eligibility. Avoid scanning every
                // structure for a name at each rejected footprint.
                if (clearGrowth ? !Map.Routes.Buildable(p) : !Map.Routes.Free(p,Travel.Foot))
                    return clearGrowth ? Blocker(f,p) : "Obstructed";
                if (Map.CutWeight(p) > .45f) return "A trench is in the way";
                if (Company.Inbound.Reserved(p,.2f) || Rival.Inbound.Reserved(p,.2f)) return "Leave the delivery road open";
                float h = Map.Natural(p);
                if (h < low) low = h;
                if (h > high) high = h;
            }
            if (high-low > Steepness(plan)) return "Too steep";
            foreach (var job in f.Works)
            {
                if (!job.Line && Overlaps(job.Start,job.Yaw,job.Plan))
                    return "Blocked by planned "+job.Plan.Name.ToLowerInvariant();
                if (!job.Line) continue;
                float pad=job.Plan.Width*.5f;
                float reach=job.Length+radius+pad*2;
                if ((job.Start-at).sqrMagnitude>reach*reach) continue;
                // Test each full segment in footprint space, including its final
                // fraction of a metre. Don't walk the whole path for each sample.
                Vector2 Local(Vector2 p) => new(Vector2.Dot(p-at,right),Vector2.Dot(p-at,forward));
                var a=Local(job.Start);
                for (int i=1;i<job.Path.Count;i++)
                {
                    var b=Local(job.Path[i]);
                    var mid=(a+b)*.5f;
                    var half=(b-a)*.5f;
                    float dx=plan.Width*.5f+pad, dz=plan.Depth*.5f+pad;
                    if (Mathf.Abs(mid.x)<=dx+Mathf.Abs(half.x) && Mathf.Abs(mid.y)<=dz+Mathf.Abs(half.y) &&
                        Mathf.Abs(mid.x*half.y-mid.y*half.x)<=dx*Mathf.Abs(half.y)+dz*Mathf.Abs(half.x))
                        return "Blocked by planned "+job.Plan.Name.ToLowerInvariant();
                    a=b;
                }
            }
            return null;
        }

        // The free-standing orientation when the player hasn't turned the model.
        float DefaultYaw(Works type, Vector2 at, float fallback)
        {
            var plan = Blueprint.Of(type);
            var f = Own;
            if (plan.Garrison)
            {
                var threat = NearestThreat(f,at,150,out var seen) ? seen : Foe.Sites[0].Position;
                var toward = threat-at;
                if (toward.sqrMagnitude > .01f)
                {
                    // The models' fronts: a gun pit's and a bunker's slit face +z.
                    float front = plan.Model is "MGNest" or "Bunker" or "Outpost" ? 1 : -1;
                    return Mathf.Atan2(toward.x*front,toward.y*front)*Mathf.Rad2Deg;
                }
                return fallback;
            }
            return fallback;
        }

        const int LineLimit=90;

        string PathError(Force f, Works type, List<Vector2> path,bool link=false,TrenchHub? draft=null)
        {
            float length=Assignment.PathLength(path);
            if (length < (link ? .5f : 3)) return "Drag a longer line";
            if (length > LineLimit) return "Keep it under 90 m";
            bool cut = type == Works.Trench;
            var plan = Blueprint.Of(type);
            float checkedAt = -10, walked = 0;
            for (int i = 1; i < path.Count; ++i)
            {
                float leg = (path[i]-path[i-1]).magnitude;
                int steps=Mathf.Max(1,Mathf.CeilToInt(leg/.8f));
                for (int k=i==1 ? 0 : 1;k<=steps;k++)
                {
                    float m=leg*k/steps;
                    var p = Vector2.Lerp(path[i-1],path[i],(float)k/steps);
                    if (!Map.Size.Inside(p,1)) return "Too close to the edge";
                    // The area and enemy rules every few metres along the line.
                    if (walked+m-checkedAt >= 4 || i==path.Count-1 && k==steps)
                    {
                        checkedAt = walked+m;
                        string area = AreaError(f,plan,p);
                        if (area != null) return area;
                    }
                    if (Map.Shore(p) < 1.2f || Map.Bridge(p,4)) return "Too near the water";
                    if (!Map.Routes.Buildable(p)) return Blocker(f,p);
                    if (!cut && Map.CutWeight(p) > .45f) return "A trench is in the way";
                    if (draft.HasValue && draft.Value.Contains(p,plan.Width*.5f)) return "Blocked by new building";
                    if (Company.Inbound.Reserved(p,0) || Rival.Inbound.Reserved(p,0)) return "Leave the delivery road open";
                    foreach (var side in sides)
                        foreach (var site in side.Sites)
                            if (!site.Lost && InRect(p,site.Position,site.Yaw,site.Plan.Width,site.Plan.Depth,cut ? plan.Width*.5f : .6f))
                                return "Blocked by "+(KnownSiteName(site,f.Side) ?? "another building");
                    // A line can't run through a building still being planned.
                    foreach (var job in f.Works)
                        if (!job.Line && job.Type != Works.Fortify && InRect(p,job.Start,job.Yaw,job.Plan.Width,job.Plan.Depth,cut ? plan.Width*.5f : .4f))
                            return "Blocked by planned "+job.Plan.Name.ToLowerInvariant();
                }
                walked += leg;
            }
            return null;
        }

        // Player placement at a point, or along a straight line (hotkeys and checks).
        public string Commission(Works type, Vector2 a, Vector2 b, Group selected = null, float yaw = 0)
        {
            var path = Blueprint.Of(type).Line ? new List<Vector2>{ a,b } : null;
            return Commission(type,a,path,yaw,selected != null ? new[]{ selected } : null,false);
        }

        // Player placement: a building at a point or a line along a dragged path,
        // for the selected builders (after their current job with queue), or for
        // whichever idle crew picks it up.
        public string Commission(Works type, Vector2 at, List<Vector2> path, float yaw, IList<Group> builders, bool queue,
            int side=1, TrenchShape shape=TrenchShape.Zigzag)
        {
            var crews = new List<Section>();
            var plan = Blueprint.Of(type);
            if (builders != null)
                foreach (var g in builders)
                    if (g.Side==side && Orderable(g) && plan.CanBuild(g.Role)) crews.Add(Team(g));
            return Commission(Of(side),type,at,path,yaw,crews,queue,shape).Error;
        }

        internal OrderCheck Commission(Force f, Works type, Vector2 at, List<Vector2> path, float yaw, List<Section> crews,
            bool queue, TrenchShape shape=TrenchShape.Zigzag)
        {
            var plan = Blueprint.Of(type);
            var result=CheckBuild(f,type);
            if (!result.Success) return result;
            List<Vector2> route=null;
            if (plan.Line)
            {
                // Only buildings keep an access preview during commission. Lines can reuse its buffer.
                result=CheckLine(f,type,path,out route,out _,out _,staffAccess,shape:shape);
                if (!result.Success) return result;
            }
            else
            {
                var error=Placement(f,type,at,yaw);
                if (error!=null) return new OrderCheck(error);
            }
            var job = new Assignment { Type = type, Side = f.Side, Yaw = yaw, Start = at, End = at };
            if (plan.Line)
            {
                job.Path.AddRange(route);
                job.Measure();
            }
            Book(f,job);
            foreach (var crew in crews) Assign(crew,job,queue);
            if (crews.Count == 0) Dispatch(f,true);
            return default;
        }

        void Book(Force f,Assignment job)
        {
            job.Paid = Price(job.Type,job.Length);
            job.Staff = job.Plan.Staff;
            f.Supplies -= job.Paid;
            f.Personnel -= job.Staff;
            f.AddWork(job);
            Clear(f,job);
        }

        // Builders join a job already planned: any of them that can build it.
        public bool Help(Assignment job, IList<Group> builders, bool queue)
        {
            if (!Of(job.Side).Works.Contains(job)) return false;
            bool sent = false;
            foreach (var g in builders)
                if (g.Side==job.Side && Orderable(g)) sent|=Help(job,Team(g),queue);
            return sent;
        }

        bool Help(Assignment job,Section crew,bool queue)
        {
            if (!job.Plan.CanBuild(crew.Role) || crew.Role==Role.Mole &&
                (job.Building!=null || job.Plan.Rate(Role.Mole,job.Progress)<=0)) return false;
            Assign(crew,job,queue);
            return true;
        }

        // The planned job under a point, for helping or cancelling it.
        public Assignment WorkAt(Vector2 p)
        {
            foreach (var job in Own.Works)
                if (job.Building!=null ? job.Building.Contains(p,.4f) : job.Away(p) < (job.Line ? 1.4f : .3f)) return job;
            return null;
        }

        // Jobs the selected unit will take up after its current one.
        public int Queued(Group g) => Registered(g) ? Team(g).Queue.Count : 0;

        // How a dragged line will be built: trenches joined and zigzagged.
        public List<Vector2> Route(Works type, List<Vector2> path)
        {
            PlanLine(Own,type,path,out var route,out _,out _);
            return route;
        }

        // Carry the bay spacing across drag samples. Shift a whole span together
        // so a bend within it survives and the two returns stay parallel.
        static void TrenchBays(List<Vector2> path,List<Vector2> result)
        {
            const float span=4, depth=1.5f;
            float length=Assignment.PathLength(path);
            result.Clear();
            if (length>LineLimit || length<2*span)
            {
                result.AddRange(path);
                return;
            }
            result.Add(path[0]);
            int edges=2*Mathf.FloorToInt(length/(2*span)), first=-1;
            float walked=0, next=span*.5f;
            for (int i=1;i<path.Count;i++)
            {
                var delta=path[i]-path[i-1];
                float leg=delta.magnitude;
                while (edges>0 && next<=walked+leg)
                {
                    var point=path[i-1]+delta*((next-walked)/leg);
                    result.Add(point);
                    if (first<0)
                    {
                        first=result.Count;
                        result.Add(point);
                    }
                    else
                    {
                        var shift=Vector2.Perpendicular(point-result[first]).normalized*depth;
                        for (int j=first;j<result.Count;j++) result[j]+=shift;
                        result.Add(point);
                        first=-1;
                    }
                    next+=span;
                    edges--;
                }
                walked+=leg;
                if (!result[result.Count-1].Equals(path[i])) result.Add(path[i]);
            }
        }

        // Fighting trenches zigzag, so nobody can fire straight down their length.
        // Each line gets its own uneven rhythm from where it starts: bays of 3.4 to
        // 5.8 m, set 0.75 to 1.7 m off the drawn line, mostly alternating sides.
        // The two ends stay on the drawn line, and the same drag always gives the
        // same trench.
        static void Zigzag(List<Vector2> path,List<Vector2> result,bool mirror=false)
        {
            float length=Assignment.PathLength(path);
            result.Clear();
            if (!float.IsFinite(length))
            {
                result.AddRange(path);
                return;
            }
            result.Add(path[0]);
            Vector2 Along(float metres, out Vector2 tangent)
            {
                tangent = path.Count > 1 ? (path[1]-path[0]).normalized : Vector2.right;
                for (int i = 1; i < path.Count; ++i)
                {
                    var d = path[i]-path[i-1];
                    float leg = d.magnitude;
                    if (leg > .001f) tangent = d/leg;
                    if (metres <= leg) return path[i-1]+tangent*metres;
                    metres -= leg;
                }
                return path[path.Count-1];
            }
            uint seed = (uint)(Mathf.RoundToInt(path[0].x*8)*73856093 ^ Mathf.RoundToInt(path[0].y*8)*19349663) | 1;
            float Next()
            {
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                return (seed & 0xFFFFFF)/16777216f;
            }
            int side = Next() < .5f ? 1 : -1;
            if (mirror) side=-side;
            float walked=0;
            for (float at = Mathf.Lerp(3.4f,5.8f,Next()); at < length-2.2f; at += Mathf.Lerp(3.4f,5.8f,Next()))
            {
                var p = Along(at,out var tangent);
                result.Add(p+Vector2.Perpendicular(tangent)*side*Mathf.Lerp(.75f,1.7f,Next()));
                // A long stroke can shorten around bends. Stop only once the
                // generated line itself is already too long to commission.
                if (length>LineLimit)
                {
                    walked+=(result[result.Count-1]-result[result.Count-2]).magnitude;
                    if (walked>LineLimit) break;
                }
                if (Next() > .2f) side = -side;
            }
            result.Add(path[path.Count-1]);
        }

        // People standing on a new site step aside. While it goes up, anyone who
        // stops on it is moved off too; people passing through keep walking.
        void Clear(Force f, Assignment job)
        {
            float margin = job.Line ? job.Plan.Width*.5f+.4f : .9f;
            foreach (var team in Teams(f.Side))
            {
                if (team.Safe || team.Isolated) continue;
                // Everyone takes their own shortest way off, so the leader moves
                // last: before it walks, nobody follows its path across the site.
                for (int i = team.People.Length-1; i >= -1; --i)
                {
                    var p = i >= 0 ? team.People[i] : team.Leader;
                    if ((i >= 0 && p == team.Leader) || !p.CanStepAside(Ticks) || job.Away(p.Position)>margin) continue;
                    p.Accept(Map,Aside(job,p.Position,team.Stats.Travel),p.LastOrder);
                }
            }
        }

        // Keep sites clear while they are built.
        void ClearSites(Force f)
        {
            if (Ticks%40 != 13) return;
            foreach (var job in f.Works)
                if (job.Building==null && job.Type != Works.Trench) Clear(f,job);
        }

        Vector2 Aside(Assignment job, Vector2 p, Travel travel)
        {
            float clearance = travel == Travel.Wheel ? 4.5f : 2;
            Vector2 target;
            if (job.Line)
            {
                var q = NearestOnPath(job,p);
                var away = p-q;
                if (away.sqrMagnitude < .01f) away = Vector2.Perpendicular(job.End-job.Start);
                target = q+away.normalized*(job.Plan.Width*.5f+clearance);
            }
            else
            {
                var local = Footprint.ToLocal(p,job.Start,job.Yaw);
                float hw = job.Plan.Width*.5f+clearance, hd = job.Plan.Depth*.5f+clearance;
                if (hw-Mathf.Abs(local.x) < hd-Mathf.Abs(local.y)) local.x = (local.x < 0 ? -1 : 1)*hw;
                else local.y = (local.y < 0 ? -1 : 1)*hd;
                target = Footprint.ToWorld(local,job.Start,job.Yaw);
            }
            return Map.Routes.Nearest(target,travel,out var free,5) ? free : target;
        }

        static Vector2 NearestOnPath(Assignment job, Vector2 p)
        {
            var best = job.Start;
            float distance = float.MaxValue;
            for (int i = 1; i < job.Path.Count; ++i)
            {
                var q = Battlefield.NearestOnLine(p,job.Path[i-1],job.Path[i]);
                float d = (q-p).sqrMagnitude;
                if (d < distance) { distance = d; best = q; }
            }
            return best;
        }

        // Ground planned for work, so new units don't muster on it.
        bool Underfoot(Force f, Vector2 at, float radius)
        {
            foreach (var job in f.Works) if (job.Away(at) < radius+.5f) return true;
            return false;
        }

        const float ExcavatorReach=7.5f;

        // Where each member stands to work: spread along a line a step off it, round
        // a building's footprint, or at the face of a trench for an excavator.
        Vector2 WorkSpot(Assignment job, Section s, int i)
        {
            int n = s.People.Length;
            if (job.Building!=null)
            {
                float angle = i*2*Mathf.PI/n+.38f;
                return job.Start+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*job.Reach;
            }
            if (job.Line)
            {
                if (s.Role == Role.Mole)
                {
                    // An open cell beyond a grove may still be disconnected.
                    // Start on a reachable shoulder before clearing the line.
                    var face=job.Along(job.Metres);
                    for (int flank=0;flank<2;flank++)
                    {
                        var beside=Beside(job,job.Metres);
                        if (Map.Routes.NearestReachable(s.Leader.Position,beside,Travel.Wheel,out var m,4) &&
                            (m-face).sqrMagnitude<=ExcavatorReach*ExcavatorReach) return m;
                        job.Flank=-job.Flank;
                    }
                    return Beside(job,job.Metres);
                }
                float metres = job.Metres+(job.Length-job.Metres)*(i+.5f)/n;
                var p = job.Along(metres);
                var ahead = job.Along(metres+.6f)-p;
                if (ahead.sqrMagnitude < .0001f) ahead = job.End-job.Start;
                var spot = p+Vector2.Perpendicular(ahead).normalized*(job.Plan.Width*.5f+.5f);
                return Map.Routes.NearestReachable(s.People[i].Position,spot,Travel.Foot,out var q,3) ? q : spot;
            }
            var plan = job.Plan;
            float hw = plan.Width*.5f+1f, hd = plan.Depth*.5f+1f;
            float t = (i+.5f)/n*4;
            var local = t < 1 ? new Vector2(Mathf.Lerp(-hw,hw,t),-hd) : t < 2 ? new Vector2(hw,Mathf.Lerp(-hd,hd,t-1)) :
                t < 3 ? new Vector2(Mathf.Lerp(hw,-hw,t-2),hd) : new Vector2(-hw,Mathf.Lerp(hd,-hd,t-3));
            var world = Footprint.ToWorld(local,job.Start,job.Yaw);
            return Map.Routes.NearestReachable(s.People[i].Position,world,s.Stats.Travel,out var r,4) ? r : world;
        }

        // Where an excavator sits while it digs: on the open side of the whole
        // line, clear of the cut, the same side from start to finish.
        Vector2 Beside(Assignment job, float metres)
        {
            var across = Vector2.Perpendicular(job.End-job.Start);
            if (across.sqrMagnitude < .0001f) across = Vector2.up;
            across.Normalize();
            // Keep the cut within the boom's reach, alongside the tracks.
            float reach = job.Plan.Width*.5f+2.6f;
            var p = job.Along(metres);
            if (job.Flank == 0)
                job.Flank = Map.Routes.Free(p+across*reach,Travel.Wheel) || !Map.Routes.Free(p-across*reach,Travel.Wheel) ? 1 : -1;
            return p+across*job.Flank*reach;
        }

        void Assign(Section s, Assignment job, bool queue)
        {
            var record=Desk(s.Side).Units[s.Id];
            var active=record.PendingWork ?? s.Work;
            if (queue && record.Order==Intent.Work && active!=null)
            {
                if (active!=job && !s.Queue.Contains(job)) s.Queue.Add(job);
            }
            else
            {
                s.Queue.Clear();
                Send(s,job);
            }
        }

        void Send(Section s, Assignment job)
        {
            string task = job.Conversion ? job.Label : job.Type == Works.Trench ? "Dig trench" : job.Type == Works.Fortify ? "Fortify "+job.Building.Name :
                "Build "+job.Plan.Name.ToLowerInvariant();
            Transmit(s,Intent.Work,job.Line ? job.Focus : job.Start,task,job);
            Planner(Of(job.Side))?.SentBuilder(Desk(job.Side).Units[s.Id],job);
        }

        // Whether someone who can finish the job has it. An excavator levelling a
        // building's ground helps, but doesn't keep the builders away.
        internal bool Claimed(Assignment job,bool helpers=false,bool queued=true)
        {
            var units=Desk(job.Side).Units;
            foreach (var s in Teams(job.Side))
            {
                if (!helpers && job.Type!=Works.Trench && s.Role==Role.Mole) continue;
                if (s.Work!=job && units[s.Id].PendingWork!=job && !(queued && s.Queue.Contains(job))) continue;
                if (!s.Wiped && s.Leader.Mobile) return true;
            }
            return false;
        }

        // A release invalidates the last roster size. Batch releases until the
        // end of the tick; new arrivals also wake dispatch without a roster scan.
        int companyRoster, rivalRoster;
        ref int DispatchedRoster(int side) => ref (side > 0 ? ref companyRoster : ref rivalRoster);

        // Free builders take their queued jobs, then anything nobody has taken:
        // excavators take trenches, engineers and specialists share other jobs. Other groups build only
        // when given the job. Only a new explicit order releases a hold.
        void Dispatch(Force f, bool now = false)
        {
            if (f.Works.Count == 0) return;
            var teams = Teams(f.Side);
            ref int roster = ref DispatchedRoster(f.Side);
            // Recheck delayed acknowledgements, recovery and cooldowns once a second.
            if (!now && roster == teams.Count && Ticks%20 != 7) return;
            roster = teams.Count;
            var desk = Desk(f.Side);
            bool Available(Section s) => s.Work == null && !s.Safe && !s.Isolated && s.Leader.Mobile &&
                !s.InboundOrder;
            foreach (var s in teams)
            {
                // Hold clears the queue on issue. Any remaining jobs were
                // explicitly queued later, even if the first one was cancelled.
                if (s.Queue.Count==0 || !Available(s) || desk.Units[s.Id].Pending) continue;
                var next = s.Queue[0];
                s.Queue.RemoveAt(0);
                // Only automatic offers back off after a route failure.
                Send(s,next);
            }
            foreach (var job in f.Works)
            {
                // Unclaimed work goes to the nearest idle crew, or excavator for a
                // trench; a building already in hand gets an idle excavator to level it.
                bool level = !job.Line && job.Building==null && job.Plan.Rate(Role.Mole,job.Progress) > 0;
                bool claimed = Claimed(job);
                if (claimed && (!level || job.Progress > .3f || Mole(f,job))) continue;
                Section best = null;
                float nearest = float.MaxValue;
                var focus=job.Focus;
                foreach (var s in teams)
                {
                    if (s.Role is not (Role.Engineer or Role.Specialist or Role.Mole)) continue;
                    if (!AvailableBuilder(s,desk.Units[s.Id])) continue;
                    if (claimed && s.Role!=Role.Mole || s.Deferred(job,Ticks)) continue;
                    float d=(s.Position-focus).sqrMagnitude;
                    if (!claimed) d=WorkerScore(s.Role,job.Type,d);
                    if (d < nearest) { nearest = d; best = s; }
                }
                if (best != null) Send(best,job);
                else if (!claimed && Planner(f)?.SpareBuilder(desk,Ticks,focus) is Group spare)
                {
                    var helper=teams[spare.Id];
                    if (Available(helper) && helper.Queue.Count==0 && !helper.Deferred(job,Ticks))
                        Help(job,helper,false);
                }
            }
        }

        bool Mole(Force f, Assignment job)
        {
            foreach (var s in Teams(f.Side))
                if (s.Role==Role.Mole && (s.Work==job || Desk(f.Side).Units[s.Id].PendingWork==job)) return true;
            return false;
        }

        // A crew given another order leaves its job; the job stays planned for
        // anyone else to pick up.
        void Leave(Section s, bool completed = false)
        {
            if (s.Work == null) return;
            DispatchedRoster(s.Side) = -1;
            s.Work = null;
            foreach (var p in s.People)
            {
                if (p.Duty != Duty.Working) continue;
                p.Duty = p.Inside ? Duty.Holding : Duty.Waiting;
                if (!completed) continue;
                p.Velocity = Vector2.zero;
                p.Experience += 9;
            }
        }

        // A replacement order gives members their next route by local radio.
        // A failed trip or finished job ends the approach for the whole crew now.
        void EndApproach(Section s, bool completed=false, bool stuck=false)
        {
            if (stuck && s.Work!=null)
                (s.RetryAt??=new())[s.Work]=Ticks+60*Production.TicksPerSecond;
            Leave(s,completed);
            bool posted=false;
            foreach (var member in s.People)
            {
                member.EndApproach(Map);
                if (member.Inside && member.Building==s.Garrison) posted=true;
            }
            if (completed && posted) return;
            s.Garrison=null;
            s.Accepted.Building=null;
            s.Destination=s.Position;
        }

        bool Release(Assignment job, string response, bool completed)
        {
            if (!Of(job.Side).Works.Remove(job)) return false;
            if (!completed && job.Laid>0) LayWall(job,job.Laid,true);
            if (job.AccessFor!=null) job.AccessFor.Access=null;
            if (job.Access!=null) job.Access.AccessFor=null;
            job.AccessFor=job.Access=null;
            DispatchedRoster(job.Side) = -1;
            foreach (var section in Teams(job.Side))
            {
                var record=Desk(job.Side).Units[section.Id];
                if (record.PendingWork==job) record.PendingWork=null;
                section.RetryAt?.Remove(job);
                while (section.Queue.Remove(job)) { }
                if (section.Work != job) continue;
                EndApproach(section,completed);
                section.Respond(response);
                (section.Side > 0 ? outbound : inland).Report(section,Supported(section));
            }
            return true;
        }

        void CancelJob(Assignment job, bool notice = true)
        {
            var access=job.Access;
            int refund = job.CancellationRefund;
            if (!Release(job,"Job cancelled",false)) return;
            if (access!=null) Release(access,"Job cancelled",false);
            var f = Of(job.Side);
            f.Supplies += refund;
            f.Personnel += job.Staff;
            if (notice) Desk(job.Side).Notice?.Invoke($"{job.Plan.Name} cancelled / {refund} supplies, {job.Staff} personnel returned");
        }

        public void Cancel(Assignment job)
        {
            if (Of(job.Side).Works.Contains(job)) CancelJob(job);
        }

        void AdvanceWork(Section s)
        {
            var w = s.Work;
            var f = Of(s.Side);
            if (!f.Works.Contains(w)) { EndApproach(s); return; }
            var leader = s.Leader;
            if (leader.Duty == Duty.SeekingShelter || leader.Duty == Duty.Resting) return;
            // Engineers learn who is inside only when they get there.
            if (w.Building!=null && w.Building.Side!=0 && w.Building.Side!=s.Side) return;
            if (w.ResumeAt>Ticks) return;
            bool digger = s.Role == Role.Mole && w.Type == Works.Trench;
            float reach = digger ? ExcavatorReach : w.Line ? w.Plan.Width*.5f+2.2f : w.Building!=null ? w.Reach+1.35f : 2.8f;
            // Only a crew on foot can spread out along the whole line.
            // The machine has to stay within reach of the advancing cut.
            bool InReach(Person p) => digger ? (p.Position-w.Along(w.Metres)).sqrMagnitude<=reach*reach :
                w.Away(p.Position)<=reach;
            if (!InReach(leader))
            {
                bool arriving=false;
                foreach (var member in s.People)
                    if (member.Mobile && (!member.HasTeamOrder || member.TravelPending || InReach(member)))
                    { arriving=true; break; }
                if (!arriving)
                {
                    EndApproach(s,stuck:true);
                    s.Respond("Cannot reach work site",OrderReply.Unreachable);
                    s.NextReport=Ticks;
                    return;
                }
            }
            if (w.CountedAt != Ticks)
            {
                w.CountedAt = Ticks;
                w.Workers = 0;
            }
            bool starting=w.Done==0;
            if (digger)
            {
                // The excavator works its way along the zigzag from beside it.
                leader.Duty = Duty.Working;
                w.Done += w.Plan.Rate(Role.Mole)*Step*f.WorkRate(w.Type,Role.Mole);
                var p = w.Along(w.Metres);
                var ahead = w.Along(w.Metres+.6f)-p;
                if (ahead.sqrMagnitude > .0001f) leader.Facing = ahead.normalized;
                var shift = Vector2.MoveTowards(leader.Position,Beside(w,w.Metres),s.Stats.Speed*Step*1.5f);
                if (Map.Routes.OpenSegment(leader.Position,shift,Travel.Wheel)) leader.Position = shift;
                leader.Velocity = leader.Facing;
                ++w.Workers;
            }
            else
            {
                float rate = BuilderRate(f,w.Plan,s.Role,w.Start,w.Progress,w.Conversion);
                foreach (var p in s.People)
                {
                    if (rate<=0 || !p.Mobile || p.TravelPending || !p.HasTeamOrder || WorkInterrupted(p.Duty) ||
                        p.Inside && (w.Building!=p.Building || !p.AtPost) || w.Away(p.Position)>reach) continue;
                    if (s.Stats.Human && (p.UnderFire(Ticks) || p.Pinned || p.DiveUntil>Ticks || p.Helper!=null))
                    {
                        if (p.Duty==Duty.Working) p.Duty=p.Inside?Duty.Holding:Duty.Waiting;
                        continue;
                    }
                    ++w.Workers;
                    p.Duty = Duty.Working;
                    var look = w.Line ? NearestOnPath(w,p.Position) : w.Start;
                    if (!p.Inside && (look-p.Position).sqrMagnitude > .01f) p.TurnOnFoot(look-p.Position);
                    w.Done += rate*Step;
                }
                if (rate <= 0) { EndApproach(s); return; }
            }
            if (starting && w.Done>0) Map.ClearGrowth(w,Ticks);
            if (w.Type==Works.Sandbags && w.Progress<1)
            {
                float length=Mathf.Floor(w.Metres*2)*.5f;
                if (length>w.Laid) LayWall(w,length,false);
            }
            // Trenches open up metre by metre behind the work.
            if (w.Type == Works.Trench)
            {
                int whole = Mathf.FloorToInt(w.Length);
                while (w.Dug < whole && w.Dug+1 <= w.Metres)
                {
                    Map.Excavate(w.Along(w.Dug),w.Along(w.Dug+1));
                    ++w.Dug;
                }
                if (w.Progress >= 1 && w.Dug < w.Length)
                {
                    Map.Excavate(w.Along(w.Dug),w.End);
                    w.Dug = Mathf.CeilToInt(w.Length);
                }
            }
            if (w.Progress < 1) return;
            Finish(w,s);
        }

        void Finish(Assignment w, Section finisher)
        {
            if (w.Type == Works.Fortify)
            {
                w.Building.Fortification = Mathf.Min(Structure.Fortified,w.Building.Fortification+1);
                w.Building.Integrity = 1;
                w.Building.PendingDamage=0;
                w.Building.LastStage=0;
            }
            else if (w.Type != Works.Trench) Complete(w);
            string response = w.Conversion ? w.Plan.Service+" open at "+w.Building.Name : w.Type == Works.ForwardBase ? "FOB complete" :
                w.Type == Works.Fortify ? (w.Building.Fortification == Structure.Fortified ? w.Building.Name+" bunkered" : w.Building.Name+" sandbagged") :
                w.Plan.Name+" complete";
            Release(w,response,true);
            // Retire the winning job before refunding competing plans.
            if (w.Conversion) CancelInvalidWork(w.Building);
            Desk(w.Side).LogAt(Ticks,$"{finisher.Call} / {response}");
        }
    }
}
