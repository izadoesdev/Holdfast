using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class CratersChecks
    {
        internal static void Run(Vale vale)
        {
            var game=CheckTerrain.Flat().Duel();
            var map=game.Map;
            var at=vale.Size.Center+new Vector2(-128,-128);
            var outer=at+Vector2.right*18;
            map.ViewedCraters=game.ObservedCraters;
            var surface=new LandingSurface();
            surface.SampleImpact(map,at,0);
            var uncut=surface.Floor(at.World(0));
            var scout=new Section(99,1,Role.Sniper,"Scout",at-Vector2.right*6,-1,map,900).Leader;
            scout.Position=scout.Previous=scout.Goal=at-Vector2.right*6;
            Require(map.Refuge(scout,1,out _)==scout.Position,"Unexpected shelter on open ground");
            var terrain=map.RefugeTerrain;
            var start=Fingerprint();
            game.Crater(at.World(0),BlastCharge.Grenade);
            game.Crater(at.World(0),BlastCharge.Autocannon);
            game.Crater(at.World(1),BlastCharge.Howitzer);
            game.Crater(Vector3.zero,BlastCharge.Hellfire);
            Require(start==Fingerprint() && map.Craters.Holes.Count==0,"Small, raised or boundary hit dug the field");

            var left=at-Vector2.right*3;
            var right=at+Vector2.right*3;
            Require(map.ClearSight(left,.08f,right,.08f),"Open approach blocked before impact");
            var survey=new Battlefield.SurveyMask(map);
            survey.Refresh(game.Armies,1);
            int revision=map.SurveyRevision;
            game.Detonate(at);
            Require(map.SurveyRevision==revision && map.ClearSight(left,.08f,right,.08f,survey:survey),
                "A hidden crater invalidated the map or blocked a preview");
            var tread=new Vector3[4];
            for (int i=0;i<4;i++) tread[i]=(at+new Vector2(i%2,i/2)*.3f).World(uncut+.016f);
            Require(!FieldEffects.Displaced(map,tread,0,print:true),"A hidden impact erased a visible track");
            float bottom=map.PhysicalHeight(at);
            var below=at.World(bottom+.12f);
            var shot=ShotPath.First(map,below,right.World(bottom+.12f));
            var pick=ShotPath.Pick(map,at.World(2),at.World(-2));
            Require(shot.Material==CoverMaterial.None && shot.Normal.x<-.1f && shot.Normal.y>0 && Mathf.Abs(shot.Normal.sqrMagnitude-1)<.001f &&
                pick.Normal==Vector3.up,"Impact normal ignored the inner slope or disclosed it to a blind observer");
            Require(bottom<-.4f && shot.Ground && shot.Point.x>at.x+.1f &&
                Mathf.Abs(shot.Point.y-map.PhysicalHeight(shot.Point.Ground()))<.005f &&
                Mathf.Abs(pick.Point.y-uncut)<.005f && game.ShellLanding(at,out _).y==bottom &&
                game.ShellLanding(at,out _,launch:true).y==uncut,"Hidden bowl changed a preview or failed to intercept a shot");
            Require(!map.ClearSight(left,.08f,right,.08f) && map.ClearSight(left,.35f,right,.35f) &&
                map.CrossingSpeed(at,Vector2.right,10,false)<map.CrossingSpeed(at,Vector2.right,10,true) &&
                map.CrossingSpeed(outer,Vector2.right,10,false)==10,"Rim ignored by sight or traffic");
            Require(map.Craters.Holes.Count==1 && Fingerprint()!=start && map.Cuts.Count==0 &&
                !map.RefugeChanged(scout.Position,terrain,1,0),"Mortar burst missed the cover or alerted an absent side");
            Require(map.GroundHeight(at)==uncut && !Landscape.BareSoil(map,at) &&
                game.ObservedCraters.Holes.Count==0 && !map.Sheltered(at,out _,1) &&
                map.Refuge(scout,1,out _)==scout.Position,
                "An unwitnessed impact changed the survey or attracted a soldier");
            game.Crater(at.World(0),BlastCharge.Mortar);
            Require(map.Craters.Holes.Count==1,"Repeated impact duplicated the crater");

            game.StageCheck(1,Role.Sniper,outer);
            game.CraterWatch.Step();
            Require(!map.ClearSight(left,.08f,right,.08f,survey:survey),
                "Discovering the rim did not update the same observer's survey");
            float floor=map.GroundHeight(at);
            // A tilted pick through the same patch must stop on the newly reported floor.
            var floorPoint=at.World(floor);
            var slant=new Vector3(.45f,-1,.2f);
            var opened=ShotPath.Pick(map,floorPoint-slant*3,floorPoint+slant);
            Require(opened.Ground && (opened.Point-floorPoint).sqrMagnitude<.0001f,
                "The visible shell hole still intercepted the pointer at the old height");
            Require(FieldEffects.Displaced(map,tread,0,print:true),"A tyre track floated over the new hole");
            for (int i=0;i<4;i++) tread[i].y=map.GroundHeight(tread[i].Ground())+.016f;
            Require(!FieldEffects.Displaced(map,tread,0,print:true),"Fresh tyre marks lost their crater surface");
            surface.SampleImpact(map,at,0);
            Require(map.RefugeChanged(scout.Position,terrain,1,0) && !map.RefugeChanged(scout.Position,terrain,-1,0) &&
                floor<uncut-.4f && floor>Battlefield.BoardLevel && Landscape.BareSoil(map,at) &&
                surface.Floor(at.World(0))==floor && FieldMarks.CutSurface(map,at)==floor &&
                Mathf.Abs(FieldEffects.GroundPoint(map,at).y-floor-.05f)<.001f,
                "Discovery did not move the ground, contacts and marks together");
            bool bank=false,irregular=false;
            for (int x=-5;x<=5;x++)
            for (int z=0;z<=5;z++)
            {
                var d=new Vector2(x,z)*.5f;
                float height=map.GroundHeight(at+d);
                bank|=height>uncut+.1f;
                irregular|=Mathf.Abs(height-map.GroundHeight(at-d))>.05f;
            }
            Require(bank && irregular,"A round, flat stain replaced the excavated lip");
            var seen=Fingerprint();
            game.Viewer=-1;
            map.ViewedCraters=game.ObservedCraters;
            var hidden=ShotPath.Pick(map,floorPoint-slant*3,floorPoint+slant);
            Require(seen==Fingerprint() && map.GroundHeight(at)==uncut && game.ObservedCraters.Holes.Count==0 &&
                hidden.Ground && Mathf.Abs(hidden.Point.y-uncut)<.005f,
                "Changing seats disclosed a hole or changed the battle");
            game.Rival.Air=new Sortie { Station=at,End=Sortie.Duration };
            game.CraterWatch.Step();
            game.Rival.Air=default;
            Require(map.GroundHeight(at)==floor && map.Craters.Shelters(at) &&
                map.Sheltered(at,out var trench) && !trench,"Aerial survey missed the cover");

            scout.Suppress(outer,.15f,1);
            scout.Step(map,1);
            Require(scout.Duty==Duty.SeekingShelter && map.Craters.Shelters(scout.Destination),
                "Pressure did not send a soldier into a newly opened crater");
            // One near miss doesn't hold him there. Judge the hole once he lies in it.
            for (int tick=2;tick<=100 && !(scout.Sheltered && !scout.Walking);tick++) scout.Step(map,tick);
            Require(scout.Sheltered && !scout.InTrench && Person.Screens(map,scout.Position,outer) &&
                game.FragmentCover(scout,null,outer.World(0))==Skirmish.BlastPath.Lip &&
                game.FragmentCover(scout,null,at.World(0))==Skirmish.BlastPath.SameBay,
                "The lip failed to screen outside fire or screened a burst in the same hole");

            var leave=at-Vector2.up*10;
            Require(scout.Accept(map,leave,1),"Fresh order to leave cover was refused");
            for (int tick=101;tick<=300;tick++) scout.Step(map,tick);
            Require(!scout.Sheltered && (scout.Position-leave).sqrMagnitude<.1f,"Cover followed the soldier out");

            game.Crater(at.World(map.CollisionFloor(at)),BlastCharge.Hellfire);
            Require(map.GroundHeight(at)==floor,"A hidden second impact updated an old survey");
            game.Rival.Air=new Sortie { Station=at,End=Sortie.Duration };
            game.CraterWatch.Step();
            Require(map.GroundHeight(at)<floor && map.GroundHeight(at)>Battlefield.BoardLevel,
                "Larger blast failed to deepen the bowl within safe bounds");
            map.Excavate(at-Vector2.up*4,at+Vector2.up*4);
            Require(map.GroundHeight(at)==map.Elevation(at) && map.Sheltered(at,out trench) && trench,
                "An older crater overwrote a new trench");

            uint Fingerprint()
            {
                var hash=Skirmish.LanHash.Start;
                game.CraterWatch.State(ref hash);
                return hash.Value;
            }
        }

    }
}
