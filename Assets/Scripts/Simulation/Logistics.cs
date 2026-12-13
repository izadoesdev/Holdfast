using UnityEngine;

namespace Siltline
{
    // The access lane from the western boundary to the main yard is reserved.
    // The clock runs even while the company is waiting for its first order.
    public sealed class DeliverySchedule
    {
        public const int First = 15, Period = 45, Stores = 90, Recruits = 12;
        const int TravelTicks = 140, UnloadTicks = 60;
        readonly Vector2 gate, bay;
        int tick;
        public int Deliveries { get; private set; }
        public int Remaining => Mathf.CeilToInt((Due-tick)*Skirmish.Step);
        int Due => (First+Deliveries*Period)*20;
        public bool Visible { get; private set; }
        public bool Loaded { get; private set; }
        public Vector2 Previous { get; private set; }
        public Vector2 Position { get; private set; }
        public Freight State { get; private set; }
        public Vector2 Direction => State==Freight.Homebound ? Vector2.left : Vector2.right;
        public string Activity => State==Freight.Unloading ? "Unloading" :
            State==Freight.Homebound ? "Leaving FOB" : "Delivery to FOB";

        public DeliverySchedule(Vector2 home)
        {
            bay=home+Vector2.down*10;
            gate=new Vector2(1,bay.y);
            Previous=Position=gate;
        }

        public bool Reserved(Vector2 p,float pad) =>
            Battlefield.DistanceToLine(p,gate,bay)<pad+2.25f;

