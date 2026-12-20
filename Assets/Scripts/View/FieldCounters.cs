using UnityEngine;

namespace Siltline
{
    // Unit counters for the distant view, and the steady anchor every unit
    // label hangs from. A unit's anchor is the centre of its people, smoothed
    // in world space and projected with this frame's camera, so marks follow
    // the view exactly and never bob with a walking soldier. Counters that
    // would overlap gather into a grid ordered by roster number around their
    // shared centre; every change of place eases over about 150 ms.
    // A counter carries no words: a role silhouette, reported strength and
    // any alerts. Names and activity are on hover, the roster and unit card,
    // and the close labels.
    public sealed partial class FieldHud
    {
        const float CounterWidth = 34, CounterHeight = 28;
        // Give the artwork more of the existing pointer target. Keep its
        // centre and reach the same for every combination of alerts.
        static readonly Vector2 counterHitSize = new(44,42);
        // Critically damped: a move between places starts gently and is 97% done in 150 ms.
        // Long moves are capped at a speed the eye can follow (14 px a frame at 60 Hz).
        const float Glide = .055f, GlideSpeed = 840;
        // After a counter changes place its cluster holds for a moment: units
        // fanning out or closing up regroup in one step, not one after another.
        const float Settle = .8f;

        struct Track
        {
            public Vector3 World;      // smoothed centre of the unit, lifted to chest height
            public float[] Influence;  // contribution of each member to the main body
            public float Rise;         // eased height of heads above the label point, in metres
            public Vector2 Ground, Anchor; // projected centre and preferred counter position
            public Vector2 Raw;        // projected centre before easing
            public Vector2 Label;
            public bool LabelVisible;
            public Vector2 Offset;     // eased counter offset from Anchor
            public Vector2 Target;     // where the layout wants the counter
            public Vector2 Velocity;   // of Offset, for the critically damped glide
            public Vector2 Last;       // Target last frame
            public Rect Rect;          // counter drawn this frame
            public int Cluster, Previous, Slot, LastSlot, Hops;
            public int PairHead;
            public float Hold;         // seconds this counter's cluster stays as it is after a change
            public bool Known, Shown, Picked, PlateVisible;
        }

        Track[] tracks = new Track[64];
        struct ClusterSum { public Vector2 Centre; public int Size, Next, Columns, Rows; }
        ClusterSum[] sums = new ClusterSum[64];
        int[] shown = new int[64], parent = new int[64];
        int[] counterColumns=new int[32];
        (int id,int next)[] counterPairs=new (int,int)[3*64+1];
        int trackedFrame = -1;
        int shownCount;
        float frameDt;
        // Faded in from the field view outwards (FieldCamera.Wideness).
        float wideness;
        // Enemy reports merged by screen position, rebuilt each frame.
        internal struct EnemyCluster
        {
            public Vector2 At;
            public int Count, Age, First, Visible;

