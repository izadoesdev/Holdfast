using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // The way from one scene to the next. What the lens saw last stays on screen while the land comes in,
    // and the new scene opens out of that picture. The game never waits for the page.
    public sealed partial class FieldHud
    {
        const string TrainingLine="Follow the gold marks. You give every order.";
        const int PictureWidth=1920;

        // The picture behind the page, and how much of the page still lies over the scene that has opened.
        Texture picture;
        internal float veil;
        Panel scene;
        // The saved time this way took last, null while none is under way.
        internal string road;
        internal float setOut,usual;
        bool told,replayed;
        MatchRules? bound;
        string note,challenger,matchup;
        Rect cancelLoad;
        internal bool BackFromLoad(Vector2 pointer) => cancelLoad.Contains(ToHud(pointer));
        WrappedLine halves;

        // Without a battle the way leads to the title.
        internal void SetOut(MatchRules? battle,bool train,bool fresh)
        {
            told=replayed=false;
            veil=0;
            Show(fresh ? SavedPicture(play.SelectedDistrict,(battle ?? play.Setup).AlderFaction) : null);
            road=fresh ? "LoadStart" : battle.HasValue ? "LoadBattle" : "LoadTitle";
            usual=SavedOptions.Read(road,fresh ? 6000 : 2000)*.001f;
            setOut=Time.realtimeSinceStartup;
            bound=battle;
            cancelLoad=default;
            note=challenger=matchup=null;
            if (battle is not MatchRules rules) return;
            var land=play.SelectedLayout;
            if (train) { note=TrainingLine; return; }
            note=rules.Contest.FirstOrder(BriefingSide,land);
            matchup=rules.TeamCount==2 ? Join(rules.ArmyName(1)," vs ",rules.ArmyName(-1)) :
                soloFormats[rules.Pairs ? 3 : rules.TeamCount-2];
        }

        internal void TurnBack(bool last) => note=last ?
            "No battle could be opened. Quit the game and start it again." :
            "The battle could not be opened. Going to the main menu.";

        // Wait for the actual draw. A map or a country alone never determines the commander.
        internal void MeetCommander(Skirmish game)
        {
            if (bound==null || game.Rules.Contest.Sandbox) return;
            foreach (var army in game.Armies)
            {
                if (!game.Rules.Hostile(game.Viewer,army.Side) || game.NamedCommander(army).planner is not { } ai) continue;
                string habit=ai.Style switch
                {
                    Commander.Habit.Voss=>"Leads with armour.",
                    Commander.Habit.Haddad=>"Takes wide flanks.",
                    Commander.Habit.Nadir=>"Raids outposts.",
                    Commander.Habit.Vale=>"Favours the central crossing."
                };
                challenger=Commander.Shows(ai.Style,game.Rules.Mode) ? $"Facing {ai.Name}. {habit}" : $"Facing {ai.Name}.";
                break;
            }
        }

        // One look through the lens without anything drawn over it. A way that leads to the other land shows that one.
        internal void Keep(Camera lens,bool title)
        {
            if (lens.pixelWidth<2 || lens.pixelHeight<2) return;
            var look=new RenderTexture(new RenderTextureDescriptor(lens.pixelWidth,lens.pixelHeight,GraphicsFormat.R8G8B8A8_SRGB,24)) { name="Last look" };
            RenderPipeline.SubmitRenderRequest(lens,new UniversalRenderPipeline.SingleCameraRequest { destination=look });
            var here=Game.Map.Layout.Id;
            if (title && !play.View.CustomCamp && play.View.Camped is Faction army) Save(look,here,army);
            var next=(bound ?? play.Setup).AlderFaction;
            if (play.SelectedDistrict==here && (!title || play.View.Camped==next)) { Show(look); return; }
            Destroy(look);
            Show(SavedPicture(play.SelectedDistrict,next));
        }

        void Show(Texture next)
        {
            if (picture) Destroy(picture);
            picture=next;
            printMaterial.SetTexture("_Picture",next);
            SetVerticesDirty();
        }

        internal void Arrive()
        {
            if (road==null) return;
            if (told && !replayed) SavedOptions.Write(road,Mathf.RoundToInt((Time.realtimeSinceStartup-setOut)*1000));
            road=null;
            veil=1;
            scene=play.Menu;
        }

        // The page fades over the scene it led to. Another one that opens meanwhile has the screen to itself.
        internal bool Veiled => veil>0 && play.Menu==scene;

        // The first frames of a new scene are long. They must not swallow the fade.
        internal void Unveil()
        {
            if (veil<=0) return;
            veil=Veiled ? Mathf.Max(0,veil-Mathf.Min(Time.unscaledDeltaTime,1/30f)/.45f) : 0;
            if (veil==0) Show(null);
        }

        // The page goes in the size it had, whatever scale the scene behind it uses.
        void Veil()
        {
            if (!Veiled) return;
            MeasureScreen(drawnAt.size,null);
            opacity=Mathf.SmoothStep(0,1,veil);
            LoadingPage();
            opacity=1;
            MeasureScreen(drawnAt.size,drawnAt.scale);
        }

        // The name and the battle stand where they stand on the title. The buttons turn into the way, and back.
        void LoadingPage()
        {
            if (play.Filming) { FilmPage(); return; }
            if (picture) Backdrop();
            else PaintedLand();
            // A battle that already stands behind the menu opens at once, without a word.
            told|=play.Root==Panel.Loading;
            if (told) Way();
            Wordmark();
        }

        void Way()
        {
            string minute=play.ContinueProgress;
            replayed|=minute!=null;
            var land=play.SelectedLayout;
            float gap=Points(16,8),pad=Points(16,12);
            float width=Mathf.Min(w*.48f,Points(640,396));
            float height=Mathf.Min(h-2*Edge,width*.8f+Points(64,44));
            float left=Mathf.Min(Points(520,400),w-width-2*Edge-gap);
            if (bound is MatchRules battle)
                DeploymentMap(new Rect(w-Edge-width,h-Edge-height,width,height),land,battle,false);
            string status=minute ?? (bound==null ? "Loading" : play.Seeking ? "Loading replay" : "Loading battle");
            float line=Tall(Letters.Body)*1.35f;
            float high=2*pad+Tall(Letters.Head)+line*(bound.HasValue?5:3);
            var card=new Rect(Edge,h-Edge-high,left,high);
            Plate(card,smoke,rim);
            float x=card.x+pad,right=card.xMax-pad,room=right-x,y=card.y+pad;
            if (bound is MatchRules rules)
            {
                Text(Upper(rules.Contest.Title),x,y+line/2,Letters.Small,paper);
                if (!replayed && !play.Lan.Active && !play.OnCourse && !play.Seeking && note!=TrainingLine)
                    Text(startNames[(int)play.StartChoice],right,y+line/2,Letters.Small,paper,align:Align.Right);
                y+=line;
            }
            Text(land.Name,x,y+Tall(Letters.Head)/2,Letters.Head,white,Type.Heavy,max:room);
            y+=Tall(Letters.Head)+4;
            if (note!=null && !replayed)
            {
                var copy=halves.Fit(this,note,room,Letters.Body);
                Text(copy.first,x,y+line/2,Letters.Body,white,max:room);
                if (!string.IsNullOrEmpty(copy.second)) Text(copy.second,x,y+line*1.5f,Letters.Body,white,max:room);
            }
            if (challenger!=null && !replayed)
                Text(challenger,x,card.yMax-pad-line*1.5f,Letters.Small,friendlyMark,max:room);

            // Only a saved battle has an exact fraction. Keep the estimate below completion until arrival.
            float share=(Time.realtimeSinceStartup-setOut)/usual;
            if (share>.9f) share=1-.1f*Mathf.Exp((.9f-share)*10);
            if (minute!=null) share=Mathf.Lerp(share*.1f,.9f,play.ContinueFraction);
            float cy=card.yMax-pad-line*.5f;
            Sign("clock",new Vector2(x+Cell(Signs.Small)/2,cy),Signs.Small,paper);
            float start=x+Cell(Signs.Small)+Gap;
            Text(status,start,cy,Letters.Small,paper);
            if (matchup!=null && minute==null)
                Text(matchup,right,cy,Letters.Small,paper,align:Align.Right,max:right-start-Length(status,Letters.Small)-Gap);
            Block(x,card.yMax-6,room,3,fieldRule);
            Block(x,card.yMax-6,room*(road==null ? 1 : share),3,friendlyMark);
            if (minute==null) return;
            cancelLoad=new Rect(card.x,card.y-gap-Points(44,40),Points(220,178),Points(44,40));
            Plate(cancelLoad,smoke,rim);
            Text("Back to title   Esc",cancelLoad.center.x,cancelLoad.center.y,Letters.Body,white,align:Align.Center);
        }

        // A window of another shape shows the picture's middle.
        void Backdrop(Color32? tint=null)
        {
            float shape=picture.width*h/(picture.height*w);
            var seen=new Vector2(Mathf.Min(1,1/shape),Mathf.Min(1,shape));
            var from=(Vector2.one-seen)*.5f;
            Paint(new Rect(0,0,w,h),tint ?? white,new Rect((from.x-32)*sheetWidth,from.y*SheetHeight,seen.x*sheetWidth,seen.y*SheetHeight));
        }

        // Record the army actually in front of the lens. The next selection may already have changed.
        static string TitlePicture(District land,Faction army) => SavedOptions.File($"Title-{land}-{army}.jpg");
        static void Save(Texture look,District land,Faction army)
        {
            string path=TitlePicture(land,army);
            if (path==null) return;
            int width=Mathf.Min(PictureWidth,look.width),height=look.height*width/look.width;
            var small=RenderTexture.GetTemporary(new RenderTextureDescriptor(width,height,GraphicsFormat.R8G8B8A8_SRGB,0));
            Graphics.Blit(look,small);
            RenderTexture.active=null;
            AsyncGPUReadback.Request(small,0,read =>
            {
                if (read.hasError) return;
                var pixels=read.GetData<byte>().ToArray();
                Task.Run(() =>
                {
                    try
                    {
                        string written=path+".new";
                        File.WriteAllBytes(written,ImageConversion.EncodeArrayToJPG(pixels,GraphicsFormat.R8G8B8A8_SRGB,(uint)width,(uint)height,0,88));
                        File.Delete(path);
                        File.Move(written,path);
                    }
                    catch (System.Exception problem) { Debug.Log("Title picture not kept: "+problem.Message); }
                });
            });
            RenderTexture.ReleaseTemporary(small);
        }

        static Texture SavedPicture(District land,Faction army)
        {
            string path=TitlePicture(land,army);
            bool kept=path!=null && File.Exists(path);
            var saved=new Texture2D(2,2,TextureFormat.RGB24,false) { name="Last title",wrapMode=TextureWrapMode.Clamp };
            try { if (kept && saved.LoadImage(File.ReadAllBytes(path),true)) return saved; }
            catch (IOException) { }
            // A player can reach the next district before ever seeing its title.
            if (Resources.Load<TextAsset>(Vale.SurveyPath(land)+"Camp"+army) is { } still &&
                saved.LoadImage(still.bytes,true)) return saved;
            Destroy(saved);
            return null;
        }
    }
}