        public bool Advance()
        {
            ++tick;
            int left=Due-tick;
            Previous=Position;
            bool unload=left==0;
            if (unload) ++Deliveries;
            int since=tick-(Due-Period*20);
            Loaded=left>0;
            if (Deliveries>0 && since<=TravelTicks)
            {
                State=Freight.Homebound;
                Position=Vector2.Lerp(bay,gate,since/(float)TravelTicks);
                Visible=true;
                Loaded=false;
            }
            else if (left<=TravelTicks+UnloadTicks)
            {
                State=left>UnloadTicks ? Freight.Outbound : Freight.Unloading;
                Position=Vector2.Lerp(gate,bay,1-(left-UnloadTicks)/(float)TravelTicks);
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

    public sealed partial class Skirmish
    {
        public readonly DeliverySchedule Inbound;
        public int Personnel { get; private set; }
        public int Bases => 1+forwardBases;
        public int NetworkTier => Mathf.Min(2,forwardBases);
        public int Slots
        {
            get
            {
                int slots = 7;
                foreach (var site in Sites) slots += site.Plan.Slots;
                return slots;
            }
        }
        public int Count { get; private set; }
        public int DeploymentBase { get; private set; }
        public Vector2 Depot => BasePosition(DeploymentBase);
        public Vector2 BasePosition(int id) => id==0 ? Map.Layout.home : Sites[id-1].Position;
        public string DepotName => DeploymentBase==0 ? "FOB Alder" : Sites[DeploymentBase-1].Name;
        public bool HasRally { get; private set; }
        public Vector2 Rally { get; private set; }
        int forwardBases;
        readonly int[] serials=new int[Profile.Roster.Length];

        public bool SetRally(Vector2 position)
        {
            if (!Map.PassableGoal(position,Travel.Foot)) return false;
            Rally=Battlefield.Clamp(position);
            HasRally=true;
            return true;
        }

        public void ClearRally() => HasRally=false;

        public void SetBase(int id)
        {
            if (id<0 || id>Sites.Count || id>0 && Sites[id-1].Type!=Works.ForwardBase) return;
            DeploymentBase=id;
            ClearRally();
            Headquarters.LogAt(Ticks,"New units muster at "+DepotName);
        }

        public void CycleBase()
        {
            for (int id=DeploymentBase+1;id<=Sites.Count;++id)
                if (Sites[id-1].Type==Works.ForwardBase) { SetBase(id); return; }
            SetBase(0);
        }

        string NextCall(Role role)
        {
            string name=role switch
            {
                Role.Engineer=>"Crew", Role.Mole=>"Digger", Role.Line=>"Platoon", Role.Scout=>"Scout",
                Role.Medic=>"Medic", Role.Guard=>"Guard", Role.Warden=>"Carrier", Role.Kite=>"Drone",
                _=>"Lift"
            };
            return name+" "+(++serials[(int)role]).ToString("00");
        }

        // The finished building that trains a role, nearest the active base.
        // FOB Alder and every forward base muster the small foot teams.
        public Site Producer(Works type)
        {
            Site best = null;
            foreach (var site in Sites)
                if (site.Type == type && (best == null ||
                    (site.Position-Depot).sqrMagnitude < (best.Position-Depot).sqrMagnitude)) best = site;
            return best;
        }

        public Vector2 MusterPoint(Role role)
        {
            var type = Blueprint.Trains(role);
            return type == Works.ForwardBase ? Depot : Producer(type)?.Position ?? Depot;
        }

        public string MusterName(Role role)
        {
            var type = Blueprint.Trains(role);
            return type == Works.ForwardBase ? DepotName : Producer(type)?.Name ?? DepotName;
        }

        public string RecruitError(Role role)
        {
            var profile=Profile.Roster[(int)role];
            if (Winner!=0) return "Operation closed";
            var trains=Blueprint.Trains(role);
            if (trains!=Works.ForwardBase && Producer(trains)==null) return "Build a "+Blueprint.Of(trains).Name.ToLowerInvariant()+" first";
            if (Count+reservedDrops>=Slots) return "Build a forward base to house more units";
            if (Personnel<profile.Personnel) return $"Need {profile.Personnel-Personnel} more personnel";
            if (Supplies<profile.Cost) return $"Need {profile.Cost-(int)Supplies} more supplies";
            return null;
        }

        bool FindBay(Role role,out Vector2 at)
        {
            // Aircraft hover over the yard, so they need open sky, not a clear
            // 6 m circle of ground; that rule made drones impossible to buy at FOB Alder.
            var profile=Profile.Roster[(int)role];
            var origin=MusterPoint(role);
            bool air=profile.Travel==Travel.Air;
            float radius=air ? 1.6f : profile.Members>=10 ? 4.3f : profile.Travel==Travel.Wheel ? 3.6f : 2.54f;
            for (int i=0;i<220;i++)
            {
                float angle=i*2.39996f+.45f;
                at=origin+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(11+i*.16f);
                if (air ? !Battlefield.Inside(at,6) : !Map.ClearPlot(at,radius) || Inbound.Reserved(at,radius)) continue;
                bool available=true;
                foreach (var team in blue)
                {
                    if (team.Safe) continue;
                    float room=radius+(team.Stats.Human ? .93f : 3.2f);
                    foreach (var p in team.People)
                        if ((at-p.Position).sqrMagnitude<room*room) { available=false; break; }
                    if (!available) break;
                }
                if (available) return true;
            }
            at=origin;
            return false;
        }

        // Check and benchmark fixture: a finished building near the main yard, as
        // if the crew had built it earlier. Play always goes through Commission.
        internal Site Prebuild(Works type)
        {
            var plan = Blueprint.Of(type);
            var home = Map.Layout.home;
            for (int i = 0; i < 500; ++i)
            {
                float angle = i*2.39996f, reach = 15+i*.22f;
                var p = home+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                if (!Map.ClearPlot(p,plan.Radius) || Inbound.Reserved(p,plan.Radius)) continue;
                bool clear = true;
                foreach (var site in Sites) clear &= (site.Position-p).magnitude > plan.Radius+site.Plan.Radius;
                foreach (var team in blue)
                    foreach (var person in team.People) clear &= (person.Position-p).magnitude > plan.Radius+2;
                if (!clear) continue;
                Complete(new Assignment { Type = type, Start = p, End = p });
                return Sites[Sites.Count-1];
            }
            return null;
        }

        // A finished job changes the ground for everyone: footprints block,
        // defences stand, and production buildings open new kinds of recruits.
        internal void Complete(Assignment w)
        {
            var plan = w.Plan;
            if (plan.Line)
            {
                Map.Fence(w.Type,w.Start,w.End);
                return;
            }
            if (plan.Garrison)
            {
                Map.BlockSite(w.Start,plan.Radius*.8f,w.Type == Works.Watchtower ? 7 : 1.3f);
                Map.Structures.Add(new Structure(Map.Structures.Count,plan.Model,plan.Name+" "+Grid(w.Start),
                    w.Start,w.Yaw,plan.Radius,Map.Routes,Map.Yard));
                return;
            }
            Map.BlockSite(w.Start,plan.Radius*.9f);
            int same = 0;
            foreach (var other in Sites) if (other.Type == w.Type) ++same;
            var site = new Site { Type = w.Type, Position = w.Start, Yaw = w.Yaw,
                Name = same == 0 ? plan.Name : plan.Name+" "+(same+1) };
            Sites.Add(site);
            if (w.Type == Works.ForwardBase) Establish(site);
            else Headquarters.LogAt(Ticks,site.Name+" ready");
        }

        void Establish(Site site)
        {
            ++forwardBases;
            site.Name="FOB "+(forwardBases==1?"Birch":forwardBases==2?"Cedar":"Drift");
            site.Run=new SupplyRun(Map,site.Position);
            foreach (var member in blue)
            {
                member.Radio=NetworkTier;
                Groups[member.Id].Radio=NetworkTier;
            }
            Headquarters.LogAt(Ticks,site.Name+" online. Company: "+RadioName(NetworkTier));
        }

        void ReceiveDeliveries()
        {
            if (Inbound.Advance())
            {
                Supplies+=DeliverySchedule.Stores;
                Personnel+=DeliverySchedule.Recruits;
                Headquarters.LogAt(Ticks,$"FOB Alder  +{DeliverySchedule.Stores} supplies  +{DeliverySchedule.Recruits} personnel");
            }
            foreach (var site in Sites)
            {
                if (site.Run==null) continue;
                var old=site.Run.State;
                int shipment=site.Run.Tick(Map);
                if (shipment>0)
                {
                    Supplies+=shipment;
                    Headquarters.LogAt(Ticks,$"{site.Name}  +{shipment} supplies");
                }
                if (site.Run.State==Freight.Blocked && old!=Freight.Blocked)
                    Headquarters.LogAt(Ticks,site.Name+" road interrupted",true);
            }
        }
    }
}
