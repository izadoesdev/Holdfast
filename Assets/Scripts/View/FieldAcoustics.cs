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
            public float Echo, Delay;
            public Vector2 Image;
        }

        struct Wall
        {
            public Vector2 Normal;
            public float Plane, Middle, Half, Bottom, Top, Door, Lintel, Loss, Return;
        }

        readonly Wall[] walls=new Wall[96];
        int count;
        Battlefield map;
        Structure house;
        Vector2 right;
        float height, widthSq, detail, ceiling;
        public Vector2 Focus { get; private set; }
        public float Span { get; private set; }
        public bool Silent { get; private set; }=true;
        public bool Cut { get; private set; }

        public void Listen(Battlefield field,Vector2 focus,Vector2 across,float span,bool quiet,List<Site> sites=null)
        {
            Cut=map!=field || Silent || (Focus-focus).sqrMagnitude>64 || span>Span*2 || Span>span*2;
            map=field;
            Focus=focus;
            right=across;
            Span=span;
            widthSq=Mathf.Max(2.25f,span*span*.13f);
            Silent=quiet || span>=150;
            detail=Mathf.InverseLerp(92,32,span);
            count=0;
            house=null;
            if (Silent || detail<=0) return;
            height=map.Elevation(focus)+1.38f;

            // Public scenery and our finished work only. Never consult an
            // occupant, a door reservation, or a rival's construction list.
            foreach (var b in field.Structures)
            {
                if (count==walls.Length) break;
                if (b.Collapsed || b.BuiltBy<0 || (!b.CanAdapt && b.Model!="Bunker")) continue;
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
                    if (site.Side>0 && !site.Lost && site.Host==null && (site.Position-focus).sqrMagnitude<36*36)
                        Yard(site);
                }
            foreach (var line in field.Defences)
            {
                if (count==walls.Length) break;
                if (line.side<0 || line.type!=Works.Sandbags) continue;
                var near=Battlefield.NearestOnLine(focus,line.a,line.b);
                if ((near-focus).sqrMagnitude>24*24) continue;
                var axis=line.b-line.a;
                float ground=field.Natural(near);
                Panel((line.a+line.b)*.5f,Vector2.Perpendicular(axis.normalized),axis.magnitude*.5f,ground-.1f,ground+1.15f,.34f,0);
            }
        }

        // Art/works.py: a yard is not a solid block. Fabric tents, steel
        // containers and the back of the open motor shed have different returns.
        void Yard(Site site)
        {
            var z=Footprint.ToWorld(Vector2.up,Vector2.zero,site.Yaw);
            var x=Vector2.Perpendicular(z);
            float floor=map.Natural(site.Position);
            void Box(float u,float v,float w,float d,bool tent=false)
            {
                Shell(site.Position+x*u+z*v,x,z,new Vector2(w,d)*.5f,floor-.1f,floor+(tent ? 3.3f : 2.5f),
                    tent ? .26f : .55f,tent ? .036f : .23f,tent ? .75f : 0,floor+2);
            }
            switch (site.Type)
            {
                case Works.ForwardBase: Box(-.6f,.46f,5.35f,6.61f,true); Box(4.12f,1.42f,2.45f,5.27f); break;
                case Works.Barracks: Box(-2.94f,.51f,4.63f,7,true); Box(2.94f,.51f,4.63f,7,true); break;
                case Works.Clinic: Box(-.71f,.33f,5.54f,5.53f,true); break;
                case Works.Depot: Box(-3.49f,1.08f,2.39f,5.07f); Box(-.85f,1.08f,2.39f,5.07f); break;
                case Works.Relay: Box(-1.37f,.24f,2.42f,3.53f); break;
                case Works.Bunkhouse: Box(0,0,8.4f,5.48f); break;
                case Works.MotorPool: Panel(site.Position+z*4.64f,z,5.12f,floor,floor+4.13f,.5f,.24f); break;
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
            walls[count++]=new Wall
            {
                Normal=normal, Plane=Vector2.Dot(d,normal), Middle=Vector2.Dot(d,Vector2.Perpendicular(normal)),
                Half=half, Bottom=low, Top=top, Door=door, Lintel=lintel, Loss=loss, Return=bounce
            };
        }

        public float Pan(Vector2 source)
        {
            var d=source-Focus;
            return .88f*Vector2.Dot(d,right)/Mathf.Sqrt(widthSq+d.sqrMagnitude);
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
                if (w.Door>0 && y<w.Lintel) edge=Mathf.Min(edge,along-w.Door);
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
            if (filter) filter.cutoffFrequency=cutoff;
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