            internal void Add(int key,int age,bool seen)
            {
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
        int contactCount;
        EnemyCluster[] enemies = new EnemyCluster[256];
        // Letters drawn on counters and the unit under the pointer, for the player checks.
        int counterGlyphs;
        string counterHint;

        // Share the friendly display positions across the field and both maps.
        // Keep detached people even when the unit centre is outside the view.
        readonly System.Collections.Generic.List<(Group group,int index,Vector3 point,bool picked,bool apart)> memberMarks=new(64);
        Vector3[] memberPoints=new Vector3[8];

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

        void ClearTracking()
        {
            System.Array.Clear(tracks,0,tracks.Length);
            System.Array.Clear(buildChecks,0,buildChecks.Length);
            System.Array.Clear(recruitChecks,0,recruitChecks.Length);
            slots.Clear();
            structureLines.Clear();
            memberMarks.Clear();
            clusterGrace=lastSpan=0;
        }

        // Once per rendered frame: smooth each unit's centre, project it, and
        // lay out the counters. Runs at every zoom so state is warm when the
        // counters fade in.
        void TrackUnits()
        {
            int frame = Time.frameCount;
            frameDt = frame == trackedFrame ? 0 : Mathf.Clamp(Time.deltaTime,0,.1f);
            trackedFrame = frame;
            labelFrame = frame;
            TrimSlots();
            wideness = play.Rig.Wideness;
            memberMarks.Clear();
            var units = Units;
            int count = play.View.VisibleGroups;
            if (tracks.Length < units.Count)
            {
                int size = Mathf.NextPowerOfTwo(units.Count);
                System.Array.Resize(ref tracks,size);
                System.Array.Resize(ref sums,size);
                System.Array.Resize(ref shown,size);
                System.Array.Resize(ref parent,size);
            }
            // The chart can include new roster entries before their models arrive.
            // Rebuild on every canvas pass, even a second pass in the same frame.
            for (int id=0;id<units.Count;id++) tracks[id].Picked=false;
            foreach (var g in play.Selection)
                if ((uint)g.Id<(uint)units.Count && units[g.Id]==g) tracks[g.Id].Picked=true;
            float perMetre = h/Mathf.Max(1,play.Rig.Span);
            float settle = 1-Mathf.Exp(-14*frameDt);
            float up = 1-Mathf.Exp(-4*frameDt), down = 1-Mathf.Exp(-2*frameDt);
            shownCount = 0;
            for (int id = 0; id < count; ++id)
            {
                ref var t = ref tracks[id];
                var g = units[id];
                // Zero is a real cluster root. Only inherit a grid from a prior plate.
                t.Previous = t.Rect.width==0 ? -1 : t.Cluster;
                t.Cluster = -1;
                if (!OnMap(g)) { t.Known = t.Shown = false; continue; }
                var centre = Centre(g,ref t);
                bool fresh = !t.Known || (t.World-centre).sqrMagnitude > 64;
                t.World = fresh ? centre : Vector3.Lerp(t.World,centre,settle);
                t.Known = true;
                if (DistrictOpen)
                {
                    t.Rect=default;
                    t.Shown=t.PlateVisible=t.LabelVisible=false;
                    continue;
                }
                t.Shown = Place(t.World,out t.Ground) && t.Ground.x > -60 && t.Ground.x < w+60 && t.Ground.y > -60 && t.Ground.y < h+60;
                t.Anchor=t.Ground;
                // Lift before clustering so the layout accounts for the space
                // above selected infantry and leaves their actual positions clear.
                if (t.Shown && g.Stats.Human && t.Picked) t.Anchor.y-=29;
                var previous=t.Raw;
                if (t.World.Equals(centre)) t.Raw=t.Ground;
                else Place(centre,out t.Raw);
                // Heads near the label point lift the label above them, eased
                // in metres so it follows the zoom exactly but never bobs.
                float rise = 0;
                bool following=t.LabelVisible && !fresh;
                var lastLabel=t.Label;
                float labelHeight=g.Role==Role.Mole ? 2.6f : 1.1f;
                t.LabelVisible = t.Shown && wideness < 1 && Place(t.World+Vector3.up*labelHeight,out t.Label);
                // When a unit brakes the smoothed centre still has momentum.
                // Follow its actual screen travel, closing any lag at a steady pace.
                if (following && t.LabelVisible)
                    t.Label=Vector2.MoveTowards(lastLabel,t.Label,
                        Vector2.Distance(previous,t.Raw)+24*frameDt/Scale);
                if (t.LabelVisible && g.Stats.Human)
                {
                    var reports=g.Reports;
                    for (int i = 0; i < reports.Length; ++i)
                    {
                        if (!reports[i].OnField || !Place(memberPoints[i]+Vector3.up*1.92f,out var head)) continue;
                        // A soft edge, so a soldier walking into the window lifts the label gradually.
                        float weight = Mathf.Clamp01((76-Mathf.Abs(head.x-t.Label.x))/24);
                        if (weight > 0 && t.Label.y-head.y < 132) rise = Mathf.Max(rise,weight*(t.Label.y-head.y)/perMetre);
                    }
                }
                float eased=Mathf.Lerp(t.Rise,rise,rise>t.Rise?up:down);
                t.Rise = fresh ? rise : Mathf.MoveTowards(t.Rise,eased,Mathf.Min(1,24*frameDt)/(perMetre*Scale));
                if (t.Shown) shown[shownCount++] = id;
            }
            if (!DistrictOpen) Layout();
        }

        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }

