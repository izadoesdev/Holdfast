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
                var crew=desk.Units.Find(g=>g.Role==Role.Line && g.Ready && !g.ActiveOrder);
                Require(crew!=null,"No free squad after staffing the outpost");
                var leader=game.Teams(side)[crew.Id].Leader;
                var middle=(home+at)*.5f;
                leader.Position=middle;
                Require(game.Phones.Order(crew,at,true)!=null,"Squad laid wire without an origin");
                leader.Position=Vector2.MoveTowards(home,at,7);
                Require(game.Phones.Order(desk.Units[2],at,true)!=null && game.Phones.Order(crew,home,true)!=null,
                    "Truck laid wire or squad connected its own terminal");
                game.Jam(post,30);
                Require(game.RadioCut(post),"Unwired outpost ignored jamming");
                force.Supplies=Skirmish.PhonePrice-1;
                Require(game.Phones.Order(crew,at,true)!=null && !game.Phones.Wired(side,at) && force.Supplies==Skirmish.PhonePrice-1,
                    "Shortage changed the wire or supplies");
                force.Supplies=3*Skirmish.PhonePrice;
                int log=desk.Log.Count;
                uint before=game.LanFingerprint();
                Require(game.Phones.Order(crew,at,false)==null && game.LanFingerprint()==before && desk.Log.Count==log,
                    "Preview rejected or changed play");
                bool Connect(Group builder,Vector2 goal)
                {
                    var quote=game.Phones.Quote(builder,goal);
                    if (quote==null || game.Phones.Order(builder,goal,true)!=null || game.Phones.Wired(side,goal)) return false;
                    int ticks=force.Phones[0].Duration;
                    Require(quote.Value.seconds==Mathf.CeilToInt(ticks*Skirmish.Step) && ticks>3*Production.TicksPerSecond,"cable length was not counted");
                    int done=ticks/2;
                    for (int i=0;i<done;i++) game.Phones.Step();
                    var team=game.Sections(side)[builder.Id];
                    var point=team.Leader.Position;
                    team.Leader.Position=middle;
                    game.Phones.Step();
                    team.Leader.Position=point;
                    float paid=force.Supplies;
                    Require(!game.Phones.Working(builder) && game.Phones.Quote(builder,goal)?.price==0 &&
                        game.Phones.Order(builder,goal,true)==null && force.Supplies==paid && force.Phones[0].Elapsed==done,
                        "an interrupted line lost its cable or charged twice");
                    for (int i=done+1;i<ticks;i++) game.Phones.Step();
                    Require(!game.Phones.Wired(side,goal),"phone connected ahead of the last section");
                    game.Phones.Step();
                    return game.Phones.Wired(side,goal);
                }
                Require(Connect(crew,at) && game.Phones.Wired(side,home) && game.Phones.Wired(side,at) &&
                    !game.RadioCut(post),"Cable failed to carry reports through jamming");
                Require(!game.Phones.Wired(side,middle) && !game.Phones.Wired(game.Opposing(side),at) && desk.Contacts.Count==0,
                    "Line gave away sight or served a crossing squad or opponent");
                leader.Position=at;
                Require(game.Phones.Order(crew,home,true)!=null && force.Supplies==2*Skirmish.PhonePrice,"Reverse double charge");

                var hit=middle.World(game.Map.ImpactFloor(middle));
                var grenade=new Grenade(hit,hit,game.Opposing(side),game.Ticks);
                game.Scatter(grenade,null);
                game.Phones.Step(hit+Vector3.up*5,BlastCharge.Grenade);
                Require(game.Phones.Wired(side,at),"Warning or high burst cut the cable");
                int linked=desk.Log[0].Serial;
                game.Blast(grenade,null);
                Require(game.RadioCut(post) && !game.Phones.Wired(side,home) &&
                    desk.Log.Exists(report=>report.Serial>linked && report.Urgent && report.Position==home),
                    "Ground blast left a live end or revealed the point of impact");
                var relief=side==1 ? desk.Units[game.StageCheck(side,Role.Engineer,at).Id] : crew;
                Require(Connect(relief,home) && !game.RadioCut(post),"Failed to replace cut wire");
                post.Host.Integrity=.4f;
                Require(!game.Phones.Wired(side,home),"Damaged post still connected before cleanup");
                game.Phones.Step();
                post.Host.Integrity=1;
                Require(!game.Phones.Wired(side,home) && Connect(relief,home),
                    "Repair restored a severed cable for free or blocked rewiring");
                post.Lost=true;
                linked=desk.Log[0].Serial;
                game.Tick();
                Require(desk.Log.Exists(report=>report.Serial>linked && report.Kind==DeskUpdate.PhoneCut && report.Urgent),
                    "Capture did not report the cut on the next tick");
                Require(!game.Phones.Wired(side,home) && force.Phones.Count==0 && force.Supplies==0,"Capture left paid links or a refund");
            }
        }
    }
}
