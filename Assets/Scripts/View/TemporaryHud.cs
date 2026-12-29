using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void HudTemporary()
        {
            HudPlayground();
            if (!play.PlacingBridge && play.Mode!=Tool.Select || ExpandedMap && layer!=MapLayer.Field) return;
            bool aiming=play.PlacingBridge && (chart.Contains(mouse) || !ExpandedMap && !play.OverHud);
            var target=aiming ? Game.Decks.Site(play.MissionPoint) : null;
            var spans=Game.Bridges;
            for (int index=0;index<spans.Count;index++)
            {
                var span=spans[index];
                if (span.Open) continue;
                var job=Game.Decks.At(span,Game.Viewer);
                if (!play.PlacingBridge && job==null) continue;
                bool hot=span==target;
                var tint=job==null ? paper : white;
                if (hot && job?.Crew==null) tint=Game.Decks.Order(play.First,play.MissionPoint,false)==null ? friendlyMark : enemyMark;
                if (chart.width>0)
                {
                    var near=MapPoint(span.A);
                    var far=MapPoint(span.B);
                    ChartStroke(near,far,ExpandedMap ? 6 : 4,ink);
                    ChartStroke(near,far,ExpandedMap ? 4 : 2,tint);
                }
                if (ExpandedMap || !play.PlacingBridge || !Project(span.Center.World(span.Height(span.Center)+.3f),out _)) continue;
                var offset=Vector2.Perpendicular(span.Axis)*span.HalfWidth;
                Vector2 Corner(Vector2 p)
                {
                    Place(p.World(span.Height(p)+.2f),out var point);
                    return point;
                }
                var a=Corner(span.A-offset);
                var b=Corner(span.A+offset);
                var c=Corner(span.B+offset);
                var d=Corner(span.B-offset);
                Quad(a,b,c,d,Fade(tint,hot ? .28f : .09f),default);
                Trace(a,d,tint,hot ? 2 : 1);
                Trace(b,c,tint,hot ? 2 : 1);
                int bays=hot ? 6 : 1;
                for (int i=0;i<=bays;i++)
                    Trace(Vector2.Lerp(a,d,(float)i/bays),Vector2.Lerp(b,c,(float)i/bays),tint,1);
            }
        }
    }
}
