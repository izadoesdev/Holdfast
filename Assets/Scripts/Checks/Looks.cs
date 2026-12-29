#if SILTLINE_CHECKS && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // What verification looks at and measures, beside the films of the owners.
    public sealed partial class PlayerCheck
    {
        sealed partial class Film
        {
            // loads=3         no film: the next battle on the same land with the same armies, so many times, through the page the player waits on and with
            //                 nothing drawn meanwhile. How long until the field is there and the longest pictures on the way.
            //                 loads=3,change goes to the other land and back again each time
            IEnumerator Loads(string[] wish)
            {
                int rounds=int.Parse(wish[0]);
                bool change=wish.Length>1 && wish[1]=="change";
                Debug.Log($"LOAD {name}: the first battle stood {Time.realtimeSinceStartupAsDouble:F1} s after the start");
                for (int round=1;round<=rounds*(change ? 2 : 1);round++)
                {
                    var land=change && round%2==1 ? map==District.RedSalt ? District.Foundry : District.RedSalt : map;
                    yield return ActFor(Action.Setup);
                    field.Act(Action.District,(int)land);
                    field.Act(Action.ChangeMode,(int)BattleMode.TownControl);
                    yield return null;
                    bool drew=lens.enabled;
                    lens.enabled=false;
                    int swept=GC.CollectionCount(0);
                    double from=Time.realtimeSinceStartupAsDouble,last=from;
                    field.Act(Action.Deploy);
                    var waits=new List<(double ms,int at)>();
                    while (field.Menu==Panel.Loading)
                    {
                        yield return null;
                        double now=Time.realtimeSinceStartupAsDouble;
                        waits.Add(((now-last)*1000,waits.Count));
                        last=now;
                    }
                    lens.enabled=drew;
                    Debug.Log($"LOAD {name} {round} {game.Map.Layout.Id}: {last-from:F2} s in {waits.Count} pictures, the longest "+
                        string.Join(", ",waits.OrderByDescending(w => w.ms).Take(6).Select(w => $"{w.ms:F0} ms ({w.at})"))+
                        $", {waits.Count(w => w.ms>50)} over 50 ms, {GC.CollectionCount(0)-swept} sweeps; textures {Texture.currentTextureMemory/1048576f:F0} MB, "+
                        $"graphics {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver()/1048576f:F0} MB, engine {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()/1048576f:F0} MB");
                    for (int i=0;i<40;i++) yield return null;
                }
            }

            // opening=Conquest[,<army>]   a battle as the player first sees it, with the interface, before a tick has passed: at the span it opens at,
            // at 42 m, and after the key that frames the first trip. Once at the film's size and once in a small window.
            IEnumerator Opening(string[] wish)
            {
                yield return ActFor(Action.Setup);
                field.Act(Action.District,(int)map);
                field.Act(Action.ChangeMode,(int)Enum.Parse<BattleMode>(wish[0]));
                if (wish.Length>1) field.Act(Action.ChooseFaction,(int)Enum.Parse<Faction>(wish[1]));
                yield return null;
                field.Act(Action.Deploy);
                while (field.Menu==Panel.Loading) yield return null;
                if (!field.Paused) field.Act(Action.Pause);
                while (hud.Veiled) yield return null;
                var (focus,wide)=(rig.Focus,rig.Span);
                Debug.Log($"VIEW {name}: {game.Rules.Mode} opens over {wide:F1} m at {focus}, tick {game.Ticks}");
                var small=CaptureBuffer(844,390);
                foreach (var (buffer,size) in new[]{ (picture,""),(small,"Small") })
                {
                    CaptureTarget(buffer);
                    yield return PlayerCheck.Settle(focus,wide);
                    yield return Frames(6);
                    yield return SettleSurvey();
                    yield return SavePosed(name+size+"Opens",buffer,!ask.ContainsKey("png"),null);
                    yield return PlayerCheck.Settle(focus,42);
                    yield return SettleSurvey();
                    yield return SavePosed(name+size+"Close",buffer,!ask.ContainsKey("png"),null);
                    yield return PlayerCheck.Settle(focus,wide);
                    yield return OrderShortcut(Action.Frame);
                    yield return Frames(90,() => !rig.Gliding);
                    yield return SettleSurvey();
                    yield return SavePosed(name+size+"Trip",buffer,!ask.ContainsKey("png"),null);
                }
                CaptureTarget(picture);
                small.Release();
                Destroy(small);
            }

            // faces=3,1.1     the twelve faces of the chosen army side by side, looking at the camera: so many to a picture at that span, then the whole line
            IEnumerator Faces(string[] wish)
            {
                int each=int.Parse(wish[0]);
                float close=Number(wish[1]),wide=span;
                var front=-rig.North;
                at=Plot(at,9);
                var men=new Person[FieldView.Individual.Faces];
                for (int n=0;n<24 && men.Contains(null);n++)
                    foreach (var p in Squad(Role.Line,at+front*(60+n%4*8)+rig.Right*(n/4*8-16),front).People)
                        men[FieldView.Individual.Head(p.Key,game.Company.Faction)]??=p;
                Require(men.Contains(null) ? $"{name} found no man with face {Array.IndexOf(men,null)}" : null);
                Vector2 Spot(float i) => at+rig.Right*((i-(men.Length-1)*.5f)*.62f);
                for (int i=0;i<men.Length;i++) { men[i].Team.HoldFire=true; men[i].ReplayAt(Spot(i),front); }
                game.Tick();
                yield return Ready(at,Mathf.Max(wide,10));
                yield return FindFeet(() => at,() => { foreach (var p in men) p.FaceWatch(front); });
                field.Act(Action.Pause);
                for (int k=0;k<men.Length;k+=each)
                {
                    span=close;
                    var middle=Spot(k+(each-1)*.5f);
                    void Look() => Aim(middle,game.Map.Elevation(middle)+1.62f);
                    Look();
                    yield return Frames(6);
                    yield return Shoot($"{name}{k:00}",Look);
                }
                span=wide;
                Aim(at);
                yield return Frames(6);
                yield return Shoot(name+"Line",() => Aim(at));
                field.Act(Action.Pause);
                Debug.Log($"VIEW {name}: {game.Company.Faction}, faces 0 to {men.Length-1} from left to right");
            }

            // limp=20,BlackHawk  a helicopter at cruising speed loses one engine a second and a half into the film and goes on with the other
            IEnumerator Limping(string[] wish)
            {
                var force=game.Company;
                var center=game.FindSite(force,Works.Helipad,force.Yard,0);
                Require(center.HasValue ? null : name+" has no room for a helipad");
                var pad=center.Value;
                var job=new Assignment { Type=Works.Helipad,Side=force.Side,Start=pad,End=pad };
                game.Map.ClearGrowth(job,game.Ticks);
                game.Complete(job);
                var craft=game.StageCheck(1,wish.Length>1 ? Enum.Parse<Role>(wish[1]) : Role.BlackHawk,pad);
                var pilot=airborneSubject=craft.Leader;
                var outbound=(game.Map.Size.Center-pad).normalized;
                pilot.ReplayFace(outbound);
                craft.HoldFire=true;
                game.Tick();
                Require(pilot.Accept(game.Map,pad+outbound*400,pilot.LastOrder+1) ? null : name+" refused flight");
                bool Fast() => pilot.Velocity.magnitude>=craft.Vehicle.Speed*.9f;
                Require(Pass(90,Fast) ? null : $"{name} only reached {pilot.Velocity.magnitude:F1} m/s");
                yield return Ready(pilot.Position);
                yield return FindFeet(() => Drawn(pilot));
                int frame=0,down=0;
                yield return Roll(name,Number(wish[0]),() => Drawn(pilot),() =>
                {
                    if (frame==45)
                    {
                        // Into the engine deck behind the mast, from the camera's side.
                        var mark=pilot.Position.World(pilot.Flight.Level+2.6f)-pilot.Facing.World(0)*1.2f;
                        pilot.Wound(false,game.Ticks,Mathf.CeilToInt(craft.Durability*.5f)-pilot.Injuries,
                            source:new HitSource(null,Weapon.Rifle,mark-rig.North.World(0)*40-Vector3.up*20,mark));
                        Require(!pilot.Flight.Falling && pilot.Engines==craft.Vehicle.Airframe.Engines-1 ? null : $"{name}: {pilot.Engines} engines, falling {pilot.Flight.Falling}");
                    }
                    if (frame++%30==0)
                        Debug.Log($"VIEW {name} {frame/30} s: {pilot.Velocity.magnitude:F1} m/s, {pilot.Flight.Height:F1} m up, engines {pilot.Engines}, limps {pilot.Limps}, "+
                            $"{Vector2.Distance(pilot.Position,pad):F0} m from its pad, {(pilot.Mobile ? "crew alive" : "lost")}");
                    if (!pilot.Airborne) down++;
                },done:() => down>90);
                Debug.Log($"VIEW {name}: {craft.Vehicle.Build}, {(pilot.Airborne ? "still in the air" : "on the ground")} after {frame/30f:F1} s at {pilot.Position}, {pilot.Injuries} of {craft.Durability} hits");
            }

            // mines           the five fields engineers can lay, side by side: the first man on his way into the ring, at his work and on his way out,
            //                 all five once they are laid, and one of the enemy's they have found
            IEnumerator Mining(string[] wish)
            {
                var kinds=new[]{ FieldOp.AP,FieldOp.AT,FieldOp.IED,FieldOp.Alarm,FieldOp.Decoy };
                float wide=span;
                at=Plot(at,16);
                game.Company.Supplies=2000;
                Vector2 Spot(int i) => at+rig.Right*((i-2)*11)+rig.North*(i%2*6-3);
                var crews=kinds.Select((_,i) => Squad(Role.Engineer,Spot(i)-rig.North*9,rig.North)).ToArray();
                game.Tick();
                for (int i=0;i<kinds.Length;i++)
                    Require(game.Mines.Order(game.Groups[crews[i].Id],kinds[i],Spot(i),true) is string no ? $"{name} {kinds[i]}: {no}" : null);
                field.Act(Action.Group,crews[0].Id);
                IEnumerator Look(string file,Vector2 middle,float close)
                {
                    span=close;
                    yield return Ready(middle);
                    yield return FindFeet(() => middle);
                    yield return Shoot(name+file,() => Aim(middle));
                }
                var first=game.Mines.All.OrderBy(f => (f.Point-Spot(0)).sqrMagnitude).First();
                var layer=default(Person);
                float Off() => layer==null ? 99 : Vector2.Distance(layer.Position,first.Point);
                void Tell(string when) => Debug.Log($"VIEW {name} {when}: {game.Ticks*Skirmish.Step:F1} s, he is {Off():F1} m from the middle, {layer?.Duty} {layer?.Stance}, {first.Completed:F2} done, armed {first.Armed}");
                Require(Pass(20,() => (layer=first.Hand)!=null && layer.Velocity.sqrMagnitude>.2f && Off()<Skirmish.Minefields.Radius+3) ? null : $"{name}: nobody walked in, {Off():F1} m");
                Tell("Way");
                yield return Look("Way",Spot(0),14);
                Require(Pass(20,() => first.InHand && layer.Stance!=Stance.Stand) ? null : name+": nobody began to work");
                Pass(6);
                Tell("Work");
                yield return Look("Work",Spot(0),14);
                float inside=Off();
                Require(Pass(240,() => first.Completed>=.999f && Off()>inside+.7f || first.Armed) ? null : name+": the first field was never laid");
                Tell("Out");
                yield return Look("Out",Spot(0),14);
                Require(Pass(240,() => game.Mines.All.All(f => f.Armed)) ? null : name+": a field was never finished");
                Debug.Log($"VIEW {name}: {game.Mines.All.Count} fields laid after {game.Ticks*Skirmish.Step:F0} s");
                yield return Look("Laid",at,wide);
                yield return Look("Near",Spot(0),14);
                var theirs=Spot(2)+rig.North*14;
                game.Mines.All.Add(new Skirmish.Minefield { Id=99,Side=2,Point=theirs,Kind=FieldOp.AP,Known=2,Friends=2,Armed=true });
                Require(Pass(20,() => game.Own.MarkedFields.Any(f => f.Side==2)) ? null : name+": nobody found the enemy's field");
                yield return Look("Theirs",theirs,wide*.6f);
            }

            // struck=Tank,Mortar,Drone   our own rounds on one thing, one every four seconds, to see with what dust and pieces it answers. With sound.
            //                 Things: Tank, Wreck (burnt out), Sandbags, Wire, TankTraps, Barrier, Roadblock, Observation, Camouflage, Helipad, MGNest, Bunker,
            //                 Ruin, House (enemies hold the nearest one, its roof stays on), Tree (the nearest one), Ground (nothing). Rounds: Mortar, Howitzer
            //                 and Drone come down on it, Beside is a mortar bomb three and a half metres in front of it, Grenade is thrown at it from the
            //                 street, Shell and Gun are a tank and a gun team forty metres off that fire at one of theirs in or behind it. Mine: a carrier
            //                 drives over a mine. 2s: that long between two rounds. All: every burst is drawn, seen by the company or not.
            //                 repair: engineers then mend what the mine broke and the same carrier drives on. The pictures are called a and b.
            //                 across: it drives from right to left, with the side that breaks towards the camera.
            //                 retaken: a squad secures the lost pad again, called a and b too
            //                 ForwardBase, Depot, Outpost, Clinic, Relay: one of theirs. stay10: that many seconds of film after the last round
            //                 carrier: one of our infantry carriers stands beside it
            IEnumerator Struck(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                string thing=wish[0];
                bool all=wish.Contains("All"), camp=thing is "ForwardBase" or "Depot" or "Outpost" or "Clinic" or "Relay";
                var pause=Array.Find(wish,w => char.IsDigit(w[0]));
                var stay=Array.Find(wish,w => w.StartsWith("stay",StringComparison.Ordinal));
                int apart=pause!=null ? Mathf.RoundToInt(Number(pause[..^1])*beat) : 4*beat;
                bool repair=wish.Contains("repair"), retaken=wish.Contains("retaken");
                var rounds=wish.Skip(1).Where(w => w is not ("All" or "repair" or "across" or "retaken" or "carrier") && w!=pause && w!=stay).ToArray();
                Person hull=null;
                Structure house=null;
                Section held=null;
                if (thing is "Ruin" or "House")
                {
                    house=game.Structures.Where(b => b.Integrity==1 && !b.Collapsed && b.Holdable && b.Service==null && b.Side==0 && (thing=="Ruin" || b.TwoStorey))
                        .OrderBy(b => (b.Center-at).sqrMagnitude).First();
                    at=house.Center;
                }
                else if (thing=="Tree")
                    at=game.Map.Layout.props.Where(p => Battlefield.Tree(p.model) && game.Map.ClearPlot(p.Point-rig.North*5,2)).OrderBy(p => (p.Point-at).sqrMagnitude).First().Point;
                else at=Plot(at,thing=="Helipad" ? 16 : camp ? Blueprint.Of(Enum.Parse<Works>(thing)).Radius : 9);
                if (thing is "Tank" or "Wreck") hull=Hull(Role.Tank,at,rig.Right);
                else if (thing is "MGNest" or "Bunker" or "Helipad")
                {
                    // A nest is theirs, with a gun team in it. Its gun looks down the street.
                    game.Complete(new Assignment { Type=Enum.Parse<Works>(thing),Side=thing=="Helipad" ? 1 : -1,Start=at,End=at,Yaw=rig.Bearing+205 });
                    if (thing!="Helipad") house=game.Structures.OrderBy(b => (b.Center-at).sqrMagnitude).First();
                }
                else if (camp) game.Complete(new Assignment { Type=Enum.Parse<Works>(thing),Side=-1,Start=at,End=at,Yaw=rig.Bearing+205 });
                else if (thing is "Roadblock" or "Observation" or "Camouflage")
                    game.Deployed.All.Add(new FieldEquipment { Kind=Enum.Parse<FieldOp>(thing),At=at,Front=rig.North,Side=1,Done=1,Ready=true });
                else if (house==null && thing is not ("Ground" or "Tree")) game.Map.Fence(Enum.Parse<Works>(thing),at-rig.Right*6,at+rig.Right*6);
                if (wish.Contains("carrier"))
                {
                    float beside=(camp ? Blueprint.Of(Enum.Parse<Works>(thing)).Radius : 6)+4;
                    foreach (var p in Hull(Role.IFV,Clear(game.Map,at+rig.Right*beside,q => (q-at).magnitude>beside-1 && game.Map.ClearPlot(q,4)),-rig.Right).Team.People) p.Injuries=-1000;
                }
                // Two squads of ours look on from the sides, so that the company sees what happens. Nothing hurts them.
                foreach (var way in new[]{ rig.Right,-rig.Right })
                {
                    var eyes=game.StageCheck(1,Role.Line,Clear(game.Map,at+way*42,q => (q-at).sqrMagnitude>34*34 && game.Map.ClearPlot(q,2)));
                    eyes.HoldFire=true;
                    foreach (var p in eyes.People) p.Injuries=-1000;
                }
                if (thing=="Tank") foreach (var p in hull.Team.People) p.Injuries=-1000;
                if (thing is "House" or "MGNest" or "Bunker")
                {
                    held=game.StageCheck(-1,thing=="House" ? Role.Line : Role.Guard,house.Door);
                    game.ReplayHold(held,house);
                    Pass(90,() => held.People.Count(p => p.AtPost)>=Mathf.Min(house.Capacity,held.People.Length));
                    if (house.Inside==0)
                        Debug.Log($"VIEW {name}: {held.Accepted.Kind}, "+string.Join("; ",held.People.Select(p => $"{p.Position-house.Center} {p.Duty} {p.Stance} post {p.Post} inside {p.Inside}")));
                    Require(house.Inside>0 ? null : $"{name}: nobody got into {house.Name}");
                }
                // The street side is the one the camera sees.
                var street=(Quaternion.Euler(0,0,25)*-rig.North).normalized;
                Vector2 front=street;
                Person thrower=null,gun=null,belt=null;
                var shooters=new List<Section>();
                if (rounds.Contains("Grenade"))
                {
                    float near=(house?.Half.magnitude ?? 1)+11;
                    thrower=Squad(Role.Line,Clear(game.Map,at+front*near,q => game.Map.ClearPlot(q,1.5f)),-front).Leader;
                    foreach (var p in thrower.Team.People) p.Injuries=-1000;
                }
                // Somebody has to be there to fire at. They lie behind the wall, or one stands behind the tree.
                if ((rounds.Contains("Shell") || rounds.Contains("Gun")) && house==null)
                    held=thing=="Tree" ? game.StageCheck(-1,Role.Line,at-front*1.2f) : Defenders(game,Role.Line,at-front*1.4f,Vector2.Perpendicular(front),front);
                if (held!=null)
                {
                    held.HoldFire=true;
                    foreach (var p in held.People) p.Injuries=-1000;
                }
                foreach (var kind in new[]{ "Shell","Gun" })
                {
                    if (!rounds.Contains(kind)) continue;
                    // The gun team lies beside the tank, not under it.
                    var stand=Clear(game.Map,at+front*42+Vector2.Perpendicular(front)*(kind=="Shell" ? 0 : 12),q => game.Map.ClearPlot(q,5) && (gun==null || Vector2.Angle(q-at,gun.Position-at)>10) &&
                        game.Map.ClearView(q,2,at+(q-at).normalized*((house?.Half.magnitude ?? 1)+1),.8f));
                    if (kind=="Shell") gun=Hull(Role.Tank,stand,(at-stand).normalized);
                    else
                    {
                        belt=Squad(Role.Guard,stand,(at-stand).normalized).People.OrderByDescending(p => p.Gunner).First();
                        // Nobody of his own before the muzzle, the rules hold the round back then.
                        foreach (var p in belt.Team.People) if (p!=belt) p.ReplayAbsent();
                    }
                    shooters.Add((kind=="Shell" ? gun : belt).Team);
                    foreach (var p in shooters[^1].People) p.Injuries=-1000;
                    shooters[^1].HoldFire=true;
                }
                Person driver=null;
                var road=wish.Contains("across") ? -rig.Right : rig.North;
                if (rounds.Contains("Mine"))
                {
                    driver=Hull(Role.IFV,at-road*15,road);
                    game.Mines.All.Add(new Skirmish.Minefield { Id=99,Side=-1,Point=at,Kind=FieldOp.AT,Armed=true });
                    // The rules only step through the fields once one has been laid.
                    typeof(Skirmish.Minefields).GetField("last",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.SetValue(game.Mines,99);
                }
                game.Tick();
                if (thing=="Wreck")
                {
                    hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                    (hull.ImpactWeapon,hull.ImpactDirection)=(Weapon.Launcher,-rig.North);
                    // Its paint burns for a minute, and after seventy-five seconds it is cleared away.
                    Pass(FieldEffects.BurnSeconds+5);
                }
                if (thing=="Ruin")
                {
                    house.Integrity=0;
                    Pass(25);
                    Require(house.Collapsed ? null : $"{name}: {house.Name} never fell");
                }
                yield return Settle(at,span);
                int flight=Skirmish.BatteryFlightTicks(Role.Mortar,120), first=game.Ticks+beat, sent=0, told=0;
                int Due(int k) => first+k*apart;
                // On a pad they come down all over the mat, one near the other now and then.
                Vector2 Mark(int k) => rounds[k]=="Beside" ? at-rig.North*3.5f :
                    thing=="Helipad" && k>0 ? at+(Vector2)(Quaternion.Euler(0,0,k*137.5f)*rig.Right)*(1.5f+1.6f*(k%3)) : at;
                var tube=at-rig.North*120;
                int dropped=0;
                // The rules credit a crew one tick after the launch, and these have none. So each joins when it is already on its way.
                void Drop()
                {
                    for (;dropped<rounds.Length && game.Ticks>=Due(dropped)-flight+2;dropped++) Fly(dropped);
                }
                void Fly(int k)
                {
                    if (rounds[k] is not ("Mortar" or "Howitzer" or "Beside")) return;
                    var shell=new Shell(tube.World(game.Map.Elevation(tube)+1),game.ShellLanding(Mark(k),out _,launch:true),1,Due(k)-flight,flight,false,false,false,
                        ++game.nextAudioId,source:rounds[k]=="Howitzer" ? Role.Sokol : Role.Mortar);
                    game.shells.Add(shell);
                    game.Picture(-1)?.Shells.Add(shell);
                    game.inbound.Add((game.shells.Count-1,null,null,null));
                }
                Drop();
                field.Act(Action.Pause);
                using var pace=new FilmPace();
                // A grenade burns for five seconds, and a carrier has a way to go.
                int frames=30+rounds.Length*apart*30/beat+(rounds.Contains("Grenade") || rounds.Contains("Mine") ? 240 : stay!=null ? Mathf.RoundToInt(30*Number(stay[4..])) : 60), until=0, fired=0;
                Person Aimed() => held?.People.Where(p => p.Health!=Condition.Dead && (house==null || p.Inside)).OrderBy(p => (p.Position-at).sqrMagnitude).FirstOrDefault();
                int blocked=0;
                void Fire(Person who,Person whom)
                {
                    // He loads for what he aims at, an explosive round against men.
                    who.Acquire(whom,game.Ticks);
                    var shot=game.Shoot(who,whom,Vector2.Distance(who.Position,whom.Position));
                    if (shot.Side!=0 && shot.Weapon==Weapon.Cannon)
                        Debug.Log($"VIEW {name}: {who.Team.Vehicle.Build} fired {(who.LastBlast ? "an explosive" : "an armour piercing")} round");
                    if (shot.Side==0 && blocked++==0)
                        Debug.Log($"VIEW {name}: {who.Team.Role} at {who.Position-at} could not fire at {whom.Position-at}, {whom.Stance}, {(whom.Inside ? "inside" : "outside")}, {who.Ammo} rounds left");
                }
                for (int i=0;i<frames;i++)
                {
                    Drop();
                    for (;sent<rounds.Length && game.Ticks>=Due(sent)-1;sent++)
                        switch (rounds[sent])
                        {
                            case "Drone":
                                game.AirBurst(game.Own,at,default,Role.Drone);
                                // The picture is already through this tick, so it gets the burst with the next one.
                                var burst=game.shells[^1];
                                game.shells[^1]=new Shell(burst.Muzzle,burst.Landing,burst.Side,burst.Tick+1,0,false,burst.Burst,false,burst.AudioId,source:burst.Source);
                                break;
                            case "Grenade":
                                var inside=held?.People.Where(p => p.Mobile).OrderBy(p => (p.Position-thrower.Position).sqrMagnitude).FirstOrDefault();
                                game.WatchGrenade(thrower,inside ?? thrower,inside?.Position ?? at,true);
                                break;
                            case "Shell":
                                Require(Aimed()!=null ? null : $"{name}: nobody is left to fire at");
                                Fire(gun,Aimed());
                                break;
                            case "Gun": until=game.Ticks+beat*2; break;
                            case "Mine":
                                Require(driver.Accept(game.Map,at+road*17,driver.LastOrder+1) ? null : name+" refused to drive");
                                break;
                            case "Mortar": case "Howitzer": case "Beside": break;
                            default: Require($"{name}: no round is called {rounds[sent]}"); break;
                        }
                    // Ten rounds a second for two seconds.
                    if (game.Ticks<until && game.Ticks>=fired+2 && Aimed() is { } mark) { fired=game.Ticks; Fire(belt,mark); }
                    field.View.RevealEnemies=all;
                    Aim(at);
                    yield return null;
                    if (told<sent && game.Ticks>Due(told)+beat*3)
                        Debug.Log($"VIEW {name}: {rounds[told]} {++told} on {thing} at {i/30f-3:F1} s"+
                            (hull!=null ? $", hull {(hull.Mobile ? "runs" : "is lost")}, {hull.Injuries} hurt" : "")+
                            (house!=null ? $", house {house.Integrity:P0}, {house.FractureCount} holes or cracks, {(house.Fire!=null ? "on fire" : "no fire")}" : "")+
                            (thing is "Sandbags" or "Wire" or "TankTraps" ? $", {game.Map.RemovedDefences.Count} stretches gone" : "")+
                            (game.Picture(1).Breaks.Count>0 ? $", {game.Picture(1).Breaks.Count} works broken" : "")+
                            (blocked>0 ? $", {blocked} rounds not fired" : "")+
                            (shooters.Count>0 ? $", {game.AllShots.Count(s => s.Side==1 && s.Tick>=first)} rounds fired, {game.AllShots.Count(s => s.Side==1 && s.Tick>=first && s.Weapon==Weapon.Cannon)} from the main gun" : ""));
                    yield return Shoot($"{name}{(repair || retaken ? "a" : "")}{i:000}");
                }
                field.View.RevealEnemies=false;
                if (repair) yield return Mending(driver);
                if (retaken) yield return Retaking(game.Own.Sites.OrderBy(s => (s.Position-at).sqrMagnitude).First());
            }

            // overrun=Depot   an enemy squad takes that site of ours in the first take, and in the second a squad of ours takes it back.
            //                 Another squad looks on from afar. Nobody fires. hit: a mortar bomb comes down on it before that, in a take called h
            IEnumerator Overrun(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                var type=Enum.Parse<Works>(wish[0]);
                at=Plot(at,Blueprint.Of(type).Radius);
                game.Complete(new Assignment { Type=type,Side=1,Start=at,End=at,Yaw=rig.Bearing+205 });
                var place=game.Own.Sites.OrderBy(s => (s.Position-at).sqrMagnitude).First();
                Require(place.Type==type && !place.Lost ? null : $"{name}: no {type} stands there but {place.Name}");
                at=place.Position;
                Section Look(int side,Vector2 post,bool stays)
                {
                    var team=game.StageCheck(side,Role.Line,post);
                    team.ReplayFace((at-post).normalized);
                    team.HoldFire=stays;
                    foreach (var p in team.People) p.Injuries=-1000;
                    return team;
                }
                Vector2 Near(float far) => Clear(game.Map,at-rig.North*far,q => game.Map.ClearPlot(q,1.5f));
                Look(1,Clear(game.Map,at+rig.Right*(place.GuardReach+18),q => (q-at).magnitude>place.GuardReach+8 && game.Map.ClearPlot(q,2)),true);
                if (wish.Contains("hit"))
                {
                    if (!field.Paused) field.Act(Action.Pause);
                    yield return Ready(at);
                    yield return FindFeet(() => at);
                    int flight=Skirmish.BatteryFlightTicks(Role.Mortar,120), lands=game.Ticks+beat;
                    var tube=at-rig.North*120;
                    // It is already on its way: the rules credit a crew one tick after the launch, and this one has none.
                    var shell=new Shell(tube.World(game.Map.Elevation(tube)+1),game.ShellLanding(at,out _,launch:true),1,lands-flight,flight,false,false,false,
                        ++game.nextAudioId,source:Role.Mortar);
                    game.shells.Add(shell);
                    game.Picture(-1)?.Shells.Add(shell);
                    game.inbound.Add((game.shells.Count-1,null,null,null));
                    yield return Roll(name+"h",6,() => at,() => {},done:() => false);
                    Require(place.Hits.Count>0 ? null : $"{name}: the bomb left no mark on {place.Name}");
                }
                var raiders=Look(-1,Near(place.CaptureReach-3),true);
                foreach (int share in new[]{0,20,45,70})
                {
                    if (!field.Paused) field.Act(Action.Pause);
                    Require(share==0 || Pass(90,() => 100*place.Capture>=share) ? null : $"{name}: {place.Name} is not being overrun");
                    yield return Ready(at);
                    yield return FindFeet(() => at);
                    yield return Roll($"{name}u{share}",share==20 ? 2 : .7f,() => at,() => {},done:() => false);
                }
                if (!field.Paused) field.Act(Action.Pause);
                Require(Pass(90,() => place.Capture>=1-3.5f/Site.CaptureSeconds) ? null : $"{name}: {place.Name} is not being overrun, {place.Capture:P0}, they stand {Vector2.Distance(raiders.Position,at):F0} m off");
                yield return Ready(at);
                yield return FindFeet(() => at);
                int fell=0;
                yield return Roll(name+"a",12,() => at,() =>
                {
                    if (fell!=0 || !place.Lost) return;
                    fell=game.Ticks;
                    Debug.Log($"VIEW {name}: {place.Name} is lost at tick {fell}");
                },done:() => fell!=0 && game.Ticks>fell+4*beat);
                foreach (var p in raiders.People) p.ReplayAbsent();
                yield return Retaking(place);
            }

            // A squad of ours stands in the lost site until it is ours again.
            IEnumerator Retaking(Site place)
            {
                const int beat=Production.TicksPerSecond;
                Require(place.Lost ? null : $"{name}: {place.Name} still stands");
                if (!field.Paused) field.Act(Action.Pause);
                var back=Squad(Role.Line,Clear(game.Map,place.Position-rig.North*(place.CaptureReach-3),q => game.Map.ClearPlot(q,1.5f)),rig.North);
                foreach (var p in back.People) p.Injuries=-1000;
                foreach (int share in new[]{75,45,20})
                {
                    if (!field.Paused) field.Act(Action.Pause);
                    Require(Pass(90,() => 100*place.Capture<=share) ? null : $"{name}: nobody secures {place.Name}");
                    yield return Ready(at);
                    yield return FindFeet(() => at);
                    yield return Roll($"{name}d{share}",.7f,() => at,() => {},done:() => false);
                }
                if (!field.Paused) field.Act(Action.Pause);
                Require(Pass(90,() => place.Capture<=3.5f/Site.CaptureSeconds) ? null : $"{name}: nobody secures {place.Name}, {place.Capture:P0}, they stand {Vector2.Distance(back.Position,place.Position):F0} m off");
                at=place.Position;
                yield return Ready(at);
                yield return FindFeet(() => at);
                int ours=0;
                yield return Roll(name+"b",12,() => at,() =>
                {
                    if (ours!=0 || place.Lost) return;
                    ours=game.Ticks;
                    Debug.Log($"VIEW {name}: {place.Name} is ours again at tick {ours}");
                },done:() => ours!=0 && game.Ticks>ours+3*beat);
                Require(ours!=0 ? null : $"{name}: {place.Name} never came back");
            }

            // Two of ours put the track or the wheel back on, and the same carrier goes on. They stand on the side it was hit.
            IEnumerator Mending(Person driver)
            {
                var broken=driver.Crew.Drive;
                if (!field.Paused) field.Act(Action.Pause);
                Debug.Log($"VIEW {name}: {driver.Team.Vehicle.Build} at {driver.Position}, {driver.Crew.Report(driver.Team.Stats)} ({broken}), {driver.RepairPoints} points to mend, {driver.Velocity.magnitude:F2} m/s");
                Require(driver.Crew.GearBroken ? null : $"{name}: the mine broke neither a track nor a wheel");
                var aside=Vector2.Perpendicular(driver.Facing);
                for (float along=-4;along<=4;along+=.5f)
                    if (driver.Team.Vehicle.Plates.GearAt(driver.Local(-aside*1.4f+driver.Facing*along),true)==broken) { aside=-aside; break; }
                var crew=game.StageCheck(1,Role.Engineer,Clear(game.Map,driver.Position+aside*6,q => game.Map.ClearPlot(q,1)));
                crew.ReplayFace(-aside);
                var fitters=game.Groups[crew.Id];
                string no=null;
                Require(Pass(60,() => (no=game.Engineering.Repair(fitters,driver.Position,false))==null) ? null : $"{name}: no repair, {no}");
                at=driver.Position;
                yield return Ready(at);
                yield return FindFeet(() => at);
                Require(game.Engineering.Repair(fitters,driver.Position,true));
                int ordered=game.Ticks, mended=0, off=0;
                yield return Roll(name+"b",40,() => at,() =>
                {
                    if (mended==0 && !driver.Crew.GearBroken)
                    {
                        mended=game.Ticks;
                        Debug.Log($"VIEW {name}: whole again {(mended-ordered)/(float)Production.TicksPerSecond:F1} s after the order, {driver.RepairPoints} points left");
                    }
                    // The rest of the damage is mended first, so that nobody stands at the hull any more.
                    if (off!=0 || mended==0 || driver.RepairPoints>0 && game.Ticks<mended+12*Production.TicksPerSecond || game.Ticks<mended+2*Production.TicksPerSecond) return;
                    off=game.Ticks;
                    Require(driver.Accept(game.Map,at+driver.Facing*17,driver.LastOrder+1) ? null : name+" refused to drive on");
                },done:() => off!=0 && game.Ticks>off+6*Production.TicksPerSecond);
                Require(mended!=0 ? null : $"{name}: still broken after forty seconds, {driver.Crew.Report(driver.Team.Stats)}");
                Debug.Log($"VIEW {name}: {Vector2.Distance(driver.Position,at):F1} m further on, {driver.Velocity.magnitude:F2} m/s, {driver.Crew.Report(driver.Team.Stats)}");
                Require(Vector2.Distance(driver.Position,at)>3 ? null : $"{name}: it did not drive on");
            }

            // bombs=3,4,ofFarm  own mortar bombs on the nearest house of that kind, three of them, one every four seconds. With sound for the ear too.
            //                 The first two come down beside each other on the part of the roof that faces the camera, the third where the first one
            //                 was, and so on in turn. street: each bomb takes the next house instead. men: a squad of ours holds the house.
            //                 spread: five places of their own instead of two in turn
            //                 all: every burst is drawn, seen by the company or not. time: no pictures, the log says what a frame took.
            //                 20s: the camera stays that long after the last bomb. Past the usual seven seconds it takes ten pictures a second
            //                 every10: one picture in ten, for a quick look
            IEnumerator Bombs(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                int count=(int)Number(wish[0]), apart=Mathf.RoundToInt(Number(wish[1])*beat);
                bool men=wish.Contains("men"), time=wish.Contains("time"), all=wish.Contains("all");
                int every=Array.Find(wish,w => w.StartsWith("every",StringComparison.Ordinal)) is string rare ? (int)Number(rare[5..]) : 1;
                string kind=Array.Find(wish,w => w.StartsWith("of",StringComparison.Ordinal))?[2..];
                var near=game.Structures.Where(b => b.Integrity==1 && !b.Collapsed && b.Fire==null && b.Service==null && (kind==null || b.Model==kind))
                    .OrderBy(b => (b.Center-at).sqrMagnitude).ToArray();
                Require(near.Length>0 ? null : $"{name}: no {kind} stands on this map");
                var houses=wish.Contains("street") ? near.Take(count).ToArray() : new[]{ near[0] };
                at=Mean(houses.Select(b => b.Center));
                Debug.Log($"VIEW {name}: {houses[0].Name} ({houses[0].Model}) at {houses[0].Center}, more at "+
                    string.Join(" ",near.Skip(1).Take(8).Select(b => b.Center.ToString("F0"))));
                // A quarter in from two corners, the two that lie nearest to the camera.
                Vector2[] Spots(Structure b)
                {
                    var turned=Quaternion.Euler(0,b.Yaw,0);
                    return new[]{ (-1,-1),(1,-1),(1,1),(-1,1) }
                        .Select(q => b.Center+(turned*new Vector3(q.Item1*.45f*b.Half.x,0,q.Item2*.45f*b.Half.y)).Ground())
                        .OrderBy(q => Vector2.Dot(q-b.Center,rig.North)).Take(2).OrderBy(q => Vector2.Dot(q-b.Center,rig.Right)).ToArray();
                }
                var house=houses[0];
                // Five places of their own: the two near corners, the middle, the near side between them and a far corner.
                Vector2[] Spread(Structure b)
                {
                    var near=Spots(b);
                    var side=(near[0]+near[1])*.5f;
                    return new[]{ near[0],near[1],b.Center,b.Center+(side-b.Center)*1.4f,b.Center*2-near[0] };
                }
                bool spread=wish.Contains("spread");
                // Somebody of ours has to see it. They stand around it, out of its reach.
                float reach=house.Half.magnitude+1;
                foreach (var way in new[]{ rig.North,rig.Right,-rig.North,-rig.Right })
                    game.StageCheck(1,Role.Line,Clear(game.Map,at+way*38,q => (q-at).sqrMagnitude>30*30 && game.Map.ClearPlot(q,2) &&
                        game.Map.ClearView(q,1.6f,house.Center+(q-house.Center).normalized*reach,1.2f)));
                Section holders=men ? Squad(Role.Line,house.Door+(house.Door-house.Center).normalized*3,-rig.North) : null;
                game.Tick();
                if (men)
                {
                    Require(game.Garrison(game.Groups[holders.Id],house) ? null : $"{name}: no squad could hold {house.Name}");
                    Pass(90,() => house.Inside>=Mathf.Min(house.Capacity,holders.People.Length));
                    Pass(20,() => holders.People.All(p => !p.Inside || p.AtPost));
                }
                yield return Settle(at,span);
                int flight=Skirmish.BatteryFlightTicks(Role.Mortar,120), first=game.Ticks+2*beat, sent=0, told=0;
                var tube=at-rig.North*120;
                var falls=Enumerable.Range(0,count).Select(i => (spot:houses.Length>1 ? Spots(houses[i%houses.Length])[0] : spread ? Spread(house)[i%5] : Spots(house)[i%2],
                    on:houses[i%houses.Length],lands:first+i*apart)).ToArray();
                var stay=Array.Find(wish[2..],w => char.IsDigit(w[0]));
                float usual=2+(count-1)*Number(wish[1])+7, whole=stay!=null ? usual-7+Number(stay[..^1]) : usual;
                field.Act(Action.Pause);
                using var pace=new FilmPace();
                var probe=time ? new Texture2D(1,1,TextureFormat.RGBA32,false) : null;
                var took=new List<(double ms,bool after)>();
                double last=0;
                bool drew=lens.enabled;
                if (every>1) lens.enabled=false;
                for (int i=0;i<whole*30;i++)
                {
                    for (;sent<count && falls[sent].lands-game.Ticks<flight;sent++)
                    {
                        var round=new Shell(tube.World(game.Map.Elevation(tube)+1),game.ShellLanding(falls[sent].spot,out _,launch:true),1,
                            falls[sent].lands-flight,flight,false,false,false,++game.nextAudioId);
                        game.shells.Add(round);
                        game.Picture(-1)?.Shells.Add(round);
                        game.inbound.Add((game.shells.Count-1,null,null,null));
                    }
                    field.View.RevealEnemies=all;
                    Aim(at);
                    yield return null;
                    if (told<count && game.Ticks>falls[told].lands)
                    {
                        var (_,on,lands)=falls[told];
                        var round=game.AllShells.FirstOrDefault(s => s.Explosion==lands);
                        Debug.Log($"VIEW {name}: bomb {++told} after {i/30f:F1} s on {on.Model}, {round.Landing.y-game.Map.CollisionFloor(round.Landing.Ground()):F1} m up, "+
                            $"{(round.Burst ? "seen" : "NOT SEEN by the company")}, {(field.View.HasBurst(lands) ? "drawn" : "NOT DRAWN")}, house {on.Integrity:P0}, "+
                            $"{on.FractureCount} holes or cracks, {(on.Fire!=null ? "on fire" : "no fire")}"+
                            (men ? $", {holders.People.Count(p => p.Health==Condition.Dead)} dead and {holders.People.Count(p => p.Health is not (Condition.Dead or Condition.Fit))} hurt" : ""));
                    }
                    if (!time)
                    {
                        if (i%every==0 && (i<usual*30 || i%3==0)) yield return Shoot($"{name}{i:000}");
                        continue;
                    }
                    pendingStill=() =>
                    {
                        Aim(at);
                        Capture(picture);
                        var active=RenderTexture.active;
                        RenderTexture.active=picture;
                        probe.ReadPixels(new Rect(0,0,1,1),0,0);
                        RenderTexture.active=active;
                    };
                    yield return posed;
                    double now=Time.realtimeSinceStartupAsDouble;
                    if (i>5) took.Add(((now-last)*1000,game.Ticks>=first));
                    last=now;
                }
                lens.enabled=drew;
                field.View.RevealEnemies=false;
                foreach (bool after in new[]{ false,true })
                {
                    var part=took.Where(t => t.after==after).Select(t => t.ms).OrderBy(t => t).ToArray();
                    if (part.Length>0) Debug.Log($"VIEW {name} {(after ? "from the first bomb on" : "before the first bomb")}: {part.Length} pictures, fastest {part[0]:F1} ms, "+
                        $"middle {part[part.Length/2]:F1}, slowest tenth {part[part.Length*9/10]:F1}, slowest {part[^1]:F1}");
                }
            }

            // rifles=8        a rifle squad fires at bare ground 40 m to its right for so many seconds. With sound, for the ear more than for the eye
            IEnumerator Rifles(string[] wish)
            {
                var mark=rig.Right*40;
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,6) && game.Map.ClearPlot(q+mark,6) && game.Map.ClearView(q,1.2f,q+mark,.4f));
                var team=Squad(Role.Line,at,rig.Right);
                game.Tick();
                Require(game.SuppressAreaOrder(game.Groups[team.Id],at+mark,true));
                Pass(12,() => game.Shots.Any(s => s.Side==1 && s.Weapon==Weapon.Rifle));
                yield return Ready(at);
                yield return FindFeet(() => at);
                var fired=new Dictionary<Weapon,int>();
                int seen=game.Ticks;
                yield return Roll(name,Number(wish[0]),() => at,() =>
                {
                    foreach (var s in game.Shots) if (s.Tick>seen && s.Side==1) fired[s.Weapon]=fired.GetValueOrDefault(s.Weapon)+1;
                    seen=game.Ticks;
                });
                Debug.Log($"VIEW {name}: {game.Company.Faction} fired "+string.Join(", ",fired.Select(f => $"{f.Value} {f.Key}")));
            }

            // blaze=160,4,wash  behind the washing line of a farm. blaze=160,4 a mortar bomb sets the nearest house alight behind a window that looks at the camera: one picture every four seconds
            //                 until nothing burns any more, at most 160 s. With men a squad holds the house, with crew20 engineers are told to
            //                 see to it twenty seconds after the hit. ofChapel takes the nearest house of that kind, at12 lights that opening and
            //                 turns the camera to it. from22 draws from second 22 on; pictures closer than a second are numbered one by one.
            //                 turn75 looks at the wall from that many degrees beside its opening
            IEnumerator Blazing(string[] wish)
            {
                float longest=Number(wish[0]);
                float from=Array.Find(wish,w => w.Length>4 && w.StartsWith("from",StringComparison.Ordinal)) is string f ? Number(f[4..]) : 0;
                int apart=Mathf.RoundToInt(Number(wish[1])*30);
                float call=Array.Find(wish,w => w.StartsWith("crew",StringComparison.Ordinal)) is string c ? Number(c[4..]) : float.PositiveInfinity;
                bool wash=wish.Contains("wash");
                // The wall where a farm hangs its washing, as FieldEffects.Washing has it.
                Vector2 Line(Structure b) => (Quaternion.Euler(0,b.Yaw,0)*Vector3.left*(b.Id%3==1 ? -1 : 1)).Ground();
                bool Hangs(Structure b,int i) => b.Model=="Farm" && b.Fortification==0 && b.Id%4!=3 && b.Level(i)==0 && Vector2.Dot(b.Facing(i),Line(b))>.7f;
                bool Looks(Structure b,int i) => !b.IsRoof(i) && b.HasPort(i) && Vector2.Dot(b.Facing(i),rig.North)<-.6f && (!wash || Hangs(b,i));
                string kind=Array.Find(wish,w => w.StartsWith("of",StringComparison.Ordinal))?[2..];
                int chosen=Array.Find(wish,w => w.Length>2 && w.StartsWith("at",StringComparison.Ordinal) && char.IsDigit(w[2])) is string o ? (int)Number(o[2..]) : -1;
                var house=game.Structures.Where(b => b.Integrity==1 && !b.Collapsed && b.CanAdapt && b.Fire==null && (kind==null || b.Model==kind) &&
                    (chosen>=0 ? b.Holders.Length>chosen && b.HasPort(chosen) : Enumerable.Range(0,b.Holders.Length).Any(i => Looks(b,i)))).OrderBy(b => (b.Center-at).sqrMagnitude).First();
                if (chosen>=0) Toward(Yaw(-house.Facing(chosen))+18);
                int post=chosen>=0 ? chosen : Enumerable.Range(0,house.Holders.Length).Where(i => Looks(house,i)).OrderByDescending(i => house.Storey(i))
                    .ThenBy(i => wash ? Vector2.Distance(house.Post(i),house.Center+Line(house)*3.43f) : i).First();
                at=house.Center;
                game.Company.Supplies=2000;
                // An opening burns in the picture only where a soldier of ours sees it, so there is somebody on either side.
                var men=Squad(Role.Line,wish.Contains("men") ? house.Door : Plot(at+rig.North*(house.Half.magnitude+16),3),-rig.North);
                Squad(Role.Line,Plot(at-rig.North*(house.Half.magnitude+13)-rig.Right*7,3),rig.North);
                Section fitters=float.IsInfinity(call) ? null : Squad(Role.Engineer,Plot(at-rig.North*(house.Half.magnitude+9)+rig.Right*6,3),rig.North);
                game.Tick();
                if (wish.Contains("men"))
                {
                    Require(game.Garrison(game.Groups[men.Id],house) ? null : $"{name}: no squad could hold {house.Name}");
                    Pass(90,() => house.Inside>=Mathf.Min(house.Capacity,men.People.Length));
                    Pass(20,() => men.People.All(p => !p.Inside || p.AtPost));
                }
                // The watchers stand where they see the opening; only then the camera goes round the corner.
                if (Array.Find(wish,w => w.Length>4 && w.StartsWith("turn",StringComparison.Ordinal)) is string turn)
                {
                    Toward(Yaw(-house.Facing(post))+Number(turn[4..]));
                    at=house.Post(post);
                }
                yield return Ready(at);
                yield return FindFeet(() => at);
                yield return Shoot(name+"Before",() => Aim(at));
                using var pace=new FilmPace();
                bool drew=lens.enabled;
                lens.enabled=false;
                // A bomb from above always lights the upper floor; what hangs before the lower windows needs its own fire.
                if (wash || chosen>=0) Skirmish.Kindle(house,game.Ticks,StructureFire.Mouth(house,post)); else game.Detonate(house.Post(post));
                Require(house.Fire!=null ? null : $"{name}: the bomb did not light {house.Model} at {at}");
                int most=0,over=-1;
                for (int i=0;i<=longest*30 && (over<0 || i<over+240);i++)
                {
                    float age=i/30f;
                    if (age>=call)
                    {
                        call=float.PositiveInfinity;
                        Require(game.Refit(house,Works.Fortify,new[]{ game.Groups[fitters.Id] }).Error is { } no ? $"{name}: the crew refused, {no}" : null);
                    }
                    Aim(at);
                    yield return null;
                    int alight=game.Structures.Count(b => b.Fire!=null);
                    most=Mathf.Max(most,alight);
                    if (alight==0 && over<0) over=i;
                    if (i%apart!=0 || age<from) continue;
                    yield return Shoot($"{name}{(apart<30 ? Mathf.RoundToInt((age-from)*30)/apart : age):000}",() => Aim(at));
                    if (wish.Contains("men"))
                        Debug.Log($"VIEW {name} {age:F2} s, in the heat of a window: "+string.Join(", ",men.People.Select((p,k) =>
                            $"{k} {(p.Mobile ? "" : $"DOWN {p.Health} ")}{(p.Inside ? "inside" : (game.Map.TooHot(p.Position) ? "HOT" : "cool")+$" ({p.Position.x:F1},{p.Position.y:F1}) {p.Velocity.magnitude:F1} m/s")}")));
                    Debug.Log($"VIEW {name} {age:F0} s: "+(house.Fire is { } fire ? $"{fire.Vents.Count} openings, {fire.Megawatts(house,game.Ticks):F1} MW, {fire.Left(house):P0} left to burn, {fire.Wet:P0} mastered" : "out")+
                        $", house {(house.Collapsed ? "down" : house.Integrity.ToString("P0"))}, {alight} houses alight, {men.People.Count(p => p.Inside)} inside, {men.People.Count(p => p.Mobile)} of {men.People.Length} well");
                }
                lens.enabled=drew;
                Debug.Log($"VIEW {name}: {house.Name} ({house.Model}, {house.Walling}) at {at}, "+(over<0 ? "still alight at the end" : $"no fire after {over/30f:F0} s")+$", at most {most} houses alight");
            }

            // about=5,target  an enemy squad steps into sight as they begin to turn. about=5 six riflemen at ease side by side are called to look 100, 130, 160, 180, -110 and -150 degrees away, for so many seconds
            IEnumerator About(string[] wish)
            {
                var angles=new[]{ 100f,130,160,180,-110,-150 };
                var front=rig.Right;
                at=Plot(at,9);
                var men=Squad(Role.Line,at,front).People.Take(angles.Length).ToArray();
                for (int i=0;i<men.Length;i++) men[i].ReplayAt(at+rig.Right*((i-(men.Length-1)*.5f)*2.2f),front);
                void Watch(bool called) { for (int i=0;i<men.Length;i++) men[i].FaceWatch(called ? Person.Rotate(front,angles[i]) : front); }
                for (int i=0;i<14*Production.TicksPerSecond;i++) { Watch(false); game.Tick(); }
                yield return Ready(at);
                yield return FindFeet(() => at,() => Watch(false));
                int call=game.Ticks+Production.TicksPerSecond;
                bool target=wish.Length>1;
                Section foes=null;
                var saw=new int[men.Length];
                yield return Roll(name,Number(wish[0]),() => at,() =>
                {
                    if (target && foes==null && game.Ticks>=call)
                    {
                        foes=Squad(Role.Line,at+Person.Rotate(front,150)*45,-Person.Rotate(front,150),-1);
                        foes.HoldFire=true;
                    }
                    for (int i=0;i<men.Length;i++) if (saw[i]==0 && men[i].Target!=null) saw[i]=game.Ticks-call;
                    // Whoever has a target of his own is no longer told where to look.
                    for (int i=0;i<men.Length;i++) if (men[i].Target==null) men[i].FaceWatch(game.Ticks>=call ? Person.Rotate(front,angles[i]) : front);
                });
                if (target) Debug.Log($"VIEW {name}: they had a target after "+string.Join(", ",saw.Select(t => t==0 ? "never" : $"{t*Skirmish.Step:F2} s")));
                Debug.Log($"VIEW {name}: "+string.Join(", ",men.Select((p,i) => $"asked {angles[i]:F0}, turned {Vector2.SignedAngle(front,p.Facing):F0}"))+$"; stances {string.Join(" ",men.Select(p => p.Stance))}");
            }

            // floors=3        with inside=CourtTower,0: the open house for three seconds. After a second the floor above, after two the ground floor again.
            //                 floors=3,bags sandbagged first, floors=3,hurt a corner shot away first, floors=3,leave they are ordered out instead of upstairs
            IEnumerator Floors(string[] wish)
            {
                var house=game.Structures.Where(b => b.Inside>0).OrderBy(b => (b.Center-at).sqrMagnitude).First();
                int third=(int)(Number(wish[0])*10), shown=0;
                bool leave=wish.Contains("leave");
                if (wish.Contains("bags")) house.Fortification=1;
                if (wish.Contains("hurt")) game.ReplayStrike(house,house.Corner(1).World(house.Foundation+1.6f),.4f);
                var group=game.Groups[house.Holders.First(p => p!=null).Team.Id];
                yield return Ready(at);
                yield return FindFeet(() => at);
                yield return Roll(name,Number(wish[0]),() => at,() =>
                {
                    if (++shown==third && leave) Require(game.Move(group,Plot(at-rig.North*(house.Half.magnitude+9),3)) ? null : name+": they would not leave "+house.Name);
                    else if (shown==third) field.View.InspectLevel(house,1);
                    if (shown==2*third && !leave) field.View.InspectLevel(house,0);
                });
                Debug.Log($"VIEW {name}: {house.Name} ({house.Model}), {house.Integrity:P0} whole, sandbags {house.Fortification}, "+
                    (leave ? $"ordered out at picture {third}, {house.Inside} still inside" : $"the floor above from picture {third}, the ground floor from {2*third}"));
            }

            void Toward(float bearing)
            {
                typeof(FieldCamera).GetProperty(nameof(FieldCamera.Bearing)).SetValue(rig,bearing);
                typeof(FieldCamera).GetField("bearingGoal",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(rig,bearing);
            }
            static float Yaw(Vector2 way) => Mathf.Atan2(way.x,way.y)*Mathf.Rad2Deg;

            // freight=6,Loading  a depot's own truck at the headquarters from the moment it takes on its load, for so many seconds, from behind.
            //                 freight=8,Unloading the same truck where it brings it
            IEnumerator Freight(string[] wish)
            {
                var stage=Enum.Parse<SupplyStage>(wish[1]);
                var force=game.Company;
                force.Sites[0].Ammo=720;
                float away=wish.Length>2 ? Number(wish[2]) : 50;
                if (away>60)
                {
                    Squad(Role.Line,Plot(force.Yard+new Vector2(away,20),3),rig.North);
                    game.Tick();
                }
                var spot=game.FindSite(force,Works.Depot,force.Yard+new Vector2(away,8),0,4);
                Require(spot.HasValue ? null : name+" has no plot for a depot");
                var job=new Assignment { Type=Works.Depot,Side=force.Side,Start=spot.Value,End=spot.Value };
                game.Map.ClearGrowth(job,game.Ticks);
                game.Complete(job);
                var depot=force.Sites.Last();
                Require(Pass(400,() => depot.Truck?.Supply is { } line && line.Stage==stage) ? null : $"{name}: its truck never came to {stage}, it is {depot.Truck?.Supply?.Stage}");
                var truck=depot.Truck;
                var ahead=truck.Leader.Facing;
                Toward(Yaw(ahead)+32);
                at=truck.Position-ahead*2.4f;
                yield return Ready(at);
                yield return FindFeet(() => at);
                int began=game.Ticks,over=0;
                string last="";
                yield return Roll(name,Number(wish[0]),() => at,() =>
                {
                    if (over==0 && truck.Supply?.Stage!=stage) over=game.Ticks-began;
                    string state=$"{truck.Supply?.Stage}, {(truck.Supply?.Loading==true ? "to load" : "to deliver")}, {truck.Reserve} aboard, {(game.Ticks<truck.TransferUntil ? "handing over" : "idle")}";
                    if (state==last) return;
                    Debug.Log($"VIEW {name} {(game.Ticks-began)*Skirmish.Step:F2} s: {last=state}, {Vector2.Distance(truck.Position,force.Sites[0].Position):F0} m from headquarters");
                });
                Debug.Log($"VIEW {name}: {truck.Vehicle.Build} {stage}, {(over==0 ? "still at it at the end" : $"done after {over*Skirmish.Step:F1} s")}, {truck.Reserve} aboard");
            }

            // rockets=AFV,RPG7,12   that vehicle stands across the picture. After a second one man's rocket hits its side, five seconds later a second one
            IEnumerator Rockets(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                var tube=(LauncherSpec)typeof(LauncherSpec).GetField(wish[1],System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).GetValue(null);
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,9));
                var hull=Hull(role,at,rig.Right);
                yield return Ready(at);
                yield return FindFeet(() => at);
                int began=game.Ticks,sent=0;
                string last="";
                yield return Roll(name,Number(wish[2]),() => at,() =>
                {
                    float s=(game.Ticks-began)*Skirmish.Step;
                    if (sent<2 && s>=1+5*sent)
                    {
                        sent++;
                        // From the camera's side, a little ahead of it.
                        game.StageHullHit(hull,Weapon.Launcher,(-rig.North+rig.Right*.35f).normalized,tube);
                    }
                    string state=$"{hull.Health}, {hull.Injuries} of {hull.Team.Durability}, {hull.Crew.Wounded} of the crew hurt, {(hull.Crew.TrackBroken ? "track or wheel broken" : "drives")}, {(hull.Mobile ? "manned" : "left")}";
                    if (state==last) return;
                    Debug.Log($"VIEW {name} {s:F1} s, {sent} rockets: {last=state}");
                });
                Debug.Log($"VIEW {name}: {hull.Team.Vehicle.Build}, two rounds of {tube.Name}");
            }

            // brake=Tank,30   that vehicle drives thirty metres away from the camera and stops: the last twelve metres and a second at rest
            IEnumerator Braking(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                float way=Number(wish[1]);
                var lane=(rig.North+rig.Right*.45f).normalized;
                at=Clear(game.Map,at,q => Enumerable.Range(-2,Mathf.CeilToInt(way/6)+4).All(i => game.Map.ClearPlot(q+lane*(i*6),5)));
                var hull=Hull(role,at,lane);
                var goal=at+lane*way;
                // Settling the picture lets time pass, so it comes before the drive: the film begins at full speed.
                yield return Ready(goal);
                Require(game.Move(game.Groups[hull.Team.Id],goal) ? null : name+" refused to drive");
                Require(Pass(60,() => Vector2.Distance(hull.Position,goal)<12) ? null : $"{name} never came near, {Vector2.Distance(hull.Position,goal):F0} m left");
                float fast=hull.Velocity.magnitude;
                int still=0;
                yield return Roll(name,9,() => Trailing(hull),() => still=hull.Velocity.sqrMagnitude<.01f ? still+1 : 0,done:() => still>30);
                Debug.Log($"VIEW {name}: {hull.Team.Vehicle.Build} braked from {fast:F1} m/s, {Vector2.Distance(hull.Position,goal):F1} m from the place it was sent to");
            }

            // cart            the nearest house as it stands, as a heap once its fire is out, and after engineers with an excavator have carted the heap off
            IEnumerator Carting(string[] _)
            {
                var house=game.Structures.Where(b => b.Integrity==1 && !b.Collapsed).OrderBy(b => (b.Center-at).sqrMagnitude).First();
                at=house.Center;
                game.Company.Supplies=2000;
                var post=Plot(at-rig.North*(house.Half.magnitude+8),4);
                var crew=Squad(Role.Engineer,post,rig.North);
                game.Tick();
                yield return Ready(at);
                yield return FindFeet(() => at);
                yield return Shoot(name+"Whole",() => Aim(at));
                house.Integrity=0;
                Require(Pass(300,() => house.Collapsed && house.Fire==null && house.Embers<=0) || house.Collapsed ? null : name+": it never fell");
                Pass(40);
                yield return Ready(at);
                yield return FindFeet(() => at);
                yield return Shoot(name+"Heap",() => Aim(at));
                Require(game.Engineering.Clear(game.Groups[crew.Id],house.Center,true) is string no ? $"{name}: {no}" : null);
                Require(Pass(1200,() => house.Cleared) ? null : name+": the heap was never carted off");
                Debug.Log($"VIEW {name}: {house.Name} ({house.Model}) at {at}, carted off by {game.Ticks*Skirmish.Step:F0} s");
                yield return Ready(at);
                yield return FindFeet(() => at);
                yield return Shoot(name+"Cleared",() => Aim(at));
            }

            // Nothing is drawn meanwhile: what a picture costs the processor and what it takes from the heap, over so many seconds.
            IEnumerator Meter(string what,float seconds)
            {
                var parts=new[]{ Timings.Part.View,Timings.Part.Display,Timings.Part.Buildings,Timings.Part.Effects,Timings.Part.Figures,Timings.Part.FinishPoses,Timings.Part.Simulation };
                var cost=parts.Select(_ => new Timings.Distribution()).ToArray();
                var whole=new Timings.Distribution();
                int pictures=Mathf.RoundToInt(seconds*30),swept=GC.CollectionCount(0);
                long taken=0,held=GC.GetTotalMemory(false);
                for (int i=0;i<pictures;i++)
                {
                    double from=Time.realtimeSinceStartupAsDouble;
                    yield return null;
                    whole.Record((long)((Time.realtimeSinceStartupAsDouble-from)*1e9));
                    for (int k=0;k<parts.Length;k++) cost[k].Record(Timings.LastNanoseconds(parts[k]));
                    long now=GC.GetTotalMemory(false);
                    if (now>held) taken+=now-held;
                    held=now;
                }
                string Row(string part,Timings.Distribution d) => $"{part} {d.Mean:F3}/{d.Percentile(.5):F2}/{d.Percentile(.99):F2}/{d.Max:F2}";
                Debug.Log($"METER {name} {what}: {taken/1024f/pictures:F2} KB a picture from the heap, {GC.CollectionCount(0)-swept} sweeps; mean/middle/p99/max ms {Row("Whole",whole)} "+
                    string.Join(" ",parts.Select((p,k) => Row(p.ToString(),cost[k]))));
            }

            // among=24,100,12 no film. Twenty-four squads march to and fro across a field, four times while it is empty and four times with a hundred
            //                 fallen men on it, twelve seconds each, so that two versions can be compared on one machine.
            //                 among=24,100,12,band lays the fallen into a strip so narrow that nobody finds a way between them
            IEnumerator Among(string[] wish)
            {
                int squads=int.Parse(wish[0]), bodies=int.Parse(wish[1]);
                var ways=new List<Section>();
                Vector2 Spot(int i,bool there) => at+new Vector2((there ? 1 : -1)*(20+8*(there ? squads/6-1-i/6 : i/6)),(i%6-2.5f)*6);
                for (int i=0;i<squads;i++)
                {
                    ways.Add(game.StageCheck(1,Role.Line,Spot(i,false)));
                    foreach (var p in ways[i].People) p.Facing=p.PreviousFacing=Vector2.right;
                }
                game.Tick();
                rig.Frame(at,span);
                yield return SettleSurvey();
                field.Act(Action.Pause);
                bool timed=Timings.On,drew=lens.enabled;
                int pace=Time.captureFramerate;
                (Time.captureFramerate,Timings.On,lens.enabled)=(30,true,false);
                IEnumerator March(string what)
                {
                    for (int round=0;round<4;round++)
                    {
                        for (int i=0;i<squads;i++) Require(game.Move(game.Groups[ways[i].Id],Spot(i,round%2==0)) ? null : name+" refused to march");
                        // The order goes out and the first steps are taken before anything counts.
                        for (int i=0;i<60;i++) yield return null;
                        yield return Meter(what+" round "+round,Number(wish[2]));
                    }
                }
                yield return March("empty");
                var dice=new System.Random(7);
                for (int n=0;n<bodies;)
                {
                    var gone=game.StageCheck(1,Role.Line,at+new Vector2(0,70)).People;
                    for (int i=0;i<5 && n<bodies;i++,n++)
                    {
                        var p=gone[i];
                        // band: they lie so close in a strip four metres deep that nobody finds a way between them.
                        float deep=wish.Contains("band") ? 4 : 28;
                        p.Position=p.Previous=at+new Vector2(deep*(float)dice.NextDouble()-deep/2,36*(float)dice.NextDouble()-18);
                        p.Facing=p.PreviousFacing=Person.Rotate(Vector2.right,360*(float)dice.NextDouble());
                        p.Stance=Stance.Prone;
                        p.Health=Condition.Dead;
                    }
                }
                // They come to rest.
                for (int i=0;i<120;i++) yield return null;
                yield return March(bodies+" fallen");
                (Time.captureFramerate,Timings.On,lens.enabled)=(pace,timed,drew);
                field.Act(Action.Pause);
            }

            // falling=3,4     the same for the three nearest houses with a squad by them: before, while all of them come down at once and afterwards, four
            //                 seconds each, three times over with the next ones
            IEnumerator Falling(string[] wish)
            {
                int count=int.Parse(wish[0]);
                var near=game.Structures.Where(b => b.Integrity==1 && !b.Collapsed).OrderBy(b => (b.Center-at).sqrMagnitude).Take(3*count).ToArray();
                foreach (var house in near) game.StageCheck(1,Role.Line,house.Center+rig.North*(house.Half.magnitude+4)).HoldFire=true;
                game.Tick();
                rig.Frame(at,span);
                yield return SettleSurvey();
                field.Act(Action.Pause);
                bool timed=Timings.On,drew=lens.enabled;
                int pace=Time.captureFramerate;
                (Time.captureFramerate,Timings.On,lens.enabled)=(30,true,false);
                for (int i=0;i<60;i++) yield return null;
                yield return Meter("before",Number(wish[1]));
                for (int round=0;round<3;round++)
                {
                    foreach (var house in near.Skip(round*count).Take(count)) house.Integrity=0;
                    yield return Meter($"{count} fall, round {round}",Number(wish[1]));
                    for (int i=0;i<240;i++) yield return null;
                    yield return Meter($"{near.Count(b => b.Collapsed)} lie",Number(wish[1]));
                }
                (Time.captureFramerate,Timings.On,lens.enabled)=(pace,timed,drew);
                field.Act(Action.Pause);
            }

            // burning=10,12   the same for ten vehicles before, during and after their loss, twelve seconds each
            IEnumerator Burning(string[] wish)
            {
                int pyres=int.Parse(wish[0]), rows=(pyres+2)/3;
                var hulls=new List<Person>();
                for (int k=0;k<pyres;k++)
                {
                    var spot=Clear(game.Map,at+rig.Right*((k%3-1)*span*.42f)+rig.North*((k/3-(rows-1)*.5f)*span*.5f),
                        q => game.Map.ClearPlot(q,3) && hulls.All(h => (h.Position-q).sqrMagnitude>81));
                    var hull=game.StageCheck(1,new[]{Role.Tank,Role.IFV,Role.Hauler}[k%3],spot).Leader;
                    hull.Previous=hull.Position=spot;
                    hull.Facing=hull.PreviousFacing=(rig.Right-rig.North*.4f).normalized;
                    hulls.Add(hull);
                }
                game.Tick();
                rig.Frame(at,span);
                yield return SettleSurvey();
                field.Act(Action.Pause);
                bool timed=Timings.On,drew=lens.enabled;
                int pace=Time.captureFramerate;
                (Time.captureFramerate,Timings.On,lens.enabled)=(30,true,false);
                for (int i=0;i<60;i++) yield return null;
                yield return Meter("before",Number(wish[1]));
                foreach (var hull in hulls)
                {
                    hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                    (hull.ImpactWeapon,hull.ImpactDirection)=(Weapon.Launcher,-rig.North);
                }
                yield return Meter("the loss",5);
                for (int round=0;round<4;round++) yield return Meter($"{hulls.Count(h => !h.Mobile)} burning round {round}",Number(wish[1]));
                (Time.captureFramerate,Timings.On,lens.enabled)=(pace,timed,drew);
                field.Act(Action.Pause);
            }
        }
    }
}
#endif
