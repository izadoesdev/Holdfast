#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // Only join this computer, even if other LAN games are advertised.
        static IEnumerator CheckLan(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,bool host)
        {
            var lan=field.Lan;
            const string local="127.0.0.1";
            bool loopback=Flag("-lan-loopback");
            bool victoryReplay=Flag("-lan-victory-replay");
            bool countSet=Flag("-lan-players"), versus=victoryReplay || Flag("-lan-versus"), multi=countSet || versus;
            int players=2,seat=host ? 0 : 1;
            if (multi && (countSet && !int.TryParse(Value("-lan-players"),out players) || players is <2 or >4 ||
                !host && (!Flag("-lan-guest") || !int.TryParse(Value("-lan-seat"),out seat) || seat<1 || seat>=players)))
                throw new InvalidOperationException($"LAN {(host?"host":"guest")} invalid count or seat {Value("-lan-seat")}");
            string role=host ? "Host" : multi ? "Guest"+seat : "Guest";
            Time.captureFramerate=20;
            void Verify(bool ok,string step)
            {
                if (!ok) throw new InvalidOperationException($"LAN {role} {step}: {lan.Stage} / {lan.Status}");
            }

            IEnumerator Until(Func<bool> ready,string step,float seconds=45)
            {
                double end=Time.realtimeSinceStartupAsDouble+seconds;
                while (!ready())
                {
                    if (lan.Stage==LanStage.Failed || Time.realtimeSinceStartupAsDouble>end)
                        throw new InvalidOperationException($"LAN {role} {step}: {field.Menu} / {lan.Stage} / {lan.Status} at tick {field.Game.Ticks}");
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
                var units=field.Game.Desk(original.Side).Units;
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
                Save(lens,target,"Lan"+name);
            }

            IEnumerator StallGuest()
            {
                var match=field.Game;
                // One vote starts the check without stopping the clock. The host and
                // second guest withhold the remaining votes until they see recovery.
                if (seat==1)
                {
                    yield return Until(()=>lan.Confirmed>=100,"running at 4x");
                    field.Act(Action.Pause);
                }
                yield return Until(()=>lan.VotingOnPause,"checkpoint proposal");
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
                    Verify(!lan.Paused && lan.VotingOnPause && lan.VoteNeeded==3,
                        $"recovery tick {match.Ticks}, pending {lan.PendingTicks}, paused {lan.Paused}, vote {lan.VoteId}, needed {lan.VoteNeeded}");
                    field.Act(Action.VoteYes,lan.VoteId);
                }
                if (!lan.Paused) yield return Until(()=>lan.Paused,"recovery checkpoint");
                int at=match.Ticks;
                Verify(AllSeated() && lan.HandoverTick<0 && lan.Speed==4 && field.Game==match,"lost seat during stall");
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

            IEnumerator VictoryReplay(Group home,Group rival)
            {
                var match=field.Game;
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
                Verify(lan.Paused && !field.Rig.Gliding && field.Rig.Span>=300 && !field.View.RevealEnemies &&
                    hud.TerritoryOpacity==1 && hud.GroundOpacity==hud.TerritoryOpacity,"district control at maximum zoom");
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
                    if (field.Game.Winner==0) return false;
                    Verify(host ? lan.Seats[1].Connected && !lan.Seats[1].Ready :
                        lan.Stage==LanStage.Loading && field.Game!=match,"victory missed the replay");
                    frozen=field.Game.LanFingerprint();
                    return true;
                },"winning frame during replay",120);

                // Only the host marks the seat ready when Caught completes after victory.
                yield return Until(()=>field.Menu==Panel.Report && (!host || lan.Seats[1].Ready),"replay report",120);
                var report=field.Game;
                Verify(lan.Active && lan.LocalSeat==seat && report.Viewer==match.Viewer && lan.HandoverTick==pausedAt &&
                    lan.Confirmed==deadline && !lan.Paused && lan.Speed==4,"lost the seat, handover or clock");
                Verify(report.Ticks==deadline && report.Result==Ending.AlderLost && report.Winner==-1 &&
                    report.LanFingerprint()==frozen,"winning frame changed");
                if (!host) { VerifyReplay(home); VerifyReplay(rival); }
                Debug.Log($"LAN {role} victory replay tick {report.Ticks}, winner {report.Winner}, hash {frozen:X8}");
                Capture(role+"VictoryReplayReport");
                yield return Leave();
            }

            var solo=field.Setup;
            field.Act(Action.Lan);
            yield return null;
            Verify(field.Menu==Panel.Lan && lan.Stage==LanStage.Browse,"no lobby");
            if (loopback) Verify(lan.LocalAddress==local,"discovery used a network interface");
            if (multi)
            {
                Verify(!victoryReplay || players==2,"victory replay needs two players");
                int last=players-1,minutes=victoryReplay ? 5 : 10;
                var mode=players==2 ? BattleMode.Conquest : players==3 ? BattleMode.Breakthrough : BattleMode.TownControl;
                if (victoryReplay) mode=BattleMode.Holdout;
                if (host)
                {
                    field.Act(Action.LanHost);
                    field.Act(Action.ChangeMode,(int)BattleMode.TownControl);
                    field.Act(Action.Duration,5);
                    field.Act(Action.Deploy);
                    if (versus)
                    {
                        yield return Until(()=>lan.Seats[1].Connected,"first guest");
                        field.Act(Action.LanSide,1);
                    }
                    yield return Until(AllSeated,"full lobby");
                    Capture("MultiLobby");
                    yield return Until(Ready,"all seated and ready");
                    int revision=lan.Revision;
                    field.Act(Action.LanSettings);
                    field.Act(Action.District,(int)District.Foundry);
                    field.Act(Action.ChooseFaction,(int)Faction.Frontier);
                    field.Act(Action.ChangeMode,(int)mode);
                    field.Act(Action.Duration,minutes);
                    field.Act(Action.Deploy);
                    // LAN factions are independent, including mirror matches.
                    for (int change=0;change<MatchRules.FactionCount && lan.Rules.FactionFor(-1)!=Faction.Union;change++)
                        field.Act(Action.LanFaction,-1);
                    Verify(lan.Revision>revision && lan.StartBlocker!=null,"start remained enabled");
                    for (int i=1;i<players;i++) Verify(!lan.Seats[i].Ready,"stale ready for seat "+i);
                    yield return Until(Ready,"ready after settings");
                    Capture("MultiReady");
                    field.Act(Action.LanStart);
                }
                else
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

                yield return Until(()=>lan.Active && field.Menu==Panel.Field,"start");
                var match=field.Game;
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
                var home=OpeningLine(match,1);
                var rival=versus ? OpeningLine(match,-1) : null;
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
                if (players==4) yield return StallGuest();
                yield return Until(()=>lan.Confirmed>=500,"shared clock");
                if (victoryReplay)
                {
                    yield return VictoryReplay(home,rival);
                    yield break;
                }
                if (seat==last)
                {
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
                    Verify(lan.LocalSeat==last && field.Game.Viewer==side && field.Game.Ticks>=before &&
                        field.Game!=match && field.Game.Rules.Equals(match.Rules),"seat or replay mismatch");
                    VerifyReplay(home);
                    if (versus) VerifyReplay(rival);
                    Debug.Log($"LAN {role} rejoined tick {field.Game.Ticks}, hash {field.Game.LanFingerprint():X8}");
                }
                else
                {
                    yield return Until(()=>!lan.Seats[last].Connected,"last seat left");
                    yield return Until(()=>lan.Seats[last].Connected && lan.Seats[last].Ready,"last seat rejoined");
                }
                if (players==2)
                {
                    // In a duel the reconnecting guest is the only player on
                    // that side. Wait for control to return before checking sync.
                    int through=field.Game.Ticks+120;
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
                if (host)
                {
                    int stop=field.Game.Ticks+40;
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
                yield break;
            }

            if (host) Capture("Browse");
            else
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

            for (int round=0;round<2;round++)
            {
                bool direct=round==1;
                if (host)
                {
                    hud.NavigateMenu(0);
                    Verify(field.Menu==Panel.Setup,"could not configure host");
                    field.Act(Action.ChooseFaction,(int)(direct ? Faction.FreeTowns : Faction.Union));
                    field.Act(Action.ChangeMode,(int)(direct?BattleMode.Holdout:BattleMode.TownControl));
                    field.Act(Action.Duration,5);
                    field.Act(Action.Deploy);
                    yield return null;
                    Debug.Log($"LAN host listening {lan.LocalAddress}, direct={direct}");
                    if (!direct)
                    {
                        Capture("Waiting");
                        Verify(hud.HasPanelControl(Action.LanSettings,0) &&
                            hud.HasPanelControl(Action.LanCopy,0)==(lan.LocalAddress!=local),"wrong address controls in the host lobby");
                    }
                    yield return Until(Ready,"ready guest");
                    if (!direct) Capture("Ready");
                    hud.NavigateMenu(0);
                }
                else
                {
                    yield return Until(MyTurn,"discovery");
                    if (direct)
                    {
                        Verify(lan.Address==local,"lost the address from the first game");
                        lan.Join(local,0); // Rejected before a socket opens.
                        Verify(lan.Stage==LanStage.Browse && MyTurn(),"invalid endpoint closed the browser");
                        hud.NavigateMenu(1); // Move to host setup before refocusing the unchanged address.
                        var mouse=Mouse.current ?? InputSystem.AddDevice<Mouse>();
                        yield return Click(mouse,hud.ControlCenter(Action.LanAddress));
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
                    yield return Until(()=>lan.Stage==LanStage.Ready,"join");
                    field.Act(Action.LanReady);
                }

                yield return Until(()=>lan.Active && field.Menu==Panel.Field,"start");
                var game=field.Game;
                Verify(game.Map.Layout.Id==District.RedSalt && lan.Map==game.Map.Layout.Id && game.Rules.Equals(lan.Rules) &&
                    game.Rules.Mode==(direct ? BattleMode.Holdout : BattleMode.TownControl) && game.Rules.Minutes==5 &&
                    game.Viewer==1 && game.Own.Faction==(direct ? Faction.FreeTowns : Faction.Union),
                    "setup did not match the host");
                Verify(!lan.Paused,"LAN inherited a local starting pause");
                if (host) field.Act(Action.Speed,4);
                if (direct)
                {
                    // Both seats see the same normal delivery and the guest's squad purchase.
                    int initial=game.Company.Serials[(int)Role.Line];
                    yield return Until(()=>game.Inbound.Deliveries>0,"opening delivery");
                    if (!host) Require(field.Order(BattleOrder.Recruit(Profile.Roster[(int)Role.Line],game.Own.Depot)).Error);
                    yield return Until(()=>game.Company.Serials[(int)Role.Line]>initial,"shared volunteer squad",90);
                    yield return Until(()=>field.Menu==Panel.Report,"final report",180);
                    Verify(game.Winner!=0 && lan.Active,"lost LAN before the report");
                    Debug.Log($"LAN {role} full battle {game.Ticks} ticks, winner {game.Winner}, hash {game.LanFingerprint():X8}");
                    Capture(role+"Report");
                    field.Act(Action.Main);
                    yield return Until(()=>field.Menu==Panel.Main,"leave report");
                    Verify(field.Setup.Equals(solo),"LAN replaced solo setup");
                    yield break;
                }

                var squad=OpeningLine(game,1);
                if (host)
                {
                    Require(field.Order(new(Request.Rally){Point=squad.Position}).Error);
                    field.Rig.Overview();
                }
                else
                {
                    field.Selection.Add(squad);
                    field.Issue(game.Towns[0].Center);
                }
                yield return Until(()=>game.Company.HasRally && Moved(squad) &&
                    game.Ticks>=60 && field.MatchSpeed==4,"shared orders");
                // A guest can clear the host's rally without changing either player's selection.
                if (!host) Require(field.Order(new(Request.ClearRally)).Error);
                yield return Until(()=>!game.Company.HasRally,"guest cleared the shared rally");
                Verify(field.Selection.Count==(host?0:1) && (host || field.First==squad),"selection leaked between players");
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
                if (!host) field.Act(Action.Pause);
                else
                {
                    yield return Until(()=>lan.VoteId!=0 || field.Paused,"guest pause request");
                    Verify(!field.Paused && lan.VoteYes==1 && lan.VoteNeeded==2,"guest stopped the clock alone");
                    Canvas.ForceUpdateCanvases();
                    int vote=lan.VoteId;
                    Verify(hud.HasPanelControl(Action.VoteNo,vote),"missing No button");
                    yield return Click(Mouse.current ?? InputSystem.AddDevice<Mouse>(),hud.ControlCenter(Action.VoteYes,vote));
                }
                yield return Until(()=>field.Paused && lan.VoteId==0,"agreed pause");
                int pausedAt=game.Ticks;
                for (int i=0;i<6;i++) yield return null;
                Verify(game.Ticks==pausedAt,"battle advanced during shared pause");
                Capture(role+"Field");
                if (host)
                {
                    yield return Until(()=>lan.VoteId!=0 || !field.Paused,"guest resume request");
                    Verify(field.Paused && game.Ticks==pausedAt,"guest resumed alone");
                    field.Act(Action.VoteYes,lan.VoteId);
                    var camera=SteadyField(field);
                    field.Act(Action.Menu);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var resume=hud.ControlCenter(Action.Back);
                    field.Act(Action.Options);
                    yield return null;
                    camera("LAN settings");
                    field.Act(Action.Back);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Verify(field.Menu==Panel.Pause && hud.ControlCenter(Action.Back)==resume,"local menu moved after settings");
                    yield return Until(()=>game.Ticks>pausedAt+20,"clock under local menu");
                    field.Act(Action.Back);
                    yield return null;
                    camera("Return to running LAN field");
                }
                else field.Act(Action.Pause);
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
                field.Act(Action.Lan);
                yield return null;
            }
        }
    }
}
#endif
