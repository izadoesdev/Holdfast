using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // What hits leave on a nest, a bunker, an outpost (Structure.WallHit.Emplacement) or a camp (Site.Hits): torn sacks,
        // the sand out of them and whole bags knocked off, all the walls' own pieces, so they are drawn as the walls are.
        // From a roof there are rags, sheets or splinters.
        internal sealed class Scars
        {
            // Where a loose piece comes to lie at a point of the work, below a height, how it lies there and on what.
            internal delegate (Vector3 at,Vector3 normal,CoverMaterial stuff) Lie(Vector2 local,float below=float.PositiveInfinity);

            internal readonly List<(WallLayout.Part part,Matrix4x4 pose)> Pieces=new();
            internal Bounds Box;
            Transform body;
            Blockwork kit;
            MeshRenderer rags;
            Mesh cloths;

            internal bool Any => Pieces.Count>0 || rags && rags.enabled;

            internal void Begin(Transform on,Blockwork with)
            {
                (body,kit)=(on,with);
                Pieces.Clear();
                Box=new Bounds(on.position,Vector3.one);
                kit.Start();
            }

            internal void End()
            {
                if (!rags)
                {
                    if (kit.Points.Count==0) return;
                    rags=AttachMesh(body,cloths=new Mesh { name="Rags" },WorksPaint);
                    rags.SetShaderUserValue(Scenery);
                }
                Bake(kit,cloths.name,cloths);
                rags.enabled=kit.Points.Count>0;
            }

            // As black as what they came off, but no hole goes through them.
            internal void Blacken(uint soot)
            {
                if (rags) rags.SetShaderUserValue(Scenery|soot&~Tears);
            }

            internal void Dispose()
            {
                if (rags) Object.Destroy(rags.gameObject);
                if (cloths) Object.Destroy(cloths);
                rags=null;
            }

            // `lip` is how far from the hit the sand starts to run, and `bed` where a loose piece comes to lie and the slope there.
            internal void Burst(in Structure.WallHit hit,uint seed,float lip,Lie bed)
            {
                const float Pace=.62f; // How far apart a sack lies from the next.
                var middle=hit.Point.Ground();
                var outward=middle.sqrMagnitude>.01f ? middle.normalized : Vector2.up;
                float wide=Pace*Mathf.Pow(hit.Wear/RoofHole.Least,1/3f);
                // Pieces already there stay where they lie as the damage grows.
                int torn=2+Mathf.RoundToInt(8*hit.Wear), runs=1+Mathf.RoundToInt(4*hit.Wear), bags=Mathf.RoundToInt(9*hit.Wear);
                for (uint j=0;j<torn;j++)
                {
                    int look=(int)(4*Roll(j,0));
                    float turn=2*Mathf.PI*Roll(j,1), far=wide*Mathf.Sqrt(Roll(j,2));
                    var pose=Lay(middle+far*new Vector2(Mathf.Cos(turn),Mathf.Sin(turn)),.06f,360*Roll(j,3),Vector3.one);
                    Pieces.Add((WallLayout.Part.BagBurst0+look,pose));
                    Pieces.Add((WallLayout.Part.BagFill0+look,pose));
                }
                // Sand runs away from the hit. Off a wall it lies along the foot.
                for (uint j=20;j<20+runs;j++)
                {
                    float aside=(j-20-.5f*(runs-1))*34+16*(Roll(j,1)-.5f), size=.5f+.3f*Roll(j,2);
                    var way=(Vector2)(Quaternion.Euler(0,0,aside)*outward);
                    Pieces.Add((WallLayout.Part.SandRun0+(int)(2*Roll(j,3)),Lay(middle+way*lip,0,0,new Vector3(size,size,size),way)));
                }
                for (uint j=40;j<40+bags;j++)
                {
                    var way=(Vector2)(Quaternion.Euler(0,0,110*(Roll(j,1)-.5f))*outward);
                    var at=middle+way*(.55f+.8f*Roll(j,2));
                    Pieces.Add((WallLayout.Part.Bag0+(int)(WallLayout.Bags*Roll(j,3)),
                        Lay(at,.5f*WallLayout.BagThickness-.02f,360*Roll(j,4),Vector3.one,tilt:14*(Roll(j,5)-.5f))));
                }

                float Roll(uint piece,uint salt) => WallLayout.Roll(seed*977+piece,salt);

                Matrix4x4 Lay(Vector2 local,float lift,float yaw,Vector3 size,Vector2 along=default,float tilt=0)
                {
                    var (at,normal,_)=bed(local);
                    var front=along==default ? Vector3.forward : (bed(local+along).at-at).Ground().World(0);
                    var turn=Quaternion.LookRotation(Vector3.ProjectOnPlane(front,normal),normal)*Quaternion.Euler(tilt,yaw,0);
                    var place=at+normal*lift;
                    Box.Encapsulate(place);
                    return Matrix4x4.TRS(place,turn,size);
                }
            }

            // Rags of canvas hang into the hole and lie around, or bent sheets and splinters do. `high` is how high above the
            // sea the hit was.
            internal void Shred(in Structure.WallHit hit,float high,uint seed,CoverMaterial stuff,bool white,Lie bed)
            {
                bool cloth=stuff==CoverMaterial.Fabric;
                var tile=cloth ? white ? Tile.Cream : Tile.Canvas : stuff==CoverMaterial.Metal ? Tile.Roof : Tile.Plank;
                float grown=Mathf.Pow(hit.Wear/RoofHole.Least,1/3f), hole=.5f*RoofHole.Wide*grown;
                var middle=hit.Point.Ground();
                // Strips between the rips still hang from the edge.
                const int Strips=9;
                for (uint j=0;cloth && grown>=1 && j<Strips;j++)
                {
                    float turn=2*Mathf.PI*(j+.7f*Roll(j,0))/Strips;
                    var way=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn));
                    var edge=bed(middle+way*(hole*(.95f+.2f*Roll(j,1))));
                    var inner=bed(middle+way*(.6f*hole));
                    if (edge.stuff!=CoverMaterial.Fabric || Mathf.Abs(edge.at.y-high)>1.2f*hole+.3f) continue;
                    var inward=inner.stuff==CoverMaterial.Fabric && Mathf.Abs(inner.at.y-edge.at.y)<hole ? inner.at-edge.at :
                        Vector3.ProjectOnPlane(body.rotation*(-way).World(0),edge.normal);
                    Strip(edge.at+.015f*edge.normal,inward.normalized,edge.normal,.17f+.17f*Roll(j,2),hole*(.45f+.5f*Roll(j,3)),40+50*Roll(j,4));
                }
                // The rest was thrown about.
                int scraps=5+Mathf.RoundToInt(24*Mathf.Min(hit.Wear,.6f));
                for (uint j=20;j<20+scraps;j++)
                {
                    float turn=2*Mathf.PI*Roll(j,0), far=hole*(1.2f+3*Roll(j,1));
                    var (at,normal,_)=bed(middle+far*new Vector2(Mathf.Cos(turn),Mathf.Sin(turn)));
                    var lie=Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward,normal),normal)*Quaternion.Euler(0,360*Roll(j,2),0);
                    float wide=.22f+.3f*Roll(j,3), size=.16f+.34f*Roll(j,4);
                    if (tile==Tile.Plank)
                    {
                        kit.Block(0,tile,Inside(at+.03f*normal),new Vector3(.05f+.06f*Roll(j,5),.025f,1.6f*size),Quaternion.Inverse(body.rotation)*lie);
                        continue;
                    }
                    // Creased once. A sheet keeps more of a bend than canvas.
                    float lift=(cloth ? .12f : .3f)*size;
                    Vector3 x=lie*Vector3.right*(.5f*wide), z=lie*Vector3.forward*(.5f*size), up=normal*.015f, crease=at+normal*(lift+.015f);
                    Patch(at-z-x+up,at-z+x+up,crease+x*.9f,crease-x*1.1f,0,.5f);
                    Patch(crease-x*1.1f,crease+x*.9f,at+z+x*1.05f+up,at+z-x*.8f+up,.5f,1);
                }

                float Roll(uint piece,uint salt) => WallLayout.Roll(seed*977+piece,salt);

                // From the edge of the hole inwards, and more and more down.
                void Strip(Vector3 root,Vector3 inward,Vector3 normal,float wide,float length,float droop)
                {
                    const int Folds=3;
                    var aside=Vector3.Cross(normal,inward).normalized*(.5f*wide);
                    var (a,b)=(root-aside,root+aside);
                    for (int k=1;k<=Folds;k++)
                    {
                        root+=Vector3.RotateTowards(inward,Vector3.down,Mathf.Deg2Rad*droop*k/Folds,0)*(length/Folds);
                        aside*=.86f;
                        var (c,d)=(root+aside,root-aside);
                        Patch(a,b,c,d,(k-1f)/Folds,(float)k/Folds);
                        (a,b)=(d,c);
                    }
                }

                // Both sides of a piece of cloth, from one share of the weave to another.
                void Patch(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float from,float to)
                {
                    (a,b,c,d)=(Inside(a),Inside(b),Inside(c),Inside(d));
                    var cell=Blockwork.Swatch((int)tile,8,8);
                    float low=Mathf.Lerp(cell.yMin,cell.yMax,from), high=Mathf.Lerp(cell.yMin,cell.yMax,to);
                    Vector2 ua=new(cell.xMin,low), ub=new(cell.xMax,low), uc=new(cell.xMax,high), ud=new(cell.xMin,high);
                    var n=Vector3.Cross(b-a,c-a).normalized;
                    Vector4 along=(b-a).normalized;
                    along.w=1;
                    kit.Quad(a,b,c,d,n,along,ua,ub,uc,ud);
                    kit.Quad(b,a,d,c,-n,along,ub,ua,ud,uc);
                }

                Vector3 Inside(Vector3 p) => body.InverseTransformPoint(p);
            }
        }

        internal sealed partial class Building
        {
            internal readonly Scars Scars=new();
            readonly List<float> burst=new(); // How high above its floor each hit on it went off.
            int seenScars;

            void Scar(FieldView field)
            {
                int now=Data.Collapsed ? -1 : Data.FractureRevision;
                if (seenScars==now) return;
                seenScars=now;
                var roofs=Data.Ring ? SiteCourses.StationRoof(field.kit,field.game.Of(Data.BuiltBy).Faction) : null;
                var struck=new List<Structure> { Data };
                burst.Clear();
                Scars.Begin(Body,field.kit);
                for (int i=0;i<Data.FractureCount && !Data.Collapsed;i++)
                {
                    var hit=Data.Fracture(i);
                    uint seed=(uint)(Data.Id*31+i+1);
                    var (at,_,stuff)=Bed(hit.Point.Ground());
                    bool roofed=stuff is CoverMaterial.Metal or CoverMaterial.Fabric;
                    burst.Add(roofed ? at.y-Data.Foundation : hit.Point.y);
                    if (roofed) Scars.Shred(hit,at.y,seed,stuff,false,Bed);
                    else Scars.Burst(hit,seed,Data.Nest ? .62f : .34f,Bed);
                }
                Scars.End();
                Soot=0;
                field.ShareSoot();
                Blacken();

                // On whatever stops a shell there: the roof over the middle of an outpost, the bags, the earth of the roof or
                // the ground beside it. The rules let a shell through that light roof. It still goes off on it.
                (Vector3,Vector3,CoverMaterial) Bed(Vector2 local,float below=float.PositiveInfinity)
                {
                    const float Soil=.075f; // The earth on a bunker lies that much lower than the box that stops the shells.
                    var map=field.game.Map;
                    var at=Data.ToWorld(local);
                    if (roofs!=null)
                    {
                        var p=Body.InverseTransformPoint(at.World(Body.position.y));
                        foreach (var (box,face,stuff) in roofs)
                        {
                            if (p.x<box.min.x || p.x>box.max.x || p.z<box.min.z || p.z>box.max.z) continue;
                            face.Raycast(new Ray(new Vector3(p.x,9,p.z),Vector3.down),out float fall);
                            return (Body.TransformPoint(p.x,9-fall,p.z),Body.rotation*face.normal,stuff);
                        }
                    }
                    // What comes down over a trench or a deep crater lies on its floor.
                    float ground=map.RootHeight(at), floor=map.CollisionFloor(at);
                    if (floor<ground-.3f) ground=floor;
                    float top=ShotPath.Landing(map,at,Mathf.Min(below,Data.Foundation+3),ground,struck);
                    return top>ground+.2f ? (at.World(top-(Data.Bunker ? Soil : 0)),Vector3.up,CoverMaterial.Sandbag) :
                        (at.World(ground),map.BedNormal(at).normalized,CoverMaterial.None);
                }
            }
        }

        // A few pieces on each position that was hit. They are sooted with it.
        void DrawScars(RenderParams draw)
        {
            foreach (var b in buildings.Live) if (!b.Data.Collapsed) Draw(b.Scars,b.Soot);
            foreach (var look in looks.Values) Draw(look.Scars,look.Soot);

            void Draw(Scars scars,uint soot)
            {
                if (scars.Pieces.Count==0) return;
                var box=scars.Box;
                box.Expand(4);
                if (!GeometryUtility.TestPlanesAABB(wallPlanes,box)) return;
                foreach (var (part,pose) in scars.Pieces) Room((int)part,1)[wallCounts[(int)part]++]=pose;
                draw.worldBounds=box;
                draw.rendererShaderUserValue=Scenery|soot;
                FlushWalls(draw);
            }
        }

        // The marks of what came down on a camp. Its canvas is torn open there (Tears.hlsl), rags of it hang into the hole and
        // lie around, sheets are bent, sacks burst, and all of it is black with soot. The crew that wins the camp back mends that
        // while the claim runs back.
        void DrawHits(Site site,Force f,SiteLook look,Transform body,bool seen)
        {
            if (seen)
            {
                look.Lost=site.Lost;
                if (look.Struck!=site.Struck || look.Hits.Count>site.Hits.Count)
                {
                    look.Struck=site.Struck;
                    look.Hits.Clear();
                    look.Hits.AddRange(site.Hits);
                    look.Hits.Sort(static (a,b) => b.Wear.CompareTo(a.Wear));
                    if (look.Hits.Count>Burns) look.Hits.RemoveRange(Burns,look.Hits.Count-Burns);
                    look.Left=-1;
                }
            }
            const int Steps=20; // As many as the seconds it takes.
            float left=look.Lost ? Mathf.Ceil(Steps*look.Claim)/Steps : 1;
            if (look.Left==left) return;
            look.Left=left;
            if (look.Hits.Count==0 && !look.Scars.Any) return;
            var map=game.Map;
            var shape=map.ServiceCover(site,f.Faction);
            look.Body=body;
            look.Floor=-shape.Local(Vector3.zero).y;
            look.Cloth=Tears|(site.Type==Works.Clinic ? White : 0);
            look.Scars.Begin(body,kit);
            foreach (var hit in look.Hits)
            {
                var mark=hit;
                mark.Wear*=left;
                if (mark.Wear<=0) continue;
                var at=hit.Point.Ground();
                uint seed=(uint)(Mathf.RoundToInt(at.x*20)*7919+Mathf.RoundToInt(at.y*20)*104729);
                var (_,_,stuff)=Under(at,look.Floor+hit.Point.y+.6f);
                if (stuff is CoverMaterial.Sandbag) look.Scars.Burst(mark,seed,.34f,Under);
                else look.Scars.Shred(mark,look.Floor+hit.Point.y,seed,stuff,site.Type==Works.Clinic,Under);
            }
            look.Scars.End();
            ShareSoot();

            // What lies highest at a point of the camp, or the ground beside it.
            (Vector3 at,Vector3 normal,CoverMaterial stuff) Under(Vector2 local,float from=float.PositiveInfinity)
            {
                var p=Footprint.ToWorld(local,site.Position,site.Yaw);
                float ground=map.PhysicalHeight(p), top=Mathf.Max(ground,Mathf.Min(from,shape.Top+.1f));
                var fall=new ShotPath { Time=1 };
                if (!fall.Trace(shape,p.World(top),p.World(ground))) return (p.World(ground),map.BedNormal(p).normalized,CoverMaterial.None);
                return (p.World(Mathf.Lerp(top,ground,fall.Time)),fall.Normal.y<0 ? -fall.Normal : fall.Normal,fall.Material);
            }
        }

        sealed partial class SiteLook
        {
            internal Vector4 Black(int i)
            {
                var hit=Hits[i];
                var at=Body.TransformPoint(hit.Point.Ground().World(0)/Body.lossyScale.x);
                return new Vector4(at.x,Floor+hit.Point.y,at.z,Burst(hit.Point.y,hit.Wear*Left));
            }

            internal void Blacken(Material earth)
            {
                if (Body==null) return;
                // Through a hole one sees the inside of the other walls.
                bool open=Hits.Exists(hit => Burn(hit.Wear*Left)>=1.35f);
                foreach (var part in Body.GetComponentsInChildren<MeshRenderer>(true))
                {
                    uint paint=part.GetShaderUserValue();
                    if ((paint&Scenery)==0 || part.sharedMaterial==earth) continue;
                    part.SetShaderUserValue(paint&(Scenery|Dead)|Soot);
                    if (part.sharedMaterial==(open ? WorksPaint : TornPaint)) part.sharedMaterial=open ? TornPaint : WorksPaint;
                }
                Scars.Blacken(Soot);
            }
        }
    }
}
