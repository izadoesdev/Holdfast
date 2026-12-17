#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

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
                output.Dispose();
                Destroy(pixels);
            }
        }

        // Check the visible vehicle against the manifest the simulation actually pays.
        static IEnumerator FreeTownsChecks(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            field.Act(Action.District,(int)District.Frostmill);
            // Leave the other seat idle so the route and payout checks can span several minutes.
            field.Restart(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.FreeTowns));
            field.Act(Action.Pause);
            var game=field.Game;
            var town=game.Towns[0];
            game.StageCheck(1,Role.Line,town.Center);
            var bus=game.StageCheck(1,Profile.FieldBus,town.Center+Vector2.right*6);
            field.Rig.Frame(town.Center,17);
            yield return null;
            field.Act(Action.Support);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(hud.HasPanelControl(Action.Buy,Profile.FieldBus.OrderId) ? null : "No district bus in Support");
            Save(lens,target,"FreeSupport",inspect:pixels=>
            {
                // The active Support button has a bright underline on a dark plate.
                // A valid hitbox and a completed camera can still produce only scenery.
                var center=hud.ControlCenter(Action.Support);
                int y=Mathf.FloorToInt(center.y-15*hud.Scale);
                for (int dx=-10;dx<=10;dx+=10)
                {
                    int x=Mathf.FloorToInt(center.x+dx*hud.Scale);
                    var line=pixels.GetPixel(x,y);
                    var plate=pixels.GetPixel(x,y+4);
                    Require(line.r>line.b && line.r>plate.r+.4f ? null : "Support underline missing from the captured HUD");
                }
            });
            field.Act(Action.Back);
            var canvas=hud.canvas;
            var services=new[]{DistrictAid.Bus,DistrictAid.Passenger,DistrictAid.Logger,DistrictAid.Freight};
            DistrictAid Book(int ticket)
            {
                var service=services[ticket-1];
                Require(field.Order(new BattleOrder(Request.BookAid,value:service.Id){Ticket=ticket}).Error);
                return service;
            }
            static Transform Vehicle(string model)
            {
                var vehicle=GameObject.Find("Free"+model);
                Require(vehicle ? null : "No rendered "+model);
                var body=vehicle.transform;
                return body.parent && body.parent.name==body.name ? body.parent : body;
            }
            var aid=Book(1);
            for (int delivery=1;delivery<=services.Length;delivery++)
            {
                string key=aid.Model;
                int limit=game.Ticks+Production.TicksPerSecond*60;
                void AdvanceTo(int tick)
                {
                    while (game.Ticks<tick && game.Winner==0) game.Tick();
                    Require(game.Ticks==tick ? null : "Battle ended before "+key);
                }
                while (game.Inbound.UnloadLeft>1 && game.Ticks<limit) AdvanceTo(game.Ticks+1);
                Require(game.Company.AidInTransit==aid && game.Inbound.UnloadLeft==1 ? null : "Missing arrival "+key);
                yield return null;
                var body=Vehicle(key);
                field.Act(Action.Aid);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(hud.AidSelection==aid && hud.HasPanelControl(Action.LocateAid,0) ? null : "Cannot locate "+key);
                if (aid.Route==AidRoute.Road)
                {
                    var train=aid==DistrictAid.Bus ? DistrictAid.Passenger : DistrictAid.Freight;
                    Require(hud.HasPanelControl(Action.AidSelect,train.Id) ? null : "No rail option for "+key);
                    field.Act(Action.AidSelect,train.Id);
                    Require(hud.AidSelection==train && game.Company.BookedAid==null &&
                        game.Company.AidInTransit==aid ? null : "Rail preview changed the delivery");
                }
                field.Act(Action.LocateAid);
                yield return null;
                var screen=lens.WorldToViewportPoint(body.position);
                Require(screen.x>0 && screen.x<.8f && screen.y>0 && screen.y<1 ? null : key+" outside view "+screen);
                if (delivery==2) Save(lens,target,"FreeArrival");
                field.Act(Action.Back);
                canvas.enabled=false;
                yield return null;
                Photo(lens,target,"Free"+key,body);
                var engine=aid.Route==AidRoute.Rail ? Vehicle("Shunter") : null;
                if (engine) Photo(lens,target,"Free"+key+"Pair",body,engine);
                canvas.enabled=true;
                int people=game.Personnel, expected=game.Company.NextRecruits;
                float supplies=game.Supplies+game.Company.DeliveryStores+aid.Stores;
                AdvanceTo(game.Ticks+1);
                Require(game.Inbound.Deliveries==delivery && game.Personnel==people+expected &&
                    game.Supplies==supplies ? null : key+" paid the wrong load");
                var next=delivery<services.Length ? Book(delivery+1) : null;
                int departed=game.Ticks+DeliverySchedule.TravelTicks+1;
                AdvanceTo(game.Ticks+DeliverySchedule.TravelTicks/2);
                yield return null;
                Require(body && game.Company.AidInTransit==aid && game.Company.BookedAid==next ?
                    null : key+" replaced during return");
                AdvanceTo(departed);
                yield return null;
                yield return null;
                Require(!body && !engine && game.Company.AidInTransit==null && game.Company.BookedAid==next ?
                    null : key+" left the wrong vehicle or booking after departure");
                aid=next;
                if (delivery==1)
                {
                    field.Rig.Frame(bus.Position,13);
                    yield return null;
                    Save(lens,target,"FreeVolunteers");
                    field.Act(Action.Chart);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Save(lens,target,"FreeBell");
                    Require(hud.HasPanelControl(Action.RingAndKeep,0) ? null : "Branik failed to cover the flag");
                    field.Act(Action.RingAndKeep,0);
                    Require(town.Called && town.Income==1 ? null : "Volunteers surrendered a staffed flag");
                    field.Act(Action.Back);
                }
            }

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
            var models=Profile.SharedOrders.Where(unit=>unit.Human!=fleet).ToArray();
            Require(models.Length==(fleet ? 8 : 10) ? null : "Update the model replay for the changed roster");
            Require(fleet || models.Any(m=>m.Family==Role.Medic && !Profile.Retired(m.Family))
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
                float size=fleet ? (models[first].Family==Role.Mole ? 5.6f : 4.2f) : 3.15f;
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
                    var heading=role is Role.Ambulance or Role.Workshop or Role.Hauler or Role.IFV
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

        // Fit just the photograph, leaving the replay camera unchanged.
        static void Photo(Camera lens,RenderTexture target,string name,params Transform[] subjects)
        {
            var camera=lens.transform;
            var home=camera.position;
            float size=lens.orthographicSize;
            var min=Vector2.positiveInfinity;
            var max=Vector2.negativeInfinity;
            Mesh baked=null;
            try
            {
                foreach (var subject in subjects)
                foreach (var r in subject.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || r.forceRenderingOff || (lens.cullingMask & (1<<r.gameObject.layer))==0) continue;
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
                        foreach (var vertex in baked.vertices) Include(vertex);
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

        static bool Drawn(Transform body,Camera lens)
        {
            var planes=GeometryUtility.CalculateFrustumPlanes(lens);
            return body.GetComponentsInChildren<Renderer>().Any(r=>r.enabled && !r.forceRenderingOff &&
                (lens.cullingMask & (1<<r.gameObject.layer))!=0 && r.bounds.size.sqrMagnitude>.01f &&
                GeometryUtility.TestPlanesAABB(planes,r.bounds));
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
                Debug.Log($"STILL {label}: {Drift:F5} m, {Degrees:F3} degrees");
                Require(Drift<=distance && Degrees<=angle ? null : $"{label}: drift {Drift:F5} m, {Degrees:F3} degrees");
            }
        }
    }
}
#endif
