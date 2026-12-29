using System;
using UnityEngine;

namespace Siltline
{
    // What a click on the ground does while the player sets up a playground.
    internal enum StageJob { Place, Move, Remove }

    public sealed partial class FieldGame
    {
        internal StageJob Staging { get; private set; }
        internal int StageSide { get; private set; }=1;
        internal Faction StageArmy { get; private set; }
        internal Profile StageUnit { get; private set; }
        // Picked up to be moved. It stands where it stood until it is put down somewhere else.
        internal Section StageLifted { get; private set; }
        internal BattleStart StartChoice { get; private set; }
        internal bool CanStage => SettingUp && Paused;
        internal bool SettingUp => Game?.Rules.Contest.Sandbox==true && solo!=null && !Watching;
        // Before the first step the battle is the first setup already.
        internal bool CanReset => SettingUp && Game.Ticks>0;

        // The unit under the pointer, a finger's width around it at any height.
        internal Section StageTarget(Vector2 at) => Game.StandingAt(at,Mathf.Max(2,Rig.Span*.02f));

        void PickStageUnit(int id)
        {
            var unit=Profile.Orders[id];
            bool same=Mode==Tool.Stage && Staging==StageJob.Place && StageUnit==unit;
            StageUnit=unit;
            Stage(StageJob.Place,same);
        }

        void PickStageArmy(int id)
        {
            StageSide=MatchRules.SideAt(id/MatchRules.FactionCount);
            StageArmy=(Faction)(id%MatchRules.FactionCount);
            StageLifted=null;
            if (StageUnit?.Serves(StageArmy)==false) { StageUnit=null; if (Mode==Tool.Stage && Staging==StageJob.Place) DropTool(); }
        }

        void Stage(StageJob job,bool close)
        {
            DropTool();
            StageLifted=null;
            if (close) return;
            Staging=job;
            Mode=Tool.Stage;
        }

        void StageClick(Vector2 at)
        {
            string error=null;
            if (Staging==StageJob.Place) error=Order(BattleOrder.Place(StageSide,StageArmy,StageUnit,at)).Error;
            else if (Staging==StageJob.Move && StageLifted is { Safe:false, Wiped:false } unit)
            {
                error=Order(BattleOrder.Restage(unit,at)).Error;
                if (error==null) StageLifted=null;
            }
            else if (StageTarget(at) is not { } target) return;
            else if (Staging==StageJob.Move) StageLifted=target;
            else error=Order(BattleOrder.TakeAway(target)).Error;
            RefreshSelection();
            Result(error,null);
        }

        void ResetStage()
        {
            Cancel();
            StageLifted=null;
            Resume(solo.Opening(Rig.Focus,Rig.Span,Rig.Bearing));
        }
    }

    public sealed partial class FieldHud
    {
        static readonly string[] startNames={"Standard","Storm","Gunships","2× artillery","Last stand"};
        static readonly string[] startHints={
            "Use the normal opening", "Start in dust or morning fog",
            "Give each army an attack helicopter", "Give each army two of its own batteries",
            "Start without spare troops or supplies"
        };

        static readonly string[] openingSigns={"flag","smoke","gunship","howitzer","shield"};
        void StartChoices(Rect row)
        {
            float width=row.width/startNames.Length;
            for (int i=0;i<startNames.Length;i++)
            {
                var cell=new Rect(row.x+i*width+2,row.y,width-4,row.height);
                bool on=i==(int)play.StartChoice,hot=MenuHit(cell,Action.BattleStart,i,startHints[i]);
                Plate(cell,hot?smokeHot:tileFace,on?rimLit:rim);
                Sign(openingSigns[i],new Vector2(cell.center.x,cell.y+cell.height*.36f),Signs.Middle,on?white:plain);
                Text(startNames[i],cell.center.x,cell.y+cell.height*.77f,Letters.Small,white,align:Align.Center,max:cell.width-4);
                if (on) Block(cell.x+4,cell.yMax-2,cell.width-8,2,friendlyMark);
            }
        }

        // Go and Reset take the place of the goal at the top.
        bool StageBar => play.SettingUp && !LowView && !ExpandedMap;
        void HudPlayground()
        {
            if (!StageBar) return;
            var bar=new Rect(ObjectiveCenter-ScoreWidth*.5f,Edge,ScoreWidth,ControlHeight);
            PanelPlate(bar,smoke);
            Hitbox(bar,Action.Block);
            // Each word has the same air around it.
            float Word(string text) => Length(text,Letters.Body,Type.Heavy);
            string first=play.Paused ? "Go" : "Pause";
            float words=Word(first)+Word("Reset")+(play.Paused ? Word("Move")+Word("Remove") : 0), sign=Cell(Signs.Small);
            float air=(bar.width-words-sign)/(play.Paused ? 4 : 2), x=bar.x;
            Rect Next(string text) { var here=new Rect(x,bar.y,Word(text)+air+(x==bar.x ? sign : 0),bar.height); x=here.xMax; return here; }
            StageButton(Next(first),first,Action.Pause,0,play.Paused ? "Let them fight" : "Stop and change anything",lit:play.Paused,sign:play.Paused ? "play" : "pause");
            StageButton(Next("Reset"),"Reset",Action.StageReset,0,"Back to the setup you first pressed Go on",dead:!play.CanReset);
            if (!play.Paused) return;
            bool staging=play.Mode==Tool.Stage;
            StageButton(Next("Move"),"Move",Action.StageMove,0,"Click a unit, then place a fresh one elsewhere",on:staging && play.Staging==StageJob.Move);
            StageButton(Next("Remove"),"Remove",Action.StageRemove,0,"Click a unit to take it off the field",on:staging && play.Staging==StageJob.Remove);
        }

