using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class WeatherChecks
    {
        const int Seed=6, Second=Production.TicksPerSecond;

        internal static string Run()
        {
            var salt=CheckTerrain.Flat();
            var (warning,peak,clear)=Wall(salt);
            var river=Wall(Vale.Load(District.Fallujah));
            var foundry=Vale.Load(District.Foundry);
            float dawn=new Weather(foundry,Seed,0).Sight;
            int held=(int)(Weather.FogStays*Second);
            float standing=new Weather(foundry,Seed,held).Sight;
            float later=new Weather(foundry,Seed,held+30*Second).Sight;
            float lifted=new Weather(foundry,Seed,held+80*Second).Sight;
            Require(standing==dawn && dawn<Person.RifleRange,"Morning fog did not last into the fighting");
            Require(dawn<later && later<lifted && lifted==foundry.Land.Visibility/Person.FootScale,"Morning fog never lifted");
            Choices(salt,foundry);
            Require(new Weather(salt,Seed,0,storm:true).Grounded && new Weather(salt,0,0,storm:true).Grounded &&
                new Weather(salt,0,0,storm:true).Sight!=new Weather(salt,19,0,storm:true).Sight,"A storm did not start over the field, each its own");
            Require(new Weather(salt,0,peak).Visibility==salt.Land.Visibility,"Clear opening changed");
            Require(new Weather(salt,19,0).Arrival!=new Weather(salt,Seed,0).Arrival &&
                new Weather(salt,19,peak).Sight!=new Weather(salt,Seed,peak).Sight,"Seed changed neither onset nor density");
            var advance=Advance(salt,peak);
            Contacts(salt,peak,clear);
            Flights(warning,peak,clear);
            return $"Red Salt warning {warning*Skirmish.Step:F1}s, low {new Weather(salt,Seed,peak).Sight:F1} m at {peak*Skirmish.Step:F1}s, clear {clear*Skirmish.Step:F1}s. "+
                $"Fallujah clear {river.clear*Skirmish.Step:F1}s. Foundry {dawn:F1}/{later:F1}/{lifted:F1} m. {advance}";
        }

        // Seed 6 draws weather and 17 none. A choice overrules the draw, a storm opening the choice.
        static void Choices(Vale salt,Vale foundry)
        {
            float open=foundry.Land.Visibility;
            Require(new Weather(foundry,17,0).Visibility==open && new Weather(foundry,17,0,sky:Sky.Foul).Visibility<open &&
                new Weather(foundry,Seed,0,sky:Sky.Clear).Visibility==open && new Weather(foundry,Seed,0,storm:true,sky:Sky.Clear).Visibility<open &&
                float.IsFinite(new Weather(salt,17,0,sky:Sky.Foul).Arrival) && float.IsPositiveInfinity(new Weather(salt,Seed,0,sky:Sky.Clear).Arrival),
                "A chosen day did not overrule the draw");
            var rules=new MatchRules(BattleMode.TownControl,sky:Sky.Foul);
            var game=new Skirmish(foundry,rules,17);
            using var desk=new LanSession();
            desk.Record(game);
            using var bytes=new System.IO.MemoryStream();
            using (var writer=new System.IO.BinaryWriter(bytes,System.Text.Encoding.UTF8,true))
                desk.Capture(default,42,0,0,null,new List<Group>[9]).Write(writer);
            var saved=desk.ReadBattle(new Wire().Read(bytes.ToArray()));
            Require(saved.Rules.Equals(rules) && game.Map.WeatherAt(0).Visibility<open && game.StartingGround.WeatherAt(0).Visibility<open,
                "The chosen fog was lost on the field or in the save");
        }

        static (int warning,int peak,int clear) Wall(Vale layout)
        {
            int warning=-1,peak=0;
            var last=new Weather(layout,Seed,0);
            for (int tick=1;tick<=Vale.Day*Second;tick++)
            {
                var next=new Weather(layout,Seed,tick);
                if (next.Approaching && warning<0) warning=tick;
                if (next.Visibility<last.Visibility) peak=tick;
                if (next.Visibility>last.Visibility && next.Visibility==layout.Land.Visibility)
                {
                    var low=new Weather(layout,Seed,peak);
                    var sign=new Weather(layout,Seed,warning);
                    Require(warning>=0 && sign.Visibility==layout.Land.Visibility && sign.Arrival>Weather.Warning-Skirmish.Step &&
                        low.Sight is >=20 and <50 && low.Grounded && !next.Grounded,"Missing warning, wall or all-clear");
                    return (warning,peak,tick);
                }
                last=next;
            }
            throw new System.InvalidOperationException("Dust never cleared");
        }

        static void Contacts(Vale layout,int peak,int clear)
        {
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true),Seed);
            var at=new Vector2(400,300);
            var a=game.StageQuiet(1,Role.Tank,at).Leader;
            var b=game.StageQuiet(-1,Role.Tank,at+Vector2.right*80).Leader;
            var contacts=new List<VisibleEnemy>();
            void Check(int tick,bool seen)
            {
                game.Ticks=tick;
                game.VisibleEnemies(1,contacts);
                Require(contacts.Exists(c=>c.Key==b.Key)==seen && new Look(b,tick,true).Sees(game.Map,a)==seen,
                    $"Asymmetric sight or stale contact at {tick}");
            }
            Check(0,true);
            Check(peak,false);
            int first=peak;
            while (first<clear && game.Map.WeatherAt(first).Sight<Vector2.Distance(a.Aperture,b.Aperture)) first++;
            Check(first-1,false);
            Check(first,true);
            Check(clear,true);
        }

        static string Advance(Vale layout,int peak)
        {
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl,versus:true),Seed);
            var map=game.StartingGround;
            var desk=new CommandPost();
            var flag=TownChecks.Seen(map,2);
            var ai=new Commander(game.Rival,map,towns:new[]{flag});
            var post=flag.Center+new Vector2(35,30);
            Require(flag.Contains(post) && Vector2.Distance(post,flag.Center)>map.WeatherAt(peak).Sight,"Overwatch must be inside town, outside dust sight");
            var line=Station(desk,map,Role.Line,flag.BlockCenter(0),1);
            var gun=Station(desk,map,Role.IFV,post,1);
            var reported=new Commander.Picture(game.Rival,game.Structures,map);
            var enemy=new Threat { At=flag.Center, Reach=Person.GunRange };
            Require(reported.Covers(enemy,post),"Clear overwatch did not cover carrier");
            reported.Now=peak;
            Require(!reported.Covers(enemy,post),"Distant overwatch still blocked approach");
            ai.Think(desk,1,false);
            Require(!ai.Orders.Exists(d=>d.Group==gun.Id),"Crew abandoned clear overwatch");
            ReportAt(desk,line,line.Position,peak);
            ReportAt(desk,gun,post,peak);
            ai.Think(desk,peak,false);
            var order=ai.Orders.Find(d=>d.Group==gun.Id && d.Kind==Directive.Move);
            Require(order.Reason!=null && Vector2.Distance(order.Point,flag.Center)<=map.WeatherAt(peak).Sight,
                $"Crew stayed on blind overwatch or moved out of reach: {order.Reason} {order.Point}");
            game.StageEncounter(0);
            game.Ticks=peak;
            game.Viewer=-1;
            var (crew,vehicle)=game.Stage(-1,Role.IFV,post);
            Require(game.Move(vehicle,order.Point) && game.Wait(()=>Vector2.Distance(crew.Position,flag.Center)<=map.WeatherAt(peak).Sight,30),
                $"Carrier never drove into sight from {post} to {order.Point}, now at {crew.Position}");
            return $"IFV held at {Vector2.Distance(post,flag.Center):F1} m in clear air, ordered to {Vector2.Distance(order.Point,flag.Center):F1} m and drove into sight in {(game.Ticks-peak)*Skirmish.Step:F1} s.";
        }

        static void Flights(int warning,int peak,int clear)
        {
            var rules=new MatchRules(BattleMode.Conquest,versus:true,supplies:4000);
            Skirmish Fly(int viewer)
            {
                var game=new Skirmish(CheckTerrain.Flat(),rules,Seed);
                game.StageEncounter(0);
                game.Ticks=warning;
                var (_,craft)=game.Stage(1,Role.BlackHawk,new Vector2(300,300));
                game.Stage(-1,Role.Drone,new Vector2(900,300));
                game.Stage(1,Role.Drone,new Vector2(400,600));
                Require(game.Move(craft,new Vector2(460,300)),"Flight refused before dust");
                game.Viewer=viewer;
                return game;
            }
            var a=Fly(1);
            var b=Fly(-1);
            var pilot=a.Sections(1)[^2].Leader;
            var scout=a.ResidentDesk.Units[^1];
            void Through(int tick)
            {
                while (a.Ticks<tick && a.Winner==0) { a.Tick(); b.Tick(); }
                Require(a.Ticks==tick && b.Ticks==tick && a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),
                    $"Weather replay diverged at {tick}");
            }
            int closed=warning;
            while (closed<peak && !a.Map.WeatherAt(closed).Grounded) closed++;
            Through(closed-1);
            Require(pilot.Airborne && scout.Scouting,"Aircraft never flew before the wall");
            foreach (var game in new[]{a,b})
            {
                var drone=game.Sections(1)[^1];
                var target=game.StageQuiet(-1,Role.Line,drone.DronePoint+Vector2.right*45);
                int viewer=game.Viewer;
                game.Viewer=1;
                Require(game.OrderDive(game.Groups[drone.Id],target.Leader.Key)==null,"Dive refused before dust");
                game.Viewer=viewer;
                Require(game.CallAir(game.Company,0,game.Map.Size.Center)==null,"Support refused before dust");
            }
            Through(closed);
            Require(!a.Company.Air.Active && !a.FlightQuote(a.Rival).Success && pilot.Flight.Land &&
                scout.FlightState==DroneState.Recalling && a.Groups[^1].FlightState==DroneState.Recalling,"Flight remained active");
            Through(peak);
            Require(!pilot.Airborne && scout.FlightState==DroneState.Grounded && a.Groups[^1].FlightState==DroneState.Grounded,"Not grounded at peak");
            foreach (var game in new[]{a,b})
            {
                int viewer=game.Viewer;
                game.Viewer=1;
                Require(game.Move(game.Groups[pilot.Team.Id],new Vector2(500,300)),"Grounded pilot lost next order");
                game.Viewer=viewer;
            }
            Through(peak+10*Second);
            Require(!pilot.Airborne,"New order bypassed grounding");
            Through(clear);
            Require(pilot.Airborne && pilot.Goal==new Vector2(500,300) && scout.Scouting && a.FlightQuote(a.Rival).Success,"Flying failed to resume");
        }
    }
}
