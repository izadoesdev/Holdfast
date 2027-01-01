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
        const int StepCount = 2400;
        // Keep each pool aligned to whole excavation blocks and every blast in one slot.
        const int CraterSectors=8;
        internal const int CraterQuads=CraterSectors*5/2, PockCount=2048, CraterCount=256*CraterQuads;
        internal const int ScarCount=PockCount+CraterCount;
        internal int Particles=12;
        // Dust and smoke drift with the chimney smoke: the wind at a man's chest, and at any height over open ground.
        static readonly Vector3 Wind=WindAt(1.3f);
        static Vector3 WindAt(float height) => Landscape.Breeze*Laws.WindShare(height);
        static float Gusts(float time,Vector3 at) => .72f+.55f*Landscape.Gust(time,at.x,at.z);
        // What the picture is set to. A check player changes it while it runs, so nothing keeps a copy.
        static Tuning Set => Tuning.Now;
        static Color Spark => Tuning.Paint(Set.Spark);
        static Color Fragment => Tuning.Paint(Set.Fragment);
        // What marks reflect, linear: Marks.shader puts the light on them.
        static readonly Color32 Soot=new(3,2,2,221), ScorchCore=new(2,2,2,248), HoleInEarth=new(13,10,7,210), HoleInRoad=new(30,28,25,185);
        internal readonly Battlefield map;
        readonly Vector3[] imprints = new Vector3[TrackVertices];
        readonly Color32[] trackTint = new Color32[TrackVertices];
        // Wheels and belts. The colour holds how far across the strip, how deep and how far along.
        const int RutCount=4800;
        readonly Color32[] rutMarks=new Color32[RutCount*4], soleMarks=new Color32[StepCount*4];
        // Which print lies in a spot of 10 cm, so that a boot set down again where it stood finds its own.
        readonly int[] trodden=new int[1<<12];
        // Bullet holes, pocks and scorch marks. The owner is a building's id
        // plus one, so its holes go when it falls; 0 for marks on the ground.
        internal readonly Vector3[] scarAt = new Vector3[ScarCount*4];
        internal readonly Color32[] scarTint = new Color32[ScarCount*4];
        internal readonly WallStamp[] wallStamps=new WallStamp[ScarCount];
        internal struct WallStamp
        {
            public int Owner;
            public Vector3 Surface, Normal;
            public float Radius;
            public byte Alpha;
        }
        readonly Mesh clouds, shade, fire, contacts, stains;
        readonly Sheet tracks, wheels, soles, scars;
        readonly Material smoke, shadePaint, rutPaint, solePaint, scarPaint;
        // Plain colour for tracks, tracers and the shade under things.
        internal readonly Material Paint;
        internal readonly Texture3D turbulence;
        internal readonly DustView Storm;
        internal readonly struct TintVertex
        {
            public readonly Vector3 Position;
            public readonly Color Tint;
            public TintVertex(Vector3 point,Color tint) { Position=point; Tint=tint; }
        }

        internal struct CloudVertex
        {
            public Vector3 Position;
            public Color Tint;
            public Vector4 UV;
            public CloudVertex(Vector3 point,Color tint,Vector4 uv) { Position=point; Tint=tint; UV=uv; }
        }

        internal void RotorDisc(FieldView.RotorRig rotor,float alpha) => rotor?.Disc(contactPoints,alpha);

        // The first rider pays out the line. Later riders share it until the last lets go.
        readonly List<(Vector2 at,float floor,float beam,float tip,float alpha,float start,float last,Vector3 sway)> ropes=new();

        internal void FastRope(in Motion pose,float alpha,float tick,Vector3 sway)
        {
            var at=pose.RopeAt;
            float floor=pose.Lift-pose.Vault-pose.ClimbHeight*(1-pose.Climb);
            float sill=floor+pose.ClimbHeight,beam=sill+pose.ClimbWidth;
            for (int i=0;i<ropes.Count;i++)
            {
                var line=ropes[i];
                if (line.at!=at) continue;
                float tip=Mathf.Min(pose.Lift,sill-RopeFall(tick-line.start));
                if (line.last==tick) alpha=Mathf.Max(alpha,line.alpha);
                ropes[i]=(at,floor,beam,Mathf.Max(floor,Mathf.Min(tip,line.tip)),alpha,line.start,tick,sway);
                return;
            }
            ropes.Add((at,floor,beam,pose.Lift,alpha,tick,tick,sway));
        }

        static float RopeFall(float ticks)
        {
            float seconds=ticks*Skirmish.Step;
            return .5f*Siltline.Shell.Gravity*seconds*seconds;
        }

        void DrawRopes(Camera camera,float tick)
        {
            // Filter each line once across a pixel, including when the whole rope is narrower.
            const float diameter=1.75f*.0254f;
            float pixel=2*camera.orthographicSize/Mathf.Max(1,camera.pixelHeight);
            var across=camera.transform.right*.5f;
            var outer=across*(diameter+pixel);
            var inner=across*Mathf.Abs(diameter-pixel);
            for (int i=ropes.Count-1;i>=0;i--)
            {
                var (at,floor,beam,tip,alpha,_,last,sway)=ropes[i];
                float fall=RopeFall(tick-last), top=beam-fall;
                if (tick<last || top<=floor) { ropes.RemoveAt(i); continue; }
                float low=Mathf.Max(floor,tip-fall);
                var a=at.World(low)+sway*((low-floor)/(beam-floor));
                var b=at.World(top)+sway*((top-floor)/(beam-floor));
                var hemp=new Color(.084f,.066f,.039f,alpha*Mathf.Min(1,diameter/pixel));
                var edge=hemp;
                edge.a=0;
                Strip(-outer,-inner,edge,hemp);
                Strip(-inner,inner,hemp,hemp);
                Strip(inner,outer,hemp,edge);
                void Strip(Vector3 left,Vector3 right,Color l,Color r)
                {
                    contactPoints.Add(new(a+left,l)); contactPoints.Add(new(a+right,r));
                    contactPoints.Add(new(b+right,r)); contactPoints.Add(new(b+left,l));
                }
            }
        }

        internal const int WorkingQuads=4096;
        readonly List<TintVertex> sparks=new(WorkingQuads*4),contactPoints=new(WorkingQuads*4),stainPoints=new();
        readonly List<Vent> vents = new();
        internal int Sprites => (cloudCount+shades.Count+sparks.Count)/4;
        // The clouds played from film: explosions, and the dust of walls and falling houses.
        internal int FilmClouds
        {
            get
            {
                int count=0;
                for (int i=0;i<moteCount;i++) if (motes[i].Kind==Kind.Burst) count++;
                return count;
            }
        }
        readonly List<CloudVertex> shades=new(256);
        // Written in place (Point). The player's compiler copies a point several times on its way into a list, which was
        // half of what all effects cost in a big fight.
        CloudVertex[] cloud=new CloudVertex[WorkingQuads*4];
        int cloudCount;
        readonly List<ushort> faces=new();
        const int PuffCount = 16;
        readonly Vector3[] puffRight = new Vector3[PuffCount], puffUp = new Vector3[PuffCount];
        readonly Vector3[] rim = new Vector3[9];
        (int shape,bool cut,int repair)[] wallStates=new (int,bool,int)[64];
        ScarRing steps=new(0,StepCount), ruts=new(0,RutCount), pocks=new(0,PockCount), craters=new(PockCount,CraterCount);
        readonly List<(int start,int end)> scarTints=new(16);
        int firedThrough=-1;
        bool started => firedThrough>=0;
        float lastUpload, lastTick, priorTick;
        // The time over which the eye adds up light (Bloch's law, see FORMULAS).
        const float EyeSums=.075f;
        Skirmish battle;
        uint noise = 0x3cc0494f;

        // How hard this frame's blasts should jolt the view, 0 to 1.
        public float Jolt { get; private set; }

        readonly Lamps lamps;

        // One crackle per burning wreck or building, in the picture or beside it, and how hard that fire burns at this moment.
        public readonly List<(Vector3 At,float Megawatts)> Burning = new(6);
        // Hulls that burn where no picture of them is drawn. The pose pass gathers them before the fires are listed anew.
        internal readonly List<(Vector3 At,float Megawatts)> BurningOutside = new();

        readonly LandingSurface impactSurface=new();

        readonly Landscape landscape;
        // Asphalt, slabs and lawns, against sand and packed earth.
        readonly bool urban;
        // Snow lies, and breath and exhaust show.
        readonly bool frost;
        readonly Laws.Mist breath;
        readonly Vector3[] swiftOrbits;

        internal FieldEffects(Battlefield map,Transform parent,Landscape land)
        {
            this.map = map;
            urban=!map.Layout.Land.Desert;
            frost=map.Layout.Land.Celsius<0;
            if (frost) breath=Laws.Breath(map.Layout.Land.Celsius);
            lamps=new(map);
            Columns=map.Width/Bin;
            Rows=map.Height/Bin;
            firstPath=new int[Columns*Rows];
            swiftOrbits=SwiftOrbits(map);
            landscape=land;
            Paint = new Material(Resources.Load<Shader>("Field/Orders"));
            smoke = new Material(Resources.Load<Shader>("Field/Weather"));
            smoke.mainTexture = Resources.Load<Texture2D>("Field/Vapour");
            turbulence=Turbulence();
            smoke.SetTexture("_Turbulence",turbulence);
            Storm=new(map,turbulence);
            LoadReels();
            LoadCraters(parent);
            tracks=new(Layer("Tracks",parent,Paint),imprints,trackTint,0);
            rutPaint = new Material(Resources.Load<Shader>("Field/Ruts"))
                { mainTexture=Resources.Load<Texture2D>(Vale.SurveyPath(map.Layout.Id)+"Ground") };
            rutPaint.SetFloat("_Urban",urban ? 1 : 0);
            // Boots tread into ruts, so theirs come after, and each kind takes a spot of ground once.
            solePaint=new Material(rutPaint);
            rutPaint.renderQueue=solePaint.renderQueue-1;
            rutPaint.SetFloat("_Taken",8);
            wheels=new(Layer("Ruts",parent,rutPaint),new Vector3[RutCount*4],rutMarks,RutCount);
            soles=new(Layer("Boot prints",parent,solePaint),new Vector3[StepCount*4],soleMarks,StepCount);
            scarPaint = new Material(Resources.Load<Shader>("Field/Marks"));
            scars=new(Layer("Scars",parent,scarPaint),scarAt,scarTint,ScarCount);
            clouds = Layer("Chimneys",parent,smoke,out chimneys);
            // What the clouds throw their shade on lies behind all of them.
            shadePaint=new Material(smoke) { renderQueue=smoke.renderQueue-1 };
            shadePaint.EnableKeyword("_CLOUD_SHADE");
            shadePaint.SetFloat("_Adds",(float)BlendMode.Zero);
            shadePaint.SetFloat("_Keeps",(float)BlendMode.SrcColor);
            // Every place once, however many clouds shade it. The first of them marks it.
            shadePaint.SetFloat("_Mark",2);
            shadePaint.SetFloat("_Left",(float)CompareFunction.NotEqual);
            shadePaint.SetFloat("_Marks",(float)StencilOp.Replace);
            shade=Layer("Cloud shade",parent,shadePaint);
            OpenLarge();
            fire = Layer("Gunfire",parent,Paint);
            contacts=Layer("Contact shade",parent,Paint);
            stains=Layer("Soot and cloth",parent,scarPaint);
            // Prime the dynamic meshes with empty draw ranges during load.
            Fit<CloudVertex>(clouds,0,faces);
            Upload(shade,shades,faces);
            Upload(fire,sparks,faces);
            Upload(contacts,contactPoints,faces);
            Upload(stains,stainPoints,faces);
            var bounds=new Bounds(new Vector3(map.Width*.5f,0,map.Height*.5f),new Vector3(map.Width+15,45,map.Height+14));
            tracks.Open(bounds);
            wheels.Open(bounds,newestFirst:true);
            soles.Open(bounds,newestFirst:true);
            scars.Open(bounds);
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
                    top=house.HasTerrace ? house.Floor+house.RoofLevel+1.78f : house.Desert ? 8.62f : 8.37f;
                }
                vents.Add(new Vent { Pot=house.ToWorld(flue).World(map.Natural(house.Center)+top), House=house });
            }
        }

        internal static Mesh Layer(string name,Transform parent,Material mat,bool shaded=true) => Layer(name,parent,mat,out _,shaded);

        static Mesh Layer(string name,Transform parent,Material mat,out MeshRenderer r,bool shaded=true)
        {
            var o = new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            o.transform.SetParent(parent,false);
            var mesh = new Mesh {name=name};
            mesh.MarkDynamic();
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            r = o.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = shaded;
            return mesh;
        }

        // Two triangles for every four points.
        internal static int QuadCorner(int i) => i/6*4+(i%6<3 ? i%6 : i%6==3 ? 0 : i%6-2);

        static void QuadIndices(Mesh mesh,int vertices,bool lastFirst=false)
        {
            int length=vertices/4*6;
            var triangles=ArrayPool<int>.Shared.Rent(length);
            try
            {
                for (int i=0;i<length;i++) triangles[i]=QuadCorner(lastFirst ? length-6-i+i%6*2 : i);
                mesh.SetTriangles(triangles,0,length,0,false);
            }
            finally { ArrayPool<int>.Shared.Return(triangles); }
        }

        // Neighbouring strips share both corners, even through a turn, and the depth the soil gives there.
        // Ruts.shader shapes the floor, the walls and the soil pressed out beside them.
        internal void WheelPrint(Vector2 from,Vector2 across,Vector2 to,Vector2 next,float track,VehicleSpec spec,float load)
        {
            const float reach=1.6f, deepest=.5f;
            float width=spec.Ride.Tread*reach;
            for (int sign=-1;sign<=1;sign+=2)
            {
                var a=from+across*(sign*track);
                var b=to+next*(sign*track);
                var step=b-a;
                if (step.sqrMagnitude<.0001f) continue;
                var p=(a+b)*.5f;
                if (map.Sheltered(p) || map.Bridge(p)) continue;
                Traffic(p,step,true,step);
                var edge=across*width;
                var end=next*width;
                int n=wheels.Lay(ruts.Next(),Print(a-edge),Print(b-end),Print(b+end),Print(a+edge),true);
                byte start=Sink(a), finish=Sink(b);
                rutMarks[n]=new Color32(0,start,0,255);
                rutMarks[n+1]=new Color32(0,finish,255,255);
                rutMarks[n+2]=new Color32(255,finish,255,255);
                rutMarks[n+3]=new Color32(255,start,0,255);
            }

            byte Sink(Vector2 at) =>
                (byte)Mathf.RoundToInt(255*Mathf.Clamp01(spec.Contact(Laws.SoilAt(map,at),load).Depth/deepest));
        }

        Vector3 Print(Vector2 at) => at.World(map.GroundHeight(at)+.016f);

        // A sole as deep as the soil under it gives, .5 m long and .3 wide with what slumps and what it presses out.
        internal void Bootprint(Vector2 p,Vector2 forward,float scale,LandingSurface surface,Vector2 travel)
        {
            const float deepest=.1f;
            if (map.Sheltered(p) || map.Bridge(p)) return;
            Traffic(p,forward*(.143f*scale),false,travel);
            // Broken masonry takes no print.
            if (surface!=null && surface.Floor(p.World(0))>map.GroundHeight(p)+.05f) return;
            var along=forward*(.25f*scale);
            var side=Vector2.Perpendicular(forward)*(.15f*scale);
            Vector3 heel=Corner(p-along-side), toe=Corner(p+along+side);
            ref int last=ref trodden[unchecked((uint)((int)(p.x*10)+(int)(p.y*10)*map.Width*10)*2654435761u)>>20];
            if (soles.Lies(last,heel,toe)) return;
            int n=soles.Lay(last=steps.Next(),heel,Corner(p+along-side),toe,Corner(p-along+side),true);
            byte sunk=(byte)Mathf.RoundToInt(255*Mathf.Clamp01(Laws.BootDepth(Laws.SoilAt(map,p))/deepest));
            soleMarks[n]=new Color32(0,sunk,0,0);
            soleMarks[n+1]=new Color32(0,sunk,255,0);
            soleMarks[n+2]=new Color32(255,sunk,255,0);
            soleMarks[n+3]=new Color32(255,sunk,0,0);

            Vector3 Corner(Vector2 at)
            {
                return surface!=null ? at.World(surface.Floor(at.World(0))+.009f) : Print(at);
            }
        }

        public void Render(Camera camera,float time,Skirmish game,float fraction,HashSet<int> openRoofs,FieldView field)
        {
            Jolt=0;
            float tick=game.Ticks+fraction;
            battle=game;
            if (landscape?.Snow is {} snow)
            {
                field.sight.ShowTracks(landscape);
                snow.Record(game,rutPaint);
            }
            // WeatherTracks records this frame's phase. Publish pending marks
            // even when the field clock has stopped or been set back.
            if (time<=trackTime) lastUpload=float.NegativeInfinity;
            bool dug=GroundChanged;
            long clock=Timings.Now;
            Frame.Part((e:this,time),static x => x.e.WeatherTracks(x.time));
            Frame.Part((e:this,field),static x => x.e.RefreshWalls(x.field,x.field.WallCount));
            bool hadClouds=cloudCount!=0, hadShades=shades.Count!=0, hadSparks=sparks.Count!=0, hadStains=stainPoints.Count!=0;
            cloudCount=0;
            if (hadShades) shades.Clear();
            if (hadSparks) sparks.Clear();
            if (hadStains) stainPoints.Clear();
            var air=new AirView(camera);
            Frame.Part((e:this,air),static x => x.e.LayCraters(x.air));
            Frame.Part((e:this,air,tick),static x => x.e.LayBurnt(x.air,x.tick));
            Frame.Part((e:this,game,field,air),static x => x.e.SiteActivity(x.game,x.field,x.air));
            BeginSmoke(camera,air);
            for (int i=0; i<PuffCount; ++i)
            {
                float spin=i*2.17f+time*.182f;
                float cos=Mathf.Cos(spin),sin=Mathf.Sin(spin);
                puffRight[i]=smokeRight*cos+smokeUp*sin;
                puffUp[i]=smokeUp*cos-smokeRight*sin;
            }
            Chimneys(time,openRoofs,field.Stoves);
            Frame.Part((e:this,field,game,fraction),static x => x.e.DrawAircraft(x.e.lens,x.field,x.game,x.fraction,x.e.pixel));
            clock=Timings.Lap(Timings.Part.Lasting,clock);
            Spawn(game,tick,field);
            if (thuds.Count!=0) Thuds(tick);
            clock=Timings.Lap(Timings.Part.Pieces,clock);
            Burning.Clear();
            Burning.AddRange(BurningOutside);
            var viewer=(field.RevealEnemies,field.AirFeed,game.Viewer);
            if (sourceViewer!=viewer)
            {
                sourceViewer=viewer;
                sources.Clear();
                leaving.Clear();
                foreach (var soot in soots) soot.Asked=-1;
            }
            sourceTick=game.Ticks;
            nextSource=0;
            DrawFire(game,field,tick);
            clock=Timings.Lap(Timings.Part.Fires,clock);
            if (soots.Count!=0) Frame.Part((e:this,field),static x => x.e.DrawSoot(x.field));
            bool clearing=map.Cleared.Count>0 && game.Ticks-map.Cleared[^1].tick<42;
            float wildlife=1-Mathf.InverseLerp(14,32,air.Height);
            if (wildlife>0)
            {
                Frame.Part((e:this,air,time,wildlife),static x => x.e.BirdFlight(x.air,x.time,x.wildlife));
                if (air.Height<20) Frame.Part((e:this,time,field),static x => x.e.Washing(x.time,x.field));
            }
            if (clearing) Frame.Part((e:this,tick,time,game.Viewer),static x => x.e.Clearing(x.tick,x.time,x.Viewer));
            clock=Timings.Lap(Timings.Part.Lasting,clock);
            if (burnt.Count!=0) Frame.Part((e:this,time),static x => x.e.Smoulders(x.time));
            if (dents.Count!=0 && smokeView.Height<60) Frame.Part((e:this,field,tick),static x => x.e.Scars(x.field,x.tick));
            if (fleet.Count!=0) Frame.Part((e:this,game,time,field.Thermal),static x => x.e.Fleet(x.game,x.time,x.Thermal));
            if (!field.RevealEnemies) Frame.Part((e:this,game),static x => x.e.FarDust(x.game));
            Frame.Part(field,static field => field.DrawSalvage());
            clock=Timings.Lap(Timings.Part.Fires,clock);
            if (moteCount>0) Motes(field,tick,dug);
            Frame.Part(clods,static pieces => pieces.Upload());
            Frame.Part(scraps,static pieces => pieces.Upload());
            Frame.Part(wreckage,static pieces => pieces.Upload());
            Timings.Lap(Timings.Part.Pieces,clock);
            // Landings in Spawn and Motes can write the last marks before pause.
            if (scarTints.Count>0 || (steps.Pending>0 || ruts.Pending>0 || pocks.Pending>0 || craters.Pending>0) && time-lastUpload>.081f)
                Frame.Part((e:this,time),static x => x.e.UploadMarks(x.time));
            if (map.Smoke.Count!=0) GroundSmoke(camera,game,tick,field);
            // The camera returns to a bank or a fire as it stands, not to a fade it missed.
            for (int i=sources.Count-1;i>=0;i--)
                if (sources[i].At!=tick) sources.RemoveAt(i);
            if (game.SmokeThrows.Count!=0) Frame.Part((e:this,game,tick,field),static x =>
                x.e.DrawSmokeThrows(x.e.lens,x.game,x.tick,x.e.smokeRight,x.e.smokeUp,x.e.pixel,x.field));
            if (pixel<.045f) Frame.Part((e:this,field),static x => x.field.SmokeBreaks(x.e,x.e.smokeForward,x.e.pixel));
            if (game.Shots.Count!=0 || field.GrenadePoses.Count!=0 || game.Shells.Count!=0) Gunfire(game,tick,field);
            if (field.AirFeed) Frame.Part((e:this,field,game,tick),static x => x.e.AirEffects(x.field,x.game,x.tick,x.e.smokeRight,x.e.smokeUp));
            if (game.Flares.Count!=0) DrawLight(game,tick,field);
            if (game.Helicopters.Burning.Count!=0) DrawDecoys(game,tick,field);
            landscape.Lit(lamps.Publish(smokeView,field));
            if (hadSparks || sparks.Count!=0) Frame.Part(this,static e => Upload(e.fire,e.sparks,e.faces));
            if (hadStains || stainPoints.Count!=0) Frame.Part(this,static e => Upload(e.stains,e.stainPoints,e.faces));
            clock=Timings.Now;
            Frame.Part(this,static e => e.DrawSmoke());
            Frame.Part(this,static e => e.FindLarge());
            if (hadClouds || cloudCount!=0 || halved || !large.Built) Frame.Part(this,static e => e.ShowClouds());
            Timings.Lap(Timings.Part.Smoke,clock);
            if (hadShades || shades.Count!=0) Frame.Part(this,static e => Upload(e.shade,e.shades,e.faces));
            (shading.Any,shading.Twice)=(shades.Count!=0,false);
            Frame.Part((e:this,camera,game,fraction,field.RevealEnemies),static x => x.e.Storm.Show(x.camera,x.game,x.fraction,x.RevealEnemies));
            Frame.Part(this,static e => e.DrawTwice());
        }

        const float ChimneyRate=.144f; // one over the seconds a puff lasts

        // Where the smoke of a house comes from, and came from. When that changes, the last place gives no more and the new one
        // starts, and what is in the air drifts on.
        sealed class Vent
        {
            internal Vector3 Pot;
            internal Structure House;
            internal readonly List<(Vector3 at,bool chimney,float from,float until)> Places=new(1);
            float seen=float.PositiveInfinity;

            internal void Follow(Battlefield map,float time)
            {
                // The first look, or a clock set back, finds everything as it has long been.
                bool fresh=time<seen;
                seen=time;
                if (fresh) Places.Clear();
                else while (Places.Count>0 && (time-Places[0].until)*ChimneyRate>1) Places.RemoveAt(0);
                (Vector3 at,bool chimney)? now=House.Collapsed ? (House.Center.World(map.Natural(House.Center)+.24f),false) :
                    House.Stage>=3 || House.Plan!=null && House.Damaged ? null :
                    (House.Damaged ? Pot+1.2f*Vector3.down : Pot,true);
                if (Places.Count>0 && Places[^1] is var last && last.until==float.PositiveInfinity)
                {
                    if (now==(last.at,last.chimney)) return;
                    last.until=time;
                    Places[^1]=last;
                }
                if (now is {} place) Places.Add((place.at,place.chimney,fresh ? float.NegativeInfinity : time,float.PositiveInfinity));
            }
        }

        void Chimneys(float time,HashSet<int> openRoofs,List<Vector3> stoves)
        {
            // Bound the entire bent plume, including the largest rotating
            // corner. A screen fraction hides tall smoke at close range and
            // builds plumes hundreds of metres offscreen at map scale.
            const float rate=ChimneyRate,frequency=1.36f;
            var middle=Landscape.Breeze*((1/rate+.24f*2/frequency)*.5f)+Vector3.up*3;
            float reach=middle.magnitude+1+(.23f+2.65f)*1.72f*Mathf.Sqrt(2);
            Frame.Each((e:this,time,middle,reach,openRoofs),vents.Count,static (x,i) =>
            {
                var (e,time,middle,reach,openRoofs)=x;
                var vent=e.vents[i];
                vent.Follow(e.map,time);
                if (openRoofs.Contains(vent.House.Id) && !vent.House.Collapsed) return;
                foreach (var (at,chimney,from,until) in vent.Places)
                    Plume(e,time,middle,reach,at,chimney,Mathf.Max(0,time-until),time-from);
            },static (x,i) => Frame.Of(x.e.vents[i].House));
            Frame.Each((e:this,time,middle,reach,stoves),stoves.Count,static (x,i) =>
                Plume(x.e,x.time,x.middle,x.reach,x.stoves[i],true,0,float.PositiveInfinity));

            // Only the puffs that left between so many seconds ago and so many.
            static void Plume(FieldEffects e,float time,Vector3 middle,float reach,Vector3 origin,bool chimney,float youngest,float oldest)
            {
                if (!e.smokeView.Contains(origin+middle,reach)) return;
                // Revealing or losing a site must not rephase the other plumes.
                int seed=Mathf.RoundToInt(origin.x*17+origin.z*31)&255;
                var color=chimney ? new Color(.681f,.688f,.679f,.213f) : new Color(.105f,.091f,.076f,.42f);
                float opacity=color.a;
                // Integrate the wind over each puff's lifetime. A gust carries
                // the older smoke onward instead of swinging the whole column.
                float phase=time*frequency-origin.x*.23f-origin.z*.09f;
                float now=Mathf.Cos(phase);
                float eddy=time*.7f+seed*2.4f;
                if (chimney && youngest==0)
                {
                    var foot=new Color(color.r,color.g,color.b,opacity*.48f);
                    e.Volume(origin+Vector3.up*.07f,.155f,foot,color,seed,time);
                }
                float clock=time*rate, offset=seed*.3f;
                for (int i=0; i<e.Particles; ++i)
                {
                    float t=clock+(float)i/e.Particles+offset;
                    t-=Mathf.Floor(t);
                    if (t<youngest*rate || t>oldest*rate) continue;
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
                    e.Volume(point,size,color,color,i+seed*7,age);
                }
            }
        }

        void DrawLight(Skirmish game,float tick,FieldView field)
        {
            Frame.Each((e:this,game,tick,field),game.Flares.Count,static (x,k) =>
            {
                var (e,game,tick,field)=x;
                var (right,up,pixel)=(e.smokeRight,e.smokeUp,e.pixel);
                var map=e.map;
                var flare=game.Flares[k];
                float age=flare.Age(tick);
                var star=flare.At(age,map.Size);
                bool own=flare.Side==game.Viewer && !field.AirFeed;
                // Seeing the burning star must never draw a line back to a hidden launcher.
                if (age<0)
                {
                    if (!own && !field.RevealEnemies) return;
                    var tail=flare.At(Mathf.Max(-ParachuteFlare.Loft,age-.085f),map.Size);
                    e.Streak(tail,star,e.smokeForward,Mathf.Max(.036f,pixel),Color.clear,Spark);
                    e.FlashPuff(star,right*.31f,up*.31f,new Color(5,2,.5f,.8f));
                    return;
                }
                float share=own ? 1 : e.SourceShare(flare.Tick,flare.Open,tick,(field,star),static s=>s.field.ShowsBlast(s.star));
                if (share<=0) return;
                float light=ParachuteFlare.Strength(age)*share;
                float phase=age*4+flare.Open.x+flare.Open.z;
                float flicker=light*(1+.035f*Mathf.Sin(phase*5)+.018f*Mathf.Sin(phase*9));
                float height=star.y-map.Elevation(star.Ground());
                float size=Mathf.Clamp(pixel*2.4f,.21f,.62f)*(1+.7f*Mathf.Exp(-age*4));
                // Only the flare flies in compressed metres. Keep its real lux and its rule's slant cutoff.
                float candela=ParachuteFlare.Candela*light, pool=Laws.LightPool(height,candela);
                if (pool>0) e.Illuminate(star,candela/(Person.FootScale*Person.FootScale),size,pool+height*height,white:true);
                if (!e.smokeView.Contains(star,8)) return;
                e.FlashPuff(star,right*size*9,up*size*9,new Color(3.8f,1.65f,.41f,.19f*flicker));
                e.Incandescent(star,right*size*2,up*size*2,1.18f,flicker);
                e.FlashPuff(star,right*size,up*size,new Color(9,8,5,light));

                // Smoke rises from past positions while burning grains fall away under gravity.
                for (int i=0;i<e.Particles;i++)
                {
                    float t=Mathf.Repeat(age*.36f+i/(float)e.Particles,1), drift=t/.36f;
                    if (drift<=age)
                    {
                        var puff=flare.At(age-drift,map.Size)+(Wind+Vector3.up*1.43f)*drift;
                        puff.z+=.44f*t*Mathf.Sin(phase-9*t);
                        float alpha=.36f*(1-t)*ParachuteFlare.Strength(age-drift)*share;
                        e.Volume(puff,.21f+1.17f*t,new Color(.53f,.41f,.27f,alpha),
                            new Color(.48f,.49f,.53f,alpha*.67f),i,drift);
                    }
                    float life=Mathf.Repeat(age*1.4f+Variation(flare.Open.z,i),1);
                    if (age<life*.7f || pixel>.12f) continue;
                    var velocity=Turn(i*2.4f).World(-.35f)+Wind*.5f;
                    var end=star+velocity*life-Vector3.up*(2.4f*life*life);
                    var trail=(velocity-Vector3.up*(4.8f*life))*.065f;
                    e.Streak(end-trail,end,e.smokeForward,Mathf.Max(.009f,pixel*.55f),Color.clear,
                        new Color(6,3-2*life,.4f,(1-life)*light));
                }
                if (pixel<.16f) e.FlareCanopy(star,age,light);
            },static (x,k) => ($"Flare of side {x.game.Flares[k].Side}",x.game.Flares[k].Open.Ground()));
        }

        void FlareCanopy(Vector3 star,float age,float light)
        {
            float spread=Mathf.SmoothStep(0,.82f,age/.48f);
            var rim=star+Vector3.up*2.35f+Wind*.41f+Vector3.forward*(.19f*Mathf.Sin(age*2.2f));
            var cap=rim+Vector3.up*(spread*.55f);
            var line=new Color(.64f,.47f,.31f,light*.74f);
            var edge=new Color(.39f,.25f,.13f,light);
            var cloth=new Color(.96f,.74f,.42f,light);
            var a=Vector3.right*spread;
            for (int i=1;i<=8;i++)
            {
                var b=Turn(i*Mathf.PI/4).World(0)*spread;
                Streak(star,rim+a,smokeForward,.009f,line,line);
                Quad(rim+a,rim+b,cap+b*.36f,cap+a*.36f,edge,cloth);
                Quad(cap+a*.36f,cap+b*.36f,cap,cap,cloth,cloth);
                a=b;
            }
        }

        struct SourceSight
        {
            internal int Tick, Asked;
            internal Vector3 Origin;
            internal float Seen, At, Share;
            internal bool InSight;
        }
        readonly List<SourceSight> sources=new(8);
        (bool reveal,bool air,int viewer) sourceViewer;
        int sourceTick;

        // Whether anyone sees a smoke bank, a fire or a flare is a yes or no each tick. The answer takes a look from every man
        // and drone, so the frames of one tick share it. A ducking guard keeps it, and one first seen fully formed
        // gathers over the same second as a fresh one.
        int nextSource;
        float SourceShare<T>(int born,Vector3 origin,float tick,T about,System.Func<T,bool> seen)
        {
            // They are asked for in the same order in every picture, so it is mostly the one after the last.
            int i=nextSource;
            if (i>=sources.Count || sources[i].Tick!=born || sources[i].Origin!=origin)
            {
                i=sources.Count-1;
                while (i>=0 && (sources[i].Tick!=born || sources[i].Origin!=origin)) --i;
            }
            nextSource=i<0 ? sources.Count+1 : i+1;
            var source=i>=0 ? sources[i] : new SourceSight { Tick=born, Origin=origin,
                Seen=float.NegativeInfinity, At=tick };
            if (i<0 || source.Asked!=sourceTick)
            {
                source.Asked=sourceTick;
                source.InSight=seen(about);
                if (i<0 && source.InSight) source.Share=1;
            }
            if (source.InSight) source.Seen=tick;
            source.Share=Mathf.MoveTowards(source.Share,tick-source.Seen<GroundSight.Duck ? 1 : 0,Mathf.Max(0,tick-source.At)/22);
            source.At=tick;
            if (i>=0) sources[i]=source;
            else sources.Add(source);
            return Mathf.SmoothStep(0,1,source.Share);
        }

        float SmokeShare(Skirmish game,FieldView field,in SmokeCloud cloud,float tick) =>
            SourceShare(cloud.Tick,cloud.Origin,tick,(game,field,cloud),
                static s=>s.field.RevealEnemies || s.game.VisibleSmoke(s.cloud,s.field.AirFeed));

        // Reconstruct the whole bank from its game tick. Returning to view
        // partway through a cloud never restarts its expansion or drift.
        void GroundSmoke(Camera camera,Skirmish game,float tick,FieldView field)
        {
            Frame.Each((e:this,camera,game,tick,field),map.Smoke.Count,static (x,index) =>
            {
                var (e,camera,game,tick,field)=x;
                var map=e.map;
                float aspect=camera.aspect;
                var cloud=map.Smoke[index];
                if (cloud.Dust) return;
                var center=cloud.Center(tick);
                float age=(tick-cloud.Tick)*Skirmish.Step-TubeDelay(cloud.SmokeTube);
                if (age<0) return;
                // Nobody threw the smoke of a burning house.
                bool soot=cloud.Side==0;
                // A close inspection can fill the screen with just the edge, and a column stands over its house.
                var v=camera.WorldToViewportPoint(center);
                float margin=(soot ? 14 : 8)/e.smokeView.Height;
                bool outside=Mathf.Abs(v.y-.5f)>.5f+margin || Mathf.Abs(v.x-.5f)>.5f+margin/aspect;
                if (outside && (cloud.SmokeTube==0 || age>=FlashLife)) return;
                float share=e.SmokeShare(game,field,cloud,tick);
                if (share<=0) return;

                var origin=cloud.Origin;
                if (soot)
                {
                    e.RoofSmoke(cloud,index,share,tick);
                    return;
                }
                float seed=Mathf.Repeat(origin.x*.173f+origin.z*.47f+(cloud.Tick&255)*.317f,1);
                float gust=Landscape.Gust(tick*Skirmish.Step,center.x,center.z);
                center.y=origin.y;
                e.Screen(cloud,center,age,seed,gust,share,outside);
            },static (x,index) => ($"Smoke of side {x.e.map.Smoke[index].Side}",x.e.map.Smoke[index].Origin.Ground()));
        }

        // Washing is strung between two wall brackets. The pins stay on the
        // sagging line; the loose hems move with the same gust as nearby grass.
        // It comes down with its wall, and the cloths fall over outwards until the dust has covered them.
        void Washing(float time,FieldView field)
        {
            const float Buried=5;
            float close=1-Mathf.InverseLerp(13,20,smokeView.Height);
            foreach (var house in map.Structures)
            {
                if (house.Model!="Farm" || house.Fortification>0 || house.Id%4==3 ||
                    field.Washing(house) is not var (fell,shown) || fell>Buried) continue;
                var origin=house.Center.World(map.Natural(house.Center)+2.68f);
                var rotation=Quaternion.Euler(0,house.Yaw,0);
                var outward=rotation*Vector3.left*(house.Id%3==1 ? -1 : 1);
                var along=rotation*Vector3.forward;
                var center=origin+outward*3.43f;
                if (!InView(lens,center,.4f,.4f)) continue;
                var down=Vector3.down;
                float opacity=close*shown*(1-Mathf.InverseLerp(.6f*Buried,Buried,fell)), sunk=.5f*Laws.Sinking*fell*fell;
                // How far the ground holds it up there.
                float Held(Vector3 at) => fell>0 ? Mathf.Max(0,map.Elevation(at.Ground())+.05f-at.y+sunk) : 0;
                Vector3 Sunk(Vector3 at) => at+down*(sunk-Held(at));
                var cord=new Color(.11f,.086f,.058f,opacity);
                Vector3 Line(float x) => Sunk(center+along*x+down*(.21f-.038f*x*x));
                for (int end=-1;end<=1;end+=2)
                {
                    var p=Line(2.32f*end);
                    var q=p-outward*.61f;
                    Lit(q,q+down*.072f,p+down*.072f,p,cord,cord);
                    Lit(q-along*.032f,q+along*.032f,p+along*.032f,p-along*.032f,cord,cord);
                }
                for (int i=0;i<8;i++)
                {
                    var p=Line((i-4)*.58f);
                    var q=Line((i-3)*.58f);
                    Lit(p,q,q+down*.021f,p+down*.021f,cord,cord);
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
                    // A cloth in front of a burning window chars and is gone.
                    float burnt=Scorched(house,Line((i-2)*.87f),outward), left=1-Mathf.SmoothStep(0,1,(burnt-1.5f)/2);
                    if (left<=0) continue;
                    height*=left;
                    tint=Color.Lerp(tint,new Color(.02f,.016f,.012f,opacity),Mathf.SmoothStep(0,1,(burnt-.5f)/2));
                    Vector3 top=default,hem=default;
                    for (int j=0;j<=6;j++)
                    {
                        float x=(i-2)*.87f+width*(j/6f-.5f);
                        var a=Line(x);
                        float wave=Mathf.Sin(time*4.2f+x*9+house.Id);
                        float gust=Landscape.Gust(time,a.x,a.z);
                        var b=a+down*(height-.1f*gust)+outward*(.15f+.22f*gust+.087f*wave);
                        if (fell>0 && map.Elevation(b.Ground())+.05f-b.y is >0 and var laid) b+=outward*(.8f*laid)-down*laid;
                        if (j>0)
                        {
                            var shade=tint*(.63f+.18f*wave);
                            shade.a=opacity;
                            Lit(top,a,b,hem,tint,shade);
                        }
                        top=a; hem=b;
                    }
                }
            }
        }

        // The parallel lens has one scale. Both ground views widen with depth.
        readonly struct AirView
        {
            const float Spare=1.1f; // Room for wings and camera shake.
            public readonly float Width,Height;
            // The rows of the matrix into the lens. Every parcel of smoke asks, and the matrix itself is copied at each call.
            readonly Vector4 across,up,ahead;
            readonly Matrix4x4 back;
            readonly float room,widens,far;

            public AirView(Camera camera)
            {
                var eye=camera.worldToCameraMatrix;
                (across,up,ahead)=(eye.GetRow(0),eye.GetRow(1),eye.GetRow(2));
                back=camera.cameraToWorldMatrix;
                Height=camera.orthographicSize;
                Width=Height*camera.aspect;
                far=camera.farClipPlane;
                (room,widens)=camera.orthographic ? (Spare,0f) :
                    (0f,Spare*Mathf.Tan(.5f*camera.fieldOfView*Mathf.Deg2Rad)/Height);
            }

            // The ground at this place of the picture, from -1 to 1 across and up. False where the sky is.
            public bool Ground(float x,float y,Battlefield map,out Vector3 at)
            {
                float open=widens*Height/Spare;
                var from=back.MultiplyPoint3x4(widens>0 ? Vector3.zero : new(x*Width,y*Height,0));
                var ray=back.MultiplyVector(widens>0 ? new(x*Width/Height*open,y*open,-1) : Vector3.back);
                at=from;
                if (ray.y>-.01f) return false;
                // Hills are low against the way the lens looks down, so the second try is close enough.
                for (int i=0;i<2;i++) at=from+ray*((map.Bed(at.Ground())-from.y)/ray.y);
                return widens==0 || (at-from).sqrMagnitude<far*far;
            }

            // Metres from the edge of the picture.
            float Outside(in Vector3 point)
            {
                float z=Along(ahead,point), open=room-widens*z, x=Along(across,point), y=Along(up,point);
                if (x<0) x=-x;
                if (y<0) y=-y;
                x-=Width*open;
                y-=Height*open;
                if (y>x) x=y;
                if (widens<=0) return x;
                if (z>x) x=z;
                return -z-far>x ? -z-far : x;
            }

            static float Along(in Vector4 row,in Vector3 p) => row.x*p.x+row.y*p.y+row.z*p.z+row.w;

            public bool Contains(in Vector3 point,float radius=0) => Outside(point)<=radius;

            public float OutsideSquared(Vector3 point)
            {
                float open=(room-widens*Along(ahead,point))/Spare;
                float x=Mathf.Max(0,Mathf.Abs(Along(across,point))-Width*open), y=Mathf.Max(0,Mathf.Abs(Along(up,point))-Height*open);
                return x*x+y*y;
            }

            public float ProjectedRadius(in Vector3 point,float radius)
            {
                if (widens==0) return radius;
                float depth=-Along(ahead,point);
                return depth<=0 ? 0 : radius*Spare/(widens*depth);
            }

            public bool Contains(Vector3 center,Vector3 across,Vector3 rise) =>
                Overlaps(center,across.sqrMagnitude+rise.sqrMagnitude);

            public bool CoversTrail(Vector3 tail,Vector3 head,float width) =>
                Overlaps((tail+head)*.5f,(head-tail).sqrMagnitude*.25f+width*width);

            // Every corner, including the clod ridge, fits inside (|u|+|v|)² <= 2(|u|²+|v|²).
            bool Overlaps(Vector3 center,float squaredExtents)
            {
                float outside=Outside(center);
                return outside<=0 || outside*outside<=2*squaredExtents;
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

        // Keep the original phase indices for the swifts' staggered wingbeats.
        void BirdFlight(in AirView air,float time,float opacity)
        {
            const float orbitRadius=SwiftAcross+6; // include lateral drift and lift
            for (int i=9;i<9+2*swiftOrbits.Length;i++)
            {
                int pair=(i-9)/2;
                var center=swiftOrbits[pair];
                if ((i-9)%2==0 && !air.Contains(center,orbitRadius))
                {
                    ++i;
                    continue;
                }
                float t=time-i%3*.42f;
                float bend=t*.97f+i*1.7f;
                float orbit=time*(.19f+.022f*(pair%4))+pair*4.7f+(i%2)*.18f;
                float a=Mathf.Cos(orbit),b=Mathf.Sin(orbit);
                var p=center+new Vector3(a*(i%2==0 ? 32 : SwiftAcross),3*Mathf.Sin(t*.53f+i),
                    b*SwiftAlong+5*Mathf.Cos(bend*.27f));
                if (!air.Contains(p)) continue;
                var ahead=new Vector3(-b,0,a).normalized;
                var side=Vector3.Cross(Vector3.up,ahead);
                float flap=.22f+.88f*Mathf.Sin(t*26+i)*Mathf.Clamp01(Mathf.Sin(t*2.4f+i)*2);
                var back=new Color(.044f,.052f,.066f,.9f*opacity);
                var edge=new Color(.21f,.196f,.16f,.88f*opacity);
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

        // A length of wall, floor or roof that comes down as one (FieldView.Cascade).
        internal struct Slab
        {
            internal Vector3 From,To,Away; // Where it lets go, where it strikes and which way is out.
            internal float Start,Fall,Size;
            internal bool Level; // A floor or a flat roof. What its room holds in comes out below it, not through it.
        }

        // A house is crushed from below. Every length of wall sheds dust as it comes down into the storey where that happens, and
        // raises more where it strikes the street or the heap. What the floors press out of the rooms rolls out along the ground
        // and hangs there. Where only a corner goes, it stays by that corner.
        internal void Breaking(Structure house,float tick,bool last,List<Slab> slabs)
        {
            const float Storey=3;
            if (float.IsNegativeInfinity(tick)) return;
            var dust=Fallen(house);
            var (rolls,foot)=(dust,Vector3.zero);
            rolls.b=0;
            foreach (var slab in slabs)
            {
                foot+=slab.To/slabs.Count;
                if (slab.Level) continue;
                float strikes=tick+(slab.Start+slab.Fall)/Skirmish.Step, above=Mathf.Max(.01f,slab.From.y-slab.To.y), crushed=Mathf.Min(1,Storey/above);
                // What comes loose stays in the air while the wall sinks away under it.
                for (int k=0;k<2;k++)
                {
                    float gone=1-crushed*(1-.35f*k);
                    Blow(Vector3.Lerp(slab.From,slab.To,gone),slab.Away+Vector3.down*(.6f*Noise()),
                        strikes-slab.Fall*(1-Mathf.Sqrt(gone))/Skirmish.Step,(3+2*Noise())*slab.Size,dust);
                }
                Roll(Film.Skirt,slab.To+slab.Away*(.5f*slab.Size),(.18f+.1f*Noise())*slab.Size,strikes,rolls,.7f,.6f,1.1f,1.5f);
            }
            LetGo(house,tick);
            Thud(house,last ? 1 : .4f,tick,slabs);
            // The floors above press the air of the rooms out through their windows.
            if (last) Exhale(house,dust,tick+.08f/Skirmish.Step,5.2f,0,3,float.NegativeInfinity);
            Fall(house,last ? house.Center.World(house.Foundation) : foot,last,tick,slabs);
        }

        // A building without a model of its pieces is gone at once.
        internal void Collapse(Structure house,int tick)
        {
            LetGo(house,tick);
            Thud(house,1,tick,null);
            Fall(house,house.Center.World(house.Foundation),true,tick,null);
        }

        // The lens feels the main landing of a house, once, as the ear hears it. What falls is the built volume at BuiltDensity,
        // from half the height, and the energy of a whole kick is one scale for every house.
        const float BuiltDensity=300, WholeKick=4e6f; // kg/m³ of the building, J
        readonly List<(float due,Vector3 at,float charge)> thuds=new();
        internal static float FallCharge(Structure house,float share) =>
            Mathf.Min(1,share*BuiltDensity*4*house.Half.x*house.Half.y*house.Height*Siltline.Shell.Gravity*house.Height*.5f/WholeKick);
        void Thud(Structure house,float share,float tick,List<Slab> slabs)
        {
            System.Span<(float time,Vector2 at)> hits=stackalloc (float,Vector2)[12];
            int count=FieldAudio.Landings(house,slabs,hits);
            var (time,at)=hits[house.Tower ? count-1 : 0];
            thuds.Add((tick+time/Skirmish.Step,at.World(house.Foundation),FallCharge(house,share)));
        }

        void Thuds(float tick)
        {
            const float Late=Production.TicksPerSecond/3f, Ahead=30*Production.TicksPerSecond;
            for (int i=thuds.Count-1;i>=0;i--)
            {
                var (due,at,charge)=thuds[i];
                if (tick<due && due-tick<Ahead) continue;
                // A picture built again after the fact, or wound back, has nothing to feel.
                if (tick>=due && tick-due<Late) Shake(at,BlastCharge.Tank.Scale*Mathf.Pow(charge,1/3f));
                thuds.RemoveAt(i);
            }
        }

        // The simulated building is a block of flats at a third of its size. It has its bulk, and the moment of its film when all of
        // it is down. Until then its dust rolls out around the foot and leaves the middle free, where the pieces of this very
        // building come down, so the film keeps pace with them. A larger one gives off as much more dust as it holds more masonry.
        // A house falls less far and drives its dust less far for its bulk: 43 m for one of 8.5, as in a simulation of that. One
        // much longer than it is deep is several of them in a row, each with its dust when it comes down itself. It hides the
        // place from gunners as well (Battlefield.RaiseDust): dense dust of six optical depths is down to one, which one sees
        // through, when it no longer does. The wind carries off what is left.
        void Fall(Structure house,Vector3 foot,bool whole,float tick,List<Slab> slabs)
        {
            const float Down=1.43f;
            int side=house.Half.x>house.Half.y ? 0 : 1;
            // When the first of it lets go and the last is down, so far to both sides of a place along the house. Nothing if that went earlier.
            (float from,float to)? Falls(float middle,float half)
            {
                if (slabs==null) return (tick,tick);
                float from=float.MaxValue, to=-1;
                foreach (var slab in slabs)
                    if (Mathf.Abs(house.ToLocal(slab.From.Ground())[side]-middle)<=half)
                        (from,to)=(Mathf.Min(from,slab.Start),Mathf.Max(to,slab.Start+slab.Fall));
                return to<0 ? null : (tick+from/Skirmish.Step,tick+to/Skirmish.Step);
            }
            var all=Falls(0,float.PositiveInfinity) ?? (from:tick,to:tick);
            float share=whole ? 1 : .4f, size=share*house.Bulk/(house.Tower ? 5.896f : 7.56f), hides=Battlefield.DustHides(house)*Mathf.Sqrt(share);
            var dust=Fallen(house);
            dust.b=0;
            int row=whole && !house.Tower ? Mathf.Max(1,Mathf.RoundToInt(house.Half[side]/house.Half[1-side])) : 1;
            for (int k=0;k<row;k++)
            {
                float half=house.Half[side]/row, part=size/Mathf.Pow(row,1/3f); // As its bulk, the edge of a cube.
                var off=Vector2.zero;
                off[side]=(2*k+1-row)*half;
                if ((row>1 ? Falls(off[side],half) : all) is not { } falls) continue;
                var at=foot+(house.ToWorld(off)-house.Center).World(0);
                float sinks=(falls.to-falls.from)*Skirmish.Step;
                // They go at their right-hand corner first. Turn them to where this one was hit.
                ref var cloud=ref Roll(Film.Tower,at,part,falls.from,dust,1,Down,sinks>0 ? Down/sinks : 1.2f/Mathf.Sqrt(part),hides/Mathf.Log(3));
                cloud.Turn=(byte)(Vector3.Dot(smokeRight,house.BreakOrigin.World(0)-at)<0 ? 1 : 0);
                cloud.Sinks=sinks;
                cloud.Life+=sinks;
                Mixes(ref cloud,hides);
                if (!whole) continue;
                // The last floors break on top of the heap by then, and their dust rolls down it.
                float upper=.6f*part, breaks=.2f*sinks, heap=house.Heap.At(house.ToLocal(at.Ground()));
                ref var heaped=ref Roll(Film.Tower,at+Vector3.up*heap,upper,falls.to-breaks/Skirmish.Step,dust,1,Down,
                    breaks>0 ? Down/breaks : 1.2f/Mathf.Sqrt(upper),hides/Mathf.Log(3));
                heaped.Sinks=breaks;
                heaped.Behind=heap; // The other rolls out around it, so from any height that one lies in front.
                heaped.Life+=breaks;
                Mixes(ref heaped,hides);
            }
            Haze(foot,size*reels[(int)Film.Tower].spans[^1]/32,all.to,dust);
        }

        // A breach sheds broken masonry down the wall, which raises its dust at the foot.
        internal void Shedding(Structure house,Structure.WallHit hit)
        {
            if (hit.OnRoof) return; // The burst itself throws the roof about (Unroof).
            var normal=(house.ToWorld(hit.Normal)-house.Center).World(0).normalized;
            var along=Vector3.Cross(normal,Vector3.up);
            var at=house.ToWorld(hit.Point.Ground()).World(house.Foundation+hit.Point.y)+normal*.13f;
            float floor=map.Elevation(at.Ground()), size=hit.Opened ? 1.64f : .62f;
            var (dust,grit)=Masonry(house);
            for (int i=0;i<(hit.Opened ? 8 : 3);i++)
                Clod(at+along*((Noise()-.5f)*size),normal*(1.4f+2.8f*Noise())+along*(2*Noise()-1)+Vector3.up*(1.8f-2.7f*Noise()),
                    hit.Tick,floor,size*(.055f+.087f*Noise()),Broken(grit),1.3f,Kind.Shard);
            Settle((at+normal*(.6f*size)).Ground().World(floor),.23f*size,hit.Tick+Drop(at.y-floor),dust);
        }

        internal static bool Frames(Camera camera,Vector3 origin,float height,float radius)
        {
            var v=camera.WorldToViewportPoint(origin+Vector3.up*(height*.5f));
            float padding=.3f+(height+radius)/Mathf.Max(1,camera.orthographicSize)*.5f;
            return v.x>=-padding && v.x<=1+padding && v.y>=-padding && v.y<=1+padding;
        }

        // No particle objects, and no cues for unseen opposing work orders.
        void Clearing(float tick,float phase,int viewer)
        {
            for (int i=map.Cleared.Count-1;i>=0;i--)
            {
                var item=map.Cleared[i];
                float t=(tick-item.tick)/42;
                if (t>=1) break;
                if (item.side!=0 && item.side!=viewer || item.prop.model=="Tuft") continue;
                var at=item.prop.Point;
                var origin=at.World(map.Natural(at)+.08f);
                var screen=lens.WorldToViewportPoint(origin);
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
                    var edge=(smokeRight*Mathf.Cos(spin)+smokeUp*Mathf.Sin(spin))*.054f;
                    var side=(smokeUp*Mathf.Cos(spin)-smokeRight*Mathf.Sin(spin))*.021f;
                    var tint=leaves && j%2==0 ? new Color(.38f,.43f,.15f,1-u) : new Color(.69f,.49f,.26f,1-u);
                    Lit(point-edge-side,point-edge+side,point+edge+side,point+edge-side,tint,tint);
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
                var outer=Place(c+diagonal*.7071f);
                contactPoints.Add(new(centre,tint)); contactPoints.Add(new(u,Color.clear));
                contactPoints.Add(new(outer,Color.clear)); contactPoints.Add(new(v,Color.clear));
            }
        }

        bool hadContacts;
        internal void DrawContacts(Camera camera,float tick)
        {
            if (ropes.Count!=0)
                Frame.Part((e:this,camera,tick),static x => x.e.DrawRopes(x.camera,x.tick));
            if (!hadContacts && contactPoints.Count==0) return;
            hadContacts=contactPoints.Count!=0;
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
            if (!Fit<T>(mesh,points.Count,indices)) return;
            mesh.SetVertexBufferData(points,0,0,points.Count,0,MeshUpdateFlags.DontRecalculateBounds);
            Show(mesh,points.Count);
        }

        static void Show(Mesh mesh,int count)
        {
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,count/4*6));
            mesh.bounds=mesh.GetSubMesh(0).bounds;
        }

        // Room for so many points. False when there is nothing to show.
        static bool Fit<T>(Mesh mesh,int count,List<ushort> indices)
        {
            int capacity=mesh.vertexCount;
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
                    while (indices.Count<length) indices.Add((ushort)QuadCorner(indices.Count));
                    mesh.SetIndexBufferParams(length,IndexFormat.UInt16);
                    mesh.SetIndexBufferData(indices,0,0,length,MeshUpdateFlags.DontRecalculateBounds);
                    mesh.subMeshCount=Mathf.Max(1,mesh.subMeshCount);
                }
                Debug.Assert(count<=mesh.vertexCount && (count<=ushort.MaxValue || mesh.indexFormat==IndexFormat.UInt32));
            }
            Debug.Assert(count%4==0);
            if (count==0)
            {
                if (capacity==0 || mesh.GetIndexCount(0)!=0)
                    mesh.SetSubMesh(0,new SubMeshDescriptor(0,0),MeshUpdateFlags.DontRecalculateBounds);
                return false;
            }
            return true;
        }

        void Puff(Vector3 point,Vector3 u,Vector3 w,Color color)
        {
            if (!smokeView.Contains(point,u,w)) return;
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

        // The existing weather draw also carries glowing lights and
        // marks. Only smoke and dust large enough to resolve get a volume.
        struct Billow
        {
            public Vector3 Center, Across, Rise;
            // Near draws a flat quad that far ahead of the centre it sorts by. Front sorts a cloud
            // by its near side.
            public float Radius, Phase, Detail, Near, Front;
            // One picture of a simulated cloud, counted from one. Negative is mirrored. Up to Torn it is gone, and
            // only the part it is Held in has anything to draw: from left to right and from bottom to top.
            public float Picture, Torn;
            public Vector4 Held;
            // How far the wind has carried the top of that picture. A column bends over more and more as it climbs. A piece of
            // rope has its Across at the far end here.
            public Vector3 Bent;
            // A piece of rope runs from Center along Rise: where it begins and ends across its picture, how high in it,
            // and the moment at its far end.
            public Vector4 Rope;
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
        // How this frame is looked at. Render sets it once and every effect asks here.
        Camera lens;
        AirView smokeView;
        Vector3? smokeEye;
        Vector3 smokeForward, smokeRight, smokeUp;
        float pixel, arcminute, minRadius, smokeFade, smokeBudget, smokeArea;
        static readonly int Steps=Shader.PropertyToID("_VolumeSteps");
        // One sample requests scene depth for the lit shell on Low. Only
        // Medium and above spend additional samples integrating the volume.
        internal static int SmokeSteps(int particles) => particles>=8 ? particles/2 : particles>0 ? 1 : 0;
        internal static float SmokeFade(int particles,float zoom) =>
            SmokeSteps(particles)<=1 ? 0 : Mathf.SmoothStep(1,0,Mathf.InverseLerp(38,65,zoom));

        // A picture is this many arc minutes high to whoever sits before it: 1345 on a 14 inch laptop at 50 cm, 1712 on a 24
        // inch screen at 60 (the displays in FORMULAS, Reading the interface). A sharper screen has more pixels, not more height.
        const float ScreenHeight=1500;

        // How large something is drawn that has to be found from any height: its true size up close, and never less than so
        // many arc minutes of the picture. Both are a width, or both a radius. The larger of the two wins without a kink in
        // between. Nothing ends it higher up, or a fight would vanish there. Ask it while drawing: the lens may have moved
        // since the thing was made. At the opening height of 60 m a minute is 4 cm, at 300 m it is 20.
        internal float Seen(float metres,float minutes) => Mathf.Sqrt(metres*metres+minutes*minutes*arcminute*arcminute);

        void BeginSmoke(Camera camera,AirView air)
        {
            var view=camera.transform;
            lens=camera;
            smokeCount=0;
            smokeView=air;
            (smokeRight,smokeUp,smokeForward)=(view.right,view.up,view.forward);
            smokeEye=camera.orthographic ? null : view.position;
            pixel=2*air.Height/Mathf.Max(1,camera.pixelHeight);
            arcminute=2*air.Height/ScreenHeight;
            smokeFade=SmokeFade(Particles,air.Height);
            int steps=SmokeSteps(Particles);
            if (steps!=volumeSteps)
            {
                smoke.SetFloat(Steps,steps);
                volumeSteps=steps;
            }
            minRadius=steps>0 ? pixel*8 : float.PositiveInfinity;
            // Bound marched quads in screen equivalents, fading to relief
            // before the budget runs out. All parcels still draw once.
            smokeArea=0;
            smokeBudget=air.Width*air.Height*Mathf.Lerp(.45f,2,smokeFade);
        }

        // Share is how much of a parcel is left to see. A thin one stops being
        // marched first, then gives its area back little by little. Charged in
        // full to the end, it would re-light the rest of the smoke by leaving.
        internal static float SmokeDetail(float radius,float minimum,float fade,ref float used,float budget,float share=1)
        {
            if (radius<=minimum || used>=budget || fade<=0) return 0;
            float area=radius*radius;
            float left=Mathf.Clamp01((budget*share*share-used-area)/(.2f*budget));
            float size=Mathf.SmoothStep(0,1,(radius-minimum)/(.5f*minimum));
            used+=size*area*share;
            return fade*left*size;
        }

        // Keep airborne earth, the hot core and its smoke in the same
        // depth order. The separate solid sprite mesh draws before all smoke.
        void QueueBillow(in Billow b)
        {
            Debug.Assert(!b.Clump || Mathf.Abs(b.Phase)<=1);
            if (b.Radius==0 && b.Picture==0 && !smokeView.Contains(b.Center,b.Across,b.Rise)) return;
            Queued(b.Center,b.Front)=b;
        }

        // The next place in the queue, with nothing but what it is sorted by.
        ref Billow Queued(in Vector3 center,float front=0)
        {
            int index=smokeCount++;
            if (index==billows.Length)
            {
                System.Array.Resize(ref billows,index*2);
                System.Array.Resize(ref smokeOrder,index*2);
                smokeScratch=new Depth[billows.Length];
            }
            smokeOrder[index]=new Depth(center.x*smokeForward.x+center.y*smokeForward.y+center.z*smokeForward.z-front,index);
            ref var b=ref billows[index];
            b=default;
            b.Center=center;
            return ref b;
        }

        internal static float FlashDepth(Vector3 across,Vector3 rise,float minimum)
        {
            float extent=Mathf.Max(across.sqrMagnitude,rise.sqrMagnitude);
            return extent<minimum*minimum ? 0 : Mathf.Clamp(.38f*Mathf.Sqrt(extent),.045f,.8f);
        }

        void FlashPuff(Vector3 at,Vector3 across,Vector3 rise,Color tint)
        {
            // A negative phase on a flat puff is its soft intersection depth.
            float depth=FlashDepth(across,rise,minRadius);
            QueueBillow(new Billow { Center=at, Across=across, Rise=rise, Low=tint, High=tint, Phase=-depth });
        }

        void Incandescent(Vector3 at,Vector3 across,Vector3 rise,float heat,float opacity)
        {
            // Flat phases below -1 carry temperature in red and the same optional soft depth.
            var tint=new Color(heat,0,0,opacity);
            QueueBillow(new Billow { Center=at, Across=across, Rise=rise, Low=tint, High=tint,
                Phase=-2-FlashDepth(across,rise,minRadius) });
        }

        void Volume(in Vector3 center,float radius,in Color low,in Color high,int seed,float age)
        {
            int turn=seed&(PuffCount-1);
            if (low.r>1 || low.g>1 || low.b>1)
            {
                FlashPuff(center,puffRight[turn]*radius,puffUp[turn]*radius,(low+high)*.5f);
                return;
            }
            float detail=SmokeDetail(smokeView.ProjectedRadius(center,radius),minRadius,smokeFade,
                ref smokeArea,smokeBudget,Mathf.Clamp01(low.a*8));
            // Cull after accounting for detail so panning cannot re-light a later plume.
            if (!smokeView.Contains(center,radius)) return;
            // Anchor turbulence to the moving parcel. Neither a camera turn
            // nor the wall clock can advance it while the field is paused.
            ref var b=ref Queued(center);
            b.Radius=radius;
            b.Detail=detail;
            b.Low=low;
            b.High=high;
            b.Phase=turn*1.71f+age*.38f;
        }

        void DrawSmoke()
        {
            Depth.Sort(smokeOrder,smokeCount,smokeScratch,smokeOffsets);
            for (int i=0;i<smokeCount;i++)
            {
                ref readonly var b=ref billows[smokeOrder[i].Index];
                if (b.Rope.w!=0) { DrawRope(b); continue; }
                if (b.Picture!=0) { DrawPicture(b); continue; }
                if (b.Clump)
                {
                    // Two facets share a ridge that rolls across the chunk.
                    var rim=new ClodRim(b.Center,b.Across,b.Rise,b.Phase);
                    var shade=b.Low*.51f;
                    shade.a=b.Low.a;
                    Point(rim.A,shade,.31f,.4f,0,0);
                    Point(rim.B,b.Low,.33f,.62f,0,0);
                    Point(rim.C,b.Low,.48f,.69f,0,0);
                    Point(rim.F,shade,.54f,.32f,0,0);
                    Point(rim.F,b.Low,.54f,.32f,0,0);
                    Point(rim.C,b.High,.48f,.69f,0,0);
                    Point(rim.D,b.High,.69f,.57f,0,0);
                    Point(rim.E,b.Low,.65f,.4f,0,0);
                    continue;
                }
                var edge=b.Radius>0 ? smokeRight*b.Radius : b.Across;
                var rise=b.Radius>0 ? smokeUp*b.Radius : b.Rise;
                var center=b.Center-smokeForward*b.Near;
                Vapour(center-rise,edge,center+rise,edge,b.Low,b.High,b.Radius,b.Phase,b.Detail);
            }
        }

        // a and b take the first colour, c and d the second: a streak fades to its tail.
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color first,Color second) => Quad(a,b,c,d,first,first,second,second);

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color ca,Color cb,Color cc,Color cd)
        {
            sparks.Add(new(a,ca)); sparks.Add(new(b,cb)); sparks.Add(new(c,cc)); sparks.Add(new(d,cd));
        }

        // The same in the light of the hour, of lamps and of fires. The colour is what it reflects (Marks.shader).
        void Lit(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color first,Color second)
        {
            first.b=-first.b; second.b=-second.b;
            stainPoints.Add(new(a,first)); stainPoints.Add(new(b,first)); stainPoints.Add(new(c,second)); stainPoints.Add(new(d,second));
        }

        void Streak(Vector3 tail,Vector3 head,Vector3 toward,float width,Color cold,Color lit)
        {
            if (!smokeView.CoversTrail(tail,head,width)) return;
            var side=Vector3.Cross(head-tail,toward);
            if (side.sqrMagnitude<1e-10f) side=Vector3.Cross(Vector3.up,toward);
            side=side.normalized*width;
            Quad(tail-side*.4f,tail+side*.4f,head+side,head-side,cold,lit);
        }

        float Noise() => Dice.Roll(ref noise);

        Vector3 Scatter() => new Vector3(Noise()*2-1,Noise()*2-1,Noise()*2-1);

        // A random direction along the ground, up to a metre long.
        Vector3 Spread()
        {
            float a=Noise()*6.2832f, r=Mathf.Sqrt(Noise());
            return new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r);
        }

        static Color Soil(float alpha) => new Color(.58f,.46f,.32f,alpha);

        // The colour of the tracer that an army really fires: NATO's burns red, that of the Soviet and Chinese patterns green.
        internal static Color Tracer(Faction army) => Tuning.Paint(army==Faction.Union ? Set.RedTracer : Set.GreenTracer);

        // As a lens takes it. By day it is a little washed out, by night it stands out.
        Color Tracer(in Shot shot)
        {
            var hot=Tracer(battle.Of(shot.Side).Faction);
            float most=hot.maxColorComponent, sunny=Set.TracerDay, day=Landscape.DaylightFactor;
            return Color.Lerp(hot*Set.TracerNight,new(sunny*hot.r+.16f*most,sunny*hot.g+.1f*most,sunny*hot.b+.03f*most),day);
        }

        // A belt round follows a live flight, but carries no shell effects.
        internal static bool HeavyRound(in Shot shot) => shot.Travelling && shot.Weapon!=Weapon.MountedGun;
        // One whose fuse fails only breaks up where it strikes.
        static bool Explodes(in Shot shot) => HeavyRound(shot) && !shot.Deflected && !shot.Dud;
        // A rocket that strikes a hull and doesn't go off, because its fuse fails or it glances off.
        static bool Knocks(in Shot shot) => shot.Weapon==Weapon.Launcher && shot.Strike==Strike.Armor && (shot.Dud || shot.Deflected);

        internal static bool TracerRound(in Shot shot)
        {
            // Whoever fires at a diving drone walks his tracers onto it.
            if (shot.AirDefence) return true;
            // A two-tick feed visits each fifth tick once per five rounds, even on a moving mount.
            if (shot.Weapon==Weapon.MountedGun) return (shot.Tick+shot.Side)%5==0;
            // A marksman's round would give him away.
            if (shot.Weapon==Weapon.Marksman) return false;
            if (shot.Weapon is not (Weapon.Rifle or Weapon.Machinegun)) return true;
            // One round in five of a belt glows. Shooter IDs vary by viewer. Stagger belts by the recorded firing
            // position and slot, advancing once per burst interval even on a skipped frame.
            int phase=shot.Slot+shot.Side+Mathf.FloorToInt(shot.Muzzle.x*.25f)+2*Mathf.FloorToInt(shot.Muzzle.z*.25f);
            return (shot.Tick/Person.BurstInterval+phase)%5==0;
        }

        static bool InView(Camera camera,Vector3 point,float beside=.25f,float above=.3f)
        {
            var v=camera.WorldToViewportPoint(point);
            return v.x>-beside && v.x<1+beside && v.y>-above && v.y<1+above;
        }

        // Something large that goes off close to the middle of a view kicks it, from just outside the picture as well. The kick
        // follows the charge, the cube of its size. It moves the lens by the same few centimetres from any height, which is
        // less of a picture that shows more.
        // This is the height of view in metres at which a tank's shell gives the whole kick.
        const float ShakeSpan=12;
        void Shake(Vector3 at,float size,float reach=0)
        {
            var v=lens.WorldToViewportPoint(at);
            if (v.z<=0) return;
            float off=new Vector2((v.x-.5f)*lens.aspect,v.y-.5f).magnitude;
            float near=Mathf.Min(1,ShakeSpan/(2*smokeView.Height)), charge=Mathf.Pow(size/BlastCharge.Tank.Scale,3);
            float share=near*ShakeStrength(off,smokeView.Height,charge,reach);
            // The camera moves by .42 of the jolt and .58 of its square (FieldCamera.Settle).
            Jolt=Mathf.Max(Jolt,(Mathf.Sqrt(.42f*.42f+4*.58f*share)-.42f)/(2*.58f));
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

        void Spawn(Skirmish game,float tick,FieldView view)
        {
            int previous=firedThrough;
            var events=new FrameEvents(previous,lastTick,game.Ticks,tick);
            firedThrough=game.Ticks;
            priorTick=lastTick;
            lastTick=tick;
            if (!events.Changed) return;
            Gather(tick);
            bool resumed=previous<0 || game.Ticks<previous;
            Spill(view,game.Ticks,resumed);
            Blocks(view,game.Ticks,resumed);
            if (!resumed) Smoulder(view,previous,game.Ticks);
            Breaks(game,view,resumed);
            var shots=view.ShotPoses;
            Frame.Each((e:this,game,view,events,previous,shots),shots.Count,static (x,i) =>
            {
                var (e,game,view,events,previous,shots)=x;
                var shot=shots[i];
                int lands=shot.LandingTick;
                bool fire=events.Launch(shot.Tick) && view.ShowsLaunch(shot);
                bool land=events.Impact(shot);
                bool wake=!shot.DepartureOnly && HasMotor(shot) && previous>=0 && previous<lands && previous<game.Ticks &&
                    view.ShowsLaunch(shot);
                if (!fire && !land && !wake) return;
                // The air feed can hide a launch that was visible to a ground observer.
                if ((shot.Weapon==Weapon.MountedGun || shot.Deflected) && shot.Seen && !view.ShowsLaunch(shot))
                    shot=new Shot(shot);
                var rig=view.ShotRig(shot);
                var from=view.LaunchPoint(shot,rig,out _,sampleTip:false);
                FieldView.VehicleRig hull=null;
                var normal=Vector3.zero;
                var contact=shot.Impact;
                if (shot.StruckVehicle>=0) hull=view.HullContact(shot,from,out contact,out normal);
                if (rig!=null || hull!=null || from!=shot.Muzzle) shot=new Shot(shot,from,contact);
                if (fire) e.Fired(shot,rig);
                if (wake) e.RocketWake(shot,previous,game.Ticks);
                if (land) e.Landed(view,shot,lands,hull,normal);
            },static (x,i) => Frame.Of(x.shots[i]));
            for (int i=wakes.Count-1;i>=0;i--)
                if (wakes[i].until<=game.Ticks) wakes.RemoveAt(i);
            var rounds=view.GrenadePoses;
            Frame.Each((e:this,game,view,events,rounds),rounds.Count,static (x,i) =>
            {
                var (e,game,view,events,rounds)=x;
                var round=rounds[i];
                if (!events.Published(round.Explosion)) return;
                var cue=GroundBurst(round);
                e.Blast(round.Landing,round.Explosion,cue.Scale,cue.PressureRadius,
                    e.Under(game,view,round.Landing),shell:round.HeavyGround ? cue : null);
                if (round.HeavyGround) view.Rock(cue,round.Landing);
            },static (x,i) => Frame.Of(x.rounds[i]));
            var shells=view.RevealEnemies ? game.AllShells : game.Shells;
            Frame.Each((e:this,game,view,events,shells),shells.Count,static (x,i) =>
            {
                var (e,game,view,events,shells)=x;
                var round=shells[i];
                if (events.Launch(round.Tick) && ShowsTube(view,round)) e.Thump(round);
                if (round.Smoke || !events.Burst(round,view.RevealEnemies)) return;
                var under=e.Under(game,view,round.Landing);
                e.Blast(round.Landing,round.Explosion,ShellSize(round),round.Charge.PressureRadius,under,shell:round.Charge,groundShell:round.Flight>0);
                view.Rock(round.Charge,round.Landing);
                if (under is { Hull:null, Wall:null }) e.Shower(view,round.Landing,round.Explosion);
            },static (x,i) => Frame.Of(x.shells[i]));
        }

        static bool ShowsTube(FieldView view,in Shell round) =>
            round.Flight>0 && (round.Launch || view.RevealEnemies) && view.InPicture(round.Muzzle);

        static Vector3 Tube(in Shell round) =>
            round.Landing==default ? Vector3.up : (round.At(round.Tick+1)-round.Muzzle).normalized;

        // The two ends are reported independently. Never infer a path from a
        // muzzle alone or draw a line back to an unwitnessed gun.
        const float BoostTime=2;
        internal static bool ShellTrace(in Shell shell,float tick) =>
            shell.Muzzle!=default && shell.Landing!=default && tick>=shell.Tick && tick<shell.Explosion;

        // How much of its way a shot has come by this tick.
        static float Flown(in Shot shot,float tick) =>
            shot.Fraction((tick-shot.LaunchTime)*Skirmish.Step/shot.Flight*shot.FlightTicks);

        // Exhaust clears the back of the launcher on the physical rail angle.
        // The shell itself follows the simulated arc, including dispersion.
        internal static Vector3 Exhaust(in Shell round,out Vector3 axis)
        {
            float angle=Skirmish.BatteryElevation(round.Source)*Mathf.Deg2Rad;
            axis=(round.Landing-round.Muzzle).Ground().normalized.World(0)*Mathf.Cos(angle)+Vector3.up*Mathf.Sin(angle);
            return round.Muzzle-axis*Skirmish.ExhaustOffset(round);
        }

        const float RackJet=.9f, BrakeJet=.5f;
        // What an indirect weapon shows when it fires: how big its flash is and how many seconds it lasts, how thick the
        // smoke behind its rocket is, and whether a brake turns part of the gas out to either side.
        static (float size,float flash,float rope,bool brake) Firing(Role source) => source switch
        {
            Role.Sokol=>(1.45f,.18f,0,true), Role.Badger=>(.91f,.12f,0,false), Role.Himars=>(.56f,.24f,2.4f,false),
            Role.TOS1A=>(.56f,.24f,2,false), _ when Profile.RocketBattery(source)=>(.56f,.24f,1.6f,false), _=>(.56f,.12f,0,false)
        };

        void Thump(in Shell round)
        {
            var tip=round.Muzzle;
            float born=round.Tick;
            var (size,_,rope,brake)=Firing(round.Source);
            if (rope>0 && ShellTrace(round,born))
            {
                float way=0;
                var from=tip;
                for (int tick=0;tick<Mathf.Min(round.Flight,BoostTime/Skirmish.Step);tick++)
                {
                    var to=round.At(born+tick+1);
                    Trail(from,to,born+tick,way,rope,round.Tick,BatterySmoke);
                    way+=Vector3.Distance(from,to);
                    from=to;
                }
                // A witnessed rocket can enter the picture from a rack outside it.
                if (!InView(lens,tip)) return;
                var rear=Exhaust(round,out var axis);
                Backblast(rear,-axis,born,RackJet);
                // The exhaust meets the ground some way behind the launcher.
                float drop=(rear.y-map.Natural(rear.Ground()))/Mathf.Max(.2f,axis.y);
                Lift(rear-axis*Mathf.Clamp(drop,1,8),born,.25f*rope);
                Shake(tip,.9f);
                return;
            }
            if (!InView(lens,tip)) return;
            var along=Tube(round);
            Muzzle(tip,along,born,size);
            if (brake && ShellTrace(round,born))
            {
                var lateral=Vector3.Cross(Vector3.up,along).normalized;
                Muzzle(tip,lateral-along*.12f,born,BrakeJet*size);
                Muzzle(tip,-lateral-along*.12f,born,BrakeJet*size);
            }
            Blow(tip,along,born,size,along.y<.8f ? 3 : 1);
            Shake(tip,size);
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

        // In a frost a man's breath shows each time he lets it out. Nobody
        // sees it once the picture is more than 25 m high where he stands.
        internal const int Puffs=4;
        internal void Breathes(Transform head,Vector2 going,float effort,float tick,int number)
        {
            const float near=25;
            if (!frost) return;
            var mouth=head.TransformPoint(new Vector3(0,.012f,-.108f));
            if (2*smokeView.Height>near*smokeView.ProjectedRadius(mouth,1)) return;
            // A breath leaves through the nose at two metres a second, and through a wide open mouth at seven.
            Vapour(breath,mouth,-head.forward*Mathf.Lerp(2,7,effort),going.World(0),Laws.BreathLitres(effort)/Puffs,.25f/(1+1.6f*effort),tick,number);
        }

        // One puff of warm damp air. It draws in the air it flies through, which takes its own speed down to the wind's within a
        // hand's breadth or two. From then on the wind's eddies widen it until the last of the fog is gone (Laws.Mist).
        // The litres come out within so many seconds, and the warmer they are the higher they climb.
        // Puffs overlap, so the middle one of three throws the shadow of all.
        const int Shared=3;
        void Vapour(Laws.Mist mist,Vector3 from,Vector3 blown,Vector3 carried,float litres,float seconds,float born,int number)
        {
            const float draws=.24f, high=1.3f; // the height Wind blows at
            var air=Eddies(born*Skirmish.Step,from);
            float speed=blown.magnitude, wind=air.magnitude, first=Mathf.Pow(litres*.001f*3/(4*Mathf.PI),1f/3);
            float size=first*Mathf.Pow(Mathf.Max(mist.Shows,Mathf.Max(1.5f,speed/wind)),1f/3), last=first*Mathf.Pow(mist.Gone,1f/3);
            if (last<=size) return;
            float life=Laws.Widens(size,last,wind,high), young=Veil(.125f), half=Veil(.5f);
            ref var m=ref Add(Kind.Mist,from,blown+carried,born,life,size,new Color(.9f,.93f,.96f,young));
            m.Grow=(last-size)/life;
            m.Drag=speed*draws/(size-first);
            m.Carried=air;
            m.Later=4*half-2*young; // (1-k)(young+Later k) runs through both, and to nothing at the end
            m.Rise=Laws.SmokeRise(mist.Megawatts(litres/seconds),life,wind);
            if (number%Shared==1) m.Apart=seconds*wind;

            float Veil(float share)
            {
                float radius=Mathf.Lerp(size,last,share), wider=radius/first;
                return mist.Veil(wider*wider*wider,2*radius);
            }

            // The gust that blows there, and what its eddies add to the side, up and down. A third of that differs from one puff
            // to the next. So a plume swings, bunches up and tears.
            Vector3 Eddies(float time,Vector3 at)
            {
                float turns=Laws.Friction(Wind.magnitude,high);
                return Wind*Gusts(time,at)+Vector3.Cross(Vector3.up,Wind.normalized)*(turns*Laws.Sideways*Swing(31))+
                    Vector3.up*(turns*Laws.Upward*Swing(67));

                // Both parts are measured in their own spread: that of Landscape.Gust and that of a die.
                float Swing(float off) => .82f*(Landscape.Gust(time,at.x+off,at.z-off)-.42f)/.304f+.58f*(Noise()-.5f)/.289f;
            }
        }

        static float SpentFlight(in Shot shot) => Mathf.Max(.055f,shot.Deflection.magnitude/Look(shot.Weapon).spent);

        internal static bool ShowsDeflection(in Shot shot,FieldView view) => shot.Deflection!=default &&
            (view==null ? shot.Seen : view.ShowsLaunch(shot) &&
                (!view.AirFeed || !shot.DeflectionStopped || view.ShowsBlast(shot.Impact+shot.Deflection)));

        // The spent round is part of the tracer, even at low particle detail.
        // Never draw past the second contact, even if the obstacle has moved.
        void Ricochet(in Shot shot,float age)
        {
            var leg=shot.Deflection;
            float time=SpentFlight(shot);
            if (age>=time) return;
            var along=leg.normalized;
            var head=shot.Impact+leg*(age/time);
            if (shot.Weapon==Weapon.Launcher)
            {
                var spin=Quaternion.AngleAxis(age*1150,shot.ImpactNormal)*along;
                var half=spin*Mathf.Min(.31f,Mathf.Min(age*12,(time-age)*12));
                Streak(head-half,head+half,smokeForward,Seen(.059f,1.5f),new Color(.07f,.06f,.05f),new Color(.43f,.36f,.23f));
                return;
            }
            bool slug=shot.Weapon==Weapon.Cannon;
            var hot=Color.Lerp(slug ? Fragment : Tracer(shot),new Color(.8f,.24f,.04f),age/time);
            float way=age*leg.magnitude/time, speed=leg.magnitude/time;
            Dash(shot,head,along,way,speed,hot);
            // It burns on as it tumbles away, and slowly enough to carry a pool of light with it.
            if (shot.Weapon is Weapon.Rifle or Weapon.Machinegun or Weapon.MountedGun)
                Trace(head,along,way,speed,.05f,Laws.TraceCandela*(1-age/time),Tracer(battle.Of(shot.Side).Faction));
        }

        void SkipDust(in Shot shot,float born)
        {
            // A shell or a rocket kicks up the ground on its way, and whatever stops does it once more.
            Vector3 from=shot.Impact, leg=shot.Deflection, way=Vector3.up-leg.normalized*.5f;
            bool heavy=Heavy(shot.Weapon);
            float time=SpentFlight(shot)/Skirmish.Step;
            for (int i=1;heavy && i<=4;i++) Skip(.2f*i);
            if (shot.Weapon==Weapon.Launcher)
            {
                // Its trail bends off the hull with it and gets thinner, and sparks fall out of the tumbling body.
                float laid=0;
                for (int tick=0;tick<time;tick++)
                {
                    Vector3 tail=from+leg*(tick/time), head=from+leg*Mathf.Min(1,(tick+1)/time);
                    var smoke=RocketSmoke;
                    smoke.a*=1-.7f*tick/time;
                    Trail(tail,head,born+tick,laid,1,shot.Tick,smoke);
                    laid+=Vector3.Distance(tail,head);
                    for (int k=0;k<3;k++)
                        Ember(tail,leg.normalized*(4+5*Noise())+Scatter()*4+Vector3.up*2,born+tick,.2f+.3f*Noise(),map.Elevation(tail.Ground()),.05f,Spark,least:1);
                }
            }
            if (shot.DeflectionStopped) Skip(1);

            void Skip(float share)
            {
                var at=from+leg*share;
                Spurt(at,way,born+time*share,heavy ? .07f : .028f,Soil(at));
            }
        }

        // What a round of each weapon looks like. The charge behind it is measured against a tank
        // gun's. Spent, it flies on at so many metres per second. A shell glows in flight, a bead so many metres in radius.
        static (float charge,float spent,float bead) Look(Weapon weapon) => weapon switch
        {
            Weapon.Rifle => (.065f,76,0),
            Weapon.Marksman => (.065f,76,0),
            Weapon.Machinegun => (.085f,76,0),
            Weapon.Cannon => (.91f,96,.13f),
            Weapon.Autocannon => (.3f,76,.09f),
            Weapon.Launcher => (.5f,14,0), // Its rocket draws its own flame.
            Weapon.MountedGun => (.13f,76,0)
        };

        // The powder of the others has burnt out before the next picture, and nothing of them skips over the ground.
        static bool Heavy(Weapon weapon) => weapon is Weapon.Cannon or Weapon.Launcher;

        const float OpenMuzzle=.45f, OpenBreech=.6f;
        static Vector3 Rear(Vector3 tip,Vector3 along,FieldView.GunRig rig) =>
            rig?.Vehicle.Cells!=null ? rig.Muzzle-rig.Bore*rig.Vehicle.CellDepth : tip-along*1.6f;

        // A Javelin, and every missile a man fires at an aircraft, is only pushed out of its tube. It flies on dark, and
        // its motor lights well clear of the gunner, in the moment the sound has it start (LauncherSpec.LightsAfter).
        const float SoftCharge=.25f, SoftFlame=2.2f, SoftPuff=.2f, LauncherFlash=.091f;
        internal static bool SoftLaunch(in Shot shot) => shot.Launcher is { Soft:true };

        // The tick from which the motor of a missile burns.
        internal static float Lights(in Shot shot) => shot.LaunchTime+(shot.Launcher?.LightsAfter ?? 0)/Skirmish.Step;

        void Fired(in Shot shot,FieldView.GunRig rig)
        {
            bool rocket=shot.Weapon==Weapon.Launcher;
            // It hangs there when the view comes back, too.
            Hang(shot.Muzzle,shot.LaunchTime,rocket ? SoftLaunch(shot) ? 2 : 12 : Powder(Look(shot.Weapon).charge),rocket ? RocketSmoke : PowderSmoke);
            if (!InView(lens,shot.Muzzle) && !(rocket && InView(lens,shot.Impact))) return;
            var along=shot.Impact-shot.Muzzle;
            along=rig!=null && !shot.Anchored ? rig.Bore : along.sqrMagnitude>.01f ? along.normalized : Vector3.forward;
            var tip=shot.Muzzle;
            float born=shot.LaunchTime;
            bool soft=SoftLaunch(shot);
            float size=soft ? SoftCharge : Look(shot.Weapon).charge;
            bool vents=rocket || rig!=null && rig.Vehicle.Backblast;
            if (rig!=null && rig.Vehicle.Backblast)
            {
                // A recoilless gun vents most of its charge at the open breech, clear of the pickup bed.
                Muzzle(tip,rig.Bore,born,OpenMuzzle);
                (tip,along,size)=(rig.Vehicle.Backblast.position,-rig.Bore,OpenBreech);
            }
            else if (rocket)
            {
                tip=Rear(tip,along,rig);
                along=-along;
            }
            if (vents)
            {
                // The flame of a soft launch is a slim one (Gunfire), and leaves little smoke when it is out.
                ref var cloud=ref Backblast(tip,along,soft ? born+LauncherFlash/Skirmish.Step : born,size);
                if (soft) (cloud.Tint.b,cloud.Tint.a)=(0,.35f);
                Lift(tip+along*2.5f,born,(soft ? .3f : .5f)*size,soft ? 0 : 1);
            }
            else
            {
                bool heavy=Heavy(shot.Weapon);
                if (heavy) Muzzle(tip,along,born,size);
                else
                {
                    Wisp(tip,along,born,size);
                    if (Room(tip) is { } house) Vents(house,tip,along,born);
                }
                Blow(tip,along,born,size,heavy ? 3 : 1);
            }
            Shake(shot.Muzzle,size);
            if (rig!=null && smokeView.Height<22 && shot.Weapon==Weapon.MountedGun &&
                shot.Mount is VehicleMount.Main or VehicleMount.Roof or VehicleMount.Loader)
                Eject(rig,born);
            else if (rig==null && smokeView.Height<16 && shot.Weapon is Weapon.Rifle or Weapon.Machinegun && Room(tip)==null)
                Clod(tip-along*.6f,Vector3.Cross(Vector3.up,along)*(2.4f+Noise())+Vector3.up*(1.2f+Noise())+Scatter()*.3f,born,
                    map.Elevation(tip.Ground()),.011f,new Color(.84f,.51f,.16f),.8f);
        }

        void Eject(FieldView.GunRig rig,float born)
        {
            // The gun faces local -Z. Brass and the freed link inherit the carrier's motion.
            var port=rig.Cradle.TransformPoint(-.105f,.015f,.115f);
            var hull=rig.Vehicle;
            var carry=hull.SampleStep>0 ? hull.TravelStep.World(0)/hull.SampleStep : Vector3.zero;
            var velocity=rig.Cradle.TransformDirection(-3.6f-Noise(),1.1f+Noise()*.7f,.65f+Noise());
            Clod(port,carry+velocity,born+.35f,float.NegativeInfinity,.014f,new Color(.84f,.51f,.16f),.8f,Kind.Splinter);
            if (Particles>=8)
                Clod(port,carry+velocity*.8f+Vector3.up*.3f,born+.55f,float.NegativeInfinity,.015f,new Color(.19f,.17f,.14f));
        }

        Color SurfaceDust(Vector2 foot,Color tint)
        {
            if (map.OnRoad(foot)) tint.a*=.5f;
            return tint;
        }

        // The blast of a charge presses on the ground below, and what lies loose leaps out in a low
        // ring. The charge, its height and the ground decide how much there is: a man lying down
        // raises dust with his rifle, and a man standing up does not. A gun sweeps the ground for some lengths ahead, and its
        // own smoke rolls along with the dust.
        void Blow(Vector3 from,Vector3 jet,float born,float size,int banks=1)
        {
            var foot=from.Ground()+jet.Ground().normalized*size;
            if (!map.Size.Inside(foot)) return;
            var ground=GroundPoint(map,foot);
            float strength=Set.MuzzleDust*BlowStrength(size,from.y-ground.y);
            if (strength<LeastBlow) return;
            landscape.Stir(foot,born,Mathf.Min(5,6*strength));
            if (map.Bridge(foot)) return;
            float loose=Bare(foot)*(1-.5f*RoadShare(foot)), hang=Set.MuzzleDustHangs*Mathf.Sqrt(strength);
            for (int k=0;k<banks;k++)
            {
                // The first stands before the muzzle, the largest beyond it, and the last thins out.
                var spot=foot+jet.Ground().normalized*(strength*(k==0 ? 0 : 5*k));
                if (!map.Size.Inside(spot)) return;
                var earth=Earth(GroundPoint(map,spot));
                if (banks>1) earth=Mixed(earth,PowderSmoke,.5f);
                // Every round of a burst sweeps the same spot, and finds the less loose dust the more have swept it (see Lift).
                earth.a=(banks>1 ? Mathf.Lerp(.7f,1,loose) : loose)/(1+Blown(Film.Skirt,spot,12*strength,out _));
                float wide=strength*(k==0 ? .9f : k==1 ? 1.13f : .83f), thick=Mathf.Min(1,1.25f*Mathf.Sqrt(strength));
                earth.b=0;
                Roll(Film.Skirt,GroundPoint(map,spot),wide,born+k,earth,thick*(k==0 ? .8f : k==1 ? .7f : .45f),.1f,5,hang);
            }
        }

        internal const float LeastBlow=.02f;

        internal static float BlowStrength(float size,float height)
        {
            height=Mathf.Max(0,height)/size;
            return size/(1+.02f*height*height);
        }

        // Sample the tip and its wake on the same clock, with a little lift
        // for the silhouette. Both must meet the original impact on its tick.
        internal static Vector3 RocketPoint(in Shot shot,float t) =>
            ShotPath.At(shot.Muzzle,shot.Impact,shot.Bend,t);

        // Helicopter pods fire through the auxiliary cannon mount.
        static bool HasMotor(in Shot shot) => shot.Weapon==Weapon.Launcher || shot.Charge==BlastCharge.Rocket;
        const float GuidedSize=1;
        static (float size,Color smoke) MotorTrail(in Shot shot)
        {
            if (shot.Charge==BlastCharge.Rocket) return (.8f,PodSmoke);
            if (shot.AirDefence) return (.75f,MissileSmoke);
            if (shot.MissileTicksAt150!=0 || shot.Launcher is { Guided:true } || shot.Charge==BlastCharge.Hellfire)
                return (GuidedSize,MissileSmoke);
            return (.65f,GrenadeSmoke);
        }

        // Where the smoke behind a missile ends, how far it had come there and until which tick that is. A guided one
        // steers, so the next stretch goes on from here and not from where its new course would have begun.
        readonly List<(float launch,int shooter,int slot,VehicleMount mount,int until,float way,Vector3 head)> wakes=new(4);

        // Lay the smoke one tick ahead of the clock, since the missile is drawn on its way there. Laid any further
        // ahead it could run on through a new wall.
        void RocketWake(in Shot shot,int previous,int now)
        {
            int i=0;
            while (i<wakes.Count && (wakes[i].launch!=shot.LaunchTime || wakes[i].shooter!=shot.Shooter ||
                wakes[i].slot!=shot.Slot || wakes[i].mount!=shot.Mount)) i++;
            if (i==wakes.Count)
            {
                int first=Mathf.Max(previous+1,shot.Tick);
                var from=RocketPoint(shot,Flown(shot,first));
                wakes.Add((shot.LaunchTime,shot.Shooter,shot.Slot,shot.Mount,first,Vector3.Distance(shot.Muzzle,from),from));
            }
            var wake=wakes[i];
            float lights=Lights(shot);
            var (size,tint)=MotorTrail(shot);
            // The gas spreads over a cross-section proportional to the exhaust load.
            size*=Mathf.Sqrt(tint.a);
            for (int until=Mathf.Min(now+1,shot.LandingTick);wake.until<until;wake.until++)
            {
                var next=RocketPoint(shot,Flown(shot,wake.until+1));
                float born=Mathf.Max(wake.until,shot.LaunchTime);
                float end=wake.until+1;
                if (born<lights)
                {
                    // Split the launch tick at ignition, even if the entire flight was drawn in one frame.
                    var coast=tint;
                    coast.a*=.12f;
                    var lit=lights<end ? RocketPoint(shot,Flown(shot,lights)) : next;
                    Trail(wake.head,lit,born,wake.way,size,shot.Tick,coast,(Mathf.Min(lights,end)-born)*Skirmish.Step);
                    wake.way+=Vector3.Distance(wake.head,lit);
                    if (lights<=end)
                    {
                        Backblast(lit,wake.head-next,lights,SoftLaunch(shot) ? SoftPuff : Look(shot.Weapon).charge);
                        wake.way=0;
                    }
                    wake.head=lit;
                    born=lights;
                }
                if (born<end)
                {
                    Trail(wake.head,next,born,wake.way,size,shot.Tick,tint,(end-born)*Skirmish.Step);
                    wake.way+=Vector3.Distance(wake.head,next);
                }
                wake.head=next;
            }
            wakes[i]=wake;
        }

        void Landed(FieldView field,in Shot shot,float born,FieldView.VehicleRig hull,Vector3 face)
        {
            var point=shot.Impact;
            var along=shot.ImpactTangent;
            along=along.sqrMagnitude>.01f ? along.normalized : Vector3.forward;
            if (Explodes(shot))
            {
                Shell(field,shot,point,along,born,hull,face);
                return;
            }
            bool shown=InView(lens,point);
            bool mounted=shot.Weapon==Weapon.MountedGun;
            float spurt=shot.Dud ? .5f*Set.DartSpurt : mounted ? Set.GunSpurt : Set.RifleSpurt;
            if (shot.Strike==Strike.Ground && map.WaterHit(point))
            {
                if (shown) Splash(point,born,spurt);
                return;
            }
            if (shot.Strike==Strike.Wall || shot.Strike==Strike.Ground && shot.Material!=CoverMaterial.Metal)
                Hang(point+shot.ImpactNormal*.4f,born,mounted ? 4 : 1.3f,shot.Strike==Strike.Wall ? WallDust(point,Struck(shot)) :
                    Made(shot.Material,point).dust);
            for (int k=0;shown && shot.Dud && k<6;k++)
                Clod(point+shot.ImpactNormal*.1f,Outward(Scatter()*3+Vector3.up*(1+2*Noise()),shot.ImpactNormal),born,
                    map.Elevation(point.Ground()),.05f+.06f*Noise(),new Color(.05f,.055f,.04f),1,Kind.Splinter);
            // Now and then one bounces and sails on, slow and glowing.
            if (shown && !shot.Deflected && !shot.Dud && shot.Strike is Strike.Wall or Strike.Ground && TracerRound(shot) && Noise()<.45f)
            {
                var on=along.Ground().normalized.World(0)*(18+20*Noise())+Scatter()*13;
                on.y=6+12*Noise();
                Ember(point+shot.ImpactNormal*.1f,shot.Strike==Strike.Wall ? Outward(on,shot.ImpactNormal) : on,born,.5f+.7f*Noise(),
                    map.Elevation(point.Ground()),.02f,Tracer(shot),blown:true,least:1);
            }
            if (shot.Deflected)
            {
                if (shot.StruckVehicle>=0 && hull==null) return;
                if (shown && ShowsDeflection(shot,field)) SkipDust(shot,born);
                else along=-shot.ImpactNormal;
            }
            else if (mounted && !field.ShowsLaunch(shot)) along=-shot.ImpactNormal;
            switch (shot.Strike)
            {
                case Strike.Person:
                    // Dust out of the clothes.
                    if (shown) Spurt(point,Vector3.up*.6f-along,born,.022f,Dusty(.5f));
                    return;
                case Strike.Ground when shot.Material==CoverMaterial.Metal:
                case Strike.Armor:
                {
                    if (!shown || mounted && shot.StruckVehicle>=0 && hull==null) return;
                    var normal=face!=default ? face : shot.ImpactNormal==default ? -along : shot.ImpactNormal;
                    if (!shot.Deflected && mounted && hull!=null && hull.ImpactTick==shot.LandingTick && hull.ContactTick!=shot.LandingTick)
                        MarkHull(hull,shot,normal,.075f);
                    if (hull!=null && Knocks(shot))
                    {
                        Knock(shot,hull,normal,shot.ImpactTangent.sqrMagnitude>.01f ? shot.ImpactTangent.normalized : -normal,born);
                        return;
                    }
                    MetalSpray(point,along,normal,born);
                    // Paint and the dust that lay on it.
                    var off=Mixed(HullSmoke,Dusty(1),.7f);
                    Spurt(point,normal+Vector3.up*.4f,born,shot.Dud ? .09f : .028f,off);
                    return;
                }
                case Strike.Wall:
                {
                    var wall=Struck(shot);
                    if (!WallMark(field,shot,0,out var at,out var normal))
                    {
                        Dirt(point,along,born,shown,shot.ImpactNormal,CoverMaterial.Stone,spurt,wall);
                        return;
                    }
                    if (!shown) return;
                    float floor=map.Elevation(at.Ground());
                    var dust=WallDust(at,wall);
                    var chip=Unpacked(dust.r);
                    chip.a=1;
                    for (int k=0; k<7; ++k)
                        Clod(at+normal*.05f,normal*(1+Noise()*2.4f)+Vector3.up*(.3f+Noise()*2)+Scatter()*.8f,born,floor,.015f+Noise()*Noise()*.05f,chip);
                    Spurt(at,normal+Vector3.up*.3f,born,spurt,dust);
                    if (Noise()<.3f)
                        for (int k=0; k<2; ++k)
                        {
                            var exit=Outward(Vector3.Reflect(along,normal)+Scatter()*.6f,normal);
                            Ember(at+normal*.025f,exit.normalized*(3+Noise()*4),born,.15f+Noise()*.12f,floor,.03f,Spark);
                        }
                    return;
                }
                default:
                    Dirt(point,along,born,shown,shot.ImpactNormal,shot.Material,spurt);
                    return;
            }
        }

        // A kinetic autocannon hit can still burst on ground or masonry. Keep that burst visible.
        internal static bool Solid(in Shot shot) => shot.Kinetic && shot.Charge==null;

        static float ShellSize(in Shot shot) => shot.Charge?.Scale ?? (shot.Weapon==Weapon.Cannon ? .7f : .5f);
        // Scale the plume and its light together, leaving the pressure radius alone.
        internal static float ShellSize(in Shell shell) => shell.Charge.Scale*(shell.Hellfire ? 1.6f : shell.Source switch
        {
            Role.Badger=>1.3f, Role.Sokol=>1.5f, _ when Profile.RocketBattery(shell.Source)=>1.12f, _=>1
        });

        // A heavy round: high explosive on the ground, on people and on walls, or a dart that drives on
        // into them, and on armour a piercing hit that leaves the vehicle smoking.
        void Shell(FieldView field,in Shot shot,Vector3 point,Vector3 along,float born,FieldView.VehicleRig hull,Vector3 face)
        {
            float size=ShellSize(shot);
            float reach=shot.Charge?.PressureRadius ?? 0;
            bool solid=Solid(shot);
            switch (shot.Strike)
            {
                case Strike.Armor:
                    if (!InView(lens,point)) return;
                    if (hull!=null) HullStrike(shot,hull,face,along,born);
                    // A visible burst need not reveal a vehicle that has dropped out of sight.
                    else if (shot.Charge!=null && field.ShowsBlast(point)) Blast(point,born,size,reach,default);
                    return;
                case Strike.Wall:
                    var wall=Struck(shot);
                    if (WallMark(field,shot,size,out var at,out var normal))
                    {
                        if (InView(lens,at)) Breach(at,normal,born,size,Masonry(wall).grit);
                        if (solid) Drive(at,normal,WallDust(at,wall));
                        else Blast(at,born,size*.8f,reach,new() { Wall=wall },normal);
                    }
                    // A roof or narrow ledge can stop the round without room for a decal.
                    else if (solid) Drive(point,shot.ImpactNormal,WallDust(point,wall));
                    else Blast(point,born,size,reach,new() { Wall=wall, Roof=RoofStyle(field,wall), Stuff=Heap(wall) },shot.ImpactNormal);
                    return;
                default:
                    if (ShotDown(shot))
                    {
                        if (InView(lens,point)) Intercept(point,along,born,size);
                        return;
                    }
                    if (shot.Material==CoverMaterial.Metal && InView(lens,point))
                        MetalSpray(point,along,shot.ImpactNormal,born);
                    if (solid)
                    {
                        if (shot.Material!=CoverMaterial.None) Dirt(point,along,born,InView(lens,point),shot.ImpactNormal,shot.Material,Set.DartSpurt);
                        else Plough(point,along,born);
                        return;
                    }
                    if (shot.Material==CoverMaterial.None) Shower(field,point,born);
                    // A raised crater lip is still soil. The impact itself can
                    // change its height before the renderer sees the strike.
                    Blast(point,born,size,reach,new() { Stuff=shot.Material },
                        shot.Material!=CoverMaterial.None ? shot.ImpactNormal : default,groundShell:GroundHE(shot));
                    return;
            }

            // Dust and rubble burst back out of the hole.
            void Drive(Vector3 hole,Vector3 face,Color dust)
            {
                if (!InView(lens,hole)) return;
                Spurt(hole,face+Vector3.up*.4f,born,.7f*Set.DartSpurt,dust);
            }
        }

        // A dart drives on through open ground and throws the earth up ahead of it, spurt behind spurt, each
        // further on, a little later and smaller. A steep one goes straight in.
        void Plough(Vector3 point,Vector3 along,float born)
        {
            var spot=point.Ground();
            float cut=map.CutWeight(spot);
            impactSurface.SampleImpact(map,spot,cut);
            // Someone in its way does not hold it up.
            point.y=impactSurface.Support(point,0,out var normal);
            var skim=Vector3.ProjectOnPlane(along,normal);
            bool hard=map.Bridge(spot);
            var furrow=skim.sqrMagnitude>.15f ? 2.6f*skim : Vector3.forward;
            Mark(GroundPoint(map,spot+skim.Ground(),cut),furrow,Vector3.Cross(normal,furrow).normalized,.55f,6,
                hard ? HoleInRoad : HoleInEarth,0,true);
            if (!InView(lens,point)) return;
            if (hard) MetalSpray(point,along,normal,born);
            var earth=Soil(point);
            for (int i=0;i<4;i++)
            {
                float far=(1.1f+.35f*i)*i;
                var next=spot+skim.Ground()*far;
                var at=i==0 ? point : GroundPoint(map,next);
                if (i>0 && (hard || !map.Size.Inside(next) || !map.ClearWalls(point+normal*.4f,at+Vector3.up*.2f))) break;
                Spurt(at,normal+skim*(.35f+.15f*i),born+far/(40*Skirmish.Step),Set.DartSpurt/(1+.55f*i),earth);
            }
            for (int k=0;k<10;k++)
                Clod(point+normal*.1f,normal*(2+5*Noise())+skim*(2+8*Noise())+Scatter()*1.6f,born,point.y,.05f+.07f*Noise(),
                    Lump(earth),.55f,Kind.Clump);
            landscape.Stir(spot,born,3);
        }

        void MetalSpray(Vector3 point,Vector3 along,Vector3 normal,float born)
        {
            float floor=map.Elevation(point.Ground());
            var bounce=Vector3.Reflect(along,normal);
            for (int k=0;k<10;k++)
            {
                var d=bounce+Scatter()*.72f+Vector3.up*.33f;
                d+=normal*Mathf.Max(0,.12f-Vector3.Dot(d,normal));
                Ember(point+normal*.025f,d.normalized*(5+Noise()*8),born,.14f+Noise()*.22f,floor,.05f,Spark,least:1);
            }
        }

        // The white core in the Strike film is 1.3 m in radius at unit scale (see FORMULAS, Firelight).
        const float StrikeScale=.55f, StrikeCore=1.3f*StrikeScale;
        // How many millimetres across the finest drops are that spray off a plate, by eye.
        const float SprayDrop=.02f;
        static float HullStrikeSize(in Shot shot) => Knocks(shot) ? .5f : shot.Weapon==Weapon.Autocannon ? .48f :
            shot.Charge?.Scale ?? (shot.Weapon==Weapon.Launcher ? 1.12f : 1);

        // A tank's own defence set the missile off in the air (Skirmish.InterceptMissile). Any other end there has a face
        // or a material.
        bool ShotDown(in Shot shot) => shot.Weapon==Weapon.Launcher && shot.Strike==Strike.Ground && shot.ImpactNormal==default &&
            shot.Material==CoverMaterial.None && !LiftsDust(map,shot.Impact,map.ImpactFloor(shot.Impact.Ground()),false);

        // A ball of fire in the air. What is left of the missile flies on the way it was going, spreading out, and
        // rattles off whatever stands there.
        void Intercept(Vector3 point,Vector3 along,float born,float size)
        {
            Shake(point,size);
            Burst(Film.Strike,point,StrikeScale*size,born,HullSmoke,along);
            Burst(Film.Strike,point,.4f*size,born,HullSmoke,-along);
            var under=GroundPoint(map,point.Ground());
            var dust=Earth(under);
            dust.a=.4f*Bare(under.Ground());
            if (point.y<under.y+4) Burst(Film.Skirt,under,.4f*size,born,dust);
            float floor=map.Elevation(point.Ground());
            for (int k=0;k<40;k++)
            {
                bool on=k%4!=0;
                var velocity=(on ? along+Scatter()*.45f : Scatter()).normalized*((on ? 16 : 7)+Noise()*18);
                Ember(point,velocity,born,.3f+Noise()*.6f,floor,.05f,k%3==0 ? Fragment : Spark);
                if (k%8==1 && smokeView.Height<35)
                    Clod(point,velocity*.5f,born,floor,.04f+Noise()*.06f,new Color(.12f,.11f,.1f,1));
            }
        }

        // What a hit does to a hull that takes it: a white flash, hot metal off the plate, and dust shaken
        // loose. A shell or a missile bursts there as well. The fire inside belongs to the kill (FleetEffects.Wreck).
        void HullStrike(in Shot shot,FieldView.VehicleRig hull,Vector3 normal,Vector3 along,float born)
        {
            bool burst=shot.Weapon==Weapon.Autocannon;
            float size=HullStrikeSize(shot);
            var point=shot.Impact;
            var up=Vector3.ProjectOnPlane(Vector3.up,normal).normalized;
            if (up==Vector3.zero) up=Vector3.forward;
            var lip=point+normal*.12f;
            // A dart, a burst of cannon fire or a missile's jet moves the hull by centimetres. The view stands still, or it would
            // hide that. Only a shell that bursts on the armour sends out a shock that reaches the viewer.
            if (!burst && shot.Weapon!=Weapon.Launcher && shot.Charge is {} shell) Shake(point,size,shell.PressureRadius);
            // A dart only throws up paint, rust and ground metal, a thin cloud with no fire in it. The blast of the rest sweeps the ground.
            var cloud=HullSmoke;
            if (Solid(shot)) (cloud.b,cloud.a)=(0,.6f);
            else Blow(point,normal,born,.7f*size);
            Burst(Film.Strike,lip,StrikeScale*size,born,cloud,normal);
            Rattle(hull,born,size,!burst);
            Skim(lip,normal,along,up,born,size,burst ? 14 : 46);
            Scorch(hull,shot,normal,size);
            hull.Strike(shot,along);
            if (burst || Solid(shot)) return;
            // What it shook and swept off hangs beside the hull and drifts away.
            var under=GroundPoint(map,hull.Body.position.Ground());
            Haze(under,.4f*size,born,Soil(under));
        }

        // It has gone in. A shell that bursts on the outside has not, whatever it breaks there.
        static bool Pierced(in Shot shot) => shot.ArmorDamage>0 && (shot.Weapon==Weapon.Launcher || Solid(shot));

        // Dark smoke pours out of a hole in the armour for a while, wherever the hull drives. So one sees that it went in.
        void Smoulder(FieldView field,int previous,int now)
        {
            const int every=3, lasts=80;
            foreach (var scar in dents)
            {
                if (!scar.Part || scar.Rig.WreckTick>=0 || !Heavy(scar.Shot.Weapon) || !Pierced(scar.Shot) || !field.Displays(scar.Rig,scar.Shot)) continue;
                int since=scar.Shot.LandingTick;
                for (int tick=Mathf.Max(previous,since)+1;tick<=Mathf.Min(now,since+lasts);tick++)
                {
                    if ((tick-since)%every!=0) continue;
                    var at=scar.Part.TransformPoint(scar.At);
                    if (!InView(lens,at)) break;
                    var way=(at-scar.Rig.Body.TransformPoint(scar.Rig.Hull.center)).Ground().World(0).normalized;
                    var smoke=FuelSmoke;
                    smoke.b=0;
                    Roll(Film.Strike,at,.35f+.3f*Noise(),tick,smoke,1.1f*Mathf.Sqrt(1-(tick-since)/(float)lasts),.35f,1.6f,2.5f,
                        .4f*way+Vector3.up*(1.3f+.5f*Noise()));
                }
            }
        }

        readonly List<(FieldView.VehicleRig hull,float far)> showered=new();

        // A round that bursts beside a vehicle throws dirt over it.
        void Shower(FieldView field,Vector3 at,float born)
        {
            const float reach=7;
            if (!InView(lens,at)) return;
            field.Near(at,reach,showered);
            foreach (var (hull,far) in showered)
            {
                float share=1-far/reach, floor=map.Elevation(at.Ground());
                var earth=Soil(at);
                var across=hull.Body.TransformPoint(hull.Hull.center)-at;
                Rattle(hull,born,share,true);
                var dust=earth;
                dust.a=.7f*share;
                Blow(at+.6f*across,across.normalized+Vector3.up*.7f,born+2,1.6f*hull.Hull.extents.z,dust);
                for (int k=0;k<18*share;k++)
                {
                    // Over the hull and down behind it.
                    float time=.7f+.6f*Noise();
                    var to=across*(.8f+1.1f*Noise())+Scatter()*hull.Hull.extents.x;
                    Clod(at+Vector3.up*.2f,to.Ground().World(0)/time+Vector3.up*(4.9f*time+hull.Hull.extents.y/time),born,floor,
                        .05f+.1f*Noise()*Noise(),Lump(earth),.55f,Kind.Clump);
                }
            }
        }

        // What a rocket's body gives the hull that stops it: 12 kg at 200 m/s, in kN s. One that glances off keeps most of it.
        const float RocketPush=2.4f, GlancingShare=.3f;

        // It hits like a thrown girder. Metal sprays off, the dust jumps, the hull rocks, and the body breaks up and
        // tumbles away. Nothing burns.
        void Knock(in Shot shot,FieldView.VehicleRig hull,Vector3 normal,Vector3 along,float born)
        {
            float size=HullStrikeSize(shot), floor=map.Elevation(shot.Impact.Ground());
            var up=Vector3.ProjectOnPlane(Vector3.up,normal).normalized;
            if (up==Vector3.zero) up=Vector3.forward;
            var lip=shot.Impact+normal*.12f;
            var cloud=HullSmoke;
            (cloud.b,cloud.a)=(0,.6f);
            Burst(Film.Strike,lip,StrikeScale*size,born,cloud,normal);
            // Paint, rust and the dust of the road hang there for a second.
            Spurt(lip,normal+Vector3.up*.5f,born,.16f,new(HullSmoke.r,HullSmoke.g,0,.8f));
            Rattle(hull,born,1,true);
            Skim(lip,normal,along,up,born,size,34);
            Scorch(hull,shot,normal,size);
            hull.Strike(along*(RocketPush*(shot.Dud ? 1 : GlancingShare)),shot.Impact);
            // One that glances off is drawn whole (Ricochet).
            for (int k=0;shot.Dud && k<9;k++)
                Clod(lip,Outward(Vector3.Reflect(along,normal)*(2+4*Noise())+Scatter()*2.5f+Vector3.up*(1.5f+3*Noise()),normal),born,floor,
                    k==0 ? .16f : .04f+.07f*Noise(),new Color(.05f,.055f,.04f),k==0 ? 6 : 1,Kind.Splinter);
        }

        // The marks that heavy rounds have left on a hull. They stay on the part they hit for as long as it drives.
        struct Scar
        {
            public Shot Shot;
            public FieldView.VehicleRig Rig;
            public Transform Part;
            public Vector3 At, Across, Along;
        }

        const int MostScars=96, ScarsPerHull=8;
        readonly List<Scar> dents=new();

        void Scorch(FieldView.VehicleRig hull,in Shot shot,Vector3 normal,float size)
        {
            MarkHull(hull,shot,normal,size);
            var upright=Mathf.Abs(hull.ContactFace.y)>.99f ? Vector3.forward : Vector3.up;
            int same=0, oldest=-1;
            for (int i=dents.Count-1;i>=0;i--)
                if (dents[i].Rig==hull) (same,oldest)=(same+1,i);
            if (same>=ScarsPerHull) dents.RemoveAt(oldest);
            else if (dents.Count>=MostScars) dents.RemoveAt(0);
            dents.Add(new Scar { Shot=shot, Rig=hull, Part=hull.ContactPart, At=hull.ContactMark,
                Across=Vector3.Cross(upright,hull.ContactFace)*(.93f*size), Along=upright*(.68f*size) });
        }

        void Scars(FieldView field,float tick)
        {
            for (int i=dents.Count-1;i>=0;i--)
            {
                var scar=dents[i];
                // A film that jumps back shows the hull before the hit. A wreck is black all over.
                if (!scar.Part || scar.Rig.WreckTick>=0 || scar.Shot.LandingTick>tick+1) { dents.RemoveAt(i); continue; }
                var at=scar.Part.TransformPoint(scar.At);
                var across=scar.Part.TransformDirection(scar.Across);
                var along=scar.Part.TransformDirection(scar.Along);
                if (!smokeView.Contains(at,across,along) || !field.Displays(scar.Rig,scar.Shot)) continue;
                Puff(at,across,along,new Color(.023f,.017f,.012f,.84f*scar.Rig.Shown));
            }
        }

        bool Scarred(FieldView.VehicleRig hull)
        {
            foreach (var scar in dents)
                if (scar.Rig==hull && scar.Shot.LandingTick==hull.ContactTick) return true;
            return false;
        }

        // The jolt shakes the dust out from under the tracks.
        void Rattle(FieldView.VehicleRig hull,float born,float size,bool roof)
        {
            // It lies low and is thickest under the middle, where its clouds overlap.
            var box=hull.Hull;
            float strength=Mathf.Min(1,size), wide=box.extents.x+box.extents.z;
            for (int k=-1;k<=1;k++)
            {
                var under=GroundPoint(map,hull.Body.TransformPoint(box.center+.55f*k*box.extents.z*Vector3.forward).Ground());
                var dust=Soil(under,.35f);
                dust.b=0;
                float cloud=wide*(1.25f+.3f*Noise());
                Roll(Film.PuffA,under+Vector3.down*(.2f*cloud),cloud/reels[(int)Film.PuffA].spans[^1],born,dust,
                    .22f*strength*Bare(under.Ground()),2.2f,.7f,1.1f);
            }
            // What had settled on the roof jumps off it and runs over the edges, a moment after the blow.
            var shed=Dusty(.15f*strength);
            shed.b=0;
            if (roof) Roll(Film.PuffA,hull.Body.TransformPoint(box.center+.8f*box.extents.y*Vector3.up),
                wide/reels[(int)Film.PuffA].spans[^1],born+1,shed,1,1.9f,.9f,.8f);
        }

        // Most of the metal skims off along the plate and the rest comes straight back.
        void Skim(Vector3 lip,Vector3 normal,Vector3 along,Vector3 up,float born,float size,int count)
        {
            float floor=map.Elevation(lip.Ground());
            var tangent=Vector3.Cross(up,normal);
            var spray=(normal*.77f+Vector3.Reflect(along,normal)*.55f+up*.65f).normalized;
            var skim=Vector3.ProjectOnPlane(along,normal);
            for (int k=0;k<count;k++)
            {
                var way=Turn(2*Mathf.PI*Noise());
                var d=k%4==0 ? spray+Scatter()*.5f : skim+tangent*way.x+up*way.y+normal*(.08f+.3f*Noise());
                var velocity=d.normalized*((7+Noise()*19)*(.52f+.48f*size));
                Ember(lip,velocity,born,.25f+Noise()*.65f,floor,.05f,k%3==0 ? Fragment : Spark,least:1);
                if (k%8==0 && smokeView.Height<35)
                    Clod(lip,Outward(velocity*.4f,normal),born,floor,(.045f+Noise()*.08f)*size,new Color(.22f,.19f,.16f,1));
            }
        }

        internal static void MarkHull(FieldView.VehicleRig hull,in Shot shot,Vector3 normal,float size) =>
            MarkHull(hull,shot.Anchored ? shot.Impact-shot.ImpactTangent : shot.Muzzle,shot.Impact,normal,shot.LandingTick,size);

        // Fit only the lingering mark to the metal.
        static void MarkHull(FieldView.VehicleRig hull,Vector3 from,Vector3 point,Vector3 normal,int tick,float size)
        {
            var part=FieldView.PlateContact(hull,from,ref point,ref normal);
            if (part) point+=normal*.035f;
            else part=hull.Body;
            hull.ContactTick=tick;
            hull.ContactPart=part;
            hull.ContactMark=part.InverseTransformPoint(point);
            hull.ContactFace=part.InverseTransformDirection(normal);
            hull.ContactSize=size;
        }

        // A heavy round into a wall: a bigger hole, a breach puff and chunks of what it is built of.
        void Breach(Vector3 at,Vector3 normal,float born,float size,Color grit,Kind kind=Kind.Shard)
        {
            float floor=map.Elevation(at.Ground());
            int chunks=5+(int)(10*size);
            for (int k=0; k<chunks; ++k)
            {
                var chip=at+normal*.1f+Vector3.ProjectOnPlane(Scatter(),normal)*.2f;
                var velocity=normal*(1.5f+Noise()*3.5f)+Vector3.up*(1+Noise()*3)+Scatter()*1.2f;
                Clod(chip,Outward(velocity,normal),born,floor,
                    .06f+Noise()*.08f*(.5f+size),Broken(grit),.8f,kind);
            }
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
        void Dirt(Vector3 point,Vector3 along,float born,bool shown,Vector3 face,CoverMaterial material,float spurt,Structure wall=null)
        {
            var spot=point.Ground();
            float cut=map.CutWeight(spot);
            float floor=map.ViewedFloor(spot);
            if (material!=CoverMaterial.None)
            {
                if (!shown) return;
                var way=(face==Vector3.zero ? -along : face)+Vector3.up*.6f;
                var (dust,chip,kind)=Made(material,point,wall);
                if (material==CoverMaterial.Fabric)
                {
                    Spurt(point,way,born,.8f*spurt,dust);
                    return;
                }
                if (face!=Vector3.zero)
                {
                    point+=face*.025f;
                    for (int k=0;k<2+30*spurt;k++)
                    {
                        var velocity=Outward(face*(1.6f+Noise()*1.8f)+Scatter()+Vector3.up,face);
                        float radius=.022f+Noise()*(.03f+.2f*spurt);
                        if (kind==Kind.Splinter) Clod(point,velocity*1.35f,born,floor,radius*.5f,chip,kind:Kind.Splinter);
                        else Clod(point,velocity,born,floor,radius,chip,kind:Kind.Shard);
                    }
                }
                Spurt(point,way,born,.9f*spurt,dust);
                if (material==CoverMaterial.Timber) Leaves(point,born,spurt);
                return;
            }
            bool hard=map.Bridge(spot);
            Mark(GroundPoint(map,spot,cut),Vector3.right,Vector3.forward,.16f+Noise()*.08f,4,
                hard ? HoleInRoad : HoleInEarth,0,true);
            if (!shown) return;
            var away=new Vector3(along.x,0,along.z).normalized;
            if (hard)
            {
                for (int k=0; k<3; ++k)
                    Ember(point,(Vector3.up*.6f+away*.5f+Scatter()*.6f).normalized*(3+Noise()*4),born,.15f+Noise()*.15f,floor,.03f,Spark);
                Spurt(point,Vector3.up+away*.5f,born,.8f*spurt,Street);
                return;
            }
            impactSurface.SampleImpact(map,spot,cut);
            point.y=Mathf.Max(point.y,impactSurface.Support(point,0,out var normal));
            bool road=cut<=.13f && map.OnRoad(spot);
            var jet=DirtJet(along,normal,road,3+Noise()*2,out _);
            var earth=Soil(spot.World(floor));
            if (spurt>Set.RifleSpurt) jet*=1.25f;
            Spurt(point,jet.normalized,born,spurt,earth);
            var tilt=Quaternion.FromToRotation(Vector3.up,normal);
            int clods=road ? 1+(int)(Noise()*2) : 3+(int)(Noise()*3);
            for (int k=0; k<clods; ++k)
                Clod(point+normal*.04f,tilt*Spread()*(.5f+Noise()*1.1f)+jet*.6f,born,floor,
                    .023f+Noise()*.024f,Lump(earth));
        }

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

        // Uneven fans share a heading, so that clods and glowing flecks leave a burst together.
        // A steeper fan travels less far out, and a facade turns the inward ones back to the street.
        internal static Vector3 Fan(float seed,int i,Vector3 face)
        {
            var direction=Turn(seed*6.2832f+i*2.4f+Variation(seed,i+9)*.88f);
            float lift=Mathf.Repeat(seed*3.38f+i*.382f,1);
            float reach=(.54f+.68f*Variation(seed,i+21))*(1-.45f*lift);
            return Outward(new Vector3(direction.x*reach,.39f+.81f*lift,direction.y*reach),face);
        }

        // Shallow fragments outrun the cloud before they fall back.
        internal static Vector3 FragmentVelocity(Vector3 fan,float speed)
        {
            bool low=fan.y<.82f;
            var velocity=fan*(speed*(low ? 1.8f : 1));
            velocity.y=fan.y*speed*(low ? .85f : 1.24f);
            return velocity;
        }

        const float HalfAlphaStep=.5f/255;
        // The ground light cools with the fire inside the cloud.
        const float FlashLife=.26f;
        const float ShellCooling=2;
        internal static float ImpactHeat(float seconds)
        {
            if (seconds<0 || seconds>=FlashLife) return 0;
            float t=seconds/FlashLife;
            return (1-t)*(1-t*t);
        }

        internal static float BurstCandela(float radius,float seconds)
        {
            float heat=ImpactHeat(seconds);
            if (heat<=0) return 0;
            float flash=heat+1.3f*Mathf.Exp(-seconds/.03f);
            return Laws.FlameCandela(radius,flash*flash);
        }

        void BurstLight(Vector3 at,float size,float seconds)
        {
            float radius=FireRadius(size);
            Illuminate(at,BurstCandela(radius,seconds),radius);
        }

        // A mortar bomb's fire is a step across. A heavy howitzer's swallows a squad.
        internal static float FireRadius(float size) => .68f*size*Mathf.Sqrt(size);
        // Its light comes from up here, where the ground and the walls around face it.
        static float FireTop(float size) => 1.2f*FireRadius(size);

        // An HE shell striking open ground throws the same soil as a battery round.
        static bool GroundHE(in Shot shot) => shot.Strike==Strike.Ground && shot.Charge?.DirectShell==true &&
            shot.Material==CoverMaterial.None;

        internal static bool LiftsDust(Battlefield map,Vector3 center,float floor,bool hellfire)
        {
            // A hit on a vehicle can sweep the street below it. Keep roofs between the blast and the ground.
            return center.y<=floor+.6f || hellfire && center.y<floor+3 &&
                map.ClearWalls(center,center.Ground().World(floor+.05f));
        }

        // What a shell digs out comes down again, in lumps up to a third of a metre. The rules' own hole says how much:
        // a bowl a metre deep and half as wide as the broken ground holds .4 cubic metres for every square metre of
        // its radius, and a fifth of that stays in lumps. Few are big.
        void Earthfall(Vector3 center,float hole,float born,float floor,Color dust)
        {
            const float lump=.007f; // cubic metres, on average
            int count=Mathf.RoundToInt(.2f*.4f*hole*hole/lump);
            for (int k=0;k<count;k++)
            {
                float steep=(48+34*Noise())*Mathf.Deg2Rad, speed=Mathf.Sqrt(hole)*(4+6.5f*Noise()), big=Noise();
                var way=Turn(2*Mathf.PI*Noise());
                var from=center+(way*(.4f*hole*Noise())).World(.3f);
                Unveil(from,way.World(0)*(speed*Mathf.Cos(steep))+Vector3.up*(speed*Mathf.Sin(steep)),born,floor,.09f+.27f*big*big*big,dust);
            }
        }

        // Lumps come out of the fire, and would lie black across the flash if they were seen any sooner.
        void Unveil(Vector3 from,Vector3 velocity,float born,float floor,float size,Color dust)
        {
            const float veiled=.12f;
            velocity+=Vector3.down*(4.9f*veiled);
            Clod(from+velocity*veiled,velocity+Vector3.down*(4.9f*veiled),born+veiled/Skirmish.Step,floor,size,Lump(dust),.55f,Kind.Clump);
        }

        // Earth as cameras take it. It stands up in spikes for a third of a second. Then a dark, torn cloud leans away with the
        // wind and thins from the top, while pale dust runs out low to all sides, the far clouds a moment after the near ones.
        // The lumps fall out of it (Earthfall).
        void Upheave(Vector3 center,float scale,float born,bool heavy,Color dust)
        {
            // Of the film with the fire only that. Its earth would grow round heads and come down in strands.
            ref var fire=ref Burst(Film.ShellA,center,scale,born,new(dust.r,dust.g,dust.b,.04f));
            fire.Life=1.5f;
            float slow=Mathf.Sqrt(scale/.45f), turn=2*Mathf.PI*Noise();
            var torn=dust;
            (torn.r,torn.g,torn.b,torn.a)=(Shaded(dust.r,.62f),Shaded(dust.g,.62f),0,.6f);
            Thin(ref Burst(Film.PuffA,center,1.3f*scale,born,torn),.33f*slow);
            var core=Mixed(dust,FuelSmoke,.8f);
            core.b=0;
            Heap(-1.8f,.9f,.8f,1.9f,2.6f);
            Heap(2,2.9f,.69f,1.8f,2.2f);
            if (heavy) Heap(4.7f,5.8f,.49f,1.5f,1.6f);
            if (heavy) Heap(-.2f,-.9f,.67f,1.8f,2.6f);
            var low=dust;
            (low.b,low.a)=(0,Mathf.Lerp(.5f,1,Bare(center.Ground())));
            for (int k=0;k<(heavy ? 7 : 4);k++)
            {
                bool far=k%2==1;
                var beside=center.Ground()+Turn(turn+2.4f*k)*(scale*(far ? 8+3*Noise() : 4.5f+2*Noise()));
                if (!map.Size.Inside(beside)) continue;
                float size=scale*(.53f+.18f*Noise());
                Roll(Film.PuffA,GroundPoint(map,beside)+Vector3.down*(2.6f*size),size,born+(far ? 3*slow : 0),low,.45f,1.9f,.8f,2*slow);
            }

            // Smoke and earth are one in it, so it climbs with half its heat.
            void Heap(float aside,float up,float size,float thick,float hang)
            {
                var beside=lens.transform.right*(aside*scale)+Vector3.up*(up*scale);
                Mixes(ref Roll(Film.PuffA,center+beside,.7f*size*scale,born+3*slow,core,Deep(scale)*thick,1,1.3f,hang*slow),slow,Vector3.up*.5f,beside);
            }
        }

        internal void Splash(Vector3 at,float born,float size)
        {
            var mist=Dust(new Color(.78f,.88f,.89f),new Color(.29f,.44f,.42f));
            Spurt(at,Vector3.up,born,size,mist);
            float speed=Mathf.Sqrt(2*Siltline.Shell.Gravity*size);
            var drops=new Color(.63f,.81f,.83f,.75f);
            for (int i=0;i<6+18*size;i++)
            {
                var v=Vector3.up*(speed*(.5f+Noise()))+Scatter()*(speed*.5f);
                Ember(at,v,born,2*speed/Siltline.Shell.Gravity,at.y,.05f,drops);
            }
        }

        void Blast(Vector3 center,float born,float size,float reach,in Target on,Vector3 face=default,BlastCharge shell=null,
            bool groundShell=false)
        {
            var wall=on.Wall;
            var spot=center.Ground();
            float floor=map.ImpactFloor(spot);
            if (map.WaterHit(center))
            {
                float spray=BurstScale(size,shell!=null || groundShell);
                Burst(Film.ShellA,center,spray,born,HullSmoke,Vector3.up);
                Splash(center,born,spray);
                if (InView(lens,center)) Shake(center,size,reach);
                return;
            }
            if (face==Vector3.zero && center.y<floor+.6f && map.ViewedCraters?.Shelters(spot)!=true)
                Scorch(spot,1.45f*size);
            bool heavy=shell!=null || groundShell;
            // A pitched roof overhangs its eaves by less than a metre.
            bool house=wall?.CanAdapt==true, high=house && center.y>wall.Foundation+wall.Eaves-1;
            bool over=high && (heavy || face.y>.3f), inside=house && !high && face==Vector3.zero && wall.Contains(spot);
            // A grenade in a room shows by what leaves through the openings, not over the roof.
            bool shut=inside && !heavy && wall.RoofRemains;
            bool ground=face==Vector3.zero && !over && !inside && LiftsDust(map,center,floor,shell==BlastCharge.Hellfire);
            bool loose=ground && !map.Bridge(spot) && !map.OnRoad(spot);
            // What was dug and stacked by hand gives off soil.
            bool works=face==Vector3.zero && (on.Camp || wall?.CrewWork==true);
            bool solid=on.Hull!=null || on.Stuff!=CoverMaterial.None;
            if (ground)
            {
                impactSurface.SampleImpact(map,spot,map.CutWeight(spot));
                center.y=Mathf.Max(center.y,impactSurface.Support(center,0,out _));
            }
            float scale=BurstScale(size,heavy);
            var made=Made(on.Stuff,center,wall);
            var dust=ground || works ? Soil(spot.World(floor),.35f) : on.Hull!=null ? HullSmoke : made.dust;
            if (ground)
            {
                Upheave(center,scale,born,heavy,dust);
                Splinters(center,size,born,heavy);
                if (loose && shell!=null && !solid) Earthfall(center,Skirmish.HoleRadius(shell),born,floor,dust);
            }
            else if (!shut)
            {
                // A hit on a building vents out of the wall and climbs it, in the wall's own dust.
                var way=face==default ? default : face*.8f+Vector3.up*.6f;
                if (works) Burst(Film.ShellA,center,.8f*scale,born,dust,way);
                else BeatOut(center,scale,born,dust,face,way);
                if (house && heavy) Wrap(wall,center,scale,born,dust);
            }
            if (over) Unroof(wall,on.Roof,center,size,born);
            else if (inside) Indoors(wall,center,size,born,heavy);
            else if (works && heavy) Splintered(wall,center,size,born,floor);
            if (!shut) Haze(center,scale,born,ground ? Earth(spot.World(floor)) : dust);
            if (!InView(lens,center)) return;
            Shake(center,size,reach);
            if (center.y<floor+3) landscape.Stir(spot,born,Mathf.Min(10,size*6));
            var outward=face==Vector3.zero ? Vector3.up : face;
            if (on.Over!=null) Rattle(on.Over,born,size,true);
            if (on.Hull!=null) Shaken(on.Hull,center,born,size);
            else if (on.Stuff is not (CoverMaterial.None or CoverMaterial.Fabric))
                Breach(center,outward,born,size,made.grit,made.kind);
            if (on.Stuff==CoverMaterial.Timber) Leaves(center,born,size);
            // Loose soil throws more clumps than a hard surface sheds chips. A roof has thrown its own.
            float seed=Mathf.Repeat(center.x*.16f+center.z*.31f+born*.047f,1);
            var source=center+outward*(.18f*size);
            float speed=Mathf.Sqrt(size);
            for (int k=0;k<(over ? 0 : loose ? 18 : 6)*size;k++)
            {
                var velocity=FragmentVelocity(Fan(seed,k,face),speed*(4+Noise()*5));
                Unveil(source,Outward(velocity+Scatter()*speed,face),born,floor,(.063f+Noise()*.103f)*speed,dust);
            }
            float hotTrail=heavy ? loose ? .046f : .019f : .027f;
            for (int k=0;k<16*size;k++)
            {
                // Flecks separate along the same jets. Only the hottest
                // leave a bright trail, the rest read against the low dust.
                var fan=Fan(seed,k+8,face);
                bool hot=loose || heavy ? Variation(seed,k+41)<(loose ? .13f : .19f) : k%3!=1;
                var velocity=fan*(speed*(16+Noise()*21));
                if (k%3!=0) velocity.y*=.52f;
                float life=.085f+Noise()*(hot ? .13f : .19f);
                if (heavy && loose && hot) life*=1.9f;
                Ember(source,Outward(velocity,face),born,life,floor,
                    hot ? hotTrail : .015f,hot ? new Color(4.5f,2.1f,.68f) : new Color(.032f,.021f,.012f),blown:true);
            }
        }

        // How much of the ground lies bare. City streets are asphalt and its squares are slabs and
        // lawns. A desert road is packed earth.
        float Bare(Vector2 at) => urban ? .6f*(1-RoadShare(at)) : 1;

        // Scorch and drifting dust cross the verge of a road gradually.
        float RoadShare(Vector2 at)
        {
            var cell=new Vector2(Mathf.Floor(at.x-.5f)+.5f,Mathf.Floor(at.y-.5f)+.5f);
            var f=at-cell;
            float a=Mathf.Lerp(map.OnRoad(cell) ? 1 : 0,map.OnRoad(cell+Vector2.right) ? 1 : 0,f.x);
            float b=Mathf.Lerp(map.OnRoad(cell+Vector2.up) ? 1 : 0,map.OnRoad(cell+Vector2.one) ? 1 : 0,f.x);
            return Mathf.Lerp(a,b,f.y);
        }

        // The split between the dark centre and broken edge follows the ground.
        void Scorch(Vector2 spot,float radius)
        {
            float angle=Mathf.Repeat(spot.x*.173f+spot.y*.47f,1)*2*Mathf.PI;
            var axis=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            // The bowl burns into the surface hit. Only the fallout straddles the verge.
            bool bridge=map.Bridge(spot);
            var core=bridge || map.OnRoad(spot) ? new Color32(7,6,5,168) : ScorchCore;
            var x=Vector2.right*radius;
            var z=Vector2.up*radius;
            float west=Road(spot-x), east=Road(spot+x), south=Road(spot-z), north=Road(spot+z);
            float verge=(west+east+south+north)*.25f;
            var gradient=new Vector2(east-west,north-south)*.5f;
            float road=Mathf.Lerp(verge,1,Road(spot));
            var centre=GroundPoint(map,spot);
            const int sectors=CraterSectors;
            var first=Edge(0);
            var previous=first;
            var pair=first;
            for (int i=1;i<=sectors;i++)
            {
                var next=i==sectors ? first : Edge(i);
                // Two sectors share a centre vertex.
                if ((i&1)==0)
                {
                    int inner=NextScar(default,centre,pair.soil,previous.soil,next.soil,true);
                    scarTint[inner]=core;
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

            float Road(Vector2 at) => bridge ? 1 : RoadShare(at);

            (Vector3 soil,Vector3 lip,Vector3 tip,Color32 bowl,Color32 tint) Edge(int i)
            {
                // The long fallout streaks start outside a compact bowl.
                var ray=Turn(angle+i*(2*Mathf.PI/sectors));
                float along=Vector2.Dot(axis,ray);
                var p=spot*.73f+ray*1.51f;
                float lobe=Mathf.PerlinNoise(p.x,p.y)-.5f;
                float reach=Mathf.Clamp(.83f+along*(.29f*along+.13f)+1.13f*lobe,.47f,1.5f);
                float grit=Variation(angle,i);
                float bowl=.27f+.2f*grit;
                float edge=bowl+.13f+.18f*Variation(angle,i+17);
                var soil=GroundPoint(map,spot+ray*(radius*bowl));
                var lip=GroundPoint(map,spot+ray*(radius*edge));
                float patch=Mathf.Clamp01(road+Vector2.Dot(ray,gradient)*edge);
                var tip=GroundPoint(map,spot+ray*(radius*(edge+Mathf.Lerp(.67f,.49f,patch)*reach*reach)));
                var gritTint=Color32.Lerp(new Color32(27,14,6,119),new Color32(25,17,11,105),patch);
                float facing=Vector2.Dot(ray,Landscape.LightRay.Ground());
                float light=.44f+.56f*grit;
                var inside=Color32.Lerp(core,gritTint,light*(.16f+.16f*facing));
                var rim=Color32.Lerp(Soot,gritTint,light*(.54f+.55f*facing));
                rim.a=(byte)(rim.a*Mathf.Lerp(1,.46f+.26f*grit,patch));
                return (soil,lip,tip,inside,rim);
            }
        }

        internal static Vector3 GroundPoint(Battlefield map,Vector2 at) => GroundPoint(map,at,map.CutWeight(at));
        static Vector3 GroundPoint(Battlefield map,Vector2 at,float cut) =>
            at.World((cut==0 ? map.GroundHeight(at,cut,map.Natural(at)) : map.ImpactFloor(at,cut))+.05f);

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

        // Do not extrapolate past a miss. Reserve room for the entire irregular
        // rim (up to 1.25 times the nominal radius) on the same piece of wall.
        internal bool WallMark(FieldView field,in Shot shot,float size,out Vector3 at,out Vector3 normal)
        {
            int id=shot.WallId;
            at=shot.Impact;
            normal=shot.ImpactNormal;
            if ((uint)id>=(uint)field.WallCount || Mathf.Abs(normal.y)>.01f) return false;
            bool small=size==0;
            float radius=small ? .17f : .65f+.62f*size, rough=radius*1.25f;
            float clearance=normal==Vector3.zero ? field.WallSupport(id,shot.Muzzle,shot.Impact,rough,out at,out normal) :
                field.WallClearance(id,at,normal,rough);
            if (clearance<=0) return false;
            float scale=Mathf.Min(1,clearance/rough);
            float core=small ? .075f+Noise()*.03f : .2f+.25f*size;
            int sides=small ? 4 : 6;
            var across=Vector3.Cross(Vector3.up,normal);
            var dust=small ? new Color32(141,132,115,140) : new Color32(130,121,105,150);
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

        int NextScar(WallStamp stamp,Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool crater=false)
        {
            int slot=crater ? craters.Next() : pocks.Next();
            if (!crater) wallStamps[slot]=stamp;
            return scars.Lay(slot,a,b,c,d,stamp.Owner==0);
        }

        // A cutaway temporarily hides a facade. When the actual geometry changes
        // discard only the marks that have lost their backing.
        void RefreshWalls(FieldView field,int count)
        {
            if (wallStates.Length<count) System.Array.Resize(ref wallStates,count+16);
            Vector3 spot=default;
            float room=0, near=0;
            // A house of a city that nothing has happened to stands as it stood.
            foreach (var house in field.buildings.Live)
            {
                int i=house.Data.Id;
                var (shape,cut)=field.WallState(i);
                ref var state=ref wallStates[i];
                int repair=map.Structures[i].Repaired;
                bool geometry=shape!=state.shape, restored=repair!=state.repair;
                if (!geometry && !restored && cut==state.cut) continue;
                state=(shape,cut,repair);
                // One house after the other, because its walls are read only when another house was asked about before.
                for (int q=0;q<PockCount;q++)
                {
                    ref var stamp=ref wallStamps[q];
                    if (stamp.Owner!=i+1) continue;
                    // The sectors of one mark follow each other, the widest first.
                    if (geometry && (stamp.Surface!=spot || stamp.Radius>near))
                    {
                        (spot,near)=(stamp.Surface,stamp.Radius);
                        room=field.WallClearance(i,spot,stamp.Normal,near);
                    }
                    if (restored || geometry && room<stamp.Radius) stamp.Owner=0;
                    WallAlpha(scarTint,4*q,cut || stamp.Owner==0 ? (byte)0 : stamp.Alpha,scarTints);
                }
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

        readonly Dictionary<(float launched,int shooter,int slot,VehicleMount mount),Vector3> leaving=new();

        // Where it lands is out of our sight, but we see it go. The tracer is ours to follow as far as somebody of ours sees
        // the ground below it, and it goes out one step before any wall or slope in its way, since we didn't see it land there.
        // Asks for scenery only, never for who stands there.
        Shot Leaving(in Shot shot,FieldView view)
        {
            var key=(shot.LaunchTime,shot.Shooter,shot.Slot,shot.Mount);
            if (!leaving.TryGetValue(key,out var end))
            {
                var (from,along)=(shot.Muzzle,shot.Impact-shot.Muzzle);
                int steps=0;
                while (Followed(from+along*((steps+1)*GroundSight.Cell))) steps++;
                if (steps>0)
                {
                    var path=ShotPath.Remaining(map,from,from+along*(steps*GroundSight.Cell),false,0,0);
                    if (path.Blocked) steps=Mathf.FloorToInt(Vector3.Distance(from,path.Point)/GroundSight.Cell);
                }
                end=from+along*(steps*GroundSight.Cell);
                if (leaving.Count>=256) leaving.Clear();
                leaving[key]=end;
            }
            return end.Equals(shot.Muzzle) ? shot : new Shot(shot.Muzzle,end,shot.Side,shot.Tick,false,shot.Seen,shot.Weapon,Strike.Pass,
                shot.Shooter,shot.Sniper,blastRound:shot.BlastRound,slot:shot.Slot,mount:shot.Mount,caliber:shot.Caliber,offsetMs:shot.OffsetMs);

            // The fog lies where nobody sees a man standing.
            bool Followed(Vector3 at)
            {
                var spot=at.Ground();
                if (!map.Size.Inside(spot)) return false;
                float floor=map.SightBase(spot,null);
                return at.y>=floor && view.ShowsBlast(spot.World(Mathf.Min(at.y,floor+Profile.Roster[(int)Role.Line].Eye)));
            }
        }

        // Rounds in flight and the flash of the guns that fired them. Rounds
        // from out of sight show only where they land.
        void Gunfire(Skirmish game,float tick,FieldView view)
        {
            // Preserve a readable tracer core at command zoom, as wide to the eye on every screen.
            float stroke=Mathf.Clamp(Mathf.Max(1.4f*arcminute,.92f*pixel),.012f,.22f);
            float scale=Mathf.Clamp(36*arcminute,1,3.5f);
            var shots=view.ShotPoses;
            Frame.Each((e:this,game,tick,view,scale,shots),shots.Count,static (x,i) =>
            {
                var (e,game,tick,view,scale,shots)=x;
                var (toward,right,up)=(e.smokeForward,e.smokeRight,e.smokeUp);
                var shot=shots[i];
                float age=(tick-shot.LaunchTime)*Skirmish.Step;
                float flight=shot.Flight;
                if (age<0 || age>flight+.45f) return;
                // Retained history is longer than most visuals. Resolve a
                // moving rig or wall contact only while something can draw.
                bool mounted=shot.Weapon==Weapon.MountedGun;
                bool rocket=HasMotor(shot);
                if (shot.DepartureOnly && !rocket && TracerRound(shot) && view.ShowsLaunch(shot)) shot=e.Leaving(shot,view);
                float flash=shot.Weapon==Weapon.Cannon ? .22f : rocket ? LauncherFlash : Mathf.Clamp((tick-e.priorTick)*Skirmish.Step,Set.FlashTime,Mathf.Max(.1f,Set.FlashTime));
                const float hullFlash=.21f;
                bool knock=Knocks(shot), impact=(Explodes(shot) || knock) && shot.Strike!=Strike.Pass && game.Ticks>=shot.LandingTick &&
                    age<flight+(shot.StruckVehicle>=0 ? hullFlash : FlashLife);
                bool trace=!shot.DepartureOnly && age<flight && (rocket || TracerRound(shot));
                bool launch=(age<flash || trace) && view.ShowsLaunch(shot);
                bool skim=age>flight && ShowsDeflection(shot,view);
                if (!impact && !launch && !skim) return;
                var rig=view.ShotRig(shot);
                Vector3 from=view.LaunchPoint(shot,rig,out var liveTip,sampleTip:launch && age<flash),to=shot.Impact;
                FieldView.VehicleRig hull=null;
                var normal=Vector3.zero;
                if (shot.StruckVehicle>=0) hull=view.HullContact(shot,from,out to,out normal);
                if (skim && (shot.StruckVehicle<0 || hull!=null)) e.Ricochet(shot,age-flight);
                // A visible impact can light its surroundings even when the
                // source isn't known. Never light the hidden source itself.
                if (impact)
                {
                    bool light=shot.Weapon==Weapon.Autocannon;
                    if (hull!=null)
                    {
                        // Keep the first few frames sharp, even on low particles.
                        var face=to+normal*.23f;
                        float core=light ? .45f : .91f, radius=core*Mathf.Sqrt(scale);
                        var lamp=face+normal*.65f+Vector3.up*.6f;
                        float white=StrikeCore*HullStrikeSize(shot), lux=Shader.GetGlobalFloat(FieldLux);
                        if (Solid(shot) || knock)
                        {
                            // Nothing in a dart burns. Steel sprays off white hot, and drops this fine are dark again within
                            // two pictures. A picture shows what has shone since the last one.
                            float shines=Laws.MoltenLight(Mathf.Max(0,(e.priorTick-shot.LandingTick)*Skirmish.Step),SprayDrop);
                            e.FlashPuff(face,right*radius*.74f,up*radius*.84f,new Color(5,4,2.8f,Mathf.Pow(shines,1/3f)));
                            if (!light) e.Illuminate(lamp,Laws.WhiteCandela(white,shines,lux),white,white:true);
                        }
                        else
                        {
                            float after=1-(age-flight)/hullFlash, heat=after*after;
                            e.FlashPuff(face,right*radius*1.9f,up*radius,new Color(5,1.35f,.29f,heat));
                            e.FlashPuff(face,right*radius*.74f,up*radius*.84f,new Color(5,4,2.8f,after));
                            e.Flame(lamp,core,heat);
                            // Bursts of small shells keep to the flame, or by day the street would flicker white.
                            if (!light) e.Illuminate(lamp,Laws.CoreCandela(white,age-flight,lux),white,white:true);
                        }
                    }
                    else if (shot.StruckVehicle<0 && !Solid(shot) && !knock)
                    {
                        float charge=ShellSize(shot);
                        bool shell=GroundHE(shot);
                        var offset=shot.Strike==Strike.Wall || shot.Material!=CoverMaterial.None ?
                            shot.ImpactNormal*.6f : Vector3.up*(shell ? FireTop(charge) : .58f);
                        float elapsed=(tick-shot.LandingTick)*Skirmish.Step;
                        e.BurstLight(to+offset,charge,shell ? ShellCooling*elapsed : elapsed);
                    }
                }
                if (!launch) return;
                float length=Vector3.Distance(from,to);
                var along=shot.DepartureOnly ? shot.Impact-shot.Muzzle : (to-from)/Mathf.Max(.01f,length);
                if (trace)
                {
                    float t=Flown(shot,tick);
                    if (rocket)
                    {
                        var path=new Shot(shot,from,to);
                        var tip=RocketPoint(path,t);
                        var axis=(tip-RocketPoint(path,Mathf.Max(0,t-.025f))).normalized;
                        float lights=Lights(shot);
                        var lit=RocketPoint(path,Mathf.Max(0,Flown(shot,lights)));
                        if (t>0) e.Rocket(tip,axis,MotorTrail(shot).size,tick,Vector3.Distance(lit,tip),tick<lights ? 0 : 1);
                    }
                    else e.InFlight(shot,from+along*(length*Mathf.Min(1,t)),along,length*Mathf.Min(1,t),length/flight);
                }
                if (age<flash)
                {
                    from=liveTip;
                    if (rig!=null && (!shot.Anchored || mounted && liveTip==rig.Muzzle)) along=rig.Bore;
                    float fade=1-age/flash;
                    if (rig!=null && rig.Vehicle.Backblast)
                    {
                        e.JetLight(from,rig.Bore,OpenMuzzle,fade);
                        e.JetLight(rig.Vehicle.Backblast.position,-rig.Bore,OpenBreech,fade);
                    }
                    // A short flash may peak between pictures. Expose the peak once on the frame that contains it.
                    else if (!Heavy(shot.Weapon)) e.Flash(shot,from,along,e.priorTick<shot.LaunchTime ? 1 : 1-(1-fade)*(1-fade),age,view.Suppressed(shot));
                    else if (SoftLaunch(shot)) e.Plume(Rear(from,along,rig),along,SoftFlame*Mathf.Sqrt(fade),SoftFlame/RocketFlame);
                    else if (shot.Weapon==Weapon.Launcher) e.JetLight(Rear(from,along,rig),-along,Look(shot.Weapon).charge,fade);
                    else
                    {
                        float charge=Look(shot.Weapon).charge;
                        e.JetLight(from,along,charge,fade);
                        if (age<Set.FlashTime) e.Tongues(.37f*shot.LaunchTime+.071f*shot.Shooter,from-along*(.33f*charge),along,1.15f*charge,1);
                    }
                }
            },static (x,i) => Frame.Of(x.shots[i]));
            var grenades=view.GrenadePoses;
            Frame.Each((e:this,game,tick,view,scale,grenades),grenades.Count,static (x,i) =>
            {
                var (e,game,tick,view,scale,grenades)=x;
                var round=grenades[i];
                if (GrenadePoint(round,tick,out var point) && view.InPicture(point))
                    e.Explosion(round,point,game.Ticks,tick,scale);
            },static (x,i) => Frame.Of(x.grenades[i]));
            var shells=view.RevealEnemies ? game.AllShells : game.Shells;
            Frame.Each((e:this,game,tick,view,stroke,shells),shells.Count,static (x,i) =>
            {
                var (e,game,tick,view,stroke,shells)=x;
                var shell=shells[i];
                float fired=BurstAge(shell.Tick,game.Ticks,tick);
                var (size,flash,rope,brake)=Firing(shell.Source);
                bool rack=rope>0;
                bool boost=rack && fired<BoostTime;
                bool incoming=tick>=shell.Explosion-6 && tick<shell.Explosion;
                if (fired>=0 && (fired<flash || boost || incoming) && ShowsTube(view,shell))
                {
                    bool path=ShellTrace(shell,tick);
                    if (fired<flash)
                    {
                        float fade=1-fired/flash;
                        if (rack && path) e.JetLight(Exhaust(shell,out var axis),-axis,RackJet,fade);
                        else
                        {
                            // Close enough to share a light, the two jets from the brake add their areas.
                            float area=brake && path ? 1+2*BrakeJet*BrakeJet : 1;
                            e.JetLight(shell.Muzzle,Tube(shell),size,fade,area);
                        }
                    }
                    if (path && fired>0 && (boost || incoming))
                    {
                        var head=shell.At(tick);
                        if (!view.InPicture(head) || !boost && !InView(e.lens,head)) return;
                        var tail=shell.At(tick-EyeSums/Skirmish.Step);
                        var along=(head-tail).normalized;
                        if (boost) e.Rocket(head,along,rope,tick,Vector3.Distance(shell.Muzzle,head),
                            Mathf.Clamp01((BoostTime-fired)/.4f),InView(e.lens,head));
                        else e.Falling(tail,head,rack ? 2.9f : .7f,stroke);
                    }
                }
                float age=BurstAge(shell.Explosion,game.Ticks,tick);
                if (shell.Smoke || (!shell.Burst && !view.RevealEnemies) || age<0 || age>=FlashLife || !view.InPicture(shell.Landing)) return;
                float charge=ShellSize(shell);
                bool ground=shell.Flight>0 && LiftsDust(e.map,shell.Landing,e.map.ImpactFloor(shell.Landing.Ground()),false);
                if (ground) e.GroundFlash(shell.Landing,charge,age);
                else e.BurstLight(shell.Landing+Vector3.up*.8f,charge,age);
            },static (x,i) => Frame.Of(x.shells[i]));
        }

        // A rocket in flight: a dark body, and the flame of its motor behind it. It shines through the smoke it is
        // wrapped in. Size is that of its smoke.
        void Rocket(Vector3 nozzle,Vector3 along,float size,float tick,float travel,float heat=1,bool draw=true)
        {
            float flicker=1+.13f*Mathf.Sin(9.1f*tick)+.09f*Mathf.Sin(23.7f*tick);
            float flame=RocketFlame*size*Mathf.Sqrt(size)*flicker;
            if (draw)
            {
                var edge=Vector3.Cross(along,smokeForward).normalized*(.07f*size);
                var nose=nozzle+along*(1.4f*size);
                Quad(nozzle-edge,nozzle+edge,nose+edge*.5f,nose-edge*.5f,new Color(.05f,.045f,.04f,1),new Color(.2f,.18f,.14f,1));
            }
            Plume(nozzle,along,Mathf.Min(travel,flame)*heat,size,flicker*heat,draw);
        }

        const float RocketFlame=1.6f;

        // Only the point of light survives when the nozzle is smaller than a pixel.
        void Plume(Vector3 nozzle,Vector3 along,float length,float size,float glare=1,bool draw=true)
        {
            const float breadth=.19f;
            if (length<=0) return;
            Flame(nozzle-along*(.4f*length),Mathf.Sqrt(.55f*length*breadth*size),1);
            if (!draw) return;
            var side=Vector3.Cross(along,smokeForward).normalized;
            Through.Tracer(nozzle-along*length,nozzle,breadth*size,new Color(5,3,.95f,glare));
            Tongue(.45f,.55f,breadth*size,new Color(2.4f,.5f,.04f,0),new Color(4.2f,1.5f,.22f,.8f));
            Tongue(.17f,.3f,.1f*size,new Color(5,2.6f,.7f,.6f),new Color(7,5.6f,3.6f,1));
            float glow=Mathf.Max(.75f*pixel,.42f*size*glare);
            var core=new Color(4,2.4f,1.2f,.38f*Mathf.Clamp01(glare));
            QueueBillow(new Billow { Center=nozzle, Across=smokeRight*glow, Rise=smokeUp*glow, Front=size, Low=core, High=core });

            void Tongue(float back,float half,float across,Color low,Color high) => QueueBillow(new Billow {
                Center=nozzle-along*(back*length), Rise=along*(half*length), Across=side*across, Front=size, Low=low, High=high });
        }

        // Shows fire that a house hides from the lens.
        internal ThroughHouses Through;

        // A tracer as a film shows it: a small hot point, drawn out by its way while the shutter is open. Four of five rounds of
        // a belt don't glow. They show by the flash that sends them off and by what they hit.
        void InFlight(in Shot shot,Vector3 head,Vector3 along,float way,float speed)
        {
            var hot=Tracer(shot);
            Dash(shot,head,along,way,speed,hot);
            float bead=Look(shot.Weapon).bead;
            // By night it lights the ground it passes over.
            float radius=.05f+bead;
            Trace(head,along,way,speed,radius,bead>0 ? Laws.FlameCandela(radius,1) : Laws.TraceCandela,Tracer(battle.Of(shot.Side).Faction));
            if (bead==0) return;
            float size=Seen(bead,1.5f);
            Puff(head,smokeRight*size,smokeUp*size,new Color(Set.TracerBead*hot.r,Set.TracerBead*hot.g,Set.TracerBead*hot.b,.9f));
        }

        // Uneven along its length, soft at both ends, and never twice the same. No shorter than two pixels.
        void Dash(in Shot shot,Vector3 head,Vector3 along,float way,float speed,Color hot)
        {
            float seed=.29f*shot.LaunchTime+.17f*shot.Slot+.053f*shot.Shooter;
            float length=Mathf.Min(way,Mathf.Max(speed/Set.Shutter*(.7f+.6f*Variation(seed,1)),2*pixel));
            float core=Seen(Set.TracerCore,Set.TracerMinutes)*(.8f+.4f*Variation(seed,2));
            var tail=head-along*length;
            if (length<=0 || !smokeView.CoversTrail(tail,head,core)) return;
            hot.a=Mathf.Lerp(1,.8f,Landscape.DaylightFactor)*(.55f+.45f*Variation(seed,3));
            Through.Tracer(tail,head,2.5f*core,hot);
            var side=Vector3.Cross(along,smokeForward).normalized*core;
            float thin=.35f+.4f*Variation(seed,4), thick=.6f+.35f*Variation(seed,5);
            Part(0,.3f,.7f,0,thin);
            Part(.3f,.55f,.85f,thin,thick);
            Part(.55f,.85f,.95f,thick,1);
            Part(.85f,1,.75f,1,.45f);

            void Part(float from,float to,float wide,float cold,float lit) =>
                Band(tail+along*(length*from),tail+along*(length*to),side*wide,new Color(hot.r,hot.g,hot.b,hot.a*cold),new Color(hot.r,hot.g,hot.b,hot.a*lit));
        }

        // Feather both edges to zero from the same bright centreline.
        void Band(Vector3 tail,Vector3 head,Vector3 side,Color cold,Color lit)
        {
            Color low=new(cold.r,cold.g,cold.b,0), high=new(lit.r,lit.g,lit.b,0);
            Quad(tail-side,tail,head,head-side,low,cold,lit,high);
            Quad(tail+side,tail,head,head+side,low,cold,lit,high);
        }

        // Presentation only. Like HitSource.Against, use the heavy gun for a vehicle mine or roadside charge.
        internal static BlastCharge GroundBurst(in Grenade round) => round.HeavyGround ? BlastCharge.Tank : BlastCharge.Grenade;

        // A bomb or a burnt-out rocket on its way down, 12 cm thick and dark. The eye sums its picture over the way it falls
        // meanwhile, so each place on that way is covered only for the bomb's length of it.
        void Falling(Vector3 tail,Vector3 head,float length,float stroke)
        {
            const float half=.061f;
            float way=(head-tail).magnitude, width=Mathf.Max(half,.5f*stroke), hides=length/(length+way)*half/width;
            if (!smokeView.CoversTrail(tail,head,width)) return;
            var side=Vector3.Cross(head-tail,smokeForward).normalized*width;
            var middle=Vector3.Lerp(head,tail,Mathf.Min(.5f,length/Mathf.Max(.01f,way)));
            Color dark=new(.05f,.045f,.04f,hides), clear=new(.05f,.045f,.04f,0);
            Quad(tail-side,tail+side,middle+side,middle-side,clear,dark);
            Quad(middle-side,middle+side,head+side,head-side,dark,clear);
        }

        internal static bool GrenadePoint(Grenade round,float tick,out Vector3 point)
        {
            point=round.At(tick);
            return round.Shown(tick);
        }

        // Fraction 1 can reach the fuse time before combat publishes the burst.
        internal static float BurstAge(int explosion,int now,float tick) =>
            now<explosion ? -1 : (tick-explosion)*Skirmish.Step;

        static (Vector3,Vector3) GrenadeAxes(in Grenade round,float tick,Vector3 right,Vector3 up,float width,float height)
        {
            float spin=(Mathf.Min(tick,round.Still)-round.Tick)*.63f;
            float cos=Mathf.Cos(spin),sin=Mathf.Sin(spin);
            return ((right*cos+up*sin)*width,(up*cos-right*sin)*height);
        }

        void GroundFlash(Vector3 center,float size,float age) =>
            BurstLight(center+Vector3.up*FireTop(size),size,age*ShellCooling);

        void Explosion(in Grenade round,Vector3 center,int now,float tick,float scale)
        {
            float age=BurstAge(round.Explosion,now,tick);
            if (age>=FlashLife) return;
            if (age<0)
            {
                // A dark egg that tumbles ahead of a pale streak, longer and brighter from further up. The shout
                // and the men who throw themselves down are the warning.
                float far=Mathf.InverseLerp(6,56,smokeView.Height);
                GrenadePoint(round,tick-Mathf.Lerp(.6f,2.4f,far),out var tail);
                Streak(tail,center,smokeForward,.016f+.03f*far,Color.clear,new Color(.95f,.92f,.84f,.3f+.45f*far));
                var (u,v)=GrenadeAxes(round,tick,smokeRight*scale,smokeUp*scale,.052f,.064f);
                Canister(center,u,v,.4f,.5f,new Color(.018f,.02f,.012f),new Color(.12f,.13f,.08f));
                return;
            }
            // The burst owns the material and smoke. Keep the light sampled
            // here so it follows the same view filter as the flying marker.
            float size=GroundBurst(round).Scale;
            if (round.HeavyGround) GroundFlash(center,size,age);
            else BurstLight(center+Vector3.up*.38f,size,age);
        }

        public void Dispose()
        {
            lamps.Dispose();
            Storm.Dispose();
            CloseLarge();
            Object.Destroy(tracks.Mesh); Object.Destroy(scars.Mesh); Object.Destroy(clouds); Object.Destroy(shade); Object.Destroy(fire);
            Object.Destroy(contacts); Object.Destroy(stains); Object.Destroy(wheels.Mesh); Object.Destroy(rutPaint);
            Object.Destroy(soles.Mesh); Object.Destroy(solePaint); Object.Destroy(scarPaint);
            Object.Destroy(Paint); Object.Destroy(smoke); Object.Destroy(shadePaint); Object.Destroy(turbulence);
            foreach (var again in unseen.Values) Object.Destroy(again);
            DisposeCraters();
        }
    }
}