        bool Join(int a,int b)
        {
            a = Root(a);
            b = Root(b);
            if (a == b) return false;
            if (a < b) parent[b] = a;
            else parent[a] = b;
            return true;
        }

        int ClearCounterColumns(int span,int count)
        {
            int columns=Mathf.Max(1,Mathf.CeilToInt(w/span));
            if (counterColumns.Length<columns) counterColumns=new int[Mathf.NextPowerOfTwo(columns)];
            else System.Array.Clear(counterColumns,0,columns);
            if (counterPairs.Length<=3*count) counterPairs=new (int,int)[3*Mathf.NextPowerOfTwo(count)+1];
            return columns;
        }

        void IndexCounter(int id,int column,int columns,ref int used)
        {
            for (int c=Mathf.Max(0,column-1);c<=column+1 && c<columns;c++)
            {
                counterPairs[++used]=(id,counterColumns[c]);
                counterColumns[c]=used;
            }
        }

        // Like RoadGrid, insert backwards so each row sees only later roster ids, in order.
        void IndexCounterPairs(float reach,bool placed)
        {
            if (shownCount<2)
            {
                if (shownCount==1) tracks[shown[0]].PairHead=0;
                return;
            }
            int span=Mathf.CeilToInt(reach);
            int columns=ClearCounterColumns(span,shownCount);
            int used=0;
            for (int k=shownCount-1;k>=0;k--)
            {
                int id=shown[k];
                ref var t=ref tracks[id];
                float x=t.Anchor.x+(placed?t.Target.x:0);
                int column=Mathf.Clamp((int)x/span,0,columns-1);
                t.PairHead=counterColumns[column];
                IndexCounter(id,column,columns,ref used);
            }
        }

