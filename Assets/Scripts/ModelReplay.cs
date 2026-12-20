#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Pool;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // Opt-in 30 fps clips of the actual rendered replay. Use a steady
        // subject frame, not a changing tight crop of each animation pose.
        sealed class DetailFilm : IDisposable
        {
            readonly Camera camera;
            readonly RenderTexture buffer;
            readonly Texture2D pixels;
            readonly FileStream output;
            System.Collections.Generic.List<float> stereo;
            int samples;

            public static DetailFilm Open(Camera lens,RenderTexture target,string name) =>
                Flag("-capture-detail") ? new DetailFilm(lens,target,name) : null;

            DetailFilm(Camera lens,RenderTexture target,string name)
            {
                camera=lens;
                buffer=target;
                string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Footage"));
                Directory.CreateDirectory(folder);
                output=File.Create(Path.Combine(folder,name+".mjpeg"));
                pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            }

            public void Write()
            {
                Capture(camera,buffer,pixels);
                var jpg=pixels.EncodeToJPG(92);
                output.Write(jpg,0,jpg.Length);
            }

            // An end-of-frame re-render would lose the one-frame instanced scenery.
            public void Still(string name) => SavePixels(pixels,name);

            public void StartSound()
            {
                if (AudioSettings.speakerMode==AudioSpeakerMode.Stereo && AudioRenderer.Start())
                    stereo=new System.Collections.Generic.List<float>();
            }

            public void Frame(Vector3 center,float size)
            {
                if (samples++%2!=0) return;
                var view=camera.transform;
                var home=view.position;
                float span=camera.orthographicSize;
                try
                {
                    view.position=home+Vector3.ProjectOnPlane(center-home,view.forward);
                    camera.orthographicSize=size;
                    Write();
                }
                finally
                {
                    camera.orthographicSize=span;
                    view.position=home;
                }
            }

            public WaitForEndOfFrame Record(bool everyFrame=false)
            {
                Require(pendingFilm==null ? null : "Previous film frame missed LateUpdate");
                // Audio follows the source frames, including frames skipped for 60 to 30 fps.
                if (stereo!=null) CaptureAudioFrame(stereo,2);
                if (everyFrame || samples++%2==0) pendingFilm=this;
                return posed;
            }

            public static IEnumerator Observe(FieldGame field,RenderTexture target,string name,Person follow=null)
            {
                using var film=Open(field.Rig.Lens,target,name);
                if (film==null) yield break;
                for (int i=0;i<60*4;i++)
                {
                    if (follow!=null) field.Rig.Center(follow.Position);
                    yield return null;
                    yield return film.Record();
                }
            }

            public void Dispose()
            {
                var path=output.Name;
                if (stereo!=null) AudioRenderer.Stop();
                output.Dispose();
                Destroy(pixels);
                if (stereo!=null) Wave(Path.ChangeExtension(path,".wav"),stereo,AudioSettings.outputSampleRate,2);
            }
        }

        // Check the visible vehicle against the manifest the simulation actually pays.
        static IEnumerator FreeTownsChecks(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            field.Restart(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.FreeTowns));
            field.Act(Action.Pause);
            var game=field.Game;
            Require(game.Map.Layout.Id==District.RedSalt ? null : "Free Towns replay did not start on Red Salt");
            game.CheckOpeningRoster();
            var town=game.Towns[0];
            // Keep the bus in the junction, with volunteers on two separate streets.
            game.StageCheck(1,Role.Line,Vector2.MoveTowards(town.Center,town.BlockCenter(2),6));
            game.StageCheck(1,Role.Line,town.BlockCenter(0),"Reed");
            var bus=game.StageCheck(1,Profile.FieldBus,town.Center+Vector2.right*6);
            field.Rig.Frame(town.Center,17);
            yield return null;
            field.Act(Action.Support);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(hud.HasPanelControl(Action.Buy,Profile.FieldBus.OrderId) && hud.HasPanelControl(Action.AirView,0) &&
                !hud.HasPanelControl(Action.Fleet,(int)Role.Hauler) ? null : "Wrong Free Towns support choices");
            Save(lens,target,"FreeSupport",inspect:pixels=>
            {
                // Sample beside the glyphs to verify the selected tile in the rendered frame.
                var support=hud.ControlCenter(Action.Tab,FieldHud.SupportTab);
                var vehicles=hud.ControlCenter(Action.Tab,3);
                foreach (float side in new[]{-1f,1f})
                {
                    float offset=(support.x-vehicles.x)*.44f*side;
                    var active=pixels.GetPixel((int)(support.x+offset),(int)support.y);
                    var idle=pixels.GetPixel((int)(vehicles.x+offset),(int)vehicles.y);
                    Require(active.r>active.b && active.r>idle.r+.4f ? null : "Support highlight missing from the captured HUD");
                }
            });
            field.Act(Action.Back);
            int before=game.Company.Personnel;
            float supplies=game.Company.Supplies;
            int first=DeliverySchedule.First*Production.TicksPerSecond;
            while (game.Ticks<first-1 && game.Winner==0) game.Tick();
            Require(game.Inbound.UnloadLeft==1 && game.Company.Personnel==before ? null : "Early or missing convoy");
            field.Rig.Frame(game.Inbound.Position,17);
            yield return null;
            Save(lens,target,"FreeArrival");
            game.Tick();
            Require(game.Inbound.Deliveries==1 && game.Company.Personnel==before+DeliverySchedule.FirstRecruits &&
                game.Company.Supplies==supplies+DeliverySchedule.Stores ? null : "Incorrect opening load");
            field.Act(Action.Support);
            yield return null;
            yield return PressKey(UnityEngine.InputSystem.Key.Digit3);
            var order=game.Company.Queue.Single();
            Require(order.Stats==Profile.FieldBus && !order.Fleet && game.Company.Reserved==1 ?
                null : "Support 3 did not reserve the command bus");
            field.Act(Action.CancelProduction,order.Ticket);
            Require(game.Company.Reserved==0 && game.Company.Personnel==before+DeliverySchedule.FirstRecruits &&
                game.Company.Supplies==supplies+DeliverySchedule.Stores ? null : "Command bus refund changed the opening load");
            field.Act(Action.Back);
            while (game.Ticks<(Town.Seconds+1)*Production.TicksPerSecond && game.Winner==0) game.Tick();
            Require(town.Held(1)==2 && town.Scoring==1 && game.CompanyScore==1 &&
                game.Company.NextRecruits==DeliverySchedule.Recruits ? null :
                $"Volunteers held {town.Held(1)} blocks, score {game.CompanyScore}, next recruits {game.Company.NextRecruits}");
            field.Rig.Frame(bus.Position,13);
            yield return null;
            Save(lens,target,"FreeVolunteers");

            // A volunteer fills the second slot in a Town guard section. The
            // replacement arrives at the base before the desk learns their name.
            var guard=game.StageCheck(1,Role.Guard,game.Company.Yard+new Vector2(10,-7));
            var group=game.OwnGroups[guard.Id];
            var volunteer=guard.People[1];
            field.Rig.Frame(volunteer.Position,7);
            field.Act(Action.Group,guard.Id);
            field.Act(Action.ToggleUnit);
            field.Act(Action.Inspect,1);
            yield return null;
            Require(field.Following && field.SelectedPerson==1 && group.Stats.Member(1).Family==Role.Line
                ? null : "Could not follow the volunteer in the Town guard");
            Save(lens,target,"FreeVolunteerCard");

            volunteer.ResolveInjury(game.Map,true,0);
            var medic=game.StageCheck(1,Role.Medic,volunteer.Position).Leader;
            medic.Assist(game.Map,volunteer,volunteer.Position,game.Ticks);
            int deadline=game.Ticks+Skirmish.ReplacementTicks+20*Production.TicksPerSecond;
            while (guard.People[1]==volunteer && game.Ticks<deadline && game.Winner==0) game.Tick();
            yield return null;
            Require(guard.People[1]!=volunteer ? null : $"No replacement at the base, recovered={volunteer.Recovered}");
            Require(group.Reports[1].Key==volunteer.Key && !field.Following && field.SelectedPerson==1
                ? null : "Lost the member card before the replacement report");
            // Deliver the new roll call between the last painted portrait and input, as on a guest.
            Canvas.ForceUpdateCanvases();
            var portrait=hud.ControlCenter(Action.Person,1);
            int issued=group.Issued;
            Require(hud.Hit(portrait,out _)==(Action.Person,1) ? null : "Missing casualty portrait");
            while (group.Reports[1].Key==volunteer.Key && game.Ticks<deadline && game.Winner==0) game.Tick();
            Require(group.Reports[1].Key==guard.People[1].Key ? null : "Replacement never reported in");
            Require(hud.Hit(portrait,out var label).action==Action.Block && !label
                ? null : "Cached casualty portrait targeted its replacement or exposed the field");
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            Point(mouse,portrait,left:true);
            Point(mouse,portrait);
            yield return PressKey(UnityEngine.InputSystem.Key.I);
            Canvas.ForceUpdateCanvases();
            Require(field.First==group && field.SelectedPerson<0 && !field.Following && !field.Rig.Gliding &&
                group.Issued==issued && hud.HasPanelControl(Action.Person,1)
                ? null : "Stale input moved the camera, issued an order or followed the replacement");
            field.Rig.Center(group.Reports[1].Position);
            yield return Click(mouse,hud.ControlCenter(Action.Person,1),sameFrame:true);
            Require(field.SelectedPerson==1 && !field.Following ? null : "Could not inspect the new volunteer");
            Save(lens,target,"FreeReplacementCard");
        }

        // Stage through the normal roster and presentation path. Only the clock
        // and actor inputs are scripted; no substitute meshes or animation calls.
        static IEnumerator ModelChecks(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,bool fleet,bool rival)
        {
            var center=field.Game.OpenField(field.Rig.Right);
            field.Rig.Inspect(center,true);
            for (int i=0;i<90;i++) yield return null;
            field.enabled=false;
            hud.canvas.enabled=false;
            field.Rig.Center(center);
            var cameraHome=lens.transform.position;
            bool packless=false;
            var models=Profile.SharedOrders.Where(unit=>unit.Human!=fleet && !Profile.Retired(unit.Family) &&
                Profile.Rig(unit.Family)==unit.Family).ToArray();
            Require(models.Length>0 ? null : "No active models for the replay");
            Require(fleet || models.Any(m=>m.Family==Role.Medic)
                ? null : "Missing active medic for the carry replay");
            var axis=field.Rig.Right;
            var facing=(axis-field.Rig.North*.48f).normalized;
            int batch=fleet ? 1 : 3;
            float phase=field.Phase;
            void Display(int frame,System.Action afterTick)
            {
                // Pause only on the last sample of a tick.
                if (frame<0)
                {
                    field.View.Display(lens,0,phase,1,field.Picture,field.OpenRoofs);
                    return;
                }
                if (frame%3==0) field.Game.AdvancePoseClock();
                afterTick?.Invoke();
                const float dt=Skirmish.Step/3;
                phase+=dt;
                field.View.Display(lens,dt,phase,(frame%3+1f)/3,field.Picture,field.OpenRoofs);
            }
            var meshes=new System.Collections.Generic.HashSet<Mesh>();
            for (int first=0;first<models.Length;first+=batch)
            {
                int count=Math.Min(batch,models.Length-first);
                var actors=new Person[count];
                var bodies=new Transform[count];
                float size=fleet ? 4.2f : 3.15f;
                if (!fleet && first>0)
                {
                    // Move left by a full plot so every earlier injury and parked
                    // squad stays to the right. Keep the close view on open turf.
                    int reach=Mathf.CeilToInt(size*lens.aspect);
                    center=field.Game.OpenField(axis,q=>{
                        if (Vector2.Dot(center-q,axis)<2*Skirmish.OpenFieldRadius) return false;
                        for (int z=-reach;z<=reach;z++)
                        for (int x=-reach;x<=reach;x++)
                        {
                            var at=q+new Vector2(x,z);
                            if (field.Game.Map.OnRoad(at) || field.Game.Map.Sheltered(at)) return false;
                        }
                        return true;
                    },district:true);
                    field.Rig.Center(center);
                    cameraHome=lens.transform.position;
                }
                var parking=center+axis*(2*Skirmish.OpenFieldRadius);
                lens.orthographicSize=size;
                lens.transform.position=cameraHome+Vector3.up*(fleet ? 1.2f : .8f);
                for (int i=0;i<count;i++)
                {
                    var model=models[first+i];
                    var role=model.Family;
                    var team=field.Game.StageCheck(1,model,center,"Photo"+model.Model);
                    foreach (var person in team.People)
                        person.Previous=person.Position=parking;
                    var p=actors[i]=team.People[0];
                    var heading=role is Role.Ambulance or Role.Hauler or Role.IFV
                        ? (axis+field.Rig.North*.85f).normalized : facing;
                    p.Previous=p.Position=center+axis*((i-(count-1)*.5f)*2.35f)-heading*(fleet ? 1.2f : 1.15f);
                    p.Facing=p.PreviousFacing=heading;
                    if (role==Role.Hauler) team.Reserve=team.Stats.Cargo;
                    p.Duty=Duty.Waiting;
                }
                // Bind even the off-camera members before checking their kit.
                // The same poses and sight lines exercise either livery.
                field.View.SyncGroups(rival ? -1 : 1);
                for (int i=0;i<3;i++)
                {
                    Display(i,null);
                    yield return null;
                }
                for (int i=0;i<count;i++)
                {
                    var role=models[first+i].Model;
                    var instance=GameObject.Find($"Photo{role} 1");
                    var asset=Resources.Load<GameObject>("Field/Models/"+(rival ? models[first+i].RivalModel : role));
                    Require(instance && asset ? null : $"{role}: missing model or staged instance");
                    var body=bodies[i]=instance.transform;
                    Mesh MainMesh(GameObject model) => fleet
                        ? model.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh)
                            .Where(m=>m).OrderByDescending(m=>m.vertexCount).FirstOrDefault()
                        : model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r=>!HandProp(r)).Select(r=>r.sharedMesh)
                            .Where(m=>m).OrderByDescending(m=>m.vertexCount).FirstOrDefault();
                    var mesh=MainMesh(instance);
                    Require(mesh && mesh.vertexCount>0 && mesh==MainMesh(asset) && meshes.Add(mesh)
                        ? null : $"{role}: missing, duplicate or substituted mesh");
                    foreach (var part in body.GetComponentsInChildren<Renderer>())
                        Require(part.sharedMaterials.All(m=>m && m.shader && m.shader.isSupported)
                            ? null : $"{role}: invalid material on {part.name}");
                    Debug.Log($"MODEL {role}: {mesh.name}, {mesh.vertexCount} vertices");
                }
                if (fleet) yield return VehicleCheck(field,lens,target,actors[0],bodies[0],rival,Display);
                else
                {
                    foreach (var actor in actors)
                    foreach (var member in actor.Team.People)
                    {
                        field.View.Wardrobe(member,rival);
                        packless|=member.Slot!=0 && member.Kit.Load==FieldLoad.NoPack &&
                            new FieldView.Individual(member.Key).Pack!=0;
                    }
                    yield return UnitCheck(field,lens,target,actors,bodies,rival,i=>Display(i,null));
                }
                foreach (var p in actors) p.Previous=p.Position=parking;
            }
            Require(fleet || packless ? null : "No packless squadmate with a non-default bag exercised");
            Debug.Log($"MODELS verified {meshes.Count} distinct {(fleet ? "vehicles" : "human roles")}");
        }

        static bool VisiblePart(Renderer part,Camera lens) => part.enabled && !part.forceRenderingOff &&
            (lens.cullingMask & (1<<part.gameObject.layer))!=0;

        // Fit just the photograph, leaving the replay camera unchanged.
        static void Photo(Camera lens,RenderTexture target,string name,params Transform[] subjects)
        {
            var camera=lens.transform;
            var home=camera.position;
            float size=lens.orthographicSize;
            var min=Vector2.positiveInfinity;
            var max=Vector2.negativeInfinity;
            using var parts=ListPool<Renderer>.Get(out var renderers);
            using var points=ListPool<Vector3>.Get(out var vertices);
            Mesh baked=null;
            try
            {
                foreach (var subject in subjects)
                {
                    subject.GetComponentsInChildren(false,renderers);
                    foreach (var r in renderers)
                        if (VisiblePart(r,lens)) FramePart(r);
                }
                void FramePart(Renderer r)
                {
                    var local=camera.worldToLocalMatrix*r.transform.localToWorldMatrix;
                    void Include(Vector3 vertex)
                    {
                        Vector2 point=local.MultiplyPoint3x4(vertex);
                        min=Vector2.Min(min,point);
                        max=Vector2.Max(max,point);
                    }
                    if (r is SkinnedMeshRenderer skin)
                    {
                        // The imported bounds cover every animation, not this pose.
                        baked ??= new Mesh();
                        skin.BakeMesh(baked);
                        baked.GetVertices(vertices);
                        foreach (var vertex in vertices) Include(vertex);
                    }
                    else if (r is MeshRenderer)
                    {
                        var box=r.localBounds;
                        for (int k=0;k<8;k++)
                            Include(new Vector3((k&1)==0 ? box.min.x : box.max.x,
                                (k&2)==0 ? box.min.y : box.max.y,(k&4)==0 ? box.min.z : box.max.z));
                    }
                }
                var span=max-min;
                Require(span.x>.05f && span.y>.05f ? null : $"{name}: no mesh to frame");
                var center=(max+min)*.5f;
                camera.position=home+camera.right*center.x+camera.up*center.y;
                lens.orthographicSize=.57f*Mathf.Max(span.y,span.x/lens.aspect);
                Save(lens,target,name);
            }
            finally
            {
                camera.position=home;
                lens.orthographicSize=size;
                if (baked) Destroy(baked);
            }
        }

        static readonly Plane[] replayPlanes=new Plane[6];
        static bool Drawn(Transform body,Camera lens)
        {
            GeometryUtility.CalculateFrustumPlanes(lens,replayPlanes);
            using var parts=ListPool<Renderer>.Get(out var renderers);
            body.GetComponentsInChildren(false,renderers);
            foreach (var r in renderers)
            {
                if (!VisiblePart(r,lens)) continue;
                var bounds=r.bounds;
                if (bounds.size.sqrMagnitude>.01f && GeometryUtility.TestPlanesAABB(replayPlanes,bounds)) return true;
            }
            return false;
        }

        static void MoveSample(Person p,float speed,Duty duty)
        {
            p.Previous=p.Position;
            p.Velocity=p.Facing*speed;
            p.Position+=p.Velocity*Skirmish.Step;
            p.Duty=duty;
        }

        // Compare against a fixed sample, not just the previous frame: slow
        // settling, spinning in place and cumulative drift must all be visible.
        sealed class StillPose
        {
            readonly Transform[] parts;
            readonly Vector3[] positions;
            readonly Quaternion[] rotations;
            public float Drift,Degrees;
            public StillPose(Transform[] parts)
            {
                this.parts=parts;
                positions=parts.Select(t=>t.position).ToArray();
                rotations=parts.Select(t=>t.rotation).ToArray();
            }

            public void Sample()
            {
                for (int i=0;i<parts.Length;i++)
                {
                    Drift=Mathf.Max(Drift,Vector3.Distance(positions[i],parts[i].position));
                    Degrees=Mathf.Max(Degrees,Quaternion.Angle(rotations[i],parts[i].rotation));
                }
            }

            public void Check(string label,float distance,float angle)
            {
                string measured=$"{Drift:F6} m, {Degrees:F6} degrees";
                Debug.Log($"STILL {label}: {measured}");
                Require(Drift<=distance && Degrees<=angle ? null :
                    $"{label}: drift {measured} (limits {distance:F6} m, {angle:F6} degrees)");
            }
        }
    }
}
#endif
