using System.Linq;
using UnityEngine;

namespace Siltline
{
    // Unit counters at field and district scale, and the steady anchor every unit
    // label hangs from. A unit's anchor is the centre of its people, smoothed
    // in world space and projected with this frame's camera, so marks follow
    // the view exactly and never bob with a walking soldier. Counters that
    // would overlap in the field gather above their men. On the map and in the
    // field from high up, neighbours of a kind share one sign instead.
    // Names and activity stay on hover, the roster and the unit card.
    public sealed partial class FieldHud
    {
        // Every sign over a unit, ours or theirs, near or far, in points of the design: a plate with a point below it.
        const float CounterWidth=40, PlateHeight=24, Tip=4;
        float SignUnit => Mathf.Min(unit,LargestUnit);
        internal Vector2 SignSize => new Vector2(CounterWidth,PlateHeight+Tip)*SignUnit;
        // Critically damped: a move between places starts gently and is 97% done in 150 ms.
        // Long moves are capped at a speed the eye can follow (14 px a frame at 60 Hz).
        const float Glide = .055f, GlideSpeed = 840;
        // Displacements are relative to the unit, so turning the camera never
        // makes a sign trail behind its subject.
        internal struct Seat
        {
            public Vector2 Offset,Target;
            public Vector2 Slip;       // from its own place to the free one beside it, seen from above
            public float Wait,Free,Seen,Width,Changed;
            public int Frame,Hops,Size;
            public bool Crowded;       // no free place for it within reach
        }

        internal struct Track
        {
            public Vector3 World;      // smoothed centre of the unit, lifted to chest height
            public float[] Influence;  // contribution of each member to the main body
            public float Rise;         // eased height of heads above the label point, in metres
            public Vector2 Ground, Anchor; // projected centre and preferred counter position
            public Vector2 Raw;        // projected centre before easing
            public Seat Seat;
            public bool Compact;
            // Whose sign this one shares, and whose face that sign wears. Its own when it stands alone.
            public int Lead, Face;
            public int Joins;          // one more than the unit it had to stand with for want of room, or 0
            public bool Alarmed => TakingFire || Incoming || Trouble.sign!=null || Fault!=default;
            public int LastHull, BodyStart, BodyEnd;
            public Rect Shape;         // its hull about Ground, in metres, kept for the wreck
            public Rect Rect;          // counter drawn this frame
            public int Reservation;
            public Rect Hull;
            public int Acknowledged, ReplyUntil;
            public (int order,OrderReply reply,float until) Failure;
            public float CasualtyUntil;
            public int FireUntil, HurtUntil, Wounded;
            public int LostSince;      // when the field first showed the vehicle lost, often before its report
            public (int serial,int at,int count) Damage;
            public bool TakingFire, Incoming;
            public string Heard;
            public (string text,string sign) Trouble;
            public (int at,float until) Warning;
            public (string drive,string wound) Fault;
            public bool Known, Shown, Picked, PlateVisible;
        }

        internal Track[] tracks = new Track[64];
        internal int[] stacks=new int[64],shown=new int[64];
        readonly System.Collections.Generic.List<(int id,float priority,float weight)> plateOrder=new(64);
        readonly System.Collections.Generic.Dictionary<int,Seat> enemySeats=new();
        int[] counterColumns=new int[32];
        (int id,int next)[] counterPairs=new (int,int)[3*64+1];
        int trackedFrame = -1;
        internal int shownCount;
        readonly System.Collections.Generic.List<int> crowd=new();
        bool districtTracks;
        float frameDt,plateTime;
        // Blend ground routes and building labels into the distant view.
        float wideness;
        // Enemy reports merged by screen position, rebuilt each frame.
        internal struct EnemyCluster
        {
            public Vector2 At,Origin;
            public int Side, Count, Age, First, Visible, SeenMen, MarkKey;
            public bool Showing;
            // A man in a house, over his window. The rest is what his sign says.
            public bool InWindow,Firing,Low,Struck;
            public Rect Plate,Hull,Clock;
            public Role? Kind;
            public int Anchor;

            internal bool Contains(Vector2 p)
            {
                return Grow(Plate,InWindow?5:3).Contains(p);
            }

            internal bool CanTarget(Vector2 p) => Visible>0 && Contains(p);

            internal void Add(int key,int age,bool seen,bool held=false)
            {
                // Reports arrive sorted by key. A different man can be the freshest
                // live target each tick without moving the whole sign to his window.
                if (Count==0 || !Showing && (seen || held)) MarkKey=key;
                Showing|=seen || held;
                // Keep the anchor fixed, but prefer a visible report for the icon and source.
                bool live=Visible>0;
                if (Count==0 || (seen==live ? age<Age : seen))
                {
                    First=key;
                    Age=age;
                }
                ++Count;
                if (seen) ++Visible;
            }
        }
        int[] contactKeys = new int[256], contactOrder = new int[256];
        internal int contactCount,drawnEnemies;
        internal EnemyCluster[] enemies = new EnemyCluster[256];
        // Letters drawn on counters and the unit under the pointer, for the player checks.
        internal int counterGlyphs;
        string counterHint;

        // Share the friendly display positions across the field and both maps.
        // Keep detached people even when the unit centre is outside the view.
        readonly System.Collections.Generic.List<(Group group,int index,Vector3 point,bool picked,bool apart)> memberMarks=new(64);
        Vector3[] memberPoints=new Vector3[8];
        readonly System.Collections.Generic.List<Rect> bodies=new(128);

        // A leader can be the one left behind. Only search for the most
        // central mobile member when the squad actually spans a large gap.
        Vector2 SquadCore(System.ReadOnlySpan<PersonReport> reports,Vector2 core)
        {
            static bool Mobile(in PersonReport person) => person.OnField && person.Condition!=Condition.Unable;

            // Add each distance to both candidates in the original roster order.
            System.Span<float> costs=stackalloc float[reports.Length];
            costs.Clear();
            float best=float.PositiveInfinity;
            for (int i=0;i<reports.Length;i++)
            {
                if (!Mobile(reports[i])) continue;
                var candidate=memberPoints[i].Ground();
                for (int j=i+1;j<reports.Length;j++)
                {
                    if (!Mobile(reports[j])) continue;
                    float distance=Vector2.Distance(candidate,memberPoints[j].Ground());
                    costs[i]+=distance;
                    costs[j]+=distance;
                }
                if (costs[i]>=best) continue;
                best=costs[i];
                core=candidate;
            }
            return core;
        }

        Vector3 Centre(Group g,ref Track track)
        {
            var reports=g.Reports;
            int n=reports.Length;
            Vector3 sum = Vector3.zero;
            float count = 0;
            bool human=g.Stats.Human;
            bool picked=human && track.Picked;
            bool squad=human && n>1 && g.Party<0 && g.Ready;
            var core=squad ? play.View.Anchor(g).Ground() : default;
            if (n>memberPoints.Length) memberPoints=new Vector3[Mathf.NextPowerOfTwo(n)];
            bool spread=false;
            for (int i=0;i<n;i++)
            {
                if (!reports[i].OnField) continue;
                memberPoints[i]=play.View.Member(g,i);
                if (squad && !spread && (memberPoints[i].Ground()-core).sqrMagnitude>9*9) spread=true;
            }
            if (spread) core=SquadCore(reports,core);
            bool fresh=!track.Known;
            if (squad && track.Influence?.Length!=n)
            {
                track.Influence=new float[n];
                fresh=true;
            }
            else if (squad && fresh) System.Array.Clear(track.Influence,0,n);
            for (int i = 0; i < n; ++i)
            {
                if (!reports[i].OnField) continue;
                var point=memberPoints[i];
                // Beyond even the outer station of a six-person line. Don't
                // let one distant member drag the plate off the main body.
                bool apart=spread && (point.Ground()-core).sqrMagnitude>9*9;
                if (picked || apart) memberMarks.Add((g,i,point,picked,apart));
                // The badge switches immediately, but dropping a whole member
                // in one frame would jerk this unit and every clustered neighbour.
                float weight=1;
                if (squad)
                {
                    float target=apart?0:1;
                    weight=fresh ? target : Mathf.MoveTowards(track.Influence[i],target,frameDt*1.5f);
                    track.Influence[i]=weight;
                }
                sum += point*weight;
                count += weight;
            }
            if (count == 0) return play.View.Anchor(g);
            return sum/count+Vector3.up*1.05f;
        }

        // Screen point in HUD units, false behind the lens.
        bool Place(Vector3 world,out Vector2 at)
        {
            Vector3 p = play.Rig.Lens.WorldToScreenPoint(world);
            at = ToHud(p);
            return p.z > 0;
        }

        // Project the same oriented box used to pick the vehicle.
        Rect HullBounds(Transform body,Bounds hull)
        {
            var lens=play.Rig.Lens;
            var local=body.localToWorldMatrix;
            var e=hull.extents;
            if (!lens.orthographic)
            {
                var min=Vector2.positiveInfinity;
                var max=Vector2.negativeInfinity;
                for (int i=0;i<8;i++)
                {
                    var offset=new Vector3((i&1)==0?-e.x:e.x,(i&2)==0?-e.y:e.y,(i&4)==0?-e.z:e.z);
                    if (!Place(local.MultiplyPoint3x4(hull.center+offset),out var corner)) continue;
                    min=Vector2.Min(min,corner);
                    max=Vector2.Max(max,corner);
                }
                if (min.x<=max.x) return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
            }
            var axes=lens.worldToCameraMatrix*local;
            float Radius(int row) => Mathf.Abs(axes[row,0])*e.x+Mathf.Abs(axes[row,1])*e.y+Mathf.Abs(axes[row,2])*e.z;
            var half=new Vector2(Radius(0),Radius(1))*(h*.5f/lens.orthographicSize);
            Place(local.MultiplyPoint3x4(hull.center),out var center);
            return new Rect(center-half,half*2);
        }

        void ClearTracking()
        {
            System.Array.Clear(tracks,0,tracks.Length);
            System.Array.Clear(buildChecks,0,buildChecks.Length);
            System.Array.Clear(recruitChecks,0,recruitChecks.Length);
            System.Array.Clear(exitChecks,0,exitChecks.Length);
            slots.Clear();
            structureLines.Clear();
            memberMarks.Clear();
            movePlaces.Clear();
            moveFeet.Clear();
            System.Array.Clear(moveBadges,0,moveBadges.Length);
            enemySeats.Clear();
        }

