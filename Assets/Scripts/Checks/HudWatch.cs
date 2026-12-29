#if !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    enum ReachSurface { Card, Legend, Field, Map, Tooltip }

    // What the player's checks read off the interface.
    internal static partial class HudWatch
    {
        internal static void ReadBattleReports(this FieldHud hud)
        {
            hud.ReadProduction();
            hud.ReadNetwork();
        }

        internal static int UnitShortcuts(this FieldHud hud) => hud.hits.Skip(hud.ExpandedMap?hud.mapEnd:hud.fieldHits)
            .Count(hit=>hit.action==Action.Group && hud.quickRoster.Contains(hit.rect.center));

        internal static bool FirstShortcutAtEdge(this FieldHud hud)
        {
            foreach (var hit in hud.hits)
                if (hit.action==Action.Group && hud.quickRoster.Contains(hit.rect.center) &&
                    Mathf.Approximately(hit.rect.x,FieldHud.Edge) && hit.rect.y>=hud.TimePlate.yMax) return true;
            return false;
        }

        internal static Vector2 TabUnderline(this FieldHud hud,int id)
        {
            foreach (var hit in hud.hits)
                if (hit.action==Action.Tab && hit.id==id)
                    return new Vector2(hit.rect.center.x,hud.h-hit.rect.yMax+1)*hud.Scale;
            throw new InvalidOperationException($"Missing order tab {id}");
        }

        internal static bool WarnsOfEmptyGun(this FieldHud hud,Group unit) =>
            hud.tracks[unit.Id].Trouble.text=="Out of ammo" && hud.SignalBadge(unit)=="ammo";

        internal static bool SingleDamageAlert(this FieldHud hud,Group unit,string caption)
        {
            int count=0;
            foreach (var row in hud.warnings)
            {
                if (row.item.Damage?.Unit!=unit.Id) continue;
                if (row.label!=caption || row.item.Position!=unit.Position) return false;
                ++count;
            }
            return count==1;
        }

        internal static float DrawerInset(this FieldHud hud) => (hud.w-hud.Drawer.x)/hud.w;

        // A map sign and its roster tile share an action, as do the stock
        // shortcuts and the orders they open. Exercise the intended surface.
        static Vector2 PanelPoint(this FieldHud hud,Rect area,Action action,int id=0)
        {
            int first=hud.ExpandedMap?hud.mapEnd:hud.fieldHits;
            for (int i=hud.hits.Count-1;i>=first;i--)
            {
                var hit=hud.hits[i];
                if (hit.action!=action || hit.id!=id || !area.Contains(hit.rect.center)) continue;
                var p=new Vector2(hit.rect.center.x,hud.h-hit.rect.center.y)*hud.Scale;
                if (hud.Hit(p,out _)!=(action,id)) throw new InvalidOperationException($"Covered {action} {id} at {p}");
                return p;
            }
            throw new InvalidOperationException($"No {action} {id} in {area}");
        }
        internal static bool ButtonHit(this FieldHud hud,Action action,int id,out Vector2 center)
        {
            center=hud.ControlCenter(action,id);
            return hud.Hit(center,out _)==(action,id);
        }

        internal static Vector2 UnitsButton(this FieldHud hud) => hud.PanelPoint(hud.unitsButton,Action.ToggleRoster);
        internal static Vector2 ShortcutPoint(this FieldHud hud,int id) => hud.PanelPoint(hud.quickRoster,Action.Group,id);
        internal static Vector2 RosterOverflow(this FieldHud hud) => hud.PanelPoint(hud.quickRoster,Action.ToggleRoster);
        internal static Vector2 RecruitButton(this FieldHud hud) => hud.PanelPoint(hud.TabRow,Action.Tab,2);
        internal static Vector2 SuppliesButton(this FieldHud hud) => hud.PanelPoint(hud.StoresPlate,Action.MapLayer,(int)MapLayer.Supply);
        internal static Vector2 LayerPoint(this FieldHud hud,Action action,int id=0) => hud.PanelPoint(hud.LayerBox,action,id);
        internal static bool AlertsClear(this FieldHud hud) => !hud.DistrictOpen || !hud.alertRail.Overlaps(hud.MapBar);

        // The alerts beside the open log lead to the same reports.
        internal static bool InLog(this FieldHud hud,int report)
        {
            for (int i=hud.fieldHits;hud.Dispatches && i<hud.hits.Count;i++)
                if (hud.hits[i].action==Action.VisitReport && hud.hits[i].id==report && hud.Drawer.Contains(hud.hits[i].rect.center)) return true;
            return false;
        }
        // The centre of the scoreboard belongs to the middle town.
        internal static Vector2 ScoreButton(this FieldHud hud) => hud.Game.Rules.Towns
            ? new Vector2(hud.ObjectiveCenter-hud.ScoreWidth*3/8,hud.h-FieldHud.Edge-FieldHud.ControlHeight/2)*hud.Scale
            : hud.ControlCenter(Action.ToggleScore);

        internal static void CheckOrderView(this FieldHud hud)
        {
            var view=hud.CommandView;
            var field=Rect.MinMaxRect(view.xMin*hud.w,(1-view.yMax)*hud.h,view.xMax*hud.w,(1-view.yMin)*hud.h);
            var right=new Vector2(hud.w-FieldHud.Edge/2,hud.orderBounds.center.y);
            if (!hud.OrdersOpen || hud.Inset!=0 || field.width<=0 || field.height<=0 || FieldHud.Grow(field,-1).Overlaps(hud.orderBounds) ||
                !hud.OnField(field.center) || hud.OnField(hud.orderBounds.center) || !hud.OnField(right))
                throw new InvalidOperationException($"Order page {hud.Tab} at {hud.orderBounds}, locate {field}, right edge {right}, inset {hud.Inset}");
        }

        // The available columns depend on the score, window and chosen HUD size.
        internal static bool FullShortcutRows(this FieldHud hud)
        {
            float dx=hud.ArmyPitch.x, dy=hud.ArmyPitch.y;
            int columns=Mathf.RoundToInt(hud.quickRoster.width/dx), rows=Mathf.RoundToInt(hud.quickRoster.height/dy);
            int capacity=columns*rows-hud.StripTail;
            bool overflow=hud.rosterUnits.Count>capacity;
            if (columns==0 || rows==0 || hud.UnitShortcuts()!=(overflow?capacity-1:hud.rosterUnits.Count)) return false;
            if (hud.ExpandedMap)
            {
                float gap=hud.quickRoster.x-hud.objectiveBounds.xMax;
                if (rows!=2 || !overflow || gap<FieldHud.Gap || columns<FieldHud.ArmyColumns && gap>=FieldHud.Gap+dx) return false;
            }
            else if (!hud.FirstShortcutAtEdge() || hud.quickRoster.xMax>hud.objectiveBounds.x) return false;
            for (int i=0;i<Mathf.Min(capacity,hud.rosterUnits.Count);i++)
            {
                float x=hud.quickRoster.x+(i%columns+.5f)*dx;
                float y=hud.quickRoster.y+(i/columns+.5f)*dy;
                var expected=overflow && i==capacity-1 ? (Action.ToggleRoster,0) : (Action.Group,hud.rosterUnits[i].Id);
                if (hud.Hit(new Vector2(x,hud.h-y)*hud.Scale,out _)!=expected) return false;
            }
            return true;
        }

        internal static int ChartQuads(this FieldHud hud) => hud.vertexCount/4;
        // A unit whose sign on the open map can be clicked.
        internal static bool OnChart(this FieldHud hud,Group g) => hud.hits.FindIndex(hud.fieldHits,hud.mapEnd-hud.fieldHits,hit=>hit.action==Action.Group && hit.id==g.Id)>=0;
        internal static string ChartHint(this FieldHud hud) => hud.hint;
        internal static bool ChartZooming(this FieldHud hud) => hud.zoomWidth>0;
        internal static Vector2 InsetSize(this FieldHud hud) => hud.mapInset.size*hud.Scale;
        // The speeds are folded behind the current one until the pointer lies on it.
        internal static Vector2 SpeedDial(this FieldHud hud) => new Vector2(hud.TimePlate.x+100,hud.h-hud.TimePlate.center.y)*hud.Scale;
        internal static Vector2 ChartPixel(this FieldHud hud,Vector2 world)
        {
            var center=hud.ControlCenter(Action.Map);
            var middle=hud.ToMap(center);
            return center+(world-middle)*16/(hud.ToMap(center+Vector2.one*16)-middle);
        }
        internal static void ShowDistrict(this FieldHud hud,Vector2 center,float width) => hud.SetDistrict(center,width);
        // The painted land as the last frame drew it, on its own.
        internal static (Mesh land,Material ink) DrawnLand(this FieldHud hud)
        {
            int k=0;
            while (k<hud.vertexCount && hud.coordinates[k].x>-8) k+=4;
            if (k==hud.vertexCount) throw new Exception("No land on screen");
            var land=new Mesh();
            land.SetVertices(hud.positions,k,4);
            land.SetColors(hud.tints,k,4);
            land.SetUVs(0,hud.coordinates,k,4);
            land.SetIndices(FieldHud.triangles,0,6,MeshTopology.Triangles,0);
            return (land,hud.printMaterial);
        }
        internal static bool HasContactMark(this FieldHud hud,int key) => hud.hits.Any(hit=>hit.action==Action.AirContact && hit.id==key);
        internal static bool CounterGround(this FieldHud hud,Vector2 screen) => hud.OnField(hud.ToHud(screen));
        internal static float AlertEnds(this FieldHud hud,int serial) => hud.timedAlerts[serial%hud.timedAlerts.Length].until;
        internal static bool ReportProtected(this FieldHud hud,Vector2 world) => !hud.Clear(new Rect(hud.SupportScreen(world,false),Vector2.one));
        internal static Vector2 StationCenter(this FieldHud hud) => new Vector2(hud.stationPanel.center.x,hud.h-hud.stationPanel.center.y)*hud.Scale;

        internal static bool ShowsPauseHighlights(this FieldHud hud,Action pointed)
        {
            bool Face(Action action,Color32 tint)
            {
                var box=hud.hits.First(hit=>hit.action==action).rect;
                var a=new Vector3(box.x*hud.Scale,-box.y*hud.Scale);
                var b=new Vector3(box.xMax*hud.Scale,-box.yMax*hud.Scale);
                for (int i=0;i<hud.vertexCount;i+=4)
                    if (hud.positions[i]==a && hud.positions[i+2]==b && hud.tints[i].Equals(tint)) return true;
                return false;
            }
            return Face(Action.Back,FieldHud.friendlyMark) && Face(pointed,FieldHud.raised);
        }

        // A film is sampled at 30 Hz. Count one excursion per sign, not a new
        // jump on every frame for which the same two positions are in range.
        sealed class PlateTrail
        {
            internal readonly (int frame,Vector2 offset,float width)[] Samples=new (int,Vector2,float)[31];
            internal bool Outside;
            internal int Size,Changes,LastResize=-30;
            internal Vector2 Ground;
        }
        static readonly Dictionary<(bool enemy,int id),PlateTrail> trails=new();
        static int plateFrame=-1,plateFrames,plateSamples,plateJumps,enemyJumps,peakPlates;
        static int ownInView,ownMissing,enemyInView,enemyMissing,liveMarks,crushed,priorityMarks,priorityMisses;
        static int steps,mostChanges,quickChanges,overlappingSigns;
        static float worstStep;
        static double plateMs;
        static float worstPlate;
        static string worstSign;
        internal static void PlateMotion(this FieldHud hud,int i,int count)
        {
            if (i<0) return;
            if (i<=plateFrame)
            {
                trails.Clear();
                plateFrames=plateSamples=plateJumps=enemyJumps=peakPlates=0;
                ownInView=ownMissing=enemyInView=enemyMissing=liveMarks=crushed=priorityMarks=priorityMisses=0;
                steps=mostChanges=quickChanges=overlappingSigns=0;
                worstStep=0;
                plateMs=worstPlate=0;
                worstSign=null;
            }
            if (plateFrames>0 && i!=plateFrame+1) throw new InvalidOperationException("Missing plate frame");
            plateFrame=i;
            ++plateFrames;
            plateMs+=Timings.Last(Timings.Part.Counters);
            int before=plateSamples;
            for (int id=0;id<hud.Units.Count;id++)
            {
                if (!hud.CounterTracked(id) || !hud.OnField(hud.tracks[id].Ground)) continue;
                ref var t=ref hud.tracks[id];
                bool visible=hud.CounterShown(id);
                ++ownInView;
                if (t.Picked || hud.Units[id].UnderFire || hud.Units[id].FireFrom!=0)
                {
                    ++priorityMarks;
                    if (!visible || t.Compact && !hud.SeenFromAbove) ++priorityMisses;
                }
                if (!visible)
                {
                    if (++ownMissing<=4) Debug.Log($"PLATES missing {hud.Units[id].Call} frame={i} ground={t.Ground} anchor={t.Anchor}");
                    continue;
                }
                ++liveMarks;
                // Seen from above neighbours of a kind share one sign. It is judged once.
                if (t.Lead!=id) continue;
                if ((t.Rect.center-t.Ground-t.Seat.Offset).sqrMagnitude>.01f)
                    throw new InvalidOperationException($"Drawn sign differs from its seat for {hud.Units[id].Call} at frame {i}");
                if (t.Picked)
                {
                    var plate=hud.CounterArea(hud.Units[id],t.Rect,true);
                    for (int k=0;k<hud.shownCount;k++)
                    {
                        int j=hud.shown[k];
                        if (j>=id || !hud.tracks[j].Picked || !hud.CounterShown(j)) continue;
                        var adjacent=hud.CounterArea(hud.Units[j],hud.tracks[j].Rect,true);
                        if (plate.Overlaps(adjacent) && ++overlappingSigns<=3)
                            Debug.Log($"PLATES overlap frame={i} {hud.Units[id].Call} {plate} and {hud.Units[j].Call} {adjacent}");
                    }
                }
                Visit(false,id,t.Rect,t.Ground,t.Compact);
            }
            for (int m=0;m<hud.drawnEnemies;m++)
            {
                ref var c=ref hud.enemies[m];
                // Count people for missing coverage, signs for the total.
                if (c.Visible>0)
                {
                    enemyInView+=c.Visible;
                    if (c.Plate.width==0)
                    {
                        if (enemyMissing<4) Debug.Log($"PLATES missing contact {c.First} frame={i} ground={c.Origin}");
                        enemyMissing+=c.Visible;
                    }
                    else ++liveMarks;
                }
                // The next Update may already have a new sighting. Pair the
                // drawn plate with the point that was projected for that draw.
                if (c.Plate.width>0) Visit(true,c.First,c.Plate,c.Origin,!c.InWindow);
            }
            if (hud.CrushedSign() is string squeezed && ++crushed<=4) Debug.Log($"PLATES crushed frame={i} {squeezed}");
            peakPlates=Mathf.Max(peakPlates,plateSamples-before);
            if (i==count-1)
            {
                if (plateSamples==0 || plateFrames<count-1) throw new InvalidOperationException("No complete plate film");
                Debug.Log($"PLATES frames={plateFrames} samples={plateSamples} peak={peakPlates} ownJumps={plateJumps} enemyJumps={enemyJumps} worst={worstPlate:F3} widths {worstSign} counters={plateMs/plateFrames:F4} ms");
                Debug.Log($"PLATES missingOwn={ownMissing}/{ownInView} missingEnemy={enemyMissing}/{enemyInView} reducedPriority={priorityMisses}/{priorityMarks} crushed={crushed}/{liveMarks}");
                Debug.Log($"PLATES fastSteps={steps} worstStep={worstStep:F2}px mostChanges={mostChanges} quickChanges={quickChanges} overlappingSigns={overlappingSigns}");
                if (ownMissing+enemyMissing+priorityMisses>0 || liveMarks==0 || crushed>0 ||
                    plateJumps+enemyJumps+steps+quickChanges+overlappingSigns>0 || mostChanges>2)
                    throw new InvalidOperationException("Visible signs failed the coverage or motion check");
            }

            void Visit(bool enemy,int id,Rect plate,Vector2 unit,bool compact)
            {
                ++plateSamples;
                if (!trails.TryGetValue((enemy,id),out var trail)) trails.Add((enemy,id),trail=new PlateTrail());
                var offset=plate.center-unit;
                var prior=trail.Samples[(i+30)%31];
                int size=compact ? 1 : 0;
                if (prior.width>0)
                {
                    if (prior.frame==i-1)
                    {
                        float moved=(offset-prior.offset).magnitude*hud.Scale;
                        worstStep=Mathf.Max(worstStep,moved);
                        if (moved>12 && ++steps<=5)
                            Debug.Log($"PLATES step {(enemy?"contact":hud.Units[id].Call)} {id} frame={i} shift={moved:F2} ground={trail.Ground}->{unit} centre={plate.center} was={prior.offset} now={offset}");
                    }
                    if (size!=trail.Size)
                    {
                        mostChanges=Mathf.Max(mostChanges,++trail.Changes);
                        if (i-trail.LastResize<30) ++quickChanges;
                        if (trail.Changes<=4) Debug.Log($"PLATES resize {id} frame={i} {trail.Size} to {size}");
                        trail.LastResize=i;
                    }
                }
                trail.Size=size;
                trail.Ground=unit;
                float peak=0;
                foreach (var sample in trail.Samples)
                {
                    if (sample.width<=0 || i-sample.frame>30) continue;
                    float width=Mathf.Max(sample.width,plate.width);
                    peak=Mathf.Max(peak,(offset-sample.offset).sqrMagnitude/(width*width));
                }
                if (peak>worstPlate*worstPlate)
                {
                    worstPlate=Mathf.Sqrt(peak);
                    worstSign=$"{(enemy?"contact":hud.Units[id].Call)} {id} at frame {i}";
                }
                if (peak>1 && !trail.Outside)
                {
                    if (enemy) ++enemyJumps; else ++plateJumps;
                    if (plateJumps+enemyJumps<=8)
                        Debug.Log($"PLATES jump frame={i} {(enemy?"contact":hud.Units[id].Call)} {id} ground={unit} offset={offset} width={plate.width} prior={trail.Samples[(i+1)%31].offset}");
                }
                trail.Outside=peak>1;
                trail.Samples[i%31]=(i,offset,plate.width);
            }
        }

        // Whatever the height and the crowd, every sign has the same size.
        internal static string CrushedSign(this FieldHud hud)
        {
            string Crushed(string who,Rect r) => (r.size-hud.SignSize).sqrMagnitude<.02f ? null : $"{who} is {r.width:F1}x{r.height:F1}, not {hud.SignSize}";
            string bad=null;
            for (int k=0;k<hud.shownCount;k++)
                if (hud.CounterShown(hud.shown[k])) bad??=Crushed(hud.Units[hud.shown[k]].Call,hud.tracks[hud.shown[k]].Rect);
            for (int m=0;m<hud.drawnEnemies;m++)
                if (hud.enemies[m] is { InWindow:false, Plate: { width:>0 } plate }) bad??=Crushed($"Contact {hud.enemies[m].First}",plate);
            return bad;
        }

        internal static void CheckCounterSeparation(this FieldHud hud)
        {
            if (hud.CrushedSign() is string crushed) throw new InvalidOperationException("Crushed sign: "+crushed);
            for (int a=0;a<hud.shownCount;a++)
            {
                int i=hud.shown[a];
                ref var p=ref hud.tracks[i];
                if (!p.PlateVisible) continue;
                // From above a line leads from the sign to a unit in a crowd.
                float reach=hud.SeenFromAbove ? 3*p.Rect.width : p.Rect.width;
                if ((p.Rect.center-p.Anchor).sqrMagnitude>reach*reach)
                    throw new InvalidOperationException($"Unit sign {i} left its anchor: middle {p.Rect.center}, unit {p.Anchor}, {p.Rect.width:F1} wide, {hud.shownCount} signs shown");
                for (int b=a+1;b<hud.shownCount;b++)
                {
                    int j=hud.shown[b];
                    if (hud.tracks[j].PlateVisible && p.Rect.Overlaps(hud.tracks[j].Rect))
                        throw new InvalidOperationException($"Unit signs overlap at {i} and {j}");
                }
            }
        }

        // Read a sign's figures back from the letters in the submitted mesh. A sign without any gives nothing.
        static string FiguresOn(this FieldHud hud,Rect sign)
        {
            string figures="";
            int width=hud.sheet.width, height=hud.sheet.height;
            for (int k=0;k<hud.vertexCount;k+=4)
            {
                var middle=(hud.positions[k]+hud.positions[k+2])*.5f/hud.Scale;
                if (!sign.Contains(new Vector2(middle.x,-middle.y))) continue;
                var cell=hud.coordinates[k];
                int offset=Mathf.RoundToInt(cell.x*width)+width*Mathf.RoundToInt((1-cell.y)*height);
                for (char figure='0';figure<='9';figure++)
                    if (hud.GlyphOffset((int)FieldHud.Type.Book,FieldHud.Index(figure))==offset) figures+=figure;
            }
            return figures;
        }

        // Inspect the submitted mesh. A squad's sign counts the men still with it, one for several counts the units, and a
        // damaged vehicle's has one hull bar.
        // Besides that number only receipts, casualty alerts and contact ages use text.
        internal static string CheckCounterMarks(this FieldHud hud)
        {
            static int Letters(string text) => text?.Count(c => c!=' ') ?? 0;
            int required=0,optional=0;
            foreach (var unit in hud.Units)
            {
                if (!hud.CounterShown(unit.Id) || hud.tracks[unit.Id].Lead!=unit.Id) continue;
                ref var t=ref hud.tracks[unit.Id];
                // Several of a kind on one sign: the face of one and how many they are.
                var g=hud.Units[t.Face];
                int together=hud.stacks[unit.Id];
                required+=Letters(hud.SignCount(g,together));
                string figures=hud.FiguresOn(t.Rect), due=together>1 ? together.ToString() : g.Stats.Human ? g.Present.ToString() : "";
                if (figures!=due) return $"{g.Call} shows '{figures}' for {due} ({together} units, {g.Present} men)";
                if (!g.Stats.Human)
                {
                    var bar=hud.HealthLine(t.Rect);
                    int cells=0;
                    float fill=0;
                    for (int k=0;k<hud.vertexCount;k+=4)
                    {
                        var a=hud.positions[k];
                        var b=hud.positions[k+2];
                        if (!Mathf.Approximately(a.y,-bar.y*hud.Scale) || !Mathf.Approximately(b.y,-bar.yMax*hud.Scale) ||
                            a.x<bar.x*hud.Scale-.01f || b.x>bar.xMax*hud.Scale+.01f || a.y!=hud.positions[k+1].y) continue;
                        fill=b.x-a.x;
                        ++cells;
                    }
                    float share=FieldHud.HullShare(g);
                    if (cells!=(share==1 ? 0 : share>0 ? 2 : 1) || share is >0 and <1 && Mathf.Abs(fill-bar.width*hud.Scale*share)>.01f)
                        return $"{g.Call} has {cells} hull quads and {fill} px of health for {g.Hull}/{g.Durability}";
                }
                if (t.Compact) continue;
                if (g.Wounded>0 && hud.Game.Ticks<t.HurtUntil) optional+=Letters(hud.CasualtyLabel(g));
            }
            for (int i=0;i<hud.drawnEnemies;i++)
            {
                ref var report=ref hud.enemies[i];
                if (report.Plate.width<=0 || report.InWindow) continue;
                required+=Letters(hud.ContactNumber(report,hud.play.Picture[report.First].Stats.Human));
                if (report.Clock.width>0) required+=Letters(hud.ReportStamp(hud.ReportAge(hud.play.Picture[report.First].At)));
            }
            return hud.counterGlyphs>=required && hud.counterGlyphs<=required+optional ? null :
                $"{hud.counterGlyphs} letters on {hud.Counted} distant counters, expected {required} for clocks and unknown contacts, up to {optional} for casualties";
        }

        internal static void CheckLabelClearance(this FieldHud hud)
        {
            if (hud.ReportStamp(60)!=FieldHud.Minutes(60) || hud.StampWidth(hud.ReportStamp(179))>6.5f*hud.Tall(FieldHud.Letters.Small))
                throw new InvalidOperationException("Radio or sighting age exceeds its backing");
            var drawn=hud.reserved.ToArray();
            foreach (int y in new[]{78,238})
            {
                hud.ClearReservations();
                for (int i=0;i<26;i++)
                {
                    var box=new Rect(i*80-2,y,12,12);
                    hud.reserved.Add(box);
                    if (hud.Clear(new Rect(box.x+11,y+11,12,12)) || !hud.Clear(new Rect(box.xMax,y,12,12)))
                        throw new InvalidOperationException("Label collision changed across a cell boundary");
                }
            }
            if (!hud.Clear(new Rect(78,78,12,12))) throw new InvalidOperationException("Stale reservation after switching maps");
            hud.ClearReservations();
            hud.reserved.AddRange(drawn);
        }

        // The page between two scenes: from 0, as it opens, to 1 at the new scene and 2 once nothing of it is left.
        internal static float Passage(this FieldHud hud) => hud.road!=null ? Mathf.Min(.99f,(Time.realtimeSinceStartup-hud.setOut)/hud.usual) : 2-hud.veil;

        internal static Camera CaptureOverlay(this FieldHud hud) => hud.isActiveAndEnabled && hud.canvas && hud.canvas.isActiveAndEnabled &&
            !hud.canvasRenderer.cull && hud.sheetMesh && hud.sheetMesh.vertexCount>0 ? hud.canvas.worldCamera : null;

        internal static void DrawCapture(this FieldHud hud,RenderTexture still)
        {
            var texture=hud.printMaterial.mainTexture;
            GL.PushMatrix();
            try
            {
                GL.LoadPixelMatrix(0,still.width,-still.height,0);
                // CanvasRenderer normally supplies the atlas.
                hud.printMaterial.mainTexture=hud.sheet;
                if (!hud.printMaterial.SetPass(0)) throw new InvalidOperationException("Cannot draw the HUD print sheet");
                Graphics.DrawMeshNow(hud.sheetMesh,Matrix4x4.identity);
            }
            finally
            {
                GL.PopMatrix();
                hud.printMaterial.mainTexture=texture;
            }
        }

        // The HUD is one mesh. Match the glyphs it actually submitted, using
        // Text to lay out the reference in the unused tail of the same buffers.
        internal static bool ShowsReach(this FieldHud hud,string text,ReachSurface surface) => surface==ReachSurface.Tooltip ? hud.hint?.Contains(text)==true :
            hud.Shows(text,surface,FieldHud.Type.Book) || hud.Shows(text,surface,FieldHud.Type.Heavy);

        static bool Shows(this FieldHud hud,string text,ReachSurface surface,FieldHud.Type face)
        {
            int drawn=hud.vertexCount,letters=hud.glyphs;
            hud.Text(text,0,0,FieldHud.Letters.Body,FieldHud.white,face);
            int length=hud.vertexCount-drawn;
            hud.vertexCount=drawn;
            hud.glyphs=letters;
            if (length==0 || drawn+length>=FieldHud.MaxVertices) return false;
            var area=surface switch
            {
                ReachSurface.Card => hud.card,
                ReachSurface.Legend => new Rect(hud.w-hud.Side,hud.DrawerTop,hud.Side,hud.h-hud.DrawerTop),
                ReachSurface.Map => hud.chart,
                _ => new Rect(0,0,hud.w-hud.Side,hud.h)
            };
            var expected=hud.coordinates.AsSpan(drawn,length);
            for (int i=0;i+length<=drawn;i+=4)
            {
                if (hud.coordinates[i]!=expected[0] || !hud.coordinates.AsSpan(i,length).SequenceEqual(expected)) continue;
                var a=hud.positions[i]/hud.Scale;
                var b=hud.positions[i+length-2]/hud.Scale;
                var label=Rect.MinMaxRect(a.x,-a.y,b.x,-b.y);
                if (surface==ReachSurface.Field && (label.Overlaps(hud.card) || label.Overlaps(hud.ticker) ||
                    label.Overlaps(hud.roster) || label.Overlaps(hud.fieldControls) || label.Overlaps(hud.alertRail) ||
                    label.Overlaps(hud.chart))) continue;
                if (area.Contains(label.min) && area.Contains(label.max)) return true;
            }
            return false;
        }
    }
}
#endif
