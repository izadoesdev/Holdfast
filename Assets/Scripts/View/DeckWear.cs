using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // What bombs have done to a landing mat that still stands. All of it follows from the hits the rules keep, so
    // somebody who sees the pad later finds the same marks. It lies on the mat of Art/helipad.py, in the pad's own
    // metres, and covers what is broken.
    internal sealed class DeckWear
    {
        // Art/helipad.py: 12 by 2 foot AM2 sheets on their bed, joints staggered by half a sheet, inside a rail.
        const float Bed=Landing.PadBed, Top=Bed+.0381f, Row=.6096f, Half=1.8288f, Edge=Landing.PadWidth*.5f;
        const int Rows=33, Halves=11;
        const float Field=Rows*Row*.5f;
        // The mat's own atlas, sixteen squares to a side. Its middle holds the painted deck.
        enum Stuff { Earth, Gravel, Alloy, Steel, Coal, Night=6 }
        const float Painted=.864f/Landing.PadWidth;

        // A mortar bomb breaches .14 and burns ground 1.45 times its scale of 1.4 wide (FieldEffects.Blast).
        // Every other hit, and several on one spot, blacken and tear in proportion to what they breached.
        static float Burnt(float wear) => 2.03f*Mathf.Sqrt(wear/.14f);
        static float Torn(float wear) => .52f*Burnt(wear);

        sealed class Deck
        {
            public Transform Body;
            public float Drawn;
            public readonly Mesh Sheets=new() { name="Torn mat" }, Soot=new() { name="Scorched mat" };
        }

        readonly Dictionary<Site,Deck> decks=new();
        readonly Blockwork kit=new(120);
        readonly List<Structure.WallHit> hits=new();
        readonly List<(float from,float to)> gaps=new();
        readonly List<Vector3> points=new();
        readonly List<Color32> tints=new();
        readonly List<int> faces=new();
        Material mat, scorch;

        // `bay` is how much higher the service bay's bed lies than the mat's, and `left` the share of the damage that the
        // crew who won it back has still to mend.
        internal void Draw(Site site,Transform body,float bay,float left)
        {
            if (!decks.TryGetValue(site,out var deck))
            {
                if (site.Hits.Count==0) return;
                decks.Add(site,deck=new());
            }
            if (deck.Body!=body)
            {
                if (!mat) mat=Resources.Load<Material>("Field/Materials/FinishHelipad");
                if (!scorch) scorch=new Material(Resources.Load<Shader>("Field/Marks"));
                FieldView.AttachMesh(body,deck.Sheets,mat).SetShaderUserValue(FieldView.Scenery);
                FieldView.AttachMesh(body,deck.Soot,scorch).shadowCastingMode=ShadowCastingMode.Off;
                deck.Body=body;
            }
            if (deck.Drawn==site.DeckDamage*left) return;
            deck.Drawn=site.DeckDamage*left;
            hits.Clear();
            if (left>0)
                foreach (var hit in site.Hits)
                {
                    var mark=hit;
                    mark.Wear*=left;
                    hits.Add(mark);
                }
            Break(hits,bay);
            FieldView.Bake(kit,deck.Sheets.name,deck.Sheets);
            deck.Soot.Clear();
            deck.Soot.SetVertices(points);
            deck.Soot.SetColors(tints);
            deck.Soot.SetTriangles(faces,0);
        }

        void Break(List<Structure.WallHit> hits,float bay)
        {
            kit.Start((16,16));
            points.Clear(); tints.Clear(); faces.Clear();
            // The rail along both ends is a course of its own.
            for (int row=-1;row<=Rows;row++) Tear(hits,row);
            foreach (var hit in hits)
            {
                bool deck=OnMat(hit);
                float top=deck ? Top : bay+Bed;
                if (deck)
                {
                    if (hit.Opened) Loosen(hit);
                    Lamps(hit);
                }
                Strew(hit,top);
                Blacken(hit,top+.012f);
            }
        }

        static bool OnMat(in Structure.WallHit hit) => Mathf.Abs(hit.Point.x)<=Edge;

        // The mat or the service bay beside it, whichever was struck. Nothing lies past its edge.
        static Vector2 Within(in Structure.WallHit hit,Vector2 at,float margin=0)
        {
            bool deck=OnMat(hit);
            var middle=deck ? Vector2.zero : Vector2.right*Landing.BayOffset;
            var half=(deck ? Vector2.one*Edge : new Vector2(Blueprint.PadBay.Width,Blueprint.PadBay.Depth)*.5f)-Vector2.one*margin;
            return middle+Vector2.Max(-half,Vector2.Min(at-middle,half));
        }

        // Always the same for the same place, however often it is drawn.
        static float Chance(Vector3 at,int k) => Mathf.Repeat(Mathf.Sin(at.x*12.9898f+at.z*78.233f+k*37.719f)*43758.547f,1);

        static (float z,float depth) Course(int row)
        {
            const float rail=Edge-Field;
            return row<0 ? (-Field-rail*.5f,rail) : row==Rows ? (Field+rail*.5f,rail) : ((row+.5f)*Row-Field,Row);
        }

        // One course at a time: the bed shows through the gap, and at both of its ends the sheet is bent up and back.
        void Tear(List<Structure.WallHit> hits,int row)
        {
            var (z,depth)=Course(row);
            gaps.Clear();
            foreach (var hit in hits)
            {
                if (!OnMat(hit)) continue;
                float reach=Torn(hit.Wear), off=Mathf.Max(0,Mathf.Abs(hit.Point.z-z)-depth*.3f);
                if (off>=reach) continue;
                float half=Mathf.Sqrt(reach*reach-off*off);
                gaps.Add((Mathf.Max(-Edge,hit.Point.x-half*(.75f+.5f*Chance(hit.Point,row))),
                    Mathf.Min(Edge,hit.Point.x+half*(.75f+.5f*Chance(hit.Point,row+50)))));
            }
            gaps.Sort(static (a,b) => a.from.CompareTo(b.from));
            for (int i=0;i<gaps.Count;)
            {
                var (from,to)=gaps[i];
                for (++i;i<gaps.Count && gaps[i].from<=to;i++) to=Mathf.Max(to,gaps[i].to);
                Put(Stuff.Gravel,new((from+to)*.5f,Top+.001f,z),new(to-from,.01f,depth));
                if (from>-Edge) Lip(from,1);
                if (to<Edge) Lip(to,-1);

                void Lip(float x,int inward)
                {
                    var end=new Vector3(x,Top,z);
                    float length=Mathf.Min((to-from)*.5f,.3f+.5f*Chance(new(0,0,z),inward));
                    float low=12+16*Chance(new(0,0,z),inward+7), high=low+20+38*Chance(new(0,0,z),inward+13);
                    end=Leaf(end,length*.45f,low,Stuff.Alloy);
                    Leaf(end,length*.55f,high,Stuff.Steel);

                    Vector3 Leaf(Vector3 at,float run,float rise,Stuff stuff)
                    {
                        var turn=Quaternion.Euler(0,0,inward*rise);
                        var way=turn*new Vector3(inward*run,0,0);
                        Put(stuff,at+way*.5f,new(run,.022f,depth-.05f),turn);
                        return at+way;
                    }
                }
            }
        }

        // The sheets before and behind the hole are still locked at their far side and stand up at the near one.
        void Loosen(in Structure.WallHit hit)
        {
            float reach=Torn(hit.Wear);
            for (int side=-1;side<=1;side+=2)
            {
                int row=Mathf.FloorToInt((hit.Point.z+side*(reach+.3f*Row)+Field)/Row)+(side<0 ? 0 : 1);
                if (row<0 || row>=Rows) continue;
                // The model is mirrored: the odd courses begin with their half sheet at the right.
                int first=Mathf.FloorToInt((Field-hit.Point.x)/Half);
                if (first<0 || first>=Halves) continue;
                first-=(first+(row&1))&1;
                float right=Field-Mathf.Max(0,first)*Half, left=Field-Mathf.Min(Halves,first+2)*Half;
                float z=Course(row).z;
                var size=new Vector3(right-left-.03f,.03f,Row-.03f);
                // One end is still down, so the sheet is twisted.
                int free=Chance(hit.Point,side+80)<.5f ? -1 : 1;
                var turn=Quaternion.Euler(side*(9+15*Chance(hit.Point,side+90)),0,free*(1+4*Chance(hit.Point,side+70)));
                var pivot=new Vector3(free<0 ? right : left,Top,z+side*Row*.5f);
                var center=pivot+turn*new Vector3(free*(right-left)*.5f,0,-side*Row*.5f);
                Put(Stuff.Coal,center,size,turn);
                // It carries its own piece of the painted deck.
                for (int i=0;i<4;i++)
                {
                    int corner=kit.Points.Count-8+i;
                    var flat=Quaternion.Inverse(turn)*(kit.Points[corner]-pivot)+pivot;
                    kit.Uv[corner]=new(.5f-flat.x*Painted,.5f-flat.z*Painted);
                }
            }
        }

        // A burst fitting leaves its socket. They stand in the outer courses, four to a side.
        void Lamps(Structure.WallHit hit)
        {
            const float line=Field-Row*.5f;
            float reach=.75f*Burnt(hit.Wear);
            for (int i=0;i<4;i++)
            for (int side=-1;side<=1;side+=2)
            {
                float along=side*line*(i*.5f-1);
                Out(new(along,Top,side*line));
                Out(new(side*line,Top,-along));
            }

            void Out(Vector3 at)
            {
                if ((at-hit.Point).Ground().magnitude>reach) return;
                Put(Stuff.Coal,at,new(.25f,.024f,.25f),Quaternion.Euler(0,Chance(at,1)*90,0));
                Put(Stuff.Night,at,new(.13f,.03f,.13f),Quaternion.Euler(0,Chance(at,2)*90,0));
            }
        }

        // Pieces of sheet, and bed thrown out of the hole.
        void Strew(in Structure.WallHit hit,float top)
        {
            float reach=Torn(hit.Wear);
            int count=Mathf.RoundToInt(3+60*hit.Wear);
            for (int k=0;k<count;k++)
            {
                float angle=Chance(hit.Point,k+200)*2*Mathf.PI, off=reach*(1+1.6f*Chance(hit.Point,k+300));
                float size=.06f+.22f*Chance(hit.Point,k+400)*Chance(hit.Point,k+500);
                var at=hit.Point+new Vector3(Mathf.Cos(angle)*off,top,Mathf.Sin(angle)*off);
                if (Within(hit,at.Ground(),.2f)!=at.Ground()) continue;
                bool metal=k%3!=0;
                Put(metal ? k%2==0 ? Stuff.Alloy : Stuff.Steel : Stuff.Earth,at,
                    metal ? new(size*1.7f,.016f,size) : new(size,size*.5f,size*.8f),
                    Quaternion.Euler(metal ? 16*Chance(hit.Point,k+600) : 0,360*Chance(hit.Point,k+700),0));
            }
        }

        // Black in the middle, with longer and shorter tongues.
        void Blacken(Structure.WallHit hit,float height)
        {
            const int rays=28;
            var at=hit.Point.Ground();
            float reach=Burnt(hit.Wear);
            int centre=points.Count;
            Add(at,215);
            for (int k=0;k<rays;k++)
            {
                float angle=(k+.6f*Chance(hit.Point,k))*2*Mathf.PI/rays;
                var way=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                float tongue=.75f+.75f*Chance(hit.Point,k+20)*Chance(hit.Point,k+40);
                Add(at+way*(reach*.55f),215);
                Add(at+way*(reach*tongue),140);
                Add(at+way*(reach*1.7f*tongue),0);
                int a=centre+1+3*k, b=centre+1+3*((k+1)%rays);
                Face(centre,b,a);
                for (int ring=0;ring<2;ring++)
                {
                    Face(a+ring,b+ring,b+ring+1);
                    Face(a+ring,b+ring+1,a+ring+1);
                }
            }

            void Add(Vector2 p,byte cover)
            {
                points.Add(Within(hit,p).World(height));
                tints.Add(new Color32(9,8,7,cover));
            }

            void Face(int a,int b,int c)
            {
                faces.Add(a); faces.Add(b); faces.Add(c);
            }
        }

        void Put(Stuff stuff,Vector3 center,Vector3 size,Quaternion? turn=null) =>
            kit.Box((Finish)stuff,center.x,center.y,center.z,size.x,size.y,size.z,turn);

        internal void Dispose()
        {
            foreach (var deck in decks.Values)
            {
                Object.Destroy(deck.Sheets);
                Object.Destroy(deck.Soot);
            }
            Object.Destroy(scorch);
        }
    }
}
