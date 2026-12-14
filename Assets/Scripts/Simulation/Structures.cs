using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A farmhouse, mill, barn, hangar or ruin that people can enter and hold.
    // The building is public scenery, so its sandbags and damage are visible to
    // anyone looking; who is inside reaches a command post only through roll
    // calls from its own garrison or sightings by the other side.
    public sealed class Structure
    {
        public const int Fortified = 2, Price = 35;
        public readonly int Id;
        internal int BuiltBy;
        public Site Service { get; internal set; }
        public bool CanAdapt => Model is "Farm" or "Mill" or "Barn" or "Hangar";
        public readonly string Model, Name;
        public readonly Vector2 Center;
        public readonly float Yaw, Radius;
        // Door is the walkable step outside the opening, Doorway the first step in.
        public Vector2 Door { get; private set; }
        public readonly Vector2 Doorway;
        readonly Vector2[] posts, facings;
        // Per post: the way in from the doorway (world x, floor height, world y; the last
        // point is the post) and the spot beside the window where its holder keeps low.
        readonly Vector3[][] ways;
        readonly Vector2[] covers;
        // Height of a farmhouse or mill's upper floor above its ground floor.
        public const float Upstairs = 2.79f;
        readonly Vector2 half;
        readonly float cos, sin;
        internal readonly Person[] Holders;
        readonly int[] lastWatch;
        int nextRound;
        internal int DoorFreeAt;
        public int Fortification { get; internal set; }
        // Height of the floor people hold: the platform of a watchtower.
        public readonly float Floor;
        // Roof line for labels and picking.
        public float Height => Model switch
        {
            "Hangar" => 6.4f, "Watchtower" => 7.2f, "Bunker" => 1.9f, "MGNest" => 1.6f,
            "Farm" or "Mill" => 7.9f, _ => 5.3f
        };
        public float Integrity { get; internal set; } = 1;
        internal float PendingDamage;
        internal int LastStage;
        public int Stage => Collapsed ? 4 : Integrity<.25f ? 3 : Integrity<.5f ? 2 : Integrity<.75f ? 1 : 0;
        internal bool Rubble;
        public bool Collapsed => Integrity <= 0;
        public bool Damaged => Integrity < .5f;
        // Side and number of people inside right now. Physical truth: views
        // read it only for the player's own garrisons.
        public int Side { get; internal set; }
        public int Inside { get; internal set; }
        public int Capacity => Collapsed ? 0 : (posts.Length*(4-Stage)+3)/4;
        public Vector2 BreakOrigin { get; internal set; }
        internal bool Available(int i)
        {
            if (Capacity==posts.Length) return true;
            int nearest=0;
            float distance=(posts[i]-BreakOrigin).sqrMagnitude;
            for (int j=0;j<posts.Length;j++)
            {
                float d=(posts[j]-BreakOrigin).sqrMagnitude;
                if (d<distance || (d==distance && j<i)) nearest++;
            }
            return nearest>=posts.Length-Capacity;
        }
        public Vector2 Post(int i) => posts[i];
        // Floor height of a post above the building's ground floor (upstairs windows).
        public float Storey(int i) => ways[i][ways[i].Length-1].y;
        public Vector2 Cover(int i) => covers[i];
        public bool TwoStorey => Model == "Farm" || Model == "Mill";
        internal int Steps(int post) => ways[post].Length;
        internal Vector2 Step(int post, int k) => new Vector2(ways[post][k].x,ways[post][k].z);
        internal float Rise(int post, int k) => ways[post][k].y;
        public Vector2 Facing(int i) => facings[i];
        public Vector2 Corner(int i) =>
            FromModel(new Vector2(i == 0 || i == 3 ? -half.x : half.x,i < 2 ? -half.y : half.y));
        // Where someone at a post looks out: just beyond the wall at the window,
        // or over the low rubble of a ruin.
        public Vector2 Window(int i) => posts[i]+facings[i]*(Model == "Ruin" ? 1.6f : Model == "MGNest" || Model == "Watchtower" ? .6f : 1.05f);

        public static bool Enterable(string model) =>
            model == "Farm" || model == "Mill" || model == "Barn" || model == "Hangar" || model == "Ruin";

        internal Structure(int id, string model, string name, Vector2 center, float yaw, float radius, Routes routes, Vector2 anchor)
            : this(id,model,name,center,yaw,radius,routes)
        {
            SetDoor(routes,anchor);
        }

        internal Structure(int id, string model, string name, Vector2 center, float yaw, float radius, Routes routes)
        {
            Id = id;
            Model = model;
            Name = name;
            Center = center;
            Yaw = yaw;
            Radius = radius;
            cos = Mathf.Cos(yaw*Mathf.Deg2Rad);
            sin = Mathf.Sin(yaw*Mathf.Deg2Rad);
            var layout = new List<(Vector2 at, Vector2 facing)>();
            var rooms = new List<(int storey, Vector3[] via, Vector2 cover)>();
            half = Rooms(model,layout,rooms);
            if (layout.Count == 0)
            {
                // Built works are drawn squeezed across the ground (Blueprint.Scale):
                // their posts and walls move in with the model.
                half = Layout(model,layout);
                float k = Blueprint.ModelScale(model);
                half *= k;
                for (int i = 0; i < layout.Count; ++i) layout[i] = (layout[i].at*k,layout[i].facing);
            }
            posts = new Vector2[layout.Count];
            facings = new Vector2[layout.Count];
            for (int i = 0; i < layout.Count; ++i)
            {
                posts[i] = FromModel(layout[i].at);
                facings[i] = (FromModel(layout[i].at+layout[i].facing)-posts[i]).normalized;
            }
            Holders = new Person[posts.Length];
            lastWatch = new int[posts.Length];
            BreakOrigin=Corner(id%4);
            Doorway = FromModel(new Vector2(0,-half.y+.45f));
            ways = new Vector3[posts.Length][];
            covers = new Vector2[posts.Length];
            for (int i = 0; i < posts.Length; ++i)
            {
                var via = i < rooms.Count ? rooms[i].via : new Vector3[0];
                var way = ways[i] = new Vector3[via.Length+2];
                way[0] = new Vector3(Doorway.x,0,Doorway.y);
                for (int k = 0; k < via.Length; ++k)
                {
                    var at = FromModel(new Vector2(via[k].x,via[k].y));
                    way[k+1] = new Vector3(at.x,via[k].z*Upstairs,at.y);
                }
                way[via.Length+1] = new Vector3(posts[i].x,i < rooms.Count ? rooms[i].storey*Upstairs : 0,posts[i].y);
                covers[i] = i < rooms.Count ? FromModel(rooms[i].cover) : posts[i];
            }
            BlockFootprint(routes);
            // A watchtower's deck; a bunker's floor is dug a metre below the ground.
            Floor = model == "Watchtower" ? 4.6f : model == "Bunker" ? -1 : 0;
            Fortification = model == "Bunker" ? Fortified : model == "MGNest" ? 1 : 0;
        }

        // Routes classifies a whole metre cell by its centre. Test overlap on
        // both world and model axes so even a sliver of a rotated corner is solid.
        void BlockFootprint(Routes routes)
        {
            float c=Mathf.Abs(cos), s=Mathf.Abs(sin);
            float dx=c*half.x+s*half.y, dy=s*half.x+c*half.y;
            for (int y=Mathf.CeilToInt(Center.y-dy)-1;y<=Mathf.FloorToInt(Center.y+dy);++y)
            for (int x=Mathf.CeilToInt(Center.x-dx)-1;x<=Mathf.FloorToInt(Center.x+dx);++x)
            {
                var cell=new Vector2(x+.5f,y+.5f);
                if (Contains(cell,.5f*(c+s))) routes.Block(cell,0,Travel.Foot|Travel.Wheel);
            }
        }

        internal void SetDoor(Routes routes,Vector2 anchor) => Door=Doorstep(routes,anchor);

        // The nearest open ground in front of the opening that connects to the
        // rest of the district, widening out past fences, stones and trees.
        Vector2 Doorstep(Routes routes, Vector2 anchor)
        {
            for (float reach = 1.2f; reach < 7; reach += .8f)
                for (int k = 0; k < 5; ++k)
                {
                    var p = FromModel(new Vector2((k+1)/2*(k%2 == 0 ? .9f : -.9f),-Radius-reach));
                    if (routes.Reachable(p,anchor,Travel.Foot)) return p;
                }
            routes.Nearest(FromModel(new Vector2(0,-Radius-1.2f)),Travel.Foot,out var door);
            return door;
        }

        // Model space is the Blender layout: x across, z deep, the door at -z.
        // The FBX import mirrors x; the prop's yaw then turns it into place.
        Vector2 FromModel(Vector2 p)
        {
            float x = -p.x, z = p.y;
            return Center+new Vector2(x*cos+z*sin,-x*sin+z*cos);
        }

        public Vector2 ToLocal(Vector2 world)
        {
            var d = world-Center;
            return new Vector2(-(d.x*cos-d.y*sin),d.x*sin+d.y*cos);
        }

        // Half the footprint's length and width, along the building's own axes.
        public Vector2 Half => half;

        // ToLocal turned back: the building's own frame to the world.
        public Vector2 ToWorld(Vector2 local) =>
            Center+new Vector2(-local.x*cos+local.y*sin,local.x*sin+local.y*cos);

        public bool Contains(Vector2 world, float margin = 0)
        {
            var p = ToLocal(world);
            return Mathf.Abs(p.x) <= half.x+margin && Mathf.Abs(p.y) <= half.y+margin;
        }

        // Firing posts sit half a metre inside each window, facing out. The
        // window positions match the Blender layouts in works.py and district.py;
        // buildings with rooms are laid out in Rooms.
        static Vector2 Layout(string model, List<(Vector2, Vector2)> posts)
        {
            void Window(float x, float z, float fx, float fz) =>
                posts.Add((new Vector2(x-fx*.55f,z-fz*.55f),new Vector2(fx,fz)));
            switch (model)
            {
                case "Hangar":
                    for (int z = -5; z <= 5; z += 2) { Window(-4.1f,z,-1,0); Window(4.1f,z,1,0); }
                    Window(-2,-6.35f,0,-1); Window(2,-6.35f,0,-1);
                    return new Vector2(4.1f,6.35f);
                case "Watchtower":
                    // Four on the platform, one to a side.
                    posts.Add((new Vector2(0,1),Vector2.up));
                    posts.Add((new Vector2(1,0),Vector2.right));
                    posts.Add((new Vector2(-1,0),Vector2.left));
                    posts.Add((new Vector2(0,-1),Vector2.down));
                    return new Vector2(1.5f,1.5f);
                case "Bunker":
                    // Three at the front slit, one at each side slit. The way in is at the back.
                    foreach (float x in new[]{-1.5f,0,1.5f}) Window(x,2,0,1);
                    Window(-2.5f,.4f,-1,0); Window(2.5f,.4f,1,0);
                    return new Vector2(2.5f,2);
                case "MGNest":
                    posts.Add((new Vector2(0,.9f),Vector2.up));
                    posts.Add((new Vector2(-1,.35f),new Vector2(-.6f,.8f)));
                    posts.Add((new Vector2(1,.35f),new Vector2(.6f,.8f)));
                    return new Vector2(1.75f,1.75f);
                case "Ruin":
                    posts.Add((new Vector2(-1.5f,1.95f),Vector2.up));
                    posts.Add((new Vector2(.1f,1.95f),Vector2.up));
                    posts.Add((new Vector2(-2.35f,.6f),Vector2.left));
                    posts.Add((new Vector2(-2.35f,-.9f),Vector2.left));
                    posts.Add((new Vector2(1.6f,-1.4f),Vector2.right));
                    posts.Add((new Vector2(-.6f,-2),Vector2.down));
                    return new Vector2(2.9f,2.9f);
            }
            return Vector2.zero;
        }

        // The farmhouse, mill and barn have rooms: partitions, stairs and furniture from
        // Art/interior.py, which checks its furniture against these ways. Each post: where
        // it stands, its floor (1 upstairs), the spot beside the window to keep low at, and
        // the way in from the doorway as (x, z, floor) points. Posts alternate floors so
        // a squad holds both. Other models return no posts and use Layout.
        static Vector2 Rooms(string model, List<(Vector2, Vector2)> posts, List<(int, Vector3[], Vector2)> rooms)
        {
            void Post(float x, float z, float fx, float fz, int storey, float cx, float cz, params Vector3[][] via)
            {
                var way = new List<Vector3>();
                foreach (var leg in via) way.AddRange(leg);
                posts.Add((new Vector2(x,z),new Vector2(fx,fz)));
                rooms.Add((storey,way.ToArray(),new Vector2(cx,cz)));
            }
            Vector3[] W(params float[] p)
            {
                var a = new Vector3[p.Length/3];
                for (int i = 0; i < a.Length; ++i) a[i] = new Vector3(p[3*i],p[3*i+1],p[3*i+2]);
                return a;
            }
            switch (model)
            {
                case "Farm":
                case "Mill":
                {
                    float hx = model == "Mill" ? 3.1f : 2.845f, px = hx-.55f, lane = hx-.89f;
                    var kitchen = W(-.33f,-1.7f,0, -1.3f,-1.7f,0);
                    var living = W(.36f,-1.7f,0, 1.3f,-1.7f,0);
                    var back = W(.36f,-1.7f,0, .36f,1.8f,0, 1.3f,1.9f,0);
                    var pantry = W(-lane,-1.15f,0, -lane,1.35f,0);
                    var up = W(.36f,-1.7f,0, .36f,2.42f,0, -.26f,2.42f,0, -.26f,-.8f,1, -.2f,-1.7f,1);
                    Post(-1.947f,-2.3f,0,-1,0,-1.167f,-2.3f,kitchen);
                    Post(1.947f,-2.3f,0,-1,0,1.167f,-2.3f,living);
                    Post(-1.6f,-2.3f,0,-1,1,-.95f,-2.3f,up,W(-1.3f,-1.7f,1));
                    Post(1.6f,-2.3f,0,-1,1,.95f,-2.3f,up,W(1.3f,-1.7f,1));
                    Post(-px,0,-1,0,0,-px,.72f,kitchen,W(-lane,-1.15f,0, -lane,-.35f,0));
                    Post(px,0,1,0,0,px,.72f,living,W(lane,-1.15f,0, lane,-.35f,0));
                    Post(-px,-1.3f,-1,0,1,-px,-.55f,up,W(-1.3f,-1.7f,1));
                    Post(px,-1.3f,1,0,1,px,-.55f,up,W(1.3f,-1.7f,1));
                    Post(-1.5f,2.3f,0,1,0,-.92f,2.3f,kitchen,pantry);
                    Post(1.5f,2.3f,0,1,0,.92f,2.3f,back);
                    Post(-px,1.3f,-1,0,1,-px,.55f,up,W(-1.3f,-1.7f,1, -lane,-.9f,1, -lane,.95f,1));
                    Post(px,1.7f,1,0,1,px,.95f,up,W(.36f,-1.15f,1, .36f,1.4f,1, 1.3f,1.4f,1));
                    Post(-px,-1.604f,-1,0,0,-px,-.8f,kitchen);
                    Post(px,-1.604f,1,0,0,px,-.8f,living);
                    Post(-px,1.604f,-1,0,0,-px,2.38f,kitchen,pantry);
                    Post(px,1.604f,1,0,0,px,2.38f,back);
                    return new Vector2(hx,2.85f);
                }
                case "Barn":
                {
                    var left = W(0,-2.2f,0, -2.65f,-2,0);
                    var right = W(0,-2.2f,0, 2.65f,-2,0);
                    Post(-3.35f,-1.6f,-1,0,0,-3.35f,-.8f,left);
                    Post(3.35f,-1.6f,1,0,0,3.35f,-.8f,right);
                    Post(-3.35f,1.6f,-1,0,0,-3.35f,.8f,left,W(-2.65f,1.3f,0));
                    Post(3.35f,1.6f,1,0,0,3.35f,.8f,right,W(2.65f,1.3f,0));
                    Post(-2.4f,2.82f,0,1,0,-1.62f,2.82f,left,W(-2.65f,2.25f,0));
                    Post(0,2.82f,0,1,0,.78f,2.82f,left,W(-2.65f,2.25f,0, -.9f,2.3f,0));
                    Post(2.4f,2.82f,0,1,0,1.62f,2.82f,right,W(2.65f,2.25f,0));
                    Post(-1.6f,-2.82f,0,-1,0,-2.4f,-2.82f);
                    Post(1.6f,-2.82f,0,-1,0,2.4f,-2.82f);
                    return new Vector2(3.9f,3.37f);
                }
            }
            return Vector2.zero;
        }

        int Watching(int post)
        {
            int count=0;
            for (int i=0;i<Holders.Length;i++)
                if (Holders[i]!=null && Vector2.Dot(facings[post],facings[i])>.95f) ++count;
            return count;
        }

        // Claim a post for someone outside. No one shares a building with the other side.
        internal int Reserve(Person p)
        {
            if (Collapsed) return -1;
            int free = -1;
            int fewest=int.MaxValue;
            bool upstairs=false, occupied=false;
            for (int i=0;i<Holders.Length;i++)
                if (Holders[i]!=null) { occupied=true; upstairs|=Storey(i)>0; }
            for (int i = 0; i < Holders.Length; ++i)
            {
                var other = Holders[i];
                if (other == p) return i;
                if (other == null)
                {
                    if (!Available(i)) continue;
                    // Spread the first arrivals across walls, then floors.
                    // Keep the authored order for fixed installations.
                    int count=CanAdapt ? Watching(i) : 0;
                    if (count<fewest || count==fewest && CanAdapt && occupied && !upstairs && Storey(i)>Storey(free))
                    {
                        free=i;
                        fewest=count;
                    }
                }
                else if (other.Team.Side != p.Team.Side) return -1;
            }
            if (free >= 0) Holders[free] = p;
            return free;
        }

        // Only one relief at a time. A spare pair of eyes can change sides;
        // a lone sentry on a wall moves only to cover a completely blind one.
        internal int Round(Person p,int tick)
        {
            if (tick<nextRound || !CanAdapt || Collapsed || Service!=null) return -1;
            foreach (var other in Holders)
                if (other!=null && (!other.AtPost || other.Target!=null || other.UnderFire(tick) ||
                    other.HasNews(tick) || other.Team.Work!=null)) return -1;
            int current=Watching(p.Post), best=-1, fewest=current;
            for (int i=0;i<Holders.Length;i++)
            {
                if (Holders[i]!=null || !Available(i) || Vector2.Dot(facings[p.Post],facings[i])>.95f) continue;
                int count=Watching(i);
                if (count>current || current==1 && count!=0) continue;
                if (best<0 || count<fewest || count==fewest && lastWatch[i]<lastWatch[best])
                {
                    best=i;
                    fewest=count;
                }
            }
            if (best>=0)
            {
                // Mark the whole side, not just one of its windows, so a
                // small detail cycles through all the otherwise empty walls.
                for (int i=0;i<Holders.Length;i++)
                    if (Vector2.Dot(facings[p.Post],facings[i])>.95f) lastWatch[i]=tick;
                nextRound=tick+200;
            }
            return best;
        }

        internal void Release(Person p, int post)
        {
            if (post >= 0 && post < Holders.Length && Holders[post] == p) Holders[post] = null;
        }

        internal void Census()
        {
            int count = 0, side = 0;
            foreach (var p in Holders)
            {
                if (p == null || !p.Inside || p.Building != this) continue;
                ++count;
                side = p.Team.Side;
            }
            Inside = count;
            Side = side;
        }
    }

    public sealed partial class Skirmish
    {
        public IReadOnlyList<Structure> Structures => Map.Structures;

        // Damage propagates over time. Even multiple simultaneous impacts
        // leave time for individual occupants to leave a failing room.
        static void Damage(Structure b,float amount,Vector2 origin)
        {
            if (b != null && !b.Collapsed)
            {
                if (b.Integrity==1 && b.PendingDamage==0) b.BreakOrigin=origin;
                b.PendingDamage=Mathf.Min(b.Integrity,b.PendingDamage+amount*(1-.3f*b.Fortification));
            }
        }

        void Siege()
        {
            foreach (var b in Map.Structures)
            {
                if (b.Rubble) continue;
                float change=Mathf.Min(.004f,b.PendingDamage);
                b.PendingDamage-=change;
                b.Integrity=Mathf.Max(0,b.Integrity-change);
                if (b.Integrity<.00001f) b.Integrity=0;
                if (b.Collapsed) Collapse(b);
                else
                {
                    if (b.Stage>b.LastStage)
                    {
                        for (int i=0;i<b.Holders.Length;i++)
                            if (b.Holders[i] is Person holder && !b.Available(i)) holder.LosePost(Map,Ticks);
                        if (b.Side!=0) Desk(b.Side).LogAt(Ticks,$"{b.Name} damaged / {b.Capacity} spaces left",true);
                    }
                    b.LastStage=b.Stage;
                    b.Census();
                }
            }
        }

        void Collapse(Structure b)
        {
            b.Rubble=true;
            if (b.Service!=null)
            {
                b.Service.Lost=true;
                Desk(b.Service.Side).LogAt(Ticks,b.Service.Name+" destroyed",true);
            }
            foreach (var force in sides)
                for (int i=force.Works.Count-1;i>=0;--i)
                    if (force.Works[i].Building==b) CancelJob(force.Works[i]);
            // Everyone bound for it, not only those holding a post: the overflow
            // waiting outside and anyone still on the way.
            foreach (var p in people)
            {
                if (p.Building != b) continue;
                if (p.Inside) p.Eject(Map,Ticks);
                else p.LeaveRoom(Map);
            }
            System.Array.Clear(b.Holders,0,b.Holders.Length);
            b.Census();
            Map.Rubble(b);
            foreach (var team in blue) Abandoned(team,b);
            foreach (var team in red) Abandoned(team,b);
        }

        static void Abandoned(Section team, Structure b)
        {
            if (team.Garrison != b) return;
            team.Garrison = null;
            team.Response = b.Name+" collapsed";
        }

        public bool Garrison(Group g, Structure b)
        {
            if (!CanOrder(g) || b == null || b.Collapsed || !g.Stats.Human) return false;
            blue[g.Id].Standby = false;
            blue[g.Id].Queue.Clear();
            bool post=b.Service is { Type: Works.Outpost, Lost: false } && b.Service.Side>0;
            Transmit(blue[g.Id],Intent.Garrison,b.Door,(post ? "Post at " : "Hold ")+(post ? b.Service.Name : b.Name),null,b);
            if (post) Post(blue[g.Id],b,Headquarters.Units[g.Id].Issued);
            return true;
        }

        public string FortifyError(Structure b, Group selected = null)
        {
            if (Winner!=0) return "Battle over";
            if (b == null || b.Collapsed) return "Nothing left to fortify";
            if (selected!=null && (!Blueprint.Of(Works.Fortify).CanBuild(selected.Role) || !CanOrder(selected))) return "Select available infantry";
            if (b.Fortification >= Structure.Fortified && b.Integrity>=1) return b.Name+" is fully fortified";
            foreach (var w in WorksInProgress) if (w.Building == b) return "Work already in progress";
            if (Worker(Works.Fortify,b.Door,selected) == null) return "Need available infantry";
            if (Supplies < Structure.Price) return $"Need {Structure.Price} supplies";
            return null;
        }

        // Infantry sandbag the windows, then shore and board them. Each visit
        // also patches the walls back to full strength.
        public string Fortify(Structure b, Group selected = null, IList<Group> helpers = null)
        {
            string error = FortifyError(b,selected);
            if (error != null) return error;
            var job = new Assignment { Type = Works.Fortify, Side = 1, Start = b.Center, End = b.Center, Paid = Structure.Price,
                Reach = b.Radius+1.3f, Building = b };
            Company.Supplies -= job.Paid;
            Company.Works.Add(job);
            var crew=blue[Worker(Works.Fortify,b.Door,selected).Id];
            Assign(crew,job,false);
            if (helpers!=null)
                foreach (var g in helpers)
                    if (CanOrder(g) && g.Id!=crew.Id && job.Plan.CanBuild(g.Role))
                        Assign(blue[g.Id],job,false);
            return null;
        }

        public string AdaptError(Structure house,Works type)
        {
            if (Winner!=0) return "Battle over";
            var plan=Blueprint.Of(type);
            if (!plan.Adaptable || house==null || !house.CanAdapt || !Map.Structures.Contains(house))
                return "Choose a house, mill, barn or hangar";
            if (house.Collapsed || house.Stage>=3) return "Repair this building first";
            if (house.Service!=null) return "Already fitted as "+house.Service.Name;
            foreach (var job in WorksInProgress)
                if (job.Building==house) return "Work already in progress";
            if (Supplies<plan.ConversionCost) return $"Need {plan.ConversionCost-(int)Supplies} more supplies";
            if (Personnel<1) return "Need one staff member";
            return null;
        }

        public string Adapt(Structure house,Works type,IList<Group> selection=null,bool queue=false)
        {
            var error=AdaptError(house,type);
            if (error!=null) return error;
            var job=new Assignment { Type=type, Building=house, Start=house.Center, End=house.Center,
                Yaw=house.Yaw, Reach=house.Radius+1.3f, Paid=Blueprint.Of(type).ConversionCost, Staff=1 };
            Company.Supplies-=job.Paid;
            Company.Personnel-=job.Staff;
            Company.Works.Add(job);
            if (selection==null || !Help(job,selection,queue)) Dispatch(Company,true);
            Headquarters.LogAt(Ticks,job.Label+" / "+house.Name);
            return null;
        }

        // People inside who cannot walk are brought out to the door when their
        // section leaves; from there the usual rescue rules apply.
        void Evacuate(Section s)
        {
            foreach (var p in s.People)
                if (!p.Mobile && p.Inside) p.Eject(Map);
        }
    }
}

