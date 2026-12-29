using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        readonly RosterPanel rosterPage=new();

        sealed class RosterPanel
        {
            const int Pitch=40,PageBar=30;
            Group focus;
            const float Around=DrawerPaddingTop+DrawerTitle+ControlHeight+12;
            int start,rows;

            internal float Tall(int units) => Around+(units==0 ? 90 : Mathf.Min(units,rows)*Pitch+(units>rows ? PageBar : 0));

            internal void Reset() => (focus,start)=(null,0);
            internal void Turn(int direction) => start+=direction*rows;

            internal void Measure(FieldHud ui,Group first)
            {
                int next=Mathf.Max(1,Mathf.FloorToInt((ui.DrawerRoom.height-Around-PageBar)/Pitch));
                if (first!=null && (first!=focus || next!=rows))
                {
                    int index=ui.rosterUnits.IndexOf(first);
                    if (index>=0) start=index;
                }
                focus=first;
                rows=next;
                start=Mathf.Clamp(start,0,Mathf.Max(0,ui.rosterUnits.Count-1))/rows*rows;
            }

            internal void Draw(FieldHud ui,Rect body)
            {
                float x=body.x,y=body.y+ControlHeight,width=body.width,half=(width-Gap)*.5f;
                bool any=ui.rosterUnits.Count>0;
                ui.StationButton(new Rect(x,body.y,half,ControlHeight-Gap),"Select all",Action.All,0,any?paper:muted,"Everyone who is free to move");
                ui.StationButton(new Rect(x+half+Gap,body.y,half,ControlHeight-Gap),"Next idle",Action.NextWaiting,0,
                    ui.NextWaiting(ui.play.First)!=null?paper:muted,"Go to the next unit without orders");
                if (!any)
                {
                    ui.Text("No units in the field",x+4,y+20,Letters.Body,paper,Type.Heavy);
                    ui.StationButton(new Rect(x+4,y+44,width-8,42),"Open Infantry",Action.Tab,2,paper,
                        "See the squads you can recruit and what they cost.",ui.Shortcut(Action.Recruit));
                    return;
                }
                if (ui.rosterUnits.Count>rows)
                {
                    var bar=new Rect(x,ui.Drawer.yMax-12-PageBar,width,PageBar-3);
                    ui.Hitbox(bar,Action.Block);
                    ui.Code(ui.Join("UNITS  ",ui.Pair(1+start/rows,1+(ui.rosterUnits.Count-1)/rows)),
                        bar.center.x,bar.center.y,paper,Letters.Small,Align.Center);
                    void Page(int direction,bool enabled)
                    {
                        var button=new Rect(direction<0?bar.x:bar.xMax-56,bar.y,56,bar.height);
                        if (enabled && ui.Hitbox(button,Action.RosterPage,null,direction)) ui.Paint(button,raised);
                        ui.Code(direction<0?"PREV":"NEXT",button.center.x,button.center.y,enabled?white:steel,Letters.Small,Align.Center);
                    }
                    Page(-1,start>0);
                    Page(1,start+rows<ui.rosterUnits.Count);
                }
                Frame.Each((hud:ui,start,first:new Rect(x,y,width,Pitch)),Mathf.Min(rows,ui.rosterUnits.Count-start),
                    static (t,i) => Row(t.hud,new Rect(t.first.x,t.first.y+i*Pitch,t.first.width,Pitch),t.start+i),
                    static (t,i) => Frame.Of(t.hud.rosterUnits[t.start+i]));
            }

            static void Row(FieldHud ui,Rect row,int i)
            {
                var g=ui.rosterUnits[i];
                bool active = ui.play.Selection.Contains(g);
                bool over=ui.RosterHit(row,g);
                if (over) ui.VeteranHint(g);
                var tint = ui.UnitTint(g);
                if (active || over) ui.Paint(row,fieldHover);
                if (active) ui.Block(row.x,row.y,3,row.height,white);
                ui.Block(row.x,row.y,row.width,ui.Hairline,fieldRule);
                ui.UnitBadge(g,new Rect(row.x+9,row.center.y-11,22,22),active);
                float mark=ui.Cell(Signs.Middle), left=row.x+39+mark+Gap;
                ui.UnitSign(g.Stats,new Vector2(row.x+39+mark*.5f,row.center.y),Signs.Middle,tint);
                float space=row.xMax-7-left;
                float nameWidth=space;
                if (g.Seats>0 && g.Ready)
                {
                    string seats=ui.Game.Evacuating(g) ? "Evacuees aboard" :
                        ui.SeatLabel(ui.Game.SeatsUsed(g),g.Seats,ui.Game.SeatsReserved(g));
                    ui.Text(seats,row.xMax-7,row.y+11,Letters.Body,paper,align:Align.Right);
                    nameWidth-=ui.Length(seats,Letters.Body)+8;
                }
                ui.Text(g.Call,left,row.y+11,Letters.Body,white,Type.Book,max:nameWidth);
                ui.TaskSummary(g,left,row.y+28,space,Letters.Body);
            }
        }
    }
}
