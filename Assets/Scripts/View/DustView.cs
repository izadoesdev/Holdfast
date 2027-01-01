using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // The wall of dust and morning fog as the lens sees them (Dust.shader). The rules say how far anybody sees and where the
    // front stands. A place is as hazy as it is for the nearest of the player's own, so what they can't see he can't either.
    internal sealed class DustView
    {
        const int Cell=8, Every=5; // metres, and ticks between two looks at where everybody stands
        const int Apart=2; // metres between two looks at the ground
        const float Farthest=160; // as in the shader. From there on a place is as dim as it gets
        const float Closing=12; // metres a look. Where a squad falls silent the dust closes over it in a second or two
        // The rule counts sight in map metres, four real ones each, and the wall is drawn by the same scale. Real ones reach
        // 1,500 m. This is a low one, so that its crest stays in the picture until it is nearly overhead (docs/FORMULAS.md).
        const float Height=500/Person.FootScale;
        const float FogTop=60;
        const float Sighted=Weather.Warning+30; // seconds before it arrives
        static readonly int Air=Shader.PropertyToID("_DustAir"), Way=Shader.PropertyToID("_DustWay"), Tone=Shader.PropertyToID("_DustTone"),
            Near=Shader.PropertyToID("_DustNear"), Ground=Shader.PropertyToID("_DustGround");

        readonly Battlefield map;
        readonly Material paint;
        readonly Closed closed;
        readonly Texture2D sheet, ground;
        readonly int columns, rows;
        readonly int[] nearest;
        readonly float[] metres;
        readonly ushort[] texels, lies;
        readonly List<Lee> beside=new(); // what each standing house does to the dust, by its place in the map's list
        readonly List<Vector2> own=new();
        int looked=int.MinValue;
        float? worst;
        bool built;
        Camera shown, shut; // whose picture has dust in it now, and whose leaves out what the dust hides
        MaterialPropertyBlock twice;
        // A film names the seconds until the wall is there, whatever the battle's own weather (Checks/Film.cs).
        (float arrival,float at,bool held)? staged;

        // How much of the sun and the sky the dust over the middle of the picture takes, and the colour it gives the rest.
        internal float Veil { get; private set; }
        internal Color Tint => map.Layout.Land.Desert ? map.Layout.Land.Earth : Color.white;

        internal DustView(Battlefield map,Texture3D billows)
        {
            this.map=map;
            paint=new Material(Resources.Load<Shader>("Field/Dust")) { hideFlags=HideFlags.HideAndDontSave };
            paint.SetTexture("_Turbulence",billows);
            closed=new(paint);
            RenderPipelineManager.beginCameraRendering+=Receive;
            columns=(map.Width+Cell-1)/Cell;
            rows=(map.Height+Cell-1)/Cell;
            nearest=new int[columns*rows];
            metres=new float[columns*rows];
            texels=new ushort[2*columns*rows];
            sheet=new Texture2D(columns,rows,TextureFormat.RGHalf,false,true)
                { name="Nearest of ours", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear, hideFlags=HideFlags.HideAndDontSave };
            paint.SetTexture(Near,sheet);
            lies=new ushort[2*(map.Width/Apart)*(map.Height/Apart)];
            ground=Lie();
            paint.SetTexture(Ground,ground);
            // Dust gives back what the ground it comes from does, fog's drops nearly all colours alike.
            var land=map.Layout.Land;
            Color tone=land.Desert ? land.Earth*.42f : new Color(.60f,.63f,.67f);
            paint.SetVector(Tone,new Vector4(tone.r,tone.g,tone.b,.3f));
        }

        internal void Dispose()
        {
            Landscape.Rising=1;
            RenderPipelineManager.beginCameraRendering-=Receive;
            UnityEngine.Object.Destroy(paint);
            UnityEngine.Object.Destroy(sheet);
            UnityEngine.Object.Destroy(ground);
        }

        // A pass joins the renderer only while its lens is drawn. Queued any earlier it goes to whichever camera is drawn next,
        // piles up while none is, and can outlive its battle.
        void Receive(ScriptableRenderContext context,Camera lens)
        {
            if (lens==shut) lens.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(closed);
        }

        internal void Stage(float? arrival,bool held=false) => (staged,worst,looked)=(arrival is { } seconds ? (seconds,Time.time,held) : null,null,int.MinValue);

        // The weather of this picture, and to a fraction of a tick when the wall arrives.
        Weather Now(int tick,float fraction,out float arrival)
        {
            if (staged is not { } film)
            {
                var weather=map.WeatherAt(tick);
                arrival=weather.Arrival-fraction*Skirmish.Step;
                return weather;
            }
            arrival=film.arrival-(film.held ? 0 : Time.time-film.at);
            float start=map.Layout.Land.Desert ? -Weather.Crossing(map.Layout) : 0;
            return new Weather(map.Layout,Weather.Staged,Mathf.FloorToInt((start-arrival)/Skirmish.Step),storm:true);
        }

        static float Gust(float arrival,float past) =>
            Mathf.SmoothStep(0,1,Mathf.InverseLerp(50,5,arrival))*(1-Mathf.SmoothStep(0,1,past-2));

        // The same front for a staged film and a match. Fog never carries grit.
        internal (float Age,float Wind) Front(int tick,float fraction)
        {
            if (!map.Layout.Land.Desert) return default;
            var weather=Now(tick,fraction,out float arrival);
            if (arrival>=0 || weather.Visibility>=map.Layout.Land.Visibility) return default;
            return (-arrival,Gust(arrival,-arrival/Weather.Crossing(map.Layout)));
        }

        internal void Show(Camera lens,Skirmish game,float fraction,bool all)
        {
            var land=map.Layout.Land;
            var weather=Now(game.Ticks,fraction,out float arrival);
            float ahead=Mathf.Max(0,Laws.Extinction(weather.Sight)-Laws.Extinction(land.Visibility/Person.FootScale)), behind=0, front=0;
            var view=lens.transform;
            var (eye,forward)=(view.position,view.forward);
            var middle=lens.orthographic || forward.y>=0 ? eye : eye+forward*Mathf.Min(2000,eye.y/Mathf.Max(.05f,-forward.y));
            Landscape.Rising=1;
            if (weather.Dust && arrival<Sighted)
            {
                float crossing=Weather.Crossing(map.Layout), past=-arrival/crossing;
                front=-arrival*Weather.Speed;
                // From its first metre the wall is as thick as it gets. It clears everywhere alike.
                behind=past<1.5f ? Laws.Extinction(worst??=staged==null ? map.WorstSight(game.Ticks) :
                    new Weather(map.Layout,Weather.Staged,Mathf.RoundToInt(.5f*crossing/Skirmish.Step),storm:true).Sight) : ahead;
                // It comes out of the haze of the horizon a little before anybody reports it.
                behind*=Mathf.Exp(-12*Mathf.InverseLerp(Weather.Warning+5,Sighted,arrival));
                // The cold air that drives the dust runs out ahead of it. Smoke leans over long before the wall is there.
                Landscape.Rising=1+2.5f*Gust(arrival,past);
            }
            shown=shut=null;
            if (ahead<1e-5f && behind<1e-5f)
            {
                Veil=0;
                looked=int.MinValue;
                // The first picture of a battle comes behind the loading page. Drawn once there with no dust in it, the
                // shader is built before the wall needs it.
                if (built || lens.orthographic) return;
                paint.SetVector(Air,Vector4.zero);
                Draw(lens);
                shut=lens;
                return;
            }

            bool above=FieldCamera.Above(lens);
            float low=above ? 0 : Mathf.SmoothStep(0,1,Mathf.InverseLerp(40,18,Mathf.Asin(Mathf.Clamp(-forward.y,-1,1))*Mathf.Rad2Deg));
            Darken(middle,front,ahead,behind,land.Desert ? Height : FogTop);
            // The chart and the aircraft's own picture are drawn straight down, and nothing flies in this.
            if (lens.orthographic) return;
            // From above a wall that is still beyond the edge of the picture costs nothing.
            var wind=Weather.Wind;
            if (ahead<1e-5f && low==0 && front<Vector2.Dot(middle.Ground(),wind)-3*Vector3.Distance(eye,middle)-300) return;

            float blend=Look(game,fraction,all);
            paint.SetVector(Air,new Vector4(ahead,behind,front,land.Desert ? Height : FogTop));
            paint.SetVector(Way,new Vector4(wind.x,wind.y,low,blend));
            Draw(shown=lens);
            // From the ground it covers so much of the picture once it is this near that much of the field needs no painting. From
            // above something shows through everywhere.
            if (low>.5f && Vector2.Dot(eye.Ground(),wind)-front<700) shut=lens;
        }

        // How high the ground lies, in metres, a look every other metre: from above the dust lies over it in a layer.
        Texture2D Lie()
        {
            int columns=map.Width/Apart, rows=map.Height/Apart;
            ushort open=Mathf.FloatToHalf(1);
            for (int i=0;i<columns*rows;i++)
                (lies[2*i],lies[2*i+1])=(Mathf.FloatToHalf(map.GroundHeight(new Vector2((i%columns+.5f)*Apart,(i/columns+.5f)*Apart))),open);
            foreach (var house in map.Structures)
            {
                var lee=house.CanAdapt ? new Lee(house,map) : default;
                beside.Add(lee);
                lee.Lay(lies,columns);
            }
            return Sheet(columns,rows,lies);
        }

        static Texture2D Sheet(int columns,int rows,ushort[] pairs)
        {
            var sheet=new Texture2D(columns,rows,TextureFormat.RGHalf,false,true)
                { name="Ground under the dust", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear, hideFlags=HideFlags.HideAndDontSave };
            sheet.SetPixelData(pairs,0);
            sheet.Apply(false,true);
            return sheet;
        }

        // A house has fallen or gone up. Only its own share is taken out or put in, one house a look.
        void Rearrange()
        {
            for (int i=0;i<map.Structures.Count;i++)
            {
                if (i==beside.Count) beside.Add(default);
                var house=map.Structures[i];
                if (house.CanAdapt==beside[i].Stands) continue;
                var lee=house.CanAdapt ? new Lee(house,map) : beside[i];
                beside[i]=house.CanAdapt ? lee : default;
                int columns=map.Width/Apart;
                lee.Lay(lies,columns,!house.CanAdapt);
                var area=lee.Area;
                if (area.width<=0 || area.height<=0) continue;
                var part=new ushort[2*area.width*area.height];
                for (int z=0;z<area.height;z++) Array.Copy(lies,2*((area.y+z)*columns+area.x),part,2*z*area.width,2*area.width);
                var patch=Sheet(area.width,area.height,part);
                Graphics.CopyTexture(patch,0,0,0,0,area.width,area.height,ground,0,0,area.x,area.y);
                UnityEngine.Object.Destroy(patch);
                return;
            }
        }

        // Before a house the wind slows down and what it carries crowds together. Behind it, where the wind is weak, it lifts little.
        // Where that is follows from the size of the house (docs/FORMULAS.md, Dust walls).
        readonly struct Lee
        {
            const float Slowed=.4f, Lifted=.6f; // of the wind at its wall, and of the dust that is lifted right there (by eye)
            internal readonly bool Stands;
            internal readonly RectInt Area; // which looks at the ground it changes
            readonly float wide, front, still; // metres across the wind, slowed ahead of it, and without wind behind it
            readonly Vector2 half, along, side, corner, right, up; // by the house's own axes: the wind's way and across it, and where the looks are

            internal Lee(Structure house,Battlefield map)
            {
                Stands=true;
                Vector2 wind=Weather.Wind, level=new(-wind.y,wind.x);
                half=house.Half;
                along=house.ToLocal(house.Center+wind);
                side=house.ToLocal(house.Center+level);
                wide=2*(half.x*Mathf.Abs(side.x)+half.y*Mathf.Abs(side.y));
                float broad=wide/house.Height, deep=4*half.x*half.y/(wide*house.Height);
                front=1.5f*wide/(1+.8f*broad);
                still=1.8f*wide/(Mathf.Pow(deep,.3f)*(1+.24f*broad));
                Vector2 from=house.Center-wind*(half.magnitude+front), to=house.Center+wind*(half.magnitude+3*still);
                level=new Vector2(Mathf.Abs(level.x),Mathf.Abs(level.y))*(.5f*wide);
                Vector2 low=(Vector2.Min(from,to)-level)/Apart, high=(Vector2.Max(from,to)+level)/Apart;
                var area=new RectInt { xMin=Mathf.FloorToInt(low.x), yMin=Mathf.FloorToInt(low.y), xMax=Mathf.CeilToInt(high.x), yMax=Mathf.CeilToInt(high.y) };
                area.ClampToBounds(new RectInt(0,0,map.Width/Apart,map.Height/Apart));
                Area=area;
                corner=house.ToLocal(new Vector2(Apart,Apart)*.5f);
                right=house.ToLocal(new Vector2(1.5f*Apart,.5f*Apart))-corner;
                up=house.ToLocal(new Vector2(.5f*Apart,1.5f*Apart))-corner;
            }

            internal void Lay(ushort[] lies,int columns,bool gone=false)
            {
                for (int z=Area.yMin;z<Area.yMax;z++)
                for (int x=Area.xMin;x<Area.xMax;x++)
                {
                    float px=corner.x+x*right.x+z*up.x, py=corner.y+x*right.y+z*up.y;
                    float beside=(px*side.x+py*side.y)/(.5f*wide), round=1-beside*beside;
                    if (round<=0) continue;
                    round=Mathf.Sqrt(round);
                    // How far down the wind its near wall and its far wall stand from here.
                    float into=float.NegativeInfinity, outOf=float.PositiveInfinity;
                    Pass(px,along.x,half.x);
                    Pass(py,along.y,half.y);
                    if (into>=outOf || into>front*round || -outOf>3*still*round) continue;
                    float thick=into>0 ? Before(into,round) : outOf<0 ? Behind(-outOf,round) : Mathf.Lerp(Before(0,round),Behind(0,round),-into/(outOf-into));
                    // Thick and thin run out to the sides, or they would meet in an edge.
                    thick=Mathf.Lerp(1,thick,round);
                    int i=2*(z*columns+x)+1;
                    lies[i]=Mathf.FloatToHalf(Mathf.HalfToFloat(lies[i])*(gone ? 1/thick : thick));

                    void Pass(float from,float way,float to)
                    {
                        if (Mathf.Abs(way)<1e-5f) way=1e-5f;
                        float a=(-to-from)/way, b=(to-from)/way;
                        (into,outOf)=(Mathf.Max(into,Mathf.Min(a,b)),Mathf.Min(outOf,Mathf.Max(a,b)));
                    }
                }
            }

            float Before(float away,float round) => 1/Mathf.Lerp(Slowed,1,away/(front*round));

            float Behind(float away,float round)
            {
                float gone=still*round/Mathf.Max(.01f,away), blows=Mathf.Max(0,1-gone*Mathf.Sqrt(gone));
                return 1-Lifted*(1-blows*blows*blows);
            }
        }

        // Where nothing shows through the dust nothing needs to be painted: ground, houses, men and smoke stay out of the picture
        // there. It is the same picture. Finding those places costs about a tenth of painting the ground (Dust.shader, Closed).
        sealed class Closed : ScriptableRenderPass
        {
            sealed class Data { public Material paint; public int pass; }
            readonly Material paint;
            readonly int pass;

            // After the depth of everything is known and copied, right before the first thing is painted.
            internal Closed(Material paint)
            {
                (this.paint,pass)=(paint,paint.FindPass("Closed"));
                renderPassEvent=RenderPassEvent.BeforeRenderingOpaques;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var target=frame.Get<UniversalResourceData>();
                if (!target.cameraDepthTexture.IsValid()) return;
                using var builder=graph.AddRasterRenderPass<Data>("Hidden by dust",out var data);
                (data.paint,data.pass)=(paint,pass);
                builder.UseTexture(target.cameraDepthTexture);
                builder.SetRenderAttachment(target.activeColorTexture,0);
                builder.SetRenderAttachmentDepth(target.activeDepthTexture,AccessFlags.ReadWrite);
                builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                    context.cmd.DrawProcedural(Matrix4x4.identity,data.paint,data.pass,MeshTopology.Triangles,3));
            }
        }

        // Drawn once more to weigh it, without a trace (ChipFight).
        internal bool Again()
        {
            if (!shown) return false;
            if (twice==null) (twice=new MaterialPropertyBlock()).SetFloat("_Again",1);
            Draw(shown,twice);
            return true;
        }

        void Draw(Camera lens,MaterialPropertyBlock more=null)
        {
            built=true;
            var view=lens.transform;
            var bounds=new Bounds(view.position+view.forward*(2*lens.nearClipPlane+1),Vector3.one);
            Graphics.RenderPrimitives(new RenderParams(paint) { camera=lens, worldBounds=bounds, matProps=more },MeshTopology.Triangles,3);
        }

        // The way of the sunlight to the middle of the picture. The wall's shadow comes before the wall when the sun stands behind it.
        void Darken(Vector3 middle,float front,float ahead,float behind,float top)
        {
            var sun=-Landscape.LightRay;
            float rise=Mathf.Max(.15f,sun.y), whole=top/rise, hidden=0;
            if (behind>0)
            {
                float gap=Vector2.Dot(middle.Ground(),Weather.Wind)-front, along=Vector2.Dot(sun.Ground(),Weather.Wind);
                float meet=Mathf.Abs(along)<1e-4f ? float.PositiveInfinity : -gap/along;
                hidden=gap<0 ? (along>0 ? Mathf.Min(whole,meet) : whole) : along<0 ? Mathf.Max(0,whole-meet) : 0;
            }
            float target=1-Mathf.Exp(-.3f*(behind*hidden+ahead*(whole-hidden)));
            // The eye follows a change of light over seconds, also when the player looks to the other side of the front.
            Veil=looked==int.MinValue ? target : Mathf.MoveTowards(Veil,target,Time.deltaTime/2.5f);
        }

        // How far each place is from the nearest of ours. Two looks are kept, and the picture goes from one to the other.
        float Look(Skirmish game,float fraction,bool all)
        {
            int tick=game.Ticks;
            bool fresh=tick<looked || tick>=looked+4L*Every;
            if (!fresh && tick<looked+Every) return Mathf.Clamp01((tick-looked+fraction)/Every);
            Rearrange();
            own.Clear();
            foreach (var p in game.People)
                if (p.Mobile && (all || p.Team.Side==game.Viewer && !p.Team.Isolated)) own.Add(p.Position);
            foreach (var drone in game.Drones)
                if (game.OwnDesk.Units[drone.Id].Scouting) own.Add(drone.DronePoint);

            Array.Fill(nearest,-1);
            Array.Fill(metres,Farthest);
            for (int i=0;i<own.Count;i++) Offer(Mathf.Clamp((int)own[i].x/Cell,0,columns-1),Mathf.Clamp((int)own[i].y/Cell,0,rows-1),i);
            // The nearest one of a place is nearly always the nearest one of a neighbour. One pass down and one up tell everybody.
            for (int z=0;z<rows;z++)
            {
                for (int x=0;x<columns;x++) { From(x,z,-1,0); From(x,z,-1,-1); From(x,z,0,-1); From(x,z,1,-1); }
                for (int x=columns-1;x>=0;x--) From(x,z,1,0);
            }
            for (int z=rows-1;z>=0;z--)
            {
                for (int x=columns-1;x>=0;x--) { From(x,z,1,0); From(x,z,1,1); From(x,z,0,1); From(x,z,-1,1); }
                for (int x=0;x<columns;x++) From(x,z,-1,0);
            }
            for (int i=0;i<metres.Length;i++)
            {
                float before=fresh ? metres[i] : Mathf.HalfToFloat(texels[2*i+1]);
                texels[2*i]=Mathf.FloatToHalf(before);
                texels[2*i+1]=Mathf.FloatToHalf(Mathf.MoveTowards(before,metres[i],Closing));
            }
            sheet.SetPixelData(texels,0);
            sheet.Apply(false);
            looked=tick;
            return Mathf.Clamp01(fraction/Every);

            void From(int x,int z,int dx,int dz)
            {
                int a=x+dx, b=z+dz;
                if (a>=0 && a<columns && b>=0 && b<rows && nearest[b*columns+a] is >=0 and var i) Offer(x,z,i);
            }

            void Offer(int x,int z,int i)
            {
                float away=Vector2.Distance(own[i],new Vector2((x+.5f)*Cell,(z+.5f)*Cell));
                int at=z*columns+x;
                if (away<metres[at]) (metres[at],nearest[at])=(away,i);
            }
        }
    }
}
