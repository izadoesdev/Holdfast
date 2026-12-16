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

        // The same slanted tail on every primary menu action. Keep the
        // entire shape, including both stripes, inside its click target.
        void ActionBand(Rect box,bool hot)
        {
            var fill=hot?white:amber;
            float cut=box.height/3;
            float tip=box.xMax-21;
            Quad(box.min,new Vector2(tip,box.y),new Vector2(tip-cut,box.yMax),new Vector2(box.x,box.yMax),fill,default);
            for (int i=0;i<2;i++)
            {
                tip+=10;
                Quad(new Vector2(tip-6,box.y),new Vector2(tip,box.y),new Vector2(tip-cut,box.yMax),
                    new Vector2(tip-cut-6,box.yMax),Fade(fill,1-i*.45f),default);
            }
        }

        // Feather the field into the type, leaving the river visible on the right.
        void Wash(Rect box,byte left,byte right)
        {
            Shade(box,new Color32(11,18,19,left),new Color32(11,18,19,right));
        }

        void Modal()
        {
            Hitbox(new Rect(0,0,w,h),Action.Block);
            bool title=play.Menu==Panel.Main || play.Menu==Panel.Pause;
            bool setup=play.Menu==Panel.Setup;
            if (play.Menu!=Panel.Lan || play.Lan.Stage!=LanStage.Browse)
            {
                lanChoice=0;
                lanAddress=null;
            }
            if (play.Menu==Panel.Main) Morning();
            float seam=title?w*.38f:setup?w*.52f:w*.67f;
            byte strength=title?(byte)213:setup?(byte)152:(byte)235;
            Wash(new Rect(0,0,seam,h),253,strength);
            Wash(new Rect(seam,0,w-seam,h),strength,title?(byte)15:setup?(byte)123:(byte)209);
            if (title) { MenuPage(); return; }
            if (play.Menu==Panel.Lan) { LanLobby(); return; }
            if (play.Menu==Panel.Updates) { UpdatePage(); return; }
            if (play.Menu==Panel.WhatsNew) { NewsPage(); return; }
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
            if (play.Menu==Panel.Options) { Settings(r); return; }
            Guide(r);
        }

        // Raking morning light, with a few motes drifting across the bright bank.
        // These live entirely in the HUD: no random state or simulation time.
        void Morning()
        {
            float t=play.MenuTime;
            int k=vertexCount;
            Block(0,0,w,h,new Color32(255,197,105,0));
            tints[k+1]=new Color32(255,204,130,126);
            k=vertexCount;
            Block(0,0,w,h,new Color32(7,19,24,0));
            tints[k+2]=tints[k+3]=new Color32(7,19,24,203);
            for (int i=0;i<58;i++)
            {
                float depth=Mathf.Repeat(i*.618f,1);
                float u=Mathf.Repeat(i*.371f+t*(.006f+.012f*depth),1);
                float v=Mathf.Repeat(i*.817f-t*.012f+.017f*Mathf.Sin(i+t*.7f),1);
                float glow=Mathf.Sin(v*Mathf.PI)*(.55f+.35f*Mathf.Sin(i*3+t));
                var p=new Vector2(w*u,h*v);
                Dot(p,4+depth*7,Fade(amber,.12f*glow));
                Dot(p,1+depth*2.7f,Fade(new Color32(255,224,155,255),glow));
            }
        }

        // Draw the logotype on a 100-unit grid so the broad strokes and cut
        // corners stay sharp even when the title fills a large display.
        float LogoScale => Mathf.Min(.85f,w*.35f/543);
        void Wordmark(float x,float y)
        {
            float s=LogoScale;
            Vector2 P(float a,float b) => new Vector2(x+a*s,y+b*s);
            void Bar(float a,float b,float width,float height) => Block(x+a*s,y+b*s,width*s,height*s,paper);
            void Band(float a,float b,float c,float d,float top,float bottom) =>
                Quad(P(a,top),P(b,top),P(d,bottom),P(c,bottom),paper,default);
            // S
            Band(13,70,0,70,0,19);
            Bar(0,19,23,21);
            Band(0,58,13,71,40,59);
            Bar(48,59,23,22);
            Band(0,71,0,58,81,100);
            // I L T L I
            Bar(82,0,23,100);
            Bar(117,0,23,100);
            Bar(140,81,40,19);
            Bar(164,0,75,19);
            Bar(190,19,23,81);
            Bar(249,0,23,100);
            Bar(272,81,40,19);
            Bar(322,0,23,100);
            // N E
            Bar(357,0,21,100);
            Quad(P(378,0),P(414,53),P(414,100),P(378,47),paper,default);
            Bar(414,0,21,100);
            Bar(447,0,23,100);
            Band(470,523,470,515,0,19);
            Bar(470,40,36,19);
            Band(470,515,470,507,81,100);
        }

        // The battle behind setup still has its old viewer. LocalSide defaults to Alder without a seat.
        bool PreviewingBattle => play.AtTitle || play.Menu is Panel.Setup or Panel.Lan;
        int BriefingSide => PreviewingBattle ? play.Lan.LocalSide : Game.Viewer;
        Color32 BriefingTint(int side) => side==BriefingSide ? friendlyMark : accent;
        static bool DefendsBase(BattleMode mode,int side) => mode==(side>0 ? BattleMode.Holdout : BattleMode.Breakthrough);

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
            for (int i=0;i<2;i++)
            {
                int side=i==0?1:-1;
                var p=i==0 ? layout.home : Battlefield.Mirror(layout.home);
                var center=new Vector2(box.x+box.width*p.x/Battlefield.Width,box.yMax-box.height*p.y/Battlefield.Height);
                var color=BriefingTint(side);
                if (setup && (rules.Mode==BattleMode.Conquest || DefendsBase(rules.Mode,side)))
                {
                    float pulse=Mathf.Repeat(play.MenuTime*.55f,1);
                    Dot(center,36+pulse*46,Fade(white,.9f*(1-pulse)),true);
                    Dot(center,34,white,true);
                }
                Dot(center,22,color);
                Icon(10,center.x-7,center.y-7,14,ink);
                if (setup || play.Menu==Panel.Guide)
                {
                    var faction=rules.FactionFor(side);
                    float left=box.x+(setup?6+i*215:i*207),top=box.yMax+(setup?13:10);
                    Crest(faction,left,top,18,color);
                    Text(Join(side>0?"FOB Alder  /  ":"FOB Thorn  /  ",FactionName(faction)),
                        left+(setup?26:24),top+9,setup?18:17,paper,Type.Heavy,max:setup?176:169);
                }
            }
            if (!rules.Towns) return;
            var district=Town.District(layout);
            for (int i=0;i<district.Length;++i)
            {
                var place=district[i];
                var center=new Vector2(box.x+box.width*place.point.x/Battlefield.Width,
                    box.yMax-box.height*place.point.y/Battlefield.Height);
                Dot(center,16,ink);
                int owner=PreviewingBattle ? 0 : Game.Towns[i].Owner;
                Dot(center,10,setup ? amber : OwnerTint(owner),ring:!setup && owner==0);
                if (setup) Tag(place.name,center+Vector2.up*19,paper,14,bounds:box);
            }
        }

        static readonly Action[] titleLinks={Action.Setup,Action.Training,Action.Options,Action.Guide,Action.WhatsNew,Action.Updates,Action.Quit,Action.Lan};
        static readonly Action[] browserLinks={Action.Setup,Action.Training,Action.Options,Action.Guide,Action.WhatsNew};
        static readonly Action[] pauseLinks={Action.Back,Action.Options,Action.Guide,Action.Restart,Action.Leave};
        static readonly Action[] lanLinks={Action.Back,Action.Options,Action.Guide,Action.Leave};
        Action[] MenuLinks => play.Menu==Panel.Main
            ? Application.platform==RuntimePlatform.WebGLPlayer ? browserLinks : titleLinks
            : play.Lan.Active ? lanLinks : pauseLinks;
        int MenuCount => MenuLinks.Length;
        internal void NavigatePlayMode()
        {
            if (MenuLinks==titleLinks) MenuFocus=MenuFocus==0 ? titleLinks.Length-1 : 0;
        }
        internal int MenuFocus;

        int MenuLinkId(Action action) => action==Action.Training && play.Training.Completed==play.Training.Count ? 1 : 0;

        internal void NavigateMenu(int step)
        {
            if (play.Menu==Panel.Lan) { NavigateLan(step); return; }
            var links=MenuLinks;
            if (step==0)
            {
                var action=links[MenuFocus];
                play.Act(action,MenuLinkId(action));
                MenuFocus=0;
            }
            else if (links==titleLinks && MenuFocus==links.Length-1) MenuFocus=step>0 ? 1 : links.Length-2;
            else
            {
                int count=links==titleLinks ? links.Length-1 : links.Length;
                MenuFocus=(MenuFocus+step+count)%count;
            }
        }

        void MenuLink(float x,float y,int index)
        {
            var action=MenuLinks[index];
            int id=MenuLinkId(action);
            var training=play.Training;
            string label=action switch
            {
                Action.Setup=>"New battle", Action.Lan=>"LAN", Action.Updates=>"Updates", Action.Back=>play.Paused || play.Lan.Active?"Back to field":"Resume",
                Action.Training=>id==1?"Replay training":training.Completed>0?"Resume training":"Learn to play",
                Action.Options=>"Settings", Action.Guide=>"Field guide", Action.WhatsNew=>"What's new", Action.Quit=>"Quit game",
                Action.Restart=>"Restart battle", _=>"Leave battle"
            };
            bool focused=MenuFocus==index;
            bool playMode=MenuLinks==titleLinks && (index==0 || action==Action.Lan);
            var box=new Rect(x,y,playMode ? 226 : 392,playMode || index==0?62:50);
            bool hot=Hitbox(box,action,id:id);
            if (focused) ActionBand(box,hot);
            else if (playMode || hot) ControlFace(box,hot);
            var color=focused?ground:hot?white:paper;
            Text(label,x+16,box.center.y,playMode?24:index==0?27:22,color,Type.Heavy);
            string key=focused?"ENTER":action==Action.Back?"ESC":action==Action.Guide?"F1":"";
            if (action==Action.Training)
            {
                bool fresh=training.Completed==0;
                key=fresh?"NEW":Join(Number(training.Completed)," / ",Number(training.Count));
                Code(key,box.xMax-52,box.center.y,focused?ground:fresh?amber:quiet,15,Align.Right);
            }
            else if (action==Action.Updates)
            {
                var check=play.Updates;
                var state=check.State;
                int retry=check.RetrySeconds;
                float progress=check.Progress;
                key=check.Verifying ? "VERIFYING" : retry>0 ? Phrase("RETRY IN {0}s",retry) : state switch
                {
                    DesktopUpdate.Phase.Available when progress>0 => Phrase("PAUSED   {0}%",(int)(100*progress)),
                    DesktopUpdate.Phase.Available => Join("NEW   ",check.Version),
                    DesktopUpdate.Phase.Downloading => Phrase("DOWNLOADING   {0}%",(int)(100*progress)),
                    DesktopUpdate.Phase.Ready => "READY TO INSTALL",
                    _ => Join("v",check.Installed)
                };
                var tint=state is DesktopUpdate.Phase.Available or DesktopUpdate.Phase.Ready ? amber : quiet;
                Text(key,box.xMax-52,box.center.y,15,focused?ground:tint,Type.Mono,Align.Right,.22f,max:210);
            }
            else Code(key,box.xMax-(playMode?40:50),box.center.y,focused?ground:quiet,13,Align.Right);
        }

        void RiverMark(float x,float y)
        {
            for (int i=0;i<3;i++)
            {
                float v=y+13+i*8;
                Stroke(new Vector2(x,v),new Vector2(x+18,v),4,amber);
                Stroke(new Vector2(x+17,v),new Vector2(x+30,v-8),4,amber);
                Stroke(new Vector2(x+29,v-8),new Vector2(x+47,v-8),4,amber);
            }
        }

        static string Season(Vale layout) => layout.Id switch
        {
            District.Frostmill => "FIRST SNOW",
            District.DryHollow => "DRY SEASON",
            District.WhiteBasin => "DEEP SNOW",
            _ => "LOW WATER"
        };

        string Objective(MatchRules rules,Vale layout)
        {
            if (rules.Towns && layout.OpenCountry) return Phrase("Hold flags to score {0} points.",rules.TownTarget);
            if (rules.Deadline==0 || BriefingSide>0) return rules.Objective;
            return DefendsBase(rules.Mode,BriefingSide) ? "Hold FOB Thorn until time runs out." : "Take FOB Alder before time runs out.";
        }

        static string ControlPoint(Vale layout) => layout.OpenCountry?"flag":"town";

        string ObjectiveDetail(MatchRules rules,Vale layout)
        {
            if (rules.Towns)
                return Join("Each uncontested ",ControlPoint(layout)," scores 1/s. Hold three for ",Join(Minutes(rules.TownTarget/3),"."));
            if (rules.Mode==BattleMode.Conquest)
                return "You can retake a lost base while you still hold another.";
            return DefendsBase(rules.Mode,BriefingSide)
                ? Join("You lose if ",BriefingSide>0?"Alder":"Thorn"," falls. Take all enemy FOBs to win early.")
                : "You lose if time expires or your last FOB falls.";
        }

        string OpenCountryHelp => Phrase("Main FOB provides research and {0} extra unit slots.",Force.OpenSlots);

        void MenuPage()
        {
            bool main=play.Menu==Panel.Main;
            var layout=Game.Map.Layout;
            // LAN shares the first row with New battle.
            const float firstRow=174,firstPitch=82,pitch=54,divider=14;
            int rowsBelow=MenuCount-(MenuLinks==titleLinks?2:1);
            float pageHeight=main ? firstRow+firstPitch+rowsBelow*pitch+(MenuLinks==titleLinks?divider:0) : 526;
            float x=w*.072f,y=(h-pageHeight)*.5f;
            RiverMark(x,y);
            Text(main?Season(layout):Upper(MatchRules.Title(Game.Rules.Mode)),x+65,y+17,18,amber,Type.Heavy,spacing:4);
            if (main) Wordmark(x,y+55);
            else
            {
                Text(play.Lan.Active?(play.Lan.Versus?"LAN VERSUS":"LAN CO-OP"):"PAUSED",x-5,y+100,126,white,Type.Heavy,spacing:2,max:w*.48f);
                string notice=play.Paused?"Paused for every player.":"The battle continues while this menu is open.";
                Text(play.Lan.Active?notice:Objective(Game.Rules,layout),x,y+180,22,paper,max:w*.51f);
            }
            float top=y+(main?firstRow:222);
            for (int i=0;i<MenuCount;i++)
            {
                if (MenuLinks[i]==Action.Lan) { MenuLink(x+236,y+firstRow,i); continue; }
                if (MenuLinks[i]==Action.Quit || MenuLinks[i]==Action.Leave)
                {
                    Block(x,top+2,392,1,steel);
                    top+=divider;
                }
                MenuLink(x,top,i);
                top+=i==0?firstPitch:pitch;
            }

            if (main)
            {
                var prefs=play.Prefs;
                if (prefs.ShareMatches && play.Recording)
                {
                    var link=new Rect(w-x-390,h-60,390,42);
                    bool hot=Hitbox(link,Action.SettingsPage,id:prefs.DiagnosticsPage);
                    ControlFace(link,hot);
                    Text("Databuddy match summaries on",link.x+12,link.center.y,17,hot?white:paper,max:286);
                    Text("Change",link.xMax-14,link.center.y,18,amber,Type.Heavy,Align.Right);
                }
                return;
            }
            // The inset is a reference while paused and never takes over map input.
            var plate=new Rect(w-x-414,h-192,414,148);
            PanelPlate(plate,ink);
            var map=new Rect(plate.x+12,plate.y+12,155,124);
            DistrictChart(map,layout,Game.Rules);
            Border(map,steel);
            float left=map.xMax+18;
            Text(layout.Name,left,plate.y+38,27,white,Type.Heavy,max:212);
            Text(Season(layout),left,plate.y+68,17,quiet,Type.Heavy,max:212);
            Block(left,plate.y+88,210,1,steel);
            Icon(23,left,plate.y+103,20,amber);
            Code(Join(Clock(),"   /   2027"),left+28,plate.y+113,amber,15);
        }

        static readonly (string topic,int icon,int picture,string title,string first,string second,string third)[] news =
        {
            ("Free Towns",30,Art(Works.Bunkhouse).picture,"Lead the Free Towns",
                "Choose Free Towns in New battle to play as the rebels.",
                "Press K to open Aid and choose extra people or supplies.",
                "On the map, ring a town's bell to trade its flag for volunteers."),
            ("Supply",Insignia(Role.Hauler),Picture(Role.Hauler),"Send a truck",
                "Open Map, then Supply. Select Send beside a shortage.",
                "Trucks choose where to load and wait clear of fighting.",
                "Select a truck to see its route or why it stopped."),
            ("Squads",Insignia(Role.AntiArmor),Picture(Role.AntiArmor),"Earlier AT research",
                "Auto research now puts AT teams earlier in the queue.",
                "Gunner bursts are less decisive at close range.",
                "Drone patrols pause when every operator is pinned."),
            ("Bases",Glyph(Works.ForwardBase),Art(Works.ForwardBase).picture,"Contested bases",
                "Unopposed infantry take a base in 20 seconds.",
                "Outnumber defenders two to one to take it in a minute.",
                "More defenders can reverse progress. Town flags are unchanged."),
            ("LAN",27,Art(Works.Relay).picture,"Co-op or versus",
                "Up to four players can join on the same desktop build.",
                "The host picks the district, rules and teams.",
                "Lost the connection? Join again using the host's address."),
            ("Training",29,Picture(Role.Engineer),"Learn in a battle",
                "Choose Learn to play for eight steps in a solo match.",
                "Press F1 to look up controls or return to training.",
                "Use Audio settings to hear only urgent radio calls."),
            ("Snow",28,Picture(Role.Mole),"Tracks across the snow",
                "Look closely at the ground on Frostmill and White Basin.",
                "Boots kick up powder. Tyres press ridges into the snow.",
                "Soot follows the broken edges of the displaced snow."),
            ("Research",Glyph(Works.Research),Art(Works.Research).picture,"Change the research order",
                "Press U to see the queue and estimated finish times.",
                "Do first moves a study and its prerequisites to the front.",
                "The lab finishes its current study before switching."),
            ("Updates",46,Picture(Role.Workshop),"Choose when to restart",
                "Open Updates to check for a newer desktop version.",
                "Automatic downloads are optional. You decide when to install.",
                "The installer checks the download and backs up your game.")
        };

        internal int NewsIndex;
        internal void MoveNews(int step) => NewsIndex=(NewsIndex+step+news.Length)%news.Length;

        void NewsPage()
        {
            float width=Mathf.Min(1056,w-144);
            float x=(w-width)/2,y=(h-474)/2;
            PanelPlate(new Rect(x-32,y-28,width+64,530),ink);
            RiverMark(x,y+4);
            Text("What's new",x+66,y+23,44,white,Type.Heavy);
            Code("SILTLINE",x+width,y+24,quiet,16,Align.Right);
            Block(x,y+70,width,1,steel);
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
            Block(x,y+398,width,1,steel);
            Button(new Rect(x,y+422,155,52),"Back   [Esc]",Action.Back);
            Code("ARROW KEYS   /   CHANGE TOPIC",x+width,y+448,quiet,15,Align.Right);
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

        void UpdatePage()
        {
            var check=play.Updates;
            var installer=play.Installer;
            var state=check.State;
            bool available=state==DesktopUpdate.Phase.Available;
            bool download=state==DesktopUpdate.Phase.Downloading;
            bool ready=state==DesktopUpdate.Phase.Ready;
            float progress=check.Progress;
            bool paused=available && progress>0;
            bool transfer=download || paused;
            bool verifying=check.Verifying;
            int retry=check.RetrySeconds;
            var page=new Rect(w/2-380,h/2-198,760,396);
            float x=page.x,y=page.y;
            PanelPlate(new Rect(x-32,y-28,page.width+64,page.height+56),ink);
            Text("Updates",x,y+23,43,white,Type.Heavy);
            Code(Join("INSTALLED   v",check.Installed),page.xMax,y+24,quiet,16,Align.Right);
            Block(x,y+69,page.width,1,steel);
            string status=installer.Busy ? "Preparing the new game" : verifying ? "Verifying update" :
                retry>0 ? Phrase("Retrying automatically in {0}s",retry) : paused ? "Download paused" : state switch
            {
                DesktopUpdate.Phase.Checking => "Checking for updates",
                DesktopUpdate.Phase.Current => "You're up to date",
                DesktopUpdate.Phase.Available => Join("Siltline ",check.Version," is available"),
                DesktopUpdate.Phase.Downloading => Join("Downloading Siltline ",check.Version),
                DesktopUpdate.Phase.Ready => Join("Siltline ",check.Version," is ready to install"),
                DesktopUpdate.Phase.Failed => "Update unavailable",
                _ => "Updates are off in test mode"
            };
            Text(status,x,y+112,30,white,Type.Heavy,max:transfer?650:page.width);
            if (transfer) Code(Phrase("{0}%",(int)(100*progress)),page.xMax,y+112,amber,24,Align.Right);
            string error=installer.Error ?? check.Error;
            string note=error ?? (installer.Busy ? "Verifying the game before restart. Back cancels installation." :
                ready ? "The game will close and reopen. Your previous version is kept as a backup." :
                transfer ? Join(UpdateSize(progress*check.Size)," / ",UpdateSize(check.Size)) :
                verifying ? "Checking the saved download against this release." :
                available && check.SavedBytes>0 ? Join(UpdateSize(check.Size)," download. Reusing game files saves ",UpdateSize(check.SavedBytes),".") :
                available ? Join(UpdateSize(check.Size)," from GitHub. Install when you're ready.") :
                "The game checks for new desktop releases when you open it.");
            float rate=check.BytesPerSecond;
            bool estimate=download && !verifying && retry==0 && error==null && rate>0 && progress<1;
            Text(note,x,y+151,20,error!=null?amber:paper,max:estimate?305:page.width);
            if (estimate)
            {
                if (updateSpeed==null || Time.unscaledTime>=nextEstimate)
                {
                    nextEstimate=Time.unscaledTime+.5f;
                    updateSpeed=Join(UpdateSize(rate),"/s");
                    float seconds=(1-progress)*check.Size/rate;
                    updateEta=seconds<60 ? Phrase("About {0}s left",Mathf.CeilToInt(seconds)) :
                        Phrase("About {0} min left",Mathf.RoundToInt(seconds/60));
                }
                Text(updateSpeed,x+480,y+151,19,paper,Type.Mono,Align.Right,max:155);
                Text(updateEta,page.xMax,y+151,19,quiet,align:Align.Right,max:260);
            }
            else updateSpeed=null;
            Block(x,y+190,page.width,3,steel);
            if (available || download || ready) Block(x,y+190,page.width*progress,3,amber);
            Text("Download updates automatically",x,y+232,22,white,Type.Heavy);
            string detail=download ? "The download continues when you leave this page." : "Installation always waits for you.";
            if (transfer && check.SavedBytes>0) detail=Join(detail,"   ",UpdateSize(check.SavedBytes)," saved.");
            Text(detail,x,y+263,19,quiet,max:600);
            if (!installer.Busy)
            {
                Button(new Rect(page.xMax-141,y+220,141,46),installer.Auto?"On":"Off",Action.AutoDownload,installer.Auto);
                Button(new Rect(x+167,y+343,142,52),"What's new [N]",Action.WhatsNew);
                Button(new Rect(x+321,y+343,129,52),"View releases",Action.ReleasePage);
                if (state is not (DesktopUpdate.Phase.Disabled or DesktopUpdate.Phase.Checking))
                    Button(new Rect(page.xMax-298,y+343,298,52),ready?"Install and restart":
                        available ? (paused?"Resume download":"Download") :
                        download?"Pause download":"Check again",Action.GetUpdate,!download,(int)state);
            }
            Block(x,y+311,page.width,1,steel);
            Button(new Rect(x,y+343,155,52),installer.Busy?"Cancel":"Back   [Esc]",Action.Back);
        }

        // Zero selects setup, positive numbers select discovered hosts. Typing
        // takes Enter back to the address field, even with a host highlighted.
        int lanChoice,lanFirstRow;
        string lanAddress;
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

        internal string DisplayedLanHost(int id)
        {
            int row=id-lanFirstRow;
            if ((uint)row>=lanRows.Length) return null;
            var shown=lanRows[row];
            return FindLanHost(shown)>=0 ? shown.address : null;
        }

        void SyncLanChoice(bool refresh)
        {
            var lan=play.Lan;
            if (lanAddress!=lan.Address)
            {
                lanAddress=lan.Address;
                lanChoice=string.IsNullOrEmpty(lanAddress)?0:-1;
            }
            if (refresh && lanChoice>0) lanChoice=FindLanHost(lanHost)+1;
        }

        void NavigateLan(int step)
        {
            var lan=play.Lan;
            if (lan.Stage==LanStage.Browse)
            {
                SyncLanChoice(step!=0);
                if (step!=0)
                {
                    int first=string.IsNullOrEmpty(lan.Address)?0:-1;
                    lanChoice+=step;
                    if (lanChoice>lan.Found.Length) lanChoice=first;
                    if (lanChoice<first) lanChoice=lan.Found.Length;
                    if (lanChoice>0) lanHost=(lan.Found[lanChoice-1],lan.Offer(lanChoice-1));
                }
                else if (lanChoice>0) play.Act(Action.LanChoose,lanChoice-1);
                else play.Act(lanChoice==0?Action.LanHost:Action.LanJoin);
            }
            else if (step==0 && LanCanStart) play.Act(Action.LanStart);
            else if (step==0 && lan.Guest && lan.Stage==LanStage.Ready && HasPanelControl(Action.LanReady,LanReadyId))
                play.Act(Action.LanReady,LanReadyId);
            else if (step==0 && lan.Stage==LanStage.Failed) play.Act(Action.LanRetry);
        }

        string LanSummary(LanSession lan)
        {
            if (lan.Revision==0)
                return "Play together against the AI, or put players on both sides. Each player has their own camera.";
            var rules=lan.Rules;
            string goal=rules.Towns ? Phrase(" / {0} points",rules.TownTarget) :
                rules.Deadline>0 ? Phrase(" / {0} min",rules.Minutes) : " / No time limit";
            string ai=lan.Versus ? Join(" / ",difficulties[(int)rules.Rival]," AI if a side disconnects") : " / Co-op against the AI";
            return Join(lan.Summary,ai,goal,Phrase(" / {0} supplies per side",rules.Supplies));
        }

        void LanLobby()
        {
            var lan=play.Lan;
            bool browse=lan.Stage==LanStage.Browse,failed=lan.Stage==LanStage.Failed;
            bool lobby=lan.Stage is LanStage.Waiting or LanStage.Ready;
            float height=browse || lobby?470:failed?290:376;
            var r=new Rect(w/2-450,(h-height)/2,900,height);
            float x=r.x,y=r.y;
            PanelPlate(new Rect(x-30,y-28,r.width+60,height+56),ink);
            Text("LAN battle",x,y+23,46,white,Type.Heavy);
            Code(lan.Hosting?"HOST":lan.LocalSeat>=0?Join("GUEST   /   SEAT ",Number(lan.LocalSeat+1)):
                Join("UP TO ",Number(LanSession.MaxPlayers)," PLAYERS"),r.xMax,y+24,amber,16,Align.Right);
            Text(LanSummary(lan),x,y+69,21,paper,max:r.width);
            Block(x,y+97,r.width,1,steel);
            Block(x,r.yMax-66,r.width,1,steel);
            Button(new Rect(x,r.yMax-48,154,48),"Back   [Esc]",Action.Back);
            if (browse) { LanBrowse(r); return; }

            if (failed)
            {
                Text("Connection failed",x,y+130,28,accent,Type.Heavy);
                LanFailure(lan.Status,x,y+181,r.width);
                Button(new Rect(r.xMax-246,r.yMax-48,246,48),"Retry    [Enter]",Action.LanRetry,true);
                return;
            }
            if (lobby) { LanSeats(r); return; }

            string heading=lan.Stage switch
            {
                LanStage.Connecting => lan.Hosting?"Checking guest connection":"Connecting to host",
                _ => "Loading battle"
            };
            Text(heading,x,y+142,32,white,Type.Heavy);
            Shade(new Rect(x,y+180,r.width,64),slate,ink);
            Text(lan.Hosting?"Your address":"Host address",x+18,y+212,20,paper,Type.Heavy);
            Text(lan.Hosting?lan.LocalAddress:lan.Address,x+191,y+212,26,amber,Type.Mono,max:410);
            Dot(new Vector2(r.xMax-155,y+212),12,amber);
            Code(lan.Stage==LanStage.Connecting?"CONNECTING":"LOADING",r.xMax-16,y+212,paper,15,Align.Right);
            Text(lan.Status,x,y+275,20,quiet,max:r.width);
        }

        // One row per seat. The host moves anyone between FOBs; a guest asks
        // for its own seat to move. Readiness resets whenever settings change.
        void LanSeats(Rect r)
        {
            var lan=play.Lan;
            float x=r.x,y=r.y;
            var seats=lan.Seats;
            for (int i=0;i<seats.Count;i++)
            {
                var seat=seats[i];
                var row=new Rect(x,y+112+i*52,r.width,46);
                bool mine=i==lan.LocalSeat;
                if (mine) Shade(row,slate,ink);
                Dot(new Vector2(x+18,row.center.y),10,seat.Connected?calm:steel);
                Text(seat.Connected?seat.Name:"Open seat",x+36,row.center.y,21,seat.Connected?(mine?white:paper):quiet,
                    seat.Connected?Type.Heavy:Type.Book,max:300);
                if (!seat.Connected) continue;
                var side=new Rect(x+360,row.y+3,196,40);
                bool alder=seat.Side>0;
                bool editable=lan.Hosting || mine;
                bool hot=editable && Hitbox(side,Action.LanSide,id:i);
                if (editable) ControlFace(side,hot);
                var faction=lan.Rules.FactionFor(seat.Side);
                Crest(faction,side.x+10,side.center.y-9,18,BriefingTint(seat.Side));
                Text(Join(alder?"Alder  /  ":"Thorn  /  ",FactionName(faction)),side.x+36,side.center.y,18,
                    hot?white:paper,Type.Heavy,max:side.width-44);
                string state=seat.Host?"HOST":seat.Ready?"READY":"NOT READY";
                Code(state,x+590,row.center.y,seat.Host || seat.Ready?calm:amber,14);
                if (!seat.Host) Code(Join(Number(seat.PingMs)," MS"),x+730,row.center.y,quiet,14,Align.Right);
                if (lan.Hosting && !seat.Host)
                {
                    var kick=new Rect(r.xMax-112,row.y+3,112,40);
                    bool over=Hitbox(kick,Action.LanKick,id:i);
                    ControlFace(kick,over);
                    Text("Remove",kick.center.x,kick.center.y,18,over?white:quiet,Type.Heavy,Align.Center);
                }
            }
            float below=y+112+seats.Count*52+8;
            Text(lan.Hosting?"Your address":"Host address",x,below+14,19,quiet,Type.Heavy);
            Text(lan.Hosting?lan.LocalAddress:lan.Address,x+170,below+14,22,amber,Type.Mono,max:300);
            string note=lan.Hosting ? lan.StartBlocker ?? "Everyone is ready." : lan.Status;
            Text(note,r.xMax,below+14,19,lan.Hosting && lan.StartBlocker==null?calm:paper,align:Align.Right,max:r.width-480);
            if (lan.Hosting)
            {
                Button(new Rect(x+170,r.yMax-48,180,48),"Settings",Action.LanSettings);
                if (lan.StartBlocker==null)
                    Button(new Rect(r.xMax-280,r.yMax-48,280,48),"Start battle    [Enter]",Action.LanStart,true);
            }
            else if (lan.Stage==LanStage.Ready)
            {
                bool ready=lan.Seats[lan.LocalSeat].Ready;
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

        void LanBrowse(Rect r)
        {
            SyncLanChoice(true);
            System.Array.Clear(lanRows,0,lanRows.Length);
            var lan=play.Lan;
            float x=r.x,y=r.y,join=x+396,span=r.xMax-join;
            Block(x+366,y+118,1,265,steel);
            Text("Host a game",x,y+134,27,white,Type.Heavy);
            Text("Choose the district and rules.",x,y+174,20,paper);
            Text("Share this address with the other players.",x,y+201,20,paper);
            Code("YOUR ADDRESS",x,y+255,quiet,14);
            Text(lan.LocalAddress,x,y+286,25,amber,Type.Mono,max:336);
            Button(new Rect(x,y+329,336,54),lanChoice==0?"Set up game    [Enter]":"Set up game",Action.LanHost,lanChoice==0);

            Text("Join a game",join,y+134,27,white,Type.Heavy);
            int count=lan.Found.Length;
            if (count==0)
            {
                Shade(new Rect(join,y+160,span,144),slate,ink);
                Text("No games found yet",join+18,y+212,22,paper,Type.Heavy);
                Text("Check the network or type the host's IP below.",join+18,y+248,19,quiet,max:span-36);
            }
            else
            {
                int rows=lanRows.Length;
                int first=Mathf.Max(0,lanChoice-rows);
                lanFirstRow=first;
                Code(count>rows?Join("UP / DOWN   ",Number(first+1),"-",Pair(first+rows,count)):"ON THIS NETWORK",
                    r.xMax,y+134,quiet,14,Align.Right);
                for (int i=first;i<Mathf.Min(count,first+rows);i++)
                {
                    var row=new Rect(join,y+160+(i-first)*50,span,44);
                    bool selected=lanChoice==i+1;
                    bool hot=Hitbox(row,Action.LanChoose,id:i);
                    ControlFace(row,hot,selected);
                    Dot(new Vector2(join+19,row.center.y),10,selected?ground:calm);
                    var offer=lan.Offer(i);
                    lanRows[i-first]=(lan.Found[i],offer);
                    Text(string.IsNullOrEmpty(offer.Name)?lan.Found[i]:Join(offer.Name,"   ",lan.Found[i]),join+36,row.center.y,20,
                        selected?ground:paper,Type.Heavy,max:span-176);
                    Code(selected?"ENTER":!offer.Compatible?"OTHER VERSION":offer.Battle?"IN BATTLE":
                        offer.Open==0?"FULL":Join(Number(offer.Open)," OPEN"),r.xMax-16,row.center.y,
                        selected?ground:offer.Compatible && (offer.Open>0 || offer.Battle)?amber:quiet,14,Align.Right);
                }
            }
            var field=new Rect(join,y+329,span-178,54);
            bool empty=string.IsNullOrEmpty(lan.Address);
            Paint(field,ground);
            Border(field,lanChoice<0 || field.Contains(mouse)?amber:steel);
            Text(empty?"Type host IPv4":lan.Address,join+16,field.center.y,21,empty?quiet:white,Type.Mono);
            if ((empty || lanChoice<0) && (!play.MenuMotion || Mathf.Repeat(play.MenuTime,1)<.65f))
                Block(join+13+Length(lan.Address,21,Type.Mono)+(empty?0:6),field.y+14,2,26,amber);
            var direct=new Rect(field.xMax+10,field.y,168,field.height);
            if (empty)
            {
                Paint(direct,Fade(slate,.6f));
                Text("Join",direct.center.x,direct.center.y,20,quiet,Type.Heavy,Align.Center);
            }
            else Button(direct,lanChoice<0?"Join  [Enter]":"Join",Action.LanJoin,lanChoice<0);
            Text(lan.Status,r.xMax,r.yMax-24,19,quiet,align:Align.Right,max:r.width-176);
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
                _ => ("Rebels get a pickup,","faster conversions and","one Titan per battle.")
            };
            Text(first,box.x+10,box.y+44,16,copy,max:box.width-20);
            Text(second,box.x+10,box.y+63,16,copy,max:box.width-20);
            Text(third,box.x+10,box.y+82,16,copy,max:box.width-20);
        }

        static readonly string[] difficulties=System.Enum.GetNames(typeof(Difficulty));

        void BattleSetup()
        {
            float x=w*.5f-517,y=h*.5f-300;
            var rules=play.Setup;
            var layout=play.SelectedLayout;
            PanelPlate(new Rect(x-28,y-16,1090,632),ink);
            Block(x+575,y+20,1,560,steel);
            Text(play.Lan.Hosting?"Host game":"New battle",x,y+27,42,white,Type.Heavy);
            Code(Season(layout),x+545,y+29,amber,15,Align.Right);
            Block(x,y+59,546,1,steel);
            Text(play.Lan.Hosting?"Faction at FOB Alder":"Your faction",x,y+80,19,paper,Type.Heavy);
            if (play.Lan.Hosting && BriefingSide<0)
                Text(Join("You command Thorn  /  ",FactionName(rules.FactionFor(BriefingSide))),x+546,y+80,17,quiet,align:Align.Right);
            FactionChoice(new Rect(x,y+98,178,96),Faction.Union);
            FactionChoice(new Rect(x+184,y+98,178,96),Faction.Frontier);
            FactionChoice(new Rect(x+368,y+98,178,96),Faction.FreeTowns);
            Text("Game mode",x,y+217,19,paper,Type.Heavy);
            var map=new Rect(w-x-424,y+54,424,339);
            Block(map.x,y+53,map.width,1,steel);
            DistrictChart(map,layout,rules);
            Border(map,steel);
            Text(layout.Name,map.x,map.y-27,27,white,Type.Heavy);
            Code($"{Battlefield.Width} x {Battlefield.Height} m",map.xMax,map.y-27,quiet,14,Align.Right);
            for (int i=0;i<FieldGame.DistrictCount;i++)
            {
                var id=(District)i;
                Option(new Rect(map.x+215*(i%2),y+438+50*(i/2),209,44),Vale.Title(id),Action.District,layout.Id==id,i);
            }
            Text(layout.Id switch
            {
                District.Frostmill => "Snow   /   Reservoirs, rail yards and ridge passes",
                District.DryHollow => "Summer   /   Open ridges and scattered farms",
                District.WhiteBasin => "Snow   /   Broad shelves around a low basin",
                _ => "Summer   /   Orchards, river farms and freight roads"
            },map.x,y+553,18,paper,max:map.width);
            Text(layout.OpenCountry ? OpenCountryHelp : "Build a lab to start research.",map.x,y+576,18,quiet,max:map.width);
            for (int i=0;i<4;i++)
            {
                var mode=i==0 ? BattleMode.TownControl : (BattleMode)(i-1);
                Option(new Rect(x+137*i,y+235,133,44),MatchRules.Title(mode),Action.ChangeMode,rules.Mode==mode,(int)mode);
            }
            Text(Objective(rules,layout),x,y+302,21,white,Type.Heavy,max:546);
            Text(ObjectiveDetail(rules,layout),x,y+328,18,quiet,max:546);
            Block(x,y+350,546,1,steel);
            if (rules.Deadline>0)
                Choices(x,y+361,"Minutes",Action.Duration,rules.Minutes,"",546,5,10,15,20,30);
            else if (rules.Towns)
            {
                Choices(x,y+361,"Point goal",Action.TownGoal,rules.TownTarget,"",546,Town.Short,Town.Medium,Town.Standard,Town.Long);
            }
            else
            {
                Text("Time limit",x,y+382,20,paper,Type.Heavy);
                Text("Unlimited",x+546,y+382,20,quiet,align:Align.Right);
            }
            Choices(x,y+412,"Supplies per side",Action.Stock,rules.Supplies,"",546,100,200,300);
            Text("Difficulty",x,y+484,20,paper,Type.Heavy);
            for (int i=0;i<difficulties.Length;i++)
                Option(new Rect(x+186+i*121,y+463,116,42),difficulties[i],Action.Rival,(int)rules.Rival==i,i);
            Text(play.Lan.Versus ? "Difficulty applies if the AI takes over for a disconnected side." :
                $"Rival reviews plans every {rules.ReviewInterval/20f:0.#}s and responds after {rules.StaffDelay/20}s.",
                x,y+524,17,quiet,max:546);
            Button(new Rect(x,y+544,144,54),"Back   [Esc]",Action.Back);
            Button(new Rect(x+165,y+544,381,54),play.Lan.Hosting?"Host game    [Enter]":"Deploy    [Enter]",Action.Deploy,true);
        }

        void Option(Rect box,string text,Action action,bool selected,int id)
        {
            bool hot=Hitbox(box,action,id:id);
            ControlFace(box,hot,selected);
            Text(text,box.center.x,box.center.y,20,selected?ground:hot?white:paper,Type.Heavy,Align.Center,max:box.width-10);
        }

        void Choices(float x,float y,string label,Action action,int value,string suffix,float span,params int[] options)
        {
            Text(label,x,y+21,20,paper,Type.Heavy);
            float indent=span*.34f,width=(span-indent+5)/options.Length;
            for (int i=0;i<options.Length;i++)
                Option(new Rect(x+indent+i*width,y,width-5,44),options[i]+suffix,action,value==options[i],options[i]);
        }

        void Settings(Rect r)
        {
            var prefs=play.Prefs;
            float y=r.y;
            const float rail=190, label=232;
            float x=r.x+rail+34, controls=x+label, span=r.xMax-controls;
            string category=prefs.Pages[prefs.Page].name;
            Text("Settings",r.x,y+23,40,white,Type.Heavy);
            Text(category,x,y+23,30,white,Type.Heavy);
            Code(prefs.Page==0?$"{Screen.width} x {Screen.height}   /   {Screen.currentResolution.refreshRateRatio.value:0.##} Hz":"SAVED AUTOMATICALLY",r.xMax,y+25,quiet,14,Align.Right);
            Block(r.x,y+55,r.width,1,steel);
            Block(x-17,y+70,1,382,steel);
            for (int i=0;i<prefs.Pages.Length;i++)
            {
                var item=new Rect(r.x,y+70+i*48,rail,44);
                bool active=prefs.Page==i;
                bool hot=Hitbox(item,Action.SettingsPage,id:i);
                ControlFace(item,hot,active);
                Text(prefs.Pages[i].name,item.x+16,item.center.y,21,active?ground:hot?white:paper,Type.Heavy,max:rail-28);
            }

            bool graphics=prefs.Rows==prefs.Graphics;
            float pitch=Mathf.Min(60,384f/(prefs.Rows.Length+(graphics?1:0)));
            float top=y+70;
            string help=graphics?"Presets change graphics quality. Adjust any value to customize.":"Hover over a setting for details.";
            if (graphics)
            {
                int active=prefs.CurrentPreset;
                Text(active<0?"Preset   /   Custom":"Preset",x,top+(pitch-5)/2,21,amber,Type.Heavy);
                float slot=(span+6)/Preferences.PresetNames.Length;
                for (int i=0;i<Preferences.PresetNames.Length;i++)
                    Option(new Rect(controls+i*slot,top,slot-6,pitch-5),Preferences.PresetNames[i],Action.Preset,active==i,i);
                top+=pitch;
            }
            for (int row=0;row<prefs.Rows.Length;row++)
            {
                var item=prefs.Rows[row];
                float at=top+row*pitch,cy=at+(pitch-5)/2;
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
                        bool hot=Hitbox(new Rect(cx-track/8,at,track/4,pitch-5),Action.SetPreference,id:row*10+i);
                        Dot(new Vector2(cx,cy),i==item.Selected?15:7,hot?white:i<=item.Selected?amber:steel);
                    }
                    Text(item.Labels[item.Selected],r.xMax,cy,20,paper,align:Align.Right);
                    continue;
                }
                string inactive=null;
                if (item==prefs.Refresh && prefs.Window.Value!=2)
                {
                    inactive=$"Desktop   /   {Screen.currentResolution.refreshRateRatio.value:0.##} Hz";
                    if (over) help="Windowed and borderless modes follow the system display settings. Frame rate limits are separate.";
                }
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
                    if (item.Labels.Length>1)
                    {
                        Button(new Rect(controls,at,64,pitch-5),"<",cycle,id:-1);
                        Button(new Rect(r.xMax-64,at,64,pitch-5),">",cycle,id:1);
                    }
                    Text(item.Labels[item.Selected],controls+span/2,cy,21,amber,Type.Heavy,Align.Center);
                    continue;
                }
                float width=(span+6)/item.Labels.Length;
                int selected=item.Selected;
                for (int i=0;i<item.Labels.Length;i++)
                    Option(new Rect(controls+i*width,at,width-6,pitch-5),item.Labels[i],Action.SetPreference,selected==i,row*10+i);
            }
            if (prefs.Page==prefs.DiagnosticsPage)
            {
                Text("Local keeps logs here for 14 days. Off stops recording.",x,y+400,18,paper,max:r.xMax-x);
                Text(!MatchSharing.Allowed ? "Your browser privacy settings block Databuddy." :
                    "Share sends results and performance totals to Databuddy. No names, IDs or logs.",x,y+426,18,paper,max:r.xMax-x);
            }
            Shade(new Rect(x,y+460,r.xMax-x,40),slate,ink);
            Text(help,x+12,y+480,18,paper,max:r.xMax-x-24);
            Block(r.x,y+505,r.width,1,steel);
            Button(new Rect(r.x,y+520,rail,50),"Back    [Esc]",Action.Back,true);
            Button(new Rect(r.xMax-210,y+520,210,50),Join("Reset ",category),Action.Defaults);
        }

        void AfterAction()
        {
            bool win=Game.Winner==Game.Viewer;
            var r=new Rect(w/2-468,h/2-211,936,527);
            PanelPlate(new Rect(r.x,r.y-105,r.width,545),ink);
            Block(r.x,r.y-105,r.width,4,win?calm:accent);
            Shade(new Rect(r.x+620,r.y+4,286,90),slate,ink,true);
            Code($"{Upper(MatchRules.Title(Game.Rules.Mode))}   /   {Game.Ticks/1200:00}:{Game.Ticks/20%60:00} ELAPSED",r.x+35,r.y-78,amber,16);
            Text(play.Training.BattleResult,r.xMax-30,r.y-78,20,calm,Type.Heavy,Align.Right);
            Text(win?"VICTORY":"DEFEAT",r.x+32,r.y-5,96,win?paper:accent,Type.Heavy,spacing:2);
            Text(Game.Viewer<0 ? ThornEnding : Game.Result switch
            {
                Ending.TownsWon => $"Your company won the race to {Game.Rules.TownTarget} points.",
                Ending.TownsLost => $"The rival won the race to {Game.Rules.TownTarget} points.",
                Ending.BasesTaken => "All enemy FOBs have fallen.",
                Ending.BasesLost => "Your last FOB has fallen.",
                Ending.AlderLost => "FOB Alder fell before the deadline.",
                Ending.ThornTaken => "FOB Thorn was taken in time.",
                Ending.Held => "You held FOB Alder until the deadline.",
                _ => "Time expired with FOB Thorn still standing."
            },r.x+35,r.y+76,24,paper,max:590);
            if (Game.Rules.Towns)
                for (int i=0;i<Game.Towns.Count;++i)
                {
                    var town=Game.Towns[i];
                    float x=r.x+35+i*174;
                    Dot(new Vector2(x+5,r.y+110),10,OwnerTint(town.Owner),ring:town.Owner==0);
                    Text(town.Name+" / "+TownState(town),x+16,r.y+110,15,town.Contested?amber:OwnerTint(town.Owner),max:151);
                }
            for (int i=0; i<2; i++)
            {
                int side=i==0?Game.Viewer:-Game.Viewer;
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
                Text(i==0?"You":Game.Rules.Versus?"Opponent":"Rival",r.x+645,r.y+28+i*40,21,paper);
                if (Game.Rules.Towns)
                    Code(Phrase("{0} PTS",side>0?Game.CompanyScore:Game.RivalScore),r.xMax-30,r.y+28+i*40,i==0?friendlyMark:accent,16,Align.Right);
                else Code(Phrase(held==1?"{0} FOB LEFT":"{0} FOBS LEFT",held),r.xMax-30,r.y+28+i*40,held>0?calm:accent,15,Align.Right);
                float right=r.x+34+451*i+410;
                Code(Phrase("{0} HURT",wounded),right-80,r.y+166,wounded>0?amber:quiet,12,Align.Right);
                Code(Phrase("{0} KIA",desk.Fatalities),right,r.y+166,desk.Fatalities>0?accent:quiet,12,Align.Right);
                int loads=Game.Of(side).Inbound.Deliveries;
                Code(Phrase(loads==1?"{0} FOB DELIVERY":"{0} FOB DELIVERIES",loads),right-410,r.y+416,ice,11);
                Code(Phrase(lost==1?"{0} VEHICLE LOST":"{0} VEHICLES LOST",lost),right-205,r.y+416,lost>0?amber:quiet,11,Align.Center);
                Code(Phrase("{0} KIA RECOVERED",recovered),right,r.y+416,quiet,11,Align.Right);
            }
            Block(r.x+30,r.y+132,r.width-60,1,steel);
            Block(r.x+30,r.y+398,r.width-60,1,steel);
            Block(r.center.x,r.y+152,1,246,steel);
            for (int side=0;side<2;++side)
            {
                float x=r.x+34+451*side;
                Code(side==0?"YOUR RADIO LOG":Game.Rules.Versus?"OPPONENT RADIO LOG":"RIVAL RADIO LOG",x,r.y+166,side==0?ice:accent,14);
                var force=Game.Of(side==0 ? Game.Viewer : -Game.Viewer);
                string research=Join(Phrase(force.CompletedStudies==1 ? "{0} study" : "{0} studies",force.CompletedStudies),
                    Phrase("   /   {0} RP spent",force.SpentPoints),Phrase("   /   {0} RP earned",force.EarnedPoints));
                Text(research,x,r.y+191,16,paper,max:410);
                // The report opens only once the battle is decided, so both logs are public.
                var log = Game.Desk(side==0 ? Game.Viewer : -Game.Viewer).Log;
                RadioRows(log,x,r.y+218,410,27,7);
            }
            if (play.Lan.Active)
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
                ("Home / O","Your base / rival base"),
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
                ("Space","Pause or resume for all players"),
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
                ("F / I","Focus / follow next person"),
                ("J / C","Find stray / regroup infantry"),
            }),
            ("Give orders",new[] {
                ("Right-click","Move, enter trench or help"),
                ("Right-drag","Set arrival direction"),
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

            ("Build, recruit and research",new[] {
                ("Z","Build / cycle Base and Defence"),
                ("R","Infantry / Ground / Support / close"),
                ("1-9 / 0","Choose a card by its number"),
                ("Right-click","Cancel matching recruit order"),
                ("T","Trench with two clicks or a drag"),
                ("B / H","Forward base / medbay"),
                ("U","Open or close Research"),
            }),
            ("During placement",new[] {
                ("Q / E / Drag","Turn a building"),
                ("R","Turn a building 90 degrees"),
                ("C","Hold for suggested site"),
                ("V","Hold to place alone"),
                ("Shift","Queue and keep placing"),
            }),
            ("Menus",new[] {
                ("Esc","Cancel, go back or open Menu"),
                ("F1 / F2","Field guide / toggle HUD"),
                ("Arrows / Tab","Navigate / next guide page"),
                ("Enter","Select, deploy or rematch solo"),
                ("Num Enter","Confirm in LAN or Updates"),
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
            bool hasLab=PreviewingBattle?layout.OpenCountry:Game.Own.HasLab;
            float x=box.x,y=box.y;
            const float width=400;
            Text(layout.Name,x,y+16,29,white,Type.Heavy,max:215);
            Text(MatchRules.Title(rules.Mode),x+width,y+17,22,ice,Type.Heavy,Align.Right,max:175);
            var map=new Rect(x,y+47,width,width*.8f);
            DistrictChart(map,layout,rules);
            Border(map,steel);
            Text(Objective(rules,layout),x,y+427,22,white,Type.Heavy,max:width);
            Text(ObjectiveDetail(rules,layout),x,y+456,18,paper,max:width);
            Text(rules.Towns ? Join("Hold a neutral ",ControlPoint(layout)," with infantry for ",Phrase("{0}s to capture it.",Town.Seconds)) :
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
            Tip("Look around","Pan with WASD, scroll to zoom and turn with Q or E. Home and O show the bases.");
            Tip("Select units","Click a unit or drag a box around several. Shift-click to add or remove a unit.");
            Tip("Move",rules.Towns ? Join("Right-click ground or a ",ControlPoint(layout)," name on the map. Only infantry can claim it.") :
                "Right-click ground or an enemy base on the map. Send infantry to capture a base.");
            Tip("Build, recruit and research","Z opens Build. R opens Recruit. Click a card or press its number. U opens Research.",
                hasLab ? "Choose a study or turn on Auto. Your lab handles one study at a time." :
                layout.OpenCountry ? "Queue a study now. Retake your main FOB to restart research." :
                "Queue a study now. Build a research lab in a base area to start work.");
            Tip("Pause and speed",play.Lan.Active ? "Space pauses or resumes for all players. [ and ] change the shared speed." :
                "Space pauses or resumes. Give orders while paused. [ and ] change speed.");
            Tip("Map and radio","M opens Map. L opens Radio. N visits urgent reports. Shift+N brings you back.");
            Tip("Menus and help",play.Lan.Active ? "Esc cancels or opens your menu. F1 opens this guide. Neither stops the clock." :
                "Esc cancels, clears selection or opens Menu. F1 opens and closes this guide.");
            Tip("LAN for up to 4 players on desktop",
                "Players on one side play co-op against the AI. Players on opposing sides play versus.",
                "Each side sees only what its own troops report. Training is solo only.");
        }

        void Guide(Rect r)
        {
            float x=r.x,y=r.y;
            int page=play.GuidePage;
            Text("Field guide",x,y+23,40,white,Type.Heavy,max:190);
            Option(new Rect(x+210,y,158,46),"Essentials",Action.GuidePage,page==0,0);
            Option(new Rect(x+374,y,158,46),"Controls",Action.GuidePage,page==1,1);
            Option(new Rect(x+538,y,158,46),"Training",Action.GuidePage,page==2,2);
            Code("Left / Right or Tab",x+792,y+23,quiet,14,Align.Center);
            Button(new Rect(r.xMax-166,y,166,46),"Back    [Esc]",Action.Back,true);
            Block(x,y+61,r.width,1,steel);
            var box=new Rect(x,y+77,r.width,r.height-77);
            if (page==2) TrainingPage(box);
            else if (page==1) GuideControls(box);
            else GuideEssentials(box);
        }
    }
}
