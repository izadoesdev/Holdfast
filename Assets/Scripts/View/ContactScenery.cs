using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        readonly ContactScenery contactScenery=new();

        // Follow the displayed wall through a floor change, including the fade.
        internal bool LowerWallIntact(Structure house) =>
            !house.Damaged && (uint)house.Id<(uint)buildings.Count && !buildings[house.Id].Lowered;

        // The rail mask that starts Vault is half-metre cells. A glove needs
        // the much narrower crest of the particular piece being drawn.
        internal struct ContactShape
        {
            public Vector2 At, Along;
            public float Half, Radius, Top, Grade;

            public Vector2 Closest(Vector2 p,float inset=0)
            {
                float limit=Mathf.Max(0,Half-inset);
                return At+Along*Mathf.Clamp(Vector2.Dot(p-At,Along),-limit,limit);
            }

            public static ContactShape Scenery(Vale.Prop p,float ground)
            {
                if (p.model=="Brush")
                    return new ContactShape { At=p.Point, Radius=.98f*p.size,
                        Top=ground+(p.variety=="Briar" ? 1.26f : 1.77f)*p.size };
                // Art/district.py: the top timber sits in front of the posts.
                var along=(Quaternion.Euler(0,p.yaw,0)*Vector3.right).Ground();
                var (front,top,radius)=p.variety switch
                {
                    "Paddock"=>(.094f,.9895f,.034f),
                    "Paling"=>(.15f,1.066f,.026f),
                    _=>(.064f,.918f,.06f)
                };
                return new ContactShape { At=p.Point-Vector2.Perpendicular(along)*(front*p.size),
                    Along=along, Half=1.78f*p.size, Radius=radius*p.size, Top=ground+top*p.size };
            }
        }

        // Index only public scenery, once per view. A piece occupies its
        // centre cell; even the widest rail is within one cell of a hand.
        internal sealed class ContactScenery
        {
            const int Size=4;
            FieldSize bounds;
            int Columns, Rows;
            int[] first;
            readonly List<(int next,int prop,float threshold,ContactShape shape)> pieces=new(2048);
            int cleared,finished,removed;
            bool hasRail;

            int Cell(Vector2 p) => (int)p.x/Size+Columns*((int)p.y/Size);

            void Add(Vector2 at,int source,ContactShape shape)
            {
                if (!bounds.Inside(at)) return;
                int cell=Cell(at);
                hasRail|=shape.Half>0;
                float threshold=shape.Half>0 ? 0 : Mathf.Repeat(shape.At.x*7+shape.At.y*13,1);
                pieces.Add((first[cell],source,threshold,shape));
                first[cell]=pieces.Count;
            }

            public void Sync(Battlefield map)
            {
                while (removed<map.RemovedDefences.Count)
                    if (map.RemovedDefences[removed++]<finished) --finished;
                if (first!=null && cleared==map.Cleared.Count && finished==map.Defences.Count) return;
                var props=map.Layout.props;
                if (first==null)
                {
                    bounds=map.Size;
                    Columns=map.Width/Size;
                    Rows=map.Height/Size;
                    first=new int[Columns*Rows];
                    for (int i=0;i<props.Length;i++)
                    {
                        ref var p=ref props[i];
                        if (p.model is "Brush" or "SplitRail")
                            Add(p.Point,i,ContactShape.Scenery(p,Landscape.RootHeight(map,p.Point)));
                    }
                }
                while (cleared<map.Cleared.Count)
                {
                    var p=map.Cleared[cleared++].prop;
                    if (p.model is not ("Brush" or "SplitRail") || !bounds.Inside(p.Point)) continue;
                    for (int n=first[Cell(p.Point)];n>0;)
                    {
                        var item=pieces[n-1];
                        if (item.prop>=0 && props[item.prop].Point.Equals(p.Point) && props[item.prop].model==p.model)
                            pieces[n-1]=(item.next,-1,0,default);
                        n=item.next;
                    }
                }
                while (finished<map.Defences.Count)
                {
                    var line=map.Defences[finished++];
                    if (line.type!=Works.Sandbags || line.a==line.b) continue;
                    // Match Lay's stretched segments, each on its own pad.
                    var span=line.b-line.a;
                    float length=span.magnitude;
                    int count=Battlefield.SegmentCount(line.type,length);
                    var along=span.normalized;
                    float half=length/(2*count);
                    for (int i=0;i<count;i++)
                    {
                        var at=line.a+span*((i+.5f)/count);
                        Add(at,-1,new ContactShape { At=at, Along=along, Half=half,
                            Radius=Battlefield.BagHalfWidth, Top=map.Natural(at)+5*.234f });
                    }
                }
            }

            public ContactShape Near(Vector2 at,bool rail,float foliage)
            {
                if (rail ? !hasRail : foliage<=0) return default;
                ContactShape found=default;
                int cx=(int)at.x/Size,cz=(int)at.y/Size;
                float best=rail ? 1.65f*1.65f : 1;
                int left=Mathf.Max(0,cx-1), right=Mathf.Min(Columns-1,cx+1), top=Mathf.Min(Rows-1,cz+1);
                for (int z=Mathf.Max(0,cz-1);z<=top;z++)
                for (int cell=left+Columns*z,end=right+Columns*z;cell<=end;cell++)
                for (int n=first[cell];n>0;)
                {
                    var item=pieces[n-1];
                    n=item.next;
                    var s=item.shape;
                    if (s.Radius==0 || rail!=(s.Half>0)) continue;
                    if (!rail && foliage<1 && item.threshold>=foliage) continue;
                    float distance=((rail ? s.Closest(at) : s.At)-at).sqrMagnitude;
                    if (!rail) distance/=((s.Radius+.24f)*(s.Radius+.24f));
                    if (distance>=best) continue;
                    best=distance;
                    found=s;
                }
                return found;
            }
        }
    }
}
