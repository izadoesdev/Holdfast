using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class BridgeChecks
    {
        internal static void Run(Vale vale)
        {
            DistrictCheck(vale,Faction.Union);
            DistrictCheck(Vale.Load(vale.Id==District.RedSalt ? District.Foundry : District.RedSalt),Faction.FreeTowns);
        }

        static void DistrictCheck(Vale vale,Faction faction)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:faction));
            var map=game.Map;
            var roads=map.Routes;
            void Check(bool ok,string issue)
            {
                if (!ok) throw new InvalidOperationException(vale.Name+" bridge / "+issue);
            }
            Check(game.Bridges.Count==4,"missing crossing sites");
            var span=game.Bridges[0];
            var bypass=game.Bridges[1];
            var other=game.Bridges[2];
            foreach (var crossing in game.Bridges)
            {
                foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
                    Check(roads.OpenSegment(crossing.A,crossing.B,mode)==crossing.Open,"wrong initial access");
                Check(!roads.Buildable(crossing.Center),"works can block a deck");
            }
            Check(span.Open && !bypass.Open && !bypass.Ruined && other.Open &&
                map.Size.Mirror(span.Center)==other.Center,"asymmetric opening");
            var top=span.Height(span.Center);
            var ear=new FieldAcoustics();
            bool Listen()
            {
                ear.Listen(map,span.Center,Vector2.right,7,false);
                return ear.PathsChanged;
            }
            float Mark() => FieldMarks.MarkHeight(map,span.Center,false);
            Check(Mark()-top>BridgeSpan.TrackLift-.001f && Listen() && !Listen(),"unstable deck marker or sound path");
            Check(map.Elevation(span.Center)==top && top-map.Bed(span.Center)>1 &&
                !map.AboveGround(span.Center.World(top+1),span.Center.World(top-.4f)),"missing deck collision");
            Check(game.DemolishOrder(game.Groups[0],span.Center,true)!=null,"remote charge");
            var unit=game.StageCheck(1,Role.Line,span.A-span.Axis*2);
            var squad=game.Groups[unit.Id];
            var stock=game.Supplies;
            game.Company.Supplies=Skirmish.DemolitionCost-1;
            Check(game.DemolishOrder(squad,span.Center,true)!=null && span.Fuse==0 &&
                game.Supplies==Skirmish.DemolitionCost-1,"unfunded charge");
            game.Company.Supplies=stock;
            var hash=game.StateHash();
            Check(game.DemolishOrder(squad,span.Center,false)==null && stock==game.Supplies && span.Fuse==0 &&
                hash==game.StateHash(),"preview changed battle");
            Check(game.DemolishOrder(squad,span.Center,true)==null &&
                game.DemolishOrder(squad,span.Center,true)!=null && game.Supplies==stock-Skirmish.DemolitionCost,
                "charge cost or duplicate");
            int due=span.Fuse;
            for (int i=game.Ticks;i<due-1;i++) game.Tick();
            Check(span.Open,"early detonation");
            game.Tick();
            Check(span.Ruined && !map.Bridge(span.Center) &&
                map.AboveGround(span.Center.World(top+1),span.Center.World(top-.4f)),"charge left a solid deck");
            Check(Mark()<top-1 && Listen() && !Listen(),"marker or sound retained the fallen deck");
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
            {
                var path=new List<Vector2>();
                Check(!map.PassableGoal(span.Center,mode) && !roads.OpenSegment(span.A,span.B,mode) &&
                    roads.Plan(span.A,span.B,mode,path,true) && path.Count>1,"no detour for "+mode);
                var previous=span.A;
                foreach (var point in path)
                {
                    Check(roads.OpenSegment(previous,point,mode),"detour crosses a gap");
                    previous=point;
                }
                Check(previous==span.B,"detour stopped short");
            }
            Check(game.OpenBridge(bypass) && !game.OpenBridge(bypass) &&
                roads.OpenSegment(bypass.A,bypass.B,Travel.Wheel) && !span.Open,"bypass did not open independently");
            roads.Scenery(span.Center,1,Travel.Wheel,false);
            Check(game.OpenBridge(span) && span.Temporary && !span.Ruined &&
                !roads.Free(span.Center,Travel.Wheel) && roads.Free(span.Center,Travel.Foot),"repair erased another obstacle");
            Check(Mark()-top>BridgeSpan.TrackLift-.001f && Listen() && !Listen(),"marker or sound missed the replacement deck");
            roads.Scenery(span.Center,1,Travel.Wheel,true);
            Check(roads.OpenSegment(span.A,span.B,Travel.Wheel),"restored crossing still closed");

            game.Detonate(other.Center);
            Check(other.Open && other.Strength<100,"mortar did not weaken the span");
            var truck=game.StageCheck(1,Role.Hauler,other.Center-other.Axis*3).Leader;
            var parked=game.StageCheck(1,Role.Hauler,other.A-other.Axis*4.5f).Leader;
            var walker=game.StageCheck(1,Role.Sniper,other.Center+other.Axis*4).Leader;
            game.DamageBridges(BlastCharge.Hellfire,other.Center.World(other.Height(other.Center)));
            game.Tick();
            Check(other.Ruined && roads.Free(truck.Position,Travel.Wheel) && other.Along(truck.Position)<0 &&
                !Routes.Overlap(Role.Hauler,truck.Position,truck.Facing,Role.Hauler,parked.Position,parked.Facing) &&
                roads.Free(walker.Position,Travel.Foot) && other.Along(walker.Position)>0,"stranded or swapped banks");
        }
    }
}
