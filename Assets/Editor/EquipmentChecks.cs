using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class EquipmentChecks
    {
        static void Require(bool ok,string why)
        {
            if (!ok) throw new InvalidOperationException("Field equipment: "+why);
        }

        internal static void Run(Vale vale)
        {
            var flat=Vale.Load(vale.Id);
            flat.props=Array.Empty<Vale.Prop>();
            flat.roads=null;
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
            var map=game.Map;
            var road=game.StageCheck(1,Role.Line,map.Size.Center);
            var crew=game.Groups[road.Id];
            var barrier=road.Position+Vector2.right*6;
            var far=barrier+Vector2.right*6;
            bool Lane(Travel mode) => map.Routes.OpenSegment(road.Position,far,mode);
            uint original=game.LanFingerprint();
            Require(game.RoadblockOrder(crew,barrier,false)==null && game.LanFingerprint()==original &&
                game.RoadblockOrder(crew,far,true)!=null && Lane(Travel.Wheel),"preview or distant order changed the lane");
            float initial=game.Supplies;
            Require(game.RoadblockOrder(crew,barrier,true)==null && game.Supplies==initial-55 &&
                game.RoadblockOrder(crew,barrier,true)!=null && Lane(Travel.Wheel),"deployment did not reserve once");
            road.Leader.Suppress(far,1,game.Ticks);
            game.Tick();
            Require(!game.WorkingEquipment(crew) && game.Supplies==initial && Lane(Travel.Wheel),"interrupted deployment left a charge or a barrier");

            var engineers=game.StageCheck(1,Role.Engineer,barrier+Vector2.up*5);
            var builder=game.Groups[engineers.Id];
            var watch=game.StageCheck(1,Role.Line,map.Size.Center+Vector2.up*40);
            var target=game.StageCheck(1,Role.Line,map.Size.Center-Vector2.up*40).Leader;
            Require(game.RoadblockOrder(builder,barrier,true)==null &&
                game.ObservationOrder(game.Groups[watch.Id],watch.Position,true)==null &&
                game.CamouflageOrder(game.Groups[target.Team.Id],target.Position,true)==null,"deployment refused on open ground");
            for (int i=0;i<8*Production.TicksPerSecond;i++) game.Tick();
            var a=barrier-Vector2.up*9;
            var b=barrier+Vector2.up*9;
            Require(!map.Routes.OpenSegment(a,b,Travel.Wheel) && map.Routes.OpenSegment(a,b,Travel.Foot) &&
                map.Routes.Plan(a,b,Travel.Wheel,new(),true) &&
                !game.ClearRoadblock(game.Desk(-1).Units[0],barrier,false),"barrier failed or leaked through fog");
            Require(game.ClearRoadblock(builder,barrier,false) && !map.Routes.Free(barrier,Travel.Wheel) &&
                game.ClearRoadblock(builder,barrier,true) && map.Routes.OpenSegment(a,b,Travel.Wheel),
                "clearance did not reopen the lane exactly on completion");

            var observer=Array.Find(watch.People,p=>p.Spotter);
            Require(observer!=null,"stationary squad left the post empty");
            var edge=observer.Position+Vector2.right*(observer.Sight+10);
            bool Watching() => new Look(observer,game.Ticks,true).Sees(map,edge,1.6f);
            Require(Watching(),"lookout missed an open approach");
            observer.Suppress(edge,1,game.Ticks);
            Require(!Watching(),"suppressed lookout kept the sight bonus");

            game.Viewer=-1;
            var scout=game.StageCheck(-1,Role.Drone,target.Position+Vector2.right*10);
            game.OwnGroups[scout.Id].FlightState=DroneState.Scouting;
            scout.DronePoint=target.Position+Vector2.right*20;
            game.Own.Air=new Sortie { Station=target.Position, End=game.Ticks+Sortie.Duration };
            Require(!game.DroneSees(scout,target) && !game.HasAirContact(target.Key) &&
                new Look(scout.Leader,game.Ticks,true).Sees(map,target),"net did not distinguish air from ground sight");
            var net=target.Position;
            target.Position+=Vector2.right*6;
            Require(game.DroneSees(scout,target) && game.HasAirContact(target.Key),"contact did not return outside the net");
            target.Position=net;
            var impact=net.World(map.Elevation(net));
            var round=new Grenade(impact,impact,-1,game.Ticks);
            game.Scatter(round,null);
            Require(!game.HasAirContact(target.Key),"warning alone destroyed the net");
            game.Blast(round,null);
            Require(!game.Equipment.Exists(e=>e.Kind==EquipmentKind.Camouflage),"blast left the net standing");
        }
    }
}
