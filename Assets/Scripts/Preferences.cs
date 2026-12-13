using UnityEngine;
using System.Collections.Generic;

namespace Siltline
{
    // Save the value, not the button index: reordering choices must not change
    // a player's settings. Existing radio and camera keys stay compatible.
    internal sealed class Preference
    {
        readonly string key;
        readonly int initial;
        readonly int[] values;
        internal readonly string Name, Help;
        internal readonly string[] Labels;
        internal int Value { get; private set; }
        internal bool Enabled => Value != 0;
        internal float Factor => Value*.01f;
        internal int Selected => System.Array.IndexOf(values,Value);

        internal Preference(string key,string name,string help,int initial,int[] values,string[] labels)
        {
            this.key=key;
            Name=name;
            Help=help;
            this.initial=initial;
            this.values=values;
            Labels=labels;
            // Automated player captures should neither inherit nor change user settings.
            int saved=Application.isBatchMode?initial:PlayerPrefs.GetInt(key,initial);
            Value=System.Array.IndexOf(values,saved)>=0?saved:initial;
        }

        internal void Choose(int index)
        {
            Value=index<0?initial:values[index];
            if (!Application.isBatchMode) PlayerPrefs.SetInt(key,Value);
        }
    }

    internal sealed class Preferences
    {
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
            Rates.Add(default);
            foreach (var mode in Screen.resolutions)
            {
                if (mode.width!=width || mode.height!=height) continue;
                int id=(int)System.Math.Round(mode.refreshRateRatio.value*1000);
                if (ids.Contains(id)) continue;
                ids.Add(id);
                Rates.Add(mode.refreshRateRatio);
                labels.Add($"{mode.refreshRateRatio.value:0.##} Hz");
            }
            Refresh=new Preference("RefreshMilliHz","Refresh rate","Only exclusive fullscreen can change the monitor's refresh rate.",0,ids.ToArray(),labels.ToArray());
            if (Pages!=null) Pages[0].rows[2]=Refresh;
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
            AA=new("VideoAA","Anti-aliasing","Smooth geometry edges using multisampling. Higher values need more GPU memory.",
                1,new[]{1,2,4,8},new[]{"Off","2x MSAA","4x MSAA","8x MSAA"}),
            Textures=new("TextureLimit","Texture quality","Reduce world texture resolution to save memory. Interface art stays sharp.",
                0,new[]{2,1,0},new[]{"Quarter","Half","Full"}),
            Shadows=new("SunShadows","Sun shadows","Hard shadows cost less to draw than soft shadows.",2,
                new[]{0,1,2},new[]{"Off","Hard","Soft"}),
            ShadowMap=Numbers("ShadowSize","Shadow resolution","Higher resolution preserves fine shadow detail across a larger area.",2048,"",512,1024,2048,4096),
            Distance=Numbers("ShadowRange","Shadow distance","Maximum distance from the camera at which sunlight casts shadows.",120," m",90,120,160,220),
            Scenery=Numbers("SceneryRange","Draw distance","Keep vegetation and detailed scenery visible farther out as you zoom away.",100,"%",60,80,100,125),
            Foliage=Numbers("PlantDensity","Vegetation density","Thin decorative grass and brush without changing trees, cover or simulation.",100,"%",0,25,50,75,100),
            Particles=new("ParticleDetail","Particle quality","Adjust the amount of smoke, dust and debris.",12,
                new[]{4,8,12,16},new[]{"Low","Medium","High","Ultra"}),

            Post=Toggle("VideoPost","Post-processing","Controls bloom and color adjustments together. Ambient occlusion is independent."),
            AO=Toggle("VideoAO","Ambient occlusion","Shade creases and contact points using scene depth.",false),
            Bloom=new("VideoBloom","Bloom","Glow around bright areas. Requires post-processing.",85,
                new[]{0,85,200,400},new[]{"Off","Subtle","Medium","Strong"}),
            Exposure=Numbers("VideoExposure","Brightness","Exposure in hundredths of a stop. Requires post-processing.",0,"",-100,-50,0,50,100),
            Contrast=Numbers("VideoContrast","Contrast","Adjust light and dark separation. Requires post-processing.",0,"%",-30,-15,0,15,30),
            HudScale=Numbers("HudScale","Battle HUD size","Scales the battle interface within the space available. Menus stay the same size.",100,"%",80,90,100,110,120),
            Motion=Toggle("MenuMotion","Menu motion","Animate the title camera, dust and map signals."),

            Mute=Toggle("RadioMuted","Mute all sounds","Also controlled by the speaker in the radio log.",false),
            Volume=Level("RadioVolume","Master volume","Scales every sound, including the four channels below."),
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

            Tips=Toggle("OpeningTips","Opening tips","Show the getting-started card before the first recruits arrive."),
            Hints=Toggle("HoverHints","Tooltips","Show explanations when hovering over field controls and buildings."),
            Roster=Toggle("UnitRoster","Unit roster","List units at the top left. Number keys still work when hidden."),
            Radio=Toggle("RadioPopup","Radio popups","Show recent reports under the objective. L always opens the full log."),
            Notices=Numbers("NoticeSeconds","Order messages","How long a confirmation or error stays on screen.",3," s",2,3,5,8),
            Clock=Toggle("BattleClock","Elapsed timer","Show time played beside the objective. Timed modes always show their countdown.",false),

            StartPaused=Toggle("StartPaused","Start paused","Pause new battles and rematches for planning. Press Space to begin.",false),
            FocusPause=Toggle("FocusPause","Pause on focus loss","Pause when switching away from the game. Resume manually with Space.",false),
            Fast=Numbers("FastFactor","Fast forward","Set the speed button's multiplier. The normal speed remains 1x.",4,"x",2,3,4),
            DoubleClick=Numbers("DoubleClickMs","Double-click window","Select all visible units of the same kind by clicking twice within this interval.",400," ms",250,400,550,700),
            Drag=Numbers("DragPixels","Box selection","Pointer travel needed to start a selection rectangle.",7," px",4,7,10,14),
            Modifier=Toggle("ModifierOrders","Ctrl / Cmd click","Treat Ctrl or Command plus left click as a right-click order.");

        internal readonly (string name,Preference[] rows)[] Pages;
        internal readonly Preference[] Graphics;
        internal static readonly string[] PresetNames={"Low","Medium","High","Ultra"};
        // Choice indices in Graphics order. Presets leave screen mode, UI and
        // color calibration alone. Derive the highlight from the actual values.
        static readonly int[][] presets={
            new[]{0,0,0,0,0,0,1,0},
            new[]{1,1,1,1,1,1,2,1},
            new[]{2,2,2,2,2,2,4,2},
            new[]{3,2,2,3,3,3,4,3}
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

        internal int Page;
        internal Preference[] Rows => Pages[Page].rows;

        internal Preferences()
        {
            UpdateRates();
            Graphics=new[]{AA,Textures,Shadows,ShadowMap,Distance,Scenery,Foliage,Particles};
            Pages=new[]
            {
                ("Video",new[]{Window,Size,Refresh,Frames,Scale,Stats}),
                ("Graphics",Graphics),
                ("Effects",new[]{Post,AO,Bloom,Exposure,Contrast,Motion,HudScale}),
                ("Audio",new[]{Mute,Volume,Selection,Orders,Errors,Results}),
                ("Camera",new[]{Pan,Zoom,Turn,Boost,Invert,Anchor}),
                ("Interface",new[]{Tips,Hints,Roster,Radio,Notices,Clock}),
                ("Gameplay",new[]{StartPaused,FocusPause,Fast,DoubleClick,Drag,Modifier})
            };
        }
    }
}
