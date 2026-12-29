using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // An upright block in the way of a light. A house is as high over each spot as its walls and roof stood there.
    internal readonly struct Blind
    {
        internal readonly Vector2 At, Along, Half;
        internal readonly float Foot, Top;
        internal readonly bool House;
        readonly FieldView.TownShadows.Relief relief;

        internal Blind(Vector2 at,Vector2 along,Vector2 half,float foot,float top,bool house=false,FieldView.TownShadows.Relief relief=null) =>
            (At,Along,Half,Foot,Top,House,this.relief)=(at,along,half,foot,top,house,relief);

        internal bool Even => relief==null;
        internal float Over(Vector2 local) => relief==null ? Top : Mathf.Min(Top,Foot+relief.At(local.x,local.y));
    }

    public sealed partial class FieldView
    {
        readonly List<(Routes.Strip print,float foot,float top)> scenery=new(64);

        // Everything round a light that stands in its way, as it is drawn now.
        internal void Standing(Vector2 at,float reach,List<Blind> found)
        {
            found.Clear();
            foreach (var b in buildings.Round(at,reach))
            {
                var house=b.Data;
                if (house.Cleared || !Near(house.Center,house.Half.magnitude)) continue;
                float foot=house.Foundation;
                if (house.Collapsed)
                {
                    // A heap slopes to its rim. Half its height blocks as much as all of it.
                    float heap=.5f*house.Heap.Top;
                    if (heap>0) found.Add(new(house.Center,house.ToWorld(Vector2.left)-house.Center,house.Half,foot,foot+heap));
                    continue;
                }
                float top=foot+(house.RoofRemains ? house.Height : house.WallHeight);
                var along=house.ToWorld(Vector2.left)-house.Center;
                if (house.City==null) found.Add(new(house.Center,along,house.Half,foot,top,house.BuiltBy==0,townShadows.Heights(b)));
                else foreach (var part in house.City.Parts) found.Add(new(house.ToWorld(part.center),along,part.size*.5f,foot,top,true));
            }
            scenery.Clear();
            game.Map.Standing(at,reach,scenery);
            foreach (var (print,foot,top) in scenery) found.Add(new(print.Center,print.Axis,print.Half,foot,top));
            foreach (var team in groups)
                foreach (var f in team) Body(f);
            foreach (var f in sightings.Values)
                if (CurrentPose(f)) Body(f);

            bool Near(Vector2 centre,float size) => (centre-at).sqrMagnitude<(reach+size)*(reach+size);

            void Body(Figure f)
            {
                if (!f.Shown || !Near(f.DisplayPoint.Ground(),5)) return;
                if (f.Vehicle is { } rig)
                {
                    foreach (var (box,part) in rig.Plates)
                    {
                        if (!part || !part.gameObject.activeInHierarchy) continue;
                        var middle=part.TransformPoint(box.center);
                        var side=part.TransformVector(Vector3.right*box.extents.x);
                        var ahead=part.TransformVector(Vector3.forward*box.extents.z);
                        float rise=part.TransformVector(Vector3.up*box.extents.y).magnitude;
                        found.Add(new(middle.Ground(),side.Ground().normalized,new(side.magnitude,ahead.magnitude),middle.y-rise,middle.y+rise));
                    }
                    return;
                }
                if (!f.Placed || f.Act==null) return;
                // From his hips to the crown of his head, as wide as his shoulders.
                const float wide=.24f;
                Vector3 hips=f.Act.At(Takes.Hips), head=f.Act.At(Takes.Head);
                var lean=(head-hips).Ground();
                float length=lean.magnitude;
                found.Add(new((.5f*(hips+head)).Ground(),length>.01f ? lean/length : Vector2.right,new(.5f*length+wide,wide),
                    f.DisplayPoint.y,Mathf.Max(hips.y,head.y)+.5f*wide));
            }
        }
    }

    public sealed partial class FieldEffects
    {
        // What a fire or a flash cannot reach past, and what the walls it falls on give back to the street (docs/FORMULAS.md, Firelight).
        // Every light has a round map. Along each of its rays the map keeps, ring by ring, how steeply the light has to
        // climb to clear all that stood in the way so far. So one picture serves the ground and the walls at any height.
        sealed class FireShade
        {
            static readonly int Map=Shader.PropertyToID("_FireShade");
            const int Rays=256, Rings=96, Slots=6, Fine=8, Sectors=Rays/8, Bands=Rings/Fine;
            // Farther out, the shadows run on as they are. FireShade in ReflectedSky.hlsl uses the same.
            internal const float Reach=64;
            // What is nearer to the middle of a flame than its own width stands in the flame.
            const float Rough=.5f;

            struct Slot
            {
                internal Vector3 Light;
                internal float Radius, Reach;
                internal int Flash; // which light of this picture it belongs to
                internal int Used, Made;
                internal bool Bare;
            }

            readonly Slot[] slots=new Slot[Slots];
            readonly int[] assigned=new int[Slots];
            Texture2DArray maps;
            Texture2D sheet;
            readonly List<Blind> stands=new(256);
            readonly Vector2[] ways=new Vector2[Rays];
            readonly float[] far=new float[Rings], rise=new float[Rays*Rings], near=new float[Rays*Rings];
            readonly float[] share=new float[Rays+1], edge=new float[Rays+1], soft=new float[Rays+1];
            // Where each ray first meets a house front, how much of the light falls there, and which way the front looks.
            readonly (float at,float light,Vector2 normal,float area)[] fronts=new (float,float,Vector2,float)[Rays];
            readonly float[] given=new float[(Sectors+1)*Bands], thrown=new float[Sectors+1];
            readonly ushort[] texels=new ushort[4*Rays*Rings];

            internal FireShade()
            {
                for (int i=0;i<Rays;i++)
                {
                    float angle=2*Mathf.PI*(i+.5f)/Rays;
                    ways[i]=new(Mathf.Cos(angle),Mathf.Sin(angle));
                }
                for (int k=0;k<Rings;k++) far[k]=Reach*Laws.Square((k+.5f)/Rings);
            }

            internal void Dispose()
            {
                if (maps) Object.Destroy(maps);
                if (sheet) Object.Destroy(sheet);
            }

            void Open()
            {
                maps=new(Rays,Rings,Slots,TextureFormat.RGBAHalf,false,true) { name="Fire shade",filterMode=FilterMode.Bilinear,
                    wrapModeU=TextureWrapMode.Repeat,wrapModeV=TextureWrapMode.Clamp };
                maps.Apply(false,true);
                sheet=new(Rays,Rings,TextureFormat.RGBAHalf,false,true) { name="Fire shade sheet" };
            }

            // Gives each light in the picture its map, and those that shine for the first time a new one at once. What stood
            // for the rank becomes the number of the map, from two on, or one where nothing stands in the way.
            internal void Assign(FieldView view,Vector4[] flashes)
            {
                if (!maps) Open();
                Shader.SetGlobalTexture(Map,maps);
                int now=Time.frameCount;
                bool made=false;
                for (int pass=0;pass<2;pass++)
                for (int j=0;j<flashes.Length && flashes[j].w>0;j+=2)
                {
                    ref int map=ref assigned[j/2];
                    if (pass==0) map=Find(flashes,j,now);
                    else if (map<0)
                    {
                        map=0;
                        for (int i=1;i<Slots;i++) if (slots[i].Used<slots[map].Used) map=i;
                        slots[map]=new() { Flash=j,Used=now };
                        Make(view,map,flashes);
                        made=true;
                    }
                    if (pass==1) flashes[j+1].w=Mathf.Sign(flashes[j+1].w)*(slots[map].Bare ? 1 : map+2);
                }
                // Men walk, turrets turn and flames sway, so in every frame without a new light the oldest map in the picture is
                // made again, from where its light is now. A flame stands low over its hull: a map that waited for it to move far
                // enough threw the hull's shadow metres out or in at once, and a fifth of the light on the street jumped.
                if (made) return;
                int stale=-1;
                for (int i=0;i<Slots;i++)
                    if (slots[i].Used==now && (stale<0 || slots[i].Made<slots[stale].Made)) stale=i;
                if (stale>=0) Make(view,stale,flashes);
            }

            int Find(Vector4[] flashes,int flash,int now)
            {
                Vector3 light=flashes[flash];
                var bounds=flashes[flash+1];
                float radius=Mathf.Sqrt(bounds.x), reach=Mathf.Min(Mathf.Sqrt(bounds.y),.8f*Reach);
                for (int i=0;i<Slots;i++)
                {
                    ref var slot=ref slots[i];
                    // Within a quarter of its width a flame throws the same shadows.
                    if (slot.Used==now || slot.Made==0 || slot.Reach<reach || (slot.Light-light).sqrMagnitude>Laws.Square(.25f*radius) ||
                        Mathf.Abs(slot.Radius-radius)>.25f*radius) continue;
                    slot.Used=now;
                    slot.Flash=flash;
                    return i;
                }
                return -1;
            }

            void Make(FieldView view,int index,Vector4[] flashes)
            {
                ref var slot=ref slots[index];
                var bounds=flashes[slot.Flash+1];
                slot.Light=flashes[slot.Flash];
                slot.Radius=Mathf.Sqrt(bounds.x);
                slot.Reach=Mathf.Min(Reach,1.25f*Mathf.Sqrt(bounds.y));
                slot.Made=Time.frameCount;
                view.Standing(slot.Light.Ground(),slot.Reach,stands);
                slot.Bare=!Draw(stands,slot.Light,slot.Radius);
                if (slot.Bare) return;
                sheet.SetPixelData(texels,0);
                sheet.Apply(false);
                Graphics.CopyTexture(sheet,0,0,maps,index,0);
            }

            // False where nothing stands in its way.
            internal bool Draw(List<Blind> stands,Vector3 light,float radius)
            {
                System.Array.Fill(rise,float.NegativeInfinity);
                System.Array.Clear(near,0,near.Length);
                System.Array.Clear(fronts,0,fronts.Length);
                bool any=false;
                foreach (var stand in stands) any|=Block(stand,light,Mathf.Max(Rough,radius));
                if (!any) return false;
                GiveBack();
                Soften(radius);
                return true;
            }

            bool Block(in Blind stand,Vector3 light,float within)
            {
                var off=light.Ground()-stand.At;
                Vector2 along=stand.Along, across=Vector2.Perpendicular(along), half=stand.Half;
                var from=new Vector2(Vector2.Dot(off,along),Vector2.Dot(off,across));
                var gap=new Vector2(half.x-Mathf.Abs(from.x),half.y-Mathf.Abs(from.y));
                bool inside=gap.x>0 && gap.y>0, below=inside && light.y<stand.Over(from);
                // A flame on a hull stands in it, not behind it, and laps round what it touches: the shadow of a body nearer to its
                // middle than its own width sinks away, and is gone where the middle is inside. At a hard edge the whole shadow
                // would come and go at once. In a house the walls hold the flame, except where its window is.
                float sunk=0;
                if (!stand.House)
                {
                    var beside=new Vector3(Mathf.Max(0,-gap.x),Mathf.Max(0,light.y-stand.Top,stand.Foot-light.y),Mathf.Max(0,-gap.y));
                    float clear=beside.magnitude/within;
                    if (clear<=0) return false;
                    sunk=Mathf.Max(0,1/clear-1);
                }
                bool window=below && Mathf.Min(gap.x,gap.y)<1.5f;

                float distance=off.magnitude, size=half.magnitude;
                int first=0, count=Rays;
                if (distance>size)
                {
                    float middle=Mathf.Atan2(-off.y,-off.x), side=Mathf.Asin(size/distance);
                    first=Mathf.FloorToInt((middle-side)*Rays/(2*Mathf.PI));
                    count=Mathf.CeilToInt(side*Rays/Mathf.PI)+2;
                }
                bool any=false;
                for (int n=0;n<count;n++)
                {
                    int ray=((first+n)%Rays+Rays)%Rays;
                    var way=new Vector2(Vector2.Dot(ways[ray],along),Vector2.Dot(ways[ray],across));
                    float left=way.x==0 ? float.PositiveInfinity : 1/Mathf.Abs(way.x), up=way.y==0 ? float.PositiveInfinity : 1/Mathf.Abs(way.y);
                    float inX=Enter(from.x,way.x,half.x,left,out float outX), inY=Enter(from.y,way.y,half.y,up,out float outY);
                    float enters=Mathf.Max(inX,inY), leaves=Mathf.Min(outX,outY);
                    if (leaves<=Mathf.Max(0,enters) || enters>=Reach) continue;
                    if (below)
                    {
                        // Out through the nearest wall, where the window is.
                        if (window && (outX<outY)==(gap.x<gap.y) && (gap.x<gap.y ? way.x*from.x : way.y*from.y)>0) continue;
                        any=true;
                        Raise(ray,leaves,stand.Over(from+way*leaves)-light.y);
                        continue;
                    }
                    if (leaves<=within) continue;
                    any=true;
                    float starts=Mathf.Max(enters,within);
                    if (stand.Even)
                    {
                        Raise(ray,starts,stand.Top-light.y);
                        // From above, its far edge throws the shadow.
                        if (stand.Top<light.y) Raise(ray,leaves,stand.Top-light.y);
                    }
                    else
                        for (float at=starts+.05f;at<leaves;at+=.5f) Raise(ray,at,stand.Over(from+way*at)-light.y);
                    if (!stand.House || enters<=0 || fronts[ray].light>0 && fronts[ray].at<=enters) continue;
                    // The share of all its light that falls on the front within this ray: the solid angle over that of a ball.
                    float low=stand.Foot-light.y, high=stand.Over(from+way*(enters+.6f))-light.y;
                    float seen=(high/Mathf.Sqrt(high*high+enters*enters)-low/Mathf.Sqrt(low*low+enters*enters))*2*Mathf.PI/Rays;
                    var normal=inX>inY ? -Mathf.Sign(way.x)*along : -Mathf.Sign(way.y)*across;
                    float facing=Mathf.Max(.1f,-Vector2.Dot(normal,ways[ray]));
                    fronts[ray]=(enters,seen,normal,(high-low)*enters*2*Mathf.PI/Rays/facing);
                }
                return any;

                static float Enter(float at,float way,float half,float inverse,out float leaves)
                {
                    if (way==0)
                    {
                        leaves=Mathf.Abs(at)<half ? float.PositiveInfinity : float.NegativeInfinity;
                        return float.NegativeInfinity;
                    }
                    float middle=(way>0 ? -at : at)*inverse;
                    leaves=middle+half*inverse;
                    return middle-half*inverse;
                }

                void Raise(int ray,float at,float over)
                {
                    int ring=Mathf.CeilToInt(Rings*Mathf.Sqrt(at/Reach)-.5f);
                    if (ring>=Rings) return;
                    int cell=ring*Rays+ray;
                    float steep=over/at-sunk;
                    if (steep<=rise[cell]) return;
                    rise[cell]=steep;
                    near[cell]=1/at;
                }
            }

            // House fronts spread .3 of what falls on them, assumed, by the cosine law, as a disc as large as they are.
            void GiveBack()
            {
                const float back=.3f;
                System.Array.Clear(given,0,given.Length);
                const int wide=Rays/Sectors;
                for (int s=0;s<Rays;s+=wide)
                {
                    float sum=0, area=0;
                    Vector2 middle=default, normal=default;
                    for (int i=s;i<s+wide;i++)
                    {
                        var front=fronts[i];
                        if (front.light<=0) continue;
                        sum+=front.light;
                        area+=front.area;
                        middle+=front.light*front.at*ways[i];
                        normal+=front.light*front.normal;
                    }
                    if (sum<=0) continue;
                    middle/=sum;
                    normal.Normalize();
                    // On a sheet turned halfway to it.
                    float strength=.5f*back*sum/Mathf.PI, disc=area/Mathf.PI;
                    for (int b=0;b<Bands;b++)
                    {
                        // No finer than the places it is worked out for.
                        float at=far[b*Fine+Fine/2], spread=disc+Laws.Square(at*(2*Mathf.PI/Sectors));
                        for (int a=0;a<Sectors;a++)
                        {
                            var way=at*ways[a*wide+wide/2]-middle;
                            float ahead=Vector2.Dot(way,normal);
                            if (ahead<=0) continue;
                            float squared=way.sqrMagnitude;
                            given[b*(Sectors+1)+a]+=strength*ahead/(Mathf.Sqrt(squared)*(squared+spread));
                        }
                    }
                }
                for (int b=0;b<Bands;b++) given[b*(Sectors+1)+Sectors]=given[b*(Sectors+1)];
            }

            // A flame is wide, so its shadows have soft edges: 2R(1/a − 1/r) radians at r metres behind something a metres away.
            void Soften(float radius)
            {
                const int wide=Rays/Sectors;
                for (int k=0;k<Rings;k++)
                {
                    int row=k*Rays, count=0;
                    System.Array.Clear(share,0,share.Length);
                    System.Array.Clear(edge,0,edge.Length);
                    System.Array.Clear(soft,0,soft.Length);
                    float inverse=1/far[k];
                    for (int i=0;i<Rays;i++)
                    {
                        int cell=row+i;
                        if (k>0 && rise[cell-Rays]>rise[cell]) (rise[cell],near[cell])=(rise[cell-Rays],near[cell-Rays]);
                        if (near[cell]<=0) continue;
                        count++;
                        float blur=2*radius*Mathf.Max(0,near[cell]-inverse), steep=rise[cell];
                        int side=Mathf.Min(Rays/8,(int)(blur*(Rays/(4*Mathf.PI))+.5f));
                        float part=1f/(2*side+1), bent=1/(1+Mathf.Abs(steep));
                        float height=.5f+.5f*steep*bent, spread=.5f*Mathf.Max(.02f,blur)*bent*bent;
                        Spread(i-side,i+side+1,part,part*height,part*spread);
                    }
                    int band=Mathf.Clamp((k-Fine/2)/Fine,0,Bands-2), lower=band*(Sectors+1), upper=lower+Sectors+1;
                    float up=Mathf.Clamp01((k-Fine/2-band*Fine)/(float)Fine);
                    for (int a=0;a<=Sectors;a++) thrown[a]=given[lower+a]+up*(given[upper+a]-given[lower+a]);
                    float c=0, m=0, w=0;
                    for (int i=0,texel=4*row;i<Rays;i++,texel+=4)
                    {
                        int place=(i-wide/2+Rays)%Rays, a=place/wide;
                        texels[texel+3]=Half(thrown[a]+(place-a*wide)*(1f/wide)*(thrown[a+1]-thrown[a]));
                        if (count==0)
                        {
                            texels[texel]=texels[texel+1]=texels[texel+2]=0;
                            continue;
                        }
                        c+=share[i];
                        m+=edge[i];
                        w+=soft[i];
                        // The rays of a wide shadow overlap those of a narrow one.
                        float over=c>1 ? 1/c : 1;
                        texels[texel]=Half(c*over);
                        texels[texel+1]=Half(m*over);
                        texels[texel+2]=Half(w*over);
                    }
                }

                void Spread(int start,int end,float a,float b,float c)
                {
                    if (start<0) { Add(start+Rays,Rays,a,b,c); start=0; }
                    if (end>Rays) { Add(0,end-Rays,a,b,c); end=Rays; }
                    Add(start,end,a,b,c);
                }

                void Add(int start,int end,float a,float b,float c)
                {
                    share[start]+=a; share[end]-=a;
                    edge[start]+=b; edge[end]-=b;
                    soft[start]+=c; soft[end]-=c;
                }

                // Nothing here is below nought or above 65,000.
                static ushort Half(float v) => v<6.2e-5f ? (ushort)0 : (ushort)((System.BitConverter.SingleToInt32Bits(v)>>13)-(112<<10));
            }
        }
    }
}
