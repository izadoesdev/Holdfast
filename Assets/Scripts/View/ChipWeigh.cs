using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // What the graphics chip spends on each part of the picture, told to the play log. Unity gives only the time of the
    // whole picture, so while the loading page still covers the screen the battle is drawn a few times without one part after
    // another. Once for every version and size of the window, and from five places, one at each loading. The camp of the title
    // is weighed behind its own page. All of this, the turns (ChipTurns) and the weighing in battle (ChipFight) run only when
    // asked for: they draw pictures twice, show one again and add loading, which a player has not asked for.
    static class ChipWeigh
    {
        internal enum Part { Shadows, Contact, City, Ground, Layers, Plants, Army, Lens, Blur, Edges, Glow, Pyramid, All, Pixels }
        // In the order they are measured. The new picture memory of the last one disturbs nobody after it.
        internal static readonly string[] Names={"without shadows","without contact shading","without city","without ground","with the ground in one plain paint",
            "without grass, bushes and trees","without men, vehicles and works",
            "without lens effects","without the soft background","without smoothed edges","without glow","with contact shading out of a depth pyramid","without anything in it","at half scale"};
        internal const int Whole=-1;
        // Metres from the lower to the upper edge of the picture, 0 as the battle opens. The first is the view it opens with, the
        // second the same over the streets of a town, where the houses are, and the third as close as the lens comes there.
        static readonly (float span,bool streets)[] views={ (0,false), (0,true), (FieldCamera.Closest,true), (150,false), (900,false) };

        // The manager tells the chip's time four pictures late. Of six alike, those next to a change are thrown away, which
        // leaves room for two more or one less.
        const int Alike=6, Late=4, First=2, Last=4;
        const float Budget=.5f;
        const float Settled=.05f; // a picture faster than this no longer loads anything

        // Weigh. With a number after it, as checks give it, where nothing is saved: from that part on, and past the last one only
        // what a fight adds (ChipFight). A computer without a chip then goes by the time from picture to picture.
        const string Flag="-siltline-weigh";

        // Asked each time: the game's own field initializers come here first, where Unity answers nothing yet.
        internal static bool Asked => SavedOptions.Flag(Flag);
        static int Version => int.TryParse(Application.buildGUID is { Length:>5 } id ? id.Substring(0,6) : "",
            NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int number) ? (number&0x7FFFFF)<<8 : 0;

        // Here is for films: every part of the view the lens has now, then what a fight adds, each drawn twice (ChipFight), however
        // long that takes. It also tells the triangles.
        internal static IEnumerable<object> Run(FieldView view,FieldCamera rig,VideoSettings video,FieldGame play,bool here=false,Camp camp=null)
        {
            if (!here && (!Asked || !Application.isFocused && !Application.isBatchMode) || !FrameTimingManager.IsFeatureEnabled()) yield break;
            string key=$"Weighed{(camp!=null ? "Title" : "")}{Screen.width}x{Screen.height}";
            int saved=SavedOptions.Read(key,0), done=saved>>8==Version>>8 ? saved&255 : 0;
            if (int.TryParse(SavedOptions.Value(Flag),out int asked)) done=asked;
            if (here) done=0;
            int enough=Names.Length*(camp!=null ? 1 : views.Length);
            if (done>=enough) yield break;

            int all=here ? Names.Length+ChipFight.Names.Length : Names.Length;
            using var triangles=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Triangles Count");
            var corners=new long[all+2];
            var layers=new string[all+2];
            int place=done/Names.Length, next=done%Names.Length;
            var (focus,span,bearing)=(rig.Focus,rig.Span,rig.Bearing);
            var laid=new List<int>();
            var chip=new List<float>[all+2];
            for (int i=0;i<chip.Length;i++) chip[i]=new List<float>();
            var timing=new FrameTiming[1];
            ulong told=0;
            float opening=0, began=0, drawn=0;
            bool timed=false, lit=rig.Lens.enabled, counted=Timings.On;
            using var lacking=new Lacking(view,rig,video);
            try
            {
                Timings.On=false;
                rig.Lens.enabled=true;
                if (camp!=null && video.UpdateLighting(play.Game.Map.Layout.Id,camp.Second,title:true)) rig.RefreshHaze();
                Draw(Whole);
                yield return null;
                opening=Time.unscaledDeltaTime;
                began=Time.realtimeSinceStartup;
                var (away,streets)=views[place];
                var towns=play.Game.Towns;
                streets&=towns.Count>0;
                if (!here && camp==null && (away>0 || streets)) rig.Restore(streets ? towns[0].Center : focus,away>0 ? away : span,bearing);
                for (int i=0;i<Late;i++)
                {
                    Read(int.MinValue/2);
                    Draw(Whole);
                    yield return null;
                    if (Time.unscaledDeltaTime<Settled) break;
                }
                while (lacking.Look()) { }
                float seen=rig.Span, from=Time.realtimeSinceStartup;
                int pictures=0;
                bool closed=false;
                for (;;pictures++)
                {
                    Read(pictures);
                    if (pictures%Alike==0 && !closed)
                    {
                        float each=pictures>0 ? (Time.realtimeSinceStartup-from)/pictures : 0;
                        bool time=here || Time.realtimeSinceStartup-began+(2*Alike+Late)*each<=Budget;
                        closed=laid.Count>1 && (next==all || !time);
                        // Only a lens that stands among the men has a soft background.
                        if (next==(int)Part.Blur && camp==null && !here) next++;
                        laid.Add(laid.Count==0 || closed ? Whole : next++);
                    }
                    if (!here && camp==null && pictures==laid.Count*Alike)
                    {
                        // Whoever reads the chip's time next finds the view the battle opens with.
                        rig.Restore(focus,span,bearing);
                    }
                    if (pictures==laid.Count*Alike+Late) break;
                    Draw(pictures<laid.Count*Alike ? laid[pictures/Alike] : Whole);
                    yield return null;
                }
                if (!here) SavedOptions.Write(key,Version|(place*Names.Length+next));
                Debug.Log(Report(laid,chip,here ? corners : null,layers,seen,streets && !here && camp==null,camp!=null,video.Drawn,timed,pictures,opening,Time.realtimeSinceStartup-began));
            }
            finally
            {
                view.Effects.Twice=FieldEffects.Layers.None;
                if (camp!=null) rig.EndCampShot();
                if (!here) rig.Restore(focus,span,bearing);
                rig.Lens.enabled=lit;
                Timings.On=counted;
            }

            void Draw(int part)
            {
                lacking.Without=part<Names.Length ? part : Whole;
                view.Effects.Twice=part<Names.Length ? FieldEffects.Layers.None : (FieldEffects.Layers)(part-Names.Length+1);
                if (camp!=null)
                {
                    rig.CampShot(camp,0);
                    video.Focus(rig.Reach);
                }
                play.Unseen();
            }

            // Before the picture of this number is drawn.
            void Read(int picture)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].frameStartTimestamp>told)
                {
                    told=timing[0].frameStartTimestamp;
                    if (timing[0].gpuFrameTime>0) { timed=true; Note(picture-Late,(float)timing[0].gpuFrameTime); }
                }
                // A film's clock runs at its own pace, so this asks the computer's.
                float at=Time.realtimeSinceStartup;
                if (!timed) Note(picture-1,1000*(at-drawn));
                drawn=at;
                int whose=(picture-1)/Alike;
                if (picture<=0 || (picture-1)%Alike<First || whose>=laid.Count) return;
                corners[whose]=triangles.LastValue;
                layers[whose]=laid[whose]>=Names.Length ? view.Effects.Told : null;
            }

            void Note(int picture,float ms)
            {
                if (picture<0 || picture%Alike is <First or >Last || picture/Alike>=laid.Count) return;
                chip[picture/Alike].Add(ms);
            }
        }

        static string Report(List<int> laid,List<float>[] chip,long[] corners,string[] layers,float span,bool streets,bool title,float scale,bool timed,int pictures,float opening,float took)
        {
            var text=new StringBuilder("Chip by part, ").Append(Screen.width).Append('x').Append(Screen.height).Append(" at ").Append((scale*100).ToString("F0"))
                .Append(" %, view ").Append(span.ToString("F0")).Append(streets ? " m over the streets" : title ? " m, the title" : " m")
                .Append(timed ? ", chip ms: " : ", no chip time, ms from picture to picture: ");
            for (int i=0;i<laid.Count;i++)
            {
                if (i>0) text.Append(", ");
                text.Append(laid[i]>=Names.Length ? ChipFight.Names[laid[i]-Names.Length]+" drawn twice"+layers[i] :
                    laid[i]!=Whole ? Names[laid[i]] : i==0 ? "whole" : "whole again").Append(' ');
                var all=chip[i];
                all.Sort();
                text.Append(all.Count>0 ? all[all.Count/2].ToString("F1") : "-");
                if (corners!=null) text.Append(" (").Append(corners[i]/1000).Append(" thousand triangles)");
            }
            return text.Append("; ").Append(pictures).Append(" pictures in ").Append((took*1000).ToString("F0")).Append(" ms after a first one of ")
                .Append((opening*1000).ToString("F0")).Append(" ms").ToString();
        }
    }

    // The picture without a part of it. Everything is left out only while the pipeline draws, so it is back whatever happens
    // after it.
    sealed class Lacking : System.IDisposable
    {
        readonly FieldView view;
        readonly FieldCamera rig;
        readonly VideoSettings video;
        readonly Material plain=Resources.Load<Material>("Field/Materials/FinishEarthworks");
        readonly Shader ground=Resources.Load<Material>("Field/Meadow").shader;
        List<Renderer>[] standing;
        IEnumerator<bool> looking;
        System.Action back;
        int without=ChipWeigh.Whole;

        internal Lacking(FieldView view,FieldCamera rig,VideoSettings video)
        {
            (this.view,this.rig,this.video)=(view,rig,video);
            RenderPipelineManager.beginContextRendering+=Leave;
            RenderPipelineManager.endContextRendering+=Return;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginContextRendering-=Leave;
            RenderPipelineManager.endContextRendering-=Return;
            back?.Invoke();
            Without=ChipWeigh.Whole;
        }

        // A ChipWeigh.Part, or the whole picture.
        internal int Without
        {
            set
            {
                without=value;
                view.NoCity=value is (int)ChipWeigh.Part.City or (int)ChipWeigh.Part.All;
                view.NoPlants=value is (int)ChipWeigh.Part.Plants or (int)ChipWeigh.Part.All;
            }
        }

        // Finds out anew what stands on the field, a few hundred things at each call. False once it knows.
        internal bool Look()
        {
            looking??=view.Standing(found => standing=found).GetEnumerator();
            if (looking.MoveNext()) return true;
            looking=null;
            return false;
        }

        void Leave(ScriptableRenderContext _,List<Camera> cameras)
        {
            if (without==ChipWeigh.Whole || standing==null || !cameras.Contains(rig.Lens)) return;
            var part=(ChipWeigh.Part)without;
            if (part==ChipWeigh.Part.Layers)
            {
                // The same land under the paint of a sandbag: what it costs less are the ground's own layers.
                var laidBare=new List<(Renderer,Material)>();
                foreach (var land in standing[1])
                {
                    if (!land || land.sharedMaterial is not { } own || own.shader!=ground) continue;
                    laidBare.Add((land,own));
                    land.sharedMaterial=plain;
                }
                back=() => { foreach (var (land,own) in laidBare) if (land) land.sharedMaterial=own; };
                return;
            }
            var kept=part switch { ChipWeigh.Part.City => standing[0], ChipWeigh.Part.Ground => standing[1], ChipWeigh.Part.Army => standing[2], _ => null };
            if (kept==null)
            {
                back=video.Without(part);
                return;
            }
            var hidden=new List<Renderer>();
            foreach (var thing in kept)
            {
                if (!thing || thing.forceRenderingOff) continue;
                thing.forceRenderingOff=true;
                hidden.Add(thing);
            }
            back=() => { foreach (var thing in hidden) if (thing) thing.forceRenderingOff=false; };
        }

        void Return(ScriptableRenderContext _,List<Camera> cameras)
        {
            back?.Invoke();
            back=null;
        }
    }

    // Shows the last whole picture of the field once more in place of one that lacks a part. One picture shown twice nobody
    // notices, and the chip has painted the other one all the same.
    sealed class HeldPicture : ScriptableRenderPass
    {
        internal enum Turn { None, Keep, Show }
        internal Turn Now;
        RTHandle kept;

        internal HeldPicture()
        {
            renderPassEvent=RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture=true;
        }

        internal void Release()
        {
            kept?.Release();
            kept=null;
        }

        // Both turns lay one picture over another, so they cost the same.
        public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
        {
            var target=frame.Get<UniversalResourceData>();
            if (target.isActiveTargetBackBuffer) return;
            var shape=graph.GetTextureDesc(target.activeColorTexture);
            bool fits=kept!=null && kept.rt.width==shape.width && kept.rt.height==shape.height;
            if (Now==Turn.Show)
            {
                if (fits) graph.AddBlitPass(graph.ImportTexture(kept),target.activeColorTexture,Vector2.one,Vector2.zero,passName:"Held picture");
                return;
            }
            if (!fits)
            {
                kept?.Release();
                kept=RTHandles.Alloc(shape.width,shape.height,shape.format,name:"Held picture");
            }
            graph.AddBlitPass(target.activeColorTexture,graph.ImportTexture(kept),Vector2.one,Vector2.zero,passName:"Held picture");
        }
    }

    // Which order of drawing costs the chip less (VideoSettings.Order) only the player's own chip can say. The picture is the same,
    // so they take turns while the battle is played, and the play log gets a line for each.
    sealed class ChipTurns
    {
        // Some of the first seconds still load, and no turn is so long that the battle has become another one.
        const float Opening=15, Each=2, Again=120;
        const int Rounds=6;
        const int Settle=8; // the chip's time comes four pictures late, and the first ones make new picture memory
        static bool off => !ChipWeigh.Asked || SavedOptions.Check || SavedOptions.Value("-siltline-order")!=null;
        static readonly VideoSettings.Order[] all={ VideoSettings.Order.Primed, VideoSettings.Order.Free };
        readonly List<float> times=new(512);
        readonly List<float>[] turns=System.Array.ConvertAll(all,static _ => new List<float>());
        float played, spent, scale, low=float.MaxValue, high;
        int turn, pictures;

        // Both, and the picture without each of its parts (ChipFight), are drawn once behind the loading page, so that no turn
        // has anything to build.
        internal static IEnumerable<object> Warm(FieldView view,FieldCamera rig,VideoSettings video,FieldGame play)
        {
            if (off) yield break;
            bool lit=rig.Lens.enabled;
            try
            {
                rig.Lens.enabled=true;
                foreach (var order in all)
                {
                    video.InOrder=order;
                    play.Unseen();
                    yield return null;
                }
                video.InOrder=VideoSettings.Usual;
                using var lacking=new Lacking(view,rig,video);
                while (lacking.Look()) { }
                for (int part=ChipWeigh.Whole;part<(int)ChipWeigh.Part.Pixels;part++)
                {
                    lacking.Without=part;
                    video.Again.Now=part==ChipWeigh.Whole ? HeldPicture.Turn.Keep : HeldPicture.Turn.Show;
                    play.Unseen();
                    yield return null;
                }
            }
            finally
            {
                video.InOrder=VideoSettings.Usual;
                video.Again.Now=HeldPicture.Turn.None;
                rig.Lens.enabled=lit;
            }
        }

        // There and back again, so that a battle that grows takes as much from each.
        static int Whose(int turn) => turn/all.Length%2==0 ? turn%all.Length : all.Length-1-turn%all.Length;

        // Whether nobody else may weigh anything now.
        internal bool Busy => pictures>0;

        internal void Step(VideoSettings video,float gpu,float seconds,bool playing,float span)
        {
            if (turn==Rounds*all.Length || off) return;
            if (!playing || video.Drawn!=scale)
            {
                // Another sharpness has another price. The turn begins again.
                Begin(VideoSettings.Usual);
                return;
            }
            if ((played+=seconds)<Opening) return;
            var order=all[Whose(turn)];
            if (video.InOrder!=order && pictures==0) Begin(order);
            low=Mathf.Min(low,span);
            high=Mathf.Max(high,span);
            if (++pictures>Settle && gpu>0) times.Add(gpu);
            if ((spent+=seconds)<Each) return;
            if (times.Count==0) { turn=Rounds*all.Length; video.InOrder=VideoSettings.Usual; return; } // this chip tells no time
            turns[Whose(turn)].Add(ChipFight.Middle(times));
            if (++turn<Rounds*all.Length) { Begin(all[Whose(turn)]); return; }
            Begin(VideoSettings.Usual);
            for (int i=0;i<all.Length;i++)
            {
                var text=new StringBuilder("Chip by order, ").Append(all[i]).Append(": ");
                var each=string.Join(' ',turns[i].ConvertAll(static ms => ms.ToString("F2",CultureInfo.InvariantCulture)));
                text.Append(ChipFight.Middle(turns[i]).ToString("F2",CultureInfo.InvariantCulture)).Append(" ms (").Append(each).Append("), ")
                    .Append(Screen.width).Append('x').Append(Screen.height).Append(" at ").Append((scale*100).ToString("F0"))
                    .Append(" %, view ").Append(low.ToString("F0")).Append(" to ").Append(high.ToString("F0")).Append(" m");
                Debug.Log(text.ToString());
                turns[i].Clear();
            }
            // The fight has grown by the next time.
            (turn,played,low,high)=(0,Opening-Again,float.MaxValue,0);

            void Begin(VideoSettings.Order next)
            {
                video.InOrder=next;
                scale=video.Drawn;
                times.Clear();
                spent=pictures=0;
            }
        }
    }

    // The picture of a battle is weighed while it is fought. What a fight adds is drawn a second time for a few pictures without
    // leaving a trace, and as much longer as the chip takes is what that layer costs. Every other part is left out of one picture
    // in four, four times within a third of a second, and in its place the one before is shown again. Only while the camera rests:
    // in a pan that would be a small jerk. While the player has paused nothing on the screen moves at all, so everything still due is
    // weighed then. A chip changes its pace
    // all the time, so each part is told beside the whole picture of the same moment. Its own clock counts double where two
    // pictures overlap, so the time from picture to picture stands beside it, and the smaller of the two is nearer the truth (FieldScale).
    sealed class ChipFight
    {
        // Seconds from one part to the next while the battle runs and while it is paused, before the first one, until the same views
        // are weighed anew, and that the camera has stood still.
        const float Between=4, Paused=.3f, Opening=60, Again=240, Rest=.5f;
        const int Most=3; // times a battle for the same views, or a long one would be weighed for as long as it lasts
        const int Block=11, Late=6; // the chip's time comes four pictures late, give or take one
        const int Round=4, Lacks=2, Rounds=4, Pictures=Round*Rounds+1; // the third of every four pictures lacks the part
        internal static readonly string[] Names={ "smoke, dust and fire","the shade of smoke","marks and soot","thrown earth","the light of fires","the dust wall or fog" };
        static readonly float[] nearer={ 6,15,50,150,float.MaxValue }; // metres from the lower to the upper edge of the picture, first where one man is followed
        // The empty picture comes first: it is so much cheaper that it shows how late this chip tells its time.
        static readonly ChipWeigh.Part[] parts={ ChipWeigh.Part.All,ChipWeigh.Part.Ground,ChipWeigh.Part.Layers,ChipWeigh.Part.City,ChipWeigh.Part.Plants,
            ChipWeigh.Part.Army,ChipWeigh.Part.Shadows,ChipWeigh.Part.Contact,ChipWeigh.Part.Lens };

        sealed class Views
        {
            internal readonly StringBuilder Found=new();
            internal readonly List<float>[] Whole={ new(), new() };
            internal float Low=float.MaxValue, High, Rests=Opening;
            internal int Part, Still, Times;
        }
        readonly Views[] views=System.Array.ConvertAll(nearer,static _ => new Views());
        // By the chip's clock, and from picture to picture.
        const int Clocks=2;
        readonly List<float>[,] blocks={ { new(Block), new(Block), new(Block) }, { new(Block), new(Block), new(Block) } };
        readonly float[,] told=new float[Clocks,Pictures+Late];
        readonly int[] late={ 4,1 };
        Lacking lacking;
        float waited, scale, played, rested;
        int picture, near;
        bool halted;
        Matrix4x4 stood;

        // Whether the chip draws more or less now than the picture takes.
        internal bool Busy => picture>0;

        internal void Step(FieldView view,FieldCamera rig,VideoSettings video,float gpu,float seconds,bool playing,bool paused)
        {
            if (!ChipWeigh.Asked) return;
            played+=seconds;
            var stands=rig.Lens.transform.localToWorldMatrix;
            rested=stands==stood ? rested+seconds : 0;
            stood=stands;
            int now=System.Array.FindIndex(nearer,far => rig.Span<=far);
            if (!playing || picture>0 && (video.Drawn!=scale || now!=near || paused!=halted)) { Stop(); return; }
            var here=views[near=now];
            halted=paused;
            if (picture==0 && ((waited+=seconds)<(paused ? Paused : Between) || played<here.Rests)) return;
            int part=here.Part-Names.Length;
            if (part>=0 && rested<Rest) { if (picture>0) Stop(); return; }
            if (picture==0 && part>=0 && (lacking??=new Lacking(view,rig,video)).Look()) return;
            scale=video.Drawn;
            here.Low=Mathf.Min(here.Low,rig.Span);
            here.High=Mathf.Max(here.High,rig.Span);
            if (part<0 ? !Twice() : !Left()) return;
            Stop();
            if (paused) here.Still++;
            if (++here.Part<Names.Length+parts.Length) return;
            Tell(here);
            views[near]=new Views { Times=here.Times+1, Rests=here.Times+1<Most ? played+Again : float.PositiveInfinity };

            float Clock(int clock) => clock==0 ? gpu : 1000*seconds;

            // Before, with the layer twice, and after.
            bool Twice()
            {
                var effects=view.Effects;
                if (picture%Block>=Late)
                    for (int clock=0;clock<Clocks;clock++) if (Clock(clock)>0) blocks[clock,picture/Block].Add(Clock(clock));
                effects.Twice=++picture/Block==1 ? (FieldEffects.Layers)(here.Part+1) : FieldEffects.Layers.None;
                if (picture<3*Block) return false;
                here.Found.Append(", ").Append(Names[here.Part]).Append(' ').Append(Both(clock =>
                {
                    if (blocks[clock,0].Count==0 || blocks[clock,1].Count==0 || blocks[clock,2].Count==0) return "-";
                    float alone=.5f*(Middle(blocks[clock,0])+Middle(blocks[clock,2]));
                    here.Whole[clock].Add(alone);
                    return Told((Middle(blocks[clock,1])-alone)*effects.Whole);
                })).Append(effects.Told);
                return true;
            }

            bool Left()
            {
                for (int clock=0;clock<Clocks;clock++) told[clock,picture]=Clock(clock);
                bool lacks=picture<Pictures && picture%Round==Lacks;
                lacking.Without=lacks ? (int)parts[part] : ChipWeigh.Whole;
                video.Again.Now=picture>=Pictures ? HeldPicture.Turn.None : lacks ? HeldPicture.Turn.Show : HeldPicture.Turn.Keep;
                if (++picture<Pictures+Late) return false;
                here.Found.Append(", ").Append(ChipWeigh.Names[(int)parts[part]]).Append(' ').Append(Both(clock =>
                {
                    if (parts[part]==ChipWeigh.Part.All)
                    {
                        float most=0;
                        for (int by=clock==0 ? 3 : 1;by<(clock==0 ? Late : Round);by++) if (Less(clock,by,out _) is var less && less>most) (most,late[clock])=(less,by);
                    }
                    float saved=Less(clock,late[clock],out float whole);
                    if (whole<=0) return "-";
                    here.Whole[clock].Add(whole);
                    return Told(whole-saved)+" of "+Told(whole);
                }));
                return true;
            }

            // How much less the chip took where the part was missing than for the pictures before it and after the next, if its time
            // comes this many pictures late. The next one itself may have shared the chip with it.
            float Less(int clock,int by,out float whole)
            {
                var with=new List<float>();
                var less=new List<float>();
                for (int i=Lacks;i<Pictures;i+=Round)
                {
                    float before=told[clock,i-1+by], after=told[clock,i+2+by], without=told[clock,i+by];
                    if (before<=0 || after<=0 || without<=0) continue;
                    with.Add(.5f*(before+after));
                    less.Add(.5f*(before+after)-without);
                }
                whole=with.Count>0 ? Middle(with) : 0;
                return less.Count>0 ? Middle(less) : 0;
            }

            void Stop()
            {
                view.Effects.Twice=FieldEffects.Layers.None;
                video.Again.Now=HeldPicture.Turn.None;
                if (lacking!=null) lacking.Without=ChipWeigh.Whole;
                foreach (var b in blocks) b.Clear();
                waited=picture=0;
            }
        }

        void Tell(Views from)
        {
            if (from.Whole[1].Count>0)
                Debug.Log("Chip in battle, ms by its own clock | from picture to picture: whole "+Both(clock => from.Whole[clock].Count>0 ? Told(Middle(from.Whole[clock])) : "-")+from.Found+"; "+Screen.width+"x"+Screen.height+
                    " at "+(scale*100).ToString("F0")+" %, view "+from.Low.ToString("F0")+" to "+from.High.ToString("F0")+" m, "+from.Part+" of "+(Names.Length+parts.Length)+" weighed, "+from.Still+" while paused");
        }

        static string Both(System.Func<int,string> told) => told(0)+" | "+told(1);

        // The battle is over. What was weighed of a view so far is worth telling too.
        internal void End()
        {
            for (int i=0;i<views.Length;i++) { Tell(views[i]); views[i]=new Views(); }
            lacking?.Dispose();
            lacking=null;
        }

        static string Told(float ms) => ms.ToString("F1",CultureInfo.InvariantCulture);

        internal static float Middle(List<float> list)
        {
            list.Sort();
            return (list[(list.Count-1)/2]+list[list.Count/2])*.5f;
        }
    }

    public sealed partial class FieldEffects
    {
        // The smoke of this picture as the chip gets it, for a bench outside the game: which films there are, then the corners.
        internal void Write(System.IO.BinaryWriter into)
        {
            into.Write(reels.Length);
            for (int i=0;i<reels.Length;i++) { into.Write(reelNames[i]); into.Write(reels[i].First); into.Write(reels[i].times.Length); }
            into.Write(cloudCount);
            into.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(new System.ReadOnlySpan<CloudVertex>(cloud,0,cloudCount)));
        }

        // The layers a fight lays over the picture, for ChipFight, and which of them is drawn twice now.
        internal enum Layers { None, Smoke, Shade, Marks, Earth, Lights, Storm }
        internal Layers Twice;
        // What was drawn twice, in words, and how many times its cost the whole layer is.
        internal string Told { get; private set; }
        internal float Whole { get; private set; }
        static readonly int Again=Shader.PropertyToID("_Again");
        readonly Dictionary<Material,Material> unseen=new();
        readonly List<Vector4> twiceLit=new();

        internal void DrawTwice()
        {
            if (Twice==Layers.None) return;
            Whole=1;
            Told="";
            switch (Twice)
            {
                case Layers.Smoke:
                    float seen=0;
                    for (int i=0;i+3<cloudCount;i+=4)
                    {
                        Vector3 a=cloud[i+2].Position-cloud[i].Position, b=cloud[i+3].Position-cloud[i+1].Position;
                        seen+=.5f*Mathf.Abs(Vector3.Dot(a,smokeRight)*Vector3.Dot(b,smokeUp)-Vector3.Dot(a,smokeUp)*Vector3.Dot(b,smokeRight));
                    }
                    Told=$" ({cloudCount/4} pieces, {(seen/(4*smokeView.Width*smokeView.Height)).ToString("F1",System.Globalization.CultureInfo.InvariantCulture)} pictures full, {runs[1]/4} pieces at half size)";
                    // Those at half size once more in their own picture, laid over again, and the places it leaves. What lies behind them
                    // and in front of them here.
                    if (runs[1]>0)
                    {
                        large.Twice=true;
                        LayOver(large.None);
                        Draw(fullSize[1],clouds,1);
                    }
                    Draw(smoke,clouds);
                    Draw(smoke,clouds,2);
                    break;
                case Layers.Shade:
                    if (shades.Count==0) break;
                    shading.Twice=true;
                    Draw(shadePaint,shade);
                    // Every place is marked now, and once more is once each as well: whoever comes first takes the mark away.
                    if (!unseen.TryGetValue(shadePaint,out var once)) break;
                    once.SetFloat("_Left",(float)CompareFunction.Equal);
                    once.SetFloat("_Marks",(float)StencilOp.Zero);
                    break;
                case Layers.Marks:
                    Draw(scarPaint,scars.Mesh);
                    Draw(scarPaint,stains);
                    break;
                case Layers.Earth:
                    int shown=0;
                    foreach (var rim in rims) if (rim!=null) { Draw(rimMaterials[0],rim.Mesh); shown++; }
                    foreach (var patch in burnt) { Draw(rimMaterials[0],patch.Rim.Mesh); shown++; }
                    Told=$" ({shown} places)";
                    break;
                case Layers.Lights:
                    // The same fires once more, too weak to light anything.
                    Shader.GetGlobalVectorArray(Flashes,twiceLit);
                    int lit=0, more=0;
                    while (lit<twiceLit.Count && twiceLit[lit].w>0) lit+=2;
                    for (;lit+more<twiceLit.Count && more<lit;more+=2)
                    {
                        var source=twiceLit[more];
                        source.w=1e-4f;
                        (twiceLit[lit+more],twiceLit[lit+more+1])=(source,twiceLit[more+1]);
                    }
                    if (more==0) { Told=lit==0 ? " (none)" : " (as many as there can be, not weighed)"; break; }
                    Shader.SetGlobalVectorArray(Flashes,twiceLit);
                    Whole=(float)lit/more;
                    Told=$" ({lit/2} of them)";
                    break;
                case Layers.Storm: if (!Storm.Again()) Told=" (none)"; break;
            }

            void Draw(Material own,Mesh mesh,int part=0)
            {
                if (part>=mesh.subMeshCount || mesh.GetIndexCount(part)==0) return;
                if (!unseen.TryGetValue(own,out var again)) unseen.Add(own,again=new Material(own));
                again.CopyPropertiesFromMaterial(own);
                again.SetFloat(Again,1);
                Graphics.RenderMesh(new RenderParams(again) { camera=lens, receiveShadows=true, shadowCastingMode=ShadowCastingMode.Off, worldBounds=mesh.bounds },mesh,part,Matrix4x4.identity);
            }
        }
    }

    public sealed partial class FieldView
    {
        // What is handed to the chip anew for every picture stays away by these.
        internal bool NoCity, NoPlants;

        // What stands in the scene by itself: houses, the ground with its river and wires, and all the rest. True for every few
        // hundred things looked at, and there may be new ones before the next.
        internal IEnumerable<bool> Standing(System.Action<List<Renderer>[]> done)
        {
            var land=root.Find(Ground);
            var houses=new HashSet<Transform>();
            foreach (var b in buildings.Live)
            {
                if (b.Body) houses.Add(b.Body);
                if (b.Ruin) houses.Add(b.Ruin);
            }
            var all=new[]{new List<Renderer>(),new List<Renderer>(),new List<Renderer>()};
            var left=new Stack<(Transform at,int kind)>();
            left.Push((root,2));
            for (int seen=1;left.Count>0;seen++)
            {
                var (at,kind)=left.Pop();
                if (!at || !at.gameObject.activeSelf) continue;
                if (houses.Contains(at)) kind=0;
                else if (at==land) kind=1;
                if (at.TryGetComponent<Renderer>(out var part) && part.enabled) all[kind].Add(part);
                foreach (Transform child in at) left.Push((child,kind));
                if (seen%300==0) yield return true;
            }
            done(all);
        }
    }
}
