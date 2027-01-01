using System.Threading.Tasks;
using UnityEngine;

namespace Siltline
{
    // Shows the film of the battle. The page, the lens and the clock are here; what it shows is settled in BattleFilm.
    public sealed partial class FieldGame
    {
        BattleFilm film;
        Task<BattleFilm> cutting;
        BattleFilm.Clip framed;
        internal BattleFilm Film => film;
        internal bool Filming => film is { Running: true };
        // The recording stands at the first take, and nothing works on it any more.
        internal bool FilmLaid => film is { Ready: true } && worker!=null && seek is null or { IsCompleted: true };
        internal float FilmCover => OnCourse && loading==null ? film.Cover(Game.Ticks+remainder/Skirmish.Step) : 1;

        // While the page is read the film is cut and the recording runs up to its first take, both beside the drawing.
        void PrepareFilm()
        {
            if (loading!=null || Root!=Panel.Report || Report==null || !CanWatch || OnCourse || Seeking || seek!=null) return;
            if (film==null)
            {
                if (cutting==null && Game.Winner==0) return;
                var (game,report)=(Game,Report);
                cutting??=Beside(()=>new BattleFilm(game,report));
                if (!cutting.IsCompleted) return;
                if (cutting.IsFaulted) { Debug.LogException(cutting.Exception); film=new BattleFilm(); }
                else film=cutting.Result;
                cutting=null;
            }
            if (film.Ready || film.Clips.Count==0) return;
            film.Ready=true;
            var pass=worker=new BattleReplay(recorded,film.Clips[0].From);
            Fetch(recorded.Rules);
            var land=layout?.Id==recorded.Map ? layout : Vale.Load(recorded.Map);
            // The finished battle never moves again, so every replay of it shares the ground it was planned on.
            var ground=film.Record.StartingGround;
            seek=Task.Run(()=>pass.Rebuild(land,ground:ground));
        }

        void WatchFilm()
        {
            if (film==null || film.Clips.Count==0 || !CanWatch) return;
            film.Start();
            BeginSeek(film.Clips[0].From,film.Clips[0].At,true);
        }

        void StopFilm()
        {
            if (!Filming) return;
            if (OnCourse) Silence(false);
            film.Stop();
            framed=null;
            Rig?.EndFilm();
        }

        void OpenClip(int id)
        {
            // Portraits refer to the full service record, including deeds outside the short film.
            if (id<0)
            {
                var battle=film?.Record ?? Game;
                if (hud.DeedAt(~id) is not { } e) return;
                if (CanWatch) BeforeEvent(e.Tick,e.At);
                else LookAt(new Review(-1,e.At,e.Tick,battle,MenuMotion,(BattleFilm.PlaceName(battle,e.At),BattleFilm.Told(battle,e))));
                return;
            }
            if (film?.ReviewAt(id) is not { } review) return;
            if (Filming) LeaveCourse();
            LookAt(review);
        }

        // Reports of the minutes between two takes are old by the time the next one begins.
        void Silence(bool on)
        {
            if (film.Silent==on) return;
            film.Silent=on;
            if (on)
            {
                Game.OwnDesk.Notice-=Notify;
                Game.OwnDesk.Reported-=Sounds.Report;
            }
            else
            {
                Game.OwnDesk.Notice+=Notify;
                Game.OwnDesk.Reported+=Sounds.Report;
            }
        }

        // One budgeted replay step per frame behind a card, then play the take at its own pace.
        (float,bool,long) FilmClock(float dt)
        {
            const int leap=256;
            long start=Timings.Cpu;
            var clip=film.Now;
            if (dt==0) return Stand();
            // Review already has the complete record. Never make the closing card wait for unshown minutes.
            if (clip==null)
            {
                film.Stood+=dt;
                if (film.Stood>=BattleFilm.Card) LeaveCourse();
                return Stand();
            }
            int before=Game.Ticks;
            if (before<clip.From)
            {
                Silence(true);
                if (!showing.Advance(Mathf.Min(leap,clip.From-before))) { ReplayFailed(); return (0,true,start); }
                remainder=0;
                film.Stood+=dt;
                StepsThisFrame=Game.Ticks-before;
                return Stand();
            }
            Silence(false);
            if (!clip.Settle(Game,16) || film.Stood<BattleFilm.Card-BattleFilm.SoundFirst)
            {
                film.Stood+=dt;
                return Stand();
            }
            var clock=ReplayClock(dt,clip.To);
            if (!Filming || Game.Ticks<clip.To) return clock;
            remainder=0;
            soloPaused=false;
            film.Next();
            return clock;

            (float,bool,long) Stand()
            {
                SetPhase(Game.Seconds+remainder);
                return (0,true,start);
            }
        }

        // A tripod: it stands where it stands for the whole take.
        void FilmLens()
        {
            if (film.Now is not { Placed: true } clip) return;
            if (framed!=clip)
            {
                framed=clip;
                Rig.EndFilm();
                Rig.Center(clip.At,fieldZoom:true);
            }
            if (!clip.Aloft) Rig.FilmShot(clip.Eye,clip.Aim);
        }
    }

    public sealed partial class FieldCamera
    {
        bool filming;

        // How far away the long side of a subject fills two thirds of a landscape picture.
        internal static float Framing(float length,float aspect) => length*.75f/(Open(NormalView)*Mathf.Clamp(aspect,1,16f/9));
        internal static float HalfWidth(float aspect) => Mathf.Atan(Open(NormalView)*aspect)*Mathf.Rad2Deg;

