using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Siltline
{
    // The map draws land in metres, not in strengths: how far a place lies inside our ground and
    // inside theirs, and how far along the front it is. A strength falls faster on a slope than on a
    // road, so a line drawn from it changes its width, and a taken block would flip all at once.
    // One survey goes in, two small pictures come out, away from the main thread.
    // Nothing in the match reads them.
    internal sealed class FrontLine
    {
        internal const int Cell=ControlHistory.Cell;
        // A quarter metre a step, 32 m to either side. One turn of the front's angle covers its widest
        // spacing of teeth twice, so every second tooth can also stand on the next coarser grid.
        internal const float Steps=4, Reach=32, Turn=96, Room=128, Least=.35f;
        // Both sides' strengths add up to 254 where they touch. Below this they are two edges.
        const int Touching=232;
        const int Beside=7, Kept=8;

        // Who holds a block of a town, in the order of the zones.
        internal const int Nobody=0, We=1, They=2, Fought=3;

        // The survey this picture starts from, and who holds each block.
        internal readonly (byte own,byte foe)[] Survey;
        internal readonly (ushort own,ushort foe)[] Live;
        internal readonly int[] Holders;
        // The cells of each block and the ring around it, with half metres to its outline, negative outside.
        internal readonly List<(int cell,int block,int depth)> Blocks=new();
        // Red and green now, blue and alpha as it stood on screen when this survey arrived.
        internal readonly byte[] Land, Teeth;
        // Cells by zone.
        internal readonly int[] Shares=new int[4];

        readonly int across, down;
        readonly float[] ours, theirs, distance, along, room, nearest, placed, spare;
        readonly bool[] edge, entered;
        readonly byte[] age;
        readonly int[] next;
        readonly List<int> crossings=new(2048);
        float[] px=new float[2048], pz=new float[2048], run=new float[2048], shift=new float[2048], blur=new float[2048];

        internal FrontLine(int width,int height,int blocks)
        {
            across=width;
            down=height;
            int n=width*height;
            Survey=new (byte,byte)[n];
            Live=new (ushort,ushort)[n];
            Holders=new int[blocks];
            Land=new byte[n*4];
            Teeth=new byte[n*4];
            ours=new float[n];
            theirs=new float[n];
            distance=new float[n];
            along=new float[n];
            room=new float[n];
            nearest=new float[n];
            placed=new float[n];
            spare=new float[n];
            edge=new bool[n];
            age=new byte[n];
            next=new int[n*2];
            entered=new bool[n*2];
            Array.Fill(next,-1);
        }

        float shown;
        bool fresh;
        int part;

        // shown: how far the last change has come on screen. fresh: nothing on screen to move from.
        internal void Begin(float shown,bool fresh)
        {
            this.shown=shown;
            this.fresh=fresh;
            part=0;
        }

        // One part of the work, so a player without threads can spread it over a few frames.
        // True once both pictures are ready.
        internal bool Trace()
        {
            switch (part++)
            {
                case 0: Settle(); Sweep(); Split(); Front(); return false;
                case 1: Metres(ours); return false;
                case 2: Metres(theirs); return false;
                default: Publish(); return true;
            }
        }

        static float Ease(float t)
        {
            t=Math.Clamp(t,0,1);
            return t*t*(3-2*t);
        }

        static byte Strength(int v) => (byte)Math.Min(255,v);
        static byte Reached(byte strength,int depth,bool holds) => (byte)(holds ?
            Math.Max(strength,ControlHistory.BorderLevel+depth) : Math.Min(strength,ControlHistory.BorderLevel-1-depth));

        // A block belongs to whoever stands in it, up to its outline and no further.
        void Settle()
        {
            for (int i=0;i<Survey.Length;i++) Survey[i]=ControlHistory.Shown(Live[i],Survey[i]);
            foreach (var (cell,block,depth) in Blocks)
            {
                ref var s=ref Survey[cell];
                int holder=Holders[block];
                if (holder!=Fought) s=(Reached(s.own,depth,holder==We),Reached(s.foe,depth,holder==They));
                else if (depth>=0)
                {
                    // Both are in it. Raised alike, they still meet where their reports do.
                    int lift=Math.Max(0,ControlHistory.BorderLevel-Math.Min(s.own,s.foe));
                    s=(Strength(s.own+lift),Strength(s.foe+lift));
                }
            }
        }

        int Side(int cell)
        {
            var (own,foe)=Survey[cell];
            return own>=ControlHistory.BorderLevel && own>foe ? We : foe>=ControlHistory.BorderLevel ? They : Nobody;
        }

        // Old reports leave crumbs, and a crumb with a border around it looks like a mistake.
        // Whatever is smaller than a house goes to whoever holds the ground beside it.
        void Sweep()
        {
            const int house=10;
            for (int i=1;i<Survey.Length;i++)
            {
                int side=Side(i);
                if (i%across==0 || side==Side(i-1)) continue;
                crossings.Clear();
                crossings.Add(i);
                for (int k=0;k<crossings.Count && crossings.Count<house;k++)
                {
                    int cell=crossings[k], x=cell%across;
                    Gather(x>0,cell-1,side);
                    Gather(x<across-1,cell+1,side);
                    Gather(cell>=across,cell-across,side);
                    Gather(cell<Survey.Length-across,cell+across,side);
                }
                if (crossings.Count<house) foreach (int cell in crossings) Survey[cell]=Survey[i-1];
            }
        }

        void Gather(bool there,int cell,int side)
        {
            if (there && Side(cell)==side && !crossings.Contains(cell)) crossings.Add(cell);
        }

        // Where the two sides touch they share one edge, halfway between their strengths.
        void Split()
        {
            Array.Clear(Shares,0,Shares.Length);
            for (int i=0;i<Survey.Length;i++)
            {
                var (own,foe)=Survey[i];
                ++Shares[(own>=ControlHistory.BorderLevel ? We : 0)|(foe>=ControlHistory.BorderLevel ? They : 0)];
                float front=(own-foe)*.5f, meet=Ease((own+foe-227)/14f);
                ours[i]=own-127.5f+(front-own+127.5f)*meet;
                theirs[i]=foe-127.5f+(127.5f-front-foe)*meet;
            }
        }

        // Beside the edge the crossing between two cells gives the distance. From there it grows outwards.
        void Metres(float[] field)
        {
            const float far=Reach/Cell+1;
            for (int y=0,i=0;y<down;y++)
            for (int x=0;x<across;x++,i++)
            {
                float v=field[i], size=MathF.Abs(v), dx=far, dy=far;
                bool inside=v>0;
                if (x>0 && field[i-1]>0!=inside) dx=size/(size+MathF.Abs(field[i-1]));
                if (x<across-1 && field[i+1]>0!=inside) dx=MathF.Min(dx,size/(size+MathF.Abs(field[i+1])));
                if (y>0 && field[i-across]>0!=inside) dy=size/(size+MathF.Abs(field[i-across]));
                if (y<down-1 && field[i+across]>0!=inside) dy=MathF.Min(dy,size/(size+MathF.Abs(field[i+across])));
                float d=MathF.Min(dx,dy);
                if (d>0 && dx<far && dy<far) d=dx*dy/MathF.Sqrt(dx*dx+dy*dy);
                distance[i]=d;
                edge[i]=d<far;
            }
            for (int pass=0;pass<4;pass++)
            {
                int right=(pass&1)==0 ? 1 : -1, up=(pass&2)==0 ? 1 : -1;
                for (int y=up>0 ? 0 : down-1;(uint)y<(uint)down;y+=up)
                for (int x=right>0 ? 0 : across-1, i=y*across+x;(uint)x<(uint)across;x+=right,i+=right)
                {
                    if (edge[i]) continue;
                    float a=MathF.Min(x>0 ? distance[i-1] : far,x<across-1 ? distance[i+1] : far);
                    float b=MathF.Min(y>0 ? distance[i-across] : far,y<down-1 ? distance[i+across] : far);
                    float low=MathF.Min(a,b), gap=MathF.Abs(a-b);
                    if (low>=far-1) continue;
                    float d=gap>=1 ? low+1 : (a+b+MathF.Sqrt(2-gap*gap))*.5f;
                    if (d<distance[i]) distance[i]=d;
                }
            }
            for (int i=0;i<field.Length;i++)
            {
                float d=MathF.Min(distance[i]*Cell,Reach);
                field[i]=field[i]>0 ? d : -d;
            }
        }

        int Lead(int cell) => Survey[cell].own-Survey[cell].foe;
        int Both(int cell) => Survey[cell].own+Survey[cell].foe;

        // Follow the line between the two sides from cell to cell, our ground on its left.
        void Front()
        {
            if (fresh) Array.Fill(age,byte.MaxValue);
            Array.Fill(nearest,(float)(Beside*Cell*Beside*Cell));
            crossings.Clear();
            for (int y=0;y<down-1;y++)
            for (int x=0;x<across-1;x++)
            {
                int i=y*across+x, j=i+across;
                int a=Lead(i), b=Lead(i+1), c=Lead(j+1), d=Lead(j);
                bool sw=a>0, se=b>0, ne=c>0, nw=d>0;
                if (sw==se && se==ne && ne==nw) continue;
                if (Both(i)+Both(i+1)+Both(j)+Both(j+1)<4*Touching) continue;
                int south=2*i, west=2*i+1, north=2*j, east=2*i+3;
                if (sw==ne && se==nw)
                {
                    bool middle=a+b+c+d>0;
                    if (sw) { Link(south,middle ? east : west); Link(north,middle ? west : east); }
                    else { Link(west,middle ? south : north); Link(east,middle ? north : south); }
                    continue;
                }
                int leave=sw && !se ? south : se && !ne ? east : ne && !nw ? north : west;
                int enter=!sw && se ? south : !se && ne ? east : !ne && nw ? north : west;
                Link(leave,enter);
            }
            // Lines with two ends first. What is left over closes on itself.
            foreach (int start in crossings) if (next[start]>=0 && !entered[start]) Follow(start,false);
            foreach (int start in crossings) if (next[start]>=0) Follow(start,true);
        }

        void Link(int from,int to)
        {
            next[from]=to;
            entered[to]=true;
            crossings.Add(from);
        }

        void Follow(int start,bool loop)
        {
            int n=0;
            for (int at=start;at>=0;)
            {
                if (n+2>=px.Length) Grow();
                int cell=at>>1, other=(at&1)==0 ? cell+1 : cell+across;
                float a=Lead(cell), t=a/(a-Lead(other));
                px[n]=(cell%across+.5f+((at&1)==0 ? t : 0))*Cell;
                pz[n++]=(cell/across+.5f+((at&1)==0 ? 0 : t))*Cell;
                int to=next[at];
                next[at]=-1;
                entered[at]=false;
                at=to==start ? -1 : to;
            }
            if (n<4) return;
            for (int pass=0;pass<5;pass++)
            {
                Soften(px,n,loop);
                Soften(pz,n,loop);
            }
            run[0]=0;
            for (int i=1;i<n;i++) run[i]=run[i-1]+Gap(i-1,i);
            float total=run[n-1];
            if (loop)
            {
                // A closed line carries a whole number of teeth, so no tooth is cut where it meets itself.
                total+=Gap(n-1,0);
                px[n]=px[0];
                pz[n]=pz[0];
            }
            float stretch=loop ? MathF.Max(1,MathF.Round(total/(Turn/2)))*(Turn/2)/total : 1;
            Anchor(n,total,stretch,loop);
            float free=Straight(0,n,total,loop);
            for (int i=0;i<(loop ? n : n-1);i++)
            {
                int to=i<n-1 ? i+1 : 0;
                float freeEnd=Straight(to,n,total,loop);
                Stamp(i,run[i]*stretch+shift[i],(to>0 ? run[to] : total)*stretch+shift[to],free,freeEnd);
                free=freeEnd;
            }
        }

        // Teeth need a stretch that runs straight for as long as they stand apart. In a sharp bend and around
        // a small patch they would run into each other, so there the line stays plain, as it does at its ends.
        float Straight(int i,int n,float total,bool loop)
        {
            const float around=8;
            int a=i, b=i;
            float back=0, ahead=0;
            while (back<around && (loop || a>0))
            {
                int before=a>0 ? a-1 : n-1;
                if (before==i) break;
                back+=Gap(before,a);
                a=before;
            }
            while (ahead<around && (loop || b<n-1))
            {
                int after=b<n-1 ? b+1 : 0;
                if (after==i) break;
                ahead+=Gap(b,after);
                b=after;
            }
            // An arc and its chord give the radius of the bend.
            float arc=back+ahead, radius=arc/MathF.Sqrt(24*MathF.Max(1e-4f,1-Gap(a,b)/arc));
            return MathF.Min(.6f*radius,loop ? Room : MathF.Min(run[i],total-run[i]));
        }

        void Grow()
        {
            int n=px.Length*2;
            Array.Resize(ref px,n);
            Array.Resize(ref pz,n);
            Array.Resize(ref run,n);
            Array.Resize(ref shift,n);
            Array.Resize(ref blur,n);
        }

        float Gap(int a,int b)
        {
            float dx=px[b]-px[a], dz=pz[b]-pz[a];
            return MathF.Sqrt(dx*dx+dz*dz);
        }

        static void Soften(float[] v,int n,bool loop)
        {
            float first=v[0], last=loop ? v[n-1] : v[0], end=loop ? first : v[n-1];
            for (int i=0;i<n;i++)
            {
                float here=v[i], after=i<n-1 ? v[i+1] : end;
                v[i]=(last+2*here+after)*.25f;
                last=here;
            }
        }

        // The teeth stay where they stand while the line moves under them, and spread out evenly over a few surveys.
        void Anchor(int n,float total,float stretch,bool loop)
        {
            float turn=loop ? Turn/2 : Turn, last=0;
            int known=-1;
            for (int i=0;i<n;i++)
            {
                int x=Math.Clamp((int)(px[i]/Cell),0,across-1), y=Math.Clamp((int)(pz[i]/Cell),0,down-1);
                int cell=y*across+x;
                if (age[cell]>Kept) continue;
                float s=along[cell]-run[i]*stretch;
                if (known>=0) s-=turn*MathF.Round((s-last)/turn);
                for (int k=known+1;k<i;k++) shift[k]=known<0 ? s : last+(s-last)*(k-known)/(i-known);
                shift[i]=last=s;
                known=i;
            }
            if (known<0)
            {
                Array.Fill(shift,loop ? 0 : -total*.5f,0,n);
                return;
            }
            for (int k=known+1;k<n;k++) shift[k]=last;
            if (loop)
            {
                float turns=turn*MathF.Round((shift[0]-shift[n-1])/turn);
                for (int i=0;i<n;i++) shift[i]+=turns*i/n;
            }
            for (int pass=0;pass<3;pass++) Blur(n,loop);
            float mean=0;
            for (int i=0;i<n;i++) mean+=shift[i];
            mean/=n;
            for (int i=0;i<n;i++) shift[i]+=(mean-shift[i])*.15f;
        }

        void Blur(int n,bool loop)
        {
            const int reach=12;
            float At(int i) => shift[loop ? ((i%n)+n)%n : Math.Clamp(i,0,n-1)];
            float sum=0;
            for (int i=-reach;i<=reach;i++) sum+=At(i);
            for (int i=0;i<n;i++)
            {
                blur[i]=sum/(2*reach+1);
                sum+=At(i+reach+1)-At(i-reach);
            }
            (shift,blur)=(blur,shift);
        }

        void Stamp(int i,float start,float end,float free,float freeEnd)
        {
            float ax=px[i], az=pz[i], dx=px[i+1]-ax, dz=pz[i+1]-az, square=dx*dx+dz*dz+1e-6f;
            int left=Math.Max(0,(int)(MathF.Min(ax,ax+dx)/Cell)-Beside), right=Math.Min(across-1,(int)(MathF.Max(ax,ax+dx)/Cell)+Beside);
            int low=Math.Max(0,(int)(MathF.Min(az,az+dz)/Cell)-Beside), high=Math.Min(down-1,(int)(MathF.Max(az,az+dz)/Cell)+Beside);
            for (int y=low;y<=high;y++)
            for (int x=left;x<=right;x++)
            {
                float cx=(x+.5f)*Cell-ax, cz=(y+.5f)*Cell-az;
                float t=Math.Clamp((cx*dx+cz*dz)/square,0,1);
                float ex=cx-t*dx, ez=cz-t*dz, d=ex*ex+ez*ez;
                int cell=y*across+x;
                if (d>=nearest[cell]) continue;
                nearest[cell]=d;
                placed[cell]=start+(end-start)*t;
                spare[cell]=free+(freeEnd-free)*t;
            }
        }

        static byte Pack(float v) => (byte)Math.Clamp((int)(v+.5f),0,255);
        static byte Mix(byte from,byte to,float t) => (byte)(from+(to-from)*t+.5f);

        void Publish()
        {
            const float beside=Beside*Cell*Beside*Cell;
            for (int i=0,k=0;i<ours.Length;i++,k+=4)
            {
                if (nearest[i]<beside)
                {
                    along[i]=placed[i];
                    room[i]=spare[i];
                    age[i]=0;
                }
                else if (age[i]<byte.MaxValue) age[i]++;

                // The angle's length keeps the room to the line's ends. Without a front near by it has none.
                float c=127.5f, s=127.5f;
                if (age[i]<=Kept)
                {
                    float length=127.5f*(Least+(1-Least)*MathF.Sqrt(MathF.Min(room[i],Room)/Room));
                    float angle=along[i]*(2*MathF.PI/Turn);
                    c+=length*MathF.Cos(angle);
                    s+=length*MathF.Sin(angle);
                }
                byte own=Pack(127.5f+Steps*ours[i]), foe=Pack(127.5f+Steps*theirs[i]);
                byte cos=Pack(c), sin=Pack(s);
                Land[k+2]=fresh ? own : Mix(Land[k+2],Land[k],shown);
                Land[k+3]=fresh ? foe : Mix(Land[k+3],Land[k+1],shown);
                Teeth[k+2]=fresh ? cos : Mix(Teeth[k+2],Teeth[k],shown);
                Teeth[k+3]=fresh ? sin : Mix(Teeth[k+3],Teeth[k+1],shown);
                Land[k]=own;
                Land[k+1]=foe;
                Teeth[k]=cos;
                Teeth[k+1]=sin;
            }
        }
    }

    // The picture follows the surveys a moment later: the front glides to its new place, and a block
    // that changed hands turns over from the side it was taken from.
    public sealed partial class FieldHud
    {
        const int BlockSlots=24, BlockMap=512;
        const float Sweep=1.6f, Creep=.45f;
        static readonly int landMap=Shader.PropertyToID("_TerritoryLand"), teethMap=Shader.PropertyToID("_TerritoryTeeth");
        static readonly int blockMap=Shader.PropertyToID("_TerritoryBlocks"), blockTurns=Shader.PropertyToID("_TerritoryTurns");
        static readonly int landView=Shader.PropertyToID("_TerritoryView"), landGlide=Shader.PropertyToID("_TerritoryGlide");
        Texture2D heldLand, frontTeeth, townBlocks;
        FrontLine front;
        readonly (int holder,int seen)[] known=new (int,int)[BlockSlots];
        readonly Vector4[] turns=new Vector4[BlockSlots+1];
        readonly int[] shares=new int[4];
        bool frontDue, frontFresh, blockTaken, tracing, sweeping;
        float frontClock, frontTick, glideFrom, glideHeld, nextTrace;

#if UNITY_WEBGL && !UNITY_EDITOR
        // No threads there. One part a frame.
        void StartTrace() {}
        bool Traced() => front.Trace();
        void EndTrace() {}
#else
        Task trace;
        System.Action traceFront;
        void StartTrace() => trace=Task.Run(traceFront??=()=> { while (!front.Trace()) {} });
        bool Traced()
        {
            if (!trace.IsCompleted) return false;
            if (trace.IsFaulted) Debug.LogException(trace.Exception);
            return true;
        }
        void EndTrace() { if (tracing) Task.WaitAny(trace); }
#endif

        static Texture2D Table(string name,int width,int height,TextureFormat format,int id)
        {
            var table=new Texture2D(width,height,format,false,true)
                { name=name, wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear };
            table.GetPixelData<byte>(0).AsSpan().Clear();
            table.Apply(false);
            Shader.SetGlobalTexture(id,table);
            return table;
        }

        void ResetFront()
        {
            ReleaseFront();
            tracing=frontDue=blockTaken=sweeping=false;
            frontFresh=true;
            frontClock=glideFrom=0;
            frontTick=play.AirTick;
            int across=Game.Map.Width/Square, down=Game.Map.Height/Square;
            front=new FrontLine(across,down,BlockSlots);
            heldLand=Table("Held land",across,down,TextureFormat.RGBA32,landMap);
            frontTeeth=Table("Front",across,down,TextureFormat.RGBA32,teethMap);
            townBlocks=Table("Town blocks",BlockMap,BlockMap,TextureFormat.RG16,blockMap);
            Array.Fill(known,(FrontLine.Nobody,-1));
            Array.Clear(turns,0,turns.Length);
            MapBlocks();
            BindDistrict(Game.Map.Layout.Id);
        }

        void ReleaseFront()
        {
            if (front==null) return;
            EndTrace();
            front=null;
            foreach (var (id,table) in new[]{(landMap,heldLand),(teethMap,frontTeeth),(blockMap,townBlocks)})
            {
                // The next match may have put its own in place already.
                if (Shader.GetGlobalTexture(id)==table)
                {
                    Shader.SetGlobalTexture(id,Texture2D.blackTexture);
                    Shader.SetGlobalFloat(territoryWeight,0);
                }
                Destroy(table);
            }
        }

        // Metres to the outline of the nearest block, negative outside of it.
        static (int block,float metres) NearestBlock(Town town,Vector2 at)
        {
            int inside=town.BlockAt(at), nearest=0;
            float best=float.PositiveInfinity;
            for (int block=0;block<Town.BlockCount;block++)
            {
                if (inside>=0 && block!=inside) continue;
                var edge=town.Outline(block);
                for (int i=0,j=edge.Count-1;i<edge.Count;j=i++)
                {
                    float d=Battlefield.DistanceToLine(at,edge[j],edge[i]);
                    if (d>=best) continue;
                    best=d;
                    nearest=block;
                }
            }
            return (nearest,inside>=0 ? best : -best);
        }

        // Which block a point lies in and how far inside, once for the picture and once for the survey's cells.
        // The outlines stay the same for the whole match.
        void MapBlocks()
        {
            var data=townBlocks.GetPixelData<byte>(0);
            var field=new Vector2(Game.Map.Width,Game.Map.Height);
            void Measure(int across,int down,float around,System.Action<int,int,float> note)
            {
                var pitch=field/new Vector2(across,down);
                for (int i=0;i<Game.Towns.Count;i++)
                {
                    var town=Game.Towns[i];
                    var reach=Vector2.one*(Town.SearchRadius+around);
                    Vector2 low=(town.Center-reach)/pitch, high=(town.Center+reach)/pitch;
                    for (int y=Mathf.Max(0,(int)low.y);y<=Mathf.Min(down-1,(int)high.y);y++)
                    for (int x=Mathf.Max(0,(int)low.x);x<=Mathf.Min(across-1,(int)high.x);x++)
                    {
                        var (block,metres)=NearestBlock(town,(new Vector2(x,y)+Vector2.one*.5f)*pitch);
                        if (town.IsGoal(block) && metres>-around) note(y*across+x,i*Town.BlockCount+block,metres);
                    }
                }
            }
            Measure(BlockMap,BlockMap,4,(texel,slot,metres)=>
            {
                data[2*texel]=(byte)(slot+1);
                data[2*texel+1]=(byte)Mathf.Min(255,Mathf.RoundToInt((metres+4)*6));
            });
            townBlocks.Apply(false);
            Measure((int)field.x/Square,(int)field.y/Square,1.5f*Square,(cell,slot,metres)=>
                front.Blocks.Add((cell,slot,Mathf.FloorToInt(2*metres))));
        }

        // A new holder of a block we know is news. One nobody told us about before is not.
        bool NoteBlocks()
        {
            bool changed=false;
            for (int slot=0;slot<Game.Towns.Count*Town.BlockCount;slot++)
            {
                if (!Game.Towns[slot/Town.BlockCount].IsGoal(slot%Town.BlockCount)) continue;
                var before=known[slot];
                var now=known[slot]=KnownBlock(slot/Town.BlockCount,slot%Town.BlockCount);
                if (now.holder==before.holder) continue;
                changed=true;
                if (frontFresh || before.seen<0 || now.holder is not (FrontLine.We or FrontLine.They)) continue;
                turns[slot+1].z=1;
                blockTaken=true;
            }
            return changed;
        }

        // How a block looks beside its colour: how old the last report from it is, whether both sides are in it now,
        // and for a moment that it has just changed hands.
        void TurnBlocks(float step)
        {
            for (int i=0;i<known.Length;i++)
            {
                var (holder,seen)=known[i];
                float age=seen<0 ? 1 : Mathf.Clamp01((play.AirTick-seen)/ControlHistory.ReportLife);
                ref var turn=ref turns[i+1];
                turn=new Vector4(Mathf.MoveTowards(turn.x,age,step/.6f),
                    Mathf.MoveTowards(turn.y,holder==FrontLine.Fought ? 1-age : 0,step/.6f),Mathf.MoveTowards(turn.z,0,step/2.5f));
            }
            Shader.SetGlobalVectorArray(blockTurns,turns);
        }

        float FrontGlide
        {
            get
            {
                float t=frontClock-glideFrom;
                return sweeping ? Mathf.SmoothStep(0,1,t/Sweep) : Mathf.Min(1,(1-Mathf.Exp(-t/Creep))/(1-Mathf.Exp(-4)));
            }
        }
        internal bool FrontSettled => !frontDue && !tracing && FrontGlide>=1;

        void TraceFront()
        {
            surveyed.Read(front.Live,front.Survey);
            for (int i=0;i<known.Length;i++) front.Holders[i]=known[i].holder;
            glideHeld=frontFresh ? 1 : FrontGlide;
            front.Begin(glideHeld,frontFresh);
            sweeping=blockTaken;
            frontDue=frontFresh=blockTaken=false;
            tracing=true;
            StartTrace();
        }

        // Battle time moves the front. During a pause the last move still runs to its end.
        void MoveFront()
        {
            float tick=play.AirTick;
            float step=play.Paused ? Time.deltaTime : Mathf.Max(0,tick-frontTick)*Skirmish.Step;
            frontTick=tick;
            frontClock+=step;
            TurnBlocks(frontFresh ? 10 : step);
            if (tracing)
            {
                // The picture waits where it is while its next move is drawn.
                glideFrom+=step;
                if (Traced())
                {
                    tracing=false;
                    heldLand.SetPixelData(front.Land,0);
                    frontTeeth.SetPixelData(front.Teeth,0);
                    heldLand.Apply(false);
                    frontTeeth.Apply(false);
                    front.Shares.CopyTo(shares,0);
                    glideFrom=frontClock;
                    nextTrace=Time.time+.2f;
                }
            }
            else if (frontDue && (frontFresh || blockTaken || Time.time>=nextTrace &&
                (!sweeping || frontClock-glideFrom>=.75f*Sweep))) TraceFront();
            Shader.SetGlobalFloat(landGlide,tracing ? glideHeld : FrontGlide);

            float pulse=play.MenuMotion ? .45f+.35f*Mathf.Sin(frontClock*(2*Mathf.PI/1.6f)) : .6f;
            Shader.SetGlobalVector(landView,new Vector4(Game.Map.Width,Game.Map.Height,Scale*(828f/1080),pulse));
        }
    }
}
