using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum PlaceKind : byte { Open, Wall, Crater, Trench, Window, Roof }

    // Where one man would end up if the order were given now.
    internal readonly struct Place
    {
        // The man, by his number in Group.People.
        internal readonly int Slot;
        internal readonly Vector2 At;
        internal readonly PlaceKind Kind;
        // His window or roof post in a house, otherwise -1.
        internal readonly int Post;
        // Bit i: this place protects him from the i-th reported enemy.
        internal readonly byte Shields;
        // When there is no report, the protected bearing of this order, or zero in the open.
        internal readonly Vector2 CoverFront;

        internal Place(int slot,Vector2 at,PlaceKind kind,int post,byte shields,Vector2 coverFront=default)
        {
            Slot=slot; At=at; Kind=kind; Post=post; Shields=shields; CoverFront=coverFront;
        }
    }

    // One reported unit and the ground the player is about to order it onto.
    internal sealed class MovePlace
    {
        internal Group Unit;
        internal Vector2 Point;
        internal int Escort;
        internal MovePlace Ride;
        internal int FreeSeats, Riders;
        internal Vector2? LineSlot;
        internal string Refusal;
        // Which way a vehicle stands there: along the street it looks down, or like everybody else.
        internal Vector2 Facing;
        readonly List<Place> people=new();
        readonly List<Sighting> threats=new();
        internal IReadOnlyList<Place> Places => people;
        internal IReadOnlyList<Sighting> Threats => threats;

        internal BattleOrder TravelOrder(List<MovePlace> places,Vector2 front,bool run)
        {
            if (Ride!=null) return new(Request.Board,Unit) { Target=Ride.Unit };
            if (Unit.Seats>0)
            {
                var drop=new BattleOrder(Request.DropOff,Unit) { Point=Point };
                foreach (var rider in places)
                    if (rider.Ride==this)
                    {
                        (drop.Teams??=new()).Add(rider.Unit);
                        (drop.Path??=new()).Add(rider.Point);
                    }
                if (drop.Teams!=null) return drop;
            }
            return new(Request.Move,Unit,flag:run) { Point=Point, Heading=front==default || Facing==default ? front : Facing, Value=Escort };
        }

        internal void Forecast(Skirmish game,Vector2 front,List<MovePlace> company=null)
        {
            people.Clear();
            threats.Clear();
            if (Unit.Stats.Human && Refusal==null)
                game.PlacesAt(Unit,Point,people,threats,front,company);
        }
    }

    // A squad about to be given its places. An order fills in the men as they are,
    // a preview what they last reported. The choice itself is the same.
    internal sealed class MarchPlan
    {
        internal struct Man
        {
            internal Person Who;
            internal Vector2 At, Goal, Offset;
            // Where fire is coming from, and failing that where he last heard of someone.
            internal Vector2? Alarm, Threat;
            internal bool Mobile, NeedsPost;
        }

        internal Section Team;
        internal Man[] Men=new Man[8];
        internal int Count, Guide, Order, Fit;
        internal Vector2 From;
        internal bool Directed, Preview, KeepClose;
        internal Battlefield.SurveyMask Survey;

        internal void Begin(Section team,int guide,Vector2 from,int order,bool directed,bool preview=false)
        {
            Team=team; Guide=guide; From=from; Order=order; Directed=directed; Preview=preview;
            Count=Fit=0;
            KeepClose=false;
            if (Men.Length<team.People.Length) Men=new Man[team.People.Length];
        }

        internal void Add(Person who,Vector2 at,bool mobile,Condition condition,Vector2? alarm,Vector2? threat)
        {
            // A casualty rejoins after treatment. Keep a place without counting him in the march.
            Men[Count++]=new Man { Who=who, At=at, Mobile=mobile, NeedsPost=mobile || condition==Condition.Unable, Alarm=alarm, Threat=threat };
            if (mobile) ++Fit;
            if (mobile && (condition==Condition.Injured || threat.HasValue)) KeepClose=true;
        }

        internal readonly List<Vector2> Claims=new();
        internal readonly List<(Vector2 at,Vector2 facing,Vector2 half,bool gun)> Vehicles=new();
        internal Vector2 Lookout;

        // A fifth man might crowd a neighbour even when he is on the edge of the group.
        internal bool Crowded(int slot,Vector2 spot)
        {
            if (Fit<=4) return false;
            for (int i=0;i<Count;i++)
            {
                var center=i==slot ? spot : Men[i].Goal;
                if (center==default || (center-spot).sqrMagnitude>9) continue;
                int near=1;
                for (int j=0;j<Count;j++)
                    if (j!=slot && Men[j].Mobile && Men[j].Goal!=default &&
                        (center-Men[j].Goal).sqrMagnitude<=9 && ++near>4) return true;
            }
            return false;
        }
    }

    public sealed partial class Skirmish
    {
        // FM 3-21.8 §3-8 on the move, FM 7-10 on a prepared line (five yards).
        internal const float OpenInterval=10, FightingInterval=5*.9144f;
        // Half the frontage of a full line squad, including half an interval at each flank.
        internal static float LocalReach => Profile.Find(Role.Line).Members*OpenInterval/2;
        internal static bool NearPlace(Vector2 place,Vector2 at) => (place-at).sqrMagnitude<=LocalReach*LocalReach;

        internal static float SquadInterval(float room,bool posted) =>
            Mathf.Min(room,posted ? FightingInterval : OpenInterval);

        // Assignment uses only the order desk's positions. Selection order only indexes the answer.
        readonly List<Sighting> contactLine=new();
        readonly List<(Vector2 at,bool sheltered)> frontageCover=new();
        // What the ground round the last click is like. The front turns under the hand while the click stays.
        readonly List<(Vector2 at,bool sheltered)> clickCover=new();
        readonly Dictionary<Vector2,bool> clickStreet=new();
        readonly Dictionary<Vector2,(int first,int count)> clickRound=new();
        readonly List<int> clickPosts=new();
        // Which of that cover is good against this front and still free.
        readonly List<bool> faced=new();
        readonly Dictionary<(Vector2 from,Vector2 at),bool> walks=new();
        float clickWidth;
        (Vector2 at,int side,int ground,int hot) clickAsked;
        // Those of ours who aren't sent along, and where they take up room.
        readonly List<(Section who,Vector2 at,Vector2 facing)> bystanders=new();
        readonly List<MovePlace> formation=new(), placed=new();
        readonly List<Vector2> fitting=new(), claims=new();
        // A place for a leader, whether he stands in the open there, and how many of his men find cover round it, once counted.
        readonly List<(Vector2 at,bool open,int? seats)> anchors=new();
        readonly List<(float cost,int anchor)> nearest=new();
        const float LeaderGap=7.05f*7.05f, ClearGap=7.1f, FullLineGap=11.8f;
        static int Rank(Group u) => Rank(u.Stats);
        internal static int Rank(Profile stats)
        {
            if (stats.PilotsDrone || stats.Family==Role.Sniper) return 2;
            if (stats.Medical || stats.Family is Role.Hauler or Role.Mole or Role.Workshop || Profile.Indirect(stats.Family)) return 3;
            return stats.Human ? 0 : 1;
        }

        Vector2 PositionFront(int side,Vector2 at,Vector2 fallback=default)
        {
            contactLine.Clear();
            ReportedThreats(side,at,contactLine);
            if (contactLine.Count>0 && contactLine[0].Position!=at) return (contactLine[0].Position-at).normalized;
            return (fallback==default ? Map.Outward(side,at) : fallback).normalized;
        }

        [LanLocal("The ground as a player knows it, for the move preview")] Battlefield.SurveyMask placing;
        // Whether somebody at that place has a reported soldier in the open: in reach and in sight, with nothing on his side of
        // the man that screens him. Only the ground this side knows counts, and nobody in a house is judged from outside.
        internal bool GetsRound(in Sighting foe,Vector2 from,float reach,int side)
        {
            if (!foe.Stats.Human || foe.Airborne || foe.ByEar || foe.Post>=0 || Map.StructureAt(foe.Position)!=null ||
                (from-foe.Position).sqrMagnitude>reach*reach ||
                Person.Shielded(Map,foe.Position,null,foe.Action!=Sighting.Activity.Moving,from,side)) return false;
            (placing??=new(Map)).Refresh(sides,side);
            // Smoke stays as it was weighed here. Leaves shorten the view as they do for whoever stands there.
            float sight=Map.SightLimit(Ticks,Laws.Eye.Reach(Map.SightShare(Ticks)))*Laws.OnKnee;
            return Map.ClearSight(from,Laws.StandingEye,foe.Position,BodyHeight(Map,foe.Position,true,Stance.Crouch),survey:placing) &&
                Battlefield.ThroughLeaves(placing.Leaves,false,(from-foe.Position).sqrMagnitude,ref sight);
        }

        List<MovePlace> SupportPlaces(List<Group> units,Vector2 at,Vector2 heading=default)
        {
            var result=new List<MovePlace>();
            if (units.Count>0)
                MovePlaces(units,at,heading==default ? PositionFront(units[0].Side,at) : heading,result,behind:true);
            return result;
        }

        internal Vector2 MovePlaces(IReadOnlyList<Group> units,Vector2 click,Vector2 heading,List<MovePlace> result,bool behind=false,float wing=0,
            Dictionary<Group,Vector2> posts=null)
        {
            while (result.Count>units.Count) result.RemoveAt(result.Count-1);
            if (units.Count==0) return heading;
            click=MoveGoal(click);
            formation.Clear();
            int foot=0,armour=0;
            for (int i=0;i<units.Count;i++)
            {
                if (i==result.Count) result.Add(new MovePlace());
                var p=result[i];
                var u=p.Unit=units[i];
                p.Escort=0;
                p.Ride=null;
                p.LineSlot=null;
                p.Facing=default;
                p.Point=click;
                p.Refusal=u.Commandable && !u.Disabled && u.Party<0 ? null : "Unavailable";
                if (posts!=null && posts.TryGetValue(u,out var post) && post==default) p.Refusal="There is no way to get there";
                if (p.Refusal!=null) { p.Forecast(this,default); continue; }
                int rank=Rank(u);
                if (rank==0) foot++;
                if (rank==1) armour++;
                int j=formation.Count;
                while (j>0 && formation[j-1].Unit.Id>u.Id) --j;
                formation.Insert(j,p);
            }
            if (formation.Count==0) return heading;
            if (!behind && units.Count==1)
            {
                var only=result[0];
                if (posts!=null && posts.TryGetValue(only.Unit,out var point)) only.Point=point;
                only.Forecast(this,heading);
                return heading;
            }
            click=WithinReach(click);

            var mean=Vector2.zero;
            foreach (var p in formation) mean+=p.Unit.Position;
            mean/=formation.Count;
            int side=units[0].Side;
            var front=heading.normalized;
            if (front==default) front=PositionFront(side,click,click-mean);
            if (front==default) front=Vector2.right*Of(side).Ahead;
            var across=Vector2.Perpendicular(front);
            var observer=Map.Size.Clamp(click+front*90);
            bystanders.Clear();
            foreach (var team in Teams(side))
                if (!formation.Exists(p=>p.Unit.Id==team.Id) && Stands(team,out var spot,out var facing)) bystanders.Add((team,spot,facing));
            faced.Clear();
            walks.Clear();
            if (!behind)
            {
                LookRound(click,side);
                foreach (var (at,_) in clickCover) faced.Add((at-click).sqrMagnitude<=900 && Screened(at,front,side));
            }

            // Fill from the nearest flank, preserving the order along the approach.
            bool abreast=foot+armour<=6;
            int Row(MovePlace p) => abreast && Rank(p.Unit)==1 ? 0 : Rank(p.Unit);
            for (int i=1;i<formation.Count;i++)
            {
                var p=formation[i];
                int j=i;
                while (j>0)
                {
                    var other=formation[j-1];
                    if (Row(other)<Row(p) || Row(other)==Row(p) &&
                        Vector2.Dot(other.Unit.Position-p.Unit.Position,across)<=.75f) break;
                    formation[j--]=other;
                }
                formation[j]=p;
            }
            const int rowSpacing=12;
            float interval=0;
            int depth=behind ? rowSpacing : 0;
            for (int first=0;first<formation.Count;)
            {
                int end=first+1,row=Row(formation[first]);
                while (end<formation.Count && end-first<6 && Row(formation[end])==row) end++;
                int gaps=end-first-1;
                float spacing=gaps==5 ? FullLineGap : rowSpacing;
                // The press is the centre. Keep both ends inside the same frontage as a full row.
                if (first==0 && row==0 && gaps>0 && wing>0)
                    interval=spacing=Mathf.Clamp(2*wing/gaps,ClearGap,5*FullLineGap/gaps);
                for (int i=first;i<end;i++)
                {
                    var p=formation[i];
                    float flank=(i-(first+end-1)*.5f)*spacing;
                    if (row!=0) flank=Mathf.Lerp(flank,Mathf.Clamp(Vector2.Dot(p.Unit.Position-mean,across),-28,28),.55f);
                    float back=depth+(row==0 && interval==0 ? Mathf.Abs(flank)*.09f : 0);
                    p.Point=click+across*flank-front*back;
                    if (first==0 && interval>0) p.LineSlot=p.Point;
                }
                depth+=rowSpacing;
                first=end;
            }

            // Set the infantry line before fitting the armour, then keep the
            // support crews clear of both the hulls and their firing lanes.
            placed.Clear();
            claims.Clear();
            void Assign(MovePlace p)
            {
                p.Forecast(this,front,placed);
                if (p.Refusal!=null) return;
                placed.Add(p);
                foreach (var post in p.Places) claims.Add(post.At);
            }
            // A reserved street or yard takes priority over a nearby patch of cover.
            if (posts!=null)
                foreach (var p in formation)
                    if (posts.TryGetValue(p.Unit,out var post)) { p.Point=post; Assign(p); }
            // In a town they share the street that was clicked. The one behind the houses is somewhere else.
            bool street=!behind && clickWidth>0;
            // A vehicle looks down whichever street there is, but near enough the way the player drew the front. In the open it faces the front.
            int looks=!street ? 1 : heading==default ? 9 : 5;
            while (!behind && foot>placed.Count &&
                ((street ? NextFront(click,front,side,interval,true) : null) ?? NextFront(click,front,side,interval,false)) is { } next) Assign(next);
            for (int rank=0;rank<=3;rank++)
                foreach (var p in formation)
                {
                    if (Rank(p.Unit)!=rank || placed.Contains(p)) continue;
                    PlaceUnit(p,click,front,across,observer,behind,looks);
                    Assign(p);
                }
            FarPlacesFirst(click-mean,posts);
            foreach (var p in formation)
            {
                var u=p.Unit;
                if (p.Refusal!=null || u.Riding!=null) continue;
                if (foot>0 && u.Stats.EscortsTown) p.Escort=u.Id+1;
                if (Rank(u)!=0) continue;
                // Nobody follows a second squad's vehicle while another drives alone.
                float best=float.PositiveInfinity;
                int fewest=int.MaxValue;
                foreach (var v in formation)
                {
                    if (v.Refusal!=null || !v.Unit.Stats.EscortsTown) continue;
                    int files=0;
                    foreach (var other in formation) if (other!=p && Rank(other.Unit)==0 && other.Escort==v.Unit.Id+1) ++files;
                    float d=(u.Position-v.Unit.Position).sqrMagnitude+(p.Point-v.Point).sqrMagnitude;
                    if (files>fewest || files==fewest && d>=best) continue;
                    fewest=files;
                    best=d;
                    p.Escort=v.Unit.Id+1;
                }
            }
            return front;
        }

        // Reserve whole squads in selection order, even before the host has seen a single order.
        // While the front is still being drawn there is time for so many new roads in one picture. The others go by the
        // straight line until their turn comes. True once every ride was judged by its road.
        // Where nobody picked has a seat that helps, a carrier standing idle can be asked. Those asked are listed in lent.
        internal bool PlanRides(List<MovePlace> places,int roads=int.MaxValue,List<MovePlace> lent=null)
        {
            bool all=true;
            int borrowed=0;
            foreach (var stop in places)
            {
                var v=stop.Unit;
                stop.Ride=null;
                stop.Riders=0;
                stop.FreeSeats=stop.Refusal==null && !v.Stats.Helicopter && v.Seats>0 ? v.Seats-SeatsTaken(v) : 0;
            }
            foreach (var post in places)
            {
                var g=post.Unit;
                // A squad busy with a wounded man rides when it is told to, not as a way of moving it.
                if (!g.Stats.Human || post.Refusal!=null || g.Riding!=null || g.Boarding!=null || !Commander.FitToRide(g)) continue;
                if (!Map.Size.Inside(post.Point) || !Map.PassableGoal(MoveGoal(post.Point),Travel.Foot)) continue;
                float Walk(float metres) => Laws.MarchTime(g.Stats.Speed,metres,g.Tired);
                float march=Walk(Vector2.Distance(g.Position,post.Point)), best=march;
                bool offered=false;
                // Whether this carrier gets them there sooner than the walk, and than any asked before.
                bool Beats(Group v,int riders,Vector2 own,bool asked)
                {
                    offered=true;
                    // A ramp opening can overlap the approach. Keep walking inside that margin.
                    float limit=Mathf.Min(best,march-v.Stats.OpenTicks(v.Equipment)*Step);
                    float Time(Vector2 door,bool byRoad,float legs) => v.RideTime(Map.Routes,Of(v.Side),riders+g.Present,v.Position,door,byRoad)+
                        Walk(legs);
                    float Straight(Vector2 door) => Vector2.Distance(g.Position,v.Position)+Vector2.Distance(door,post.Point);
                    // Ask for a place to stop and for the road only where a ride could win at all.
                    if (Time(post.Point,false,Straight(post.Point))>=limit) return false;
                    var door=DoorStop(v,own,post.Point);
                    float legs=Straight(door), time=Time(door,false,legs);
                    // A driver nobody picked is not sent where reports put him in somebody's sights.
                    if (time>=limit || asked && !QuietWay(v,door)) return false;
                    all&=Map.Routes.TryWalk(g.Position,v.Position,ref roads,out float there) &
                        Map.Routes.TryWalk(door,post.Point,ref roads,out float after);
                    legs=there+after;
                    bool known=Map.Routes.KnowsRoad(v.Position,door,v.Vehicle);
                    if (known || roads>0) time=Time(door,true,legs);
                    else { all=false; time=Time(door,false,legs); }
                    if (!known) --roads;
                    if (time>=limit) return false;
                    best=time;
                    return true;
                }
                bool Seated(MovePlace stop) => stop.FreeSeats>=g.Present && BoardError(g,stop.Unit,stop.FreeSeats)==null;
                void Choose()
                {
                    foreach (var stop in places)
                        if (Seated(stop) && Beats(stop.Unit,stop.Riders,stop.Point,false)) post.Ride=stop;
                    if (post.Ride!=null || lent==null) return;
                    for (int i=0;i<borrowed;i++)
                        if (Seated(lent[i]) && Beats(lent[i].Unit,lent[i].Riders,lent[i].Point,true)) post.Ride=lent[i];
                    if (post.Ride!=null) return;
                    Group idle=null;
                    foreach (var v in Desk(g.Side).Units)
                        if (Idle(v) && !Listed(places,v,places.Count) && !Listed(lent,v,borrowed) && BoardError(g,v)==null &&
                            Beats(v,0,post.Point,true)) idle=v;
                    if (idle==null) return;
                    if (borrowed==lent.Count) lent.Add(new MovePlace());
                    var asked=post.Ride=lent[borrowed++];
                    (asked.Unit,asked.Point,asked.Riders,asked.FreeSeats)=(idle,DoorStop(idle,post.Point,post.Point),0,idle.Seats-SeatsTaken(idle));
                }
                Choose();
                // The straight line goes through water and walls. The road is looked for only when the line turns every ride
                // down: it is a long search, and it can only make the walk longer.
                if (post.Ride==null && offered)
                {
                    all&=Map.Routes.TryWalk(g.Position,post.Point,ref roads,out float metres);
                    if (Walk(metres)>march)
                    {
                        march=best=Walk(metres);
                        Choose();
                    }
                }
                if (post.Ride!=null)
                {
                    post.Ride.FreeSeats-=g.Present;
                    post.Ride.Riders+=g.Present;
                }
            }
            if (lent==null) return all;
            lent.RemoveRange(borrowed,lent.Count-borrowed);
            // One place to let out everybody it carries, so that it has nowhere further to drive afterwards.
            foreach (var stop in lent)
            {
                Vector2 middle=default;
                int squads=0;
                foreach (var post in places)
                    if (post.Ride==stop) { middle+=post.Point; squads++; }
                stop.Point=DoorStop(stop.Unit,stop.Point,middle/squads);
            }
            return all;

            static bool Listed(List<MovePlace> list,Group v,int count)
            {
                for (int i=0;i<count;i++)
                    if (list[i].Unit==v) return true;
                return false;
            }
        }

        // Standing with nothing to do and nobody aboard or coming, so it can be asked for a ride without being picked.
        bool Idle(Group v)
        {
            if (v.Seats==0 || v.Stats.Helicopter || v.Stats.Travel!=Travel.Wheel || v.Role==Role.Ambulance || Evacuating(v) || !v.Ready ||
                v.Party>=0 || v.Damaged || v.Pending || v.Reserved || v.Posted || v.OnMission || v.Busy || v.EnRoute || v.Contact ||
                v.UnderFire || v.FireFrom!=0 || v.PinnedDown || v.HasPassengers) return false;
            var team=Team(v);
            // Nor one handing over ammunition, on its way out of the yard, or with somebody at its wheel or gun.
            if (team.SuppressArea.HasValue || team.ForcedTarget.HasValue || Ticks<team.TransferUntil || team.InboundOrder ||
                team.Leader.AtGunControls) return false;
            // A gun that stands in a town, or that a squad is marching beside, has a job.
            if (v.Stats.DirectArmor && Rules.Towns)
                foreach (var town in Towns)
                    if (town.Contains(v.Position)) return false;
            foreach (var squad in Desk(v.Side).Units)
                if (squad!=v && squad.EnRoute && squad.Details.Escort==v.Id+1) return false;
            return true;
        }

        // The lines traced for a ride the player is asking about are kept apart from the army's own, like a picture's.
        [LanLocal("Reads one side's reports for a ride somebody is asking about")] KnownFire askedFire;
        [LanLocal("Whose reports those are")] int askedSide;

        bool QuietWay(Group v,Vector2 door)
        {
            if (askedFire==null || askedSide!=v.Side) (askedFire,askedSide)=(new(Map,Of(v.Side),Desk(v.Side),sides),v.Side);
            var seen=v.Reports[0];
            var fire=askedFire.For(v.Stats,v.Equipment,seen.Injuries,seen.Crew.CabHits,default,v.Position,door,unit:v.Id);
            return fire==null || !fire.Exposed(door) && fire.Quiet(v.Position,door);
        }

        // Whoever gets there first takes the place further on. Parked in front of it he would shut the others out.
        // A place the player picked for somebody stays his.
        void FarPlacesFirst(Vector2 way,Dictionary<Group,Vector2> posts)
        {
            way.Normalize();
            foreach (var first in placed)
                foreach (var second in placed)
                {
                    if (posts!=null && (posts.ContainsKey(first.Unit) || posts.ContainsKey(second.Unit))) continue;
                    if (first.Unit.Stats.Human || second.Unit.Stats.Human || Rank(first.Unit)!=Rank(second.Unit)) continue;
                    var hull=Routes.WreckSize(first.Unit);
                    if (hull!=Routes.WreckSize(second.Unit) || Vector2.Dot(first.Unit.Position-second.Unit.Position,way)<=2*hull.x ||
                        Vector2.Dot(second.Point-first.Point,way)<=2*hull.x ||
                        !Map.Routes.Reachable(FormationStart(first.Unit),second.Point,first.Unit.Stats.Travel) ||
                        !Map.Routes.Reachable(FormationStart(second.Unit),first.Point,second.Unit.Stats.Travel)) continue;
                    (first.Point,second.Point)=(second.Point,first.Point);
                    (first.Facing,second.Facing)=(second.Facing,first.Facing);
                }
        }

        Vector2 FormationStart(Group unit)
        {
            var from=unit.Position;
            var mode=unit.Stats.Travel;
            if (!Map.Routes.Free(from,mode)) Map.Routes.Nearest(from,mode,out from);
            return from;
        }

        Vector2 FootGoal(Vector2 at) => Map.Routes.Nearest(at,Travel.Foot,out var free) ? free : at;

        static bool FreePlace(Vector2 at,List<Vector2> taken)
        {
            foreach (var p in taken)
                if ((at-p).sqrMagnitude<Battlefield.SlotGapSquared) return false;
            return true;
        }

        bool Screened(Vector2 p,Vector2 front,int side) =>
            Map.RefugeGround(p,out _,out bool floor,side) && (floor || Person.Screens(Map,p,p+front*FarAlarm,side));

        // A longer line is safe only if the strip between the two posts stays screened.
        bool SameEdge(Vector2 from,Vector2 to,Vector2 front,int side)
        {
            int steps=Mathf.CeilToInt((from-to).magnitude);
            if (steps>12 || !Screened(from,front,side)) return false;
            for (int i=1;i<steps;i++)
                if (!Screened(Vector2.Lerp(from,to,i/(float)steps),front,side)) return false;
            return true;
        }

        // Whoever stands at the click can walk straight there, or sees him over a low wall.
        bool SameStreet(Vector2 click,Vector2 at)
        {
            if (!clickStreet.TryGetValue(at,out bool same))
                clickStreet[at]=same=Map.Routes.OpenSegment(click,at,Travel.Foot) || Map.ClearView(click,Laws.StandingEye,at,Crouched);
            return same;
        }

        void LookRound(Vector2 click,int side)
        {
            var asked=(click,side,GroundRevision(side),Map.HotWindows.Count==0 ? -1 : Ticks);
            if (clickAsked.Equals(asked)) return;
            clickAsked=asked;
            clickStreet.Clear();
            clickRound.Clear();
            clickPosts.Clear();
            clickWidth=Map.StreetWidth(click);
            Map.CoverPlaces(click,side,null,30,clickCover);
        }

        // The cover a leader standing there can send his men to in a straight line.
        (int first,int count) PostsRound(Vector2 at)
        {
            if (clickRound.TryGetValue(at,out var round)) return round;
            int first=clickPosts.Count;
            for (int i=0;i<clickCover.Count;i++)
                if ((clickCover[i].at-at).sqrMagnitude<=144 && Map.Routes.OpenSegment(at,clickCover[i].at,Travel.Foot)) clickPosts.Add(i);
            return clickRound[at]=(first,clickPosts.Count-first);
        }

        // Give a contested stretch to the squad that loses the most places without it.
        MovePlace NextFront(Vector2 click,Vector2 front,int side,float interval,bool street)
        {
            int largest=0;
            foreach (var p in formation)
                if (Rank(p.Unit)==0 && !placed.Contains(p)) largest=Mathf.Max(largest,p.Unit.Present);
            anchors.Clear();
            for (int i=0;i<clickCover.Count;i++)
            {
                var point=clickCover[i].at;
                if (!faced[i] || !(faced[i]=FreePlace(point,claims))) continue;
                // Two leaders cannot share one position. A free pair of posts
                // can still be reached by the next squad from just behind it.
                var at=point;
                foreach (var other in placed)
                {
                    var delta=point-other.Point;
                    if (delta.sqrMagnitude>=LeaderGap) continue;
                    at=other.Point+delta.normalized*ClearGap;
                    if (CanLead(at)) break;
                    at=point-front*7;
                    break;
                }
                if (CanLead(at)) anchors.Add((at,at!=point && !Screened(at,front,side),null));
            }

            // Counting is the long part of the work, so only the places somebody asks about are counted.
            int Seats(int anchor)
            {
                var (at,open,known)=anchors[anchor];
                if (known is { } seats) return seats;
                fitting.Clear();
                fitting.Add(at);
                var (first,count)=PostsRound(at);
                for (int i=first;i<first+count && fitting.Count<largest;i++)
                {
                    var post=clickCover[clickPosts[i]].at;
                    if (!faced[clickPosts[i]] || !FreePlace(post,fitting)) continue;
                    if ((post-at).sqrMagnitude<=64 || SameEdge(at,post,front,side)) fitting.Add(post);
                }
                seats=fitting.Count-(open ? 1 : 0);
                anchors[anchor]=(at,open,seats);
                return seats;
            }

            bool CanWalk(Vector2 from,Vector2 at)
            {
                if (!walks.TryGetValue((from,at),out bool open)) walks[(from,at)]=open=Map.Routes.Reachable(from,at,Travel.Foot);
                return open;
            }

            bool CanLead(Vector2 at)
            {
                if ((at-click).sqrMagnitude>900 || !Map.Routes.Free(at,Travel.Foot) || !FreePlace(at,claims)) return false;
                return (!street || SameStreet(click,at)) && !PlaceTaken(formation[0].Unit,at,front);
            }

            MovePlace next=null;
            Vector2 goal=default;
            int loss=-1;
            float best=float.PositiveInfinity;
            foreach (var p in formation)
            {
                if (Rank(p.Unit)!=0 || placed.Contains(p)) continue;
                var from=FormationStart(p.Unit);
                int seats=0, alternate=0;
                float cost=float.PositiveInfinity;
                var choice=p.Point;
                // A good wall on the other wing must not fold a drawn line in half.
                bool InReach(Vector2 at) => p.LineSlot is not Vector2 slot || (at-slot).sqrMagnitude<=interval*interval*.25f;
                nearest.Clear();
                for (int i=0;i<anchors.Count;i++)
                {
                    var at=anchors[i].at;
                    if (InReach(at)) nearest.Add(((p.Point-at).sqrMagnitude+1.4f*Vector2.Distance(from,at)+.45f*(click-at).sqrMagnitude,i));
                }
                nearest.Sort();
                // The nearest one with room for them all, or the one with the most room.
                foreach (var (d,i) in nearest)
                {
                    if (seats==p.Unit.Present) break;
                    if (anchors[i].seats<=seats || !CanWalk(from,anchors[i].at) || Mathf.Min(p.Unit.Present,Seats(i)) is var count && count<=seats) continue;
                    (choice,cost,seats)=(anchors[i].at,d,count);
                }
                if (seats==0) continue;
                foreach (var (_,i) in nearest)
                {
                    if (alternate==seats) break;
                    if (!(anchors[i].seats<=alternate) && (anchors[i].at-choice).sqrMagnitude>=LeaderGap && CanWalk(from,anchors[i].at))
                        alternate=Mathf.Max(alternate,Mathf.Min(seats,Seats(i)));
                }
                int missed=seats-alternate;
                if (missed<loss || missed==loss && cost>=best) continue;
                next=p;
                goal=choice;
                loss=missed;
                best=cost;
            }
            if (next!=null) next.Point=MoveGoal(goal);
            return next;
        }

        void PlaceUnit(MovePlace place,Vector2 click,Vector2 front,Vector2 across,Vector2 observer,bool supporting,int looks)
        {
            bool street=looks>1;
            var u=place.Unit;
            int rank=Rank(u);
            var mode=u.Stats.Travel;
            var ideal=place.Point;
            float best=float.NegativeInfinity;
            var routes=Map.Routes;
            bool vehicle=!u.Stats.Human;
            var size=vehicle ? Routes.WreckSize(u) : default;
            var from=FormationStart(u);
            float tip=float.NegativeInfinity;
            foreach (var other in placed)
                if (Rank(other.Unit)==0) tip=Mathf.Max(tip,Vector2.Dot(other.Point-click,front));
            bool line=tip>float.NegativeInfinity;
            int quality=-1;
            bool crowded=false;

            void Offer(Vector2 point)
            {
                var at=MoveGoal(point);
                if (Mathf.Abs(Vector2.Dot(at-click,across))>30 || !routes.Free(at,mode)) return;
                float behind=(line ? tip : 0)-Vector2.Dot(at-click,front);
                if (supporting && (Vector2.Dot(click-at,front)<size.x || vehicle && routes.InTrench(at))) return;
                if (line && (rank==1 && !street && behind<size.x || rank==3 && (behind<1 || behind>50))) return;
                float d=(at-ideal).sqrMagnitude;
                float score=-d-1.4f*Vector2.Distance(at,u.Position);
                int fit=0;
                float nearest=float.PositiveInfinity;
                foreach (var other in placed)
                {
                    var delta=other.Point-at;
                    float gap=delta.sqrMagnitude;
                    if (Rank(other.Unit)==0) nearest=Mathf.Min(nearest,gap);
                    if (!vehicle)
                    {
                        if (!other.Unit.Stats.Human && BlocksMan(-delta,other.Facing==default ? front : other.Facing,Routes.WreckSize(other.Unit),Rank(other.Unit)==1)) return;
                    }
                    else if (other.Unit.Stats.Human)
                    {
                        if (gap<81) return;
                    }
                    else
                    {
                        if (rank==1 && Rank(other.Unit)==1 && gap<13*13) return;
                    }
                }
                bool Stands(Vector2 way) => routes.OpenSegment(at-way*(size.x+1.25f),at+way*size.x,mode);
                var facing=front;
                if (vehicle && rank!=1 && !Stands(front)) return;
                if (!vehicle && !FreePlace(at,claims)) return;
                if (rank==1)
                {
                    if (!line || nearest<=19.5f*19.5f) fit=1;
                    if (street && SameStreet(click,at)) fit+=2;
                    if (fit<quality || fit==quality && score+130<=best) return;
                    // Down whichever street its gun looks, best straight ahead. Behind a bank or the corner of a house only a part of it shows.
                    bool stands=false;
                    for (int i=0;i<looks;i++)
                    {
                        var way=i==0 ? front : Person.Rotate(front,(i%2==1 ? 1 : -1)*(i+1)/2*22.5f);
                        if (!Stands(way)) continue;
                        if (!stands) facing=way;
                        stands=true;
                        var target=Map.Size.Clamp(at+way*40);
                        if (!Map.ClearView(at,u.Stats.Eye,target,1.3f)) continue;
                        facing=way;
                        var wing=Vector2.Perpendicular(way)*size.y;
                        score+=60+(!Map.ClearView(at,.9f,target,1.3f) || !Map.ClearView(at+wing,.9f,target,1.3f) || !Map.ClearView(at-wing,.9f,target,1.3f) ? 70 : 0);
                        break;
                    }
                    if (!stands) return;
                }
                else if (rank==2)
                {
                    score+=22*(Map.Natural(at)-Map.Natural(ideal));
                    if (score+55<=best) return;
                    if (Map.ClearView(at,u.Stats.Eye,Map.Size.Clamp(at+front*48),1.3f)) score+=55;
                }
                else if (rank==3)
                {
                    if (quality==3 && score<=best || !routes.OpenSegment(at,at-front*8,mode)) return;
                    float height=vehicle ? 2.4f : 1.35f;
                    if (!Map.ClearView(observer,1.6f,at,height))
                    {
                        // A single ray grazing a corner can leave most of the crew in view.
                        // Screen both shoulders and look from either side of the approach.
                        var margin=across*(vehicle ? size.y : 1.4f);
                        fit=1;
                        if (!Map.ClearView(Map.Size.Clamp(observer-across*4),1.6f,at,height) &&
                            !Map.ClearView(Map.Size.Clamp(observer+across*4),1.6f,at,height))
                        {
                            fit=2;
                            if (!Map.ClearView(observer,1.6f,at-margin,height) &&
                                !Map.ClearView(observer,1.6f,at+margin,height)) fit=3;
                        }
                    }
                }
                bool OnSomebody()
                {
                    foreach (var other in placed)
                        foreach (var man in other.Places)
                            if (BlocksMan(man.At-at,facing,size,rank==1)) return true;
                    return false;
                }
                if (fit<quality || fit==quality && score<=best || vehicle && OnSomebody() || PlaceTaken(u,at,facing,!crowded) ||
                    !routes.Reachable(from,at,mode)) return;
                quality=fit;
                best=score;
                place.Point=at;
                place.Facing=vehicle ? facing : default;
            }

            void Search()
            {
                Offer(ideal);
                if (rank!=0 || best==float.NegativeInfinity)
                    for (int i=1;i<=300 && (i<=72 || best==float.NegativeInfinity || rank==1 && street && quality<2);i++)
                    {
                        float a=i*2.4f;
                        Offer(ideal+Mathf.Sqrt(i)*1.55f*(across*BattleMath.Cos(a)+front*BattleMath.Sin(a)));
                    }
                // A squad may have moved to cover on the far flank. Search the line
                // itself when the neighbourhood of the nominal slot cannot serve it.
                if (rank==1 && line && quality<1 || rank==3 && quality<3)
                    for (int back=5;back<=50;back+=3)
                        for (int x=-30;x<=30;x+=3)
                            Offer(click+front*((line ? tip : 0)-back)+across*x);
            }

            Search();
            // Better close beside our own people than not at all.
            if (best==float.NegativeInfinity) { crowded=true; Search(); }
            if (best==float.NegativeInfinity) place.Refusal="No clear approach";
        }

        // The pointer rests in one place for many pictures, and the search out there is long.
        [LanLocal("Kept for the order preview; the order itself carries the places")]
        (Vector2 from,Vector2 click,int ground,Vector2 near) beyond;

        // Clicked far beyond water or wire that none of them can pass, the whole formation goes as near as the ground allows.
        // The search for places goes some 25 m round the click, so only ground half as near leaves room for every one of them.
        Vector2 WithinReach(Vector2 click)
        {
            var nav=Map.Routes;
            Group first=null;
            foreach (var place in formation)
            {
                var u=place.Unit;
                if (u.Stats.Helicopter) return click;
                if (nav.NearestReachable(u.Position,click,u.Stats.Travel,out _,12)) return click;
                first??=u;
            }
            if (first==null) return click;
            int ground=nav.RevisionOf(first.Stats.Travel);
            if (beyond.from!=first.Position || beyond.click!=click || beyond.ground!=ground)
                beyond=(first.Position,click,ground,nav.NearestReachable(first.Position,click,first.Stats.Travel,out var near,nav.WholeMap) ? near : click);
            return beyond.near;
        }

        // Another of ours stands there, is on his way there or has been given the place with this click.
        bool PlaceTaken(Group unit,Vector2 at,Vector2 front,bool others=true) =>
            Taken(Team(unit),new Routes.Strip(at,front,unit.Stats.Human ? Vector2.zero : Routes.WreckSize(unit)),formation,others);

        // Half a metre beyond the hull, and a clear 25 degree arc for six metres beyond the bow.
        static bool BlocksMan(Vector2 delta,Vector2 front,Vector2 half,bool gun)
        {
            float ahead=Vector2.Dot(delta,front),side=Mathf.Abs(Vector2.Dot(delta,Vector2.Perpendicular(front)));
            return Mathf.Abs(ahead)<half.x+.5f && side<half.y+.5f ||
                gun && ahead>0 && ahead<half.x+6 && side<ahead*BattleMath.Tan(25*Mathf.Deg2Rad);
        }

        readonly MarchPlan marchPlan=new(), previewPlan=new();

        readonly List<(Vector2 at,bool sheltered)> marchCover=new();

        bool TryWedge(MarchPlan plan,Vector2 at,Vector2 forward)
        {
            if (!plan.Team.Stats.AssaultSquad || plan.Directed || plan.KeepClose || plan.Fit<4 ||
                Map.SightShare(Ticks)<1 ||
                Map.OnRoad(at) || !Map.Routes.OpenSegment(plan.From,at,Travel.Foot)) return false;
            // Leave half the trip for forming up and half for the advance.
            float interval=SquadInterval((at-plan.From).magnitude/2,posted:false);
            if (interval<FightingInterval) return false;
            // Keep the file through a bottleneck even when the far end is clear.
            var across=Vector2.Perpendicular(forward);
            float width=0;
            int rank=0;
            for (int i=0;i<plan.Count;i++)
            {
                if (i==plan.Guide) continue;
                ref var man=ref plan.Men[i];
                if (!man.NeedsPost) { man.Goal=at; continue; }
                ++rank;
                int row=(rank+1)/2;
                float side=rank%2==1 ? 1 : -1;
                man.Offset=rank==5 ? Vector2.up*interval :
                    new Vector2(side*Mathf.Sqrt(3),1)*(row*interval/2);
                width=Mathf.Max(width,Mathf.Abs(man.Offset.x));
                var wing=across*man.Offset.x;
                man.Goal=at+wing-forward*man.Offset.y;
                if (!Map.Routes.OpenSegment(at,man.Goal,Travel.Foot) ||
                    !Map.Routes.OpenSegment(plan.From+wing,man.Goal,Travel.Foot) ||
                    !ClearOfParked(plan,at,man.Goal)) return false;
            }
            // A free point for the leader need not leave room for his wings.
            return !Taken(plan.Team,new Routes.Strip(plan.From,at,width));
        }

        // Reserve distinct, mutually accessible endpoints before the local
        // messages go out. Fold a blocked wing around the destination rather
        // than snapping several walkers onto the same side of a wall.
        bool PlanMarch(MarchPlan plan,Vector2 forward,Vector2 at,bool deploy,List<MovePlace> company=null)
        {
            var s=plan.Team;
            var men=plan.Men;
            ref var guide=ref men[plan.Guide];
            int flank=-1;
            bool boarding=!plan.Preview && s.Accepted.Purpose==MovePurpose.Board;
            // Rebuild the same claims as the orders arrive. A radio delay or a new
            // order can free a spot, so never use a preview as simulation state.
            plan.Claims.Clear();
            plan.Vehicles.Clear();
            void ReserveHull(Group unit,Vector2 point,Vector2 facing) =>
                plan.Vehicles.Add((point,facing==default ? forward : facing,Routes.WreckSize(unit),Rank(unit)==1));
            bool group=company!=null;
            if (group)
            {
                foreach (var other in company)
                    if (other.Unit.Stats.Human)
                        foreach (var post in other.Places) plan.Claims.Add(post.At);
                    else ReserveHull(other.Unit,other.Point,other.Facing);
            }
            else if (!plan.Preview && deploy && plan.Directed && PlayerSide(s.Side))
            {
                foreach (var other in Desk(s.Side).Units)
                {
                    if (other.Id==s.Id || other.OrderedAt!=s.Accepted.OrderedAt || other.Order!=Intent.Move ||
                        !other.Ready) continue;
                    group=true;
                    if ((at-other.Destination).sqrMagnitude>24*24) continue;
                    var peers=Team(other);
                    if (!other.Stats.Human) { ReserveHull(other,other.Destination,peers.LastOrder==other.Issued ? peers.Heading : default); continue; }
                    if (peers.LastOrder!=other.Issued || peers.MarchOrder!=peers.LastOrder) plan.Claims.Add(other.Destination);
                    else foreach (var mate in peers.People) if (mate.Mobile) plan.Claims.Add(mate.MarchGoal);
                }
            }
            // Nobody is reported and the player asked for no front: look towards the street of the town that isn't ours.
            var street=deploy && !group && !boarding && !plan.Directed && !guide.Threat.HasValue ? OpenStreet(s,at) : null;
            plan.Lookout=street is { } next ? (next.at-at).normalized : default;
            var front=street.HasValue ? plan.Lookout : forward;
            bool wall=deploy && !boarding && WallPosts(plan,at,out flank);
            if (!wall) guide.Goal=at;
            at=wall ? guide.Goal : FootGoal(at);
            marchCover.Clear();
            if (deploy && !boarding && !wall)
            {
                // In a town they take the street from wall to wall. With nobody reported either side of it will do.
                float across=group ? 0 : Map.StreetWidth(at);
                Map.CoverPlaces(at,s.Side,guide.Threat ?? (group || across>0 ? null : at+front*FarAlarm),
                    group ? 12 : Mathf.Max(8,Mathf.CeilToInt(across)),marchCover);
                if (street.HasValue || across>0) marchCover.RemoveAll(place=>!KeepsBlock(at,place.at));
                if (group && !guide.Threat.HasValue)
                    for (int j=marchCover.Count-1;j>=0;j--)
                        if (!Screened(marchCover[j].at,forward,s.Side)) marchCover.RemoveAt(j);
                // The leader as well, unless the player drew a front there.
                if (across>0 && !plan.Directed)
                {
                    float near=float.PositiveInfinity;
                    foreach (var (spot,_) in marchCover)
                        if ((spot-at).sqrMagnitude<near && Map.Routes.OpenSegment(at,spot,Travel.Foot) && ClearOfParked(plan,at,spot) &&
                            RoomAt(plan,guide.Who,spot)) (guide.Goal,near)=(spot,(spot-at).sqrMagnitude);
                }
            }
            bool open=deploy && !group && !boarding && !wall && marchCover.Count==0 && TryWedge(plan,at,front);
            int protectedMen=group && Screened(guide.Goal,forward,s.Side) ? 1 : 0;
            int rank=0;
            for (int i=0;!open && i<plan.Count;i++)
            {
                if (i==plan.Guide) continue;
                ref var p=ref men[i];
                if (!p.NeedsPost) { p.Goal=at; continue; }
                ++rank;
                float phase=p.Who.ScanTurn*2.4f+plan.Order*.83f;
                float side=rank%2==1 ? 1 : -1;
                var (width,depth,frontage)=rank switch
                {
                    <=2 => (2.95f,1.45f,2.8f),
                    5 => (0f,5.55f,0f),
                    _ => (4.35f,4.55f,5.65f)
                };
                p.Offset=new Vector2(side*width+.46f*BattleMath.Sin(phase),depth+.52f*side+.38f*BattleMath.Cos(phase))*(1+.24f*s.Spacing);
                if (boarding) p.Offset=new Vector2(side*1.1f,((rank+1)/2)*1.3f);
                if (wall && p.Goal!=default) continue;
                p.Goal=at;
                var offset=Vector2.Perpendicular(front)*p.Offset.x-front*p.Offset.y;
                var threat=p.Threat ?? guide.Threat;
                // Deploy abreast on a directed frontage. Keep the deeper
                // travelling formation until the final approach.
                if (plan.Directed || threat.HasValue && (threat.Value-at).sqrMagnitude<24*24)
                    offset=Vector2.Perpendicular(forward)*side*frontage-
                        forward*(rank==5 ? 3.2f : .7f*side+.45f*BattleMath.Cos(phase));
                var watch=threat ?? at+(rank==5 ? -front : front+Vector2.Perpendicular(front)*side)*12;
                float best=float.NegativeInfinity;
                // Reserve the narrow strip behind an obstacle before considering open ground.
                foreach (var (spot,sheltered) in marchCover)
                    if (!group || (spot-at).sqrMagnitude<=64) Offer(spot,true,sheltered);
                if (group && best==float.NegativeInfinity && 3*protectedMen<2*plan.Fit)
                    foreach (var (spot,sheltered) in marchCover)
                        if ((spot-at).sqrMagnitude>64 && SameEdge(at,spot,forward,s.Side)) Offer(spot,true,sheltered);
                if (best>float.NegativeInfinity) { protectedMen++; continue; }
                for (int k=0;k<32;k++)
                {
                    float angle=phase+k*2.4f;
                    Offer(k==0 ? at+Vector2.ClampMagnitude(offset,6.4f) :
                        at+new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*(1.9f+.13f*k),false);
                }

                void Offer(Vector2 spot,bool cover,bool sheltered=false)
                {
                    // Nobody can stand inside a parked vehicle, or behind the one the squad gathers at.
                    bool InReach() => Map.Routes.OpenSegment(at,spot,Travel.Foot) && ClearOfParked(plan,at,spot);
                    float gap=(spot-at).sqrMagnitude;
                    bool clear=true;
                    // The wall already has posts for men later in the file.
                    int reserved=wall ? plan.Count : i;
                    for (int j=0;j<reserved;j++)
                    {
                        if (j==i || !men[j].NeedsPost) continue;
                        var separation=spot-men[j].Goal;
                        // A short file gets no spacing credit, but beats having no place at all.
                        if (!cover && !boarding && separation.sqrMagnitude<25 &&
                            Mathf.Abs(Vector2.Dot(separation,Vector2.Perpendicular(front)))<.6f) clear=false;
                        gap=Mathf.Min(gap,separation.sqrMagnitude);
                    }
                    if (gap<(boarding ? 1 : cover ? Battlefield.SlotGapSquared : 3.24f)) return;
                    if (boarding)
                    {
                        float queue=-(spot-at-offset).sqrMagnitude;
                        if (queue>best && InReach()) { best=queue; men[i].Goal=spot; }
                        return;
                    }
                    float score=(clear ? Mathf.Min(10,gap) : 0)-(spot-at-offset).magnitude+(sheltered ? 2 : 0);
                    if (score+4<=best || !InReach()) return;
                    if (Map.Routes.OpenSegment(spot,Vector2.MoveTowards(spot,watch,7),Travel.Foot)) score+=4;
                    if (score<=best || cover && !RoomAt(plan,men[i].Who,spot) ||
                        deploy && (wall || i>=4) && plan.Crowded(i,spot)) return;
                    best=score;
                    men[i].Goal=spot;
                }
            }
            // Nobody's way in crosses another's.
            bool swapped;
            do
            {
                swapped=false;
                for (int i=plan.Guide+1;i<plan.Count;i++)
                {
                    ref var a=ref men[i];
                    if (!a.Mobile || i==flank) continue;
                    for (int j=i+1;j<plan.Count;j++)
                    {
                        ref var b=ref men[j];
                        if (!b.Mobile || j==flank || Vector2.Dot(a.At-b.At,a.Goal-b.Goal)>=-.01f) continue;
                        (a.Goal,b.Goal)=(b.Goal,a.Goal);
                        (a.Offset,b.Offset)=(b.Offset,a.Offset);
                        swapped=true;
                    }
                }
            } while (swapped);
            return open;
        }

        // A preview knows its own side's vehicles and men, never an opponent's.
        bool ClearOfParked(MarchPlan plan,Vector2 from,Vector2 to)
        {
            if (!FreePlace(to,plan.Claims) || Map.TooHot(to,true,plan.Team.Side)) return false;
            foreach (var (at,facing,half,gun) in plan.Vehicles)
                if (BlocksMan(to-at,facing,half,gun)) return false;
            return Map.Routes.ParkedClear(from,to,Travel.Foot,knownTo:plan.Preview ? plan.Team.Alliance : 0);
        }

        bool RoomAt(MarchPlan plan,Person p,Vector2 at) => Map.RoomFor(p,at,ownOnly:plan.Preview);

        // The same five lanes as a sandbag line, seen from over the actual lip, or over the one that is still to be dug.
        internal static int FiringLanes(Battlefield map,Person man,Vector2 at,Vector2 front,Battlefield.SurveyMask survey,bool planned=false)
        {
            if (survey==null && map.Routes.Game is { } battle)
            {
                battle.SurveyForSuppression(man.Team.Side);
                survey=battle.suppressionSurvey;
            }
            var across=Vector2.Perpendicular(front);
            float eye=planned && map.CutWeight(at)<Battlefield.TrenchFloor ? TrenchBanks.LipRise+Person.WatchOverLip :
                Person.WatchHeight(map,survey,at,front,man.Team.Stats.Eye);
            bool launcher=Profile.IsLauncher(man.MemberRole);
            int lanes=0,roads=0;
            for (int i=-2;i<=2;i++)
            {
                var far=at+front*26+across*(7*i);
                if (!map.Size.Inside(far) || !map.ClearSight(at,eye,far,1.4f,survey:survey,smoke:false,
                    reach:Laws.Eye.Clear*Laws.OnKnee)) continue;
                ++lanes;
                if (map.OnRoad(far)) ++roads;
            }
            if (man.Team.Stats.Medical) return -lanes;
            if (!launcher) return lanes;
            int score=roads*6+lanes;
            if (map.Routes.Game is { } game)
                foreach (var seen in game.Desk(man.Team.Side).Contacts.Values)
                    if (seen.Armored && (seen.Position-at).sqrMagnitude<=man.Member.DirectRange*man.Member.DirectRange &&
                        map.ClearSight(at,eye,seen.Position,1.4f,survey:survey,smoke:false))
                        return score+36;
            return score;
        }

        // Keep both ends manned. A short or partly occupied wall can leave
        // men to secure other cover nearby on the same side.
        bool WallPosts(MarchPlan plan,Vector2 at,out int flank)
        {
            flank=-1;
            var s=plan.Team;
            var men=plan.Men;
            int count=plan.Fit;
            if (count<2 || !s.Stats.AssaultSquad && !s.Stats.Medical && !Profile.IsLauncher(s.Role)) return false;
            Vector2 start=default,axis=default;
            float best=PostReach, length=0;
            foreach (var (type,a,b,owner) in Map.Defences)
            {
                if (type!=Works.Sandbags) continue;
                float gap=Battlefield.DistanceToLine(at,a,b);
                // A dragged front beside the wall pins the leader to the click.
                if (gap>=best || gap>=Battlefield.WallCoverReach(type) &&
                    (plan.Directed || owner!=s.Side || Vector2.Dot(plan.From-a,Vector2.Perpendicular(b-a))*
                        Vector2.Dot(at-a,Vector2.Perpendicular(b-a))<0 || Map.AtBags(plan.From) || Map.CutWeight(at)>Battlefield.TrenchBank ||
                    !Map.Routes.OpenSegment(at,Vector2.MoveTowards(Battlefield.NearestOnLine(at,a,b),at,.95f),Travel.Foot))) continue;
                best=gap;
                start=a;
                length=(b-a).magnitude;
                axis=(b-a).normalized;
            }
            if (length<1.75f) return false;
            var back=Vector2.Perpendicular(axis);
            if (Vector2.Dot((best<.25f ? plan.From : at)-start,back)<0) back=-back;
            float span=Mathf.Min(length*.5f,FightingInterval*(count-1)*.5f+.35f);
            var center=start+axis*Mathf.Clamp(Vector2.Dot(at-start,axis),span,length-span);
            var anchor=center+back*.95f;
            int gun=-1;
            for (int i=0;i<plan.Count && gun<0;i++)
                if (men[i].Mobile && i!=plan.Guide && men[i].Who.MemberRole==Role.Guard) gun=i;
            float edge=span-.35f;
            count=Mathf.Min(count,1+Mathf.FloorToInt(2*edge/1.04f));
            Vector2 End(float sign) => center+axis*(sign*edge)+back*.85f;
            int View(Vector2 post) => FiringLanes(Map,men[gun].Who,post,-back,plan.Survey);
            float side=1;
            if (gun>=0)
            {
                int advantage=View(End(1))-View(End(-1));
                if (advantage<0 || advantage==0 && Vector2.Dot(men[gun].At-center,axis)<0) side=-1;
            }
            // Fill the ends inwards. Leave a single leader or the last pair in the middle.
            int next=gun<0 ? 0 : 1;
            float interval=Mathf.Clamp(span*.24f,1.12f,1.39f);
            for (int m=0;m<plan.Count;m++)
            {
                ref var p=ref men[m];
                if (!p.Mobile) continue;
                bool lead=m==plan.Guide;
                int i=lead ? count-1 : m==gun ? 0 : next++;
                p.Goal=default;
                if (!lead && i>=count-1) continue;
                float sign=i%2==0 ? side : -side;
                float pair=interval+.09f*BattleMath.Sin(p.Who.ScanTurn*2.4f);
                float along=count%2==0 ? interval*.5f : 0;
                if (i<2) along=edge;
                else if (count>=5 && i<4) along=edge-pair;
                if (edge<(count-1)*.6f || 2*edge>=(count-1)*FightingInterval) along=edge*(1-2f*(i/2)/(count-1));
                float depth=lead ? 1.24f : i<2 ? .85f : .79f+.08f*BattleMath.Cos(p.Who.ScanTurn*2.4f);
                var post=center+axis*(sign*along)+back*depth;
                if (lead && !Map.AtBags(post)) post-=back*.18f;
                if (!Map.AtBags(post) || !RoomAt(plan,p.Who,post) || plan.Crowded(m,post) ||
                    !Map.Routes.OpenSegment(anchor,post,Travel.Foot) || !ClearOfParked(plan,anchor,post))
                    continue;
                p.Goal=post;
            }
            for (int m=0;m<plan.Count;m++)
            {
                if (!men[m].Mobile || men[m].Goal!=default) continue;
                var who=men[m].Who;
                var alarm=men[m].Alarm;
                var post=Map.Shelter(anchor,available:spot=>
                {
                    // The cover grid wraps around the end of a wall. Beyond the
                    // last bag it gives no protection against fire from the front.
                    if (!Map.RefugeGround(spot,out _,out bool floor,s.Side) ||
                        !floor && Battlefield.DistanceToLine(spot,start,start+axis*length)<2 ||
                        !who.CoveredFrom(Map,alarm,spot,floor) || !RoomAt(plan,who,spot) ||
                        !ClearOfParked(plan,anchor,spot) || plan.Crowded(m,spot)) return false;
                    for (int i=0;i<plan.Count;i++)
                        if (men[i].Mobile && (men[i].Goal-spot).sqrMagnitude<Battlefield.SlotGapSquared) return false;
                    return true;
                });
                if (post!=anchor) men[m].Goal=post;
            }
            if (men[plan.Guide].Goal==default) return false;
            if (s.Stats.Medical || Profile.IsLauncher(s.Role))
            {
                ref var lead=ref men[plan.Guide];
                int bestView=FiringLanes(Map,lead.Who,lead.Goal,-back,plan.Survey);
                for (int i=0;i<plan.Count;i++)
                {
                    if (i==plan.Guide || men[i].Goal==default) continue;
                    int score=FiringLanes(Map,lead.Who,men[i].Goal,-back,plan.Survey);
                    if (score<=bestView) continue;
                    (lead.Goal,men[i].Goal)=(men[i].Goal,lead.Goal);
                    bestView=score;
                }
            }
            flank=gun;
            return true;
        }

        // The sight forecast stands at exactly the posts the order preview draws.
        internal bool SightPlaces(Group unit,Vector2 point,Structure house,List<Place> places,List<Sighting> cover,
            Battlefield.SurveyMask survey,Vector2 arrival=default)
        {
            if (unit.Stats.Human)
                return house==null ? PlacesAt(unit,point,places,cover,arrival,survey:survey) : PlacesIn(unit,house,places,cover,arrival);
            places.Clear();
            cover.Clear();
            point=MoveGoal(point);
            if (house!=null || unit.Stats.Helicopter || !Orderable(unit) || !unit.HasReports ||
                !unit.Reports[unit.LeaderSlot].CanReport || !Map.PassableGoal(point,unit.Stats.Travel)) return false;
            if (!Map.Routes.Nearest(point,unit.Stats.Travel,out var stop)) return false;
            // Taken to come straight there. The real way can bring him in on another bearing.
            var team=Team(unit);
            guidePath.Clear();
            guidePath.Add(stop);
            guidePath.Add(stop);
            stop=Map.Routes.Fit(Routes.WreckSize(team),team.Vehicle.Axles,unit.Position,unit.Reports[unit.LeaderSlot].Facing,guidePath,stop,arrival,out _,unit:team);
            places.Add(new Place(unit.LeaderSlot,stop,PlaceKind.Open,-1,0));
            return true;
        }

        // The places of a squad for Move(g,at,run,arrival), before the order is given. It asks what the
        // player's desk knows and changes nothing. False: the order itself would be refused.
        internal bool PlacesAt(Group g,Vector2 at,List<Place> places,List<Sighting> threats,Vector2 arrival=default,
            List<MovePlace> company=null,Battlefield.SurveyMask survey=null)
        {
            places.Clear();
            threats.Clear();
            if (!Orderable(g) || !g.Stats.Human || !g.HasReports) return false;
            at=MoveGoal(at);
            if (!Map.PassableGoal(at,Travel.Foot)) return false;
            var team=Team(g);
            var posts=NearbyPosts(g,at,out var host,company);
            if (host!=null) return PlacesIn(g,host,places,threats,arrival);
            if (posts==null) at=Alongside(team,at);
            else if (arrival==default) arrival=PostFront(g,posts[0]);
            arrival=arrival.normalized;
            var heading=at-g.Position;
            var forward=arrival!=Vector2.zero ? arrival : heading.sqrMagnitude>1 ? heading.normalized : g.Reports[g.LeaderSlot].Facing;
            var plan=previewPlan;
            plan.Survey=survey;
            plan.Begin(team,g.LeaderSlot,g.Position,g.Issued+1,arrival!=Vector2.zero,preview:true);
            foreach (ref readonly var p in g.Reports)
            {
                Vector2? alarm=p.FireFrom==0 ? null : p.Position+Group.Bearing(p.FireFrom-1)*FarAlarm;
                plan.Add(team.People[plan.Count],p.Position,p.CanReport,p.Condition,alarm,alarm ?? p.News(Ticks)?.Position);
            }
            if (posts==null) PlanMarch(plan,forward,at,deploy:true,company);
            else
            {
                var guide=team.People[plan.Guide];
                AssignPosts(team,guide,posts,-1,forward,plan);
                UncrossTrench(team,guide,plan);
            }
            ReportedThreats(g.Side,at,threats);
            for (int i=0;i<plan.Count;i++)
            {
                if (!plan.Men[i].Mobile) continue;
                var goal=FootGoal(plan.Men[i].Goal);
                bool refuge=Map.RefugeGround(goal,out bool shelter,out bool floor,g.Side);
                var kind=!refuge ? PlaceKind.Open : floor ? PlaceKind.Trench :
                    shelter && !Map.AtBags(goal) ? PlaceKind.Crater : PlaceKind.Wall;
                int shields=0;
                for (int k=0;k<threats.Count;k++)
                {
                    var foe=threats[k];
                    if (floor || refuge && Person.Screens(Map,goal,foe.Position,g.Side) ||
                        !Map.ClearSight(foe.Position,foe.Stats.Eye,goal,Crouched,Map.StructureAt(foe.Position),survey:survey,smoke:false)) shields|=1<<k;
                }
                bool screened=threats.Count==0 && refuge && (floor || Person.Screens(Map,goal,goal+forward*FarAlarm,g.Side));
                places.Add(new Place(i,goal,kind,-1,(byte)shields,screened ? forward : default));
            }
            return true;
        }

        // The same for Garrison(g,house): everyone's window, or the ground by the door for those it has no room for.
        internal bool PlacesIn(Group g,Structure house,List<Place> places,List<Sighting> threats,Vector2 toward=default)
        {
            places.Clear();
            threats.Clear();
            if (!Orderable(g) || !g.Stats.Human || !g.HasReports || house is not { Holdable:true }) return false;
            ReportedThreats(g.Side,house.Center,threats);
            int walls=0;
            for (int k=0;k<threats.Count;k++) if (!house.Contains(threats[k].Position)) walls|=1<<k;
            // They choose in the order they hear of it: the leader, then whoever reacts first.
            // Of two at once the later one is served first.
            var team=Team(g).People;
            var reports=g.Reports;
            choosing.Clear();
            for (int i=0;i<reports.Length;i++) if (reports[i].CanReport) choosing.Add(team[i]);
            if (choosing.Count==0) return false;
            int Turn(Person p) => p.Slot==g.LeaderSlot ? -1 : Siltline.Radio.Reaction(p,p.Slot,g.Issued+1)*32-p.Slot;
            choosing.Sort((a,b)=>Turn(a).CompareTo(Turn(b)));
            Span<Person> men=choosing.ToArray();
            Span<int> posts=stackalloc int[men.Length];
            house.PlanPosts(men,Map,posts,toward.normalized);
            for (int i=0;i<men.Length;i++)
                places.Add(posts[i]<0 ? new Place(men[i].Slot,house.Door,PlaceKind.Open,-1,0) : new Place(men[i].Slot,
                    house.Post(posts[i]),house.IsRoof(posts[i]) ? PlaceKind.Roof : PlaceKind.Window,posts[i],(byte)walls));
            return true;
        }

        readonly List<Person> choosing=new();

        // Ask again when this changes, or the point does. Contacts and parked vehicles count twice a second.
        internal int PlacesRevision(Group g) => HashCode.Combine(g.Id,g.ReceivedAt,g.Issued,GroundRevision(g.Side),Ticks/(Production.TicksPerSecond/2));
        int GroundRevision(int side) => HashCode.Combine(Map.RefugeTerrain,Map.KnownCraters(side).Version,Map.SightRevision);

        internal const float FarAlarm=60;
        const float Crouched=1;
        const int ThreatLimit=8, ThreatRoom=8;

        // Enemies the player has been told of whose weapons reach the spot, nearest first.
        // One stands for everybody within a few metres of him.
        void ReportedThreats(int side,Vector2 at,List<Sighting> threats)
        {
            var desk=Desk(side);
            foreach (var seen in desk.Contacts.Values)
            {
                float d=(seen.Position-at).sqrMagnitude, reach=seen.Stats.DirectRange;
                if (d>reach*reach || desk.Surrendered(seen.Key)) continue;
                int i=threats.Count;
                while (i>0)
                {
                    var other=threats[i-1];
                    float gap=(other.Position-at).sqrMagnitude;
                    if (gap<d || gap==d && other.Key<seen.Key) break;
                    --i;
                }
                threats.Insert(i,seen);
            }
            int kept=0;
            for (int i=0;i<threats.Count && kept<ThreatLimit;i++)
            {
                bool counted=false;
                for (int j=0;j<kept && !counted;j++)
                    counted=(threats[j].Position-threats[i].Position).sqrMagnitude<ThreatRoom*ThreatRoom;
                if (!counted) threats[kept++]=threats[i];
            }
            threats.RemoveRange(kept,threats.Count-kept);
        }
    }
}