        // Once per rendered frame: smooth each unit's centre, project it, and
        // lay out the counters at the current zoom.
        void TrackUnits()
        {
            flightLabels.Clear();
            int frame = Time.frameCount;
            frameDt = frame == trackedFrame ? 0 : Mathf.Clamp(Time.deltaTime,0,.1f);
            plateTime+=frameDt;
            trackedFrame = frame;
            labelFrame = frame;
            TrimSlots();
            wideness = play.Rig.Wideness;
            bodies.Clear();
            memberMarks.Clear();
            var units = Units;
            int count = play.View.VisibleGroups;
            fromAbove=!ExpandedMap && play.Rig.Span>=AboveUnits;
            signDepth=Depth(play.Rig.Span);
            bool switchMap=districtTracks!=DistrictOpen;
            districtTracks=DistrictOpen;
            if (tracks.Length < units.Count)
            {
                int size = Mathf.NextPowerOfTwo(units.Count);
                System.Array.Resize(ref tracks,size);
                System.Array.Resize(ref stacks,size);
                System.Array.Resize(ref shown,size);
            }
            // The chart can include new roster entries before their models arrive.
            // Rebuild on every canvas pass, even a second pass in the same frame.
            float now=FilmTime.Now;
            Frame.Each((h:this,now,switchMap),units.Count,static (x,id) => x.h.ReadUnit(id,x.now,x.switchMap),static (x,id) => Frame.Of(x.h.Units[id]));
            foreach (var g in play.Selection)
                if ((uint)g.Id<(uint)units.Count && units[g.Id]==g) tracks[g.Id].Picked=true;
            float settle = 1-Mathf.Exp(-14*frameDt);
            float up = 1-Mathf.Exp(-4*frameDt), down = 1-Mathf.Exp(-2*frameDt);
            shownCount = 0;
            Frame.Each((h:this,settle,up,down),count,static (x,id) => x.h.TrackUnit(id,x.settle,x.up,x.down),
                static (x,id) => Frame.Of(x.h.Units[id]));
        }

        internal void ReadUnit(int id,float now,bool switchMap)
        {
            ref var track=ref tracks[id];
            track.Picked=false;
            track.Damage=default;
            track.Incoming=false;
            track.Heard=null;
            var unit=Units[id];
            bool fire=unit.UnderFire || unit.FireFrom!=0;
            if (fire && !track.TakingFire) track.FireUntil=Game.Ticks+4*Production.TicksPerSecond;
            if (unit.Wounded>track.Wounded)
            {
                track.HurtUntil=Game.Ticks+4*Production.TicksPerSecond;
                track.CasualtyUntil=now+play.Prefs.ReadingSeconds(CasualtyLabel(unit),unit.Call)+NewsFade;
            }
            track.TakingFire=fire;
            track.Fault=VehicleFault(unit);
            var trouble=UnitTrouble(unit,fire);
            if (trouble!=track.Trouble)
            {
                track.Trouble=trouble;
                track.Warning=(unit.ReportedAt,trouble.sign is "litter" or "pinned" or "ammo" ?
                    now+play.Prefs.ReadingSeconds(trouble.text,unit.Call)+NewsFade : float.PositiveInfinity);
            }
            track.Wounded=unit.Wounded;
            if (switchMap) track.Seat=default;
            track.PlateVisible=false;
            if (!unit.Stats.Human && track.LastHull>unit.Hull) track.HurtUntil=Game.Ticks+4*Production.TicksPerSecond;
            track.LastHull=unit.Hull;
        }

        void TrackUnit(int id,float settle,float up,float down)
        {
            ref var t = ref tracks[id];
            var g = Units[id];
            if (!OnMap(g)) { t.Known = t.Shown = false; return; }
            bool lost=!g.Stats.Human && (g.LostAt>=0 || Game.FriendlyMotion(g,0,1).Health is Condition.Dead or Condition.Unable);
            t.LostSince=!lost ? 0 : t.LostSince>0 ? t.LostSince : Mathf.Max(1,Game.Ticks);
            bool wreck=lost && t.Known;
            var centre=wreck ? t.World : Centre(g,ref t);
            bool fresh = !t.Known || (t.World-centre).sqrMagnitude > 64;
            t.World = fresh ? centre : Vector3.Lerp(t.World,centre,settle);
            t.Known = true;
            if (t.Acknowledged!=g.Acknowledged)
            {
                t.Acknowledged=g.Acknowledged;
                t.ReplyUntil=g.Issued>0 ? g.ReceivedAt+Production.TicksPerSecond*3 : 0;
            }
            if (DistrictOpen)
            {
                t.Shown=t.PlateVisible=false;
                return;
            }
            t.Hull=default;
            bool following=t.Shown && !fresh;
            var previous=t.Raw;
            var last=t.Ground;
            t.Shown = Place(t.World,out t.Ground) && t.Ground.x > -60 && t.Ground.x < w+60 && t.Ground.y > -60 && t.Ground.y < h+60;
            if (t.World.Equals(centre)) t.Raw=t.Ground;
            else Place(centre,out t.Raw);
            // When the unit brakes the smoothed centre still has momentum.
            // Limit the point carrying the badge and its stem, at both zoom levels.
            var projected=t.Ground;
            if (following && t.Shown)
            {
                float motion=Vector2.Distance(previous,t.Raw);
                t.Ground=Vector2.MoveTowards(last,projected,motion+LabelTravel);
                Debug.Assert((Vector2.Distance(last,t.Ground)-motion)*Scale<=1.001f,"Badge drifted while the unit slowed");
            }
            t.Anchor=t.Ground;
            t.BodyStart=t.BodyEnd=bodies.Count;
            if (fromAbove && signDepth>=1)
            {
                if (t.Shown) shown[shownCount++]=id;
                return;
            }
            // Heads near the label point lift the label above them, eased
            // in metres so it follows the zoom exactly but never bobs.
            float rise = 0;
            float perMetre=h/Mathf.Max(1,play.Rig.SpanAt(t.World));
            float labelHeight=g.Stats.Human?1.1f:2.6f;
            var label=t.Ground;
            bool visible=t.Shown && Place(t.World+Vector3.up*labelHeight,out label);
            label+=t.Ground-projected;
            if (visible && g.Stats.Human)
            {
                var reports=g.Reports;
                for (int i = 0; i < reports.Length; ++i)
                {
                    if (!reports[i].OnField || !Place(memberPoints[i]+Vector3.up*1.92f,out var head)) continue;
                    float radius=Mathf.Max(5,.65f*perMetre);
                    if (!fromAbove) bodies.Add(new Rect(head.x-radius,head.y-2,radius*2,2*perMetre+7));
                    // A soft edge, so a soldier walking into the window lifts the label gradually.
                    float weight = Mathf.Clamp01((76-Mathf.Abs(head.x-label.x))/24);
                    if (weight > 0 && (t.Picked || label.y-head.y < 132)) rise = Mathf.Max(rise,weight*(label.y-head.y)/perMetre);
                }
            }
            t.BodyEnd=bodies.Count;
            float eased=Mathf.Lerp(t.Rise,rise,rise>t.Rise?up:down);
            t.Rise = fresh ? rise : Mathf.MoveTowards(t.Rise,eased,LabelTravel/perMetre);
            if (!t.Shown) return;
            // Wideness reaches one at only 62 m. Vehicles and men are still
            // visible there, so the stem stays until the survey takes over.
            float top=visible?label.y-Mathf.Max(t.Rise,rise)*perMetre:t.Ground.y;
            if (!wreck && !g.Stats.Human && play.View.VehicleHull(g,out var body,out var hull))
            {
                t.Hull=HullBounds(body,hull);
                top=t.Hull.y;
                t.Anchor.x=t.Hull.center.x;
                t.Shape=new Rect((t.Hull.position-t.Ground)/perMetre,t.Hull.size/perMetre);
                if (!fromAbove) bodies.Add(t.Hull);
            }
            else if (!g.Stats.Human && !fresh && t.Shape.width>0)
            {
                // The model can leave the live list before the wreck is
                // visible. Keep the same hull through that handoff.
                t.Hull=new Rect(t.Ground+t.Shape.position*perMetre,t.Shape.size*perMetre);
                top=t.Hull.y;
                t.Anchor.x=t.Hull.center.x;
            }
            t.Anchor.y=Mathf.Min(t.Ground.y-34,top-28);
            if (!wreck && g.Stats.MountedGun && g.Vehicle?.Plates is { } plates)
                t.Anchor.y=Mathf.Min(t.Anchor.y,OverFlash(g,plates,perMetre)-SignSize.y*.5f);
            if (fromAbove) t.Anchor=Vector2.Lerp(t.Anchor,t.Ground,signDepth);
            shown[shownCount++] = id;
        }

        // The top of a roof gun's flash when it fires away from the viewer, where it reaches highest in the picture.
        // Below that the gunner's fire shows free of the sign, and the sign keeps still while he turns.
        float OverFlash(Group g,VehiclePlates plates,float perMetre)
        {
            var away=play.Rig.Lens.transform.up.Ground().normalized;
            var muzzle=g.Reports[0].Facing*plates.Pivot.x+away*(plates.Cradle.x+plates.Barrel);
            Place(play.View.Member(g,0)+muzzle.World(plates.Cradle.y),out var tip);
            return tip.y-play.View.Effects.FlashWidth(g.Stats.MainWeapon)*perMetre;
        }

        float LabelTravel => Mathf.Min(1,24*frameDt)/Scale;

        Rect CounterBody(Vector2 center) => SignAt(center,SignSize);

        void UnitPlate(Rect r,Color32 edge,bool hot=false)
        {
            float deep=Tip*SignUnit;
            r.height-=deep;
            var tint=hot?smokeHot:smoke;
            Plate(r,tint,edge);
            Vector2 tip=new(r.center.x,r.yMax+deep), left=new(tip.x-deep,r.yMax), right=new(tip.x+deep,r.yMax);
            Quad(left,right,tip,tip,tint,default);
            Stroke(left,tip,1/Scale,edge);
            Stroke(tip,right,1/Scale,edge);
        }

        internal Rect HealthLine(Rect sign) => new(sign.x+Corner,sign.yMax-Tip*SignUnit-3,sign.width-2*Corner,2);

