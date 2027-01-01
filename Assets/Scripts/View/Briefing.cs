using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // The pages outside a battle. The scene has the whole screen. What stands on it keeps the margins, the sizes and
    // the few pieces of the battle's own controls.
    public sealed partial class FieldHud
    {
        const float DeskWidth=460, DeskPad=18, PlayHeight=48, CardWidth=212, CardHeight=172;

        bool SmallPage => w<1300;

        float KeySpace(string key) => key==null?0:Length(key,Letters.Small)+18;

        void KeyLabel(string key,float right,float cy)
        {
            float width=KeySpace(key)-8;
            float tall=Tall(Letters.Small)*1.5f;
            var box=new Rect(right-width,cy-tall*.5f,width,tall);
            Border(box,rim,Hairline);
            Text(key,box.center.x,cy,Letters.Small,muted,align:Align.Center);
        }

        void KeyCaption(Rect box,string text,string key,Letters size,Color32 tint,Type face=Type.Book)
        {
            float extra=KeySpace(key);
            float room=box.width-extra;
            Text(text,box.center.x-extra/2,box.center.y,size,tint,face,Align.Center,max:room);
            if (key!=null) KeyLabel(key,box.center.x+(Mathf.Min(room,Length(text,size,face))+extra)/2,box.center.y);
        }

        // A solo pause that hasn't changed isn't drawn again. Its first picture has to know what already lies under the pointer.
        bool MenuHit(Rect box,Action action,int id=0,string help=null,string key=null)
        {
            if (play.Menu==Panel.Pause && box.Contains(mouse)) hover=(action,id);
            return Hitbox(box,action,help,id,key);
        }

        // One control on a page is lit: the one Enter presses. The others are steel.
        void Button(Rect box,string text,Action action,bool emphasis=false,int id=0,string key=null)
        {
            if ((play.Menu is Panel.Setup or Panel.Lan or Panel.Report or Panel.War or Panel.Army or Panel.Guide or Panel.Leave or Panel.Confirm or Panel.GiveUp) &&
                menuKey!=default)
                emphasis=(action,id)==menuKey;
            if (!emphasis && key=="Enter") key=null;
            bool dead=action==Action.Block, hot=!dead && MenuHit(box,action,id,key==null ? null : text,key);
            if (emphasis) { primaryKey=(action,id); ActionBand(box,hot); }
            else
            {
                Paint(box,hot?raised:Fade(ink,.62f));
                Border(box,Fade(paper,dead?.14f:hot?.9f:.36f));
            }
            Text(text,box.center.x,box.center.y,Letters.Body,emphasis?ink:dead?muted:white,Type.Heavy,Align.Center,max:box.width-12);
        }

        void ActionBand(Rect box,bool hot) => Paint(box,hot?white:friendlyMark);

        // Letters lie on the scene itself. The shade under them has no edge: it is deepest at the group and has run out
        // before the eye finds its end. Light adds up in linear space, where a shade must cover more to look as deep.
        static readonly Color32 dusk=new(7,15,21,255);
        static readonly (float reach,float cover)[] duskRings={(0,.95f),(.22f,.9f),(.45f,.72f),(.66f,.43f),(.84f,.17f),(1,0)};
        void Dusk(float x,float y,float across,float up,float depth=1)
        {
            Vector2 At(int ring,int spoke) => new Vector2(x,y)+
                Vector2.Scale(circle[spoke],new Vector2(across,up))*duskRings[ring].reach;
            Color32 Cover(int ring) => Fade(dusk,1-Mathf.Pow(1-duskRings[ring].cover*depth,1.8f));
            for (int ring=1;ring<duskRings.Length;ring++)
            {
                Color32 inner=Cover(ring-1),outer=Cover(ring);
                outer.a=(byte)(outer.a*opacity);
                for (int spoke=1;spoke<circle.Length;spoke++)
                {
                    int k=vertexCount;
                    Quad(At(ring-1,spoke-1),At(ring-1,spoke),At(ring,spoke),At(ring,spoke-1),inner,default);
                    if (vertexCount>k) tints[k+2]=tints[k+3]=outer;
                }
            }
        }

        // Every page names itself in the same corner, and the name leads back.
        float PageTitle(string title)
        {
            Dusk(0,0,380,150,.62f);
            float width=Length(title,Letters.Head,Type.Heavy);
            var line=new Rect(Edge-Gap,Edge,width+20+2*Gap,ControlHeight);
            if (MenuHit(line,Action.Back,help:"Back",key:"Esc")) Paint(line,raised);
            Sign("back",new Vector2(Edge+4,line.center.y),Signs.Middle,white);
            Text(title,Edge+20,line.center.y,Letters.Head,white,Type.Heavy);
            return line.xMax;
        }

        // What can be set on a page stands on one plate at the lower right.
        Rect Desk(float height,float width=DeskWidth)
        {
            var desk=new Rect(w-Edge-width,h-Edge-height,width,height);
            PanelPlate(desk,FieldHud.desk);
            return desk;
        }

        float ParagraphPitch(Letters size) => Mathf.Round(Tall(size)*1.4f);
        float Paragraph(string text,float x,float y,float width,Letters size,Color32 tint) =>
            WrappedCopy(text,width,x,y,tint,size,ParagraphPitch(size));

        // Words in a row, one of them open. A bit in off closes one that can't be opened now.
        const float TabHeight=43;
        void Tabs(Rect bar,string[] names,Action[] actions,int[] ids,int current,int off=0)
        {
            Block(bar.x,bar.yMax-Hairline,bar.width,Hairline,fieldRule);
            float words=0;
            foreach (string name in names) words+=Length(name,Letters.Body,Type.Heavy);
            float x=bar.x+Gap,spare=(bar.width-2*Gap-words)/names.Length;
            Debug.Assert(names!=modeNames || spare>=Gap,"Battle modes need space between names");
            for (int i=0;i<names.Length;i++)
            {
                var tab=new Rect(x,bar.y,Length(names[i],Letters.Body,Type.Heavy)+spare,bar.height);
                x=tab.xMax;
                bool on=i==current,dead=(off>>i&1)!=0,hot=!dead && Hitbox(tab,actions[i%actions.Length],id:ids[i]);
                if (on || hot) Paint(tab,Fade(friendlyMark,on?.08f:.05f));
                if (on) Block(tab.x,tab.yMax-2,tab.width,2,friendlyMark);
                Text(names[i],tab.center.x,tab.center.y,Letters.Body,on || hot?white:dead?Fade(muted,.5f):muted,Type.Heavy,Align.Center);
            }
        }

        // One line of a desk: what it sets, its few values in order, and the one that counts. Every value has a place to press.
        const float RowName=104,RowValue=82;
        float SetupScale => Tall(Letters.Body)/ReadingBody;
        void StepRow(Rect row,string label,string value,int count,int current,Action action,int[] ids=null,string help=null,
            int first=0,float name=0,float room=0)
        {
            if (name==0) name=RowName*SetupScale;
            if (room==0) room=RowValue*SetupScale;
            Text(label,row.x,row.center.y,Letters.Body,muted,max:name);
            Text(value,row.xMax,row.center.y,Letters.Body,white,Type.Heavy,Align.Right);
            float x=row.x+name+Gap,cy=row.center.y,step=(row.xMax-room-Gap-x)/Mathf.Max(1,count-1);
            if (count<2) return;
            Block(x,cy-1.5f,step*(count-1),3,Fade(white,.24f));
            if (current>0) Block(x,cy-1.5f,step*current,3,friendlyMark);
            for (int i=0;i<count;i++)
            {
                var at=new Vector2(x+i*step,cy);
                bool hot=action!=Action.Block && Hitbox(new Rect(at.x-step*.5f,row.y,step,row.height),action,help,ids==null?first+i:ids[i]);
                if (i==current) Dot(at,23,ink);
                Dot(at,i==current?17:hot?13:9,i==current?friendlyMark:hot?white:i<current?friendlyMark:keyline);
            }
        }

        void StepRow(Rect row,string label,string value,int[] choices,int chosen,Action action,string help=null) =>
            StepRow(row,label,value,choices.Length,System.Array.IndexOf(choices,chosen),action,choices,help);

        // A mark that needs a word more than its name says it beside the pointer, after a moment's rest.
        void MenuHelp()
        {
            if (hint==null || !HelpReady || !play.Prefs.Hints.Enabled) return;
            Tag(hint,new Vector2(mouse.x,mouse.y+(mouse.y<h*.5f?36:-32)),paper,Letters.Body,bounds:new Rect(0,0,w,h),key:hintKey);
        }

        void Modal()
        {
            // Back over the field the lens takes the pointer.
            if (!play.Reviewing) Hitbox(new Rect(0,0,w,h),Action.Block);
            primaryKey=default;
            if (play.Menu!=Panel.Lan || play.Lan.Stage!=LanStage.Browse)
            {
                lanChoice=play.Lan.Stage==LanStage.Failed ? ListChoice :
                    play.Lan.Address.Length==0 ? 0 : -1;
                lanFirstRow=0;
                chooseNearby=lanChoice==0;
            }
            switch (play.Menu)
            {
                case Panel.Main or Panel.Pause: MenuPage(); break;
                case Panel.Setup: BattleSetup(); break;
                case Panel.Lan when play.Lan.Lobby: BattleSetup(); break;
                case Panel.Lan: NearbyGames(); break;
                case Panel.Options: SettingsPage(); break;
                case Panel.Guide: GuidePage(); break;
                case Panel.Updates or Panel.WhatsNew: ReleasePage(); break;
                case Panel.War: WarPage(); break;
                case Panel.Army: ArmyPage(); break;
                case Panel.Report: AfterAction(); break;
                default: Question(); break;
            }
            if (play.Menu is Panel.Setup or Panel.Lan or Panel.Report or Panel.Guide or Panel.War or Panel.Army or Panel.Leave or Panel.Confirm or Panel.GiveUp)
                ShowMenuKey();
            MenuHelp();
        }

        WrappedLine stake;

        // Asked before something is lost. What it is about stays in sight around the plate.
        void Question()
        {
            bool leave=play.Menu==Panel.Leave,beaten=play.Menu==Panel.Eliminated,giveUp=play.Menu==Panel.GiveUp;
            bool lobby=leave && play.Lan.Hosting && !play.Lan.Active;
            // What is at stake is never cut: it takes a second line, and the plate grows by it.
            var (first,second)=stake.Fit(this,beaten?"Your people are going home." : lobby?"Everyone in it is disconnected." :
                leave && play.Lan.Active?(play.Lan.Hosting?"Leaving ends the battle for every player.":play.Lan.FriendGuest ? "If you quit Holdfast, you can’t rejoin this battle." : "You can rejoin at this address until you quit Holdfast.") :
                giveUp ? "It counts as a defeat." : play.WarBattle && !leave ? "This battle will start over." : "Battle progress will be lost.",DeskWidth-2*DeskPad);
            float more=second==null?0:ParagraphPitch(Letters.Body);
            var ask=new Rect(w*.5f-DeskWidth*.5f,h*.5f-92-more*.5f,DeskWidth,184+more);
            Dusk(ask.center.x,ask.center.y,DeskWidth,260,.8f);
            PanelPlate(ask,desk);
            Text(beaten?"HQ is lost for good":lobby?"Close the lobby?":leave?"Leave the battle?":giveUp?"Give up the battle?":"Restart the battle?",ask.center.x,ask.y+38,Letters.Head,white,Type.Heavy,Align.Center);
            Text(first,ask.center.x,ask.y+72,Letters.Body,muted,align:Align.Center,max:ask.width-2*DeskPad);
            if (second!=null) Text(second,ask.center.x,ask.y+72+more,Letters.Body,muted,align:Align.Center,max:ask.width-2*DeskPad);
            float half=(ask.width-2*DeskPad-Gap)*.5f;
            var no=new Rect(ask.x+DeskPad,ask.yMax-DeskPad-PlayHeight,half,PlayHeight);
            var yes=new Rect(no.xMax+Gap,no.y,half,PlayHeight);
            if (beaten)
            {
                // The host must see the existing warning before disconnecting everyone.
                Button(no,"Leave",play.Lan.Hosting?Action.Leave:Action.Main);
                Button(yes,"Keep watching",Action.Back,true,key:"Enter");
                return;
            }
            Button(no,"Cancel",Action.Back,key:"Esc");
            Button(yes,lobby?"Close lobby":leave?"Leave battle":giveUp?"Give up":"Restart",leave?Action.Main:giveUp?Action.GiveUp:Action.Confirm);
        }

        // Until the camp on the chosen land stands, the painted map of that land fills the screen.
        void CampBackdrop()
        {
            if (play.AtTitle && !play.CampReady) PaintedLand();
        }

        void PaintedLand(District? map=null)
        {
            float width=Mathf.Max(w,h*1.25f);
            PreviewSurvey(new Rect((w-width)*.5f,(h-width*.8f)*.5f,width,width*.8f),new Color32(150,156,160,255),SurveyOf(map ?? play.SelectedDistrict));
        }

        const string GameName = "Holdfast";

        // Art/hud.py packs the twin towers, sunset and shield beside the type.
        void HoldfastMark(float cy,float size)
        {
            var box=new Rect(Edge-size*.07f,cy-size*.5f,size,size);
            Paint(box,white,new Rect(1860,132,56,56));
            Paint(box,white,new Rect(1924,132,56,56));
            Paint(box,paper,new Rect(1988,132,56,56));
        }

        // The name stands in the same corner on the title and while a battle loads.
        void Wordmark()
        {
            float size=Tall(Letters.Title),cy=Edge+size*.6f;
            Dusk(0,0,SmallPage?460:560,190,.62f);
            HoldfastMark(cy,size*1.2f);
            Text(Upper(GameName),Edge+size*1.3f,cy,Letters.Title,white,Type.Heavy);
        }

        // The battle behind setup still has its old viewer. LocalSide defaults to the first army without a seat.
        bool PreviewingBattle => play.AtTitle || play.Menu is Panel.Setup or Panel.Lan or Panel.Loading;
        int BriefingSide => PreviewingBattle ? play.Lan.LocalSide : Game.Viewer;
        MatchRules BriefingRules => PreviewingBattle ? play.Setup : Game.Rules;
        string ArmyInSentence(MatchRules rules,int side)
        {
            string name=rules.ArmyName(side);
            return rules.FactionFor(side) is Faction.Union or Faction.FreeTowns ? Join("the ",name) : name;
        }
        internal string YourArmy(MatchRules rules)
        {
            int mine=play.Lan.LocalSide;
            string line=Join("You command ",ArmyInSentence(rules,mine));
            for (int i=0;i<rules.TeamCount;i++)
                if (MatchRules.SideAt(i) is int side && side!=mine && !rules.Hostile(side,mine)) line=Join(line,", allied with ",ArmyInSentence(rules,side));
            return line;
        }

        // The part of a land with all its towns and headquarters in the shape of the whole, so that signs of this size stay inside a chart of that width.
        static Rect Battleground(Vale layout,float sign)
        {
            Vector2 low=layout.homes[0],high=low,size=new(layout.Size.Width,layout.Size.Height);
            foreach (var home in layout.homes) (low,high)=(Vector2.Min(low,home),Vector2.Max(high,home));
            foreach (var town in layout.towns) (low,high)=(Vector2.Min(low,town.point),Vector2.Max(high,town.point));
            var span=high-low;
            float share=Mathf.Min(1,Mathf.Max(span.x/size.x/(1-sign),span.y/size.y/(1-sign*size.x/size.y)));
            var part=size*share;
            return new Rect(Vector2.Max(Vector2.zero,Vector2.Min((low+high-part)*.5f,size-part)),part);
        }

        // A land with its towns and headquarters. A battle that waits shows who held each town, the choice of a land none.
        void DistrictChart(Rect box,Vale layout,MatchRules rules,IReadOnlyList<int> owners=null,bool dim=false,Signs towns=Signs.Middle)
        {
            var part=Battleground(layout,Cell(towns)/box.width);
            PreviewSurvey(box,dim ? new Color32(126,132,136,255) : new Color32(218,220,218,255),layout,part);
            float clear=opacity;
            if (dim) opacity*=.75f;
            var inside=Grow(box,-Cell(towns)*.5f);
            Vector2 Pin(Vector2 at) => Vector2.Max(inside.min,Vector2.Min(inside.max,
                new(box.x+box.width*(at.x-part.x)/part.width,box.yMax-box.height*(at.y-part.y)/part.height)));
            for (int i=0;i<rules.TeamCount;i++)
            {
                int side=MatchRules.SideAt(i);
                var center=Pin(Skirmish.Home(layout,side));
                if (PreviewingBattle && (rules.Mode==BattleMode.Conquest || rules.Mode==BattleMode.Holdout && side==1))
                {
                    float pulse=Mathf.Repeat(play.MenuTime*.55f,1);
                    Dot(center,23+pulse*15,Fade(white,.9f*(1-pulse)),true);
                }
                var tint=rules.Hostile(side,BriefingSide) ? enemyMark : friendlyMark;
                Dot(center,Cell(towns),ink);
                Sign("hq",center,Signs.Small,tint);
            }
            var district=layout.towns;
            int count=rules.TownCount(layout);
            if (rules.Deadline>0)
            {
                var goal=Pin(rules.Contest.Pickup ? layout.home : district[district.Length-1].point);
                for (int i=0;i<(rules.Contest.Pickup ? 1 : count-1);i++)
                {
                    var from=Pin(district[i+rules.FirstTown].point);
                    var direction=(goal-from).normalized;
                    var end=goal-direction*16;
                    Trace(from,end,Fade(white,.75f),2);
                    ArrowHead(end,direction,white,7);
                }
            }
            for (int i=0;i<count;++i)
            {
                var center=Pin(district[i+rules.FirstTown].point);
                if (PreviewingBattle) TownSign(i,center,towns,owners==null || owners[i]==0 ? 0 : MatchRules.SideAt(owners[i]-1),BriefingSide,
                    goal:rules.Contest.EndsAtGate && i==count-1);
                else TownDiamond(i,center,towns);
            }
            opacity=clear;
        }

        static readonly Action[] titleLinks=System.Array.FindAll(new[]{Action.Deploy,Action.Setup,Action.Training,Action.Lan,
            Action.Guide,Action.Options,Action.Quit,Action.WhatsNew},action=>action!=Action.Lan || LanLink.Supported);
        static readonly Action[] browserLinks={Action.Deploy,Action.Setup,Action.Training,Action.Guide,Action.Options,Action.WhatsNew};
        static readonly Action[] pauseLinks={Action.Back,Action.Options,Action.Guide,Action.ToggleHud,Action.Restart,Action.Leave};
        static readonly Action[] concedeLinks={Action.Back,Action.Options,Action.Guide,Action.ToggleHud,Action.Restart,Action.GiveUp,Action.Leave};
        static readonly Action[] lanLinks={Action.Back,Action.Options,Action.Guide,Action.ToggleHud,Action.Leave};
        static readonly Action[] mainLinks=Application.platform==RuntimePlatform.WebGLPlayer ? browserLinks : titleLinks;
        static readonly Action[] firstLinks=mainLinks.Append(Action.Summaries).ToArray();
        static readonly Action[] replayLinks=mainLinks.Append(Action.WatchBattle).ToArray();
        static readonly Action[] firstReplayLinks=firstLinks.Append(Action.WatchBattle).ToArray();
        Action[] MenuLinks => play.Menu==Panel.Main
            ? play.HasLastBattle ? play.Prefs.OffersSummaries ? firstReplayLinks : replayLinks
                : play.Prefs.OffersSummaries ? firstLinks : mainLinks
            : play.Lan.Active ? lanLinks : play.CanGiveUp ? concedeLinks : pauseLinks;
        internal int MenuFocus;
        bool UpdateWaits => play.Updates.State is DesktopUpdate.Phase.Available or DesktopUpdate.Phase.Downloading or DesktopUpdate.Phase.Ready;
        // A battle that waits takes the place of a new one, an update that waits the place of the news. Leaving asks
        // only when something would be lost.
        bool WarFirst => play.Menu==Panel.Main && play.War.Active;
        int MenuCount => MenuLinks.Length+(WarFirst ? 1 : 0);
        Action MenuLink(int index) => WarFirst && index==0 ? Action.War : MenuLinks[index-(WarFirst ? 1 : 0)] switch
        {
            Action.Deploy when play.OpenBattle!=null=>Action.Continue,
            Action.WhatsNew when UpdateWaits=>Action.Updates,
            Action.Leave when play.BattleKept=>Action.Main,
            var link=>link
        };
        internal Action FocusedMenuAction => MenuLink(MenuFocus);
        bool Lit(Action action) => FocusedMenuAction==action;
        int MenuLinkId(Action action) => action==Action.Training && play.Training.Completed==play.Training.Count ? 1 : 0;

        internal void NavigateMenu(int step)
        {
            if (play.Menu==Panel.Lan && step!=0) MoveLanChoice(step);
            else if (play.Menu==Panel.Lan) MenuStep(0);
            else if (step==0) play.Act(FocusedMenuAction,MenuLinkId(FocusedMenuAction));
            else MenuFocus=(MenuFocus+step+MenuCount)%MenuCount;
        }

        string Objective(MatchRules rules,Vale layout) => rules.ObjectiveFor(BriefingSide,layout);

        // Where a line of its own says how, the goal is only what to do.
        string Goal(MatchRules rules,Vale layout) => rules.Towns ?
            Join("Hold the most towns and reach ",Number(rules.TownTarget)," first.") : rules.FirstGoal ?? Objective(rules,layout);

        readonly Dictionary<(BattleMode,int,int,District),string> details=new();
        string ObjectiveDetail(MatchRules rules,Vale layout)
        {
            var key=(rules.Mode,rules.TownTarget,BriefingSide,layout.Id);
            return details.TryGetValue(key,out var text) ? text : Store(details,key,rules.Contest.Detail(rules,BriefingSide,layout));
        }

        // Normal-speed computer matches, rounded from medians of 28, just under 60 and 75 minutes.
        // For pairs the estimate comes from 67% finishing within an hour.
        const string NoLimit="No limit";
        string ConquestTime(MatchRules rules,float room=DeskWidth-2*DeskPad)
        {
            if (rules.Pairs) return "Usually about 45 min";
            if (rules.TeamCount==2) return "Usually about 30 min";
            if (rules.TeamCount==3) return "Usually about an hour";
            const string longGame="Usually about 75 min, often over 2 hours";
            return Length(NoLimit,Letters.Body)+Gap+Length(longGame,Letters.Body,Type.Heavy)<=room
                ? longGame : "~75 min, often over 2h";
        }

        string BattleLine(MatchRules rules) => rules.Contest.Sandbox ? rules.Contest.Title : rules.Mode==BattleMode.Conquest ?
            Join(rules.Contest.Title," · ",ConquestTime(rules)) :
            Join(rules.Contest.Title,", ",rules.Towns ? Phrase("{0} points",rules.TownTarget) : Phrase("{0} minutes",rules.Minutes));
        string BattleTime(MatchRules rules,int minute) => Join(rules.Contest.Title,", ",minute==0 ? "first minute" :
            minute==1 ? "1 minute in" : Phrase("{0} minutes in",minute));

        readonly Dictionary<District,Vale> surveys=new();
        Vale SurveyOf(District id) => id==play.SelectedDistrict ? play.SelectedLayout :
            surveys.TryGetValue(id,out var survey) ? survey : surveys[id]=Vale.Load(id);

        // The battle behind a pause, with its time or what the pause means for the others.
        Rect ThisBattle()
        {
            var lan=play.Lan;
            var rules=Game.Rules;
            var layout=Game.Map.Layout;
            var line=!lan.Active ? BattleTime(rules,Game.Ticks/(60*Production.TicksPerSecond)) :
                lan.VoteId!=0 ? Join(VoteQuestion,lan.MyVote==0 ? " Go back to vote." : " You have voted.") :
                play.Paused ? "Paused for everyone." : "The battle goes on while this menu is open.";
            var card=new Rect(Edge,h-Edge-CardHeight,CardWidth,CardHeight);
            Dusk(180,h,SmallPage?640:700,300);
            PanelPlate(card,desk,false);
            DistrictChart(Grow(card,-6),layout,rules);
            Text(layout.Name,card.xMax+Edge,card.y+13,Letters.Head,white,Type.Heavy);
            Text(line,card.xMax+Edge,card.y+41,Letters.Body,white);
            float x=card.xMax+Edge,cy=card.y+80;
            if (rules.Towns) ScoreLine(x,cy,rules,Game.Viewer);
            else Text(Objective(rules,Game.Map.Layout),x,cy,Letters.Body,white);
            return card;
        }

        // Ours first in ice, then everyone we fight.
        void ScoreLine(float x,float cy,MatchRules rules,int viewer)
        {
            const float apart=10;
            const Letters tall=Letters.Head;
            int ours=rules.Alliance(viewer);
            for (int i=-1;i<rules.Parties;i++)
            {
                int party=i<0 ? ours : MatchRules.SideAt(i);
                if (i>=0 && party==ours) continue;
                string points=Number(Game.Score(party));
                float width=Length(points,tall,Type.Heavy);
                bool last=party!=ours && rules.Parties==2;
                float after=PartyFlags(rules,party,last ? x+width+apart : x,cy,30);
                Text(points,last ? x : after+apart,cy,tall,party==ours ? friendlyMark : OpponentTint(party,ours,enemyMark),Type.Heavy);
                x=after+apart+width+Edge;
            }
        }

        void MenuPage()
        {
            CampBackdrop();
            if (play.Menu==Panel.Main)
            {
                if (play.Seeking) SeekProgress();
                else TitlePage();
                return;
            }
            Dusk(w-(SmallPage?190:230),h+20,SmallPage?520:560,210,.96f);
            var card=ThisBattle();
            var go=new Rect(card.xMax+Edge,card.yMax-PlayHeight,176,PlayHeight);
            Button(go,play.Lan.Active || play.Paused ? "Back to field" : "Resume",Action.Back,Lit(Action.Back),key:"Enter");
            Marks();
            PageTitle(!play.Lan.Active ? "Paused" : play.Lan.Versus ? "Multiplayer versus" : "Multiplayer co-op");
            if (play.Lan.Active) FriendControls(2*Edge+ControlHeight,DeskWidth);
        }

        void TitlePage()
        {
            Wordmark();
            float row=Points(48,40),gap=Points(8,4),pad=Points(12,8),width=Points(360,268);
            float right=w-Edge,bottom=h-Edge,x=right-width,half=(width-gap)/2;
            var open=play.OpenBattle;
            var rules=open?.Rules ?? play.Setup;
            var land=open!=null ? SurveyOf(open.Map) : play.SelectedLayout;

            void Link(Rect box,Action action,string sign,string word,string help=null)
            {
                bool hot=MenuHit(box,action,MenuLinkId(action),help ?? word,action==Action.Guide ? Shortcut(action) : null);
                bool lit=Lit(action);
                Plate(box,hot ? smokeHot : smoke,lit ? friendlyMark : rim);
                float size=Cell(Signs.Middle),cx=word==null ? box.center.x : box.x+pad+size/2;
                Sign(sign,new Vector2(cx,box.center.y),Signs.Middle,lit ? friendlyMark : white);
                if (word!=null)
                    Text(word,cx+size/2+gap,box.center.y,Letters.Body,white,max:box.width-size-pad*2-gap);
            }

            float tools=right;
            if (mainLinks.Contains(Action.Quit))
            {
                Link(new Rect(tools-row,Edge,row,row),Action.Quit,"quit",null,"Quit");
                tools-=row+gap;
            }
            Link(new Rect(tools-row,Edge,row,row),Action.Options,"settings",null,"Settings");
            Version(tools-row-gap);
            Link(new Rect(x,bottom-row,half,row),Action.Training,"learn","Learn to play","A guided battle");
            Link(new Rect(right-half,bottom-row,half,row),Action.Guide,"guide","Field guide","The mouse and the marks");
            bottom-=row+gap;
            bool lan=mainLinks.Contains(Action.Lan);
            Link(new Rect(x,bottom-row,lan ? half : width,row),Action.Setup,"flag",open!=null ? "New battle" : Dense ? "Setup" : "Change battle");
            if (lan) Link(new Rect(right-half,bottom-row,half,row),Action.Lan,"together","Multiplayer");
            bottom-=row+gap;

            float line=Tall(Letters.Small)+gap,head=Tall(Letters.Head)+gap;
            float high=2*pad+2*line+head+gap+row;
            var card=new Rect(x,bottom-high,width,high);
            if (WarFirst) WarEntry(new Rect(x,card.y-gap-row*1.5f,width,row*1.5f));
            Plate(card,smoke,rim);
            float left=x+pad,y=card.y+pad,room=width-2*pad;
            Text(open!=null ? "BATTLE IN PROGRESS" : WarFirst ? "SINGLE BATTLE" : "NEXT BATTLE",left,y+line/2,Letters.Small,paper);
            y+=line;
            if (open!=null)
            {
                var time=Minutes(open.Tick/Production.TicksPerSecond);
                Text(time,right-pad,y+head/2,Letters.Body,paper,align:Align.Right);
                room-=Length(time,Letters.Body)+gap;
            }
            Text(land.Name,left,y+head/2,Letters.Head,white,Type.Heavy,max:room);
            y+=head;
            string detail=open!=null && rules.Towns ? Join(rules.Contest.Title," · ",Join(Number(open.Score),
                rules.Parties>2 ? " to best rival " : " to ",Number(open.OpponentScore))) : BattleLine(rules);
            Text(detail,left,y+line/2,Letters.Small,paper,max:width-2*pad);
            var action=open==null ? Action.Deploy : Action.Continue;
            var go=new Rect(left,bottom-pad-row,width-2*pad,row);
            bool hot=MenuHit(go,action,help:open==null ? "Play" : "Continue",key:Lit(action) ? "Enter" : null);
            Plate(go,hot ? white : WarFirst ? smokeHot : friendlyMark,Lit(action) ? white : rim);
            var goText=WarFirst && !hot ? white : ink;
            Sign("play",new Vector2(go.x+row/2,go.center.y),Signs.Middle,goText);
            Text(open==null ? "Play" : "Continue",go.center.x,go.center.y,Letters.Head,goText,align:Align.Center);
            if (MenuHit(new Rect(x,card.y,width,go.y-card.y),open==null ? Action.Setup : action,
                help:open==null ? "Change the battle" : "Go on with this battle")) Border(card,rimLit);

            var last=new Rect(Edge,h-Edge-row,half,row);
            if (play.HasLastBattle) Link(last,Action.WatchBattle,"play","Last battle");
            var problem=play.ReplayError ?? play.BattleProblem;
            if (problem!=null)
            {
                last.y-=row+gap;
                last.width=Mathf.Min(x-Edge-gap,Length(problem,Letters.Body)+pad*2);
                Plate(last,desk,rim);
                Text(problem,last.x+pad,last.center.y,Letters.Body,white,max:last.width-2*pad);
            }
            if (play.Prefs.OffersSummaries) Summaries(last);
        }

        bool summariesSaid;
        // Said once, on the very first start, over the battle it is about. Nothing is sent before it was seen.
        void Summaries(Rect card)
        {
            float line=Tall(Letters.Body)+8;
            var row=new Rect(card.x,card.y-Gap-3*line-12,Mathf.Max(DeskWidth+82,
                Length("They hold the result, settings, game version, speed and faults.",Letters.Body)+28),3*line+12);
            PanelPlate(row,desk,false);
            bool on=play.Prefs.Diagnostics.Value==Preferences.Share,lit=Lit(Action.Summaries);
            if (MenuHit(row,Action.Summaries) || lit) Paint(row,Fade(friendlyMark,.07f));
            if (lit) Block(row.x,row.y,2,row.height,friendlyMark);
            Text("These reports help us fix the game and make it fair.",row.x+14,row.y+6+line*.5f,Letters.Body,white,Type.Heavy);
            Text("They hold the result, settings, game version, speed and faults.",row.x+14,row.y+6+line*1.5f,Letters.Body,paper);
            Text("No names. You can change this in Settings, Gameplay.",row.x+14,row.y+6+line*2.5f,Letters.Body,muted);
            Text(on ? "On" : "Off",row.xMax-68,row.y+6+line*.5f,Letters.Body,white,Type.Heavy,Align.Right);
            Switch(new Rect(row.x,row.y,row.width-14,12+line),on,Action.Block,0);
            summariesSaid|=!Veiled;
        }

        // The first battle begins. True where the title said it and the player left the switch as it stood.
        internal bool EndSummaries()
        {
            if (!summariesSaid) return false;
            play.Prefs.OffersSummaries=summariesSaid=false;
            return !play.Prefs.Diagnostics.Chosen;
        }

        // The words of a menu stand like the orders of the battle: a sign, and its name under it.
        void Marks()
        {
            float right=w-Edge,top=h-Edge-60;
            for (int i=MenuLinks.Length-1;i>0;i--)
            {
                var action=MenuLink(i);
                var (sign,word)=action switch
                {
                    Action.Guide=>("guide","Field guide"),
                    Action.Options=>("settings","Settings"),
                    Action.Restart=>("restart","Restart"),
                    Action.GiveUp=>("flag","Give up"),
                    Action.ToggleHud=>("eye","Hide interface"),
                    Action.Quit=>("quit","Quit"),
                    Action.Main=>("quit","Save and leave"),
                    _=>("quit","Leave")
                };
                float width=Length(word,Letters.Body);
                var box=new Rect(right-width-Gap,top-4,width+2*Gap,68);
                bool hot=MenuHit(box,action,MenuLinkId(action),action==Action.Guide ? "The mouse and the marks" : null,action==Action.Guide ? Shortcut(action) : null),lit=Lit(action);
                if (hot) Paint(box,raised);
                if (lit) Block(box.x,box.yMax-2,box.width,2,friendlyMark);
                var tint=lit ? friendlyMark : white;
                Sign(sign,new Vector2(box.center.x,top+17),Signs.Middle,tint);
                Text(word,box.center.x,top+51,Letters.Body,tint,align:Align.Center);
                right-=width+(SmallPage?28:36);
            }
        }

        // The version leads to what is new in it. An update that waits says so in the same place.
        void Version(float right)
        {
            bool waits=UpdateWaits;
            var action=waits ? Action.Updates : Action.WhatsNew;
            string text=waits ? "Update" : play.Updates.Installed;
            float width=Length(text,Letters.Body,Type.Heavy);
            var box=new Rect(right-width-Gap,Edge,width+2*Gap,ControlHeight);
            Dusk(w,0,220,110,.6f);
            bool hot=MenuHit(box,action,help:waits ? Join(GameName+" ",play.Updates.Version," is here") : "What's new"),lit=Lit(action);
            if (hot) Paint(box,raised);
            if (lit) Block(box.x,box.yMax-2,box.width,2,friendlyMark);
            if (waits || play.Updates.NewsPending) Dot(new Vector2(box.x-6,box.center.y),7,friendlyMark);
            Text(text,right,box.center.y,Letters.Body,waits || lit ? friendlyMark : hot ? white : paper,Type.Heavy,Align.Right);
        }

        static readonly (string topic,int picture,string title,string first,string second,string third)[] news =
        {
            ("Highlights",Blueprint.Of(Works.Outpost).Picture,"Clearer orders and a smarter enemy",
                "Aim a move to see the way, in red where the enemy can fire.",
                "Enemy commanders bring an army of their own.",
                "Hedges hide soldiers, and crews and veterans have names."),
            ("Helicopters",Picture(Role.Apache),"Fly in and fly out",
                "Build a helipad, then buy an attack or a transport helicopter.",
                "Right-click a squad to pick it up anywhere in the field.",
                "Fly along with an attack helicopter and fire its gun yourself."),
            ("Driving",Picture(Role.Tank),"Drive and fire it yourself",
                "Select an armed vehicle and press U to take the wheel.",
                "The view is steadier, and your own smoke clears sooner.",
                "Press U again to give it back to the crew."),
            ("Replays",Blueprint.Of(Works.ForwardBase).Picture,"Fight on from any moment",
                "Watch a finished solo battle from the report.",
                "Choose Fight from here to take it over at that moment.",
                "Click a fallen soldier on the roll to see how it happened."),
            ("LAN",Blueprint.Of(Works.Relay).Picture,"Co-op, split armies or free-for-all",
                "Up to four players can share an army or each lead their own.",
                "The host picks the armies. The computer plays the free ones.",
                "Press F5 to look for games again, or paste the host's address."),
            ("Training",Bust(Role.Line),"Learn in a battle",
                "Learn to play has eight short lessons in one battle.",
                "You take a town, use a house, stop a tank and call supplies.",
                "You can go back to any lesson in the field guide."),
            ("Building",Blueprint.Of(Works.Trench).Picture,"Dig a trench where you want it",
                "Choose Trench and drag a line. Your digger goes there and digs.",
                "Right-click the line with infantry and they help.",
                "Click its sign to find the diggers or to cancel."),
            ("Recruiting",Bust(Role.Line),"What to recruit first",
                $"A bunkhouse has {Blueprint.Of(Works.Bunkhouse).Beds} beds, so trucks can bring more recruits.",
                "When every bed is taken, trucks bring more supplies instead.",
                "Point at Convoy to see what the next truck brings."),
            ("Updates",Blueprint.Of(Works.Relay).Picture,"Smaller downloads",
                "An update only downloads what has changed.",
                "The game picks the smallest download by itself.",
                "Choose Install and restart when you're ready."),
            ("Transport",Picture(Role.IFV),"Move squads by vehicle",
                "Right-click a friendly vehicle to stop it and board.",
                "Select a squad inside to tell it where to go once it is out.",
                "Choose Unload to get everyone out.")
        };

        internal int NewsIndex { get; private set; }
        internal int NewsPicture => news[NewsIndex].picture;

        internal void SelectNews(int index)
        {
            if ((uint)index<news.Length) NewsIndex=index;
        }

        internal void MoveNews(int step) => SelectNews((NewsIndex+step+news.Length)%news.Length);

        static readonly string[] releaseTabs={"What's new","Updates"};
        static readonly Action[] releaseActions={Action.WhatsNew,Action.Updates};
        static readonly int[] noIds=new int[2];

        void ReleasePage()
        {
            bool notes=play.Menu==Panel.WhatsNew;
            CampBackdrop();
            var item=news[NewsIndex];
            float inner=DeskWidth-2*DeskPad,line=ControlHeight-4;
            float body=notes ? 88+Lines(0,0,default)+news.Length/2*line+DeskPad : UpdateHeight;
            var desk=Desk(Gap+TabHeight+body);
            var tabs=new Rect(desk.x,desk.y+Gap,desk.width,TabHeight);
            Tabs(tabs,releaseTabs,releaseActions,noIds,notes?0:1,play.Installer.Busy?1:0);
            float x=desk.x+DeskPad,y=tabs.yMax+DeskPad;
            PageTitle(Join(GameName+" ",play.Updates.Installed));
            if (!notes) { UpdatePage(new Rect(x,y,inner,desk.yMax-DeskPad-y)); return; }

            Portrait(NewsPicture,desk.xMax-DeskPad-56,y,56,NewsPicture==Picture(Profile.FieldBus)
                ? Faction.FreeTowns : BriefingRules.FactionFor(BriefingSide));
            Text(item.title,x,y+28,Letters.Head,white,Type.Heavy,max:inner-56-DeskPad);
            y+=70+Lines(x,y+70,paper);
            Block(desk.x,y,desk.width,Hairline,fieldRule);
            for (int i=0;i<news.Length;i++)
            {
                var box=new Rect(desk.x+Gap+i%2*(DeskWidth*.5f-Gap),y+Gap+i/2*line,DeskWidth*.5f-Gap,line);
                Topic(box,news[i].topic,i==NewsIndex,Action.NewsTopic,i);
            }

            float Lines(float left,float top,Color32 tint)
            {
                float height=0;
                foreach (string sentence in new[]{item.first,item.second,item.third})
                    height+=Paragraph(sentence,left,top+height,inner,Letters.Body,tint)+10;
                return height+2;
            }
        }

        string UpdateSize(float bytes)
        {
            if (bytes<1000) return Phrase("{0} B",Mathf.RoundToInt(bytes));
            if (bytes<1e6f) return Phrase("{0} KB",Mathf.RoundToInt(bytes/1000));
            int tenths=Mathf.RoundToInt(bytes/1e5f);
            return tenths>=1000 ? Phrase("{0} MB",tenths/10) : Join(Number(tenths/10),".",Number(tenths%10)," MB");
        }

        // An update and the way to it: what waits, how far it has come, and one button.
        const float UpdateHeight=330;
        void UpdatePage(Rect page)
        {
            var check=play.Updates;
            var installer=play.Installer;
            var state=check.State;
            bool disabled=state==DesktopUpdate.Phase.Disabled;
            bool available=state==DesktopUpdate.Phase.Available;
            bool download=state==DesktopUpdate.Phase.Downloading;
            bool ready=state==DesktopUpdate.Phase.Ready;
            var (received,progress,percent)=check.Progress;
            bool paused=available && received>0;
            if (installer.Busy) percent=(int)(100*(progress=installer.Progress));
            bool transfer=download || paused || installer.Busy;
            bool verifying=check.Verifying;
            int retry=check.RetrySeconds;
            float x=page.x,y=page.y,width=page.width;
            string status=installer.Busy ? installer.Status : retry>0 ? Join("Retrying in ",TimeLabel.Seconds(retry)) :
                verifying ? "Verifying update" : paused ? "Download paused" : state switch
            {
                DesktopUpdate.Phase.Checking => "Checking for updates",
                DesktopUpdate.Phase.Current => "You're up to date",
                DesktopUpdate.Phase.Available => Join(GameName+" ",check.Version," is available"),
                DesktopUpdate.Phase.Downloading => Join("Downloading ",check.Version),
                DesktopUpdate.Phase.Ready => Join(GameName+" ",check.Version," is ready"),
                DesktopUpdate.Phase.Failed => "The update didn't work",
                _ => SavedOptions.Check ? "This test version has no updates" : "This version can't update itself"
            };
            Text(status,x,y+14,Letters.Head,white,Type.Heavy,max:transfer?width-70:width);
            if (transfer) Text(Phrase("{0}%",percent),page.xMax,y+14,Letters.Head,friendlyMark,Type.Heavy,Align.Right);
            float rate=check.BytesPerSecond;
            string left=null;
            if (download && !verifying && retry==0 && rate>0 && received<check.Size)
            {
                float seconds=(check.Size-received)/rate;
                left=seconds<60 ? Join("About ",TimeLabel.Seconds(Mathf.CeilToInt(seconds))," left") :
                    Phrase("About {0} min left",Mathf.RoundToInt(seconds/60));
            }
            string note=installer.Restarting ? GameName+" will reopen by itself." :
                installer.Busy ? "Your game stays open while the update is prepared." :
                ready ? "The game closes and reopens. Your previous version is kept as a backup." :
                transfer ? left==null ? UpdateAmount(received,check.Size) : Join(UpdateAmount(received,check.Size),". ",left,".") :
                verifying ? "Checking the saved download." :
                available && check.SavedBytes>0 ? Join(UpdateSize(check.Size)," to download instead of ",UpdateSize(check.Size+check.SavedBytes),".") :
                available ? Join(UpdateSize(check.Size)," to download. Install when you're ready.") :
                disabled ? "Download the full game for your computer and extract it to a new folder." :
                state==DesktopUpdate.Phase.Failed ? null : "The game looks for new versions when you open it.";
            y+=38;
            if (transfer || ready)
            {
                Block(x,y,width,3,Fade(white,.24f));
                Block(x,y,width*progress,3,friendlyMark);
                y+=18;
            }
            y+=Paragraph(note,x,y,width,Letters.Body,paper);
            // The version that saved a battle is the only one that can go on with it.
            if (play.BattleAtRisk is BattleResume risk)
                y+=Paragraph(Join("Updating ends your open battle in ",Vale.Title(risk.Map),risk.Minute>0 ? Phrase(", minute {0}.",risk.Minute) : "."),x,y+Gap,width,Letters.Body,white)+Gap;
            // A rollback and a failed check can coexist, even with no connection.
            y+=Paragraph(installer.Error,x,y,width,Letters.Body,white);
            Paragraph(check.Error,x,y,width,Letters.Body,white);

            var go=new Rect(x,page.yMax-PlayHeight,width,PlayHeight);
            var row=new Rect(x,go.y-14-ControlHeight,width,ControlHeight);
            if (installer.Busy) { Button(go,"Cancel",Action.Back,key:"Esc"); return; }
            if (!disabled)
            {
                Text("Download updates automatically",x,row.center.y,Letters.Body,muted);
                Switch(row,installer.Auto,Action.AutoDownload,0);
            }
            bool act=!disabled && state!=DesktopUpdate.Phase.Checking;
            float releases=act ? 150 : width;
            Button(new Rect(x,go.y,releases,PlayHeight),"View releases",Action.ReleasePage);
            if (act) Button(new Rect(x+releases+Gap,go.y,width-releases-Gap,PlayHeight),ready?"Install and restart":
                available ? paused?"Resume download":"Download" : download?"Pause download":"Check again",
                Action.GetUpdate,!download,(int)state,download?null:"Enter");
        }

        string UpdateAmount(long received,long size) => Join(UpdateSize(received)," of ",UpdateSize(size));

        // On or off at the end of a line. The whole line can be pressed.
        void Switch(Rect row,bool on,Action action,int id)
        {
            bool hot=action!=Action.Block && Hitbox(row,action,id:id);
            var track=new Rect(row.xMax-44,row.center.y-11,44,22);
            Dot(new Vector2(track.x+11,track.center.y),22,on?friendlyMark:hot?keyline:steel);
            Dot(new Vector2(track.xMax-11,track.center.y),22,on?friendlyMark:hot?keyline:steel);
            Block(track.x+11,track.y,22,22,on?friendlyMark:hot?keyline:steel);
            Dot(new Vector2(on?track.xMax-11:track.x+11,track.center.y),16,on?ink:white);
        }

        // The flags of everybody in a party, side by side. Gives back where they end.
        float PartyFlags(MatchRules rules,int party,float x,float centerY,float width)
        {
            for (int i=0;i<rules.TeamCount;i++)
            {
                int side=MatchRules.SideAt(i);
                if (rules.Hostile(side,party)) continue;
                ArmyFlag(rules.FactionFor(side),x,centerY,width);
                x+=width+FlagGap;
            }
            return x-FlagGap;
        }

        void ArmyFlag(Faction faction,float x,float centerY,float width,float strength=1)
        {
            int n=(int)faction;
            // Every flag is drawn three by two. The American one is longer and gives up the ends of its stripes.
            var src=new Rect(1708+n%2*176,832+n/2*176,n==0?120:150,n==0?80:100);
            float height=width*2/3;
            var flag=new Rect(x,centerY-height*.5f,width,height);
            Block(x-1,flag.y-1,width+2,height+2,Fade(ink,strength));
            Paint(flag,Fade(white,strength),src);
        }

        // What an army does best, what it pays for that, and one thing to know once the battle runs.
        (string strength,string weakness,string tip) ArmyFacts(Faction faction)
        {
            string tank=Profile.Roster[(int)Role.Tank].OrderName(faction);
            var rockets=Profile.Roster[(int)Role.Katyusha];
            return faction switch
            {
                Faction.Union => (Join(tank," tanks shoot down incoming missiles"),"Its tanks cost more than anyone else's",
                    "Your crews build faster near supplies."),
                Faction.Frontier => (Join(rockets.OrderName(faction)," launchers fire ",Number(rockets.MissionRounds)," rockets in one salvo"),
                    Join(tank," tanks reverse very slowly"),"Your loaded trucks give first aid and radio when parked off the road."),
                Faction.FreeTowns => ("The cheapest rifle squads and tanks",Join("Old ",tank," tanks with thinner armor"),
                    "Your command bus carries three squads of volunteers."),
                Faction.China => ("Mortars and howitzers on wheels","No rocket artillery",
                    Phrase("Your lookouts cost {0} fewer supplies.",Skirmish.FieldJob.Of(FieldOp.Observation).Price(Faction.Union)-Skirmish.FieldJob.Of(FieldOp.Observation).Price(faction)))
            };
        }

        const float ManHeight=168, ManLine=136;
        // A soldier of the army stands on a line over its flag and name.
        void Soldier(Rect cell,Faction faction,string name,bool on,bool hot)
        {
            Plate(cell,hot?smokeHot:smoke,on?rimLit:rim);
            TeamArt(Profile.Find(Role.Line),new Rect(cell.x+4,cell.y+4,cell.width-8,ManLine-8),faction);
            Text(name,cell.center.x,cell.yMax-15,Letters.Body,on?white:paper,Type.Heavy,Align.Center,max:cell.width-4);
        }

        static readonly string[] difficulties=System.Enum.GetNames(typeof(Difficulty));
        // All of them, the usual one first.
        static readonly BattleMode[] setupModes=((BattleMode[])System.Enum.GetValues(typeof(BattleMode))).OrderBy(mode=>mode!=BattleMode.TownControl).ToArray();
        static readonly int[] modeIds=System.Array.ConvertAll(setupModes,mode=>(int)mode);
        static readonly string[] modeNames=System.Array.ConvertAll(setupModes,MatchRules.Title);
        static readonly Action[] pickMode={Action.ChangeMode}, noAction={Action.Block};
        (int preset,int selected) durationKey;
        int[] durationOptions;
        int[] DurationOptions(MatchRules rules)
        {
            var key=(preset:MatchRules.DefaultMinutes(rules.Mode),selected:rules.Minutes);
            if (key==durationKey) return durationOptions;
            // A saved or hosted battle can still use a previous preset.
            var minutes=new SortedSet<int> { 5,10,20,30,45,60,90,120,180,240,key.preset,key.selected };
            durationOptions=new int[minutes.Count];
            minutes.CopyTo(durationOptions);
            durationKey=key;
            return durationOptions;
        }
        static readonly int[] goalOptions={Town.Short,Town.Medium,Town.Standard,Town.Long};
        static readonly int[] armyCounts={2,3,4};
        static readonly int[] soloCounts={2,3,4,FieldGame.TwoPairs};
        static readonly string[] soloFormats={"1 vs 1","3-way","4-way","2 vs 2"};
        static readonly Action[] pickArmies={Action.SoloArmies};
        static readonly int[] stockOptions={100,200,300,MatchRules.DefaultSupplies(BattleMode.TownControl),500,1000,2000,5000,10000};

        // In words, since nobody weighs forty-six hundredths.
        static string Share(float part)
        {
            var (share,name)=(1f,"the same");
            foreach (var next in new[]{(.25f,"about a quarter of"),(1/3f,"about a third of"),(.5f,"about half"),(2/3f,"about two thirds of"),(.75f,"about three quarters of")})
                if (Mathf.Abs(next.Item1-part)<Mathf.Abs(share-part)) (share,name)=next;
            return name;
        }

        // What the computer plays with, said before the battle and not after it.
        static readonly string[] fairness=new string[System.Enum.GetValues(typeof(Difficulty)).Length];
        string FairLine(Difficulty rival) => fairness[(int)rival]??=string.Concat(
            "Each computer sees only what its soldiers report. On ",difficulties[(int)rival]," it gets ",
            MatchRules.SupplyFraction(rival)==1 ? "as much in units and supplies as you." : Share(MatchRules.SupplyFraction(rival))+" your units and supplies.");

        void BattleSetup()
        {
            var lan=play.Lan;
            var rules=lan.Lobby?lan.Rules:play.Setup;
            CampBackdrop();
            if (!lan.Lobby) { SoloDesk(rules); return; }
            int count=rules.TeamCount;
            float modeWidth=(modeNames.Length+2)*Gap;
            foreach (string name in modeNames) modeWidth+=Length(name,Letters.Body,Type.Heavy);
            float across=Mathf.Max(DeskWidth*SetupScale,modeWidth);
            float space=w-2*Edge-across-Gap;
            float width=Mathf.Min(count==2 ? 220 : 160,(space-(count-1)*Gap-(rules.Pairs?32:0))/count);
            float x=Edge;
            for (int i=0;i<count;i++,x+=width+Gap)
            {
                if (rules.Pairs && i==2) { Text("vs",x+12,h-Edge-15,Letters.Body,white,align:Align.Center); x+=32; }
                LobbyArmy(new Rect(x,h-Edge-ManHeight,width,ManHeight),MatchRules.SideAt(rules.Pairs ? i/2+i%2*2 : i));
            }
            BattleDesk(rules,lan.Hosting,across);
            float title=PageTitle("Lobby");
            if (lan.InviteNotice==null) ShareAddress(title+Edge);
            else FriendControls(2*Edge+ControlHeight,Mathf.Min(space,DeskWidth));
        }

        void DeploymentMap(Rect panel,Vale land,MatchRules rules,bool choose)
        {
            Plate(panel,smoke,rim);
            float row=Points(44,36);
            var box=Grow(panel,-Gap);
            if (choose)
            {
                float pitch=box.width/Land.All.Length;
                for (int i=0;i<Land.All.Length;i++)
                {
                    var entry=Land.All[i];
                    bool current=entry.Id==land.Id;
                    var tab=new Rect(box.x+i*pitch,box.y,pitch,row);
                    if (MenuHit(tab,Action.District,(int)entry.Id)) Paint(tab,fieldHover);
                    if (current) Block(tab.x,tab.yMax-2,pitch,2,friendlyMark);
                    Text(entry.Title,tab.center.x,tab.center.y,Letters.Body,current?white:plain,align:Align.Center,max:pitch-4);
                }
                box.yMin+=row+4;
            }
            box.yMax-=row;
            DistrictChart(box,land,rules,dim:true);
            float y=box.yMax+row/2;
            Sign("hq",new Vector2(box.x+16,y),Signs.Small,friendlyMark);
            Text(rules.Pairs?"Allied bases":"Your base",box.x+36,y,Letters.Small,paper);
            Sign("hq",new Vector2(box.center.x+12,y),Signs.Small,enemyMark);
            Text(rules.Parties>2 || rules.Pairs?"Enemy bases":"Enemy base",box.center.x+32,y,Letters.Small,paper);
        }

        void SoloDesk(MatchRules rules)
        {
            var land=play.SelectedLayout;
            float gap=Points(8,4),pad=Points(12,8);
            float width=Mathf.Min(w*.62f,Points(540,476)),height=Mathf.Min(h-2*Edge,Points(576,374));
            var panel=new Rect(w-Edge-width,h-Edge-height,width,height);
            float mapWidth=Mathf.Min(panel.x-Edge-gap,Points(464,348));
            float entry=Points(56,40);
            float mapHeight=Mathf.Min(h-2*Edge-Points(56,48)-entry-gap,mapWidth*.8f+Points(108,84));
            PageTitle("New battle");
            WarEntry(new Rect(Edge,h-Edge-mapHeight-gap-entry,mapWidth,entry));
            DeploymentMap(new Rect(Edge,h-Edge-mapHeight,mapWidth,mapHeight),land,rules,true);
            Plate(panel,smoke,rim);
            var content=Grow(panel,-pad);
            float y=content.y;
            Rect Row(float share)
            {
                var row=new Rect(content.x,y,content.width,content.height*share);
                y=row.yMax;
                return row;
            }
            var modes=Row(.09f);
            float words=0;
            foreach (string name in modeNames) words+=Length(name,Letters.Small,Type.Heavy);
            float x=modes.x,spare=(modes.width-words)/modeNames.Length;
            for (int i=0;i<setupModes.Length;i++)
            {
                float length=Length(modeNames[i],Letters.Small,Type.Heavy);
                var tab=new Rect(x,y-modes.height,length+spare,modes.height);
                x=tab.xMax;
                bool on=rules.Mode==setupModes[i],enabled=MatchRules.Supports(setupModes[i],rules.TeamCount);
                if (MenuHit(tab,enabled ? Action.ChangeMode : Action.Block,modeIds[i],enabled?null:"Choose two armies first")) Paint(tab,fieldHover);
                if (on) Block(tab.x,tab.yMax-2,tab.width,2,friendlyMark);
                Text(modeNames[i],tab.center.x,tab.center.y,Letters.Small,on?white:enabled?paper:muted,Type.Heavy,Align.Center,max:tab.width-4);
            }
            var task=Row(.095f);
            Sign("flag",new Vector2(task.x+16,task.center.y),Signs.Small,friendlyMark);
            var goal=halves.Fit(this,Goal(rules,land),task.width-44,Letters.Small);
            float split=string.IsNullOrEmpty(goal.second) ? 0 : Tall(Letters.Small)*.56f;
            Text(goal.first,task.x+36,task.center.y-split,Letters.Small,white,max:task.width-44);
            if (split>0) Text(goal.second,task.x+36,task.center.y+split,Letters.Small,white,max:task.width-44);
            Hitbox(task,Action.Block,ObjectiveDetail(rules,land));
            var format=Row(.09f);
            Text("ARMIES",format.x,format.center.y,Letters.Small,plain);
            format.xMin+=Length("ARMIES",Letters.Small)+gap;
            if (MatchRules.Supports(rules.Mode,3))
                Tabs(format,soloFormats,pickArmies,soloCounts,rules.Pairs ? 3 : rules.TeamCount-2);
            else Text("1 vs 1",format.xMax,format.center.y,Letters.Body,paper,align:Align.Right);
            var seats=Row(.215f);
            float step=(seats.width+gap)/rules.TeamCount;
            for (int i=0;i<rules.TeamCount;i++)
                SoloSeat(new Rect(seats.x+i*step,seats.y+4,step-gap,seats.height-4),rules,rules.Pairs?i/2+i%2*2:i);
            var opening=Row(.066f);
            Text("OPENING",opening.x,opening.center.y,Letters.Small,plain);
            StartChoices(Row(.141f));
            var note=Row(.063f);
            string advice=play.OpenBattle==null || rules.Contest.Sandbox ? startHints[(int)play.StartChoice] :
                Join("Deploying ends your open battle in ",Vale.Title(play.OpenBattle.Map),".");
            Text(advice,note.x,note.center.y,Letters.Small,paper,max:note.width);
            var settings=Row(.126f);
            Block(settings.x,settings.y,settings.width,Hairline,fieldRule);
            float quarter=settings.width/4;
            Rect Setting(int i)=>new(settings.x+i*quarter,settings.y,quarter,settings.height);
            if (rules.Deadline>0) PickValue(Setting(0),"Minutes",Number(rules.Minutes),Action.Duration,DurationOptions(rules),rules.Minutes);
            else if (rules.Towns) PickValue(Setting(0),"Goal",Join(Number(rules.TownTarget)," pts"),Action.TownGoal,goalOptions,rules.TownPreset,rules.LastGoal);
            else PickValue(Setting(0),"Time",NoLimit,Action.Block,null,0,rules.Contest.Sandbox?"Until you stop":ConquestTime(rules));
            if (rules.Contest.Sandbox) PickValue(Setting(1),"Placement","Free",Action.Block,null,0);
            else if (play.StartChoice==BattleStart.LastStand) PickValue(Setting(1),"Supplies","0",Action.Block,null,0);
            else PickValue(Setting(1),"Supplies",Number(rules.Supplies),Action.Stock,stockOptions,rules.Supplies);
            PickValue(Setting(2),"Difficulty",difficulties[(int)rules.Rival],Action.Rival,levelsOfPlay,(int)rules.Rival,FairLine(rules.Rival));
            // A storm opening has its weather already.
            var skies=SkyNames(land.Land);
            if (play.StartChoice==BattleStart.Storm) PickValue(Setting(3),"Weather",skies[(int)Sky.Foul],Action.Block,null,0);
            else PickValue(Setting(3),"Weather",skies[(int)rules.Sky],Action.Weather,skyOptions,(int)rules.Sky);
            var go=Row(.114f);
            go.yMin+=4;
            if (MyArmy.Solo(rules))
            {
                float widthArmy=(go.width-gap)/2;
                Button(new Rect(go.x,go.y,widthArmy,go.height),"My army",Action.OpenArmy);
                go.xMin+=widthArmy+gap;
            }
            Button(go,rules.Contest.Sandbox?"Open playground":"Deploy",Action.Deploy,true,key:"Enter");
            Sign("deploy",new Vector2(go.x+go.height/2,go.center.y),Signs.Middle,primaryKey.action==Action.Deploy?ink:white);
        }

        static readonly int[] levelsOfPlay=Enumerable.Range(0,difficulties.Length).ToArray();
        static readonly int[] skyOptions={(int)Sky.Drawn,(int)Sky.Clear,(int)Sky.Foul};
        static readonly string[] dustSkies={"Random","Clear","Dust"}, fogSkies={"Random","Clear","Fog"};
        static string[] SkyNames(Land land) => land.Desert ? dustSkies : fogSkies;
        void PickValue(Rect box,string name,string value,Action action,int[] choices,int selected,string help=null)
        {
            Text(Upper(name),box.center.x,box.y+box.height*.23f,Letters.Small,plain,align:Align.Center);
            Text(value,box.center.x,box.y+box.height*.57f,Letters.Body,white,Type.Heavy,Align.Center,max:box.width-8);
            if (choices==null) { Hitbox(box,Action.Block,help); return; }
            float step=(box.width-8)/choices.Length;
            for (int i=0;i<choices.Length;i++)
            {
                var cell=new Rect(box.x+4+i*step,box.y,step,box.height);
                int id=choices[i];
                string option=action==Action.Rival ? difficulties[id] : action==Action.Weather ? SkyNames(play.SelectedLayout.Land)[id] :
                    Number(action==Action.TownGoal ? Town.GoalFor(id,play.Setup.Parties) : id);
                bool hot=MenuHit(cell,action,id,help==null ? option : Join(option," · ",help));
                Dot(new Vector2(cell.center.x,cell.y+box.height*.86f),id==selected ? 10 : hot ? 8 : 5,id==selected?friendlyMark:hot?white:muted);
            }
        }

        void SoloSeat(Rect box,MatchRules rules,int seat)
        {
            int side=MatchRules.SideAt(seat);
            bool mine=seat==0,ally=!rules.Hostile(1,side);
            int choice=mine ? (int)rules.AlderFaction : play.ComputerNation(seat);
            bool any=choice==FieldGame.AnyOpponent;
            Plate(box,tileFace,rim);
            float pitch=box.width/(MatchRules.FactionCount+(mine?0:1)),height=box.height*.32f;
            var team=box;
            team.yMax-=height;
            string name=any ? "Random" : MatchRules.FactionName((Faction)choice);
            bool narrow=rules.TeamCount>2;
            float left=team.x+4;
            if (!any)
            {
                float size=Mathf.Min(team.width*(narrow?.45f:.44f),team.height*1.55f);
                TeamArt(Profile.Find(Role.Line),new Rect(left,team.y+2,size,team.height-4),(Faction)choice);
                left+=size+4;
            }
            float room=team.xMax-left-4;
            Text(mine?"YOU":ally?"ALLY":narrow?"ENEMY":"COMPUTER",left,team.y+team.height*.31f,Letters.Small,ally?friendlyMark:enemyMark,max:room);
            Text(name,left,team.y+team.height*.7f,narrow?Letters.Small:Letters.Body,white,Type.Heavy,max:room);
            for (int i=0;i<MatchRules.FactionCount+(mine?0:1);i++)
            {
                var flag=new Rect(box.x+i*pitch,team.yMax,pitch,height);
                int id=i==MatchRules.FactionCount ? FieldGame.AnyOpponent : i;
                var action=mine ? Action.ChooseFaction : Action.ChooseOpponent;
                string help="Random army";
                if (id>=0)
                {
                    var facts=ArmyFacts((Faction)id);
                    help=Join(MatchRules.FactionName((Faction)id)," · ",Join(facts.strength," · ",facts.weakness));
                }
                bool hot=MenuHit(flag,action,mine?id:FieldGame.ComputerFlag(seat,id),help);
                if (hot) Paint(flag,fieldHover);
                if (choice==id) Block(flag.x,flag.yMax-2,pitch,2,friendlyMark);
                if (id<0) Sign("question",flag.center,Signs.Small,white);
                else
                {
                    float wide=Mathf.Min(pitch-4,(height-6)*1.5f);
                    ArmyFlag((Faction)id,flag.center.x-wide/2,flag.center.y,wide,choice==id || hot?1:.7f);
                }
            }
        }

        // Where, how and against whom, on one plate over the button that starts it.
        void BattleDesk(MatchRules rules,bool edit,float across)
        {
            var lan=play.Lan;
            var layout=play.SelectedLayout;
            float inner=across-2*DeskPad;
            string goal=Goal(rules,layout),detail=ObjectiveDetail(rules,layout);
            // One line says what to do and one how. A long goal takes both.
            bool wide=Length(goal,Letters.Body,Type.Heavy)>inner;
            string foot=LobbyStatus;
            float said=Paragraph(foot,0,0,inner,Letters.Body,default);
            int rows=rules.AiMask==0 ? 5 : 6;
            float pitch=Mathf.Max(25,ParagraphPitch(Letters.Body));
            float copy=wide ? Paragraph(goal,0,0,inner,Letters.Body,default) : pitch+Paragraph(detail,0,0,inner,Letters.Body,default);
            float aim=Mathf.Max(71,copy+2*Gap);
            float under=TabHeight+aim+rows*ControlHeight+10, end=12+said+14+PlayHeight+DeskPad;
            // The name has its own strip. The chart over it keeps the shape of the land and gives way where the page is low.
            float step=(across-Gap)/Land.All.Length,strip=Points(28,20);
            float chart=Mathf.Min((step-Gap)*.8f,h-2*Edge-2*Gap-under-end-strip),map=chart+strip;
            var desk=Desk(2*Gap+map+under+end,across);
            float x=desk.x+DeskPad,y=desk.y+Gap;

            for (int i=0;i<Land.All.Length;i++)
            {
                var land=SurveyOf(Land.All[i].Id);
                var tile=new Rect(desk.x+Gap+i*step,y,step-Gap,map);
                bool on=layout.Id==land.Id,hot=edit && Hitbox(tile,Action.District,id:(int)land.Id);
                Paint(tile,tileFace);
                DistrictChart(new Rect(tile.center.x-chart/1.6f,y,chart/.8f,chart),land,rules,dim:!on && !hot,towns:Signs.Small);
                Text(land.Name,tile.center.x,tile.yMax-strip*.5f,Letters.Body,on || hot?white:paper,on?Type.Heavy:Type.Book,Align.Center);
                if (on) Border(tile,friendlyMark,2);
                else if (hot) Border(tile,Fade(white,.7f));
            }
            y+=map+Gap;

            if (ChoosingSeat) SeatChoices(new Rect(x,y,inner,under));
            else
            {
                int off=edit ? 0 : (1<<setupModes.Length)-1;
                for (int i=0;i<setupModes.Length;i++)
                    if (!MatchRules.Supports(setupModes[i],rules.TeamCount) || Skirmish.Contest.Of(setupModes[i]).Sandbox) off|=1<<i;
                Tabs(new Rect(desk.x,y,desk.width,TabHeight),modeNames,edit?pickMode:noAction,modeIds,System.Array.IndexOf(setupModes,rules.Mode),off);
                y+=TabHeight;
                float start=y+Mathf.Min(14,aim-copy-Gap);
                if (wide) Paragraph(goal,x,start,inner,Letters.Body,white);
                else
                {
                    Text(goal,x,start+pitch*.5f,Letters.Body,white,Type.Heavy);
                    Paragraph(detail,x,start+pitch,inner,Letters.Body,muted);
                }
                y+=aim;
                Rect Row() { var row=new Rect(x,y,inner,ControlHeight); y+=ControlHeight; return row; }
                Action Set(Action action) => edit ? action : Action.Block;
                StepRow(Row(),"Armies",Number(rules.TeamCount),armyCounts,rules.TeamCount,Set(Action.LanTeams));
                if (rules.Deadline>0) StepRow(Row(),"Minutes",Number(rules.Minutes),DurationOptions(rules),rules.Minutes,Set(Action.Duration));
                else if (rules.Towns) StepRow(Row(),"Points",Number(rules.TownTarget),goalOptions,rules.TownPreset,Set(Action.TownGoal));
                else
                {
                    string estimate=rules.Contest.Sandbox ? "Until you stop" : ConquestTime(rules,inner);
                    Debug.Assert(Length(NoLimit,Letters.Body)+Gap+Length(estimate,Letters.Body,Type.Heavy)<=inner,"Conquest estimate overlaps the time label");
                    StepRow(Row(),NoLimit,estimate,0,0,Action.Block);
                }
                StepRow(Row(),"Supplies",Number(rules.Supplies),stockOptions,rules.Supplies,Set(Action.Stock));
                StepRow(Row(),"Weather",SkyNames(layout.Land)[(int)rules.Sky],skyOptions,(int)rules.Sky,Set(Action.Weather));
                if (rules.AiMask!=0) StepRow(Row(),"Difficulty",difficulties[(int)rules.Rival],difficulties.Length,(int)rules.Rival,Set(Action.Rival));
                SeatingRow(Row());
            }

            var line=new Rect(desk.x,desk.yMax-end,desk.width,end);
            Paint(line,Fade(new Color32(10,21,27,255),.5f));
            Block(line.x,line.y,line.width,Hairline,fieldRule);
            var go=new Rect(x,desk.yMax-DeskPad-PlayHeight,inner,PlayHeight);
            Paragraph(foot,x,line.y+12,inner,Letters.Body,lan.Hosting && !LanCanStart ? white : paper);
            LobbyAction(go);
        }

        bool ChoiceFace(Rect box,Action action,int id,bool selected,string help=null)
        {
            bool hot=action!=Action.Block && Hitbox(box,action,help,id);
            Paint(box,hot?raised:selected?Fade(white,.13f):Fade(white,.05f));
            if (selected) Block(box.x,box.yMax-3,box.width,3,white);
            return hot;
        }
    }
}
