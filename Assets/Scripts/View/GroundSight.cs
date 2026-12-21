using System;
using UnityEngine;

namespace Siltline
{
    // Each 32 m tile holds 8 x 8 independent standing-height observations.
    // The renderer owns this survey. Nobody can target a cell or report from it.
    internal sealed class GroundSight
    {
        const int Cell=4, Tile=8, Span=Cell*Tile;
        const int Traces=384, Visits=8192, InitialObservers=512;
        const float Transition=.16f;
        static readonly int SightMap=Shader.PropertyToID("_SightMap"), SightState=Shader.PropertyToID("_SightState");
        static readonly float Standing=Profile.Roster[(int)Role.Line].Eye;
        readonly Battlefield map;
        readonly Texture2D texture;
        readonly Battlefield.SurveyMask hidden;
        readonly int columns;
        readonly ulong[] dirty,coverage;
        readonly byte[] light, repaint;
        struct ObserverSlot
        {
            internal Eye Eye;
            internal long Version;
            internal float? EyeZ;
            internal bool Smoky, Marked;
        }
        ObserverSlot[] observers=new ObserverSlot[InitialObservers];
        readonly int[] nearby=new int[Visits/2];
        // A moving squad marks whole tiles, including ground still watched by a
        // stationary neighbour. Cache both clear and blocked rays in tile order.
        readonly (long eye,int tile,ulong tested,ulong seen)[] rays=new (long,int,ulong,ulong)[8192];
        long sequence;
        internal int Verified { get; private set; } = -1;

        internal void VerifyRays(bool on)
        {
            Verified=on ? 0 : -1;
            if (on)
                for (int i=0;i<count;i++) Mark(Tiles(observers[i].Eye));
        }
        int count, pending, cursor, source, cell, active=-1;
        int viewer,seat,tick=-1,revision,knownHoles;
        bool aerial,changed,enabled;
        float blend;
        internal bool Settled => pending==0 && active<0 && !changed && blend==1;

        internal GroundSight(Battlefield map)
        {
            this.map=map;
            columns=map.Width/Span;
            int tiles=columns*(map.Height/Span);
            // shortcut: one word covers a row, split rows if a district exceeds 2,048 m.
            Debug.Assert(columns<=64);
            dirty=new ulong[map.Height/Span];
            coverage=new ulong[tiles];
            repaint=new byte[tiles];
            light=new byte[(map.Width/Cell+2)*(map.Height/Cell+2)];
            hidden=new Battlefield.SurveyMask(map);
            texture=new Texture2D(map.Width/Cell,map.Height/Cell,TextureFormat.RG16,false,true)
                { name="Ground observation",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear };
        }

        readonly struct Eye
        {
            internal readonly Vector2 At;
            internal readonly float Radius;
            readonly Look look;
            internal readonly Structure room;
            readonly int post,stage;
            readonly float height;

            internal Eye(Person person,int tick)
            {
                look=new Look(person,tick,true);
                At=look.Eye;
                Radius=look.Radius;
                room=person.Inside ? person.Building : null;
                post=person.Post;
                stage=room?.Stage ?? 0;
                height=person.Team.Stats.Eye;
            }

            internal Eye(Vector2 air,float radius) : this()
            {
                At=air;
                Radius=radius;
            }

            internal bool Same(in Eye other) => At.Equals(other.At) && Radius==other.Radius &&
                room==other.room && stage==other.stage && post==other.post && height==other.height &&
                look.Recon.Equals(other.look.Recon);

            internal float EyeHeight => height==0 ? VehicleLibrary.DroneHeight : height;
            internal bool InSurvey(Vector2 point) => height==0 || look.InSurvey(point);

            internal bool Sees(Battlefield map,Vector2 point,Battlefield.SurveyMask hidden) => height==0
                ? map.ClearSight(At,VehicleLibrary.DroneHeight,point,Standing,survey:hidden)
                : look.Sees(map,point,Standing,survey:hidden);
        }

        (int bottom,int top,ulong bits) Tiles(in Eye eye)
        {
            if (eye.Radius<=0) return default;
            int left=Math.Max(0,(int)(eye.At.x-eye.Radius)/Span);
            int right=Math.Min(columns-1,(int)(eye.At.x+eye.Radius)/Span);
            int bottom=Math.Max(0,(int)(eye.At.y-eye.Radius)/Span);
            int top=Math.Min(dirty.Length-1,(int)(eye.At.y+eye.Radius)/Span);
            if (left>right || bottom>top) return default;
            return (bottom,top,ulong.MaxValue<<left & ulong.MaxValue>>(63-right));
        }

