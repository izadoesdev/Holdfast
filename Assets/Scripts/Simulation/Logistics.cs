using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Trucks drive in from the side's own map edge to its main yard. The lane
    // from the edge to the yard is kept clear. The clock runs from the start.
    public sealed class DeliverySchedule
    {
        public const int First = 15, Period = 45, Stores = 90, Recruits = 12;
        const int TravelTicks = 140, UnloadTicks = 60;
        readonly Vector2 gate, bay;
        int tick, due=First*20, last=-10000;
        public int Fleet { get; internal set; }=1;
        public int Interval => Fleet switch { 1=>Period,2=>36,3=>31,_=>28 };
        public int Truck => (State==Freight.Homebound?Deliveries-1:Deliveries)%Fleet+1;
        public int Deliveries { get; private set; }
        public int Remaining => Mathf.CeilToInt((Due-tick)*Skirmish.Step);
        internal int UnloadLeft => Due-tick;
        internal float UnloadProgress(float fraction) => Mathf.Clamp01(1-(UnloadLeft-fraction)/UnloadTicks);
        // Adding a truck shortens the next cycle. This load keeps its
        // original due date, including while the main yard is offline.
        internal float CycleProgress => Mathf.InverseLerp(Deliveries==0 ? 0 : last,Due,tick);
        int Due => due;
        public bool Visible { get; private set; }
        public bool Loaded { get; private set; }
        public Vector2 Previous { get; private set; }
        public Vector2 Position { get; private set; }
        public float Speed => Vector2.Distance(Previous,Position)/Skirmish.Step;
        public Freight State { get; private set; }
        public Vector2 Direction
        {
            get
            {
                var approach=(bay-gate).normalized;
                if (State==Freight.Homebound) return -approach;
                if (State!=Freight.Unloading) return approach;
                // Finish the half turn early so the rendered heading can settle.
                float elapsed=UnloadTicks-(Due-tick);
                float angle=Mathf.SmoothStep(0,Mathf.PI,elapsed/(UnloadTicks*.8f));
                return approach*Mathf.Cos(angle)+Vector2.Perpendicular(approach)*Mathf.Sin(angle);
            }
        }
        public string Activity => State==Freight.Unloading ? "Unloading" :
            State==Freight.Homebound ? "Leaving FOB" : "Delivery to FOB";

        public DeliverySchedule(Vector2 home,int side = 1)
        {
            // Both districts have a straight freight spur on the near end of
            // each starting plateau. Follow it all the way to the unloading bay.
            bool south=home.y<Battlefield.Height*.5f;
            float edge=side>0 ? 1 : Battlefield.Width-1;
            float end=south ? 1 : Battlefield.Height-1;
            if (Mathf.Abs(edge-home.x)<Mathf.Abs(end-home.y))
            {
                bay=home+Vector2.down*10;
                gate=new Vector2(edge,bay.y);
            }
            else
            {
                bay=home+new Vector2(-10*side,south ? -13 : 13);
                gate=new Vector2(bay.x,end);
            }
            Previous=Position=gate;
        }

        public bool Reserved(Vector2 p,float pad) =>
            Battlefield.DistanceToLine(p,gate,bay)<pad+2.25f;

        // Integrate a trapezoidal speed curve, normalized to exactly one leg.
        static float TravelProgress(int elapsed)
        {
            const float ramp=TravelTicks*.25f;
            const float area=TravelTicks-ramp;
            if (elapsed>=TravelTicks) return 1;
            if (elapsed<ramp) return elapsed*elapsed/(2*ramp*area);
            int remaining=TravelTicks-elapsed;
            if (remaining<ramp) return 1-remaining*remaining/(2*ramp*area);
            return (elapsed-ramp*.5f)/area;
        }

        public bool Advance()
        {
            ++tick;
            int left=Due-tick;
            Previous=Position;
            bool unload=left==0;
            if (unload)
            {
                ++Deliveries;
                last=tick;
                due+=Interval*20;
            }
            int since=tick-last;
            Loaded=left>0;
            if (Deliveries>0 && since<=TravelTicks)
            {
                State=Freight.Homebound;
                Position=Vector2.Lerp(bay,gate,TravelProgress(since));
                Visible=true;
                Loaded=false;
            }
            else if (left<=TravelTicks+UnloadTicks)
            {
                State=left>UnloadTicks ? Freight.Outbound : Freight.Unloading;
                Position=Vector2.Lerp(gate,bay,TravelProgress(TravelTicks+UnloadTicks-left));
                Visible=true;
            }
            else
            {
                State=Freight.Loading;
                Visible=false;
                Previous=Position=gate;
            }
            return unload;
        }
    }

    // One side's stock, buildings and works: the company's and the resident
    // force's are kept apart and neither reads the other's. Sites[0] is the main
    // FOB; it stays open throughout Town Control.
    public sealed class Force
    {
        public readonly int Side;
        public readonly Vector2 Yard;
        public readonly DeliverySchedule Inbound;
        public readonly List<Site> Sites = new List<Site>();
        public readonly List<Assignment> Works = new List<Assignment>();
        public readonly List<Production> Queue = new List<Production>();
        public float Supplies = 100;
        public int Personnel, Count, Reserved, DeploymentBase, Built;
        // Every unit ever raised, for roster numbers that stay unique after losses.
        internal int Enlisted;
        public bool HasRally;
        public Vector2 Rally;
        internal readonly int[] Serials = new int[Profile.Roster.Length];

        public Force(int side,Vector2 yard,string name,float yaw)
        {
            Side = side;
            Yard = yard;
            Inbound = new DeliverySchedule(yard,side);
            // Both sides know where the other's main FOB stands; later buildings
            // have to be found.
            Sites.Add(new Site { Type = Siltline.Works.ForwardBase, Side = side, Position = yard, Yaw = yaw, Name = name, Seen = true });
        }

        public int Bases
        {
            get
            {
                int n = 0;
                foreach (var s in Sites) if (s.Type == Siltline.Works.ForwardBase && !s.Lost) ++n;
                return n;
            }
        }

        public int Slots
        {
            get
            {
                int slots = 4;
                foreach (var s in Sites) if (!s.Lost) slots += s.Plan.Slots;
                return slots;
            }
        }

        // Each forward base the side builds improves its radios, up to data link.
        public int NetworkTier => Mathf.Min(2,Built);

        public Site Depot
        {
            get
            {
                var depot = Sites[Mathf.Clamp(DeploymentBase,0,Sites.Count-1)];
                if (depot.Type == Siltline.Works.ForwardBase && !depot.Lost) return depot;
                foreach (var s in Sites) if (s.Type == Siltline.Works.ForwardBase && !s.Lost) return s;
                return Sites[0];
            }
        }

        // The finished building that trains a role, nearest the active base.
        public Site Producer(Works type)
        {
            Site best = null;
            var from = Depot.Position;
            foreach (var site in Sites)
                if (site.Type == type && !site.Lost && (best == null ||
                    (site.Position-from).sqrMagnitude < (best.Position-from).sqrMagnitude)) best = site;
            return best;
        }

        // Explicit muster orders pick the FOB. Specialist buildings share
        // work: choose the shortest backlog, using distance to break ties.
        internal Site ProductionSite(Works type,out int depth)
        {
            var depot=Depot;
            Site best=null;
            int soonest=int.MaxValue;
            depth=0;
            foreach (var site in Sites)
            {
                if (site.Type!=type || site.Lost || (type==Siltline.Works.ForwardBase && site!=depot)) continue;
                int time=0,n=0;
                foreach (var item in Queue)
                {
                    if (item.Source!=site) continue;
                    ++n;
                    time+=item.Left==0?100000:item.Left;
                }
                if (n>=Production.QueueLimit) time=int.MaxValue;
                if (best!=null && (time>soonest || (time==soonest &&
                    (site.Position-depot.Position).sqrMagnitude>=(best.Position-depot.Position).sqrMagnitude))) continue;
                best=site;
                soonest=time;
                depth=n;
            }
            return best;
        }
    }

    public sealed partial class Skirmish
    {
        public readonly Force Company, Rival;
        public DeliverySchedule Inbound => Company.Inbound;
        public float Supplies => Company.Supplies;
        public int Personnel => Company.Personnel;
        public int Count => Company.Count;
        public int Slots => Company.Slots;
        public int Bases => Company.Bases;
        public int NetworkTier => Company.NetworkTier;
        public List<Site> Sites => Company.Sites;
        public List<Assignment> WorksInProgress => Company.Works;
        public int DeploymentBase => Company.DeploymentBase;
        public Vector2 Depot => Company.Depot.Position;
        public string DepotName => Company.Depot.Name;
        public Vector2 BasePosition(int id) => Company.Sites[Mathf.Clamp(id,0,Company.Sites.Count-1)].Position;
        // Only the main yard is local. Selecting a different muster point
        // doesn't turn its most recent stock report into a live count.
        internal int ReportedStores(Site site) => site==Sites[0] ? site.Ammo : site.Reported;

        // A captured enemy FOB can be retaken out of sight. Keep the map,
        // objective and field model on the same report until a new one arrives.
        internal bool ReportedTaken(int index)
        {
            var site=Rival.Sites[index];
            return site.Seen && (site.Type==Works.ForwardBase ? !Headquarters.KnownBases.ContainsKey(index) : site.Lost);
        }

        public bool HasRally => Company.HasRally;
        public Vector2 Rally => Company.Rally;
        Force Of(int side) => side > 0 ? Company : Rival;
        internal List<Section> Teams(int side) => side > 0 ? blue : red;
        CommandPost Desk(int side) => side > 0 ? Headquarters : ResidentDesk;

        public bool SetRally(Vector2 position)
        {
            if (!Map.PassableGoal(position,Travel.Foot)) return false;
            Company.Rally=Battlefield.Clamp(position);
            Company.HasRally=true;
            return true;
        }

        public void ClearRally() => Company.HasRally=false;

        public void SetBase(int id)
        {
            if (id<0 || id>=Sites.Count || Sites[id].Type!=Works.ForwardBase || Sites[id].Lost) return;
            Company.DeploymentBase=id;
            ClearRally();
            Headquarters.LogAt(Ticks,"New units muster at "+DepotName);
        }

        public void CycleBase()
        {
            for (int step=1;step<=Sites.Count;++step)
            {
                int id=(DeploymentBase+step)%Sites.Count;
                if (Sites[id].Type==Works.ForwardBase && !Sites[id].Lost) { SetBase(id); return; }
            }
        }

        internal bool MobileRelay(Section s)
        {
            foreach (var vehicle in vehicles)
                if (vehicle.Team.Side==s.Side && vehicle.Team.Role==Role.AFV && vehicle.Mobile &&
                    !vehicle.Team.Safe && !vehicle.Team.Isolated && (vehicle.Position-s.Position).sqrMagnitude<35*35)
                    return true;
            return false;
        }

        string NextCall(Force f,Role role)
        {
            string name=role switch
            {
                Role.Drone=>"Drone", Role.AntiArmor=>"AT",
                Role.Tank=>"Tank", Role.IFV=>"IFV", Role.AFV=>"AFV",
                Role.Engineer=>f.Side>0?"Crew":"Sappers", Role.Mole=>f.Side>0?"Digger":"Dozer",
                Role.Line=>f.Side>0?"Squad":"Rifles", Role.Scout=>f.Side>0?"Scout":"Pathfinders",
                Role.Sniper=>"Sniper", Role.Specialist=>"Specialists", Role.Mortar=>"Mortar",
                Role.Medic=>f.Side>0?"Medic":"Aid", Role.Guard=>"Gunners",
                Role.Warden=>f.Side>0?"Carrier":"Armour",
                Role.Hauler=>"Freight",Role.Ambulance=>"Ambulance",Role.Workshop=>"Workshop",
                _=>throw new System.ArgumentOutOfRangeException(nameof(role))
            };
            return name+" "+(++f.Serials[(int)role]).ToString("00");
        }

        public Site Producer(Works type) => Company.Producer(type);
        public Vector2 MusterPoint(Role role) => MusterPoint(Company,role);
        public string MusterName(Role role) => MusterName(Company,role);

        static Site MusterSite(Force f,Role role) => f.ProductionSite(Blueprint.Trains(role),out _) ?? f.Depot;
        static Vector2 MusterPoint(Force f,Role role) => MusterSite(f,role).Position;
        static string MusterName(Force f,Role role) => MusterSite(f,role).Name;

        internal bool FindBay(Force f,Role role,out Vector2 at)
        {
            var profile=Profile.Roster[(int)role];
            var origin=MusterPoint(f,role);
            float radius=profile.Members>=6 ? 4.3f : profile.Travel==Travel.Wheel ? 3.6f : 2.54f;
            for (int i=0;i<220;i++)
            {
                float angle=i*2.39996f+.45f;
                at=origin+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(11+i*.16f);
                if (!Map.ClearPlot(at,radius) || f.Inbound.Reserved(at,radius)) continue;
                bool available=true;
                foreach (var team in Teams(f.Side))
                {
                    if (team.Safe || (!team.Stats.Human && !team.Leader.Mobile)) continue;
                    float room=radius+(team.Stats.Human ? .93f : 3.2f);
                    foreach (var p in team.People)
                        if ((at-p.Position).sqrMagnitude<room*room) { available=false; break; }
                    if (!available) break;
                }
                if (available && !Underfoot(f,at,radius)) return true;
            }
            at=origin;
            return false;
        }

        // Open ground for a building near a point, the way a player would pick it:
        // the nearest spot, facing the given yaw, where it fits and nothing is planned.
        internal Vector2? FindSite(Force f,Works type,Vector2 near,float yaw,float from = 10,bool requireApron=false)
        {
            float edge = Blueprint.Of(type).Radius+1;
            // Automatic builders should leave a usable front. Manual placement
            // stays unrestricted; a blocked order waits for clearance as usual.
            Role? role=type switch
            {
                Works.MotorPool => Role.Hauler, Works.Barracks => Role.Line,
                Works.FieldSchool => Role.Specialist, Works.Lookout => Role.Sniper,
                Works.ForwardBase => Role.Engineer, _ => null
            };
            var probe=role.HasValue ? new Production { Role=role.Value, Source=new Site { Type=type,Yaw=yaw } } : null;
            var truck=new Production { Role=Role.Hauler };
            for (int i = 0; i < 700; ++i)
            {
                float angle = i*2.39996f, reach = from+i*.2f;
                var p = near+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                // Most points of a crowded spiral fail on the ground at their
                // middle: test that first, not a whole footprint at each.
                if (!Battlefield.Inside(p,edge) || !Map.Routes.Free(p,Travel.Foot) || Map.Shore(p) < 1.48f) continue;
                // Automatic siting favors open plots. A player's explicit plan
                // can instead ask the crew to clear a wooded footprint.
                if (Placement(f,type,p,yaw,clearGrowth:false)!=null) continue;
                // A later building must not close the exit that made an
                // earlier motor pool usable. Protect its actual swept lane,
                // including the departure point where the vehicle parks.
                bool obstructs=false;
                foreach (var site in f.Sites)
                {
                    if (site.Lost || site.Type!=Works.MotorPool) continue;
                    truck.Source=site;
                    var start=truck.Start(0);
                    if (!TryExit(f,truck,out var lane)) lane=truck.Front*10;
                    if (Battlefield.DistanceToLine(p,start,start+lane)<Blueprint.Of(type).Radius+3.2f)
                    { obstructs=true; break; }
                }
                if (obstructs) continue;
                if (probe!=null)
                {
                    // Don't push a crew onto the exit when the building
                    // becomes solid. BlockRect measures from cell centres.
                    var plan=probe.Source.Plan;
                    foreach (var member in people)
                    {
                        if (member.Team.Side!=f.Side || !member.Mobile || member.Inside || member.Team.Safe) continue;
                        var cell=new Vector2((int)member.Position.x+.5f,(int)member.Position.y+.5f);
                        if (!InRect(cell,p,yaw,plan.Width,plan.Depth,member.Team.Stats.Human ? .75f : 1.9f)) continue;
                        obstructs=true;
                        break;
                    }
                    if (obstructs) continue;
                    probe.Source.Position=p;
                    // Only prebuilt yards need three parking lanes. During
                    // play return the first usable site without scanning the
                    // entire district for a preferred orientation.
                    if (!TryExit(f,probe,out _,requireApron?0:-1)) continue;
                    if (requireApron && (!TryExit(f,probe,out _,5) || !TryExit(f,probe,out _,6))) continue;
                }
                return p;
            }
            return null;
        }

        // Check and benchmark fixture: a finished building near the main yard, as
        // if the crew had built it earlier. Play always goes through Commission.
        internal Site Prebuild(Works type) => Prebuild(Company,type);

        internal Site Prebuild(Force f,Works type)
        {
            float yaw = f.Side > 0 ? 0 : 180;
            Vector2? spot=null;
            if (type==Works.MotorPool)
            {
                // A prebuilt yard has no player-specified orientation. Face
                // it into clear ground before settling for a single lane.
                for (int turn=0;turn<4 && !spot.HasValue;turn++)
                {
                    spot=FindSite(f,type,f.Yard,yaw,16,requireApron:true);
                    if (!spot.HasValue) yaw=(yaw+90)%360;
                }
            }
            spot??=FindSite(f,type,f.Yard,yaw,16);
            if (!spot.HasValue) return null;
            var job=new Assignment { Type = type, Side = f.Side, Start = spot.Value, End = spot.Value, Yaw = yaw };
            Map.ClearGrowth(job,Ticks);
            Complete(job);
            return f.Sites[f.Sites.Count-1];
        }

        // A finished job changes the ground for everyone: footprints block,
        // defences stand, and production buildings open new kinds of recruits.
        internal void Complete(Assignment w)
        {
            var plan = w.Plan;
            var f = Of(w.Side);
            if (plan.Line)
            {
                for (int i = 1; i < w.Path.Count; ++i) Map.Fence(w.Type,w.Path[i-1],w.Path[i],w.Side);
                StepOff(w);
                return;
            }
            if (plan.Garrison)
            {
                Map.BlockRect(w.Start,w.Yaw,plan.Width-.5f,plan.Depth-.5f,w.Type == Works.Watchtower ? 7 : 1.3f);
                var held=new Structure(Map.Structures.Count,plan.Model,plan.Name+" "+Grid(w.Start),
                    w.Start,w.Yaw,plan.Radius,Map.Routes,w.Side > 0 ? Map.Yard : Map.Opposite) { BuiltBy=f.Side };
                Map.Structures.Add(held);
                StepOff(w);
                if (w.Type!=Works.Outpost)
                {
                    Map.TrenchHubs.Add(new TrenchHub(plan,w.Start,w.Yaw,f.Side,host:held));
                    return;
                }
                int posts=0;
                foreach (var other in f.Sites) if (other.Type==Works.Outpost) ++posts;
                // Headquarters knows a new outpost starts empty.
                var post=new Site { Type=Works.Outpost, Side=w.Side, Position=w.Start, Yaw=w.Yaw, Host=held,
                    Name="Outpost "+(posts+1), Reported=0, ReportedAt=Ticks };
                held.Service=post;
                f.Sites.Add(post);
                Map.TrenchHubs.Add(new TrenchHub(plan,w.Start,w.Yaw,f.Side,post,held));
                Link(f);
                Desk(f.Side).LogAt(Ticks,post.Name+" ready / post units to it");
                return;
            }
            if (!w.Conversion)
            {
                Map.BlockRect(w.Start,w.Yaw,plan.Width,plan.Depth,3.3f);
                StepOff(w);
            }
            int same = 0;
            foreach (var other in f.Sites) if (other.Type == w.Type) ++same;
            var site = new Site { Type = w.Type, Side = w.Side, Position = w.Start, Yaw = w.Yaw,
                Name = same == 0 ? plan.Name : plan.Name+" "+(same+1) };
            if (w.Conversion)
            {
                site.Name=plan.Service+" "+Grid(w.Start);
                site.Host=w.Building;
                w.Building.Service=site;
            }
            if (w.Type==Works.Depot) site.Run=new SupplyRun(Map,site.Position,f.Yard);
            if (site.Node) { site.Reported=0; site.ReportedAt=Ticks; }
            f.Sites.Add(site);
            if (!w.Conversion) Map.TrenchHubs.Add(new TrenchHub(plan,w.Start,w.Yaw,f.Side,site));
            Link(f);
            if (w.Type == Works.ForwardBase) Establish(f,site);
            else Desk(f.Side).LogAt(Ticks,site.Name+" ready");
        }

        // Anyone left on ground that has just been built over or dug out steps
        // off it to the nearest open ground, so nobody is walled in.
        // Keep casualties accessible, but cosmetic vehicle remains never move.
        void StepOff(Assignment w)
        {
            float margin = (w.Line ? w.Plan.Width*.5f : 0)+2.5f;
            foreach (var p in people)
            {
                if (p.Inside || p.Team.Safe || (!p.Team.Stats.Human && !p.Mobile) || w.Away(p.Position) > margin) continue;
                var travel = p.Team.Stats.Travel;
                if (Map.Routes.Free(p.Position,travel)) continue;
                if (!Map.Routes.Nearest(p.Position,travel,out var free,8)) continue;
                p.Position = p.Previous = free;
                if (p.Mobile && p.Walking) p.Accept(Map,p.Goal,p.LastOrder);
            }
        }

        void Establish(Force f,Site site)
        {
            ++f.Built;
            string[] names = f.Side > 0 ? new[]{ "Birch","Cedar","Drift","Elm","Fern" } : new[]{ "Briar","Gorse","Heath","Ivy","Juniper" };
            site.Name = "FOB "+names[Mathf.Min(f.Built-1,names.Length-1)];
            site.Run = new SupplyRun(Map,site.Position,f.Yard);
            foreach (var member in Teams(f.Side))
            {
                member.Radio = f.NetworkTier;
                Desk(f.Side).Units[member.Id].Radio = f.NetworkTier;
            }
            Desk(f.Side).LogAt(Ticks,site.Name+" online. Radios: "+RadioName(f.NetworkTier));
        }

        // Forward routes participate in world events. The edge delivery clock
        // is separate and has no simulated driver or cargo to lose.
        void DamageFreight(Vector2 at)
        {
            foreach (var f in sides)
                foreach (var post in f.Sites)
                    if (post.Type==Works.Outpost && !post.Lost && DistanceSquared(at,post.Position)<10*10) Jam(post,45);
            foreach (var f in sides)
            foreach (var site in f.Sites)
            {
                var run=site.Run;
                if (run==null || site.Lost || run.Wrecked || DistanceSquared(at,run.Position)>=4.5f*4.5f ||
                    !Map.ClearView(at,1.5f,run.Position,1.5f)) continue;
                int cargo=run.Cargo;
                run.Lose(Ticks);
                string loss=cargo>0 ? $"truck and {cargo} ammo lost" : "truck lost";
                Desk(f.Side).LogAt(Ticks,$"{site.Name} / {loss} / replacement in {SupplyRun.ReplacementTicks/20}s",true);
            }
        }

        void ReceiveDeliveries(Force f)
        {
            var desk = Desk(f.Side);
            if (!f.Sites[0].Lost && f.Inbound.Advance())
            {
                f.Supplies+=DeliverySchedule.Stores;
                f.Personnel+=DeliverySchedule.Recruits;
                f.Sites[0].Ammo=Mathf.Min(2400,f.Sites[0].Ammo+360);
                desk.LogAt(Ticks,$"{f.Sites[0].Name}  +90 supplies  +12 personnel  /  ammo stocked");
            }
            SupplyTrucks(f);
            Produce(f);
            if (Ticks%10==0)
            {
                Distribute(f);
                Replacements(f);
            }
        }

        // Any building falls to whoever stands in it unopposed for twenty seconds,
        // and is taken back the same way. In Town Control the two starting
        // yards are permanent so neither side can lose its only source of recruits.
        void Bastions()
        {
            if (Ticks%20 != 0) return;
            foreach (var f in sides)
                foreach (var site in f.Sites)
                {
                    if (Rules.Towns && site==f.Sites[0]) continue;
                    if (site.Host!=null && site.Host.Collapsed) continue;
                    float reach = Mathf.Max(11,site.Plan.Yard+4), guard = reach+5;
                    int defenders = 0, attackers = 0;
                    foreach (var p in people)
                    {
                        if (!p.Mobile || p.Team.Safe || p.Team.Isolated || !p.Team.Stats.Human) continue;
                        float d = (p.Position-site.Position).sqrMagnitude;
                        if (p.Team.Side == f.Side) { if (d < (site.Lost ? reach*reach : guard*guard)) ++defenders; }
                        else if (d < (site.Lost ? guard*guard : reach*reach)) ++attackers;
                    }
                    float before = site.Capture;
                    if (site.Lost)
                    {
                        // Retaking counts the capture back down to nothing.
                        site.Capture = defenders > 0 && attackers == 0 ? site.Capture-1f/20 : Mathf.Min(1,site.Capture+.05f);
                        if (site.Capture > 0) continue;
                        site.Capture = 0;
                        site.Lost = false;
                        Desk(f.Side).LogAt(Ticks,site.Name+" retaken",true);
                        // A retake is unopposed. The other command post keeps
                        // its previous report until somebody visits again.
                        continue;
                    }
                    site.Capture = attackers > 0 && defenders == 0 ? site.Capture+1f/20 :
                        Mathf.Max(0,site.Capture-(defenders > 0 ? .1f : .05f));
                    if (before == 0 && site.Capture > 0)
                        Desk(f.Side).LogAt(Ticks,site.Name+" is being overrun",true);
                    if (site.Capture < 1) continue;
                    site.Capture = 1;
                    site.Lost = true;
                    if (site.Type==Works.ForwardBase) Desk(-f.Side).BaseReport(f.Sites.IndexOf(site),site.Position,false,Ticks);
                    Desk(f.Side).LogAt(Ticks,site.Name+" lost",true);
                    Desk(-f.Side).LogAt(Ticks,site.Name+" taken",true);
                }
        }
    }
}
