using UnityEngine;
using System.Collections.Generic;

namespace Siltline
{
    // Checks never open the player's preference store. Only the two-process
    // flow check persists values, in its own temporary directory.
    internal static class SavedOptions
    {
        static readonly string[] arguments=System.Environment.GetCommandLineArgs();
        internal static bool Flag(string flag) => System.Array.IndexOf(arguments,flag)>=0;
        // The word after the flag.
        internal static string Value(string flag) => System.Array.IndexOf(arguments,flag) is >=0 and var at && at+1<arguments.Length ? arguments[at+1] : null;
        internal static readonly bool Check=Application.isBatchMode || Flag("-siltline-bench") ||
            Flag("-siltline-hitch") || Flag("-siltline-smoke") || Flag("-check-menus");
        static readonly string folder=Application.isBatchMode && Flag("-check-flow")
            ? System.Environment.GetEnvironmentVariable("SILTLINE_FLOW_DIR") : null;
        internal static int Read(string key,int fallback) => !Check ? PlayerPrefs.GetInt(key,fallback) :
            System.IO.File.Exists(File(key)) && int.TryParse(System.IO.File.ReadAllText(File(key)),out int saved) ? saved : fallback;
        internal static void Write(string key,int value)
        {
            if (!Check) PlayerPrefs.SetInt(key,value);
            else if (folder!=null) System.IO.File.WriteAllText(File(key),value.ToString());
        }
        internal static void Save() { if (!Check) PlayerPrefs.Save(); }

        const string NameKey="MultiplayerName";
        internal static string MultiplayerName
        {
            get
            {
                if (Check) return "Commander";
                string name=PlayerPrefs.GetString(NameKey,"");
                if (name.Length!=0) return name;
                name="Commander "+System.Guid.NewGuid().ToString("N").Substring(0,4);
                PlayerPrefs.SetString(NameKey,name);
                return name;
            }
            set { if (!Check) PlayerPrefs.SetString(NameKey,value); }
        }

        internal static MatchRules WithOpeningHistory(District map,MatchRules rules)
        {
            if (!rules.RemembersOpening) return rules;
            int town=Read("Opening"+map,-1);
            return rules.With(previousOpening:(uint)town<Land.Of(map).Towns.Length ? town : -1);
        }

        internal static void RememberOpening(Skirmish game)
        {
            if (game.Rules.RemembersOpening && game.Resident.OpeningTown>=0)
                Write("Opening"+game.Map.Layout.Id,game.Resident.OpeningTown);
        }

        // Where a file of the player's own lies. The web keeps none, and checks only with a folder of their own.
        internal static string File(string name)
        {
            string home=Check ? folder : Application.platform==RuntimePlatform.WebGLPlayer ? null : Application.persistentDataPath;
            return home==null ? null : System.IO.Path.Combine(home,name);
        }
    }

    // Save the value, not the button index: reordering choices must not change
    // a player's settings. Existing radio and camera keys stay compatible.
    internal sealed class Preference
    {
        readonly string key;
        readonly int initial;
        int[] values;
        internal readonly string Name, Help;
        internal string[] Labels { get; private set; }
        // Its choice in each of the graphics presets, and the switch that has to be on for it.
        internal int[] Presets { get; private set; }
        internal Preference Needs { get; private set; }
        internal int Value => values[Selected];
        internal bool Enabled => Value != 0;
        internal float Factor => Value*.01f;
        internal int Selected { get; private set; }
        // The player has settled it, now or on an earlier day.
        internal bool Chosen { get; private set; }

        internal Preference(string key,string name,string help,int initial,int[] values,string[] labels)
        {
            (this.key,Name,Help,this.initial)=(key,name,help,initial);
            Offer(values,labels);
        }

        // Another monitor or resolution can change what there is to choose from.
        internal void Offer(int[] values,string[] labels)
        {
            (this.values,Labels)=(values,labels);
            Debug.Assert(System.Array.IndexOf(values,initial)>=0 && values.Length==labels.Length);
            int saved=SavedOptions.Read(key,int.MinValue);
            Chosen=saved!=int.MinValue;
            Selected=System.Array.IndexOf(values,saved);
            if (Selected<0) Selected=System.Array.IndexOf(values,initial);
        }

        internal Preference InPresets(params int[] choices) { Presets=choices; return this; }
        internal Preference Under(Preference needs) { Needs=needs; return this; }

        internal void Choose(int index)
        {
            Selected=index<0?System.Array.IndexOf(values,initial):index;
            Chosen=true;
            SavedOptions.Write(key,Value);
        }
    }

