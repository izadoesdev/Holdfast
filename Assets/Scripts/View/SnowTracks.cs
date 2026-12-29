using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // A history of compressed snow, independent of which models were drawn.
    // Only the live ground observation can show it. It contains no unit ID,
    // age, allegiance or heading and never enters a contact report.
    internal sealed class SnowTracks
    {
        readonly RenderTexture print;
        readonly float halfPixel;
        readonly Mesh stamps=new() { name="Snow contacts",indexFormat=IndexFormat.UInt32 };
        readonly CommandBuffer draw=new() { name="Pack snow" };
        readonly List<Vector3> points=new();
        readonly List<int> triangles=new();
        readonly List<Trail> paths=new();
        int last=-1;

        internal SnowTracks(Battlefield map,Material ground)
        {
            // Four samples per metre leave a boot distinct from the next print.
            float scale=Mathf.Min(4,(float)SystemInfo.maxTextureSize/Mathf.Max(map.Width,map.Height));
            halfPixel=.5f/scale;
            print=new RenderTexture(Mathf.FloorToInt(map.Width*scale),Mathf.FloorToInt(map.Height*scale),0,RenderTextureFormat.R8,RenderTextureReadWrite.Linear)
                { name="Compressed snow",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear };
            ground.SetTexture("_SnowTracks",print);
            stamps.MarkDynamic();
        }

        internal struct Trail
        {
            internal Vector2 At,Side;
            internal float Walked;
            internal bool Right,Down;
        }

        internal void Record(Skirmish game,Material ruts)
        {
            int tick=game.Ticks;
            bool reset=last<0 || tick<last || !print.IsCreated();
            if (reset)
            {
                paths.Clear();
                if (!print.IsCreated()) print.Create();
            }
            else if (last==tick) return;
            var map=game.Map;
            float elapsed=(tick-last)*Skirmish.Step;
            last=tick;
            points.Clear();
            for (int i=0;i<game.People.Count;i++)
            {
                if (i==paths.Count) paths.Add(default);
                paths[i]=Trace(paths[i],game.People[i],map,elapsed,halfPixel,points);
            }
            if (!reset && points.Count==0) return;
            draw.Clear();
            draw.SetRenderTarget(print,reset ? RenderBufferLoadAction.DontCare : RenderBufferLoadAction.Load,RenderBufferStoreAction.Store);
            if (reset) draw.ClearRenderTarget(false,true,Color.clear);
            if (points.Count>0)
            {
                int count=points.Count/4*6;
                while (triangles.Count<count) triangles.Add(FieldEffects.QuadCorner(triangles.Count));
                stamps.Clear();
                stamps.SetVertices(points);
                stamps.SetTriangles(triangles,0,count,0,false);
                draw.DrawMesh(stamps,Matrix4x4.identity,ruts,0,1);
            }
            Graphics.ExecuteCommandBuffer(draw);
        }

        internal static Trail Trace(Trail trail,Person p,Battlefield map,float elapsed,float halfPixel,List<Vector3> points)
        {
            var at=p.Position;
            if (!p.Mobile || !p.Grounded || p.Inside || !map.Size.Inside(at) || !map.Snow(at) || map.Sheltered(at))
                return default;
            var spec=p.Team.Vehicle;
            var across=Vector2.Perpendicular(p.Facing);
            var side=spec==null ? Vector2.zero : across*spec.HalfTrack;
            // Never draw a line across embarkation, a relocation or a replay jump.
            float reach=elapsed*(spec?.Speed ?? 6.4f)+Skirmish.BodyGap;
            if (trail.Down && (at-trail.At).sqrMagnitude<=reach*reach)
            {
                Vector2 step=at-trail.At;
                if (spec!=null && (step!=Vector2.zero || side!=trail.Side))
                {
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        var start=trail.At+sign*trail.Side;
                        var end=at+sign*side;
                        float tread=Mathf.Max(halfPixel,spec.Ride.Tread);
                        var edge=trail.Side.normalized*tread;
                        var tip=across*tread;
                        Strip(start-edge,start+edge,end+tip,end-tip);
                    }
                }
                else if (step!=Vector2.zero)
                {
                    float length=step.magnitude;
                    var forward=step/length;
                    float stride=FieldView.StepLength(p.Stance,p.Velocity.magnitude,p.Stance==Stance.Prone,1);
                    trail.Walked+=length;
                    while (trail.Walked>=stride)
                    {
                        trail.Walked-=stride;
                        trail.Right=!trail.Right;
                        var foot=at-forward*trail.Walked+across*(trail.Right ? .1f : -.1f);
                        var sole=forward*Mathf.Max(.15f,halfPixel);
                        var edge=Vector2.Perpendicular(forward)*Mathf.Max(.1f,halfPixel);
                        Strip(foot-sole-edge,foot-sole+edge,foot+sole+edge,foot+sole-edge);
                    }
                }
            }
            else trail=default;
            trail.At=at;
            trail.Side=side;
            trail.Down=true;
            return trail;

            void Strip(Vector2 a,Vector2 b,Vector2 c,Vector2 d)
            {
                points.Add(new(a.x,a.y,-1));
                points.Add(new(b.x,b.y,1));
                points.Add(new(c.x,c.y,1));
                points.Add(new(d.x,d.y,-1));
            }
        }

        internal void Dispose()
        {
            draw.Release();
            Object.Destroy(stamps);
            Object.Destroy(print);
        }
    }
}
