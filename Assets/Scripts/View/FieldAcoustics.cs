using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The orthographic lens is tens of metres behind the field. Listen at
    // head height at its focus, with a wider stereo centre as it pulls back.
    // Build the nearby finite surfaces once, for all the sounds in this frame.
    internal sealed class FieldAcoustics
    {
        internal struct Path
        {
            public float Gain, Pan, Cutoff;
            public float Echo, Delay, EchoPan;
            public Vector2 Image;
        }

        struct Wall
        {
            public Vector2 Normal;
            public float Plane, Middle, Half, Bottom, Top, Door, Lintel, Loss, Return;
        }

        readonly Wall[] walls=new Wall[96];
        int count, cuts;
        Battlefield map;
        (FieldEffects source,float phase,int tick) weather;
        Structure house;
        Vector2 right;
        float height, widthSq, detail, ceiling;
        public Vector2 Focus { get; private set; }
        public float Span { get; private set; }
        public bool Silent { get; private set; }=true;
        internal bool Detailed => !Silent && detail>0;
        public bool Cut { get; private set; }
        public bool PathsChanged { get; private set; }
        public bool Holding(Battlefield field,float phase,int tick) =>
            map==field && !Silent && weather.tick==tick && weather.phase==phase;

        public void Listen(Battlefield field,Vector2 focus,Vector2 across,float span,bool quiet,List<Site> sites=null,
            int viewer=1,(FieldEffects source,float phase,int tick) weather=default)
        {
            bool silent=quiet || span>=150;
            Cut=map!=field || Silent && !silent || weather.phase<this.weather.phase || weather.tick<this.weather.tick ||
                (Focus-focus).sqrMagnitude>64 || span>Span*2 || Span>span*2;
            int previous=count;
            PathsChanged=Cut || !Focus.Equals(focus);
            map=field;
            this.weather=weather;
            Focus=focus;
            right=across;
            Span=span;
            widthSq=Mathf.Max(2.25f,span*span*.13f);
            Silent=silent;
            detail=Mathf.InverseLerp(92,32,span);
            count=0;
            house=null;
            if (!Detailed) { PathsChanged|=previous>0; return; }
            // Trace samples the ground between source and listener as well as the walls.
            PathsChanged|=cuts!=field.Cuts.Count;
            cuts=field.Cuts.Count;
            height=map.Elevation(focus)+1.38f;

            // Public scenery and our finished work only. Never consult an
            // occupant, a door reservation, or a rival's construction list.
            foreach (var b in field.Structures)
            {
                if (count==walls.Length) break;
                if (b.Collapsed || b.BuiltBy==-viewer || (!b.CanAdapt && b.Model!="Bunker")) continue;
                float distance=(b.Center-focus).sqrMagnitude;
                if (distance>40*40) continue;
                var x=b.ToWorld(Vector2.right)-b.Center;
                var z=b.ToWorld(Vector2.up)-b.Center;
                float ground=field.Natural(b.Center);
                float deck=ground+b.Floor;
                if (b.Contains(focus))
                {
                    height=deck+1.38f;
                    house=b;
                    ceiling=b.TwoStorey ? deck+Structure.Upstairs : float.PositiveInfinity;
                }
                // Front openings in Art/district.py. Door is the walkable
                // approach, sometimes off to one side, not the actual opening.
                var (loss,bounce)=(b.Plan?.wall ?? b.Model) switch
                {
                    "Farm" or "plaster" or "cream" => (.62f,.19f),
                    "Mill" or "timber" or "log" => (.46f,.11f),
                    "Barn" or "brick" => (.69f,.21f),
                    "Hangar" or "cargo" => (.53f,.25f),
                    _ => (.74f,.12f)
                };
                float solid=1-.16f*b.Stage;
                Shell(b.Center,x,z,b.Half,ground-1.1f,ground+b.WallHeight,loss*solid,bounce*solid,b.DoorHalfWidth,deck+b.DoorHeight);
                if (b.TwoStorey && distance<14*14)
                    Rooms(b,x,z,deck,loss*solid,house==b ? bounce*solid : 0);
            }
            if (sites!=null)
                foreach (var site in sites)
                {
                    if (count==walls.Length) break;
                    if (site.Side==viewer && !site.Lost && site.Host==null && (site.Position-focus).sqrMagnitude<36*36)
                        Yard(site);
                }
            foreach (var line in field.Defences)
            {
                if (count==walls.Length) break;
                if (line.side==-viewer || line.type!=Works.Sandbags) continue;
                var near=Battlefield.NearestOnLine(focus,line.a,line.b);
                if ((near-focus).sqrMagnitude>24*24) continue;
                var axis=line.b-line.a;
                float ground=field.Natural(near);
                Panel((line.a+line.b)*.5f,Vector2.Perpendicular(axis.normalized),axis.magnitude*.5f,ground-.1f,ground+1.15f,.34f,0);
            }
            PathsChanged|=count!=previous;
        }

        // Art/works.py local metres. Import mirrors X, then FieldView.Make
        // scales the assembled yard across the ground, never in height.
        void Yard(Site site)
        {
            var z=Footprint.ToWorld(Vector2.up,Vector2.zero,site.Yaw);
            var x=Vector2.Perpendicular(z);
            float floor=map.Natural(site.Position), scale=site.Plan.Scale;
            void Box(float u,float v,float w,float d,bool tent=false)
            {
                Shell(site.Position+(x*u+z*v)*scale,x,z,new Vector2(w,d)*(.5f*scale),floor-.1f,floor+(tent ? 3.3f : 2.5f),
                    tent ? .26f : .55f,tent ? .036f : .23f,tent ? .75f*scale : 0,floor+2);
            }
            // FieldView.Research seats the two unscaled models against opposite edges.
            float Edge(Works type)
            {
                var part=Blueprint.Of(type);
                return .5f*(site.Plan.Width/scale-part.Width/part.Scale);
            }
            void Hall(float u) => Box(u,0,8.39f,5.48f);
            void Relay(float u) => Box(u-1.374f,.239f,2.423f,3.526f);
            switch (site.Type)
            {
                case Works.ForwardBase: Box(-.601f,.461f,5.351f,6.614f,true); Box(4.117f,1.419f,2.447f,5.266f); break;
                case Works.Research: Hall(Edge(Works.Bunkhouse)); Relay(-Edge(Works.Relay)); break;
                case Works.Clinic: Box(-.71f,.329f,5.544f,5.533f,true); break;
                case Works.Depot: Box(-3.491f,1.077f,2.392f,5.073f); Box(-.845f,1.077f,2.392f,5.073f); break;
                case Works.Relay: Relay(0); break;
                case Works.Bunkhouse: Hall(0); break;
            }
        }

        void Shell(Vector2 at,Vector2 x,Vector2 z,Vector2 half,float low,float top,float loss,float bounce,float door,float lintel)
        {
            var d=Focus-at;
            float u=Vector2.Dot(d,x), v=Vector2.Dot(d,z);
            bool inside=Mathf.Abs(u)<=half.x && Mathf.Abs(v)<=half.y;
            Panel(at-x*half.x,-x,half.y,low,top,loss,inside || u<-half.x ? bounce : 0);
            Panel(at+x*half.x, x,half.y,low,top,loss,inside || u> half.x ? bounce : 0);
            Panel(at+z*half.y, z,half.x,low,top,loss,inside || v> half.y ? bounce : 0);
            Panel(at-z*half.y,-z,half.x,low,top,loss,inside || v<-half.y ? bounce : 0,door,lintel);
        }

        // Ground-floor partitions and open passages from Art/interior.py.
        // The mill has an open workshop instead of the farmhouse hallway.
        void Rooms(Structure b,Vector2 x,Vector2 z,float floor,float loss,float bounce)
        {
            float edge=b.Half.x-.22f, top=floor+Structure.Upstairs;
            void Along(float u,float a,float end) =>
                Panel(b.ToWorld(new Vector2(u,(a+end)*.5f)),x,(end-a)*.5f,floor,top,loss*.73f,bounce*.74f);
            void Across(float a,float end) =>
                Panel(b.ToWorld(new Vector2((a+end)*.5f,1)),z,(end-a)*.5f,floor,top,loss*.73f,bounce*.74f);
            if (b.Plan!=null)
            {
                float end=b.Half.y-1.49f;
                Along(-.733f,-end,end);
                Along(.733f,-end,end);
                return;
            }
            Across(-edge,-edge+.25f);
            Across(-edge+1.09f,-.7f);
            if (b.Model=="Mill") return;
            Along(-.65f,-2.63f,-2.1f); Along(-.65f,-1.3f,2.63f);
            Along(.65f,-2.63f,-2.1f); Along(.65f,-1.3f,1.4f); Along(.65f,2.2f,2.63f);
            Across(.7f,edge);
        }

        void Panel(Vector2 centre,Vector2 normal,float half,float low,float top,float loss,float bounce,float door=0,float lintel=0)
        {
            if (count==walls.Length || half<=0) return;
            var d=centre-Focus;
            var wall=new Wall
            {
                Normal=normal, Plane=Vector2.Dot(d,normal), Middle=Vector2.Dot(d,Vector2.Perpendicular(normal)),
                Half=half, Bottom=low, Top=top, Door=door, Lintel=lintel, Loss=loss, Return=bounce
            };
            // Damage or construction can change a direct path under a stationary ear.
            ref var old=ref walls[count++];
            if (!PathsChanged)
                PathsChanged=old.Loss!=loss || old.Plane!=wall.Plane || old.Middle!=wall.Middle ||
                    old.Normal!=normal || old.Half!=half || old.Top!=top || old.Bottom!=low ||
                    old.Door!=door || old.Lintel!=lintel;
            old=wall;
        }

        public float Pan(Vector2 source)
        {
            var d=source-Focus;
            return .88f*Vector2.Dot(d,right)/Mathf.Sqrt(widthSq+d.sqrMagnitude);
        }

        internal struct WheelContact
        {
            public Path Sound;
            public float Soft, Deck, Snow, Spray, SprayPan;

            // Damp grit settles with the dust. Water in the ruts keeps
            // hissing under a tyre after the rain itself has moved on.
            internal void Ground(FoleyTone tone,Color surface,float water,float weight,float pan)
            {
                bool gravel=tone==FoleyTone.Grit;
                float damp=1-FieldEffects.LooseDust(surface);
                Soft+=weight*(gravel ? damp : 1);
                // A wet film hisses gently even between hollows. The louder
                // bursts follow the same pool depths as the visible spray.
                float spray=weight*(gravel ? 1 : .35f)*(.24f*damp+.76f*water);
                if (spray<=0) return;
                Spray+=spray;
                SprayPan=Mathf.Lerp(SprayPan,pan,spray/Spray);
            }
        }

        // A tyre can be behind a low wall while the engine is clear. Trace
        // the rolling bed once, but sample both sides of each axle so the
        // near verge and the far end of a crossing come in progressively.
        internal WheelContact Wheels(in Motion pose,in AxleLayout axles,float detail)
        {
            var contact=new WheelContact
            {
                Sound=Trace(pose.Position.World(map.Natural(pose.Position)+.18f),true)
            };
            contact.Sound.Echo*=detail;
            float weight=detail*.25f;
            var side=Vector2.Perpendicular(pose.Facing)*axles.HalfTrack;
            var rear=pose.Position-pose.Facing*axles.Rear;
            var front=rear+pose.Facing*axles.Wheelbase;
            Sample(front-side);
            Sample(front+side);
            Sample(rear-side);
            Sample(rear+side);
            return contact;

            void Sample(Vector2 at)
            {
                var tone=FieldView.Tread(map,at,false);
                switch (tone)
                {
                    case FoleyTone.Grit:
                    case FoleyTone.Turf:
                        var surface=weather.source?.ContactWeather(at,weather.phase) ?? Color.clear;
                        float water=weather.source?.RoadWater(at,surface) ?? 0;
                        contact.Ground(tone,surface,water,weight,Pan(at));
                        break;
                    case FoleyTone.Boards when map.Bridge(at): contact.Deck+=weight; break;
                    case FoleyTone.Snow: contact.Snow+=weight; break;
                    default: contact.Soft+=weight; break;
                }
            }
        }

        public Path Trace(Vector3 source,bool reflect=false)
        {
            if (Silent) return default;
            var at=source.Ground();
            var path=new Path { Pan=Pan(at), Gain=1, Cutoff=22000 };
            if (detail<=0) return path;
            var d=at-Focus;
            float dy=source.y-height, distance=Mathf.Sqrt(d.sqrMagnitude+dy*dy);
            float through=1;
            if (house!=null && source.y>=ceiling && house.Contains(at)) through=.52f;
            if (distance>2)
            {
                var mid=Focus+d*.5f;
                bool hard=house!=null && house.Contains(mid) || map.OnRoad(mid) || map.Bridge(mid) || map.CutWeight(mid)>1.09f;
                through*=1-(hard ? .025f : map.Shore(mid)<1.38f ? .19f : .13f)*Mathf.InverseLerp(2,20,distance);
                // A bank or the lip of a cut can stand above a low source.
                for (int j=1;j<=3;j++)
                {
                    float t=j*.25f;
                    if (map.Elevation(Focus+d*t)<=height+t*dy+.12f) continue;
                    through*=.6f;
                    break;
                }
            }
            for (int i=0;i<count;i++)
            {
                ref readonly var w=ref walls[i];
                float a=w.Plane, b=a-Vector2.Dot(d,w.Normal);
                bool crossing=a*b<0;
                if (!crossing && (!reflect || w.Return<=path.Echo || a*b<=.01f)) continue;
                // Mirror the source across the wall. A return is real only
                // if the specular point is on the panel, outside its opening.
                float t=a/(crossing ? a-b : a+b);
                float y=height+t*dy;
                if (y<w.Bottom || y>w.Top) continue;
                float along=Mathf.Abs(t*Vector2.Dot(d,Vector2.Perpendicular(w.Normal))-w.Middle);
                if (along>w.Half) continue;
                // Ease across a jamb or over a low wall instead of switching
                // the entire engine or river loop at a razor-thin boundary.
                float edge=Mathf.Min(w.Half-along,w.Top-y);
                if (w.Door>0) edge=Mathf.Min(edge,Mathf.Max(along-w.Door,y-w.Lintel));
                float coverage=Mathf.Clamp01(edge*7);
                if (crossing) { through*=1-w.Loss*coverage; continue; }
                float extra=Mathf.Sqrt(distance*distance+4*a*b)-distance;
                if (extra<.7f || extra>22) continue;
                float strength=w.Return*coverage/(1+.13f*extra);
                if (strength<=path.Echo) continue;
                path.Echo=strength;
                path.Delay=extra/343;
                path.Image=at+w.Normal*(2*b);
            }
            path.Gain=Mathf.Lerp(1,through,detail);
            path.Cutoff=Mathf.Max(540,22000*path.Gain*path.Gain/(1+.035f*distance*detail));
            path.Echo*=detail;
            if (path.Echo>0) path.EchoPan=Pan(path.Image);
            return path;
        }
    }

    // Filters affect every source on their object; keep each one off the
    // interface tones and all other voices. Allocated only at field setup.
    internal sealed class FieldVoice
    {
        public readonly AudioSource Source;
        readonly AudioLowPassFilter filter;

        internal static AudioLowPassFilter Filter(GameObject holder)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return null; // Web Audio has no Unity low-pass component.
#else
            return holder.AddComponent<AudioLowPassFilter>();
#endif
        }

        public FieldVoice(GameObject parent,string name)
        {
            var child=new GameObject(name);
            child.transform.SetParent(parent.transform,false);
            Source=child.AddComponent<AudioSource>();
            Source.playOnAwake=false;
            filter=Filter(child);
        }

        public void Set(float gain,float pan,float cutoff)
        {
            float blend=Source.isPlaying ? 1-Mathf.Exp(-Time.unscaledDeltaTime*38) : 1;
            Source.volume=Mathf.Lerp(Source.volume,gain,blend);
            Source.panStereo=Mathf.Lerp(Source.panStereo,pan,blend);
            if (filter) filter.cutoffFrequency=Mathf.Lerp(filter.cutoffFrequency,cutoff,blend);
        }

        public void Release()
        {
            if (!Source.isPlaying) return;
            float volume=Source.volume*Mathf.Exp(-Time.unscaledDeltaTime*55);
            if (volume<.001f) Source.Stop();
            else Source.volume=volume;
        }
    }
}