    internal sealed class Preferences
    {
        internal readonly BattleKeys Keys=new();
        // One second to notice the message, then 160 words per minute.
        internal float ReadingSeconds(string text,string heading=null)
        {
            static int Words(string line)
            {
                if (line==null) return 0;
                int count=0;
                bool word=false;
                foreach (char c in line)
                {
                    if (char.IsWhiteSpace(c)) word=false;
                    else if (!word && char.IsLetterOrDigit(c)) { word=true; count++; }
                }
                return count;
            }
            return Mathf.Max(Notices.Value,1+(Words(text)+Words(heading))*(60f/160));
        }

        internal const int FieldShadowRange=220;
        internal const int DefaultPanBoost=175;
        static readonly int[] shadowSizes=System.Array.FindAll(new[]{512,1024,2048,4096,8192},
            size=>SystemInfo.maxTextureSize==0 || size<=SystemInfo.maxTextureSize);
        static readonly int fieldShadowSize=Mathf.Min(3,shadowSizes.Length-1);
        internal const int Local=1,Share=2;
        // Nothing leaves this machine before the title has said so and the player went on to a battle, or chose.
        internal bool ShareMatches => Diagnostics.Chosen && Diagnostics.Value==Share && MatchSharing.Allowed;
        // From the very first start until its first battle the title says what goes out after one.
        internal bool OffersSummaries;
        internal readonly int DiagnosticsPage,ControlsPage;
        static Preference Toggle(string key,string label,string help,bool enabled=true) =>
            new(key,label,help,enabled?1:0,new[]{0,1},new[]{"Off","On"});

        static Preference Numbers(string key,string label,string help,int initial,string suffix,params int[] values) =>
            new(key,label,help,initial,values,System.Array.ConvertAll(values,v=>v+suffix));

        static Preference Level(string key,string label,string help) =>
            Numbers(key,label,help,100,"%",0,25,50,75,100);

        static Preference Speed(string key,string label,string help) =>
            Numbers(key,label,help,100,"%",50,75,100,125,150);

        // Keep dimensions, not the position in the monitor's mode list.
        static int[] Resolutions()
        {
            var sizes=new SortedSet<int>{0};
            foreach (var mode in Screen.resolutions)
                if (mode.width>=1024 && mode.height>=640) sizes.Add(mode.width*10000+mode.height);
            return new List<int>(sizes).ToArray();
        }

        internal static bool ExclusiveSupported => Application.platform==RuntimePlatform.WindowsPlayer;
        internal readonly List<RefreshRate> Rates=new();

        internal void UpdateRates()
        {
            int width=Size.Enabled?Size.Value/10000:Screen.currentResolution.width;
            int height=Size.Enabled?Size.Value%10000:Screen.currentResolution.height;
            var ids=new List<int>{0};
            var labels=new List<string>{"Auto"};
            Rates.Clear();
            // Unity's SetResolution overload without a preferred rate passes 0/1.
            Rates.Add(new RefreshRate { denominator=1 });
            foreach (var mode in Screen.resolutions)
            {
                if (mode.width!=width || mode.height!=height) continue;
                int id=(int)System.Math.Round(mode.refreshRateRatio.value*1000);
                if (ids.Contains(id)) continue;
                ids.Add(id);
                Rates.Add(mode.refreshRateRatio);
                labels.Add($"{mode.refreshRateRatio.value:0.##} Hz");
            }
            Refresh.Offer(ids.ToArray(),labels.ToArray());
        }

        // A setting is one row on its page: saved key, name, help, default, values and their labels.
        internal readonly (string name,Preference[] rows)[] Pages;
        internal readonly Preference[] Video,Graphics,Audio,Controls;
        internal readonly Preference Window,Size,Refresh,Frames,Scale,Stats,
            Textures,ShadowMap,Distance,Scenery,Foliage,Particles,
            Lighting,Shake,Post,Bloom,Exposure,Contrast,
            Mute,Volume,Combat,Effects,Voices,Chatter,Selection,Orders,Errors,Alerts,Results,
            Pan,Edge,Zoom,Turn,Boost,Invert,Anchor,DoubleClick,Drag,Modifier,
            HudScale,Motion,Tips,Hints,Roster,Radio,Notices,Clock,
            StartPaused,FocusPause,Fast,FogOfWar,Diagnostics;

        // Presets leave screen mode, UI and color calibration alone. Derive the highlight from the actual values.
        internal static readonly string[] PresetNames={"Low","Medium","High","Ultra"};
        internal int CurrentPreset
        {
            get
            {
                for (int i=0;i<PresetNames.Length;i++)
                    if (System.Array.TrueForAll(Graphics,row=>row.Selected==row.Presets[i])) return i;
                return -1;
            }
        }

        internal void SetPreset(int index) { foreach (var row in Graphics) row.Choose(row.Presets[index]); }

