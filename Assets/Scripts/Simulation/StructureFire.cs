using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A house on fire, by the laws in Laws.Burning.cs. It burns behind the openings that have caught.
    internal sealed class StructureFire
    {
        internal readonly List<(int post,int tick)> Vents=new();
        // Openings nobody can stand at, one bit each, and how much of the fire a crew has under control.
        internal ulong Closed;
        internal float Wet;

        // Flames break through the dust over the fallen house, then fade with the remaining fuel.
        internal static (float age,float heat,float width) Smoulder(Structure ruin,float ticks)
        {
            float age=ticks*Skirmish.Step-1.3f, left=ruin.Embers*Skirmish.Step-1.3f-age;
            float heat=age<=0 || left<=0 ? 0 : Mathf.SmoothStep(0,1,left/8);
            return (age,heat,Mathf.Clamp(.3f*Mathf.Sqrt(ruin.Half.x*ruin.Half.y),1,1.6f));
        }
        internal static float BreakThrough(float age) => Mathf.SmoothStep(0,1,(age-4)/4);

        internal static Vector3 Mouth(Structure b,int i) =>
            b.Port(i).World(b.Foundation+b.Floor+b.Storey(i)+b.PortHeight(i));

        // Its smoke that blocks the view gathers a little outside of that.
        internal static Vector3 Plume(Structure b,int i) => Mouth(b,i)+b.Facing(i).World(0)*.55f;

        // The middle of its sill.
        internal static Vector3 Sill(Structure b,int i) =>
            b.Port(i).World(b.Foundation+b.Floor+b.Storey(i)+b.SillHeight(i));

        internal static float Seconds(float ticks) => ticks*Skirmish.Step;

        // What the air through one opening can feed, and what the room behind it gives by now.
        internal static float Air(Structure b,int post) => Laws.VentedFire(2*b.PortHalfWidth(post),Laws.Glass);
        static float Room(Structure b,(int post,int tick) vent,float tick) =>
            Mathf.Min(Air(b,vent.post),Laws.FireGrowth(Mathf.Max(0,Seconds(tick-vent.tick))));

        // The floor behind the openings that have caught. In a block the fire stays in the flat.
        internal float Floor(Structure b)
        {
            int storeys=0, lit=0;
            foreach (var vent in Vents) storeys|=1<<b.Level(vent.post);
            for (;storeys!=0;storeys&=storeys-1) ++lit;
            float each=4*b.Half.x*b.Half.y;
            if (b.Tower) each=Mathf.Min(each,Laws.Dwelling*Laws.Dwelling);
            return each*lit;
        }

        // The share of what can burn that is still there.
        internal float Left(Structure b) => 1-b.Burnt/(Laws.FireLoad*Floor(b));

        // All the rooms together, before water, in megawatts: what comes through the openings, but no more than the floor
        // gives, and less once most of it is gone.
        float Heat(Structure b,float rooms) => Mathf.Min(rooms,Laws.FloorHeat*Floor(b))*Laws.FireDying(Left(b));

        internal float Rooms(Structure b,float tick)
        {
            float rooms=0;
            foreach (var vent in Vents) rooms+=Room(b,vent,tick);
            return rooms;
        }

        internal float Megawatts(Structure b,float tick) => Heat(b,Rooms(b,tick))*(1-Wet);

        // What the air through all of its openings feeds, and what the whole house gives at most.
        static (float air,float most) Whole(Structure b)
        {
            float air=0;
            for (int i=0;i<b.Holders.Length;i++) if (!b.IsRoof(i) && b.HasPort(i)) air+=Air(b,i);
            return (air,Mathf.Min(air,Laws.FloorHeat*4*b.Half.x*b.Half.y*b.Levels));
        }

        // How far over an opening its flames stand once the whole house burns.
        internal static float Above(Structure b,int post)
        {
            var (air,most)=Whole(b);
            return Laws.WindowFlame(Air(b,post)*most/air,2*b.PortHalfWidth(post),Laws.Glass);
        }

        // How hard it burns behind one opening, of what its air can feed.
        internal float Flame(Structure b,(int post,int tick) vent,float tick)
        {
            float rooms=Rooms(b,tick);
            return Flame(b,vent,tick,rooms,Heat(b,rooms)*(1-Wet));
        }

        // The same for whoever asks about every opening of one house: all its rooms together are counted once.
        internal static float Flame(Structure b,(int post,int tick) vent,float tick,float rooms,float megawatts) =>
            rooms<=0 ? 0 : Room(b,vent,tick)/Air(b,vent.post)*megawatts/rooms;

        // Divide the actual output between windows. The fuel limit and the hose apply once to the house.
        internal void Radiate(Structure b,Battlefield map,int tick)
        {
            float rooms=Rooms(b,tick), heat=Heat(b,rooms)*(1-Wet);
            if (heat<=0) return;
            float air=0;
            foreach (var vent in Vents) air+=Air(b,vent.post);
            float peak=Heat(b,air)*(1-Wet);
            foreach (var vent in Vents)
            {
                float power=heat*Room(b,vent,tick)/rooms;
                float full=peak*Air(b,vent.post)/air;
                map.HotWindows.Add((b,Mouth(b,vent.post),b.Facing(vent.post),Laws.SkinRangeSquared(power),
                    Laws.SkinRangeSquared(Mathf.Max(power,full))));
            }
        }

        // For how many ticks it would go on at its height by itself: evenly, and twice as long for the last 30 %.
        internal int Lasts(Structure b)
        {
            float air=0, floor=Floor(b), left=Mathf.Max(0,Left(b));
            foreach (var vent in Vents) air+=Air(b,vent.post);
            return Mathf.RoundToInt(Laws.FireLoad*floor*(Mathf.Max(0,left-.3f)+2*Mathf.Sqrt(.3f*Mathf.Min(.3f,left)))/
                (Mathf.Min(air,Laws.FloorHeat*floor)*Laws.BlazeClock*Skirmish.Step));
        }

        // Where something set it alight: the opening nearest to it.
        internal void Kindle(Structure b,int tick,Vector3 hit)
        {
            int nearest=-1;
            float best=float.MaxValue;
            for (int i=0;i<b.Holders.Length;i++)
            {
                if (b.IsRoof(i) || !b.HasPort(i)) continue;
                float distance=(Mouth(b,i)-hit).sqrMagnitude;
                if (distance<best) { nearest=i; best=distance; }
            }
            if (nearest>=0 && !Vents.Exists(vent=>vent.post==nearest)) Vents.Add((nearest,tick));
        }

        // Along the storey, up from window to window, and down where the boards of the floor above give way.
        void Spread(Structure b,int tick)
        {
            int lit=Vents.Count;
            for (int i=0;i<b.Holders.Length;i++)
            {
                if (b.IsRoof(i) || !b.HasPort(i) || !b.Available(i) || Vents.Exists(vent=>vent.post==i)) continue;
                for (int j=0;j<lit;j++)
                {
                    var (post,since)=Vents[j];
                    int up=b.Level(i)-b.Level(post);
                    float way=(b.Port(i)-b.Port(post)).magnitude;
                    if (b.Tower && (b.Port(i)-b.Port(Vents[0].post)).magnitude>Laws.Dwelling ||
                        up<0 && b.Underfoot(b.Level(post))!="boards" ||
                        Seconds(tick-since)<way/Laws.FireCreeps+(up>0 ? Laws.FireClimbs : up<0 ? Laws.TimberStands : 0)) continue;
                    Vents.Add((i,tick));
                    break;
                }
            }
        }

        // Smoke drives everybody out of the dwelling that burns, and from above it, where the stairs lead through it.
        ulong Stifled(Structure b,int tick)
        {
            ulong closed=0;
            for (int i=0;i<b.Holders.Length;i++)
                foreach (var (post,since) in Vents)
                {
                    int up=b.Level(i)-b.Level(post);
                    if (Seconds(tick-since)<(i==post ? 1 : Laws.Stifles) || up<0 || up>0 && b.Tower ||
                        up==0 && (b.Port(i)-b.Port(post)).magnitude>Laws.Dwelling) continue;
                    closed|=1ul<<i;
                    break;
                }
            return closed;
        }

        // Whether he stands in smoke that has had time to kill. Whoever is on his way is through before it does.
        internal bool Smothers(Structure b,Person p,int tick)
        {
            if (!p.Inside || !p.Mobile || p.OnTheMove) return false;
            int level=Mathf.Min(b.LevelAt(p.Lift),b.Levels-1);
            var at=p.AtPost ? b.Port(p.Post) : p.Position;
            foreach (var (post,since) in Vents)
                if (Seconds(tick-since)>=Laws.Smothers && (b.Level(post)==level ?
                    (b.Port(post)-at).magnitude<=Laws.Dwelling : b.Level(post)<level && !b.Tower)) return true;
            return false;
        }

        // How long a fire at its height takes to bring the house down.
        static float Stands(Structure b) => b.Tower ? Laws.ConcreteStands : b.Walling switch
        {
            "crete" => Laws.ConcreteStands,
            "timber" or "log" or "Mill" => Laws.TimberStands,
            _ => Laws.BrickStands
        };

        // Only last tick's work cools the fire. Burning must not renew the incoming-fire stall.
        internal bool Step(Structure b,Battlefield map,int tick,bool cooling)
        {
            const int second=Production.TicksPerSecond;
            float heat=Heat(b,Rooms(b,tick));
            b.Burnt+=heat*(1-Wet)*Laws.BlazeClock*Skirmish.Step;
            // What burns at that heat. One jet is all a crew has, and a fire beyond it burns on.
            float floor=heat/Laws.FloorHeat;
            if (cooling && floor<=Laws.JetMasters) Wet+=floor<=0 ? 1 : Skirmish.Step/Laws.Quenches(floor);
            if (Wet>=1 || Left(b)<=.001f) { b.Fire=null; return false; }
            int age=tick-Vents[0].tick;
            if (age%second!=0) return false;
            ulong before=Closed;
            if (!cooling) Spread(b,tick);
            Closed=Stifled(b,tick);
            if (age>=2*second && (age-2*second)%(SmokeCloud.Lifetime/2)==0)
                map.AddSmoke(Plume(b,Vents[^1].post),tick);
            if (b.PendingDamage==0)
            {
                b.Integrity=Mathf.Max(0,b.Integrity-heat*(1-Wet)/(Whole(b).most*Stands(b)));
            }
            return before!=Closed;
        }

        // The opening of a neighbour that the flames on this wall have heated long enough. Timber burns on its whole
        // face, other walls only as far as flames come out of the windows and stand over them.
        internal int Reaches(Structure b,Structure next,int tick)
        {
            const float furthest=15;
            float apart=b.Half.magnitude+next.Half.magnitude+furthest, height=b.WallHeight-b.Floor;
            if ((next.Center-b.Center).sqrMagnitude>apart*apart) return -1;
            for (int face=0;face<4;face++)
            {
                bool across=face>=2;
                float side=face%2==0 ? -1 : 1, wide=2*(across ? b.Half.y : b.Half.x), flames=0;
                int all=0, lit=0;
                for (int i=0;i<b.Holders.Length;i++) if (Opens(i)) all++;
                foreach (var vent in Vents)
                {
                    if (!Opens(vent.post) || Seconds(tick-vent.tick)<Laws.CatchesAfter) continue;
                    lit++;
                    float burns=Flame(b,vent,tick), glass=2*b.PortHalfWidth(vent.post);
                    flames+=burns*glass*(Laws.Glass+Laws.WindowFlame(burns*Air(b,vent.post),glass,Laws.Glass));
                }
                if (lit==0) continue;
                float share=Stands(b)==Laws.TimberStands ? (float)lit/all : Mathf.Min(1,flames/(wide*height));
                float reach=Laws.LightsNext(wide*height,share*Laws.FireDying(Left(b))*(1-Wet));
                int nearest=-1;
                for (int i=0;i<next.Holders.Length;i++)
                {
                    if (next.IsRoof(i) || !next.HasPort(i)) continue;
                    var at=b.ToLocal(next.Port(i));
                    float gap=(across ? at.x*side-b.Half.x : at.y*side-b.Half.y);
                    float past=Mathf.Max(0,Mathf.Abs(across ? at.y : at.x)-wide/2);
                    float far=Mathf.Sqrt(gap*gap+past*past);
                    if (gap<=0 || far>reach || Vector2.Dot(next.Facing(i),b.Center-next.Port(i))<=0) continue;
                    reach=far;
                    nearest=i;
                }
                if (nearest>=0) return nearest;

                bool Opens(int i)
                {
                    var way=b.ToLocal(b.Center+b.Facing(i));
                    return !b.IsRoof(i) && b.HasPort(i) && (across ? way.x : way.y)*side>.7f;
                }
            }
            return -1;
        }

        internal void State(ref Skirmish.LanHash h,int id,bool cooling)
        {
            h.Add(id); h.Add(Wet); h.Add(Closed); h.Add(cooling);
            h.Add(Vents.Count);
            foreach (var vent in Vents) { h.Add(vent.post); h.Add(vent.tick); }
        }
    }

    public sealed partial class Skirmish
    {
        // A house that has burnt out has nothing left to burn until it is repaired.
        internal static void Kindle(Structure b,int tick,Vector3 hit)
        {
            var fire=b.Fire ?? new StructureFire();
            fire.Kindle(b,tick,hit);
            if (fire.Vents.Count==0 || fire.Left(b)<=.05f) return;
            b.Fire=fire;
            b.Alter();
        }

        bool FightingFire(Structure b,int tick)
        {
            foreach (var force in sides)
                foreach (var job in force.Works)
                    if (job.Building==b && job.LastWorkTick==tick) return true;
            return false;
        }

        bool Burn(Structure b)
        {
            if (b.Fire is not { } fire) return false;
            bool open=fire.Closed==0, closed=fire.Step(b,Map,Ticks,FightingFire(b,Ticks-1));
            if (open && closed && b.Side!=0) Desk(b.Side).LogAt(Ticks,DeskUpdate.Damaged,b.Name+" on fire",true,b.Center);
            if (b.Fire==null || (Ticks-fire.Vents[0].tick)%Production.TicksPerSecond!=0) return closed;
            foreach (var p in b.Holders) Smother(p);
            if (b.Raid is { } raid) foreach (var p in raid.Men) if (p.Building==b) Smother(p);
            foreach (var next in Map.Structures)
                if (next!=b && next.CanAdapt && next.Fire==null && next.Burnt==0 && next.Fortification<Structure.Fortified &&
                    fire.Reaches(b,next,Ticks) is >=0 and var post) Kindle(next,Ticks,StructureFire.Mouth(next,post));
            return closed;

            // His comrades drag him out.
            void Smother(Person p)
            {
                if (p==null || !fire.Smothers(b,p,Ticks)) return;
                p.Wound(true,Ticks,source:new HitSource(null,BattleCause.Fire));
                if (!p.Mobile && p.Building==b) p.LosePost(Map,Ticks);
            }
        }

        internal void HashFire(ref LanHash h)
        {
            foreach (var b in Map.Structures)
            {
                if (b.Burnt>0) { h.Add(b.Id); h.Add(b.Burnt); }
                b.Fire?.State(ref h,b.Id,FightingFire(b,Ticks));
            }
            h.Add(-1);
        }
    }
}
