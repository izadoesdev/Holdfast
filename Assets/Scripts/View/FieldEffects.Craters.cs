using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        // What lies round one shell hole: earth thrown out in uneven rays, broken paving stood on edge, clods and
        // chips. All of it follows from the hole, so one found later or seen in a film looks like one watched.
        sealed class Rim
        {
            public readonly GameObject Body=new("Crater",typeof(MeshFilter),typeof(MeshRenderer));
            public readonly Mesh Mesh=new() { name="Crater" };
            public bool Stale;
        }

        // Clods that flew further than that, brick, splinters and spent brass stay where they came to rest, until as
        // many later ones have or the ground there is dug.
        sealed class Litter
        {
            readonly int most, Points;
            readonly RimVertex[] points;
            readonly Mesh mesh=new() { name="Litter" };
            int next, from=int.MaxValue, to;

            public Litter(Transform parent,Material material,Bounds field,ushort[] piece,int points,int most)
            {
                this.most=most;
                Points=points;
                this.points=new RimVertex[most*points];
                var body=new GameObject("Litter",typeof(MeshFilter),typeof(MeshRenderer));
                body.transform.SetParent(parent,false);
                body.GetComponent<MeshFilter>().sharedMesh=mesh;
                body.GetComponent<MeshRenderer>().sharedMaterial=material;
                var faces=new ushort[most*piece.Length];
                for (int i=0;i<faces.Length;i++) faces[i]=(ushort)(piece[i%piece.Length]+i/piece.Length*points);
                mesh.SetVertexBufferParams(this.points.Length,rimLayout);
                mesh.SetVertexBufferData(this.points,0,0,this.points.Length);
                mesh.SetIndexBufferParams(faces.Length,IndexFormat.UInt16);
                mesh.SetIndexBufferData(faces,0,0,faces.Length);
                mesh.SetSubMesh(0,new SubMeshDescriptor(0,faces.Length),MeshUpdateFlags.DontRecalculateBounds);
                mesh.bounds=field;
            }

            public int Add(RimVertex[] lump)
            {
                int place=next;
                Put(place,lump);
                next=(next+1)%most;
                return place;
            }

            public void Put(int place,RimVertex[] lump)
            {
                System.Array.Copy(lump,0,points,place*Points,Points);
                Touch(place);
            }

            public void Remove(int place)
            {
                System.Array.Clear(points,place*Points,Points);
                Touch(place);
            }

            public void Clear(Vector2 a,Vector2 b,float reach)
            {
                for (int i=0;i<most;i++)
                {
                    ref var lump=ref points[i*Points];
                    if (lump.Normal==default || Battlefield.DistanceToLine(lump.Hole,a,b)>=reach) continue;
                    Remove(i);
                }
            }

            public void Upload()
            {
                if (from>=to) return;
                mesh.SetVertexBufferData(points,from,from,to-from,0,MeshUpdateFlags.DontRecalculateBounds);
                (from,to)=(int.MaxValue,0);
            }

            void Touch(int lump)
            {
                from=Mathf.Min(from,lump*Points);
                to=Mathf.Max(to,(lump+1)*Points);
            }

            public void Dispose() => Object.Destroy(mesh);
        }

        // As Crater.shader reads it.
        struct RimVertex
        {
            public Vector3 At, Normal;
            public Color32 Make;
            public Vector3 Hole;
        }

        static readonly VertexAttributeDescriptor[] rimLayout =
        {
            new(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
            new(VertexAttribute.Normal,VertexAttributeFormat.Float32,3),
            new(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4),
            new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,3)
        };

        // Ground that the fire of a hull has blackened. It stays when the wreck has gone. Half is half the hull's width
        // and length, Reach how far from the hull stalks caught fire, and Edge how far from its middle the last trace is.
        struct Burnt
        {
            public Vector2 At, Facing, Half;
            public float Born, Reach, Edge;
            public int Wreck;
            public FieldView.VehicleRig Rig;
            public Rim Rim;
            public TumblingPiece[] Ways;
            public Plate[] Plates;
        }

        // Past this many the oldest gives its place to a new one. The second list holds those in the picture.
        const int MostBurnt=64;
        readonly List<Burnt> burnt=new(), charred=new();
        float burning; // the field's own clock, in seconds

        // How far the last chips fly, in radii of the hole, and how many holes keep theirs. Past that, one out of
        // the picture gives its place to one in it.
        const float RimReach=2.6f;
        const int MostRims=160;
        readonly List<Vector3> rimAt=new(); // where each hole lies: every one of the battle is looked for in each picture
        readonly List<Rim> rims=new(); // one for each hole, empty until it comes into the picture
        readonly Stack<Rim> spareRims=new();
        CraterBed rimBed;
        int rimCuts,rimCount;
        bool paved;
        Transform rimRoot;
        Material[] rimMaterials;
        Litter clods,scraps,wreckage;

        void LoadCraters(Transform parent)
        {
            string path=Vale.SurveyPath(map.Layout.Id);
            var pieces=new Material(Resources.Load<Shader>("Field/Crater"));
            pieces.SetTexture("_BaseMap",Resources.Load<Texture2D>(path+"Ground"));
            pieces.SetTexture("_Streets",Resources.Load<Texture2D>(path+"Streets"));
            pieces.SetTexture("_Crust",Resources.Load<Texture2D>("Field/Crust"));
            if (urban) pieces.SetTexture("_Grass",Resources.Load<Texture2D>("Field/Grass"));
            pieces.SetFloat("_Urban",urban ? 1 : 0);
            // The desktop renderer draws solid things only where its depth pass put them, so there the earth waits
            // for the see-through ones. In the browser those get no shadows.
            var thrown=new Material(pieces) { renderQueue=Application.platform==RuntimePlatform.WebGLPlayer ?
                (int)RenderQueue.Geometry+10 : (int)RenderQueue.Transparent-20 };
            thrown.SetFloat("_From",(float)BlendMode.SrcAlpha);
            thrown.SetFloat("_Onto",(float)BlendMode.OneMinusSrcAlpha);
            thrown.SetFloat("_Solid",0);
            thrown.SetFloat("_Lift",-1);
            thrown.SetShaderPassEnabled("ShadowCaster",false);
            rimMaterials=new[]{thrown,pieces};
            rimRoot=new GameObject("Craters").transform;
            rimRoot.SetParent(parent,false);
            var field=new Bounds(map.Size.Center.World(0),new Vector3(map.Width+40,80,map.Height+40));
            clods=new Litter(rimRoot,pieces,field,lumpFaces,LumpPointCount,1024);
            scraps=new Litter(rimRoot,pieces,field,lumpFaces,LumpPointCount,256);
            Shader.SetGlobalFloat("_Radiated",Laws.Radiated);
            Shader.SetGlobalVector("_CoverHalf",CoverHalf);
            wreckage=new Litter(rimRoot,pieces,field,PieceFaces(true),PlatePointCount,MostBurnt*MostPlates);
        }

        void LayCraters(AirView air)
        {
            var bed=map.ViewedCraters;
            int holes=bed?.Holes.Count ?? 0, cuts=map.Cuts.Count;
            if (bed!=rimBed || holes<rims.Count || cuts<rimCuts)
            {
                foreach (var rim in rims)
                {
                    if (rim==null) continue;
                    rim.Body.SetActive(false);
                    spareRims.Push(rim);
                }
                rims.Clear();
                rimAt.Clear();
                while (burnt.Count>0) Unburn(burnt.Count-1);
                Sweep(default,default,float.PositiveInfinity);
                rimBed=bed;
                rimCuts=cuts;
            }
            // Later digging moves the ground that the older ones lie on.
            for (;rimCuts<cuts;rimCuts++)
            {
                var (a,b,_)=map.Cuts[rimCuts];
                Disturb(a,b,Landscape.CutReach);
            }
            while (rims.Count<holes)
            {
                var hole=bed.Holes[rims.Count];
                Disturb(hole.At,hole.At,hole.Radius+1);
                rims.Add(null);
                rimAt.Add(hole.At.World(map.Bed(hole.At)));
            }
            for (int i=holes-1,left=3;i>=0 && left>0;i--)
            {
                if (rims[i] is { Stale:false } || !Near(i)) continue;
                rims[i]??=Free();
                if (rims[i]==null) return;
                Lay(rims[i],bed.Holes[i]);
                left--;
            }

            bool Near(int i) => air.Contains(rimAt[i],RimReach*bed.Holes[i].Radius+10);

            void Sweep(Vector2 a,Vector2 b,float reach)
            {
                clods.Clear(a,b,reach);
                scraps.Clear(a,b,reach);
                wreckage.Clear(a,b,reach);
            }

            Rim Free()
            {
                if (spareRims.Count>0 || rimCount-burnt.Count<MostRims) return Fresh();
                for (int i=0;i<rims.Count;i++)
                {
                    if (rims[i]==null || Near(i)) continue;
                    var rim=rims[i];
                    rims[i]=null;
                    return rim;
                }
                return null;
            }

            void Disturb(Vector2 a,Vector2 b,float reach)
            {
                Sweep(a,b,reach);
                for (int i=0;i<rims.Count;i++)
                    if (rims[i]!=null && Battlefield.DistanceToLine(bed.Holes[i].At,a,b)<reach+RimReach*bed.Holes[i].Radius)
                        rims[i].Stale=true;
                foreach (var patch in burnt)
                    if (Battlefield.DistanceToLine(patch.At,a,b)<reach+patch.Edge) patch.Rim.Stale=true;
            }
        }

        Rim Fresh()
        {
            if (spareRims.Count>0) return spareRims.Pop();
            rimCount++;
            var rim=new Rim();
            rim.Body.transform.SetParent(rimRoot,false);
            rim.Body.GetComponent<MeshFilter>().sharedMesh=rim.Mesh;
            rim.Body.GetComponent<MeshRenderer>().sharedMaterials=rimMaterials;
            return rim;
        }

        void Unburn(int patch)
        {
            foreach (var plate in burnt[patch].Plates) if (plate.Place>0) wreckage.Remove(plate.Place-1);
            burnt[patch].Rim.Body.SetActive(false);
            spareRims.Push(burnt[patch].Rim);
            burnt.RemoveAt(patch);
            if (burnt.Count==0 && pastureCount==0) landscape.Traffic=null;
        }

        // Blackens the ground around a burning hull the first time its wreck comes into sight, and throws its plates. Gives
        // their ways through the air.
        TumblingPiece[] Blacken(in Wake v,Vector3 source,float born,float megawatts,float blast,out bool first)
        {
            first=false;
            var hull=v.Rig.Hull;
            // An aircraft burns round its tanks, under the rotor, where it comes to rest. Its boom and wings stay clear of the
            // ground, and it still turns and slides when the fire starts.
            bool aircraft=v.Rig.Rotor!=null;
            var at=aircraft ? v.Rest : (v.Point+v.Frame*hull.center).Ground();
            foreach (var patch in burnt)
                if (patch.Wreck==v.Rig.WreckTick && (patch.Rig==v.Rig || (patch.At-at).sqrMagnitude<4)) return patch.Ways;
            if (burnt.Count==MostBurnt) Unburn(0);
            var half=aircraft ? Vector2.one*v.Rig.Spec.Plates.Hull.extents.z : new Vector2(hull.extents.x,hull.extents.z);
            float reach=Mathf.Max(.5f,Laws.Kindles(megawatts)-.5f*(half.x+half.y));
            var rim=Fresh();
            rim.Stale=true;
            var (ways,plates)=Shatter(source,at,half,v.Seed,blast,v.Rig.Vent);
            // Everything has faded out three times as far away.
            burnt.Add(new Burnt { At=at, Facing=(v.Frame*Vector3.forward).Ground().normalized, Half=half, Born=born,
                Reach=reach, Edge=Mathf.Min(15,half.magnitude+3.2f*reach), Wreck=v.Rig.WreckTick, Rig=v.Rig, Rim=rim, Ways=ways, Plates=plates });
            // Its plates have been laid for this picture already, and the roof would stand open without its covers.
            Tumble(burnt[^1],v.Age-(born-v.Rig.WreckTick)*Skirmish.Step);
            landscape.Traffic=this;
            first=true;
            return ways;
        }

        // How far the hull's outline is from here, in metres.
        static float Beyond(in Burnt patch,Vector2 at)
        {
            var off=at-patch.At;
            float along=Mathf.Abs(Vector2.Dot(off,patch.Facing)), across=Mathf.Abs(Vector2.Dot(off,Vector2.Perpendicular(patch.Facing)));
            return Vector2.Max(new Vector2(across,along)-patch.Half,default).magnitude;
        }

        // How much of a tuft that fire has eaten. It spreads as fast as the black on the ground (Crater.shader).
        float Eaten(in Burnt patch,Vector2 root)
        {
            float age=burning-patch.Born*Skirmish.Step;
            if (age<=0 || (root-patch.At).sqrMagnitude>patch.Edge*patch.Edge) return 0;
            float far=Beyond(patch,root)/(patch.Reach*(1-.92f*Mathf.Exp(-.194f*age)));
            return 1-Mathf.SmoothStep(0,1,(far-.7f)/.5f);
        }

        static readonly int Moment=Shader.PropertyToID("_Moment");

        // Each spreads and glows by the age of its own fire, in Crater.shader. Only its place is laid here.
        void LayBurnt(AirView air,float tick)
        {
            // A film that jumps back shows the ground before the fire.
            for (int i=burnt.Count-1;i>=0;i--)
                if (burnt[i].Wreck>tick+1) Unburn(i);
            charred.Clear();
            if (burnt.Count==0) return;
            burning=tick*Skirmish.Step;
            Shader.SetGlobalFloat(Moment,1+burning);
            bool laid=false;
            foreach (var patch in burnt)
            {
                Tumble(patch,(tick-patch.Born)*Skirmish.Step);
                if (!air.Contains(patch.At.World(map.Natural(patch.At)),patch.Edge+10)) continue;
                charred.Add(patch);
                if (laid || !patch.Rim.Stale) continue;
                Lay(patch);
                laid=true;
            }
        }

        readonly RimVertex[] rimPoints=new RimVertex[12288];
        readonly ushort[] rimFaces=new ushort[4*12288];
        readonly float[] rimLevels=new float[64*64];
        int rimPoint,rimFace;
        uint rimSeed;

        void Lay(Rim rim,CraterBed.Hole hole) => Show(rim,Break(hole));

        // The heat lights the ground alike on all sides of the hull, and burning fuel runs downhill from there.
        void Lay(in Burnt patch)
        {
            rimPoint=rimFace=0;
            bool deck=map.Bridge(patch.At), houses=false;
            foreach (var house in map.Structures)
                houses|=(house.Center-patch.At).sqrMagnitude<(house.Radius+patch.Edge)*(house.Radius+patch.Edge);
            float level=deck ? map.Natural(patch.At) : Level(patch.At);
            Carpet(patch.At,patch.Edge,new Vector3(patch.At.x,patch.At.y,-1-patch.Born*Skirmish.Step),deck);
            for (int i=0;i<rimPoint;i++)
            {
                ref var point=ref rimPoints[i];
                var at=point.At.Ground();
                float away=(at-patch.At).magnitude, fall=(level-point.At.y)/Mathf.Max(1,away);
                // A quarter of what the shader can tell is as far as stalks caught fire. The last trace ends inside the carpet.
                float far=Mathf.Max(.25f*Beyond(patch,at)/(patch.Reach*(1+Mathf.Clamp01(10*fall))),4*away/patch.Edge-3);
                // Neither a house nor the river under a bridge burns with it.
                if (far<1 && (deck!=map.Bridge(at) || houses && map.StructureAt(at,.1f)!=null)) far=1;
                point.Make.r=(byte)(255*Mathf.Min(1,far));
            }
            Show(patch.Rim,rimFace);
            // It has no pieces, and their empty share would stretch the bounds to the corner of the map.
            patch.Rim.Mesh.bounds=new Bounds(patch.At.World(level),2*patch.Edge*new Vector3(1,.5f,1));
        }

        // Puts the scratch mesh on the ground, where so much of it is lying earth and the rest is pieces.
        void Show(Rim rim,int earth)
        {
            const MeshUpdateFlags quiet=MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            var mesh=rim.Mesh;
            mesh.Clear();
            mesh.SetVertexBufferParams(rimPoint,rimLayout);
            mesh.SetVertexBufferData(rimPoints,0,0,rimPoint,0,quiet);
            mesh.SetIndexBufferParams(rimFace,IndexFormat.UInt16);
            mesh.SetIndexBufferData(rimFaces,0,0,rimFace,quiet);
            mesh.subMeshCount=2;
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,earth));
            mesh.SetSubMesh(1,new SubMeshDescriptor(earth,rimFace-earth));
            rim.Body.SetActive(true);
            rim.Stale=false;
        }

        // Fills the scratch mesh and gives the end of the thrown earth in it. The rest is pieces.
        int Break(CraterBed.Hole hole)
        {
            rimPoint=rimFace=0;
            // The same hole always breaks the same way, and a piece that finds no room doesn't move the next.
            rimSeed=PersonalKit.MixKey((uint)(hole.At.x*4)+((uint)(hole.At.y*4)<<16));
            uint kept=noise;
            // In the desert only the market court in the middle has slabs.
            var off=hole.At-map.Size.Center;
            paved=urban || Mathf.Max(Mathf.Abs(off.x),Mathf.Abs(off.y))<52;
            Carpet(hole.At,RimReach*hole.Radius,new Vector3(hole.At.x,hole.At.y,hole.Radius));
            int earth=rimFace;
            if (paved)
            {
                Plates(hole);
                Slabs(hole);
            }
            Clods(hole);
            noise=kept;
            return earth;
        }

        // What lies flat follows the ground's own half-metre triangles, so it neither floats nor sinks.
        void Carpet(Vector2 at,float reach,Vector3 middle,bool deck=false)
        {
            int side=Mathf.CeilToInt(4*reach)+2, row=side+2;
            var corner=new Vector2(Mathf.Floor(2*(at.x-reach)),Mathf.Floor(2*(at.y-reach)))*.5f;
            float boards=deck ? map.Natural(at)+.02f : 0;
            for (int z=0;z<row;z++)
            for (int x=0;x<row;x++)
            {
                var p=Point(x-1,z-1);
                rimLevels[z*row+x]=!deck ? map.SurveyHeight(p)+map.ProfileOffset(p,Battlefield.Deformation(map.GroundWeight(p))) :
                    map.Bridge(p) ? map.Natural(p)+.02f : boards;
            }
            for (int z=0;z<side;z++)
            for (int x=0;x<side;x++)
            {
                int c=(z+1)*row+x+1;
                var p=Point(x,z);
                rimPoints[rimPoint++]=new RimVertex
                {
                    At=p.World(rimLevels[c]), Hole=middle,
                    Normal=new Vector3(rimLevels[c-1]-rimLevels[c+1],1,rimLevels[c-row]-rimLevels[c+row]).normalized,
                    Make=new Color32(128,(byte)Mathf.Min(255,Mathf.RoundToInt(map.GroundWeight(p)*CraterBed.Precision)),0,255)
                };
            }
            for (int z=0;z<side-1;z++)
            for (int x=0;x<side-1;x++)
            {
                if (!map.Size.Inside(Point(x,z)) || !map.Size.Inside(Point(x+1,z+1)) ||
                    (Point(x,z)+Vector2.one*.25f-at).sqrMagnitude>reach*reach) continue;
                int a=z*side+x;
                Corner(a); Corner(a+side); Corner(a+1);
                Corner(a+1); Corner(a+side); Corner(a+side+1);
            }

            Vector2 Point(int x,int z) => corner+new Vector2(x,z)*.5f;
            void Corner(int point) => rimFaces[rimFace++]=(ushort)point;
        }

        // How thick asphalt, flags and cast yards are, in metres.
        const float PavingDepth=.12f;

        // Where the ground is paved, the blast has heaved the paving up with the earth under it and cracked it into
        // plates. Each ends over the hole in a ragged edge. Some stand up, some sag and one in six has gone.
        void Plates(CraterBed.Hole hole)
        {
            const int cuts=5;
            System.Span<Vector3> foot=stackalloc Vector3[cuts], crest=stackalloc Vector3[cuts], lip=stackalloc Vector3[cuts], under=stackalloc Vector3[cuts];
            var middle=new Vector3(hole.At.x,hole.At.y,hole.Radius);
            // It is still the road, so what the shell threw out lies on it as on the rest.
            var still=new Color32(255,0,0,255);
            int count=Mathf.Clamp(Mathf.RoundToInt(5.4f*hole.Radius),7,24);
            for (int i=0;i<count;i++)
            {
                float from=Crack(i)+.03f/hole.Radius, to=Crack(i+1)-.03f/hole.Radius;
                noise=PersonalKit.MixKey(rimSeed+2000+(uint)i)|1;
                bool gone=Noise()<.16f, sags=Noise()<.2f;
                float heave=sags ? -.05f : .02f+.16f*Mathf.Pow(Noise(),2);
                var spot=hole.At+Way(.5f*(from+to))*(.95f*hole.Radius);
                if (gone || !map.Paved(spot) || !Settles(spot,false)) continue;
                for (int k=0;k<cuts;k++)
                {
                    float angle=Mathf.Lerp(from,to,(k+(k%4==0 ? 0 : .5f*(Noise()-.5f)))/(cuts-1));
                    float level=Edge(hole,angle,.2f), top=Edge(hole,angle,.74f,level), end=Edge(hole,angle,.97f,top);
                    end=Mathf.Min(top-.08f,end-(k%2==0 ? .02f : .1f)-.2f*Mathf.Pow(Noise(),1.5f));
                    var way=Way(angle);
                    var at=hole.At+way*(level+.05f+.3f*Noise());
                    foot[k]=at.World(Level(at)+.012f);
                    at=hole.At+way*top;
                    crest[k]=at.World(Level(at)+.035f+.4f*Mathf.Max(0,heave));
                    lip[k]=(hole.At+way*end).World(crest[k].y+heave-.02f*Noise());
                    under[k]=lip[k]+way.World(0)*(.01f+.05f*Noise())+Vector3.down*(PavingDepth*(.85f+.3f*Noise()));
                }
                for (int k=0;k<cuts-1;k++)
                {
                    Side(foot[k],foot[k+1],crest[k+1],crest[k],Vector3.up,middle,still);
                    Side(crest[k],crest[k+1],lip[k+1],lip[k],Vector3.up,middle,still);
                    Side(lip[k],lip[k+1],under[k+1],under[k],lip[k]-crest[k],Spot(lip[k]),Snapped());
                }
                var along=lip[cuts-1]-lip[0];
                Side(crest[0],lip[0],under[0],crest[0]+Vector3.down*PavingDepth,-along,Spot(lip[0]),Snapped());
                Side(crest[cuts-1],lip[cuts-1],under[cuts-1],crest[cuts-1]+Vector3.down*PavingDepth,along,Spot(lip[cuts-1]),Snapped());
            }

            // Two plates share one crack.
            float Crack(int i) => 2*Mathf.PI*(i+.6f*((PersonalKit.MixKey(rimSeed^0x2c1b3c6du^(uint)(i%count))&255)/255f-.5f)+(rimSeed&255)/255f)/count;
        }

        // Sods stand along the edge with their inner side in the air, where paving has its plates. Some pieces were
        // thrown further and some slid in. One side of the hole stays almost open, and somewhere else a few lie on top
        // of each other. Each is as thick and has the colours of the ground it was torn out of.
        void Slabs(CraterBed.Hole hole)
        {
            noise=PersonalKit.MixKey(rimSeed^0x9e3779b9u)|1;
            float open=2*Mathf.PI*Noise(), taken=2*Mathf.PI-1-.9f*Noise(), heap=open+taken*(.15f+.7f*Noise());
            int count=Mathf.Clamp(Mathf.RoundToInt(6.6f*hole.Radius),10,30), heaped=3+(int)(Noise()*2.5f);
            float large=Mathf.Min(1,.5f+.22f*hole.Radius);
            for (int i=0;i<count;i++)
            {
                noise=PersonalKit.MixKey(rimSeed+(uint)i)|1;
                bool piled=i<heaped;
                float angle=piled ? heap+.55f*(Noise()-.5f)/hole.Radius : open+taken*(i-heaped+1.7f*Noise()-.35f)/(count-heaped);
                float roll=piled ? 0 : Noise(), edge=Edge(hole,angle);
                float wide=large*(.5f+.85f*Mathf.Pow(Noise(),1.5f)), deep=large*(.45f+.45f*Noise()), thick=.12f+.1f*Noise();
                var home=hole.At+Way(angle)*(.8f*edge);
                bool hard=map.Paved(home), lifted=roll<(hard ? .15f : .66f), slid=roll>=(hard ? .72f : .9f);
                if (hard) thick=PavingDepth*(.85f+.3f*Noise());
                else { wide*=.7f; deep*=.75f; }
                float far=lifted ? edge+.34f*deep+.22f*Noise() : edge*(slid ? .62f+.2f*Noise() : 1.18f+.75f*Noise());
                float tilt=piled ? 5+8*i+6*Noise() : lifted ? 12+30*Mathf.Pow(Noise(),1.4f) : slid ? -24*Noise() : 3+9*Noise();
                if (!lifted) { wide*=.73f; deep*=.8f; }
                var at=hole.At+Way(angle)*far;
                if (!Settles(at,slid)) continue;
                // It rests on the ground's own slope and tips away from the hole.
                var outward=Way(angle+(piled ? 1.6f : lifted ? .7f : 3.1f)*(Noise()-.5f));
                float near=Level(at-outward*(.5f*deep)), rest=Level(at+outward*(.5f*deep)), floor=Level(at);
                float lean=Mathf.Atan2(rest-near,deep)-tilt*Mathf.Deg2Rad;
                if (tilt>0) floor=Mathf.Max(floor,rest-.5f*deep*Mathf.Sin(lean));
                if (piled) floor+=.08f*i;
                Vector3 middle=at.World(floor+.75f*thick), along=Vector2.Perpendicular(outward).World(0)*wide,
                    across=(outward.World(0)*Mathf.Cos(lean)+Vector3.up*Mathf.Sin(lean))*deep;
                if (hard) Chunk(middle,along,across,thick,slid ? .6f : 1,home);
                // Every other one that was thrown lies with its earth up.
                else Sod(middle,along,across,thick,slid ? .6f : lifted || piled || Noise()<.5f ? 1 : .3f,home);
            }
        }

        // Turf tears where its roots let go. The ground's own grass is on top, and below it the earth crumbles away to a
        // smaller, uneven foot. Crater.shader frays the seam between them.
        void Sod(Vector3 middle,Vector3 along,Vector3 across,float thick,float share,Vector2 home)
        {
            const int round=16, rings=4;
            var top=Vector3.Cross(along,across).normalized;
            var from=new Vector3(home.x,home.y,0);
            float light=.9f+.2f*Noise(), turn=2*Mathf.PI*Noise(), lobe=2*Mathf.PI*Noise();
            int first=rimPoint;
            rimPoint+=rings*round+2;
            Put(rings*round,middle+top*(.1f*thick*Noise()),top,1,1);
            Put(rings*round+1,middle-top*thick,-top,.6f,0);
            for (int k=0;k<round;k++)
            {
                float angle=turn+2*Mathf.PI*(k+.7f*(Noise()-.5f))/round;
                var way=Way(angle)*(.46f+.07f*Mathf.Sin(2*angle+lobe)+.05f*Mathf.Sin(3*angle-lobe)+.15f*(Noise()-.5f));
                var spoke=along*way.x+across*way.y;
                var side=spoke.normalized;
                // Its back, its rim, its belly and its foot.
                Put(k,middle+spoke*(.5f+.25f*Noise())+top*(thick*.35f*(Noise()-.5f)),top,1,1);
                Put(round+k,middle+spoke-top*(thick*(.08f+.3f*Mathf.Pow(Noise(),2))),.7f*top+side,1,.34f);
                Put(2*round+k,middle+spoke*(.78f+.34f*Noise())-top*(thick*(.5f+.2f*Noise())),side-.1f*top,.95f,0);
                Put(3*round+k,middle+spoke*(.4f+.35f*Noise())-top*(thick*(.85f+.4f*Noise())),side-.8f*top,.6f,0);
                int next=(k+1)%round;
                Corners(rings*round,k,next);
                for (int ring=0;ring<rings-1;ring++)
                {
                    int a=ring*round+k, b=ring*round+next;
                    Corners(a,a+round,b+round);
                    Corners(a,b+round,b);
                }
                Corners(rings*round+1,(rings-1)*round+next,(rings-1)*round+k);
            }

            void Put(int point,Vector3 at,Vector3 normal,float bright,float grass) => rimPoints[first+point]=new RimVertex
            {
                At=at, Normal=normal.normalized, Hole=from,
                Make=new Color32((byte)(127.5f*light*bright),(byte)(255*grass*share),128,255)
            };

            void Corners(int a,int b,int c)
            {
                rimFaces[rimFace++]=(ushort)(first+a);
                rimFaces[rimFace++]=(ushort)(first+b);
                rimFaces[rimFace++]=(ushort)(first+c);
            }
        }

        // Paving, broken off all round: five to seven uneven corners.
        void Chunk(Vector3 middle,Vector3 along,Vector3 across,float thick,float share,Vector2 home)
        {
            int corners=5+(int)(Noise()*3);
            System.Span<Vector3> upper=stackalloc Vector3[corners], lower=stackalloc Vector3[corners];
            var top=Vector3.Cross(along,across).normalized;
            var from=new Vector3(home.x,home.y,0);
            float turn=Noise(), light=.86f+.3f*Noise();
            for (int k=0;k<corners;k++)
            {
                var spot=Way(2*Mathf.PI*(turn+(k+.7f*Noise())/corners))*(.42f+.2f*Noise());
                upper[k]=middle+along*spot.x+across*spot.y;
                lower[k]=Vector3.Lerp(upper[k],middle,.14f)-top*(thick*(.7f+.5f*Noise()));
            }
            Face(upper,top,from,new Color32((byte)(127.5f*light),(byte)(255*share),0,255));
            for (int k=0;k<corners;k++)
            {
                int next=(k+1)%corners;
                Side(upper[k],upper[next],lower[next],lower[k],upper[k]+upper[next]-2*middle,from,Snapped());
            }
        }

        // Paving is dark where it has just broken.
        Color32 Snapped() => new((byte)(127.5f*(.4f+.3f*Noise())),255,255,255);

        static Vector3 Spot(Vector3 at) => new(at.x,at.z,0);

        // They lie thick along the edge and thin out in a few long rays.
        void Clods(CraterBed.Hole hole)
        {
            const int rays=8;
            bool hard=map.Paved(hole.At);
            System.Span<Vector2> ray=stackalloc Vector2[rays];
            noise=PersonalKit.MixKey(rimSeed^0x5bd1e995u)|1;
            for (int k=0;k<rays;k++) ray[k]=new Vector2(2*Mathf.PI*Noise(),hole.Radius*(.35f+1.7f*Mathf.Pow(Noise(),2)));
            for (int i=0;i<24*hole.Radius;i++)
            {
                noise=PersonalKit.MixKey(rimSeed+1000+(uint)i)|1;
                bool stone=Noise()<(hard ? .5f : .12f);
                float size=.12f*Mathf.Pow(Noise(),2), light=Noise();
                float angle, far;
                if (i%3==0)
                {
                    angle=2*Mathf.PI*Noise();
                    far=Edge(hole,angle)*(.8f+.5f*Noise());
                    size=(.05f+size)*(hard ? 1 : 1.4f);
                }
                else
                {
                    var own=ray[(int)(Noise()*rays)];
                    float thrown=Mathf.Pow(Noise(),1.5f);
                    angle=own.x+(Noise()-.5f)*(.5f-.3f*thrown);
                    far=Edge(hole,angle)+own.y*thrown;
                    size=(.035f+size)*(1-.5f*thrown);
                }
                var spot=hole.At+Way(angle)*far;
                if (!Settles(spot,false)) continue;
                Lump(spot.World(Level(spot)),size,stone ? 3 : 1,Dug(stone,light));
            }
        }

        // Stone keeps the colour of the ground's surface, earth comes from below it.
        static Color32 Dug(bool stone,float light) =>
            new((byte)(127.5f*(stone ? .75f+.6f*light : .95f+.35f*light)),(byte)(stone ? 217 : 0),0,255);

        // A piece that has come to rest. The same one always lies the same way.
        void Strew(in Mote m,Vector3 at)
        {
            bool thin=m.Kind==Kind.Splinter;
            if (!thin && m.Size<.045f) return;
            uint kept=noise;
            noise=PersonalKit.MixKey((uint)(at.x*32)+((uint)(at.z*32)<<16))|1;
            bool stone=m.Kind==Kind.Shard || map.OnRoad(at.Ground()) || Noise()<.12f;
            var c=m.Tint;
            rimPoint=rimFace=0;
            Color32 make=m.Kind==Kind.Clump ? Dug(stone,Noise()) : new Color(Mathf.Sqrt(c.r),Mathf.Sqrt(c.g),Mathf.Sqrt(c.b),0);
            at.y-=m.Size*ClodRadius;
            if (thin) Strip(at,.5f*m.Length,make); else Lump(at,.8f*m.Size,stone ? 3 : 1,make);
            (thin ? scraps : clods).Add(rimPoints);
            noise=kept;
        }

        // A plate torn off a hull, by its thickness and half its width in metres.
        struct Plate
        {
            public float Thick, Size;
            public uint Seed;
            public int Place; // in the wreckage, plus one
            public bool Still;
            public bool Cover; // the cover of a magazine, not torn plate
            public Quaternion Home; // how the cover lay
        }

        const int MostPlates=20, LumpPointCount=13, PlatePointCount=14;

        // The blast pushes alike on every square metre, so the thinnest plates fly fastest and furthest. They cool first
        // too. One that would come down in a house, off the field or under its own hull is left out.
        (TumblingPiece[],Plate[]) Shatter(Vector3 source,Vector2 hull,Vector2 half,float seed,float blast,Transform vent)
        {
            const float longest=6;
            uint kept=noise;
            noise=PersonalKit.MixKey((uint)(source.x*32)+((uint)(source.z*32)<<16)+(uint)(4096*seed))|1;
            int wanted=Mathf.Clamp(Mathf.RoundToInt(20*blast),6,MostPlates);
            var ways=new List<TumblingPiece>(wanted);
            var plates=new List<Plate>(wanted);
            for (int i=0;i<3*wanted && plates.Count<wanted;i++)
            {
                float bearing=2.4f*i+Noise(), steep=(25+45*Noise())*Mathf.Deg2Rad, thick=.002f+.005f*Mathf.Pow(Noise(),1.5f);
                float speed=Laws.PlateSpeed(PlateImpulse*Mathf.Sqrt(blast)*(.8f+.5f*Noise()),thick);
                var plate=new Plate { Thick=thick, Size=.11f+.3f*Mathf.Pow(Noise(),2), Seed=noise };
                var way=new TumblingPiece(map,impactSurface,source,
                    speed*new Vector3(Mathf.Cos(steep)*Mathf.Cos(bearing),Mathf.Sin(steep),Mathf.Cos(steep)*Mathf.Sin(bearing)),.5f,longest);
                way.Flight.Settled(longest,out var rest);
                var spot=rest.Ground();
                if (!map.Size.Inside(spot) || map.StructureAt(spot,.25f)!=null || (spot-hull).magnitude<half.x+plate.Size) continue;
                ways.Add(way);
                plates.Add(plate);
            }
            // The covers of a magazine lie side by side in the roof, and go up whole, one to each side.
            for (int side=-1;side<=1 && vent;side+=2)
            {
                var home=vent.TransformPoint(side*(CoverHalf.x+.02f),.04f-.5f*CoverDeep,0);
                float speed=Laws.CoverSpeed(CoverGives,CoverHalf.x,CoverThick)*(.8f+.4f*Noise());
                TumblingPiece way=default;
                for (int i=0;i<8;i++)
                {
                    float lean=(8+14*Noise())*Mathf.Deg2Rad;
                    var off=Quaternion.AngleAxis(i*45*side+50*(Noise()-.5f),Vector3.up)*(vent.right*side);
                    way=new TumblingPiece(map,impactSurface,home,speed*(vent.up*Mathf.Cos(lean)+off*Mathf.Sin(lean)),.5f,longest,.5f*CoverDeep);
                    way.Flight.Settled(longest,out var rest);
                    var spot=rest.Ground();
                    if (map.Size.Inside(spot) && map.StructureAt(spot,1)==null && (spot-hull).magnitude>half.y+1) break;
                }
                ways.Add(way);
                plates.Add(new Plate { Cover=true, Home=vent.rotation, Seed=noise });
            }
            noise=kept;
            return (ways.ToArray(),plates.ToArray());
        }

        // Half a cover's width and length, how thick its steel is, how deep it is with its rim and ribs, and the pressure
        // under it, in pascals, at which it gives way.
        static readonly Vector2 CoverHalf=new(.53f,.87f);
        const float CoverThick=.012f, CoverDeep=.07f, CoverGives=14000;

        // Newton seconds on a square metre in a blast eleven metres across.
        const float PlateImpulse=260;

        // They turn over in the air, less and less after the first bounce, and stay where they come to rest.
        void Tumble(in Burnt patch,float age)
        {
            for (int i=0;i<patch.Plates.Length;i++)
            {
                ref var plate=ref patch.Plates[i];
                if (plate.Still || age<0 && !plate.Cover) continue;
                ref readonly var way=ref patch.Ways[i];
                plate.Still=way.Flight.Settled(age,out _);
                uint kept=noise;
                noise=plate.Seed|1;
                float left=Mathf.Max(0,way.Flight.Stop-Mathf.Max(age,way.Flight.Hit))+2*Mathf.Max(0,way.Flight.Hit-age);
                var axis=Way(2*Mathf.PI*Noise()).World(0);
                var turn=Quaternion.FromToRotation(Vector3.up,way.Flight.Normal)*
                    Quaternion.AngleAxis((200+300*Noise())*left,axis)*Quaternion.AngleAxis(360*Noise(),Vector3.up);
                if (plate.Cover)
                {
                    // It has lain in the roof until now, so it starts from there. In the air it turns over, and comes to lie on
                    // either side.
                    float gone=Mathf.Clamp01(age/way.Flight.Stop);
                    int halves=3+(int)(4*Noise());
                    turn=Quaternion.AngleAxis(180*halves*gone,axis)*Quaternion.Slerp(plate.Home,turn,gone);
                    Cover(way.At(Mathf.Max(0,age)),turn,age>0,halves%2==1);
                }
                else Torn(way.At(age),turn,plate,-1-patch.Born*Skirmish.Step);
                noise=kept;
                if (plate.Place>0) wreckage.Put(plate.Place-1,rimPoints);
                else plate.Place=wreckage.Add(rimPoints)+1;
            }
        }

        // Six ragged corners, bent across the middle. Steel draws thin before it tears, so the glow goes out from the corners inwards.
        void Torn(Vector3 at,Quaternion turn,in Plate plate,float born)
        {
            const int round=6;
            float bend=.25f+.5f*Noise(), wide=.55f+.45f*Noise(), soot=.17f+.12f*Noise();
            var hole=new Vector3(at.x,at.z,born);
            for (int k=0;k<=round;k++)
            {
                var p=Way(2*Mathf.PI*(k+.6f*Noise())/round)*(k==round ? 0 : .7f+.5f*Noise());
                var across=new Vector2(p.x,p.y*wide)*plate.Size;
                var normal=turn*new Vector3(-2*bend*p.x,1,0).normalized;
                var top=at+turn*new Vector3(across.x,bend*p.x*p.x*plate.Size,across.y);
                float eighths=8000*plate.Thick*(k==round ? 1 : .4f);
                Color32 make=new Color(soot,.94f*soot,.88f*soot);
                make.a=(byte)Mathf.RoundToInt(eighths);
                rimPoints[round+k]=new RimVertex { At=top, Normal=normal, Make=make, Hole=hole };
                rimPoints[k<round ? k : 2*round+1]=new RimVertex { At=top-normal*plate.Thick, Normal=-normal, Make=make, Hole=hole };
            }
        }

        // A cover keeps its four corners. The pressure under it has bowed it upwards, and the ground has bent up the corner it
        // came down on. Crater.shader paints it by the place on it, and burns it once it has been thrown.
        void Cover(Vector3 at,Quaternion turn,bool thrown,bool over)
        {
            const int round=6;
            float bow=thrown ? .05f+.06f*Noise() : 0, fold=thrown ? .08f+.14f*Noise() : 0;
            int struck=(int)(4*Noise());
            var hole=new Vector3(at.x,at.z,(thrown ? 1 : 0)+.1f+.8f*Noise());
            for (int k=0;k<=round;k++)
            {
                var p=k==round ? default : new Vector2(k<3 ? 1 : -1,k<3 ? k-1 : 4-k);
                float bent=k==(struck<2 ? 2*struck : 2*struck-1) ? over ? -fold : fold : 0;
                // It lies on its corners, or turned over on its middle.
                float high=bow*(1-.6f*p.x*p.x-.4f*p.y*p.y)-(over ? bow : 0)+bent;
                var normal=turn*new Vector3((1.2f*bow-2*bent)*p.x,1,(.8f*bow-2*bent)*p.y).normalized;
                var middle=at+turn*new Vector3(p.x*CoverHalf.x,high,p.y*CoverHalf.y);
                var make=new Color32((byte)(127.5f+127.5f*p.x),(byte)(127.5f+127.5f*p.y),0,(byte)(8000*CoverThick));
                rimPoints[round+k]=new RimVertex { At=middle+.5f*CoverDeep*normal, Normal=normal, Make=make, Hole=hole };
                make.b=255;
                rimPoints[k<round ? k : 2*round+1]=new RimVertex { At=middle-.5f*CoverDeep*normal, Normal=-normal, Make=make, Hole=hole };
            }
        }

        // The lower corners, the upper ones and the middle above. A plate is closed below as well, over the middle there.
        static readonly ushort[] lumpFaces=PieceFaces(false);
        static ushort[] PieceFaces(bool closed)
        {
            const int round=6;
            var faces=new List<ushort>();
            for (int k=0;k<round;k++)
            {
                int next=(k+1)%round;
                foreach (int corner in new[] { k,round+k,next, next,round+k,round+next, round+k,2*round,round+next }) faces.Add((ushort)corner);
                if (closed) foreach (int corner in new[] { 2*round+1,k,next }) faces.Add((ushort)corner);
            }
            return faces.ToArray();
        }

        // Rounded and half sunk in, with one side or more broken off flat.
        void Lump(Vector3 at,float size,int breaks,Color32 make)
        {
            const int round=6;
            System.Span<Vector3> broken=stackalloc Vector3[breaks];
            for (int k=0;k<breaks;k++)
            {
                var side=Way(2*Mathf.PI*Noise());
                broken[k]=new Vector3(side.x,.15f+.7f*Noise(),side.y).normalized;
            }
            var turn=Way(2*Mathf.PI*Noise());
            float wide=.65f+.35f*Noise(), tall=.3f+.35f*Noise();
            int first=rimPoint;
            // Round the foot, round the shoulder, and the top.
            for (int k=0;k<=2*round;k++)
            {
                bool foot=k<round;
                var way=Way(2*Mathf.PI*(foot ? k : k+.5f)/round)*(k==2*round ? 0 : (foot ? 1 : .78f)*(.78f+.44f*Noise()));
                var p=new Vector3(way.x,foot ? -.3f : tall*(.75f+.5f*Noise()),way.y*wide);
                var normal=new Vector3(p.x,foot ? .3f : 1,p.z);
                for (int j=0;j<breaks;j++)
                {
                    float over=Vector3.Dot(p,broken[j])-.45f;
                    if (over<=0) continue;
                    p-=over*broken[j];
                    normal=broken[j];
                }
                rimPoints[rimPoint++]=new RimVertex { At=at+Turned(p)*size, Normal=Turned(normal.normalized), Make=make, Hole=new Vector3(at.x,at.z,0) };
            }
            foreach (int corner in lumpFaces) rimFaces[rimFace++]=(ushort)(first+corner);

            Vector3 Turned(Vector3 v) => new(v.x*turn.x-v.z*turn.y,v.y,v.x*turn.y+v.z*turn.x);
        }

        // A length of board, beam, bar or torn sheet: straight, no wider than a beam, broken off askew at both ends and a
        // little bent in the middle. It has the corners of a lump, so both share their faces.
        void Strip(Vector3 at,float half,Color32 make)
        {
            const float broadest=.09f;
            var along=Way(2*Mathf.PI*Noise());
            float wide=Mathf.Min(broadest,half*(.18f+.12f*Noise())), thick=wide*(.35f+.4f*Noise()), bend=.12f*half*(Noise()-.5f);
            float one=1-.5f*wide/half*Noise(), other=1-.5f*wide/half*Noise();
            for (int k=0;k<13;k++)
            {
                bool foot=k<6, top=k==12;
                int corner=k%6;
                float side=top ? 0 : corner is 1 or 2 or 3 ? 1 : -1, end=top || corner is 2 or 5 ? 0 : corner<2 ? 1 : -1;
                var p=new Vector3(end*half*(side>0 ? one : other),foot ? -.3f*thick : thick,side*wide+(end==0 ? bend : 0));
                var normal=new Vector3(foot ? end : 0,foot ? .2f : 1,foot ? side : .2f*side).normalized;
                rimPoints[rimPoint++]=new RimVertex { At=at+Turned(p), Normal=Turned(normal), Make=make, Hole=new Vector3(at.x,at.z,0) };
            }

            Vector3 Turned(Vector3 v) => new(v.x*along.x-v.z*along.y,v.y,v.x*along.y+v.z*along.x);
        }

        void Side(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 outward,Vector3 from,Color32 make) =>
            Face(stackalloc[] { a,b,c,d },outward,from,make);

        // One flat side with its own corners, wound to be seen from outside. From and make are as Crater.shader has them.
        void Face(System.ReadOnlySpan<Vector3> corners,Vector3 outward,Vector3 from,Color32 make)
        {
            var normal=Vector3.Cross(corners[1]-corners[0],corners[2]-corners[0]).normalized;
            bool turned=Vector3.Dot(normal,outward)<0;
            int first=rimPoint;
            foreach (var at in corners)
                rimPoints[rimPoint++]=new RimVertex { At=at, Normal=turned ? -normal : normal, Make=make, Hole=from };
            for (int k=1;k<corners.Length-1;k++)
            {
                rimFaces[rimFace++]=(ushort)first;
                rimFaces[rimFace++]=(ushort)(first+(turned ? k+1 : k));
                rimFaces[rimFace++]=(ushort)(first+(turned ? k : k+1));
            }
        }

        static Vector2 Way(float angle) => new(Mathf.Cos(angle),Mathf.Sin(angle));
        float Level(Vector2 at) => map.DugHeight(at,true);

        // How far from the middle the ground is dug this deep, going in from outside or from so far out.
        float Edge(CraterBed.Hole hole,float angle,float weight=.36f,float from=float.PositiveInfinity)
        {
            var way=Way(angle);
            float far=Mathf.Min(from,1.05f*hole.Radius), least=.53f*hole.Radius;
            while (far>least && map.GroundWeight(hole.At+way*far)<=weight) far-=.04f*hole.Radius;
            return Mathf.Max(far,least);
        }

        // Nothing stays on the steep side of a neighbouring hole, in a trench or inside a house.
        bool Settles(Vector2 at,bool inHole) => map.Size.Inside(at) && (inHole || map.GroundWeight(at)<.8f) &&
            !map.Bridge(at) && map.StructureAt(at,.25f)==null;

        void DisposeCraters()
        {
            foreach (var rim in rims) if (rim!=null) spareRims.Push(rim);
            foreach (var patch in burnt) spareRims.Push(patch.Rim);
            foreach (var rim in spareRims) Object.Destroy(rim.Mesh);
            clods.Dispose();
            scraps.Dispose();
            wreckage.Dispose();
            foreach (var material in rimMaterials) Object.Destroy(material);
        }
    }
}