        // Counters that would touch join one cluster; a pair that was together
        // last frame stays together until clearly apart, so a cluster never
        // flickers between layouts. Each cluster is a grid in roster order.
        float lastSpan, clusterGrace;
        void Layout()
        {
            float span=play.Rig.Span;
            // Wheel notches can merge several rows on consecutive frames.
            // Keep previous clusters intact through a continuous zoom-out,
            // including members joined by layout overlap rather than anchors.
            bool zoomingIn=span<lastSpan-.04f;
            if (span>lastSpan+.04f) clusterGrace=.42f;
            else if (zoomingIn) clusterGrace=0;
            else clusterGrace=Mathf.Max(0,clusterGrace-frameDt);
            lastSpan=span;
            bool heldPair=false;
            for (int k = 0; k < shownCount; ++k)
            {
                int id=shown[k];
                parent[id]=id;
                ref var t = ref tracks[id];
                t.Hold = zoomingIn ? 0 : Mathf.Max(0,t.Hold-frameDt);
                if (t.Previous<0) continue;
                // Record a visible member even if the previous root has left the screen.
                if (clusterGrace>0) sums[t.Previous].Next=id;
                else if (t.Hold>0) heldPair=true;
            }
            // At map scale the clickable plates are wider than their artwork.
            // Reserve the pick halo as a group approaches, so a convoy joins
            // together instead of reshuffling the grid one vehicle at a time.
            float clusterWidth=counterHitSize.x;
            // During a pullback reserve the vertical hit area as well.
            // Otherwise two rows can overlap for a notch before joining.
            float clusterHeight=clusterGrace>0 ? counterHitSize.y : CounterHeight;
            const float approach=10;
            float halo=approach*(clusterGrace>0 ? 1 : wideness);
            const float previousMargin=10, previousPad=14;
            float maxReach=clusterWidth+3+(halo+previousMargin+(clusterGrace>0 ? approach : 0));
            float heldReach=clusterWidth*3;
            bool checkPlacement=false;
            IndexCounterPairs(heldPair ? heldReach : clusterWidth+(previousPad+halo),false);
            for (int a = 0; a < shownCount; ++a)
            {
                int i=shown[a];
                ref var p = ref tracks[i];
                // During pullback a previous grid stays together even across distant columns.
                if (clusterGrace>0 && p.Previous>=0) checkPlacement |= Join(i,sums[p.Previous].Next);
                for (int link=p.PairHead;link!=0;link=counterPairs[link].next)
                {
                    int j=counterPairs[link].id;
                    if (parent[i]==parent[j]) continue;
                    ref var q = ref tracks[j];
                    bool together=p.Previous>=0 && p.Previous==q.Previous;
                    bool settling=clusterGrace<=0 && (p.Hold>0 || q.Hold>0);
                    bool holding=together && settling;
                    float pad = (together ? previousPad : 3)+(settling ? 0 : halo);
                    float reachX = holding ? heldReach : clusterWidth+pad;
                    float reachY = holding ? CounterHeight*3 : clusterHeight+pad;
                    float dx=Mathf.Abs(p.Anchor.x-q.Anchor.x);
                    float dy=Mathf.Abs(p.Anchor.y-q.Anchor.y);
                    if (dx<reachX && dy<reachY) checkPlacement |= Join(i,j);
                    // Singletons stay at their anchors. The placed pass can still
                    // merge them within its wider vertical margin.
                    else if (dx<maxReach && dy<maxReach) checkPlacement=true;
                }
            }
            // A grown cluster can cover a neighbour: merge and lay out again.
            for (int round = 0; round < shownCount; ++round)
            {
                // Join keeps the lowest roster id as root, so it always
                // starts the sum before the rest of its grid arrives.
                for (int k = 0; k < shownCount; ++k)
                {
                    int id=shown[k];
                    int root=Root(id);
                    parent[id]=root;
                    ref var sum=ref sums[root];
                    if (id==root) sum=default;
                    sum.Centre+=tracks[id].Anchor;
                    ++sum.Size;
                }
                for (int k = 0; k < shownCount; ++k) Arrange(shown[k]);
                if (!checkPlacement || sums[shown[0]].Size==shownCount) break;
                bool merged = false;
                IndexCounterPairs(maxReach,true);
                for (int a = 0; a < shownCount; ++a)
                {
                    int i = shown[a];
                    ref var p = ref tracks[i];
                    var r = p.Target+p.Anchor;
                    for (int link=p.PairHead;link!=0;link=counterPairs[link].next)
                    {
                        int j=counterPairs[link].id;
                        if (parent[i]==parent[j]) continue;
                        ref var q = ref tracks[j];
                        // Rule out distant columns before walking either tree.
                        float dx=Mathf.Abs(r.x-(q.Target.x+q.Anchor.x));
                        if (dx>=maxReach) continue;
                        // When a grid grows, check the pick area at both edges
                        // before committing to a layout that will immediately move.
                        bool settling=clusterGrace<=0 && (p.Hold>0 || q.Hold>0);
                        float margin=(settling ? 0 : halo)+(p.Previous>=0 && p.Previous==q.Previous ? previousMargin : 0);
                        if (clusterGrace>0 && (sums[Root(i)].Size>1 || sums[Root(j)].Size>1)) margin+=approach;
                        if (dx < clusterWidth+3+margin &&
                            Mathf.Abs(r.y-(q.Target.y+q.Anchor.y)) < clusterHeight+5+margin)
                            merged |= Join(i,j);
                    }
                }
                if (!merged) break;
            }
            for (int k = 0; k < shownCount; ++k)
            {
                ref var t = ref tracks[shown[k]];
                bool fresh = t.Rect.width == 0;
                // A hop: the counter changed its place in the layout (joined,
                // left or was reordered in a cluster) since the last frame.
                bool same = t.Slot == t.LastSlot;
                if (!fresh && frameDt > 0 && !same)
                {
                    ++t.Hops;
                    t.Hold = Settle;
                }
                // Settled counters follow their grid exactly, even between pixels.
                if (fresh || (same && t.Offset.Equals(t.Last) && t.Velocity == Vector2.zero))
                {
                    t.Offset = t.Target;
                    t.Velocity = Vector2.zero;
                }
                else
                {
                    // Carry an unfinished glide along with its moving grid.
                    if (same) t.Offset += t.Target-t.Last;
                    if (frameDt > 0) t.Offset = Vector2.SmoothDamp(t.Offset,t.Target,ref t.Velocity,Glide,GlideSpeed,frameDt);
                    if ((t.Offset-t.Target).sqrMagnitude < .0025f && t.Velocity.sqrMagnitude < .01f) { t.Offset = t.Target; t.Velocity = Vector2.zero; }
                }
                t.Last = t.Target;
                t.LastSlot = t.Slot;
                var c = t.Anchor+t.Offset;
                t.Rect = new Rect(c.x-CounterWidth*.5f,c.y-CounterHeight*.5f,CounterWidth,CounterHeight);
            }
            for (int id = 0; id < tracks.Length; ++id) if (!tracks[id].Shown) tracks[id].Rect = default;
        }

