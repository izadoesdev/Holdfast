using System;
using UnityEngine;

namespace Siltline
{
    // Each 32 m tile holds 8 x 8 independent standing-height observations.
    // The renderer owns this survey. Nobody can target a cell or report from it.
    internal sealed class GroundSight
    {
        const int Cell=4, Tile=8, Span=Cell*Tile;
        const int Traces=384, Visits=8192, CachedEyes=512;
        const float Transition=.16f;
        static readonly int SightMap=Shader.PropertyToID("_SightMap"), SightState=Shader.PropertyToID("_SightState");
        static readonly float Standing=Profile.Roster[(int)Role.Line].Eye;
        readonly Battlefield map;
        readonly Texture2D texture;
        readonly Battlefield.SurveyMask hidden;
        readonly int columns;
        readonly ulong[] dirty,coverage;
        readonly byte[] light, repaint;
        readonly Eye[] eyes=new Eye[CachedEyes];
        readonly bool[] smoky=new bool[CachedEyes], marked=new bool[CachedEyes];
        readonly int[] nearby=new int[CachedEyes];
        // A moving squad marks whole tiles, including ground still watched by a
        // stationary neighbour. Cache both clear and blocked rays in tile order.
        readonly (long eye,int tile,ulong tested,ulong seen)[] rays=new (long,int,ulong,ulong)[8192];
        readonly long[] version=new long[CachedEyes];
        long sequence;
        internal int Verified { get; private set; } = -1;

        internal void VerifyRays(bool on)
        {
            Verified=on ? 0 : -1;
            if (on)
                for (int i=0;i<Math.Min(count,eyes.Length);i++) Mark(Tiles(eyes[i]));
        }
        int count, overflow, pending, cursor, source, cell, active=-1;
        int viewer,seat,tick=-1,revision;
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
                room==other.room && stage==other.stage && post==other.post && height==other.height;

            internal bool Sees(Battlefield map,Vector2 point,Battlefield.SurveyMask hidden) => height==0
                ? map.ClearSight(At,VehicleLibrary.DroneHeight,point,Standing,survey:hidden)
                : look.Sees(map,point,Standing,survey:hidden);
        }

