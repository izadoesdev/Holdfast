using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        // Reserve the tail of the existing track mesh. Each compressed patch
        // is four soft-edged quads, independent of the short-lived print ring.
        const int Buckets=256, Ways=4, PatchSize=16;
        const int Patches=Buckets*Ways, Wrappers=24, WrapperSize=20;
        const int WrapperStart=Count*4+PatchSize*Patches;
        const int TrackVertices=WrapperStart+WrapperSize*Wrappers;
        readonly Patch[] paths=new Patch[Patches];
        readonly Vector2[] wraps=new Vector2[Wrappers];
        int wrapNext,trackCuts,trackRevision;
        float trackTime,nextWeather;
        bool wrappersChanged,hasPaths;

        internal struct Patch
        {
            public int Cell;
            public Vector2 Point,Axis;
            public bool Rut;
            public byte Printed;
            float pressure,since,sampled;

            float Remaining(float now) => Mathf.Max(0,pressure-(now-since)*(Rut ? .017f : .026f));

            public float Pressure(float now)
            {
                // Keep forward decay anchored to the contact. On rewind, carry
                // only the pressure that survived the last weathering sample.
                if (now<sampled)
                {
                    pressure=Remaining(sampled);
                    since=now;
                }
                sampled=now;
                return Remaining(now);
            }

            public void Press(int cell,Vector2 point,Vector2 axis,bool wheel,float now)
            {
                float previous=Cell==cell ? Pressure(now) : 0;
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
        void Traffic(Vector2 p,Vector2 along,bool wheel)
        {
            if (!Battlefield.Inside(p,1) || along.sqrMagnitude<.0001f) return;
            int cell=2*(1+(int)p.x+(int)p.y*Battlefield.Width)+(wheel ? 1 : 0);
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
            if (patch.Cell!=cell && patch.Printed>0) return;
            patch.Press(cell,p,along.normalized,wheel,trackTime);
            hasPaths=true;
        }

        bool Intact(Vector2 p) => map.Routes.Free(p,Travel.Foot) && !map.Sheltered(p) &&
            map.CutWeight(p)<.08f && !map.Bridge(p) && map.Shore(p)>.08f;

        // A new trench can pass under just the outer edge of an old impact.
        // Retire only the pieces whose backing actually moved.
        internal static bool Displaced(Battlefield field,Vector3[] points,int start)
        {
            for (int i=start;i<start+4;i++)
            {
                var p=points[i];
                var at=p.Ground();
                if (field.CutWeight(at)>.13f && Mathf.Abs(p.y-GroundPoint(field,at).y)>.01f) return true;
            }
            return false;
        }

        void ExcavateScars()
        {
            for (int i=0;i<ScarCount;i++)
            {
                int n=i*4;
                if (scarTint[n].a==0 || wallStamps[i].Owner!=0 || !Displaced(map,scarAt,n)) continue;
                System.Array.Clear(scarTint,n,4);
                swept=true;
            }
        }

        void WeatherTracks(float time)
        {
            bool due=time>=nextWeather || time<trackTime;
            trackTime=time;
            bool rebuilt=trackCuts!=map.Cuts.Count || trackRevision!=map.Routes.Revision;
            if (due || rebuilt)
            {
                nextWeather=time+.24f;
                if (hasPaths) WeatherPaths(time,rebuilt);
            }
            if (rebuilt)
            {
                if (trackCuts!=map.Cuts.Count) ExcavateScars();
                trackCuts=map.Cuts.Count;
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
            Publish(WrapperStart,WrapperSize*Wrappers,true);
            wrappersChanged=false;
        }

        void WeatherPaths(float time,bool rebuilt)
        {
            hasPaths=false;
            int first=Patches,end=0;
            bool geometry=false;
            for (int i=0;i<paths.Length;i++)
            {
                ref var patch=ref paths[i];
                if (patch.Cell==0) continue;
                float strength=patch.Pressure(time);
                if (patch.Printed==0 && strength<=2)
                {
                    if (strength==0) patch=default;
                    else hasPaths=true;
                    continue;
                }
                int offset=Count*4+PatchSize*i;
                Vector2 p=patch.Point, along=patch.Axis*(patch.Rut ? .89f : .78f);
                if ((patch.Printed==0 || rebuilt) && (!Intact(p) || !Intact(p+along) || !Intact(p-along)))
                    strength=0;
                hasPaths|=strength>0;
                bool road=map.OnRoad(p);
                float peak=patch.Rut ? (road ? 55 : 84) : road ? 25 : 64;
                byte alpha=(byte)Mathf.RoundToInt(peak*Mathf.Clamp01((strength-1.9f)*.186f));
                if (alpha==0 && strength==0 && patch.Printed==0) { patch=default; continue; }
                if (alpha==patch.Printed) continue;
                first=Mathf.Min(first,i);
                end=i+1;
                if (patch.Printed==0)
                {
                    Vector2 side=Vector2.Perpendicular(patch.Axis)*(patch.Rut ? .284f : .445f);
                    Crease(offset,p,along,side);
                    geometry=true;
                }
                bool wet=map.Shore(p)<3;
                var tint=wet ? new Color32(21,21,17,alpha) :
                    road ? new Color32(41,34,26,alpha) : new Color32(62,44,24,alpha);
                for (int k=0;k<PatchSize;k+=4) trackTint[offset+k]=tint;
                patch.Printed=alpha;
                if (strength==0) patch=default;
            }
            if (end>first) Publish(Count*4+first*PatchSize,(end-first)*PatchSize,geometry);
        }

        void Publish(int start,int length,bool geometry)
        {
            const MeshUpdateFlags keep=MeshUpdateFlags.DontRecalculateBounds;
            if (geometry) tracks.SetVertexBufferData(imprints,start,start,length,0,keep);
            tracks.SetVertexBufferData(trackTint,start,start,length,1,keep);
        }

        Vector3 Grass(Vector2 p,float offset) => p.World(map.Elevation(p)+offset);

        void Crease(int offset,Vector2 p,Vector2 along,Vector2 side)
        {
            var middle=Grass(p,.011f);
            for (int i=0;i<4;i++)
            {
                var forward=i<2 ? along : -along;
                var edge=(i&1)==0 ? side : -side;
                imprints[offset++]=middle;
                imprints[offset++]=Grass(p+forward,.007f);
                imprints[offset++]=Grass(p+forward+edge*.68f,.007f);
                imprints[offset++]=Grass(p+edge,.007f);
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
