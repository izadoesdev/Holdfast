using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Art/machines.py: VehicleWorks, eight swatches across.
    internal enum Tile
    {
        Canvas=4, Panel=5, Glass=8, Alloy=13, Steel=14,
        Plank=16, Wood=17, Log=18, Bag=19, Web=20, Rope=21, Crate=22, Cargo=23,
        Lamp=24, Red=25, Hazard=27, Olive=31,
        Concrete=32, Gravel=33, Earth=34, Sod=35, Roof=36, Cream=37,
        Aid=38, Rib=39, Pad=40, Tarp=42
    }

    // Village and Bazaar share tile order. Bazaar substitutes lime for bark and mosaic for web.
    internal enum Finish
    {
        Alloy, Bag, Bark, Brick, Canvas, Cargo,
        Crate, Cream, Crete, Glass, Lamp, Log,
        Night, Plank, Red, Roof, Rust, Steel,
        Straw, Trim, Vent, Web, Wood, Zinc,
        Plaster, Clay, Timber, Decking, Fabric, Rug
    }

    // Everything built out of boxes: works going up course by course, the repairs and torn edges of houses, bridges and
    // cables. One set of lists for whoever lays the next thing.
    internal sealed class Blockwork
    {
        // The parts of a works model stand from these shares of the work on.
        internal const int Staked=42, Frame=56, Clad=96;
        // Six faces to a box.
        internal const int Corners=6*4;
        internal readonly List<Vector3> Points, Normals;
        internal readonly List<Vector4> Tangents;
        internal readonly List<Vector2> Uv;
        internal readonly List<(int on,int off)> Courses;
        internal readonly List<Tile> Tiles;
        internal readonly List<int> Indices;
        (int columns,int rows) grid;

        // Room for the command site.
        internal Blockwork(int count=240)
        {
            int corners=count*Corners;
            Points=new(corners); Normals=new(corners); Tangents=new(corners); Uv=new(corners);
            Courses=new(count); Tiles=new(count);
            Indices=new(corners/4*6);
        }

        // `atlas` is the division of the house atlas that Box paints from.
        internal void Start((int columns,int rows) atlas=default)
        {
            Points.Clear(); Normals.Clear(); Tangents.Clear(); Uv.Clear(); Courses.Clear(); Tiles.Clear();
            grid=atlas;
        }

        // Boxes of the works atlas go up in courses, from one share of the work to another.
        internal void Block(int on,Tile tile,float x,float y,float z,float w,float h,float d,int off=Clad) =>
            Block(on,tile,new Vector3(x,y,z),new Vector3(w,h,d),Quaternion.identity,off);

        internal void Block(int on,Tile tile,Vector3 center,Vector3 size,Quaternion turn,int off=Clad)
        {
            Courses.Add((on,off));
            Tiles.Add(tile);
            Solid((int)tile,8,8,center,size,turn);
        }

        internal void Beam(int on,Tile tile,Vector3 a,Vector3 b,float h,float d,int off=Clad)
        {
            var run=b-a;
            Block(on,tile,(a+b)*.5f,new Vector3(run.magnitude,h,d),BattleMath.FromToRotation(Vector3.right,run),off);
        }

        internal void Box(Finish tile,float x,float y,float z,float w,float h,float d,Quaternion? turn=null) =>
            Solid((int)tile,grid.columns,grid.rows,new Vector3(x,y,z),new Vector3(w,h,d),turn??Quaternion.identity);

        void Solid(int tile,int columns,int rows,Vector3 center,Vector3 size,Quaternion turn)
        {
            var right=turn*Vector3.right;
            var up=turn*Vector3.up;
            var forward=turn*Vector3.forward;
            var x=right*(size.x*.5f);
            var y=up*(size.y*.5f);
            var z=forward*(size.z*.5f);
            var cell=Swatch(tile,columns,rows);
            Face(center+z,x,y,forward,right,cell);
            Face(center-z,-x,y,-forward,-right,cell);
            Face(center+x,-z,y,right,-forward,cell);
            Face(center-x,z,y,-right,forward,cell);
            Face(center+y,x,-z,up,right,cell);
            Face(center-y,x,z,-up,right,cell);
        }

        internal static Rect Swatch(int tile,int columns,int rows) =>
            new((tile%columns+.068f)/columns,1-(tile/columns+.932f)/rows,.864f/columns,.864f/rows);

        internal void Face(Vector3 p,Vector3 across,Vector3 rise,Vector3 normal,Vector3 tangent,Rect cell)
        {
            Points.Add(p-across-rise); Points.Add(p+across-rise);
            Points.Add(p+across+rise); Points.Add(p-across+rise);
            var t=new Vector4(tangent.x,tangent.y,tangent.z,Mathf.Sign(cell.width));
            for (int i=0;i<4;i++) { Normals.Add(normal); Tangents.Add(t); }
            Uv.Add(cell.min); Uv.Add(new(cell.xMax,cell.y));
            Uv.Add(cell.max); Uv.Add(new(cell.x,cell.yMax));
        }

        // Whoever lays six Quads by hand for a course of the works announces them here. The box is the same number of corners.
        internal Rect Lay(int on,Tile tile,int off=Clad)
        {
            Courses.Add((on,off));
            Tiles.Add(tile);
            return Swatch((int)tile,8,8);
        }

        internal Rect Cell(Finish tile) => Swatch((int)tile,grid.columns,grid.rows);

        // Four corners of a cloth, in turn.
        internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 normal,Vector4 tangent,Vector2 ua,Vector2 ub,Vector2 uc,Vector2 ud)
        {
            Points.Add(a); Points.Add(b); Points.Add(c); Points.Add(d);
            for (int i=0;i<4;i++) { Normals.Add(normal); Tangents.Add(tangent); }
            Uv.Add(ua); Uv.Add(ub); Uv.Add(uc); Uv.Add(ud);
        }

        // Two triangles for every four corners from `from` up to `to`.
        internal void Fill(int from,int to)
        {
            for (int j=from;j<to;j+=4)
            {
                Indices.Add(j); Indices.Add(j+1); Indices.Add(j+2);
                Indices.Add(j); Indices.Add(j+2); Indices.Add(j+3);
            }
        }

        internal Masonry Survey()
        {
            Indices.Clear();
            Fill(0,Points.Count);
            // Use the same mirrored millimetres as baked shells. No scene or mesh readback.
            var vertices=new int[Points.Count*3];
            for (int i=0;i<Points.Count;i++)
            {
                var p=Vector3Int.RoundToInt(Points[i]*1000);
                vertices[i*3]=-p.x;
                vertices[i*3+1]=p.y;
                vertices[i*3+2]=p.z;
            }
            // Footings and timber have their own reactions. Other panels use the model material.
            const int triangles=Blockwork.Corners/2;
            var impact=new int[Indices.Count/3];
            Debug.Assert(impact.Length==Tiles.Count*triangles);
            for (int i=0;i<Tiles.Count;i++)
            {
                var material=Tiles[i] switch
                {
                    Tile.Concrete => CoverMaterial.Stone,
                    Tile.Wood or Tile.Log => CoverMaterial.Timber,
                    _ => CoverMaterial.None
                };
                System.Array.Fill(impact,(int)material,i*triangles,triangles);
            }
            return new Masonry { vertices=vertices,faces=Indices.ToArray(),impact=impact };
        }
    }

    // The headquarters' roof. It goes up with the building, stands on the finished one and stops shots.
    internal static class CommandRoof
    {
        internal static Masonry Survey(Faction faction)
        {
            var kit=new Blockwork(32);
            Raise(kit,faction);
            return kit.Survey();
        }

        internal static void Raise(Blockwork kit,Faction faction)
        {
            // Centre on the tent, leaving the office, work light and tower clear.
            const float x=.601f;
            if (faction==Faction.Union)
            {
                for (int s=-1;s<=1;s+=2)
                {
                    float a=x+s*2.86f;
                    for (int e=-1;e<=1;e+=2)
                    {
                        float z=.15f+e*3.75f;
                        kit.Block(55,Tile.Concrete,a,.15f,z,.36f,.3f,.36f);
                        kit.Block(61,Tile.Alloy,a,1.85f,z,.17f,3.5f,.17f);
                        kit.Beam(69,Tile.Steel,new(a,2.66f,z),new(a-s*.93f,3.6f,z),.13f,.14f);
                    }
                    kit.Block(66,Tile.Steel,a,3.6f,.15f,.2f,.24f,7.74f);
                    kit.Block(68,Tile.Alloy,x,3.58f,.15f+s*3.75f,5.7f,.24f,.23f);
                    kit.Block(89,Tile.Alloy,a,3.91f,.15f,.16f,.17f,7.95f);
                }
                for (int i=0;i<4;i++)
                    kit.Block(76+i*4,Tile.Roof,x,3.78f,3.15f-i*2,6.06f,.16f,1.98f);
                // Flashing where the authored stove flue passes through.
                var command=RuleData.Model("Command");
                var flue=command ? command.transform.Find("Command_Flue0") : null;
                if (flue) kit.Block(80,Tile.Steel,flue.localPosition.x,3.88f,flue.localPosition.z,.5f,.06f,.5f);
                Bars(kit,x,3.86f,-3.85f,6.06f,3.48f,90,Blockwork.Clad);
                return;
            }

            // A tensioned rain fly over the entrance and first two bays.
            // Leave the rear bay open for the stove. The fold clears the
            // highest hoops on the authored canvas and the temporary tent.
            for (int s=-1;s<=1;s+=2)
            {
                float a=x+s*2.83f;
                for (int e=-1;e<=1;e+=2)
                {
                    float z=-1.18f+e*2.86f;
                    kit.Block(65,Tile.Wood,a,1.32f,z,.11f,2.64f,.11f);
                    kit.Beam(72,Tile.Wood,new(a,2.58f,z),new(x+s*1.48f,3.23f,z),.09f,.11f);
                    kit.Beam(72,Tile.Wood,new(x+s*1.48f,3.23f,z),new(x,4.32f,z),.09f,.11f);
                }
                kit.Beam(69,Tile.Web,new(a,2.61f,-4.04f),new(a+s*1.16f,.07f,-3.73f),.041f,.041f);
                var edge=new Vector3(a,2.64f,-1.18f);
                var fold=new Vector3(x+s*1.48f,3.29f,-1.18f);
                var ridge=new Vector3(x,4.39f,-1.18f);
                kit.Beam(78+s,Tile.Canvas,ridge,fold,.06f,6.12f);
                kit.Beam(83+s,Tile.Canvas,fold,edge,.06f,6.12f);
                kit.Block(86,Tile.Web,a,2.61f,-1.18f,.08f,.13f,6.14f);
                // The reinforcement patches are part of the surveyed fly.
                var overlap=new Vector3(0,.04f,.76f);
                kit.Beam(89,Tile.Canvas,fold+overlap,edge+overlap,.034f,1.1f);
                var tip=ridge-Vector3.forward*.77f;
                var tail=fold+Vector3.forward*.76f;
                var normal=Vector3.Cross(Vector3.forward,fold-ridge).normalized*s;
                kit.Block(90,Tile.Canvas,(tip+tail)*.5f+normal*.04f,new(.48f,.035f,(tail-tip).magnitude),
                    BattleMath.LookRotation(tail-tip,normal));
            }
            kit.Block(75,Tile.Log,x,4.32f,-1.18f,.11f,.12f,6.09f);
        }

        // Fold the flashing down the fascia. These pieces also form command cover.
        internal static void Bars(Blockwork kit,float x,float top,float front,float width,float length,int step,int off)
        {
            kit.Block(step,Tile.Alloy,x,top-.16f,front,width,.3f,.12f,off);
            for (int s=-1;s<=1;s+=2)
            {
                float a=x+s*width*.084f;
                kit.Block(step+1,Tile.Roof,a,top+.021f,front+length*.5f-.07f,width*.068f,.05f,length,off);
                kit.Block(step+1,Tile.Alloy,a,top-.15f,front-.075f,width*.068f,.3f,.04f,off);
            }
        }
    }
}
