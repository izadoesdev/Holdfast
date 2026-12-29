using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        static class DistrictPanel
        {
            internal static void Draw(FieldHud ui,Rect area)
            {
                // Reserve the same lines while inspecting terrain so the HQ buttons stay put.
                bool inspect=ui.chart.Contains(ui.mouse) || ui.ZoomedDistrict;
                float width=area.width-8,pitch=ui.Tall(Letters.Body)+5,top=area.y+Gap;
                int before=ui.ellipses;
                float height=ui.WrappedCopy(ui.Goal(ui.Game.Rules,ui.Game.Map.Layout),width,area.x+4,top,inspect?default:paper,Letters.Body,pitch);
                height+=ui.WrappedCopy(ui.Game.Rules.LastGoal,width,area.x+4,top+height,inspect?default:muted,Letters.Body,pitch);
                Debug.Assert(ui.ellipses==before,"District map cut off a victory condition");
                if (inspect)
                {
                    var point=ui.InspectionPoint;
                    float middle=top+height*.5f;
                    ui.Code(ui.GridName(point),area.x+4,middle,white,Letters.Body);
                    ui.Text(ui.Join("Elevation ",ui.Metres(ui.Game.Map.Natural(point))),area.x+48,middle,Letters.Body,paper);
                    if (ui.play.First is Group unit && ui.OnMap(unit))
                        ui.Text(ui.Join("Range ",ui.Metres(Vector2.Distance(unit.Position,point))),area.xMax-4,middle,Letters.Body,paper,align:Align.Right);
                }
                var home=new Rect(area.x,top+height+Gap,area.width*.5f-2,40);
                ui.StationButton(home,"Your HQ",Action.LocateBase,0,paper,key:ui.Shortcut(Action.LocateBase));
                ui.StationButton(new Rect(home.xMax+4,home.y,home.width,home.height),"Enemy base",Action.Enemy,ui.play.NextRival,paper,ui.RivalBaseHint,key:ui.Shortcut(Action.Enemy));
                ui.RadioSwitch(new Rect(area.x,home.yMax+5,area.width,32));
                float y=home.yMax+48;
                bool support=ui.play.First!=null && ui.ShowSupport(ui.play.First);
                float townSpace=ui.Game.Towns.Count*35;
                if (ui.play.Prefs.Roster.Enabled && ui.rosterUnits.Count>0 && !ui.play.PickingPoint)
                {
                    float remaining=area.yMax-y-townSpace-(ui.play.First==null ? 0 : support ? 152 : 44);
                    var tile=ui.ArmyPitch;
                    int columns=Mathf.Max(1,(int)(area.width/tile.x));
                    int rows=Mathf.Min((ui.rosterUnits.Count+columns-1)/columns,(int)((remaining-10)/tile.y));
                    if (rows>0)
                    {
                        ui.QuickRoster(new Rect(area.center.x-columns*tile.x*.5f,y,columns*tile.x,rows*tile.y));
                        y+=rows*tile.y+10;
                    }
                }
                if (ui.play.First is Group g)
                {
                    ui.Text(ui.play.Selection.Count==1?g.Call:ui.Phrase("{0} units selected",ui.play.Selection.Count),
                        area.x+4,y+18,Letters.Body,white,Type.Heavy,max:area.width-104);
                    ui.StationButton(new Rect(area.xMax-90,y,90,36),BattleKeys.Caption(Action.Frame),Action.Frame,0,paper,key:ui.Shortcut(Action.Frame));
                    y+=44;
                    if (support)
                    {
                        var slot=new Rect(area.x,y,area.width,100);
                        bool fits=slot.yMax+Gap+townSpace<=area.yMax;
                        // In short windows show the legend beside the unit name on hover.
                        if (fits || new Rect(area.x,y-44,area.width-104,36).Contains(ui.mouse))
                        {
                            if (!fits) slot.position=new Vector2(area.x-slot.width-2*Gap,y-slot.height);
                            ui.Plate(slot,smoke,rim);
                            ui.SupportLegend(slot,g);
                            if (fits) y=slot.yMax+Gap;
                        }
                    }
                }
                if (ui.Game.Towns.Count>0) ui.MapTowns(area,y,area.yMax,Action.Town);
                float under=y+ui.Game.Towns.Count*48+12, high=Mathf.Min(area.width*.8f,area.yMax-under-8);
                if (ui.ZoomedDistrict && high>=84) ui.DistrictLocator(new Rect(area.center.x-high*.625f,under,high*1.25f,high));
            }
        }
    }
}