        // What it is, how many there are, and once it is less than whole, how much is left of it.
        void Badge(Rect r,string sign,string count,Color32 face,Color32 edge,bool hot=false,float whole=1,bool hurt=false)
        {
            UnitPlate(r,edge,hot);
            float foot=r.yMax-Tip*SignUnit, y=(r.y+foot)*.5f, words=count==null ? 0 : Length(count,Letters.Small)+1;
            float x=r.center.x-words*.5f;
            Sign(sign,new Vector2(x,y),Signs.Small,face);
            if (count!=null) Text(count,x+Cell(Signs.Small)*.5f+1,y,Letters.Small,face);
            if (whole<1) Line(HealthLine(r),whole,hurt);
        }

        bool CounterHit(Rect area,Group g) =>
            Hitbox(area,ExpandedMap?Action.Group:Action.Unit,null,g.Id,play.NumberSelects(g)?g.Number:null);

        // Higher than this a unit is smaller than its sign. From here on the field is read like the open map, with the same
        // signs in the same places. Over the next stretch they come down onto their units.
        const float AboveUnits=150, SignsSettled=300;
        static float Depth(float span) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(AboveUnits,SignsSettled,span));
        bool fromAbove;
        float signDepth;
        internal bool SeenFromAbove => fromAbove || DistrictOpen;
        // The corner map is laid out in between and keeps its own places.
        bool OverGround => fromAbove && insetStart<0;
        bool Large => ExpandedMap || OverGround;
        Vector2 Spot(Vector2 p) => SupportScreen(p,!OverGround);
        bool Sees(Vector2 p) => OverGround ? OnField(p) && SignFrame.Contains(p) : chart.Contains(p);
        Rect SignFrame => OverGround ? Rect.MinMaxRect(3,RailTop,FieldArea.xMax-3,h-27) : MapSignFrame;

        void MeasureSigns()
        {
            if (DistrictOpen) signDepth=Depth(h*DistrictWindow.width/chart.width);
        }

        // The strength of one squad, or how many units share the sign.
        internal string SignCount(Group g,int together) => together>1 ? Phrase("×{0}",together) : g.Stats.Human ? Number(g.Present) : null;

        // Every unit in view stands where it is. Neighbours of a kind whose signs would cover each other share one with
        // their number. The rest make room beside, and where there is none left they stand with the nearest sign.
        void LayOutUnits()
        {
            MeasureSigns();
            if (DistrictOpen)
            {
                shownCount=0;
                foreach (var g in Units)
                {
                    ref var t=ref tracks[g.Id];
                    t.Shown=OnMap(g) && chart.Contains(MapPoint(g.Position));
                    if (!t.Shown) continue;
                    t.Ground=t.Anchor=MapPoint(g.Position);
                    shown[shownCount++]=g.Id;
                }
            }
            crowd.Clear();
            for (int pass=0;pass<2;pass++)
                for (int k=0;k<shownCount;k++)
                {
                    int id=shown[k];
                    ref var t=ref tracks[id];
                    t.PlateVisible=false;
                    t.Joins=0;
                    // A lost vehicle belongs to the picture. The map has none, and reports it for a moment.
                    if (t.Picked!=(pass==0) || !Sees(t.Ground) || t.LostSince>0 && !t.Picked && (fromAbove || !JustLost(id))) continue;
                    crowd.Add(id);
                }
            int first=firstSign=reserved.Count;
            for (int attempt=0;;attempt++)
            {
                shownCount=0;
                foreach (int id in crowd) Gather(id);
                bool room=true;
                // Whoever can stay where he is does. Only then do the others look for room.
                for (int k=0;k<shownCount;k++) SeatSign(shown[k],k,true,false);
                for (int k=0;k<shownCount;k++) room&=tracks[shown[k]].PlateVisible || SeatSign(shown[k],k,false,attempt==3);
                if (room || attempt==3) break;
                reserved.RemoveRange(first,reserved.Count-first);
                ClearReservationIndex();
            }
            signSpots.Clear();
            for (int k=0;k<shownCount;k++)
            {
                ref var t=ref tracks[shown[k]];
                if (t.PlateVisible) t.Rect=GlideSign(ref t.Seat,t.Ground,t.Reservation);
            }
            foreach (int id in crowd)
            {
                ref var t=ref tracks[id];
                t.Compact=true;
                if (t.Lead==id) continue;
                // On the way down they stay together until there is room for each.
                t.Joins=t.Lead+1;
                TakeSign(id,plateTime);
            }
        }

        // Whoever leaves the stack later walks out from under its sign.
        void TakeSign(int id,float joined)
        {
            ref var t=ref tracks[id];
            ref var lead=ref tracks[t.Lead];
            var offset=lead.Rect.center-t.Ground;
            t.Rect=lead.Rect;
            t.Seat=new Seat { Offset=offset,Target=offset,Frame=labelFrame,Seen=plateTime,Changed=joined,Hops=t.Seat.Hops,Width=lead.Seat.Width };
            t.PlateVisible=lead.PlateVisible;
            t.Compact=lead.Compact;
        }

        void Gather(int id)
        {
            ref var t=ref tracks[id];
            int lead=t.Joins>0 ? tracks[t.Joins-1].Lead : -1;
            var size=SignSize;
            for (int k=0;k<shownCount && lead<0;k++)
            {
                ref var other=ref tracks[shown[k]];
                if (other.Picked!=t.Picked || Units[shown[k]].Stats.Family!=Units[id].Stats.Family) continue;
                // Those who already share a sign don't part over a few steps.
                float reach=t.Lead==shown[k] ? 1.2f : 1;
                var d=t.Ground-other.Ground;
                if (Mathf.Abs(d.x)<size.x*reach && Mathf.Abs(d.y)<size.y*reach) lead=shown[k];
            }
            if (lead<0)
            {
                t.Lead=t.Face=id;
                stacks[id]=1;
                shown[shownCount++]=id;
                return;
            }
            StandWith(id,lead);
        }

        void StandWith(int id,int lead)
        {
            tracks[id].Lead=lead;
            ++stacks[lead];
            // The one who needs the player most shows his face, and close by the one under the pointer.
            if (Need(id)>Need(tracks[lead].Face)) tracks[lead].Face=id;

            int Need(int unit)
            {
                ref var u=ref tracks[unit];
                var g=Units[unit];
                return !SeenFromAbove && play.Hovered==g ? 4 : u.TakingFire || u.Incoming || g.PinnedDown || Game.Ticks<u.HurtUntil ? 3 :
                    u.Trouble.text!=null || u.Fault!=default || OrderProblem(g) ? 2 : g.Pending ? 1 : 0;
            }
        }

        bool SeatSign(int id,int placed,bool staying,bool last)
        {
            ref var t=ref tracks[id];
            t.PlateVisible=false;
            var size=SignSize;
            if (!(staying ? Stays(ref t.Seat,t.Anchor,size,out var area) : Settle(ref t.Seat,t.Anchor,size,out area)))
            {
                if (staying) return true;
                if (placed>0 && !last)
                {
                    int near=-1;
                    float best=float.PositiveInfinity;
                    for (int k=0;k<placed;k++)
                    {
                        ref var other=ref tracks[shown[k]];
                        float d=(other.Ground-t.Ground).sqrMagnitude+(other.Picked==t.Picked ? 0 : w*w);
                        if (d<best && other.PlateVisible) { best=d; near=shown[k]; }
                    }
                    if (near>=0)
                    {
                        foreach (int mate in crowd) if (tracks[mate].Lead==id) tracks[mate].Joins=near+1;
                        return false;
                    }
                }
                // Everything here is taken. A sign half behind another still beats a unit nobody sees.
                if (!Clear(area,panelsOnly:true)) return true;
            }
            t.PlateVisible=true;
            t.Reservation=reserved.Count;
            reserved.Add(Grow(area,1));
            t.Seat.Target=area.center-t.Ground;
            return true;
        }

        static Rect SignAt(Vector2 middle,Vector2 size) => new(middle-size*.5f,size);
        bool RoomFor(Rect r) => SignFrame is var frame && frame.Contains(r.min) && frame.Contains(r.max) && Clear(r);
        bool FreshSeat(in Seat seat) => seat.Frame==0 || seat.Frame<labelFrame-1;

        // Whoever had to step aside keeps that place while it is free, and goes home once home has been free for a moment.
        bool Stays(ref Seat seat,Vector2 home,Vector2 size,out Rect place)
        {
            place=default;
            if (FreshSeat(seat)) return false;
            if (seat.Slip!=default)
            {
                if (!RoomFor(Grow(SignAt(home,size),3))) seat.Free=0;
                else if (seat.Free==0) seat.Free=plateTime;
                else if (plateTime-seat.Free>.5f) { seat.Free=0; seat.Slip=default; }
            }
            return RoomFor(place=SignAt(home+seat.Slip,size));
        }

        // The nearest room to where the sign stands, or to its own place. Only a crowd sends it further than its width and a half.
        bool Settle(ref Seat seat,Vector2 home,Vector2 size,out Rect place)
        {
            float reach=size.x;
            bool fresh=FreshSeat(seat);
            if (fresh) seat.Slip=default;
            var was=seat.Slip;
            seat.Free=0;
            place=FitMapGrid(home+was,size.x,size.y,SignFrame,reach*1.5f);
            if (!Clear(place) || (place.center-home).sqrMagnitude>9*reach*reach) place=FitMapGrid(home,size.x,size.y,SignFrame,reach*3);
            if (!Clear(place)) return false;
            seat.Slip=place.center-home;
            if (!fresh && (seat.Slip-was).sqrMagnitude>1 && seat.Offset==seat.Target) ++seat.Hops;
            return true;
        }

        // Signs walk to a new place. The wheel itself never makes them jump, and on the way
        // they pass nobody: where another sign stands or is about to, the step reaches as far as the free ground behind it.
        readonly System.Collections.Generic.List<Rect> signSpots=new(64);
        int firstSign;
        Rect GlideSign(ref Seat seat,Vector2 ground,int own)
        {
            var size=SignSize;
            if (FreshSeat(seat)) seat.Offset=seat.Target;
            else
            {
                var way=seat.Target-seat.Offset;
                float left=way.magnitude;
                seat.Offset=left<.25f ? seat.Target : seat.Offset+way*(Mathf.Min(left*(1-Mathf.Exp(-14*frameDt)),10/Scale)/left);
            }
            seat.Frame=labelFrame;
            seat.Seen=plateTime;
            seat.Width=size.x;
            seat.Size=0;
            Rect Whole(Vector2 at) => SignAt(ground+at,size);
            bool Meets(Rect r)
            {
                foreach (var other in signSpots) if (other.Overlaps(r)) return true;
                for (int i=firstSign;i<reserved.Count;i++) if (i!=own && reserved[i].Overlaps(r)) return true;
                return false;
            }
            var from=seat.Offset;
            for (int step=1;step<=8 && Meets(Whole(seat.Offset));step++) seat.Offset=Vector2.Lerp(from,seat.Target,step/8f);
            var place=Whole(seat.Offset);
            signSpots.Add(place);
            return place;
        }