        void MarkRow(int z,ulong bits)
        {
            ulong added=bits & ~dirty[z];
            if (added==0) return;
            dirty[z]|=bits;
            for (;added!=0;added&=added-1) ++pending;
        }

        void Mark((int bottom,int top,ulong bits) area,(int bottom,int top,ulong bits) prior=default)
        {
            if (area.bits==0) area=prior;
            if (area.bits==0) return;
            if (prior.bits==0 || area==prior)
            {
                for (int z=area.bottom;z<=area.top;z++) MarkRow(z,area.bits);
                return;
            }
            // Union row spans, leaving the gap between disjoint views untouched.
            for (int z=Math.Min(area.bottom,prior.bottom);z<=Math.Max(area.top,prior.top);z++)
            {
                ulong bits=z>=area.bottom && z<=area.top ? area.bits : 0;
                if (z>=prior.bottom && z<=prior.top) bits|=prior.bits;
                if (bits!=0) MarkRow(z,bits);
            }
        }

        void MarkSmoke(int now)
        {
            foreach (var cloud in map.Smoke)
            {
                var at=cloud.Center(now,out float radius).Ground();
                for (int i=0;i<count;i++)
                {
                    ref var slot=ref observers[i];
                    ref readonly var eye=ref slot.Eye;
                    if (slot.Smoky || eye.Radius<=0 || !Look.InReach((at-eye.At).sqrMagnitude,eye.Radius+radius)) continue;
                    if (!slot.Marked) Mark(Tiles(eye));
                    slot.Smoky=true;
                }
            }
        }

        int streets;
        readonly int[] witnesses=new int[sizeof(int)*8];
        internal int Observed(Town town,int side,bool air) =>
            !enabled || side!=viewer || air!=aerial ? 0 :
            (streets>>(town.Index*Town.BlockCount)) & Town.AllBlocks;

        // Try the last witness first. Always trace again, even for a stationary lookout.
        void SurveyStreets(Skirmish game)
        {
            streets=0;
            if (count==0) return;
            int towns=game.CaptureTowns;
            for (int t=0;t<towns;t++)
            {
                var town=game.Towns[t];
                int offset=town.Index*Town.BlockCount, seen=0, last=-1;
                bool near=false;
                for (int j=0;j<Town.BlockCount;j++)
                {
                    int i=witnesses[offset+j]-1;
                    if ((uint)i>=(uint)count) continue;
                    ref readonly var eye=ref observers[i].Eye;
                    if (i!=last) { last=i; near=Near(eye); }
                    if (near && Watches(eye,j)) seen|=1<<j;
                }
                for (int i=0;i<count && seen!=Town.AllBlocks;i++)
                {
                    ref readonly var eye=ref observers[i].Eye;
                    if (!Near(eye)) continue;
                    for (int j=0;j<Town.BlockCount;j++)
                    {
                        if ((seen & (1<<j))!=0 || witnesses[offset+j]==i+1 || !Watches(eye,j)) continue;
                        seen|=1<<j;
                        witnesses[offset+j]=i+1;
                    }
                }
                streets|=seen<<offset;

                bool Near(in Eye eye) => eye.Radius>0 &&
                    Look.InReach((town.Center-eye.At).sqrMagnitude,eye.Radius+Town.SearchRadius);
                bool Watches(in Eye eye,int block)
                {
                    var post=town.BlockCenter(block);
                    return Look.InReach((post-eye.At).sqrMagnitude,eye.Radius) && (aerial || eye.Sees(map,post,hidden));
                }
            }
        }

