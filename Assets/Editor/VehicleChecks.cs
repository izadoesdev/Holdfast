using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class VehicleChecks
    {
        static void Require(bool valid,string reason)
        {
            if (!valid) throw new InvalidOperationException("Vehicles: "+reason);
        }

        internal static void Run()
        {
            var game=new Skirmish(Vale.Load());
            RunningGear(game.Map);
            FleetOrders();
            SmokeTrail();
            Samples(game.Map);
            WitnessedLoss();
            PictureHistory();
            Turrets();
            ArmorEngagements();
            MountedGuns();
            FiniteLoads();
            LastBurst();
            Reports();
            OpeningFreight();
            Traffic(game);
            YardLeg();
            UnloadingBay();
            YardLift();
            FreightLoss();
        }

        static Faction Owner(Profile model) => Profile.Battery(model.Family) ? Profile.BatteryFaction(model.Family) :
            model==Profile.FieldBus || model.Family==Role.Warden ? Faction.FreeTowns : Faction.Union;

        static void FleetOrders()
        {
            foreach (var model in Profile.Orders)
            {
                if (Profile.Retired(model.Family) || model.Human) continue;
                var faction=Owner(model);
                var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest,alderFaction:faction));
                var f=game.Company;
                f.Personnel=40;
                var role=model.Family;
                f.Supplies=f.UnitCost(role)+model.Cost;
                int start=f.Count, cost=f.UnitCost(role), staff=f.Personnel;
                float cash=f.Supplies;
                Require(game.Enqueue(role)==null && game.Enqueue(model)==null && f.Queue.Count==2 &&
                    f.Queue[1].Stats==model && f.Queue[1].Waiting,
                    model.Model+" lost its second order");
                Require(f.Queue[1].Name==f.UnitName(model),model.Model+" queue label differs from the recruit card");
                game.CancelProduction(0);
                Require(!f.Queue[0].Waiting && f.Supplies==cash-cost && f.Personnel==staff-model.Personnel,
                    model.Model+" lost its place or price after refund");
                f.Queue[0].Left=1;
                game.Tick();
                Require(f.Count==start+1 && game.Groups[start].Stats==model,"arrival lost "+model.Model);
                var unit=game.Sections(1)[start];
                Require(unit.Stats==model && unit.Role==role && unit.Reserve==model.Cargo &&
                    unit.Leader.Walking && new VisibleEnemy(unit.Leader,1,game.Ticks).Stats==model,
                    model.Model+" wrong capacity, motion or visual identity");
                if (model.MountedGun)
                {
                    var squad=game.Teams(1)[0];
                    unit.Leader.Position=f.Yard+Vector2.up*60;
                    unit.Leader.StandDown(game.Ticks);
                    squad.Leader.Position=unit.Position+Vector2.right*f.ArmorSupplyReach;
                    squad.Reserve=0;
                    game.Distribute(f);
                    Require(model.Seats==squad.People.Length && squad.Reserve>0 && unit.Reserve+squad.Reserve==120 &&
                        unit.Leader.Ammo==model.PersonalStores && new Motion(unit.Leader,1,game.Ticks).Transferring && !game.MobileRelay(squad),
                        unit.Vehicle.Model+" lost squad seats, cargo or gun rounds, or relayed orders");
                }
            }
        }

        static void WitnessedLoss()
        {
            var game=new Skirmish(Vale.Load());
            var observer=game.Teams(1)[0].Leader;
            var truck=game.StageCheck(-1,Role.Hauler,observer.Position).Leader;
            var hidden=game.StageCheck(-1,Role.Hauler,game.Map.Opposite).Leader;
            while (game.Ticks*Skirmish.Step<120) game.AdvancePoseClock();
            int death=game.Ticks;
            truck.Position=truck.Previous=observer.Position;
            truck.Wound(false,death);
            hidden.Wound(false,death);
            game.RecordWrecks();
            game.RecordWrecks();
            Require(game.WitnessedWrecks.Count==1 && game.WitnessedLoss(truck.Key,death) &&
                !game.WitnessedLoss(hidden.Key,death),"hidden, duplicate or missing vehicle blast");
            var wreck=game.WitnessedWrecks[0];
            Require(wreck.Motion.Dead && wreck.Motion.InjuryTick<0 && wreck.Motion.DamageTick==death,
                "vehicle loss used the infantry clock");
            // A skipped frame at high speed still crosses the loss exactly
            // once; paused frames and returning to the area do not.
            Require(FieldAudio.NewLoss(true,death,death-1,death+4) &&
                !FieldAudio.NewLoss(false,death,death-1,death) &&
                !FieldAudio.NewLoss(true,death,death,death) &&
                !FieldAudio.NewLoss(true,death,death+4,death+24),"vehicle sound replay or dropped loss");
            foreach (var s in game.Teams(1))
                foreach (var p in s.People) p.Position=game.Map.Opposite;
            game.AdvancePoseClock();
            game.RecordWrecks();
            var visible=new System.Collections.Generic.List<VisibleEnemy>();
            game.VisibleEnemies(1,visible);
            Require(!visible.Exists(e=>e.Key==truck.Key) && game.WitnessedLoss(truck.Key,death) &&
                !game.WitnessedLoss(hidden.Key,death),"wreck memory leaked into live contacts or replayed a hidden kill");
            while (game.Ticks<death+Person.WreckTicks) game.AdvancePoseClock();
            game.RecordWrecks();
            Require(game.WitnessedWrecks.Count==0,"expired wreck retained");
        }

        // A frame used to give the next loss a witness at the edge of sight.
        // Match and wire hashes deliberately omit this part of the replay.
        static void PictureHistory()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            var sides=new[]{1,-1};
            var trucks=new List<(Person edge,Person close)>();
            Skirmish Replay()
            {
                var game=new Skirmish(flat,rules,17);
                var point=new Vector2(35.5f,54.5f);
                foreach (int side in sides)
                {
                    var at=side>0 ? point : FieldSize.Standard.Mirror(point);
                    var observer=game.StageCheck(side,Role.Hauler,at).Leader;
                    var edge=at+Vector2.right*side*(observer.Sight-1);
                    trucks.Add((game.StageCheck(-side,Role.Hauler,edge).Leader,
                        game.StageCheck(-side,Role.Hauler,at+Vector2.up*10).Leader));
                }
                // Keep the other event lists active away from the two losses.
                var center=new Vector2(95.5f,252.5f);
                game.StageCheck(1,Role.Line,center);
                game.StageCheck(-1,Role.Line,center+Vector2.right*18);
                var crew=game.StageCheck(-1,Role.Mortar,center+Vector2.right*60);
                crew.LaidAt=0;
                crew.Baseplate=crew.Position;
                crew.Lay=Vector2.up;
                crew.Mission=new FireMission { Target=crew.Position+Vector2.up*100 };
                game.StageCheck(1,Role.Drone,game.Map.Yard);
                return game;
            }

            var silent=Replay();
            var replay=Replay();
            var drawn=Replay();
            var samples=new List<VisibleEnemy>();
            var paused=new List<VisibleEnemy>();
            void Compare(Skirmish other)
            {
                int tick=silent.Ticks;
                int viewer=other.Viewer;
                Require(tick==other.Ticks && silent.StateHash()==other.StateHash() &&
                    silent.LanFingerprint()==other.LanFingerprint(),$"sampling changed play at tick {tick}");
                foreach (int side in sides)
                {
                    silent.Viewer=other.Viewer=side;
                    Require(silent.UnseenLosses==other.UnseenLosses &&
                        silent.WitnessedWrecks.SequenceEqual(other.WitnessedWrecks),
                        $"tick {tick}, viewer {side}: wrecks {silent.WitnessedWrecks.Count}/{other.WitnessedWrecks.Count}, " +
                        $"unseen {silent.UnseenLosses}/{other.UnseenLosses}");
                    Require(silent.UnseenBursts==other.UnseenBursts && silent.Shots.SequenceEqual(other.Shots) &&
                        silent.Grenades.SequenceEqual(other.Grenades) && silent.Shells.SequenceEqual(other.Shells) &&
                        silent.Emplacements.SequenceEqual(other.Emplacements) &&
                        silent.Drones.Select(d=>d.Id).SequenceEqual(other.Drones.Select(d=>d.Id)),
                        $"different events at tick {tick}, viewer {side}");
                }
                silent.Viewer=1;
                other.Viewer=viewer;
            }

            int duration=6*Production.TicksPerSecond;
            for (int tick=0;tick<=duration;tick++)
            {
                // Cross the ordinary boundary within the retention margin,
                // then lose another vehicle in full view as a positive control.
                if (tick==2)
                    foreach (var (edge,_) in trucks)
                    {
                        edge.Position-=Vector2.right*edge.Team.Side*2;
                        edge.Previous=edge.Position;
                        edge.Wound(false,tick);
                    }
                if (tick==4)
                    foreach (var (_,close) in trucks) close.Wound(false,tick);
                if (tick>0)
                {
                    silent.Tick();
                    replay.Tick();
                    drawn.Tick();
                }
                Compare(replay);
                // Pause on both desks. Change the active viewer halfway through.
                foreach (int side in sides)
                {
                    drawn.Viewer=side;
                    drawn.VisibleEnemies(.25f,samples);
                    drawn.VisibleEnemies(1,paused);
                    drawn.VisibleEnemies(.25f,paused);
                    Require(samples.SequenceEqual(paused),$"paused frame changed at tick {tick}, viewer {side}");
                    var pair=trucks.Find(t=>t.edge.Team.Side==-side);
                    if (tick==1) Require(samples.Exists(e=>e.Key==pair.edge.Key),
                        $"viewer {side} never saw the vehicle at the edge of sight");
                    if (tick==4) Require(drawn.WitnessedLoss(pair.close.Key,tick),
                        $"viewer {side} missed the nearby loss");
                }
                drawn.Viewer=tick<duration/2 ? 1 : -1;
                drawn.VisibleEnemies(.5f,samples);
                Compare(drawn);
            }
        }

        static void SmokeTrail()
        {
            var track=new FieldEffects.ExhaustPath();
            Vector3 Road(float t) => new(Mathf.Min(t,4)*6,2,Mathf.Max(0,t-4)*6);
            foreach (int hz in new[]{5,60})
            {
                track.Clear();
                for (int i=0;i<=hz*6;i++)
                {
                    float t=(float)i/hz;
                    track.Record(Road(t),t,1f/hz,t<5 ? .25f : .75f,t<5 ? t : t-5);
                }
                // The oldest sample preceded the turn. The newest spans just
                // part of a sample interval, even at the lower view rate.
                foreach (float age in new[]{FieldEffects.ExhaustPath.Life,2,.87f,.04f,0})
                    Require(((Vector3)track.Sample(age)-Road(6-age)).sqrMagnitude<.00001f,"exhaust followed a turn after release");
                var before=track.Sample(2.4f);
                Require(track.Age==6 && before.w==.25f && track.Sample(.4f).w==.75f,
                    "a second hit reset or darkened the smoke already in flight");
                track.Record(Road(6),6,0,.75f,1);
                Require(track.Sample(2.4f)==before,"exhaust moved on pause");
                track.Record(Road(10),10,.1f,.5f,.25f);
                Require((Vector3)track.Sample(1)==Road(10) && track.Age==.25f,"exhaust traced an unseen route");
            }
        }

        // Use the shipped pivots, including the MRAP's rear bogie.
        // The rig reparents moving parts, so never bind the resource itself.
        static void RunningGear(Battlefield map)
        {
            static IEnumerable<string> Models(Profile model)
            {
                if (model==Profile.FieldBus || Profile.Battery(model.Family))
                {
                    yield return model.ModelFor(Owner(model));
                    yield break;
                }
                yield return model.Model;
                yield return model.RivalModel;
                if (Profile.HasDistrictModel(model.Family)) yield return model.FreeModel;
            }

            foreach (var model in Profile.Orders)
            foreach (var asset in Models(model))
            {
                if (Profile.Retired(model.Family) || model.Travel!=Travel.Wheel) continue;
                var role=model.Family;
                var copy=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Field/Models/"+asset));
                var kit=Profile.Battery(role) ? new FieldView.ConstructionKit() : null;
                try
                {
                    var layout=new FieldView.VehicleLayout(copy.transform,asset);
                    var parts=copy.GetComponentsInChildren<Renderer>();
                    var mount=kit==null ? null : new FieldView.BatteryRig(copy.transform,model,Owner(model),kit,ref parts);
                    var v=new FieldView.VehicleRig(copy.transform,model.Model,asset,layout,battery:mount);
                    // The simulation envelope must contain the actual fixed mesh,
                    // including an off-centre origin on either side's model.
                    var half=Routes.WreckSize(role);
                    var hull=v.Hull;
                    Require(Mathf.Abs(hull.center.x)+hull.extents.x<=half.y+.001f &&
                        Mathf.Abs(hull.center.z)+hull.extents.z<=half.x+.001f,
                        $"{asset}: chassis {hull} extends beyond wreck clearance {half}");
                    if (asset==model.RivalModel && role==Role.IFV)
                        Require(v.LeftDoor && v.RightDoor,asset+" missing paired hinges");
                    if (role is Role.Mole or Role.Hauler or Role.Ambulance or Role.IFV)
                        Deployment(map,model,v,copy.transform,asset);
                    if (mount!=null) Mounted(map,model,v,kit,parts);
                    else Departures(v,role,asset);
                    if (role==Role.Tank && asset==model.RivalModel) PlateMarks(v,asset);
                    int zones=role==Role.Mole ? 8 : v.Turret || v.Cargo || mount!=null ? 5 : 4;
                    if (v.Wheels.Length>0)
                    {
                        zones+=v.Wheels.Length-2;
                        foreach (var tyre in v.Wheels)
                        {
                            var at=tyre.position-v.Body.up*(v.Radius*.65f);
                            var incoming=at+v.Body.right*(Mathf.Sign(tyre.localPosition.x)*10);
                            Vector3 normal=default;
                            Require(FieldView.PlateContact(v,incoming,ref at,ref normal)==tyre,
                                asset+" low strike missed "+tyre.name);
                        }
                    }
                    Require(v.Plates.Length==zones && v.Plates.All(p=>p.Box.size.sqrMagnitude>0 && p.Part),
                        asset+" missing impact volumes");
                    Require(v.Spec.Tracked==(v.LeftRun!=null) && Mathf.Abs(v.Spec.HalfTrack-v.Track)<.002f,
                        asset+" running gear differs from simulation");
                    if (role==Role.Warden) Require(v.Wheels.Length==(asset==model.FreeModel ? 8 : 4),asset+" missing axle");
                    if (role==Role.AFV)
                    {
                        var mast=copy.transform.Find(asset+"_Mast");
                        v.Sway=2;
                        v.Deploy(role,default,.1f,0,true,map);
                        var bend=mast.localRotation;
                        v.Sway=0;
                        v.Deploy(role,default,0,0,true,map);
                        Require(v.Wheels.Length==6 && Quaternion.Angle(bend,Quaternion.identity)>1 &&
                            Quaternion.Angle(bend,mast.localRotation)<.1f,"mast did not flex or moved on pause");
                        for (int i=0;i<90;++i) v.Deploy(role,default,1f/60,0,true,map);
                        Require(Quaternion.Angle(mast.localRotation,Quaternion.identity)<.1f,"mast never settled");
                    }
                    Require(v.Front<0 && v.Rear>0 && v.Track>0 && v.AxleMoment>0 && v.RideRate>0,
                        $"{role}: degenerate suspension footprint");
                    if (v.Hubs.Length>0)
                    {
                        int stations=v.Axles.Length/2;
                        Require(stations*2==v.Hubs.Length && v.LeftBelt && v.RightBelt,
                            $"{role}: disconnected track supports");
                        if (role is Role.Tank or Role.IFV)
                        {
                            // The hub spacing must leave a small gap between tyres.
                            // A stale roll radius makes them visibly slide on the belt.
                            float gap=(v.Rear-v.Front)/(stations-1)-2*v.Radius;
                            Require(gap>0 && gap<v.Pitch*.5f,asset+" track radius differs from axle spacing");
                        }
                        FieldView.RollTracks(v,0,.04f);
                        float arc=.04f*v.Track;
                        Require(Mathf.Abs(v.Run.x-(v.LeftRun.Length-arc))<.0001f && Mathf.Abs(v.Run.y-arc)<.0001f &&
                            Mathf.DeltaAngle(0,v.Roll.x)>0 && Mathf.DeltaAngle(0,v.Roll.y)<0,
                            $"{role}: track pivot did not counter-rotate");
                        TrackTravel(v,asset,stations,map);
                        continue;
                    }
                    var axles=v.Spec.Axles;
                    Require(Mathf.Abs(v.RearCentre-axles.Rear)<.002f && Mathf.Abs(v.Track-axles.HalfTrack)<.002f &&
                        Mathf.Abs(v.RearCentre-v.Front-axles.Wheelbase)<.002f,
                        $"{asset}: simulation axle spacing differs from the wheel pivots");
                    FieldView.RollTyres(v,0,v.Radius*Mathf.PI*.5f,0,0);
                    foreach (var tyre in v.Tyres)
                        Require(Mathf.Abs(tyre.Spin-270)<.001f,$"{role}: quarter-turn distance");
                    FieldView.RollTyres(v,20,.15f,0,.01f);
                    float radius=(v.RearCentre-v.Front)/Mathf.Tan(20*Mathf.Deg2Rad);
                    for (int i=0;i<v.Axles.Length;i++)
                    {
                        var p=v.Axles[i];
                        float angle=v.Tyres[i].Lock;
                        Require(p.z>=0 ? angle==0 :
                            Mathf.Abs((v.RearCentre-p.z)/Mathf.Tan(angle)-p.x-radius)<.002f,
                            $"{role}: wheel {i} does not share the turn centre");
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(copy); kit?.ClearArmaments(); }
            }
        }

        static void Mounted(Battlefield map,Profile model,FieldView.VehicleRig rig,FieldView.ConstructionKit kit,Renderer[] parts)
        {
            var mount=rig.Battery;
            var meshes=kit.Armament(model);
            var racks=parts.Select(r=>r.GetComponent<MeshFilter>()).Where(m=>m && m.sharedMesh==meshes.Loads[0]).ToArray();
            int Rounds() => racks.Sum(r=>r.sharedMesh ? r.sharedMesh.vertexCount : 0)/meshes.Loads[1].vertexCount;
            Require(racks.Length==FieldView.BatteryRig.RackCount && rig.Spec.Gun==null && !rig.Turret && !rig.Cargo && !rig.Canopy &&
                rig.Plates.All(plate=>plate.Part.gameObject.activeSelf) && parts.All(r=>!r.name.Contains("_Turret") &&
                    !r.name.Contains("_Emitter") && !r.name.Contains("_Canopy") && !r.name.Contains("_Freight")),
                model.Name+" retained stock geometry or lost a rack");
            var team=new Section(0,1,model,"Battery",map.Yard,-1,map,0,faction:Owner(model));
            var p=team.Leader;
            p.Facing=new Vector2(.6f,.8f);
            rig.Body.SetPositionAndRotation(p.Position.World(map.Natural(p.Position)+FieldView.VehicleLift),
                Quaternion.LookRotation(-p.Facing.World(0)));
            team.Lay=Vector2.Perpendicular(p.Facing);
            int ready=team.LaidAt=model.SetTicks;
            var rest=mount.Tube.rotation;
            mount.Pose(p,ready*.5f,true,0);
            var raising=mount.Tube.rotation;
            mount.Pose(p,ready,true,0);
            Require(Quaternion.Angle(rest,raising)>5 && Quaternion.Angle(raising,mount.Tube.rotation)>5 &&
                Rounds()==model.PersonalStores,model.Name+" failed to set up with a full rack");
            using var counter=new AllocationCheck();
            bool rockets=Profile.RocketBattery(model.Family);
            while (p.Ammo>0)
            {
                --p.Ammo;
                var launched=Skirmish.BatteryMuzzle(p,map,team.Lay);
                var muzzle=rockets ? racks[p.Ammo/(meshes.Loads.Length-1)] : mount.Tube.GetComponent<MeshFilter>();
                var tip=muzzle.transform.InverseTransformPoint(launched);
                bool Loaded() => muzzle.sharedMesh && muzzle.sharedMesh.vertices.Any(v=>(v-tip).sqrMagnitude<.002f*.002f);
                Require(rockets ? Loaded() : (tip-Vector3.forward*muzzle.sharedMesh.bounds.min.z).magnitude<.002f,
                    $"{model.Name} muzzle missed round {p.Ammo}");
                p.MortarFireUntil=ready+Person.FireGestureTicks;
                var before=mount.Tube.TransformPoint(Vector3.back);
                mount.Pose(p,ready,true,0);
                Require(mount.Suspension(p,ready)==0 && (mount.Tube.TransformPoint(Vector3.back)-before).magnitude<.002f,
                    model.Name+" kicked before the projectile cleared");
                mount.Pose(p,ready+1,true,0);
                Require(Rounds()==p.Ammo && (!rockets || !Loaded()) && (mount.Tube.TransformPoint(Vector3.back)-before).magnitude>.01f,
                    model.Name+" failed to recoil or clear the spent round");
                bool heavy=model.Family==Role.Sokol;
                float push=mount.Suspension(p,ready+(heavy ? 4 : 2));
                float rebound=mount.Suspension(p,ready+(heavy ? 11 : 7));
                Require(push>0 && rebound<0 && -rebound<push,model.Name+" suspension missed its rebound");
                mount.Pose(p,ready+2,true,0);
                float slide=mount.Tube.localPosition.magnitude;
                mount.Pose(p,ready+6,true,0);
                float returning=mount.Tube.localPosition.magnitude;
                Require(rockets ? slide==0 && returning==0 : slide>returning && returning>0,
                    model.Name+" left its carriage or failed to return along the bore");
                ready+=heavy ? 2*Person.FireGestureTicks : Person.FireGestureTicks;
                mount.Pose(p,ready,true,0);
                Require(mount.Suspension(p,ready)==0 && (mount.Tube.TransformPoint(Vector3.back)-before).magnitude<.002f,
                    model.Name+" stayed out of battery");
            }
            counter.Start();
            mount.Pose(p,ready,true,0);
            long allocations=counter.Stop();
            Require(allocations==0,$"{model.Name} mount redraw caused {allocations} GC.Alloc events");
            team.LaidAt=-1;
            team.PackUntil=ready+model.PackTicks;
            mount.Pose(p,ready+model.PackTicks*.5f,false,0);
            Require(Quaternion.Angle(raising,mount.Tube.rotation)<.1f && racks.All(r=>r.sharedMesh==meshes.Loads[0]),
                model.Name+" snapped during packing or exposed an empty enemy rack");
            p.Ammo=model.PersonalStores;
            mount.Pose(p,team.PackUntil,false,0);
            Require(Quaternion.Angle(rest,mount.Tube.rotation)<.1f && racks.All(r=>r.sharedMesh==meshes.Loads[0]),
                model.Name+" missed the travel lock or exposed an enemy reload");
            mount.Pose(p,team.PackUntil,true,0);
            Require(Rounds()==p.Ammo,model.Name+" lost its refill");
            mount.Pose(null,team.PackUntil,true,1);
            Require(Rounds()==0,model.Name+" left ammunition on the wreck");
        }

        static void TrackTravel(FieldView.VehicleRig v,string asset,int stations,Battlefield map)
        {
            var distant=v.Body.Find(asset+"_Running_LOD1");
            Require(v.LeftRun!=null && v.RightRun!=null && distant && !v.TrackFrame.IsChildOf(distant),
                asset+" missing independent runs or distant running gear");
            v.LeftRun.Draw(v.Run.x,v.Roll.x,v.EndRoll.x);
            v.RightRun.Draw(v.Run.y,v.Roll.y,v.EndRoll.y);
            foreach (var wheel in v.Hubs)
                Require(wheel.localPosition.x*Mathf.DeltaAngle(0,wheel.localEulerAngles.x)<0,
                    wheel.name+" turned with the opposite side");
            foreach (var belt in new[]{v.LeftBelt,v.RightBelt})
                Require(belt.localPosition.x*belt.localPosition.z>0,asset+" shoe moving against its wheel");

            var run=v.LeftRun;
            bool left=v.LeftBelt.localPosition.x<0;
            string side=left ? "L" : "R";
            Transform Part(string name) => v.TrackFrame.Find(asset+"_"+name+"_Detail");
            var shoes=new Transform[Mathf.RoundToInt(run.Length/v.Pitch)];
            shoes[0]=run.Belt;
            for (int i=1;i<shoes.Length;i++) shoes[i]=Part($"Pad{side}{i:00}");
            var wheelRow=Enumerable.Range(0,stations).Select(i=>Part((left ? "Roll" : "RollR")+i)).ToArray();
            float stroke=run.Stroke;
            float idle=wheelRow[0].localPosition.y;

            // Compress the front corner on the flat apron, unload it and settle.
            var at=map.Layout.home;
            float floor=map.Natural(at), sole=run.Belt.localPosition.y;
            using var counter=new AllocationCheck();
            foreach (var ride in new[]{new Vector3(-3.15f,3.61f,-.043f),new Vector3(3,-3,-.04f),new Vector3(0,0,.026f)})
            {
                v.Body.SetPositionAndRotation(at.World(floor+ride.z),Quaternion.Euler(ride.x,0,ride.y));
                void Draw()
                {
                    v.RockTracks(Quaternion.identity,ride,true);
                    run.Seat(map);
                    run.Draw(v.Run.x,v.Roll.x,v.EndRoll.x);
                }
                Draw();
                var front=wheelRow[0].position;
                counter.Start();
                Draw();
                long allocations=counter.Stop();
                Require(allocations==0,$"{asset} track redraw caused {allocations} GC.Alloc events");
                Require(wheelRow[0].position==front,asset+" track moved on pause");
                float gap=distant.TransformPoint(-v.Track-v.PrintWidth,0,v.Front).y-floor;
                Require(gap>=-.001f && gap<.04f,asset+" distant tread left the apron during hull rock");
                foreach (var hub in wheelRow)
                    Require(Mathf.Abs(hub.position.y-floor-idle)<.003f && shoes.Any(s=>
                        Mathf.Abs(s.position.y-floor-sole)<.005f &&
                        (s.position.Ground()-hub.position.Ground()).sqrMagnitude<v.Pitch*v.Pitch),
                        asset+" lost ground contact during hull rock");
            }
            v.RockTracks(Quaternion.identity,default,false);
            Require(v.TrackFrame.localPosition==Vector3.zero && v.TrackFrame.localRotation==Quaternion.identity &&
                distant.localPosition==Vector3.zero && distant.localRotation==Quaternion.identity,
                asset+" running gear stayed displaced after recoil");

            // Sweep alternating stops too. A belt can be closed on level ground
            // and still cut through a raised wheel or foul the sliding idler.
            for (int mask=0;mask<1<<stations;mask++)
            {
                for (int i=0;i<stations;i++) run.Suspend(i,(mask & 1<<i)==0 ? -1 : 1);
                run.Draw(v.Run.x,v.Roll.x,v.EndRoll.x);
                var prev=Part("Drive"+side).localPosition;
                for (int i=0;i<=stations;i++)
                {
                    var p=i==stations ? Part("Idler"+side).localPosition : wheelRow[i].localPosition;
                    Require((p-prev).magnitude>2*v.Radius,asset+" rollers overlap at full stroke");
                    prev=p;
                    if (i==stations) break;
                    float rise=(mask & 1<<i)==0 ? -stroke : stroke;
                    Require(Mathf.Abs(p.y-idle-rise)<.0001f,asset+" suspension overran a stop");
                    float gap=shoes.Min(t=>(t.localPosition-p).magnitude)-run.Radius;
                    Require(gap>=-.001f && gap<.04f,asset+" track lost contact with a wheel");
                }
                for (int i=0;i<shoes.Length;i++)
                {
                    float chord=(shoes[i].localPosition-shoes[(i+1)%shoes.Length].localPosition).magnitude;
                    Require(Mathf.Abs(chord-v.Pitch)<.003f,asset+" open or bunched track shoes");
                }
            }
        }

        static void Departures(FieldView.VehicleRig rig,Role role,string asset)
        {
            Require(!rig.HasLaunch(0),asset+" appeared to fire at spawn");
            if (!Profile.Armored(role))
            {
                Require(!rig.Emitter,asset+" unexpected moving barrel");
                return;
            }
            Require(rig.Emitter && rig.Cradle && rig.Turret && rig.Emitter.parent==rig.Cradle &&
                rig.Cradle.parent==rig.Turret,asset+" missing turret linkage");
            rig.Body.SetPositionAndRotation(new Vector3(124,7,116),Quaternion.Euler(9,44,-6));
            rig.Turret.localRotation=Quaternion.Euler(0,-73,0);
            rig.Cradle.localRotation=Quaternion.Euler(7,0,0);
            // The mesh generator places the emitter pivot on the open end.
            var tip=rig.Emitter.position;
            var bore=(tip-rig.Cradle.position).normalized;
            rig.Recoil(0,.12f);
            var from=rig.Emitter.position;
            Require((from-tip+bore*.12f).magnitude<.001f && Vector3.Dot(rig.Bore,bore)>.9999f &&
                rig.HasLaunch(0) && (rig.LaunchAt(0)-from).magnitude<.001f,asset+" round missed the sliding tip");

            // A moving flash, the tracer already away and a second round must
            // keep their own positions through a turn and recoil recovery.
            rig.Body.position+=Vector3.right;
            rig.Turret.localRotation=Quaternion.Euler(0,15,0);
            rig.Recoil(0,.03f);
            Require((rig.Muzzle-rig.Emitter.position).magnitude<.001f && (rig.Muzzle-from).magnitude>.5f &&
                (rig.LaunchAt(0)-from).magnitude<.001f,asset+" departure followed the moving muzzle");
            rig.Recoil(5,0);
            Require(rig.HasLaunch(0) && (rig.LaunchAt(0)-from).magnitude<.001f && rig.HasLaunch(5) &&
                rig.LaunchAt(5)==rig.Muzzle,asset+" burst overwrote the previous departure");
            rig.Recoil(Shot.RetentionTicks+1,.05f);
            Require(!rig.HasLaunch(0) && rig.HasLaunch(5),asset+" stale departure after slot reuse");
        }

        static void PlateMarks(FieldView.VehicleRig rig,string asset)
        {
            Require(rig.Plates!=null,asset+" missing impact markers");
            var turret=rig.Turret;
            Vector3 Marker(string name) => rig.Body.Find(asset+"_Hit"+name).localPosition;
            var min=Marker("TurretMin");
            var max=Marker("TurretMax");
            var aim=turret.TransformPoint((min+max)*.5f-turret.localPosition);
            var from=aim+turret.right*20;
            var shot=new Shot(from,aim,1,7,true,true,Weapon.Autocannon,Strike.Armor);
            FieldView.HullSurface(rig,shot,from,out var point,out var face);
            Require((point-aim-turret.right*Mathf.Abs(max.x-min.x)*.5f).magnitude<.001f && Vector3.Dot(face,turret.right)>.999f,
                asset+" posed shot missed the turned turret");

            var fixedHit=new Shot(from,aim+turret.right*3,1,8,true,true,Weapon.Autocannon,Strike.Armor,
                path:new ShotPath { Normal=rig.Body.right });
            FieldView.HullSurface(rig,fixedHit,from,out var at,out var normal);
            Require(at==fixedHit.Impact && normal==fixedHit.ImpactNormal,asset+" moved a simulated impact");
            FieldEffects.MarkHull(rig,fixedHit,normal,.48f);
            var mark=rig.ContactPoint;
            turret.Rotate(0,90,0);
            Require(rig.ContactTick==fixedHit.LandingTick && (mark-point).magnitude<.05f &&
                (rig.ContactPoint-mark).magnitude>.5f,asset+" scar did not follow the turret");

            min=Marker("TrackLMin");
            max=Marker("TrackLMax");
            var track=(min+max)*.5f;
            aim=rig.Body.TransformPoint(track);
            from=aim+rig.Body.right*(Mathf.Sign(track.x)*20);
            shot=new Shot(from,aim,1,15,true,true,Weapon.Autocannon,Strike.Armor);
            FieldView.HullSurface(rig,shot,from,out point,out face);
            FieldEffects.MarkHull(rig,new Shot(shot,from,point),face,.48f);
            mark=rig.ContactPoint;
            turret.Rotate(0,90,0);
            Require(Mathf.Abs((point-aim).magnitude-Mathf.Abs(max.x-min.x)*.5f)<.001f &&
                rig.ContactPart==rig.TrackFrame && (mark-point).magnitude<.05f && mark==rig.ContactPoint,
                asset+" scar left the outer track face");
        }

        // Exercise the imported hierarchy through work, a pause, and stowing
        // while moving. A missing parent can look fine in the rest pose.
        static void Deployment(Battlefield map,Profile model,FieldView.VehicleRig rig,Transform body,string asset)
        {
            var role=model.Family;
            var unit=new Section(0,1,model,"Rig",map.Yard,-1,map,0).Leader;
            body.position=unit.Position.World(map.Natural(unit.Position));
            var moving=role switch {
                Role.Mole=>rig.Stick,
                Role.IFV=>rig.Gate,
                Role.Hauler=>body.Find(asset+(model==Profile.FieldBus?"_Mast":"_Bow_Detail")),
                _=>body.Find(asset+"_Step_Detail")
            };
            Require(moving,asset+" missing deployment joint");
            unit.Team.Reserve=1;
            unit.Duty=Duty.Moving;
            rig.Deploy(role,new Motion(unit,1,0),0,0,false,map);
            var home=moving.localRotation;
            var position=moving.localPosition;
            unit.Duty=Duty.Working;
            unit.Team.Reserve=0;
            var work=new Motion(unit,1,1);
            float swing=0;
            for (int i=0;i<144;++i)
            {
                rig.Deploy(role,work,1f/30,0,true,map);
                swing=Mathf.Max(swing,Quaternion.Angle(home,moving.localRotation));
            }
            Require(swing>5,$"{moving.name} never moved");
            if (role==Role.Mole)
            {
                // Leave the pad and aim at a cut beside the tracks for one full stroke.
                var cut=unit.Position+Vector2.right*6;
                unit.Team.Work=new Assignment { Type=Works.Trench, Start=cut };
                work=new Motion(unit,1,2);
                var scale=rig.Boom.localScale;
                var dump=Vector3.zero;
                float peak=0;
                for (int i=0;i<144;++i)
                {
                    var before=rig.Cab.localRotation;
                    rig.Deploy(role,work,1f/30,0,true,map);
                    Require(Quaternion.Angle(before,rig.Cab.localRotation)<=rig.Spec.Slew/30+.01f &&
                        rig.Boom.localScale==scale,asset+" cab snapped or boom changed length");
                    if (rig.Spill<=peak) continue;
                    peak=rig.Spill;
                    dump=rig.Bucket.position;
                }
                var wrist=rig.Bucket.position;
                Require(peak>0 && dump.y>wrist.y && (dump.Ground()-cut).magnitude>1 &&
                    rig.Spill==0 && (wrist.Ground()-cut).magnitude<.1f,asset+" failed to lift, dump and return to the cut");
                var wear=new FieldView.FieldWear();
                wear.Observe(map,unit.Key,role,work,0,0,rig.Track);
                wear.Observe(map,unit.Key,role,work,4,1,rig.Track);
                Require(wear.Bucket.Dirt>0 && wear.First.Grade==0 && wear.Second.Grade==0,
                    asset+" did not keep excavated soil on the bucket alone");
            }
            if (rig.LeftDoor)
            {
                var left=rig.LeftDoor.localRotation*Vector3.right;
                var right=rig.RightDoor.localRotation*Vector3.right;
                Require(Vector3.Dot(left,right)<-.65f && left.z*rig.LeftDoor.localPosition.x<0 &&
                    right.z*rig.RightDoor.localPosition.x<0,asset+" panels failed to open away from one another");
            }
            if (rig.Canopy)
            {
                // Both the canvas and the cargo net retract along the bed.
                // Their rollers sit at different heights above the deck.
                float start=rig.Canopy.localPosition.z;
                float run=Mathf.Abs(position.z-start);
                Require(run>3.9f && Mathf.Abs(moving.localPosition.z-start)<run*.08f &&
                    (position-moving.localPosition).magnitude>4,
                    model.Model+" roller left over empty bed");
            }
            var held=moving.localRotation;
            float phase=rig.DigCycle;
            if (rig.Gate) rig.Gate.hasChanged=false;
            if (rig.Canopy) rig.Canopy.hasChanged=false;
            rig.Deploy(role,work,0,0,true,map);
            Require(Quaternion.Angle(held,moving.localRotation)<.1f && rig.DigCycle==phase,$"{moving.name} moved on pause");
            Require((!rig.Gate || !rig.Gate.hasChanged) && (!rig.Canopy || !rig.Canopy.hasChanged),
                asset+" rewrote a stationary gate or canvas on pause");
            if (rig.Cab)
            {
                // Interrupt a new job while the cab still faces the previous cut.
                unit.Team.Work=null;
                rig.Deploy(role,new Motion(unit,1,3),1f/30,0,true,map);
            }
            unit.Duty=Duty.Moving;
            unit.Team.Reserve=1;
            for (int i=0;i<60;++i) rig.Deploy(role,new Motion(unit,1,4),1f/30,0,true,map);
            if (rig.Cab)
                Require(rig.Cab.localRotation==Quaternion.identity && rig.Work==0 && rig.Spill==0 && rig.DigCycle==0,
                    asset+" interrupted excavator did not finish stowing");
            if (rig.LeftDoor)
                Require(Quaternion.Angle(Quaternion.identity,rig.LeftDoor.localRotation)<.1f &&
                    Quaternion.Angle(Quaternion.identity,rig.RightDoor.localRotation)<.1f,asset+" doors failed to latch");
            Require(Quaternion.Angle(home,moving.localRotation)<.1f && (position-moving.localPosition).magnitude<.001f,
                $"{moving.name} failed to stow");
        }

        static void YardLeg()
        {
            var nav=new Routes();
            var path=new System.Collections.Generic.List<Vector2>();
            var a=new Vector2(30.5f,40.5f);
            var b=a+Vector2.right*40;
            nav.Block((a+b)*.5f,4,Travel.Wheel);
            Require(nav.YardRoute(a,b,path) && path.Count>1,"missing yard detour");
            int searches=nav.Searches;
            var bend=path[0];
            path.Clear();
            Require(nav.YardRoute(a,b,path) && path[0]==bend && nav.Searches==searches,"lost shared yard leg");
            nav.Block(bend,1,Travel.Wheel);
            Require(nav.YardRoute(a,b,path) && path[0]!=bend && nav.Searches>searches,"reused a blocked yard leg");
        }

        static void Samples(Battlefield map)
        {
            Person Unit(Role role) => new Section(0,1,role,"Sample",map.Yard,-1,map,0).Leader;
            var carrier=Unit(Role.Warden);
            var pose=new Motion(carrier,1,0);
            Require(pose.Wear==0 && pose.DamageTick==-1,"new carrier already damaged");
            carrier.ResolveInjury(map,true,0,12);
            carrier.Target=Unit(Role.Line);
            carrier.ShotFacing=Vector2.left;
            carrier.FireUntil=20;
            pose=new Motion(carrier,1,13);
            Require(!pose.Dead && pose.DamageTick==12 && Mathf.Approximately(pose.Wear,1f/Profile.Durability(carrier.Team.Role)) &&
                pose.InjuryTick==-1 && pose.ActionFacing==Vector2.left,"first damage or gesture lost");
            Require(new Motion(carrier,1,20).ActionFacing==Vector2.zero,"idle vehicle revealed a heading");
            carrier.Wound(false,21,damage:Profile.Durability(carrier.Team.Role)-2);
            carrier.Wound(false,22);
            carrier.Wound(false,23);
            pose=new Motion(carrier,1,24);
            Require(pose.Dead && pose.Wear==1 && pose.DamageTick==22 && !carrier.Mobile &&
                !carrier.WreckExpired(22+Person.WreckTicks-1) && carrier.WreckExpired(22+Person.WreckTicks),
                "wreck timestamp or lifetime changed");

            var truck=Unit(Role.Hauler);
            truck.Team.Reserve=0;
            Require(!new Motion(truck,1,0).Loaded,"empty cargo mesh");
            truck.Team.Reserve=1;
            Require(new Motion(truck,1,1).Loaded,"missing cargo mesh");
            truck.Wound(false,2);
            Require(!new Motion(truck,1,2).Loaded && truck.Team.Reserve==0,"lost cargo retained");
            var parked=new Motion(map.Yard,Vector2.right,0,Freight.Loading,false,idle:true);
            var loading=new Motion(map.Yard,Vector2.right,0,Freight.Loading,false);
            Require(parked.Pose==Duty.Waiting && !parked.Transferring && loading.Transferring,
                "idle truck staged a transfer");
            var offline=new Motion(map.Yard,Vector2.right,4,Freight.Outbound,true,idle:true);
            Require(offline.Speed==0 && offline.Pose==Duty.Waiting && offline.Loaded && !offline.Transferring,
                "Stopped schedule replayed the last leg or discarded cargo");
            var turned=new SupplyRun(map.Yard);
            turned.Retarget(map.Yard+Vector2.right,map.Yard);
            turned.TurnedBack=true;
            turned.Cargo=24;
            Require(turned.State==Freight.Homebound && turned.Loaded,"Turned-back truck lost its visible cargo");
            turned.Cargo=0;
            Require(!turned.Loaded,"Empty truck kept a returned load");
            Require(FieldView.VehicleRig.Hinge(0)==0 && FieldView.VehicleRig.Hinge(1)==1 &&
                FieldView.VehicleRig.Hinge(.46f) is >.2f and <.8f && FieldView.VehicleRig.Hinge(.87f)>1,
                "service gate lost its swing or its stop");
        }

        static void FiniteLoads()
        {
            var game=new Skirmish(Vale.Load());
            var at=game.Map.Yard;
            var foot=game.StageCheck(-1,Role.Line,at+Vector2.right*18).Leader;
            var hull=game.StageCheck(-1,Role.IFV,at+Vector2.right*32).Leader;
            foreach (var model in Profile.Orders)
            {
                if (Profile.Retired(model.Family) || !Profile.Armored(model.Family) && !Profile.Battery(model.Family)) continue;
                var unit=game.StageCheck(1,model,at);
                var card=game.Groups[unit.Id];
                var p=unit.Leader;
                int capacity=model.PersonalStores, cost=model.RoundCost;
                Require(capacity>0 && p.Ammo==capacity && !card.LowAmmo,model.Name+" missing its first load");
                p.Target=hull;
                for (int i=0;i<capacity;i++)
                {
                    Require(p.SpendRound() && p.Ammo==capacity-i-1,model.Name+" free or missing round");
                    Require(p.LastBlast==(i>=capacity-model.BlastCapacity),model.Name+" switched rounds early");
                }
                Require(!p.SpendRound() && p.Ammo==0 && !card.EmptyAmmo && unit.Reserve==model.Cargo,
                    model.Name+" fired on empty, consumed cargo or reported too early");
                game.Headquarters.Receive(new RollCall(unit,10),10);
                Require(card.EmptyAmmo && card.LowAmmo,model.Name+" masked an empty magazine");
                int stock=cost*capacity+cost-1;
                Require(p.ReloadVehicle(ref stock,cost-1)==0 && p.Ammo==0,model.Name+" accepted partial stores");
                Require(p.ReloadVehicle(ref stock,stock)==cost*capacity && stock==cost-1 &&
                    p.Ammo==capacity && p.BlastAmmo==model.BlastCapacity && card.EmptyAmmo,
                    model.Name+" lost stores or reported before delivery");
                game.Headquarters.Receive(new RollCall(unit,20),20);
                Require(!card.LowAmmo && unit.Reserve==model.Cargo,model.Name+" stayed low after refill");
                if (model.Family!=Role.Tank) continue;
                p.Target=foot;
                Require(p.SpendRound() && p.LastBlast,"wrong round for a foot contact");
                var first=game.StageShot(p,foot);
                p.Target=hull;
                Require(p.SpendRound() && !p.LastBlast,"failed to change rounds");
                var second=game.StageShot(p,hull);
                Require(first.BlastRound && !second.BlastRound,"target change altered an earlier flight");
                p.Target=foot;
                for (int i=1;i<model.BlastCapacity;i++) Require(p.SpendRound() && p.LastBlast,"lost Blast");
                Require(p.SpendRound() && !p.LastBlast && p.BlastAmmo==0,"no fallback for an empty Blast pool");
            }
        }

        // Use the live tick loop. StageShot alone bypasses the spending gate.
        static void LastBurst()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat);
            game.StageEncounter(0);
            var at=new Vector2(18.5f,120.5f);
            var team=game.StageCheck(1,Role.IFV,at);
            var actor=team.Leader;
            var target=game.StageCheck(-1,Role.Tank,at+Vector2.right*42);
            target.Leader.NextRound=int.MaxValue;
            actor.Ammo=2;
            int fired=0;
            void Observe()
            {
                for (int i=0;i<240;i++)
                {
                    game.Tick();
                    foreach (var shot in game.Shots)
                        if (shot.Tick==game.Ticks && shot.Side==1) ++fired;
                }
            }
            Observe();
            Require(fired==2 && actor.Burst==0 && actor.Ammo==0 && team.Reserve==team.Capacity,
                $"Short load fired {fired} times or consumed freight");
            int stores=3*team.Stats.RoundCost;
            actor.ReloadVehicle(ref stores,stores);
            Observe();
            Require(fired==5 && actor.Ammo==0 && stores==0 && team.Reserve==team.Capacity,
                $"Expected one fresh burst after service, got {fired-2} shots");
        }

        static void ArmorEngagements()
        {
            var game=new Skirmish(Vale.Load());
            var at=new Vector2(60.5f,120.5f);
            var tank=game.StageCheck(1,Role.Tank,at).Leader;
            var launcher=game.StageCheck(1,Role.AntiArmor,at+Vector2.up*12).People[0];
            var target=game.StageCheck(-1,Role.Tank,at+Vector2.right*40).Leader;
            var light=game.StageCheck(-1,Role.AFV,target.Position+Vector2.up*12).Leader;
            var foot=game.StageCheck(-1,Role.Line,target.Position+Vector2.down*12).Leader;
            float Chance(Person p,Person q,float distance=40) => game.VehicleEngagementChance(p,q,distance);
            float clear=Chance(tank,target), steady=Chance(launcher,target);
            Require(launcher.Launcher && steady>.5f && clear>.5f && clear<1 &&
                Chance(tank,target,tank.Range)<clear && Chance(launcher,target,launcher.Range)<steady,
                "single shots lost their useful range or distance falloff");
            float effective=Chance(launcher,target,Person.AntiArmorEffective);
            Require(steady>effective && effective>Chance(launcher,target,launcher.Range) &&
                Chance(tank,foot,tank.Range)/Chance(tank,foot)<Chance(tank,target,tank.Range)/clear,
                "launcher envelope or relative loss of accuracy on small targets ignored");
            Require(clear>Chance(tank,light) && Chance(tank,light)>Chance(tank,foot),"target size ignored");
            tank.Velocity=Vector2.right*tank.Team.Stats.Speed;
            launcher.Strain=.5f;
            Require(Chance(tank,target)<clear && Chance(launcher,target)<steady,"motion or pressure ignored");

            void Hit(Person victim,Weapon weapon,bool blast=false)
            {
                var shot=new Shot(at.World(1),victim.Position.World(1),-victim.Team.Side,game.Ticks,true,true,weapon,
                    Strike.Armor,blastRound:blast);
                game.Impact(shot,victim,null,false);
            }
            float before=Chance(target,tank);
            Hit(target,Weapon.Cannon,true);
            Require(target.Injuries==2 && Chance(target,tank)<before,"Blast fallback or hit reaction lost");
            Hit(target,Weapon.Launcher);
            Require(target.Mobile && target.Injuries==9,"launcher failed to damage a surviving tank");
            Hit(target,Weapon.Cannon);
            Require(target.Mobile && target.Injuries==17,"mixed hits lost their distinct damage");
            Hit(target,Weapon.Cannon);
            Require(target.Health==Condition.Dead && target.Injuries==Profile.Durability(Role.Tank),
                "Punch missed the final loss or counted excess damage");
            Hit(tank,Weapon.Cannon);
            Require(tank.Mobile && tank.Injuries==8 && tank.DamageTick==game.Ticks,
                "opposing Punch failed to damage a fresh tank without destroying it");
            Hit(light,Weapon.MountedGun);
            Require(light.Injuries==0 && light.DamageTick<0,"Machine gun penetrated the hull or shook the gunner");
            Hit(light,Weapon.Cannon);
            Require(light.Mobile && light.Injuries>0,"fresh light armor lost on first hit");
            Hit(light,Weapon.Autocannon);
            Require(light.Health==Condition.Dead,"damaged light armor immune to burst fire");
        }

        static void MountedGuns()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            foreach (var faction in new[]{Faction.Union,Faction.Frontier,Faction.FreeTowns})
            foreach (var role in new[]{Role.Warden,Role.AFV})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:faction));
                var at=new Vector2(60.5f,120.5f);
                var team=game.StageCheck(1,role,at);
                var p=team.Leader;
                var gun=team.Vehicle.Gun;
                var target=game.StageCheck(-1,Role.Line,at+Vector2.right*36).Leader;
                var armor=game.StageCheck(-1,Role.Tank,at+Vector2.down*20).Leader;
                Require(p.DirectWeapon(target.Team.Stats) && !p.DirectWeapon(armor.Team.Stats) &&
                    p.DirectWeapon(Profile.Roster[(int)Role.Hauler]),role+" confused soft and hard targets");
                p.Acquire(target,game.Ticks);
                p.Track(game.Map,game.Ticks,game);
                var lay=new Motion(p,1,game.Ticks);
                Require(lay.Aiming && lay.GunSlope<0,role+" roof gun did not depress toward the infantry");
                int stock=team.Reserve;
                p.PersonalFeed.Loaded=2;
                for (int i=0;i<2;i++)
                {
                    Require(p.SpendRound(),"Missing machine gun ammunition");
                    var shot=game.StageShot(p,target);
                    Require(shot.Weapon==Weapon.MountedGun && shot.Travelling && shot.Charge==null &&
                        shot.Muzzle.y>team.Vehicle.Plates.Hull.max.y && shot.ArmorDamage==0,
                        $"{faction} {role} launched an explosive or buried round at {shot.Muzzle}");
                    if (i==0) Require(p.NextRound==game.Ticks+gun.IntervalTicks,"Wrong burst spacing");
                }
                int resume=p.NextRound;
                Require(team.Reserve==stock && p.Burst==0 && !p.Ready(resume-1) &&
                    resume>=game.Ticks+Magazine.Size(role,true).swap,"Belt change consumed freight or skipped the pause");
                p.AdvanceReload(resume);
                Require(p.Ready(resume) && p.PersonalFeed.Loaded>0,"Gun failed to feed after changing belts");
                var low=p.Position.World(.08f);
                game.Blast(new Grenade(low,low,-1,game.Ticks-Grenade.Fuse),null);
                Require(p.Injuries==(role==Role.AFV ? 0 : 1),$"{faction} {role} low burst did {p.Injuries}");
                var high=p.Position.World(1.5f);
                game.Blast(new Grenade(high,high,-1,game.Ticks-Grenade.Fuse),null);
                Require(p.Injuries==(role==Role.AFV ? 1 : 2),"Cab unreasonably protected by the blast floor");
            }
        }

        static void Turrets()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            foreach (var role in new[]{Role.Tank,Role.IFV,Role.AFV,Role.Warden})
            {
                var game=new Skirmish(flat);
                var at=new Vector2(60.5f,120.5f);
                var unit=game.StageCheck(1,role,at).Leader;
                unit.Facing=Vector2.right;
                bool mg=unit.Team.Stats.MountedGun;
                var rear=game.StageCheck(-1,mg ? Role.Line : Role.Tank,at-Vector2.right*36);
                var near=game.StageCheck(-1,mg ? Role.Tank : Role.Line,at+Vector2.down*16);
                foreach (var p in rear.People.Concat(near.People)) p.NextRound=int.MaxValue;
                bool turned=false,moved=false;
                for (int i=0;i<160;i++)
                {
                    // Control reload timing only; TankGun checks the real cadence.
                    if (i==100) Require(unit.Accept(game.Map,at+Vector2.up*32,1),role+" route failed");
                    unit.NextRound=i<100 || turned && unit.Velocity.sqrMagnitude<1 ? int.MaxValue : 0;
                    var facing=unit.Facing;
                    game.Tick();
                    if (i>=12) Require(unit.Target?.Team==rear,role+" dropped the rear target for a closer "+near.Role);
                    float arc=Vector2.Angle(unit.PreviousTurret,unit.TurretFacing);
                    Require(arc<=unit.Team.Vehicle.Gun.Traverse*Skirmish.Step+.01f,role+" turret snapped");
                    if (unit.FireUntil!=game.Ticks+Person.FireGestureTicks) continue;
                    Require(Vector2.Angle(unit.TurretFacing,unit.Target.Position-unit.Position)<.1f,role+" fired off axis");
                    turned|=Vector2.Angle(facing,unit.Facing)>.1f;
                    moved|=unit.Velocity.sqrMagnitude>=1;
                    if (turned && moved) break;
                }
                Require(turned && moved,$"{role} fired while turning: {turned}, moving: {moved}");
            }
        }

        static void Reports()
        {
            var game=new Skirmish(Vale.Load());
            var team=game.StageCheck(1,Role.Warden,game.Map.Yard);
            var group=game.Groups[team.Id];
            team.NextReport=1000;
            team.Leader.Wound(false,game.Ticks);
            Require(!group.Damaged && group.Hull==Profile.Durability(team.Role) && team.NextReport==game.Ticks+1,
                "damage skipped radio delay or failed to request a report");
            for (int i=0;i<80 && !group.Damaged;i++) game.Tick();
            Require(group.Ready && group.Damaged && group.Hull==Profile.Durability(team.Role)-1 && group.Wounded==0,
                "vehicle damage missing or counted as a human casualty");

            foreach (var role in new[]{Role.Hauler,Role.IFV,Role.AFV})
            {
                var carrier=game.StageCheck(1,role,game.Map.Yard);
                carrier.Reserve=0;
                carrier.Leader.Position=game.Company.Sites[0].Position;
                game.Company.Sites[0].Ammo=100;
                game.Distribute(game.Company);
                var pose=new Motion(carrier.Leader,1,game.Ticks);
                Require(carrier.Reserve>0 && pose.Loaded==(role==Role.Hauler) && pose.Transferring &&
                    !new Motion(carrier.Leader,1,game.Ticks+Production.TicksPerSecond).Transferring,
                    $"{role} parked resupply gesture missing or never released");
                Require(new PersonReport(carrier.Leader,game.Ticks).Transferring &&
                    !new PersonReport(carrier.Leader,game.Ticks+Production.TicksPerSecond).Transferring,
                    $"{role} transfer report and visible activity disagree");
            }
        }

        static void OpeningFreight()
        {
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest,teamCount:4));
            int due=DeliverySchedule.First*Production.TicksPerSecond;
            foreach (var army in game.Armies)
            {
                var trip=army.Inbound;
                for (int t=0;t<due;++t)
                {
                    trip.Advance(game);
                    Require(!trip.Blocked,"opening vehicles blocked "+army.Side);
                    foreach (var team in game.Teams(army.Side))
                        if (team.Stats.Travel==Travel.Wheel)
                            Require(!Routes.Overlap(Role.Hauler,trip.Position,trip.Direction,
                                team.Role,team.Leader.Position,team.Leader.Facing),"opening delivery clipped "+team.Call);
                }
                Require(trip.Deliveries==1,"missed opening handover");
            }
            var parked=game.Teams(-1)[2].Leader;
            var run=game.Company.Inbound;
            parked.Position=run.Position+run.Direction*7;
            parked.Facing=run.Direction;
            Require(!run.Advance(game) && run.Blocked && run.Speed==0,"ignored parked opponent overhang");
            var roads=game.Map.Routes;
            roads.Deliveries.Add(run);
            var outside=run.Position+run.Direction*9;
            Require(!roads.WreckStep(new SupplyRun(outside).Driver,outside,-run.Direction,
                parked.Position,-run.Direction),"moving driver entered stopped delivery");
            parked.Position=game.Map.Opposite;
            run.Advance(game);
            Require(!run.Blocked,"departing truck stayed blocked after clearance");

            var origin=game.Company.Yard;
            Vector2? pad=null;
            for (int n=0;n<=81;n++)
            {
                pad=roads.LoadingPad(origin,game);
                if (!pad.HasValue) break;
            }
            Require(!pad.HasValue && SupplyRun.Dispatch(game,origin,origin+new Vector2(3,12))==null,
                "exhausted yard handed out an occupied pad");

            game=new Skirmish(Vale.Load());
            var waiting=new Site { Type=Works.ForwardBase,Position=game.Company.Yard+Vector2.right*70,
                Name="Pending base",Lost=true,Capture=1,AwaitingTruck=true };
            game.Sites.Add(waiting);
            Require(Skirmish.BaseReach(waiting)==50 && Skirmish.BaseReach(game.Sites[0])==60,
                "pending truck changed construction reach");
            for (int i=0;i<10;i++) game.Tick();
            Require(waiting.Run==null && waiting.AwaitingTruck,"lost site accepted or forgot pending truck");
            waiting.Capture=0;
            waiting.Lost=false;
            for (int i=0;i<10;i++) game.Tick();
            Require(waiting.Run!=null && !waiting.AwaitingTruck,"recaptured site failed to dispatch");
        }

        static void Traffic(Skirmish game)
        {
            var team=game.Teams(1)[2];
            var vehicle=team.Leader;
            game.Tick();
            var traffic=game.Map.Routes.Traffic;
            Require(traffic.Contains(vehicle.Driver),"live driver missing");
            int count=game.Company.Count;
            vehicle.Position=game.Map.Opposite;
            Require(game.FindBay(game.Company,Role.Hauler,out var at),"no open bay");
            vehicle.Position=vehicle.Previous=at;
            Require(!game.FindBay(game.Company,Role.Hauler,out var occupied) || occupied!=at,"spawned through driver");
            vehicle.Wound(false,game.Ticks,Profile.Durability(team.Role));
            Require(!game.FindBay(game.Company,Role.Hauler,out var alternate) || alternate!=at,"spawned through a fresh wreck");
            game.Tick();
            Require(team.Wiped && game.Company.Count==count-1 && traffic.Contains(vehicle.Driver) &&
                vehicle.Driver.Wreck && !vehicle.Driver.Moving && vehicle.Position==at,"wreck moved, held its slot or vanished from traffic");
            game.Map.Routes.Block(at,1,Travel.Wheel);
            game.Tick();
            Require(vehicle.Scrapped && !traffic.Contains(vehicle.Driver) && vehicle.Position==at &&
                new Motion(vehicle,1,game.Ticks).Recovered,"new works left a wreck inside their footprint");

            game=new Skirmish(Vale.Load());
            var f=game.Company;
            Require(game.FindBay(f,Role.Hauler,out var bay),"no clear muster plot");
            void WreckAt(Vector2 point)
            {
                // Keep the next friendly truck's ID and spawn heading fixed across expiry.
                var hull=game.StageCheck(-1,Role.Hauler,point).Leader;
                hull.Position=hull.Previous=point;
                hull.Wound(false,game.Ticks);
            }
            var recruit=new Production { Source=f.Sites[0], Role=Role.Hauler, MainApproach=f.Inbound.Approach };
            Require(game.TryExit(f,recruit,out _),"no clear recruit exit");
            var gate=recruit.Start(0);
            WreckAt(bay);
            WreckAt(gate);
            var spur=new DeliverySchedule(f.Yard);
            int due=DeliverySchedule.First*Production.TicksPerSecond;
            for (int i=0;i<due;i++) spur.Advance();
            WreckAt(spur.Position);
            var incoming=new DeliverySchedule(f.Yard);
            for (int i=0;i<due;i++) incoming.Advance(game);
            Require(incoming.Blocked && incoming.Deliveries==0 && incoming.Speed==0 && incoming.Position!=spur.Position,
                "incoming freight drove through a wreck or credited the load");
            int held=incoming.UnloadLeft;
            float frozen=incoming.TripTick(0);
            Require(!incoming.Advance(game) && incoming.Blocked && incoming.UnloadLeft==held,
                "blocked convoy advanced its delivery clock");
            Require(incoming.TripTick(.75f)==frozen,"delivery moved between blocked ticks");
            while (game.Ticks<Person.WreckTicks-1) game.AdvancePoseClock();
            Require(!game.FindBay(f,Role.Hauler,out var other) || other!=bay,"wreck released the bay early");
            Require(!game.TryExit(f,recruit,out _) || recruit.Start(0)!=gate,"recruits spawned through a wreck");
            game.AdvancePoseClock();
            Require(game.FindBay(f,Role.Hauler,out var reopened) && reopened==bay,"expired wreck kept the bay");
            Require(game.TryExit(f,recruit,out _) && recruit.Start(0)==gate,"expired wreck kept the recruit gate");
            incoming.Advance(game);
            Require(!incoming.Blocked && incoming.UnloadLeft==held-1,"convoy clock did not resume with the road");
            Require(incoming.TripTick(0)==frozen && incoming.TripTick(1)==frozen+1,
                "delivery jumped when the road reopened");
            for (int i=0;i<due && incoming.Deliveries==0;i++) incoming.Advance(game);
            Require(incoming.Deliveries==1 && incoming.Position==spur.Position,"freight failed to resume after expiry");
        }

        static void UnloadingBay()
        {
            // The bay facing home is reachable only through the far end of a
            // long yard. There are other bays just outside its two side walls.
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.home=new Vector2(35,130);
            var map=new Battlefield(layout);
            var site=new Vector2(201.5f,40.5f);
            var run=new SupplyRun(map,site,new Vector2(152.5f,52.5f));
            var door=site-Vector2.right*9.5f;
            var wall=site-Vector2.right*12;
            for (int y=-3;y<=3;++y) map.Routes.Block(wall+Vector2.up*y,.51f,Travel.Wheel);
            for (int x=1;x<=30;++x)
            for (int sign=-1;sign<=1;sign+=2)
                map.Routes.Block(wall+new Vector2(x,sign*3),.51f,Travel.Wheel);
            Require(map.Routes.Reachable(run.Position,door,Travel.Wheel) &&
                !map.Routes.OpenSegment(run.Position,door,Travel.Wheel),"detour fixture needs a reachable, indirect bay");
            int searches=map.Routes.Searches;
            for (int i=0;i<80 && !run.Moving;i++) run.Tick(map);
            Require(run.Moving && run.Road.Count>1,"no accessible unloading bay");
            float distance=0;
            for (int i=1;i<run.Road.Count;i++)
            {
                Require(map.Routes.OpenSegment(run.Road[i-1],run.Road[i],Travel.Wheel),"bay shortcut crossed a wall");
                distance+=Vector2.Distance(run.Road[i-1],run.Road[i]);
            }
            Require(distance<45 && Mathf.Abs(Vector2.Distance(run.Road[^1],site)-9.5f)<.01f &&
                map.Routes.Searches-searches<=4,$"needless {distance:F1} m unloading detour or excessive searches");
        }

        static void YardLift()
        {
            // The same two skids land separately in either direction. A
            // stationary skid is silent even if paused at the transfer point.
            for (int trip=0;trip<3;trip++)
            {
                bool pickup=trip==2;
                var before=new FieldView.FreightPose(pickup ? 1 : 0,trip==0,pickup);
                int rear=0,front=0;
                for (int i=1;i<=80;i++)
                {
                    var after=new FieldView.FreightPose(pickup ? 1-i/80f : i/80f,trip==0,pickup);
                    if (FieldView.FreightPose.Landed(before.BackAcross,after.BackAcross)) rear++;
                    if (FieldView.FreightPose.Landed(before.FrontAcross,after.FrontAcross)) front++;
                    Require(!FieldView.FreightPose.Landed(after.BackAcross,after.BackAcross),"stationary skid sounded");
                    before=after;
                }
                Require(rear==1 && front==1,"missing or repeated landing during a freight transfer");
            }
            var game=new Skirmish(Vale.Load());
            var stop=new FieldView.FreightStop();
            int due=DeliverySchedule.First*Production.TicksPerSecond;
            for (int i=0;i<due-10;i++) game.Tick();
            stop.Sample(game,null,.5f);
            var pose=stop.Pose;
            Require(stop.Handling && !stop.Received && game.Inbound.Deliveries==0 &&
                pose.BackAcross>pose.FrontAcross && pose.Weight is >0 and <1 && pose.Raise==1,
                "scheduled freight did not cross the gate in stages");
            var reentry=new FieldView.FreightStop();
            reentry.Sample(game,null,.5f);
            stop.Sample(game,null,.5f);
            Require(reentry.Pose.BackAcross==pose.BackAcross && stop.Pose.FrontAcross==pose.FrontAcross,
                "re-entry or pause advanced a skid");
            game.Sites[0].Lost=true;
            float stopped=game.Inbound.UnloadProgress(1);
            game.Tick();
            Require(game.Inbound.UnloadProgress(0)==stopped && game.Inbound.UnloadProgress(.75f)==stopped,
                "offline handover advanced between frames");
            reentry.Sample(game,null,.5f);
            Require(!reentry.Handling && !reentry.Received,"offline yard still unloading");
            game.Sites[0].Lost=false;
            var bay=stop.Bay;
            for (int i=0;i<10;i++) game.Tick();
            stop.Sample(game,null,0);
            Require(stop.Received && !stop.Handling && stop.Pose.Weight==0 && game.Inbound.Deliveries==1,
                "yard handover missed the delivery tick");
            for (int i=0;i<40;i++) game.Tick();
            stop.Sample(game,null,0);
            Require(stop.Received && stop.Pose.Raise==0 && stop.Pose.Roll>0 && stop.Bay==bay &&
                game.Inbound.Position!=bay,"received freight followed the departing truck");
            for (int i=0;i<80;i++) game.Tick();
            stop.Sample(game,null,0);
            Require(!stop.Handling && !stop.Received,"old shipment replayed after leaving the yard");
        }

        static void FreightLoss()
        {
            // Same open road as RoadChecks, away from either side's starting units.
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.home=new Vector2(35,130);
            var game=new Skirmish(layout);
            var site=new Site { Name="Freight check", Type=Works.ForwardBase, Position=new Vector2(225,40.5f) };
            var run=site.Run=SupplyRun.Dispatch(game,site.Position,new Vector2(152.5f,52.5f));
            Require(run!=null,"no initial freight pad");
            game.Sites.Add(site);
            game.Sites[0].Ammo=480;
            var home=run.Position;
            var stop=new FieldView.FreightStop();
            bool pickup=false,unload=false;
            void Until(Freight phase)
            {
                for (int i=0;i<1200 && run.State!=phase;i++)
                {
                    game.Tick();
                    stop.Sample(game,run,.5f);
                    if (!stop.Handling || stop.Pose.Weight is <=0 or >=1) continue;
                    pickup|=run.State==Freight.Loading && !run.Loaded && run.Cargo>0;
                    unload|=run.State==Freight.Unloading && run.Loaded && site.Ammo==0 && !stop.Received;
                }
                Require(run.State==phase,$"expected {phase}, got {run.State} at {run.Position}");
            }
            void Loss()
            {
                var point=run.Position.World(0);
                game.Blast(new Grenade(point,point,-1,game.Ticks-Grenade.Fuse),null);
            }

            Until(Freight.Unloading);
            Require(pickup && stop.Handling && !stop.Received,"missing pickup or premature drop");
            Require(run.Loaded && run.Cargo==120 && run.DamageTick==-1 && site.Ammo==0,"premature credit");
            int tick=game.Ticks;
            Loss();
            game.Tick();
            Loss();
            stop.Sample(game,run,.5f);
            Require(!stop.Handling && !stop.Received,"destroyed load reached the lift");
            Require(run.Wrecked && run.DamageTick==tick && run.Cargo==0 && !run.Loaded && !run.Moving &&
                !run.Linked && run.Speed==0 && game.Map.Routes.Traffic.Contains(run.Driver) && run.Driver.Wreck &&
                !run.Driver.Moving,"lost truck missing from traffic or still moving");
            for (int i=1;i<SupplyRun.ReplacementTicks-1;i++) game.Tick();
            Require(run.Wrecked && run.ReplacementRemaining==1 && run.Deliveries==0 && site.Ammo==0 &&
                game.Inbound.Deliveries>0,"early recovery, phantom delivery or stopped edge schedule");
            game.Tick();
            Require(run.State==Freight.Loading && run.Position==home && run.Previous==home &&
                run.DamageTick==-1 && !run.Linked,"replacement did not restart at yard");
            int stores=game.Sites[0].Ammo;
            game.Tick();
            Require(game.Sites[0].Ammo==stores-120 && run.Cargo==120 &&
                game.Map.Routes.Traffic.Contains(run.Driver) && !run.Driver.Wreck,"replacement cargo or traffic registration");
            Until(Freight.Homebound);
            Require(unload && stop.Received && run.Deliveries==1 && run.Linked && site.Ammo==120 && run.Cargo==0,
                "missing partial unload or incorrect delivery credit");
            Loss();
            game.Tick();
            Require(!run.Linked && run.Wrecked && run.Deliveries==1 && site.Ammo==120,
                "return trip loss reverted a delivery or kept service active");
        }
    }
}
