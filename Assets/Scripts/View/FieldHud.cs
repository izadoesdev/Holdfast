using System.Collections.Generic;
using System.Linq;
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
            // How wide a picture stands on a tile, in shares of the tile's room, so that all of one tab have one scale. Nought fills the frame.
            public float[] book, heavy, unitFeet, spans, teamSpans;
            public int[] cards, glyphs;
            public Vector4[] portraits, signBoxes, unitBoxes, teamBoxes;
            public string[] signs, units, teams;
            public int musterTop, teamColumns, teamRows;
        }
        // Plex Sans has tabular figures in both weights.
        internal enum Type { Book, Heavy }
        internal enum Align { Left, Center, Right }

        internal const float Gap=8, Edge=2*Gap, ControlHeight=5*Gap;
        const float OrderWidth=400;

        internal FieldGame play;
        internal Skirmish Game => play.Game;
        // The concrete lists, so a foreach over them allocates nothing per frame.
        internal List<Group> Units => Game.OwnDesk.Units;
        List<Structure> Buildings => Game.Map.Structures;
        // The whole HUD is one mesh with only the streams the Ink shader reads.
        // Leave 0xffff unused on 16-bit renderers. Every quad has the same winding.
        internal const int MaxVertices = 65532;
        internal readonly Vector3[] positions = new Vector3[MaxVertices];
        internal readonly Color32[] tints = new Color32[MaxVertices];
        internal readonly Vector2[] coordinates = new Vector2[MaxVertices];
        internal static readonly ushort[] triangles=QuadIndices(), emptyIndices=new ushort[triangles.Length];
        internal int vertexCount;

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
        internal Mesh sheetMesh;
        int indexCount,indexCapacity;
        Vector2 meshSize;
        internal Texture2D sheet;
        internal Material printMaterial;
        Metrics layout;
        float[][] widths;
        internal readonly List<(Rect rect,Action action,int id,int displayedKey)> hits = new(96);
        Group drawnUnit;
        public override Texture mainTexture => sheet;
        public float Scale { get; private set; } = 1;
        public float Inset { get; private set; }
        // Only the HUD clips the exposed field, including the footprint on the map.
        internal Rect FieldViewport => new(0,0,1-Inset,1);
        const int sheetWidth=2048, SheetHeight=4096;
        internal float w, h;
        Vector2 mouse;
        internal Rect chart;
        internal string hint,hintKey;
        internal int glyphs,ellipses;
        internal int fieldHits,cardStart,cardEnd,mapEnd;
        (Action action,int id) hover;
        internal const float HelpDelay=.3f;
        float helpAt;
        float? fieldHelpAt;
        internal void Pointing(bool moved,bool clear,float now)
        {
            if (clear) fieldHelpAt=null;
            else if (moved) fieldHelpAt=now+HelpDelay;
        }
        internal bool FieldHelpReady(float now) => now>=fieldHelpAt;
        bool FieldHelp => FieldHelpReady(FilmTime.Now);
        internal bool LayersOpen;
        // Multiplies the alpha of everything drawn while it is below one, so a
        // whole group of marks can fade in or out together.
        float opacity = 1;
        // How much light falls on a picture. Unlike opacity it stays solid.
        float lamp=1;
        // Letters that stand on the open field get a soft shadow (Ink.shader).
        bool shadowed;

        public static FieldHud Create(FieldGame game)
        {
            var canvas = new GameObject("Operations",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(game.transform,false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 12;
            // The print shader turns colours into light. The canvas would round every dark one to grey on the way.
            canvas.vertexColorAlwaysGammaSpace = true;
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
            graphic.material = graphic.printMaterial = PrintMaterial();
            graphic.LoadLayout();
            graphic.play = game;
            graphic.SetMaterialDirty();
            return graphic;
        }

        static Material PrintMaterial()
        {
            var ink=new Material(Resources.Load<Shader>("Field/Ink"));
            // HeldLand mixes the map in display space. Keep the HUD swatch in sRGB.
            ink.SetVector("_FriendlyMap",(Color)friendlyMark);
            ink.SetTexture("_UnitSigns",Resources.Load<Texture2D>("Field/UnitSigns"));
            ink.SetTexture("_Teams",Resources.Load<Texture2D>("Field/Teams"));
            ink.SetTexture("_Glyphs",Resources.Load<Texture2D>("Field/Glyphs"));
            return ink;
        }

        void LoadLayout()
        {
            layout=JsonUtility.FromJson<Metrics>(Resources.Load<TextAsset>("Field/Widths").text);
            widths=new[] { layout.book,layout.heavy };
            var atlas=printMaterial.GetTexture("_UnitSigns");
            float sx=(float)sheetWidth/atlas.width, sy=(float)SheetHeight/atlas.height;
            for (int i=0;i<layout.units.Length;i++)
            {
                string key=layout.units[i];
                const string suffix="_Portrait";
                bool detailed=key.EndsWith(suffix,System.StringComparison.Ordinal);
                if (detailed) key=key[..^suffix.Length];
                int split=key.IndexOf('_');
                var id=split<0 ? (key,"") : (key[..split],key[(split+1)..]);
                var r=layout.unitBoxes[i];
                if (detailed) feet.Add(id,layout.unitFeet[portraits.Count]);
                (detailed?portraits:profiles).Add(id,new Rect(r.x*sx-64*sheetWidth,r.y*sy,r.z*sx,r.w*sy));
            }
            for (int i=0;i<layout.signs.Length;i++)
            {
                var r=layout.signBoxes[i];
                signs.Add(layout.signs[i],new Rect(r.x,r.y,r.z,r.w));
            }
        }

        protected override void OnDestroy()
        {
            ReleaseFront();
            if (picture) Destroy(picture);
            if (printMaterial) Destroy(printMaterial);
            if (sheetMesh) Destroy(sheetMesh);
            base.OnDestroy();
        }

        internal Vector2 ToHud(Vector2 screen) => new Vector2(screen.x,h*Scale-screen.y)/Scale;
        public bool OverChart(Vector2 point)
        {
            var p=ToHud(point);
            // The command strip and alerts can cross the district at compact widths.
            return chart.Contains(p) && PanelAt(p)<mapEnd;
        }

        // The closed plates along the top scroll nothing, so the wheel over them still zooms.
        internal bool OverTopPlate(Vector2 point)
        {
            var p=ToHud(point);
            return TimePlate.Contains(p) || !play.Watching && StoresPlate.Contains(p) ||
                !ScoreOpen && new Rect(objectiveBounds.x,Edge,ScoreWidth,ScoreTall).Contains(p);
        }

        internal bool OnMapFrame(Vector2 point) => InsetFrame.Contains(ToHud(point));

        internal bool HasPanelControl(Action action,int id)
        {
            if (!LayoutCurrent) return false;
            for (int i=fieldHits;i<hits.Count;i++)
                if (hits[i].action==action && hits[i].id==id) return true;
            return false;
        }

        internal Vector2 HitSize((Action action,int id) control) => hits.Find(hit=>(hit.action,hit.id)==control).rect.size;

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

        // The map opens on its key or button only. Zooming in on it past the
        // street goes back to the field at the same place.
        internal void NavigateDistrict(CameraInput input,float dt,Vector2 drag,bool press)
        {
            var before=DistrictWindow;
            Vector2? pixel=play.Prefs.Anchor.Enabled ? null : input.WheelAt;
            var point=pixel.HasValue ? ToMap(pixel.Value) : before.center;
            float previousGoal=zoomWidth>0 ? zoomWidth : before.width;
            SteerDistrict(input,dt,drag,press);
            if (press || input.Grab || dt<=0 || drag!=Vector2.zero || input.Pan!=Vector2.zero ||
                input.Wheel==0 && input.KeyZoom==0) return;

            // Use the requested width, not the easing animation. Even a single
            // wheel notch crossing the boundary must return without a second tap.
            var window=DistrictWindow;
            float target=zoomWidth>0 ? zoomWidth : window.width;
            bool crossed=target<previousGoal && target<=FieldCamera.DistrictSpan*ChartShape;
            if (layer==MapLayer.Field && (!input.Tail || input.KeyZoom!=0) && crossed)
            {
                float span=Mathf.Min(FieldCamera.DistrictSpan,target/ChartShape);
                Fold();
                play.Rig.FromDistrict(point,span,pixel);
                return;
            }
            // SteerDistrict centres keys. Rebase both this step and any
            // remaining animation on the street visible under the pointer.
            if (input.Wheel==0 && pixel.HasValue)
            {
                zoomAnchor=point;
                SetDistrict(window.center+point-ToMap(pixel.Value),window.width);
            }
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
            crewTargets.Clear();
            cornerTargets.Clear();
            drawnUnit=play.First;
            fieldHits=cardStart=cardEnd=drawnEnemies=0;
            mapEnd=int.MaxValue;
            lastHit=null;
        }

#if UNITY_EDITOR
        // How many tiles an army has on a tab, with the carrier's squad and the aircraft that circles.
        internal static int Offers(Force army,int tab)
        {
            var cards=System.Array.FindAll(tabs[tab].cards,c=>army.Offers(Profile.Orders[c.Id]));
            return cards.Length+(SquadCard(cards)<0?0:1)+(tab==SupportTab?1:0);
        }

        internal (float label,float order) CheckReading(Vector2 size,float factor,float dpi)
        {
            MeasureScreen(size,factor,(dpi,500));
            return (Tall(Letters.Body),Tall(Letters.Head));
        }

        void BeginControlCheck()
        {
            ShowPanel(Action.Ground,redraw:false);
            MeasureScreen(play.Rig.Lens.pixelRect.size,1);
            ClearHits();
            ClearReservations();
            vertexCount=0;
        }

        internal bool CheckCornerTargets()
        {
            BeginControlCheck();
            chart=FieldInset;
            Vector2 Tap(Vector2 p) => new Vector2(p.x,h-p.y)*Scale;
            var edge=new Vector2(10,Game.Map.Size.Center.y);
            var center=Game.Map.Size.Center;
            var letter=ReserveLetter(center);
            var displaced=Tap(CornerPlace(center,18,18).center);
            bool separate=!cornerTargets[^1].badge.Overlaps(letter) && MapTarget(Tap(letter.center))==center;
            var adjacent=CornerPlace(center,18,18);
            separate&=!adjacent.Overlaps(letter) && !adjacent.Overlaps(cornerTargets[^2].badge);
            var border=Tap(CornerPlace(edge,12,12).center);
            bool hit=MapTarget(displaced)==center && MapTarget(border)==edge &&
                Vector2.Distance(ToMap(displaced),center)>1 && MapTarget(Tap(chart.min))==ToMap(Tap(chart.min));
            ClearHits();
            return separate && hit && MapTarget(displaced)==ToMap(displaced);
        }

        internal int CheckWeaponRack(float width)
        {
            BeginControlCheck();
            VehicleWeapons(new Rect(0,0,width,PanelTall),drawnUnit);
            return vertexCount;
        }

        internal Rect CheckStrip => new(100,200,PanelWide,PanelTall);
        internal (string fault,int portrait,string badge) CheckVehicleMarks()
        {
            BeginControlCheck();
            var g=drawnUnit;
            ReadUnit(g.Id,0,false);
            Vehicle(CheckStrip,g);
            return (FaultText(g),vertexCount,CornerNote(g));
        }

        internal (int separate,int controls) CheckHouseSigns(Structure house,Vector2 pointer=default)
        {
            hover=Hit(pointer,out _);
            BeginControlCheck();
            mouse=ToHud(pointer);
            ReadGarrisons();
            shownCount=0;
            foreach (var g in Units)
                if (g.Garrison==house.Id) shown[shownCount++]=g.Id;
            HouseSigns();
            fieldHits=hits.Count;
            return (shownCount,hits.Count);
        }

        // Whether the grid gives the same answers as a comparison with every place taken, and how many cells one place takes
        // that reaches far beyond the screen.
        internal bool CheckReservations(out int taken,out int cells)
        {
            BeginControlCheck();
            ClearReservations();
            var random=new System.Random(5);
            Rect Sign() => new((float)random.NextDouble()*w*1.4f-w*.2f,(float)random.NextDouble()*h*1.4f-h*.2f,
                10+(float)random.NextDouble()*150,10+(float)random.NextDouble()*60);
            for (int i=0;i<40;i++) reserved.Add(Sign());
            Clear(default);
            int before=reservedEntries.Count;
            reserved.Add(Rect.MinMaxRect(-4e6f,h*.7f,w*.3f,3e6f));
            bool same=true;
            for (int i=0;i<2000;i++)
            {
                var sign=Sign();
                same&=Clear(sign)!=reserved.Exists(r=>r.Overlaps(sign));
            }
            (taken,cells)=(reservedEntries.Count-before,reservedAcross*reservedDown);
            ClearReservations();
            return same;
        }
#endif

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
            if (hit.action is Action.Person or Action.Inspect or Action.ToggleWeapon &&
                (drawnUnit!=play.First || play.Selection.Count!=1 ||
                 hit.action!=Action.ToggleWeapon && !play.ShowsMember(hit.id,hit.displayedKey)))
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

        bool Hitbox(Rect r,Action action,string text = null,int id = 0,string shortcut=null)
        {
            int key=action is Action.Person or Action.Inspect ? drawnUnit.Reports[id].Key :
                action==Action.Route ? (int)Game.Sites[id].Priority : 0;
            hits.Add((r,action,id,key));
            if (hover!=(action,id) || !r.Contains(mouse)) return false;
            hint = text;
            hintKey = shortcut ?? (play.Modal ? null : play.Prefs.Keys.Hint(action,id));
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
            if (lamp < 1) tint = new Color32((byte)(tint.r*lamp),(byte)(tint.g*lamp),(byte)(tint.b*lamp),tint.a);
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
            // Thinner than a pixel, a line falls between two of them and is gone.
            thickness=Mathf.Max(thickness,1/Scale);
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

        // Keep individual dashes and route segments at one quad each in the shared HUD mesh.
        void Stroke(Vector2 from,Vector2 to,float weight,Color32 tint)
        {
            Vector2 side = Vector2.Perpendicular(to-from).normalized*weight*.5f;
            Quad(from+side,to+side,to-side,from-side,tint,default);
        }

        // A line through several points. Two pieces meet on the line that halves the bend, so there is neither a gap nor an overlap.
        void Stroke(System.ReadOnlySpan<Vector2> points,float weight,Color32 tint,bool closed=false)
        {
            int count=points.Length,pieces=closed ? count : count-1;
            if (count<(closed?3:2)) return;
            Vector2 side=Across(points,0),start=closed ? Bend(Across(points,count-1),side) : side;
            for (int i=0;i<pieces;i++)
            {
                int next=(i+1)%count;
                var after=closed || i<pieces-1 ? Across(points,next) : side;
                var end=Bend(side,after);
                Stroke(points[i],points[next],start,end,weight,tint);
                (side,start)=(after,end);
            }

            static Vector2 Across(System.ReadOnlySpan<Vector2> points,int i) =>
                Vector2.Perpendicular(points[(i+1)%points.Length]-points[i]).normalized;
            static Vector2 Bend(Vector2 before,Vector2 after) => (before+after)/Mathf.Max(.5f,1+Vector2.Dot(before,after));
        }

        // Across the pixel grid a line fades out over its last pixel on either side. Along the grid it is sharp as it is.
        void Stroke(Vector2 from,Vector2 to,Vector2 start,Vector2 end,float weight,Color32 tint)
        {
            bool grid=from.x==to.x || from.y==to.y;
            float half=weight*.5f,fade=grid ? 0 : Mathf.Min(half,.5f/Scale);
            Vector2 a=start*(half-fade),b=end*(half-fade);
            if (half>fade) Quad(from+a,to+b,to-b,from-a,tint,default);
            if (grid) return;
            Vector2 c=start*(half+fade),d=end*(half+fade);
            Fall(from+a,to+b,to+d,from+c,tint);
            Fall(to-b,from-a,from-c,to-d,tint);
        }

        // Fades out from the edge a to b towards c and d.
        void Fall(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 tint)
        {
            int k=vertexCount;
            Quad(a,b,c,d,tint,default);
            if (vertexCount>k) tints[k+2].a=tints[k+3].a=0;
        }

        void TextLink(Rect r,string label,Action action,int id,Color32 tint,string help=null,string key=null)
        {
            bool hot=Hitbox(r,action,help,id);
            if (hot) Paint(r,Fade(paper,.10f));
            KeyCaption(Grow(r,-4),label,key,Letters.Body,hot?white:tint);
        }

        void ControlFace(Rect r,bool hot) => Plate(r,hot?smokeHot:smoke,hot?rimLit:rim);

        // Hover help is read-only. Reserve its measured rectangle while the same
        // control stays hot, without making it intercept the next ground click.
        ((Action action,int id) control,Rect area) lastHelp;
        Rect helpArea;
        void HelpPlate(Rect area)
        {
            lastHelp=(hover,area);
            PanelPlate(area,desk,false);
        }

        void PanelPlate(Rect r,Color32 tint,bool block = true)
        {
            Plate(r,tint,rim);
            if (block) Hitbox(r,Action.Block);
        }

        // Every sign fills the same square on the sheet, so equal cells give equal signs (Art/hud.py signs()).
        readonly Dictionary<string,Rect> signs=new(180);
        readonly Dictionary<(string build,string mount),Rect> profiles=new();
        readonly Dictionary<(string build,string mount),Rect> portraits=new();
        // How far down its square each of the large shapes reaches.
        readonly Dictionary<(string build,string mount),float> feet=new();
        void Sign(string name,Vector2 center,Signs size,Color32 tint,bool mirrored=false,float turn=0)
        {
            var source=signs[name];
            if (mirrored) source=new Rect(source.xMax,source.y,-source.width,source.height);
            var up=Mathf.PI/180*turn;
            var right=new Vector2(Mathf.Cos(up),Mathf.Sin(up))*(Cell(size)*.5f);
            var down=Vector2.Perpendicular(right);
            Quad(center-right-down,center+right-down,center+right+down,center-right+down,tint,source);
        }

        void UnitSign(Profile unit,Vector2 center,Signs size,Color32 tint) => Sign(unit.Sign,center,size,tint);

        // Equipment is drawn from its model, all on one scale in a square that also carries the model's optical centre.
        // A flat thing leaves the square's upper and lower edge empty, which may reach out of a low frame.
        bool ProfileMark(string build,string mount,Rect frame,Color32 tint)
        {
            float side=Mathf.Min(frame.width,frame.height*1.8f);
            if (!(side*Scale>64 && portraits.TryGetValue((build,mount),out var src)) &&
                !profiles.TryGetValue((build,mount),out src)) return false;
            Paint(new Rect(frame.center.x-side*.5f,frame.center.y-side*.5f,side,side),tint,src);
            return true;
        }

        // Helicopters stand on the sheet of the teams.
        static readonly Dictionary<int,Role> aircraft=Profile.Roster.Where(unit=>unit.Helicopter).ToDictionary(unit=>unit.Picture,unit=>unit.Family);

        void Dot(Vector2 p,float size,Color32 tint,bool ring = false,float aspect=1) =>
            Paint(new Rect(p.x-size/2,p.y-size*aspect/2,size,size*aspect),tint,ring?FieldHud.ring:disc);
        int PortraitIndex(int slot,Faction? equipment)
        {
            int cards=layout.cards.Length/MatchRules.FactionCount;
            Debug.Assert((uint)slot<cards,"A picture from another army's cards");
            return layout.cards[(int)(equipment ?? Game.Own.Faction)*cards+slot];
        }
        internal Rect PortraitSource(int slot,Faction? equipment=null)
        {
            var box=layout.portraits[PortraitIndex(slot,equipment)];
            return new Rect(box.x,box.y,box.z,box.w);
        }

        void Portrait(int slot,float x,float y,float size,Faction? equipment=null)
        {
            var frame=new Rect(x,y,size,size);
            Plate(frame,tileFace,tileRim);
            if (aircraft.TryGetValue(slot,out var role)) { TeamArt(Profile.Find(role),Grow(frame,-4),equipment ?? Game.Own.Faction); return; }
            var src=PortraitSource(slot,equipment);
            // Put back the transparent rows trimmed by the packer on square cards.
            float height=size*src.height/src.width;
            Paint(new Rect(x,y+(size-height)*.5f,size,height),Color.white,src);
        }

        // Art/hud.py reads this order after the 95 printable ASCII slots.
        const string ExtraGlyphs = "°·×–’•…→−ÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÐÑÒÓÔÕÖØÙÚÛÜÝÞŸŒßẞĄĆĘŁŃŚŹŻŠŽºª§½¡¿¨´²³£¤¬µ¸€±«»";
        internal int GlyphOffset(int face,int index) => layout.glyphs[face*layout.book.Length+index];

        internal static int Index(char c)
        {
            if (c>=' ' && c<='~') return c-' ';
            if (c=='\u00a0') return 0;
            int i=ExtraGlyphs.IndexOf(c);
            return i<0 ? '?'-' ' : 95+i;
        }

        internal float Length(string text,Letters size,Type type = Type.Book,float spacing = 0) =>
            SpanLength(text,size,type,spacing);

        float SpanLength(System.ReadOnlySpan<char> text,Letters size,Type type = Type.Book,float spacing = 0)
        {
            if (text.IsEmpty) return 0;
            float n = 0;
            var face = widths[(int)type];
            for (int j=0; j<text.Length; j++) n += face[Index(text[j])];
            return n*(Tall(size)/48)+(text.Length-1)*spacing;
        }

        internal void Text(string text,float x,float cy,Letters size,Color32 tint,Type type = Type.Book,
                  Align align = Align.Left,float spacing = 0,float max = float.PositiveInfinity) =>
            TextSpan(text,x,cy,size,tint,type,align,spacing,max);

        void TextSpan(System.ReadOnlySpan<char> text,float x,float cy,Letters size,Color32 tint,
                      Type type,Align align,float spacing,float max)
        {
            if (text.IsEmpty || max<=0) return;
            float s = Tall(size)/48;
            var face = widths[(int)type];
            bool clipped=false;
            if (max < float.PositiveInfinity || align != Align.Left)
            {
                float length = SpanLength(text,size,type,spacing);
                if (length > max)
                {
                    // Named places and callsigns can be arbitrarily long. Keep the type legible.
                    ++ellipses;
                    clipped=true;
                    length+=face[Index('…')]*s+spacing;
                    int end=text.Length;
                    while (end>0 && length>max) length-=face[Index(text[--end])]*s+spacing;
                    if (length>max) return;
                    text=text.Slice(0,end);
                }
                if (align != Align.Left) x -= align == Align.Right ? length : length*.5f;
            }
            // The baseline is at texel 47. Centre the 34-texel capital, not the em.
            float top = Mathf.Round((cy-(47-34*.5f)*s)*Scale)/Scale;
            int count=text.Length+(clipped?1:0);
            for (int i=0; i<count; ++i)
            {
                int n = Index(i<text.Length?text[i]:'…');
                float advance=face[n];
                if (n != 0)
                {
                    ++glyphs;
                    // Keep the sheet's five-texel bearing on both sides of the advance.
                    const float padding=5;
                    // A cell has 64 rows. The last three already show the soft edge of the letter below it.
                    const int rows=61;
                    float width=advance+2*padding;
                    int offset=GlyphOffset((int)type,n);
                    Paint(new Rect(x-padding*s,top,width*s,rows*s),tint,
                        new Rect(offset%sheetWidth+(shadowed?2*sheetWidth:0),offset/sheetWidth,width,rows));
                }
                x += advance*s+spacing;
            }
        }

        void Code(string label,float x,float y,Color32 tint,Letters size = Letters.Small,Align align = Align.Left) =>
            Text(label,x,y,size,tint,align:align,spacing:.22f);

        string Clock(int? ticks=null,bool showSeconds=true)
        {
            // Event times stay fixed. Only the live clock includes the fraction of a tick.
            float phase=ticks.HasValue ? ticks.Value*Skirmish.Step : play.Phase;
            int seconds=(int)(Vale.Hour(Game.Map.Layout.Id,phase)*3600);
            string time=Minutes(seconds/60);
            int second=seconds%60;
            return showSeconds ? Join(time,second<10?":0":":",Number(second)) : time;
        }

        const int CacheLimit=512;
        static string Store<TKey>(Dictionary<TKey,string> cache,TKey key,string value)
        {
            if (cache.Count>=CacheLimit) cache.Clear();
            cache.Add(key,value);
            return value;
        }

        static string Cached<TKey>(Dictionary<TKey,string> cache,TKey key,System.Func<TKey,string> format) =>
            cache.TryGetValue(key,out string text) ? text : Store(cache,key,format(key));

        // Labels that change a few times a second are built once per value,
        // not once per frame, so the HUD produces almost no garbage.
        static readonly string[] numbers = new string[10000], minutes = new string[240*60+1], percents = new string[101];
        static string Number(int n) => (uint)n<numbers.Length ?
            numbers[n] ??= n.ToString("N0",System.Globalization.CultureInfo.InvariantCulture) :
            n.ToString("N0",System.Globalization.CultureInfo.InvariantCulture);
        internal static string Minutes(int seconds) => seconds < 0 ? "--:--" : seconds < minutes.Length ?
            minutes[seconds] ??= Stopwatch(seconds) : Stopwatch(seconds);
        static string Stopwatch(int seconds) => $"{seconds/60:00}:{seconds%60:00}";
        static string Percent(float share)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(share*100),0,100);
            return percents[n] ??= n+"% done";
        }
        static string WorkShare(Workplace work) => Percent(Mathf.Min(.99f,work.Progress));

        string Unfinished(Workplace work,string what,string next=Workplace.GoOn)
        {
            string title=what==null ? "Unfinished" : Join(Workplace.Unfinished,what);
            string status=Join(title," · ",WorkShare(work));
            return next==null ? status : Join(status," · ",next);
        }
        readonly Dictionary<(string a,string b,string c,string d),string> joined = new();
        readonly Dictionary<(int a,int b),string> pairs = new();
        readonly Dictionary<string,string> capitals = new(), smalls = new(), unstopped = new();
        readonly Dictionary<(string format,int value),string> phrases = new();

        string Join(string a,string b,string c=null,string d=null) =>
            Cached(joined,(a,b,c,d),static k=>string.Concat(k.a,k.b,k.c,k.d));
        string Pair(int a,int b) => Cached(pairs,(a,b),static k=>Number(k.a)+"/"+Number(k.b));
        string Upper(string text) => Cached(capitals,text,static s=>s.ToUpperInvariant());
        string Lower(string text) => Cached(smalls,text,static s=>s.ToLowerInvariant());
        // A sentence that goes on after a dot.
        string Unstopped(string text) => Cached(unstopped,text,static s=>s.TrimEnd('.'));
        string Phrase(string format,int value) =>
            Cached(phrases,(format,value),static k=>k.format.Contains("{0}") ? k.format.Replace("{0}",Number(k.value)) :
                string.Format(System.Globalization.CultureInfo.InvariantCulture,k.format,k.value));

        static Color32 Fade(Color32 c,float opacity)
        {
            c.a = (byte)(c.a*Mathf.Clamp01(opacity));
            return c;
        }

        internal double BuildMs;

        (Skirmish game,int ticks,int viewer,float phase,bool paused,bool away,int focus,Vector2 pointer,bool help,string stats)? drawnPause;
        (Skirmish,int,int,float,bool,bool,int,Vector2,bool,string)? PauseKey =>
            play && play.Menu==Panel.Pause && play.Lan.Stage==LanStage.Idle ?
                (Game,Game.Ticks,Game.Viewer,play.Phase,play.Paused,play.Away,MenuFocus,play.Pointer,hint!=null && HelpReady,
                    play.Prefs.Stats.Enabled ? play.Performance : null) : null;

        internal void RequestDraw()
        {
            if (veil<=0 && drawnPause is { } shown && PauseKey is { } current && shown.Equals(current) && LayoutCurrent) return;
            SetVerticesDirty();
        }

        // With the interface hidden, a hand on the mouse brings up the one button that shows it again.
        (Vector2 at,float when) stirred=(default,float.NegativeInfinity);
        void WayBackIn()
        {
            const float Stays=2;
            // Where it lies when the interface goes is no movement yet.
            if (mouse!=stirred.at) stirred=(mouse,stirred.at==default ? stirred.when : FilmTime.Now);
            var cell=new Rect(Edge,Edge,ControlHeight,ControlHeight);
            if (FilmTime.Now-stirred.when>Stays && !cell.Contains(mouse)) return;
            bool over=Hitbox(cell,Action.ToggleHud);
            Plate(cell,over ? smokeHot : smoke,rim);
            Sign("eye",cell.center,Signs.Small,white);
            if (over) Tooltip("Show interface");
        }

        // Every panel starts with a full pen. What one of them can't draw is left out, the others stay.
        void Draw(System.Action<FieldHud> panel)
        {
            opacity=1;
            Frame.Part(this,panel);
        }

        protected override void UpdateGeometry()
        {
            long started = Timings.Cpu;
            if (play) play.Reached(Stretch.Engine);
            vertexCount=0;
            Draw(static h => h.Populate());
            Draw(static h => h.Veil());
            UploadSheet();
            canvasRenderer.SetMesh(sheetMesh);
            drawnPause=PauseKey;
            BuildMs = FieldGame.Elapsed(ref started);
            if (play) play.Reached(Stretch.Interface);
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

        bool LowView => play.Rig?.LowView==true;
        float? BattleScale => play.Modal ? null : play.Prefs.HudScale.Factor;
        // Opening the radio or the detailed map changes what a press can reach even
        // though the main page is still the chart.
        internal (Action,MapLayer,bool,bool,bool,bool) PanelLayout => (OpenPanel,layer,DistrictDetails,DistrictRadio,ScoreOpen,LayersOpen);
        (Vector2 size,float? scale,Rect viewport,Panel menu,bool air,bool supply,(bool low,bool eyes) camera,(Action,MapLayer,bool,bool,bool,bool) panel) drawnAt;
        (Vector2,float?,Rect,Panel,bool,bool,(bool low,bool eyes) camera,(Action,MapLayer,bool,bool,bool,bool)) LayoutKey =>
            (rectTransform.rect.size,BattleScale,play.Rig?.Lens.pixelRect ?? default,play.Menu,play.InAir,SupplyOpen,
                (LowView,play.Rig?.InEyes==true),PanelLayout);
        internal bool LayoutCurrent => drawnAt==LayoutKey && (play.Modal ||
            drawnAt.viewport.width>=2 && drawnAt.viewport.height>=2);

        // A redraw between input samples can replace the layout that took the press.
        bool layoutChanged;
        internal bool BeginPointerFrame(bool captured)
        {
            bool stale=layoutChanged && (captured || dragTruck!=null);
            layoutChanged=false;
            return !stale && LayoutCurrent;
        }

        // The shipped Plex faces draw a 34-pixel capital on a 48-pixel em.
        static float ReadingPixels(float minutes,float dpi,float distanceMm) =>
            Mathf.Ceil(2*distanceMm/25.4f*dpi*Mathf.Tan(minutes*Mathf.Deg2Rad/120)*48/34);

#if SILTLINE_CHECKS && !UNITY_EDITOR
        // A render texture has no physical size. Use the review displays only on request.
        static readonly bool readingDisplays=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-reading-displays")>=0;
        static (float dpi,float distance) ReferenceDisplay(Vector2 resolution)
        {
            var (inches,distance,body,order)=((int)resolution.x,(int)resolution.y) switch
            {
                (1366,768)=>(15.6f,500,13,17),
                (1512,982)=>(14.2f,500,17,21),
                (3024,1964)=>(14.2f,500,33,42),
                // A window of these pixels on the same dense display.
                // The last two are 1440 × 900 and 844 × 390 points.
                (1440,900) or (2880,1800) or (1688,780)=>(resolution.magnitude/new Vector2(3024,1964).magnitude*14.2f,500,33,42),
                (1920,1080)=>(24f,600,15,18),
                _=>(0f,600,0,0)
            };
            if (inches==0) return (96,600);
            float dpi=resolution.magnitude/inches;
            Debug.Assert(ReadingPixels(16,dpi,distance)==body && ReadingPixels(20,dpi,distance)==order);
            return (dpi,distance);
        }
#endif

        static (float dpi,float distance) ReadingDisplay(Vector2 resolution)
        {
#if SILTLINE_CHECKS && !UNITY_EDITOR
            if (readingDisplays) return ReferenceDisplay(resolution);
#endif
#if UNITY_STANDALONE && !UNITY_EDITOR
            var panel=Screen.mainWindowDisplayInfo;
            float dpi=panel.physicalDpi;
            if (dpi>0 && panel.height>0)
            {
                float inches=new Vector2(panel.width,panel.height).magnitude/dpi;
                if (Screen.fullScreen) dpi*=resolution.y/panel.height;
                return (dpi,inches<=18 ? 500 : 600);
            }
#endif
            float fallback=Screen.dpi;
            return (fallback>0 ? fallback : 96,600);
        }

        void MeasureScreen(Vector2 resolution,float? battleScale)
            => MeasureScreen(resolution,battleScale,ReadingDisplay(resolution));

        void MeasureScreen(Vector2 resolution,float? battleScale,(float dpi,float distance) display)
        {
            float read=ReadingPixels(16,display.dpi,display.distance);
            float order=ReadingPixels(20,display.dpi,display.distance);
            float compact=Mathf.Max(.1f,Mathf.Min(resolution.x/1170f,resolution.y/676f));
            // Grow the whole layout until the letters of running text and of titles fit their reading sizes.
            float reading=Mathf.Max(read/MostBody,order/MostHead);
            float native=battleScale.HasValue
                ? Mathf.Max(1,Mathf.Min(resolution.x/1920f,resolution.y/1080f))
                : Mathf.Max(.93f,Mathf.Min(resolution.x/1512f,resolution.y/982f));
            float factor=battleScale??1;
            Scale=Mathf.Min(compact,Mathf.Max(native,reading)*factor);
            // Below the minimum canvas size keep the compact layout's text in screen pixels.
            float fit=Mathf.Min(1,compact);
            bodyTall=Mathf.Clamp(read*factor/Scale,battleScale.HasValue?LeastBody:0,MostBody/fit);
            headTall=Mathf.Clamp(order*factor/Scale,battleScale.HasValue?LeastBody*1.25f:0,MostHead/fit);
            unit=Mathf.Max(1,read*factor/Scale/ReadingBody);
            w = resolution.x/Scale;
            h = resolution.y/Scale;
            column=new Column(new Vector2(w,h),unit,Scale);
        }

        float exitHintUntil;
        string aimHint;
        partial void ForecastLayer(ref bool drawn);

        void Populate()
        {
            if (!play) return;
            // Resolve against the same complete layout and scale that received input.
            var previous=hover;
            hover=Hit(play.Pointer,out bool fieldLabel);
            if (!LayoutCurrent)
            {
                layoutChanged=true;
                hover=(Action.Ground,0);
            }
            if (previous!=hover) helpAt=FilmTime.Now+HelpDelay;
            helpArea=LayoutCurrent && hover==lastHelp.control ? lastHelp.area : default;
            lastHelp=default;
            var layout=LayoutKey;
            if (layout.camera.eyes && !drawnAt.camera.eyes) exitHintUntil=FilmTime.Now+3;
            drawnAt=layout;
            bool pointerOnPanel=hover.action!=Action.Ground && !fieldLabel;
            ClearHits();
            fieldPanels.Clear();
            ClearReservations();
            MoveSignCount=0;
            chart=mapInset=default;
            Inset = 0;
            if (play.Game==null && play.Menu!=Panel.Loading && !play.AtTitle && play.Menu!=Panel.Setup) return;
            MeasureScreen(drawnAt.size,drawnAt.scale);
            if (w<=0 || h<=0) return;
            mouse = ToHud(play.Pointer);
            hint = hintKey = null;
            if (play.Minimal && !play.Modal)
            {
                if (drawnAt.camera.low) return;
                Draw(static h => h.GroupArrivals());
                if (play.Aiming) Draw(static h => h.MoveArrow());
                if (!play.Away) Draw(static h => h.VoteStrip(h.w*.5f,8));
                Draw(static h => h.WayBackIn());
                return;
            }
            if (!play.Modal) Draw(static h => h.RefreshPanel());
            Inset = play.Modal ? 0 : Side/w;
            if (play.Menu==Panel.Loading)
            {
                Hitbox(new Rect(0,0,w,h),Action.Block);
                Draw(static h => h.LoadingPage());
                return;
            }
            if (play.Away && !play.Modal)
            {
                // A local loss of focus never stops the shared LAN clock.
                Inset = 0;
                Paint(new Rect(0,0,w,h),Fade(ink,.59f));
                var card=new Rect(w/2-211,h/2-70,422,140);
                PanelPlate(card,desk);
                Text(play.Lan.Active && !play.Paused?"The battle goes on":"Paused",w/2,h/2-22,Letters.Head,paper,Type.Heavy,Align.Center);
                Text("Click the window to return",w/2,h/2+22,Letters.Body,muted,align:Align.Center);
                Draw(static h => h.Performance());
                return;
            }
            if (Game!=null) Draw(static h => h.ReadNews());
            if (play.Holding)
            {
                fieldPanels.Clear();
                chart=default;
                Draw(static h => h.ReadMoments());
                Draw(static h => h.HoldDeciding());
                Draw(static h => h.MomentOnGround());
                Draw(static h => h.BattleMoments());
                Draw(static h => h.Performance());
                return;
            }
            if (play.Modal) { Draw(static h => h.Modal()); Draw(static h => h.Performance()); return; }
            if (play.InAir) { Draw(static h => h.AirHud()); Draw(static h => h.Performance()); return; }
            // Follow ends before the lens has finished climbing back to the field.
            if (drawnAt.camera.low)
            {
                speedsOpen=false;
                quickRoster=card=default;
                if (drawnAt.camera.eyes)
                {
                    if (play.Following && FilmTime.Now<exitHintUntil)
                        Tag(Join(Shortcut(Action.Inspect)," / Esc to leave"),new Vector2(w/2,h-Edge-ControlHeight/2),white,Letters.Body);
                    Draw(static h => h.RidersRadio());
                    return;
                }
                chart=CornerMap ? FieldInset : default;
                Draw(static h => h.TrackUnits());
                Draw(static h => h.FieldBar());
                cardStart=hits.Count;
                Draw(static h => h.Rider());
                cardEnd=hits.Count;
                Draw(static h => h.RidersRadio());
                if (chart.width>0)
                {
                    Draw(static h => h.InsetControls());
                    Draw(static h => h.Map());
                }
                Draw(static h => h.BesideLabels());
                return;
            }
            long counted = Timings.Now;
            Draw(static h => h.TrackUnits());
            Draw(static h => h.ReadGarrisons());
            Draw(static h => h.ReadAttack());
            Draw(static h => h.ReadMoments());
            Draw(static h => h.HouseLights());
            // Panels claim their places first; field labels keep clear of them.
            Draw(static h => h.Measure());
            Draw(static h => h.ReadSupport());
            landing=outlook=null;
            if (play.First!=null) Draw(static h => h.ReadLanding());
            var house=play.House;
            var job=house==null ? null : play.HouseWork(house);
            bool convert=house!=null && house.CanAdapt && house.Service==null && job==null;
            aimHint=null;
            if (!ExpandedMap && (play.PickingPoint || plannedAttack!=null || play.Mode is Tool.Select or Tool.Build or Tool.ForceTarget or Tool.OuterStreets or Tool.Point))
            {
                Frame.Part((h:this,convert),static x => x.h.ReserveFieldPanels(x.convert));
                if (!play.Watching)
                {
                    Draw(static h => h.HudSalvage());
                    Draw(static h => h.HudWorks());
                    if (play.Mode is not (Tool.Select or Tool.OuterStreets or Tool.Point)) Draw(static h => h.HudCapture());
                }
                Draw(static h => h.RadioRings(false));
                if (play.Mode is Tool.Select or Tool.OuterStreets or Tool.Point)
                {
                    Draw(static h => h.FieldLabels());
                    // Units come first. An empty hull marks what they leave free.
                    if (!play.Watching) Draw(static h => h.HudCapture());
                }
                else if (play.Mode==Tool.Build) Draw(static h => h.DraftCounters());
                else
                {
                    if (plannedAttack!=null) Draw(static h => h.AttackOverlay());
                    Draw(static h => h.ContactIcons());
                    Draw(static h => h.SupportOverlay(false));
                    if (play.Mode==Tool.ForceTarget)
                    {
                        Draw(static h => h.ReserveOpenHouses(h.FieldArea));
                        Draw(static h => h.aimHint=h.EnemyCounters(aiming:true));
                    }
                }
            }
            // Over whatever the field shows in this mode.
            if (!ExpandedMap) Draw(static h => h.FriendSigns(false));
            Timings.Lap(Timings.Part.Counters,counted);
            if (!ExpandedMap && play.ShowTrench) Draw(static h => h.TrenchPreview());
            if (!ExpandedMap && !play.Watching)
            {
                Draw(static h => h.HudEquipment());
                Draw(static h => h.HudIncidents());
                Draw(static h => h.HudRelief());
            }
            fieldHits=hits.Count;
            if (ExpandedMap)
            {
                var backdrop=new Rect(0,0,w-Side,h);
                Hitbox(backdrop,Action.Chart);
            }
            else
            {
                Draw(static h => h.MomentOnGround());
                Draw(static h => h.Messages());
                cardStart=hits.Count;
                Draw(static h => h.Selection());
                cardEnd=hits.Count;
                if (Station!=null) Draw(static h => h.StationPanel());
            }
            if (!ExpandedMap)
            {
                Draw(static h => h.FieldBar());
                if (!companyHidden) Draw(static h => h.Sidebar());
                if (CornerMap) Draw(static h => h.InsetControls());
                Debug.Assert(chart.width>0 || ColumnOpen && column.Folds,"A field panel hid the minimap");
            }
            if (chart.width>0)
            {
                Draw(static h => h.Map());
                if (!play.Watching) Draw(static h => h.HudIncidentsOnMap());
                if (CornerMap) Draw(static h => h.CornerTools());
                if (landing is { Refusal:null } && !SupplyOpen) Draw(static h => h.LandingPreview(true,h.chart));
                else if (outlook!=null && !SupplyOpen) Draw(static h => h.FlightRisks(h.outlook,true,h.chart));
            }
            mapEnd=hits.Count;
            if (ExpandedMap)
            {
                if (Survey)
                {
                    cardStart=hits.Count;
                    if (!play.PickingPoint) Draw(static h => h.Selection());
                    cardEnd=hits.Count;
                    if (!play.Watching) Draw(static h => h.InsetControls());
                }
                else Draw(static h => h.Sidebar());
                Draw(static h => h.FieldBar());
                Draw(static h => h.Messages());
            }
            Draw(static h => h.BattleMoments());
            if (speedsOpen) Draw(static h => h.RateOptions());
            if (play.Watching)
            {
                if (hint!=null && play.Prefs.Hints.Enabled) Tooltip(hint);
                Draw(static h => h.VoteStrip(h.ObjectiveCenter,h.HeaderBottom));
                Draw(static h => h.Performance());
                return;
            }
            if (LayersOpen && (CornerMap || Survey)) Draw(static h => h.LayerOptions());
            Draw(static h => h.HudTemporary());
            if (landing==null && play.Prefs.Hints.Enabled && play.BoardTarget(hover,hint:true) is Group vehicle) hint=BoardHint(vehicle);
            var aid=landing==null ? play.AidTarget(hover) : null;
            // Where they wouldn't go by themselves he can still send them, but he sees it first.
            bool dear=Game.AidDanger(play.Selection,aid?.squad,aid?.member ?? -1);
            // What a right click would do where the pointer is, when that isn't just going there.
            if (landing==null && play.TryPointedOrder(out var order,out bool refused))
            {
                dear&=order==FieldGame.PointedOrder.Aid;
                var sign=new Rect(mouse.x+14,mouse.y+10,dear || refused ? 48 : 26,26);
                var tint=dear || refused ? enemyMark : paper;
                Plate(sign,smoke,dear || refused ? enemyMark : rim);
                Sign(order switch
                {
                    FieldGame.PointedOrder.Attack=>"target", FieldGame.PointedOrder.Supply=>"supply", FieldGame.PointedOrder.Help=>"hammer",
                    FieldGame.PointedOrder.Board=>"board", FieldGame.PointedOrder.Aid=>"care", FieldGame.PointedOrder.Enter=>"house", _=>"move"
                },new Vector2(sign.x+13,sign.center.y),Signs.Small,tint);
                if (dear || refused) Sign(dear ? "alarm" : "refuse",new Vector2(sign.xMax-13,sign.center.y),Signs.Small,enemyMark);
                reserved.Add(sign);
            }
            // Coach the actual final hit rectangles, including labels displaced on the map.
            Draw(static h => h.TrainingCard());
            if (ExpandedMap)
            {
                if ((landing ?? outlook) is { } flight) { hint=null; FlightCursor(flight); }
                else if (play.PickingPoint) Draw(static h => h.Placement());
                else if (play.Mode==Tool.ForceTarget) hint=TargetPreview();
                else if (play.Message!=null)
                {
                    float bottom=SupplyOpen ? MapSpace.yMax : Survey && card.width>0 ? card.y : h;
                    var at=new Vector2((w-Side)*.5f,bottom-22);
                    Tag(play.Message,at,paper,Letters.Head);
                    reserved.Add(TagBox(play.Message,at,Letters.Head,FieldArea));
                }
                if (hint!=null && play.Prefs.Hints.Enabled && HelpReady)
                {
                    if (!SupplyOpen && !play.PickingPoint && play.Message==null && !Survey)
                        KeyCaption(new Rect(10,h-32,w-Side-20,32),hint,hintKey,Letters.Body,muted);
                    else Tooltip(hint);
                }
                Draw(static h => h.VoteStrip(h.ObjectiveCenter,h.HeaderBottom));
                Draw(static h => h.Performance());
                return;
            }
            // A hotkey can put a window under a stationary cursor this frame.
            if (!pointerOnPanel && PanelAt(mouse)>=0) { pointerOnPanel=true; hint=null; }
            if (hint == null && play.HoveredStructure != null && !play.OverHud && !pointerOnPanel &&
                (play.Hovered == null || play.Hovered.Garrison == play.HoveredStructure.Id) && !OpeningTag(play.HoveredStructure))
                hint = StructureHint(play.HoveredStructure);
            if (hint == null && play.HoveredWork != null && !play.OverHud && !pointerOnPanel)
            {
                var work=play.HoveredWork;
                hint=WorkHint(work);
                if (hint==null && (!slots.TryGetValue(JobKey|work.Ticket,out var marker) || marker.Frame!=labelFrame || !marker.Drawn))
                    hint=Join(work.Name,"  ·  ",WorkLabel(work),"  ·  Delete cancels");
            }
            if (FieldHelp && hint==null && play.Mode==Tool.Select && !OrdersOpen && play.House==null && play.Prefs.Hints.Enabled && !pointerOnPanel && !play.Dragging && !play.Aiming &&
                play.Hovered is Group squad && (uint)play.HoveredMember<squad.Reports.Length)
                PersonHint(squad,play.HoveredMember);
            if (play.TrenchAttack!=null)
                hint="Right-click to attack trench";
            else if (play.ShowTrench)
            {
                hint=play.TrenchPlaces.Count==0 ? "No free positions within reach" :
                    !play.TrenchFits ? Join(Phrase("Only {0} of ",play.TrenchPlaces.Count),
                        Phrase("{0} places free  ·  Make the trench longer or send fewer soldiers",play.TrenchNeeded)) :
                    Phrase("Right-click to occupy trench  ·  {0} infantry",play.TrenchNeeded);
            }
            bool forecast=false;
            ForecastLayer(ref forecast);
            if (forecast)
            {
                hint=play.First?.Stats.AirLauncher==true ? "Bright ground: a low helicopter there can be hit" : "Shows only enemies somebody has reported";
                hintKey=null;
            }
            else if (landing==null && !pointerOnPanel && plannedAttack==null && play.TrenchAttack==null)
            {
                Draw(static h => h.PreviewFlights(h.FieldArea));
                Draw(static h => h.PreviewPlaces());
                if (outlook!=null && ProposingMove) Draw(static h => h.FlightCursor(h.outlook));
            }
            // The sight check of a held click takes the preview's place, not the time on the way.
            Draw(static h => h.WayTime());
            if (landing==null) Draw(static h => h.OpeningCue());
            if (!forecast && landing!=null)
            {
                FlightCursor(landing);
                if (play.Message!=null) Toast(play.Message);
            }
            else if (play.NextFlight!=FlightStep.None && outlook==null) Toast(play.NextFlight switch
            {
                FlightStep.PickUp => "Click the squad to fetch · Right-click cancels",
                FlightStep.SetDown => "Click where they get out · Right-click cancels",
                FlightStep.Circle => "Click what it circles · Right-click cancels",
                _ => "Click what it does next · Right-click cancels"
            });
            else if (play.Mode==Tool.AirStation) Toast(play.Invalid ?? AirPlacement);
            else if (play.Mode==Tool.ForceTarget) Toast(play.PriorityMessage && play.Message!=null ? play.Message : aimHint);
            else if (play.Mode==Tool.OuterStreets) Toast("Click a town to hold its outer streets");
            else if (play.Mode==Tool.Point) Toast("Click a place to show your friends");
            else if (play.Aiming) { Draw(static h => h.MoveArrow()); Draw(static h => h.WayBack()); }
            else if (house!=null)
            {
                Frame.Part((h:this,house,job,convert),static x => x.h.HouseOrders(x.house,x.job,x.convert));
                if (houseBox.Contains(mouse) && hint!=null && play.Prefs.Hints.Enabled)
                {
                    // Keep the row under the pointer and the people behind it visible.
                    float y=houseBox.yMax+34<h ? houseBox.yMax+17 : houseBox.y-17;
                    Tag(hint,new Vector2(houseBox.center.x,y),paper,Letters.Body,true);
                }
            }
            else if (!forecast && play.Mode != Tool.Select)
            {
                Draw(static h => h.Placement());
                if (hint!=null && play.Prefs.Hints.Enabled) Tooltip(hint);
            }
            else
            {
                // A message keeps its place. Help at the pointer or the control shows beside it.
                if (play.Message!=null && !play.PriorityMessage && play.DeliveryNotice is { } trip && Game.SupplyFor(trip.Truck)==trip &&
                    !OrdersOpen && Station==null) DeliveryReceipt(trip);
                else if (play.Message!=null) Toast(play.Message);
                if (hint != null && play.Prefs.Hints.Enabled && (pointerOnPanel || forecast || FieldHelp)) Tooltip(hint);
                else if (FieldHelp && play.Prefs.Hints.Enabled && !pointerOnPanel && play.ShowDropHint && ProposingMove)
                    Tooltip("Press: get off. Drag: where they go.");
                else if (play.Message!=null) { }
                else if (play.Paused && !OrdersOpen && !PauseInBar) Toast(Join(play.Lan.Active?"Paused for everyone":"Paused"," · ",PauseAction.label),key:PauseAction.key);
                else if (play.Lan.ReturningFriend is { } friend) Toast(FriendStatus(friend));
                else if (play.Lan.GuestBehind) Toast("A player is catching up");
                else if (play.Lan.HostQuiet) Toast("Waiting for the host");
            }
            Draw(static h => h.VoteStrip(h.ObjectiveCenter,h.objectiveBounds.yMax));
            Draw(static h => h.Performance());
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
            PanelPlate(r,smoke);
            Text(VoteQuestion,r.x+12,top+11,Letters.Body,white,Type.Heavy,max:178);
            Text(Join(TimeLabel.Seconds(lan.VoteSeconds)," left"),r.x+258,top+11,Letters.Body,white,align:Align.Right);
            string tally=Join(Number(lan.VoteYes)," yes   ·   ",Phrase("{0} to pass",lan.VoteNeeded));
            string detail=Join(lan.VoteProposer,"   ·   ",tally);
            Text(Length(detail,Letters.Body)<=246 ? detail : tally,r.x+12,top+28,Letters.Body,paper);
            if (lan.MyVote==0)
            {
                StationButton(new Rect(r.xMax-132,top+3,61,32),"Yes",Action.VoteYes,id,friendlyMark);
                StationButton(new Rect(r.xMax-66,top+3,61,32),"No",Action.VoteNo,id,white);
            }
            else Text(lan.MyVote>0 ? "Voted yes" : "Voted no",r.xMax-68,r.center.y,Letters.Body,
                lan.MyVote>0 ? friendlyMark : white,Type.Heavy,Align.Center);
        }

        void Performance()
        {
            if (!play.Prefs.Stats.Enabled || play.Performance==null) return;
            float right=w-(play.Modal?0:Side)-10;
            float width=Length(play.Performance,Letters.Small,Type.Book,.22f)+20;
            Block(right-width,h-30,width,24,ink);
            Code(play.Performance,right-10,h-18,friendlyMark,Letters.Small,Align.Right);
        }
    }
}
