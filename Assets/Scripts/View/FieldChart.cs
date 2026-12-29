using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldGame
    {
        // A drag from the district overview returns to field zoom on press.
        // Keep its map under the pointer until the gesture ends.
        internal bool DraggingMap => draggingMap;
    }

    public sealed partial class FieldHud
    {
        static readonly string[] columns={"A","B","C","D","E","F","G","H"};
        string GridName(Vector2 p) => Game.Map.Size.Grid(p);

        // What the open map shows, in metres: the whole of it, or the part looked at. It has the shape of the
        // view at every zoom and may reach past the border, where the same country goes on in the dark.
        Rect whole, district;
        internal float zoomWidth;
        Vector2 zoomAnchor;
        internal bool DistrictOpen => ExpandedMap && !SupplyOpen;
        internal bool ZoomedDistrict => DistrictOpen && district.width>0;
        float ChartShape => chart.height>0 ? chart.width/chart.height : 1.6f;
        float DistrictWidest => whole.width;
        // Beside the land, for the numbers of its grid.
        const float Margin=28;
        Rect ShownAround(Vector2 center,float width)
        {
            var size=new Vector2(width,width/ChartShape);
            return new Rect(center-size*.5f,size);
        }
        Rect WholeDistrict => new Rect(0,0,Game.Map.Width,Game.Map.Height);
        Rect DistrictWindow => ZoomedDistrict ? district : DistrictOpen ? whole : WholeDistrict;

        internal void FitDistrict()
        {
            district=default;
            zoomWidth=0;
        }

        // The land comes to the middle as the whole of it comes into view, so pulling back ends at the
        // same picture from everywhere, and a point under the pointer stays there on the way in.
        internal void SetDistrict(Vector2 center,float width)
        {
            width=Mathf.Min(width,whole.width);
            float near=Mathf.InverseLerp(whole.width,Street*2*ChartShape,width);
            var land=Game.Map.Size.Center;
            var middle=Vector2.Lerp(whole.center,land,near);
            var reach=(land+Vector2.one*FieldCamera.EdgeSlack)*near;
            // A drawer never moves the land, but the land can be pulled out from under it.
            float east=middle.x+reach.x;
            if (Side>0) east=Mathf.Max(east,Game.Map.Width-(chart.width*.5f-Side-Margin)*width/chart.width);
            center=new Vector2(Mathf.Clamp(center.x,middle.x-reach.x,east),
                Mathf.Clamp(center.y,middle.y-reach.y,middle.y+reach.y));
            district=width>=whole.width && center==whole.center ? default : ShownAround(center,width);
        }

        // Metres from top to bottom at the closest look.
        const float Street=150;
        internal void SteerDistrict(CameraInput input,float dt,Vector2 drag,bool press)
        {
            // Resolve a tap against the street visible on the last rendered frame.
            if (press || input.Grab) { zoomWidth=0; return; }
            if (chart.width<=0 || dt<=0) return;
            var window=DistrictWindow;
            if (drag!=Vector2.zero || input.Pan!=Vector2.zero)
            {
                zoomWidth=0;
                float speed=window.height*play.Rig.PanSpeed*(input.Fast?play.Rig.ShiftBoost:1);
                SetDistrict(window.center+input.Pan.normalized*(speed*dt)-drag*(window.width/(chart.width*Scale)),window.width);
                window=DistrictWindow;
            }
            if (input.Wheel!=0 || input.KeyZoom!=0)
            {
                float step=.25f*Mathf.Clamp(input.Wheel,-3,3)+2.4f*dt*input.KeyZoom;
                float width=zoomWidth>0 ? zoomWidth : window.width;
                zoomWidth=Mathf.Clamp(width*Mathf.Exp(-step*play.Rig.ZoomSpeed),Street*ChartShape,DistrictWidest);
                zoomAnchor=input.Wheel!=0 && !play.Prefs.Anchor.Enabled ? ToMap(input.WheelAt ?? input.Pointer) : window.center;
            }
            if (zoomWidth<=0) return;
            float next=play.MenuMotion ? Mathf.Lerp(window.width,zoomWidth,1-Mathf.Exp(-24*dt)) : zoomWidth;
            if (Mathf.Abs(next-zoomWidth)<.02f) next=zoomWidth;
            SetDistrict(zoomAnchor+(window.center-zoomAnchor)*(next/window.width),next);
            if (next==zoomWidth) zoomWidth=0;
        }

        Vector2 MapPoint(Vector2 p)
        {
            var window=DistrictWindow;
            return new Vector2(chart.x+(p.x-window.x)*chart.width/window.width,
                               chart.yMax-(p.y-window.y)*chart.height/window.height);
        }

        // Where the district lies on the screen, without the country around it.
        Rect LandPlate
        {
            get
            {
                var top=MapPoint(new Vector2(0,Game.Map.Height));
                return new Rect(top,MapPoint(new Vector2(Game.Map.Width,0))-top);
            }
        }

        string ChartTitle => play.SelectedPerson>=0?"LOCAL VIEW":Upper(Game.Map.Layout.Name);

        District? boundDistrict;
        static readonly (string slot,int sheet)[] previews={ ("_Other",3), ("_Third",8), ("_Fourth",12) };
        readonly District?[] previewDistricts=new District?[previews.Length];
        void Spread(string slot,District id,string sheet)
        {
            var picture=Resources.Load<Texture2D>(Vale.SurveyPath(id)+sheet);
            Debug.Assert(picture,"The map has no land to draw");
            printMaterial.SetTexture(slot,picture);
        }

        void BindDistrict(District id)
        {
            if (id==boundDistrict) return;
            Spread("_Land",id,"Land");
            Spread("_Beyond",id,"Beyond");
            boundDistrict=id;
            System.Array.Clear(previewDistricts,0,previewDistricts.Length);
        }

        // The HUD survives the old world. Let its shared horizon go in the same sweep as the terrain.
        internal void DetachSurvey()
        {
            if (boundDistrict==play.SelectedDistrict) return;
            printMaterial.SetTexture("_Land",null);
            printMaterial.SetTexture("_Beyond",null);
            boundDistrict=null;
        }

        // Going straight from camp to play skips the world sweep. Only Ink uses the menu maps.
        internal void ClosePreviews()
        {
            var active=printMaterial.GetTexture("_Land");
            foreach (var preview in previews) Drop(preview.slot);
            System.Array.Clear(previewDistricts,0,previewDistricts.Length);

            void Drop(string slot)
            {
                var picture=printMaterial.GetTexture(slot);
                printMaterial.SetTexture(slot,null);
                if (picture && picture!=active) Resources.UnloadAsset(picture);
            }
        }

        // Previews show the bare land without carrying who holds it from the match behind the menu.
        // All cards share a draw call. Ink needs a distinct sheet for each district in it.
        void PreviewSurvey(Rect box,Color32 tint,Vale layout,Rect? part=null)
        {
            var id=layout.Id;
            var window=part ?? new Rect(0,0,layout.Size.Width,layout.Size.Height);
            if (boundDistrict==null) BindDistrict(id);
            int sheet=6;
            if (id!=boundDistrict)
            {
                int index=System.Array.IndexOf<District?>(previewDistricts,id);
                if (index<0)
                {
                    index=System.Array.IndexOf<District?>(previewDistricts,null);
                    Spread(previews[index].slot,id,"Land");
                    previewDistricts[index]=id;
                }
                sheet=previews[index].sheet;
            }
            Paint(box,tint,Sheet(window,layout.Size,sheet));
        }

        // Ink uses the same land and control data for both maps, with a quieter corner view.
        void DistrictTerrain(Rect box,Rect window,bool corner=false)
        {
            BindDistrict(Game.Map.Layout.Id);
            Paint(box,white,Sheet(window,Game.Map.Layout.Size,corner?128:16));
        }

        // A part of a land, in metres, on the sheet that lies so many to the left.
        static Rect Sheet(Rect part,FieldSize land,int sheet)
        {
            var size=new Vector2(sheetWidth/(float)land.Width,SheetHeight/(float)land.Height);
            return new Rect(part.x*size.x-sheet*sheetWidth,SheetHeight-part.yMax*size.y,part.width*size.x,part.height*size.y);
        }

        internal Rect mapInset;
        Vector2 InspectionPoint => chart.Contains(mouse) && mouse.x<w-Side ? ToMap(play.Pointer) :
            ZoomedDistrict ? district.center : play.Rig.Focus;

        // Both locators use the full survey, even when the main map is cropped.
        Rect Locator(Rect inset,Rect window)
        {
            DistrictTerrain(inset,WholeDistrict);
            Paint(inset,Fade(ink,.26f));
            float scale=inset.width/Game.Map.Width;
            var area=new Rect(inset.x+window.x*scale,inset.yMax-window.yMax*scale,
                window.width*scale,window.height*scale);
            area.min=Vector2.Max(area.min,inset.min);
            area.max=Vector2.Min(area.max,inset.max);
            Paint(area,Fade(white,.15f));
            return area;
        }

        void DistrictLocator(Rect frame)
        {
            mapInset=frame;
            float width=frame.width;
            bool hot=Hitbox(mapInset,Action.MapInset,"Click to move the map here");
            var area=Locator(mapInset,district);
            float scale=width/Game.Map.Width;
            Vector2 Point(Vector2 p) => new(mapInset.x+p.x*scale,mapInset.yMax-p.y*scale);
            var towns=Game.Towns;
            for (int i=0;i<towns.Count;i++)
            {
                var town=towns[i];
                Dot(Point(town.Center),6,TownTint(town));
            }
            foreach (var g in play.Selection)
                if (OnMap(g))
                {
                    var p=Point(g.Position);
                    Dot(p,8,ink);
                    Dot(p,5,paper);
                }
            Border(Grow(area,1),ink,2);
            Border(area,white,Mathf.Max(1.6f,1/Scale));
            Border(Grow(mapInset,1),hot?paper:steel);
        }

        internal void CenterDistrict(Vector2 pointer)
        {
            if (!ZoomedDistrict || mapInset.width<=0) return;
            var p=Rect.PointToNormalized(mapInset,ToHud(pointer));
            zoomWidth=0;
            SetDistrict(new Vector2(p.x*Game.Map.Width,(1-p.y)*Game.Map.Height),district.width);
        }

        void ChartStroke(Vector2 a,Vector2 b,float width,Color32 tint)
        {
            if (SpanIn(chart,a,b,out var start,out var end)) Stroke(start,end,width,tint);
        }

        void ChartRing(Vector2 center,float radius,Color32 tint,bool dashed=false) =>
            SupportRing(chart,true,center,radius,tint,dashed);

        static readonly Color32 radioBlue=new(238,224,196,255);

        // The tower network carries orders. Stock telemetry uses a separate,
        // much longer fixed link and can also travel by runner.
        internal (Site mast,bool linked) NearestMast(Vector2 point)
        {
            Site nearest=null;
            float best=float.PositiveInfinity;
            foreach (var site in Game.Sites)
            {
                if (site.Lost || site.Plan.RadioReach==0) continue;
                float d=(site.Position-point).sqrMagnitude;
                if (d>=best) continue;
                best=d;
                nearest=site;
            }
            return (nearest,best<Skirmish.RadioReach*Skirmish.RadioReach);
        }

        bool InStockRange(Vector2 point) => NearestMast(point).linked;

        int VehicleRange(Group group,out bool active)
        {
            active=false;
            if (!group.Ready || group.ReportedAt<0) return 0;
            if (group.FieldStation) { active=true; return Game.Own.TruckReach; }
            int range=group.Stats.RelayRange;
            if (range==0) return 0;
            var vehicle=Game.Sections(Game.Viewer)[group.Id].Leader;
            active=vehicle.Mobile && !vehicle.Team.Safe && !vehicle.Team.Isolated &&
                (group.Stats!=Profile.FieldBus || vehicle.BusDeployed);
            return range;
        }

        bool CoveredByRadio(Vector2 point)
        {
            if (Game.RadioOverride(Game.Viewer,point) is bool linked) return linked;
            if (Game.Own.InRadioReach(point)) return true;
            foreach (var g in Units)
            {
                int range=VehicleRange(g,out bool active);
                if (active && (g.Position-point).sqrMagnitude<range*range) return true;
            }
            return false;
        }

        void RadioRings(bool map)
        {
            if (!RadioRange || play.Mode!=Tool.Select) return;
            var bounds=map?chart:new Rect(0,HeaderBottom,w-Side,h-HeaderBottom);
            void Ring(Vector2 point,int radius,bool active)
            {
                float limit=radius+play.Rig.Span*w/h*1.5f;
                if (!map && (point-play.Rig.Focus).sqrMagnitude>limit*limit) return;
                SupportRing(bounds,map,point,radius,radioBlue,!active);
                if (!active) return;
                for (int i=0;i<4;i++)
                {
                    Vector2 axis=i==0?Vector2.right:i==1?Vector2.up:i==2?Vector2.left:Vector2.down;
                    var anchor=point+axis*radius;
                    if (!Game.Map.Size.Inside(anchor)) continue;
                    var p=SupportScreen(anchor,map);
                    var tick=(p-SupportScreen(point,map)).normalized*(map?3:5);
                    if (SpanIn(bounds,p-tick,p+tick,out var a,out var b)) Trace(a,b,radioBlue,2);
                }
            }
            foreach (var site in Game.Sites)
            {
                if (site.Lost || site.Plan.RadioReach==0) continue;
                int reach=Game.Own.RadioReach(site);
                Ring(site.Position,reach>0?reach:site.Plan.RadioReach,reach>0);
            }
            foreach (var job in Game.WorksInProgress)
                if (job.Plan.RadioReach>0)
                    Ring(job.Start,job.Plan.RadioReach,false);
            foreach (var g in Units)
            {
                int reach=VehicleRange(g,out bool active);
                if (reach>0) Ring(g.Position,reach,active);
            }
        }

        // The site under the pointer, on the small map.
        void MapDraft()
        {
            if (play.OverHud) return;
            var p=MapPoint(play.BuildPoint);
            if (!chart.Contains(p)) return;
            Dot(p,13,ink);
            Dot(p,9,play.Invalid==null?friendlyMark:enemyMark);
        }

        // The open map is the whole view. Panels lie on top of it, so none of them moves the land.
        // It stands in the middle unless its tabs need the place, for a base may lie in that corner.
        // Seen whole, the land ends above the squad's plates with its letters under it. Their place counts
        // with nobody selected too, so choosing a squad doesn't move it either.
        void MeasureChart()
        {
            if (SupplyOpen) { MeasureSupply(); return; }
            chart=new Rect(0,0,w,h);
            var room=Rect.MinMaxRect(Margin,HeaderBottom+Margin,MapBar.x-Margin,(card.width>0?card.y:h-Edge)-Margin);
            float metre=Mathf.Min(room.width/Game.Map.Width,room.height/Game.Map.Height);
            var middle=new Vector2(Mathf.Min(w*.5f,room.xMax-Game.Map.Width*metre*.5f),room.center.y);
            var aside=(middle-chart.center)/metre;
            whole=ShownAround(Game.Map.Size.Center+new Vector2(-aside.x,aside.y),w/metre);
            if (district.width<=0 || Mathf.Abs(district.width-district.height*ChartShape)<.01f) return;
            // A window with a new shape keeps the metres from top to bottom.
            zoomWidth=0;
            SetDistrict(district.center,district.height*ChartShape);
        }

        // The squad's plates lie over the open map.
        bool PlatesShown => Survey && card.width>0 && !play.PickingPoint;

        // The border and its grid. At close range the letters wait at the edge of the view, above the plates.
        // Call it once the panels have reserved their places: whatever would lie under one is left out.
        void ChartGrid()
        {
            const int rows=6;
            var land=LandPlate;
            float dx=land.width/columns.Length, dy=land.height/rows, line=Mathf.Max(.8f,1/Scale), right=chart.xMax-Side;
            float foot=PlatesShown ? card.y : h-Edge;
            // The square of the selected unit is lit, or else the one under the pointer or in view.
            var reference=play.First is Group first && OnMap(first) ? MapPoint(first.Position) :
                chart.Contains(mouse) && mouse.x<right ? mouse : ZoomedDistrict ? chart.center : MapPoint(play.Rig.Focus);
            int column=Mathf.FloorToInt((reference.x-land.x)/dx), row=Mathf.FloorToInt((reference.y-land.y)/dy);

            Border(land,Fade(paper,.5f),line);
            for (int i=1;i<columns.Length;i++)
            {
                float x=land.x+i*dx-line*.75f;
                if (x<chart.x || x>chart.xMax) continue;
                Block(x,land.y,line*1.5f,8,paper);
                Block(x,land.yMax-8,line*1.5f,8,paper);
                for (int j=1;j<rows;j++)
                {
                    float y=land.y+j*dy;
                    if (y<chart.y || y>chart.yMax) continue;
                    Block(x-5,y-line,10+line*1.5f,2*line,Fade(ink,.4f));
                    Block(x-line*.25f,y-5,2*line,10,Fade(ink,.4f));
                    Block(x-4.5f,y-line*.5f,9+line*1.5f,line,Fade(paper,.85f));
                    Block(x+line*.25f,y-4.5f,line,9,Fade(paper,.85f));
                }
            }
            void Name(string name,Vector2 at,bool here)
            {
                var r=new Rect(at.x-8,at.y-8,16,16);
                if (!Clear(r)) return;
                reserved.Add(r);
                // Beside the land the country is dark already. On it the letter brings its own ground.
                if (land.Contains(at)) Dot(at,20,Fade(ink,.62f));
                Text(name,at.x,at.y,Letters.Small,here?white:paper,Type.Heavy,Align.Center);
            }
            for (int i=0;i<columns.Length;i++)
            {
                float from=Mathf.Max(land.x+i*dx,chart.x), to=Mathf.Min(land.x+(i+1)*dx,right);
                if (to-from>=30) Name(columns[i],new Vector2((from+to)*.5f,Mathf.Min(land.yMax+11,foot-11)),i==column);
            }
            for (int i=0;i<rows;i++)
            {
                float from=Mathf.Max(land.y+i*dy,chart.y), to=Mathf.Min(land.y+(i+1)*dy,foot);
                if (to-from<30) continue;
                Name(Number(i+1),new Vector2(Mathf.Max(land.x-14,chart.x+14),(from+to)*.5f),i==row);
                Name(Number(i+1),new Vector2(Mathf.Min(land.xMax+14,right-14),(from+to)*.5f),i==row);
            }
            compass=new Rect(20,h-138,196,58);
            for (int tries=0;tries<4 && !Clear(compass);tries++)
                foreach (var box in reserved)
                    if (box.Overlaps(compass)) compass.y=box.y-compass.height-6;
            reserved.Add(compass);
        }

        // North, the name of the land and a measured length, above whatever stands in the lower corner.
        Rect compass;
        void ChartCompass()
        {
            var r=compass;
            float line=Mathf.Max(.8f,1/Scale);
            // The dark country carries it. The closer the land comes, the more ground it brings along.
            float over=Mathf.InverseLerp(0,60,r.xMax-LandPlate.x);
            if (over>0) Paint(Grow(r,4),Fade(smoke,over));

            var center=new Vector2(r.x+24,r.y+34);
            var rim=Fade(paper,.55f);
            Dot(center,42,rim,true);
            Block(center.x-24.5f,center.y-line*.5f,7,line,rim);
            Block(center.x+17.5f,center.y-line*.5f,7,line,rim);
            Block(center.x-line*.5f,center.y+18,line,6,rim);
            // The arrow of the icon sheet, its far side in the shade.
            Sign("north",center,Signs.Large,white);
            Paint(new Rect(center.x,center.y-14,13,26),new Color32(103,94,78,255),new Rect(64,1024,64,128));
            Text("N",center.x,r.y+5,Letters.Small,paper,Type.Heavy,Align.Center);

            float left=r.x+62, scale=chart.width/DistrictWindow.width;
            Text(Upper(Game.Map.Layout.Name),left,r.y+22,Letters.Body,paper,Type.Heavy,spacing:2);
            int metres=100;
            foreach (int length in lengths) if (length*scale<=80) metres=length;
            float x=left+14, y=r.y+43, span=metres*scale;
            Text("0",left+4,y,Letters.Small,paper,Type.Heavy,Align.Center);
            Block(x,y-line*.75f,span,line*1.5f,paper);
            for (int i=0;i<=2;i++) Block(x+span*i*.5f-line*.75f,y-4,line*1.5f,8,paper);
            Text(Metres(metres),x+span+8,y,Letters.Small,paper,Type.Heavy);
        }
        static readonly int[] lengths={5,10,20,50,100,200};

        // Interleave site indices across rivals, skipping our own slot. In a duel the ID is the site index.
        int RivalCount => Game.Armies.Count-1;
        Force RivalAt(int slot) => Game.Armies[slot<MatchRules.IndexOf(Game.Viewer) ? slot : slot+1];
        // Map IDs include every other army. The enemy-base shortcut skips allies.
        internal int EnemySlot(int start)
        {
            int slot=start%RivalCount;
            while (Game.Relative(RivalAt(slot).Side)==1) slot=(slot+1)%RivalCount;
            return slot;
        }
        internal static int RivalSlot(int side,int viewer)
        {
            int slot=MatchRules.IndexOf(side);
            return slot<MatchRules.IndexOf(viewer) ? slot : slot-1;
        }
        // A completed obstacle is public terrain. The builder is private under fog.
        internal static bool KnownBuilder(int side,int viewer,bool revealed) =>
            side!=0 && (side==viewer || revealed);
        internal int EnemySiteId(Force enemy,int index) => index*RivalCount+RivalSlot(enemy.Side,Game.Viewer);
        internal Site EnemySite(int id) => RivalAt(id%RivalCount).Sites[id/RivalCount];

        string RivalSiteName(Site site,int index) => Game.Rules.TeamCount>2 && index!=0
            ? Join(Game.Rules.ArmyName(site.Side)," · ",site.Name) : site.Name;

        bool HeardContact(Vector2 p,in Sighting report,bool shown)
        {
            if (!report.ByEar || shown) return false;
            Dot(p,18,ink);
            Sign("waveform",p,Signs.Small,ContactTint(report,enemyMark,false));
            if ((p-mouse).sqrMagnitude<81) hint=Join(ContactName(report),LastSeen(report));
            return true;
        }

        void ChartContactHint(Vector2 p,int key)
        {
            if (Game.Rules.TeamCount<=2 || (p-mouse).sqrMagnitude>=36) return;
            int side=Game.ContactSide(key);
            if (side!=0) hint=Game.Rules.ArmyName(side);
        }

        Rect ChartInterior => Grow(chart,ExpandedMap?-8:-2);

        void StreetDetail()
        {
            if (hover.action!=Action.Map || !chart.Contains(mouse) || chart.width/DistrictWindow.width<=1.8f) return;
            var b=Game.Map.StructureAt(ToMap(play.Pointer),0);
            if (b==null || !ShowChartBuilding(b)) return;
            var last=MapPoint(b.Corner(3));
            for (int i=0;i<4;i++)
            {
                var next=MapPoint(b.Corner(i));
                if (SpanIn(chart,last,next,out var a,out var end)) Trace(a,end,white,2);
                last=next;
            }
            var step=MapPoint(b.Door);
            if (SpanIn(chart,MapPoint(b.Doorway),step,out var from,out var to)) Trace(from,to,white,2);
            if (Grow(chart,-5).Contains(step))
            {
                Dot(step,9,ink);
                Dot(step,5,white);
            }
            hint=Join(b.Name," · ",StructureStatus(b,Known(b)));
        }

        void Map()
        {
            Shader.SetGlobalFloat(controlMap,controlShown=Mathf.MoveTowards(controlShown,ExpandedMap && layer==MapLayer.Control?1:0,Time.unscaledDeltaTime*6));
            if (SupplyOpen)
            {
                SupplyChart();
                return;
            }
            // Register after fieldHits so the map wins over counters below it.
            Hitbox(chart,Action.Map);
            DistrictTerrain(chart,DistrictWindow,corner:!ExpandedMap);
            if (ZoomedDistrict) Draw(static h => h.StreetDetail());
            DistrictMarks();
            if (Survey && layer==MapLayer.Control) Draw(static h => h.ControlReading());
        }

        static readonly int controlMap=Shader.PropertyToID("_ControlMap");
        float controlShown;
    }
}
