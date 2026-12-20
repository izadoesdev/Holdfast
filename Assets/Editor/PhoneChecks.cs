using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class PhoneChecks
    {
        public static void Run(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,teamCount:3));
            foreach (var force in game.Armies)
            {
                int side=force.Side;
                void Require(bool ok,string message)
                {
                    if (!ok) throw new InvalidOperationException($"{force.Faction} field telephone / {message}");
                }

                var desk=game.Desk(side);
                var home=force.Yard;
                var near=Vector2.MoveTowards(home,game.Map.Size.Center,48);
                var spot=game.FindSite(force,Works.Outpost,near,0,0);
                Require(spot.HasValue,"No outpost site");
                var at=spot.Value;
                game.Complete(new Assignment { Type=Works.Outpost,Side=side,Start=at,End=at });
                var post=force.Sites[^1];
                var crew=desk.Units[1];
                var leader=game.Teams(side)[crew.Id].Leader;
                var middle=(home+at)*.5f;
                leader.Position=middle;
                Require(game.PhoneOrder(crew,at,true)!=null,"Squad laid wire without an origin");
                leader.Position=Vector2.MoveTowards(home,at,7);
                Require(game.PhoneOrder(desk.Units[2],at,true)!=null && game.PhoneOrder(crew,home,true)!=null,
                    "Truck laid wire or squad connected its own terminal");
                game.Jam(post,30);
                Require(game.RadioCut(post),"Unwired outpost ignored jamming");
                force.Supplies=Skirmish.PhonePrice-1;
                Require(game.PhoneOrder(crew,at,true)!=null && !game.Wired(side,at) && force.Supplies==Skirmish.PhonePrice-1,
                    "Shortage changed the wire or supplies");
                force.Supplies=3*Skirmish.PhonePrice;
                int log=desk.Log.Count;
                uint before=game.LanFingerprint();
                Require(game.PhoneOrder(crew,at,false)==null && game.LanFingerprint()==before && desk.Log.Count==log,
                    "Preview rejected or changed play");
                Require(game.PhoneOrder(crew,at,true)==null && game.Wired(side,home) && game.Wired(side,at) &&
                    !game.RadioCut(post),"Cable failed to carry reports through jamming");
                Require(!game.Wired(side,middle) && !game.Wired(game.Opposing(side),at) && desk.Contacts.Count==0,
                    "Line gave away sight or served a crossing squad or opponent");
                leader.Position=at;
                Require(game.PhoneOrder(crew,home,true)!=null && force.Supplies==2*Skirmish.PhonePrice,"Reverse double charge");

                var hit=middle.World(game.Map.ImpactFloor(middle));
                var grenade=new Grenade(hit,hit,game.Opposing(side),game.Ticks);
                game.Scatter(grenade,null);
                game.CutPhone(hit+Vector3.up*5,BlastCharge.Grenade);
                Require(game.Wired(side,at),"Warning or high burst cut the cable");
                int linked=desk.Log[0].Serial;
                game.Blast(grenade,null);
                Require(game.RadioCut(post) && !game.Wired(side,home) &&
                    desk.Log.Exists(report=>report.Serial>linked && report.Urgent && report.Position==home),
                    "Ground blast left a live end or revealed the point of impact");
                var relief=side==1 ? desk.Units[game.StageCheck(side,Role.Engineer,at).Id] : crew;
                Require(game.PhoneOrder(relief,home,true)==null && !game.RadioCut(post),"Failed to replace cut wire");
                post.Host.Integrity=.4f;
                Require(!game.Wired(side,home),"Damaged post still connected before cleanup");
                game.StepPhone();
                post.Host.Integrity=1;
                Require(!game.Wired(side,home) && game.PhoneOrder(relief,home,true)==null,
                    "Repair restored a severed cable for free or blocked rewiring");
                post.Lost=true;
                game.StepPhone();
                Require(!game.Wired(side,home) && force.Phones.Count==0 && force.Supplies==0,"Capture left paid links or a refund");
            }
        }
    }
}