namespace Siltline
{
    // Holding a building: walk to the door, claim a post at a window, walk in
    // and face out. Leaving walks back out through the same door first.
    internal sealed partial class Person
    {
        public Structure Building { get; private set; }
        public int Post { get; private set; } = -1;
        public bool Inside { get; private set; }
        readonly System.Collections.Generic.List<Vector2> hall = new System.Collections.Generic.List<Vector2>(2);
        // Floor height at each hall point, and how far along the post's way in they are:
        // the index of the last point of Building.Step reached, -1 outside the doorway.
        readonly System.Collections.Generic.List<float> rise = new System.Collections.Generic.List<float>(8);
        int reached = -1;
        int relief=-1, nextWatch;
        // Height of the floor under someone inside above the ground floor: up a flight of
        // stairs or on the upper floor of a farmhouse or mill.
        public float Lift { get; private set; }
        public bool AtPost => Inside && hall.Count == 0 && !exiting && Post >= 0;
        Structure after;
        bool exiting, displaced;
        int retry;
        const float DoorReachSquared=2.6f;

        // A lost reservation and a lost room have different consequences.
        // Someone still outside can keep the same route to another window.
        internal void LosePost(Battlefield map,int tick)
        {
            if (Inside || !Mobile) { LeaveRoom(map); return; }
            Building.Release(this,Post);
            Post=Building.Reserve(this);
            if (Post<0) ApproachPost(map,tick);
        }

