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
            game.Rival.Sites.Add(new Site { Side=-1,Type=Works.Barracks,Position=home });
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
    }
}
