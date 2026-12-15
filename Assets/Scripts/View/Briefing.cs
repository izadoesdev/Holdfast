using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        void Button(Rect box,string text,Action action,bool emphasis = false,int id = 0)
        {
            bool hot=Hitbox(box,action,id:id);
            if (emphasis) ActionBand(box,hot);
            else
            {
                Paint(box,hot?raised:slate);
                Border(box,hot?white:steel);
            }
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
            Shade(box,new Color32(9,19,21,left),new Color32(9,19,21,right));
        }

        void Modal()
        {
            Hitbox(new Rect(0,0,w,h),Action.Block);
            bool title=play.Menu==Panel.Main || play.Menu==Panel.Pause;
            bool setup=play.Menu==Panel.Setup;
            if (play.Menu==Panel.Main) Morning();
            float seam=title?w*.34f:setup?w*.55f:w*.67f;
            byte strength=title?(byte)229:(byte)242;
            Wash(new Rect(0,0,seam,h),253,strength);
            Wash(new Rect(seam,0,w-seam,h),strength,title?(byte)15:setup?(byte)123:(byte)209);
            if (title) { MenuPage(); return; }
            if (setup) { BattleSetup(); return; }
            if (play.Menu==Panel.Report) { AfterAction(); return; }
            if (play.Menu==Panel.Confirm || play.Menu==Panel.Leave)
            {
                bool leave=play.Menu==Panel.Leave;
                var ask=new Rect(w/2-211,h/2-108,422,216);
                PanelPlate(ask,ink);
                Text(leave?"Leave the battle?":"Restart the battle?",w/2,h/2-58,30,paper,Type.Heavy,Align.Center);
                Text("All progress in this battle will be lost.",w/2,h/2-14,19,quiet,align:Align.Center);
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
        void Wordmark(float x,float y)
        {
            float s=Mathf.Min(1.1f,w*.44f/543);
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

        void DistrictChart(Rect box,Vale layout)
        {
            bool setup=play.Menu==Panel.Setup;
            Survey(box,layout);
            bool towns=setup?play.Setup.Towns:Game.Rules.Towns;
            if (setup)
            {
                for (int n=1;n<8;n++)
                    Block(box.x+n*box.width/8,box.y,1,box.height,Fade(ink,.24f));
                for (int n=1;n<6;n++)
                    Block(box.x,box.y+n*box.height/6,box.width,1,Fade(ink,.24f));
            }
            for (int i=0;i<2;i++)
            {
                var f=i==0?Game.Company:Game.Rival;
                var p=i==0 ? layout.home : Battlefield.Mirror(layout.home);
                var center=new Vector2(box.x+box.width*p.x/Battlefield.Width,box.yMax-box.height*p.y/Battlefield.Height);
                var color=f.Side>0?unitBlue:accent;
                if (setup && !towns && (play.Setup.Mode==BattleMode.Conquest || (play.Setup.Mode==BattleMode.Holdout)==(i==0)))
                {
                    float pulse=Mathf.Repeat(play.MenuTime*.55f,1);
                    Dot(center,36+pulse*46,Fade(white,.9f*(1-pulse)),true);
                    Dot(center,34,white,true);
                }
                Dot(center,22,color);
                Icon(10,center.x-7,center.y-7,14,ink);
            }
            if (!towns) return;
            var district=Town.District(layout);
            for (int i=0;i<district.Length;++i)
            {
                var place=district[i];
                var center=new Vector2(box.x+box.width*place.point.x/Battlefield.Width,
                    box.yMax-box.height*place.point.y/Battlefield.Height);
                Dot(center,16,ink);
                Dot(center,10,setup ? amber : OwnerTint(Game.Towns[i].Owner));
                if (setup) Tag(place.name,center+Vector2.up*19,paper,14,bounds:box);
            }
        }

        static readonly Action[] titleLinks={Action.Setup,Action.Options,Action.Guide,Action.Quit};
        static readonly Action[] pauseLinks={Action.Back,Action.Options,Action.Guide,Action.Restart,Action.Leave};
        Action[] MenuLinks => play.Menu==Panel.Main ? titleLinks : pauseLinks;
        int MenuCount => play.Menu==Panel.Main && Application.platform==RuntimePlatform.WebGLPlayer
            ? titleLinks.Length-1 : MenuLinks.Length;
        internal int MenuFocus;

        internal void NavigateMenu(int step)
        {
            var links=MenuLinks;
            if (step==0)
            {
                play.Act(links[MenuFocus]);
                MenuFocus=0;
            }
            else MenuFocus=(MenuFocus+step+MenuCount)%MenuCount;
        }

        void MenuLink(float x,float y,int index)
        {
            var action=MenuLinks[index];
            string label=action switch
            {
                Action.Setup=>"New battle", Action.Back=>play.Paused?"Back to field":"Resume",
                Action.Options=>"Settings", Action.Guide=>"Field guide", Action.Quit=>"Quit game",
                Action.Restart=>"Restart battle", _=>"Leave battle"
            };
            bool primary=index==0, focused=MenuFocus==index;
            var box=new Rect(x,y,primary?370:338,primary?66:54);
            bool hot=Hitbox(box,action);
            if (primary && focused) ActionBand(box,hot);
            else if (hot || focused) Block(x,box.center.y-17,4,34,amber);
            var color=primary && focused?ink:hot || focused?amber:paper;
            Text(label,x+20,box.center.y,primary?30:26,color,Type.Heavy);
            string key=action==Action.Back?"ESC":focused?"ENTER":action==Action.Guide?"F1":"";
            Code(key,x+304,box.center.y,primary && focused?ink:quiet,14,Align.Right);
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

        string Objective(MatchRules rules,Vale layout) => rules.Towns && layout.OpenCountry
            ? Phrase("Hold flags to score {0} points.",rules.TownTarget) : rules.Objective;

        string OpenCountryHelp => Phrase("Main FOB provides research and {0} extra unit slots.",Force.OpenSlots);

        void MenuPage()
        {
            bool main=play.Menu==Panel.Main;
            float x=w*.085f,y=h*.5f-260;
            RiverMark(x,y);
            Text(main?Season(Game.Map.Layout):Upper(MatchRules.Title(Game.Rules.Mode)),x+65,y+17,18,amber,Type.Heavy,spacing:4);
            if (main) Wordmark(x,y+55);
            else Text("PAUSED",x-5,y+100,126,white,Type.Heavy,spacing:2,max:w*.48f);
            if (!main) Text(Objective(Game.Rules,Game.Map.Layout),x,y+176,22,paper);
            for (int i=0;i<MenuCount;i++)
            {
                if (i==3) Block(x,y+433,338,1,steel);
                MenuLink(x,y+(i==0?222:307+(i-1)*54+(i>=3?26:0)),i);
            }
            if (!main) Wash(new Rect(w-470,h-118,470,118),0,206);
            Text(Game.Map.Layout.Name,w-58,h-76,26,white,Type.Heavy,Align.Right);
            Code(Clock(Game.Ticks)+"   /   2027",w-58,h-45,amber,15,Align.Right);
        }

        void BattleSetup()
        {
            float x=w*.065f,y=h*.5f-300;
            var rules=play.Setup;
            var layout=play.SelectedLayout;
            RiverMark(x,y);
            Text(Season(layout),x+65,y+17,18,amber,Type.Heavy,spacing:4);
            Text("New battle",x,y+70,54,white,Type.Heavy);
            Text("Game mode",x,y+117,18,quiet,Type.Heavy);
            var map=new Rect(w-x-424,y+54,424,339);
            PanelPlate(new Rect(map.x-16,y,map.width+32,600),ink);
            DistrictChart(map,layout);
            Border(map,steel);
            Text(layout.Name,map.x,map.y-27,27,white,Type.Heavy);
            Code($"{Battlefield.Width} x {Battlefield.Height} m",map.xMax,map.y-27,quiet,14,Align.Right);
            Dot(new Vector2(map.x+23,map.yMax+22),12,unitBlue);
            Text("FOB Alder",map.x+40,map.yMax+22,18,paper,Type.Heavy);
            Dot(new Vector2(map.x+238,map.yMax+22),12,accent);
            Text("FOB Thorn",map.x+255,map.yMax+22,18,paper,Type.Heavy);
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
                Option(new Rect(x+137*i,y+137,133,48),MatchRules.Title(mode),Action.ChangeMode,rules.Mode==mode,(int)mode);
            }
            Text(Objective(rules,layout),x,y+224,26,white,Type.Heavy,max:546);
            Text(rules.Mode switch
            {
                BattleMode.TownControl => $"Each {(layout.OpenCountry ? "flag" : "town")} scores 1/s. Hold three for {Minutes(rules.TownTarget/3)} to win.",
                BattleMode.Holdout => "Lose Alder and you lose. Take all enemy FOBs for an early win.",
                BattleMode.Breakthrough => "You lose if time expires or your last FOB falls.",
                _ => "You can retake a lost base while you still hold another."
            },x,y+261,20,quiet,max:546);
            Block(x,y+300,546,1,steel);
            if (rules.Deadline>0)
                Choices(x,y+322,"Minutes",Action.Duration,rules.Minutes,"",546,5,10,15,20,30);
            else if (rules.Towns)
            {
                Choices(x,y+322,"Point goal",Action.TownGoal,rules.TownTarget,"",546,Town.Short,Town.Medium,Town.Standard,Town.Long);
            }
            else
            {
                Text("Time limit",x,y+343,20,paper,Type.Heavy);
                Text("Unlimited",x+546,y+343,20,quiet,align:Align.Right);
            }
            Choices(x,y+384,"Supplies per side",Action.Stock,rules.Supplies,"",546,100,200,300);
            Text("Difficulty",x,y+468,20,paper,Type.Heavy);
            for (int i=0;i<3;i++)
                Option(new Rect(x+186+i*121,y+446,116,44),play.Prefs.Rival.Labels[i],Action.Rival,(int)rules.Rival==i,i);
            Text($"Rival reviews plans every {rules.ReviewInterval/20f:0.#}s and responds after {rules.StaffDelay/20}s.",
                x,y+514,18,quiet,max:546);
            Button(new Rect(x,y+544,144,54),"Back   [Esc]",Action.Back);
            Button(new Rect(x+165,y+544,381,54),"Deploy    [Enter]",Action.Deploy,true);
        }

        void Option(Rect box,string text,Action action,bool selected,int id)
        {
            bool hot=Hitbox(box,action,id:id);
            if (selected)
            {
                Paint(box,new Color32(70,55,36,255));
                Block(box.x,box.yMax-3,box.width,3,amber);
            }
            else Paint(box,hot?raised:Fade(slate,.9f));
            if (hot) Border(box,selected?amber:steel);
            Text(text,box.center.x,box.center.y,20,selected?amber:hot?white:paper,Type.Heavy,Align.Center,max:box.width-10);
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
                if (active || hot) Paint(item,hot?raised:slate);
                if (active) Block(item.x,item.y,4,item.height,amber);
                Text(prefs.Pages[i].name,item.x+16,item.center.y,21,active?amber:hot?white:paper,Type.Heavy);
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
                if (item==prefs.Refresh && prefs.Window.Value!=2)
                {
                    Text($"Desktop   /   {Screen.currentResolution.refreshRateRatio.value:0.##} Hz",controls+span/2,cy,20,quiet,Type.Heavy,Align.Center);
                    if (over) help="Windowed and borderless modes follow the system display settings. Frame rate limits are separate.";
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
            Text(help,x,y+480,18,ice,max:r.xMax-x);
            Block(r.x,y+505,r.width,1,steel);
            Button(new Rect(r.x,y+520,rail,50),"Back    [Esc]",Action.Back,true);
            Button(new Rect(r.xMax-210,y+520,210,50),Join("Reset ",category),Action.Defaults);
        }

        void AfterAction()
        {
            bool win=Game.Winner>0;
            var r=new Rect(w/2-468,h/2-211,936,527);
            PanelPlate(new Rect(r.x,r.y+132,r.width,308),ink);
            Code($"{Upper(MatchRules.Title(Game.Rules.Mode))}   /   {Game.Ticks/1200:00}:{Game.Ticks/20%60:00} ELAPSED",r.x+35,r.y-78,amber,16);
            Text(win?"VICTORY":"DEFEAT",r.x+32,r.y-5,96,win?paper:accent,Type.Heavy,spacing:2);
            Text(Game.Result switch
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
                    Dot(new Vector2(x+5,r.y+110),10,OwnerTint(town.Owner));
                    Text(town.Name+" / "+TownState(town),x+16,r.y+110,15,town.Contested?amber:OwnerTint(town.Owner),max:151);
                }
            for (int i=0; i<2; i++)
            {
                int held=(i==0?Game.Company:Game.Rival).Bases;
                var desk=i==0?Game.Headquarters:Game.ResidentDesk;
                int wounded=0,lost=0,recovered=0;
                foreach (var group in desk.Units)
                {
                    if (!group.Stats.Human) { lost+=group.Dead; continue; }
                    if (!group.Safe) wounded+=group.Wounded;
                    // A new recruit may be occupying a fallen person's slot.
                    for (int j=0;j<group.Fallen.Count;j++) if (group.Fallen[j].Recovered) ++recovered;
                }
                Text(i==0?"You":"Rival",r.x+645,r.y+28+i*40,21,paper);
                if (Game.Rules.Towns)
                    Code(Phrase("{0} PTS",i==0?Game.CompanyScore:Game.RivalScore),r.xMax-30,r.y+28+i*40,i==0?unitBlue:accent,16,Align.Right);
                else Code(Phrase(held==1?"{0} FOB LEFT":"{0} FOBS LEFT",held),r.xMax-30,r.y+28+i*40,held>0?calm:accent,15,Align.Right);
                float right=r.x+34+451*i+410;
                Code(Phrase("{0} HURT",wounded),right-80,r.y+166,wounded>0?amber:quiet,12,Align.Right);
                Code(Phrase("{0} KIA",desk.Fatalities),right,r.y+166,desk.Fatalities>0?accent:quiet,12,Align.Right);
                int loads=(i==0?Game.Company:Game.Rival).Inbound.Deliveries;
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
                Code(side==0?"YOUR RADIO LOG":"RIVAL RADIO LOG",x,r.y+166,side==0?ice:accent,14);
                var force=side==0 ? Game.Company : Game.Rival;
                string research=Join(Phrase(force.CompletedStudies==1 ? "{0} study" : "{0} studies",force.CompletedStudies),
                    Phrase("   /   {0} RP spent",force.SpentPoints),Phrase("   /   {0} RP earned",force.EarnedPoints));
                Text(research,x,r.y+191,16,paper,max:410);
                var log = side==0 ? Game.Headquarters.Log : Game.ResidentLog;
                RadioRows(log,x,r.y+218,410,27,7);
            }
            Button(new Rect(r.center.x-230,r.yMax-76,214,46),"Main menu",Action.Main);
            Button(new Rect(r.center.x+16,r.yMax-76,214,46),"Rematch    [Enter]",Action.Confirm,true);
        }

        void Guide(Rect r)
        {
            float x=r.x,y=r.y;
            var layout=Game.Map.Layout;
            Text("Field guide",x,y+23,40,white,Type.Heavy);
            Text(layout.Name,r.xMax,y+25,21,quiet,Type.Heavy,Align.Right);
            Block(x,y+55,r.width,1,steel);
            DistrictChart(new Rect(x,y+75,225,180),layout);
            float left=x+251;
            Text(Objective(Game.Rules,layout),left,y+94,26,white,Type.Heavy);
            Text(Game.Rules.Towns?
                $"Capture in {Town.Seconds}s within {Town.Radius} m. Each flag earns one point per second until contested.":
                "An undefended base changes hands after 20 seconds of enemy occupation.",left,y+129,18,paper);
            Text(Game.Rules.Towns?$"Clearing a held flag takes {Town.Seconds}s. Empty flags turn neutral after {Town.Grace}s.":
                "Add convoy trucks under Support to shorten delivery intervals.",left,y+155,18,paper);
            Text("Base management",left,y+197,20,ice,Type.Heavy);
            Text("Choose Send truck on a team or outpost. Freight 01 will keep it supplied.",left,y+225,17,paper);
            Text(layout.OpenCountry?"Your FOB has a lab. Press U to queue studies or turn on Auto.":
                "Build a lab for research. Press U to queue studies or turn on Auto.",left,y+249,17,paper);
            Block(x,y+275,r.width,1,steel);
            void Column(float offset,string title)
            {
                Text(title,x+offset,y+302,20,ice,Type.Heavy);
                if (offset>0) Block(x+offset-17,y+294,1,194,steel);
            }
            void Key(float offset,int row,string key,string meaning)
            {
                float cy=y+335+row*29;
                Code(key,x+offset,cy,amber,13);
                Text(meaning,x+offset+116,cy,17,paper,max:213);
            }
            Column(0,"View and menus");
            Key(0,0,"WASD / Wheel","Pan / zoom");
            Key(0,1,"Q / E","Rotate the view");
            Key(0,2,"M / L","Map / radio log");
            Key(0,3,"Space","Pause or resume");
            Key(0,4,"F1 / F2","Guide / toggle HUD");
            Key(0,5,"Esc","Cancel, go back or open menu");
            Column(360,"Units");
            Key(360,0,"1-9 / Tab","Select unit / all available");
            Key(360,1,"Right-click","Move or occupy a trench");
            Key(360,2,"Right-drag","Set arrival direction");
            Key(360,3,"I / F","Inspect / focus");
            Key(360,4,"X / C","Hold / regroup");
            Key(360,5,"R","Cycle recruit tabs");
            Column(720,"Construction and research");
            Key(720,0,"Z / ZZ","Base / defence");
            Key(720,1,"1-9 / 0","Choose a numbered order");
            Key(720,2,"T","Start a trench");
            Key(720,3,"C / V","Find space / place alone");
            Key(720,4,"R / Delete","Turn 90 degrees / cancel work");
            Key(720,5,"U","Research queue");
            Block(x,y+505,r.width,1,steel);
            Button(new Rect(x,y+520,190,50),"Back    [Esc]",Action.Back,true);
            Text("N visits urgent reports. Shift+N returns to your view. Click Show in the radio log to visit a report.",r.xMax,y+533,17,quiet,align:Align.Right);
            Text("Choose Control or Supply below the map to pin an overlay on the field.",r.xMax,y+557,17,quiet,align:Align.Right);
        }
    }
}