        Eye Observer(Skirmish game,int index)
        {
            if (aerial) return game.Own.Air.OnStation(game.Ticks) ? new Eye(game.Own.Air.Station,Sortie.Radius) : default;
            if (index<game.Drones.Count)
            {
                var drone=game.Drones[index];
                return game.OwnDesk.Units[drone.Id].Scouting ? new Eye(drone.DronePoint,VehicleLibrary.DroneRadius) : default;
            }
            var p=game.People[index-game.Drones.Count];
            if (p.Team.Side!=viewer || p.Team.Isolated || !p.Mobile || p.Ducked || p.Inside && !p.WatchingPost)
                return default;
            return new Eye(p,game.Ticks);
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

        void MarkSmoke(int now,int observers)
        {
            foreach (var cloud in map.Smoke)
            {
                var at=cloud.Center(now).Ground();
                float radius=cloud.Radius(now);
                for (int i=0;i<observers;i++)
                {
                    ref readonly var eye=ref eyes[i];
                    if (smoky[i] || eye.Radius<=0 || !Look.InReach((at-eye.At).sqrMagnitude,eye.Radius+radius)) continue;
                    if (!marked[i]) Mark(Tiles(eye));
                    smoky[i]=true;
                }
            }
        }

        void Refresh(Skirmish game)
        {
            bool rebuild=hidden.Refresh(game.Armies,viewer) || revision!=map.SightRevision;
            revision=map.SightRevision;
            int slots=aerial ? 1 : game.Drones.Count+game.People.Count;
            int n=0;
            for (int i=0;i<slots;i++)
            {
                // Keep a stable slot even when a lookout ducks or falls.
                if (!aerial && i>=game.Drones.Count && game.People[i-game.Drones.Count].Team.Side!=viewer) continue;
                var eye=Observer(game,i);
                // Fall back to streamed slots beyond the cache, never omit an observer.
                if (n==eyes.Length)
                {
                    overflow=i-n;
                    n+=slots-i;
                    break;
                }
                bool moved=n>=count || !eye.Same(eyes[n]);
                marked[n]=moved || rebuild || smoky[n];
                if (marked[n])
                {
                    version[n]=++sequence;
                    Mark(Tiles(eye),moved && n<count ? Tiles(eyes[n]) : default);
                }
                smoky[n]=false;
                eyes[n++]=eye;
            }
            if (n>eyes.Length || count>eyes.Length)
            {
                Array.Fill(dirty,ulong.MaxValue>>(64-columns));
                pending=coverage.Length;
            }
            else for (int i=n;i<count;i++) Mark(Tiles(eyes[i]));
            if (!aerial && map.Smoke.Count!=0) MarkSmoke(game.Ticks,Math.Min(n,eyes.Length));
#if UNITY_EDITOR
            int queued=0;
            foreach (ulong row in dirty)
                for (ulong bits=row;bits!=0;bits>>=1) queued+=(int)(bits&1);
            Debug.Assert(queued==pending);
#endif
            // Retry an interrupted cell against changed bounds. In a crowd larger
            // than a whole slice keep advancing, with the tile already requeued.
            if (active>=0 && (dirty[active/columns] & (1UL<<(active%columns)))!=0 && source<Traces) source=0;
            count=n;
            tick=game.Ticks;
        }

        bool Visible(int observer,in Eye eye,Vector2 at)
        {
            // A port can change without the observer moving. Smoke changes
            // continuously, and marks the eye again as the cloud leaves.
            if (observer<0 || eye.room!=null || smoky[observer]) return eye.Sees(map,at,hidden);
            ref var entry=ref rays[(observer*197+active)&(rays.Length-1)];
            if (entry.eye!=version[observer] || entry.tile!=active)
                entry=(version[observer],active,0,0);
            ulong bit=1UL<<cell;
            if ((entry.tested & bit)==0)
            {
                if (eye.Sees(map,at,hidden)) entry.seen|=bit;
                entry.tested|=bit;
            }
            else if (Verified>=0)
            {
                if (((entry.seen & bit)!=0)!=eye.Sees(map,at,hidden))
                    throw new InvalidOperationException($"Stale ground observation at {at} from {eye.At}");
                ++Verified;
            }
            return (entry.seen & bit)!=0;
        }

        // Resolve each cell before advancing. Only a cursor over unsuccessful
        // candidates can cross frames, never half a tile of stale positive hits.
        void Scan(Skirmish game)
        {
            int visits=Visits,traces=Traces;
            while (visits>CachedEyes && traces>0)
            {
                if (active<0)
                {
                    if (pending==0) break;
                    active=cursor;
                    if (++cursor==coverage.Length) cursor=0;
                    --visits;
                    int row=active/columns;
                    ulong flag=1UL<<(active%columns);
                    if ((dirty[row]&flag)==0) { active=-1; continue; }
                    dirty[row]&=~flag;
                    --pending;
                    source=cell=0;
                }
                int left=active%columns*Span, bottom=active/columns*Span;
                int n=0, cached=Math.Min(count,eyes.Length);
                visits-=cached;
                for (int i=0;i<cached;i++)
                {
                    ref readonly var eye=ref eyes[i];
                    if (eye.Radius>0 && eye.At.x+eye.Radius>=left && eye.At.x-eye.Radius<left+Span &&
                        eye.At.y+eye.Radius>=bottom && eye.At.y-eye.Radius<bottom+Span) nearby[n++]=i;
                }
                int limit=n+count-cached;
                ulong mask=coverage[active];
                while (cell<Tile*Tile && traces>0 && visits>0)
                {
                    --visits;
                    var at=new Vector2(left+cell%Tile*Cell+Cell/2,bottom+cell/Tile*Cell+Cell/2);
                    bool seen=false;
                    while (source<limit && traces>0 && visits>0)
                    {
                        --visits;
                        int i=source++;
                        var eye=i<n ? eyes[nearby[i]] : Observer(game,overflow+cached+i-n);
                        if (eye.Radius<=0 || !Look.InReach((at-eye.At).sqrMagnitude,eye.Radius)) continue;
                        if (!aerial) --traces;
                        if (aerial || Visible(i<n ? nearby[i] : -1,in eye,at)) { seen=true; break; }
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
            int x=tile%columns,z=tile/columns,stride=columns*Tile+2;
            int start=(z*Tile+1)*stride+x*Tile+1;
            ulong diff=coverage[tile]^next;
            for (int k=0;diff!=0;k++,diff>>=1)
            {
                if ((diff&1)==0) continue;
                int delta=(next&(1UL<<k))!=0 ? 1 : -1;
                int center=start+k/Tile*stride+k%Tile;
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
            for (int row=Math.Max(0,z-1);row<=Math.Min(map.Height/Span-1,z+1);row++)
            for (int col=Math.Max(0,x-1);col<=Math.Min(columns-1,x+1);col++)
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
                int left=i%columns*Tile, bottom=i/columns*Tile;
                for (int k=0;k<Tile*Tile;k++)
                {
                    int x=left+k%Tile,z=bottom+k/Tile,p=2*(z*width+x);
                    pixels[p+1]=pixels[p];
                    pixels[p]=(byte)((light[(z+1)*(width+2)+x+1]*255+8)/16);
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
                pending=count=revision=0;
                changed=false;
                blend=1;
                Array.Clear(eyes,0,eyes.Length);
                Array.Clear(smoky,0,smoky.Length);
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
                if (tick!=game.Ticks || revision!=map.SightRevision) Refresh(game);
                else hidden.BeginScan();
                Scan(game);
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