        // A 35 mm lens on the ground, with the ear beside it. The player's own view waits where it was.
        internal void FilmShot(Vector3 eye,Vector3 to)
        {
            filming=true;
            shake=0;
            tremor=default;
            var way=to-eye;
            var rotation=Quaternion.LookRotation(way);
            float open=Open(NormalView);
            Reach=way.magnitude;
            (ear,earSpan)=(eye,2*Reach*open);
            fieldShot=false;
            Lens.orthographic=false;
            Lens.fieldOfView=NormalView;
            Lens.clearFlags=CameraClearFlags.Skybox;
            Lens.orthographicSize=Reach*open;
            Lens.farClipPlane=Mathf.Max(Camp.Horizon,Reach+Horizon);
            Lens.transform.SetPositionAndRotation(eye,rotation);
            Landscape.Haze(Lens,rotation,Reach,2*Lens.orthographicSize);
            RenderSettings.fogColor=1.14f*Lens.backgroundColor;
            RenderSettings.fogStartDistance=Camp.Clear;
            RenderSettings.fogEndDistance=Camp.Hazy;
        }

        internal void EndFilm()
        {
            if (!filming) return;
            filming=false;
            EndCampShot();
        }
    }

    public sealed partial class FieldHud
    {
        const string FilmTitle="Watch the film", FilmStop="Back to the report";

        // The film comes before everything else the page offers. Each of its moments leads to that minute of the battle.
        void FilmOffer(Rect button)
        {
            var clips=play.CanWatch ? play.Film?.Clips : null;
            bool film=clips is { Count:>0 };
            var action=film ? Action.WatchFilm : play.CanWatch ? Action.WatchBattle : Action.Review;
            bool hot=MenuHit(button,action,action==Action.Review ? report.TurnId : 0);
            Plate(button,hot ? smokeHot : smoke,rimLit);
            Sign("play",new Vector2(button.x+button.height*.5f,button.center.y),Signs.Small,white);
            Text(film ? FilmTitle : play.CanWatch ? "Watch battle" : "Review battle",button.center.x+bodyTall*.6f,
                button.center.y,Letters.Body,white,Type.Heavy,Align.Center);
            if (!film) return;
            float step=button.width/clips.Count,y=button.y-bodyTall;
            Block(button.x+step/2,y,button.width-step,Hairline,fieldRule);
            for (int i=0;i<clips.Count;i++)
            {
                var clip=clips[i];
                var cell=new Rect(button.x+i*step,button.y-2*bodyTall,step,2*bodyTall);
                bool over=MenuHit(cell,Action.FilmClip,i,Join(Moment(clip.Tick)," · ",Join(clip.Line," · ",clip.Place)));
                Dot(cell.center,bodyTall*(over || clip.Turning ? .7f : .45f),over || clip.Turning ? white : paper);
            }
        }

        // Black with the hour and the place, then the battle itself with one line on what happens and who the men are.
        void FilmPage()
        {
            var film=play.Film;
            float cover=play.FilmCover,size=Tall(Letters.Title),line=Tall(Letters.Head);
            var clip=film.Now;
            if (clip!=null && cover<1)
            {
                float low=h-Edge-Tall(Letters.Body)*.5f;
                Dusk(0,h,SmallPage?640:760,230,.8f);
                if (clip.Men!=null) Text(clip.Men,Edge,low,Letters.Body,paper,max:w-3*Edge-StopWidth);
                var caption=new Rect(Edge,low-Tall(Letters.Body)-Gap-ControlHeight/2,Mathf.Min(Length(clip.Line,Letters.Head)+Gap,w-3*Edge-StopWidth),ControlHeight);
                bool hot=MenuHit(caption,Action.FilmClip,film.On,"Review this moment");
                Text(clip.Line,Edge,caption.center.y,Letters.Head,hot ? friendlyMark : white,max:caption.width);
                Text(clip.Place,Edge,caption.y-size*.5f,Letters.Title,white,Type.Heavy);
            }
            if (cover>0)
            {
                Paint(new Rect(0,0,w,h),Fade(new Color32(0,0,0,255),cover));
                string place=clip?.Place ?? (report==null ? null : Game.Relative(report.Winner)==1 ? "Victory" : "Defeat");
                Text(place,w*.5f,h*.5f,Letters.Title,Fade(white,cover),Type.Heavy,Align.Center);
                if (clip!=null) Text(Moment(clip.Tick),w*.5f,h*.5f-size*.5f-line,Letters.Head,Fade(muted,cover),align:Align.Center);
            }
            if (play.Menu==Panel.Loading) return;
            int goal=clip?.From ?? 0, tick=play.SeekTick;
            if (cover==1 && tick<goal)
            {
                int from=film.On==0 ? 0 : film.Clips[film.On-1].To;
                Block(Edge,h-Edge-Hairline,(w-3*Edge-StopWidth)*Mathf.InverseLerp(from,goal,tick),Hairline,muted);
            }
            Button(new Rect(w-Edge-StopWidth,h-Edge-PlayHeight,StopWidth,PlayHeight),FilmStop,Action.Back);
        }

        float StopWidth => Length(FilmStop,Letters.Body,Type.Heavy)+40;
    }
}
