using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void HudTemporary()
        {
            if (!play.PlacingBridge && play.Mode!=Tool.Select || ExpandedMap && layer!=MapLayer.Field) return;
            bool aiming=play.PlacingBridge && (chart.Contains(mouse) || !ExpandedMap && !play.OverHud);
            var target=aiming ? Game.BridgeSite(play.MissionPoint) : null;
            var spans=Game.Bridges;
            for (int index=0;index<spans.Count;index++)
            {
                var span=spans[index];
                if (span.Open) continue;
                var job=Game.TemporaryAt(span,Game.Viewer);
                if (!play.PlacingBridge && job==null) continue;
                bool hot=span==target;
                var tint=job==null ? ice : amber;
                if (hot && job==null) tint=Game.BridgeOrder(play.First,play.MissionPoint,false)==null ? calm : accent;
                if (chart.width>0)
                {
                    var a=MapPoint(span.A);
                    var b=MapPoint(span.B);
                    ChartStroke(a,b,ExpandedMap ? 6 : 4,ink);
                    ChartStroke(a,b,ExpandedMap ? 4 : 2,tint);
                }
                if (ExpandedMap || !Project(span.Center.World(span.Height(span.Center)+.3f),out var center)) continue;
                if (job==null)
                {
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
                else
                {
                    Block(center.x-26,center.y-3,52,6,ink);
                    Block(center.x-25,center.y-2,50,4,Fade(tint,.32f));
                    Block(center.x-25,center.y-2,50*job.Progress,4,tint);
                    if (hint==null && !play.OverHud && (mouse-center).sqrMagnitude<28*28)
                        hint=job.Stalled>0 ? "Bridge work paused" : job.Built==0 ? "Crew en route" :
                            Phrase("Temporary bridge  /  {0} s",Mathf.CeilToInt((job.Required-job.Built)*Skirmish.Step));
                }
            }
        }
    }
}
