using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // The guided battle pairs a launcher house with a tank approaching along its road.
        internal sealed class Ambush
        {
            // Sample spacing, turret height, braking lead and minimum hit chance.
            const float Stride=4, Ring=1.8f, Lead=80, Sure=.75f;
            const int Steady=4;

            readonly Skirmish game;
            readonly VehicleSpec tank;
            internal readonly List<Vector2> road=new();
            int halt, moved;
            Structure blind;
            internal Structure House { get; private set; }
            internal Section Tank { get; private set; }

            internal Ambush(Skirmish game,Town town)
            {
                this.game=game;
                var enemy=game.Of(game.Opposing(game.Viewer));
                tank=VehicleLibrary.For(Profile.Roster[(int)Role.Tank],enemy.Faction);
                var way=new List<Vector2>();
                var routes=game.Map.Routes;
                routes.NearestReachable(town.Center,enemy.Yard,Travel.Wheel,out var from);
                routes.NearestReachable(from,town.Center,Travel.Wheel,out var to);
                routes.Plan(from,to,Travel.Wheel,way,false,null,hull:tank);
                foreach (var turn in way)
                {
                    for (;(turn-from).sqrMagnitude>Stride*Stride;from=Vector2.MoveTowards(from,turn,Stride)) road.Add(from);
                    from=turn;
                }
                int most=0;
                foreach (var house in game.Map.Structures)
                {
                    if (house.BuiltBy!=0 || house.Collapsed || !town.Contains(house.Door)) continue;
                    var view=View(house);
                    if (view.halt<0 || view.seen<=most) continue;
                    (most,halt)=view;
                    House=house;
                }
            }

            // Require a steady shot within rifle range so house and tank fit one picture.
            (int seen,int halt) View(Structure house)
            {
                var launcher=LauncherSpec.For(game.Own.Faction);
                float reach=Mathf.Min(launcher.Effective,Person.RifleRange);
                bool Covers(int post,int k)
                {
                    var line=road[k]-house.Window(post);
                    var along=(road[Mathf.Min(k+1,road.Count-1)]-road[Mathf.Max(k-1,0)]).normalized;
                    float distance=line.magnitude;
                    return house.Available(post) && distance<=reach &&
                        (launcher.Guided || Laws.StationaryChance(Weapon.Launcher,distance,tank,along,line/distance)>=Sure) &&
                        Look.Through(game.Map,house,post,road[k],Ring,launch:(Role.Tank,along),planning:.5f);
                }
                int seen=0,row=0,first=-1;
                for (int k=0;k<road.Count;k++)
                {
                    bool clear=false;
                    if ((road[k]-house.Center).sqrMagnitude<=reach*reach)
                        for (int post=0;post<house.Holders.Length && !clear;post++) clear=Covers(post,k);
                    row=clear ? row+1 : 0;
                    if (!clear) continue;
                    ++seen;
                    if (row==Steady && first<0) first=k;
                }
                return (seen,first);
            }

            // The player may prefer another house, as long as its windows see the road.
            internal bool Accept(Structure house)
            {
                if (house==House) return true;
                if (Tank!=null || house==blind) return false;
                int seen=View(house).halt;
                if (seen<0) { blind=house; return false; }
                (House,halt)=(house,seen);
                return true;
            }

            // It comes in out of sight, farther back while somebody stands there.
            internal void Send()
            {
                var enemy=game.Of(game.Opposing(game.Viewer));
                int start=Mathf.Max(0,halt-(int)(Lead/Stride));
                while (start>0 && game.people.Exists(p=>DistanceSquared(p.Position,road[start])<4*Stride*Stride)) --start;
                Tank=game.Add(enemy.Side,Role.Tank,Skirmish.NextCall(enemy,Role.Tank),road[start]);
                Tank.Leader.PreviousFacing=Tank.Leader.Facing=(road[start+1]-road[start]).normalized;
                Tank.DirectFire(game.Ticks,hold:true);
                Come();
            }

            Group Record => game.Desk(Tank.Side).Units[Tank.Id];

            // Brake in view and hold before the enemy commander assigns another order. A crew that got away from the first
            // missile comes back as soon as it has stopped somewhere else, or was sent there.
            internal void Step()
            {
                if (Tank==null || Record is not { Holding: false, Pending: false } unit) return;
                if (DistanceSquared(Tank.Leader.BrakePoint(game.Map.Routes),road[halt])<4*Stride*Stride) { game.Halt(unit); return; }
                bool called=Tank.PausedFor==OrderPause.None && DistanceSquared(Tank.Destination,road[halt])>=4*Stride*Stride;
                if (!called && Tank.Leader.Velocity.sqrMagnitude>.04f) moved=game.Ticks;
                else if (called || game.Ticks-moved>SearchedInVain) Come();
            }

            void Come()
            {
                moved=game.Ticks;
                game.MoveOrder(Record,road[halt],false,default,null);
            }

            // The gunner has it in his sight and holds the shot, because it could reach our own people beside it.
            internal bool Masked(Person gunner)
            {
                Vector3? from=null;
                var look=new Look(gunner,game.Ticks,true);
                return Record.Holding && look.Spot(game.Map,Tank.Leader,Tank.Leader.Position,out bool blocked,game) &&
                    !blocked && game.FriendlyBlocks(look,Tank.Leader,ref from,out _,out _);
            }

            internal bool Stopped => Tank!=null && (Tank.Leader.Crew.Disabled || !Tank.Leader.Mobile);
        }
    }
}
