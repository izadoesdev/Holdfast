#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // -check-lan. Only join this computer, even if other LAN games are advertised.
        sealed class LanScenario
        {
            const string local="127.0.0.1";
            readonly LanSession lan;
            readonly bool host=Flag("-lan-host"), loopback=Flag("-lan-loopback"), victoryReplay=Flag("-lan-victory-replay");
            readonly bool versus,multi;
            readonly int players=2,seat;
            readonly string role;
            int last => players-1;
            // The battle of several seats.
            BattleMode mode => victoryReplay ? BattleMode.Holdout :
                players==2 ? BattleMode.Conquest : players==3 ? BattleMode.Breakthrough : BattleMode.TownControl;
            int minutes => victoryReplay ? 5 : 10;
            Group home,rival;

            // -lan-look near flies low over the player's own men, in fog of war, with their squad selected and the pointer on
            // them. -lan-look far stays over the whole map with nothing selected. What one player looks at must not change
            // the battle the other one plays, so the two machines of a pair take one each.
            readonly string look=Value("-lan-look");
            int kneeling,visits,dropped;
            // -lan-siege 20 plays the second battle over that many minutes.
            readonly int siege=int.TryParse(Value("-lan-siege"),out int asked) ? asked : 5;
            // -lan-armies: the second battle is a race for the towns between all four armies. Both players lead the Rebels,
            // computers lead the other three.
            readonly bool four=Flag("-lan-armies");

            internal LanScenario()
            {
                lan=field.Lan;
                bool countSet=Flag("-lan-players");
                versus=victoryReplay || Flag("-lan-versus");
                multi=countSet || versus;
                seat=host ? 0 : 1;
                if (multi && (countSet && !int.TryParse(Value("-lan-players"),out players) || players is <2 or >4 ||
                    !host && (!Flag("-lan-guest") || !int.TryParse(Value("-lan-seat"),out seat) || seat<1 || seat>=players)))
                    throw new InvalidOperationException($"LAN {(host?"host":"guest")} invalid count or seat {Value("-lan-seat")}");
                role=host ? "Host" : multi ? "Guest"+seat : "Guest";
            }

            // The host plays four ticks a frame however fast it draws. A guest whose machine draws at half that pace falls
            // behind and loses its seat after fifteen seconds, so the host keeps to the four times real speed it stands for.
            IEnumerator RealTime()
            {
                double next=Time.realtimeSinceStartupAsDouble;
                while (true)
                {
                    double now=Time.realtimeSinceStartupAsDouble;
                    if (now<next) System.Threading.Thread.Sleep((int)((next-now)*1000));
                    next=Math.Max(next,now)+.05;
                    yield return null;
                }
            }

            void NoTraining() => Require(lan.Stage==LanStage.Idle || !field.Training.Available && !field.Training.Active
                ? null : "Training enabled during LAN");

            void Verify(bool ok,string step)
            {
                NoTraining();
                if (!ok) throw new InvalidOperationException($"LAN {role} {step}: {lan.Stage} / {lan.Status}");
            }

            IEnumerator Until(Func<bool> ready,string step,float seconds=45)
            {
                double end=Time.realtimeSinceStartupAsDouble+seconds;
                while (!ready())
                {
                    NoTraining();
                    if (lan.Stage==LanStage.Failed || Time.realtimeSinceStartupAsDouble>end)
                        throw new InvalidOperationException($"LAN {role} {step}: {field.Menu} / {lan.Stage} / {lan.Status} at tick {game?.Ticks}");
                    yield return null;
                }
            }

            bool MyTurn()
            {
                int index=Array.IndexOf(lan.Found,local);
                if (index<0) return false;
                if (loopback) Verify(lan.Found.Length==1,"unexpected host in local discovery");
                var offer=lan.Offer(index);
                return offer.Compatible && !offer.Battle && offer.Open==LanSession.MaxPlayers-seat;
            }

            bool AllSeated()
            {
                for (int i=1;i<players;i++) if (!lan.Seats[i].Connected) return false;
                return true;
            }

            bool Ready() => AllSeated() && lan.StartBlocker==null;

            Group OpeningLine(Skirmish game,int side)
            {
                var units=game.Desk(side).Units;
                var line=units.Find(g=>g.Role==Role.Line);
                Verify(line!=null && line.Side==side && (uint)line.Id<units.Count && units[line.Id]==line,
                    "missing opening infantry on side "+side);
                return line;
            }

            bool Moved(Group line) => line.Issued>0 && line.Purpose==MovePurpose.Direct;

            void VerifyReplay(Group original)
            {
                var units=game.Desk(original.Side).Units;
                Verify(original.Id<units.Count && units[original.Id].Id==original.Id && units[original.Id].Side==original.Side &&
                    units[original.Id].Role==Role.Line && units[original.Id].Issued>=original.Issued,
                    "replay lost infantry orders on side "+original.Side);
            }

            IEnumerator Leave()
            {
                field.Act(Action.Main);
                yield return Until(()=>field.Menu==Panel.Main,"leave");
            }

            void Capture(string name)
            {
                Canvas.ForceUpdateCanvases();
                Save("Lan"+name);
            }

            IEnumerator StallGuest()
            {
                var match=game;
                // One vote starts the check without stopping the clock. The host and
                // second guest withhold the remaining votes until they see recovery.
                // Against each other the checkpoint is a proposed pause. Friends would pause at once, so theirs is a speed.
                if (seat==1)
                {
                    yield return Until(()=>lan.Confirmed>=100,"running at 4x");
                    if (versus) field.Act(Action.Pause);
                    else field.Act(Action.Speed,2);
                }
                yield return Until(()=>lan.VoteId!=0 && lan.VotingOnPause==versus,"checkpoint proposal");
                if (host)
                {
                    yield return Until(()=>lan.GuestBehind,"guest lag");
                    int during=match.Ticks;
                    yield return Until(()=>!lan.GuestBehind && lan.Confirmed>=during,"all guests caught up");
                }
                else if (seat==2)
                {
                    int frozen=match.Ticks, backlog=lan.PendingTicks;
                    // Keep reading frames and answering pings while only this field stops ticking.
                    field.enabled=false;
                    try
                    {
                        yield return Until(()=>{
                            lan.Poll();
                            return lan.PendingTicks>=backlog+80;
                        },"receiving during stall",10);
                        Verify(match.Ticks==frozen && lan.Confirmed==frozen,"advanced during stall");
                    }
                    finally { field.enabled=true; }
                    int through=frozen+lan.PendingTicks;
                    yield return null;
                    Verify(field.StepsThisFrame is >4 and <=8 && match.Ticks-frozen==field.StepsThisFrame,
                        "unbounded or uncounted recovery");
                    // A running host can publish the next frame before this guest
                    // draws. Drain the stall to one update, then require exact sync
                    // at the shared pause, when the stream has a fixed endpoint.
                    yield return Until(()=>lan.Confirmed>=through && lan.PendingTicks<=field.StepsThisFrame,
                        "catching the moving host");
                }
                if (host || seat==2)
                {
                    Verify(!lan.Paused && lan.VoteId!=0 && lan.VoteNeeded==3,
                        $"recovery tick {match.Ticks}, pending {lan.PendingTicks}, paused {lan.Paused}, vote {lan.VoteId}, needed {lan.VoteNeeded}");
                    // Two of four against end the speed vote.
                    field.Act(versus ? Action.VoteYes : Action.VoteNo,lan.VoteId);
                }
                if (!versus && host)
                {
                    yield return Until(()=>lan.VoteId==0,"speed voted down");
                    field.Act(Action.Pause);
                }
                if (!lan.Paused) yield return Until(()=>lan.Paused,"recovery checkpoint");
                int at=match.Ticks;
                Verify(AllSeated() && lan.HandoverTick<0 && lan.Speed==4 && game==match,"lost seat during stall");
                Verify(host || lan.PendingTicks==0 && lan.Confirmed==at,"guest still behind at recovery checkpoint");
                uint hash=match.LanFingerprint();
                // Field readback can block a guest while the uncapped 4x host runs ahead.
                // All three guest votes are needed, so finish each capture before voting.
                if (!host)
                {
                    Capture("Seat"+seat+"Field");
                    field.Act(Action.Pause);
                }
                yield return Until(()=>!lan.Paused && lan.Confirmed>=at+40,"confirmed hashes after recovery");
                Debug.Log($"LAN {role} confirmed recovery tick {at}, hash {hash:X8}");
            }

            IEnumerator VictoryReplay()
            {
                var match=game;
                // Both sides leave the truck at home. Missing two windows decides this game.
                int deadline=match.Rules.Deadline*2/3;
                field.Act(Action.Overview);
                // Hold the shared clock through the trip to Main. Once admitted, the
                // guest needs multiple 32-entry batches even at 256 ticks per frame.
                // The host has just three 4x frames left to play.
                // Give the proposal time to cross the network before the host accepts.
                yield return Until(()=>match.Winner!=0 || match.Ticks>=deadline-(host ? 12 : 120),
                    "pause before victory",180);
                if (host)
                {
                    Verify(lan.VoteId!=0 && !lan.Paused,"missing guest proposal before victory");
                    field.Act(Action.VoteYes,lan.VoteId);
                }
                else
                {
                    field.Act(Action.Pause);
                    yield return Until(()=>lan.Paused || match.Winner!=0,"vote before victory");
                }
                int pausedAt=match.Ticks;
                Verify(match.Winner==0 && pausedAt>=deadline-12 && lan.Speed==4,"missed the pause before victory");
                // Both sides have this same frozen tick before the returning guest gives up the seat.
                Verify(lan.Paused && !rig.Gliding && rig.Span>=300 && !field.View.RevealEnemies &&
                    hud.TerritoryOpacity==0 && hud.GroundOpacity==0,"the widest view keeps the field's own colours");
                Capture(role+"District"+pausedAt);
                if (host)
                {
                    yield return Until(()=>!lan.Seats[1].Connected,"guest departure");
                    yield return Until(AllSeated,"guest readmission",90);
                    Verify(lan.Paused && lan.HandoverTick==pausedAt,"lost the paused handover");
                    field.Act(Action.Pause);
                }
                else
                {
                    yield return Leave();
                    field.Act(Action.Lan);
                    lan.Join(local);
                }

                // Sample the first winning frame, before the guest can apply Play.
                uint frozen=0;
                yield return Until(()=>{
                    // The returning guest has no battle until its first ticks arrive.
                    if (game==null || game.Winner==0) return false;
                    Verify(host ? lan.Seats[1].Connected && !lan.Seats[1].Ready :
                        lan.Stage==LanStage.Loading && game!=match,"victory missed the replay");
                    frozen=game.LanFingerprint();
                    return true;
                },"winning frame during replay",120);

                // Only the host marks the seat ready when Caught completes after victory.
                yield return Until(()=>field.Menu==Panel.Report && (!host || lan.Seats[1].Ready),"replay report",120);
                var report=game;
                Verify(lan.Active && lan.LocalSeat==seat && report.Viewer==match.Viewer && lan.HandoverTick==pausedAt &&
                    lan.Confirmed==deadline && !lan.Paused && lan.Speed==4,"lost the seat, handover or clock");
                Verify(report.Ticks==deadline && report.Result==Ending.AlderLost && report.Winner==-1 &&
                    report.LanFingerprint()==frozen,"winning frame changed");
                if (!host) { VerifyReplay(home); VerifyReplay(rival); }
                Debug.Log($"LAN {role} victory replay tick {report.Ticks}, winner {report.Winner}, hash {frozen:X8}");
                Capture(role+"VictoryReplayReport");
                yield return Leave();
            }

            void Country(int side,Faction army)
            {
                field.Act(Action.LanEdit,MatchRules.IndexOf(side)+2);
                field.Act(Action.LanFaction,(int)army);
                Verify(lan.Rules.FactionFor(side)==army,"country not applied");
            }

            // The host's reason comes with its answer. What costs supplies, staff or a place is asked for again after a pause.
            IEnumerator Ask(string what,int tries,Func<int,BattleOrder> make,int pause=0)
            {
                string error=null;
                for (int i=0;i<tries;i++)
                {
                    var receipt=field.Order(make(i));
                    string reason=receipt.Error;
                    if (receipt.Pending) receipt.Reply.Resolved+=answer=>reason=answer.Error;
                    while (receipt.Pending) yield return null;
                    error=reason;
                    if (receipt.Reply==null ? receipt.Ok : receipt.Reply.Accepted>0)
                    {
                        Debug.Log($"LAN {role} look: {what} ordered at tick {field.Game.Ticks}, try {i+1}");
                        yield break;
                    }
                    var game=field.Game;
                    int again=game.Ticks+pause*Production.TicksPerSecond;
                    while (i+1<tries && field.Game==game && field.Menu==Panel.Field && game.Ticks<again) yield return null;
                }
                Debug.Log($"LAN {role} look: {what} refused {tries} times, last: {error}");
            }

            // A trench dug by the yard's excavator and then manned, and a wall of bags the opening squad fills by hand.
            IEnumerator Defences(Skirmish game)
            {
                var line=OpeningLine(game,1);
                var yard=game.Own.Yard;
                List<Vector2> Stretch(Vector2 from,int i,float length)
                {
                    float angle=i*2.4f;
                    var away=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    var middle=from+away*(8+i*1.5f);
                    var along=Vector2.Perpendicular(away)*length/2;
                    return new(){middle-along,middle+along};
                }
                yield return Ask("sandbags",24,i=>{
                    var path=Stretch(line.Position,i,8);
                    return new(Request.Commission,value:(int)Works.Sandbags){Point=path[0],Path=path,Teams=new List<Group>{line}};
                });
                yield return Ask("squad",20,_=>BattleOrder.Recruit(Profile.Roster[(int)Role.Line],game.Own.Depot),15);
                List<Vector2> cut=null;
                yield return Ask("trench",40,i=>{
                    cut=Stretch(yard,i+12,14);
                    return new(Request.Commission,value:(int)Works.Trench){Point=cut[0],Path=cut,Shape=TrenchShape.Straight};
                });
                var crew=new List<Group>();
                var posts=new List<Vector2>();
                while (field.Game==game && field.Menu==Panel.Field)
                {
                    // Leave the squad time to walk in and settle before it is sent again.
                    int next=game.Ticks+600;
                    while (field.Game==game && field.Menu==Panel.Field && game.Ticks<next) yield return null;
                    var fresh=game.Teams(1).FindLast(t=>t.Role==Role.Line && t.Id!=line.Id && t.Leader is { Mobile:true });
                    if (fresh==null) continue;
                    crew.Clear();
                    crew.Add(game.OwnGroups[fresh.Id]);
                    if (Array.Exists(fresh.People,p=>p.InTrench) || game.PlanOccupation(crew,(cut[0]+cut[1])/2,posts)==0 || posts.Count==0) continue;
                    yield return Ask("trench posts",1,_=>new(Request.Occupy){Teams=new List<Group>(crew),Path=new List<Vector2>(posts)});
                }
            }

            // -lan-drop: a carrier comes with its squad, or a squad on foot climbs in when the carrier was offered alone. The squad is
            // dropped off on the way to a second place, on open ground and at a house in turn, climbs back in and is dropped again.
            // Only this machine gives the orders.
            IEnumerator Riders(Skirmish game)
            {
                bool Playing() => field.Game==game && field.Menu==Panel.Field;
                IEnumerator Wait(Func<bool> done,int seconds)
                {
                    int limit=game.Ticks+seconds*Production.TicksPerSecond;
                    while (Playing() && !done() && game.Ticks<limit) yield return null;
                }
                yield return Ask("carrier",20,_=>BattleOrder.Recruit(Profile.Roster[(int)Role.IFV],game.Own.Depot,
                    mounted:game.Own.CanMount(Role.IFV)),15);
                Section carrier=null,squad=null;
                Section Rider() => game.Teams(1).FindLast(t=>t.Stats.Human && t.Riding==carrier);
                yield return Wait(()=>(carrier=game.Teams(1).FindLast(t=>t.Role==Role.IFV && t.Leader is { Mobile:true }))!=null,240);
                if (carrier==null) { Debug.Log($"LAN {role} drop: no carrier came by tick {game.Ticks}"); yield break; }
                yield return Wait(()=>(squad=Rider())!=null,20);
                if (squad==null)
                {
                    var afoot=game.Teams(1).Where(t=>t.Role==Role.Line && t.Riding==null && t.Leader is { Mobile:true } && !Array.Exists(t.People,p=>p.InTrench || p.Inside))
                        .OrderBy(t=>(t.Position-carrier.Position).sqrMagnitude).FirstOrDefault();
                    if (afoot!=null) yield return Ask("a squad on foot aboard",10,_=>new(Request.Board,game.OwnGroups[afoot.Id]){Target=game.OwnGroups[carrier.Id]},15);
                    yield return Wait(()=>(squad=Rider())!=null,240);
                }
                if (squad==null) { Debug.Log($"LAN {role} drop: no squad ever rode by tick {game.Ticks}"); yield break; }
                var team=game.OwnGroups[squad.Id];
                var bus=game.OwnGroups[carrier.Id];
                for (int round=0;Playing() && !squad.Wiped && !carrier.Wiped;round++)
                {
                    var from=carrier.Position;
                    // A player can only point at the map: a place beyond its edge isn't an order, and the other seats throw it out.
                    Vector2 OnMap(Vector2 at) => game.Map.Size.Clamp(at);
                    Vector2 Ray(int i) => OnMap(from+new Vector2(Mathf.Cos(i*2.4f+round),Mathf.Sin(i*2.4f+round))*55);
                    var house=round%2==0 ? null : game.Map.Structures.Where(b=>b.Holdable && (b.Center-from).sqrMagnitude is >20*20 and <120*120)
                        .OrderBy(b=>(b.Center-from).sqrMagnitude).FirstOrDefault();
                    Vector2 stop=default,walk=default;
                    yield return Ask(house!=null ? "drop-off at a house" : "drop-off in the open",24,i=>
                    {
                        stop=house!=null ? OnMap(house.Center+(from-house.Center).normalized*(18+i)) : Ray(i);
                        walk=house!=null ? default : OnMap(stop+(stop-from).normalized*25);
                        return new(Request.DropOff,bus,flag:round%4>1){Teams=new List<Group>{team},Point=stop,Heading=walk,House=house};
                    });
                    int asked=game.Ticks;
                    yield return Wait(()=>squad.Riding==null || squad.Wiped,120);
                    if (squad.Riding!=null || squad.Wiped) { Debug.Log($"LAN {role} drop: still aboard at tick {game.Ticks}, {(carrier.Position-stop).magnitude:F1} m from the stop, {team.Reply}"); }
                    else
                    {
                        dropped++;
                        float away=(squad.Position-stop).magnitude;
                        yield return Wait(()=>squad.Wiped || (house!=null ? Array.Exists(squad.People,p=>p.Inside) : (squad.Position-walk).magnitude<6),60);
                        Debug.Log($"LAN {role} drop: on foot {(game.Ticks-asked)/(float)Production.TicksPerSecond:F0} s after the order, {away:F1} m from the stop, "+
                            (house!=null ? $"{squad.People.Count(p=>p.Inside)} of {squad.People.Length} in {house.Name}" : $"now {(squad.Position-walk).magnitude:F1} m from where they were to walk"));
                    }
                    yield return Wait(()=>false,10);
                    if (!Playing() || squad.Wiped || carrier.Wiped) yield break;
                    if (squad.Riding==null) yield return Ask("back aboard",3,_=>new(Request.Board,team){Target=bus});
                    yield return Wait(()=>squad.Riding==carrier && Array.TrueForAll(squad.People,p=>!p.Mobile || p.Carrier!=null),120);
                }
            }

            IEnumerator FlyOver(Skirmish game)
            {
                var at=OpeningLine(game,1).Position;
                for (int round=0;field.Game==game && field.Menu==Panel.Field;round++)
                {
                    bool any=false;
                    var teams=game.Teams(1);
                    for (int t=0;t<teams.Count;t++)
                    {
                        var team=teams[t];
                        if (!team.Stats.Human) continue;
                        var man=team.People[round%team.People.Length];
                        if (!man.Mobile) continue;
                        any=true;
                        visits++;
                        field.Selection.Clear();
                        field.Selection.Add(game.OwnGroups[team.Id]);
                        for (int i=0;i<25 && field.Game==game && field.Menu==Panel.Field;i++)
                        {
                            at=Vector2.Lerp(at,man.Position,.25f);
                            rig.Frame(at,14);
                            Point(lens.WorldToScreenPoint(man.Position.World(game.Map.Elevation(man.Position)+1)));
                            foreach (var p in team.People)
                                if (p.Mobile && p.Stance==Stance.Crouch && !p.Inside && (p.InTrench || game.Map.AtBags(p.Position))) kneeling++;
                            yield return null;
                        }
                        if (field.Game!=game || field.Menu!=Panel.Field) yield break;
                    }
                    if (!any) yield return null;
                }
            }

            internal IEnumerator Run()
            {
                Time.captureFramerate=20;
                if (host) field.StartCoroutine(RealTime());
                if (Flag("-lan-menu-views")) { yield return MenuViews(); yield break; }
                var solo=field.Setup;
                yield return ActFor(Action.Lan);
                Verify(field.Menu==Panel.Lan && lan.Stage==LanStage.Browse,"no lobby");
                if (loopback) Verify(lan.LocalAddress==local,"discovery used a network interface");
                if (multi) { yield return SeveralSeats(); yield break; }
                if (host) Capture("Browse");
                else yield return TypeAddress();
                yield return TownDuel();
                yield return FullBattle(solo);
            }

            IEnumerator MenuViews()
            {
                string[] size=(Value("-sizes")??"1512x982").Split('x');
                var picture=CaptureBuffer(int.Parse(size[0]),int.Parse(size[1]));
                CaptureTarget(picture);
                void Shot(string label)
                {
                    hud.SetVerticesDirty();
                    Canvas.ForceUpdateCanvases();
                    Save("Lan"+role+label+"_"+size[0],picture);
                }
                try
                {
                    if (!field.AtTitle) field.Act(Action.Main);
                    yield return Until(()=>field.Menu==Panel.Main && !field.CampWaits,"camp",90);
                    field.Act(Action.Lan);
                    // A machine's first picture can take longer than a connection waits: it is taken before there is one.
                    yield return null;
                    Shot("Browse");
                    yield return host ? HostViews(Shot) : GuestViews(Shot);
                    field.Act(Action.Back);
                    Verify(field.Menu==Panel.Main && lan.Stage==LanStage.Idle,"leave lobby");
                }
                finally { CaptureTarget(target); picture.Release(); Destroy(picture); }
            }

            IEnumerator HostViews(Action<string> shot)
            {
                field.Act(Action.LanHost);
                field.Act(Action.LanTeams,4);
                field.Act(Action.Rival,(int)Difficulty.Veteran);
                yield return ActFor(Action.Stock,100);
                shot("Open");
                yield return Until(()=>AllSeated() && !field.CampWaits,"guest waiting",180);
                Verify(lan.StartBlocker!=null && !lan.Seats[1].Ready && !hud.HasPanelControl(Action.LanStart,0),"premature start");
                shot("Waiting");
                field.Act(Action.Back);
                Verify(field.Menu==Panel.Leave && lan.Lobby,"the host closed a lobby with a guest in it without asking");
                field.Act(Action.Back);
                Verify(field.Menu==Panel.Lan && lan.Lobby,"cancel did not return to the lobby");
                yield return ActFor(Action.Stock,500);
                shot("Changed");
                yield return Until(()=>!lan.Seats[1].Connected,"guest leaving");
                yield return null;
                Verify(lan.Stage==LanStage.Waiting && lan.Rules.IsAI(-1) && !hud.HasPanelControl(Action.LanEdit,-1),"seat not cleared");
                shot("AfterLeave");
            }

            IEnumerator GuestViews(Action<string> shot)
            {
                // A listing lives three seconds, a picture on a slow machine longer: its details are read in the frame that finds it.
                LanOffer offer=default;
                yield return Until(() => MyTurn() && (offer=lan.Offer(Array.IndexOf(lan.Found,local))) is { Map: not null, Mode: not null },
                    "battle details of the listed game",90);
                shot("Found");
                if (loopback)
                {
                    // Lose the list between two replies from the same running host.
                    lan.Browse();
                    hud.SetVerticesDirty();
                    Canvas.ForceUpdateCanvases();
                    if (lan.Found.Length==0)
                    {
                        Verify(!hud.HasPanelControl(Action.LanChoose,0),"expired host still listed");
                        hud.MenuStep(0);
                        Verify(lan.Stage==LanStage.Browse,"Enter switched to another action while host was absent");
                    }
                }
                // A listing lives three seconds, a picture on a slow machine longer: join from a fresh one, again if it was stale.
                for (int tries=0;tries<5 && lan.Stage==LanStage.Browse;tries++)
                {
                    yield return null;
                    yield return Until(MyTurn,"listed again",90);
                    yield return PressKey(Key.Enter);
                    for (int i=0;i<20 && lan.Stage==LanStage.Browse;i++) yield return null;
                }
                yield return Until(()=>lan.Stage==LanStage.Ready && lan.Rules.Supplies==500 && !field.CampWaits,"wait for host",90);
                Verify(lan.Map==offer.Map && lan.Rules.Mode==offer.Mode && !hud.HasPanelControl(Action.Stock,100),"guest can edit or did not join listed game");
                shot("Lobby");
            }

            IEnumerator SeveralSeats()
            {
                Verify(!victoryReplay || players==2,"victory replay needs two players");
                if (host) yield return HostTable();
                else yield return JoinTable();
                yield return SharedStart();
                if (players==4) yield return StallGuest();
                yield return Until(()=>lan.Confirmed>=500,"shared clock");
                if (victoryReplay) { yield return VictoryReplay(); yield break; }
                if (seat==last) yield return Rejoin();
                else
                {
                    yield return Until(()=>!lan.Seats[last].Connected,"last seat left");
                    yield return Until(()=>lan.Seats[last].Connected && lan.Seats[last].Ready,"last seat rejoined");
                }
                if (players==2)
                {
                    // In a duel the reconnecting guest is the only player on
                    // that side. Wait for control to return before checking sync.
                    int through=game.Ticks+120;
                    yield return Until(()=>lan.Confirmed>=through,"continued play after reclaim");
                    Verify(lan.Seats[1].Connected && lan.Seats[1].Ready && lan.HandoverTick<0,"seat not reclaimed");
                }
                else if (versus && seat==1) { yield return Leave(); yield break; }
                if (versus && players>2)
                {
                    yield return Until(()=>lan.HandoverTick>=500,"AI handover");
                    Debug.Log($"LAN {role} AI handover tick {lan.HandoverTick}");
                    yield return Until(()=>lan.Confirmed>=lan.HandoverTick+200,"continuation after handover");
                }
                yield return HostDeparture();
            }

            IEnumerator HostTable()
            {
                field.Act(Action.LanHost);
                field.Act(Action.ChangeMode,(int)BattleMode.TownControl);
                field.Act(Action.Duration,5);
                if (versus)
                {
                    yield return Until(()=>lan.Seats[1].Connected,"first guest");
                    field.Act(Action.LanEdit,-1);
                    field.Act(Action.LanSide,-1);
                }
                yield return Until(AllSeated,"full lobby");
                Capture("MultiLobby");
                yield return Until(Ready,"all seated and ready");
                int revision=lan.Revision;
                field.Act(Action.District,(int)District.Foundry);
                Country(1,Faction.Frontier);
                field.Act(Action.ChangeMode,(int)mode);
                field.Act(Action.Duration,minutes);
                // LAN factions are independent, including mirror matches.
                Country(-1,Faction.Union);
                Verify(lan.Revision>revision && lan.StartBlocker!=null,"start remained enabled");
                for (int i=1;i<players;i++) Verify(!lan.Seats[i].Ready,"stale ready for seat "+i);
                yield return Until(Ready,"ready after settings");
                Capture("MultiReady");
                field.Act(Action.LanStart);
            }

            IEnumerator JoinTable()
            {
                // Discovery orders simultaneous clients without a seat id in Hello.
                yield return Until(MyTurn,"join turn");
                lan.Join(local);
                yield return Until(()=>lan.Stage==LanStage.Ready,"join");
                Verify(lan.LocalSeat==seat,"wrong seat "+lan.LocalSeat);
                yield return Until(()=>AllSeated() && lan.Versus==versus,"full lobby");
                Capture("Seat"+seat+"Lobby");
                int ready=0;
                yield return Until(()=>{
                    if (lan.Stage!=LanStage.Ready) return true;
                    if (ready!=lan.Revision) { ready=lan.Revision; lan.SetReady(true); }
                    return false;
                },"settings and readiness");
            }

            // Everybody has the battle the host set up, and what one side orders reaches the other.
            IEnumerator SharedStart()
            {
                yield return Until(()=>lan.Active && field.Menu==Panel.Field,"start");
                var match=game;
                int side=versus && seat==1 ? -1 : 1;
                Verify(lan.LocalSeat==seat && lan.Versus==versus && lan.LocalSide==side && match.Viewer==side,
                    "wrong side or viewer");
                Verify(match.Of(1).Faction==Faction.Frontier && match.Of(-1).Faction==Faction.Union,"factions lost in transit");
                foreach (var unit in match.OwnGroups) Verify(unit.Side==lan.LocalSide,"another side in own groups");
                Verify(match.Rules.Mode==mode && match.Rules.Minutes==minutes && match.Rules.Equals(lan.Rules) &&
                    match.Map.Layout.Id==District.Foundry && lan.Map==match.Map.Layout.Id,"settings differed");
                Verify(!lan.Paused,"LAN inherited a local starting pause");
                if (host) field.Act(Action.Speed,4);
                else if (players!=4) Capture("Seat"+seat+"Field");
                bool command=host || side<0;
                home=OpeningLine(match,1);
                rival=versus ? OpeningLine(match,-1) : null;
                var group=side>0 ? home : rival;
                if (command)
                {
                    Verify(group.Side==side && match.CanOrder(group),"cannot command own group");
                    field.Selection.Add(group);
                    field.Issue(match.Rules.Towns ? match.Towns[0].Center : Vector2.MoveTowards(group.Position,match.Foe.Yard,25));
                }
                yield return Until(()=>Moved(home) && (!versus || Moved(rival))
                    && field.MatchSpeed==4,"shared orders");
                Verify(field.Selection.Count==(command ? 1 : 0) && (!command || field.First==group),"selection leaked");
            }

            IEnumerator Rejoin()
            {
                var match=game;
                int before=match.Ticks;
                yield return Leave();
                field.Act(Action.Lan);
                if (loopback)
                {
                    yield return Until(()=>lan.Found.Length==1 && lan.Found[0]==local && lan.Offer(0).Battle,"return listing");
                    Verify(lan.CanRejoin(local),"lost the returning seat");
                    Capture("Rejoin");
                    field.Act(Action.LanChoose,0);
                }
                else lan.Join(local);
                yield return Until(()=>lan.Active && field.Menu==Panel.Field,"live replay");
                Verify(lan.LocalSeat==last && game.Viewer==match.Viewer && game.Ticks>=before &&
                    game!=match && game.Rules.Equals(match.Rules),"seat or replay mismatch");
                VerifyReplay(home);
                if (versus) VerifyReplay(rival);
                Debug.Log($"LAN {role} rejoined tick {game.Ticks}, hash {game.LanFingerprint():X8}");
            }

            IEnumerator HostDeparture()
            {
                if (host)
                {
                    int stop=game.Ticks+40;
                    yield return Until(()=>lan.Confirmed>=stop,"continued play");
                    yield return Leave();
                }
                else
                {
                    yield return Until(()=>lan.Stage==LanStage.Failed,"host departure");
                    Verify(lan.Status=="The host left the battle" && field.Menu==Panel.Lan && lan.CanRetry,"host departure not reported");
                    Capture(role+"LostHost");
                    field.Act(Action.LanScan);
                    Verify(lan.Stage==LanStage.Browse && !lan.CanRetry && lan.Address==local && lan.CanRejoin(local),
                        "finding other games lost the return address or ticket");
                }
            }

            IEnumerator TypeAddress()
            {
                lan.Join("300.1.2.3");
                Verify(lan.Stage==LanStage.Browse,"invalid address started a join");
                yield return PressKey(Key.Digit1);
                Verify(lan.Address=="1","address typing failed");
                yield return PressKey(Key.Backspace);
                yield return PressKey(Key.Enter);
                Verify(field.Menu==Panel.Lan && lan.Stage==LanStage.Browse && lan.Address.Length==0,
                    "clearing the address redirected Enter to host setup");
                hud.NavigateMenu(1);
                yield return PressKey(Key.Backspace);
                yield return PressKey(Key.NumpadEnter);
                Verify(field.Menu==Panel.Lan && lan.Stage==LanStage.Browse,"Backspace on an empty address opened host setup");
            }

            IEnumerator HostDuel(bool direct)
            {
                hud.NavigateMenu(0);
                Verify(field.Menu==Panel.Lan && lan.Lobby,"could not host");
                if (direct && four) lan.Arrange(4);
                Country(1,direct ? Faction.FreeTowns : Faction.Union);
                if (direct && four)
                {
                    Country(-1,Faction.Union);
                    Country(2,Faction.Frontier);
                    Country(-2,Faction.China);
                }
                field.Act(Action.ChangeMode,(int)(direct && !four ? BattleMode.Holdout : BattleMode.TownControl));
                yield return ActFor(Action.Duration,direct ? siege : 5);
                Debug.Log($"LAN host listening {lan.LocalAddress}, direct={direct}");
                if (!direct)
                {
                    Capture("Waiting");
                    Verify(hud.HasPanelControl(Action.LanEdit,1) &&
                        hud.HasPanelControl(Action.LanCopy,0)==(lan.LocalAddress!=local),"wrong address controls in the host lobby");
                }
                if (direct && four)
                {
                    // A guest gets an army of its own. This battle wants both players in one.
                    yield return Until(()=>lan.Seats[1].Connected,"guest for the four armies");
                    lan.SetSide(1,1);
                }
                yield return Until(()=>Ready() && hud.HasPanelControl(Action.LanStart,0),"start when ready");
                if (!direct) Capture("Ready");
                hud.NavigateMenu(0);
            }

            IEnumerator JoinDuel(bool direct)
            {
                yield return Until(MyTurn,"discovery");
                if (direct)
                {
                    Verify(lan.Address==local,"lost the address from the first game");
                    lan.Join(local,0); // Rejected before a socket opens.
                    Verify(lan.Stage==LanStage.Browse && MyTurn(),"invalid endpoint closed the browser");
                    hud.NavigateMenu(1); // Move to host setup before refocusing the unchanged address.
                    yield return Click(hud.ControlCenter(Action.LanAddress));
                    yield return PressKey(Key.F5);
                    Verify(lan.Stage==LanStage.Browse && lan.Address==local,"refresh lost the address");
                    yield return PressKey(Key.Enter);
                    Verify(lan.Guest && lan.Address==local,"Enter ignored the clicked address");
                }
                else
                {
                    Capture("Found");
                    field.Act(Action.LanChoose,Array.IndexOf(lan.Found,local));
                }
                yield return Until(()=>lan.Stage==LanStage.Ready && (!four || !direct || lan.LocalSide==1),"join");
                field.Act(Action.LanReady);
            }

            IEnumerator StartDuel(bool direct)
            {
                if (host) yield return HostDuel(direct);
                else yield return JoinDuel(direct);

                yield return Until(()=>lan.Active && field.Menu==Panel.Field,"start");
                var game=field.Game;
                Verify(game.Map.Layout.Id==District.RedSalt && lan.Map==game.Map.Layout.Id && game.Rules.Equals(lan.Rules) &&
                    game.Rules.Mode==(direct && !four ? BattleMode.Holdout : BattleMode.TownControl) && game.Rules.Minutes==(direct ? siege : 5) &&
                    game.Rules.TeamCount==(direct && four ? 4 : 2) &&
                    game.Viewer==1 && game.Own.Faction==(direct ? Faction.FreeTowns : Faction.Union),
                    "setup did not match the host");
                Verify(!lan.Paused,"LAN inherited a local starting pause");
                if (host) field.Act(Action.Speed,4);
            }

            // The first battle: two players in one army, until the guest leaves.
            IEnumerator TownDuel()
            {
                yield return StartDuel(direct:false);
                var game=field.Game;
                yield return SharedOrders(game);
                yield return LoseFocus(game);
                yield return AgreedPause(game);
                if (host) yield return LocalMenu(game);
                else yield return RefusedRally(game);
                yield return Until(()=>lan.Confirmed>=500,"shared clock");
                Debug.Log($"LAN {role} confirmed {lan.Confirmed} ticks with independent views and shared orders");
                if (host)
                {
                    yield return Until(()=>!lan.Seats[1].Connected,"guest disconnect");
                    int departed=game.Ticks;
                    yield return Until(()=>game.Ticks>=departed+24,"clock after guest departure");
                    Verify(lan.Active && !lan.Paused && field.MatchSpeed==4,"guest departure changed the clock");
                    Capture("Disconnected");
                }
                yield return Leave();
                yield return ActFor(Action.Lan);
            }

            IEnumerator SharedOrders(Skirmish game)
            {
                var squad=OpeningLine(game,1);
                if (host)
                {
                    Require(field.Order(new(Request.Rally){Point=squad.Position}).Error);
                    rig.Overview();
                }
                else
                {
                    field.Selection.Add(squad);
                    field.Issue(game.Towns[0].Center);
                }
                yield return Until(()=>game.Company.Rally.HasValue && Moved(squad) &&
                    game.Ticks>=60 && field.MatchSpeed==4,"shared orders");
                // A guest can clear the host's rally without changing either player's selection.
                if (!host) Require(field.Order(new(Request.ClearRally)).Error);
                yield return Until(()=>game.Company.Rally==null,"guest cleared the shared rally");
                Verify(field.Selection.Count==(host?0:1) && (host || field.First==squad),"selection leaked between players");
            }

            IEnumerator LoseFocus(Skirmish game)
            {
                var focus=FieldGame.FocusOverride;
                int awayAt=game.Ticks;
                try
                {
                    FieldGame.FocusOverride=false;
                    yield return null;
                    Verify(field.Away && !field.Live && (!host || game.Ticks>awayAt),"focus loss stopped host or left controls active");
                    yield return Until(()=>game.Ticks>=awayAt+40,"background clock");
                    Verify(!field.Paused && field.MatchSpeed==4,"focus loss changed the shared clock");
                }
                finally { FieldGame.FocusOverride=focus; }
                yield return null;
            }

            IEnumerator AgreedPause(Skirmish game)
            {
                // Friends on one side stop the clock alone.
                if (!host) field.Act(Action.Pause);
                yield return Until(()=>field.Paused,"a friend's pause");
                Verify(lan.VoteId==0,"a friend's pause asked for a vote");
                int pausedAt=game.Ticks;
                for (int i=0;i<6;i++) yield return null;
                Verify(game.Ticks==pausedAt,"battle advanced during shared pause");
                Capture(role+"Field");
            }

            // The host's own menu over the running battle.
            IEnumerator LocalMenu(Skirmish game)
            {
                int pausedAt=game.Ticks;
                yield return Until(()=>lan.VoteId!=0 || !field.Paused,"guest resume request");
                Verify(field.Paused && game.Ticks==pausedAt,"guest resumed alone");
                Canvas.ForceUpdateCanvases();
                int vote=lan.VoteId;
                Verify(hud.HasPanelControl(Action.VoteNo,vote),"missing No button");
                yield return Click(hud.ControlCenter(Action.VoteYes,vote));
                var camera=SteadyField();
                yield return ActFor(Action.Menu);
                Canvas.ForceUpdateCanvases();
                var resume=hud.ControlCenter(Action.Back);
                yield return ActFor(Action.Options);
                camera("LAN settings");
                yield return ActFor(Action.Back);
                Canvas.ForceUpdateCanvases();
                Verify(field.Menu==Panel.Pause && hud.ControlCenter(Action.Back)==resume,"local menu moved after settings");
                yield return Until(()=>game.Ticks>pausedAt+20,"clock under local menu");
                yield return ActFor(Action.Back);
                camera("Return to running LAN field");
            }

            IEnumerator RefusedRally(Skirmish game)
            {
                // While paused, a refusal and a retry must resolve without advancing a tick.
                field.Act(Action.Rally);
                field.PlaceRally(new Vector2(-1,-1));
                var clicked=game.Map.Size.Clamp(new Vector2(-1,-1));
                Verify(field.Mode==Tool.Rally && field.TargetPending && field.Marker==clicked,"no mark at the click");
                var refused=field.TargetRequest;
                var independent=field.Order(new(Request.ClearRally));
                Verify(independent.Pending && independent.Reply!=refused,"two gestures shared a host reply");
                yield return Until(()=>!field.TargetPending && !independent.Pending,"refused rally and accepted clear");
                Verify(refused.Accepted==0 && independent.Reply.Accepted==1,"host replies went to the wrong gesture");
                Verify(field.Mode==Tool.Rally && !game.HasRally,"refusal lost the aiming tool");
                var point=game.OwnGroups[1].Position;
                field.PlaceRally(point);
                var sent=field.TargetRequest;
                field.PlaceRally(game.Towns[0].Center);
                Verify(field.TargetPending && sent==field.TargetRequest && field.Marker==game.Map.Size.Clamp(point),"duplicate rally submission");
                yield return Until(()=>!field.TargetPending,"accepted rally");
                Verify(field.Mode==Tool.Select && game.HasRally && field.Marker==game.Rally,"missing rally confirmation");
                field.Act(Action.Pause);
            }

            // The second battle, joined by the address of the first, to its report.
            IEnumerator FullBattle(MatchRules solo)
            {
                yield return StartDuel(direct:true);
                var game=field.Game;
                // Both seats see the same normal delivery and the guest's squad purchase.
                int initial=game.Company.Serials[(int)Role.Line];
                field.Prefs.FogOfWar.Choose(look=="far" ? 0 : 1);
                if (look=="near")
                {
                    field.StartCoroutine(Defences(game));
                    field.StartCoroutine(FlyOver(game));
                }
                else if (look=="far") { field.Selection.Clear(); rig.Overview(); }
                if (Flag("-lan-drop")) field.StartCoroutine(Riders(game));
                yield return Until(()=>game.Inbound.Deliveries>0,"opening delivery");
                if (!host) Require(field.Order(BattleOrder.Recruit(Profile.Roster[(int)Role.Line],game.Own.Depot)).Error);
                yield return Until(()=>game.Company.Serials[(int)Role.Line]>initial,"shared volunteer squad",90);
                yield return Until(()=>field.Menu==Panel.Report && !field.Holding,"final report",Math.Max(180,siege*60));
                Verify(game.Winner!=0 && lan.Active,"lost LAN before the report");
                Debug.Log($"LAN {role} full battle {game.Ticks} ticks, winner {game.Winner}, hash {game.LanFingerprint():X8}");
                if (look=="near")
                {
                    Debug.Log($"LAN {role} look: {visits} visits, a man kneeling in a trench or at a wall in view {kneeling} times");
                    Verify(kneeling>0,"the near player never saw a man kneel in a trench or at a wall");
                }
                if (Flag("-lan-drop"))
                {
                    Debug.Log($"LAN {role} drop: {dropped} times on foot after a drop-off");
                    Verify(dropped>0,"no squad was ever dropped off");
                }
                Capture(role+"Report");
                field.Act(Action.Main);
                yield return Until(()=>field.Menu==Panel.Main,"leave report");
                Verify(field.Setup.Equals(solo),"LAN replaced solo setup");
            }
        }
    }
}
#endif
