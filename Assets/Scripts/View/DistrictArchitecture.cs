using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // What the walls of a house are built of. Finish draws them, Light is what they send back into the room, Broken the
    // dust and grit they come down in, Sound a hit on them, Echo how much of a noise they keep out and throw back.
    internal static class WallStuff
    {
        static readonly Color pale=new(1,.94f,.82f), wood=new(.86f,.62f,.39f);

        internal static (Finish Finish,Color Light,(Color dust,Color grit) Broken,string Sound,(float loss,float bounce) Echo) Of(Structure house) => house?.Walling switch
        {
            "plaster" or "Farm" => (Finish.Plaster,pale,FieldEffects.Plaster,"Chip",(.62f,.19f)),
            "cream" => (Finish.Cream,pale,FieldEffects.Plaster,"Chip",(.62f,.19f)),
            "brick" when house.City!=null => (Finish.Brick,new(1,.89f,.73f),FieldEffects.Buff,"Brick",(.69f,.21f)), // Iraqi brick is buff.
            "brick" or "Barn" => (Finish.Brick,new(.94f,.56f,.43f),FieldEffects.Brick,"Brick",(.69f,.21f)),
            "timber" or "Mill" => (Finish.Timber,wood,FieldEffects.Timber,"Timber",(.46f,.11f)),
            "log" => (Finish.Log,wood,FieldEffects.Timber,"Timber",(.46f,.11f)),
            "cargo" or "Hangar" => (Finish.Cargo,new(.61f,.72f,.76f),FieldEffects.Concrete,"Plate",(.53f,.25f)),
            "crete" => (Finish.Crete,pale,FieldEffects.Concrete,"Chip",(.74f,.12f)),
            _ => (Finish.Plaster,pale,FieldEffects.Plaster,"Chip",(.74f,.12f)) // Field works.
        };
    }

    public sealed partial class FieldView
    {
        static bool UsesBazaar(Structure house) => house!=null && (house.Desert || house.Plan?.family=="bazaar");
        static (int columns,int rows) DistrictGrid(Structure house) => UsesBazaar(house) ? (8,4) : (6,5);

        static readonly System.Type[] meshParts={typeof(MeshFilter),typeof(MeshRenderer)};
        internal static MeshRenderer AttachMesh(Transform parent,Mesh mesh,Material paint,string name=null)
        {
            var part=new GameObject(name ?? mesh.name,meshParts);
            part.transform.SetParent(parent,false);
            part.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=paint;
            return renderer;
        }

        // The original renderers stay in place for cuts, support tests and the moving door.
        internal sealed class DistantHouse
        {
            internal readonly MeshRenderer Body;
            readonly MeshRenderer roof, walls, frontage;
            readonly MeshFilter bodyFilter, roofFilter, frontFilter;
            readonly Mesh[] shells, covers, fronts;
            readonly List<Renderer> originals=new();
            static readonly int House=Shader.PropertyToID("_House");
            static readonly MaterialPropertyBlock properties=new();
            int shown;

            // An instanced property keeps the lot's own light while Unity groups copies
            // of the same mesh and paint. A plain renderer would enter the SRP batcher.
            static void Mark(MeshRenderer part,uint value)
            {
                properties.SetFloat(House,System.BitConverter.Int32BitsToSingle((int)value));
                part.SetPropertyBlock(properties);
            }

            internal void Lights(uint lamps,bool tower)
            {
                Mark(Body,Scenery|lamps);
                if (tower && roof) Mark(roof,Scenery|lamps);
            }

            internal DistantHouse(FieldView view,Building b,GameObject model)
            {
                var parts=model.GetComponentsInChildren<MeshFilter>(true);
                MeshFilter Part(string name) => System.Array.Find(parts,p=>p.name==name);
                Mesh[] Levels(string name) => new[]{Part(name+"_LOD1").sharedMesh,
                    Part(name+"_LOD2").sharedMesh,(Part(name+"_LOD3") ?? Part(name+"_LOD2")).sharedMesh};
                string shell=b.Whole.name;
                shells=Levels(shell);
                foreach (var part in b.Shells)
                {
                    if (part==b.Whole || part.name==shell+"_Detail") originals.Add(part);
                    if (!part.name.EndsWith("_Facade")) continue;
                    originals.Add(part);
                    fronts=Levels(part.name);
                    frontage=AttachMesh(b.Body,fronts[0],part.sharedMaterial);
                    frontFilter=frontage.GetComponent<MeshFilter>();
                    Mark(frontage,Scenery);
                    frontage.enabled=false;
                }
                if (b.Glass) originals.Add(b.Glass);
                if (b.UpperGlass) originals.Add(b.UpperGlass);
                if (b.UpperDetail) originals.Add(b.UpperDetail);
                var print=Part(shell+"_Walls");
                walls=AttachMesh(b.Body,print.sharedMesh,print.GetComponent<MeshRenderer>().sharedMaterial);
                Mark(walls,Scenery|1u);
                Body=AttachMesh(b.Body,shells[0],b.Paint);
                bodyFilter=Body.GetComponent<MeshFilter>();
                Body.enabled=walls.enabled=false;
                // A replacement terrace has its own deck. Its original pitch stays off.
                if (!Part(b.Roof.name+"_LOD1")) return;
                originals.Add(b.Roof);
                covers=Levels(b.Roof.name);
                roof=AttachMesh(b.Body,covers[0],b.Roof.sharedMaterial);
                roofFilter=roof.GetComponent<MeshFilter>();
                if (RidgeOf(b) is int type)
                    for (int i=0;i<covers.Length;i++)
                    {
                        roofFilter.sharedMesh=covers[i];
                        covers[i]=view.WithRidge(b,roofFilter,type);
                    }
                Mark(roof,Scenery);
                roof.enabled=false;
            }

            internal void Cast(ShadowCastingMode mode)
            {
                Body.shadowCastingMode=walls.shadowCastingMode=mode;
                if (roof) roof.shadowCastingMode=mode;
                if (frontage) frontage.shadowCastingMode=mode;
            }

            internal void Draw(Building b,float pixel,Vector3 eye,bool parallel,HashSet<int> open)
            {
                var s=b.Data;
                float metres=parallel ? pixel : pixel*Mathf.Sqrt(b.RoomBounds.SqrDistance(eye));
                int next=!b.Untouched || s.Integrity<1 || s.FractureCount!=0 || s.Burnt>0 || s.Fire!=null ||
                    s.Fortification!=0 || open.Contains(s.Id) ? 0 : (int)CityPicture.Level(metres);
                if (shown==next) return;
                shown=next;
                foreach (var part in originals) part.forceRenderingOff=next!=0;
                Body.enabled=next!=0;
                if (roof) roof.enabled=next!=0;
                if (frontage) frontage.enabled=next!=0;
                walls.enabled=next>=2;
                if (next==0) return;
                bodyFilter.sharedMesh=shells[next-1];
                if (roof) roofFilter.sharedMesh=covers[next-1];
                if (frontage) frontFilter.sharedMesh=fronts[next-1];
            }
        }

        // Physical state is public: anyone can see sandbags or a broken roof.
        // Roofs fade for the buildings the player is looking into.
        internal sealed class HousePictures : List<Building>
        {
            // All instances of one model share the same inspection meshes.
            public readonly Dictionary<Mesh,Mesh> LowWalls=new();
            // Standalone models and city houses that have ever left their block, in ID order.
            public readonly List<Building> Live=new();
            readonly Dictionary<Vector2Int,PlotHouses> plots=new();
            readonly List<Building> round=new();
            float widest,tallest;
            int altered;
            Vector2 pointer;
            internal bool DaylightReady;

            static Vector2Int Plot(Vector2 at) => Vector2Int.FloorToInt(at/64);

            sealed class PlotHouses : List<Building>
            {
                internal Bounds Bounds;
                internal bool Rooms;
                internal int Torn;
            }

            // Keep the picture's inbox separate from the batch being painted. A hit, a repair
            // and a change of floor before the next frame still need just one visit.
            List<Building> pending=new();
            internal List<Building> Updated=new();
            internal void Schedule(Building b)
            {
                if (b.Queued) return;
                b.Queued=true;
                pending.Add(b);
            }

            void Changed(Structure s) => Schedule(this[s.Id]);

            int picture;
            internal void BeginUpdates()
            {
                ++picture;
                (Updated,pending)=(pending,Updated);
                pending.Clear();
                foreach (var b in Updated) b.Queued=false;
            }

            internal readonly HashSet<Building> WaitingRubble=new();
            readonly List<Building> rooms=new();
            Matrix4x4 clip;
            bool nearLast, moved=true;
            int lastLight, surveyRevision;
            float lux, awake;
            int turns;

            void Rooms(FieldView v,Camera camera,bool near)
            {
                var matrix=camera.projectionMatrix*camera.worldToCameraMatrix;
                bool crossing=near!=nearLast;
                if (crossing)
                {
                    nearLast=near;
                    foreach (var b in Live)
                        if (b.Data.City==null && !b.Data.CrewWork) Schedule(b);
                }
                if (crossing || moved || !clip.Equals(matrix))
                {
                    moved=false;
                    clip=matrix;
                    GeometryUtility.CalculateFrustumPlanes(camera,v.roomPlanes);
                    foreach (var b in WaitingRubble)
                        if (FieldEffects.Frames(camera,b.Body.position,b.Data.Height,b.Data.Radius)) Schedule(b);
                    rooms.Clear();
                    foreach (var plot in plots.Values)
                    {
                        if (!plot.Rooms || !near && plot.Torn==0 || !GeometryUtility.TestPlanesAABB(v.roomPlanes,plot.Bounds)) continue;
                        foreach (var b in plot)
                        {
                            if (b.Data.City!=null || !b.Data.CanAdapt || !GeometryUtility.TestPlanesAABB(v.roomPlanes,b.RoomBounds)) continue;
                            if (near || b.TornRoof.Count!=0) rooms.Add(b);
                        }
                    }
                    turns=LightTurns;
                }
                if (rooms.Count==0 && !near) return;
                v.RoomDaylight();
                float light=Landscape.Lux, home=Shader.GetGlobalFloat("_Awake");
                if (v.lightVersion!=lastLight || light!=lux || home!=awake)
                {
                    (lastLight,lux,awake)=(v.lightVersion,light,home);
                    turns=LightTurns;
                }
                bool survey=surveyRevision!=v.roomSurvey;
                surveyRevision=v.roomSurvey;
                if (turns==0 && !survey) return;
                if (turns>0) --turns;
                Frame.Each((v,camera),rooms.Count,static (x,i) =>
                {
                    var b=x.v.buildings.rooms[i];
                    if (!b.Queued && b.Data.CanAdapt && (b.LightSurvey!=x.v.roomSurvey || b.LightVersion<0 || x.v.LightDue(b)))
                        x.v.LightRooms(b,x.camera);
                },static (x,i) => Frame.Of(x.v.buildings.rooms[i].Data));
            }

            static int First(Building a,Building b) => a.Background!=b.Background ?
                (a.Background ? 1 : -1) : a.Distance.CompareTo(b.Distance);

            public void Enter(Building b)
            {
                Add(b);
                widest=Mathf.Max(widest,b.Data.Half.magnitude);
                tallest=Mathf.Max(tallest,b.Data.Height);
                var plot=Plot(b.Data.Center);
                if (!plots.TryGetValue(plot,out var here)) plots.Add(plot,here=new());
                here.Add(b);
                b.Data.PictureChanged+=Changed;
                if (b.Data.City==null)
                {
                    Wake(b);
                    Schedule(b);
                }
            }

            void Wake(Building b)
            {
                if (b.Awake) return;
                b.Awake=true;
                int at=Live.Count;
                while (at>0 && Live[at-1].Data.Id>b.Data.Id) at--;
                Live.Insert(at,b);
            }

            void Replace(Building old,Building b)
            {
                b.Awake=true;
                this[b.Data.Id]=b;
                Live[Live.IndexOf(old)]=b;
                var here=plots[Plot(b.Data.Center)];
                here[here.IndexOf(old)]=b;
            }

            // Everything that may reach into this circle, and a little more. The list is used again by the next caller.
            public List<Building> Round(Vector2 at,float reach)
            {
                round.Clear();
                var far=Vector2.one*(reach+widest);
                Vector2Int low=Plot(at-far), high=Plot(at+far);
                for (int x=low.x;x<=high.x;x++)
                    for (int y=low.y;y<=high.y;y++)
                        if (plots.TryGetValue(new(x,y),out var here)) round.AddRange(here);
                return round;
            }

            // What stands round it and takes light from its windows. Read while the battle loads, so that nobody waits for it
            // when half the town comes into the picture at once.
            public void Overlook(Building b,Battlefield map)
            {
                if (b.Sky==null)
                {
                    var plot=plots[Plot(b.Data.Center)];
                    if (plot.Rooms) plot.Bounds.Encapsulate(b.RoomBounds);
                    else (plot.Bounds,plot.Rooms)=(b.RoomBounds,true);
                    moved=true;
                }
                b.Sky??=new WindowSky(Round(b.Data.Center,b.Data.Half.magnitude+WindowSky.Reach(tallest)),b);
                b.LightSurvey=map.SurveyRevision;
                if (b.Sky.Refresh(map,b.Data)) b.LightVersion=-1;
            }

            public void Draw(FieldView view,Camera camera,float dt,HashSet<int> open,bool survey,bool near)
            {
                const int Cleared=int.MinValue;
                DaylightReady=false;
                var look=Vector2.Perpendicular(camera.transform.right.Ground());
                var mouse=UnityEngine.InputSystem.Mouse.current;
                bool pointing=mouse!=null && mouse.position.ReadValue()!=pointer;
                if (pointing) pointer=mouse.position.ReadValue();
                long t = Timings.Now;
                while (Count < view.game.Structures.Count) view.RaiseNext();
                Timings.Lap(Timings.Part.Raising,t);
                for (var hit=view.game.Map.Altered;altered<hit.Count;altered++) Schedule(this[hit[altered].Id]);
                foreach (int id in open) if ((uint)id<(uint)Count) Schedule(this[id]);
                float pixel=CityPicture.Pixel(camera);
                var position=camera.transform.position;
                bool parallel=camera.orthographic;
                foreach (var b in Live) b.Distant?.Draw(b,pixel,position,parallel,open);
                Rooms(view,camera,near);
                BeginUpdates();
                view.laidOut=false;
                if (Updated.Count==0) { view.districtTick=view.game.Ticks; return; }

                // Half the 2 ms house allowance for work outside the picture. A visible
                // change or a running animation must finish in this picture regardless.
                long until=System.Diagnostics.Stopwatch.GetTimestamp()+System.Diagnostics.Stopwatch.Frequency/1000;
                var eye=camera.transform.position.Ground();
                foreach (var b in Updated)
                {
                    bool immediate=b.Animating || b.Shown==-1 || open.Contains(b.Data.Id) ||
                        b.Data.City!=null || b.Data.CrewWork || GeometryUtility.TestPlanesAABB(view.roomPlanes,b.RoomBounds);
                    b.Background=!immediate;
                    b.Distance=(b.Data.Center-eye).sqrMagnitude;
                }
                if (Updated.Count>1) Updated.Sort(First);
                Frame.Each((v:view,camera,dt,open,survey,near,look,pointing,until),Updated.Count,static (x,i) =>
                {
                    var (v,camera,dt,open,survey,near,look,pointing,until)=x;
                    var game=v.game;
                    var b=v.buildings.Updated[i];
                    if (i>0 && b.Background && System.Diagnostics.Stopwatch.GetTimestamp()>=until)
                    {
                        v.buildings.Schedule(b);
                        return;
                    }
                    var s = b.Data;
                    if (s.City!=null)
                    {
                        v.buildings.Wake(b);
                        bool lived=!s.Damaged && !s.Collapsed;
                        if (lived!=b.LitWindows) { b.LitWindows=lived; v.Switch(b); }
                        bool inspectingCity=!v.lowView && !s.Collapsed && open.Contains(s.Id);
                        v.buildings.Look(v,b,inspectingCity,survey ? null : camera,look,pointing,dt);
                        if (inspectingCity || b.Open>0 || b.FloorLock>=0 || v.city.NeedsShow(s)) v.buildings.Schedule(b);
                        return;
                    }
                    // It never went up.
                    if (!b.Body) return;
                    v.buildings.WaitingRubble.Remove(b);
                    if (s.Cleared)
                    {
                        if (b.Shown==Cleared) return;
                        b.Shown=Cleared;
                        v.land.ClearYard(s);
                        if (b.LitWindows) { b.LitWindows=false; v.Switch(b); }
                        if (b.Body.gameObject.activeSelf) b.Body.gameObject.SetActive(false);
                        if (b.Ruin && b.Ruin.gameObject.activeSelf) b.Ruin.gameObject.SetActive(false);
                        return;
                    }
                    if (b.OpenNest && s.Bunker)
                    {
                        // One try. The nest stays until the bunker stands.
                        b.OpenNest=false;
                        var bunker=new Building { Data=s };
                        v.Raise(bunker);
                        b.Clear();
                        b.Body.gameObject.SetActive(false);
                        Object.Destroy(b.Body.gameObject);
                        v.buildings.Replace(b,bunker);
                        v.buildings.Updated[i]=bunker;
                        b=bunker;
                    }
                    if (b.Station!=null)
                    {
                        if (s.Collapsed && !b.Ruin) b.Ruin=v.PlaceRuin(b);
                        v.Blacken(b);
                        b.Fractures(v);
                        return;
                    }
                    bool opened=!v.lowView && !s.Collapsed && open.Contains(s.Id);
                    v.Breaks(b,camera);
                    bool torn=b.TornRoof.Count>0;
                    b.Settle(near,v.kit,game.Map);
                    b.Fractures(v);
                    if (torn!=(b.TornRoof.Count>0))
                    {
                        v.buildings.plots[Plot(s.Center)].Torn+=torn ? -1 : 1;
                        v.buildings.moved=true;
                    }
                    near|=b.TornRoof.Count>0; // One looks into the room from above, however far away.
                    int state = s.Collapsed ? 99 : s.Stage*10 + s.Fortification;
                    bool changed=state!=b.Shown;
                    if (changed)
                    {
                        // Only a change in intact, unfortified glass changes the light on
                        // the ground. The other fracture stages and camera cuts do not.
                        bool lit=b.Glass && !s.Damaged && s.Fortification==0;
                        if (lit!=b.LitWindows) { b.LitWindows=lit; v.Switch(b); }
                        b.Shown = state;
                        bool broken = s.Damaged && !s.Collapsed;
                        foreach (var shell in b.Shells) Toggle(shell,!s.Collapsed && !(broken && b.ShellDamaged));
                        Toggle(b.ShellDamaged,broken);
                        // What lay outside before the fall still lies there. The rest comes down with the house.
                        if (b.Last.Cascade?.Heaping!=true) Toggle(b.Rubble,s.Collapsed ? b.Fallen : s.Stage>=1);
                        if (s.Collapsed && !b.Ruin)
                        {
                            b.LetRoomsGo();
                            if (b.Last.Walls==null && b.Last.Began>float.NegativeInfinity) v.effects.Collapse(s,game.Ticks);
                            b.Ruin=v.PlaceRuin(b);
                        }
                    }
                    bool opening=opened && b.Closed>0;
                    b.Closed=opened ? 0 : b.Closed+dt;
                    // The chosen floor outlasts a short look elsewhere.
                    if (b.Closed>8 || b.FloorLock==2 && !s.RoofAccess) b.FloorLock=-1;
                    // Figures report after the houses draw. Ignore a headcount from a skipped picture.
                    if (b.Counted!=v.buildings.picture-1) b.Upstairs=b.Downstairs=b.OnRoof=b.OnFlight=0;
                    b.ViewLevel=opened && s.TwoStorey ? v.buildings.FloorLevel(v.game,survey ? null : camera,b,pointing || opening,opening,dt) : s.RoofAccess ? 2 : 1;
                    bool lifted=opened && b.ViewLevel!=2;
                    float goal=b.ViewLevel==0 ? 1 : 0;
                    bool inspecting=lifted && s.CanAdapt;
                    b.Climb(v.roofFlights,v.roofFootings);
                    if (changed || b.Darkening || b.Inspecting!=inspecting || b.Open!=(lifted ? 1 : 0) || b.Cut!=goal)
                    {
                        var roof=b.StandingRoof;
                        b.Open = v.lowView ? 0 : Mathf.MoveTowards(b.Open,lifted ? 1 : 0,dt*5.5f);
                        b.Cut = v.lowView ? 0 : Mathf.MoveTowards(b.Cut,goal,dt*5.5f);
                        b.Inspect(inspecting);
                        v.Storeys(b,near);
                        bool intact=b.Roof == roof && b.Open < .98f;
                        Toggle(b.Roof,intact);
                        Toggle(b.RoofDetail,intact);
                        Toggle(b.RoofDamaged,b.RoofDamaged == roof && b.Open < .98f);
                        v.PaintRoof(b,roof);
                        if (intact) v.PaintRoof(b,b.RoofDetail);
                    }
                    else if (near!=b.Near && !s.Collapsed && b.Open<=.01f)
                    {
                        // A closed roof and its exterior don't change at the detail boundary.
                        if (near && b.LightVersion<0) v.Storeys(b,true);
                        else Interior(b,near,true);
                    }
                    b.Near=near;
                    v.SinkRooms(b);
                    v.Blacken(b);
                    if (b.Inspecting && !camera.orthographic)
                        look=(s.Center-camera.transform.position.Ground()).normalized;
                    v.StandWalls(b,look,dt);
                    v.StripWall(b,camera);
                    if (s.CanAdapt && !s.Collapsed && (near || b.Open>.01f)) v.LightRooms(b,camera);
                    b.Animating=opened || b.Open>0 || b.Cut>0 || b.FloorLock>=0 || b.Moving || v.Falling(s) ||
                        b.Last.Began is float start && v.Settled(start)<1;
                    if (b.Animating || s.Fire!=null || b.Closed==0 && !opened) v.buildings.Schedule(b);
                },static (x,i) => Frame.Of(x.v.buildings.Updated[i].Data),
                  static (x,i) => x.v.buildings.Schedule(x.v.buildings.Updated[i]));
                view.districtTick=view.game.Ticks;
            }

            // A house of the city stands in its block (CityPicture) until something happens to it.
            void Look(FieldView view,Building b,bool opened,Camera camera,Vector2 look,bool pointing,float dt)
            {
                var s=b.Data;
                bool hurt=s.Cleared || s.Collapsed || s.Stage>0 || s.FractureCount>0;
                if (!opened && !hurt && b.Open==0 && !view.city.Changed(s.Id)) return;
                bool opening=opened && b.Closed>0;
                b.Closed=opened ? 0 : b.Closed+dt;
                if (b.Closed>8 || b.FloorLock==s.Levels && !s.RoofAccess) b.FloorLock=-1;
                int top=s.RoofAccess ? s.Levels : s.Levels-1;
                b.ViewLevel=opened && top>0 ? FloorLevel(view.game,camera,b,pointing || opening,opening,dt) : opened ? 0 : top;
                bool lifted=opened && !(s.RoofAccess && b.ViewLevel==s.Levels);
                b.Open=view.lowView ? 0 : Mathf.MoveTowards(b.Open,lifted ? 1 : 0,dt*5.5f);
                b.Inspecting=lifted;
                b.Cut=lifted && b.ViewLevel==0 ? b.Open : 0;
                // Only a house that stood a moment ago can be seen falling.
                bool stood=s.Collapsed && b.Shown!=99 && view.game.Ticks-view.districtTick<20;
                b.Shown=s.Collapsed ? 99 : 0;
                if (view.city.Show(s,lifted ? b.ViewLevel : -1,look,dt,stood,view.game.Ticks+view.tickFraction) is { } fall)
                    view.effects.Breaking(s,fall.Began.Value,true,fall.Slabs);
            }

            public void Observe(FieldView view,in Motion pose)
            {
                if (pose.Building < 0 || pose.Building >= Count) return;
                var b=this[pose.Building];
                b.Entry?.Pass(pose);
                int opened=b.Opened;
                b.OpenWindow(pose.Post,view.wallVertices,view.paneIndices);
                if (opened!=b.Opened) Schedule(b);
                if (opened!=b.Opened && !b.LitWindows) view.windowsOf.Remove(b.Data.Id); // they hang anew when it is repaired
                view.lampsChanged|=opened!=b.Opened && b.LitWindows;
                if (b.Data.City!=null)
                {
                    b.Men??=new int[b.Data.Levels+1];
                    if (b.Counted!=Time.frameCount) System.Array.Clear(b.Men,0,b.Men.Length);
                    b.Counted=Time.frameCount;
                    ++b.Men[Mathf.Clamp(b.Data.LevelAt(pose.Storey),0,b.Data.Levels)];
                    return;
                }
                if (b.Counted!=picture) b.Upstairs=b.Downstairs=b.OnRoof=b.OnFlight=0;
                b.Counted=picture;
                if (OnFlight(pose.Storey)) ++b.OnFlight;
                if (pose.Storey>Structure.Upstairs+1.2f) ++b.OnRoof;
                else if (pose.Storey>1.2f) ++b.Upstairs;
                else ++b.Downstairs;
            }

            int FloorLevel(Skirmish game,Camera camera,Building b,bool pointing,bool opening,float dt)
            {
                if (b.FloorLock>=0) return b.FloorLock;
                var s = b.Data;
                // Whoever comes by air comes down on the roof, so it stays on under them, whatever the pointer rests on.
                // Once some are below it the house opens where most of them are.
                var (above,below)=s.RoofAccess ? game.Crowd(s) : default;
                if (above>0 && below==0)
                {
                    pointing=false;
                    b.Pointed=-1;
                }
                // A window sliding under a resting pointer has not been chosen.
                if (camera && pointing)
                {
                    float best = 26*26, floor = game.Map.Natural(s.Center)+s.Floor;
                    int hovered = -1;
                    for (int i = 0; i < s.Holders.Length; ++i)
                    {
                        if (!s.Available(i)) continue;
                        var at = camera.WorldToScreenPoint(s.Window(i).World(floor+s.Storey(i)+1.2f));
                        float d = ((Vector2)at-pointer).sqrMagnitude;
                        if (at.z > 0 && d < best) { best = d; hovered = i; }
                    }
                    b.Pointed=hovered;
                }
                if (camera && b.Pointed>=0)
                {
                    if (s.Available(b.Pointed)) return s.Level(b.Pointed);
                    // It was shot away under the resting pointer.
                    b.Pointed=-1;
                    opening=true;
                }
                opening|=b.ViewLevel==s.Levels && !s.RoofAccess;
                int level=above>below ? s.Levels : s.City!=null ? b.Fullest : s.RoofAccess && b.OnRoof>0 ? 2 : b.Downstairs>=b.Upstairs ? 0 : 1;
                // Men on the stairs count for one floor, then the other. Follow once they have gone.
                b.FloorWait=level==b.ViewLevel || opening ? 0 : b.FloorWait+dt;
                if (!opening && b.FloorWait<1.2f) return b.ViewLevel;
                b.FloorWait=0;
                return level;
            }

            public void Dispose()
            {
                foreach (var b in this)
                {
                    b.Data.PictureChanged-=Changed;
                    b.Inspect(false);
                    b.Clear();
                    b.First.Cascade?.Clear();
                    b.Last.Cascade?.Clear();
                    b.Sky=null;
                    if (b.Station!=null) Object.Destroy(b.Station.Mesh);
                    if (b.LowerPanes) Object.Destroy(b.LowerPanes);
                    if (b.UpperPanes) Object.Destroy(b.UpperPanes);
                }
            }
        }

        readonly Dictionary<(Mesh source,int variant),Mesh> districtMeshes=new();
        readonly CombineInstance[] roofParts=new CombineInstance[2];
        readonly Mesh[] roofFlights=new Mesh[2], roofFootings=new Mesh[2];
        Mesh gallery, ridge;

        // The FBX import mirrors model x. Keep collision in the original frame.
        static Rect RoofOpening
        {
            get
            {
                var well=Architecture.Stairwell;
                return Rect.MinMaxRect(-well.xMax,well.yMin,-well.xMin,well.yMax);
            }
        }

        void ClearDistrict()
        {
            foreach (var mesh in districtMeshes.Values) Object.Destroy(mesh);
            districtMeshes.Clear();
            floorPaint.Clear();
            foreach (var flight in roofFlights) if (flight) Object.Destroy(flight);
            foreach (var flight in roofFootings) if (flight) Object.Destroy(flight);
            if (gallery) Object.Destroy(gallery);
            if (ridge) Object.Destroy(ridge);
        }

        void DressDistrict(Building b)
        {
            var s=b.Data;
            float span=2*s.Half.magnitude;
            b.RoomBounds=new Bounds(b.Body.position+Vector3.up*(s.Height*.5f),new Vector3(span,s.Height,span));
            if (s.Model=="Hangar")
            {
                if (!gallery) gallery=HouseParts.Gallery(kit,s.Floor);
                b.Rooms=Attach(gallery,true);
            }
            if (s.Tower && b.RoofDamaged && s.Shell!=null) OpenFlats(b);
            if (!b.Roof) return;
            if (!s.HasTerrace)
            {
                if (RidgeOf(b) is not int type) return;
                // Keep the existing pitch, dormers and authored damaged roof.
                // Batch the extra silhouette into the intact roof's single draw.
                var filter=b.Roof.GetComponent<MeshFilter>();
                filter.sharedMesh=WithRidge(b,filter,type);
                return;
            }

            if (s.Shell==null) return;
            // The commercial roofs already have a matching deck and hatch.
            if (s.Plan==null)
            {
                b.Roof=Replace(b.Roof,Deck.Whole);
                b.RoofDamaged=Replace(b.RoofDamaged,Deck.Broken);
                OpenLanding(b);
            }
            int atlas=UsesBazaar(s) ? 1 : 0;
            if (!roofFlights[atlas])
            {
                roofFlights[atlas]=HouseParts.Flight(kit,s);
                roofFootings[atlas]=HouseParts.Flight(kit,s,cut:true);
            }
            b.RoofStairs=Attach(roofFlights[atlas],true);
            b.Storey.Add((b.RoofStairs,b.Paint,true));

            Renderer Replace(Renderer pitched,Deck part)
            {
                pitched.gameObject.SetActive(false);
                // Every gable style of this footprint uses the same deck.
                var key=(b.Ground.GetComponent<MeshFilter>().sharedMesh,part==Deck.Broken ? -s.Variant : s.Variant);
                if (!districtMeshes.TryGetValue(key,out var deck))
                    districtMeshes.Add(key,deck=HouseParts.Terrace(kit,s,part));
                return Attach(deck);
            }

            Renderer Attach(Mesh mesh,bool interior=false)
            {
                var renderer=AttachMesh(b.Body,mesh,b.Paint);
                if (interior)
                {
                    renderer.enabled=false;
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                return renderer;
            }
        }

        Mesh WithRidge(Building b,MeshFilter filter,int type)
        {
            var source=filter.sharedMesh;
            if (!districtMeshes.TryGetValue((source,type),out var roof))
            {
                ridge=HouseParts.Ridge(kit,b.Data,type==1,ridge);
                districtMeshes.Add((source,type),roof=Joined(b,filter,ridge));
            }
            return roof;
        }

        // Which extra silhouette a pitched roof carries: 0 a double stack, 1 a glazed ridge.
        static int? RidgeOf(Building b)
        {
            var s=b.Data;
            if (s.Variant==0 || s.HasTerrace || s.Desert) return null;
            int type=s.Variant%2;
            // The second barn style already has a full-length glazed ridge.
            return type==1 && s.Model=="Barn" && b.RoofStyle==1 ? null : type;
        }

        // One storey of a house whose inside is made to be looked into (Art/interior.py). Its outer
        // walls are cut low all round. Above the cut, each side is a piece of its own.
        static readonly (string suffix,Vector2 outward)[] roomSides={
            ("_Inside_Left",Vector2.left), ("_Inside_Right",Vector2.right),
            ("_Inside_Front",Vector2.down), ("_Inside_Back",Vector2.up)
        };
        internal sealed class Inside
        {
            public Renderer Floor, Wreck;
            public readonly Renderer[] Walls=new Renderer[roomSides.Length];
        }

        // Whatever of a storey takes the light of the room.
        struct RoomParts
        {
            readonly Renderer furniture;
            readonly Inside inside;
            int at;
            public RoomParts(Renderer furniture,Inside inside) => (this.furniture,this.inside,at)=(furniture,inside,-1);
            public RoomParts GetEnumerator() => this;
            public Renderer Current => at switch
            {
                0 => furniture, 1 => inside.Floor, 2 => inside.Wreck, _ => inside.Walls[at-3]
            };
            public bool MoveNext()
            {
                while (++at<3+inside.Walls.Length) if (Current) return true;
                return false;
            }
        }

        internal sealed partial class Building
        {
            public readonly Inside Lower=new(), Upper=new();
            public readonly (Vector2 facing,bool standing,float risen)[] Walls=new (Vector2,bool,float)[roomSides.Length];
            public bool HasInside, WallsShown, WallsInspected, WallsStale;

            public bool Fit(Renderer part,string name,bool upper)
            {
                var inside=upper ? Upper : Lower;
                int side=0;
                while (side<roomSides.Length && !name.EndsWith(roomSides[side].suffix)) side++;
                if (side<roomSides.Length)
                {
                    HasInside=true;
                    inside.Walls[side]=part;
                    Walls[side].facing=(Data.ToWorld(roomSides[side].outward)-Data.Center).normalized;
                }
                else if (name.EndsWith("_Floor")) inside.Floor=part;
                else if (name.EndsWith("_Wreck")) inside.Wreck=part;
                else return false;
                part.enabled=false;
                part.shadowCastingMode=ShadowCastingMode.Off;
                if (upper && side==roomSides.Length) Storey.Add((part,part.sharedMaterial,true));
                return true;
            }

            // The stairs to the roof end with the partitions of the open floor unless somebody is on them.
            public void Climb(Mesh[] whole,Mesh[] footing)
            {
                if (!RoofStairs) return;
                int atlas=UsesBazaar(Data) ? 1 : 0;
                flight??=RoofStairs.GetComponent<MeshFilter>();
                var mesh=Inspecting && OnFlight==0 ? footing[atlas] : whole[atlas];
                if (flight.sharedMesh!=mesh) flight.sharedMesh=mesh;
            }
            MeshFilter flight;
        }

        // The walls the camera sees from within stand at full height. Those it sees from outside stay
        // cut, so the room is open towards it from every side. Under a roof with a hole all of them stand.
        void StandWalls(Building b,Vector2 look,float dt)
        {
            const float up=.26f, down=.09f, seconds=.15f; // Sines of 15 and 5 degrees.
            bool torn=!b.Inspecting && b.StandingRoof && b.TornRoof.Exists(static hole => hole.Opened);
            if (!b.HasInside || !b.Inspecting && !torn && !b.WallsShown) return;
            bool opening=!b.WallsShown, moved=opening || b.WallsStale || b.Inspecting!=b.WallsInspected;
            b.WallsShown=b.Inspecting || b.Lowered || torn;
            b.WallsInspected=b.Inspecting;
            b.WallsStale=false;
            for (int side=0;side<b.Walls.Length;side++)
            {
                ref var wall=ref b.Walls[side];
                wall.standing=torn || Vector2.Dot(look,wall.facing)>(wall.standing && !opening ? down : up);
                float goal=wall.standing ? 1 : 0;
                float risen=opening ? goal : Mathf.MoveTowards(wall.risen,goal,dt/seconds);
                moved|=risen!=wall.risen;
                wall.risen=risen;
            }
            if (!moved) return;
            b.LightVersion=-1;
            var exposed=b.Data.Damaged ? Exposed(b) : null;
            for (int side=0;side<b.Walls.Length;side++)
            {
                float risen=b.Walls[side].risen;
                Show(b.Lower.Walls[side],b.Lowered || torn && !b.Data.TwoStorey ? risen : 0);
                Show(b.Upper.Walls[side],b.Inspecting || torn ? risen*(1-b.Cut) : 0);
            }

            void Show(Renderer wall,float amount)
            {
                Toggle(wall,amount>.02f);
                if (wall && wall.enabled) FadePart(wall,b.Paint,1-amount,exposed);
            }
        }

        // The ground storey is cut as soon as the upper one starts to go. Its whole outer wall stays drawn over the cut one
        // and thins out with the storey above, a centimetre nearer to the camera, so that the two never fight for a pixel.
        void StripWall(Building b,Camera camera)
        {
            if (!b.Lowered || b.Stripped>=.98f || b.StandingLower is not MeshRenderer { enabled:true } wall ||
                !wall.TryGetComponent<MeshFilter>(out var filter)) return;
            fade.SetColor("_BaseColor",new Color(1,1,1,1-b.Stripped));
            FadeMaps(fade,b.Paint);
            var draw=new RenderParams(faded) { camera=camera, matProps=fade, layer=wall.gameObject.layer, receiveShadows=true,
                rendererShaderUserValue=wall.GetShaderUserValue() };
            var place=Matrix4x4.Translate(-.01f*camera.transform.forward)*filter.transform.localToWorldMatrix;
            Graphics.RenderMesh(draw,b.StandingMesh(filter),0,place);
            draw.material=Veil;
            Graphics.RenderMesh(draw,b.StandingMesh(filter),0,place);
        }

        internal enum Deck { Whole,Broken,Lost } // Lost is what Whole has and Broken lacks.

        // The floorboards and exterior walls share a renderer. Only the low
        // inspection mesh can take the room probe without dimming the facade.
        readonly Stack<MaterialPropertyBlock> floorPaint=new();
        internal struct CutFloor
        {
            Renderer shell;
            LightProbeUsage original;
            MaterialPropertyBlock paint;
            Stack<MaterialPropertyBlock> pool;

            public Renderer Bind(Renderer part,Stack<MaterialPropertyBlock> unused)
            {
                if (shell || !part) return shell;
                shell=part;
                original=part.lightProbeUsage;
                if (part.HasPropertyBlock())
                {
                    pool=unused;
                    paint=pool.Count==0 ? new MaterialPropertyBlock() : pool.Pop();
                    part.GetPropertyBlock(paint);
                }
                return shell;
            }

            public void Restore()
            {
                if (shell)
                {
                    shell.lightProbeUsage=original;
                    shell.SetPropertyBlock(paint!=null && !paint.isEmpty ? paint : null);
                }
                if (paint!=null) pool.Push(paint);
                this=default;
            }
        }

        readonly Plane[] roomPlanes=new Plane[6];
        readonly MaterialPropertyBlock roomLight=new();
        readonly SphericalHarmonicsL2[] roomProbe=new SphericalHarmonicsL2[1];
        (Color sky,Color horizon,Color ground,Vector3 ray,Color sun,float night) daylight;
        int lightVersion,roomSurvey,lightTurn;
        float roomLevel; // how bright it is outside, as the camera takes it

        // The sun moves on in every picture, by a few thousandths of a degree. Each room follows it in its turn, or at once when it
        // has become this much brighter or darker outside: the eye tells one part in a hundred apart (Weber's law).
        const int LightTurns=16;
        const float LightStep=.01f;

        void RoomDaylight()
        {
            buildings.DaylightReady=true;
            ++lightTurn;
            roomSurvey=game.Map.SurveyRevision;
            var sun=RenderSettings.sun;
            var current=(RenderSettings.ambientSkyColor.linear,RenderSettings.ambientEquatorColor.linear,
                RenderSettings.ambientGroundColor.linear,Landscape.LightRay,
                sun ? sun.color.linear*sun.intensity : Color.black,1-Landscape.DaylightFactor);
            if (current==daylight) return;
            daylight=current;
            roomLevel=daylight.horizon.grayscale+daylight.sun.grayscale;
            ++lightVersion;
        }

        bool LightDue(Building b) => (b.Data.Id+lightTurn)%LightTurns==0 || Mathf.Abs(b.LitBy-roomLevel)>LightStep*b.LitBy;

        void LightRooms(Building b,Camera camera)
        {
            var s=b.Data;
            // Faded has no shadow pass. Keep the actual roof, walls and deck
            // between the sun and the people below throughout the crossfade.
            if (b.Open>.02f) Cast(b.StandingRoof);
            if (b.Lowered) Cast(b.StandingLower);
            if (b.Inspecting || b.Cut>.02f) Cast(b.StandingUpper);

            if (!buildings.DaylightReady) RoomDaylight();
            float shown=b.Lowered ? 1 : Mathf.Max(b.Open,b.Cut), fire=RoomFire(b,false)+RoomFire(b,true);
            bool lit=b.LitWindows && !b.Hushed;
            bool other=b.LitShown!=shown || b.Lit!=lit || Mathf.Abs(b.LitFire-fire)>.05f*Mathf.Max(b.LitFire,fire);
            bool due=LightDue(b);
            bool surveyChanged=b.Sky==null || b.LightSurvey!=roomSurvey;
            // Neighbour stages advance the survey. Shadow draws above still run every pass.
            if (!due && !other && !surveyChanged && b.LightVersion>=0) return;
            if (!GeometryUtility.TestPlanesAABB(roomPlanes,b.RoomBounds)) return;
            int lamps=(LampOn(b,false) ? 1 : 0)+(LampOn(b,true) ? 2 : 0);
            if (other || b.LitLamps!=lamps) (b.LitShown,b.Lit,b.LitFire,b.LitLamps,b.LightVersion)=(shown,lit,fire,lamps,-1);
            if (surveyChanged) buildings.Overlook(b,game.Map);
            if (b.LightVersion==lightVersion || !due && b.LightVersion>=0) return;
            var street=b.Sky;
            b.LightVersion=lightVersion;
            b.LitBy=roomLevel;
            roomProbe[0]=RoomLight(b,false,street,shown);
            foreach (var part in new RoomParts(b.Rooms,b.Lower)) Fill(part);
            if (b.Lowered) Fill(b.LowerFloor.Bind(b.StandingLower,floorPaint));
            if (!b.Data.TwoStorey) Fill(b.Strewn);
            if (!b.Data.TwoStorey || b.Cut>=.98f) return;
            roomProbe[0]=RoomLight(b,true,street,shown);
            foreach (var part in new RoomParts(b.Loft,b.Upper)) Fill(part);
            Fill(b.RoofStairs);
            Fill(b.Strewn);
            if (b.Inspecting) Fill(b.UpperFloor.Bind(b.StandingUpper,floorPaint));

            void Fill(Renderer part)
            {
                if (!part || !part.enabled) return;
                part.GetPropertyBlock(roomLight);
                roomLight.CopySHCoefficientArraysFrom(roomProbe);
                part.lightProbeUsage=LightProbeUsage.CustomProvided;
                part.SetPropertyBlock(roomLight);
            }

            void Cast(Renderer part)
            {
                if (!part || !part.TryGetComponent<MeshFilter>(out var filter)) return;
                var draw=new RenderParams(b.Paint) { camera=camera,shadowCastingMode=ShadowCastingMode.ShadowsOnly };
                Graphics.RenderMesh(draw,b.StandingMesh(filter),0,filter.transform.localToWorldMatrix);
            }
        }

        // The same street can cover a downstairs window but leave the loft
        // looking over the opposite roof. Use the district buildings alone,
        // so a hidden construction or a camera cut cannot change the light.
        internal sealed class WindowSky
        {
            readonly List<(Building building,int stage)> neighbours;
            readonly Vector3[] horizon;

            // Sixteen metres beyond each wall, and twice the height of a tower.
            internal static float Reach(float height) => Mathf.Max(16,2*height);

            public WindowSky(List<Building> district,Building room)
            {
                foreach (var other in district)
                {
                    var street=room.RoomBounds;
                    street.Expand(2*Reach(other.Data.Height));
                    if (other!=room && other.Data.CanAdapt && street.Intersects(other.RoomBounds))
                        (neighbours??=new()).Add((other,-1));
                }
                if (neighbours!=null) horizon=new Vector3[room.Data.Holders.Length];
            }

            public (float cover,float beam) Exposure(int window,Vector2 facing,Vector3 ray)
            {
                var toward=-ray.Ground();
                float beam=Mathf.Max(0,Vector2.Dot(toward,facing));
                if (horizon==null) return (0,beam);
                var edge=horizon[window];
                // Interpolate between the centre and the 45-degree side
                // sample as the sun moves past the edge of a roof.
                if (beam>0)
                {
                    float across=Vector2.Dot(toward,Vector2.Perpendicular(facing))/beam;
                    float ridge=Mathf.Lerp(edge.y,across<0 ? edge.x : edge.z,Mathf.Abs(across));
                    if (ridge>0) beam*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(ridge-.1f,ridge+.1f,-ray.y));
                }
                return ((edge.x+2*edge.y+edge.z)*.25f,beam);
            }

            // Whether the sun reaches this place over the roofs around.
            public bool Sunny(Battlefield map,Vector3 at,Vector3 ray)
            {
                if (neighbours==null) return true;
                foreach (var (other,_) in neighbours)
                {
                    var house=other.Data;
                    if (house.Collapsed) continue;
                    float ground=map.Natural(house.Center);
                    var start=house.ToLocal(at.Ground());
                    var way=house.ToLocal(house.Center-ray.Ground());
                    var walls=new Bounds(new Vector3(0,ground+.5f*house.WallHeight,0),new Vector3(2*house.Half.x,house.WallHeight,2*house.Half.y));
                    if (walls.IntersectRay(new Ray(new Vector3(start.x,at.y,start.y),new Vector3(way.x,-ray.y,way.y)))) return false;
                }
                return true;
            }

            public bool Refresh(Battlefield map,Structure room)
            {
                if (neighbours==null) return false;
                bool changed=false;
                for (int n=0;n<neighbours.Count;n++)
                {
                    var (other,stage)=neighbours[n];
                    if (stage==other.Data.Stage) continue;
                    neighbours[n]=(other,other.Data.Stage);
                    changed=true;
                }
                if (!changed) return false;

                // Cache the sine of the elevation at three bearings across
                // each pane. A gap between buildings still admits side light.
                System.Array.Clear(horizon,0,horizon.Length);
                float floor=map.Natural(room.Center)+room.Floor;
                foreach (var (other,_) in neighbours)
                {
                    var house=other.Data;
                    if (house.Collapsed) continue;
                    float height=house.WallHeight;
                    if (house.Damaged && !house.HasTerrace && !house.Tower)
                    {
                        float lintel=house.Floor+house.RoofLevel-house.Pitch+house.DoorHeight;
                        height=other.StandingRoof ? Mathf.Lerp(lintel,height,.5f) : lintel;
                    }
                    float top=map.Natural(house.Center)+height;
                    var footprint=new Bounds(Vector3.zero,house.Half.World(1)*2);
                    for (int i=0;i<horizon.Length;i++)
                    {
                        if (room.IsRoof(i)) continue;
                        float rise=top-(floor+room.Storey(i)+1.45f);
                        if (rise<=0) continue;
                        var start=house.ToLocal(room.Window(i)).World(0);
                        var forward=house.ToLocal(house.Center+room.Facing(i));
                        // ToLocal mirrors X, reversing the world-space perpendicular.
                        var side=-Vector2.Perpendicular(forward);
                        for (int j=0;j<3;j++)
                        {
                            var ray=new Ray(start,(forward+side*(j-1)).World(0));
                            if (!footprint.IntersectRay(ray,out float distance)) continue;
                            float elevation=rise/Mathf.Sqrt(rise*rise+distance*distance);
                            horizon[i][j]=Mathf.Max(horizon[i][j],elevation);
                        }
                    }
                }
                return true;
            }
        }

        SphericalHarmonicsL2 RoomProbe(Building b,bool upper,WindowSky street)
        {
            var s=b.Data;
            var (sky,horizon,ground,ray,sun,night)=daylight;
            bool top=upper || !s.TwoStorey;
            float overhead=OpenRoof(b,top);
            float transmission=1-.32f*s.Fortification;
            float deck=game.Map.Natural(s.Center)+s.Floor+(upper ? Structure.Upstairs : 0);
            var light=new SphericalHarmonicsL2();
            float windows=0;
            // The fixed floor plan supplies the apertures, never occupancy.
            // Weight the patch of sky by its solid angle and the rising ground
            // outside the sill. High galleries admit light above head height.
            for (int i=0;i<s.Holders.Length;i++)
            {
                if (s.Level(i)!=(upper ? 1 : 0)) continue;
                var window=s.Window(i);
                var facing=s.Facing(i);
                float rise=game.Map.Natural(window+facing*4)-deck;
                float area=transmission*Mathf.InverseLerp(3,-1,rise);
                if (!upper && s.Plan is { display: > 0 } plan && s.ToLocal(window).y < -s.Half.y)
                    area*=plan.display;
                float weight=area/(window-s.Center).sqrMagnitude;
                var (cover,beam)=street.Exposure(i,facing,ray);
                var direction=facing.World(.48f+(upper ? 0 : s.Storey(i))).normalized;
                var diffuse=Color.Lerp(sky*.62f,horizon*.24f,cover);
                light.AddDirectionalLight(direction,diffuse+sun*(.16f*beam),weight);
                windows+=weight*(1-.8f*cover);
            }
            for (int i=0;i<s.FractureCount;i++)
            {
                var hit=s.Fracture(i);
                if (!hit.Opened || !hit.Opening(s).Contains(hit.Point.Ground().World(deck-s.Foundation+1.38f))) continue;
                var normal=hit.Normal;
                light.AddDirectionalLight((s.ToWorld(normal)-s.Center).World(.36f).normalized,sky,.18f);
                windows+=.16f;
            }
            if (s.Damaged && !s.Tower)
            {
                var hit=BreakAtWall(s,out _);
                var gap=b.Body.TransformDirection(hit.normalized.World(.56f)).normalized;
                light.AddDirectionalLight(gap,sky,.26f);
            }
            float access=Mathf.Clamp01(windows+overhead+(s.Damaged ? .24f : 0));
            // Filter the return from the street through the wall finish.
            // As masonry falls away, more of the light comes from outside.
            var bounce=Color.Lerp(ground,sky,.08f);
            bounce*=Color.Lerp(WallStuff.Of(s).Light,Color.white,access*.45f+.15f*s.Stage);
            light.AddAmbientLight(horizon*(.22f+.33f*access)+bounce*(.24f+.32f*access));
            light.AddDirectionalLight(Vector3.down,bounce,.36f*access);
            light.AddDirectionalLight(Vector3.up,sky,.1f+.23f*windows+.64f*overhead);
            if (b.LitWindows)
                light.AddAmbientLight(new Color(.23f,.098f,.03f)*(night*night));
            return light;
        }

        // The added flight stacks over the first. Art/interior.py closes the
        // short end of the landing with a rail. Take just that rail out of each
        // furnishing once, before the cutaway and damage copies are prepared.
        void OpenLanding(Building b)
        {
            var filter=(b.Upper.Floor ? b.Upper.Floor : b.Loft).GetComponent<MeshFilter>();
            var source=filter.sharedMesh;
            if (!districtMeshes.TryGetValue((source,0),out var room))
            {
                var local=b.Body.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                var vertices=wallVertices;
                var triangles=paneIndices;
                source.GetVertices(vertices);
                source.GetTriangles(triangles,0);
                for (int part=1;part<source.subMeshCount;part++)
                {
                    source.GetTriangles(landingPart??=new(),part);
                    triangles.AddRange(landingPart);
                }
                float floor=b.Data.Floor+Structure.Upstairs;
                var well=RoofOpening;
                int kept=0;
                for (int i=0;i<triangles.Count;i+=3)
                {
                    var p=local.MultiplyPoint3x4((vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3);
                    if (p.x>well.xMin-.01f && p.x<well.xMax+.01f && p.z>well.yMax-.01f &&
                        p.z<well.yMax+.06f && p.y>=floor-.01f && p.y<floor+1) continue;
                    triangles[kept++]=triangles[i];
                    triangles[kept++]=triangles[i+1];
                    triangles[kept++]=triangles[i+2];
                }
                room=Object.Instantiate(source);
                room.lodCount=1;
                room.SetTriangles(triangles,0,kept,0,false);
                districtMeshes.Add((source,0),room);
            }
            filter.sharedMesh=room;
        }
        List<int> landingPart;

        // Subtract the six planes of Structure.WallBlocks. Keep the outside of
        // each plane, passing the remainder on to the next one. Centroid
        // culling would drop intact bays on triangles spanning the floor.
        internal sealed class WallCutter
        {
            const int Corners=12;
            readonly List<Vector3> points=new(), normals=new(), local=new();
            readonly List<Vector4> tangents=new();
            readonly List<Vector2> uv=new();
            readonly List<int> spared=new();
            readonly List<Bounds> blocks=new();
            enum Fate { Stays, Goes, Torn }
            readonly List<Fate> fates=new();
            List<int> faces=new(), kept=new();

            // Reads a part in the space of the house as it is drawn. One that sags is known by where its corners were before.
            internal bool Read(Mesh source,Matrix4x4 frame,Vector3[] upright=null)
            {
                if (!source || !source.isReadable || source.subMeshCount!=1) return false;
                if (upright==null) source.GetVertices(points);
                else { points.Clear(); points.AddRange(upright); }
                source.GetNormals(normals);
                source.GetTangents(tangents);
                source.GetUVs(0,uv);
                source.GetTriangles(faces,0);
                local.Clear();
                foreach (var v in points) local.Add(frame.MultiplyPoint3x4(v));
                return true;
            }

            // The covering around the holes in a roof, before anything is cut from it.
            internal void Survey(RoofSkin skin,List<RoofHole> holes,(int columns,int rows) grid)
            {
                const float reach=2.6f;
                skin.Clear();
                for (int j=0;j<faces.Count;j+=3)
                {
                    Vector3 a=local[faces[j]], b=local[faces[j+1]], c=local[faces[j+2]];
                    var min=Vector3.Min(a,Vector3.Min(b,c));
                    var max=Vector3.Max(a,Vector3.Max(b,c));
                    foreach (var hole in holes)
                    {
                        if (min.x>hole.At.x+reach || max.x<hole.At.x-reach || min.z>hole.At.z+reach || max.z<hole.At.z-reach) continue;
                        var at=(uv[faces[j]]+uv[faces[j+1]]+uv[faces[j+2]])/3;
                        skin.Add(a,b,c,(int)((1-at.y)*grid.rows)*grid.columns+(int)(at.x*grid.columns));
                        break;
                    }
                }
            }

            // Of the boxes from `through` on only faces that look up are cut.
            internal bool Cut(List<Bounds> holes,int through=int.MaxValue,Fittings standing=null,List<RoofHole> struck=null)
            {
                bool changed=Spare(holes,through,standing,struck);
                System.Span<int> polygon=stackalloc int[Corners];
                for (int w=0;w<holes.Count;w++)
                {
                    // A hole that ends with the wall takes the face of its end along.
                    var edge=new Vector3(.002f,0,.002f);
                    var lo=holes[w].min-edge;
                    var hi=holes[w].max+edge;
                    kept.Clear();
                    for (int j=0;j<faces.Count;j+=3)
                    {
                        int a=faces[j], b=faces[j+1], c=faces[j+2];
                        var min=Vector3.Min(local[a],Vector3.Min(local[b],local[c]));
                        var max=Vector3.Max(local[a],Vector3.Max(local[b],local[c]));
                        if (max.x<=lo.x || min.x>=hi.x || max.y<=lo.y || min.y>=hi.y || max.z<=lo.z || min.z>=hi.z ||
                            w>=through && Vector3.Cross(local[b]-local[a],local[c]-local[a]).normalized.y<.2f)
                        {
                            kept.Add(a); kept.Add(b); kept.Add(c);
                            continue;
                        }
                        changed=true;
                        polygon[0]=a; polygon[1]=b; polygon[2]=c;
                        int count=3;
                        for (int plane=0;plane<6 && count>=3;plane++)
                        {
                            int axis=plane/2, sign=(plane&1)==0 ? 1 : -1;
                            count=Slice(polygon,count,axis,sign,sign==1 ? lo[axis] : hi[axis]);
                        }
                    }
                    (faces,kept)=(kept,faces);
                }
                faces.AddRange(spared);
                return changed;
            }

            // Puts aside what no box comes near. What stands loose on a roof goes whole or not at all, unless it was itself struck.
            bool Spare(List<Bounds> holes,int through,Fittings standing,List<RoofHole> struck)
            {
                const int Together=6;
                blocks.Clear();
                for (int i=0;i<holes.Count;i++)
                {
                    if (i%Together==0) blocks.Add(holes[i]);
                    else { var block=blocks[^1]; block.Encapsulate(holes[i]); blocks[^1]=block; }
                }
                bool changed=false;
                fates.Clear();
                if (standing!=null)
                    foreach (var fitting in standing.Boxes)
                    {
                        var fate=Fate.Stays;
                        for (int i=0;i<holes.Count && i<through && fate==Fate.Stays;i++)
                            if (holes[i].Contains(fitting.center)) fate=Fate.Goes;
                        foreach (var hole in struck)
                        {
                            // A bomb that burst under it or beside its foot didn't burst on it.
                            const float Foot=.2f;
                            if (fitting.SqrDistance(hole.At+Vector3.down*Foot)<.05f*.05f) fate=Fate.Torn;
                            else if (hole.Opened && fate==Fate.Stays && fitting.min.y>hole.Bottom-1 && fitting.SqrDistance(hole.At.Ground().World(fitting.center.y))==0) fate=Fate.Goes;
                        }
                        fates.Add(fate);
                    }
                spared.Clear();
                kept.Clear();
                for (int j=0;j<faces.Count;j+=3)
                {
                    int a=faces[j], b=faces[j+1], c=faces[j+2], fitting=standing!=null && a<standing.Of.Length ? standing.Of[a] : -1;
                    bool near=false;
                    if (fitting<=Fittings.Cloth) { if (standing.Torn(fitting)) { changed=true; continue; } }
                    else if (fitting<0 || fates[fitting]==Fate.Torn)
                    {
                        var min=Vector3.Min(local[a],Vector3.Min(local[b],local[c]));
                        var max=Vector3.Max(local[a],Vector3.Max(local[b],local[c]));
                        foreach (var block in blocks)
                        {
                            var (lo,hi)=(block.min,block.max);
                            if (max.x<lo.x-.01f || min.x>hi.x+.01f || max.y<lo.y || min.y>hi.y || max.z<lo.z-.01f || min.z>hi.z+.01f) continue;
                            near=true;
                            break;
                        }
                    }
                    else if (fates[fitting]==Fate.Goes) { changed=true; continue; }
                    var to=near ? kept : spared;
                    to.Add(a); to.Add(b); to.Add(c);
                }
                (faces,kept)=(kept,faces);
                return changed;
            }

            // A corner on the plane belongs to both polygons.
            int Slice(System.Span<int> polygon,int count,int axis,int sign,float at)
            {
                System.Span<int> inside=stackalloc int[Corners], outside=stackalloc int[Corners];
                const float Lap=.0015f; // Metres both sides share, or the cut shows as a row of dark specks.
                int n=0,m=0,prev=polygon[count-1];
                float d=sign*(local[prev][axis]-at);
                for (int k=0;k<count;k++)
                {
                    int next=polygon[k];
                    float e=sign*(local[next][axis]-at);
                    if (d*e<0)
                    {
                        float cut=d/(d-e);
                        inside[n++]=Interpolate(prev,next,cut);
                        outside[m++]=Interpolate(prev,next,Mathf.Clamp01(cut-Lap/(d-e)));
                    }
                    if (e>=0) inside[n++]=next;
                    if (e<=0) outside[m++]=next;
                    prev=next;
                    d=e;
                }
                for (int k=2;k<m;k++)
                {
                    kept.Add(outside[0]); kept.Add(outside[k-1]); kept.Add(outside[k]);
                }
                inside.Slice(0,n).CopyTo(polygon);
                return n;
            }

            int Interpolate(int a,int b,float t)
            {
                local.Add(Vector3.LerpUnclamped(local[a],local[b],t));
                points.Add(Vector3.LerpUnclamped(points[a],points[b],t));
                if (normals.Count!=0) normals.Add(Vector3.LerpUnclamped(normals[a],normals[b],t).normalized);
                if (tangents.Count!=0) tangents.Add(Vector4.LerpUnclamped(tangents[a],tangents[b],t));
                if (uv.Count!=0) uv.Add(Vector2.LerpUnclamped(uv[a],uv[b],t));
                return points.Count-1;
            }

            // Leaves out what stands on the corners from `from` up to `to`.
            internal void Drop(int from,int to)
            {
                kept.Clear();
                for (int j=0;j<faces.Count;j+=3)
                {
                    if (faces[j]>=from && faces[j]<to) continue;
                    kept.Add(faces[j]); kept.Add(faces[j+1]); kept.Add(faces[j+2]);
                }
                (faces,kept)=(kept,faces);
            }

            // Joins what was laid in the space of the house to the part that was read, and says which corner it begins with.
            internal int Join(Blockwork kit,Matrix4x4 back)
            {
                int first=points.Count;
                bool grained=tangents.Count!=0;
                kit.Indices.Clear();
                kit.Fill(0,kit.Points.Count);
                foreach (int i in kit.Indices) faces.Add(points.Count+i);
                for (int i=0;i<kit.Points.Count;i++)
                {
                    var run=kit.Tangents[i];
                    var along=back.MultiplyVector(run).normalized;
                    points.Add(back.MultiplyPoint3x4(kit.Points[i]));
                    normals.Add(back.MultiplyVector(kit.Normals[i]).normalized);
                    if (grained) tangents.Add(new Vector4(along.x,along.y,along.z,run.w));
                    uv.Add(kit.Uv[i]);
                }
                return first;
            }

            internal int[] Upload(Mesh mesh)
            {
                mesh.Clear();
                mesh.lodCount=1;
                if (points.Count>65535) mesh.indexFormat=IndexFormat.UInt32;
                mesh.SetVertices(points);
                if (normals.Count!=0) mesh.SetNormals(normals);
                if (tangents.Count!=0) mesh.SetTangents(tangents);
                if (uv.Count!=0) mesh.SetUVs(0,uv);
                mesh.SetTriangles(faces,0);
                return faces.ToArray();
            }
        }

        readonly WallCutter cutter=new();

        internal sealed partial class Building
        {
            internal bool Queued,Animating,Background;
            internal float Distance;
            internal bool Moving => Airborne || Darkening || Sinking.Count!=0 || lands>0 || Lowered;

            FieldView district;
            int seenHits, openHits, tornHits, seenRepair, lastShed=-1, lands;
            bool cutShell;
            Renderer edges;
            Mesh edgeMesh;
            (Mesh lower,Mesh upper,Mesh lowerCopy,Mesh upperCopy,int opened) panes;

            public void ClearFractures()
            {
                if (district==null) return;
                foreach (var part in Broken.Values) district.wallTopology.Remove(part.copy);
                if (openHits>0)
                {
                    if (panes.lower) GlassFilter.sharedMesh=panes.lower;
                    if (panes.upper) UpperGlassFilter.sharedMesh=panes.upper;
                    if (LowerPanes) Object.Destroy(LowerPanes);
                    if (UpperPanes) Object.Destroy(UpperPanes);
                    (LowerPanes,UpperPanes,Opened)=(panes.lowerCopy,panes.upperCopy,panes.opened);
                    panes=default;
                }
                if (edges) Object.Destroy(edges.gameObject);
                if (edgeMesh) Object.Destroy(edgeMesh);
                edges=null;
                edgeMesh=null;
                district=null;
                CloseRoof();
                seenHits=openHits=tornHits=lands=0;
                ++WallRevision;
                LightVersion=-1;
            }

            public void Fractures(FieldView field)
            {
                if (Data.CrewWork) { Scar(field); return; }
                bool noCuts=Data.FractureCount==0 || Data.Collapsed;
                if (district!=null && (seenRepair!=Data.Repaired || noCuts)) Clear();
                if (noCuts) return;
                bool exterior=!Inspecting && Cut<.02f && (!Data.Tower || Open<.02f);
                bool landing=lands>0 && field.game.Ticks>=lands;
                if (seenHits==Data.FractureRevision && cutShell==Data.Damaged && !landing)
                {
                    Toggle(edges,exterior);
                    return;
                }
                district=field;
                seenRepair=Data.Repaired;
                int torn=0;
                for (int i=0;i<Data.FractureCount;i++)
                {
                    var hit=Data.Fracture(i);
                    if (hit.OnRoof) torn+=hit.Opened ? 1<<16 : 1;
                    else if (hit.Tick>lastShed && field.game.Ticks-hit.Tick<3)
                        field.effects.Shedding(Data,hit);
                }
                lastShed=field.game.Ticks;
                seenHits=Data.FractureRevision;
                bool changed=cutShell!=Data.Damaged, roof=torn!=tornHits || torn>0 && changed;
                if (roof) MapRoof(field,changed);
                if (roof || landing) Strew(field);
                var kit=field.kit;
                kit.Start(DistrictGrid(Data));
                HouseParts.Edges(kit,Data,field.game.Map);
                HouseParts.Scatter(kit,Data,TornRoof,field.game);
                edgeMesh=Bake(kit,"Broken courses",edgeMesh);
                if (!edges) edges=AttachMesh(Body,edgeMesh,Paint);
                edges.enabled=exterior;
                field.Openings(Data);
                int opened=field.wallCuts.Count;
                var frame=Body.worldToLocalMatrix;
                if (roof)
                {
                    tornHits=torn;
                    CutPart(StandingRoof,true);
                    CutPart(RoofDetail,true);
                    field.ShareSoot();
                    Blacken();
                    ++WallRevision;
                    LightVersion=-1;
                }
                cutShell=Data.Damaged;
                if (opened==openHits && !changed) return;
                if (openHits==0 && opened>0)
                {
                    // OpenWindow makes a writable copy on first use. Keep
                    // the undamaged panes, including any already fired through.
                    panes=(Glass ? GlassFilter.sharedMesh : null,
                        UpperGlass ? UpperGlassFilter.sharedMesh : null,LowerPanes,UpperPanes,Opened);
                    LowerPanes=UpperPanes=null;
                }
                openHits=opened;
                if (opened==0) return;

                if (Data.Tower && !roof) CutPart(StandingRoof,true);
                CutPart(StandingLower);
                CutPart(StandingUpper);
                foreach (var wall in Lower.Walls) CutPart(wall);
                foreach (var wall in Upper.Walls) CutPart(wall);
                if (!Data.Damaged)
                {
                    if (Data.TwoStorey) CutPart(Whole);
                    foreach (var trim in Trim) CutPart(trim);
                    CutPart(UpperDetail);
                    for (int i=0;i<Data.Holders.Length;i++)
                        if (Data.WindowLost(i)) OpenWindow(i,field.wallVertices,field.paneIndices);
                }
                ++WallRevision;
                LightVersion=-1;

                void CutPart(Renderer renderer,bool covering=false)
                {
                    if (!renderer || !renderer.TryGetComponent<MeshFilter>(out var filter)) return;
                    bool present=Broken.TryGetValue(filter,out var part);
                    var source=present ? part.original : StandingMesh(filter);
                    var place=frame*filter.transform.localToWorldMatrix;
                    // A new hole goes into the roof as the last one left it.
                    bool again=covering && present && !changed;
                    if (!field.cutter.Read(again ? part.copy : source,place,again ? part.source : null)) return;
                    bool cut=(!covering || Data.Tower) && field.cutter.Cut(field.wallCuts);
                    if (covering && TornRoof.Count>0) cut|=field.TearRoof(this,renderer==StandingRoof,place.inverse,field.FittingsOf(source,place));
                    if (!cut) return;
                    var mesh=present ? part.copy : new Mesh { name="Breached "+source.name };
                    field.wallTopology[mesh]=field.cutter.Upload(mesh);
                    if (filter.sharedMesh==source) filter.sharedMesh=mesh;
                    bool bend=!Data.HasTerrace && (renderer==StandingRoof ? !Data.Tower :
                        Data.Damaged && renderer==(Data.TwoStorey ? UpperDamaged : ShellDamaged));
                    Broken[filter]=(source,mesh,bend ? mesh.vertices : null,bend ? new Vector3[mesh.vertexCount] : null);
                    if (bend && Fracture>0) Bend(renderer,BreakAtWall(Data,out _));
                }
            }
        }

        // BreakOrigin may be inside or outside the shell. Resolve the closest
        // face once in Unity's mirrored building coordinates for both roof and spill.
        static Vector2 BreakAtWall(Structure house,out Vector2 outward)
        {
            var hit=house.ToLocal(house.BreakOrigin).Mirrored();
            var half=house.Half;
            bool side=half.x-Mathf.Abs(hit.x)<half.y-Mathf.Abs(hit.y);
            outward=side ? new Vector2(Mathf.Sign(hit.x),0) : new Vector2(0,Mathf.Sign(hit.y));
            return side ? new Vector2(outward.x*half.x,Mathf.Clamp(hit.y,-half.y,half.y)) :
                new Vector2(Mathf.Clamp(hit.x,-half.x,half.x),outward.y*half.y);
        }

        // What is added to a house model or lies broken about it.
        internal static partial class HouseParts
        {
            internal static void Edges(Blockwork kit,Structure house,Battlefield map)
            {
                var stone=WallStuff.Of(house).Finish;
                bool wood=stone is Finish.Timber or Finish.Log;
                for (int i=0;i<house.FractureCount;i++)
                {
                    var hit=house.Fracture(i);
                    if (hit.OnRoof) continue;
                    var normal=hit.Normal.Mirrored();
                    var tangent=Vector2.Perpendicular(normal);
                    var turn=Quaternion.LookRotation(normal.World(0));
                    var p=(hit.Opened ? hit.Opening(house).center : hit.Point).Mirrored();
                    bool standing=house.StandingFace(hit);
                    if (standing && house.Tower && hit.Point.y>house.Plan.top && hit.Opened)
                    {
                        // Above the garrison the survey is solid behind the
                        // exposed bay. Close the recess at its actual back face.
                        var back=p-normal.World(0)*.56f;
                        kit.Box(Finish.Vent,back.x,back.y,back.z,1.44f,1.48f,.08f,turn);
                        for (int sign=-1;sign<=1;sign+=2)
                        {
                            var edge=p-normal.World(0)*.26f;
                            var side=edge+tangent.World(0)*(sign*.76f);
                            kit.Box(Finish.Crete,side.x,side.y,side.z,.08f,1.48f,.52f,turn);
                            kit.Box(Finish.Crete,edge.x,edge.y+sign*.78f,edge.z,1.44f,.08f,.52f,turn);
                        }
                    }
                    float size=hit.Opened ? 1 : Mathf.Clamp01(hit.Wear*6);
                    int count=!standing ? 0 : hit.Opened ? 24 : 8;
                    for (int j=0;j<count;j++)
                    {
                        float phase=j*2.4f+house.Id+i;
                        float a=(j%6-2.5f)*.24f, depth=.19f+.055f*Mathf.Sin(phase);
                        float sign=(j/6&1)==0 ? -1 : 1;
                        bool upright=j>=12;
                        var axis=hit.Opened ? (upright ? tangent*sign*.77f : tangent*a) :
                            tangent*(Mathf.Cos(phase)*size*.46f);
                        float lift=hit.Opened ? (upright ? a : sign*.8f) : Mathf.Sin(phase)*size*.46f;
                        var v=p+axis.World(lift)-normal.World(0)*(hit.Opened ? .084f : 0);
                        var tile=j%5==0 ? stone : wood ? Finish.Bark : j%3==0 ? Finish.Brick : Finish.Crete;
                        kit.Box(tile,v.x,v.y,v.z,upright ? .13f : .24f,upright ? .24f : .15f,hit.Opened ? depth : .048f,
                            turn*Quaternion.Euler(7*Mathf.Sin(phase),0,17*Mathf.Cos(phase)));
                    }
                    // Fragments stop short of the walkable doorstep and keep
                    // their own terrain height when opposite walls sit on a slope.
                    var foot=p.Ground();
                    if (house.Tower && hit.Point.y>house.Plan.top)
                    {
                        if (normal.x!=0) foot.x=normal.x*house.Half.x;
                        else foot.y=normal.y*house.Half.y;
                    }
                    for (int j=0;j<(hit.Opened ? 13 : 4);j++)
                    {
                        float phase=i+j*2.4f;
                        var q=foot+tangent*(Mathf.Sin(phase)*.82f)+normal*(.22f+.084f*j);
                        if (q.y<-house.Half.y+.4f && Mathf.Abs(q.x)<house.DoorHalfWidth+.66f) continue;
                        var world=house.ToWorld(q.Mirrored());
                        float y=map.Elevation(world)-house.Foundation;
                        float w=.12f+size*(.34f-.022f*j);
                        kit.Box(j%3==0 ? stone : wood ? Finish.Plank : Finish.Crete,q.x,y+.13f*w,q.y,
                            w,.45f*w,.7f*w,Quaternion.Euler(18,phase*41,13));
                    }
                }
            }

            // Keep one rubble draw. First the strike sheds pieces of its own
            // wall. Once the damaged shell opens, its authored piles join them.
            // Each stage extends the same scatter, even across a camera cut.
            internal static void Spill(Blockwork kit,Mesh mesh,Mesh source,Transform body,Structure house,int stage,Vector2 hit,Vector2 outward,Battlefield map)
            {
                kit.Start(DistrictGrid(house));
                kit.Indices.Clear();
                if (house.Damaged)
                {
                    source.GetVertices(kit.Points);
                    source.GetNormals(kit.Normals);
                    source.GetTangents(kit.Tangents);
                    source.GetUVs(0,kit.Uv);
                    source.GetTriangles(kit.Indices,0);
                }
                int first=kit.Points.Count;
                var along=Vector2.Perpendicular(outward);
                var facing=WallStuff.Of(house).Finish;
                // Short, thick fragments settle against the footing. Chips
                // carry farther and broken lengths of timber lie across them.
                const int pieces=16;
                int count=stage*pieces;
                for (int i=0;i<count;i++)
                {
                    float angle=house.Id+i*2.4f;
                    float reach=(i%pieces)/(pieces-1f);
                    float size=Mathf.Lerp(.44f,.09f,reach);
                    bool beam=i%pieces==6;
                    bool slate=i>=2*pieces && !house.HasTerrace && !beam;
                    float width=beam ? 1.18f : slate ? size*1.8f : size;
                    float height=beam ? .095f : slate ? .065f : size*.58f;
                    var p=hit+along*(Mathf.Sin(angle)*(.64f+reach))+
                        outward*(.26f+reach*(1.23f+.64f*Mathf.Cos(angle)));
                    // Leave the step and the swept width of the door clear.
                    float clear=house.DoorHalfWidth+.2f+width;
                    if (p.y<-house.Half.y+width && Mathf.Abs(p.x)<clear)
                        p.x=Mathf.Sign(p.x)*clear;
                    var tile=beam ? Finish.Log : slate ? Finish.Roof : i%3==0 ? Finish.Crete : facing;
                    kit.Box(tile,p.x,height*.33f,p.y,width,height,beam ? .12f : size*.76f,
                        Quaternion.Euler(14*Mathf.Sin(angle),angle*Mathf.Rad2Deg,beam ? 3 : 17*Mathf.Cos(angle)));
                }
                kit.Fill(first,kit.Points.Count);
                // All district rubble is authored at the house origin. Follow
                // the surface under each corner, including on falling ground.
                var world=body.localToWorldMatrix;
                for (int i=0;i<kit.Points.Count;i++)
                {
                    var v=kit.Points[i];
                    var p=world.MultiplyPoint3x4(v);
                    v.y+=map.Elevation(p.Ground())-world.m13;
                    kit.Points[i]=v;
                }
                Write(kit,mesh);
            }

            internal static Mesh Ridge(Blockwork kit,Structure b,bool glazed,Mesh reuse=null)
            {
                kit.Start(DistrictGrid(b));
                bool shed=b.Model=="Hangar", barn=b.Model=="Barn";
                float y=shed ? 5.56f : barn ? 5 : 7.12f;
                if (!glazed)
                {
                    for (int i=0;i<2;i++)
                        Stack(kit,shed ? 1 : 1.55f+i*.79f,y-.77f,shed ? i*2.6f-1.3f : 1.09f,1.88f-i*.32f);
                    return Bake(kit,"Double stack",reuse);
                }

                // A run of high lights with a shallow zinc gable, across the
                // house or lengthwise down the hangar between the two vents.
                float cx=shed ? 0 : barn ? 2.19f : .86f;
                float length=shed ? 6.45f : barn ? 2.43f : 3.04f;
                int panes=shed ? 10 : 5;
                void Light(Finish tile,float x,float h,float z,float w,float rise,float d,float tilt=0)
                {
                    if (shed) kit.Box(tile,z,y+h,x,d,rise,w,Quaternion.Euler(0,0,-tilt));
                    else kit.Box(tile,cx+x,y+h,z,w,rise,d,Quaternion.Euler(tilt,0,0));
                }
                Light(Finish.Timber,0,.12f,0,length,.98f,1.13f);
                for (int side=-1;side<=1;side+=2)
                {
                    for (int i=0;i<panes;i++)
                        Light(Finish.Glass,(i+.5f-panes*.5f)*length/panes,.31f,.577f*side,length/panes-.066f,.45f,.04f);
                    Light(Finish.Zinc,0,.7f,.349f*side,length+.26f,.09f,.8f,side*20);
                    Light(Finish.Steel,0,.06f,.61f*side,length+.04f,.063f,.148f);
                }
                Light(Finish.Trim,0,.84f,0,length+.34f,.088f,.15f);
                return Bake(kit,"Roof lantern",reuse);
            }

            static void Stack(Blockwork kit,float x,float bottom,float z,float h)
            {
                kit.Box(Finish.Brick,x,bottom+h*.5f,z,.57f,h,.56f);
                kit.Box(Finish.Crete,x,bottom+h,z,.7f,.135f,.7f);
                kit.Box(Finish.Clay,x,bottom+h+.16f,z,.32f,.25f,.32f);
                kit.Box(Finish.Night,x,bottom+h+.29f,z,.224f,.024f,.224f);
            }

            // A loading gallery puts the high industrial sills at chest height.
            // Keep the ramp clear of the sliding doors and central cargo stack.
            internal static Mesh Gallery(Blockwork kit,float slab)
            {
                kit.Start(DistrictGrid(null));
                const float rise=Structure.GalleryRise,run=1.5f;
                float y=slab+rise,tilt=Mathf.Atan2(rise,run);
                for (int side=-1;side<=1;side+=2)
                {
                    for (int bay=0;bay<6;bay++)
                        kit.Box(Finish.Plank,side*3.3f,y-.047f,-4.75f+1.9f*bay,1.3f,.094f,1.899f);
                    for (int edge=-1;edge<=1;edge+=2)
                        kit.Box(Finish.Steel,side*(3.3f+.552f*edge),y-.17f,0,.095f,.157f,11.4f);
                    for (int i=0;i<=5;i++)
                    {
                        float z=-4.35f+i*2;
                        kit.Box(Finish.Steel,side*2.61f,y+.428f,z,.064f,.888f,.064f);
                        kit.Box(Finish.Log,side*2.748f,slab+rise*.5f-.077f,z,.13f,rise-.154f,.149f);
                    }
                    kit.Box(Finish.Rust,side*2.61f,y+.88f,.65f,.064f,.068f,10.1f);
                    kit.Box(Finish.Steel,side*2.61f,y+.42f,.65f,.039f,.042f,10.1f);
                    kit.Box(Finish.Steel,side*2.748f,slab+rise*.5f-.077f,-5.56f,.13f,rise-.154f,.149f);
                    // Shift the centre by half the thickness along the surface
                    // normal so the *top* runs exactly between both waypoints.
                    kit.Box(Finish.Plank,side*(1.90f+.05f*Mathf.Sin(tilt)),slab+rise*.5f-.05f*Mathf.Cos(tilt),-5,
                        Mathf.Sqrt(run*run+rise*rise),.1f,1.05f,Quaternion.Euler(0,0,side*tilt*Mathf.Rad2Deg));
                }
                return Bake(kit,"Loading galleries");
            }

            // The second flight leaves the space under the treads open.
            // Cut, only the treads below the level of the cut partitions are left.
            internal static Mesh Flight(Blockwork kit,Structure house,bool cut=false)
            {
                kit.Start(DistrictGrid(house));
                int steps=cut ? Mathf.FloorToInt(CutRoom*Architecture.Steps/Structure.Upstairs) : Architecture.Steps;
                float share=(float)steps/Architecture.Steps;
                float y=house.Floor+Structure.Upstairs;
                var well=RoofOpening;
                float x=well.center.x,z=well.center.y,rail=well.xMin-.02f;
                float run=well.height/Architecture.Steps,rise=Structure.Upstairs/Architecture.Steps;
                for (int i=0;i<steps;i++)
                {
                    float depth=well.yMax-(i+.5f)*run,top=y+(i+1)*rise;
                    kit.Box(Finish.Plank,x,top-.066f,depth,well.width,.132f,run);
                    kit.Box(Finish.Wood,x,top+.012f,depth+.01f,well.width+.02f,.025f,run+.03f);
                }
                float length=Mathf.Sqrt(well.height*well.height+Structure.Upstairs*Structure.Upstairs);
                var slope=Quaternion.Euler(Mathf.Atan2(Structure.Upstairs,well.height)*Mathf.Rad2Deg,0,0);
                for (int side=-1;side<=1;side+=2)
                    kit.Box(Finish.Log,x+side*(well.width*.5f-.06f),y+Structure.Upstairs*.5f*share-.055f,
                        well.yMax-well.height*.5f*share,.087f,.154f,length*share,slope);
                if (cut) return Bake(kit,"Roof stairs, cut");
                kit.Box(Finish.Wood,rail,y+Structure.Upstairs*.5f+.95f,z,.055f,.064f,length,slope);
                for (int i=0;i<3;i++)
                    kit.Box(Finish.Timber,rail,y+.48f+i*Structure.Upstairs*.5f,well.yMax-well.height*.5f*i,.058f,.98f,.058f);
                return Bake(kit,"Roof stairs");
            }

            internal static Mesh Terrace(Blockwork kit,Structure b,Deck part)
            {
                const float loss=1.34f, stack=1.48f, stump=.55f;
                kit.Start(DistrictGrid(b));
                float y=b.Floor+b.RoofLevel,x=b.Half.x,z=b.Half.y;
                bool tile=b.Variant==3, brick=b.Variant==4;
                var (wall,cap,floor)=b.Desert ? (Finish.Plaster,Finish.Plaster,Finish.Crete) :
                    tile ? (Finish.Plaster,Finish.Clay,Finish.Brick) :
                    brick ? (Finish.Brick,Finish.Crete,Finish.Crete) : (Finish.Cargo,Finish.Zinc,Finish.Timber);
                // The authored break in the wall is the front corner on
                // the model's right. Lose the coping and wall there too.
                if (part==Deck.Lost)
                {
                    Edge(-1,false,-x,loss-x);
                    Edge(-1,true,.212f-z,.212f+loss-z);
                    if (tile) Stack(kit,-1.83f,y+stump,1.74f,stack-stump);
                    return Bake(kit,"Lost terrace");
                }
                // The parapet on one side, between two points along it.
                void Edge(int side,bool flank,float from,float to)
                {
                    float at=(from+to)*.5f, run=to-from, lip=.04f;
                    if (flank)
                    {
                        kit.Box(wall,side*(x-.106f),y+.397f,at,.212f,.794f,run);
                        kit.Box(cap,side*(x-.106f),y+.842f,at,.296f,.096f,run-2*lip-.004f);
                        return;
                    }
                    kit.Box(wall,at,y+.397f,side*(z-.106f),run,.794f,.212f);
                    kit.Box(cap,at,y+.842f,side*(z-.106f),run+2*lip,.096f,.296f);
                }
                // The soffit meets the existing 5.75 m eaves. Four slabs leave
                // the opening exactly above the two flights, with a coping
                // around the outside and steel rails on three sides of the well.
                void Slab(float left,float right,float front,float back)
                {
                    kit.Box(floor,(left+right)*.5f,y-.15f,(front+back)*.5f,right-left,.3f,back-front);
                }
                var well=RoofOpening;
                Slab(-x-.09f,well.xMin,-z-.09f,z+.09f);
                Slab(well.xMax,x+.09f,-z-.09f,z+.09f);
                Slab(well.xMin,well.xMax,-z-.09f,well.yMin);
                Slab(well.xMin,well.xMax,well.yMax,z+.09f);
                for (int side=-1;side<=1;side+=2)
                {
                    float open=part==Deck.Broken && side<0 ? loss : 0;
                    Edge(side,false,open-x,x);
                    Edge(side,true,.212f+open-z,z-.212f);
                    float edge=well.center.x+side*(well.width*.5f+.05f);
                    for (int i=0;i<4;i++)
                        kit.Box(Finish.Steel,edge,y+.46f,well.yMin+.11f+i*(well.height-.073f)/3,.05f,.92f,.05f);
                    kit.Box(Finish.Steel,edge,y+.92f,well.center.y+.073f,.056f,.054f,well.height-.01f);
                    kit.Box(Finish.Steel,edge,y+.47f,well.center.y+.073f,.034f,.034f,well.height-.01f);
                }
                kit.Box(Finish.Steel,well.center.x,y+.92f,well.yMax+.036f,well.width+.1f,.054f,.05f);
                // The rear service corner is clear of all four post approaches.
                if (tile) Stack(kit,-1.83f,y,1.74f,part==Deck.Broken ? stump : stack);
                else if (brick)
                {
                    const float tank=1.76f;
                    for (int side=-1;side<=1;side+=2)
                        kit.Box(Finish.Log,-1.76f+.42f*side,y+.118f,tank,.16f,.236f,1.47f);
                    kit.Box(Finish.Cargo,-1.76f,y+.86f,tank,1.34f,1.25f,1.32f);
                    for (int i=0;i<3;i++) kit.Box(Finish.Steel,-1.76f,y+.294f+i*.576f,tank,1.41f,.065f,1.39f);
                    kit.Box(Finish.Zinc,-1.76f,y+1.53f,tank,1.43f,.091f,1.42f);
                    kit.Box(Finish.Alloy,-1.48f,y+1.61f,tank-.21f,.46f,.085f,.44f);
                    kit.Box(Finish.Rust,-.97f,y+.34f,tank,.093f,.68f,.106f);
                    kit.Box(Finish.Rust,-1.05f,y+.63f,tank,.25f,.098f,.106f);
                }
                else
                {
                    for (int i=0;i<2;i++)
                    {
                        float cx=-1.34f-i*.86f;
                        kit.Box(Finish.Vent,cx,y+.446f,1.72f,.71f,.892f,.95f);
                        for (int j=0;j<4;j++) kit.Box(Finish.Alloy,cx,y+.32f+j*.155f,1.72f,.778f,.043f,1.02f);
                        kit.Box(Finish.Zinc,cx,y+.918f,1.72f,.816f,.105f,1.08f);
                    }
                }
                return Bake(kit,part==Deck.Broken ? "Damaged terrace" : "Terrace");
            }
        }
    }
}