        public bool Hold(Battlefield map, Structure building, int number)
        {
            if (number < LastOrder || building.Collapsed) return false;
            LastOrder = number;
            if (!Mobile) return false;
            Goal = building.Door;
            if (Inside)
            {
                if (Building == building) Return();
                else { after = building; Exit(); }
                return true;
            }
            if (Building != building) Abandon();
            Building = building;
            Post = building.Reserve(this);
            return ApproachPost(map,int.MaxValue);
        }

        bool ApproachPost(Battlefield map,int tick)
        {
            Goal=Post<0 ? Outside(map,tick) : Building.Door;
            if (patient != null || Duty == Duty.SeekingShelter || Duty == Duty.Resting) return true;
            // A blocked door can snap to a free cell too far away to enter.
            // Reject it once instead of repeatedly walking to that same cell.
            var entry=Goal;
            bool reachable=Post<0 || map.Routes.NearestReachable(Position,Goal,Travel.Foot,out entry,2) &&
                (entry-Goal).sqrMagnitude<=DoorReachSquared;
            if (reachable && Route(map,entry,Duty.Moving) && !Short) return true;
            LeaveRoom(map);
            return false;
        }

        // Orders other than "hold" take a garrisoned person out first. A hold
        // order in place keeps them at their post.
        bool Relocate(Vector2 at)
        {
            if (!Inside)
            {
                Abandon();
                return false;
            }
            if ((at-Position).sqrMagnitude < .01f) Return();
            else { after = null; Exit(); }
            return true;
        }

