using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // While the first town is taken, an enemy tank comes down its road as far as the squads' own eyes reach, stands
        // there with its fire held and drives back. It is the road the marked house looks down. Sight and the report
        // are the ordinary ones, so a tank nobody makes out is never spoken of.
        internal sealed class TankGlimpse
        {
            // The hidden run-up in metres, and the seconds it stands in view, waits for a glance and is given in all.
            const float RunUp=100, Shown=6, Glance=2, Patience=45;

            readonly Skirmish game;
            readonly List<Vector2> road;
            int goal=-1, passed=-1, stood, shownAt=-1, look, lastTick=-1;
            readonly int until;
            readonly float approach;
            bool back;
            internal Section Tank { get; private set; }
            internal bool Over { get; private set; }

            internal TankGlimpse(Skirmish game,Ambush ambush)
            {
                this.game=game;
                road=ambush.road;
                var enemy=game.Of(game.Opposing(game.Viewer));
                approach=RunUp/VehicleLibrary.For(Profile.Roster[(int)Role.Tank],enemy.Faction).Speed;
                until=game.Ticks+Ticked(Patience);
            }

            static int Ticked(float seconds) => (int)(seconds*Production.TicksPerSecond);

            // What our own desk has of it, and nothing before that.
            internal bool Reported => shownAt>=0;
            internal Sighting? Report => Tank!=null && game.OwnDesk.Contacts.TryGetValue(Tank.Leader.Key,out var seen) ? seen : null;

            Group Record => game.Desk(Tank.Side).Units[Tank.Id];

            // The first stretch of road past this one that comes into sight, and is still out of a light launcher's effective range.
            int InSight(int after)
            {
                // Leave room for the squads to march through the approach, first look and radio report.
                float range=Person.AntiArmorEffective;
                foreach (var g in game.OwnGroups)
                    if (g.Stats.Human)
                    {
                        var squad=game.Teams(g.Side)[g.Id];
                        float delay=Siltline.Radio.Delay(squad,game.Own.Yard,game.Supported(squad))/(float)Production.TicksPerSecond;
                        range=Mathf.Max(range,Person.AntiArmorEffective+Laws.MarchReach(g.Stats.Speed,approach+Glance+delay));
                    }
                for (int k=after+1;k<road.Count;k++)
                {
                    bool seen=false;
                    foreach (var g in game.OwnGroups)
                        if (g.Stats.Human)
                            foreach (var p in game.Teams(g.Side)[g.Id].People)
                            {
                                if (!p.Mobile) continue;
                                if (DistanceSquared(p.Position,road[k])<Laws.Square(range)) return -1;
                                seen=seen || new Look(p,game.Ticks,true).Sees(game.Map,road[k],Profile.Roster[(int)Role.Tank].Eye);
                            }
                    if (seen) return k;
                }
                return -1;
            }

            internal void Step()
            {
                if (Over || game.Ticks==lastTick) return;
                lastTick=game.Ticks;
                if (!Reported && Report!=null) shownAt=game.Ticks;
                int leaveAt=Reported ? shownAt+Ticked(Shown) : until;
                if (!back && (game.Ticks>=leaveAt || Closing)) { back=true; stood=0; }
                if (back) { Leave(); return; }
                // It stands from the first look on. The report of it takes a few seconds more.
                if (Watched || Reported)
                {
                    if (goal>=0) game.Halt(Record);
                    goal=-1;
                    return;
                }
                if (game.Ticks<look) return;
                look=game.Ticks+Production.TicksPerSecond/2;
                int next=InSight(passed);
                if (next<0) return;
                if (Tank==null) Send(next);
                else if (next==goal && Record is { EnRoute: false, Pending: false })
                {
                    // It stands where the road is in sight and nobody made it out. The next stretch is nearer.
                    if ((stood+=look-game.Ticks)>=Ticked(Glance)) { passed=goal; stood=0; }
                    return;
                }
                Drive(next);
            }

            void Send(int next)
            {
                var enemy=game.Of(game.Opposing(game.Viewer));
                int start=Mathf.Max(0,next-(int)(RunUp/(road[1]-road[0]).magnitude));
                Tank=game.Add(enemy.Side,Role.Tank,Skirmish.NextCall(enemy,Role.Tank),road[start]);
                Tank.Leader.PreviousFacing=Tank.Leader.Facing=(road[start+1]-road[start]).normalized;
                Tank.DirectFire(game.Ticks,hold:true);
            }

            // The enemy commander may have sent it elsewhere meanwhile. It reports the open ground beside the goal as its own.
            void Drive(int to)
            {
                if (goal==to && DistanceSquared(Record.Destination,road[to])<4*Laws.Square((road[1]-road[0]).magnitude)) return;
                goal=to;
                stood=0;
                game.MoveOrder(Record,road[to],false,default,null);
            }

            // Start back while there is room for the order and the turn, even if the report is still in transit.
            bool Closing
            {
                get
                {
                    if (Tank==null) return false;
                    foreach (var g in game.OwnGroups)
                        if (g.Stats.Human)
                        {
                            float range=Person.AntiArmorEffective+Laws.MarchReach(g.Stats.Speed,Shown);
                            foreach (var p in game.Teams(g.Side)[g.Id].People)
                                if (p.Mobile && DistanceSquared(p.Position,Tank.Position)<=Laws.Square(range)) return true;
                        }
                    return false;
                }
            }

            bool Watched
            {
                get
                {
                    if (Tank==null) return false;
                    foreach (var g in game.OwnGroups)
                        foreach (var p in game.Teams(g.Side)[g.Id].People)
                            if (p.Mobile && new Look(p,game.Ticks,true).Sees(game.Map,Tank.Leader)) return true;
                    return false;
                }
            }

            // It drives for home. Once nobody has seen it for a glance it is out of the battle. The one the ambush waits for comes later.
            void Leave()
            {
                if (Tank!=null && !Tank.Wiped)
                {
                    Drive(0);
                    stood=Watched ? 0 : stood+1;
                    if (stood<Ticked(Glance)) return;
                    game.LeaveField(Tank);
                }
                Over=true;
            }
        }
    }
}
