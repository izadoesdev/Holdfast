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
        internal static readonly bool Check=Application.isBatchMode || Flag("-siltline-bench") ||
            Flag("-siltline-hitch") || Flag("-siltline-smoke") || Flag("-check-menus");
        static readonly string folder=Application.isBatchMode && Flag("-check-flow")
            ? System.Environment.GetEnvironmentVariable("SILTLINE_FLOW_DIR") : null;
        internal static int Read(string key,int fallback) =>
            !Check ? PlayerPrefs.GetInt(key,fallback) :
            folder!=null && System.IO.File.Exists(System.IO.Path.Combine(folder,key)) &&
            int.TryParse(System.IO.File.ReadAllText(System.IO.Path.Combine(folder,key)),out int saved) ? saved : fallback;
        internal static void Write(string key,int value)
        {
            if (!Check) PlayerPrefs.SetInt(key,value);
            else if (folder!=null) System.IO.File.WriteAllText(System.IO.Path.Combine(folder,key),value.ToString());
        }
        internal static void Save() { if (!Check) PlayerPrefs.Save(); }
    }

    // Save the value, not the button index: reordering choices must not change
    // a player's settings. Existing radio and camera keys stay compatible.
    internal sealed class Preference
    {
        readonly string key;
        readonly int defaultIndex;
        readonly int[] values;
        internal readonly string Name, Help;
        internal readonly string[] Labels;
        internal int Value => values[Selected];
        internal bool Enabled => Value != 0;
        internal float Factor => Value*.01f;
        internal int Selected { get; private set; }

        internal Preference(string key,string name,string help,int initial,int[] values,string[] labels)
        {
            this.key=key;
            Name=name;
            Help=help;
            this.values=values;
            Labels=labels;
            defaultIndex=System.Array.IndexOf(values,initial);
            Debug.Assert(defaultIndex>=0 && values.Length==labels.Length);
            Selected=System.Array.IndexOf(values,SavedOptions.Read(key,initial));
            if (Selected<0) Selected=defaultIndex;
        }

        internal void Choose(int index)
        {
            Selected=index<0?defaultIndex:index;
            SavedOptions.Write(key,Value);
        }
    }

    internal sealed class Preferences
    {
        internal const int Share=2;
        internal bool ShareMatches => Diagnostics.Value==Share && MatchSharing.Allowed;
        internal readonly int DiagnosticsPage;
        static Preference Toggle(string key,string label,string help,bool enabled=true) =>
            new(key,label,help,enabled?1:0,new[]{0,1},new[]{"Off","On"});

        static Preference Numbers(string key,string label,string help,int initial,string suffix,params int[] values) =>
            new(key,label,help,initial,values,System.Array.ConvertAll(values,v=>v+suffix));

        static Preference Level(string key,string label,string help) =>
            Numbers(key,label,help,100,"%",0,25,50,75,100);

        static Preference Speed(string key,string label,string help) =>
            Numbers(key,label,help,100,"%",50,75,100,125,150);

        // Keep dimensions, not the position in the monitor's mode list.
        static Preference Resolutions()
        {
            var modes=new SortedSet<int>();
            foreach (var mode in Screen.resolutions)
                if (mode.width>=1024 && mode.height>=640) modes.Add(mode.width*10000+mode.height);
            var sizes=new List<int>{0};
            sizes.AddRange(modes);
            return new Preference("VideoSize","Resolution","Auto keeps the current window size or uses the desktop in fullscreen.",
                0,sizes.ToArray(),sizes.ConvertAll(v=>v==0?"Auto":$"{v/10000} x {v%10000}").ToArray());
        }

        internal static bool ExclusiveSupported => Application.platform==RuntimePlatform.WindowsPlayer;
        internal readonly Preference Size=Resolutions();
        internal Preference Refresh { get; private set; }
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
            var next=new Preference("RefreshMilliHz","Refresh rate","Only exclusive fullscreen can change the monitor's refresh rate.",0,ids.ToArray(),labels.ToArray());
            int row=Video==null ? -1 : System.Array.IndexOf(Video,Refresh);
            if (row>=0) Video[row]=next;
            Refresh=next;
        }

        internal readonly Preference
            Window=new("WindowMode","Window mode","Borderless fills the desktop and scales the selected resolution to fit.",
                Screen.fullScreen?1:0,ExclusiveSupported?new[]{0,1,2}:new[]{0,1},
                ExclusiveSupported?new[]{"Windowed","Borderless","Exclusive"}:new[]{"Windowed","Borderless"}),
            Frames=new("FrameLimit","Frame rate","VSync follows the display. Fixed limits disable VSync.",0,
                new[]{0,30,60,120,-1},new[]{"VSync","30","60","120","Free"}),
            Scale=new("WorldScale","Render scale","Auto balances resolution against screen size. Only the 3D field is scaled in the player.",0,
                new[]{0,60,75,90,100},new[]{"Auto","60%","75%","90%","100%"}),
            Stats=new("VideoStats","Performance","Detailed shows average frame time and simulation CPU time over the last half second.",
                0,new[]{0,1,2},new[]{"Off","FPS","Detailed"}),
            Textures=new("TextureLimit","Texture quality","Reduce world texture resolution to save memory. Interface art stays sharp.",
                0,new[]{2,1,0},new[]{"Quarter","Half","Full"}),
            ShadowMap=Numbers("ShadowSize","Shadow resolution","Higher resolution preserves fine shadow detail across a larger area.",2048,"",512,1024,2048,4096),
            Distance=Numbers("ShadowRange","Shadow distance","Maximum distance from the camera at which sunlight casts shadows.",120," m",90,120,160,220),
            Scenery=Numbers("SceneryRange","Draw distance","Keep vegetation and detailed scenery visible farther out as you zoom away.",100,"%",60,80,100,125),
            Foliage=Numbers("PlantDensity","Vegetation density","Thin decorative grass and brush without changing trees, cover or simulation.",100,"%",0,25,50,75,100),
            Particles=new("ParticleDetail","Particle quality","Adjust the amount of smoke, dust and debris.",12,
                new[]{4,8,12,16},new[]{"Low","Medium","High","Ultra"}),

            Lighting=new("FieldLighting","Lighting","Day cycle starts at 07:00. Eight minutes of day and four of night follow match speed.",VideoSettings.Cycle,
                new[]{0,1,2,VideoSettings.Cycle,VideoSettings.Moonlight},new[]{"Afternoon","Overcast","Golden hour","Day cycle","Moonlight"}),
            Post=Toggle("VideoPost","Post-processing","Controls bloom and color adjustments together."),
            Bloom=new("VideoBloom","Bloom","Glow around bright areas. Requires post-processing.",85,
                new[]{0,85,200,400},new[]{"Off","Subtle","Medium","Strong"}),
            Exposure=Numbers("VideoExposure","Brightness","Exposure in hundredths of a stop. Requires post-processing.",0,"",-100,-50,0,50,100),
            Contrast=Numbers("VideoContrast","Contrast","Adjust light and dark separation. Requires post-processing.",0,"%",-30,-15,0,15,30),
            HudScale=Numbers("HudScale","Battle HUD size","Larger sizes need room to fit. Small windows may look the same above 100%. Menus stay fixed.",100,"%",80,90,100,110,120),
            Motion=Toggle("MenuMotion","Menu motion","Animate the title camera, dust and map signals."),

            Mute=Toggle("RadioMuted","Mute all sounds","Silence the game without changing individual volume levels.",false),
            Volume=Level("RadioVolume","Master volume","Scales every sound."),
            Combat=Level("CombatLevel","Combat volume","Adjust battle sounds independently of interface cues."),
            Effects=Level("EffectsLevel","Effects volume","Engines, tracks, tyres, burning wrecks and the radio squelch."),
            Voices=Level("VoiceLevel","Radio voices","Squads and the command post talking on the net. Captions show under the objective."),
            Chatter=new("RadioChatter","Radio chatter","Choose which calls you hear. Press L for the radio log.",
                1,new[]{0,1,2},new[]{"Full","Reduced","Urgent only"}),
            Selection=Level("SelectionLevel","Unit selection","Played when selecting a unit or group."),
            Orders=Level("OrderLevel","Orders","Confirm movement, construction and production orders."),
            Errors=Level("ErrorLevel","Invalid orders","Warn when an order cannot be carried out."),
            Results=Level("ResultLevel","Battle cues","Played on deployment, victory and defeat."),

            Pan=Speed("PanSpeed","Pan speed","Move the view with WASD or the arrow keys."),
            Zoom=Speed("ZoomSpeed","Zoom speed","Applies to the wheel, trackpad and keyboard."),
            Turn=Speed("TurnSpeed","Rotation speed","Adjust Q and E camera rotation without changing building placement."),
            Boost=Numbers("PanBoost","Shift pan speed","Multiplier while holding Shift and panning with the keyboard.",174,"%",100,150,174,200,250),
            Invert=Toggle("InvertScroll","Reverse scroll","Swap zoom in and out for the wheel and trackpad.",false),
            Anchor=new("ZoomAnchor","Wheel zoom target","Following a person always keeps them in focus.",0,
                new[]{0,1},new[]{"Pointer","View center"}),

            Tips=Toggle("OpeningTips","Opening tips","Show how to give the first order. For solo lessons, open Field guide and choose Training."),
            Hints=Toggle("HoverHints","Tooltips","Show explanations when hovering over field controls and buildings."),
            Roster=Toggle("UnitRoster","Unit roster","Show unit icons and the full roster. Number keys still work when hidden."),
            Radio=Toggle("RadioPopup","Radio subtitles","Show spoken calls under the objective. Alerts stay visible. L opens report history."),
            Notices=Numbers("NoticeSeconds","Order messages","How long a confirmation or error stays on screen.",3," s",2,3,5,8),
            Clock=Toggle("BattleClock","Elapsed timer","Show time played beside the objective. Timed modes always show their countdown.",false),

            StartPaused=Toggle("StartPaused","Start paused","Pause new solo battles and rematches until Space. LAN battles start running.",false),
            FocusPause=Toggle("FocusPause","Pause on focus loss","Pause solo battles when switching away. Press Space to resume. LAN play continues.",false),
            Fast=Numbers("FastFactor","Fast forward","Press period (.) to toggle between 1x and this speed.",4,"x",2,3,4),
            DoubleClick=Numbers("DoubleClickMs","Double-click window","Select all visible units of the same kind by clicking twice within this interval.",400," ms",250,400,550,700),
            Drag=Numbers("DragPixels","Box selection","Pointer travel needed to start a selection rectangle.",7," px",4,7,10,14),
            FogOfWar=Toggle("FogOfWar","Fog of war","Fog hides unseen troops, bases and town blocks. Held ground stays lightly shaded."),
            Diagnostics=!MatchSharing.Allowed ?
                new("MatchDiagnostics","Diagnostics","Browser privacy settings prevent sharing.",1,new[]{0,1},new[]{"Off","Local"}) :
                new("MatchDiagnostics","Diagnostics","Off stops recording. Local keeps logs on this device. Share also sends a match summary.",Share,
                new[]{0,1,Share},new[]{"Off","Local","Share"}),
            Modifier=Toggle("ModifierOrders","Ctrl / Cmd click","Treat Ctrl or Command plus left click as a right-click order.");

        internal readonly (string name,Preference[] rows)[] Pages;
        internal readonly Preference[] Video,Graphics,Controls;
        internal static readonly string[] PresetNames={"Low","Medium","High","Ultra"};
        // Choice indices in Graphics order. Presets leave screen mode, UI and
        // color calibration alone. Derive the highlight from the actual values.
        static readonly int[][] presets={
            new[]{0,0,0,0,1,0},
            new[]{1,1,1,1,2,1},
            new[]{2,2,1,2,4,2},
            new[]{2,3,3,3,4,3}
        };

        internal int CurrentPreset
        {
            get
            {
                for (int i=0;i<presets.Length;i++)
                {
                    int j=0;
                    while (j<Graphics.Length && Graphics[j].Selected==presets[i][j]) j++;
                    if (j==Graphics.Length) return i;
                }
                return -1;
            }
        }

        internal void SetPreset(int index)
        {
            for (int i=0;i<Graphics.Length;i++) Graphics[i].Choose(presets[index][i]);
        }

        internal bool MixerSlider(Preference row) => row==Combat || row==Effects || row==Voices;

        internal int Page;
        internal Preference[] Rows => Pages[Page].rows;

        internal Preferences()
        {
            UpdateRates();
            Video=Application.platform==RuntimePlatform.WebGLPlayer ?
                new[]{Frames,Scale,Stats} : new[]{Window,Size,Refresh,Frames,Scale,Stats};
            Graphics=new[]{Textures,ShadowMap,Distance,Scenery,Foliage,Particles};
            Controls=new[]{Pan,Zoom,Turn,Boost,Invert,Anchor,DoubleClick,Drag,Modifier};
            Pages=new[]
            {
                ("Video",Video),
                ("Graphics",Graphics),
                ("Effects",new[]{Lighting,Post,Bloom,Exposure,Contrast}),
                ("Audio",new[]{Mute,Volume,Combat,Effects,Voices,Chatter,Selection,Orders,Errors,Results}),
                ("Camera & controls",Controls),
                ("Interface",new[]{HudScale,Motion,Tips,Hints,Roster,Radio,Notices,Clock}),
                ("Gameplay",new[]{StartPaused,FocusPause,Fast,FogOfWar,Diagnostics})
            };
            DiagnosticsPage=System.Array.FindIndex(Pages,p=>System.Array.IndexOf(p.rows,Diagnostics)>=0);
        }
    }
}
