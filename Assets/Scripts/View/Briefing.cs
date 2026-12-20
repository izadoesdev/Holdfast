using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        bool CompactMenu => Scale<.9f;
        float MenuTextSize => CompactMenu?25:20;

        void Button(Rect box,string text,Action action,bool emphasis = false,int id = 0)
        {
            bool hot=Hitbox(box,action,id:id);
            if (emphasis) ActionBand(box,hot);
            else ControlFace(box,hot);
            float size=play.Menu is Panel.Setup or Panel.Guide or Panel.Options ? MenuTextSize : 20;
            Text(text,box.center.x-(emphasis?9:0),box.center.y,size,emphasis?ink:paper,Type.Heavy,Align.Center,
                max:box.width-(emphasis?50:13));
        }

        // The battlements identify the focused action even without color.
        void ActionBand(Rect box,bool hot)
        {
            Paint(box,hot?white:amber);
            float y=box.center.y;
            Block(box.xMax-32,y,19,6,ground);
            for (int i=0;i<3;i++) Block(box.xMax-32+i*7,y-6,5,6,ground);
        }

        void Wash(Rect box,byte left,byte right) =>
            Shade(box,Fade(ink,left/255f),Fade(ink,right/255f));

        void Modal()
        {
            Hitbox(new Rect(0,0,w,h),Action.Block);
            bool title=play.Menu==Panel.Main || play.Menu==Panel.Pause;
            bool setup=play.Menu==Panel.Setup;
            if (play.Menu!=Panel.Lan || play.Lan.Stage!=LanStage.Browse)
            {
                lanChoice=play.Lan.Stage==LanStage.Failed ? ListChoice :
                    play.Lan.Address.Length==0 ? 0 : -1;
                lanFirstRow=0;
            }
            if (play.Menu==Panel.Main) Morning();
            float seam=title?w*.38f:setup?w*.52f:w*.67f;
            byte strength=title?(byte)213:setup?(byte)152:(byte)235;
            Wash(new Rect(0,0,seam,h),253,strength);
            Wash(new Rect(seam,0,w-seam,h),strength,title?(byte)15:setup?(byte)123:(byte)209);
            if (title) { MenuPage(); return; }
            if (play.Menu==Panel.Lan) { LanLobby(); return; }
            if (play.Menu is Panel.Updates or Panel.WhatsNew) { ReleasePanel(); return; }
            if (setup) { BattleSetup(); return; }
            if (play.Menu==Panel.Report) { AfterAction(); return; }
            if (play.Menu==Panel.Confirm || play.Menu==Panel.Leave)
            {
                bool leave=play.Menu==Panel.Leave;
                var ask=new Rect(w/2-211,h/2-108,422,216);
                PanelPlate(ask,ink);
                Block(ask.x,ask.y,ask.width,4,accent);
                Text(leave?"Leave the battle?":"Restart the battle?",w/2,h/2-58,30,paper,Type.Heavy,Align.Center);
                Text(leave && play.Lan.Active?(play.Lan.Hosting?"Leaving ends the battle for every player.":"The battle continues. Rejoin from LAN with the same address."):"All progress in this battle will be lost.",
                    w/2,h/2-14,19,quiet,align:Align.Center,max:390);
                Button(new Rect(w/2-180,h/2+33,170,44),"Cancel   [Esc]",Action.Back);
                Button(new Rect(w/2+10,h/2+33,170,44),leave?"Leave battle":"Restart",leave?Action.Main:Action.Confirm,true);
                return;
            }
            bool settings=play.Menu==Panel.Options;
            float width=CompactMenu?1104:1056, height=CompactMenu?610:572;
            var r=new Rect((w-width)/2,(h-height)/2,width,height);
            PanelPlate(Grow(r,CompactMenu?18:26),ink);
            string help=play.ControlSettings?"Shortcuts   F1":"Field guide   F1";
            Button(new Rect(r.xMax-166,r.y,166,46),settings?help:"Back    [Esc]",settings?Action.Guide:Action.Back);
            Block(r.x,r.y+61,r.width,1,steel);
            if (settings) Settings(r);
            else Guide(r);
        }

        // Low sunlight and drifting motes over the title camera.
        // These live entirely in the HUD: no random state or simulation time.
        void Morning()
        {
            float t=play.MenuTime;
            int k=vertexCount;
            Block(0,0,w,h,Fade(amber,0));
            tints[k+1]=Fade(amber,.38f);
            k=vertexCount;
            Block(0,0,w,h,Fade(ground,0));
            tints[k+2]=tints[k+3]=Fade(ground,.8f);
            for (int i=0;i<58;i++)
            {
                float depth=Mathf.Repeat(i*.618f,1);
                float u=Mathf.Repeat(i*.371f+t*(.006f+.012f*depth),1);
                float v=Mathf.Repeat(i*.817f-t*.012f+.017f*Mathf.Sin(i+t*.7f),1);
                float glow=Mathf.Sin(v*Mathf.PI)*(.55f+.35f*Mathf.Sin(i*3+t));
                var p=new Vector2(w*u,h*v);
                Dot(p,4+depth*7,Fade(amber,.12f*glow));
                Dot(p,1+depth*2.7f,Fade(paper,glow));
            }
        }

        const string GameName = "Holdfast";

        // Art/hud.py packs the twin towers, sunset and shield beside the type.
        void HoldfastMark(float x,float cy,float size)
        {
            var box=new Rect(x-size*.07f,cy-size*.5f,size,size);
            Paint(box,ground);
            Paint(box,white,new Rect(1860,132,56,56));
            Paint(box,amber,new Rect(1924,132,56,56));
            Paint(box,calm,new Rect(1988,132,56,56));
        }

        void Wordmark(float x,float cy,float size)
        {
            HoldfastMark(x,cy,size*1.2f);
            Text(Upper(GameName),x+size*1.32f,cy,size,white,Type.Heavy,spacing:size*.014f);
        }

        // The battle behind setup still has its old viewer. LocalSide defaults to Alder without a seat.
        bool PreviewingBattle => play.AtTitle || play.Menu is Panel.Setup or Panel.Lan;
        int BriefingSide => PreviewingBattle ? play.Lan.LocalSide : Game.Viewer;
        Color32 BriefingTint(int side) => side==BriefingSide ? friendlyMark : OpponentTint(side,BriefingSide,accent);
        string ArmyLabel(MatchRules rules,int side) => Join(MatchRules.TeamName(side),"  /  ",MatchRules.FactionName(rules.FactionFor(side)));
        string YourArmy(MatchRules rules) => Join("You command ",ArmyLabel(rules,play.Lan.LocalSide));
        static readonly string[] armyInitials=new string[4];

        void DistrictChart(Rect box,Vale layout,MatchRules rules)
        {
            bool setup=play.Menu==Panel.Setup;
            PreviewSurvey(box,white,layout.Id);
            if (setup)
            {
                for (int n=1;n<8;n++)
                    Block(box.x+n*box.width/8,box.y,1,box.height,Fade(ink,.24f));
                for (int n=1;n<6;n++)
                    Block(box.x,box.y+n*box.height/6,box.width,1,Fade(ink,.24f));
            }
            bool multi=rules.TeamCount>2;
            for (int i=0;i<rules.TeamCount;i++)
            {
                int side=MatchRules.SideAt(i);
                var p=Skirmish.Home(layout,side);
                var center=new Vector2(box.x+box.width*p.x/layout.Size.Width,box.yMax-box.height*p.y/layout.Size.Height);
                var color=BriefingTint(side);
                if (setup && (rules.Mode==BattleMode.Conquest || rules.Mode==BattleMode.Holdout && side==1))
                {
                    float pulse=Mathf.Repeat(play.MenuTime*.55f,1);
                    Dot(center,36+pulse*46,Fade(white,.9f*(1-pulse)),true);
                    Dot(center,34,white,true);
                }
                Dot(center,setup?28:22,color);
                if (multi) Text(armyInitials[i]??=MatchRules.TeamName(side).Substring(0,1),center.x,center.y,setup?21:16,ink,Type.Heavy,Align.Center);
                else
                {
                    float radius=setup?9:7;
                    Icon(10,center.x-radius,center.y-radius,2*radius,ink);
                }
                if (setup || play.Menu==Panel.Guide)
                {
                    var faction=rules.FactionFor(side);
                    float left=box.x+(i%2)*box.width*.5f;
                    float top=box.yMax+(setup?21:multi?14:19)+(i/2)*(setup?29:21);
                    ArmyFlag(faction,left,top,setup?26:20);
                    Text(multi?ArmyLabel(rules,side):Join("FOB ",ArmyLabel(rules,side)),
                        left+(setup?34:24),top,setup?MenuTextSize-1:17,paper,Type.Heavy,max:box.width*.5f-(setup?38:28));
                }
            }
            var district=Town.District(layout);
            Vector2 Pin(Vector2 at) => new(box.x+box.width*at.x/layout.Size.Width,box.yMax-box.height*at.y/layout.Size.Height);
            int count=rules.TownCount(layout);
            if (rules.Deadline>0)
            {
                var goal=Pin(rules.Mode==BattleMode.Holdout ? layout.home : district[district.Length-1].point);
                for (int i=0;i<(rules.Mode==BattleMode.Holdout ? 1 : count-1);i++)
                {
                    var from=Pin(district[i+rules.FirstTown].point);
                    var direction=(goal-from).normalized;
                    var end=goal-direction*16;
                    var route=setup?ice:amber;
                    Trace(from,end,Fade(route,.75f),2);
                    ArrowHead(end,direction,route,7);
                }
            }
            for (int i=0;i<count;++i)
            {
                var place=district[i+rules.FirstTown];
                var center=Pin(place.point);
                bool goal=rules.Mode==BattleMode.Breakthrough && i==count-1;
                if (goal) Dot(center,30,white,true);
                Dot(center,16,ink);
                int owner=PreviewingBattle ? 0 : Game.Towns[i].Owner;
                Dot(center,10,setup ? ice : goal ? amber : OwnerTint(owner),ring:!setup && owner==0);
                if (setup)
                {
                    int size=CompactMenu?22:17;
                    var bounds=box;
                    // The first town's caption shares a row with Alder on both surveys.
                    if (i+rules.FirstTown==0) bounds.xMin=Pin(layout.home).x+16;
                    Tag(place.name,center+Vector2.up*(size+(goal?15:9)),paper,size,bounds:bounds);
                }
                else if (rules.Deadline>0) Tag(place.name,center+Vector2.up*19,paper,14,bounds:box);
            }
        }

        static readonly Action[] titleLinks=System.Array.FindAll(new[]{Action.Deploy,Action.Setup,Action.Lan,Action.Training,Action.Guide,
            Action.Options,Action.WhatsNew,Action.Updates,Action.Quit},action=>action!=Action.Lan || LanLink.Supported);
        static readonly Action[] browserLinks={Action.Deploy,Action.Setup,Action.Training,Action.Options,Action.Guide,Action.WhatsNew};
        static readonly Action[] pauseLinks={Action.Back,Action.Options,Action.Guide,Action.Restart,Action.Leave};
        static readonly Action[] lanLinks={Action.Back,Action.Options,Action.Guide,Action.Leave};
        Action[] MenuLinks => play.Menu==Panel.Main
            ? Application.platform==RuntimePlatform.WebGLPlayer ? browserLinks : titleLinks
            : play.Lan.Active ? lanLinks : pauseLinks;
        int MenuCount => MenuLinks.Length;
        internal void NavigatePlayMode()
        {
            if (MenuLinks[2]==Action.Lan) MenuFocus=MenuFocus==2 ? 0 : 2;
        }
        internal int MenuFocus;
        internal Action FocusedMenuAction => MenuLinks[MenuFocus];

        int MenuLinkId(Action action) => action==Action.Training && play.Training.Completed==play.Training.Count ? 1 : 0;

        internal void NavigateMenu(int step)
        {
            if (play.Menu==Panel.Lan) { NavigateLan(step); return; }
            if (step==0)
            {
                var action=FocusedMenuAction;
                play.Act(action,MenuLinkId(action));
            }
            else MenuFocus=(MenuFocus+step+MenuCount)%MenuCount;
        }

        void MenuLink(float x,float y,int index)
        {
            var action=MenuLinks[index];
            int id=MenuLinkId(action);
            var training=play.Training;
            string label=action switch
            {
                Action.Deploy=>"Play", Action.Setup=>"Change battle", Action.Lan=>"Local multiplayer", Action.Updates=>"Updates", Action.Back=>play.Paused || play.Lan.Active?"Back to field":"Resume",
                Action.Training=>id==1?"Replay training":training.Completed>0?"Resume training":"Learn to play",
                Action.Options=>"Settings", Action.Guide=>"Field guide", Action.WhatsNew=>"What's new", Action.Quit=>"Quit game",
                Action.Restart=>"Restart battle", _=>"Leave battle"
            };
            bool focused=MenuFocus==index;
            bool main=play.Menu==Panel.Main;
            bool start=action==Action.Deploy;
            var box=new Rect(x,y,main ? 462 : 392,start ? 82 : index==0 ? 62 : main ? 44 : 46);
            if (!main && box.Contains(mouse)) hover=(action,id);
            bool hot=Hitbox(box,action,id:id);
            if (focused) ActionBand(box,hot);
            else if (start || hot) ControlFace(box,hot);
            else Block(x,y+box.height,box.width,1,steel);
            var color=focused?ink:hot?white:paper;
            if (start)
            {
                var rules=play.Setup;
                string goal=rules.Towns ? Phrase("{0} pts",rules.TownTarget) :
                    rules.Deadline>0 ? Phrase("{0} min",rules.Minutes) : "Last army standing";
                Text(label,x+16,y+24,30,color,Type.Heavy);
                ArmyFlag(rules.AlderFaction,x+95,y+25,27);
                Text(Join(MatchRules.FactionName(rules.AlderFaction),"  ·  ",difficulties[(int)rules.Rival]),x+131,y+25,20,color,Type.Heavy,max:195);
                Text(Join(MatchRules.Title(rules.Mode),"  ·  ",goal,Phrase("  ·  {0} supplies",rules.Supplies)),
                    x+16,y+57,19,color,max:box.width-54);
                if (focused) Code("ENTER",box.xMax-50,y+24,ink,14,Align.Right);
                return;
            }
            Text(label,x+16,box.center.y,index==0?27:21,color,Type.Heavy);
            if (action==Action.WhatsNew && play.Updates.NewsPending)
                Text("Unread",box.xMax-50,box.center.y,18,focused?ink:amber,Type.Heavy,Align.Right);
            else if (action==Action.Lan)
                Text("LAN  ·  2–4 players",box.xMax-50,box.center.y,17,focused?ink:quiet,align:Align.Right);
            else if (action==Action.Training)
            {
                bool fresh=training.Completed==0;
                string key=fresh?"Guided battle":Join(Number(training.Completed)," / ",Number(training.Count));
                Code(key,box.xMax-52,box.center.y,focused?ground:fresh?amber:quiet,15,Align.Right);
            }
            else if (action==Action.Updates)
            {
                var check=play.Updates;
                var state=check.State;
                string status=UpdateStatus(check);
                string key=status!=null ? Upper(status) : state==DesktopUpdate.Phase.Available ? Join("NEW   ",check.Version) : Join("v",check.Installed);
                var tint=state is DesktopUpdate.Phase.Available or DesktopUpdate.Phase.Ready ? amber : quiet;
                Text(key,box.xMax-52,box.center.y,15,focused?ground:tint,Type.Mono,Align.Right,.22f,max:210);
            }
            else Code(focused?"ENTER":action==Action.Back?"ESC":action==Action.Guide?"F1":"",
                box.xMax-50,box.center.y,focused?ground:quiet,13,Align.Right);
        }

        string Season => play.SelectedDistrict==District.Foundry ? "INDUSTRIAL CITY" : "HIGH DESERT";

        string Objective(MatchRules rules,Vale layout) => rules.ObjectiveFor(BriefingSide,layout);

        string ObjectiveDetail(MatchRules rules,Vale layout) => rules.Mode switch
        {
            BattleMode.TownControl=>Town.CaptureRule,
            BattleMode.Holdout=>"Three pickup windows. Guard the truck on foot.",
            BattleMode.Breakthrough=>Join("Hold one block in ",Town.RouteNames(layout),"."),
            _=>Phrase("A forward base gives you {0}s to retake headquarters.",Force.RallySeconds)
        };

        string FirstOrder(MatchRules rules,Vale layout) => rules.Mode switch
        {
            BattleMode.TownControl when layout.Id==District.Foundry=>"Take a block with your patrol. Bring up support.",
            BattleMode.TownControl=>"Select two squads. Right-click a town name.",
            BattleMode.Holdout=>BriefingSide==1 ? Join("Bring infantry and a supply truck into ",Town.District(layout)[0].name,".") : Join("Block the road from ",Town.District(layout)[0].name," to Alder."),
            BattleMode.Breakthrough=>BriefingSide==1 ? Join("Leave a squad on your route to ",Town.District(layout)[4].name,".") : Join("Defend the eastern streets of ",Town.District(layout)[4].name,"."),
            _=>"Right-click an enemy base with a combat squad."
        };

        string ModeTip(MatchRules rules) => rules.Mode switch
        {
            BattleMode.TownControl=>Phrase("Two fit soldiers in a combat squad take a block in {0}s.",Town.Seconds),
            BattleMode.Holdout=>BriefingSide==1 ? "Stop within 20 m of Alder to deliver a group." : "Prevent two deliveries to Alder.",
            BattleMode.Breakthrough=>BriefingSide==1 ? "Run or use the truck. Unload before crossing." : "Cut the route behind advancing squads.",
            _=>Phrase("Combat squads take an undefended base in {0}s.",Site.CaptureSeconds)
        };

        // Use the printed survey while the real terrain is still being built.
        // The four sections follow the builder, regardless of frame rate.
        void LoadingPage()
        {
            Hitbox(new Rect(0,0,w,h),Action.Block);
            Paint(new Rect(0,0,w,h),ink);
            float x=w*.065f,mid=h*.5f;
            float size=Mathf.Min(w*.46f,h*.91f);
            var map=new Rect(w-x-size,mid-size*.4f,size,size*.8f);
            PreviewSurvey(map,paper,play.SelectedDistrict);
            for (int i=1;i<8;i++)
                Block(map.x+map.width*i/8,map.y,1,map.height,Fade(ink,.27f));
            for (int i=1;i<6;i++)
                Block(map.x,map.y+map.height*i/6,map.width,1,Fade(ink,.27f));
            Border(map,Fade(paper,.4f));
            if (play.MenuMotion)
            {
                float sweep=Mathf.PingPong(Time.unscaledTime*.29f,1);
                float edge=map.x+sweep*map.width;
                float trail=Mathf.Min(edge-map.x,52);
                Shade(new Rect(edge-trail,map.y,trail,map.height),Fade(calm,0),Fade(calm,.19f));
                Block(edge,map.y,1,map.height,calm);
            }
            float width=map.x-x-52;
            Wordmark(x,mid-156,46);
            Text(Vale.Title(play.SelectedDistrict),x-3,mid-66,62,white,Type.Heavy,max:width);
            Text(play.LoadingStep,x,mid+6,24,paper,max:width);
            float pitch=width/4;
            for (int i=0;i<4;i++)
            {
                bool current=i==play.LoadStage;
                float pulse=play.MenuMotion && current ? .74f+.25f*Mathf.Sin(Time.unscaledTime*4) : 1;
                Block(x+i*pitch,mid+54,pitch-7,5,current?Fade(amber,pulse):i<play.LoadStage?calm:steel);
            }
            Code(Phrase("STAGE {0} / 4",play.LoadStage+1),x,mid+92,quiet,14);
            // Training and rematches can differ from Setup. The old match survives until the roads are mapped.
            string context=play.Lan.NeedsBuild ? YourArmy(play.Lan.Rules) :
                play.LoadStage<2 ? Season : MatchRules.Title(Game.Rules.Mode);
            Text(context,x+width,mid+92,18,ice,Type.Heavy,Align.Right,max:width-pitch);
            Text("Five towns, salt flats and dune passes",x,mid+148,20,paper,max:width);
        }

        string UpdateAmount(long received,long size) => Join(UpdateSize(received)," of ",UpdateSize(size));

        string UpdateStatus(DesktopUpdate check,bool notice=false)
        {
            int retry=check.RetrySeconds;
            if (retry>0) return Phrase("Retry in {0}s",retry);
            if (check.Verifying) return "Verifying download";
            var (received,_,percent)=check.Progress;
            return check.State switch
            {
                DesktopUpdate.Phase.Available when received>0 => notice ?
                    Join("Paused   ",UpdateAmount(received,check.Size)) : Phrase("Paused   {0}%",percent),
                DesktopUpdate.Phase.Downloading => Phrase("Downloading   {0}%",percent),
                DesktopUpdate.Phase.Ready => notice ? "Ready to install and restart" : "Ready to install",
                DesktopUpdate.Phase.Failed => "Check failed",
                _ => null
            };
        }

        void UpdateNotice(float right,float top)
        {
            var check=play.Updates;
            var box=new Rect(right-388,top,388,158);
            PanelPlate(box,ink);
            float x=box.x+20;
            Block(box.x,top,4,158,amber);
            Text(Join(GameName+" ",check.Version),x,top+32,26,white,Type.Heavy,max:344);
            string status=UpdateStatus(check,notice:true) ?? Join("Update available  ·  ",UpdateSize(check.Size));
            Text(status,x,top+68,19,paper,max:344);
            Button(new Rect(x,top+98,212,42),"View update",Action.Updates,true);
            Button(new Rect(x+224,top+98,124,42),"Later",Action.Later);
        }

        void TitlePage()
        {
            var layout=Game.Map.Layout;
            const float masthead=104,divider=10;
            static float Row(Action item) => item==Action.Deploy ? 90 : 48;
            static bool Divided(Action item) => item is Action.Guide or Action.Quit;
            float height=masthead;
            foreach (var item in MenuLinks) height+=Row(item)+(Divided(item)?divider:0);
            float x=w*.06f,top=(h-height)*.5f,right=w-x;
            var link=new Rect(right-392,h-78,392,44);
            PanelPlate(new Rect(x-24,top-20,510,height+40),ink);
            Block(x-24,top-20,510,3,amber);
            Wordmark(x,top+40,74);
            float y=top+masthead;
            for (int i=0;i<MenuCount;i++)
            {
                var item=MenuLinks[i];
                if (Divided(item)) y+=divider;
                MenuLink(x,y,i);
                y+=Row(item);
            }
            PanelPlate(new Rect(link.x,link.y-56,link.width,56),ink);
            Icon(28,link.x+14,link.y-42,28,calm);
            Text(layout.Name,link.x+52,link.y-28,25,white,Type.Heavy,max:185);
            Code(Season,right-14,link.y-28,quiet,14,Align.Right);
            var prefs=play.Prefs;
            if (prefs.ShareMatches && play.Recording)
            {
                bool hot=Hitbox(link,Action.SettingsPage,id:prefs.DiagnosticsPage);
                ControlFace(link,hot);
                Text("Databuddy match summaries on",link.x+10,link.center.y,16,hot?white:paper,max:278);
                Text("Sharing settings",right-8,link.center.y,17,amber,Type.Heavy,Align.Right);
            }
            if (play.Updates.OfferPending) UpdateNotice(right,Mathf.Max(36,top));
        }

        void MenuPage()
        {
            if (play.Menu==Panel.Main) { TitlePage(); return; }
            var layout=Game.Map.Layout;
            float x=w*.072f,y=(h-526)*.5f;
            float contentWidth=Mathf.Min(w*.51f,w-2*x-464);
            PanelPlate(new Rect(x-26,y-20,contentWidth+52,572),ink);
            HoldfastMark(x,y+17,48);
            Text(Upper(MatchRules.Title(Game.Rules.Mode)),x+65,y+17,18,amber,Type.Heavy,spacing:4);
            if (play.Lan.Active) Text(YourArmy(Game.Rules),x+310,y+17,20,paper,Type.Heavy,max:contentWidth-310);
            Text(play.Lan.Active?(play.Lan.Versus?"LAN VERSUS":"LAN CO-OP"):"PAUSED",x-5,y+100,126,white,Type.Heavy,spacing:2,max:contentWidth);
            string notice=play.Lan.VoteId!=0 ? Join(VoteQuestion,play.Lan.MyVote==0 ? "   Return to the field to vote." : "   Vote recorded") :
                play.Paused?"Paused for every player.":"The battle continues while this menu is open.";
            Text(play.Lan.Active?notice:Objective(Game.Rules,layout),x,y+180,22,paper,max:contentWidth);
            float top=y+222;
            for (int i=0;i<MenuCount;i++)
            {
                if (MenuLinks[i]==Action.Leave)
                {
                    Block(x,top+2,392,1,steel);
                    top+=14;
                }
                MenuLink(x,top,i);
                top+=i==0?82:54;
            }
            // The inset is a reference while paused and never takes over map input.
            var plate=new Rect(w-x-414,h-192,414,148);
            PanelPlate(plate,ink);
            var map=new Rect(plate.x+12,plate.y+12,155,124);
            DistrictChart(map,layout,Game.Rules);
            Border(map,steel);
            float left=map.xMax+18;
            Text(layout.Name,left,plate.y+38,27,white,Type.Heavy,max:212);
            Text(Season,left,plate.y+68,17,quiet,Type.Heavy,max:212);
            Block(left,plate.y+88,210,1,steel);
            Icon(23,left,plate.y+103,20,amber);
            Code(Join(Clock(),"   /   2027"),left+28,plate.y+113,amber,15);
        }

        static readonly (string topic,int icon,int picture,string title,string first,string second,string third)[] news =
        {
            ("Highlights",28,Art(Works.Outpost).picture,"The streets of Red Salt",
                Town.CaptureRule,
                "Infantry fire in bursts and reload between magazines.",
                "Extend trenches and connect bunkers to your line."),
            ("Supply",Insignia(Role.Hauler),Picture(Role.Hauler),"Supply your front line",
                "Buy a truck at a forward base to keep it supplied.",
                $"Runners use trenches and carry up to {Skirmish.RunnerLoad} supplies.",
                $"Soldiers refill within {Skirmish.InfantryReach} m of a stocked supply site."),
            ("Rebels",30,Picture(Profile.FieldBus),"Lead the Rebels",
                "Play as the rebels in solo or LAN battles.",
                "Under Support, press 3 for the command bus or Y for the Reaper Drone.",
                "The bus carries squads. Park it to relay orders."),
            ("Bases",Glyph(Works.ForwardBase),Art(Works.ForwardBase).picture,"Contested bases",
                "A combat squad takes an empty base in 20 seconds.",
                "Outnumber defenders two to one to take it in a minute.",
                "Drive enemies out of your base to resume recruitment."),
            ("LAN",27,Art(Works.Relay).picture,"Co-op, teams or free-for-all",
                "Up to four players can share armies or fight independently.",
                "The host picks each faction. AI runs unclaimed armies.",
                "Use F5 to scan again or paste the host's address."),
            ("Training",29,Picture(Role.Line),"Learn in a battle",
                "Learn to play guides you through taking a town.",
                "Follow the gold marks. You give every order.",
                "Use F1 → Training to practise steps you skipped."),
            ("Building",Glyph(Works.Trench),Art(Works.Trench).picture,"Draw your trench",
                "Press T and drag. Your excavator drives over to dig.",
                "Select infantry and right-click the plan to help.",
                "Click a work marker to find the crew or check your refund."),
            ("Recruiting",Insignia(Role.Line),Picture(Role.Line),"Choose your first orders",
                $"Each bunkhouse adds {Blueprint.Of(Works.Bunkhouse).Slots} unit slots.",
                $"At {DeliverySchedule.Reserve} spare people, trucks bring extra supplies instead.",
                "Hover over Delivery for the next load. Click to open HQ."),
            ("Updates",46,Art(Works.Relay).picture,"Smaller downloads",
                "The game reuses matching data from your installed copy.",
                "It chooses the download with the fewest bytes left.",
                "Choose Install and restart when you're ready."),
            ("Transport",Insignia(Role.IFV),Picture(Role.IFV),"Move squads by vehicle",
                "Right-click a friendly vehicle to stop it and board.",
                "Wait for the squad to board, then drive to cover.",
                "Choose Unload or press Shift+U to get everyone out.")
        };

        internal int NewsIndex { get; private set; }
        internal int NewsPicture => news[NewsIndex].picture;

        internal void SelectNews(int index)
        {
            if ((uint)index>=news.Length || index==NewsIndex) return;
            NewsIndex=index;
        }

        internal void MoveNews(int step) => SelectNews((NewsIndex+step+news.Length)%news.Length);

        void ReleasePanel()
        {
            bool notes=play.Menu==Panel.WhatsNew;
            float width=Mathf.Min(1056,w-144);
            var page=new Rect((w-width)/2,(h-474)/2,width,474);
            float x=page.x,y=page.y,footer=page.yMax-52;
            PanelPlate(new Rect(x-32,y-28,width+64,page.height+56),ink);
            HoldfastMark(x,y+23,48);
            Text(notes?"What's new":"Updates",x+66,y+23,44,white,Type.Heavy);
            Code(Join("INSTALLED   v",play.Updates.Installed),x+width,y+24,quiet,16,Align.Right);
            Block(x,y+70,width,1,steel);
            Block(x,footer-24,width,1,steel);
            Button(new Rect(x,footer,155,52),play.Installer.Busy?"Cancel   [Esc]":"Back   [Esc]",Action.Back);
            if (!notes) { UpdatePage(page,footer); return; }

            float pitch=310f/news.Length;
            for (int i=0;i<news.Length;i++)
            {
                var box=new Rect(x,y+84+i*pitch,226,pitch-3);
                bool active=i==NewsIndex;
                bool hot=Hitbox(box,Action.NewsTopic,id:i);
                if (active) ActionBand(box,hot);
                else if (hot) ControlFace(box,true);
                Icon(news[i].icon,x+15,box.center.y-12,24,active?ink:amber);
                Text(news[i].topic,x+51,box.center.y,21,active?ink:hot?white:paper,Type.Heavy);
            }

            var item=news[NewsIndex];
            float left=x+262,span=width-262;
            Portrait(NewsPicture,x+width-96,y+71,96);
            Text(item.title,left,y+121,36,white,Type.Heavy,max:span-101);
            for (int i=0;i<3;i++)
            {
                float cy=y+206+i*70;
                Block(left,cy-35,span,1,steel);
                Text(i==0?item.first:i==1?item.second:item.third,left,cy,22,paper,max:span);
            }
            Code("ARROWS   /   CHANGE TOPIC      ENTER   /   BACK",x+width,footer+26,quiet,15,Align.Right);
        }

        string UpdateSize(float bytes)
        {
            if (bytes<1000) return Phrase("{0} B",Mathf.RoundToInt(bytes));
            if (bytes<1e6f) return Phrase("{0} KB",Mathf.RoundToInt(bytes/1000));
            int tenths=Mathf.RoundToInt(bytes/1e5f);
            return Join(Number(tenths/10),".",Number(tenths%10)," MB");
        }

        float nextEstimate;
        string updateSpeed,updateEta;

        void UpdatePage(Rect page,float footer)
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
            if (installer.Busy)
            {
                progress=installer.Progress;
                percent=(int)(100*progress);
            }
            bool transfer=download || paused || installer.Busy;
            bool verifying=check.Verifying;
            int retry=check.RetrySeconds;
            float x=page.x,y=page.y;
            string status=installer.Busy ? installer.Status : retry>0 ? Phrase("Retrying automatically in {0}s",retry) :
                verifying ? "Verifying update" : paused ? "Download paused" : state switch
            {
                DesktopUpdate.Phase.Checking => "Checking for updates",
                DesktopUpdate.Phase.Current => "You're up to date",
                DesktopUpdate.Phase.Available => Join(GameName+" ",check.Version," is available"),
                DesktopUpdate.Phase.Downloading => Join("Downloading "+GameName+" ",check.Version),
                DesktopUpdate.Phase.Ready => Join(GameName+" ",check.Version," is ready to install"),
                DesktopUpdate.Phase.Failed => "Update unavailable",
                _ => SavedOptions.Check ? "Updates are off in test mode" : "In-game updates unavailable"
            };
            Text(status,x,y+112,30,white,Type.Heavy,max:transfer?page.width-110:page.width);
            if (transfer) Code(Phrase("{0}%",percent),page.xMax,y+112,amber,24,Align.Right);
            string note=installer.Restarting ? GameName+" will reopen automatically." :
                installer.Busy ? "Your game stays open while the update is prepared." :
                ready ? "The game will close and reopen. Your previous version is kept as a backup." :
                transfer ? UpdateAmount(received,check.Size) :
                verifying ? "Checking the saved download against this release." :
                available && check.SavedBytes>0 ? Join(UpdateSize(check.Size)," download. Saves ",UpdateSize(check.SavedBytes)," compared with the ZIP.") :
                available ? Join(UpdateSize(check.Size)," from GitHub. Install when you're ready.") :
                disabled ? "Choose View releases to check for a newer version." :
                state==DesktopUpdate.Phase.Failed ? "You can read What's new offline or go back to the main menu." :
                "The game checks for new desktop releases when you open it.";
            float rate=check.BytesPerSecond;
            bool estimate=download && !verifying && retry==0 && rate>0 && received<check.Size;
            Text(note,x,y+151,20,paper,max:estimate?page.width-450:page.width);
            // A rollback and a failed check can coexist, even with no connection.
            Text(installer.Error,x,y+184,19,amber,max:page.width);
            Text(check.Error,x,y+(installer.Error==null?184:214),19,amber,max:page.width);
            if (estimate)
            {
                if (updateSpeed==null || Time.unscaledTime>=nextEstimate)
                {
                    nextEstimate=Time.unscaledTime+.5f;
                    updateSpeed=Join(UpdateSize(rate),"/s");
                    float seconds=(check.Size-received)/rate;
                    updateEta=seconds<60 ? Phrase("About {0}s left",Mathf.CeilToInt(seconds)) :
                        Phrase("About {0} min left",Mathf.RoundToInt(seconds/60));
                }
                Text(updateSpeed,page.xMax-280,y+151,19,paper,Type.Mono,Align.Right,max:155);
                Text(updateEta,page.xMax,y+151,19,quiet,align:Align.Right,max:260);
            }
            else updateSpeed=null;
            Block(x,y+246,page.width,3,steel);
            if (available || download || ready) Block(x,y+246,page.width*progress,3,amber);
            Text(disabled?"Manual updates":installer.Busy?"Install and restart":"Download updates automatically",x,y+298,22,white,Type.Heavy);
            string detail=disabled ? "Download the full game for your platform and extract it to a new folder." :
                installer.Busy ? "Your previous version is kept as a backup." : download ? "The download continues when you leave this page." : "Installation always waits for you.";
            if (!installer.Busy && transfer && check.SavedBytes>0) detail=Join(detail,"   ",UpdateSize(check.SavedBytes)," saved.");
            Text(detail,x,y+335,19,quiet,max:disabled?page.width:page.width-160);
            if (!installer.Busy)
            {
                if (!disabled) Option(new Rect(page.xMax-141,y+286,141,46),installer.Auto?"On":"Off",Action.AutoDownload,installer.Auto,0);
                Button(new Rect(x+167,footer,180,52),"What's new [N]",Action.WhatsNew);
                Button(new Rect(x+359,footer,166,52),"View releases",Action.ReleasePage);
                if (!disabled && state!=DesktopUpdate.Phase.Checking)
                    Button(new Rect(page.xMax-332,footer,332,52),ready?"Install and restart   [Enter]":
                        available ? (paused?"Resume download   [Enter]":"Download   [Enter]") :
                        download?"Pause download":"Check again   [Enter]",Action.GetUpdate,!download,(int)state);
            }
        }

        // Park in the list without choosing a replacement host. -1 edits the address, 0 hosts.
        const int ListChoice=-2;
        int lanChoice,lanFirstRow,lanShownFirstRow;
        (string address,LanOffer offer) lanHost;
        readonly (string address,LanOffer offer)[] lanRows=new (string,LanOffer)[3];
        bool LanCanStart => play.Lan.Hosting && play.Lan.Stage==LanStage.Ready && play.Lan.StartBlocker==null;
        // Revisions are positive. The sign distinguishes Ready from Not ready on the same revision.
        internal int LanReadyId => play.Lan.Seats[play.Lan.LocalSeat].Ready ? -play.Lan.Revision : play.Lan.Revision;

        // Poll runs before input. Resolve the host that was drawn, even if its row moved.
        int FindLanHost((string address,LanOffer offer) shown)
        {
            var lan=play.Lan;
            int index=System.Array.IndexOf(lan.Found,shown.address);
            if (index<0) return -1;
            var offer=lan.Offer(index);
            return offer.Name==shown.offer.Name && offer.Protocol==shown.offer.Protocol ? index : -1;
        }

        int ResolveLanRow(int id)
        {
            int row=id-lanShownFirstRow;
            if ((uint)row>=lanRows.Length) return -1;
            var shown=lanRows[row];
            int index=FindLanHost(shown);
            if (index<0) return -1;
            // A previously full lobby or live battle must not silently turn into a new join.
            var offer=play.Lan.Offer(index);
            if (offer.Battle!=shown.offer.Battle || shown.offer.Open==0 && offer.Open>0) return -1;
            return index;
        }

        internal int DisplayedLanHost(int id)
        {
            // A rejected click must not leave Enter aimed at Host or an old address.
            int index=ResolveLanRow(id);
            lanChoice=index<0 ? ListChoice : id+1;
            if (index>=0) lanHost=lanRows[id-lanShownFirstRow];
            return index;
        }

        internal void FocusLanAddress() => lanChoice=-1;

        void RefreshLanHost()
        {
            if (lanChoice<=0) return;
            int index=FindLanHost(lanHost);
            if (index<0) { lanChoice=ListChoice; return; }
            // Keep the selected host on the same row when earlier games disappear.
            lanFirstRow=Mathf.Max(0,lanFirstRow+index+1-lanChoice);
            lanChoice=index+1;
        }

        void NavigateLan(int step)
        {
            var lan=play.Lan;
            if (lan.Stage==LanStage.Browse)
            {
                if (step!=0)
                {
                    RefreshLanHost();
                    int count=lan.Found.Length;
                    if (lanChoice==ListChoice)
                        lanChoice=count==0 ? -1 : Mathf.Min(count,lanFirstRow+(step>0?1:lanRows.Length));
                    else
                    {
                        lanChoice+=step;
                        if (lanChoice>count) lanChoice=-1;
                        if (lanChoice < -1) lanChoice=count;
                    }
                    if (lanChoice>0) lanHost=(lan.Found[lanChoice-1],lan.Offer(lanChoice-1));
                }
                else if (lanChoice>0) play.Act(Action.LanChoose,lanChoice-1);
                else if (lanChoice==0) play.Act(Action.LanHost);
                else if (lanChoice==-1) play.Act(Action.LanJoin);
            }
            else if (step==0 && LanCanStart) play.Act(Action.LanStart);
            else if (step==0 && lan.Guest && lan.Stage==LanStage.Ready && HasPanelControl(Action.LanReady,LanReadyId))
                play.Act(Action.LanReady,LanReadyId);
            else if (step==0 && lan.Stage==LanStage.Failed && HasPanelControl(Action.LanRetry,0))
                play.Act(Action.LanRetry);
        }

        string LanSummary(LanSession lan)
        {
            var rules=lan.Rules;
            string goal=rules.Towns ? Phrase(" / {0} points",rules.TownTarget) :
                rules.Deadline>0 ? Phrase(" / {0} min",rules.Minutes) : " / No time limit";
            string ai=rules.AiMask==0 ? "" : lan.Versus ? Join(" / ",difficulties[(int)rules.Rival]," AI") : " AI";
            return Join(lan.Summary,ai,goal,Phrase(" / {0} supplies per army",rules.Supplies));
        }

        string displayedLanAddress;
        float addressCopiedUntil;
        internal void CopyLanAddress()
        {
            // The host can switch networks between drawing the button and handling the click.
            if (displayedLanAddress==null || displayedLanAddress!=play.Lan.ShareAddress) return;
            GUIUtility.systemCopyBuffer=displayedLanAddress;
            addressCopiedUntil=Time.unscaledTime+2;
        }

        void LanLobby()
        {
            var lan=play.Lan;
            bool browse=lan.Stage==LanStage.Browse,failed=lan.Stage==LanStage.Failed;
            bool lobby=lan.Lobby;
            string address=lan.ShareAddress;
            if (address!=displayedLanAddress)
            {
                displayedLanAddress=address;
                addressCopiedUntil=0;
            }
            // Keep Back under the pointer through connection, failure and retry.
            var r=new Rect(w/2-500,h/2-264,1000,528);
            float x=r.x,y=r.y;
            PanelPlate(new Rect(x-30,y-28,r.width+60,r.height+56),ink);
            string title=browse ? "Local multiplayer" : failed ? "Connection failed" :
                lobby ? lan.Hosting ? "Your lobby" : "Game lobby" :
                lan.Stage==LanStage.Connecting ? "Connecting to host" : "Joining battle";
            HoldfastMark(x,y+24,46);
            Text(title,x+58,y+24,42,white,Type.Heavy);
            if (lobby)
            {
                bool localOnly=address==null;
                Text(localOnly?"This computer only":Join("Host   ",address),r.xMax-(localOnly?0:174),y+24,20,amber,Type.Mono,Align.Right,max:335);
                if (!localOnly) Button(new Rect(r.xMax-156,y+2,156,44),Time.unscaledTime<addressCopiedUntil?"Copied":"Copy address",Action.LanCopy);
            }
            else Code(Join("DESKTOP   /   v",play.Updates.Installed),r.xMax,y+24,quiet,16,Align.Right);
            Block(x,y+66,r.width,1,steel);
            Block(x,r.yMax-65,r.width,1,steel);
            Button(new Rect(x,r.yMax-48,154,48),"Back   [Esc]",Action.Back);
            if (browse) { LanBrowse(r); return; }
            if (lobby) { LanSeats(r); return; }
            float center=r.center.y;
            if (failed)
            {
                LanFailure(lan.Status,x,center-52,r.width);
                Text(lan.CanRetry ? "Reconnect to this address or find another game on your network." :
                    "Find a different game or go back to the main menu to check for updates.",
                    x,center+52,20,quiet,max:r.width);
                if (lan.CanRetry) Button(new Rect(x+178,r.yMax-48,206,48),"Find other games",Action.LanScan);
                Button(new Rect(r.xMax-288,r.yMax-48,288,48),lan.CanRetry?"Reconnect   [Enter]":"Find games   [Enter]",Action.LanRetry,true);
            }
            else
            {
                Text(lan.Stage==LanStage.Connecting?"Waiting for a response":lan.Status,x,center-52,26,paper,Type.Heavy,max:r.width);
                Block(x,center+52,r.width,3,steel);
                Block(x+(play.MenuMotion?Mathf.PingPong(Time.unscaledTime*.55f,1):0)*(r.width-180),center+52,180,3,amber);
            }
            if (!failed || lan.CanRetry)
                Text(Join("Host   ",lan.HostAddress),x,center,20,amber,Type.Mono);
        }

        void LanSeats(Rect r)
        {
            var lan=play.Lan;
            var rules=lan.Rules;
            float x=r.x,y=r.y;
            var map=new Rect(x,y+79,94,75);
            PreviewSurvey(map,paper,play.SelectedDistrict);
            Border(map,steel);
            Text(LanSummary(lan),x+112,y+90,20,paper,max:r.width-112);
            if (lan.Hosting)
            {
                Option(new Rect(x+112,y+112,108,42),"Co-op",Action.LanPreset,lan.Preset==0,0);
                Option(new Rect(x+228,y+112,144,42),"Split teams",Action.LanPreset,lan.Preset==1,1);
                Option(new Rect(x+380,y+112,154,42),"Free-for-all",Action.LanPreset,lan.Preset==2,2);
                Text("Armies",x+558,y+133,20,paper,Type.Heavy);
                for (int count=2;count<=4;count++)
                    Option(new Rect(x+664+(count-2)*114,y+112,108,42),Number(count),Action.LanTeams,rules.TeamCount==count,count);
            }
            else
            {
                Text(YourArmy(rules),x+112,y+133,22,white,Type.Heavy,max:420);
                Text(Phrase("{0} armies   /   Click your team to switch.",rules.TeamCount),r.xMax,y+133,19,paper,align:Align.Right,max:445);
            }

            Code("PLAYER",x+12,y+177,quiet,14);
            Code(lan.Hosting?"TEAM  /  SWITCH":"TEAM",x+206,y+177,quiet,14);
            Code("STATUS",x+320,y+177,quiet,14);
            Block(x+546,y+168,1,244,steel);
            for (int i=0;i<lan.Seats.Count;i++)
            {
                var seat=lan.Seats[i];
                var row=new Rect(x,y+193+i*56,534,51);
                bool mine=i==lan.LocalSeat;
                Paint(row,Fade(slate,mine?.95f:.38f));
                if (mine) Block(x,row.y,3,row.height,amber);
                Text(seat.Connected?seat.Name:"Open seat",x+12,row.center.y-(seat.Connected?9:0),19,
                    seat.Connected?white:quiet,Type.Heavy,max:178);
                if (!seat.Connected) continue;
                string role=seat.Host?"HOST":Join(Number(seat.PingMs)," MS");
                Code(Join("P",Number(i+1),mine?" / YOU / ":" / ",role),x+12,row.center.y+12,quiet,13);
                string team=MatchRules.TeamName(seat.Side);
                if (lan.Hosting || mine)
                    Button(new Rect(x+199,row.y+5,106,41),Join(team,"   >"),Action.LanSide,id:i);
                else Text(team,x+206,row.center.y,19,paper,Type.Heavy);
                bool ready=seat.Host || seat.Ready;
                Dot(new Vector2(x+322,row.center.y),9,ready?calm:amber);
                Text(ready?"Ready":"Waiting",x+335,row.center.y,18,ready?calm:paper,Type.Heavy);
                if (lan.Hosting && !seat.Host)
                    Button(new Rect(x+424,row.y+5,102,41),"Remove",Action.LanKick,id:i);
            }
            Code("ARMY",x+568,y+177,quiet,14);
            Code(lan.Hosting?"FACTION  /  CLICK TO CHANGE":"FACTION",x+646,y+177,quiet,14);
            Code("CONTROL",x+885,y+177,quiet,14);
            for (int i=0;i<rules.TeamCount;i++)
            {
                int side=MatchRules.SideAt(i);
                var faction=rules.FactionFor(side);
                var row=new Rect(x+558,y+193+i*56,442,51);
                bool mine=side==lan.LocalSide;
                Paint(row,Fade(slate,mine?.95f:.38f));
                Text(MatchRules.TeamName(side),x+568,row.center.y,19,mine?amber:white,Type.Heavy);
                var choice=new Rect(x+642,row.y+5,229,41);
                if (lan.Hosting) ControlFace(choice,Hitbox(choice,Action.LanFaction,id:side));
                ArmyFlag(faction,choice.x+10,choice.center.y,32);
                string label=MatchRules.FactionName(faction);
                Text(label,choice.x+52,choice.center.y,18,paper,Type.Heavy,max:choice.width-62);
                if (lan.Hosting) Text(">",choice.xMax-16,choice.center.y,18,paper,Type.Heavy,Align.Center);
                string players="";
                for (int j=0;j<lan.Seats.Count;j++)
                    if (lan.Seats[j].Connected && lan.Seats[j].Side==side)
                        players=Join(players,players.Length==0?"P":"  P",Number(j+1));
                bool ai=rules.IsAI(side);
                Debug.Assert(ai==(players.Length==0),"An army must have either players or AI in the lobby.");
                Text(ai?"AI":players,x+885,row.center.y,17,ai?ice:paper,Type.Heavy,max:107);
            }
            Text(lan.Stage==LanStage.Waiting ? "Pick a preset now or switch teams as guests join." :
                "Players on the same team share one army.",x,y+437,18,quiet,max:534);
            Text(rules.Deadline>0 ? "3–4 armies switch the mode to Town Control." : "AI commands armies without players.",
                x+558,y+437,18,quiet,max:442);
            if (lan.Hosting)
            {
                Button(new Rect(r.x+170,r.yMax-48,180,48),"Settings",Action.LanSettings);
                Text(lan.StartBlocker ?? "Everyone is ready.",x+368,r.yMax-24,18,paper,max:LanCanStart?338:632);
                if (LanCanStart) Button(new Rect(r.xMax-280,r.yMax-48,280,48),"Start battle    [Enter]",Action.LanStart,true);
            }
            else if (lan.Stage==LanStage.Ready)
            {
                bool ready=lan.Seats[lan.LocalSeat].Ready;
                Text(lan.Status,x+176,r.yMax-24,19,paper,max:524);
                Button(new Rect(r.xMax-280,r.yMax-48,280,48),ready?"Not ready    [Enter]":"Ready    [Enter]",Action.LanReady,!ready,LanReadyId);
            }
        }

        string lanFailure,lanFirst,lanSecond;
        void LanFailure(string status,float x,float y,float width)
        {
            if (status!=lanFailure)
            {
                lanFailure=lanFirst=status;
                lanSecond=null;
                if (Length(status,21)>width)
                {
                    int split=status.LastIndexOf(' ',status.Length/2);
                    if (split>0)
                    {
                        lanFirst=status.Substring(0,split);
                        lanSecond=status.Substring(split+1);
                    }
                }
            }
            Text(lanFirst,x,lanSecond==null?y:y-14,21,paper,max:width);
            Text(lanSecond,x,y+14,21,paper,max:width);
        }

        internal void LanPage(int step)
        {
            int next=Mathf.Max(0,lanShownFirstRow+step*lanRows.Length);
            var lan=play.Lan;
            if (next==lanShownFirstRow || next>=lan.Found.Length) return;
            lanFirstRow=next;
            if (lanChoice<0) return;
            lanChoice=next+1;
            lanHost=(lan.Found[next],lan.Offer(next));
        }

        void LanBrowse(Rect r)
        {
            RefreshLanHost();
            System.Array.Clear(lanRows,0,lanRows.Length);
            var lan=play.Lan;
            float x=r.x,y=r.y,split=x+626,right=split+26;
            const float span=600;
            int count=lan.Found.Length,rows=lanRows.Length;
            if (count<=rows) lanFirstRow=0;
            else if (lanChoice>0) lanFirstRow=Mathf.Clamp(lanFirstRow,lanChoice-rows,lanChoice-1);
            else if (lanFirstRow>=count) lanFirstRow=(count-1)/rows*rows;
            lanShownFirstRow=lanFirstRow;
            Text("Nearby games",x,y+109,27,white,Type.Heavy);
            Button(new Rect(x+span-190,y+86,190,46),"Scan again   [F5]",Action.LanScan);
            if (count==0)
            {
                Shade(new Rect(x,y+148,span,200),slate,ink,true);
                string message=!lan.Discovering ? "Discovery is unavailable" : lan.Scanning ? "Looking for games" : "No games found yet";
                Dot(new Vector2(x+30,y+209),12,lan.Scanning?amber:quiet);
                Text(message,x+50,y+208,23,white,Type.Heavy);
                Text("Ask one player to host on the same Wi-Fi or Ethernet network.",x+24,y+255,19,paper,max:span-48);
                Text("You can also join directly with the host's address.",x+24,y+284,19,paper,max:span-48);
            }
            for (int i=lanFirstRow;i<Mathf.Min(count,lanFirstRow+rows);i++)
            {
                var row=new Rect(x,y+148+(i-lanFirstRow)*70,span,62);
                var offer=lan.Offer(i);
                lanRows[i-lanFirstRow]=(lan.Found[i],offer);
                bool selected=lanChoice==i+1;
                bool hot=Hitbox(row,Action.LanChoose,id:i);
                ControlFace(row,hot,selected);
                var tint=selected?ground:paper;
                Text(string.IsNullOrEmpty(offer.Name)?"Local game":offer.Name,x+18,row.y+19,21,tint,Type.Heavy,max:330);
                Code(lan.Found[i],x+18,row.y+44,selected?ink:quiet,15);
                string status=!offer.Compatible?"Other version":offer.Battle?(lan.CanRejoin(lan.Found[i])?"Rejoin":"In battle"):offer.Open==0?"Full":
                    Join(Number(offer.Open),offer.Open==1?" seat   /   Join":" seats   /   Join");
                Text(status,row.xMax-20,row.center.y,19,selected?ground:offer.Compatible?amber:quiet,Type.Heavy,Align.Right,max:220);
            }
            Debug.Assert(lanChoice<=0 || (ResolveLanRow(lanChoice-1)==lanChoice-1 && FindLanHost(lanHost)==lanChoice-1),
                "Enter must resolve the same game as the selected row.");
            if (count>rows)
            {
                Code(Join(Number(lanFirstRow+1),"-",Pair(Mathf.Min(count,lanFirstRow+rows),count)),x,y+388,quiet,15);
                if (lanFirstRow>0) Button(new Rect(x+342,y+367,124,42),"Previous",Action.LanPage,id:-1);
                if (lanFirstRow+rows<count) Button(new Rect(x+476,y+367,124,42),"Next",Action.LanPage,id:1);
            }
            Text(lanChoice==ListChoice ? (count>0 ? "Use Up or Down to select a game, or F5 to scan again." :
                "Press F5 to scan again or type the host's address.") :
                lan.Discovering ? "Games appear automatically. Use the arrows and Enter or click a game." :
                "Try Scan again or join by address.",x,y+431,18,lanChoice==ListChoice?amber:quiet,max:span);
            Block(split,y+88,1,350,steel);
            Text("Host a game",right,y+109,27,white,Type.Heavy);
            Text("Set up 2–4 armies for players and AI.",right,y+149,18,paper,max:r.xMax-right);
            LanChoice(new Rect(right,y+175,r.xMax-right,52),"Set up game",Action.LanHost,lanChoice==0);
            Block(right,y+252,r.xMax-right,1,steel);
            Text("Join by address",right,y+287,24,white,Type.Heavy);
            var field=new Rect(right,y+316,r.xMax-right,50);
            bool empty=lan.Address.Length==0,editing=lanChoice==-1;
            bool over=Hitbox(field,Action.LanAddress);
            Paint(field,ink);
            Border(field,editing || over?focusGold:keyline);
            Text(empty?"Type host IPv4":lan.Address,right+14,field.center.y,20,empty?quiet:white,Type.Mono);
            float caret=right+9+(empty?0:Length(lan.Address,20,Type.Mono)+8);
            if (editing && (!play.MenuMotion || Mathf.Repeat(Time.unscaledTime,1)<.65f))
                Block(caret,field.y+13,2,24,amber);
            Button(new Rect(field.xMax-88,field.y+4,84,42),empty?"Paste":"Clear",empty?Action.LanPaste:Action.LanClear);
            if (!empty) LanChoice(new Rect(right,y+382,field.width,50),lan.CanRejoin(lan.Address)?"Rejoin":"Join",Action.LanJoin,editing);
            else Text("The host can copy it from the lobby.",right,y+407,18,quiet,max:field.width);
            Text(lan.Status,r.xMax,r.yMax-24,19,quiet,align:Align.Right,max:r.width-176);
        }

        void LanChoice(Rect box,string label,Action action,bool focused)
        {
            bool hot=Hitbox(box,action);
            if (focused) ActionBand(box,hot);
            else ControlFace(box,hot);
            Text(label,box.x+18,box.center.y,20,focused?ink:paper,Type.Heavy);
            if (focused) Code("ENTER",box.xMax-46,box.center.y,ink,13,Align.Right);
        }

        void ArmyFlag(Faction faction,float x,float centerY,float width)
        {
            int n=(int)faction;
            var src=new Rect(1708+n%2*176,832+n/2*176,n==0?152:150,n==0?80:100);
            float height=width*src.height/src.width;
            var flag=new Rect(x,centerY-height*.5f,width,height);
            Block(x-1,flag.y-1,width+2,height+2,ink);
            Paint(flag,white,src);
        }

        bool FactionChoice(Rect box,Faction faction)
        {
            bool selected=play.Setup.AlderFaction==faction;
            bool hot=ChoiceFace(box,Action.ChooseFaction,(int)faction,selected);
            float cy=box.center.y;
            ArmyFlag(faction,box.x+10,cy,30);
            Text(MatchRules.FactionName(faction),box.x+47,cy,CompactMenu?25:21,selected?calm:paper,
                selected?Type.Heavy:Type.Book,max:box.width-69);
            if (selected)
            {
                var p=new Vector2(box.xMax-13,cy);
                Stroke(p+new Vector2(-7,0),p+new Vector2(-2,5),3,calm);
                Stroke(p+new Vector2(-3,5),p+new Vector2(7,-6),3,calm);
            }
            return hot;
        }

        static readonly string[] difficulties=System.Enum.GetNames(typeof(Difficulty));
        static readonly string[] rivalHelp=new string[difficulties.Length];
        static readonly BattleMode[] setupModes={BattleMode.TownControl,BattleMode.Conquest,BattleMode.Holdout,BattleMode.Breakthrough};
        static readonly string[] setupTitles=System.Array.ConvertAll(setupModes,MatchRules.Title);
        static readonly int[] durationOptions={5,10,15,20,30,45,60,MatchRules.MaxMinutes};
        static readonly int[] goalOptions={Town.Short,Town.Medium,Town.Standard,Town.Long};
        static readonly int[] stockOptions={100,200,300,500,MatchRules.MaxSupplies};

        void BattleSetup()
        {
            const float span=588, mapWidth=468, gap=48;
            float x=w*.5f-(span+gap+mapWidth)/2,y=h*.5f-306;
            var rules=play.Setup;
            var layout=play.SelectedLayout;
            bool multi=rules.TeamCount>2;
            float label=MenuTextSize, body=CompactMenu?23:18;
            PanelPlate(Grow(new Rect(x,y,span+gap+mapWidth,612),18),ink);
            Block(x+span+gap/2,y,1,612,steel);
            HoldfastMark(x,y+26,44);
            Text(play.Lan.Lobby?"Game settings":play.Lan.Hosting?"Host game":"New battle",x+56,y+26,40,white,Type.Heavy);
            Text(play.Lan.Hosting?"Faction at FOB Alder":"Your faction",x,y+79,label,ice,Type.Heavy);
            if (play.Lan.Hosting)
                Text(BriefingSide==1 ? "Set teams and factions in the lobby." : YourArmy(rules),
                    x+span,y+79,body,quiet,align:Align.Right,max:span-244);
            var previewFaction=rules.AlderFaction;
            float factionPitch=(span+6)/MatchRules.FactionCount;
            for (int i=0;i<MatchRules.FactionCount;i++)
                if (FactionChoice(new Rect(x+i*factionPitch,y+98,factionPitch-6,50),(Faction)i)) previewFaction=(Faction)i;
            string benefit=previewFaction switch
            {
                Faction.Union => "Faster building near supplies. Converted depots add a slot.",
                Faction.Frontier => "Park loaded trucks off road for first aid and radio links.",
                Faction.China => "Mobile mortars and howitzers support advancing squads.",
                _ => "Volunteers and a command bus that carries three squads."
            };
            Text(benefit,x,y+169,body,paper,max:span);
            Text("Game mode",x,y+209,label,ice,Type.Heavy);
            var map=new Rect(x+span+gap,y+64,mapWidth,mapWidth*.8f);
            var preview=multi ? new Rect(map.x+16,map.y,map.width-32,(map.width-32)*.8f) : map;
            DistrictChart(preview,layout,rules);
            Border(preview,steel);
            float mapTab=(map.width-6)/2;
            Option(new Rect(map.x,y,mapTab,52),Vale.Title(District.RedSalt),Action.District,layout.Id==District.RedSalt,(int)District.RedSalt);
            Option(new Rect(map.xMax-mapTab,y,mapTab,52),Vale.Title(District.Foundry),Action.District,layout.Id==District.Foundry,(int)District.Foundry);
            Block(map.x,y+484,map.width,1,steel);
            Text("First orders",map.x,y+510,label,ice,Type.Heavy);
            Text(FirstOrder(rules,layout),map.x,y+540,body,paper,max:map.width);
            Text(ModeTip(rules),map.x,y+568,body,paper,max:map.width);
            Text(layout.Id==District.Foundry ? "Apartment courts, parkland and freight yards" :
                "Desert ridges, open roads and market streets",map.x,y+600,body,quiet,max:map.width);
            float modePitch=(span+6)/setupModes.Length;
            for (int i=0;i<setupModes.Length;i++)
            {
                var mode=setupModes[i];
                if (!MatchRules.Supports(mode,rules.TeamCount)) continue;
                Option(new Rect(x+modePitch*i,y+228,modePitch-6,48),setupTitles[i],Action.ChangeMode,rules.Mode==mode,(int)mode);
            }
            if (multi) Text("Timed modes need two armies.",x+2*modePitch+8,y+252,body,quiet,max:span-2*modePitch-8);
            Text(Objective(rules,layout),x,y+298,label,white,Type.Heavy,max:span);
            Text(ObjectiveDetail(rules,layout),x,y+326,body,paper,max:span);
            Block(x,y+349,span,1,steel);
            if (rules.Deadline>0)
                Choices(y+361,"Minutes",Action.Duration,rules.Minutes,durationOptions);
            else if (rules.Towns)
                Choices(y+361,"Point goal",Action.TownGoal,rules.TownTarget,goalOptions);
            else
            {
                Text("Time limit",x,y+383,label,paper);
                Text("Unlimited",x+span,y+383,label,quiet,align:Align.Right);
            }
            Choices(y+414,"Supplies per side",Action.Stock,rules.Supplies,stockOptions);
            Choices(y+467,"Difficulty",Action.Rival,(int)rules.Rival);
            Text(play.Lan.Hosting ? "Difficulty applies to all AI armies, including after a disconnect." :
                (rivalHelp[(int)rules.Rival]??=$"Rival reviews plans every {rules.ReviewInterval/20f:0.#}s and responds after {rules.StaffDelay/20}s."),
                x,y+532,body,quiet,max:span);
            Button(new Rect(x,y+556,162,56),"Back   [Esc]",Action.Back);
            Button(new Rect(x+174,y+556,span-174,56),play.Lan.Lobby?"Apply settings    [Enter]":
                play.Lan.Hosting?"Host game    [Enter]":"Deploy    [Enter]",Action.Deploy,true);

            void Choices(float top,string title,Action action,int value,int[] options=null)
            {
                Text(title,x,top+22,label,paper);
                int count=options?.Length ?? difficulties.Length;
                const float indent=192;
                float pitch=(span-indent+6)/count;
                for (int i=0;i<count;i++)
                {
                    int id=options==null?i:options[i];
                    Option(new Rect(x+indent+i*pitch,top,pitch-6,44),options==null?difficulties[i]:Number(id),action,value==id,id);
                }
            }
        }

        bool ChoiceFace(Rect box,Action action,int id,bool selected)
        {
            bool hot=Hitbox(box,action,id:id);
            Paint(box,hot?raised:selected?Fade(calm,.14f):slate);
            if (selected) Block(box.x,box.yMax-4,box.width,4,calm);
            return hot;
        }

        void Option(Rect box,string text,Action action,bool selected,int id)
        {
            bool hot=ChoiceFace(box,action,id,selected);
            Text(text,box.center.x,box.center.y,MenuTextSize,hot?white:selected?calm:paper,
                selected?Type.Heavy:Type.Book,Align.Center,max:box.width-8);
        }

        void MenuTopic(Rect item,string text,Action action,int id,bool active)
        {
            bool hot=ChoiceFace(item,action,id,active);
            Text(text,item.x+14,item.center.y,MenuTextSize,hot?white:active?calm:paper,
                active?Type.Heavy:Type.Book,max:item.width-28);
        }

        void Settings(Rect r)
        {
            var prefs=play.Prefs;
            float y=r.y;
            const float label=232, gap=4;
            float rail=CompactMenu?228:190,rowsHeight=r.height-188,body=CompactMenu?23:18;
            float x=r.x+rail+34, controls=x+label, span=r.xMax-controls;
            float top=y+70,railPitch=rowsHeight/prefs.Pages.Length;
            string category=prefs.Pages[prefs.Page].name;
            HoldfastMark(r.x,y+23,40);
            Text("Settings",r.x+50,y+23,40,white,Type.Heavy,max:rail-50);
            Text(category,x,y+23,30,white,Type.Heavy);
            Code(prefs.Page==0?$"{Screen.width} x {Screen.height}   /   {Screen.currentResolution.refreshRateRatio.value:0.##} Hz":"SAVED AUTOMATICALLY",r.xMax-190,y+25,quiet,CompactMenu?20:14,Align.Right);
            Block(x-17,top,1,rowsHeight-gap,steel);
            for (int i=0;i<prefs.Pages.Length;i++)
            {
                var item=new Rect(r.x,top+i*railPitch,rail,railPitch-gap);
                MenuTopic(item,prefs.Pages[i].name,Action.SettingsPage,i,prefs.Page==i);
            }

            bool graphics=prefs.Rows==prefs.Graphics;
            // Follow the category rows unless a denser page needs the full height.
            float pitch=Mathf.Min(railPitch,rowsHeight/(prefs.Rows.Length+(graphics?1:0)));
            float height=pitch-gap;
            string help=graphics?"Presets change graphics quality. Adjust any value to customize.":
                "Up and Down change categories. Hover over a setting for details.";
            if (graphics)
            {
                int active=prefs.CurrentPreset;
                Text(active<0?"Preset   /   Custom":"Preset",x,top+height/2,MenuTextSize,ice,Type.Heavy,max:label-12);
                float slot=(span+6)/Preferences.PresetNames.Length;
                for (int i=0;i<Preferences.PresetNames.Length;i++)
                    Option(new Rect(controls+i*slot,top,slot-6,height),Preferences.PresetNames[i],Action.Preset,active==i,i);
                top+=pitch;
            }
            for (int row=0;row<prefs.Rows.Length;row++)
            {
                var item=prefs.Rows[row];
                float at=top+row*pitch,cy=at+height/2;
                bool over=new Rect(x,at,r.xMax-x,pitch).Contains(mouse);
                bool savedFog=item==prefs.FogOfWar && Game.Rules.Versus;
                if (over) help=savedFog ? "Fog stays on in versus. This setting applies to solo and co-op games." : item.Help;
                Text(savedFog ? "Solo and co-op fog" : item.Name,x,cy,MenuTextSize,over?calm:paper,max:label-12);
                if (prefs.MixerSlider(item))
                {
                    float left=controls+64,track=span-164;
                    Block(left,cy-2,track,4,steel);
                    Block(left,cy-2,track*item.Factor,4,calm);
                    for (int i=0;i<5;i++)
                    {
                        float cx=left+track*i/4;
                        bool hot=Hitbox(new Rect(cx-track/8,at,track/4,height),Action.SetPreference,id:row*10+i);
                        Dot(new Vector2(cx,cy),i==item.Selected?18:8,hot?white:i<=item.Selected?calm:steel);
                    }
                    Text(item.Labels[item.Selected],r.xMax,cy,MenuTextSize,paper,align:Align.Right);
                    continue;
                }
                string inactive=null;
                if (item==prefs.Refresh && prefs.Window.Value!=2)
                {
                    inactive=$"Desktop   /   {Screen.currentResolution.refreshRateRatio.value:0.##} Hz";
                    if (over) help=Preferences.ExclusiveSupported ? "Choose Exclusive under Window mode to change the refresh rate." :
                        "Change the refresh rate in your system display settings. Frame rate limits are separate.";
                }
                else if ((item==prefs.Size || item==prefs.Refresh) && item.Labels.Length==1)
                    inactive=item==prefs.Size?"Auto   /   No other resolutions available":"Auto   /   No other rates for this resolution";
                else if (!prefs.Post.Enabled && (item==prefs.Bloom || item==prefs.Exposure || item==prefs.Contrast))
                    inactive=Join("Saved   ",item.Labels[item.Selected],"   /   Post-processing off");
                if (inactive!=null)
                {
                    Text(inactive,controls+span/2,cy,MenuTextSize,quiet,align:Align.Center,max:span);
                    continue;
                }
                if (item==prefs.Size || item==prefs.Refresh)
                {
                    Action cycle=item==prefs.Size?Action.CycleResolution:Action.CycleRefresh;
                    Button(new Rect(controls,at,64,height),"<",cycle,id:-1);
                    Button(new Rect(r.xMax-64,at,64,height),">",cycle,id:1);
                    Text(item.Labels[item.Selected],controls+span/2,cy,MenuTextSize,calm,Type.Heavy,Align.Center);
                    continue;
                }
                float width=(span+6)/item.Labels.Length;
                int selected=item.Selected;
                for (int i=0;i<item.Labels.Length;i++)
                    Option(new Rect(controls+i*width,at,width-6,height),item.Labels[i],Action.SetPreference,selected==i,row*10+i);
            }
            float footer=r.yMax-92;
            if (prefs.Page==prefs.DiagnosticsPage)
            {
                Text("Local keeps logs here for 14 days. Off stops recording.",x,footer-106,body,paper,max:r.xMax-x);
                Text(!MatchSharing.Allowed ? "Your browser privacy settings block Databuddy." :
                    "Share sends results and performance totals to Databuddy. No names, IDs or logs.",x,footer-80,body,paper,max:r.xMax-x);
                Text("Reset Gameplay keeps your diagnostics choice.",x,footer-54,body,quiet,max:r.xMax-x);
            }
            if (System.Array.IndexOf(prefs.Rows,prefs.Mute)>=0 && (prefs.Mute.Enabled || !prefs.Volume.Enabled))
                Text(prefs.Mute.Enabled?"All sounds muted":"Master volume at 0%",r.x+rail/2,footer,body,ice,Type.Heavy,Align.Center,max:rail);
            Shade(new Rect(x,footer-20,r.xMax-x,40),slate,ink);
            Text(help,x+12,footer,body,paper,max:r.xMax-x-24);
            Block(r.x,footer+25,r.width,1,steel);
            Button(new Rect(r.x,footer+36,rail,48),"Back    [Esc]",Action.Back);
            Button(new Rect(r.xMax-274,footer+36,274,48),Join("Reset ",category),Action.Defaults);
        }

        void AfterAction()
        {
            bool win=Game.Winner==Game.Viewer;
            bool lan=play.Lan.Active;
            int armies=Game.Rules.TeamCount;
            var r=new Rect(w/2-468,h/2-211,936,527);
            PanelPlate(new Rect(r.x,r.y-105,r.width,632),ink);
            Block(r.x,r.y-105,r.width,4,win?calm:accent);
            Code($"{Upper(MatchRules.Title(Game.Rules.Mode))}   /   {Game.Ticks/1200:00}:{Game.Ticks/20%60:00} ELAPSED",r.x+35,r.y-78,amber,16);
            Text(lan?YourArmy(Game.Rules):play.Training.BattleResult,r.xMax-30,r.y-78,20,calm,Type.Heavy,Align.Right);
            Text(win?"VICTORY":"DEFEAT",r.x+32,r.y-5,96,win?paper:accent,Type.Heavy,spacing:2);
            string ending=Game.Rules.Mode switch
            {
                BattleMode.TownControl=>$"{MatchRules.TeamName(Game.Winner)} won with {Game.Score(Game.Winner)} points.",
                BattleMode.Holdout=>$"{Game.Evacuated} of 2 groups reached Alder from {Game.Wells.Name}.",
                BattleMode.Breakthrough=>Game.Result==Ending.ThornTaken ? $"Alder crossed {Game.EastGate.Name} with a route open." :
                    !Game.RouteOpen ? "Alder had no open route at the deadline." : $"Thorn stopped the crossing at {Game.EastGate.Name}.",
                _=>MatchRules.TeamName(Game.Winner)+" is the last army in command."
            };
            Text(ending,r.x+498,r.y-3,23,paper,Type.Heavy,max:406);
            float column=(r.width-286)/armies;
            float top=r.y+102;
            void Row(int index,string name)
            {
                float y=top+index*31;
                if (index%2==0) Block(r.x+28,y-15,r.width-56,30,slate);
                Text(name,r.x+42,y,17,quiet);
            }
            bool towns=Game.Rules.Towns;
            bool evacuation=Game.Rules.Mode==BattleMode.Holdout;
            if (towns) Row(0,"Points");
            if (towns || evacuation) Row(1,towns?"Towns held":"Groups evacuated");
            Row(2,"Bases left");
            Row(3,"Killed");
            Row(4,"Wounded");
            Row(5,"Wounded in transit");
            Row(6,"Bodies recovered");
            Row(7,"Vehicles lost");
            Row(8,"Supply convoys received");

            for (int i=0;i<armies;i++)
            {
                int side=MatchRules.SideAt((MatchRules.IndexOf(Game.Viewer)+i)%armies);
                var desk=Game.Desk(side);
                int wounded=0,lost=0,recovered=0,transit=0,held=0;
                foreach (var town in Game.Towns) if (town.Owner==side) ++held;
                foreach (var group in desk.Units)
                {
                    if (!group.Stats.Human) { lost+=group.Dead; continue; }
                    if (!group.Safe) wounded+=group.Wounded;
                    foreach (ref readonly var patient in group.Reports)
                        if (patient.Condition==Condition.Unable && patient.Duty==Duty.Evacuated) ++transit;
                    for (int j=0;j<group.Fallen.Count;j++) if (group.Fallen[j].Recovered) ++recovered;
                }
                float x=r.x+258+column*(i+.5f);
                var tint=BriefingTint(side);
                Text(i==0?Join(MatchRules.TeamName(side)," (you)"):MatchRules.TeamName(side),
                    x,top-39,20,tint,Type.Heavy,Align.Center,max:column-12);
                void Value(int row,int value) => Code(Number(value),x,top+31*row,paper,17,Align.Center);
                if (towns) { Value(0,Game.Score(side)); Value(1,held); }
                else if (evacuation && side==1) Value(1,Game.Evacuated);
                else if (evacuation) Text("–",x,top+31,16,quiet,align:Align.Center);
                Value(2,Game.Of(side).Bases);
                Value(3,desk.Fatalities);
                Value(4,wounded);
                Value(5,transit);
                Value(6,recovered);
                Value(7,lost);
                Value(8,Game.Of(side).Inbound.Deliveries);
            }
            // Town changes and crossings are broadcast to every army. Use
            // recorded times only, even when the rolling history is short.
            int changes=0;
            foreach (var item in Game.OwnDesk.Log)
            {
                if (!item.Text.Contains(" held by ") && !item.Text.Contains(" reclaimed ") &&
                    !item.Text.Contains(" reached Alder") && !item.Text.Contains(" squads across") &&
                    !item.Text.EndsWith(" taken",System.StringComparison.Ordinal) &&
                    !item.Text.EndsWith(" retaken",System.StringComparison.Ordinal) &&
                    !item.Text.StartsWith("Headquarters lost",System.StringComparison.Ordinal)) continue;
                float y=r.y+390+changes*25;
                Code(Clock(item.At),r.x+42,y,focusGold,14);
                Text(item.Text,r.x+125,y,17,paper,max:r.width-167);
                if (++changes==2) break;
            }
            if (lan)
            {
                Button(new Rect(r.center.x-128,r.yMax-76,256,46),"Main menu    [Enter]",Action.Main,true);
                return;
            }
            Button(new Rect(r.center.x-337,r.yMax-76,204,46),"Main menu",Action.Main);
            Button(new Rect(r.center.x-119,r.yMax-76,204,46),"New battle",Action.Setup);
            Button(new Rect(r.center.x+99,r.yMax-76,238,46),"Rematch    [Enter]",Action.Confirm,true);
        }

        // The desktop index and compact topic pages share the same group order.
        static readonly (string group,(string keys,string action)[] rows)[] controls =
        {
            ("Camera",new[] {
                ("WASD / Arrows","Pan the view"),
                ("Shift","Pan faster with keys"),
                ("Middle-drag","Drag the ground to pan"),
                ("Alt+Drag","Pan with the left button"),
                ("Wheel / = / -","Zoom in or out"),
                ("Num+ / Num-","Zoom with the keypad"),
                ("Q / E","Rotate the view"),
                ("Home / O","Your base / cycle rival bases"),
                ("F / I","Return to squad / follow a soldier"),
                ("Backtick","Show the whole district"),
            }),
            ("Map, radio and Reaper Drone",new[] {
                ("U","Scout patrol / Shift+click to hover"),
                ("Y","Call or view the Reaper Drone"),
                ("Tab / F","Reaper, next contact / track"),
                ("I / Enter","Reaper Drone, infrared / strike"),
                ("M","Map / choose Supply for stores"),
                ("L","Open or close Radio"),
                ("N","Visit the next urgent report"),
                ("Shift+N","Return to your previous view"),
            }),
            ("Battle clock",new[] {
                ("Space","Pause or resume / vote in LAN"),
                ("[ / ]","Slow down / speed up"),
                (".","1x / saved fast speed"),
            }),

            ("Select units",new[] {
                ("Click / Drag","Select one / draw a box"),
                ("Shift+Click","Toggle a unit"),
                ("Shift+Drag","Add units in a box"),
                ("Double-click","Same role in view"),
                ("Ctrl+1-9","Save or clear group · Cmd on Mac"),
                ("Shift+Ctrl+1-9","Add selected units to group"),
                ("1-9","Recall group / unit · twice to frame"),
                ("Tab","Select mobile units free of duties"),
                ("J / C","Locate stray / regroup infantry"),
            }),
            ("Give orders",new[] {
                ("Right-click","Move, board, enter cover or target"),
                ("K / Shift+K","Field orders / toggle stealth"),
                ("Shift+U","Stop and unload passengers"),
                ("Right-drag","Set arrival direction"),
                ("P then Click","Force target on a visible enemy"),
                ("/","Toggle hold fire"),
                ("Shift+P","Clear target and fire at will"),
                ("Ctrl+Click","Right-click if enabled"),
                ("Cmd+Click","Order on Mac if enabled"),
                ("Shift+Right-click","Run to a destination"),
                ("Alt+Right-click","Fortify / fire · Shift for smoke"),
                ("X / Shift+X","Hold / fall back from contact"),
                ("G","Set or clear a rally point"),
            }),
            ("Buildings and work",new[] {
                ("Click","Send inside, fortify or adapt"),
                ("V","View the other floor"),
                ("Delete / Backspace","Cancel job at pointer"),
            }),

            ("Build and recruit",new[] {
                ("Z","Build / cycle Base and Defence"),
                ("Z then 3",$"Bunkhouse for {Blueprint.Of(Works.Bunkhouse).Slots} more slots"),
                ("R","Infantry, Vehicles, Support, close"),
                ("1-9","Choose a numbered card"),
                ("Right-click","Cancel matching recruit order"),
                ("T","Drag a trench or click both ends"),
                ("B / H","Forward base / medbay"),
            }),
            ("During placement",new[] {
                ("Q / E / Drag","Turn a building"),
                ("R","Turn a building 90 degrees"),
                ("C","Use the suggested clear site"),
                ("V","Hold for free building placement"),
                ("V / Backspace","As drawn, pin / undo a point"),
                ("Shift","Repeat / chain trench ends"),
                ("Esc / Right-click","Cancel placement"),
            }),
            ("Menus",new[] {
                ("Esc","Cancel, back or open Menu"),
                ("F1 / F2","Field guide / toggle HUD"),
                ("Arrows / Tab","Navigate / next guide page"),
                ("Enter","Select, deploy or rematch"),
                ("Num Enter","Same as Enter in menus"),
                ("Right-click","Back in menus"),
                ("F5","Scan again for LAN games"),
                ("N","What's new in Updates"),
            }),
        };

        internal int GuideTopic { get; private set; }

        internal void ResetGuideTopic()
        {
            if (play.AtTitle || play.ControlSettings) GuideTopic=0;
            else if (play.InAir || ExpandedMap || Dispatches) GuideTopic=1;
            else if (play.Mode==Tool.Build) GuideTopic=7;
            else if (play.House!=null) GuideTopic=5;
            else if (OpenPanel is Action.Build or Action.Recruit or Action.Support) GuideTopic=6;
            else GuideTopic=play.First==null?3:4;
        }

        internal void SelectGuideTopic(int index)
        {
            if (CompactMenu && play.Menu==Panel.Guide && play.GuidePage==1 && (uint)index<controls.Length)
                GuideTopic=index;
        }

        internal void MoveGuideTopic(int step) => SelectGuideTopic((GuideTopic+step+controls.Length)%controls.Length);

        void GuideControls(Rect box)
        {
            if (CompactMenu)
            {
                const float rail=332;
                float pitch=box.height/controls.Length;
                for (int i=0;i<controls.Length;i++)
                {
                    var item=new Rect(box.x,box.y+i*pitch,rail,pitch-4);
                    MenuTopic(item,controls[i].group,Action.GuideTopic,i,i==GuideTopic);
                }
                float row=Mathf.Min(56,box.height/controls[GuideTopic].rows.Length);
                GuideKeys(GuideTopic,box.x+rail+28,box.y,box.width-rail-28,row,26,28);
                return;
            }
            const int columns=3,groups=3;
            const float gap=28,heading=28,sectionGap=10;
            float width=(box.width-(columns-1)*gap)/columns;
            for (int col=0;col<columns;col++)
            {
                float x=box.x+col*(width+gap),top=box.y;
                if (col>0) Block(x-gap/2,top,1,box.height,steel);
                int first=col*groups,count=0;
                for (int i=first;i<first+groups;i++) count+=controls[i].rows.Length;
                float pitch=(box.height-groups*heading-(groups-1)*sectionGap)/count;
                for (int i=first;i<first+groups;i++)
                {
                    var (group,rows)=controls[i];
                    Text(group,x,top+11,20,ice,Type.Heavy,max:width);
                    top+=heading;
                    GuideKeys(i,x,top,width,pitch,14,17);
                    top+=rows.Length*pitch+sectionGap;
                }
            }
        }

        void GuideKeys(int topic,float x,float top,float width,float pitch,float keySize,float textSize)
        {
            var rows=controls[topic].rows;
            float inset=CompactMenu?14:6;
            float keyWidth=CompactMenu?244:72;
            foreach (var row in rows)
                keyWidth=Mathf.Max(keyWidth,Length(row.keys,keySize,Type.Mono,.22f)+2*inset);
            float left=x+keyWidth+inset+4;
            foreach (var (keys,action) in rows)
            {
                float cy=top+pitch/2;
                Block(x,top+1,keyWidth,pitch-2,slate);
                Code(keys,x+inset,cy,calm,keySize);
                Text(action,left,cy,textSize,paper,max:x+width-left);
                top+=pitch;
            }
        }

        void GuideEssentials(Rect box)
        {
            var layout=PreviewingBattle?play.SelectedLayout:Game.Map.Layout;
            var rules=PreviewingBattle?play.Setup:Game.Rules;
            float x=box.x,y=box.y;
            const float width=400;
            Text(layout.Name,x,y+16,29,white,Type.Heavy,max:215);
            Text(MatchRules.Title(rules.Mode),x+width,y+17,22,ice,Type.Heavy,Align.Right,max:175);
            Text(Join(Town.District(layout)[2].name," is at the centre of ",layout.Name,"."),x,y+43,18,ice,max:width);
            // Keep the last legend row at the same height with two or four armies.
            float mapWidth=rules.TeamCount>2 ? 375 : 395;
            var map=new Rect(x+(width-mapWidth)*.5f,y+62,mapWidth,mapWidth*.8f);
            DistrictChart(map,layout,rules);
            Border(map,steel);
            Text(Objective(rules,layout),x,y+427,22,white,Type.Heavy,max:width);
            Text(ObjectiveDetail(rules,layout),x,y+456,18,paper,max:width);
            Text(ModeTip(rules),x,y+481,18,paper,max:width);

            float left=x+width+46,span=box.xMax-left;
            Block(left-23,y,1,box.height,steel);
            float top=y;
            void Tip(string title,string detail,string extra=null)
            {
                if (top>y) Block(left,top-5,span,1,steel);
                Text(title,left,top+10,20,ice,Type.Heavy,max:span);
                Text(detail,left,top+34,18,paper,max:span);
                if (extra!=null) Text(extra,left,top+56,18,paper,max:span);
                top+=extra==null?56:78;
            }
            Tip("Look around","Pan with WASD, zoom with the wheel and turn with Q/E. Home shows your base.");
            Tip("Give an order","Click a squad or drag a box. Right-click to move. Portraits only inspect.",
                FirstOrder(rules,layout));
            Tip("Keep a base supplied","Click a forward base and choose "+AddSupplyTruck+" for repeat deliveries.",
                "Use Send truck for one you own. Click Delivery to upgrade the convoy at HQ.");
            Tip("Build","Press Z, choose a card and click a green site. Check the cost and time.",
                "An excavator builds. Right-click a job with infantry to help.");
            Tip("Draw a trench","Press T and drag. As drawn follows your hand. Try Straight or Zigzag.",
                "V pins a point in As drawn. Undo point removes it. Release on green.");
            Tip("Map and radio","M opens Map. L opens Radio. N visits urgent reports. Shift+N returns.");
            Tip("Clock and menus",play.Lan.Active ? "Space calls a vote. The host can resume or change speed directly." :
                "Space pauses or resumes. Give orders while paused. [ and ] set speed.",
                "Esc cancels or opens Menu. F1 opens this guide. F2 restores the HUD.");
        }

        void Guide(Rect r)
        {
            float x=r.x,y=r.y;
            int page=play.GuidePage;
            HoldfastMark(x,y+23,40);
            Text("Field guide",x+50,y+23,40,white,Type.Heavy,max:145);
            Option(new Rect(x+210,y,158,46),"Essentials",Action.GuidePage,page==0,0);
            Option(new Rect(x+374,y,158,46),"Controls",Action.GuidePage,page==1,1);
            Option(new Rect(x+538,y,158,46),"Training",Action.GuidePage,page==2,2);
            bool topics=CompactMenu && page==1;
            float middle=(x+696+r.xMax-166)/2;
            Code(topics?"Up / Down for topics":"Left / Right or Tab",middle,y+23,quiet,CompactMenu?22:14,Align.Center);
            var box=new Rect(x,y+77,r.width,r.height-77);
            if (page==2) TrainingPage(box);
            else if (page==1) GuideControls(box);
            else GuideEssentials(box);
        }
    }
}
