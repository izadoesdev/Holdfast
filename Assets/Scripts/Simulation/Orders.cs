using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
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
            if ((Map.Layout.home-at).sqrMagnitude<9*9) return "FOB Alder";
            if (Started)
                foreach (var site in Search)
                    if ((site.Position-at).sqrMagnitude<12*12) return site.Name;
            foreach (var site in Sites)
                if ((site.Position-at).sqrMagnitude<8*8) return site.Name;
            foreach (var b in Map.Structures)
                if ((b.Door-at).sqrMagnitude<2.5f || b.Contains(at)) return b.Name;
            return Grid(at);
        }

        public bool Move(Group g, Vector2 at)
        {
            if (!CanOrder(g)) return false;
            if (!Map.PassableGoal(at,g.Stats.Travel)) return false;
            Transmit(blue[g.Id],Intent.Move,Battlefield.Clamp(at),"Move");
            return true;
        }

        public void Stop(Group g)
        {
            if (CanOrder(g)) Transmit(blue[g.Id],Intent.Wait,g.Position,"Hold");
        }

        public static string RadioName(int tier) => tier == 0 ? "Voice" : tier == 1 ? "Buffered" : "Data link";

        void Transmit(Section s, Intent intent, Vector2 at, string text, Assignment job = null, Structure building = null)
        {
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
            record.Target = intent == Intent.Garrison ? building.Id : intent == Intent.Wait ? record.Target : -1;
            post.LogAt(Ticks,$"{record.Call} / {text} / {record.Place}");
            network.Send(s,Supported(s),() =>
            {
                if (intent == Intent.Airlift) --reservedDrops;
                if (serial <= s.LastOrder || !s.Leader.Mobile)
                {
                    if (job != null) CancelJob(job);
                    if (intent == Intent.Airlift) { Supplies += 35; Personnel+=Profile.Roster[(int)Role.Line].Personnel; }
                    if (serial > s.LastOrder)
                    {
                        s.LastOrder = serial;
                        s.Response = "Unable to proceed";
                        network.Report(s,Supported(s));
                    }
                    return;
                }
                s.LastOrder = serial;
                s.Response = "Copy: "+text.ToLowerInvariant();
                if (intent == Intent.Airlift)
                {
                    if (Ticks < s.DropReady || !Map.Routes.Nearest(s.Position,Travel.Foot,out var ground,5))
                    {
                        Supplies += 35;
                        Personnel+=Profile.Roster[(int)Role.Line].Personnel;
                        s.Response = "No drop. Stores returned";
                    }
                    else
                    {
                        s.DropReady = int.MaxValue;
                        Add(1,Role.Line,NextCall(Role.Line),ground);
                        s.Response = "Party deployed";
                    }
                }
                else if (intent == Intent.Garrison)
                {
                    if (s.Work != null) CancelJob(s.Work);
                    s.Work = null;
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
                            break;
                        }
                    }
                }
                else
                {
                    if (s.Work != null) CancelJob(s.Work);
                    s.Work = job;
                    s.Destination = intent == Intent.Wait ? s.Position : at;
                    if (intent != Intent.Wait)
                    {
                        s.Garrison = null;
                        Evacuate(s);
                    }
                    Vector2 heading = at-s.Position;
                    for (int i = 0; i < s.People.Length; ++i)
                    {
                        Person person = s.People[i];
                        Vector2 point = intent == Intent.Wait ? person.Position : at+s.Slot(i,heading,serial);
                        if (job != null && job.Line && job.Type != Works.Trench)
                        {
                            // Spread the crew along the line, on the near side, a step off it.
                            var along = job.End-job.Start;
                            var side = Vector2.Perpendicular(along).normalized*1.3f;
                            point = Vector2.Lerp(job.Start,job.End,(i+.5f)/s.People.Length) + side;
                        }
                        else if (job != null && job.Type != Works.Trench)
                        {
                            float angle = i*2*Mathf.PI/s.People.Length + .38f;
                            point = at + new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(job.Reach > 0 ? job.Reach : BuildRadius(job.Type)+.9f);
                        }
                        if (person == s.Leader)
                        {
                            if (!person.Accept(Map,job == null && intent != Intent.Wait ? at : point,serial))
                            {
                                s.Response = "Cannot reach destination";
                                if (job != null) CancelJob(job);
                                s.Work = null;
                                break;
                            }
                        }
                        else network.Local(person,i,serial,() => person.Accept(Map,point,serial));
                    }
                }
                network.Report(s,Supported(s));
            });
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

        public string Deploy(Role role, out Group result)
        {
            result = null;
            string error=RecruitError(role);
            if (error!=null) return error;
            var unit=Profile.Roster[(int)role];
            if (!FindBay(role,out Vector2 entry)) return "No open muster space. Select another base.";
            Supplies -= unit.Cost;
            Personnel -= unit.Personnel;
            var s = Add(1,role,NextCall(role),entry);
            result = Groups[s.Id];
            result.Place=MusterName(role);
            Headquarters.LogAt(Ticks,$"{s.Call} ready at {result.Place}");
            if (HasRally) Move(result,Rally);
            return null;
        }

        public string Airlift(Group carrier)
        {
            if (!CanOrder(carrier) || carrier.Role != Role.Kestrel) return "Select the tiltrotor";
            if (carrier.Pending) return "Waiting for aircrew acknowledgement";
            if (blue[carrier.Id].DropReady > 0) return "No relief team aboard";
            if (Count+reservedDrops >= Slots) return "Build another FOB to house more units";
            if (Supplies < 35) return "Need 35 supplies";
            int recruits=Profile.Roster[(int)Role.Line].Personnel;
            if (Personnel<recruits) return $"Need {recruits} personnel";
            Supplies -= 35;
            Personnel-=recruits;
            ++reservedDrops;
            Transmit(blue[carrier.Id],Intent.Airlift,carrier.Position,"Airlift");
            return null;
        }

        public static int Price(Works type, float distance = 0)
        {
            var plan = Blueprint.Of(type);
            return plan.Line ? Mathf.CeilToInt(distance)*plan.Cost : plan.Cost;
        }

        public static int StaffCost(Works type) => Blueprint.Of(type).Staff;
        static float BuildRadius(Works type) => Blueprint.Of(type).Radius;

        public Group Worker(Works type, Vector2 at, Group selected = null)
        {
            var role = Blueprint.Of(type).Builder;
            Group nearest = null;
            foreach (var g in Groups)
            {
                if (g.Role != role || !CanOrder(g) || g.Busy || g.Pending || g.EnRoute) continue;
                if (selected == g) return g;
                if (nearest == null || DistanceSquared(g.Position,at) < DistanceSquared(nearest.Position,at))
                    nearest = g;
            }
            return nearest;
        }

        // Why a blueprint can't be started right now, before anyone picks a spot.
        public string BuildError(Works type, Group selected = null)
        {
            var plan = Blueprint.Of(type);
            if (Winner != 0) return "Operation closed";
            if (Worker(type,Depot,selected) == null)
                return plan.Builder == Role.Mole ? "Need an available excavator" : "Need available engineers";
            if (!plan.Line && Supplies < plan.Cost) return $"Need {plan.Cost-(int)Supplies} more supplies";
            if (plan.Line && Supplies < plan.Cost*3) return $"Need {plan.Cost*3-(int)Supplies} more supplies";
            if (Personnel < plan.Staff) return $"Need {plan.Staff-Personnel} more personnel";
            if (type == Works.ForwardBase)
            {
                int posts = forwardBases;
                foreach (var w in WorksInProgress) if (w.Type == Works.ForwardBase) ++posts;
                if (posts >= 3) return "All four FOBs commissioned";
            }
            return null;
        }

        public string CheckWork(Works type, Vector2 a, Vector2 b, Group selected=null)
        {
            var plan = Blueprint.Of(type);
            bool line = plan.Line, cut = type == Works.Trench;
            var worker=Worker(type,a,selected);
            if (worker == null) return cut ? "Need an available excavator" : "Need available engineers";
            if (!line) b = a;
            float length = (a-b).magnitude;
            if (line && (length < 3 || length > 40)) return "Choose a line between 3 and 40 m";
            if (Supplies < Price(type,length)) return $"Need {Price(type,length)-(int)Supplies} more supplies";
            if (Personnel<StaffCost(type)) return $"Needs {StaffCost(type)} personnel";
            if (type == Works.ForwardBase)
            {
                int posts = forwardBases;
                foreach (var w in WorksInProgress) if (w.Type == Works.ForwardBase) ++posts;
                if (posts >= 3) return "All four FOBs commissioned";
            }
            float pad = BuildRadius(type);
            // A new footprint must not push another idle group out of place.
            foreach (var team in blue)
            {
                if (team.Id==worker.Id || team.Safe || team.Stats.Travel==Travel.Air || (line && team.Stats.Human)) continue;
                float clearance=pad+(team.Stats.Travel==Travel.Wheel ? 1.3f : .25f);
                foreach (var p in team.People)
                    if (Battlefield.DistanceToLine(p.Position,a,b)<clearance) return team.Call+" occupies this site";
            }
            int samples = Mathf.Max(1,Mathf.CeilToInt(length));
            for (int i = 0; i <= samples; ++i)
            {
                var p = Vector2.Lerp(a,b,i/(float)samples);
                if (Inbound.Reserved(p,pad)) return "Leave the delivery road open";
                if (!Map.ClearPlot(p,pad)) return "Obstructed ground";
                foreach (var w in WorksInProgress)
                    if (Battlefield.DistanceToLine(p,w.Start,w.End) < pad + BuildRadius(w.Type) + (Blueprint.Of(w.Type).Line ? .05f : 0))
                        return "Work area reserved";
                foreach (var site in Sites)
                    if ((site.Position-p).magnitude < pad + site.Plan.Radius) return "Too close to "+site.Name;
            }
            return null;
        }

        public string Commission(Works type, Vector2 a, Vector2 b, Group selected = null, float yaw = 0)
        {
            var plan = Blueprint.Of(type);
            if (!plan.Line) b = a;
            string error = CheckWork(type,a,b,selected);
            if (error != null) return error;
            int length = Mathf.CeilToInt((a-b).magnitude);
            var job = new Assignment { Type = type, Start = a, End = b, Length = length, Paid = Price(type,length),
                Staff = StaffCost(type), Yaw = yaw };
            Supplies -= job.Paid;
            Personnel -= job.Staff;
            WorksInProgress.Add(job);
            string task = type == Works.Trench ? "Dig trench" : "Build "+plan.Name.ToLowerInvariant();
            Transmit(blue[Worker(type,a,selected).Id],Intent.Work,a,task,job);
            return null;
        }

        void CancelJob(Assignment job)
        {
            int refund = Mathf.FloorToInt(job.Paid*(1-job.Progress));
            WorksInProgress.Remove(job);
            foreach (var section in blue)
                if (section.Work == job)
                    foreach (var p in section.People)
                        if (p.Duty == Duty.Working) p.Duty = Duty.Waiting;
            Supplies += refund;
            Personnel+=job.Staff;
            Notice?.Invoke($"Work stopped / {refund} supplies, {job.Staff} personnel returned");
        }

        void AdvanceWork(Section s)
        {
            var w = s.Work;
            var leader = s.Leader;
            if (leader.Duty == Duty.SeekingShelter || leader.Duty == Duty.Resting) return;
            // Engineers learn who is inside only when they get there.
            if (w.Type == Works.Fortify && w.Building.Side < 0)
            {
                CancelJob(w);
                s.Work = null;
                s.Response = "Enemy inside "+w.Building.Name;
                outbound.Report(s,Supported(s));
                return;
            }
            float reach=(w.Reach > 0 ? w.Reach : BuildRadius(w.Type)+.9f)+1.35f;
            float Away(Vector2 p) => w.Line ? Battlefield.DistanceToLine(p,w.Start,w.End) : (p-w.Start).magnitude;
            if (w.Line && w.Type != Works.Trench) reach = 3.1f;
            if (w.Elapsed == 0 && Away(leader.Position) > reach && !leader.Walking)
            {
                CancelJob(w);
                s.Work = null;
                return;
            }
            if (w.Type == Works.Trench)
            {
                w.Elapsed += Step;
                w.Workers = 1;
                leader.Duty = Duty.Working;
                leader.Facing = (w.End-w.Start).normalized;
                leader.Position = Vector2.Lerp(w.Start,w.End,w.Elapsed/w.Length);
                leader.Velocity = leader.Facing;
                if (w.Elapsed >= w.Done+1)
                {
                    var a = Vector2.Lerp(w.Start,w.End,w.Done/(float)w.Length);
                    var b = Vector2.Lerp(w.Start,w.End,++w.Done/(float)w.Length);
                    Map.Excavate(a,b);
                }
                if (w.Done < w.Length) return;
            }
            else
            {
                w.Workers = 0;
                foreach (var p in s.People)
                {
                    if (!p.Mobile || p.Walking || p.Duty == Duty.Resting || Away(p.Position) > reach) continue;
                    ++w.Workers;
                    p.Duty = Duty.Working;
                    var target = w.Line ? Battlefield.NearestOnLine(p.Position,w.Start,w.End) : w.Start;
                    if ((target-p.Position).sqrMagnitude > .01f) p.Facing = (target-p.Position).normalized;
                }
                w.Elapsed += Step * w.Workers/s.People.Length;
                if (w.Line) w.Done = Mathf.Min(w.Length,Mathf.FloorToInt(w.Progress*w.Length));
                if (w.Progress < 1) return;
                if (w.Type == Works.Fortify)
                {
                    w.Building.Fortification = Mathf.Min(Structure.Fortified,w.Building.Fortification+1);
                    w.Building.Integrity = 1;
                }
                else Complete(w);
            }
            WorksInProgress.Remove(w);
            s.Work = null;
            foreach (var p in s.People)
            {
                if (p.Duty != Duty.Working) continue;
                p.Duty = Duty.Waiting;
                p.Velocity = Vector2.zero;
                p.Experience += 9;
            }
            s.Response = w.Type == Works.ForwardBase ? "FOB complete" :
                w.Type == Works.Fortify ? (w.Building.Fortification == Structure.Fortified ? w.Building.Name+" bunkered" : w.Building.Name+" sandbagged") :
                w.Plan.Name+" complete";
            Headquarters.LogAt(Ticks,$"{s.Call} / {s.Response}");
            outbound.Report(s,Supported(s));
        }
    }
}
