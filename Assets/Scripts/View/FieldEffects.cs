using System.Buffers;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Siltline
{
    // Footprints and scars use rings of decals. Smoke, dust, clods and sparks
    // share dynamic meshes without a scene object for each particle. The
    // weather mesh carries both flat sprites and bounds for ray-marched smoke.
    public sealed partial class FieldEffects
    {
        const int Count = 2400;
        // Keep each pool aligned to whole excavation blocks and every blast in one slot.
        const int CraterSectors=8;
        internal const int CraterQuads=CraterSectors*5/2, PockCount=2048, CraterCount=256*CraterQuads;
        const int ScarCount=PockCount+CraterCount;
        internal int Particles=12;
        // Dust and smoke drift with the chimney smoke.
        static readonly Vector3 Wind = Landscape.Breeze*.65f;
        static readonly Color Spark = new Color(3,1.9f,.7f,1), Fragment = new Color(3.4f,1.5f,.4f,1);
        static readonly Color32 Soot=new(7,5,4,221), ScorchCore=new(2,2,2,248);
        readonly Battlefield map;
        readonly Vector3[] imprints = new Vector3[TrackVertices];
        readonly Color32[] trackTint = new Color32[TrackVertices];
        // Bullet holes, pocks and scorch marks. The owner is a building's id
        // plus one, so its holes go when it falls; 0 for marks on the ground.
        readonly Vector3[] scarAt = new Vector3[ScarCount*4];
        readonly Color32[] scarTint = new Color32[ScarCount*4];
        readonly WallStamp[] wallStamps=new WallStamp[ScarCount];
        struct WallStamp
        {
            public int Owner;
            public Vector3 Surface, Normal;
            public float Radius;
            public byte Alpha;
        }
        Mote[] motes=new Mote[3072];
        readonly Mesh tracks, scars, clouds, fire, contacts;
        readonly Material dust, smoke;
        readonly Texture3D turbulence;
        readonly Texture2D weather;
        static readonly int WeatherMap=Shader.PropertyToID("_FieldWeather");
        static readonly int WeatherUV=Shader.PropertyToID("_FieldWeatherUV");
        internal readonly struct TintVertex
        {
            public readonly Vector3 Position;
            public readonly Color Tint;
            public TintVertex(Vector3 point,Color tint) { Position=point; Tint=tint; }
        }

        internal readonly struct CloudVertex
        {
            public readonly Vector3 Position;
            public readonly Color Tint;
            public readonly Vector4 UV;
            public CloudVertex(Vector3 point,Color tint,Vector4 uv) { Position=point; Tint=tint; UV=uv; }
        }

        const int WorkingQuads=2048;
        readonly List<TintVertex> sparks=new(WorkingQuads*4),contactPoints=new(WorkingQuads*4);
        readonly List<(Vector3 origin,bool ruin,Structure house)> vents = new();
        readonly CollapseSlots collapses=new();
        internal int Sprites => (vertices.Count+sparks.Count)/4;
        readonly List<CloudVertex> vertices=new(WorkingQuads*4);
        readonly List<ushort> faces=new();
        const int PuffCount = 16;
        readonly Vector3[] puffRight = new Vector3[PuffCount], puffUp = new Vector3[PuffCount];
        readonly Vector3[] rim = new Vector3[9];
        (int shape,bool cut,bool changed,bool geometry,int repair,bool restored)[] wallStates=new (int,bool,bool,bool,int,bool)[64];
        int cursor, pending, moteCount;
        ScarRing pocks=new(0,PockCount), craters=new(PockCount,CraterCount);
        readonly List<(int start,int end)> scarTints=new(16);
        int firedThrough=-1;
        bool started => firedThrough>=0;
        float lastUpload, lastTick;
        uint noise = 0x2545f491;

        // How hard this frame's blasts should jolt the view, 0 to 1.
        public float Jolt { get; private set; }

        // Three local flashes share the existing surface shaders. Keep the
        // brightest on screen, without adding lights or additional passes.
        static readonly int Flashes=Shader.PropertyToID("_FieldFlashes");
        readonly Vector4[] flashes=new Vector4[3];
        bool litLastFrame;

        void Illuminate(Camera camera,Vector3 point,float energy)
        {
            if (energy<=.015f || energy<=flashes[^1].w || !InView(camera,point)) return;
            int index=flashes.Length-1;
            while (index>0 && flashes[index-1].w<energy)
            {
                flashes[index]=flashes[index-1];
                index--;
            }
            flashes[index]=new Vector4(point.x,point.y,point.z,energy);
        }

        // Wrecks burning now, for the crackle of their fires (FleetEffects.Wreck).
        public readonly List<Vector3> Burning = new List<Vector3>(6);

        enum Kind : byte { Puff, Dust, Chip, Spark, Drop, Ignition, Flame, Clump, Splinter, Column, Settled }

        // Born is a game tick, so the field's effects pause and speed up with
        // the battle; the rest are seconds, metres and metres per second.
        struct Mote
        {
            public Vector3 At, Velocity;
            public Color Tint;
            public float Born, Life, Size, Grow, Fall, Drag, Land, Trail;
            public Debris Bounce;
            public Kind Kind;
            public float Length => Kind==Kind.Splinter ? 3*Size : Size;
            public byte Turn;
            public BurstMedium Medium;
        }

        readonly LandingSurface impactSurface=new();

        readonly Landscape landscape;
        readonly SnowSurface snow;
        readonly Vector3[] swiftOrbits;

        internal FieldEffects(Battlefield map,Transform parent,Landscape land)
        {
            this.map = map;
            Columns=map.Width/Bin;
            Rows=map.Height/Bin;
            firstPath=new int[Columns*Rows];
            swiftOrbits=SwiftOrbits(map);
            landscape=land;
            snow=land.Snow;
            if (map.Layout.Id==District.Alder)
            {
                weather=Showers();
                rainCells=new RainCell[RainSide*RainSide];
                RainRetention=new(.001f,.016f,.36f,1f/(map.Width+2*Battlefield.Border));
                Shader.SetGlobalVector("_RainRetention",RainRetention);
            }
            Shader.SetGlobalTexture(WeatherMap,weather ? weather : Texture2D.blackTexture);
            Shader.SetGlobalVector(WeatherUV,weather ? WeatherFrame(0) : Vector4.zero);
            dust = new Material(Resources.Load<Shader>("Field/Orders"));
            smoke = new Material(Resources.Load<Shader>("Field/Weather"));
            smoke.mainTexture = Resources.Load<Texture2D>("Field/Vapour");
            turbulence=Turbulence();
            smoke.SetTexture("_Turbulence",turbulence);
            tracks = Layer("Tracks",parent,dust);
            scars = Layer("Scars",parent,dust);
            clouds = Layer("Chimneys",parent,smoke);
            fire = Layer("Gunfire",parent,dust);
            contacts=Layer("Contact shade",parent,dust);
            // Prime the three dynamic meshes with empty draw ranges during load.
            Upload(clouds,vertices,faces);
            Upload(fire,sparks,faces);
            Upload(contacts,contactPoints,faces);
            // Footprints keep one colour, so a print updates only its four positions.
            for (int i=0; i<Count*4; ++i) trackTint[i] = new Color32(24,21,19,(byte)(i%4<2 ? 76 : 47));
            Ring(tracks,imprints,trackTint);
            Ring(scars,scarAt,scarTint);
            foreach (var prop in map.Layout.props)
                if (prop.model=="Ruin") vents.Add((prop.Point.World(map.Natural(prop.Point)+.24f),true,null));
            foreach (var house in map.Structures)
            {
                Vector2 flue;
                float top;
                if (house.Plan!=null)
                {
                    flue=house.Plan.flue;
                    if (flue==Vector2.zero) continue;
                    top=house.Height;
                }
                else
                {
                    if (!house.TwoStorey || house.Variant>3) continue;
                    flue=house.HasTerrace ? new Vector2(1.83f,1.74f) : new Vector2(1.84f,1);
                    top=house.HasTerrace ? house.Floor+Structure.RoofLevel+1.78f : 8.37f;
                }
                vents.Add((house.ToWorld(flue).World(map.Natural(house.Center)+top),false,house));
            }
        }

        static Mesh Layer(string name,Transform parent,Material mat)
        {
            var o = new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            o.transform.SetParent(parent,false);
            var mesh = new Mesh {name=name};
            mesh.MarkDynamic();
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = o.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return mesh;
        }

        // A ring of quads over the whole map: positions in one stream and
        // byte colours in another, so a mark rewrites only its own entries.
        void Ring(Mesh mesh,Vector3[] points,Color32[] tints)
        {
            mesh.SetVertexBufferParams(points.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3,0),
                new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4,1));
            mesh.SetVertexBufferData(points,0,0,points.Length);
            mesh.SetVertexBufferData(tints,0,0,tints.Length,1);
            QuadIndices(mesh,points.Length);
            mesh.bounds = new Bounds(new Vector3(map.Width*.5f,0,map.Height*.5f),
                new Vector3(map.Width+15,45,map.Height+14));
        }

        static void QuadIndices(Mesh mesh,int vertices)
        {
            int length=vertices/4*6;
            var triangles=ArrayPool<int>.Shared.Rent(length);
            try
            {
                for (int t=0,a=0;t<length;t+=6,a+=4)
                {
                    triangles[t]=a; triangles[t+1]=a+1; triangles[t+2]=a+2;
                    triangles[t+3]=a; triangles[t+4]=a+2; triangles[t+5]=a+3;
                }
                mesh.SetTriangles(triangles,0,length,0,false);
            }
            finally { ArrayPool<int>.Shared.Return(triangles); }
        }

        public void Print(Vector2 point,Quaternion direction,bool truck,float track=1.176f,float halfWidth=.225f,
            Vector2 travel=default)
        {
            var forward=(direction*Vector3.back).Ground().normalized;
            if (!truck)
            {
                Bootprint(point,forward,1,null,travel);
                return;
            }
            var side=Vector2.Perpendicular(forward);
            Mark(point-side*track,forward*.361f,side*halfWidth,1,null,true,travel);
            Mark(point+side*track,forward*.361f,side*halfWidth,1,null,true,travel);
        }

        internal void Bootprint(Vector2 point,Vector2 forward,float scale,LandingSurface surface,Vector2 travel)
        {
            // The actor owns both the handedness and yaw of this tread.
            // The global decal cursor has no relationship to a person's gait.
            if (snow?.Boot(point,forward,scale)==true) return;
            Mark(point,forward*(.143f*scale),Vector2.Perpendicular(forward)*(.069f*scale),.71f,surface,false,travel);
        }

        void Mark(Vector2 p,Vector2 along,Vector2 side,float heel,LandingSurface surface,bool wheel,Vector2 travel)
        {
            if (map.Sheltered(p) || map.Bridge(p)) return;
            // Reversing or sidestepping bends grass along the path while the
            // sole or tread still prints in the direction it faces.
            Traffic(p,along,wheel,travel);
            var n=cursor*4;
            imprints[n]=Corner(p+along+side);
            imprints[n+1]=Corner(p+along-side);
            imprints[n+2]=Corner(p-along-side*heel);
            imprints[n+3]=Corner(p-along+side*heel);
            cursor=(cursor+1)%Count;
            if (pending<Count) ++pending;

            Vector3 Corner(Vector2 at)
            {
                float floor=surface!=null ? surface.Floor(at.World(0)) : map.Elevation(at);
                return at.World(floor+(surface!=null ? .009f : .016f));
            }
        }

        public void Render(Camera camera,float time,Skirmish game,float fraction,HashSet<int> openRoofs,FieldView field)
        {
            Jolt=0;
            System.Array.Clear(flashes,0,flashes.Length);
            float tick=game.Ticks+fraction;
            // WeatherTracks records this frame's phase. Publish pending marks
            // even when the field clock has stopped or been set back.
            if (time<=trackTime) lastUpload=float.NegativeInfinity;
            bool dug=trackCuts!=map.Cuts.Count;
            WeatherTracks(time);
            if (weather) Shader.SetGlobalVector(WeatherUV,WeatherFrame(time));
            RefreshWalls(field,field.WallCount);
            vertices.Clear(); sparks.Clear();
            var view = camera.transform;
            var right = view.right;
            var up = view.up;
            var toward = view.forward;
            var air=new AirView(camera);
            SiteActivity(game,field,air);
            float pixel=2*air.Height/Mathf.Max(1,camera.pixelHeight);
            BeginSmoke(toward,air,pixel);
            for (int i=0; i<PuffCount; ++i)
            {
                float spin=i*2.17f+time*.182f;
                float cos=Mathf.Cos(spin),sin=Mathf.Sin(spin);
                puffRight[i]=right*cos+up*sin;
                puffUp[i]=up*cos-right*sin;
            }
            Chimneys(air,time,openRoofs,field.Stoves);
            foreach (var team in game.Drones)
            {
                var g=game.OwnGroups[team.Id];
                if (game.DronePose(g,fraction,out var point) && InView(camera,point))
                    Drone(point,pixel,right,up,toward,team,g.Scouting,fraction);
            }
            Spawn(camera,game,tick,field);
            // Birds, washing, seeds, clearing dust and the vehicles' wakes,
            // damage smoke and burning wrecks (FleetEffects).
            Burning.Clear();
            bool clearing=map.Cleared.Count>0 && game.Ticks-map.Cleared[^1].tick<42;
            float wildlife=1-Mathf.InverseLerp(14,32,air.Height);
            if (wildlife>0)
            {
                BirdFlight(air,time,wildlife);
                if (map.Layout.Winter) Snow(air,AirCenter(camera,7,pixel),time,right,up,wildlife);
                else
                {
                    if (air.Height<20) Washing(camera,time,field);
                    if (air.Height<14) Seeds(air,AirCenter(camera,0,pixel),time,right,up);
                }
            }
            if (clearing) Clearing(camera,tick,time,right,up,game.Viewer);
            if (collapses.Count!=0) Rubble(camera,tick);
            if (fleet.Count!=0) Fleet(camera,time,right,up,field.Thermal);
            if (waves.Count>0) DrawWaves(tick,pixel);
            if (moteCount>0) Motes(tick,toward,right,up,pixel,dug);
            // Landings in Spawn and Motes can write the last marks before pause.
            if (scarTints.Count>0 || (pending>0 || pocks.Pending>0 || craters.Pending>0) && time-lastUpload>.081f)
            {
                if (pending>0) Rewrite(tracks,imprints,null,cursor,pending,Count);
                pocks.Upload(scars,scarAt,scarTint);
                craters.Upload(scars,scarAt,scarTint);
                foreach (var (start,end) in scarTints)
                    scars.SetVertexBufferData(scarTint,start,start,end-start,1,MeshUpdateFlags.DontRecalculateBounds);
                scarTints.Clear();
                pending=0;
                lastUpload=time;
            }
            if (map.Smoke.Count!=0) GroundSmoke(camera,game,tick,pixel,field);
            if (pixel<.045f) field.SmokeBreaks(this,toward,pixel);
            if (game.Shots.Count!=0 || field.GrenadePoses.Count!=0 || game.Shells.Count!=0) Gunfire(camera,game,tick,toward,right,up,pixel,field);
            if (field.AirFeed) AirEffects(field,game,tick,right,up,toward,pixel);
            bool lit=flashes[0].w>0;
            if (lit || litLastFrame) Shader.SetGlobalVectorArray(Flashes,flashes);
            litLastFrame=lit;
            Upload(fire,sparks,faces);
            DrawSmoke(right,up);
            if (weather && wildlife>0 && !field.Thermal)
                Rain(air,AirCenter(camera,4,pixel),time,toward,pixel,wildlife);
            Upload(clouds,vertices,faces);
        }

        // Upload the entries written since the last upload, splitting only
        // where they cross the end of the ring.
        static void Rewrite(Mesh mesh,Vector3[] points,Color32[] tints,int cursor,int pending,int count,int offset=0)
        {
            const MeshUpdateFlags keep = MeshUpdateFlags.DontRecalculateBounds;
            int start=pending==count ? 0 : (cursor+count-pending)%count;
            int first=Mathf.Min(pending,count-start);
            start+=offset;
            mesh.SetVertexBufferData(points,start*4,start*4,first*4,0,keep);
            if (tints!=null) mesh.SetVertexBufferData(tints,start*4,start*4,first*4,1,keep);
            if (pending<=first) return;
            mesh.SetVertexBufferData(points,offset*4,offset*4,(pending-first)*4,0,keep);
            if (tints!=null) mesh.SetVertexBufferData(tints,offset*4,offset*4,(pending-first)*4,1,keep);
        }

        void Chimneys(AirView air,float time,HashSet<int> openRoofs,List<Vector3> stoves)
        {
            // Bound the entire bent plume, including the largest rotating
            // corner. A screen fraction hides tall smoke at close range and
            // builds plumes hundreds of metres offscreen at map scale.
            const float rate=.144f,frequency=1.36f;
            var middle=Landscape.Breeze*((1/rate+.24f*2/frequency)*.5f)+Vector3.up*3;
            float reach=middle.magnitude+1+(.23f+2.65f)*1.72f*Mathf.Sqrt(2);
            foreach (var vent in vents)
            {
                var origin=vent.origin;
                var house=vent.house;
                bool chimney=!vent.ruin;
                if (house!=null)
                {
                    if (house.Collapsed)
                    {
                        chimney=false;
                        origin=house.Center.World(map.Natural(house.Center)+.24f);
                    }
                    else if (house.Stage>=3 || openRoofs.Contains(house.Id) || house.Plan!=null && house.Damaged) continue;
                    else if (house.Damaged) origin.y-=1.2f;
                }
                Plume(origin,chimney);
            }
            foreach (var mouth in stoves) Plume(mouth,true);

            void Plume(Vector3 origin,bool chimney)
            {
                if (!air.Contains(origin+middle,reach)) return;
                // Revealing or losing a site must not rephase the other plumes.
                int seed=Mathf.RoundToInt(origin.x*17+origin.z*31)&255;
                var color=chimney ? new Color(.681f,.688f,.679f,.213f) : new Color(.105f,.091f,.076f,.42f);
                float opacity=color.a;
                // Integrate the wind over each puff's lifetime. A gust carries
                // the older smoke onward instead of swinging the whole column.
                float phase=time*frequency-origin.x*.23f-origin.z*.09f;
                float now=Mathf.Cos(phase);
                float eddy=time*.7f+seed*2.4f;
                if (chimney)
                {
                    var foot=new Color(color.r,color.g,color.b,opacity*.48f);
                    Volume(origin+Vector3.up*.07f,.155f,foot,color,seed,time);
                }
                float clock=time*rate, offset=seed*.3f;
                for (int i=0; i<Particles; ++i)
                {
                    float t=clock+(float)i/Particles+offset;
                    t-=Mathf.Floor(t);
                    // The stream accelerates out of the narrow pot. Keep the
                    // small, newly emitted parcels close enough to overlap.
                    if (chimney) t*=Mathf.Sqrt(t);
                    float age=t/rate;
                    float gust=(Mathf.Cos(phase-frequency*age)-now)/frequency;
                    float travel=(age+.24f*gust)*(.28f+.72f*t);
                    float curl=Mathf.Sin(eddy-9*t)*t;
                    var point=new Vector3(origin.x+Landscape.Breeze.x*travel-.28f*curl,
                        origin.y+(t*(8-2*t)+.24f*curl),origin.z+Landscape.Breeze.z*travel+.78f*curl);
                    float size=chimney ? .19f+t*2.92f+.145f*Mathf.Min(1,t*15) : (.23f+t*2.65f)*1.72f;
                    color.a=opacity*(1-t)*Mathf.Clamp01(t*(chimney ? 62 : 18));
                    Volume(point,size,color,color,i+seed*7,age);
                }
            }
        }

        // Reconstruct the whole bank from its game tick. Returning to view
        // partway through a cloud never restarts its expansion or drift.
        void GroundSmoke(Camera camera,Skirmish game,float tick,float pixel,FieldView field)
        {
            for (int index=0;index<map.Smoke.Count;index++)
            {
                var cloud=map.Smoke[index];
                float radius=cloud.Radius(tick), opacity=cloud.Opacity(tick);
                if (opacity<=0 || radius<=0) continue;
                var center=cloud.Center(tick);
                // A close inspection can fill the screen with just the edge.
                var v=camera.WorldToViewportPoint(center);
                float margin=.77f*radius/camera.orthographicSize;
                if (Mathf.Abs(v.y-.5f)>.5f+margin || Mathf.Abs(v.x-.5f)>.5f+margin/camera.aspect ||
                    !field.RevealEnemies && !game.VisibleSmoke(cloud,field.AirFeed)) continue;

                var origin=cloud.Origin;
                float age=(tick-cloud.Tick)*Skirmish.Step;
                float seed=Mathf.Repeat(origin.x*.173f+origin.z*.47f+(cloud.Tick&255)*.317f,1);
                int turn=(int)(seed*PuffCount);
                float gust=Landscape.Gust(tick*Skirmish.Step,center.x,center.z);
                // The simulation carries the centre. Only the lighter curls
                // shear away in the wind as they rise through the bank.
                var shear=Wind*(.09f+.12f*gust);
                var low=new Color(.28f,.29f,.29f,opacity);
                var high=new Color(.64f,.63f,.59f,opacity*.78f);
                Volume(center,radius*.87f,low,high,turn,age);
                // The centre carries the full density. Overlapping folds at
                // the boundary should leave gaps as they peel off downwind.
                low.a*=.56f;
                high.a*=.44f;
                Volume(center+(shear+Vector3.up*.26f)*radius,radius*.56f,low,high,turn+1,age*.83f);

                // Keep the same silhouette at every quality and zoom. The
                // finer outer folds fade out when they become too small.
                float detail=Mathf.InverseLerp(pixel*28,pixel*72,radius);
                int rimPairs=Particles/4-1;
                for (int i=0;i<6;i++)
                {
                    float n=Variation(seed,i);
                    float roll=age*(.68f+.43f*n)+n*6.28f;
                    float rise=Mathf.Sin(roll), sweep=Mathf.Cos(roll);
                    float angle=(seed+i/6f)*2*Mathf.PI+.22f*(n-.5f);
                    var radial=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                    var offset=radial*(.56f+.09f*sweep)+Vector3.up*(.14f*rise-.11f)+shear*(.5f+.5f*rise);
                    float width=radius*(.4f+.15f*n);
                    var p=center+offset*radius;
                    Volume(p,width,low,high,turn+2+i,age);
                    if (detail<=0 || i%3>=rimPairs) continue;
                    var rim=high;
                    rim.a*=detail*(.46f+.21f*rise);
                    var curl=radial*(.39f+.29f*sweep)+Vector3.up*(.36f+.34f*rise)+shear;
                    Volume(p+curl*width,width*.54f,rim,rim,turn+8+i,age*1.31f);
                }
            }
        }

        // Washing is strung between two wall brackets. The pins stay on the
        // sagging line; the loose hems move with the same gust as nearby grass.
        void Washing(Camera camera,float time,FieldView field)
        {
            float opacity=1-Mathf.InverseLerp(13,20,camera.orthographicSize);
            foreach (var house in map.Structures)
            {
                if (house.Model!="Farm" || house.Fortification>0 || house.Id%4==3 || !field.LowerWallIntact(house)) continue;
                var origin=house.Center.World(map.Natural(house.Center)+2.68f);
                var rotation=Quaternion.Euler(0,house.Yaw,0);
                var outward=rotation*Vector3.left*(house.Id%3==1 ? -1 : 1);
                var along=rotation*Vector3.forward;
                var center=origin+outward*3.43f;
                var screen=camera.WorldToViewportPoint(center);
                if (screen.x<-.4f || screen.x>1.4f || screen.y<-.4f || screen.y>1.4f) continue;
                var down=Vector3.down;
                var cord=new Color(.11f,.086f,.058f,opacity);
                Vector3 Line(float x) => center+along*x+down*(.21f-.038f*x*x);
                for (int end=-1;end<=1;end+=2)
                {
                    var p=Line(2.32f*end);
                    var q=p-outward*.61f;
                    Quad(q,q+down*.072f,p+down*.072f,p,cord,cord);
                    Quad(q-along*.032f,q+along*.032f,p+along*.032f,p-along*.032f,cord,cord);
                }
                for (int i=0;i<8;i++)
                {
                    var p=Line((i-4)*.58f);
                    var q=Line((i-3)*.58f);
                    Quad(p,q,q+down*.021f,p+down*.021f,cord,cord);
                }
                for (int i=0;i<5;i++)
                {
                    int cloth=(house.Id+i*3)%5;
                    float width=cloth==0 ? .85f : .61f;
                    float height=.56f+.145f*cloth;
                    var tint=cloth switch {
                        1=>new Color(.27f,.38f,.45f,opacity),
                        3=>new Color(.47f,.246f,.16f,opacity),
                        _=>new Color(.79f,.732f,.586f,opacity)
                    };
                    Vector3 top=default,hem=default;
                    for (int j=0;j<=6;j++)
                    {
                        float x=(i-2)*.87f+width*(j/6f-.5f);
                        var a=Line(x);
                        float wave=Mathf.Sin(time*4.2f+x*9+house.Id);
                        float gust=Landscape.Gust(time,a.x,a.z);
                        var b=a+down*(height-.1f*gust)+outward*(.15f+.22f*gust+.087f*wave);
                        if (j>0)
                        {
                            var shade=tint*(.63f+.18f*wave);
                            shade.a=opacity;
                            Quad(top,a,b,hem,tint,shade);
                        }
                        top=a; hem=b;
                    }
                }
            }
        }

        // The field lens is orthographic. Leave room for wings and camera shake.
        readonly struct AirView
        {
            public readonly float Width,Height;
            readonly Matrix4x4 eye;

            public AirView(Camera camera)
            {
                eye=camera.worldToCameraMatrix;
                Height=camera.orthographicSize;
                Width=Height*camera.aspect;
            }

            public bool Contains(Vector3 point,float radius=0)
            {
                var p=eye.MultiplyPoint3x4(point);
                return Mathf.Abs(p.x)<=Width*1.1f+radius && Mathf.Abs(p.y)<=Height*1.1f+radius;
            }
        }

        const float SwiftAcross=36, SwiftAlong=29;

        // Give each pair a level circuit over the ridges it crosses. Following
        // the ground at each wingbeat would pitch the birds over every bank.
        static Vector3[] SwiftOrbits(Battlefield field)
        {
            int columns=field.Width/80, rows=field.Height/84;
            var centers=new Vector3[columns*rows];
            for (int i=0;i<centers.Length;i++)
            {
                var at=new Vector2(39+80*(i%columns),(i/columns+.5f)*field.Height/rows);
                float ground=0;
                for (int j=0;j<8;j++)
                {
                    float angle=j*Mathf.PI*.25f;
                    var offset=new Vector2(SwiftAcross*Mathf.Cos(angle),SwiftAlong*Mathf.Sin(angle));
                    ground=Mathf.Max(ground,field.Bed(at+offset));
                }
                centers[i]=at.World(ground+17);
            }
            return centers;
        }

        // Low river groups and higher swifts circling the fields in loose pairs.
        // All flight paths use the game clock, including the staggered wingbeats.
        void BirdFlight(in AirView air,float time,float opacity)
        {
            float length=map.Height+80;
            const float orbitRadius=SwiftAcross+6; // include lateral drift and lift
            for (int i=map.Layout.HasRiver ? 0 : 9;i<9+2*swiftOrbits.Length;i++)
            {
                float t=time-i%3*.42f;
                float bend=t*.97f+i*1.7f;
                Vector3 p,ahead;
                float fade=opacity;
                if (i<9)
                {
                    float z=Mathf.Repeat(t*6.4f+(i/3)*length/3,length)-40;
                    if (z<0 || z>=map.Height) continue;
                    int row=(int)z;
                    var river=map.Layout.middle;
                    float x=Mathf.Lerp(river[row],river[row+1],z-row)+3.4f*Mathf.Sin(bend);
                    p=new Vector3(x,6.8f+1.6f*Mathf.Sin(t*.72f+i),z);
                    ahead=new Vector3(river[row+1]-river[row]+.52f*Mathf.Cos(bend),0,1).normalized;
                    fade*=Mathf.Clamp01(Mathf.Min(z,map.Height-z)*.08f);
                }
                else
                {
                    int pair=(i-9)/2;
                    var center=swiftOrbits[pair];
                    if ((i-9)%2==0 && !air.Contains(center,orbitRadius))
                    {
                        ++i;
                        continue;
                    }
                    float orbit=time*(.19f+.022f*(pair%4))+pair*4.7f+(i%2)*.18f;
                    float a=Mathf.Cos(orbit),b=Mathf.Sin(orbit);
                    p=center+new Vector3(a*(i%2==0 ? 32 : SwiftAcross),3*Mathf.Sin(t*.53f+i),
                        b*SwiftAlong+5*Mathf.Cos(bend*.27f));
                    ahead=new Vector3(-b,0,a).normalized;
                }
                if (!air.Contains(p)) continue;
                var side=Vector3.Cross(Vector3.up,ahead);
                float flap=.22f+.88f*Mathf.Sin(t*26+i)*Mathf.Clamp01(Mathf.Sin(t*2.4f+i)*2);
                var back=new Color(.044f,.052f,.066f,.9f*fade);
                var edge=new Color(.21f,.196f,.16f,.88f*fade);
                Quad(p-ahead*.23f,p-side*.06f,p+ahead*.15f,p+side*.06f,back,back);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    float lift=flap+sign*.44f*Mathf.Sin(bend);
                    var elbow=p+side*(sign*.19f)+Vector3.up*(lift*.105f);
                    var tip=p+side*(sign*.38f)-ahead*.14f+Vector3.up*(lift*.29f);
                    Quad(p-ahead*.09f,p+ahead*.074f,elbow+ahead*.09f,elbow-ahead*.047f,back,back);
                    Quad(elbow-ahead*.047f,elbow+ahead*.09f,tip+ahead*.013f,tip,back,edge);
                }
            }
        }

        // Centre the sampling grid where the lens crosses the airborne layer.
        // Only the search window follows the camera. The cells stay in world space.
        Vector3 AirCenter(Camera camera,float height,float pixel)
        {
            var view=camera.transform;
            var ray=new Ray(view.position,view.forward);
            float distance=0;
            for (float step=camera.farClipPlane*.5f;step>pixel;step*=.5f)
            {
                var p=ray.GetPoint(distance+step);
                if (p.y>height+Mathf.Max(0,map.Bed(p.Ground()))) distance+=step;
            }
            return ray.GetPoint(distance);
        }

        const float WeatherSpan=1024;
        const int WeatherSize=256;
        const float HalfTexel=.5f/WeatherSize;
        // Squared grade limits, full water level and fixed ground UV scale.
        readonly Vector4 RainRetention;
        static readonly Vector2 Downwind=Landscape.Breeze.Ground().normalized/WeatherSpan;
        static readonly float WeatherSpeed=Landscape.Breeze.magnitude/WeatherSpan;

        // A row follows one patch of land as the wind carries successive
        // showers over it. Bake its history once, so a seek or a camera cut
        // recovers the same saturated soil and receding water as continuous play.
        static Texture2D Showers()
        {
            var texture=new Texture2D(WeatherSize,WeatherSize,TextureFormat.RGBA32,false,true)
                { name="Passing showers",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear };
            var pixels=texture.GetPixelData<Color32>(0);
            var rainfall=new float[WeatherSize];
            var hollows=new System.Random(6113);
            float seconds=1/(WeatherSize*WeatherSpeed);
            for (int y=0;y<WeatherSize;y++)
            {
                float v=(y+.5f)*(2*Mathf.PI/WeatherSize);
                for (int x=0;x<WeatherSize;x++)
                {
                    float u=(x+.5f)*(2*Mathf.PI/WeatherSize);
                    float front=4*u+1.2f+.95f*Mathf.Sin(u+2*v)+.42f*Mathf.Sin(2*u-5*v);
                    float cloud=Mathf.Cos(front)+.31f*Mathf.Sin(3*u+4*v)+.15f*Mathf.Cos(9*u-11*v);
                    rainfall[x]=Mathf.SmoothStep(0,1,(cloud-.54f)*1.69f);
                }
                // At a fixed point the wind samples decreasing U. Start one
                // cycle earlier to carry the drying tail across the wrap.
                float soil=0,water=0;
                for (int i=2*WeatherSize-1;i>=0;i--)
                {
                    int x=i%WeatherSize;
                    float rain=rainfall[x];
                    soil=Mathf.Clamp01(soil+seconds*(rain/9-(1-rain)/83));
                    water=Mathf.Clamp01(water+seconds*(soil*rain/17-(1-rain)/39));
                    // RGB travels with the shower. Alpha is sampled separately
                    // in world space by the road surface and the tyre contacts.
                    if (i<WeatherSize)
                        pixels[y*WeatherSize+x]=new Color(rain,soil,water,.13f+.66f*(float)hollows.NextDouble());
                }
            }
            texture.Apply(false);
            return texture;
        }

        static Vector4 WeatherFrame(float seconds) =>
            new(Downwind.x,Downwind.y,-Mathf.Repeat(seconds*WeatherSpeed,1),0);

        // Match AmberGround's texel centres. Use field seconds at the contact,
        // never the individually staggered clock of a wheel or a falling drop.
        internal Color WeatherAt(Vector2 point,float seconds) =>
            weather ? WeatherAt(point,WeatherFrame(seconds)) : Color.clear;

        static Vector2 WeatherPoint(Vector2 point,Vector4 frame) =>
            new(point.x*frame.x+point.y*frame.y+frame.z-HalfTexel,point.y*frame.x-point.x*frame.y-HalfTexel);

        Color WeatherAt(Vector2 point,Vector4 frame)
        {
            var uv=WeatherPoint(point,frame);
            return weather.GetPixelBilinear(uv.x,uv.y);
        }

        // Check the whole disc of possible landings, including the bilinear
        // neighbours across the repeating texture seam. The centre can be dry.
        internal bool RainInReach(Vector2 origin,float reach,float time)
        {
            var center=WeatherPoint(origin,WeatherFrame(time))*WeatherSize;
            int x0=Mathf.FloorToInt(center.x), y0=Mathf.FloorToInt(center.y);
            int radius=Mathf.CeilToInt(reach*WeatherSize/WeatherSpan)+1;
            var pixels=weather.GetPixelData<Color32>(0);
            const int mask=WeatherSize-1;
            for (int y=y0-radius;y<=y0+radius;y++)
            for (int x=x0-radius;x<=x0+radius;x++)
                if (pixels[(y&mask)*WeatherSize+(x&mask)].r!=0) return true;
            return false;
        }

        // Height above the ground floor, in the same coordinates as Motion.Storey.
        // After roof loss the upper floor still shelters the room below.
        internal static float RainCover(Structure house) => house?.Overhead ?? 0;

        // Contacts can be outside the camera's rain patch, or under a
        // different roof from the centre of the rig.
        internal Color ContactWeather(Vector2 point,float seconds)
        {
            var local=WeatherAt(point,seconds);
            if ((local.r>0 || local.g>0 || local.b>0) && RainCover(map.StructureAt(point,0))>0) return Color.clear;
            return local;
        }

        // Sample the broad hollow under the tread. AmberGround adds individual
        // grains and furrows inside this footprint. Cuts have their own floor.
        internal float RoadWater(Vector2 at,Color local)
        {
            if (local.b<=0 || !weather || !map.OnRoad(at) || map.Bridge(at) ||
                map.CutWeight(at)>.13f || map.Bed(at)<0) return 0;
            var uv=at*RainRetention.w;
            float bed=weather.GetPixelBilinear(uv.x-HalfTexel,uv.y-HalfTexel).a;
            float depth=local.b*RainRetention.z-bed;
            if (depth<=0) return 0;
            float x=map.Bed(at+Vector2.right)-map.Bed(at-Vector2.right);
            float z=map.Bed(at+Vector2.up)-map.Bed(at-Vector2.up);
            float grade=x*x+z*z;
            float slope=Mathf.InverseLerp(RainRetention.x,RainRetention.y,grade/(4+grade));
            return local.g*(1-Mathf.SmoothStep(0,1,slope))*Mathf.Clamp01(depth/.11f);
        }

        static Vector3 RainWind(Vector2 at,float seconds) =>
            Landscape.Breeze*(.68f+.51f*Landscape.Gust(seconds,at.x,at.y));

        // The 88 m window spans at most 60 cells. Tag each slot with its
        // world coordinates so panning or returning to a shower keeps its phase.
        const int RainSide=64;
        const float RainSpacing=1.5f;
        readonly RainCell[] rainCells;
        readonly List<(Structure house,float top)> rainRoofs=new();

        internal struct RainCell
        {
            int column,row,cuts;
            float seed,cycle,arrival,ground;
            public float Rate;
            public Vector2 At;
            public Vector3 StartWind,EndWind;

            public bool Sample(int x,int z,float time,int particles,out float age)
            {
                if (Rate==0 || column!=x || row!=z)
                {
                    column=x;
                    row=z;
                    seed=Mathf.Repeat(Mathf.Sin(x*12.38f+z*57.17f)*753.3f,1);
                    Rate=.9f+.36f*Mathf.Repeat(seed*29,1);
                    cycle=float.NaN;
                }
                age=0;
                if (seed*16>=particles) return false;
                float clock=time*Rate+seed*73;
                float next=Mathf.Floor(clock);
                age=clock-next;
                if (cycle!=next)
                {
                    cycle=next;
                    At=RainSpacing*new Vector2(x+Mathf.Repeat(seed*41+cycle*.754878f,1),
                                               z+Mathf.Repeat(seed*53+cycle*.56984f,1));
                    cuts=-1;
                    arrival=float.NaN;
                }
                return true;
            }

            public Vector3 Trace(Battlefield map,float time,float age)
            {
                // Cuts only append. A new trench can open under a falling drop.
                if (cuts!=map.Cuts.Count)
                {
                    cuts=map.Cuts.Count;
                    ground=map.Elevation(At);
                }
                // The same fall can round to different arrival times.
                float next=time+(1-age)/Rate;
                if (arrival!=next)
                {
                    arrival=next;
                    StartWind=RainWind(At,arrival-1/Rate);
                    EndWind=RainWind(At,arrival);
                }
                return At.World(ground);
            }
        }

        void Rain(in AirView air,Vector3 center,float time,Vector3 toward,float pixel,float fade)
        {
            float reach=Mathf.Min(44,air.Width+air.Height+9);
            var origin=center.Ground();
            if (!RainInReach(origin,reach,time)) return;
            var frame=WeatherFrame(time);
            rainRoofs.Clear();
            foreach (var house in map.Structures)
            {
                float radius=reach+house.Half.magnitude+3;
                if ((house.Center-origin).sqrMagnitude>=radius*radius) continue;
                float cover=RainCover(house);
                if (cover>0) rainRoofs.Add((house,map.Natural(house.Center)+house.Floor+cover));
            }

            int left=Mathf.FloorToInt((center.x-reach)/RainSpacing);
            int bottom=Mathf.FloorToInt((center.z-reach)/RainSpacing);
            float width=Mathf.Max(.009f,pixel*.92f);
            for (int x=left;x*RainSpacing<center.x+reach;x++)
            for (int z=bottom;z*RainSpacing<center.z+reach;z++)
            {
                ref var cell=ref rainCells[(x&(RainSide-1))*RainSide+(z&(RainSide-1))];
                if (!cell.Sample(x,z,time,Particles,out float age)) continue;
                var at=cell.At;
                float distance2=(at-origin).sqrMagnitude;
                if (distance2>=reach*reach) continue;
                float rain=WeatherAt(at,frame).r;
                if (rain<=0) continue;
                float alpha=rain*fade*Mathf.Clamp01((reach-Mathf.Sqrt(distance2))*.15f);
                if (alpha<=0) continue;

                // Anchor the whole slant to its landing. A lifted roof is a
                // cutaway for the viewer and still shelters the room below.
                var landing=cell.Trace(map,time,age);
                if (landing.y<0 && InRiver(landing)) landing.y=0;
                float rate=cell.Rate;
                var startWind=cell.StartWind;
                var endWind=cell.EndWind;
                // Integrate the changing gust back from the fixed impact.
                // The streak follows the current velocity as the gust passes.
                var wind=Vector3.LerpUnclamped(startWind,endWind,age);
                var head=landing+(Vector3.up*8-(wind+endWind)*(.5f/rate))*(1-age);
                if (!air.Contains(head,.6f)) continue;
                // Keep the streak above a roof. Clipping the falling head to
                // the highest surface avoids a dry column stretching into the sky.
                float stop=landing.y;
                if (rainRoofs.Count!=0)
                {
                    var drift=(startWind+endWind)*(.5f/rate);
                    var mid=at-drift.Ground()*.5f;
                    float margin=.16f+.5f*drift.magnitude;
                    foreach (var (house,top) in rainRoofs)
                        if (top>stop && house.Contains(mid,margin)) stop=top;
                }
                if (head.y<=stop) continue;
                var velocity=wind+Vector3.down*(8*rate);
                var edge=Vector3.Cross(velocity,toward).normalized*width;
                alpha*=Mathf.Clamp01(Mathf.Min(age*8,(head.y-stop)*3));
                var tint=new Color(.46f,.54f,.6f,alpha*.34f);
                Vapour(head,edge,head-velocity*.063f,edge*.48f,tint,tint);
            }
        }

        void Snow(in AirView air,Vector3 center,float time,Vector3 right,Vector3 up,float fade)
        {
            int left=Mathf.FloorToInt(center.x/3),bottom=Mathf.FloorToInt(center.z/3);
            float size=.045f+.0017f*air.Height;
            for (int i=-15;i<=15;i++)
            for (int j=-15;j<=15;j++)
            {
                float x=3*(i+left),z=3*(j+bottom);
                float seed=Mathf.Repeat(Mathf.Sin(x*12.38f+z*57.17f)*753.3f,1);
                float rate=.12f+.06f*Mathf.Repeat(seed*13,1);
                float age=Mathf.Repeat(seed+time*rate,1);
                // Use the terrain at the downwind end of the fall. A bank
                // rises into the path of the flake without lifting it back up.
                var drift=Wind/rate;
                var at=new Vector2(x+drift.x,z+3*Mathf.Repeat(seed*41,1)+drift.z);
                var p=at.World(Mathf.Max(0,map.Bed(at))+14-12*age)-drift*(1-age);
                p.x+=Mathf.Sin(time*1.7f+seed*25);
                if (!air.Contains(p)) continue;
                float alpha=fade*Mathf.Clamp01((44-(p-center).magnitude)*.125f);
                if (alpha<=0) continue;
                alpha*=Mathf.Clamp01(Mathf.Min(age*10,(1-age)*8));
                Puff(p,right*size,up*size*1.4f,new Color(.94f,.97f,1,alpha*.83f));
            }
        }

        void Seeds(in AirView air,Vector3 center,float time,Vector3 right,Vector3 up)
        {
            float reach=air.Width+air.Height+5;
            float opacity=1-Mathf.InverseLerp(5,14,air.Height);
            const int step=4;
            for (int x=Mathf.FloorToInt((center.x-reach)/step)*step;x<center.x+reach;x+=step)
            for (int z=Mathf.FloorToInt((center.z-reach)/step)*step;z<center.z+reach;z+=step)
            {
                float seed=x*.197f+z*.463f;
                float age=Mathf.Repeat(time*.146f+Mathf.Sin(seed)*8,1);
                var at=new Vector2(x+age*4.8f,z+1.7f*age+1.6f*Mathf.Cos(seed*5));
                if (!map.Size.Inside(at)) continue;
                float gust=Landscape.Gust(time,at.x,at.y);
                float height=1.32f+.76f*Mathf.Sin(seed*13+time*1.37f)+.56f*gust;
                var p=at.World(Mathf.Max(0,map.Elevation(at))+height);
                if (!air.Contains(p)) continue;
                float alpha=opacity*Mathf.Sin(age*Mathf.PI)*(.24f+.45f*gust);
                if (weather) alpha*=1-WeatherAt(at,time).r;
                Puff(p,right*.047f,up*.042f,new Color(1.54f,1.31f,.79f,alpha));
                if (x%12==0 && z%8==0 && map.Shore(at)>1)
                {
                    // Small, erratic flights between nearby plants. Vary both
                    // the heading and wing angle so the wings catch the light.
                    float a=time*2.6f+seed;
                    var heading=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var span=Vector3.Cross(Vector3.up,heading);
                    float beat=.52f+.46f*Mathf.Sin(37*time+seed*13);
                    var body=p+span*.18f-Vector3.up*(height*.48f);
                    var wing=seed%1>.5f ? new Color(1,.51f,.094f,alpha*1.5f) :
                        new Color(1,.94f,.71f,alpha*1.5f);
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        var tip=body+span*(sign*(.095f-.054f*beat))+Vector3.up*(beat*.082f);
                        Quad(body-heading*.037f,body+heading*.031f,tip+heading*.062f,
                            tip-heading*.03f,new Color(.17f,.082f,.033f,alpha),wing);
                    }
                }
            }
        }

        internal sealed class CollapseSlots
        {
            internal struct Fall
            {
                internal Vector3 origin,normal;
                internal int tick,count;
                internal float radius,height,strike;
                internal TumblingPiece[] pieces;
                internal Vector3[] front;
                internal bool wood;
            }
            Fall[] slots=new Fall[16];
            internal int Count { get; private set; }
            internal ref readonly Fall this[int i] => ref slots[i];

            internal void Add(Vector3 origin,int tick,Structure house,Structure.WallHit? breach=null)
            {
                if (Count==slots.Length) System.Array.Resize(ref slots,Count*2);
                ref var fall=ref slots[Count++];
                fall.tick=tick;
                fall.wood=house.Plan?.wall is "log" or "timber" || house.Model=="Mill";
                fall.origin=origin;
                fall.count=breach.HasValue ? (breach.Value.Opened ? 8 : 3) : house.Tower ? 30 : 10;
                if (fall.pieces==null || fall.pieces.Length<fall.count)
                    fall.pieces=new TumblingPiece[Mathf.Max(10,fall.count)];
                var front=fall.front??=new Vector3[10];
                if (breach is Structure.WallHit impact)
                {
                    fall.height=impact.Point.y;
                    fall.radius=impact.Opened ? 1.64f : .62f;
                    fall.normal=(house.ToWorld(impact.Normal)-house.Center).World(0).normalized;
                    front[0]=house.ToWorld(impact.Point.Ground()).World(0);
                    return;
                }
                fall.normal=Vector3.zero;
                fall.radius=house.Radius;
                fall.height=house.Height;
                fall.strike=house.LastStrike is Vector3 at ? Mathf.Clamp(at.y-origin.y,.35f,house.Height) : house.Height*.63f;
                var local=house.ToLocal(house.LastStrike?.Ground() ?? house.BreakOrigin);
                var hit=house.ToWorld(Vector2.Max(-house.Half,Vector2.Min(local,house.Half)));
                // Store the footprint and arrival times before the ruin can be rebuilt.
                front[0]=hit.World(0);
                for (int j=1;j<front.Length;j++)
                {
                    float edge=4f*(j-1)/(front.Length-1);
                    int k=(int)edge;
                    var p=Vector2.Lerp(house.Corner(k),house.Corner((k+1)%4),edge-k);
                    front[j]=p.World(Mathf.Min(.85f,(p-hit).magnitude/17));
                }
            }

            internal void RemoveAt(int i)
            {
                var slot=slots[i];
                System.Array.Clear(slot.pieces,0,slot.count);
                Count--;
                if (i<Count) System.Array.Copy(slots,i+1,slots,i,Count-i);
                slots[Count]=slot;
            }
        }

        internal void Collapse(Structure house,int tick) =>
            collapses.Add(house.Center.World(map.Natural(house.Center)+.24f),tick,house);

        internal void Shedding(Structure house,Structure.WallHit hit) =>
            collapses.Add(house.Center.World(house.Foundation),hit.Tick,house,hit);

        // A breach starts at the actual storey. During a collapse the first
        // courses break at the strike and the failure travels around the shell.
        void Rubble(Camera camera,float tick)
        {
            for (int i=collapses.Count-1;i>=0;i--)
            {
                ref readonly var c=ref collapses[i];
                float seconds=(tick-c.tick)*Skirmish.Step;
                bool local=c.normal!=Vector3.zero;
                float linger=local ? 3.2f : Mathf.Min(9,5+c.height*.14f);
                if (seconds>=linger+5.5f || seconds<0) { collapses.RemoveAt(i); continue; }
                var v=camera.WorldToViewportPoint(c.origin+Vector3.up*(c.height*.5f));
                float padding=.3f+(c.height+c.radius)/Mathf.Max(1,camera.orthographicSize)*.5f;
                if (v.x<-padding || v.x>1+padding || v.y<-padding || v.y>1+padding) continue;
                var grit=c.wood ? new Color(.23f,.12f,.054f) : new Color(.33f,.27f,.21f);
                var haze=c.wood ? new Color(.57f,.43f,.29f) : new Color(.69f,.62f,.52f);
                for (int j=0;j<c.count;j++)
                {
                    var source=c.front[local ? 0 : j%c.front.Length];
                    float seed=Variation(c.origin.x+c.origin.z,j);
                    float age=seconds-source.y-(local ? .026f*j : j/10*.16f);
                    if (age<0) continue;
                    float level=local ? 1 : c.count>10 ? (j/10+.25f+.7f*seed)/3 : .27f+.64f*seed;
                    source.y=c.origin.y+(!local && j==0 ? c.strike : c.height*level);
                    var dir=local ? c.normal : (source-c.origin).Ground().normalized.World(0);
                    if (dir==Vector3.zero) dir=Vector3.forward;
                    var along=Vector3.Cross(dir,Vector3.up);
                    float size=local ? c.radius*(.055f+.087f*seed) :
                        Mathf.Min(1.44f,c.radius*(.08f+.11f*seed));
                    bool section=!local && j%3==1;
                    if (local) source+=along*((seed-.5f)*.69f)+dir*.13f;
                    ref var piece=ref c.pieces[j];
                    if (piece.Flight.Hit==0)
                    {
                        var velocity=dir*(local ? 1.4f+seed*2.8f : .72f+seed*1.48f)+along*(2*seed-1);
                        velocity.y=local ? 1.8f-j*.34f : -.38f-j%3*.4f;
                        piece=new TumblingPiece(map,impactSurface,source,velocity,section ? .34f : .71f,4);
                    }
                    ref readonly var path=ref piece.Flight;
                    // Dust at the fracture precedes a second, heavier ground roll.
                    if (age<1.85f && (!local || j==0))
                    {
                        float t=age/1.85f;
                        var point=source+dir*(.57f*t)+Wind*(t*t)-Vector3.up*(1.8f*t*t);
                        var smoke=haze;
                        smoke.a=.48f*(1-t)*(1-t);
                        Volume(point,c.radius*(local ? .37f : .08f)*(1+2*t),smoke,smoke*.6f,j,age,impact:true);
                    }
                    float since=age-path.Hit;
                    if (since>=0 && since<linger && !path.Wet)
                    {
                        float t=since/linger, roll=1-Mathf.Exp(-since*1.42f);
                        float radius=(local ? .7f : c.radius*.27f)*(.34f+seed*.44f+roll+1.2f*t);
                        var point=path.Contact+dir*(radius*.67f*roll)+Wind*(since*t)+Vector3.up*(radius*(.22f+.32f*t));
                        float opacity=Mathf.Clamp01(since*7)*(1-t)*(1-t);
                        var low=grit;
                        var high=haze;
                        low.a=opacity*(section ? .74f : .48f);
                        high.a=opacity*.46f;
                        Volume(point,radius,low,high,j,age,impact:true);
                    }
                    if (camera.orthographicSize>(section ? 110 : 60) || age>=path.Stop+(path.Wet ? 0 : 1.3f)) continue;
                    float spin=section ? Mathf.PI*.5f*Mathf.Clamp01(-since/Mathf.Max(.001f,path.Hit)) :
                        Mathf.Max(0,-since)*(7+3*seed);
                    var run=along*size;
                    var rise=(Vector3.up*Mathf.Sin(spin)+dir*Mathf.Cos(spin))*size;
                    var pos=piece.At(age);
                    if (since>=0)
                    {
                        run=Vector3.Cross(dir,path.Normal).normalized*size;
                        rise=Vector3.Cross(path.Normal,run);
                        pos+=path.Normal*(size*.09f);
                    }
                    var tint=grit;
                    tint.a=Mathf.Clamp01((path.Stop+1.3f-age)*1.3f);
                    FallingSection(pos,run,rise,tint,section);
                }
            }
        }

        void FallingSection(Vector3 center,Vector3 x,Vector3 y,Color tint,bool frame)
        {
            var dark=tint*.54f;
            dark.a=tint.a;
            if (!frame)
            {
                y*=.53f;
                Quad(center-x-y,center-x*.65f+y,center+x+y*.73f,center+x-y,tint,dark);
                return;
            }
            // Broken lintel, jambs and sill tumble as one rigid wall bay.
            var edge=Vector3.Cross(x,y).normalized*(x.magnitude*.13f);
            for (int side=-1;side<=1;side+=2)
            {
                var u=x*side;
                var v=y*side;
                Quad(center+u-y,center+u+y,center+u*.66f+y,center+u*.66f-y,tint,dark);
                Quad(center+v-x*.66f,center+v+x*.66f,center+v*.62f+x*.66f,center+v*.62f-x*.66f,tint,dark);
                Quad(center+u-y,center+u+y,center+u+y-edge,center+u-y-edge,dark,dark);
            }
        }

        // No particle objects, and no cues for unseen opposing work orders.
        void Clearing(Camera camera,float tick,float phase,Vector3 right,Vector3 up,int viewer)
        {
            for (int i=map.Cleared.Count-1;i>=0;i--)
            {
                var item=map.Cleared[i];
                float t=(tick-item.tick)/42;
                if (t>=1) break;
                if (item.side!=0 && item.side!=viewer || item.prop.model=="Tuft") continue;
                var at=item.prop.Point;
                var origin=at.World(map.Natural(at)+.08f);
                var screen=camera.WorldToViewportPoint(origin);
                if (screen.x<-.1f || screen.x>1.1f || screen.y<-.15f || screen.y>1.1f) continue;
                float wind=Landscape.Gust(phase,at.x,at.y);
                float radius=.37f+1.42f*t;
                var drift=(Wind*(.85f+wind)+Vector3.up*.93f+item.direction.World(0))*t;
                var haze=new Color(.62f,.49f,.32f,.58f*(1-t));
                Volume(origin+drift,radius,haze,haze,i,t*2.1f);
                bool leaves=item.prop.model!="SplitRail";
                for (int j=0;j<10;j++)
                {
                    float a=i*1.73f+j*2.4f;
                    float u=t*(1.16f+j*.086f);
                    if (u>=1) continue;
                    var point=origin+drift*u+new Vector3(Mathf.Cos(a)*1.5f,
                        (1-u)*(leaves ? 4.8f : 2.5f),Mathf.Sin(a)*1.5f)*u;
                    float spin=a+u*11;
                    var edge=(right*Mathf.Cos(spin)+up*Mathf.Sin(spin))*.054f;
                    var side=(up*Mathf.Cos(spin)-right*Mathf.Sin(spin))*.021f;
                    var tint=leaves && j%2==0 ? new Color(.38f,.43f,.15f,1-u) : new Color(.69f,.49f,.26f,1-u);
                    Quad(point-edge-side,point-edge+side,point+edge+side,point+edge-side,tint,tint);
                }
            }
        }

        // The directional shadow map loses the last few centimetres to bias.
        // Fill just that gap with soft, height-dependent occlusion. A fan of
        // four quads follows the actual floor under each segment. All figures
        // share a single mesh and the already-warmed track material.
        internal void Contact(LandingSurface ground,Vector3 a,Vector3 b,float radius,float depth,float weight)
        {
            var c=(a+b)*.5f;
            float height=Mathf.Max(0,c.y-ground.Floor(c)-depth);
            float strength=weight*Mathf.Clamp01(1-height/(.16f+radius));
            if (strength<.012f) return;
            c+=Landscape.LightRay*(.25f*depth+.32f*height);
            var span=(b-a)*.5f;
            span.y=0;
            var axis=span.sqrMagnitude<.0001f ? Vector3.forward : span.normalized;
            float spread=radius+.24f*height;
            var x=span+axis*spread;
            var z=Vector3.Cross(Vector3.up,axis)*spread;
            var tint=new Color(.009f,.009f,.012f,strength);
            var centre=Place(c);
            var x0=Place(c-x); var x1=Place(c+x);
            var z0=Place(c-z); var z1=Place(c+z);
            Corner(x1,x+z,z1);
            Corner(z1,z-x,x0);
            Corner(x0,-x-z,z0);
            Corner(z0,x-z,x1);

            Vector3 Place(Vector3 p)
            {
                p.y=ground.Floor(p)+.007f;
                return p;
            }

            void Corner(Vector3 u,Vector3 diagonal,Vector3 v)
            {
                contactPoints.Add(new(centre,tint)); contactPoints.Add(new(u,Color.clear));
                contactPoints.Add(new(Place(c+diagonal*.7071f),Color.clear)); contactPoints.Add(new(v,Color.clear));
            }
        }

        internal void DrawContacts()
        {
            Upload(contacts,contactPoints,faces);
            contactPoints.Clear();
        }

        static readonly VertexAttributeDescriptor[] FlatLayout={
            new(VertexAttribute.Position),new(VertexAttribute.Color,VertexAttributeFormat.Float32,4)};
        static readonly VertexAttributeDescriptor[] CloudLayout={
            FlatLayout[0],FlatLayout[1],new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,4)};

        // Share quad topology across layers. Keep the large buffers after a burst,
        // but draw and bound only the live prefix, even on the first quiet frame.
        internal static void Upload<T>(Mesh mesh,List<T> points,List<ushort> indices) where T:struct
        {
            int count=points.Count,capacity=mesh.vertexCount;
            if (capacity==0 || count>capacity)
            {
                // Promote just the overflowing layer. Retain it across quiet frames.
                int size=Mathf.NextPowerOfTwo(Mathf.Max(WorkingQuads*4,Mathf.Max(count,capacity*2)));
                if (count<=ushort.MaxValue) size=Mathf.Min(size,ushort.MaxValue & ~3);
                else if (capacity<=ushort.MaxValue) mesh.indexFormat=IndexFormat.UInt32;
                mesh.SetVertexBufferParams(size,typeof(T)==typeof(CloudVertex) ? CloudLayout : FlatLayout);
                if (size>ushort.MaxValue) QuadIndices(mesh,size);
                else
                {
                    int length=size/4*6;
                    if (indices.Capacity<length) indices.Capacity=length;
                    while (indices.Count<length)
                    {
                        int k=indices.Count/6*4;
                        indices.Add((ushort)k); indices.Add((ushort)(k+1)); indices.Add((ushort)(k+2));
                        indices.Add((ushort)k); indices.Add((ushort)(k+2)); indices.Add((ushort)(k+3));
                    }
                    mesh.SetIndexBufferParams(length,IndexFormat.UInt16);
                    mesh.SetIndexBufferData(indices,0,0,length,MeshUpdateFlags.DontRecalculateBounds);
                    mesh.subMeshCount=1;
                }
                Debug.Assert(count<=mesh.vertexCount && (count<=ushort.MaxValue || mesh.indexFormat==IndexFormat.UInt32));
            }
            Debug.Assert(count%4==0);
            if (count==0)
            {
                if (capacity==0 || mesh.GetIndexCount(0)!=0)
                    mesh.SetSubMesh(0,new SubMeshDescriptor(0,0),MeshUpdateFlags.DontRecalculateBounds);
                return;
            }
            mesh.SetVertexBufferData(points,0,0,count,0,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,count/4*6));
            mesh.bounds=mesh.GetSubMesh(0).bounds;
        }

        void Puff(Vector3 point,Vector3 u,Vector3 w,Color color)
        {
            Vapour(point-w,u,point+w,u,color,color);
        }

        // A seamless three-dimensional density field shared by all plumes.
        // Pack the outward density gradient beside the octaves. A sunlit
        // fold and its shaded underside still cost one fetch per ray step.
        static Texture3D Turbulence()
        {
            const int n=64;
            var lattice=new byte[n*n*n];
            var random=new System.Random(12451);
            random.NextBytes(lattice);
            var cells=new Color32[lattice.Length];
            int Cell(int x,int y,int z) => (x&(n-1))+n*((y&(n-1))+n*(z&(n-1)));

            // Stamp one jittered Worley feature per brick. The maximum of
            // overlapping kernels is the nearest feature, including across seams.
            const int brick=8;
            for (int k=0;k<n;k+=brick)
            for (int j=0;j<n;j+=brick)
            for (int i=0;i<n;i+=brick)
            {
                int a=i+random.Next(1,brick),b=j+random.Next(1,brick),c=k+random.Next(1,brick);
                for (int z=-brick+1;z<brick;z++)
                for (int y=-brick+1;y<brick;y++)
                for (int x=-brick+1;x<brick;x++)
                {
                    int d=x*x+y*y+z*z;
                    if (d>=brick*brick) continue;
                    ref var peak=ref cells[Cell(a+x,b+y,c+z)].r;
                    int weight=255-4*d;
                    if (peak<weight) peak=(byte)weight;
                }
            }
            static float Ease(float t) => t*t*(3-2*t);
            float Layer(float x,float y,float z,int step)
            {
                int a=(int)x/step*step,b=(int)y/step*step,c=(int)z/step*step;
                float u=Ease((x-a)/step),v=Ease((y-b)/step),w=Ease((z-c)/step);
                float Row(int j,int k) => Mathf.LerpUnclamped(lattice[Cell(a,j,k)],lattice[Cell(a+step,j,k)],u);
                float Plane(int k) => Mathf.LerpUnclamped(Row(b,k),Row(b+step,k),v);
                return Mathf.LerpUnclamped(Plane(c),Plane(c+step),w);
            }
            var swirl=new float[n];
            for (int i=0;i<n;i++) swirl[i]=1.65f*Mathf.Sin(i*(4*Mathf.PI/n));
            for (int z=0;z<n;z++)
            for (int y=0;y<n;y++)
            for (int x=0;x<n;x++)
            {
                // A periodic curl displaces each axis only by the other two.
                float a=n+x+swirl[y]-swirl[z],b=n+y+swirl[z]-swirl[x],c=n+z+swirl[x]-swirl[y];
                ref var density=ref cells[Cell(x,y,z)].r;
                float value=.48f*Layer(a,b,c,16)+.27f*Layer(a,b,c,8)+.15f*Layer(a,b,c,4)+.1f*Layer(a,b,c,2);
                density=(byte)Mathf.Clamp(128+1.4f*(value-128)+.32f*(density-180),0,255);
            }
            byte Slope(int a,int b) => (byte)((255+cells[a].r-cells[b].r)/2);
            for (int z=0;z<n;z++)
            for (int y=0;y<n;y++)
            for (int x=0;x<n;x++)
            {
                ref var c=ref cells[Cell(x,y,z)];
                c.g=Slope(Cell(x-1,y,z),Cell(x+1,y,z));
                c.b=Slope(Cell(x,y-1,z),Cell(x,y+1,z));
                c.a=Slope(Cell(x,y,z-1),Cell(x,y,z+1));
            }
            var texture=new Texture3D(n,n,n,GraphicsFormat.R8G8B8A8_UNorm,TextureCreationFlags.None)
                { name="Rolling smoke",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear };
            texture.SetPixelData(cells,0);
            texture.Apply(false,true);
            return texture;
        }

        // The existing weather draw also carries snow, glowing lights and
        // marks. Only smoke and dust large enough to resolve get a volume.
        struct Billow
        {
            public Vector3 Center, Across, Rise;
            public float Radius, Phase, Detail;
            public Color Low, High;
            public bool Clump;
        }
        // Sort only depth and emission order. Leave the colour and geometry
        // in place, including on equal-depth frames during a pause.
        internal readonly struct Depth : System.IComparable<Depth>
        {
            readonly uint key;
            public readonly int Index;
            public Depth(float distance,int index)
            {
                // Far to near, including positions behind the world origin.
                // Reverse positive floats and fold both zeros into one key.
                int bits=distance==0 ? 0 : System.BitConverter.SingleToInt32Bits(distance);
                key=unchecked((uint)(bits<0 ? bits : bits^int.MaxValue));
                Index=index;
            }
            public int CompareTo(Depth other) =>
                key<other.key ? -1 : key>other.key ? 1 : Index-other.Index;

            internal static void Sort(Depth[] order,int count,Depth[] scratch,int[] offsets)
            {
                if (count<256)
                {
                    if (count>1) System.Array.Sort(order,0,count);
                    return;
                }
                // Each frame starts in emission order. Four stable passes
                // preserve ties and put the result back in the original array.
                for (int shift=0;shift<32;shift+=8)
                {
                    System.Array.Clear(offsets,0,256);
                    for (int i=0;i<count;i++) offsets[(order[i].key>>shift)&255]++;
                    int start=0;
                    for (int i=0;i<256;i++)
                    {
                        int n=offsets[i];
                        offsets[i]=start;
                        start+=n;
                    }
                    for (int i=0;i<count;i++)
                        scratch[offsets[(order[i].key>>shift)&255]++]=order[i];
                    (order,scratch)=(scratch,order);
                }
            }
        }
        Billow[] billows=new Billow[WorkingQuads];
        Depth[] smokeOrder=new Depth[WorkingQuads], smokeScratch=new Depth[WorkingQuads];
        readonly int[] smokeOffsets=new int[256];
        int smokeCount, volumeSteps=-1;
        AirView smokeView;
        Vector3 smokeForward;
        float minRadius, smokeFade, smokeBudget, smokeArea;
        static readonly int Steps=Shader.PropertyToID("_VolumeSteps");
        internal static int SmokeSteps(int particles) => particles>=8 ? particles/2 : 0;
        internal static float SmokeFade(int particles,float zoom) =>
            SmokeSteps(particles)==0 ? 0 : Mathf.SmoothStep(1,0,Mathf.InverseLerp(38,65,zoom));

        void BeginSmoke(Vector3 forward,AirView air,float pixel)
        {
            smokeCount=0;
            smokeView=air;
            smokeForward=forward;
            smokeFade=SmokeFade(Particles,air.Height);
            int steps=SmokeSteps(Particles);
            if (steps!=volumeSteps)
            {
                smoke.SetFloat(Steps,steps);
                volumeSteps=steps;
            }
            minRadius=smokeFade>0 ? pixel*8 : float.PositiveInfinity;
            // Bound marched quads in screen equivalents, fading to relief
            // before the budget runs out. All parcels still draw once.
            smokeArea=0;
            smokeBudget=air.Width*air.Height*Mathf.Lerp(.45f,2,smokeFade);
        }

        internal static float SmokeDetail(float radius,float minimum,float fade,ref float used,float budget)
        {
            if (radius<=minimum || used>=budget || fade<=0) return 0;
            float area=radius*radius;
            float left=Mathf.Clamp01((budget-used-area)/(.2f*budget));
            float size=Mathf.SmoothStep(0,1,(radius-minimum)/(.5f*minimum));
            used+=size*area;
            return fade*left*size;
        }

        // Keep airborne earth, the hot core and its smoke in the same
        // depth order. The separate solid sprite mesh draws before all smoke.
        void QueueBillow(in Billow b)
        {
            int index=smokeCount++;
            if (index==billows.Length)
            {
                System.Array.Resize(ref billows,index*2);
                System.Array.Resize(ref smokeOrder,index*2);
                smokeScratch=new Depth[billows.Length];
            }
            billows[index]=b;
            smokeOrder[index]=new Depth(Vector3.Dot(b.Center,smokeForward),index);
        }

        internal static float FlashDepth(Vector3 across,Vector3 rise,float minimum)
        {
            float extent=Mathf.Max(across.sqrMagnitude,rise.sqrMagnitude);
            return extent<minimum*minimum ? 0 : Mathf.Clamp(.38f*Mathf.Sqrt(extent),.045f,.8f);
        }

        void FlashPuff(Vector3 at,Vector3 across,Vector3 rise,Color low,Color? high=null)
        {
            // A negative phase on a flat puff is its soft intersection depth.
            float depth=FlashDepth(across,rise,minRadius);
            QueueBillow(new Billow { Center=at, Across=across, Rise=rise, Low=low, High=high ?? low, Phase=-depth });
        }

        void Incandescent(Vector3 at,Vector3 across,Vector3 rise,float heat,float opacity)
        {
            // Flat phases below -1 carry temperature in red and the same optional soft depth.
            var tint=new Color(heat,0,0,opacity);
            QueueBillow(new Billow { Center=at, Across=across, Rise=rise, Low=tint, High=tint,
                Phase=-2-FlashDepth(across,rise,minRadius) });
        }

        void Volume(Vector3 center,float radius,Color low,Color high,int seed,float age,bool impact=false)
        {
            int turn=seed&(PuffCount-1);
            if (low.maxColorComponent>1)
            {
                FlashPuff(center,puffRight[turn]*radius,puffUp[turn]*radius,(low+high)*.5f);
                return;
            }
            float detail=SmokeDetail(radius,minRadius,smokeFade,ref smokeArea,smokeBudget);
            // Cull after accounting for detail so panning cannot re-light a later plume.
            if (!smokeView.Contains(center,radius)) return;
            // Anchor turbulence to the moving parcel. Neither a camera turn
            // nor the wall clock can advance it while the field is paused.
            // Wind uses the sign to erode the outline of impact smoke only.
            float phase=turn*1.71f+age*.38f;
            QueueBillow(new Billow { Center=center, Radius=radius, Detail=detail, Low=low, High=high, Phase=impact ? -1-phase : phase });
        }

        void DrawSmoke(Vector3 right,Vector3 up)
        {
            Depth.Sort(smokeOrder,smokeCount,smokeScratch,smokeOffsets);
            for (int i=0;i<smokeCount;i++)
            {
                ref readonly var b=ref billows[smokeOrder[i].Index];
                if (b.Clump)
                {
                    // Two facets share a ridge that rolls across the chunk.
                    var rim=new ClodRim(b.Center,b.Across,b.Rise,b.Phase);
                    var shade=b.Low*.51f;
                    shade.a=b.Low.a;
                    vertices.Add(new(rim.A,shade,new(.31f,.4f,0,0)));
                    vertices.Add(new(rim.B,b.Low,new(.33f,.62f,0,0)));
                    vertices.Add(new(rim.C,b.Low,new(.48f,.69f,0,0)));
                    vertices.Add(new(rim.F,shade,new(.54f,.32f,0,0)));
                    vertices.Add(new(rim.F,b.Low,new(.54f,.32f,0,0)));
                    vertices.Add(new(rim.C,b.High,new(.48f,.69f,0,0)));
                    vertices.Add(new(rim.D,b.High,new(.69f,.57f,0,0)));
                    vertices.Add(new(rim.E,b.Low,new(.65f,.4f,0,0)));
                    continue;
                }
                var edge=b.Radius>0 ? right*b.Radius : b.Across;
                var rise=b.Radius>0 ? up*b.Radius : b.Rise;
                Vapour(b.Center-rise,edge,b.Center+rise,edge,b.Low,b.High,b.Radius,b.Phase,b.Detail);
            }
        }

        void Drone(Vector3 center,float pixel,Vector3 right,Vector3 up,Vector3 toward,
            Section team,bool scouting,float fraction)
        {
            var shell=new Color(.045f,.054f,.058f);
            var rim=new Color(.34f,.39f,.4f);
            var lamp=scouting ? new Color(.32f,.89f,1) : new Color(1,.54f,.12f);
            float rotorSpeed=Skirmish.DroneRotorSpeed(Mathf.Lerp(team.PreviousFlight,team.Flight,fraction));
            var lean=Vector2.Lerp(team.PreviousDroneLean,team.DroneLean,fraction)*(rotorSpeed/VehicleLibrary.DroneRotorHz);
            float yaw=Mathf.LerpAngle(team.PreviousDroneYaw,team.DroneYaw,fraction);
            var heading=Quaternion.FromToRotation(Vector3.up,lean.World(1))*Quaternion.AngleAxis(yaw,Vector3.up);
            float size=Mathf.Clamp(pixel*18,1,4.8f);
            var across=heading*Vector3.right*size;
            var ahead=heading*Vector3.forward*size;
            if (pixel>.125f)
            {
                // At overview zoom individual blades are smaller than a pixel.
                Streak(center-across*.23f,center+across*.23f,toward,.06f*size,shell,shell);
                Streak(center-ahead*.19f,center+ahead*.19f,toward,.065f*size,shell,lamp);
                var x=right*(.085f*size);
                var y=up*(.055f*size);
                Quad(center-x,center+y,center+x,center-y,rim,shell);
                return;
            }
            var normal=heading*Vector3.up;
            float arm=VehicleLibrary.DroneMotorDiagonal*.5f;
            float span=VehicleLibrary.DroneUnfoldedWidth*.5f-VehicleLibrary.DroneMotorRadius;
            float reach=Mathf.Sqrt(arm*arm-span*span);
            var a=across*(VehicleLibrary.DroneRotorDiameter*.5f);
            var b=ahead*(VehicleLibrary.DroneRotorDiameter*.5f);
            // Two blades fill a disc in a 1/30 s exposure. Solid blades would strobe in flight.
            float blur=Mathf.SmoothStep(0,1,rotorSpeed*2/30);
            var disc=new Color(.16f,.19f,.2f,.12f*blur);
            var root=new Color(.08f,.09f,.1f,.48f*blur);
            float spin=Mathf.Lerp(team.PreviousRotorTurns,team.RotorTurns,fraction)*(2*Mathf.PI)+team.Id;
            for (int i=0;i<4;i++)
            {
                var fore=i%2==0 ? ahead : -ahead;
                var motor=center+(i<2 ? across : -across)*span+fore*reach;
                var hub=motor+normal*(.04f*size);
                Streak(motor,center+fore*.056f,toward,.017f*size,shell,rim);
                Streak(motor,hub,toward,VehicleLibrary.DroneMotorRadius*size,shell,rim);
                for (int j=0;j<4;j++)
                {
                    Quad(hub,hub+a,hub+(a+b)*.7071f,hub+b,root,disc,disc,disc);
                    (a,b)=(b,-a);
                }
                if (blur>=1) continue;
                float angle=(i==0 || i==3 ? spin : -spin)+i*1.17f;
                var blade=a*Mathf.Cos(angle)+b*Mathf.Sin(angle);
                var chord=Vector3.Cross(normal,blade)*.07f;
                var tint=new Color(.11f,.13f,.14f,1-blur);
                Quad(hub-blade-chord,hub-blade+chord,hub+blade+chord,hub+blade-chord,tint,tint);
            }
            // Use the folded envelope for the centre body.
            var nose=center+ahead*(VehicleLibrary.DroneFoldedLength*.5f);
            var tail=center-ahead*(VehicleLibrary.DroneFoldedLength*.5f);
            var side=across*(VehicleLibrary.DroneFoldedWidth*.5f);
            var crown=normal*(.034f*size);
            var flank=Vector3.Dot(across,toward)<0 ? side : -side;
            bool front=Vector3.Dot(ahead,toward)<0;
            var end=front ? nose : tail;
            var width=front ? side*.72f : side;
            Quad(end-width-crown,end+width-crown,end+width+crown,end-width+crown,shell,shell);
            Quad(tail+flank-crown,nose+flank*.72f-crown,nose+flank*.72f+crown,tail+flank+crown,shell,shell);
            Quad(tail-side+crown,tail+side+crown,nose+side*.72f+crown,nose-side*.72f+crown,shell,rim);
            if (front) Streak(nose,nose-crown*1.45f,toward,.028f*size,rim,shell);
            var beacon=nose+crown;
            float radius=Mathf.Max(pixel,.014f*size);
            Quad(beacon-right*radius,beacon+up*radius,beacon+right*radius,beacon-up*radius,lamp,lamp);
        }

        // a and b take the first colour, c and d the second: a streak fades to its tail.
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color first,Color second) => Quad(a,b,c,d,first,first,second,second);

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color ca,Color cb,Color cc,Color cd)
        {
            sparks.Add(new(a,ca)); sparks.Add(new(b,cb)); sparks.Add(new(c,cc)); sparks.Add(new(d,cd));
        }

        void Streak(Vector3 tail,Vector3 head,Vector3 toward,float width,Color cold,Color lit)
        {
            var side=Vector3.Cross(head-tail,toward);
            if (side.sqrMagnitude<1e-10f) side=Vector3.Cross(Vector3.up,toward);
            side=side.normalized*width;
            Quad(tail-side*.4f,tail+side*.4f,head+side,head-side,cold,lit);
        }

        float Noise()
        {
            noise^=noise<<13; noise^=noise>>17; noise^=noise<<5;
            return (noise&0xffffff)/16777216f;
        }

        Vector3 Scatter() => new Vector3(Noise()*2-1,Noise()*2-1,Noise()*2-1);

        // A random direction along the ground, up to a metre long.
        Vector3 Spread()
        {
            float a=Noise()*6.2832f, r=Mathf.Sqrt(Noise());
            return new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r);
        }

        static Color Soil(float alpha) => new Color(.58f,.46f,.32f,alpha);

        internal static Color Tracer(int side) => side switch
        {
            1=>new Color(1.9f,1.18f,.3f),
            2=>new Color(1.61f,1.94f,.77f),
            -2=>new Color(2,.36f,.16f),
            -1=>new Color(2,.62f,.2f),
            _=>Spark
        };

        // A belt round follows a live flight, but carries no shell effects.
        internal static bool HeavyRound(in Shot shot) => shot.Travelling && shot.Weapon!=Weapon.MountedGun;

        internal static bool TracerRound(in Shot shot)
        {
            // A two-tick feed visits each fifth tick once per five rounds, even on a moving mount.
            if (shot.Weapon==Weapon.MountedGun) return (shot.Tick+shot.Side)%5==0;
            if (shot.Weapon is not (Weapon.Rifle or Weapon.Machinegun)) return true;
            // Shooter IDs vary by viewer. Stagger belts by the recorded firing position
            // and slot, advancing once per burst interval even on a skipped frame.
            int phase=shot.Slot+shot.Side+Mathf.FloorToInt(shot.Muzzle.x*.25f)+2*Mathf.FloorToInt(shot.Muzzle.z*.25f);
            return (shot.Tick/Person.BurstInterval+phase)%(shot.Weapon==Weapon.Machinegun ? 3 : 5)==0;
        }

        static bool InView(Camera camera,Vector3 point)
        {
            var v=camera.WorldToViewportPoint(point);
            return v.x>-.25f && v.x<1.25f && v.y>-.3f && v.y<1.3f;
        }

        bool InRiver(Vector3 point)
        {
            var p=point.Ground();
            // River mesh is at y=0; Natural includes the raised bridge decks.
            return point.y<.25f && map.Shore(p)<1.28f && map.Natural(p)<0;
        }

        // A blast close to the middle of a close view jolts it.
        void Shake(Camera camera,Vector3 at,float strength,float reach=0)
        {
            var v=camera.WorldToViewportPoint(at);
            if (v.z<=0 || v.x<0 || v.x>1 || v.y<0 || v.y>1) return;
            float off=new Vector2((v.x-.5f)*camera.aspect,v.y-.5f).magnitude;
            Jolt=Mathf.Max(Jolt,ShakeStrength(off,camera.orthographicSize,strength,reach));
        }

        internal static float ShakeStrength(float off,float zoom,float strength,float reach)
        {
            float falloff=1-Mathf.SmoothStep(0,1,off/.95f);
            // A shell at the same screen offset is farther from the camera's
            // focus when zoomed out. Keep the centre kick local to the burst.
            if (reach>0)
            {
                strength=Mathf.Min(1,strength);
                falloff*=1-Mathf.SmoothStep(0,1,off*2*zoom/reach);
            }
            return Mathf.Min(1,strength*falloff);
        }

        // A tracked shot can land at fraction 1. A burst may first become
        // visible on the next tick at fraction 0, at the same display time.
        internal readonly struct FrameEvents
        {
            readonly int previous,now;
            readonly float before,tick;

            internal FrameEvents(int previous,float before,int now,float tick)
            {
                this.previous=previous;
                this.before=before;
                this.now=now;
                this.tick=tick;
            }

            internal bool Changed => previous!=now || Mathf.FloorToInt(tick)>Mathf.FloorToInt(before);
            internal bool Published(int at) => previous>=0 && at>previous && at<=now;
            internal bool Launch(int at) => previous<0 || now<previous ? at==now : Published(at);
            internal bool Landing(int at) => previous>=0 && at>before && at<=tick;
            // Travelling rounds can change contact even on their last tick.
            internal bool Impact(in Shot shot) => shot.Strike!=Strike.Pass &&
                (shot.Travelling ? Published(shot.LandingTick) : Landing(shot.LandingTick));
            internal bool Burst(in Shell round,bool reveal) => (round.Burst || reveal) && Published(round.Explosion);
        }

        void Spawn(Camera camera,Skirmish game,float tick,FieldView view)
        {
            int previous=firedThrough;
            var events=new FrameEvents(previous,lastTick,game.Ticks,tick);
            firedThrough=game.Ticks;
            lastTick=tick;
            if (!events.Changed) return;
            var shots=view.ShotPoses;
            for (int i=0; i<shots.Count; ++i)
            {
                var shot=shots[i];
                int lands=shot.LandingTick;
                bool fire=events.Launch(shot.Tick) && view.ShowsLaunch(shot);
                bool land=events.Impact(shot);
                bool wake=!shot.DepartureOnly && shot.Weapon==Weapon.Launcher && previous>=0 && previous<lands && previous<game.Ticks &&
                    game.Ticks>shot.Tick && view.ShowsLaunch(shot);
                if (!fire && !land && !wake) continue;
                // The air feed can hide a launch that was visible to a ground observer.
                if (shot.Weapon==Weapon.MountedGun && shot.Seen && !view.ShowsLaunch(shot)) shot=new Shot(shot);
                var rig=view.ShotRig(shot);
                var from=view.LaunchPoint(shot,rig,out _,sampleTip:false);
                FieldView.VehicleRig hull=null;
                var normal=Vector3.zero;
                var contact=shot.Impact;
                if (shot.StruckVehicle>=0) hull=view.HullContact(shot,from,out contact,out normal);
                if (rig!=null || hull!=null || from!=shot.Muzzle) shot=new Shot(shot,from,contact);
                if (fire)
                {
                    Fired(camera,shot,rig);
                    if (rig!=null && rig.Track>0 && HeavyRound(shot) && InView(camera,rig.Turret.position))
                        SettleDust(rig,shot.Tick,shot.Weapon==Weapon.Cannon);
                }
                if (wake && (InView(camera,shot.Muzzle) || InView(camera,shot.Impact)))
                    RocketWake(shot,Mathf.Max(previous,shot.Tick),Mathf.Min(game.Ticks,lands));
                if (land) Landed(camera,view,shot,lands,hull,normal);
            }
            var rounds=view.GrenadePoses;
            for (int i=0; i<rounds.Count; ++i)
                if (events.Published(rounds[i].Explosion))
                    Blast(camera,rounds[i].Landing,rounds[i].Explosion,BlastCharge.Grenade.Scale,BlastCharge.Grenade.PressureRadius);
            var shells=view.RevealEnemies ? game.AllShells : game.Shells;
            for (int i=0; i<shells.Count; ++i)
            {
                var round=shells[i];
                if (events.Launch(round.Tick) && ShowsTube(game,view,round)) Thump(camera,round);
                if (!round.Smoke && events.Burst(round,view.RevealEnemies))
                    Blast(camera,round.Landing,round.Explosion,ShellSize(round),round.Charge.PressureRadius,shell:round.Charge);
            }
        }

        static bool ShowsTube(Skirmish game,FieldView view,in Shell round) =>
            round.Flight>0 && (round.Launch || view.RevealEnemies) && (!view.AirFeed || game.AirSeesPoint(round.Muzzle));

        static Vector3 Tube(in Shell round) =>
            round.Landing==default ? Vector3.up : (round.At(round.Tick+1)-round.Muzzle).normalized;

        // The two ends are reported independently. Never infer a path from a
        // muzzle alone or draw a line back to an unwitnessed gun.
        const float BoostTime=.56f;
        internal static bool ShellTrace(in Shell shell,float tick) =>
            shell.Muzzle!=default && shell.Landing!=default && tick>=shell.Tick && tick<shell.Explosion;

        // Exhaust clears the back of the launcher on the physical rail angle.
        // The shell itself follows the simulated arc, including dispersion.
        internal static Vector3 Exhaust(in Shell round,out Vector3 axis)
        {
            var mount=Skirmish.BatteryMount(round.Source);
            float angle=mount.elevation*Mathf.Deg2Rad;
            axis=(round.Landing-round.Muzzle).Ground().normalized.World(0)*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle);
            return round.Muzzle-axis*(mount.length+.4f);
        }

        void Thump(Camera camera,in Shell round)
        {
            var tip=round.Muzzle;
            if (!InView(camera,tip)) return;
            var along=Tube(round);
            float born=round.Tick;
            bool heavy=round.Source==Role.Sokol;
            if (Profile.RocketBattery(round.Source) && ShellTrace(round,born))
            {
                var rear=Exhaust(round,out var axis);
                // Each parcel is born as the motor passes it, even at 4x.
                int count=camera.orthographicSize>45 ? 12 : 28;
                for (int i=0;i<count;i++)
                {
                    float t=(i+Noise()*.6f)/count;
                    float when=born+t*BoostTime/Skirmish.Step;
                    // Lift the old trail clear of the next rail in a sustained ripple.
                    var drift=Scatter()*1.85f+Vector3.up*2.5f-along*(2-t);
                    Cloud(round.At(when),drift,when,1.65f-.45f*t+Noise()*.28f,.53f+Noise()*.15f,
                        .92f-t*.32f,1.25f,new Color(.84f,.82f,.76f,.49f-.18f*t));
                }
                for (int i=0;i<5;i++)
                    Cloud(rear-axis*Noise(),-axis*(4+Noise()*5)+Scatter()*2,born,1.25f+Noise()*.65f,
                        .56f,1.15f,3,new Color(.56f,.51f,.43f,.44f));
                Kick(rear-axis*3,born,11,8,.65f,Soil(.72f));
                Shake(camera,tip,.55f);
                return;
            }
            if (heavy && ShellTrace(round,born))
            {
                var lateral=Vector3.Cross(Vector3.up,along).normalized;
                for (int i=-1;i<=1;i+=2)
                {
                    var jet=lateral*(i*13f)-along*1.6f;
                    Cloud(tip,jet,born,3.1f,.85f,1.6f,2.5f,new Color(.66f,.61f,.52f,.74f));
                    FireBurst(camera,tip+jet*.04f,jet,born,.85f);
                }
            }
            float size=heavy ? 1.45f : round.Source==Role.Badger ? .91f : .56f;
            FireBurst(camera,tip+along*.42f,along*7,born,size);
            for (int i=0;i<5;i++)
                Cloud(tip+along*Noise(),along*(2+Noise()*8)+Spread()*3,born,2.3f+Noise(),.56f*size,
                    1.16f*size,2,new Color(.72f,.69f,.63f,.56f));
            Kick(tip,born,heavy ? 18 : 10,8*size,.6f*size,Soil(.72f));
            Shake(camera,tip,size*.83f);
        }

        // A column thins its individual fans at draw time. For single
        // particles a discarded mote goes to a spare that is never drawn.
        Mote spare;

        ref Mote Add(Kind kind,Vector3 at,Vector3 velocity,float born,float life,float size,Color tint)
        {
            if (kind!=Kind.Column && Particles<12 && Noise()*12>=Particles)
            {
                spare=default;
                return ref spare;
            }
            if (moteCount==motes.Length) System.Array.Resize(ref motes,moteCount*2);
            ref var m=ref motes[moteCount++];
            m=default;
            m.Kind=kind; m.At=at; m.Velocity=velocity; m.Born=born; m.Life=life; m.Size=size; m.Tint=tint;
            m.Land=float.MaxValue;
            m.Turn=(byte)(Noise()*PuffCount);
            return ref m;
        }

        // Sample the gesture clock directly so pausing or changing view
        // never spawns a backlog of puffs or advances the effects RNG.
        internal void Cigarette(Vector3 mouth,Vector3 hand,Vector3 forward,Vector3 toward,
            float pixel,float seconds,float pull,float weight)
        {
            float fade=weight*(1-Mathf.InverseLerp(.016f,.045f,pixel));
            var tip=hand+forward*.064f;
            float width=Mathf.Max(.005f,pixel*.48f);
            var paper=new Color(.74f,.68f,.53f,.86f*fade);
            Streak(hand,tip,toward,width,paper,paper);
            var glow=new Color(1.2f+pull*2,.32f+pull*.35f,.07f,fade);
            Streak(tip,tip+forward*.013f,toward,width*1.35f,glow,glow);
            float elapsed=seconds%6-2.25f;
            for (int i=0;i<6;i++)
            {
                float age=elapsed-i*.105f;
                if (age<=0 || age>=2.3f) continue;
                float spread=1-Mathf.Exp(-age*3);
                var at=mouth+forward*(.11f+.36f*spread)+Vector3.up*(.22f*age)+Wind*(.24f*age*age);
                float size=.045f+.105f*age;
                float alpha=.29f*fade*spread*(1-age/2.3f);
                Puff(at,puffRight[i]*size,puffUp[i]*size,new Color(.78f,.81f,.83f,alpha));
            }
        }

        // Smoke or dust that slows as it spreads and drifts with the wind.
        void Cloud(Vector3 at,Vector3 velocity,float born,float life,float size,float grow,float drag,Color tint)
        {
            ref var m=ref Add(Kind.Puff,at,velocity,born,life,size,tint);
            m.Grow=grow;
            m.Drag=drag;
        }

        const float ClodRadius=.56f;
        // Resolve only visible loose particles. The floor at the source is a
        // launch constraint, never a horizontal plane across the whole field.
        void Clod(Vector3 at,Vector3 velocity,float born,float floor,float size,Color tint,float rest=.35f,Kind kind=Kind.Chip)
        {
            ref var m=ref Add(kind,at,velocity,born,rest,size,tint);
            if (m.Life<=0) return;
            m.Fall=9.8f;
            LandClod(ref m,rest,floor);
        }

        void LandClod(ref Mote m,float rest,float floor=float.NegativeInfinity)
        {
            const float lifetime=8;
            Land(ref m,floor,m.Size*ClodRadius,lifetime);
            m.Life=Mathf.Min(lifetime,m.Land+(m.Bounce.Wet ? 0 : rest));
        }

        // A spark or fragment, drawn as the streak it leaves in `trail` seconds.
        void Ember(Vector3 at,Vector3 velocity,float born,float life,float fall,float floor,float trail,Color tint)
        {
            ref var m=ref Add(Kind.Spark,at,velocity,born,life,0,tint);
            m.Fall=fall; m.Trail=trail;
            if (m.Life<=0) return;
            if (fall==0)
            {
                // A reflected streak stops at the next solid. Its tail can still catch up.
                m.Land=RicochetFlight(map,at,velocity,life);
                return;
            }
            Land(ref m,floor,.008f,life);
            if (m.Bounce.Wet) m.Life=m.Land;
        }

        void Land(ref Mote m,float floor,float radius,float limit)
        {
            m.At.y=Mathf.Max(m.At.y,floor+radius);
            m.Bounce=new Debris(map,impactSurface,m.At,m.Velocity,m.Fall,radius,limit);
            m.Land=m.Bounce.Stop;
        }

        // Once detached, a piece no longer follows the rocking body. Solve
        // both contacts once, retaining the same path over pauses and zooms.
        internal readonly struct TumblingPiece
        {
            readonly Vector3 start,velocity;
            public readonly Debris Flight;
            public TumblingPiece(Battlefield field,LandingSurface surface,Vector3 at,Vector3 speed,float resilience,float lifetime=2)
            {
                start=at;
                velocity=speed;
                Flight=new Debris(field,surface,at,speed,9.8f,.037f,lifetime,resilience);
            }
            public Vector3 At(float age) => Flight.Where(start,velocity,9.8f,age);
        }

        // Solve once at emission. Evaluating the two arcs at a game-clock age
        // takes no terrain queries and gives the same pose after a skipped frame.
        internal readonly struct Debris
        {
            public readonly float Hit,Stop;
            public readonly bool Wet;
            public readonly Vector3 Normal,Contact;
            readonly Vector3 rebound,rest;

            public Debris(Battlefield field,LandingSurface surface,Vector3 at,Vector3 velocity,
                float fall,float radius,float limit,float resilience=1)
            {
                // An arc that outlives the piece has no new surface to align to.
                Normal=Vector3.up;
                Hit=Landing(field,surface,at,velocity,fall,radius,limit,out Contact,ref Normal,out bool water);
                Wet=water;
                Stop=Hit;
                rest=Contact;
                rebound=Vector3.zero;
                if (water || Hit>=limit) return;

                // Lose the normal impulse to compression, and part of the
                // tangent to friction. Hard decking skips, damp soil sticks.
                var spot=Contact.Ground();
                bool hard=field.Bridge(spot) || field.OnRoad(spot);
                float elasticity=resilience*(hard ? .36f : field.Shore(spot)<1.38f ? .07f : .21f);
                velocity.y-=fall*Hit;
                float incoming=-Vector3.Dot(velocity,Normal);
                if (incoming*elasticity<.235f) return;
                var tangent=velocity+Normal*incoming;
                float loss=(hard ? .19f : .41f)*incoming;
                rebound=Normal*(incoming*elasticity)+Vector3.MoveTowards(tangent,Vector3.zero,loss);
                Stop=Hit+Landing(field,surface,Contact,rebound,fall,radius,limit-Hit,out rest,ref Normal,out water);
                Wet=water;
            }

            public Vector3 Where(Vector3 at,Vector3 velocity,float fall,float age)
            {
                if (age>=Stop) return rest;
                return age<Hit ? Arc(at,velocity,fall,age) : Arc(Contact,rebound,fall,age-Hit);
            }

            internal bool Settled(float age,out Vector3 point)
            {
                point=rest;
                return !Wet && age>=Stop;
            }

            internal bool GroundMoved(Battlefield field,LandingSurface surface,float radius)
            {
                var spot=rest.Ground();
                if (!field.NearExcavation(spot,1)) return false;
                surface.SampleImpact(field,spot,field.CutWeight(spot));
                float height=surface.Support(rest,radius,out var normal);
                return Mathf.Abs(height-rest.y)>.002f || Vector3.Dot(normal,Normal)<.999f;
            }

            // Use the last arc. A vertical drop can skip downhill after contact.
            internal Quaternion RestingFrame(Vector3 velocity,float fall)
            {
                bool bounced=Stop>Hit;
                if (bounced) velocity=rebound;
                velocity.y-=fall*(bounced ? Stop-Hit : Stop);
                var side=Vector3.Cross(velocity,Normal);
                if (side.sqrMagnitude<.0001f)
                    side=Vector3.Cross(Mathf.Abs(Normal.x)<.9f ? Vector3.right : Vector3.forward,Normal);
                return Quaternion.LookRotation(-Normal,side);
            }

            static Vector3 Arc(Vector3 at,Vector3 velocity,float fall,float t)
            {
                var p=at+velocity*t;
                p.y-=.5f*fall*t*t;
                return p;
            }

            static float Landing(Battlefield field,LandingSurface surface,Vector3 at,Vector3 velocity,
                float fall,float radius,float limit,out Vector3 point,ref Vector3 normal,out bool water)
            {
                // Sweep horizontally in less than a terrain cell. Sample the
                // costly triangle patch only near contact, including when a
                // rising particle encounters an uphill bank before its apex.
                float step=.29f/Mathf.Max(.7f,velocity.Ground().magnitude);
                for (float lo=0;lo<limit;lo+=step)
                {
                    float hi=Mathf.Min(limit,lo+step);
                    point=Arc(at,velocity,fall,hi);
                    var p=point.Ground();
                    float cut=field.CutWeight(p);
                    if (point.y>Mathf.Max(0,field.Natural(p)+Battlefield.Deformation(cut))+.28f+radius) continue;
                    surface.SampleImpact(field,p,cut);
                    if (point.y>Floor(point,out _,out _)) continue;
                    // The interval is at most 29 cm and lies in this patch.
                    for (int i=0;i<8;i++)
                    {
                        float mid=.5f*(lo+hi);
                        point=Arc(at,velocity,fall,mid);
                        if (point.y>Floor(point,out _,out _)) lo=mid;
                        else hi=mid;
                    }
                    point=Arc(at,velocity,fall,hi);
                    point.y=Floor(point,out normal,out water);
                    return hi;
                }
                point=Vector3.zero;
                water=false;
                return float.PositiveInfinity;

                float Floor(Vector3 q,out Vector3 n,out bool wet)
                {
                    float y=surface.Support(q,radius,out n);
                    wet=y<radius && field.Shore(q.Ground())<1.28f;
                    if (!wet) return y;
                    n=Vector3.up;
                    return radius;
                }
            }
        }

        internal static float RicochetFlight(Battlefield field,Vector3 at,Vector3 velocity,float life) =>
            life*ShotPath.First(field,at,at+velocity*life).Time;

        // The glint and its after-ring share the witnessed angle of incidence.
        internal static bool Glances(in Shot shot) => shot.ImpactNormal!=default &&
            Mathf.Abs(Vector3.Dot(shot.ImpactTangent.normalized,shot.ImpactNormal))<.5f;

        // A glancing round goes on as a short bright streak.
        void Ricochet(Vector3 at,Vector3 along,Vector3 normal,float born,int side)
        {
            var off=Outward(Vector3.Reflect(along,normal)+Scatter()*.45f+Vector3.up*.25f,normal).normalized;
            Ember(at+normal*.01f,off*(45+Noise()*25),born,.12f+Noise()*.06f,0,0,.05f,Tracer(side));
        }

        void Fired(Camera camera,in Shot shot,FieldView.VehicleRig rig)
        {
            bool rocket=shot.Weapon==Weapon.Launcher;
            if (!InView(camera,shot.Muzzle) && !(rocket && InView(camera,shot.Impact))) return;
            var along=shot.Impact-shot.Muzzle;
            along=rig!=null && !shot.Anchored ? rig.Bore : along.sqrMagnitude>.01f ? along.normalized : Vector3.forward;
            float born=shot.Tick;
            switch (shot.Weapon)
            {
                case Weapon.Cannon:
                    // A heavy round: a big rolling cloud out of the muzzle, the
                    // blast throwing up the dust all round the tank, a hard jolt.
                    Cloud(shot.Muzzle+along*1.4f,along*4.2f+Vector3.up*.5f,born,2.9f,.45f,.94f,2,new Color(.7f,.69f,.66f,.48f));
                    Cloud(shot.Muzzle+along*.6f,along*1.6f+Vector3.up*.3f,born,3,.3f,.8f,2.4f,new Color(.62f,.6f,.57f,.36f));
                    if (camera.orthographicSize<34)
                    {
                        var lateral=Vector3.Cross(Vector3.up,along).normalized;
                        for (int i=0;i<Particles;i++)
                        {
                            var jet=along*(2+Noise()*5)+lateral*((i%2==0 ? 1 : -1)*(2+Noise()*4))+Scatter();
                            Cloud(shot.Muzzle+jet*.08f,jet+Vector3.up*.8f,born,1+Noise(),.18f,.85f,3,new Color(.52f,.48f,.42f,.29f));
                            Ember(shot.Muzzle,jet*2.7f,born,.08f+.11f*Noise(),9,shot.Muzzle.y-1,.022f,new Color(3,1.38f,.27f,.85f));
                        }
                    }
                    FireBurst(camera,shot.Muzzle+along*.88f,along*5,born,.91f);
                    Kick(shot.Muzzle,born,12,7.5f,.57f,Soil(.65f));
                    Shake(camera,shot.Muzzle,1);
                    return;
                case Weapon.Autocannon:
                    Cloud(shot.Muzzle+along*.6f,along*2+Vector3.up*.35f,born,1.8f,.12f,.5f,2.3f,new Color(.7f,.69f,.66f,.28f));
                    FireBurst(camera,shot.Muzzle+along*.58f,along*3,born,.43f);
                    Kick(shot.Muzzle,born,5,3.2f,.26f,Soil(.42f));
                    Shake(camera,shot.Muzzle,.42f);
                    return;
                case Weapon.Launcher:
                    Launch(shot,along,born);
                    if (InView(camera,shot.Muzzle))
                    {
                        Kick(shot.Muzzle-along*1.7f,born,5,3,.21f,Soil(.34f));
                        Shake(camera,shot.Muzzle,.7f);
                    }
                    return;
                default:
                {
                    // A brief jet shears away from a slower wisp. Keep bursts
                    // translucent so several people can share the same cover.
                    bool mounted=shot.Weapon==Weapon.MountedGun;
                    bool gun=mounted || shot.Weapon==Weapon.Machinegun;
                    var drift=Vector3.up*(.29f+.32f*Noise())+Scatter()*.22f;
                    Cloud(shot.Muzzle+along*.16f,along*(mounted ? 1.65f : .87f)+drift,born,(gun ? 1.1f : .73f)+.28f*Noise(),.05f,.38f,1.6f,
                        new Color(.62f,.64f,.66f,gun ? .22f : .16f));
                    if (camera.orthographicSize<16 && Particles>=8)
                        Cloud(shot.Muzzle+along*.32f,along*(2.3f+Noise())+drift,born,.45f,.085f,.58f,3.2f,
                            new Color(.72f,.72f,.69f,.3f));
                    if (mounted)
                    {
                        if (rig!=null && camera.orthographicSize<22) Eject(rig,born);
                        return;
                    }
                    if ((gun || shot.Weapon==Weapon.Rifle) && camera.orthographicSize<40 &&
                        MuzzlePatch(map,shot.Muzzle,along,out var patch) && !InRiver(patch))
                    {
                        var dust=SurfaceDust(patch.Ground(),born,Soil(gun ? .31f : .21f));
                        if (dust.a<=HalfAlphaStep) return;
                        var jet=along.Ground().World(0)*(gun ? 2.5f : 1.7f)+Vector3.up*.41f;
                        ref var puff=ref Add(Kind.Dust,patch,jet,born,gun ? .61f : .46f,.105f,dust);
                        puff.Grow=gun ? .58f : .44f;
                        puff.Drag=4;
                    }
                    return;
                }
            }
        }

        void Eject(FieldView.VehicleRig rig,float born)
        {
            // The gun faces local -Z. Brass and the freed link inherit the carrier's motion.
            var port=rig.Cradle.TransformPoint(-.105f,.015f,.115f);
            var carry=rig.SampleStep>0 ? rig.TravelStep.World(0)/rig.SampleStep : Vector3.zero;
            var velocity=rig.Cradle.TransformDirection(-3.6f-Noise(),1.1f+Noise()*.7f,.65f+Noise());
            Clod(port,carry+velocity,born+.35f,float.NegativeInfinity,.014f,new Color(.84f,.51f,.16f),.8f,Kind.Splinter);
            if (Particles>=8)
                Clod(port,carry+velocity*.8f+Vector3.up*.3f,born+.55f,float.NegativeInfinity,.015f,new Color(.19f,.17f,.14f));
        }

        // Reuse the existing smoke pool. A wide view needs only the core.
        void FireBurst(Camera camera,Vector3 center,Vector3 drift,float born,float size)
        {
            ref var core=ref Add(Kind.Ignition,center,drift,born,.21f,.58f*size,default);
            core.Grow=7*size;
            core.Drag=4;
            if (camera.orthographicSize>34) return;
            float turn=Noise()*6.2832f;
            int lobes=size<.6f ? 3 : 7;
            for (int i=0;i<lobes;i++)
            {
                float angle=turn+2.4f*i;
                var outward=new Vector3(Mathf.Cos(angle),.35f+Noise(),Mathf.Sin(angle));
                if (i==0) outward=Vector3.up;
                var velocity=drift+outward*(size*(2+Noise()*4));
                ref var m=ref Add(Kind.Flame,center+outward*(size*.17f),velocity,born+Noise()*.9f,
                    1.6f+size+Noise()*.8f,(.61f+.53f*Noise())*size,new Color(.13f,.112f,.101f,.76f));
                m.Drag=3.6f;
                m.Grow=.19f+size*(.24f+Noise()*.29f);
            }
        }

        internal static bool MuzzlePatch(Battlefield map,Vector3 muzzle,Vector3 along,out Vector3 ground)
        {
            ground=default;
            var spot=(muzzle+along*.38f).Ground();
            if (!map.Size.Inside(spot)) return false;
            ground=GroundPoint(map,spot);
            // A standing trench gun clears the floor but can skim the raised lip ahead.
            if (muzzle.y-ground.y>.65f && map.NearExcavation(spot,1))
            {
                spot+=along.Ground()*.52f;
                if (!map.Size.Inside(spot)) return false;
                ground=GroundPoint(map,spot);
            }
            float gap=muzzle.y-ground.y;
            return gap>=0 && gap<=.65f && !map.Bridge(spot) && map.StructureAt(spot,0)==null &&
                map.ClearWalls(muzzle,ground) && map.AboveGround(muzzle,ground);
        }

        Color SurfaceDust(Vector2 foot,float born,Color tint)
        {
            if (map.OnRoad(foot)) tint.a*=.5f;
            else if (snow!=null && map.CutWeight(foot)<.1f) tint=new Color(.83f,.91f,1,tint.a);
            else tint.a*=LooseDust(ContactWeather(foot,born*Skirmish.Step));
            return tint;
        }

        // The dust a gun's blast throws up around the vehicle.
        void Kick(Vector3 muzzle,float born,int count,float speed,float size,Color tint)
        {
            var foot=muzzle.Ground();
            landscape.Stir(foot,born,Mathf.Min(5,size*8));
            if (!map.Size.Inside(foot) || map.Bridge(foot)) return;
            var ground=GroundPoint(map,foot);
            if (InRiver(ground)) return;
            tint=SurfaceDust(foot,born,tint);
            float turn=Noise()*6.2832f;
            for (int k=0; k<count; ++k)
            {
                float a=turn+(k+Noise()*.6f)*6.2832f/count;
                var away=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                float radius=size*(.66f+Noise()*.69f);
                var spot=foot+away.Ground()*(.55f+Noise()*.68f);
                if (!map.Size.Inside(spot)) continue;
                var at=GroundPoint(map,spot);
                if (InRiver(at) || !map.ClearWalls(ground,at)) continue;
                ref var m=ref Add(Kind.Dust,at+Vector3.up*(.34f*radius),away*(speed+Noise()*speed*.5f)+Vector3.up*.47f,
                    born+Noise(),.68f+Noise()*.68f,radius,tint);
                m.Grow=radius*1.9f;
                m.Drag=3;
            }
        }

        // Sample the tip and its wake on the same clock, with a little lift
        // for the silhouette. Both must meet the original impact on its tick.
        internal static Vector3 RocketPoint(in Shot shot,float t) =>
            ShotPath.At(shot.Muzzle,shot.Impact,shot.Bend,t);

        void Launch(in Shot shot,Vector3 along,float born)
        {
            var rear=shot.Muzzle-along*1.6f;
            for (int k=0;k<5;k++)
                Cloud(rear-along*Noise()*.52f,-along*(3+Noise()*3)+Spread()*1.4f+Vector3.up*.4f,
                    born,.8f+Noise()*.6f,.17f,.85f,3,new Color(.68f,.64f,.57f,.36f));
        }

        // Emit smoke only behind the rocket. Future puffs scheduled at launch
        // could continue through a new wall or stop at a vanished one.
        void RocketWake(in Shot shot,int first,int last)
        {
            float begin=shot.Fraction(first-shot.Tick), end=shot.Fraction(last-shot.Tick);
            float length=Vector3.Distance(shot.Muzzle,shot.Impact);
            int count=Mathf.Min(78,Mathf.CeilToInt(length*2.25f));
            for (int k=Mathf.Max(1,Mathf.CeilToInt(begin*count));k<end*count;k++)
            {
                float t=Mathf.Min(end,(k+Noise()*.76f)/count);
                if (length*t<2) continue;
                float density=Noise();
                var drift=Scatter()*.47f+Vector3.up*(.09f+.31f*density);
                float born=Mathf.Lerp(first,last,Mathf.InverseLerp(begin,end,t));
                Cloud(RocketPoint(shot,t)+Scatter()*.09f,drift,born,
                    .7f+1.45f*density,.32f+.26f*Noise(),.38f+.4f*Noise(),1+Noise(),
                    new Color(.8f,.79f,.76f,.15f+.22f*density));
            }
        }

        void Landed(Camera camera,FieldView field,in Shot shot,float born,FieldView.VehicleRig hull,Vector3 face)
        {
            var point=shot.Impact;
            var along=shot.ImpactTangent;
            along=along.sqrMagnitude>.01f ? along.normalized : Vector3.forward;
            if (HeavyRound(shot))
            {
                Shell(camera,field,shot,point,along,born,hull,face);
                return;
            }
            bool shown=InView(camera,point);
            // A witnessed ricochet cannot identify an unseen gun.
            int side=field.ShowsLaunch(shot) ? shot.Side : 0;
            bool mounted=shot.Weapon==Weapon.MountedGun;
            if (mounted && side==0) along=-shot.ImpactNormal;
            switch (shot.Strike)
            {
                case Strike.Person:
                    if (shown) Cloud(point,Vector3.up*.35f-along*.3f,born,.5f,.06f,.32f,2.5f,new Color(.44f,.4f,.35f,.5f));
                    return;
                case Strike.Ground when shot.Material==CoverMaterial.Metal:
                case Strike.Armor:
                {
                    if (!shown || mounted && shot.StruckVehicle>=0 && hull==null) return;
                    var normal=face!=default ? face : shot.ImpactNormal==default ? -along : shot.ImpactNormal;
                    if (mounted && hull!=null && hull.ImpactTick==shot.LandingTick && hull.ContactTick!=shot.LandingTick)
                        MarkHull(hull,shot,normal,.075f);
                    MetalSpray(point,along,normal,born);
                    if (mounted ? side!=0 && Glances(shot) : Noise()<.5f) Ricochet(point,along,normal,born,side);
                    Cloud(point,Vector3.up*.3f,born,mounted ? .38f : .8f,.08f,.4f,2,new Color(.3f,.28f,.26f,mounted ? .26f : .45f));
                    return;
                }
                case Strike.Wall:
                {
                    if (!WallMark(field,shot,0,out var at,out var normal))
                    {
                        Dirt(point,along,born,shown,side,shot.ImpactNormal,CoverMaterial.Stone,mounted);
                        return;
                    }
                    if (!shown) return;
                    float floor=map.Elevation(at.Ground());
                    var plaster=new Color(.7f,.66f,.58f,1);
                    for (int k=0; k<4; ++k)
                        Clod(at+normal*.05f,normal*(1+Noise()*1.4f)+Vector3.up*(.6f+Noise()*1.6f)+Scatter()*.5f,born,floor,.04f+Noise()*.025f,plaster);
                    Cloud(at+normal*.12f,normal*.9f+Vector3.up*.12f,born,(mounted ? .68f : 1.5f)+Noise()*.5f,
                        .16f,.6f,2.4f,new Color(.72f,.68f,.6f,mounted ? .38f : .6f));
                    if (Noise()<.3f)
                        for (int k=0; k<2; ++k)
                        {
                            var exit=Outward(Vector3.Reflect(along,normal)+Scatter()*.6f,normal);
                            Ember(at+normal*.025f,exit.normalized*(3+Noise()*4),born,.15f+Noise()*.12f,9.8f,floor,.03f,Spark);
                        }
                    if (mounted ? side!=0 && Glances(shot) : Noise()<.2f) Ricochet(at,along,normal,born,side);
                    return;
                }
                default:
                    Dirt(point,along,born,shown,side,shot.ImpactNormal,shot.Material,mounted);
                    return;
            }
        }

        static float ShellSize(in Shot shot) => shot.Charge?.Scale ?? (shot.Weapon==Weapon.Cannon ? .7f : .5f);
        // Scale the plume and its light together, leaving the pressure radius alone.
        internal static float ShellSize(in Shell shell) => shell.Charge.Scale*(shell.Hellfire ? 1.6f : shell.Source switch
        {
            Role.Badger=>1.3f, Role.Sokol=>1.5f, Role.Branik or Role.Katyusha=>1.55f, _=>1
        });

        // A heavy round: high explosive on the ground, on people and on walls,
        // and on armour a piercing hit that leaves the vehicle smoking.
        void Shell(Camera camera,FieldView field,in Shot shot,Vector3 point,Vector3 along,float born,FieldView.VehicleRig hull,Vector3 face)
        {
            float size=ShellSize(shot);
            float reach=shot.Charge?.PressureRadius ?? 0;
            switch (shot.Strike)
            {
                case Strike.Armor:
                    if (!InView(camera,point)) return;
                    if (hull!=null) HullStrike(camera,shot,hull,face,along,born);
                    // A visible burst need not reveal a vehicle that has dropped out of sight.
                    else if (shot.Charge!=null && field.ShowsBlast(point)) Blast(camera,point,born,size,reach);
                    return;
                case Strike.Wall:
                    if (WallMark(field,shot,size,out var at,out var normal))
                    {
                        if (InView(camera,at)) Breach(at,normal,born,size);
                        Blast(camera,at,born,size*.8f,reach,normal);
                    }
                    // A roof or narrow ledge can stop the round without room for a decal.
                    else Blast(camera,point,born,size,reach,shot.ImpactNormal);
                    return;
                default:
                    if (shot.Material==CoverMaterial.Metal && InView(camera,point))
                        MetalSpray(point,along,shot.ImpactNormal,born);
                    var surface=shot.Material!=CoverMaterial.None ||
                        shot.Strike==Strike.Ground && point.y>map.ImpactFloor(point.Ground())+.15f;
                    Blast(camera,point,born,size,reach,surface ? shot.ImpactNormal : default);
                    return;
            }
        }

        void MetalSpray(Vector3 point,Vector3 along,Vector3 normal,float born)
        {
            float floor=map.Elevation(point.Ground());
            var bounce=Vector3.Reflect(along,normal);
            for (int k=0;k<6;k++)
            {
                var d=bounce+Scatter()*.72f+Vector3.up*.33f;
                d+=normal*Mathf.Max(0,.12f-Vector3.Dot(d,normal));
                Ember(point+normal*.025f,d.normalized*(5+Noise()*8),born,.14f+Noise()*.22f,9.8f,floor,.032f,Spark);
            }
        }

        // The impulse starts at the incoming face. Loose fragments keep
        // their world trajectories while hot metal moves with the hull.
        void HullStrike(Camera camera,in Shot shot,FieldView.VehicleRig hull,Vector3 normal,Vector3 along,float born)
        {
            bool burst=shot.Weapon==Weapon.Autocannon, rocket=shot.Weapon==Weapon.Launcher;
            float size=burst ? .48f : shot.Charge?.Scale ?? (rocket ? 1.12f : 1);
            var point=shot.Impact;
            var up=Vector3.ProjectOnPlane(Vector3.up,normal).normalized;
            if (up==Vector3.zero) up=Vector3.forward;
            var tangent=Vector3.Cross(up,normal);
            var spray=(normal*.77f+Vector3.Reflect(along,normal)*.55f+up*.65f).normalized;
            var lip=point+normal*.12f;
            Shockwave(point,born,size);
            Shake(camera,point,burst ? .53f : 1.4f,shot.Charge?.PressureRadius ?? 0);
            FireBurst(camera,lip,spray*(rocket ? 5 : 3),born,size*(rocket ? 1.26f : .86f));
            if (!burst || camera.orthographicSize<35)
                Kick(lip,born,burst ? 4 : 11,6*size,.68f*size,Soil(.44f));
            float floor=map.Elevation(point.Ground());
            int count=burst ? 10 : 24;
            for (int k=0;k<count;k++)
            {
                var d=spray+tangent*((Noise()-.5f)*2.65f)+up*(Noise()*1.7f-.8f);
                var velocity=d.normalized*((8+Noise()*14)*(.52f+.48f*size));
                Ember(lip,velocity,born,.21f+Noise()*.39f,15,floor,.055f, k%3==0 ? Fragment : Spark);
                if (k%5==0 && camera.orthographicSize<35)
                    Clod(lip,velocity*.48f,born,floor,(.045f+Noise()*.08f)*size,new Color(.22f,.19f,.16f,1));
            }
            // Smoke rolls up past the roof. A short burst should still leave
            // the next contact visible through the previous one.
            Cloud(lip,up*2.8f+normal*2,born,.42f+size,.36f*size,.95f*size,1.85f,new Color(.18f,.16f,.15f,.67f));
            MarkHull(hull,shot,normal,size);
        }

        internal static void MarkHull(FieldView.VehicleRig hull,in Shot shot,Vector3 normal,float size)
        {
            // Fit only the lingering mark to the metal.
            var point=shot.Impact;
            var from=shot.Anchored ? point-shot.ImpactTangent : shot.Muzzle;
            var part=FieldView.PlateContact(hull,from,ref point,ref normal);
            if (part) point+=normal*.035f;
            else part=hull.Body;
            hull.ContactTick=shot.LandingTick;
            hull.ContactPart=part;
            hull.ContactMark=part.InverseTransformPoint(point);
            hull.ContactFace=part.InverseTransformDirection(normal);
            hull.ContactSize=size;
        }

        // A heavy round into a wall: a bigger hole, a breach puff and chunks of
        // plaster and brick.
        void Breach(Vector3 at,Vector3 normal,float born,float size)
        {
            float floor=map.Elevation(at.Ground());
            int chunks=5+(int)(10*size);
            for (int k=0; k<chunks; ++k)
            {
                bool brick=Noise()<.55f;
                var chip=at+normal*.1f+Vector3.ProjectOnPlane(Scatter(),normal)*.2f;
                var velocity=normal*(1.5f+Noise()*3.5f)+Vector3.up*(1+Noise()*3)+Scatter()*1.2f;
                Clod(chip,Outward(velocity,normal),born,floor,
                    .06f+Noise()*.08f*(.5f+size),brick ? new Color(.52f,.26f,.18f,1) : new Color(.74f,.7f,.62f,1),.8f,Kind.Clump);
            }
            for (int k=0; k<3; ++k)
                Cloud(at+normal*(.3f+k*.2f),normal*(1.2f+Noise())+Vector3.up*.3f+Scatter()*.3f,born,2.2f+Noise(),.3f+.3f*size,.9f,2,
                    new Color(.72f,.67f,.58f,.6f));
        }

        // Packed earth sheds a low fan downrange. A steep shot loses its
        // sideways throw, even on a bank facing straight into the round.
        internal static Vector3 DirtJet(Vector3 along,Vector3 normal,bool road,float lift,out Vector3 skim)
        {
            skim=Vector3.ProjectOnPlane(along,normal);
            return skim*(road ? 2.8f : 1.4f)+normal*(road ? lift*.42f : lift);
        }

        // A round into the ground: a pock that stays, and where it can be
        // seen a jet of soil, a cloud that hangs and drifts, and clods.
        void Dirt(Vector3 point,Vector3 along,float born,bool shown,int side,Vector3 face,CoverMaterial material,bool mounted)
        {
            if (InRiver(point))
            {
                if (!shown) return;
                point.y=.05f;
                Cloud(point,Vector3.up*(2.4f+Noise()*1.2f),born,.55f,.05f,.4f,3.2f,new Color(.8f,.92f,.97f,.75f));
                Cloud(point,Spread()*.4f+Vector3.up*.2f,born,.9f,.12f,.45f,2,new Color(.8f,.92f,.97f,.45f));
                for (int k=0; k<4; ++k)
                    Clod(point,Spread()*.7f+Vector3.up*(1.8f+Noise()*1.6f),born,.03f,.025f,new Color(.85f,.94f,1,.9f),.05f);
                return;
            }
            var spot=point.Ground();
            float cut=map.CutWeight(spot);
            float floor=map.ImpactFloor(spot,cut);
            if (material!=CoverMaterial.None || point.y>floor+.15f)
            {
                if (!shown) return;
                if (material==CoverMaterial.Fabric)
                {
                    Cloud(point+face*.025f,face*.55f+Vector3.up*.4f,born,.34f,.09f,.43f,1.8f,
                        new Color(.68f,.60f,.47f,.44f));
                    return;
                }
                bool stone=material==CoverMaterial.Stone, wood=material==CoverMaterial.Timber;
                var chip=stone ? new Color(.47f,.41f,.34f) : wood ? new Color(.49f,.29f,.12f) : new Color(.28f,.19f,.11f);
                if (face!=Vector3.zero)
                {
                    point+=face*.025f;
                    for (int k=0;k<3;k++)
                    {
                        var velocity=Outward(face*(1.6f+Noise()*1.8f)+Scatter()+Vector3.up,face);
                        float radius=.022f+Noise()*.035f;
                        if (wood) Clod(point,velocity*1.35f,born,floor,radius*.5f,chip,kind:Kind.Splinter);
                        else Clod(point,velocity,born,floor,radius,chip,kind:Kind.Clump);
                    }
                }
                Cloud(point,Vector3.up+(face==Vector3.zero ? -along : face),born,stone ? .92f : .46f,.2f,.82f,2.6f,
                    stone ? new Color(.74f,.69f,.59f,.66f) : new Color(.63f,.57f,.44f,.56f));
                return;
            }
            bool hard=map.Bridge(spot);
            bool powder=snow?.Stamp(SnowMark.Body,spot,along.Ground(),.28f,.35f,.8f)==true;
            Mark(GroundPoint(map,spot,cut),Vector3.right,Vector3.forward,.16f+Noise()*.08f,4,
                hard ? new Color32(70,66,60,185) : new Color32(30,23,17,210),0,true);
            if (!shown) return;
            var away=new Vector3(along.x,0,along.z).normalized;
            if (hard)
            {
                for (int k=0; k<3; ++k)
                    Ember(point,(Vector3.up*.6f+away*.5f+Scatter()*.6f).normalized*(3+Noise()*4),born,.15f+Noise()*.15f,9.8f,floor,.03f,Spark);
                Cloud(point,Vector3.up*.6f+away*.3f,born,.8f,.07f,.4f,2.6f,new Color(.66f,.63f,.57f,.45f));
                if (Noise()<.35f) Ricochet(point,along,Vector3.up,born,side);
                return;
            }
            if (powder)
            {
                Powder(point,away,born,.69f);
                Cloud(point,Vector3.up*3+away,born,.66f,.091f,.75f,2.6f,new Color(.82f,.9f,.98f,.83f));
                return;
            }
            impactSurface.SampleImpact(map,spot,cut);
            point.y=Mathf.Max(point.y,impactSurface.Support(point,0,out var normal));
            bool road=cut<=.13f && map.OnRoad(spot);
            var jet=DirtJet(along,normal,road,3+Noise()*2,out away);
            var tint=road ? Soil(.59f) : new Color(.38f,.29f,.19f,.86f);
            var haze=Soil(road ? .21f : .37f);
            var grit=new Color(.2f,.15f,.1f,1);
            if (mounted)
            {
                // Red Salt's pale crust lies in the low pans. Cut banks expose darker soil.
                float salt=road || cut>.13f ? 0 : Mathf.InverseLerp(2.6f,1.65f,floor);
                tint=Color.Lerp(road ? tint : new Color(.51f,.29f,.15f,.78f),new Color(.8f,.74f,.61f,.7f),salt);
                haze=Color.Lerp(haze,new Color(.86f,.81f,.7f,.31f),salt);
                grit=Color.Lerp(grit,new Color(.65f,.56f,.42f),salt);
                jet*=1.25f;
            }
            Cloud(point+normal*.05f,jet,born,.46f+Noise()*.24f,.09f,.76f,3.2f,tint);
            var tilt=Quaternion.FromToRotation(Vector3.up,normal);
            for (int k=0; k<2; ++k)
                Cloud(point+normal*.1f,away*(.48f+Noise()*1.1f)+tilt*Spread()*.52f+normal*(.18f+k*.36f),
                    born,1.06f+Noise()*.8f,.14f+Noise()*.08f,.48f+.23f*Noise(),1.6f,haze);
            int clods=road ? 1+(int)(Noise()*2) : 3+(int)(Noise()*3);
            for (int k=0; k<clods; ++k)
                Clod(point+normal*.04f,tilt*Spread()*(.5f+Noise()*1.1f)+jet*.6f,born,floor,
                    .023f+Noise()*.024f,grit);
        }

        // Wrecks and hull hits supply their own fire and smoke. They share
        // only the displacement along the ground with a field burst.
        internal enum BurstMedium : byte { Wake, Soil, Powder, Hard, Elevated }

        // Interpolate between headings for smooth fragment rotation.
        // At 128 samples the chord shortens a unit vector by at most 0.00031.
        const int TurnSteps=128;
        static readonly Vector2[] turns=UnitTurns();
        static Vector2[] UnitTurns()
        {
            var table=new Vector2[TurnSteps];
            for (int i=0;i<table.Length;i++)
            {
                float a=i*(2*Mathf.PI/TurnSteps);
                table[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
            return table;
        }

        static Vector2 Turn(float angle)
        {
            float step=angle*(TurnSteps/(2*Mathf.PI));
            int i=(int)step;
            return Vector2.LerpUnclamped(turns[i&(TurnSteps-1)],turns[(i+1)&(TurnSteps-1)],step-i);
        }

        // Keep the final throw on the incoming side, even after applying lift and scatter.
        internal static Vector3 Outward(Vector3 velocity,Vector3 face) =>
            velocity-face*(2*Mathf.Min(0,Vector3.Dot(velocity,face)));

        internal readonly struct Wave
        {
            public readonly Vector3 Center;
            readonly Vector3 face;
            public readonly float Born,Scale,Seed;
            internal readonly BurstMedium Medium;
            internal bool Loose => Medium is BurstMedium.Soil or BurstMedium.Powder;
            internal Vector3 Vent => face==default ? Vector3.up : face;

            internal Wave(Vector3 at,float born,float scale,BurstMedium medium=BurstMedium.Wake,Vector3 face=default)
            {
                Center=at; Born=born; Scale=scale; Medium=medium;
                this.face=face;
                Seed=Mathf.Repeat(at.x*.16f+at.z*.31f+born*.047f,1);
            }

            float FrontLife => .51f+1.11f*Scale;

            internal bool Sample(float tick,out float age,out float radius)
            {
                age=(tick-Born)*Skirmish.Step/FrontLife;
                float tail=1-age;
                float drag=tail*tail*tail;
                radius=Scale*(.22f+5.7f*(1-drag*drag));
                return Medium!=BurstMedium.Elevated && age>=0 && age<1;
            }

            // Uneven fans share a heading from the first spray of clods
            // through the rolling cloud. A steeper fan travels less far out.
            internal Vector3 Fan(int i)
            {
                var direction=Turn(Seed*6.2832f+i*2.4f+Variation(Seed,i+9)*.88f);
                float lift=Mathf.Repeat(Seed*3.38f+i*.382f,1);
                float reach=(.54f+.68f*Variation(Seed,i+21))*(1-.45f*lift);
                var fan=new Vector3(direction.x*reach,.39f+.81f*lift,direction.y*reach);
                // A facade vents into the street. Turn inward jets back out
                // before the clods, glowing flecks and smoke part company.
                return Outward(fan,face);
            }

            internal float ColumnLife => Medium==BurstMedium.Wake ? 0 : 2.1f+3.7f*Scale;

            // The pulse contracts to the point of impact as the soil rises.
            internal float FlashRadius(float rise) => Mathf.Min(Scale,Mathf.Sqrt(Scale))*(1.54f-1.07f*rise);

            // Dust near the ground loses its lift with the passing front.
            // The hotter crown continues to rise and drift independently.
            internal float GroundDust(float seconds) => 1-Mathf.SmoothStep(0,1,seconds/(1.5f*FrontLife));

            internal bool DustReaches(Battlefield map,Vector3 foot)
            {
                if (!map.Size.Inside(Center.Ground()) || !map.Size.Inside(foot.Ground())) return false;
                // A burst on a face can lift soil on its own side of the wall.
                var start=Vector3.MoveTowards(Center,foot,.01f);
                if (!map.ClearWalls(start,foot)) return false;
                if (map.Cuts.Count==0) return true;
                var half=(foot-start).Ground()*.5f;
                return !map.NearExcavation(start.Ground()+half,Mathf.CeilToInt(half.magnitude)+1) ||
                    map.AboveGround(start+Vector3.up*.05f,foot);
            }

            const float LiftRate=4.8f;
            float Height => Medium==BurstMedium.Hard ? 3.65f : 4.65f;

            // The fast spray stalls where the rolling smoke catches it.
            internal Vector3 Jet(Vector3 fan,float rise,bool low)
            {
                float brake=1-rise;
                var reach=fan*(low ? 2.91f : 2.21f);
                reach.y=fan.y*Height*(low ? .48f : .93f);
                return Center+Outward(reach,face)*(Scale*(1-brake*brake*brake));
            }

            // Shallow fragments clear the braked spray before falling back.
            internal static Vector3 FragmentVelocity(Vector3 fan,float speed)
            {
                bool low=fan.y<.82f;
                var velocity=fan*(speed*(low ? 1.8f : 1));
                velocity.y=fan.y*speed*(low ? .85f : 1.24f);
                return velocity;
            }

            internal static (float stem,float root,float tip) Spray(float seconds,int roots,float density=1)
            {
                float stem=1-Mathf.SmoothStep(0,1,(seconds-.095f)/.29f);
                if (stem<=0) return default;
                // Soil takes time to break through the flash. Split the optical
                // depth at the shared foot so adding jets doesn't black it out.
                float tip=stem*Mathf.SmoothStep(0,1,(seconds-.025f)/.155f);
                return (stem,1-Mathf.Exp(-4*density*tip/roots),tip);
            }

            internal static Vector3 CurlOffset(Vector3 fan,float seconds,float variation)
            {
                // The outer fold rolls up over the crown once and disperses there.
                var roll=Turn(Mathf.SmoothStep(-.85f,1.43f,seconds/(1.45f+1.1f*variation)));
                return new Vector3(fan.z*roll.x,roll.y,-fan.x*roll.x);
            }

            internal void Column(float seconds,out float rise,out float fade)
            {
                rise=1-Mathf.Exp(-LiftRate*seconds);
                fade=ColumnLife>0 ? 1-Mathf.SmoothStep(0,1,seconds/ColumnLife) : 0;
            }

            // The leading parcel brakes rapidly, turns out over the slower
            // stem and is carried away by the same wind as drifting smoke.
            internal Vector3 Head(Vector3 fan,float seconds,float rise)
            {
                float roll=Mathf.SmoothStep(0,1,(seconds-.2f)/(.64f+.48f*Mathf.Abs(fan.y)));
                var outward=new Vector3(fan.x,0,fan.z);
                var offset=outward*(.1f+rise*1.72f+3.5f*roll*(1-roll));
                offset.y=.12f+fan.y*(Height*rise+roll*(1.15f-.76f*roll));
                var drift=offset*Scale+Vector3.up*(seconds*.6f)+
                    Wind*((seconds-rise/LiftRate)*(.78f+.51f*fan.y));
                // Let the hot smoke slide under an overhang until it rolls free.
                if (Medium==BurstMedium.Elevated && roll<1)
                    drift-=face*((1-roll)*Mathf.Min(0,Vector3.Dot(drift,face)));
                return Center+drift;
            }
        }

        readonly List<Wave> waves=new(64);
        Wave Shockwave(Vector3 at,float born,float size,BurstMedium medium=BurstMedium.Wake,Vector3 face=default)
        {
            var wave=new Wave(at,born,size,medium,face);
            if (medium==BurstMedium.Elevated) return wave;
            waves.Add(wave);
            return wave;
        }

        void DrawWaves(float tick,float pixel)
        {
            for (int index=waves.Count-1;index>=0;index--)
            {
                var wave=waves[index];
                if (!wave.Sample(tick,out float age,out float radius)) waves.RemoveAt(index);
                else if (age>0) DrawDisplacement(wave,age,radius,pixel);
            }
        }

        // One swept crest per patch. Its base follows the ground and its
        // upper edge breaks into the wind as the displacement slows.
        void DrawDisplacement(in Wave wave,float age,float radius,float pixel)
        {
            float strength=Mathf.Min(1,age*32)*(1-age)*(1-age);
            if (strength*.69f<HalfAlphaStep) return;
            bool wake=wave.Medium==BurstMedium.Wake;
            float width=wave.Scale*Mathf.Lerp(wake ? .23f : .37f,1.28f,age);
            float roadDensity=wake ? .46f : .58f;
            var shear=Wind*(age*age*wave.Scale);
            int count=6+Particles/2;
            for (int i=0;i<count;i++)
            {
                // Pressure travels across the whole circumference, including
                // the gaps between the steepest, shortest sprays of earth.
                float n=Variation(wave.Seed,i);
                var dir=Turn(6.2832f*(wave.Seed+(i+.19f*n)/count)).World(0);
                var p=wave.Center+dir*(radius*(.9f+.14f*n))+shear;
                var spot=p.Ground();
                if (!map.Size.Inside(spot) || map.Bridge(spot)) continue;
                float cut=map.CutWeight(spot);
                p.y=map.ImpactFloor(spot,cut);
                bool water=InRiver(p);
                p.y=(water ? 0 : p.y)+.05f;
                if (!wave.DustReaches(map,p)) continue;
                bool powder=snow!=null && !water && cut<.1f;
                float density=strength*(map.OnRoad(spot) ? roadDensity : .69f);
                var dust=water ? new Color(.56f,.81f,.94f,density) :
                    powder ? new Color(.68f,.79f,.94f,density) : new Color(.78f,.64f,.43f,density);
                var edge=Vector3.Cross(Vector3.up,dir)*Mathf.Max(pixel*2,.65f*width+(2.3f+1.9f*n)*radius/count);
                var top=p+Vector3.up*(width*(.63f+.94f*n))+shear-dir*(width*(1.42f+age+1.15f*n));
                var veil=dust;
                veil.a*=.46f+.27f*n;
                Vapour(p,edge,top,edge*.87f,dust,veil);
                if (wake || water || n<.52f || Particles<8 || density<.07f) continue;
                // A few curls peel off the back of the passing dust sheet.
                float roll=width*(.66f+.45f*n);
                var cap=Color.Lerp(dust,Color.white,.23f);
                cap.a=veil.a;
                Volume(Vector3.Lerp(p,top,.44f),roll,dust,cap,i,age*1.8f,impact:true);
            }
        }

        const float HalfAlphaStep=.5f/255;
        // The ground light and the luminous core cool together. The dust
        // starts moving immediately, while warm light still reaches it.
        const float FlashLife=.26f;
        internal static float ImpactHeat(float seconds)
        {
            if (seconds<0 || seconds>=FlashLife) return 0;
            float t=seconds/FlashLife;
            return (1-t)*(1-t*t);
        }

        internal static float BlastEnergy(float size,float seconds)
        {
            float radius=(2.7f+6.6f*size)*ImpactHeat(seconds);
            return radius*radius;
        }

        void BurstFlash(in Wave wave,Vector3 foot,Vector3 normal,Vector3 right,float r,float flash)
        {
            float opacity=flash*flash;
            float heat=.51f+.49f*flash;
            if (wave.Medium==BurstMedium.Elevated)
            {
                Incandescent(foot,puffRight[0]*r,puffUp[0]*r,heat,opacity);
                Incandescent(foot,puffRight[1]*(r*1.6f),puffUp[1]*r,heat*.61f,opacity*.76f);
                return;
            }

            // The rim follows the bank. The hot gas above it stays round
            // even when the impact triangle is an almost vertical trench lip.
            normal=Vector3.RotateTowards(Vector3.up,normal,22*Mathf.Deg2Rad,0);
            var tilt=Quaternion.FromToRotation(Vector3.up,normal);
            var axis=tilt*wave.Fan(0).Ground().normalized.World(0);
            float facing=Mathf.Clamp01(-Vector3.Dot(smokeForward,normal)*2);
            Incandescent(foot,axis*(1.85f*r),Vector3.Cross(axis,normal)*r,heat*.61f,opacity*.76f*facing);
            var rise=Vector3.Cross(smokeForward,right)*(.82f*r);
            Incandescent(foot+Vector3.up*(.45f*rise.y),right*r,rise,heat,opacity);
        }

        // A jet pointing at the lens presents its round end, never a wide
        // black slice. The rolling parcel already draws that end.
        internal static Vector3 SprayEdge(Vector3 jet,Vector3 view,float width)
        {
            var edge=Vector3.Cross(jet,view);
            return edge*(width/Mathf.Sqrt(edge.sqrMagnitude+4*width*width));
        }

        // A long strand contains less earth along the line of sight than a broad clump.
        internal static float SprayDensity(Vector3 jet,Vector3 edge) =>
            Mathf.Lerp(.32f,1,64*edge.sqrMagnitude/Mathf.Max(.0001f,jet.sqrMagnitude));

        void Ejecta(Vector3 foot,Vector3 tip,float width,Color root,Color cap,float phase)
        {
            var edge=SprayEdge(tip-foot,smokeForward,width);
            if (Vector3.Dot(edge,Landscape.LightRay)>0) edge=-edge;
            float density=SprayDensity(tip-foot,edge);
            root.a*=density;
            cap.a*=density;
            QueueBillow(new Billow { Center=(foot+tip)*.5f, Rise=(tip-foot)*.5f, Across=edge,
                Low=root, High=cap, Phase=1+phase });
        }

        // Bound the light shaft from the smoke to the street. The shader
        // samples the actual receiver, including a roof or a passing truck.
        void PlumeShade(Vector3 center,float radius,float ground,float strength,float phase,Vector3 right)
        {
            var ray=Landscape.LightRay;
            if (radius<minRadius || strength<.035f || ray.y>-.12f) return;
            var edge=Vector3.Cross(ray,smokeForward);
            edge=(edge.sqrMagnitude>.0001f ? edge.normalized : right)*radius;
            var end=Vector3.Cross(smokeForward,edge);
            var top=center-end;
            var foot=center+end+ray*(Mathf.Max(0,center.y-ground+2*radius)/-ray.y);
            var source=new Vector4(center.x,center.y,-radius,center.z);
            var tint=new Color(phase,0,0,strength*Landscape.DaylightFactor*smokeFade);
            vertices.Add(new(top-edge,tint,source));
            vertices.Add(new(top+edge,tint,source));
            vertices.Add(new(foot+edge,tint,source));
            vertices.Add(new(foot-edge,tint,source));
        }

        void DrawColumn(in Wave wave,Vector3 normal,Vector3 right,float seconds,float pixel)
        {
            wave.Column(seconds,out float rise,out float fade);
            bool powder=wave.Medium==BurstMedium.Powder;
            float size=wave.Scale;
            var foot=wave.Center+wave.Vent*(.13f*size);
            bool soil=wave.Medium==BurstMedium.Soil;
            float dry=weather && soil ? LooseDust(ContactWeather(wave.Center.Ground(),wave.Born*Skirmish.Step)) : 1;
            float flash=ImpactHeat(seconds);
            if (soil) flash*=1-(1-flash)*(.42f-.22f*dry);
            if (flash>0) BurstFlash(wave,foot,normal,right,Mathf.Max(pixel*3,wave.FlashRadius(rise)),flash);
            if (seconds==0) return;

            float curl=Mathf.SmoothStep(0,1,(seconds-.055f)/.38f);
            int count=3+Particles/3;
            bool splitJets=Particles>=8 && size>pixel*6;
            float lowDust=wave.Medium==BurstMedium.Elevated ? 0 : curl*wave.GroundDust(seconds);
            float lift=soil ? .7f+.3f*dry : wave.Medium==BurstMedium.Hard ? .87f : 1;
            float density=soil ? .54f+.46f*dry : wave.Medium==BurstMedium.Hard ? .76f : 1;
            var dark=wave.Loose ? new Color(.023f,.013f,.007f) : new Color(.081f,.068f,.055f);
            var dust=wave.Loose ? new Color(.46f,.324f,.194f) : new Color(.49f,.453f,.39f);
            var haze=powder ? new Color(.68f,.74f,.8f) : new Color(.43f,.405f,.37f);
            var sand=powder ? haze : soil ? new Color(.58f,.44f,.29f) : dust;
            var shadow=Color.Lerp(dark,haze,(1-fade)*(1-fade));
            var root=dark;
            var spray=Wave.Spray(seconds,splitJets ? 2*count : count,soil ? 1.42f-.17f*dry : density);
            root.a=spray.root;
            var shear=Wind*(seconds*rise);
            float thickness=Mathf.SmoothStep(0,1,(seconds-.018f)/.15f);
            int turnOffset=(int)(wave.Seed*PuffCount);
            // A slower, sooty stem joins the fans, then lifts clear before
            // the last high curls. The ground mark shows through underneath.
            float soot=Mathf.Sqrt(rise)*fade*fade;
            if (soot>HalfAlphaStep)
            {
                var core=wave.Head(Vector3.up*(.26f+.42f*curl),seconds,rise);
                var baseTint=shadow;
                baseTint.a=soot;
                var crown=Color.Lerp(shadow,dust,.34f*curl);
                crown.a=soot;
                float radius=size*(.28f+1.46f*rise+.27f*curl+.4f*spray.stem);
                PlumeShade(core,radius*1.16f,wave.Center.y,.38f*soot,seconds*.38f+wave.Seed,right);
                Volume(core,radius,baseTint,crown,turnOffset+13,seconds,impact:true);
            }
            for (int i=0;i<count;i++)
            {
                float n=Variation(wave.Seed,i+34);
                // Thin parcels disperse first. Keep the dense core of each
                // curl instead of growing overlapping bounds as it vanishes.
                float opacity=(fade-(1-fade)*n)*density;
                if (opacity<HalfAlphaStep) continue;
                var fan=wave.Fan(i);
                fan.y*=lift;
                var p=wave.Head(fan,seconds,rise);
                float r=Mathf.Max(pixel*1.8f,size*(.16f+rise*(.26f+.49f*n)+curl*(.28f+.66f*n*n)+seconds*.1f*opacity));
                var shade=shadow;
                var top=Color.Lerp(dust,haze,powder ? .2f+.72f*n : .26f*n);
                top=Color.Lerp(dark,top,.14f+.86f*curl);
                shade.a=thickness*opacity;
                top.a=shade.a*(.94f-.17f*rise);
                if (spray.tip>HalfAlphaStep)
                {
                    var tip=Color.Lerp(dark,dust,n*.14f);
                    tip.a=spray.tip*(soil ? 1 : density);
                    float spread=Mathf.Max(pixel*1.65f,size*(.115f+rise*(.34f+.68f*n)));
                    float phase=n+seconds*.38f;
                    var crest=wave.Jet(fan,rise,false);
                    Ejecta(foot,crest,spread,root,tip,phase);
                    // The low clump breaks off the same rising mass.
                    if (splitJets)
                    {
                        Ejecta(Vector3.Lerp(foot,crest,.12f+.15f*n),wave.Jet(fan,rise,true),
                            spread*.78f,root,tip,phase+.41f);
                        var split=wave.Fan(i+count);
                        split.y*=lift;
                        Ejecta(foot,wave.Jet(split,rise,i%2==0),spread*.46f,root,tip,phase+.77f);
                    }
                }
                int turn=i+turnOffset;
                if (shade.a>HalfAlphaStep)
                {
                    PlumeShade(p,r,wave.Center.y,shade.a*.28f,n+seconds*.38f,right);
                    Volume(p,r,shade,top,turn,seconds,impact:true);
                    if (i%3==0 && r>2*minRadius && curl>0)
                    {
                        var offset=Wave.CurlOffset(fan,seconds,n);
                        float weight=curl*smokeFade*Mathf.SmoothStep(0,1,r/minRadius-2);
                        shade.a*=weight;
                        top.a*=weight;
                        Volume(p+offset*r,r*.51f,shade,top,turn+3,seconds,impact:true);
                    }
                }
                // The lower curl peels away along the surface. It takes
                // longer to catch the wind than the exposed crown.
                float low=lowDust*opacity;
                if (low<HalfAlphaStep) continue;
                float width=r*(.8f+.25f*n*curl);
                var tail=foot+new Vector3(fan.x,0,fan.z)*(size*rise*(1+curl))+shear*(.32f+.42f*n);
                if (!map.Size.Inside(tail.Ground())) continue;
                tail.y=map.ImpactFloor(tail.Ground())+.05f;
                if (InRiver(tail) || !wave.DustReaches(map,tail)) continue;
                tail.y+=width*(.24f+.31f*fan.y);
                shade=Color.Lerp(dust,sand,curl*n*.55f);
                shade.a=(.34f+.28f*n)*low;
                top=sand;
                top.a=.36f*low;
                Volume(tail,width,shade,top,turn+8,seconds*.7f,impact:true);
            }
        }

        internal static bool LiftsDust(Battlefield map,Vector3 center,float floor,bool hellfire)
        {
            // A hit on a vehicle can sweep the street below it. Keep roofs between the blast and the ground.
            return center.y<=floor+.6f || hellfire && center.y<floor+3 &&
                map.ClearWalls(center,center.Ground().World(floor+.05f));
        }

        void Blast(Camera camera,Vector3 center,float born,float size,float reach,Vector3 face=default,BlastCharge shell=null)
        {
            bool water=InRiver(center);
            var spot=center.Ground();
            float floor=water ? 0 : map.ImpactFloor(spot);
            bool powder=false;
            if (!water && face==Vector3.zero && center.y<floor+.6f)
            {
                powder=Scorch(spot,1.45f*size);
            }
            if (!InView(camera,center)) return;
            bool hellfire=shell==BlastCharge.Hellfire;
            var medium=water ? BurstMedium.Wake : face!=Vector3.zero || !LiftsDust(map,center,floor,hellfire) ? BurstMedium.Elevated :
                map.Bridge(spot) ? BurstMedium.Hard : powder ? BurstMedium.Powder :
                map.OnRoad(spot) ? BurstMedium.Hard : BurstMedium.Soil;
            var wave=Shockwave(center,born,size,medium,face);
            Shake(camera,center,size*1.38f,reach);
            if (water)
            {
                var surface=new Vector3(center.x,.1f,center.z);
                var foam=new Color(.82f,.93f,.97f,.7f);
                for (int k=0; k<5; ++k)
                    Cloud(surface+Spread()*.4f,Vector3.up*(3.5f+Noise()*3)*size+Spread()*.6f,born,1.2f+Noise()*.4f,.22f,.7f,1.9f,foam);
                for (int k=0; k<12*size; ++k)
                    Clod(surface,Spread()*(1.2f+Noise()*2)+Vector3.up*(3+Noise()*4)*size,born,.03f,.035f,new Color(.85f,.94f,1,.9f),.05f);
                return;
            }
            bool artillery=shell!=null && !hellfire;
            if (hellfire) FireBurst(camera,center+Vector3.up*(.25f*size),Vector3.up*3,born,size*.6f);
            if (artillery)
            {
                // The hot gas vents up through the faster, darker jets of soil.
                FireBurst(camera,center+Vector3.up*(.6f*size),Vector3.up*(6*size),born,size*.88f);
            }
            if (center.y<floor+3) landscape.Stir(spot,born,Mathf.Min(6,size*6));
            // Sample the same support as the returning clods once at birth.
            // For a stationary column the launch direction is the surface normal.
            var normal=face;
            if (medium!=BurstMedium.Elevated)
            {
                impactSurface.SampleImpact(map,spot,map.CutWeight(spot));
                center.y=Mathf.Max(center.y,impactSurface.Support(center,0,out normal));
            }
            ref var column=ref Add(Kind.Column,center,normal,born,wave.ColumnLife,size,default);
            column.Medium=medium;
            // Loose soil throws more clumps than a hard surface sheds chips.
            var source=center+wave.Vent*(.18f*size);
            float speed=Mathf.Sqrt(size);
            for (int k=0;k<(wave.Loose ? 18 : 6)*size;k++)
            {
                var fan=wave.Fan(k);
                var velocity=Wave.FragmentVelocity(fan,speed*(4+Noise()*5));
                bool ice=medium==BurstMedium.Powder && k%3==1;
                var tint=ice ? new Color(.75f,.83f,.92f) : wave.Loose ?
                    Color.Lerp(new Color(.012f,.007f,.004f),new Color(.11f,.068f,.032f),Noise()) :
                    Color.Lerp(new Color(.013f,.009f,.006f),new Color(.12f,.096f,.078f),Variation(wave.Seed,k));
                Clod(source,Outward(velocity+Scatter()*speed,face),born,floor,(.063f+Noise()*.103f)*speed,tint,.55f,Kind.Clump);
            }
            for (int k=0;k<16*size;k++)
            {
                // Flecks separate along the same jets. Only the hottest
                // leave a bright trail, the rest read against the low dust.
                var fan=wave.Fan(k+8);
                bool hot=k%3!=1;
                var velocity=fan*(speed*(16+Noise()*21));
                if (k%3!=0) velocity.y*=.52f;
                bool flare=artillery && hot;
                float life=.085f+Noise()*(hot ? .13f : .19f);
                Ember(source,Outward(velocity,face),born,flare ? life*1.9f : life,9.8f,floor,
                    flare ? .089f : hot ? .047f : .015f,hot ? new Color(7,3.45f,1.22f) : new Color(.032f,.021f,.012f));
            }
        }

        // One footprint for snow displacement, exposed soil and fallout. The
        // split between the dark centre and broken edge follows the ground too.
        bool Scorch(Vector2 spot,float radius)
        {
            float angle=Mathf.Repeat(spot.x*.173f+spot.y*.47f,1)*2*Mathf.PI;
            var axis=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            bool powder=snow?.Stamp(SnowMark.Blast,spot,axis,2*radius,2*radius)==true;
            bool hard=map.Bridge(spot) || map.OnRoad(spot);
            var centre=GroundPoint(map,spot);
            const int sectors=CraterSectors;
            var previous=Edge(0);
            var pair=previous;
            for (int i=1;i<=sectors;i++)
            {
                var next=Edge(i%sectors);
                // Two sectors share a centre vertex.
                if ((i&1)==0)
                {
                    int inner=NextScar(default,centre,pair.soil,previous.soil,next.soil,true);
                    scarTint[inner]=ScorchCore;
                    scarTint[inner+1]=pair.bowl;
                    scarTint[inner+2]=previous.bowl;
                    scarTint[inner+3]=next.bowl;
                    pair=next;
                }
                var lip=NextScar(default,previous.soil,previous.lip,next.lip,next.soil,true);
                scarTint[lip]=previous.bowl;
                scarTint[lip+3]=next.bowl;
                var outer=NextScar(default,previous.lip,previous.tip,next.tip,next.lip,true);
                // Both slopes meet on the same lit ridge. Fade across the road grain.
                scarTint[lip+1]=scarTint[outer]=previous.tint;
                scarTint[lip+2]=scarTint[outer+3]=next.tint;
                scarTint[outer+1]=scarTint[outer+2]=new Color32(Soot.r,Soot.g,Soot.b,0);
                previous=next;
            }
            return powder;

            (Vector3 soil,Vector3 lip,Vector3 tip,Color32 bowl,Color32 tint) Edge(int i)
            {
                // The long fallout streaks start outside a compact bowl.
                var ray=Turn(angle+i*(2*Mathf.PI/sectors));
                float reach=SnowSurface.BlastReach(spot,axis,ray);
                float grit=Variation(angle,i);
                float bowl=.27f+.2f*grit;
                float edge=bowl+.13f+.18f*Variation(angle,i+17);
                var soil=GroundPoint(map,spot+ray*(radius*bowl));
                var lip=GroundPoint(map,spot+ray*(radius*edge));
                var tip=GroundPoint(map,spot+ray*(radius*(edge+(hard ? .49f : .67f)*reach*reach)));
                var gritTint=hard || powder ? new Color32(59,41,25,105) : new Color32(63,33,15,119);
                float facing=Vector2.Dot(ray,Landscape.LightRay.Ground());
                float light=(.44f+.56f*grit)*Landscape.DaylightFactor;
                var inside=Color32.Lerp(ScorchCore,gritTint,light*(.16f+.16f*facing));
                var rim=Color32.Lerp(Soot,gritTint,light*(.54f+.55f*facing));
                return (soil,lip,tip,inside,rim);
            }
        }

        internal static Vector3 GroundPoint(Battlefield map,Vector2 at) => GroundPoint(map,at,map.CutWeight(at));
        static Vector3 GroundPoint(Battlefield map,Vector2 at,float cut) => at.World(map.ImpactFloor(at,cut)+.05f);

        // Use the same broken outline in the air and on the ground.
        internal readonly struct ClodRim
        {
            public readonly Vector3 A,B,C,D,E,F;

            public ClodRim(Vector3 p,Vector3 u,Vector3 v,float phase)
            {
                var ridge=p+u*(.34f*phase);
                A=p-u-v*.19f;
                B=p-u*.71f+v*.68f;
                C=ridge+v-u*.12f;
                D=p+u+v*.27f;
                E=p+u*.76f-v*.5f;
                F=ridge-v*.81f+u*.22f;
            }
        }

        const float SettleTime=.06f;

        void SettleClod(in Mote m,Vector3 at,Color tint,bool keep,
            float remaining=0,Vector3 across=default,Vector3 edge=default)
        {
            var turn=m.Bounce.RestingFrame(m.Velocity,m.Fall);
            float set=Mathf.SmoothStep(1,0,remaining/SettleTime);
            if (remaining>0)
            {
                at=Vector3.Lerp(at,Where(m,m.Land-remaining),set);
                turn=Quaternion.Slerp(Quaternion.LookRotation(smokeForward,edge),turn,set);
            }
            var u=turn*Vector3.right*Mathf.Lerp(across.magnitude,m.Length,set);
            var v=turn*Vector3.up*Mathf.Lerp(edge.magnitude,.7f*m.Size,set);
            var height=turn*Vector3.back*(m.Size*set);
            float phase=Turn(m.Turn+(m.Land-remaining)*(8+m.Turn)).y;
            var rim=new ClodRim(at-height*ClodRadius,u,v,phase);
            var peak=at+u*(.16f*phase)+height*.32f;
            // Pair triangles in the existing ground mesh. No extra renderer
            // or second resting sprite over the crown.
            Face(rim.A,rim.B,rim.C);
            Face(rim.C,rim.D,rim.E);
            Face(rim.E,rim.F,rim.A);

            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                float sun=Mathf.Clamp01(-Vector3.Dot(Vector3.Cross(a-peak,c-peak).normalized,Landscape.LightRay));
                var lit=tint*(.73f+sun*Landscape.DaylightFactor);
                var shade=lit*.58f;
                lit.a=shade.a=tint.a;
                if (!keep) { Quad(peak,a,b,c,lit,shade,shade,shade); return; }
                int i=NextScar(default,peak,a,b,c);
                scarTint[i]=lit;
                scarTint[i+1]=scarTint[i+2]=scarTint[i+3]=shade;
            }
        }

        // Do not extrapolate past a miss. Reserve room for the entire irregular
        // rim (up to 1.25 times the nominal radius) on the same piece of wall.
        internal bool WallMark(FieldView field,in Shot shot,float size,out Vector3 at,out Vector3 normal)
        {
            int id=shot.WallId;
            at=shot.Impact;
            normal=shot.ImpactNormal;
            if ((uint)id>=(uint)field.WallCount || Mathf.Abs(normal.y)>.01f) return false;
            float clearance=normal==Vector3.zero ? field.WallSupport(id,shot.Muzzle,shot.Impact,out at,out normal) :
                field.WallClearance(id,at,normal);
            if (clearance<=0) return false;
            bool small=size==0;
            float radius=small ? .17f : .65f+.62f*size;
            float scale=Mathf.Min(1,clearance/(radius*1.25f));
            float core=small ? .075f+Noise()*.03f : .2f+.25f*size;
            int sides=small ? 4 : 6;
            var across=Vector3.Cross(Vector3.up,normal);
            var dust=small ? new Color32(190,178,155,140) : new Color32(176,164,142,150);
            if (!small)
            {
                Mark(at,across,Vector3.up,radius*scale,sides,Soot,id+1,false,.003f);
                radius*=.63f;
            }
            Mark(at,across,Vector3.up,radius*scale,sides,dust,id+1,false,.005f);
            Mark(at,across,Vector3.up,core*scale,sides,ScorchCore,id+1,false,.007f);
            return true;
        }

        // A mark that stays: a fan of triangles, `core` in the middle and clear
        // at the rim, lying on the ground or flat on a wall across u and v.
        void Mark(Vector3 center,Vector3 u,Vector3 v,float radius,int sides,Color32 core,int owner,bool ground,float lift=0)
        {
            WallStamp stamp=default;
            if (owner!=0)
            {
                stamp=new WallStamp { Owner=owner,Surface=center,Normal=Vector3.Cross(u,v),Radius=radius*1.25f,Alpha=core.a };
                center+=stamp.Normal*lift;
                if (wallStates[owner-1].cut) core.a=0;
            }
            float turn=Noise()*6.2832f;
            for (int k=0; k<sides; ++k)
            {
                float a=turn+k*6.2832f/sides;
                var p=center+(u*Mathf.Cos(a)+v*Mathf.Sin(a))*(radius*(.75f+.5f*Noise()));
                if (ground) p=GroundPoint(map,p.Ground());
                rim[k]=p;
            }
            var clear=core;
            clear.a=0;
            for (int k=0; k<sides; ++k)
            {
                int n=NextScar(stamp,center,center,rim[k],rim[(k+1)%sides]);
                scarTint[n]=core; scarTint[n+1]=core; scarTint[n+2]=clear; scarTint[n+3]=clear;
            }
        }

        internal struct ScarRing
        {
            readonly int offset,count;
            int cursor;
            internal int Pending { get; private set; }

            internal ScarRing(int offset,int count)
            {
                this.offset=offset;
                this.count=count;
                cursor=0;
                Pending=0;
            }

            internal int Next()
            {
                int slot=offset+cursor;
                if (++cursor==count) cursor=0;
                if (Pending<count) Pending++;
                return slot;
            }

            internal void Upload(Mesh mesh,Vector3[] points,Color32[] tints)
            {
                if (Pending==0) return;
                Rewrite(mesh,points,tints,cursor,Pending,count,offset);
                Pending=0;
            }
        }

        int NextScar(WallStamp stamp,Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool crater=false)
        {
            int slot=crater ? craters.Next() : pocks.Next();
            int n=slot*4;
            scarAt[n]=a; scarAt[n+1]=b; scarAt[n+2]=c; scarAt[n+3]=d;
            scarBlocks[slot/ScarBlock.Size].Write(scarAt,n,stamp.Owner==0);
            if (!crater) wallStamps[slot]=stamp;
            return n;
        }

        // A cutaway temporarily hides a facade. When the actual geometry changes
        // discard only the marks that have lost their backing.
        void RefreshWalls(FieldView field,int count)
        {
            if (wallStates.Length<count) System.Array.Resize(ref wallStates,count+16);
            bool any=false;
            for (int i=0;i<count;i++)
            {
                var (shape,cut)=field.WallState(i);
                ref var state=ref wallStates[i];
                int repair=map.Structures[i].Repaired;
                bool geometry=shape!=state.shape, restored=state.repair!=repair;
                state=(shape,cut,geometry || cut!=state.cut || restored,geometry,repair,restored);
                any|=state.changed;
            }
            if (!any) return;
            int lastOwner=0;
            Vector3 lastCenter=default,lastNormal=default;
            float available=0;
            for (int q=0;q<PockCount;q++)
            {
                ref var stamp=ref wallStamps[q];
                int id=stamp.Owner-1;
                if ((uint)id>=(uint)count || !wallStates[id].changed) continue;
                var state=wallStates[id];
                if (state.restored) stamp.Owner=0;
                else if (state.geometry)
                {
                    if (lastOwner!=stamp.Owner || !stamp.Surface.Equals(lastCenter) || !stamp.Normal.Equals(lastNormal))
                    {
                        lastOwner=stamp.Owner;
                        lastCenter=stamp.Surface;
                        lastNormal=stamp.Normal;
                        available=field.WallClearance(id,lastCenter,lastNormal);
                    }
                    if (available<stamp.Radius) stamp.Owner=0;
                }
                int n=q*4;
                WallAlpha(scarTint,n,state.cut || stamp.Owner==0 ? (byte)0 : stamp.Alpha,scarTints);
            }
        }

        internal static void WallAlpha(Color32[] colors,int n,byte alpha,List<(int start,int end)> ranges)
        {
            if (colors[n].a==alpha && colors[n+1].a==alpha) return;
            colors[n].a=colors[n+1].a=alpha;
            ScarRange(ranges,n,2);
        }

        internal static void ScarRange(List<(int start,int end)> ranges,int n,int count)
        {
            // A ground quad clears all four vertices. Wall fans leave two transparent rim vertices.
            if (ranges.Count>0 && n-ranges[^1].end is 0 or 2) ranges[^1]=(ranges[^1].start,n+count);
            else ranges.Add((n,n+count));
        }

        const float ContactDustLife=.36f;
        void ContactDust(in Debris path,float after,float scale,int seed)
        {
            if (after<0 || after>=ContactDustLife || path.Wet) return;
            float r=scale*(.21f+after*1.4f);
            var at=path.Contact.Ground();
            float kick=(map.Bridge(at) ? .12f : map.OnRoad(at) ? .32f : .46f)*(1-after/ContactDustLife);
            var dust=Soil(kick);
            Volume(path.Contact+Vector3.up*(r*.25f),r*.82f,dust,dust,seed,after);
        }

        static Vector3 Where(in Mote m,float age)
        {
            if (m.Fall>0) return m.Bounce.Where(m.At,m.Velocity,m.Fall,age);
            float t=Mathf.Min(age,m.Land);
            float travel=m.Drag>0 ? (1-Mathf.Exp(-m.Drag*t))/m.Drag : t;
            var p=m.At+m.Velocity*travel;
            // Drag eases the initial velocity toward the wind. A new parcel
            // leaves at its source velocity instead of acquiring wind twice.
            if (m.Kind is Kind.Puff or Kind.Dust or Kind.Flame or Kind.Ignition) p+=Wind*(t-travel);
            return p;
        }

        // Tumbling soil has thickness even when its broad face turns edge-on.
        internal static Vector3 ClodEdge(Vector3 view,Vector3 across,float size,float turn) =>
            Vector3.Cross(view,across).normalized*(size*(.54f+.24f*Mathf.Abs(turn)));

        void Motes(float tick,Vector3 toward,Vector3 right,Vector3 up,float pixel,bool dug)
        {
            // Clods and sparks stay a pixel or so across however far out the view is.
            float speck=pixel*1.3f, thread=Mathf.Max(.012f,pixel*.9f), scale=Mathf.Clamp(pixel*24,1,3.5f);
            // Compact in emission order after resolving landings, including skipped frames.
            int live=0;
            for (int i=0;i<moteCount;++i)
            {
                ref var m=ref motes[i];
                if (m.Life<=0) continue;
                float age=(tick-m.Born)*Skirmish.Step;
                // A cut during flight can remove the predicted landing surface.
                if (dug && (m.Kind is Kind.Clump or Kind.Splinter) && m.Land<=m.Life && !m.Bounce.Wet &&
                    m.Bounce.GroundMoved(map,impactSurface,m.Size*ClodRadius))
                    LandClod(ref m,m.Life-m.Land);
                // Retain the heavier pieces once, even on a skipped final bounce.
                if (m.Kind==Kind.Clump && m.Size>=.12f && (m.Turn&1)==0 && m.Bounce.Settled(age,out var rest))
                {
                    SettleClod(m,rest,m.Tint,true);
                    m.Kind=Kind.Settled;
                    m.Life=Mathf.Min(m.Life,m.Bounce.Hit+ContactDustLife);
                    lastUpload=float.NegativeInfinity;
                }
                if (m.Kind==Kind.Drop && age>=m.Land)
                {
                    if (!m.Bounce.Wet)
                        Stain(m.Bounce.Contact.Ground(),m.Velocity.Ground().normalized,m.Size*4,.87f);
                    continue;
                }
                if (age>=m.Life) continue;
                if (i!=live) motes[live]=m;
                ++live;
                if (age<0) continue;
                if (m.Kind==Kind.Column)
                {
                    var face=m.Medium==BurstMedium.Elevated ? m.Velocity : default;
                    DrawColumn(new Wave(m.At,m.Born,m.Size,m.Medium,face),m.Velocity,right,age,pixel);
                    continue;
                }
                // At birth every clump coincides inside the core and a
                // streak has zero length. Keep their flights in the pool.
                if (age==0 && (m.Kind is Kind.Clump or Kind.Splinter or Kind.Spark)) continue;
                float k=age/m.Life;
                var p=Where(m,age);
                var c=m.Tint;
                switch (m.Kind)
                {
                    case Kind.Ignition:
                    {
                        float radius=(m.Size+m.Grow*age)*scale;
                        Incandescent(p,puffRight[m.Turn]*radius,puffUp[m.Turn]*radius,
                            .95f-.62f*k,Mathf.Clamp01(age*14)*(1-k)*(1-.4f*k));
                        break;
                    }
                    case Kind.Flame:
                    {
                        // Each lobe rolls out of the flash, cools at the rim,
                        // then lifts as a dark, wind-driven parcel of smoke.
                        float radius=m.Size*(.28f+.9f*(1-Mathf.Exp(-age*9))+.44f*age);
                        float heat=1-Mathf.SmoothStep(0,1,age/m.Grow);
                        p.y+=age*.72f;
                        if (heat>0)
                        {
                            float r=radius*(.65f+.52f*heat);
                            var axis=puffRight[m.Turn]*r;
                            var rise=puffUp[m.Turn]*(r*1.25f);
                            Incandescent(p,axis,rise,.62f*heat,heat);
                        }
                        c.a*=(1-heat)*(1-k)*(1-k);
                        if (c.a>.012f) Volume(p,radius,c,c,m.Turn,age,impact:true);
                        break;
                    }
                    case Kind.Dust:
                    case Kind.Puff:
                    {
                        float size=(m.Size+m.Grow*age)*scale;
                        c.a*=Mathf.Clamp01(age*14)*(1-k)*(1-.4f*k);
                        if (m.Kind==Kind.Dust)
                            Puff(p,right*(size*1.7f),up*(size*(.39f+.46f*k)),c);
                        else Volume(p,size,c,c,m.Turn,age);
                        break;
                    }
                    case Kind.Drop:
                    {
                        var tail=Where(m,Mathf.Max(0,age-.033f));
                        float width=Mathf.Max(m.Size*.57f,pixel*.46f);
                        Streak(tail,p,toward,width,new Color(c.r,c.g,c.b,.35f),c);
                        break;
                    }
                    case Kind.Settled:
                    case Kind.Clump:
                    case Kind.Splinter:
                    case Kind.Chip:
                    {
                        float s=Mathf.Max(m.Size,speck);
                        if (m.Kind!=Kind.Chip && m.Size>Mathf.Max(.1f,speck))
                            ContactDust(m.Bounce,age-m.Bounce.Hit,m.Size*4,m.Turn);
                        if (m.Kind==Kind.Settled) break;
                        if (age>m.Land) c.a*=1-(age-m.Land)/Mathf.Max(.01f,m.Life-m.Land);
                        Vector3 u,w;
                        if (age>=m.Land)
                        {
                            if (m.Kind!=Kind.Chip)
                            {
                                SettleClod(m,p,c,false);
                                break;
                            }
                            // At rest the chip lies along the slope and stays
                            // put as the camera moves, instead of facing it.
                            var turn=m.Bounce.RestingFrame(m.Velocity,m.Fall);
                            u=turn*Vector3.right*s;
                            w=turn*Vector3.up*(.7f*s);
                            p.y-=.42f*m.Size;
                        }
                        else
                        {
                            // A short exposure follows the actual arc, including the bounce.
                            var travel=Vector3.ProjectOnPlane(p-Where(m,Mathf.Max(0,age-.0125f)),toward);
                            if (travel.sqrMagnitude>.00001f)
                            {
                                var axis=travel.normalized*s;
                                u=axis+travel*.5f;
                                w=Vector3.Cross(toward,axis)*.65f;
                                p-=travel*.5f;
                            }
                            else
                            {
                                u=puffRight[m.Turn]*s;
                                w=puffUp[m.Turn]*(s*.7f);
                            }
                        }
                        if (m.Kind!=Kind.Chip)
                        {
                            var spin=Turn(m.Turn+age*(8+m.Turn));
                            var across=u*spin.x+w*(1.32f*spin.y);
                            if (m.Length>s) across+=across.normalized*(m.Length-s);
                            var edge=ClodEdge(toward,across,s,spin.x);
                            var lit=c*(1+.57f*spin.x);
                            lit.a=c.a;
                            if (m.Land-age<SettleTime && !m.Bounce.Wet)
                                SettleClod(m,p,c,false,m.Land-age,across,edge);
                            else
                                QueueBillow(new Billow { Center=p, Across=across, Rise=edge, Low=c, High=lit, Clump=true, Phase=spin.y });
                            // A larger piece sheds a thin flake. Both follow
                            // the same fall, with a little lateral separation
                            // before the first contact. Only the solid lands.
                            float until=Mathf.Min(m.Bounce.Hit,.68f);
                            if (m.Kind==Kind.Clump && age<until && m.Size>pixel*.75f)
                            {
                                var spread=turns[(m.Turn*7)&(TurnSteps-1)];
                                var split=new Vector3(spread.x,.35f+.4f*spread.y,spread.y);
                                float offset=age*(1.45f+6*m.Size);
                                var flake=c;
                                flake.a*=Mathf.Min(1,(until-age)*6);
                                var sliver=(w*spin.x-u*spin.y)*.64f;
                                QueueBillow(new Billow { Center=p+split*offset, Across=sliver,
                                    Rise=Vector3.Cross(toward,sliver)*.51f, Low=flake, High=flake, Clump=true });
                            }
                            break;
                        }
                        // Draw loose grit with the weather mesh so smoke can
                        // soften its edges instead of solid diamonds on top.
                        Puff(p,u,w,c);
                        break;
                    }
                    case Kind.Spark:
                    {
                        // The solid layer renders before every smoke parcel,
                        // even those behind this fragment. Sort the swept
                        // segment with the soil, using its own depth and age.
                        float start=m.Fall>0 && age>=m.Bounce.Hit ? m.Bounce.Hit : 0;
                        var half=(p-Where(m,Mathf.Max(start,age-m.Trail)))*.5f;
                        var edge=Vector3.Cross(half,toward);
                        if (edge.sqrMagnitude<1e-10f) break;
                        c.a*=1-k*k;
                        var cold=c;
                        cold.a*=.18f;
                        // The tapered weather texture covers only the centre
                        // of the quad at full strength.
                        QueueBillow(new Billow { Center=p-half, Rise=half, Across=edge.normalized*(2.2f*thread), Low=cold, High=c });
                        break;
                    }
                }
            }
            moteCount=live;
        }

        // Rounds in flight and the flash of the guns that fired them. Rounds
        // from out of sight show only where they land.
        void Gunfire(Camera camera,Skirmish game,float tick,Vector3 toward,Vector3 right,Vector3 up,float pixel,FieldView view)
        {
            // Keep tracers at least a pixel and a half wide and flashes a few
            // pixels across however far out the view is, so a firefight reads
            // at the zoom it is played at, without enlarging whole bursts up close.
            float stroke=Mathf.Clamp(pixel*.92f,.012f,.22f);
            float scale=Mathf.Clamp(pixel*24,1,3.5f);
            var shots=view.ShotPoses;
            for (int i=0; i<shots.Count; ++i)
            {
                var shot=shots[i];
                float age=(tick-shot.Tick)*Skirmish.Step;
                float flight=shot.Flight;
                if (age<0 || age>flight+.45f) continue;
                // Retained history is longer than most visuals. Resolve a
                // moving rig or wall contact only while something can draw.
                bool mounted=shot.Weapon==Weapon.MountedGun;
                bool marksman=shot.Weapon==Weapon.Marksman, cannon=shot.Weapon==Weapon.Cannon, gun=mounted || shot.Weapon==Weapon.Machinegun,
                    auto=shot.Weapon==Weapon.Autocannon, rocket=shot.Weapon==Weapon.Launcher;
                float flash=gun ? .065f : cannon ? .19f : auto ? .115f : rocket ? .091f : .076f;
                const float hullFlash=.21f;
                bool impact=HeavyRound(shot) && shot.Strike!=Strike.Pass && game.Ticks>=shot.LandingTick &&
                    age<flight+(shot.StruckVehicle>=0 ? hullFlash : FlashLife);
                bool trace=!shot.DepartureOnly && age<flight && (!mounted || TracerRound(shot));
                bool lingering=!shot.DepartureOnly && marksman && age<flight+.45f;
                bool launch=(age<flash || trace || lingering) && view.ShowsLaunch(shot);
                if (!impact && !launch) continue;
                var rig=view.ShotRig(shot);
                Vector3 from=view.LaunchPoint(shot,rig,out var liveTip,sampleTip:launch && age<flash),to=shot.Impact;
                FieldView.VehicleRig hull=null;
                var normal=Vector3.zero;
                if (shot.StruckVehicle>=0) hull=view.HullContact(shot,from,out to,out normal);
                // A visible impact can light its surroundings even when the
                // source isn't known. Never light the hidden source itself.
                if (impact)
                {
                    bool light=shot.Weapon==Weapon.Autocannon;
                    if (hull!=null)
                    {
                        float after=1-(age-flight)/hullFlash;
                        // Keep the first few frames sharp, even on low particles.
                        var face=to+normal*.23f;
                        float radius=(light ? .58f : 1.23f)*Mathf.Sqrt(scale);
                        float heat=after*after;
                        FlashPuff(face,right*radius*1.9f,up*radius,new Color(5,1.35f,.29f,heat));
                        FlashPuff(face,right*radius*.74f,up*radius*.84f,new Color(5,4,2.8f,after));
                        Illuminate(camera,face+normal*.65f+Vector3.up*.6f,(light ? 49 : 145)*heat);
                    }
                    else if (shot.StruckVehicle<0)
                    {
                        var offset=shot.Strike==Strike.Wall || shot.Material!=CoverMaterial.None ?
                            shot.ImpactNormal*.6f : Vector3.up*.58f;
                        Illuminate(camera,to+offset,BlastEnergy(ShellSize(shot),(tick-shot.LandingTick)*Skirmish.Step));
                    }
                }
                if (!launch) continue;
                float length=Vector3.Distance(from,to);
                var along=(to-from)/Mathf.Max(.01f,length);
                if (trace)
                {
                    float t=shot.Fraction(tick-shot.Tick);
                    if (rocket)
                    {
                        var path=new Shot(shot,from,to);
                        var tip=RocketPoint(path,t);
                        var axis=(tip-RocketPoint(path,Mathf.Max(0,t-.025f))).normalized;
                        if (t>0) Rocket(tip,axis,toward,right,up,stroke,scale,Vector3.Distance(from,tip));
                    }
                    else
                    {
                        float travel=length*t;
                        var head=from+along*travel;
                        float tail=cannon ? 3.9f : auto ? 3.1f : gun ? 3.6f : marksman ? 4 : 2.6f;
                        float width=stroke*(cannon ? 3.2f : auto ? 2.45f : gun ? 1.9f : 1.5f);
                        if (cannon || auto)
                        {
                            tail*=(1.12f-.27f*t)*(.87f+.04f*(shot.Tick&7));
                            float size=Mathf.Max(width*1.85f,cannon ? .16f : .1f);
                            Puff(head,right*size,up*size,new Color(5,3.6f,1.3f,.94f));
                            width=Mathf.Max(width,cannon ? .075f : .048f);
                        }
                        float span=Mathf.Min(travel,Mathf.Min(length*.38f,tail));
                        if (mounted || TracerRound(shot))
                            Round(head-along*span,head,along,toward,width,
                                cannon ? 3.2f : auto ? 3.4f : gun ? 3.6f : 2.8f,Tracer(shot.Side),gun || cannon || auto);
                        else if (Landscape.DaylightFactor>0)
                            Streak(head-along*(span*.68f),head,toward,width*.42f,Color.clear,
                                new Color(.84f,.8f,.72f,.16f*Landscape.DaylightFactor));
                    }
                }
                // A marksman's round leaves a faint trail that lingers a moment.
                if (lingering)
                {
                    float fade=age<flight ? 1 : 1-(age-flight)/.45f;
                    var end=age<flight ? from+along*(length*age/flight) : to;
                    var trail=new Color(1.3f,1.25f,1.15f,.14f*fade);
                    Streak(from,end,toward,stroke*.5f,new Color(trail.r,trail.g,trail.b,0),trail);
                }
                if (age<flash)
                {
                    float fade=1-age/flash;
                    from=liveTip;
                    if (rig!=null && !shot.Anchored) along=rig.Bore;
                    float power=cannon ? 135 : auto ? 43 : mounted ? 16 : rocket ? 13 : gun || marksman ? 10 : 7;
                    Illuminate(camera,from+along*(cannon ? .7f : .18f),power*fade*fade);
                    if (cannon || auto) Plume(from,along,right,up,fade,(cannon ? 1.08f : .54f)*Mathf.Sqrt(scale),shot.Tick);
                    else if (rocket) Muzzle(from,along,toward,right,up,fade,1.15f,shot.Tick);
                    else Muzzle(from,along,toward,right,up,fade,scale*(mounted ? 1.48f : gun ? 1.15f : 1),shot.Tick);
                }
            }
            var grenades=view.GrenadePoses;
            for (int i=0;i<grenades.Count;i++)
                if (GrenadePoint(grenades[i],tick,out var point) && (!view.AirFeed || game.AirSeesPoint(point)))
                    Explosion(camera,grenades[i],point,game.Ticks,tick,right*scale,up*scale);
            var shells=view.RevealEnemies ? game.AllShells : game.Shells;
            for (int i=0;i<shells.Count;++i)
            {
                var shell=shells[i];
                float fired=BurstAge(shell.Tick,game.Ticks,tick);
                bool rack=Profile.RocketBattery(shell.Source);
                float flash=rack ? .24f : shell.Source==Role.Sokol ? .18f : .12f;
                bool boost=rack && fired<BoostTime;
                bool incoming=tick>=shell.Explosion-6 && tick<shell.Explosion;
                if (fired>=0 && (fired<flash || boost || incoming) && ShowsTube(game,view,shell))
                {
                    bool path=ShellTrace(shell,tick);
                    if (fired<flash && InView(camera,shell.Muzzle))
                    {
                        float fade=1-fired/flash;
                        float size=(shell.Source==Role.Sokol ? 1.42f : shell.Source==Role.Mortar ? .55f : .88f)*Mathf.Sqrt(scale);
                        var along=Tube(shell);
                        Plume(shell.Muzzle,along,right,up,fade,size,shell.Tick);
                        Illuminate(camera,shell.Muzzle+along*.4f,100*size*size*fade*fade);
                        if (boost && path)
                        {
                            var rear=Exhaust(shell,out var axis);
                            Plume(rear,-axis,right,up,fade,size*1.28f,shell.Tick);
                            Illuminate(camera,rear-axis,115*fade*fade);
                        }
                    }
                    if (path && fired>0 && (boost || incoming))
                    {
                        var head=shell.At(tick);
                        if (!InView(camera,head) || view.AirFeed && !game.AirSeesPoint(head)) continue;
                        var tail=shell.At(tick-1.6f);
                        var along=(head-tail).normalized;
                        if (boost)
                        {
                            float heat=1-Mathf.InverseLerp(.31f,BoostTime,fired);
                            float width=Mathf.Max(.115f,stroke*1.65f);
                            Rocket(head,along,toward,right,up,stroke,scale,Vector3.Distance(shell.Muzzle,head));
                            Round(tail,head,along,toward,width*heat,4,new Color(4,1.75f,.32f),false);
                            FlashPuff(head,right*width*5,up*width*5,new Color(5,1.24f,.13f,.86f*heat));
                        }
                        else Round(tail,head,along,toward,Mathf.Max(.063f,stroke),3,new Color(1.6f,.86f,.4f),true);
                    }
                }
                float age=BurstAge(shell.Explosion,game.Ticks,tick);
                if (shell.Smoke || (!shell.Burst && !view.RevealEnemies) || age<0 || age>=FlashLife) continue;
                Illuminate(camera,shell.Landing+Vector3.up*.8f,BlastEnergy(ShellSize(shell),age));
            }
        }

        // The visible tip stays hot briefly, but the expanding fringe cools
        // first. Rotate the smoke texture per lobe; keep the shape on pause.
        void Plume(Vector3 tip,Vector3 axis,Vector3 right,Vector3 up,float fade,float size,int seed)
        {
            float light=fade*fade;
            var core=tip+axis*(size*.38f);
            var front=core+axis*(size*(1.85f-fade));
            FlashPuff(front,right*size*2.6f,up*size*2.1f,new Color(4.7f,.55f,.035f,.6f*fade));
            for (int i=0;i<Particles/2;i++)
            {
                int k=(i*5+seed)%PuffCount;
                float radius=size*(.47f+.17f*(i%3));
                var at=front+axis*(size*.39f*(i%3))+puffRight[k]*(size*(1.22f-.53f*fade));
                FlashPuff(at,puffRight[k]*radius,puffUp[k]*radius,new Color(4.3f,.46f,.04f,.86f*light));
            }
            FlashPuff(front,right*size,up*size,new Color(5,1.24f,.25f,fade));
            FlashPuff(core,right*size*.79f,up*size*.79f,new Color(5,3.1f,1.45f,fade));
            FlashPuff(tip+axis*size*.14f,right*size*.36f,up*size*.36f,new Color(5,4,2.1f,fade));
        }

        // A rocket in flight: a dark body ahead of its motor's flame and glow.
        // Its smoke trail is laid down as motes when it is fired (Launch).
        void Rocket(Vector3 head,Vector3 along,Vector3 toward,Vector3 right,Vector3 up,float stroke,float scale,float travel)
        {
            float length=Mathf.Min(travel,1.15f*scale);
            var side=Vector3.Cross(along,toward).normalized;
            float width=Mathf.Max(.07f,stroke*1.85f);
            var tail=head-along*length;
            Vapour(tail,side*width*2.2f,head,side*width,new Color(3.1f,.72f,.07f,.2f),new Color(4,2.3f,.8f,.95f));
            Streak(head-along*(length*.63f),head,toward,width*.63f,new Color(3,.65f,.07f,0),new Color(5,3,.75f,.94f));
            float glow=Mathf.Min(.26f*scale,travel*.5f);
            Puff(head,right*glow,up*glow,new Color(4,2.25f,.58f,.85f));
            var nose=head+along*(.46f*scale);
            var edge=side*Mathf.Max(.05f,stroke*1.1f);
            Quad(head-edge,head+edge,nose+edge*.4f,nose-edge*.4f,new Color(.07f,.06f,.05f,1),new Color(.28f,.25f,.18f,1));
        }

        // A round in flight: a hot core fading to its tail inside a soft glow,
        // and for heavier guns the bright slug at its head.
        void Round(Vector3 tail,Vector3 head,Vector3 along,Vector3 toward,float width,float glow,Color hot,bool slug)
        {
            var side=Vector3.Cross(along,toward).normalized;
            var clear=new Color(hot.r,hot.g,hot.b,0);
            var halo=new Color(hot.r,hot.g,hot.b,.3f);
            var g=side*(width*glow);
            Quad(tail-g*.4f,tail,head,head-g,clear,clear,halo,clear);
            Quad(tail,tail+g*.4f,head+g,head,clear,clear,clear,halo);
            var s=side*width;
            var lit=hot;
            lit.a=.9f;
            Quad(tail-s*.32f,tail+s*.32f,head+s,head-s,new Color(hot.r*.6f,hot.g*.5f,hot.b*.5f,0),lit);
            if (slug) Quad(head-s*1.3f,head+along*(width*1.8f),head+s*1.3f,head-along*(width*1.8f),lit,lit);
        }

        // The hot core dies first, leaving a broken amber fringe moving
        // forward into the smoke. Variation is stable while paused.
        void Muzzle(Vector3 from,Vector3 along,Vector3 toward,Vector3 right,Vector3 up,float fade,float scale,int seed)
        {
            int k=(seed+Mathf.RoundToInt(13*from.x+7*from.z))&(PuffCount-1);
            float size=scale*(.115f+.004f*k);
            float heat=fade*fade;
            var core=from+along*(size*.58f);
            var front=core+along*(size*(2.9f-1.35f*fade));
            var side=Vector3.Cross(along,toward).normalized;
            FlashPuff(core,right*size*3.4f,up*size*2.8f,new Color(4.1f,.48f,.04f,.4f*heat));
            Vapour(from-along*size*.5f,side*size*.42f,front+along*size*1.9f,side*size*1.3f,
                new Color(6,3.5f,.92f,fade),new Color(3.8f,.46f,.04f,.28f*fade));
            var fringe=front+puffRight[k]*size*.42f;
            FlashPuff(fringe,puffRight[k]*size,puffUp[k]*size*.73f,new Color(4,.51f,.04f,.67f*fade));
            FlashPuff(core,right*size*1.12f,up*size*.94f,new Color(7,4.4f,1.83f,fade));
        }

        internal static float ThrowPhase(float tick,int until) =>
            Mathf.Clamp01((tick-(until-Grenade.Flight))/Grenade.Flight);

        internal static bool GrenadePoint(Grenade round,float tick,out Vector3 point)
        {
            float flight=Mathf.InverseLerp(round.Release,round.Tick+Grenade.Flight,tick);
            point=round.At(tick>=round.Tick+Grenade.Flight ? tick : round.Tick+flight*Grenade.Flight);
            return round.Side==0 || tick>=round.Release;
        }

        // Fraction 1 can reach the fuse time before combat publishes the burst.
        internal static float BurstAge(int explosion,int now,float tick) =>
            now<explosion ? -1 : (tick-explosion)*Skirmish.Step;

        void Explosion(Camera camera,Grenade round,Vector3 center,int now,float tick,Vector3 right,Vector3 up)
        {
            float age=BurstAge(round.Explosion,now,tick);
            if (age>=FlashLife) return;
            if (age<0)
            {
                // At command zoom keep the familiar gold marker. In close
                // views show the tumbling object with a much shorter glint.
                float marker=Mathf.InverseLerp(4,14,camera.orthographicSize);
                GrenadePoint(round,tick-Mathf.Lerp(.55f,2,marker),out var trail);
                var rim=new Color(1.7f,.99f,.28f,.25f+.75f*marker);
                Streak(trail,center,smokeForward,.014f+.034f*marker,Color.clear,rim);
                if (marker>0) Quad(center-right*.16f,center+up*.16f,center+right*.16f,center-up*.16f,rim,rim);
                float spin=Mathf.Min(tick-round.Tick,Grenade.Flight)*.63f;
                var u=(right*Mathf.Cos(spin)+up*Mathf.Sin(spin))*(.051f+.026f*marker);
                var v=(up*Mathf.Cos(spin)-right*Mathf.Sin(spin))*(.067f+.012f*marker);
                Quad(center-u-v,center+u-v,center+u+v,center-u+v,new Color(.016f,.015f,.01f),new Color(.23f,.22f,.14f));
                Quad(center-u+v*.7f,center+u+v*.7f,center+u+v,center-u+v,rim,rim);
                return;
            }
            // The burst owns the material and smoke. Keep the light sampled
            // here so it follows the same view filter as the flying marker.
            if (InRiver(center))
            {
                center.y=0;
                Puff(center+Vector3.up*.38f,right,up,new Color(3,1.86f,.91f,ImpactHeat(age)));
            }
            Illuminate(camera,center+Vector3.up*.38f,BlastEnergy(BlastCharge.Grenade.Scale,age));
        }

        public void Dispose()
        {
            if (weather && Shader.GetGlobalTexture(WeatherMap)==weather)
            {
                Shader.SetGlobalTexture(WeatherMap,Texture2D.blackTexture);
                Shader.SetGlobalVector(WeatherUV,Vector4.zero);
            }
            Object.Destroy(weather);
            if (litLastFrame)
            {
                System.Array.Clear(flashes,0,flashes.Length);
                Shader.SetGlobalVectorArray(Flashes,flashes);
            }
            Object.Destroy(tracks); Object.Destroy(scars); Object.Destroy(clouds); Object.Destroy(fire);
            Object.Destroy(contacts);
            Object.Destroy(dust); Object.Destroy(smoke); Object.Destroy(turbulence);
        }
    }
}
