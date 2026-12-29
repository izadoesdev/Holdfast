using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A yard wall along its true course. The survey knows the course and most of the gates. The height is typical for the
    // city and drawn from the address, and the rules and the picture read the same one.
    [Serializable]
    public sealed class YardSurvey
    {
        public float[] path; // x0,y0,x1,y1,... an open line in metres
        public float gate;   // Metres along the path to the middle of the gate, -1 without one.
        public int house;    // The house it belongs to.

        // Half a block wide, half the opening between the posts of a gate, and the width of a post. The opening always leaves
        // the middle of a metre square free, so a way leads through it whichever way the wall runs.
        internal const float Half=.1f, Way=1.45f, Post=.4f;
        // A leg this long has room for a gate and both its posts.
        const float GateLeg=2*(Way+Post);

        [field: LanLocal("Drawn from the address of the yard")] internal float Height { get; private set; }
        // The leg the gate stands in and where along it. Leg -1 without one.
        [field: LanLocal("Worked out from the fixed survey")] internal (int leg,float along) Gate { get; private set; }=(-1,0);
        // Which side of a leg the house lies on: 1 to the left of its course, -1 to the right.
        [LanLocal("Worked out from the fixed survey")] Vector2 home;

        internal int Legs => path.Length/2-1;
        Vector2 Corner(int i) => new(path[2*i],path[2*i+1]);
        internal (Vector2 a,Vector2 b) Leg(int i) => (Corner(i),Corner(i+1));
        internal float Inward(int leg)
        {
            var (a,b)=Leg(leg);
            return Vector2.Dot(home-a,Vector2.Perpendicular(b-a))<0 ? -1 : 1;
        }

        // What stands of a leg, as distances from its start. The gate stands open.
        internal IEnumerable<(float from,float to)> Runs(int leg)
        {
            var (a,b)=Leg(leg);
            float length=Vector2.Distance(a,b), from=0;
            if (length<.05f) yield break;
            if (Gate.leg==leg)
            {
                yield return (0,Gate.along-Way-Half);
                from=Gate.along+Way+Half;
            }
            yield return (from,length);
        }

        internal static void Plot(YardSurvey[] yards,HouseSurvey[] houses)
        {
            for (int i=0;i<yards.Length;i++)
            {
                var yard=yards[i];
                uint draw=PersonalKit.MixKey((uint)i*7919+5);
                yard.Height=2.05f+.45f*Dice.Roll(ref draw);
                var ring=houses[yard.house].ring;
                yard.home=default;
                for (int k=0;k<ring.Length;k+=2) yard.home+=new Vector2(ring[k],ring[k+1])/(ring.Length/2);
                yard.Gate=(-1,0);
                float along=yard.gate;
                for (int leg=0;leg<yard.Legs && along>=0;leg++)
                {
                    var (a,b)=yard.Leg(leg);
                    float length=Vector2.Distance(a,b);
                    if (along<=length && length>=GateLeg)
                    {
                        yard.Gate=(leg,Mathf.Clamp(along,GateLeg/2,length-GateLeg/2));
                        break;
                    }
                    along-=length;
                }
            }
        }
    }

    public sealed partial class Battlefield
    {
        // A stretch of a yard wall that still stands.
        internal readonly struct YardPiece
        {
            internal readonly int Yard;
            internal readonly Vector2 A,B;
            internal readonly Routes.WallSpan Span;
            internal YardPiece(int yard,Vector2 a,Vector2 b,Routes.WallSpan span) => (Yard,A,B,Span)=(yard,a,b,span);
        }

        // What a shell or a hull has torn out of a yard wall, and which way it went.
        internal readonly struct YardGap
        {
            internal readonly int Yard;
            internal readonly Vector2 A,B;
            [LanLocal("For the picture of the fall")] internal readonly Vector2 Push;
            [LanLocal("For the picture of the fall")] internal readonly int Tick;
            internal YardGap(int yard,Vector2 a,Vector2 b,Vector2 push,int tick) => (Yard,A,B,Push,Tick)=(yard,a,b,push,tick);
        }

        internal readonly List<YardGap> YardGaps=new();
        [LanLocal("Rebuilt from the survey and the gaps")] readonly List<YardPiece>[] yardPieces;
        // A ray looks at a whole piece. Short ones keep that cheap in a walled street.
        const float YardPieceLength=8, YardStub=.4f;

        // The house a yard belongs to.
        internal Structure Home(YardGap gap) => Structures.Find(s => s.City!=null) is { } first ? Structures[first.Id+Layout.yards[gap.Yard].house] : null;

        void RaiseYards(Action<int,Vector2,Vector2> place)
        {
            for (int i=0;i<Layout.yards.Length;i++)
                for (int leg=0;leg<Layout.yards[i].Legs;leg++)
                {
                    var (a,b)=Layout.yards[i].Leg(leg);
                    var way=(b-a).normalized;
                    foreach (var (from,to) in Layout.yards[i].Runs(leg)) StandYard(i,a+way*from,a+way*to,place);
                }
        }

        static Routes.Strip YardStrip(Vector2 a,Vector2 b) => new(a,b,YardSurvey.Half,fragile:true);

        void StandYard(int yard,Vector2 a,Vector2 b,Action<int,Vector2,Vector2> place=null)
        {
            int count=Mathf.CeilToInt(Vector2.Distance(a,b)/YardPieceLength);
            for (int n=0;n<count;n++)
            {
                var (from,to)=(Vector2.Lerp(a,b,n/(float)count),Vector2.Lerp(a,b,(n+1f)/count));
                var middle=(from+to)*.5f;
                if (!Size.Inside(middle)) continue;
                if (place!=null) place(yard,from,to);
                else
                {
                    BlockYard(yard,from,to);
                    CoverYard(yard,from,to);
                }
            }
        }

        void BlockYard(int yard,Vector2 from,Vector2 to)
        {
            var middle=(from+to)*.5f;
            var span=Routes.Wall(from,to,Layout.yards[yard].Height,2*YardSurvey.Half,CoverMaterial.Stone);
            Routes.Stand(YardStrip(from,to));
            (yardPieces[SightBlock((int)middle.x,(int)middle.y)]??=new()).Add(new(yard,from,to,span));
        }

        void CoverYard(int yard,Vector2 from,Vector2 to)
        {
            var middle=(from+to)*.5f;
            // On a slope it goes down to the ground at its lower end.
            float ground=Natural(middle), foot=Mathf.Min(ground,Mathf.Min(Natural(from),Natural(to)));
            AddCover(new Scenery(Architecture.Block,middle.World(foot),BattleMath.LookRotation((to-from).World(0)),
                new(2*YardSurvey.Half,Layout.yards[yard].Height+ground-foot,Vector2.Distance(from,to)+2*YardSurvey.Half),CoverMaterial.Stone));
        }

        // Block walls give way like sandbags to a shell that lands beside them.
        bool BreachYards(Vector2 at,float reach,int tick) => TearYards(at,reach,tick,(a,b) =>
        {
            var nearest=NearestOnLine(at,a,b);
            float gap=(nearest-at).sqrMagnitude;
            if (gap>=reach*reach) return default;
            float along=(nearest-a).magnitude, half=Mathf.Sqrt(reach*reach-gap);
            return (along-half,along+half,nearest-at);
        });

        // The hull that drives or falls through a wall takes out what is under it.
        internal bool CrushYards(Vector2 at,Vector2 facing,Vector2 half,Vector2 travel,int tick) => TearYards(at,half.magnitude,tick,(a,b) =>
        {
            if (!YardStrip(a,b).Touches(at,facing,half)) return default;
            var way=(b-a).normalized;
            float along=Vector2.Dot(at-a,way), reach=Mathf.Abs(Vector2.Dot(facing,way))*half.x+Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(facing),way))*half.y;
            return (along-reach-.2f,along+reach+.2f,travel);
        });

        bool TearYards(Vector2 at,float reach,int tick,Func<Vector2,Vector2,(float from,float to,Vector2 push)> tear)
        {
            bool any=false;
            float wide=reach+YardPieceLength*.5f;
            for (int z=ShotRow(at.y-wide);z<=ShotRow(at.y+wide);z++)
            for (int x=ShotColumn(at.x-wide);x<=ShotColumn(at.x+wide);x++)
            {
                if (yardPieces[z*GrowthColumns+x] is not { } pieces) continue;
                for (int i=pieces.Count-1;i>=0;i--)
                {
                    var piece=pieces[i];
                    float length=Vector2.Distance(piece.A,piece.B);
                    var (from,to,push)=tear(piece.A,piece.B);
                    if (to-from<.05f || to<=0 || from>=length) continue;
                    // The last blocks at an end don't stay up by themselves.
                    if (from<YardStub) from=0;
                    if (to>length-YardStub) to=length;
                    pieces.RemoveAt(i);
                    Routes.OpenWall(piece.Span);
                    Routes.Stand(YardStrip(piece.A,piece.B),true);
                    RemoveCover(Architecture.Block,(piece.A+piece.B)*.5f);
                    var way=(piece.B-piece.A)/length;
                    var across=Vector2.Perpendicular(way);
                    YardGaps.Add(new(piece.Yard,piece.A+way*from,piece.A+way*to,Vector2.Dot(across,push)<0 ? -across : across,tick));
                    if (from>0) StandYard(piece.Yard,piece.A,piece.A+way*from);
                    if (to<length) StandYard(piece.Yard,piece.A+way*to,piece.B);
                    any=true;
                }
            }
            return any;
        }
    }
}
