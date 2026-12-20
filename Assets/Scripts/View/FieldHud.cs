using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Siltline
{
    // One canvas mesh. Ink reads the glyph masks above the color atlas.
    public sealed partial class FieldHud : Graphic
    {
        [System.Serializable] sealed class Metrics
        {
            public float[] book, heavy, numbers;
            public int[] freeCards, freeHeads;
            public int iconTop, musterTop;
        }
        // Mono uses Barlow’s tabular figures so the changing digits stay aligned.
        enum Type { Book, Heavy, Mono }
        enum Align { Left, Center, Right }

        FieldGame play;
        Skirmish Game => play.Game;
        // The concrete lists, so a foreach over them allocates nothing per frame.
        List<Group> Units => Game.OwnDesk.Units;
        List<Structure> Buildings => Game.Map.Structures;
        // The whole HUD is one mesh with only the streams the Ink shader reads.
        // Leave 0xffff unused on 16-bit renderers. Every quad has the same winding.
        const int MaxVertices = 65532;
        readonly Vector3[] positions = new Vector3[MaxVertices];
        readonly Color32[] tints = new Color32[MaxVertices];
        readonly Vector2[] coordinates = new Vector2[MaxVertices];
        static readonly ushort[] triangles=QuadIndices(), emptyIndices=new ushort[triangles.Length];
        int vertexCount;

        static ushort[] QuadIndices()
        {
            var indices = new ushort[MaxVertices/4*6];
            for (int k=0,i=0;k<MaxVertices;k+=4)
            {
                indices[i++]=(ushort)k; indices[i++]=(ushort)(k+1); indices[i++]=(ushort)(k+2);
                indices[i++]=(ushort)(k+2); indices[i++]=(ushort)(k+3); indices[i++]=(ushort)k;
            }
            return indices;
        }
        Mesh sheetMesh;
        int indexCount,indexCapacity;
        Vector2 meshSize;
        Texture2D sheet;
        Material printMaterial;
        Metrics layout;
        float[][] widths;
        readonly List<(Rect rect,Action action,int id,int displayedKey)> hits = new(96);
        Group drawnUnit;
        public override Texture mainTexture => sheet;
        public float Scale { get; private set; } = 1;
        public float Inset { get; private set; }
        // Only the HUD clips the exposed field, including the footprint on the map.
        internal Rect FieldViewport => new(0,0,1-Inset,1);
        const int sheetWidth=2048, SheetHeight=4096;
        float w, h;
        Vector2 mouse;
        Rect chart;
        string hint;
        int glyphs;
        int fieldHits,cardStart,cardEnd;
        (Action action,int id) hover;
        // Multiplies the alpha of everything drawn while it is below one, so a
        // whole group of marks can fade in or out together.
        float opacity = 1;
        readonly Color32 ground = new(8,27,33,255);
        internal static readonly Color32 ink = new(24,22,19,255);
        readonly Color32 paper = new(247,243,231,255);
        internal static readonly Color32 white = new(255,248,233,255);
        internal static readonly Color32 friendlyMark = new(253,233,193,255);
        Color32 quiet => play.Modal ? new(190,181,164,255) : new(211,199,182,255);
        static readonly Color32 slate = new(48,43,37,255);
        static readonly Color32 glassInset = Fade(slate,.56f);
        readonly Color32 raised = new(74,66,54,255);
        readonly Color32 keyline = new(137,121,100,255);
        readonly Color32 focusGold = new(255,190,88,255);
        readonly Color32 steel = new(94,85,73,255);
        internal static readonly Color32 amber = new(255,146,63,255);
        readonly Color32 ice = new(198,228,223,255);
        internal static readonly Color32 accent = new(255,131,136,255);
        readonly Color32 calm = new(98,225,205,255);
        // Linear blending over sunlit sand needs a denser tint than an sRGB overlay.
        static readonly Color32 glass = Fade(ink,.88f);
        static readonly Color32 alertText = Color32.Lerp(accent,white,.45f);
        readonly Color32 shadow = new(10,8,6,128);

        public static FieldHud Create(FieldGame game)
        {
            var canvas = new GameObject("Operations",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(game.transform,false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 12;
            var graphic = new GameObject("Field notes",typeof(RectTransform),typeof(CanvasRenderer),
                typeof(FieldHud)).GetComponent<FieldHud>();
            var rect = graphic.rectTransform;
            rect.SetParent(canvas.transform,false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.up;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            graphic.raycastTarget = false;
            graphic.sheet=Resources.Load<Texture2D>("Field/Print");
            graphic.sheet.filterMode=FilterMode.Trilinear;
            graphic.sheet.mipMapBias=-.76f;
            graphic.printMaterial = new Material(Resources.Load<Shader>("Field/Ink"));
            graphic.printMaterial.SetTexture("_Glyphs",Resources.Load<Texture2D>("Field/Glyphs"));
            graphic.material = graphic.printMaterial;
            graphic.LoadLayout();
            graphic.play = game;
            graphic.SetMaterialDirty();
            return graphic;
        }

        void LoadLayout()
        {
            layout=JsonUtility.FromJson<Metrics>(Resources.Load<TextAsset>("Field/Widths").text);
            widths=new[] { layout.book,layout.heavy,layout.numbers };
        }

        protected override void OnDestroy()
        {
            if (territory)
            {
                if (Shader.GetGlobalTexture(territoryMap)==territory)
                {
                    Shader.SetGlobalFloat(territoryWeight,0);
                    Shader.SetGlobalTexture(territoryMap,Texture2D.blackTexture);
                }
                Destroy(territory);
            }
            if (printMaterial) Destroy(printMaterial);
            if (sheetMesh) Destroy(sheetMesh);
            base.OnDestroy();
        }

        public void Fold()
        {
            page=Action.Ground;
            FitDistrict();
            if (radioAnchor!=0 || reportFilter!=0 || radioWheel!=0) FilterReports(0);
            Station=Clinic=null;
            InspectedJob=null;
            ShowLayer(MapLayer.Field);
            SetVerticesDirty();
        }

        Vector2 ToHud(Vector2 screen) => new Vector2(screen.x,h*Scale-screen.y)/Scale;
        public bool OverChart(Vector2 point) => chart.Contains(ToHud(point));

        internal bool HasPanelControl(Action action,int id)
        {
            if (!LayoutCurrent) return false;
            for (int i=fieldHits;i<hits.Count;i++)
                if (hits[i].action==action && hits[i].id==id) return true;
            return false;
        }

        internal Vector2 ControlCenter(Action action,int id=0,int skip=0)
        {
            Vector2? first=null;
            foreach (var hit in hits)
            {
                if (hit.action!=action || hit.id!=id) continue;
                if (skip>0) { skip--; continue; }
                var center=new Vector2(hit.rect.center.x,h-hit.rect.center.y)*Scale;
                if (Hit(center,out _)==(action,id)) return center;
                first??=center;
            }
            // The chart centre is also used for projection, even under a marker.
            return first ?? throw new System.InvalidOperationException($"No {action}:{id} on {play.Menu}");
        }
        public Vector2 ToMap(Vector2 point)
        {
            var uv = Rect.PointToNormalized(chart,ToHud(point));
            var window=SupplyOpen ? supplyWindow : DistrictWindow;
            var p=window.min+new Vector2(uv.x*window.width,(1-uv.y)*window.height);
            return new Vector2(Mathf.Clamp(p.x,0,Game.Map.Width),Mathf.Clamp(p.y,0,Game.Map.Height));
        }

        // Use the last drawn controls for selection too. The temporary layout
        // reservations have already been reused for the minimap by input time.
        int PanelAt(Vector2 p)
        {
            for (int i=hits.Count-1;i>=fieldHits;--i)
                if (hits[i].rect.Contains(p)) return i;
            return -1;
        }

        internal bool Exposed(Vector3 screen) =>
            screen.z>0 && play.Rig.Lens.pixelRect.Contains(screen) && PanelAt(ToHud(screen))<0;

        // Input and hover read the same drawn controls, even if a key changed tools.
        (Vector2 point,bool labels,int index)? lastHit;
        internal bool HitUnitCard => lastHit is { } hit && hit.index>=cardStart && hit.index<cardEnd;

        void ClearHits()
        {
            hits.Clear();
            drawnUnit=play.First;
            fieldHits=cardStart=cardEnd=0;
            lastHit=null;
        }

        public (Action action,int value) Hit(Vector2 point,out bool fieldLabel)
        {
            var p=ToHud(point);
            bool labels=play.Mode==Tool.Select && !play.Dragging && !play.Aiming;
            int best;
            if (lastHit is { } last && last.labels==labels && last.point.Equals(p)) best=last.index;
            else
            {
                best=HitIndex(p,labels);
                lastHit=(p,labels,best);
            }
            fieldLabel=best>=0 && best<fieldHits;
            if (best<0) return (Action.Ground,0);
            var hit=hits[best];
            // A guest can receive a road change or a replacement before input.
            // A cached hit must still match what was shown.
            if (hit.action==Action.Route && ((uint)hit.id>=Game.Sites.Count ||
                (int)Game.Sites[hit.id].Priority!=hit.displayedKey)) return (Action.Block,0);
            if (hit.action is Action.Person or Action.Inspect &&
                (drawnUnit!=play.First || play.Selection.Count!=1 || !play.ShowsMember(hit.id,hit.displayedKey)))
                return (Action.Block,0);
            return (hit.action,hit.id);
        }

        // Panels win over the field. Among field marks under the pointer the
        // one whose centre is nearest wins, so padded counters in a tight
        // cluster each keep their own share of the ground.
        int HitIndex(Vector2 p,bool labels)
        {
            int best=PanelAt(p);
            if (best>=0 || !labels) return best;
            float nearest=float.MaxValue;
            // Back to front, so the last drawn mark also wins exact ties.
            for(int i=fieldHits-1;i>=0;--i)
            {
                var r=hits[i].rect;
                if (!r.Contains(p)) continue;
                float d=(r.center-p).sqrMagnitude;
                if (d<nearest) { nearest=d; best=i; }
            }
            return best;
        }

        bool Hitbox(Rect r,Action action,string text = null,int id = 0)
        {
            int key=action is Action.Person or Action.Inspect ? drawnUnit.Reports[id].Key :
                action==Action.Route ? (int)Game.Sites[id].Priority : 0;
            hits.Add((r,action,id,key));
            if (hover!=(action,id) || !r.Contains(mouse)) return false;
            hint = text;
            return true;
        }

        // Coordinates in design pixels measured from the top left, including
        // source regions in the atlas. Only convert to canvas space here.
        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 tint,Rect src)
        {
            int k = vertexCount;
            if (k >= MaxVertices) return;
            vertexCount += 4;
            if (opacity < 1) tint.a = (byte)(tint.a*opacity);
            var uv = src.size == Vector2.zero ? new Rect(7,605,1,1) : src;
            float l = uv.x/sheetWidth, r = uv.xMax/sheetWidth, t = 1-uv.y/SheetHeight, bottom = 1-uv.yMax/SheetHeight;
            positions[k]=new Vector3(a.x*Scale,-a.y*Scale);
            positions[k+1]=new Vector3(b.x*Scale,-b.y*Scale);
            positions[k+2]=new Vector3(c.x*Scale,-c.y*Scale);
            positions[k+3]=new Vector3(d.x*Scale,-d.y*Scale);
            tints[k]=tints[k+1]=tints[k+2]=tints[k+3]=tint;
            coordinates[k]=new Vector2(l,t);
            coordinates[k+1]=new Vector2(r,t);
            coordinates[k+2]=new Vector2(r,bottom);
            coordinates[k+3]=new Vector2(l,bottom);
        }

        void Paint(Rect r,Color32 tint,Rect src = default)
        {
            Quad(r.min,new Vector2(r.xMax,r.y),r.max,new Vector2(r.x,r.yMax),tint,src);
        }

        void Block(float x,float y,float width,float height,Color32 tint) =>
            Paint(new Rect(x,y,width,height),tint);

        // Blend the two ends in the same quad as the rest of the sheet.
        void Shade(Rect r,Color32 start,Color32 end,bool vertical=false)
        {
            int k=vertexCount;
            Paint(r,start);
            if (vertexCount==k) return;
            if (opacity<1) end.a=(byte)(end.a*opacity);
            tints[k+2]=tints[k+(vertical?3:1)]=end;
        }

        void Border(Rect r,Color32 tint,float thickness = 1)
        {
            if (r.width<=2*thickness || r.height<=2*thickness)
            {
                // A straight drag is a line. Its inset can already be inverted.
                if (r.width>=0 && r.height>=0)
                    Block(r.x,r.y,Mathf.Max(thickness,r.width),Mathf.Max(thickness,r.height),tint);
                return;
            }
            Block(r.x,r.y,r.width,thickness,tint);
            Block(r.x,r.yMax-thickness,r.width,thickness,tint);
            Block(r.x,r.y+thickness,thickness,r.height-2*thickness,tint);
            Block(r.xMax-thickness,r.y+thickness,thickness,r.height-2*thickness,tint);
        }

        void Stroke(Vector2 from,Vector2 to,float weight,Color32 tint)
        {
            Vector2 side = Vector2.Perpendicular(to-from).normalized*weight*.5f;
            Quad(from+side,to+side,to-side,from-side,tint,default);
        }

        void TextLink(Rect r,string label,Action action,int id,Color32 tint,string help=null)
        {
            bool hot=Hitbox(r,action,help,id);
            if (hot) Paint(r,Fade(paper,.10f));
            Text(label,r.center.x,r.center.y,15,hot?white:tint,Type.Book,Align.Center,max:r.width-9);
        }

        void ControlFace(Rect r,bool hot,bool selected=false)
        {
            Paint(r,selected ? hot?white:amber : hot?raised:play.Modal?slate:glassInset);
            if (!selected) Block(r.x,r.yMax-1,r.width,1,hot?focusGold:keyline);
        }

        void PanelPlate(Rect r,Color32 tint,bool block = true)
        {
            Paint(r,tint);
            if (block) Hitbox(r,Action.Block);
        }

        // Icons 0-31 sit beside the chart; 32 and up in the block below the portraits;
        // 80 and up are the solid role pictograms in the strip under the type (Art/marks.py).
        void Icon(int i,float x,float y,float size,Color32 tint) =>
            Paint(new Rect(x,y,size,size),tint,i >= 80 ? new Rect((i-79)*64,576,64,64) :
                i < 32 ? new Rect((i%8)*128,640+(i/8)*128,128,128) :
                new Rect(((i-32)%8)*128,layout.iconTop+((i-32)/8)*128,128,128));
        void Dot(Vector2 p,float size,Color32 tint,bool ring = false) =>
            Paint(new Rect(p.x-size/2,p.y-size/2,size,size),tint,new Rect(ring?1847:1697,647,134,134));
        Rect PortraitSource(int slot)
        {
            if (slot>=BatteryPortrait) return new Rect(1278+(slot-BatteryPortrait)*190,2750,176,176);
            if (Game.Own.FreeTowns) slot=layout.freeCards[slot];
            return new Rect(8+slot%8*254,1196+slot/8*254,236,236);
        }
        void Portrait(int slot,float x,float y,float size,float alpha = 1) =>
            Paint(new Rect(x,y,size,size),new Color(1,1,1,alpha),PortraitSource(slot));

        // Art/hud.py reads this order after the 95 printable ASCII slots.
        const string ExtraGlyphs = "°·×–’•…→−";
        const int GlyphStride = 56;
        const int GlyphColumns = sheetWidth/GlyphStride;

        static int Index(char c)
        {
            if (c>=' ' && c<='~') return c-' ';
            int i=ExtraGlyphs.IndexOf(c);
            return i<0 ? '?'-' ' : 95+i;
        }

        float Length(string text,float size,Type type = Type.Book,float spacing = 0) =>
            SpanLength(text,size,type,spacing);

        float SpanLength(System.ReadOnlySpan<char> text,float size,Type type = Type.Book,float spacing = 0)
        {
            if (text.IsEmpty) return 0;
            float n = 0;
            var face = widths[(int)type];
            for (int j=0; j<text.Length; j++) n += face[Index(text[j])];
            return n*(size/48)+(text.Length-1)*spacing;
        }

        void Text(string text,float x,float cy,float size,Color32 tint,Type type = Type.Book,
                  Align align = Align.Left,float spacing = 0,float max = float.PositiveInfinity) =>
            TextSpan(text,x,cy,size,tint,type,align,spacing,max);

        void TextSpan(System.ReadOnlySpan<char> text,float x,float cy,float size,Color32 tint,
                      Type type,Align align,float spacing,float max)
        {
            if (text.IsEmpty || max<=0) return;
            if (max < float.PositiveInfinity || align != Align.Left)
            {
                float length = SpanLength(text,size,type,spacing);
                if (length > max)
                {
                    size *= max/length;
                    spacing *= max/length;
                    length = max;
                }
                if (align != Align.Left) x -= align == Align.Right ? length : length*.5f;
            }
            float s = size/48f;
            float top = Mathf.Round((cy-size*.638f)*Scale)/Scale;
            var face = widths[(int)type];
            for (int i=0; i<text.Length; ++i)
            {
                int n = Index(text[i]);
                float advance=face[n];
                if (n != 0)
                {
                    ++glyphs;
                    // Keep the sheet's five-texel bearing on both sides of the advance.
                    const float padding=5;
                    float width=advance+2*padding;
                    Paint(new Rect(x-padding*s,top,width*s,64*s),tint,
                        new Rect(n%GlyphColumns*GlyphStride,((int)type*3+n/GlyphColumns)*64,width,64));
                }
                x += advance*s+spacing;
            }
        }

        void Code(string label,float x,float y,Color32 tint,float size = 12,Align align = Align.Left) =>
            Text(label,x,y,size,tint,Type.Mono,align,.22f);

        string Clock(int? ticks=null,bool showSeconds=true)
        {
            // Event times stay fixed. Only the live clock includes the fraction of a tick.
            float phase=ticks.HasValue ? ticks.Value*Skirmish.Step : play.Phase;
            int seconds=(int)(VideoSettings.Hour(phase)*3600);
            string time=Minutes(seconds/60);
            int second=seconds%60;
            return showSeconds ? Join(time,second<10?":0":":",Number(second)) : time;
        }

        const int CacheLimit=512;
        static void Store<TKey,TValue>(Dictionary<TKey,TValue> cache,TKey key,TValue value)
        {
            if (cache.Count>=CacheLimit) cache.Clear();
            cache.Add(key,value);
        }

        // Labels that change a few times a second are built once per value,
        // not once per frame, so the HUD produces almost no garbage.
        static readonly string[] numbers = new string[10000], minutes = new string[MatchRules.MaxMinutes*60+1], percents = new string[101];
        static string Number(int n) => n >= 0 && n < numbers.Length ? numbers[n] ??= n.ToString() : n.ToString();
        static string Minutes(int seconds) => seconds >= 0 && seconds < minutes.Length ?
            minutes[seconds] ??= $"{seconds/60:00}:{seconds%60:00}" : "--:--";
        static string Percent(float share)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(share*100),0,100);
            return percents[n] ??= n+"% done";
        }
        readonly Dictionary<(string,string,string,string),string> joined = new();
        const string WorkHint="Click to inspect  /  Right-click to help";
        string Join(string a,string b,string c=null,string d=null)
        {
            var key=(a,b,c,d);
            if (!joined.TryGetValue(key,out var text)) Store(joined,key,text=string.Concat(a,b,c,d));
            return text;
        }
        readonly Dictionary<(int,int),string> pairs = new();
        string Pair(int a,int b)
        {
            if (!pairs.TryGetValue((a,b),out var text)) Store(pairs,(a,b),text = Number(a)+"/"+Number(b));
            return text;
        }
        readonly Dictionary<string,string> capitals = new();
        string Upper(string text)
        {
            if (!capitals.TryGetValue(text,out var upper)) Store(capitals,text,upper = text.ToUpperInvariant());
            return upper;
        }
        readonly Dictionary<(string,int),string> phrases = new();
        string Phrase(string format,int value)
        {
            if (!phrases.TryGetValue((format,value),out var text))
                Store(phrases,(format,value),text = string.Format(format,value));
            return text;
        }
        static Color32 Fade(Color32 c,float opacity)
        {
            c.a = (byte)(c.a*Mathf.Clamp01(opacity));
            return c;
        }

        internal double BuildMs;

        (Skirmish game,int ticks,int viewer,float phase,bool paused,bool away,int focus,Vector2 pointer,string stats)? drawnPause;
        (Skirmish,int,int,float,bool,bool,int,Vector2,string)? PauseKey =>
            play && play.Menu==Panel.Pause && play.Lan.Stage==LanStage.Idle ?
                (Game,Game.Ticks,Game.Viewer,play.Phase,play.Paused,play.Away,MenuFocus,play.Pointer,
                    play.Prefs.Stats.Enabled ? play.Performance : null) : null;

        internal void RequestDraw()
        {
            if (drawnPause is { } shown && PauseKey is { } current && shown.Equals(current) && LayoutCurrent) return;
            SetVerticesDirty();
        }

        protected override void UpdateGeometry()
        {
            long started = Timings.Cpu;
            vertexCount=0;
            Populate();
            UploadSheet();
            canvasRenderer.SetMesh(sheetMesh);
            drawnPause=PauseKey;
            BuildMs = FieldGame.Elapsed(ref started);
            Timings.Add(Timings.Part.Hud,BuildMs);
            Timings.Add(Timings.Part.View,BuildMs);
        }

        void UploadSheet()
        {
            if (!sheetMesh)
            {
                sheetMesh = new Mesh { name = "Field notes" };
                sheetMesh.MarkDynamic();
                indexCount=indexCapacity=0;
            }
            if (vertexCount==0)
            {
                if (indexCount!=0) sheetMesh.Clear();
                indexCount=indexCapacity=0;
                return;
            }
            const MeshUpdateFlags flags=MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;
            int count=vertexCount/4*6;
            Debug.Assert(vertexCount%4==0 && count<=triangles.Length && triangles[count-2]==vertexCount-1);
            // Retire references before removing vertices. Capture reads exactly the live colour stream.
            if (count<indexCount)
                sheetMesh.SetIndexBufferData(emptyIndices,0,count,indexCount-count,flags);
            sheetMesh.SetVertices(positions,0,vertexCount,flags);
            sheetMesh.SetColors(tints,0,vertexCount,flags);
            sheetMesh.SetUVs(0,coordinates,0,vertexCount,flags);
            if (count==indexCount && meshSize.Equals(drawnAt.size)) return;

            if (count>indexCapacity)
            {
                sheetMesh.SetIndexBufferParams(count,IndexFormat.UInt16);
                sheetMesh.subMeshCount=1;
                indexCapacity=count;
                indexCount=0;
            }
            if (count>indexCount)
                sheetMesh.SetIndexBufferData(triangles,indexCount,indexCount,count-indexCount,flags);
            indexCount=count;
            meshSize=drawnAt.size;
            // The overlay fills the canvas from its top-left pivot, even while labels glide.
            var bounds=new Bounds(new Vector3(meshSize.x*.5f,-meshSize.y*.5f),meshSize);
            sheetMesh.SetSubMesh(0,new SubMeshDescriptor(0,count) {
                firstVertex=0,vertexCount=vertexCount,bounds=bounds
            },flags);
            sheetMesh.bounds=bounds;
            Debug.Assert(sheetMesh.vertexCount==vertexCount && sheetMesh.GetIndexCount(0)==count);
        }

        float? BattleScale => play.Modal ? null : play.Prefs.HudScale.Factor;
        (Vector2 size,float? scale,Rect viewport,Panel menu,bool air,bool supply,Action panel) drawnAt;
        (Vector2,float?,Rect,Panel,bool,bool,Action) LayoutKey =>
            (rectTransform.rect.size,BattleScale,play.Rig?.Lens.pixelRect ?? default,play.Menu,play.InAir,SupplyOpen,OpenPanel);
        internal bool LayoutCurrent => drawnAt.viewport.width>=2 && drawnAt.viewport.height>=2 && drawnAt==LayoutKey;

        // A redraw between input samples can replace the layout that took the press.
        bool layoutChanged;
        internal bool BeginPointerFrame(bool captured)
        {
            bool stale=layoutChanged && (captured || dragTruck!=null);
            layoutChanged=false;
            return !stale && LayoutCurrent;
        }

        void MeasureScreen(Vector2 resolution,float? battleScale)
        {
            float nominal = Mathf.Min(resolution.x/1420f,resolution.y/828f);
            float compact = Mathf.Min(resolution.x/1170f,resolution.y/676f);
            Scale = Mathf.Max(.1f,Mathf.Max(nominal,Mathf.Min(compact,.93f)));
            if (battleScale is float factor) Scale=Mathf.Max(.1f,Mathf.Min(compact,Scale*factor));
            w = resolution.x/Scale;
            h = resolution.y/Scale;
        }

        void Populate()
        {
            if (!play) return;
            // Resolve against the same complete layout and scale that received input.
            hover=Hit(play.Pointer,out bool fieldLabel);
            if (!LayoutCurrent)
            {
                layoutChanged=true;
                hover=(Action.Ground,0);
            }
            drawnAt=LayoutKey;
            bool pointerOnPanel=hover.action!=Action.Ground && !fieldLabel;
            ClearHits();
            fieldPanels.Clear();
            ClearReservations();
            chart=mapInset=default;
            Inset = 0;
            if (play.Game==null && play.Menu!=Panel.Loading) return;
            MeasureScreen(drawnAt.size,drawnAt.scale);
            if (w<=0 || h<=0) return;
            mouse = ToHud(play.Pointer);
            hint = null;
            if (play.Minimal && !play.Modal)
            {
                if (play.Aiming) MoveArrow();
                if (!play.Away) VoteStrip(w*.5f,8);
                return;
            }
            if (!play.Modal) RefreshPanel();
            Inset = play.Modal ? 0 : Side/w;
            if (play.Menu==Panel.Loading)
            {
                LoadingPage();
                return;
            }
            if (play.Away && !play.Modal)
            {
                // A local loss of focus never stops the shared LAN clock.
                Inset = 0;
                Paint(new Rect(0,0,w,h),Fade(ground,.59f));
                var card=new Rect(w/2-211,h/2-70,422,140);
                PanelPlate(card,ink);
                Block(card.x,card.y,card.width,3,amber);
                Text(play.Lan.Active && !play.Paused?"LAN battle in progress":"Paused",w/2,h/2-22,30,paper,Type.Heavy,Align.Center);
                Text("Click the window to return",w/2,h/2+22,19,quiet,align:Align.Center);
                Performance();
                return;
            }
            if (play.Modal) { Modal(); Performance(); return; }
            if (play.InAir) { AirHud(); Performance(); return; }
            long counted = Timings.Now;
            TrackUnits();
            ReadGarrisons();
            // Panels claim their places first; field labels keep clear of them.
            Measure();
            ReadSupport();
            var house=play.House;
            var job=house==null ? null : play.HouseWork(house);
            bool convert=house!=null && house.CanAdapt && house.Service==null && job==null;
            string aimHint=null;
            if (!ExpandedMap && (play.PickingPoint || play.Mode is Tool.Select or Tool.ForceTarget))
            {
                ReserveFieldPanels(convert);
                HudSalvage();
                HudCapture();
                RadioRings(false);
                if (play.Mode==Tool.Select) FieldLabels();
                else SupportOverlay(false);
                if (play.Mode==Tool.ForceTarget) aimHint=play.TargetPending ? WaitingForHost : TargetPreview();
                else if (play.Mode==Tool.Select) OrderedTarget(false);
            }
            Timings.Lap(Timings.Part.Counters,counted);
            if (!ExpandedMap && play.ShowTrench)
            {
                // Project just above the boards so revetments cannot hide the slots.
                float size=Mathf.Clamp(420/play.Rig.Span,7,21);
                foreach (var spot in play.TrenchPlaces)
                {
                    if (!Project(spot.World(Game.Map.Elevation(spot)+.75f),out var at)) continue;
                    Dot(at,size+3,ink);
                    Dot(at,size,play.TrenchFits ? calm : accent,true);
                    Dot(at,size*.26f,white);
                }
            }
            if (!ExpandedMap) HudEquipment();
            fieldHits=hits.Count;
            if (ExpandedMap)
            {
                var backdrop=new Rect(0,0,w-Side,h);
                if (!SupplyOpen) Block(0,0,w,h,new Color32(14,18,20,255));
                Hitbox(backdrop,Action.Chart);
                MeasureChart();
            }
            else
            {
                Messages();
                cardStart=hits.Count;
                Selection();
                cardEnd=hits.Count;
                if (Station!=null) StationPanel();
                if (play.Following && play.Mode!=Tool.Build)
                {
                    var name=PersonName(play.First.Reports[play.SelectedPerson]);
                    Tag(Join("Following ",name,"   /   Esc or W A S D to stop"),new Vector2(ObjectiveCenter,TrafficTop-17),amber,15);
                }
            }
            FieldBar();
            if (!companyHidden) Sidebar();
            else if (chart.width>0) InsetControls();
            if (chart.width>0) Map();
            HudTemporary();
            const string missionWarning="Friendlies nearby  /  Alt + right-click to fire";
            bool warnMission=play.Prefs.Hints.Enabled && play.WarnMission(hover,fieldLabel);
            if (warnMission) hint=missionWarning;
            if (play.Prefs.Hints.Enabled && play.BoardTarget(hover,hint:true) is Group vehicle) hint=BoardHint(vehicle);
            // Coach the actual final hit rectangles, including labels displaced on the map.
            TrainingCard();
            if (ExpandedMap)
            {
                if (play.PickingPoint) Placement();
                else if (play.Message!=null)
                {
                    float bottom=SupplyOpen ? MapSpace.yMax : h;
                    Tag(play.Message,new Vector2((w-Side)*.5f,bottom-22),paper,16);
                }
                if (hint!=null && play.Prefs.Hints.Enabled)
                {
                    if (!SupplyOpen && !play.PickingPoint && play.Message==null)
                        Text(hint,chart.center.x,h-16,15,quiet,Type.Heavy,Align.Center,max:w-Side-20);
                    else Tooltip(hint);
                }
                VoteStrip(ObjectiveCenter,HeaderBottom);
                Performance();
                return;
            }
            // A hotkey can put a window under a stationary cursor this frame.
            if (!pointerOnPanel && PanelAt(mouse)>=0) { pointerOnPanel=true; hint=null; }
            if (hint == null && play.HoveredStructure != null && !play.OverHud && !pointerOnPanel &&
                (play.Hovered == null || play.Hovered.Garrison == play.HoveredStructure.Id))
                hint = StructureHint(play.HoveredStructure);
            if (hint == null && play.HoveredWork != null && !play.OverHud && !pointerOnPanel)
            {
                var work=play.HoveredWork;
                // The line marker already shows progress and cancellation clear of the stroke.
                if (play.CanHelp) hint=WorkHint;
                else if (!work.Line || !slots.TryGetValue(JobKey|work.Ticket,out var marker) || marker.Frame!=labelFrame)
                    hint=Join(work.Label,"  /  ",WorkLabel(work),"  /  Delete cancels");
            }
            if (hint==null && play.Prefs.Hints.Enabled && !pointerOnPanel && !play.Dragging && !play.Aiming &&
                play.Hovered is Group squad && (uint)play.HoveredMember<squad.Reports.Length)
                PersonHint(squad,play.HoveredMember);
            if (play.Mode==Tool.Occupy || play.ShowTrench)
            {
                hint=play.TrenchNeeded==0 ? "Click a dug trench  /  Esc to cancel" :
                    play.TrenchPlaces.Count==0 ? "No free positions within reach" :
                    !play.TrenchFits ? Join(Phrase("Only {0} of ",play.TrenchPlaces.Count),
                        Phrase("{0} places free  /  Extend the trench or select fewer troops",play.TrenchNeeded)) :
                    Phrase(play.Mode==Tool.Occupy ? "Click to occupy trench  /  {0} infantry  /  Shift to run" :
                        "Right-click to occupy trench  /  {0} infantry  /  Shift to run",play.TrenchNeeded);
            }
            if (play.Mode==Tool.AirStation) Toast(play.Invalid ?? airPlacement);
            else if (play.Mode==Tool.ForceTarget) Toast(play.PriorityMessage && play.Message!=null ? play.Message : aimHint);
            else if (play.Mode==Tool.Occupy) Toast(hint);
            else if (play.Aiming) MoveArrow();
            else if (house!=null)
            {
                HouseOrders(house,job,convert);
                if (warnMission && !houseBox.Contains(mouse))
                {
                    var lane=FieldArea;
                    if (houseBox.center.x<lane.center.x) lane.xMin=houseBox.xMax;
                    else lane.xMax=houseBox.xMin;
                    Tag(missionWarning,mouse+Vector2.down*32,amber,15,true,lane);
                }
            }
            else if (play.Mode != Tool.Select)
            {
                Placement();
                if (hint!=null && play.Prefs.Hints.Enabled) Tooltip(hint);
            }
            else if (play.Message!=null && play.PriorityMessage) Toast(play.Message);
            else if (play.Message != null) Toast(play.Message);
            else if (hint != null && play.Prefs.Hints.Enabled) Tooltip(hint);
            else if (play.Paused) Toast(play.Lan.Guest ? Join("Paused for everyone   /   ",PauseHint) :
                play.Lan.Active ? "Paused for everyone   /   Space to resume" : "Paused   /   Space to resume");
            else if (play.Lan.GuestBehind) Toast("A player is catching up");
            else if (companyHidden && Station==null && play.Prefs.Tips.Enabled && !play.Training.Active &&
                play.First==null && Game.Seconds<12 && !Dispatches) Toast(OpeningTip);
            VoteStrip(ObjectiveCenter,objectiveBounds.yMax);
            Performance();
        }

        string VoteQuestion => play.Lan.VotingOnPause ? (play.Paused ? "Resume battle?" : "Pause battle?") :
            Join("Set speed to ",SpeedLabel((int)play.Lan.ProposedRate),"?");

        const int VoteHeight=38;
        float VoteSpace => play.Lan.VoteId>0 ? VoteHeight+6 : 0;

        void VoteStrip(float center,float top)
        {
            var lan=play.Lan;
            int id=lan.VoteId;
            if (id<=0) return;
            var r=new Rect(center-201,top,402,VoteHeight);
            PanelPlate(r,glass);
            Block(r.x,top,3,r.height,amber);
            Text(VoteQuestion,r.x+12,top+11,16,white,Type.Heavy,max:178);
            Text(Phrase("{0}s left",lan.VoteSeconds),r.x+258,top+11,14,focusGold,align:Align.Right);
            string tally=Join(Number(lan.VoteYes)," yes   ·   ",Phrase("{0} to pass",lan.VoteNeeded));
            string detail=Join(lan.VoteProposer,"   ·   ",tally);
            Text(Length(detail,14)<=246 ? detail : tally,r.x+12,top+28,14,ice);
            if (lan.MyVote==0)
            {
                StationButton(new Rect(r.xMax-132,top+3,61,32),"Yes",Action.VoteYes,id,calm);
                StationButton(new Rect(r.xMax-66,top+3,61,32),"No",Action.VoteNo,id,accent);
            }
            else Text(lan.MyVote>0 ? "Voted yes" : "Voted no",r.xMax-68,r.center.y,15,
                lan.MyVote>0 ? calm : accent,Type.Heavy,Align.Center);
        }

        void Performance()
        {
            if (!play.Prefs.Stats.Enabled || play.Performance==null) return;
            float right=w-(play.Modal?0:Side)-10;
            float width=Length(play.Performance,12,Type.Mono,.22f)+20;
            Block(right-width,h-30,width,24,ink);
            Code(play.Performance,right-10,h-18,calm,12,Align.Right);
        }
    }
}