        // One corner for what the unit has to say. Its words are on the card and under the pointer.
        string CornerNote(Group g)
        {
            var (drive,wound)=tracks[g.Id].Fault;
            return SignalBadge(g) ?? (drive!=null ? "damage" : wound!=null ? "wounded" : g.Pending ? "radio" : Received(g) ? "ack" : null);
        }

        void CornerSign(Group g,Rect r)
        {
            string sign=CornerNote(g);
            if (sign==null) return;
            float cell=Cell(Signs.Small);
            var p=new Vector2(r.xMax-2,r.y);
            Plate(SignAt(p,Vector2.one*(cell+2)),smoke,rim);
            Sign(sign,p,Signs.Small,sign=="ack" ? friendlyMark : white);
        }

        // From above one sign stands for the enemies of a kind whose signs would cover each other.
        ref EnemyCluster GatheredReport(int side,Role? kind,Vector2 q)
        {
            var reach=Vector2.Lerp(new Vector2(ReportSpacing,50),SignSize,signDepth);
            for (int i=0;i<contactLayout.count;i++)
            {
                ref var other=ref enemies[i];
                if (other.Side==side && other.Kind==kind && Mathf.Abs(other.At.x-q.x)<reach.x && Mathf.Abs(other.At.y-q.y)<reach.y) return ref other;
            }
            int m=contactLayout.count++;
            enemies[m]=new EnemyCluster { At=q,Side=side,Kind=kind,Anchor=m };
            return ref enemies[m];
        }

        void LayOutContacts()
        {
            MeasureSigns();
            int count=CollectContacts();
            // Whoever is in sight takes his place before an old report does.
            for (int pass=0;pass<4;pass++)
                for (int i=0;i<count;i++)
                {
                    ref var cluster=ref enemies[i];
                    if (cluster.Showing!=(pass<2) || cluster.Plate.width>0 || !Sees(cluster.Origin)) continue;
                    var c=play.Picture[cluster.Showing?cluster.MarkKey:cluster.First];
                    var size=SignSize;
                    var home=DistrictOpen ? cluster.Origin :
                        Vector2.Lerp(OverContact(cluster,c)-Vector2.up*(size.y*.5f),cluster.Origin,signDepth);
                    enemySeats.TryGetValue(cluster.MarkKey,out var seat);
                    if (pass%2==0 ? !Stays(ref seat,home,size,out var area) :
                        !Settle(ref seat,home,size,out area) && !Clear(area,panelsOnly:true)) continue;
                    reserved.Add(Grow(area,1));
                    seat.Target=area.center-cluster.Origin;
                    cluster.Plate=GlideSign(ref seat,cluster.Origin,reserved.Count-1);
                    enemySeats[cluster.MarkKey]=seat;
                }
            for (int i=0;i<count;i++)
                if (enemies[i] is { Plate: { width:>0 } plate } cluster && !plate.Contains(cluster.Origin) &&
                    (plate.center-Vector2.Lerp(OverContact(cluster,play.Picture[cluster.First]),cluster.Origin,signDepth)).magnitude>plate.height)
                    ContactStem(cluster.Origin,Nearest(plate,cluster.Origin));
        }

        // How old a report is stands beside its sign where nothing else does. From high up the hollow, fading sign says it.
        void ContactClocks()
        {
            if (signDepth>=1) return;
            for (int i=0;i<drawnEnemies;i++)
            {
                ref var cluster=ref enemies[i];
                if (cluster.Showing || cluster.Plate.width==0) continue;
                float width=StampWidth(ReportStamp(ReportAge(play.Picture[cluster.First].At)));
                var clock=new Rect(cluster.Plate.center.x-width*.5f,cluster.Plate.yMax+1,width,ClockTall);
                if (!Fits()) clock.y=cluster.Plate.y-ClockTall-1;
                if (!Fits()) continue;
                reserved.Add(clock);
                cluster.Clock=clock;

                bool Fits() => SignFrame.Contains(clock.min) && SignFrame.Contains(clock.max) && Clear(clock);
            }
        }

        void IndexCounter(int id,int column,int columns,ref int used)
        {
            for (int c=Mathf.Max(0,column-1);c<=column+1 && c<columns;c++)
            {
                counterPairs[++used]=(id,counterColumns[c]);
                counterColumns[c]=used;
            }
        }

        Rect Snap(Rect r) => new Rect(Mathf.Round(r.x*Scale)/Scale,Mathf.Round(r.y*Scale)/Scale,r.width,r.height);

        internal static Rect Grow(Rect r,float by) => new Rect(r.x-by,r.y-by,r.width+by*2,r.height+by*2);

        bool CoversCutaway(Rect sign)
        {
            foreach (var room in openHouses) if (room.floor.Overlaps(sign)) return true;
            return false;
        }

        static Vector2 Nearest(Rect box,Vector2 p) =>
            new(Mathf.Clamp(p.x,box.x,box.xMax),Mathf.Clamp(p.y,box.y,box.yMax));

        Vector2 StemStart(Vector2 start,Vector2 end,Rect hull)
        {
            if (hull.width>0) start=Vector2.MoveTowards(end,Nearest(hull,end),40/Scale);
            foreach (var room in openHouses)
            {
                if (!SpanIn(room.floor,start,end,out _,out var exit)) continue;
                start=exit;
                Debug.Assert(!Grow(room.floor,-1).Contains(start),"Leader crosses an open room");
            }
            return start;
        }

        // A shared row above the open floor keeps the sign on the same
        // building, even when the house caption sits beyond a side corner.
        void AboveRoom(Vector2 at,ref Vector2 anchor,float halfHeight)
        {
            foreach (var room in openHouses)
                if (room.house.Contains(at) || room.house.BesideDoor(at))
                {
                    anchor.y=Mathf.Min(anchor.y,room.floor.y-halfHeight-9);
                    return;
                }
        }

        static readonly Vector2[] nearby={
            Vector2.zero, new(0,-.4f), new(-.42f,0), new(.42f,0), new(0,.4f),
            new(0,-.87f), new(-.55f,-.73f), new(.55f,-.73f),
            new(-.94f,0), new(.94f,0),
            new(-.8f,.59f), new(.8f,.59f), new(0,.94f), new(0,-1), new(0,1)
        };
        int fixedMarks;

        // The gutters outside the HUD are dead ends. Even the smallest mark must
        // approach the roster and the inset from the field side.
        Rect SignBounds => Rect.MinMaxRect(0,RailTop,FieldArea.xMax,h-24);

        // A roof can reach right up to the score. Project onto a free edge of
        // the room or the panel, never through a second panel to its far side.
        Vector2 KeepOnField(Rect area,Vector2 ground)
        {
            var origin=area.position;
            var frame=Grow(SignBounds,-5);
            area.x=Mathf.Clamp(area.x,frame.x,frame.xMax-area.width);
            area.y=Mathf.Clamp(area.y,frame.y,frame.yMax-area.height);
            var box=Grow(area,4);
            if (Clear(box,panelsOnly:true) && !CoversCutaway(box)) return area.position-origin;

            float best=float.PositiveInfinity;
            Vector2 next=area.position;
            void Try(float x,float y)
            {
                var r=new Rect(x,y,area.width,area.height);
                float distance=(r.position-area.position).sqrMagnitude;
                if (distance>=best || !frame.Contains(r.min) || r.xMax>frame.xMax || r.yMax>frame.yMax) return;
                var clear=Grow(r,4);
                if (!Clear(clear,panelsOnly:true) || CoversCutaway(clear)) return;
                best=distance;
                next=r.position;
            }
            void Beside(Rect obstacle)
            {
                if (!box.Overlaps(obstacle)) return;
                var r=Grow(obstacle,5);
                Try(r.x-area.width,area.y);
                Try(r.xMax,area.y);
                Try(area.x,r.y-area.height);
                Try(area.x,r.yMax);
            }
            foreach (var panel in fieldPanels) Beside(panel);
            // A roof can run up to the score. Check the corners shared
            // by a house edge and a panel as well as each side on its own.
            foreach (var room in openHouses)
            {
                var floor=Grow(room.floor,5);
                if (floor.x>=area.xMax || floor.xMax<=area.x || floor.y-area.yMax>10 || floor.yMax<area.y) continue;
                Beside(room.floor);
                float y=Mathf.Clamp(ground.y-area.height,frame.y,frame.yMax-area.height);
                Try(floor.x-area.width,y);
                Try(floor.xMax,y);
                foreach (var panel in fieldPanels)
                {
                    if (!panel.Overlaps(box)) continue;
                    Try(floor.x-area.width,panel.yMax+5);
                    Try(floor.xMax,panel.yMax+5);
                }
            }
            return next-origin;
        }