        void StageButton(Rect box,string text,Action action,int id,string help,bool lit=false,bool on=false,bool dead=false,string sign=null)
        {
            bool hot=!dead && Hitbox(box,action,help,id);
            if (lit) Paint(box,hot ? white : friendlyMark);
            else if (hot || on) Paint(box,raised);
            if (on) Block(box.x,box.yMax-2,box.width,2,friendlyMark);
            var tint=lit ? ink : dead ? Fade(muted,.5f) : white;
            float mark=sign!=null ? Cell(Signs.Small) : 0, wide=mark+Length(text,Letters.Body,Type.Heavy), left=box.center.x-wide*.5f;
            if (sign!=null) Sign(sign,new Vector2(left+mark*.5f-3,box.center.y),Signs.Small,tint);
            Text(text,left+mark,box.center.y,Letters.Body,tint,Type.Heavy);
        }

        // While he sets up, the pages of units show what any army has, to be put down for nothing.
        bool Staging => play.CanStage && OrdersOpen && Tab>=InfantryTab;

        void StagePage()
        {
            StageArmies(column.Head);
            for (int i=0;i<Cards.Length;i++)
            {
                var r=column.Slot(i,head:true);
                var unit=Profile.Orders[Cards[i].Id];
                bool over=Hitbox(r,Action.StageUnit,null,unit.OrderId);
                if (over && play.Prefs.Hints.Enabled)
                    OrderHelp(unit.OrderName(dealt),null,UnitDescription(unit,dealt),"Costs nothing here. Click, then click the ground",null,false,key:OrderKey(i));
                bool held=play.Mode==Tool.Stage && play.Staging==StageJob.Place && play.StageUnit==unit;
                UnitTile(r,unit,i,Action.StageUnit,over,held,null);
                if (held) Underline(r);
            }
            if (Tab==InfantryTab && (!column.Folds || KitBeside)) KitRow(column.Kits(Tiles,kitSlot,head:true));
        }

        // Whose they will be, and from which army.
        void StageArmies(Rect row)
        {
            if (column.Folds) Plate(row,smoke,rim);
            else Block(row.x,row.yMax,row.width,Hairline,rim);
            Hitbox(row,Action.Block);
            const int words=2;
            float cell=row.width/(2*words+MatchRules.FactionCount);
            for (int seat=0;seat<2;seat++)
            {
                int side=MatchRules.SideAt(seat);
                var box=new Rect(row.x+seat*words*cell,row.y,words*cell,row.height);
                bool on=play.StageSide==side, hot=Hitbox(box,Action.StageArmy,seat==0 ? "Put down your own units" : "Put down enemy units",BattleOrder.StageId(side,play.StageArmy));
                Text(seat==0 ? "Yours" : "Enemy",box.center.x,box.center.y,Letters.Small,on || hot ? OwnerTint(side) : muted,Type.Heavy,Align.Center);
                if (on) Underline(box);
            }
            for (int i=0;i<MatchRules.FactionCount;i++)
            {
                var army=(Faction)i;
                var box=new Rect(row.xMax-(MatchRules.FactionCount-i)*cell,row.y,cell,row.height);
                bool on=play.StageArmy==army, hot=Hitbox(box,Action.StageArmy,MatchRules.FactionName(army),BattleOrder.StageId(play.StageSide,army));
                float wide=Cell(Signs.Middle);
                ArmyFlag(army,box.center.x-wide*.5f,box.center.y,wide,on || hot ? 1 : .6f);
                if (on) Underline(box);
            }
        }

        // What the pointer holds, or the unit it would take.
        void StagePointer()
        {
            if (play.Message!=null) { Toast(play.Message); return; }
            if (!PointInPlay) return;
            bool onMap=chart.Contains(mouse);
            var at=play.MissionPoint;
            var lifted=play.Staging==StageJob.Move ? play.StageLifted : null;
            var unit=play.Staging==StageJob.Place ? play.StageUnit : lifted?.Stats;
            string say;
            if (unit!=null)
            {
                var tint=OwnerTint(lifted?.Side ?? play.StageSide);
                bool room=Game.StandingRoom(lifted?.Side ?? play.StageSide,unit,lifted?.Equipment ?? play.StageArmy,at,out var spot);
                var mark=SupportScreen(spot,onMap);
                TargetMark(mark,room ? tint : muted,18);
                UnitSign(unit,mark+Vector2.down*26,Signs.Middle,room ? tint : muted);
                say=room ? "Click to put it down" : Skirmish.NoRoom;
            }
            else
            {
                var target=play.StageTarget(at);
                if (target!=null)
                {
                    var mark=SupportScreen(target.Position,onMap);
                    Brackets(new Rect(mark.x-20,mark.y-20,40,40),OwnerTint(target.Side));
                }
                say=target?.Call ?? (play.Staging==StageJob.Move ? "Click the unit to move" : "Click a unit to remove it");
            }
            Tag(say,ToastAt,paper,Letters.Body);
        }
    }
}
