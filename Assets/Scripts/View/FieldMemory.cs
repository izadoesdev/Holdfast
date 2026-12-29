using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        // Each compressed patch is four soft-edged quads.
        const int Buckets=256, Ways=4, PatchSize=16;
        const int Patches=Buckets*Ways, Wrappers=24, WrapperSize=20;
        const int WrapperStart=PatchSize*Patches;
        const int TrackVertices=WrapperStart+WrapperSize*Wrappers;
        readonly Patch[] paths=new Patch[Patches];
        // Four-metre bins link directly into the pressure table. A tuft only
        // needs the bins within a metre of its root, including across seams.
        const int Bin=4;
        readonly int Columns, Rows;
        readonly int[] firstPath;
        int pastureCount;
        readonly Vector2[] wraps=new Vector2[Wrappers];
        int wrapNext,trackCuts,trackHoles,trackRevision;
        CraterBed trackBed;
        float trackTime,nextWeather,trackLight;
        bool wrappersChanged,hasPaths;

        // Quads that lie on the map until newer ones take their place: corners in one stream and byte colours in
        // another, so a mark rewrites only its own entries. The first of them form rings, watched in blocks for digging.
        internal readonly struct Sheet
        {
            internal readonly Mesh Mesh;
            internal readonly ScarBlock[] Blocks;
            readonly Vector3[] points;
            readonly Color32[] tints;

            internal Sheet(Mesh mesh,Vector3[] points,Color32[] tints,int ringed) =>
                (Mesh,this.points,this.tints,Blocks)=(mesh,points,tints,new ScarBlock[ringed/ScarBlock.Size]);

            internal void Open(Bounds map,bool newestFirst=false)
            {
                Mesh.SetVertexBufferParams(points.Length,
                    new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3,0),
                    new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4,1));
                Mesh.SetVertexBufferData(points,0,0,points.Length);
                Mesh.SetVertexBufferData(tints,0,0,tints.Length,1);
                QuadIndices(Mesh,points.Length,newestFirst);
                Mesh.bounds=map;
            }

            // Returns the first of the four corners. The caller paints them.
            internal int Lay(int slot,Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool ground)
            {
                int n=slot*4;
                points[n]=a; points[n+1]=b; points[n+2]=c; points[n+3]=d;
                Blocks[slot/ScarBlock.Size].Write(points,n,ground);
                return n;
            }

            // Whether that one still lies there, with these two opposite corners to within 3 cm.
            internal bool Lies(int slot,Vector3 a,Vector3 c) =>
                (points[slot*4]-a).sqrMagnitude<.0009f && (points[slot*4+2]-c).sqrMagnitude<.0009f;

            internal void Send(int start,int length,bool shape=true,bool colour=true)
            {
                const MeshUpdateFlags keep=MeshUpdateFlags.DontRecalculateBounds;
                if (shape) Mesh.SetVertexBufferData(points,start,start,length,0,keep);
                if (colour) Mesh.SetVertexBufferData(tints,start,start,length,1,keep);
            }

            // Take away the prints whose ground was dug from under them.
            internal void Lift(Battlefield map,int cuts,int holes,bool reset)
            {
                for (int block=0;block<Blocks.Length;block++)
                {
                    if (!reset && !Blocks[block].Near(map,cuts,holes)) continue;
                    int start=block*ScarBlock.Size*4;
                    bool changed=false;
                    for (int n=start;n<start+ScarBlock.Size*4;n+=4)
                    {
                        if (points[n]==default || !Displaced(map,points,n,reset,print:true)) continue;
                        System.Array.Clear(points,n,4);
                        changed=true;
                    }
                    if (changed) Send(start,ScarBlock.Size*4,colour:false);
                }
            }
        }

        internal struct ScarRing
        {
            readonly int offset,count;
            int cursor;
            internal int Pending { get; private set; }
            internal int Written { get; private set; }

            internal ScarRing(int offset,int count) : this() => (this.offset,this.count)=(offset,count);

            internal int Next()
            {
                Written++;
                int slot=offset+cursor;
                if (++cursor==count) cursor=0;
                if (Pending<count) Pending++;
                return slot;
            }

            // Send what was written since the last time, in two parts only where it crosses the end of the ring.
            internal void Upload(in Sheet sheet)
            {
                if (Pending==0) return;
                int start=Pending==count ? 0 : (cursor+count-Pending)%count, first=Mathf.Min(Pending,count-start);
                sheet.Send((offset+start)*4,first*4);
                if (Pending>first) sheet.Send(offset*4,(Pending-first)*4);
                Pending=0;
            }
        }

        void UploadMarks(float time)
        {
            steps.Upload(soles);
            ruts.Upload(wheels);
            pocks.Upload(scars);
            craters.Upload(scars);
            foreach (var (start,end) in scarTints) scars.Send(start,end-start);
            scarTints.Clear();
            lastUpload=time;
        }

        internal struct ScarBlock
        {
            internal const int Size=16;
            Vector2 low,high,nextLow,nextHigh;
            bool occupied,writing;

            internal void Write(Vector3[] points,int start,bool ground)
            {
                if (ground)
                {
                    if (!writing) nextLow=nextHigh=points[start].Ground();
                    writing=true;
                    for (int i=start;i<start+4;i++)
                    {
                        var at=points[i].Ground();
                        nextLow=Vector2.Min(nextLow,at);
                        nextHigh=Vector2.Max(nextHigh,at);
                    }
                }
                // The old suffix stays live until the ring replaces its last slot.
                if ((start+4)%(Size*4)!=0) return;
                low=nextLow; high=nextHigh;
                occupied=writing;
                writing=false;
            }

            internal readonly bool Near(Battlefield field,int first,int firstHole=0)
            {
                if (!occupied && !writing) return false;
                var holes=field.ViewedCraters?.Holes;
                for (int i=first;i<field.Cuts.Count;i++)
                {
                    var (a,b,_)=field.Cuts[i];
                    if (Touches(a,b,Landscape.CutReach)) return true;
                }
                if (holes!=null)
                    for (int i=firstHole;i<holes.Count;i++)
                        if (Touches(holes[i].At,holes[i].At,holes[i].Radius+1)) return true;
                return false;
            }

            readonly bool Touches(Vector2 a,Vector2 b,float reach)
            {
                var min=Vector2.Min(a,b)-Vector2.one*reach;
                var max=Vector2.Max(a,b)+Vector2.one*reach;
                return occupied && Battlefield.Overlap(low,high,min,max) ||
                    writing && Battlefield.Overlap(nextLow,nextHigh,min,max);
            }
        }

        internal struct Patch
        {
            public int Cell,Next;
            public Vector2 Point,Axis,Travel;
            public bool Rut,Pasture;
            public byte Printed;
            Vector2 previousLay;
            float pressure,since,sampled;

            public readonly float HalfLength => Pasture ? (Rut ? .98f : .91f) : (Rut ? .89f : .78f);
            public readonly float HalfWidth => Pasture ? (Rut ? .48f : .57f) : (Rut ? .284f : .445f);

            readonly float Remaining(float now) => Mathf.Max(0,pressure-(now-since)*(Rut ? .017f : .026f));

            const float WearStart=1.9f;
            static float Wear(float strength) => Mathf.Clamp01((strength-WearStart)*.186f);

            public readonly byte Opacity(float strength,bool road)
            {
                float peak=Pasture ? (Rut ? 113 : 92) : Rut ? (road ? 55 : 84) : road ? 25 : 64;
                return (byte)Mathf.RoundToInt(peak*Wear(strength));
            }

            public readonly float Flattening(Vector2 root,float now)
            {
                var delta=root-Point;
                if (delta.sqrMagnitude>=1) return 0;
                float along=Vector2.Dot(delta,Axis)/HalfLength;
                float across=Vector2.Dot(delta,Vector2.Perpendicular(Axis))/HalfWidth;
                float weight=1-along*along-across*across;
                if (weight<=0) return 0;
                // Looking at a plant must never advance the weathering sample.
                float strength=Remaining(Mathf.Max(now,sampled));
                // A first passage bends the stems before it exposes soil.
                // The deeper mat lifts as the visible lane grows back in.
                float pressed=Mathf.Clamp01(strength/WearStart);
                float bend=.6f*pressed*(2-pressed)+.4f*Wear(strength);
                return Mathf.SmoothStep(0,1,weight)*bend;
            }

            public readonly Vector2 Lay(float now)
            {
                const float turnTime=.16f;
                float age=Mathf.Max(now,sampled)-since;
                return age>=turnTime ? Travel : Vector2.Lerp(previousLay,Travel,Mathf.SmoothStep(0,1,age/turnTime));
            }

            public float Pressure(float now)
            {
                // Keep forward decay anchored to the contact. On rewind, carry
                // only the pressure that survived the last weathering sample.
                if (now<sampled)
                {
                    previousLay=Lay(sampled);
                    pressure=Remaining(sampled);
                    since=now;
                }
                sampled=now;
                return Remaining(now);
            }

            public void Press(int cell,Vector2 point,Vector2 axis,bool wheel,float now)
            {
                float previous=Cell==cell ? Pressure(now) : 0;
                // A second pass can arrive while stems are still turning.
                // Start at their current lean and keep the printed lane fixed.
                previousLay=previous>0 ? Lay(now) : axis;
                Travel=axis;
                if (previous==0)
                {
                    Cell=cell;
                    Point=point;
                    Axis=axis;
                    Rut=wheel;
                }
                else if (Printed==0)
                {
                    // A return trip strengthens the path instead of reversing
                    // its tangent. Once visible it must not swim underfoot.
                    if (Vector2.Dot(Axis,axis)<0) axis=-axis;
                    float share=1/(1+previous);
                    Axis=Vector2.Lerp(Axis,axis,share).normalized;
                    Point=Vector2.Lerp(Point,point,share);
                }
                since=sampled=now;
                pressure=Mathf.Min(10,previous+(wheel ? 1.7f : 1));
            }
        }

        // Called only by actual visible wheel and boot contacts. A road
        // remembered outside the camera never learns about unseen traffic.
        void Traffic(Vector2 p,Vector2 along,bool wheel,Vector2 travel=default)
        {
            if (!map.Size.Inside(p,1) || along.sqrMagnitude<.0001f) return;
            int cell=2*(1+(int)p.x+(int)p.y*map.Width)+(wheel ? 1 : 0);
            int bucket=(int)(unchecked((uint)cell*2654435761u)>>24)*Ways;
            int slot=bucket;
            float least=float.MaxValue;
            for (int i=bucket;i<bucket+Ways;i++)
            {
                ref var other=ref paths[i];
                if (other.Cell==cell) { slot=i; break; }
                // Let established paths weather naturally. A passing boot
                // may evict a stray contact, never a visible stretch of road.
                float strength=other.Pressure(trackTime);
                if (other.Printed==0 && strength<least) { least=strength; slot=i; }
            }
            ref var patch=ref paths[slot];
            if (patch.Cell!=cell)
            {
                if (patch.Printed>0) return;
                if (patch.Cell!=0) RetirePath(slot);
                patch.Pasture=!map.OnRoad(p) && Intact(p);
                if (patch.Pasture)
                {
                    ref int head=ref firstPath[PathBin(cell)];
                    patch.Next=head;
                    head=slot+1;
                    if (++pastureCount==1) landscape.Traffic=this;
                }
            }
            var direction=patch.Pasture && travel.sqrMagnitude>1e-8f ? travel : along;
            patch.Press(cell,p,direction.normalized,wheel,trackTime);
            hasPaths=true;
        }

        int PathBin(int cell)
        {
            int metre=cell/2-1;
            return metre%map.Width/Bin+Columns*(metre/map.Width/Bin);
        }

        void RetirePath(int slot)
        {
            ref var patch=ref paths[slot];
            if (patch.Pasture)
            {
                ref int link=ref firstPath[PathBin(patch.Cell)];
                while (link!=slot+1) link=ref paths[link-1].Next;
                link=patch.Next;
                // Road prints still weather, but no tuft needs to search empty bins.
                if (--pastureCount==0 && burnt.Count==0) landscape.Traffic=null;
            }
            patch=default;
        }

        // Overlapping prints press down what is still upright. Opposing
        // passes shorten the horizontal reach without lifting the tuft.
        internal struct GrassBend
        {
            float total;
            Vector2 sum;
            public float Pressure { get; private set; }
            public readonly Vector2 Lay => total>0 ? sum/total : default;

            public void Add(in Patch patch,Vector2 root,float now)
            {
                float weight=patch.Flattening(root,now);
                if (weight<=0) return;
                Pressure+=(1-Pressure)*weight;
                sum+=patch.Lay(now)*weight;
                total+=weight;
            }

            // What fire has eaten doesn't lie down to any side.
            public void Shorten(float share) => Pressure+=(1-Pressure)*share;
        }

        internal GrassBend GrassPressure(Vector2 root,float now)
        {
            GrassBend bend=default;
            // The plant pass precedes WeatherTracks on a clock reset.
            now=Mathf.Max(now,trackTime);
            int x0=Mathf.Max(0,(int)root.x-1)/Bin, z0=Mathf.Max(0,(int)root.y-1)/Bin;
            int x1=Mathf.Min(Columns-1,(int)(root.x+1)/Bin);
            int z1=Mathf.Min(Rows-1,(int)(root.y+1)/Bin);
            for (int z=z0;z<=z1;z++)
            for (int x=x0;x<=x1;x++)
            for (int link=firstPath[z*Columns+x];link!=0;)
            {
                ref readonly var patch=ref paths[link-1];
                link=patch.Next;
                bend.Add(patch,root,now);
            }
            foreach (var patch in charred) bend.Shorten(Eaten(patch,root));
            return bend;
        }

        bool Uncut(Vector2 p) => map.GroundWeight(p)<.08f;
        bool Intact(Vector2 p) => map.Routes.Free(p,Travel.Foot) && !map.Sheltered(p) && Uncut(p);

        // An excavation running parallel to a lane can take just one shoulder.
        const float Taper=.68f;
        bool SupportsLane(Vector2 p,Vector2 along,Vector2 side)
        {
            if (!Intact(p) || !Intact(p+along) || !Intact(p-along)) return false;
            if (map.GroundVersion==0) return true;
            if (!Uncut(p+side) || !Uncut(p-side)) return false;
            side*=Taper;
            return Uncut(p+along+side) && Uncut(p+along-side) &&
                Uncut(p-along+side) && Uncut(p-along-side);
        }

        // A new trench can pass under just the outer edge of an old impact.
        // Retire only the pieces whose backing actually moved.
        internal static bool Displaced(Battlefield field,Vector3[] points,int start,bool reset=false,bool print=false)
        {
            for (int i=start;i<start+4;i++)
            {
                var p=points[i];
                var at=p.Ground();
                float cut=field.CutWeight(at);
                if (!reset && cut<=.13f && !(field.ViewedCraters?.Weight(at)>0)) continue;
                // Treads and soles sit 9–16 mm above the surface, including the rim.
                if (print)
                {
                    float lift=p.y-field.GroundHeight(at,cut,field.Natural(at));
                    if (lift<0 || lift>.026f) return true;
                }
                else if (Mathf.Abs(p.y-GroundPoint(field,at,cut).y)>.01f) return true;
            }
            return false;
        }

        void ExcavateScars(bool reset)
        {
            wheels.Lift(map,trackCuts,trackHoles,reset);
            soles.Lift(map,trackCuts,trackHoles,reset);
            for (int block=0;block<scars.Blocks.Length;block++)
            {
                if (!reset && !scars.Blocks[block].Near(map,trackCuts,trackHoles)) continue;
                int start=block*ScarBlock.Size;
                for (int i=start;i<start+ScarBlock.Size;i++)
                {
                    int n=i*4;
                    if (scarTint[n].a==0 || wallStamps[i].Owner!=0 || !Displaced(map,scarAt,n,reset)) continue;
                    System.Array.Clear(scarTint,n,4);
                    ScarRange(scarTints,n,4);
                }
            }
        }

        bool GroundChanged => trackCuts!=map.Cuts.Count || trackBed!=map.ViewedCraters ||
            trackHoles!=(trackBed?.Holes.Count ?? 0);

        void WeatherTracks(float time)
        {
            bool due=time>=nextWeather || time<trackTime || time==trackTime && trackLight!=Landscape.DaylightFactor;
            bool rebuilt=GroundChanged || trackRevision!=map.Routes.Revision;
            if (due || rebuilt)
            {
                nextWeather=time+.24f;
                trackLight=Landscape.DaylightFactor;
                if (hasPaths) WeatherPaths(time,rebuilt);
            }
            bool reset=time<trackTime || trackCuts>map.Cuts.Count || trackBed!=map.ViewedCraters;
            if (reset || GroundChanged) ExcavateScars(reset);
            trackTime=time;
            if (rebuilt)
            {
                trackCuts=map.Cuts.Count;
                trackBed=map.ViewedCraters;
                trackHoles=trackBed?.Holes.Count ?? 0;
                trackRevision=map.Routes.Revision;
                for (int i=0;i<wraps.Length;i++)
                    if (wraps[i]!=Vector2.zero && !Intact(wraps[i]))
                    {
                        System.Array.Clear(trackTint,WrapperStart+i*WrapperSize,WrapperSize);
                        wraps[i]=default;
                        wrappersChanged=true;
                    }
            }
            if (!wrappersChanged) return;
            tracks.Send(WrapperStart,WrapperSize*Wrappers);
            wrappersChanged=false;
        }

        void WeatherPaths(float time,bool rebuilt)
        {
            hasPaths=false;
            int first=Patches,end=0;
            bool geometry=false;
            // Orders blends unlit colours. Let the exposed earth and the
            // dry shoulders darken with the field, even on a paused relight.
            var earth=Color32.Lerp(new Color32(6,6,7,0),new Color32(35,23,12,0),trackLight);
            var straw=Color32.Lerp(new Color32(10,12,11,0),new Color32(68,55,26,0),trackLight);
            for (int i=0;i<paths.Length;i++)
            {
                ref var patch=ref paths[i];
                if (patch.Cell==0) continue;
                // A whole turn can fit between two weather samples. Keep the
                // last displayed pose when moving the clock back.
                if (time<trackTime && patch.Pasture) patch.Pressure(trackTime);
                float strength=patch.Pressure(time);
                Vector2 p=patch.Point, along=patch.Axis*patch.HalfLength;
                var side=Vector2.Perpendicular(patch.Axis)*patch.HalfWidth;
                if ((rebuilt || patch.Printed==0 && strength>2) && !SupportsLane(p,along,side)) strength=0;
                if (patch.Printed==0 && strength<=2)
                {
                    if (strength==0) RetirePath(i);
                    else hasPaths=true;
                    continue;
                }
                int offset=PatchSize*i;
                hasPaths|=strength>0;
                bool road=!patch.Pasture && map.OnRoad(p);
                byte alpha=patch.Opacity(strength,road);
                if (alpha==patch.Printed && (!patch.Pasture || trackTint[offset].r==earth.r)) continue;
                first=Mathf.Min(first,i);
                end=i+1;
                if (patch.Printed==0)
                {
                    Crease(offset,p,along,side);
                    geometry=true;
                }
                var tint=patch.Pasture ? earth : road ? new Color32(41,34,26,0) : new Color32(62,44,24,0);
                tint.a=alpha;
                // Keep the grass texture through the transparent shoulders.
                // Neighbouring ends overlap in soil colour along the lane.
                for (int k=offset;k<offset+PatchSize;k+=4)
                {
                    trackTint[k]=tint;
                    trackTint[k+1]=patch.Pasture ? earth : default;
                    trackTint[k+2]=trackTint[k+3]=patch.Pasture ? straw : default;
                }
                patch.Printed=alpha;
                if (strength==0) RetirePath(i);
            }
            Debug.Assert(pastureCount>=0 && (hasPaths || pastureCount==0));
            if (end>first) tracks.Send(first*PatchSize,(end-first)*PatchSize,geometry);
        }

        Vector3 Grass(Vector2 p,float offset) => p.World(map.Elevation(p)+offset);

        void Crease(int offset,Vector2 p,Vector2 along,Vector2 side)
        {
            var middle=Grass(p,.011f);
            var left=Grass(p+side,.007f);
            var right=Grass(p-side,.007f);
            var front=Grass(p+along,.007f);
            var back=Grass(p-along,.007f);
            for (int i=0;i<4;i++)
            {
                var forward=i<2 ? along : -along;
                var edge=(i&1)==0 ? side : -side;
                imprints[offset++]=middle;
                imprints[offset++]=i<2 ? front : back;
                imprints[offset++]=Grass(p+forward+edge*Taper,.007f);
                imprints[offset++]=(i&1)==0 ? left : right;
            }
        }

        // The opened cloth packet, its paper lining and torn tie stay by the
        // attendant's knee. All five small folds share the footprint draw.
        public void Dressing(Vector2 p,Vector2 forward)
        {
            if (!Intact(p) || forward.sqrMagnitude<.5f) return;
            int first=WrapperStart+wrapNext*WrapperSize;
            wraps[wrapNext]=p;
            wrapNext=(wrapNext+1)%Wrappers;
            wrappersChanged=true;
            Vector2 across=Vector2.Perpendicular(forward);
            Fold(-.083f,-.049f,.173f,.111f,.008f,new Color32(16,14,11,99));
            Fold(-.078f,-.052f,.144f,.099f,.012f,new Color32(59,57,36,222));
            Fold(-.051f,-.041f,.102f,.078f,.014f,new Color32(146,135,101,215));
            Fold(-.076f,-.052f,.142f,.042f,.018f,new Color32(85,77,47,232));
            p+=forward*.012f+across*.077f;
            forward=(forward+across*.52f).normalized;
            across=Vector2.Perpendicular(forward);
            Fold(.004f,-.03f,.013f,.132f,.011f,new Color32(148,143,112,192));

            void Fold(float x,float y,float width,float length,float lift,Color32 tint)
            {
                var corner=p+across*x+forward*y;
                var a=across*width;
                var b=forward*length;
                imprints[first]=Grass(corner,lift);
                imprints[first+1]=Grass(corner+a,lift);
                imprints[first+2]=Grass(corner+a+b,lift+.003f);
                imprints[first+3]=Grass(corner+b-a*.074f,lift+.008f);
                for (int i=0;i<4;i++) trackTint[first++]=tint;
            }
        }
    }
}