        // Both sizes share one point over the unit. Only the clearance
        // changes when the sign contracts, never its reference point.
        bool SeatPlate(ref Seat seat,Vector2 ground,Vector2 home,Rect full,Rect small,float width,
            bool hold,float weight,out Rect mark,bool passing=false,int owner=-1)
        {
            bool fresh=seat.Frame==0 || plateTime-seat.Seen>1;
            float dt=seat.Frame==labelFrame ? 0 : frameDt;
            var frame=Grow(SignBounds,-3);
            var lift=home-ground;
            if (fresh) seat=new Seat { Hops=seat.Hops,Width=width };
            seat.Frame=labelFrame;
            seat.Seen=plateTime;
            seat.Crowded=false;
            // Keep the displacement from the ground point. On entry the edge
            // correction belongs to the search, never to the unit itself.
            var start=fresh ? KeepOnField(full,ground) : seat.Offset-lift;
            int size=seat.Size;

            Rect Box(int form,Vector2 offset)
            {
                var box=form==0 ? full : small;
                box.position+=offset;
                return box;
            }
            bool OnGround(Rect box) => frame.Contains(box.min) && frame.Contains(box.max) &&
                Clear(Grow(box,2),panelsOnly:true) && !CoversCutaway(box);
            bool Fits(int form,Vector2 offset,float clearance=0)
            {
                var box=Grow(Box(form,offset),clearance);
                if (!OnGround(box)) return false;
                if (owner>=0 && CoversMember(tracks[owner],box)) return false;
                for (int i=fixedMarks;i<reserved.Count;i++) if (reserved[i].Overlaps(box)) return false;
                return true;
            }
            if (size>0)
            {
                if (!Fits(0,start,10)) seat.Free=0;
                else if ((seat.Free+=dt)>=5) size=0;
            }

            // A clear seat travels with the unit. Search only on arrival or collision.
            bool clear=!fresh && Fits(size,start);
            if (hold || clear && start.sqrMagnitude<1) seat.Wait=0;
            else seat.Wait+=dt;
            var next=start;
            int chosen=size;
            // Follow the lower edge before the hull reaches it. Waiting for
            // a collision would pin the sign to the side of the room.
            if (passing && !hold && start.y<0 && Fits(size,new(start.x,0)))
                next.y=0;
            else if (clear)
            {
                if (!hold && seat.Wait>=.5f && Fits(0,Vector2.zero,3) &&
                    Fits(size,Vector2.MoveTowards(start,Vector2.zero,10/Scale))) next=Vector2.zero;
            }
            else
            {
                float best=float.PositiveInfinity;
                int last=seat.Changed>0 && plateTime-seat.Changed<1 ? size : 1;
                var safe=fresh ? start : KeepOnField(full,ground);
                for (int form=size;form<=last;form++)
                {
                    var r=Box(form,Vector2.zero);
                    // No further than the drawn sign may stand from its unit, or it would pull at its neighbour for good.
                    float reach=(form==0 ? width : Mathf.Min(width,small.width))-Hairline;
                    void Try(Vector2 offset)
                    {
                        if ((offset-safe).sqrMagnitude>reach*reach) return;
                        var shift=offset-start;
                        float score=shift.sqrMagnitude;
                        if (score>=best || !Fits(form,offset)) return;
                        if (fresh && !Clear(Grow(Box(form,offset),3))) score+=width*width*.34f;
                        if (score>=best) return;
                        best=score;
                        next=offset;
                        chosen=form;
                    }
                    // Changing shape must never discard a usable centre.
                    Try(start);
                    if (best==0) break;
                    Try(safe);
                    var search=Grow(Box(form,start),reach);
                    void Beside(Rect obstacle)
                    {
                        if (!search.Overlaps(obstacle)) return;
                        Try(new(obstacle.x-r.xMax-1,start.y));
                        Try(new(obstacle.xMax-r.x+1,start.y));
                        Try(new(start.x,obstacle.y-r.yMax-1));
                        Try(new(start.x,obstacle.yMax-r.y+1));
                    }
                    for (int i=fixedMarks;i<reserved.Count;i++) Beside(reserved[i]);
                    foreach (var panel in fieldPanels) Beside(Grow(panel,2));
                    if (fresh || float.IsPositiveInfinity(best))
                        foreach (var d in nearby) Try(safe+d*reach);
                    // Prefer a smaller shape only if it saves a move. A clear
                    // sign never shrinks just because the pointer went away.
                    if (!float.IsPositiveInfinity(best) && weight*AboveUnits>=play.Rig.Span) break;
                }
                seat.Crowded=float.IsPositiveInfinity(best);
                if (seat.Crowded) next=safe;
                if (!fresh && seat.Wait>=.5f && seat.Target==seat.Offset) ++seat.Hops;
                seat.Wait=0;
            }

            // The solver picks a destination, never a new instantaneous position.
            // Limit only the displacement relative to the projected unit.
            float span=chosen==0 ? width : Mathf.Min(width,small.width);
            float travel=Mathf.Min(10/Scale,Mathf.Min(seat.Width,span)*.82f*dt);
            var step=fresh ? next : Vector2.MoveTowards(start,next,travel);
            var footprint=Box(chosen,step);
            if (!OnGround(footprint))
            {
                step+=KeepOnField(footprint,ground);
                if (!OnGround(Box(chosen,step)))
                {
                    mark=default;
                    return false;
                }
            }
            mark=Box(chosen,step);
            // Two signs that touch part by themselves. Deeper than that one covers the other.
            seat.Crowded|=!Fits(chosen,step,-10);
            if (chosen!=seat.Size) { seat.Free=0; seat.Changed=plateTime; }
            seat.Size=chosen;
            seat.Width=span;
            seat.Offset=lift+step;
            seat.Target=lift+next;
            return true;
        }

        internal static float Attention(DeskUpdate kind,float distanceSquared,float confidence=1)
        {
            float danger=(1f+CommandPost.Severity(kind))/(1+CommandPost.Severity(DeskUpdate.HeadquartersLost));
            return danger*confidence/(1+distanceSquared);
        }

        float PointerDistanceSquared(Vector2 at) => 4*(at-mouse).sqrMagnitude/(w*w+h*h);

        // The first seconds after a vehicle is lost belong to the picture. The alert row and the map report it meanwhile.
        const int LossTicks=3*Production.TicksPerSecond;
        bool JustLost(int unit) => (uint)unit<(uint)tracks.Length && tracks[unit].LostSince>0 && Game.Ticks-tracks[unit].LostSince<LossTicks;

        // One place carries one sign, for whoever needs the player most. Pointing there tells the rest.
        const float PlaceReach=56;
        bool PlaceTaken(Vector2 place,float reach=PlaceReach)
        {
            for (int k=0;k<shownCount;k++)
                if (tracks[shown[k]] is { PlateVisible:true } t && (t.Ground-place).sqrMagnitude<reach*reach) return true;
            return false;
        }

        // In those seconds nobody is out yet, whatever the roll says.
        bool LeavesWreck(Vector2 at)
        {
            for (int k=0;k<shownCount;k++) if (JustLost(shown[k]) && tracks[shown[k]].Hull.Contains(at)) return true;
            return false;
        }

        void ReserveCounters()
        {
            int contacts=CollectContacts();
            plateOrder.Clear();
            // Signs stand clear of a wreck.
            for (int k=0;k<shownCount;k++)
                if (tracks[shown[k]] is { LostSince:>0, Hull: { width:>0 } hull }) reserved.Add(hull);
            // A contact and an own unit compete for the same space. In a tie
            // the original report order is stable as the pointer moves past.
            void Queue(int id,int tier,float weight)
            {
                // Place selected signs top down so the upper crew never crosses the lower one.
                float rank=tier==0 ? Mathf.Clamp01(tracks[id].Anchor.y/h)-1 : tier-weight;
                int i=plateOrder.Count;
                plateOrder.Add(default);
                while (i>0 && plateOrder[i-1].priority>rank) { plateOrder[i]=plateOrder[i-1]; --i; }
                plateOrder[i]=(id,rank,weight);
            }
            for (int k=0;k<shownCount;k++)
            {
                int id=shown[k];
                ref var t=ref tracks[id];
                var danger=Game.Ticks<t.HurtUntil ? DeskUpdate.ManDown :
                    t.TakingFire || t.Incoming || Units[id].PinnedDown ? DeskUpdate.UnderFire : DeskUpdate.None;
                // Whoever stands with another looks for a place of his own once all the others have theirs.
                Queue(id,t.Picked && t.Joins==0?0:t.Picked || danger!=DeskUpdate.None?1:t.Joins>0?4:2,
                    Attention(danger,play.Hovered==Units[id]?0:PointerDistanceSquared(t.Ground)));
            }
            for (int i=0;i<contacts;i++)
            {
                ref var contact=ref enemies[i];
                bool live=contact.Showing;
                float confidence=live?1:Laws.ReportChance(play.Picture[contact.First],Game.Ticks,Laws.MarkerRadius);
                Queue(~i,live?2:3,Attention(DeskUpdate.None,PointerDistanceSquared(contact.Origin),confidence));
            }
            Frame.Each(this,plateOrder.Count,static (h,i) => h.ReservePlate(h.plateOrder[i].id,h.plateOrder[i].weight),
                static (h,i) => h.plateOrder[i].id is var id && id>=0 ? Frame.Of(h.Units[id]) : ContactAt(h.play.Picture[h.enemies[~id].First]));
            crowd.Clear();
            int signs=0;
            for (int k=0;k<shownCount;k++)
                if (tracks[shown[k]].Joins>0) crowd.Add(shown[k]);
                else shown[signs++]=shown[k];
            shownCount=signs;
            SeparateCounters();
            foreach (int id in crowd) TakeSign(id,tracks[id].Seat.Changed);
            Frame.Each(this,shownCount,static (h,i) => h.DrawStem(h.shown[i]),static (h,i) => Frame.Of(h.Units[h.shown[i]]));
        }

        // The nearest of our signs already in place, among those picked or among the others.
        int SignBeside(int id,bool full)
        {
            ref var t=ref tracks[id];
            int near=-1;
            float best=float.PositiveInfinity;
            for (int k=0;k<shownCount;k++)
            {
                ref var other=ref tracks[shown[k]];
                if (shown[k]==id || !other.PlateVisible || other.Picked!=t.Picked || full && other.Compact || other.LostSince>0) continue;
                float d=(other.Ground+other.Seat.Offset-t.Ground).sqrMagnitude;
                if (d>9*SignSize.x*SignSize.x) continue;
                // The company it already keeps, then its own kind.
                if (t.Joins==0 || tracks[t.Joins-1].Lead!=shown[k]) d*=Units[shown[k]].Stats.Family==Units[id].Stats.Family ? 2 : 4;
                if (d<best) { best=d; near=shown[k]; }
            }
            return near;
        }

        bool CoversMember(in Track track,Rect box)
        {
            for (int i=track.BodyStart;i<track.BodyEnd;i++)
                if (bodies[i].Overlaps(box)) return true;
            return false;
        }