        public void LeaveRoom(Battlefield map)
        {
            if (Building==null || exiting) return;
            if (Inside)
            {
                if (Mobile) Exit(forced:true);
                else Eject(map);
                return;
            }
            Abandon();
            Goal=Position;
            if (patient!=null || !Mobile) return;
            steps.Clear();
            pendingFoot=Short=Stalled=false;
            destination=Position;
            Velocity=Vector2.zero;
            Duty=Duty.Waiting;
        }

        void Abandon()
        {
            Building?.Release(this,Post);
            Building = null;
            Post = -1;
        }

        // Back the way they came in, down the stairs and out through the door.
        void Exit(bool forced=false)
        {
            relief=-1;
            exiting = true;
            displaced=forced;
            hall.Clear();
            rise.Clear();
            for (int k = Post >= 0 ? reached : -1; k >= 0; --k)
            {
                hall.Add(Building.Step(Post,k));
                rise.Add(Building.Rise(Post,k));
            }
            hall.Add(Building.Door);
            rise.Add(0);
            Duty = Duty.Moving;
        }

        void Return()
        {
            after = null;
            if (!Building.Available(Post))
            {
                // A halt or a repeated hold cannot put someone back into
                // the room that forced them out.
                if (exiting) displaced=true;
                else Exit(forced:true);
                return;
            }
            exiting = displaced = false;
            Way(relief>=0 ? reached : reached+1);
            relief=-1;
        }

