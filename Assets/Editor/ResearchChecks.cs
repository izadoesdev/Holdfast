using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class ResearchChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        // Scenarios testing a particular order start with just its branch.
        internal static void Unlock(Skirmish game,Role role,Force f=null)
        {
            f??=game.Company;
            if (f.CanRecruit(role)) return;
            Require(f.HasLab || game.Prebuild(f,Works.Research)!=null,"No room for research lab");
            Unlock(f,role);
        }

        internal static void Unlock(Force f,Role role) => Skirmish.StudyForCheck(f,role);

        public static void Run(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            var enemy=game.Rival;
            var people=game.Sections(-1)[0].People;
            void Hit(Person p,Force side,float fate=0) => p.ResolveInjury(game.Map,true,fate,game.Ticks,source:side);
            Hit(people[0],enemy);
            Hit(people[1],f,1);
            Require(people[1].Health==Condition.Unable && f.ResearchPoints==0 && enemy.ResearchPoints==0,
                "Friendly fire or an injury credited a kill");
            people[1].ReceiveAid(1);
            people[1].ReceiveAid(1);
            Hit(people[1],enemy);
            Hit(people[2],f,1);
            for (int i=0;i<people[2].AidDeadline;i++) people[2].Step(game.Map,i);
            Require(people[2].Health==Condition.Dead && f.ResearchPoints==1,"Delayed loss credit");
            Hit(people[2],f);
            Hit(people[3],f);
            Require(f.ResearchPoints==2 && f.EarnedPoints==2 && enemy.EarnedPoints==0,"Repeated credit or wrong side");
            Hit(game.Sections(-1)[1].Leader,f);
            Require(f.ResearchPoints==5 && game.Research(Tech.Snipers)!=null && f.ResearchPoints==5,
                "Vehicle reward lost or points spent without a lab");
            var lab=game.Prebuild(Works.Research);
            Require(lab!=null && game.Research(Tech.Snipers)==null && f.ResearchPoints==2 &&
                !f.CanRecruit(Role.Sniper) && f.ActiveStudy?.Id==Tech.Snipers,"Sniper study skipped");
            f.AdvanceResearch();
            Require(game.Research(Tech.Snipers)!=null && game.Research(Tech.Guards)!=null &&
                f.ResearchPoints==2 && f.StudyProgress>0,"Two projects running at once");
            lab.Lost=true;
            Require(game.CancelResearch()==null && f.ResearchPoints==5 && f.EarnedPoints==5 &&
                f.SpentPoints==0 && f.CompletedStudies==0 && f.StudyTicksLeft==0 && f.ActiveStudy==null &&
                game.CancelResearch()!=null && f.ResearchPoints==5,
                "Paused project refund or duplicate cancellation");
            lab.Lost=false;
            Require(game.Research(Tech.Snipers)==null && f.StudyProgress==0,"Project retained cancelled work");
            while (f.StudyTicksLeft>1) f.AdvanceResearch();
            Require(!f.CanRecruit(Role.Sniper) && f.StudySecondsLeft==1 && f.AdvanceResearch()?.Id==Tech.Snipers &&
                f.CanRecruit(Role.Sniper) && !f.CanRecruit(Role.Drone),"Sniper unlocked off schedule");
            Require(f.ResearchPoints==3 && game.Research(Tech.Snipers)!=null && game.Research(Tech.Drones)!=null &&
                f.ResearchPoints==3,"Repeated purchase or overdraft");
            f.CreditLoss(Role.Line);
            Require(game.Research(Tech.Recovery)!=null && game.Research(Tech.Drones)==null &&
                f.ResearchPoints==0,"Skipped branch requirements or lost credit");
            Skirmish.FinishStudyForCheck(f);
            Require(f.CanRecruit(Role.Drone),"Completed project did not unlock role");
            Hit(game.Sections(1)[1].Leader,enemy);
            Require(enemy.ResearchPoints==3 && !enemy.Learned(Tech.Snipers),"Research leaked across forces");
            var next=new Skirmish(vale);
            Require(!next.Company.HasLab && next.Company.ResearchPoints==0 && !next.Company.Learned(Tech.Snipers),
                "Research survived a rematch");

            LabClock(vale);
            StudyQueue(vale);
            ChangePriority(vale);
            AutomaticResearch(vale);
            DistrictResearch(vale);
            CounterOpening(vale);
            RivalResearch(vale);
            ArmorPath(vale,false);
            ArmorPath(vale,true);
            FullTree(vale);
            var normal=WorkAndAid(vale,false);
            var improved=WorkAndAid(vale,true);
            Require(improved.work>normal.work*1.2f && improved.aid>normal.aid*1.3f,
                $"Skill effects missing from construction or aid {normal} -> {improved}");
            MedbayService();
            PostOrders(vale);
            ForwardOrders();
        }

        static void LabClock(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            int period=ResearchNode.LabSeconds*Production.TicksPerSecond;
            void Advance(int ticks) { for (int i=0;i<ticks;++i) game.Tick(); }
            Advance(period);
            Require(f.ResearchPoints==0 && f.LabTicks==0,"Income before construction");
            var first=game.Prebuild(Works.Research);
            var second=game.Prebuild(Works.Research);
            Require(first!=null && second!=null,"Lab backup fixture");
            Advance(period/2);
            first.Lost=true;
            Advance(period/2-1);
            Require(f.ResearchPoints==0 && f.LabSecondsLeft==1,"Lab count changed income");
            // Defenders can retake the first lab while the backup runs.
            first.Lost=second.Lost=true;
            first.Capture=second.Capture=1;
            Advance(Production.TicksPerSecond);
            Require(!f.HasLab && f.ResearchPoints==0 && f.LabTicks==period-1,"Lost labs still progressing");
            first.Lost=false;
            first.Capture=0;
            game.Tick();
            Require(f.ResearchPoints==1 && f.EarnedPoints==1 && f.LabTicks==0,"Lab failed to resume");
        }

        static void StudyQueue(FieldGame field,FieldHud hud)
        {
            var game=field.Game;
            var f=game.Company;
            var queue=f.PlannedStudies;
            ulong empty=game.StateHash();
            Require(!f.AutoResearch && game.PlanResearch(Tech.Tanks)==null && game.StateHash()!=empty &&
                queue.Count==5 && queue[0].Id==Tech.Carriers && queue[4].Id==Tech.Tanks &&
                game.PlanResearch(Tech.AFV)!=null && game.PlanResearch((Tech)999)!=null &&
                f.ActiveStudy==null && f.SpentPoints==0,"Invalid queue before the lab was built");
            Require(f.AdditionalCost(ResearchNode.For(Tech.MobileRelay))==ResearchNode.For(Tech.MobileRelay).Cost &&
                game.PlanResearch(Tech.MobileRelay)==null && queue.Count==6 && f.StudyPlan(Tech.MobileRelay).Cost==24,
                "Shared prerequisites added twice");
            Require(game.RemoveStudy(Tech.IFV)==null && game.RemoveStudy(Tech.Tanks)!=null && queue.Count==3 &&
                queue[1].Id==Tech.AFV && queue[2].Id==Tech.MobileRelay && !f.StudyQueuePaused &&
                f.StudyPlan(Tech.MobileRelay).Cost==9 && game.ClearStudies()==null && game.StateHash()==empty,
                "Removing a path lost a shared step, retained a dependent or changed unrelated state");

            Require(game.PlanResearch(Tech.Drones)==null && game.PlanResearch(Tech.Guards)==null,
                "Unable to plan before construction");
            var lab=game.Prebuild(Works.Research);
            Require(lab!=null,"Queue lab fixture");
            f.CreditLoss(Role.Line);
            game.Tick();
            Require(f.ResearchPoints==1 && f.ActiveStudy==null && !f.CanRecruit(Role.Guard),
                "Queue jumped to the cheaper study");
            f.CreditLoss(Role.Warden);
            game.Tick();
            Require(f.ActiveStudy?.Id==Tech.Snipers && queue.Count==2 && f.SpentPoints==3 &&
                game.PlanResearch(Tech.Sandbags)==null && game.PlanResearch(Tech.Drones)!=null,
                "Queue failed to start, allow additions or reject duplicates");
            Require(hud.StudyWait(f)==null,"Running research reported a delay");
            field.Act(Action.Pause);
            string paused=hud.StudyWait(f);
            lab.Lost=true;
            string offline=hud.StudyWait(f);
            field.Act(Action.Pause);
            Require(!string.IsNullOrEmpty(paused) && !string.IsNullOrEmpty(offline) &&
                paused!=offline && hud.StudyWait(f)==offline,
                "Research did not distinguish a paused game from a lost lab after resuming");
            int time=f.StudyTicksLeft, income=f.LabTicks;
            f.AdvanceResearch();
            Require(f.StudyTicksLeft==time && f.LabTicks==income && queue.Count==3 &&
                game.SetAutoResearch(true)==null && game.CancelResearch()==null &&
                f.SpentPoints==0 && f.ResearchPoints==4 && !f.AutoResearch && f.StudyQueuePaused &&
                queue.Count==2 && queue[0].Id==Tech.Guards,"Offline cancellation lost work or the refund");
            lab.Lost=false;
            f.AdvanceResearch();
            Require(f.ActiveStudy==null && game.ResumeStudies()==null && f.ActiveStudy?.Id==Tech.Guards &&
                game.ClearStudies()==null && queue.Count==0 && f.ActiveStudy?.Id==Tech.Guards,
                "Cancellation spent refunded RP or clearing also cancelled paid work");
            Skirmish.FinishStudyForCheck(f);
            Require(f.CanRecruit(Role.Guard) && !f.CanRecruit(Role.Drone) &&
                game.PlanResearch(Tech.Guards)!=null && !game.Rival.AutoResearch && game.Rival.PlannedStudies.Count==0,
                "Learned project queued again or player plan leaked to the rival");
        }

        static void StudyQueue(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            var q=f.PlannedStudies;
            var root=new GameObject("Research queue check",typeof(RectTransform),typeof(CanvasRenderer));
            root.SetActive(false);
            try
            {
                var field=root.AddComponent<FieldGame>();
                var bind=typeof(FieldGame).GetProperty(nameof(FieldGame.Game));
                bind.SetValue(field,game);
                var hud=root.AddComponent<FieldHud>();
                hud.BindSupplyCheck(field);
                var goal=ResearchNode.For(Tech.Recall);
                // At both widths the first path fits. Adding the second path
                // takes space from the cards for paging arrows.
                foreach (float span in new[]{609f,859f})
                {
                    Require(game.PlanResearch(Tech.IFV)==null,"Could not queue the first research path");
                    hud.StudyWindow(span,q.Count);
                    Require(game.PlanResearch(goal.Id)==null,"Could not extend the research queue");
                    hud.ShowStudy(goal);
                    var (first,slots)=hud.StudyWindow(span,q.Count);
                    int index=f.StudyIndex(goal);
                    Require(first>0 && first<=index && index<first+slots,
                        $"Selected study {index+1} hidden after adding prerequisites at width {span}");
                    hud.PageStudies(-1);
                    Require(hud.StudyWindow(span,q.Count).first+slots==first,"Previous page skipped queued studies");
                    hud.PageStudies(1);
                    Require(hud.StudyWindow(span,q.Count).first==first && game.PrioritizeStudy(goal.Id)==null,
                        "Could not return to the selected study and move it first");
                    hud.ShowStudy(goal,first:true);
                    Require(hud.StudyWindow(span,q.Count).first==0 && q[0].Id==f.NextStudy(goal.Id),
                        $"Priority change hid the first prerequisite at width {span}");
                    Require(game.ClearStudies()==null,"Could not clear the research queue");
                }
                // The queue states below expect a fresh battle.
                bind.SetValue(field,new Skirmish(vale));
                StudyQueue(field,hud);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void ChangePriority(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            var q=f.PlannedStudies;
            Require(game.PlanResearch(Tech.Tanks)==null && game.PlanResearch(Tech.MobileRelay)==null &&
                game.PrioritizeStudy(Tech.MobileRelay)==null && q.Count==6 &&
                q[0].Id==Tech.Carriers && q[1].Id==Tech.AFV && q[2].Id==Tech.MobileRelay &&
                q[5].Id==Tech.Tanks && f.StudyPlan(Tech.MobileRelay).Cost==9,
                "Priority duplicated shared research or skipped a prerequisite");
            ulong planned=game.StateHash();
            Require(game.PrioritizeStudy(Tech.MobileRelay)!=null && game.PrioritizeStudy(Tech.AFV)!=null &&
                game.PrioritizeStudy((Tech)999)!=null && game.PrioritizeStudy(Tech.Snipers)!=null &&
                game.StateHash()==planned,"Invalid priority changed the plan");
            Require(game.PlanResearch(Tech.Drones)==null && game.PrioritizeStudy(Tech.Snipers)==null &&
                game.RemoveStudy(Tech.Drones)==null && q[0].Id==Tech.Snipers &&
                f.ResearchGoals.Count==3 && game.PrioritizeStudy(Tech.Drones)!=null,
                "Removed goal also removed a separately requested prerequisite");
            Require(game.Prebuild(Works.Research)!=null && game.PlanResearch(Tech.Guards)==null,
                "Priority fixture missing lab or guard");
            f.CreditLoss(Role.Line);
            game.Tick();
            Require(f.ActiveStudy==null && game.PrioritizeStudy(Tech.Guards)==null &&
                f.ActiveStudy?.Id==Tech.Guards && f.ResearchPoints==0 && q[0].Id==Tech.Snipers,
                "Affordable first choice did not start, or changed unrelated work");
            game.Tick();
            int ticks=f.StudyTicksLeft;
            Require(game.SetAutoResearch(true)==null && game.PrioritizeStudy(Tech.Tanks)==null &&
                f.AutoResearch && f.ActiveStudy?.Id==Tech.Guards && f.StudyTicksLeft==ticks &&
                f.ResearchPoints==0 && q[0].Id==Tech.Carriers && q[4].Id==Tech.Tanks,
                "Changing priority interrupted paid work or auto research");
            Require(game.CancelResearch()==null && game.PrioritizeStudy(Tech.Snipers)==null &&
                q[0].Id==Tech.Snipers && f.StudyQueuePaused && !f.AutoResearch &&
                f.ActiveStudy==null && f.ResearchPoints==1,"Priority spent a refund while paused");
        }

        static void AutomaticResearch(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            Require(game.Prebuild(Works.Research)!=null && game.SetAutoResearch(true)==null &&
                f.NextProject?.Id==Tech.Guards && f.ActiveStudy==null,"Auto did not preview its first choice");
            Require(game.PlanResearch(Tech.Tanks)==null && f.NextProject?.Id==Tech.Carriers &&
                game.PlanResearch(Tech.Guards)==null,"Manual studies did not take priority over automatic research");
            f.CreditLoss(Role.Line);
            Require(game.RemoveStudy(Tech.Tanks)==null && f.StudyQueuePaused && !f.AutoResearch &&
                f.SpentPoints==0 && game.ResumeStudies()==null && f.ActiveStudy?.Id==Tech.Guards,
                "Removing an unfunded goal spent the saved points");
            Require(game.PlanResearch(Tech.Tanks)==null && game.SetAutoResearch(true)==null,
                "Could not schedule auto after the manual queue");
            var plan=f.StudyPlan(Tech.Tanks);
            int ticks=plan.Elapsed*Production.TicksPerSecond;
            for (int i=0;i<ticks-1;i++) f.AdvanceResearch();
            Require(!f.CanRecruit(Role.Tank) && f.SpentPoints==22 && f.AdvanceResearch()?.Id==Tech.Tanks &&
                f.CanRecruit(Role.Tank) && f.SpentPoints==23,
                "Queue disagreed with the research forecast or auto spent points ahead of manual goals");
            Require(f.ActiveStudy?.Id==Tech.Sandbags && game.SetAutoResearch(false)==null,
                "Auto did not start after the last manual study");
            Skirmish.FinishStudyForCheck(f);
            Require(f.Learned(Tech.Sandbags) && f.NextProject==null && !f.AutoResearch,
                "Stopping automatic research cancelled or replaced a running study");
        }

        static void DistrictResearch(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns));
            var f=game.Company;
            Require(game.Prebuild(Works.Research)!=null,"Missing district lab");
            foreach (var node in ResearchNode.Tree) f.ResearchPoints+=node.Cost;
            int points=f.ResearchPoints;
            foreach (var tech in new[]{Tech.Reaper,Tech.Snipers,Tech.Rangers,Tech.Patrol,Tech.Mortars,Tech.Tanks,
                Tech.AFV,Tech.IFV,Tech.FieldStores,Tech.Ambulances,Tech.Transport,Tech.Workshops,Tech.ToolCarts,Tech.PowerTools})
                Require(game.PlanResearch(tech)!=null && game.Research(tech)!=null && f.ActiveStudy==null &&
                    f.PlannedStudies.Count==0 && f.ResearchPoints==points,"District spent points or queued "+tech);
            var plan=f.StudyPlan(Tech.Sweep);
            Require(game.PlanResearch(Tech.Sweep)==null && f.ActiveStudy?.Id==Tech.Drones &&
                game.PlanResearch(Tech.Fieldcraft)==null && f.PlannedStudies.Count==2 &&
                game.PrioritizeStudy(Tech.Fieldcraft)==null && game.RemoveStudy(Tech.Fieldcraft)==null,
                "Survey crew training lost its shared prerequisite");
            for (int i=0;i<plan.Work*Production.TicksPerSecond;i++) f.AdvanceResearch();
            Require(f.Learned(Tech.Sweep) && f.CanRecruit(Role.Drone) && !f.Learned(Tech.Snipers) &&
                f.ActiveStudy==null && f.PlannedStudies.Count==0,"District drone path disagreed with forecast");
            Require(game.SetAutoResearch(true)==null,"District Auto did not start");
            for (int i=0;i<ResearchNode.Tree.Length && f.ActiveStudy!=null;i++)
                for (int left=f.StudyTicksLeft;left>0;left--) f.AdvanceResearch();
            Require(f.ResearchComplete && !f.AutoResearch && f.ActiveStudy==null && game.SetAutoResearch(true)!=null,
                "District Auto did not finish the available studies");
            Require(f.Learned(Tech.Fieldcraft) && f.Learned(Tech.MobileRelay) && f.Learned(Tech.CrewTraining) &&
                f.Learned(Tech.Replacements) && f.Learned(Tech.Prefab) && f.Learned(Tech.Dispensary) &&
                !f.Learned(Tech.Reaper),"District research dropped shared upgrades or granted a flight");
            f.Personnel=30;
            f.Supplies=500;
            foreach (var model in Profile.Orders)
            {
                bool excluded=model.Family is Role.Mortar or Role.Specialist or Role.Sniper or Role.Tank or
                    Role.IFV or Role.AFV or Role.Ambulance or Role.Workshop;
                if (excluded)
                {
                    uint before=game.LanFingerprint();
                    Require(!f.CanRecruit(model.Family) && game.Enqueue(model)!=null && game.LanFingerprint()==before,
                        "Restricted district order accepted or charged for "+model.Name);
                }
                else
                {
                    Require(game.Enqueue(model)==null && f.Queue[0].Stats==model,"Missing district order "+model.Name);
                    game.CancelProduction(0);
                }
            }
        }

        static void CounterOpening(Vale vale)
        {
            var manual=new Force(1,vale.home,"Manual",0,openCountry:true);
            var auto=new Force(-1,FieldSize.Standard.Mirror(vale.home),"Auto",0,openCountry:true);
            manual.CreditLoss(Role.Warden);
            Require(manual.StudyPlan(Tech.AntiArmor)==manual.StudyPlan(Tech.Carriers) &&
                manual.PlanStudy(Tech.AntiArmor)==null && manual.ActiveStudy?.Id==Tech.Guards,
                "Banked counter path fell behind carriers or skipped its prerequisite");
            auto.SetAutoResearch(true);
            void CheckUnlock(Force f,int seconds,int spent)
            {
                for (int i=1;i<seconds*Production.TicksPerSecond;++i) f.AdvanceResearch();
                Require(!f.CanRecruit(Role.AntiArmor) && f.AdvanceResearch()?.Id==Tech.AntiArmor &&
                    f.CanRecruit(Role.AntiArmor) && !f.CanRecruit(Role.Warden) && f.SpentPoints==spent,
                    $"Counter unlock or spending off schedule at {seconds}s");
            }
            CheckUnlock(manual,75,3);
            // Lab income alone pays for both 1 RP studies before the first 2 RP choice.
            CheckUnlock(auto,340,4);
        }

        static void RivalResearch(Vale vale)
        {
            var game=new Skirmish(vale);
            var rival=game.Rival;
            var first=ResearchNode.RequiredFor(Role.Guard);
            int hz=Production.TicksPerSecond;
            Require(!rival.HasLab && rival.EarnedPoints==0 && rival.ResearchPoints==0 &&
                rival.CompletedStudies==0 && rival.Study(first.Id)!=null,"Rival got a head start");
            // Leave the commander to pay for and build its lab, then save
            // for the first study with no staged kills or injected points.
            for (int i=0;i<180*hz && !rival.HasLab;++i) game.Tick();
            int built=game.Ticks;
            Require(rival.HasLab && rival.EarnedPoints==0,"Missing rival lab or income before construction");
            for (int i=0;i<(ResearchNode.LabSeconds+6)*hz && rival.ActiveStudy==null;++i) game.Tick();
            int started=game.Ticks;
            Require(rival.ActiveStudy==first && started-built>=ResearchNode.LabSeconds*hz-1 &&
                rival.SpentPoints==first.Cost && rival.EarnedPoints==first.Cost && rival.CompletedStudies==0 &&
                rival.StudyTicksLeft==first.Seconds*hz-1,"Rival failed to earn, pay for or start the first study");
            var lab=rival.Sites.Find(site=>site.Type==Works.Research);
            lab.Lost=true;
            lab.Capture=1;
            int left=rival.StudyTicksLeft, income=rival.LabTicks;
            for (int i=0;i<5*hz;++i) game.Tick();
            Require(!rival.HasLab && rival.StudyTicksLeft==left && rival.LabTicks==income &&
                !rival.CanRecruit(Role.Guard),"Rival kept researching after its lab fell");
            lab.Lost=false;
            lab.Capture=0;
            for (int i=1;i<left;++i) game.Tick();
            string locked=rival.ResearchError(Role.Guard);
            Require(locked!=null && game.OrderUnit(rival,Role.Guard)==locked &&
                game.Deploy(rival,Role.Guard,out _)==locked,"Rival recruited before the last study tick");
            game.Tick();
            Require(rival.CompletedStudies==1 && rival.CanRecruit(Role.Guard) && rival.SpentPoints==first.Cost &&
                !game.Company.CanRecruit(Role.Guard) && game.Company.SpentPoints==0 && game.ResidentLog==null,
                "Research leaked to the other side or failed to resume");
            Debug.Log($"Rival lab {built/hz}s, first study {started/hz}s, finished {game.Ticks/hz}s including 5s offline");
        }

        static void ArmorPath(Vale vale,bool funded)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            Require(game.Prebuild(Works.Research)!=null,"Armor lab fixture");
            f.Supplies=500;
            f.Personnel=40;
            if (funded) for (int i=0;i<7;++i) f.CreditLoss(Role.Warden);
            int ticks=0, carrier=0;
            var forecast=f.StudyPlan(Tech.Tanks);
            void Advance()
            {
                // Run both openings in the match. Isolate the later passive
                // clock so contact or a victory cannot alter its income.
                if (funded || carrier==0)
                {
                    game.Tick();
                    Require(game.Winner==0 && f.HasLab,"Match ended during armor opening");
                }
                else f.AdvanceResearch();
                ++ticks;
            }
            foreach (var next in new[]{Tech.Carriers,Tech.AFV,Tech.IFV,Tech.HeavyTransport,Tech.Tanks})
            {
                var node=ResearchNode.For(next);
                while (f.ResearchPoints<node.Cost && ticks<1800*Production.TicksPerSecond) Advance();
                int before=f.ResearchPoints, staff=f.Personnel;
                float supplies=f.Supplies;
                Require(f.NextStudy(Tech.Tanks)==next && (next==Tech.Tanks || game.Research(Tech.Tanks)!=null) &&
                    f.ResearchPoints==before && game.Enqueue(Role.Tank)!=null && game.Research(next)==null &&
                    f.ResearchPoints==before-node.Cost,"Heavy armor skipped "+next);
                for (int i=1;i<node.Seconds*Production.TicksPerSecond;++i) Advance();
                Require(!f.Learned(next) && game.Enqueue(Role.Tank)!=null && f.Queue.Count==0 && f.Reserved==0 &&
                    f.Supplies>=supplies && f.Personnel>=staff,"Early unlock or charge at "+next);
                Advance();
                Require(f.Learned(next),"Missed completion for "+next);
                if (next==Tech.Carriers) carrier=ticks;
            }
            int hz=Production.TicksPerSecond;
            Require(carrier==(funded ? 75 : 300)*hz && ticks==(funded ? 575 : 1755)*hz,
                $"Armor pacing changed, funded={funded}, carrier {carrier/hz}s, tank {ticks/hz}s");
            Require(forecast.Cost==21 && forecast.Work==575 && forecast.Elapsed*hz==ticks &&
                f.StudyPlan(Tech.Tanks)==default,"Forecast disagreed with the completed armor path");
            Require(game.Enqueue(Role.Tank)==null && f.Queue[0].Role==Role.Tank &&
                !f.Learned(Tech.Motorization) && !game.Rival.CanRecruit(Role.Tank),"Armor branch leaked");
            Debug.Log($"Armor timing, banked RP={(funded ? 21 : 0)}, carrier {carrier/hz}s, tank {ticks/hz}s");
        }

        static void FullTree(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            Require(game.Prebuild(Works.Research)!=null,"Missing skill lab");
            int slots=f.Slots, price=game.FleetPrice;
            f.Supplies=500;
            f.Personnel=1;
            var convoy=game.CheckRecruit(f,Role.Hauler,true,null,out var bill);
            Require(convoy.Missing==MissingResource.Personnel && convoy.Error==OrderCheck.Cost(f,bill.cost,bill.staff).Error,
                "Convoy did not account for available personnel");
            f.Personnel=50;
            foreach (var node in ResearchNode.Tree)
            {
                Require(node.Cost>0 && node==ResearchNode.For(node.Id) && !f.Learned(node.Id) &&
                    (node.Requires is not Tech parent || f.Learned(parent)),"Unreachable study "+node.Name);
                foreach (var locked in ResearchNode.Tree)
                {
                    if (locked.Unlock is not Role role || f.Learned(locked.Id)) continue;
                    var reason=f.ResearchError(role);
                    Require(reason!=null && game.Enqueue(role)==reason && f.Queue.Count==0 &&
                        f.Reserved==0 && f.Supplies==500 && f.Personnel==50,"Premature order for "+role);
                }
                f.ResearchPoints=node.Cost;
                Require(node.Seconds>0 && game.Research(node.Id)==null && f.ResearchPoints==0 &&
                    !f.Learned(node.Id) && (node.Unlock is not Role pending || !f.CanRecruit(pending)),
                    "Instant study "+node.Name);
                Skirmish.FinishStudyForCheck(f);
                Require(f.Learned(node.Id) && (node.Unlock is not Role unlocked || game.RecruitError(unlocked)==null),
                    "Study did not unlock "+node.Name);
                if (node.Unlock is Role unit)
                {
                    var reason=game.Rival.ResearchError(unit);
                    Require(reason!=null && game.OrderUnit(game.Rival,unit)==reason &&
                        game.Deploy(game.Rival,unit,out _)==reason,"Rival used the player's "+node.Name);
                }
            }
            Require(f.Slots>slots && game.FleetPrice<price &&
                f.DispatchSeconds(Role.Tank)<Skirmish.Duration(Role.Tank)*.8f &&
                f.DispatchSeconds(Role.Line)<Skirmish.Duration(Role.Line)*.8f &&
                f.DispatchSeconds(Role.Medic)<Skirmish.Duration(Role.Medic)*.6f,"Roster skills missing");
            Require(f.WorkRate(Works.Trench)>f.WorkRate(Works.Bunker) &&
                f.WorkRate(Works.Outpost)>f.WorkRate(Works.Bunker) && Mathf.Approximately(f.WorkRate(Works.ForwardBase)+f.Bonus(Tech.Engineers)/100f,f.WorkRate(Works.Outpost)),
                "Specialized construction rates missing");
            float ConversionBonus(Works type) => f.WorkRate(type,conversion:true)-f.WorkRate(type);
            Require(Mathf.Approximately(ConversionBonus(Works.Bunkhouse),(f.Bonus(Tech.Conversions)+f.Bonus(Tech.Shelters))/100f) &&
                Mathf.Approximately(ConversionBonus(Works.Clinic),f.Bonus(Tech.Conversions)/100f),
                "Shelter frames should add to Refitting only for bunkhouse conversions");
            // The extra order slot, supply discounts and refunds must agree
            // with the actual FOB, including the first order over capacity.
            int cost=f.UnitCost(Role.Line);
            Require(cost<Profile.Roster[(int)Role.Line].Cost && f.QueueLimit>game.Rival.QueueLimit,
                "Recruiting or scheduling benefit missing");
            for (int i=0;i<f.QueueLimit;++i)
                Require(game.Enqueue(Role.Line)==null && f.Supplies==500-(i+1)*cost,"Discounted order failed");
            Require(game.Enqueue(Role.Line)!=null && f.Queue.Count==f.QueueLimit,"FOB exceeded its queue");
            Require(game.FieldTruckQuote(out var full)!=null && full.source==f.Depot && full.waiting &&
                full.cost==f.UnitCost(Role.Hauler) && full.staff==Profile.Roster[(int)Role.Hauler].Personnel,
                "Full queue hid the discounted supply truck quote");
            while (f.Queue.Count>0) game.CancelProduction(0);
            Require(f.Supplies==500 && f.Personnel==50 && f.Reserved==0,"Discounted refund leaked resources");
            var team=game.Sections(1)[0];
            team.Reserve=0;
            f.Sites[0].Ammo=100;
            game.Distribute(f);
            Require(team.Reserve>18 && team.Reserve+f.Sites[0].Ammo==100,"Stock handling lost stores or failed to speed up");
            int first=f.NextRecruits;
            for (int i=0;i<Production.TicksPerSecond*DeliverySchedule.First;i++) game.Tick();
            Require(f.Supplies==500+f.DeliveryStores && f.Personnel==50+first &&
                f.DeliveryStores>DeliverySchedule.Stores && first==DeliverySchedule.FirstRecruits+1,
                "Upgraded delivery did not arrive");
            int next=f.NextRecruits;
            for (int i=0;i<Production.TicksPerSecond*f.Inbound.Interval;i++) game.Tick();
            Require(next==DeliverySchedule.Recruits+1 && f.Personnel==50+first+next &&
                f.Supplies==500+2*f.DeliveryStores,"Regular delivery lost its volunteer or repeated the opening bonus");
        }

        static void ForwardOrders()
        {
            var map=Vale.Load();
            map.props=Array.Empty<Vale.Prop>();
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map);
            var f=game.Company;
            f.Supplies=500;
            f.Personnel=30;
            var at=f.Yard+Vector2.right*45;
            void Finish(Works type,Vector2 p) =>
                game.Complete(new Assignment { Type=type, Side=1, Start=p, End=p });
            Finish(Works.ForwardBase,at);
            Finish(Works.Outpost,at+Vector2.right*20);
            var post=f.Sites[2];
            int first=f.Count;
            Require(post.Parent==f.Sites[1] && f.Depot==f.Sites[0] && game.Enqueue(Role.Medic,post:post)==null &&
                f.Queue[0].Source==post.Parent,"Post ignored its forward supply FOB");
            f.Queue[0].Left=1;
            game.Tick();
            Require(f.Count==first+1,"No forward reinforcements");
            var team=game.Sections(1)[first];
            Require((team.Position-at).magnitude<10 && team.ExitPost==post && team.Leader.Walking,
                "Post request bypassed the forward FOB exit");
            var destination=at+Vector2.down*24;
            Require(game.Move(game.Groups[first],destination) && team.ExitPost==null &&
                game.PostVacancies(f,post)==post.Host.Capacity,"Redirect did not free the reservation");
            for (int i=0;i<20*30;i++) game.Tick();
            Require((team.Position-destination).magnitude<6 && game.Groups[first].Target!=post.Host.Id,
                "Old outpost request overrode a player order");
        }

        static (float work,float aid) WorkAndAid(Vale vale,bool study)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            f.Supplies=500;
            f.Personnel=20;
            Require(game.Prebuild(Works.Research)!=null,"No space for a lab");
            if (study)
            {
                Skirmish.StudyForCheck(f,Tech.Earthworks);
                Skirmish.StudyForCheck(f,Tech.Recovery);
            }
            var at=game.FindSite(f,Works.Bunkhouse,f.Yard,0,18).Value;
            Require(game.Commission(Works.Bunkhouse,at,at,game.Groups[0])==null,"Build order failed");
            var job=f.Works[0];
            for (int i=0;i<900 && job.Workers==0;i++) game.Tick();
            Require(job.Workers>0,"No builders reached the work");
            var patient=game.StageCheck(1,Role.Medic,f.Yard+Vector2.left*11).Leader;
            patient.Wound(false);
            float initial=job.Done;
            for (int i=0;i<16;i++) game.Tick();
            return (job.Done-initial,patient.Aid);
        }

        static void MedbayService()
        {
            var map=Vale.Load();
            map.props=Array.Empty<Vale.Prop>();
            map.home=new Vector2(35,130);
            Array.Clear(map.levels,0,map.levels.Length);
            var game=new Skirmish(map);
            var f=game.Company;
            var at=f.Yard+Vector2.down*40;
            game.Complete(new Assignment { Type=Works.Clinic, Side=1, Start=at, End=at });
            var site=f.Sites[1];
            var existing=game.StageCheck(1,Role.Medic,at+Vector2.left*10);
            var patient=existing.Leader;
            void Advance(int n) { for (int i=0;i<n;i++) game.Tick(); }
            patient.Wound(false);
            Advance(5);
            var bay=game.Medbay(site);
            Require(bay.Treating==1 && bay.Patient==patient.Name && bay.Progress>0 && bay.Progress<1 &&
                !bay.Requested && f.Queue.Count==0,"Medbay missed an active treatment or ordered unsolicited staff");
            site.Capture=.2f;
            Require(game.SendToCare(game.Groups[existing.Id],site)!=null && game.Groups[existing.Id].Issued==0,
                "An overrun medbay accepted a return order");
            game.Tick();
            Require(bay.Treating==0 && bay.Recovered==0,"Contested medbay still claimed a patient");
            site.Capture=0;
            Advance(105);
            Require(patient.Health==Condition.Fit && bay.Treating==0 && bay.Recovered==1,"Medbay failed to count recovery once");

            f.Supplies=500;
            f.Personnel=0;
            Require(game.SetMedbayRequest(site,true)==null && bay.Requested && bay.Order==null,
                "Unfunded medbay skipped the personnel check");
            f.Personnel=30;
            Advance(21);
            var profile=Profile.Roster[(int)Role.Medic];
            Require(bay.Order?.Role==Role.Medic && f.Queue.Count==1 && f.Supplies==500-profile.Cost &&
                f.Personnel==30-profile.Personnel && f.Reserved==1,"Medbay purchase missed the normal training costs");
            game.CancelProduction(0);
            Advance(25);
            Require(!bay.Requested && f.Queue.Count==0 && f.Supplies==500 && f.Personnel==30 && f.Reserved==0,
                "Cancelled medbay order charged or requeued");

            f.HasRally=true;
            f.Rally=f.Yard+Vector2.up*32;
            Require(game.SetMedbayRequest(site,true)==null && game.SetMedbayRequest(site,true)==null &&
                f.Queue.Count==1,"Duplicate standing order");
            Advance(bay.Order.Left);
            Require(bay.Team!=null && bay.Team.Id!=existing.Id && game.Groups[existing.Id].Issued==0 &&
                bay.Team.Issued==0 && game.Sections(1)[bay.Team.Id].Leader.Walking,"Medbay bypassed the exit or took existing medics");
            var team=game.Sections(1)[bay.Team.Id];
            for (int i=0;i<1200 && bay.Status!="On duty";++i) game.Tick();
            Require(bay.Status=="On duty" && (team.Position-site.Position).magnitude<f.CareReach(site),
                $"Medics went to the wrong rally: {bay.Status} at {team.Position}");
            foreach (var p in team.People) p.ResolveInjury(game.Map,true,0,game.Ticks);
            Advance(30);
            Require(bay.Order!=null && f.Queue.Count==1,"Lost medics did not trigger one replacement");
            Advance(bay.Order.Left);
            Require(bay.Team!=null && bay.Team.Id!=team.Id,"Replacement never left the FOB");
            var replacement=bay.Team;
            game.Stop(replacement);
            Require(!bay.Requested && bay.Team==null && replacement.Staffing==null,
                "manual order did not immediately release staffing");
            Advance(40);
            Require(replacement.Holding && !bay.Requested && bay.Team==null && f.Queue.Count==0,
                "automatic medbay dispatch or rally replaced Hold");
            Require(game.SetMedbayRequest(site,true)==null && bay.Order!=null,"Medbay could not reopen its request");
            Advance(bay.Order.Left);
            var inbound=bay.Team;
            Require(inbound!=null,"missing inbound medics");
            var travelling=game.Sections(1)[inbound.Id];
            for (int i=0;i<1200 && (travelling.LastOrder==0 || !travelling.Leader.Walking);i++) game.Tick();
            Require(travelling.LastOrder>0 && travelling.Leader.Walking,"medics never set out");
            RoadChecks.BlockTrip(game,travelling.Leader);
            var helper=travelling.People[1];
            for (int i=0;i<25 && !helper.HasTeamOrder;i++) game.Tick();
            Require(helper.HasTeamOrder && travelling.Leader.Stalled,"member still awaiting dispatch");
            var casualty=game.StageCheck(1,Role.Line,helper.Position+Vector2.right).Leader;
            casualty.Wound(false);
            helper.Assist(game.Map,casualty,tick:game.Ticks);
            Require(casualty.Helper==helper,"medic failed to start treatment");
            Require(game.SetMedbayRequest(site,false)==null,"could not dismiss blocked medics");
            Advance(20);
            Require(inbound.Holding && casualty.Helper==helper && !travelling.Leader.TravelPending,
                $"dismissed medics: hold {inbound.Holding}, leader {travelling.Leader.Duty}, moving {travelling.Leader.TravelPending}, "+
                $"helper {helper.Duty}, patient {casualty.Health}, gap {(casualty.Position-helper.Position).magnitude:F2}");
            Advance(600);
            Require(!bay.Requested && inbound.Holding && casualty.Health==Condition.Fit &&
                (helper.Position-site.Position).magnitude>f.CareReach(site) && Array.TrueForAll(travelling.People,
                p=>!p.Stalled && !p.Walking && p.LastOrder==travelling.LastOrder),
                "dismissed medics resumed a blocked trip");
            Require(game.SetMedbayRequest(site,true)==null && bay.Order!=null,"dismissal prevented a fresh request");
            var away=game.StageCheck(1,Role.Scout,at+Vector2.right*32);
            Advance(12);
            var squad=game.Groups[away.Id];
            Require(game.SendToCare(squad,site)==null && (squad.Destination-at).magnitude<f.CareReach(site),
                "Return order did not choose a reachable point inside care range");
            site.Lost=true;
            site.Capture=1;
            game.Tick();
            Require(!bay.Requested && f.Queue.Count==0 && f.Reserved==0,"Lost medbay retained its training reservation");
            MedbayCapacity(map);
        }

        static void MedbayCapacity(Vale map)
        {
            // Start with every original slot occupied and one extra bunkhouse.
            var game=new Skirmish(map,new MatchRules(BattleMode.Conquest,supplies:500,versus:true));
            void Advance(int n) { for (int i=0;i<n;i++) game.Tick(); }
            var f=game.Company;
            var site=game.Prebuild(Works.Clinic);
            int free=f.Slots-f.Count;
            for (int i=0;i<free;++i) game.StageCheck(1,Role.Engineer,f.Yard+new Vector2(30,8*i));
            var housing=new Site { Type=Works.Bunkhouse, Side=f.Side, Position=f.Yard+Vector2.up*45 };
            f.Sites.Add(housing);
            f.Personnel=30;
            Require(game.FieldTruckQuote(out var available)==null && game.SetMedbayRequest(site,true)==null,
                "Could not request the last unit slot");
            var bay=game.Medbay(site);
            var order=bay.Order;
            Require(order!=null && f.Count+f.Reserved==f.Slots && game.FieldTruckQuote(out var quote)!=null &&
                quote.source==order.Source && quote.cost==available.cost && quote.staff==available.staff,
                "Last reservation failed or hid the supply truck price");
            housing.Lost=true;
            housing.Capture=1;
            Advance(order.Left);
            Require(order.BlockedSince==game.Ticks && order.NeedsSlot && order.BlockReason!=null && bay.Status==order.BlockReason,
                "Lost housing was mistaken for a blocked exit");
            int delay=Production.RefundSeconds*Production.TicksPerSecond;
            Advance(delay-1);
            Require(bay.Order==order && f.Reserved==1 && order.RefundIn(game.Ticks)==1,"Early capacity refund");
            float supplies=f.Supplies;
            int staff=f.Personnel;
            game.Tick();
            Require(bay.Requested && bay.Order==null && bay.Status==order.BlockReason+" · retrying" &&
                f.Queue.Count==0 && f.Reserved==0 && f.Supplies==supplies+order.Cost && f.Personnel==staff+order.Staff,
                "Capacity refund lost the reason, request or resources");
            housing.Lost=false;
            housing.Capture=0;
            Advance(delay-1);
            Require(bay.Order==null && f.Reserved==0,"Medbay retried before the refund delay elapsed");
            game.Tick();
            Require(bay.Order!=null && bay.Order.BlockReason==null && f.Queue.Count==1 && f.Count+f.Reserved==f.Slots,
                "Medbay did not reserve the restored slot once");
            Advance(bay.Order.Left);
            Require(bay.Team!=null && f.Count==f.Slots && f.Reserved==0 && f.Queue.Count==0,
                "The medbay's own reservation blocked dispatch");
        }

        static void PostOrders(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            f.Supplies=500;
            f.Personnel=30;
            var post=game.Prebuild(Works.Outpost);
            Require(post?.Parent==f.Sites[0] && game.Enqueue(Role.Hauler,post:post)!=null,
                "Outpost parent or vehicle validation");
            Require(game.Enqueue(Role.Guard,post:post)!=null && f.Queue.Count==0,
                "Outpost bypassed research");
            Unlock(game,Role.Guard);
            int initial=f.Count;
            Require(game.Enqueue(Role.Medic,post:post)==null && f.Queue[0].Source==post.Parent &&
                game.Enqueue(Role.Guard,post:post)==null && game.Enqueue(Role.Guard,post:post)!=null &&
                f.Queue.Count==2,"Outpost overbooked");
            post.Lost=true;
            game.Tick();
            Require(f.Supplies==500 && f.Personnel==30 && f.Reserved==0 && f.Queue.Count==0,"Lost outpost refund");
            post.Lost=false;
            Require(game.Enqueue(Role.Medic,post:post)==null,"Retaken outpost order failed");
            for (int i=0;i<400 && f.Count==initial;i++) game.Tick();
            Require(f.Count==initial+1 && game.Sections(1)[initial].ExitPost==post &&
                game.PostVacancies(f,post)==post.Host.Capacity-3,"March lost reservation");
            for (int i=0;i<2400 && post.Host.Inside==0;i++) game.Tick();
            Require(post.Host.Inside>0 && game.Groups[initial].Target==post.Host.Id &&
                game.Posted(post,PostDuty.Observer)==1,"Reinforcements failed to enter and staff the outpost");
        }
    }
}