        void ReservePlate(int id,float weight)
        {
            if (id<0) { ReserveEnemy(~id,weight); return; }
            ref var t=ref tracks[id];
            t.PlateVisible=false;
            int joined=t.Joins;
            t.Joins=0;
            t.Lead=t.Face=id;
            stacks[id]=1;
            var g=Units[id];
            bool asked=t.Picked || Lit(g);
            if (t.LostSince>0 && (!asked || JustLost(id))) return;
            // The men who got out stand together. Each has a sign of his own once he is hurt or away from the others.
            if (g.Stats==Profile.Crewman && !asked && LeavesWreck(t.Ground)) return;
            if (g.Stats==Profile.Crewman && !asked && g.Wounded==0 &&
                PlaceTaken(t.Ground,t.Seat.Frame>0 && t.Seat.Frame>=labelFrame-1 ? PlaceReach*.7f : PlaceReach)) return;
            AboveRoom(t.World.Ground(),ref t.Anchor,SignSize.y*.5f);
            var body=CounterBody(t.Anchor);
            float width=body.width;
            var area=CounterArea(g,body,reserveReply:true);
            bool passing=false;
            // A passing hull can fit under the room even when the empty
            // space above its sign reserved for a reply cannot.
            if (t.Hull.width>0 && !t.Picked)
                foreach (var room in openHouses)
                {
                    var r=room.floor;
                    if (t.Ground.y<=r.yMax || body.center.y<=r.center.y) continue;
                    var actual=CounterArea(g,body);
                    float gap=Mathf.Max(0,Mathf.Max(r.x-actual.xMax,actual.x-r.xMax)-width);
                    float lower=Mathf.Max(0,r.yMax+5-actual.y-gap*.5f);
                    if (actual.yMax+lower>t.Ground.y || r.yMax+5<=area.y+gap*.5f) continue;
                    t.Anchor.y+=lower;
                    body.y+=lower;
                    area=actual;
                    area.y+=lower;
                    passing=true;
                }
            if (!OnField(t.Ground)) return;
            bool keepSize=t.Picked || t.Alarmed || g.Pending;
            if (joined>0)
            {
                t.Joins=joined;
                if (plateTime-t.Seat.Changed<1 && SignBeside(id,keepSize) is >=0 and var host && host==tracks[joined-1].Lead)
                {
                    t.Joins=host+1;
                    StandWith(id,host);
                    return;
                }
                t.Joins=0;
                t.Seat=new Seat { Hops=t.Seat.Hops };
            }
            // Short of room a sign gives up the space kept for a reply. Its size stays.
            var small=keepSize ? CounterArea(g,body) : body;
            if (!SeatPlate(ref t.Seat,t.Ground,t.Anchor,area,small,
                width,t.LostSince>0,weight,out area,passing,id)) return;
            if (t.Seat.Crowded && t.LostSince==0 && SignBeside(id,keepSize) is >=0 and var near)
            {
                t.Seat.Changed=plateTime;
                t.Joins=near+1;
                StandWith(id,near);
                return;
            }
            t.Compact=t.Seat.Size!=0 && !keepSize;
            t.Rect=CounterBody(t.Ground+t.Seat.Offset);
            area=t.Compact ? t.Rect : CounterArea(g,t.Rect);
            t.Reservation=reserved.Count;
            reserved.Add(Grow(area,4));
            t.PlateVisible=true;
        }

        // The destination may be clear while the gliding, resizing badge isn't.
        // Share the shortest correction so neither unit has to jump past the other.
        void SeparateCounters()
        {
            bool Move(ref Track t,Vector2 by)
            {
                var center=t.Rect.center;
                var at=t.Anchor+Vector2.ClampMagnitude(center+by-t.Anchor,t.Rect.width-Hairline);
                if (at==center) return false;
                var bounds=reserved[t.Reservation];
                bounds.position+=at-center;
                if (CoversMember(t,bounds) || !Clear(bounds,panelsOnly:true) || CoversCutaway(bounds) ||
                    !SignBounds.Contains(bounds.min) || !SignBounds.Contains(bounds.max)) return false;
                if (t.Seat.Offset==t.Seat.Target) t.Seat.Target=at-t.Ground;
                t.Rect.center=at;
                t.Seat.Offset=at-t.Ground;
                reserved[t.Reservation]=bounds;
                if (t.Reservation<indexedRects) IndexReservation(t.Reservation);
                return true;
            }
            // A correction can propagate along the whole row.
            for (int pass=0;pass<shownCount;pass++)
            {
                bool moved=false;
                for (int i=0;i<shownCount;i++)
                {
                    ref var a=ref tracks[shown[i]];
                    if (!a.PlateVisible) continue;
                    if (pass==0 && (a.Rect.center-a.Anchor).sqrMagnitude>a.Rect.width*a.Rect.width)
                        moved|=Move(ref a,Vector2.zero);
                    for (int j=0;j<i;j++)
                    {
                        ref var b=ref tracks[shown[j]];
                        if (!b.PlateVisible || !a.Rect.Overlaps(b.Rect)) continue;
                        var d=a.Rect.center-b.Rect.center;
                        var reach=(a.Rect.size+b.Rect.size)*.5f;
                        float x=reach.x-Mathf.Abs(d.x), y=reach.y-Mathf.Abs(d.y);
                        var shift=x<y ? new Vector2(Mathf.Sign(d.x)*(x+Hairline),0) :
                            new Vector2(0,Mathf.Sign(d.y)*(y+Hairline));
                        bool first=Move(ref a,shift*.5f);
                        bool second=Move(ref b,first ? -shift*.5f : -shift);
                        if (first && !second) Move(ref a,shift*.5f);
                        moved|=first || second;
                    }
                }
                if (!moved) break;
            }
        }

        void DrawStem(int id)
        {
            ref var t=ref tracks[id];
            if (!t.PlateVisible) return;
            var g=Units[id];
            if (g.FireFrom!=0) ReserveFire(g.FireFrom,reserved[t.Reservation]);
            if (Mathf.Abs(t.Rect.center.x-t.Anchor.x)<t.Rect.width*.5f &&
                Mathf.Abs(t.Rect.center.y-t.Anchor.y)<t.Rect.height*.5f) return;
            var end=Nearest(t.Rect,t.Ground);
            var start=StemStart(t.Ground,end,t.Hull);
            // A base keeps its badge free of the lines from its yard.
            if (SeenFromAbove && homeBadge.Contains(start) && SpanIn(homeBadge,start,end,out _,out var edge)) start=edge;
            float length=(end-start).magnitude;
            if (length<3) return;
            // Seen from above the line alone says where a crowded unit really is.
            if (SeenFromAbove) Dot(start,5,ink);
            else if (!t.Picked && (play.Dragging || g!=play.Hovered))
            {
                float fade=Mathf.Clamp01(length*Scale/SignSize.y);
                Stroke(start,end,Mathf.Max(1,1/Scale),Fade(paper,.5f*fade));
                return;
            }
            Stroke(start,end,3,shadow);
            Stroke(start,end,Mathf.Max(1.5f,1/Scale),paper);
        }

        void Counters()
        {
            counterHint = null;
            int drawn = glyphs;
            // Include the displayed order receipt without taking clicks from the ground above it.
            Frame.Each(this,shownCount,static (h,k) => h.UnitCounter(h.shown[k]),static (h,k) => Frame.Of(h.Units[h.shown[k]]));
            opacity = 1;
            counterGlyphs += glyphs-drawn;
        }

        void UnitCounter(int id)
        {
            ref var t = ref tracks[id];
            if (!t.PlateVisible || rollBox.Overlaps(t.Rect)) return;
            var g = Units[t.Face];
            var hit=Grow(t.Compact ? t.Rect : CounterArea(g,t.Rect),3);
            Debug.Assert(!CoversCutaway(t.Rect),"Unit sign obscures the fight inside the house");
            bool over=CounterHit(hit,g);
            UnitFace(g,t.Rect,stacks[id],t.Picked,over || !play.Dragging && Lit(g));
            CornerSign(g,t.Rect);
            if (!t.Compact || SeenFromAbove && (t.Picked || over)) ContactTab(g,t.Rect);
            if (over) hint=counterHint=tracks[g.Id].Heard ?? (stacks[id]>1 ?
                Join(g.Call," · ",Phrase("{0} units here",stacks[id])," · Double-click: all of this kind on screen") :
                DistrictOpen ? OrderInfo(g) : Join(g.Call," · ",FieldLayer==MapLayer.Supply && g.ReportedSupply.capacity>0 ?
                UnitStores(g) : FaultText(g) ?? TaskLine(g,w-Side-120,out _),ReachHint));
        }

        // Only the last radio report can change the marks. Seat two can also be a medic or copilot.
        (string drive,string wound) VehicleFault(Group g)
        {
            if (!g.HasReports || g.ReportedAt<0 || g.LostAt>=0 || !g.Damaged) return default;
            ref readonly var crew=ref g.Reports[0].Crew;
            return (crew.GearBroken ? crew.Report(g.Stats) : crew.Disabled ? "Cab disabled" : null,
                crew.GunnerHurt ? Join(VehicleCrew.Station(g.Role,1)," hurt") : null);
        }

        string FaultText(Group g)
        {
            var (drive,wound)=tracks[g.Id].Fault;
            return drive!=null && wound!=null ? Join(drive," · ",wound) : drive ?? wound;
        }

        void FaultMarks(Group g,Vector2 first)
        {
            var (drive,wound)=tracks[g.Id].Fault;
            if (drive!=null) Mark("damage");
            if (wound!=null) Mark("wounded");
            void Mark(string sign)
            {
                Sign(sign,first,Signs.Small,white);
                first.x+=Cell(Signs.Small)+2;
            }
        }

        // Fire has a bearing arrow. The drive mark already shows the fault.
        internal string SignalBadge(Group g) => tracks[g.Id].Trouble.sign is "bearing" or "damage" ? null : tracks[g.Id].Trouble.sign;

        bool Received(Group g) => !DistrictOpen && Game.Ticks<tracks[g.Id].ReplyUntil &&
            g.Reply==OrderReply.Acknowledged && g.Issued>0;

        // The sign in the corner reaches out of the plate. Keep its room before an order arrives.
        internal Rect CounterArea(Group g,Rect body,bool reserveReply=false)
        {
            if (!reserveReply && CornerNote(g)==null) return body;
            float half=Cell(Signs.Small)*.5f;
            body.yMin-=half;
            body.xMax+=half;
            return body;
        }

        internal static Vector2 MapBearing(int i)
        {
            var v=Group.Bearing(i);
            return new Vector2(v.x,-v.y);
        }

        Vector2 FireDirection(int i)
        {
            if (DistrictOpen) return MapBearing(i);
            var v=Group.Bearing(i);
            return new Vector2(Vector2.Dot(v,play.Rig.Right),-Vector2.Dot(v,play.Rig.North));
        }

        static (Vector2 a,Vector2 b) ArrowBase(Vector2 tip,Vector2 dir)
        {
            var wing=Vector2.Perpendicular(dir)*5;
            var neck=tip+dir*9;
            return (neck-wing,neck+wing);
        }

        void FireArrow(Vector2 tip,Vector2 dir)
        {
            var (a,b)=ArrowBase(tip,dir);
            Quad(a,b,tip,tip,enemyMark,default);
        }