        internal bool MixerSlider(Preference row) => row!=Mute && row!=Chatter && System.Array.IndexOf(Audio,row)>=0;
        internal bool CanPlaySample => !Mute.Enabled && Volume.Enabled && Selection.Enabled;

        internal int Page;
        internal Preference[] Rows => Pages[Page].rows;

        internal Preferences()
        {
            int[] sizes=Resolutions();
            Pages=new[]
            {
                ("Video",Video=new[]{
                    Window=new("WindowMode","Window mode","Borderless scales the picture to fill the screen.",
                        Screen.fullScreen?1:0,ExclusiveSupported?new[]{0,1,2}:new[]{0,1},
                        ExclusiveSupported?new[]{"Windowed","Borderless","Exclusive"}:new[]{"Windowed","Borderless"}),
                    Size=new("VideoSize","Resolution","Auto uses the window size or full display resolution.",
                        0,sizes,System.Array.ConvertAll(sizes,v=>v==0?"Auto":$"{v/10000} x {v%10000}")),
                    Refresh=new("RefreshMilliHz","Refresh rate","How often the screen is redrawn. Only for exclusive fullscreen.",
                        0,new[]{0},new[]{"Auto"}),
                    Frames=new("FrameLimit","Frame rate","VSync matches the screen. A fixed number turns VSync off.",0,
                        new[]{0,30,60,120,-1},new[]{"VSync","30","60","120","Free"}),
                    Scale=new("WorldScale","Render scale","Auto keeps 100% and lowers it only when the graphics can't hold 60 frames a second.",0,
                        new[]{0,60,75,90,100},new[]{"Auto","60%","75%","90%","100%"}),
                    Stats=new("VideoStats","Performance","Shows frames per second. Detailed adds how long each frame takes.",
                        0,new[]{0,1,2},new[]{"Off","FPS","Detailed"})
                }),
                ("Graphics",Graphics=new[]{
                    Textures=new Preference("TextureLimit","Texture quality","Lower settings save memory and look blurry up close.",
                        0,new[]{2,1,0},new[]{"Quarter","Half","Full"}).InPresets(0,1,2,2),
                    ShadowMap=Numbers("ShadowSize","Shadow resolution","Higher numbers give shadows sharper edges.",shadowSizes[fieldShadowSize],"",shadowSizes)
                        .InPresets(0,1,fieldShadowSize,shadowSizes.Length-1),
                    Distance=Numbers("ShadowRange","Shadow distance","How far from the camera shadows are drawn.",FieldShadowRange," m",90,120,160,FieldShadowRange,320)
                        .InPresets(0,1,3,4),
                    Scenery=Numbers("SceneryRange","Draw distance","How far from the camera you still see small details.",100,"%",60,80,100,125)
                        .InPresets(0,1,2,3),
                    Foliage=Numbers("PlantDensity","Vegetation density","How much grass and brush you see. Cover stays the same.",100,"%",0,25,50,75,100)
                        .InPresets(1,2,4,4),
                    Particles=new Preference("ParticleDetail","Particle quality","How much smoke, dust and debris you see.",12,
                        new[]{4,8,12,16},new[]{"Low","Medium","High","Ultra"}).InPresets(0,1,2,3)
                }),
                ("Effects",new[]{
                    Lighting=new("FieldLighting","Lighting","Day cycle starts at sunrise and goes on as the battle does.",VideoSettings.Cycle,
                        new[]{VideoSettings.Afternoon,VideoSettings.Overcast,VideoSettings.Golden,VideoSettings.Cycle,VideoSettings.Moonlight},
                        new[]{"Afternoon","Overcast","Golden hour","Day cycle","Moonlight"}),
                    Shake=Toggle("CameraShake","Camera shake","Explosions nearby shake the view a little. A strike also flashes the air view."),
                    Post=Toggle("VideoPost","Post-processing","Switches bloom, brightness and contrast on or off together."),
                    Bloom=new Preference("VideoBloom","Bloom","Glow around bright lights. Works only with post-processing on.",85,
                        new[]{0,85,200,400},new[]{"Off","Subtle","Medium","Strong"}).Under(Post),
                    Exposure=Numbers("VideoExposure","Brightness","Make the whole picture lighter or darker.",0,"",-100,-50,0,50,100).Under(Post),
                    Contrast=Numbers("VideoContrast","Contrast","The difference between light and dark.",0,"%",-30,-15,0,15,30).Under(Post)
                }),
                ("Audio",Audio=new[]{
                    Mute=Toggle("RadioMuted","Mute all sounds","Turns off all sound. Your volume settings stay as they are.",false),
                    Volume=Level("RadioVolume","Master volume","How loud everything is."),
                    Combat=Level("CombatLevel","Combat volume","Gunfire, explosions and other battle sounds."),
                    Effects=Level("EffectsLevel","Effects volume","Engines, rotors, fires, footsteps, wind and other surrounding sounds."),
                    Voices=Level("VoiceLevel","Radio voices","Voices of your soldiers and of HQ."),
                    Chatter=new("RadioChatter","Radio chatter","How many radio calls you hear.",
                        0,new[]{2,1,0},new[]{"Urgent only","Reduced","Full"}),
                    Selection=Level("SelectionLevel","Interface","Buttons, pages, the map and unit selection."),
                    Orders=Level("OrderLevel","Orders","The sound when you give an order."),
                    Errors=Level("ErrorLevel","Invalid orders","The sound when an order can't be carried out."),
                    Alerts=Level("FieldAlertLevel","Field alerts","Units under fire out of view, casualties and lost towns."),
                    Results=Level("ResultLevel","Battle cues","Towns taken, buildings finished and battle results.")
                }),
                ("Controls",Controls=new[]{
                    Pan=Speed("PanSpeed","Pan speed","How fast the view moves across the ground."),
                    Edge=Toggle("EdgePan","Move at the edge","The view moves while the pointer touches the edge of the screen."),
                    Zoom=Speed("ZoomSpeed","Zoom speed","For the wheel, the trackpad and the keys."),
                    Turn=Speed("TurnSpeed","Turn speed","How fast the view turns."),
                    Boost=Numbers("PanBoost","Pan with Shift","How much faster the view moves while you hold Shift.",DefaultPanBoost,"%",100,150,DefaultPanBoost,200,250),
                    Invert=Toggle("InvertScroll","Reverse scroll","Swap zoom in and out for the wheel and trackpad.",false),
                    Anchor=new("ZoomAnchor","Zoom towards","Where the wheel zooms to. A soldier you follow stays in the middle.",0,
                        new[]{0,1},new[]{"Pointer","Screen centre"}),
                    DoubleClick=new("DoubleClickMs","Double-click speed","How long the game waits for your second click.",400,
                        new[]{250,400,550,700},new[]{"Fast","Normal","Slow","Very slow"}),
                    Drag=new("DragPixels","Drag before selecting","How far you have to drag before a selection box opens.",7,
                        new[]{4,7,10,14},new[]{"Short","Normal","Long","Very long"}),
                    Modifier=Toggle("ModifierOrders","Ctrl-click gives orders","Ctrl or Command with a click works like a right-click.")
                }),
                ("Interface",new[]{
                    HudScale=Numbers("HudScale","Interface size","Size of the controls in battle. Menus stay the same size.",100,"%",80,90,100,110,120),
                    Motion=Toggle("MenuMotion","Menu motion","Movement on the title page: camera, dust and map signs."),
                    Tips=Toggle("OpeningTips","Opening tips","Show what to do first, until you have done it once."),
                    Hints=Toggle("HoverHints","Tooltips","Explains what is under the pointer."),
                    Roster=Toggle("UnitRoster","Unit roster","The list of your units. The number keys work without it too."),
                    Radio=Toggle("RadioPopup","Radio subtitles","Shows what is said on the radio as text."),
                    Notices=Numbers("NoticeSeconds","Message time","How long messages stay on screen at least.",3," s",2,3,5,8),
                    Clock=Toggle("BattleClock","Elapsed timer","Shows how long you have played. Countdowns are always shown.",false)
                }),
                ("Gameplay",new[]{
                    StartPaused=Toggle("StartPaused","Start paused","A solo battle waits until you press pause to begin.",false),
                    FocusPause=Toggle("FocusPause","Pause on app switch","Pauses a solo battle when you switch to another window.",false),
                    Fast=Numbers("FastFactor","Fast forward","How fast the game runs while you fast forward.",4,"x",2,3,4),
                    FogOfWar=Toggle("FogOfWar","Fog of war","Hides what none of your units can see."),
                    Diagnostics=MatchSharing.Allowed ?
                        new("MatchDiagnostics","Diagnostics","What the game keeps about each battle.",Share,
                            new[]{0,Local,Share},new[]{"Off","Local","Share"}) :
                        new("MatchDiagnostics","Diagnostics","Your browser's privacy settings block sharing.",Local,new[]{0,Local},new[]{"Off","Local"})
                })
            };
            // The page in a browser has no say over its window.
            if (Application.platform==RuntimePlatform.WebGLPlayer) Pages[0].rows=Video=Video[3..];
            UpdateRates();
            OffersSummaries=MatchSharing.Allowed && !Diagnostics.Chosen;
            DiagnosticsPage=System.Array.FindIndex(Pages,p=>System.Array.IndexOf(p.rows,Diagnostics)>=0);
            ControlsPage=System.Array.FindIndex(Pages,p=>p.rows==Controls);
        }
    }
}
