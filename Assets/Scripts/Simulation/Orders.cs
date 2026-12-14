using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        static readonly List<Section> nobody = new List<Section>();

        public bool CanOrder(Group g) => Winner == 0 && g != null && g.Ready &&
            g.Party < 0 && g.Id >= 0 && g.Id < Groups.Count && Groups[g.Id] == g;

        public static string Grid(Vector2 at)
        {
            int column = Mathf.Clamp((int)(at.x*8/Battlefield.Width),0,7);
            int row = Mathf.Clamp((int)((Battlefield.Height-at.y)*6/Battlefield.Height),0,5);
            return $"{(char)('A'+column)}{row+1}";
        }

        public string Location(Vector2 at)
        {
            foreach (var town in towns)
                if ((town.Center-at).sqrMagnitude<9*9) return town.Name;
            foreach (var f in sides)
                foreach (var site in f.Sites)
                    if ((site.Seen || f == Company) && (site.Position-at).sqrMagnitude < 9*9) return site.Name;
            foreach (var b in Map.Structures)
                if ((b.Door-at).sqrMagnitude<2.5f || b.Contains(at)) return b.Name;
            return Grid(at);
        }

        internal static Vector2 MoveGoal(Vector2 at) =>
            new Vector2(Mathf.Clamp(at.x,1.5f,Battlefield.Width-1.5f),Mathf.Clamp(at.y,1.5f,Battlefield.Height-1.5f));

        // A point off the map means its edge; open water is refused.
        public bool Move(Group g, Vector2 at, bool run=false, Vector2 arrival=default)
        {
            if (!CanOrder(g)) return false;
            at = MoveGoal(at);
            if (!Map.PassableGoal(at,g.Stats.Travel)) return false;
            blue[g.Id].Standby = false;
            blue[g.Id].Queue.Clear();
            run &= g.Stats.Human;
            Transmit(blue[g.Id],Intent.Move,at,run ? "Run" : "Move",run:run,arrival:arrival.normalized);
            return true;
        }

        internal Stance? Posture(Group g) => blue[g.Id].OrderedStance;

        internal bool SetPosture(Group g,Stance? posture)
        {
            if (!CanOrder(g) || !g.Stats.Human) return false;
            blue[g.Id].OrderedStance=posture;
            return true;
        }

        internal Assignment CurrentWork(Group g) => g.Pending ? null : blue[g.Id].Work;

        public void Stop(Group g)
        {
            if (!CanOrder(g)) return;
            blue[g.Id].Standby = false;
            blue[g.Id].Queue.Clear();
            Transmit(blue[g.Id],Intent.Wait,g.Position,"Hold");
        }

        public static string RadioName(int tier) => tier == 0 ? "Voice" : tier == 1 ? "Buffered" : "Data link";

        void HoldPosition(Section s,Structure building,string reason=null)
        {
            s.Standby=false;
            s.Queue.Clear();
            var site=building.Service;
            bool post=site is { Type: Works.Outpost, Lost: false } && site.Side==s.Side;
            reason??=post ? "Post at "+site.Name : "Hold "+building.Name;
            Transmit(s,Intent.Garrison,building.Door,reason,building:building);
            if (post) Post(s,building,Desk(s.Side).Units[s.Id].Issued);
        }

        void Transmit(Section s, Intent intent, Vector2 at, string text, Assignment job = null, Structure building = null,
            bool run=false, Vector2 arrival=default,Vector2[] posts=null,bool supplyOrder=false)
        {
            if (!supplyOrder) DetachSupply(s);
            // A direct order releases any standing destination immediately,
            // including the seat reserved by a reinforcement on the way in.
            s.ExitPost=null;
            s.ExitRally=null;
            bool friendly = s.Side > 0;
            var network = friendly ? outbound : inland;
            var post = friendly ? Headquarters : ResidentDesk;
            Group record = post.Units[s.Id];
            int serial = ++record.Issued;
            record.OrderedAt = Ticks;
            record.Destination = at;
            record.Course.Clear();
            record.CourseRevision=-1;
            record.Place = Location(at);
            record.Task = text;
            record.TrenchPosts=posts;
            record.Target = intent == Intent.Garrison ? building.Id : -1;
            if (job != null)
            {
                job.ClaimedBy = s;
                job.ClaimedAt = Ticks;
            }
            post.LogAt(Ticks,$"{record.Call} / {text} / {record.Place}");
            post.Net?.Order(record,Ticks,posts!=null ? Tasking.Trench : intent switch
            {
                Intent.Garrison => Tasking.Building, Intent.Work => Tasking.Work, Intent.Wait => Tasking.Hold,
                _ => run ? Tasking.Run : Tasking.Move
            });
            network.Send(s,Supported(s),() =>
            {
                if (serial <= s.LastOrder || !s.Leader.Mobile)
                {
                    if (serial > s.LastOrder)
                    {
                        s.LastOrder = serial;
                        if (intent==Intent.Garrison && serial==record.Issued) record.Target=-1;
                        s.Response = "Unable to proceed";
                        network.Report(s,Supported(s));
                    }
                    return;
                }
                s.LastOrder = serial;
                if (s.Role==Role.Mortar)
                {
                    s.Mission=null;
                    s.AutoPaused=intent==Intent.Wait;
                }
                s.Response = "Copy: "+text.ToLowerInvariant();
                if (intent == Intent.Garrison)
                {
                    var prior=s.Work;
                    Leave(s);
                    // A direct hold supersedes this crew's work. Don't let the
                    // dispatcher immediately send them back out of the house.
                    s.Standby=false;
                    if (prior?.Building==building)
                    {
                        if (!Claimed(Of(s.Side),prior,true)) CancelJob(prior);
                    }
                    s.Garrison = building;
                    s.Destination = building.Door;
                    for (int i = 0; i < s.People.Length; ++i)
                    {
                        Person person = s.People[i];
                        if (person != s.Leader) network.Local(person,i,serial,() => person.Hold(Map,building,serial));
                        else if (!person.Hold(Map,building,serial))
                        {
                            s.Response = building.Collapsed ? building.Name+" collapsed" : "Cannot reach "+building.Name;
                            s.Garrison = null;
                            if (serial==record.Issued) record.Target=-1;
                            break;
                        }
                    }
                }
                else
                {
                    if (job?.Building!=null && friendly && serial<record.Issued && record.Target>=0)
                    {
                        if (Of(s.Side).Works.Contains(job)) CancelJob(job);
                        return;
                    }
                    // A job finished or cancelled while the order was on its way:
                    // the crew stays where it is and says so.
                    if (job != null && !Of(s.Side).Works.Contains(job))
                    {
                        job = null;
                        intent = Intent.Wait;
                        s.Response = "Job cancelled";
                    }
                    if (s.Work != job) Leave(s);
                    s.Work = job;
                    if (intent == Intent.Move && posts==null) at = Alongside(s,at);
                    s.Destination = intent == Intent.Wait ? s.Leader.BrakePoint(Map.Routes) : at;
                    s.Garrison=job?.Building;
                    if (intent==Intent.Wait)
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
                        intent == Intent.Move && heading.sqrMagnitude > 1 ? heading.normalized : Vector2.zero;
                    if (intent==Intent.Move && s.Stats.Human && s.Party<0)
                    {
                        s.MarchOrder=serial;
                        s.RunOrder=run ? serial : -1;
                        var forward=s.Heading==Vector2.zero ? s.Leader.Facing : s.Heading;
                        if (posts==null) AssignMarch(s,forward,at);
                        else
                        {
                            s.TrenchOrder=serial;
                            int index=1;
                            foreach (var p in s.People)
                            {
                                p.MarchOffset=Vector2.zero;
                                p.MarchGoal=p==s.Leader ? at : p.Mobile && index<posts.Length ? posts[index++] : p.Position;
                            }
                        }
                    }
                    for (int i = 0; i < s.People.Length; ++i)
                    {
                        Person person = s.People[i];
                        if (job?.Building!=null && s.Stats.Human)
                        {
                            var buildingJob=job;
                            void Join()
                            {
                                if (s.Work!=buildingJob || !person.Mobile) return;
                                if (!person.Hold(Map,buildingJob.Building,serial) && person==s.Leader)
                                {
                                    s.Response="Cannot reach "+buildingJob.Building.Name;
                                    s.Garrison=null;
                                    Leave(s,stuck:true);
                                }
                            }
                            if (person==s.Leader) Join();
                            else network.Local(person,i,serial,Join);
                            continue;
                        }
                        Vector2 point = intent == Intent.Wait ? (person==s.Leader?s.Destination:person.Position) :
                            s.MarchOrder==serial ? person.MarchGoal : at+s.Slot(i,heading,serial);
                        if (job != null) point = WorkSpot(job,s,i);
                        if (person == s.Leader)
                        {
                            if (!person.Accept(Map,job == null && intent != Intent.Wait ? at : point,serial))
                            {
                                s.Response = "Cannot reach destination";
                                Leave(s,stuck:true);
                                break;
                            }
                            if (person.Short)
                            {
                                float gap = (person.Destination-at).magnitude;
                                s.Response = $"Stopping {gap:F0} m short: no way through";
                                if (job != null) { Leave(s,stuck:true); job = null; }
                            }
                        }
                        else network.Local(person,i,serial,() =>
                        {
                            if (intent!=Intent.Work || job!=null && s.Work==job)
                                person.Accept(Map,intent==Intent.Wait && s.Stats.Human ? person.Position : point,serial);
                        });
                    }
                }
                network.Report(s,Supported(s));
            });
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
            // Keep the guide on the order point. Swap a pair of other
            // stations only when it shortens their combined squared travel.
            // Do this once, before anyone receives a route, so runners on
            // opposite wings needn't cross through each other to reach it.
            bool swapped;
            do
            {
                swapped=false;
                for (int i=guide.Slot+1;i<s.People.Length;i++)
                {
                    var a=s.People[i];
                    if (!a.Mobile) continue;
                    for (int j=i+1;j<s.People.Length;j++)
                    {
                        var b=s.People[j];
                        if (!b.Mobile || Vector2.Dot(a.Position-b.Position,a.MarchGoal-b.MarchGoal)>=-.01f) continue;
                        (a.MarchGoal,b.MarchGoal)=(b.MarchGoal,a.MarchGoal);
                        (a.MarchOffset,b.MarchOffset)=(b.MarchOffset,a.MarchOffset);
                        swapped=true;
                    }
                }
            } while (swapped);
        }

        // Project a plan using only the company's own report and public terrain.
        // Recompute on an order or terrain edit, not for every rendered label.
        public void UpdateCourse(Group record)
        {
            if (!record.ActiveOrder || record.Party>=0 || record.Task=="Hold")
            {
                record.Course.Clear();
                record.CourseRevision=-1;
                return;
            }
            if (record.CourseRevision!=Map.Routes.Revision)
            {
                bool open=record.CourseRevision>=0 && record.Course.Count>0;
                var from=record.Position;
                for (int i=0;open && i<record.Course.Count;i++)
                {
                    open=Map.Routes.OpenSegment(from,record.Course[i],record.Stats.Travel);
                    from=record.Course[i];
                }
                if (!open) Map.Routes.Plan(record.Position,record.Destination,record.Stats.Travel,record.Course);
                record.CourseRevision=Map.Routes.Revision;
            }
            while (record.Course.Count>1 && (record.Position-record.Course[0]).sqrMagnitude<12)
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
                    if (!Battlefield.Inside(p,2) || !Map.Routes.Free(p,travel) || Taken(p)) continue;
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
            if (HasRally) Move(result,Rally);
            return null;
        }

        internal string Deploy(Force f, Role role, out Section s)
        {
            s = null;
            string error = OrderError(f,role,false,null,out var order);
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

        public Group Worker(Works type, Vector2 at, Group selected = null)
        {
            var plan = Blueprint.Of(type);
            if (selected != null && CanOrder(selected) && plan.CanBuild(selected.Role)) return selected;
            Group nearest = null;
            float best=float.PositiveInfinity;
            foreach (var g in Groups)
            {
                if (!CanOrder(g) || g.Busy || g.Pending) continue;
                var s=blue[g.Id];
                if (s.InboundOrder || s.Queue.Count>0 || !s.Standby && (g.Posted || g.ActiveOrder || Ticks-g.OrderedAt<=900)) continue;
                float score=WorkerScore(g.Role,type,DistanceSquared(g.Position,at));
                if (score<best) { best=score; nearest=g; }
            }
            return nearest;
        }

        // Roughly how long a crew takes to walk over and build it, for the preview.
        public int BuildSeconds(Works type, float length, Group crew, Vector2 at)
        {
            var plan = Blueprint.Of(type);
            int hands = 0;
            foreach (var p in crew.People) if (p.Condition != Condition.Dead && p.Duty != Duty.Evacuated) ++hands;
            float rate = Company.WorkRate(type,crew.Role)*plan.Rate(crew.Role)*(crew.Role == Role.Mole ? 1 : Mathf.Max(1,hands));
            if (rate <= 0) return -1;
            if (!(crew.Role==Role.Mole && type==Works.Trench) && Parked(Company.Side,Role.Workshop,at))
                rate*=Company.WorkshopRate;
            float total = plan.Line ? plan.Work*Mathf.Max(1,length) : plan.Work;
            // An excavator only levels the first part of a building's ground.
            if (crew.Role == Role.Mole && !plan.Line) total *= .4f;
            return Mathf.CeilToInt(total/rate+(crew.Position-at).magnitude/crew.Stats.Speed);
        }

        // Why the company can't start this blueprint at all right now. Work
        // never waits on a free crew: it is planned and picked up when one is.
        public string BuildError(Works type, Group selected = null) => BuildError(Company,type);

        internal string BuildError(Force f, Works type)
        {
            var plan = Blueprint.Of(type);
            if (Winner != 0) return "Battle over";
            if (type==Works.Research && f.OpenCountry) return "Research runs at the main FOB";
            if (!plan.Line && f.Supplies < plan.Cost) return $"Need {plan.Cost-(int)f.Supplies} more supplies";
            int minimum=type==Works.Trench ? plan.Cost : plan.Cost*3;
            if (plan.Line && f.Supplies < minimum) return $"Need {minimum-(int)f.Supplies} more supplies";
            if (f.Personnel < plan.Staff) return $"Need {plan.Staff-f.Personnel} more personnel";
            if (type == Works.ForwardBase)
            {
                // Forward bases standing or planned, besides the main FOB; a lost
                // one no longer counts.
                int posts = 0;
                for (int i = 1; i < f.Sites.Count; ++i) if (f.Sites[i].Type == Works.ForwardBase && !f.Sites[i].Lost) ++posts;
                foreach (var w in f.Works) if (w.Type == Works.ForwardBase) ++posts;
                if (posts >= 4) return "Four forward bases at most";
            }
            return null;
        }

        // A building at a point, or a straight line from a to b.
        public string CheckWork(Works type, Vector2 a, Vector2 b, Group selected = null, float yaw = 0)
        {
            string error = BuildError(Company,type);
            if (error != null) return error;
            return Blueprint.Of(type).Line ? PlanLine(Company,type,new List<Vector2>{ a,b },out _,out _,out _) : Placement(Company,type,a,yaw);
        }

        // A dragged line: trenches are checked as they will be dug, zigzag and joined.
        public string CheckPath(Works type, List<Vector2> path)
        {
            string error = BuildError(Company,type);
            if (error != null) return error;
            return PlanLine(Company,type,path,out _,out _,out _);
        }

        static bool InRect(Vector2 p, Vector2 at, float yaw, float width, float depth, float gap)
        {
            var local = Footprint.ToLocal(p,at,yaw);
            return Mathf.Abs(local.x) <= width*.5f+gap && Mathf.Abs(local.y) <= depth*.5f+gap;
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
        internal bool NearestThreat(Force f, Vector2 p, float within, out Vector2 threat)
        {
            threat = p;
            float best = within*within;
            bool found = false;
            foreach (var pair in Desk(f.Side).Contacts)
            {
                var c = pair.Value;
                if (Ticks-c.At > 1200) continue;
                float d = DistanceSquared(c.Position,p);
                if (d < best) { best = d; threat = c.Position; found = true; }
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
            foreach (var site in Company.Sites)
                if (!site.Lost && BaseReach(site)>0) Consider(site.Position,BaseReach(site),site.Name);
            if (!plan.NeedsBase)
                foreach (var team in Teams(Company.Side))
                    if (!team.Safe && !team.Wiped) Consider(team.Leader.Position,PresenceReach,Groups[team.Id].Call);
            return (center,reach,name,name==null ? 0 : Mathf.Max(0,Mathf.FloorToInt(best)+1));
        }

        internal string AreaError(Force f, Blueprint plan, Vector2 p)
        {
            if (plan.NeedsBase ? !InBaseArea(f,p) : !Present(f,p)) return OutsideArea;
            if (NearestThreat(f,p,plan.Defence ? DefenceStandoff : BuildingStandoff,out _)) return NearEnemy;
            return null;
        }

        // The most height a footprint may span: buildings a fifth of their
        // length, dug-in defences nearly a third, never less than 70 cm.
        static float Size(Blueprint plan) => plan.Line ? 2 : Mathf.Max(plan.Width,plan.Depth);
        static float Grade(Blueprint plan) => Mathf.Max(.7f/Size(plan),plan.Defence ? .3f : .2f);
        static float Steepness(Blueprint plan) => Grade(plan)*Size(plan);

        // Why a point of ground can't take work: a building or scenery.
        string Blocker(Vector2 p)
        {
            foreach (var b in Map.Structures)
                if (!b.Collapsed && b.Contains(p,.3f)) return "Blocked by "+(b.Service?.Name ?? b.Name);
            return "Blocked by rocks or fences";
        }

        // Whether one point of ground could take this kind of work: the tint
        // under the build tool. The full footprint is checked by Placement.
        public string GroundAt(Works type, Vector2 p)
        {
            var plan = Blueprint.Of(type);
            var f = Company;
            if (!Battlefield.Inside(p,1)) return "Too close to the edge";
            string error = AreaError(f,plan,p);
            if (error != null) return error;
            if (Map.Shore(p) < 1.3f || Map.Bridge(p,4)) return "Too near the water";
            if (!plan.Line && Map.OnRoad(p)) return "On a road";
            if (!Map.Routes.Buildable(p)) return Blocker(p);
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
            if (!Battlefield.Inside(at,plan.Radius+1)) return "Too close to the edge";
            string error = AreaError(f,plan,at);
            if (error != null) return error;
            // Explain the overlapping site before its blocked terrain cells.
            foreach (var side in sides)
                foreach (var site in side.Sites)
                    if (!site.Lost && Footprint.Overlap(at,yaw,plan.Width,plan.Depth,site.Position,site.Yaw,site.Plan.Width,site.Plan.Depth,1.2f))
                        return "Blocked by "+(site.Seen || site.Side == f.Side ? site.Name : "another building");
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
                    return clearGrowth ? Blocker(p) : "Obstructed";
                if (Map.CutWeight(p) > .45f) return "A trench is in the way";
                if (Company.Inbound.Reserved(p,.2f) || Rival.Inbound.Reserved(p,.2f)) return "Leave the delivery road open";
                float h = Map.Natural(p);
                if (h < low) low = h;
                if (h > high) high = h;
            }
            if (high-low > Steepness(plan)) return "Too steep";
            foreach (var job in f.Works)
            {
                if (!job.Line && Footprint.Overlap(at,yaw,plan.Width,plan.Depth,job.Start,job.Yaw,job.Plan.Width,job.Plan.Depth,1.2f))
                    return "Blocked by planned "+job.Plan.Name.ToLowerInvariant();
                if (!job.Line) continue;
                float pad=job.Plan.Width*.5f;
                float reach=job.Length+plan.Radius+pad*2;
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
            var f = Company;
            if (plan.Garrison)
            {
                var threat = NearestThreat(f,at,150,out var seen) ? seen : Rival.Sites[0].Position;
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

        string PathError(Force f, Works type, List<Vector2> path,bool link=false,TrenchHub? draft=null)
        {
            float length=Assignment.PathLength(path);
            if (length < (link ? .5f : 3)) return "Drag a longer line";
            if (length > 90) return "Keep it under 90 m";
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
                    if (!Battlefield.Inside(p,1)) return "Too close to the edge";
                    // The area and enemy rules every few metres along the line.
                    if (walked+m-checkedAt >= 4 || i==path.Count-1 && k==steps)
                    {
                        checkedAt = walked+m;
                        string area = AreaError(f,plan,p);
                        if (area != null) return area;
                    }
                    if (Map.Shore(p) < 1.2f || Map.Bridge(p,4)) return "Too near the water";
                    if (!Map.Routes.Buildable(p)) return Blocker(p);
                    if (!cut && Map.CutWeight(p) > .45f) return "A trench is in the way";
                    if (draft.HasValue && draft.Value.Contains(p,plan.Width*.5f)) return "Blocked by new building";
                    if (Company.Inbound.Reserved(p,0) || Rival.Inbound.Reserved(p,0)) return "Leave the delivery road open";
                    foreach (var side in sides)
                        foreach (var site in side.Sites)
                            if (!site.Lost && InRect(p,site.Position,site.Yaw,site.Plan.Width,site.Plan.Depth,cut ? plan.Width*.5f : .6f))
                                return "Blocked by "+(site.Seen || site.Side == f.Side ? site.Name : "another building");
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
        public string Commission(Works type, Vector2 at, List<Vector2> path, float yaw, IList<Group> builders, bool queue)
        {
            var crews = new List<Section>();
            var plan = Blueprint.Of(type);
            if (builders != null)
                foreach (var g in builders)
                    if (CanOrder(g) && plan.CanBuild(g.Role)) crews.Add(blue[g.Id]);
            return Commission(Company,type,at,path,yaw,crews,queue);
        }

        internal string Commission(Force f, Works type, Vector2 at, List<Vector2> path, float yaw, List<Section> crews, bool queue)
        {
            var plan = Blueprint.Of(type);
            string error = BuildError(f,type);
            if (error != null) return error;
            var job = new Assignment { Type = type, Side = f.Side, Yaw = yaw, Start = at, End = at };
            if (plan.Line)
            {
                if (path == null || path.Count < 2) return "Drag a line";
                error = PlanLine(f,type,path,out var route,out _,out _);
                if (error != null) return error;
                job.Path.AddRange(route);
                job.Measure();
            }
            else
            {
                error = Placement(f,type,at,yaw);
                if (error != null) return error;
            }
            Book(f,job);
            foreach (var crew in crews) Assign(crew,job,queue);
            if (crews.Count == 0) Dispatch(f,true);
            return null;
        }

        void Book(Force f,Assignment job)
        {
            job.Paid = Price(job.Type,job.Length);
            job.Staff = job.Plan.Staff;
            f.Supplies -= job.Paid;
            f.Personnel -= job.Staff;
            f.Works.Add(job);
            Clear(f,job);
        }

        // Builders join a job already planned: any of them that can build it.
        public bool Help(Assignment job, IList<Group> builders, bool queue)
        {
            if (!Company.Works.Contains(job)) return false;
            bool sent = false;
            foreach (var g in builders)
            {
                if (!CanOrder(g) || !job.Plan.CanBuild(g.Role) || (g.Role == Role.Mole && (job.Building!=null || job.Plan.Rate(Role.Mole,job.Progress) <= 0))) continue;
                Assign(blue[g.Id],job,queue);
                sent = true;
            }
            return sent;
        }

        // The planned job under a point, for helping or cancelling it.
        public Assignment WorkAt(Vector2 p)
        {
            foreach (var job in Company.Works)
                if (job.Building!=null ? job.Building.Contains(p,.4f) : job.Away(p) < (job.Line ? 1.4f : .3f)) return job;
            return null;
        }

        // Jobs the selected unit will take up after its current one.
        public int Queued(Group g) => g != null && g.Id < blue.Count && blue[g.Id].Call == g.Call ? blue[g.Id].Queue.Count : 0;

        // How a dragged line will be built: trenches joined and zigzagged.
        public List<Vector2> Route(Works type, List<Vector2> path)
        {
            PlanLine(Company,type,path,out var route,out _,out _);
            return route;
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
            for (float at = Mathf.Lerp(3.4f,5.8f,Next()); at < length-2.2f; at += Mathf.Lerp(3.4f,5.8f,Next()))
            {
                var p = Along(at,out var tangent);
                result.Add(p+Vector2.Perpendicular(tangent)*side*Mathf.Lerp(.75f,1.7f,Next()));
                if (Next() > .2f) side = -side;
            }
            result.Add(path[path.Count-1]);
        }

        // Anyone standing where the work goes steps out of the way.
        // People standing on a new site step aside. While it goes up, anyone who
        // stops on it is moved off too; people passing through keep walking.
        void Clear(Force f, Assignment job, bool standing = false)
        {
            float margin = job.Line ? job.Plan.Width*.5f+.4f : .9f;
            foreach (var team in Teams(f.Side))
            {
                if (team.Safe || team.Isolated) continue;
                if (standing && team.Work == job) continue;
                // Everyone takes their own shortest way off, so the leader moves
                // last: before it walks, nobody follows its path across the site.
                for (int i = team.People.Length-1; i >= -1; --i)
                {
                    var p = i >= 0 ? team.People[i] : team.Leader;
                    if ((i >= 0 && p == team.Leader) || !p.Mobile || p.Inside || (standing && (p.Walking || p.Duty == Duty.Working)) ||
                        job.Away(p.Position) > margin) continue;
                    p.Accept(Map,Aside(job,p.Position,team.Stats.Travel),p.LastOrder);
                }
            }
        }

        // Keep sites clear while they are built.
        void ClearSites(Force f)
        {
            if (Ticks%40 != 13) return;
            foreach (var job in f.Works)
                if (job.Building==null && job.Type != Works.Trench) Clear(f,job,true);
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
                            (m-face).sqrMagnitude<=7.5f*7.5f) return m;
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
            if (queue && s.Work != job && Engaged(Of(s.Side),s)) s.Queue.Add(job);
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
            s.Standby = true;
            Transmit(s,Intent.Work,job.Line ? job.Focus : job.Start,task,job);
        }

        // Whether someone who can finish the job has it. An excavator levelling a
        // building's ground helps, but doesn't keep the builders away.
        bool Claimed(Force f, Assignment job, bool helpers = false)
        {
            bool Counts(Section s) => (helpers || job.Type == Works.Trench || s.Role != Role.Mole) && !s.Wiped && s.Leader.Mobile;
            foreach (var s in Teams(f.Side))
                if ((s.Work == job || s.Queue.Contains(job)) && Counts(s)) return true;
            return job.ClaimedBy != null && Counts(job.ClaimedBy) && Ticks-job.ClaimedAt < 300 &&
                Desk(job.Side).Units[job.ClaimedBy.Id].Pending;
        }

        // A release invalidates the last roster size. Batch releases until the
        // end of the tick; new arrivals also wake dispatch without a roster scan.
        int companyRoster, rivalRoster;
        ref int DispatchedRoster(int side) => ref (side > 0 ? ref companyRoster : ref rivalRoster);

        // Free builders take their queued jobs, then anything nobody has taken:
        // excavators take trenches, engineers and specialists share other jobs. Other groups build only
        // when given the job. A crew the player sent elsewhere waits to be asked,
        // unless it has stood idle for 45 s since.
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
                !s.InboundOrder && !desk.Units[s.Id].Pending;
            foreach (var s in teams)
            {
                if (!Available(s)) continue;
                var record = desk.Units[s.Id];
                if ((s.Garrison!=null || record.TrenchPosts!=null) && s.Queue.Count==0 && !s.Standby) continue;
                if (!s.Standby && !record.ActiveOrder && Ticks-record.OrderedAt > 900) s.Standby = true;
                if (s.Queue.Count == 0) continue;
                var next = s.Queue[0];
                s.Queue.RemoveAt(0);
                if (s.Stuck != next) Send(s,next);
            }
            foreach (var job in f.Works)
            {
                // Unclaimed work goes to the nearest idle crew, or excavator for a
                // trench; a building already in hand gets an idle excavator to level it.
                bool level = !job.Line && job.Building==null && job.Plan.Rate(Role.Mole,job.Progress) > 0;
                bool claimed = Claimed(f,job);
                if (claimed && (!level || job.Progress > .3f || Mole(f,job))) continue;
                Section best = null;
                float nearest = float.MaxValue;
                var focus=job.Focus;
                foreach (var s in teams)
                {
                    if (s.Role is not (Role.Engineer or Role.Specialist or Role.Mole)) continue;
                    if (!s.Standby || s.Queue.Count > 0 || !Available(s)) continue;
                    if (s.Stats.Human && s.Leader.UnderFire(Ticks)) continue;
                    if (claimed && s.Role!=Role.Mole || s.Stuck==job && Ticks-s.StuckAt<1200) continue;
                    float d=(s.Position-focus).sqrMagnitude;
                    if (!claimed) d=WorkerScore(s.Role,job.Type,d);
                    if (d < nearest) { nearest = d; best = s; }
                }
                if (best != null) Send(best,job);
            }
        }

        // Working, or sent to a job by an order still on the radio.
        bool Engaged(Force f, Section s)
        {
            if (s.Work != null) return true;
            if (!Desk(f.Side).Units[s.Id].Pending) return false;
            foreach (var job in f.Works)
                if (job.ClaimedBy == s && Ticks-job.ClaimedAt < 300) return true;
            return false;
        }

        bool Mole(Force f, Assignment job)
        {
            foreach (var s in Teams(f.Side))
                if (s.Role == Role.Mole && (s.Work == job || (job.ClaimedBy == s && Desk(f.Side).Units[s.Id].Pending))) return true;
            return false;
        }

        // A crew given another order leaves its job; the job stays planned for
        // anyone else to pick up.
        void Leave(Section s, bool completed = false, bool stuck = false)
        {
            if (s.Work == null) return;
            if (stuck) { s.Stuck = s.Work; s.StuckAt = Ticks; }
            DispatchedRoster(s.Side) = -1;
            if (s.Work.ClaimedBy == s) s.Work.ClaimedBy = null;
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
                while (section.Queue.Remove(job)) { }
                if (section.Work != job) continue;
                Leave(section,completed);
                if (job.Building!=null)
                {
                    if (!completed) section.Garrison=null;
                    foreach (var p in section.People)
                        if (p.Building==job.Building && !p.Inside) p.LeaveRoom(Map);
                }
                if (!completed)
                    foreach (var p in section.People)
                        if (p.Mobile && p.Walking && !p.Inside) p.Accept(Map,p.Position,p.LastOrder);
                section.Response = response;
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
            if (notice && job.Side > 0) Notice?.Invoke($"{job.Plan.Name} cancelled / {refund} supplies, {job.Staff} personnel returned");
        }

        public void Cancel(Assignment job)
        {
            if (Company.Works.Contains(job)) CancelJob(job);
        }

        void AdvanceWork(Section s)
        {
            var w = s.Work;
            var f = Of(s.Side);
            if (!f.Works.Contains(w)) { Leave(s); return; }
            var leader = s.Leader;
            if (leader.Duty == Duty.SeekingShelter || leader.Duty == Duty.Resting) return;
            // Engineers learn who is inside only when they get there.
            if (w.Building!=null && (w.Building.Collapsed || w.Conversion && w.Building.Stage>=3))
            {
                CancelJob(w);
                return;
            }
            if (w.Building!=null && w.Building.Side!=0 && w.Building.Side!=s.Side) return;
            float reach = w.Line ? w.Plan.Width*.5f+2.2f : w.Building!=null ? w.Reach+1.35f : 2.8f;
            if (w.ResumeAt>Ticks) return;
            bool digger = s.Role == Role.Mole && w.Type == Works.Trench;
            if (!digger && w.Away(leader.Position) > reach && !leader.Walking)
            {
                bool arriving=false;
                foreach (var member in s.People)
                    if (member.Mobile && (member.Walking || w.Away(member.Position)<=reach)) { arriving=true; break; }
                if (!arriving) { Leave(s,stuck:true); return; }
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
                if (w.Away(leader.Position) > 7.5f && w.Done <= 0) return;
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
                float rate = w.Plan.Rate(s.Role,w.Progress)*f.WorkRate(w.Type,s.Role,w.Conversion);
                if (Parked(s.Side,Role.Workshop,w.Start)) rate*=f.WorkshopRate;
                foreach (var p in s.People)
                {
                    if (rate<=0 || !p.Mobile || p.Walking || p.LastOrder!=s.LastOrder ||
                        p.Duty is Duty.Resting or Duty.SeekingShelter or Duty.Assisting or Duty.Carrying or Duty.Evacuated ||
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
                if (rate <= 0) { Leave(s); return; }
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
            Desk(w.Side).LogAt(Ticks,$"{finisher.Call} / {response}");
        }
    }
}
