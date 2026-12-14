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
            Require(game.Research(Tech.Snipers)!=null && f.ResearchPoints==2,"Spent points before building a lab");
            var lab=game.Prebuild(Works.Research);
            Require(lab!=null && game.Research(Tech.Snipers)==null && f.ResearchPoints==0 &&
                f.ResearchError(Role.Sniper)==null && f.ResearchError(Role.Drone)!=null,"Sniper unlock failed");
            Require(game.Research(Tech.Snipers)!=null && game.Research(Tech.Drones)!=null &&
                f.ResearchPoints==0,"Repeated purchase or overdraft");
            Hit(game.Sections(-1)[1].Leader,f);
            Require(f.ResearchPoints==3 && game.Research(Tech.Recovery)!=null && game.Research(Tech.Drones)==null &&
                f.ResearchError(Role.Drone)==null && f.ResearchPoints==0,"Vehicle reward or branch requirements failed");
            Hit(game.Sections(1)[1].Leader,enemy);
            Require(enemy.ResearchPoints==3 && !enemy.Learned(Tech.Snipers),"Research leaked across forces");
            var next=new Skirmish(vale);
            Require(!next.Company.HasLab && next.Company.ResearchPoints==0 && !next.Company.Learned(Tech.Snipers),
                "Research survived a rematch");

            LabClock(vale);
            ArmorPath(vale);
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

        static void ArmorPath(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            Require(game.Prebuild(Works.Research)!=null,"Armor lab fixture");
            f.Supplies=500;
            f.Personnel=40;
            for (int i=0;i<3;i++) f.CreditLoss(Role.Warden);
            f.CreditLoss(Role.Line);
            foreach (var next in new[]{Tech.Carriers,Tech.AFV,Tech.IFV})
            {
                int before=f.ResearchPoints;
                Require(f.NextStudy(Tech.Tanks)==next && game.Research(Tech.Tanks)!=null &&
                    f.ResearchPoints==before && game.Enqueue(Role.Tank)!=null && game.Research(next)==null,
                    "Heavy armor skipped "+next);
            }
            Require(f.ResearchPoints==4 && game.Research(Tech.Tanks)!=null && game.Enqueue(Role.Tank)!=null &&
                f.ResearchPoints==4 && f.Queue.Count==0 && f.Supplies==500 && f.Personnel==40 && f.Reserved==0,
                "Tank available one point early or locked attempts charged the company");
            f.CreditLoss(Role.Line);
            Require(game.Research(Tech.Tanks)==null && f.ResearchPoints==0 && game.Enqueue(Role.Tank)==null &&
                f.Queue[0].Role==Role.Tank && !f.Learned(Tech.Motorization) && !game.Rival.CanRecruit(Role.Tank),
                "Paid armor path failed, granted the side branch, or unlocked the rival's tank");
        }

        static void FullTree(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            Require(game.Prebuild(Works.Research)!=null,"Missing skill lab");
            int slots=f.Slots, price=game.FleetPrice;
            f.Personnel=50;
            f.Supplies=500;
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
                Require(game.Research(node.Id)==null && f.ResearchPoints==0 && f.Learned(node.Id) &&
                    (node.Unlock is not Role unlocked || game.RecruitError(unlocked)==null),
                    "Study did not unlock "+node.Name);
            }
            Require(f.Slots>slots && game.FleetPrice<price &&
                f.DispatchSeconds(Role.Tank)<Skirmish.Duration(Role.Tank)*.8f &&
                f.DispatchSeconds(Role.Line)<Skirmish.Duration(Role.Line)*.8f &&
                f.DispatchSeconds(Role.Medic)<Skirmish.Duration(Role.Medic)*.6f,"Roster skills missing");
            Require(f.WorkRate(Works.Trench)>f.WorkRate(Works.Bunker) &&
                f.WorkRate(Works.Outpost)>f.WorkRate(Works.Bunker) && f.WorkRate(Works.ForwardBase)==f.WorkRate(Works.Outpost),
                "Specialized construction rates missing");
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
            Require(post.Parent==f.Sites[1] && f.Depot==f.Sites[0] && game.Enqueue(Role.Scout,post:post)==null &&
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
                f.ResearchPoints=20;
                foreach (var tech in new[]{Tech.Engineers,Tech.Earthworks,Tech.Triage,Tech.Recovery})
                    Require(game.Research(tech)==null,"Could not learn "+tech);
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
            game.Stop(bay.Team);
            Advance(40);
            Require(!bay.Requested && bay.Team==null && f.Queue.Count==0,"Manual order did not release medics");
            Require(game.SetMedbayRequest(site,true)==null && bay.Order!=null,"Medbay could not reopen its request");
            var away=game.StageCheck(1,Role.Scout,at+Vector2.right*32);
            Advance(12);
            var squad=game.Groups[away.Id];
            Require(game.SendToCare(squad,site)==null && (squad.Destination-at).magnitude<f.CareReach(site),
                "Return order did not choose a reachable point inside care range");
            site.Lost=true;
            site.Capture=1;
            game.Tick();
            Require(!bay.Requested && f.Queue.Count==0 && f.Reserved==0,"Lost medbay retained its training reservation");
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
            Require(game.Enqueue(Role.Scout,post:post)==null && f.Queue[0].Source==post.Parent &&
                game.Enqueue(Role.Guard,post:post)==null && game.Enqueue(Role.Guard,post:post)!=null &&
                f.Queue.Count==2,"Outpost overbooked");
            post.Lost=true;
            game.Tick();
            Require(f.Supplies==500 && f.Personnel==30 && f.Reserved==0 && f.Queue.Count==0,"Lost outpost refund");
            post.Lost=false;
            Require(game.Enqueue(Role.Scout,post:post)==null,"Retaken outpost order failed");
            for (int i=0;i<400 && f.Count==initial;i++) game.Tick();
            Require(f.Count==initial+1 && game.Sections(1)[initial].ExitPost==post &&
                game.PostVacancies(f,post)==post.Host.Capacity-3,"March lost reservation");
            for (int i=0;i<2400 && post.Host.Inside==0;i++) game.Tick();
            Require(post.Host.Inside>0 && game.Groups[initial].Target==post.Host.Id &&
                game.Posted(post,PostDuty.Observer)==1,"Reinforcements failed to enter and staff the outpost");
        }
    }
}