        void Way(int from)
        {
            hall.Clear();
            rise.Clear();
            for (int k = from; k < Building.Steps(Post); ++k)
            {
                hall.Add(Building.Step(Post,k));
                rise.Add(Building.Rise(Post,k));
            }
        }

        // No post free: crouch out of the way on the side of the building away from the
        // threat, against its walls or behind sandbags close by, clear of the others
        // already waiting there.
        Vector2 Outside(Battlefield map, int tick)
        {
            var b = Building;
            var threat = tick < alarmUntil ? danger : Team.Side > 0 ? map.Opposite : map.Yard;
            var away = (b.Center-threat).sqrMagnitude > .01f ? (b.Center-threat).normalized : -b.Facing(0);
            float Score(Vector2 at)
            {
                float value = 3*Vector2.Dot((at-b.Center).normalized,away)-.12f*(at-b.Door).magnitude;
                if (map.Sheltered(at)) value += 1.5f;
                foreach (var mate in Team.People)
                {
                    if (mate == this || !mate.Mobile) continue;
                    var slot = mate.Walking ? mate.destination : mate.Position;
                    if ((slot-at).sqrMagnitude < 1.6f) value -= 4;
                }
                return value;
            }
            var best = map.Shelter(b.Door,Key);
            float top = b.Contains(best,.5f) ? float.MinValue : Score(best);
            for (int i = 0; i < 24; ++i)
            {
                var direction = new Vector2(Mathf.Cos(i*Mathf.PI/12),Mathf.Sin(i*Mathf.PI/12));
                for (float r = b.Radius+.95f; r < b.Radius+2.7f; r += .8f)
                {
                    var at = b.Center+direction*r;
                    if (!Battlefield.Inside(at,1) || b.Contains(at,.5f) || !map.Routes.Free(at,Travel.Foot) || map.Rail(at)) continue;
                    float value = Score(at)-.4f*(r-b.Radius);
                    if (value > top && (at-b.Door).sqrMagnitude>4 && map.Routes.Reachable(Position,at,Travel.Foot))
                    { top = value; best = at; }
                    break;
                }
            }
            return best;
        }

