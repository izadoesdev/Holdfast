#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // redsalt -- -battle-play. Record a survey first, then render just the chosen
        // frames with e.g. -battle-clips Main:0-48,Field:72-168. Ends are exclusive.
        // -battle-map Foundry plays it there, -battle-size 1366x768 in a window of that size.
        sealed class BattlePlay
        {
            const int fps=24;
            readonly PlayerCheck probe;
            readonly District map=Enum.Parse<District>(Value("-battle-map") ?? nameof(District.RedSalt));
            readonly int seed=int.Parse(Value("-battle-seed") ?? "20970");
            readonly bool trace=Flag("-battle-trace");
            readonly List<(Panel page,int start,int end)> clips=new();
            readonly int[] frames=new int[Enum.GetValues(typeof(Panel)).Length];
            readonly HashSet<DeskUpdate> events=new();
            readonly HashSet<int> arrivals=new();
            readonly Vector2 rest;
            int lastSerial,lastTick=-1,recorded,owner;
            string plate;

            internal BattlePlay(PlayerCheck probe)
            {
                this.probe=probe;
                var side=(Value("-battle-size") ?? "1512x982").Split('x').Select(int.Parse).ToArray();
                target=CaptureBuffer(side[0],side[1]);
                rest=new Vector2(1010f/1512*side[0],365f/982*side[1]);
                if (Value("-battle-clips") is string ranges)
                    foreach (var range in ranges.Split(','))
                    {
                        var parts=range.Split(':','-');
                        var page=Enum.Parse<Panel>(parts[0]);
                        int start=int.Parse(parts[1]),end=int.Parse(parts[2]);
                        Require(start<end && !clips.Any(c=>c.page==page && start<c.end && c.start<end) ? null : "Invalid clip "+range);
                        clips.Add((page,start,end));
                    }
            }

            string Stamp() => $"BATTLE {field.Menu}:{frames[(int)field.Menu]} tick={game?.Ticks}";

            void Observe()
            {
                if (lastTick==game.Ticks) return;
                lastTick=game.Ticks;
                if (lastTick%1200==0)
                    Debug.Log($"{Stamp()} hash={game.StateHash():X16} fingerprint={game.LanFingerprint():X8}");
                var log=game.OwnDesk.Log;
                for (int i=0;i<log.Count && log[i].Serial>lastSerial;i++)
                {
                    var e=log[i];
                    events.Add(e.Kind);
                    Debug.Log($"{Stamp()} {e.Kind} #{e.Unit} {e.Text} at {e.Position}");
                }
                if (log.Count!=0) lastSerial=log[0].Serial;
                if (game.Towns[1].Owner!=owner)
                {
                    owner=game.Towns[1].Owner;
                    Debug.Log($"{Stamp()} {game.Towns[1].Name} owner={owner}");
                }
                foreach (var g in game.OwnGroups)
                    if (g.Ready && arrivals.Add(g.Id)) Debug.Log($"{Stamp()} arrived #{g.Id} {g.Role} at {g.Position}");
                for (int i=0;i<game.Shells.Count;i++)
                {
                    var s=game.Shells[i];
                    if (s.Burst && !s.Smoke && s.Explosion==lastTick+1)
                        Debug.Log($"{Stamp()} impact {s.Source} side={s.Side} at {s.Landing}");
                }
            }

            // Read the same camera and live HUD after posing, including the frames
            // spent in Click, PressKey and asynchronous loading. A load never shifts field cuts.
            IEnumerator Record()
            {
                for (;;)
                {
                    var page=field.Menu;
                    if (page==Panel.Field) Observe();
                    int frame=frames[(int)page]++;
                    bool take=clips.Count==0 && frame%(2*fps)==0;
                    foreach (var clip in clips)
                        if (clip.page==page && frame>=clip.start && frame<clip.end) { take=true; recorded++; }
                    if (!trace && (take || plate!=null))
                    {
                        string label=plate;
                        string name=$"Battle{page}_{frame:D5}";
                        pendingStill=()=>{
                            Save(name,jpg:true,quality:95);
                            if (label!=null)
                            {
                                string path=System.IO.Path.Combine(Application.dataPath,"../../");
                                System.IO.File.Copy(path+name+".jpg",path+"Battle"+label+".jpg",true);
                            }
                        };
                    }
                    plate=null;
                    yield return null;
                }
            }

            IEnumerator Aim(Vector2 to)
            {
                var from=mouse.position.ReadValue();
                for (int i=1;i<=9;i++)
                {
                    yield return PointFor(Vector2.Lerp(from,to,Mathf.SmoothStep(0,1,i/9f)));
                }
            }

            IEnumerator Tap(Action action,int id=0,bool shift=false)
            {
                // The squad cards open while the pointer rests on Units.
                if (action==Action.Group && !hud.HasPanelControl(action,id)) yield return HoverUnits();
                yield return Aim(hud.ControlCenter(action,id));
                var at=hud.ControlCenter(action,id);
                var hit=hud.Hit(at,out _);
                Require(hit==(action,id)?null:$"{Stamp()} expected {action} {id} at {at}, got {hit}");
                Debug.Log($"{Stamp()} click {action} {id} shift={shift}");
                yield return Click(at,shift,pressPoint:()=>hud.ControlCenter(action,id));
            }

            IEnumerator Photo(string name)
            {
                yield return Aim(rest);
                yield return Frames(9);
                plate=name;
                yield return Frames(2);
            }

            IEnumerator MapKey()
            {
                yield return OrderShortcut(Action.Chart);
                yield return Frames(8);
            }

            IEnumerator Send(Vector2 at,Key modifier=Key.None)
            {
                yield return Aim(at);
                if (modifier!=Key.None) InputSystem.QueueStateEvent(keyboard,new KeyboardState(modifier));
                yield return null;
                var hit=hud.Hit(at,out _);
                Debug.Log($"{Stamp()} {modifier}+right {hit} at {at} ground={hud.ToMap(at)}");
                PressRight(at);
                yield return null;
                yield return PointFor(at);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                yield return Frames(10);
            }

            IEnumerator TownOrder(int id)
            {
                yield return MapKey();
                Require(hud.ExpandedMap?null:"Map key missed");
                var mark=hud.ControlCenter(Action.TownLabel,id);
                Require(hud.Hit(mark,out _)==(Action.TownLabel,id)?null:"Town covered "+id);
                yield return Send(mark,Key.LeftShift);
                if (hud.ExpandedMap) yield return MapKey();
                yield return Aim(rest);
            }

            IEnumerator Until(int second)
            {
                while (game.Seconds<second && game.Winner==0)
                {
                    Require(field.Menu==Panel.Field && !field.Paused?null:$"{Stamp()} play interrupted");
                    yield return null;
                }
            }

            IEnumerator Buy(Role role,int tab)
            {
                yield return Tap(Action.Tab,tab);
                int queued=game.Own.Queue.Count;
                yield return Tap(Action.Buy,(int)role);
                Require(game.Own.Queue.Count==queued+1 ? null : $"{Stamp()} {role} did not queue, {game.Supplies} supplies, {game.Personnel} people");
                yield return Tap(Action.Tab,tab);
                yield return Aim(rest);
            }

            Group Unit(Role role) => game.OwnGroups.FirstOrDefault(g=>g.Role==role && g.Ready && g.ReportedAt>=0);

            IEnumerator Select(Role role,string label)
            {
                int limit=game.Ticks+20*Production.TicksPerSecond;
                while (Unit(role)==null && game.Ticks<limit && game.Winner==0) yield return null;
                var unit=Unit(role);
                Require(unit!=null?null:$"{Stamp()} no report from {role}");
                yield return Tap(Action.Group,unit.Id);
                Require(field.First==unit?null:"Selection missed "+label);
                yield return OrderShortcut(Action.Frame);
                yield return Frames(fps);
                yield return Photo(label);
            }

            internal IEnumerator Run()
            {
                Time.captureFramerate=fps;
                SetupCapture(target);
                Point(rest);
                while (field.CampWaits) yield return null;
                yield return Frames(8);
                var recording=probe.StartCoroutine(Record());
                Debug.Log($"BATTLE seed={seed} fps={fps}");
                yield return Frames(2*fps);
                yield return KeyConflict();
                yield return SetUp();
                yield return Play();
                yield return Until(301);
                Require(game.Winner!=0 && field.Menu==Panel.Report?null:"Battle did not reach the report");
                yield return Frames(6*fps);
                probe.StopCoroutine(recording);
                Require(recorded==clips.Sum(c=>c.end-c.start)?null:$"Incomplete clips, {recorded} frames");
                Debug.Log($"{Stamp()} winner={game.Winner} hash={game.StateHash():X16} fingerprint={game.LanFingerprint():X8} " +
                    $"clips={recorded} events={string.Join(",",events)}");
            }

            IEnumerator KeyConflict()
            {
                yield return Tap(Action.Options);
                yield return Tap(Action.SettingsPage,Array.FindIndex(field.Prefs.Pages,p=>p.rows==field.Prefs.Controls));
                yield return Tap(Action.EditKeys);
                yield return Tap(Action.BindKey,BattleKeys.Index(Action.ForceTarget));
                yield return OrderShortcut(Action.FieldPick,(int)FieldOp.Smoke);
                yield return Photo("Conflict");
                Require(hud.HasPanelControl(Action.SwapKeys,0)?null:"Focus and Smoke did not offer a swap");
                for (int i=0;i<5 && field.Menu!=Panel.Main;i++) yield return Escape();
                Require(field.Menu==Panel.Main?null:"Could not close Controls");
            }

            IEnumerator SetUp()
            {
                yield return Tap(Action.Setup);
                yield return Tap(Action.ChooseFaction,(int)Faction.Frontier);
                yield return Tap(Action.District,(int)map);
                while (field.CampWaits) yield return null;
                yield return Tap(Action.ChangeMode,(int)BattleMode.Breakthrough);
                yield return Tap(Action.ChooseOpponent,(int)Faction.Union);
                yield return Tap(Action.Duration,5);
                yield return Tap(Action.Stock,1000);
                yield return Tap(Action.Rival,(int)Difficulty.Regular);
                yield return Frames(fps);
                FieldGame.ReplaySeed=seed;
                yield return Tap(Action.Deploy);
                while (field.Menu==Panel.Loading) yield return null;
                FieldGame.ReplaySeed=null;
                Require(field.Menu==Panel.Field && game.Map.Layout.Id==map &&
                    game.Rules.Mode==BattleMode.Breakthrough && game.Rules.Minutes==5 && game.Rules.Rival==Difficulty.Regular &&
                    game.Rules.Supplies==1000 && game.Own.Faction==Faction.Frontier && game.Foe.Faction==Faction.Union
                    ? null : map+" setup did not reach the field with the requested armies and rules");
            }

            // Every order at its second of the battle.
            IEnumerator Play()
            {
                yield return Until(2);
                yield return Tap(Action.Group,0);
                yield return Photo("Squad");
                yield return Tap(Action.Group,1,true);
                yield return Tap(Action.Group,3,true);
                Require(field.Selection.Count==3?null:"Could not select three squads");
                yield return Photo("Group");
                yield return TownOrder(1);
                Require(field.Selection.All(g=>g.Issued>0)?null:"Opening town order missed a squad");
                yield return OrderShortcut(Action.Frame);
                yield return Until(16);
                yield return Buy(Role.Mortar,2);
                yield return Buy(Role.Tank,3);
                yield return Until(23);
                yield return Tap(Action.Group,0);
                yield return OrderShortcut(Action.Frame);
                yield return Aim(rest);
                yield return Until(43);
                yield return Select(Role.Hauler,"Truck");
                yield return TownOrder(game.Towns.Count-1);
                yield return Until(55);
                yield return OrderShortcut(Action.Frame);
                yield return Until(62);
                yield return Buy(Role.Drone,2);
                yield return Until(72);
                yield return Select(Role.Mortar,"Mortar");
                yield return MapKey();
                var market=game.Towns[1].Center;
                var targetPoint=game.OwnDesk.Contacts.Values.Where(c=>game.OwnDesk.IsContact(c,game.Ticks))
                    .OrderBy(c=>(c.Position-market).sqrMagnitude).Select(c=>c.Position).FirstOrDefault();
                if (targetPoint!=default)
                {
                    var at=hud.ChartPixel(targetPoint);
                    yield return OrderShortcut(Action.ForceTarget);
                    yield return Aim(at);
                    yield return Click(at);
                }
                if (!hud.ExpandedMap) yield return MapKey();
                yield return Tap(Action.TownLabel,1);
                yield return Aim(rest);
                yield return Until(87);
                yield return Select(Role.Tank,"Tank");
                yield return TownOrder(1);
                yield return Until(105);
                yield return Select(Role.Drone,"Drone");
                yield return Until(112);
                var advance=game.OwnGroups.Where(g=>g.Role==Role.Line && g.Ready && !g.Disabled).Take(2).ToArray();
                for (int i=0;i<advance.Length;i++) yield return Tap(Action.Group,advance[i].Id,i!=0);
                if (advance.Length>0) yield return TownOrder(game.Towns.Count-1);
                yield return Until(122);
                if (Unit(Role.Tank) is Group tank) yield return Tap(Action.Group,tank.Id);
                yield return OrderShortcut(Action.Frame);
                yield return Aim(rest);
                yield return Until(145);
                if (field.First?.Role==Role.Tank) yield return TownOrder(game.Towns.Count-1);
                for (int t=150;game.Winner==0 && t<290;t+=12)
                {
                    yield return Until(t);
                    if (game.Winner!=0) break;
                    var unit=Unit(Role.Tank) ?? Unit(Role.Line);
                    if (unit==null) break;
                    if (field.First!=unit) yield return Tap(Action.Group,unit.Id);
                    yield return OrderShortcut(Action.Frame);
                    yield return Aim(rest);
                }
            }
        }
    }
}
#endif
