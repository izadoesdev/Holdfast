using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class LightChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Illumination: "+reason);
        }

        static void Searches(Person observer,Person subject,int tick)
        {
            var eye=new Person("Lookout",observer.Team,observer.Position,observer.Key,observer.Slot);
            // At the stationary recognition limit P∞ is 1/2. Check the inverse CDF and its mean.
            const int trials=4096;
            const float tau=6.8f;
            var limit=Vector2.right*Laws.Eye.Clear;
            var far=new Person("Distant",subject.Team,eye.Position+Vector2.right*100,subject.Key,subject.Slot);
            var near=new Person("Close",subject.Team,eye.Position+Vector2.right*7,subject.Key+2,subject.Slot+2);
            var delta=far.Aperture-eye.Aperture;
            uint combat=eye.DrawState;
            int total=0, late=0, shortened=0;
            var other=new Person("Neighbour",subject.Team,far.Position,subject.Key+1,subject.Slot+1);
            int cutoff=Mathf.FloorToInt((Laws.SimpleReaction+tau)*Production.TicksPerSecond);
            for (int i=0;i<trials;i++)
            {
                float u=eye.SearchQuantile();
                int found=Laws.SearchTicks(eye,subject,limit,tick);
                int expected=Mathf.CeilToInt((Laws.SimpleReaction-tau*BattleMath.Log(u))*Production.TicksPerSecond);
                Require(found==expected && Laws.SearchTicks(eye,subject,limit/4,tick)<=found,
                    "search did not follow resolved cycles and the exponential law");
                total+=found;
                if (found>cutoff) late++;
                int ready=tick+Laws.SearchTicks(eye,far,delta,tick);
                eye.Acquire(far,tick);
                eye.Acquire(far,tick+1);
                Require(eye.SearchCount==i+1 && eye.SearchQuantile()==u && eye.AcquiredAt==ready,
                    "search preview, acquisition and continued track disagreed");
                for (int change=1;change<=6;change++)
                {
                    eye.Acquire(change%2==1 ? other : far,tick+change);
                    Require(eye.AcquiredAt==ready && eye.SearchQuantile()==u,
                        "switching targets rerolled an uninterrupted search");
                }
                int step=tick+Production.TicksPerSecond;
                int close=step+Laws.SearchTicks(eye,near,near.Aperture-eye.Aperture,step);
                eye.Acquire(near,step);
                Require(eye.AcquiredAt==Mathf.Min(ready,close) && eye.SearchQuantile()==u,
                    "a close contact did not keep the better deadline on the same look");
                if (eye.AcquiredAt<ready) shortened++;
                eye.Acquire(null,step);
            }
            Require(shortened>0,"no pending 100 m search shortened at 7 m");
            float mean=total*Skirmish.Step/trials;
            Require(Mathf.Abs(mean-Laws.SimpleReaction-tau)<4*tau/Mathf.Sqrt(trials)+Skirmish.Step,
                $"mean search including response was {mean:F3} s");
            float tail=BattleMath.Exp((Laws.SimpleReaction-cutoff*Skirmish.Step)/tau);
            Require(Mathf.Abs(late-trials*tail)<4*Mathf.Sqrt(trials*tail*(1-tail)),
                $"{late} of {trials} searches exceeded one time constant");
            eye.Acquire(subject,tick,witnessed:true);
            eye.See(subject,tick);
            eye.DropContact(tick);
            eye.Acquire(subject,tick+1);
            Require(eye.SearchCount==trials && eye.DrawState==combat,"relay or remembered contact spent a draw");
            eye.DropContact(tick+1);
            eye.Acquire(subject,tick+Person.ContactMemory);
            Require(eye.SearchCount==trials+1,"expired sighting skipped the new search");
        }

        static void Night()
        {
            var flat=CheckTerrain.Flat(District.Foundry);
            var town=flat.towns[2].point;
            var lamp=new Vale.Prop { model="Landmark", variety="StreetLamp", x=town.x+12, z=town.y, size=1, radius=.24f };
            flat.props=new[]{lamp};
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns,
                thornFaction:Faction.FreeTowns));
            var at=Skirmish.Illumination.Head(lamp)+Vector2.down*2;
            int noon=Mathf.RoundToInt(Vale.SecondOf(flat.Id,12)*Production.TicksPerSecond);
            int night=Mathf.RoundToInt(Vale.SecondOf(flat.Id,0)*Production.TicksPerSecond);
            var subject=game.StageCheck(-1,Role.Line,at).Leader;
            subject.Position=subject.Previous=at;
            subject.Stance=Stance.Stand;
            var eye=game.StageCheck(1,Role.Line,at-Vector2.right*30).Leader;
            bool Sees(Person p,int tick) => new Look(p,tick).Sees(game.Map,subject,false);
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                var team=new Section(1,1,Profile.Find(Role.Line),"Line",at,-1,game.Map,100,faction:army);
                foreach (var man in team.People)
                {
                    bool thermal=army==Faction.FreeTowns && man.SquadGunner;
                    bool tube=army is Faction.Union or Faction.China ||
                        army==Faction.Frontier && (man==team.Leader || man.SquadGunner);
                    man.Facing=Vector2.right;
                    man.Position=man.Previous=at-Vector2.right*50;
                    Require(Sees(man,noon) && Sees(man,night)==(tube || thermal),army+" night issue "+man.Slot);
                    man.Position=man.Previous=at-Vector2.right*100;
                    Require(Sees(man,night)==thermal && Sees(man,noon),army+" thermal issue "+man.Slot);
                }
            }
            foreach (var man in new[]{eye,subject})
            {
                var card=game.Desk(man.Team.Side).Units[man.Team.Id];
                foreach (int tick in new[]{noon,night})
                {
                    float staff=Laws.SurveySight(card,false,game.Map,tick,man.Slot);
                    Require(staff==new Look(man,tick).SurveyReach(at) && (staff>30)==(tick==noon),
                        "staff and personal survey disagree on side "+man.Team.Side);
                }
            }
            var desk=game.Desk(subject.Team.Side);
            var squad=desk.Units[subject.Team.Id];
            var gunner=Array.Find(subject.Team.People,p=>p.SquadGunner);
            desk.ReportNow(0,subject.Team);
            Require(Laws.SurveySight(squad,false,game.Map,night)>90,"staff missed the reported thermal");
            gunner.Health=Condition.Dead;
            Require(Laws.SurveySight(squad,false,game.Map,night)>90,"staff read an unreported loss");
            subject.Team.LocalReports[gunner.Slot]=new PersonReport(gunner,1);
            desk.ReportNow(1,subject.Team);
            Require(Laws.SurveySight(squad,false,game.Map,night)<30,"thermal transferred to a survivor");
            var raiders=game.StageCheck(1,Role.Specialist,at-Vector2.right*90);
            foreach (var p in raiders.People)
                Require(Sees(p,night)==InfantryKit.RaidVariant(p.Team.Equipment,p.Slot),"a thermal sight belongs only to its wearer");

            Searches(eye,subject,noon);

            game.Ticks=night;
            eye.Position=eye.Previous=at-Vector2.right*30;
            Require(!Sees(eye,night),"unlit man visible across the square");
            game.Light.Step(all:true);
            Require(Sees(eye,night),"the street lamp gave no light");
            game.Map.Cleared.Add((lamp,night,1,default,false));
            game.Light.Step(all:true);
            Require(!Sees(eye,night),"cleared street lamp kept shining");
            var hull=game.StageCheck(1,Role.Tank,at-Vector2.up*6).Leader;
            hull.Injuries=hull.Team.Vehicle.Durability-1;
            game.Light.Step(all:true);
            Require(Sees(eye,night),"vehicle fire gave no light");
            hull.Injuries=0;
            game.Light.Step(all:true);
            Require(!Sees(eye,night),"light outlived the fire");

            var house=game.Map.Raise(at+new Vector2(6,7),at);
            house.Fire=new StructureFire();
            house.Fire.Kindle(house,night-10*Production.TicksPerSecond,at.World(1)); // Long enough for the flames to stand in the window.
            game.Light.Step(all:true);
            Require(Sees(eye,night),"a burning window left the street dark");
            house.Integrity=0;
            house.Spread(game.Map.Routes);
            house.FitRubble();
            house.PostLostAt=new int[house.Holders.Length];
            Array.Fill(house.PostLostAt,night);
            game.Map.Rubble(house);
            game.Light.Step(all:true);
            Require(!Sees(eye,night),"the dust of collapse left the fire exposed");
            game.Ticks+=10*Production.TicksPerSecond;
            game.Light.Step(all:true);
            Require(Sees(eye,game.Ticks),"the fire under the rubble gave no light");
        }

        static void CommanderFlare()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,
                alderFaction:Faction.FreeTowns,thornFaction:Faction.Union,aiMask:1));
            var at=game.Map.Size.Center;
            game.Ticks=Mathf.RoundToInt(Vale.SecondOf(game.Map.Layout.Id,0)*Production.TicksPerSecond);
            var left=game.StageCheck(1,Role.Line,at-Vector2.right*40);
            var right=game.StageCheck(-1,Role.Line,at);
            Direction Plan(Section us,Section them)
            {
                var desk=game.Desk(us.Side);
                desk.ReportNow(game.Ticks,us);
                desk.Receive(new Sighting(them.Leader,game.Ticks,"Scout"),game.Ticks);
                var ai=game.Map.Planner(us.Company);
                ai.Think(desk,game.Ticks,false);
                return ai.Orders.Find(d=>d.Kind==Directive.Illuminate);
            }
            Require(Plan(right,left).Kind!=Directive.Illuminate,"gave away a night sight advantage");
            var order=Plan(left,right);
            var squad=game.Desk(left.Side).Units[left.Id];
            Require(game.FieldOrder(squad,FieldOp.Illuminate,order.Point,false)==BattleOrder.Stale,
                "a player could direct the opposing squad");
            Require(order.Kind==Directive.Illuminate && order.Group==left.Id && order.Point==right.Leader.Position,
                "failed to select the reported contact");
            var error=game.Light.Order(squad,order.Point,true);
            Require(error==null,"resident commander could not light the contact: "+error);
            Require(Plan(left,right).Kind!=Directive.Illuminate,"called for another flare during cooldown");
        }

        static void Firing()
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Faction.Frontier,
                thornFaction:Faction.Union));
            game.Ticks=Mathf.RoundToInt(Vale.SecondOf(flat.Id,0)*Production.TicksPerSecond);
            var at=flat.Size.Center;
            var runner=game.StageCheck(1,Profile.Runner,at).Leader;
            var tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*100).Leader;
            var contacts=new List<VisibleEnemy>();
            bool Shown()
            {
                game.VisibleEnemies(1,contacts);
                return contacts.Exists(c=>c.Key==tank.Key);
            }
            Require(!Shown(),"a runner saw an unlit tank");
            game.AdvancePoseClock();
            game.StageShot(tank,runner);
            Require(Shown() && game.Shots[^1].Seen && runner.Target==null && !runner.Seen.HasValue,
                "an unarmed witness lost the flash or acquired a firing contact");
            game.Map.AddSmoke(((runner.Position+tank.Position)*.5f).World(0),game.Ticks-60);
            game.AdvancePoseClock();
            game.Map.AdvanceSmoke(game.Ticks);
            Require(!Shown(),"a flash defeated smoke");
            game.Map.Smoke.Clear();
            game.Ticks=tank.RevealUntil;
            Require(!Shown(),"a single shot left the tank lit");
            var rifle=game.StageCheck(-1,Role.Line,tank.Position+Vector2.up*12).Leader;
            rifle.Put(at+Vector2.up*100);
            game.IndexPeople();
            var quiet=game.StageShot(rifle,runner);
            Require(quiet.Tick==game.Ticks && !quiet.Seen && !rifle.FlashVisible(game.Ticks),
                "the suppressed rifle did not fire from concealment");
            var report=game.Shots[^1];
            Require(report.Muzzle==report.Impact && report.Shooter<0 && report.Weapon==quiet.Weapon &&
                report.HeardFrom==Group.Octant(Vector2.up)+1,"unseen shot leaked its origin or lost the bearing");
        }

        static void Window()
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Faction.Frontier));
            var at=flat.Size.Center;
            var house=game.Map.Raise(at,at+Vector2.down*14);
            var guard=game.StageCheck(1,Role.Line,house.Door).Leader;
            guard.Put(house.Door);
            Require(guard.Hold(game.Map,house,1),"failed to enter house");
            for (int i=1;i<=400 && !guard.AtPost;i++) guard.Step(game.Map,i);
            Require(guard.WatchingPost,"missing lookout");
            game.Ticks=Mathf.RoundToInt(Vale.SecondOf(flat.Id,12)*Production.TicksPerSecond);
            var enemy=game.StageCheck(-1,Role.Line,guard.Aperture+house.Facing(guard.Post)*110).Leader;
            bool Sees(Person eye,Person target) => new Look(eye,game.Ticks,true).Sees(game.Map,target);
            Require(!Sees(enemy,guard) && Sees(guard,enemy),"expected a concealed window");
            game.StageShot(guard,enemy);
            Require(Sees(enemy,guard),"firing from a window gave no cue");
            guard.See(enemy,game.Ticks);
            enemy.SightFor(guard.Team.Side).LiveWitness=guard;
            guard.Ducked=true;
            Require(Sees(guard,enemy),"a glance below the sill erased the last sighting");
            enemy.Position+=Vector2.right;
            Require(!Sees(guard,enemy),"a ducking lookout tracked movement");
            enemy.Position=guard.Seen.Value.Position;
            game.Ticks+=Person.ContactMemory;
            Require(!Sees(guard,enemy),"a ducking lookout refreshed an old sighting");
        }

        static void VehicleNight()
        {
            var flat=CheckTerrain.Flat(District.Foundry);
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns,
                thornFaction:Faction.Frontier));
            var at=flat.Size.Center;
            int tick=Mathf.RoundToInt(Vale.SecondOf(flat.Id,0)*Production.TicksPerSecond);
            float light=game.Map.SightShare(tick);
            var old=game.StageCheck(1,Role.Tank,at).Vehicle.Optics;
            float limit=old.Reach(light)*Laws.VehicleScale;
            Require(!old.Thermal && Mathf.Abs(limit*Person.FootScale-800)<.01f &&
                old.Reach(light)<old.Reach(1),"T-62 needs its limited infrared sight");
            var pickup=game.StageCheck(1,Role.Warden,at+Vector2.up*20).Vehicle.Optics;
            Require(!pickup.Thermal && pickup.Reach(light)==pickup.Clear*light,"pickup acquired a night channel");
            var source=game.StageCheck(-1,Role.AFV,at+Vector2.right*40);
            var taken=game.Add(1,source.Stats,"Captured",source.Position,captured:source.Leader);
            var glass=source.Vehicle.Optics;
            Require(glass.Thermal && glass.Reach(light)>glass.Clear*light &&
                taken.Leader.Instrument(null)==glass &&
                Laws.SurveySight(game.Groups[taken.Id],false,game.Map,tick)==glass.Reach(light),
                "captured Typhoon lost its station or reported the captor's sight");
        }

        internal static void Run(Vale vale)
        {
            Night();
            CommanderFlare();
            VehicleNight();
            Firing();
            Window();
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,teamCount:4));
            var at=vale.Size.Center;
            var left=game.Sections(1)[0];
            var right=game.Sections(-1)[0];
            var target=game.Sections(2)[0].Leader;
            var unit=game.Groups[0];
            var contacts=new List<VisibleEnemy>();
            // In range for a lit man under goggles, outside the prone silhouette at dusk.
            float range=(Laws.Eye.Reach(game.Map.SightShare(560*Production.TicksPerSecond),NightAid.Tube)+Laws.Eye.Still)/2;
            foreach (var team in new[]{left,right})
                foreach (var p in team.People)
                {
                    p.Facing=Vector2.right*team.Side;
                    p.Previous=p.Position=at-p.Facing*range+Vector2.up*p.Slot;
                }
            target.Previous=target.Position=at;
            target.Stance=Stance.Prone;

            void At(int seconds)
            {
                while (game.Ticks<seconds*Production.TicksPerSecond) game.AdvancePoseClock();
                game.Map.AdvanceSmoke(game.Ticks);
                game.Light.Step(all:true);
            }
            bool Spotted(int side,Person subject)
            {
                game.Viewer=side;
                game.VisibleEnemies(1,contacts);
                return contacts.Exists(c=>c.Key==subject.Key);
            }
            bool Sees(Section team) => new Look(team.Leader,game.Ticks).Sees(game.Map,target);

            At(439);
            Require(game.Light.Order(unit,at,true)!=null && !Spotted(1,target),"daylight or initial concealment");
            At(440);
            var stock=game.Company.Supplies;
            var before=game.LanFingerprint();
            foreach (var force in game.Armies)
            {
                var g=game.Desk(force.Side).Units[0];
                Require(game.Light.Order(g,game.Sections(force.Side)[0].Position,false)==null,
                    "opening squad could not launch for "+force.Side);
            }
            Require(game.Light.Order(unit,new Vector2(float.NaN,1),true)!=null &&
                game.Light.Order(unit,left.Position+Vector2.right*(Skirmish.LightRange+1),true)!=null &&
                game.Light.Order(game.Groups[2],at,true)!=null,"invalid order accepted");
            game.Company.Supplies=Skirmish.LightCost-1;
            Require(game.Light.Order(unit,at,true)!=null && game.Company.Supplies==Skirmish.LightCost-1,
                "spent missing supplies");
            game.Company.Supplies=stock;
            foreach (var p in left.People) p.Strain=1;
            Require(game.Light.Order(unit,at,true)!=null,"pinned squad launched");
            foreach (var p in left.People) p.Strain=0;
            Require(game.Light.Order(unit,at,false)==null && game.LanFingerprint()==before &&
                game.Flares.Count==0 && game.Company.Supplies==stock,"preview or rejection changed the battle");
            var second=game.Sections(1)[1];
            Require(game.Light.Order(unit,at,true)==null && game.Light.Order(game.Groups[1],second.Position,true)!=null &&
                game.Company.Supplies==stock-Skirmish.LightCost && game.Flares.Count==1,"cost or shared cooldown");
            var round=game.Flares[0];
            var star=round.At(10,game.Map.Size);
            Require(round.Open.y>star.y && star.y>game.Map.Elevation(at) &&
                Laws.LightPool(star.y-game.Map.Elevation(at),ParachuteFlare.Candela)<Skirmish.LightRadius*Skirmish.LightRadius,
                "descending star did not narrow the moonlit pool");
            var launched=game.LanFingerprint();
            game.Flares.Clear();
            Require(game.LanFingerprint()!=launched,"launch missing from multiplayer state");
            game.Flares.Add(round);
            At(441);
            Require(!Sees(left) && !Spotted(1,target),"revealed before opening");
            At(443);
            Require(Sees(left) && Sees(right) && Spotted(1,target) && Spotted(-1,target) && !Spotted(-2,target),
                "flare granted remote sight or failed to expose a prone soldier to both armies");
            target.Sheltered=true;
            Require(!Sees(left),"burn defeated physical cover");
            target.Sheltered=false;
            game.Map.AddSmoke(((left.Position+at)*.5f).World(0),game.Ticks);
            At(446);
            Require(!Sees(left) && !Spotted(1,target) && Sees(right),"smoke did not isolate one sightline");
            var friendly=second.Leader;
            friendly.Previous=friendly.Position=at+Vector2.up*2;
            friendly.Stance=Stance.Prone;
            target.Position=at+Vector2.up*(Skirmish.LightRadius+8);
            At(447);
            Require(!Sees(right) && Spotted(-1,friendly),"leaving the pool or friendly exposure");
            target.Position=at;
            At(457);
            Require(Sees(left),"sight did not recover after smoke");
            game.Map.BlockSite(at-Vector2.right*55,6,8);
            Require(!Sees(left) && Sees(right),"light bypassed a solid obstruction");
            int expires=440+(int)(ParachuteFlare.Loft+ParachuteFlare.Burn);
            At(expires-1);
            Require(target.FlareLight>0 && !Sees(right),"burn did not fade");
            At(expires);
            Require(game.Flares.Count==0 && target.FlareLight==0 && !Spotted(-1,target),"expired light retained");
            At(485);
            Require(game.Light.Order(unit,at,false)==null,"second flare never became available");
            foreach (var p in left.People) p.Health=Condition.Dead;
            Require(game.Light.Order(unit,at,true)!=null,"wiped squad launched before its casualty report");
            var error=game.Light.Order(game.Desk(right.Side).Units[right.Id],at,true);
            game.AdvanceSeconds((int)ParachuteFlare.Loft+1);
            Require(error==null && target.FlareLight>0,"battle ticks did not light the target under the opposing flare: "+error);
            At(680);
            Require(game.Light.Order(game.ResidentDesk.Units[0],at,true)!=null,"launched after dawn");
        }
    }
}
