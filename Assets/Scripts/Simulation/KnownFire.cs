using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Force
    {
        internal KnownFire Known;
    }

    // The fire a side has heard of, as somebody weighs it who has to pass: a step costs its time and what the reported
    // weapons that see it are expected to take from his unit there, counted in the time that unit has to live. The
    // desk's reports and the ground as his side knows it are all it uses: a tent nobody has seen hides him from no gun.
    // What a weapon sees from the place reported is worked out where a road is looked for, and kept until the ground
    // there changes.
    internal sealed class KnownFire
    {
        readonly Battlefield map;
        readonly Force own;
        readonly CommandPost desk;
        [LanLocal("The armies of the match, compared there.")] readonly Force[] armies;
        // Its own, since what is drawn for a player must not touch the match.
        [LanLocal("Read anew from the armies before every use.")] readonly Battlefield.SurveyMask known;

        internal KnownFire(Battlefield map,Force own,CommandPost desk,params Force[] armies)
        {
            this.map=map;
            this.own=own;
            this.desk=desk;
            this.armies=armies;
            known=new(map);
            columns=map.Size.Width/Grain+1;
        }

        // ---- What one traveller has to fear ----

        // A cell of the map of danger, in metres. Four of them make a block of the guide's.
        internal const int Grain=4;
        internal static Vector2Int Cell(Vector2 at) => Vector2Int.FloorToInt(at/Grain);

        struct Gun
        {
            internal Vector2 At;
            internal float Reach2;
            [LanLocal("Rebuilt from the reported height for each look")] internal float Eye;
            internal View Sight;
            // By the plate it strikes, for each cell of distance: hits a second and what each of them breaks.
            internal (float hits,byte damage)[] Front,Side,Rear;
            // How long it stays within eight metres of the report, and the seconds that have passed since.
            internal (float median,float shape) Stay;
            internal float Age;
            [LanLocal("Rebuilt from reports for each road")] internal Barrel? CrewGun;
            // Not a weapon but whoever may notice a squad that sneaks past.
            [LanLocal("Rebuilt from reports for each road")] internal bool Eyes;
        }

        Gun[] guns=new Gun[16];
        // What a hit of that damage costs him, in percent of his time. The last one is for a round through the cab.
        readonly float[] worth=new float[Seat+1];
        const int Cab=31, Seat=Cab+1;
        // What being watched costs a squad that sneaks: once found, its raid is lost.
        [LanLocal("Set with what a hit costs")] float noticed;
        [LanLocal("Current traveller's last roll call")] Group traveller;
        int count, x0, y0, x1, y1;
        bool plates;
        Vector2 start;
        // Which corner of a block the guide asks about: the far one, so that it is the same with the map turned round.
        int farX, farY;
        // Metres a second, and the metres of road he covers in the time his unit has to live.
        float speed, life;
        VehicleSpec hull;
        // What a step costs him in each cell he has asked about, for every way he can head.
        readonly Dictionary<int,int> paces=new();
        readonly int columns;

        // An army's income replaces its losses. So a unit lasts as long, on average, as the army takes to earn itself again.
        // Where a runner is all that is left of it, that is the runner.
        float Lifetime(int price)
        {
            float worth=0;
            foreach (var unit in desk.Units) if (unit.Ready) worth+=unit.Stats.CostFor(unit.Equipment);
            return Mathf.Max(worth,price)/own.Inbound.StoresPerSecond(own.Inbound.Fleet);
        }

        // The reported weapons that can hurt him between here and there, or null if there are none. A detour can lead
        // half the distance aside. With a road, only those that reach the rest of it.
        internal KnownFire For(Profile who,Faction equipment,int injuries,int cabHits,in OrderDetails order,Vector2 from,Vector2 to,
            List<Vector2> road=null,int next=0,int unit=-1,bool sneaks=false,Section squad=null,bool wary=false)
        {
            // Whoever walks beside armour keeps to its road.
            if (who.Human && order.Escort!=0 && desk.Units[order.Escort-1] is { LostAt:<0, HasReports:true } armour &&
                armour.Details.Escort==order.Escort)
                (who,equipment,injuries,cabHits,unit)=(armour.Stats,armour.Equipment,armour.Reports[0].Injuries,armour.Reports[0].Crew.CabHits,armour.Id);
            Allow(-1);
            traveller=!who.Human && (uint)unit<desk.Units.Count && desk.Units[unit].HasReports ? desk.Units[unit] : null;
            count=0;
            paces.Clear();
            began=turn;
            plates=!who.Human;
            start=from;
            (farX,farY)=(to.x>from.x ? Grain : 0,to.y>from.y ? Grain : 0);
            x0=y0=int.MaxValue;
            x1=y1=int.MinValue;
            hull=who.VehicleFor(equipment);
            int now=map.Routes.Tick;
            float light=sneaks ? map.SightShare(now) : 1, rise=sneaks ? Laws.KneelingEye : who.Eye;
            float way=(to-from).magnitude, aside=.5f*way;
            speed=hull!=null ? 1/hull.DriveTime(1) : Mathf.Max(1,way)/Laws.MarchTime(who.Speed,Mathf.Max(1,way));
            Vector2 low=from, high=from;
            for (int i=next;i<road?.Count;i++) (low,high)=(Vector2.Min(low,road[i]),Vector2.Max(high,road[i]));
            if (known.Refresh(armies,own.Side))
                foreach (var view in views) view.Forget();
            var task=order;
            void Fear(in Sighting seen)
            {
                if (squad!=null && !squad.Threatening(seen)) return;
                if (!Person.FiringPlatform(seen.Stats,seen.Airborne) || desk.Withdrawn(seen) || !seen.Located(now)) return;
                // Which end he shows them he settles as if any squad had a launcher. From afar nobody can tell.
                var stats=wary && seen.Stats.Human ? Profile.Roster[(int)Role.AntiArmor] : seen.Stats;
                float away=road!=null ? (Vector2.Max(low,Vector2.Min(high,seen.Position))-seen.Position).magnitude :
                    (Battlefield.NearestOnLine(seen.Position,from,to)-seen.Position).magnitude-aside;
                // By the time he is there it may have driven up.
                float closer=wary && !seen.Stats.Human ? seen.Vehicle.OffRoadSpeed*way/speed : 0;
                if (away>(seen.Stats.Human ? Person.SniperRange : VehicleLibrary.ArmorRange)+closer) return;
                // The defenders of the place are what an attack goes in for.
                if (task.Attacking(seen,now)) return;
                // Nor does anybody fire out of a house that our own people hold, whatever the last report from it says.
                if (map.StructureAt(seen.Position) is { Contested:false } held && held.Side==own.Side) return;
                var house=seen.Post<0 ? null : map.StructureAt(seen.Position);
                int post=house==null ? -1 : Commander.ReportedWindow(house,seen);
                if (seen.Post>=0 && post<0) return;
                bool onGun=post>=0 && house.GunPost(post) && !Profile.IsLauncher(seen.Shape);
                var issue=seen.ObservedEquipment ?? Faction.Union;
                var stay=Laws.ReportSpread(seen,8);
                int first=count;
                float longest=0;
                for (int i=Barrel.Count(stats,issue)-1;i>=0;i--)
                {
                    if (i>0 && seen.Vehicle is { } rig && !rig.Secondary[i-1].CanEngage(hull?.Armored==true)) continue;
                    var barrel=new Barrel(stats,issue,i,onGun);
                    bool crew=barrel.Small && hull?.Armored==true;
                    if (crew && (traveller==null || traveller.Reports[0].Mount.occupied==0)) continue;
                    var side=Table(stats,issue,i,onGun,who,equipment,1);
                    float reach=map.SightLimit(now,(side.Length-1)*Grain+closer);
                    if (side.Length==0 || reach<=0 || away>reach) continue;
                    longest=Mathf.Max(longest,reach);
                    if (count==guns.Length) System.Array.Resize(ref guns,count*2);
                    guns[count++]=new Gun { At=seen.Position, Reach2=reach*reach, Side=side,
                        Front=plates ? Table(stats,issue,i,onGun,who,equipment,0) : side,
                        Rear=plates ? Table(stats,issue,i,onGun,who,equipment,2) : side,
                        CrewGun=crew ? barrel : null, Stay=stay, Age=Mathf.Max(0,now-seen.At)*Skirmish.Step };
                }
                if (sneaks && map.SightLimit(now,seen.FindsCrouched(light)) is var sight && away<=sight)
                {
                    longest=Mathf.Max(longest,sight);
                    if (count==guns.Length) System.Array.Resize(ref guns,count*2);
                    guns[count++]=new Gun { At=seen.Position, Reach2=sight*sight, Eyes=true, Stay=stay, Age=Mathf.Max(0,now-seen.At)*Skirmish.Step };
                }
                if (count==first) return;
                var view=From(seen.Position,post<0 ? null : house,post,seen.Stats.Eye+seen.FlightHeight,rise,longest);
                for (int i=first;i<count;i++) (guns[i].Sight,guns[i].Eye)=(view,seen.Stats.Eye+seen.FlightHeight);
                x0=Mathf.Min(x0,Mathf.FloorToInt(seen.Position.x-longest));
                y0=Mathf.Min(y0,Mathf.FloorToInt(seen.Position.y-longest));
                x1=Mathf.Max(x1,Mathf.CeilToInt(seen.Position.x+longest));
                y1=Mathf.Max(y1,Mathf.CeilToInt(seen.Position.y+longest));
            }
            foreach (var pair in desk.Contacts) Fear(pair.Value);
            // What his own squad has seen or been told, before headquarters has it.
            for (int i=0;i<squad?.People.Length;i++)
                if (squad.People[i].RecentReport(now) is Sighting heard && !(desk.Contacts.TryGetValue(heard.Key,out var told) && told.Located(now)) &&
                    System.Array.FindIndex(squad.People,p=>p.RecentReport(now)?.Key==heard.Key)==i) Fear(heard);
            if (count==0) return null;
            // A road can come in from beyond the edge of the map, or end on it. Nobody weighs the ground out there.
            (x0,y0,x1,y1)=(Mathf.Max(x0,0),Mathf.Max(y0,0),Mathf.Min(x1,map.Size.Width-1),Mathf.Min(y1,map.Size.Height-1));
            Price(who,equipment,injuries,cabHits);
            return this;
        }

        void Price(Profile who,Faction equipment,int injuries,int cabHits)
        {
            float percent=100*Lifetime(who.CostFor(equipment));
            life=percent/100*speed;
            noticed=percent/Laws.SearchTime;
            if (hull==null) { worth[1]=percent*Laws.LostPerHit/who.Members; return; }
            // As shares of the whole: a hull loses its repair until a hit finishes it, and then all it was still worth.
            float repair=who.RepairCostFor(equipment)/(float)who.CostFor(equipment), left=Mathf.Max(0,1-injuries*repair);
            for (int damage=1;damage<Cab;damage++)
                worth[damage]=percent*(damage>=hull.Durability-injuries ? left : damage*repair);
            // It takes several rounds through the cab to stop a soft vehicle.
            worth[Cab]=percent*left/Mathf.Max(1,hull.CabHitsToDisable-cabHits);
            worth[Seat]=percent*Laws.LostPerHit/Mathf.Max(1,who.PersonnelFor(equipment));
        }

        // Nobody goes a hundred metres round for one. The search also counts in whole numbers.
        const int Most=100*100;

        // What a step here costs somebody heading that way, in percent of the time it takes.
        internal int Pace(int x,int y,float dx,float dy,Vector2? sample=null)
        {
            if (x<x0 || x>x1 || y<y0 || y>y1) return 100;
            // Only a hull has a weak side, and it matters to an eighth of a turn.
            const float eighth=2.4142f;
            float ax=Mathf.Abs(dx), ay=Mathf.Abs(dy);
            int sx=!plates || ax*eighth<=ay ? 0 : dx>0 ? 1 : -1, sy=!plates || ay*eighth<=ax ? 0 : dy>0 ? 1 : -1;
            int cx=x/Grain, cy=y/Grain;
            int cell=(cy*columns+cx)*9+sy*3+sx+4;
            // The four-metre danger cell can straddle both banks. Price the actual
            // one-metre step on the floor, never its neighbour on the skyline.
            var foot=sample ?? new Vector2(x+.5f,y+.5f);
            bool below=!plates && map.Routes.InTrench(foot) && map.CutWeight(foot)>=Battlefield.TrenchFloor;
            if (!below && paces.TryGetValue(cell,out int knownPace)) return knownPace;
            int pace=100;
            var middle=below ? foot : new Vector2((cx+.5f)*Grain,(cy+.5f)*Grain);
            // Nobody gets there sooner.
            float arrival=map.Routes.Least(start,middle,hull)/speed;
            for (int i=0;i<count;i++)
            {
                ref var gun=ref guns[i];
                float ox=gun.At.x-middle.x, oy=gun.At.y-middle.y, far=ox*ox+oy*oy;
                if (far>gun.Reach2) continue;
                if (gun.Eyes)
                {
                    int found=(int)(noticed*Laws.Staying(gun.Stay,gun.Age+arrival));
                    if (found>0 && (below ? gun.Sight.Sees(this,foot,Laws.KneelingEye) : gun.Sight.Sees(this,cx,cy))) pace+=found;
                    continue;
                }
                // He turns the same plate to it as a hit would find.
                float ahead=ox*sx+oy*sy;
                var plate=2*ahead*ahead<far*(sx*sx+sy*sy) ? gun.Side : ahead>=0 ? gun.Front : gun.Rear;
                ref var blow=ref plate[Mathf.Min((int)(Mathf.Sqrt(far)/Grain),plate.Length-1)];
                float hits=blow.hits;
                if (gun.CrewGun is Barrel barrel)
                {
                    // Other approaches to this cell share the sight line. Don't trace it
                    // early on a miss: only actual risks spend the search's sight budget.
                    if (gun.Sight.Blocked(cx,cy)) continue;
                    float exposed=traveller.Reports[0].OpenArea(hull,middle,gun.At);
                    if (exposed<=0) continue;
                    hits=Laws.Hits(barrel,hull,false,Mathf.Sqrt(far),exposed);
                }
                int loss=(int)(hits*worth[blow.damage]*Laws.Staying(gun.Stay,gun.Age+arrival));
                if (loss>0 && (below ? gun.Sight.Sees(this,foot,Skirmish.BodyHeight(map,foot,true,Stance.Stand)) :
                    gun.Sight.Sees(this,cx,cy))) pace+=loss;
            }
            pace=Mathf.Min(pace,Most);
            if (!below && !Short) paces[cell]=pace;
            return pace;
        }

        // The nearest of these guns that can hit a man kneeling there, from where it was last reported. Smoke hides him as well as a wall does.
        // For the picture only by the ground as his side knows it.
        internal (Vector2 At,float Eye)? Reaches(Vector2 at,bool shown=false)
        {
            (Vector2,float)? nearest=null;
            float best=float.PositiveInfinity;
            for (int i=0;i<count;i++)
            {
                ref var gun=ref guns[i];
                float far=(gun.At-at).sqrMagnitude;
                if (far<best && Hits(gun,at,far,shown)) (nearest,best)=((gun.At,gun.Eye),far);
            }
            return nearest;
        }

        bool Hits(in Gun gun,Vector2 at,float far,bool shown) =>
            !gun.Eyes && far<=gun.Reach2 && gun.Side[(int)(Mathf.Sqrt(far)/Grain)].hits>0 &&
            map.ClearSight(gun.At,gun.Eye,at,Skirmish.BodyHeight(map,at,true,Stance.Crouch),survey:shown ? known : null);

        // Whether any of them does, for a picture that asks about many places side by side: the gun that hit the last one is asked first.
        internal bool Watches(Vector2 at)
        {
            for (int i=0;i<count;i++)
            {
                int turn=(watcher+i)%count;
                if (!Hits(guns[turn],at,(guns[turn].At-at).sqrMagnitude,true)) continue;
                watcher=turn;
                return true;
            }
            return false;
        }
        [LanLocal("Only the order in which a picture asks")] int watcher;

        internal bool Exposed(Vector2 at) => Pace(Mathf.FloorToInt(at.x),Mathf.FloorToInt(at.y),0,0)>100;

        // The same across a block of the guide's, by the far corner of it.
        internal int Across(int x,int y,float dx,float dy)
        {
            const int block=2*Grain-1;
            return Pace((x&~block)+farX,(y&~block)+farY,dx,dy);
        }

        // What the straight way costs, in metres of quiet road: every cell it crosses by the way within.
        internal float Way(Vector2 from,Vector2 to)
        {
            var line=to-from;
            float way=0;
            int grain=!plates && map.NearFloor(from,to) ? 1 : Grain;
            int x=Mathf.FloorToInt(from.x/grain), y=Mathf.FloorToInt(from.y/grain);
            int sx=line.x<0 ? -1 : 1, sy=line.y<0 ? -1 : 1;
            float Edge(int cell,int step,float at,float run) =>
                run==0 ? float.PositiveInfinity : ((cell+(step>0 ? 1 : 0))*grain-at)/run;
            for (float done=0;done<1;)
            {
                float across=Edge(x,sx,from.x,line.x), up=Edge(y,sy,from.y,line.y), next=Mathf.Clamp(Mathf.Min(across,up),done,1);
                way+=map.Routes.Ride(from+line*done,from+line*next,hull)*Pace(x*grain,y*grain,line.x,line.y,
                    grain==1 ? from+line*((done+next)*.5f) : null);
                done=next;
                if (across<up) x+=sx; else y+=sy;
            }
            return way/100;
        }

        // How often he is hit on average on the way there and in so many seconds at the place, more than where he is.
        // Whoever is behind something has only the way and the place to fear, and the way as often as he has to go it.
        internal float Hits(Vector2 from,Vector2 to,float seconds,bool covered,int members,float ways=1,List<Vector2> road=null)
        {
            float Lost(Vector2 spot) => Pace(Mathf.FloorToInt(spot.x),Mathf.FloorToInt(spot.y),0,0,spot)*.01f-1;
            float ride=0, way=0;
            var at=from;
            void Leg(Vector2 end)
            {
                ride+=map.Routes.Ride(at,end,hull);
                way+=Way(at,end);
                at=end;
            }
            if (road==null) Leg(to);
            else foreach (var next in road) Leg(next);
            float seen=ways*(way-ride)+speed*seconds*Lost(to)-(covered ? 0 : (ride+speed*seconds)*Lost(from));
            return Mathf.Max(0,seen*members/life/Laws.LostPerHit);
        }

        // Whether the straight way is as good as out of their sight.
        internal bool Quiet(Vector2 from,Vector2 to) => Way(from,to)<=Dearer*map.Routes.Ride(from,to,hull);

        internal bool Quiet(Vector2 at,List<Vector2> road,int next)
        {
            for (;next<road.Count;at=road[next++])
                if (!Quiet(at,road[next])) return false;
            return true;
        }

        // The same for the rest of a road. Nobody can lose more on it than his unit is worth.
        internal float Way(Vector2 at,List<Vector2> road,int next)
        {
            float way=0, length=0;
            for (;next<road.Count;at=road[next++])
            {
                way+=Way(at,road[next]);
                length+=map.Routes.Ride(at,road[next],hull);
            }
            return length+life*(1-BattleMath.Exp((length-way)/life));
        }

        // One road is worth changing for another from an eighth. The planner itself rounds by about a twelfth, and over whole
        // games the smaller savings add up to next to nothing.
        internal const float Dearer=1.125f;

        // A gun can lose sight of the shortcut without changing the cost of the bypass.
        internal static bool StraightWalk(Routes nav,Vector2 from,Vector2 to,KnownFire fire,float bypass)
        {
            float direct=nav.Ride(from,to,null);
            if (direct*Dearer>=bypass || !nav.Cruise(from,to,Travel.Foot)) return false;
            float cost=fire?.Way(from,to) ?? direct;
            return cost<=Dearer*direct && cost*Dearer<bypass;
        }

        // Whether the rest of a road costs more by now than he reckoned with: a gun has been reported since, has moved,
        // or is still there as he comes closer. Zero is a road he has yet to weigh.
        internal static bool Worse(ref float reckoned,float way)
        {
            bool worse=reckoned>0 && way>Dearer*reckoned+Grain;
            reckoned=worse || reckoned==0 ? way : Mathf.Min(reckoned,way);
            return worse;
        }

        // ---- What a weapon sees from its place ----

        // The middle of a cell, or the nearest place to stand if a house covers that: nobody walks in there. Equally near
        // ones go by the weapon's side, so that it is the same place with the map turned round.
        static readonly byte[] Places={5,6,9,10,1,2,4,7,8,11,13,14,0,3,12,15};

        static Vector2 Footing(Battlefield map,int x,int y,Vector2 gun)
        {
            var middle=new Vector2((x+.5f)*Grain,(y+.5f)*Grain);
            if (map.Routes.Free(middle,Travel.Foot)) return middle;
            int turn=gun.x>middle.x ? Grain*Grain-1 : 0;
            foreach (int place in Places)
            {
                var at=middle+new Vector2((place^turn)%Grain-1.5f,(place^turn)/Grain-1.5f);
                if (map.Routes.Free(at,Travel.Foot)) return at;
            }
            return middle;
        }

        // Two bits for each cell within its reach: whether anybody has asked, and the answer.
        sealed class View
        {
            Vector2 at;
            Structure house;
            int post, since, left, low, side;
            [LanLocal("Shell holes its answers stand for.")] int dug;
            float eye, height, reach;
            ulong[] asked=System.Array.Empty<ulong>(), clear;
            internal int Used;

            internal bool Is(Vector2 from,Structure room,int window,float up,float target,float range) =>
                at==from && house==room && post==window && eye==up && height==target && reach>=range;

            internal void Set(Battlefield map,int holes,Vector2 from,Structure room,int window,float up,float target,float range)
            {
                at=from; house=room; post=window; eye=up; height=target; reach=range;
                left=Mathf.FloorToInt((at.x-reach)/Grain)-1;
                low=Mathf.FloorToInt((at.y-reach)/Grain)-1;
                side=2*Mathf.CeilToInt(reach/Grain)+4;
                int words=(side*side+63)/64;
                if (asked.Length<words) { asked=new ulong[words]; clear=new ulong[words]; }
                else Forget();
                since=map.SightRevision;
                dug=holes;
            }

            internal void Forget() => System.Array.Clear(asked,0,asked.Length);

            // A crater or a fallen wall somewhere else changes nothing here.
            internal void Refresh(Battlefield map,List<CraterBed.Hole> holes)
            {
                var around=Vector2.one*reach;
                bool same=since==map.SightRevision || map.SightHolds(at-around,at+around,since);
                for (;dug<holes.Count;dug++) same&=(holes[dug].At-at).magnitude>reach+holes[dug].Radius;
                if (!same) Forget();
                since=map.SightRevision;
            }

            internal bool Sees(KnownFire fire,Vector2 point,float height)
            {
                ++fire.Traced;
                var map=fire.map;
                return house!=null ? Look.Through(map,house,post,point,height,planning:Commander.Planning,survey:fire.known) :
                    map.ClearView(at,eye,point,height,Commander.Planning,survey:fire.known);
            }

            int Cell(int x,int y) => (y-low)*side+x-left;

            internal bool Blocked(int x,int y)
            {
                int cell=Cell(x,y);
                return (asked[cell>>6]&~clear[cell>>6]&(1ul<<(cell&63)))!=0;
            }

            internal bool Sees(KnownFire fire,int x,int y)
            {
                int cell=Cell(x,y);
                ulong bit=1ul<<(cell&63);
                ref ulong seen=ref clear[cell>>6];
                if ((asked[cell>>6]&bit)!=0) return (seen&bit)!=0;
                if (fire.allowed==0) { fire.Short=true; return false; }
                if (fire.allowed>0) --fire.allowed;
                asked[cell>>6]|=bit;
                bool open=Sees(fire,Footing(fire.map,x,y,at),height);
                if (open) seen|=bit; else seen&=~bit;
                return open;
            }
        }

        // Sight lines traced so far. A search pays for its own.
        internal int Traced { get; private set; }

        // For a road that is looked for a piece at a time: how many more it may trace, or any number below zero. Once that
        // falls short, nothing it says counts. Whoever asks again gets further, since what was traced stays known.
        [LanLocal("Work left for a way on the picture")] int allowed=-1;
        [field: LanLocal("Work left for a way on the picture")] internal bool Short { get; private set; }
        internal void Allow(int lines) => (allowed,Short)=(lines,false);

        // Kept from one traveller to the next. One who has more weapons to fear than that keeps a view for each of them.
        const int Views=64;
        readonly List<View> views=new();
        int turn, began;

        View From(Vector2 at,Structure house,int post,float eye,float height,float reach)
        {
            View oldest=null;
            foreach (var view in views)
            {
                if (view.Is(at,house,post,eye,height,reach))
                {
                    view.Used=++turn;
                    view.Refresh(map,known.Holes.Holes);
                    return view;
                }
                if (oldest==null || view.Used<oldest.Used) oldest=view;
            }
            if (views.Count<Views || oldest.Used>began) views.Add(oldest=new View());
            oldest.Set(map,known.Holes.Holes.Count,at,house,post,eye,height,reach);
            oldest.Used=++turn;
            return oldest;
        }

        // Worked out once for each kind of weapon and target. People are all one.
        readonly Dictionary<int,(float hits,byte damage)[]> tables=new();

        (float hits,byte damage)[] Table(Profile team,Faction issue,int index,bool onGun,Profile who,Faction equipment,int plate)
        {
            int target=who.Human ? 0 : 1+(who.OrderId*4+(int)equipment)*3+plate;
            int key=(((target*64+team.OrderId)*4+(int)issue)*16+index)*2+(onGun ? 1 : 0);
            if (tables.TryGetValue(key,out var blows)) return blows;
            var barrel=new Barrel(team,issue,index,onGun);
            var hull=who.VehicleFor(equipment);
            blows=new (float,byte)[(int)(Mathf.Max(VehicleLibrary.ArmorRange,Person.SniperRange)/Grain)+1];
            int last=-1;
            for (int i=0;i<blows.Length;i++)
            {
                float distance=(i+.5f)*Grain;
                bool crew=barrel.Small && hull?.Armored==true;
                float hits=Laws.Hits(barrel,hull,plate==1,distance,crew ? ShotPath.ExposedChest : 0);
                if (hits<=0) continue;
                last=i;
                blows[i]=(hits,hull==null ? (byte)1 : crew ? (byte)Seat : barrel.Small ? (byte)Cab : Shot.HullDamage(barrel.Kind,barrel.Caliber,
                    barrel.Blast,who.Family,hull,plate==0,plate==1,distance,launcher:barrel.Launcher,charge:barrel.Charge));
            }
            System.Array.Resize(ref blows,last+1);
            return tables[key]=blows;
        }
    }
}