        // Outside with a building to hold: step in when at the door and a post
        // is free, otherwise wait in cover nearby and try again.
        void Approach(Battlefield map, int tick)
        {
            bool atDoor = (Position-Building.Door).sqrMagnitude <= DoorReachSquared;
            if (tick<retry && (Post<0 || !atDoor)) return;
            retry = tick+20+Key%7;
            if (Post < 0) Post = Building.Reserve(this);
            if (Post < 0)
            {
                // Waiting outside: move round the walls if the threat is on this side.
                bool exposed = tick < alarmUntil && Vector2.Dot(Position-Building.Center,danger-Building.Center) > 0;
                if (atDoor || exposed)
                {
                    Goal=Outside(map,tick);
                    if ((Goal-Position).sqrMagnitude > 2.2f) Route(map,Goal,Duty.Moving);
                }
                return;
            }
            if (!atDoor) { ApproachPost(map,tick); return; }
            Goal=Building.Door;
            if (tick<Building.DoorFreeAt) return;
            Building.DoorFreeAt=tick+9;
            Inside = true;
            exiting = false;
            nextWatch=tick+240+Key%97;
            reached = -1;
            Way(0);
            Duty = Duty.Moving;
        }

        // Retrace the authored room path to the last common waypoint. Keep
        // the old reservation until the junction so an interrupted round
        // can always retrace the correct stairs or return to the old post.
        void BeginRound(int other)
        {
            int junction=0;
            while (junction+1<reached && junction+1<Building.Steps(other)-1 &&
                Building.Step(Post,junction+1)==Building.Step(other,junction+1) &&
                Building.Rise(Post,junction+1)==Building.Rise(other,junction+1)) ++junction;
            for (int k=reached-1;k>=junction;k--)
            {
                hall.Add(Building.Step(Post,k));
                rise.Add(Building.Rise(Post,k));
            }
            // Remain on holding duty: a round isn't a new march order.
            relief=other;
        }