        void Refresh(Skirmish game)
        {
            int current=map.SurveyRevision;
            bool rebuild=hidden.Refresh(game.Armies,viewer) || revision!=current;
            revision=current;
            var holes=game.ObservedCraters.Holes;
            int n=0;
            if (aerial)
            {
                var air=game.Own.Air;
                Add(air.OnStation(game.Ticks) ? new Eye(air.Station,Sortie.Radius) : default);
            }
            else
            {
                foreach (var drone in game.Drones)
                    Add(game.OwnDesk.Units[drone.Id].Scouting ? new Eye(drone.DronePoint,VehicleLibrary.DroneRadius) : default);
                var people=game.People;
                int total=people.Count;
                for (int i=0;i<total;i++)
                {
                    var p=people[i];
                    if (p.Team.Side!=viewer) continue;
                    Add(p.Team.Isolated || !p.Mobile || p.Ducked || p.Inside && !p.WatchingPost ? default : new Eye(p,game.Ticks));
                }
            }

            void Add(in Eye eye)
            {
                // Keep a stable slot even when a lookout ducks or falls.
                if (n==observers.Length) Array.Resize(ref observers,2*n);
                ref var slot=ref observers[n];
                bool moved=n>=count || !eye.Same(slot.Eye);
                slot.Marked=moved || rebuild;
                // A patrol can discover an old crater long after the shot. Only
                // rays within reach of that patch lose their cached result.
                if (!slot.Marked && !aerial && eye.Radius>0)
                    for (int j=knownHoles;j<holes.Count;j++)
                    {
                        var hole=holes[j];
                        if (!Look.InReach((eye.At-hole.At).sqrMagnitude,eye.Radius+hole.Radius+1)) continue;
                        slot.Marked=true;
                        break;
                    }
                if (slot.Marked)
                {
                    slot.Version=++sequence;
                    slot.EyeZ=null;
                }
                else if (Verified>=0 && slot.EyeZ is float z && z!=map.SightBase(eye.At,null,hidden)+eye.EyeHeight)
                    throw new InvalidOperationException($"Stale observer height at {eye.At}");
                // Repaint a departing cloud without invalidating static terrain rays.
                if (slot.Smoky) slot.Marked=true;
                if (slot.Marked) Mark(Tiles(eye),moved && n<count ? Tiles(slot.Eye) : default);
                slot.Smoky=false;
                slot.Eye=eye;
                ++n;
            }
            for (int i=n;i<count;i++)
            {
                Mark(Tiles(observers[i].Eye));
                observers[i]=default;
            }
            count=n;
            knownHoles=holes.Count;
            SurveyStreets(game);
            if (!aerial && count!=0 && map.Smoke.Count!=0) MarkSmoke(game.Ticks);
#if UNITY_EDITOR
            int queued=0;
            foreach (ulong row in dirty)
                for (ulong bits=row;bits!=0;bits>>=1) queued+=(int)(bits&1);
            Debug.Assert(queued==pending);
#endif
            // Retry an interrupted cell against changed bounds. In a crowd larger
            // than a whole slice keep advancing, with the tile already requeued.
            if (active>=0 && (dirty[active/columns] & (1UL<<(active%columns)))!=0 && source<Traces) source=0;
            tick=game.Ticks;
        }

        bool Visible(int observer,in Eye eye,Vector2 at,ref float? target)
        {
            // A port can change without the observer moving.
            if (eye.room!=null) return eye.Sees(map,at,hidden);
            ref var slot=ref observers[observer];
            ref var entry=ref rays[(observer*197+active)&(rays.Length-1)];
            if (entry.eye!=slot.Version || entry.tile!=active)
                entry=(slot.Version,active,0,0);
            ulong bit=1UL<<cell;
            bool cached=(entry.tested & bit)!=0;
            bool seen=(entry.seen & bit)!=0;
            if (!cached)
            {
                entry.tested|=bit;
                // EyeZ is only sampled inside the map and is cleared on movement.
                if (!eye.InSurvey(at) || (!slot.EyeZ.HasValue && !map.Size.Inside(eye.At))) return false;
            }
            if (!cached || slot.Smoky && seen)
            {
                // Only the observer end survives a scan slice. The next slice
                // may have a new report about the ground under this cell.
                float start=slot.EyeZ??=map.SightBase(eye.At,null,hidden)+eye.EyeHeight;
                float end=target??=map.SightBase(at,null,hidden)+Standing;
                if (!cached)
                {
                    seen=map.SurveyGeometry(eye.At,start,at,end,hidden);
                    if (seen) entry.seen|=bit;
                }
                if (seen && slot.Smoky) seen=map.ClearSmoke(eye.At.World(start),at.World(end));
            }
            if (Verified>=0 && cached)
            {
                if (seen!=eye.Sees(map,at,hidden))
                    throw new InvalidOperationException($"Stale ground observation at {at} from {eye.At}");
                ++Verified;
            }
            return seen;
        }

