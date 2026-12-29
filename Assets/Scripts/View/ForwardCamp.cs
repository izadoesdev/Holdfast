using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Local metres from the rear and right edges of the headquarters apron.
        static readonly (string model,float x,float z,float yaw)[] BriefingKit =
        {
            ("Briefing",-2.51f,2.55f,0), ("MapTable",-2.43f,2.45f,0), ("Lamp",-5.45f,2.47f,0),
        };
        static readonly (string model,float x,float z,float yaw)[] SideKit =
        {
            ("Sacks",.64f,-3.18f,91), ("Crate",.6f,-1.8f,84), ("Crate",.68f,-1.06f,103),
            ("Crate",.55f,.61f,91), ("Crate",.52f,-.17f,84), ("Crate",.99f,.58f,98),
            ("Jerrycan",.68f,2.45f,96), ("Jerrycan",.68f,2.22f,88), ("Jerrycan",.68f,1.98f,90),
            ("Jerrycan",.69f,1.76f,90), ("Jerrycan",.68f,1.51f,85), ("Jerrycan",.62f,1.26f,99),
        };

        // Inside the HQ footprint, between the mast, the tent and the front bags.
        static readonly (string model,float x,float z,float yaw)[] Quartermaster =
        {
            ("Drums",4.5f,.73f,-3), ("Pallet",4.66f,-1.01f,-2), ("Spares",4.29f,-2.62f,6)
        };

        static readonly (string model,float x,float z,float yaw)[] LooseStores =
        {
            // Join the cables on the outside edge of each three metre length of duckboard.
            ("Power",-4.75f,18.67f,0), ("Boards",-3.798f,7.904f,2.6f), ("Boards",-3.839f,10.982f,-4.1f),
            ("Boards",-3.885f,13.898f,2.3f), ("Boards",-3.858f,16.941f,-1.3f), ("Refuse",-.49f,16.86f,8),
            ("Drums",18.51f,-7.32f,-8), ("Spares",18.96f,-5.77f,7), ("Spares",17.04f,-7.36f,0),
            ("Cells",-3.75f,27.1f,0), ("Cells",-.57f,27.1f,0), ("Cells",2.61f,27.1f,0),
            ("Cells",-4.81f,24.98f,90), ("Cells",-4.81f,21.8f,90),
            ("Cells",24.33f,-8.41f,0), ("Cells",27.51f,-8.41f,0), ("Cells",21.15f,-8.41f,0),
            ("Cells",20.09f,-6.29f,90),
        };

        // Start in the churned earth at the edge of the 34 x 30 m hardstand.
        static readonly (float x,float z,float yaw,float bend)[] Mud =
        {
            (-9,15.7f,-144,-1.8f), (9,16,205,1.8f), (17.8f,-3,-58,-1.6f),
            (17.5f,-2.6f,-117,.8f), (-10,-15.8f,21,2), (5,-15.7f,26,1.45f)
        };

        static readonly (string model,float x,float z,float yaw)[][] Camps =
        {
            new (string,float,float,float)[] // Union
            {
                ("Shelter",-1.1f,22.96f,0), ("Shelter",4.6f,22.96f,0), ("Laundry",8.04f,23,90),
                ("Pallet",1.68f,18.05f,0), ("Cells",5.79f,27.1f,0), ("Cells",8.97f,27.1f,0),
                ("Net",27.35f,-4.15f,0), ("Pallet",25.87f,-5.37f,0), ("Pallet",28.79f,-5.37f,0),
                ("Pallet",25.87f,-2.98f,0), ("Pallet",28.79f,-2.98f,0), ("Fuel",22.45f,-5.37f,0),
                ("Sacks",22.56f,-2.52f,0),
            },
            new (string,float,float,float)[] // Frontier
            {
                ("Shelter",-.59f,22.93f,-5), ("Kitchen",5.24f,21.92f,13), ("Logs",5.1f,25.4f,4),
                ("Laundry",7.9f,22.1f,84), ("Cells",5.79f,27.1f,0), ("Ammo",2.58f,17.95f,-5),
                ("Net",27.33f,-4.04f,-6), ("Ammo",26.15f,-4.89f,-3), ("Ammo",28.65f,-4.8f,-10),
                ("Ammo",26.57f,-2.75f,9), ("Logs",27.77f,-7.03f,1), ("Fuel",22.45f,-5.03f,4),
            },
            new (string,float,float,float)[] // Free Towns
            {
                ("Awning",.13f,23.35f,-8), ("Tea",.85f,22.73f,-10), ("Saloon",5.93f,23.47f,17),
                ("Laundry",1.7f,26.14f,5), ("Hearth",3.49f,19.94f,17), ("Tea",-.24f,19.36f,8),
                ("Tarp",27.85f,-4.28f,8), ("PanelVan",22.64f,-5.07f,8), ("Crate",26.75f,-3.2f,21),
            },
            new (string,float,float,float)[] // China
            {
                ("Section",-1.82f,23.5f,0), ("Section",2.66f,23.5f,0), ("Section",7.14f,23.5f,0),
                ("Laundry",4.9f,19.78f,0), ("Cells",5.79f,27.1f,0), ("Cells",8.97f,27.1f,0),
                ("Net",27.28f,-4.15f,0), ("Pallet",25.90f,-5.33f,0), ("Pallet",28.66f,-5.33f,0),
                ("Ammo",25.90f,-2.94f,0), ("Ammo",28.66f,-2.94f,0), ("Fuel",22.45f,-5.37f,0),
            }
        };

        sealed class CampItem
        {
            internal Matrix4x4 Pose;
            internal Vector2 At, Axis, Half;
            internal Bounds Bounds;
            internal int Removed, Preview=-1;
        }

        sealed class CampBatch
        {
            internal Mesh Near, Far;
            internal Material Paint;
            internal readonly List<CampItem> Items=new();
            internal Bounds Bounds;
        }

        sealed class CampYard
        {
            internal Vector2 Center;
            internal Bounds Bounds;
            internal bool Shown, Held;
            internal readonly Dictionary<string,CampBatch> Groups=new();
            internal readonly List<(Vector2 start,Vector2 end)> Ruts=new();
        }

        readonly CampYard[] yards=new CampYard[4];
        bool drawYards;
        Matrix4x4[] campPoses;
        int CampViewer => 1<<MatchRules.IndexOf(game.Viewer);

        // Prepare one yard per existing landscape slice. Only the small loose kit is new.
        void PitchYard(int index,GameObject prefab)
        {
            var force=game.Armies[index];
            var map=game.Map;
            var yard=yards[index]=new CampYard { Center=force.Yard };
            int xSign=force.Yard.x<map.Size.Center.x ? 1 : -1;
            int zSign=force.Yard.y<map.Size.Center.y ? 1 : -1;
            bool flank=xSign!=zSign;
            var meshes=new Dictionary<string,Mesh>();
            foreach (var part in prefab.GetComponentsInChildren<MeshFilter>()) meshes.Add(part.name,part.sharedMesh);
            wallKit??=new WallKit();

            CampBatch Load(string name)
            {
                if (name=="Cells")
                {
                    int cage=(int)WallLayout.Part.Cage;
                    return new CampBatch { Near=wallKit.Near[cage], Far=wallKit.Far[cage], Paint=wallKit.Paint };
                }
                if (name is "Saloon" or "PanelVan" or "Jerrycan" or "Crate")
                {
                    var kind=name is "Saloon" or "PanelVan" ? new Landscape.Kind("Landmark",name) : new Landscape.Kind(name);
                    return new CampBatch { Near=kind.Mesh, Far=kind.Far, Paint=kind.Material };
                }
                return new CampBatch { Near=meshes["Bivouac_"+name], Far=meshes["Bivouac_"+name+"_LOD1"], Paint=WorksPaint };
            }

            var home=force.Sites[0];
            void Place((string model,float x,float z,float yaw)[] row,Vector2? edge=null)
            {
                foreach (var (model,x,z,yaw) in row)
                {
                    // Keep the northern road and the opening excavator bay clear on both flanks.
                    if (flank && model=="Boards" && z<12) continue;
                    float shift=flank && z>6 ? (model=="Power" ? 8.5f : 7) : 0;
                    var point=edge.HasValue ? Footprint.ToWorld(edge.Value+new Vector2(x,z),home.Position,home.Yaw) :
                        force.Yard+new Vector2(xSign*(x+shift),zSign*z);
                    var turn=Quaternion.Euler(0,edge.HasValue ? home.Yaw+yaw : (zSign<0 ? 180 : 0)+zSign*xSign*yaw,0);
                    if (!yard.Groups.TryGetValue(model,out var group))
                        yard.Groups.Add(model,group=Load(model));
                    var bounds=group.Near.bounds;
                    var axis=(turn*Vector3.right).Ground();
                    int cells=model=="Cells" ? 1 : 0;
                    for (int k=-cells;k<=cells;k++)
                    {
                        var p=point+axis*(k*Battlefield.BarrierCell);
                        var pose=Matrix4x4.TRS(p.World(map.RootHeight(p)),turn,Vector3.one);
                        var center=pose.MultiplyPoint3x4(bounds.center);
                        var box=new Bounds(center,Vector3.one*(2*bounds.extents.magnitude+2));
                        group.Items.Add(new CampItem {
                            Pose=pose, At=center.Ground(), Axis=axis, Half=bounds.extents.Ground(), Bounds=box
                        });
                        if (group.Items.Count==1) group.Bounds=box;
                        else group.Bounds.Encapsulate(box);
                    }
                }
            }

            Place(Quartermaster,Vector2.zero);
            Place(BriefingKit,Vector2.up*home.Plan.Edge(0));
            Place(SideKit,Vector2.right*home.Plan.Edge(1));
            Place(LooseStores);
            Place(Camps[(int)force.Faction]);
            yard.Bounds=new Bounds(force.Yard.World(map.RootHeight(force.Yard)),Vector3.zero);
            foreach (var group in yard.Groups.Values)
            {
                yard.Bounds.Encapsulate(group.Bounds);
                Debug.Assert(group.Paint.enableInstancing && group.Near);
                if (campPoses==null || group.Items.Count>campPoses.Length) campPoses=new Matrix4x4[group.Items.Count];
            }
            foreach (var (x,z,yaw,bend) in Mud)
            {
                var start=force.Yard+new Vector2(x*xSign,z*zSign);
                var dir=Footprint.ToWorld(Vector2.up,Vector2.zero,yaw);
                var along=new Vector2(dir.x*xSign,dir.y*zSign);
                var mesh=effects.YardTracks(start,along,bend*xSign*zSign,out var end);
                yard.Ruts.Add((start,end));
                var group=new CampBatch { Near=mesh, Paint=effects.Paint, Bounds=mesh.bounds };
                group.Items.Add(new CampItem { At=mesh.bounds.center.Ground(), Axis=along, Half=new Vector2(5,1.4f+Mathf.Abs(bend)*.5f), Bounds=mesh.bounds });
                yard.Groups.Add(mesh.name+yard.Groups.Count,group);
            }
        }

        // Audio follows the same local item that remains in view after a blast or a truck passage. Nobody works in a camp that is being taken.
        internal bool CampPoint(string model,out Vector2 point)
        {
            var yard=yards[MatchRules.IndexOf(game.Viewer)];
            if (yard is { Shown:true, Held:true } && yard.Groups.TryGetValue(model,out var group))
                foreach (var item in group.Items)
                    if ((item.Removed&CampViewer)==0)
                    {
                        point=item.Pose.MultiplyPoint3x4(Vector3.zero).Ground();
                        return true;
                    }
            point=default;
            return false;
        }

        // Only use reported poses, work and ground. A hidden pass must not erase an enemy's kit.
        void ClearCamp(Vector2 at,Vector2 axis,Vector2 half,bool preview=false,bool shared=false)
        {
            float reach=half.x+half.y+1;
            int viewer=shared ? -1 : CampViewer;
            foreach (var yard in yards)
            {
                if (yard==null || (yard.Center-at).sqrMagnitude>(38+reach)*(38+reach)) continue;
                foreach (var group in yard.Groups.Values)
                    foreach (var item in group.Items)
                    {
                        if ((item.Removed&viewer)==viewer) continue;
                        var delta=at-item.At;
                        float span=reach+item.Half.x+item.Half.y;
                        if (delta.sqrMagnitude>span*span || Routes.Gap(half,axis,item.Half,item.Axis,delta)>.05f) continue;
                        if (preview) item.Preview=wearPass;
                        else item.Removed|=viewer;
                    }
            }
        }

        void CampGround(Vector2 a,Vector2 b,float radius) => ClearCampLine(a,b,radius,shared:a!=b);

        void ClearCampLine(Vector2 a,Vector2 b,float radius,bool preview=false,bool shared=false)
        {
            var strip=new Routes.Strip(a,b,radius,radius);
            ClearCamp(strip.Center,strip.Axis,strip.Half,preview,shared);
        }

        void CampWork(Blueprint plan,Vector2 at,float yaw,List<Vector2> path=null,bool preview=false,bool shared=false)
        {
            if (plan.Line && path is { Count:>1 })
            {
                float width=plan.Type==Works.Trench ? Landscape.CutReach : plan.Width*.5f;
                for (int i=1;i<path.Count;i++) ClearCampLine(path[i-1],path[i],width,preview,shared);
                return;
            }
            var axis=Footprint.ToWorld(Vector2.right,Vector2.zero,yaw);
            ClearCamp(at,axis,new Vector2(plan.Width,plan.Line ? plan.Width : plan.Depth)*.5f+Vector2.one*.35f,preview,shared);
        }

        void DrawYards(Camera camera)
        {
            int viewer=CampViewer;
            foreach (var yard in yards)
            {
                if (yard==null || !yard.Shown || !GeometryUtility.TestPlanesAABB(wallPlanes,yard.Bounds)) continue;
                foreach (var (name,group) in yard.Groups)
                {
                    if (!GeometryUtility.TestPlanesAABB(wallPlanes,group.Bounds)) continue;
                    bool close=levels.RadiusAt(group.Bounds.center)<(name=="Cells" ? 12 : PersonSize);
                    var mesh=close ? group.Near : group.Far;
                    if (!mesh) continue;
                    int count=0;
                    foreach (var item in group.Items)
                        if ((item.Removed&viewer)==0 && item.Preview!=wearPass &&
                            (!close || group.Items.Count==1 || GeometryUtility.TestPlanesAABB(wallPlanes,item.Bounds)))
                            campPoses[count++]=item.Pose;
                    if (count==0) continue;
                    if (group.Paint==effects.Paint)
                    {
                        Graphics.RenderMesh(new RenderParams(effects.Paint) { camera=camera, worldBounds=group.Bounds },mesh,0,Matrix4x4.identity);
                        continue;
                    }
                    var draw=new RenderParams(group.Paint) {
                        camera=camera, worldBounds=group.Bounds, receiveShadows=true,
                        shadowCastingMode=ShadowCastingMode.On, rendererShaderUserValue=Scenery
                    };
                    Landscape.DrawInstances(draw,mesh,campPoses,count);
                    if (name!="Cells") continue;
                    draw.matProps=barrierEarth;
                    Landscape.DrawInstances(draw,(close ? wallKit.Near : wallKit.Far)[(int)WallLayout.Part.Fill],campPoses,count);
                }
            }
        }

        GroundWear wear;
        Texture gravel;
        RenderTexture wornGround;
        Mesh walks,approaches;
        int districtDoors, paintedDoors;
        readonly HashSet<Site> paintedSites=new();

        IEnumerable<object> LayWalks()
        {
            while (districtDoors<game.Structures.Count && game.Structures[districtDoors].BuiltBy==0) districtDoors++;
            wear=new GroundWear(game.Map.Size);
            foreach (var step in wear.Survey(game.Map)) yield return step;
            walks=new Mesh { name="Steps to the street", indexFormat=IndexFormat.UInt32 };
            approaches=new Mesh { name="Camp approaches", indexFormat=IndexFormat.UInt32 };
            Brush(walks);
            walks.UploadMeshData(true);
            gravel=land.StreetSurface.GetTexture("_Cover");
            land.StreetSurface.SetTexture("_WheelScan",Resources.Load<Texture2D>("Field/Tracks"));
            // Resolve both tyres independently even on a one-texel-per-metre survey.
            int unit=gravel.width < 1.5f*(game.Map.Size.Width+2*Battlefield.Border) ? 2 : 1;
            wornGround=new RenderTexture(gravel.width*unit,gravel.height*unit,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear) {
                name="Gravel and wear", useMipMap=true, autoGenerateMips=false,
                filterMode=gravel.filterMode, wrapMode=gravel.wrapMode, anisoLevel=gravel.anisoLevel
            };
            PaintWalks();
        }

        // On a change of observer, do not show the last player's buildings in the sand.
        void PaintWalks()
        {
            if (!wornGround) return;
            bool EntranceShown(Site site) => (site.Host==null || site.Plan.Ring) && ShowsSite(site);
            int count=0;
            bool change=!wornGround.IsCreated() || paintedDoors!=game.Structures.Count;
            for (int i=0;i<game.Armies.Count;i++)
            foreach (var site in game.Armies[i].Sites)
                if (EntranceShown(site))
                {
                    count++;
                    change|=!paintedSites.Contains(site);
                }
            if (!change && count==paintedSites.Count) return;
            paintedSites.Clear();
            // New gun positions are public scenery. Rings follow their site report.
            paintedDoors=game.Structures.Count;
            for (int i=districtDoors;i<paintedDoors;i++)
                if (game.Structures[i] is { Ring:false } post) wear.Door(post);
            for (int i=0;i<game.Armies.Count;i++)
            {
                var force=game.Armies[i];
                foreach (var site in force.Sites)
                {
                    if (!EntranceShown(site)) continue;
                    paintedSites.Add(site);
                    if (site.Host!=null) { wear.Door(site.Host); continue; }
                    var entrance=wear.Entrance(site);
                    if (!site.MainYard) continue;
                    wear.Delivery(force.Inbound,entrance);
                    foreach (var (start,end) in yards[i].Ruts) wear.Lane(start,end,true);
                    // Use the actual feet of the awnings and stores, including the mirrored camps.
                    foreach (var (model,group) in yards[i].Groups)
                    {
                        bool trucks=model is "Net" or "Fuel" or "Tarp" or "PanelVan";
                        if (!trucks && model is not ("Shelter" or "Kitchen" or "Awning" or "Power" or "Briefing")) continue;
                        foreach (var item in group.Items)
                            wear.Camp(site,entrance,item.At,item.Half.magnitude,trucks);
                    }
                }
            }
            Brush(approaches);
            var surface=land.StreetSurface;
            int pass=surface.FindPass("Footing");
            using var commands=new CommandBuffer { name="Settle tracks into the gravel survey" };
            commands.Blit(gravel,wornGround);
            commands.SetRenderTarget(wornGround);
            if (walks.vertexCount!=0) commands.DrawMesh(walks,Matrix4x4.identity,surface,0,pass);
            if (approaches.vertexCount!=0) commands.DrawMesh(approaches,Matrix4x4.identity,surface,0,pass);
            commands.GenerateMips(wornGround);
            Graphics.ExecuteCommandBuffer(commands);
            surface.SetTexture("_Cover",wornGround);
        }

        // One quad per stroke. Round the ends and feather the edges in the loading pass.
        void Brush(Mesh mesh)
        {
            var size=game.Map.Size;
            float scale=2f/(size.Width+2*Battlefield.Border);
            var vertices=new List<Vector3>(4*wear.Marks.Count);
            var brush=new List<Vector3>(vertices.Capacity);
            var weights=new List<Vector3>(vertices.Capacity);
            var indices=new List<int>(6*wear.Marks.Count);
            foreach (var (a,b,radius,weight) in wear.Marks)
            {
                var axis=b==a ? Vector2.right : (b-a).normalized;
                var side=Vector2.Perpendicular(axis);
                float run=Vector2.Distance(a,b)*.5f/radius;
                int i=vertices.Count;
                Corner(a,-1,-1); Corner(b,1,-1); Corner(b,1,1); Corner(a,-1,1);
                indices.Add(i); indices.Add(i+1); indices.Add(i+2);
                indices.Add(i); indices.Add(i+2); indices.Add(i+3);
                void Corner(Vector2 end,float x,float y)
                {
                    var clip=(end-size.Center+radius*(x*axis+y*side))*scale;
                    vertices.Add(new Vector3(clip.x,clip.y,radius));
                    brush.Add(new Vector3(x*(run+1),y,run));
                    weights.Add(weight);
                }
            }
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,brush);
            mesh.SetUVs(1,weights);
            mesh.SetTriangles(indices,0);
            wear.Marks.Clear();
        }

        void DisposeYards()
        {
            if (wornGround) Object.Destroy(wornGround);
            if (walks) Object.Destroy(walks);
            if (approaches) Object.Destroy(approaches);
            foreach (var yard in yards)
                if (yard!=null)
                    foreach (var group in yard.Groups.Values)
                        if (group.Paint==effects.Paint) Object.Destroy(group.Near);
        }
    }

    public sealed partial class FieldEffects
    {
        // Use the Orders track material and quad layout. These marks outlast the moving wheel ring.
        internal Mesh YardTracks(Vector2 start,Vector2 along,float bend,out Vector2 end)
        {
            var across=new Vector2(along.y,-along.x);
            var points=new List<Vector3>(1260);
            var colors=new List<Color32>(1260);
            Vector3 Corner(float x,float z)
            {
                var at=start+along*z+across*(x+bend*z*z/81);
                return at.World(map.GroundHeight(at)+.016f);
            }
            end=Corner(0,9).Ground();
            void Stamp(float x,float z,float width,float length,float skew,float load)
            {
                points.Add(Corner(x,z));
                points.Add(Corner(x+width,z+skew));
                points.Add(Corner(x+width,z+skew+length));
                points.Add(Corner(x,z+length));
                for (int i=0;i<4;i++) colors.Add(new Color32(12,9,6,(byte)load));
            }
            for (int j=0;j<45;j++)
            {
                float z=j*.2f;
                float strength=Mathf.Min(1,(j+1)*.2f)*Mathf.Pow(1-z/9,.69f);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    float x=sign*.97f;
                    float load=strength*(.67f+.31f*Mathf.Sin(731*j+sign));
                    Stamp(x-.154f,z,.308f,.2f,0,63*load);
                    Stamp(x,z+.035f,.205f,.1f,-.081f,108*load);
                    Stamp(x,z+.035f,-.205f,.1f,-.081f,108*load);
                    if (j%3==1) Stamp(x+.21f*sign,z,.068f*sign,.071f,-.03f,89*load);
                }
                if (j%3==0) Stamp((j%2==0 ? .106f : -.106f)+.15f*Mathf.Sin(j*.12f)-.066f,z,.132f,.264f,0,96*strength);
            }
            var mesh=new Mesh { name="Camp tracks" };
            mesh.SetVertices(points);
            mesh.SetColors(colors);
            QuadIndices(mesh,points.Count);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
