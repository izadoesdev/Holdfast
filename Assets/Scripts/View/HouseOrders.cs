using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // A fallen house has one floor left, whatever was looked at before it came down.
        internal int InspectedLevel(Structure house) =>
            house.HasUpstairs && (uint)house.Id<buildings.Count ? buildings[house.Id].ViewLevel : 0;

        internal void InspectLevel(Structure house,int level)
        {
            if (!house.HasUpstairs || (uint)house.Id>=buildings.Count) return;
            for (int i=0;i<house.Holders.Length;i++)
                if (house.Level(i)==level && house.Available(i))
                {
                    buildings[house.Id].FloorLock=level;
                    return;
                }
        }
    }

    public sealed partial class FieldHud
    {
        struct HouseReport
        {
            internal int? side;
            internal int held, moving, waiting, age;
            internal bool noted, split, folded, warning, selected;
            internal Rect sign;
            internal EntryReport entry;
            internal int? enemy;
        }

        HouseReport[] garrisons=new HouseReport[64];
        // The houses with something to tell in this picture. A city has thousands that have nothing.
        readonly List<int> notedHouses=new();
        // The buildings the city's survey doesn't have. Of its own houses the map lists those that have changed.
        readonly List<int> otherHouses=new();
        (Battlefield map,int count) housesRead;
        readonly List<Group> houseSquads=new();
        readonly Dictionary<(int house,int level),int> occupiedPosts=new(24);
        readonly Dictionary<int,string> postNames=new(16);

        // One roll call supplies the count, the cells and the identity on hover.
        // Holder references are simulation state. Only the geometry is public.
        void ReadGarrisons()
        {
            if (Buildings.Count>garrisons.Length)
                System.Array.Resize(ref garrisons,Mathf.NextPowerOfTwo(Buildings.Count));
            System.Array.Clear(garrisons,0,Buildings.Count);
            notedHouses.Clear();
            houseSquads.Clear();
            occupiedPosts.Clear();
            postNames.Clear();
            // Allies share reported occupants, never the selection or its orders.
            if (Game.OwnDesk.Ally is { } ally) ReadOccupants(ally.Units);
            ReadOccupants(Units);
            foreach (var c in play.Picture.Values)
            {
                int side=Game.ContactSide(c.Key);
                if (Game.Relative(side)==1) continue;
                int age=Game.Ticks-c.At;
                foreach (var b in Game.Map.ShotCandidates(c.Position,c.Position))
                {
                    ref var report=ref garrisons[b.Id];
                    if (!b.Holdable || report.enemy.HasValue && age>=report.age || !b.Contains(c.Position,.5f)) continue;
                    if (!FriendlyHouse(report)) report.side=side;
                    NoteHouse(b.Id);
                    report.age=age;
                    report.enemy=c.Key;
                }
            }
            if (housesRead!=(Game.Map,Buildings.Count))
            {
                housesRead=(Game.Map,Buildings.Count);
                otherHouses.Clear();
                foreach (var b in Buildings) if (b.City==null) otherHouses.Add(b.Id);
            }
            foreach (int id in otherHouses)
                if (Buildings[id] is var b && (b.BuiltBy!=0 || b.Fortification!=0 || b.Damaged)) NoteHouse(id);
            foreach (var b in Game.Map.Altered) if (b.Fortification!=0 || b.Damaged) NoteHouse(b.Id);
            foreach (int id in play.OpenRoofs) NoteHouse(id);
            if (play.HoveredStructure is { } hovered) NoteHouse(hovered.Id);
            // The lowest number claims its place first, in every picture.
            notedHouses.Sort();
            if ((play.House ?? play.HoveredStructure) is { } visited) Game.LookInto(visited);
        }

        void NoteHouse(int id)
        {
            if (garrisons[id].noted) return;
            garrisons[id].noted=true;
            notedHouses.Add(id);
        }

        void ReadOccupants(List<Group> groups)
        {
            foreach (var g in groups)
            {
                if (!OnMap(g)) continue;
                var entry=g.Entry;
                if (g.Ready && entry.Active && (uint)entry.Building<Buildings.Count && entry.At>=garrisons[entry.Building].entry.At)
                {
                    garrisons[entry.Building].entry=entry;
                    NoteHouse(entry.Building);
                }
                if (g.Garrison<0 && !entry.Active) continue;
                int counted=0;
                bool outside=false;
                foreach (ref readonly var p in g.Reports)
                {
                    if (p.OnField && p.Building!=g.Garrison) outside=true;
                    // Joined means the guard has arrived, not the number outside.
                    if (p.Entry.Active && !p.Entry.Holding && p.CanReport && (uint)p.Entry.Building<Buildings.Count)
                        ++garrisons[p.Entry.Building].waiting;
                    if (p.Building!=g.Garrison || (uint)p.Building>=Buildings.Count) continue;
                    var house=Buildings[p.Building];
                    ref var inside=ref garrisons[p.Building];
                    inside.side=g.Side;
                    NoteHouse(p.Building);
                    ++inside.held;
                    ++counted;
                    if (p.Post<0 || p.Post>=house.Holders.Length) { ++inside.moving; continue; }
                    var key=(p.Building,house.Level(p.Post));
                    occupiedPosts.TryGetValue(key,out int held);
                    occupiedPosts[key]=held+1;
                    if (house==play.House) postNames[p.Post]=PersonName(p);
                }
                Debug.Assert(g.Garrison<0 || counted==g.Held);
                if (counted==0) continue;
                houseSquads.Add(g);
                if (outside) garrisons[g.Garrison].split=true;
            }
        }

        bool Occupied(Structure b) => garrisons[b.Id].side.HasValue || garrisons[b.Id].entry.Active;

        bool HouseWarning(in Track track) => track.TakingFire || track.Incoming ||
            track.Trouble.sign!=null || Game.Ticks<track.HurtUntil;

        // Incoming fire is known only after the alert rail has been measured.
        void HouseSigns()
        {
            if (play.Rig.Span<FieldCamera.Opening || play.Aiming) return;
            for (int i=0;i<shownCount;i++)
            {
                int id=shown[i], house=Units[id].Garrison;
                if ((uint)house>=Buildings.Count) continue;
                garrisons[house].selected|=tracks[id].Picked;
                garrisons[house].warning|=HouseWarning(tracks[id]);
            }
            // Replace individual counters only once their shared sign has room.
            int keep=0;
            for (int i=0;i<shownCount;i++)
            {
                int id=shown[i];
                var g=Units[id];
                if ((uint)g.Garrison<Buildings.Count && g.Held>0)
                {
                    ref var report=ref garrisons[g.Garrison];
                    if (!report.folded && !report.split)
                    {
                        report.folded=HouseSign(Buildings[g.Garrison],report);
                        report.split=!report.folded;
                    }
                    if (report.folded)
                    {
                        tracks[id].Shown=false;
                        continue;
                    }
                }
                shown[keep++]=id;
            }
            shownCount=keep;
        }

        // What a click has to hit at a squad in the open.
        internal Vector2 OpenSign => SignSize+Vector2.one*6;
        internal bool HouseSignShown(Structure b) => garrisons[b.Id].folded;

        bool HouseSign(Structure b,HouseReport report)
        {
            if (b==play.House || b.Service!=null || report.entry.Active || !ShowChartBuilding(b) ||
                !Roof(b,out var roof)) return false;
            // Stay above the cutaway even when pointing at the sign lifts the roof.
            for (int i=0;i<4;i++)
            {
                Place(b.Corner(i).World(b.Foundation+b.Height),out var corner);
                roof.y=Mathf.Min(roof.y,corner.y);
            }
            string count=Number(report.held);
            var size=SignSize;
            var mark=FitMapGrid(roof-Vector2.up*size.y*.7f,size.x,size.y,SignBounds,size.x);
            if (!Clear(mark)) return false;
            garrisons[b.Id].sign=mark;
            // As easy to hit as the sign of a squad in the open.
            var reach=new Vector2(Mathf.Max(mark.width,OpenSign.x),OpenSign.y);
            bool hot=LabelHit(SignAt(mark.center,reach),Action.Structure,b.Id);
            Badge(mark,"house",count,white,report.warning?enemyMark:report.selected?rimLit:rim,hot);
            if (hot || play.HoveredStructure==b || play.Hovered?.Garrison==b.Id)
                HouseRoll(b,mark);
            reserved.Add(Grow(mark,3));
            return true;
        }

        // A box over a house takes the men in it, whether the wall hides them or not.
        internal bool CoversInside(Group g,Rect screen)
        {
            if ((uint)g.Garrison>=Buildings.Count) return false;
            var from=ToHud(screen.min);
            var to=ToHud(screen.max);
            var box=Rect.MinMaxRect(from.x,to.y,to.x,from.y);
            var house=Buildings[g.Garrison];
            if (garrisons[house.Id].folded && garrisons[house.Id].sign.Overlaps(box)) return true;
            if (Place(house.Center.World(house.Foundation),out var foot) && Place(house.Center.World(house.Foundation+house.Height),out var top) &&
                SpanIn(box,foot,top,out _,out _)) return true;
            for (int m=0;m<g.Reports.Length;m++)
                if (g.Reports[m].Building==house.Id && Place(play.View.Member(g,m),out var man) && box.Contains(man)) return true;
            return false;
        }

        readonly List<(Group group,string name,string posts)> houseRows=new();
        Rect rollBox; // Empty while no house is pointed at. Nothing else is drawn over it.
        void HouseRoll(Structure b,Rect mark)
        {
            houseRows.Clear();
            const Letters size=Letters.Body;
            float step=Mathf.Max(32,ReportStep+8);
            float width=Length(b.Name,size,Type.Heavy)+Cell(Signs.Small)+30;
            int total=0;
            foreach (var g in houseSquads)
            {
                if (g.Garrison!=b.Id) continue;
                total+=g.Held;
                string name=g.Side==Game.Viewer ? g.Call : Join(Game.Rules.ArmyName(g.Side)," · ",g.Call);
                string posts=null;
                int moving=g.Held;
                foreach (var floor in b.Floors)
                {
                    int n=0;
                    foreach (ref readonly var p in g.Reports)
                        if (p.Building==b.Id && (uint)p.Post<b.Holders.Length && b.Level(p.Post)==floor.Level) ++n;
                    if (n==0) continue;
                    moving-=n;
                    posts=Join(posts,posts==null?null:" · ",FloorName(b,floor.Level),Phrase(" {0}",n));
                }
                if (moving>0) posts=Join(posts,posts==null?null:" · ",Phrase("Moving {0}",moving));
                Debug.Assert(moving>=0 && posts!=null,"House row lost its reported occupants");
                houseRows.Add((g,name,posts));
                width=Mathf.Max(width,Length(name,size,Type.Heavy)+Length(posts,size)+36);
            }
            Debug.Assert(total==Known(b).held,"House badge and squad list disagree");
            var box=RollBounds(mark,width,(houseRows.Count+1)*step);
            if (box.width==0) { hint=StructureHint(b); return; }
            rollBox=box;
            reserved.Add(Grow(box,3));
            PanelPlate(box,smoke,false);
            var row=new Rect(box.x,box.y,width,step);
            bool opens=LabelHit(row,Action.HousePlan,b.Id);
            if (opens) Paint(row,fieldHover);
            Text(b.Name,row.x+10,row.center.y,size,white,Type.Heavy);
            Sign("layers",new Vector2(row.xMax-10-Cell(Signs.Small)*.5f,row.center.y),Signs.Small,opens ? white : muted);
            foreach (var (g,name,posts) in houseRows)
            {
                row.y+=step;
                // IDs are local to each army. An allied row inspects the house.
                bool own=g.Side==Game.Viewer;
                if (own ? LabelHit(row,Action.Unit,g.Id) : LabelHit(row,Action.Structure,b.Id)) Paint(row,fieldHover);
                var tint=!own?paper:HouseWarning(tracks[g.Id])?white:tracks[g.Id].Picked?white:friendlyMark;
                Text(name,row.x+10,row.center.y,size,tint,Type.Heavy);
                Text(posts,row.xMax-10,row.center.y,size,paper,align:Align.Right);
            }
        }

        // Keep a shared edge so the pointer can reach every row without losing the roll.
        Rect RollBounds(Rect mark,float width,float height)
        {
            var frame=SignBounds;
            float x=Mathf.Clamp(mark.center.x-width/2,frame.x,frame.xMax-width);
            var box=new Rect(x,mark.y-height,width,height);
            if (Fits(box)) return box;
            box.position=new Vector2(mark.xMax,Mathf.Clamp(mark.yMax-height,frame.y,frame.yMax-height));
            if (Fits(box)) return box;
            box.x=mark.x-width;
            if (Fits(box)) return box;
            box.position=new Vector2(x,mark.yMax);
            if (Fits(box)) return box;
            // A neighbouring roof can block the centre but leave one end clear.
            for (int i=0;i<2;i++)
            {
                box.x=i==0?mark.x:mark.xMax-width;
                if (Fits(box)) return box;
                box.y=mark.y-height;
                if (Fits(box)) return box;
                box.y=mark.yMax;
            }
            return default;

            bool Fits(Rect r) => frame.Contains(r.min) && r.xMax<=frame.xMax && r.yMax<=frame.yMax && Clear(r);
        }

        // Which way the men in a house of ours can fire, from the very window each one stands at.
        void HouseAims()
        {
            if (play.HoveredStructure is not { } b || b==play.House || Known(b).held==0 || !FriendlyHouse(Known(b))) return;
            const float Reach=6;
            foreach (var g in houseSquads)
                foreach (ref readonly var p in g.Reports)
                {
                    if (p.Building!=b.Id || !b.HasPort(p.Post) || !p.CanReport) continue;
                    var from=b.Port(p.Post);
                    var way=b.Facing(p.Post).normalized;
                    float y=Game.Map.Natural(b.Center)+b.Floor+b.Storey(p.Post)+1.2f;
                    if (!Project(from.World(y),out var a) || !Project((from+way*Reach).World(y),out var end)) continue;
                    var head=(end-a).normalized*7;
                    var side=Vector2.Perpendicular(head)*.6f;
                    Stroke(a,end,4,ink);
                    Stroke(a,end,2,friendlyMark);
                    Stroke(end,end-head+side,2,friendlyMark);
                    Stroke(end,end-head-side,2,friendlyMark);
                    Dot(a,8,ink);
                    Dot(a,6,friendlyMark);
                }
        }

        // The close label and the distant counter now share one track.
        internal bool UnitLabel(int id,out Vector2 attach,out int hops,out bool gliding)
        {
            attach=default;
            hops=0;
            gliding=false;
            if (!CounterShown(id)) return false;
            ref var t=ref tracks[id];
            attach=Nearest(t.Rect,t.Ground)*Scale;
            hops=t.Seat.Hops;
            gliding=CounterGliding(id);
            return true;
        }

        bool Roof(Structure b,out Vector2 top) =>
            Project(b.Center.World(Game.Map.Natural(b.Center)+b.Height),out top);

        // With fog on, only roll calls and sightings establish occupancy.
        HouseReport Known(Structure b) => garrisons[b.Id];
        bool FriendlyHouse(HouseReport report) => Game.Relative(report.side.GetValueOrDefault())==1;

        // Null means no report. A report without an identified army still warns of an enemy.
        Color32 BuildingTint(Structure b,int? side)
        {
            if (side==null) return Game.Relative(b.BuiltBy)==1 ? friendlyMark : muted;
            if (Game.Relative(side.Value)==1) return friendlyMark;
            return OpponentTint(side.Value,Game.Viewer,enemyMark);
        }

        readonly Dictionary<int,((int?,int,int,int,int,int) key,string text)> structureLines=new();
        string StructureStatus(Structure b,HouseReport known)
        {
            if (known.entry.Active) return known.entry.Status;
            // A blank on the radio map is not evidence of an empty building.
            // Keep the age of the actual observation, even on the first second.
            int seconds=known.age/20;
            int remaining=b.Collapsed ? 0 : b.Stage>0 ? Mathf.Max(1,Mathf.RoundToInt(b.Integrity*100)) : -1;
            var key=(known.side,known.held,b.Capacity,b.Fortification,remaining,seconds);
            if (structureLines.TryGetValue(b.Id,out var line) && line.key==key) return line.text;
            string army=RivalCount>1 && known.side.GetValueOrDefault()!=0 ? Game.Rules.ArmyName(known.side.Value) : "Enemy";
            bool friendly=FriendlyHouse(known);
            string state=friendly ? known.held>b.Capacity ? $"Leaving the damaged rooms · Room for {b.Capacity}" : $"{known.held} of {b.Capacity} inside" :
                known.side.HasValue ? seconds==0 ? $"{army} seen <1 s ago" : $"{army} seen {TimeLabel.Seconds(seconds)} ago" : $"Nobody has looked inside · Room for {b.Capacity}";
            if (friendly && known.side!=Game.Viewer) state=$"{army} · {state}";
            string text;
            if (b.Collapsed)
            {
                Debug.Assert(b.Holdable && b.Capacity>0,"An unusable ruin has a garrison label");
                text=friendly ? $"Rubble · {state}" : $"Rubble · Cover for {b.Capacity}";
                if (known.side.HasValue && !friendly) text+=" · "+state;
            }
            else
            {
                string works=b.Fortification==Structure.Fortified ? " · bunker" : b.Fortification==1 ? " · sandbags" : "";
                text=state+works+(remaining>0 ? $" · {remaining}% left" : "");
            }
            structureLines[b.Id]=(key,text);
            return text;
        }

        // Anchor the balance to the opening even when the roof is off screen.
        // Keep the people underneath visible and leave their hit tests alone.
        void DoorMeter(Structure b,EntryReport entry,Rect bounds,float alpha,float below=0)
        {
            if (!Project(b.Doorway.World(Game.Map.Natural(b.Center)+b.Floor+b.DoorHeight),out var p)) return;
            var bar=new Rect(p.x-27,Mathf.Max(p.y-12,below+1),54,10);
            if (!bounds.Contains(bar.min) || !bounds.Contains(bar.max) || !Clear(bar)) return;
            reserved.Add(bar);
            Paint(bar,Fade(ink,alpha));
            Block(p.x-24,bar.y+3,23,4,Fade(enemyMark,alpha));
            Block(p.x+1,bar.y+3,23,4,Fade(friendlyMark,alpha));
            float x=p.x+.23f*entry.Progress;
            Block(x-2,bar.y,4,10,Fade(ink,alpha));
            Block(x-1,bar.y+1,2,8,Fade(entry.Joined?white:friendlyMark,alpha));
            if (bar.Contains(mouse)) hint=StructureHint(b);
        }

        // A compact chart mark for the distant view: holder colour, people
        // inside, one pip per level of fortification and a bar for damage.
        void Badge(Vector2 p,Structure b)
        {
            var known=Known(b);
            var side=known.side;
            var entry=known.entry;
            int held=known.held;
            var tint=entry.Active ? white : BuildingTint(b,side);
            float width=side==null && !entry.Active?22:36;
            var r=new Rect(p.x-width*.5f,p.y-10,width,19);
            if (!Clear(r)) { Dot(p,8,ink); Dot(p,5,tint); return; }
            reserved.Add(r);
            bool over=LabelHit(r,Action.Structure,b.Id);
            if (over) hint=StructureHint(b);
            Paint(r,over?raised:Fade(ink,side==null ? .72f : 1));
            Block(r.x,r.y,2,r.height,tint);
            Sign("house",new Vector2(r.x+11,r.y+9),Signs.Small,tint);
            if (entry.Active || side.HasValue) Code(entry.Active || held==0?"!":Number(held),r.x+27,r.y+9,white,Letters.Small,Align.Center);
            if (entry.Active && entry.Progress!=0)
                Block(r.x+2,r.y,(r.width-2)*Mathf.Abs(entry.Progress)*.01f,2,entry.Progress>0?friendlyMark:enemyMark);
            for (int i=0;i<b.Fortification;i++) Block(r.x+4+i*7,r.yMax-4,5,2,white);
            if (b.Damaged) Block(r.x+2,r.yMax-1,(r.width-2)*b.Integrity,1,enemyMark);
        }

        // Only count places reported by friendly squads. An unseen building can be occupied.
        internal (int free,int outside)? ReportedRoom(Structure b)
        {
            var known=Known(b);
            if (known.entry.Active || !FriendlyHouse(known)) return null;
            int incoming=0;
            foreach (var g in play.Selection)
                if (g.Stats.Human && Game.CanDirect(g))
                    incoming+=Mathf.Max(0,g.Present-(g.Garrison==b.Id ? g.Held : 0));
            int free=Mathf.Max(0,b.Capacity-known.held);
            if (incoming>free && play.Selection.Count>1 && b.CanAdapt)
            {
                play.GarrisonOrders(b,out int outside);
                return (free,outside);
            }
            return (free,Mathf.Max(0,incoming-free));
        }

        // Houses this near the pointer show that the squad can go in: across a street and the front of the house beyond it.
        const float HouseReach=12;
        readonly List<(Structure house,int free)> openings=new();
        // The way there of whoever would be sent: into the house under the pointer, or to the ground ordered.
        Skirmish.WayIn wayIn;
        // The pointer has to rest in a cell of the map of danger before a way there is looked for, so that a sweep across the
        // field starts no search. Held down, the place is fixed.
        Vector2Int restCell;
        float restSince;

        Vector2? OrderedSlot()
        {
            var g=play.First;
            if (g==null || ExpandedMap ||
                // A click that would attack shows the attack, not a move.
                !(play.Aiming ? play.Live : ProposingMove && play.HoveredStructure==null && play.TrenchAttack==null && plannedAttack==null) ||
                g.Stats.Helicopter || g.Riding!=null || !OnMap(g) || !Game.CanOrder(g) || play.MoveSlot is not Vector2 slot) return null;
            if (play.Aiming) return slot;
            var cell=KnownFire.Cell(slot);
            if (cell!=restCell) (restCell,restSince)=(cell,FilmTime.Now);
            return FilmTime.Now-restSince<HelpDelay ? null : slot;
        }

        void GroundWay()
        {
            var slot=OrderedSlot();
            wayIn=Game.Entering(slot==null ? null : play.First,null,slot ?? default);
        }

        // Reported free places. Whoever is selected and already inside needs no invitation, and an enemy in there is the attack's business.
        int PlacesFor(Structure b)
        {
            var known=Known(b);
            if (!ShowChartBuilding(b) || b.Service!=null && !b.CrewWork || known.entry.Active || known.side.HasValue && !FriendlyHouse(known)) return 0;
            foreach (var g in play.Selection) if (g.Garrison==b.Id) return 0;
            return Mathf.Max(0,b.Capacity-known.held);
        }

        void ReadOpenings()
        {
            openings.Clear();
            var house=play.HoveredStructure;
            bool sign=hover.action is Action.Structure or Action.HousePlan;
            if (ExpandedMap || play.Watching || !play.Live || play.Mode!=Tool.Select || play.House!=null || !play.HasInfantry || play.Aiming ||
                play.Dragging || play.Rig.Grabbing || play.Rig.Span>AboveUnits || play.OverHud && !sign || play.Hovered!=null && house==null)
            {
                GroundWay();
                return;
            }
            if (house!=null && PlacesFor(house) is var room and >0) openings.Add((house,room)); else house=null;
            var reach=Vector2.one*HouseReach;
            if (!sign)
                foreach (var b in Game.Map.ShotCandidates(play.WorldMouse-reach,play.WorldMouse+reach))
                    if (b!=house && b.Contains(play.WorldMouse,HouseReach) && PlacesFor(b) is var free and >0) openings.Add((b,free));
            // Of several squads the one that comes last.
            Group walker=null;
            if (house!=null)
                foreach (var order in play.GarrisonOrders(house,out _))
                    if (order.House==house && (walker==null ||
                        (order.Unit.Position-house.Door).sqrMagnitude>(walker.Position-house.Door).sqrMagnitude)) walker=order.Unit;
            if (walker==null) GroundWay();
            else wayIn=Game.Entering(walker,house);
        }

        // The edge of the roof and the door in soft light, and the way there with the pieces under fire in red. It lies under every sign and panel.
        void HouseLights()
        {
            ReadOpenings();
            foreach (var (b,_) in openings)
            {
                bool over=b==play.HoveredStructure;
                float ground=b.Foundation, light=over ? 1 : .45f, edge=RoofEdge(b);
                // With the roof lifted off, the light runs along the walls that are left.
                if (play.OpenRoofs.Contains(b.Id)) edge=Mathf.Min(edge,b.Deck(play.View.InspectedLevel(b))+Structure.Upstairs);
                System.Span<Vector2> roof=stackalloc Vector2[4];
                bool seen=true;
                for (int i=0;i<4;i++) seen&=Place(b.Corner(i).World(ground+edge),out roof[i]);
                if (!seen) continue;
                Stroke(roof,7,Fade(paper,.16f*light),true);
                Stroke(roof,1.6f,Fade(paper,.85f*light),true);
                if (b.Collapsed || b.LinkedEntrance || !b.CanAdapt) continue;
                var outward=(b.Door-b.Doorway).normalized;
                var side=Vector2.Perpendicular(outward)*b.DoorHalfWidth;
                var sill=b.ToWorld(b.Entry)+outward*.05f;
                float floor=ground+b.Floor;
                if (!Place((sill-side).World(floor),out var a) || !Place((sill+side).World(floor),out var c) ||
                    !Place((sill+side).World(floor+b.DoorHeight),out var d) || !Place((sill-side).World(floor+b.DoorHeight),out var e)) continue;
                // A door on the far side shows through the house as a mere outline.
                if (Vector2.Dot(play.Rig.Lens.transform.position.Ground()-sill,outward)>0) Quad(a,c,d,e,Fade(paper,.5f*light),default);
                System.Span<Vector2> door=stackalloc Vector2[4] { a,c,d,e };
                Stroke(door,1.2f,Fade(paper,.7f*light),true);
            }
            // On open ground a pointer that only passes shows nothing but a way under fire.
            if (wayIn is not { Seconds:>=0 } || wayIn.House==null && !play.Aiming && wayIn.UnderFire.Count==0) return;
            var road=wayIn.Road;
            for (int i=1;i<road.Count;i++) ClippedLine(FieldArea,MoveScreen(road[i-1]),MoveScreen(road[i]),Fade(paper,.8f),1.6f);
            foreach (var (from,to) in wayIn.UnderFire) ClippedLine(FieldArea,MoveScreen(from),MoveScreen(to),enemyMark,3);
        }

        // How long the way to the ground ordered takes, at its end.
        void WayTime()
        {
            if (wayIn is not { Seconds:>=0, House:null } way || !play.Aiming && way.UnderFire.Count==0) return;
            var at=MoveScreen(way.To);
            if (OnField(at))
                Tag(TimeLabel.Seconds(Mathf.RoundToInt(way.Seconds)),at+Vector2.up*24,way.UnderFire.Count>0 ? enemyMark : paper,Letters.Body,true);
        }

        // Where the wall ends, over the ground beside it.
        static float RoofEdge(Structure b) => b.Collapsed ? b.Floor+.3f :
            b.City!=null ? b.Floor+(b.RoofRemains ? b.RoofLevel+HousePlan.Parapet : b.RoofLevel-b.Pitch) :
            b.HasTerrace || !b.CanAdapt ? b.Height : b.Eaves;

        // What somebody wants to know who is about to send a squad in.
        string OpeningStatus(int free)
        {
            string room=Phrase("{0} free",free);
            if (wayIn is not { Seconds:>=0, House:not null }) return room;
            string time=TimeLabel.Seconds(Mathf.RoundToInt(wayIn.Seconds));
            return wayIn.UnderFire.Count>0 ? Join(room," · ",time," · Way under fire") : Join(room," · ",time);
        }

        // From higher up a house has no label. Then this stands at the pointer, at once and without the wait of a hint.
        bool OpeningTag(Structure b)
        {
            if (openings.Count==0 || openings[0].house!=b ||
                slots.TryGetValue(StructureKey|b.Id,out var label) && label.Frame==labelFrame && label.Drawn) return false;
            string text=OpeningStatus(openings[0].free);
            bool shot=wayIn?.UnderFire.Count>0;
            if (!shot && play.Prefs.Hints.Enabled) text=Join(text," · ",StructureHint(b));
            Tag(text,mouse+(mouse.y<107 ? 38 : -32)*Vector2.up,shot ? enemyMark : paper,Letters.Body,true);
            return true;
        }

        string StructureHint(Structure b)
        {
            if (play.Watching) return b.Name;
            // The line at the foot of the picture says what a click does with the order in the hand.
            if (play.Arrival!=null) return null;
            if (play.HoveredWork?.Building==b) return "Delete cancels work";
            if (play.House==b) return b.HasUpstairs?Join(Shortcut(Action.HouseLevel)," changes floor"):"Esc closes orders";
            if (plannedAttack?.House==b) return "Right-click to attack";
            var known=Known(b);
            if (play.NextInside(b,play.PointedInside) is { } next)
                return Join("Click to select ",next.Call,play.SquadsInside>1 ? " · Double-click: everyone inside" :
                    play.HasInfantry && play.First!=next ? " · Right-click to hold" : null);
            if (FriendlyHouse(known) && b.HasUpstairs) return "Click to look at the floors";
            if (play.HasInfantry) return known.side.HasValue && !FriendlyHouse(known) ?
                "Right-click to enter":"Right-click to hold";
            if (play.First is { Stats: { Helicopter:true } })
                return play.Selection.Exists(g=>Game.WillCarry(g,later:false)) ? "Right-click to let the soldiers out here" : "Right-click to fly there";
            return play.First==null?"Click for orders":"Right-click to move to door";
        }

        Rect houseBox;
        internal bool OnHouse(Vector2 screen) => houseBox.Contains(ToHud(screen));

        internal string CareInfo(Site site) => site.Capture>0 ? "Nobody is treated while it is under attack" :
            Join(Phrase("Treats the wounded within {0} m, out of fire. ",Game.Own.CareReach(site)),
                 "Click it to request medics.");

        (float top,float bottom) PanelClearance(float x,float width,float gap)
        {
            float top=HeaderBottom, bottom=h-gap;
            foreach (var panel in fieldPanels)
            {
                if (x>=panel.xMax+gap || x+width+gap<=panel.x) continue;
                if (panel.yMax>=FootTop || panel==orderBounds)
                    bottom=Mathf.Min(bottom,panel.y-gap);
                else top=Mathf.Max(top,panel.yMax+gap);
            }
            return (top,bottom);
        }

        readonly List<(int level,int count)> floors=new(10);

        void ReadFloors(Structure b)
        {
            floors.Clear();
            for (int i=0;i<b.Holders.Length;i++)
            {
                int level=b.Level(i);
                bool available=b.SafePost(i);
                if (!available && !occupiedPosts.ContainsKey((b.Id,level))) continue;
                int row=0;
                while (row<floors.Count && floors[row].level>level) ++row;
                if (row==floors.Count || floors[row].level!=level) floors.Insert(row,(level,0));
                if (available) floors[row]=(level,floors[row].count+1);
            }
        }

        string FloorName(Structure b,int level)
        {
            if (level==0) return "Ground";
            for (int i=0;i<b.Holders.Length;i++)
                if (b.Level(i)==level && b.IsRoof(i)) return "Roof";
            return Phrase("Floor {0}",level+1);
        }


        float FloorPitch => Mathf.Max(28,ReportStep+Gap);
        float HouseHeader(Structure b)
        {
            var report=Known(b);
            return planHeight+40+floors.Count*FloorPitch+(report.moving>0?14:0)+(report.entry.Active?34:0)+(report.enemy.HasValue?32:0);
        }

        string FloorHint(Structure b,int level,int held,int count)
        {
            string text=Join(FloorName(b,level)," · ",Pair(held,count)," places taken");
            if (!FriendlyHouse(Known(b))) return Join(FloorName(b,level),Phrase(" · {0} places",count)," · Nobody knows who is inside");
            foreach (var g in Units)
            {
                if (!OnMap(g) || g.Garrison!=b.Id) continue;
                foreach (ref readonly var p in g.Reports)
                    if (p.Building==b.Id && (uint)p.Post<b.Holders.Length && b.Level(p.Post)==level)
                        text=Join(text,"  ·  ",PersonName(p));
            }
            return text;
        }

        // Snap the camera's right axis in the plan's own handedness. The cutaway,
        // the stairs and each reported position all turn together.
        void DrawFloor(Structure b,int level,Rect box)
        {
            var plans=b.Floors;
            if ((uint)level>=plans.Length) return;
            var plan=plans[level];
            var axis=b.OnPlan(b.Center+play.Rig.Right);
            var right=Mathf.Abs(axis.x)>=Mathf.Abs(axis.y) ? new Vector2(Mathf.Sign(axis.x),0) : new Vector2(0,Mathf.Sign(axis.y));
            var up=Vector2.Perpendicular(right);
            Vector2 Turn(Vector2 p) => new Vector2(Vector2.Dot(p,right),-Vector2.Dot(p,up));
            Vector2 Size(Vector2 size) => right.x==0 ? new Vector2(size.y,size.x) : size;
            var half=Size(Vector2.Max(b.Half,Vector2.one));
            float scale=Mathf.Min((box.width-24)/(2*half.x),(box.height-22)/(2*half.y));
            if (scale<=0) return;
            var origin=box.center;
            Vector2 Here(Vector2 v) => origin+Turn(v)*scale;
            Rect Shape(Rect r)
            {
                var size=Vector2.Max(Size(r.size)*scale,Vector2.one*2);
                return new Rect(Here(r.center)-size*.5f,size);
            }
            Paint(box,ink);
            var outline=new Rect(origin-half*scale,half*(2*scale));
            Paint(outline,slate);
            if (plan.Walls.Count==0) Border(outline,paper,2);
            foreach (var wall in plan.Walls) Paint(Shape(wall),paper);
            foreach (var open in plan.Doors) Paint(Grow(Shape(open),1),slate);
            foreach (var window in plan.Windows)
            {
                var sash=Shape(window);
                Paint(Grow(sash,1),ink);
                Paint(sash,muted);
            }
            var door=Here(new Vector2(b.OnPlan(b.Doorway).x,-b.Half.y));
            var outward=Turn(Vector2.down);
            Stroke(door,door+outward*9,2,paper);
            Dot(door,11,ink);
            Dot(door,7,Known(b).entry.Active?white:paper);
            foreach (var flight in plan.Stairs)
            {
                var step=Shape(flight.Steps);
                Paint(step,ink);
                bool along=step.width>step.height;
                for (int i=1;i<7;i++)
                    if (along) Block(step.x+i*step.width/7,step.y,1,step.height,muted);
                    else Block(step.x,step.y+i*step.height/7,step.width,1,muted);
                var a=Here(flight.Foot);
                var end=Here(flight.Head);
                var arrow=Vector2.ClampMagnitude(end-a,5);
                var side=Vector2.Perpendicular(arrow)*.65f;
                Stroke(a,end,1.5f,paper);
                Stroke(end,end-arrow+side,1.5f,paper);
                Stroke(end,end-arrow-side,1.5f,paper);
            }
            var report=Known(b);
            foreach (var spot in plan.Spots)
            {
                bool ours=postNames.TryGetValue(spot.Post,out var name);
                if (!ours && !b.SafePost(spot.Post)) continue;
                var p=Here(spot.At);
                if (ours)
                {
                    var face=Turn(spot.Facing).normalized;
                    Stroke(p,p+face*11,2,friendlyMark);
                    Dot(p,14,ink);
                    Dot(p,10,friendlyMark);
                    if ((p-mouse).sqrMagnitude<=81) hint=name;
                }
                else Dot(p,8,muted,true);
            }
            if (report.enemy is int key && play.Picture.TryGetValue(key,out var enemy) &&
                (uint)enemy.Post<b.Holders.Length && b.Level(enemy.Post)==level)
                Sign("hostile",Here(b.OnPlan(b.Post(enemy.Post))),Signs.Small,enemyMark);
        }

        void FloorPanel(Structure b,Rect box)
        {
            var report=Known(b);
            int view=play.View.InspectedLevel(b);
            float x=box.x+12,y=box.y+34;
            bool heldByFriends=FriendlyHouse(report);
            float posts=x+Mathf.Max(86,10+Length("Ground",Letters.Body,Type.Heavy)+Gap);
            float space=x+256-posts;
            if (floors.Count>1) Text(Shortcut(Action.HouseLevel),box.xMax-55,box.y+18,Letters.Body,muted,Type.Book);
            if (planHeight>0)
            {
                DrawFloor(b,view,new Rect(x,y,266,planHeight-8));
                y+=planHeight;
            }
            for (int i=0;i<floors.Count;i++)
            {
                var (level,count)=floors[i];
                occupiedPosts.TryGetValue((b.Id,level),out int held);
                var row=new Rect(x,y,266,FloorPitch-2);
                bool chosen=view==level;
                bool hot=Hitbox(row,floors.Count>1?Action.HouseLevel:Action.Block,null,level);
                if (hot) hint=FloorHint(b,level,held,count);
                if (chosen || hot) Paint(row,hot?fieldHover:raised);
                if (chosen) Block(x,y,3,row.height,friendlyMark);
                string name=FloorName(b,level);
                Debug.Assert(x+10+Length(name,Letters.Body,Type.Heavy)<=posts,"Floor name overlaps its places");
                Text(name,x+10,row.center.y,Letters.Body,chosen?white:muted,Type.Heavy);
                bool unseen=chosen && !heldByFriends && !report.enemy.HasValue;
                int slots=Mathf.Max(held,count);
                if (unseen)
                    Text("Unseen",row.xMax-10,row.center.y,Letters.Body,muted,align:Align.Right);
                float pitch=Mathf.Min(17,space/Mathf.Max(1,slots));
                for (int j=0;!unseen && j<slots;j++)
                {
                    var cell=new Rect(posts+j*pitch,row.center.y-6,pitch-3,12);
                    if (j<held) Paint(cell,j<count?friendlyMark:white);
                    else if (heldByFriends) Border(cell,muted,1.5f);
                    else Block(cell.x,cell.center.y-1,cell.width,2,muted);
                }
                y+=FloorPitch;
                if (report.moving==0 || i!=Mathf.Max(0,floors.Count-2)) continue;
                var stairs=new Rect(x,y,266,14);
                Block(x+6,y+6,254,1,fieldRule);
                float step=Mathf.Min(14,space/report.moving);
                for (int j=0;j<report.moving;j++) Block(posts+j*step,y+2,step-2,9,white);
                if (Hitbox(stairs,Action.Block)) hint=Phrase("{0} moving inside",report.moving);
                y+=14;
            }
            if (report.entry.Active)
            {
                var door=report.entry;
                var color=door.Holding?enemyMark:friendlyMark;
                var row=new Rect(x,y,266,32);
                Sign("door",new Vector2(x+12,y+14),Signs.Middle,color);
                float pitch=Mathf.Min(10,60f/Mathf.Max(1,report.waiting));
                float room=230-report.waiting*pitch;
                Text(Length(door.Status,Letters.Body,Type.Heavy)<=room ? door.Status : door.Brief,x+30,y+14,Letters.Body,color,Type.Heavy,max:room);
                for (int j=0;j<report.waiting;j++) Block(row.xMax-6-(j+1)*pitch,y+9,pitch-2,11,friendlyMark);
                if (Hitbox(row,Action.Block)) hint=Join(door.Status,report.waiting>0?Phrase(" · {0} lined up",report.waiting):null);
                Block(x,y+27,266,3,fieldRule);
                Block(x,y+27,266*Mathf.Abs(door.Progress)*.01f,3,door.Progress>=0?friendlyMark:enemyMark);
                y+=34;
            }
            if (report.enemy is int key && play.Picture.TryGetValue(key,out var c))
            {
                int side=Game.ContactSide(c.Key);
                var tint=OpponentTint(side,Game.Viewer,enemyMark);
                if (side!=0) UnitSign(c.Stats,new Vector2(x+21,y+14),Signs.Large,tint);
                else Text("?",x+21,y+14,Letters.Body,tint,Type.Heavy,Align.Center);
                bool current=play.View.InSight.Contains(c.Key);
                string age=current?"in sight":report.age<20?"seen <1 s ago":Join("seen ",TimeLabel.Seconds(ReportAge(c.At))," ago");
                string where=(uint)c.Post<b.Holders.Length?FloorName(b,b.Level(c.Post)):"Enemy";
                if (!current && Length(Join(where," · ",age),Letters.Body,Type.Heavy)>214)
                    age=report.age<20?"<1 s":TimeLabel.Seconds(ReportAge(c.At));
                Text(Join(where," · ",age),x+48,y+14,Letters.Body,tint,Type.Heavy,max:214);
            }
        }

        float planHeight;

        AssaultPlan activeAttack,plannedAttack;

        void ReadAttack()
        {
            activeAttack=play.SelectedAssault;
            plannedAttack=null;
            stormNote=null;
            if (play.DrawingAttack && play.TownPlans.Count>0)
            {
                plannedAttack=play.TownPlans[0];
                return;
            }
            if (play.TrenchAttack is { } trench && !ExpandedMap)
            {
                if (activeAttack?.Target.Center!=trench.Target.Center) plannedAttack=trench;
                return;
            }
            if (play.Mode!=Tool.Select || ExpandedMap || play.Dragging || play.Aiming || play.Rig.Grabbing ||
                play.House==null && play.OverHud) return;
            var house=play.House ?? play.HoveredStructure;
            if (house!=null && activeAttack?.House!=house && play.PreviewAssault(house) is { } plan)
            {
                plannedAttack=plan;
                stormSquads.Clear();
                stormSquads.Add(plan.Runners);
                stormNote=Game.ForecastStorm(stormSquads,house,roof:false,plan.Supports).Text;
            }
        }

        static bool InTrench(AssaultPlan plan)
        {
            if (plan.Step!=AssaultStep.Running) return false;
            foreach (ref readonly var report in plan.Runners.Reports)
                if (report.At>=0 && report.OnField && plan.Target.Contains(report.Position,0)) return true;
            return false;
        }

        string AttackState(AssaultPlan plan,bool compact=false)
        {
            if (plan.House is { } house && Known(house).entry is { Active:true, Holding:false } entry)
                return compact ? entry.Brief : entry.Status;
            if (plan.After>=0) return "Waiting to advance";
            return plan.Step switch
            {
                AssaultStep.Forming=>compact?"Start line":"On the way to the start",
                AssaultStep.Firing=>compact?"Covering":"Covering fire",
                AssaultStep.Smoke=>compact?"Smoke":"Laying smoke",
                AssaultStep.Closing=>"Closing in",
                AssaultStep.Grenades=>"Grenades",
                AssaultStep.Running when plan.House==null=>InTrench(plan)
                    ? compact?"Clearing":"Clearing the trench" : compact?"Entering":"Into the trench",
                AssaultStep.Running=>"To the door",
                _=>compact?"Start line":"Lining up to attack"
            };
        }

        void AttackProgress(Rect row)
        {
            var plan=activeAttack;
            string stopping=Upper("Stop");
            var stop=new Rect(row.xMax-Length(stopping,Letters.Small)-2*Gap,row.y,Length(stopping,Letters.Small)+2*Gap,row.height);
            bool hot=Hitbox(stop,Action.StopAssault,"Stop the squad and everyone covering it",plan.Runners.Id);
            CommandState(stop,hot,false);
            Text(stopping,stop.center.x,stop.center.y,Letters.Small,hot?white:plain,align:Align.Center);
            string name=plan.Runners.Call, step=AttackState(plan);
            float x=row.x+Gap, after=x+Length(name,Letters.Body)+Gap, room=stop.x-after;
            if (Length(step,Letters.Body)>room) step=AttackState(plan,compact:true);
            Text(name,x,row.center.y,Letters.Body,white);
            Text(step,after,row.center.y,Letters.Body,plain,max:room);
        }

        // This is the plan that would be ordered, or the one already in progress.
        // Only the geometry of the entrance is public. Do not inspect defenders.
        (string text,Vector2 at)? AttackOverlay()
        {
            if (play.TownPlans.Count>0)
            {
                for (int i=0;i<play.TownPlans.Count;i++) DrawAttack(play.TownPlans[i],i+1);
                foreach (var place in play.TownReserve)
                {
                    var at=SupportScreen(place.Point,false);
                    if (!OnField(at)) continue;
                    Dot(at,12,ink,true);
                    Dot(at,10,place.Refusal==null ? friendlyMark : enemyMark,true);
                    Tag(Join(place.Unit.Call," · ",place.Refusal ?? "Reserve"),at+Vector2.up*20,paper,Letters.Body);
                }
                return null;
            }
            var plan=plannedAttack ?? activeAttack;
            if (plan==null || plan.House?.Collapsed==true || play.Rig.Span>150 || play.Aiming ||
                play.House!=null && play.House!=plan.House) return null;
            return DrawAttack(plan,0);
        }

        (string text,Vector2 at)? DrawAttack(AssaultPlan plan,int wave)
        {
            (string,Vector2)? entrance=null;
            var bounds=FieldArea;
            var door=SupportScreen(plan.Entry,false);
            var start=SupportScreen(plan.StepOff,false);
            bool entering=plan.House!=null ? Known(plan.House).entry.Active : InTrench(plan);
            if (plan.House!=null && OnField(door))
            {
                var places=plan.House.DoorPlaces(Game.Map);
                float diameter=Mathf.Clamp(.58f*h/play.Rig.Span,5,13);
                // Anchor outside the entire line, even as men arrive or fall.
                var outward=(door-SupportScreen(plan.House.Center,false)).normalized;
                float reach=0;
                for (int i=0;i<places.Count;i++)
                {
                    var at=SupportScreen(places[i].at,false);
                    reach=Mathf.Max(reach,Vector2.Dot(at-door,outward));
                    if (i>=plan.Runners.Present || !OnField(at)) continue;
                    Dot(at,diameter+2,ink,true);
                    Dot(at,diameter,paper,true);
                }
                string text=entering?AttackState(plan):"Line up here";
                var box=TagBox(text,door,Letters.Body,bounds);
                float half=(Mathf.Abs(outward.x)*box.width+Mathf.Abs(outward.y)*box.height)*.5f;
                var anchor=door+outward*(reach+half+diameter*.5f+8);
                box=TagBox(text,anchor,Letters.Body,bounds);
                if (bounds.Contains(box.min) && bounds.Contains(box.max) &&
                    Vector2.Dot(box.center-door,outward)>reach+half+diameter*.5f && Clear(box,panelsOnly:true))
                {
                    entrance=(text,anchor);
                    reserved.Add(box);
                }
            }
            if (!entering)
            {
                var half=Vector2.Perpendicular(plan.Toward)*4;
                var left=SupportScreen(plan.StepOff-half,false);
                var right=SupportScreen(plan.StepOff+half,false);
                if (SpanIn(bounds,left,right,out var a,out var b)) Trace(a,b,friendlyMark,3);
                if (SpanIn(bounds,start,door,out var from,out var to))
                {
                    var dir=(to-from).normalized;
                    Trace(from,to,paper,1.8f);
                    if (OnField(door) && (to-from).sqrMagnitude>28*28) ArrowHead(door,dir,paper,11);
                }
                if (plan.House==null && plan.Step!=AssaultStep.Running)
                {
                    var halt=SupportScreen(plan.Halt,false);
                    if (OnField(halt))
                    {
                        Dot(halt,16,ink,true);
                        Dot(halt,14,paper,true);
                        Label(halt,"Grenades",paper);
                    }
                }
                Label(start,Join(wave==0 ? "Start line · " : Join(Number(wave)," · "),plan.Runners.Call),friendlyMark);
                if (plan.Smoke is Vector2 smoke)
                {
                    SupportRing(bounds,false,smoke,SmokeCloud.MaxRadius,paper,true);
                    Label(SupportScreen(smoke,false),play.DrawingAttack ? Join("Smoke · ",plan.Runners.Call) : "Smoke",paper);
                }
            }
            if (plan.House==null) Label(door,entering?"Clearing the trench":"Into the trench",paper);
            var second=Game.Second(plan);
            foreach (var support in plan.Supports)
            {
                var at=SupportScreen(support.At,false);
                if (!OnField(at)) continue;
                Dot(at,17,ink,true);
                Dot(at,15,friendlyMark,true);
                Label(at,Join(support.Unit.Call,support.Unit==second ? " · Goes in after them" :
                    support.Stays?" · Fire from here":" · Support"),friendlyMark);
            }
            return entrance;

            void Label(Vector2 at,string text,Color32 paint)
            {
                if (!OnField(at)) return;
                for (int i=0;i<4;i++)
                {
                    var p=at+(i<2?new Vector2(0,i==0?-28:28):
                        new Vector2((Length(text,Letters.Body,Type.Heavy)*.5f+28)*(i==2?1:-1),0));
                    var box=TagBox(text,p,Letters.Body,bounds);
                    if (!bounds.Contains(box.min) || !bounds.Contains(box.max) || !Clear(Grow(box,3))) continue;
                    Tag(text,p,paint,Letters.Body);
                    reserved.Add(box);
                    return;
                }
            }
        }

        bool EnteringUnderFire(Structure b)
        {
            var r=Known(b);
            return plannedAttack?.House==b || activeAttack?.House==b ||
                r.side.HasValue && !FriendlyHouse(r) || r.entry.Active && !r.entry.Holding;
        }

        readonly List<Group> stormSquads=new();
        string stormNote,stormAction,stormRunner;
        float stormExtra;
        float HouseLine => Mathf.Max(19,Tall(Letters.Body)+2);
        float HouseRow => 9+2*HouseLine;
        float HouseStep => HouseRow+6;
        float ConversionPitch => 2*HouseLine+8;
        int conversionColumns=2;

        Rect MeasureHouse(bool convert)
        {
            const float width=290, gap=10;
            var cursor=ToHud(play.HousePointer);
            var b=play.House;
            ReadFloors(b);
            planHeight=0;
            bool fighting=EnteringUnderFire(b);
            if (fighting && activeAttack?.House!=b && plannedAttack==null && play.HeldSelection(b)==0)
            {
                stormSquads.Clear();
                foreach (var g in play.Selection)
                    if (g.Stats.Human && Game.CanDirect(g)) stormSquads.Add(g);
                if (stormSquads.Count>0) stormNote=Game.ForecastStorm(stormSquads,b,roof:false).Text;
            }
            stormRunner=plannedAttack?.House==b ? plannedAttack.Runners.Call : null;
            if (stormRunner!=null)
            {
                stormAction=Join("Attack · ",stormRunner);
                if (Length(stormAction,Letters.Body,Type.Heavy)<=246) stormRunner=null;
                else stormAction="Attack";
            }
            stormExtra=stormNote==null ? 0 : WrappedCopy(stormRunner,246)+WrappedCopy(stormNote,246)-HouseLine;
            float buttons=HouseHeader(b)+HouseRow+16;
            // A name too long for half the card gives every conversion its whole width.
            int conversions=0;
            conversionColumns=2;
            foreach (var plan in Blueprint.Catalog)
            {
                if (!plan.Adaptable) continue;
                ++conversions;
                if (Length(plan.Name,Letters.Body,Type.Heavy)>116) conversionColumns=1;
            }
            float converting=(conversions+conversionColumns-1)/conversionColumns*ConversionPitch+2;
            buttons+=fighting ? stormExtra : HouseStep+(convert?converting:0)+(HouseService(b)?HouseStep:0)+(RepairNest(b)?HouseStep:0);
            if (!fighting && TakeDownOffered(b)) buttons+=HouseStep;
            // Open beside the entire footprint. Keep the original side as the pointer
            // leaves the building for its floor rows, even after a roof is removed.
            float radius=b.Half.magnitude*h/play.Rig.Span+22;
            if (b.HasFixedGun) radius=Mathf.Max(144,radius);
            if (!Place(b.Center.World(Game.Map.Natural(b.Center)),out var centre)) centre=cursor;
            float best=float.NegativeInfinity;
            Rect box=default;
            for (int i=0;i<4;i++)
            {
                float x=i switch { 0=>centre.x+radius, 1=>centre.x-radius-width, 2=>w-Side-width-gap, _=>gap };
                x=Mathf.Clamp(x,gap,w-Side-width-gap);
                var (top,bottom)=PanelClearance(x,width,gap);
                float room=bottom-top-buttons;
                if (room<0) continue;
                float plan=floors.Count==0 || room<68?0:Mathf.Min(room,202);
                float clear=Mathf.Max(centre.x-x-width,x-centre.x);
                float score=(clear>=radius-1?500:0)+plan-.12f*Mathf.Abs(x+width*.5f-cursor.x);
                if (score<=best) continue;
                best=score;
                planHeight=plan;
                float height=buttons+plan;
                box=new Rect(x,Mathf.Clamp(cursor.y-height*.42f,top,bottom-height),width,height);
            }
            if (box.width>0) return box;
            float left=centre.x<w*.5f?w-width-gap:gap;
            planHeight=Mathf.Clamp(h-HeaderBottom-buttons-gap,0,202);
            return new Rect(left,HeaderBottom,width,buttons+planHeight);
        }

        bool RepairNest(Structure b) => b.Nest && b.Integrity<1 && play.HouseWork(b)==null;

        bool TakeDownOffered(Structure b) => Game.CanTakeDown(Game.Own,b.HasFixedGun ? b : null,b.Service);

        bool HouseService(Structure b) => b.BuiltBy==Game.Viewer && Game.NeedsCrew(b) ||
            OwnService(b.Service) && b.Service.Type==Works.Depot;

        void HouseOrders(Structure b,Assignment job,bool convert)
        {
            var box=houseBox;
            if (Place(b.Doorway.World(Game.Map.Natural(b.Center)+b.Floor+1),out var door) && FieldArea.Contains(door))
            {
                var end=new Vector2(door.x<box.center.x?box.x:box.xMax,Mathf.Clamp(door.y,box.y+20,box.yMax-20));
                Trace(door,end,paper,1.3f);
                Dot(door,11,ink);
                Dot(door,7,Known(b).entry.Active?white:paper);
            }
            PanelPlate(box,smoke);
            float x=box.x+12,y=box.y;
            Title(b.Name,x,y+19,208);
            ToolIcon(new Rect(box.xMax-36,y+5,28,26),"close",Action.DismissHouse,"Close   Esc");
            FloorPanel(b,box);
            y+=HouseHeader(b);
            bool pit=b.Nest;
            string error=job!=null ? null : Game.RefitError(b,pit ? Works.Bunker : Works.Fortify);
            void Row(float top,string title,string note,Action action,bool enabled,int id=0)
            {
                bool forecast=action==Action.Reinforce && stormNote!=null;
                var rect=new Rect(x,top,266,HouseRow+(forecast?stormExtra:0));
                bool hot=Hitbox(rect,enabled?action:Action.Block,id:id);
                bool entry=action is (Action.Reinforce or Action.LeaveHouse) && enabled;
                if (hot && enabled || entry) Paint(rect,hot ? fieldHover : slate);
                if (entry) Block(rect.x,rect.y,3,rect.height,friendlyMark);
                else Block(rect.x,rect.y,rect.width,Hairline,fieldRule);
                float start=top+4+HouseLine;
                Text(title,x+10,start-HouseLine*.5f,Letters.Body,entry?friendlyMark:enabled?paper:muted,Type.Heavy,max:246);
                if (forecast)
                {
                    start+=WrappedCopy(note,246,x+10,start,paper);
                    float height=WrappedCopy(stormNote,246,x+10,start,paper);
                    Debug.Assert(start+height<=rect.yMax,"Storm forecast exceeds its order row");
                }
                else if (note!=null) Text(note,x+10,start+HouseLine*.5f,Letters.Body,enabled?paper:muted,max:246);
            }
            bool infantry=play.HasInfantry;
            bool attacking=EnteringUnderFire(b);
            string instruction=!infantry?"Select infantry first":attacking?null:
                ReportedRoom(b) is { outside:>0 } room ? Phrase("{0} take cover outside",room.outside) : "Send selected infantry inside";
            int leaving=play.HeldSelection(b);
            if (activeAttack?.House==b)
                Row(y,AttackState(activeAttack),Join("Select ",activeAttack.Runners.Call),Action.Group,true,activeAttack.Runners.Id);
            else if (plannedAttack?.House==b)
                Row(y,stormAction,stormRunner,Action.Reinforce,true);
            else if (leaving>0)
                Row(y,"Leave the house",Phrase(b.BackWay(Game.Viewer)!=null ? "{0} inside · Out by a back window" :
                    b.Besieged(Game.Viewer) ? "{0} inside · Go when the fight is over" : "{0} inside · Move outside the door",leaving),Action.LeaveHouse,true);
            else Row(y,attacking?"Enter building":"Hold building",instruction,Action.Reinforce,infantry);
            if (attacking) return;
            y+=HouseStep;
            if (job!=null)
            {
                const string manage=" · Manage";
                Row(y,job.Name,Join(WorkLabel(job,246-Length(manage,Letters.Body)),manage),Action.WorkSite,true,job.Ticket);
                Block(x,y+HouseRow-2,266*job.Progress,2,friendlyMark);
            }
            else if (pit)
            {
                var plan=Blueprint.Of(Works.Bunker);
                Row(y,"Upgrade to bunker",error ?? Join(Phrase("{0} supplies · ",plan.ConversionCost),
                    BuildTime(Works.Bunker,b)," · Room for 5 · Turns less"),Action.Adapt,error==null,(int)Works.Bunker);
                if (RepairNest(b))
                {
                    string repair=Game.RefitError(b,Works.Fortify);
                    Row(y+HouseStep,"Repair nest",repair ?? Phrase("{0} supplies · Stays an open nest",Structure.Price),
                        Action.Fortify,repair==null);
                    y+=HouseStep;
                }
            }
            else Row(y,b.Damaged?"Repair and fortify":"Fortify",
                error ?? Join(Phrase("{0} supplies",Structure.Price),"  ·  ",Join(BuildTime(Works.Fortify,b)," on site")),Action.Fortify,error==null);
            if (!convert && HouseService(b))
            {
                if (b.Service is { Type:Works.Depot } depot)
                    Row(y+HouseStep,depot.Priority==Urgency.Paused ? "Resume road":"Pause road",StockReport(depot),
                        Action.Route,true,Game.Sites.IndexOf(depot));
                else Row(y+HouseStep,"Request crew","Send a free squad to this gun",Action.Man,true,b.Id);
                y+=HouseStep;
            }
            if (TakeDownOffered(b))
                Row(y+HouseStep,"Take down",b.HasFixedGun ? "Release crew · No refund" : b.Service.Type is Works.Depot or Works.Outpost ?
                    "Remove stores · Keep building" : "Release staff · Keep building",Action.TakeDown,true,
                    b.HasFixedGun ? ~b.Id : Game.Sites.IndexOf(b.Service));
            if (!convert) return;
            int i=0;
            foreach (var plan in Blueprint.Catalog)
            {
                if (!plan.Adaptable) continue;
                var r=new Rect(x+i%conversionColumns*135,y+HouseStep+4+i++/conversionColumns*ConversionPitch,conversionColumns==1?266:131,ConversionPitch-4);
                float upper=r.y+2+HouseLine*.5f, lower=upper+HouseLine;
                var quote=Game.RefitQuote(Game.Own,b,plan.Type);
                string problem=quote.Error;
                bool poor=quote.Missing==MissingResource.Supplies, few=quote.Missing==MissingResource.Personnel;
                bool hot=Hitbox(r,problem==null?Action.Adapt:Action.Block,null,(int)plan.Type);
                if (hot) Paint(r,fieldHover);
                Block(r.x,r.y,r.width,Hairline,fieldRule);
                Text(plan.Name,r.x+6,upper,Letters.Body,problem==null?paper:muted,Type.Heavy,max:r.width-15);
                Sign("box",new Vector2(r.x+14,lower),Signs.Small,poor?shortfall:muted);
                Text(Number(plan.ConversionCost),r.x+26,lower,Letters.Body,poor?shortfall:problem==null?white:muted,Type.Book);
                Sign("people",new Vector2(r.x+75,lower),Signs.Small,few?shortfall:muted);
                Text(Number(plan.ConversionStaff),r.x+87,lower,Letters.Body,few?shortfall:muted,Type.Book);
                if (problem!=null) Sign("refuse",new Vector2(r.xMax-13,lower),Signs.Small,white);
                if (!hot) continue;
                string use=plan.Type switch
                {
                    Works.Clinic=>Phrase("Treats the wounded within {0} m",Game.Own.MedbayReach),
                    Works.Depot=>Game.Own.Faction==Faction.Union ? "Units nearby refill here, and building goes faster" : "Trucks unload here and units nearby refill",
                    Works.Relay=>Phrase("Faster messages within {0} m",plan.RadioReach),
                    _=>Phrase("+{0} recruits with every truck, and replacements for squads",Force.DraftFor(Game.Own.Beds+plan.Beds)-Game.Own.Draft)
                };
                hint=Join("Turn into a ",plan.Name," · ",problem??use);
            }
        }
    }
}
