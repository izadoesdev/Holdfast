using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldHud
    {
        Rect FeedbackArea => Station!=null ? BesideStation : FieldArea;

        Rect TagBox(string text,Vector2 position,Letters size,Rect area,string key=null)
        {
            float tall=Tall(size), keys=KeySpace(key);
            float width=Mathf.Min(area.width-12,Mathf.Ceil(Length(text,size)+keys)+18);
            float x=Mathf.Clamp(position.x,area.xMin+width*.5f+6,area.xMax-width*.5f-6);
            // Too long for one line: it wraps, so the instruction at its end is still read.
            float more=Length(text,size)+keys>width-18 ? WrappedCopy(text,width-18-keys,size:size,parts:true)-LinePitch(size) : 0;
            // The added lines grow away from the pointer and up from the foot of the screen.
            float y=position.y-tall*.82f-(position.y>mouse.y && position.y<h*.5f ? 0 : more);
            return new Rect(x-width*.5f,y,width,tall*1.66f+more);
        }

        void Tag(string text,Vector2 position,Color32 color,Letters size,bool hover=false,Rect? bounds=null,string key=null)
        {
            bool fieldTip=hover && !ExpandedMap && play.Mode==Tool.Select;
            bool mapTip=hover && ExpandedMap;
            // Help for an order or a man stands over the pieces at the foot of the screen.
            bool stripTip=hover && cardEnd>cardStart && (card.Contains(mouse) || orderRow.Contains(mouse) || offerCell.Contains(mouse));
            var area=bounds ?? (fieldTip ? FeedbackArea : FieldArea);
            var r=TagBox(text,position,size,area,key);
            float width=r.width;
            float ceiling=6, floor=h-6;
            if (fieldTip || mapTip || stripTip)
            {
                if (mapTip)
                {
                    var inside=SupplyOpen ? NetworkBounds : ChartInterior;
                    (ceiling,floor)=(inside.y,inside.yMax);
                    if (r.y<ceiling) r.y=mouse.y+r.height;
                }
                else if (fieldTip) (ceiling,floor)=PanelClearance(r.x,width,4);
                // If a tall panel cuts this column, FitTip can still use either side of it.
                if (fieldTip && floor-ceiling<r.height) (ceiling,floor)=(6,h-6);
                // The same limit applies when FitTip tries a different spot.
                if (stripTip) floor=Mathf.Min(floor,(card.Contains(mouse)?card:orderRow).y-Gap);
                if (floor-ceiling<r.height) return;
                r.y=Mathf.Clamp(r.y,ceiling,floor-r.height);
            }
            if (hover && !Clear(r) && !FitTip(ref r,area,ceiling,floor)) return;
            Debug.Assert(!stripTip || !r.Overlaps(card) && !r.Overlaps(orderRow),"Order hint overlaps the selection");
            Debug.Assert(!hover || Clear(r),"Hover hint obscures a field label");
            Debug.Assert(!fieldTip || Clear(r,panelsOnly:true),"Field tooltip overlaps a control");
            Debug.Assert(!fieldTip || r.y>=0 && r.yMax<=h,"Field tooltip crosses the screen edge");
            Debug.Assert(!mapTip || r.y>=chart.y && r.yMax<=chart.yMax,"Map tooltip overlaps the controls");
            Plate(r,play.Modal?desk:smoke,rim);
            float tall=Tall(size);
            if (r.height<=tall*1.66f+.5f) { KeyCaption(new Rect(r.x+9,r.y,width-18,r.height),text,key,size,color); return; }
            WrappedCopy(text,width-18-KeySpace(key),r.x+9,r.y+tall*.83f-LinePitch(size)*.5f,color,size,parts:true);
            if (key!=null) KeyLabel(key,r.xMax-9,r.y+tall*.83f);
        }

        bool FitTip(ref Rect r,Rect area,float ceiling,float floor)
        {
            // Keep a long hint in its lane, trying both sides of the pointer at each height.
            // A tall one stands off further, so it never lies under the pointer.
            float reach=Mathf.Max(38,r.height*.5f+22);
            for (int i=0;i<12;i++)
            {
                var next=r;
                next.y=mouse.y+(i%2==0?1:-1)*(reach+30*((i+1)/2))-r.height*.5f;
                if (next.y<ceiling || next.yMax>floor) continue;
                for (int side=0;side<3;side++)
                {
                    if (side!=0) next.x=Mathf.Clamp(side==1?mouse.x+16:mouse.x-r.width-16,area.x+6,area.xMax-r.width-6);
                    if (!Clear(next)) continue;
                    r=next;
                    return true;
                }
            }
            return false;
        }

        bool HelpReady => hover.action==Action.Ground || FilmTime.Now>=helpAt;
        void Tooltip(string text)
        {
            if (!HelpReady) return;
            if (Station!=null && stationPanel.Contains(mouse))
            {
                Tag(text,new Vector2(BesideStation.center.x,h-40),paper,Letters.Body,true,BesideStation,hintKey);
                return;
            }
            if (text==houseTip.text) return;
            float y=mouse.y<107?mouse.y+38:mouse.y-32;
            if (!ExpandedMap && play.Mode!=Tool.Select)
            {
                // Never cover the live price or a selection control while comparing cards.
                y=Mathf.Min(y,(play.Mode==Tool.Build ? (WorksStrip ? Mathf.Min(WorkTools.y,strip.y) : strip.y) : ToastAt.y)-34);
            }
            Tag(text,new Vector2(mouse.x,y),paper,Letters.Body,true,key:hintKey);
        }

        // Messages sit centred over the field, above the unit card.
        Vector2 ToastAt => new((w-Side)*.5f,card.width>0?card.y-26:h-40);
        void Toast(string text,string key=null)
        {
            Tag(text,ToastAt,paper,Letters.Head,bounds:FeedbackArea,key:key);
            // A hint drawn after it keeps clear.
            reserved.Add(TagBox(text,ToastAt,Letters.Head,FeedbackArea,key));
        }

        // Only the idle drawer has no target. Once a drag starts the order
        // belongs to its starting point, including a rejected house.
        bool QuoteConversion => play.Conversion!=null || play.OverHud && !play.Dragging &&
            play.Plan.CanRefit && BuildQuote(play.Plan) is ({ Shortage:true },{ Success:true });

        (int supplies,int staff) PlacementCost(int length)
        {
            var plan=play.Plan;
            if (QuoteConversion) return (plan.ConversionCost,plan.ConversionStaff);
            int cost=Skirmish.Price(plan.Type,Mathf.Max(1,length));
            if (play.AccessLength>0) cost+=Skirmish.Price(Works.Trench,play.AccessLength);
            return (cost,plan.Staff);
        }

        // The helicopter ordered together with the helipad in hand, and whether there is enough for both.
        ((int cost,int staff) craft,MissingResource missing) CraftPrice
        {
            get
            {
                var check=Game.CheckPadFor(Game.Own,play.Craft,out var price);
                return (price.craft,check.Missing);
            }
        }

        internal string PlacementPrice(int length)
        {
            var (cost,staff)=PlacementCost(length);
            var price=cost==0 ? "Free" : Phrase(play.Plan.Line && length==0 ? "{0} supplies/m" : "{0} supplies",cost);
            if (staff>0) price=Join(price,"  ·  ",PeopleCount(staff));
            if (play.Craft is not Profile craft) return price;
            var pair=CraftPrice.craft;
            return Join(Join(price,"  +  ",craft.NameFor(Game.Own.Faction)," "),OrderCost(pair.cost,pair.staff));
        }

        string BuildTime(Works type,Structure house) => Join("~",ReportStamp(
            Game.BuildTimes(type,0,play.HandCrew(type) ?? play.Excavator,house.Center,house,play.BuildYaw).squad));

        bool PlacementBlocked => !play.OverHud && play.Invalid!=null && !(play.Linking && play.PreviewLength==0);

        internal (string action,string help) PlacementGuide(int length,bool cursorVisible=false)
        {
            const string undo="Right-click takes one point back", stop="Right-click stops", turn="Hold and drag to turn it";
            var plan=play.Plan;
            if (play.OverHud && play.Dragging)
                return ("Move back over the ground to finish","Letting go over a panel cancels");
            var (buildCheck,conversion)=BuildQuote(plan);
            if (!buildCheck.Success) return (buildCheck.Error,"Choose something else to build");
            if (buildCheck.Shortage && play.Conversion==null && !PlacementBlocked)
                return (Join(buildCheck.Warning,"  ·  They start once they are there"),conversion is { Success:true } ? ConversionPrice(plan) :
                    play.Paused ? Join(Shortcut(Action.Pause),play.Lan.Guest ? " starts a vote to go on" : " lets the trucks drive again") :
                    DeliveryTiming.hold ?? Join("Next delivery in ",TimeLabel.Seconds(Game.Inbound.Remaining)));
            if (PlacementBlocked)
            {
                string reason=!cursorVisible ? play.Invalid : plan.Line ? "Move the line" : "Choose another place";
                if (play.NearbyPlot is Vector2 plot)
                    return (reason,Phrase("Click the free place {0} m away",Mathf.CeilToInt(Vector2.Distance(plot,play.BuildPoint))));
                if (play.Conversion!=null) return (reason,plan.UpgradeOf!=null ?
                    "Choose another nest" : "Choose another house or build on open ground");
                if (play.Linking) return (reason,undo);
                if (plan.Line && length>0) return (reason,"Move the end or start somewhere else");
                return (reason,plan.Adaptable ? "Find open ground or convert a house" : "Press Find site");
            }

            if (plan.Line)
            {
                if (plan.Type!=Works.Trench)
                {
                    if (play.Linking)
                        return (play.Dragging ? "Release to build" : "Click to finish",
                            play.Dragging ? undo : Join(Shortcut(Action.FitNearby)," pins a corner  ·  ",undo));
                    return (play.Dragging ? "Release to build" : "Drag or click both ends",stop);
                }
                var bend=play.Linking && !play.Dragging && play.Shape==TrenchShape.Drawn ?
                    Join(Shortcut(Action.FitNearby)," pins a bend  ·  ",undo) : null;
                if (play.Sappers!=null && bend==null)
                    return (play.Dragging ? "Release to dig by hand" : "Drag a trench or click both ends",
                        "Every healthy soldier digs a piece of it");
                string action=play.DiggingIn ? "Click to dig in or drag a trench" : play.Linking ? "Click to finish or drag from here" :
                    "Drag a trench or click both ends";
                if (play.Dragging)
                    return (length>0 ? "Release to dig" : action,stop);
                if (play.Linking) return (action,bend ?? undo);
                return (action,"It can join a trench, an outpost or a forward base");
            }

            if (plan.UpgradeOf!=null && play.Conversion!=null)
                return (play.Dragging ? "Release to upgrade" : "Click to upgrade the MG nest","The crew stays · The gun can't turn as far");
            if (play.Conversion!=null)
                return (Join(play.Dragging ? "Release to convert " : "Click to convert ",play.Conversion.Name," to ",plan.Name),stop);
            string build=play.OverHud ? "Choose a place on the ground" : play.Dragging ? "Release to build" : "Click to build";
            if (play.UsingPlot) build=Join(build,"  ·  There is room here");
            if (play.AccessLength>0)
                return (Join(build,Phrase("  ·  {0} m trench to ",play.AccessLength),EndName(play.To)),turn);
            string help=play.Dragging ? stop : turn;
            if (play.From.Attached) return (Join(build,"  ·  Connects to ",EndName(play.From)),help);
            if (plan.UpgradeOf!=null && !play.Dragging)
                return (Phrase("Build here or upgrade an MG nest for {0}",plan.ConversionCost),help);
            if (plan.Adaptable && !play.Dragging)
                return (Phrase("Click to build · In a house {0} supplies and 1 person",plan.ConversionCost),help);
            if (!play.OverHud && plan.Hub)
            {
                if (play.FreePlacement) return (Join(build," without a trench"),help);
                return (Join(build,Phrase("  ·  No trench to join within {0} m",Skirmish.AccessLimit)),help);
            }
            return (build,help);
        }

        void DirectionArrow(Vector2 origin,Vector2 direction,Color32 tint,float length)
        {
            var tip=origin+direction*length;
            var wing=Vector2.Perpendicular(direction)*10;
            for (int pass=0;pass<2;pass++)
            {
                var color=pass==0?ink:tint;
                float width=pass==0?8:4;
                Stroke(origin,tip,width,color);
                Stroke(tip-direction*14+wing,tip,width,color);
                Stroke(tip-direction*14-wing,tip,width,color);
            }
        }

        // A cache belongs to a rank in the current selection. Projections
        // change with the lens, the proposed places only with their inputs.
        sealed class SquadPlaces
        {
            internal readonly List<Siltline.Place> People=new(8);
            internal readonly List<Sighting> Threats=new(8);
            Group owner;
            (Vector2 at,Vector2 heading,int house) order;
            int revision;
            bool accepted;

            internal bool Read(Skirmish game,Group group,Vector2 at,Vector2 heading,Structure house,ref int queried)
            {
                var target=(at,heading,house?.Id ?? -1);
                int now=game.PlacesRevision(group);
                if (owner==group && order.Equals(target) && revision==now) return accepted;
                if (queried==Time.frameCount) return false;
                queried=Time.frameCount;
                owner=group;
                order=target;
                revision=now;
                accepted=house==null ? game.PlacesAt(group,at,People,Threats,heading) :
                    game.PlacesIn(group,house,People,Threats,heading);
                Debug.Assert(accepted || People.Count==0 && Threats.Count==0);
                return accepted;
            }
        }

        int placesFrame=-1;

        readonly List<SquadPlaces> movePlaces=new(8);
        readonly List<(Siltline.Place spot,IReadOnlyList<Sighting> threats,Vector2 point,float floor,float radius)> moveFeet=new(96);
        readonly HashSet<(int house,int post)> previewPosts=new(16);

        // A right click here would send the selection to the ground under the pointer.
        bool ProposingMove => play.Live && !play.CallsOff && play.Mode==Tool.Select && play.First!=null && !play.OverHud && play.House==null &&
            !play.Dragging && !play.DraggingMap && !play.Rig.Grabbing && play.TrenchNeeded<=0 &&
            hover.action==Action.Ground && OnField(mouse) &&
            (play.Aiming || play.Hovered==null && !play.HoveredOrderTarget && play.HoveredWork==null &&
                Clear(new Rect(mouse.x-1,mouse.y-1,2,2)));

        void TrenchPreview()
        {
            // Occupy can reserve a different stretch from Move. Only identify a
            // gunner when the reported assignment covers this exact set of posts.
            var posts=play.TrenchPlaces;
            bool Post(Vector2 spot,out Vector2 at,out float size)
            {
                var point=spot.World(Game.Map.Elevation(spot)+.75f);
                size=Mathf.Clamp(420/play.Rig.SpanAt(point),7,21);
                return Project(point,out at);
            }
            foreach (var spot in posts)
            {
                if (!Post(spot,out var at,out var size)) continue;
                Dot(at,size+3,ink);
                Dot(at,size,play.TrenchFits?friendlyMark:white,true);
                Dot(at,size*.26f,white);
                reserved.Add(new Rect(at.x-size*.5f,at.y-size*.5f,size,size));
            }
            var g=play.First;
            if (!play.TrenchFits || play.Selection.Count!=1 || g?.Stats.Human!=true) return;
            if (movePlaces.Count==0) movePlaces.Add(new SquadPlaces());
            var plan=movePlaces[0];
            if (!plan.Read(Game,g,posts[0],play.Aiming?play.AimHeading:default,null,ref placesFrame) ||
                plan.People.Count!=posts.Count) return;
            foreach (var man in plan.People)
                if (man.Kind!=PlaceKind.Trench || !posts.Contains(man.At)) return;
            foreach (var man in plan.People)
            {
                if (g.Member(man.Slot).Family!=Role.Guard ||
                    !Post(man.At,out var at,out var size)) continue;
                var badge=new Rect(at.x-23,at.y-size*.5f-34,46,26);
                if (!FieldArea.Contains(badge.min) || !FieldArea.Contains(badge.max) || !Clear(badge)) continue;
                Debug.Assert(posts.Contains(man.At) && !badge.Contains(at),"Weapon badge obscures or misses its trench post");
                reserved.Add(badge);
                Trace(at+Vector2.down*(size*.5f),new Vector2(at.x,badge.yMax),white,2);
                Paint(badge,white);
                IssuedWeaponSign(g,man.Slot,badge.center,Signs.Large,ink);
            }
        }

        void PreviewPlaces()
        {
            if (!ProposingMove || play.Rig.Span>150 && !play.Aiming) return;

            // The right press fixes the destination. Movement after that
            // changes the formation's bearing, never the point under the press.
            var house=play.Aiming ? play.HeldHouse : play.HoveredStructure;
            if (MoveSignCount>0 || house==null && play.Selection.Count>1) return;
            var point=play.Aiming ? play.AimPoint : play.WorldMouse;
            var heading=play.Aiming ? play.AimHeading : Vector2.zero;
            if (house==null && !Game.Map.Size.Inside(point)) return;
            if (!play.Aiming && play.Pulse>0 && (play.Marker-point).sqrMagnitude<9) return;

            moveFeet.Clear();
            previewPosts.Clear();
            int used=0;
            if (house==null) Preview(play.First,null);
            else
                foreach (var order in play.GarrisonOrders(house,out _))
                    if (order.House!=null) Preview(order.Unit,order.House);

            void Preview(Group g,Structure destination)
            {
                if (!g.Stats.Human || !OnMap(g) || !Game.CanOrder(g)) return;
                if (used==movePlaces.Count) movePlaces.Add(new SquadPlaces());
                var proposed=movePlaces[used++];
                if (proposed.Read(Game,g,destination?.Center ?? point,play.Aiming || destination==null ? heading : default,destination,ref placesFrame))
                    PreviewPeople(g,proposed.People,proposed.Threats,destination,false);
            }
            if (house==null) OpenSides();
            // A bare patch offers no cover to compare. Keep the full formation on
            // a right press, in a house or when the first shield appears.
            if (!play.Aiming && house==null && !moveFeet.Exists(f=>f.spot.Shields!=0 || f.spot.CoverFront!=default)) return;
            DrawFeet();
        }


        float PreviewPeople(Group g,IReadOnlyList<Siltline.Place> people,IReadOnlyList<Sighting> threats,Structure house,bool reserve)
        {
            float top=float.PositiveInfinity;
            for (int i=0;i<people.Count;i++)
            {
                var spot=people[i];
                if ((uint)spot.Slot>=(uint)g.Reports.Length) continue;
                ref readonly var member=ref g.Reports[spot.Slot];
                if (!member.OnField || member.At<0 || member.Condition==Condition.Unable) continue;
                float y=Game.Map.GroundHeight(spot.At);
                if (house!=null && spot.Kind is (PlaceKind.Window or PlaceKind.Roof) && house.HasPort(spot.Post))
                {
                    // Two selected squads can propose the same window.
                    if (!previewPosts.Add((house.Id,spot.Post))) continue;
                    y=Game.Map.Natural(house.Center)+house.Floor+house.Storey(spot.Post);
                }
                var point=spot.At.World(y+.18f);
                if (!Project(point,out var p)) continue;
                float radius=Mathf.Clamp(.6f*h/play.Rig.SpanAt(point),7,12);
                float margin=spot.Shields!=0 || spot.CoverFront!=default ? radius+7 : 6;
                var ring=new Rect(p.x-margin,p.y-margin,2*margin,2*margin);
                if (!Clear(ring,panelsOnly:reserve)) continue;
                if (reserve) reserved.Add(ring);
                top=Mathf.Min(top,ring.y);
                moveFeet.Add((spot,threats,p,point.y,radius));
            }
            for (int i=0;i<g.Reports.Length;i++)
            {
                ref readonly var member=ref g.Reports[i];
                if (member.At>=0 && !member.Aboard && !member.Recovered && member.Condition==Condition.Unable && !(Dressed(g,i) && member.Building<0))
                    PreviewCasualty(g,i);
            }
            return top;
        }

        void PreviewCasualty(Group g,int slot)
        {
            if (!Project(play.View.Member(g,slot)+Vector3.up*.65f,out var p)) return;
            var tag=new Rect(p.x-10,p.y-10,20,20);
            // The person underneath already reserved this point against labels.
            if (!Clear(tag,panelsOnly:true)) return;
            Plate(tag,smoke,rim);
            Sign(Hauled(g,slot)?"litter":"wounded",p,Signs.Small,white);
            Stroke(p+new Vector2(-10,10),p+new Vector2(10,10),2,white);
        }

        // Reported soldiers the places shown get round, each with the middle of those places. Asked again when a place or a report
        // changes.
        readonly List<(Vector2 foe,Vector2 from)> openSides=new(8);
        int openAsked;

        void OpenSides()
        {
            if (moveFeet.Count==0) return;
            var key=new System.HashCode();
            var middle=Vector2.zero;
            foreach (var foot in moveFeet) { key.Add(foot.spot.At); middle+=foot.spot.At; }
            foreach (var seen in play.Picture.Values) { key.Add(seen.Key); key.Add(seen.Position); }
            int asked=key.ToHashCode();
            if (asked!=openAsked)
            {
                openAsked=asked;
                middle/=moveFeet.Count;
                openSides.Clear();
                foreach (var seen in play.Picture.Values)
                    foreach (var foot in moveFeet)
                        if (Game.GetsRound(seen,foot.spot.At,Person.RifleRange,Game.Viewer))
                        {
                            openSides.Add((seen.Position,middle));
                            break;
                        }
            }
            // An arrowhead at the man, from the side where he has nothing in front of him.
            foreach (var (foe,from) in openSides)
            {
                var p=MoveScreen(foe);
                var way=(MoveScreen(Vector2.MoveTowards(foe,from,5))-p).normalized;
                var tip=p+way*(MarkSize*.5f+1);
                var side=Vector2.Perpendicular(way)*7;
                var back=tip+way*8;
                if (!OnField(tip) || !OnField(back)) continue;
                Stroke(tip,back+side,6,ink);
                Stroke(tip,back-side,6,ink);
                Stroke(tip,back+side,3.2f,friendlyMark);
                Stroke(tip,back-side,3.2f,friendlyMark);
            }
        }

        // Stems go down first so they never cross a man's mark.
        void DrawFeet()
        {
            foreach (var foot in moveFeet)
                PreviewFoot(foot.spot,foot.threats,foot.point,foot.radius,foot.floor);
        }

        void PreviewFoot(in Siltline.Place spot,IReadOnlyList<Sighting> threats,Vector2 p,float radius,float floor)
        {
            var at=spot.At;
            Vector2 Bearing(Vector2 d) => (OnScreen(at+d.normalized,floor)-p).normalized;
            // Nearest first. Coalesce adjacent bearings and suppress a shield
            // when its contact has left the current observer's picture.
            System.Span<Vector2> lanes=stackalloc Vector2[8];
            int count=0;
            if (threats.Count==0 && spot.CoverFront!=default)
                lanes[count++]=Bearing(spot.CoverFront);
            for (int i=0;spot.Shields!=0 && i<threats.Count;i++)
            {
                if ((spot.Shields & (1<<i))==0) continue;
                var seen=threats[i];
                if (!play.Picture.TryGetValue(seen.Key,out var known) || !known.Position.Equals(seen.Position)) continue;
                var d=seen.Position-spot.At;
                if (d.sqrMagnitude<.001f) continue;
                var bearing=Bearing(d);
                int n=0;
                while (n<count && Vector2.Dot(lanes[n],bearing)<.45f) ++n;
                if (n==count) lanes[count++]=bearing;
            }

            if (count==0)
            {
                Dot(p,10,ink);
                Dot(p,7,white);
                return;
            }
            float diameter=radius*2.2f;
            Dot(p,diameter+3,ink,true);
            Dot(p,diameter-2,ink,true);
            Dot(p,diameter,friendlyMark,true);
            Dot(p,7,ink);
            Dot(p,5,friendlyMark);
            for (int i=0;i<count;i++)
            {
                var normal=lanes[i];
                var side=Vector2.Perpendicular(normal)*radius*.52f;
                var edge=p+normal*(radius+1);
                var tip=edge+normal*3;
                Stroke(edge-side,tip,5.5f,ink);
                Stroke(edge+side,tip,5.5f,ink);
                Stroke(edge-side,tip,3,friendlyMark);
                Stroke(edge+side,tip,3,friendlyMark);
            }
        }

        // Only the label glides between samples. Its stem and the men's places
        // stay on the exact order that would be sent on release.
        struct MoveBadge
        {
            public Group Unit;
            public Vector2 Point, Foot, Label;
            public Rect Box;
            public string Reason;
            public bool Blocked;
            Vector2 from;
            float changed;

            public Vector2 Follow(Group unit,Vector2 point,float now,bool fresh)
            {
                float t=Mathf.Clamp01((now-changed)*10);
                if (fresh || unit!=Unit) from=point;
                else if (!point.Equals(Point))
                {
                    from=Vector2.Lerp(from,Point,t);
                    changed=now;
                    t=0;
                }
                Unit=unit;
                Point=point;
                return Vector2.Lerp(from,point,t);
            }
        }

        MoveBadge[] moveBadges=new MoveBadge[24];
        int moveFrame=-1;
        bool moveHeld;
        internal int MoveSignCount { get; private set; }

        Rect MoveBox(Vector2 center,float width,float height)
        {
            var frame=Grow(FieldArea,-3);
            if (width>frame.width || height>frame.height) return default;
            float x=Mathf.Clamp(center.x-width/2,frame.x,frame.xMax-width);
            float y=Mathf.Clamp(center.y-height/2,frame.y,frame.yMax-height);
            var origin=new Rect(x,y,width,height);
            var box=origin;
            bool Try(int col,int row)
            {
                box.x=x+col*(width+1);
                box.y=y+row*(height+1);
                return box.x>=frame.x && box.xMax<=frame.xMax && box.y>=frame.y && box.yMax<=frame.yMax && Clear(box);
            }
            Rect Claim()
            {
                Debug.Assert(Clear(box,panelsOnly:true),"Arrival sign covers a panel");
                reserved.Add(box);
                return Grow(box,-2);
            }
            if (Clear(box)) return Claim();
            // Jump over the panel, then fill the nearest ranks first. At the
            // widest zoom the whole selection may fit under a single sign.
            if (!Clear(box,panelsOnly:true))
            {
                var (top,bottom)=PanelClearance(x,width,3);
                if (bottom-top>height) y=Mathf.Clamp(y,top,bottom-height);
                if (Try(0,0)) return Claim();
            }
            for (int r=1;r*height<=frame.height || r*width<=frame.width;r++)
            for (int i=0;i<=r*2;i++)
            {
                int k=(i+1)/2*(i%2==0 ? 1 : -1);
                if (Try(k,-r) || Try(k,r) || i<2*r-1 && (Try(-r,k) || Try(r,k))) return Claim();
            }
            // A slot between two signs can fall between grid steps. Only give
            // up ground clearance after checking those gaps at full size.
            box=MoveGap(origin,frame,reserved);
            if (box.width==0)
            {
                // Keep the normal draw's bulk reservation out of the hash table.
                if (bodyStart>=0)
                {
                    for (int i=0;i<bodies.Count;i++) groundFootprints.Add(bodyStart+i);
                    bodyStart=-1;
                }
                if (groundFootprints.Count>0) box=MoveGap(origin,frame,reserved,groundFootprints);
            }
            return box.width>0 ? Claim() : default;
        }

        internal static Rect MoveGap(Rect origin,Rect frame,List<Rect> obstacles,HashSet<int> ignore=null)
        {
            Rect best=default;
            float distance=float.PositiveInfinity;
            static float Before(float edge,float size)
            {
                float start=edge-size;
                // A fractional width can round back across the same edge.
                return start+size<=edge ? start : start-1;
            }
            void Search(float y,int direction)
            {
                var box=origin;
                box.y=y;
                while (box.x>=frame.x && box.xMax<=frame.xMax && box.y>=frame.y && box.yMax<=frame.yMax)
                {
                    float d=(box.position-origin.position).sqrMagnitude;
                    if (d>=distance) return;
                    int i=0;
                    while (i<obstacles.Count && (!box.Overlaps(obstacles[i]) || ignore?.Contains(i)==true)) i++;
                    if (i==obstacles.Count)
                    {
                        best=box;
                        distance=d;
                        return;
                    }
                    box.x=direction<0 ? Before(obstacles[i].x,box.width) : obstacles[i].xMax;
                }
            }

            // The nearest clear row is at the target or touches an obstacle.
            for (int direction=-1;direction<=1;direction+=2)
            {
                Search(origin.y,direction);
                for (int i=0;i<obstacles.Count;i++)
                {
                    if (ignore?.Contains(i)==true) continue;
                    Search(obstacles[i].yMax,direction);
                    Search(Before(obstacles[i].y,origin.height),direction);
                }
            }
            return best;
        }

        void DrawMoveBadge(in MoveBadge mark)
        {
            var (box,reason)=(mark.Box,mark.Reason);
            Paint(box,Fade(ink,.94f));
            box.width=42;
            var tint=mark.Blocked ? white : friendlyMark;
            Border(Grow(box,-1),tint,1.6f);
            UnitSign(mark.Unit.Stats,box.center,Signs.Middle,tint);
            if (reason==null) return;
            if (mark.Blocked) Trace(new Vector2(box.x+2,box.yMax-2),new Vector2(box.xMax-2,box.y+2),tint,2);
            if (mark.Box.width>box.width) Text(reason,box.xMax+5,box.center.y,Letters.Body,tint,Type.Heavy);
        }

        void GroupArrivals()
        {
            var places=play.MovePreview;
            float now=FilmTime.Now;
            float alpha=play.Aiming ? 1 : 1-(now-play.MoveSentAt)*2;
            if (places.Count==0 || alpha<=0 || play.Mode!=Tool.Select) return;

            long started=Timings.Now;
            bool close=!play.Rig.Wide || play.Aiming && play.AimHeading!=default;
            bool fresh=Time.frameCount-moveFrame>1 || play.Aiming && !moveHeld;
            moveFrame=Time.frameCount;
            moveHeld=play.Aiming;
            if (moveBadges.Length<places.Count) System.Array.Resize(ref moveBadges,Mathf.NextPowerOfTwo(places.Count));
            var center=MoveScreen(play.MovePreviewAt);
            var front=(OnScreen(play.MovePreviewAt+play.MoveFront.normalized,
                Game.Map.GroundHeight(Game.Map.Size.Clamp(play.MovePreviewAt))+.18f)-center).normalized;
            float reach=0;
            opacity=alpha;
            for (int i=0;i<places.Count;i++)
            {
                var move=places[i];
                Debug.Assert(places.Count==1 || move.Refusal!=null || play.MoveFront!=default,"A planned move needs a facing");
                ref var mark=ref moveBadges[i];
                var glide=mark.Follow(move.Unit,move.Point,now,fresh);
                mark.Foot=MoveScreen(move.Point);
                mark.Label=glide.Equals(move.Point) ? mark.Foot : MoveScreen(glide);
                reach=Mathf.Max(reach,Vector2.Dot(mark.Label-center,front));
                if (!play.Aiming || move.Unit.Stats.Helicopter || !CanMark(move.Unit) || !play.Minimal && !CounterTracked(move.Unit.Id)) continue;
                var start=play.Minimal ? MoveScreen(move.Unit.Position) : tracks[move.Unit.Id].Ground;
                if (move.Ride is { } stop)
                {
                    if (OnField(start) && SpanIn(FieldArea,start,MoveScreen(stop.Unit.Position),out var door,out var end))
                        Trace(door,end,Fade(friendlyMark,.7f),1.15f);
                    start=MoveScreen(stop.Point);
                }
                // The first of the selection shows the road itself once that is known.
                if (!play.Minimal && wayIn is { Seconds:>=0, House:null } way && way.Unit==move.Unit) continue;
                if (OnField(start) && SpanIn(FieldArea,start,mark.Foot,out var a,out var b))
                    Trace(a,b,Fade(white,.58f),1.15f);
            }

            // Claim all places before fitting any unit's sign.
            if (close)
            {
                moveFeet.Clear();
                for (int i=0;i<places.Count;i++)
                {
                    var move=places[i];
                    if (move.Refusal!=null) continue;
                    ref var mark=ref moveBadges[i];
                    float top;
                    if (move.Unit.Stats.Human)
                    {
                        top=PreviewPeople(move.Unit,move.Places,move.Threats,null,true);
                    }
                    else
                    {
                        var plates=VehicleLibrary.For(move.Unit.Stats,Game.EquipmentFaction(move.Unit)).Plates;
                        float hullRadius=plates==null ? 4 : Mathf.Max(plates.Reach,plates.Pivot.x+plates.Cradle.x+plates.Barrel);
                        float metre=h/play.Rig.SpanAt(move.Point.World(Game.Map.GroundHeight(move.Point)+.18f));
                        var hull=Grow(new Rect(mark.Foot,Vector2.zero),metre*hullRadius);
                        if (FieldArea.Overlaps(hull)) ReserveFootprint(hull);
                        top=hull.y;
                    }
                    mark.Label.y-=Mathf.Max(32,mark.Foot.y-top+18);
                }
            }
            for (int i=0;i<places.Count;i++)
            {
                ref var mark=ref moveBadges[i];
                var place=places[i];
                mark.Blocked=place.Refusal!=null;
                mark.Reason=place.Ride is { } stop ? Join("Via ",stop.Unit.Call) :
                    place.Refusal=="No clear approach" ? "Blocked" : place.Refusal;
                float extra=mark.Reason==null ? 0 : Length(mark.Reason,Letters.Body,Type.Heavy)+12;
                mark.Box=MoveBox(mark.Label+Vector2.right*(extra*.5f),46+extra,26);
                if (mark.Box.width==0 && extra>0) mark.Box=MoveBox(mark.Label,46,26);
                if (mark.Box.width==0) continue;
                MoveSignCount++;
                var end=new Vector2(mark.Box.x+21,mark.Box.center.y);
                if ((end-mark.Foot).sqrMagnitude>10*10 && SpanIn(FieldArea,mark.Foot,end,out var a,out var b))
                    Trace(a,b,mark.Blocked ? white : friendlyMark,1.25f);
            }
            if (close)
            {
                DrawFeet();
                OpenSides();
            }
            // An entirely unavailable selection may have no facing.
            if (front!=default && MoveBox(center+front*(reach+47),60,60) is { width: >0 } arrow)
            {
                var tip=arrow.center;
                DirectionArrow(tip-front*15,front,white,24);
                var wing=Vector2.Perpendicular(front);
                for (int side=-1;side<=1;side+=2)
                    Trace(tip-front*5+wing*(side*10),tip-front*5+wing*(side*24),white,3.5f);
            }
            for (int i=0;i<places.Count;i++)
                if (moveBadges[i].Box.width>0) DrawMoveBadge(moveBadges[i]);
            opacity=1;
            Timings.Lap(Timings.Part.Preview,started);
        }

        Vector2 OnScreen(Vector2 at,float height)
        {
            Place(at.World(height),out var p);
            return p;
        }
        Vector2 MoveScreen(Vector2 at) => OnScreen(at,Game.Map.GroundHeight(Game.Map.Size.Clamp(at))+.18f);
        float SiteScale(Vector2 at) => h/play.Rig.SpanAt(at.World(Game.Map.Natural(at)));
        Vector2 SiteScreen(Vector2 at,float lift=0) => OnScreen(at,Game.Map.Natural(at)+lift);

        (Vector2 point,int vehicle,int when) dropAsked;
        Vector2? dropStop;

        // The place stays put while the arrow is drawn. Once a second keeps up with the aircraft.
        Vector2? DropStop(Vector2 at)
        {
            if (play.RiderCarrier() is not { } vehicle) return at;
            var asked=(at,vehicle.Id,Game.Ticks/Production.TicksPerSecond);
            if (dropAsked!=asked) (dropAsked,dropStop)=(asked,Game.RopeStop(vehicle,at));
            return dropStop;
        }

        // The sign of a selected unit at this place. No sign takes a click while the right button is held.
        internal Group SelectedSign(Vector2 screen)
        {
            var at=ToHud(screen);
            foreach (var g in play.Selection)
                if (CounterShown(g.Id) && Grow(tracks[g.Id].Rect,Cell(Signs.Small)*.5f).Contains(at)) return g;
            return null;
        }

        // While somebody looks round with the right button held, the signs of his own units say that he can let go there without an order.
        void WayBack()
        {
            if (!play.AimHeld) return;
            foreach (var g in play.Selection)
            {
                if (!CounterShown(g.Id)) continue;
                var sign=tracks[g.Id].Rect;
                bool here=play.CallsOff && (play.Hovered==g || SelectedSign(play.Pointer)==g);
                var at=new Vector2(sign.xMax,sign.y);
                Dot(at,Cell(Signs.Small)+4,here ? white : ink);
                Sign("close",at,Signs.Small,here ? ink : white);
            }
            if (play.CallsOff) Tag("No order",mouse+Vector2.down*32,white,Letters.Body,true);
        }

        void MoveArrow()
        {
            if (MoveSignCount>0 || play.AimHeading==Vector2.zero) return;
            var p=play.AimPoint;
            if (play.AimingDrop)
            {
                if (play.Flying) return;
                // The dot stands where it would really set them down, in red where nobody can come down.
                var clear=DropStop(p);
                var stop=MoveScreen(clear ?? p);
                var end=MoveScreen(play.HoveredStructure?.Door ?? play.WorldMouse);
                var leg=end-stop;
                Trace(stop,end,white,2);
                ArrowHead(end,leg.normalized,white,Mathf.Min(12,leg.magnitude*.5f));
                Dot(stop,12,ink);
                Dot(stop,10,clear.HasValue ? friendlyMark : enemyMark,true);
                return;
            }
            float y=Game.Map.Natural(p)+.2f;
            var a=OnScreen(p,y);
            DirectionArrow(a,(OnScreen(p+play.AimHeading,y)-a).normalized,white,68);
        }

        // Construction keeps its own pointer. These signs must never capture a drag.
        void DraftCounters()
        {
            if (WorksStrip) reserved.Add(WorkTools);
            reserved.Add(PlacementBox);
            reserved.Add(strip);
            foreach (var g in Units)
            {
                if (!CanMark(g) || !tracks[g.Id].Shown || !OnField(tracks[g.Id].Ground)) continue;
                if (g.Role!=Role.Mole && g!=play.Sappers && !g.UnderFire && !g.PinnedDown) continue;
                var p=tracks[g.Id].Anchor;
                var r=new Rect(p.x-24,p.y-13,48,26);
                if (!Clear(r) || Grow(r,16).Contains(mouse)) continue;
                Paint(r,ink);
                Paint(Grow(r,-2),g.UnderFire || g.PinnedDown ? white : friendlyMark);
                UnitSign(g.Stats,p,Signs.Large,ink);
                reserved.Add(r);
            }
        }

        static readonly Works[] workTools={Works.Trench,Works.MGNest,Works.Bunker,Works.Wire};
        internal static bool HasWorkTool(Works type) => System.Array.IndexOf(workTools,type)>=0;
        bool WorksStrip => HasWorkTool(play.Construction);
        float PlacementBottom => h-(play.Prefs.Stats.Enabled ? 42 : Edge);
        float PlacementWidth => 642*Tall(Letters.Body)/ReadingBody;
        Rect WorkTools
        {
            get
            {
                float width=workTools.Length*Mathf.Max(88,Length(Blueprint.Of(Works.MGNest).Name,Letters.Body,Type.Heavy)+Gap);
                float height=48+StripPitch;
                float x=Mathf.Max(Edge,(w-Side-width-Gap-PlacementWidth)*.5f);
                return new Rect(x,PlacementBottom-height,width,height);
            }
        }
        (float left,float right) PlacementLane => (WorksStrip?WorkTools.xMax+Gap:Edge,w-Side-Edge);
        Rect PlacementBox
        {
            get
            {
                var (left,right)=PlacementLane;
                float width=Mathf.Min(PlacementWidth,right-left), height=2*StripPitch+12;
                return new Rect(WorksStrip?left:(left+right-width)*.5f,PlacementBottom-height,width,height);
            }
        }

        void WorkChoices()
        {
            var row=WorkTools;
            TopPlate(row);
            float width=row.width/workTools.Length;
            for (int i=0;i<workTools.Length;i++)
            {
                var type=workTools[i];
                var plan=Blueprint.Of(type);
                var cell=new Rect(row.x+i*width,row.y,width,row.height);
                bool active=type==play.Construction;
                bool locked=active || play.BuildPending || play.Dragging;
                bool hot=Hitbox(cell,locked?Action.Block:Action.Blueprint,plan.Description,(int)type);
                if (hot && !locked)
                {
                    var quote=Game.CheckBuild(Game.Own,type);
                    if (!quote.Success && !plan.CanRefit) hint=quote.Error;
                    else if (play.Linking) hint=Join("Discard the draft · ",plan.Name);
                }
                if (active || hot) Paint(cell,active?Fade(friendlyMark,.16f):raised);
                TilePicture(PortraitIndex(plan.Picture,null),new Rect(cell.x+4,cell.y+3,width-8,39));
                Text(plan.Name,cell.center.x,cell.yMax-StripPitch*.5f-3,Letters.Body,active?friendlyMark:white,Type.Heavy,Align.Center);
                if (active) Block(cell.x,cell.yMax-3,width,3,friendlyMark);
            }
        }

        const float StripKey=56, StripName=92;
        float StripPitch => Mathf.Max(20,Tall(Letters.Body)+2);
        float StripKeyHeight => 2*StripPitch+8;
        // The strip as it was last drawn, with the room its text needed.
        Rect strip;
        float KeyRoom(string label) => Mathf.Max(StripKey,Length(label,Letters.Body,Type.Heavy)+2*Gap);
        readonly List<(Action command,int id,string icon,string label,string tip,bool active)> stripKeys=new();

        // It grows in steps, so a counting number doesn't move it. The keys stay where they are while there is room on
        // the left. A text wider than the lane goes on in more lines, upward, or over the keys
        // where the room beside them would cost it more than one line.
        (Rect box,Rect copy) FitStrip(Rect box,float beside,int rows,System.ReadOnlySpan<char> head,System.ReadOnlySpan<char> body,Type face)
        {
            var (left,right)=PlacementLane;
            float needed=beside+Mathf.Ceil(Mathf.Max(SpanLength(head,Letters.Body,Type.Heavy),SpanLength(body,Letters.Body,face)))+1;
            float width=Mathf.Min(right-left,box.width+StripKey*Mathf.Max(0,Mathf.Ceil((needed-box.width)/StripKey)));
            box.x=Mathf.Max(left,box.xMax-width);
            box.width=width;
            float keys=rows*StripKeyHeight, room=width-beside, wide=width-48-Gap;
            float lines=StripCopy(head,body,face,room), above=StripCopy(head,body,face,wide);
            bool over=room<Mathf.Max(LongestWord(head,Type.Heavy),LongestWord(body,face)) || lines>above+StripPitch;
            box.yMin=Mathf.Min(box.yMin,box.yMax-12-(over ? keys+above : lines));
            return (box,over ? new Rect(box.x+48,box.y+6,wide,above) : new Rect(box.x+48,box.y+6,room,box.height-12));
        }

        float StripCopy(System.ReadOnlySpan<char> head,System.ReadOnlySpan<char> body,Type face,float width,
            float x=0,float y=0,Color32 tint=default)
        {
            float first=WrappedCopy(head,width,x,y,tint,Letters.Body,StripPitch,Type.Heavy,true);
            return first+WrappedCopy(body,width,x,y+first,tint.a==0 ? default : paper,Letters.Body,StripPitch,face,true);
        }

        float LongestWord(System.ReadOnlySpan<char> text,Type type)
        {
            float longest=0;
            while (!text.IsEmpty)
            {
                int end=System.MemoryExtensions.IndexOf(text,' ');
                longest=Mathf.Max(longest,SpanLength(end<0 ? text : text.Slice(0,end),Letters.Body,type));
                text=end<0 ? default : text.Slice(end+1);
            }
            return longest;
        }

        void BuildStrip(Rect box,int length,System.ReadOnlySpan<char> quote,string danger)
        {
            var plan=play.Plan;
            stripKeys.Clear();
            void Key(string icon,string label,Action command,string tip,bool active=false,int id=0) =>
                stripKeys.Add((command,id,icon,label,tip,active));
            Key(null,"Cancel",Action.Back,play.BuildPending ?
                "Stop building. The last order is already on its way." : play.Linking ?
                "Right-click takes one point back" : "Right-click does the same");

            if (!play.BuildPending)
            {
                if (play.Craft==null) Key("regroup","Repeat",Action.RepeatBuild,"Build more than one",play.RepeatBuild);
                if (play.Construction==Works.Trench)
                {
                    if (play.Sappers!=null) Key("dig","Dig in",Action.DigIn,"A click digs them in right there",play.DiggingIn);
                    void Shape(TrenchShape shape,string label,string tip) =>
                        Key(null,label,Action.TrenchShape,tip,!play.DiggingIn && play.Shape==shape,(int)shape);
                    Shape(TrenchShape.Zigzag,"Zigzag","Zigzag · A blast can't sweep the whole trench");
                    Shape(TrenchShape.Straight,"Straight","Straight · The shortest line");
                    Shape(TrenchShape.Drawn,"Draw","Draw · Follows your hand");
                }
                else if (!plan.Line && !PlanningWatch) Key("target","Find site",Action.FindGround,"Goes to free ground near a base");
            }
            var (action,help)=PlacementGuide(length,cursorVisible:quote.IsEmpty && !play.OverHud);
            if (play.BuildPending) (action,help)=(WaitingForHost,"Your order has been sent");
            else if (!play.Dragging && !PlacementBlocked && play.PriorityMessage && play.Message!=null)
                help=play.Message;
            var (from,to)=PlacementLane;
            float beside=48+Gap+3, used=3;
            int rows=1;
            foreach (var item in stripKeys)
            {
                float across=KeyRoom(item.label);
                beside+=across;
                if (used+across>to-from) (used,rows)=(3,rows+1);
                used+=across;
            }
            bool more=play.BuildPending || play.PriorityMessage && play.Message!=null || !quote.IsEmpty ||
                play.OverHud && play.Dragging;
            string head=danger ?? action;
            System.ReadOnlySpan<char> body=quote.IsEmpty ? help : quote;
            var (face,single)=(Type.Book,false);
            if (!more)
            {
                (head,face)=(Upper(plan.Name),Type.Heavy);
                if (play.Craft!=null && play.OverHud) help=PlacementPrice(length);
                body=help;
                single=box.width-beside>=Length(help,Letters.Body,face)+Mathf.Max(StripName+24,Length(head,Letters.Body,Type.Heavy,.6f)+32);
            }
            var copy=new Rect(box.x+48,box.y,box.width-beside,box.height);
            if (!single) (box,copy)=FitStrip(box,beside,rows,head,body,face);
            strip=box;
            TopPlate(box);
            Hitbox(box,Action.Block);
            Sign(plan.Icon,new Vector2(box.x+25,copy.center.y),Signs.Middle,friendlyMark);
            float right=box.xMax-3, row=box.yMax-2-StripKeyHeight;
            foreach (var item in stripKeys)
            {
                float across=KeyRoom(item.label);
                if (right-across<box.x) (right,row)=(box.xMax-3,row-StripKeyHeight);
                StripButton(new Rect(right-=across,row,across,StripKeyHeight),item);
            }

            if (copy.Contains(mouse) && play.Prefs.Hints.Enabled) hint=Join(action," · ",help);
            if (!single)
            {
                StripCopy(head,body,face,copy.width,copy.x,copy.y,more && (PlacementBlocked || danger!=null)?white:white);
                return;
            }
            float size=Mathf.Max(StripName,copy.width-SpanLength(body,Letters.Body,face)-30);
            Text(head,copy.x,box.center.y,Letters.Body,white,Type.Heavy,spacing:.6f,max:size);
            Block(copy.x+size+10,box.y+10,Hairline,32,fieldRule);
            TextSpan(body,copy.x+size+24,box.center.y,Letters.Body,paper,face,Align.Left,0,copy.width-size-24);
        }

        void StripButton(Rect key,(Action command,int id,string icon,string label,string tip,bool active) item)
        {
            bool shape=item.command==Action.TrenchShape;
            bool over=Hitbox(key,item.command,item.tip,item.id);
            if (!shape) CommandState(key,over,item.active);
            else if (over) Paint(key,raised);
            var tint=shape ? item.active?white:paper : item.active?white:over?white:paper;
            var at=new Vector2(key.center.x,key.center.y-StripPitch*.5f);
            Text(item.label,at.x,at.y+StripPitch,Letters.Body,tint,Type.Heavy,Align.Center);
            if (shape)
            {
                var (first,last)=(TrenchShape)item.id switch {
                    TrenchShape.Zigzag => (-7,7), TrenchShape.Straight => (0,0), _ => (-7,-7) };
                Vector2 a=at+new Vector2(-5,first), b=at+new Vector2(5,last);
                Stroke(at+Vector2.left*15,a,3,tint);
                Stroke(a,b,3,tint);
                Stroke(b,at+Vector2.right*15,3,tint);
                if (item.active) Block(key.x+4,key.yMax-2,key.width-8,2,white);
                return;
            }
            if (item.command==Action.Back) Sign("close",at,Signs.Middle,tint);
            else Sign(item.icon,at,Signs.Middle,tint);
        }

        // The pointer can be far from a snapped end. Keep the whole projected
        // ribbon clear, including short bends and long legs between samples.
        readonly List<Vector2> screenLine=new(64);
        // Positive HUD y is below the site, clear of its roof.
        static readonly Vector2[] labelSides={ new(1,-1),new(-1,1),Vector2.up,Vector2.down,
            Vector2.right,Vector2.left,new(1,1),new(-1,-1) };
        int cursorSide=2;

        bool LineLabel(List<Vector2> path,Blueprint plan,Vector2 point,Rect bounds,float width,float height,
            ref int preferred,out Rect box,Rect site=default)
        {
            screenLine.Clear();
            if (path!=null)
                foreach (var p in path) screenLine.Add(SiteScreen(p,.1f));
            float scale=path is { Count:>0 } ? SiteScale(path[^1]) : SiteScale(play.BuildPoint);
            bool wall=path!=null && Battlefield.Solid(plan.Type);
            float radius=path==null ? 0 : plan.Width*.5f*scale+5;
            float rise=path==null || plan.Type==Works.Trench ? 0 :
                (wall ? Battlefield.WallHeight(plan.Type) : plan.Width)*scale;
            // Position the price at the actual footprint or the end of the drawn wall.
            // A previously clear slot at the mouse can be several buildings away.
            bool draft=site.width>0;
            float gap=Mathf.Max(24,radius+6);
            // Keep the full slot across frames. When it becomes blocked, move
            // to the nearest clear slot rather than flipping across the cut.
            box=default;
            Vector2 anchor=default;
            float best=float.PositiveInfinity;
            int chosen=-1;
            for (int attempt=-1;attempt<labelSides.Length*(draft?1:4);attempt++)
            {
                if (attempt==preferred) continue;
                int index=attempt<0 ? preferred : attempt;
                int direction=index%labelSides.Length, row=index/labelSides.Length;
                var side=labelSides[direction];
                float distance=gap+row*(height+12);
                var center=draft?site.center:point;
                float dx=draft?site.width*.5f+12:distance;
                float dy=draft?site.height*.5f+12:distance;
                float x=center.x+side.x*(dx+width*.5f)-width*.5f;
                float y=center.y+side.y*(dy+height*.5f)-height*.5f;
                var candidate=Snap(new Rect(Mathf.Clamp(x,bounds.x,bounds.xMax-width),
                    Mathf.Clamp(y,bounds.y,bounds.yMax-height),width,height));
                if (attempt<0) anchor=candidate.center;
                if (draft && !Grow(site,13).Overlaps(candidate)) continue;
                float travel=(candidate.center-anchor).sqrMagnitude;
                if (travel>=best || Grow(candidate,22).Contains(point) || !Clear(Grow(candidate,3))) continue;
                var margin=Grow(candidate,radius);
                margin.yMax+=rise;
                int i=screenLine.Count-1;
                while (i>0 && !SpanIn(margin,screenLine[i-1],screenLine[i],out _,out _)) i--;
                if (i>0) continue;
                chosen=index;
                best=travel;
                box=candidate;
                if (travel==0) break;
            }
            if (chosen<0) return false;
            preferred=chosen;
            return true;
        }

        Rect ReserveDraft(Blueprint plan)
        {
            void Plot(Vector2 point,float radius,float height=0)
            {
                var center=SiteScreen(point);
                float scale=SiteScale(point);
                float pad=radius*scale+12;
                reserved.Add(new Rect(center.x-pad,center.y-pad-height*scale,pad*2,pad*2+height*scale));
            }
            void Socket(TrenchEnd end)
            {
                if (!end.Attached) return;
                var (start,stop)=(SiteScreen(end.Point),SiteScreen(end.Sill));
                var low=Vector2.Min(start,stop);
                var high=Vector2.Max(start,stop);
                reserved.Add(Grow(Rect.MinMaxRect(low.x,low.y,high.x,high.y),Mathf.Max(16,.65f*SiteScale(end.Point))));
            }
            Socket(play.From);
            Socket(play.To);
            if (plan.Line)
            {
                var end=play.PreviewRoute is { Count:>0 } path ? path[^1] : play.BuildPoint;
                var point=SiteScreen(end,.1f);
                float half=Mathf.Max(12,plan.Width*.5f*SiteScale(end));
                return new Rect(point.x-half,point.y-half,2*half,2*half);
            }
            if (play.Conversion is {} house)
            {
                Plot(house.Center,Mathf.Max(house.Radius,plan.Radius),house.Height);
                return reserved[^1];
            }
            if (!play.UsingPlot && play.NearbyPlot is Vector2 plot) Plot(plot,plan.Radius);
            Vector2 min=Vector2.positiveInfinity,max=Vector2.negativeInfinity;
            bool ghost=play.View.GhostBounds(out var model);
            float roof=float.PositiveInfinity;
            for (int i=0;i<plan.Corners;i++)
            {
                var corner=plan.Corner(i,play.BuildPoint,play.BuildYaw);
                var projected=SiteScreen(corner,.3f);
                min=Vector2.Min(min,projected);
                max=Vector2.Max(max,projected);
                if (ghost && Place(corner.World(model.max.y),out var top)) roof=Mathf.Min(roof,top.y);
            }
            var footprint=Rect.MinMaxRect(min.x,min.y,max.x,max.y);
            // The ghost can obstruct a label, but only the ground outline anchors its price.
            min.y=Mathf.Min(min.y,roof);
            reserved.Add(Grow(Rect.MinMaxRect(min.x,min.y,max.x,max.y),5));
            return footprint;
        }

        string EndName(TrenchEnd end) => end.Planned ? Join("Planned ",end.Name) : end.Name;
        string DraftLink(Blueprint plan)
        {
            if (play.AccessLength>0)
                return Join(Phrase("{0} m trench to ",play.AccessLength),EndName(play.To),
                    Join("  ·  ~",ReportStamp(Game.BuildSeconds(Works.Trench,play.AccessLength,null,Vector2.positiveInfinity))));
            if (play.UsingPlot) return "Room here";
            if (!plan.Line || !play.From.Attached && !play.To.Attached) return null;
            if (play.From.Attached && play.To.Attached) return Join(EndName(play.From),"  →  ",EndName(play.To));
            return play.From.Attached ? Join("From ",EndName(play.From)) : Join("To ",EndName(play.To));
        }

        // During a drag the pair of lengths changes on nearly every frame.
        readonly char[] measurements=new char[96];
        System.ReadOnlySpan<char> DraftMeasure(Blueprint plan,int length)
        {
            int used=0;
            void Append(string value)
            {
                value.CopyTo(0,measurements,used,value.Length);
                used+=value.Length;
            }
            void Distance(float metres)
            {
                // A 2.99 m draft must still read short of a 3 m minimum.
                int tenths=Mathf.FloorToInt(Mathf.Max(0,metres)*10);
                Append(Number(tenths/10));
                Append(Phrase(".{0} m",tenths%10));
            }
            if (plan.Line)
            {
                if (length==0) return plan.Name;
                if (play.Linking && play.PreviewMetres-play.LiveMetres>.05f)
                {
                    Distance(play.LiveMetres);
                    Append(" · ");
                }
                Distance(play.PreviewMetres);
            }
            else
            {
                if (play.Conversion!=null && plan.Adaptable) return plan.ConversionLabel;
                float yaw=play.Conversion?.Yaw ?? play.BuildYaw;
                int bearing=Mathf.RoundToInt(Mathf.Repeat(yaw+(play.Front<0 ? 180 : 0),360))%360;
                Append(Phrase("{0}°",bearing));
                if (plan.Gun)
                    Append(Phrase("  ·  {0} m",(int)Person.RangeAgainstInfantry(Role.Line,true)));
            }
            return new System.ReadOnlySpan<char>(measurements,0,used);
        }

        System.ReadOnlySpan<char> BuildCursor(float bottom,int length,Color32 color,out string danger)
        {
            var plan=play.Plan;
            var title=play.Craft!=null ? plan.Name : DraftMeasure(plan,length);
            var (cost,staff)=PlacementCost(length);
            string price=cost==0 ? "Free" : plan.Line && length==0 ? Phrase("{0}/m",cost) : Number(cost);
            var at=play.PreviewRoute is { Count:>0 } route ? route[0] : play.Conversion?.Center ?? play.BuildPoint;
            string time=BuildEstimate(plan,play.PreviewMetres,at);
            bool blocked=PlacementBlocked;
            danger=blocked ? null : Game.Danger(Game.Own,at);
            string note=blocked ? play.Invalid : danger ?? DraftLink(plan) ?? (!play.LearningToBuild ? null :
                plan.Line ? "Drag from end to end · Right-click undoes" : "Hold and drag to turn it · Right-click stops");
            float mark=Cell(Signs.Small);
            float PriceRoom(string supplies,int people) => Length(supplies,Letters.Body,Type.Book)+(supplies=="Free" ? 0 : mark+2)+
                (people>0 ? Gap+mark+2+Length(Number(people),Letters.Body,Type.Book) : 0);
            float priceWidth=PriceRoom(price,staff);
            float titleWidth=SpanLength(title,Letters.Body,Type.Heavy);
            var craft=play.Craft;
            var (pair,missing)=craft==null ? default : CraftPrice;
            string rider=craft?.NameFor(Game.Own.Faction), fare=craft==null ? null : Number(pair.cost), ready=craft==null ? null : TimeLabel.Seconds(Skirmish.Duration(craft.Family));
            if (craft!=null)
            {
                titleWidth=Mathf.Max(titleWidth,Length(rider,Letters.Body,Type.Heavy));
                priceWidth=Mathf.Max(priceWidth,PriceRoom(fare,pair.staff));
            }
            float width=Mathf.Max(titleWidth+priceWidth+Mathf.Max(Length(time,Letters.Body,Type.Heavy),craft==null ? 0 : Length(ready,Letters.Body,Type.Heavy))+70,
                Mathf.Min(410,Length(note,Letters.Body,Type.Heavy)+(blocked ? 44 : 24)));
            float height=(note==null ? 34 : 55)+(craft==null ? 0 : 21);
            if (!companyHidden) reserved.Add(fieldControls);
            if (TrainingVisible) reserved.Add(TrainingBounds);
            if (Station!=null) reserved.Add(stationPanel);
            var site=ReserveDraft(plan);
            var bounds=Rect.MinMaxRect(8,objectiveBounds.yMax+VoteSpace+6,w-Side-8,bottom-8);
            var path=plan.Line ? play.PreviewRoute : play.AccessLength>0 ? play.AccessRoute : null;
            var line=play.AccessLength>0 ? Blueprint.Of(Works.Trench) : plan;
            if (bounds.width<width || bounds.height<height ||
                !LineLabel(path,line,mouse,bounds,width,height,ref cursorSide,out var pill,site))
            {
                // If the close-up fills the field, quote in the existing strip.
                string priceTime=Join("  ·  ",PlacementPrice(length),"  ·  ",time);
                if (title.Length+priceTime.Length>measurements.Length) return Join(title.ToString(),priceTime);
                title.CopyTo(measurements);
                priceTime.CopyTo(0,measurements,title.Length,priceTime.Length);
                return new System.ReadOnlySpan<char>(measurements,0,title.Length+priceTime.Length);
            }
            Debug.Assert(!pill.Contains(mouse) && pill.yMax<bottom && Clear(pill),"Draft quote overlaps the site or controls");
            var edge=Vector2.Min(site.max,Vector2.Max(site.min,pill.center));
            var pin=Vector2.Min(pill.max,Vector2.Max(pill.min,edge));
            Trace(edge,pin,color,1.5f);
            TopPlate(pill);
            Block(pill.x,pill.y+3,3,pill.height-6,color);
            float x=pill.x+12,y=pill.y+17;
            TextSpan(title,x,y,Letters.Body,white,Type.Heavy,Align.Left,0,titleWidth);
            float left=x+titleWidth+13;
            OrderPrice(left,y,price,staff,MissingResource.None,left+priceWidth);
            left+=priceWidth+13;
            Sign("clock",new Vector2(left+9,y),Signs.Small,muted);
            Text(time,left+21,y,Letters.Body,paper,Type.Heavy);
            if (craft!=null)
            {
                y+=21;
                Text(rider,x,y,Letters.Body,white,Type.Heavy);
                OrderPrice(x+titleWidth+13,y,fare,pair.staff,missing,x+titleWidth+13+priceWidth);
                Sign("clock",new Vector2(left+9,y),Signs.Small,muted);
                Text(ready,left+21,y,Letters.Body,paper,Type.Heavy);
            }
            if (note==null) return default;
            if (blocked) Sign("refuse",new Vector2(x+8,y+21),Signs.Small,white);
            Text(note,x+(blocked ? 20 : 0),y+21,Letters.Body,blocked || danger!=null ? white : friendlyMark,Type.Heavy,max:width-(blocked ? 44 : 24));
            return default;
        }

        // What to click next on the ground or the map. A button under the pointer says it itself.
        void Prompt(string text,Color32 tint)
        {
            if (play.OverHud && !chart.Contains(mouse) && play.Prefs.Hints.Enabled) return;
            Tag(text,ExpandedMap ? new Vector2(ToastAt.x,h-22) : ToastAt,tint,Letters.Body);
        }

        void Placement()
        {
            if (play.PickingPoint)
            {
                bool onMap=chart.Contains(mouse);
                if (onMap) hint=null;
                bool mini=onMap && !ExpandedMap;
                var view=onMap ? chart : FieldArea;
                bool hit=PointInPlay;
                var tint=white;
                string reach="Click the ground or the map · Right-click cancels";
                if (play.Mode==Tool.Land) reach="Click where to land · Right-click cancels";
                else if (play.Mode==Tool.FieldPoint && hit)
                {
                    var point=play.MissionPoint;
                    var job=Skirmish.FieldJob.Of(play.FieldChoice);
                    var error=fieldRefusal;
                    bool risk=job.Op==FieldOp.Trigger && Game.Mines.Danger(play.FieldCrew,point);
                    tint=error!=null || risk ? enemyMark : paper;
                    reach=Join(play.FieldCrew is { } crew && crew!=play.First ? Join(crew.Call," · ",job.Name) : job.Name," · ",error ?? (risk ? "Your own are too near · Click to set it off anyway" : "Click to confirm · Right-click cancels"));
                    if (job.Op==FieldOp.Salvage && error==null && Game.Salvage.Quote(play.FieldCrew,point) is { } salvage)
                        reach=Join(job.Name," · ",TimeLabel.Seconds(salvage.seconds),Phrase(" · +{0} supplies",salvage.supplies));
                    else if (job.Op==FieldOp.Capture && error==null && Game.CaptureQuote(play.FieldCrew,point) is { } claim)
                        reach=Join(claim.stats.OrderName(claim.equipment)," · ",CapturePrice(claim.stats,claim.equipment,claim.seconds));
                    else if (error==null && play.FieldCrew is Group worker)
                    {
                        int seconds=Game.FieldTime(worker,job.Op,point);
                        if (seconds>0) reach=Join(job.Name," · ",TimeLabel.Seconds(seconds)," · Click to confirm");
                    }
                    TargetMark(SupportScreen(point,onMap),tint,18);
                    if (job.Radius>0 && !mini) SupportRing(view,onMap,point,job.Radius,tint,true);
                }
                else if (play.Mode==Tool.DroneStrike && hit)
                {
                    int key=DiveTarget(out var aim);
                    var error=Game.DiveError(play.First,key,out bool danger);
                    tint=error!=null || danger ? enemyMark : white;
                    reach=error ?? (danger ? "Your own are too near · Click to dive anyway" : "Click to dive · You lose the drone");
                    if (key>=0)
                    {
                        var spot=SupportScreen(aim,onMap);
                        float radius=mini ? 8 : 16;
                        Brackets(new Rect(spot.x-radius,spot.y-radius,2*radius,2*radius),danger || error!=null ? enemyMark : white);
                        if (error==null && !mini) SupportRing(view,onMap,aim,BlastCharge.Drone.FragmentRadius,tint,true);
                    }
                }
                else if (play.Mode==Tool.Patrol && hit)
                {
                    var team=Game.Sections(Game.Viewer)[play.First.Id];
                    var point=play.MissionPoint;
                    var error=play.PatrolError(point);
                    tint=error!=null ? enemyMark : paper;
                    var order=error ?? (Game.BeyondRadio(play.First,point) ? "The crew moves closer first · Click to circle here" : "Click to circle here");
                    reach=Join(Metres(Vector2.Distance(team.Position,point))," · ",order);
                }
                else if (hit)
                {
                    var g=play.Gunner;
                    var point=play.MissionPoint;
                    string error=play.MissionError(point);
                    tint=MissionTint(error);
                    TargetMark(SupportScreen(point,onMap),tint,Profile.RocketBattery(g.Role) && !mini ? 10 : 24);
                    string order=error ?? (play.MissionSmoke ? "Click for smoke" :
                        play.MissionDanger(point) ? "Your own are too near · Click to fire anyway" :
                        Game.OffRange(g,point) ? "Moves into range first · Click to fire" : "Click to fire");
                    reach=error==null && !mini ? order :
                        Join(Metres(Vector2.Distance(g.Position,point))," · ",order);
                }
                Prompt(reach,tint);
                return;
            }
            if (play.Mode==Tool.Stage) { StagePointer(); return; }
            if (play.Mode==Tool.Rally)
            {
                string problem=play.OverHud ? null : play.Invalid;
                string aim="Click where new units should go";
                if (play.Arrival is Production job)
                {
                    var action=play.HoveredStructure is { Holdable:true } house ? Join("Enter ",house.Name) :
                        job.Mounted ? Join("Click to move · Shift-click to drop off · ",Shortcut(Action.Unload)," unload on arrival") :
                        job.Stats.Human ? "Click to move or enter a house" : "Click to move";
                    var fire=Skirmish.HasFireControl(job.Stats) ?
                        Join(" · ",Shortcut(Action.HoldFire),job.HoldFire ? " fire at will" : " hold fire") : null;
                    aim=Join(job.Name," · ",action,fire);
                }
                Prompt(Join(problem ?? aim,"    [Esc] Cancel"),problem==null ? white : paper);
                return;
            }
            var palette=PlacementBox;
            if (WorksStrip) WorkChoices();
            var plan=play.Plan;
            int length=play.OverHud ? 0 : play.PreviewLength;
            bool invalid=PlacementBlocked;
            var color=invalid?white:friendlyMark;
            if (!plan.Line && !play.OverHud && play.Conversion==null)
            {
                var center=play.BuildPoint;
                var front=Footprint.ToWorld(new Vector2(0,play.Front*plan.Depth*.5f),center,play.BuildYaw);
                float y=Game.Map.Natural(center)+.35f;
                var (a,b)=(OnScreen(center,y),OnScreen(front,y));
                // Only refusals need a second outline above obstructing roofs.
                if (invalid)
                {
                    var previous=plan.Corner(plan.Corners-1,center,play.BuildYaw);
                    bool visible=Place(previous.World(Game.Map.Natural(previous)+.3f),out var last);
                    for (int i=0;i<plan.Corners;i++)
                    {
                        var next=plan.Corner(i,center,play.BuildYaw);
                        bool seen=Place(next.World(Game.Map.Natural(next)+.3f),out var q);
                        if (visible && seen && SpanIn(FieldArea,last,q,out var start,out var end)) Trace(start,end,color,1.5f);
                        visible=seen;
                        last=q;
                    }
                    DirectionArrow(b,(b-a).normalized,color,42);
                }
                reserved.Add(Rect.MinMaxRect(Mathf.Min(a.x,b.x)-14,Mathf.Min(a.y,b.y)-14,
                    Mathf.Max(a.x,b.x)+14,Mathf.Max(a.y,b.y)+14));
                if (invalid && play.NearbyPlot is Vector2 plot && Project(plot.World(Game.Map.Natural(plot)+.4f),out var projected))
                {
                    float x=Mathf.Clamp(projected.x,32,w-Side-32);
                    float top=objectiveBounds.yMax+VoteSpace;
                    if (x+16>fieldControls.x && x-16<fieldControls.xMax) top=Mathf.Max(top,fieldControls.yMax);
                    if (TrainingVisible && x-16<TrainingBounds.xMax)
                        top=Mathf.Max(top,TrainingBounds.yMax);
                    var candidate=new Vector2(x,Mathf.Clamp(projected.y,top+18,palette.y-18));
                    if ((candidate-mouse).sqrMagnitude>56*56)
                    {
                        if ((candidate-projected).sqrMagnitude>36) DirectionArrow(candidate,(projected-candidate).normalized,friendlyMark,21);
                        reserved.Add(new Rect(candidate.x-16,candidate.y-16,32,32));
                        Dot(candidate,27,ink);
                        Dot(candidate,26,friendlyMark,true);
                        Sign("ack",candidate,Signs.Small,friendlyMark);
                        string offer=Phrase("Room here · {0} m",Mathf.CeilToInt(Vector2.Distance(plot,center)));
                        var label=TagBox(offer,candidate+Vector2.right*106,Letters.Body,FieldArea);
                        if (label.xMax>w-Side-14) label=TagBox(offer,candidate-Vector2.right*106,Letters.Body,FieldArea);
                        if (Clear(label) && !label.Contains(mouse))
                        {
                            Tag(offer,label.center,paper,Letters.Body);
                            reserved.Add(label);
                        }
                    }
                }
            }
            float ceiling=WorksStrip ? Mathf.Min(WorkTools.y,palette.y) : palette.y;
            string siteDanger=null;
            var quote=!play.OverHud && !play.BuildPending ? BuildCursor(ceiling,length,color,out siteDanger) : default;
            BuildStrip(palette,length,quote,quote.IsEmpty ? null : siteDanger);
        }
    }
}
