using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What one mesh of the city holds, sorted by the way it looks, so that walls whose back is to the lens are never sent to the
    // graphics chip: once all of it and once more in pieces of a few houses, of which most lie beyond the edge of the picture
    // when the lens is close. The chip would throw the same faces away itself, but only after it has worked out their corners,
    // in every pass. After the clusters of Haar and Aaltonen (SIGGRAPH 2015) and Wihlidal (GDC 2016).
    internal sealed class CityPieces
    {
        internal const int Side=16; // Metres. A block of the city has 4 by 4.
        const int Ways=8, Few=4;
        // A face this far from upright counts as level, and is always drawn.
        const float Lean=.001f;
        // How far the lens may still move before the picture is taken, for each metre it is up, and at most: a blast shakes it
        // (FieldCamera.Settle), but not over the whole city.
        const float Shake=.02f, Most=3;
        // To hand over one more run costs the processor and the driver as much as this many triangles cost the chip.
        const int Run=500;

        internal sealed class Piece
        {
            internal int First; // Its first submesh.
            internal Vector3 Low=Vector3.positiveInfinity, High=Vector3.negativeInfinity;
            // Where the faces of each way begin, those that look up coming last, and where these end.
            internal int[] Start;
            // The two outermost ways a group looks, and how far along each its hindmost face lies.
            internal (Vector2 a,Vector2 b,float past,float beyond)[] Looks;
            internal bool Empty => Start[^1]==Start[0];
            internal int Runs => Start.Length*(Start.Length-1)/2;
            // Everything between two ways is one submesh.
            internal int Submesh(int from,int to) => First+from*(Start.Length-1)-from*(from-1)/2+to-from;
            internal int All => First+Start.Length-2;
            internal Bounds Bounds => new((Low+High)*.5f,High-Low);
        }

        internal readonly Piece Whole=new();
        internal readonly List<Piece> Pieces=new();
        internal int Pierced => Whole.Runs;

        // Sorts the sheet by pieces and leaves in `sheet.Order` which of its faces come in turn when all of it is drawn at once.
        internal CityPieces(CityMasonry.Sheet sheet,int pieces)
        {
            int count=sheet.Points.Count/4;
            sheet.Room(count);
            for (int i=0;i<count;i++)
            {
                sheet.Looks[i]=Look(sheet.Laid,4*i);
                sheet.Faces[i]=i;
            }
            Sort(Whole,Ways,sheet,count,sheet.Order,0);
            int next=Whole.Runs+1, done=0;
            var marks=sheet.Marks;
            for (int piece=0;piece<pieces;piece++)
            {
                int own=0;
                for (int k=0;k<marks.Count;k++)
                {
                    if (marks[k].piece!=piece) continue;
                    int end=k+1<marks.Count ? marks[k+1].from/4 : count;
                    for (int i=marks[k].from/4;i<end;i++) sheet.Faces[own++]=i;
                }
                var part=new Piece { First=next };
                Sort(part,Few,sheet,own,sheet.At,done);
                done+=own;
                next+=part.Runs;
                Pieces.Add(part);
            }
            sheet.Rearrange(count);
        }

        // The way an upright face looks, in degrees, or -1. As it lies and not as it is lit: that is what the chip goes by.
        static float Look(CityMasonry.Point[] points,int i)
        {
            Vector3 a=points[i].At, b=points[i+1].At, c=points[i+2].At, d=points[i+3].At;
            Vector3 one=Vector3.Cross(b-a,c-a).normalized, two=Vector3.Cross(c-a,d-a).normalized;
            if (one==Vector3.zero) one=two;
            else if (two!=Vector3.zero && Vector3.Dot(one,two)<.999999f) return -1;
            return one==Vector3.zero || Mathf.Abs(one.y)>Lean ? -1 : Mathf.Repeat(Mathf.Atan2(one.z,one.x)*Mathf.Rad2Deg,360);
        }

        // Sorts the first `count` of the sheet's faces by the way they look and writes them down from `first` on.
        static void Sort(Piece piece,int ways,CityMasonry.Sheet sheet,int count,int[] into,int first)
        {
            var (looks,points,faces)=(sheet.Looks,sheet.Laid,sheet.Faces);
            // Houses stand at right angles. The groups part where, folded to a quarter turn, the fewest of these walls look.
            System.Span<bool> used=stackalloc bool[90];
            used.Clear();
            for (int f=0;f<count;f++) if (looks[faces[f]]>=0) used[(int)looks[faces[f]]%90]=true;
            int widest=0, from=0;
            for (int i=0, open=0;i<180;i++)
                if (used[i%90]) open=0;
                else if (++open>widest) (widest,from)=(open,i-open/2);
            var start=piece.Start=new int[ways+2];
            float Turned(int i) => Mathf.Repeat(looks[i]-from,360);
            int Way(int i) => looks[i]<0 ? ways : Mathf.Min(ways-1,(int)(Turned(i)*ways/360));
            var ends=new (float low,float high)[ways];
            for (int g=0;g<ways;g++) ends[g]=(360,-1);
            for (int f=0;f<count;f++)
            {
                int i=faces[f], g=Way(i);
                start[g+1]++;
                for (int k=0;k<4;k++)
                {
                    ref readonly var p=ref points[4*i+k].At;
                    (piece.Low,piece.High)=(Vector3.Min(piece.Low,p),Vector3.Max(piece.High,p));
                }
                if (g==ways) continue;
                float look=Turned(i);
                ends[g]=(Mathf.Min(ends[g].low,look),Mathf.Max(ends[g].high,look));
            }
            start[0]=first;
            for (int g=0;g<=ways;g++) start[g+1]+=start[g];
            piece.Looks=new (Vector2,Vector2,float,float)[ways];
            for (int g=0;g<ways;g++) piece.Looks[g]=(Towards(ends[g].low+from),Towards(ends[g].high+from),float.MaxValue,float.MaxValue);
            var next=(int[])start.Clone();
            for (int f=0;f<count;f++)
            {
                int i=faces[f], g=Way(i);
                into[next[g]++]=i;
                if (g==ways) continue;
                ref var look=ref piece.Looks[g];
                for (int k=0;k<4;k++)
                {
                    var p=points[4*i+k].At.Ground();
                    (look.past,look.beyond)=(Mathf.Min(look.past,Vector2.Dot(look.a,p)),Mathf.Min(look.beyond,Vector2.Dot(look.b,p)));
                }
            }
            static Vector2 Towards(float degrees) => new(Mathf.Cos(degrees*Mathf.Deg2Rad),Mathf.Sin(degrees*Mathf.Deg2Rad));
        }

        // A face is seen from in front of its plane. Every way between two that lie less than half a turn apart is a sum of the
        // two, so whoever stands behind all faces of a group along both stands behind each of them.
        static bool Faces(Piece piece,int way,Vector2 eye,float slack)
        {
            ref readonly var look=ref piece.Looks[way];
            return Vector2.Dot(look.a,eye)>look.past-slack || Vector2.Dot(look.b,eye)>look.beyond-slack;
        }

        static bool Outside(Piece piece,Plane[] planes,float slack)
        {
            Vector3 middle=(piece.Low+piece.High)*.5f, half=(piece.High-piece.Low)*.5f;
            foreach (var plane in planes)
            {
                var n=plane.normal;
                if (Vector3.Dot(n,middle)+plane.distance+Mathf.Abs(n.x)*half.x+Mathf.Abs(n.y)*half.y+Mathf.Abs(n.z)*half.z<-slack) return true;
            }
            return false;
        }

        // Which submeshes of a piece this lens can see, how many triangles that comes to, and that with the price of each run.
        // `eye` lies far back for a lens without perspective.
        internal static (int triangles,int price) See(Piece piece,Vector3 eye,Plane[] planes,List<int> runs)
        {
            float up=Mathf.Max(0,eye.y-piece.Low.y), slack=.1f+Mathf.Min(Most,Shake*up);
            if (piece.Empty || Outside(piece,planes,slack)) return default;
            slack+=Lean*up;
            int before=runs.Count, faces=0, from=-1, last=0;
            for (int g=0;g<piece.Start.Length-1;g++)
            {
                int count=piece.Start[g+1]-piece.Start[g];
                if (count==0) continue;
                if (g<piece.Looks.Length && !Faces(piece,g,eye.Ground(),slack))
                {
                    if (from>=0) runs.Add(piece.Submesh(from,last));
                    from=-1;
                    continue;
                }
                if (from<0) from=g;
                (last,faces)=(g,faces+count);
            }
            if (from>=0) runs.Add(piece.Submesh(from,last));
            return (2*faces,2*faces+Run*(runs.Count-before));
        }
    }
}
