using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class ResponseChecks
    {
        public static void Run()
        {
            var game=new Skirmish(Vale.Load());
            var desk=game.ResidentDesk;
            var home=game.Rival.Sites[0].Position;
            void Report(int key,Vector2 point,int age=0) =>
                desk.Receive(new Sighting(key,game.Ticks-age,"Test",point,Vector2.right,Role.Line),game.Ticks);
            void Next(int expected)
            {
                game.Tick();
                if (game.Winner!=0 || game.LastCommandTick!=expected)
                    throw new InvalidOperationException($"Unexpected command at {game.Ticks}: last {game.LastCommandTick}, expected {expected}");
            }

            // Compare a scheduled pass with and without the opening batch.
            var baseline=new Skirmish(Vale.Load());
            baseline.ResidentDesk.ReviewPending=false;
            baseline.Tick();
            Next(1);
            if (desk.ReviewPending || game.Rival.Supplies!=baseline.Rival.Supplies ||
                game.Rival.Personnel!=baseline.Rival.Personnel || game.Rival.Works.Count!=baseline.Rival.Works.Count ||
                game.Rival.Queue.Count!=baseline.Rival.Queue.Count || game.Resident.Orders.Count!=baseline.Resident.Orders.Count)
                throw new InvalidOperationException("Scheduled review processed the opening batch twice");
            CaptureWithReport(baseline);
            RollCalls();
            ConversionRace(1);
            ConversionRace(-1);
            Next(1);
            var supplies=game.Rival.Supplies;
            int jobs=game.Rival.Works.Count, purchases=game.Rival.Queue.Count;
            var far=home-Vector2.right*150;
            Report(1000,far);
            Report(1001,far+Vector2.up);
            Next(3);
            Report(1000,far+Vector2.right);
            Next(4);
            Report(1000,home,2);
            Report(1000,home,1);
            desk.BaseReport(0,game.Company.Yard,true,4);
            desk.BaseReport(0,game.Company.Yard,false,3);
            Next(4);
            if (desk.Contacts[1000].Position!=far+Vector2.right || !desk.KnownBases.ContainsKey(0))
                throw new InvalidOperationException("Old reports replaced current information");
            desk.BaseReport(0,game.Company.Yard,false,5);
            if (!desk.ReviewPending) throw new InvalidOperationException("Missed base change");
            Next(6);
            if (game.Rival.Supplies!=supplies || game.Rival.Works.Count!=jobs || game.Rival.Queue.Count!=purchases)
                throw new InvalidOperationException("Urgent review changed production");
            if (game.Resident.Orders.Exists(d=>d.Kind!=Directive.Move && d.Kind!=Directive.Garrison))
                throw new InvalidOperationException("Urgent review retained spending orders");

            // The opening builders have no movement orders. Give the desk
            // a responder and observe its acknowledgement through the radio.
            game.Rival.Personnel+=Profile.Roster[(int)Role.Line].Personnel;
            game.Rival.Supplies+=Profile.Roster[(int)Role.Line].Cost;
            string error=game.Deploy(game.Rival,Role.Line,out var team);
            if (error!=null) throw new InvalidOperationException(error);
            Report(1002,home-Vector2.right*45);
            Next(7);
            var responder=desk.Units[team.Id];
            if (!responder.Pending) throw new InvalidOperationException("No immediate response order");
            bool acknowledged=false;
            while (game.Ticks<80)
            {
                game.Tick();
                if (responder.Acknowledged>0 && !acknowledged)
                {
                    if (game.LastCommandTick!=game.Ticks)
                        throw new InvalidOperationException("Delayed roll call review");
                    acknowledged=true;
                }
            }
            if (!acknowledged) throw new InvalidOperationException("No acknowledgement received");
            while (game.Ticks<101)
            {
                Report(1002,home);
                Next(game.Ticks+1);
                if (responder.Issued!=1) throw new InvalidOperationException("Repeated response order");
                if (game.Ticks<101 && game.Resident.Orders.Exists(d=>d.Kind!=Directive.Move && d.Kind!=Directive.Garrison))
                    throw new InvalidOperationException("Unscheduled spending");
            }
        }

        static void CaptureWithReport(Skirmish game)
        {
            while (game.Ticks<19) game.Tick();
            var desk=game.ResidentDesk;
            var at=game.Teams(-1)[0].Position;
            var site=new Site { Side=1,Type=Works.ForwardBase,Position=at,Capture=.96f,Name="Test" };
            int index=game.Company.Sites.Count;
            game.Company.Sites.Add(site);
            desk.BaseReport(index,at,true,19);
            game.Tick();
            if (!site.Lost || desk.KnownBases.ContainsKey(index) || desk.ReviewPending || game.LastCommandTick!=20)
                throw new InvalidOperationException("Capture missed the same-tick review");
            desk.BaseReport(index,at,true,19);
            if (desk.ReviewPending || desk.KnownBases.ContainsKey(index))
                throw new InvalidOperationException("Delayed scouting report restored a captured base");
        }

        static void ConversionRace(int first)
        {
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest,versus:true));
            var house=game.Structures[0];
            var winner=game.Of(first);
            var loser=game.Of(-first);
            var desk=game.Desk(loser.Side);
            var forces=new[]{game.Company,game.Rival};
            foreach (var f in forces)
            {
                f.Personnel=1;
                var type=f==winner ? Works.Relay : Works.Clinic;
                if (game.Adapt(house,type,new[]{game.Desk(f.Side).Units[0]},side:f.Side) is string error)
                    throw new InvalidOperationException(error);
            }

            // Deliver both orders, then put the leaders at opposite walls. Neither
            // enters the house, so occupancy alone cannot settle the two claims.
            while (game.Ticks<Production.TicksPerSecond &&
                (game.Groups[0].Pending || game.ResidentDesk.Units[0].Pending))
                game.Tick();
            foreach (var f in forces)
            {
                var crew=game.Teams(f.Side)[0];
                if (crew.Work!=f.Works[0]) throw new InvalidOperationException("Conversion order never arrived");
                crew.Leader.Position=house.ToWorld(Vector2.up*(f.Side*crew.Work.Reach));
                crew.Leader.EndApproach(game.Map);
            }
            game.Tick();
            var opening=winner.Works[0];
            var cancelled=loser.Works[0];
            if (house.Side!=0 || opening.Done<=0 || cancelled.Done<=0)
                throw new InvalidOperationException("Both crews must be working outside the neutral house");

            // A second crew is still on the radio. A third queued this job
            // behind an unrelated order after a failed approach.
            var pending=desk.Units[game.StageCheck(loser.Side,Role.Line,loser.Yard).Id];
            var reserve=game.StageCheck(loser.Side,Role.Engineer,loser.Yard);
            var queued=desk.Units[reserve.Id];
            reserve.RetryAt=new() { [cancelled]=game.Ticks+60*Production.TicksPerSecond };
            if (!game.Help(cancelled,new[]{pending},false) || pending.PendingWork!=cancelled ||
                game.Fortify(game.Structures[1],queued,side:loser.Side)!=null ||
                !game.Help(cancelled,new[]{queued},true) || !reserve.Queue.Contains(cancelled))
                throw new InvalidOperationException("Could not stage pending and queued conversion orders");
            var fortification=queued.PendingWork;
            opening.Done=opening.Total-Skirmish.Step*.5f;
            cancelled.Done=cancelled.Total*.5f;
            float supplies=loser.Supplies+cancelled.CancellationRefund;
            int personnel=loser.Personnel+cancelled.Staff;
            int notices=0;
            string notice=null;
            desk.Notice+=text=>{ ++notices; notice=text; };
            game.Tick();
            var site=house.Service;
            if (site==null || site.Side!=first || site.Type!=opening.Type || site.Host!=house || site.Seen ||
                !winner.Sites.Contains(site) || winner.Works.Contains(opening) || loser.Works.Contains(cancelled))
                throw new InvalidOperationException($"Side {first} did not win sole use of the house");
            if (loser.Supplies!=supplies || loser.Personnel!=personnel || notices!=1 ||
                fortification==null || queued.PendingWork!=fortification)
                throw new InvalidOperationException("Conversion refund or the unrelated assignment was lost");
            foreach (var crew in game.Teams(loser.Side))
                if (crew.Work==cancelled || desk.Units[crew.Id].PendingWork==cancelled || crew.Queue.Contains(cancelled) ||
                    crew.RetryAt?.ContainsKey(cancelled)==true || Array.Exists(crew.People,p=>p.Duty==Duty.Working))
                    throw new InvalidOperationException("A losing crew kept the cancelled conversion");

            game.Viewer=first;
            string Blockage() => game.PlanLine(loser,Works.Wire,new(){house.Center,house.Door},out _,out _,out _);
            var hidden=Blockage();
            if (game.GroundAt(Works.Trench,house.Center)?.Contains(site.Name)!=true ||
                hidden?.Contains(house.Name)!=true || hidden.Contains(site.Plan.Service))
                throw new InvalidOperationException("A placement message used the viewer's knowledge for the other side");

            game.Cancel(cancelled);
            var late=new BattleOrder(Request.CancelWork) { Side=loser.Side, Ticket=cancelled.Ticket };
            if (late.Apply(game).Ok || !loser.Works.Contains(fortification))
                throw new InvalidOperationException("A late cancellation took the next job in the list");
            int finished=game.Ticks;
            while (game.Ticks<DeliverySchedule.First*Production.TicksPerSecond &&
                (pending.Pending || desk.Units[0].ReportedAt<finished)) game.Tick();
            if (pending.Pending || pending.Reply!=OrderReply.Refused || desk.Units[0].Busy ||
                desk.Units[0].ReportedAt<finished || house.Service!=site || site.Host!=house ||
                winner.Sites.FindAll(s=>s.Host==house).Count!=1 || loser.Sites.Exists(s=>s.Host==house) ||
                loser.Supplies!=supplies || loser.Personnel!=personnel || notices!=1)
                throw new InvalidOperationException("Late work or a repeat cancellation changed the conversion result");
            bool NamesService(string text) => text?.Contains(site.Plan.Service,StringComparison.OrdinalIgnoreCase)==true;
            if (site.Seen || NamesService(notice) || desk.Log.Exists(d=>NamesService(d.Text)) ||
                desk.Units.Exists(g=>NamesService(g.Feedback)))
                throw new InvalidOperationException("Cancellation disclosed the rival service");
            site.Seen=true;
            if (Blockage()?.Contains(site.Name)!=true)
                throw new InvalidOperationException("A reported service stayed hidden from the other side");
        }

        static void RollCalls()
        {
            var game=new Skirmish(Vale.Load());
            var desk=game.ResidentDesk;
            var team=game.Teams(-1)[0];
            var group=desk.Units[0];
            desk.ReviewPending=false;
            team.Respond("Standing by");
            desk.Receive(new RollCall(team,8),9);
            if (desk.ReviewPending || group.Feedback!="Standing by")
                throw new InvalidOperationException("A change in radio wording triggered a review");
            team.Respond("Standing by",OrderReply.Unreachable);
            desk.Receive(new RollCall(team,9),10);
            if (!desk.ReviewPending || group.Reply!=OrderReply.Unreachable)
                throw new InvalidOperationException("A changed order result with the same wording was ignored");
            desk.ReviewPending=false;
            var routine=new RollCall(team,10);
            desk.Receive(routine,12);
            desk.Receive(routine,13);
            if (desk.ReviewPending || group.ReceivedAt!=12 || group.ReportedAt!=10)
                throw new InvalidOperationException("Heartbeat or duplicate triggered a review");
            team.Wiped=true;
            foreach (var member in team.People) member.Health=Condition.Dead;
            var final=new RollCall(team,10);
            desk.Receive(final,14);
            if (!desk.ReviewPending || group.LostAt!=14 || desk.Fatalities!=team.People.Length)
                throw new InvalidOperationException("Routine report masked final losses");
            desk.ReviewPending=false;
            desk.Receive(routine,15);
            desk.Receive(final,16);
            if (desk.ReviewPending || group.ReceivedAt!=14 || group.Ready)
                throw new InvalidOperationException("Duplicate roll call reopened a loss");
            WorkEstimate(game);
        }

        static void WorkEstimate(Skirmish game)
        {
            var crew=game.Teams(1)[0];
            var group=game.Groups[0];
            void Report(int tick)
            {
                foreach (var p in crew.People) crew.LocalReports[p.Slot]=new PersonReport(p,tick);
                game.Headquarters.Receive(new RollCall(crew,tick),tick,fromRadio:true);
            }
            int Estimate() => game.BuildSeconds(Works.Bunker,0,group,group.Position);
            crew.People[0].Duty=Duty.Resting;
            crew.People[1].Health=Condition.Unable;
            crew.People[2].Duty=Duty.Assisting;
            crew.People[3].Duty=Duty.Carrying;
            Report(1);
            crew.Leader.Duty=Duty.Waiting;
            if (Estimate()!=-1) throw new InvalidOperationException("Estimated work without a reported builder");
            Report(2);
            if (Estimate()!=Blueprint.Of(Works.Bunker).Work || group.SpareReports.Count!=1)
                throw new InvalidOperationException("The preview missed a returning engineer or retained a radio packet");
        }
    }
}
