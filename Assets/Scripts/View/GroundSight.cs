using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Each 32 m tile holds 8 x 8 independent standing-height observations.
    // The renderer owns this survey. Nobody can target a cell or report from it.
    internal sealed class GroundSight
    {
        internal const int Cell=4;
        const int Tile=8, Span=Cell*Tile;
        const int InitialObservers=512;
        // Seconds a frame may spend here. What is left over goes on in the next one. The view may read a
        // clock: no rule asks this survey, so two machines needn't agree on it.
        const double Share=400e-6;
        static readonly long Budget=(long)(Share*System.Diagnostics.Stopwatch.Frequency);
        // A guard under fire is back at his window within 26 ticks. Until then what he saw stands.
        internal const int Duck=30;
        const float Transition=.35f;
        static readonly int SightMap=Shader.PropertyToID("_SightMap"), SightState=Shader.PropertyToID("_SightState");
        static readonly float Standing=Profile.Roster[(int)Role.Line].Eye;
        readonly Battlefield map;
        readonly Texture2D texture;
        readonly Battlefield.SurveyMask hidden;
        // A row of tiles takes as many words as the district is wide.
        readonly int columns,rows,words;
        readonly ulong[] dirty,coverage;
        readonly byte[] light, repaint;
        struct ObserverSlot
        {
            internal Eye Eye;
            internal long Version;
            internal float? EyeZ;
            internal bool Smoky, Marked, Down, Missed;
            internal int Up, Home; // Home: the tile he stood in, one past its index.
        }
        ObserverSlot[] observers=new ObserverSlot[InitialObservers];
        int[] nearby=new int[InitialObservers];
        // A moving squad marks whole tiles, including ground still watched by a
        // stationary neighbour. Cache both clear and blocked rays in tile order.
        readonly (long eye,int tile,int blocker,ulong tested,ulong seen,ulong leafy)[] rays=
            new (long,int,int,ulong,ulong,ulong)[1<<15];
        readonly int[] best; // Who saw most of each tile.
        readonly List<Structure>[] plots; // The city houses by tile, until somebody comes near.
        long sequence, until;
        bool Over => System.Diagnostics.Stopwatch.GetTimestamp()>until;
        internal int Verified { get; private set; } = -1;

        internal void VerifyRays(bool on)
        {
            Verified=on ? 0 : -1;
            if (on)
                for (int i=0;i<count;i++) Mark(observers[i].Eye);
        }
        int count, pending, cursor, active=-1;
        // The tile at hand: who may see part of it, who has been asked, what they lit.
        int near, source, round, most;
        ulong lit;
        bool keep, sampled;
        readonly float[] ends=new float[Tile*Tile];
        int viewer,seat,tick=-1,revision,knownHoles;
        bool aerial,changed,enabled;
        float blend;
        internal bool Settled => pending==0 && active<0 && !changed && blend==1;
        internal readonly SightPreview Forecast;

        internal GroundSight(Battlefield map)
        {
            this.map=map;
            Forecast=new SightPreview(map);
            columns=map.Width/Span;
            rows=map.Height/Span;
            words=(columns+63)/64;
            int tiles=columns*rows;
            dirty=new ulong[rows*words];
            coverage=new ulong[tiles];
            best=new int[tiles];
            plots=new List<Structure>[tiles];
            foreach (var house in map.Structures)
            {
                if (house.City==null) continue;
                // A house on the edge can have its middle outside the map. It counts to the last tile before it.
                int x=Math.Clamp((int)house.Center.x/Span,0,columns-1), z=Math.Clamp((int)house.Center.y/Span,0,rows-1);
                (plots[z*columns+x]??=new()).Add(house);
            }
            repaint=new byte[tiles];
            light=new byte[(map.Width/Cell+2)*(map.Height/Cell+2)];
            hidden=new Battlefield.SurveyMask(map);
            texture=Sheet("Ground observation",map,TextureFormat.RG16);
        }

        // A picture of the whole map, one texel a cell.
        internal static Texture2D Sheet(string name,Battlefield map,TextureFormat format) =>
            new(map.Width/Cell,map.Height/Cell,format,false,true)
                { name=name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear };

        readonly struct Eye
        {
            internal readonly Vector2 At;
            internal readonly float Radius;
            readonly Look look;
            internal readonly Structure room;
            readonly int post,stage;
            readonly float height, cameraReach, altitude;

            internal Eye(Person person,int tick,Battlefield map) : this()
            {
                look=new Look(person,tick,true);
                At=look.Eye;
                Radius=look.SurveyReach(At+look.Recon);
                room=person.Inside ? person.Building : null;
                post=person.Post;
                stage=room?.Stage ?? 0;
                height=person.EyeHeight(map,tick);
            }

            internal Eye(Vector2 air,float radius,float camera=0,float altitude=VehicleLibrary.DroneHeight) : this()
            {
                At=air;
                cameraReach=camera;
                this.altitude=altitude;
                Radius=radius;
            }

            internal float Reach(Vector2 point) => height==0 ? cameraReach : look.SurveyReach(point);
            internal bool Near(Vector2 point,float margin=0) => Radius>0 && Look.InReach((point-At).sqrMagnitude,Radius+margin);

            internal bool Same(in Eye other) => At.Equals(other.At) && Radius==other.Radius && cameraReach==other.cameraReach && altitude==other.altitude &&
                room==other.room && stage==other.stage && post==other.post && height==other.height &&
                look.Recon.Equals(other.look.Recon);

            internal float EyeHeight => height==0 ? altitude : height;
            internal bool InSurvey(Vector2 point) => height==0 || look.InSurvey(point);

            internal bool Sees(Battlefield map,Vector2 point,Battlefield.SurveyMask hidden) => height==0
                ? map.ClearSight(At,EyeHeight,point,Standing,survey:hidden,reach:cameraReach)
                : look.Sees(map,point,Standing,survey:hidden);
        }

        int Word(int column,int row) => row*words+(column>>6);

        (int left,int right,int bottom,int top) Around(Vector2 at,float reach) =>
            (Math.Max(0,(int)(at.x-reach)/Span),Math.Min(columns-1,(int)(at.x+reach)/Span),
                Math.Max(0,(int)(at.y-reach)/Span),Math.Min(rows-1,(int)(at.y+reach)/Span));

        // Every tile an eye may reach asks again.
        void Mark(in Eye eye)
        {
            if (eye.Radius<=0) return;
            var (left,right,bottom,top)=Around(eye.At,eye.Radius);
            if (left>right) return;
            for (int z=bottom;z<=top;z++)
            for (int word=left>>6;word<=right>>6;word++)
            {
                ulong bits=ulong.MaxValue;
                if (word==left>>6) bits&=ulong.MaxValue<<(left&63);
                if (word==right>>6) bits&=ulong.MaxValue>>(63-(right&63));
                ref ulong row=ref dirty[z*words+word];
                for (ulong added=bits&~row;added!=0;added&=added-1) ++pending;
                row|=bits;
            }
        }

        // A house of the city is a plan until something comes near its walls, and building one takes a millisecond
        // or more. So whatever comes into somebody's reach is built on another processor before the first ray asks.
        void Prepare(ref ObserverSlot slot)
        {
            ref readonly var eye=ref slot.Eye;
            if (eye.Radius<=0 || !map.Size.Inside(eye.At)) return;
            int home=(int)eye.At.y/Span*columns+(int)eye.At.x/Span+1;
            if (home==slot.Home) return;
            slot.Home=home;
            List<Structure> plans=null;
            // Two tiles further than he sees, so the work is done before he gets there.
            var (left,right,bottom,top)=Around(eye.At,eye.Radius+2*Span);
            for (int z=bottom;z<=top;z++)
            for (int x=left;x<=right;x++)
            {
                ref var plot=ref plots[z*columns+x];
                if (plot==null) continue;
                (plans??=new()).AddRange(plot);
                plot=null;
            }
            if (plans==null) return;
            var from=eye.At;
            plans.Sort((a,b) => (a.Center-from).sqrMagnitude.CompareTo((b.Center-from).sqrMagnitude));
#if !UNITY_WEBGL || UNITY_EDITOR
            System.Threading.Tasks.Task.Run(() => { foreach (var house in plans) house.City.Open(); });
#endif
        }

        void MarkSmoke(int now)
        {
            foreach (var cloud in map.Smoke)
            {
                var at=cloud.Center(now,out float radius).Ground();
                for (int i=0;i<count;i++)
                {
                    ref var slot=ref observers[i];
                    if (slot.Smoky || slot.Down || !slot.Eye.Near(at,radius)) continue;
                    if (!slot.Marked) Mark(slot.Eye);
                    slot.Smoky=true;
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
                Add(air.OnStation(game.Ticks) ? new Eye(air.Station,Sortie.Radius,altitude:Sortie.SightHeight) : default);
            }
            else
            {
                float camera=VehicleLibrary.PatrolCamera.Reach(map.SightShare(game.Ticks));
                foreach (var drone in game.Drones)
                    Add(game.OwnDesk.Units[drone.Id].Scouting ? new Eye(drone.DronePoint,Skirmish.DroneGroundRadius(camera),camera,drone.Drone.Height(game.Ticks)) : default);
                var people=game.People;
                int total=people.Count;
                for (int i=0;i<total;i++)
                {
                    var p=people[i];
                    if (p.Team.Side!=viewer) continue;
                    bool away=p.Team.Isolated || !p.Mobile || p.Inside && !p.WatchingPost;
                    Add(away ? default : p.Ducked ? Lowered(p) : new Eye(p,game.Ticks,map),p.Ducked);
                }
            }

            // Under fire a guard drops below his window and looks out again within a second or so.
            // Forgetting his street each time would pulse the whole block.
            Eye Lowered(Person p) => n<count && game.Ticks-observers[n].Up<Duck &&
                observers[n].Eye.At.Equals(p.Aperture) ? observers[n].Eye : default;

            void Add(in Eye eye,bool ducked=false)
            {
                // Keep a stable slot even when a lookout ducks or falls.
                if (n==observers.Length) Array.Resize(ref observers,2*n);
                ref var slot=ref observers[n];
                bool moved=n>=count || !eye.Same(slot.Eye);
                slot.Down=ducked && eye.Radius>0;
                if (!ducked) slot.Up=game.Ticks;
                slot.Marked=moved || rebuild || slot.Missed && !ducked;
                // A patrol can discover an old crater long after the shot. Only
                // rays within reach of that patch lose their cached result.
                if (!aerial)
                    for (int j=knownHoles;j<holes.Count && !slot.Marked;j++) slot.Marked=eye.Near(holes[j].At,holes[j].Radius+1);
                if (slot.Marked)
                {
                    slot.Version=++sequence;
                    slot.EyeZ=null;
                }
                else if (Verified>=0 && slot.EyeZ is float z && z!=map.SightBase(eye.At,null,hidden)+eye.EyeHeight)
                    throw new InvalidOperationException($"Stale observer height at {eye.At}");
                // Repaint a departing cloud without invalidating static terrain rays.
                if (slot.Smoky) slot.Marked=true;
                if (slot.Marked)
                {
                    Mark(eye);
                    if (moved && n<count) Mark(slot.Eye);
                }
                slot.Smoky=false;
                slot.Missed&=slot.Down;
                slot.Eye=eye;
                if (moved) Prepare(ref slot);
                ++n;
            }
            for (int i=n;i<count;i++)
            {
                Mark(observers[i].Eye);
                observers[i]=default;
            }
            count=n;
            knownHoles=holes.Count;
            if (!aerial && count!=0 && map.Smoke.Count!=0) MarkSmoke(game.Ticks);
#if UNITY_EDITOR
            int queued=0;
            foreach (ulong row in dirty)
                for (ulong bits=row;bits!=0;bits>>=1) queued+=(int)(bits&1);
            Debug.Assert(queued==pending);
#endif
            // A new report may have changed the ground under the tile at hand.
            sampled=false;
            tick=game.Ticks;
        }

        // The cells of the tile at hand that nobody has lit yet and this observer sees.
        ulong Seen(int observer,Vector2 first,ulong open)
        {
            ref var slot=ref observers[observer];
            ref readonly var eye=ref slot.Eye;
            ref var entry=ref rays[(observer*197+active)&(rays.Length-1)];
            if (entry.eye!=slot.Version || entry.tile!=active)
                entry=(slot.Version,active,entry.blocker,0,0,0);
            // EyeZ is only sampled inside the map and is cleared on movement.
            if (!slot.EyeZ.HasValue && !map.Size.Inside(eye.At)) return 0;
            float start=slot.EyeZ??=map.SightBase(eye.At,null,hidden)+eye.EyeHeight;
            // A port can change without the observer moving, so nothing seen through one is kept.
            bool outside=eye.room==null;
            ulong lit=0;
            bool over=false;
            if (outside && (open&~entry.tested)!=0) Ends(first);
            for (int i=0;i<Tile*Tile;i++)
            {
                ulong bit=1UL<<i;
                if ((open&bit)==0) continue;
                var at=Point(first,i);
                if (!eye.Near(at)) continue;
                bool seen=(entry.seen&bit)!=0;
                if ((entry.tested&bit)==0)
                {
                    // What hid this tile a step ago mostly hides it still.
                    hidden.Blocker=entry.blocker;
                    hidden.Wall=default;
                    seen=outside ? eye.InSurvey(at) && map.SurveyGeometry(eye.At,start,at,ends[i],hidden) : eye.Sees(map,at,hidden);
                    if (hidden.Blocker!=0) entry.blocker=hidden.Blocker;
                    if (outside && seen && hidden.Leaves.All>0)
                    {
                        float reach=eye.Reach(at);
                        entry.leafy|=bit;
                        seen=Battlefield.ThroughLeaves(hidden.Leaves,false,(at-eye.At).sqrMagnitude,ref reach);
                        // No wall stopped it, so the cells beside this one ask for themselves.
                        hidden.Wall=default;
                    }
                    if (outside)
                    {
                        entry.tested|=bit;
                        if (seen) entry.seen|=bit;
                        // A wall mostly hides the cells beside this one as well.
                        else entry.tested|=hidden.Wall.Hides(map,eye.At,start,first,Cell,ends,open&~entry.tested,i);
                        // His answers are kept, so he can go on from here in the next frame.
                        over=Over;
                    }
                }
                // Smoke behind leaves has less reach to take, so the whole question is asked again.
                if (seen && outside && slot.Smoky) seen=(entry.leafy&bit)!=0 ? eye.Sees(map,at,hidden) :
                    map.ClearSmoke(eye.At.World(start),at.World(End(at)),reach:eye.Reach(at));
                if (Verified>=0 && outside)
                {
                    if (seen!=eye.Sees(map,at,hidden))
                        throw new InvalidOperationException($"Stale ground observation at {at} from {eye.At}");
                    ++Verified;
                }
                if (seen) lit|=bit;
                if (over)
                {
                    --source;
                    break;
                }
            }
            return lit;
        }

        static Vector2 Point(Vector2 first,int cell) => first+new Vector2((cell&(Tile-1))*Cell,cell/Tile*Cell);

        // The height of a standing man on each cell of the tile, the same for every observer.
        void Ends(Vector2 first)
        {
            if (sampled) return;
            sampled=true;
            for (int i=0;i<ends.Length;i++) ends[i]=End(Point(first,i));
        }

        float End(Vector2 at) => map.SightBase(at,null,hidden)+Standing;

        // A step moves the edges of what is seen, so a tile with an edge in it or beside a lit one has a turn
        // every round. Ground that is all light or far inside the dark has one every third.
        bool Edged(int tile)
        {
            if (coverage[tile]!=0) return coverage[tile]!=ulong.MaxValue;
            int x=tile%columns;
            return x>0 && coverage[tile-1]!=0 || x+1<columns && coverage[tile+1]!=0 ||
                tile>=columns && coverage[tile-columns]!=0 || tile+columns<coverage.Length && coverage[tile+columns]!=0;
        }

        // Take the next waiting tile and everybody who may see part of it.
        void Open()
        {
            while (true)
            {
                int column=cursor%columns;
                ref ulong word=ref dirty[Word(column,cursor/columns)];
                ulong bit=1UL<<column;
                active=cursor;
                // Nothing left in this word: on to the next one.
                cursor+=(word&~(bit-1))==0 ? Math.Min(64-(column&63),columns-column) : 1;
                if (cursor==coverage.Length)
                {
                    cursor=0;
                    ++round;
                }
                if ((word&bit)==0 || !(Edged(active) || (round+active)%3==0)) continue;
                word&=~bit;
                break;
            }
            --pending;
            source=near=most=0;
            lit=0;
            keep=sampled=false;
            if (nearby.Length<observers.Length) nearby=new int[observers.Length];
            var first=First(active);
            const int across=Span-Cell; // from the first sample to the last
            for (int i=0;i<count;i++)
            {
                ref var slot=ref observers[i];
                ref readonly var eye=ref slot.Eye;
                // A circle's bounding box can cover entire tiles beyond the last visible sample.
                if (eye.Radius<=0 || !eye.Near(new Vector2(Mathf.Clamp(eye.At.x,first.x,first.x+across),
                    Mathf.Clamp(eye.At.y,first.y,first.y+across)))) continue;
                // Leave a lowered guard's ground lit, then scan it again when he is back up.
                if (slot.Down) { keep=slot.Missed=true; continue; }
                nearby[near++]=i;
                // Whoever saw most of it last time is asked first, and the others only about the rest.
                if (i==best[active]) (nearby[0],nearby[near-1])=(i,nearby[0]);
            }
        }

        static Vector2 Corner => new(Cell/2,Cell/2);
        Vector2 First(int tile) => new Vector2(tile%columns*Span,tile/columns*Span)+Corner;

        // A tile is painted once everybody near it has been asked, never half of it.
        // If they move meanwhile it is back in the queue, and nobody is asked twice in this round.
        void Scan()
        {
            while (active>=0 || pending!=0)
            {
                if (active<0) Open();
                while (source<near && lit!=ulong.MaxValue)
                {
                    int observer=nearby[source++];
                    if (observer>=count || observers[observer].Eye.Radius<=0) continue;
                    ulong more=aerial ? Within(observers[observer].Eye) : Seen(observer,First(active),~lit);
                    lit|=more;
                    int cells=0;
                    for (;more!=0;more&=more-1) ++cells;
                    if (cells>most) (most,best[active])=(cells,observer);
                    if (Over) return;
                }
                ulong next=keep ? lit|coverage[active] : lit;
                if (next!=coverage[active]) Shade(active,next);
                active=-1;
                if (Over) return;
            }

            ulong Within(in Eye eye)
            {
                ulong seen=0;
                for (int i=0;i<Tile*Tile;i++)
                    if (eye.Near(Point(First(active),i))) seen|=1UL<<i;
                return seen;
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
            int z1=z+1<rows && (diff&(bottom<<56))!=0 ? z+1 : z;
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
            until=System.Diagnostics.Stopwatch.GetTimestamp()+Budget;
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
                foreach (var old in new Array[]{observers,dirty,coverage,light,repaint}) Array.Clear(old,0,old.Length);
                texture.GetPixelData<byte>(0).AsSpan().Clear();
                var home=air ? game.Own.Air.Station : game.Own.Yard;
                cursor=Mathf.Clamp((int)home.y/Span*columns+(int)home.x/Span,0,coverage.Length-1);
            }
            bool upload=reset;
            if (enabled)
            {
                if (tick!=game.Ticks || revision!=map.SurveyRevision || knownHoles!=game.ObservedCraters.Holes.Count) Refresh(game);
                else if (Settled) return;
                else hidden.BeginScan();
                blend=Mathf.Min(1,blend+elapsed/Transition);
                if (changed && blend>=1)
                {
                    Publish();
                    upload=true;
                }
                // With the time that is left, and at least one step of it.
                Scan();
            }
            if (upload) texture.Apply(false,false);
            // A moving squad runs one fade into the next. Easing each would make its view pulse.
            if (reset || before!=blend) ShowLive();
        }

        // The inspection lens replaces _SightMap with hypothetical coverage.
        // Tracks can only be read through the actual observers' texture.
        internal void ShowTracks(Landscape land) => land.ShowTracks(texture,!enabled);

        void ShowLive() => Show(texture,blend,!enabled ? 0 : aerial ? 2 : 1);

        void Show(Texture picture,float fade,float kind)
        {
            Shader.SetGlobalTexture(SightMap,picture);
            Shader.SetGlobalVector(SightState,new Vector4(1f/map.Width,1f/map.Height,fade,kind));
        }

        // Live observation continues underneath. Restoring it must not need
        // a scan (or even a tick, when the player has paused the battle).
        internal void ShowFrom(FieldGame play)
        {
            bool held=Forecast.Active;
            if (enabled && !aerial && Forecast.Show(play)) Show(Forecast.Texture,1,2);
            else if (held)
            {
                Forecast.Close();
                ShowLive();
            }
        }

        internal void Dispose()
        {
            var current=Shader.GetGlobalTexture(SightMap);
            if (current==texture || current==Forecast.Texture)
            {
                Shader.SetGlobalVector(SightState,Vector4.zero);
                Shader.SetGlobalTexture(SightMap,Texture2D.blackTexture);
            }
            UnityEngine.Object.Destroy(texture);
            UnityEngine.Object.Destroy(Forecast.Texture);
        }
    }
}
