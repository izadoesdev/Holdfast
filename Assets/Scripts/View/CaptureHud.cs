using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        readonly List<(Vector2 at,Profile stats,int progress)> captureMarks=new();

        void HudCapture()
        {
            if (SupplyOpen) return;
            Game.CaptureMarks(captureMarks);
            var bounds=DistrictOpen ? ChartInterior : FieldArea;
            foreach (var (at,stats,progress) in captureMarks)
            {
                Vector2 p;
                if (DistrictOpen) p=MapPoint(at);
                else if (!Project(at.World(Game.Map.Elevation(at)+1),out p)) continue;
                bool active=progress>=0;
                var tint=active ? friendlyMark : amber;
                var r=new Rect(p.x-13,p.y-13,26,26);
                if (!bounds.Contains(r.min) || !bounds.Contains(r.max) || !Clear(r,true)) continue;
                if (!Clear(r)) { Dot(p,9,ink); Dot(p,6,tint); continue; }
                reserved.Add(r);
                Paint(r,ink);
                Border(r,tint);
                Icon(Insignia(stats.Family),p.x-9,p.y-9,18,tint);
                if (active)
                {
                    Block(r.x+1,r.yMax-4,24,3,quiet);
                    Block(r.x+1,r.yMax-4,24f*progress/Skirmish.CaptureTicks,3,tint);
                }
                if (!r.Contains(mouse)) continue;
                string title=Join(active ? "Securing " : "Abandoned ",Game.Own.UnitName(stats));
                hint=Join(title,"  /  ",Skirmish.CaptureExpense(Game.Own,stats) ??
                    Join(Phrase("Capture · {0} supplies",Skirmish.CaptureCost(stats)),
                        Phrase(" · {0} crew",stats.Personnel),Phrase(" · {0}s",Skirmish.CaptureTicks/Production.TicksPerSecond)));
            }
        }
    }
}
