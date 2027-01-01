using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal Trenchworks Trenches => land.Trenches;
    }

    // Draw orders from the headquarters record, never from a hidden agent's path.
    public sealed class FieldMarks
    {
        internal const float WorkRadius=2.4f;
        readonly FieldGame play;
        readonly Battlefield field;
        Vector3[] points=new Vector3[6000], previous=new Vector3[6000];
        Color[] colors=new Color[6000];
        readonly List<int> indices = new List<int>(9000);
        readonly Trail<(Vector2 center,float radius,float width,int gap,int steps)> rings=new();
        readonly Trail<(Vector2 from,Vector2 to,float width,int dashes,int revision,bool floor)> lines=new();
        readonly Trail<(Vector2,Vector2,Vector2,Vector2,int across,int cuts,bool trench)> strips=new();
        readonly Trail<(Blueprint plan,Vector2 at,float yaw,int cuts)> plots=new();
        readonly Trail<(Blueprint plan,Vector2 at,float yaw,int survey,int surface,int bags,Structure old)> fans=new();
        readonly List<float> splits=new(32);
        int treadRevision, bridgeRevision;
        CraterBed survey;
        int holes,previousHoles;
        bool excavated;
        readonly List<float> distances=new(128);
        readonly List<Vector2> banks=new(128);
        int ringCuts, previousCuts;
        int vertexCount,previousCount;
        bool writing,recolored;
        readonly Mesh mesh;
        readonly Material material;
        // The Orders shader takes linear vertex colours. Convert the HUD's
        // sRGB swatches once.
        static Color GroundTint(Color32 tint,float alpha=1)
        {
            var linear=((Color)tint).linear;
            linear.a=alpha;
            return linear;
        }
        static readonly Color ink=GroundTint(FieldHud.ink), highlight=GroundTint(FieldHud.white);
        static readonly Color ivory=GroundTint(FieldHud.friendlyMark);
        static readonly Color risk=GroundTint(new(226,83,54,255));
        static readonly Color planned=GroundTint(FieldHud.white,.8f), clear=GroundTint(FieldHud.friendlyMark);
        static readonly Color sage=GroundTint(new(181,203,144,255)), quiet=GroundTint(new(159,153,140,255));
        float stroke, pixel, groundPixel, pen, fade = 1;
        Vector2 fieldRight;
        float sideLimit;

        // Only player commands use the shared mark shader above the weather.
        internal static Material CommandMaterial() => new Material(Resources.Load<Shader>("Field/Orders"))
            { renderQueue = (int)RenderQueue.Transparent + 10 };

        public FieldMarks(FieldGame play, Transform parent)
        {
            this.play = play;
            field = play.Game.Map;
            mesh = FieldEffects.Layer("Orders", parent, material = CommandMaterial());
            mesh.indexFormat = IndexFormat.UInt32;
        }

        // Keep a matching prefix in the old buffer until a mark actually changes.
        void Reserve(int end)
        {
            if (end>points.Length)
            {
                int size=Mathf.Max(end,points.Length*2);
                System.Array.Resize(ref points,size);
                if (size>colors.Length) System.Array.Resize(ref colors,size);
            }
            if (writing) return;
            if (vertexCount!=0) System.Array.Copy(previous,points,vertexCount);
            writing=true;
        }

        void Corners(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
        {
            int i=vertexCount;
            points[i]=a; points[i+1]=b; points[i+2]=c; points[i+3]=d;
            vertexCount=i+4;
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            int i=vertexCount;
            // A resurvey can land on exactly the same ground. Keep the matching prefix in place.
            if (!writing && i+4<=previousCount && previous[i].Equals(a) && previous[i+1].Equals(b) &&
                previous[i+2].Equals(c) && previous[i+3].Equals(d)) vertexCount=i+4;
            else
            {
                if (!writing || i+4>points.Length) Reserve(i+4);
                Corners(a,b,c,d);
            }
            color.a*=fade;
            // All four corners always share a tint, even when the mark moves.
            if (!recolored && colors[i].Equals(color)) return;
            colors[i]=colors[i+1]=colors[i+2]=colors[i+3]=color;
            recolored=true;
        }

        // A boundary triangle can already be higher than the duckboards.
        internal static float CutSurface(Battlefield map,Vector2 point) =>
            Mathf.Max(map.DugHeight(point,true),map.RootHeight(point,Battlefield.BoardLevel));

        // CraterBed.Near tests whole 8 m tiles. Include the 3 m PlotBand probe
        // because a newly occupied tile alone can change tessellation.
        bool NewCraterNear(Vector2 center,float radius,int first)
        {
            Debug.Assert(first>=0 && first<=holes);
            center=Vector2.Max(center,Vector2.zero);
            for (int i=first;i<holes;i++)
            {
                var hole=survey.Holes[i];
                var d=hole.At-center;
                float reach=radius+hole.Radius+8+3;
                if (Mathf.Abs(d.x)<=reach && Mathf.Abs(d.y)<=reach) return true;
            }
            return false;
        }

        internal static float MarkHeight(Battlefield map,Vector2 point,bool excavated)
        {
            // A band can cross both raised wheel strips between vertex samples.
            if (map.DeckAt(point) is {} span) return span.Height(point)+BridgeSpan.TrackLift;
            return excavated && map.NearExcavation(point,1) ? CutSurface(map,point) : map.RootHeight(point);
        }

        Vector3 Drape(Vector2 point,bool uncut=false) =>
            point.World(MarkHeight(field,point,!uncut && excavated)+.065f);

        // As in TrenchWalk.OnFloor, the brush along a line is quadratic within
        // each half-metre cell. Both ends can be clear with a wall in between.
        void Crossings(Vector2 a,Vector2 b,bool floor)
        {
            static float Boundary(float at,float delta) => delta==0 ? float.PositiveInfinity :
                ((delta>0 ? Mathf.Floor(at)+1 : Mathf.Ceil(at)-1)-at)/delta;
            var span=(b-a)*2;
            float x=Boundary(a.x*2,span.x), y=Boundary(a.y*2,span.y);
            float start=0, low=field.GroundWeight(a);
            while (true)
            {
                float end=Mathf.Min(1,Mathf.Min(x,y));
                float high=field.GroundWeight(Vector2.Lerp(a,b,end));
                float mid=field.GroundWeight(Vector2.Lerp(a,b,(start+end)*.5f));
                float curve=2*(low+high-2*mid), slope=high-low-curve;
                if (low>0 || mid>0 || high>0)
                {
                    Roots(Battlefield.TrenchBank);
                    if (floor) Roots(Battlefield.TrenchFloor);
                    // The cut mesh changes face on the descending diagonal of the same cell.
                    Add(Boundary((a.x+a.y)*2+(span.x+span.y)*start,(span.x+span.y)*(end-start)));
                }
                if (end>=1) break;
                if (high>0) splits.Add(end);
                if (x==end) x+=1/Mathf.Abs(span.x);
                if (y==end) y+=1/Mathf.Abs(span.y);
                start=end;
                low=high;

                void Roots(float limit)
                {
                    float c=low-limit;
                    if (Mathf.Abs(curve)<.00001f)
                    {
                        if (high!=low) Add(-c/(high-low));
                        return;
                    }
                    float disc=slope*slope-4*curve*c;
                    if (disc<0) return;
                    if (disc==0) { Add(-slope/(2*curve)); return; }
                    float q=-.5f*(slope+Mathf.Sign(slope)*Mathf.Sqrt(disc));
                    Add(q/curve);
                    Add(c/q);
                }
                void Add(float t)
                {
                    if (t>0 && t<1) splits.Add(Mathf.Lerp(start,end,t));
                }
            }
        }

        // Survey the two edges independently. Orders end at the bank, while
        // selection and connection marks resume on boards beyond the wall.
        void SurfaceBand(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color,bool floor,bool uniform=false)
        {
            if (!excavated || !field.NearExcavation((a+d)*.5f,
                Mathf.CeilToInt(((c-a).magnitude+(b-a).magnitude)*.5f)+1))
            {
                // On lines and rings the outer edge and fixed width bound all four corner probes.
                Quad(Drape(a,uniform),Drape(b,uniform),Drape(d,uniform),Drape(c,uniform),color);
                return;
            }
            splits.Clear();
            Crossings(a,c,floor);
            Crossings(b,d,floor);
            var from=(a+b)*.5f;
            var to=(c+d)*.5f;
            var stairs=play.View.Trenches;
            bool treads=floor && stairs.TreadCrossings(from,to,splits);
            if (splits.Count>1) splits.Sort();
            float start=0, draped=-1;
            Vector3 edgeA=default,edgeB=default;
            for (int i=0;i<=splits.Count;i++)
            {
                float end=i==splits.Count ? 1 : splits[i];
                if (end<=start) continue;
                float mid=(start+end)*.5f;
                if (treads && stairs.TryTread(Vector2.Lerp(from,to,mid),out float top))
                {
                    float y=top+.025f;
                    Quad(Vector2.Lerp(a,c,start).World(y),Vector2.Lerp(b,d,start).World(y),
                        Vector2.Lerp(b,d,end).World(y),Vector2.Lerp(a,c,end).World(y),color);
                }
                else
                {
                    float left=field.CutWeight(Vector2.Lerp(a,c,mid));
                    float right=field.CutWeight(Vector2.Lerp(b,d,mid));
                    if (Mathf.Max(left,right)<=Battlefield.TrenchBank ||
                        floor && Mathf.Min(left,right)>=Battlefield.TrenchFloor)
                    {
                        var p=draped==start ? edgeA : Drape(Vector2.Lerp(a,c,start));
                        var q=draped==start ? edgeB : Drape(Vector2.Lerp(b,d,start));
                        edgeA=Drape(Vector2.Lerp(a,c,end));
                        edgeB=Drape(Vector2.Lerp(b,d,end));
                        draped=end;
                        Quad(p,q,edgeB,edgeA,color);
                    }
                }
                start=end;
            }
        }

        // The marks of one kind in the order they were drawn, in the last frame and up to here in this one.
        sealed class Trail<T> where T:struct,System.IEquatable<T>
        {
            readonly List<(T shape,int start,int end)> drawn=new(128);
            int count,previous;

            internal void Next(bool forget)
            {
                previous=forget ? 0 : count;
                count=0;
            }

            // What stood at this turn in the last frame.
            internal (T shape,int start,int end) Last => count<previous ? drawn[count] : default;

            internal void Add(in T shape,int start,int end)
            {
                if (count==drawn.Count) drawn.Add(default);
                drawn[count++]=(shape,start,end);
            }
        }

        // The same mark in the same turn on ground that did not change is copied.
        bool Again<T>(Trail<T> trail,in T shape,bool changed,Color color) where T:struct,System.IEquatable<T>
        {
            var last=trail.Last;
            if (changed || !last.shape.Equals(shape)) return false;
            int start=vertexCount;
            Replay(last.start,last.end,color);
            trail.Add(shape,start,vertexCount);
            return true;
        }

        // Like FieldView.Sample, reuse terrain only at identical points
        // between excavations. Colour and contact fade are always current.
        void Replay(int start,int end,Color color)
        {
            int count=end-start;
            if (count==0) return;
            Debug.Assert(start>=0 && end<=previousCount && count%4==0);
            if (writing || start!=vertexCount)
            {
                if (count==4)
                {
                    Quad(previous[start],previous[start+1],previous[start+2],previous[start+3],color);
                    return;
                }
                Reserve(vertexCount+count);
                System.Array.Copy(previous,start,points,vertexCount,count);
            }
            Tint(count,color,start==vertexCount);
            vertexCount+=count;
        }

        // A single colour sample is conclusive only for the same uniform span.
        void Tint(int count,Color color,bool sameSpan)
        {
            color.a*=fade;
            if (sameSpan && colors[vertexCount].Equals(color)) return;
            System.Array.Fill(colors,color,vertexCount,count);
            recolored=true;
        }

        // Use the widest part of the visible frustum for the sideways rejection.
        bool Outside(Vector2 a,Vector2 b,float margin)
        {
            float limit=sideLimit+margin;
            float x=Vector2.Dot(a-play.Rig.Focus,fieldRight);
            if (Mathf.Abs(x)<=limit) return false;
            float y=Vector2.Dot(b-play.Rig.Focus,fieldRight);
            return x>limit ? y>limit : y< -limit;
        }

        void Dashes(Vector2 a, Vector2 b, float width, Color color)
        {
            int n=Mathf.CeilToInt((b-a).magnitude / Mathf.Max(.95f, play.Rig.Span*.042f));
            if (n>0) Line(a,b,width,color,n);
        }

        void Line(Vector2 a,Vector2 b,float width,Color color,int dashes=0,bool floor=true)
        {
            width=Mathf.Max(width,groundPixel*2);
            float halo=Mathf.Max(width+groundPixel*2,width*1.85f);
            if (dashes>0 && Outside(a,b,halo*.5f)) return;
            bool changed=previousHoles!=holes && NewCraterNear((a+b)*.5f,(Vector2.Distance(a,b)+halo)*.5f,previousHoles);
            Vector2 delta=default, normal=default;
            bool measured=false;
            Layer(halo,ink);
            Layer(width,color);

            void Layer(float size,Color tint)
            {
                var shape=(a,b,size,dashes,field.SurfaceRevision,floor);
                if (Again(lines,shape,changed,tint)) return;
                int start=vertexCount;
                if (!measured)
                {
                    delta=b-a;
                    normal=Vector2.Perpendicular(delta).normalized;
                    measured=true;
                }
                var edge=normal*(size*.5f);
                int count=Mathf.Max(1,dashes);
                for (int i=0;i<count;i++)
                {
                    var from=dashes==0 ? a : a+delta*(i/(float)dashes);
                    var to=dashes==0 ? b : a+delta*((i+.63f)/dashes);
                    SurfaceBand(from-edge,from+edge,to-edge,to+edge,tint,floor,uniform:true);
                }
                lines.Add(shape,start,vertexCount);
            }
        }

        static readonly Dictionary<int,Vector2[]> circles=new();

        // The outer edge has the largest chord error. Four equal arcs keep the gaps symmetric.
        static Vector2[] VehicleCircle(float pixels)
        {
            int segments=pixels<=40 ? 20 : 4*Mathf.CeilToInt(Mathf.PI/(4*Mathf.Acos(1-.5f/pixels)));
            Debug.Assert(pixels*(1-Mathf.Cos(Mathf.PI/segments))<=.5001f);
            return Circle(segments);
        }

        static Vector2[] Circle(int n)
        {
            if (circles.TryGetValue(n,out var directions)) return directions;
            circles[n]=directions=new Vector2[n+1];
            directions[0]=Vector2.right;
            for (int i = 1; i <= n; ++i)
            {
                float angle = 2*Mathf.PI*i/n;
                directions[i]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
            }
            return directions;
        }

        internal static bool RingGroundUnchanged(Battlefield field,int cuts,Vector2 center,float radius,float width)
        {
            int count=field.Cuts.Count;
            if (cuts>=count) return cuts==count;
            // Each layer passes its full width, including the ink on the outer pass.
            float reach=radius+width*.5f+Landscape.CutReach;
            for (int i=cuts;i<count;i++)
            {
                var (a,b,_)=field.Cuts[i];
                if ((center-Battlefield.NearestOnLine(center,a,b)).sqrMagnitude<=reach*reach) return false;
            }
            return true;
        }

        Vector2[] SmallRing => play.Rig.Span<18 ? Circle(32) : Circle(20);

        // A round end or a half-cell corner can be narrower than a straight cut.
        float FloorLimit(Vector2 center)
        {
            if (field.CutWeight(center)<Battlefield.TrenchFloor) return float.PositiveInfinity;
            var directions=SmallRing;
            float limit=Battlefield.TrenchFloorRadius-.01f;
            while (limit>.001f && !Fits()) limit*=.85f;
            return limit;

            bool Fits()
            {
                for (int i=1;i<directions.Length;i++)
                    if (!TrenchWalk.OnFloor(field,center+directions[i-1]*limit,center+directions[i]*limit)) return false;
                return true;
            }
        }

        void Ring(Vector2 center,float radius,float width,Color color,int gap=0,float limit=float.PositiveInfinity,bool vehicle=false,bool person=false)
        {
            radius=Mathf.Min(radius,limit);
            if (radius<=0) return;
            width=Mathf.Min(radius*.5f,Mathf.Max(width,2*groundPixel));
            float halo=Mathf.Min(radius*.75f,Mathf.Max(width+2*groundPixel,width*1.4f));
            radius=Mathf.Min(radius,limit-halo*.5f);
            Debug.Assert(radius>halo*.5f && radius+halo*.5f<=limit+.0001f);
            float outer=radius+halo*.5f;
            if (Mathf.Abs(Vector2.Dot(center-play.Rig.Focus,fieldRight))>sideLimit+outer) return;
            var directions=vehicle ? VehicleCircle(outer/pixel) : radius>12 ? Circle(72) : SmallRing;
            if (vehicle) gap=(directions.Length-1)/4;
            // Include the half-chord reach of each band's probe on a large ring.
            bool changed=previousHoles!=holes && NewCraterNear(center,outer*(1+Mathf.PI/(directions.Length-1)),previousHoles);
            // Round a man in a trench it lies level with the ground, where the near bank doesn't hide it.
            bool cut=excavated && !(person && field.CutWeight(center)>Battlefield.TrenchBank) &&
                field.NearExcavation(center,Mathf.CeilToInt(outer)+1);
            // At district zoom a contact grows in metres but stays tiny on screen.
            // Keep the dash pattern and all bank crossings at their original resolution.
            if (radius>12 && gap==0 && !cut && outer<=48*pixel)
            {
                directions=outer<=20*pixel ? Circle(20) : Circle(32);
                Debug.Assert(outer*(1-Mathf.Cos(Mathf.PI/(directions.Length-1)))<=pixel*.25f);
            }
            RingLayer(center,radius,halo,ink,gap,directions,cut,changed);
            RingLayer(center,radius,width,color,gap,directions,cut,changed);
        }

        void RingLayer(Vector2 center,float radius,float width,Color color,int gap,Vector2[] directions,bool cut,bool changed)
        {
            var shape=(center,radius,width,gap,directions.Length);
            if (Again(rings,shape,changed || !RingGroundUnchanged(field,previousCuts,center,radius,width),color)) return;
            int start=vertexCount;
            float outer=radius+width*.5f, inner=radius-width*.5f;
            var a=center+directions[0]*outer;
            var b=center+directions[0]*inner;
            var left=cut ? default : Drape(a,uncut:true);
            var right=cut ? default : Drape(b,uncut:true);
            int segments=directions.Length-1;
            // Nothing consumes the final pair of heights if the ring ends in a gap.
            if (gap>0 && segments%gap==0) --segments;
            // Uncut segments always emit one quad. Reserve and tint the whole band once.
            int count=4*(gap==0 ? segments : segments-segments/gap);
            if (!cut && count>0)
            {
                Reserve(start+count);
                Tint(count,color,rings.Last.start==start && rings.Last.end==start+count);
            }
            for (int i=1;i<=segments;i++)
            {
                var c=center+directions[i]*outer;
                var d=center+directions[i]*inner;
                bool draw=gap==0 || i%gap!=0;
                if (cut)
                {
                    if (draw) SurfaceBand(a,b,c,d,color,true,uniform:true);
                    a=c;
                    b=d;
                }
                else
                {
                    var nextLeft=Drape(c,uncut:true);
                    var nextRight=Drape(d,uncut:true);
                    if (draw) Corners(left,right,nextRight,nextLeft);
                    left=nextLeft;
                    right=nextRight;
                }
            }
            Debug.Assert(cut || vertexCount==start+count);
            rings.Add(shape,start,vertexCount);
        }

        // A solid keyline stays readable across both the salt and dark courtyards.
        void Trace(Vector2 a,Vector2 b,Color color,float width,bool floor=true,float step=.7f)
        {
            if (Outside(a,b,Mathf.Max(width,groundPixel*2))) return;
            int steps=Mathf.CeilToInt((b-a).magnitude/step);
            var last=a;
            for (int i=1;i<=steps;i++)
            {
                var p=Vector2.Lerp(a,b,i/(float)steps);
                Line(last,p,width,color,floor:floor);
                last=p;
            }
        }

        internal void TownEdge(Vector2 a,Vector2 b,Color32 tint) =>
            Trace(a,b,GroundTint(tint,.68f),1.5f*groundPixel,step:2);

        void WorkEdge(Vector2 a,Vector2 b,Color color,ref float remaining)
        {
            if (remaining<0) { Trace(a,b,color,groundPixel); return; }
            float length=Vector2.Distance(a,b);
            if (remaining>0)
            {
                var end=Vector2.MoveTowards(a,b,remaining);
                Trace(a,end,color,groundPixel*2.5f);
                remaining=Mathf.Max(0,remaining-length);
                if (end.Equals(b)) return;
                var tick=Vector2.Perpendicular((b-a).normalized)*Mathf.Max(.13f,groundPixel*4);
                Line(end-tick,end+tick,groundPixel,highlight);
                a=end;
            }
            color.a=.72f;
            Line(b,a,groundPixel,color,Mathf.CeilToInt(Vector2.Distance(a,b)/Mathf.Max(.8f,pixel*17)));
        }

        // Once around a place. A gun's keyline stays above short crests, even uphill at oblique yaw.
        void Border(System.ReadOnlySpan<Vector2> corners,Color color,float remaining,bool gun=false)
        {
            for (int i=0;i<corners.Length;i++)
            {
                var next=corners[(i+1)%corners.Length];
                if (gun) Trace(corners[i],next,color,groundPixel,step:.25f);
                else WorkEdge(corners[i],next,color,ref remaining);
            }
        }

        void Site(Vector2 at,Color color,Blueprint plan,float yaw,Assignment job=null)
        {
            Vector2 Local(float x,float z) => Footprint.ToWorld(new Vector2(x,z),at,yaw);
            float z=plan.Ring ? Skirmish.PostRadius : plan.Depth*.5f;
            System.Span<Vector2> corners=stackalloc Vector2[plan.Corners];
            for (int i=0;i<corners.Length;i++) corners[i]=plan.Corner(i,at,yaw);
            bool gun=job==null && plan.Gun;
            Border(corners,color,job==null ? -1 : job.Progress*(plan.Ring ? corners.Length*Vector2.Distance(corners[0],corners[1]) :
                2*(plan.Width+plan.Depth)),gun);
            float front=plan.Garrison ? 1 : -1;
            float reach=Mathf.Max(.72f,groundPixel*6)*(job==null ? 1+.24f*joinPulse : 1);
            var tip=Local(0,front*(z+reach));
            for (int side=-1;side<=1;side+=2)
                Trace(Local(side*reach*.72f,front*z),tip,color,groundPixel,step:gun ? .25f : .7f);
        }

        const int FanSteps=20;
        internal static readonly Color GunWash=new(clear.r,clear.g,clear.b,.15f);
        readonly Vector2[] rays=new Vector2[FanSteps+1];
        readonly float[] rayReach=new float[FanSteps+1];
        readonly List<Battlefield.Scenery> roofs=new(8);
        (Blueprint,Vector2,float,int,int,int,Structure) gunPlot;
        int gunHoles;
        readonly List<Structure> gunObstacles=new();

        bool SurveyRoofs(Vector2 port,float range)
        {
            bool unchanged=true;
            int count=0;
            var armies=play.Game.Armies;
            for (int side=0;side<armies.Count;side++)
            {
                var owner=armies[side];
                for (int i=0;i<owner.Sites.Count;i++)
                {
                    var site=owner.Sites[i];
                    if (site.Host!=null || !play.View.ShowsSite(site) ||
                        (site.Position-port).sqrMagnitude>(range+14)*(range+14)) continue;
                    if (count==roofs.Count) roofs.Add(default);
                    if (roofs[count].Site!=site)
                    {
                        roofs[count]=field.ServiceCover(site,owner.Faction);
                        unchanged=false;
                    }
                    count++;
                }
            }
            if (count==roofs.Count) return unchanged;
            roofs.RemoveRange(count,roofs.Count-count);
            return false;
        }

        // Long wedges span up to 15 m between adjacent traces. Subdivide the
        // paint only, preserving both the exact shot limits and the bank holes.
        void PlotBand(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color color)
        {
            float width2=Mathf.Max((b-a).sqrMagnitude,(d-c).sqrMagnitude);
            var mid=(a+d)*.5f;
            bool cut=excavated && width2<=4 && field.NearExcavation(mid,3);
            if (width2>(cut ? .25f*.25f : 4))
            {
                var ab=(a+b)*.5f;
                var cd=(c+d)*.5f;
                PlotBand(a,ab,c,cd,color);
                PlotBand(ab,b,cd,d,color);
            }
            else if (cut) SurfaceBand(a,b,c,d,color,true);
            else
            {
                var p=Drape(a,true);
                var q=Drape(d,true);
                // A ridge or hollow can cross the diagonal even on undug land.
                if ((d-a).sqrMagnitude>.5f && Mathf.Abs(Drape(mid,true).y-(p.y+q.y)*.5f)>.04f)
                {
                    var ab=(a+b)*.5f;
                    var cd=(c+d)*.5f;
                    var ac=(a+c)*.5f;
                    var bd=(b+d)*.5f;
                    var center=(ab+cd)*.5f;
                    PlotBand(a,ab,ac,center,color);
                    PlotBand(ab,b,center,bd,color);
                    PlotBand(ac,center,c,cd,color);
                    PlotBand(center,bd,cd,d,color);
                }
                else Quad(p,Drape(b,true),q,Drape(c,true),color);
            }
        }

        // Creating a real Structure here would mark its footprint on the routing grid.
        internal static bool TryGunOrigin(Battlefield map,TrenchHub hub,out Vector3 origin)
        {
            var port=hub.Center-hub.Normal(0)*hub.Plan.Muzzle.x;
            origin=port.World(map.Natural(hub.Center)+hub.Plan.Muzzle.y);
            return origin.y>map.ViewedFloor(port) && origin.y>map.DugHeight(port,true);
        }

        void GunPreview(Blueprint plan,Vector2 at,float yaw,Structure existing=null)
        {
            var hub=new TrenchHub(plan,at,yaw,play.Game.Viewer);
            var wing=Vector2.Perpendicular(hub.Normal(0));
            bool valid=play.Mode==Tool.Select || play.Invalid==null;
            for (int side=-1;side<=1;side+=2)
                Trace(hub.Approach(0)+wing*side,hub.Sill(0),valid ? ivory : risk,groundPixel);
            if (!valid) return;

            if (!TryGunOrigin(field,hub,out var from))
            {
                Blocked(from.Ground());
                return;
            }
            var port=from.Ground();
            float range=Person.RangeAgainstInfantry(Role.Line,gunner:true);
            var key=(plan,at,yaw,field.SurveyRevision,field.SurfaceRevision,field.Sandbags.Count,existing);
            // Rays outlive the drawn fan when the cursor leaves the field.
            bool cached=SurveyRoofs(port,range) && gunPlot.Equals(key) &&
                (gunHoles==holes || !NewCraterNear(port,range,gunHoles));
            gunHoles=holes;
            if (!cached)
            {
                gunPlot=key;
                if (existing!=null)
                {
                    // The old breastwork is being replaced. Trace the rest of
                    // the neighbourhood with the same visibility as placement.
                    gunObstacles.Clear();
                    var span=Vector2.one*range;
                    foreach (var b in field.ShotCandidates(port-span,port+span))
                        if (b!=existing) gunObstacles.Add(b);
                }
                float half=!plan.Roofed ? 90 : Mathf.Atan2(Structure.BunkerPortHalfWidth,Structure.PortSetback)*Mathf.Rad2Deg;
                for (int i=0;i<=FanSteps;i++)
                {
                    var ray=Footprint.ToWorld(Vector2.up,Vector2.zero,yaw+half*(2f*i/FanSteps-1));
                    rays[i]=ray;
                    var target=port+ray*range;
                    var to=target.World(field.ViewedFloor(field.Size.Clamp(target))+Profile.Roster[(int)Role.Line].Eye);
                    // Pick traces public terrain and shells without mobile hulls or live services.
                    var hit=existing==null ? ShotPath.Pick(field,from,to) :
                        ShotPath.Toss(field,from,to,default,gunObstacles,skipServices:true,viewed:true);
                    foreach (var roof in roofs)
                    {
                        var d=roof.Center-port;
                        if ((d-ray*Mathf.Clamp(Vector2.Dot(ray,d),0,range)).sqrMagnitude<=roof.Radius*roof.Radius)
                            hit.Trace(roof,from,to);
                    }
                    rayReach[i]=range*hit.Time;
                    Debug.Assert(hit.Time>=0 && hit.Time<=1);
                }
            }

            if (!Again(fans,key,!cached,GunWash))
            {
                int start=vertexCount;
                // Stop each wedge at the shorter ray. Never paint through a corner
                // just because the next sample clears it.
                for (int i=1;i<=FanSteps;i++)
                {
                    var a=port;
                    var b=port;
                    float limit=Mathf.Min(rayReach[i-1],rayReach[i]);
                    for (float d=0;d<limit;d+=2)
                    {
                        float end=Mathf.Min(d+2,limit);
                        var c=port+rays[i-1]*end;
                        var e=port+rays[i]*end;
                        PlotBand(a,b,c,e,GunWash);
                        a=c;
                        b=e;
                    }
                }
                fans.Add(key,start,vertexCount);
            }
            // At squad zoom the range edge is off screen. Repeat the traverse
            // beside the barrel, leaving gaps wherever even this near arc is blocked.
            float near=Mathf.Max(2.6f,play.Rig.Span*.08f);
            for (int i=1;i<=FanSteps;i++)
            {
                float limit=Mathf.Min(rayReach[i-1],rayReach[i]);
                if (limit<.1f) continue;
                var left=port+rays[i-1]*limit;
                var right=port+rays[i]*limit;
                Trace(left,right,limit<range ? highlight : clear,groundPixel,step:1.5f);
                if (range>play.Rig.Span*.65f && limit>near)
                    Trace(port+rays[i-1]*near,port+rays[i]*near,clear,groundPixel);
                if (i==1 || i==FanSteps) Line(port,i==1 ? left : right,groundPixel,clear,
                    Mathf.CeilToInt(limit/Mathf.Clamp(pixel*28,1,5)));
            }
        }

        readonly Siltline.Site draft=new();
        void ServicePreview(Blueprint plan,Vector2 at,float yaw)
        {
            if (plan.Pad) { Ring(at,Siltline.Landing.PadRadius,pen,ivory,4); return; }
            if (!plan.ProvidesCare && plan.Type is not (Works.Relay or Works.Depot)) return;
            var force=play.Game.Own;
            draft.Type=plan.Type;
            if (plan.ProvidesCare) Ring(at,force.CareReach(draft),pen,ivory,4);
            if (draft.Node)
            {
                Ring(at,force.ResupplyReach,pen,clear,3);
                Ring(at,Skirmish.InfantryReach,pen,sage,2);
            }
            if (plan.Type==Works.Relay) Ring(at,plan.RadioReach,pen,planned,4);
            var (mast,linked)=play.Display.NearestMast(at);
            if (mast!=null)
            {
                // Limit distant links to the visible field around the ghost.
                float span=play.Rig.Span*(play.Rig.Lens.aspect+2);
                var end=Vector2.MoveTowards(at,mast.Position,span);
                if (linked) Trace(at,end,clear,pen,step:3);
                else Line(at,end,pen,highlight,Mathf.CeilToInt(Vector2.Distance(at,end)/5));
            }
            if (!plan.MendsVehicles || play.Conversion!=null) return;
            // Illustrate the rear centre slot. Bays() registers live truck routes
            // and may choose another face once work is complete.
            var back=Footprint.ToWorld(Vector2.down,Vector2.zero,yaw);
            var bay=at+back*(plan.Depth*.5f+4.5f);
            var turn=bay+back*BayApproach.Distance;
            var half=Routes.WreckSize(Role.Hauler);
            var edge=Vector2.Perpendicular(back)*half.y;
            var stop=bay-back*half.x;
            var tint=field.Size.Inside(turn,half.y) && field.Routes.Cruise(turn,bay,avoidTrench:true) ? ivory : highlight;
            Line(stop-edge,stop+edge,pen,tint);
            for (int side=-1;side<=1;side+=2)
            {
                Line(stop+edge*side,turn+edge*side,pen,tint,6);
                Line(bay+edge*side+back*2,bay,pen,tint);
            }
            Trace(turn,bay,tint,pen,step:2);
        }

        void Blocked(Vector2 at)
        {
            float r=Mathf.Max(.49f,pen*2);
            for (int s=-1;s<=1;s+=2)
            {
                var d=new Vector2(r,s*r);
                Trace(at-d,at+d,risk,pen);
            }
        }

        // Drape the actual rotated footprint over the terrain. No sampled
        // buildability grid: the tint is the current order's verdict.
        void Ground()
        {
            var plan=play.Plan;
            if (plan.Line) return;
            if (!play.UsingPlot && play.NearbyPlot is Vector2 plot)
            {
                var landing=clear;
                landing.a=.72f;
                Dashes(play.WorldMouse,plot,groundPixel,clear);
                Site(plot,landing,plan,play.BuildYaw);
                Ring(plot,.45f,groundPixel,clear);
            }
            if (plan.Gun) GunPreview(plan,play.BuildPoint,play.BuildYaw);
            else ServicePreview(plan,play.BuildPoint,play.BuildYaw);
            var wash=play.Invalid==null ? clear : risk;
            wash.a=play.Invalid==null ? .10f : .20f;
            var shape=(plan,play.BuildPoint,play.BuildYaw,field.Cuts.Count);
            if (Again(plots,shape,previousHoles!=holes && NewCraterNear(play.BuildPoint,plan.Ring ?
                Skirmish.PostRadius+Blueprint.Of(Works.Trench).Width/3 : plan.Radius,previousHoles),wash)) return;
            int start=vertexCount;
            FillGround(plan,wash);
            plots.Add(shape,start,vertexCount);
        }

        void FillGround(Blueprint plan,Color wash)
        {
            if (plan.Ring)
            {
                float half=Blueprint.Of(Works.Trench).Width/3;
                var last=Skirmish.PostRingPoint(play.BuildPoint,play.BuildYaw,Skirmish.PostRingSides-1);
                var edge=(last-play.BuildPoint).normalized*half;
                for (int i=0;i<Skirmish.PostRingSides;i++)
                {
                    var p=Skirmish.PostRingPoint(play.BuildPoint,play.BuildYaw,i);
                    var next=(p-play.BuildPoint).normalized*half;
                    PlotBand(last-edge,last+edge,p-next,p+next,wash);
                    last=p;
                    edge=next;
                }
                return;
            }
            int nx=Mathf.CeilToInt(plan.Width), nz=Mathf.CeilToInt(plan.Depth);
            var right=Footprint.ToWorld(Vector2.right,Vector2.zero,play.BuildYaw);
            var forward=Vector2.Perpendicular(right);
            Vector2 Corner(int x,int z) => play.BuildPoint+right*((x/(float)nx-.5f)*plan.Width)+
                forward*((z/(float)nz-.5f)*plan.Depth);
            for (int z=0;z<nz;z++)
            for (int x=0;x<nx;x++)
                PlotBand(Corner(x,z),Corner(x+1,z),Corner(x,z+1),Corner(x+1,z+1),wash);
        }

        // Measure turns over a trench width, independent of mouse sampling.
        // Keep every original vertex for verdicts and the advancing cut.
        internal static void Banks(List<Vector2> path,float half,List<float> along,List<Vector2> edges)
        {
            edges.Clear();
            along.Clear();
            along.Add(0);
            for (int i=1;i<path.Count;i++) along.Add(along[^1]+Vector2.Distance(path[i-1],path[i]));
            float length=along[^1], reach=Mathf.Min(half*2,length);
            Vector2 At(float d)
            {
                if (d<=0) return path[0];
                if (d>=length) return path[^1];
                int k=along.BinarySearch(d);
                if (k>=0) return path[k];
                k=~k;
                return Vector2.Lerp(path[k-1],path[k],(d-along[k-1])/(along[k]-along[k-1]));
            }
            for (int i=0;i<path.Count;i++)
            {
                // Reflect the last part of the stroke so a new, short leg
                // rotates the tip gradually instead of kicking it sideways.
                float a=along[i]-reach, b=along[i]+reach;
                var before=a<0 ? 2*path[0]-At(-a) : At(a);
                var after=b>length ? 2*path[^1]-At(2*length-b) : At(b);
                var incoming=(path[i]-before).normalized;
                var outgoing=(after-path[i]).normalized;
                var bisector=(incoming+outgoing).normalized;
                if (bisector==Vector2.zero) bisector=incoming;
                // Cap the mitre at the reach of a right-angle turn.
                float scale=half/Mathf.Max(.7071f,Vector2.Dot(bisector,incoming));
                var edge=Vector2.Perpendicular(bisector)*scale;
                // On hairpins even the outer ink edge must advance with the stroke.
                if (i>0) edge=Vector2.MoveTowards(edges[^1],edge,.8f*(along[i]-along[i-1]));
                edges.Add(edge);
            }
        }

        // Sample along both banks. Save the whole strip, including interior
        // grid points, so a held cursor or a change of verdict needs no resurvey.
        void Strip(Vector2 a,Vector2 b,Vector2 start,Vector2 end,float left,float right,Color tint,bool trench,int across=1)
        {
            var p=a+start*left;
            var q=a+start*right;
            var r=b+end*left;
            var s=b+end*right;
            var shape=(p,q,r,s,across,field.Cuts.Count,trench);
            if (Again(strips,shape,previousHoles!=holes && NewCraterNear((a+b)*.5f,Vector2.Distance(a,b)*.5f+
                2*Mathf.Max(start.magnitude,end.magnitude)*Mathf.Max(Mathf.Abs(left),Mathf.Abs(right)),previousHoles),tint)) return;
            int offset=vertexCount;
            int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max((r-p).magnitude,(s-q).magnitude)/.6f));
            for (int j=0;j<across;j++)
            {
                float u=j/(float)across, v=(j+1f)/across;
                var x=Vector2.Lerp(p,q,u);
                var y=Vector2.Lerp(p,q,v);
                var fromLeft=trench ? default : Drape(x);
                var fromRight=trench ? default : Drape(y);
                for (int i=1;i<=steps;i++)
                {
                    var l=Vector2.Lerp(p,r,i/(float)steps);
                    var h=Vector2.Lerp(q,s,i/(float)steps);
                    var nx=Vector2.Lerp(l,h,u);
                    var ny=Vector2.Lerp(l,h,v);
                    if (trench) SurfaceBand(x,y,nx,ny,tint,false);
                    else
                    {
                        var toLeft=Drape(nx);
                        var toRight=Drape(ny);
                        Quad(fromLeft,fromRight,toRight,toLeft,tint);
                        fromLeft=toLeft;
                        fromRight=toRight;
                    }
                    x=nx;
                    y=ny;
                }
            }
            strips.Add(shape,offset,vertexCount);
        }

        Color PreviewColor(int leg) => play.View.LegValid(leg,play.Invalid==null) ? clear : highlight;

        // Clip the original banks at the actual excavation. Recomputing a mitre
        // from the shortening leg makes the next bend twitch as the cut arrives.
        void Ribbon(List<Vector2> path,Blueprint plan,Color color,Assignment job=null,Face stretch=null)
        {
            bool preview=job==null;
            bool inspected=preview && path==play.PreviewRoute;
            bool trench=plan.Type==Works.Trench;
            float cover=inspected && !trench ? Battlefield.WallCoverReach(plan.Type) : 0;
            float pin=inspected && play.Linking ? play.PreviewMetres-play.LiveMetres : 0;
            float finished=preview ? 0 : stretch?.Broken ?? job.VisibleMetres, until=stretch?.To ?? float.MaxValue;
            float advancing=stretch!=null && !job.Stalled ? stretch.From+job.Dig(stretch)-finished : 0;
            bool head=!preview && !job.Stalled && (stretch==null ? job.Progress : stretch.Share)>0;
            float half=cover>0 ? cover : plan.Radius;
            bool distant=half<groundPixel*3;
            float rail=groundPixel*1.35f/half;
            bool banksReady=false;
            for (int i=1;i<path.Count;i++)
            {
                var a=path[i-1];
                var b=path[i];
                float length=Vector2.Distance(a,b);
                if (finished>=until) break;
                float last=Mathf.Min(length,until);
                until-=length;
                if (finished>=length) { finished-=length; continue; }
                b=Vector2.Lerp(a,b,last/length);
                if (pin>0)
                {
                    if (pin<=length && play.LiveMetres>groundPixel*10)
                        Ring(Vector2.Lerp(a,b,pin/length),Mathf.Max(.22f,groundPixel*4),groundPixel,highlight);
                    pin-=length;
                }
                float left=last-finished;
                float clip=finished/length;
                a=Vector2.Lerp(a,path[i],clip);
                finished=0;
                var tint=inspected ? PreviewColor(i) : color;
                if (head)
                {
                    var cross=Vector2.Perpendicular((b-a).normalized)*Mathf.Max(half+.12f,groundPixel*5);
                    Line(a-cross,a+cross,groundPixel,highlight);
                    head=false;
                }
                if (distant)
                {
                    // A gap narrower than the keylines shimmers at map scale.
                    Trace(a,b,tint,groundPixel,floor:!trench);
                    continue;
                }
                // The capped mitre and its outer ink rail fit within two half-widths.
                if (Outside(a,b,2*half))
                {
                    advancing-=left;
                    continue;
                }
                if (!banksReady)
                {
                    Banks(path,half,distances,banks);
                    banksReady=true;
                }
                var edge=Vector2.Lerp(banks[i-1],banks[i],last/length);
                var start=Vector2.Lerp(banks[i-1],banks[i],clip);
                if (preview && trench)
                {
                    var wash=tint;
                    wash.a=.25f;
                    Strip(a,b,start,edge,-1,1,wash,trench,4);
                }
                bool protectedSides=cover>0 && play.View.LegValid(i,play.Invalid==null);
                if (protectedSides)
                {
                    var wash=tint;
                    wash.a=.23f;
                    float face=Battlefield.WallHalfWidth(plan.Type)/cover;
                    Debug.Assert(face>0 && face<1);
                    for (int side=-1;side<=1;side+=2)
                        Strip(a,b,start,edge,side*face,side,wash,false,2);
                }
                // Keep the same two rails right up to the excavated metre.
                // The pale lead advances with work between cuts.
                if (advancing>0)
                {
                    float t=Mathf.Min(1,advancing/left);
                    var front=Vector2.Lerp(a,b,t);
                    var side=Vector2.Lerp(start,edge,t);
                    Rails(a,front,start,side,highlight);
                    advancing-=left;
                    if (t>=1) continue;
                    a=front;
                    start=side;
                }
                if (!preview || protectedSides)
                {
                    // Anchor dashes to the start of the order, even as its working end moves.
                    float span=Vector2.Distance(a,b), pitch=Mathf.Max(.74f,pixel*19);
                    if (span<.001f) continue;
                    for (float d=-Mathf.Repeat(distances[i]-length+last-span,pitch);d<span;d+=pitch)
                    {
                        float u=Mathf.Max(0,d)/span, v=Mathf.Min(span,d+pitch*.58f)/span;
                        if (v<=u) continue;
                        Rails(Vector2.Lerp(a,b,u),Vector2.Lerp(a,b,v),Vector2.Lerp(start,edge,u),Vector2.Lerp(start,edge,v),tint);
                    }
                    if (protectedSides && span>Mathf.Max(3*cover,pixel*40))
                    {
                        var along=(b-a).normalized;
                        var normal=Vector2.Perpendicular(along);
                        float size=Mathf.Min(.34f*cover,groundPixel*7);
                        for (int side=-1;side<=1;side+=2)
                        {
                            var p=(a+b+(start+edge)*side)*.5f;
                            var back=p-normal*(side*size*.6f);
                            Line(back-along*size,p,groundPixel,ivory);
                            Line(back+along*size,p,groundPixel,ivory);
                        }
                    }
                }
                else Rails(a,b,start,edge,tint);
            }
            if (inspected)
            {
                int previousLeg=-1;
                foreach (var (leg,point) in play.View.LineObstructions)
                {
                    // Adjacent legs sample the shared vertex twice. Mark each entry into blocked ground once.
                    if (leg!=previousLeg+1 || point!=path[leg-1])
                    {
                        var normal=Vector2.Perpendicular((path[leg]-path[leg-1]).normalized);
                        if (Vector2.Dot(normal,play.Rig.North)>0) normal=-normal;
                        Blocked(point+normal*(half+Mathf.Max(.6f,pen*3)));
                    }
                    previousLeg=leg;
                }
            }

            void Rails(Vector2 a,Vector2 b,Vector2 start,Vector2 edge,Color tint)
            {
                for (int side=-1;side<=1;side+=2)
                {
                    Strip(a,b,start,edge,side*(1-rail*1.5f),side*(1+rail*.42f),ink,trench);
                    Strip(a,b,start,edge,side*(1-rail),side,tint,trench);
                }
            }
        }

        float joinPulse, previousYaw;
        (bool start,bool end,bool fit) previousSnap;

        void LinePreview(Color color)
        {
            if (play.Construction==Works.Trench)
            {
                foreach (var hub in field.TrenchHubs)
                    if (hub.Side==play.Game.Own.Side && hub.Active) Sockets(hub,ivory);
                foreach (var job in play.Game.WorksInProgress)
                    if (!job.Line && job.Building==null && job.Plan.Placeable)
                        Sockets(new TrenchHub(job.Plan,job.Start,job.Yaw,job.Side),highlight);
            }
            var path=play.PreviewRoute;
            float radius=Mathf.Max(.28f,groundPixel*5);
            if (play.PreviewLength>0)
            {
                Ribbon(path,play.Plan,color);
                if (play.From.Attached)
                {
                    if (!play.To.Attached || play.From.Point!=play.To.Point) Landing(play.From,PreviewColor(1));
                }
                else Ring(path[0],radius,groundPixel,highlight);
                color=PreviewColor(path.Count-1);
            }
            var tip=path==null ? play.From : play.To;
            var at=path is { Count:>0 } ? path[^1] : play.BuildPoint;
            if (!tip.Attached) Ring(at,radius,groundPixel,color);
            else
            {
                // One target at the actual join. A short lead shows what
                // snapped, without a second target at the raw mouse position.
                if (!play.DiggingIn && (play.WorldMouse-tip.Point).sqrMagnitude>1)
                    Dashes(play.WorldMouse,tip.Point,groundPixel,color);
                Landing(tip,color);
            }
            if (play.Invalid!=null && play.View.LineObstructions.Count==0)
                Blocked(at-play.Rig.North*(radius+Mathf.Max(.7f,pen*3)));
        }

        void Landing(TrenchEnd end,Color color)
        {
            if (!end.Attached) return;
            if (end.Point!=end.Sill) Trace(end.Point,end.Sill,color,groundPixel);
            float limit=FloorLimit(end.Point);
            if (play.From.Attached && play.To.Attached && play.From.Point!=play.To.Point)
                limit=Mathf.Min(limit,Vector2.Distance(play.From.Point,play.To.Point)*.48f);
            float radius=Mathf.Min(limit,Mathf.Max(.46f,groundPixel*8)*(1+.26f*joinPulse));
            Ring(end.Point,radius,groundPixel,color,end.Planned ? 4 : 0,limit);
            for (int sign=-1;sign<=1;sign+=2)
            {
                var tick=fieldRight*(sign*radius);
                Line(end.Point+tick*.76f,end.Point+tick*1.5f,groundPixel,ivory);
            }
        }

        void Sockets(TrenchHub hub,Color color)
        {
            if ((hub.Center-play.WorldMouse).sqrMagnitude>22*22) return;
            for (int i=0;i<hub.Faces;i++)
            {
                var p=hub.Port(i);
                if (play.From.Attached && p==play.From.Point || play.To.Attached && p==play.To.Point ||
                    !play.Game.PortOpen(hub,i)) continue;
                Line(hub.Sill(i),p,groundPixel,color,3);
                Ring(p,Mathf.Max(.23f,groundPixel*4),groundPixel,color,limit:FloorLimit(p));
            }
        }

        // The footprint traced on the ground, a little outside the walls.
        void Outline(Structure b, Color color,Assignment job=null)
        {
            System.Span<Vector2> corners=stackalloc Vector2[4];
            for (int i=0;i<4;i++)
            {
                var p=b.Corner(i);
                corners[i]=p+(p-b.Center).normalized*.45f;
            }
            Border(corners,color,job==null ? -1 : 2*job.Progress*(Vector2.Distance(corners[0],corners[1])+Vector2.Distance(corners[0],corners[3])));
        }

        Group HoverOrder => play.Dragging ? null : play.Hovered;
        bool HasRoute(Group g) => (g.Pending || g.EnRoute) && play.Display.Way(g).Count>0;

        void DrawOrder(Group g,bool hovered=false)
        {
            if (!play.Display.CanMark(g)) return;
            bool focus=play.First==g && play.SelectedPerson>=0;
            var color=focus ? highlight : hovered ? highlight : ivory;
            float width=stroke*(focus ? 1.5f : hovered ? 1.25f : 1);
            fade=1-play.Rig.Wideness;
            for (int i = 0; fade>.01f && i < g.Reports.Length; ++i)
            {
                if (focus && i!=play.SelectedPerson) continue;
                if (!g.Reports[i].OnField) continue;
                var member=play.View.Member(g,i);
                // In selection mode FieldMembers places the ring.
                if (!g.Stats.Human || hovered || play.Mode!=Tool.Select)
                    Ring(member.Ground(),FieldView.Radius(g),width,color,vehicle:!g.Stats.Human,person:g.Stats.Human);
                if (g.Reports[i].FlightHeight>0)
                {
                    var foot=Drape(member.Ground());
                    var side=fieldRight.World(0)*groundPixel*.6f;
                    Quad(foot-side,foot+side,member+side,member-side,color);
                }
            }
            fade=1;
            if (!HasRoute(g)) return;
            var tone = g.Assault!=null ? highlight : g.Pending ? highlight : ivory;
            var end=Course(g.Course,play.View.Anchor(g).Ground(),stroke*.95f,tone);
            Watched(g,stroke*.95f);
            Ring(end,Mathf.Max(1.1f,stroke*6),stroke,tone,5);
        }

        void AssignmentCourse(Group g,Color tint)
        {
            if (!g.ActiveOrder) return;
            if (play.Display.CanMark(g) && HasRoute(g))
            {
                if (g==HoverOrder || play.Selection.Contains(g) || play.Rig.Span>=150) return;
            }
            Course(play.Display.Way(g),g.Position,stroke*2,tint);
            Watched(g,stroke*2);
        }

        // The pieces of a unit's way that reported weapons see.
        void Watched(Group g,float width) { foreach (var (from,to) in g.CourseFire) Line(from,to,width,risk); }

        // A group reports the next waypoint first. A freight road starts where the truck did.
        Vector2 Course(List<Vector2> path,Vector2 from,float width,Color color)
        {
            foreach (var next in path)
            {
                Dashes(from,next,width,color);
                from=next;
            }
            return from;
        }

        void SupplyGround()
        {
            var game=play.Game;
            var sites=game.Sites;
            Frame.Each((m:this,game,sites),sites.Count,static (x,i) =>
            {
                var (m,game,sites)=x;
                if (!game.CanSupplyTo(i)) return;
                var site=sites[i];
                int stores=game.ReportedStores(site);
                bool inactive=site.Priority==Urgency.Paused || stores<0;
                var color=inactive?quiet:
                    site.Truck?.Supply?.Blocked==true || Siltline.Site.LowSupply(stores,site.Goal)?risk:sage;
                m.Ring(site.Position,site.Plan.Radius+1,m.stroke*2,color,inactive?3:0);
                if (stores>0 && Skirmish.ServiceOpen(site))
                {
                    m.Ring(site.Position,game.Own.ResupplyReach,m.stroke,ivory,3);
                    m.Ring(site.Position,Skirmish.InfantryReach,m.stroke,sage);
                }
                if (site.Parent is { Lost:false }) m.Dashes(site.Parent.Position,site.Position,m.stroke*1.8f,color);
            },static (x,i) => Frame.Of(x.sites[i]));
            var units=game.OwnDesk.Units;
            Frame.Each((m:this,game,units),units.Count,static (x,i) =>
            {
                var (m,game,units)=x;
                var g=units[i];
                if (g.Role!=Role.Hauler) return;
                if (game.SupplyFor(g) is not SupplyLine line)
                {
                    if (!g.ActiveOrder && game.CanHaul(g) && g.ReportedReserve>0)
                        m.Ring(g.Position,game.Own.TruckReach,m.stroke,ivory,3);
                    return;
                }
                var tint=line.Destination?.Priority==Urgency.Paused?quiet:highlight;
                m.Dashes(line.Source.Position,line.Target?.Position??line.Destination.Position,m.stroke*3,tint);
                if (line.Bay is Vector2 bay) m.Ring(bay,2,m.stroke*2,tint);
                m.AssignmentCourse(g,tint);
            },static (x,i) => Frame.Of(x.units[i]));
        }

        public void Render()
        {
            previousCount=vertexCount;
            // All rings share the frame's stamp, including rings replayed without a mesh upload.
            previousCuts=ringCuts;
            ringCuts=field.Cuts.Count;
            previousHoles=holes;
            holes=field.ViewedCraters?.Holes.Count ?? 0;
            excavated=ringCuts!=0 || holes!=0;
            // Only the viewer's survey can move marks. A different survey has no shared prefix.
            bool reset=survey!=field.ViewedCraters || holes<previousHoles || bridgeRevision!=field.BridgeRevision ||
                treadRevision!=play.View.Trenches.TreadRevision;
            if (reset)
            {
                bridgeRevision=field.BridgeRevision;
                survey=field.ViewedCraters;
                previousHoles=gunHoles=holes;
                gunPlot=default;
                treadRevision=play.View.Trenches.TreadRevision;
            }
            rings.Next(reset);
            lines.Next(reset);
            strips.Next(reset);
            plots.Next(reset);
            fans.Next(reset);
            vertexCount=0;
            writing=recolored=false;
            Frame.Part(play.Display,static hud => hud.GroundControl());
            // Riding along, only the mark where a click sent them.
            bool low=play.Rig.LowView;
            if (play.Minimal || play.InAir || play.Site!=null || low && play.Pulse<=0) { Clear(); return; }
            if (!low) Frame.Part(play.Display,static hud => hud.FollowWays());
            if (play.Display.SupplyOpen || play.Rig.Covered) { Clear(); return; }
            stroke = Mathf.Clamp(play.Rig.Span*.0023f,.022f,.27f);
            var lens=play.Rig.Lens;
            pixel=play.Rig.Span/Mathf.Max(1,lens.pixelHeight);
            // The field has no roll. Only cull sideways, with room for late camera shake.
            fieldRight=play.Rig.Right;
            var fieldNorth=Vector2.Perpendicular(fieldRight);
            sideLimit=play.Rig.Span*(lens.aspect*.5f+.02f)+2*pixel;
            if (play.Rig.OnField) sideLimit=Mathf.Max(sideLimit,FieldCamera.FieldDepth(lens)*Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad)*lens.aspect+2*pixel);
            // A ground-space pixel along the view direction is foreshortened by the camera pitch.
            groundPixel=pixel/Mathf.Max(.5f,Mathf.Abs(lens.transform.forward.y));
            pen=Mathf.Max(.095f,Mathf.Max(stroke*1.65f,pixel*1.8f));
            if (low)
            {
                // The lens looks along the ground, wherever the mark lies.
                sideLimit=float.PositiveInfinity;
                Ring(play.Marker,2.95f-play.Pulse*2.81f,stroke*2,highlight,10);
                Upload();
                return;
            }
            Frame.Each(this,play.Game.Engineering.Passages.Count,static (m,i) =>
            {
                var play=m.play;
                var lane=play.Game.Engineering.Passages[i];
                if (lane.side!=play.Game.Viewer) return;
                var edge=Vector2.Perpendicular(lane.along)*(lane.mode==Travel.Foot ? .8f : 1.7f);
                var span=lane.along*3;
                m.Line(lane.at+edge-span,lane.at+edge+span,m.pen,clear,3);
                m.Line(lane.at-edge-span,lane.at-edge+span,m.pen,clear,3);
            });
            Frame.Each((m:this,fieldNorth),play.Game.Engineering.Jobs.Count,static (x,i) =>
            {
                var (m,fieldNorth)=x;
                var (play,fieldRight)=(m.play,m.fieldRight);
                var work=play.Game.Engineering.Jobs[i];
                if (work.Side!=play.Game.Viewer) return;
                float remaining=work.Progress*6;
                var at=work.At-fieldNorth*3;
                bool idle=work.Vehicle==null && work.Unit==null;
                m.WorkEdge(at-fieldRight*3,at+fieldRight*3,idle || work.Unit is { Pending:true } ? highlight : clear,ref remaining);
                m.Ring(work.At,WorkRadius,m.pen,idle ? highlight : planned,4);
            },static (x,i) => Frame.Of(x.m.play.Game.Engineering.Jobs[i]));
            Frame.Part(this,static m => m.play.Display.GroundTownBounds(m));
            // From where one of ours died to where the shot was seen to come from.
            foreach (var (from,to,strength) in play.Display.LossLines)
            {
                Color tint=highlight;
                tint.a*=strength;
                Line(from,to,stroke*2,tint,5);
                Ring(to,1.5f,stroke*2,tint);
            }
            // Where the gun that keeps a unit of ours waiting was last seen, broader for the one looked at.
            foreach (var g in play.Game.OwnDesk.Units)
                if (play.Display.HeldGun(g,out var keeper))
                {
                    bool lit=play.Hovered==g || play.First==g;
                    Color tint=FieldHud.enemyMark;
                    tint.a=lit ? .95f : .5f;
                    Ring(keeper.Position,Mathf.Max(3.5f,pixel*12),stroke*(lit ? 3 : 1.8f),tint,vehicle:true);
                }
            if (play.Display.FieldLayer==MapLayer.Supply) SupplyGround();
            // Drape the footprint like a supply radius. Buildings and the near plane clip it in world space.
            if (play.Display.ScoutSelected && play.Game.DronePose(play.First,play.View.tickFraction,out var scout))
            {
                fade=.6f;
                Ring(scout.Ground(),play.Display.ScoutRadius,groundPixel,ivory);
                fade=1;
            }
            // All routes share the terrain depth test so a roof hides the road beneath it.
            var hovered=HoverOrder;
            if (hovered!=null && play.Selection.Contains(hovered)) hovered=null;
            Frame.Each(this,play.Selection.Count,static (m,i) => m.DrawOrder(m.play.Selection[i]),static (m,i) => Frame.Of(m.play.Selection[i]));
            if (hovered!=null) Frame.Part((m:this,hovered),static x => x.m.DrawOrder(x.hovered,hovered:true));
            fade=1;

            // Draw each footprint once. A placement preview takes precedence over work and open roofs.
            bool preview=!play.OverHud && (play.Mode is Tool.Build or Tool.Rally) && !play.Modal;
            var conversion=preview ? play.Conversion : null;
            foreach (int id in play.OpenRoofs) Frame.Part((m:this,id,conversion),static x =>
            {
                var (m,id,conversion)=x;
                var play=m.play;
                var b=m.field.Structures[id];
                if (b.Holdable && b!=conversion && play.HouseWork(b)==null)
                    m.Outline(b,play.HoveredStructure==b ? highlight : ivory);
            });
            Frame.Each((m:this,conversion,fieldNorth),play.Game.WorksInProgress.Count,static (x,i) =>
            {
                var (m,conversion,fieldNorth)=x;
                var (play,fieldRight)=(m.play,m.fieldRight);
                var job=play.Game.WorksInProgress[i];
                var tint=job.Contested ? risk : job.Stalled ? highlight : play.HoveredWork==job ? highlight :
                    job.Helpers>0 ? clear : planned;
                if (job.Building!=null)
                {
                    if (job.Building!=conversion) m.Outline(job.Building,tint,job);
                }
                else if (!job.Line) m.Site(job.Start,tint,job.Plan,job.Yaw,job);
                else if (job.Faces.Count==0) m.Ribbon(job.Path,job.Plan,tint,job);
                // Whoever digs a stretch shows how far it is: the rest of its plan would lie on slopes the neighbours have cut.
                // It is drawn where nobody has begun, where the digging has stopped, and for the trench under the pointer.
                else foreach (var face in job.Faces)
                    if (!job.Finished(face) && (face.Share<=0 || face.Hand==null || face.Contested || job.Stalled || play.HoveredWork==job))
                        m.Ribbon(job.Path,job.Plan,tint,job,face);
                if (job.Stalled)
                {
                    var at=job.Line ? job.Focus : (job.Building?.Center ?? job.Start)-fieldNorth*((job.Building?.Radius ?? job.Plan.Radius)+1);
                    float r=Mathf.Max(.6f,m.pen*3);
                    for (int s=-1;s<=1;s+=2)
                    {
                        var bar=at+fieldRight*(s*r*.48f);
                        m.Trace(bar-fieldNorth*r,bar+fieldNorth*r,tint,r*.45f);
                    }
                }
            },static (x,i) => Frame.Of(x.m.play.Game.WorksInProgress[i]));
            if (play.Mode==Tool.Select && play.House is { HasFixedGun:true, Collapsed:false } gun &&
                gun.BuiltBy==play.Game.Viewer && !play.Modal) Frame.Part((m:this,gun),static x =>
            {
                var (m,gun)=x;
                var play=m.play;
                var plan=play.PreviewUpgrade ? Blueprint.Of(Works.Bunker) : gun.Row;
                if (play.PreviewUpgrade) m.Site(gun.Center,clear,plan,gun.Yaw);
                m.GunPreview(plan,gun.Center,gun.Yaw,gun);
            });
            if (play.Mode==Tool.Select)
                Frame.Each(this,play.Game.Sites.Count,static (m,i) =>
                {
                    var play=m.play;
                    var site=play.Game.Sites[i];
                    if (!site.Plan.Medical || site.Lost) return;
                    bool focus=play.Display.Clinic==site;
                    if (!focus && (play.Rig.Span>=95 || site.Capture>0)) return;
                    m.Ring(site.Position,play.Game.Own.CareReach(site),m.stroke*(focus?2.8f:1.4f),
                        site.Capture>0?risk:focus?sage:ivory,focus?0:5);
                    if (focus && play.Game.Wards.Of(site).Team is Group team && team.ReportedAt>=0 && team.LostAt<0)
                    {
                        m.Ring(team.Position,1.6f,m.stroke*2,sage);
                        m.AssignmentCourse(team,sage);
                    }
                },static (m,i) => Frame.Of(m.play.Game.Sites[i]));
            if (play.Pulse > 0) Ring(play.Marker, 2.95f-play.Pulse*2.81f, stroke*2, highlight, 10);
            if (play.Mode==Tool.AirStation && !play.Modal) Frame.Part(this,static m =>
            {
                var play=m.play;
                for (int i=0;i<play.Game.Armies.Count;i++)
                {
                    var army=play.Game.Armies[i];
                    if (play.Game.Relative(army.Side)>=0) continue;
                    var home=army.Sites[0];
                    if (play.View.ShowsSite(home))
                        m.Ring(home.Position,Skirmish.YardProtection(home),m.stroke*3,risk);
                }
                if (!play.OverHud)
                {
                    var point=play.WorldMouse;
                    bool valid=play.Invalid==null;
                    m.Ring(point,Mathf.Max(1,m.stroke*7),m.stroke*2,valid ? highlight : risk);
                    if (valid) m.Ring(point,Sortie.Radius,m.stroke*2,ivory,4);
                }
            });
            Frame.Part((m:this,preview,conversion,fieldNorth),static x => x.m.Placement(x.preview,x.conversion,x.fieldNorth));
            Upload();
        }

        void Placement(bool preview,Structure conversion,Vector2 fieldNorth)
        {
            if (preview)
            {
                Vector2 p = play.WorldMouse;
                Color c = play.Invalid == null ? clear : highlight;
                var snap=(play.From.Attached,play.To.Attached,play.UsingPlot || play.Fitted);
                bool turn=Mathf.Abs(Mathf.DeltaAngle(play.BuildYaw,previousYaw))>80;
                joinPulse=snap!=previousSnap || turn ? 1 : Mathf.Max(0,joinPulse-FilmTime.Step/.11f);
                previousSnap=snap;
                previousYaw=play.BuildYaw;
                if (play.Mode == Tool.Build && conversion == null) Ground();
                if (conversion!=null)
                {
                    if (play.Plan.UpgradeOf!=null)
                    {
                        Site(conversion.Center,c,play.Plan,conversion.Yaw);
                        GunPreview(play.Plan,conversion.Center,conversion.Yaw,conversion);
                    }
                    else
                    {
                        ServicePreview(play.Plan,conversion.Center,conversion.Yaw);
                        Outline(conversion,c);
                    }
                }
                else if (play.Mode==Tool.Build && play.Plan.Line) LinePreview(c);
                else if (play.Mode == Tool.Rally) Ring(p, 1.8f, stroke, highlight);
                else
                {
                    Site(play.BuildPoint,c,play.Plan,play.BuildYaw);
                    if (play.Invalid!=null) Blocked(play.BuildPoint-fieldNorth*(play.Plan.Radius+Mathf.Max(.65f,pen*3)));
                    if (play.AccessLength>0)
                    {
                        Ribbon(play.AccessRoute,Blueprint.Of(Works.Trench),c);
                        Landing(play.To,c);
                    }
                    if (play.Plan.Gun && play.From.Attached)
                    {
                        foreach (var hub in field.TrenchHubs)
                            if (hub.Side==play.Game.Own.Side && hub.Active && hub.Plan.Hub)
                                for (int i=0;i<hub.Faces;i++)
                                    if (hub.Port(i)==play.From.Point) Trace(hub.Sill(i),play.From.Point,c,groundPixel);
                    }
                    Landing(play.From,c);
                    if (play.Fitted && !play.Dragging && !play.From.Attached) Ring(p,.29f,groundPixel,highlight);
                }
            }
            else previousSnap=default;
        }

        void Upload()
        {
            if (vertexCount==0) { Clear(); return; }
            bool rebuild=previousCount!=vertexCount;
            if (writing) (points,previous)=(previous,points);
            Debug.Assert(vertexCount%4==0 && vertexCount<=previous.Length && vertexCount<=colors.Length);
            // Retire the index suffix before shrinking the vertex stream. Only empty frames clear the mesh.
            if (vertexCount<previousCount) mesh.SetTriangles(indices,0,vertexCount/4*6,0,false);
            const MeshUpdateFlags keep=MeshUpdateFlags.DontRecalculateBounds;
            if (writing || rebuild) mesh.SetVertices(previous,0,vertexCount,keep);
            if (recolored || rebuild) mesh.SetColors(colors,0,vertexCount,keep);
            // Every mark uses the same quad indices even as its points move.
            if (vertexCount>previousCount)
            {
                int count=vertexCount/4*6;
                if (indices.Capacity<count) indices.Capacity=Mathf.NextPowerOfTwo(count);
                while (indices.Count<count) indices.Add(FieldEffects.QuadCorner(indices.Count));
                mesh.SetTriangles(indices,0,count,0,false);
            }
            if (rebuild) Debug.Assert(mesh.vertexCount==vertexCount && mesh.GetIndexCount(0)==vertexCount/4*6);
            // After a resize, implicit bounds can still point to the previous plot.
            if (writing || rebuild) mesh.RecalculateBounds();
        }

        void Clear()
        {
            if (previousCount!=0) mesh.Clear();
        }

        public void Dispose()
        {
            Object.Destroy(material);
            Object.Destroy(mesh);
        }
    }
}
