using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        readonly ContactScenery contactScenery=new();

        // How long ago the wall with the washing gave way, in seconds: none at all while it stands, no answer while a look
        // inside has lowered it. What nobody saw go has long been down.
        internal (float fell,float shown)? Washing(Structure house) =>
            Built(house) is not { Stripped:<.98f } b || house.Cleared ? null : (house.Damaged ? Since(b.First) : 0,1-b.Stripped);

        // A glove needs the crest of the particular piece being drawn.
        internal struct ContactShape
        {
            public Vector2 At, Along;
            public float Half, Radius, Top, Grade;
            public bool Foliage;

            public Vector2 Closest(Vector2 p) => At+Along*Mathf.Clamp(Vector2.Dot(p-At,Along),-Half,Half);

            public static ContactShape Scenery(Vale.Prop p,float ground)
            {
                var along=(Quaternion.Euler(0,p.yaw,0)*Vector3.right).Ground();
                if (Battlefield.Shrub(p.model))
                    return new ContactShape { At=p.Point, Along=along, Half=Battlefield.Reach(p), Foliage=true,
                        Radius=.98f*p.size, Top=ground+2.2f*p.size };
                // Art/district.py: the top timber sits in front of the posts.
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
                hasRail|=!shape.Foliage;
                float threshold=!shape.Foliage ? 0 : Mathf.Repeat(shape.At.x*7+shape.At.y*13,1);
                pieces.Add((first[cell],source,threshold,shape));
                first[cell]=pieces.Count;
            }

            public void Sync(Battlefield map)
            {
                if (removed<map.RemovedDefences.Count)
                {
                    // A breach moves the ends of a wall. Read the few that stand again.
                    removed=map.RemovedDefences.Count;
                    finished=0;
                    for (int i=0;i<pieces.Count;i++)
                        if (pieces[i].prop<0) pieces[i]=(pieces[i].next,-1,0,default);
                }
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
                        if (p.model=="SplitRail" || Battlefield.Shrub(p.model))
                            Add(p.Point,i,ContactShape.Scenery(p,map.RootHeight(p.Point)));
                    }
                }
                while (cleared<map.Cleared.Count)
                {
                    var p=map.Cleared[cleared++].prop;
                    if (p.model!="SplitRail" && !Battlefield.Shrub(p.model) || !bounds.Inside(p.Point)) continue;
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
                    if (!Battlefield.Solid(line.type) || line.a==line.b) continue;
                    var span=line.b-line.a;
                    float length=span.magnitude;
                    int count=Mathf.Max(1,Mathf.RoundToInt(length*.5f));
                    var along=span.normalized;
                    float half=length/(2*count);
                    for (int i=0;i<count;i++)
                    {
                        var at=line.a+span*((i+.5f)/count);
                        Add(at,-1,new ContactShape { At=at, Along=along, Half=half,
                            Radius=Battlefield.WallHalfWidth(line.type), Top=map.Natural(at)+Battlefield.WallHeight(line.type) });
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
                    if (s.Radius==0 || rail==s.Foliage) continue;
                    if (!rail && foliage<1 && item.threshold>=foliage) continue;
                    float distance=(s.Closest(at)-at).sqrMagnitude;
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