        // Grid place of one counter in its cluster, members in roster order.
        void Arrange(int id)
        {
            ref var t = ref tracks[id];
            int root = parent[id];
            ref var sum=ref sums[root];
            int size=sum.Size, index=sum.Next++;
            Vector2 target = Vector2.zero;
            if (size > 1)
            {
                if (index==0)
                {
                    sum.Centre /= size;
                    sum.Columns = size <= 3 ? size : Mathf.CeilToInt(Mathf.Sqrt(size));
                    sum.Rows = (size+sum.Columns-1)/sum.Columns;
                }
                int columns = sum.Columns;
                int row = index/columns, inRow = Mathf.Min(columns,size-row*columns);
                // The last row can sit half a column across. Leave enough
                // room that its padded targets don't reach the row above.
                var place = sum.Centre+new Vector2((index%columns-(inRow-1)*.5f)*(CounterWidth+6),(row-(sum.Rows-1)*.5f)*(CounterHeight+10));
                target = place-t.Anchor;
                t.Cluster = root;
            }
            t.Target = target;
            t.Slot = size > 1 ? (root*64+size)*64+index : -1;
        }

        Rect Snap(Rect r) => new Rect(Mathf.Round(r.x*Scale)/Scale,Mathf.Round(r.y*Scale)/Scale,r.width,r.height);

        static Rect Grow(Rect r,float by) => new Rect(r.x-by,r.y-by,r.width+by*2,r.height+by*2);

        // Counters claim their places so building and site labels keep clear.
        void ReserveCounters()
        {
            if (wideness <= 0) return;
            for (int k = 0; k < shownCount; ++k)
            {
                ref var t=ref tracks[shown[k]];
                // Keep the grid intact under a window. A covered plate must
                // never leave a clickable strip of padding outside the window.
                var center=t.Rect.center;
                t.PlateVisible=OnField(t.Ground) && (center.Equals(t.Ground) || OnField(center));
                if (t.PlateVisible) reserved.Add(Grow(t.Rect,2));
            }
        }

        void Counters()
        {
            counterHint = null;
            if (wideness <= 0) return;
            int drawn = glyphs;
            opacity = wideness;
            var hovered = play.Dragging ? null : play.Hovered;
            var units = Units;
            // At district zoom several anchors can fit under one plate. Only
            // lead back to exposed ground, and emphasize the unit in focus.
            for (int k = 0; k < shownCount; ++k)
            {
                int id = shown[k];
                ref var t = ref tracks[id];
                if (!t.PlateVisible) continue;
                var r = t.Rect;
                var end = new Vector2(Mathf.Clamp(t.Ground.x,r.x,r.xMax),Mathf.Clamp(t.Ground.y,r.y,r.yMax));
                float length = (end-t.Ground).magnitude;
                if (length<3) continue;
                if (!t.Picked && units[id]!=hovered)
                {
                    float fade = Mathf.Clamp01(length*Scale/CounterHeight);
                    Stroke(t.Ground,end,Mathf.Max(1,1/Scale),Fade(paper,.5f*fade));
                    continue;
                }
                Stroke(t.Ground,end,3,shadow);
                Stroke(t.Ground,end,Mathf.Max(1.5f,1/Scale),paper);
                if (t.Ground==t.Anchor)
                {
                    Dot(t.Ground,6,ink);
                    Dot(t.Ground,3.5f,amber);
                }
            }
            // The unit a click would pick: its counter, its close label or its people.
            for (int k = 0; k < shownCount; ++k)
            {
                int id = shown[k];
                var g = units[id];
                ref var t = ref tracks[id];
                if (!t.PlateVisible) continue;
                var hit = new Rect(t.Rect.center-counterHitSize*.5f,counterHitSize);
                bool over = CounterTracked(id) && Hitbox(hit,Action.Unit,null,id);
                Counter(g,t.Rect,t.Picked,over || hovered==g);
                if (over) hint = counterHint = Join(g.Call,"  /  ",TaskLine(g,w-Side-120,out _));
            }
            opacity = 1;
            counterGlyphs += glyphs-drawn;
        }

