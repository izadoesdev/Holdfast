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
        public readonly string Model, Name;
        public readonly Vector2 Center;
        public readonly float Yaw, Radius;
        // Door is the walkable step outside the opening, Doorway the first step in.
        public readonly Vector2 Door, Doorway;
        readonly Vector2[] posts, facings;
        readonly Vector2 half;
        readonly float cos, sin;
        internal readonly Person[] Holders;
        public int Fortification { get; internal set; }
        // Height of the floor people hold: the platform of a watchtower.
        public readonly float Floor;
        // Roof line for labels and picking.
        public float Height => Model switch
        {
            "Hangar" => 6.4f, "Watchtower" => 7.2f, "Bunker" => 1.9f, "MGNest" => 1.6f, _ => 5.3f
        };
        public float Integrity { get; internal set; } = 1;
        public bool Collapsed => Integrity <= 0;
        public bool Damaged => Integrity < .5f;
        // Side and number of people inside right now. Physical truth: views
        // read it only for the player's own garrisons.
        public int Side { get; internal set; }
        public int Inside { get; internal set; }
        public int Capacity => Collapsed ? 0 : posts.Length;
        public Vector2 Post(int i) => posts[i];
        public Vector2 Facing(int i) => facings[i];
        public Vector2 Corner(int i) =>
            FromModel(new Vector2(i == 0 || i == 3 ? -half.x : half.x,i < 2 ? -half.y : half.y));
        // Where someone at a post looks out: just beyond the wall at the window,
        // or over the low rubble of a ruin.
        public Vector2 Window(int i) => posts[i]+facings[i]*(Model == "Ruin" ? 1.6f : Model == "MGNest" || Model == "Watchtower" ? .6f : 1.05f);

        public static bool Enterable(string model) =>
            model == "Farm" || model == "Mill" || model == "Barn" || model == "Hangar" || model == "Ruin";

        internal Structure(int id, string model, string name, Vector2 center, float yaw, float radius, Routes routes, Vector2 anchor)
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
            half = Layout(model,layout);
            posts = new Vector2[layout.Count];
            facings = new Vector2[layout.Count];
            for (int i = 0; i < layout.Count; ++i)
            {
                posts[i] = FromModel(layout[i].at);
                facings[i] = (FromModel(layout[i].at+layout[i].facing)-posts[i]).normalized;
            }
            Holders = new Person[posts.Length];
            Doorway = FromModel(new Vector2(0,-half.y+.45f));
            Door = Doorstep(routes,anchor);
            // A watchtower's deck; a bunker's floor is dug a metre below the ground.
            Floor = model == "Watchtower" ? 4.6f : model == "Bunker" ? -1 : 0;
            Fortification = model == "Bunker" ? Fortified : model == "MGNest" ? 1 : 0;
        }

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
            routes.Nearest(FromModel(new Vector2(0,-Radius-1.2f)),Travel.Foot,out var door,4);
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

        public bool Contains(Vector2 world, float margin = 0)
        {
            var p = ToLocal(world);
            return Mathf.Abs(p.x) <= half.x+margin && Mathf.Abs(p.y) <= half.y+margin;
        }

        // Firing posts sit half a metre inside each window, facing out. The
        // window positions match the Blender layouts in valley.py and district.py.
        static Vector2 Layout(string model, List<(Vector2, Vector2)> posts)
        {
            void Window(float x, float z, float fx, float fz) =>
                posts.Add((new Vector2(x-fx*.55f,z-fz*.55f),new Vector2(fx,fz)));
            switch (model)
            {
                case "Barn":
                    foreach (float z in new[]{-1.6f,1.6f}) { Window(-3.9f,z,-1,0); Window(3.9f,z,1,0); }
                    foreach (float x in new[]{-2.4f,0,2.4f}) Window(x,3.37f,0,1);
                    Window(-1.6f,-3.37f,0,-1); Window(1.6f,-3.37f,0,-1);
                    return new Vector2(3.9f,3.37f);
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
                default:
                    float hx = model == "Mill" ? 3.1f : 2.845f, hz = 2.85f;
                    foreach (float z in new[]{-1.604f,0,1.604f}) { Window(-hx,z,-1,0); Window(hx,z,1,0); }
                    Window(-1.947f,-hz,0,-1); Window(1.947f,-hz,0,-1);
                    Window(-1.5f,hz,0,1); Window(1.5f,hz,0,1);
                    return new Vector2(hx,hz);
            }
        }

        // Claim a post for someone outside. No one shares a building with the other side.
        internal int Reserve(Person p)
        {
            if (Collapsed) return -1;
            int free = -1;
            for (int i = 0; i < Holders.Length; ++i)
            {
                var other = Holders[i];
                if (other == p) return i;
                if (other == null) { if (free < 0) free = i; }
                else if (other.Team.Side != p.Team.Side) return -1;
            }
            if (free >= 0) Holders[free] = p;
            return free;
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

        // Steady inside an intact building; sandbags and timber make it steadier.
        // As the walls come down the people inside are as exposed as in the open.
        internal float StrainRate(float exposed) =>
            Mathf.Lerp(exposed,-.049f-.014f*Fortification,Integrity);
    }

    public sealed partial class Skirmish
    {
        public IReadOnlyList<Structure> Structures => Map.Structures;

        // How hard each kind of unit presses a building it can see: rifles chip
        // at walls, a carrier's cannon and a drone's charge break them.
        static float Weight(Role role) => role switch
        {
            Role.Warden => 4, Role.Kite => 2.5f, Role.Guard => .45f, _ => .35f
        };

        // Fire from anyone hostile who can see an occupied building wears it
        // down. Fortification slows the damage; at zero it collapses on the
        // people inside.
        void Siege()
        {
            foreach (var b in Map.Structures)
            {
                b.Census();
                if (!Started || b.Inside == 0 || b.Collapsed || Ticks%10 != 0) continue;
                float pressure = 0;
                foreach (var p in people)
                {
                    if (p.Team.Side == b.Side || !p.Mobile || p.Team.Safe || p.Team.Isolated || p.Building == b && p.Inside) continue;
                    if ((p.Position-b.Center).sqrMagnitude > 34*34) continue;
                    var from = p.Inside ? p.Building.Window(p.Post) : p.Position;
                    if (!Map.ClearView(from,p.Team.Stats.Eye,b.Center,2.6f,p.Inside ? p.Building : null,b)) continue;
                    pressure += Weight(p.Team.Role);
                }
                if (pressure <= 0) continue;
                b.Integrity = Mathf.Max(0,b.Integrity-.0035f*pressure*(1-.3f*b.Fortification)*10*Step);
                if (b.Collapsed) Collapse(b);
            }
        }

        void Collapse(Structure b)
        {
            foreach (var p in b.Holders)
            {
                if (p == null || p.Building != b) continue;
                if (p.Inside) p.Eject(Map,true);
                else p.Forget();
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
            Transmit(blue[g.Id],Intent.Garrison,b.Door,"Hold "+b.Name,null,b);
            return true;
        }

        public string FortifyError(Structure b, Group selected = null)
        {
            if (b == null || b.Collapsed) return "Nothing left to fortify";
            if (b.Fortification >= Structure.Fortified && !b.Damaged) return b.Name+" is fully fortified";
            foreach (var w in WorksInProgress) if (w.Building == b) return "Already being fortified";
            if (Worker(Works.Fortify,b.Door,selected) == null) return "Need available engineers";
            if (Supplies < Structure.Price) return $"Need {Structure.Price} supplies";
            return null;
        }

        // Engineers sandbag the windows, then shore and board them. Each visit
        // also patches the walls back to full strength.
        public string Fortify(Structure b, Group selected = null)
        {
            string error = FortifyError(b,selected);
            if (error != null) return error;
            var job = new Assignment { Type = Works.Fortify, Start = b.Center, End = b.Center, Paid = Structure.Price,
                Reach = b.Radius+1.3f, Building = b };
            Supplies -= job.Paid;
            WorksInProgress.Add(job);
            Transmit(blue[Worker(Works.Fortify,b.Door,selected).Id],Intent.Work,b.Center,"Fortify "+b.Name,job);
            return null;
        }

        // People inside who cannot walk are brought out to the door when their
        // section leaves; from there the usual rescue rules apply.
        void Evacuate(Section s)
        {
            foreach (var p in s.People)
                if (!p.Mobile && p.Inside) p.Eject(Map,false);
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
        Structure after;
        bool exiting;
        int retry;

        public bool Hold(Battlefield map, Structure building, int number)
        {
            if (number < LastOrder || building.Collapsed) return false;
            LastOrder = number;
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
            if (!Mobile || patient != null || Duty == Duty.SeekingShelter || Duty == Duty.Resting) return true;
            return Route(map,building.Door,Duty.Moving);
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

        // Someone still on the way to a building that is no longer there.
        public void Forget() => Abandon();

        void Abandon()
        {
            Building?.Release(this,Post);
            Building = null;
            Post = -1;
        }

        void Exit()
        {
            exiting = true;
            hall.Clear();
            hall.Add(Building.Doorway);
            hall.Add(Building.Door);
            Duty = Duty.Moving;
        }

        void Return()
        {
            exiting = false;
            after = null;
            hall.Clear();
            hall.Add(Building.Post(Post));
        }

        // Outside with a building to hold: step in when at the door and a post
        // is free, otherwise wait in cover nearby and try again.
        void Approach(Battlefield map, int tick)
        {
            bool atDoor = (Position-Building.Door).sqrMagnitude <= 2.6f;
            if (!atDoor && tick < retry) return;
            retry = tick+20;
            if (Post < 0) Post = Building.Reserve(this);
            if (Post < 0)
            {
                if (atDoor) Route(map,map.Shelter(Building.Door,Key),Duty.Waiting);
                return;
            }
            if (!atDoor) { Route(map,Building.Door,Duty.Moving); return; }
            Inside = true;
            exiting = false;
            hall.Clear();
            hall.Add(Building.Doorway);
            hall.Add(Building.Post(Post));
            Duty = Duty.Moving;
        }

        // Inside walls there is no route grid: walk straight between door and post.
        void Indoors(Battlefield map)
        {
            if (hall.Count > 0)
            {
                var next = hall[0];
                var delta = next-Position;
                float stride = Team.Stats.Speed*.62f*Skirmish.Step;
                if (delta.sqrMagnitude > stride*stride)
                {
                    Facing = delta.normalized;
                    Velocity = Facing*Team.Stats.Speed*.62f;
                    Position += Velocity*Skirmish.Step;
                    return;
                }
                Position = next;
                hall.RemoveAt(0);
                if (hall.Count > 0) return;
                if (exiting)
                {
                    Inside = exiting = false;
                    var target = after;
                    after = null;
                    Abandon();
                    if (target != null)
                    {
                        Building = target;
                        Post = target.Reserve(this);
                        Goal = target.Door;
                    }
                    Route(map,Goal,Team.Party >= 0 ? Duty.Returning : Duty.Moving);
                    return;
                }
            }
            Velocity = Vector2.zero;
            Facing = Building.Facing(Post);
            if (Duty != Duty.Resting && Duty != Duty.Recovering) Duty = Duty.Holding;
        }

        // Out through the door, hurt if the building came down on them.
        public void Eject(Battlefield map, bool hurt)
        {
            var door = Building != null ? Building.Door : Position;
            Inside = exiting = false;
            hall.Clear();
            steps.Clear();
            after = null;
            Abandon();
            var spot = door+new Vector2(Mathf.Sin(Key*2.4f),Mathf.Cos(Key*2.4f))*(.6f+Key%3*.5f);
            map.Routes.Nearest(spot,Travel.Foot,out spot,5);
            Previous = Position = spot;
            Velocity = Vector2.zero;
            if (hurt)
            {
                Health = Health == Condition.Fit || Health == Condition.Exhausted ? Condition.Injured : Condition.Unable;
                ++Injuries;
                Strain = .6f;
                Aid = 0;
            }
            Duty = Mobile ? Duty.Waiting : Duty.Recovering;
        }
    }
}
