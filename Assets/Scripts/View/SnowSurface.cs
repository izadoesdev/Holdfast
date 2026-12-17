using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace Siltline
{
    internal enum SnowMark { Boot, Wheel, Track, Body, Blood, Blast }

    // One persistent surface per winter match. History is area, not a list of
    // events. Only allocate the strips that have actually felt a contact.
    internal sealed class SnowSurface : System.IDisposable
    {
        const int Size=Landscape.Size;
        // A contact centred inside the field can extend onto the surrounding ground.
        readonly int Across,Down,Columns;
        int Index(int x,int z) => (z+1)*Columns+x+1;
        const int Scale=16, Pad=4, Side=Size*Scale+2*Pad;
        const int Strips=8, Lines=Side/Strips, Cells=Lines*Side;
        const float Margin=(float)Pad/Scale;
        static readonly int MapId=Shader.PropertyToID("_SnowRelief");
        static readonly int AreaId=Shader.PropertyToID("_SnowArea");

        sealed class Patch
        {
            internal readonly NativeArray<byte>[] Rows=new NativeArray<byte>[Strips];
            internal Vector2 Origin;
            internal MeshRenderer Ground;
            internal Bounds Bounds;
            internal Texture2D Texture;
            internal int Dirty;
            internal bool Marked;
        }

        readonly Battlefield field;
        readonly Patch[] patches;
        readonly List<Patch> marked;
        readonly List<Patch> visible;
        readonly Stack<Texture2D> spare=new();
        readonly MaterialPropertyBlock block=new();
        readonly NativeArray<byte> empty=new(Cells,Allocator.Persistent);
        readonly Plane[] planes=new Plane[6];
        int tested;
        bool close;

        internal SnowSurface(Battlefield field)
        {
            this.field=field;
            Across=field.Width/Size;
            Down=field.Height/Size;
            Columns=Across+2;
            patches=new Patch[Columns*(Down+2)];
            marked=new(patches.Length);
            visible=new(patches.Length);
            for (int z=-1;z<=Down;z++)
            for (int x=-1;x<=Across;x++)
                patches[Index(x,z)]=new Patch { Origin=new Vector2(x*Size-Margin,z*Size-Margin) };
        }

        internal void Register(Vector2Int key,MeshRenderer ground)
        {
            if (key.x< -1 || key.x>Across || key.y< -1 || key.y>Down) return;
            var bounds=ground.bounds;
            bounds.Expand(new Vector3(0,3,0)); // Also cover later cuts.
            var patch=patches[Index(key.x,key.y)];
            patch.Ground=ground;
            patch.Bounds=bounds;
        }

        internal bool Boot(Vector2 point,Vector2 forward,float scale) =>
            Stamp(SnowMark.Boot,point,forward,.158f*scale,.322f*scale,.82f);

        // The soot and the cut follow the same broad lobes. Sampling a unit
        // direction keeps their proportions as the size of the blast changes.
        const float MaxBlastReach=1.5f;

        internal static float BlastReach(Vector2 at,Vector2 axis,Vector2 ray)
        {
            float along=Vector2.Dot(axis,ray);
            var p=at*.73f+ray*1.51f;
            float lobe=Mathf.PerlinNoise(p.x,p.y)-.5f;
            return Mathf.Clamp(.83f+along*(.29f*along+.13f)+1.13f*lobe,.47f,MaxBlastReach);
        }

        readonly struct BlastCut
        {
            readonly float radius,scatter,lip;
            public float Extent => MaxBlastReach*radius+scatter+2*lip;

            public BlastCut(float radius)
            {
                this.radius=radius;
                scatter=Mathf.Min(.17f,radius*.21f);
                lip=.065f+radius*.066f;
            }

            public int Depth(Vector2 at,Vector2 axis,Vector2 d,float load)
            {
                float distance=d.magnitude;
                float reach=radius*BlastReach(at,axis,d/Mathf.Max(distance,.001f));
                if (distance>=reach+scatter+2*lip) return 0;
                // Small breaks in the crust stay the same size in world space.
                // Only some of the displaced snow settles back along the lip.
                var p=(at+d)*5.3f;
                float crust=Mathf.Clamp((Mathf.PerlinNoise(p.x,p.y)-.5f)*3,-1,1);
                float edge=reach+scatter*crust;
                float t=distance/edge;
                float bowl=Mathf.Clamp01((1-t*t)*1.12f);
                float bank=Mathf.Clamp01(1-Mathf.Abs((distance-edge)/lip-1))*Mathf.Clamp01(crust*2);
                return Mathf.RoundToInt(load*((9.6f+1.4f*crust)*bowl-4*bank));
            }
        }

        static float Press(float edge) => Mathf.Clamp01(.5f-edge*11);

        // 6.25 cm texels, with identical samples on both sides of the seam
        // so filtering and the oblique view into a rut cross patches cleanly.
        internal bool Stamp(SnowMark kind,Vector2 at,Vector2 forward,float width,float length,
            float strength=1,float travel=0,float trackPitch=.26f)
        {
            if (!field.Layout.Winter || !field.Size.Inside(at) || field.Bridge(at) || field.Shore(at)<.28f ||
                field.Bed(at)<.15f || Landscape.BareSoil(field,at) ||
                width<=0 || length<=0 || strength<=0) return false;
            forward=forward.sqrMagnitude>.0001f ? forward.normalized : Vector2.up;
            var side=Vector2.Perpendicular(forward);
            float w=Mathf.Max(.045f,width*.5f), l=Mathf.Max(.045f,length*.5f);
            const float WickRadiusSquared=1.78f;
            BlastCut blast=default;
            float rx,ry;
            if (kind==SnowMark.Blast)
            {
                blast=new BlastCut(w);
                rx=ry=blast.Extent;
            }
            else if (kind==SnowMark.Blood) rx=ry=Mathf.Sqrt(WickRadiusSquared)*Mathf.Max(w,l);
            else
            {
                rx=Mathf.Abs(side.x)*w+Mathf.Abs(forward.x)*l+.16f;
                ry=Mathf.Abs(side.y)*w+Mathf.Abs(forward.y)*l+.16f;
            }
            int x0=Mathf.Max(-1,Mathf.FloorToInt((at.x-rx-Margin)/Size));
            int z0=Mathf.Max(-1,Mathf.FloorToInt((at.y-ry-Margin)/Size));
            int x1=Mathf.Min(Across,(int)((at.x+rx+Margin)/Size));
            int z1=Mathf.Min(Down,(int)((at.y+ry+Margin)/Size));
            // Record pressure. The ground shader knows how much snow is
            // available to displace at each point across a verge.
            strength=Mathf.Clamp01(strength);
            for (int z=z0;z<=z1;z++)
            for (int x=x0;x<=x1;x++)
            {
                var patch=patches[Index(x,z)];
                var rel=at-patch.Origin;
                int left=Mathf.Max(0,(int)((rel.x-rx)*Scale));
                int right=Mathf.Min(Side-1,(int)((rel.x+rx)*Scale));
                int first=Mathf.Max(0,(int)((rel.y-ry)*Scale));
                int last=Mathf.Min(Side-1,(int)((rel.y+ry)*Scale));
                for (int j=first;j<=last;j++)
                {
                    int strip=j/Lines;
                    ref var row=ref patch.Rows[strip];
                    for (int i=left;i<=right;i++)
                    {
                        var d=new Vector2((i+.5f)/Scale,(j+.5f)/Scale)-rel;
                        float across=Mathf.Abs(Vector2.Dot(d,side)), along=Vector2.Dot(d,forward);
                        float u=across/w, v=along/l;
                        int depth=0, stain=0;
                        if (kind==SnowMark.Blast)
                        {
                            if (d.sqrMagnitude>rx*rx) continue;
                            depth=blast.Depth(at,forward,d,strength);
                        }
                        else if (kind==SnowMark.Blood)
                        {
                            // Wet edges wick through the same little channels
                            // as a stain grows. World coordinates prevent a seam
                            // between neighbouring patches or a swimming edge.
                            float r2=u*u+v*v;
                            if (r2>WickRadiusSquared) continue;
                            float wick=0;
                            if (width>.23f)
                            {
                                var world=d+at;
                                wick=(Mathf.PerlinNoise(world.x*6,world.y*6)-.5f)*1.15f+
                                    (Mathf.PerlinNoise(world.x*15,world.y*15)-.5f)*.63f;
                            }
                            float dose=Mathf.Clamp01(1.17f-r2+wick*Mathf.Min(r2,1))*strength;
                            stain=Mathf.RoundToInt(15*dose); // Dye follows the existing relief.
                        }
                        else
                        {
                            float edge;
                            float force=strength;
                            if (kind is SnowMark.Track or SnowMark.Wheel)
                            {
                                // Fade the whole cross-section at either end.
                                // Overlapping segments then keep the same lip.
                                edge=across-w;
                                force*=Press(Mathf.Abs(along)-l);
                                bool tyre=kind==SnowMark.Wheel;
                                float pitch=tyre ? .18f : trackPitch;
                                float t=(travel+along+(tyre ? across*.56f : 0))/pitch;
                                float lug=Mathf.Clamp01(2-5*Mathf.Abs(t-Mathf.Round(t)));
                                // Slots in the middle and squared shoulders distinguish
                                // broad steel shoes from a narrow herringbone tyre.
                                float channel=Mathf.Clamp01(1-Mathf.Abs(u-.58f)*8);
                                force*=tyre ? .42f+.32f*lug :
                                    .61f+(.38f-.24f*channel)*lug-.06f*channel;
                            }
                            else
                            {
                                // A boot's narrow waist leaves a distinct heel.
                                // The sole presses deeper than a shoulder or
                                // hip, less than a rolling tyre.
                                if (kind==SnowMark.Boot)
                                {
                                    float waist=Mathf.Clamp01(1-Mathf.Abs(v+.26f)*3.7f);
                                    u*=1+.31f*waist-.11f*v;
                                    force*=.55f*(1-.5f*waist);
                                }
                                else force*=.4f;
                                // Approximate signed distance along the ellipse
                                // normal, so the lip has the same width at a
                                // long heel as along the side of the sole.
                                float radius=Mathf.Sqrt(u*u+v*v);
                                float gx=u/w, gy=v/l;
                                edge=radius<.01f ? -Mathf.Min(w,l) :
                                    radius*(radius-1)/Mathf.Sqrt(gx*gx+gy*gy);
                            }
                            float bank=Mathf.Clamp01(1-Mathf.Abs(edge-.076f)*13);
                            depth=Mathf.RoundToInt(force*(11*Press(edge)-4*bank));
                        }
                        if ((depth|stain)==0) continue;
                        if (!row.IsCreated)
                        {
                            if (!patch.Marked) { marked.Add(patch); patch.Marked=true; }
                            row=new NativeArray<byte>(Cells,Allocator.Persistent);
                        }
                        int index=(j%Lines)*Side+i;
                        int old=row[index], prior=Depth(old);
                        // A later tread flattens displaced powder. Piled snow
                        // never raises the bottom of a previous impression.
                        depth=prior>0 || depth>0 ? Mathf.Max(depth,prior) : Mathf.Min(depth,prior);
                        int pixel=(depth&15) | (Mathf.Max(stain,old>>4)<<4);
                        if (pixel==old) continue;
                        row[index]=(byte)pixel;
                        patch.Dirty|=1<<strip;
                    }
                }
            }
            return true;
        }

        // Signed pressure in the low nibble (-4 .. 11), stain in the high.
        static int Depth(int pixel) => (pixel&15)>11 ? (pixel&15)-16 : pixel&15;

        internal Vector3 Sample(Vector2 at)
        {
            if (!field.Size.Inside(at)) return default;
            var patch=patches[Index((int)at.x/Size,(int)at.y/Size)];
            var local=(at-patch.Origin)*Scale;
            int j=(int)local.y;
            var row=patch.Rows[j/Lines];
            if (!row.IsCreated) return default;
            int pixel=row[(j%Lines)*Side+(int)local.x], depth=Depth(pixel);
            return new Vector3(Mathf.Max(0,depth)/11f,Mathf.Max(0,-depth)/4f,(pixel>>4)/15f);
        }

        // The existing terrain frustum decides which textures are resident.
        // At chart zoom the shader has already faded all contact detail.
        internal void View(Plane[] frustum,bool show)
        {
            if (close==show && (!show || SameView(frustum))) return;
            close=show;
            if (close) frustum.CopyTo(planes,0);
            visible.Clear();
            tested=0;
            CheckPatches();
        }

        void CheckPatches()
        {
            for (;tested<marked.Count;tested++)
            {
                var p=marked[tested];
                if (close && GeometryUtility.TestPlanesAABB(planes,p.Bounds)) visible.Add(p);
                else if (p.Texture)
                {
                    p.Ground.SetPropertyBlock(null);
                    spare.Push(p.Texture);
                    p.Texture=null;
                }
            }
        }

        // Landscape rewrites its six planes in place when the camera moves.
        bool SameView(Plane[] frustum)
        {
            for (int i=0;i<planes.Length;i++)
                if (planes[i].distance!=frustum[i].distance || !planes[i].normal.Equals(frustum[i].normal)) return false;
            return true;
        }

        internal void Flush()
        {
            if (!close) return;
            // A first imprint can arrive between View and Flush. Check each
            // newly marked patch once, even while the camera is stationary.
            CheckPatches();
            foreach (var p in visible)
            {
                if (!p.Texture)
                {
                    p.Texture=spare.Count!=0 ? spare.Pop() :
                        new Texture2D(Side,Side,TextureFormat.R8,false,true) {
                            name="Snow relief", filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp
                        };
                    block.SetTexture(MapId,p.Texture);
                    block.SetVector(AreaId,new Vector4(p.Origin.x,p.Origin.y,Scale,1f/Side));
                    p.Ground.SetPropertyBlock(block);
                    p.Dirty=(1<<Strips)-1;
                }
                if (p.Dirty==0) continue;
                var data=p.Texture.GetPixelData<byte>(0);
                for (int i=0;i<Strips;i++)
                    if ((p.Dirty&(1<<i))!=0)
                        NativeArray<byte>.Copy(p.Rows[i].IsCreated ? p.Rows[i] : empty,0,data,i*Cells,Cells);
                p.Texture.Apply(false,false);
                p.Dirty=0;
            }
        }

        public void Dispose()
        {
            foreach (var p in marked)
            {
                for (int i=0;i<Strips;i++) if (p.Rows[i].IsCreated) p.Rows[i].Dispose();
                if (p.Texture) Object.Destroy(p.Texture);
            }
            foreach (var texture in spare) Object.Destroy(texture);
            empty.Dispose();
        }
    }
}
