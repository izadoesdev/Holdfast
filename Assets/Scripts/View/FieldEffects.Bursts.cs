using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Siltline
{
    // Clouds simulated once from the field camera's pitch (Tools/blast) and lit
    // by the Weather shader. One quad plays a whole burst.
    public sealed partial class FieldEffects
    {
        // The pictures of one cloud. Each covers as many metres as the cloud
        // needed at that moment, so the first needles get every pixel.
        [System.Serializable]
        internal sealed class Reel
        {
            public int columns;
            // Loop runs on without an end. Shade is false for a cloud that does not stand on the ground. The smaller a
            // cloud is, the more light comes through it, unless it is solid: soot is black at any size, and a puff was
            // simulated as small as it is.
            public bool loop, shade, solid;
            // Held is the part of each picture that shows anything until the next has taken over: from left to right
            // and from bottom to top. The rest is empty, and the graphics card need not look at it.
            public float[] times, spans, held;
            // The ball of fire in it is so many metres across, and has burnt out after so many seconds. A fire that
            // lasts has flames so many metres high instead (pack.py measures them).
            public float ball, burns, flame;
            // How much of its fire shines in each picture: the radius of a disc as big, and how high its middle is, in metres.
            public float[] shines;
            // From the second wane on dust mixes into the air around it. Its edges have blurred by soft metres after one
            // second and by twice that after four.
            public float soft, wane;
            internal int First;
            internal float Length => times[^1];
            // By then nothing is left of a cloud but specks (measured on the films of dust).
            internal float Dissolved => .94f*Length;
            // How high the cloud climbs, in metres.
            internal float Crown;

            internal Vector4 Held(int picture)
            {
                int at=4*picture;
                return new(held[at],held[at+1],held[at+2],held[at+3]);
            }

            // The shader folds dust finer than a film holds it, down to a sixtieth of its picture. This much of that has worn off.
            internal float Worn(float seconds,float span)
            {
                float blurred=soft*Mathf.Sqrt(Mathf.Max(0,seconds-wane));
                return blurred/(blurred+span/60);
            }

            internal Vector2 Shines(float seconds) => !At(seconds,out int n,out float blend) ? default :
                Vector2.Lerp(new(shines[2*n],shines[2*n+1]),new(shines[2*n+2],shines[2*n+3]),blend);

            // The last picture taken by this moment, and how far the next has come in.
            internal bool At(float seconds,out int picture,out float blend)
            {
                picture=0;
                blend=0;
                if (loop) seconds=Mathf.Repeat(seconds,Length);
                else if (seconds<0 || seconds>=Length) return false;
                int next=times.Length-1;
                while (next-picture>1)
                {
                    int middle=(picture+next)/2;
                    if (times[middle]<=seconds) picture=middle; else next=middle;
                }
                // Stay below one, since the shader reads the whole part as another number.
                blend=Mathf.Clamp((seconds-times[picture])/(times[next]-times[picture]),0,.999f);
                return true;
            }
        }

        // Shells, puffs and fuel have a second take each, so neither a volley, a row of bullets nor a column on
        // fire repeats itself. A puff is what a bullet knocks out of a wall or the ground. Fuel is a vehicle going up.
        // Skirt is dry dust under a gun's blast, Jet what leaves its barrel and Flash the same of a small one. Screen is a smoke grenade,
        // Wreck a fire that keeps burning and Flame the flames at its mouth from close by, Torch ammunition burning off
        // through a hatch, Tower a building coming down. Trail is what a motor leaves behind it,
        // Lift the smoke and dust where its exhaust strikes the ground, Wash one wave of the dust around a low rotor,
        // Strike a round that goes off on armour and Road what a track or a row of wheels tears loose. Bore is Jet again,
        // looked at along the barrel, and Ring the dust that a blast inside a hull sweeps out from under its edge.
        internal enum Film { ShellA, ShellB, PuffA, PuffB, FuelA, FuelB, Skirt, Jet, Flash, Screen, Wreck, Flame, Torch, Tower, Trail, Lift, Strike, Road, Bore, Ring }

#if SILTLINE_CHECKS && !UNITY_EDITOR
        // The check player hides the clouds behind vehicles and counts them, to learn what they cost.
        internal static bool RoadHidden;
        internal static int RoadClouds;
        internal static float RoadArea;

        internal static string CheckBurstSheets(HashSet<string> textures)
        {
            for (int i=0;i<reelSheets.Length;i++)
            {
                if (!gathered[i]) return "Missing burst array "+reelSheets[i];
                foreach (var film in reelNames)
                    if (textures.Contains(film+reelSheets[i])) return "Retained source sheet "+film+reelSheets[i];
            }
            return null;
        }
#endif

        const string ReelFolder="Field/Bursts/";
        static readonly string[] reelNames=System.Enum.GetNames(typeof(Film));
        static readonly string[] reelSheets={ "Light","Body","Drift" };
        readonly Reel[] reels=new Reel[reelNames.Length];

        int moments;
        void LoadReels()
        {
            for (int i=0;i<reels.Length;i++)
            {
                var reel=JsonUtility.FromJson<Reel>(Resources.Load<TextAsset>(ReelFolder+reelNames[i]).text);
                reel.First=moments;
                for (int n=0;4*n<reel.held.Length;n++) reel.Crown=Mathf.Max(reel.Crown,(reel.held[4*n+3]-Foot)*reel.spans[n]/FilmRise);
                moments+=reel.times.Length;
                reels[i]=reel;
            }
        }

        // Gather the sheets of every reel into three arrays, so one material draws
        // them all in depth order with the rest of the smoke. They show the same in every
        // battle and stay for the next, until another texture setting asks for others.
        static readonly Texture[] gathered=new Texture[reelSheets.Length];
        static int gatheredAt=-1;
        internal IEnumerable<object> LoadSheets()
        {
            int limit=QualitySettings.globalTextureMipmapLimit;
            for (int i=0;i<gathered.Length;i++)
            {
                if (gatheredAt!=limit) { Object.Destroy(gathered[i]); gathered[i]=null; }
                if (!gathered[i]) foreach (var step in Gather(i)) yield return step;
                foreach (var paint in fullSize) paint.SetTexture("_Burst"+reelSheets[i],gathered[i]);
                large.Paint.SetTexture("_Burst"+reelSheets[i],gathered[i]);
                shading.Paint.SetTexture("_Burst"+reelSheets[i],gathered[i]);
            }
            gatheredAt=limit;
        }

        // A single upload texture serves all the light sheets. Only the three arrays live past Gather.
        internal sealed class LightSheets : System.IDisposable
        {
            readonly TextAsset[] packed=Resources.LoadAll<TextAsset>(ReelFolder+"Lights");
            Texture2D sheet;
            byte[] texels=System.Array.Empty<byte>();

            internal Texture2D Read(string name)
            {
                var (sheet,unpack)=Open(name);
                unpack();
                Fill();
                return sheet;
            }

            // Unpacking is slow and asks nothing of Unity, so it can go on beside the drawing thread.
            internal (Texture2D sheet,System.Func<bool> unpack) Open(string name)
            {
                var data=System.Array.Find(packed,item=>item && item.name==name);
                if (!data) throw new InvalidDataException("Missing light sheet: "+name);
                var input=new BinaryReader(new MemoryStream(data.bytes,false));
                Resources.UnloadAsset(data);
                int width=input.ReadInt32(), height=input.ReadInt32();
                var format=(GraphicsFormat)input.ReadInt32();
                int mips=input.ReadInt32();
                if (!sheet)
                    sheet=new Texture2D(width,height,format,mips,mips>1 ? TextureCreationFlags.MipChain : TextureCreationFlags.None)
                        { wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear, anisoLevel=1, ignoreMipmapLimit=true };
                else if ((width!=sheet.width || height!=sheet.height) && !sheet.Reinitialize(width,height,format,mips>1))
                    throw new InvalidDataException("Cannot resize light sheet: "+name);
                if (format!=sheet.graphicsFormat || mips!=sheet.mipmapCount)
                    throw new InvalidDataException("Incompatible light sheet: "+name);
                int size=sheet.GetRawTextureData<byte>().Length;
                if (texels.Length<size) texels=new byte[size];
                return (sheet,() => Unpack(name,input.BaseStream,new(texels,0,size)));
            }

            internal void Fill()
            {
                var raw=sheet.GetRawTextureData<byte>().AsSpan();
                new System.ReadOnlySpan<byte>(texels,0,raw.Length).CopyTo(raw);
                sheet.Apply(false);
            }

            static bool Unpack(string name,Stream packed,System.Span<byte> remaining)
            {
                using var zip=new DeflateStream(packed,CompressionMode.Decompress);
                while (!remaining.IsEmpty)
                {
                    // Mono can rent a scratch buffer as large as the span it is given.
                    int n=zip.Read(remaining.Slice(0,System.Math.Min(65536,remaining.Length)));
                    if (n==0) throw new EndOfStreamException(name);
                    remaining=remaining.Slice(n);
                }
                return zip.ReadByte()==-1 ? true : throw new InvalidDataException("Oversized light sheet: "+name);
            }

            public void Dispose()
            {
                foreach (var item in packed) if (item) Resources.UnloadAsset(item);
                if (Application.isPlaying) Object.Destroy(sheet); else Object.DestroyImmediate(sheet);
            }
        }

        IEnumerable<object> Gather(int slot)
        {
            string kind=reelSheets[slot];
            // The web cannot copy compressed blocks. Draw them there instead. Its sheets are half the size.
            bool blocks=SystemInfo.copyTextureSupport!=CopyTextureSupport.None;
            int skip=Mathf.Clamp(QualitySettings.globalTextureMipmapLimit,0,2), size=0, mips=0;
            using var lights=kind=="Light" ? new LightSheets() : null;
            Texture all=null;
            for (int i=0;i<reels.Length;i++)
            {
                var reel=reels[i];
                string name=reelNames[i]+kind;
                Texture2D sheet;
                if (lights==null) sheet=Resources.Load<Texture2D>(ReelFolder+name);
                else
                {
                    var (open,unpack)=lights.Open(name);
                    sheet=open;
                    var unpacking=FieldGame.Beside(unpack);
                    while (!unpacking.IsCompleted) yield return null;
                    unpacking.GetAwaiter().GetResult();
                    lights.Fill();
                }
                int cell=sheet.width/reel.columns, rows=sheet.height/cell;
                if (all==null)
                {
                    // Lower texture settings read a smaller copy. A sheet that has none is taken whole.
                    if (sheet.mipmapCount==1) skip=0;
                    size=cell>>skip;
                    // The smallest copy is one compressed block across.
                    mips=sheet.mipmapCount==1 ? 1 : (int)Mathf.Log(size,2)-1;
                    all=blocks ? new Texture2DArray(size,size,moments,sheet.graphicsFormat,
                            mips>1 ? TextureCreationFlags.MipChain : TextureCreationFlags.None,mips) :
                        new RenderTexture(size,size,GraphicsFormat.R8G8B8A8_UNorm,GraphicsFormat.None,mips)
                            { dimension=TextureDimension.Tex2DArray, volumeDepth=moments, useMipMap=mips>1, autoGenerateMips=false };
                    gathered[slot]=all;
                    all.name="Burst "+kind;
                    all.wrapMode=TextureWrapMode.Clamp;
                    // Free the empty copy in main memory before the graphics card fills its own.
                    if (all is Texture2DArray array) array.Apply(false,true);
                }
                for (int n=0;n<reel.times.Length;n++)
                {
                    int x=n%reel.columns, y=rows-1-n/reel.columns;
                    if (!blocks)
                        Graphics.Blit(sheet,(RenderTexture)all,new Vector2(1f/reel.columns,1f/rows),
                            new Vector2((float)x/reel.columns,(float)y/rows),0,reel.First+n);
                    else
                        for (int m=0;m<mips;m++)
                        {
                            int s=size>>m;
                            Graphics.CopyTexture(sheet,0,m+skip,x*s,y*s,s,s,all,reel.First+n,m,0,0);
                        }
                }
                if (lights==null) Resources.UnloadAsset(sheet);
                yield return null;
            }
            if (!blocks && mips>1) ((RenderTexture)all).GenerateMips();
        }

        // The hit stands this far up every picture. Weather.shader holds the same share.
        const float Foot=.27f;
        // The films were taken from 38 degrees above, so a metre of height is this long in them, and the top of a
        // picture this share of its width above the hit.
        const float FilmRise=.788f, Tall=(1-Foot)/FilmRise;

        // Three bytes in one number. The vertex shader takes them apart before they blend.
        internal static float Packed(Color c) =>
            Mathf.Round(Mathf.Clamp01(c.r)*255)*65536+Mathf.Round(Mathf.Clamp01(c.g)*255)*256+Mathf.Round(Mathf.Clamp01(c.b)*255);

        static Color Unpacked(float packed)
        {
            int c=(int)packed;
            return new Color(c>>16,c>>8&255,c&255)*(1f/255);
        }

        static float Shaded(float packed,float light) => light>=1 ? packed : Packed(Unpacked(packed)*light);

        // Dust and smoke that have mixed.
        static Color Mixed(Color a,Color b,float share) =>
            Dust(Color.Lerp(Unpacked(a.r),Unpacked(b.r),share),Color.Lerp(Unpacked(a.g),Unpacked(b.g),share));

        // A picture turns in this many steps. Whole turns do not show. The first tells the shader that no
        // ground lies under the cloud, because it leaves a wall, a barrel or an upstairs window. The second
        // tells it that the cloud is a length of rope, and the third that it is a ball of smoke and not dust.
        const int Aloft=256, Smoke=3*Aloft;

        // Which picture, and how far it leans over on the screen.
        int Turned(int slice,Vector3 rise)
        {
            float turn=Mathf.Atan2(Vector3.Dot(rise,smokeRight),Vector3.Dot(rise,smokeUp))/(2*Mathf.PI);
            return slice+1024*(Aloft+(Mathf.RoundToInt(turn*Aloft)&(Aloft-1)));
        }

        // Moment is how far into the film, in its own seconds. Lean is how far the wind has carried the top of its last
        // picture past the foot. Along is which way the cloud
        // leaves a wall or a barrel, where it does not rise from the ground. Thickness is how much
        // dust there is to look through, against what the cloud was simulated with. A column that nothing has
        // fed for the seconds of torn is gone that far up. Behind sorts it that many metres further back. Nearer
        // brings it that many towards the lens, to the skin of the hull it comes out of. Bent is how far the wind has
        // bent the crown over besides.
        void Play(Film film,Vector3 foot,float size,float moment,bool mirrored,Color dust,Vector3 lean,
            float thickness=1,float fire=1,Vector3 along=default,float torn=0,float behind=0,float nearer=0,Vector3 bent=default,bool shade=false)
        {
            var reel=reels[(int)film];
            if (film==Film.Jet && along!=default && smokeEye is Vector3 lens)
            {
                // A lens on the ground gets behind barrels and in front of them, and from there their fire is round. The smoke
                // passes from one picture to the other, but fire this bright would show through in both.
                float end=Mathf.SmoothStep(0,1,(Mathf.Abs(Vector3.Dot(along,(foot-lens).normalized))-.78f)/.1f);
                bool round=end>.5f;
                Play(Film.Bore,foot+along*(.28f*reel.spans[^1]*size),size,moment,mirrored,dust,lean,
                    thickness*end,round ? fire : 0);
                thickness*=1-end;
                if (round) fire=0;
            }
            if (!reel.solid) thickness*=Mathf.Min(1,2*size);
            if (thickness<HalfAlphaStep || !reel.At(moment,out int n,out float blend)) return;
            float wide=reel.spans[n]*size, next=reel.spans[n+1]*size;
            if (!smokeView.Contains(foot+smokeUp*(.23f*wide),.8f*Mathf.Max(wide,next)+lean.magnitude+bent.magnitude)) return;
#if SILTLINE_CHECKS && !UNITY_EDITOR
            if (film==Film.Road)
            {
                if (RoadHidden) return;
                RoadClouds++;
                var seen=reel.Held(n);
                RoadArea+=wide*wide*(seen.y-seen.x)*(seen.w-seen.z);
            }
#endif
            // Two and more would be heat (Low below), and dust that thins out would flicker. Nor could so much hide any more.
            thickness=Mathf.Min(thickness,1.99f);
            float ratio=Mathf.Round(wide/next*4096);
            int slice=reel.First+n+1;
            Vector3 rise=smokeUp, across=smokeRight, forward=smokeForward;
            // Turn each sheet about its own foot. A side cloud looks back at the lens too.
            if (smokeEye is Vector3 eye && (foot-eye).Ground().sqrMagnitude>.001f)
            {
                forward=(foot-eye).normalized;
                across=Vector3.Cross(Vector3.up,forward).normalized;
                rise=Vector3.Cross(forward,across);
            }
            // A cloud that stands on the ground hides what stands in its near half. A skirt and a rotor's ring lie flat,
            // so whatever rises in their middle hides them. A ring leaves the hull that burns in it, so it lies behind that fire.
            // By how wide it is at this moment, not by its last picture, or two clouds would change places for an instant.
            float front=0;
            if (film==Film.Jet && along!=default && smokeEye!=null)
            {
                // Down there it runs along its axis from the muzzle, as things in space do. Its far end is round, and that
                // shows the more the straighter it points at the lens or away.
                float ahead=Vector3.Dot(along,forward);
                var aside=along-forward*ahead;
                aside=aside.sqrMagnitude>.0001f ? aside.normalized : rise;
                across=Vector3.Cross(aside,forward);
                slice=Turned(slice,aside);
                rise=along+aside*(.4f*Mathf.Abs(ahead));
            }
            else if (along!=default)
            {
                // It shortens as it points towards the lens, down to the round end it shows there.
                along-=forward*Vector3.Dot(along,forward);
                float length=along.magnitude;
                rise=(along+rise*(.3f*(1-length))).normalized;
                across=Vector3.Cross(rise,forward);
                slice=Turned(slice,rise);
                rise*=Mathf.Max(.5f,length);
            }
            else
            {
                float ground=map.ViewedFloor(foot.Ground());
                if (film==Film.Ring) front=-.5f*Mathf.Lerp(wide,next,blend);
                else if (film is not (Film.Skirt or Film.Road or Film.Bore)) front=.3f*Mathf.Lerp(wide,next,blend);
                if (reel.shade || shade) Shade(foot,Mathf.Min(foot.y,ground),wide,reel.Held(n),new Color(blend,slice,ratio/4096,Mathf.Min(1,thickness/(1+torn))),forward);
                if (film==Film.Bore || foot.y-ground>.1f*wide) slice+=1024*Aloft;
                else if (film==Film.Screen) slice+=1024*Smoke;
            }
            QueueBillow(new Billow { Center=foot-forward*nearer, Front=front-behind, Across=across*wide, Rise=rise*wide+lean*(reel.spans[n]/(reel.spans[^1]*(1-Foot))),
                Bent=bent, Held=reel.Held(n),
                Torn=torn>0 ? Foot-Frayed+.22f*torn : 0,
                Low=new Color(dust.r,dust.g,wide,thickness+2*Mathf.Round(16*fire)+128*Mathf.Round(15*reel.Worn(moment,reel.spans[n]))),
                Picture=mirrored ? -slice : slice, Phase=-(16+ratio+blend) });
        }

        // A burst is over in seconds. Gravity sets its pace, so a cloud twice as tall takes 1.4 times as long, unless
        // the moment of the film is given. It goes with the wind, slowest at its foot: the straight line
        // that fits the wind best over so many metres starts with what blows at a twelfth of them.
        void PlayOnce(Film film,Vector3 foot,float size,float seconds,bool mirrored,Color dust,
            float thickness=1,float fire=1,Vector3 along=default,float nearer=0,float? moment=null,float aloft=0,float behind=0)
        {
            var reel=reels[(int)film];
            float high=reel.Crown*size;
            var low=WindAt(aloft+high/12);
            // The wind bends it over only while it still rolls. Dust that hangs rolls ever slower, and its film with it.
            float rolled=moment.HasValue ? Mathf.Min(seconds,moment.Value*Mathf.Sqrt(size)) : seconds;
            Play(film,foot+low*(seconds*seconds/(1+seconds)),size,moment ?? seconds/Mathf.Sqrt(size),mirrored,dust,
                (WindAt(aloft+high)-low)*(rolled*Tall*reel.spans[^1]/reel.Crown),thickness,fire,along,behind:behind,nearer:nearer);
        }

        // The simulated fuel leaves its opening this high above the ground.
        const float FuelMouth=3.2f;

        // The fuel that bursts out of an opening burns in a fire so many metres across for so many seconds (Laws.Fireball).
        // It never comes out as one ball. It tears loose in several gushes, each with a share of the fuel, a way of its own and
        // a moment of its own: a jet of flame, and the soot that rolls out of it and closes over it as soon as it has burnt.
        // Two on top of its heat tell the shader that its skin is cooler than the rest.
        const int Gushes=4;
        void Fireball(Vector3 mouth,float metres,float seconds,float age,float seed,Color smoke,float nearer)
        {
            for (int i=0;i<Gushes;i++)
            {
                var (film,size,moment,left,way,late)=Gush(metres,seconds,age,seed,i);
                if (age<=late) continue;
                bool flip=(i&1)==0==seed>.5f;
                float since=age-late, rolls=Mathf.SmoothStep(0,1,(since/seconds-.12f)/.3f);
                // At first there is nothing but the jet. The ball it feeds shows as that spreads. A gush to the side loses its
                // push as it burns, and its heat then carries it straight up.
                var climbs=Vector3.Slerp(way,Vector3.up,Mathf.SmoothStep(0,1,since/seconds-.25f));
                if (rolls>0) PlayOnce(film,mouth-climbs*(FuelMouth*size),size,since,flip,smoke,rolls,2+left,climbs,nearer,moment);
                Flare(mouth,JetWide*size*reels[(int)film].ball,1.6f*since,flip,Wind*(.4f*since),way);
            }
            FuelLight(mouth,metres,seconds,age,seed);
        }

        // A jet of flame is this share of the fire that its fuel makes, in its film's own size. By eye.
        const float JetWide=.13f;

        // By eye: the first gush takes most of it and goes up, and the others go off to the sides within a fifth of a second.
        (Film film,float size,float moment,float left,Vector3 way,float late) Gush(float metres,float seconds,float age,float seed,int i)
        {
            float share=i==0 ? .5f : .28f-.06f*i+.12f*Variation(seed,i+31), late=i==0 ? 0 : .04f+.09f*i*Variation(seed,i+35);
            float bearing=2.4f*i+9*seed, steep=i==0 ? 1.15f+.4f*Variation(seed,30) : .35f+.6f*Variation(seed,i+39);
            var way=new Vector3(Mathf.Cos(bearing)*Mathf.Cos(steep),Mathf.Sin(steep),Mathf.Sin(bearing)*Mathf.Cos(steep));
            // So much of the fuel makes a fire as wide, and as long, as the law gives it.
            float wide=BattleMath.Pow(share,.325f), lasts=BattleMath.Pow(share,.26f)*seconds;
            var film=((int)(4*seed)+i)%2==0 ? Film.FuelA : Film.FuelB;
            var reel=reels[(int)film];
            float size=metres*wide/reel.ball, rises=1/Mathf.Sqrt(size), since=Mathf.Max(0,age-late);
            float moment=since<lasts ? reel.burns*since/lasts : reel.burns+(since-lasts)*rises;
            return (film,size,moment,1-Mathf.SmoothStep(0,1,(since/lasts-.6f)/.6f),way,late);
        }

        // It lights the street by as much of the picture as shines, from the middle of that. The first instant is the brightest.
        void FuelLight(Vector3 mouth,float metres,float seconds,float age,float seed)
        {
            float area=0;
            var middle=Vector3.zero;
            for (int i=0;i<Gushes;i++)
            {
                var (film,size,moment,left,way,late)=Gush(metres,seconds,age,seed,i);
                if (age<=late) continue;
                var shine=size*reels[(int)film].Shines(moment);
                float shows=left*shine.x*shine.x;
                area+=shows;
                middle+=shows*(shine.y-FuelMouth*size)*way;
            }
            if (area>0) Flame(mouth+middle/area,Mathf.Sqrt(area),1+3*Mathf.Exp(-16*age));
        }

        // The rope is this many metres round. Its picture holds it cut in four, one length above the other, and
        // each runs on a little way past both cuts.
        const float RopeLength=7, RopeOverlap=1/16f;
        // A motor's smoke widens up to 2.3 times and no longer. Its film lies as much longer along the way, so its puffs are
        // streaks at first, as the exhaust drew them out, and round when they are old. As long as wide they would end as teeth.
        const float Drawn=2.25f;
        const int RopeLengths=4;

        // The smoke behind something that flies, from where it was to where it is, laid when each end was so many
        // seconds younger. Way is how far it had come. It draws one piece of rope between any two cuts, and since the
        // smoke further back is older, one for every moment of the film. It forms a little way behind what gives it off.
        // Before is the flight of the piece it follows. It begins on the edge where that one ended and turns into its own way
        // along its length. Each square to its own way, they would gape on the outside of a bend and lie double on the inside.
        void Rope(Vector3 tail,Vector3 head,float old,float young,float way,float run,float size,int coil,Color smoke,bool motor=false,Vector3 before=default)
        {
            var flight=head-tail;
            Vector3 rise=Vector3.Cross(smokeForward,flight).normalized, first=Vector3.Cross(smokeForward,before).normalized;
            if (Vector3.Dot(first,rise)<=0) first=rise;
            var reel=reels[(int)Film.Trail];
            // Wind moves the ends, but the next cut still starts at way + run on the original flight.
            float extent=motor ? size*Mathf.Sqrt(2+reel.Length) : size;
            if (run<.01f || rise==Vector3.zero || !smokeView.CoversTrail(tail,head,extent)) return;
            float pace=1/(motor ? TrailTime(size) : Mathf.Sqrt(size)), aging=Mathf.Max(1e-5f,(old-young)*pace), loop=RopeLength*size, length=motor ? Drawn*loop : loop;
            old*=pace;
            float at=Mathf.Max(0,(old-reel.Length)/aging);
            if (at>=1 || !reel.At(Mathf.Min(old,reel.Length-.001f),out int n,out _)) return;
            float cut=(way+at*run)/length;
            for (int piece=Mathf.FloorToInt(cut);at<1 && n>=0;)
            {
                float joint=((piece+1)*length-way)/run, moment=(old-reel.times[n])/aging, next=Mathf.Min(1,Mathf.Min(joint,moment));
                float wide=reel.spans[n]*size, end=(way+next*run)/length, sheet=(piece+coil)%RopeLengths;
                if (next>at) QueueBillow(new Billow { Center=tail+flight*at, Rise=flight*(next-at), Across=Side(at), Bent=Side(next),
                    Front=-.5f*(next-at)*Vector3.Dot(flight,smokeForward), Low=Laid(cut,at), High=Laid(end,next),
                    Picture=Turned(reel.First+n+1+1024*Aloft,rise), Phase=Blend(at),
                    Rope=new Vector4(Along(cut-piece),Along(end-piece),sheet/RopeLengths,Blend(next)) });
                if (joint<=next) piece++;
                if (moment<=next) n--;
                at=next;
                cut=end;

                Vector3 Side(float share) => Vector3.Lerp(first,rise,share)/(2*RopeLengths);
                Color Laid(float mark,float share)
                {
                    float age=old-share*aging, distance=mark*length;
                    float density=smoke.a*Mathf.Clamp01(distance/(1.5f*size))*Mathf.Clamp01(.15f+age*12);
                    if (!motor) return new(smoke.r,smoke.g,wide,density);
                    // Entrainment widens the wake. Gaps open in the same parcels as they drift.
                    float gust=Landscape.Gust(coil,distance,0);
                    float launch=Mathf.Clamp01(1-distance/(RopeLengths*loop));
                    float torn=Mathf.SmoothStep(0,1,gust+age/reel.Length-.5f*(1+launch));
                    float spread=Mathf.Sqrt(1+age+launch)*(1-.4f*torn);
                    return new(smoke.r,smoke.g,wide*spread,density*(1-torn)*(.75f+.25f*launch));
                }
                float Blend(float share) => -(16+4096+Mathf.Clamp((old-share*aging-reel.times[n])/(reel.times[n+1]-reel.times[n]),0,.999f));
                static float Along(float share) => Mathf.Lerp(RopeOverlap,1-RopeOverlap,share);
            }
        }

        // Smoke that was let go in the air there so many seconds ago. It lags behind the wind for a second.
        Vector3 Drifted(Vector3 at,float age,float? born=null) =>
            at+WindAt(at.y-map.Natural(at.Ground()))*(age*age/(1+age)*(born.HasValue ? Gusts(born.Value,at) : 1));

        void DrawTrail(in Mote m,float age)
        {
            float young=Mathf.Max(0,age-m.Land);
            var flown=m.Velocity*Mathf.Min(1,age/m.Land);
            float run=flown.magnitude, born=m.Born*Skirmish.Step;
            var tail=Drifted(m.At,age,born);
            var before=m.Onward==Vector3.zero ? default : tail-Drifted(m.At-m.Onward,age+Skirmish.Step,born-Skirmish.Step);
            Waft(tail,Drifted(m.At+flown,young,born+m.Land),before,age,young,m.Trail,run,m.Size,m.Turn,m.Tint);
        }

        void Waft(Vector3 tail,Vector3 head,Vector3 before,float age,float young,float way,float run,float size,int coil,Color smoke)
        {
            Rope(tail,head,age,young,way,run,size,coil,smoke,true,before);
            // Its shadow runs along the ground beside it, a rope with no colour. It lies on whatever the sun meets first: a deck,
            // or the land and water beside and under it. What crosses the edge of a deck is cut there, and each part lies on its own
            // level. So the next piece goes on where this one stops.
            const int looks=4, halves=6;
            var ray=Landscape.LightRay;
            if (ray.y>-.12f) return;
            float from=0;
            var deck=Deck(tail);
            for (int i=1;i<=looks && map.Bridges.Count>0;i++)
            {
                float here=(i-1f)/looks, there=(float)i/looks;
                var next=Deck(Vector3.Lerp(tail,head,there));
                if (next==deck) continue;
                for (int half=0;half<halves;half++)
                {
                    float middle=.5f*(here+there);
                    if (Deck(Vector3.Lerp(tail,head,middle))==deck) here=middle; else there=middle;
                }
                Lay(from,there);
                (from,deck)=(there,next);
            }
            Lay(from,1);

            void Lay(float a,float b)
            {
                Vector3 first=Vector3.Lerp(tail,head,a), last=Vector3.Lerp(tail,head,b), start=Fallen(first);
                float dark=.4f*smokeFade*Landscape.DaylightFactor*(1-(first.y-start.y)/40);
                if (dark<=0) return;
                var clear=-smokeForward*.6f; // or it would sink into the ground
                Rope(start+clear,Fallen(last)+clear,Mathf.Lerp(age,young,a),Mathf.Lerp(age,young,b),way+a*run,(b-a)*run,size,coil,new(0,0,0,smoke.a*dark),true,
                    a>0 || before==default ? default : start-Fallen(tail-before));
            }

            BridgeSpan Deck(Vector3 at)
            {
                foreach (var span in map.Bridges)
                    if (span.Open && OnDeck(span,at) is var spot && spot.y<at.y && span.Contains(spot.Ground(),span.HalfWidth)) return span;
                return null;
            }

            // Where its light would meet the deck, however far that went on.
            Vector3 OnDeck(BridgeSpan span,Vector3 at) =>
                at+ray*((span.Height(at.Ground())-at.y)/(ray.y-span.Height(ray.Ground())+span.Height(Vector2.zero)));

            Vector3 Fallen(Vector3 at)
            {
                if (deck!=null) return OnDeck(deck,at);
                var spot=at.Ground();
                for (int i=0;i<2;i++) spot=(at+ray*((at.y-map.SurfaceAt(spot))/-ray.y)).Ground();
                return at+ray*((at.y-map.SurfaceAt(spot))/-ray.y);
            }
        }

        // The last end of a segment finishes forming after duration seconds. Its smoke lives from then.
        static float TrailTime(float size) => Mathf.Sqrt(1+size);
        float TrailLife(float size) => reels[(int)Film.Trail].Length*TrailTime(size);

        void Trail(Vector3 tail,Vector3 head,float born,float way,float size,int coil,Color smoke,float duration=Skirmish.Step)
        {
            float life=duration+TrailLife(size);
            Debug.Assert(duration>0 && duration<=Skirmish.Step);
            var before=Vector3.zero;
            for (int i=moteCount-1;i>=0;i--)
            {
                ref readonly var last=ref motes[i];
                if (last.Kind!=Kind.Trail || last.Turn!=(byte)(coil&255) || (last.At+last.Velocity-tail).sqrMagnitude>1e-4f) continue;
                before=last.Velocity;
                break;
            }
            ref var m=ref Add(Kind.Trail,tail,head-tail,born,life,size,smoke);
            m.Trail=way;
            m.Onward=before;
            m.Land=duration;
            m.Turn=(byte)(coil&255);
        }

        // Smoke that nothing feeds any more thins over this much of its picture, from below.
        const float Frayed=.3f;

        void DrawRope(in Billow b)
        {
            Vector3 tail=b.Center, head=tail+b.Rise;
            var start=b.Across*b.Low.b;
            var end=b.Bent*b.High.b;
            float low=b.Rope.z, high=low+1f/RopeLengths;
            Point(tail-start,b.Low,b.Rope.x,low,b.Picture,b.Phase);
            Point(tail+start,b.Low,b.Rope.x,high,b.Picture,b.Phase);
            Point(head+end,b.High,b.Rope.y,high,b.Picture,b.Rope.w);
            Point(head-end,b.High,b.Rope.y,low,b.Picture,b.Rope.w);
        }

        void DrawPicture(in Billow b)
        {
            float low=b.Held.z, high=b.Held.w;
            if (b.Torn>low)
            {
                // The heat of a fire comes in whole steps of two on top of the thickness.
                var gone=b.Low;
                gone.a=2*Mathf.Floor(.5f*gone.a);
                Strip(b,b.Torn,b.Torn+Frayed,gone,b.Low);
                low=b.Torn+Frayed;
            }
            if (low<high) Strip(b,low,high,b.Low,b.Low);
        }

        void Strip(in Billow b,float low,float high,Color below,Color above)
        {
            float left=b.Held.x, right=b.Held.y;
            var across=b.Picture<0 ? -b.Across : b.Across;
            // What the wind has bent takes several pieces, each further over than the one below it.
            int pieces=b.Bent==Vector3.zero ? 1 : Mathf.CeilToInt(10*(high-low));
            var foot=At(b,low);
            for (int i=1;i<=pieces;i++)
            {
                float next=Mathf.Lerp(low,high,1f/(pieces-i+1));
                var fade=Color.Lerp(below,above,1f/(pieces-i+1));
                var top=At(b,next);
                Point(foot+across*left,below,left,low,b.Picture,b.Phase);
                Point(top+across*left,fade,left,next,b.Picture,b.Phase);
                Point(top+across*right,fade,right,next,b.Picture,b.Phase);
                Point(foot+across*right,below,right,low,b.Picture,b.Phase);
                (foot,low,below)=(top,next,fade);
            }

            // Smoke drifts as the power 1.5 of its height (Laws.SmokeDrift).
            static Vector3 At(in Billow b,float high)
            {
                float up=Mathf.Max(0,high-Foot)/(1-Foot);
                return b.Center+b.Rise*(high-Foot)+b.Bent*(up*Mathf.Sqrt(up))-.5f*(b.Picture<0 ? -b.Across : b.Across);
            }
        }

        // The cloud throws its own outline along the sun, over ground, roofs and vehicles alike. The quad bounds the shaft
        // from the part of the picture that holds anything to the street, and the shader finds what stands in it. By night
        // it would show nothing, and it covers many times the ground that the cloud does.
        const float Shades=.62f;
        void Shade(Vector3 foot,float ground,float wide,Vector4 held,Color moment,Vector3 forward)
        {
            var ray=Landscape.LightRay;
            moment.a*=Shades*Landscape.DaylightFactor*smokeFade;
            if (moment.a<HalfAlphaStep || ray.y>-.12f) return;
            // The picture as the sun sees it (PlumeShade), and the two ways across the screen: beside the shaft and along it.
            Vector3 across=Vector3.Cross(Vector3.up,-ray).normalized, rise=Vector3.Cross(-ray,across);
            var edge=Vector3.Cross(ray,forward);
            edge=edge.sqrMagnitude>.0001f ? edge.normalized : smokeRight;
            var down=Vector3.Cross(forward,edge);
            // The shader starts the shadow this share of the picture on the sunny side of its foot. It reads a small copy of
            // the picture, which spreads its edge by the next share.
            const float sunny=.06f, blurred=.016f;
            // The land falls away behind some clouds, and a trench lies deeper still.
            for (int i=0;i<4;i++)
            {
                var corner=foot+Corner(i);
                ground=Mathf.Min(ground,map.Bed((corner+ray*(Mathf.Max(0,corner.y-ground)/-ray.y)).Ground()));
            }
            ground-=Battlefield.TrenchFloor;
            float away=smokeEye is Vector3 eye ? Vector3.Distance(eye,foot) : 0, left=0, right=0, top=0, low=0;
            for (int i=0;i<4;i++)
            {
                var corner=Corner(i);
                Reach(corner-ray*(sunny*wide));
                Reach(corner+ray*(Mathf.Max(0,foot.y+corner.y-ground)/-ray.y));
            }
            var source=new Vector4(foot.x,foot.y,-wide,foot.z);
            shades.Add(new(foot+edge*left+down*top,moment,source));
            shades.Add(new(foot+edge*right+down*top,moment,source));
            shades.Add(new(foot+edge*right+down*low,moment,source));
            shades.Add(new(foot+edge*left+down*low,moment,source));

            Vector3 Corner(int i) => wide*(across*((i&1)==0 ? held.x-blurred-.5f : held.y+blurred-.5f)+
                rise*((i&2)==0 ? held.z-blurred-Foot : held.w+blurred-Foot));

            void Reach(Vector3 at)
            {
                // What comes towards a lens on the ground looks bigger.
                if (away>0) at*=away/Mathf.Max(.05f*away,away+Vector3.Dot(at,forward));
                float side=Vector3.Dot(at,edge), way=Vector3.Dot(at,down);
                left=Mathf.Min(left,side);
                right=Mathf.Max(right,side);
                top=Mathf.Min(top,way);
                low=Mathf.Max(low,way);
            }
        }

        // The shadow of a puff that has no picture of its own: that of a round one as wide, about the same middle.
        // It stands for Shared of them so far apart: a little wider, and as dark as together they would be.
        void Shade(Vector3 middle,float radius,float share,float apart)
        {
            float single=radius;
            radius+=.25f*(Shared-1)*apart;
            share=Mathf.Min(Shared*share*single*single/(radius*radius),(1-Mathf.Pow(1-Shades*share,Shared))/Shades);
            var reel=reels[(int)Film.PuffA];
            int n=reel.spans.Length-2;
            var held=reel.Held(n);
            float wide=2*radius/(held.y-held.x);
            Vector3 ray=Landscape.LightRay, across=Vector3.Cross(Vector3.up,-ray).normalized, rise=Vector3.Cross(-ray,across);
            var foot=middle-wide*(across*(.5f*(held.x+held.y)-.5f)+rise*(.5f*(held.z+held.w)-Foot));
            Shade(foot,Mathf.Min(middle.y,map.ViewedFloor(middle.Ground())),wide,held,new Color(0,reel.First+n+1,reel.spans[n]/reel.spans[n+1],share),
                smokeEye is Vector3 eye ? (foot-eye).normalized : smokeForward);
        }

        // What a cloud is made of: the colour of its fine dust and of what lies deep in its folds,
        // each packed into one number, then the strength of its fire and its thickness.
        static Color Dust(Color pale,Color deep,float density=1) => new(Packed(pale),Packed(deep),1,density);
        static Color Tinted(float[] pale,float[] deep,float density=1) => Dust(Tuning.Paint(pale),Tuning.Paint(deep),density);

        // Screening smoke is white and lights up like a cloud. Burning fuel gives off black soot,
        // powder a thin grey smoke, and a rocket motor or an open breech a dense white one. Hot oil and
        // paint on a hull smoulder grey-brown, and blacker the more of it burns.
        // In a low orange sun even greys turn pink against the sand, so each leans a little to green.
        static Color SootDeep => Tuning.Paint(Set.SootDeep);
        static Color SootPale => Tuning.Paint(Set.SootPale);
        static Color OilDeep => Tuning.Paint(Set.OilDeep);
        static Color OilPale => Tuning.Paint(Set.OilPale);
        static Color FuelSmoke => Tinted(Set.SootPale,Set.SootDeep);
        static Color WreckSmoke => Tinted(Set.WreckPale,Set.WreckDeep);
        static Color PowderSmoke => Tinted(Set.PowderPale,Set.PowderDeep);
        static Color RocketSmoke => Tinted(Set.RocketPale,Set.RocketDeep);
        static Color MissileSmoke => Tinted(Set.RocketPale,Set.RocketDeep,Set.MissileSmoke);
        static Color HullSmoke => Tinted(Set.OilPale,Set.OilDeep);
        static readonly Color ScreenSmoke=Dust(new(.9f,.95f,1),new(.8f,.87f,.95f)),
            FlareSmoke=Dust(new(.95f,.96f,.97f),new(.72f,.76f,.8f),1.9f),
            GrenadeSmoke=Dust(new(.94f,.94f,.91f),new(.67f,.66f,.61f),1.9f),
            PodSmoke=Dust(new(.85f,.85f,.8f),new(.69f,.69f,.65f),1.35f),
            BatterySmoke=Dust(new(.96f,.94f,.87f),new(.58f,.56f,.49f),1.9f);

        // The simulated wreck burns this high above the ground, its flames from close by this high, and the simulated
        // smoke grenade bursts this high.
        const float WreckMouth=1.72f, FlameMouth=.5f, ScreenBurst=1.5f, ScreenSize=.9f;
        // The smoke over a fire is followed up to so many times the height of its picture, by eye: by then a third of it is
        // left. The bigger picture has all its smoke a little below where the smaller one fades out. It runs so many seconds
        // apart from it, or both would show the same rolls.
        const float MostPlume=2.6f, PlumeJoins=2.4f, PlumeLate=1.9f;
        // Flames a metre high take this many megawatts over a bed as wide as they are high (Laws.FlameHeight).
        const float FlamePower=.22f;

        // What shines in the looping Flame film, as the radius of a disc of the same area over the height of their flames.
        const float FlameShines=.342f;
        void BlazeLight(Vector3 centre,float size,float strength) =>
            Flame(centre,FlameShines*reels[(int)Film.Wreck].flame*size,strength);

        // How far over the foot of the flames that Blaze draws its mouth lies.
        float FlameFoot(float size)
        {
            Reel flames=reels[(int)Film.Flame];
            return (FlameMouth-(flames.Held(0).z-Foot)/FilmRise*flames.spans[0])*reels[(int)Film.Wreck].flame/flames.flame*size;
        }

        // What keeps burning or smouldering, from an engine deck to a house: flames at the mouth and a
        // column over them. One pace serves every size, since a small change of size late in a match would skip minutes.
        // The wind bends both over, the column by its mean and the flames gust by gust. A fire twice the size burns 5.7
        // times as hard, unless it is part of one of so many megawatts. Trail is how far the crown hangs back from what
        // has moved on. Burning is how many seconds the smoke has had to climb on out of the picture.
        // Feeds is how many times as hard everything burns whose smoke climbs on in that column. At zero it goes into a
        // neighbour's. It climbs no higher than so many times its picture. Root is how deep under the mouth the flames
        // stand, in the room: the edge of the opening hides their round feet, and their tips reach as high.
        void Blaze(Vector3 mouth,float size,float clock,bool mirrored,Color smoke,Vector3 wind,float gust,float thickness,float fire,
            Vector3 trail=default,float torn=0,float behind=0,float megawatts=0,float burning=0,float feeds=1,
            float most=MostPlume,float root=0)
        {
            Column(mouth,size,clock,mirrored,smoke,wind,thickness,Set.PlumeGlow*fire,trail,torn,behind,megawatts,burning,feeds,most);
            if (fire>0) Flames(mouth,size,clock,mirrored,smoke,wind,gust,thickness,fire,trail,torn,behind,megawatts,root);
        }

        // The flames under a column of this size.
        void Flames(Vector3 mouth,float size,float clock,bool mirrored,Color smoke,Vector3 wind,float gust,float thickness,float fire,
            Vector3 trail=default,float torn=0,float behind=0,float megawatts=0,float root=0)
        {
            // The flames in that picture are only a glow under its smoke. The ones the eye goes to stand just in front of
            // them, as high and as far over, from a picture that covers this share of its width. They come a hand's
            // breadth out of the opening.
            Reel column=reels[(int)Film.Wreck], flames=reels[(int)Film.Flame];
            float near=(column.flame+root/size)/flames.flame, share=near*flames.spans[0]/column.spans[0];
            Tongue(mouth,near*size,clock/Mathf.Sqrt(near),mirrored,smoke,wind,gust,Mathf.Min(1,thickness),fire,share*trail,torn/share,
                behind-.3f*(1-share)*column.spans[0]*size-.1f,megawatts,root);
        }

        // The least that burns under flames of the column's film at this size.
        float Power(float size,float megawatts)
        {
            float high=reels[(int)Film.Wreck].flame*size;
            return Mathf.Max(megawatts,FlamePower*high*high*Mathf.Sqrt(high));
        }

        // Flames alone, from a mouth, so many times as big as in their film.
        void Tongue(Vector3 mouth,float size,float clock,bool mirrored,Color smoke,Vector3 wind,float gust,float thickness,float fire,
            Vector3 trail=default,float torn=0,float behind=0,float megawatts=0,float root=0)
        {
            Reel flames=reels[(int)Film.Flame];
            var over=Bent(flames,size,wind,gust,Power(size*flames.flame/reels[(int)Film.Wreck].flame,megawatts));
            Play(Film.Flame,Under(flames,mouth,FlameMouth,size,over)+Vector3.down*root,size,clock,mirrored,smoke,trail,
                thickness,fire,default,torn,behind,.2f,over);
        }

        // Where the picture stands whose fire comes out of the mouth so far up it. The wind bends the whole picture from
        // its foot (Strip), and what it has carried off by the height of the mouth is taken back here.
        static Vector3 Under(Reel reel,Vector3 mouth,float up,float size,Vector3 bent)
        {
            float share=up/(Tall*reel.spans[0]);
            return mouth+Vector3.down*(up*size)-bent*(share*Mathf.Sqrt(share));
        }

        // A picture can be pushed over as far as it is high and no further, or its smoke is drawn out into threads.
        static Vector3 Bent(Reel reel,float size,Vector3 wind,float gust,float megawatts)
        {
            float top=Tall*reel.spans[0]*size;
            return Vector3.ClampMagnitude(wind.normalized*Laws.SmokeDrift(megawatts,top,gust*wind.magnitude),top);
        }

        // The smoke of a fire, with the glow of its flames under it.
        void Column(Vector3 mouth,float size,float clock,bool mirrored,Color smoke,Vector3 wind,float thickness,float glow,
            Vector3 trail=default,float torn=0,float behind=0,float megawatts=0,float burning=0,float feeds=1,float most=MostPlume)
        {
            Reel column=reels[(int)Film.Wreck];
            megawatts=Power(size,megawatts);
            var over=Bent(column,size,wind,1,megawatts);
            Play(Film.Wreck,Under(column,mouth,WreckMouth,size,over),size,clock,mirrored,smoke,trail,thickness,glow,
                default,torn,behind,bent:over);
            // A plume is a cone that looks alike at every height, only wider, slower and thinner. So the same picture so many
            // times as big, from the same mouth, carries on where this one ends, and grows for as long as its head climbs.
            float more=Climbed(Tall*column.spans[0]*size);
            if (more>1 && feeds>0)
            {
                over=Bent(column,size*more,wind,1,megawatts);
                Play(Film.Wreck,Under(column,mouth,WreckMouth,size*more,over),size*more,clock/Mathf.Sqrt(more)+PlumeLate,!mirrored,smoke,
                    more*trail,thickness*Laws.PlumeThins(more/feeds)*Mathf.SmoothStep(0,1,2*(more-1)),0,default,
                    Mathf.Max(torn,PlumeJoins)/more,behind+.1f+.3f*(more-1)*column.spans[0]*size,bent:over);
            }
            // The first burst carries the smoke to the top of the picture. From there it climbs on by its own heat.
            float Climbed(float top) => burning<=0 ? 1 :
                Mathf.Min(Laws.SmokeRise(megawatts,burning+Laws.SmokeTakes(megawatts,top,wind.magnitude),wind.magnitude)/top,most);
        }

        // A smoke grenade's cloud plays once, from the star it bursts into to its last shreds. It is twice as wide
        // as the gap to its neighbour, so a salvo closes into one wall, and the wind tears the ends of that open
        // first. A grenade thrown by hand vents where it lies: its cloud starts where the trails have closed.
        void Screen(in SmokeCloud cloud,Vector3 foot,float age,float seed,float gust,float share,bool outside)
        {
            float size=ScreenSize*(.92f+.16f*seed), grown=Mathf.SmoothStep(0,1,age/2.4f);
            if (cloud.SmokeTube!=0 && age<FlashLife)
            {
                float radius=1.15f*size;
                Illuminate(foot+Vector3.up*(ScreenBurst*size),BurstCandela(radius,age)*share,radius);
            }
            if (outside) return;
            // The film falls a second behind, so the wall opens to the eye when it opens to a gunner (Battlefield.ClearSmoke).
            age-=.95f*(1-Mathf.Exp(-age/3))*(1-Mathf.SmoothStep(0,1,(age-11.5f)/2.5f));
            if (cloud.SmokeTube==0)
            {
                size*=Mathf.Lerp(.3f,1,grown);
                age=1.4f+.9f*age;
            }
            else
            {
                int beside=0;
                foreach (var other in map.Smoke)
                    if (other.Tick==cloud.Tick && other.Side==cloud.Side && (other.Origin-cloud.Origin).sqrMagnitude is >0 and <49) beside++;
                if (beside==1) age+=.5f*Mathf.SmoothStep(0,1,(age-8)/3);
            }
            Play(Film.Screen,foot,size,age,seed>.5f,ScreenSmoke,Wind*(grown*(.5f+.8f*gust)),share);
        }

        // What the ground is made of, first as the fine dust that hangs and then as it is torn up. Brown loam lies
        // under a city's grass. The desert is sand, with a crust of salt in its lowest pans. Loam and sand give their dust
        // the colour that AmberGround.shader draws them in, only finer.
        static readonly Color
            Loam=Dust(Laws.Finer(new(.225f,.19f,.14f)),new(.15f,.115f,.074f)), Sand=Dust(Laws.Finer(new(.52f,.38f,.244f)),new(.345f,.262f,.158f)),
            Snow=Dust(new(.9f,.93f,.96f),new(.7f,.77f,.86f)),
            Crust=Dust(new(.62f,.595f,.54f),new(.42f,.385f,.32f)), Street=Dust(new(.4f,.395f,.37f),new(.19f,.185f,.172f));

        // What the ground gives off here. A desert road is packed earth and has no dust of its own.
        // Red Salt's pale crust lies in the low pans. Cut banks expose darker soil.
        Color Earth(Vector3 ground)
        {
            if (frost) return Snow;
            var spot=ground.Ground();
            return map.Bridge(spot) ? Street : urban ? Mixed(Loam,Street,RoadShare(spot)) :
                Mixed(Sand,Crust,map.CutWeight(spot)>.13f ? 0 : Mathf.InverseLerp(2.6f,1.65f,ground.y));
        }

        // What a round throws up is damp soil from below. Only a little of the dry dust on top goes with it. A shell
        // grinds more of it to dust.
        Color Soil(Vector3 ground,float damp=.65f)
        {
            // Under a foot of snow lies the same ground, and a fifth of what comes up is that snow.
            var earth=frost ? Mixed(Loam,Snow,.2f) : Earth(ground);
            earth.r=Packed(Color.Lerp(Unpacked(earth.r),Unpacked(earth.g),damp));
            return earth;
        }

        // The same in a thin veil, from what stands on the ground or is worn on it.
        Color Dusty(float thickness)
        {
            var dust=frost ? Snow : urban ? Loam : Sand;
            dust.a=thickness;
            return dust;
        }

        // A lump of whatever gives off this dust. The deeper it comes from, the damper and darker it is.
        Color Lump(Color dust)
        {
            var c=Unpacked(dust.g)*Mathf.Lerp(.08f,.7f,Noise());
            c.a=1;
            return c;
        }

        // What a wall is built of gives its dust and its broken pieces their colour.
        internal static (Color dust,Color grit) Plaster => (Tinted(Set.PlasterPale,Set.PlasterDeep),new(.33f,.27f,.21f));
        internal static (Color dust,Color grit) Brick => (Tinted(Set.BrickPale,Set.BrickDeep),new(.3f,.145f,.095f));
        // The buff brick of Fallujah, 0xB3A386 on the wall. What strikes a wall knocks as much again of the gypsum plaster off its room.
        static readonly Color BuffBrick=new(.451f,.366f,.238f), Clay=Dust(Laws.Finer(BuffBrick),new(.3f,.244f,.159f));
        internal static (Color dust,Color grit) Buff => (Mixed(Clay,Plaster.dust,.5f),Plaster.grit);
        internal static (Color dust,Color grit) Timber => (Tinted(Set.TimberPale,Set.TimberDeep),new(.23f,.12f,.054f));
        internal static (Color dust,Color grit) Concrete => (Tinted(Set.ConcretePale,Set.ConcreteDeep),new(.31f,.3f,.28f));

        // What a crew has built itself is bags of earth.
        (Color dust,Color grit) Masonry(Structure house) => house?.CrewWork==true ? (Dusty(1),Sacking) : WallStuff.Of(house).Broken;

        // The 988 houses of Fallujah are 54 % brick, 35 % concrete floors and 11 % plaster. A round grinds a wall to powder, which
        // is paler than the wall. A fall only breaks it, so this dust keeps the colour of the pieces.
        Color Fallen(Structure house)
        {
            if (house.City==null) return Masonry(house).dust;
            const float plaster=.17f, floors=.35f; // the plaster as a share of the walls
            var dust=Mixed(Mixed(Clay,Plaster.dust,plaster),Concrete.dust,floors);
            dust.r=Packed(Laws.Stirred(Laws.Stirred(BuffBrick,Unpacked(Plaster.dust.r),plaster),Unpacked(Concrete.dust.g),floors));
            return dust;
        }

        static readonly Color Sacking=new(.28f,.19f,.11f);

        // The dust and the pieces of whatever stops a round.
        (Color dust,Color grit,Kind kind) Made(CoverMaterial stuff,Vector3 at,Structure wall=null) => stuff switch
        {
            CoverMaterial.Stone => (WallDust(at,wall),wall==null ? new(.47f,.41f,.34f) : Masonry(wall).grit,Kind.Shard),
            CoverMaterial.Timber => (Timber.dust,new(.49f,.29f,.12f),Kind.Splinter),
            CoverMaterial.Metal => (HullSmoke,new(.22f,.19f,.16f),Kind.Splinter),
            CoverMaterial.Fabric => (Dusty(.7f),default,Kind.Splinter),
            CoverMaterial.Sandbag => (Dusty(.8f),Sacking,Kind.Shard),
            _ => (wall==null && map.StructureAt(at.Ground(),.6f)==null ? Dusty(1) : WallDust(at,wall),default,Kind.Shard)
        };

        // The round knows which wall it struck, where two houses stand side by side.
        Structure Struck(in Shot shot) => (uint)shot.WallId<(uint)map.Structures.Count ? map.Structures[shot.WallId] :
            map.StructureAt(shot.Impact.Ground(),.6f);

        Color WallDust(Vector3 at,Structure wall=null) => Masonry(wall ?? map.StructureAt(at.Ground(),.6f)).dust;

        Color Broken(Color grit)
        {
            grit*=.7f+.6f*Noise();
            grit.a=1;
            return grit;
        }

        // A battery round or a tank shell throws earth higher than a hand grenade of the same size.
        internal static float BurstScale(float size,bool shell) => (shell ? .45f : .3f)*size;

        ref Mote Burst(Film film,Vector3 foot,float size,float born,Color earth,Vector3 along=default)
        {
            float life=reels[(int)film].Length*Mathf.Sqrt(size);
            ref var m=ref Add(Kind.Burst,foot,along.normalized,born,life,size,earth);
            m.Film=(m.Turn&2)!=0 && film is Film.ShellA or Film.PuffA ? film+1 : film;
            m.Trail=lastTick;
            return ref m;
        }

        void DrawBurst(in Mote m,float seconds)
        {
            // At the instant itself there is nothing to see yet, and fast playback can step over the white flash. Show it all the same.
            seconds=Mathf.Max(seconds,.02f);
            if (lastTick==m.Trail && m.Tint.b>0) seconds=Mathf.Min(seconds,Mathf.Min(.03f,.05f*Mathf.Sqrt(m.Size)));
            var dust=m.Tint;
            float left=dust.a, film=seconds/Mathf.Sqrt(m.Size), aloft=0, loose=Mathf.Max(0,seconds-m.Sinks);
            // What a blast drives along shoots out and is soon stopped by the air. From then on it only hangs.
            if (m.Rate>0)
            {
                film=m.Starts+m.Rate*(seconds<m.Sinks ? seconds-m.Sinks : loose/(1+.5f*m.Rate*loose));
                // It starts in the middle of its film, so it comes in over a tenth of a second instead of all at once.
                left*=Mathf.Min(1,seconds/.1f);
            }
            var at=m.Out.Gone(seconds) is { sqrMagnitude: >0 } gone ? GroundPoint(map,m.At.Ground()+gone) : m.At;
            float size=m.Size;
            if (m.Swell>0)
            {
                float mixed=1+loose/m.Swell, wider=Mathf.Sqrt(mixed);
                size*=wider;
                left*=Fill(m.Film,size)/(mixed*Fill(m.Film,m.Size));
                at+=m.Onward*(wider-1);
                aloft=Mathf.Max(0,at.y-map.ViewedFloor(at.Ground()));
            }
            // The trace that is left at the end goes evenly.
            if (m.Hang>0) left*=Mathf.Exp(-loose/m.Hang)*(1-Mathf.Pow(seconds/m.Life,12));
            // Away from the ground no earth stands up in spikes. The fire is the same, but the dust comes in only once it rolls,
            // behind the cloud of Blow. The fire shows through whatever little there is.
            if (m.Grow>0) left*=Mathf.Max(.04f,Mathf.SmoothStep(0,1,film/m.Grow-.5f));
            // Earth is dark where it is torn up, and pales as it spreads into the light.
            else if (m.Film<=Film.PuffB) dust.g=Shaded(dust.g,.4f+.8f*film);
            // The film of a shell ends with soil that settles on the ground. On a wall there is none to settle on.
            if (m.Film<=Film.ShellB && m.Velocity!=default) left*=1-Mathf.SmoothStep(0,1,(film-2)/2);
            PlayOnce(m.Film,at,size,seconds,(m.Turn&1)!=0,dust,left,m.Tint.b,m.Velocity,moment:film,aloft:aloft,behind:m.Behind);
        }

        // What a bullet, a splinter or a crack knocks loose, never twice alike: spikes for an instant, which stand a metre
        // high at a size of .042, and then one small puff that comes in where its film is already soft at the rim. It draws in air,
        // widens and thins, and a rifle's is gone within about a second. What a longer fight leaves in the air is Hang's.
        void Spurt(Vector3 at,Vector3 way,float born,float size,Color earth)
        {
            earth.b=0;
            float big=size/Set.RifleSpurt, wide=Mathf.Sqrt(big), veil=(Set.LeastVeil+Set.MoreVeil*Noise())*wide/reels[(int)Film.PuffA].spans[^1];
            var middle=Vector3.down*(2.2f*veil);
            size*=.55f+.9f*Noise();
            var spikes=earth;
            spikes.a*=.95f;
            Thin(ref Burst(Film.PuffA,at,size,born,spikes,way),.67f*Mathf.Sqrt(size));
            Mixes(ref Roll(Film.PuffA,at+middle,veil,born,earth,Set.SpurtDust*Mathf.Min(1,big),2,.6f,Set.SpurtHangs*wide),
                Set.SpurtSpreads*wide,way.normalized*.3f,middle);
        }

        // So small a picture hides less than its film would, unless that is solid (see Play). This much more dust makes up for it.
        float Fill(Film film,float size) => reels[(int)film].solid ? 1 : 1/Mathf.Min(1,2*size);

        // Dust or smoke that a blast drives along: it shoots out from so far into its film, slows down and hangs for seconds.
        ref Mote Roll(Film film,Vector3 at,float size,float born,Color dust,float thick,float starts,float rate,float hang,Vector3 way=default)
        {
            dust.a*=thick*Fill(film,size);
            ref var m=ref Burst(film,at,size,born,dust,way);
            (m.Starts,m.Rate)=(starts,rate);
            // DrawBurst's clock comes no further than two seconds past its start.
            float runs=reels[(int)film].Dissolved-starts;
            m.Life=runs<2 ? runs/(rate*(1-.5f*runs)) : float.MaxValue;
            Thin(ref m,hang);
            return ref m;
        }

        // A loose cloud draws in the air around it: it widens with the root of the time and thins as its picture grows, since
        // no more smoke or dust comes into it. What drives it, heat or its own swing, carries it on four times as far as it
        // widens to each side (Scorer, 1957).
        static void Mixes(ref Mote m,float seconds,Vector3 driven=default,Vector3 apart=default) =>
            (m.Swell,m.Onward)=(seconds,driven*(4*CloudHalf*m.Size)+apart);

        // How much dust stands behind a spot of the picture goes with the depth of the cloud, and so with the size of its burst.
        static float Deep(float scale) => 7.8f*scale;

        // Half as wide as the film of a puff and that of a jet show their cloud at size 1, in metres.
        const float CloudHalf=8, JetHalf=3.3f;

        // A cloud thins by the same share every second. After four times that long a fiftieth is left, which nobody sees.
        static void Thin(ref Mote m,float hang) => (m.Hang,m.Life)=(hang,Mathf.Min(m.Life,4*hang));

        // Dust that is blown out of a room, off a wall or a roof, or up by a heavy splinter: a soft cone that rolls and is
        // gone. The spikes above are a hand's breadth across. As wide as a room they would look cut out of paper.
        void Blow(Vector3 at,Vector3 way,float born,float wide,Color dust)
        {
            dust.b=0;
            Burst(Film.Strike,at,wide/reels[(int)Film.Strike].spans[^1],born,dust,way);
        }

        // Dust that a blow knocks loose comes up soft and spreads. Any jets in it would stand there like a tuft of grass. So
        // small a picture of this film would hide next to nothing, so it takes as much more dust.
        void Loosen(Vector3 at,float size,float born,Color dust)
        {
            dust.a*=.3f/size;
            Burst(Film.Skirt,at,size,born,dust);
        }

        // Splinters rake the ground around a burst. The heavy ones of a shell come down close and each
        // beats up a cloud of dust. The small ones patter down further out, a moment later. A wall stops them.
        void Splinters(Vector3 center,float size,float born,bool heavy)
        {
            const float speed=110*Skirmish.Step;
            float share=Mathf.Min(1,Particles/12f), reach=Mathf.Sqrt(size), turn=2*Mathf.PI*Noise();
            int near=heavy ? Mathf.RoundToInt((5+3*size)*share) : 0, count=near+Mathf.RoundToInt((6+5*size)*share);
            center.y+=.4f;
            for (int i=0;i<count;i++)
            {
                bool big=i<near;
                var ray=Turn(turn+i*2.4f+.6f*Noise());
                float far=reach*(big ? 2.2f+3.6f*Noise() : 3+8*Noise());
                var spot=center.Ground()+ray*far;
                if (!map.Size.Inside(spot)) continue;
                var at=GroundPoint(map,spot);
                // Asphalt gives off less than bare ground.
                float loose=reach*(.55f+.45f*Bare(spot));
                if (!map.ClearWalls(center,at+Vector3.up*.2f)) continue;
                Blow(at,default,born+far/speed,loose*(big ? 2.2f+2.2f*Noise() : .6f+.6f*Noise()),Soil(at));
            }
        }

        // What leaves the barrel of a gun: a ragged ball of fire as wide as the hull behind it, gone within a tenth of a
        // second, and the smoke it turns into. It starts inside, since the barrel kicks back from it.
        void Muzzle(Vector3 tip,Vector3 along,float born,float size) =>
            Roll(Film.Strike,tip-along*(.65f*size),1.23f*size,born,PowderSmoke,Set.MuzzleSmoke,.03f,2.2f,.9f,along);

        // The powder of a small arm has burnt out before the next picture. One round leaves a wisp that whoever stands behind
        // it shows through, more or less of it. The shot drives it on, and it has mixed with the air before the next few add up.
        // More powder makes more of it, and it takes longer.
        void Wisp(Vector3 tip,Vector3 along,float born,float size)
        {
            var smoke=PowderSmoke;
            float much=Mathf.Sqrt(size/Look(Weapon.Rifle).charge);
            size*=Set.WispSize;
            (smoke.b,smoke.a)=(0,Set.WispSmoke*much*(.5f+Noise())*Fill(Film.Jet,size));
            Mixes(ref Burst(Film.Jet,tip-along*(.38f*size),size,born,smoke,along),Set.WispSpreads*much,along*(JetHalf/CloudHalf));
        }

        // Whoever fires out of a room shakes the dust off its frame, and the smoke rolls out after it. One burst does it once.
        void Vents(Structure house,Vector3 tip,Vector3 along,float born)
        {
            var way=along.Ground().normalized.World(0);
            if (Stands(tip+way*.7f,born,.1f)) return;
            var dust=Masonry(house).dust;
            var (loose,smoke)=(Mixed(dust,PowderSmoke,.5f),Mixed(dust,PowderSmoke,.7f));
            (loose.b,smoke.b)=(0,0);
            Roll(Film.PuffA,tip+way*.7f+Vector3.down*.22f,.1f,born,loose,.6f,1.1f,.9f,2.6f);
            Roll(Film.PuffA,tip+way*.5f+Vector3.Cross(Vector3.up,way)*(Noise()-.5f)+Vector3.down*.2f,.085f,born+6,smoke,.5f,1.1f,.8f,2.8f);
        }

        // Metres from the middle to the edge of the Flash film at size 1.
        const float FlashRadius=1.65f;

        // From high up it is still a glint of a few pixels.
        float FlashSize(Weapon weapon,float strong) => Seen(strong*Look(weapon).charge,strong*Set.LeastFlash/(2*FlashRadius));

        // Metres across of the largest one, as it is drawn now.
        internal float FlashWidth(Weapon weapon) => 2*FlashRadius*FlashSize(weapon,Set.StrongFlash);

        // What the powder of a small round leaves to burn in front of the barrel: another shape with every shot, now
        // and then hardly any. Each picture of this film is one of them. A suppressor lets out a small share, and from afar none
        // of it shows.
        void Flash(in Shot shot,Vector3 tip,Vector3 along,float fade,float age,bool quiet)
        {
            float seed=.37f*shot.LaunchTime+.19f*shot.Slot+.071f*shot.Shooter, much=Variation(seed,1);
            if (shot.Weapon==Weapon.Autocannon)
            {
                LightCannon(tip,along,Mathf.Lerp(Set.ShortTongue,1,much)*(shot.Caliber==23 ? Set.TwinTongue : Set.SingleTongue),age,Variation(seed,6)>.5f);
                return;
            }
            float left=quiet ? Set.QuietFlash : 1, strong=left*Mathf.Lerp(Set.WeakFlash,Set.StrongFlash,much), size=strong*Look(shot.Weapon).charge;
            float drawn=quiet ? size : FlashSize(shot.Weapon,strong);
            Tongues(seed,tip,along,drawn,fade);
            Through.Flash(tip,2.2f*FlashRadius*drawn,fade);
            // Mean glowing area of the Flash reel, measured like pack.py (see FORMULAS). Drawn larger, it lights more of the
            // street too, by the geometric mean of both sizes.
            Flame(tip+along*.18f,FlashRadius*Mathf.Sqrt(size*drawn),fade);
            // From a room it lights the whole window.
            if (Room(tip)!=null) FlashPuff(tip-along*.7f,smokeRight*.42f,smokeUp*.6f,new Color(2.6f,1.25f,.4f,.5f*fade*left));
        }

        // So many metres of fire stand in the first picture of the jet at size 1.
        const float JetTongue=6.4f;

        // One tongue, nearly white from end to end. It is gone before it can cool to orange.
        void LightCannon(Vector3 tip,Vector3 along,float metres,float age,bool mirrored)
        {
            float size=Seen(metres,Set.LeastFlash)/JetTongue;
            Play(Film.Jet,tip,size,age,mirrored,PowderSmoke,default,along:along);
            JetLight(tip,along,size,1);
        }

        void Tongues(float seed,Vector3 tip,Vector3 along,float size,float fade)
        {
            int one=(int)(Variation(seed,2)*(reels[(int)Film.Flash].times.Length-1));
            var sway=new Vector3(Variation(seed,3)-.5f,Variation(seed,4)-.5f,Variation(seed,5)-.5f)*.5f;
            Play(Film.Flash,tip,size,one+.01f,Variation(seed,6)>.5f,PowderSmoke,default,fire:fade,along:(along+sway).normalized);
        }

        // The house a barrel is in, or sticks out of.
        Structure Room(Vector3 tip) =>
            map.StructureAt(tip.Ground(),.35f) is { Collapsed:false } house && tip.y<house.Foundation+house.Eaves ? house : null;

        void JetLight(Vector3 tip,Vector3 along,float size,float fade,float area=1)
        {
            float radius=.5f*reels[(int)Film.Jet].ball*size;
            Flame(tip+along*radius,radius,area*fade*fade);
            Through.Flash(tip+along*radius,2.2f*radius,fade);
        }

        // The same out of the back of a launcher or an open breech.
        ref Mote Backblast(Vector3 vent,Vector3 along,float born,float size) => ref Burst(Film.Jet,vent,size,born,RocketSmoke,along);

        // How many clouds of a film still stand so near this spot, and when the last of them came.
        int Blown(Film film,Vector2 spot,float within,out float last)
        {
            int count=0;
            last=float.NegativeInfinity;
            for (int i=0;i<moteCount;i++)
            {
                ref var m=ref motes[i];
                if (m.Kind!=Kind.Burst || m.Film!=film || (m.At.Ground()-spot).sqrMagnitude>=within*within) continue;
                last=Mathf.Max(last,m.Born);
                count++;
            }
            return count;
        }

        // Where the exhaust of a rocket strikes the ground it tears up the dust and rolls out over it on all sides. It
        // stays white, and the dust has the colour of the ground here and hangs longer.
        // The next rocket of a salvo blows into the cloud that is already there, and finds the less loose dust the
        // more have blown there before it.
        void Lift(Vector3 from,float born,float size,float fire=1)
        {
            var spot=from.Ground();
            if (!map.Size.Inside(spot)) return;
            int before=Blown(Film.Lift,spot,5,out float last);
            if (born-last<1/Skirmish.Step) return;
            var ground=GroundPoint(map,spot);
            if (from.y>ground.y+3) return;
            landscape.Stir(spot,born,8*size);
            Burst(Film.Lift,ground,size,born,new Color(RocketSmoke.r,Earth(ground).r,fire,1f/(1+before)));
        }

        // The finest dust hangs over the field long after the column has gone, and drifts away.
        void Haze(Vector3 foot,float size,float born,Color earth) =>
            Add(Kind.Haze,foot,default,born,22*Mathf.Sqrt(size),size,earth);

        void DrawHaze(in Mote m,float seconds)
        {
            float age=seconds/m.Life, veil=Mathf.SmoothStep(0,1,(age-.1f)/.16f)*(1-age);
            // The end of a puff, with some left in its middle and torn, clear edges, which thins by itself until nobody sees
            // it. A bank of fresh smoke is solid up to its rim, and drawn this thin it would lie there like a sheet of glass.
            float size=m.Size*(1.5f+2.5f*age), puff=.68f*size;
            var drift=WindAt(.5f)*seconds;
            Play((m.Turn&2)!=0 ? Film.PuffB : Film.PuffA,m.At+drift+Vector3.down*(2.2f*puff),puff,2+.55f*age,(m.Turn&1)!=0,
                new(m.Tint.r,m.Tint.r,0),drift*.5f,Set.HazeDust*veil*Mathf.Min(1,2*size)*(m.Grow>0 ? m.Grow : 1),0,shade:true);
        }

        // Powder smoke before the barrels and the dust of struck walls, gathering where a fight goes on.
        struct Bank
        {
            public Vector3 At;
            public Color Dust;
            public float Born, Much; // what one rifle shot leaves is 1
            public bool Wide;
        }

        readonly List<Bank> banks=new();

        // What a window, a gun or a stretch of wall gives off within two seconds goes into one cloud that drifts off, up
        // over the roof when the window lies behind the house, and what a whole street does within twelve hangs over it
        // for a minute.
        void Hang(Vector3 at,float born,float much,Color dust,bool wide=false)
        {
            float near=wide ? 14 : 3;
            for (int i=0;i<banks.Count;i++)
            {
                var bank=banks[i];
                if (bank.Wide!=wide || !wide && bank.Dust.r!=dust.r || (bank.At-at).sqrMagnitude>near*near) continue;
                bank.Much+=much;
                float share=much/bank.Much;
                bank.At=Vector3.Lerp(bank.At,at,share);
                if (wide) bank.Dust=Mixed(bank.Dust,dust,share);
                banks[i]=bank;
                return;
            }
            banks.Add(new Bank { At=at, Dust=dust, Born=born, Much=much, Wide=wide });
        }

        void Gather(float tick)
        {
            for (int i=banks.Count-1;i>=0;i--)
            {
                var bank=banks[i];
                float age=(tick-bank.Born)*Skirmish.Step, whole=bank.Wide ? 12 : 2;
                if (age>=0 && age<whole) continue;
                banks.RemoveAt(i);
                // A clock set back or run on leaves nothing in the air.
                if (age<0 || age>whole+3) continue;
                // The smoke of a gun has hung there since halfway through those seconds.
                ref var cloud=ref Add(Kind.Haze,bank.At,default,bank.Wide ? tick : tick-.5f*whole/Skirmish.Step,bank.Wide ? 60 : 12+.5f*whole,
                    bank.Wide ? .6f : .17f*Mathf.Pow(bank.Much,.15f),bank.Dust);
                cloud.Grow=bank.Wide ? Mathf.Min(1.6f,.05f*Mathf.Sqrt(bank.Much)) : Mathf.Min(2.5f,.25f*Mathf.Pow(bank.Much,.6f));
                if (!bank.Wide) Hang(bank.At,tick,bank.Much,bank.Dust,true);
            }
        }

        // The powder behind a round goes with the cube of its flash.
        static float Powder(float charge) => charge*charge*charge/(.065f*.065f*.065f);
    }
}
