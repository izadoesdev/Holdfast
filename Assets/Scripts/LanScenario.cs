#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // Two independent players. Only discover and join this computer in
        // tests, even if a real game is advertised on the same network.
        static IEnumerator CheckLan(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,bool host)
        {
            var lan=field.Lan;
            string role=host?"Host":"Guest";
            Time.captureFramerate=20;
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

            void Capture(string name)
            {
                Canvas.ForceUpdateCanvases();
                Save(lens,target,"Lan"+name);
            }

            field.Act(Action.Lan);
            yield return null;
            Require(field.Menu==Panel.Lan && lan.Stage==LanStage.Browse ? null : "No LAN lobby");
            if (host) Capture("Browse");
            else
            {
                lan.Join("300.1.2.3");
                Require(lan.Stage==LanStage.Browse ? null : "Invalid address started a join");
            }

            for (int round=0;round<2;round++)
            {
                bool direct=round==1;
                if (host)
                {
                    hud.NavigateMenu(0);
                    Require(field.Menu==Panel.Setup ? null : "Could not configure host");
                    field.Act(Action.Faction,direct?1:0);
                    field.Act(Action.District,direct?1:0);
                    field.Act(Action.ChangeMode,(int)(direct?BattleMode.Holdout:BattleMode.TownControl));
                    field.Act(Action.Duration,5);
                    field.Act(Action.Deploy);
                    yield return null;
                    Debug.Log($"LAN host listening {lan.LocalAddress}, direct={direct}");
                    if (!direct) Capture("Waiting");
                    yield return Until(()=>lan.Stage==LanStage.Ready,"handshake");
                    if (!direct) Capture("Ready");
                    hud.NavigateMenu(0);
                }
                else
                {
                    yield return Until(()=>Array.IndexOf(lan.Found,"127.0.0.1")>=0,"discovery");
                    if (direct) lan.Join(lan.LocalAddress);
                    else
                    {
                        Capture("Found");
                        field.Act(Action.LanChoose,Array.IndexOf(lan.Found,"127.0.0.1"));
                    }
                }

                yield return Until(()=>lan.Active && field.Menu==Panel.Field,"start");
                var game=field.Game;
                Require(game.Map.Layout.Winter==direct && game.Rules.Towns!=direct && game.Rules.Minutes==5 && game.Rules.FreeTowns==direct ?
                    null : "LAN setup did not match the host");
                if (host)
                {
                    if (lan.Paused) field.Act(Action.Pause);
                    field.Act(Action.Speed,4);
                }
                if (direct)
                {
                    // The guest books a train after the opening truck has set out.
                    var train=Array.Find(DistrictAid.All,a=>a.Model=="Passenger");
                    yield return Until(()=>game.Inbound.BookingDelivery==2,"first dispatch");
                    if (!host) Require(field.Order(new BattleOrder(Request.BookAid,value:train.Id){Ticket=2}).Error);
                    yield return Until(()=>game.Company.BookedAid==train,"shared aid booking");
                    yield return Until(()=>game.Company.AidInTransit==train,"shared rail service",90);
                    yield return Until(()=>field.Menu==Panel.Report,"final report",180);
                    Require(game.Winner!=0 && lan.Active ? null : "Lost LAN before the report");
                    Debug.Log($"LAN {role} full battle {game.Ticks} ticks, winner {game.Winner}, hash {game.LanFingerprint():X8}");
                    Capture(role+"Report");
                    field.Act(Action.Main);
                    yield return Until(()=>field.Menu==Panel.Main,"leave report");
                    Require(!field.Setup.FreeTowns ? null : "LAN faction replaced solo setup");
                    yield break;
                }

                var squad=game.Groups[2];
                if (host)
                {
                    field.Act(Action.Study,(int)Tech.Tanks);
                    field.Rig.Overview();
                }
                else
                {
                    field.Selection.Add(squad);
                    field.Issue(game.Towns[0].Center);
                    field.Act(Action.AutoResearch);
                }
                yield return Until(()=>game.Company.AutoResearch && game.Company.StudyIndex(ResearchNode.For(Tech.Tanks))>=0 &&
                    squad.Issued>0 && game.Ticks>=60 && field.MatchSpeed==4,"shared orders");
                Require(field.Selection.Count==(host?0:1) ? null : "Selection leaked between players");
                if (!host) field.Act(Action.Pause);
                yield return Until(()=>field.Paused,"guest pause");
                int pausedAt=game.Ticks;
                for (int i=0;i<6;i++) yield return null;
                Require(game.Ticks==pausedAt ? null : "Battle advanced during shared pause");
                Capture(role+"Field");
                if (host)
                {
                    // The guest holds the clock until it has inspected its own view.
                    field.Act(Action.Menu);
                    yield return Until(()=>game.Ticks>pausedAt+20,"clock under local menu");
                    field.Act(Action.Back);
                }
                else field.Act(Action.Pause);
                yield return Until(()=>lan.Confirmed>=500,"shared clock");
                Debug.Log($"LAN {role} confirmed {lan.Confirmed} ticks with independent views and shared orders");
                if (!host)
                {
                    field.Act(Action.Main);
                    yield return Until(()=>field.Menu==Panel.Main,"guest leave");
                    field.Act(Action.Lan);
                }
                else
                {
                    yield return Until(()=>lan.Stage==LanStage.Failed && field.Menu==Panel.Lan,"disconnect");
                    Capture("Disconnected");
                    hud.NavigateMenu(0);
                }
                yield return null;
            }
        }
    }
}
#endif
