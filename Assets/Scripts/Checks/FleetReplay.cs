#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    internal static partial class FieldWatch
    {
        static readonly List<VisibleEnemy> permitted=new();

        internal static FieldView.VehicleRig ReplayRig(this FieldView view,Group group) => view.groups[group.Id][0].Vehicle;
        internal static bool HeadHidden(this FieldView view) => view.watchedBody!=null && view.hiddenHead && view.headSkins.Count>0;
        internal static Vector3 ReplayForward(this FieldView view,Group group) => view.groups[group.Id][0].Bearing*Vector3.back;
        internal static float ReplayTime(this FieldView view) => view.game.Ticks+view.tickFraction;
        internal static (Vector2 body,Vector2 bore) ReplayAim(this FieldView view,Person man)
        {
            var act=view.Watched(man).Act;
            return ((act.Bone(Takes.Neck).position-act.Bone(Takes.Hips).position).Ground(),
                (-act.Gun.forward).Ground());
        }
        internal static bool DrawsUnseen(this FieldView view)
        {
            view.game.VisibleEnemies(view.tickFraction,permitted);
            return view.sightings.Any(pair => pair.Value.Shown && !permitted.Any(e=>e.Key==pair.Key)
                && !view.game.WitnessedWrecks.Any(w => w.Key==pair.Key));
        }
        internal static Vector3 ReplayOrbit(this FieldEffects effects,Skirmish game,float tick) =>
            effects.Orbit(game.Own.Air.Station.World(effects.map.Bed(game.Own.Air.Station)),tick-game.Own.Air.Arrival,game.Own.Aircraft.OneWay).center;
    }

    internal static partial class Staging
    {
        internal static void ReplayDeath(this Person actor,Battlefield map,int tick) => actor.Die(map,tick);

        internal static void ReplayAbsent(this Person actor)
        {
            actor.Health=Condition.Dead;
            actor.Recovered=true;
        }

        internal static void ReplayAt(this Person actor,Vector2 at,Vector2 facing)
        {
            actor.Previous=actor.Position=actor.Goal=actor.destination=at;
            actor.ReplayFace(facing);
        }

        // Looks that way at once, without a turn the picture would show.
        internal static void ReplayFace(this Person actor,Vector2 facing) => actor.Facing=actor.PreviousFacing=facing;
    }

    internal static partial class Staging
    {
        internal static void ReplayFace(this Section team,Vector2 facing)
        {
            foreach (var p in team.People) p.ReplayFace(facing);
        }
    }

    internal static partial class Staging
    {
        internal static void ReplayShot(this Skirmish game,Person actor,Person subject) =>
            game.Shoot(actor,subject,Vector2.Distance(actor.Position,subject.Position));

        internal static string ReplayCall(this Skirmish game,int side,Role role) => Skirmish.NextCall(game.Of(side),role);

        // The computer's squads take no orders through the player's calls.
        internal static void ReplayHold(this Skirmish game,Section squad,Structure house) => game.HoldPosition(squad,house);

        // Forward and left of the leader. The movement review scatters every squad the same way.
        static readonly Vector2[] replayPlaces={ new(1.6f,.2f),new(.3f,2.3f),new(-.6f,-1.9f),new(-2,.7f),new(-2.6f,-2.8f),new(-3.7f,2.4f),new(-4.4f,-.6f),new(-5.2f,-3.3f) };

        internal static Section ReplayTeam(this Skirmish game,int side,Role role,Vector2 at,Vector2 facing,int seed)
        {
            var team=game.Add(side,role,Skirmish.NextCall(game.Of(side),role),at);
            for (int i=0;i<team.People.Length;i++)
            {
                var spot=Vector2.zero;
                if (team.Stats.Human)
                {
                    float Jitter(uint salt) => (PersonalKit.MixKey(unchecked((uint)seed*31u+salt+(uint)(team.Id*16+i)*2))%1000/999f-.5f)*.5f;
                    spot=replayPlaces[i%replayPlaces.Length]+new Vector2(Jitter(101),Jitter(102));
                }
                team.People[i].ReplayAt(at+facing*spot.x+Vector2.Perpendicular(facing)*spot.y,facing);
            }
            team.Destination=team.Position;
            return team;
        }

        // A shell strikes a house there: the wall breaks where it lands and a fire may start, by the game's own rule.
        internal static void ReplayStrike(this Skirmish game,Structure house,Vector3 at,float loss)
        {
            game.Damage(house,.2f,at);
            house.PendingDamage=Mathf.Min(house.Integrity,loss);
        }

        // The armies' opening squads wait at their headquarters, out of a staged film's sight.
        internal static void ReplayOpening(this Skirmish game)
        {
            for (int side=1;side>=-1;side-=2)
            {
                var home=game.Of(side).Yard;
                var inward=(game.Map.Size.Center-home).normalized;
                foreach (var team in game.Teams(side))
                {
                    if (!team.Stats.Human || (team.Position-home).sqrMagnitude<40*40) continue;
                    int i=0;
                    foreach (var p in team.People) p.ReplayAt(home-inward*(12+2*(i/3))+Vector2.Perpendicular(inward)*(2*(i++%3)-2),inward);
                    team.Destination=team.Position;
                }
            }
        }
    }

    public sealed partial class PlayerCheck
    {
        // Test the posed skin, including the pack and boots. The match uses simpler shapes.
        static bool CrossesMan(Transform body,Vector3 from,Vector3 to)
        {
            var skin=body.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Single(r=>r.enabled && !HandProp(r) && (lens.cullingMask & (1<<r.gameObject.layer))!=0);
            if (!skin.bounds.IntersectRay(new Ray(from,to-from))) return false;
            var mesh=new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                var local=skin.transform.worldToLocalMatrix;
                var start=local.MultiplyPoint3x4(from);
                var path=local.MultiplyPoint3x4(to)-start;
                var v=mesh.vertices;
                var tri=mesh.triangles;
                // Möller–Trumbore with both faces and a finite segment.
                for (int i=0;i<tri.Length;i+=3)
                {
                    var a=v[tri[i]];
                    var e=v[tri[i+1]]-a;
                    var f=v[tri[i+2]]-a;
                    var h=Vector3.Cross(path,f);
                    float det=Vector3.Dot(e,h);
                    if (Mathf.Abs(det)<1e-8f) continue;
                    float u=Vector3.Dot(start-a,h)/det;
                    if (u<0 || u>1) continue;
                    var q=Vector3.Cross(start-a,e);
                    float w=Vector3.Dot(path,q)/det;
                    if (w>=0 && u+w<=1 && Vector3.Dot(f,q)/det is >=0 and <=1) return true;
                }
                return false;
            }
            finally { UnityEngine.Object.Destroy(mesh); }
        }

        sealed partial class Film
        {
            // ride=eyes       I, shoulder stop, look through the rifleman's eyes, exchange fire and return on death
            //                 matched starts at his first step for the ten-second comparison with the original take
            //                 wound starts beside the rifleman and stays beside him when a hit knocks him down
            //                 reference leaves the same match overhead for a two-machine fingerprint comparison
            IEnumerator Eyes(string[] riding)
            {
                bool flat=ask.ContainsKey("reference"),matched=ask.ContainsKey("matched"),wound=ask.ContainsKey("wound");
                Require(wound && matched ? "Choose wound or matched" : null);
                var axis=ask.ContainsKey("road") ? Street(game.Map,rig.Right,44,ref at).normalized : rig.Right;
                var start=at-axis*19;
                var team=game.ReplayTeam(1,Role.Line,start,axis,0);
                var foe=game.ReplayTeam(-1,Role.Line,at+axis*21,-axis,0);
                var man=matched || wound ? team.People[followLine] : team.Leader;
                team.DirectFire(game.Ticks,hold:true);
                foe.DirectFire(game.Ticks,hold:true);
                game.Tick();
                yield return Settle(start,span);
                float originalNear=lens.nearClipPlane;
                SelectRider(team,(matched || wound) && !flat ? man.Slot : -1);
                int settleFrame=0;
                yield return FindFeet(()=>Drawn(man),() =>
                {
                    if (matched && !flat && ++settleFrame is 26 or 39) rig.Steer(1f/30,new CameraInput { Wheel=3 });
                });
                var group=game.Groups[team.Id];
                Require(game.SetPosture(group,Stance.Stand) ? null : "Could not stand");
                var centre=new Vector2(Screen.width,Screen.height)*.5f;
                int firstFrame=matched ? 55 : 0,frame=firstFrame,shot=-1,reply=-1,samples=0;
                int turns=0;
                float raw=0,shown=0,turnSquares=0,peak=0,offset=0;
                Vector3 last=default,previous=default;
                int? pickedKey=null;
                bool checkedEnemy=false;
                var origin=man.Position;
                int seconds=matched ? 10 : wound ? 13 : 17;
                yield return Roll(name,seconds,()=>Drawn(man),() =>
                {
                    int i=frame++;
                    if (!flat && !matched && (!wound || i<285))
                    {
                        if (!wound && i is (9 or 307 or 340)) RideKey(UnityEngine.InputSystem.Key.I);
                        if (!wound && i is (10 or 308 or 341)) RideKey();
                        // The input arrives next frame. Leave five full frames to cross the shoulder before sampling.
                        if (i is 34 or 35 or 48 or 365 or 379) Point(centre,rig.ReverseWheel ? -3 : 3);
                        if (i==285) Point(centre,rig.ReverseWheel ? 1 : -1);
                        if (signs && i is 40 or 370)
                        {
                            bool found=false;
                            foreach (var house in game.Structures.Where(b=>b.Collapsed && b.Holdable).OrderBy(b=>(b.Center-start).sqrMagnitude))
                            {
                                // At ground level the near lip can hide the centre of the rubble.
                                for (int j=0;j<9;j++)
                                {
                                    var spot=house.ToWorld(Vector2.Scale(house.Half,new Vector2(j%3-1,j/3-1))*.8f);
                                    var p=lens.WorldToScreenPoint(spot.World(game.Map.ViewedFloor(spot)));
                                    if (p.z<=0 || field.View.Pick(field,p,assist:false).house!=house) continue;
                                    Point(p);
                                    found=true;
                                    break;
                                }
                                if (found) break;
                            }
                        }
                        if (signs && i is 45 or 375) Debug.Log($"VIEW beside: pointer over {field.FollowPick.house?.Name ?? "no ruin"} at {i}");
                        if (signs && i is >=291 and <=304 && !checkedEnemy && pickedKey==null)
                        {
                            foreach (var enemy in field.View.EnemyPoses)
                            {
                                if (!field.View.TargetBounds(enemy.Key,out var body,out var box)) continue;
                                var p=lens.WorldToScreenPoint(body.TransformPoint(box.center));
                                if (p.z<=0 || field.View.Pick(field,p,assist:false).enemy is not int hit) continue;
                                pickedKey=field.View.EnemyPoses[hit].Key;
                                Point(p);
                                break;
                            }
                        }
                        else if (pickedKey is int key)
                        {
                            Require(field.FollowPick.enemy==key ? null : "The beside label changed enemy between picking and painting");
                            Debug.Log($"VIEW beside: visible enemy key {key} at frame {i}");
                            pickedKey=null;
                            checkedEnemy=true;
                        }
                        if (i is 46 or 296)
                            Require(rig.Arrived && !rig.InEyes && !field.View.HeadHidden() && lens.nearClipPlane==originalNear ?
                                null : $"Missed the shoulder stop at {i}");
                        if (i==335) Require(rig.OnField ? null : "I did not return to the field");
                    }
                    if (!flat && (matched || i is >=54 and <285 || !wound && i is >=386 and <420))
                    {
                        Require(rig.InEyes && field.View.HeadHidden() && field.SelectedPerson==man.Slot ? null : $"Lost the rifleman at {i}");
                        Require(field.FollowPick is { group:null,enemy:null,house:null,site:null } ? null : "The eye view kept a field label");
                        Require(field.View.SoldierEye(group,man.Slot,out var pupil,out var head,out _,out var chest) ? null : "Lost the animated eye");
                        Require(Vector2.Angle(chest,lens.transform.forward.Ground())<66 ? null : $"Looked back through his pack at {i}");
                        offset=Mathf.Max(offset,Vector3.Distance(pupil,lens.transform.position));
                        Require(offset<.01f ? null : $"Left the animated eye at {i}, offset {offset*100:F2} cm");
                        if (matched ? i>55 : i>54 && i<285)
                        {
                            raw+=Mathf.Pow(Vector3.Angle(last,head),2);
                            float step=Vector3.Angle(previous,lens.transform.forward);
                            shown+=step*step;
                            if (rig.TurningEyes) { turns++; turnSquares+=step*step; }
                            peak=Mathf.Max(peak,step*30);
                            samples++;
                        }
                        last=head;
                        previous=lens.transform.forward;
                    }
                    if (i==55)
                    {
                        Require(game.Move(group,at) ? null : "Could not walk");
                        field.Act(Action.Pause);
                    }
                    if (i==151)
                    {
                        game.Stop(group);
                        team.DirectFire(game.Ticks);
                    }
                    if (i==199)
                    {
                        foe.DirectFire(game.Ticks);
                        Require(game.SuppressAreaOrder(game.Desk(-1).Units[foe.Id],man.Position+Vector2.Perpendicular(axis)*6,true));
                    }
                    if (wound && i==285)
                    {
                        Require(shot>=0 && reply>=0 && man.Mobile ? null : "Expected return fire before the hit");
                        for (int n=man.Injuries;n<team.Durability;n++) man.Wound(true,game.Ticks);
                    }
                    if (wound && !flat && i>285)
                        Require(rig.Arrived && field.Following && field.SelectedPerson==man.Slot &&
                            !rig.InEyes && !field.View.HeadHidden() && lens.nearClipPlane==originalNear ?
                            null : $"Lost the wounded man or kept his head hidden at {i}");
                    if (wound && !flat && i>=330)
                    {
                        var chest=field.View.FollowPoint(group,man.Slot,game.FriendlyMotion(group,man.Slot,1),0);
                        var p=lens.WorldToViewportPoint(chest);
                        Require(p.z>0 && p.x is >.2f and <.8f && p.y is >.2f and <.8f ? null : $"Lost the fallen man at {i}, chest {p}");
                    }
                    if (i==420) man.ReplayDeath(game.Map,game.Ticks);
                    if (i==421 && !flat)
                        Require(!field.Following && !field.View.HeadHidden() && lens.nearClipPlane==originalNear ?
                            null : "The fallen rifleman still owns the lens");
                    if (shot<0 && game.Shots.Any(s=>s.Side==1 && s.Shooter==team.Id && s.Slot==man.Slot)) shot=i-firstFrame;
                    if (reply<0 && game.Shots.Any(s=>s.Side==-1)) reply=i-firstFrame;
                    Require(!field.View.RevealEnemies && !field.View.DrawsUnseen() ? null : $"Revealed a hidden contact at {i}");
                    if (i%60==0 || i==firstFrame+seconds*30-1)
                        Debug.Log($"VIEW eyes frame {i}, tick {game.Ticks}, state {game.StateHash():X16}, fingerprint {game.LanFingerprint():X8}");
                });
                Listen(null);
                float walk=Vector2.Distance(origin,man.Position);
                Debug.Log($"VIEW {name}: walked {walk:F1} m, fired at {shot}, return fire at {reply}, no unseen contacts");
                if (!flat)
                {
                    Debug.Log($"VIEW eyes: {samples} frames, RMS gaze step {Mathf.Sqrt(raw/samples):F3} to {Mathf.Sqrt(shown/samples):F3} deg, max pupil offset {offset*100:F2} cm");
                    Debug.Log($"VIEW eyes: {turns} turning steps RMS {Mathf.Sqrt(turnSquares/Mathf.Max(1,turns)):F3} deg, "+
                        $"{samples-turns} holding RMS {Mathf.Sqrt(Mathf.Max(0,shown-turnSquares)/Mathf.Max(1,samples-turns)):F3} deg, peak {peak:F2} deg/s");
                    Require(peak<=FieldCamera.HeadPeak+1 ? null : $"Faster than a head turn at {peak} deg/s");
                }
                Require(walk>1 && shot>=151-firstFrame && reply>=199-firstFrame ? null : "Expected a walk followed by an exchange of fire");
                Require(offset<.01f && (matched ? rig.InEyes!=flat : wound ? man.Health==Condition.Unable && field.Following!=flat :
                    man.Health==Condition.Dead && !field.Following && rig.OnField &&
                    !field.View.HeadHidden() && lens.nearClipPlane==originalNear) ? null : $"Rifleman {man.Health}, offset {offset}, "+
                    $"following {field.Following}, flat {lens.orthographic}, hidden {field.View.HeadHidden()}, near {lens.nearClipPlane}");
            }

            // ride=check      compare the same field with both lenses, then sample 200 random units
            // ride=eyecheck   repeat the visibility and frame measurements through a soldier's eyes
            IEnumerator Follow(string[] riding)
            {
                yield return CheckFollow(at,span,riding[0]=="eyecheck");
            }

            // ride=stop,Ambulance or ride=bend,Mole   follow at 7 m as doors open or the tracks turn.
            IEnumerator RideUp(string[] riding)
            {
                bool stop=riding[0]=="stop";
                var model=CourseVehicle(riding[1]);
                var lane=rig.North;
                var across=rig.Right;
                at=Clear(game.Map,at,p=>game.Map.ClearPlot(p,13) &&
                    (stop || game.Map.ClearPlot(p+lane*11+across*8,10)));
                var team=game.StageCheck(1,model,at-lane*9);
                var hull=team.Leader;
                hull.ReplayAt(at-lane*9,lane);
                game.Tick();
                yield return Settle(hull.Position,span);
                SelectRider(team,0);
                rig.FixedShot=(rig.Bearing+(stop ? -105 : 110),7,2);
                var group=game.Groups[team.Id];
                Require(game.Move(group,stop ? at : at+lane*9) ? null : name+" refused the approach");
                field.Act(Action.Pause);
                for (int i=0;i<300 && Vector2.Dot(at-hull.Position,lane)>2;i++) yield return null;
                var vehicle=field.View.ReplayRig(group);
                Require(rig.Arrived && !lens.orthographic && (at-hull.Position).sqrMagnitude<9 &&
                    (!stop || vehicle.Work==0) ? null : name+" missed the approach");
                if (!stop) Require(game.Move(group,at+lane*14+across*11) ? null : name+" refused the bend");
                bool opening=false;
                yield return Roll(name,stop ? 4 : 6,()=>hull.Position,()=>
                {
                    opening|=vehicle.Work>0 && vehicle.Work<1;
                });
                Require((stop ? opening && vehicle.Work==1 : Vector2.Dot(hull.Position-at,across)>1) ?
                    null : name+" missed the door swing or bend");
                rig.FixedShot=null;
                yield return Escape();
            }

            // ride=park,Tank  stationary front-left and rear-right at 2 m, 7 m out (12 m for helicopters). Front and Rear.
            IEnumerator Parked(string[] riding)
            {
                var model=CourseVehicle(riding[1]);
                Require(!model.Human ? null : name+" needs a vehicle");
                at=Plot(at,13);
                var team=game.StageCheck(1,model,at);
                team.Leader.ReplayAt(at,rig.North);
                game.Tick();
                if (plate!=null)
                {
                    foreach (int height in new[]{42,22})
                    {
                        yield return Settle(at,height);
                        Require(field.View.HasPlateScan(team.Leader) ? null : name+": the paint never reached the hull");
                        yield return Shoot(name+height);
                    }
                }
                yield return Settle(at,span);
                SelectRider(team,0);
                float distance=model.Helicopter ? 12 : 7;
                foreach (bool front in new[]{true,false})
                {
                    rig.FixedShot=(rig.Bearing+(front ? 135 : -45),distance,2);
                    yield return FindFeet(()=>at);
                    Require(rig.Arrived && !lens.orthographic ? null : name+" lost the parked vehicle");
                    var offset=lens.transform.position-field.View.Member(field.First,0);
                    Require(Mathf.Abs(offset.Ground().magnitude-distance)<.1f && Mathf.Abs(offset.y-2)<.1f ?
                        null : $"{name} parked camera obstructed at {offset}");
                    yield return Shoot(name+(front ? "Front" : "Rear"));
                }
                rig.FixedShot=null;
                yield return Escape();
                Debug.Log($"VIEW {name}: {team.Vehicle.Build} front left and rear right");
            }

            // ride=Tank,12    press I, orbit the driving tank as it fires and press Escape. Line runs instead.
            IEnumerator Riding(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                float length=Number(wish[1]);
                bool tank=role==Role.Tank;
                var lane=ask.ContainsKey("road") ? Street(game.Map,rig.Right,44,ref at).normalized : rig.Right;
                float run=tank ? 100 : 44;
                var from=Plot(at-lane*(run*.5f),tank ? 6 : 2);
                var to=Plot(from+lane*run,tank ? 6 : 2);
                var team=Squad(role,from,lane);
                if (tank)
                {
                    team.Leader.ReplayAt(from,lane);
                    var other=game.StageCheck(-1,Role.Tank,Plot(to+rig.North*24,6));
                    other.DirectFire(game.Ticks,hold:true);
                    team.Leader.NextRound=game.Ticks+4*Production.TicksPerSecond;
                }
                var wreck=ask.ContainsKey("wreck") ? game.StageCheck(1,Role.IFV,from+lane*18+rig.North*4).Leader : null;
                game.Tick();
                yield return Settle(from,span);
                SelectRider(team);
                Require(game.Move(field.First,to,run:!tank) ? null : name+" refused to move");
                var start=(rig.Focus,rig.Span,rig.Bearing,rig.Pivot);
                int frame=0, leave=Mathf.RoundToInt(length*30)-30;
                bool shot=false;
                field.Act(Action.Pause);
                yield return Roll(name,length,() => team.Position,() =>
                {
                    int i=frame++;
                    if (i==30) RideKey(UnityEngine.InputSystem.Key.I);
                    if (i==leave) RideKey(UnityEngine.InputSystem.Key.Escape);
                    if (i==31 || i==leave+1) RideKey();
                    if (i==60 && wreck!=null)
                    {
                        wreck.Wound(false,game.Ticks,damage:wreck.Team.Durability);
                        wreck.ImpactWeapon=Weapon.Launcher;
                        wreck.ImpactDirection=-rig.North;
                    }
                    if (i>=75 && i<=leave-29)
                    {
                        float t=Mathf.SmoothStep(.8f,.2f,Mathf.InverseLerp(75,leave-30,i));
                        Point(new Vector2(t*Screen.width,.5f*Screen.height),left:i<=leave-30);
                    }
                    if (i>55 && i<leave)
                        Require(field.Following && !lens.orthographic && !field.View.DrawsUnseen() ?
                            null : $"{name} lost the rider or showed a hidden contact at {i}");
                    if (tank && !shot && game.Shots.Any(s=>s.Vehicle==team.Id && s.Side==1 && s.Weapon==Weapon.Cannon))
                    {
                        shot=true;
                        Debug.Log($"VIEW {name}: gun fired at frame {i}, moving at {team.Leader.Velocity.magnitude:F1} m/s");
                    }
                });
                Require(rig.OnField && start.Equals((rig.Focus,rig.Span,rig.Bearing,rig.Pivot)) ? null : name+" changed the field on return");
                Require(!tank || shot ? null : name+" did not fire the cannon");
                Debug.Log($"VIEW {name}: {team.Role} travelled {Vector2.Distance(team.Position,from):F1} m and returned to the original field");
            }

            // camp=China      that army's camp behind the menu, seen as the title sees it. x, y and span don't matter then.
            //                 eye=872,364,285 height=1.2 tilt=-4 fov=36 tank=x,ahead,heading carrier= support= beside=, and
            //                 squad= packs= things=Crate:x,ahead,heading,up with / between the places, try it out differently.
            //                 visit=1 is the second of the district's places
            IEnumerator Camping(string[] camped)
            {
                yield return Settle(site.At(site.Tank),24);
                while (!field.View.Pitch(site,Enum.Parse<Faction>(camped[0]))) yield return null;
                field.Act(Action.Pause);
                field.Video.UpdateLighting(map,site.Second,title:true);
                rig.RefreshHaze();
                for (int i=0;i<90;i++) { rig.CampShot(site,0); yield return null; }
                if (ask.TryGetValue("storm",out var coming))
                {
                    var wish=coming.Split(',').Select(Number).ToArray();
                    using var pace=new FilmPace();
                    field.View.Effects.Storm.Stage(wish[0]);
                    for (int i=0;i<wish[1]*30;i++)
                    {
                        Dusk();
                        rig.CampShot(site,0);
                        yield return null;
                        yield return Shoot($"{name}{i:000}",() => rig.CampShot(site,0));
                    }
                    field.View.Effects.Storm.Stage(null);
                }
                else yield return Shoot(name,() => rig.CampShot(site,0));
                field.Act(Action.Pause);
                field.View.Strike();
                rig.EndCampShot();
                at=site.Eye;
            }

            // units=clear     hold and turn a 14-unit formation, release and cancel a second press. units=report adds a reported tank.
            // -views "RedSalt Village 696 609 51 units=clear;RedSalt Seen 696 609 78 units=report"
            IEnumerator Formation(string[] wish)
            {
                string contact=wish[0];
                Require(contact is "clear" or "report" ? null : "Use units=clear or units=report");
                game.ReplayOpening();
                var roles=new[]{Role.Line,Role.Medic,Role.Tank,Role.Guard,Role.Tank,Role.AntiArmor,Role.Mortar,
                    Role.Sniper,Role.IFV,Role.Line,Role.Hauler,Role.Line,Role.Drone,Role.Guard};
                var party=new Group[roles.Length];
                for (int i=0;i<roles.Length;i++)
                {
                    var role=roles[i];
                    var start=at+new Vector2(-85-16*(i%3),(i/3-2)*17);
                    var team=game.StageCheck(1,role,start,game.ReplayCall(1,role));
                    party[i]=game.Groups[team.Id];
                }
                for (int i=0;i<60;i++) game.Tick();
                if (contact=="report")
                {
                    var enemy=game.StageCheck(-1,Role.Tank,Plot(at+Vector2.right*54,5));
                    game.OwnDesk.Receive(new Sighting(enemy.Leader,game.Ticks,party[0].Call),game.Ticks);
                }
                var view=at-Vector2.right*14-rig.North*3;
                Aim(view);
                yield return SettleSurvey();
                yield return Choose(party);
                var press=Vector2.zero;
                // A roof or a map label may be under the lens. Find the closest actual ground click.
                for (int i=0;i<49;i++)
                {
                    var point=at+new Vector2(Mathf.Cos(i*2.4f),Mathf.Sin(i*2.4f))*Mathf.Sqrt(i);
                    press=lens.WorldToScreenPoint(point.World(game.Map.GroundHeight(point)));
                    yield return PointFor(press);
                    if (!field.OverHud && field.Hovered==null && field.HoveredStructure==null &&
                        field.HoveredWork==null && !field.HoveredOrderTarget && !field.ShowTrench) break;
                    Require(i<48 ? null : name+" has no ground for the press");
                }
                const int down=9,turn=24,stop=66,release=77,again=101,cancel=113;
                int frame=0;
                var samples=new double[120];
                bool timed=Timings.On;
                Timings.On=true;
                try
                {
                    yield return Roll(name,samples.Length/30f,()=>view,()=>
                    {
                        int i=frame++;
                        // NoteFrame closes the previous update. Roll queues the next input at frame end.
                        if (i>=2) samples[i-2]=Timings.Last(Timings.Part.Preview);
                        if (i==turn || i==release || i==cancel)
                        {
                            Require(field.Aiming && hud.MoveSignCount==party.Length ? null : name+" lost the held formation");
                            if (i==turn)
                            {
                                int known=field.MovePreview.Count(m=>m.Threats.Count>0);
                                Require((known>0)==(contact=="report") ? null : $"{name}: {known} units have reports");
                            }
                        }
                        if (i==release+1) Require(!field.Aiming && hud.MoveSignCount==party.Length ? null : name+" lost the release");
                        if (i==release+17 || i==cancel+2)
                            Require(!field.Aiming && hud.MoveSignCount==0 ? null : name+" left stale places");
                        float angle=Mathf.Sin(Mathf.Clamp01((i-turn)/(float)(stop-turn))*Mathf.PI)*1.05f;
                        Vector2 heading=new(Mathf.Cos(angle),Mathf.Sin(angle));
                        var drag=lens.WorldToScreenPoint((field.AimPoint+heading*9).World(game.Map.GroundHeight(field.AimPoint)));
                        Point(i>=turn && i<=release ? (Vector2)drag : press,right:i>=down && i<release || i>=again && i<=cancel);
                        if (i==cancel || i==cancel+1)
                            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,i==cancel ?
                                new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.Escape) :
                                new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    });
                }
                finally { Timings.On=timed; }
                Require(samples[down]>0 && samples[release]>0 ? null : name+" has no preview timing");
                double idle=samples.Skip(2).Take(down-2).Average();
                void Cost(string phase,int first,int end)
                {
                    var window=samples.Skip(first).Take(end-first);
                    double mean=window.Average();
                    Debug.Log($"VIEW {name} {phase}: Preview {mean:F4} ms, idle {idle:F4}, added {mean-idle:F4}, max {window.Max():F4}, n={end-first}");
                }
                Cost("press",down,down+1);
                Cost("hold",down+1,turn);
                Cost("turn",turn,stop);
                Cost("release",release,release+1);
                Cost("+0.5s",release+16,again);
                Cost("cancel",cancel,cancel+1);
            }

            // Foundry Street 805 445 22 cost=60: one unmoving picture drawn 60 times. On a machine without a graphics card only the ratio of two versions counts.
            // cost=60,6 does it with six vehicles that were destroyed around the place five seconds before. cost=60,10,track does it with ten
            // tracked ones that have lost their left track, cost=60,10,whole with the same ten untouched.
            IEnumerator Cost(string[] amount)
            {
                yield return Settle(at,span);
                if (amount.Length>1)
                {
                    int pyres=int.Parse(amount[1]), rows=(pyres+2)/3;
                    bool thrown=amount.Contains("track"), whole=amount.Contains("whole");
                    var hulls=new List<Person>();
                    for (int k=0;k<pyres;k++)
                    {
                        var spot=Clear(game.Map,at+rig.Right*((k%3-1)*span*.42f)+rig.North*((k/3-(rows-1)*.5f)*span*.5f),
                            q => game.Map.ClearPlot(q,3) && hulls.All(h => (h.Position-q).sqrMagnitude>81));
                        var hull=Hull(new[]{Role.Tank,Role.IFV,thrown || whole ? Role.Badger : Role.Hauler}[k%3],spot,(rig.Right-rig.North*.4f).normalized);
                        hulls.Add(hull);
                    }
                    game.Tick();
                    yield return SettleSurvey();
                    foreach (var hull in hulls)
                    {
                        if (thrown) game.StageStop(hull.Team);
                        if (thrown || whole) continue;
                        hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                        (hull.ImpactWeapon,hull.ImpactDirection)=(Weapon.Launcher,-rig.North);
                    }
                    field.Act(Action.Pause);
                    using var pace=new FilmPace();
                    for (int i=0;i<150;i++) { Aim(at); yield return null; }
                    field.Act(Action.Pause);
                    Debug.Log($"VIEW {name}: {hulls.Count(h => !h.Mobile)} burning wrecks, {hulls.Count(h => h.Crew.TrackBroken)} broken tracks");
                }
                var probe=new Texture2D(1,1,TextureFormat.RGBA32,false);
                var took=new List<double>();
                double last=0;
                for (int i=-10;i<int.Parse(amount[0]);i++)
                {
                    // Reading one pixel back waits until the picture is finished.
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
                    if (i>0) took.Add((now-last)*1000);
                    last=now;
                }
                took.Sort();
                Debug.Log($"VIEW {name} cost: fastest {took[0]:F1} ms, tenth {took[took.Count/10]:F1}, middle {took[took.Count/2]:F1}, slowest tenth {took[took.Count*9/10]:F1}, mean {took.Average():F1}, {took.Count} pictures at {picture.width} by {picture.height}");
                yield return Shoot(name,() => Aim(at));
            }

            // RedSalt AirDefense 160 128 44 army=Union manpads=6 face=0 low=16 light=200
            // shots=2 brings a second helicopter, so the spare missile is loaded and fired too.
            // crew=5 keeps the picture on the two men, who carry the launcher 5 m to their post before the helicopters come. reach=31 is the distance to them.
            // manpads=60,AntiArmor does the same with an anti-tank crew: enemy tanks that hold their fire stand where the helicopters would come.
            IEnumerator Manpads(string[] play)
            {
                var right=rig.Right;
                var aside=Vector2.Perpendicular(right);
                var center=Plot(at,span*.5f);
                var trade=play.Length>1 ? Enum.Parse<Role>(play[1]) : Role.AirDefense;
                bool crew=ask.TryGetValue("crew",out var paces);
                float gap=ask.TryGetValue("reach",out var reach) ? Number(reach) : span*.7f;
                var post=crew ? center : center-right*(span*.35f);
                var guard=game.StageCheck(1,trade,crew ? post-right*Number(paces) : post);
                var gunner=guard.People[0];
                var mate=guard.People[1];
                gunner.ReplayFace(right);
                int wanted=ask.TryGetValue("shots",out var salvo) ? int.Parse(salvo) : 1;
                var pilots=new List<Person>();
                void Fly()
                {
                    for (int i=0;i<wanted;i++)
                    {
                        var pilot=game.StageCheck(-1,trade==Role.AirDefense ? Role.BlackHawk : Role.Tank,post+right*gap+aside*(24*i)).Leader;
                        pilot.ReplayFace(-right);
                        pilots.Add(pilot);
                        pilot.Team.HoldFire=true;
                        if (trade!=Role.AirDefense) continue;
                        Require(pilot.Accept(game.Map,post+right*(gap*.8f)+aside*(24*i),pilot.LastOrder+1) ? null : name+" refused flight");
                    }
                }
                Vector2 Subject() => crew ? (Drawn(gunner)+Drawn(mate))*.5f : center;
                if (!crew) Fly();
                yield return Settle(Subject(),span);
                if (crew) Require(game.Move(game.Groups[guard.Id],post) ? null : name+" refused the walk");
                field.Act(Action.Pause);
                int launch=-1,frame=-1;
                var launches=new List<int>();
                var closest=(metres:float.MaxValue,frame:-1);
                yield return Roll(name,Number(play[0]),Subject,() =>
                {
                    ++frame;
                    if (crew && pilots.Count==0 && game.Ticks>10 && !guard.People.Any(p => p.Walking) && frame>30)
                    {
                        Debug.Log($"VIEW {name} at the post in picture {frame}, the enemy comes");
                        Fly();
                    }
                    foreach (var shot in game.AllShots)
                        if (shot.Side==guard.Side && shot.Shooter==guard.Id && shot.Weapon==Weapon.Launcher && !launches.Contains(shot.Tick))
                        {
                            launches.Add(shot.Tick);
                            if (launch<0) launch=shot.Tick;
                            Debug.Log($"VIEW {name} missile {launches.Count} at tick {shot.Tick}, picture {frame}, {gunner.Ammo} ready");
                        }
                    // The second man hands the spare over halfway through the reload.
                    var (age,length,_)=gunner.Reloading((float)game.Ticks);
                    if (length<=0 || age<length*.48f || age>length*.52f) return;
                    float metres=Vector2.Distance(Drawn(gunner),Drawn(mate));
                    if (metres<closest.metres) closest=(metres,frame);
                },done:() => launches.Count>=wanted && ask.ContainsKey("empty") && game.Ticks-launches[^1]>Number(ask["empty"])*Production.TicksPerSecond);
                Require(launches.Count>=wanted ? null : $"{name} fired {launches.Count} of {wanted} missiles");
                var first=pilots[0];
                Require(launch>=0 && pilots.Any(p => p.Injuries>0 || p.Flight.Falling || !p.Mobile) ?
                    null : $"{name} no hit, launch {launch}, height {first.Flight.Height:F2}");
                if (closest.frame>=0) Debug.Log($"VIEW {name} handover: {closest.metres:F2} m between the two men in picture {closest.frame}");
                Debug.Log($"VIEW {name} {guard.Call} fired at tick {launch}, {first.Team.Vehicle.Build}, hits {first.Injuries}");
            }

            // sortie=7        follow a helicopter from its pad. portrait=attack or portrait=lift omits the enemy truck and holds
            //                 the requested lighting. Without portrait, stage the attack run or use ropes for a troop drop.
            //                 With portrait and across the camera stands still over open ground: the aircraft comes in from the left,
            //                 leaves the picture on the right, turns and leaves it on the left
            //                 downed=1.5 films it at cruising speed, and a missile hits its tail one and a half seconds into the film.
            //                 ropes rider=1 follows the first soldier on the left rope from the sill to the ground.
            //                 ropes zone stands the camera over the landing zone, so the helicopter flies in, drops and leaves the picture.
            //                 ropes cabin keeps the helicopter itself in the middle of the picture, with the squad in its cabin.
            // RedSalt Apache 0 0 22 sortie=20 army=Union turn=0 light=160
            // RedSalt Lift 180 132 32 sortie=32 ropes army=Union low=24 light=160
            // RedSalt Drop 180 132 60 sortie=40 ropes zone army=Union light=160
            // RedSalt Z8L 0 0 42 sortie=7 portrait=lift army=China light=450 still=0,6
            IEnumerator Airborne(string[] secondsInAir)
            {
                bool portrait=ask.TryGetValue("portrait",out var flightType);
                if (portrait) Require(!roping && (flightType is "attack" or "lift") ? null : name+" needs portrait=attack or portrait=lift without ropes");
                free|=portrait;
                var force=game.Company;
                var center=game.FindSite(force,Works.Helipad,force.Yard,0);
                Require(center.HasValue ? null : name+" has no room for a helipad");
                var pad=center.Value;
                var job=new Assignment { Type=Works.Helipad,Side=force.Side,Start=pad,End=pad };
                game.Map.ClearGrowth(job,game.Ticks);
                game.Complete(job);
                var aircraft=game.StageCheck(1,roping || flightType=="lift" ? Role.BlackHawk : Role.Apache,pad);
                var pilot=airborneSubject=aircraft.Leader;
                var outbound=(game.Map.Size.Center-pad).normalized;
                var cross=Vector2.Perpendicular(outbound);
                pilot.ReplayFace(outbound);
                var turnPoint=pad+outbound*24+cross*12;
                bool across=portrait && ask.ContainsKey("across"), turned=false;
                var watched=pad+outbound*60;
                Vector2 leftOut=watched-rig.Right*(span+20), rightOut=watched+rig.Right*(span+20);
                Section infantry=null;
                if (roping)
                {
                    infantry=game.StageCheck(1,Role.Line,pad+cross*14);
                    game.Tick();
                    var unit=game.Groups[aircraft.Id];
                    Require(game.Board(game.Groups[infantry.Id],unit));
                    Pass(90,() => infantry.Riding!=null && game.SeatsUsed(unit)!=0);
                    Require(infantry.Riding==aircraft && game.SeatsUsed(unit)>0 ? null : name+" failed to board");
                }
                else
                {
                    if (!portrait) game.StageCheck(-1,Role.Hauler,turnPoint+outbound*60).HoldFire=true;
                    aircraft.HoldFire=true;
                    game.Tick();
                }
                int frame=0;
                bool unloaded=false,departed=false,bothLines=false;
                Vector2 ahead=default;
                string descentTake=null;
                int struck=ask.TryGetValue("downed",out var downed) ? Mathf.RoundToInt(Number(downed)*30) : -1;
                void FlyTo(Vector2 destination) =>
                    Require(pilot.Accept(game.Map,destination,pilot.LastOrder+1) ? null : name+" refused flight");
                if (across)
                {
                    FlyTo(leftOut);
                    Require(Pass(60,() => (pilot.Position-leftOut).magnitude<=1) ? null : name+" never reached its start");
                }
                bool zone=roping && ask.ContainsKey("zone");
                yield return Settle(across ? watched : zone ? at : pad,span);
                if (ride) SelectRider(aircraft,0);
                field.Act(Action.Pause);
                // Keep the sun at the same hour on the pad and in flight.
                // The field clock still advances the rotor, wash and weather.
                float light=field.Phase;
                Vector2 Follow()
                {
                    if (portrait && ask.ContainsKey("light")) field.Video.UpdateLighting(game.Map.Layout.Id,light);
                    if (ride && rig.Arrived && pilot.Airborne)
                    {
                        var point=lens.WorldToViewportPoint(field.View.Member(game.Groups[aircraft.Id],0));
                        Require(point.z>0 && point.x>0 && point.x<1 && point.y>0 && point.y<1 ?
                            null : $"{name} framed the ground instead of the aircraft at {point}");
                    }
                    return across ? watched : zone ? at : struck>=0 ? Trailing(pilot) : Drawn(rider ?? pilot);
                }
                float flightLength=Number(secondsInAir[0]);
                if (struck>=0)
                {
                    FlyTo(pad+outbound*400);
                    using var pace=new FilmPace();
                    for (int i=0;i<60*30 && pilot.Velocity.magnitude<aircraft.Vehicle.Speed*.9f;i++) { Aim(Drawn(pilot)); yield return null; }
                    Require(pilot.Velocity.magnitude>=aircraft.Vehicle.Speed*.9f ? null : $"{name} only reached {pilot.Velocity.magnitude:F1} m/s");
                }
                yield return Roll(name,flightLength,Follow,() =>
                {
                    if (ride && frame==Mathf.RoundToInt(flightLength*30)-30) RideKey(UnityEngine.InputSystem.Key.Escape);
                    if (ride && frame==Mathf.RoundToInt(flightLength*30)-29) RideKey();
                    if (roping)
                    {
                        if (followLine!=0 && rider==null)
                            foreach (var man in infantry.People)
                                if (man.Descent?.Line==followLine) { rider=man; break; }
                        var unit=game.Groups[aircraft.Id];
                        if (frame++==30)
                        {
                            var roof=game.Map.StructureAt(at,0) is { RoofAccess:true } house ? house : null;
                            Require(roof!=null || game.Map.Routes.NearestReachable(at,at+outbound*24,Travel.Foot,out ahead,12) ?
                                game.DropOff(unit,new List<Group> { game.Groups[infantry.Id] },at,ahead,roof,false) : name+" has nowhere to send the squad");
                        }
                        unloaded|=pilot.HasRopers;
                        if (unloaded && infantry.Riding==null && !departed)
                        {
                            Require(game.Move(unit,pad) ? null : name+" refused departure");
                            departed=true;
                        }
                        // Check the painted rig, not just the seat count or the simulated altitude.
                        int left=0,right=0;
                        foreach (var man in infantry.People)
                            if (man.Descent is { } slide && slide.Rise>2 && slide.Rise<slide.Drop-2)
                            {
                                if (slide.Line==1) left++; else right++;
                                // The close camera can leave the rest of the squad outside the view.
                                if (rider!=null && rider!=man) continue;
                                if (man==rider && descentTake==null)
                                {
                                    descentTake=field.View.WatchTake(man).take;
                                    Debug.Log($"VIEW {name} rope {slide.Line} rider {man.Slot} playing {descentTake} frame {frame}");
                                }
                                var hips=field.View.TakeHips(man).y;
                                // Seen from inside the cabin the rope is out of the picture and nobody on it is posed.
                                Require(ask.ContainsKey("cabin") || hips>slide.Floor+slide.Rise-.5f && hips<slide.Floor+slide.Rise+2 ?
                                    null : $"{name} rider {man.Slot} hips {hips:F2} at boot height {slide.Floor+slide.Rise:F2}");
                            }
                        bothLines|=left>=2 && right>=2;
                        return;
                    }
                    if (struck>=0)
                    {
                        if (frame++!=struck) return;
                        // A missile from the camera's side, into the boom two fifths of the length behind the mast.
                        var mark=pilot.Position.World(pilot.Flight.Level+1.8f)-pilot.Facing.World(0)*(aircraft.Vehicle.Airframe.Length*.4f);
                        Debug.Log($"VIEW {name}: hit at {pilot.Velocity.magnitude:F1} m/s, {pilot.Flight.Height:F1} m up");
                        pilot.Wound(true,game.Ticks,aircraft.Durability,
                            source:new HitSource(null,Weapon.Launcher,mark-rig.North.World(0)*40-Vector3.up*20,mark));
                        Require(pilot.Flight.Falling ? null : name+" did not fall");
                        return;
                    }
                    if (across)
                    {
                        if (frame++==15) FlyTo(rightOut);
                        else if (!turned && (pilot.Position-rightOut).magnitude<=1) { turned=true; FlyTo(leftOut); }
                        return;
                    }
                    switch (frame++)
                    {
                        case 30: FlyTo(pad+outbound*38); break;
                        case 105: FlyTo(turnPoint); break;
                        case 189 when !portrait: aircraft.HoldFire=false; break;
                        case 270: aircraft.HoldFire=true; FlyTo(pad); break;
                    }
                });
                if (followLine!=0) Require(descentTake!=null ? null : name+" did not find its rope rider");
                if (roping) Require(departed && bothLines && infantry.Riding==null && infantry.People.All(p=>p.Carrier==null) ?
                    null : name+" did not complete the drop");
                Debug.Log($"VIEW {name} pad {pad}, height {pilot.Flight.Height:F2}, distance home {Vector2.Distance(pilot.Position,pad):F1}, rounds left {pilot.Ammo}, model {aircraft.Vehicle.Build}");
            }

            // drive=Tank,5    drive that unit for five seconds, filmed at 30 frames a second. drive=Tank,3,3 shows it standing for three seconds first.
            //                 drive=Tank,14,0,5 has a missile destroy it on the move, five seconds after it set off
            //                 worn=.3 leaves it that share of its strength
            IEnumerator Driving(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                float length=Number(wish[1]);
                var lane=(rig.Right-rig.North*.4f).normalized;
                at=Clear(game.Map,at,q => Enumerable.Range(-2,Mathf.CeilToInt(length*2)+4).All(i => game.Map.ClearPlot(q+lane*(i*6),5)));
                var hull=Hull(role,at,lane);
                var team=hull.Team;
                if (ask.TryGetValue("worn",out var left)) hull.Injuries=Mathf.CeilToInt(Profile.Durability(role)*(1-Number(left)));
                yield return Ready(at);
                if (wish.Length>2)
                {
                    int frames=0,off=Mathf.RoundToInt(Number(wish[2])*30);
                    int dies=wish.Length>3 ? off+Mathf.RoundToInt(Number(wish[3])*30) : -1;
                    float hitAt=0;
                    yield return Roll(name,length+Number(wish[2]),() => Trailing(hull),() =>
                    {
                        if (frames==off) Require(hull.Accept(game.Map,at+lane*(length*12+12),hull.LastOrder+1) ? null : name+" refused to drive");
                        if (frames++!=dies) return;
                        hitAt=hull.Velocity.magnitude;
                        hull.Wound(false,game.Ticks,damage:team.Durability);
                        Require(hull.Mobile ? name+": it still runs" : null);
                        (hull.ImpactWeapon,hull.ImpactDirection)=(Weapon.Launcher,-rig.North);
                    });
                    if (dies>=0) Debug.Log($"VIEW {name}: destroyed {wish[3]} s after setting off at {hitAt:F1} m/s of {team.Vehicle.Speed:F1}");
                    Debug.Log($"VIEW {name}: {team.Vehicle.Build} with {Profile.Durability(role)-hull.Injuries} of {Profile.Durability(role)} left stood {wish[2]} s and drove {Vector2.Distance(at,hull.Position):F0} m in {length} s");
                }
                else
                {
                    Require(game.Move(game.Groups[team.Id],at+lane*(length*12+12)) ? null : name+" refused to drive");
                    // The order reaches the driver by radio, so start on the first movement.
                    for (int i=0;i<600 && (hull.Position-at).sqrMagnitude<.25f;i++) yield return null;
                    Require((hull.Position-at).sqrMagnitude>=.25f ? null : name+" never set off");
                    using var pace=new FilmPace();
                    for (int i=0;i<length*30;i++)
                    {
                        Aim(hull.Position);
                        yield return null;
                        yield return Shoot($"{name}{i:000}");
                    }
                    Debug.Log($"VIEW {name}: {team.Vehicle.Build} drove {Vector2.Distance(at,hull.Position):F0} m in {length} s");
                }
            }

            // dig=8           an excavator cuts 30 m of trench, filmed for eight seconds from its third metre on.
            //                 dig=8,3 lets a missile hit it three seconds into the film, in the middle of its work.
            //                 dig=16,0,bend turns the trench by fifty degrees after twelve metres and begins five metres before the corner.
            IEnumerator Digging(string[] wish)
            {
                var along=rig.Right;
                bool bend=wish.Length>2 && wish[2]=="bend";
                List<Vector2> Cut(Vector2 q) => bend ? new(){ q,q+along*12,q+along*12+Person.Rotate(along,50)*16 } : new(){ q,q+along*30 };
                at=Clear(game.Map,at,q => Enumerable.Range(-2,8).All(i => game.Map.ClearPlot(q+along*(i*6),5)) &&
                    (!bend || Cut(q).Skip(1).All(c => game.Map.ClearPlot(c,8))) && game.CheckPath(Works.Trench,Cut(q))==null);
                var hull=Hull(Role.Mole,at-along*9,along);
                Require(game.Commission(Works.Trench,at,Cut(at),0));
                var job=game.WorksInProgress[^1];
                Require(Pass(60,() => job.Dug>=(bend ? 7 : 3)) && game.AssignedExcavator(job)?.Id==hull.Team.Id ? null : $"{name}: {game.ExcavatorStatus(job)}");
                yield return Ready(hull.Position);
                int hit=wish.Length>1 && Number(wish[1])>0 ? game.Ticks+(int)(Number(wish[1])*Production.TicksPerSecond) : int.MaxValue;
                Vector2 Watched()
                {
                    if (game.Ticks>=hit && hull.Mobile)
                    {
                        hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                        (hull.ImpactWeapon,hull.ImpactDirection)=(Weapon.Launcher,-rig.North);
                        Debug.Log($"VIEW {name}: hit at {game.Ticks}, {game.ExcavatorStatus(job)}");
                    }
                    // From close by the bucket at its work, not the machine.
                    return span<10 ? job.Along(job.Metres) : Trailing(hull);
                }
                yield return Roll(name,Number(wish[0]),Watched,done:() => job.Progress>=1);
                Debug.Log($"VIEW {name}: {hull.Team.Vehicle.Build} cut {job.Dug} m of {job.Length:F0}");
            }

            // fire=Guard,3    that squad fires at bare ground 40 m to its right. The first three strings of its heaviest gun, four pictures each
            IEnumerator Firing(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                var mark=rig.Right*40;
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,6) && game.Map.ClearPlot(q+mark,6) && game.Map.ClearView(q,1.2f,q+mark,.4f));
                var team=Squad(role,at,rig.Right);
                game.Tick();
                Require(game.SuppressAreaOrder(game.Groups[team.Id],at+mark,true));
                yield return Ready(at);
                int seen=game.Ticks, strings=0, next=0;
                // Three frames to a tick: a flash lasts less than one.
                using var pace=new FilmPace(3*Production.TicksPerSecond);
                var gunner=team.Leader;
                for (int i=0;i<30*Time.captureFramerate && strings<Number(wish[1]);i++)
                {
                    Aim(gunner.Position);
                    yield return null;
                    var round=game.Shots.Where(s => s.Tick>seen && s.Side==1).OrderByDescending(s => s.Weapon).Select(s => (Shot?)s).FirstOrDefault();
                    seen=game.Ticks;
                    // The squad needs a moment to get on line.
                    if (round is not { } shot || seen<next || shot.Weapon==Weapon.Rifle && i<6*Time.captureFramerate) continue;
                    gunner=team.People.OrderBy(p => (p.Position-shot.Muzzle.Ground()).sqrMagnitude).First();
                    for (int k=0;k<4;k++)
                    {
                        Aim(gunner.Position);
                        yield return Shoot($"{name}{strings}{"abcd"[k]}");
                        yield return null;
                    }
                    Debug.Log($"VIEW {name}: {shot.Weapon} of {game.Company.Faction}, muzzle {shot.Muzzle.y-game.Map.Elevation(gunner.Position):F2} m above the ground, {gunner.Stance}");
                    ++strings;
                    next=game.Ticks+Production.TicksPerSecond;
                }
                Require(strings>0 ? null : name+" never fired");
            }

            // rake=IFV,5      that vehicle's light cannon at the nearest house, which an enemy squad holds. The camera is on the wall it hits,
            //                 five seconds from its first round
            IEnumerator Raking(string[] wish)
            {
                // That vehicle fires at a house from forty metres. The camera is on the wall it hits, on the camera's side of the house.
                var (house,stand)=(from b in game.Structures
                    where b.CanAdapt && b.Stage==0 && b.Side==0 && b.Service==null && !b.Tower
                    orderby (b.Center-at).sqrMagnitude
                    from turn in new[]{30,-30,50,-50}
                    let q=b.Center+(Vector2)(Quaternion.Euler(0,0,turn)*-rig.North)*(40+b.Half.magnitude)
                    where game.Map.ClearPlot(q,6) && game.Map.ClearView(q,2.2f,Vector2.MoveTowards(b.Center,q,b.Half.magnitude+1),1.6f)
                    select (b,q)).First();
                at=Vector2.MoveTowards(house.Center,stand,house.Half.magnitude*.7f);
                // It only fires where somebody has been reported.
                var held=game.StageCheck(-1,Role.Line,house.Door);
                game.ReplayHold(held,house);
                Pass(90,() => held.People.All(p => p.AtPost));
                Require(house.Inside>0 ? null : $"{name}: nobody got into {house.Name}");
                foreach (var p in held.People) (p.Injuries,p.SpareMissiles)=(-1000,0);
                var team=game.StageCheck(1,Enum.Parse<Role>(wish[0]),stand);
                team.Leader.Injuries=-1000;
                team.ReplayFace((house.Center-stand).normalized);
                game.Tick();
                yield return Settle(at,span);
                Require(game.SuppressAreaOrder(game.Groups[team.Id],house.Center,true));
                int seen=game.Ticks;
                field.Act(Action.Pause);
                bool Fired() => game.Shots.Any(s => s.Tick>seen && s.Side==1 && s.Weapon==Weapon.Autocannon);
                for (int i=0;i<1800 && !Fired();i++) { Aim(at); yield return null; }
                Require(Fired() ? null : name+" never fired");
                yield return Roll(name,Number(wish[1]),() => at);
                var hits=game.Shots.Where(s => s.Tick>seen && s.Side==1 && s.Weapon==Weapon.Autocannon).ToArray();
                Debug.Log($"VIEW {name}: {hits.Length} rounds of {game.Company.Faction}'s {team.Vehicle.Build} at {house.Name} ({house.Model}), {hits.Count(s => s.Strike==Strike.Wall)} into its walls");
            }

            // zoom=90,180,6   from the first span to the second in six seconds, fifteen pictures a second
            IEnumerator Zooming(string[] spans)
            {
                var wish=spans.Select(Number).ToArray();
                yield return Settle(at,wish[0]);
                int last=Mathf.RoundToInt(wish[2]*15);
                using var pace=new FilmPace(15);
                for (int i=0;i<=last;i++)
                {
                    // The same step on screen for every picture, as a wheel zooms.
                    yield return FrameFor(at,wish[0]*Mathf.Pow(wish[1]/wish[0],i/(float)last),1);
                    yield return Shoot($"{name}{i:000}");
                }
                Debug.Log($"VIEW {name}: {last+1} pictures from {wish[0]:F0} to {wish[1]:F0} m");
            }

            // day=340,465,240 the light goes from the first second to the last in so many pictures, the camera stands still
            IEnumerator Daytime(string[] passing)
            {
                var wish=passing.Select(Number).ToArray();
                field.SetPhase(wish[0]);
                yield return Settle(at,span);
                for (int i=0;i<wish[2];i++)
                {
                    field.SetPhase(Mathf.Lerp(wish[0],wish[1],i/(wish[2]-1)));
                    yield return null;
                    yield return Shoot($"{name}{i:000}");
                }
                Debug.Log($"VIEW {name}: {wish[2]} pictures from second {wish[0]:F0} to {wish[1]:F0}");
            }

            // round=90,6      with inside, the camera turns that far around the house in that many seconds, 30 frames a second
            IEnumerator Rounding(string[] turning)
            {
                var wish=turning.Select(Number).ToArray();
                yield return Settle(at,span);
                int last=Mathf.RoundToInt(wish[1]*30);
                using var pace=new FilmPace();
                for (int i=0;i<=last;i++)
                {
                    Aim(at,round:wish[0]*i/last);
                    yield return null;
                    yield return Shoot($"{name}{i:000}");
                }
                Debug.Log($"VIEW {name}: {last+1} pictures over {wish[0]:F0} degrees");
            }

            // kill=Tank,70    that vehicle, its turret turned 70 degrees to the side, is destroyed: a picture just before, one of the dead hull while
            //                 the game still stands (Stopped, no fire on it yet), one of the hit and one five seconds later.
            //                 kill=Tank,180,low lays the barrel as low as it goes there, kill=Tank,70,Launcher lets a missile do it,
            //                 kill=Tank,70,Side sends that missile into the loaded side, so a turret that can be thrown is thrown.
            //                 hurt wounds the second man of the crew first, who then falls beside the hull while the others run,
            //                 film8 on the end films the first eight seconds, 30 frames a second, lead a second before the hit as well, flash the first second, 60 a second, burn25
            //                 eight more from 25 seconds after the hit
            IEnumerator Killing(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                at=Plot(at,9);
                bool loaded=wish.Contains("Side");
                // Whether a turret goes also depends on the vehicle's own number. The ones that would keep it wait at the yard.
                Person hull;
                do hull=game.StageCheck(1,role,game.Company.Yard).Leader;
                while (loaded && !FieldView.WreckOf(hull.Team.Vehicle.Build,Weapon.Launcher,true,hull.Key).model.EndsWith("Wreck"));
                hull.Previous=hull.Position=at;
                hull.ReplayFace((rig.Right-rig.North*.4f).normalized);
                bool low=wish.Contains("low");
                void Lay(float degrees)
                {
                    hull.TurretFacing=hull.PreviousTurret=(Vector2)(Quaternion.Euler(0,0,degrees)*hull.Facing);
                    // As if at something right beside the tank, so the barrel goes down as far as it is allowed to.
                    if (low && hull.Mobile) (hull.GunSlope,hull.LookUntil)=(-1,game.Ticks+Production.TicksPerSecond);
                }
                float first=Number(wish[1]);
                Lay(first);
                yield return Settle(at,span);
                using var pace=new FilmPace(Production.TicksPerSecond);
                string build=hull.Team.Vehicle.Build;
                var cradle=FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name==build+"_Cradle")
                    .OrderBy(t => (t.position.Ground()-at).sqrMagnitude).FirstOrDefault();
                float Barrel() => cradle ? Mathf.DeltaAngle(0,cradle.localEulerAngles.x) : float.NaN;
                float Turned() => Vector2.SignedAngle(hull.Facing,hull.TurretFacing);
                if (low)
                {
                    // The gunner's own drive takes the barrel down.
                    field.Act(Action.Pause);
                    for (int i=0;i<3*Production.TicksPerSecond;i++) { Lay(first); Aim(at); yield return null; }
                    field.Act(Action.Pause);
                }
                int living=wish.Contains("lead") ? 30 : 0;
                Aim(at);
                if (living==0) yield return Shoot(name+"Before");
                else
                {
                    Time.captureFramerate=30;
                    field.Act(Action.Pause);
                    for (int i=0;i<living;i++) { Lay(first); Aim(at); yield return null; yield return Shoot($"{name}{i:000}"); }
                }
                float side=Turned(), barrel=Barrel();
                if (wish.Contains("hurt")) hull.Crew.Wound(1);
                hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                Require(hull.Mobile ? name+": it still runs" : null);
                if (loaded || wish.Contains("Launcher"))
                    (hull.ImpactWeapon,hull.ImpactDirection,hull.LoadedSideLoss)=(Weapon.Launcher,-rig.North,loaded);
                if (living==0)
                {
                    for (int i=0;i<3;i++) { Aim(at); yield return null; }
                    yield return Shoot(name+"Stopped");
                    field.Act(Action.Pause);
                }
                // With still=.2,3,60 only those seconds after the hit.
                if (ask.TryGetValue("still",out var marks))
                {
                    yield return Roll(name,marks.Split(',').Max(Number)+.1f,() => at);
                    yield break;
                }
                // As many pictures as a screen shows, or the flash would fall between two of them.
                bool flash=wish.Contains("flash");
                int opening=flash ? 60 : 30;
                float reel=wish.Where(w => w.StartsWith("film")).Select(w => Number(w[4..])).FirstOrDefault();
                for (int i=0;i<=opening+30*(Mathf.Max(5,reel)-1);i++)
                {
                    Time.captureFramerate=i<opening ? opening : 30;
                    Aim(at);
                    yield return null;
                    if (i<30*reel) yield return Shoot($"{name}{living+i:000}");
                    else if (i==0) yield return Shoot(name+"Kill");
                    else if (flash && i<opening) yield return Shoot($"{name}Kill{i:00}");
                }
                yield return Shoot(name+"After");
                float ember=wish.Where(w => w.StartsWith("burn")).Select(w => Number(w[4..])).FirstOrDefault();
                for (float s=Mathf.Max(5,reel);s<ember;s+=1/30f) yield return null;
                if (ember>0) yield return Roll(name+"Burn",8,() => at);
                var rest=field.View.ReplayRig(game.Groups[hull.Team.Id]).Wreck;
                Debug.Log($"VIEW {name}: {build} at {at}, shown as {(rest ? rest.name : "the old hull")}, turret {side:F0} degrees off the hull before the hit, {Turned():F0} after it, barrel {barrel:F1} degrees up before it");
            }

            // aloft=Apache,4  what that many aircraft cost a frame at 60 pictures a second. One place and one camera four times: empty, with them parked,
            //                 to and fro in the air, and once they have flown off. Every frame is drawn. The log has the medians of the main thread,
            //                 the drawing thread and the game's own work, and the difference to the empty place
            IEnumerator AloftCost(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                int count=int.Parse(wish[1]),length=wish.Length>2 ? int.Parse(wish[2]) : 360;
                at=Plot(at,24);
                yield return Ready(at);
                int pace=Time.captureFramerate;
                bool timed=Timings.On;
                // A tick every third frame, however long this machine draws.
                (Time.captureFramerate,Timings.On)=(60,true);
                var latest=new FrameTiming[1];
                var crews=new List<(Section team,Vector2 post)>();
                var medians=new Dictionary<string,double[]>();
                IEnumerator Cost(string state)
                {
                    var rows=Enumerable.Range(0,4).Select(_ => new List<double>()).ToArray();
                    for (int i=-30;i<length;i++)
                    {
                        if (state=="flying" && (i+30)%120==0)
                            foreach (var (team,post) in crews)
                                Require(game.Move(game.Groups[team.Id],post+rig.Right*((i+30)/120%2==0 ? 14 : -14)) ? null : name+" refused flight");
                        pendingStill=() => Capture(picture);
                        yield return posed;
                        FrameTimingManager.CaptureFrameTimings();
                        if (i<0 || FrameTimingManager.GetLatestTimings(1,latest)==0) continue;
                        rows[0].Add(latest[0].cpuMainThreadFrameTime);
                        rows[1].Add(latest[0].cpuRenderThreadFrameTime);
                        rows[2].Add(Timings.Last(Timings.Part.View));
                        rows[3].Add(Timings.Last(Timings.Part.Simulation));
                    }
                    Require(rows[0].Count>length/2 ? null : $"{name}: only {rows[0].Count} frame times while {state}");
                    medians[state]=rows.Select(r => r.OrderBy(v => v).ElementAt(r.Count/2)).ToArray();
                    Debug.Log($"VIEW {name} {state}: main thread {Stats(rows[0].ToArray())} | drawing thread {Stats(rows[1].ToArray())} | "+
                        $"view {Stats(rows[2].ToArray())} mean {rows[2].Average():F3} | rules {Stats(rows[3].ToArray())} mean {rows[3].Average():F3}");
                    yield return Shoot(name+char.ToUpperInvariant(state[0])+state[1..]);
                }
                yield return Cost("empty");
                for (int i=0;i<count;i++)
                {
                    var post=at+rig.Right*((i%2-.5f)*30)+rig.North*((i/2-(count-1)/2*.5f)*30);
                    var team=game.StageCheck(1,role,post);
                    team.HoldFire=true;
                    crews.Add((team,post));
                }
                Pass(2);
                yield return Cost("parked");
                foreach (var (team,post) in crews) Require(game.Move(game.Groups[team.Id],post+rig.Right*14) ? null : name+" refused flight");
                Pass(20,() => crews.All(c => c.team.Leader.Airborne && c.team.Leader.Velocity==default));
                Require(crews.All(c => c.team.Leader.Airborne) ? null : name+" stayed on the ground");
                Debug.Log($"VIEW {name}: {count} {crews[0].team.Vehicle.Build} hover {string.Join(", ",crews.Select(c => c.team.Leader.Flight.Height.ToString("F1")))} m up");
                yield return Cost("flying");
                var away=(game.Map.Size.Center-at).normalized*450;
                foreach (var (team,post) in crews) Require(game.Move(game.Groups[team.Id],game.Map.Size.Clamp(post+away,30)) ? null : name+" refused to leave");
                Require(Pass(60,() => crews.All(c => (c.team.Leader.Position-at).sqrMagnitude>=250*250)) ? null : name+" never left");
                yield return Cost("gone");
                (Time.captureFramerate,Timings.On)=(pace,timed);
                field.Act(Action.Pause);
                string Extra(string state) => string.Join(", ",new[]{"main thread","drawing thread","view","rules"}.Select((what,k) =>
                    $"{what} {medians[state][k]-(medians["empty"][k]+medians["gone"][k])*.5:+0.00;-0.00} ms"));
                Debug.Log($"VIEW {name}: {count} {role} against the empty place, medians: parked {Extra("parked")}; flying {Extra("flying")}; "+
                    $"empty wandered by {Math.Abs(medians["empty"][0]-medians["gone"][0]):F2} and {Math.Abs(medians["empty"][1]-medians["gone"][1]):F2} ms");
            }

            // volley=Himars,front    a live battery mission. Use side for a broadside. volley=TOS1A,front,hit destroys it after its second round
            IEnumerator Volley(string[] wish)
            {
                var model=CourseVehicle(wish[0]);
                var axis=wish.Contains("front") ? rig.Right : rig.North;
                var offset=axis*((model.MinRange+model.MaxRange)*.5f);
                at=Clear(game.Map,at,q=>game.Map.ClearPlot(q,12) && game.Map.Size.Inside(q+offset,45));
                var battery=game.StageCheck(1,model,at);
                battery.Leader.ReplayAt(at,rig.Right);
                game.Tick();
                Require(game.FireMission(game.Groups[battery.Id],at+offset));
                Require(Pass(60,() => battery.LaidAt>=0) ? null : name+" did not deploy");
                while (game.Ticks<battery.LaidAt-2*Production.TicksPerSecond) game.Tick();
                yield return Settle(at,span);
                int initial=battery.Leader.Ammo, struck=0;
                bool hit=wish.Contains("hit");
                void Strike()
                {
                    var hull=battery.Leader;
                    if (!hit || struck>0 || initial-hull.Ammo<2) return;
                    struck=game.Ticks;
                    hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                    (hull.ImpactWeapon,hull.ImpactDirection)=(Weapon.Launcher,-rig.North);
                }
                field.Act(Action.Pause);
                // The gun's own reload clock can put the final round past seven seconds.
                yield return Roll(name,60,()=>at,Strike,done:()=>struck>0 ? game.Ticks>=struck+6*Production.TicksPerSecond :
                    initial-battery.Leader.Ammo>=model.MissionRounds && game.Ticks>=battery.Leader.MortarFireUntil+Production.TicksPerSecond);
                int fired=initial-battery.Leader.Ammo;
                Require(hit ? struck>0 ? null : name+" never fired twice" : fired==model.MissionRounds ? null : $"{name} fired {fired} of {model.MissionRounds}");
                Debug.Log($"VIEW {name}: {battery.Vehicle.Build} fired {fired} of {model.MissionRounds}{(hit ? ", destroyed while firing" : "")}");
            }

            // pod             an empty HIMARS beside a loaded supply truck, from the start of the handover
            IEnumerator Pod(string[] _)
            {
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,14) && (q-game.Map.Layout.home).sqrMagnitude>100*100);
                var rack=game.StageCheck(1,Role.Himars,at).Leader;
                var truck=game.StageCheck(1,Role.Hauler,at+rig.North*7);
                rack.ReplayAt(at,rig.Right);
                truck.Leader.ReplayAt(at+rig.North*7,rig.Right);
                truck.Reserve=truck.Capacity;
                rack.Ammo=0;
                for (int i=0;i<40 && rack.SupplySeen<0;i++) game.Tick();
                Require(rack.SupplySeen>=0 && rack.SupplyFrom==truck.Leader.Key ? null : name+" did not begin the handover");
                yield return Ready(at);
                var pod=field.View.ReplayRig(game.Groups[rack.Team.Id]).Emitter;
                var seated=pod.localPosition;
                float reach=0;
                yield return Roll(name,Person.HandoverTicks*Skirmish.Step+2,()=>at-rig.Right*2,
                    ()=>reach=Mathf.Max(reach,seated.z-pod.localPosition.z));
                Require(reach>5 && Vector3.Distance(pod.localPosition,seated)<.01f && rack.Ammo>0 && truck.Reserve<truck.Capacity
                    ? null : $"{name} did not replace the pod, reach {reach:F2} m");
                Debug.Log($"VIEW {name}: {rack.Ammo} rockets, {truck.Capacity-truck.Reserve} stores used");
            }

            // course=Tank,14  that vehicle drives through a shell hole in the middle of the picture, turns round and comes back, filmed for 14
            //                 seconds at 15 pictures a second
            IEnumerator Course(string[] wish)
            {
                bool measure=ask.TryGetValue("contact",out var traceMode);
                var lane=measure ? rig.Right : (rig.Right-rig.North*.25f).normalized;
                bool slope=ask.TryGetValue("grade",out var grade);
                var axis=grade=="across" ? Vector2.Perpendicular(lane) : lane;
                float Rise(Vector2 q) => grade=="lip" ? game.Map.Natural(q+lane)-game.Map.Natural(q) :
                    (game.Map.Natural(q+axis*3)-game.Map.Natural(q-axis*3))/6;
                bool Fits(Vector2 q) => !slope || Mathf.Abs(Rise(q)-(grade=="lip" ? .12f : Mathf.Tan(12*Mathf.Deg2Rad)))<.006f;
                at=Clear(game.Map,at,q => Fits(q) && Enumerable.Range(-5,11).All(i => game.Map.ClearPlot(q+lane*(i*7),6)));
                if (slope) Debug.Log($"VIEW {name}: {grade} at {at}, rise {Rise(at):F4} m/m");
                else
                {
                    int holes=game.Map.Craters.Holes.Count;
                    game.Crater(at.World(game.Map.CollisionFloor(at)),BlastCharge.Howitzer);
                    Require(!measure || game.Map.Craters.Holes.Count>holes ? null : name+" failed to stamp the course crater");
                }
                var hull=Hull(CourseVehicle(wish[0]),at-lane*24,lane);
                var team=hull.Team;
                bool follow=measure || ask.ContainsKey("follow");
                yield return Ready(follow ? hull.Position : at);
                var group=game.Groups[team.Id];
                using var trace=measure ? new RunningTrace(group,name,traceMode=="only") : null;
                Require(game.Move(group,at+lane*22) ? null : name+" refused to drive");
                var home=hull.Position;
                if (!measure)
                {
                    for (int i=0;i<600 && (hull.Position-home).sqrMagnitude<.25f;i++) yield return null;
                    Require((hull.Position-home).sqrMagnitude>=.25f ? null : name+" never set off");
                }
                int pictures=0;
                using var pace=new FilmPace();
                float past=float.MaxValue;
                bool back=false,crossed=false;
                string told="";
                for (int i=0;i<Number(wish[1])*30;i++)
                {
                    if (!back)
                    {
                        past=Mathf.Min(past,Vector2.Distance(hull.Position,at));
                        crossed |= Vector2.Dot(hull.Position-at,lane)>0;
                    }
                    if (!back && !hull.Walking && (hull.Position-at-lane*22).sqrMagnitude<8*8)
                    {
                        back=game.Move(group,at+Vector2.Perpendicular(lane)*9-lane*16);
                        told=$", stood after {i/30f:F1} s and turned back";
                    }
                    Aim(follow ? measure ? Drawn(hull) : hull.Position : at);
                    yield return null;
                    if (measure)
                    {
                        if (traceMode=="only") yield return posed;
                        else yield return Shoot($"{name}{pictures++:000}",()=>Aim(Drawn(hull)));
                        trace.Sample(i,back);
                        continue;
                    }
                    if (i%2!=0) continue;
                    yield return Shoot($"{name}{pictures++:000}");
                }
                Require(!measure || crossed && past<3 ? null : $"{name} missed the crossing, closest approach {past:F2} m");
                Debug.Log($"VIEW {name}: {team.Vehicle.Build}, {pictures} pictures, {past:F1} m from the course centre at the nearest{told}");
            }

            // duel=Tank,front    a forward shot and reply, side for broadside. Add ,light for a pickup or ,aux for the second cannon.
            // hit=Tank,side   one round of an enemy tank 42 m to its right hits that vehicle: three seconds from half a second before the shot. Its bow
            //                 points towards the camera, with hit=Tank,front at the gun. Add ,live for normal damage instead of a protected hull.
            //                 hit=Tank,side,miss lets the round go past it
            IEnumerator Duel(string[] wish)
            {
                // A second of quiet, one round, three seconds after it, and one hit the vehicle survives. Its bow points towards the
                // camera and its gun to the side, so the hull rolls. The camera stays on it. With look only two pictures are saved,
                // with crew the other one goes on firing until nobody in the hull is fit.
                // With hit it never fires itself and the film is only the enemy's one round.
                bool struck=ask.ContainsKey("hit"), front=wish.Contains("front");
                bool live=struck && wish.Contains("live");
                Vector2 way=(rig.Right+rig.North*.35f).normalized, ahead=front ? way : (rig.Right*.35f-rig.North).normalized;
                bool wide=wish.Contains("miss");
                // A tank gun hits a standing tank at 42 m every time. For a miss the other one stands where the law gives it one round in ten.
                float gap=42;
                for (var build=Profile.Roster[(int)Enum.Parse<Role>(wish[0])].VehicleFor(game.Company.Faction);
                    wide && gap<400 && Laws.StationaryChance(Weapon.Cannon,gap,build,ahead,-way)>.9f;) gap+=6;
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,8) && game.Map.ClearPlot(q+way*gap,6) && game.Map.ClearView(q,2.2f,q+way*gap,1.4f));
                var hull=Hull(Enum.Parse<Role>(wish[0]),at,ahead);
                var team=hull.Team;
                // The second cannon engages soft targets. The SPG pickup can answer armour.
                bool auxiliary=wish.Contains("aux");
                int aux=auxiliary && team.Vehicle.Secondary!=null ? Array.FindIndex(team.Vehicle.Secondary,g=>g.Id==VehicleMount.Aux) : -1;
                Require(!auxiliary || !struck && aux>=0 ? null : name+" needs an auxiliary cannon");
                var enemy=auxiliary ? Role.SPG9 : wish.Contains("light") ? Role.Warden : Role.Tank;
                var other=Hull(enemy,at+way*gap,-way,-1);
                var foe=other.Team;
                foreach (var p in foe.People.Concat(team.People))
                {
                    if (!live) p.Injuries=-1000;
                    (p.NextRound,p.SpareMissiles)=(int.MaxValue,0);
                    for (int i=0;i<(p.Stations?.Length ?? 0);i++)
                    {
                        if (p.Team==foe || auxiliary && i!=aux || p.Team.Vehicle.Secondary[i].Weapon==Weapon.Launcher)
                            p.Stations[i].Ammo=0;
                        else if (auxiliary) p.Stations[i].Ready=int.MaxValue;
                    }
                }
                Pass(3);
                // A slow turret can still be traversing after both vehicles have acquired targets.
                if (!struck && hull.Target==other)
                {
                    if (team.Vehicle.Gun is { Traverse:>0 } gun)
                        for (int i=hull.SwingTicks(hull.LookFacing)+gun.SettleTicks;i>0;i--) game.Tick();
                }
                yield return Settle(at,span);
                Require((struck || hull.Target==other) && other.Target==hull ? null : name+": the two never laid their guns on each other");
                float offBow=Vector2.Angle(hull.TurretFacing,hull.Facing);
                Require(struck || (front ? offBow<15 : offBow>75) ? null : $"{name}: the gun points {offBow:F0} degrees off the bow");
                field.Act(Action.Pause);
                bool look=wish.Length>1 && wish[1]=="look", crew=wish.Length>1 && wish[1]=="crew";
                int start=game.Ticks,prior=start,shot=-1,reply=-1,hit=-1,wounds=hull.Injuries,pictures=0;
                if (auxiliary) hull.Stations[aux].Ready=start+Production.TicksPerSecond+1;
                using var pace=new FilmPace();
                var fired=new List<string>();
                Vector2 middle=at+way*2;
                // Two of the gunner's rolls go into loading and the third one decides whether the round hits. This film needs one that does,
                // or one that surely does not. The next two then say how far off it goes and to which side: close, past the bow of a
                // hull that points at him and over the turret of one that stands across.
                bool Fits(uint dice)
                {
                    for (int i=0;i<2;i++) Dice.Roll(ref dice);
                    float aim=Dice.Roll(ref dice);
                    return !wide ? aim<.05f : aim>.97f && Dice.Roll(ref dice)<.1f && Mathf.Abs(Dice.Roll(ref dice)-(front ? .5f : .25f))<.02f;
                }
                uint lucky=1;
                while (struck && !Fits(lucky)) lucky++;
                int hitFrames=live ? 180 : 90;
                for (int i=0;struck ? i<hitFrames : i<450 && (hit<0 || game.Ticks<hit+30);i++)
                {
                    if (struck)
                    {
                        hull.NextRound=int.MaxValue;
                        if (reply<0) other.DrawState=lucky;
                    }
                    else if (shot<0 && !auxiliary) hull.NextRound=game.Ticks<start+Production.TicksPerSecond ? int.MaxValue : 0;
                    else if (game.Ticks>=shot+Production.TicksPerSecond) hull.NextRound=int.MaxValue;
                    other.NextRound=(struck ? reply<0 && game.Ticks>=start+Production.TicksPerSecond/2 :
                        shot>=0 && (crew ? !team.Wiped : reply<0) && game.Ticks>=shot+3*Production.TicksPerSecond) ? 0 : int.MaxValue;
                    Aim(middle);
                    yield return null;
                    foreach (var round in game.Shots.Where(o => o.Tick>prior && o.Side==1 && o.Vehicle==team.Id))
                    {
                        Require(!auxiliary || round.Mount==VehicleMount.Aux ? null : name+" fired the wrong barrel");
                        if (shot<0) shot=round.Tick;
                        fired.Add($"{round.Mount} {(round.Tick-start)*Skirmish.Step:F2}");
                    }
                    if (reply<0 && game.Shots.Any(o => o.Tick>prior && o.Side==-1)) reply=game.Ticks;
                    if (hit<0 && hull.Injuries!=wounds) hit=game.Ticks;
                    if (hit>=0 && game.Ticks>prior && game.Ticks<hit+12)
                        Debug.Log($"VIEW {name}{pictures:000}: {game.Ticks-hit} ticks after the hit, {hull.Health}, {hull.Injuries-wounds} damage, crew hurt {hull.Crew.Wounds:X}, "+
                            $"{(team.Wiped ? "abandoned" : "crewed")}{(team.Safe ? ", safe" : "")}{(hull.Recovered ? ", recovered" : "")}, drawn as {field.View.WatchPose(hull)}, "+
                            $"at {hull.Position.x:F2} {game.Map.Natural(hull.Position):F2} {hull.Position.y:F2}");
                    prior=game.Ticks;
                    if (!look || i==20 || shot>=0 && game.Ticks==shot+1 && pictures==1) yield return Shoot($"{name}{pictures++:000}",()=>Aim(middle));
                    if (look && pictures==2) break;
                }
                if (live) Debug.Log($"VIEW {name}: normal damage, {hull.Health}, {hull.Injuries-wounds} damage, drawn as {field.View.WatchPose(hull)}");
                if (struck)
                    foreach (var round in game.Shots.Where(o => o.Tick>=start && o.Side==-1))
                        Debug.Log($"VIEW {name}: {(wide ? "a miss" : "a hit")} by the dice, {round.Weapon} fired {(round.Tick-start)*Skirmish.Step:F2} s, lands {(round.LandingTick-start)*Skirmish.Step:F2} s, strikes {round.Strike}, "+
                            $"{Vector2.Dot(round.Impact.Ground()-hull.Position,-way):F1} m behind the middle of the hull and {Vector2.Dot(round.Impact.Ground()-hull.Position,Vector2.Perpendicular(way)):F1} m beside it, {round.Impact.y-game.Map.Natural(round.Impact.Ground()):F1} m up, {hull.Injuries-wounds} damage");
                Require((shot>=0 || struck && reply>=0) && (look || wide || hit>=0) ? null : $"{name}: fired {shot}, answered {reply}, hit {hit}");
                Require(wide && hit>=0 ? $"{name}: the miss from {gap:F0} m hit the hull" : null);
                Debug.Log($"VIEW {name}: {team.Vehicle.Build}, {pictures} pictures; own rounds at {string.Join(", ",fired.Take(24))} s, {(hit<0 ? "unharmed, the enemy fired" : "hit")} at {((hit<0 ? reply : hit)-start)*Skirmish.Step:F2} s");
            }

            IEnumerator Sprint(string[] wish)
            {
                // Half a second of standing, off at full power, a turn of sixty degrees, a hard stop and two seconds of settling.
                // The camera goes along at its side and, after the turn, slightly in front. With look only the turn is saved.
                Vector2 Way(float degrees) => rig.Right*Mathf.Cos(degrees*Mathf.Deg2Rad)+rig.North*Mathf.Sin(degrees*Mathf.Deg2Rad);
                Vector2 way=Way(25), turned=Way(-35);
                at=Clear(game.Map,at,q => Enumerable.Range(0,5).All(i => game.Map.ClearPlot(q+way*(i*7),7)) && Enumerable.Range(1,6).All(i => game.Map.ClearPlot(q+way*20+turned*(i*7),8)));
                var hull=Hull(CourseVehicle(wish[0]),at,way);
                var team=hull.Team;
                if (wish.Contains("riders"))
                {
                    var riders=BoardSquad(team);
                    Pass(2);
                    Require(riders.People.All(p => p.Aboard) ? null : name+" lost a rider before departure");
                }
                else game.Tick();
                yield return Settle(at,span);
                using var trace=ask.TryGetValue("contact",out var traceMode) ? new RunningTrace(game.Groups[team.Id],name,traceMode=="only") : null;
                field.Act(Action.Pause);
                bool look=wish.Length>1 && wish[1]=="look";
                int start=game.Ticks,leg=0,since=start,pictures=0,number=hull.LastOrder;
                using var pace=new FilmPace();
                float fastest=0,top=0;
                var told=new List<string>();
                void Next(string what) { leg++; since=game.Ticks; told.Add($"{what} at {(game.Ticks-start)*Skirmish.Step:F1} s with {hull.Velocity.magnitude:F1} m/s"); }
                for (int i=0;i<900 && !(leg==4 && game.Ticks>=since+40);i++)
                {
                    float speed=hull.Velocity.magnitude;
                    if (speed>fastest+.02f) (fastest,top)=(speed,game.Ticks);
                    if (leg==0 && game.Ticks>=start+10 && hull.Accept(game.Map,at+way*60,++number)) Next("off");
                    else if (leg==1 && speed>2 && (game.Ticks>top+6 || game.Ticks>=since+60) && hull.Accept(game.Map,hull.Position+turned*60,++number)) Next("turning");
                    else if (leg==2 && (Vector2.Angle(hull.Facing,turned)<6 || game.Ticks>=since+100) && hull.Accept(game.Map,hull.BrakePoint(game.Map.Routes),++number)) Next("stopping");
                    else if (leg==3 && speed<.05f) Next("standing");
                    Aim(Drawn(hull));
                    yield return null;
                    if (traceMode=="only") yield return posed;
                    else if (!look || leg==2 && game.Ticks==since+14 && pictures==0) yield return Shoot($"{name}{pictures++:000}",() => Aim(Drawn(hull)));
                    trace?.Sample(i);
                    if (look && pictures==1) break;
                }
                Require(look || leg==4 ? null : $"{name}: only got as far as {string.Join(", ",told)}");
                Debug.Log($"VIEW {name}: {team.Vehicle.Build}, {pictures} pictures; {string.Join(", ",told)}; fastest {fastest:F1} m/s");
            }

            // crew=Warden     the man at that vehicle's open gun in one take: it drives up, stops, the gun swings round and fires, a rifleman
            //                 shoots past him from behind, he goes down, and on the order to fire he comes up again. The log has the second
            //                 of each. Take the army with army=, it needs a vehicle with an open gun
            IEnumerator Crewed(string[] manned)
            {
                const int perSecond=Production.TicksPerSecond;
                const float run=22;
                Vector2 way=rig.Right, ahead=(-rig.North-way*.3f).normalized*45, behind=(rig.North*.35f-way).normalized*60;
                at=Clear(game.Map,at,q => Enumerable.Range(0,5).All(i => game.Map.ClearPlot(q-way*(i*run/4),7)) &&
                    new[]{ahead,behind}.All(to => game.Map.ClearPlot(q+to,5) && game.Map.ClearView(q,2.2f,q+to,1.4f)));
                var hull=Hull(CourseVehicle(manned[0]),at-way*run,way);
                var team=hull.Team;
                Require(team.Vehicle.OpenSeats.Length>0 && !team.Vehicle.OpenSeats[0].Passenger ? null : $"{name}: no open gun on {team.Vehicle.Build}");
                int seat=team.Vehicle.OpenSeats[0].Seat;
                team.DirectFire(game.Ticks,hold:true);
                Section Enemy(Vector2 to)
                {
                    var squad=Squad(Role.Line,at+to,-to.normalized,-1);
                    squad.DirectFire(game.Ticks,hold:true);
                    return squad;
                }
                Enemy(ahead);
                game.Tick();
                yield return Ready(hull.Position);
                // This take is about going down, so the shots at him have to be misses: high first rolls, a new state for every round.
                uint dice=0;
                uint Wide()
                {
                    while (true)
                    {
                        uint state=++dice;
                        if (Dice.Roll(ref state)>.97f && Dice.Roll(ref state)>.97f && Dice.Roll(ref state)>.97f) return dice;
                    }
                }
                Section rifles=null;
                int start=game.Ticks,since=start,seen=start,beat=0,own=0,theirs=0;
                float lowest=1;
                var told=new List<string>();
                void Next(string what) { beat++; since=game.Ticks; told.Add($"{what} {(game.Ticks-start)*Skirmish.Step:F1}"); }
                void Direct()
                {
                    int fired=game.Shots.Count(o => o.Tick>seen && o.Side==1 && o.Vehicle==team.Id);
                    int answered=game.Shots.Count(o => o.Tick>seen && o.Side==-1);
                    (own,theirs,seen)=(own+fired,theirs+answered,game.Ticks);
                    float rise=Person.ReadRise(hull.CrewPositions,seat);
                    int passed=game.Ticks-since;
                    if (beat==0 && passed>=perSecond/2 && hull.Accept(game.Map,at,hull.LastOrder+1)) Next("off");
                    else if (beat==1 && passed>perSecond && hull.Velocity.sqrMagnitude<.0025f) Next("stopped");
                    else if (beat==2 && passed>=perSecond/2) { team.DirectFire(game.Ticks); Next("gun free"); }
                    else if (beat==3 && fired>0) Next("fires");
                    else if (beat==4 && passed>=3*perSecond)
                    {
                        team.DirectFire(game.Ticks,hold:true);
                        rifles=Enemy(behind);
                        rifles.DirectFire(game.Ticks);
                        Next("holds");
                    }
                    else if (beat==5 && game.Ticks<hull.ShelterCrewUntil) Next("shot at");
                    else if (beat==6 && rise==0) Next("down");
                    else if (beat==7 && passed>=2*perSecond) { rifles.DirectFire(game.Ticks,hold:true); team.DirectFire(game.Ticks); Next("fire order"); }
                    else if (beat==8 && rise==1) Next("up");
                    else if (beat==9 && fired>0) Next("fires again");
                    lowest=Mathf.Min(lowest,rise);
                    if (rifles==null) return;
                    // One rifle is enough. It gets the next miss whenever it has fired.
                    for (int i=1;i<rifles.People.Length;i++) rifles.People[i].NextRound=int.MaxValue;
                    if (answered>0 || dice==0) rifles.Leader.DrawState=Wide();
                }
                yield return Roll(name,60,() => Drawn(hull),Direct,done:() => beat==10 && game.Ticks>=since+2*perSecond);
                Require(beat==10 && !hull.Crew.Hurt(seat) ? null : $"{name}: the gunner is {(hull.Crew.Hurt(seat) ? "hit" : "fit")}, lowest {lowest:F2}, {own} own rounds, {theirs} at him, got as far as {string.Join(", ",told)} s");
                Debug.Log($"VIEW {name}: {team.Vehicle.Build}, {own} own rounds, {theirs} at him; {string.Join(", ",told)} s");
            }

            // board=IFV,12    a squad climbs into that vehicle, seen from behind it, 12 seconds from the first man at its tail, ten pictures a second
            IEnumerator Boarding(string[] wish)
            {
                at=Plot(at,14);
                // Its tail towards the camera and to the left.
                var hull=Hull(Enum.Parse<Role>(wish[0]),at,(rig.Right+rig.North).normalized);
                var vehicle=hull.Team;
                var squad=game.StageCheck(1,Role.Line,at-hull.Facing*13);
                game.Tick();
                yield return Settle(at,span);
                var refusal=game.Board(game.Groups[squad.Id],game.Groups[vehicle.Id]);
                Require(refusal==null ? null : $"{name}: {refusal}");
                field.Act(Action.Pause);
                int Aboard() => squad.People.Count(p => p.Aboard);
                int pictures=0;
                using var pace=new FilmPace();
                for (int i=0;i<60*30 && Aboard()==0 && squad.People.Min(p => (p.Position-hull.Position).sqrMagnitude)>5.5f*5.5f;i++) yield return null;
                for (int i=0;i<Number(wish[1])*30;i++)
                {
                    Aim(hull.Position);
                    yield return null;
                    if (i%3==0) yield return Shoot($"{name}{pictures++:000}");
                }
                Debug.Log($"VIEW {name}: {vehicle.Vehicle.Build}, {Aboard()} of {squad.People.Length} aboard after {pictures} pictures");
            }

            // late=Tank,60    an enemy's vehicle is destroyed where nobody sees it. Then a squad appears 60 m from it: the two seconds in which it sees it
            IEnumerator FirstSight(string[] wish)
            {
                var role=Enum.Parse<Role>(wish[0]);
                float apart=Number(wish[1]);
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,9) && game.Map.ClearPlot(q-rig.Right*apart,5) && game.Map.ClearView(q-rig.Right*apart,1.5f,q,1.2f));
                var hull=Hull(role,at,(rig.Right-rig.North*.4f).normalized,-1);
                game.Tick();
                hull.ImpactWeapon=Weapon.Launcher;
                hull.ImpactDirection=-rig.North;
                hull.Wound(false,game.Ticks,damage:hull.Team.Durability);
                Pass(8);
                yield return Settle(at,span);
                yield return Shoot(name+"Unseen");
                var squad=Squad(Role.Line,at-rig.Right*apart,rig.Right);
                using var pace=new FilmPace(Production.TicksPerSecond);
                field.Act(Action.Pause);
                for (int i=0;i<2*Production.TicksPerSecond;i++)
                {
                    Aim(at);
                    yield return null;
                    yield return Shoot($"{name}{i:00}");
                }
                field.Act(Action.Pause);
                Debug.Log($"VIEW {name}: {hull.Team.Vehicle.Build} at {at}, destroyed eight seconds before the squad came");
            }

            // leave=Hauler,12 a squad gets out of that vehicle with an enemy squad firing at it, filmed from the order
            IEnumerator Leaving(string[] wish)
            {
                var front=rig.Right;
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,14) && game.Map.ClearPlot(q+front*45,5) && game.Map.ClearView(q,1.6f,q+front*45,1.4f));
                var hull=Hull(Enum.Parse<Role>(wish[0]),at,(front+rig.North).normalized);
                var vehicle=hull.Team;
                var squad=BoardSquad(vehicle);
                int Aboard() => squad.People.Count(p => p.Aboard);
                var foe=Squad(Role.Line,at+front*45,-front,-1);
                foe.DirectFire(game.Ticks,hold:true);
                yield return Settle(at,span);
                foe.DirectFire(game.Ticks);
                Require(game.Unload(game.Groups[vehicle.Id]));
                field.Act(Action.Pause);
                int fired=0, counted=game.Ticks;
                float first=-1, last=-1;
                int start=game.Ticks;
                yield return Roll(name,Number(wish[1]),() => at,() =>
                {
                    fired+=game.Shots.Count(shot => shot.Tick>counted && shot.Side==-1);
                    counted=game.Ticks;
                    if (first<0 && Aboard()<squad.People.Length) first=(game.Ticks-start)*Skirmish.Step;
                    if (last<0 && Aboard()==0) last=(game.Ticks-start)*Skirmish.Step;
                });
                Debug.Log($"VIEW {name}: {vehicle.Vehicle.Build}, first man out after {first:F1} s, last after {last:F1} s, {fired} shots at them, {squad.People.Count(p => !p.Mobile)} of {squad.People.Length} down");
            }

            // screen=Tank,10  that vehicle fires its smoke launchers to its right
            // screen=Tank,10  smoke from the launchers, or with a third number from a rifleman's hand that many metres: screen=Line,8,15
            IEnumerator Screening(string[] wish)
            {
                // screen=Tank,10 fires the launchers, screen=Line,8,15 has a rifleman throw a smoke grenade 15 m.
                var front=rig.Right;
                float far=wish.Length>2 ? Number(wish[2]) : 18;
                at=Clear(game.Map,at,q => game.Map.ClearPlot(q,9) && game.Map.ClearPlot(q+front*far,6));
                var team=Squad(Enum.Parse<Role>(wish[0]),at,front);
                var hull=team.Vehicle!=null ? team.Leader : null;
                if (hull!=null)
                {
                    hull.Previous=hull.Position=at;
                    hull.TurretFacing=hull.PreviousTurret=front;
                }
                game.Tick();
                yield return Settle(at,span);
                Require(game.SmokeOrder(game.Groups[team.Id],at+front*far,true));
                field.Act(Action.Pause);
                yield return Roll(name,Number(wish[1]),() => at+front*(far*.5f));
                Debug.Log($"VIEW {name}: {hull?.Team.Vehicle.Build ?? team.Stats.Name} at {at}, {far:F0} m, {game.Map.Smoke.Count} clouds");
            }

            // ambush=60,1,AFV  sixty seconds of a vehicle on its way into North Park, where hidden riflemen and a launcher team wait
            //                  for it, in the battle of that seed. With signs it is selected, as the player who sent it would have it
            IEnumerator Ambushed(string[] wish)
            {
                FieldGame.ReplaySeed=wish.Length>1 ? int.Parse(wish[1]) : 1;
                field.Restart(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.Union,thornFaction:Faction.FreeTowns));
                FieldGame.ReplaySeed=null;
                if (!field.Paused) field.Act(Action.Pause);
                yield return null;
                var (sent,_,_,_)=game.StageAmbush(role:wish.Length>2 ? Enum.Parse<Role>(wish[2]) : Role.AFV);
                var hull=game.Teams(1)[sent.Id].Leader;
                if (signs) SelectRider(hull.Team);
                Debug.Log($"VIEW {name}: tick {game.Ticks}, {hull.Name} at {hull.Position}");
                yield return Ready(hull.Position);
                yield return Roll(name,Number(wish[0]),() => Trailing(hull));
            }

            // hold=Ruin,45,8  a squad fights from the nearest fallen house, or from a model by name, for eight seconds against one 45 m away.
            //                 Two more numbers film the seconds before, as it goes in, and after, as it comes out
            IEnumerator Holding(string[] wish)
            {
                // hold=Ruin,45,8,12,8: a squad fights from the nearest fallen house for 8 s against one 45 m away. Before it, 12 s of how it goes in, after it, 8 s of how it comes out.
                float apart=Number(wish[1]), enters=wish.Length>3 ? Number(wish[3]) : 0, leaves=wish.Length>4 ? Number(wish[4]) : 0;
                var house=game.Structures.Where(b => b.Holdable && b.Service==null && (wish[0]=="Ruin" ? b.Collapsed : !b.Collapsed && b.Model==wish[0])).OrderBy(b => (b.Center-at).sqrMagnitude).First();
                at=house.Center;
                var outside=Plot(house.Door+(house.Door-at).normalized*10,3);
                var squad=game.StageCheck(1,Role.Line,outside);
                var group=game.Groups[squad.Id];
                game.Tick();
                yield return Settle(at,span);
                if (enters==0) Require(game.Garrison(group,house) ? null : name+": no order into "+house.Name);
                else
                {
                    field.Act(Action.Pause);
                    yield return FindFeet(() => at);
                    Require(game.Garrison(group,house) ? null : name+": no order into "+house.Name);
                    yield return Roll(name+"In",enters,() => at);
                    field.Act(Action.Pause);
                }
                Pass(90,() => squad.People.All(p => p.AtPost));
                int up=squad.People.Count(p => p.AtPost), fired=0;
                Require(up>0 ? null : name+": nobody stands in "+house.Name);
                if (apart>0)
                {
                    // The enemy stands where most of them can see him, on the right of the picture if there is a choice.
                    var (spot,see)=Enumerable.Range(0,36).Select(i => at+(Vector2)(Quaternion.Euler(0,0,i*10)*Vector2.right)*apart).Where(q => game.Map.Size.Inside(q,8) && game.Map.ClearPlot(q,4))
                        .Select(q => (q,see:squad.People.Count(p => p.AtPost && Look.Through(game.Map,house,p.Post,q,1.6f)))).OrderByDescending(o => o.see*10+Vector2.Dot((o.q-at)/apart,rig.Right)).First();
                    Require(see>0 ? null : $"{name}: nobody in {house.Name} sees open ground {apart:F0} m away");
                    var foe=game.StageCheck(-1,Role.Line,spot);
                    foreach (var p in foe.People) (p.Facing,p.PreviousFacing,p.Injuries)=((at-spot).normalized,(at-spot).normalized,int.MinValue/2);
                    var shot=new HashSet<Person>();
                    void Count() { foreach (var p in squad.People) if (p.FireUntil>game.Ticks) shot.Add(p); }
                    field.Act(Action.Pause);
                    yield return FindFeet(() => at,Count);
                    yield return Roll(name,Number(wish[2]),() => at,Count);
                    field.Act(Action.Pause);
                    fired=shot.Count;
                    foe.DirectFire(game.Ticks,hold:true);
                    var away=Plot(at+(at-spot).normalized*300,6);
                    foreach (var p in foe.People) p.ReplayAt(away,(at-spot).normalized);
                    Debug.Log($"VIEW {name}: the enemy at {spot}, {see} see him at once, {fired} fired");
                    Require(fired>0 ? null : name+": nobody fired");
                }
                if (leaves>0)
                {
                    Require(game.Move(group,outside) ? null : name+" refused to come out");
                    field.Act(Action.Pause);
                    yield return Roll(name+"Out",leaves,() => at);
                    field.Act(Action.Pause);
                }
                Debug.Log($"VIEW {name}: {house.Name} ({house.Model}, {house.Id}{(house.Collapsed ? ", fallen" : "")}) at {at}, {up} of {squad.People.Length} at their places, {squad.People.Count(p => p.Mobile)} fit, {squad.People.Count(p => p.Inside)} inside at the end");
            }

            // fly=Scout       the army's patrol drone in the middle of the picture. fly=Scout,6 films six seconds from its launch
            // fly=Strike      the army's strike aircraft on its circle. fly=Fire,4 films the spot it strikes instead
            IEnumerator Flying(string[] wish)
            {
                bool scout=wish[0]=="Scout", fire=wish[0]=="Fire";
                int frames=wish.Length>1 ? Mathf.RoundToInt(Number(wish[1])*30) : 0;
                at=Plot(at,4);
                var crew=scout ? game.StageCheck(1,Role.Drone,at) : null;
                var pilot=crew==null ? null : game.Groups[crew.Id];
                Vector3 Craft()
                {
                    float tick=field.AirTick;
                    if (!scout) return field.View.Effects.ReplayOrbit(game,tick);
                    return game.DronePose(pilot,tick-game.Ticks,out var air) ? air : crew.Position.World(game.Map.Elevation(crew.Position)+1);
                }
                void Follow()
                {
                    var air=Craft();
                    if (fire) Aim(at); else Aim(air.Ground(),air.y);
                }
                if (scout)
                {
                    Require(Pass(60,() => crew.Flight>0) ? null : name+" never took off");
                    if (frames==0) Pass(8);
                }
                else
                {
                    game.Own.Supplies+=game.Own.Aircraft.Price;
                    Require(field.Order(new(Request.CallAir){ Point=at, Ticket=game.Own.Air.Ticket }).Error);
                    for (int i=0;i<Sortie.Travel+5*Production.TicksPerSecond;i++) game.Tick();
                    Require(game.Own.Air.OnStation(game.Ticks) ? null : name+" has no aircraft on station");
                }
                yield return Settle(fire ? at : Craft().Ground(),Mathf.Max(span,20));
                Follow();
                yield return Frames(30);
                if (frames==0) yield return Shoot(name,Follow);
                else
                {
                    field.Act(Action.Pause);
                    if (fire) Require(field.Order(new(Request.Strike){ Ticket=game.Own.Air.Ticket, Value=game.Map.Size.StrikePointKey(at) }).Error);
                    using var pace=new FilmPace();
                    for (int i=0;i<frames;i++)
                    {
                        Follow();
                        yield return null;
                        yield return Shoot($"{name}{i:000}",Follow);
                    }
                }
                var end=Craft();
                at=end.Ground();
                Debug.Log($"VIEW {name}: {(scout ? "patrol drone" : game.Own.Aircraft.Name)} {end.y-game.Map.Elevation(at):F1} m above the ground");
            }

            // ruin=30         the nearest building with a squad behind it: whole, hit to half, its fall at thirty pictures a second (two when no
            //                 number is given) from just before until four seconds after, and once its fire is out. Thirty a second also films
            //                 the first break (Break). ruin=30,once takes all its strength in one tick, half a second into the film
            IEnumerator Ruining(string[] pace30)
            {
                var house=game.Structures.Where(b => b.Integrity==1 && !b.Collapsed).OrderBy(b => (b.Center-at).sqrMagnitude).First();
                bool once=pace30.Contains("once");
                int rate=pace30[0]=="ruin" ? 2 : int.Parse(pace30[0]);
                // Seconds after the fall, written as 12s.
                float stay=Array.Find(pace30,w => w.EndsWith("s",StringComparison.Ordinal)) is string s ? Number(s.TrimEnd('s')) : 4;
                field.View.Effects.Dustless=pace30.Contains("bare");
                at=house.Center;
                // Nobody would see a house fall that no soldier stands by.
                var squad=game.StageCheck(1,Role.Line,house.Center+rig.North*(house.Half.magnitude+4));
                game.Tick();
                yield return Settle(at,span);
                using var pace=new FilmPace();
                Aim(at);
                yield return Shoot(name+"Whole");
                void Strike(float loss) => game.ReplayStrike(house,house.Corner(1).World(house.Foundation+1.6f),loss);
                IEnumerator Until(Func<Structure,bool> done,int seconds,string what)
                {
                    for (int i=0;i<seconds*30 && !done(house);i++) { Aim(at); yield return null; }
                    Require(done(house) ? null : $"{name}: {what}, {house.Name} {house.Integrity:P0} left");
                }
                int pictures=0;
                // From now until some seconds after they are down.
                IEnumerator Fall(string file,Func<Structure,bool> gone,System.Action each=null)
                {
                    pictures=0;
                    int down=-1;
                    for (int i=0;down<0 ? i<900 : i<down+stay*30;i++)
                    {
                        each?.Invoke();
                        Aim(at);
                        yield return null;
                        if (down<0 && gone(house)) down=i;
                        if (i%(30/rate)!=0) continue;
                        yield return Shoot($"{file}{pictures:000}");
                        if (down>=0 && i-down<30/rate) Debug.Log($"VIEW {name}: {file}{pictures:000} is the first picture after the fall");
                        pictures++;
                    }
                    Require(down>=0 ? null : name+": it never fell");
                }
                if (once)
                {
                    field.Act(Action.Pause);
                    int due=game.Ticks+Production.TicksPerSecond/2;
                    yield return Fall(name,h => h.Collapsed,() => { if (game.Ticks>=due) house.Integrity=0; });
                }
                else
                {
                    Strike(.5f);
                    field.Act(Action.Pause);
                    if (rate==30)
                    {
                        yield return Until(h => h.Integrity<.53f,20,"the first hit never told");
                        yield return Fall(name+"Break",h => h.Damaged);
                    }
                    yield return Until(h => h.PendingDamage<=0,20,"half the damage never arrived");
                    yield return Shoot(name+"Half");
                    Strike(1);
                    yield return Until(h => h.Integrity<.02f,30,"the second hit never told");
                    yield return Fall(name,h => h.Collapsed);
                }
                field.View.Effects.Dustless=false;
                yield return Until(h => h.Fire==null,240,"the fire never ended");
                int thin=game.Ticks+15*Production.TicksPerSecond;
                yield return Until(_ => game.Ticks>=thin,20,"the match stood still");
                yield return Shoot(name+"Burnt");
                Debug.Log($"VIEW {name}: {house.Name} ({house.Model}) at {house.Center}, {pictures} pictures of the fall at {rate} a second, "+
                    $"{squad.People.Count(p => p.Mobile)} of {squad.People.Length} behind it unhurt");
            }

            // shell=Sokol,6   a shell from that gun comes down on the place named, filmed for six seconds from half a second before, 30 frames a
            //                 second. shell=Sokol,6,road takes the nearest road instead, earth the nearest open ground off it, house a building
            //                 hull=Tank parks that vehicle broadside, its flank two metres beyond the burst. hull=Tank,roof puts the burst on it
            //                 after=40 takes one more picture forty seconds later, when the dust has gone (After). Nothing is drawn meanwhile
            IEnumerator Shelled(string[] wish)
            {
                var house=wish.Length>2 && wish[2]=="house" ? game.Structures.Where(b => !b.Collapsed).OrderBy(b => (b.Center-at).sqrMagnitude).First() : null;
                if (house!=null) at=house.Center;
                // Nothing stands between the camera and the place either.
                else if (wish.Length>2) at=Clear(game.Map,at,q => game.Map.ClearPlot(q,4) && game.Map.OnRoad(q)==(wish[2]=="road") &&
                    Enumerable.Range(1,4).All(i => game.Map.StructureAt(q-rig.North*(i*4),1.5f)==null));
                // The player only sees a blast that one of the soldiers sees. They stand around it, out of its reach, with a clear view of it.
                float reach=house?.Half.magnitude+1 ?? 0;
                foreach (var way in new[]{rig.North,rig.Right,-rig.North,-rig.Right})
                    game.StageCheck(1,Role.Line,Clear(game.Map,at+way*38,q => (q-at).sqrMagnitude>30*30 && game.Map.ClearPlot(q,2) &&
                        game.Map.ClearView(q,1.6f,at+(q-at).normalized*reach,1.2f)));
                Person target=null;
                if (ask.TryGetValue("hull",out var parked))
                {
                    var wanted=parked.Split(',');
                    target=Hull(Enum.Parse<Role>(wanted[0]),at,rig.Right);
                    foreach (var p in target.Team.People) p.Injuries=-1000;
                    if (wanted.Length==1) target.Previous=target.Position=at+rig.North*(2+target.Team.Vehicle.Plates.Hull.extents.z);
                }
                game.Tick();
                yield return Settle(at,span);
                var body=target==null ? null : field.View.ReplayRig(game.Groups[target.Team.Id]);
                Vector3 rest=body==null ? default : new(body.Pitching,body.Sway,body.Heave), most=default;
                int lands=game.Ticks+Production.TicksPerSecond/2;
                bool burst=false;
                // It comes in from the camera's side, so it breaks the wall one sees.
                game.WatchShell(at,lands-game.Ticks,Enum.Parse<Role>(wish[0]),house==null ? null : at-rig.North*120);
                field.Act(Action.Pause);
                using var pace=new FilmPace();
                var blowMarks=ask.TryGetValue("still",out var blowTimes) ? blowTimes.Split(',').Select(t => Mathf.RoundToInt(Number(t)*30)).ToArray() : null;
                for (int i=0;i<Number(wish[1])*30;i++)
                {
                    Aim(at);
                    // No one on the ground sees a roof. The film is about the blow, so it is shown anyway.
                    if (house!=null) field.View.RevealEnemies=true;
                    yield return null;
                    burst|=field.View.HasBurst(lands);
                    if (body!=null) most=Vector3.Max(most,new(Mathf.Abs(body.Pitching-rest.x),Mathf.Abs(body.Sway-rest.y),Mathf.Abs(body.Heave-rest.z)));
                    if (blowMarks==null || blowMarks.Contains(i)) yield return Shoot($"{name}{i:000}");
                }
                if (ask.TryGetValue("after",out var dustGone))
                {
                    lens.enabled=false;
                    for (int i=0;i<Number(dustGone)*30;i++) { Aim(at); yield return null; }
                    lens.enabled=true;
                    Aim(at);
                    yield return null;
                    yield return Shoot(name+"After");
                }
                if (house!=null) field.View.RevealEnemies=false;
                Require(burst ? null : name+": no shell burst");
                Debug.Log($"VIEW {name}: one {wish[0]} shell on {(wish.Length>2 ? wish[2] : "that spot")} at {at}"+
                    (body==null ? "" : $", rocked the {target.Team.Vehicle.Build} by {most.x:F2} degrees in pitch, {most.y:F2} in roll and {most.z*100:F1} cm"));
            }

            // track=Tank,IFV,Badger   those vehicles side by side, each three seconds after it lost its left track. At the span named, then each
            //                 one at 13 m (a picture with its name), then all of them repaired (Refit).
            IEnumerator Thrown(string[] wish)
            {
                at=Plot(at,9);
                var ahead=(-rig.Right*.6f-rig.North).normalized; // the broken side towards the camera
                var hulls=wish.Select((word,k) => Hull(Enum.Parse<Role>(word),Clear(game.Map,at+rig.Right*((k-(wish.Length-1)*.5f)*11),q => game.Map.ClearPlot(q,4)),ahead)).ToArray();
                game.Tick();
                yield return Settle(at,span);
                foreach (var hull in hulls) game.StageStop(hull.Team);
                yield return Live();
                Require(hulls.All(h => h.Crew.TrackBroken) ? null : name+": a vehicle kept both tracks");
                yield return Settle(at,span);
                yield return Shoot(name);
                var lean=hulls.Select(h => field.View.ReplayRig(game.Groups[h.Team.Id]).Sway.ToString("F1")).ToArray();
                for (int k=0;k<hulls.Length;k++)
                {
                    yield return Settle(hulls[k].Position,13);
                    yield return Shoot(name+wish[k]);
                }
                foreach (var hull in hulls) hull.Crew.Treat();
                yield return Live();
                yield return Settle(at,span);
                yield return Shoot(name+"Refit");
                Debug.Log($"VIEW {name}: left track off {string.Join(", ",hulls.Select(h => h.Team.Vehicle.Build))}, leaning {string.Join(", ",lean)} degrees");

                // The hull sinks on its springs, and those move only while the game runs.
                IEnumerator Live()
                {
                    field.Act(Action.Pause);
                    using (new FilmPace())
                        for (int i=0;i<90;i++) { Aim(at); yield return null; }
                    field.Act(Action.Pause);
                }
            }

            // roof=any,6,14   a squad goes into the nearest house with a flat roof (six seconds, In), and once some of them stand on the roof a mortar
            //                 shell hits it (fourteen seconds, Shelled). A model's name instead of any takes such a house. With signs no shell
            //                 comes: the squad is selected once it is up there, one picture (Post)
            IEnumerator OnRoof(string[] wish)
            {
                // A squad goes into a house with a flat roof and one in three of them goes up. A shell hits the roof, and those up there come down.
                const int beat=Production.TicksPerSecond;
                Vector2 Before(Structure b) => b.Door+(b.Door-b.Center).normalized*9;
                var house=game.Structures.Where(b => b.RoofAccess && b.Stage==0 && !b.Tower && b.Side==0 && b.Service==null && b.Capacity>=6 && (wish[0]=="any" || b.Model==wish[0]) &&
                    Vector2.Dot((b.Door-b.Center).normalized,rig.North)<.2f && game.Map.ClearPlot(Before(b),3)).OrderBy(b => (b.Center-at).sqrMagnitude).First();
                at=house.Center;
                var squad=Squad(Role.Line,Before(house),(at-house.Door).normalized);
                game.Tick();
                yield return Settle(at,span);
                Require(game.Garrison(game.Groups[squad.Id],house) ? null : name+": the house was refused");
                if (ride) SelectRider(squad,squad.Leader.Slot);
                field.Act(Action.Pause);
                yield return Roll(name+"In",Number(wish[1]),() => at);
                field.Act(Action.Pause);
                if (ride)
                {
                    Listen(null);
                    Require(field.Following && field.OpenRoofs.Count==0 && squad.People.Any(p=>p.Inside) ?
                        null : name+" lost the entering squad or lifted the roof");
                    yield return Escape();
                    for (int i=0;i<120 && rig.LowView;i++) yield return null;
                    Require(rig.OnField ? null : name+" did not return from the house");
                    Debug.Log($"VIEW {name}: stayed outside, {house.Inside} entered and the roof stayed on");
                    rig.Frame(at,span);
                }
                Pass(90,() => squad.People.All(p => p.AtPost));
                // The cards show what the squad last reported, and that comes a little later.
                for (int i=0;signs && i<10*beat;i++) game.Tick();
                var up=squad.People.Where(p => p.AtPost && house.IsRoof(p.Post)).ToArray();
                Require(up.Length>0 ? null : $"{name}: nobody went up in {house.Name}");
                if (signs)
                {
                    field.Act(Action.Group,squad.Id);
                    yield return SettleSurvey();
                    yield return Shoot(name+"Post",() => Aim(at));
                    Debug.Log($"VIEW {name}: {house.Name} ({house.Model}) at {at}, {up.Length} of {squad.People.Length} on the roof, selected");
                }
                else
                {
                    // The film is about the way down. A splinter that would only wound them does not put them out.
                    foreach (var p in up) p.Injuries=-1000;
                    yield return SettleSurvey();
                    var corner=Enumerable.Range(0,4).Select(i => Vector2.Lerp(at,house.Corner(i),.75f)).OrderByDescending(q => up.Min(p => (p.Position-q).sqrMagnitude)).First();
                    // The rooftop squad ducks before impact. Keep an actual witness outside the blast radius.
                    {
                        var blast=game.ShellLanding(corner,out _)+Vector3.up;
                        float height=blast.y-game.Map.SightBase(corner,null);
                        var look=Clear(game.Map,corner+(corner-at).normalized*38,p=>
                            (p-corner).sqrMagnitude>30*30 && game.Map.ClearPlot(p,3) &&
                            new Look(squad.Leader,game.Ticks,p).Sees(game.Map,corner,height));
                        var observers=game.StageCheck(1,Role.Line,look);
                        observers.Leader.ReplayAt(look,(corner-look).normalized);
                        game.Tick();
                        Require(game.SeenBlast(blast,1) ? null : name+" roof outside the observer's sight");
                    }
                    int lands=game.Ticks+beat,known=0;
                    bool burst=false;
                    game.WatchShell(corner,beat,Role.Mortar,at-rig.North*120);
                    var told=new List<string>();
                    field.Act(Action.Pause);
                    yield return Roll(name+"Shelled",Number(wish[2]),() => at,() =>
                    {
                        burst|=field.View.HasBurst(lands);
                        if (game.Ticks<lands+known*beat) return;
                        told.Add($"{known} s: {string.Join(" ",up.Select(p => p.Health==Condition.Dead ? "dead" : p.IndoorPosition ?? "outside"))}");
                        known+=2;
                    });
                    Require(burst ? null : name+": no shell burst");
                    Debug.Log($"VIEW {name}: {house.Name} ({house.Model}) at {at}, {up.Length} of {squad.People.Length} on the roof, a mortar shell {up.Min(p => (p.Position-corner).magnitude):F1} m or more from them; {string.Join(", ",told)}; "+
                        $"{squad.People.Count(p => p.Mobile)} fit, the roof {(house.RoofAccess ? "stands" : "is gone")}");
                }
            }

            // porch=8,6       a squad walks out of the nearest house with a porch, and it falls while the front door still swings behind the last
            //                 of them: eight seconds from the fall, six pictures a second. porch=8,6,first lets it fall as the first one opens the door.
            //                 The men and their drawn bodies have to go on, or it fails
            IEnumerator OnPorch(string[] wish)
            {
                int rate=wish.Length>1 ? int.Parse(wish[1]) : 6, after=Mathf.Max(200,Mathf.RoundToInt(Number(wish[0])*30));
                bool early=wish.Contains("first");
                Vector2 Before(Structure b,float far) => b.Door+(b.Door-b.Center).normalized*far;
                var house=game.Structures.Where(b => b.HasPorch && b.Stage==0 && b.Side==0 && b.Service==null && !b.Tower && b.Capacity>=6 &&
                    Vector2.Dot((b.Door-b.Center).normalized,rig.North)<.2f && game.Map.ClearPlot(Before(b,9),3)).OrderBy(b => (b.Center-at).sqrMagnitude).First();
                var squad=game.StageCheck(1,Role.Line,Before(house,5));
                // Those who are still inside may be buried. These walk in front of the house and see it fall.
                var others=game.StageCheck(1,Role.Line,Plot(Before(house,22),3));
                var goal=Plot(Before(house,60),4);
                at=Before(house,6);
                game.Tick();
                Require(game.Garrison(game.Groups[squad.Id],house) ? null : name+": the house was refused");
                Pass(90,() => squad.People.All(p => p.AtPost));
                Require(house.Inside>0 ? null : $"{name}: nobody got into {house.Name}");
                int inside=house.Inside;
                yield return Settle(at,span);
                Require(game.Move(game.Groups[squad.Id],goal,true) && game.Move(game.Groups[others.Id],goal) ? null : name+": the way out was refused");
                field.Act(Action.Pause);
                int down=-1, pictures=0, left=0;
                using var pace=new FilmPace();
                float swung=0, before=0;
                var men=squad.People.Concat(others.People).ToArray();
                var way=new (float real,float drawn,int still,int longest)[men.Length];
                var last=new (Vector2 real,Vector2 drawn)?[men.Length];
                // Whoever walks out of the picture is not drawn any more, so he says nothing about it.
                bool Seen(Person p) => p.Mobile && !p.Inside && field.View.Shows(p);
                for (int i=0;down<0 ? i<60*30 : i<=down+after;i++)
                {
                    float now=field.View.DoorOpening(house);
                    // Swinging: neither shut nor wide open.
                    if (down<0 && now is >.15f and <.85f && (early ? now>before : house.Inside==0 && now<before))
                    {
                        (down,swung,left)=(i,now,house.Inside);
                        house.BreakOrigin=house.Corner(2);
                        house.Integrity=0;
                    }
                    before=now;
                    Aim(at);
                    yield return null;
                    for (int k=0;k<men.Length;k++)
                    {
                        if (!Seen(men[k])) { last[k]=null; continue; }
                        var drawn=field.View.WatchBody(men[k]).position;
                        var here=(Drawn(men[k]),new Vector2(drawn.x,drawn.z));
                        if (down>=0 && last[k] is var (real0,drawn0))
                        {
                            float real=(here.Item1-real0).magnitude, shown=(here.Item2-drawn0).magnitude;
                            way[k].real+=real;
                            way[k].drawn+=shown;
                            way[k].still=real>.02f && shown<.002f ? way[k].still+1 : 0;
                            way[k].longest=Mathf.Max(way[k].longest,way[k].still);
                        }
                        last[k]=here;
                    }
                    // They take their time to file out. Until it falls one picture a second will do.
                    if (i%(down<0 ? 30 : 30/rate)==0) yield return Shoot($"{name}{pictures++:000}",() => Aim(at));
                }
                Require(down>=0 ? null : $"{name}: the front door of {house.Name} never swung, {house.Inside} of {inside} still inside");
                Require(house.Collapsed ? null : $"{name}: {house.Name} never fell");
                var walked=Enumerable.Range(0,men.Length).Where(k => way[k].real>3).ToArray();
                float off=walked.Length==0 ? 0 : walked.Where(k => Seen(men[k])).Select(k => (last[k].Value.real-last[k].Value.drawn).magnitude).DefaultIfEmpty(0).Max();
                Debug.Log($"VIEW {name}: {house.Name} ({house.Model}) at {house.Center} fell with {left} of {inside} inside and its front door {swung:P0} open, "+
                    $"now {field.View.DoorOpening(house):P0}. {after} frames later {men.Count(p => p.Mobile)} of {men.Length} are fit, {walked.Length} of them walked "+
                    $"{(walked.Length==0 ? 0 : walked.Average(k => way[k].real)):F1} m and were drawn over {(walked.Length==0 ? 0 : walked.Average(k => way[k].drawn)):F1} m, "+
                    $"at the end at most {off:F2} m from their place, drawn still for at most {way.Max(w => w.longest)} frames while they walked; {pictures} pictures");
                Require(walked.Length>=3 ? null : $"{name}: only {walked.Length} soldiers moved on after the fall");
                Require(walked.All(k => way[k].drawn>way[k].real*.8f && way[k].longest<15) && off<1 ? null : name+": the picture stood still while the soldiers moved on");
            }

            // fallen=Farm,10  a squad holds the nearest two-storey house of that model, or any. The house falls, the squad goes back into the ruin and
            //                 stays selected there for ten seconds. Every frame has to end with a newly built interface, and a pressed button has
            //                 to reach the squad
            IEnumerator InRuin(string[] wish)
            {
                var house=game.Structures.Where(b => b.TwoStorey && !b.Collapsed && b.Holdable && b.Side==0 && b.Service==null && (wish[0]=="any" || b.Model==wish[0]))
                    .OrderBy(b => (b.Center-at).sqrMagnitude).First();
                at=house.Center;
                var squad=game.StageCheck(1,Role.Line,Plot(house.Door+(house.Door-at).normalized*10,3));
                var group=game.Groups[squad.Id];
                game.Tick();
                void Enter(string what)
                {
                    Require(game.Garrison(group,house) ? null : $"{name}: {house.Name} {what} refused the squad");
                    Pass(120,() => squad.People.All(p => !p.Mobile || p.AtPost));
                    Require(squad.People.Any(p => p.AtPost) ? null : $"{name}: nobody got into {house.Name} {what}");
                }
                Enter("standing");
                yield return Settle(at,span);
                yield return Choose(group);
                int pictures=0, drawn=0, frames=0;
                using var pace=new FilmPace();
                // An interface that fails on the way keeps the last picture it finished, and the time that one took.
                double built=hud.BuildMs;
                IEnumerator Watch(float seconds,int rate)
                {
                    for (int i=0;i<seconds*30;i++)
                    {
                        Aim(at);
                        yield return null;
                        ++frames;
                        if (hud.BuildMs!=built) ++drawn;
                        built=hud.BuildMs;
                        if (i%(30/rate)==0) yield return Shoot($"{name}{pictures++:000}",() => Aim(at));
                    }
                }
                field.Act(Action.Pause);
                yield return Watch(1,2);
                Require(drawn>=frames-1 ? null : $"{name}: the interface was built in {drawn} of {frames} frames over the standing house");
                house.BreakOrigin=house.Corner(2);
                house.Integrity=0;
                yield return Watch(6,2);
                Require(house.Collapsed ? null : $"{name}: {house.Name} never fell");
                field.Act(Action.Pause);
                int fit=squad.People.Count(p => p.Mobile);
                Enter("in ruins");
                yield return Choose(group);
                field.Act(Action.Pause);
                (drawn,frames,built)=(0,0,hud.BuildMs);
                float third=Number(wish[1])/3;
                yield return Watch(third,6);
                int within=squad.People.Count(p => p.AtPost);
                yield return Click(hud.ControlCenter(Action.FieldOrders));
                Require(hud.HasPanelControl(Action.Posture,(int)Stance.Crouch) ? null : name+": the squad in the ruin has no panel with its postures");
                yield return Click(hud.ControlCenter(Action.Posture,(int)Stance.Crouch));
                yield return Watch(third,6);
                bool heard=squad.OrderedStance==Stance.Crouch;
                // The card of the ruin itself, with the plan of what is left.
                field.Act(Action.Structure,house.Id);
                yield return Watch(third,6);
                Debug.Log($"VIEW {name}: {house.Name} ({house.Model}, {house.Id}) at {at} fell with the squad in it, {fit} of {squad.People.Length} are fit and {within} hold the ruin. "+
                    $"The interface was built anew in {drawn} of {frames} frames, the pressed posture {(heard ? "reached" : "did not reach")} the squad, "+
                    $"the card shows {field.House?.Name ?? "no house"}; {pictures} pictures");
                Require(within>0 ? null : name+": nobody holds the ruin");
                Require(drawn>=frames*.98f ? null : name+": the panels stood still over the ruin");
                Require(heard ? null : name+": the pressed button did nothing");
                Require(field.House==house ? null : name+": the ruin's card did not open");
            }

            // match=17,Union,Frontier,whole,4   the same match to its end and on to the report at four times the speed, every frame drawn, the camera
            //                 with the fight, a picture a minute. whole,1,600 stops after 600 seconds. Fails when the drawn soldiers stand still
            //                 while the match goes on. The log counts the calls on the radio, the recordings they lacked and where those came from,
            //                 and what each side bought
            IEnumerator Whole(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                int speed=wish.Length>4 ? int.Parse(wish[4]) : FieldGame.MaxSpeed, limit=wish.Length>5 ? int.Parse(wish[5])*beat : int.MaxValue;
                // What went out on our net, and out of which cast's folder.
                int calls=0, lacking=0, spoken=0;
                var casts=new SortedDictionary<string,int>();
                var lost=new SortedSet<string>();
                var known=new HashSet<(int side,int id)>();
                var bought=new Dictionary<int,SortedDictionary<string,int>>{ [1]=new(), [-1]=new() };
                void Arrivals(bool opening)
                {
                    foreach (int side in new[]{1,-1})
                        foreach (var team in game.Teams(side))
                        {
                            if (!known.Add((side,team.Id)) || opening) continue;
                            string what=team.Stats.NameFor((side>0 ? game.Own : game.Foe).Faction);
                            bought[side][what]=bought[side].TryGetValue(what,out int n) ? n+1 : 1;
                        }
                }
                Arrivals(true);
                field.Voices.Aired=turn =>
                {
                    ++calls;
                    for (int i=0;i<turn.Takes.Count;i++)
                    {
                        ++spoken;
                        var folder=turn.Takes[i].Path.Split('/');
                        string cast=folder.Length>2 ? folder[2] : turn.Takes[i].Path;
                        casts[cast]=casts.TryGetValue(cast,out int n) ? n+1 : 1;
                        if (turn.Loading[i].asset is AudioClip clip && clip) continue;
                        ++lacking;
                        lost.Add(turn.Takes[i].Path);
                    }
                };
                yield return Settle(at,span);
                int frames=0, pictures=0, whole=0, walked=0, stuck=0, longest=0;
                using var pace=new FilmPace();
                field.Act(Action.Speed,speed);
                field.Act(Action.Pause);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                // Where each man of ours stood and was drawn a second ago.
                var last=new Dictionary<Person,(Vector2 real,Vector2 drawn)>();
                int noted=game.Ticks, looked=game.Ticks-15*beat;
                while (game.Winner==0 && game.Ticks<limit)
                {
                    if (game.Ticks-looked>=15*beat)
                    {
                        // Where most of our units are under fire, otherwise where most of them are.
                        looked=game.Ticks;
                        var ours=game.Groups.Where(g => g.Ready).ToArray();
                        var hot=ours.Where(g => g.Contact).ToArray();
                        if (hot.Length==0) hot=ours;
                        if (hot.Length>0) at=hot.OrderByDescending(g => ours.Count(o => (o.Position-g.Position).sqrMagnitude<span*span*.25f)).First().Position;
                    }
                    Aim(at);
                    yield return null;
                    ++frames;
                    if (game.Ticks-noted>=beat)
                    {
                        noted=game.Ticks;
                        ++whole;
                        Arrivals(false);
                        int going=0, moved=0;
                        foreach (var p in game.Teams(1).SelectMany(t => t.People))
                        {
                            if (!p.Mobile || p.Inside || p.Team.Riding!=null || !field.View.Shows(p)) { last.Remove(p); continue; }
                            var body=field.View.WatchBody(p).position;
                            var here=(real:Drawn(p),drawn:new Vector2(body.x,body.z));
                            if (last.TryGetValue(p,out var was) && (here.real-was.real).sqrMagnitude>.8f*.8f)
                            {
                                ++going;
                                if ((here.drawn-was.drawn).sqrMagnitude>.4f*.4f) ++moved;
                            }
                            last[p]=here;
                        }
                        walked+=going;
                        stuck=going>=3 && moved==0 ? stuck+1 : 0;
                        longest=Mathf.Max(longest,stuck);
                        Require(stuck<5 ? null : $"{name}: {going} soldiers walk at tick {game.Ticks} and none of them is drawn moving");
                        if (whole%60==0)
                        {
                            Debug.Log($"VIEW {name}: minute {game.Seconds/60:F0}, tick {game.Ticks}, state {game.StateHash()}, {game.CompanyScore}:{game.RivalScore}, "+
                                $"{game.Groups.Count(g => g.Ready)} units, {calls} calls, {frames} frames in {clock.Elapsed.TotalSeconds:F0} s");
                            yield return SavePosed($"{name}{pictures++:000}",picture,true);
                        }
                    }
                }
                bool over=game.Winner!=0;
                for (int i=0;over && i<20*30 && field.Menu!=Panel.Report;i++) yield return null;
                Require(!over || field.Menu==Panel.Report ? null : name+": the match is over and no report came");
                for (int i=0;over && i<8*30;i++) yield return null;
                if (over)
                {
                    yield return SavePosed(name+"Report",picture,true);
                }
                field.Voices.Aired=null;
                Debug.Log($"VIEW {name}: {wish[1]} against {wish[2]}, seed {wish[0]}, {(over ? $"over after {game.Seconds/60:F1} minutes, winner {game.Winner}, the report is up" : $"{game.Seconds/60:F1} minutes played")}, "+
                    $"tick {game.Ticks}, state {game.StateHash()}, {frames} frames at {speed}x in {clock.Elapsed.TotalSeconds:F0} s, {pictures} pictures. Our soldiers walked {walked} man-whole in view, "+
                    $"at most {longest} s in which nobody was drawn moving");
                Debug.Log($"VIEW {name}: {calls} calls on the radio from {spoken} recordings, {lacking} of them missing{(lost.Count==0 ? "" : ": "+string.Join(" ",lost.Take(12)))}, "+
                    $"by cast: {string.Join(", ",casts.Select(c => $"{c.Key} {c.Value}"))}, {field.Voices.Dropped} reports nobody had time for");
                foreach (int side in new[]{1,-1})
                    Debug.Log($"VIEW {name}: {wish[side>0 ? 1 : 2]} bought {bought[side].Values.Sum()} units: {string.Join(", ",bought[side].OrderByDescending(b => b.Value).Select(b => $"{b.Value} {b.Key}"))}");
                Require(walked>200 || !over ? null : $"{name}: only {walked} man-whole of walking in view, the check saw nothing");
                Require(lacking==0 ? null : $"{name}: {lacking} recordings are missing");
            }

            // match=17,Union,Frontier,trace   the whole match without a picture as a table beside the player, <name>.tsv: tick, second, what, side, kind,
            //                 where, where to and a note, for both sides. shot, shell, down (a man or a vehicle), fall (a house), desk (a report on that
            //                 side's desk), state (once a minute) and over. trace,20 stops after twenty minutes. The same seed and start tick
            //                 film any of it with match=
            IEnumerator Trace(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                int limit=wish.Length>4 ? int.Parse(wish[4])*60*beat : int.MaxValue, rows=0, noted=game.Ticks;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                using (var table=new System.IO.StreamWriter(System.IO.Path.Combine(Application.dataPath,"../../"+name+".tsv")))
                {
                    string Cell(float v) => v.ToString("F1",System.Globalization.CultureInfo.InvariantCulture);
                    void Row(int tick,string what,int side,object kind,Vector2? where,Vector2? there,string note)
                    {
                        ++rows;
                        table.WriteLine(string.Join("\t",tick,Cell((float)tick/beat),what,side,kind,where is { } w ? Cell(w.x) : "",where is { } v ? Cell(v.y) : "",
                            there is { } t ? Cell(t.x) : "",there is { } u ? Cell(u.y) : "",note));
                    }
                    table.WriteLine("tick\tsecond\twhat\tside\tkind\tx\ty\tto x\tto y\tnote");
                    var serials=new Dictionary<int,int>{ [1]=0, [-1]=0 };
                    var gone=new HashSet<object>();
                    // What becomes of the wounded: 1 dragged, 2 carried, and how they were.
                    var moved=new Dictionary<Person,int>();
                    var state=new Dictionary<Person,Condition>();
                    var tended=new HashSet<Person>();
                    while (game.Winner==0 && game.Ticks<limit)
                    {
                        game.Tick();
                        for (int i=game.AllShots.Count-1;i>=0 && game.AllShots[i].Tick>noted;i--)
                        {
                            var shot=game.AllShots[i];
                            Row(shot.Tick,"shot",shot.Side,shot.Weapon,shot.Muzzle.Ground(),shot.Impact.Ground(),$"{shot.Strike}{(shot.Hit ? " hit" : "")}{(shot.ArmorDamage>0 ? $" {shot.ArmorDamage} points" : "")}");
                        }
                        for (int i=game.AllShells.Count-1;i>=0 && game.AllShells[i].Tick>noted;i--)
                        {
                            var round=game.AllShells[i];
                            Row(round.Tick,"shell",round.Side,round.Source,round.Muzzle.Ground(),round.Landing.Ground(),
                                $"lands at tick {round.Explosion}{(round.Smoke ? ", smoke" : "")}{(round.Adjusting ? ", adjusting" : "")}");
                        }
                        foreach (int side in new[]{1,-1})
                        {
                            var desk=game.Desk(side);
                            int read=serials[side];
                            for (int i=0;i<desk.Log.Count && desk.Log[i].Serial>read;i++)
                            {
                                var entry=desk.Log[i];
                                var where=entry.Position ?? ((uint)entry.Unit<desk.Units.Count ? desk.Units[entry.Unit].Position : null);
                                Row(entry.At,"desk",side,entry.Kind,where,null,$"#{entry.Unit} {entry.Text}".Replace('\t',' '));
                            }
                            if (desk.Log.Count!=0) serials[side]=desk.Log[0].Serial;
                            foreach (var team in game.Teams(side))
                                foreach (var p in team.People)
                                {
                                    if (team.Stats.Human)
                                    {
                                        int now=p.Helper is { } bearer && bearer.Passenger==p ? bearer.Dragging ? 1 : 2 : 0;
                                        if (now!=moved.GetValueOrDefault(p))
                                        {
                                            moved[p]=now;
                                            if (now!=0) Row(game.Ticks,now==1 ? "drag" : "carry",side,team.Role,p.Position,p.Helper.ReturnTo?.Point,$"#{team.Id} man {p.Slot+1}, by {p.Helper.Team.Role}, {p.Health}, {(p.Helper.UnderFire(game.Ticks) ? "under fire" : "quiet")}");
                                        }
                                        if (p.Aid>0 && p.Health==Condition.Unable && tended.Add(p)) Row(game.Ticks,"aid",side,team.Role,p.Position,null,
                                            $"#{team.Id} man {p.Slot+1}, by {p.Helper?.Team.Role.ToString() ?? "himself"}, {(p.Helper?.UnderFire(game.Ticks)==true || p.UnderFire(game.Ticks) ? "under fire" : "quiet")}, {(p.Inside ? "inside" : game.Map.RefugeGround(p.Position,out _,out _,side) ? "in cover" : "in the open")}");
                                        var was=state.GetValueOrDefault(p,Condition.Fit);
                                        if (p.Health!=was)
                                        {
                                            state[p]=p.Health;
                                            if (p.Health!=Condition.Unable) tended.Remove(p);
                                            if (was==Condition.Unable || p.Health==Condition.Unable) Row(game.Ticks,"health",side,team.Role,p.Position,null,$"#{team.Id} man {p.Slot+1}, {was} to {p.Health}");
                                        }
                                    }
                                    if (!p.Mobile && gone.Add(p)) Row(game.Ticks,"down",side,team.Role,p.Position,null,$"#{team.Id} man {p.Slot+1}, {p.Health}");
                                }
                        }
                        foreach (var house in game.Structures)
                            if (house.Collapsed && gone.Add(house) && game.Ticks>1) Row(game.Ticks,"fall",house.Side,house.Model,house.Center,null,$"{house.Name}, {house.Id}");
                        noted=game.Ticks;
                        if (game.Ticks%(60*beat)==0)
                        {
                            Row(game.Ticks,"state",0,game.StateHash(),null,null,$"{game.CompanyScore}:{game.RivalScore}");
                            yield return null;
                        }
                    }
                    if (game.Winner!=0) Row(game.Ticks,"over",game.Winner,"Winner",null,null,$"{game.CompanyScore}:{game.RivalScore}");
                }
                Debug.Log($"VIEW {name}: {wish[1]} against {wish[2]}, seed {wish[0]}, {(game.Winner!=0 ? "over" : "stopped")} after {game.Seconds/60:F1} minutes at tick {game.Ticks}, winner {game.Winner}, "+
                    $"{rows} rows in {clock.Elapsed.TotalSeconds:F0} s");
            }

            // match=1,Union,FreeTowns,busy,40   which minutes of these forty have the most of our units in one picture
            IEnumerator Busiest(string[] wish)
            {
                const int beat=Production.TicksPerSecond;
                // Which minute has the most of our units in one picture of this height?
                yield return FrameFor(at,span,1);
                var look=lens.transform.forward;
                float wide=span*.45f*lens.aspect, deep=span*.45f/-look.y;
                var spots=new List<Vector2[]>();
                while (game.Winner==0 && game.Ticks<Number(wish[4])*60*beat)
                {
                    game.Tick();
                    if (game.Ticks%(2*beat)==0) spots.Add(game.Groups.Where(g => g.Ready).Select(g => g.Position).ToArray());
                    if (game.Ticks%(60*beat)==0) yield return null;
                }
                int Shown(Vector2[] units,Vector2 middle) => units.Count(q => Mathf.Abs(Vector2.Dot(q-middle,rig.Right))<wide && Mathf.Abs(Vector2.Dot(q-middle,rig.North))<deep);
                var minutes=Enumerable.Range(0,Mathf.Max(0,spots.Count-30)/5).SelectMany(k => spots[k*5+15].Select(middle =>
                    (start:k*5,middle,units:spots.Skip(k*5).Take(30).Select(u => Shown(u,middle)).ToArray()))).OrderByDescending(m => m.units.Average());
                var best=new List<(int start,Vector2 middle,int[] units)>();
                foreach (var minute in minutes)
                    if (best.Count<6 && best.All(b => Mathf.Abs(b.start-minute.start)>=30 || (b.middle-minute.middle).sqrMagnitude>80*80)) best.Add(minute);
                foreach (var (start,middle,units) in best)
                    Debug.Log($"VIEW {name}: seed {wish[0]}, from tick {(start+1)*2*beat} at {middle.x:F0} {middle.y:F0}: {units.Average():F1} of our units in the picture, never fewer than {units.Min()}, {spots[start+15].Length} on the map");
            }

            // match=17,Union,China,38460,60  two computers fight that seed on this map, one of them in the player's seat. Nobody draws it before
            //                 that tick, then the place named is filmed for sixty seconds with the interface on. The log has the state of the
            //                 match every ten seconds and what the radio says. part=2,3 draws only the second third,
            //                 take=3 selects the three squads nearest to the middle. path=0:674:455:54,21:674:455:54,26:690:480:50
            //                 moves the camera: second, x, z, span. match=17,Union,China,end-40,9 films from forty ticks before somebody wins
            //                 play=<file> gives our army to a hand at the mouse and the keys, see Hand. every=2 draws every second picture,
            //                 numbered without gaps, for a first look in half the time
            IEnumerator Passage(string[] wish)
            {
                const int beat=Production.TicksPerSecond, warm=20;
                int first,count=Mathf.RoundToInt(Number(wish[4])*30), every=ask.TryGetValue("every",out var gap) ? int.Parse(gap) : 1;
                if (!wish[3].StartsWith("end")) first=int.Parse(wish[3]);
                else
                {
                    // The same match without a picture tells when it ends.
                    var twin=new Skirmish(game.Map.Layout,game.Rules,game.MatchSeed);
                    if (!game.Rules.IsAI(1)) twin.EnableDuel();
                    while (twin.Winner==0)
                    {
                        twin.Tick();
                        if (twin.Ticks%(60*beat)==0) yield return null;
                    }
                    first=twin.Ticks+int.Parse(wish[3][3..]);
                }
                var share=ask.TryGetValue("part",out var piece) ? piece.Split(',').Select(int.Parse).ToArray() : new[]{1,1};
                var chosen=ask.TryGetValue("still",out var marks) ? marks.Split(',').Select(t => Mathf.RoundToInt(Number(t)*30)).ToArray() : null;
                // captions=<file>.srt: a sound track with other words than this version's radio brings its own lines, "speaker   words". none: no lines.
                // Gold.tsv beside it names the urgent ones: the line's number, then gold.
                var lines=ask.TryGetValue("captions",out var track) ? new List<(float from,float to,string speaker,string words,bool urgent)>() : null;
                if (track is not (null or "none"))
                {
                    var colours=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(track),"Gold.tsv");
                    var gold=(System.IO.File.Exists(colours) ? System.IO.File.ReadAllLines(colours) : Array.Empty<string>()).Select(l => l.Split('\t'))
                        .Where(c => c.Length>1 && c[1]=="gold").Select(c => c[0]).ToHashSet();
                    foreach (var block in System.IO.File.ReadAllText(track).Replace("\r","").Split("\n\n",StringSplitOptions.RemoveEmptyEntries))
                    {
                        var row=block.Trim().Split('\n');
                        var time=row[1].Split(" --> ").Select(t => (float)TimeSpan.ParseExact(t.Trim(),@"hh\:mm\:ss\,fff",null).TotalSeconds).ToArray();
                        var says=row[2].Split("   ",2);
                        lines.Add((time[0],time[1],says[0],says[1],gold.Contains(row[0].Trim())));
                    }
                }
                void Caption(string speaker,string words,bool urgent) =>
                    field.Voices.Film=new SquadVoices.Turn { Speaker=speaker,Heading=speaker,Caption=words,Priority=urgent ? 3 : 0 };
                void Told() => Debug.Log($"VIEW {name}: tick {game.Ticks}, state {game.StateHash()}, fingerprint {game.LanFingerprint()}, {game.CompanyScore}:{game.RivalScore}");
                // A paused frame stops the clock of the radio for the update after it as well. This starts it again.
                void Resume() => field.Voices.Update(false,0);
                Require(game.Ticks==0 ? null : $"{name}: the match had already run {game.Ticks} ticks");
                // From here on sound only moves with the pictures, however long one takes, and so do the captions.
                using var pace=new FilmPace();
                Listen(name);
                // The radio goes along from the first tick, or it would say something else in the film.
                Resume();
                while (game.Ticks<first-warm*beat && game.Winner==0)
                {
                    game.Tick();
                    for (int k=0;k<3;k++)
                    {
                        field.Voices.Update(false,1f/60);
                        while (field.Voices.Preparing) { yield return null; Resume(); }
                    }
                    if (game.Ticks is 1 or 10 or 100 or 1000) Told();
                    if (game.Ticks%(300*beat)==0) { Told(); yield return null; Resume(); }
                }
                Require(game.Winner==0 ? null : $"{name}: the match was over after {game.Ticks} ticks");
                field.SetPhase(game.Seconds);
                // all: both armies are in the picture, also what nobody of ours sees.
                if (Array.IndexOf(wish,"all")>=0) field.View.RevealEnemies=true;
                yield return Settle(at,span);
                // path=0:674:455:54,21:674:455:54,26:690:480:50 moves the camera: second, x, z, span.
                var stops=ask.TryGetValue("path",out var way) ? way.Split(',').Select(k => k.Split(':').Select(Number).ToArray()).ToArray() : null;
                void Travel(float second)
                {
                    if (stops==null) return;
                    var before=stops.LastOrDefault(k => k[0]<=second) ?? stops[0];
                    var after=stops.FirstOrDefault(k => k[0]>second) ?? before;
                    float t=after==before ? 0 : Mathf.SmoothStep(0,1,(second-before[0])/(after[0]-before[0]));
                    rig.Frame(Vector2.Lerp(new(before[1],before[2]),new(after[1],after[2]),t),Mathf.Lerp(before[3],after[3],t));
                }
                Travel(0);
                using var hand=ask.TryGetValue("play",out var script) ? new Hand(this,script,chosen==null ? share[0] : 0) : null;
                int told=game.Ticks,drawn=0,fired=first-1;
                string said=null;
                // hand: orders to squads in the picture click and are answered as when the player gives them himself. Supply runs are nobody's click.
                if (Array.IndexOf(wish,"hand")>=0) game.OwnDesk.Net.Sent+=call =>
                {
                    if (call.Say==Say.Order && game.OwnDesk.Units[call.Unit].Order is not (Intent.Supply or Intent.SupplyWait) && (game.OwnDesk.Units[call.Unit].Position-rig.Focus).sqrMagnitude<rig.SoundSpan*rig.SoundSpan) field.OrderSound(true);
                };
                var fallen=new HashSet<int>();
                field.Act(Action.Pause);
                Resume();
                // The first picture shows the first tick itself, so the frame before the film takes the last step to it.
                // An opening take has less than the full warmup before its first picture.
                int lead=Mathf.CeilToInt((first-game.Ticks)*30f/beat);
                for (int i=Mathf.Min(0,1-lead);i<count;i++)
                {
                    if (i==-30 && ask.TryGetValue("take",out var squads))
                    {
                        yield return Choose(game.Groups.Where(g => g.Ready && g.Stats.Human).OrderBy(g => (g.Position-at).sqrMagnitude).Take(int.Parse(squads)).ToArray());
                        i+=2; // the frames that took
                    }
                    if (i==0) { heard.sound.Clear(); Tuned.Await(); }
                    Travel(i/30f);
                    if (i>=0) hand?.Move(i);
                    yield return null;
                    // How often the signs of the units jump, over every frame. Goes with -siltline-timings.
                    if (i>=0 && ask.ContainsKey("plates")) hud.PlateMotion(i,count);
                    if (i>=0 && i%30==0) Debug.Log($"VIEW {name}: picture {i}, {i/30f:F2} s, shows tick {field.AirTick:F3}");
                    foreach (var house in game.Structures)
                    {
                        var (began,slabs)=field.View.CollapseTime(house);
                        if (began is not float start || float.IsInfinity(start) || slabs==null || !fallen.Add(house.Id)) continue;
                        Debug.Log($"VIEW {name}: {house.Name} ({house.Id}, {house.Model}) breaks at tick {start:F3}, {(start-first)/beat:F3} s; its slabs start after, fall for, size, land at: "+
                            string.Join("; ",slabs.Select(slab => $"{slab.Start:F3}, {slab.Fall:F3}, {slab.Size:F2}, ({slab.To.x:F1} {slab.To.y:F1} {slab.To.z:F1})")));
                    }
                    // Every round that leaves or lands near the picture, for whoever mixes the sound.
                    foreach (var shot in game.Shots.Where(q => i>=0 && q.Tick>fired && Mathf.Min((q.Muzzle.Ground()-rig.Focus).sqrMagnitude,(q.Impact.Ground()-rig.Focus).sqrMagnitude)<60*60))
                        Debug.Log($"VIEW {name}: {(shot.LaunchTime-first)/beat:F3} s, side {shot.Side} fires a {shot.Weapon} from {shot.Muzzle:F2}{(shot.Seen ? "" : " unseen")}, {shot.Strike} at {shot.Impact:F2} at {(shot.LaunchTime-first)/beat+shot.Flight:F3} s");
                    if (i>=0) fired=game.Ticks;
                    if (game.Ticks!=told && (game.Ticks-first)%(10*beat) is 0 or 10*beat-1) Told();
                    told=game.Ticks;
                    if (lines!=null)
                    {
                        var heardNow=lines.FirstOrDefault(l => i>=0 && i/30f>=l.from && i/30f<l.to);
                        Caption(heardNow.speaker,heardNow.words,heardNow.urgent);
                    }
                    if (field.Voices.Caption!=said && (said=field.Voices.Caption)!=null) Debug.Log($"VIEW {name}: {i/30f:F2} s, {field.Voices.Speaker}: {said}");
                    if (i<0 || i%every!=0 || (chosen==null ? i*share[1]/count!=share[0]-1 : !chosen.Contains(i)) || Tuned.Another()) continue;
                    yield return SavePosed($"{name}{i/every:0000}",picture,true);
                    drawn++;
                }
                Told();
                field.Act(Action.Pause);
                if (!ask.ContainsKey("sound")) { AudioRenderer.Stop(); heard=default; }
                Debug.Log($"VIEW {name}: {drawn} of {count} pictures from tick {first} on");
            }

            // pan=3,30        the camera glides 30 m to the right in three seconds
            IEnumerator Panning(string[] wish)
            {
                // The camera glides to the right at an even pace. Whatever flickers while it moves shows in the film.
                float length=Number(wish[0]), way=Number(wish[1]);
                int drawn=0;
                Vector2 Spot() => at+rig.Right*(way*(drawn/(length*30)-.5f));
                yield return Ready(Spot());
                yield return Roll(name,length,Spot,() => ++drawn);
            }

            IEnumerator Match(string[] battle) => battle.Contains("whole") ? Whole(battle) : battle.Contains("trace") ? Trace(battle) :
                battle.Contains("busy") ? Busiest(battle) : Passage(battle);
        }

#if UNITY_STANDALONE_LINUX
        // Film runners draw in software. Count just the player's main thread, excluding workers and waits.
        struct CpuTime { public long Seconds,Nanoseconds; }
        [System.Runtime.InteropServices.DllImport("libc")]
        static extern int clock_gettime(int clock,out CpuTime time);
        static long FilmClock()
        {
            const int threadCpu=3;
            if (clock_gettime(threadCpu,out var t)!=0) throw new InvalidOperationException("Missing thread CPU clock");
            return t.Seconds*1000000000+t.Nanoseconds;
        }
#else
        static long FilmClock() => Timings.Cpu;
#endif

        static void RideKey(params UnityEngine.InputSystem.Key[] keys)
        {
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
        }

        static IEnumerator CheckFollow(Vector2 at,float span,bool eyes)
        {
            var map=game.Map;
            var start=Clear(map,at,p => map.ClearPlot(p,8));
            var driver=game.StageCheck(1,eyes ? Role.Line : Role.Tank,start);
            var squad=game.StageCheck(1,Role.Line,start+rig.North*12);
            // Point sight and ground contacts use different traces. Place the whole squad out of actual sight.
            var near=start+rig.North*80;
            var hidden=game.StageCheck(-1,Role.Line,near);
            hidden.HoldFire=driver.HoldFire=squad.HoldFire=true;
            var known=new List<VisibleEnemy>();
            bool Unseen()
            {
                game.VisibleEnemies(1,known);
                return hidden.People.All(p=>!known.Any(e=>e.Key==p.Key));
            }
            var cover=Clear(map,near,p =>
            {
                float d=(p-start).sqrMagnitude;
                if (d<40*40 || d>180*180 || !map.ClearPlot(p,4) ||
                    map.ClearView(start,driver.Stats.Eye,p,squad.Stats.Eye)) return false;
                for (int i=0;i<hidden.People.Length;i++)
                    hidden.People[i].ReplayAt(p+new Vector2(i%3-1,i/3),-rig.North);
                hidden.Destination=p;
                driver.Leader.ReplayAt(start,(Quaternion.Euler(0,eyes ? 0 : 30,0)*(p-start).World(0)).Ground().normalized);
                game.Tick();
                return Unseen();
            });
            yield return Settle(start,span);
            Require(Unseen() ? null : "Squad already detected before Follow");
            field.Act(Action.Group,driver.Id);
            var before=(lens.transform.position,lens.transform.rotation,lens.orthographicSize,lens.farClipPlane);
            bool enabled=lens.enabled;
            int pace=Time.captureFramerate;
            lens.enabled=true;
            Time.captureFramerate=30;
            const int samples=45;
            double[] ms=new double[3];
            float nearPlane=lens.nearClipPlane;
            IEnumerator ZoomToEye()
            {
                rig.Steer(1f/30,new CameraInput { Wheel=3 });
                yield return Frames(12);
                Require(!rig.InEyes ? null : "One gesture entered the eye");
                rig.Steer(1f/30,new CameraInput { Wheel=1 });
                yield return Frames(8);
                Require(rig.InEyes && field.View.HeadHidden() ? null : "Second scroll did not enter the eye");
            }
            try
            {
                for (int pass=0;pass<3;pass++)
                {
                    if (pass==1) field.Act(Action.Inspect,0);
                    if (pass==2) RideKey(UnityEngine.InputSystem.Key.Escape);
                    int frames=0;
                    if (pass>0)
                    {
                        long peak=0,wall=0;
                        do
                        {
                            long began=FilmClock(),wait=Timings.Wall;
                            yield return null;
                            peak=Math.Max(peak,FilmClock()-began);
                            wall=Math.Max(wall,Timings.Wall-wait);
                            frames++;
                            if (pass==2 && frames==1) RideKey();
                            Require(!rig.LowView || !field.View.DrawsUnseen() ? null : "Hidden contact during glide");
                        } while (frames<40 && (pass==1 ? !rig.Arrived : rig.LowView));
                        Require(frames<=(pass==1 ? 21 : 15) ? null : "Follow missed the glide time");
                        Debug.Log($"VIEW Follow {(pass==1 ? "in" : "out")} {frames/30f:F3} s at 30 Hz, longest frame {peak*Timings.ToMs:F3} ms CPU, {wall*Timings.ToMs:F1} ms wall");
                    }
                    if (eyes && pass==1) yield return ZoomToEye();
                    yield return Frames(30);
                    bool correct=pass==1 ? field.Following && !lens.orthographic && field.OpenRoofs.Count==0 && rig.InEyes==eyes :
                        rig.OnField && !field.View.HeadHidden() && lens.nearClipPlane==nearPlane &&
                        before.Equals((lens.transform.position,lens.transform.rotation,lens.orthographicSize,lens.farClipPlane));
                    Require(correct ? null : "Follow did not restore the field");
                    long elapsed=FilmClock();
                    for (int i=0;i<samples;i++) yield return null;
                    ms[pass]=(FilmClock()-elapsed)*Timings.ToMs/samples;
                    Require(ms[pass]>0 ? null : "No frame samples");
                    if (pass==1)
                    {
                        var projected=lens.WorldToViewportPoint(cover.World(map.Elevation(cover)+squad.Stats.Eye));
                        Require(projected.z>0 && projected.x>0 && projected.x<1 && projected.y>0 && projected.y<1
                            ? null : $"Hidden squad outside the picture at {projected}");
                        Require(!field.View.RevealEnemies && !field.View.DrawsUnseen() ? null : "Follow drew an unreported enemy");
                        Require(hidden.People.All(p=>!field.View.InSight.Contains(p.Key)) ? null : "Follow discovered the hidden squad");
                    }
                }
                double added=ms[1]-(ms[0]+ms[2])*.5;
                Debug.Log($"VIEW Follow {samples} rendered frames each, flat {ms[0]:F3} ms, {(eyes ? "eyes" : "beside")} {ms[1]:F3} ms, flat again {ms[2]:F3} ms, "+
                    $"added {added:F3} ms. No hidden enemies drawn");

                lens.enabled=false;
                yield return ActFor(Action.Inspect,0,24);
                if (eyes)
                {
                    yield return ZoomToEye();
                    var facing=lens.transform.forward;
                    var centre=lens.pixelRect.center;
                    yield return PointFor(centre,left:true);
                    yield return PointFor(centre+Vector2.right*lens.pixelWidth*.2f,left:true,frames:6);
                    Require(rig.InEyes && Vector3.Angle(facing,lens.transform.forward) is >5 and <67 ? null : "Could not look aside");
                    yield return PointFor(centre,frames:24);
                    Require(rig.InEyes && Vector3.Angle(facing,lens.transform.forward)<1 ? null : "Did not return to the soldier’s gaze");
                    Require(rig.SoundHeight is float y && Vector3.Distance(rig.SoundFocus.World(y),lens.transform.position)<.01f ?
                        null : "Listener left the animated eye");
                    yield return PressKey(UnityEngine.InputSystem.Key.RightArrow);
                    Require(field.SelectedPerson==1 && field.Following && !field.View.HeadHidden() && lens.nearClipPlane==nearPlane ?
                        null : "Changing soldiers left his head hidden");
                    yield return PressKey(UnityEngine.InputSystem.Key.LeftArrow);
                    Require(field.SelectedPerson==0 ? null : "Left arrow did not come back");
                    yield return ZoomToEye();
                    yield return PressKey(UnityEngine.InputSystem.Key.J);
                    yield return Frames(24);
                    Require(!field.Following && rig.OnField && !field.View.HeadHidden() && lens.nearClipPlane==nearPlane ?
                        null : "Back to squad did not give the lens back");
                    yield return ActFor(Action.Inspect,0,24);
                    yield return ZoomToEye();
                }
                else
                {
                    bool paused=field.Paused;
                    if (paused) yield return ActFor(Action.Pause);
                    Require(hud.HasPanelControl(Action.TakeWheel,0) ? null : "No control button beside the followed tank");
                    yield return Click(Action.TakeWheel);
                    Require(field.AtControls ? null : "Button did not take control");
                    yield return Click(lens.pixelRect.center);
                    Require(field.AtControls && field.First==game.Groups[driver.Id] ? null : "Missed click lost control");
                    yield return Frames(20);
                    var ahead=lens.transform.forward;
                    var chassis=driver.Leader.Facing;
                    // The hull comes round under the player. What he looks at stays in the middle of the picture.
                    driver.Leader.Facing=driver.Leader.PreviousFacing=Person.Rotate(chassis,70);
                    yield return Frames(20);
                    Require(Vector3.Angle(ahead,lens.transform.forward)<.05f ? null : "The hull turned the player's view with it");
                    driver.Leader.Facing=driver.Leader.PreviousFacing=chassis;
                    yield return MoveMouse(new Vector2(lens.pixelWidth*.1f,0));
                    float turned=Vector2.SignedAngle(lens.transform.forward.Ground(),ahead.Ground());
                    Require(Mathf.Abs(turned-18*field.Prefs.Turn.Factor)<.5f && Mathf.Abs(lens.transform.right.y)<.001f ?
                        null : $"The mouse turned the view {turned} degrees");
                    yield return PressKey(field.Prefs.Keys.Physical(Action.TakeWheel));
                    Require(!field.AtControls && field.Following ? null : "The key did not return control");
                    yield return PressKey(field.Prefs.Keys.Physical(Action.TakeWheel));
                    Require(field.AtControls ? null : "Single key did not take control");
                    yield return PressKey(UnityEngine.InputSystem.Key.Escape);
                    Require(!field.AtControls && field.Following ? null : "Esc did not return control and keep Follow");
                    if (paused) yield return ActFor(Action.Pause);
                }
                Require(game.Move(game.Groups[driver.Id],start+rig.Right*18) ? null : "Move refused during Follow");
                for (int i=0;i<3*Production.TicksPerSecond;i++) game.Tick();
                yield return null;
                Require(rig.Arrived && field.Following && field.First==game.Groups[driver.Id] ? null : "New orders lost the driver");
                var lead=driver.People[field.SelectedPerson];
                if (eyes) lead.ReplayDeath(map,game.Ticks);
                else lead.Wound(false,game.Ticks,damage:driver.Durability);
                for (int i=0;i<3*Production.TicksPerSecond;i++) game.Tick();
                yield return Frames(24);
                Require(lead.Health==Condition.Dead && !field.Following && rig.OnField && !field.View.HeadHidden() && lens.nearClipPlane==nearPlane ?
                    null : $"Lost driver {lead.Slot} ({lead.Health}), report {game.Groups[driver.Id].Reports[lead.Slot].Condition}, "+
                    $"following {field.Following}, flat {lens.orthographic}, hidden {field.View.HeadHidden()}, near {lens.nearClipPlane}");
                Debug.Log("VIEW Follow stayed through a new order, returned on destruction");

                var truck=game.StageCheck(1,Role.Hauler,Clear(map,squad.Position+rig.North*13,p=>map.ClearPlot(p,6)));
                game.Tick();
                yield return null;
                field.Act(Action.Group,squad.Id);
                yield return ActFor(Action.Inspect,squad.Leader.Slot,24);
                Require(rig.Arrived && field.Following ? null : "Could not follow the boarding squad");
                if (eyes) yield return ZoomToEye();
                Require(game.Board(game.Groups[squad.Id],game.Groups[truck.Id]));
                for (int i=0;i<90*Production.TicksPerSecond && squad.Riding==null;i++) game.Tick();
                for (int i=0;i<3*Production.TicksPerSecond;i++) game.Tick();
                yield return Frames(24);
                Require(squad.Riding==truck && field.Following && rig.LowView && !field.View.HeadHidden() && lens.nearClipPlane==nearPlane ?
                    null : "Boarding ended Follow or left the lens in a soldier's eyes");
                Debug.Log("VIEW Follow rode along when the squad boarded");
                yield return PressKey(UnityEngine.InputSystem.Key.Escape);
                yield return Frames(48);
                Require(!field.Following && rig.OnField ? null : "Esc did not end the ride");

                Require(added<=2 ? null : $"Follow cost {added:F3} ms more than the field");
                if (eyes) yield break;

                var random=new System.Random(25012);
                var roles=new[]{Role.Line,Role.Medic,Role.Scout,Role.Guard,Role.Tank,Role.IFV,Role.Hauler,Role.Warden};
                var houses=game.Structures.Where(b=>!b.Collapsed && b.Service==null && !b.Cleared).ToArray();
                var units=new Group[200];
                for (int i=0;i<units.Length;i++)
                {
                    var role=roles[random.Next(roles.Length)];
                    var house=houses[random.Next(houses.Length)];
                    var way=(Quaternion.Euler(0,random.Next(360),0)*Vector3.forward).Ground();
                    var spot=house.Door+(house.Door-house.Center).normalized*(2+random.Next(11));
                    if (!map.Routes.Nearest(spot,Profile.Roster[(int)role].Travel,out var point,24))
                        throw new InvalidOperationException("No approach to "+house.Name);
                    var unit=game.StageCheck(1,role,point);
                    unit.Leader.ReplayAt(point,way);
                    units[i]=game.Groups[unit.Id];
                }
                game.Tick();
                yield return null;
                foreach (var unit in units)
                {
                    int slot=unit.FollowSlot();
                    Require(slot>=0 ? null : unit.Call+" cannot be followed");
                    rig.Follow(field,unit,slot,game.FriendlyMotion(unit,slot,1),1,1);
                    var eye=lens.transform.position;
                    Require(eye.y>field.View.CameraFloor(eye.Ground()) && !houses.Any(h=>h.Contains(eye.Ground()) && eye.y<h.Foundation+h.Height)
                        ? null : $"{unit.Role} camera within a wall or ground at {eye}");
                    foreach (var other in units)
                    {
                        if (other.Stats.Human) continue;
                        var pose=game.FriendlyMotion(other,0,1);
                        var offset=eye-pose.Position.World(map.ViewedFloor(pose.Position));
                        var right=Vector2.Perpendicular(pose.Facing);
                        var local=new Vector3(Vector2.Dot(offset.Ground(),pose.Facing),offset.y,Vector2.Dot(offset.Ground(),right));
                        Require(!other.Vehicle.Plates.Hull.Contains(local) ? null : $"{unit.Role} eye within {other.Call}");
                    }
                    rig.EndCampShot();
                }
                Debug.Log($"VIEW Follow {units.Length} random units by buildings, no lens inside a wall, hull or ground");
            }
            finally
            {
                if (rig.LowView) rig.EndCampShot();
                lens.enabled=enabled;
                Time.captureFramerate=pace;
            }
        }

        // Borrow the field override so the drone can still switch it out. Leave the shared profile alone.
        sealed class NeutralLook : IDisposable
        {
            readonly VolumeProfile profile;
            readonly Tonemapping mapping;
            readonly TextureCurveParameter master;
            readonly TextureCurve original;

            internal NeutralLook()
            {
                profile=lens.GetComponents<Volume>().Select(v=>v.profile)
                    .Single(p=>p.TryGet<ColorCurves>(out var c) && c.master.overrideState);
                profile.TryGet(out ColorCurves curves);
                master=curves.master;
                original=master.value;
                var curve=new TextureCurve(new Keyframe[] { new(0,0),new(.055f,.044f),new(.18f,.16f),
                    new(.48f,.52f),new(.76f,.82f),new(1,1) },0,false,Vector2.up);
                for (int i=0;i<curve.length;i++) curve.SmoothTangents(i,0);
                mapping=profile.Add<Tonemapping>();
                mapping.mode.Override(TonemappingMode.Neutral);
                master.value=curve;
            }

            public void Dispose()
            {
                master.value.Release();
                master.value=original;
                profile.Remove<Tonemapping>();
                Destroy(mapping);
            }
        }

        // A new match that stands still. The seed stays for the matches after it.
        static Skirmish Fresh(MatchRules rules,int? seed=null)
        {
            if (seed!=null) FieldGame.ReplaySeed=seed;
            field.Restart(rules);
            if (!field.Paused) field.Act(Action.Pause);
            return game;
        }

        // Looks at a place and waits until all that stands there is on screen.
        static IEnumerator Settle(Vector2 at,float span)
        {
            rig.Frame(at,span);
            return SettleSurvey();
        }

        // Reapply the shot once the survey has finished moving the view.
        static IEnumerator FrameAfterSurvey(Vector2 at,float span)
        {
            yield return Settle(at,span);
            rig.Frame(at,span);
        }

        static RenderTexture BeginCapture(int width,int height)
        {
            var picture=CaptureBuffer(width,height);
            CaptureTarget(picture);
            return picture;
        }

        static void EndCapture(RenderTexture picture,RenderTexture back=null)
        {
            CaptureTarget(back ? back : picture==target ? null : target);
            picture.Release();
            Destroy(picture);
        }

        // Through the real setup menu, as a player starts a match.
        static IEnumerator Deploy(District map,int goal=0)
        {
            yield return ActFor(Action.Setup);
            field.Act(Action.District,(int)map);
            field.Act(Action.ChangeMode,(int)BattleMode.TownControl);
            if (goal>0) field.Act(Action.TownGoal,goal);
            yield return null;
            field.Act(Action.Deploy);
            while (field.Menu==Panel.Loading) yield return null;
            Require(game.Map.Layout.Id==map ? null : "The match opened on "+game.Map.Layout.Id);
            // The page that led here still lies over the battle for half a second and shows its towns. A script that puts another
            // battle in its place at once would pull them away from under it.
            // It fades in real time, and pictures nobody films can take a few milliseconds each. The battle stands still meanwhile,
            // so that a film begins at the same moment of it on every machine.
            field.Act(Action.Pause);
            for (float until=Time.realtimeSinceStartup+5;hud && hud.Veiled && Time.realtimeSinceStartup<until;) yield return null;
            field.Act(Action.Pause);
        }

        // Totals by kind, then every object, heaviest first. A picture or mesh that scripts can read is held twice.
        // What the speakers play from now on, frame by frame, until the next call. That is written as a .wav beside the pictures.
        static (string name,List<float> sound) heard;
        static void Listen(string name)
        {
            if (heard.name!=null)
            {
                AudioRenderer.Stop();
                Wave(System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,$"../../{heard.name}.wav")),heard.sound,AudioSettings.outputSampleRate,2);
                Debug.Log($"VIEW {heard.name}.wav: {heard.sound.Count/2f/AudioSettings.outputSampleRate:F1} s, loudest {heard.sound.Select(Mathf.Abs).DefaultIfEmpty().Max():F2}");
            }
            heard=default;
            if (name==null) return;
            Require(AudioSettings.speakerMode==AudioSpeakerMode.Stereo && AudioRenderer.Start() ? null : name+": no stereo sound to record");
            heard=(name,new List<float>());
        }

        static void Weigh(string name)
        {
            const float mb=1048576;
            // A release player reports nothing for a picture that only the graphics card holds.
            static float Size(UnityEngine.Object o)
            {
                if (o is Texture2D or Texture2DArray)
                {
                    var t=(Texture)o;
                    int layers=t is Texture2DArray array ? array.depth : 1;
                    return UnityEngine.Experimental.Rendering.GraphicsFormatUtility.ComputeMipChainSize(t.width,t.height,t.graphicsFormat,t.mipmapCount)
                        *layers*(t.isReadable ? 2 : 1)/mb;
                }
                return UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(o)*(o is Mesh { isReadable:true } ? 2 : 1)/mb;
            }
            var held=Resources.FindObjectsOfTypeAll<UnityEngine.Object>().Select(o => (it:o,size:Size(o)))
                .Where(o => o.size>0).OrderByDescending(o => o.size).ToArray();
            string Shape(UnityEngine.Object o) => o switch
            {
                RenderTexture t => $"{t.width}x{t.height}x{t.volumeDepth} {t.graphicsFormat} {t.depthStencilFormat}, {t.antiAliasing} samples",
                Texture2DArray t => $"{t.width}x{t.height}x{t.depth} {t.graphicsFormat}, {t.mipmapCount} mips{(t.isReadable ? ", readable" : "")}",
                Texture t => $"{t.width}x{t.height} {t.graphicsFormat}, {t.mipmapCount} mips{(t.isReadable ? ", readable" : "")}",
                Mesh m => $"{m.vertexCount} corners, {m.blendShapeCount} shapes{(m.isReadable ? ", readable" : "")}",
                AnimationClip a => $"{a.length:F1} s at {a.frameRate:F0}",
                AudioClip a => $"{a.length:F1} s, {a.channels} at {a.frequency}, {a.loadType}, {a.loadState}, {Size(a)*mb/(a.samples*a.channels*2f):P0} of plain",
                _ => ""
            };
            var lines=held.GroupBy(o => o.it.GetType().Name).OrderByDescending(g => g.Sum(o => o.size))
                .Select(g => $"{g.Sum(o => o.size),9:F2} {g.Count(),6} {g.Key}")
                .Append($"{held.Sum(o => o.size),9:F2} in all; graphics driver {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver()/mb:F0}, "+
                    $"engine {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong()/mb:F0}, scripts {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()/mb:F0}")
                .Concat(held.Select(o => $"{o.size,9:F2} {o.it.GetType().Name} {o.it.name}  {Shape(o.it)}"))
                .Concat(Holders(held.Select(o => o.it).OfType<Texture2D>().Where(t => t.width*t.height>=512*512)));
            System.IO.File.WriteAllLines(System.IO.Path.Combine(Application.dataPath,"../../"+name+".txt"),lines);
            Require(FieldEffects.CheckBurstSheets(held.Where(o=>o.it is Texture2D).Select(o=>o.it.name).ToHashSet()));
        }

        // For each large picture the materials that hold it, and on how many renderers each of them sits right now.
        // Things drawn in crowds without a renderer count as 0, so a 0 is a question and no proof.
        static IEnumerable<string> Holders(IEnumerable<Texture2D> pictures)
        {
            var worn=new Dictionary<Material,int>();
            foreach (var r in Resources.FindObjectsOfTypeAll<Renderer>())
                foreach (var m in r.sharedMaterials) if (m) worn[m]=worn.GetValueOrDefault(m)+1;
            var used=Resources.FindObjectsOfTypeAll<Material>().Where(m => m.shader)
                .SelectMany(m => m.GetTexturePropertyNames().Select(n => m.GetTexture(n)).Where(t => t).Distinct().Select(t => (t,m))).ToLookup(o => o.t,o => o.m);
            return pictures.Select(t => $"HELD {t.name}: "+(used[t].Any() ?
                string.Join(", ",used[t].GroupBy(m => m.name).Select(g => $"{g.Key} x{g.Sum(m => worn.GetValueOrDefault(m))}").Take(12)) : "no material"));
        }

        // The nearest straight stretch of road that long, as level across the picture as it gets. Moves the place to its middle.
        static Vector2 Street(Battlefield map,Vector2 right,float length,ref Vector2 at)
        {
            var near=at;
            foreach (int degrees in new[]{0,15,-15,30,-30,45,-45,60,-60,75,-75,90})
            {
                var way=(Vector2)(Quaternion.Euler(0,0,degrees)*right);
                bool Fits(Vector2 q) => (q-near).sqrMagnitude<150*150 &&
                    Enumerable.Range(0,Mathf.CeilToInt(length)+1).All(i => map.OnRoad(q+way*(i-length*.5f)) && map.ClearPlot(q+way*(i-length*.5f),1));
                try { at=Clear(map,near,Fits); }
                catch (InvalidOperationException) { continue; }
                return way*length;
            }
            throw new InvalidOperationException($"No straight {length:F0} m of road near {near} on {map.Layout.Name}");
        }

        // The longest fence or garden wall of that kind within 200 m: its middle, its direction and half its length. Rails in one line are one fence.
        static (Vector2 at,Vector2 along,float half) Standing(Battlefield map,string kind,Vector2 near)
        {
            var spans=new List<(Vector2 a,Vector2 b)>();
            foreach (var prop in map.Layout.props)
            {
                if (prop.model!=kind && prop.variety!=kind || (prop.Point-near).sqrMagnitude>200*200) continue;
                if (kind=="SplitRail")
                {
                    var step=(Quaternion.Euler(0,prop.yaw,0)*Vector3.right).Ground()*1.75f;
                    spans.Add((prop.Point-step,prop.Point+step));
                    continue;
                }
                foreach (var (a,b,height,width) in Architecture.Cover(prop).WallSections)
                    if (height*prop.size<=1.25f && width*prop.size<=.7f)
                        spans.Add((Footprint.ToWorld(new Vector2(-a.x,a.y)*prop.size,prop.Point,prop.yaw),Footprint.ToWorld(new Vector2(-b.x,b.y)*prop.size,prop.Point,prop.yaw)));
            }
            var best=(at:Vector2.zero,along:Vector2.up,half:0f);
            foreach (var (a,b) in spans)
            {
                var way=(b-a).normalized;
                float lo=0,hi=(b-a).magnitude;
                for (bool more=true;more;)
                {
                    more=false;
                    foreach (var (c,d) in spans)
                    {
                        if (Mathf.Abs(Vector2.Dot(c-a,Vector2.Perpendicular(way)))>.5f || Mathf.Abs(Vector2.Dot(d-a,Vector2.Perpendicular(way)))>.5f) continue;
                        float from=Mathf.Min(Vector2.Dot(c-a,way),Vector2.Dot(d-a,way)), to=Mathf.Max(Vector2.Dot(c-a,way),Vector2.Dot(d-a,way));
                        if (from>hi+.3f || to<lo-.3f || from>=lo && to<=hi) continue;
                        lo=Mathf.Min(lo,from);
                        hi=Mathf.Max(hi,to);
                        more=true;
                    }
                }
                var middle=a+way*(lo+hi)*.5f;
                var side=Vector2.Perpendicular(way);
                float room=hi-lo<12 ? 2 : 10;
                if ((hi-lo)*.5f>best.half+.1f && map.ClearPlot(middle+side*room,1) && map.ClearPlot(middle-side*room,1)) best=(middle,way,(hi-lo)*.5f);
            }
            if (best.half==0) throw new InvalidOperationException($"No {kind} a man could climb within 200 m of {near} on {map.Layout.Name}");
            return best;
        }

        static Profile CourseVehicle(string role) => role=="FieldBus" ? Profile.FieldBus : Profile.Roster[(int)Enum.Parse<Role>(role)];

        // Read the transforms after the pose pass. Keep holes separate from ordinary ground
        // so a gap can be checked against its two supports in the corresponding frame.
        sealed class RunningTrace : IDisposable
        {
            readonly Battlefield map;
            readonly FieldView.VehicleRig v;
            readonly FieldView view;
            readonly Group group;
            readonly Camera muted;
            readonly System.IO.StreamWriter output;
            readonly Transform[] shoes;
            readonly Vector3?[] lastContact;
            readonly (Transform part,Vector3 point,float floor)[] profile;
            readonly System.IO.StreamWriter clearances;
            Vector3 previous,nose,heading;
            Vector2 phase;

            public RunningTrace(Group group,string name,bool numbersOnly)
            {
                map=game.Map;
                this.group=group;
                view=field.View;
                v=view.ReplayRig(group);
                if (v.LeftRun!=null)
                {
                    shoes=v.TrackFrame.Cast<Transform>().Where(t=>t.name.Contains("_Pad") || t.name.Contains("_Belt")).ToArray();
                    Require(shoes.Length==Mathf.RoundToInt((v.LeftRun.Length+v.RightRun.Length)/v.Pitch) ? null : name+" missing links");
                    lastContact=new Vector3?[shoes.Length];
                }
                profile=new (Transform,Vector3,float)[v.Wheels.Length+(shoes?.Length??0)];
                var path=System.IO.Path.Combine(Application.dataPath,"../../"+name);
                clearances=System.IO.File.CreateText(path+"-profile.csv");
                clearances.WriteLine("frame,part,side_m,along_m,height_m,floor_m,gap_m,hub,hub_along_m,droop_left_m,terrain_change_m,hub_gap_m");
                output=System.IO.File.CreateText(path+".csv");
                output.WriteLine("model,frame,min_m,max_m,hole_m,low,high,forward_m,yaw_rad,half_track_m,left_m,right_m,steer_deg,pitch_deg,roll_deg,speed,planar_m,slip_m,shoes,hole_min_m,returning");
                if (numbersOnly && lens.enabled)
                {
                    muted=lens;
                    muted.enabled=false;
                }
            }

            public void Sample(int frame,bool returning=false)
            {
                float low=float.PositiveInfinity,high=float.NegativeInfinity,hole=0,holeLow=float.PositiveInfinity;
                var forward=-v.Body.forward;
                float slip=0;
                int contacts=0,samples=0;
                string bottom="",top="";
                void Contact(Transform part,Vector3 p)
                {
                    var q=p.Ground();
                    float floor=Footing.Surface(map,q,part.right.Ground()*v.PrintWidth);
                    profile[samples++]=(part,p,floor);
                    float gap=p.y-floor;
                    if (floor<map.Natural(q)-.005f)
                    {
                        holeLow=Mathf.Min(holeLow,gap);
                        hole=Mathf.Max(hole,gap);
                        return;
                    }
                    if (gap<low) { low=gap; bottom=part.name; }
                    if (gap>high) { high=gap; top=part.name; }
                }
                for (int i=0;i<v.Wheels.Length;i++)
                {
                    var wheel=v.Wheels[i];
                    Contact(wheel,wheel.position+Vector3.Cross(wheel.right,v.Tyres[i].Run).normalized*v.RollingRadius(i));
                }
                if (shoes!=null)
                {
                    Require(v.DetailedTracks==true ? null : v.Spec.Build+" has no moving track in this frame");
                    float sole=v.Axles[0].y-v.LeftRun.Radius;
                    var axis=(forward+nose).normalized;
                    for (int i=0;i<shoes.Length;i++)
                    {
                        var shoe=shoes[i];
                        var p=shoe.localPosition;
                        var last=lastContact[i];
                        lastContact[i]=null;
                        if (p.z<v.Front || p.z>v.Rear || p.y>v.Axles[0].y) continue;
                        var point=shoe.position-shoe.up*sole;
                        Contact(shoe,point);
                        lastContact[i]=point;
                        if (!last.HasValue) continue;
                        slip+=Mathf.Abs(Vector3.Dot(point-last.Value,axis));
                        contacts++;
                    }
                }
                Require(float.IsFinite(low) || float.IsFinite(holeLow) ? null : v.Spec.Build+" has no supported contacts");
                // Keep both ends of the run so a gap over a hollow can be distinguished from a floating wheel.
                if (low<-.03f || holeLow<-.03f || high>.05f || hole>.05f)
                {
                    Span<bool> sampled=stackalloc bool[v.Hubs.Length];
                    sampled.Clear();
                    void Record(Transform part,Vector3 point,float floor,Transform hub,float droop,float hubGap)
                    {
                        var local=v.Body.InverseTransformPoint(point);
                        float change=floor-map.Natural(point.Ground());
                        clearances.WriteLine(FormattableString.Invariant($"{frame},{part.name},{local.x:F4},{-local.z:F4},{point.y:F5},{floor:F5},{point.y-floor:F5},{hub.name},{-hub.localPosition.z:F4},{droop:F5},{change:F5},{hubGap:F5}"));
                    }
                    (Vector3 point,float floor) Under(int index)
                    {
                        var point=v.Hubs[index].position-v.Body.up*v.Axles[index].y;
                        return (point,Footing.Surface(map,point.Ground(),v.Body.right.Ground()*v.PrintWidth));
                    }
                    for (int i=0;i<samples;i++)
                    {
                        var (part,point,floor)=profile[i];
                        // A rim can lift the far axle over untouched ground. Record
                        // actual extension there, not just the depth under the tyre.
                        var hub=part;
                        float hubGap=point.y-floor;
                        float droop;
                        if (shoes==null) droop=v.Stroke+v.Tyres[i].Travel;
                        else
                        {
                            var local=v.Body.InverseTransformPoint(point);
                            int nearest=-1;
                            float best=float.PositiveInfinity;
                            for (int j=0;j<v.Hubs.Length;j++)
                            {
                                var p=v.Hubs[j].localPosition;
                                float distanceAlong=Mathf.Abs(p.z-local.z);
                                if (p.x*local.x<=0 || distanceAlong>=best) continue;
                                best=distanceAlong;
                                nearest=j;
                            }
                            Require(nearest>=0 ? null : part.name+" has no roller on this side");
                            sampled[nearest]=true;
                            hub=v.Hubs[nearest];
                            droop=v.Stroke+hub.localPosition.y-v.Axles[nearest].y;
                            // The last sampled shoe can be a full pitch inside the end roller.
                            // Its hub height at rest includes both roller and shoe thickness.
                            var under=Under(nearest);
                            hubGap=under.point.y-under.floor;
                        }
                        Record(part,point,floor,hub,droop,hubGap);
                    }
                    // A shoe crossing an end roller can leave it with no nearest pad.
                    // Report its support separately, outside the measured shoe extrema.
                    for (int i=0;i<sampled.Length;i++)
                    {
                        if (sampled[i]) continue;
                        var hub=v.Hubs[i];
                        var (point,floor)=Under(i);
                        Record(hub,point,floor,hub,v.Stroke+hub.localPosition.y-v.Axles[i].y,point.y-floor);
                    }
                }
                var at=v.Body.position;
                float distance=frame==0 ? 0 : Vector3.Dot(at-previous,(forward+nose).normalized);
                var facing=view.ReplayForward(group);
                float planar=frame==0 ? 0 : Vector2.Dot(v.TravelStep,(heading+facing).Ground().normalized);
                float yaw=frame==0 ? 0 : Vector3.SignedAngle(heading,facing,Vector3.up)*Mathf.Deg2Rad;
                float Delta(int side,FieldView.TrackRun run) => frame==0 || run==null ? 0 :
                    Mathf.Repeat(v.Run[side]-phase[side]+run.Length*.5f,run.Length)-run.Length*.5f;
                float steer=v.Wheels.Length==0 ? 0 : v.Tyres[Array.FindIndex(v.Axles,p=>p.z==v.Front)].Lock*Mathf.Rad2Deg;
                static float? Finite(float value) => float.IsFinite(value) ? value : null;
                output.WriteLine(FormattableString.Invariant($"{v.Spec.Build},{frame},{Finite(low):F5},{Finite(high):F5},{hole:F5},{bottom},{top},{distance:F6},{yaw:F6},{v.Track:F5},{Delta(0,v.LeftRun):F6},{Delta(1,v.RightRun):F6},{steer:F3},{v.Pitching-v.Bed.x:F4},{v.Sway-v.Bed.y:F4},{v.Speed:F4},{planar:F6},{slip:F6},{contacts},{Finite(holeLow):F5},{returning}"));
                (previous,nose,heading,phase)=(at,forward,facing,v.Run);
            }

            public void Dispose()
            {
                if (muted) muted.enabled=true;
                clearances.Dispose();
                output.Dispose();
            }
        }

        static Vector2 Clear(Battlefield map,Vector2 near,Func<Vector2,bool> fits)
        {
            const int step=4;
            var spots=from z in Enumerable.Range(0,Mathf.FloorToInt(map.Size.Height)/step)
                from x in Enumerable.Range(0,Mathf.FloorToInt(map.Size.Width)/step)
                let q=new Vector2(x,z)*step
                orderby (q-near).sqrMagnitude
                select q;
            foreach (var q in spots) if (fits(q)) return q;
            throw new InvalidOperationException($"No open ground on {map.Layout.Name}");
        }

        // Squads in front, fighting vehicles behind them, then the vehicles that build, carry and mend.
        static Vector2 Parade(Vector2 near,string[] only,bool here=false)
        {
            const float lane=8.6f;
            Vector2 axis=rig.Right,north=rig.North;
            var at=here ? near : Clear(game.Map,near,q =>
            {
                for (int z=-16;z<=32;z+=4)
                for (int x=-28;x<=28;x+=4)
                    if (!game.Map.ClearPlot(q+axis*x+north*z,3)) return false;
                return true;
            });
            bool roles=only?[0]=="Roles";
            var fielded=Profile.Orders.Where(m => m!=Profile.Runner && game.Company.Offers(m) &&
                (roles ? m.Human : only==null || only.Contains(m.Family.ToString()))).ToArray();
            void Stand(Person p,Vector2 spot,Vector2 facing)
            {
                p.Previous=p.Position=spot;
                p.ReplayFace(facing);
                p.Duty=Duty.Waiting;
            }
            bool Fights(Profile m) => m.Family is Role.Tank or Role.IFV or Role.AFV or Role.Warden || Profile.Battery(m.Family);
            var quarter=(axis*.62f-north).normalized;
            foreach (bool front in new[]{true,false})
            {
                var row=fielded.Where(m => !m.Human && Fights(m)==front).OrderByDescending(m => m.Cost).ToArray();
                for (int i=0;i<row.Length;i++)
                {
                    var team=game.StageCheck(1,row[i],at);
                    Stand(team.Leader,at+axis*((i-(row.Length-1)*.5f)*lane)+north*(front ? 6 : 19),quarter);
                    Debug.Log($"PARADE {game.Company.Faction} {(front ? "front" : "rear")} {i+1}: {row[i].OrderName(game.Company.Faction)} ({team.Vehicle.Build})");
                }
            }
            var squads=fielded.Where(m => m.Human).ToArray();
            if (roles)
            {
                squads=squads.OrderBy(m => m.Family!=Role.Line).ToArray();
                for (int i=0;i<squads.Length;i++)
                {
                    var team=game.StageCheck(1,squads[i],at);
                    var one=team.People.FirstOrDefault(p => p.MemberRole==squads[i].Family) ?? team.Leader;
                    foreach (var p in team.People) if (p!=one) Stand(p,game.Map.Yard,-north);
                    Stand(one,at+axis*((i-(squads.Length-1)*.5f)*1.1f)-north*5,(axis*.2f-north).normalized);
                    Debug.Log($"PARADE {game.Company.Faction} role {i+1}: {squads[i].OrderName(game.Company.Faction)}");
                }
                return at;
            }
            float width=squads.Sum(m => m.Members*.95f+1.2f)-1.2f,along=-width*.5f;
            foreach (var model in squads)
            {
                var team=game.StageCheck(1,model,at);
                foreach (var p in team.People) { Stand(p,at+axis*along-north*5,(axis*.2f-north).normalized); along+=.95f; }
                along+=1.2f;
                Debug.Log($"PARADE {game.Company.Faction} squad: {model.OrderName(game.Company.Faction)}, {team.People.Length} soldiers");
            }
            return at;
        }

        // -check-suppress -with Tank [-army China] [-near]. That vehicle keeps a house full of enemies under fire, filmed for fourteen
        // seconds, a picture a tick, from play height or the turret up close. The log tells which windows each gun fired at, in order.
        static IEnumerator Covering()
        {
            const int second=Production.TicksPerSecond, length=14*second;
            var role=Enum.Parse<Role>(Value("-with"));
            var army=Enum.Parse<Faction>(Value("-army") ?? nameof(Faction.Union));
            bool near=Flag("-near");
            string tag=$"Cover{army}{role}{(near ? "Near" : "Play")}";
            yield return Deploy(District.Foundry);
            Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:army,aiMask:0));
            yield return null;
            static int Windows(Structure b,Vector2 from) => Enumerable.Range(0,b.Holders.Length).Count(i => b.Faces(i,from,true));
            var (house,street,views)=Approach(b => !b.Tower && Windows(b,b.Door+(b.Door-b.Center).normalized*44)>=5);
            var spot=views.OrderByDescending(q => game.Map.ClearPlot(q,5)).ThenByDescending(q => Windows(house,q)).First();
            var hosts=game.StageCheck(-1,Role.Line,Vector2.Lerp(house.Door,street,.2f),game.ReplayCall(-1,Role.Line));
            game.ReplayHold(hosts,house);
            game.AdvanceUntil(60*second,()=>hosts.People.All(p => p.AtPost));
            var crew=game.StageCheck(1,role,spot,game.ReplayCall(1,role));
            var hull=crew.Leader;
            hull.ReplayFace(Quaternion.Euler(0,0,35)*(house.Center-spot).normalized);
            game.Tick();
            field.SetPhase(200);
            yield return CleanView();
            var picture=BeginCapture(1280,720);
            yield return FrameAfterSurvey(near ? spot : (spot+house.Center)*.5f,near ? 13 : 46);
            Require(game.SuppressAreaOrder(game.Groups[crew.Id],house.Center,true));
            var strings=new Dictionary<string,List<(int window,int rounds)>>();
            int Nearest(Vector3 impact) => Enumerable.Range(0,house.Holders.Length).Where(house.HasPort)
                .OrderBy(i => (house.PortOrigin(i).World(game.Map.Elevation(house.PortOrigin(i))+house.Floor+house.Storey(i)+house.PortHeight(i))-impact).sqrMagnitude).First();
            float swung=0;
            int down=0,open=0,pictures=0,start=game.Ticks,last=start;
            var bearing=hull.TurretFacing;
            field.Act(Action.Pause);
            using var pace=new FilmPace(2*second);
            while (last<start+length)
            {
                yield return null;
                if (game.Ticks==last) continue;
                Require(game.Ticks==last+1 ? null : tag+" skipped a tick");
                last=game.Ticks;
                swung+=Vector2.Angle(bearing,hull.TurretFacing);
                bearing=hull.TurretFacing;
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=last || shot.Side!=1) continue;
                    string gun=$"{shot.Weapon} {shot.Mount}";
                    if (!strings.TryGetValue(gun,out var told)) strings[gun]=told=new();
                    int window=Nearest(shot.Impact);
                    if (told.Count>0 && told[^1].window==window) told[^1]=(window,told[^1].rounds+1); else told.Add((window,1));
                }
                foreach (var p in hosts.People)
                    if (p.Mobile && p.AtPost && house.Faces(p.Post,spot,true)) { ++open; if (p.Pinned || p.Ducked) ++down; }
                yield return SavePosed($"{tag}{last-start-1:0000}",picture,true);
                ++pictures;
            }
            field.Act(Action.Pause);
            Debug.Log($"VIEW {tag}: {crew.Vehicle.Build} at {spot}, {Vector2.Distance(spot,house.Center):F0} m from {house.Name} ({house.Model}), {Windows(house,spot)} windows face it; "+
                $"the turret swung {swung:F0} degrees in all; heads down {(open==0 ? 0 : 100*down/open)}% of the time; {pictures} pictures; "+
                string.Join("; ",strings.Select(g => $"{g.Key}: {string.Join(" ",g.Value.Select(w => $"w{w.window}x{w.rounds}"))}")));
            EndCapture(picture);
        }

        // -check-suppress [-army China]. The standing order to keep firing at a place, given as a player gives it: pick the
        // squad, press Attack, click bare ground or a house. Then the card, the field and the map, and the squad in line.
        static IEnumerator SuppressArea()
        {
            if (Value("-with")!=null)
            {
                yield return Covering();
                yield break;
            }
            var rules=new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Enum.Parse<Faction>(Value("-army") ?? nameof(Faction.Union)));
            foreach (bool indoors in new[]{false,true})
            {
                Fresh(rules);
                yield return null;
                field.SetPhase(200);
                string name=indoors ? "SuppressHouse" : "SuppressGround";
                const float reach=42;
                var axis=rig.Right;
                var home=game.OpenField(axis,q => game.Map.ClearPlot(q+axis*reach,6) && game.Map.ClearView(q,1.4f,q+axis*reach,.4f),district:true);
                var mark=home+axis*reach;
                var team=game.StageCheck(1,Role.Line,home);
                var unit=game.Groups[team.Id];
                void Post(Vector2 spot,Vector2 toward)
                {
                    foreach (var p in team.People)
                    {
                        p.Previous=p.Position=p.Goal=spot+axis*(p.Slot%3-1)*1.6f+rig.North*(p.Slot/3)*1.6f;
                        p.ReplayFace((toward-spot).normalized);
                    }
                }
                Post(home,mark);
                if (indoors)
                {
                    // A standing house with windows, and ground this side of it where the order would be taken.
                    bool Placed()
                    {
                        foreach (var b in game.Structures.Where(b => !b.Collapsed && b.HasPort(0) && b.Service==null).OrderBy(b => (b.Center-game.Towns[2].Center).sqrMagnitude))
                        for (int i=-4;i<=4;i++)
                        {
                            var way=(Vector2)(Quaternion.Euler(0,0,i*12)*-rig.North);
                            var spot=b.Center+way*reach;
                            if (!game.Map.Size.Inside(spot,20) || !game.Map.ClearPlot(spot,4)) continue;
                            Post(spot,b.Center);
                            if (game.SuppressAreaOrder(unit,b.Center,false)!=null) continue;
                            (home,mark)=(spot,b.Center);
                            return true;
                        }
                        return false;
                    }
                    Require(Placed() ? null : name+" found no house to fire at");
                }
                field.Act(Action.Group,team.Id);
                yield return FrameFor((home+mark)*.5f,58,8);
                Vector2 Screen(Vector2 at) => lens.WorldToScreenPoint(at.World(game.Map.Elevation(at)));
                yield return Click(hud.ControlCenter(Action.ForceTarget));
                Require(field.Mode==Tool.ForceTarget ? null : name+" did not ask for a place");
                yield return PointFor(Screen(mark),frames:4);
                Save(name+"Aim",jpg:true);
                yield return Click(Screen(mark));
                Require(field.Mode==Tool.Select && team.SuppressArea is { } order && order.house!=null==indoors ?
                    null : $"{name} was refused: {field.Message}");
                int start=game.Ticks,rounds=0,near=0,seen=start;
                void Count()
                {
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick<=seen || shot.Side!=1 || shot.Shooter!=team.Id) continue;
                        ++rounds;
                        if ((shot.Impact.Ground()-mark).sqrMagnitude<12*12) ++near;
                    }
                    seen=game.Ticks;
                }
                Point(new Vector2(target.width*.5f,target.height*.86f));
                field.Act(Action.Pause);
                using var pace=new FilmPace();
                for (int i=0;i<4*30;i++) { yield return null; Count(); }
                yield return SavePosed(name,jpg:true);
                yield return ActFor(Action.Pause);
                yield return ActFor(Action.Chart,frames:12);
                Require(hud.ExpandedMap ? null : name+" map stayed closed");
                Save(name+"Map",jpg:true);
                yield return ActFor(Action.Chart,frames:6);
                field.Act(Action.Pause);
                // By now the squad has found its places in line and fires in turn.
                for (int i=0;i<8*30;i++) { yield return null; Count(); }
                foreach (var (at,span,suffix) in new[]{(team.Position,16,"Line"),(mark,24,"Mark")})
                {
                    rig.Frame(at,span);
                    for (int i=0;i<20;i++) { yield return null; Count(); }
                    yield return SavePosed(name+suffix,jpg:true);
                }
                field.Act(Action.Pause);
                Debug.Log($"VIEW {name}: {game.Company.Faction}, {rounds} rounds in {(game.Ticks-start)*Skirmish.Step:F0} s, {near} within 12 m of the mark, "+
                    $"{team.People.Count(p => p.LastSuppression>=start)} of {team.People.Length} soldiers fired, {Vector2.Distance(home,mark):F0} m away");
                Require(rounds>20 && near>rounds/2 && team.SuppressArea.HasValue ? null : name+" stopped or missed the mark");
            }
        }

        // -check-cross [-army China] [-clip]. A squad behind a wall throws its smoke and runs for the next wall under fire,
        // ordered as a player orders it: the Smoke button and a click, then Shift and a right click on the far wall.
        // A squad and a machine gun fire at them from the start. Where the guns pin them before the smoke stands, the same run
        // begins again with another luck until they go. Nobody may leave too early in any.
        static IEnumerator Crossing()
        {
            int lucks=int.Parse(Value("-lucks") ?? "6");
            bool went=false;
            for (int luck=0;luck<lucks && (!went || Flag("-odds"));luck++) yield return Crossing(luck,left => went|=left);
            FieldGame.ReplaySeed=null;
            Require(went ? null : $"Cross: nobody set off in {lucks} fights");
        }

        static IEnumerator Crossing(int luck,System.Action<bool> told)
        {
            bool shown=luck==0;
            Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Enum.Parse<Faction>(Value("-army") ?? nameof(Faction.Union))),shown ? null : luck);
            yield return null;
            field.SetPhase(200);
            const float run=54,beyond=36;
            Vector2 axis=default,home=default;
            bool Lane(Vector2 q,Vector2 way)
            {
                for (float along=-12;along<=run+beyond+6;along+=6) if (!game.Map.ClearPlot(q+way*along,6)) return false;
                return game.Map.ClearView(q,1.4f,q+way*(run+beyond),1.2f);
            }
            foreach (float turn in new[]{0f,-20f,20f,-40f,40f})
            {
                var way=(Vector2)(Quaternion.Euler(0,0,turn)*rig.Right);
                for (int z=40;z<game.Map.Size.Height-40 && axis==default;z+=4)
                for (int x=40;x<game.Map.Size.Width-40 && axis==default;x+=4)
                    if (Lane(new Vector2(x,z),way)) (home,axis)=(new Vector2(x,z),way);
            }
            Require(axis!=default ? null : "Cross found no open ground");
            var north=Vector2.Perpendicular(axis);
            var goal=home+axis*run;
            foreach (var at in new[]{home,goal}) game.Map.Fence(Works.Sandbags,at+axis*1.2f-north*6,at+axis*1.2f+north*6);
            var team=game.StageCheck(1,Role.Line,home-axis*9);
            var unit=game.Groups[team.Id];
            var men=team.People;
            game.Tick();
            Require(game.Move(unit,home) ? null : "Cross: the first wall was refused");
            for (int i=0;i<40*Production.TicksPerSecond && (i<60 || men.Any(p => p.Walking));i++) game.Tick();
            Debug.Log($"VIEW CrossWall: {men.Count(p => p.Sheltered)} of {men.Length} soldiers behind the wall, nearest neighbours "+
                string.Join(" ",men.Select(p => men.Where(q => q!=p).Min(q => Vector2.Distance(p.Position,q.Position)).ToString("F1")))+" m");
            foreach (var (role,side) in new[]{(Role.Line,1),(Role.Guard,-1)}) game.StageCheck(-1,role,goal+axis*beyond+north*(side*7));
            field.Act(Action.Group,team.Id);
            yield return Settle(home,18);
            if (shown) Save("CrossWall",jpg:true);
            yield return FrameFor(Vector2.Lerp(home,goal,.5f),50,8);
            Vector2 Screen(Vector2 at) => lens.WorldToScreenPoint(at.World(game.Map.Elevation(at)));
            bool bare=Flag("-bare");
            if (!bare)
            {
                yield return Click(hud.ControlCenter(Action.FieldPick,(int)FieldOp.Smoke));
                Require(field.Mode==Tool.FieldPoint && field.FieldChoice==FieldOp.Smoke ? null : "Cross: Smoke did not ask for a place");
                yield return Click(Screen(home+axis*18));
                Require(game.SmokeThrows.Count==1 ? null : "Cross: no smoke thrown, "+field.Message);
            }
            int before=unit.Issued;
            void Shift(params UnityEngine.InputSystem.Key[] held) => UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(held));
            Shift(UnityEngine.InputSystem.Key.LeftShift);
            yield return PointFor(Screen(goal));
            PressRight(Screen(goal));
            yield return Frames(2);
            yield return PointFor(Screen(goal));
            Shift();
            yield return PointFor(new Vector2(target.width*.5f,target.height*.9f));
            Require(unit.Issued>before ? null : "Cross: the run was refused, "+field.Message);
            if (shown) Save("CrossOrder",jpg:true);

            field.Act(Action.Pause);
            int start=game.Ticks, full=-1, off=-1, halves=0, moving=0, wide=0;
            var phases=new List<string>();
            using var pace=new FilmPace();
            const int film=22*30;
            for (int i=0;i<film && (shown || off<0 || Flag("-odds"));i++)
            {
                bool close=!Flag("-clip") && i%30>=8 && i%30<=15;
                yield return FrameFor(Vector2.Lerp(team.Position,goal,close ? 0 : .25f),close ? 20 : 46,1);
                if (full<0 && game.Map.Smoke.Count>0 && game.Map.Smoke[0].Radius(game.Ticks)>=SmokeCloud.MaxRadius) full=game.Ticks;
                if (off<0 && men.Count(p => p.Mobile && Vector2.Dot(p.Position-home,axis)>4)>1) off=game.Ticks;
                if (phases.Count==0 || !phases[^1].EndsWith(team.Screen.ToString())) phases.Add($"{(game.Ticks-start)*Skirmish.Step:F1} s {team.Screen}");
                if (team.Overwatch) ++halves;
                var up=men.Where(p => p.Mobile && p.Walking).ToArray();
                if (up.Length>2)
                {
                    ++moving;
                    if (up.Average(p => up.Where(q => q!=p).Min(q => Vector2.Distance(p.Position,q.Position)))>=2.4f) ++wide;
                }
                if (!shown) continue;
                if (Flag("-clip")) yield return SavePosed($"Cross{i:000}",jpg:true);
                else if (i%30==0 || i%30==15)
                    yield return SavePosed($"Cross{(close ? "Near" : "")}{i/30:00}",jpg:true);
            }
            field.Act(Action.Pause);
            Debug.Log($"VIEW Cross: luck {luck}, {game.Company.Faction}, smoke full after {(full-start)*Skirmish.Step:F1} s, {(off<0 ? "never set off" : $"set off after {(off-start)*Skirmish.Step:F1} s")} ({string.Join(", ",phases)}); "+
                $"spread out on {wide} of {moving} moving frames, half covered half on {halves}; {men.Count(p => Vector2.Dot(p.Position-goal,axis)>-6 && p.Mobile)} of {men.Length} reached the far wall, "+
                $"{men.Count(p => p.Health==Condition.Dead)} dead, {men.Count(p => p.Injuries>0)} hit; reply {team.Reply}, card says {unit.Activity}");
            Require(bare || off<0 || full>=0 && off>=full ? null : $"Cross: set off at {off} before the smoke was full at {full}");
            int hit=men.Count(p => p.Injuries>0);
            Require(off>=0 || hit>=2 ? null : $"Cross: never set off, {hit} hit, reply {team.Reply}");
            told(off>=0);
        }

        // -check-street [-with IFV] [-near] [-signs] [-rate 10] [-threat AntiArmor] [-seed 17]. The movement review's crossing in Foundry: its places, goals, scatter
        // and seed, so the film shows the run that was measured. From the 8th to the 30th second.
        // -threat: an enemy waits in the side street, and the picture shows what the card says once the squad has reported it.
        // -signs: as the player sees it, with the interface, everybody selected and a picture a tick, on a laptop's screen.
        // -odds: the review's ten seeds without pictures, first on foot, then beside the vehicle, up to its 55th second.
        static IEnumerator Street()
        {
            const int second=Production.TicksPerSecond, begin=8*second, end=30*second;
            bool near=Flag("-near"), signs=Flag("-signs");
            string with=Value("-with"), threat=Value("-threat"), tag="Street"+(with ?? "Foot")+(near ? "Near" : signs ? "Signs" : "Play");
            Vector2 start=new(598,512), goal=new(679,512), corner=new(640,512), axis=Vector2.right;
            Skirmish game=null;
            Section squad=null,hull=null;
            Group men=null,armour=null;
            int looked=-1,crossed=-1,most=0,held=0,last=0;
            yield return Deploy(District.Foundry);
            void Set(int seed)
            {
                game=Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.Union,thornFaction:Faction.Frontier,aiMask:0),seed);
                game.ReplayOpening();
                squad=game.ReplayTeam(1,Role.Line,start,axis,seed);
                hull=with==null ? null : game.ReplayTeam(1,Enum.Parse<Role>(with),start+axis*8,axis,seed);
                game.ReplayTeam(-1,Role.Line,new Vector2(697,512),-axis,seed);
                if (threat!=null)
                {
                    var map=game.Map;
                    var spot=(from i in Enumerable.Range(14,40)
                        from way in new[]{Vector2.up,Vector2.down}
                        let q=corner+way*i
                        where map.OnRoad(q) && map.ClearPlot(q,2) && map.ClearView(q,1.4f,corner+way*5-axis*4,1.4f)
                        select q).First();
                    game.ReplayTeam(-1,Enum.Parse<Role>(threat),spot,(corner-spot).normalized,seed);
                }
                men=game.Groups[squad.Id];
                armour=hull==null ? null : game.Groups[hull.Id];
                int escort=hull==null ? 0 : hull.Id+1;
                Require(armour==null || game.DirectedMove(armour,goal,escort:escort)==null ? null : tag+": the vehicle refused");
                Require(game.DirectedMove(men,armour==null ? goal : goal-axis*6.5f,escort:escort)==null ? null : tag+": the squad refused");
                (looked,crossed,most,held,last)=(-1,-1,0,0,0);
            }
            void Watch()
            {
                if (game.Ticks==last) return;
                last=game.Ticks;
                if (looked<0 && squad.Street.Looked!=0) looked=last;
                int now=squad.People.Count(p => p.Mobile && p.Walking && Mathf.Abs(p.Position.x-corner.x)<3);
                most=Mathf.Max(most,now);
                if (crossed<0 && now>0) crossed=last;
                if (hull!=null && last>second && !hull.Leader.Walking && hull.Leader.Position.x<goal.x-6) ++held;
            }
            string When(int tick) => tick<0 ? "never" : $"at {tick*Skirmish.Step:F2} s";
            string Told(int seed) => $"VIEW {tag} seed {seed} after {game.Ticks/second} s: first look round the corner {When(looked)}, first man on the crossing {When(crossed)}, at most {most} on it together, "+
                $"{squad.People.Count(p => p.Mobile && p.Position.x>corner.x+5)} of {squad.People.Length} across, {squad.People.Count(p => p.Mobile)} still able to move"+
                (hull==null ? "" : $", the vehicle stood for {held*Skirmish.Step:F1} s and is {hull.Position.x-corner.x:F0} m past the junction")+$"; reports \"{squad.Response}\", card says {men.Activity}";
            if (Flag("-odds"))
            {
                foreach (string escort in new[]{null,nameof(Role.IFV)})
                foreach (int seed in new[]{17,1273,20967,47093,3109,8849,13007,18313,29009,50411})
                {
                    (with,tag)=(escort,"Street"+(escort ?? "Foot"));
                    Set(seed);
                    while (game.Ticks<55*second) { game.Tick(); Watch(); }
                    Debug.Log(Told(seed));
                    yield return null;
                }
                yield break;
            }
            int chosen=int.Parse(Value("-seed") ?? "17");
            Set(chosen);
            field.SetPhase(200);
            if (threat!=null)
            {
                field.Act(Action.Group,(armour ?? men).Id);
                yield return Settle(corner-axis*6,42);
                game.AdvanceUntil(45*second,()=>hull?.SideThreat!=null);
                Require(hull?.SideThreat!=null ? null : tag+": no warning reached the vehicle");
                Debug.Log($"VIEW {tag}: {hull.SideThreat} in the side street after {game.Ticks*Skirmish.Step:F1} s, reports \"{hull.Response}\", card says {armour.Activity}");
                yield return ActFor(Action.Pause,frames:2*second);
                yield return ActFor(Action.Pause,frames:12);
                Save("StreetWarning",jpg:true);
                yield break;
            }
            var picture=signs ? BeginCapture(1512,982) : BeginCapture(1280,720);
            yield return signs ? Choose(men,armour) : CleanView();
            yield return Settle(near ? corner-axis*4 : corner+axis*5,near ? 18 : 42);
            int pictures=0;
            while (game.Ticks<begin) { game.Tick(); Watch(); }
            field.Act(Action.Pause);
            int frames=signs ? second : 30, every=frames/int.Parse(Value("-rate") ?? (signs ? $"{second}" : "10"));
            using var pace=new FilmPace(frames);
            for (int i=0;game.Ticks<end;i++)
            {
                yield return null;
                Watch();
                if (i%every!=0) continue;
                yield return SavePosed($"{tag}{pictures:0000}",picture,true);
                ++pictures;
            }
            field.Act(Action.Pause);
            Debug.Log(Told(chosen)+$"; {pictures} pictures from second {begin/second} on");
            EndCapture(picture);
        }

        // -check-quarter -from "Civic row" -to "North arcade" [-rate 2]. Foundry with the interface: a selected rifle squad stands in one street of a
        // town and is sent to another by a click on the ground there. Two pictures a second until twelve seconds after the new street counts for it.
        // The log tells at every change where its men are, whom the rules credit with which street and what the player's own map says.
        static IEnumerator Quarter()
        {
            const int second=Production.TicksPerSecond;
            yield return Deploy(District.Foundry);
            var game=Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.Union,aiMask:0));
            (Town town,int block) Find(string name) => (from t in game.Towns from i in Enumerable.Range(0,Town.BlockCount) where t.BlockName(i)==name select (t,i)).First();
            var (town,from)=Find(Value("-from"));
            var (other,to)=Find(Value("-to"));
            Require(town==other ? null : "The two streets are not in one town");
            var team=game.StageCheck(1,Role.Line,town.BlockCenter(from));
            game.AdvanceSeconds(30);
            field.SetPhase(200);
            var picture=BeginCapture(1512,982);
            yield return Choose(game.Groups[team.Id]);
            yield return FrameAfterSurvey((town.BlockCenter(from)+town.BlockCenter(to))*.5f,
                Mathf.Max(90,Vector2.Distance(town.BlockCenter(from),town.BlockCenter(to))*1.7f));
            string tag="Quarter"+string.Concat((Value("-from")+Value("-to")).Where(char.IsLetter)),was="";
            string Told()
            {
                static string State(Town.BlockState b) => b==null ? "unseen" : b.Contested ? "fought over" : b.Claimant!=0 ? $"{b.Claimant} takes it" : b.Owner!=0 ? $"held by {b.Owner}" : "free";
                return string.Join("; ",Enumerable.Range(0,Town.BlockCount).Select(i => $"{town.BlockName(i)}: {team.People.Count(p => p.Mobile && town.BlockAt(p.Position)==i)} men, "+
                    $"rules {State(town.Block(i))}, map {State(field.View.Observe(town).Block(i))}"));
            }
            field.Issue(town.BlockCenter(to));
            field.Act(Action.Pause);
            int start=game.Ticks,until=int.MaxValue,every=second/int.Parse(Value("-rate") ?? "2"),pictures=0;
            float away=0;
            using var pace=new FilmPace(second);
            for (int i=0;game.Ticks<Mathf.Min(until,start+150*second);i++)
            {
                yield return null;
                string now=Told();
                if (now!=was) Debug.Log($"VIEW {tag}: {(game.Ticks-start)*Skirmish.Step:F0} s, picture {pictures}: {was=now}");
                if (until==int.MaxValue && (town.Block(to).Claimant==1 || town.Block(to).Owner==1)) until=game.Ticks+12*second;
                Require(hud.CounterShown(team.Id) ? null : tag+": the squad lost its sign");
                away=Mathf.Max(away,Vector2.Distance(hud.CounterCentre(team.Id),hud.UnitCentre(team.Id)));
                if (i%every!=0) continue;
                yield return SavePosed($"{tag}{pictures:0000}",picture,true);
                ++pictures;
            }
            field.Act(Action.Pause);
            Debug.Log($"VIEW {tag}: {pictures} pictures, the sign was never more than {away:F0} pixels from the squad");
            Require(until<int.MaxValue ? null : tag+": the new street never counted for the squad");
            EndCapture(picture);
        }

        // Aim in from the street so the wall behind the door and the next building don't hide the threshold.
        static IEnumerator FaceEntrance(Structure house,Vector2 focus,float span)
        {
            yield return Settle(focus,span);
            var rotation=Quaternion.Euler(60,house.Yaw,0);
            var eye=focus.World(house.Foundation+1.4f)-rotation*Vector3.forward*(53+span*.62f);
            lens.transform.SetPositionAndRotation(eye,rotation);
        }

        // -check-entry [-house Tenement] [-entry Near|Door]. The movement review's two exits: a squad enters a house, climbs to the terrace, meets an
        // attack and falls back. House, street, seed and the tick of every order are the review's, so cuts from two builds lie side by side.
        // -entry Trail draws nothing and only logs where everyone walked. -part 3/8 draws the third of eight parts, -rate 15 every other frame.
        static IEnumerator Entry()
        {
            bool tenement=Value("-house")=="Tenement", near=Value("-entry")=="Near", draw=Value("-entry")!="Trail";
            bool door=Value("-entry")=="Door";
            string tag="Entry"+(tenement ? "Tenement" : "Mill")+(door ? "Door" : near ? "Near" : "Play");
            var (district,seed,spot,road,step,wing)=tenement
                ? (District.Foundry,1273,new Vector2(813,362),new Vector2(785.1087f,373.8391f),new Vector2(771.002f,276.62286f),new Vector2(778.4259f,294.11246f))
                : (District.RedSalt,17,new Vector2(462,386),new Vector2(459.36786f,416.08508f),new Vector2(453.26685f,485.8187f),new Vector2(417.9549f,453.4357f));
            yield return Deploy(district);
            var game=Fresh(new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Faction.Union,thornFaction:Faction.Frontier,aiMask:0),seed);
            Section Place(int side,Vector2 at)
            {
                var team=game.StageCheck(side,Role.Line,at);
                team.NextReport=1;
                game.Desk(side).Units[team.Id].Busy=false;
                return team;
            }
            var house=game.Structures.OrderBy(b => (b.Center-spot).sqrMagnitude).First();
            var squad=Place(1,road);
            var group=game.Groups[squad.Id];
            Require(game.Garrison(group,house) ? null : house.Name+" was refused");
            // As for a player, the selected squad's order keeps its house open. Once they are told to leave, the pointer on it does.
            field.Act(Action.Group,squad.Id);
            mouse.MakeCurrent();
            field.SetPhase(200);
            yield return CleanView();
            var picture=BeginCapture(1280,720);
            if (door) yield return FaceEntrance(house,Vector2.Lerp(house.Center,house.Door,.35f),18);
            else
            {
                yield return Settle(near ? house.Center : Vector2.Lerp(house.Center,road,.35f),near ? 15 : 42);
            }
            const int start=160, attack=700, leave=800, end=61*Production.TicksPerSecond;
            while (game.Ticks<start) game.Tick();
            // The floor most of the men are on in the review's own run, the same in every build.
            var floors=new[]{(0,0),(460,1),(566,2),(886,1),(tenement ? 1020 : 920,0)};
            int locked=-1;
            field.Act(Action.Pause);
            int close=0,pictures=0,last=0,shut=0;
            float least=float.MaxValue,when=0;
            bool sent=false;
            var trail=new System.Text.StringBuilder();
            using var pace=new FilmPace();
            var (from,until)=Part((end-start)*30/Production.TicksPerSecond+1);
            int every=30/int.Parse(Value("-rate") ?? "30");
            for (int i=0;game.Ticks<end && i<until;i++)
            {
                int now=game.Ticks;
                if (now>=attack && game.Teams(-1).Count==0)
                {
                    var party=Place(-1,step);
                    var support=Place(-1,wing);
                    Require(game.Garrison(game.Desk(-1).Units[party.Id],house) ? null : "The attack was refused");
                    Require(game.SuppressAreaOrder(game.Desk(-1).Units[support.Id],house.Center,true));
                }
                if (now>=leave && !sent)
                {
                    sent=true;
                    Require(game.Move(group,road,true) ? null : "The way out was refused");
                    Point(lens.WorldToScreenPoint(house.Center.World(house.Foundation+house.Height*.5f)));
                }
                // Use the floor button directly. Cycling back from upstairs flashes the roof over the ground floor.
                int level=floors.Last(f => now>=f.Item1).Item2;
                if (house.Inside>0 && level!=locked)
                {
                    field.View.InspectLevel(house,level);
                    locked=level;
                }
                yield return null;
                Require(locked<0 || house.Inside==0 || field.View.InspectedLevel(house)==locked
                    ? null : $"{tag}: wrong floor at tick {game.Ticks}, expected {locked}");
                if (house.Inside>0 && !field.OpenRoofs.Contains(house.Id) && ++shut==1) Debug.Log($"VIEW {tag}: the roof is shut over {house.Inside} men at tick {game.Ticks}");
                if (draw && i>=from && i%every==0)
                {
                    yield return SavePosed($"{tag}{i:0000}",picture,true);
                    ++pictures;
                }
                if (game.Ticks==last) continue;
                last=game.Ticks;
                var inside=squad.People.Where(p => p.Inside && p.Mobile).ToArray();
                foreach (var a in inside)
                foreach (var b in inside)
                {
                    if (a.Slot>=b.Slot) continue;
                    float gap=Vector3.Distance(a.Position.World(a.Lift),b.Position.World(b.Lift));
                    if (gap<.5f) ++close;
                    if (gap<least) (least,when)=(gap,last*Skirmish.Step);
                }
                if (last%40==0) trail.Append($" {last}: ").Append(string.Join(" ",squad.People.Select(p => $"{p.Position.x:F2},{p.Position.y:F2},{p.Lift:F2}"))).Append(';');
            }
            field.Act(Action.Pause);
            Debug.Log($"VIEW {tag}: {pictures} pictures of {house.Name}, two men closer than half a metre on {close} ticks, closest {least:F2} m at {when:F1} s; "+
                $"{squad.People.Count(p => p.Inside)} still inside, {squad.People.Count(p => p.Health==Condition.Dead)} dead, reply {squad.Reply}");
            Debug.Log("VIEW "+tag+" trail:"+trail);
            Require(!draw || shut<4 ? null : $"{tag}: the roof was shut over the men in {shut} pictures");
            EndCapture(picture);
        }

        // The first with a click on its card, the others with Shift held. The pointer rests where nothing answers to it.
        static IEnumerator Choose(params Group[] units)
        {
            mouse.MakeCurrent();
            Point(new Vector2(lens.pixelWidth*.62f,lens.pixelHeight*.9f));
            void Hold(params UnityEngine.InputSystem.Key[] held) =>
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(held));
            units=units.Where(u => u!=null).ToArray();
            field.Act(Action.Back);
            field.Act(Action.Group,units[0].Id);
            Hold(UnityEngine.InputSystem.Key.LeftShift);
            yield return null;
            foreach (var unit in units.Skip(1)) field.Act(Action.Group,unit.Id);
            Hold();
            yield return null;
            Require(field.Selection.Count==units.Length ? null : $"{field.Selection.Count} of {units.Length} units selected");
        }

        // -part 3/8. A long film comes in parts, so nobody else waits an hour for the box: the same run each time, drawn only here.
        static (int from,int until) Part(int pictures)
        {
            if (Value("-part")?.Split('/') is not { Length:2 } part) return (0,pictures);
            int number=int.Parse(part[0]), of=int.Parse(part[1]);
            return (pictures*(number-1)/of,pictures*number/of);
        }

        // The house nearest to the middle town that fits: its door towards the camera, or the picture shows its back, open ground before it,
        // and as many places 44 m away that see the door as units are to cover the attack.
        static (Structure house,Vector2 street,Vector2[] views) Approach(Func<Structure,bool> fits,int need=1)
        {
            var map=game.Map;
            var town=game.Towns[2].Center;
            foreach (var b in game.Structures.Where(b => !b.Collapsed && b.Service==null && b.Capacity>=6 && fits(b)).OrderBy(b => (b.Center-town).sqrMagnitude))
            {
                bool Reached(Vector2 q) => map.ClearPlot(q,3) && map.Routes.NearestReachable(b.Door,q,Travel.Foot,out var step,4) && (step-q).sqrMagnitude<9;
                var front=(b.Door-b.Center).normalized;
                var flank=Vector2.Perpendicular(front);
                var street=b.Door+front*24;
                if (Vector2.Dot(front,rig.North)>.2f || !Reached(street)) continue;
                var views=new[]{.9f,-.9f,.5f,-.5f,1.4f,-1.4f}.Select(k => b.Door+(front+flank*k).normalized*44)
                    .Where(q => Reached(q) && map.ClearView(q,1.4f,b.Door+front*1.5f,1.4f)).ToArray();
                if (views.Length>=need) return (b,street,views);
            }
            throw new Exception("No house has open ground before its door");
        }

        // -check-storm -house C5. Same six against four in both players, including 1.4.0.
        // Keep the first twenty seconds even if nobody gets in. No search for a winning attempt.
        static IEnumerator FarmEntry()
        {
            int seed=int.Parse(Value("-seed") ?? "0"), order=int.Parse(Value("-orderTick") ?? "1200");
            yield return Deploy(District.RedSalt);
            var game=Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.Union,thornFaction:Faction.Frontier,aiMask:0),seed);
            var house=game.Structures.Single(b => b.Center==new Vector2(372,330));
            Require(house.Model=="Farm" && house.Yaw==147 && (house.Door-new Vector2(369.33f,334.11f)).magnitude<.01f
                ? null : "Farmhouse C5 or its doorstep has moved");
            var street=(house.Door-house.Center).normalized;
            Section Place(int side,float metres)
            {
                var team=game.StageCheck(side,Role.Line,house.Door+street*metres);
                foreach (var p in team.People) p.Facing=-street;
                team.NextReport=game.Ticks+1;
                game.Desk(side).Units[team.Id].Busy=false;
                return team;
            }
            var hosts=Place(-1,1.8f);
            foreach (var p in hosts.People.Skip(4)) p.ReplayAbsent();
            Require(game.Garrison(game.Desk(-1).Units[hosts.Id],house) ? null : "C5 defence refused");
            while (game.Ticks<order) game.Tick();
            Require(hosts.People.Count(p => p.Mobile && p.Inside && p.AtPost)==4 ? null : "C5 needs four defenders at their posts");
            var squad=Place(1,9);
            Require(squad.People.Length==6 && squad.People.All(p => p.Mobile && game.Map.Routes.Reachable(p.Position,house.Door,Travel.Foot))
                ? null : "C5 needs six clear starts");
            Debug.Log($"VIEW C5 seed {seed}, step {house.Door}, starts "+string.Join(" ",squad.People.Select(p => p.Position)));

            field.SetPhase(200);
            field.Act(Action.Group,squad.Id);
            yield return CleanView();
            var picture=BeginCapture(1280,720);
            // Aim up the street, with both the starting file and parapet in the centre half of the image.
            yield return FaceEntrance(house,house.Center+street*5.4f,25);
            Require(game.Ticks==order && game.Garrison(game.Groups[squad.Id],house) ? null : "C5 order missed its tick");
            const int fps=30;
            var (from,until)=Part(20*fps);
            int first=-1;
            using var pace=new FilmPace(fps);
            field.Act(Action.Pause);
            for (int i=0;i<until;i++)
            {
                yield return null;
                if (first<0 && squad.People.Any(p => p.Inside)) first=game.Ticks-order;
                if (i<from) continue;
                Require(game.Viewer==1 && !field.View.RevealEnemies ? null : "C5 lost the attacker's view");
                Require(Math.Abs((game.Ticks-order)*fps-(i+1)*Production.TicksPerSecond)<=fps ? null : "C5 film clock drifted");
                yield return SavePosed($"FarmC5{i:0000}",picture,true);
            }
            field.Act(Action.Pause);
            Debug.Log($"VIEW FarmC5 frames {from} to {until-1}, first entry at +{first} ticks (-1 if none), {house.Side} holds");
            EndCapture(picture);
        }

        // -check-storm -storm Rooms [-way Door,Rope] [-spans 22,42] [-seed 1] [-seeds 12]
        // Two enemies hold a house with a flat roof, nobody on it. One squad takes it by the door, then one by rope from a helicopter.
        // Every seed is fought without pictures until one attack succeeds, and all of them are logged. That one is filmed from start to
        // end at every width, a picture a tick, with the attackers selected and the floors left to the game.
        static IEnumerator RoomFight()
        {
            const int second=Production.TicksPerSecond;
            yield return Deploy(District.RedSalt);
            var (house,street,_)=Approach(b => b.CanAdapt && b.RoofAccess && !b.Tower,0);
            int site=house.Id, start=0, taken=-1;
            Skirmish game=null;
            Section hosts=null, squad=null, carrier=null;
            bool sent=false;
            bool Wait(Func<bool> done,int seconds)
            {
                game.AdvanceUntil(seconds*second,done);
                return done();
            }
            void Set(int seed,bool rope)
            {
                game=Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.Union,thornFaction:Faction.Frontier,aiMask:0),seed);
                house=game.Structures[site];
                (carrier,sent,taken)=(null,false,-1);
                hosts=game.StageCheck(-1,Role.Line,Vector2.Lerp(house.Door,street,.2f),game.ReplayCall(-1,Role.Line));
                game.ReplayHold(hosts,house);
                Require(Wait(() => hosts.People.All(p => p.AtPost),60) ? null : "The defenders did not get into "+house.Name);
                // No crew lowers a rope among guards on the roof, so those who are left stand below it.
                foreach (var p in hosts.People.OrderBy(p => p.OnDeck).ThenBy(p => p.Slot).Skip(2))
                {
                    p.Eject(game.Map,game.Ticks);
                    p.ReplayAbsent();
                }
                house.Census();
                if (rope)
                {
                    var pad=game.FindSite(game.Company,Works.Helipad,game.Company.Yard,0) ?? throw new Exception("No room for the helicopter");
                    carrier=game.StageCheck(1,Role.BlackHawk,pad);
                    squad=game.StageCheck(1,Role.Line,pad+Vector2.Perpendicular((house.Center-pad).normalized)*14);
                    game.Tick();
                    var unit=game.Groups[carrier.Id];
                    Require(game.Board(game.Groups[squad.Id],unit) ?? (Wait(() => squad.Riding==carrier && game.SeatsUsed(unit)==squad.People.Length,90) ? null : "Nobody boarded"));
                    Require(game.Move(unit,house.Center) && Wait(() => (carrier.Position-house.Center).magnitude<40,90) ? null : "The helicopter did not come");
                }
                else
                {
                    // This film is about the door and the rooms. -check-storm -house Flat has the way across the street.
                    squad=game.StageCheck(1,Role.Line,Vector2.Lerp(house.Door,street,.35f),game.ReplayCall(1,Role.Line));
                    squad.ReplayFace((house.Center-street).normalized);
                    game.Tick();
                }
                start=game.Ticks;
            }
            void Order()
            {
                if (sent) return;
                if (carrier==null) sent=game.Ticks>=start+second && game.Garrison(game.Groups[squad.Id],house);
                else sent=(carrier.Position-house.Center).sqrMagnitude<1 && carrier.Leader.Velocity==default && game.Unload(game.Groups[carrier.Id])==null;
            }
            // On the bench nobody counts as mobile either.
            static bool Down(Person p) => !p.Mobile && !p.Aboard;
            // Six seconds more once it is decided.
            int decided=-1;
            bool Over()
            {
                if (taken<0 && house.Side==1 && !house.Contested) taken=game.Ticks;
                bool refused=sent && carrier is { Reply: OrderReply.Unreachable };
                if (decided<0 && (taken>=0 || refused || squad.People.All(Down))) decided=game.Ticks;
                return game.Ticks>=start+75*second || decided>=0 && game.Ticks>=decided+6*second;
            }
            var picture=CaptureBuffer(1280,720);
            foreach (var way in (Value("-way") ?? "Door,Rope").Split(','))
            {
                bool rope=way=="Rope";
                int first=int.Parse(Value("-seed") ?? "1"), chosen=-1, length=0;
                for (int seed=first;seed<first+int.Parse(Value("-seeds") ?? "12") && chosen<0;seed++)
                {
                    decided=-1;
                    Set(seed,rope);
                    while (!Over()) { Order(); game.Tick(); }
                    if (taken>=0) (chosen,length)=(seed,game.Ticks-start);
                    Debug.Log($"VIEW Rooms{way} seed {seed}: "+(taken>=0 ? $"taken after {(taken-start)*Skirmish.Step:F1} s" : "not taken")+
                        $", {squad.People.Count(Down)} of {squad.People.Length} attackers and {hosts.People.Count(p => !p.Mobile && !p.Recovered)} of 2 defenders down"+
                        (carrier==null ? "" : $", crew: {carrier.Response}"));
                    yield return null;
                }
                Require(chosen>0 ? null : $"Rooms{way}: no attack took {house.Name}");
                foreach (var span in (Value("-spans") ?? "22,42").Split(',').Select(float.Parse))
                {
                    decided=-1;
                    Set(chosen,rope);
                    field.SetPhase(200);
                    CaptureTarget(picture);
                    yield return CleanView();
                    field.Act(Action.Group,(carrier ?? squad).Id);
                    yield return FrameAfterSurvey(rope ? house.Center : Vector2.Lerp(house.Center,street,.2f),span);
                    int last=game.Ticks, pictures=0;
                    bool aboard=rope;
                    // Two frames to a tick, so no tick is missed.
                    using var pace=new FilmPace(2*second);
                    field.Act(Action.Pause);
                    while (last<start+length)
                    {
                        Order();
                        yield return null;
                        if (game.Ticks==last) continue;
                        Require(game.Ticks==last+1 ? null : $"Rooms{way} skipped a tick");
                        last=game.Ticks;
                        Over();
                        // Once the last man is down the ropes, the player goes with the squad.
                        if (aboard && squad.Riding==null)
                        {
                            aboard=false;
                            field.Act(Action.Group,squad.Id);
                        }
                        yield return SavePosed($"Rooms{way}{span:0}_{last-start-1:0000}",picture,true);
                        ++pictures;
                    }
                    field.Act(Action.Pause);
                    Debug.Log($"VIEW Rooms{way}{span:0}: {pictures} pictures of {house.Name} ({house.Model}) at {house.Center}, taken after {(taken-start)*Skirmish.Step:F1} s");
                    Require(taken>=0 ? null : $"Rooms{way}: the filmed fight went differently");
                }
            }
            EndCapture(picture);
        }

        // -check-storm [-house Flat] [-storm Near] [-reach] [-cover Line,Tank] [-lane] [-signs [-rate 10]] [-seeds 16] [-seed 3] [-part 2/4]. An enemy squad
        // holds a house. One squad goes for its door behind smoke, two others or the units named keep its windows under fire. Every seed is fought once without pictures. The attack that gets furthest is then fought again and
        // filmed, a picture a tick, and one in four while the rooms are cleared. A farm in Foundry, or a house with a terrace in Red Salt.
        // -storm Odds only counts, -seed films that one.
        // -reach: the occupants hold their fire until four men stand beside the door, so the fight for the door itself can be seen.
        // -lane: the covering units are told where the squad starts.
        // -assault: the player only orders the attack, with everybody selected, as soon as somebody has seen who is in the house.
        // -signs: the whole attack as the player sees it, with the interface, everybody selected and a picture a tick, on a laptop's screen.
        // -moment 252 [-sizes 1366x768,1920x1080]: only that picture of it, once at every size, and once more (Jump) after the camera has
        // jumped to the units that are selected.
        static IEnumerator Storm()
        {
            if (Value("-house")=="C5")
            {
                yield return FarmEntry();
                yield break;
            }
            if (Value("-storm")=="Rooms")
            {
                yield return RoomFight();
                yield break;
            }
            bool flat=Value("-house")=="Flat", near=Value("-storm")=="Near", reach=Flag("-reach"), assault=Flag("-assault"), signs=Flag("-signs");
            var support=(Value("-cover") ?? "Line,Line").Split(',').Select(Enum.Parse<Role>).ToArray();
            string tag="Storm"+(assault ? "Order" : "")+(reach ? "Door" : "")+(flat ? "Flat" : "Farm")+(near ? "Near" : signs ? "Signs" : "Play");
            const int second=Production.TicksPerSecond, screen=5*second;
            int limit=(assault ? 200 : 110)*second, every=signs ? second/int.Parse(Value("-rate") ?? $"{second}") : 1;
            yield return Deploy(flat ? District.RedSalt : District.Foundry);
            var (house,street,views)=Approach(b => flat ? b.CanAdapt && b.RoofAccess && !b.Tower : b.Model=="Farm",support.Length);
            int site=house.Id;
            Skirmish game=null;
            Section hosts=null,squad=null;
            Section[] cover=null;
            AssaultPlan plan=null;
            var steps=new List<string>();
            int start=0,ran,contested,forced,taken,thrown,dropped,outside,inline,embedded,pinned,watched;
            // Where and when each attacker fell.
            var falls=new Dictionary<Person,(float away,float at)>();
            Section Place(int side,Vector2 at,Role role=Role.Line)
            {
                var team=game.StageCheck(side,role,at,game.ReplayCall(side,role));
                team.ReplayFace((house.Center-at).normalized);
                team.NextReport=1;
                game.Desk(side).Units[team.Id].Busy=false;
                return team;
            }
            void Set(int seed)
            {
                game=Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.Union,thornFaction:Faction.Frontier,aiMask:0),seed);
                house=game.Structures[site];
                hosts=Place(-1,Vector2.Lerp(house.Door,street,.2f));
                game.ReplayHold(hosts,house);
                game.AdvanceUntil(60*second,()=>hosts.People.All(p => p.AtPost));
                if (reach) hosts.DirectFire(game.Ticks,hold:true);
                squad=Place(1,street);
                cover=support.Zip(views,(role,q) => Place(1,q,role)).ToArray();
                Require(cover.Length==support.Length ? null : tag+": no room for all who cover the attack");
                game.Tick();
                if (!assault)
                {
                    foreach (var team in cover) Require(game.SuppressAreaOrder(game.Groups[team.Id],house.Center,true,Flag("-lane") ? street : null));
                    Require(game.SmokeOrder(game.Groups[squad.Id],Vector2.Lerp(house.Door,street,.45f),true));
                }
                plan=null;
                steps.Clear();
                ran=-1;
                start=game.Ticks;
                (contested,forced,taken,thrown,dropped,outside,inline,embedded,pinned,watched)=(-1,-1,-1,0,0,0,0,0,0,0);
                falls.Clear();
            }
            // True once the attack is ordered.
            bool Send()
            {
                if (!assault)
                {
                    if (game.Ticks<start+screen) return false;
                    Require(game.Garrison(game.Groups[squad.Id],house) ? null : "The attack was refused");
                    return true;
                }
                var all=cover.Prepend(squad).Select(t => game.Groups[t.Id]).ToList();
                if (game.AssaultOrder(all,house)!=null) return false;
                plan=all.Select(g => g.Assault).First(a => a!=null);
                squad=game.Teams(1)[plan.Runners.Id];
                return true;
            }
            // Nothing more can come of it: the plan was given up before anybody ran.
            bool Over() => plan!=null && plan.Step<AssaultStep.Running && plan.Runners.Assault!=plan;
            Section[] Attackers() => cover.Append(squad).Concat(game.Teams(1).Where(t => plan!=null && plan.Takes(game.Groups[t.Id]))).Distinct().ToArray();
            // What one tick of the fight showed.
            void Judge()
            {
                if (reach && hosts.HoldFire && squad.People.Count(p => p.Mobile && house.BesideDoor(p.Position))>=4) hosts.DirectFire(game.Ticks);
                if (plan!=null && (steps.Count==0 || !steps[^1].EndsWith(plan.Step.ToString()))) steps.Add($"{(game.Ticks-start)*Skirmish.Step:F0} s {plan.Step}");
                if (ran<0 && plan is { Step: AssaultStep.Running }) ran=game.Ticks;
                foreach (var p in squad.People) if (!p.Mobile && !falls.ContainsKey(p)) falls[p]=((p.Position-house.Door).magnitude,(game.Ticks-start)*Skirmish.Step);
                foreach (var p in hosts.People)
                    if (p.Mobile && p.AtPost && house.Faces(p.Post,street,true)) { ++watched; if (p.Pinned || p.Ducked) ++pinned; }
                if (contested<0 && house.Contested) contested=game.Ticks;
                if (forced<0 && !house.DoorRemains) forced=game.Ticks;
                if (taken<0 && house.Side==1) taken=game.Ticks;
                foreach (var round in game.AllGrenades)
                {
                    if (round.Tick!=game.Ticks) continue;
                    if (round.Side<0) ++dropped;
                    else
                    {
                        ++thrown;
                        if (!house.Contains(round.Landing.Ground())) ++outside;
                    }
                }
                foreach (var p in squad.People)
                {
                    if (!p.Mobile || p.Inside) continue;
                    if (p.Building==house && house.DoorRemains && !p.Walking && p.WaitingAtDoor(game.Map) && house.InLine(p.Position)) ++inline;
                    if (house.Contains(p.Position)) ++embedded;
                }
            }
            string Told(int seed) => $"VIEW {tag} seed {seed}: at the door after {(contested<0 ? -1 : (contested-start)*Skirmish.Step):F1} s, open after {(forced<0 ? -1 : (forced-start)*Skirmish.Step):F1} s, "+
                $"taken after {(taken<0 ? -1 : (taken-start)*Skirmish.Step):F1} s, {thrown} grenades in ({outside} beside the house), {dropped} from the house, "+
                $"{squad.People.Count(p => !p.Mobile)} of {squad.People.Length} attackers and {hosts.People.Count(p => !p.Mobile)} of {hosts.People.Length} occupants down, "+
                $"{inline} times a man waited in front of the shut door, {embedded} times one stood in a wall, "+
                $"heads down at the windows above the run {(watched==0 ? 0 : 100*pinned/watched)}% of the time; attackers fell {string.Join(", ",falls.Values.OrderBy(f => f.at).Select(f => $"{f.away:F0} m from the door at {f.at:F0} s"))}"+
                (assault ? $"; {Attackers().Sum(t => t.People.Count(p => !p.Mobile))} of {Attackers().Sum(t => t.People.Length)} down in all units, {string.Join(", ",steps)}"+
                    (Over() ? $", given up: {game.Desk(1).Log.FirstOrDefault(l => l.Text.Contains("Attack called off")).Text}" : plan==null ? ", never ordered: nobody saw who was in the house" : "") : "");
            int chosen=-1,from=0,until=0,rooms=0,end=0,best=0,first=int.Parse(Value("-seed") ?? "1");
            for (int seed=first;seed<=(Value("-seed")!=null ? first : int.Parse(Value("-seeds") ?? "16"));seed++)
            {
                Set(seed);
                bool ordered=false;
                for (int i=0;i<limit && taken<0 && !Over() && squad.People.Any(p => p.Mobile);i++)
                {
                    ordered=ordered || Send();
                    game.Tick();
                    Judge();
                }
                Debug.Log(Told(seed));
                int far=taken>=0 ? 1000 : forced>=0 ? 100+thrown : contested>=0 ? 50 : 0;
                if (far>best)
                {
                    (best,chosen,from,end)=(far,seed,Mathf.Min(contested-4*second,ran<0 ? int.MaxValue : ran),taken>=0 ? taken : game.Ticks);
                    (rooms,until)=((forced>=0 ? forced : end)+14*second,end+5*second);
                    if (signs) (from,rooms)=(start,until);
                }
                yield return null;
            }
            if (Value("-storm")=="Odds") yield break;
            Require(chosen>0 ? null : tag+": no attack reached the door of "+house.Name);
            var part=Part(until-from);
            Set(chosen);
            field.SetPhase(200);
            var picture=signs ? BeginCapture(1512,982) : BeginCapture(1280,720);
            rig.Frame(near ? house.Door : Vector2.Lerp(house.Center,street,.3f),near ? 14 : 42);
            if (signs) yield return Choose(cover.Prepend(squad).Select(t => game.Groups[t.Id]).ToArray());
            else
            {
                yield return CleanView();
                field.Act(Action.Group,squad.Id);
            }
            yield return SettleSurvey();
            rig.Frame(near ? house.Door : Vector2.Lerp(house.Center,street,.3f),near ? 14 : 42);
            field.Act(Action.Pause);
            int pace=Time.captureFramerate,pictures=0,last=game.Ticks,moment=int.Parse(Value("-moment") ?? "-1");
            bool sent=false;
            // Two frames to a tick, so no tick is missed.
            Time.captureFramerate=signs ? second : 2*second;
            while (game.Ticks<from+part.until)
            {
                // The parts before this one are lived through and not drawn.
                lens.enabled=game.Ticks>=from+Mathf.Max(part.from,moment)-second;
                sent=sent || Send();
                // The house stands open for whoever has the squad selected. The fight for the door is on the ground.
                if (house.Contested && !field.View.LookingDownstairs(house) && field.OpenRoofs.Contains(site)) field.View.SwitchFloor(house);
                yield return null;
                if (game.Ticks==last) continue;
                Require(signs || game.Ticks==last+1 ? null : tag+" skipped a tick");
                last=game.Ticks;
                Judge();
                if (last-from-1==moment)
                {
                    field.Act(Action.Pause);
                    foreach (var size in (Value("-sizes") ?? "1366x768,1512x982,1920x1080").Split(','))
                    {
                        var side=size.Split('x');
                        var still=BeginCapture(int.Parse(side[0]),int.Parse(side[1]));
                        yield return Frames(15);
                        // Two frames of a six-hundredth of a second, so no pause notice covers the picture.
                        Time.captureFramerate=600;
                        yield return ActFor(Action.Pause);
                        yield return SavePosed($"{tag}{moment:0000}_{side[0]}",still,true,quality:97);
                        field.Act(Action.Pause);
                        var (focus,wide)=(rig.Focus,rig.Span);
                        field.Act(Action.Frame);
                        for (int i=0;i<600 && rig.Gliding;i++) { rig.Steer(.05f,default); yield return null; }
                        yield return Frames(15);
                        yield return ActFor(Action.Pause);
                        yield return SavePosed($"{tag}{moment:0000}Jump_{side[0]}",still,true,quality:97);
                        field.Act(Action.Pause);
                        rig.Frame(focus,wide);
                        for (int i=0;i<600 && rig.Gliding;i++) { rig.Steer(.05f,default); yield return null; }
                        Time.captureFramerate=second;
                        EndCapture(still,picture);
                        pictures+=2;
                    }
                    field.Act(Action.Pause);
                    break;
                }
                if (moment>=0) continue;
                if (last<=from+part.from || last%every!=0 || last>rooms && last<end-4*second && last%4!=0) continue;
                yield return SavePosed($"{tag}{last-from-1:0000}",picture,true);
                ++pictures;
            }
            Time.captureFramerate=pace;
            field.Act(Action.Pause);
            Debug.Log(Told(chosen)+$"; {pictures} pictures of {house.Name} ({house.Model}) at {house.Center}");
            EndCapture(picture);
        }

        // -check-shelling [-map RedSalt] [-army FreeTowns] [-rival China] [-seeds 4] [-minutes 25]
        // The computer commands both sides and nothing is drawn. For every enemy round about to land within 22 m of the player's men in the open:
        // how long before the hit one of their squads called "Incoming", and what it had said last when nobody did.
        // Every match also leaves Match<map><armies><seed>.json, the record a debrief is made of.
        static IEnumerator Shelling()
        {
            const int second=Production.TicksPerSecond;
            var map=Value("-map")=="RedSalt" ? District.RedSalt : District.Foundry;
            Faction Army(string flag,Faction otherwise) => Value(flag) is { } named ? Enum.Parse<Faction>(named) : otherwise;
            var own=Army("-army",Faction.Union);
            var rival=Army("-rival",own==Faction.Union ? Faction.Frontier : Faction.Union);
            int minutes=int.Parse(Value("-minutes") ?? "25");
            string tag=$"VIEW Shelling {map} {own} against {rival}";
            yield return Deploy(map);
            // By weapon: seconds between the call and the hit, -1 for a hit nobody called.
            var all=new Dictionary<Role,List<float>>();
            var silent=new List<string>();
            for (int seed=1;seed<=int.Parse(Value("-seeds") ?? "4");seed++)
            {
                var game=Fresh(new MatchRules(BattleMode.TownControl,minutes+5,alderFaction:own,thornFaction:rival),seed);
                game.EnableDuel();
                var record=new MatchRecord(game);
                // Each unit's latest line and its latest warning.
                var said=new Dictionary<string,(int at,string text)>();
                var called=new Dictionary<string,int>();
                int read=0,heard=0,fired=0,close=0,hurt=0;
                var firing=new Dictionary<Role,int>();
                while (game.Winner==0 && game.Ticks<minutes*60*second)
                {
                    int now=game.Ticks;
                    int newest=heard;
                    var struck=new List<(Role role,Vector2 at,Section[] squads,Person[] men)>();
                    foreach (var round in game.AllShells)
                    {
                        if (round.Side==1 || round.Smoke || round.Source==Role.Drone || round.Flight==0) continue;
                        if (round.AudioId>heard)
                        {
                            newest=Mathf.Max(newest,round.AudioId);
                            ++fired;
                            firing[round.Source]=firing.GetValueOrDefault(round.Source)+1;
                        }
                        if (round.Explosion!=now+1) continue;
                        var at=round.Landing.Ground();
                        var men=game.Teams(1).Where(t => t.Stats.Human && !t.Isolated).SelectMany(t => t.People)
                            .Where(p => p.Mobile && !p.Inside && (p.Position-at).sqrMagnitude<=22*22).ToArray();
                        if (men.Length>0) struck.Add((round.Source,at,men.Select(p => p.Team).Distinct().ToArray(),men));
                    }
                    heard=newest;
                    var before=struck.Select(o => o.men.Count(p => p.Mobile)).ToArray();
                    game.Tick();
                    record.Watch();
                    foreach (var line in game.OwnDesk.Log.Where(l => l.Serial>read).OrderBy(l => l.Serial))
                    {
                        read=line.Serial;
                        int cut=line.Text.IndexOf(" / ",StringComparison.Ordinal);
                        if (cut<0) continue;
                        string who=line.Text[..cut];
                        if (line.Text.EndsWith(" / Incoming",StringComparison.Ordinal)) called[who]=line.At;
                        said[who]=(line.At,line.Text[(cut+3)..]);
                    }
                    for (int i=0;i<struck.Count;i++)
                    {
                        var (role,at,squads,men)=struck[i];
                        ++close;
                        hurt+=before[i]-men.Count(p => p.Mobile);
                        // A call from any squad under this round counts, up to ten seconds old: the rule calls once for a bombardment.
                        int last=squads.Max(t => called.TryGetValue(t.Call,out int when) ? when : int.MinValue/2);
                        float lead=game.Ticks-last<=10*second+120 ? (game.Ticks-last)*Skirmish.Step : -1;
                        if (!all.TryGetValue(role,out var list)) all[role]=list=new List<float>();
                        list.Add(lead);
                        if (lead<0 && silent.Count<60)
                            silent.Add($"seed {seed}, {game.Seconds:F0} s, {role} at {at}: "+string.Join("; ",squads.Select(t => said.TryGetValue(t.Call,out var l) ?
                                $"{t.Call} said \"{l.text}\" {(game.Ticks-l.at)*Skirmish.Step:F1} s before" : t.Call+" had said nothing")));
                    }
                    if (game.Ticks%(60*second)==0) yield return null;
                }
                Debug.Log($"{tag}, seed {seed}: {game.Seconds:F0} s, winner {game.Winner}, {fired} rounds fired ({string.Join(", ",firing.OrderBy(f => f.Key).Select(f => $"{f.Key} {f.Value}"))}), "+
                    $"{close} of them close to men in the open, {hurt} men down in those ticks");
                Debug.Log($"{tag}, seed {seed}: {record.Save($"Match{map}{own}{rival}{seed}",seed)}");
                yield return null;
            }
            foreach (var (role,leads) in all.OrderBy(o => o.Key))
            {
                var told=leads.Where(l => l>=0).OrderBy(l => l).ToArray();
                Debug.Log($"{tag}, {role}: {leads.Count} hits close to men in the open, {leads.Count-told.Length} of them never called"+
                    (told.Length==0 ? "" : $"; called {told[0]:F1} s before at the least, {told[told.Length/2]:F1} s typically"));
            }
            foreach (var line in silent) Debug.Log($"{tag}, not called: {line}");
        }

        // A match as its own side's desk knew it: every street and town that changed hands, the points every ten seconds, every entry in a
        // soldier's service log, and what each unit had learned at the end. Two fingerprints a minute tell whether the same match ran again.
        sealed class MatchRecord
        {
            const int second=Production.TicksPerSecond;
            readonly Skirmish game;
            readonly List<string> towns=new(),streets=new(),scores=new(),entries=new(),prints=new();
            readonly (int owner,int scoring,int[] blocks)[] held;
            readonly Dictionary<(int unit,int slot),(int key,ServiceEntry last)> logged=new();

            internal MatchRecord(Skirmish game)
            {
                this.game=game;
                held=game.Towns.Select(t => (t.Owner,t.Scoring,Enumerable.Range(0,Town.BlockCount).Select(i => t.Block(i).Owner).ToArray())).ToArray();
                Total();
            }

            static string Quote(string text) => text==null ? "null" : "\""+text.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
            static string Time(int tick) => (tick/(float)second).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
            string Points() => "["+string.Join(",",game.Armies.Select(a => game.Score(a.Side)))+"]";
            void Total() => scores.Add($"[{Time(game.Ticks)},{Points()}]");

            // After every tick.
            internal void Watch()
            {
                for (int i=0;i<held.Length;i++)
                {
                    var town=game.Towns[i];
                    ref var was=ref held[i];
                    if (town.Owner!=was.owner || town.Scoring!=was.scoring)
                        towns.Add($"{{\"t\":{Time(game.Ticks)},\"town\":{Quote(town.Name)},\"owner\":{town.Owner},\"scoring\":{town.Scoring},\"scores\":{Points()}}}");
                    (was.owner,was.scoring)=(town.Owner,town.Scoring);
                    for (int b=0;b<Town.BlockCount;b++)
                    {
                        int owner=town.Block(b).Owner;
                        if (owner!=was.blocks[b]) streets.Add($"{{\"t\":{Time(game.Ticks)},\"town\":{Quote(town.Name)},\"street\":{Quote(town.BlockName(b))},\"owner\":{owner}}}");
                        was.blocks[b]=owner;
                    }
                }
                foreach (var g in game.OwnGroups)
                    for (int i=0;g.Service!=null && i<g.Service.Length;i++)
                    {
                        ref readonly var log=ref g.Service[i];
                        if (log.Latest.What==Milestone.None) continue;
                        logged.TryGetValue((g.Id,i),out var seen);
                        if (seen.key==log.Key && Same(seen.last,log.Latest)) continue;
                        var three=new[]{log.Earlier,log.Previous,log.Latest};
                        int from=seen.key==log.Key ? Array.FindLastIndex(three,e => Same(e,seen.last))+1 : 0;
                        string who=g.People!=null && i<g.People.Length ? g.People[i].Name : null;
                        foreach (var e in three.Skip(from).Where(e => e.What!=Milestone.None))
                            entries.Add($"{{\"t\":{Time(e.At)},\"unit\":{Quote(g.Call)},\"name\":{Quote(who)},\"what\":\"{e.What}\",\"who\":{Quote(e.Who)}}}");
                        logged[(g.Id,i)]=(log.Key,log.Latest);
                    }
                if (game.Ticks%(10*second)==0) Total();
                if (game.Ticks%(60*second)==0) Print();
            }

            static bool Same(in ServiceEntry a,in ServiceEntry b) => a.At==b.At && a.What==b.What && a.Who==b.Who;
            void Print() => prints.Add($"[{Time(game.Ticks)},\"{game.StateHash():X16}\",\"{game.LanFingerprint():X8}\"]");

            internal string Save(string name,int seed)
            {
                Total();
                Print();
                string Unit(Group g) => $"{{\"call\":{Quote(g.Call)},\"unit\":{Quote(g.Stats.Name)},\"role\":\"{g.Role}\",\"vehicle\":{(g.Stats.Human ? "false" : "true")},\"lost\":{(g.LostAt>=0 ? Time(g.LostAt) : "null")},\"wounded\":{g.Wounded},"+
                    $"\"fallen\":[{string.Join(",",g.Fallen.Select(p => Quote(p.Name)))}],\"people\":[{string.Join(",",(g.People ?? Array.Empty<PersonReport>()).Select((p,i) => Man(g,p,i)))}]}}";
                string Man(Group g,in PersonReport p,int i) => $"{{\"name\":{Quote(p.Name)},\"grade\":{Quote(p.Grade)},\"xp\":{p.Experience},\"state\":\"{p.Condition}\""+
                    (g.Service!=null && i<g.Service.Length ? $",\"metres\":{Mathf.RoundToInt(g.Service[i].Metres)}" : "")+"}";
                static string Lines(IEnumerable<string> rows) => "[\n  "+string.Join(",\n  ",rows)+"\n ]";
                var file=System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"../../"+name+".json"));
                System.IO.File.WriteAllText(file,"{\n"+string.Join(",\n",
                    $" \"map\":\"{game.Map.Layout.Id}\",\"seed\":{seed},\"seconds\":{Time(game.Ticks)},\"target\":{game.Rules.TownTarget},\"winner\":{game.Winner},\"viewer\":{game.Viewer}",
                    $" \"armies\":[{string.Join(",",game.Armies.Select(a => $"{{\"side\":{a.Side},\"faction\":\"{a.Faction}\",\"score\":{game.Score(a.Side)},\"fallen\":{game.Desk(a.Side).Fatalities}}}"))}]",
                    " \"townChanges\":"+Lines(towns)," \"streetChanges\":"+Lines(streets)," \"scoresEveryTenSeconds\":"+Lines(scores),
                    " \"serviceEntries\":"+Lines(entries)," \"units\":"+Lines(game.OwnGroups.Select(Unit))," \"fingerprintsEveryMinute\":"+Lines(prints))+"\n}\n");
                return $"{towns.Count} changes of a town, {streets.Count} of a street, {entries.Count} service entries, {game.StateHash():X16} {game.LanFingerprint():X8} after {game.Ticks} ticks, {name}.json";
            }
        }

        // -check-cards. What each army can recruit, and the card of a selected unit of each kind it fields.
        static IEnumerator Cards()
        {
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                if (Value("-army") is string only && only!=army.ToString()) continue;
                Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:army));
                yield return null;
                game.Company.Supplies=5000;
                game.Company.Personnel=90;
                foreach (var (tab,name) in new[]{(2,"Infantry"),(3,"Vehicles")})
                {
                    yield return ActFor(Action.Tab,tab,12);
                    Save($"Cards{army}{name}",jpg:true);
                }
                field.Act(Action.Tab,3);
                var open=Clear(game.Map,game.Company.Yard+rig.Right*60,q => game.Map.ClearPlot(q,9));
                foreach (var role in new[]{Role.Line,Role.Drone,Role.Himars,Role.TOS1A,Role.AFT10,Role.SPG9,Role.Tank,Role.IFV,Role.Warden,Role.Sokol})
                {
                    if (!game.Company.Offers(role)) continue;
                    var team=game.StageCheck(1,role,open);
                    game.Tick();
                    field.Act(Action.Group,team.Id);
                    yield return FrameFor(open,24,12);
                    Save($"Card{army}{role}",jpg:true);
                    team.Leader.Position=team.Leader.Previous=game.Map.Yard;
                    foreach (var p in team.People) p.Position=p.Previous=game.Map.Yard;
                }
            }
        }

        // -check-plates [-plates DesertFight,CityFight,DesertBase,DesertHouse,CityHouse,CityAssault,DesertTown,DesertWhole,DesertHighest,Bars,
        // CityTown,CityWhole,CityHighest,Placement,Outpost,Truck,Fires,Units,Aircraft,Titles,Camps,DesertHud,CityHud,DesertTaken,CityTaken]
        // [-sizes 2560x1440,3840x2160].
        // Clean pictures to draw an interface on, each with a list of what stands where on it. Now* shows today's interface at the same
        // instant. -now takes only those. The vehicle cards and the big map are opened at every size. A house is pictured under the pointer,
        // open one floor below its roof (Inside) and after a click on it (Panel). An attacked one is open at the ground.
        // Placement, Outpost, Truck, Fires, Units, Aircraft, Titles and Camps are commands and windows, step by step, and exist only as Now*.
        // -film: DesertTown and CityTown as a film of that battle instead, with the interface and at the speed of the game.
        // -film RedSalt1,Foundry2: these camps of the title for seventy seconds, five pictures each, to see that nothing repeats.
        // -struck: those two towns stop at an instant when a squad has just reported where the fire on it comes from.
        // Report: a whole match with a computer in every seat, and what its end looks like. -match RedSalt,17 or RedSalt,17-20 for four of them,
        // RedSalt,17,Union,FreeTowns with other armies, up to four, Pairs after them for two against two, and any other mode as the last word.
        // Then the places of the turning point and of the last handover, from the report, or with -film and -capture-detail the way to the first and back as a clip.
        // Taken is a clip and needs -capture-detail: a town the enemy holds is taken quarter by quarter, on the big map, with -field
        // over its streets, or with -corner on the corner map alone, without the streets. It lands in Footage, 30 frames a second.
        // -brief keeps only the last street: from two seconds before it is ours until three seconds after.
        static IEnumerator Plates()
        {
            const float light=140;
            var only=Value("-plates")?.Split(',');
            var sizes=(Value("-sizes") ?? "2560x1440,3840x2160").Split(',').Select(size => size.Split('x')).Select(size => (int.Parse(size[0]),int.Parse(size[1]))).ToArray();
            bool panels=true,now=Flag("-now");
            var corner=new Vector2(.62f,.9f);
            int shots=0;
            bool Wanted(string plate) => only==null || only.Contains(plate);
            mouse.MakeCurrent();
            var ended=Value("-match")?.StartsWith("RedSalt",StringComparison.Ordinal)==true ? District.RedSalt : District.Foundry;
            foreach (var (name,map,draw) in new (string,District,Func<string,IEnumerator>)[]{
                ("DesertFight",District.RedSalt,n => Fight(n)),
                ("CityFight",District.Foundry,n => Fight(n)),
                ("DesertBase",District.RedSalt,Home),
                ("DesertHouse",District.RedSalt,n => House(n,false)),
                ("CityHouse",District.Foundry,n => House(n,false)),
                ("CityAssault",District.Foundry,n => House(n,true)),
                ("DesertTown",District.RedSalt,War),
                ("CityTown",District.Foundry,War),
                ("Placement",District.RedSalt,Placement),
                ("Outpost",District.RedSalt,Outpost),
                ("Truck",District.RedSalt,Reroute),
                ("Fires",District.RedSalt,Fires),
                ("Units",District.RedSalt,Units),
                ("Soldier",District.RedSalt,Soldier),
                ("Aircraft",District.RedSalt,Aircraft),
                ("Titles",District.RedSalt,Titles),
                ("Camps",District.RedSalt,Camps),
                ("Bars",District.RedSalt,Bars),
                ("DesertHud",District.RedSalt,n => Fight(n,200)),
                ("CityHud",District.Foundry,n => Fight(n,560)),
                ("DesertGate",District.RedSalt,Gate),
                ("CityGate",District.Foundry,Gate),
                ("DesertTaken",District.RedSalt,Taken),
                ("CityTaken",District.Foundry,Taken),
                ("Report",ended,_ => Report(ended))})
            {
                // The middle, whole and highest views are one moment of one battle.
                if (!Wanted(name) && !(name.EndsWith("Town") && (Wanted(name.Replace("Town","Whole")) || Wanted(name.Replace("Town","Highest"))))) continue;
                panels=true;
                // The title pages leave the last army they showed chosen.
                yield return ActFor(Action.Setup);
                field.Act(Action.ChooseFaction,(int)Faction.Union);
                yield return ActFor(Action.ChooseOpponent,(int)Faction.Frontier);
                yield return Deploy(map);
                Require(game.Company.Faction==Faction.Union && game.Rival.Faction==Faction.Frontier ? null : "Plates opened with other armies");
                yield return draw(name);
                if (field.Paused) field.Act(Action.Pause);
            }

            IEnumerator Plate(string name,Section chosen,Structure open=null,Func<Vector2> cover=null)
            {
                Require(field.Paused ? null : name+" kept moving");
                Vector2? wall=null;
                // With a wall to show, everything once more: its places are drawn a second after the pointer rests behind it.
                foreach (var (w,h,behind) in sizes.Select(size => (size.Item1,size.Item2,false)).Concat(cover==null ? Array.Empty<(int,int,bool)>() :
                    sizes.Select(size => (size.Item1,size.Item2,true))))
                {
                    var picture=BeginCapture(w,h);
                    yield return CleanView();
                    yield return Frames(4);
                    if (!now && !behind)
                    {
                        pendingStill=() =>
                        {
                            Save($"{name}_{w}",picture,true,quality:97);
                            Places($"{name}_{w}",w,h,chosen);
                            Land($"{name}_{w}_land",h);
                        };
                        yield return posed;
                    }
                    IEnumerator Today(string panel) => Shown(picture,$"Now{name}{panel}_{w}");
                    yield return PressKey(UnityEngine.InputSystem.Key.F2);
                    // Choosing the unit that is already chosen would bring the camera to it.
                    if (field.First?.Id!=chosen.Id) field.Act(Action.Group,chosen.Id);
                    // The cards have to be drawn before there is a place between them.
                    yield return Frames(3);
                    // A house stands open while the pointer lies on it.
                    Point(open==null ? Idle(w,h) : lens.WorldToScreenPoint(open.Center.World(game.Map.Natural(open.Center)+3)));
                    if (behind)
                    {
                        var place=wall ??= cover();
                        Point(lens.WorldToScreenPoint(place.World(game.Map.Natural(place))));
                        int pace=Time.captureFramerate;
                        Time.captureFramerate=30;
                        yield return ActFor(Action.Pause,frames:40);
                        field.Act(Action.Pause);
                        Time.captureFramerate=pace;
                        yield return Today("Places");
                    }
                    else yield return Today("");
                    if (open!=null && !behind)
                    {
                        int Floor() => field.View.LookingDownstairs(open) ? 0 : field.View.LookingAtRoof(open) ? 2 : 1;
                        // The fight for a door is on the ground, the windows that are held are upstairs.
                        int floor=name.EndsWith("Assault") ? 0 : 1;
                        for (int i=0;i<3 && Floor()!=floor;i++) yield return PressKey(UnityEngine.InputSystem.Key.V);
                        Require(Floor()==floor ? null : $"{name}: V never showed floor {floor+1}");
                        yield return Today("Inside");
                        yield return OpenHouse(open);
                        yield return Today("Panel");
                        Require(field.House==open ? null : name+": the click opened no panel");
                        field.Act(Action.DismissHouse);
                    }
                    if (panels && !behind)
                    {
                        field.Act(Action.Tab,3);
                        yield return Today("Vehicles");
                        field.Act(Action.Tab,3);
                        field.Act(Action.Chart);
                        yield return Today("Map");
                        field.Act(Action.Chart);
                    }
                    EndCapture(picture);
                }
                panels=false;
            }

            // The interface as it is right now.
            IEnumerator Shown(RenderTexture picture,string name)
            {
                // A roof needs a fifth of a second to lift, and nothing is drawn between pictures, so frames alone are no measure of time.
                using var pace=new FilmPace();
                yield return Frames(15);
                // Let go of the match for two frames of a six-hundredth of a second, so no pause notice covers the picture.
                bool held=field.Paused && field.Menu==Panel.Field;
                Time.captureFramerate=600;
                if (held) field.Act(Action.Pause);
                yield return Frames(2);
                Save(name,picture,true,quality:97);
                if (held) field.Act(Action.Pause);
            }

            // A command or a set of windows, step by step at every size. Each step puts the interface where the next picture wants it.
            IEnumerator Steps(string name,Vector2 rest,params (string step,Func<IEnumerator> pose)[] steps)
            {
                foreach (var (w,h) in sizes)
                {
                    var picture=BeginCapture(w,h);
                    yield return PointFor(new Vector2(w*rest.x,h*rest.y),frames:4);
                    foreach (var (step,pose) in steps)
                    {
                        yield return pose();
                        for (int i=0;i<3000 && (field.CampWaits || hud.Passage()<2);i++) yield return null;
                        yield return Shown(picture,$"Now{name}{step}_{w}");
                    }
                    // Each level of the key editor installs fresh controls on the next draw.
                    for (int i=0;hud.EditingKeys && i<4;i++) { yield return ActFor(Action.Back); }
                    Require(!hud.EditingKeys?null:"Back did not dismiss the key editor");
                    while (field.Menu!=field.Root) field.Act(Action.Back);
                    if (field.InAir) field.Act(Action.AirView);
                    if (field.Menu==Panel.Field) field.Act(Action.Back);
                    yield return null;
                    EndCapture(picture);
                }
            }

            Vector2 Spot(Vector2 at) => lens.WorldToScreenPoint(at.World(game.Map.Natural(at)));

            Skirmish Stage(int supplies=0,int personnel=0)
            {
                var game=field.Game;
                if (supplies>0)
                {
                    FirstDeliveries();
                    game.Company.Supplies+=supplies;
                    game.Company.Personnel+=personnel;
                }
                if (!field.Paused) field.Act(Action.Pause);
                field.SetPhase(light);
                return game;
            }

            Site SupplyPost(string name,int personnel=0)
            {
                var post=Stage(1000,personnel).Prebuild(Works.Outpost);
                Require(post!=null ? null : name+": no room for an outpost");
                return post;
            }

            Section Place(int side,Role role,Vector2 at) => game.StageCheck(side,role,at,game.ReplayCall(side,role));

            // A bunkhouse on free ground, the same one on taken ground with the nearest free place, and a wall while it is drawn.
            IEnumerator Placement(string name)
            {
                var game=Stage(600);
                var home=game.Company.Sites[0].Position;
                var site=game.FindSite(game.Company,Works.Bunkhouse,home,rig.Bearing,18) ?? throw new Exception(name+": no plot for a bunkhouse");
                var way=(site-home).normalized;
                (Vector2 from,Vector2 to) wall=default;
                for (int k=0;k<200 && wall.from==wall.to;k++)
                {
                    var middle=site+way*4+new Vector2(Mathf.Cos(k*2.4f),Mathf.Sin(k*2.4f))*(1.2f*Mathf.Sqrt(k));
                    var a=middle-rig.Right*6;
                    if (game.CheckWork(Works.Sandbags,a,a+rig.Right*12)==null) wall=(a,a+rig.Right*12);
                }
                Require(wall.from!=wall.to ? null : name+": no ground for a wall");
                yield return Settle(Vector2.Lerp(home,site,.5f),48);
                IEnumerator Hold(Works type,Vector2 at)
                {
                    field.Act(Action.Back);
                    field.Act(Action.Blueprint,(int)type);
                    // The search for the nearest free place is spread over many frames.
                    for (int i=0;i<60;i++) { yield return PointFor(Spot(at)); }
                    Require(field.Mode==Tool.Build && field.Construction==type ? null : $"{name}: {type} was not taken up");
                }
                IEnumerator Free()
                {
                    yield return Hold(Works.Bunkhouse,site);
                    Require(field.Invalid==null ? null : $"{name}: free ground was refused, {field.Invalid}");
                }
                IEnumerator Taken()
                {
                    yield return Hold(Works.Bunkhouse,home);
                    Require(field.Invalid!=null && field.NearbyPlot.HasValue ? null : $"{name}: nothing better offered for taken ground, {field.Invalid}");
                }
                IEnumerator Drawn()
                {
                    yield return Hold(Works.Sandbags,wall.from);
                    for (int i=0;i<=8;i++) { yield return PointFor(Spot(Vector2.Lerp(wall.from,wall.to,i/8f)),left:true); }
                    Require(field.Dragging ? null : name+": the wall was not drawn");
                }
                IEnumerator Gun(Works type)
                {
                    yield return Hold(type,site);
                    Require(field.Invalid==null ? null : $"{name}: free ground was refused for the {type}, {field.Invalid}");
                }
                yield return Steps(name,new Vector2(.5f,.5f),("",Free),("Taken",Taken),("Wall",Drawn),("Nest",() => Gun(Works.MGNest)),("Bunker",() => Gun(Works.Bunker)));
                // Close enough to judge the model itself.
                yield return Settle(site,22);
                yield return Steps(name+"Near",new Vector2(.5f,.5f),("",Free),("Nest",() => Gun(Works.MGNest)),("Bunker",() => Gun(Works.Bunker)),("Wall",Drawn));
                // The plot is taken with a click, and the pointer comes back when the work is half done.
                Assignment Job() => game.Company.Works.FirstOrDefault(j => j.Type==Works.Bunkhouse);
                IEnumerator Half()
                {
                    if (Job()==null)
                    {
                        yield return Hold(Works.Bunkhouse,site);
                        yield return Click(Spot(site));
                        yield return Frames(3);
                        Require(Job()!=null ? null : $"{name}: the plot was not taken, {field.Message}");
                        game.StageCheck(1,Role.Mole,Clear(game.Map,site+way*12,q => game.Map.ClearPlot(q,4)));
                        game.AdvanceUntil(300*Production.TicksPerSecond,()=>Job() is not { Progress:<.45f });
                        Require(Job() is { Progress:>=.45f } ? null : $"{name}: the work stands at {Job()?.Progress:P0}");
                        Debug.Log($"VIEW {name}: bunkhouse at {Job().Progress:P0} after {game.Seconds:F0} s");
                    }
                    field.Act(Action.Back);
                    yield return Settle(site,46);
                    for (int i=0;i<4;i++) { yield return PointFor(Spot(site)); }
                }
                yield return Steps(name,new Vector2(.5f,.5f),("Site",Half));
            }

            // An outpost with one squad on duty, one on its way and the other places free, then the card of the base.
            IEnumerator Outpost(string name)
            {
                var post=SupplyPost(name,60);
                var game=field.Game;
                int id=game.Company.Sites.IndexOf(post);
                yield return Settle(post.Position,42);
                field.Act(Action.Outpost,id);
                Require(hud.Outpost==post ? null : name+": its card did not open");
                field.Act(Action.PostTeam,(int)Role.Line);
                game.AdvanceUntil(150*Production.TicksPerSecond,()=>game.PostStatus(post,Role.Line)=="On duty");
                Require(game.PostStatus(post,Role.Line)=="On duty" ? null : name+": no squad came, "+game.PostStatus(post,Role.Line));
                field.Act(Action.PostTeam,(int)Role.Guard);
                game.AdvanceSeconds(4);
                IEnumerator Card(Action action,int which,Vector2 at)
                {
                    field.Act(Action.Back);
                    yield return Settle(at,42);
                    yield return ActFor(action,which);
                }
                yield return Steps(name,corner,("",() => Card(Action.Outpost,id,post.Position)),
                    ("Base",() => Card(Action.Base,0,game.Company.Sites[0].Position)));
            }

            // A supply truck under way to an outpost: on the field, on the supply map, and while it is offered to a squad instead.
            IEnumerator Reroute(string name)
            {
                var post=SupplyPost(name);
                var game=field.Game;
                var yard=game.Company.Yard;
                var ahead=(game.Towns[2].Center-yard).normalized;
                Section Stand(Role role,float along,float off)
                {
                    var team=Place(1,role,Clear(game.Map,yard+ahead*along+Vector2.Perpendicular(ahead)*off,q => game.Map.ClearPlot(q,4)));
                    game.Tick();
                    return team;
                }
                var truck=game.Groups[Stand(Role.Hauler,18,0).Id];
                var squad=game.Groups[Stand(Role.Line,60,14).Id];
                game.AdvanceSeconds(3);
                IEnumerator Board(int unit)
                {
                    field.Act(Action.Back);
                    yield return ActFor(Action.MapLayer,(int)MapLayer.Supply,3);
                    yield return ActFor(Action.SupplyUnit,unit);
                }
                yield return Board(truck.Id);
                yield return ActFor(Action.SupplySite,game.Company.Sites.IndexOf(post));
                field.Act(Action.QuickSupply);
                Require(game.SupplyFor(truck)?.Destination==post ? null : name+": the truck was not sent");
                field.Act(Action.Chart);
                game.AdvanceSeconds(9);
                IEnumerator Road()
                {
                    field.Act(Action.Back);
                    if (field.First?.Id!=truck.Id) field.Act(Action.Group,truck.Id);
                    yield return Settle(truck.Position,48);
                }
                IEnumerator Offered()
                {
                    yield return Board(truck.Id);
                    yield return ActFor(Action.EditSupply);
                    yield return ActFor(Action.SupplyUnit,squad.Id);
                    Require(hud.HasPanelControl(Action.QuickSupply,0) && game.SupplyFor(truck)?.Destination==post ? null : name+": no new route was offered");
                }
                yield return Steps(name,corner,("",Road),("Map",() => Board(truck.Id)),("Reroute",Offered));
            }

            // A mortar lays on an enemy squad in the market, then its salvo is in the air. The same with the guns of all armies.
            IEnumerator Fires(string name)
            {
                var game=Stage();
                var mark=game.Towns[2].Center;
                Require(game.Map.Routes.Nearest(mark,Travel.Foot,out var point,24) ? null : name+": no open ground in the market");
                var limits=Profile.Roster[(int)Role.Mortar].RangeFor(game.Company.Faction);
                var tube=Clear(game.Map,Vector2.MoveTowards(point,game.Company.Yard,(limits.min+limits.max)*.5f),q => game.Map.ClearPlot(q,4));
                var crew=Place(1,Role.Mortar,tube);
                crew.ReplayFace((point-tube).normalized);
                Place(-1,Role.Line,point);
                game.AdvanceTicks(Skirmish.LayTicks+40);
                yield return Settle(point,70);
                IEnumerator Aim(Section gun)
                {
                    field.Act(Action.Back);
                    if (field.First?.Id!=gun.Id) field.Act(Action.Group,gun.Id);
                    yield return Settle(point,70);
                    field.Act(Action.AimMission);
                    for (int i=0;i<4;i++) { yield return PointFor(Spot(point)); }
                    Require(field.Mode==Tool.AimMission ? null : $"{name}: the {gun.Role} took no aim");
                }
                IEnumerator Salvo(Section gun,int wanted)
                {
                    int Flying() => game.Shells.Count(r => r.Side==1 && r.Source==gun.Role && !r.Adjusting && r.Explosion>game.Ticks);
                    if (Flying()<wanted)
                    {
                        yield return Click(Spot(point));
                        game.AdvanceUntil(240*Production.TicksPerSecond,()=>Flying()>=wanted);
                        Require(Flying()>=wanted ? null : $"{name}: only {Flying()} rounds of the {gun.Role} in the air, {game.Groups[gun.Id].Activity}");
                    }
                    else field.Act(Action.Back);
                    yield return PointFor(new Vector2(lens.pixelWidth*.62f,lens.pixelHeight*.9f));
                }
                yield return Steps(name,corner,("",() => Aim(crew)),("Salvo",() => Salvo(crew,3)));
                // Only the first launcher shares the mortar's field. HIMARS and howitzer shots land before the next one leaves.
                foreach (var (army,role,step,wanted) in new (Faction?,Role,string,int)[]{
                    (null,Role.Himars,"Launcher",1),
                    (Faction.Frontier,Role.Katyusha,"Grad",8),
                    (Faction.Frontier,Role.Sokol,"Howitzer",1),
                    (Faction.FreeTowns,Role.Branik,"Pickup",4)})
                {
                    if (army is Faction fresh)
                    {
                        field.Restart(game.Rules.With(alderFaction:fresh));
                        yield return null;
                        game=Stage();
                        Place(-1,Role.Line,point);
                    }
                    var reach=Profile.Roster[(int)role].RangeFor(game.Company.Faction);
                    Require(game.Map.Routes.Nearest(Vector2.MoveTowards(point,game.Company.Yard,(reach.min+reach.max)*.5f),Travel.Wheel,out var open,24) ? null : name+": no ground for a launcher");
                    var truck=Place(1,role,open);
                    truck.Leader.ReplayFace((point-open).normalized);
                    game.AdvanceTicks(40);
                    yield return Steps(name,corner,(step,() => Aim(truck)),(step+"Salvo",() => Salvo(truck,wanted)));
                }
            }

            // Three units of different kinds selected at once, then the same three about to be sent somewhere together.
            IEnumerator Units(string name)
            {
                var game=Stage();
                var home=game.Company.Yard;
                var place=Clear(game.Map,Vector2.MoveTowards(home,game.Towns[2].Center,70),q => game.Map.ClearPlot(q,20));
                var three=new[]{(Role.Line,-11f),(Role.Tank,0f),(Role.Medic,11f)}
                    .Select(u => Place(1,u.Item1,place+rig.Right*u.Item2)).ToArray();
                foreach (var team in three) team.ReplayFace(rig.North);
                game.AdvanceTicks(60);
                yield return Settle(place+rig.North*2,46);
                IEnumerator Send()
                {
                    for (int i=0;i<4;i++) { yield return PointFor(Spot(place+rig.North*18)); }
                }
                yield return Steps(name,corner,("",() => Choose(three.Select(t => game.Groups[t.Id]).ToArray())),("Send",Send));
            }

            // One soldier's report: the pointer over his own portrait, over a comrade's, and over his once it is closed. All well, then with him killed.
            IEnumerator Soldier(string name)
            {
                var game=Stage();
                var place=Clear(game.Map,Vector2.MoveTowards(game.Company.Yard,game.Towns[2].Center,70),q => game.Map.ClearPlot(q,20));
                var team=Place(1,Role.Line,place);
                team.ReplayFace(rig.North);
                game.AdvanceTicks(60);
                yield return Settle(place+rig.North*2,46);
                IEnumerator Over(int open,int man)
                {
                    if (open<0 && field.SelectedPerson>=0) yield return PressKey(UnityEngine.InputSystem.Key.J);
                    if (open>=0 && field.SelectedPerson!=open) yield return Click(hud.ControlCenter(Action.Person,open),sameFrame:true);
                    yield return Frames(3);
                    Require(field.SelectedPerson==open ? null : $"{name}: report {field.SelectedPerson} is open instead of {open}");
                    for (int i=0;i<4;i++) { yield return PointFor(hud.ControlCenter(Action.Person,man)); }
                }
                foreach (string state in new[]{"","Killed"})
                {
                    if (state!="")
                    {
                        team.People[0].ResolveInjury(game.Map,true,0);
                        // The company learns of it by report, as in play.
                        game.AdvanceUntil(60*Production.TicksPerSecond,() => game.Groups[team.Id].People[0].Condition==Condition.Dead);
                        Require(game.Groups[team.Id].People[0].Condition==Condition.Dead ? null : name+": the death was never reported");
                    }
                    yield return Steps(name+state,corner,("Squad",() => Choose(game.Groups[team.Id])),("Own",() => Over(0,0)),("Other",() => Over(0,2)),("Closed",() => Over(-1,0)));
                }
            }

            // The aircraft that a company calls in, seen through its own lens: infrared first, then the day camera.
            IEnumerator Aircraft(string name)
            {
                var game=Stage();
                game.Company.Supplies=Sortie.Price+200;
                Require(game.Map.Routes.Nearest(game.Towns[2].Center,Travel.Wheel,out var station,24) ? null : name+": no open ground in the market");
                yield return Settle(station,72);
                field.Act(Action.AirView);
                Require(field.Mode==Tool.AirStation ? null : name+": no aircraft on offer");
                yield return Click(Spot(station));
                Require(game.Company.Air.Active ? null : name+": the aircraft was not sent");
                game.AdvanceTicks(Sortie.Travel);
                foreach (var (role,off) in new[]{(Role.Hauler,Vector2.zero),(Role.Line,rig.Right*9),(Role.IFV,rig.North*-13)})
                    Place(-1,role,Clear(game.Map,station+off,q => game.Map.ClearPlot(q,3)));
                game.Tick();
                IEnumerator Look(bool heat)
                {
                    if (!field.InAir) field.Act(Action.AirView);
                    yield return null;
                    Require(field.InAir ? null : name+": its lens did not open");
                    if (field.Infrared!=heat) field.Act(Action.Infrared);
                    yield return null;
                }
                yield return Steps(name,corner,("",() => Look(true)),("Day",() => Look(false)));
            }

            // Back to the first window, then through these.
            Func<IEnumerator> Open(params (Action act,int id)[] acts)
            {
                return Go;
                IEnumerator Go()
                {
                    while (field.Menu!=field.Root) field.Act(Action.Back);
                    foreach (var (act,id) in acts) { yield return ActFor(act,id); }
                }
            }

            IEnumerator Arrive(string name,Panel at,Action act)
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                field.Act(act);
                // What the scripts take of each frame. The rest is drawing, slow where no graphics card does it.
                double scripts=0;
                int frames=0;
                do
                {
                    ++frames;
                    yield return null;
                    scripts+=Time.realtimeSinceStartupAsDouble-Time.unscaledTimeAsDouble;
                }
                while (field.Menu==Panel.Loading);
                Require(field.Menu==at ? null : $"{name}: {at} did not open");
                Debug.Log($"{name}: {at} open after {watch.ElapsedMilliseconds} ms and {frames} frames, {scripts*1000:F0} ms of them in the scripts");
            }

            // The way to another scene as the player sees it: the page as it opens and half way, and the new scene coming out of it.
            IEnumerator Passage(string name,Panel at,Action act)
            {
                var (w,h)=sizes[0];
                var picture=BeginCapture(w,h);
                yield return Frames(4);
                field.Act(act);
                foreach (var (moment,from) in new[]{("Opens",0f),("HalfWay",.5f),("Between",1.5f),("There",2f)})
                {
                    while (hud.Passage()<from) yield return null;
                    // A scene that already stood behind the menu is there before the page has gone anywhere.
                    if (from==.5f && field.Menu!=Panel.Loading) continue;
                    yield return SavePosed($"Now{name}{moment}_{w}",picture,true,quality:97);
                }
                Require(field.Menu==at ? null : $"{name}: {at} did not open");
                EndCapture(picture);
            }

            // Every army in its camp behind the title, at both places of each land, and some of them behind the choice of a battle.
            // A battle that begins from there knows nothing of the camp.
            IEnumerator Camps(string name)
            {
                Func<IEnumerator> Camped(District land,Faction army,bool choosing)
                {
                    return Go;
                    IEnumerator Go()
                    {
                        yield return Open((Action.Setup,0),(Action.District,(int)land),(Action.ChooseFaction,(int)army))();
                        if (!choosing) field.Act(Action.Back);
                        var watch=System.Diagnostics.Stopwatch.StartNew();
                        int frames=0;
                        double longest=0;
                        while (watch.Elapsed.TotalSeconds<120 && field.CampWaits)
                        {
                            ++frames;
                            yield return null;
                            if (field.CampReady) longest=Math.Max(longest,field.FieldMs);
                        }
                        Require(!field.CampWaits && field.SelectedDistrict==land && field.View.Camped==army ? null : $"{name}: {army} never stood on {land}");
                        Debug.Log($"CAMP {land} {army}: there after {watch.ElapsedMilliseconds} ms and {frames} frames, the longest with {longest:F1} ms for the view");
                        yield return Pace($"{land} {army}");
                    }
                }
                IEnumerator Pace(string what)
                {
                    var view=new double[30];
                    for (int i=0;i<view.Length;i++) { yield return null; view[i]=field.FieldMs; }
                    Debug.Log($"CAMP {what}: {view.Average():F2} ms a frame for the view, {view.Max():F1} at most");
                }
                // Seventy seconds of the title at its own speed.
                IEnumerator Watch(string file)
                {
                    const int rate=20;
                    var picture=BeginCapture(sizes[0].Item1,sizes[0].Item2);
                    using var pace=new FilmPace(rate);
                    for (int i=0;i<70*rate;i++)
                    {
                        yield return null;
                        if (i%4!=0) continue;
                        yield return SavePosed($"{file}Film{i/4:000}",picture,true);
                    }
                    EndCapture(picture);
                }
                var armies=new[]{Faction.Union,Faction.FreeTowns,Faction.Frontier,Faction.China};
                var lands=new[]{District.RedSalt,District.Foundry};
                var filmed=Value("-film")?.Split(',');
                for (int place=0;place<2;place++)
                {
                    yield return Arrive(name,Panel.Main,Action.Main);
                    if (filmed==null) yield return Steps(name,corner,lands.SelectMany((land,l) =>
                        armies.Select(army => ($"{land}{place+1}{army}",Camped(land,army,false)))
                            .Append(($"{land}{place+1}Setup",Camped(land,armies[2*l+place],true)))).ToArray());
                    else foreach (var land in lands.Where(land => filmed.Contains($"{land}{place+1}")))
                    {
                        yield return Camped(land,armies[2*Array.IndexOf(lands,land)+place],false)();
                        yield return Watch($"{name}{land}{place+1}");
                    }
                    yield return Open((Action.Setup,0))();
                    yield return Arrive(name,Panel.Field,Action.Deploy);
                    Require(field.View.Camped==null && rig.OnField ? null : name+": the camp is still there in the battle");
                    yield return Pace("battle");
                    yield return Steps(name,corner,($"Battle{place+1}",Open()));
                    // The same way without a camp at its end, to compare the times.
                    yield return Open((Action.Menu,0),(Action.Restart,0))();
                    yield return Arrive(name,Panel.Field,Action.Confirm);
                    yield return Pace("the same battle begun anew");
                }
                if (filmed!=null) yield break;
                // Both ways into a battle once more, for their pictures.
                yield return Arrive(name,Panel.Main,Action.Main);
                yield return Passage(name+"Begin",Panel.Field,Action.Deploy);
                yield return Open((Action.Menu,0),(Action.Restart,0))();
                yield return Passage(name+"Anew",Panel.Field,Action.Confirm);
                // Whoever opens the menu while the page still fades sees the menu alone.
                yield return Open((Action.Menu,0),(Action.Restart,0))();
                yield return Arrive(name,Panel.Field,Action.Confirm);
                yield return Steps(name,corner,("Early",Open((Action.Menu,0))));
            }

            // The windows around a match: the title, its settings, the pause menu and the report after a won battle.
            // -plates Titles -key-views uses the same size list and a real, cancelled key conflict.
            IEnumerator KeyViews(Vector2 rest,bool reading)
            {
                var game=field.Game;
                if (!field.Paused) field.Act(Action.Pause);
                field.SetPhase(light);
                var yard=game.Company.Yard;
                var position=Clear(game.Map,yard+rig.Right*60,q=>game.Map.ClearPlot(q,10));
                var squad=game.StageCheck(1,Role.Line,position-rig.Right*7,reading?"Rifles 03":null);
                var tank=game.StageCheck(1,Role.Tank,position,reading?"Abrams 01":null);
                var mortar=game.StageCheck(1,Role.Mortar,position+rig.Right*7,reading?"Mortar 01":null);
                var drone=game.StageCheck(1,Role.Drone,position+rig.North*7,reading?"Drone 01":null);
                for (int i=0;i<Skirmish.LayTicks+40 || i<60*Production.TicksPerSecond && !game.Groups[drone.Id].Scouting;i++) game.Tick();
                Require(game.Groups[drone.Id].Scouting?null:"The drone did not take off for the shortcut view");
                yield return Settle(position,30);
                if (reading)
                {
                    field.Selection.Clear();
                    yield return Steps("Read",rest,("Rest",Open()));
                    field.Voices.Film=new SquadVoices.Turn { Speaker=squad.Call,Heading=squad.Call,
                        Caption="Contact, infantry. North east. About a hundred metres.",Priority=3 };
                    // An alert stands for its reading time by the clock on the wall, and a large picture takes longer here.
                    IEnumerator Warn()
                    {
                        foreach (var unit in new[]{mortar,tank,squad})
                        {
                            game.Groups[unit.Id].IncomingAt=game.Ticks-200;
                            game.OwnDesk.Incoming(unit,game.Ticks);
                        }
                        yield return null;
                    }
                    IEnumerator Busy()
                    {
                        yield return Open((Action.Group,squad.Id))();
                        yield return Warn();
                    }
                    IEnumerator Hover()
                    {
                        yield return Warn();
                        var item=hud.Alert(0,0,0,out _);
                        Require(item.Kind!=DeskUpdate.Incoming ? $"Reading view shows {item.Kind} instead of the squad's alert" :
                            field.First?.Reports.Length!=6 ? $"Reading view lists {field.First?.Reports.Length ?? 0} of 6 men" :
                            field.Prefs.Radio.Enabled ? null : "Reading view needs captions");
                        yield return PointFor(hud.ControlCenter(Action.VisitReport,item.Serial));
                    }
                    yield return Steps("Read",rest,("Busy",Busy),("Hover",Hover));
                    field.Voices.Film=null;
                    yield break;
                }
                IEnumerator Conflict()
                {
                    var prefs=field.Prefs;
                    int controls=Array.FindIndex(prefs.Pages,p=>p.rows==prefs.Controls);
                    yield return Open((Action.Menu,0),(Action.Options,0),(Action.SettingsPage,controls),
                        (Action.EditKeys,0),(Action.BindKey,BattleKeys.Index(Action.ForceTarget)))();
                    yield return OrderShortcut(Action.FieldPick,(int)FieldOp.Smoke);
                    yield return null;
                    Require(hud.HasPanelControl(Action.SwapKeys,0)?null:"Smoke did not offer to swap with Focus");
                }
                yield return Steps("Keys",rest,("Squad",Open((Action.Group,squad.Id))),("Tank",Open((Action.Group,tank.Id))),
                    ("Mortar",Open((Action.Group,mortar.Id))),("Drone",Open((Action.Group,drone.Id))),("Conflict",Conflict));
            }

            // -menu-views also captures keyboard focus, every matchup setting and both seats.
            IEnumerator Titles(string name)
            {
                bool views=Flag("-menu-views");
                if (Flag("-key-views") || Flag("-reading-views")) { yield return KeyViews(corner,Flag("-reading-views")); yield break; }
                yield return Steps(name,corner,("Pause",Open((Action.Menu,0))),("Leave",Open((Action.Menu,0),(Action.Leave,0))));
                game.DeclareWinner(1);
                yield return Frames(4);
                Require(field.Menu==Panel.Report ? null : name+": no report after the battle");
                yield return Steps(name,corner,("Report",Open()));
                yield return Passage(name+"Home",Panel.Main,Action.Main);
                yield return Steps(name,corner,new[]{("",Open()),("Setup",Open((Action.Setup,0))),("Guide",Open((Action.Guide,0))),
                    ("Learn",Open((Action.Guide,0),(Action.GuidePage,1))),("Together",Open((Action.Lan,0)))}
                    .Concat(field.Prefs.Pages.Select((page,i) => ("Settings"+page.name,Open((Action.Options,0),(Action.SettingsPage,i))))).ToArray());
                if (views)
                {
                    IEnumerator Focus()
                    {
                        yield return PressKey(UnityEngine.InputSystem.Key.DownArrow);
                        Require(hud.FocusedMenuAction==Action.Setup ? null : "Down did not focus Change");
                    }
                    IEnumerator Guide()
                    {
                        yield return PressKey(UnityEngine.InputSystem.Key.F1);
                        yield return PressKey(UnityEngine.InputSystem.Key.RightArrow);
                        Require(field.Menu==Panel.Guide && field.GuidePage==1 ? null : "The guide did not turn to its lessons");
                    }
                    yield return Steps(name,corner,("Focus",Focus),("Lessons",Guide));
                    var saved=field.Setup;
                    var choices=new List<(string,Func<IEnumerator>)>();
                    foreach (Faction army in Enum.GetValues(typeof(Faction)))
                    foreach (Difficulty level in Enum.GetValues(typeof(Difficulty)))
                        choices.Add(("Setup"+army+level,Open((Action.Setup,0),
                            (Action.ChooseFaction,(int)army),(Action.Rival,(int)level))));
                    foreach (var mode in (BattleMode[])Enum.GetValues(typeof(BattleMode)))
                        choices.Add((mode+"Setup",Open((Action.Setup,0),(Action.ChangeMode,(int)mode),(Action.Rival,(int)saved.Rival))));
                    yield return Steps(name,corner,choices.ToArray());
                    field.Act(Action.Setup);
                    field.Act(Action.ChangeMode,(int)saved.Mode);
                    field.Act(Action.ChooseFaction,(int)saved.AlderFaction);
                    field.Act(Action.Rival,(int)saved.Rival);
                    field.Act(Action.Back);
                }
                // Two real local sessions. Both seats must see the same waiting guest.
                LanSession peer=null;
                IEnumerator Answer(LanSession mine)
                {
                    while (peer==mine) { mine.Poll(); yield return null; }
                    mine.Dispose();
                }
                IEnumerator Lobby(bool asGuest)
                {
                    var lan=field.Lan;
                    peer=null;
                    while (field.Menu!=field.Root) field.Act(Action.Back);
                    yield return null;
                    yield return ActFor(Action.Lan);
                    peer=new LanSession();
                    var host=asGuest ? peer : lan;
                    var guest=asGuest ? lan : peer;
                    if (asGuest) host.Host(field.SelectedDistrict,field.Setup);
                    else field.Act(Action.LanHost);
                    Require(host.Hosting && host.Lobby ? null : $"{name}: no lobby, {host.Stage} / {host.Status}");
                    guest.Join("127.0.0.1");
                    field.StartCoroutine(Answer(peer));
                    double end=Time.realtimeSinceStartupAsDouble+40;
                    while ((!host.Seats[1].Connected || guest.Stage!=LanStage.Ready) && Time.realtimeSinceStartupAsDouble<end)
                        yield return null;
                    Require(host.Seats[1].Connected && guest.Stage==LanStage.Ready && guest.LocalSeat==1 &&
                        !host.Seats[1].Ready && !guest.Seats[1].Ready && host.StartBlocker!=null ?
                        null : $"{name}: expected a waiting guest, host {host.Status}, guest {guest.Status}");
                }
                IEnumerator Ready()
                {
                    if (!views) yield return Lobby(false);
                    peer.SetReady(true);
                    double end=Time.realtimeSinceStartupAsDouble+40;
                    while (!field.Lan.Seats[1].Ready && Time.realtimeSinceStartupAsDouble<end) yield return null;
                    Require(field.Lan.Seats[1].Ready && field.Lan.StartBlocker==null ? null : name+": guest did not ready up");
                }
                // The goal of Town Control goes by the number of armies. The chosen length stays lit.
                Func<IEnumerator> Armies(int count) => () => Arranged(count);
                IEnumerator Arranged(int count)
                {
                    if (count==2) yield return Lobby(false);
                    field.Act(Action.ChangeMode,(int)BattleMode.TownControl);
                    yield return ActFor(Action.LanTeams,count,20);
                    var rules=field.Lan.Rules;
                    Require(rules.TeamCount==count && rules.Mode==BattleMode.TownControl ? null : $"{name}: {rules.TeamCount} armies in {rules.Mode} instead of {count}");
                    Debug.Log($"VIEW {name}: Town Control with {count} armies goes to {rules.TownTarget}");
                }
                if (views)
                {
                    yield return Steps(name,corner,("LobbyWaiting",()=>Lobby(false)),("Lobby",Ready),("Guest",()=>Lobby(true)));
                    yield return Steps(name,corner,("Armies2",Armies(2)),("Armies3",Armies(3)),("Armies4",Armies(4)));
                }
                else yield return Steps(name,corner,("Lobby",Ready));
                peer=null;
                yield return null;
                // A battle left after twelve minutes: its pause, and the title that offers it again.
                field.KeepBattles(System.IO.Path.Combine(Application.temporaryCachePath,"TitlesBattle.silt"));
                yield return Open((Action.Setup,0),(Action.District,(int)District.Foundry))();
                yield return Arrive(name,Panel.Field,Action.Deploy);
                yield return null;
                game.EnableDuel();
                for (int i=1;i<=12*60*Production.TicksPerSecond;i++) { game.Tick(); if (i%600==0) yield return null; }
                yield return Steps(name,corner,("Kept",Open((Action.Menu,0))));
                yield return Arrive(name,Panel.Main,Action.Main);
                Require(field.OpenBattle?.Minute>=12 ? null : name+": the battle wasn't kept");
                yield return Steps(name,corner,("Continue",Open()),("SetupOpen",Open((Action.Setup,0))));
            }

            IEnumerator Still() { yield return null; }

            IEnumerator StartBarView(BattleMode mode,int seconds)
            {
                field.Restart(new MatchRules(mode,minutes:20,versus:true));
                yield return null;
                game.AdvanceSeconds(seconds);
                if (!field.Paused) field.Act(Action.Pause);
            }

            // The bar at the top in all four kinds of battle, with the time of day and no count of the time played. In Holdout once more
            // with the carrier stranded, after its crew has reported it.
            IEnumerator Bars(string name)
            {
                var kept=(field.Prefs.Clock.Selected,field.Prefs.Lighting.Selected);
                field.Prefs.Clock.Choose(0);
                field.Prefs.Lighting.Choose(3);
                Require(field.Prefs.Lighting.Value==VideoSettings.Cycle ? null : name+": no day cycle");
                foreach (var mode in (BattleMode[])Enum.GetValues(typeof(BattleMode)))
                {
                    // The two modes without an end show the time played instead, past ten minutes.
                    bool open=mode is BattleMode.Conquest or BattleMode.TownControl;
                    field.Prefs.Clock.Choose(open ? 1 : 0);
                    yield return StartBarView(mode,open ? 605 : 75);
                    var game=field.Game;
                    yield return Steps(name,new Vector2(.5f,.55f),(mode.ToString(),Still));
                    if (mode!=BattleMode.Holdout) continue;
                    game.StageLastEvacuation();
                    var truck=game.Groups[game.EvacuationTruck];
                    var crew=game.Sections(1)[truck.Id];
                    field.Act(Action.Group,truck.Id);
                    yield return Steps(name,new Vector2(.5f,.55f),("HoldoutCarrier",Still));
                    crew.Leader.Crew.Disabled=true;
                    game.Headquarters.Receive(new RollCall(crew,game.Ticks+1),game.Ticks+1);
                    yield return Steps(name,new Vector2(.5f,.55f),("HoldoutStranded",Still));
                }
                field.Prefs.Clock.Choose(kept.Item1);
                field.Prefs.Lighting.Choose(kept.Item2);
            }

            // The streets by which a town is left in Breakthrough: on the map drawn in around it, and in the field with the same layer.
            IEnumerator Gate(string name)
            {
                yield return StartBarView(BattleMode.Breakthrough,75);
                var gate=game.EastGate.Center;
                IEnumerator Whole()
                {
                    if (hud.Pinned==MapLayer.Control) field.Act(Action.PinLayer,(int)MapLayer.Control);
                    yield return ActFor(Action.MapLayer,(int)MapLayer.Control);
                }
                IEnumerator Near() { hud.ShowDistrict(gate,300); yield return null; }
                IEnumerator Ground()
                {
                    field.Act(Action.PinLayer,(int)MapLayer.Control);
                    if (hud.ExpandedMap) field.Act(Action.Chart);
                    yield return Settle(gate,170);
                }
                yield return Steps(name,new Vector2(.5f,.55f),("Map",Whole),("MapNear",Near),("Field",Ground));
            }

            IEnumerator Report(District map)
            {
                const int beat=Production.TicksPerSecond;
                var wish=(Value("-match") ?? "Foundry,1").Split(',');
                var seeds=wish[1].Split('-').Select(int.Parse).ToArray();
                var armies=wish.Skip(2).Where(w => Enum.IsDefined(typeof(Faction),w)).Select(w => Enum.Parse<Faction>(w)).ToList();
                if (armies.Count==0) armies.AddRange(new[]{Faction.Union,Faction.Frontier});
                var mode=wish.Length>2 && Enum.TryParse(wish[^1],out BattleMode asked) ? asked : BattleMode.TownControl;
                bool pairs=wish.Contains("Pairs");
                for (int seed=seeds[0];seed<=seeds[^1];seed++)
                {
                    string name=$"Report{map}{(mode==BattleMode.TownControl ? "" : mode)}{(pairs ? "Pairs" : "")}{seed}";
                    FieldGame.ReplaySeed=seed;
                    field.Restart(new MatchRules(mode,versus:true,teamCount:armies.Count,aiMask:(1<<armies.Count)-2,alderFaction:armies[0],thornFaction:armies[1],
                        birchFaction:armies.ElementAtOrDefault(2),flintFaction:armies.ElementAtOrDefault(3),pairs:pairs));
                    FieldGame.ReplaySeed=null;
                    var game=field.Game;
                    // One of the computers sits in the player's seat, so the field shows what a player of that army has seen.
                    game.EnableDuel();
                    if (!field.Paused) field.Act(Action.Pause);
                    var record=new MatchRecord(game);
                    lens.enabled=false;
                    while (game.Winner==0 && game.Ticks<80*60*beat)
                    {
                        game.Tick();
                        record.Watch();
                        if (game.Ticks%(5*beat)==0) yield return null;
                    }
                    lens.enabled=true;
                    Require(game.Winner!=0 ? null : name+": nobody won within eighty minutes");
                    yield return Frames(4);
                    Require(field.Menu==Panel.Report ? null : name+": no report after the battle");
                    var ours=game.Groups.Where(g => g.Ready).Select(g => g.Position).ToArray();
                    var crowd=ours.OrderByDescending(at => ours.Count(q => (q-at).sqrMagnitude<45*45)).FirstOrDefault();
                    Debug.Log($"VIEW {name}: {string.Join(" against ",armies)}: {game.Winner} won after {game.Ticks/(60f*beat):F1} min with {string.Join(" to ",game.Armies.Select(a => game.Score(a.Side)))}, "+
                        $"most of our units at {crowd.x:F0} {crowd.y:F0}, the camp in {game.Map.Layout.towns[field.Report.Town].name}; "+
                        record.Save($"Match{map}{string.Concat(armies)}{seed}Whole",seed));
                    yield return Steps(name,corner,("",Still));
                    // One key further on at every size, so both plain buttons are seen with the focus.
                    if (Flag("-menu-views")) yield return Steps(name,corner,("Keys",()=>PressKey(UnityEngine.InputSystem.Key.LeftArrow)));
                    int turn=field.Report.Turn, last=field.Report.Handovers.Count-1;
                    if (turn<0) continue;
                    if (Flag("-film")) yield return Return(name+"Turn",turn);
                    else yield return Steps(name,new Vector2(.62f,.04f),("Turn",Past(turn)),("Last",Past(last)));
                }

                // Over the place of a handover, at the moment it happened.
                Func<IEnumerator> Past(int which)
                {
                    return Go;
                    IEnumerator Go()
                    {
                        field.Act(Action.Back);
                        for (int i=0;i<600 && field.Review!=null;i++) { yield return ActFor(Action.Block); }
                        field.Act(Action.Review,which);
                        for (int i=0;i<600 && !field.Reviewing;i++) { yield return ActFor(Action.Block); }
                        Require(field.Reviewing ? null : $"{map}: the lens never came to handover {which}");
                        field.Act(Action.Moment,field.Report.Handovers[which].Tick);
                    }
                }

                // The way there, the minutes around it and the way back, as the player sees them.
                IEnumerator Return(string name,int which)
                {
                    var (w,h)=sizes[0];
                    var picture=BeginCapture(w,h);
                    Point(new Vector2(w*.62f,h*.04f));
                    using var film=DetailFilm.Open(name,picture);
                    Require(film==null ? name+": a clip needs -capture-detail" : null);
                    Time.captureFramerate=30;
                    IEnumerator Roll(Func<bool> over,int patience=900)
                    {
                        for (int i=0;i<patience && !over();i++) { yield return null; yield return film.Record(true); }
                    }
                    yield return Roll(() => false,30);
                    field.Act(Action.Review,which);
                    yield return Roll(() => field.Reviewing && !field.Review.Playing);
                    yield return Roll(() => false,30);
                    field.Act(Action.Back);
                    yield return Roll(() => field.Review==null);
                    yield return Roll(() => false,30);
                    Require(field.Review==null ? null : name+": the lens never came back to the camp");
                    EndCapture(picture);
                }
            }

            // Open ground between the panels, away from houses, units and towns: the pointer opens nothing and calls up no hint there.
            Vector2 Idle(int w,int h)
            {
                var game=field.Game;
                var look=lens.transform.forward;
                var taken=game.Teams(1).Concat(game.Teams(-1)).SelectMany(s => s.People).Select(p => p.Position)
                    .Concat(game.Sites.Select(b => b.Position)).Concat(game.Rival.Sites.Select(b => b.Position)).Concat(game.Towns.Select(t => t.Center)).ToArray();
                float clear=Mathf.Max(5,rig.Span*.05f);
                for (int row=0;row<14;row++)
                for (int column=0;column<16;column++)
                {
                    var goal=new Vector2(w*(.44f+column*.02f),h*(.06f+row*.04f));
                    var ray=lens.ScreenPointToRay(goal);
                    var at=(ray.origin+ray.direction*(ray.origin.y/-ray.direction.y)).Ground();
                    if (!game.Map.Size.Inside(at,20)) continue;
                    var end=at.World(game.Map.Elevation(at)+.5f);
                    if (taken.Any(q => (q-at).sqrMagnitude<clear*clear) || FieldGame.StructureUnder(game.Map,new Ray(end-look*140,look),end,out _)!=null) continue;
                    var p=lens.WorldToScreenPoint(end);
                    if (p.x>w*.43f && p.x<w*.76f && p.y>h*.04f && p.y<h*.8f && hud.Hit(p,out _).action==Action.Ground) return p;
                }
                return new Vector2(w*.6f,h*.05f);
            }

            // The company on the left of the picture, the enemy upper right, forty to sixty metres apart in the middle of the town.
            // Beside a squad under fire, out past the height where the signs of the units become counters, and in again over a house near it.
            IEnumerator Film(string name)
            {
                var game=field.Game;
                var squad=game.Teams(1).Where(s => s.Stats.Human && s.Riding==null && s.People.Any(p => p.Mobile))
                    .OrderByDescending(s => s.People.Count(p => p.Mobile && p.UnderFire(game.Ticks))).First();
                var from=squad.Position;
                var house=game.Structures.Where(b => !b.Collapsed && b.Capacity>0).OrderBy(b => (b.Center-from).sqrMagnitude).First();
                var picture=BeginCapture(1512,982);
                yield return Choose(game.Groups[squad.Id]);
                yield return Settle(from,42);
                // Second of the film and height of the picture in metres. In between every picture takes the same step on the screen.
                var stops=new (float at,float span)[]{(0,42),(6,42),(12,230),(15,230),(21,42),(25,42)};
                const int second=Production.TicksPerSecond;
                int last=(int)stops[^1].at*second,every=second/int.Parse(Value("-rate") ?? $"{second}");
                using var pace=new FilmPace(second);
                field.Act(Action.Pause);
                for (int i=0;i<last;i++)
                {
                    float at=i/(float)second;
                    int k=stops.Length-2;
                    while (stops[k].at>at) --k;
                    var (a,b)=(stops[k],stops[k+1]);
                    yield return FrameFor(Vector2.Lerp(from,house.Center,Mathf.InverseLerp(stops[2].at,stops[3].at,at)),a.span*Mathf.Pow(b.span/a.span,(at-a.at)/(b.at-a.at)),1);
                    if (i%every!=0) continue;
                    yield return SavePosed($"{name}Film{i:0000}",picture,true);
                }
                field.Act(Action.Pause);
                Debug.Log($"VIEW {name}: {last/every} pictures from {squad.Stats.Name} at {from}, in over {house.Name}, {squad.People.Count(p => p.Mobile)} of {squad.People.Length} still able to move");
                EndCapture(picture);
            }

            // Wait for a volley to be visible. Count after each drawn frame, pause on the last and let the view catch up.
            IEnumerator Volley(int limit,int after,int rounds,Section wounded=null)
            {
                var game=field.Game;
                field.Act(Action.Pause);
                using (new FilmPace())
                {
                    shots=0;
                    for (int i=0;i<limit && !(i>after && shots>=rounds);i++)
                    {
                        if (i==70 && wounded!=null)
                            foreach (var p in wounded.People.Where(p => p.Mobile).Skip(3).Take(2)) p.Wound(false,game.Ticks);
                        yield return null;
                        shots=game.Shots.Count(s => s.Seen && game.Ticks-s.Tick<=1);
                    }
                    field.Act(Action.Pause);
                }
                yield return null;
            }

            IEnumerator Fight(string name,float? boardHour=null)
            {
                var game=Stage();
                bool city=game.Map.Layout.Id==District.Foundry;
                const float span=56;
                var town=game.Towns[2].Center;
                yield return FrameFor(town,span,3);
                var look=lens.transform.forward;
                bool Hidden(Vector2 at)
                {
                    var end=at.World(game.Map.Elevation(at)+1);
                    return FieldGame.StructureUnder(game.Map,new Ray(end-look*140,look),end,out _)!=null;
                }
                Vector2 Bare(Vector2 near,float room)
                {
                    for (int k=0;k<22;k++)
                    {
                        var at=near+new Vector2(Mathf.Cos(k*2.4f),Mathf.Sin(k*2.4f))*(1.4f*Mathf.Sqrt(k));
                        if (game.Map.Size.Inside(at,20) && game.Map.ClearPlot(at,room) && !Hidden(at)) return at;
                    }
                    return new Vector2(float.NaN,0);
                }
                // Along and across the line of the fight: three squads, the armour, then the enemy's three.
                var posts=new[]{(-15f,0f,2.5f),(-11f,17f,2.5f),(-17f,-15f,2.5f),(-28f,5f,4.5f),(25f,4f,2.5f),(29f,19f,2.5f),(26f,-14f,2.5f)};
                (float score,Vector2 at,Vector2 axis,Vector2[] spots,Structure house) best=(float.NegativeInfinity,default,default,null,null);
                for (int z=-60;z<=60;z+=5)
                for (int x=-60;x<=60;x+=5)
                foreach (float slant in new[]{10f,28f,46f})
                {
                    var at=town+new Vector2(x,z);
                    var axis=(rig.Right*Mathf.Cos(slant*Mathf.Deg2Rad)+rig.North*Mathf.Sin(slant*Mathf.Deg2Rad)).normalized;
                    var across=Vector2.Perpendicular(axis);
                    var spots=posts.Select(p => Bare(at+axis*p.Item1+across*p.Item2,p.Item3)).ToArray();
                    if (spots.Any(q => float.IsNaN(q.x))) continue;
                    int clear=0,seen=0,towards=0;
                    for (int e=4;e<7;e++)
                    {
                        int eyes=0;
                        for (int o=0;o<3;o++) if (game.Map.ClearView(spots[o],1.4f,spots[e],1.2f)) { ++eyes; if (o==0) ++towards; }
                        clear+=eyes;
                        if (eyes>0) ++seen;
                    }
                    if (seen<3 || !city && towards==0) continue;
                    Structure house=null;
                    if (city)
                    {
                        house=game.Structures.Where(b => !b.Collapsed && !b.Tower && b.Service==null && b.Capacity>=5 && b.HasPort(0) &&
                            (b.Center-spots[0]).sqrMagnitude<16*16).OrderBy(b => (b.Center-spots[0]).sqrMagnitude).FirstOrDefault();
                        if (house==null) continue;
                    }
                    float score=clear*2+Mathf.Min(14,game.Structures.Count(b => (b.Center-at).sqrMagnitude<44*44))-new Vector2(x,z).magnitude*.06f;
                    if (score>best.score) best=(score,at,axis,spots,house);
                }
                Require(best.spots!=null ? null : name+" found no ground for both sides");
                var facing=best.axis;
                var side=Vector2.Perpendicular(facing);
                Section Stand(int force,Role role,int post)
                {
                    var team=Place(force,role,best.spots[post]);
                    team.ReplayFace(facing*force);
                    return team;
                }
                var first=Stand(1,Role.Line,0);
                var second=Stand(1,Role.Line,1);
                Stand(1,Role.Guard,2);
                var armour=Stand(1,city || boardHour.HasValue ? Role.Tank : Role.IFV,3);
                game.Tick();
                var group=game.Groups[first.Id];
                if (city) Require(game.Garrison(group,best.house) ? null : name+": no squad could hold "+best.house.Name);
                else
                {
                    var wall=best.spots[0]+facing*2.4f;
                    game.Map.Fence(Works.Sandbags,wall-side*6,wall+side*6);
                    Require(game.Move(group,wall-facing) ? null : name+": the wall was refused");
                }
                for (int i=0;i<45*Production.TicksPerSecond && (i<80 || (city ? best.house.Inside<4 : first.People.Any(p => p.Walking)));i++) game.Tick();
                Stand(-1,Role.Line,4);
                Stand(-1,Role.Line,5);
                Stand(-1,Role.AntiArmor,6);
                foreach (var (along,off) in new[]{(4f,9f),(9f,-6f)})
                    game.Map.AddSmoke((best.at+facing*along+side*off).World(0),game.Ticks+20,1);
                yield return Settle(best.at,span);
                yield return Volley(20*30,150,3,first);
                Debug.Log($"VIEW {name}: around {best.at}, {shots} rounds in the air, {game.Teams(-1).Count} enemy units, first squad in {(city ? best.house.Name : "the open behind a wall")}");
                if (boardHour is float hour)
                {
                    yield return Board(name,best.at,hour,armour,first,second);
                    yield break;
                }
                Vector2 Wall()
                {
                    var at=new[]{side*16,side*-16,facing*14,facing*-10}.Select(off => Bare(best.spots[0]+off,6)).First(q => !float.IsNaN(q.x));
                    var line=at+facing*2.4f;
                    game.Map.Fence(Works.Sandbags,line-side*6,line+side*6);
                    return line-facing*1.3f;
                }
                yield return Plate(name,first,cover:city ? null : Wall);
            }

            // DesertHud and CityHud: the battle screen at five instants of that fight, at noon and at night. Nobody selected (Rest), the squad
            // that takes most fire with its call and its alert (Fire), the tank (Tank), the recruiting page (Recruit), and the squad from 90 m (Wide).
            IEnumerator Board(string name,Vector2 middle,float hour,Section tank,params Section[] squads)
            {
                var game=field.Game;
                field.SetPhase(hour);
                int Hit(Section team) => team.People.Count(p => p.Mobile && p.UnderFire(game.Ticks));
                var squad=squads.OrderByDescending(Hit).First();
                Debug.Log($"VIEW {name}: {squad.Stats.Name} {squad.Call} has {Hit(squad)} men under fire, tank {tank.Call}");
                Func<IEnumerator> Look(Vector2 at,float span,Section chosen,Action? open=null) => () => Show(at,span,chosen,open);
                IEnumerator Show(Vector2 at,float span,Section chosen,Action? open=null)
                {
                    field.Voices.Film=null;
                    if (hud.OrdersOpen) field.Act(Action.Back);
                    field.Selection.Clear();
                    yield return null;
                    Require(hud.OrdersOpen ? name+": Back left the page open" : null);
                    if (chosen!=null) field.Act(Action.Group,chosen.Id);
                    yield return Settle(at,span);
                    if (open is Action page) field.Act(page);
                    yield return null;
                    Require(chosen!=null && field.First?.Id!=chosen.Id ? $"{name}: {chosen.Call} was not selected" :
                        open!=null && !hud.OrdersOpen ? $"{name}: {open} opened nothing" : null);
                    yield return PointFor(Idle(lens.pixelWidth,lens.pixelHeight));
                }
                IEnumerator Fire()
                {
                    yield return Show(squad.Position,42,squad);
                    field.Voices.Film=new SquadVoices.Turn { Speaker=squad.Call,Heading=squad.Call,
                        Caption="Contact, infantry. North east. About a hundred metres.",Priority=3 };
                    // An alert stands for its reading time by the clock on the wall, and a large picture takes longer here.
                    game.Groups[squad.Id].IncomingAt=game.Ticks-200;
                    game.OwnDesk.Incoming(squad,game.Ticks);
                    yield return null;
                }
                yield return Steps(name,new Vector2(.62f,.7f),("Rest",Look(middle,42,null)),("Fire",Fire),("Tank",Look(tank.Position,42,tank)),
                    ("Recruit",Look(middle,42,null,Action.Recruit)),("Wide",Look(middle,90,squad)));
                field.Voices.Film=null;
            }

            // Six men hold a house with a terrace while an enemy squad fires at it. The other way round for the attack: the enemy holds
            // the house, one squad goes for its door and the gunners cover it.
            IEnumerator House(string name,bool assault)
            {
                panels=false;
                var game=Stage();
                // A tower would stand in front of the men at its door.
                var (house,street,views)=Approach(b => b.CanAdapt && b.RoofAccess && !(assault && b.Tower));
                Section Stand(int side,Role role,Vector2 at,Vector2 towards)
                {
                    var team=Place(side,role,at);
                    team.ReplayFace((towards-at).normalized);
                    team.NextReport=1;
                    // Its commander leaves a busy squad where it is.
                    game.Desk(side).Units[team.Id].Busy=side<0 && assault;
                    return team;
                }
                var garrison=Stand(assault ? -1 : 1,Role.Line,house.Door+(house.Door-house.Center).normalized*4,house.Center);
                game.ReplayHold(garrison,house);
                game.AdvanceUntil(60*Production.TicksPerSecond,()=>!garrison.People.Any(p => p.Mobile && !p.AtPost));
                int posts=garrison.People.Count(p => p.AtPost);
                Require(posts>0 ? null : name+": nobody reached a post in "+house.Name);
                var chosen=garrison;
                yield return Settle(Vector2.Lerp(house.Center,street,assault ? .4f : .2f),42);
                Group order=null;
                if (assault)
                {
                    // The occupants hold their fire until the squad stands beside the door, or it rarely gets there.
                    garrison.DirectFire(game.Ticks,hold:true);
                    chosen=Stand(1,Role.Line,Vector2.Lerp(house.Door,street,.7f),house.Center);
                    var cover=Stand(1,Role.Guard,views[0],house.Center);
                    order=game.Groups[chosen.Id];
                    Require(game.Garrison(order,house) ? null : name+": the attack was refused");
                    Require(game.SuppressAreaOrder(game.Groups[cover.Id],house.Center,true));
                    // They wait for the covering fire and go in as they arrive, so count everybody who has got there.
                    var arrived=new HashSet<int>();
                    int limit=game.Ticks+150*Production.TicksPerSecond,began=game.Ticks;
                    while (game.Ticks<limit && arrived.Count<4)
                    {
                        game.Tick();
                        foreach (var p in chosen.People) if (p.Mobile && (p.Inside || house.BesideDoor(p.Position))) arrived.Add(p.Slot);
                    }
                    Debug.Log($"PLATES {name}: {arrived.Count} at the door of {house.Name} after {(game.Ticks-began)*Skirmish.Step:F0} s");
                    Require(arrived.Count>=4 ? null : $"{name}: only {arrived.Count} reached the door of {house.Name}");
                    garrison.DirectFire(game.Ticks);
                }
                else Stand(-1,Role.Line,views[0],house.Center);
                yield return Volley(assault ? 60 : 12*30,assault ? 15 : 120,2);
                Debug.Log($"VIEW {name}: {house.Name} ({house.Model}) at {house.Center}, {posts} of {garrison.People.Length} at their posts, {house.Inside} inside now, "+
                    $"{shots} rounds in the air, {(assault ? $"fight at the door {order.Entry.Active}, card says {order.Activity}" : "enemy at "+views[0])}");
                yield return Plate(name,chosen,house);
            }

            IEnumerator Home(string name)
            {
                var game=field.Game;
                FirstDeliveries();
                game.Company.Supplies+=900;
                foreach (var type in new[]{Works.Bunkhouse,Works.Clinic,Works.Depot})
                    Require(game.Prebuild(type)!=null ? null : $"{name}: no room for the {type}");
                if (!field.Paused) field.Act(Action.Pause);
                field.SetPhase(light);
                var sites=game.Company.Sites.Select(s => s.Position).ToArray();
                var middle=sites.Aggregate(Vector2.zero,(sum,q) => sum+q)/sites.Length;
                Section squad=null;
                // Clear of the lane and the bays of the supply trucks, or the picture shows a blocked convoy.
                foreach (var (role,off) in new[]{(Role.Line,new Vector2(-9,-12)),(Role.Tank,new Vector2(-21,-6)),(Role.Hauler,new Vector2(-15,17)),
                    (Role.Mole,new Vector2(-18,6)),(Role.Medic,new Vector2(12,10))})
                {
                    var spot=Clear(game.Map,middle+rig.Right*off.x+rig.North*off.y,q => game.Map.ClearPlot(q,4) && game.Company.Sites.All(s => (s.Position-q).sqrMagnitude>9*9) &&
                        game.Teams(1).All(t => (t.Position-q).sqrMagnitude>7*7));
                    var team=Place(1,role,spot);
                    team.ReplayFace((rig.Right-rig.North*.5f).normalized);
                    if (role==Role.Line) squad=team;
                    game.Tick();
                }
                game.AdvanceSeconds(6);
                float reach=sites.Max(q => Mathf.Max(Mathf.Abs(Vector2.Dot(q-middle,rig.Right))/1.5f,Mathf.Abs(Vector2.Dot(q-middle,rig.North))));
                yield return Settle(middle,Mathf.Clamp(reach*2+16,46,64));
                Debug.Log($"VIEW {name}: {sites.Length} buildings around {middle}, span {rig.Span:F0} m");
                yield return Plate(name,squad);
            }

            // Two commanders fight with full purses.
            void Duel()
            {
                game.EnableDuel();
                foreach (var f in new[]{game.Company,game.Rival}) { f.Supplies+=1600; f.Personnel+=70; }
                for (int i=0;i<5*60*Production.TicksPerSecond;i++) game.Tick();
            }

            // The enemy's nearest town falls. His men in it are gone and four squads stand in its quarters, each two seconds after
            // the one before, so its quarters fall empty and then change hands in that order. The seconds in between are left out.
            IEnumerator Taken(string name)
            {
                const int beat=2;
                var game=field.Game;
                Duel();
                var town=game.Towns.Where(t => t.Owner==game.Rival.Side).OrderBy(t => (t.Center-game.Company.Yard).sqrMagnitude).FirstOrDefault()
                    ?? game.Towns[^2];
                var turn=Enumerable.Range(0,Town.BlockCount).OrderBy(i => (town.BlockCenter(i)-game.Company.Yard).sqrMagnitude).ToArray();
                void Leave(int side)
                {
                    foreach (var s in game.Teams(side))
                        if ((s.Position-town.Center).sqrMagnitude<170*170) foreach (var p in s.People) p.Health=Condition.Dead;
                }
                void Post(int side,int block)
                {
                    var squad=Place(side,Role.Line,town.BlockCenter(block));
                    // It stays where it stands, whatever the commander has in mind.
                    if (side==game.Viewer) game.Groups[squad.Id].Busy=true;
                }
                void Run(float seconds) { for (int i=0;i<seconds*Production.TicksPerSecond;i++) game.Tick(); }
                Leave(1);
                Leave(-1);
                foreach (int block in turn) Post(-1,block);
                for (int i=0;i<2*Town.Seconds+5 && turn.Any(block => town.Block(block).Owner!=-1);i++) Run(1);
                Require(turn.All(block => town.Block(block).Owner==-1) ? null : name+": the enemy never held all of "+town.Name);
                Leave(-1);
                foreach (int block in turn) { Post(1,block); Run(beat); }
                int first=turn[0],last=turn[^1];
                for (int i=0;i<Town.Seconds && town.Block(first).PhaseLeft>9;i++) Run(1);
                Debug.Log($"VIEW {name}: {town.Name} at {town.Center}, blocks {string.Join(" ",turn.Select(b => $"{b}:{town.Block(b).Owner}/{town.Block(b).Claimant}/{town.Block(b).Claim}"))}, {game.Seconds:F0} s into the match");

                var (w,h)=sizes[0];
                var picture=BeginCapture(w,h);
                bool corner=Flag("-corner"), streets=Flag("-field"), map=!corner && !streets, brief=Flag("-brief");
                using var film=DetailFilm.Open(name+(corner ? "Corner" : streets ? "Field" : "Map"),picture);
                Require(film==null ? name+": a clip needs -capture-detail" : null);
                field.SetPhase(light);
                if (field.Paused) field.Act(Action.Pause);
                rig.Frame(town.Center,150);
                Point(Idle(w,h));
                if (map) field.Act(Action.Chart);
                int layers=lens.cullingMask;
                // Nothing of the streets shows behind the open map, and drawing them takes minutes a second without a graphics card.
                if (!streets) lens.cullingMask=0;
                Time.captureFramerate=30;
                // The minutes above passed without a picture. The front takes its place first.
                yield return Frames(90);
                Vector2 away=new(-40,h*.5f), over=map ? hud.ChartPixel(town.Center-new Vector2(70,95)) : Idle(w,h);
                int frames=0;
                IEnumerator Roll(float seconds,float wheel=0,Func<bool> until=null,Vector2 pull=default)
                {
                    var from=over;
                    for (int i=1;i<=seconds*30 && until?.Invoke()!=true;i++)
                    {
                        over=from+pull*Mathf.SmoothStep(0,1,i/(seconds*30));
                        yield return PointFor(over,rig.ReverseWheel ? -wheel : wheel,middle:pull!=default);
                        if (brief && town.Block(last).Owner!=1 && !(town.Block(last).Claimant==1 && town.Block(last).PhaseLeft<=2)) continue;
                        yield return film.Record(true);
                        ++frames;
                    }
                }
                if (map)
                {
                    // In with the wheel, then the town is pulled to the middle and the pointer leaves the window, so nothing covers it.
                    yield return Roll(1);
                    yield return Roll(1.4f,.12f);
                    yield return Roll(.3f);
                    yield return Roll(1,pull:new Vector2(w,h)*.5f-hud.ChartPixel(town.Center));
                    over=away;
                    Require(hud.ZoomedDistrict ? null : name+": the map closed on the way in");
                }
                yield return Roll(30,until: () => town.Block(last).Owner!=-1);
                yield return Roll(2.6f);
                for (int i=0;i<Town.Seconds && town.Block(first).PhaseLeft>2;i++) Run(1);
                Debug.Log($"VIEW {name}: cut at frame {frames}, blocks {string.Join(" ",turn.Select(b => $"{b}:{town.Block(b).Owner}/{town.Block(b).Claimant}/{town.Block(b).Claim}"))}");
                yield return Roll(30,until: () => town.Block(last).Owner==1);
                yield return Roll(3);
                if (map && !brief)
                {
                    over=hud.ChartPixel(town.Center-new Vector2(70,95));
                    yield return Roll(1.4f,-.13f);
                    over=away;
                    yield return Roll(1.6f);
                }
                Debug.Log($"VIEW {name}: {frames} frames, {town.Name} belongs to {town.Owner}");
                if (map) field.Act(Action.Chart);
                lens.cullingMask=layers;
                EndCapture(picture);
            }

            // What the company still lacks after nine minutes joins it near its own towns.
            IEnumerator War(string name)
            {
                var game=field.Game;
                Duel();
                var held=game.Towns.Where(t => t.Owner==1).Select(t => t.Center).DefaultIfEmpty(game.Company.Yard).ToArray();
                int added=0;
                foreach (var role in new[]{Role.Tank,Role.IFV,Role.Himars,Role.Drone,Role.Medic,Role.AntiArmor,Role.Mortar,Role.Sniper,Role.Engineer,Role.Warden,Role.AFV,Role.Badger})
                {
                    var own=game.Teams(1).Where(s => s.People.Any(p => p.Mobile)).ToArray();
                    if (own.Length>=17 && own.Select(s => s.Role).Distinct().Count()>=10) break;
                    if (own.Any(s => s.Role==role) || !game.Company.Offers(role)) continue;
                    var near=held[added%held.Length]+new Vector2(Mathf.Cos(added*2.4f),Mathf.Sin(added*2.4f))*34;
                    // Where it could have driven or walked to, not on top of a rock.
                    var spot=Clear(game.Map,near,q => game.Map.ClearPlot(q,5) &&
                        game.Map.Routes.NearestReachable(game.Company.Yard,q,Travel.Wheel,out var reached,4) && (reached-q).sqrMagnitude<9);
                    Place(1,role,spot);
                    ++added;
                }
                // How long ago the company last saw each enemy unit it still has a report of.
                float[] Reports() => game.Teams(-1).Select(s => s.People.Select(p => game.OwnDesk.Contacts.TryGetValue(p.Key,out var r) ? r.At : -1).Max())
                    .Where(at => at>=0).Select(at => (game.Ticks-at)*Skirmish.Step).OrderBy(age => age).ToArray();
                int Struck() => game.Teams(1).Count(s => s.People.Any(p => p.Mobile && p.UnderFire(game.Ticks)));
                int from=game.Ticks;
                while (game.Winner==0)
                {
                    float minutes=(game.Ticks-from)/(60f*Production.TicksPerSecond);
                    if (minutes>=9) break;
                    var ages=Reports();
                    int kinds=ages.Select(age => age<3 ? 0 : age<12 ? 1 : age<25 ? 2 : 3).Distinct().Count();
                    int want=minutes<4 ? 6 : minutes<7 ? 5 : 4;
                    if (ages.Length>=want && kinds>=(want>4 ? 3 : 2) && Struck()>=(want>5 ? 2 : 1) && game.Inbound.Visible && game.Inbound.OnMap &&
                        game.Teams(1).Count(s => s.People.Any(p => p.Mobile))>=(want>4 ? 14 : 12) &&
                        (!Flag("-struck") || game.OwnGroups.Any(g => g.Ready && g.UnderFire && g.FireFrom!=0))) break;
                    for (int i=0;i<10;i++) game.Tick();
                }
                Require(game.Winner==0 ? null : name+": the match was over too soon");
                if (!field.Paused) field.Act(Action.Pause);
                foreach (var g in game.OwnGroups.Where(g => g.Ready && (g.UnderFire || g.FireFrom!=0)))
                    Debug.Log($"VIEW {name}: {g.Call} at {g.Position}, reported {(game.Ticks-g.ReportedAt)*Skirmish.Step:F1} s ago: fire from "+
                        $"{(g.FireFrom==0 ? "nowhere it knows" : string.Join(" and ",Enumerable.Range(0,8).Where(i => (g.FireFrom>>i&1)!=0).Select(i => new[]{"east","north-east","north","north-west","west","south-west","south","south-east"}[i])))}"+
                        $" (bits {g.FireFrom}), under fire {g.UnderFire}, pinned {g.PinnedDown}, {g.Wounded} wounded");
                field.SetPhase(light);
                var units=game.Teams(1).Where(s => s.People.Any(p => p.Mobile) && s.Riding==null).ToArray();
                // The smallest height that shows ten units of the company, around the unit with the most of them near it.
                var chosen=units.First(s => s.Stats.Human);
                (int count,float span,Vector2 at) best=(0,0,default);
                foreach (float span in new[]{200f,240f,280f,320f})
                {
                    foreach (var s in units)
                    foreach (var t in units)
                    {
                        var at=(s.Position+t.Position)*.5f;
                        int count=units.Count(u => Mathf.Abs(Vector2.Dot(u.Position-at,rig.Right))<span*.8f && Mathf.Abs(Vector2.Dot(u.Position-at,rig.North))<span*.55f);
                        if (count>best.count) best=(count,span,at);
                    }
                    if (best.count>=10) break;
                }
                Debug.Log($"VIEW {name}: {units.Length} units of the company ({added} added) of {units.Select(s => s.Role).Distinct().Count()} kinds, {game.Teams(-1).Count} of the enemy, "+
                    $"score {game.CompanyScore}:{game.RivalScore}, {game.Seconds:F0} s into the match, {Struck()} of the company under fire, reports {string.Join(" ",Reports().Select(age => age.ToString("F0")))} s old, "+
                    $"truck on the map {game.Inbound.Visible && game.Inbound.OnMap}, {best.count} in {best.span:F0} m around {best.at}");
                if (Flag("-film")) { yield return Film(name); yield break; }
                if (Wanted(name))
                {
                    yield return Settle(best.at,best.span);
                    yield return Plate(name,chosen);
                }
                // Every town and both bases fill the first picture. The second is as far as the camera goes.
                var ends=game.Towns.Select(t => t.Center).Append(game.Company.Yard).Append(game.Rival.Yard).ToArray();
                float Along(Vector2 way) => (ends.Max(q => Vector2.Dot(q,way))+ends.Min(q => Vector2.Dot(q,way)))*.5f;
                float Reach(Vector2 way) => ends.Max(q => Vector2.Dot(q,way))-ends.Min(q => Vector2.Dot(q,way));
                var whole=rig.Right*Along(rig.Right)+rig.North*Along(rig.North);
                float slope=Mathf.Sin(lens.transform.eulerAngles.x*Mathf.Deg2Rad);
                string place=game.Map.Layout.Id==District.Foundry ? "City" : "Desert";
                foreach (var (plate,at,span) in new[]{(place+"Whole",whole,Mathf.Max(Reach(rig.North)*slope*1.24f,Reach(rig.Right)*1.24f*9/16)),
                    (place+"Highest",game.Map.Size.Center,rig.Widest)})
                {
                    if (!Wanted(plate)) continue;
                    yield return Settle(at,span);
                    yield return Plate(plate,chosen);
                }
            }
        }

        // What stands where on a picture, in its own pixels from the upper left corner. Enemies carry what the player's side knows.
        static void Places(string name,int wide,int high,Section chosen)
        {
            var desk=game.OwnDesk;
            var sight=new List<VisibleEnemy>();
            game.VisibleEnemies(1,sight);
            string Text(string value) => value==null ? "null" : "\""+value.Replace("\\","/").Replace("\"","'")+"\"";
            string Is(bool yes) => yes ? "true" : "false";
            string Real(float value) => value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);
            string Whose(int side) => side==0 ? "neutral" : side==game.Viewer ? "own" : "enemy";
            Vector2 On(Vector2 at,float up=0)
            {
                var p=lens.WorldToScreenPoint(at.World(game.Map.Elevation(at)+up));
                return new Vector2(p.x,high-p.y);
            }
            string Spot(Vector2 at)
            {
                var p=On(at);
                return $"\"x\": {p.x:F0}, \"y\": {p.y:F0}, \"on_picture\": {Is(p.x>=0 && p.x<=wide && p.y>=0 && p.y<=high)}";
            }
            string Unit(Section s)
            {
                var living=s.People.Where(p => p.Health!=Condition.Dead).ToArray();
                var at=living.Aggregate(Vector2.zero,(sum,p) => sum+p.Position)/living.Length;
                var lead=s.Leader ?? living[0];
                Vector2 from=On(at),ahead=On(at+lead.Facing*3);
                bool own=s.Side==game.Viewer;
                float health=s.Stats.Human ? living.Count(p => p.Mobile)/(float)s.People.Length : 1-Mathf.Clamp01(lead.Injuries/(float)s.Durability);
                var line=$"{{\"name\": {Text(s.Call)}, \"kind\": {Text(s.Stats.OrderName(s.Equipment))}, \"role\": \"{s.Role}\", \"army\": \"{MatchRules.FactionName(s.Equipment)}\", \"side\": \"{Whose(s.Side)}\", "+
                    $"{Spot(at)}, \"head_y\": {On(at,s.Stats.Human ? 1.9f : 3.2f).y:F0}, \"heading_deg\": {Mathf.Repeat(Mathf.Atan2(ahead.x-from.x,from.y-ahead.y)*Mathf.Rad2Deg,360):F0}, "+
                    $"\"health\": {Real(health)}, \"men\": {(s.Stats.Human ? living.Length : s.Stats.PersonnelFor(s.Equipment))}, \"of\": {(s.Stats.Human ? s.People.Length : s.Stats.PersonnelFor(s.Equipment))}, "+
                    $"\"wounded\": {living.Count(p => p.Injuries>0)}, \"cannot_fight\": {living.Count(p => !p.Mobile)}, \"under_fire\": {Is(living.Any(p => p.UnderFire(game.Ticks)))}, "+
                    $"\"moving\": {Is(living.Any(p => p.Walking))}, \"in_building\": {Text(living.FirstOrDefault(p => p.Inside)?.Building?.Name)}";
                if (own)
                {
                    var record=desk.Units.FirstOrDefault(g => g.Id==s.Id);
                    var ammo=record?.ReportedAmmo ?? (0,0);
                    line+=$", \"seen\": true, \"selected\": {Is(s==chosen)}, \"doing\": {Text(record?.Activity)}, \"order_on_its_way\": {Is(record is { Pending:true })}, "+
                        $"\"ammunition\": {(ammo.capacity>0 ? Real(ammo.stock/(float)ammo.capacity) : "null")}, \"report_age_s\": {(record is { ReportedAt:>=0 } ? Real((game.Ticks-record.ReportedAt)*Skirmish.Step) : "null")}";
                }
                else
                {
                    bool seen=s.People.Any(p => sight.Any(v => v.Key==p.Key));
                    Sighting? last=null;
                    foreach (var p in s.People) if (desk.Contacts.TryGetValue(p.Key,out var report) && (last==null || report.At>last.Value.At)) last=report;
                    var place=last is { } r ? On(r.Position) : default;
                    line+=$", \"seen\": {Is(seen)}, \"last_seen_s\": {(seen ? "0" : last is { } old ? Real((game.Ticks-old.At)*Skirmish.Step) : "null")}, "+
                        $"\"reported_x\": {(last==null ? "null" : place.x.ToString("F0"))}, \"reported_y\": {(last==null ? "null" : place.y.ToString("F0"))}";
                }
                return line+$", \"each_man\": [{string.Join(", ",s.People.Where(p => s.Stats.Human && p.Health!=Condition.Dead).Select(p => { var q=On(p.Position); return $"[{q.x:F0}, {q.y:F0}, \"{p.Health}\"]"; }))}]}}";
            }
            string Rows(System.Collections.Generic.IEnumerable<string> rows) => "[\n    "+string.Join(",\n    ",rows)+"\n  ]";
            var units=game.Teams(1).Concat(game.Teams(-1)).Where(s => s.Riding==null && s.People.Any(p => p.Health!=Condition.Dead)).ToArray();
            // The truck from outside, then those that carry stores from base to base.
            var trucks=new List<string>();
            foreach (var army in new[]{game.Company,game.Rival})
            {
                void Truck(string call,string route,string state,Vector2 at,bool onMap) => trucks.Add($"{{\"name\": {Text(call)}, \"route\": {Text(route)}, "+
                    $"\"state\": \"{state}\", \"side\": \"{Whose(army.Side)}\", {Spot(at)}, \"on_map\": {Is(onMap)}}}");
                if (army.Inbound.Visible) Truck("Truck "+army.Inbound.Truck,"from outside to the main base",army.Inbound.State.ToString(),army.Inbound.Position,army.Inbound.OnMap);
                foreach (var site in army.Sites)
                    if (site.Truck is { Supply: { } line } truck) Truck(truck.Call,line.Source.Name+" to "+line.Recipient,line.Status,truck.Position,true);
            }
            var pose=lens.transform.eulerAngles;
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath,"../../"+name+".json"),
                $"{{\n  \"picture\": \"{name}.jpg\", \"width\": {wide}, \"height\": {high}, \"map\": \"{game.Map.Layout.Id}\", \"metres_from_top_to_bottom\": {Real(rig.Span)}, "+
                $"\"camera_looks_down_deg\": {Real(pose.x)}, \"camera_bearing_deg\": {Real(pose.y)}, \"match_time_s\": {Real(game.Seconds)}, \"player_army\": \"{MatchRules.FactionName(game.Company.Faction)}\", "+
                $"\"enemy_army\": \"{MatchRules.FactionName(game.Rival.Faction)}\", \"player_points\": {game.CompanyScore}, \"enemy_points\": {game.RivalScore}, \"supplies\": {game.Supplies:F0}, \"men_in_reserve\": {game.Personnel},\n"+
                $"  \"units\": {Rows(units.Select(Unit))},\n"+
                $"  \"supply_trucks\": {Rows(trucks)},\n"+
                $"  \"towns\": {Rows(game.Towns.Select(t => $"{{\"name\": {Text(t.Name)}, \"owner\": \"{Whose(t.Owner)}\", \"contested\": {Is(t.Contested)}, {Spot(t.Center)}}}"))},\n"+
                $"  \"bases\": {Rows(new[]{game.Company,game.Rival}.SelectMany(f => f.Sites.Select(b => $"{{\"name\": {Text(b.Name)}, \"kind\": {Text(b.Plan.Name)}, \"side\": \"{Whose(f.Side)}\", \"known_to_player\": {Is(b.SeenBy(game.Viewer))}, {Spot(b.Position)}}}")))}\n}}\n");
        }

        // The ground each side holds as the map shows it, every two metres: o own, e enemy, c contested. "places" puts every
        // sixteenth metre of the map on the picture, and "blocks" the four quarters of every town with their holder.
        static void Land(string name,int high)
        {
            const int cell=2,step=16;
            var map=game.Map;
            var edge=new Vector2(map.Width,map.Height)-Vector2.one*.1f;
            string On(Vector2 at)
            {
                at=Vector2.Min(at,edge);
                var p=lens.WorldToScreenPoint(at.World(map.Elevation(at)));
                return FormattableString.Invariant($"[{p.x:F1}, {high-p.y:F1}]");
            }
            var rows=Enumerable.Range(0,map.Height/cell).Select(y => "\""+string.Concat(Enumerable.Range(0,map.Width/cell)
                .Select(x => ".oec"[hud.ZoneAt(new Vector2(x+.5f,y+.5f)*cell)]))+"\"");
            var places=Enumerable.Range(0,map.Height/step+1).Select(y => "["+string.Join(", ",Enumerable.Range(0,map.Width/step+1)
                .Select(x => On(new Vector2(x,y)*step)))+"]");
            var blocks=game.Towns.SelectMany(t => Enumerable.Range(0,Town.BlockCount).Select(i =>
            {
                var known=field.View.Observe(t).Block(i);
                string holder=known==null ? "unknown" : known.Contested ? "contested" : known.Owner==0 ? "neutral" : known.Owner==game.Viewer ? "own" : "enemy";
                return $"{{\"town\": \"{t.Name}\", \"holder\": \"{holder}\", \"outline\": [{string.Join(", ",t.Outline(i).Select(On))}]}}";
            }));
            string All(System.Collections.Generic.IEnumerable<string> lines) => "[\n"+string.Join(",\n",lines)+"\n]";
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath,"../../"+name+".json"),
                $"{{\"cell_m\": {cell}, \"step_m\": {step},\n\"blocks\": {All(blocks)},\n\"places\": {All(places)},\n\"rows\": {All(rows)}}}\n");
        }

        // -check-fire -mounted-guns [-clip]. Real acquisition, bursts and aim on the move.
        static IEnumerator MountedGuns(Role role,Faction faction)
        {
            Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:faction));
            yield return null;
            yield return CleanView();
            var axis=rig.Right;
            var lane=(axis-rig.North*.22f).normalized;
            var forward=(axis-rig.North*.52f).normalized;
            var open=game.OpenField(lane,q=>game.Map.ClearPlot(q+lane*36,6) &&
                game.Map.ClearView(q,2.3f,q+lane*36,1.4f),district:true);
            var team=game.StageCheck(1,role,open);
            var gunner=team.Leader;
            gunner.ReplayFace(forward);
            team.DirectFire(game.Ticks,hold:true);
            var enemy=game.StageCheck(-1,Role.Line,open+lane*36);
            enemy.DirectFire(game.Ticks,hold:true);
            var name=team.Vehicle.Model;
            int prior=game.Ticks,frames=0,rounds=0,tracers=0,moving=0;
            void Frame()
            {
                float progress=Mathf.SmoothStep(0,1,frames/150f);
                rig.Frame(gunner.Position+axis*(.5f+progress)+rig.North*1.6f,
                    Mathf.Lerp(role==Role.Warden && faction==Faction.FreeTowns ? 7.2f : 6.4f,9,progress));
            }
            Frame();
            yield return SaveAfter(6,name+"Ready");
            void Observe()
            {
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick<=prior || shot.Side!=1 || shot.Vehicle!=team.Id) continue;
                    var tip=lens.WorldToViewportPoint(shot.Muzzle);
                    Require(shot.Weapon==Weapon.MountedGun && shot.Charge==null && tip.z>0 &&
                        tip.x>.02f && tip.x<.98f && tip.y>.02f && tip.y<.98f ? null : name+" missing roof gun at "+tip);
                    var mount=field.View.ShotRig(shot);
                    Require(mount!=null ? null : name+" missing visible firing rig");
                    var origin=field.View.LaunchPoint(shot,mount,out var flash);
                    Require(flash==mount.Muzzle && origin==field.View.LaunchPoint(shot) ?
                        null : $"{name} at {shot.Tick}: flash {flash}, barrel {mount.Muzzle}, origin {origin}");
                    if (++rounds==1) Save(name+"Burst");
                    if (FieldEffects.TracerRound(shot)) ++tracers;
                    if (gunner.Velocity.sqrMagnitude>1 && ++moving==1) Save(name+"Rolling");
                }
                prior=game.Ticks;
                if (++frames==18) team.DirectFire(game.Ticks);
                if (frames==62) Require(gunner.Accept(game.Map,open+forward*11,1) ? null : name+" could not pull away");
                Frame();
            }
            field.Act(Action.Pause);
            yield return Recording(name+"Guns",180,Flag("-clip") ? 1 : 0,Observe,afterPose:true);
            field.Act(Action.Pause);
            Debug.Log($"MOUNT {name}: {rounds} shots, {tracers} tracers, {moving} on the move");
            Require(rounds>=5 && tracers>0 && moving>0 && gunner.Ammo+rounds==team.Stats.StoresFor(team.Equipment) ?
                null : name+" failed live fire or ammunition accounting");
        }

        // -check-armour [-army China]. What no other scenario films of the vehicles: each army's cards, a tank
        // taken over, a squad boarding and riding, the first round from every gun on a hull, and a hard turn.
        static IEnumerator Armour()
        {
            var armies=((Faction[])Enum.GetValues(typeof(Faction))).Where(a => Value("-army") is not string only || only==a.ToString()).ToArray();
            Require(armies.Length>0 ? null : "Unknown -army "+Value("-army"));
            foreach (var army in armies)
            {
                Muster(army);
                yield return null;
                yield return ActFor(Action.Tab,3,12);
                Require(hud.HasPanelControl(Action.Buy,(int)Role.Tank) ? null : army+": no tank card");
                Save("Cards"+army);
            }
            Muster(armies[0]);
            yield return null;
            yield return TakenTank();
            foreach (var army in armies)
            foreach (var role in new[]{Role.Tank,Role.IFV,Role.AFV,Role.Warden,Role.Hauler,Role.Ambulance})
            {
                Muster(army);
                yield return null;
                yield return CleanView();
                if (game.Company.Offers(role)) yield return HullFilm(role,army);
            }

            void Muster(Faction army)
            {
                Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:army));
            }
        }

        static IEnumerator TakenTank()
        {
            var open=game.OpenField(rig.Right,district:true);
            var tank=game.StageCheck(-1,Role.Tank,open);
            var squad=game.StageCheck(1,Role.Line,open-rig.Right*12);
            // Nobody walks up to a tank whose crew is still aboard.
            game.AbandonVehicle(tank.Leader);
            game.Company.Supplies=Mathf.Max(game.Company.Supplies,2000);
            game.Company.Personnel=Mathf.Max(game.Company.Personnel,40);
            yield return Settle(open,20);
            field.Act(Action.Pause);
            string refusal=null;
            for (int i=0;i<300;i++)
            {
                yield return null;
                if ((refusal=game.CaptureOrder(game.Groups[squad.Id],tank.Position,true))==null) break;
            }
            Require(refusal==null ? null : "No squad could be sent to the disabled tank: "+refusal);
            Section taken=null;
            for (int i=0;i<3600 && taken==null;i++)
            {
                yield return null;
                refusal=game.Groups[squad.Id].Activity;
                if (i==420) Save("TankSecuring");
                foreach (var s in game.Teams(1)) if (s.Role==Role.Tank && s.EquipmentSide==-1) taken=s;
            }
            Require(taken!=null ? null : $"The squad never took the abandoned tank, says {refusal}");
            yield return ActFor(Action.Group,taken.Id,90);
            Save("TankTaken");
            yield return FrameFor(open,42,60);
            Save("TankTakenField");
            field.Act(Action.Pause);
        }

        static IEnumerator HullFilm(Role role,Faction army)
        {
            var axis=rig.Right;
            var open=game.OpenField(axis,q => game.Map.ClearPlot(q+axis*26,8) && game.Map.ClearView(q,2.3f,q+axis*36,1.4f),district:true);
            var team=game.StageCheck(1,role,open);
            var vehicle=game.Groups[team.Id];
            var hull=team.Leader;
            var start=hull.Facing=hull.PreviousFacing=(axis-rig.North*.5f).normalized;
            // It must outlast every enemy round in the film.
            hull.Injuries=int.MinValue/2;
            team.DirectFire(game.Ticks,hold:true);
            string name=army+team.Vehicle.Build;
            yield return Settle(open,13);
            yield return ActFor(Action.Pause,frames:30);
            Save(name+"Ready");

            if (vehicle.Seats>0)
            {
                var squad=game.StageCheck(1,Role.Line,open-start*9);
                string refusal=game.Board(game.Groups[squad.Id],vehicle);
                bool caught=false;
                int Aboard() => squad.People.Count(p => p.Aboard);
                for (int i=0;refusal==null && i<2400 && Aboard()<squad.People.Length;i++)
                {
                    yield return null;
                    if (caught || Aboard()==0) continue;
                    caught=true;
                    Save(name+"Boarding");
                }
                Debug.Log($"BOARD {name}: {Aboard()} of {squad.People.Length} aboard, {vehicle.Seats} seats{(refusal!=null ? ", refused: "+refusal : "")}");
                Require(refusal!=null || Aboard()==squad.People.Length ? null : name+" left part of the squad behind");
                yield return Frames(45);
                if (refusal==null) Save(name+"Riders");
            }

            var guns=team.Vehicle.Secondary;
            if (role is Role.Tank or Role.IFV or Role.AFV or Role.Warden)
            {
                var foes=new[]{game.StageCheck(-1,Role.Line,open+axis*30-rig.North*5),game.StageCheck(-1,Role.IFV,open+axis*42+rig.North*6)};
                foreach (var foe in foes)
                {
                    foe.DirectFire(game.Ticks,hold:true);
                    foreach (var p in foe.People) p.Injuries=int.MinValue/2;
                }
                var fired=new Dictionary<VehicleMount,int>();
                int prior=game.Ticks;
                void Watch()
                {
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick<=prior || shot.Side!=1 || shot.Vehicle!=team.Id) continue;
                        fired.TryGetValue(shot.Mount,out int rounds);
                        fired[shot.Mount]=rounds+1;
                        if (rounds==0) Save($"{name}Fires{shot.Mount}");
                    }
                    prior=game.Ticks;
                }
                team.DirectFire(game.Ticks);
                yield return Recording(name+"Guns",420,0,Watch,afterPose:true);
                var silent=guns.Select(g => g.Id).Append(VehicleMount.Main).Where(id => !fired.ContainsKey(id)).ToArray();
                Debug.Log($"GUNS {name}: {string.Join(", ",fired.Select(f => $"{f.Key} {f.Value}"))}{(silent.Length>0 ? "; silent: "+string.Join(", ",silent) : "")}");
                Require(fired.Count>0 ? null : name+" never fired");
                team.DirectFire(game.Ticks,hold:true);
            }

            Require(game.Move(vehicle,hull.Position-start*24+Vector2.Perpendicular(start)*9) ? null : name+" refused to turn round");
            float swing=0;
            for (int i=0;i<1200 && swing<45;i++)
            {
                yield return null;
                rig.Center(hull.Position);
                swing=Mathf.Max(swing,Vector2.Angle(start,hull.Facing));
            }
            Save(name+"Turning");
            Debug.Log($"TURN {name}: {swing:F0} degrees");
            Require(swing>=45 ? null : name+" never came round");
            field.Act(Action.Pause);
        }

        static IEnumerator VehicleCheck(Person p,Transform body,bool rival,HandClock clock)
        {
            var role=p.Team.Role;
            var model=p.Team.Stats.ModelFor(rival ? Faction.Frontier : Faction.Union);
            var group=game.Groups[p.Team.Id];
            bool armed=p.Team.Vehicle.Gun!=null;
            bool rack=role==Role.AFT10;
            using var film=DetailFilm.Open("Fleet"+model);
            void Record()
            {
                if (film==null) return;
                var (height,span)=role switch
                {
                    Role.Tank=>(1.85f,4.76f),
                    Role.Hauler=>(1.89f,4.14f), Role.Warden=>(1.45f,2.91f),
                    Role.AFV=>(2.26f,3.89f),
                    Role.IFV=>(1.96f,3.51f), _=>(1.78f,3.18f)
                };
                var focus=body.position+Vector3.up*height;
                if (role==Role.Tank) focus+=lens.transform.right*1.04f;
                film.Frame(focus,span);
            }
            var parts=body.GetComponentsInChildren<Transform>(true);
            Transform Part(string suffix) => parts.Single(t=>t.name==model+"_"+suffix);
            var doors=role==Role.Ambulance
                ? new[]{Part("DoorL"),Part("DoorR"),Part("Step_Detail")} : Array.Empty<Transform>();
            var belts=p.Team.Vehicle.Tracked
                ? new[]{Part("BeltL_Detail"),Part("BeltR_Detail")} : Array.Empty<Transform>();
            var minZ=belts.Select(t=>t.localPosition.z).ToArray();
            var maxZ=(float[])minZ.Clone();
            var turret=parts.SingleOrDefault(t=>t.name.EndsWith("_Turret"));
            var emitter=armed ? Part(rack ? "Tube00" : "Emitter") : null;
            var extended=armed ? emitter.localPosition : Vector3.zero;
            Vector3 muzzle=default,launch=default;
            var debris=parts.Single(t=>t.name.EndsWith("_Debris"));
            var breach=Part("Breach");
            var wheels=parts.Where(t=>t.name.Contains("_Wheel") || t.name.Contains("_Roll")).ToArray();
            var barrel=rack ? emitter.parent : emitter;
            Require(!armed || turret && barrel.parent==Part("Cradle") && barrel.parent.parent==turret
                ? null : $"{role}: disconnected turret");
            Require(!debris.gameObject.activeSelf && !breach.gameObject.activeSelf && wheels.Length>0
                ? null : $"{role}: broken moving parts or visible debris at spawn");
            var subject=armed ? new Section(0,-1,rack ? Role.Tank : Role.Line,"Cue",p.Position,-1,game.Map,0).Leader : null;
            var idle=turret ? turret.localRotation : Quaternion.identity;
            var reference=wheels.Select(t=>t.localRotation).ToArray();
            var travel=new float[wheels.Length];
            var start=body.position;
            float scan=0;
            void Shot(string state)
            {
                Require(Drawn(body) ? null : $"{role}: invisible at {state}");
                if (armed && state is "Flash" or "Recoil")
                {
                    var home=lens.transform.position;
                    var focus=body.position+Vector3.up*1.85f+lens.transform.right*1.04f;
                    lens.transform.position+=Vector3.ProjectOnPlane(focus-home,lens.transform.forward);
                    try
                    {
                        var tip=lens.WorldToViewportPoint(emitter.position);
                        Require(Drawn(barrel) && tip.x>=0 && tip.x<=1 && tip.y>=0 && tip.y<=1 &&
                            tip.z>=lens.nearClipPlane && tip.z<=lens.farClipPlane
                            ? null : $"{role}: muzzle outside {state} capture at {tip}");
                        Save("Fleet"+model+state);
                    }
                    finally { lens.transform.position=home; }
                }
                else Photo("Fleet"+model+state,body);
            }

            void ZoomShots()
            {
                var focus=rig.Focus;
                var home=lens.transform.position;
                float span=rig.Span,closeSize=lens.orthographicSize, oldFov=lens.fieldOfView;
                var at=body.position.Ground();
                var vehicle=field.View.ReplayRig(group);
                try
                {
                    // Hold the last sample of the tick at opening zoom and twice its span.
                    rig.Center(at,fieldZoom:true);
                    foreach (bool near in new[]{true,false})
                    {
                        if (!near) rig.Frame(at,rig.Span*2);
                        clock.Hold(HandClock.Samples-1);
                        string name="Fleet"+model+(near ? "Play" : "Wide");
                        float size=lens.orthographicSize;
                        Require(size*2==rig.Span ? null : $"{name}: span {rig.Span}, size {size}");
                        Require(Drawn(body) ? null : $"{name}: invisible at span {rig.Span}");
                        var distant=body.Find(model+"_Running_LOD1");
                        if (distant && !Application.isEditor)
                            Require(!distant.GetComponent<MeshFilter>().sharedMesh.isReadable ? null : $"{name}: kept the CPU copy of distant tracks");
                        if (!Application.isEditor)
                        {
                            var kept=body.GetComponentsInChildren<MeshFilter>(true).Select(part=>part.sharedMesh)
                                .Concat(body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(part=>part.sharedMesh))
                                .FirstOrDefault(mesh=>mesh && mesh.isReadable && mesh.name.StartsWith(model,StringComparison.Ordinal));
                            Require(!kept || !MeshCopy.Exact ? null : $"{name}: kept the CPU copy of {kept.name}");
                        }
                        if (distant || belts.Length>0)
                            Require(distant && belts.Length==2 && vehicle.DetailedTracks is bool detailed &&
                                Drawn(distant)!=detailed && belts.All(belt=>Drawn(belt)==detailed)
                                ? null : $"{name}: missing or doubled running gear");
                        Save(name);
                    }
                }
                finally
                {
                    // ModelChecks offsets the close lens independently of the rig.
                    rig.Frame(focus,span);
                    (lens.orthographicSize,lens.fieldOfView)=(closeSize,oldFov);
                    lens.transform.position=home;
                    clock.Hold(HandClock.Samples-1);
                }
            }

            for (int frame=0;frame<(role==Role.SPG9 ? 195 : armed ? 240 : 150);frame++)
            {
                if (frame%3==0)
                {
                    bool moving=frame>=87 && frame<147;
                    MoveSample(p,moving ? 2.4f : 0,moving ? Duty.Moving : Duty.Waiting);
                    if (armed && frame>=24 && frame%24==0)
                    {
                        subject.Position=p.Position+(Quaternion.Euler(0,-53,0)*p.Facing.World(0)).Ground()*(rack ? 220 : 32);
                        p.Acquire(subject,game.Ticks+1);
                    }
                    if (armed) p.Traverse(game.Ticks+1);
                    // One hit is the end of a pickup. Only a sturdier hull can show damage and go on.
                    if (frame==195 && p.Team.Durability>1) p.Wound(false,game.Ticks+1);
                }
                if (frame==150)
                {
                    game.AdvancePoseClock();
                    Require(p.Ammo>0 ? null : $"{role}: empty at first departure");
                    game.ReplayShot(p,subject);
                    clock.Draw(frame);
                }
                else clock.Play(frame);
                yield return null;
                Record();
                for (int i=0;i<wheels.Length;i++)
                    travel[i]=Mathf.Max(travel[i],Quaternion.Angle(reference[i],wheels[i].localRotation));
                for (int i=0;i<belts.Length;i++)
                {
                    float z=belts[i].localPosition.z;
                    minZ[i]=Mathf.Min(minZ[i],z);
                    maxZ[i]=Mathf.Max(maxZ[i],z);
                }
                if (frame<24 && turret) scan=Mathf.Max(scan,Quaternion.Angle(idle,turret.localRotation));
                if (frame==86)
                {
                    Shot("Idle");
                    Require(!armed || scan<.1f ? null : $"{role}: a parked turret moved {scan:F2} degrees with nothing there");
                    foreach (var door in doors)
                        Require(Quaternion.Angle(Quaternion.identity,door.localRotation)>75 && Drawn(door)
                            ? null : $"{door.name} did not open while parked");
                    if (role==Role.Hauler)
                        Require(game.FriendlyMotion(group,0,1).Loaded && Drawn(Part("Freight")) &&
                            Part("Canopy").localScale.z>.99f
                            ? null : "Loaded hauler has no freight");
                    ZoomShots();
                }
                if (frame==143)
                {
                    Shot("Moving");
                    Require(Vector2.Dot((body.position-start).Ground(),p.Facing)>1.8f ? null : $"{role}: no travel");
                    Require(travel.All(angle=>angle>20) ? null : $"{role}: stationary wheel");
                    foreach (var door in doors)
                        Require(Quaternion.Angle(Quaternion.identity,door.localRotation)<1 && Drawn(door)
                            ? null : $"{door.name} did not close in motion");
                    for (int i=0;i<belts.Length;i++)
                        Require(maxZ[i]-minZ[i]>.12f && Drawn(belts[i]) ? null : $"{belts[i].name} missing or stationary");
                }
                if (armed && frame==149)
                {
                    var pose=game.FriendlyMotion(group,0,1);
                    float error=Vector2.Angle((-turret.forward).Ground(),pose.ActionFacing);
                    Debug.Log($"FLEET {role}: pre-action error {error:F2}");
                    Require(pose.Aiming && !pose.Firing && error<9 ? null : $"{role}: late turret turn");
                    Shot("Turn");
                }
                if (frame is 150 or 152)
                {
                    var round=game.Shots.Last(s=>s.Vehicle==group.Id && s.Mount==VehicleMount.Main);
                    var rig=field.View.ReplayRig(group).Station(round.Mount,round.TubeIndex);
                    Require(round.Vehicle==group.Id && round.Tick==game.Ticks && rig!=null && rig.Emitter==emitter &&
                        rig.HasLaunch(round.Tick) && field.View.ShotRig(round)==rig
                        ? null : $"{role}: missing launch on the firing rig at {frame}");
                    var sample=rig.LaunchAt(round.Tick);
                    Require(Vector3.Distance(rig.Muzzle,emitter.position)<.002f &&
                        Vector2.Angle(rig.Bore.Ground(),p.ShotFacing)<2 &&
                        (frame==150 ? Vector3.Distance(sample,emitter.position)<.002f : sample==muzzle)
                        ? null : $"{role}: barrel or launch sample misaligned at {frame}");
                    // The open lane leaves the roof gun free to recoil without bending its tracer.
                    var tip=emitter.position;
                    var expected=FieldView.Departure(round,frame==150 ? emitter.position : muzzle,ref tip);
                    if (round.Weapon==Weapon.MountedGun) tip=emitter.position;
                    var from=field.View.LaunchPoint(round,rig,out var flash);
                    Require(Vector3.Distance(from,expected)<.002f && Vector3.Distance(flash,tip)<.002f
                        ? null : $"{role}: tracer or flash left its firing path at {frame}");
                    if (frame==150)
                    {
                        muzzle=sample;
                        launch=from;
                        Shot("Flash");
                    }
                    else Require(from==launch ? null : $"{role}: departure moved during recoil");
                }
                if (frame==152)
                {
                    float stroke=emitter.localPosition.z-extended.z;
                    var gun=p.Team.Vehicle.Gun;
                    bool vents=field.View.ReplayRig(group).Backblast;
                    Require((rack || vents ? Mathf.Abs(stroke)<.001f : stroke>gun.Recoil*.1f && stroke<=gun.Recoil+.001f) ? null : $"{role}: disconnected recoil {stroke} of {gun.Recoil}");
                    var paused=new StillPose(parts);
                    clock.Hold(HandClock.Samples-1);
                    yield return null;
                    paused.Sample();
                    paused.Check(role+" paused shot",.002f,.25f);
                    Shot("Recoil");
                }
                if (frame==189)
                    Require(emitter.localPosition==extended ? null : $"{role}: failed to recover");
                if (frame==239)
                {
                    Shot("Damaged");
                    var pose=game.FriendlyMotion(group,0,1);
                    float error=Vector2.Angle((-turret.forward).Ground(),pose.ActionFacing);
                    Debug.Log($"FLEET {role}: idle scan {scan:F2}, heading error {error:F2}, wear {pose.Wear:F2}");
                    Require(!pose.Dead && (p.Team.Durability>1 ? pose.Wear>0 && pose.Wear<1 && pose.DamageTick==p.DamageTick : pose.Wear==0) &&
                        !pose.Firing && pose.Aiming && error<12
                        ? null : $"{role}: damaged state or turret tracking incorrect");
                }
            }

            if (role==Role.IFV)
            {
                // The simulation checks cover the stock change and deployment.
                // Here replay the resulting pulse, including its release.
                var panels=rival ? new[]{Part("Gate"),Part("DoorL"),Part("DoorR")} : new[]{Part("Gate")};
                p.Team.BeginTransfer(game.Ticks+1);
                int frames=(p.Team.TransferUntil-game.Ticks-1)*3;
                for (int frame=0;frame<frames+54;frame++)
                {
                    clock.Play(frame);
                    yield return null;
                    Record();
                    if (frame!=21 && frame!=52 && frame!=frames+53) continue;
                    for (int i=0;i<panels.Length;i++)
                    {
                        var panel=panels[i];
                        float open=Quaternion.Angle(panel.localRotation,Quaternion.identity)/88;
                        bool correct=frame==52 ? open>.98f : frame!=21 ? open<.01f :
                            !rival ? open>.2f && open<.8f : i==0 ? open>.98f : open<.8f;
                        Require(correct && Drawn(panel) ? null : $"{panel.name} transfer at frame {frame}: {open:P0} open");
                    }
                    if (frame==52) Shot("Transfer");
                }
                Debug.Log($"FLEET {role}: {panels.Length} service panels opened and closed");
            }
            if (role==Role.Hauler)
            {
                // Compare the same parked position and deployed gate with and
                // without freight, independent of the truck's movement.
                p.Duty=Duty.Working;
                for (int i=0;i<48;i++) { clock.Play(i); yield return null; Record(); }
                var gate=Part("Gate");
                Require(Quaternion.Angle(Quaternion.identity,gate.localRotation)>75 && Drawn(gate)
                    ? null : "Hauler gate failed to deploy");
                Shot("Loaded");
                p.Team.Reserve=0;
                var canopy=Part("Canopy");
                for (int i=0;i<42;i++)
                {
                    clock.Play(i);
                    yield return null;
                    Record();
                    if (i==16) Require(canopy.localScale.z>.2f && canopy.localScale.z<.85f ? null : "Canvas snapped");
                }
                Require(!game.FriendlyMotion(group,0,1).Loaded && !Part("Freight").gameObject.activeInHierarchy &&
                    canopy.localScale.z<.1f ? null : "Empty hauler retained its freight or cover");
                Shot("Empty");
                p.Duty=Duty.Waiting;
            }

            // Only armored roles survive a hit. For the rest the first damage
            // frame is already terminal; don't fabricate an impossible Wear.
            int death=game.Ticks+1;
            for (int n=p.Injuries;n<p.Team.Durability;n++) p.Wound(true,death);
            var before=body.position;
            float Altitude() => body.position.y-game.Map.Natural(body.position.Ground());
            float initial=Altitude(),peak=0;
            StillPose asleep=null;
            var loss=field.View.ReplayRig(group);
            var living=body.GetComponentsInChildren<MeshRenderer>();
            for (int frame=0;frame<165;frame++)
            {
                clock.Play(frame);
                yield return null;
                Record();
                Require(loss.Wreck && Drawn(loss.Wreck) && !living.Any(r=>VisiblePart(r))
                    ? null : $"{role}: wreck missing or live hull still visible at frame {frame}");
                if (frame==8)
                {
                    var paused=new StillPose(loss.Wreck.GetComponentsInChildren<Transform>());
                    int tick=game.Ticks;
                    for (int i=0;i<8;i++)
                    {
                        clock.Hold(HandClock.Samples-1);
                        yield return null;
                        paused.Sample();
                    }
                    paused.Check(role+" paused loss",.002f,.25f);
                    Require(game.Ticks==tick && Drawn(body) ? null : $"{role}: loss not held on pause");
                }
                var pose=game.FriendlyMotion(group,0,1);
                Require(pose.Dead && pose.Wear==1 && pose.DamageTick==death && !pose.Firing
                    ? null : $"{role}: missing terminal damage sample");
                float height=Altitude();
                peak=Mathf.Max(peak,Vector3.Distance(body.position,before));
                before=body.position;
                if (frame==5) Shot("Impact");
                if (frame==105)
                    Require(Mathf.Abs(height)<.85f ? null : $"{role}: wreck not grounded, height {height:F2}");
                // It comes down on its rims while the tyres burn, and lies still after that.
                if (frame==110) while (game.Ticks*Skirmish.Step<death*Skirmish.Step+FieldEffects.BurnSeconds) game.AdvancePoseClock();
                if (frame==120) asleep=new StillPose(loss.Wreck.GetComponentsInChildren<Transform>());
                asleep?.Sample();
            }
            Shot("Wreck");
            Require(!Drawn(debris) && !Drawn(breach) &&
                loss.Wreck.name==FieldView.WreckOf(model,p.ImpactWeapon,p.LoadedSideLoss,p.Key).model
                ? null : $"{role}: wrong wreck or old damage overlay visible");
            Debug.Log($"FLEET {role}: altitude {initial:F2} to {Altitude():F2}, peak step {peak:F3} m");
            asleep.Check(role+" wreck",.01f,.5f);

            // Force a real visibility change, then check the very first visible
            // frame, including all wheel and turret angles.
            var home=lens.transform.position;
            lens.transform.position+=lens.transform.right*40;
            for (int i=0;i<6;i++) { clock.Play(i); yield return null; }
            Require(body.GetComponentsInChildren<Renderer>().All(r=>r.forceRenderingOff || !r.enabled)
                ? null : $"{role}: camera move did not cull wreck");
            lens.transform.position=home;
            clock.Play(0);
            yield return null;
            Require(Drawn(body) ? null : $"{role}: wreck lost on reentry");
            asleep.Sample();
            asleep.Check(role+" reentry",.02f,1);

            // Minutes later it still lies there. Only salvage takes it away.
            for (int i=0;i<5*60*Production.TicksPerSecond;i++) game.AdvancePoseClock();
            for (int i=0;i<3;i++) { clock.Play(i); yield return null; }
            Require(Drawn(body) ? null : $"{role}: wreck disappeared by the clock");
            p.Scrapped=true;
            for (int i=0;i<3;i++) { clock.Play(i); yield return null; }
            Require(!Drawn(body) ? null : $"{role}: salvaged wreck still visible");
        }
    }
}
#endif
