using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        readonly List<(Vector2 at,Profile stats,Faction equipment,bool disabled,int progress,int seenAt)> captureMarks=new();

        bool HullMarked(Vector2 at)
        {
            foreach (var mark in captureMarks) if ((mark.at-at).sqrMagnitude<4*4) return true;
            return false;
        }

        // What a hull whose heading is unknown can cover on screen, about a point one metre above its ground.
        Rect HullSpan(Vector2 at,Profile stats,Vector2 p)
        {
            var away=play.Rig.Lens.transform.forward.Ground().normalized*Routes.WreckSize(stats).x;
            Place((at+away).World(Game.Map.Elevation(at)+2.6f),out var top);
            Place((at-away).World(Game.Map.Elevation(at)),out var foot);
            float half=Routes.WreckSize(stats).x*h/Mathf.Max(1,play.Rig.Span);
            return Rect.MinMaxRect(p.x-half,top.y,p.x+half,foot.y);
        }

        string CapturePrice(Profile stats,Faction equipment,int seconds) =>
            Join(Phrase("Capture · {0} supplies",Skirmish.CaptureCost(stats,equipment)),
                Phrase(" · {0} crew",stats.PersonnelFor(equipment)),Join(" · ",TimeLabel.Seconds(seconds)));

        void HudCapture()
        {
            if (SupplyOpen) return;
            Game.CaptureMarks(captureMarks);
            var bounds=DistrictOpen ? ChartInterior : FieldArea;
            foreach (var (at,stats,equipment,disabled,progress,seenAt) in captureMarks)
            {
                Vector2 p;
                if (DistrictOpen) p=MapPoint(at);
                else if (!Project(at.World(Game.Map.Elevation(at)+1),out p)) continue;
                bool active=progress>=0;
                var vehicle=stats.VehicleFor(equipment);
                int total=Skirmish.CaptureTicks(vehicle);
                var tint=active ? friendlyMark : white;
                var r=new Rect(p.x-13,p.y-13,26,26);
                var hull=r;
                bool folded=false;
                if (!SeenFromAbove)
                {
                    foreach (int id in new System.ReadOnlySpan<int>(shown,0,shownCount))
                        if (tracks[id].LostSince>0 && tracks[id].Hull.Contains(p)) { hull=tracks[id].Hull; folded=JustLost(id); break; }
                    if (hull==r) hull=HullSpan(at,stats,p);
                    r.y=hull.y-r.height-10;
                    r.x=hull.center.x-r.width*.5f;
                    if (folded) continue;
                    // Whoever got out still stands here, or the hull itself is selected.
                    folded=!active && PlaceTaken(p);
                }
                if (!bounds.Contains(r.min) || !bounds.Contains(r.max) || !Clear(r,true)) continue;
                bool dot=!folded && !Clear(r);
                if (folded || dot)
                {
                    if (dot) { Dot(p,9,ink); Dot(p,6,tint); }
                    if (hint==null && hull.Contains(mouse)) hint=CaptureHint(null);
                    continue;
                }
                reserved.Add(r);
                if (!SeenFromAbove) Stroke(new Vector2(r.center.x,r.yMax),new Vector2(r.center.x,hull.y),1.5f,Fade(tint,.8f));
                Plate(r,smoke,tint);
                string age=null;
                bool compact=false;
                if (seenAt>0)
                {
                    int seconds=ReportAge(seenAt);
                    age=seconds==0 ? Join("<",TimeLabel.Seconds(1)) : ReportStamp(seconds);
                    float width=StampWidth(age);
                    var clock=new Rect(Mathf.Clamp(p.x-width/2,bounds.x,bounds.xMax-width),r.yMax,width,18);
                    bool Fits() => clock.y>=bounds.y && clock.yMax<=bounds.yMax && Clear(clock,true) && Clear(clock);
                    if (!Fits()) { clock.y=r.y-18; compact=!Fits(); }
                    if (!compact)
                    {
                        reserved.Add(clock);
                        ReportClock(clock,age,tint);
                    }
                }
                UnitSign(stats,r.center,compact?Signs.Small:Signs.Middle,tint);
                if (compact) Sign("clock",r.center+new Vector2(6,6),Signs.Small,tint);
                // An empty hull is there to be taken. A wreck has no sign of its own.
                if (!active)
                {
                    var crew=new Vector2(r.xMax,r.y);
                    Dot(crew,15,friendlyMark);
                    Sign("people",crew,Signs.Small,ink);
                }
                if (r.Contains(mouse) || !DistrictOpen && hint==null && hull.Contains(mouse)) hint=CaptureHint(age);

                string CaptureHint(string age)
                {
                    if (play.Mode==Tool.FieldPoint && play.FieldChoice==FieldOp.Capture) return null;
                    string title=Join(active ? "Securing " : disabled ? "Disabled " : "Abandoned ",stats.OrderName(equipment));
                    if (age!=null) title=Join(title,", last seen ",age," ago");
                    // Crew and supplies are already reserved while the squad is on its way.
                    string detail=progress>0 ? Join(TimeLabel.Seconds(Mathf.CeilToInt((total-progress)*Skirmish.Step))," left") :
                        active ? "Squad on the way" : Skirmish.CaptureExpense(Game.Own,stats,equipment) ??
                        CapturePrice(stats,equipment,total/Production.TicksPerSecond);
                    return Join(title,"  ·  ",detail);
                }
            }
        }
    }
}
