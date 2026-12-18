using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class ResponseChecks
    {
        public static void Run()
        {
            var battle=new Skirmish(Vale.Load());
            battle.StageWorst(12);
            while (battle.Ticks<900)
            {
                Timings.glance=Timings.remote=Timings.blocks=Timings.world=Timings.lines=Timings.floor=Timings.first=Timings.tiles=Timings.metres=Timings.structure=Timings.shape=Timings.panels=Timings.leaves=Timings.courses=Timings.retests=Timings.stops=0;
                battle.Tick();
                if (battle.Ticks is 91 or 92 or 93 or 94 or 95 or 99 or 105 or 225 or 384 or 600 or 900)
                    Debug.Log($"GLANCE {battle.Ticks} hash {battle.StateHash():X8} see {Timings.glance} full {Timings.remote} tests {Timings.world} traces {Timings.lines} hints {Timings.first}, tiles {Timings.tiles} cells {Timings.metres} ground {Timings.floor} buildings {Timings.structure} groups {Timings.courses} boxes {Timings.blocks} props {Timings.shape} visits {Timings.leaves} faces {Timings.panels} retries {Timings.retests} stops {Timings.stops}");
            }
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
            RidgeContacts();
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

            // Give the desk a fresh responder and observe the radio acknowledgement.
            game.Rival.Personnel+=Profile.Roster[(int)Role.Line].Personnel;
            game.Rival.Supplies+=game.Rival.UnitCost(Role.Line);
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

        static void RidgeContacts()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            Array.Clear(layout.levels,0,layout.levels.Length);
            // Keep the opening patrol out of sight of the test ridge.
            layout.home=new Vector2(500,80);
            // A four-metre crest slopes down to the flag.
            for (int z=76;z<=156;z++)
            for (int x=98;x<=118;x++)
                layout.levels[z*(FieldSize.Standard.Width+1)+x]=10*(40-Math.Abs(z-116));
            // Only the eastern end of the trench has a rise between it and the flag.
            layout.levels[136*(FieldSize.Standard.Width+1)+111]+=120;
            // The diagonal between the two low corners crests at two metres.
            layout.levels[220*(FieldSize.Standard.Width+1)+61]=400;
            layout.levels[221*(FieldSize.Standard.Width+1)+60]=400;
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl,versus:true));
            var map=game.Map;
            var town=new Vector2(110,156);
            var crest=town-Vector2.up*40;
            // Keep an upper-course bag over the centre line before the cut opens it.
            map.Excavate(crest-Vector2.right*8.75f,crest+Vector2.right*8.75f);
            float eye=Profile.Roster[(int)Role.Line].Eye;
            // The stacked bank blocks the watch until the firing bays open.
            CheckSight(map,crest,town,eye,false);
            for (int x=-6;x<=6;x+=2)
            {
                var bay=crest+Vector2.right*x;
                map.Excavate(bay,bay+Vector2.up);
            }
            CheckSight(map,crest,town,eye,true);
            CheckSight(map,crest-Vector2.right*6,town,eye,true);
            CheckSight(map,crest+Vector2.right*6,town,eye,false);
            CheckSight(map,crest-Vector2.up*40,town,eye,false);

            // Start with nobody on the ridge. A new observation must recheck
            // the missed camera sample without giving the others rear vision.
            var guests=game.StageCheck(-1,Role.Line,town);
            foreach (var p in guests.People) p.NextRound=int.MaxValue;
            game.Tick();
            var watch=game.StageCheck(1,Role.Line,crest);
            foreach (var p in watch.People)
            {
                p.Position=p.Previous=p.Goal=crest+Vector2.right*((p.Slot-2)*2);
                p.NextRound=int.MaxValue;
                p.Facing=p==watch.Leader ? Vector2.up : Vector2.down;
            }
            watch.Leader.NextCheck=0;
            var listener=watch.People[1];
            game.Tick();
            var contact=watch.Leader.Target;
            if (contact?.Team!=guests || contact.LiveWitness==null || listener.Heard.HasValue || listener.Seen.HasValue)
                throw new InvalidOperationException("Missed a direct observation or shared it before delivery");
            for (int i=0;i<Production.TicksPerSecond && !listener.Heard.HasValue;i++) game.Tick();
            if (listener.Heard?.Key!=contact.Key || listener.Seen.HasValue || listener.Target!=null)
                throw new InvalidOperationException("A local report was lost or granted a personal contact");
            for (int i=0;i<Production.TicksPerSecond && listener.Target==null;i++) game.Tick();
            if (listener.Target?.Team!=guests || listener.Seen?.Key!=listener.Target.Key)
                throw new InvalidOperationException("A stationary listener never looked toward the report");
            map.BlockSite((crest+town)*.5f,6,6);
            game.Tick();
            if (listener.Target!=null || contact.LiveWitness!=null || !listener.Seen.HasValue)
                throw new InvalidOperationException("A new obstruction preserved sight or erased the report");

            // A driver can report an approaching contact without acquiring a target.
            var observer=game.StageCheck(1,Role.Hauler,new Vector2(550.5f,400.5f)).Leader;
            observer.Facing=Vector2.down;
            var hidden=observer.Position+Vector2.down*(observer.Sight+1);
            var edge=game.StageCheck(-1,Role.Hauler,hidden).Leader;
            game.Tick();
            if (edge.LiveWitness!=null) throw new InvalidOperationException("Saw beyond the sight boundary");
            edge.Position+=Vector2.up*2;
            observer.NextCheck=0;
            game.Tick();
            if (observer.Target!=null || observer.Seen?.Key!=edge.Key || edge.LiveWitness!=observer)
                throw new InvalidOperationException("The first report after a miss had no live view");
            edge.Previous=hidden;
            var samples=new System.Collections.Generic.List<VisibleEnemy>();
            game.Viewer=-1;
            game.VisibleEnemies(0,samples);
            if (samples.Exists(e=>e.Key==edge.Key) || !samples.Exists(e=>e.Key==observer.Key))
                throw new InvalidOperationException("Switching sides reused the other view");
            game.Viewer=1;
            game.VisibleEnemies(0,samples);
            if (!samples.Exists(e=>e.Key==edge.Key && e.Motion.Position==edge.Position))
                throw new InvalidOperationException("Reacquisition showed the previous hidden position");

            edge.Position=hidden;
            game.Tick();
            if (edge.LiveWitness!=observer)
                throw new InvalidOperationException("An uninterrupted view lost its release margin");

            // A loss between frames still belongs to the last uninterrupted view.
            edge.Position+=Vector2.down;
            edge.Wound(false,game.Ticks+1);
            game.Tick();
            if (!game.WitnessedLoss(edge.Key,game.Ticks))
                throw new InvalidOperationException("An event discarded the current witness at the sight boundary");

            SightCells(map);
            ContactAge(map);
            SimultaneousReports(map,town);
        }

        static void CheckSight(Battlefield map,Vector2 a,Vector2 b,float height,bool clear)
        {
            // Also walk the reverse line without the shared terrain cache.
            bool forward=map.ClearSight(a,height,b,height), reverse=map.ClearSight(b,height,a,height);
            bool uncached=map.ClearViewAt(b,map.Elevation(b)+height,a,map.Elevation(a)+height);
            if (forward!=clear || reverse!=clear || uncached!=clear)
                throw new InvalidOperationException($"Sight {a} to {b} at {height} m expected {clear}, forward {forward}, reverse {reverse}, uncached {uncached}");
        }

        static void SightCells(Battlefield map)
        {
            var start=new Vector2(80,120);
            var end=new Vector2(92,120);
            map.Excavate(start,end);
            CheckSight(map,start,end,.8f,true);
            map.BlockSite(new Vector2(86.5f,120.5f),.2f);
            CheckSight(map,start,end,.8f,false);

            // Look over the unbagged end to isolate the narrow crest of the spoil.
            var floor=new Vector2(180,200);
            map.Excavate(floor-Vector2.up*8,floor);
            CheckSight(map,floor,floor+Vector2.up*40,1.4f,false);
            CheckSight(map,floor,floor+Vector2.up*40,1.45f,true);

            // The segment crosses the corner (108,156), never the cell to its northwest.
            var a=new Vector2(28,142);
            var b=new Vector2(228,177);
            map.BlockSite(new Vector2(107.5f,156.5f),.2f);
            CheckSight(map,a,b,1.5f,true);
            map.BlockSite(new Vector2(108.5f,156.5f),.2f);
            CheckSight(map,a,b,1.5f,false);

            // After two detailed tiles and one clear tile, lowering the start
            // by one float step clips the cell just below the corner (32,247).
            a=new Vector2(20,245.5f);
            b=new Vector2(36,247.5f);
            map.BlockSite(new Vector2(22.5f,244.5f),.2f);
            map.BlockSite(new Vector2(26.5f,245.5f),.2f);
            map.BlockSite(new Vector2(32.5f,246.5f),.2f);
            CheckSight(map,a,b,1.5f,true);
            CheckSight(map,new Vector2(20,245.49998f),b,1.5f,false);

            // A falling diagonal only touches the corner. Moving it uphill
            // crosses a short piece of the cell between the old samples.
            a=new Vector2(40,210);
            b=new Vector2(50,200);
            map.BlockSite(new Vector2(45.5f,205.5f),.2f);
            CheckSight(map,a,b,1.5f,true);
            map.BlockSite(new Vector2(47.5f,203.5f),.2f);
            CheckSight(map,new Vector2(46,204.25f),new Vector2(56,194.25f),1.5f,false);
            a=new Vector2(60,220);
            CheckSight(map,a,a+Vector2.one,1.9f,false);
            CheckSight(map,a,a+Vector2.one,2.1f,true);

            // Travel west from a tile boundary. The line just clears the next
            // tile at its edge and never enters either cell beyond the endpoints.
            var west=new Vector2(80,224.5f);
            var east=new Vector2(96,224.5f);
            var lip=new Vector2(87.5f,224.5f);
            map.BlockSite(west-Vector2.right*.5f,.2f,4);
            map.BlockSite(east+Vector2.right*.5f,.2f,4);
            map.BlockSite(lip,.2f,2);
            if (map.ClearView(west,2.99f,east,1) || !map.ClearView(west,3,east,1))
                throw new InvalidOperationException("Wrong clearance at a tile edge or endpoint");
            int traces=map.SightTraces;
            if (!map.ClearView(east,1,west,3) || map.SightTraces!=traces)
                throw new InvalidOperationException("Failed to share the reverse line");
            if (map.ClearView(east,1,west,2.99f) || !map.ClearView(west,3,east,1) || map.SightTraces!=traces)
                throw new InvalidOperationException("Alternating views through the same cells lost a terrain trace");
            // Distant construction leaves both solid traces reusable. Smoke still moves through them.
            map.Excavate(new Vector2(38,184),new Vector2(46,184));
            map.BlockSite(new Vector2(42,190),.2f);
            map.AddSmoke(lip.World(0),0);
            map.AdvanceSmoke(48);
            if (map.ClearSight(west,3,east,1) || !map.ClearView(east,1,west,3) || map.ClearView(west,2.99f,east,1))
                throw new InvalidOperationException("A reused terrain trace hid the smoke or changed the solid edge");
            map.AdvanceSmoke(SmokeCloud.Lifetime);
            if (!map.ClearSight(east,1,west,3) || map.SightTraces!=traces)
                throw new InvalidOperationException("Distant work retraced the ridge or the smoke never cleared");
            map.BlockSite(lip,.2f,2.01f);
            map.BlockSite(new Vector2(44,190),.2f);
            if (map.ClearView(east,1,west,3)) throw new InvalidOperationException("Stale height at the tile edge");
            if (map.ClearView(west,2.99f,east,1) || map.SightTraces!=traces+2)
                throw new InvalidOperationException("Changing the tile left a cached view intact");

            // Only the sample at x=128 raises this line on the previous block's side of the seam.
            a=new Vector2(127.875f,188.5f);
            b=new Vector2(127.875f,196.5f);
            CheckSight(map,a,b,.03f,true);
            map.Excavate(new Vector2(129.75f,192.5f),new Vector2(137.75f,192.5f));
            CheckSight(map,a,b,.03f,false);

            // On the lower slope the floor stays level above the downhill window.
            var farm=new Structure(0,"Farm",null,new Vector2(108,80),0,3.6f,map.Routes);
            var window=farm.Window(0);
            var outside=window+farm.Facing(0)*20;
            float eye=Profile.Roster[(int)Role.Line].Eye;
            float windowEye=eye+farm.Floor;
            map.BlockSite(window+farm.Facing(0)*6,.2f,windowEye);
            if (!map.ClearSight(window,windowEye,outside,eye,farm) || !map.ClearSight(outside,eye,window,windowEye,null,farm) ||
                map.ClearSight(window,windowEye,outside,eye))
                throw new InvalidOperationException("The downhill window and the ground below used the same height");
        }

        static void ContactAge(Battlefield map)
        {
            var team=new Section(0,1,Role.Line,"Watch",map.Yard,-1,map,0);
            var desk=new CommandPost();
            desk.Register(team);
            var radio=new Radio(desk,map.Yard);
            var group=desk.Units[0];
            Sighting Seen(int tick) => new(42,tick,team.Call,map.Yard,Vector2.up,Role.Line);
            team.Leader.Heard=Seen(17);
            desk.Receive(Seen(17),18);
            desk.Receive(new RollCall(team,18),19);
            desk.ReviewPending=false;
            radio.Advance(101);
            if (!group.Contact || desk.ReviewPending) throw new InvalidOperationException("Contact expired early");
            radio.Advance(102);
            if (group.Contact || !desk.ReviewPending || group.People[0].Shared?.At!=17 || !desk.Contacts.ContainsKey(42))
                throw new InvalidOperationException("A silent unit kept live contact or lost its last report");
            desk.ReviewPending=false;
            team.Leader.See(Seen(103));
            desk.Receive(new RollCall(team,103),104);
            if (!group.Contact || !desk.ReviewPending) throw new InvalidOperationException("Fresh contact went unnoticed");
            var observer=team.Leader;
            observer.Health=Condition.Unable;
            team.LocalReports[observer.Slot]=new PersonReport(observer,105);
            desk.Receive(new RollCall(team,106),107);
            if (group.Contact || group.People[observer.Slot].Direct?.At!=103)
                throw new InvalidOperationException("An incapacitated observer kept a live contact or lost its history");

            // The map keeps the original fix even after the unit falls silent.
            int expiry=17+CommandPost.Expiry;
            radio.Advance(expiry-1);
            if (desk.Contacts[42].At!=17) throw new InvalidOperationException("A roll call moved the map marker");
            radio.Advance(expiry);
            if (desk.Contacts.ContainsKey(42)) throw new InvalidOperationException("A map marker outlived its report");

            var cluster=new FieldHud.EnemyCluster();
            cluster.Add(1,20,false);
            cluster.Add(2,2,false);
            if (cluster.First!=2 || cluster.Visible!=0) throw new InvalidOperationException("Map lost the latest report");
            cluster.Add(3,10,true);
            cluster.Add(4,1,false);
            if (cluster.First!=3 || cluster.Visible!=1 || cluster.Count!=4)
                throw new InvalidOperationException("A newer historical report replaced the visible map icon");
            cluster.Add(5,5,true);
            cluster.Add(6,5,true);
            if (cluster.First!=5 || cluster.Age!=5 || cluster.Visible!=3 || cluster.Count!=6)
                throw new InvalidOperationException("Map lost the newest visible report or changed on a tie");
        }

        static void SimultaneousReports(Battlefield map,Vector2 town)
        {
            var team=new Section(0,1,Role.Line,"Watch",map.Yard,-1,map,0);
            var desk=new CommandPost();
            desk.Register(team);
            var radio=new Radio(desk,map.Yard);
            radio.Advance(1);
            void Call(int slot,Vector2 point)
            {
                var p=team.People[slot];
                p.See(new Sighting(40+slot,1,team.Call,point,Vector2.up,Role.Line));
                radio.Share(p,false);
            }
            var far=town+Vector2.right*35;
            Call(1,town);
            Call(2,far);
            team.People[3].Position=team.Position+Vector2.right*30;
            Call(3,town+Vector2.left);
            radio.Advance(20);
            if (desk.Contacts.Count!=0 || team.Leader.Heard?.Position!=far || team.Leader.Seen.HasValue)
                throw new InvalidOperationException("A local call bypassed the radio or granted direct sight");
            // Only the two calls already forwarded can survive loss of the relay.
            team.Leader.See(new Sighting(44,20,team.Call,town,Vector2.up,Role.Line));
            radio.Share(team.Leader,false);
            foreach (var member in team.People) member.Health=Condition.Unable;
            radio.Advance(40);
            radio.Advance(100);
            if (desk.Contacts.Count!=2 || desk.Contacts[41].Position!=town ||
                desk.Contacts[42].Position!=far)
                throw new InvalidOperationException("Simultaneous reports lost a caller or included an unheard one");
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
                game.StageCheck(f.Side,Role.Hauler,house.Center+Vector2.right*(20*f.Side));
                if (game.Adapt(house,type,side:f.Side) is string error)
                    throw new InvalidOperationException(error);
            }

            game.Tick();
            var opening=winner.Works[0];
            var cancelled=loser.Works[0];
            if (house.Side!=0 || opening.Done<=0 || cancelled.Done<=0)
                throw new InvalidOperationException("Both sides must have a claim on the neutral house");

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
            if (loser.Supplies!=supplies || loser.Personnel!=personnel || notices!=1)
                throw new InvalidOperationException("Conversion refund or cancellation notice was lost");

            game.Viewer=first;
            string Blockage() => game.PlanLine(loser,Works.Wire,new(){house.Center,house.Door},out _,out _,out _);
            var hidden=Blockage();
            if (game.GroundAt(Works.Trench,house.Center)?.Contains(site.Name)!=true ||
                hidden?.Contains(house.Name)!=true || hidden.Contains(site.Plan.Service))
                throw new InvalidOperationException("A placement message used the viewer's knowledge for the other side");

            game.Cancel(cancelled);
            var late=new BattleOrder(Request.CancelWork) { Side=loser.Side, Ticket=cancelled.Ticket };
            if (late.Apply(game).Ok || loser.Supplies!=supplies || loser.Personnel!=personnel || notices!=1)
                throw new InvalidOperationException("A repeat cancellation changed the conversion result");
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
            int nominal=game.DirectBuildSeconds(Works.Bunker);
            if (Estimate()!=nominal) throw new InvalidOperationException("A casualty changed the work estimate");
            Report(2);
            if (game.BuildSeconds(Works.Bunker,0,null,group.Position)!=Estimate() || group.SpareReports.Count!=1)
                throw new InvalidOperationException("Preview required a selection or retained a radio packet");
        }
    }
}
