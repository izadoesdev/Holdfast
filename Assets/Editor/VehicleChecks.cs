using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class VehicleChecks
    {
        internal static void Run()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            AircraftImports();
            Losses();
            GroundReaction();
            RunningGear(game);
            FleetOrders();
            SmokeTrail();
            Samples(game.Map);
            WitnessedLoss();
            PictureHistory();
            Turrets();
            RestingTurret();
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
            CartOnce();
        }

        // The first army that fields it.
        static Faction Owner(Profile model) => Enum.GetValues(typeof(Faction)).Cast<Faction>().FirstOrDefault(model.Serves);

        static void FleetOrders()
        {
            var layout=Vale.Load();
            foreach (var model in Profile.Orders)
            {
                if (Profile.Retired(model.Family) || model.Human || model.Attached) continue;
                var faction=Owner(model);
                var game=new Skirmish(layout,CheckStage.InTheYard(alder:faction));
                var f=game.Company;
                f.Personnel=40;
                var role=model.Family;
                var offer=f.RecruitOffer(role);
                f.Supplies=2*offer.cost;
                int start=f.Count, staff=f.Personnel;
                float cash=f.Supplies;
                Site pad=null;
                if (model.Helicopter)
                {
                    uint before=game.LanFingerprint();
                    Require(game.Enqueue(model)!=null && game.LanFingerprint()==before,model.Model+" ordered without a pad");
                    pad=game.Prebuild(Works.Helipad);
                    Require(pad!=null,model.Model+" missing helipad");
                }
                Require(game.Enqueue(role)==null && game.Enqueue(model)==null && f.Queue.Count==2 &&
                    f.Queue[1].Stats==model && f.Queue[1].Waiting,
                    model.Model+" lost its second order");
                Require(f.Queue[1].Name==model.OrderName(f.Faction,offer.mounted),model.Model+" queue label differs from the recruit card");
                game.CancelProduction(0);
                Require(!f.Queue[0].Waiting && f.Supplies==cash-offer.cost && f.Personnel==staff-offer.staff,
                    model.Model+" lost its place or price after refund");
                if (model.Helicopter)
                    Require(f.Queue[0].Source==pad && game.Enqueue(model,pad)==null && f.Queue.Count==2 &&
                        f.Queue[1].Source==pad && f.Queue[1].Waiting,model.Model+" lost the pad queue after refund");
                f.Queue[0].Left=1;
                game.Tick();
                Require(f.Count==start+(offer.mounted ? 2 : 1) && game.Groups[start].Stats==model,"arrival lost "+model.Model);
                var unit=game.Sections(1)[start];
                bool arrived=model.Helicopter ? unit.Leader.Flight!=null && !unit.Leader.Airborne && unit.Position==pad.Position :
                    unit.Leader.Walking;
                Require(unit.Stats==model && unit.Role==role && unit.Reserve==model.Cargo &&
                    arrived && new VisibleEnemy(unit.Leader,1,game.Ticks).Stats==model,
                    model.Model+" wrong capacity, motion or visual identity");
                if (model.Helicopter)
                {
                    // A parked aircraft holds the pad. Clear it by issuing a real flight order.
                    Require(f.Queue.Count==1 && !f.Queue[0].Waiting && !game.TryExit(f,f.Queue[0],out _) &&
                        game.Move(game.Groups[start],game.Map.Size.Center),model.Model+" failed pad handover");
                    int due=game.Ticks+f.Queue[0].Left;
                    while (game.Ticks<due && game.Winner==0 && Vector2.Distance(unit.Position,pad.Position)<=Landing.PadRadius)
                        game.Tick();
                    Require(unit.Leader.Airborne && Vector2.Distance(unit.Position,pad.Position)>Landing.PadRadius &&
                        f.Queue.Count==1,model.Model+" failed to clear the helipad");
                    f.Queue[0].Left=1;
                    game.Tick();
                    Require(f.Queue.Count==0 && f.Reserved==0 && f.Count==start+2 &&
                        game.Groups[^1].Stats==model && game.Sections(1)[^1].Position==pad.Position &&
                        !game.Sections(1)[^1].Leader.Airborne,model.Model+" missing second delivery on the cleared pad");
                }
                if (model.MountedGun)
                {
                    var squad=game.Teams(1)[0];
                    unit.Leader.Position=f.Yard+Vector2.up*60;
                    unit.Leader.StandDown(game.Ticks);
                    squad.Leader.Position=unit.Position+Vector2.right*f.ArmorSupplyReach;
                    squad.Reserve=0;
                    game.Distribute(f);
                    Require(model.Seats==squad.People.Length && squad.Reserve>0 && unit.Reserve+squad.Reserve==120 &&
                        unit.Leader.Ammo==model.StoresFor(unit.Equipment) && new Motion(unit.Leader,1,game.Ticks).Transferring && !game.MobileRelay(squad),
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
            game.AdvancePoseClock();
            var lastSeen=truck.Position+=Vector2.right;
            game.RecordWrecks();
            Require(game.WitnessedWrecks[0].Motion.Position==lastSeen && game.WitnessedLoss(truck.Key,death),
                "visible wreck did not slide with the hull or lost its original witness");
            // A skipped frame at high speed still crosses the loss exactly
            // once; paused frames and returning to the area do not.
            Require(FieldAudio.NewLoss(true,death,death-1,death+4) &&
                !FieldAudio.NewLoss(false,death,death-1,death) &&
                !FieldAudio.NewLoss(true,death,death,death) &&
                !FieldAudio.NewLoss(true,death,death+4,death+24),"vehicle sound replay or dropped loss");
            foreach (var s in game.Teams(1))
                foreach (var p in s.People) p.Position=game.Map.Opposite;
            game.AdvancePoseClock();
            truck.Position+=Vector2.right;
            game.RecordWrecks();
            Require(game.WitnessedWrecks[0].Motion.Position==lastSeen,"unseen wreck gave away its movement");
            var visible=new System.Collections.Generic.List<VisibleEnemy>();
            game.VisibleEnemies(1,visible);
            Require(!visible.Exists(e=>e.Key==truck.Key) && game.WitnessedLoss(truck.Key,death) &&
                !game.WitnessedLoss(hidden.Key,death),"wreck memory leaked into live contacts or replayed a hidden kill");
            for (int i=0;i<10*60*Production.TicksPerSecond;i++) game.AdvancePoseClock();
            game.RecordWrecks();
            bool Known() => game.WitnessedWrecks.Any(w=>w.Key==truck.Key);
            Require(Known(),"a wreck left the picture by the clock");
            truck.Scrapped=true;
            foreach (var s in game.Teams(1))
                foreach (var p in s.People) p.Position=lastSeen-Vector2.right*12;
            game.RecordWrecks();
            Require(!Known(),"a salvaged wreck stayed in the picture of those who see its place");
        }

        // A frame used to give the next loss a witness at the edge of sight.
        // Match and wire hashes deliberately omit this part of the replay.
        static void PictureHistory()
        {
            var flat=CheckTerrain.Flat();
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
            // An engine fire grows on through a second hit and a gap in sight, and dies away once it is mended.
            track.Clear();
            for (int i=1;i<=100;i++) track.Feed(true,.1f*i,i<50 ? .1f*i : .1f*(i-50));
            Require(Mathf.Abs(track.Fire-10)<.2f,"a second hit put the engine fire back to its first flame");
            track.Feed(true,15,1);
            Require(Mathf.Abs(track.Fire-15)<.2f,"an engine fire stood still out of sight");
            track.Feed(false,15.5f,2);
            Require(track.Fire is >5 and <15,"a mended engine went out at once");
            track.Feed(false,18,4);
            Require(track.Fire==0,"a mended engine burnt on");
        }

        static Material Finish(string asset)
        {
            var paint=Resources.Load<Material>("Field/Materials/Finish"+asset);
            Require(paint && paint.IsKeywordEnabled("_ARMOUR") && paint.GetTexture("_FinishMap") &&
                paint.GetTexture("_BumpMap") && paint.GetTexture("_BaseMap"),asset+" incomplete surface maps");
            return paint;
        }

        // AirView draws submesh zero of every active filter directly. These
        // assets never enter the vehicle rig, damage or running gear paths.
        static void AircraftImports()
        {
            Check("ScoutDrone",diagonal:Mathf.Sqrt(.376f*.376f+.296f*.296f));
            Check("RivalScoutDrone",diagonal:VehicleLibrary.DroneMotorDiagonal);
            Check("ChinaScoutDrone",diagonal:.427f);
            Check("FreeScoutDrone",diagonal:.245f);
            Check("Reaper",span:20);
            Check("RivalReaper",span:16);
            Check("ChinaReaper",span:20.5f);
            Check("FreeReaper",span:1.74f);

            static void Check(string asset,float diagonal=0,float span=0)
            {
                var model=Resources.Load<GameObject>("Field/Models/"+asset);
                Require(model,"missing aircraft "+asset);
                var paint=Finish(asset);
                var parts=new List<MeshFilter>(model.GetComponentsInChildren<MeshFilter>());
                foreach (var part in parts)
                {
                    var mesh=part.sharedMesh;
                    Require(part.transform.parent==model.transform && mesh && mesh.subMeshCount==1 &&
                        mesh.GetIndexCount(0)>0 && part.TryGetComponent<MeshRenderer>(out var renderer) &&
                        renderer.sharedMaterial==paint,asset+" cannot draw "+part.name+" in one pass");
                }
                MeshFilter Take(string tag)
                {
                    string name=tag=="" ? asset : asset+"_"+tag;
                    int index=parts.FindIndex(part=>part.name==name);
                    Require(index>=0,"missing flight mesh "+name);
                    var mesh=parts[index];
                    parts.RemoveAt(index);
                    return mesh;
                }
                var body=Take("");
                Require(Take("Gimbal").transform.localPosition.z<0,asset+" camera is not forward of the origin");
                if (diagonal>0)
                {
                    // The Skydio has inverted front motors. Measure wheelbase
                    // in plan, independent of blade phase and motor height.
                    Vector2 Rotor(string corner,int x,int z)
                    {
                        var rotor=Take("Rotor"+corner);
                        var point=rotor.transform.localPosition.Ground();
                        Require(point.x*x>0 && point.y*z>0 && rotor.sharedMesh.bounds.Contains(Vector3.zero),
                            $"{rotor.name} would spin about the wrong motor: at {point:F3}, blades {rotor.sharedMesh.bounds}");
                        return point;
                    }
                    // The aircraft faces -Z, so its left is +X.
                    var fl=Rotor("FL",1,-1);
                    var fr=Rotor("FR",-1,-1);
                    var rl=Rotor("RL",1,1);
                    var rr=Rotor("RR",-1,1);
                    Require(Mathf.Abs((fl-rr).magnitude-diagonal)<.002f && Mathf.Abs((fr-rl).magnitude-diagonal)<.002f,
                        asset+" incorrect motor spacing");
                }
                else
                {
                    var prop=Take("Propeller");
                    Require(prop.transform.localPosition.z>0 && prop.sharedMesh.bounds.Contains(Vector3.zero),
                        asset+" lost its rear propeller pivot");
                    var bind=model.transform.worldToLocalMatrix*body.transform.localToWorldMatrix;
                    var size=body.sharedMesh.bounds.size;
                    float width=Mathf.Abs(bind.m00)*size.x+Mathf.Abs(bind.m01)*size.y+Mathf.Abs(bind.m02)*size.z;
                    Require(Mathf.Abs(width-span)<.01f,$"{asset} imported wingspan {width} m, expected {span} m");
                    if (asset!="FreeReaper")
                        Require(Take("Payload").transform.localPosition.y<0,asset+" missing underwing release point");
                }
                // A spare payload would stay on the wing after release. The
                // one-way aircraft dives intact and never drops a separate mesh.
                Require(parts.Count==0 || parts.Count==1 && parts[0].name==asset+"_Detail",
                    asset+" unexpected flight meshes: "+string.Join(", ",parts.Select(p=>p.name)));
            }
        }

        static void Wrecks(string asset,GameObject source,FieldView.VehicleRig rig)
        {
            var finish=Finish(asset);
            Require(source.transform.Find(asset).GetComponent<MeshRenderer>().sharedMaterial==finish,
                asset+" missing chassis finish");
            var live=rig.Body.GetComponentsInChildren<Transform>(true);
            var limbs=new[]{"Boom","Stick","Bucket","LiftRam_Detail","LiftRod_Detail","ReachRam_Detail","ReachRod_Detail",
                "CurlRam_Detail","CurlRod_Detail","Swivel_Detail"};
            bool loose=asset is "RivalTank" or "FreeTank" or "ChinaTank" or "RivalIFV";
            var stopped=FieldView.WreckOf(asset,Weapon.Autocannon,false,0).model;
            var burnt=FieldView.WreckOf(asset,Weapon.Cannon,false,0).model;
            Require(stopped!=burnt && FieldView.WreckOf(asset,Weapon.Rifle,false,1).model==stopped &&
                FieldView.WreckOf(asset,Weapon.Launcher,false,1).model==burnt,asset+" inconsistent wreck selection");
            Check(stopped,false,false);
            Check(burnt,true,false);
            var loaded=Enumerable.Range(0,32).Select(key=>FieldView.WreckOf(asset,Weapon.Launcher,true,key).model).Distinct().ToArray();
            Require(loaded.Length==(loose ? 2 : 1) && loaded.Contains(burnt),asset+" wrong loaded side losses");
            if (loose) Check(loaded.Single(name=>name!=burnt),true,true);

            void Check(string name,bool burns,bool thrown)
            {
                var data=Resources.Load<TextAsset>("Field/Models/"+name);
                Require(data,"missing wreck "+name);
                var chassis=new FieldView.VehicleLoss.Chassis(source.transform);
                foreach (var _ in chassis.Read()) {}
                var loss=new FieldView.VehicleLoss(chassis,name,data.bytes);
                try
                {
                    foreach (var _ in loss.Upload()) {}
                    Require((loss.Ring!=Vector3.zero)==burns && (loss.Hatch!=Vector3.zero)==burns &&
                        (loss.Vent!=Vector3.zero)==(burns && asset=="Tank"),name+" fire markers");
                    Require((loss.Turret!=null)==thrown && Surface(loss.Hull),name+" missing or invalid wreck");
                    Require((loss.Cargo!=null)==(source.transform.Find(asset+"_Freight")!=null) && (!loss.Cargo || Surface(loss.Cargo)),
                        name+" lost its load or kept it in the hull");
                    Require(!loss.RunningGear || loss.AxleDrop>=Mathf.Max(0,loss.Hull.bounds.min.y)-.001f && loss.AxleDrop<.6f,
                        $"{name} drops {loss.AxleDrop:F2} m onto its axles");
                    if (loss.Fallen)
                    {
                        // Its blades have snapped, so nothing under the rotor reaches sideways past the break. The tail lies further out.
                        var points=loss.Fallen.vertices;
                        var hub=loss.Hinges.Aggregate(Vector2.zero,(sum,hinge)=>sum+hinge.position.Ground())/loss.Hinges.Count;
                        float broken=loss.Flat.Arm-loss.Flat.Length*.5f, tip=broken+loss.Flat.Length;
                        Require(Surface(loss.Fallen) && !loss.Fallen.triangles.Any(i=>Mathf.Abs(points[i].x)>broken &&
                            Vector2.Distance(points[i].Ground(),hub)<tip),name+" fell with whole blades on its hub");
                    }
                    foreach (var lid in loss.Lids)
                    {
                        // Shut, the middle of the leaf lies in its frame. Open, it lies as the remains have it.
                        var points=lid.Mesh.vertices;
                        var (shut,open)=(lid.At(0),lid.At(1));
                        var box=new Bounds(shut.position+shut.rotation*points[0],Vector3.zero);
                        foreach (var point in points) box.Encapsulate(shut.position+shut.rotation*point);
                        Require(Vector3.Distance(box.center,lid.Mouth)<.12f && open.position.magnitude<.002f &&
                            Quaternion.Angle(open.rotation,Quaternion.identity)<.1f,$"{name} {lid.Joint} shuts {Vector3.Distance(box.center,lid.Mouth):F2} m beside its opening");
                    }
                    Require(loss.Lids.Count>0 || !rig.Spec.Tracked,name+" has no lid that opens");
                    foreach (float yaw in new[]{0f,60f,150f})
                    {
                        var ring=rig.Turret ? rig.Turret : rig.Cab;
                        if (ring) ring.localRotation=Quaternion.Euler(0,yaw,0);
                        foreach (var gun in rig.Secondary)
                            if (gun!=null && gun.Ring!=ring) gun.Ring.localRotation=Quaternion.Euler(0,23-yaw,0);
                        // An arm is hit in the middle of a stroke. No part of it may go back to its travel position.
                        var arm=live.Where(t=>limbs.Any(limb=>t.name==asset+"_"+limb)).ToArray();
                        foreach (var limb in arm) limb.localRotation=Quaternion.Euler(yaw*.3f,0,0);
                        rig.Worn=.7f;
                        FieldView.AttachWreck(rig,loss,finish,0);
                        if (!burns) Require(rig.Worn==.7f,name+" cleaned the stopped hull");
                        if (ring && !thrown)
                            Require(loss.Mounted.Any(m=>asset+"_"+m.mesh.name==ring.name),name+" lost its ring");
                        foreach (var limb in arm)
                            Require(loss.Mounted.Any(m=>asset+"_"+m.mesh.name==limb.name),name+" folded "+limb.name);
                        bool detached=burns && asset=="FreeWarden";
                        Require((rig.LooseGun!=null)==detached,name+" detached gun");
                        var parent=detached ? rig.LooseGun : rig.Wreck;
                        if (detached)
                            Require(parent.childCount==3 && parent.localPosition==rig.GunHome.position &&
                                rig.GunRest.position.y>0 && rig.GunRest.rotation!=Quaternion.identity,
                                name+" incomplete stand or landing at "+yaw);
                        foreach (var part in loss.Mounted)
                        {
                            var after=parent.Find(name+"_"+part.mesh.name);
                            if (part.mesh.name=="Stand")
                            {
                                Require(detached && Surface(part.mesh) && after &&
                                    Vector3.Distance(after.position,rig.Turret.position)<.001f,name+" moved the pedestal");
                                continue;
                            }
                            var before=live.Single(t=>t.name==asset+"_"+part.mesh.name);
                            Require(Surface(part.mesh) && after && Vector3.Distance(before.position,after.position)<.001f &&
                                Quaternion.Angle(before.rotation,after.rotation)<1,name+" jumped at "+yaw+" on "+part.mesh.name);
                        }
                        if (loss.RunningGear)
                        {
                            FieldView.StripWreck(rig,1);
                            Require(rig.RunningGear.gameObject.activeSelf && (!loss.Cargo || !rig.WreckCargo.gameObject.activeSelf),
                                name+" did not unload before stripping the wheels");
                            FieldView.StripWreck(rig,3);
                            Require(!rig.RunningGear.gameObject.activeSelf && rig.Wreck.localPosition.y==-loss.AxleDrop,
                                name+" bare chassis above its supports");
                        }
                        UnityEngine.Object.DestroyImmediate(rig.Wreck.gameObject);
                    }
                    if (!thrown) return;
                    Require(Surface(loss.Turret) && loss.First.position!=loss.Second.position &&
                        Landed(loss.First) && Landed(loss.Second),name+" turret landings");
                }
                finally { loss.Dispose(); }
            }

            static bool Landed(Pose pose) => pose.position.y>1 && (pose.rotation*Vector3.up).y<0;

            static bool Surface(Mesh mesh) => mesh && mesh.subMeshCount==1 && mesh.GetIndexCount(0)>0 &&
                mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color) &&
                // The shader moves every point of this tone, so each needs the way it has to go.
                (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord3) || mesh.colors32.All(c=>c.r!=1));
        }

        static void Losses()
        {
            var seen=new HashSet<string>();
            var faults=new List<string>();
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var army=new Force(1,Vector2.zero,"",0,faction:faction);
                foreach (var unit in Profile.Orders)
                {
                    if (unit.Human || !army.Offers(unit)) continue;
                    string asset=unit.ModelFor(faction);
                    if (!seen.Add(asset)) continue;
                    var source=Resources.Load<GameObject>("Field/Models/"+asset);
                    Require(source,asset+" missing chassis");
                    var copy=UnityEngine.Object.Instantiate(source);
                    // Every vehicle gets its turn, so one round names all the wrecks that need work.
                    try { Wrecks(asset,source,new FieldView.VehicleRig(copy.transform,unit,faction)); }
                    catch (InvalidOperationException fault) { faults.Add(fault.Message); }
                    finally { UnityEngine.Object.DestroyImmediate(copy); }
                }
            }
            Require(faults.Count==0,string.Join("; ",faults));
        }

        // Use the shipped pivots, including the MRAP's rear bogie.
        // The rig reparents moving parts, so never bind the resource itself.
        static void GroundReaction()
        {
            // Level push through the centre of mass. Only ground contact can tip it.
            var centre=Vector3.up;
            Vector3 Tip(Vector3 change,float adhesion,out Vector3 slip) =>
                Laws.RecoilVelocity(change,centre,1,2,1,adhesion,.1f,out slip);
            float grip=Laws.Grip(Laws.Pavement,1);
            float limit=grip*Shell.Gravity*.1f;
            var push=Vector3.forward*limit;
            var held=Tip(push,grip,out var still);
            var sliding=Tip(push*2,grip,out var excess);
            Require(Tip(push,0,out _)==Vector3.zero && still==Vector3.zero &&
                Mathf.Abs(held.x*Mathf.Deg2Rad-limit/5)<.0001f && held.y==0 &&
                (held-sliding).sqrMagnitude<1e-7f && (excess-push).sqrMagnitude<1e-7f,
                "braked hull lost its lever or exceeded the available grip");
            var vertical=Vector3.down*.3f;
            var diagonal=Vector3.right*limit+push;
            var angled=Tip(diagonal+vertical,grip,out var drift);
            Require(angled.z==vertical.y && angled.y<0 &&
                Mathf.Abs((diagonal-drift).magnitude-limit)<.0001f,
                "inclined shot spent the same grip twice or lost the vertical load");
        }

        static void RunningGear(Skirmish game)
        {
            var map=game.Map;
            static IEnumerable<Faction> Equipment(Profile model)
            {
                var owner=Owner(model);
                if (owner==Faction.FreeTowns || Profile.Battery(model.Family) || Profile.TankHunter(model.Family))
                {
                    yield return owner;
                    if (Profile.Battery(model.Family) && model.ModelFor(Faction.China)!=model.ModelFor(owner))
                        yield return Faction.China;
                    yield break;
                }
                yield return Faction.Union;
                yield return Faction.Frontier;
                if (model.DirectArmor || model.ModelFor(Faction.FreeTowns)!=model.Model) yield return Faction.FreeTowns;
                if (model.DirectArmor || model.ModelFor(Faction.China)!=model.Model) yield return Faction.China;
            }

            foreach (var model in Profile.Orders)
            foreach (var equipment in Equipment(model))
            {
                if (Profile.Retired(model.Family) || model.Travel!=Travel.Wheel) continue;
                string asset=model.ModelFor(equipment);
                var role=model.Family;
                var copy=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Field/Models/"+asset));
                try
                {
                    var layout=new FieldView.VehicleLayout(copy.transform,asset);
                    var parts=copy.GetComponentsInChildren<Renderer>();
                    var v=new FieldView.VehicleRig(copy.transform,model,equipment,layout);
                    Require(v.Spec.Model==asset && v.Spec.Secondary.Length==v.Secondary.Length,
                        asset+" does not match its equipment");
                    int radios=asset switch
                    {
                        "Tank" or "RivalTank" or "ChinaTank" or "IFV" or "RivalIFV" or "ChinaIFV"
                            or "ChinaBadger" or "ChinaAFT10"=>2,
                        "FreeTank"=>1, _=>0
                    };
                    Require((v.WhipL ? 1 : 0)+(v.WhipR ? 1 : 0)==radios,asset+" wrong radio mounts");
                    if (radios>0)
                    {
                        var shaft=v.WhipL ? v.WhipL : v.WhipR;
                        var home=v.Turret.localRotation;
                        v.Turret.localRotation=Quaternion.Euler(0,90,0);
                        var foot=shaft.position;
                        v.Sway=2;
                        v.Deploy(role,default,.1f,true,map);
                        Require(Vector3.Distance(shaft.position,foot)<.001f &&
                            Vector3.Dot(shaft.up,v.Body.right)<-.02f,asset+" aerial failed to flex across a turned turret");
                        v.Sway=0;
                        v.Deploy(role,default,0,false,map);
                        Require(shaft.localRotation==Quaternion.identity,asset+" kept aerial deflection on reuse");
                        v.StrikeAerials(Vector3.forward,.7f);
                        // A short whip can already be on its return at 100 ms.
                        float peak=0,split=0;
                        for (int frame=0;frame<24;frame++)
                        {
                            v.Deploy(role,default,1f/60,true,map);
                            peak=Mathf.Max(peak,Vector3.Dot(shaft.up,v.Body.forward));
                            if (radios==2) split=Mathf.Max(split,Vector3.Angle(v.WhipL.up,v.WhipR.up));
                        }
                        Require(peak>.04f && (radios==1 || split>1),asset+" wrong aerial response to a hit");
                        var paused=shaft.localRotation;
                        v.Deploy(role,default,0,true,map);
                        Require(shaft.localRotation==paused,asset+" aerial moved on pause");
                        for (int frame=0;frame<48;frame++) v.Deploy(role,default,1f/30,true,map);
                        Require(shaft.localRotation==Quaternion.identity && (!v.WhipR || v.WhipR.localRotation==Quaternion.identity),
                            asset+" aerial did not settle after a hit");
                        v.Turret.localRotation=home;
                    }
                    Require((v.Loader!=null)==(asset is "FreeTank" or "RivalTank" or "ChinaTank" or "RivalIFV"),
                        asset+" wrong breech cycle");
                    if (v.Loader!=null)
                    {
                        var cycle=v.Loader;
                        foreach (int duration in new[]{120,230})
                        {
                            cycle.Sample(16,16+duration,16);
                            Require(cycle.Elevation(-4,false)==-4,asset+" disturbed the shot before recoil");
                            cycle.Sample(16,16+duration,16+duration*v.Spec.Loading.Discharge);
                            Require(Mathf.Abs(cycle.Elevation(-4,false)-v.Spec.Loading.Angle)<.001f &&
                                (asset!="RivalIFV" || cycle.Elevation(-4,true)==-4) &&
                                (asset!="FreeTank" || cycle.Elevation(10,false)==10),
                                asset+" failed to clear the breech or interrupted a burst");
                            cycle.Sample(16,16+duration,16+duration);
                            Require(cycle.Elevation(-4,false)==-4,asset+" stayed on the loading stop");
                        }
                        cycle.Sample(-1,0,0);
                    }
                    var exposed=v.Spec.Secondary.FirstOrDefault(m=>m.Exposed);
                    bool main=v.Spec.OpenGun;
                    int men=main || exposed.Exposed ? asset is "FreeSPG9" or "FreeIFV" ? 2 : 1 : 0;
                    Require(v.Posts.Length==men,asset+" missing or spurious crew");
                    foreach (var post in v.Posts) CrewReach(post,asset);
                    if (v.Posts.Length>0)
                        Require(v.Posts[0].Gun==(main ? v.Main : v.Station(exposed.Id)) &&
                            v.Posts[0].Seat==(main ? 1 : exposed.Seat) && (main || v.Posts[0].Cover),
                            asset+" exposes the wrong crew position");
                    if (model.Helicopter)
                        Require(Mathf.Abs(v.TailLight.x)<.01f && v.TailLight.y>0 && v.TailLight.z>0,
                            asset+" missing or reversed tail beacon");
                    else if (role!=Role.Mole)
                        Require(Mathf.Abs(v.TailLight.x)>.01f && v.TailLight.y>0 && v.TailLight.z>0,
                            asset+" missing or reversed brake light");
                    if (v.Spec.SmokeBanks>0)
                        Require(v.SmokeL && v.SmokeR,asset+" missing smoke launchers");
                    for (int i=0;i<v.Secondary.Length;i++)
                    {
                        var fit=v.Spec.Secondary[i];
                        Require((v.Secondary[i]!=null)==(fit.Id==fit.Exit),asset+" wrong joint for "+fit.Id);
                    }
                    if (model.Helicopter)
                    {
                        FlightGear(game,model,equipment,v,layout,asset);
                        Departures(v,role,asset);
                        continue;
                    }
                    if (role==Role.Tank)
                    {
                        bool roof=equipment!=Faction.FreeTowns,loader=equipment is Faction.Union or Faction.FreeTowns;
                        Require((v.Station(VehicleMount.Roof)!=null)==roof &&
                            (v.Station(VehicleMount.Loader)!=null)==loader &&
                            parts.Any(r=>r.name.EndsWith("_RoofEmitter") && r.gameObject.activeInHierarchy)==roof &&
                            parts.Any(r=>r.name.EndsWith("_LoaderEmitter") && r.gameObject.activeInHierarchy)==loader,
                            equipment+" inherited a gun from the wrong crew");
                    }
                    // The simulation envelope must contain the actual fixed mesh,
                    // including an off-centre origin on either side's model.
                    var half=Routes.WreckSize(model);
                    Require(2*half.magnitude<=Routes.HullRange,asset+" can overlap outside the traffic search");
                    var hull=v.Hull;
                    Require(Mathf.Abs(hull.center.x)+hull.extents.x<=half.y+.001f &&
                        Mathf.Abs(hull.center.z)+hull.extents.z<=half.x+.001f,
                        $"{asset}: chassis {hull} extends beyond wreck clearance {half}");
                    if (role is Role.Hauler or Role.Ambulance or Role.IFV)
                    {
                        var from=new Vector3(hull.max.x,.85f,hull.max.z+FieldView.Performer.Stretch);
                        Vector3? other=null;
                        foreach (bool strip in new[]{true,false})
                        {
                            var face=FieldView.WorkFace(hull,from,v.Axles,strip,out var normal,other);
                            var grip=FieldView.WorkGrip(v,face,ref normal,strip);
                            Require(v.Body.InverseTransformPoint(grip).z>=hull.max.z,asset+" pulled a salvage worker through the rear bumper");
                            other=face;
                        }
                    }
                    if (asset==model.RivalModel && role==Role.IFV)
                        Require(v.LeftDoor && v.RightDoor,asset+" missing paired hinges");
                    if (Profile.Battery(role)) GunCarriage(map,model,equipment,v);
                    else
                    {
                        if (role is Role.Mole or Role.Hauler or Role.Ambulance or Role.IFV || v.CabDoorL)
                            Deployment(map,model,equipment,v,copy.transform,asset);
                        Departures(v,role,asset);
                    }
                    if (role==Role.Tank && asset==model.RivalModel) PlateMarks(v,asset);
                    // The Russian digger stands on a truck, which has a driver's cab of its own.
                    int zones=role==Role.Mole ? asset=="RivalMole" ? 9 : 8 : v.Turret || v.Cargo ? 5 : 4;
                    if (asset is "RivalKatyusha" or "Himars" or "ChinaSokol")
                    {
                        Require(copy.transform.Find(asset+"_HitBedMin") && !v.Cargo,asset+" bed treated as removable cargo");
                        zones++;
                    }
                    if (v.Wheels.Length>0)
                    {
                        Require(v.Radius>0 && Mathf.Abs(v.Radius-v.Wheels[0].localPosition.y)<.001f,
                            asset+" wheel radius differs from the exported hub");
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
                    if (role==Role.Warden)
                        Require(asset=="FreeWarden" && v.Spec.Model==asset && v.Wheels.Length==4,
                            asset+" did not bind the four-wheel Rebel pickup");
                    if (role==Role.AFV)
                        Require(v.Wheels.Length==4 && v.CabDoorL && (v.Gate || v.LeftDoor),asset+" missing entry or axle");
                    Require(v.Front<0 && v.Rear>0 && v.Track>0 && v.Support.Longitudinal>0 && v.RideRate>0,
                        $"{role}: degenerate suspension footprint");
                    v.Spec.LoadPlates();
                    var road=v.Spec.Contact(Laws.Pavement,1);
                    var field=v.Spec.Contact(Laws.Field,1);
                    var ploughed=v.Spec.Contact(Laws.Ploughed,1);
                    var sand=v.Spec.Contact(Laws.Sand,1);
                    var empty=v.Spec.Contact(Laws.Sand,0);
                    Require(road.Depth==0 && road.Resistance==0 && road.Pressure>0 &&
                        ploughed.Depth>field.Depth && ploughed.Resistance>0 &&
                        sand.Depth>field.Depth && sand.Resistance>0 &&
                        Laws.Grip(Laws.Pavement,road.Pressure)>Laws.Grip(Laws.Field,field.Pressure) &&
                        Laws.Grip(Laws.Sand,empty.Pressure)>=Laws.Grip(Laws.Sand,sand.Pressure) &&
                        sand.Pressure>=empty.Pressure && (v.Spec.Ride.Payload==0 || sand.Depth>empty.Depth),
                        asset+" lost the load or soil under its running gear");
                    if (v.LeftRun!=null)
                        Require(v.Spec.Plates.TrackLength>=v.Rear-v.Front-v.Pitch &&
                            v.Spec.Plates.TrackLength<v.LeftRun.Length*.5f &&
                            Mathf.Abs(road.Pressure-sand.Pressure)<.001f,asset+" unsupported track footprint");
                    float quarter=Mathf.PI/(2*v.RideRate);
                    var released=v.Lean(-2.4f,2.6f)-v.Lean(0,0);
                    var swing=released;
                    var rate=Vector3.zero;
                    v.Settle(ref swing,ref rate,quarter*2);
                    Require(released.x<0 && released.y>0 && swing.x>0 && swing.y<0 &&
                        swing.sqrMagnitude<released.sqrMagnitude && rate.sqrMagnitude<1e-6f,
                        asset+" suspension failed to reverse and damp after braking");
                    if (v.Spec.Gun!=null || v.Battery!=null)
                    {
                        var force=v.Spec.Ride.Impulse;
                        float grip=Laws.Grip(Laws.Pavement,road.Pressure);
                        var forward=v.RecoilResponse(v.Main,Vector3.back,force,quarter,grip,out _);
                        var side=v.RecoilResponse(v.Main,Vector3.right,force,quarter,grip,out _);
                        var raised=v.RecoilResponse(v.Main,new Vector3(0,.6f,-.8f),force,quarter,grip,out _);
                        Require(force>0 && forward.x*side.y>0 && forward.y==0 && side.x==0 &&
                            side.z==0 && raised.z<0 &&
                            v.RecoilResponse(v.Main,Vector3.back,force,3*quarter,grip,out _).x*forward.x<0,
                            asset+" failed to rock across the shot and rebound");
                        if (v.Spec.Ride.Auxiliary>0)
                        {
                            var aux=v.RecoilResponse(v.Station(VehicleMount.Aux),Vector3.back,v.Spec.Ride.Auxiliary,quarter,grip,out _);
                            Require(aux.x>forward.x,asset+" lost the secondary cannon response");
                        }
                        if (radios>0) v.Deploy(role,default,0,false,map);
                    }
                    {
                        // A round from ahead above the middle of the mass lifts the nose. Twice the round, twice the turn.
                        var point=v.Body.TransformPoint(new Vector3(0,v.Spec.Ride.Body.Height+.3f,-v.Hull.extents.z));
                        var push=v.Body.forward*Laws.Momentum(125,false,1);
                        float grip=Laws.Grip(Laws.Pavement,road.Pressure);
                        v.Skid=default;
                        var shove=v.Shove(push,point,grip,.3f);
                        var twice=v.Shove(2*push,point,0,.3f);
                        var once=v.Shove(push,point,0,.3f);
                        // The push goes through the hull's rotation, so what is zero comes back with a rounding remainder.
                        Require(shove.x>0 && Mathf.Abs(shove.y)+Mathf.Abs(shove.z)<.001f*shove.x && once.x>0 &&
                            (twice-2*once).magnitude<.001f*twice.magnitude && v.Skid.magnitude<=.301f,
                            $"{asset} answered a round from ahead with {shove:g4}, once {once:g4}, twice {twice:g4}, slid {v.Skid.magnitude} m");
                        v.SkidTime=0;
                        if (radios>0) v.Deploy(role,default,0,false,map);
                        // Without its spring the corner that was hit sinks, and no other sinks deeper.
                        var level=v.Bedding(map,map.Size.Center,Vector2.up);
                        v.Broken=v.Nearest(new Vector2(-v.Track,v.Front));
                        var sunk=v.Bedding(map,map.Size.Center,Vector2.up);
                        float Drop(int i) => sunk.Height-level.Height+Vector2.Dot(sunk.Slope-level.Slope,
                            Vector2.Perpendicular(Vector2.up)*v.Axles[i].x-Vector2.up*v.Axles[i].z);
                        float least=0;
                        for (int i=0;i<v.Axles.Length;i++) least=Mathf.Min(least,Drop(i));
                        Require(v.Broken>=0 && least<-.003f && Drop(v.Broken)<=least+.001f,asset+" stood level on a broken spring");
                        v.Broken=-1;
                    }
                    if (v.Hubs.Length>0)
                    {
                        int stations=v.Axles.Length/2;
                        Require(stations*2==v.Hubs.Length && v.BeltL.Belt && v.BeltR.Belt,
                            $"{role}: disconnected track supports");
                        FieldView.RollTracks(v,0,.04f);
                        float arc=.04f*v.Track;
                        Require(Mathf.Abs(v.Run.x-(v.LeftRun.Length-arc))<.0001f && Mathf.Abs(v.Run.y-arc)<.0001f &&
                            Mathf.DeltaAngle(0,v.Roll.x)>0 && Mathf.DeltaAngle(0,v.Roll.y)<0,
                            $"{role}: track pivot did not counter-rotate");
                        var driver=new Section(0,1,model,asset,map.Yard,-1,map,0,faction:equipment).Leader;
                        TrackTravel(v,asset,stations,map,parts,driver);
                        var before=v.Run;
                        FieldView.RollTracks(v,v.RightRun.Length,0);
                        Require(Mathf.Abs(v.Run.y-before.y)<.0001f &&
                            Mathf.Abs(v.Run.x-Mathf.Repeat(before.x+v.RightRun.Length,v.LeftRun.Length))<.0001f,
                            asset+" track travel did not close at its own link count");
                        continue;
                    }
                    if (role is Role.Warden or Role.SPG9)
                    {
                        var pickup=new Section(0,1,model,asset,map.Yard,-1,map,0,faction:equipment).Leader;
                        pickup.Crew.Wound(0);
                        pickup.Crew.Drive=HullPart.Cab;
                        v.Observe(new Motion(pickup,1,0),pickup,0,true);
                        Require(!v.Manned && v.Posts.All(p=>p.Manned && !p.Hurt),asset+" cab hit emptied the gun bed");
                        pickup.Crew.Treat();
                        v.Observe(new Motion(pickup,1,1),pickup,1,true);
                        Require(v.Manned && v.Flat<0,asset+" cab did not recover");
                    }
                    var axles=v.Spec.Axles;
                    for (int i=0;i<v.Wheels.Length;i++)
                    {
                        var scale=v.Wheels[i].localScale;
                        v.SetFlat(true,v.Axles[i].Ground());
                        Require(v.Flat==i && v.Wheels[i].localScale.y<scale.y && v.RollingRadius(i)<v.Radius,
                            asset+" wrong burst tyre");
                        v.SetFlat(false,default);
                        Require(v.Flat<0 && v.Wheels[i].localScale==scale,asset+" tyre stayed flat after repair");
                    }
                    Require(Mathf.Abs(v.RearCentre-axles.Rear)<.002f && Mathf.Abs(v.Track-axles.HalfTrack)<.002f &&
                        Mathf.Abs(v.RearCentre-v.Front-axles.Wheelbase)<.002f,
                        $"{asset}: simulation axle spacing differs from the wheel pivots");
                    FieldView.RollTyres(v,0,v.Radius*Mathf.PI*.5f,0,0);
                    foreach (var tyre in v.Tyres)
                        Require(Mathf.Abs(tyre.Spin-270)<.001f,$"{role}: quarter-turn distance");
                    FieldView.RollTyres(v,20,.15f,0,.01f);
                    if (v.Spec.Ride.Beam)
                    {
                        Require(v.Beams.Length>0 && v.Beams.Length*2==v.Axles.Count(p=>p.z>=0),
                            asset+" lost a rear axle");
                        foreach (var (left,right) in v.Beams)
                        {
                            v.Tyres[left].Travel=.11f;
                            v.Tyres[right].Travel=-.08f;
                            v.SeatBeam(left,right,Quaternion.identity,Vector3.zero);
                            var beam=v.Wheels[right].localPosition-v.Wheels[left].localPosition;
                            Require(Mathf.Abs(beam.magnitude-(v.Axles[right]-v.Axles[left]).magnitude)<.001f &&
                                Mathf.Abs(beam.y+.19f)<.001f &&
                                Vector3.Dot(v.Wheels[left].localRotation*Vector3.right,beam.normalized)>.9999f &&
                                Vector3.Dot(v.Wheels[right].localRotation*Vector3.right,beam.normalized)>.9999f,
                                asset+" rear axle stretched or shed a wheel on crossfall");
                        }
                    }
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
                finally { UnityEngine.Object.DestroyImmediate(copy); }
            }
        }

        static void FlightGear(Skirmish game,Profile model,Faction equipment,FieldView.VehicleRig rig,
            FieldView.VehicleLayout layout,string asset)
        {
            var map=game.Map;
            var craft=rig.Spec.Airframe;
            var pilot=new Section(0,1,model,asset,map.Yard,-1,map,0,faction:equipment).Leader;
            var plates=rig.Spec.Plates;
            Require(rig.Rotor!=null && plates.Crew.Length==craft.Crew && (pilot.Bench?.Length ?? 0)==craft.Seats,
                asset+" missing flight crew or passenger seats");
            Require(rig.Hull.size.x<=craft.Radius*2 && rig.Hull.size.z<=craft.Length,
                asset+" fixed hull exceeds the landing envelope");
            int zones=2+layout.Wheels.Length+(rig.Turret ? 1 : 0);
            Require(rig.Plates.Length==zones && rig.Plates.All(p=>p.Box.size.sqrMagnitude>0 && p.Part),
                asset+" missing airframe impact volumes");

            // Landing supports are fixed to the airframe. They never steer like truck axles.
            Transform Joint(string name) => rig.Body.Find(asset+"_"+name);
            bool skids=Joint("SkidL");
            var left=Joint(skids ? "SkidL" : "Wheel00").localPosition;
            var right=Joint(skids ? "SkidR" : "Wheel10").localPosition;
            Require(plates.Support.Longitudinal>0 && rig.Wheels.Length==0 && !rig.Spec.Tracked &&
                Mathf.Abs(Mathf.Abs(left.x)-rig.Spec.HalfTrack)<.002f && Mathf.Abs(right.x+left.x)<.002f &&
                Mathf.Abs(left.z-right.z)<.002f && (skids ? left.y==0 && right.y==0 :
                    left.y>0 && right.y>0 && (Joint("TailWheel") || Joint("NoseWheel"))),
                asset+" landing gear differs from simulation");

            var rotor=Joint("Rotor");
            var upper=Joint("RotorUpper");
            var tail=Joint("TailRotor");
            var rest=Joint("BladeRest").localPosition-rotor.localPosition;
            Require((upper!=null)==(craft.Discs==2) && (tail!=null)==(craft.Discs==1) &&
                rest.y<0 && Mathf.Abs(rest.Ground().magnitude-craft.Radius)<.002f,asset+" wrong rotor geometry");
            var blades=new List<Transform>();
            for (int i=0;i<craft.Blades;i++)
            {
                blades.Add(rotor.Find(asset+"_Blade"+i));
                if (upper) blades.Add(upper.Find(asset+"_UpperBlade"+i));
            }
            var head=rig.Rotor;
            // A turning blade is drawn as its blur and still casts its own shadow.
            bool Casts(Transform b,ShadowCastingMode mode) => b && b.gameObject.activeInHierarchy &&
                b.TryGetComponent<Renderer>(out var skin) && skin.enabled && skin.shadowCastingMode==mode;
            bool Blurred(Transform b) => Casts(b,ShadowCastingMode.ShadowsOnly);
            bool Solid(Transform b) => Casts(b,ShadowCastingMode.On);
            head.Update(new Motion(pilot,1,0),1f/60,rig,true);
            Require(head.Wash==0 && blades.All(Blurred),asset+" failed powered standby");
            pilot.Flight.SetLevel(Laws.LowHeight,0);
            head.Update(new Motion(pilot,1,0),1f/60,rig,false);
            Require(rotor.localRotation!=Quaternion.identity && blades.All(Blurred) &&
                (upper ? upper.localRotation==Quaternion.Inverse(rotor.localRotation) : Blurred(tail)),
                asset+" failed to sweep both rotors in flight");
            var shade=new List<FieldEffects.TintVertex>();
            void CheckRoots()
            {
                shade.Clear();
                head.Disc(shade,1);
                Require(layout.BladeGrip>0 && layout.BladeGrip<craft.MeanChord &&
                    blades.All(b=>Blurred(b) && shade.Any(v=>v.Tint.a>0 &&
                        Vector3.Distance(v.Position,b.position)<layout.BladeGrip/2)),
                    asset+" rotor blur detached from a flap pin");
                shade.Clear();
            }
            CheckRoots();
            // Whatever the exposure, the blur hides as much as the blades it stands for.
            float root=(blades[0].position-rotor.position).magnitude, full=.2f*craft.Radius;
            float whole=blades.Count*(craft.MeanChord*(craft.Radius-full)+.5f*(layout.BladeGrip+craft.MeanChord)*(full-root));
            foreach (float exposure in new[]{Laws.Shutter,.8f*Laws.Shutter})
            {
                shade.Clear();
                head.Update(new Motion(pilot,1,0),exposure,rig,false);
                head.Disc(shade,1);
                float hidden=0;
                for (int i=0;i<shade.Count;i+=4) hidden+=Third(shade[i],shade[i+1],shade[i+2])+Third(shade[i],shade[i+2],shade[i+3]);
                Require(shade.Count%4==0 && Mathf.Abs(hidden/whole-1)<.05f,asset+$" rotor blur hides {hidden:0.00} m² of {whole:0.00}");
            }
            // Of three corners, and nothing of the tail rotor, which stands upright.
            float Third(FieldEffects.TintVertex a,FieldEffects.TintVertex b,FieldEffects.TintVertex c)
            {
                var face=Vector3.Cross(b.Position-a.Position,c.Position-a.Position);
                return Mathf.Abs(Vector3.Dot(face.normalized,rotor.up))<.8f ? 0 : face.magnitude/2*(a.Tint.a+b.Tint.a+c.Tint.a)/3;
            }
            // At any frame rate and game speed the blades are seen to turn, and the right way round.
            foreach (float seconds in new[]{1f/120,1f/60,1f/30,1f/15,2f/15})
            {
                var before=rotor.localRotation;
                head.Update(new Motion(pilot,1,0),seconds,rig,false);
                float turned=(craft.Clockwise ? 1 : -1)*Mathf.DeltaAngle(before.eulerAngles.y,rotor.localEulerAngles.y);
                Require(turned>0 && turned<.5f*360/craft.Blades && turned<=craft.Rpm*6*seconds+.01f,
                    asset+$" rotor seems to turn {turned:0.0}° in {seconds:0.000} s");
            }
            pilot.Flight.SetLevel(0,0);
            head.Update(new Motion(pilot,1,1),1f/30,rig,false);
            Require(head.Wash==0 && blades.All(Blurred),asset+" stopped on touchdown");
            pilot.Flight.Fuel=0;
            float coast=120f*craft.Blades/craft.Rpm;
            float cutoff=craft.MeanChord/(craft.Radius*Laws.BladeSweep(craft.Rpm,Laws.Shutter));
            head.Update(new Motion(pilot,1,2),coast*(1-1.01f*cutoff),rig,false);
            CheckRoots();
            // The slower a rotor runs down, the longer the last hundredth above that speed and the first below it take.
            head.Update(new Motion(pilot,1,2),coast*.02f*cutoff,rig,false);
            Require(blades.All(Solid),asset+" lost solid blades below one chord of travel");
            head.Update(new Motion(pilot,1,2),coast,rig,false);
            shade.Clear();
            head.Disc(shade,1);
            Require(shade.Count==0 && blades.All(b=>Solid(b) && b.localRotation==Quaternion.identity) &&
                (!tail || Solid(tail)),asset+" blades failed to settle without power");
            pilot.Flight.Fuel=craft.FuelKg;
            pilot.Crew.Disabled=true;
            Require(!new Motion(pilot,1,3).RotorPowered,asset+" unmanned rotor restarted");

            pilot.Flight.PreviousTilt=new Vector2(-craft.PitchRate,0)*Skirmish.Step;
            pilot.Flight.Tilt=new Vector2(0,Rotorcraft.RollRate)*Skirmish.Step;
            var between=new Motion(pilot,.5f,4);
            Require(between.FlightTilt==(pilot.Flight.PreviousTilt+pilot.Flight.Tilt)*.5f,
                asset+" drawn attitude does not follow the two flight ticks");
        }

        static void GunCarriage(Battlefield map,Profile model,Faction equipment,FieldView.VehicleRig rig)
        {
            string asset=model.ModelFor(equipment);
            var mount=rig.Battery;
            Require(mount!=null && rig.Spec.Build==asset && rig.Turret && rig.Cradle.parent==rig.Turret &&
                rig.Emitter.parent==rig.Cradle && !rig.Cargo && !rig.Canopy &&
                rig.Plates.All(p=>p.Part.gameObject.activeSelf),asset+" disconnected gun carriage");
            var team=new Section(0,1,model,"Battery",map.Yard,-1,map,0,faction:equipment);
            var p=team.Leader;
            p.Facing=new Vector2(.6f,.8f);
            rig.Body.SetPositionAndRotation(p.Position.World(map.Natural(p.Position)+FieldView.VehicleLift),
                Quaternion.LookRotation(-p.Facing.World(0)));
            team.Lay=(Quaternion.Euler(0,25,0)*(mount.Aft ? -p.Facing : p.Facing).World(0)).Ground();
            int ready=team.LaidAt=model.SetTicks;
            int count=mount.Exits?.Length ?? 1;
            p.Ammo=count;
            void Show(float time,bool own)
            {
                mount.Observe(p,time,own);
                mount.Pose();
            }
            Show(0,true);
            Require(Quaternion.Angle(rig.Cradle.localRotation,
                Quaternion.Euler(FieldView.BatteryRig.TravelPitch(asset),0,0))<.01f,
                asset+" failed to return to road elevation");
            Transform Part(string tag) => rig.Body.Find(asset+"_"+tag);
            var leg=Part("LegL");
            var legHome=leg ? leg.localPosition : default;
            var stowed=rig.Emitter.position;
            Show(ready*.5f,true);
            var halfway=rig.Emitter.position;
            Show(ready,true);
            var raised=rig.Emitter.position;
            Require((halfway-stowed).sqrMagnitude>.0001f && (raised-halfway).sqrMagnitude>.0001f &&
                Vector2.Dot(rig.Main.Bore.Ground().normalized,team.Lay)>.999f,asset+" failed to deploy and aim");
            if (asset=="Badger")
                Require(rig.Gate && Quaternion.Angle(rig.Gate.localRotation,Quaternion.identity)>115 &&
                    rig.RightLid.Find(asset+"_RoofDoorC") && rig.Main.Muzzle.y-rig.Body.position.y>2.25f &&
                    rig.Station(VehicleMount.Roof)?.Ring.parent==rig.Body,asset+" mortar bay or cupola blocked");
            if (asset=="ChinaBadger")
                Require(rig.SmokeL && rig.SmokeR && rig.Station(VehicleMount.Roof)?.Ring.parent==rig.Turret,
                    asset+" roof gun or smoke banks disconnected");
            if (asset=="ChinaSokol")
                Require(rig.CabDoorL && rig.CabDoorR && rig.SideDoorL && rig.SideDoorR &&
                    (Part("JackL").localRotation*Vector3.left).y<-.98f &&
                    (Part("JackR").localRotation*Vector3.right).y<-.98f,asset+" missing doors or raised spades");
            if (asset=="RivalTOS1A")
                Require(rig.SmokeL.parent==rig.Body && rig.SmokeR.parent==rig.Body &&
                    (Part("Blade").localRotation*Vector3.back).y>.8f &&
                    legHome.y-leg.localPosition.y>.53f && Part("LegR").localPosition.y==leg.localPosition.y,
                    asset+" smoke or stabilizers followed the launcher");
            if (asset is "Himars" or "RivalTOS1A")
                Require(Part("SeatCommander") && Part("SeatGunner") &&
                    rig.Turret.Find(asset+"_LiftRam_Detail") && rig.Cradle.Find(asset+"_LiftRod_Detail"),
                    asset+" disconnected lift cylinder or moving crew");
            for (int i=0;i<count;i++)
            {
                p.Ammo=count-i-1;
                Show(ready,true);
                var launch=Skirmish.BatteryMuzzle(p,map,team.Lay);
                var tip=mount.Exits==null ? rig.Main.Muzzle : mount.Exits[i].position;
                Require((launch-tip).sqrMagnitude<.002f*.002f,asset+" launch missed muzzle "+i);
                if (asset=="Himars")
                    Require(!mount.Exits[i].gameObject.activeSelf &&
                        mount.Exits.Count(t=>t.gameObject.activeSelf)==p.Ammo,asset+" wrong end cover released");
            }
            if (asset=="Himars")
            {
                var hoist=rig.Cradle.Find("Hoist");
                Require(hoist,asset+" missing lifting beam");
                var supplier=new Section(1,1,Profile.Roster[(int)Role.Hauler],"Supply",map.Yard,-1,map,1,
                    faction:equipment) { Reserve=360 };
                var seated=rig.Emitter.localPosition;
                var pod=rig.Emitter.GetComponent<MeshFilter>().sharedMesh.bounds;
                void CheckCable()
                {
                    if (rig.Emitter.localPosition.y>=seated.y-.001f) return;
                    var eye=rig.Emitter.TransformPoint(new Vector3(0,FieldView.BatteryRig.PodEye.y,pod.center.z));
                    var hook=hoist.TransformPoint(FieldView.BatteryRig.Hook);
                    var along=Vector3.Cross(hoist.right,Vector3.up).normalized;
                    Require(hook.y>eye.y && Mathf.Abs(Vector3.Dot(hook-eye,along))<.002f,
                        asset+" lifting beam missed the centre of the suspended pod");
                }
                for (int tick=0;tick<=Person.HandoverTicks/2;tick++)
                {
                    Require(!p.CanReceiveFrom(supplier.Leader,ready+tick),asset+" early supply handover");
                    Show(ready+tick,true);
                    CheckCable();
                    if (rig.Emitter.localPosition.z<seated.z-.8f)
                        Require(hoist.localPosition.y>.32f && Vector3.Dot(rig.Main.Bore,rig.Body.forward)>.999f,
                            asset+" withdrew the pod into the beam or cab");
                }
                Require(rig.Emitter.localPosition.z<seated.z-5 && rig.Emitter.localPosition.y<seated.y-1.6f &&
                    mount.Exits.All(t=>!t.gameObject.activeSelf),asset+" never set down the empty pack");
                var level=rig.Body.rotation;
                rig.Body.rotation=level*Quaternion.Euler(9,0,-9);
                mount.Pose();
                CheckCable();
                rig.Body.rotation=level;
                int interrupted=ready+Person.HandoverTicks/2;
                p.UnsafeUntil=interrupted+Person.QuietTicks;
                Show(interrupted+1,true);
                CheckCable();
                Require(rig.Emitter.localPosition.z<seated.z-5,asset+" snapped home on interruption");
                Show(interrupted+Person.QuietTicks,true);
                Require(hoist.localPosition==Vector3.zero && rig.Emitter.localPosition==seated &&
                    (raised-rig.Emitter.position).sqrMagnitude<.000004f,asset+" pack stayed outside after interruption");
                int restart=p.UnsafeUntil;
                for (int tick=0;tick<=Person.HandoverTicks;tick+=10)
                {
                    bool supplied=p.CanReceiveFrom(supplier.Leader,restart+tick);
                    Require(supplied==(tick==Person.HandoverTicks),asset+" failed to restart the supply clock");
                    if (tick==Person.HandoverTicks/2)
                    {
                        Show(restart+tick,false);
                        Require((raised-rig.Emitter.position).sqrMagnitude<.000004f,asset+" showed an enemy handover");
                    }
                    Show(restart+tick,true);
                    CheckCable();
                }
                Require(hoist.localPosition==Vector3.zero && (raised-rig.Emitter.position).sqrMagnitude<.000004f,
                    asset+" did not re-seat before the first new round");
                Show(ready,false);
                Require(mount.Exits.All(t=>t.gameObject.activeSelf),asset+" exposed a hostile reserve count");
                p.Ammo=count;
                Show(ready,true);
                Require(mount.Exits.All(t=>t.gameObject.activeSelf),asset+" empty after reloading");
            }
            p.MortarFireUntil=ready+Person.FireGestureTicks;
            Show(ready,true);
            Require((raised-rig.Emitter.position).sqrMagnitude<.000004f,asset+" recoiled before launch");
            var bore=rig.Main.Bore;
            Show(ready+.085f/Skirmish.Step,true);
            var recoil=raised-rig.Emitter.position;
            if (asset=="Badger")
            {
                // The M1064 mortar bears on the floor. Its suspension takes the shot.
                var direction=rig.Body.InverseTransformDirection(bore);
                var response=rig.RecoilResponse(rig.Main,direction,rig.Spec.Ride.Impulse,.085f,
                    Laws.Grip(Laws.Pavement,rig.Spec.Contact(Laws.Pavement,0).Pressure),out _);
                Require(recoil.sqrMagnitude<.000004f && response.z<0,asset+" moved off its foot or failed to load the suspension");
            }
            else if (mount.Exits!=null)
                Require(recoil.sqrMagnitude>.0001f && Vector3.Angle(bore,rig.Main.Bore)>1,asset+" rack failed to flex");
            else
            {
                float travel=rig.Spec.BatterySlide.Travel;
                Require(travel>0 && Vector3.Dot(recoil,bore)>.95f*travel && recoil.magnitude<=travel+.001f,
                    asset+" missed the firing stroke");
            }
            int shot=mount.FireTick;
            Require(shot==ready,asset+" suspension missed the launch tick");
            ready+=2*Person.FireGestureTicks;
            Show(ready,true);
            Require((raised-rig.Emitter.position).sqrMagnitude<.000004f,asset+" did not settle");
            mount.Observe(p,ready,false);
            var lastLay=team.Lay;
            team.Lay=-lastLay;
            team.LaidAt=-1;
            team.PackUntil=ready+model.PackTicks;
            p.MortarFireUntil=ready+Person.FireGestureTicks-2;
            mount.Pose();
            Require(mount.Lay==lastLay && mount.FireTick==shot &&
                (raised-rig.Emitter.position).sqrMagnitude<.000004f,asset+" followed a hidden turn, shot or stow");
            team.Lay=lastLay;
            p.MortarFireUntil=0;
            Show(ready+model.PackTicks*.5f,false);
            Require((halfway-rig.Emitter.position).sqrMagnitude<.000004f,asset+" snapped while packing");
            Show(team.PackUntil,false);
            Require((stowed-rig.Emitter.position).sqrMagnitude<.000004f,asset+" missed the travel lock");
            if (leg) Require(leg.localPosition==legHome,asset+" failed to retract the stabilizer");
        }

        static void CrewReach(FieldView.CrewPost post,string asset)
        {
            // At every elevation both hands are in front of the shoulders the rule fires at, and close enough that his arms
            // stay bent.
            var rest=post.Gun.Cradle.localRotation;
            var shoulders=post.Shoulders.World(post.Kind==FieldView.PostKind.Bed ? 1.43f : .45f);
            foreach (float pitch in new[]{-5f,0,20})
            {
                post.Gun.Cradle.localRotation=Quaternion.Euler(pitch,0,0);
                foreach (var (hand,side) in new[]{(post.Left.At,-1),(post.Right.At,1)})
                    Require(hand.z>shoulders.z+.05f && Vector3.Distance(hand,shoulders+Vector3.right*(.2f*side))<.6f,
                        $"{asset} controls out of reach at {pitch:0}: {hand} from {shoulders}");
            }
            post.Gun.Cradle.localRotation=rest;
            // He turns on the spot in his hatch while the gun travels round its rim.
            Require(!post.Cover || post.Place.Ground().magnitude<.08f,$"{asset} gun turns beside its hatch: {post.Place}");
        }

        static void TrackTravel(FieldView.VehicleRig v,string asset,int stations,Battlefield map,Renderer[] parts,Person driver)
        {
            var distant=v.Body.Find(asset+"_Running_LOD1");
            Require(v.LeftRun!=null && v.RightRun!=null && distant && !v.TrackFrame.IsChildOf(distant),
                asset+" missing independent runs or distant running gear");
            if (v.Battery!=null || v.Bucket || asset=="ChinaAFT10" ||
                asset.EndsWith("Tank",StringComparison.Ordinal) || asset.EndsWith("IFV",StringComparison.Ordinal))
            {
                var paint=Finish(asset);
                var materials=Array.ConvertAll(parts,r=>r.sharedMaterial);
                foreach (var track in new[]{v.LeftRun,v.RightRun})
                {
                    var skin=track.Belt.GetComponent<SkinnedMeshRenderer>();
                    Require(skin && skin.sharedMaterial==paint && skin.rootBone==v.Body &&
                        skin.bones.Length==Mathf.RoundToInt(track.Length/v.Pitch)+2+2*stations &&
                        skin.bones.All(t=>t && t.parent==v.TrackFrame) && skin.sharedMesh &&
                        skin.sharedMesh.bindposeCount==skin.bones.Length && skin.sharedMesh.vertexCount>0 &&
                        skin.sharedMesh.subMeshCount==1 && skin.sharedMesh.GetIndexCount(0)>0,
                        asset+" lost a running gear pivot or split a track draw");
                    if (Application.isPlaying) continue;
                    int slot=Array.IndexOf(parts,skin);
                    var mesh=skin.sharedMesh;
                    var bones=skin.bones;
                    var bounds=skin.localBounds;
                    track.ReleaseSkin(parts);
                    Require(!skin && parts[slot] is null,asset+" retained an idle track renderer");
                    skin=track.RestoreSkin(parts,materials);
                    Require(parts[slot]==skin && skin.sharedMesh==mesh && skin.sharedMaterial==paint &&
                        skin.rootBone==v.Body && skin.bones.SequenceEqual(bones) && skin.localBounds==bounds &&
                        !skin.skinnedMotionVectors,asset+" lost the track binding after zooming back in");
                }
                // Everything in the file ships, so a mesh that no part wears is only weight.
                var model=Resources.Load<GameObject>("Field/Models/"+asset);
                var worn=model.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh)
                    .Concat(model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(s=>s.sharedMesh));
                Require(!Resources.LoadAll<Mesh>("Field/Models/"+asset).Except(worn).Any(),
                    asset+" still ships the single pieces of its tracks");
            }
            v.LeftRun.Draw(v.Run.x,v.Roll.x,v.EndRoll.x);
            v.RightRun.Draw(v.Run.y,v.Roll.y,v.EndRoll.y);
            foreach (var wheel in v.Hubs)
                Require(wheel.localPosition.x*Mathf.DeltaAngle(0,wheel.localEulerAngles.x)<0,
                    wheel.name+" turned with the opposite side");
            foreach (var belt in new[]{v.BeltL.Belt,v.BeltR.Belt})
                Require(belt.localPosition.x*belt.localPosition.z>0,asset+" shoe moving against its wheel");

            CheckRun(v,asset,stations,map,v.LeftRun,-1,driver);
            // The two sides can have different idler positions and shoe counts.
            if (v.RightRun.Length!=v.LeftRun.Length) CheckRun(v,asset,stations,map,v.RightRun,1,driver);
        }

        static void CheckRun(FieldView.VehicleRig v,string asset,int stations,Battlefield map,
            FieldView.TrackRun run,int hand,Person driver)
        {
            var distant=v.DistantGear;
            bool left=run==v.BeltL;
            string side=left ? "L" : "R";
            Transform Part(string name) => v.TrackFrame.Find(asset+"_"+name+"_Detail");
            var idler=Part("Idler"+side);
            float pivot=idler.localEulerAngles.x;
            run.Draw(0,0,0);
            float idlerTravel=Mathf.DeltaAngle(pivot,idler.localEulerAngles.x)*Mathf.Deg2Rad*run.DriveRadius;
            float travel=run==v.LeftRun ? v.Run.x-run.Length : v.Run.y;
            Require(Mathf.Abs(idlerTravel-travel)<.001f,asset+" idler slipped in the pivot");
            var shoes=new Transform[Mathf.RoundToInt(run.Length/v.Pitch)];
            shoes[0]=run.Belt;
            for (int i=1;i<shoes.Length;i++) shoes[i]=Part($"Pad{side}{i:00}");
            var wheelRow=Enumerable.Range(0,stations).Select(i=>Part((left ? "Roll" : "RollR")+i)).ToArray();
            float stroke=run.Stroke;
            // One roller drops into an unsupported hole. Its neighbour has to
            // lift the hull over the bank, then release it on the level road.
            float bank=FieldView.BodyLift(new[]{-3*stroke,stroke+.12f},stroke);
            Require(Mathf.Abs(bank-.12f)<.001f && FieldView.BodyLift(new[]{-3*stroke,0},stroke)==0,
                asset+" buried its running gear or followed an unloaded roller into a hole");
            float idle=wheelRow[0].localPosition.y;
            float teeth=run.DriveRadius*2*Mathf.PI/v.Pitch;
            Require(run.Radius>v.Radius && teeth>0 && Mathf.Abs(teeth-Mathf.Round(teeth))<.01f,
                asset+" track does not seat on the rollers or mesh with the drive");

            // Compress the front corner on the flat apron, unload it and settle.
            var at=map.Layout.home;
            float floor=map.Natural(at), sole=run.Belt.localPosition.y;
            using var counter=new AllocationCheck();
            long allocations=0;
            foreach (var push in new[]{new Vector3(-3.15f,3.61f,-.043f),new Vector3(3,-3,-.04f),new Vector3(0,0,.026f)})
            {
                // A blow never takes the hull past the travel of its own track.
                var ride=push*v.Stop(push);
                v.Body.SetPositionAndRotation(at.World(floor+ride.z),Quaternion.Euler(ride.x,0,ride.y));
                void Draw()
                {
                    System.Span<float> levels=stackalloc float[stations];
                    run.Ground(map,v.Body.position,v.Body.rotation,v.PrintWidth,false,levels);
                    float lift=FieldView.BodyLift(levels,stroke*v.Body.up.y);
                    Require(Mathf.Abs(lift)<.001f,asset+" hits a travel stop early");
                    for (int i=0;i<levels.Length;i++) levels[i]/=v.Body.up.y;
                    run.Seat(levels);
                    run.Draw(v.Run.x,v.Roll.x,v.EndRoll.x);
                }
                Draw();
                var front=wheelRow[0].position;
                counter.Start();
                Draw();
                allocations+=counter.Stop();
                Require(wheelRow[0].position==front,asset+" track moved on pause");
                float gap=distant.TransformPoint(-v.Track-v.PrintWidth,0,v.Front).y-floor;
                Require(Mathf.Abs(gap)<=stroke+.001f,asset+" distant tread left the apron during hull rock");
                foreach (var hub in wheelRow)
                    Require(Mathf.Abs(hub.position.y-floor-idle)<.003f && shoes.Any(s=>
                        Mathf.Abs(s.position.y-floor-sole)<.005f &&
                        (s.position.Ground()-hub.position.Ground()).sqrMagnitude<v.Pitch*v.Pitch),
                        asset+" lost ground contact during hull rock");
            }
            Debug.Log($"VEHICLES {asset} track redraws: {allocations} GC.Alloc events");

            v.Body.SetPositionAndRotation(at.World(floor),Quaternion.identity);
            // A repair and a hit on the other side can both happen out of sight.
            driver.Crew.Drive=left ? HullPart.RightTrack : HullPart.LeftTrack;
            var seen=new Motion(driver,1,0);
            v.Observe(seen,driver,0,false);
            var other=left ? v.BeltR : v.BeltL;
            Require(v.LooseRun==other && v.Manned && v.Posts.All(p=>p.Manned && !p.Hurt),
                asset+" track hit lost the wrong belt or its crew");
            driver.Crew.Treat();
            driver.Crew.Drive=left ? HullPart.LeftTrack : HullPart.RightTrack;
            v.Observe(seen,null,1,false);
            Require(v.LooseRun==other,asset+" revealed a hidden repair");
            v.Observe(new Motion(driver,1,2),driver,2,false);
            var plates=v.Spec.Plates;
            // VehiclePlates stores the model's lateral axis in Z.
            var track=plates.Fixed[plates.FirstTrack+(left ? 0 : 1)];
            Require(v.LooseRun==run && hand*track.center.z>0,
                asset+" dropped the healthy track");
            run.Derail(map,v.PrintWidth,false);
            // The first half lies beside the hull, the rest swings away behind it.
            var detached=shoes[shoes.Length/4];
            var laid=detached.position;
            Require(hand*detached.localPosition.x > v.Track+2*v.PrintWidth &&
                Mathf.Abs(laid.y-Footing.Surface(map,laid.Ground())-sole)<.001f,asset+" loose track above ground");
            // A link and its pad are some centimetres thick. Without them the rollers stand on the ground.
            Require(run.Bare>.03f && run.Bare<v.Radius && other.Bare==0,asset+" bare rollers above ground");
            v.Body.position+=Vector3.forward;
            driver.ImpactDirection=Vector2.Perpendicular(driver.Facing)*hand;
            v.Observe(new Motion(driver,1,3),driver,3,false);
            run.Derail(map,v.PrintWidth,false);
            Require(v.LooseRun==run && Vector3.Distance(laid,detached.position)<.001f,
                asset+" moved the loose track after towing or a later hit");
            // The tail must slide along the ground before the drive comes back, even after towing.
            var tail=shoes[^1];
            var before=tail.position;
            driver.Aid=.75f;
            v.Observe(new Motion(driver,1,3),driver,3,false);
            run.Draw(v.Run.x,v.Roll.x,v.EndRoll.x);
            run.Derail(map,v.PrintWidth,false);
            Require(v.LooseRun==run && Vector3.Distance(before,tail.position)>v.Pitch &&
                Vector3.Distance(tail.position,shoes[^2].position)<=v.Pitch+.01f,asset+" loose end did not feed along the ground");
            driver.Aid=0;
            driver.Crew.Treat();
            v.Observe(new Motion(driver,1,4),driver,4,false);
            run.Draw(v.Run.x,v.Roll.x,v.EndRoll.x);
            Require(v.LooseRun==null && run.Bare==0 && Mathf.Abs(detached.localPosition.x-hand*v.Track)<.001f,
                asset+" failed to refit the track");

            // Sweep alternating stops too. A belt can be closed on level ground
            // and still cut through a raised wheel or foul the sliding idler.
            var drive=Part("Drive"+side);
            var driveHub=drive.localPosition;
            var (first,last)=driveHub.z<idler.localPosition.z ? (drive,idler) : (idler,drive);
            for (int mask=0;mask<1<<stations;mask++)
            {
                for (int i=0;i<stations;i++) run.Suspend(i,(mask & 1<<i)==0 ? -1 : 1);
                run.Draw(v.Run.x,v.Roll.x,v.EndRoll.x,mask%2==0 ? stroke : 0);
                Require(drive.localPosition==driveHub,asset+" drive sprocket moved with tensioner");
                var prev=first.localPosition;
                for (int i=0;i<=stations;i++)
                {
                    var p=i==stations ? last.localPosition : wheelRow[i].localPosition;
                    float clearance=2*v.Radius;
                    if (i==0 || i==stations) clearance+=run.DriveRadius-run.Radius;
                    Require((p-prev).magnitude>clearance,asset+" rollers overlap at full stroke");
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
            var main=rig.Main;
            if (rig.Spec.Gun==null)
            {
                Require(main==null,asset+" unexpected moving barrel");
                return;
            }
            if (rig.Spec.MissilesOnly)
            {
                Require(main==null && !rig.Turret && rig.Body.Find(asset+"_Gimbal") &&
                    rig.Secondary.All(s=>s.Ring==rig.Body && s.Cradle.parent==rig.Body && s.Emitter.parent==s.Cradle),
                    asset+" missing sight or disconnected missile rails");
                return;
            }
            Require(main!=null && !main.HasLaunch(0) && rig.Emitter && rig.Cradle && rig.Turret &&
                rig.Emitter.parent==rig.Cradle && rig.Cradle.parent==rig.Turret,asset+" missing turret linkage");
            rig.Body.SetPositionAndRotation(new Vector3(124,7,116),Quaternion.Euler(9,44,-6));
            rig.Turret.localRotation=Quaternion.Euler(0,-73,0);
            rig.Cradle.localRotation=Quaternion.Euler(7,0,0);
            if (asset=="ChinaAFT10")
            {
                Require(rig.Cells?.Length==8 && rig.Station(VehicleMount.Main)==null &&
                    rig.Station(VehicleMount.Main,8)==null && Mathf.Abs(rig.CellDepth-2.55f)<.002f,
                    asset+" missing or ambiguous launch cells");
                var home=rig.Sight.localPosition;
                rig.RaiseSight(true,false,0);
                rig.Cradle.localRotation=Quaternion.Euler(VehicleLibrary.MissileElevation,0,0);
                var tips=new HashSet<Vector3>();
                for (int i=0;i<rig.Cells.Length;i++)
                {
                    var gun=rig.Station(VehicleMount.Main,i);
                    Require(gun.Emitter==rig.Emitter.Find(asset+"_Tube"+i.ToString("00")) &&
                        tips.Add(gun.Muzzle) && gun.Bore==main.Bore && !gun.HasLaunch(0),
                        asset+" duplicate or disconnected tip "+i);
                    gun.RememberLaunch(0);
                }
                Require(rig.Sight.localPosition==home+Vector3.up*1.164f,asset+" sight failed to lift");
                rig.RaiseSight(false,false,0);
                rig.Turret.localRotation=Quaternion.identity;
                Require(rig.Sight.localPosition==home &&
                    rig.Cells.All(g=>tips.Contains(g.LaunchAt(0)) && g.LaunchAt(0)!=g.Muzzle),
                    asset+" launch moved with the launcher");
                return;
            }
            if (asset=="FreeSPG9")
            {
                Require(rig.Backblast && rig.Backblast.parent==rig.Emitter &&
                    (rig.Backblast.position-main.Muzzle+main.Bore*2.11f).sqrMagnitude<.000001f,
                    asset+" backblast left the breech");
                main.Recoil(0,0);
                Require(main.HasLaunch(0) && main.LaunchAt(0)==rig.Emitter.position,asset+" recoilless tip moved");
                return;
            }
            if (rig.Spec.Build=="Tank")
            {
                var coax=rig.Station(VehicleMount.Coax);
                var roof=rig.Station(VehicleMount.Roof);
                var loader=rig.Station(VehicleMount.Loader);
                Require(coax!=null && roof!=null && loader!=null && coax.Emitter.parent==rig.Cradle &&
                    roof.Emitter.parent==roof.Cradle &&
                    roof.Cradle.parent==roof.Ring && roof.Ring.parent==rig.Turret &&
                    loader.Emitter.parent==loader.Cradle && loader.Cradle.parent==loader.Ring &&
                    loader.Ring.parent==rig.Turret && rig.SmokeL.parent==rig.Turret && rig.SmokeR.parent==rig.Turret,
                    asset+" disconnected secondary station");
                FieldView.AimStation(roof.Ring,roof.Cradle,Vector2.right,.27f,rig.Sight);
                FieldView.AimStation(loader.Ring,loader.Cradle,Vector2.down,-.05f);
                Require(Vector3.Dot(roof.Bore,Vector2.right.World(.27f).normalized)>.9999f &&
                    Vector3.Dot(loader.Bore,Vector2.down.World(-.05f).normalized)>.9999f &&
                    rig.Sight.localRotation==roof.Ring.localRotation && coax.Bore==main.Bore,
                    asset+" independent sights drifted on a slope");
            }
            var starts=new Vector3[rig.Secondary.Length];
            for (int i=0;i<rig.Secondary.Length;i++)
            {
                var station=rig.Secondary[i];
                var fit=rig.Spec.Secondary[i];
                if (fit.Id!=fit.Exit) continue;
                if (fit.Weapon==Weapon.Launcher)
                {
                    Require(station.Cradle!=rig.Cradle && station.Cradle.parent==(fit.OnHull ? rig.Body : rig.Turret) &&
                        station.Emitter.parent==station.Cradle,asset+" rail lost its own elevation hinge");
                    station.Cradle.localRotation=Quaternion.Euler(12,0,0);
                }
                if (fit.OnHull)
                    Require((fit.Shared ? station.Ring : station.Ring.parent)==rig.Body,asset+" forward gun followed the main turret");
                float recoil=fit.Weapon==Weapon.Launcher ? 0 : fit.Gun.Recoil;
                starts[i]=station.Muzzle-station.Bore*recoil;
                Require(!station.HasLaunch(0),asset+" appeared to fire at spawn");
                station.Recoil(0,recoil);
                Require(station.HasLaunch(0) && Vector3.Distance(starts[i],station.Muzzle)<.001f &&
                    station.Muzzle!=main.Muzzle,asset+" misplaced "+fit.Id+" recoil");
            }
            // The mesh generator places the emitter pivot on the open end.
            var tip=rig.Emitter.position;
            var bore=(tip-rig.Cradle.position).normalized;
            var twin=rig.Station(VehicleMount.Twin);
            Require((twin!=null)==(asset=="FreeIFV"),asset+" wrong number of main barrels");
            var second=twin?.Muzzle ?? default;
            main.Recoil(0,.12f);
            var from=rig.Emitter.position;
            if (twin!=null)
                Require(twin.Cradle==main.Cradle && (second-tip).magnitude>.1f &&
                    (twin.Muzzle-second+main.Bore*.12f).magnitude<.001f && twin.HasLaunch(0),
                    asset+" paired barrels did not recoil together");
            Require((from-tip+bore*.12f).magnitude<.001f && Vector3.Dot(main.Bore,bore)>.9999f &&
                main.HasLaunch(0) && (main.LaunchAt(0)-from).magnitude<.001f,asset+" round missed the sliding tip");

            // A moving flash, the tracer already away and a second round must
            // keep their own positions through a turn and recoil recovery.
            // Move with the muzzle's leftward sweep. World +X cancels most
            // of that turn on a short pintle like the pickup's DShK.
            rig.Body.position-=rig.Body.right;
            rig.Turret.localRotation=Quaternion.Euler(0,15,0);
            main.Recoil(0,.03f);
            Require((main.Muzzle-rig.Emitter.position).magnitude<.001f,asset+" flash separated from moving muzzle");
            Require((main.Muzzle-from).magnitude>.5f,asset+" turn did not move the muzzle clear");
            Require((main.LaunchAt(0)-from).magnitude<.001f,asset+" departure followed the moving muzzle");
            if (twin!=null)
            {
                var shot=new Shot(from,from+bore*40,1,0,false,true,Weapon.Autocannon,Strike.Pass,0,mount:VehicleMount.Twin);
                Require(Vector3.Distance(FieldView.RecordedLaunch(shot,rig,null),second-bore*.12f)<.001f,
                    asset+" second round followed the first barrel during a turn");
            }
            for (int i=0;i<rig.Secondary.Length;i++)
            {
                var station=rig.Secondary[i];
                var fit=rig.Spec.Secondary[i];
                if (fit.Id!=fit.Exit) continue;
                station.Recoil(0,0);
                var shot=new Shot(from,from+bore*40,1,0,false,true,fit.Weapon,Strike.Pass,0,mount:fit.Id);
                Require(Vector3.Distance(FieldView.RecordedLaunch(shot,rig,null),starts[i])<.001f &&
                    station.Muzzle!=starts[i],asset+" lost "+fit.Id+" departure during turn");
            }
            var missing=new Shot(tip,from,1,0,false,true,Weapon.MountedGun,Strike.Pass,0,mount:VehicleMount.SmokeL);
            Require(FieldView.RecordedLaunch(missing,rig,null)==tip,asset+" missing station borrowed main muzzle");
            main.Recoil(5,0);
            Require(main.HasLaunch(0) && (main.LaunchAt(0)-from).magnitude<.001f && main.HasLaunch(5) &&
                main.LaunchAt(5)==main.Muzzle,asset+" burst overwrote the previous departure");
            main.Recoil(Shot.RetentionTicks+1,.05f);
            Require(!main.HasLaunch(0) && main.HasLaunch(5),asset+" stale departure after slot reuse");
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

            var shoe=Marker("TrackLMin");
            var skirt=Marker("HullMin");
            var track=(shoe+Marker("TrackLMax"))*.5f;
            // At mid-track height the side skirt intercepts the round first.
            SideScar(track,skirt.x,rig.Body,"skirt");
            track.y=(shoe.y+skirt.y)*.5f;
            SideScar(track,shoe.x,rig.TrackFrame,"exposed track");

            void SideScar(Vector3 target,float outer,Transform part,string label)
            {
                var start=rig.Body.TransformPoint(target+Vector3.right*(Mathf.Sign(target.x)*20));
                var round=new Shot(start,rig.Body.TransformPoint(target),1,15,true,true,Weapon.Autocannon,Strike.Armor);
                FieldView.HullSurface(rig,round,start,out var hit,out var outward);
                FieldEffects.MarkHull(rig,new Shot(round,start,hit),outward,.48f);
                var scar=rig.ContactPoint;
                turret.Rotate(0,90,0);
                target.x=outer;
                Require((hit-rig.Body.TransformPoint(target)).magnitude<.001f && rig.ContactPart==part &&
                    (scar-hit).magnitude<.05f && scar==rig.ContactPoint,asset+" scar left the "+label+" face");
            }
        }

        // Exercise the imported hierarchy through work, a pause, and stowing
        // while moving. A missing parent can look fine in the rest pose.
        static void Deployment(Battlefield map,Profile model,Faction equipment,FieldView.VehicleRig rig,Transform body,string asset)
        {
            var role=model.Family;
            var unit=new Section(0,1,model,"Rig",map.Yard,-1,map,0,faction:equipment).Leader;
            // As on the field: the hull stands where its driver is and looks where he looks. The model's front is its -z.
            body.SetPositionAndRotation(unit.Position.World(map.Natural(unit.Position)),Quaternion.LookRotation(-unit.Facing.World(0)));
            var moving=role switch {
                Role.Mole=>rig.Stick,
                _ when rig.Backblast=>rig.Gate,
                Role.IFV or Role.AFV or Role.Warden=>rig.Gate ? rig.Gate : rig.LeftDoor,
                Role.Hauler=>body.Find(asset+(model==Profile.FieldBus?"_Mast":"_Bow_Detail")),
                Role.Ambulance when rig.Slider=>rig.Gate,
                _=>body.Find(asset+"_Step_Detail")
            };
            Require(moving,asset+" missing deployment joint");
            unit.Team.Reserve=1;
            unit.Duty=Duty.Moving;
            rig.Deploy(role,new Motion(unit,1,0),0,false,map);
            var home=moving.localRotation;
            var position=moving.localPosition;
            Vector3 slideHome=rig.Slider ? rig.Slider.localPosition : default;
            if (rig.CabDoorL) Require(rig.CabDoorR,asset+" missing opposite cab door");
            void CheckCabTravel(bool open=false)
            {
                if (!rig.CabDoorL) return;
                bool Clear(Transform door)
                {
                    // Follow the free edge relative to the centreline, independent of L/R naming.
                    float hinge=door.localPosition.x;
                    float length=door.GetComponent<MeshFilter>().sharedMesh.bounds.max.z;
                    float edge=hinge+(door.localRotation*Vector3.forward).x*length;
                    return length>0 && Mathf.Abs(edge)-Mathf.Abs(hinge)>=(open ? .85f*length : 0);
                }
                Require(Clear(rig.CabDoorL) && Clear(rig.CabDoorR),asset+" cab door swung into the cabin");
                Require((!rig.SideDoorL || Clear(rig.SideDoorL) && rig.SideDoorL.localRotation==rig.CabDoorL.localRotation) &&
                    (!rig.SideDoorR || Clear(rig.SideDoorR) && rig.SideDoorR.localRotation==rig.CabDoorR.localRotation),
                    asset+" blocked passenger exit");
                if (rig.Slider)
                {
                    float gap=Mathf.Abs(rig.Slider.localPosition.x)-Mathf.Abs(slideHome.x);
                    Require(gap>=(rig.Slider.localPosition.z>slideHome.z+.001f ? .1f : 0),asset+" slider scraped the body");
                }
            }
            if (rig.Canopy && rig.BenchL)
                Require(rig.BenchR && (rig.BenchL.localRotation*Vector3.right).y>.99f &&
                    (rig.BenchR.localRotation*Vector3.left).y>.99f,asset+" cargo rests on lowered seats");
            if (model==Profile.FieldBus)
            {
                var road=new Motion(unit,1,0);
                rig.Sway=2;
                rig.Deploy(role,road,.1f,true,map);
                var bend=moving.localRotation;
                rig.Sway=0;
                rig.Deploy(role,road,0,true,map);
                Require(Quaternion.Angle(bend,home)>1 && Quaternion.Angle(bend,moving.localRotation)<.1f,
                    "bus mast did not flex or moved on pause");
                for (int i=0;i<90;i++) rig.Deploy(role,road,1f/60,true,map);
                Require(Quaternion.Angle(moving.localRotation,home)<.1f,"bus mast never settled");
            }
            if (model.SeatsFor(equipment)>0 && role!=Role.Ambulance)
            {
                unit.Duty=Duty.Waiting;
                void Boarding(int tick,int step,float fraction=1)
                {
                    unit.Team.Gate=tick;
                    unit.Team.GateStep=step;
                    rig.Deploy(role,new Motion(unit,fraction,0),Skirmish.Step,true,map);
                }
                var exit=rig.LeftDoor ? rig.LeftDoor : rig.Gate;
                int duration=unit.Team.OpenTicks;
                Boarding(duration/2,1,.5f);
                var midway=exit.localRotation;
                Boarding(duration,0);
                Require(Quaternion.Angle(Quaternion.identity,exit.localRotation)>75 &&
                    (!rig.CabDoorL || rig.CabDoorL.localRotation==Quaternion.identity) &&
                    (!rig.BenchL || rig.BenchL.localRotation==Quaternion.identity) &&
                    (!rig.Cargo || rig.Cover==0 && !rig.FreightChanged),asset+" obstructed the first rider");
                Boarding(duration/2-1,-1,.5f);
                Require(Quaternion.Angle(midway,exit.localRotation)<.1f,asset+" jumped on reversing the door");
                Boarding(0,0);
                Require(exit.localRotation==Quaternion.identity,asset+" kept the passenger exit open");
                rig.Deploy(role,new Motion(unit,1,0),0,false,map);
            }
            unit.Duty=Duty.Working;
            unit.Team.Reserve=0;
            var work=new Motion(unit,1,1);
            float swing=0;
            for (int i=0;i<144;++i)
            {
                rig.Deploy(role,work,1f/30,true,map);
                CheckCabTravel();
                if (asset=="RivalAFV" && rig.Work<.27f)
                    Require(rig.LeftDoor.localRotation==Quaternion.identity,asset+" opened onto folded steps");
                swing=Mathf.Max(swing,Quaternion.Angle(home,moving.localRotation));
            }
            Require(swing>5,$"{moving.name} never moved");
            if (asset is "RivalAFV" or "ChinaAFV" or "ChinaAmbulance" or "ChinaHauler")
                Require(rig.CabDoorL && rig.SideDoorL && rig.SideDoorR,asset+" missing a passenger door");
            if (role==Role.Ambulance)
            {
                Require(rig.CabDoorL && body.Find(asset+"_RoofLight") is Transform lamp &&
                    lamp.localPosition==rig.RoofLight && body.Find(asset+"_SeatMedic"),
                    asset+" patient compartment or beacon disconnected");
                if (asset=="FreeAmbulance")
                    Require(rig.Slider && rig.Slider.localPosition.z>slideHome.z+1.3f &&
                        (rig.Gate.localRotation*Vector3.down).z>.98f,asset+" loading doors obstruct the stretcher");
                else
                    Require(rig.LeftDoor && rig.RightDoor && (asset!="RivalAmbulance" || rig.SideDoorR),
                        asset+" missing a patient door");
            }
            if (rig.CabDoorL)
            {
                // The crew of a digger works from its seats.
                CheckCabTravel(open:!rig.Cab);
                if (asset=="RivalAFV")
                {
                    var hatch=body.Find(asset+"_Hatch0");
                    Require(rig.Sight.parent==rig.Cradle && body.Find(asset+"_SeatCommander") &&
                        (hatch.localRotation*Vector3.back).y>.95f,asset+" remote station moved its operator or blocked a hatch");
                    rig.Yaw=180;
                    rig.Deploy(role,work,0,true,map);
                    Require(hatch.localRotation==Quaternion.identity,asset+" raised a hatch through the gun");
                    rig.Yaw=0;
                    rig.Deploy(role,work,0,true,map);
                }
                if (asset=="AFV")
                {
                    var outer=rig.Gate.GetComponent<MeshFilter>().sharedMesh.bounds.max;
                    float lip=(rig.Gate.localPosition+rig.Gate.localRotation*outer).y;
                    Require(lip>=0 && lip<.08f,asset+" ramp missed the road");
                }
                if (asset=="ChinaAFV")
                    Require(rig.Sight.parent==rig.Cradle && rig.LeftDoor && !rig.Gate &&
                        rig.Turret.Find(asset+"_SeatGunner"),asset+" lost the protected gunner or rear exit");
            }
            if (role==Role.Mole)
            {
                // On a backhoe loader only the arm swings. The driver turns round on his seat, and the light stays on the roof.
                Require(rig.Swivel && rig.Swivel.Find(asset+"_SeatDriver") && (rig.Spec.DigsAft ? body : rig.Cab).Find(asset+"_CabLight") &&
                    rig.Bucket.Find(asset+"_Teeth"),asset+" excavator lost the driver, work light or cutting edge");
                System.Action CheckCylinder(string name,Transform link,Transform movingLink)
                {
                    var barrel=link.Find(asset+"_"+name+"Ram_Detail");
                    var rod=movingLink.Find(asset+"_"+name+"Rod_Detail");
                    Require(barrel && rod,asset+" missing "+name+" pins");
                    var axis=barrel.InverseTransformDirection((rod.position-barrel.position).normalized);
                    return () => Require(Vector3.Dot(barrel.TransformDirection(axis),
                            (rod.position-barrel.position).normalized)>.9999f &&
                        Quaternion.Angle(barrel.rotation,rod.rotation)<.1f &&
                        barrel.localScale==Vector3.one && rod.localScale==Vector3.one,
                        asset+" bent or stretched "+name+" cylinder");
                }
                var lift=CheckCylinder("Lift",rig.Cab,rig.Boom);
                var reach=CheckCylinder("Reach",rig.Boom,rig.Stick);
                var curl=CheckCylinder("Curl",rig.Stick,rig.Bucket);
                // Leave the pad and aim at a cut beside the tracks for one full stroke.
                float tail=rig.Spec.Backhoe;
                Require(tail==0 || Mathf.Abs(tail-rig.CabPivot.z)<.01f,$"{asset} arm turns {rig.CabPivot.z:F2} m behind the middle, {tail} m by the rules");
                var beside=Vector2.Perpendicular(unit.Facing);
                var cut=unit.Position+(tail>0 ? beside*4.35f-unit.Facing*(tail+1.5f) : Vector2.right*6);
                unit.Team.Work=new Assignment { Type=Works.Trench, Start=cut };
                work=new Motion(unit,1,2);
                var scale=rig.Boom.localScale;
                var dump=Vector3.zero;
                float peak=0;
                for (int i=0;i<144;++i)
                {
                    var before=rig.Cab.localRotation;
                    rig.Deploy(role,work,1f/30,true,map);
                    Require(Quaternion.Angle(before,rig.Cab.localRotation)<=rig.Spec.Slew/30+.01f &&
                        rig.Boom.localScale==scale,asset+" cab snapped or boom changed length");
                    lift();
                    reach();
                    curl();
                    if (rig.Spill<=peak) continue;
                    peak=rig.Spill;
                    dump=rig.BucketEdge;
                }
                var edge=rig.BucketEdge;
                Require(peak>0 && dump.y>edge.y && (dump.Ground()-cut).magnitude>1 &&
                    rig.Spill==0 && (edge-cut.World(map.GroundHeight(cut))).magnitude<.1f,
                    asset+" failed to lift, dump and return to the cut");
                float clear=Mathf.Abs(Vector2.Dot(dump.Ground()-cut,beside));
                Require(tail==0 || clear>TrenchBanks.LipHalf+TrenchBanks.Spill,$"{asset} tipped its earth {clear:F1} m from the middle of the trench, back into it");
                var wear=new FieldView.FieldWear();
                wear.Observe(map,unit.Key,role,work,0,0,rig.Track);
                wear.Observe(map,unit.Key,role,work,4,1,rig.Track);
                Require(wear.Bucket.Dirt>0 && wear.First.Grade==0 && wear.Second.Grade==0,
                    asset+" did not keep excavated soil on the bucket alone");
            }
            if (model==Profile.FieldBus)
            {
                static float Reach(Transform door,Vector3 along) => (door.localRotation*along).x;
                Require(rig.LeftDoor && rig.RightDoor && rig.SideDoorL && rig.SideDoorR &&
                    Reach(rig.LeftDoor,Vector3.back)<-.99f && Reach(rig.RightDoor,Vector3.forward)<-.99f &&
                    Reach(rig.SideDoorL,Vector3.forward)>.99f && Reach(rig.SideDoorR,Vector3.back)>.99f,
                    asset+" front or middle entry blocked");
            }
            else if (rig.LeftDoor)
            {
                var left=rig.LeftDoor.localRotation*Vector3.right;
                Require(left.z*rig.LeftDoor.localPosition.x<0,asset+" rear door swung into the cabin");
                if (rig.RightDoor)
                {
                    var right=rig.RightDoor.localRotation*Vector3.right;
                    Require(Vector3.Dot(left,right)<-.65f && right.z*rig.RightDoor.localPosition.x<0,
                        asset+" panels failed to open away from one another");
                }
            }
            if (rig.LeftLid || rig.RightLid)
            {
                Require(rig.LeftLid && rig.RightLid &&
                    (rig.LeftLid.localRotation*Vector3.right).y*rig.LeftLid.localPosition.x<0 &&
                    (rig.RightLid.localRotation*Vector3.right).y*rig.RightLid.localPosition.x<0,
                    asset+" passage lids did not lift outward");
                rig.Yaw=165;
                rig.Deploy(role,work,0,true,map);
                Require(rig.LeftLid.localRotation==Quaternion.identity && rig.RightLid.localRotation==Quaternion.identity,
                    asset+" raised a roof panel through the gun");
                rig.Yaw=0;
                rig.Deploy(role,work,0,true,map);
                Require(Quaternion.Angle(Quaternion.identity,rig.LeftLid.localRotation)>90,
                    asset+" passage did not reopen when clear");
            }
            if (rig.Canopy)
            {
                if (rig.BenchL)
                    Require(rig.BenchL.localRotation==Quaternion.identity && rig.BenchR.localRotation==Quaternion.identity,
                        asset+" empty truck kept its seats folded");
                var cargo=rig.Cargo.GetComponent<MeshFilter>().sharedMesh.bounds;
                float centre=rig.Cargo.localPosition.z+cargo.center.z;
                float hinge=rig.Gate.localPosition.z;
                const float slot=FieldView.FreightLift.Slot;
                for (int i=0;i<=40;i++)
                {
                    var handoff=new FieldView.FreightPose(i/40f,false,false);
                    float first=FieldView.FreightLift.OnBed(handoff.Back,centre,hinge,slot);
                    float second=FieldView.FreightLift.OnBed(handoff.Front,centre,hinge,-slot);
                    Require(first<=hinge+.001f && first-second>=FieldView.FreightLift.SkidDepth &&
                        second-FieldView.FreightLift.SkidDepth*.5f>=rig.Canopy.localPosition.z,
                        asset+" skids overlap or miss the load bed");
                }
                // Both the canvas and the cargo net retract along the bed.
                // Their rollers sit at different heights above the deck.
                float start=rig.Canopy.localPosition.z;
                float run=Mathf.Abs(position.z-start);
                Require(run>3.9f && Mathf.Abs(moving.localPosition.z-start)<run*.08f,
                    $"{asset} roller stopped {Mathf.Abs(moving.localPosition.z-start):F2} m short on a {run:F2} m bed");
            }
            var held=moving.localRotation;
            float phase=rig.DigCycle;
            if (rig.Gate) rig.Gate.hasChanged=false;
            if (rig.Canopy) rig.Canopy.hasChanged=false;
            rig.Deploy(role,work,0,true,map);
            Require(Quaternion.Angle(held,moving.localRotation)<.1f && rig.DigCycle==phase,$"{moving.name} moved on pause");
            Require((!rig.Gate || !rig.Gate.hasChanged) && (!rig.Canopy || !rig.Canopy.hasChanged),
                asset+" rewrote a stationary gate or canvas on pause");
            if (rig.Cab)
            {
                // Interrupt a new job while the cab still faces the previous cut.
                unit.Team.Work=null;
                rig.Deploy(role,new Motion(unit,1,3),1f/30,true,map);
            }
            unit.Duty=Duty.Moving;
            unit.Team.Reserve=1;
            for (int i=0;i<60;++i)
            {
                rig.Deploy(role,new Motion(unit,1,4),1f/30,true,map);
                CheckCabTravel();
            }
            if (rig.Cab)
                Require(Quaternion.Angle(rig.Cab.localRotation,Quaternion.Euler(0,rig.Model.Fold.y,0))<.1f && rig.Work==0 && rig.Spill==0 && rig.DigCycle==0,
                    asset+" interrupted excavator did not finish stowing");
            if (rig.LeftDoor)
                Require(Quaternion.Angle(Quaternion.identity,rig.LeftDoor.localRotation)<.1f &&
                    (!rig.RightDoor || Quaternion.Angle(Quaternion.identity,rig.RightDoor.localRotation)<.1f),
                    asset+" doors failed to latch");
            if (model==Profile.FieldBus)
                Require(rig.SideDoorL.localRotation==Quaternion.identity && rig.SideDoorR.localRotation==Quaternion.identity,
                    asset+" middle doors stayed open in motion");
            if (rig.CabDoorL)
                Require(rig.CabDoorL.localRotation==Quaternion.identity && rig.CabDoorR.localRotation==Quaternion.identity,
                    asset+" cab doors stayed open in motion");
            if (rig.Slider)
                Require(rig.Slider.localPosition==slideHome && rig.Gate.localRotation==Quaternion.identity,
                    asset+" sliding door or liftgate stayed open in motion");
            if (asset=="FreeWarden" || rig.Cargo && rig.BenchL)
            {
                Require(rig.BenchL && rig.BenchR && (rig.BenchL.localRotation*Vector3.right).y>.99f &&
                    (rig.BenchR.localRotation*Vector3.left).y>.99f,asset+" did not fold unoccupied benches");
                var occupied=new Motion(unit,1,5,passengers:true);
                rig.Deploy(role,occupied,0,true,map);
                Require((rig.BenchL.localRotation*Vector3.right).y>.99f,"bench moved on pause");
                void Ride(in Motion pose)
                {
                    for (int i=0;i<30;i++)
                    {
                        rig.Deploy(role,pose,1f/30,true,map);
                        if (!rig.Cargo) continue;
                        Require(pose.Loaded && rig.CargoBlend==1 && !rig.FreightChanged &&
                            rig.PlateFrame(rig.Cargo)==body,asset+" riders changed freight or its hit volume");
                    }
                }
                Ride(occupied);
                Require(rig.BenchL.localRotation==Quaternion.identity && rig.BenchR.localRotation==Quaternion.identity,
                    asset+" folded occupied seats on the road");
                var level=body.rotation;
                body.rotation=Quaternion.Euler(7,68,-9);
                int seats=model.SeatsFor(equipment);
                Require(!rig.TryPassengerSeat(-1,out _,out _) && !rig.TryPassengerSeat(seats,out _,out _),
                    asset+" offered a non-existent seat");
                // Round the gun of a pickup they sit on the side wall over the bench and look out.
                bool rail=rig.Berths.Length>0;
                Require(!rail || rig.Berths.Length==seats,asset+" and the rule disagree about its riders");
                for (int i=0;i<seats;i++)
                {
                    var marker=body.Find(asset+"_SeatPassenger"+i);
                    float side=Mathf.Sign(marker.localPosition.x);
                    Require(rig.TryPassengerSeat(i,out var hips,out var orientation) && rig.BenchHeight>0 &&
                        Vector3.Dot(orientation*Vector3.up,body.up)>.999f &&
                        Vector3.Dot(orientation*Vector3.forward,body.right)*side*(rail ? -1 : 1)<-.999f,
                        asset+" rider "+i+" leaned or faced the wrong way on a slope");
                    // The models have their tail at +z, so the bench on the left of the road lies at +x.
                    Require(!model.OpenBed || unit.Team.OnLeft(i)==side>0,asset+" rider "+i+" climbs in on the wrong half of the gate");
                    var over=body.InverseTransformPoint(hips)-marker.localPosition;
                    Require(rail ? over.x*side is >.15f and <.25f && over.y is >.2f and <.3f && Mathf.Abs(over.z)<.3f &&
                            rig.Berths[i].Seat==i+unit.Team.CrewSize && (i%3==0 || rig.Berths[i-1].Hips.z-rig.Berths[i].Hips.z<-.5f) :
                        (over-.10f*Vector3.up).magnitude<.001f && Mathf.Abs(Vector3.Dot(hips-rig.Gate.position,body.up)-
                            rig.BenchHeight-.10f)<.001f,asset+" rider "+i+" left his seat");
                }
                body.rotation=level;
                if (rig.Cargo)
                {
                    // Seated men leave room for one row of the very same cases. Nothing may be squeezed to fit.
                    Bounds Load() => rig.Cargo.GetComponent<MeshFilter>().sharedMesh.bounds;
                    var row=Load();
                    Require(rig.Cargo.localScale==Vector3.one && Mathf.Abs(row.center.x)+row.extents.x<.55f && rig.Cover==0,
                        asset+" freight blocked the riders");
                    Ride(new Motion(unit,1,6));
                    var full=Load();
                    Require(rig.Cargo.localScale==Vector3.one && rig.Cover==1 && full.size.x>1.4f*row.size.x &&
                        Mathf.Abs(full.size.y-row.size.y)<.01f && Mathf.Abs(full.size.z-row.size.z)<.01f,
                        asset+" failed to restore freight");
                }
            }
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
            Person Unit(Role role)
            {
                var model=Profile.Roster[(int)role];
                return new Section(0,1,model,"Sample",map.Yard,-1,map,0,faction:Owner(model)).Leader;
            }
            var carrier=Unit(Role.AFV);
            var pose=new Motion(carrier,1,0);
            Require(pose.Wear==0 && pose.DamageTick==-1,"new carrier already damaged");
            carrier.ResolveInjury(map,true,0,12);
            carrier.Target=Unit(Role.Line);
            carrier.ShotFacing=Vector2.left;
            carrier.FireUntil=20;
            pose=new Motion(carrier,1,13);
            Require(!pose.Dead && pose.DamageTick==12 && Mathf.Approximately(pose.Wear,1f/carrier.Team.Durability) &&
                pose.InjuryTick==-1 && pose.ActionFacing==Vector2.left,"first damage or gesture lost");
            Require(new Motion(carrier,1,20).ActionFacing==Vector2.zero,"idle vehicle revealed a heading");
            carrier.Wound(false,21,damage:carrier.Team.Durability-2);
            carrier.Wound(false,22);
            carrier.Wound(false,23);
            pose=new Motion(carrier,1,24);
            Require(pose.Dead && pose.Wear==1 && pose.DamageTick==22 && !carrier.Mobile &&
                !carrier.Cleared,"wreck timestamp changed or wreck gone unsalvaged");
            carrier.Scrapped=true;
            Require(carrier.Cleared && new Motion(carrier,1,24).Recovered,"salvaged wreck still stands");

            var truck=Unit(Role.Hauler);
            truck.Team.Reserve=0;
            Require(!new Motion(truck,1,0).Loaded,"empty cargo mesh");
            truck.Team.Reserve=1;
            Require(new Motion(truck,1,1).Loaded,"missing cargo mesh");
            truck.Wound(false,2);
            Require(!new Motion(truck,1,2).Loaded && truck.Team.Reserve==0,"lost cargo retained");
            truck=Unit(Role.Hauler);
            truck.Team.BeginTransfer(3);
            Require(new Motion(truck,1,4).Transferring && !new Motion(truck,1,truck.Team.TransferUntil).Transferring,
                "field transfer never started or never ended");
            var parked=new Motion(map.Yard,Vector2.right,0,Freight.Unloading,true,idle:true);
            var unloading=new Motion(map.Yard,Vector2.right,0,Freight.Unloading,true);
            Require(parked.Pose==Duty.Waiting && !parked.Transferring && unloading.Transferring,
                "idle truck staged a transfer");
            var offline=new Motion(map.Yard,Vector2.right,4,Freight.Outbound,true,idle:true);
            Require(offline.Speed==0 && offline.Pose==Duty.Waiting && offline.Loaded && !offline.Transferring,
                "Stopped schedule replayed the last leg or discarded cargo");
            Require(FieldView.VehicleRig.Hinge(0)==0 && FieldView.VehicleRig.Hinge(1)==1 &&
                FieldView.VehicleRig.Hinge(.46f) is >.2f and <.8f && FieldView.VehicleRig.Hinge(.87f)>1,
                "service gate lost its swing or its stop");
        }

        static void FiniteLoads()
        {
            var layout=CheckTerrain.Flat();
            var armed=Profile.Orders.Where(m=>!Profile.Retired(m.Family) &&
                (m.DirectArmor || Profile.Battery(m.Family) || Profile.TankHunter(m.Family)));
            foreach (var fleet in armed.GroupBy(Owner))
                CheckLoads(new Skirmish(layout,new MatchRules(BattleMode.Conquest,alderFaction:fleet.Key)),fleet);
        }

        static void CheckLoads(Skirmish game,IEnumerable<Profile> fleet)
        {
            // Keep the firing lane clear of the whole opening column, including the rear ranks.
            var at=game.Map.Size.Center;
            var foot=game.StageCheck(-1,Role.Line,at+Vector2.right*18).Leader;
            var hull=game.StageCheck(-1,Role.IFV,at+Vector2.right*32).Leader;
            foreach (var model in fleet)
            {
                // The one before it makes room. No crew fires through its own side.
                foreach (var team in game.Teams(1).Skip(game.OpeningCount)) team.Leader.Position+=Vector2.left*12;
                var unit=game.StageCheck(1,model,at);
                var card=game.Groups[unit.Id];
                var p=unit.Leader;
                int capacity=model.StoresFor(unit.Equipment), cost=model.RoundCost;
                Require(capacity>0 && p.Ammo==capacity && !card.LowAmmo,model.Name+" missing its first load");
                p.Target=hull;
                for (int i=0;i<capacity;i++)
                {
                    Require(p.SpendRound() && p.Ammo==capacity-i-1,model.Name+" free or missing round");
                    Require(p.LastBlast==(i>=capacity-model.BlastFor(unit.Equipment)),model.Name+" switched rounds early");
                }
                Require(!p.SpendRound() && p.Ammo==0 && !card.EmptyAmmo && unit.Reserve==model.Cargo,
                    model.Name+" fired on empty, consumed cargo or reported too early");
                game.Headquarters.ReportNow(10,unit);
                Require(card.EmptyAmmo && card.LowAmmo,model.Name+" masked an empty magazine");
                int stock=cost*capacity+cost-1;
                Require(p.ReloadVehicle(ref stock,cost-1)==0 && p.Ammo==0,model.Name+" accepted partial stores");
                Require(p.ReloadVehicle(ref stock,stock)==cost*capacity && stock==cost-1 &&
                    p.Ammo==capacity && p.BlastAmmo==model.BlastFor(unit.Equipment) && card.EmptyAmmo,
                    model.Name+" lost stores or reported before delivery");
                game.Headquarters.ReportNow(20,unit);
                Require(!card.LowAmmo && unit.Reserve==model.Cargo,model.Name+" stayed low after refill");
                if (model.Family!=Role.Tank) continue;
                p.Target=foot;
                var first=game.StageShot(p,foot);
                Require(p.LastBlast,"wrong round for a foot contact");
                p.Target=hull;
                var second=game.StageShot(p,hull);
                Require(!p.LastBlast,"failed to change rounds");
                Require(first.Side==1 && second.Side==1 && first.BlastRound && !second.BlastRound,"target change altered an earlier flight");
                p.Target=foot;
                for (int i=1;i<model.BlastFor(unit.Equipment);i++) Require(p.SpendRound() && p.LastBlast,"lost Blast");
                Require(p.SpendRound() && !p.LastBlast && p.BlastAmmo==0,"no fallback for an empty Blast pool");
            }
        }

        static void LastBurst()
        {
            var flat=CheckTerrain.Flat();
            var game=flat.Encounter();
            foreach (var squad in game.Teams(1)) squad.HoldFire=true;
            var at=new Vector2(18.5f,120.5f);
            var team=game.StageCheck(1,Role.IFV,at);
            var actor=team.Leader;
            var target=game.StageCheck(-1,Role.Tank,at+Vector2.right*42);
            target.Leader.HoldShots();
            // A tank that is hit hides in its own smoke. This one has none left.
            target.Leader.Crew.SmokeSpent=target.Vehicle.SmokeBanks;
            actor.Ammo=2;
            int fired=0,left=0,right=0;
            void Observe()
            {
                for (int i=0;i<240;i++)
                {
                    game.Tick();
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=1) continue;
                        if (shot.Mount==VehicleMount.MissileL && shot.Weapon==Weapon.Launcher) ++left;
                        else if (shot.Mount==VehicleMount.MissileR && shot.Weapon==Weapon.Launcher) ++right;
                        else
                        {
                            Require(shot.Mount==VehicleMount.Main && shot.Weapon==Weapon.Autocannon,
                                "An unexpected station spent a cannon round");
                            ++fired;
                        }
                    }
                }
            }
            Observe();
            Require(fired==2 && actor.Burst==0 && actor.Ammo==0 && team.Reserve==team.Capacity,
                $"Short load fired {fired} times or consumed freight");
            Require(left==1 && right==1,"The two rails did not fire independently of the short cannon load");
            int stores=3*team.Stats.RoundCost;
            actor.ReloadVehicle(ref stores,stores);
            Observe();
            Require(fired==5 && left==1 && right==1 && actor.Ammo==0 && stores==0 && team.Reserve==team.Capacity,
                $"Expected one fresh burst after service, got {fired-2} shots");
        }

        static void ArmorEngagements()
        {
            var game=new Skirmish(Vale.Load());
            var at=new Vector2(60.5f,120.5f);
            var tank=game.StageCheck(1,Role.Tank,at).Leader;
            var seeker=game.StageCheck(1,Role.AntiArmor,at+Vector2.up*12).People[0];
            var rockets=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns));
            var launcher=rockets.StageCheck(1,Role.AntiArmor,rockets.Map.Size.Center).Leader;
            var target=game.StageCheck(-1,Role.Tank,at+Vector2.right*40).Leader;
            var light=game.StageCheck(-1,Role.AFV,target.Position+Vector2.up*12).Leader;
            var foot=game.StageCheck(-1,Role.Line,target.Position+Vector2.down*12).Leader;
            float Chance(Person p,Person q,float distance=40) => game.VehicleEngagementChance(p,q,distance);
            // At close range 1 minus the tail can round to exactly one. Compare the tail itself.
            float Miss(Person p,Person q) => game.VehicleMissChance(p,q,40);
            float clear=Chance(tank,target), steady=Chance(launcher,target), miss=Miss(tank,target);
            Require(seeker.Seeker && Chance(seeker,target)==LauncherSpec.Reliability &&
                Chance(seeker,light,seeker.Range)==LauncherSpec.Reliability,"a guided shot still rolled for size or distance");
            Require(launcher.Launcher && steady>.5f && clear>.5f && miss>0 &&
                Chance(tank,target,tank.Range)<clear && Chance(launcher,target,launcher.Range)<steady,
                "single shots lost their useful range or distance falloff");
            float effective=Chance(launcher,target,Person.AntiArmorEffective);
            Require(steady>effective && effective>Chance(launcher,target,launcher.Range) &&
                Chance(tank,foot,tank.Range)/Chance(tank,foot)<Chance(tank,target,tank.Range)/clear,
                "launcher envelope or relative loss of accuracy on small targets ignored");
            float oblique=Miss(tank,light);
            // Compare bows at the same aspect. The carrier presents its long side from the offset spawn.
            light.Facing=light.TurretFacing=(tank.Position-light.Position).normalized;
            float bow=Miss(tank,light);
            Require(miss<bow && bow<Miss(tank,foot) && oblique<bow,"target size or aspect ignored");
            tank.Velocity=Vector2.right*tank.Team.Stats.Speed;
            launcher.Strain=.5f;
            Require(Miss(tank,target)>miss && Chance(launcher,target)<steady,"motion or pressure ignored");

            void Hit(Person victim,Weapon weapon,bool blast=false)
            {
                var shot=new Shot(at.World(1),victim.Position.World(1),-victim.Team.Side,game.Ticks,true,true,weapon,
                    Strike.Armor,blastRound:blast);
                game.Impact(shot,victim,null,false);
            }
            float before=Miss(target,tank);
            Hit(target,Weapon.Cannon,true);
            Require(target.Injuries==2 && Miss(target,tank)>before,"Blast fallback or hit reaction lost");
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

        static void TwinBurst(Vale flat)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:Faction.FreeTowns));
            game.StageEncounter(0);
            var at=game.Map.Size.Center;
            var gun=game.StageCheck(1,Role.IFV,at).Leader;
            var target=game.StageCheck(-1,Role.Tank,at+Vector2.right*42).Leader;
            target.HoldShots();
            gun.Ammo=3;
            int start=0, fired=0;
            for (int i=0;i<240 && fired<3;i++)
            {
                game.Tick();
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side!=1 || shot.Weapon!=Weapon.Autocannon) continue;
                    if (fired==0) start=shot.Tick;
                    Require((shot.Tick-start)*50+shot.OffsetMs==30*fired &&
                        shot.Mount==(fired==1 ? VehicleMount.Main : VehicleMount.Twin),
                        "Twin guns lost a barrel or a sub-tick launch");
                    ++fired;
                }
            }
            Require(fired==3 && gun.Ammo==0 && gun.Burst==0,"Twin guns spent the wrong number of rounds");
        }

        static void MountedGuns()
        {
            var flat=CheckTerrain.Flat();
            TwinBurst(flat);
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:faction));
                var role=game.Company.LightTransport;
                var at=new Vector2(60.5f,120.5f);
                var team=game.StageCheck(1,role,at);
                var p=team.Leader;
                var gun=team.Vehicle.Gun;
                var target=game.StageCheck(-1,Role.Line,at+Vector2.right*36).Leader;
                var armor=game.StageCheck(-1,Role.Tank,at+Vector2.down*20).Leader;
                Require(p.DirectWeapon(target.Team.Vehicle) && !p.DirectWeapon(armor.Team.Vehicle) &&
                    p.DirectWeapon(VehicleLibrary.For("Hauler")),role+" confused soft and hard targets");
                p.Acquire(target,game.Ticks);
                p.Track(game.Map,game.Ticks,game);
                var lay=new Motion(p,1,game.Ticks);
                Require(lay.Aiming && lay.GunSlope<0,role+" roof gun did not depress toward the infantry");
                int stock=team.Reserve;
                p.PersonalFeed.Loaded=2;
                for (int i=0;i<2;i++)
                {
                    int ammo=p.Ammo;
                    var shot=game.StageShot(p,target);
                    Require(p.Ammo==ammo-1,"Missing machine gun ammunition");
                    Require(shot.Weapon==Weapon.MountedGun && shot.Travelling && shot.Charge==null &&
                        shot.Muzzle.y>team.Vehicle.Plates.Hull.max.y && shot.ArmorDamage==0,
                        $"{faction} {role} launched an explosive or buried round at {shot.Muzzle}");
                    int ms=60000/gun.Rpm;
                    if (i==0) Require(p.NextRound==game.Ticks+ms/50 && shot.OffsetMs==0,"Wrong burst spacing");
                    else Require(shot.OffsetMs==ms%50 && new Shot(shot,shot.Impact).OffsetMs==shot.OffsetMs &&
                        new Shot(shot).OffsetMs==shot.OffsetMs,"Lost firing time in a partial report");
                }
                int resume=p.NextRound;
                Require(team.Reserve==stock && p.Burst==0 && !p.Ready(resume-1) &&
                    resume>=game.Ticks+Magazine.Size(role,true).swap,"Belt change consumed freight or skipped the pause");
                p.AdvanceReload(resume);
                Require(p.Ready(resume) && p.PersonalFeed.Loaded>0,"Gun failed to feed after changing belts");
                var low=p.Position.World(.08f);
                game.Blast(new Grenade(low,low,-1,game.Ticks-Grenade.Life),null);
                Require(p.Injuries==(role==Role.AFV ? 0 : 1),$"{faction} {role} low burst did {p.Injuries}");
                if (!team.Armored)
                {
                    Require(!p.Mobile,"open pickup survived the low burst");
                    game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:faction));
                    p=game.StageCheck(1,role,at).Leader;
                    game.Tick();
                }
                var high=p.Position.World(1.5f);
                game.Blast(new Grenade(high,high,-1,game.Ticks-Grenade.Life),null);
                Require(p.Injuries==1 && p.Mobile==p.Team.Armored,"Cab unreasonably protected by the blast floor");
            }
        }

        // With nobody reported the crew of a standing vehicle leaves the gun where it is.
        static void RestingTurret()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var tank=game.StageCheck(1,Role.Tank,new Vector2(60.5f,120.5f)).Leader;
            game.AdvanceTicks(40*Production.TicksPerSecond);
            var laid=tank.TurretFacing;
            for (int i=0;i<120*Production.TicksPerSecond;i++)
            {
                game.Tick();
                Require(Vector2.Angle(laid,tank.TurretFacing)<1,$"the parked turret swung {Vector2.Angle(laid,tank.TurretFacing):F0} degrees for nothing");
            }
        }

        static void Turrets()
        {
            var flat=CheckTerrain.Flat();
            foreach (var role in new[]{Role.Tank,Role.IFV,Role.AFV,Role.Warden})
            {
                var faction=Owner(Profile.Roster[(int)role]);
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,alderFaction:faction));
                foreach (var squad in game.Teams(1)) squad.HoldFire=true;
                var at=new Vector2(60.5f,120.5f);
                var unit=game.StageCheck(1,role,at).Leader;
                unit.Facing=Vector2.right;
                // Its gun covers the rear, a little off the line. Finding somebody outside its sector takes longer (Laws.SweepChance).
                unit.TurretFacing=unit.PreviousTurret=Person.Rotate(Vector2.left,20);
                bool mg=unit.Team.Stats.MountedGun;
                var rear=game.StageCheck(-1,mg ? Role.Line : Role.Tank,at-Vector2.right*36);
                var near=game.StageCheck(-1,mg ? Role.Tank : Role.Line,at+Vector2.down*16);
                // A tank that is hit hides in its own smoke. This one has none left.
                if (rear.Vehicle is { } hull) rear.Leader.Crew.SmokeSpent=hull.SmokeBanks;
                foreach (var p in rear.People.Concat(near.People)) Silence(p);
                bool turned=false,moved=false;
                Person last=null;
                int without=0;
                // Room for a crew that steers a missile home first, or turns right about for a way round known fire.
                for (int i=0;i<300;i++)
                {
                    // Control reload timing only; TankGun checks the real cadence.
                    if (i==100) Require(unit.Accept(game.Map,at+Vector2.up*32,1),role+" route failed");
                    unit.NextRound=i<100 || turned && unit.Velocity.sqrMagnitude<1 ? int.MaxValue : 0;
                    var facing=unit.Facing;
                    game.Tick();
                    // The gun is without a target only for a moment, once the man it was laid on is down.
                    if (unit.Target!=null) (last,without)=(unit.Target,0);
                    else if (last?.Health is Condition.Unable or Condition.Dead) without++;
                    if (i>=12) Require(last?.Team==rear && (unit.Target!=null || without is >0 and <=10),
                        $"{role} dropped the rear target for a closer {near.Role}, {without} ticks without one, tick {i}, on {(last==null ? "nobody" : last.Team.Role.ToString())}");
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
            var (team,group)=game.Stage(1,game.Company.LightTransport,game.Map.Yard);
            team.NextReport=1000;
            team.Leader.Wound(false,game.Ticks);
            Require(!group.Damaged && group.Hull==team.Durability && team.NextReport==game.Ticks+1,
                "damage skipped radio delay or failed to request a report");
            Require(game.AdvanceUntil(80,()=>group.Damaged) && group.Ready && group.Hull==team.Durability-1 && group.Wounded==0,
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
            Require(!roads.MayStep(CheckTerrain.Truck(outside).Driver,outside,-run.Direction,
                parked.Position,-run.Direction),"moving driver entered stopped delivery");
            parked.Position=game.Map.Opposite;
            run.Advance(game);
            Require(!run.Blocked,"departing truck stayed blocked after clearance");

            // A base that is lost gets no truck. Taken back, it gets one.
            game=new Skirmish(Vale.Load());
            var waiting=new Site { Type=Works.ForwardBase,Position=game.Company.Yard+Vector2.right*70,
                Name="Pending base",Lost=true,Capture=1 };
            game.Sites.Add(waiting);
            Require(Skirmish.BaseReach(waiting)==50 && Skirmish.BaseReach(game.Sites[0])==60,
                "pending truck changed construction reach");
            game.AdvanceTicks(20);
            Require(waiting.Truck==null,"lost site was given a truck");
            waiting.Capture=0;
            waiting.Lost=false;
            game.OwnTruck(waiting);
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
            vehicle.Wound(false,game.Ticks,team.Durability);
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
            var wrecked=new List<Person>();
            void WreckAt(Vector2 point)
            {
                // Keep the next friendly truck's ID and spawn heading fixed across the salvage.
                var hull=game.StageCheck(-1,Role.Hauler,point).Leader;
                hull.Position=hull.Previous=point;
                hull.Wound(false,game.Ticks);
                wrecked.Add(hull);
            }
            var recruit=new Production(f,f.Sites[0]) { Role=Role.Hauler };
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
            for (int i=0;i<10*60*Production.TicksPerSecond;i++) game.AdvancePoseClock();
            Require(!game.FindBay(f,Role.Hauler,out var other) || other!=bay,"wreck released the bay by the clock");
            Require(!game.TryExit(f,recruit,out _) || recruit.Start(0)!=gate,"recruits spawned through a wreck");
            foreach (var hull in wrecked) hull.Scrapped=true;
            Require(game.FindBay(f,Role.Hauler,out var reopened) && reopened==bay,"salvaged wreck kept the bay");
            Require(game.TryExit(f,recruit,out _) && recruit.Start(0)==gate,"salvaged wreck kept the recruit gate");
            incoming.Advance(game);
            Require(!incoming.Blocked && incoming.UnloadLeft==held-1,"convoy clock did not resume with the road");
            Require(incoming.TripTick(0)==frozen && incoming.TripTick(1)==frozen+1,
                "delivery jumped when the road reopened");
            for (int i=0;i<due && incoming.Deliveries==0;i++) incoming.Advance(game);
            Require(incoming.Deliveries==1 && incoming.Position==spur.Position,"freight failed to resume after salvage");
        }

        static void UnloadingBay()
        {
            // The bay facing home is reachable only through the far end of a
            // long yard. There are other bays just outside its two side walls.
            var game=new Skirmish(CheckTerrain.OpenRoad());
            // The search counter is map-wide. Keep the opposing commander's orders out of it.
            game.StageEncounter(0);
            var map=game.Map;
            var site=new Vector2(201.5f,40.5f);
            var from=new Vector2(152.5f,52.5f);
            var door=site-Vector2.right*9.5f;
            var wall=site-Vector2.right*12;
            for (int y=-3;y<=3;++y) map.Routes.Block(wall+Vector2.up*y,.51f,Travel.Wheel);
            for (int x=1;x<=30;++x)
            for (int sign=-1;sign<=1;sign+=2)
                map.Routes.Block(wall+new Vector2(x,sign*3),.51f,Travel.Wheel);
            Require(map.Routes.Reachable(from,door,Travel.Wheel) &&
                !map.Routes.OpenSegment(from,door,Travel.Wheel),"detour fixture needs a reachable, indirect bay");
            var (truck,place)=game.Carry(site,from,"Long yard");
            int searches=map.Routes.Searches;
            Require(game.Wait(()=>truck.Team.Supply?.Stage==SupplyStage.Delivering && truck.Walking,4),"no accessible unloading bay");
            Require(map.Routes.Searches-searches<=4 && truck.RouteLeft<45,
                $"needless {truck.RouteLeft:F1} m unloading detour or {map.Routes.Searches-searches} searches");
            Require(game.Wait(()=>truck.Brought(place),90),$"never unloaded: {truck.Trip()}");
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
            game.AdvanceTicks(due-10);
            stop.Arrival(game,game.Own,.5f);
            var pose=stop.Pose;
            Require(stop.Handling && !stop.Received && game.Inbound.Deliveries==0 &&
                pose.BackAcross>pose.FrontAcross && pose.Weight is >0 and <1 && pose.Raise==1,
                "scheduled freight did not cross the gate in stages");
            var reentry=new FieldView.FreightStop();
            reentry.Arrival(game,game.Own,.5f);
            stop.Arrival(game,game.Own,.5f);
            Require(reentry.Pose.BackAcross==pose.BackAcross && stop.Pose.FrontAcross==pose.FrontAcross,
                "re-entry or pause advanced a skid");
            game.Sites[0].Lost=true;
            float stopped=game.Inbound.UnloadProgress(1);
            game.Tick();
            Require(game.Inbound.UnloadProgress(0)==stopped && game.Inbound.UnloadProgress(.75f)==stopped,
                "offline handover advanced between frames");
            reentry.Arrival(game,game.Own,.5f);
            Require(!reentry.Handling && !reentry.Received,"offline yard still unloading");
            game.Sites[0].Lost=false;
            var bay=stop.Bay;
            game.AdvanceTicks(10);
            stop.Arrival(game,game.Own,0);
            Require(stop.Received && !stop.Handling && stop.Pose.Weight==0 && game.Inbound.Deliveries==1,
                "yard handover missed the delivery tick");
            game.AdvanceTicks(40);
            stop.Arrival(game,game.Own,0);
            Require(stop.Received && stop.Pose.Raise==0 && stop.Pose.Roll>0 && stop.Bay==bay &&
                game.Inbound.Position!=bay,"received freight followed the departing truck");
            game.AdvanceTicks(80);
            stop.Arrival(game,game.Own,0);
            Require(!stop.Handling && !stop.Received,"old shipment replayed after leaving the yard");
        }

        // A truck that has emptied its load at a depot near its base is sent back for the next one while the crew still finishes.
        // The cart rolls away with what it received, and none comes until the truck really loads.
        static void CartOnce()
        {
            var game=new Skirmish(Vale.Load(District.RedSalt),new MatchRules(BattleMode.Conquest));
            var own=game.Company;
            own.Sites[0].Ammo=720;
            var plot=game.FindSite(own,Works.Depot,own.Yard+new Vector2(50,8),0,4);
            Require(plot.HasValue,"no plot for a depot near the base");
            var job=new Assignment { Type=Works.Depot, Side=own.Side, Start=plot.Value, End=plot.Value };
            game.Map.ClearGrowth(job,game.Ticks);
            game.Complete(job);
            var depot=own.Sites[^1];
            Require(game.AdvanceUntil(800,()=>depot.Truck!=null),"depot never got a truck");
            var truck=depot.Truck;
            var stop=new FieldView.FreightStop();
            int unloaded=0, shown=5*Production.TicksPerSecond;
            for (int i=0;i<180*Production.TicksPerSecond && (unloaded==0 || game.Ticks<unloaded+shown);i++)
            {
                game.Tick();
                stop.Serve(new Motion(truck.Leader,0,game.Ticks,forView:true,friendly:true),truck,game.Ticks);
                if (truck.Reserve>0 || depot.Ammo==0) continue;
                if (unloaded==0 && stop.Received) unloaded=game.Ticks;
                Require(unloaded==0 || stop.Received && !stop.Handling,$"the cart lost its load {game.Ticks-unloaded} ticks after it took it");
            }
            var end=stop.Bay+stop.RollDirection*stop.Pose.Roll;
            Require(stop.Pose.Roll>1 && Mathf.Abs(Vector2.Dot(end-stop.Bay,stop.Aft))<.01f &&
                Mathf.Abs(Vector2.Dot(end-depot.SupplyPoint,stop.RollDirection))>=Mathf.Abs(Vector2.Dot(stop.Bay-depot.SupplyPoint,stop.RollDirection)),
                $"the cart rolled {stop.Pose.Roll:F2} m towards {stop.RollDirection}, into the depot behind it");
            Require(unloaded>0,$"the cart at the depot never took the load: {truck.Leader.Trip()}");
        }

        static void FreightLoss()
        {
            // Same open road as RoadChecks, away from either side's starting units.
            var game=new Skirmish(CheckTerrain.OpenRoad());
            var (hauler,site)=game.Carry(new Vector2(225,40.5f),new Vector2(152.5f,52.5f),"Freight check");
            var truck=hauler.Team;
            var stop=new FieldView.FreightStop();
            bool pickup=false,unload=false;
            void Until(Func<bool> phase,string what)
            {
                for (int i=0;i<240*Production.TicksPerSecond && !phase();i++)
                {
                    game.Tick();
                    truck=site.Truck ?? truck;
                    stop.Serve(new Motion(truck.Leader,.5f,game.Ticks,forView:true,friendly:true),truck,game.Ticks+.5f);
                    if (!stop.Handling || stop.Pose.Weight is <=0 or >=1) continue;
                    pickup|=truck.Supply.Loading && truck.Reserve>0;
                    unload|=truck.Supply.Stage==SupplyStage.Unloading && truck.Reserve>0 && site.Ammo>0 && !stop.Received;
                }
                Require(phase(),$"expected {what}: {truck.Leader.Trip()}");
            }
            void Loss()
            {
                var point=truck.Position.World(0);
                game.Blast(new Grenade(point,point,-1,game.Ticks-Grenade.Life),null);
            }

            Until(()=>site.Ammo>0,"a first stack at the base");
            Require(stop.Handling && !stop.Received && truck.Reserve>0 && truck.Reserve+site.Ammo==Skirmish.Load && truck.Leader.DamageTick==-1,"stores lost on the ramp");
            int landed=site.Ammo, tick=game.Ticks;
            var lost=truck;
            float supplies=game.Company.Supplies;
            int arrived=game.Inbound.Deliveries;
            truck.Leader.Wound(false,game.Ticks,99);
            game.Tick();
            Loss();
            stop.Serve(new Motion(lost.Leader,.5f,game.Ticks,forView:true,friendly:true),lost,game.Ticks+.5f);
            Require(!stop.Handling && !stop.Received,"destroyed load reached the lift");
            var hull=lost.Leader;
            Require(lost.Wiped && hull.DamageTick==tick && lost.Reserve==0 && !hull.Walking && hull.Velocity==Vector2.zero &&
                game.Map.Routes.Traffic.Contains(hull.Driver) && hull.Driver.Wreck && !hull.Driver.Moving,"lost truck missing from traffic or still moving");
            Require(game.AdvanceUntil(20,()=>site.Truck==null) && !site.Linked,"a base kept its dead truck");
            int gone=game.Ticks;
            for (;game.Ticks<gone+Skirmish.TruckReplacement-1;) game.Tick();
            Require(site.Truck==null && site.Ammo==landed && game.Company.Supplies-supplies<=(game.Inbound.Deliveries-arrived)*game.Company.NextSupplies,
                "early replacement or a phantom delivery");
            game.Sites[0].Ammo=480;
            game.OwnTruck(site);
            truck=site.Truck;
            Require(truck!=lost && truck.Leader.DamageTick==-1 && truck.Reserve==0 && !site.Linked &&
                (truck.Position-game.Company.Yard).magnitude<Skirmish.BaseReach(game.Sites[0]),"replacement did not start at the yard");
            Until(()=>truck.Reserve>0 && truck.Supply.Stage==SupplyStage.Delivering,"a loaded replacement");
            Require(pickup && site.Ammo==landed,"missing pickup");
            int load=truck.Reserve;
            Until(()=>truck.Reserve==0,"an empty truck");
            Require(unload && site.Linked && site.Ammo==landed+load,"missing partial unload or incorrect delivery credit");
            int stock=site.Ammo;
            truck.Leader.Wound(false,game.Ticks,99);
            game.AdvanceTicks(20);
            Require(!site.Linked && site.Ammo==stock,"return trip loss reverted a delivery or kept service active");
        }
    }
}