        void Watch(int tick)
        {
            var outward=Building.Facing(Post);
            // Sweep, pause at the edge, then look back. Reports are snapshots,
            // not permission to track a hidden unit through the wall.
            int period=120+Key%41;
            float phase=(tick+Key*37)%period;
            float turn=32*Mathf.Clamp(Mathf.Sin(phase*(2*Mathf.PI/period))*1.35f,-1,1);
            if (RecentReport(tick) is Sighting report)
            {
                var toward=report.Position-Building.Window(Post);
                if (Vector2.Dot(toward,outward)>0) turn=Mathf.Clamp(Vector2.SignedAngle(outward,toward),-65,65);
            }
            if (Pinned) turn=0;
            Facing=Rotate(outward,Mathf.MoveTowards(Mathf.Clamp(Vector2.SignedAngle(outward,Facing),-65,65),turn,5));
            if (tick<nextWatch || Health!=Condition.Fit || PostedAt!=null) return;
            nextWatch=tick+40+Key%23;
            int other=Building.Round(this,tick);
            if (other>=0) BeginRound(other);
        }

        void Indoors(Battlefield map,int tick)
        {
            if (hall.Count > 0)
            {
                var next = hall[0];
                var delta = next-Position;
                float stride = Team.Stats.Speed*.62f*Skirmish.Step;
                if (delta.sqrMagnitude > stride*stride)
                {
                    Lift += (rise[0]-Lift)*stride/delta.magnitude;
                    TurnOnFoot(delta);
                    Velocity = delta.normalized*Team.Stats.Speed*.62f;
                    Position += Velocity*Skirmish.Step;
                    return;
                }
                Position = next;
                Lift = rise[0];
                hall.RemoveAt(0);
                rise.RemoveAt(0);
                reached = exiting || relief>=0 ? Mathf.Max(-1,reached-1) : reached+1;
                if (hall.Count > 0) return;
                if (relief>=0)
                {
                    if (Building.Holders[relief]==null && Building.Available(relief) && !UnderFire(tick) && !HasNews(tick))
                    {
                        Building.Release(this,Post);
                        Post=relief;
                        Building.Holders[Post]=this;
                    }
                    relief=-1;
                    Way(reached+1);
                    nextWatch=tick+300+Key%97;
                    return;
                }
                if (exiting)
                {
                    FinishExit(map,tick,displaced);
                    return;
                }
            }
            Velocity = Vector2.zero;
            if (Duty != Duty.Resting && Duty != Duty.Recovering) Duty = Duty.Holding;
            if (Building.CanAdapt && Duty==Duty.Holding) Watch(tick);
            else TurnOnFoot(Building.Facing(Post));
        }

