using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void Button(Rect box,string text,Action action,bool emphasis = false,int id = 0)
        {
            bool hot=Hitbox(box,action,id:id);
            if (emphasis) ActionBand(box,hot);
            else ControlFace(box,hot);
            Text(text,box.center.x-(emphasis?9:0),box.center.y,20,emphasis?ink:paper,Type.Heavy,Align.Center,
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
            Shade(box,Fade(ground,left/255f),Fade(ground,right/255f));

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
            const float width=1056;
            var r=new Rect((w-width)/2,(h-572)/2,width,572);
            PanelPlate(new Rect(r.x-30,r.y-34,r.width+60,r.height+64),ink);
            bool settings=play.Menu==Panel.Options;
            Button(new Rect(r.xMax-166,r.y,166,46),settings?"Field guide":"Back    [Esc]",settings?Action.Guide:Action.Back,!settings);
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
        static bool DefendsBase(BattleMode mode,int side) =>
            side==1 && mode==BattleMode.Holdout || side==-1 && mode==BattleMode.Breakthrough;
        string ArmyLabel(MatchRules rules,int side) => Join(MatchRules.TeamName(side),"  /  ",FactionName(rules.FactionFor(side)));
        string YourArmy(MatchRules rules) => Join("You command ",ArmyLabel(rules,play.Lan.LocalSide));
        static readonly string[] armyInitials=new string[4];

        void DistrictChart(Rect box,Vale layout,MatchRules rules)
        {
            bool setup=play.Menu==Panel.Setup;
            Survey(box,layout);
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
                if (setup && (rules.Mode==BattleMode.Conquest || DefendsBase(rules.Mode,side)))
                {
                    float pulse=Mathf.Repeat(play.MenuTime*.55f,1);
                    Dot(center,36+pulse*46,Fade(white,.9f*(1-pulse)),true);
                    Dot(center,34,white,true);
                }
                Dot(center,22,color);
                if (multi) Text(armyInitials[i]??=MatchRules.TeamName(side).Substring(0,1),center.x,center.y,16,ink,Type.Heavy,Align.Center);
                else Icon(10,center.x-7,center.y-7,14,ink);
                if (setup || play.Menu==Panel.Guide)
                {
                    var faction=rules.FactionFor(side);
                    float left=box.x+(multi?(i%2)*box.width*.5f:setup?6+i*215:i*207);
                    float top=box.yMax+(multi?5+21*(i/2):setup?13:10);
                    Crest(faction,left,top,18,color);
                    Text(multi?ArmyLabel(rules,side):Join("FOB ",ArmyLabel(rules,side)),
                        left+(setup?26:24),top+9,setup?18:17,paper,Type.Heavy,max:setup?176:169);
                }
            }
            if (!rules.Towns) return;
            var district=Town.District(layout);
            for (int i=0;i<district.Length;++i)
            {
                var place=district[i];
                var center=new Vector2(box.x+box.width*place.point.x/layout.Size.Width,
                    box.yMax-box.height*place.point.y/layout.Size.Height);
                Dot(center,16,ink);
                int owner=PreviewingBattle ? 0 : Game.Towns[i].Owner;
                Dot(center,10,setup ? amber : OwnerTint(owner),ring:!setup && owner==0);
                if (setup) Tag(place.name,center+Vector2.up*19,paper,14,bounds:box);
            }
        }

        static readonly Action[] titleLinks=System.Array.FindAll(new[]{Action.Setup,Action.Lan,Action.Training,Action.Guide,
            Action.Options,Action.WhatsNew,Action.Updates,Action.Quit},action=>action!=Action.Lan || LanLink.Supported);
        static readonly Action[] browserLinks={Action.Setup,Action.Training,Action.Options,Action.Guide,Action.WhatsNew};
        static readonly Action[] pauseLinks={Action.Back,Action.Options,Action.Guide,Action.Restart,Action.Leave};
        static readonly Action[] lanLinks={Action.Back,Action.Options,Action.Guide,Action.Leave};
        Action[] MenuLinks => play.Menu==Panel.Main
            ? Application.platform==RuntimePlatform.WebGLPlayer ? browserLinks : titleLinks
            : play.Lan.Active ? lanLinks : pauseLinks;
        int MenuCount => MenuLinks.Length;
        internal void NavigatePlayMode()
        {
            if (MenuLinks[1]==Action.Lan) MenuFocus=MenuFocus==0 ? 1 : 0;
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
                Action.Setup=>"Single player", Action.Lan=>"Local multiplayer", Action.Updates=>"Updates", Action.Back=>play.Paused || play.Lan.Active?"Back to field":"Resume",
                Action.Training=>id==1?"Replay training":training.Completed>0?"Resume training":"Learn to play",
                Action.Options=>"Settings", Action.Guide=>"Field guide", Action.WhatsNew=>"What's new", Action.Quit=>"Quit game",
                Action.Restart=>"Restart battle", _=>"Leave battle"
            };
            bool focused=MenuFocus==index;
            bool main=play.Menu==Panel.Main;
            bool mode=action is Action.Setup or Action.Lan;
            var box=new Rect(x,y,main ? 462 : 392,mode ? 80 : index==0 ? 62 : 46);
            // Pause links never overlap. Highlight the new bounds on the first draw after a menu change.
            if (!main && box.Contains(mouse)) hover=(action,id);
            bool hot=Hitbox(box,action,id:id);
            if (focused) ActionBand(box,hot);
            else if (mode || hot) ControlFace(box,hot);
            var color=focused?ground:hot?white:paper;
            if (mode)
            {
                bool solo=action==Action.Setup;
                Icon(solo?10:27,x+16,y+22,36,focused?ground:amber);
                Text(label,x+69,y+27,26,color,Type.Heavy);
                Text(solo?"Choose a district and face the AI":"Host or join a LAN game for 2–4 players",
                    x+69,y+55,17,focused?ink:ice,max:box.width-112);
                if (focused) Code("ENTER",box.xMax-57,y+27,ground,13,Align.Right);
                return;
            }
            Text(label,x+16,box.center.y,index==0?27:21,color,Type.Heavy);
            if (focused && action is Action.Training or Action.Updates)
                Code("ENTER",x+32+Length(label,21,Type.Heavy),box.center.y,ground,13);
            if (action==Action.Training)
            {
                bool fresh=training.Completed==0;
                string key=fresh?"GUIDED BATTLE":Join(Number(training.Completed)," / ",Number(training.Count));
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

        static string Season(District district) => district switch
        {
            District.Frostmill => "FIRST SNOW",
            District.DryHollow => "DRY SEASON",
            District.WhiteBasin => "DEEP SNOW",
            District.RedSalt => "HIGH DESERT",
            _ => "LOW WATER"
        };

        static string DistrictDetail(District district) => district switch
        {
            District.Frostmill => "Snow   /   Reservoirs, rail yards and ridge passes",
            District.DryHollow => "Summer   /   Open ridges and scattered farms",
            District.WhiteBasin => "Snow   /   Broad shelves around a low basin",
            District.RedSalt => "Desert   /   Five towns, salt flats and dune passes",
            _ => "Summer   /   Orchards, river farms and freight roads"
        };

        string Objective(MatchRules rules,Vale layout)
        {
            if (rules.Towns && layout.OpenCountry) return Phrase("Hold flags to score {0} points.",rules.TownTarget);
            if (rules.Deadline==0 || BriefingSide==1) return rules.Objective;
            return DefendsBase(rules.Mode,BriefingSide) ? "Hold FOB Thorn until time runs out." : "Take FOB Alder before time runs out.";
        }

        static string ControlPoint(Vale layout) => layout.OpenCountry?"flag":"town";

        string ObjectiveDetail(MatchRules rules,Vale layout)
        {
            if (rules.Towns)
                return Join("Each uncontested ",ControlPoint(layout)," scores 1/s. Hold three for ",Join(Minutes(rules.TownTarget/3),"."));
            if (rules.Mode==BattleMode.Conquest)
                return rules.TeamCount>2 ? "Rival armies contest each other at a base. Use O to cycle their yards." :
                    "You can retake a lost base while you still hold another.";
            return DefendsBase(rules.Mode,BriefingSide)
                ? Join("You lose if ",MatchRules.TeamName(BriefingSide)," falls. Take all enemy FOBs to win early.")
                : "You lose if time expires or your last FOB falls.";
        }

        // Use the printed survey while the real terrain is still being built.
        // The four sections follow the builder, regardless of frame rate.
        void LoadingPage()
        {
            Hitbox(new Rect(0,0,w,h),Action.Block);
            Paint(new Rect(0,0,w,h),ground);
            float x=w*.065f,mid=h*.5f;
            float size=Mathf.Min(w*.46f,h*.91f);
            var map=new Rect(w-x-size,mid-size*.4f,size,size*.8f);
            Paint(map,paper,SurveyArt(play.SelectedDistrict));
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
                play.LoadStage<2 ? Season(play.SelectedDistrict) : MatchRules.Title(Game.Rules.Mode);
            Text(context,x+width,mid+92,18,ice,Type.Heavy,Align.Right,max:width-pitch);
            Text(DistrictDetail(play.SelectedDistrict),x,mid+148,20,paper,max:width);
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
            const float masthead=120,divider=12,statsSpace=32,linkHeight=40;
            static float Row(Action item) => item is Action.Setup or Action.Lan ? 88 : 46;
            static bool Divided(Action item) => item is Action.Training or Action.Quit;
            float height=masthead;
            foreach (var item in MenuLinks) height+=Row(item)+(Divided(item)?divider:0);
            float x=w*.065f,top=(h-height)*.5f,right=w-x;
            // Keep the bottom wash behind the last actions, and the sharing link above the stats line.
            var link=new Rect(right-392,h-statsSpace-linkHeight,392,linkHeight);
            float floor=link.y-36;
            Shade(new Rect(0,floor-114,w,h-floor+114),Fade(ground,0),Fade(ground,.86f),true);
            Wordmark(x,top+44,81);
            float y=top+masthead;
            for (int i=0;i<MenuCount;i++)
            {
                var item=MenuLinks[i];
                if (Divided(item))
                {
                    Block(x,y+2,462,1,steel);
                    y+=divider;
                }
                MenuLink(x,y,i);
                y+=Row(item);
            }
            // The landscape, position and weather belong to the live title camera.
            Icon(28,right-Mathf.Min(220,Length(layout.Name,32,Type.Heavy))-44,floor-34,32,calm);
            Text(layout.Name,right,floor-18,32,white,Type.Heavy,Align.Right,max:220);
            Code(Season(layout.Id),right,floor+15,amber,16,Align.Right);
            var prefs=play.Prefs;
            if (prefs.ShareMatches && play.Recording)
            {
                bool hot=Hitbox(link,Action.SettingsPage,id:prefs.DiagnosticsPage);
                if (hot) ControlFace(link,true);
                Text("Databuddy match summaries on",link.x+10,link.center.y,16,hot?white:paper,max:278);
                Text("Change",right-8,link.center.y,17,amber,Type.Heavy,Align.Right);
            }
            if (play.Updates.OfferPending) UpdateNotice(right,Mathf.Max(36,top));
        }

        void MenuPage()
        {
            if (play.Menu==Panel.Main) { TitlePage(); return; }
            var layout=Game.Map.Layout;
            float x=w*.072f,y=(h-526)*.5f;
            HoldfastMark(x,y+17,48);
            Text(Upper(MatchRules.Title(Game.Rules.Mode)),x+65,y+17,18,amber,Type.Heavy,spacing:4);
            if (play.Lan.Active) Text(YourArmy(Game.Rules),x+310,y+17,20,paper,Type.Heavy,max:w*.48f-310);
            Text(play.Lan.Active?(play.Lan.Versus?"LAN VERSUS":"LAN CO-OP"):"PAUSED",x-5,y+100,126,white,Type.Heavy,spacing:2,max:w*.48f);
            string notice=play.Lan.VoteId!=0 ? Join(VoteQuestion,play.Lan.MyVote==0 ? "   Return to the field to vote." : "   Vote recorded") :
                play.Paused?"Paused for every player.":"The battle continues while this menu is open.";
            Text(play.Lan.Active?notice:Objective(Game.Rules,layout),x,y+180,22,paper,max:w*.51f);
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
            Text(Season(layout.Id),left,plate.y+68,17,quiet,Type.Heavy,max:212);
            Block(left,plate.y+88,210,1,steel);
            Icon(23,left,plate.y+103,20,amber);
            Code(Join(Clock(),"   /   2027"),left+28,plate.y+113,amber,15);
        }

        static readonly (string topic,int icon,int picture,string title,string first,string second,string third)[] news =
        {
            ("Highlights",28,Art(Works.Outpost).picture,GameName+" 1.2.1",
                "Look for the fortress icon on the new desktop downloads.",
                "Large updates can download several parts at once.",
                "Pause at any time and resume from the last saved part."),
            ("Supply",Insignia(Role.Hauler),Picture(Role.Hauler),"Send a truck",
                "Open Map, then Supply. Select Send beside a shortage.",
                "Trucks choose where to load and wait clear of fighting.",
                "Select a truck to see its route or why it stopped."),
            ("Free Towns",30,Picture(Profile.FieldBus),"Lead the Free Towns",
                "Choose Free Towns in Single player to play as the rebels.",
                "Press K to choose extra people or supplies.",
                "Park the command bus at a town to call volunteers and keep it."),
            ("Bases",Glyph(Works.ForwardBase),Art(Works.ForwardBase).picture,"Contested bases",
                "Unopposed infantry take a base in 20 seconds.",
                "Outnumber defenders two to one to take it in a minute.",
                "More defenders can reverse progress. Town flags are unchanged."),
            ("LAN",27,Art(Works.Relay).picture,"Co-op, teams or free-for-all",
                "Up to four players can share armies or fight independently.",
                "The host picks each faction. AI runs unclaimed armies.",
                "Use F5 to scan again or paste the host's address."),
            ("Training",29,Picture(Role.Engineer),"Learn in a battle",
                "Learn to play guides you to your first flag.",
                "Follow the gold marks. You give every order.",
                "Use F1 → Training to practise steps you skipped."),
            ("Snow",28,Picture(Role.Mole),"Tracks across the snow",
                "Look closely at the ground on Frostmill and White Basin.",
                "Boots kick up powder. Tyres press ridges into the snow.",
                "Soot follows the broken edges of the displaced snow."),
            ("Recruiting",Insignia(Role.Line),Picture(Role.Line),"Choose your first orders",
                "Your faction's full roster is available from the start.",
                "Units cost more. Check supplies and people on each card.",
                "Hover over Delivery to see what the next convoy brings."),
            ("Updates",46,Picture(Role.Workshop),"Smaller downloads",
                "The game reuses matching data from your installed copy.",
                "It chooses the download with the fewest bytes left.",
                "Choose Install and restart when you're ready."),
            ("Transport",Insignia(Role.Warden),Picture(Role.Warden),"Move squads by vehicle",
                "Select infantry and right-click a parked vehicle.",
                "Wait for the squad to board, then drive to cover.",
                "Choose Unload or press Shift+U to get everyone out.")
        };

        internal int NewsIndex { get; private set; }

        internal void SelectNews(int index)
        {
            if ((uint)index>=news.Length || index==NewsIndex) return;
            NewsIndex=index;
            // The bus shares its slot with the motor pool on the standard sheet.
            int picture=news[index].picture;
            UsePortraits(picture==Picture(Profile.FieldBus) || Game.Own.FreeTowns && picture!=Picture(Role.Workshop));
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
            Portrait(item.picture,x+width-96,y+71,96);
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
            Paint(map,paper,SurveyArt(lan.Map));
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
                Crest(faction,choice.x+9,choice.center.y-9,18,BriefingTint(side));
                string label=faction==Faction.FreeTowns?"Free Towns (Rebels)":FactionName(faction);
                Text(label,choice.x+36,choice.center.y,18,paper,Type.Heavy,max:choice.width-62);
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
            Paint(field,ground);
            Border(field,editing || over?amber:steel);
            Text(empty?"Type host IPv4":lan.Address,right+14,field.center.y,20,empty?quiet:white,Type.Mono);
            float caret=right+9+(empty?0:Length(lan.Address,20,Type.Mono)+8);
            if (editing && (!play.MenuMotion || Mathf.Repeat(Time.unscaledTime,1)<.65f))
                Block(caret,field.y+13,2,24,amber);
            Button(new Rect(field.xMax-88,field.y+4,84,42),empty?"Paste":"Clear",empty?Action.LanPaste:Action.LanClear);
            if (!empty) LanChoice(new Rect(right,y+382,field.width,50),"Join",Action.LanJoin,editing);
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

        static string FactionName(Faction faction) => faction switch
        {
            Faction.Union => "Union", Faction.Frontier => "Frontier", _ => "Free Towns"
        };

        // Match the field markings on the gantry, flag and district vehicles.
        void Crest(Faction faction,float x,float y,float size,Color32 tint)
        {
            float k=size/24;
            if (faction==Faction.Union)
            {
                for (int i=0;i<2;i++)
                    Block(x+(4+i*10)*k,y+2*k,6*k,15*k,tint);
                Block(x+k,y+19*k,22*k,4*k,tint);
            }
            else if (faction==Faction.FreeTowns)
            {
                for (int i=0;i<3;i++) Block(x+k,y+(2+i*8)*k,22*k,4*k,tint);
            }
            else
            {
                for (int i=0;i<2;i++)
                {
                    float top=y+(1+i*9)*k;
                    Quad(new(x,top+7*k),new(x+12*k,top),new(x+12*k,top+6*k),new(x,top+13*k),tint,default);
                    Quad(new(x+12*k,top),new(x+24*k,top+7*k),new(x+24*k,top+13*k),new(x+12*k,top+6*k),tint,default);
                }
            }
        }

        void FactionChoice(Rect box,Faction faction)
        {
            bool selected=play.Setup.AlderFaction==faction;
            bool hot=Hitbox(box,Action.ChooseFaction,id:(int)faction);
            ControlFace(box,hot,selected);
            var title=selected?ground:white;
            var copy=selected?ground:paper;
            Crest(faction,box.x+10,box.y+9,22,selected?ground:amber);
            Text(FactionName(faction),box.x+39,box.y+20,21,title,Type.Heavy,max:box.width-69);
            if (selected)
            {
                var p=new Vector2(box.xMax-16,box.y+20);
                Stroke(p+new Vector2(-7,0),p+new Vector2(-2,5),3,ground);
                Stroke(p+new Vector2(-3,5),p+new Vector2(7,-6),3,ground);
            }
            var (first,second,third)=faction switch
            {
                Faction.Union => ("Stocked posts speed up","building. Each depot","adds a unit slot."),
                Faction.Frontier => ("Park a loaded truck","off road for first aid","and radio coverage."),
                _ when play.Setup.Towns => ("Rebels start with extra","volunteers and a pickup.","Ring bells to recruit."),
                _ => ("Rebels get a pickup","and faster conversions.","AT teams fight tanks.")
            };
            Text(first,box.x+10,box.y+44,16,copy,max:box.width-20);
            Text(second,box.x+10,box.y+63,16,copy,max:box.width-20);
            Text(third,box.x+10,box.y+82,16,copy,max:box.width-20);
        }

        static readonly string[] difficulties=System.Enum.GetNames(typeof(Difficulty));
        static readonly string[] rivalHelp=new string[difficulties.Length];
        static readonly BattleMode[] setupModes={BattleMode.TownControl,BattleMode.Conquest,BattleMode.Holdout,BattleMode.Breakthrough};
        static readonly string[] setupTitles=System.Array.ConvertAll(setupModes,MatchRules.Title);
        static readonly int[] durationOptions={5,10,15,20,30};
        static readonly int[] goalOptions={Town.Short,Town.Medium,Town.Standard,Town.Long};
        static readonly int[] stockOptions={100,200,300};

        void BattleSetup()
        {
            float x=w*.5f-517,y=h*.5f-300;
            var rules=play.Setup;
            var layout=play.SelectedLayout;
            bool multi=rules.TeamCount>2;
            PanelPlate(new Rect(x-28,y-16,1090,632),ink);
            Block(x+575,y+20,1,560,steel);
            HoldfastMark(x,y+27,46);
            Text(play.Lan.Lobby?"Game settings":play.Lan.Hosting?"Host game":"New battle",x+58,y+27,42,white,Type.Heavy);
            Code(Season(layout.Id),x+545,y+29,amber,15,Align.Right);
            Block(x,y+59,546,1,steel);
            Text(play.Lan.Hosting?"Faction at FOB Alder":"Your faction",x,y+80,19,paper,Type.Heavy);
            if (play.Lan.Hosting)
                Text(BriefingSide==1 ? "Choose teams and other factions in the lobby." : YourArmy(rules),
                    x+546,y+80,17,quiet,align:Align.Right,max:345);
            FactionChoice(new Rect(x,y+98,178,96),Faction.Union);
            FactionChoice(new Rect(x+184,y+98,178,96),Faction.Frontier);
            FactionChoice(new Rect(x+368,y+98,178,96),Faction.FreeTowns);
            Text("Game mode",x,y+217,19,paper,Type.Heavy);
            var map=new Rect(w-x-424,y+54,424,339);
            Block(map.x,y+53,map.width,1,steel);
            var preview=multi ? new Rect(map.x+15,map.y,394,315) : map;
            DistrictChart(preview,layout,rules);
            Border(preview,steel);
            Text(layout.Name,map.x,map.y-27,27,white,Type.Heavy);
            Code(Join(Number(layout.Size.Width)," x ",Number(layout.Size.Height)," m"),map.xMax,map.y-27,quiet,14,Align.Right);
            for (int i=0;i<FieldGame.DistrictCount;i++)
            {
                var id=(District)i;
                var slot=i<4 ? new Rect(map.x+215*(i%2),y+428+38*(i/2),209,34) :
                    new Rect(map.x,y+504,map.width,34);
                Option(slot,Vale.Title(id),Action.District,layout.Id==id,i);
            }
            Text(DistrictDetail(layout.Id),map.x,y+553,18,paper,max:map.width);
            Text(layout.OpenCountry ? Phrase("Your main FOB adds {0} unit slots.",Force.OpenSlots) :
                Phrase("Build a bunkhouse for {0} more unit slots.",Blueprint.Of(Works.Bunkhouse).Slots),
                map.x,y+576,18,quiet,max:map.width);
            for (int i=0;i<setupModes.Length;i++)
            {
                var mode=setupModes[i];
                if (multi && mode is BattleMode.Holdout or BattleMode.Breakthrough) continue;
                Option(new Rect(x+137*i,y+235,133,44),setupTitles[i],Action.ChangeMode,rules.Mode==mode,(int)mode);
            }
            if (multi) Text("Timed modes need two armies.",x+290,y+257,18,quiet,max:256);
            Text(Objective(rules,layout),x,y+302,21,white,Type.Heavy,max:546);
            Text(ObjectiveDetail(rules,layout),x,y+328,18,quiet,max:546);
            Block(x,y+350,546,1,steel);
            if (rules.Deadline>0)
                Choices(x,y+361,"Minutes",Action.Duration,rules.Minutes,durationOptions);
            else if (rules.Towns)
                Choices(x,y+361,"Point goal",Action.TownGoal,rules.TownTarget,goalOptions);
            else
            {
                Text("Time limit",x,y+382,20,paper,Type.Heavy);
                Text("Unlimited",x+546,y+382,20,quiet,align:Align.Right);
            }
            Choices(x,y+412,"Supplies per side",Action.Stock,rules.Supplies,stockOptions);
            Text("Difficulty",x,y+484,20,paper,Type.Heavy);
            for (int i=0;i<difficulties.Length;i++)
                Option(new Rect(x+186+i*121,y+463,116,42),difficulties[i],Action.Rival,(int)rules.Rival==i,i);
            Text(play.Lan.Hosting ? "Difficulty applies to all AI armies, including after a disconnect." :
                (rivalHelp[(int)rules.Rival]??=$"Rival reviews plans every {rules.ReviewInterval/20f:0.#}s and responds after {rules.StaffDelay/20}s."),
                x,y+524,17,quiet,max:546);
            Button(new Rect(x,y+544,144,54),"Back   [Esc]",Action.Back);
            Button(new Rect(x+165,y+544,381,54),play.Lan.Lobby?"Apply settings    [Enter]":
                play.Lan.Hosting?"Host game    [Enter]":"Deploy    [Enter]",Action.Deploy,true);
        }

        void Option(Rect box,string text,Action action,bool selected,int id)
        {
            bool hot=Hitbox(box,action,id:id);
            ControlFace(box,hot,selected);
            Text(text,box.center.x,box.center.y,20,selected?ground:hot?white:paper,Type.Heavy,Align.Center,max:box.width-10);
        }

        void Choices(float x,float y,string label,Action action,int value,int[] options)
        {
            const float span=546;
            Text(label,x,y+21,20,paper,Type.Heavy);
            float indent=span*.34f,width=(span-indent+5)/options.Length;
            for (int i=0;i<options.Length;i++)
                Option(new Rect(x+indent+i*width,y,width-5,44),Number(options[i]),action,value==options[i],options[i]);
        }

        void Settings(Rect r)
        {
            var prefs=play.Prefs;
            float y=r.y;
            const float rail=190, label=232, rowsHeight=384, gap=4;
            float x=r.x+rail+34, controls=x+label, span=r.xMax-controls;
            float top=y+70,railPitch=rowsHeight/prefs.Pages.Length;
            string category=prefs.Pages[prefs.Page].name;
            HoldfastMark(r.x,y+23,40);
            Text("Settings",r.x+50,y+23,40,white,Type.Heavy,max:rail-50);
            Text(category,x,y+23,30,white,Type.Heavy);
            Code(prefs.Page==0?$"{Screen.width} x {Screen.height}   /   {Screen.currentResolution.refreshRateRatio.value:0.##} Hz":"SAVED AUTOMATICALLY",r.xMax-rail,y+25,quiet,14,Align.Right);
            Block(x-17,top,1,rowsHeight-gap,steel);
            for (int i=0;i<prefs.Pages.Length;i++)
            {
                var item=new Rect(r.x,top+i*railPitch,rail,railPitch-gap);
                bool active=prefs.Page==i;
                bool hot=Hitbox(item,Action.SettingsPage,id:i);
                ControlFace(item,hot,active);
                Text(prefs.Pages[i].name,item.x+16,item.center.y,21,active?ground:hot?white:paper,Type.Heavy,max:rail-28);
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
                Text(active<0?"Preset   /   Custom":"Preset",x,top+height/2,21,amber,Type.Heavy);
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
                if (over) help=item.Help;
                Text(item.Name,x,cy,21,over?amber:paper,Type.Heavy,max:label-12);
                if (prefs.MixerSlider(item))
                {
                    float left=controls+64,track=span-164;
                    Block(left,cy-2,track,4,steel);
                    Block(left,cy-2,track*item.Factor,4,amber);
                    for (int i=0;i<5;i++)
                    {
                        float cx=left+track*i/4;
                        bool hot=Hitbox(new Rect(cx-track/8,at,track/4,height),Action.SetPreference,id:row*10+i);
                        Dot(new Vector2(cx,cy),i==item.Selected?15:7,hot?white:i<=item.Selected?amber:steel);
                    }
                    Text(item.Labels[item.Selected],r.xMax,cy,20,paper,align:Align.Right);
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
                else if (item==prefs.FogOfWar && Game.Rules.Versus)
                {
                    inactive=Join("On in versus   /   Solo and co-op   ",item.Labels[item.Selected]);
                    if (over) help="Fog of war stays on in versus. Change your solo and co-op setting from the main menu.";
                }
                else if (!prefs.Post.Enabled && (item==prefs.Bloom || item==prefs.Exposure || item==prefs.Contrast))
                    inactive=Join("Saved   ",item.Labels[item.Selected],"   /   Post-processing off");
                if (inactive!=null)
                {
                    Text(inactive,controls+span/2,cy,20,quiet,Type.Heavy,Align.Center,max:span);
                    continue;
                }
                if (item==prefs.Size || item==prefs.Refresh)
                {
                    Action cycle=item==prefs.Size?Action.CycleResolution:Action.CycleRefresh;
                    Button(new Rect(controls,at,64,height),"<",cycle,id:-1);
                    Button(new Rect(r.xMax-64,at,64,height),">",cycle,id:1);
                    Text(item.Labels[item.Selected],controls+span/2,cy,21,amber,Type.Heavy,Align.Center);
                    continue;
                }
                float width=(span+6)/item.Labels.Length;
                int selected=item.Selected;
                for (int i=0;i<item.Labels.Length;i++)
                    Option(new Rect(controls+i*width,at,width-6,height),item.Labels[i],Action.SetPreference,selected==i,row*10+i);
            }
            if (prefs.Page==prefs.DiagnosticsPage)
            {
                Text("Local keeps logs here for 14 days. Off stops recording.",x,y+374,18,paper,max:r.xMax-x);
                Text(!MatchSharing.Allowed ? "Your browser privacy settings block Databuddy." :
                    "Share sends results and performance totals to Databuddy. No names, IDs or logs.",x,y+400,18,paper,max:r.xMax-x);
                Text("Reset Gameplay keeps your diagnostics choice.",x,y+426,18,quiet,max:r.xMax-x);
            }
            if (System.Array.IndexOf(prefs.Rows,prefs.Mute)>=0 && (prefs.Mute.Enabled || !prefs.Volume.Enabled))
                Text(prefs.Mute.Enabled?"All sounds muted":"Master volume at 0%",r.x+rail/2,y+480,18,amber,Type.Heavy,Align.Center,max:rail);
            Shade(new Rect(x,y+460,r.xMax-x,40),slate,ink);
            Text(help,x+12,y+480,18,paper,max:r.xMax-x-24);
            Block(r.x,y+505,r.width,1,steel);
            Button(new Rect(r.x,y+520,rail,50),"Back    [Esc]",Action.Back,true);
            Button(new Rect(r.xMax-210,y+520,210,50),Join("Reset ",category),Action.Defaults);
        }

        void AfterAction()
        {
            bool win=Game.Winner==Game.Viewer;
            bool lan=play.Lan.Active;
            int armies=Game.Rules.TeamCount;
            bool multi=armies>2;
            var r=new Rect(w/2-468,h/2-211,936,527);
            PanelPlate(new Rect(r.x,r.y-105,r.width,545),ink);
            Block(r.x,r.y-105,r.width,4,win?calm:accent);
            Shade(multi?new Rect(r.x+575,r.y-50,331,144):new Rect(r.x+620,r.y+4,286,90),slate,ink,true);
            Code($"{Upper(MatchRules.Title(Game.Rules.Mode))}   /   {Game.Ticks/1200:00}:{Game.Ticks/20%60:00} ELAPSED",r.x+35,r.y-78,amber,16);
            Text(lan?YourArmy(Game.Rules):play.Training.BattleResult,r.xMax-30,r.y-78,20,calm,Type.Heavy,Align.Right);
            Text(win?"VICTORY":"DEFEAT",r.x+32,r.y-5,96,win?paper:accent,Type.Heavy,spacing:2);
            string ending=lan && Game.Rules.Deadline==0 ? Join(MatchRules.TeamName(Game.Winner),Game.Rules.Towns ?
                Phrase(" won with {0} points.",Game.Score(Game.Winner)) : " is the last army with a base.") :
                Game.Viewer==-1 ? ThornEnding : Game.Result switch
            {
                Ending.TownsWon => $"Your company won the race to {Game.Rules.TownTarget} points.",
                Ending.TownsLost => $"The rival won the race to {Game.Rules.TownTarget} points.",
                Ending.BasesTaken => "All enemy FOBs have fallen.",
                Ending.BasesLost => "Your last FOB has fallen.",
                Ending.AlderLost => "FOB Alder fell before the deadline.",
                Ending.ThornTaken => "FOB Thorn was taken in time.",
                Ending.Held => "You held FOB Alder until the deadline.",
                _ => "Time expired with FOB Thorn still standing."
            };
            Text(ending,r.x+35,r.y+76,24,paper,max:multi?525:590);
            if (Game.Rules.Towns)
                for (int i=0;i<Game.Towns.Count;++i)
                {
                    var town=Game.Towns[i];
                    float x=r.x+35+i*174;
                    Dot(new Vector2(x+5,r.y+110),10,OwnerTint(town.Owner),ring:town.Owner==0);
                    Text(town.Name+" / "+TownState(town),x+16,r.y+110,15,town.Contested?amber:OwnerTint(town.Owner),max:151);
                }
            Block(r.x+30,r.y+132,r.width-60,1,steel);
            Block(r.x+30,r.y+398,r.width-60,1,steel);
            Block(r.center.x,r.y+152,1,armies==3?109:246,steel);
            if (multi) Block(r.x+30,r.y+264,r.width-60,1,steel);
            for (int i=0;i<armies;i++)
            {
                int side=MatchRules.SideAt((MatchRules.IndexOf(Game.Viewer)+i)%armies);
                int held=Game.Of(side).Bases;
                var desk=Game.Desk(side);
                int wounded=0,lost=0,recovered=0;
                foreach (var group in desk.Units)
                {
                    if (!group.Stats.Human) { lost+=group.Dead; continue; }
                    if (!group.Safe) wounded+=group.Wounded;
                    // A new recruit may be occupying a fallen person's slot.
                    for (int j=0;j<group.Fallen.Count;j++) if (group.Fallen[j].Recovered) ++recovered;
                }
                float cy=r.y+(multi?-32+i*34:28+i*40);
                string label=multi?ArmyLabel(Game.Rules,side):lan?MatchRules.TeamName(side):i==0?"You":"Rival";
                Text(label,r.x+(multi?588:645),cy,multi?20:21,lan && i==0?friendlyMark:paper,max:175);
                if (Game.Rules.Towns)
                    Code(Phrase("{0} PTS",Game.Score(side)),r.xMax-30,cy,BriefingTint(side),16,Align.Right);
                else Code(Phrase(held==1?"{0} FOB LEFT":"{0} FOBS LEFT",held),r.xMax-30,cy,held>0?calm:accent,15,Align.Right);

                // Once decided, all armies' logs are public. Use two rows for three or four armies.
                float left=armies==3 && i==2 ? r.center.x-205 : r.x+34+451*(i%2),right=left+410;
                float top=r.y+(multi?151+132*(i/2):166),bottom=multi?top+95:r.y+416;
                string heading=lan?Join(Upper(MatchRules.TeamName(side))," RADIO LOG",i==0?"  /  YOU":""):
                    i==0?"YOUR RADIO LOG":"RIVAL RADIO LOG";
                Code(heading,left,top,i==0?ice:accent,14);
                Code(Phrase("{0} HURT",wounded),right-80,top,wounded>0?amber:quiet,12,Align.Right);
                Code(Phrase("{0} KIA",desk.Fatalities),right,top,desk.Fatalities>0?accent:quiet,12,Align.Right);
                RadioRows(desk.Log,left,top+25,410,multi?23:27,multi?3:8);
                int loads=Game.Of(side).Inbound.Deliveries;
                Code(Phrase(loads==1?"{0} FOB DELIVERY":"{0} FOB DELIVERIES",loads),left,bottom,ice,11);
                Code(Phrase(lost==1?"{0} VEHICLE LOST":"{0} VEHICLES LOST",lost),right-205,bottom,lost>0?amber:quiet,11,Align.Center);
                Code(Phrase("{0} KIA RECOVERED",recovered),right,bottom,quiet,11,Align.Right);
            }
            if (lan)
            {
                Button(new Rect(r.center.x-128,r.yMax-76,256,46),"Main menu    [Enter]",Action.Main,true);
                return;
            }
            Button(new Rect(r.center.x-230,r.yMax-76,214,46),"Main menu",Action.Main);
            Button(new Rect(r.center.x+16,r.yMax-76,214,46),"Rematch    [Enter]",Action.Confirm,true);
        }

        // Endings are named from FOB Alder's side; a LAN player on Thorn reads them from theirs.
        string ThornEnding => Game.Result switch
        {
            Ending.TownsWon => $"FOB Alder's company won the race to {Game.Rules.TownTarget} points.",
            Ending.TownsLost => $"Your force won the race to {Game.Rules.TownTarget} points.",
            Ending.BasesTaken => "Your last FOB has fallen.",
            Ending.BasesLost => "All enemy FOBs have fallen.",
            Ending.AlderLost => "You took FOB Alder before the deadline.",
            Ending.ThornTaken => "FOB Thorn fell before the deadline.",
            Ending.Held => "FOB Alder held until the deadline.",
            _ => "You held FOB Thorn until time ran out."
        };

        // Three columns, read top to bottom. Keep each input beside the context in which it works.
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
                ("Backtick","Show the whole district"),
            }),
            ("Map, radio and Reaper Drone",new[] {
                ("Y","Reaper for Union and Frontier"),
                ("I / Enter","Reaper Drone, infrared / strike"),
                ("M","Map / choose Supply for stores"),
                ("K","Open or close Aid as Free Towns"),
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
                ("1-9","Select unit if no card numbers"),
                ("Tab","Select all available units"),
                ("F / I","Focus / follow soldier, then cycle"),
                ("J / C","Find stray / regroup infantry"),
            }),
            ("Give orders",new[] {
                ("Right-click","Move, board, occupy, help or target"),
                ("Shift+U","Stop and unload passengers"),
                ("Right-drag","Set arrival direction"),
                ("P then left-click","Force target on a visible enemy"),
                ("/","Toggle hold fire"),
                ("Shift+P","Clear target and fire at will"),
                ("Ctrl+Click","Right-click if enabled"),
                ("Cmd+Click","Order on Mac if enabled"),
                ("Shift+Right-click","Run or queue help"),
                ("Alt+Right-click","Fortify / fire mission"),
                ("X","Hold / clear work queue"),
                ("G","Set or clear rally point"),
            }),
            ("Houses and work sites",new[] {
                ("V","View the other floor"),
                ("Delete / Backspace","Cancel job at pointer"),
            }),

            ("Build and recruit",new[] {
                ("Z","Build / cycle Base and Defence"),
                ("Z then 3","Bunkhouse for more unit slots"),
                ("R","Recruit / cycle tabs / close"),
                ("1-9 / 0","Choose a card by its number"),
                ("Right-click","Cancel matching recruit order"),
                ("T","Trench by two clicks or drag"),
                ("B / H","Forward base / medbay"),
            }),
            ("During placement",new[] {
                ("Q / E / Drag","Turn a building"),
                ("R","Turn a building 90 degrees"),
                ("C","Hold for suggested site"),
                ("V","Hold to place alone"),
                ("Shift","Queue and keep placing"),
            }),
            ("Menus",new[] {
                ("Esc","Cancel, back or open Menu"),
                ("F1 / F2","Field guide / toggle HUD"),
                ("Arrows / Tab","Navigate / next guide page"),
                ("Enter","Select, deploy or rematch"),
                ("Num Enter","Same as Enter in menus"),
                ("Right-click","Back in menus"),
                ("N","What's new in Updates"),
            }),
        };

        void GuideControls(Rect box)
        {
            const int columns=3,groups=3;
            const float gap=28,keySize=13,heading=28,sectionGap=10;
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
                    float keyWidth=72;
                    foreach (var row in rows)
                        keyWidth=Mathf.Max(keyWidth,Length(row.keys,keySize,Type.Mono,.22f)+12);
                    foreach (var (keys,action) in rows)
                    {
                        float cy=top+pitch/2;
                        Block(x,top+1,keyWidth,pitch-2,slate);
                        Code(keys,x+6,cy,amber,keySize);
                        Text(action,x+keyWidth+10,cy,17,paper,max:width-keyWidth-10);
                        top+=pitch;
                    }
                    top+=sectionGap;
                }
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
            var map=new Rect(x,y+47,width,width*.8f);
            DistrictChart(map,layout,rules);
            Border(map,steel);
            Text(Objective(rules,layout),x,y+427,22,white,Type.Heavy,max:width);
            Text(ObjectiveDetail(rules,layout),x,y+456,18,paper,max:width);
            Text(rules.Towns ? Join("Hold a neutral ",ControlPoint(layout)," with infantry for ",Phrase("{0}s.",Town.Seconds)) :
                Phrase("Infantry take an undefended base in {0} seconds.",Site.CaptureSeconds),x,y+481,18,paper,max:width);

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
            Tip("Look around","Use WASD to pan, scroll to zoom, Q/E to turn. Home and O show bases.");
            Tip("Select units","Click a unit or drag a box. Shift-click to add or remove a unit.");
            Tip("Move",rules.Towns ? Join("Right-click ground or a ",ControlPoint(layout)," name on the map. Send infantry to claim it.") :
                "Right-click ground or a base on the map. Send infantry to take it.");
            Tip("Build and recruit","Z opens Build. R opens Recruit. Click a card or press its number.",
                "Cards show costs. Hover over Delivery to see the next load.");
            Tip("Pause and speed",play.Lan.Active ? "Space calls a majority vote. Only the host can resume or set speed directly." :
                "Space pauses or resumes. Give orders while paused. [ and ] change speed.");
            Tip("Map and radio","M opens Map. L opens Radio. N visits urgent reports. Shift+N returns.");
            Tip("Menus and help",play.Lan.Active ? "Esc cancels or opens Menu. F1 opens this guide. Neither stops play." :
                "Esc cancels or opens Menu. F1 toggles this guide. F2 restores the HUD.");
            Tip(play.Lan.Active?YourArmy(rules):"LAN for up to 4 players on desktop",
                "Share an army, split teams or play free-for-all. AI runs unclaimed armies.",
                "Choose 3–4 armies in Town Control or Conquest. Each army has its own view.");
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
            Code("Left / Right or Tab",x+792,y+23,quiet,14,Align.Center);
            var box=new Rect(x,y+77,r.width,r.height-77);
            if (page==2) TrainingPage(box);
            else if (page==1) GuideControls(box);
            else GuideEssentials(box);
        }
    }
}
