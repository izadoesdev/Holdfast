using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Force
    {
        internal const int RallySeconds=90;
        internal int OverrunAt=-1;
        // Out for good. The clock below no longer counts for this army.
        internal bool Beaten;
        internal int CommandLeft(int ticks) => !Sites[0].Lost ? RallySeconds : Bases==0 ? 0 :
            Math.Max(0,RallySeconds-Math.Max(0,ticks-OverrunAt)/20);
        internal bool InCommand(int ticks)
        {
            if (!Sites[0].Lost) OverrunAt=-1;
            else if (OverrunAt<0) OverrunAt=ticks;
            return CommandLeft(ticks)>0;
        }
    }

    // The road from one place to another, and points on it by the metres driven so far.
    internal sealed class Passage
    {
        readonly List<Vector2> path=new();
        readonly float[] driven;
        internal float Length => driven[^1];

        internal Passage(Routes roads,Vector2 from,Vector2 to)
        {
            // Without a road it is as far as the eye says.
            if (!roads.Nearest(from,Travel.Wheel,out var start,Reach) || !roads.NearestReachable(start,to,Travel.Wheel,out var end) ||
                !roads.YardRoute(start,end,path)) path.Clear();
            path.Insert(0,from);
            path.Add(to);
            driven=new float[path.Count];
            for (int i=1;i<path.Count;i++) driven[i]=driven[i-1]+Vector2.Distance(path[i-1],path[i]);
        }

        // Cells from the middle of a yard to its open ground.
        const int Reach=48;

        internal Vector2 At(float metres)
        {
            int i=1;
            while (i<path.Count-1 && driven[i]<metres) ++i;
            return Vector2.Lerp(path[i-1],path[i],Mathf.InverseLerp(driven[i-1],driven[i],metres));
        }

        // How far along the road passes closest to a place.
        internal float Abeam(Vector2 place)
        {
            float best=float.PositiveInfinity,at=0;
            for (int i=1;i<path.Count;i++)
            {
                var near=Battlefield.NearestOnLine(place,path[i-1],path[i]);
                float off=(near-place).sqrMagnitude;
                if (off<best) (best,at)=(off,driven[i-1]+Vector2.Distance(path[i-1],near));
            }
            return at;
        }

        // At right angles to the road where it passes a place, by its course over so many metres before and after.
        internal Vector2 Across(Vector2 place,float metres)
        {
            float at=Abeam(place);
            return Vector2.Perpendicular((At(at+metres)-At(at-metres)).normalized);
        }
    }

    public sealed partial class Skirmish
    {
        // Every army for itself, until one alliance alone still has a headquarters.
        internal sealed class Conquest : Contest
        {
            internal override string Title => "Conquest";
            internal override bool ProtectedYards => false;
            // Both start the same, however easy the rival is.
            internal override int OpeningSquads(in MatchRules rules,int side) => 2;
            internal override int TownCount(int inLand) => 0;

            // On open ground there is no town to ride to.
            internal override bool Carrier(Vale layout)
            {
                var middle=layout.Middle;
                return layout.City().Length>0 || Array.Exists(layout.props,prop=>Structure.Enterable(prop.model) &&
                    (new Vector2(prop.x,prop.z)-middle).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius);
            }
            internal override bool Launcher(Vale layout) => Carrier(layout);
            internal override Vector2? Approach(Skirmish game,int side) =>
                game.Rules.OpeningCarrier(game.Map.Layout,side) ? game.Map.Layout.Middle : null;

            // Both armies' squads sit in their vehicles when the battle opens, one in the carrier and one on the truck. A
            // player finds them on the road to the town halfway, where each army gets out on its own side. A computer
            // sends its own.
            internal override void Begin(Skirmish game)
            {
                foreach (var f in game.sides)
                {
                    if (Approach(game,f.Side) is not Vector2 town) continue;
                    var routes=game.Map.Routes;
                    var way=new Passage(routes,f.Yard,town);
                    var desk=game.Desk(f.Side);
                    var teams=game.Teams(f.Side);
                    var carrier=teams.Find(static s=>s.Role==Role.IFV);
                    float edge=way.Length-Town.SearchRadius;
                    var across=Vector2.Perpendicular((town-way.At(edge)).normalized)*Commander.Tailgate;
                    foreach (var squad in teams.FindAll(static s=>s.Role==Role.Line))
                    {
                        bool first=squad.Id==0 && carrier.Stats.SeatsFor(carrier.Equipment)>=squad.People.Length;
                        var ride=first ? carrier : teams.Find(static s=>s.Role==Role.Hauler);
                        game.SeatAboard(squad,ride);
                        desk.Receive(new RollCall(squad,game.Ticks,game.FieldStation(squad)),game.Ticks,fromRadio:true);
                        if (game.Rules.IsAI(f.Side)) continue;
                        // The truck leaves the carrier's men room behind their ramp.
                        string error=!routes.NearestReachable(ride.Position,way.At(edge-(first ? 0 : 2*Commander.Tailgate)),Travel.Wheel,out var stop) ||
                            !routes.NearestReachable(f.Yard,way.At(edge+2*Commander.Tailgate)+(first ? across : -across),Travel.Foot,out var post) ? "No way" :
                            game.DropOff(desk.Units[ride.Id],new List<Group>{desk.Units[squad.Id]},stop,post,null,false);
                        if (error!=null) throw new InvalidOperationException($"{ride.Call} can't leave {f.Sites[0].Name}: {error}");
                    }
                }
            }

            internal override string Objective(in MatchRules rules,int side,Vale layout) =>
                rules.Pairs ? "Take both enemy HQs and keep one of yours." :
                rules.TeamCount>2 ? "Be the last army with an HQ." :
                "Take the enemy HQ and keep yours.";
            internal override string Detail(in MatchRules rules,int side,Vale layout) =>
                $"With a forward base you have {TimeLabel.Seconds(Force.RallySeconds)} to retake your HQ.";
            internal override string OpeningReport(in MatchRules rules,int side,Vale layout) => rules.OpeningCarrier(layout,side) ?
                "Your squads are riding to the town halfway."+
                (rules.OpeningCarrier(layout,-side) ? " The enemy is on his way there too." : "")+
                " An AT team stays at your HQ. The third truck pays for a tank. Cancel the tank if you want something else." :
                base.OpeningReport(rules,side,layout);
            internal override string FirstOrder(int side,Vale layout) => "Right-click an enemy base with a combat squad.";
            internal override string Tip(int side) =>
                $"Combat squads take an undefended base in {TimeLabel.Seconds(Site.CaptureSeconds)}.";

            internal override Ending Settle(Skirmish game) =>
                game.Won(game.LastCommand(),Ending.BasesTaken,Ending.BasesLost);

            internal override bool TurnsOnFight => true;
            internal override string ScoreName => "Bases left";
            internal override int? Score(Skirmish game,int side) => game.Of(side).Bases;
            // A headquarters lies outside the towns, so it is the nearest one.
            internal override int DecidedAt(Skirmish game)
            {
                var yard=game.LastFallen.Yard;
                var places=game.Map.Layout.towns;
                return Enumerable.Range(0,places.Length)
                    .OrderBy(i=>(new Vector2(places[i].x,places[i].y)-yard).sqrMagnitude).First();
            }
            internal override bool Decided(Skirmish game,in Change change) =>
                change.Side==game.LastFallen.Side && change.Index==0;

            internal override (string,string) Story(Skirmish game,BattleReport report,Func<int,string> who,Func<int,string> at)
            {
                var fallen=game.LastFallen;
                if (fallen.OverrunAt<0) return default;
                bool won=game.Relative(game.Winner)==1,last=fallen.Bases==0,pairs=game.Rules.Pairs;
                string first=Open(who(game.Winner)),time=at(fallen.OverrunAt);
                if (game.Rules.Parties>2) return won ? ("You outlasted every other army.",$"The last enemy HQ fell at {time}.") :
                    ($"You lost your HQ at {at(game.Own.OverrunAt)}.",$"{first} outlasted every other army.");
                return won ? ($"{first} took the {(pairs ? "last enemy" : "enemy")} HQ at {time}",
                        last ? "and no enemy base was left." : $"and held it for {Force.RallySeconds} seconds.") :
                    ($"{Open(who(game.Viewer))} lost {(pairs ? "its last" : "your")} HQ at {time}",
                        last ? "and had no other base left." : $"and did not retake it within {Force.RallySeconds} seconds.");
            }

            internal override void Compare(Skirmish game,ref LanHash h)
            {
                foreach (var force in game.sides) { h.Add(force.OverrunAt); h.Add(force.Beaten); }
            }
        }

        // Of the beaten side, the army whose headquarters fell last.
        internal Force LastFallen => sides.Where(force=>Hostile(force.Side,Winner)).OrderByDescending(force=>force.OverrunAt).First();

        int LastCommand()
        {
            int survivor=0;
            bool opposed=false;
            foreach (var force in sides)
            {
                if (force.Beaten) continue;
                bool overrun=force.OverrunAt>=0;
                if (!force.InCommand(Ticks)) continue;
                if (!overrun && force.OverrunAt>=0)
                    Desk(force.Side).LogAt(Ticks,DeskUpdate.HeadquartersLost,$"HQ lost. Retake it within {Force.RallySeconds} seconds.",true,force.Yard);
                opposed|=survivor!=0 && Hostile(survivor,force.Side);
                survivor=force.Side;
            }
            // Simultaneous losses leave the field open for a recapture.
            if (opposed)
                foreach (var force in sides)
                    if (!force.Beaten && force.CommandLeft(Ticks)==0) SendHome(force);
            return opposed ? 0 : Rules.Alliance(survivor);
        }

        // Where two armies would end the match, one of several goes home and the others fight on.
        // Nothing it left can be retaken, by itself or by the army that drove it out.
        void SendHome(Force f)
        {
            f.Beaten=true;
            if (f.Air.Active) EndFlight(f,f.Aircraft.Name+" recalled");
            while (f.Works.Count>0) Cancel(f.Works[f.Works.Count-1],false);
            for (int id=0;id<f.Sites.Count;++id)
                if (!f.Sites[id].Lost) Fall(f,id);
            var gone=new List<int>();
            foreach (var s in Teams(f.Side))
            {
                foreach (var p in s.People) gone.Add(p.Key);
                if (!s.Safe && !s.Wiped) LeaveField(s);
            }
            Link(f);
            foreach (var other in sides)
            {
                var desk=Desk(other.Side);
                if (other==f)
                {
                    desk.LogAt(Ticks,DeskUpdate.HeadquartersLost,"HQ is lost for good. Everybody goes home.",true,f.Yard);
                    continue;
                }
                for (int id=0;id<f.Sites.Count;++id)
                    if (desk.SiteUpdates.ContainsKey(SiteKey(f.Side,id)))
                        desk.SiteReport(SiteKey(f.Side,id),f.Sites[id].Type,f.Sites[id].Position,false,Ticks);
                desk.WentHome|=1<<MatchRules.IndexOf(f.Side);
                desk.Discount(gone,Ticks);
                CeaseFire(other.Side);
                desk.LogAt(Ticks,Hostile(other.Side,f.Side) ? DeskUpdate.EnemySurrender : DeskUpdate.HeadquartersLost,
                    Rules.ArmyName(f.Side)+" has lost its HQ and is out of the battle",true,f.Yard,
                    subject:Hostile(other.Side,f.Side) ? Rules.ArmyName(f.Side) : null);
            }
        }
    }
}