        // Start beyond the padded reservation, including the near wing at an oblique angle.
        internal static (Vector2 tip,Rect area,Vector2 slide) FireMarker(Rect plate,Vector2 dir)
        {
            var (a,b)=ArrowBase(Vector2.zero,dir);
            var min=Vector2.Min(Vector2.zero,Vector2.Min(a,b));
            var max=Vector2.Max(Vector2.zero,Vector2.Max(a,b));
            var area=Grow(new Rect(min,max-min),3.5f);
            float x=Mathf.Abs(dir.x)/(plate.width*.5f+(dir.x>0?-area.xMin:area.xMax));
            float y=Mathf.Abs(dir.y)/(plate.height*.5f+(dir.y>0?-area.yMin:area.yMax));
            var tip=plate.center+dir*(1/Mathf.Max(x,y)+1);
            area.position+=tip;
            return (tip,area,x>y ? Vector2.up*(plate.height*.4f) : Vector2.right*(plate.width*.4f));
        }

        void ReserveFire(byte mask,Rect plate)
        {
            for (int i=0;mask!=0;mask>>=1,i++)
            {
                if ((mask&1)==0) continue;
                var dir=FireDirection(i);
                var (tip,area,slide)=FireMarker(plate,dir);
                var bounds=DistrictOpen?chart:FieldArea;
                for (int lane=0;lane<3;lane++)
                {
                    var offset=lane==0?Vector2.zero:lane==1?slide:-slide;
                    var box=new Rect(area.position+offset,area.size);
                    if (!bounds.Contains(box.min) || !bounds.Contains(box.max) || !Clear(box)) continue;
                    reserved.Add(box);
                    FireArrow(tip+offset,dir);
                    break;
                }
            }
        }

        internal static float HullShare(Group g) => Mathf.Clamp01((float)g.Hull/Mathf.Max(1,g.Durability));

        void UnitFace(Group g,Rect r,int together,bool picked,bool hot)
        {
            ref var t=ref tracks[g.Id];
            Badge(r,g.Stats.Sign,SignCount(g,together),g.Ready?white:muted,
                t.TakingFire || g.PinnedDown?enemyMark:hot?white:Cued(g)?Color32.Lerp(rim,friendlyMark,Beat):picked || t.Heard!=null?rimLit:rim,hot,Health(g),Hurt(g));
        }

        // The bearing already shows incoming fire. Keep the brief casualty count
        // on the simulation clock so zooming never repeats it.
        void ContactTab(Group g,Rect counter)
        {
            ref var t=ref tracks[g.Id];
            string title=MissileHalt(g) ?? StopReason(g);
            if (g.Wounded>0 && Game.Ticks<t.HurtUntil)
                title=title==null ? CasualtyLabel(g) : Join(CasualtyLabel(g)," · ",title);
            if (title==null && g.Stats.Lift && g.LostAt<0 && g.Side==Game.Viewer)
            {
                string passengers=null;
                foreach (var squad in Units)
                {
                    bool coming=squad.Boarding==g && squad.Present>0;
                    if (!coming && squad.Riding!=g) continue;
                    var name=coming ? Join(squad.Call," coming") : squad.Call;
                    passengers=passengers==null ? name : Join(passengers,", ",name);
                }
                int free=Mathf.Max(0,g.Seats-Game.SeatsUsed(g)-Game.SeatsReserved(g));
                title=Phrase("{0} free",free);
                if (passengers!=null) title=Join(passengers," · ",title);
            }
            if (title==null) return;
            float width=Length(title,Letters.Small)+14, height=Tall(Letters.Small)+8;
            counter=CounterArea(g,counter);
            var bounds=ExpandedMap?chart:FieldArea;
            var tab=new Rect(Mathf.Clamp(counter.center.x-width*.5f,bounds.x,bounds.xMax-width),counter.y-height-6,width,height);
            bool Free() => bounds.Contains(tab.min) && bounds.Contains(tab.max) && Clear(tab);
            if (!Free())
            {
                // A side label needs breathing room below it or it reads as the
                // caption of a different counter. Tie the label to its own frame.
                tab.x=counter.xMin-width-11;
                tab.y=counter.y;
                tab.height+=18;
                if (!Free())
                {
                    tab.x=counter.xMax+11;
                    if (!Free()) return;
                }
                tab.height-=18;
                bool left=tab.center.x<counter.center.x;
                Trace(new Vector2(left?tab.xMax:tab.x,tab.center.y),
                    new Vector2(left?counter.x:counter.xMax,tab.center.y),white,1);
            }
            reserved.Add(tab);
            if (g.Stats.Helicopter)
            {
                flightLabels.Add(Grow(counter,3));
                flightLabels.Add(Grow(tab,4));
            }
            Plate(tab,smoke,rim);
            Text(title,tab.center.x,tab.center.y,Letters.Small,white,align:Align.Center);
            if (CounterHit(tab,g)) hint=counterHint=OrderInfo(g);
        }

        string LastSeen(in Sighting c) => Join(c.ByEar ? " · Approximate position · " : " · Last seen ",ReportStamp(ReportAge(c.At))," ago");
        internal string ReportStamp(int seconds) => seconds<60 ? TimeLabel.Seconds(seconds) : TownTime(seconds);
        internal float StampWidth(string age) => Length(age,Letters.Small)+Cell(Signs.Small)+8;

        float ClockTall => Cell(Signs.Small)+2;
        void ReportClock(Vector2 p,int seconds,Color32 tint)
        {
            string age=ReportStamp(seconds);
            ReportClock(SignAt(p,new Vector2(StampWidth(age),ClockTall)),age,tint);
        }

        void ReportClock(Rect r,string age,Color32 tint)
        {
            Plate(r,smoke,rim);
            float cell=Cell(Signs.Small);
            Sign("clock",new Vector2(r.x+2+cell*.5f,r.center.y),Signs.Small,tint);
            Text(age,r.x+4+cell,r.center.y,Letters.Small,tint);
        }

        internal static Color32 ReportInk(in Sighting report,int tick,bool visible,Color32 color) =>
            visible ? color : Fade(color,Laws.ReportChance(report,tick,Laws.MarkerRadius));

        internal string ContactNumber(in EnemyCluster cluster,bool human) => cluster.SeenMen>0 && human && cluster.Side!=0 ? Number(cluster.SeenMen) :
            cluster.Count>1 ? Phrase("×{0}",cluster.Count) : null;

        void ContactSign(in Sighting c,in EnemyCluster cluster,bool hot)
        {
            var plate=cluster.Plate;
            bool visible=cluster.Showing;
            var color=OpponentTint(cluster.Side,Game.Viewer,enemyMark);
            var tint=ReportInk(c,Game.Ticks,visible,color);
            // Even the oldest report still reads on bright sand.
            if (SeenFromAbove && !visible) tint=Color32.Lerp(tint,color,.5f);
            // A sighting identifies one individual. Hull condition and unseen teammates stay unknown.
            Badge(plate,c.ByEar && !visible ? "waveform" : cluster.Side==0 ? "question" : c.Stats.Sign,
                ContactNumber(cluster,c.Stats.Human),
                hot?white:tint,Fade(tint,visible?.7f:.35f),hot);
            if (cluster.Clock.width==0) return;
            if (SeenFromAbove) opacity=1-signDepth;
            ReportClock(cluster.Clock,ReportStamp(ReportAge(c.At)),color);
            opacity=1;
        }

        static readonly Vector2[] circle=Enumerable.Range(0,25).Select(i=>RingOffset(i).normalized).ToArray();
        static Vector2 RingOffset(float step)
        {
            float angle=step/24f*Mathf.PI*2;
            return new Vector2(Mathf.Sin(angle),-Mathf.Cos(angle))*11.2f;
        }

        // The picture is rebuilt each frame. Reuse the sorted keys only
        // while the entire input sequence matches, never the reports.
        void SortContacts(int n)
        {
            if (n>contactKeys.Length)
            {
                int capacity=Mathf.NextPowerOfTwo(n);
                contactKeys=new int[capacity];
                contactOrder=new int[capacity];
            }
            int i=0;
            bool changed=n!=contactCount;
            foreach (int key in play.Picture.Keys)
            {
                if (contactOrder[i]!=key) changed=true;
                contactOrder[i++]=key;
            }
            if (!changed) return;
            contactCount=n;
            System.Array.Copy(contactOrder,contactKeys,n);
            System.Array.Sort(contactKeys,0,n);
        }

        const int ReportSpacing=90;
        readonly System.Collections.Generic.Dictionary<(int side,int unit),int> scoutSigns=new();
        internal (int columns,int count,int used) BeginReports(int reports)
        {
            scoutSigns.Clear();
            if (reports>enemies.Length) enemies=new EnemyCluster[Mathf.NextPowerOfTwo(reports)];
            int columns=Mathf.Max(1,Mathf.CeilToInt(w/ReportSpacing));
            if (counterColumns.Length<columns) counterColumns=new int[Mathf.NextPowerOfTwo(columns)];
            else System.Array.Clear(counterColumns,0,columns);
            if (counterPairs.Length<=3*reports) counterPairs=new (int,int)[3*Mathf.NextPowerOfTwo(reports)+1];
            return (columns,0,0);
        }

        // A shared screen anchor gets one counter per reported army, even in a mirror match.
        internal ref EnemyCluster ReportCounter(ref (int columns,int count,int used) layout,int side,Vector2 q)
        {
            int column=Mathf.Clamp((int)q.x/ReportSpacing,0,layout.columns-1);
            int m=layout.count,anchor=layout.count;
            // Newest first, so the last match is the original first qualifying anchor.
            for (int link=counterColumns[column];link!=0;link=counterPairs[link].next)
            {
                int j=counterPairs[link].id;
                var delta=enemies[j].At-q;
                if (Mathf.Abs(delta.x)>=ReportSpacing || Mathf.Abs(delta.y)>=50) continue;
                anchor=enemies[j].Anchor;
                if (enemies[j].Side==side) m=j;
            }
            ref var cluster=ref enemies[m];
            if (m == layout.count)
            {
                cluster=new EnemyCluster { At=anchor==m ? q : enemies[anchor].At, Anchor=anchor, Side=side };
                IndexCounter(m,Mathf.Clamp((int)cluster.At.x/ReportSpacing,0,layout.columns-1),layout.columns,ref layout.used);
                ++layout.count;
            }
            return ref cluster;
        }

        // One sign follows the first observed member, never an unseen squad centre.
        internal ref EnemyCluster MemberSign(ref (int columns,int count,int used) layout,int side,int unit,Vector2 q)
        {
            if (unit>=0 && scoutSigns.TryGetValue((side,unit),out int index)) return ref enemies[index];
            index=layout.count++;
            if (unit>=0) scoutSigns.Add((side,unit),index);
            enemies[index]=new EnemyCluster { At=q, Origin=q, Side=side, Anchor=index };
            return ref enemies[index];
        }