        // Resolve each cell before advancing. Only a cursor over unsuccessful
        // candidates can cross frames, never half a tile of stale positive hits.
        void Scan()
        {
            int visits=Visits,traces=Traces;
            // Reserve at least half a full slice for cells even on very large rosters.
            int cached=Math.Min(count,nearby.Length);
            int reserve=Math.Max(InitialObservers,cached);
            while (visits>reserve && traces>0)
            {
                if (active<0 && pending==0) break;
                int tile=active<0 ? cursor : active;
                int row=tile/columns, x=tile-row*columns;
                if (active<0)
                {
                    ulong remaining=dirty[row]>>x;
                    if ((remaining&1)==0)
                    {
                        // Charge skipped tiles exactly as before so scan slices end at the same cell.
                        int maxSkip=Math.Min(columns-x,visits-reserve);
                        int skip=remaining==0 ? maxSkip : 1;
                        while (skip<maxSkip && (remaining&(1UL<<skip))==0) ++skip;
                        Debug.Assert(skip>0 && (remaining==0 || (remaining&((1UL<<skip)-1))==0));
                        visits-=skip;
                        cursor+=skip;
                        if (cursor==coverage.Length) cursor=0;
                        continue;
                    }
                    active=cursor;
                    if (++cursor==coverage.Length) cursor=0;
                    --visits;
                    dirty[row]&=~(1UL<<x);
                    --pending;
                    source=cell=0;
                }
                int left=x*Span, bottom=row*Span, right=left+Span, top=bottom+Span;
                Debug.Assert(left>=0 && bottom>=0 && right<=map.Width && top<=map.Height);
                int n=0, fullRadius=-1;
                visits-=cached;
                bool outside=count==cached && source==0;
                for (int i=0;i<cached;i++)
                {
                    ref readonly var eye=ref observers[i].Eye;
                    if (eye.Radius<=0 || eye.At.x+eye.Radius<left || eye.At.x-eye.Radius>=right ||
                        eye.At.y+eye.Radius<bottom || eye.At.y-eye.Radius>=top) continue;
                    nearby[n++]=i;
                    if (!outside) continue;
                    // A circle's bounding box can cover entire tiles beyond the last visible sample.
                    var nearest=new Vector2(Mathf.Clamp(eye.At.x,left+Cell/2,right-Cell/2),
                        Mathf.Clamp(eye.At.y,bottom+Cell/2,top-Cell/2));
                    outside=!Look.InReach((nearest-eye.At).sqrMagnitude,eye.Radius);
                    if (outside) continue;
                    // Test the first reachable observer once at its farthest sample.
                    float dx=Mathf.Max(Mathf.Abs(left+Cell/2-eye.At.x),Mathf.Abs(right-Cell/2-eye.At.x));
                    float dz=Mathf.Max(Mathf.Abs(bottom+Cell/2-eye.At.y),Mathf.Abs(top-Cell/2-eye.At.y));
                    if (Look.InReach(dx*dx+dz*dz,eye.Radius)) fullRadius=i;
                }
                int limit=n+count-cached;
                ulong mask=coverage[active];
                int misses=(Tile*Tile-cell)*(1+n);
                if (outside && visits>=misses)
                {
                    visits-=misses;
                    mask&=(1UL<<cell)-1;
                    cell=Tile*Tile;
                }
                while (cell<Tile*Tile && traces>0 && visits>0)
                {
                    --visits;
                    var at=new Vector2(left+(cell&(Tile-1))*Cell+Cell/2,bottom+cell/Tile*Cell+Cell/2);
                    float? target=null;
                    bool seen=false;
                    while (source<limit && traces>0 && visits>0)
                    {
                        --visits;
                        int i=source++;
                        int observer=i<n ? nearby[i] : cached+i-n;
                        ref readonly var eye=ref observers[observer].Eye;
                        if (observer!=fullRadius && (eye.Radius<=0 || !Look.InReach((at-eye.At).sqrMagnitude,eye.Radius))) continue;
                        Debug.Assert(Verified<0 || Look.InReach((at-eye.At).sqrMagnitude,eye.Radius));
                        if (!aerial) --traces;
                        if (aerial || Visible(observer,in eye,at,ref target)) { seen=true; break; }
                    }
                    if (!seen && source<limit) break;
                    ulong bit=1UL<<cell++;
                    mask=seen ? mask|bit : mask&~bit;
                    source=0;
                }
                if (mask!=coverage[active])
                {
                    Shade(active,mask);
                    visits-=Tile*Tile;
                }
                if (cell==Tile*Tile) active=-1;
            }
        }

