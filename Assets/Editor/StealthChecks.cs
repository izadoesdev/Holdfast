using System;
using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class StealthChecks
    {
        internal static void Run(Vale vale)
        {
            Spotting(vale.Size.Center);
            FireOrders();
            Approach();
            Noticed();
            ComesUpUnseen();
        }

        // In Auto a squad that meets somebody who knows nothing of it comes closer low and quietly, and opens fire together.
        static void ComesUpUnseen()
        {
            (Skirmish game,Section team,Section guard,Group unit) Meeting(Tempo tempo=Tempo.Auto)
            {
                var game=CheckTerrain.Flat().Duel();
                var at=new Vector2(260,200);
                var guard=game.StageCheck(-1,Role.Line,at);
                guard.HoldFire=true;
                foreach (var p in guard.People) p.Facing=p.PreviousFacing=Vector2.up;
                var (team,unit)=game.Stage(1,Role.Line,at+Vector2.down*140);
                Require(tempo==Tempo.Auto || game.TempoOrder(unit,tempo)==null,"tempo refused");
                Require(game.Move(unit,at+Vector2.up*30),"move refused");
                return (game,team,guard,unit);
            }
            bool Fires(Skirmish game,Section team) => Array.Exists(team.People,p=>p.RecentlyFired(game.Ticks));

            var (game,team,guard,unit)=Meeting();
            Require(game.AdvanceUntil(1200,()=>team.Stalks==Section.Stalking.Closing) && !Fires(game,team),"walked up to them upright");
            float from=(team.Position-guard.Position).magnitude;
            Require(game.AdvanceUntil(2400,()=>Fires(game,team) || team.Stalks==Section.Stalking.None) && Fires(game,team),
                "the approach ended without their volley");
            Require((team.Position-guard.Position).magnitude<from-Person.ScanInterval && Array.TrueForAll(team.People,p=>p.Stance!=Stance.Stand),"they came no closer, or upright");
            int fired=Array.FindAll(team.People,p=>p.RecentlyFired(game.Ticks)).Length, sights=Array.FindAll(team.People,p=>p.Target!=null).Length;
            Require(2*fired>sights,$"{fired} of {sights} who had somebody in their sights fired together");
            game.Tick();
            Require(team.Stalks==Section.Stalking.None && team.StalkOver==team.LastOrder,"lay there after the volley instead of going on");

            // Whoever turns his gun on them is answered as ever, and not stalked again.
            (game,team,guard,_)=Meeting();
            Require(game.AdvanceUntil(1200,()=>team.Stalks==Section.Stalking.Closing),"no approach");
            guard.HoldFire=false;
            guard.Leader.Acquire(team.Leader,game.Ticks);
            game.Tick();
            Require(team.Stalks==Section.Stalking.None && team.StalkOver==team.LastOrder,"went on creeping in front of a raised gun");

            // One of them can't come along. The others wait for him, but not with an enemy in their sights.
            (game,team,guard,_)=Meeting();
            Require(game.AdvanceUntil(1200,()=>team.Stalks==Section.Stalking.Closing && Array.FindAll(team.People,p=>p.Target!=null).Length is >1 and <6),"nobody in their sights");
            var last=Array.Find(team.People,p=>p.Target==null);
            var stuck=last.Position+Vector2.down*2*Skirmish.LocalReach;
            bool halted=false;
            Require(game.AdvanceUntil(600,()=>
            {
                last.Position=last.Previous=stuck;
                halted|=team.PausedFor==OrderPause.Regrouping;
                return Fires(game,team);
            }) && halted,"lay in front of him and waited for a man who can't come");

            // The player's word goes before it.
            (game,team,_,_)=Meeting(Tempo.Fast);
            Require(!game.AdvanceUntil(1200,()=>team.Stalks!=Section.Stalking.None),"crept though told to go fast");
            (game,team,guard,unit)=Meeting();
            Require(game.AdvanceUntil(1200,()=>team.Leader.Target!=null && team.Stalks==Section.Stalking.Closing),"nobody in his sights");
            Require(game.DirectFire(new(){unit},team.Leader.Target.Key,false,out _,out _)==null,"attack refused");
            Require(game.AdvanceUntil(200,()=>team.Stalks==Section.Stalking.None) && game.AdvanceUntil(400,()=>Fires(game,team)),"held their fire though ordered to attack");
        }

        static void Spotting(Vector2 at)
        {
            var game=CheckTerrain.Flat().Duel();
            var watch=game.StageCheck(1,Role.Line,at);
            foreach (var p in watch.People) p.Facing=Vector2.up;
            var eye=watch.Leader;
            var lane=eye.Position+Vector2.right*86;
            var line=game.StageCheck(-1,Role.Line,lane);
            var recon=game.StageCheck(-1,Role.Scout,lane);
            var marksmen=game.StageCheck(-1,Role.Sniper,lane);
            var contacts=new List<VisibleEnemy>();
            bool Camera(Person p)
            {
                game.VisibleEnemies(1,contacts);
                return contacts.Exists(c=>c.Key==p.Key);
            }
            bool Sees(Person p,int tick=0) => new Look(eye,tick).Sees(game.Map,p);
            foreach (var team in new[]{line,recon,marksmen})
            foreach (var p in team.People)
            {
                p.Position=p.Previous=lane;
                p.Velocity=Vector2.right;
                p.Stance=Stance.Crouch;
            }
            var scout=recon.Leader;
            Require(Camera(scout) && Sees(scout),"ordinary crossing was hidden");
            foreach (var team in new[]{line,recon,marksmen})
                Require(game.TempoOrder(game.Desk(-1).Units[team.Id],Tempo.Quiet)==null,"other seat could not sneak");
            Require(Sees(line.Leader) && Camera(line.Leader) && !Sees(scout) && !Camera(scout) &&
                Array.TrueForAll(marksmen.People,p=>!Sees(p) && !Camera(p)),"flank or marksman pair spotted at the wrong range");
            var unit=game.Desk(-1).Units[recon.Id];
            watch.People[1].Facing=Vector2.right;
            uint hash=game.LanFingerprint();
            Require(game.TempoOrder(unit,Tempo.Auto)==null && game.LanFingerprint()!=hash,"missing LAN state");
            Require(game.TempoOrder(unit,Tempo.Quiet)==null && Camera(scout),"second witness reused the first bearing");
            eye.Facing=Vector2.right;
            Require(Sees(scout),"open front concealed");
            scout.Sheltered=true;
            Require(!Sees(scout),"cover ignored");
            scout.FlareLight=1;
            Require(Sees(scout),"illumination failed to reveal");
            scout.FlareLight=0;
            scout.Sheltered=false;
            eye.Facing=Vector2.up;
            scout.Suppress(eye.Position,.1f,10);
            Require(Sees(scout,10) && !Sees(scout,100),"incoming fire did not break stealth temporarily");
            scout.Position=eye.Position+Vector2.right*8;
            Require(Sees(scout,100) && scout.TargetScore(eye,64,100)<float.MaxValue,"close defence lost");
            recon.DirectFire(100,hold:true);
            Require(scout.TargetScore(eye,64,100)==float.MaxValue,"close contact overrode hold fire");
        }

        static void FireOrders()
        {
            var game=CheckTerrain.Flat().Duel();
            var (mortar,crew)=game.Stage(1,Role.Mortar,new Vector2(260,300));
            Require(game.TempoOrder(crew,Tempo.Quiet)==null && !mortar.CanFireMortar &&
                game.FireMission(crew,crew.Position+Vector2.right*180)==null,"mortar fire discipline");
            Require(game.AdvanceUntil(180,()=>mortar.Mission!=null) && mortar.Mission is { Ordered:true } && mortar.CanFireMortar,
                "ordered mortar mission blocked");

            var (team,unit)=game.Stage(1,Role.Sniper,new Vector2(270,260));
            var p=team.Leader;
            team.People[1].Position=team.People[1].Previous=p.Position+Vector2.down*3;
            var truck=game.StageCheck(-1,Role.Hauler,p.Position+Vector2.right*150).Leader;
            Require(game.TempoOrder(game.Desk(-1).Units[truck.Team.Id],Tempo.Quiet)!=null,"truck accepted stealth");
            Require(game.TempoOrder(unit,Tempo.Quiet)==null && game.TempoOf(unit)==Tempo.Quiet,"marksmen refused stealth");
            int ammo=p.Ammo;
            game.AdvanceTicks(36);
            Require(p.Seen?.Key==truck.Key && p.Target==null && p.Ammo==ammo,"observation failed or unsolicited shot");
            Require(game.DirectFire(new(){unit},truck.Key,false,out _,out _)==null,"direct shot refused");
            game.AdvanceUntil(50,()=>p.Ammo!=ammo);
            var guard=game.StageCheck(-1,Role.Line,p.Position+Vector2.up*86).Leader;
            guard.Team.DirectFire(game.Ticks,hold:true);
            Require(p.Ammo<ammo && !p.Sneaking(game.Ticks) && new Look(guard,game.Ticks).Sees(game.Map,p),
                "direct fire did not reveal the shooter");
            Require(p.Accept(game.Map,p.Position+Vector2.up*10,p.LastOrder+1) && new Look(guard,game.Ticks).Sees(game.Map,p) &&
                !new Look(guard,game.Ticks+80).Sees(game.Map,p),"new route erased the shot or stealth never recovered");
        }

        // Nobody makes out a man who sneaks at the first glance. A squad that walks upright is seen at once.
        static void Noticed()
        {
            const int runs=12;
            float Seconds(bool sneaks,Role watcher)
            {
                int ticks=0;
                for (int run=1;run<=runs;run++)
                {
                    var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true),run);
                    game.StageEncounter(0);
                    var at=new Vector2(260,260);
                    var guard=game.StageCheck(-1,watcher,at);
                    guard.HoldFire=true;
                    foreach (var p in guard.People) p.Facing=p.PreviousFacing=Vector2.right;
                    var (team,unit)=game.Stage(1,Role.Scout,at+Vector2.right*55);
                    team.HoldFire=true;
                    Require(!sneaks || game.TempoOrder(unit,Tempo.Quiet)==null && game.SetPosture(unit,Stance.Crouch),"refused to sneak");
                    foreach (var p in team.People) p.Stance=sneaks ? Stance.Crouch : Stance.Stand;
                    int from=game.Ticks;
                    game.AdvanceUntil(1200,()=>game.Desk(-1).Contacts.ContainsKey(team.Leader.Key));
                    ticks+=game.Ticks-from;
                }
                return ticks*Skirmish.Step/runs;
            }
            foreach (var watcher in new[]{Role.Line,Role.Tank})
            {
                float walks=Seconds(false,watcher), sneaks=Seconds(true,watcher);
                Require(sneaks>walks+1,$"{watcher} noticed a sneaking man after {sneaks:F1} s and an upright one after {walks:F1} s");
            }
        }

        static void Approach()
        {
            var layout=CheckTerrain.Flat();
            layout.props=new[]{ new Vale.Prop { model="PostOffice",x=210,z=211,size=1,radius=4 } };
            var game=layout.Duel();
            var house=game.Map.Structures.Find(b=>b.Model=="PostOffice");
            var (team,unit)=game.Stage(1,Role.Scout,house.Door+Vector2.down*68);
            var p=team.Leader;
            team.DirectFire(0,hold:true);
            Require(game.SetPosture(unit,Stance.Prone) && game.TempoOrder(unit,Tempo.Quiet)==null,"stance refused");
            game.Tick();
            Require(p.Stance==Stance.Prone && team.HoldFire && game.SetPosture(unit,null),"standing orders overwritten");
            Require(game.Move(unit,house.Door+Vector2.down*5),"move refused");
            Require(game.AdvanceUntil(200,()=>p.Velocity.sqrMagnitude>=1) && p.Walking && p.Sneaking(game.Ticks) &&
                p.Stance==Stance.Crouch && p.Velocity.magnitude<team.Speed,"quiet approach did not slow down");
            Require(game.Move(unit,house.Door+Vector2.down*8,run:true),"run refused");
            Require(game.AdvanceUntil(200,()=>p.Running) && !p.Sneaking(game.Ticks) && game.Garrison(unit,house),
                "run or garrison failed");
            Require(game.AdvanceUntil(800,()=>p.CrossingDoor) && p.Sneaking(game.Ticks) && team.HoldFire,"doorway order lost");
            var guard=game.StageCheck(-1,Role.Line,p.Position+Vector2.down*98).Leader;
            guard.Facing=Vector2.up;
            var look=new Look(guard,game.Ticks);
            Require(!look.Sees(game.Map,p) && game.TempoOrder(unit,Tempo.Auto)==null && look.Sees(game.Map,p),
                "doorway ignored concealment or hid an ordinary crossing");
        }
    }
}