        static (string,Vector2) ContactAt(in Sighting c) => ($"Contact {c.Key}",c.Position);

        (int columns,int count,int used) contactLayout;
        bool scoutReports;
        int CollectContacts()
        {
            int n=play.Picture.Count;
            SortContacts(n);
            contactLayout=BeginReports(n+play.View.InSight.Count);
            scoutReports=ScoutSelected;
            if (SeenFromAbove) signedHouses.Clear();
            else Draw(static h => h.SeenInHouses());
            Frame.Each(this,n,static (h,i) => h.CollectContact(h.play.Picture[h.contactKeys[i]]),static (h,i) => ContactAt(h.play.Picture[h.contactKeys[i]]));
            return drawnEnemies=contactLayout.count;
        }

        void CollectContact(in Sighting c)
        {
            if (!play.View.ContactMark(c,out var point,out bool seen,out bool held)) return;
            Vector2 q;
            Rect hull=default;
            if (DistrictOpen)
            {
                q=MapPoint(point);
                if (!chart.Contains(q)) return;
            }
            else
            {
                if (!fromAbove && ReportedInHouse(c,held)) return;
                if (!Project(point.World(Game.Map.Elevation(point)+c.FlightHeight+1.2f),out q)) return;
                // A posture change moves the mesh inside the report. Use the same ground
                // projection while visible and from memory, and lift over the actual hull.
                if (!fromAbove && seen && !c.Stats.Human && play.View.TargetBounds(c.Key,out var body,out var shape))
                    hull=HullBounds(body,shape);
            }

            int age = Game.Ticks-c.At;
            var (side,unit)=Game.ContactUnit(c.Key);
            ref var report=ref scoutReports && c.Stats.Human && unit>=0 ? ref MemberSign(ref contactLayout,side,unit,q) :
                ref SeenFromAbove ? ref GatheredReport(side,side==0 ? null : c.Stats.Family,q) :
                ref ReportCounter(ref contactLayout,side,q);
            report.Add(c.Key,age,seen,held);
            if ((seen || held) && c.Stats.Human) ++report.SeenMen;
            if (report.MarkKey==c.Key)
            {
                report.Hull=hull;
                report.Origin=q;
                report.InWindow=false;
            }
        }

        void ReserveEnemy(int index,float weight=1)
        {
            ref var cluster=ref enemies[index];
            if (cluster.InWindow) return;
            var p=cluster.Origin;
            var c=play.Picture[cluster.Showing?cluster.MarkKey:cluster.First];
            // A contact can fade and return on consecutive frames. The clock has its
            // own space above the sign, never inside the target.
            float clock=StampWidth(ReportStamp(ReportAge(c.At)));
            var sign=SignSize;
            var size=new Vector2(Mathf.Max(clock,sign.x),sign.y+ClockTall);
            var center=OverContact(cluster,c);
            center.y-=size.y*.5f;
            AboveRoom(c.Position,ref center,size.y*.5f);
            var at=new Rect(center-size*.5f,size);
            enemySeats.TryGetValue(cluster.MarkKey,out var seat);
            bool shown=SeatPlate(ref seat,p,center,at,at,size.x,false,weight,out at);
            enemySeats[cluster.MarkKey]=seat;
            if (!shown) return;
            bool displaced=Mathf.Abs(at.center.x-center.x)>sign.x*.5f || Mathf.Abs(at.center.y-center.y)>sign.y*.5f;
            reserved.Add(Grow(at,3));
            cluster.Plate=new Rect(at.center.x-sign.x*.5f,at.yMax-sign.y,sign.x,sign.y);
            if (!cluster.Showing) cluster.Clock=new Rect(at.center.x-clock*.5f,at.y,clock,ClockTall);
            if (displaced) ContactStem(StemStart(p,cluster.Plate.center,cluster.Hull),cluster.Plate.center);
        }

        // Where the foot of an enemy's sign belongs, clear of his head or his hull.
        Vector2 OverContact(in EnemyCluster cluster,in Sighting c)
        {
            float span=play.Rig.SpanAt(c.Position.World(Game.Map.Elevation(c.Position)+c.FlightHeight));
            float rise=(c.Stats.Human?1.75f:3.7f)*h/Mathf.Max(1,span);
            var p=cluster.Origin;
            p.y=cluster.Hull.width>0 ? cluster.Hull.y-11 : p.y-Mathf.Max(15,rise+11);
            return p;
        }

        void ContactStem(Vector2 from,Vector2 to)
        {
            Stroke(from,to,3,Fade(ink,.7f));
            Stroke(from,to,Mathf.Max(1.5f,Hairline),enemyMark);
        }

        string EnemyCounters(bool aiming=false)
        {
            counterGlyphs=0;
            int drawn=glyphs;
            int clusters=drawnEnemies;
            if (aiming)
            {
                if (fromAbove) { signSpots.Clear(); firstSign=reserved.Count; LayOutContacts(); }
                else Frame.Each(this,CollectContacts(),static (h,i) => h.ReserveEnemy(i),static (h,i) => ContactAt(h.play.Picture[h.enemies[i].First]));
                clusters=drawnEnemies;
            }
            // Aiming needs this frame's hit boxes, but the ring belongs below every sign.
            string aimHint=aiming ? play.TargetPending ? WaitingForHost : TargetPreview() : null;
            bool inspect=!play.Dragging && (DistrictOpen?chart.Contains(mouse):hover.action==Action.Ground && play.Hovered==null);
            bool launcher=inspect && play.Mode==Tool.Select && play.Selection.Count==1 && play.First.Stats.AirLauncher;
            if (launcher && !DistrictOpen && play.HoveredOrderTarget && EnemyUnderPointer(out _) is VisibleEnemy body &&
                body.Stats.Helicopter && play.Picture.TryGetValue(body.Key,out var target)) hint=LauncherHint(target);
            Frame.Each((h:this,inspect,launcher),clusters,static (x,m) => x.h.EnemyCounter(m,x.inspect,x.launcher),
                static (x,m) => ContactAt(x.h.play.Picture[x.h.enemies[m].First]));
            if (inspect && !DistrictOpen)
                foreach (var g in Game.OwnDesk.Units)
                    if (HeldGun(g,out var gun) && Place(gun.Position.World(Game.Map.Elevation(gun.Position)),out var spot) &&
                        (mouse-spot).sqrMagnitude<20*20)
                    {
                        hint=Join(ContactName(gun),LastSeen(gun),Join(" · ",g.Call," waits because of it"));
                        break;
                    }
            if (!SeenFromAbove) FallenAtWindows();
            opacity = 1;
            counterGlyphs = glyphs-drawn;
            return aimHint;
        }

        // A gun we only remember, that one of ours waits for. A live marker shows it better.
        internal bool HeldGun(Group g,out Sighting gun)
        {
            gun=g.HeldBy ?? default;
            return g.HeldBy!=null && g.LostAt<0 && !g.Safe && !play.Picture.ContainsKey(gun.Key) && !Game.OwnDesk.Lost(gun.Key);
        }

        string ReachHint => Join(" · Hold ",Shortcut(Action.CheckSight)," for reach");

        void EnemyCounter(int m,bool inspect,bool launcher)
        {
            ref var cluster=ref enemies[m];
            var at=cluster.Plate;
            if (at.width==0) return;
            if (cluster.InWindow) { WindowSign(cluster,inspect); return; }
            var c=play.Picture[cluster.First];
            bool hot=inspect && (cluster.Contains(mouse) || cluster.Clock.Contains(mouse));
            ContactSign(cluster.Showing?play.Picture[cluster.MarkKey]:c,cluster,hot);

            if (!hot) return;
            if (launcher && cluster.Visible>0 && c.Stats.Helicopter)
            {
                hint=LauncherHint(c);
                return;
            }
            string title=cluster.Count==1 ? ContactName(c) :
                Phrase(play.View.RevealEnemies ? "{0} enemies" : "{0} enemy reports",cluster.Count);
            if (cluster.Count>1 && RivalCount>1 && cluster.Side!=0)
                title=Join(Game.Rules.ArmyName(cluster.Side)," · ",title);
            hint=play.View.RevealEnemies ? Join(title," · In view now") :
                Join(title," · ",c.Source,
                    cluster.Visible==0 ? LastSeen(c) :
                    cluster.Visible==cluster.Count ? " · In sight" : Phrase(" · {0} in sight",cluster.Visible));
            if (!c.ByEar) hint=Join(hint,ReachHint);
        }

        // Track a margin beyond the screen so clusters can glide into view.
        // Only the visible plates count for picking, box selection and hover.
        internal bool CounterTracked(int id) => !ExpandedMap && (uint)id < tracks.Length && tracks[id].Shown;
        internal bool CounterShown(int id) => fieldHits>0 && CounterTracked(id) && tracks[id].PlateVisible;
        public bool CounterOverlaps(int id,Rect screen)
        {
            if (!CounterShown(id)) return false;
            var r=tracks[id].Rect;
            return screen.Overlaps(new Rect(r.x*Scale,(h-r.yMax)*Scale,r.width*Scale,r.height*Scale));
        }
        public bool CounterScreen(int id,out Vector2 screen)
        {
            screen = default;
            if (!CounterShown(id)) return false;
            var c = tracks[id].Rect.center;
            screen = new Vector2(c.x*Scale,(h-c.y)*Scale);
            return true;
        }
        internal Vector2 CounterCentre(int id) => tracks[id].Rect.center*Scale;
        internal Vector2 UnitCentre(int id) => tracks[id].Raw*Scale;
        internal Vector2 CounterPlace(int id) => (tracks[id].Ground+tracks[id].Seat.Target)*Scale;
        // Whose face the sign of this unit wears, and who answers a click on it.
        internal int CounterFace(int id) => tracks[tracks[id].Lead].Face;
        internal int CounterHops(int id) => tracks[id].Seat.Hops;
        internal bool CounterPicked(int id) => tracks[id].Picked;
        internal bool CounterGliding(int id) => tracks[id].Seat.Offset != tracks[id].Seat.Target;
        internal int Counted
        {
            get
            {
                int count=0;
                for (int id=0;id<Units.Count;id++) if (CounterShown(id)) ++count;
                return count;
            }
        }
        internal int CounterGlyphs => counterGlyphs;
        internal string CounterHint => counterHint;
    }
}