        // Apply the 1:2:1 tent only at changed cells. One bilinear fetch then
        // softens the same metre-wide edges on the land, tree roots and paper.
        void Shade(int tile,ulong next)
        {
            int z=tile/columns,x=tile-z*columns,stride=columns*Tile+2;
            int start=(z*Tile+1)*stride+x*Tile+1;
            ulong diff=coverage[tile]^next;
            // Only the outermost cells can spill light onto a neighbouring tile.
            const ulong left=0x0101010101010101UL, bottom=0xffUL;
            int x0=x>0 && (diff&left)!=0 ? x-1 : x;
            int x1=x+1<columns && (diff&(left<<7))!=0 ? x+1 : x;
            int z0=z>0 && (diff&bottom)!=0 ? z-1 : z;
            int z1=z+1<dirty.Length && (diff&(bottom<<56))!=0 ? z+1 : z;
            for (int first=0;diff!=0;first+=Tile,diff>>=Tile,start+=stride)
            for (int bits=(int)(diff&bottom),col=0;bits!=0;bits>>=1,col++)
            {
                if ((bits&1)==0) continue;
                int delta=(next&(1UL<<(first+col)))!=0 ? 1 : -1;
                int center=start+col;
                for (int row=-1;row<=1;row++)
                {
                    int p=center+row*stride, amount=row==0 ? 2*delta : delta;
                    light[p-1]=(byte)(light[p-1]+amount);
                    light[p]=(byte)(light[p]+2*amount);
                    light[p+1]=(byte)(light[p+1]+amount);
                }
            }
            coverage[tile]=next;
            changed=true;
            for (int row=z0;row<=z1;row++)
            for (int col=x0;col<=x1;col++)
                repaint[row*columns+col]=2;
        }

        void Publish()
        {
            var pixels=texture.GetPixelData<byte>(0).AsSpan();
            int width=columns*Tile;
            for (int i=0;i<coverage.Length;i++)
            {
                if (repaint[i]==0) continue;
                --repaint[i];
                int row=i/columns, left=(i-row*columns)*Tile, bottom=row*Tile;
                int pixel=2*(bottom*width+left), sourceRow=(bottom+1)*(width+2)+left+1;
                for (int z=0;z<Tile;z++,pixel+=2*width,sourceRow+=width+2)
                {
                    for (int x=0,p=pixel;x<Tile;x++,p+=2)
                    {
                        pixels[p+1]=pixels[p];
                        pixels[p]=(byte)((light[sourceRow+x]*255+8)/16);
                    }
                }
            }
            changed=false;
            blend=0;
        }

        internal void Update(Skirmish game,int localSeat,bool air,bool reveal,float elapsed)
        {
            float before=blend;
            bool fog=!reveal;
            bool reset=viewer!=game.Viewer || seat!=localSeat || air!=aerial || game.Ticks<tick || enabled!=fog;
            if (reset)
            {
                viewer=game.Viewer;
                seat=localSeat;
                aerial=air;
                enabled=fog;
                tick=-1;
                active=-1;
                pending=count=revision=knownHoles=0;
                changed=false;
                blend=1;
                Array.Clear(observers,0,observers.Length);
                Array.Clear(witnesses,0,witnesses.Length);
                Array.Clear(dirty,0,dirty.Length);
                Array.Clear(coverage,0,coverage.Length);
                Array.Clear(light,0,light.Length);
                Array.Clear(repaint,0,repaint.Length);
                texture.GetPixelData<byte>(0).AsSpan().Clear();
                Shader.SetGlobalTexture(SightMap,texture);
                var home=air ? game.Own.Air.Station : game.Own.Yard;
                cursor=Mathf.Clamp((int)home.y/Span*columns+(int)home.x/Span,0,coverage.Length-1);
            }
            bool upload=reset;
            if (enabled)
            {
                if (tick!=game.Ticks || revision!=map.SurveyRevision || knownHoles!=game.ObservedCraters.Holes.Count) Refresh(game);
                else if (Settled) return;
                else hidden.BeginScan();
                Scan();
                blend=Mathf.Min(1,blend+elapsed/Transition);
                if (changed && blend>=1)
                {
                    Publish();
                    upload=true;
                }
            }
            if (upload) texture.Apply(false,false);
            if (reset || before!=blend)
                Shader.SetGlobalVector(SightState,new Vector4(1f/map.Width,1f/map.Height,Mathf.SmoothStep(0,1,blend),!enabled ? 0 : aerial ? 2 : 1));
        }

        internal void Dispose()
        {
            if (Shader.GetGlobalTexture(SightMap)==texture)
            {
                Shader.SetGlobalVector(SightState,Vector4.zero);
                Shader.SetGlobalTexture(SightMap,Texture2D.blackTexture);
            }
            UnityEngine.Object.Destroy(texture);
        }
    }
}