        // Only the original event inflicts injury. Losing a room is not a
        // second, blanket health penalty for everybody who occupied it.
        public void Eject(Battlefield map,int tick=0)
        {
            var door = Building != null ? Building.Door : Position;
            var edge=Building!=null && Post>=0 ? Building.Window(Post)+Building.Facing(Post)*1.8f : door;
            hall.Clear();
            rise.Clear();
            var spot = edge+new Vector2(Mathf.Sin(Key*2.4f),Mathf.Cos(Key*2.4f))*.52f;
            var routes=map.Routes;
            // A window can face a fenced pocket; a later work can also block
            // the original doorstep. Never recover to an unchecked door.
            if (!routes.NearestReachable(door,spot,Travel.Foot,out spot,5) &&
                !routes.Nearest(door,Travel.Foot,out spot))
                routes.Nearest(door,Travel.Foot,out spot,Battlefield.Width);
            Previous=Position=spot;
            FinishExit(map,tick,!exiting || displaced);
        }

        void FinishExit(Battlefield map,int tick,bool forced)
        {
            Inside=exiting=displaced=Ducked=Exposed=false;
            relief=reached=-1;
            Lift=0;
            steps.Clear();
            pendingFoot=Short=Stalled=false;
            Velocity=face=Vector2.zero;
            var target=after;
            after=null;
            if (Mobile)
            {
                // Check the last known direction again in the open. A report
                // can turn the head, but only a new observation finds a contact.
                DropContact(tick);
                if (tick>=pressureUntil && RecentReport(tick) is Sighting report)
                {
                    danger=report.Position;
                    alarmUntil=Mathf.Max(alarmUntil,tick+24);
                }
                if (tick<alarmUntil)
                {
                    glanceUntil=tick+20;
                    TurnOnFoot(danger-Position);
                }
                if (forced)
                {
                    // A lost room has no ordered destination. Spread along the
                    // remaining walls, or reassess the ground around the rubble.
                    Goal=Building is { Collapsed:false } ? Outside(map,tick) : Position;
                    nextCover=tick+Key%6;
                }
            }
            Abandon();
            destination=Position;
            if (!Mobile) { Goal=Position; Duty=Duty.Recovering; return; }
            Duty=Duty.Waiting;
            if (target!=null && !target.Collapsed) Hold(map,target,LastOrder);
            else if (target!=null) Goal=Position;
            else if (Goal!=Position) Route(map,Goal,Team.Party>=0 ? Duty.Returning : Duty.Moving);
        }
    }
}
