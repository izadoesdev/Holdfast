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
            int stock=supplies-(int)f.Supplies, people=staff-f.Personnel;
            if (stock>0) return new OrderCheck(stock==1 ? "Need 1 more supply" : $"Need {stock} more supplies",MissingResource.Supplies);
            if (people>0) return new OrderCheck(people==1 ? "Need 1 more person" : $"Need {people} more people",MissingResource.Personnel);
            return default;
        }
    }

    public sealed partial class Skirmish
    {
        public bool CanOrder(Group g) => g?.Side==Viewer && Orderable(g);

        bool Registered(Group g) => g!=null && PlayerSide(g.Side) &&
            (uint)g.Id<Desk(g.Side).Units.Count && Desk(g.Side).Units[g.Id]==g;

        bool Orderable(Group g) => Winner==0 && Registered(g) && g.Ready && g.Party<0 && g.Riding==null && Team(g).Riding==null;

        bool FreeForFieldWork(Group g) => Orderable(g) && !g.Pending && !g.Busy && g.Boarding==null && g.Staffing==null;

        public string Location(Vector2 at) => Location(at,Viewer);

        internal bool Protected(Site site) => Rules.ProtectedYards && site==Of(site.Side).Sites[0];

        // Approach the near edge of the yard. Its centre may be solid.
        internal Vector2 YardApproach(Group group,Site site)
        {
            Vector2 line=(group.Position-site.Position).normalized;
            if (line==Vector2.zero) line=Vector2.right;
            var goal=site.Position+line*(site.CaptureReach-3);
            return Map.Routes.NearestReachable(group.Position,goal,group.Stats.Travel,out var at,6) &&
                (at-site.Position).sqrMagnitude<site.CaptureReach*site.CaptureReach ? at : goal;
        }

        static string KnownSiteName(Site site,int side) =>
            site!=null && site.SeenBy(side) ? site.Name : null;

        string Location(Vector2 at,int side)
        {
            foreach (var town in towns)
                if ((town.Center-at).sqrMagnitude<9*9) return town.Name;
            foreach (var f in sides)
                foreach (var site in f.Sites)
                    if ((site.Position-at).sqrMagnitude < 9*9 && KnownSiteName(site,side) is string name) return name;
            foreach (var b in Map.Structures)
                if (!b.Cleared && ((b.Door-at).sqrMagnitude<2.5f || b.Contains(at))) return b.Name;
            foreach (var town in towns)
            {
                int block=town.BlockAt(at);
                if (block>=0) return town.Name+" / "+town.BlockName(block);
            }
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
                g.Staffing==null && g.Supply==null)
                return true;
            Transmit(team,Intent.Move,at,run ? "Run" : "Move",run:run,arrival:arrival,
                staffing:staffing,purpose:run ? MovePurpose.Other : MovePurpose.Direct);
            if (staffing==null) g.PendingMove=(run,arrival);
            return true;
        }

        // Choose from the last reports available to this squad. An unseen shooter
        // must not give away a bearing just because the player orders a retreat.
        internal string Withdraw(Group g)
        {
            if (!Orderable(g) || !g.Stats.Human) return "Select infantry on foot";
            var team=Team(g);
            if (g.Pending && g.Purpose==MovePurpose.Withdraw) return null;
            var origin=g.Garrison>=0 ? Structures[g.Garrison].Door : g.Position;
            var home=team.Company.Sites[0].Position;
            Vector2 away=home-origin;
            float homeDistance2=away.sqrMagnitude;
            float nearest=float.PositiveInfinity;
            foreach (var report in g.Reports)
            {
                Watch(report.Direct);
                Watch(report.Shared);
            }
            void Watch(Sighting? contact)
            {
                if (contact is not Sighting seen || Ticks-seen.At>10*Production.TicksPerSecond) return;
                var delta=origin-seen.Position;
                float distance=delta.sqrMagnitude;
                if (distance<.01f || distance>=nearest) return;
                nearest=distance;
                away=delta;
            }
            if (away.sqrMagnitude<.01f) return "Already at base";
            away.Normalize();
            var cross=Vector2.Perpendicular(away);
            var goal=origin;
            float best=float.NegativeInfinity;
            bool checkedHome=false;
            // Prefer a clear run, then a screened landing or another reachable
            // street. Keep private hazards out of the shared navigation grid.
            for (int i=-2;i<=2;i++)
            {
                var bearing=(away+cross*(i*.65f)).normalized;
                for (int length=32;length>=12;length-=10)
                {
                    Vector2 point;
                    if (nearest==float.PositiveInfinity && homeDistance2<length*length)
                    {
                        if (checkedHome) continue;
                        checkedHome=true;
                        point=home;
                    }
                    else point=MoveGoal(origin+bearing*length);
                    if (!Map.Routes.NearestReachable(origin,point,Travel.Foot,out var to,4) ||
                        !Map.PassableGoal(to,Travel.Foot)) continue;
                    float score=Vector2.Dot(to-origin,away);
                    if (score<4) continue;
                    bool marked=false;
                    foreach (var field in team.Company.MarkedFields)
                        if (field.Threatens(true,g.Side) && Vector2.Dot(field.Point-origin,to-origin)>0 &&
                            Battlefield.DistanceToLine(field.Point,origin,to)<=MineRadius+1) { marked=true; break; }
                    if (marked) continue;
                    if (Map.Routes.OpenSegment(origin,to,Travel.Foot)) score+=24;
                    if (Person.Screens(Map,to,origin,g.Side) || Map.CutWeight(to)>Battlefield.TrenchBank) score+=14;
                    if (score>best) { best=score; goal=to; }
                }
            }
            if (goal==origin) return "No clear retreat route";
            Transmit(team,Intent.Move,goal,"Break contact",run:true,purpose:MovePurpose.Withdraw);
            return null;
        }

        internal bool CanControlFire(Group g) => Orderable(g) && (g.Stats.Human || g.Stats.DirectArmor || Profile.Battery(g.Role));
        internal bool CanDirectFire(Group g) => CanControlFire(g) && !Profile.Battery(g.Role);

        // Fire controls and stance take effect locally, route orders on receipt.
        static void CancelWatch(Section team,bool received=false)
        {
            // Delivery of an older route must not cancel a newer local fire order.
            if (!received) team.SuppressArea=null;
            foreach (var member in team.People) member.CancelWatch();
        }

        internal bool ShouldHoldFire(List<Group> selection)
        {
            if (selection==null) return false;
            foreach (var g in selection)
                if (CanControlFire(g) && !Team(g).HoldFire) return true;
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
                if (target.HasValue ? !CanDirectFire(g) : !CanControlFire(g)) continue;
                var team=Team(g);
                if (target is Sighting contact)
                {
                    bool compatible=false;
                    foreach (var p in team.People)
                        if (p.Mobile && (p.DirectWeapon(contact.Stats) || p.Grenades>0 && !p.Launcher))
                        { compatible=true; break; }
                    if (!compatible) continue;
                }
                CancelWatch(team);
                team.DirectFire(Ticks,target,hold);
                ++accepted;
            }
            return accepted>0 ? null : target.HasValue ? "No suitable weapon selected" : "Select an armed unit";
        }

        internal bool CanSuppress(Group g) => Orderable(g) && Team(g).CanSuppress;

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
                    CancelWatch(team);
                    if (team.HoldFire || team.ForcedTarget.HasValue) team.DirectFire(Ticks);
                    team.SuppressionOrdered=!active;
                }
            return !active;
        }

        internal Stance? Posture(Group g) => Team(g).OrderedStance;

        internal bool SetPosture(Group g,Stance? posture)
        {
            if (!Orderable(g) || !g.Stats.Human) return false;
            var team=Team(g);
            CancelWatch(team);
            team.OrderedStance=posture;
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

        int IssueOrder(Section s,Intent intent,Vector2 at,string text,Tasking task,
            Structure building=null,Vector2[] posts=null,StaffRequest staffing=null,
            MovePurpose purpose=MovePurpose.Other,bool sap=false)
        {
            var desk=Desk(s.Side);
            var record=desk.Units[s.Id];
            s.SuppressArea=null;
            record.Boarding=null;
            if (record.PendingWork?.Sappers==s) record.PendingWork.Sappers=null;
            record.PendingWork=null;
            // A change of assignment releases the standing purchase immediately.
            // A task performed at the current post keeps that assignment.
            bool mission=intent==Intent.Mission;
            bool keepsPost=(mission || sap) && s.Garrison!=null && s.Accepted.Building==s.Garrison.Id;
            if (!keepsPost && record.Staffing!=staffing) record.Staffing?.Cancel();
            if (intent is not (Intent.Supply or Intent.SupplyWait)) SetSupply(s,null);
            s.ExitPost=null;
            s.ExitRally=null;
            // An earlier request could already be in effect while its reply travels back.
            if (record.Pending && record.TrenchPosts!=null && record.OrderedAt<Ticks)
                (record.SupersededPosts??=new()).Enqueue((record.Issued,Ticks,record.TrenchPosts));
            if (s.ForcedTarget.HasValue && intent is (Intent.Work or Intent.Supply or Intent.SupplyWait))
                s.DirectFire(Ticks);
            s.ResumeOnMission=mission && (s.HoldFire || s.ForcedTarget.HasValue);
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
                s.Respond(cancelled ? "Job cancelled" : building?.Collapsed==true ? building.Name+" collapsed" : "Unable to proceed",OrderReply.Refused);
                network.Report(s,Supported(s));
                return false;
            }
            StopWork(s);
            CancelWatch(s,received:true);
            s.LastOrder=serial;
            s.Accepted=record.Details;
            if (Profile.Battery(s.Role) && record.Order!=Intent.Mission && s.LaidAt>=0)
                s.PackBattery(Ticks);
            s.Mission=null;
            return true;
        }

        void Transmit(Section s, Intent intent, Vector2 at, string text, Structure building = null,
            bool run=false, Vector2 arrival=default,Vector2[] posts=null,StaffRequest staffing=null,
            MovePurpose purpose=MovePurpose.Other,bool finishCare=false,Assignment work=null)
        {
            var network=RadioFor(s.Side);
            var record=Desk(s.Side).Units[s.Id];
            var task=posts!=null ? Tasking.Trench : intent switch
            {
                Intent.Garrison => Tasking.Building, Intent.Work => Tasking.Work,
                Intent.Hold or Intent.SupplyWait => Tasking.Hold, _ => run ? Tasking.Run : Tasking.Move
            };
            int serial=IssueOrder(s,intent,at,text,task,building,posts,staffing,purpose,sap:work?.Sappers==s);
            record.PendingWork=work;
            var payload=new LanHash(RadioEvent.Order);
            payload.Add(work?.Ticket ?? -1);
            payload.Add(serial); payload.Order(record.Details);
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
                if (!ReceiveOrder(s,record,serial,network,building:building))
                {
                    if (work?.Sappers==s) work.Sappers=null;
                    return;
                }
                if (purpose==MovePurpose.Withdraw)
                {
                    s.Stealth=false;
                    if (s.ForcedTarget.HasValue) s.DirectFire(Ticks);
                }
                s.Respond("Copy: "+text.ToLowerInvariant(),OrderReply.Acknowledged);
                s.Work=work;
                var post=building;
                if (work?.Sappers==s)
                {
                    if (!SapHand(s,work.Start,out work.LeadHand,out work.SecondHand))
                    {
                        s.Respond("Cannot reach trench",OrderReply.Unreachable);
                        CancelJob(work);
                    }
                    else
                    {
                        s.Destination=work.Start;
                        foreach (var member in s.People) member.BeginSap(Map,Ticks,serial);
                    }
                }
                else if (finishCare)
                {
                    // End the dispatch for everyone, retaining the current patient
                    // and replacing the destination they would resume after care.
                    EndApproach(s);
                }
                else if (post!=null && s.Stats.Human)
                {
                    s.Garrison=post;
                    s.Destination=post.Door;
                    s.Heading=Vector2.zero;
                    if (!s.Leader.Hold(Map,post,serial))
                    {
                        s.Respond("Cannot reach "+post.Name,OrderReply.Unreachable);
                        EndApproach(s);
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
                    if (move && posts==null && purpose!=MovePurpose.Board && !s.Bridging) at = Alongside(s,at);
                    s.Destination = halt ? guide.BrakePoint(Map.Routes) : at;
                    s.Garrison=null;
                    if (halt)
                    {
                        // Halt wherever the order arrives. Only a real, usable
                        // post keeps the section assigned to a building.
                        foreach (var member in s.People)
                            if (member.Mobile && member.Inside && member.Building.SafePost(member.Post))
                            { s.Garrison=member.Building; break; }
                    }
                    else Evacuate(s);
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
                        Vector2 point = work!=null && s.Stats.Human ? HelperSpot(work,person,i) :
                            s.MarchOrder==serial ? person.MarchGoal :
                            person==guide ? s.Destination : halt ? person.Position : at+s.Slot(i,heading,serial);
                        // Keep reserve walkers out of the post count. Late recruits still halt in place.
                        bool unassigned=posts!=null && point==default;
                        bool reserve=unassigned && (reported & (1<<i))!=0;
                        Vector2? target=(halt && s.Stats.Human || unassigned) ? null : point;
                        bool Accept() => person.Accept(Map,reserve ? TrenchCover(person,at) : target ?? person.Position,serial);
                        if (person == guide)
                        {
                            if (!Accept())
                            {
                                s.Respond("Cannot reach destination",OrderReply.Unreachable);
                                EndApproach(s);
                                break;
                            }
                            if (person.Short && !unassigned)
                            {
                                float gap = (person.Destination-(posts==null ? at : point)).magnitude;
                                s.Respond($"Stopping {gap:F0} m short: no way through",OrderReply.Short);
                            }
                        }
                        else network.Local(person,i,serial,()=>Accept(),point:reserve ? at : target);
                    }
                }
                network.Report(s,Supported(s));
            });
        }

        static void AssignPosts(Section s,Person guide,Vector2[] posts,int reported)
        {
            int next=0,held=0;
            bool Expected(Person p) => (reported & (1<<p.Slot))!=0;
            void Assign(Person p)
            {
                if (p.MarchGoal!=default) return;
                while (next<posts.Length && (held & (1<<next))!=0) ++next;
                if (next<posts.Length) p.MarchGoal=posts[next++];
            }
            foreach (var p in s.People) p.MarchOffset=p.MarchGoal=default;
            if (posts.Length>0 && posts.Length<s.People.Length)
            {
                // Resolve the actual occupants again when the radio order reaches the squad.
                System.Span<int> keep=stackalloc int[posts.Length];
                keep.Clear();
                foreach (var p in s.People)
                {
                    if (!p.Mobile || !Expected(p) || !p.InTrench) continue;
                    int i=KeepPost(posts,keep,p.Position,p.Slot+1);
                    if (i<0) continue;
                    held|=1<<i;
                    p.MarchGoal=posts[i];
                }
            }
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
            int passed=0;
            while (passed+1<record.Course.Count && (record.Position-record.Course[passed]).sqrMagnitude<12 &&
                (covered ? TrenchWalk.Open(Map,record.Position,record.Course[passed+1]) :
                    Map.Routes.OpenSegment(record.Position,record.Course[passed+1],record.Stats.Travel)))
                ++passed;
            if (passed>0) record.Course.RemoveRange(0,passed);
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
            if (!FindBay(f,role,out Vector2 entry)) return "No room to deploy. Clear the base exit or choose another base.";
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

        public int DirectBuildSeconds(Works type,float length=0)
        {
            var plan=Blueprint.Of(type);
            return Mathf.CeilToInt(plan.RequiredWork(length)/plan.DirectRate);
        }

        const float HandRate=1.25f;
        public int BuildSeconds(Works type,float length,Group crew,Vector2 at,bool refit=false)
        {
            var plan=Blueprint.Of(type);
            if (type==Works.Trench && CanSap(crew))
            {
                float work=plan.RequiredWork(length);
                if (SapHand(Team(crew),at,out _,out var second) && second!=null)
                    work-=Mathf.Max(0,work-2*plan.Work)*.5f;
                return Mathf.CeilToInt(work/HandRate);
            }
            var f=crew==null ? Own : Of(crew.Side);
            return Mathf.CeilToInt((refit ? plan.ConversionWork : plan.RequiredWork(length))/WorkRate(f,plan,at));
        }

        public string BuildError(Works type, Group selected = null) =>
            CheckBuild(Own,type,type==Works.Trench && CanSap(selected)).Error;

        internal string BuildError(Force f, Works type) => CheckBuild(f,type).Error;

        internal OrderCheck CheckBuild(Force f,Works type,bool sap=false)
        {
            var plan=Blueprint.Of(type);
            if (Winner!=0) return new OrderCheck("Battle over");
            if (!plan.Placeable) return new OrderCheck("Choose a building to fortify");
            if (!sap && !HasExcavator(f)) return new OrderCheck(NoExcavator);
            // A line card quotes a single metre. CheckLine prices the resolved path.
            return OrderCheck.Cost(f,plan.Cost,plan.Staff);
        }

        // A building at a point, or a straight line from a to b.
        public string CheckWork(Works type, Vector2 a, Vector2 b, Group selected = null, float yaw = 0)
        {
            if (Blueprint.Of(type).Line) return CheckPath(type,Endpoints(a,b));
            return BuildError(Own,type) ?? Placement(Own,type,a,yaw);
        }

        // Validate the resolved path, including any joins.
        public string CheckPath(Works type, List<Vector2> path)
        {
            string error = BuildError(Own,type);
            if (error != null) return error;
            return PlanLine(Own,type,path,out _,out _,out _,type==Works.Trench ? staffAccess : null);
        }

        static bool InRect(Vector2 p, Vector2 at, float yaw, float width, float depth, float gap)
        {
            float hw=width*.5f+gap, hd=depth*.5f+gap;
            float reach=hw+hd;
            if (DistanceSquared(p,at)>reach*reach) return false;
            var local = Footprint.ToLocal(p,at,yaw);
            return Mathf.Abs(local.x)<=hw && Mathf.Abs(local.y)<=hd;
        }

        // Base areas: service buildings go up near a forward base
        // or the HQ, or close to an outpost or depot that keeps them supplied.
        public static float BaseReach(Site site) => site.Type switch
        {
            Works.ForwardBase => site.MainYard ? 60 : 50, Works.Outpost or Works.Depot => 28, _ => 0
        };
        public const float PresenceReach = 30, BuildingStandoff = 25, DefenceStandoff = 8;

        internal bool InBaseArea(Force f, Vector2 p)
        {
            foreach (var site in f.Sites)
            {
                float r = BaseReach(site);
                if (r>0 && DistanceSquared(site.Position,p)<r*r && ServiceOpen(site)) return true;
            }
            return false;
        }

        static Person WorkLeader(Section team) =>
            team.Stats!=Profile.Runner && !team.Isolated && !team.Wiped && team.Leader is { Mobile:true } leader ? leader : null;

        static bool CanSupportWork(Section team) => WorkLeader(team)!=null;

        // Where our people are: a base area, or within reach of any unit on the ground.
        internal bool Present(Force f, Vector2 p)
        {
            if (InBaseArea(f,p)) return true;
            foreach (var team in Teams(f.Side))
                if (WorkLeader(team) is Person leader && DistanceSquared(leader.Position,p)<PresenceReach*PresenceReach) return true;
            return false;
        }

        // Only recent reports can hold up construction or turn a new gun.
        internal bool NearestThreat(Force f, Vector2 p, float within, out Vector2 threat,bool nearest=true)
        {
            threat = p;
            float best = within*within;
            bool found = false;
            foreach (var pair in Desk(f.Side).Contacts)
            {
                var c = pair.Value;
                if (Ticks-c.At>=10*Production.TicksPerSecond) continue;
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
            {
                float radius=BaseReach(site);
                if (radius>0 && ServiceOpen(site)) Consider(site.Position,radius,site.Name);
            }
            if (!plan.NeedsBase)
                foreach (var team in Teams(Viewer))
                    if (WorkLeader(team) is Person leader) Consider(leader.Position,PresenceReach,OwnGroups[team.Id].Call);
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
            if (Map.Routes.Crossing(p)!=null) return "Leave the bridge crossing clear";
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
            if (!plan.Line && Map.OnRoad(p)) return "On a road";
            if (!Map.Routes.Buildable(p)) return Blocker(f,p);
            if (type != Works.Trench && Map.CutWeight(p) > .45f) return "A trench is in the way";
            if (DeliveryLane(p,.2f)) return "Leave the delivery road open";
            const float span = 1.5f;
            float h = Map.Natural(p);
            float rise = Mathf.Max(Mathf.Abs(Map.Natural(p+new Vector2(span,0))-h),Mathf.Abs(Map.Natural(p+new Vector2(0,span))-h));
            return rise > Grade(plan)*span ? "Too steep" : null;
        }

        readonly string[] plannedBlocks=new string[Blueprint.Catalog.Length];
        string PlannedBlock(Blueprint plan) =>
            plannedBlocks[(int)plan.Type]??="Blocked by planned "+plan.Name.ToLowerInvariant();

        // Whether a building fits: open, fairly level ground inside the
        // build area, off the roads and clear of other buildings, planned work,
        // trenches and the delivery lanes. People standing on the spot are no
        // obstacle; they step aside when the work is placed.
        internal string Placement(Force f, Works type, Vector2 at, float yaw,bool clearGrowth=true,bool finishing=false,Structure nest=null)
        {
            var plan = Blueprint.Of(type);
            float radius=plan.Radius;
            if (!Map.Size.Inside(at,radius+1)) return "Too close to the edge";
            string error = finishing ? null : AreaError(f,plan,at);
            if (error != null) return error;
            bool Overlaps(Vector2 center,float angle,Blueprint other)
            {
                const float gap=1.2f;
                // Both rectangles grow on both axes. Bound their corners before rotating either.
                float reach=radius+(other.Width+other.Depth)*.5f+2*gap;
                return DistanceSquared(at,center)<=reach*reach &&
                    Footprint.Overlap(at,yaw,plan.Width,plan.Depth,center,angle,other.Width,other.Depth,gap);
            }
            // Only interactive placement needs a blocker name. Search and completion just test eligibility.
            bool explain=clearGrowth && !finishing;
            foreach (var side in sides)
                foreach (var site in side.Sites)
                    if (!site.Lost && Overlaps(site.Position,site.Yaw,site.Plan))
                        return explain ? "Blocked by "+(KnownSiteName(site,f.Side) ?? "another building") : "Obstructed";
            bool gun=type is Works.MGNest or Works.Bunker;
            if (gun && Map.CutWeight(at)>.45f) return "A trench is in the way";
            bool linked=nest is { LinkedEntrance:true };
            var lip=linked ? new TrenchHub(Blueprint.Of(Works.MGNest),at,yaw,f.Side).GunCutEnd : default;
            float hw = plan.Width*.5f+.4f, hd = plan.Depth*.5f+.4f;
            var right=Footprint.ToWorld(Vector2.right,Vector2.zero,yaw);
            var forward=Vector2.Perpendicular(right);
            float low = float.MaxValue, high = float.MinValue;
            for (float z = -hd; z <= hd+.01f; z += .9f)
            for (float x = -hw; x <= hw+.01f; x += .9f)
            {
                var p = at+(right*x+forward*z);
                bool inner = Mathf.Abs(x) <= hw-.4f && Mathf.Abs(z) <= hd-.4f;
                if (inner && Map.OnRoad(p)) return "On a road";
                if (clearGrowth ? !Map.Routes.Buildable(p) : !Map.Routes.Free(p,Travel.Foot))
                {
                    // Only the cells already reserved by this gun may be reused.
                    if (nest==null || !nest.OwnsCell(p)) return explain ? Blocker(f,p) : "Obstructed";
                }
                // Only the exterior padding at the rear doorway may overlap an existing apron.
                bool entrance=gun && z<-plan.Depth*.5f && Mathf.Abs(x)<=TrenchBanks.StepWidth;
                // The dug passage has sloping banks wider than the doorway. Reuse
                // its full brush, but reject any deeper cut from another trench.
                if (!entrance)
                {
                    float cut=Map.CutWeight(p);
                    if (cut>.45f && (!linked || cut>Battlefield.CutDepth(p,nest.Door,lip)+.001f)) return "A trench is in the way";
                }
                if (DeliveryLane(p,.2f)) return "Leave the delivery road open";
                float h = Map.Natural(p);
                if (h < low) low = h;
                if (h > high) high = h;
            }
            if (high-low > Steepness(plan)) return "Too steep";
            if (finishing) return null;
            foreach (var job in f.Works)
            {
                if (!job.Line)
                {
                    if (Overlaps(job.Start,job.Yaw,job.Plan)) return PlannedBlock(job.Plan);
                    continue;
                }
                float pad=job.Plan.Width*.5f;
                float reach=job.Length+radius+pad*2;
                if ((job.Start-at).sqrMagnitude>reach*reach) continue;
                // Test each full segment in footprint space, including its final
                // fraction of a metre. Don't walk the whole path for each sample.
                Vector2 Local(Vector2 p) => new(Vector2.Dot(p-at,right),Vector2.Dot(p-at,forward));
                var a=Local(job.Start);
                float dx=plan.Width*.5f+pad, dz=plan.Depth*.5f+pad;
                for (int i=1;i<job.Path.Count;i++)
                {
                    var b=Local(job.Path[i]);
                    var mid=(a+b)*.5f;
                    var half=(b-a)*.5f;
                    if (Mathf.Abs(mid.x)<=dx+Mathf.Abs(half.x) && Mathf.Abs(mid.y)<=dz+Mathf.Abs(half.y) &&
                        Mathf.Abs(mid.x*half.y-mid.y*half.x)<=dx*Mathf.Abs(half.y)+dz*Mathf.Abs(half.x))
                        return PlannedBlock(job.Plan);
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
                var toward=NearestThreat(f,at,150,out var seen) ? seen-at : Map.Outward(f.Side,at);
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

        // Bound generated bends and validation work, allowing a stroke across both map axes.
        int LineLimit => Map.Width+Map.Height;
        const string LineTooLong="Split this line into shorter orders";
        static float MinimumLine(Works type,bool linked=false) => type==Works.Trench && !linked ? 3 : .5f;

        // A hit on leg i is the first rejected sample from route[i-1] to route[i]. Length errors have no hit.
        public string InspectLine(Works type,List<Vector2> route,List<bool> validSegments,
            List<(int leg,Vector2 point)> obstructions=null)
        {
            validSegments.Clear();
            obstructions?.Clear();
            if (route==null || route.Count<2) return "Drag a line";
            if (!Blueprint.Of(type).Line)
            {
                for (int i=1;i<route.Count;i++) validSegments.Add(false);
                return "Choose a line";
            }
            bool link=type==Works.Trench && Join(Own,route,false).Attached && Join(Own,route,true).Attached;
            string error=PathError(Own,type,route,link,valid:validSegments,obstructions:obstructions);
            if (error!=null || !link || !Covered(Own,route)) return error;
            for (int i=0;i<validSegments.Count;i++) validSegments[i]=false;
            return "Already connected";
        }

        string PathError(Force f,Works type,List<Vector2> path,bool link=false,TrenchHub? draft=null,List<bool> valid=null,
            List<(int leg,Vector2 point)> obstructions=null)
        {
            float length=Assignment.PathLength(path);
            float minimum=MinimumLine(type,link);
            bool tooShort=length<minimum;
            string first=!float.IsFinite(length) ? "Invalid line" :
                tooShort ? (minimum<1 ? "Drag at least 0.5 m" : "Drag at least 3 m") :
                length>LineLimit ? LineTooLong : null;
            if (first!=null && valid==null) return first;
            float walked=0;
            for (int i=1;i<path.Count;i++)
            {
                var a=path[i-1];
                var b=path[i];
                float leg=Vector2.Distance(a,b);
                walked+=leg;
                string error;
                if (!float.IsFinite(leg) || walked>LineLimit || tooShort) error=first;
                else
                {
                    error=SegmentError(f,type,a,b,leg,draft,out var point);
                    if (error!=null) obstructions?.Add((i,point));
                }
                if (valid==null && error!=null) return error;
                valid?.Add(error==null);
                first??=error;
            }
            return first;
        }

        // Keep site and queue order for overlapping blockers. A rotated corner can
        // reach the plan radius plus padding on both axes.
        readonly List<(Vector2 at,float yaw,Blueprint plan,float gap,Site site)> lineBlocks=new(8);
        void CollectLineBlocks(Force f,Vector2 a,Vector2 b,Blueprint plan,Site entrance)
        {
            lineBlocks.Clear();
            var low=Vector2.Min(a,b);
            var high=Vector2.Max(a,b);
            void Consider(Vector2 at,float yaw,Blueprint other,Site site=null)
            {
                float gap=plan.Type==Works.Trench ? plan.Width*.5f : site!=null ? .6f : .4f;
                float reach=other.Radius+2*gap;
                if (at.x<low.x-reach || at.x>high.x+reach || at.y<low.y-reach || at.y>high.y+reach) return;
                lineBlocks.Add((at,yaw,other,gap,site));
            }
            foreach (var side in sides)
                foreach (var site in side.Sites)
                    if (site!=entrance && !site.Lost) Consider(site.Position,site.Yaw,site.Plan,site);
            foreach (var job in f.Works)
                if (!job.Line && (job.Building==null || job.Hardening)) Consider(job.Start,job.Yaw,job.Plan);
        }

        string SegmentError(Force f,Works type,Vector2 a,Vector2 b,float leg,TrenchHub? draft,out Vector2 p)
        {
            var plan=Blueprint.Of(type);
            bool cut=type==Works.Trench;
            var entrance=cut && Map.CutWeight(a)>=Battlefield.TrenchFloor ? RingSpur(f,a,b) : null;
            int steps=Mathf.Max(1,Mathf.CeilToInt(leg/.8f));
            for (int k=0;k<=steps;k++)
            {
                p=Vector2.Lerp(a,b,(float)k/steps);
                if (!Map.Size.Inside(p,1)) return "Too close to the edge";
                if (AreaError(f,plan,p) is string area) return area;
                if (!Map.Routes.Buildable(p)) return Blocker(f,p);
                if (!cut && Map.CutWeight(p)>.45f) return "A trench is in the way";
                if (draft.HasValue && draft.Value.Contains(p,plan.Width*.5f)) return "Blocked by new building";
                if (DeliveryLane(p,0)) return "Leave the delivery road open";
                if (k==0) CollectLineBlocks(f,a,b,plan,entrance);
                foreach (var block in lineBlocks)
                    if (InRect(p,block.at,block.yaw,block.plan.Width,block.plan.Depth,block.gap))
                        return block.site==null ? PlannedBlock(block.plan) :
                            "Blocked by "+(KnownSiteName(block.site,f.Side) ?? "another building");
            }
            p=default;
            return null;
        }

        // Player placement at a point, or along a straight line (hotkeys and checks).
        readonly Group[] singleBuilder=new Group[1];
        public string Commission(Works type, Vector2 a, Vector2 b, Group selected = null, float yaw = 0)
        {
            var path=Blueprint.Of(type).Line ? Endpoints(a,b) : null;
            singleBuilder[0]=selected;
            return Commission(type,a,path,yaw,selected==null ? null : singleBuilder);
        }

        // Selections and shift never replace a unit's field orders.
        public string Commission(Works type,Vector2 at,List<Vector2> path,float yaw,IList<Group> builders=null,bool queue=false,
            int side=1,TrenchShape shape=TrenchShape.Drawn,bool sap=false) =>
            Commission(Of(side),type,at,path,yaw,builders,queue,shape,sap).Error;

        internal OrderCheck Commission(Force f,Works type,Vector2 at,List<Vector2> path,float yaw,IList<Group> crews=null,
            bool queue=false,TrenchShape shape=TrenchShape.Drawn,bool sap=false)
        {
            var plan=Blueprint.Of(type);
            if (sap && (type!=Works.Trench || crews is not { Count:1 } || crews[0]?.Side!=f.Side || !CanSap(crews[0])))
                return new OrderCheck("Select one squad in a trench or outpost");
            var detail=sap ? crews[0] : null;
            var result=CheckBuild(f,type,sap);
            if (!result.Success) return result;
            List<Vector2> route=null;
            if (plan.Line)
            {
                // Walls borrow the input. Resolved cuts can reuse the access preview until copied below.
                result=CheckLine(f,type,path,out route,out _,out _,type==Works.Trench ? staffAccess : null,shape:shape,sappers:detail);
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
            if (sap) job.Sappers=Team(detail);
            Book(f,job,crews,queue);
            return default;
        }

        void Book(Force f,Assignment job,IList<Group> selection=null,bool queue=false)
        {
            bool refit=job.Conversion || job.Hardening;
            job.Paid = refit ? job.Plan.ConversionCost : Price(job.Type,job.Length);
            job.Staff = refit ? job.Plan.ConversionStaff : job.Plan.Staff;
            f.Supplies -= job.Paid;
            f.Personnel -= job.Staff;
            f.AddWork(job);
            if (job.Building==null && job.Type!=Works.Trench) Clear(f,job);
            if (job.Sappers!=null)
            {
                Transmit(job.Sappers,Intent.Work,job.Start,"Extend trench",work:job);
                return;
            }
            // A fortification can be led by engineers. Other squads join only on an explicit help order.
            if (selection is { Count:1 } && CanLeadWork(selection[0].Role,job.Type)) Help(job,selection,queue);
            DispatchExcavator(job);
        }

        public Assignment WorkAt(Vector2 p)
        {
            foreach (var job in Own.Works)
                if (job.Building!=null && !job.Hardening ? job.Building.Contains(p,.4f) : job.Away(p,job.Dug) < (job.Line ? 1.4f : .3f)) return job;
            return null;
        }

        // The same default as a freehand commission.
        public List<Vector2> Route(Works type, List<Vector2> path)
        {
            PlanLine(Own,type,path,out var route,out _,out _);
            return route;
        }

        // Carry the bay spacing across drag samples. Shift a whole span together
        // so a bend within it survives and the two returns stay parallel.
        void TrenchBays(List<Vector2> path,List<Vector2> result)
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
        void Zigzag(List<Vector2> path,List<Vector2> result,bool mirror=false)
        {
            float length=Assignment.PathLength(path);
            result.Clear();
            if (!float.IsFinite(length) || length>LineLimit)
            {
                result.AddRange(path);
                return;
            }
            result.Add(path[0]);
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
            // Sample in order so long freehand paths only traverse each leg once.
            float walked=0, next=Mathf.Lerp(3.4f,5.8f,Next());
            for (int i=1;i<path.Count && next<length-2.2f;i++)
            {
                var delta=path[i]-path[i-1];
                float leg=delta.magnitude;
                if (leg==0) continue;
                var tangent=delta/leg;
                while (next<=walked+leg && next<length-2.2f)
                {
                    var p=path[i-1]+tangent*(next-walked);
                    result.Add(p+Vector2.Perpendicular(tangent)*side*Mathf.Lerp(.75f,1.7f,Next()));
                    if (Next()>.2f) side=-side;
                    next+=Mathf.Lerp(3.4f,5.8f,Next());
                }
                walked+=leg;
            }
            result.Add(path[path.Count-1]);
        }

        // People standing on a new site step aside. While it goes up, anyone who
        // stops on it is moved off too; people passing through keep walking.
        void Clear(Force f, Assignment job)
        {
            float margin = job.Line ? job.Plan.Width*.5f+.4f : .9f;
            float reach=(job.Line ? job.Length : job.Plan.Radius)+2*margin;
            foreach (var team in Teams(f.Side))
            {
                if (team.Safe || team.Isolated) continue;
                var leader=team.Leader;
                // Everyone takes their own shortest way off, so the leader moves
                // last: before it walks, nobody follows its path across the site.
                for (int i = team.People.Length-1; i >= -1; --i)
                {
                    var p = i >= 0 ? team.People[i] : leader;
                    if (i>=0 && p==leader || DistanceSquared(p.Position,job.Start)>reach*reach || !p.CanStepAside(Ticks) ||
                        WorkDistance(job,p.Position,out var nearest)>margin) continue;
                    p.Accept(Map,Aside(job,p.Position,nearest,team.Stats.Travel),p.LastOrder);
                }
            }
        }

        // Keep sites clear while they are built.
        void ClearSites(Force f)
        {
            if (Ticks%40 != 13) return;
            foreach (var job in f.Works)
                if (!job.Stalled && job.Building==null && job.Type != Works.Trench) Clear(f,job);
        }

        Vector2 Aside(Assignment job, Vector2 p, Vector2 nearest, Travel travel)
        {
            float clearance = travel == Travel.Wheel ? 4.5f : 2;
            Vector2 target;
            if (job.Line)
            {
                var away = p-nearest;
                if (away.sqrMagnitude < .01f) away = Vector2.Perpendicular(job.End-job.Start);
                target = nearest+away.normalized*(job.Plan.Width*.5f+clearance);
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

        // Resolve the distance and the point to face or step away from in one pass.
        static float WorkDistance(Assignment job,Vector2 p,out Vector2 nearest)
        {
            nearest=job.Start;
            if (!job.Line) return job.Away(p);
            float distanceSquared=float.MaxValue;
            for (int i = 1; i < job.Path.Count; ++i)
            {
                var q = Battlefield.NearestOnLine(p,job.Path[i-1],job.Path[i]);
                float d = (q-p).sqrMagnitude;
                if (d<distanceSquared) { distanceSquared=d; nearest=q; }
            }
            return Mathf.Sqrt(distanceSquared);
        }

        // Ground planned for work, so new units don't muster on it.
        bool Underfoot(Force f, Vector2 at, float radius)
        {
            foreach (var job in f.Works) if (WorkDistance(job,at,out _) < radius+.5f) return true;
            return false;
        }

        const float ExcavatorReach=7.5f;
        const string NoExcavator="Recruit an excavator under Vehicles";

        static bool CanLeadWork(Role role,Works type) => role==Role.Mole || type==Works.Fortify && role==Role.Engineer;

        internal Group AssignedExcavator(Assignment job)
        {
            foreach (var g in Desk(job.Side).Units)
                if (CanLeadWork(g.Role,job.Type) && g.Ready && (g.PendingWork==job || Team(g).Work==job)) return g;
            return null;
        }

        internal string ExcavatorStatus(Assignment job)
        {
            if (job.Sappers!=null) return job.Excavating ? "Digging by hand" : "Moving to trench face";
            if (job.Excavating) return "Working";
            if (job.RetryAt>Ticks) return "Approach blocked";
            if (AssignedExcavator(job) is Group g) return g.Role==Role.Engineer ?
                g.WorkBlocked ? "Engineers blocked" : "Engineers en route" :
                g.WorkBlocked ? "Excavator blocked" : "Excavator en route";
            return HasExcavator(Of(job.Side)) ? "Awaiting excavator" : "Recruit excavator";
        }

        bool HasExcavator(Force f)
        {
            foreach (var g in Desk(f.Side).Units)
                if (g.Role==Role.Mole && g.Ready) return true;
            return false;
        }

        static Vector2 WorkFace(Assignment job) => job.Line ? job.Along(job.Metres) : job.Start;

        static float FaceDistance(Assignment job,Vector2 at,Vector2 face) => job.Line ?
            Vector2.Distance(at,face) : job.Away(at)-(job.Hardening ? 0 : job.Building?.Radius ?? 0);

        // A reachable tile can still put the tracks on a guard or across a parked truck.
        // Only use friendly positions when choosing a shoulder, never unseen enemies.
        bool ClearWorkLane(Section machine,Vector2 pad)
        {
            var start=Vector2.MoveTowards(pad,machine.Position,12);
            foreach (var team in Teams(machine.Side))
            {
                if (team==machine || team.Safe) continue;
                foreach (var person in team.People)
                {
                    if (!person.Mobile || person.Inside || person.Walking) continue;
                    float distance=DistanceSquared(pad,person.Position);
                    if (distance>18*18) continue;
                    if (distance<3*3) return false;
                    float room=team.Stats.Human ? 2 : Routes.WreckSize(team.Role).x+2;
                    if (Battlefield.DistanceToLine(person.Position,start,pad)<room) return false;
                }
            }
            return true;
        }

        // Park off the footprint. For a moving cut, reach a few metres ahead
        // along its shoulder, going round obstructions on the normal wheel map.
        bool WorkPad(Assignment job,Section machine,Vector2 face,out Vector2 pad)
        {
            var from=machine.Position;
            var target=face;
            var direction=from-target;
            if (job.Line)
            {
                target=job.Along(job.Metres+2.5f);
                direction=Vector2.Perpendicular(target-face);
                if (Vector2.Dot(direction,from-face)<0) direction=-direction;
            }
            if (direction.sqrMagnitude<.01f) direction=Vector2.right;
            direction.Normalize();
            var across=Vector2.Perpendicular(direction);
            Vector2? fallback=null;
            float radius=job.Line ? 0 : job.Hardening ? job.Plan.Radius : job.Building?.Radius ?? job.Plan.Radius;
            for (int i=0;i<12;i++)
            {
                float angle=(i%2==0 ? -i/2 : (i+1)/2)*Mathf.PI/6;
                var axis=direction*Mathf.Cos(angle)+across*Mathf.Sin(angle);
                var point=target+axis*(radius+4.35f);
                if (!Map.Routes.NearestReachable(from,point,Travel.Wheel,out pad,3)) continue;
                // Tracks can cross a trench, but a parked machine would block its guards.
                if (Map.Routes.InTrench(pad)) continue;
                float reach=FaceDistance(job,pad,face);
                if (reach<2.8f || reach>ExcavatorReach-.4f || job.Line && WorkDistance(job,pad,out _)<2.6f ||
                    WreckInWay(Role.Mole,pad,pad,-axis)) continue;
                if (job.Line || ClearWorkLane(machine,pad)) return true;
                fallback??=pad;
            }
            // In a crowded yard the normal traffic solver can still find a way round.
            pad=fallback??from;
            return fallback.HasValue;
        }

        Vector2 HelperSpot(Assignment job,Person member,int index)
        {
            int n=member.Team.People.Length;
            Vector2 point;
            if (job.Line)
            {
                float along=Mathf.Lerp(job.Metres,job.Length,(index+.5f)/n);
                point=job.Along(along);
                var axis=job.Along(along+.6f)-job.Along(along-.6f);
                point+=Vector2.Perpendicular(axis).normalized*(job.Plan.Width*.5f+.55f);
            }
            else
            {
                float angle=(index+.5f)*2*Mathf.PI/n;
                var axis=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                point=job.Building!=null && !job.Hardening ? job.Start+axis*(job.Building.Radius+1.25f) :
                    Footprint.ToWorld(Vector2.Scale(axis,new Vector2(job.Plan.Width,job.Plan.Depth)*.5f+
                        Vector2.one*1.5f)/Mathf.Max(Mathf.Abs(axis.x),Mathf.Abs(axis.y)),job.Start,job.Yaw);
            }
            return Map.Routes.NearestReachable(member.Position,point,Travel.Foot,out var open,3) ? open : point;
        }

        static void StopWork(Section crew)
        {
            if (crew.Work==null) return;
            if (crew.Work.Sappers==crew)
            {
                crew.Work.Sappers=null;
                crew.Work.LeadHand=crew.Work.SecondHand=null;
            }
            crew.Work=null;
            foreach (var p in crew.People)
                if (p.Duty==Duty.Working) p.Duty=p.Inside ? Duty.Holding : Duty.Waiting;
        }

        // Only an explicit order can take people off their current assignment.
        internal bool Help(Assignment job,IList<Group> selection,bool queue=false)
        {
            if (selection==null || !Of(job.Side).Works.Contains(job)) return false;
            bool sent=false;
            for (int i=0;i<selection.Count;i++)
            {
                var g=selection[i];
                if (g.Side!=job.Side || !Orderable(g) || g.Role!=Role.Mole && !g.Stats.Human) continue;
                var crew=Team(g);
                if (crew.Work==job || g.PendingWork==job) { sent=true; continue; }
                if (job.Sappers!=null && g.Role!=Role.Mole) continue;
                if (queue && (crew.Work!=null || g.PendingWork!=null)) continue;
                if (g.Role==Role.Mole) sent|=DispatchExcavator(job,crew);
                else
                {
                    Transmit(crew,Intent.Work,job.Focus,"Help with "+job.Label,work:job);
                    sent=true;
                }
            }
            return sent;
        }

        bool DispatchExcavator(Assignment job,Section selected=null)
        {
            if (selected==null && job.Sappers!=null) return false;
            bool autoFortify=selected==null && job.Type==Works.Fortify;
            var best=selected;
            float distance=float.MaxValue;
            var units=Desk(job.Side).Units;
            foreach (var team in Teams(job.Side))
            {
                if (!CanLeadWork(team.Role,job.Type)) continue;
                var g=units[team.Id];
                bool assigned=g.PendingWork==job || team.Work==job;
                if (autoFortify && assigned && g.Ready) return false;
                if (team.Role!=Role.Mole || WorkLeader(team) is not Person leader || selected==null && team.Bridging) continue;
                if (assigned) return false;
                if (selected!=null || team.Work!=null || leader.Duty==Duty.Working || team.InboundOrder || !g.AllowsDispatch || WorkingEngineer(g) ||
                    leader.TravelPending || g.PendingWork!=null) continue;
                float d=DistanceSquared(leader.Position,job.Start);
                if (d<distance) { best=team; distance=d; }
            }
            if (best==null) return false;
            if (!WorkPad(job,best,WorkFace(job),out var pad))
            {
                job.RetryAt=Ticks+5*Production.TicksPerSecond;
                return false;
            }
            job.RetryAt=0;
            Transmit(best,Intent.Work,pad,job.Type==Works.Trench ? "Dig trench" : "Build "+job.Label,work:job);
            return true;
        }

        bool Operate(Section team,Assignment job)
        {
            var p=team.Leader;
            if (!p.Mobile || team.Isolated || team.Wiped || !p.HasTeamOrder) return false;
            if (p.TravelPending)
            {
                // A squad can arrive after dispatch. Change the approach without moving it.
                if (Ticks%Production.TicksPerSecond==0 && p.Driver is { Still:>=60 } &&
                    DistanceSquared(p.Position,p.Goal)<18*18 && !ClearWorkLane(team,p.Goal) &&
                    WorkPad(job,team,WorkFace(job),out var other) && DistanceSquared(other,p.Goal)>1 &&
                    p.Accept(Map,other,team.LastOrder)) team.Destination=other;
                return false;
            }
            var face=WorkFace(job);
            var reach=FaceDistance(job,p.Position,face);
            if (reach>ExcavatorReach || reach<2.5f)
            {
                if (WorkPad(job,team,face,out var pad) && (pad-p.Position).sqrMagnitude>.1f &&
                    p.Accept(Map,pad,team.LastOrder)) team.Destination=pad;
                else
                {
                    EndApproach(team);
                    team.Respond("No clear excavator approach",OrderReply.Unreachable);
                    job.RetryAt=Ticks+5*Production.TicksPerSecond;
                    team.NextReport=Ticks;
                }
                return false;
            }
            if (job.Stalled || p.UnderFire(Ticks))
            {
                if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                return false;
            }
            if (job.Type!=Works.Trench && !p.FaceWork(Map,face-p.Position)) return false;
            p.Duty=Duty.Working;
            return true;
        }

        internal bool CanSap(Group g)
        {
            if (g==null || g.Role is not (Role.Line or Role.Guard or Role.Engineer) || !Orderable(g) || g.Pending || g.Busy)
                return false;
            foreach (var member in g.Reports)
                if (member.CanReport && Map.CutWeight(member.Position)>=Battlefield.TrenchFloor) return true;
            return false;
        }

        bool SapHand(Section team,Vector2 start,out Person lead,out Person second)
        {
            lead=second=null;
            if (team.Isolated || team.Wiped || !team.Leader.Mobile) return false;
            if (team.Garrison!=null && (team.Garrison.Service is not { Type:Works.Outpost, Lost:false } post ||
                post.Side!=team.Side || team.Garrison.Collapsed)) return false;
            foreach (var p in team.People)
            {
                if (!p.Mobile || p.Health!=Condition.Fit || p.Helper!=null || p.TravelPending ||
                    (team.Garrison!=null ? !p.AtPost || p.Building!=team.Garrison : p.Building!=null) ||
                    !trenchPaths.Plan(Map,p.Position,start,null)) continue;
                float d=DistanceSquared(p.Position,start);
                if (lead==null || d<DistanceSquared(lead.Position,start)) { second=lead; lead=p; }
                else if (second==null || d<DistanceSquared(second.Position,start)) second=p;
            }
            return lead!=null;
        }

        void StandDownSappers(Assignment job)
        {
            var team=job.Sappers;
            if (team.Work!=job)
            {
                var record=Desk(team.Side).Units[team.Id];
                if (record.PendingWork==job) record.PendingWork=null;
                job.Sappers=null;
                return;
            }
            var lead=job.LeadHand;
            var second=job.SecondHand;
            StopWork(team);
            var ring=team.Garrison;
            if (ring?.Service is not { Lost:false } post || post.Side!=team.Side || ring.Collapsed)
            {
                EndApproach(team);
                return;
            }
            team.Accepted.Kind=Intent.Garrison;
            team.Destination=ring.Door;
            foreach (var p in team.People)
                if ((p==lead || p==second) && p.Mobile && !p.Inside) p.Hold(Map,ring,team.LastOrder);
        }

        void Sap(Section team,Assignment job)
        {
            static bool Available(Person p) => p is { Mobile:true, Health:Condition.Fit or Condition.Exhausted };
            bool lead=Available(job.LeadHand);
            if (team.Wiped || team.Isolated || team.Safe || team.Garrison is { Collapsed:true } ||
                team.Garrison?.Service is Site post && (post.Lost || post.Side!=team.Side) ||
                !lead && !Available(job.SecondHand))
            {
                StandDownSappers(job);
                return;
            }
            var face=job.Along(job.Dug);
            team.Destination=face;
            Dig(job.LeadHand,.45f);
            // Don't send two people to the same spot before the first metre opens up.
            if (job.Dug>=2 || !lead) Dig(job.SecondHand,lead ? 1.45f : .45f);
            job.Excavating=job.Helpers>0;

            void Dig(Person p,float behind)
            {
                if (p==null || !p.Mobile) return;
                if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                if (job.Stalled || p.Inside || p.Health!=Condition.Fit || p.Pinned || p.UnderFire(Ticks) ||
                    p.DiveUntil>Ticks || p.Helper!=null || !p.HasTeamOrder) return;
                var station=job.Along(Mathf.Max(0,job.Dug-behind));
                if (DistanceSquared(p.Position,station)>.7f*.7f || !TrenchWalk.OnFloor(Map,p.Position,station))
                {
                    if (!p.TravelPending && p.Duty==Duty.Waiting && (p.Goal!=station || Ticks%Production.TicksPerSecond==0))
                        p.Accept(Map,station,team.LastOrder);
                    return;
                }
                if (p.TravelPending || p.Duty!=Duty.Waiting) return;
                p.Duty=Duty.Working;
                p.TurnOnFoot(job.Focus-p.Position);
                ++job.Helpers;
            }
        }

        bool ReadyForWork(Person p) =>
            p.Mobile && !p.TravelPending && p.HasTeamOrder && !p.Inside &&
            p.Duty is Duty.Waiting or Duty.Working && !p.UnderFire(Ticks) && !p.Pinned &&
            p.DiveUntil<=Ticks && p.Helper==null;

        void Assist(Section team,Assignment w)
        {
            bool engineer=team.Role==Role.Engineer && w.Type==Works.Fortify;
            float reach=w.Line ? w.Plan.Width*.5f+2.2f : 3+(w.Hardening ? 0 : w.Building?.Radius ?? 0);
            foreach (var p in team.People)
            {
                if ((!w.Excavating && !engineer) || w.Stalled || !ReadyForWork(p) ||
                    WorkDistance(w,p.Position,out var look)>reach)
                {
                    if (p.Duty==Duty.Working) p.Duty=Duty.Waiting;
                    continue;
                }
                p.Duty=Duty.Working;
                if ((look-p.Position).sqrMagnitude>.01f) p.TurnOnFoot(look-p.Position);
                if (engineer) w.Excavating=true;
                ++w.Helpers;
            }
        }

        void EndApproach(Section s)
        {
            StopWork(s);
            foreach (var member in s.People) member.EndApproach(Map);
            s.Garrison=null;
            s.Accepted.Building=null;
            s.Destination=s.Position;
        }

        bool Release(Assignment job,bool completed)
        {
            if (!Of(job.Side).Works.Remove(job)) return false;
            var units=Desk(job.Side).Units;
            string reply=null;
            foreach (var team in Teams(job.Side))
            {
                var group=units[team.Id];
                if (group.PendingWork==job) group.PendingWork=null;
                if (team.Work!=job) continue;
                if (job.Sappers==team) StandDownSappers(job);
                else EndApproach(team);
                team.Respond(reply??=completed ? job.Label+" complete" : "Job cancelled");
                team.NextReport=Ticks;
            }
            if (!completed && job.Laid>0) LayWall(job,job.Laid,true);
            if (job.AccessFor!=null) job.AccessFor.Access=null;
            if (job.Access!=null) job.Access.AccessFor=null;
            job.AccessFor=job.Access=null;
            return true;
        }

        void CancelJob(Assignment job, bool notice = true)
        {
            var access=job.Access;
            int refund = job.CancellationRefund;
            if (!Release(job,false)) return;
            if (access!=null) Release(access,false);
            var f = Of(job.Side);
            f.Supplies += refund;
            f.Personnel += job.Staff;
            if (notice) Desk(job.Side).Notice?.Invoke($"{job.Plan.Name} cancelled / {refund} supplies, {job.Staff} personnel returned");
        }

        public void Cancel(Assignment job)
        {
            if (job!=null && Rules.HasSide(job.Side)) CancelJob(job);
        }

        // Reports govern placement. Once booked, use the actual fight at the work face.
        bool UnderAttack(Assignment w)
        {
            if (Ticks<w.ResumeAt || w.Building is { Contested:true } or { PendingDamage:>0 }) return true;
            var at=WorkFace(w);
            float radius=w.Plan.Defence || w.Conversion ? DefenceStandoff : BuildingStandoff;
            var (first,stop,width)=SectorRows(at,radius);
            for (int row=first;row<stop;row+=Columns)
            for (int cell=row;cell<row+width;cell++)
            for (var p=sectors[cell];p!=null;p=p.NextInSector)
            {
                bool friendly=p.Team.Side==w.Side;
                float d=DistanceSquared(p.Position,at);
                if (d<(friendly ? DefenceStandoff*DefenceStandoff : radius*radius) &&
                    p.Mobile && !p.Team.Isolated && (!friendly || p.UnderFire(Ticks))) return true;
            }
            return false;
        }

        void AdvanceWork(Force f)
        {
            if (f.Works.Count==0) return;
            for (int i=0;i<f.Works.Count;)
            {
                var w=f.Works[i];
                bool lost=w.Building!=null && !CanWorkOn(f,w.Building);
                w.Contested=UnderAttack(w);
                w.Excavating=false;
                w.Helpers=0;
                if (w.Contested || (w.Building!=null ? !Present(f,w.Start) : w.Plan.NeedsBase && !InBaseArea(f,w.Start)))
                {
                    if (!w.Stalled) w.StalledSince=Ticks;
                }
                else w.StalledSince=-1;
                if (lost || w.Stalled && Ticks>=w.CancelAt)
                {
                    Planner(f)?.AvoidPlot(w,Ticks);
                    CancelJob(w);
                    continue;
                }
                i++;
            }

            if (f.Works.Count==0) return;
            var teams=Teams(f.Side);
            int firstHelper=teams.Count,lastHelper=-1;
            bool dispatch=Ticks%Production.TicksPerSecond==0;
            bool working=false;
            for (int i=0;i<teams.Count;i++)
            {
                var team=teams[i];
                if (team.Work is not Assignment job) continue;
                if (team.Stats.Human)
                {
                    if (lastHelper<0) firstHelper=i;
                    lastHelper=i;
                }
                if (team.Role==Role.Mole)
                {
                    long start=Timings.Now;
                    job.Excavating=Operate(team,job);
                    Timings.Lap(Timings.Part.WorkOperate,start);
                    working|=job.Excavating;
                    if (job.Excavating && job.Sappers!=null) StandDownSappers(job);
                }
            }
            // A machine can take over a sap detail. Check its current job after all machines have operated.
            for (int i=firstHelper;i<=lastHelper;i++)
            {
                var team=teams[i];
                if (team.Work is not Assignment job || !team.Stats.Human) continue;
                if (job.Sappers==team) Sap(team,job);
                else if (job.Sappers==null) Assist(team,job);
                working|=job.Excavating;
            }
            if (!working && !dispatch) return;
            for (int i=0;i<f.Works.Count;)
            {
                var w=f.Works[i];
                if (w.Excavating) AdvanceWork(f,w);
                else if (dispatch && !w.Stalled && w.RetryAt<=Ticks)
                    DispatchExcavator(w);
                if (i<f.Works.Count && f.Works[i]==w) i++;
            }
        }

        static double ProgressRate(Force f,Assignment w) => w.Sappers!=null ? HandRate*w.Helpers :
            WorkRate(f,w.Plan,w.Start)*(1+.1*System.Math.Min(6,w.Helpers));

        internal int WorkSeconds(Assignment job) => (int)System.Math.Ceiling(
            System.Math.Max(0,job.Total-job.Completed)/System.Math.Max(.01,ProgressRate(Of(job.Side),job)));

        void AdvanceWork(Force f,Assignment w)
        {
            w.LastWorkTick=Ticks;
            bool trench=w.Type==Works.Trench;
            if (w.Done==0 && !trench) Map.ClearGrowth(w,Ticks);
            // Six helpers add 60% to one machine. Extra squads cannot multiply a single bucket.
            w.Completed+=ProgressRate(f,w)/Production.TicksPerSecond;
            bool complete=w.Progress>=1;
            if (w.Type==Works.Sandbags && !complete)
            {
                float length=Mathf.Floor(w.Metres*2)*.5f;
                if (length>w.Laid) LayWall(w,length,false);
            }
            if (trench)
            {
                int dug=complete ? Mathf.CeilToInt(w.Length) : Mathf.FloorToInt(w.Metres);
                if (dug>w.Dug) Excavate(w,dug);
            }
            if (!complete) return;
            long finishingAt=Timings.Now;
            // Two armies can reserve the same unseen ground. Only the first footprint can stand.
            if (!w.Line && (w.Building==null || w.Hardening) &&
                Placement(f,w.Type,w.Start,w.Yaw,finishing:true,nest:w.Building)!=null)
            {
                CancelJob(w);
                Timings.Lap(Timings.Part.WorkFinish,finishingAt);
                return;
            }
            w.Done=w.Total;
            Finish(w);
            Timings.Lap(Timings.Part.WorkFinish,finishingAt);
        }

        // A metre can cross several short legs. Never cut the chord across a bend.
        readonly Assignment excavation=new() { Type=Works.Trench };
        void Excavate(Assignment w,int dug)
        {
            float along=0;
            excavation.Side=w.Side;
            excavation.Path.Clear();
            excavation.Path.Add(w.Along(w.Dug));
            for (int i=1;i<w.Path.Count;i++)
            {
                along+=Vector2.Distance(w.Path[i-1],w.Path[i]);
                if (along>=dug) break;
                if (along>w.Dug) excavation.Path.Add(w.Path[i]);
            }
            excavation.Path.Add(dug>=w.Length ? w.End : w.Along(dug));
            excavation.Measure();
            Map.ClearGrowth(excavation,Ticks);
            for (int i=1;i<excavation.Path.Count;i++)
                if (excavation.Path[i-1]!=excavation.Path[i])
                    Map.Excavate(excavation.Path[i-1],excavation.Path[i],w.Side);
            w.Dug=dug;
        }

        void Finish(Assignment w)
        {
            if (w.Type==Works.Fortify || w.Conversion)
            {
                w.Building.Integrity=1;
                w.Building.LastStage=0;
            }
            if (w.Type==Works.Fortify)
            {
                if (w.Building.Model!="MGNest")
                    w.Building.Fortification=Mathf.Min(Structure.Fortified,w.Building.Fortification+1);
            }
            else if (w.Type!=Works.Trench) Complete(w);
            string response = w.Hardening ? w.Building.Name+" ready" : w.Conversion ? w.Plan.Service+" open at "+w.Building.Name : w.Type == Works.ForwardBase ? "FOB complete" :
                w.Type == Works.Fortify && w.Building.Model=="MGNest" ? w.Building.Name+" repaired" :
                w.Type == Works.Fortify ? (w.Building.Fortification == Structure.Fortified ? w.Building.Name+" bunkered" : w.Building.Name+" sandbagged") :
                w.Plan.Name+" complete";
            Release(w,true);
            // Retire the winning job before refunding competing plans.
            if (w.Conversion || w.Hardening) CancelInvalidWork(w.Building);
            Desk(w.Side).LogAt(Ticks,response,position:w.Start);
            if (w.Hardening) Desk(w.Side).Notice?.Invoke(response);
        }
    }
}