        void Counter(Group g,Rect r,bool picked,bool hot)
        {
            Shade(r,hot ? raised : picked ? slate : ink,ink,true);
            if (picked) Block(r.x+1,r.y+4,3,r.height-10,amber);
            if (g.Contact || g.PinnedDown)
            {
                Border(Grow(r,1),accent,2);
                if (g.PinnedDown) Block(r.x-1,r.y-2,r.width+2,4,accent);
            }

            // Keep both alerts inside their own plate, clear of the next row
            // and the neighbouring unit's silhouette even in a full grid.
            bool hurt = g.Wounded>0 || g.Damaged;
            bool alerts = hurt || g.Pending;
            float size = alerts || g.PinnedDown ? 22 : 24;
            float x = alerts ? r.x+14 : r.center.x;
            var tint = !g.Ready ? quiet : g.Party>=0 ? amber : hot || picked ? white : paper;
            Icon(Insignia(g),x-size*.5f,r.y+12-size*.5f,size,tint);
            if (hurt)
            {
                Block(r.xMax-10,r.y+6,8,3,accent);
                Block(r.xMax-7.5f,r.y+3.5f,3,8,accent);
            }
            if (g.Pending) Dot(new Vector2(r.xMax-6,r.y+17),7,amber);
            var (stock,capacity)=VisibleSupply(g);
            if (g.Ready && (AmmoShort(g) || Group.LowSupply(stock,capacity)))
                Block(r.x+5,r.y+1,9,Mathf.Max(2,1/Scale),focusGold);

            // Use the last roll call for people and the same reported hull
            // as the unit card. A vehicle has only one slot, even when damaged.
            int full = g.Stats.Human ? g.Reports.Length : Profile.Durability(g.Role);
            int left = g.Stats.Human ? g.Present : g.Hull;
            float share = full>0 ? Mathf.Clamp01(left/(float)full) : 0;
            var bar = new Rect(r.x+4,r.yMax-4,r.width-8,Mathf.Max(2,1/Scale));
            if (share>=1) return;
            Paint(bar,Fade(paper,.27f));
            if (share<=0) return;
            bar.width = Mathf.Max(1/Scale,bar.width*share);
            Paint(bar,share<.5f ? accent : amber);
        }

        static readonly Vector2[] ringOffsets=BuildRingOffsets();
        static Vector2[] BuildRingOffsets()
        {
            var offsets=new Vector2[25];
            for (int i=0;i<offsets.Length;i++) offsets[i]=RingOffset(i);
            return offsets;
        }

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
                enemies=new EnemyCluster[capacity];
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

