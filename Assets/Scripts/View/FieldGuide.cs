using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        // Everything a hand has to know stands on one page. What a button does and its key stand on the button.
        void GuidePage()
        {
            CampBackdrop();
            PageTitle("Field guide");
            var (list,page)=Book();
            var line=new Rect(list.x,list.y,list.width,ControlHeight);
            int before=ellipses;
            Topic(line,"How to play",play.GuidePage==0,Action.GuidePage,0);
            line.y+=line.height;
            Topic(line,"Lessons",play.GuidePage==1,Action.GuidePage,1);
            if (play.GuidePage==1) TrainingPage(page);
            else
            {
                GuideMarks(new Rect(list.x,line.yMax+DeskPad,list.width,list.yMax-line.yMax-DeskPad));
                GuideHands(page);
            }
            Debug.Assert(before==ellipses,"The field guide lost text");
        }

        string PanHint => KeySpace(play.Prefs.Keys.PanLabel)<=110?play.Prefs.Keys.PanLabel:"Arrows";

        // The marks a player meets on the field.
        void GuideMarks(Rect list)
        {
            Block(list.x-Gap,list.y-DeskPad*.5f,list.width+2*Gap,Hairline,fieldRule);
            float step=list.height/6;
            Vector2 Mark(int i,string name,string explanation)
            {
                float mid=list.y+(i+.5f)*step,at=list.x+82;
                Text(name,at,mid-10,Letters.Body,white,Type.Heavy);
                Text(explanation,at,mid+11,Letters.Small,muted);
                return new Vector2(list.x+36,mid);
            }
            void Squad(Vector2 p,bool hit,bool enemy=false,bool old=false)
            {
                Color32 color=enemy?(old?Fade(enemyMark,.6f):enemyMark):white;
                var plate=CounterBody(p);
                Badge(plate,Profile.Roster[(int)Role.Line].Sign,hit?"4":"6",color,hit?enemyMark:rim,whole:hit?4/6f:1,hurt:hit);
                if (hit) FireArrow(new Vector2(plate.xMax+5,p.y),Vector2.right);
                if (old) ReportClock(p+Vector2.up*21,31,color);
            }
            Squad(Mark(0,"Your squad","6 ready to fight"),false);
            Squad(Mark(1,"Enemy","In sight now"),false,true);
            Squad(Mark(2,"Last sighting","31 s ago")-Vector2.up*6,false,true,true);
            Squad(Mark(3,"Under fire","4 of 6 can fight"),true);
            var sent=Mark(4,"Order sent","On the radio");
            Sign("radio",sent+Vector2.right*21,Signs.Small,white);
            Text(TenthsOfSecond(18),sent.x+5,sent.y,Letters.Body,white,Type.Heavy,Align.Right);
            Sign("ack",Mark(5,"Received","They do it now"),Signs.Middle,friendlyMark);
        }

        void GuideHands(Rect page)
        {
            var rules=BriefingRules;
            var layout=PreviewingBattle?play.SelectedLayout:Game.Map.Layout;
            Text(Goal(rules,layout),page.x,page.y+12,Letters.Body,white,Type.Heavy,max:page.width);
            Text(ObjectiveDetail(rules,layout),page.x,page.y+33,Letters.Body,muted,max:page.width);
            float top=page.y+33+DeskPad,foot=page.yMax-ControlHeight-Gap,step=(foot-top)/5,y=top;
            Hand("leftclick","Choose","Click a unit or its sign.","Double-click takes all of its kind.");
            Hand("dragbox","Choose several","Drag a box around them.",null);
            Hand("rightclick","Give the order","The pointer says what they will do there.","Hold it to see what they would see.");
            Hand("scroll","Look around","Roll to zoom.",Join("Push the edge of the screen, or ",PanHint,", to move."));
            bool asks=play.Lan.Active && !play.Lan.OneSide;
            Hand(null,asks?"Ask for a pause":"Stop the clock",asks?"The others vote on it.":play.Lan.Active?"It stops for everyone.":"Give orders in peace.",null);
            Block(page.x-DeskPad,foot,page.width+2*DeskPad,Hairline,fieldRule);
            Text("Point at any button for what it does.",page.x,page.yMax-ControlHeight*.5f,Letters.Body,paper);
            const string keys="Mouse and keys";
            float width=Length(keys,Letters.Body,Type.Heavy)+36;
            Button(new Rect(page.xMax-width,page.yMax-ControlHeight,width,ControlHeight),keys,Action.SettingsPage,id:play.Prefs.ControlsPage);

            void Hand(string sign,string name,string first,string second)
            {
                float mid=y+step*.5f,at=page.x+84;
                if (sign!=null) Sign(sign,new Vector2(page.x+36,mid),Signs.Large,white);
                else if (Shortcut(Action.Pause) is string key) KeyLabel(key,page.x+36+(KeySpace(key)-8)*.5f,mid);
                else Sign("pause",new Vector2(page.x+36,mid),Signs.Large,white);
                float line=ParagraphPitch(Letters.Body),from=mid-(second==null?.5f:1)*line;
                Text(name,at,from,Letters.Body,white,Type.Heavy);
                Text(first,at,from+line,Letters.Body,paper,max:page.xMax-at);
                if (second!=null) Text(second,at,from+2*line,Letters.Body,muted,max:page.xMax-at);
                y+=step;
            }
        }
    }
}
