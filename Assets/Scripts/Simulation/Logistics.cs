using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Trucks drive in from the side's own map edge to its main yard. The lane
    // from the edge to the yard is kept clear. The clock runs from the start.
    public sealed class DeliverySchedule
    {
        public const int First = 15, Period = 45, Stores = 120, Recruits = 3, StoresPerSeat = 10;
        public static int FirstRecruits => Profile.Roster[(int)Role.Line].Personnel;
        public static int Reserve => 2*FirstRecruits;
        // Pack supplies into spare seats. Spending or refunds cannot change a truck already on the road.
        internal int TripRecruits { get; private set; }
        internal int RecruitsDue(Force force) => Visible && Loaded ? TripRecruits :
            Deliveries==0 ? FirstRecruits : Mathf.Clamp(Reserve-(force?.ReserveUsed ?? 0),0,Recruits);
        internal static int SuppliesFor(int recruits) => Stores+Mathf.Max(0,Recruits-recruits)*StoresPerSeat;
        // Allow four more seconds on either leg for the road beyond the
        // boundary. Even the shortest fleet cycle leaves the lane empty.
        internal const int TravelTicks = VehicleLibrary.DeliveryTravelTicks, UnloadTicks = VehicleLibrary.DeliveryUnloadTicks;
        readonly Vector2 gate, bay, approach, terminus, laneCenter, laneHalf;
        internal Vector2 Approach => approach;
        int tick, due=First*20, last=-10000;
        internal const int FleetLimit=8;
        public int Fleet { get; internal set; }=1;
        internal bool FleetFull => Fleet>=FleetLimit;
        // Leave at least one second between the returning cab and the next load.
        static int IntervalFor(int fleet) => fleet switch { 1=>Period,2=>36,_=>34-Mathf.Min(fleet,FleetLimit) };
        public int Interval => IntervalFor(Fleet);
        internal int UpgradedInterval => IntervalFor(Fleet+1);
        // Fleet upgrades affect the next dispatch, never the rig already on the road.
        int tripTruck;
        public int Truck => Visible ? tripTruck : Deliveries%Fleet+1;
        public int Deliveries { get; private set; }
        internal bool Blocked { get; private set; }
        public int Remaining => Mathf.CeilToInt((Due-tick)*Skirmish.Step);
        internal int UnloadLeft => Due-tick;
        // Match the cab's previous-to-current tick interpolation. A stopped
        // schedule has no fractional travel, even while the battle continues.
        internal float TripTick(float fraction) => TravelTicks+UnloadTicks+
            (State==Freight.Homebound ? tick-last : -UnloadLeft)+(Blocked ? 0 : fraction-1);
        internal float UnloadProgress(float fraction) => Mathf.Clamp01((TripTick(fraction)-TravelTicks)/UnloadTicks);
        // Adding a truck shortens the next cycle. This load keeps its
        // original due date, including while the main yard is offline.
        internal float CycleProgress => Mathf.InverseLerp(Deliveries==0 ? 0 : last,Due,tick);
        int Due => due;
        public bool Visible { get; private set; }
        public bool OnMap => Visible && size.Inside(Position);
        public bool Loaded { get; private set; }
        public Vector2 Previous { get; private set; }
        public Vector2 Position { get; private set; }
        public float Speed => Vector2.Distance(Previous,Position)/Skirmish.Step;
        public Freight State { get; private set; }
        // The reserved spur is a single straight lane. Keep the cab facing
        // the yard during transfer and reverse out along the same tyre marks.
        public Vector2 Direction => approach;
        public string Activity => State==Freight.Unloading ? "Unloading" :
            State==Freight.Homebound ? "Leaving FOB" : "Delivery to FOB";

        readonly FieldSize size;

        public DeliverySchedule(Vector2 home,int side=1,FieldSize size=default)
        {
            this.size=size;
            // Follow the freight spur from the nearer edge to the unloading bay.
            bool south=home.y<size.Height*.5f;
            float edge=side>0 ? 1 : size.Width-1;
            float end=south ? 1 : size.Height-1;
            if (Mathf.Abs(edge-home.x)<Mathf.Abs(end-home.y))
            {
                bay=home+Vector2.down*10;
                gate=new Vector2(edge,bay.y);
            }
            else
            {
                bay=home+new Vector2(-10*System.Math.Sign(side),south ? -13 : 13);
                gate=new Vector2(bay.x,end);
            }
            approach=(bay-gate).normalized;
            laneCenter=(gate+bay)*.5f;
            laneHalf=Routes.Sweep(Role.Hauler,approach,bay-gate);
            // The whole vehicle, including its rear overhang, starts and
            // finishes behind the mist. Reservation stays on the playable road.
            terminus=gate-approach*(Battlefield.Border+8);
            Previous=Position=terminus;
        }

        public bool Reserved(Vector2 p,float pad)
        {
            // The delivery spur always runs along one map axis.
            float across=gate.x==bay.x ? p.x-gate.x : p.y-gate.y;
            return Mathf.Abs(across)<=pad+2.25f && Battlefield.DistanceToLine(p,gate,bay)<pad+2.25f;
        }

        internal bool Reserved(Vector2 center,Vector2 axis,Vector2 half) =>
            Routes.Gap(laneHalf,approach,half,axis,laneCenter-center)<=0;

        // Integrate smoothstep on the two ramps. Each still covers half
        // the cruise distance in that time, preserving the delivery schedule.
        static float TravelProgress(int elapsed)
        {
            const float ramp=TravelTicks*.25f;
            const float area=TravelTicks-ramp;
            if (elapsed>=TravelTicks) return 1;
            int edge=Mathf.Min(elapsed,TravelTicks-elapsed);
            if (edge>=ramp) return (elapsed-ramp*.5f)/area;
            float t=edge/ramp;
            float covered=ramp*t*t*t*(1-.5f*t)/area;
            return elapsed<ramp ? covered : 1-covered;
        }

        public bool Advance() => Advance(null);

        internal bool Advance(Skirmish game,bool offline=false,Force force=null)
        {
            Previous=Position;
            if (offline) { Blocked=true; return false; }
            int left=Due-(tick+1), since=tick+1-last;
            bool unload=left==0;
            bool leaving=unload || Deliveries>0 && since<=TravelTicks;
            bool visible=leaving || left<=TravelTicks+UnloadTicks;
            var next=leaving ? Vector2.Lerp(bay,terminus,TravelProgress(unload ? 0 : since)) :
                visible ? Vector2.Lerp(terminus,bay,TravelProgress(TravelTicks+UnloadTicks-left)) : terminus;
            // Hold the schedule as well as the cab. No credit while blocked,
            // and no jump ahead to catch up when the spur opens again.
            // Brake clear of a pivoting bumper. After a stop let a full
            // vehicle swing across the lane before resuming the fixed trip.
            if (visible && game!=null)
            {
                var clearTo=Vector2.MoveTowards(next,leaving ? terminus : bay,Blocked ? 2*Routes.WreckSize(Role.Hauler).x : .6f);
                Blocked=game.HullBlocked(Role.Hauler,Position,clearTo,approach,delivery:this);
                if (Blocked) return false;
            }
            else Blocked=false;

            ++tick;
            if (unload)
            {
                ++Deliveries;
                last=tick;
                due+=Interval*20;
            }
            Position=next;
            if (visible && !Visible)
            {
                tripTruck=Truck;
                // Count outstanding reservations only when the truck actually leaves.
                TripRecruits=RecruitsDue(force);
            }
            Visible=visible;
            Loaded=!leaving && left>0;
            State=leaving ? Freight.Homebound : !visible ? Freight.Loading :
                left>UnloadTicks ? Freight.Outbound : Freight.Unloading;
            return unload;
        }
    }

    // One side's stock, buildings and works: the company's and the resident
    // force's are kept apart and neither reads the other's. Sites[0] is the main
    // FOB. Objective modes keep the starting yards open.
    public sealed partial class Force
    {
        public readonly int Side;
        public readonly Faction Faction;
        public readonly Vector2 Yard;
        public readonly bool OpenCountry;
        internal readonly FieldSize Size;
        public bool FreeTowns => Faction==Faction.FreeTowns;
        internal Role LightTransport => FreeTowns ? Role.Warden : Role.AFV;
        internal bool Offers(Role role) => (uint)role<Profile.Roster.Length && !Profile.Retired(role) &&
            (!Profile.Roster[(int)role].MountedGun || role==LightTransport) &&
            (!Profile.Battery(role) || Profile.BatteryFaction(role)==Faction ||
             Faction==Faction.China && role is Role.Badger or Role.Sokol);
        internal bool Offers(Profile model) => model==Profile.FieldBus ? FreeTowns : model!=Profile.Runner && Offers(model.Family);
        internal string UnitName(Profile unit) => unit.OrderName(Faction);
        public readonly DeliverySchedule Inbound;
        public readonly List<Site> Sites = new List<Site>();
        // A delayed cancellation must never consume the next item in the same slot.
        internal int LastTicket;
        internal void AddWork(Assignment job)
        {
            job.Ticket=++LastTicket;
            Works.Add(job);
        }

        internal Assignment WorkByTicket(int ticket)
        {
            foreach (var job in Works)
                if (job.Ticket==ticket) return job;
            return null;
        }

        public readonly List<Assignment> Works = new List<Assignment>();
        public readonly List<Production> Queue = new List<Production>();
        public float Supplies = 100;
        public int Personnel, Count, Reserved, DeploymentBase, Built;
        // Every unit ever raised, for roster numbers that stay unique after losses.
        internal int Enlisted;
        public bool HasRally;
        public Vector2 Rally;
        internal readonly int[] Serials = new int[Profile.Roster.Length];

        public Force(int side,Vector2 yard,string name,float yaw,bool openCountry=false,Faction? faction=null,FieldSize size=default)
        {
            Side = side;
            Faction = faction ?? (side>0 ? Faction.Union : Faction.Frontier);
            Yard = yard;
            OpenCountry = openCountry;
            Size=size;
            Inbound = new DeliverySchedule(yard,side,size);
            // Both sides know where the other's main FOB stands; later buildings
            // have to be found.
            Sites.Add(new Site { MainYard = true, Type = Siltline.Works.ForwardBase, Side = side, Position = yard, Yaw = yaw, Name = name, Seen = true });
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

        public int SiteSlots(Works type) => Blueprint.Of(type).Slots+
            (type==Siltline.Works.Depot && Faction==Faction.Union ? 1 : 0);

        public int UnitCost(Role role) => Profile.Roster[(int)role].Cost;
        // Refundable staff still occupy the reserve until deployment or completion.
        internal int ReserveUsed
        {
            get
            {
                int held=Personnel;
                foreach (var order in Queue) held+=order.Staff;
                foreach (var job in Works) held+=job.Staff;
                return held;
            }
        }
        public int NextRecruits => Inbound.RecruitsDue(this);
        public int NextSupplies => DeliverySchedule.SuppliesFor(NextRecruits);

        internal int ResupplyReach => 20;
        internal int TruckReach => 15;
        internal int ArmorSupplyReach => 15;
        internal int WorkshopPercent => 35;
        internal int MedbayReach => 16;
        internal int CareReach(Site site) => site==Sites[0] ? 19 : MedbayReach;
        internal int RelayReach => 65;

        internal int RadioReach(Site site)
        {
            if (site.Type==Siltline.Works.Relay) return RelayReach;
            if (site.Type!=Siltline.Works.ForwardBase) return 0;
            if (site==Sites[0]) return 40;
            return site.Run?.Linked==true ? 52 : 0;
        }

        public int Slots
        {
            get
            {
                int slots=8;
                for (int i=0;i<Sites.Count;i++)
                {
                    var s=Sites[i];
                    if (s.Lost) continue;
                    slots+=i==0 ? s.Plan.Slots : SiteSlots(s.Type);
                }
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

        // Nearest held service of this type to the active base.
        public Site Producer(Works type)
        {
            Site best = null;
            var from = Depot.Position;
            foreach (var site in Sites)
                if (site.Type == type && !site.Lost && (best == null ||
                    (site.Position-from).sqrMagnitude < (best.Position-from).sqrMagnitude)) best = site;
            return best;
        }

        internal bool SelectBase(int id)
        {
            if (id<0 || id>=Sites.Count || Sites[id].Type!=Siltline.Works.ForwardBase || Sites[id].Lost) return false;
            DeploymentBase=id;
            HasRally=false;
            return true;
        }

        internal int QueueDepth(Site source)
        {
            int depth=0;
            foreach (var item in Queue) if (item.Source==source) ++depth;
            return depth;
        }

        internal int PlannedFleet
        {
            get
            {
                int count=Inbound.Fleet;
                foreach (var item in Queue) if (item.Fleet) ++count;
                return count;
            }
        }

        internal Site SupplyRoot
        {
            get
            {
                foreach (var site in Sites)
                    if (site.Type==Siltline.Works.ForwardBase && site.Side==Side && !site.Lost) return site;
                return null;
            }
        }

        // Stores may travel through several depots. Crews still muster at an FOB.
        internal static Site SupplyBase(Site post)
        {
            var source=post.Parent;
            while (source is { Lost:false, Type:Siltline.Works.Depot }) source=source.Parent;
            return source is { Lost:false, Type:Siltline.Works.ForwardBase } ? source : null;
        }

        internal static bool ReliefCancelled(Production item) =>
            item is { Outpost:not null, Request:{ Cancelled:true } };

        // A delay affects later orders at the same FOB only. Keep the
        // explanation and the time together for every destination.
        internal (int seconds,string blocked) DispatchEstimate(Production order)
        {
            if (order==null) return (-1,null);
            if (ReliefCancelled(order)) return (-1,"Refund pending");
            if (order.Source.Lost) return (-1,"FOB unavailable");
            int ticks=0;
            foreach (var item in Queue)
            {
                if (item.Source!=order.Source || ReliefCancelled(item)) continue;
                if (item.UnderAttack) return (-1,"Site under attack");
                if (item.BlockReason is string reason) return (-1,reason);
                ticks+=item.Left;
                if (item==order)
                    return (Mathf.Max(1,(ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond),null);
            }
            return (-1,null);
        }

        // Only new requests follow the current selection. A convoy always
        // belongs to the main yard and an outpost calls its own supply FOB.
        internal Site ProductionSite(out int depth,bool fleet=false,Site post=null,bool direct=false)
        {
            var source=fleet ? Sites[0] : post==null ? Depot : direct ? post : SupplyBase(post);
            depth=QueueDepth(source);
            return source?.Lost==false ? source : null;
        }
    }

    public sealed partial class Skirmish
    {
        public readonly Force Company, Rival;
        public DeliverySchedule Inbound => Own.Inbound;
        public float Supplies => Own.Supplies;
        public int Personnel => Own.Personnel;
        public int Count => Own.Count;
        public int Slots => Own.Slots;
        public int Bases => Own.Bases;
        public int NetworkTier => Own.NetworkTier;
        public List<Site> Sites => Own.Sites;
        public List<Assignment> WorksInProgress => Own.Works;
        public int DeploymentBase => Own.DeploymentBase;
        public Vector2 Depot => Own.Depot.Position;
        public string DepotName => Own.Depot.Name;
        public Vector2 BasePosition(int id) => Own.Sites[Mathf.Clamp(id,0,Own.Sites.Count-1)].Position;
        // Only the main yard is local. Selecting a different muster point
        // doesn't turn its most recent stock report into a live count.
        internal int ReportedStores(Site site) => site==Of(site.Side).Sites[0] ? site.Ammo : site.Reported;

        // An enemy site can be retaken out of sight. Keep its last reported state.
        int SiteKey(int owner,int index) => sides.Length==2 ? index : index*4+MatchRules.IndexOf(owner);
        internal bool ReportedTaken(int index) => ReportedTaken(Foe,index);
        internal bool ReportedTaken(Force force,int index) =>
            force.Sites[index].SeenBy(Viewer) && OwnDesk.SiteTaken(SiteKey(force.Side,index));

        public bool HasRally => Own.HasRally;
        public Vector2 Rally => Own.Rally;
        internal Force Of(int side) => sides[MatchRules.IndexOf(side)];
        internal List<Section> Teams(int side) => rosters[MatchRules.IndexOf(side)];
        internal CommandPost Desk(int side) => desks[MatchRules.IndexOf(side)];

        bool DeliveryLane(Vector2 point,float margin)
        {
            foreach (var force in sides)
                if (force.Inbound.Reserved(point,margin)) return true;
            return false;
        }

        public bool SetRally(Vector2 position,int side=1)
        {
            if (!Map.PassableGoal(position,Travel.Foot)) return false;
            Of(side).Rally=Map.Size.Clamp(position);
            Of(side).HasRally=true;
            return true;
        }

        public void ClearRally(int side=1) => Of(side).HasRally=false;

        public void SetBase(int id,int side=1)
        {
            var force=Of(side);
            if (!force.SelectBase(id)) return;
            Desk(side).LogAt(Ticks,"New unit orders go to "+force.Depot.Name,position:force.Depot.Position);
        }

        public void CycleBase(int side=1)
        {
            var force=Of(side);
            var sites=force.Sites;
            for (int step=1;step<=sites.Count;++step)
            {
                int id=(force.DeploymentBase+step)%sites.Count;
                if (sites[id].Type==Works.ForwardBase && !sites[id].Lost) { SetBase(id,side); return; }
            }
        }

        internal bool MobileRelay(Section s)
        {
            var at=s.Position;
            foreach (var vehicle in vehicles)
            {
                if (vehicle.Team.Side!=s.Side) continue;
                int range=vehicle.Team.Stats.RelayRange;
                if (range==0 || vehicle.Team.Stats==Profile.FieldBus && !vehicle.BusDeployed) continue;
                if (!vehicle.Team.Safe && vehicle.Mobile && !vehicle.Team.Isolated && DistanceSquared(vehicle.Position,at)<range*range)
                    return true;
            }
            return FieldStationAt(Of(s.Side),at);
        }

        string NextCall(Force f,Role role,Profile model=null)
        {
            // Both teams use the recorded Crew calls. Keep each speaker unique.
            if (role is Role.Engineer or Role.Scout)
            {
                ++f.Serials[(int)role];
                return "Crew "+(f.Serials[(int)Role.Engineer]+f.Serials[(int)Role.Scout]).ToString("00");
            }
            bool union=f.Faction==Faction.Union;
            var profile=model ?? Profile.Roster[(int)role];
            string name=f.FreeTowns || !profile.Human ? f.UnitName(profile) : role switch
            {
                Role.Drone=>"Drone", Role.AntiArmor=>"AT",
                Role.Line=>union?"Squad":"Rifles",
                Role.Sniper=>"Sniper", Role.Mortar=>"Mortar",
                Role.Medic=>union?"Medic":"Aid", Role.Guard=>"Gunners",
                _=>throw new System.ArgumentOutOfRangeException(nameof(role))
            };
            return name+" "+(++f.Serials[(int)role]).ToString("00");
        }

        public Site Producer(Works type) => Own.Producer(type);

        // Production and deliveries happen after motion and combat. Read current
        // poses across all armies, including trucks placed earlier in this tick.
        internal bool HullBlocked(Role role,Vector2 from,Vector2 to,Vector2 facing,
            SupplyRun replacing=null,DeliverySchedule delivery=null,bool wrecksOnly=false,float radius=0)
        {
            var center=(from+to)*.5f;
            var leg=to-from;
            var half=Routes.Sweep(role,facing,leg);
            if (radius>0) half+=Vector2.one*radius-Routes.WreckSize(role);
            // Bound Gap's first two projections, even for an unset or turning heading.
            // |a+b|² <= 2|a|² + 2|b|² and HullRange covers two chassis half-diagonals.
            float scale=facing.sqrMagnitude, sweepSquared=2*half.sqrMagnitude;
            float hullSquared=Routes.HullRange*Routes.HullRange*scale;
            bool Blocks(Role other,Vector2 point,Vector2 axis)
            {
                var delta=center-point;
                if (delta.sqrMagnitude*scale>sweepSquared+hullSquared*axis.sqrMagnitude) return false;
                var target=Routes.WreckSize(other);
                if (Routes.Gap(half,facing,target,axis,delta)>0) return false;
                // A diagonal factory exit also separates along the edge of
                // the sweep and the other hull's axes.
                if (radius>0 || Vector2.Dot(leg,Vector2.Perpendicular(facing))==0) return true;
                var own=Routes.WreckSize(role);
                if (Routes.Gap(own,facing,Routes.Sweep(other,axis,leg),axis,delta)>0) return false;
                var n=Vector2.Perpendicular(leg);
                return Mathf.Abs(Vector2.Dot(delta,n))<=Projection(own,facing,n)+Projection(target,axis,n);
            }

            static float Projection(Vector2 size,Vector2 axis,Vector2 normal) =>
                size.x*Mathf.Abs(Vector2.Dot(axis,normal))+size.y*Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(axis),normal));

            if (!wrecksOnly && Map.Routes.HitsLanding(center,facing,half)) return true;
            foreach (var p in vehicles)
                if ((!wrecksOnly || p.Health==Condition.Dead) && p.HullPresent(Ticks) &&
                    Blocks(p.Team.Role,p.Position,p.Facing)) return true;
            foreach (var side in sides)
            {
                var spur=side.Inbound;
                if (!wrecksOnly && (delivery==null ? spur.Reserved(center,facing,half) :
                    spur!=delivery && spur.Visible && Blocks(Role.Hauler,spur.Position,spur.Direction))) return true;
                foreach (var site in side.Sites)
                    if (!site.Lost && site.Run is { } run && run!=replacing && (!wrecksOnly || run.Wrecked) &&
                        (!run.Wrecked || Map.Routes.Free(run.Position,Travel.Wheel)) &&
                        Blocks(Role.Hauler,run.Position,run.Facing)) return true;
            }
            return false;
        }

        internal bool WreckInWay(Role role,Vector2 from,Vector2 to,Vector2 facing,float radius=0) =>
            HullBlocked(role,from,to,from==to ? facing : (to-from).normalized,wrecksOnly:true,radius:radius);

        internal bool FindBay(Force f,Role role,out Vector2 at,Vector2? muster=null)
        {
            var profile=Profile.Roster[(int)role];
            var origin=muster ?? f.Depot.Position;
            var facing=Person.MusterFacing(profile,Teams(f.Side).Count,people.Count);
            float radius=profile.Members>=6 ? 4.3f : profile.Travel==Travel.Wheel ? 3.6f : 2.54f;
            for (int i=0;i<220;i++)
            {
                float angle=i*2.39996f+.45f;
                at=origin+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(System.Math.Sign(f.Side)*(11+i*.16f));
                // Try one grid cell past the delivery lane before displacing the
                // next opening vehicle onto the freight pickup. Recheck the full pose below.
                if (OpeningCount==0 && !profile.Human && f.Inbound.Reserved(at,facing,Routes.WreckSize(role)))
                    at+=f.Inbound.Approach;
                if (!Map.ClearPlot(at,radius) || f.Inbound.Reserved(at,radius) || !Map.Routes.Free(at,profile.Travel)) continue;
                if ((profile.Human || muster.HasValue) && !Map.Routes.Reachable(at,Map.Apron(f.Side),profile.Travel)) continue;
                bool available=true;
                foreach (var team in Teams(f.Side))
                {
                    if (team.Safe || (!team.Stats.Human && !team.Leader.Mobile)) continue;
                    float room=radius+(team.Stats.Human ? .93f : 3.2f);
                    foreach (var p in team.People)
                        if ((at-p.Position).sqrMagnitude<room*room) { available=false; break; }
                    if (!available) break;
                }
                if (!available || Underfoot(f,at,radius)) continue;
                if (profile.Human ? !WreckInWay(role,at,at,Vector2.right,radius) :
                    !HullBlocked(role,at,at,facing)) return true;
            }
            at=origin;
            return false;
        }

        // TryExit checks every gate afresh. This probe never enters a production queue.
        Production exitProbe;

        // Open ground for a building near a point, the way a player would pick it:
        // the nearest spot, facing the given yaw, where it fits and nothing is planned.
        internal Vector2? FindSite(Force f,Works type,Vector2 near,float yaw,float from = 10,Town defend=null,Vector2? avoid=null)
        {
            var blueprint=Blueprint.Of(type);
            float edge=blueprint.Radius+1;
            // The centre may be fully built up. Search the occupied streets and
            // their approaches. Placement still requires actual friendly presence.
            float radius=type==Works.MGNest ? Town.SearchRadius-edge : Town.SearchRadius;
            float limit=defend==null ? float.PositiveInfinity : radius+Vector2.Distance(near,defend.Center);
            // Check the same real rear landing as player placement before the ordinary spiral.
            Vector2? linked=null;
            if (type is Works.Bunker or Works.MGNest)
            {
                float setback=blueprint.Depth*.5f+TrenchHub.Apron;
                var front=Footprint.ToWorld(Vector2.up,Vector2.zero,yaw);
                if (GunSocket(f,blueprint,near,yaw,out var socket,out _)) linked=socket.Point+front*setback;
                else
                {
                    var cut=NearestTrench(f,near-front*setback,6,out _);
                    if (cut.Attached && !cut.Planned && ApproachOpen(cut.Point,cut.Point+front*TrenchHub.Apron))
                        linked=cut.Point+front*setback;
                }
            }
            for (int i=linked.HasValue ? -1 : 0;i<700;++i)
            {
                float angle = i*2.39996f, reach = from+i*.2f;
                if (i>=0 && reach>limit) break;
                var p=i<0 ? linked.Value : near+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                if (avoid.HasValue && (p-avoid.Value).sqrMagnitude<edge*edge) continue;
                if (defend!=null && ((p-defend.Center).sqrMagnitude>radius*radius ||
                    type is Works.Outpost or Works.MGNest && !defend.Contains(p))) continue;
                // Most points of a crowded spiral fail on the ground at their
                // middle: test that first, not a whole footprint at each.
                if (!Map.Size.Inside(p,edge) || !Map.Routes.FreeInside(p,Travel.Foot)) continue;
                // Automatic siting favors open plots. A player's explicit plan
                // can clear a wooded footprint when work starts.
                if (Placement(f,type,p,yaw,clearGrowth:false)!=null) continue;
                if (defend!=null && type==Works.MGNest)
                {
                    var rear=i<0 ? new TrenchHub(blueprint,p,yaw,f.Side).Port(0) : Structure.RearDoor(p,yaw,blueprint.Radius);
                    if (!defend.Contains(rear) || !Map.Routes.Reachable(rear,Map.Apron(f.Side),Travel.Foot)) continue;
                }
                if (type==Works.ForwardBase)
                {
                    // Don't push a unit onto the exit when the building
                    // becomes solid. BlockRect measures from cell centres.
                    bool obstructs=false;
                    foreach (var member in people)
                    {
                        if (member.Team.Side!=f.Side || !member.Mobile || member.Inside) continue;
                        var cell=new Vector2((int)member.Position.x+.5f,(int)member.Position.y+.5f);
                        if (!InRect(cell,p,yaw,blueprint.Width,blueprint.Depth,member.Team.Stats.Human ? .75f : 1.9f)) continue;
                        obstructs=true;
                        break;
                    }
                    if (obstructs) continue;
                    exitProbe??=new Production { Role=Role.Hauler, Source=new Site { Type=Works.ForwardBase } };
                    exitProbe.Source.Position=p;
                    exitProbe.Source.Side=f.Side;
                    exitProbe.Source.Yaw=yaw;
                    if (!TryExit(f,exitProbe,out _)) continue;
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
            var spot=FindSite(f,type,f.Yard,yaw,16);
            if (!spot.HasValue) return null;
            var job=new Assignment { Type = type, Side = f.Side, Start = spot.Value, End = spot.Value, Yaw = yaw };
            Map.ClearGrowth(job,Ticks);
            Complete(job);
            return f.Sites[f.Sites.Count-1];
        }

        // Stamp only newly finished spans, splitting at the actual bends.
        // On completion or cancellation publish one permanent model per leg.
        void LayWall(Assignment w,float length,bool publish)
        {
            float along=0;
            for (int i=1;i<w.Path.Count && along<length;i++)
            {
                var a=w.Path[i-1];
                var b=w.Path[i];
                float leg=(b-a).magnitude;
                if (leg<.001f) continue;
                var end=length>=along+leg ? b : Vector2.Lerp(a,b,(length-along)/leg);
                if (w.Laid<along+leg && length>w.Laid)
                    Map.BlockLine(w.Type,Vector2.Lerp(a,b,(w.Laid-along)/leg),end);
                if (publish) Map.Defences.Add((w.Type,a,end,w.Side));
                along+=leg;
            }
            if (length>w.Laid) StepOff(w);
            w.Laid=length;
        }

        // A finished job changes the ground for everyone: footprints block,
        // defences stand, and held services join the supply network.
        internal void Complete(Assignment w)
        {
            var plan = w.Plan;
            var f = Of(w.Side);
            if (plan.Line)
            {
                if (w.Type==Works.Sandbags) { LayWall(w,w.Length,true); return; }
                for (int i = 1; i < w.Path.Count; ++i) Map.Fence(w.Type,w.Path[i-1],w.Path[i],w.Side);
                StepOff(w);
                return;
            }
            if (plan.Garrison)
            {
                if (w.Type!=Works.Outpost) Map.BlockRect(w.Start,w.Yaw,plan.Width-.5f,plan.Depth-.5f,footprint:true);
                if (w.Hardening)
                {
                    var pit=w.Building;
                    pit.Enclose(Map,Map.Apron(w.Side));
                    Map.Silhouette(pit,enlarged:true);
                    for (int i=0;i<Map.TrenchHubs.Count;i++)
                        if (Map.TrenchHubs[i].Entrance==pit)
                        {
                            var nest=Map.TrenchHubs[i];
                            var bunker=new TrenchHub(plan,w.Start,w.Yaw,f.Side,host:pit);
                            Map.TrenchHubs[i]=bunker;
                            if (pit.LinkedEntrance) Map.Banks.Refit(nest,bunker);
                            break;
                        }
                    StepOff(w);
                    return;
                }
                var held=new Structure(Map.Structures.Count,plan.Model,plan.Name+" "+Map.Size.Grid(w.Start),
                    w.Start,w.Yaw,plan.Radius,Map.Routes,Map.Apron(w.Side)) { BuiltBy=f.Side };
                Map.Structures.Add(held);
                Map.Silhouette(held);
                StepOff(w);
                if (w.Type!=Works.Outpost)
                {
                    var gun=new TrenchHub(plan,w.Start,w.Yaw,f.Side,host:held);
                    Map.AddHub(gun);
                    foreach (var existing in Map.TrenchHubs) PairGun(gun,existing);
                    for (int i=Map.Cuts.Count-1;i>=0 && !held.LinkedEntrance;i--)
                        gun.JoinPost(Map,Map.Cuts[i].a,Map.Cuts[i].b);
                    return;
                }
                int posts=0;
                foreach (var other in f.Sites) if (other.Type==Works.Outpost) ++posts;
                // Headquarters knows a new outpost starts empty.
                var post=new Site { Type=Works.Outpost, Side=w.Side, Position=w.Start, Yaw=w.Yaw, Host=held,
                    Name="Outpost "+(posts+1), Reported=0, ReportedAt=Ticks };
                held.Service=post;
                InitializeWatch(w,post);
                f.Sites.Add(post);
                var hub=new TrenchHub(plan,w.Start,w.Yaw,f.Side,post,held);
                Map.AddHub(hub);
                DigPost(hub,w.Yaw);
                foreach (var existing in Map.TrenchHubs) PairGun(existing,hub);
                Link(f);
                Desk(f.Side).LogAt(Ticks,post.Name+(PlayerSide(f.Side) ? " ready / "+WatchSummary(w.Watch,f.Faction) : " ready"),position:post.Position);
                return;
            }
            if (!w.Conversion)
            {
                Map.BlockRect(w.Start,w.Yaw,plan.Width,plan.Depth,footprint:true);
                StepOff(w);
            }
            var site = new Site { Type = w.Type, Side = w.Side, Position = w.Start, Yaw = w.Yaw };
            if (w.Conversion)
            {
                site.Name=plan.Service+" "+Map.Size.Grid(w.Start);
                site.Host=w.Building;
                w.Building.Service=site;
            }
            else
            {
                int same=0;
                foreach (var other in f.Sites) if (other.Type==w.Type) ++same;
                site.Name=same==0 ? plan.Name : plan.Name+" "+(same+1);
            }
            if (w.Type==Works.Depot) DispatchTruck(f,site);
            if (site.Node) { site.Reported=0; site.ReportedAt=Ticks; }
            f.Sites.Add(site);
            if (!w.Conversion)
            {
                Map.AddService(site,f.Faction);
                if (site.Type==Works.ForwardBase)
                    foreach (var existing in Map.TrenchHubs) PairGun(existing,Map.TrenchHubs[^1]);
            }
            Link(f);
            if (w.Type == Works.ForwardBase) Establish(f,site);
            else Desk(f.Side).LogAt(Ticks,site.Name+" ready",position:site.Position);
        }

        // Anyone left on ground that has just been built over or dug out steps
        // off it to the nearest open ground, so nobody is walled in.
        // Keep casualties accessible, but cosmetic vehicle remains never move.
        void StepOff(Assignment w)
        {
            float margin = (w.Line ? w.Plan.Width*.5f : 0)+2.5f;
            foreach (var p in people)
            {
                if (p.Inside || p.Aboard || p.Team.Safe || !p.Team.Stats.Human && !p.Mobile) continue;
                var travel = p.Team.Stats.Travel;
                if (Map.Routes.Free(p.Position,travel) || w.Away(p.Position)>margin) continue;
                if (!Map.Routes.Nearest(p.Position,travel,out var free,8)) continue;
                p.Position = p.Previous = free;
                p.Velocity=Vector2.zero;
            }
        }

        static readonly string[] companyBases={"Birch","Cedar","Drift","Elm","Fern"};
        static readonly string[] rivalBases={"Briar","Gorse","Heath","Ivy","Juniper"};

        void Establish(Force f,Site site)
        {
            ++f.Built;
            var names=f.Side>0 ? companyBases : rivalBases;
            site.Name = "FOB "+(sides.Length>2 ? MatchRules.TeamName(f.Side)+" "+(f.Built+1)
                : names[Mathf.Min(f.Built-1,names.Length-1)]);
            DispatchTruck(f,site);
            var desk=Desk(f.Side);
            int tier=f.NetworkTier;
            foreach (var member in Teams(f.Side))
            {
                member.Radio=tier;
                desk.Units[member.Id].Radio=tier;
            }
            desk.LogAt(Ticks,site.Name+" online. Radios: "+RadioName(tier),position:site.Position);
        }

        // Forward routes participate in world events. The edge delivery clock
        // is separate and has no simulated driver or cargo to lose.
        void DamageFreight(Vector2 at)
        {
            Map.Routes.MarkImpact(at);
            int resumeAt=Ticks+4*Production.TicksPerSecond;
            PauseBridgeWork(at,resumeAt);
            foreach (var f in sides)
            {
                foreach (var job in f.Works)
                    if (job.Away(at,job.Dug)<6) job.ResumeAt=resumeAt;
                foreach (var post in f.Sites)
                    if (post.Type==Works.Outpost && !post.Lost && DistanceSquared(at,post.Position)<10*10) Jam(post,45);
            }
            foreach (var f in sides)
            foreach (var site in f.Sites)
            {
                var run=site.Run;
                if (run==null || site.Lost || run.Wrecked || DistanceSquared(at,run.Position)>=4.5f*4.5f ||
                    !Map.ClearView(at,1.5f,run.Position,1.5f)) continue;
                int cargo=run.Cargo;
                run.Lose(Ticks);
                string loss=cargo>0 ? $"truck and {cargo} ammo lost" : "truck lost";
                Desk(f.Side).LogAt(Ticks,$"{site.Name} / {loss} / replacement in {SupplyRun.ReplacementTicks/20}s",true,run.Position);
            }
        }

        void DispatchTruck(Force f,Site site)
        {
            var root=f.SupplyRoot;
            site.Run=root==null ? null : SupplyRun.Dispatch(this,site.Position,root.Position,root);
            site.AwaitingTruck=site.Run==null;
        }

        void ReceiveDeliveries(Force f)
        {
            var yard=f.Sites[0];
            if (f.Inbound.Advance(this,offline:yard.Lost,force:f))
            {
                int recruits=f.Inbound.TripRecruits;
                int supplies=DeliverySchedule.SuppliesFor(recruits);
                f.Supplies+=supplies;
                f.Personnel+=recruits;
                yard.Ammo=Mathf.Min(2400,yard.Ammo+360);
                string people=recruits>0 ? $"  +{recruits} personnel" : "";
                Desk(f.Side).LogAt(Ticks,$"{yard.Name}  +{supplies} supplies{people}  /  ammo stocked",
                    position:yard.Position);
            }
            SupplyTrucks(f);
            Produce(f);
            if (Ticks%10==0)
            {
                Distribute(f);
                ServiceTeams(f);
            }
        }

        public int Evacuated { get; private set; }
        public int EvacuationRun { get; private set; }=1;
        public int EvacuationTruck { get; private set; }=-1;
        public int EvacuationLoad { get; private set; }
        public bool EvacuationDelivered { get; private set; }
        int WindowEnd => Rules.Deadline*EvacuationRun/3;
        public int EvacuationLeft => Mathf.Max(0,(WindowEnd-Ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond);

        bool GuardAtWells()
        {
            foreach (var p in people)
                if (p.Team.Side==1 && Town.CanHold(p) && !p.TravelPending && Wells.Contains(p.Position))
                    return true;
            return false;
        }

        bool EvacuationVehicle(Section truck)
        {
            if (truck.Stats!=Profile.Roster[(int)Role.Hauler] || truck.Wiped || !truck.Leader.Mobile ||
                truck.Isolated || truck.Supply!=null || truck.Work!=null || truck.InboundOrder) return false;
            // Boarding reserves the seats before the passengers' first roll call.
            var vehicle=Groups[truck.Id];
            foreach (var team in blue)
                if (team.Riding==truck || Groups[team.Id].Boarding==vehicle) return false;
            return true;
        }

        // Pickup expires with the window. A loaded truck can still take a detour
        // into the next window, and only that truck can deliver its passengers.
        internal Ending Evacuate()
        {
            if (EvacuationTruck>=0)
            {
                var truck=blue[EvacuationTruck];
                if (!EvacuationVehicle(truck))
                {
                    Headquarters.LogAt(Ticks,$"{truck.Call} lost / group {EvacuationLoad} not delivered",true);
                    EvacuationTruck=-1;
                    EvacuationLoad=0;
                }
                else if (Parked(truck) && DistanceSquared(truck.Position,Company.Yard)<=Company.ResupplyReach*Company.ResupplyReach)
                {
                    ++Evacuated;
                    EvacuationDelivered=EvacuationLoad==EvacuationRun;
                    foreach (var desk in desks)
                        desk.LogAt(Ticks,$"Group {EvacuationLoad} reached Alder / {Evacuated} of 2 home",position:Company.Yard);
                    EvacuationTruck=-1;
                    EvacuationLoad=0;
                    if (Evacuated==2) return Ending.Held;
                }
            }
            if (Ticks>=Rules.Deadline) return Ending.AlderLost;
            if (EvacuationTruck<0 && !EvacuationDelivered && GuardAtWells())
                foreach (var truck in blue)
                {
                    if (!Wells.Contains(truck.Position) || !Parked(truck) || truck.AwaitingOrder(Groups[truck.Id]) ||
                        !EvacuationVehicle(truck)) continue;
                    EvacuationTruck=truck.Id;
                    EvacuationLoad=EvacuationRun;
                    Headquarters.LogAt(Ticks,$"{truck.Call} / group {EvacuationLoad} aboard. Return to Alder",true,Company.Yard);
                    break;
                }
            bool nextWindow=Ticks>=WindowEnd;
            if (nextWindow)
            {
                ++EvacuationRun;
                EvacuationDelivered=false;
            }
            int remaining=3-EvacuationRun+(EvacuationDelivered ? 0 : 1);
            if (EvacuationLoad>0 && EvacuationLoad<EvacuationRun) ++remaining;
            if (Evacuated+remaining<2) return Ending.AlderLost;
            if (nextWindow) Headquarters.LogAt(Ticks,$"Group {EvacuationRun} ready at {Wells.Name}",position:Wells.Center);
            return Ending.None;
        }

        // A large yard can hide a last occupant behind its solid centre.
        // A two-to-one majority there can make slower progress. At exactly
        // 2:1 the surplus is one third of those present, so it takes a minute.
        internal static float AdvanceClaim(Site site,int attackers,int defenders,bool canCapture=true)
        {
            int taking=site.Lost ? defenders : attackers;
            int holding=site.Lost ? attackers : defenders;
            bool majority=site.Type==Works.ForwardBase && taking>=2*holding;
            float step=1f/Site.CaptureSeconds;
            if (canCapture && taking>0 && (holding==0 || majority))
                step*=(float)(taking-holding)/(taking+holding);
            else
                step*=!site.Lost && holding>0 ? -2 : -1;
            float next=site.Capture+(site.Lost ? -step : step);
            // Round off accumulated float error at the last whole second.
            return next<.000001f ? 0 : next>.999999f ? 1 : next;
        }

        // Objective modes keep every starting yard open for recruits.
        void Bastions()
        {
            if (Ticks%20 != 0) return;
            foreach (var f in sides)
            {
                bool relink=false;
                for (int id=0;id<f.Sites.Count;++id)
                {
                    if (Rules.ProtectedYards && id==0) continue;
                    var site=f.Sites[id];
                    if (site.Host!=null && site.Host.Collapsed) continue;
                    float reach=site.CaptureReach,guard=reach+5;
                    float attackRange=reach*reach,guardRange=guard*guard;
                    int defenders=0, attackers=0, attacker=0;
                    bool canCapture=false;
                    foreach (var p in people)
                    {
                        float d = (p.Position-site.Position).sqrMagnitude;
                        if (d>=guardRange || !p.Mobile || p.Team.Isolated || !p.Team.Stats.Human ||
                            p.Team.Stats==Profile.Runner || p.Duty==Duty.Evacuated || p.Recovered) continue;
                        // A lost site's original army is now attacking. Support still counts in the odds.
                        bool friendly=p.Team.Side==f.Side, taking=friendly==site.Lost;
                        if (taking && d>=attackRange) continue;
                        if (taking && p.Team.Stats.CanCapture) canCapture=true;
                        if (friendly) ++defenders;
                        else
                        {
                            if (attackers==0) attacker=p.Team.Side;
                            else if (attacker!=p.Team.Side) attacker=0;
                            ++attackers;
                        }
                    }
                    float before = site.Capture;
                    // Hostile armies contest each other instead of pooling their strength.
                    if (!site.Lost && attacker==0 && attackers>0) continue;
                    // A new attacker must erase its rival's progress before claiming this base.
                    if (sides.Length>2 && !site.Lost && attacker!=0)
                    {
                        if (before>0 && site.Claimant!=attacker) attackers=0;
                        else site.Claimant=attacker;
                    }
                    site.Capture=AdvanceClaim(site,attackers,defenders,canCapture);
                    if (site.Capture==0) site.Claimant=0;
                    if (site.Lost)
                    {
                        if (site.Capture > 0) continue;
                        site.Lost = false;
                        Map.RefreshService(site,f.Faction);
                        relink|=site.Node;
                        Desk(f.Side).LogAt(Ticks,site.Name+" retaken",true,site.Position);
                        // The other command post needs a fresh observation.
                        continue;
                    }
                    if (before == 0 && site.Capture > 0)
                        Desk(f.Side).LogAt(Ticks,site.Name+" is being overrun",true,site.Position);
                    if (site.Capture < 1) continue;
                    site.Lost = true;
                    Map.RefreshService(site,f.Faction);
                    relink|=site.Node;
                    if (site.Type==Works.ForwardBase && f.DeploymentBase==id) f.SelectBase(f.Sites.IndexOf(f.Depot));
                    var captor=Desk(attacker);
                    captor.SiteReport(SiteKey(f.Side,id),site.Type,site.Position,false,Ticks);
                    // Settle reservations before a last-FOB loss can end the match.
                    for (int i=f.Queue.Count-1;i>=0;--i)
                        if (f.Queue[i].Source==site || f.Queue[i].Destination==site) Refund(f,i);
                    Desk(f.Side).LogAt(Ticks,site.Name+" lost",true,site.Position);
                    captor.LogAt(Ticks,site.Name+" taken",true,site.Position);
                }
                // A recaptured post can request a crew before the next staggered road review.
                if (relink) Link(f);
            }
        }
    }

    public sealed partial class Commander
    {
        Group EvacuationDriver(int loaded)
        {
            if (loaded>=0) return desk.Units[loaded];
            foreach (var g in desk.Units)
            {
                if (g.Stats!=Profile.Roster[(int)Role.Hauler] || !g.Ready || g.Busy || g.Supply!=null ||
                    g.ReportedAt<0 || now-g.ReportedAt>=CommandPost.Expiry) continue;
                bool occupied=false;
                foreach (var squad in desk.Units)
                    if (squad.Boarding==g || squad.Riding==g) { occupied=true; break; }
                if (!occupied) return g;
            }
            return null;
        }

        internal void ThinkHoldout(CommandPost reports,int tick,Town wells,int loaded,bool periodic,bool review,bool delivered)
        {
            desk=reports;
            now=tick;
            Orders.Clear();
            bool defend=own.Side==1;
            var driver=defend ? EvacuationDriver(loaded) : null;
            if (periodic)
            {
                // Save for a replacement before the ordinary staff spend the next delivery.
                if (defend && driver==null && !own.Queue.Exists(job=>job.FieldTruck))
                {
                    if (tick>=purchaseAfter[(int)Role.Hauler] && own.Count+own.Reserved<own.Slots &&
                        own.Supplies>=own.UnitCost(Role.Hauler) && own.Personnel>=Profile.Roster[(int)Role.Hauler].Personnel)
                        Orders.Add(Direction.Recruit(Role.Hauler));
                }
                else Think(reports,tick,reviewField:false);
            }
            if (!review) return;

            // Plan the ambush from the known yard, even when the truck is out of sight.
            var road=Vector2.MoveTowards(wells.Center,own.Size.Mirror(home),50);
            bool escortNear=false;
            assault.Clear();
            foreach (var g in reports.Units)
            {
                if (g.Party>=0 || !g.Ready || g.ReportedAt<0 || tick-g.ReportedAt>=CommandPost.Expiry ||
                    g.Riding!=null || g.Boarding!=null ||
                    !g.Stats.CanCapture && !g.Stats.DirectArmor && g.Role is not (Role.Engineer or Role.Scout)) continue;
                if (g.Stats.Human && (g.Position-wells.Center).sqrMagnitude<140*140) escortNear=true;
                if (g.Busy || g.Reserved || PlayerOrder(g)) continue;
                assault.Add(g.Id);
                if (DivertMarch(g)) continue;
                if (g.Pending || g.EnRoute && g.Reply!=OrderReply.HeldUp) continue;
                bool intercept=!defend && g.Id%2==1;
                if (intercept ? (g.Position-road).sqrMagnitude<=16*16 : wells.Contains(g.Position)) continue;
                var goal=intercept ? road : wells.Center+Vector2.right*(g.Id%2==0 ? 9 : -9);
                string task=intercept ? "Cut the road to Alder" : NamedTask(defend ? "Guard " : "Take ",wells.Name);
                Task(g,new Direction(g.Id,goal,task),tick,200);
            }
            if (current<0 && assault.Count>0) current=Open(Approach.Contest,wells.Center,home);

            if (driver==null || !driver.Ready || delivered || !driver.AllowsDispatch || PlayerOrder(driver) || driver.ReportedAt<0 ||
                tick-driver.ReportedAt>=CommandPost.Expiry || driver.EnRoute && driver.Reply!=OrderReply.HeldUp) return;
            bool returning=loaded>=0;
            if (!returning && !escortNear) return;
            var center=returning ? home : wells.Center;
            bool arrived=returning ? (driver.Position-home).sqrMagnitude<=own.ResupplyReach*own.ResupplyReach :
                wells.Contains(driver.Position);
            if (arrived && driver.Reply!=OrderReply.HeldUp) return;
            var offset=returning ? (wells.Center-home).normalized*13 : Vector2.down*8;
            // The driver can report a successful stop beside another unit but outside the yard.
            if (ReportedTask(driver,out var trip))
            {
                if (tick-trip.tick<100) return;
                if (SameGoal(trip.point,center+offset)) offset=Vector2.Perpendicular(offset);
            }
            QueueTask(driver,new Direction(driver.Id,center+offset,returning ? "Evacuate to Alder" : NamedTask("Collect at ",wells.Name)),tick);
        }
    }
}