        // Enemy reports as round red counters: the shape that was seen and a
        // ring that empties as the report ages, without words. Reports that overlap merge,
        // in a fixed order so the merged counter does not wander.
        void EnemyCounters()
        {
            counterGlyphs = 0;
            if (wideness <= 0) return;
            int drawn = glyphs;
            int n=play.Picture.Count;
            SortContacts(n);
            if (n==0) return;
            // Friendly layout has finished with the column lists. Reuse them for fixed anchors.
            const int reach=22;
            int columns=ClearCounterColumns(reach,n),used=0;
            int clusters = 0;
            for (int i = 0; i < n; ++i)
            {
                var c = play.Picture[contactKeys[i]];
                if (!play.View.ContactPoint(c,out var point,out bool seen)) continue;
                if (!Place(point.World(Game.Map.Elevation(point)+1.2f),out var q)) continue;
                if (q.x < -20 || q.x > w+20 || q.y < -20 || q.y > h+20) continue;
                int age = Game.Ticks-c.At;
                int column=Mathf.Clamp((int)q.x/reach,0,columns-1);
                int m=clusters;
                // Newest first, so the last match is the original first qualifying anchor.
                for (int link=counterColumns[column];link!=0;link=counterPairs[link].next)
                {
                    int j=counterPairs[link].id;
                    if ((enemies[j].At-q).sqrMagnitude<reach*reach) m=j;
                }
                ref var cluster=ref enemies[m];
                if (m == clusters)
                {
                    cluster=new EnemyCluster { At=q };
                    IndexCounter(m,column,columns,ref used);
                    ++clusters;
                }
                cluster.Add(c.Key,age,seen);
            }
            // Reports never claim a click. Only inspect the nearest one on unclaimed ground.
            int over = -1;
            if (hover.action==Action.Ground && !play.Dragging && play.Hovered==null)
            {
                float nearest = 15*15;
                for (int m = clusters-1; m >= 0; --m)
                {
                    float d = (mouse-enemies[m].At).sqrMagnitude;
                    if (d < nearest) { nearest = d; over = m; }
                }
            }
            opacity = wideness;
            for (int m = 0; m < clusters; ++m)
            {
                ref var cluster=ref enemies[m];
                var p = cluster.At;
                var c = play.Picture[cluster.First];
                bool hot = m == over;
                Dot(p,27,hot ? raised : ink);
                float left = cluster.Visible>0 ? 1 : 1-Mathf.Clamp01(cluster.Age/(float)CommandPost.Expiry);
                // A full report ring is already on the sheet. Only a fading
                // report needs a partial arc built from individual strokes.
                Dot(p,26,left==1 ? accent : Fade(accent,.28f),true);
                if (left<1)
                {
                    float extent=24*left;
                    int steps = Mathf.CeilToInt(extent);
                    for (int s = 0; s < steps; ++s)
                    {
                        var end=s+1<=extent ? ringOffsets[s+1] : RingOffset(extent);
                        Stroke(p+ringOffsets[s],p+end,2.4f,accent);
                    }
                }
                Icon(Insignia(c.Shape),p.x-9,p.y-9,18,accent);
                // One pip for each merged report, a bar beyond four; the count is on hover.
                int pips = Mathf.Min(cluster.Count,4);
                float row = pips*6-2;
                if (cluster.Count > 1) Block(p.x-row*.5f-1,p.y+15,row+2,6,ink);
                if (cluster.Count > 4) Block(p.x-row*.5f,p.y+16,row,4,accent);
                else if (cluster.Count > 1)
                    for (int i = 0; i < pips; ++i) Block(p.x-row*.5f+i*6,p.y+16,4,4,accent);
                if (hot && play.View.RevealEnemies)
                    hint=Join(cluster.Count>1 ? Phrase("{0} enemies",cluster.Count) : ContactName(c),"  /  Live view");
                else if (hot)
                    hint=Join(cluster.Count>1 ? Phrase("{0} enemy reports",cluster.Count) : ContactName(c),"  /  ",c.Source,
                        cluster.Visible==0 ? Join("  /  Last seen at ",Clock(c.At)) :
                        cluster.Visible==cluster.Count ? "  /  In sight" : Phrase("  /  {0} in sight",cluster.Visible));
            }
            opacity = 1;
            counterGlyphs = glyphs-drawn;
        }

        // Track a margin beyond the screen so clusters can glide into view.
        // Only the visible plates count for picking, box selection and hover.
        internal bool CounterTracked(int id) => wideness >= .5f && (uint)id < tracks.Length && tracks[id].Shown;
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
        internal Vector2 CounterPlace(int id) => (tracks[id].Anchor+tracks[id].Target)*Scale;
        internal int CounterHops(int id) => tracks[id].Hops;
        internal bool CounterPicked(int id) => tracks[id].Picked;
        internal bool CounterGliding(int id) => tracks[id].Offset != tracks[id].Target;
        internal int Counted
        {
            get
            {
                int count=0;
                for (int k=0;k<shownCount;k++) if (CounterShown(shown[k])) ++count;
                return count;
            }
        }
        internal int CounterGlyphs => counterGlyphs;
        internal string CounterHint => counterHint;
    }
}
