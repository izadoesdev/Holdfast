using System;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class SpatialAudioChecks
    {
        static void QuietDetail()
        {
            const int rate=48000;
            var window=new BattleBus.ListeningWindow(rate);
            var block=new float[960];
            void Step(bool shot)
            {
                for (int i=0;i<block.Length;i++) block[i]=.001f;
                if (shot) for (int i=400;i<580;i++) block[i]=.5f;
                window.Apply(block,2,rate);
                if (shot) Require(block[401]==.5f,"the listening window raised a shot");
                Require(block[958]==block[959],"the listening window changed stereo balance");
            }
            for (int i=0;i<300;i++) Step(false);
            float rising=block[959];
            for (int i=0;i<70;i++) Step(false);
            float quiet=block[959];
            Require(rising>.001f && rising<quiet && quiet<=.001996f,"quiet detail opened too fast or rose over 6 dB");
            Array.Clear(block,0,block.Length);
            block[^1]=.35f;
            window.Apply(block,2,rate);
            Step(false);
            Require(block[959]>=quiet*.99f,"one narrow crack closed the window on the wind");
            // A blast due one sample into the next block has no energy in this one.
            Array.Fill(block,.001f);
            window.Apply(block,2,rate,arrival:block.Length/2+1);
            Require(block[959]==.001f,"the first sample of a scheduled blast would be raised");
            for (int i=0;i<200;i++)
            {
                Step(i%8==0);
                Require(block[959]==.001f,"gain pumped between rounds");
            }
            for (int i=0;i<300;i++) Step(false);
            Require(block[959]>.001f && block[959]<quiet,"the wind rushed back after the burst");
            for (int i=0;i<140;i++) Step(false);
            Require(Mathf.Abs(block[959]-quiet)<.00001f,"quiet detail did not return after the burst");
            Step(true);
        }

        // The same recording imported as mono or identical stereo channels
        // must pan identically, including across blocks and loop boundaries.
        static void MonoPan()
        {
            // Exercise a partial final block, sign extension and reads after a seek.
            var saw=new float[65537];
            for (int i=0;i<saw.Length;i++) saw[i]=(i-32768)/32768f;
            saw[^1]=0;
            var packed=new BattleBus.Pcm(saw.AsSpan());
            var copy=new float[saw.Length+63];
            packed.Expand(0,saw.Length,copy);
            for (int i=0;i<saw.Length;i++)
                Require(copy[i]==saw[i] && packed[i]==saw[i],"field recording lost a sample");
            packed.Expand(64,128,copy);
            Require(copy[0]==saw[64] && copy[63]==saw[127],"seek into packed recording");

            var mono=AudioClip.Create("Mono check",257,1,44100,false);
            var stereo=AudioClip.Create("Stereo reference",257,2,44100,false);
            try
            {
                var signal=new float[mono.samples];
                var pair=new float[signal.Length*2];
                for (int i=0;i<signal.Length;i++)
                    pair[2*i]=pair[2*i+1]=signal[i]=Mathf.Sin(i*.12f);
                Require(mono.SetData(signal,0) && stereo.SetData(pair,0),"audio fixture");
                BattleBus.Voice Play(AudioClip clip) => new BattleBus.Voice {
                    Sound=new BattleBus.Sound(clip), Loop=true, Playing=true, Gain=.35f, Pitch=.8f, Delay=13, Cutoff=900
                };
                var source=Play(mono);
                var reference=Play(stereo);
                // Cross between short uninterrupted blocks and blocks that wrap.
                foreach (var (pan,frames) in new[]{(-.9f,128),(0f,512),(.8f,64),(-.5f,512)})
                {
                    var a=new float[frames*2];
                    var b=new float[a.Length];
                    source.Pan=reference.Pan=pan;
                    source.Mix(a,2,48000);
                    reference.Mix(b,2,48000);
                    Require(Mathf.Abs(a[^2])+Mathf.Abs(a[^1])>0,"silent pan");
                    for (int i=0;i<a.Length;i++) Require(a[i]==b[i],"mono filter changed the stereo image");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mono);
                UnityEngine.Object.DestroyImmediate(stereo);
            }
        }

        // A new audio device may run at another rate: the voices stay at their pitch, and the alerts' clock runs on.
        static void DeviceChange()
        {
            var host=new GameObject("Device change");
            var clip=AudioClip.Create("Device check",44100,1,44100,false);
            try
            {
                var tone=new float[clip.samples];
                for (int i=0;i<tone.Length;i++) tone[i]=.3f*Mathf.Sin(2*Mathf.PI*500*i/clip.frequency);
                Require(clip.SetData(tone,0),"audio fixture");
                var bus=host.AddComponent<BattleBus>();
                bus.Configure(48000,1024);
                var voice=bus.Create();
                bus.StartVoice(voice,new BattleBus.Sound(clip),0,0,true);
                voice.Gain=.5f;
                var block=new float[2048];
                foreach (int rate in new[]{48000,44100,96000})
                {
                    bus.Configure(rate,1024);
                    int rises=0, blocks=rate/1024;
                    float before=0;
                    for (int n=0;n<blocks;n++)
                    {
                        bus.Mix(block,2);
                        for (int i=0;i<block.Length;i+=2)
                        {
                            if (before<0 && block[i]>=0) rises++;
                            before=block[i];
                        }
                    }
                    Require(voice.Playing && Mathf.Abs(rises-500f*blocks*1024/rate)<5,
                        $"a loop lost its voice or its pitch at {rate} Hz: {rises} cycles");
                }
                double epoch=100, last=100;
                float At(double time) => FieldAudio.Onward(time,ref epoch,ref last);
                Require(At(160)==60 && At(.02)==60 && At(5.02)==65,"the alerts' clock ran backwards with a new device");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        // A bass-heavy engine loop keeps its level and loses no more than a quarter of itself on a laptop. A loop
        // that already carries keeps every sample.
        public static void SmallSpeakers()
        {
            const int rate=22050;
            var idle=new float[rate];
            var bright=new float[rate];
            for (int i=0;i<rate;i++)
            {
                float t=i/(float)rate;
                idle[i]=.2f*Mathf.Sin(2*Mathf.PI*60*t)+.02f*Mathf.Sin(2*Mathf.PI*900*t);
                bright[i]=.02f*Mathf.Sin(2*Mathf.PI*60*t)+.2f*Mathf.Sin(2*Mathf.PI*900*t);
            }
            double Level(float[] x) => Math.Sqrt(x.Sum(v=>(double)v*v)/x.Length);
            double was=Level(idle);
            float lost=BattleBus.Sound.Lost(idle,rate);
            var kept=(float[])bright.Clone();
            BattleBus.Sound.ForSmallSpeakers(idle,rate);
            BattleBus.Sound.ForSmallSpeakers(bright,rate);
            float now=BattleBus.Sound.Lost(idle,rate);
            Require(lost>15 && now<=BattleBus.Sound.SpeakerLoss && now>BattleBus.Sound.SpeakerLoss-.5f,
                $"an idling engine lost {lost:F1} dB on a small speaker and {now:F1} after");
            Require(Math.Abs(Level(idle)/was-1)<.001f,"the lifted loop changed its level");
            Require(bright.SequenceEqual(kept),"a loop that already carries was changed");
        }

        // Drive the real bus one block at a time without starting an AudioSource.
        // A stopped loop can be reused before the mixer has seen its first start.
        static void VoiceCommands(BattleBus.Sound take,BattleBus.Sound loop)
        {
            var host=new GameObject("Voice commands");
            try
            {
                var bus=host.AddComponent<BattleBus>();
                int rate=take.Rate, frames=rate/20;
                bus.Configure(rate,frames);
                var voice=bus.Create();
                bus.StartVoice(voice,loop,0,0,true);
                bus.StopVoice(voice);
                Require(!voice.Playing,"stopped loop still reserved");
                var direct=new BattleBus.Voice { Sound=take, Playing=true, Delay=frames, Seek=.2f,
                    Gain=.04f, Pan=.36f, Cutoff=3100 };
                voice.Gain=direct.Gain;
                voice.Pan=direct.Pan;
                voice.Cutoff=direct.Cutoff;
                bus.StartVoice(voice,take,frames/(float)rate,direct.Seek,false);
                Require(voice.Playing && !voice.Started,"pending voice available for reuse");
                var actual=new float[2*frames];
                var expected=new float[actual.Length];
                var output=new BattleBus.OutputStage(rate);
                var silent=new float[frames];
                void Compare()
                {
                    Array.Clear(expected,0,expected.Length);
                    direct.Mix(expected,2,rate);
                    for (int i=0;i<expected.Length;i++) expected[i]*=BattleBus.FieldGain;
                    output.Apply(expected,2,silent,null);
                    bus.Mix(actual,2);
                    Require(voice.Started==direct.Started && bus.Rendered==(direct.Started ? 1 : 0),"wrong onset count");
                    for (int i=0;i<actual.Length;i++)
                        Require(actual[i]==expected[i],
                            $"Voice command sample {i}: {actual[i]:R} vs {expected[i]:R}, "+
                            $"cursor {voice.Source.Cursor:R} vs {direct.Cursor:R}, pitch {voice.Pitch:R} vs {direct.Pitch:R}, "+
                            $"seek {voice.Source.Seek:R} vs {direct.Seek:R}, rate {rate} Hz, length {take.Length:R}");
                }
                Compare(); // one block of delay
                Compare();
                Require(Array.Exists(actual,x=>x!=0),"silent replacement voice");
                bus.Suspended=true;
                bus.Mix(actual,2);
                Require(Array.TrueForAll(actual,x=>x==0) && voice.Playing,"pause lost the voice or played audio");
                bus.Suspended=false;
                // Change the listener and speed on resume. Only one block advanced the cursor.
                voice.Pan=direct.Pan=-.28f;
                voice.Gain=direct.Gain=.07f;
                voice.Cutoff=direct.Cutoff=980;
                float cursor=(direct.Seek*rate+frames)/rate;
                bus.Retime(voice,(take.Clip.length-cursor)/2);
                // The original synchronous retime also repositions the double
                // sample cursor from a float time. Leaving it untouched here
                // would keep the fractional sample from the initial seek.
                direct.Seek=cursor;
                direct.Cursor=cursor*rate;
                direct.Pitch=2;
                Compare();
                Require(voice.Source.FilterHz>980 && voice.Source.FilterHz<3100,"wall cutoff jumped across the block");
                var pending=bus.Create();
                var fresh=bus.Create();
                var wall=new FieldAcoustics.Path { Echo=.12f, Delay=.01f };
                bus.StartVoice(pending,take,.15f,0,false,path:wall,send:1);
                bus.ListenerCut();
                bus.StartVoice(fresh,take,.15f,0,false,path:wall,send:1);
                voice.Cutoff=direct.Cutoff=4200;
                direct.FilterHz=0;
                Compare();
                Require(voice.Source.FilterHz==4200,"camera cut kept the previous filter");
                Require(pending.Playing && !pending.Started && pending.Source.Return.Scatter==0 &&
                    fresh.Source.Return.Scatter>0,"camera cut replayed a former wall or erased a new one");
                bus.StopVoice(pending);
                bus.StopVoice(fresh);
                bus.StopVoice(voice);
                bus.Mix(actual,2);
                // Only the shared look-ahead and 17 Hz filter may still be audible.
                Array.Clear(expected,0,expected.Length);
                output.Apply(expected,2,silent,null);
                Require(!voice.Playing && voice.Active==null && pending.Active==null && fresh.Active==null &&
                    actual.SequenceEqual(expected),"stopped voice leaked into the next block");
                bus.StartVoice(voice,take,0,take.Length-.01f,false);
                bus.Mix(actual,2);
                Require(!voice.Playing && bus.Finished==1,"the mixer did not retire just the completed tail");

                // Publish the second layer a block later, with the same event clock.
                voice.Pitch=fresh.Pitch=1;
                long emission=bus.SampleClock;
                float delay=FieldAudio.TravelDelay(343);
                bus.StartVoice(voice,take,delay,0,false,emitted:emission);
                bus.Mix(actual,2);
                bus.StartVoice(fresh,take,delay,0,false,emitted:emission);
                bus.Suspended=true;
                bus.Mix(actual,2);
                bus.Suspended=false;
                for (int i=1;i<20;i++) bus.Mix(actual,2);
                Require(bus.SampleClock==emission+rate && !voice.Started && !fresh.Started,
                    "long path sounded early or advanced during pause");
                bus.Mix(actual,2);
                Require(voice.Started && fresh.Started && voice.Source.Cursor==fresh.Source.Cursor &&
                    voice.Source.Cursor==frames,"distant layers missed their shared DSP frame");
                bus.StartVoice(pending,take,.6f,0,false);
                bus.Retime(pending,.01f);
                bus.Mix(actual,2);
                Require(!pending.Playing,"a pending warning played after the public blast");

                // The MT-LB can release two rounds in one tick. Include a late
                // match clock and an anonymous report in the sample check.
                const int tick=44480;
                Shot Round(byte offset) => new(Vector3.zero,Vector3.right*42,1,tick,false,true,
                    Weapon.Autocannon,Strike.Ground,shooter:1,offsetMs:offset);
                var first=Round(0);
                var second=new Shot(Round(30));
                foreach (float speed in new[]{1f,4f})
                {
                    float path=FieldAudio.TravelDelay(3.43f);
                    float Delay(Shot shot) => FieldAudio.ShotDelay(path,FieldAudio.LaunchAge(shot,tick,0),speed);
                    bus.StartVoice(voice,take,Delay(first),0,false);
                    bus.StartVoice(fresh,take,Delay(second),0,false);
                    bus.Mix(actual,2);
                    double gap=voice.Source.Cursor-fresh.Source.Cursor;
                    Require(voice.Started && fresh.Started && Math.Abs(gap-.030*rate/speed)<=1,
                        "two rounds on one tick lost their spacing at "+speed+"x");
                }

                // Grow across a non-zero read head without dropping or replaying a start.
                int before=bus.Rendered;
                for (int i=0;i<80;i++)
                {
                    var burst=bus.Create();
                    burst.Gain=.5f;
                    bus.StartVoice(burst,take,0,0,false);
                }
                bus.Mix(actual,2);
                Require(bus.Rendered==before+80,"lost or duplicated a voice across a mixer queue resize");
                Require(actual.All(x=>Mathf.Abs(x)<=.8913f) && actual.Any(x=>Mathf.Abs(x)>.5f),
                    "overlapping fire clipped or lost the leading edge");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        // What the battle stops for holds everything else back for half a second, from its first sample and not before,
        // and gives all of it back. Its own voice loses nothing.
        static void Hush(BattleBus.Sound take,BattleBus.Sound loop)
        {
            var host=new GameObject("Hush");
            try
            {
                int rate=take.Rate, frames=rate/20;
                float[] Levels(float hush,bool heard)
                {
                    var bus=host.AddComponent<BattleBus>();
                    bus.Configure(rate,frames);
                    var bed=bus.Create();
                    bed.Gain=.05f;
                    bus.StartVoice(bed,loop,0,0,true,route:BattleBus.Route.Battle);
                    var moment=bus.Create();
                    // Loud enough to be admitted, too quiet to show in the levels.
                    moment.Gain=heard ? 1e-6f : 0;
                    bus.StartVoice(moment,take,.5f,0,false,route:BattleBus.Route.Battle,large:true,hush:hush);
                    var block=new float[2*frames];
                    var levels=new float[80];
                    for (int i=0;i<levels.Length;i++)
                    {
                        bus.Mix(block,2);
                        levels[i]=Mathf.Sqrt(block.Sum(x=>x*x)/block.Length);
                    }
                    return levels;
                }
                float[] open=Levels(0,true), held=Levels(.5f,true), silent=Levels(.5f,false);
                for (int i=0;i<open.Length;i++)
                    Require(Mathf.Abs(silent[i]/open[i]-1)<.001f,"a moment nobody can hear silenced the field");
                for (int i=0;i<open.Length;i++)
                {
                    float left=held[i]/open[i];
                    if (i<10) Require(left==1,"the field fell silent before the sound arrived");
                    else if (i is >=12 and <20) Require(left<.5f,$"the field kept {left:P0} of its level during the moment");
                    else if (i>=60) Require(left>.95f,$"only {left:P0} of the field came back");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        static void OutputCeiling()
        {
            var output=new BattleBus.OutputStage();
            var block=new float[2048];
            var net=new float[1024];
            // Two individually safe samples make an intersample peak across the callback boundary.
            block[^2]=block[^1]=.55f;
            output.Apply(block,2,net,null);
            Array.Clear(block,0,block.Length);
            block[0]=block[1]=.55f;
            net[^1]=.1f;
            output.Apply(block,2,net,null);
            float peak=block.Max();
            Require(peak>.65f && peak<.703f && block.Min() is <0 and >-.005f,"missed the intersample peak or crushed the attack");
            Array.Clear(block,0,block.Length);
            output.Apply(block,2,net,null);
            Require(Mathf.Abs(block.Max()-.14962357f)<.001f,"the next call did not recover its level");
            for (int i=0;i<5;i++)
            {
                Array.Fill(block,.12f);
                Array.Fill(net,.06f);
                output.Apply(block,2,net,null);
            }
            Require(block.All(v=>Mathf.Abs(v)<.0001f),"constant offset remained at the output");
            output.Clear();
            Array.Clear(net,0,net.Length);
            Array.Clear(block,0,block.Length);
            output.Apply(block,2,net,null);
            Require(block.All(v=>v==0),"the old match leaked into the next");
        }

        static void InterceptedPass(Battlefield map)
        {
            var from=new Vector3(24,.2f,70);
            var aim=from+Vector3.right*50;
            var shot=new Shot(from,aim,1,20,false,true,Weapon.Launcher,Strike.Ground);
            var wall=new Structure(0,"Farm","House",from.Ground()+Vector2.right*25,0,4,map.Routes);
            var path=ShotPath.First(map,from,aim,true,new(){wall});
            var listener=from.Ground()+Vector2.right*40;
            Require(!FieldAudio.Crossing(shot,22,from,listener,out var previous,out _,out _) && path.Wall==wall,
                "flyby ran ahead of the rocket");
            var hit=new Shot(shot,path,Strike.Wall,-1,2,shot.Fraction(2),false);
            Require(!FieldAudio.Crossing(hit,hit.LandingTick,previous,listener,out _,out _,out _) &&
                FieldAudio.Crossing(shot,shot.LandingTick,previous,listener,out _,out _,out _),
                "downrange pass ignored an interception or failed to return on a clear lane");
            var near=FieldEffects.RocketPoint(shot,.35f);
            Require(FieldAudio.Crossing(hit,hit.LandingTick,previous,near.Ground(),out var tip,out _,out float y) &&
                tip==hit.Impact && Mathf.Abs(y-near.y)<.001f,"late flyby lost the confirmed arc or swept past the wall");
        }

        static void Market(Battlefield map)
        {
            // A dense block followed by a live overlay used to exhaust the wall list.
            var market=new FieldAcoustics();
            market.Reset(map);
            var yard=new System.Collections.Generic.List<Site> { new Site { Type=Works.ForwardBase,
                Position=new Vector2(410,847), Side=1 } };
            // Keep the stress case independent of how many stalls the market art supplies.
            int first=map.Defences.Count;
            for (int x=394;x<426;x+=2)
                foreach (int z in new[]{813,827})
                    map.Defences.Add((Works.Sandbags,new Vector2(x,z),new Vector2(x+2,z),1));
            foreach (int x in new[]{410,412,410})
            {
                var focus=new Vector2(x,820);
                market.Listen(map,focus,Vector2.right,7,false,yard);
                var point=focus+Vector2.right*2;
                var low=point.World(map.Natural(point)+.1f);
                float clear=market.Trace(low).Gain;
                var middle=focus+Vector2.right;
                map.Defences.Add((Works.Sandbags,middle-Vector2.up,middle+Vector2.up,1));
                market.Listen(map,focus,Vector2.right,7,false,yard);
                Require(market.TileCount==81920 && market.PanelCount>96 && market.Trace(low).Gain<clear,
                    "dense market dropped a late sandbag panel");
                CompareRays(market,map);
                map.Defences.RemoveAt(map.Defences.Count-1);
            }
            map.Defences.RemoveRange(first,map.Defences.Count-first);
            foreach (var offset in new[]{10f,1f,.05f,0f,-.25f})
            {
                market.Listen(map,map.Size.Center+new Vector2(offset,offset),Vector2.right,18,false);
                CompareRays(market,map);
            }
        }

        // Compare the glide against fresh direct rays through walls, corners and openings.
        static void CompareRays(FieldAcoustics ear,Battlefield map)
        {
            FieldAcoustics.Path moving=default;
            for (int i=0;i<360;i++)
            {
                float angle=i*Mathf.Deg2Rad;
                var at=ear.Focus+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(i%2==0 ? 24 : 85);
                float y=map.Natural(at)+(i%3==0 ? 4.5f : 1.3f);
                var fresh=ear.Trace(at.World(y));
                ear.Retrace(at,y,ref moving);
                Require(moving.Transmission==fresh.Transmission && moving.Gain==fresh.Gain && moving.Cutoff==fresh.Cutoff,
                    $"Gliding changed direct sound from {at} to {ear.Focus}");
            }
        }

        // Fly an Apache past, set it down and cut its engine. The blades keep the real beat,
        // stand above a tank, thump quietly on the ground and stop with the rotor.
        static void Blades()
        {
            bool paused=AudioListener.pause;
            var fog=(RenderSettings.fog,RenderSettings.fogMode,RenderSettings.fogColor,
                RenderSettings.fogStartDistance,RenderSettings.fogEndDistance);
            var host=new GameObject("Rotor check");
            FieldCamera rig=null;
            try
            {
                AudioListener.pause=false;
                var craft=Laws.AH64E;
                Require(FieldAudio.BladeGain(craft.SourceDb,1)>FieldAudio.BladeGain(craft.SourceDb,0) &&
                    FieldAudio.BladeGain(Laws.Huey.SourceDb,0)>FieldAudio.BladeGain(Laws.Gazelle.SourceDb,0),
                    "rotor level ignored the aircraft or the zoom");
                Require(craft.Spin(1,true,1)==1 && craft.Spin(0,true,.1f) is >0 and <1 && craft.Spin(1,false,.1f) is >0 and <1 && craft.Spin(.1f,false,9)==0,
                    "rotor does not run up and down with its power");
                var game=CheckTerrain.Flat().Duel();
                var lens=host.AddComponent<Camera>();
                lens.enabled=false;
                rig=new FieldCamera(lens,game.Map);
                rig.Center(game.Map.Size.Center);
                var audio=new FieldAudio(game,host.transform);
                var bus=host.GetComponentInChildren<BattleBus>();
                const int rate=48000,frames=rate/Production.TicksPerSecond;
                bus.Configure(rate,frames);
                var block=new float[2*frames];
                var pilot=game.StageCheck(1,Role.Apache,rig.SoundFocus).Leader;
                var group=game.Groups[pilot.Team.Id];
                BattleBus.Channel rotor=null;
                float previous=0;
                (int count,float gain,float pitch) Hear(float seconds)
                {
                    var result=(count:0,gain:0f,pitch:0f);
                    for (int i=0;i<Mathf.RoundToInt(seconds/Skirmish.Step);i++)
                    {
                        game.Tick();
                        audio.Listen(rig,1,0,null,bus.SampleClock/(float)rate);
                        bus.Mix(block,2);
                        var turning=audio.TurningBlades.ToArray();
                        result=turning.Length==0 ? default : (turning.Length,turning[0].Gain,turning[0].Pitch);
                        if (bus.SampleClock<=rate || pilot.Flight.Fuel<=0) continue;
                        Require(result.count==1 && result.gain>0 && (rotor==null || rotor==turning[0]),
                            $"rotor lost or restarted at tick {game.Ticks}: {result.count} voices, gain {result.gain}");
                        // Collective changes by 0.6 dB per tick. Allow another 0.4 for the moving mast.
                        if (previous>0) Require(Mathf.Abs(20*Mathf.Log10(result.gain/previous))<1,
                            $"rotor jumped at tick {game.Ticks}: {previous} to {result.gain}");
                        rotor=turning[0];
                        previous=result.gain;
                    }
                    return result;
                }
                var parked=Hear(1);
                Require(parked.count==1 && parked.gain>0,"powered rotor silent on the ground");
                rotor=audio.TurningBlades.Single();
                previous=parked.gain;
                var goal=pilot.Position+Vector2.right*20;
                Require(game.Move(group,goal),"Apache flight order rejected");
                var hover=Hear(15);
                Require(pilot.Airborne && pilot.Position==goal,"Apache did not settle over its destination");
                Require(hover.count==1 && hover.gain>0 && Mathf.Abs(hover.pitch*19/craft.BeatHz-1)<.02f,
                    $"hovering Apache: {hover.count} rotors, gain {hover.gain}, {hover.pitch*19} beats a second");
                float powered=audio.EngineGain(group.Id);
                float fuel=pilot.Flight.Fuel;
                pilot.Flight.Fuel=0;
                pilot.LosePower(game.Ticks,default);
                var glide=Hear(.4f);
                Require(powered>0 && audio.EngineGain(group.Id)==0 && pilot.Airborne && pilot.Flight.Rotor>0 &&
                    glide.count==1 && glide.gain>0,"the turbine kept running or the blades stopped during autorotation");
                pilot.Flight.Fuel=fuel;
                pilot.Flight.Rotor=0; // Restore power before the ordinary landing check.
                game.Stop(group);
                var idle=Hear(15);
                Require(!pilot.Airborne && pilot.Mobile,"Apache did not land safely");
                Require(idle.count==1 && idle.gain>0 && idle.gain<hover.gain*.5f && Mathf.Abs(idle.pitch-hover.pitch)<.02f,
                    $"flat blades on the ground: {idle.count} rotors, gain {idle.gain} after {hover.gain}, pitch {idle.pitch}");
                pilot.Flight.Fuel=0;
                var slowing=Hear(.4f);
                Require(slowing.count==1 && slowing.pitch<idle.pitch*.9f && slowing.gain<idle.gain,"rotor stopped without running down");
                Require(Hear(3).count==0,"stopped rotor still heard");
            }
            finally
            {
                rig?.Detach();
                AudioListener.pause=paused;
                (RenderSettings.fog,RenderSettings.fogMode,RenderSettings.fogColor,
                    RenderSettings.fogStartDistance,RenderSettings.fogEndDistance)=fog;
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void ListenerResume()
        {
            bool paused=AudioListener.pause;
            float effects=FieldAudio.EffectsVolume;
            var fog=(RenderSettings.fog,RenderSettings.fogMode,RenderSettings.fogColor,
                RenderSettings.fogStartDistance,RenderSettings.fogEndDistance);
            var host=new GameObject("Listener resume");
            FieldCamera rig=null;
            try
            {
                var game=new Skirmish(Vale.Load());
                Market(game.Map);
                var lens=host.AddComponent<Camera>();
                lens.enabled=false;
                rig=new FieldCamera(lens,game.Map);
                var audio=new FieldAudio(game,host.transform);
                var bus=host.GetComponentInChildren<BattleBus>();
                bus.Configure(48000,2400);
                var block=new float[4800];
                void Listen(bool stop,bool mix=true)
                {
                    AudioListener.pause=stop;
                    audio.Listen(rig,1,0,null);
                    if (mix) bus.Mix(block,2);
                }

                game.AudioCheckPair(rig.SoundFocus);
                int end=game.Shells[0].Explosion;
                int start=end-FieldAudio.WarningTicks(1);
                game.AdvanceTicks(start);
                Listen(false);
                int scheduled=audio.Scheduled;
                Listen(true);
                Listen(false);
                Require(audio.ActiveWarnings==2 && audio.Scheduled==scheduled,"shared pause lost or repeated audio");

                game.Tick();
                Listen(true);
                Require(audio.ActiveWarnings==0 && audio.ActiveMachines==0,"local menu kept stale audio");
                Listen(false);
                // A round at the focus still has to travel up to the listener.
                float height=game.Map.Elevation(rig.SoundFocus)+rig.SoundSpan*.9f-game.Shells[0].Landing.y;
                int arrival=Mathf.RoundToInt(FieldAudio.TravelDelay(Mathf.Abs(height))*48000);
                for (int elapsed=2400;elapsed<=arrival;elapsed+=2400)
                {
                    Require(!audio.PlayingSounds.Any(v=>v.Seek==Skirmish.Step),"overhead warning skipped its travel time");
                    bus.Mix(block,2);
                }
                Require(audio.ActiveWarnings==2 && audio.PlayingSounds.Count(v=>v.Seek==Skirmish.Step)==2,
                    "current sounds did not resume at their elapsed time");
                scheduled=audio.Scheduled;
                // The event is still retained at +80 and gone on the next tick.
                for (int i=game.Ticks;i<end+81;i++) game.Tick();
                Listen(true);
                Listen(false);
                Require(game.Shells.Count==0 && audio.ActiveWarnings==0 && audio.ActivePaths==0 && !audio.PlayingSounds.Any() &&
                    audio.Scheduled==scheduled,"expired events replayed on menu close");
                game.AudioCheckPair(rig.SoundFocus);
                game.Tick();
                Listen(false);
                Require(audio.Scheduled==scheduled+2,"new audio lost after menu close");

                // Move through the farmhouse wall during one report. The
                // original voice must clear again without another attack.
                var farm=game.Map.Structures[0];
                var inside=farm.ToWorld(new Vector2(1.5f,-1.8f));
                var outside=farm.ToWorld(new Vector2(1.5f,-4));
                var source=inside.World(game.Map.Natural(farm.Center)+farm.Floor+1.38f);
                audio.Ear=new FieldAcoustics();
                void Move(Vector2 focus,bool mix=true,float span=7)
                {
                    rig.Frame(focus,span);
                    audio.Ear.Listen(game.Map,rig.SoundFocus,rig.SoundRight,rig.SoundSpan,false);
                    Listen(false,mix);
                }
                // The listener crosses the wall before any of these voices start.
                var upper=source+Vector3.up*Structure.Upstairs;
                int paths=audio.ActivePaths;
                game.AudioCheckShot(upper,upper,Weapon.Machinegun);
                game.AudioCheckShot(source,source,Weapon.Machinegun);
                game.AudioCheckShot(source,source,Weapon.Rifle);
                game.AudioCheckShot(upper,upper,Weapon.Autocannon);
                game.AudioCheckShot(source,source,Weapon.Autocannon);
                while (game.Ticks<game.Shots[^1].LandingTick) game.AdvancePoseClock();
                Move(outside,mix:false);
                Require(audio.ActivePaths==paths+2,"coincident reports and impacts did not share one path per floor");
                Move(inside);
                var report=audio.PlayingSounds.Single(v=>v.Sound.Clip.name.StartsWith("Rifle",StringComparison.Ordinal));
                var guns=audio.PlayingSounds.Select(v=>v.Sound).Where(s=>
                    s.Clip.name.StartsWith("Rifle",StringComparison.Ordinal) ||
                    s.Clip.name.StartsWith("Machinegun",StringComparison.Ordinal) ||
                    s.Clip.name.StartsWith("Autocannon",StringComparison.Ordinal)).ToArray();
                Require(guns.Length==5 && guns.Distinct().Count()==5,"missing or repeated weapon report");
                float open=report.Cutoff;
                var pair=audio.PlayingSounds.Where(v=>v.Sound.Clip.name.StartsWith("Machinegun",StringComparison.Ordinal)).ToArray();
                Require(pair.Length==2 && pair.Max(v=>v.Cutoff)==open && pair.Min(v=>v.Cutoff)<open,
                    $"pending layers lost a voice or shared a path across floors: rifle {open:F1} Hz, machine guns "+
                    string.Join(", ",pair.Select(v => $"{v.Sound.Clip.name} {v.Cutoff:F1} Hz")));
                var blasts=audio.PlayingSounds.Where(v=>v.Sound.Clip.name.StartsWith("Burst",StringComparison.Ordinal)).ToArray();
                Require(blasts.Length==2 && blasts.Max(v=>v.Cutoff)==open && blasts.Min(v=>v.Cutoff)<open,
                    "moving the listener put both shell bursts on the ground floor");
                double cursor=report.Cursor;
                scheduled=audio.Scheduled;
                Move(outside);
                Require(report.Cutoff<open,"a moving listener bypassed the wall");
                Require(audio.Scheduled==scheduled,"a camera move replayed a shot");
                Move(inside);
                Require(report.Cutoff==open && report.Cursor>cursor && report.Playing && audio.Scheduled==scheduled,
                    "crossing back lost, restarted or muffled the report");
                cursor=report.Cursor;
                Listen(true);
                Require(report.Cursor==cursor,"shared pause advanced the report");
                Move(inside-rig.SoundRight*3);
                Require(report.Pan>0 && report.Cursor>cursor && audio.Scheduled==scheduled,
                    "resumed on the old side or restarted the report");

                // Compare a zoom through the wall with a fresh approach at that same zoom.
                Move(outside,mix:false,span:28);
                float close=report.Cutoff;
                Move(outside,mix:false,span:42);
                float zoomed=report.Cutoff;
                Move(inside,mix:false,span:42);
                Move(outside,mix:false,span:42);
                Require(zoomed!=close && report.Cutoff==zoomed && audio.Scheduled==scheduled,
                    "zoom changed the wall path or restarted a report");
                Move(outside);
                float intact=report.Cutoff;
                farm.Integrity=.2f;
                Move(outside);
                float damaged=report.Cutoff;
                scheduled=audio.Scheduled;
                farm.Integrity=0;
                Move(outside);
                Require(intact<damaged && damaged<report.Cutoff,"a stationary listener kept the old wall");
                Require(audio.Scheduled==scheduled+1,"the roof hit the ground as the wall split");
                Move(inside,mix:false);
                Require(audio.Scheduled==scheduled+1,"moving the listener replayed the collapse");
                // Drain both the falling house and the earlier pair of shells.
                for (int i=0;i<100;i++) game.AdvancePoseClock();
                Move(inside);

                // Cross the centreline during propagation, before the first audible block.
                var middle=new Vector2(FieldSize.Standard.Width/2,FieldSize.Standard.Height/2);
                var far=(middle+rig.North*52).World(1);
                game.AudioCheckShot(far,far,Weapon.Marksman);
                game.AdvancePoseClock();
                Move(middle-rig.SoundRight*3);
                bool Distant(BattleBus.Voice v) => v.Sound.Clip.name.StartsWith("Marksman",StringComparison.Ordinal);
                Require(!audio.PlayingSounds.Any(Distant),"distant report skipped its propagation delay");
                scheduled=audio.Scheduled;
                Move(middle+rig.SoundRight*3);
                Require(!audio.PlayingSounds.Any(Distant),"the first 25 metres of a distant report arrived early");
                bus.Mix(block,2);
                bus.Mix(block,2);
                Require(audio.PlayingSounds.Single(Distant).Pan<0 && audio.Scheduled==scheduled,
                    "delayed report arrived on the old side or repeated after a move");

                game.AdvancePoseClock();
                Move(middle); // Drain the marksman landing before counting the next launch.
                var across=rig.SoundRight*25;
                game.AudioCheckShot((middle-across).World(1),(middle+across).World(1),Weapon.Launcher);
                var flight=game.Shots[^1];
                int requested=audio.Requested;
                game.AdvancePoseClock();
                Move(middle);
                Require(audio.Requested==requested+1,"launcher scheduled a pass on its predicted path");
                while (game.Ticks<flight.LandingTick-2) game.AdvancePoseClock();
                Move(middle);
                Require(audio.PlayingSounds.Any(v=>v.Sound.Clip.name.StartsWith("Trail",StringComparison.Ordinal)),
                    "a late frame waited a second time for the already visible crossing");
                requested=audio.Requested;
                game.AdvancePoseClock();
                Move(middle+rig.SoundRight*18);
                Require(audio.Requested==requested,"moving ahead of a passing rocket repeated its trail");

                var radio=host.GetComponentsInChildren<AudioSource>()
                    .Single(s=>!s.ignoreListenerPause && !s.GetComponent<BattleBus>());
                AudioClip Dispatch(DeskUpdate update,float offset)
                {
                    radio.Stop();
                    radio.clip=null;
                    audio.Report(update,rig.SoundFocus+rig.SoundRight*offset);
                    Listen(false);
                    return radio.clip;
                }
                game.OwnDesk.Reported+=audio.Report;
                game.OwnDesk.LogAt(game.Ticks,DeskUpdate.Info,"Update",true,middle);
                Listen(false);
                Require(!radio.clip,"a log line keyed the radio");
                float offscreen=rig.SoundSpan*Mathf.Max(1,lens.aspect);
                Require(!Dispatch(DeskUpdate.UnderFire,0) && !Dispatch(DeskUpdate.ManDown,0),
                    "a visible squad keyed a warning");
                Require(Dispatch(DeskUpdate.UnderFire,offscreen)?.name=="RadioUnderFire" && radio.panStereo>0,
                    "missed a warning from beyond the right edge");
                game.OwnDesk.LogAt(game.Ticks,DeskUpdate.SiteOverrun,"Overrun",true,rig.SoundFocus);
                Require(Dispatch(DeskUpdate.UnderFire,offscreen)?.name=="RadioUnderFire" && radio.pitch<1 && radio.panStereo==0,
                    "a local warning displaced the site being overrun");
                audio.Report(DeskUpdate.ManDown,rig.SoundFocus-rig.SoundRight*offscreen);
                Require(Dispatch(DeskUpdate.UnderFire,offscreen)?.name=="RadioManDown" && radio.panStereo<0 && radio.pitch==1,
                    "lesser update blocked a casualty or used the wrong side");
                Require(!Dispatch(DeskUpdate.ManDown,offscreen),"a second casualty repeated the warning");
                Require(Dispatch(DeskUpdate.UnderFire,offscreen+CommandPost.FightReach)?.name=="RadioUnderFire",
                    "another fight was hushed by this one");
                game.OwnDesk.LogAt(game.Ticks,DeskUpdate.SiteLost,"Lost",true,rig.SoundFocus);
                Require(Dispatch(DeskUpdate.SiteOverrun,offscreen)?.name=="RadioTownLost" && radio.pitch>1,
                    "a lost site did not break through the casualty warning");
                Require(Dispatch(DeskUpdate.TownLost,0)?.name=="RadioTownLost" && radio.pitch==1,"a lost town went unheard");
                Require(!Dispatch(DeskUpdate.SiteLost,offscreen),"a lesser alert interrupted a town loss");
                game.OwnDesk.LogAt(game.Ticks,DeskUpdate.HeadquartersLost,"HQ",true,rig.SoundFocus-rig.SoundRight*offscreen);
                Require(Dispatch(DeskUpdate.TownLost,0)?.name=="RadioTownLost" && radio.pitch<1 && radio.panStereo<0,
                    "a town displaced the headquarters deadline");
                game.OwnDesk.Reported-=audio.Report;
                Require(Dispatch(DeskUpdate.Received,30)?.name=="RadioReceived" && radio.panStereo>0 && radio.pitch==1,
                    "alert cooldown muted the squad's answer or lost its direction");
                Require(Dispatch(DeskUpdate.Refused,0)?.name=="RadioRefused","a refusal sounded like receipt");
                radio.Stop();
                radio.clip=null;
                audio.Report(DeskUpdate.Built,middle);
                game.AdvancePoseClock();
                Listen(true);
                Listen(false);
                Require(!radio.clip,"heard a stale completion after returning to the field");

                Require(!FieldAudio.SignalExpired(DeskUpdate.HeadquartersLost,4) && !FieldAudio.SignalExpired(DeskUpdate.TownLost,4)
                    && FieldAudio.SignalExpired(DeskUpdate.SiteLost,4) && FieldAudio.SignalExpired(DeskUpdate.Received,2)
                    && !FieldAudio.SignalExpired(DeskUpdate.ManDown,2),"the headset expired a loss or saved stale news");
                float volume=SquadVoices.Volume;
                var voices=new SquadVoices(game,bus,new VoiceBank("",null));
                try
                {
                    SquadVoices.Volume=1;
                    audio.Voices=voices;
                    // A key press without words still has a carrier and a squelch tail.
                    foreach (var loss in new[]{DeskUpdate.TownLost,DeskUpdate.HeadquartersLost})
                    {
                        bus.Net.Key(new RadioSet.Station(Array.Empty<float>(),0,Faction.Union,RadioSet.Mount.Handset,22,0,0,1));
                        Require(!Dispatch(loss,0),"loss played over an open channel");
                        for (int i=0;i<20 && bus.Net.Open;i++)
                        {
                            voices.Update(false,.05f);
                            Listen(false);
                            Require(!radio.clip,"loss cut across the end of a call");
                        }
                        voices.Update(false,.05f);
                        Listen(false);
                        Require(radio.clip?.name=="RadioTownLost" && radio.pitch==(loss==DeskUpdate.TownLost ? 1 : .75f),"loss did not follow the release");
                    }
                }
                finally
                {
                    radio.Stop();
                    audio.Voices=null;
                    voices.Dispose();
                    SquadVoices.Volume=volume;
                }

                // Finish the crossing above. Keep both launches well ahead
                // of the public incoming warning, with the same listener.
                game.AdvancePoseClock();
                Move(middle);
                var rack=game.StageCheck(-1,Role.Katyusha,middle);
                var muzzle=middle.World(game.Map.Natural(middle)+6);
                var target=middle+rig.SoundRight*320;
                void Fire(bool witnessed)
                {
                    game.AdvancePoseClock();
                    game.QueueShell(rack,new FireMission { Effect=true },muzzle,target,140,witnessed,true);
                    Move(middle);
                }
                requested=audio.Requested;
                Fire(false);
                Require(audio.Requested==requested,"an unseen rocket rack announced its launch");
                Fire(true);
                Move(middle);
                Require(audio.Requested==requested+1 &&
                    audio.PlayingSounds.Count(v=>v.Sound.Clip.name.StartsWith("Rocket",StringComparison.Ordinal))==1,
                    "a witnessed rocket launch lost or repeated its motor");

                // Both enemy approaches must stay anonymous, even the one
                // whose motor was visible. Our own aim can carry a distinct dive.
                var badger=game.StageCheck(1,Role.Badger,middle);
                game.AdvancePoseClock();
                var round=game.QueueShell(badger,new FireMission { Effect=true },muzzle,target,140,true,false);
                Move(middle);
                while (game.Ticks<round.Explosion-FieldAudio.WarningTicks(1)) game.AdvancePoseClock();
                Move(target);
                for (int i=0;i<13;i++) bus.Mix(block,2);
                Require(audio.PlayingSounds.Count(v=>v.Sound.Clip.name.StartsWith("MortarIncoming",StringComparison.Ordinal) &&
                    v.Pan==0)>=2 && audio.PlayingSounds.Single(v=>v.Sound.Clip==FieldFoley.Dive(Role.Badger).clip).Pan<0 &&
                    !audio.PlayingSounds.Any(v=>v.Sound.Clip==FieldFoley.Dive(Role.Katyusha).clip),
                    "a battery warning identified an unseen approach or lost a known dive");

                while (game.Ticks<=round.Explosion) game.AdvancePoseClock();
                var rifleman=game.StageCheck(1,Role.Line,middle).Leader;
                var other=game.StageCheck(-1,Role.Line,rifleman.Position).Leader;
                Move(rifleman.Position);
                // A visible belt gun can be outside the reach of hand contacts.
                static float Belt(float metres,float span) => FieldAudio.ReloadMix(span,metres,true,
                    FieldFoley.ReloadCoverage(metres*metres,span));
                Require(Belt(1,7)==0 && Belt(1,14)>0 && Belt(12,7)>0 && Belt(18,7)>0 &&
                    Belt(24,7)==FieldAudio.ReloadMix(7,24,true,0) && Belt(24,7)>0 && Belt(32,7)==0,
                    "a hand reload doubled up close or silenced the belt beyond contact range");
                var feed=Magazine.Size(Role.Line,false);
                int ready=rifleman.PersonalFeed.Reload(game.Ticks,feed,false);
                other.PersonalFeed.Reload(game.Ticks,feed,false);
                requested=audio.Requested;
                while (game.Ticks<ready-6) game.AdvancePoseClock();
                ulong state=game.StateHash();
                uint lan=game.LanFingerprint();
                Move(rifleman.Position);
                Move(rifleman.Position);
                Require(audio.Requested==requested+1 && state==game.StateHash() && lan==game.LanFingerprint(),
                    "a reload repeated, exposed the other feed or changed the match");
                rifleman.PersonalFeed.Advance(game.Ticks,0,feed);
                while (game.Ticks<ready) game.AdvancePoseClock();
                Move(rifleman.Position);
                Require(audio.Requested==requested+1,"a dry magazine closed on a phantom round");
                rifleman.PersonalFeed.Advance(game.Ticks,feed.capacity,feed);
                while (game.Ticks<rifleman.PersonalFeed.ReloadUntil-2) game.AdvancePoseClock();
                Move(rifleman.Position);
                Require(audio.Requested==requested+2 && audio.PlayingSounds.Any(v=>v.Sound.Clip.name.StartsWith("Bolt",StringComparison.Ordinal)),
                    "replenishing the magazine did not bring back its action");

                // Both reports and both impacts, but only one round reaches the ear.
                requested=audio.Requested;
                var ear=rig.SoundFocus.World(audio.Ear.Height);
                var reach=rig.SoundRight.World(0)*10;
                game.AudioCheckShot(ear-reach*2,ear-reach,Weapon.Rifle);
                game.AudioCheckShot(ear-reach*2,ear+reach,Weapon.Rifle);
                while (game.Ticks<game.Shots[^1].LandingTick) game.AdvancePoseClock();
                Move(rifleman.Position);
                Require(audio.Requested==requested+5,"a short strike swept past the ear or the passing round went missing");

                farm.Integrity=1;
                Move(farm.Center);
                int sill=Enumerable.Range(0,32).First(farm.HasSill);
                var window=farm.Port(sill).World(farm.Foundation+farm.Floor+farm.Storey(sill)+1.38f);
                for (int i=0;i<2;i++)
                {
                    requested=audio.Requested;
                    farm.StrikeWall(window,.19f,game.Ticks);
                    Move(farm.Center);
                    Require(farm.WindowLost(sill) && audio.Requested==requested+2,"missing pane break or falling glass");
                    farm.StrikeWall(window,.19f,game.Ticks);
                    Move(farm.Center);
                    Require(audio.Requested==requested+2,"broken pane played twice");
                    farm.Integrity=1;
                    Move(farm.Center);
                }
                requested=audio.Requested;
                farm.Integrity=0;
                Move(farm.Center);
                Move(farm.Center);
                Require(audio.Requested==requested+1,"repaired wall did not break exactly once");
                int landing=Mathf.CeilToInt(Mathf.Sqrt(2*farm.Height/9.81f)/Skirmish.Step);
                for (int i=1;i<landing;i++) game.AdvancePoseClock();
                Move(farm.Center);
                Require(audio.Requested==requested+2,"the house landed before its roof reached the ground");
                game.AdvancePoseClock();
                Move(farm.Center);
                Require(audio.Requested==requested+4,"missing roof and ground impact");
                for (int i=0;i<60;i++) game.AdvancePoseClock();
                Move(farm.Center);
                Move(farm.Center);
                Require(audio.Requested==requested+8,"missing or repeated falling debris");
                Slabs(farm,game.Map);

                Wrecks(game,rig,audio);
                SmokeScreen(game,rig,audio);
                Glances(rig,audio);
            }
            finally
            {
                rig?.Detach();
                AudioListener.pause=paused;
                FieldAudio.EffectsVolume=effects;
                (RenderSettings.fog,RenderSettings.fogMode,RenderSettings.fogColor,
                    RenderSettings.fogStartDistance,RenderSettings.fogEndDistance)=fog;
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void Glances(FieldCamera rig,FieldAudio audio)
        {
            var cues=audio.LastCues;
            foreach (byte bore in new byte[]{30,120})
            {
                var weapon=bore==30 ? Weapon.Autocannon : Weapon.Cannon;
                var leg=rig.SoundRight.World(0)*12;
                var at=rig.SoundFocus.World(1);
                var hit=new Shot(at-Vector3.forward,at,1,20,true,true,weapon,Strike.Armor,caliber:bore);
                int first=cues.Count;
                audio.Landed(rig,new Shot(hit,leg,false),0,1);
                Require(cues.Count==first+2,"a glancing round burst or lost its reflected leg");
                var clang=cues[first];
                var zing=cues[first+1];
                Require(clang.Sound=="Clank" && zing.Sound=="Ricochet" && zing.Delay>clang.Delay &&
                    zing.Segment==leg.Ground() && zing.EndPan>zing.Pan && clang.At==at.Ground() && clang.Pan==clang.EndPan &&
                    clang.Gain>zing.Gain && zing.Gain>0,"grazing armour lost its stationary clang or travelling whine");

                audio.Landed(rig,new Shot(hit,default,true),0,1);
                Require(cues.Count==first+3 && cues[first+2].Sound=="Clank","a hidden exit gave away its direction");
                var far=new Shot(at,at+Vector3.forward*100,1,20,true,true,weapon,Strike.Armor,caliber:bore);
                audio.Landed(rig,new Shot(far,leg,false),0,1);
                var distant=cues[^1];
                Require(distant.Sound=="Ricochet" && distant.Gain<zing.Gain && Mathf.Approximately(distant.Gain/zing.Gain,
                    FieldAudio.RangeGain(distant.Distance)/FieldAudio.RangeGain(zing.Distance)),
                    "ricochet lost range attenuation or applied it twice");
            }
        }

        static void BrokenCover()
        {
            var layout=CheckTerrain.Flat();
            var props=Vale.Load(District.Foundry).props;
            var wall=Array.Find(props,p=>p.variety=="CourtWall");
            var rail=Array.Find(props,p=>p.model=="SplitRail");
            wall.x=230; wall.z=211;
            rail.x=190; rail.z=211;
            layout.props=new[]{new Vale.Prop { model="Farm",x=210,z=211,size=1,radius=10 },wall,rail};
            var game=layout.Duel();
            var farm=game.Map.Structures.First(b=>b.Model=="Farm");
            using var stage=new CheckView(game,farm.Center.World(farm.Foundation+farm.Height*.5f),54);
            var lens=new GameObject("Listener").AddComponent<Camera>();
            lens.enabled=false;
            lens.transform.SetParent(stage.Root,false);
            var rig=new FieldCamera(lens,game.Map);
            bool paused=AudioListener.pause;
            try
            {
                AudioListener.pause=false;
                rig.Center(farm.Center);
                // As a battle loads: without it the ground has no walls and rails to break, and the sound finds no view to hear a slab in.
                foreach (var _ in stage.View.Build(null)) { }
                var audio=new FieldAudio(game,stage.Root);
                void Frame(int ticks=1)
                {
                    stage.Frame(ticks);
                    audio.Listen(rig,1,1,null,game.Ticks*Skirmish.Step);
                }
                Frame();
                Require(game.Map.Flatten(wall,Vector2.up,1,game.Ticks+1) && game.Map.Flatten(rail,Vector2.up,1,game.Ticks+1),
                    "the court wall or timber rail could not be flattened");
                Frame();
                FlattenedCues(audio,wall,rail);
                Frame();
                Require(!audio.LastCues.Any(c=>c.Sound is "Chip" or "Loose" or "Timber"),"flattened cover broke twice");

                farm.Integrity=.49f;
                Frame();
                for (int i=0;i<200 && stage.View.FirstBreak(farm).planning;i++) Frame(0);
                var (start,pieces,planning)=stage.View.FirstBreak(farm);
                Require(!planning && start>=0 && pieces is { Count:>0 },"the first break never supplied visible pieces");
                var hits=new (float time,Vector2 at)[12];
                int count=FieldAudio.Landings(farm,pieces,hits);
                Require(count>0,"no substantial piece fell at the first break");
                int heard=0;
                while (true)
                {
                    float now=game.Ticks+1;
                    foreach (var cue in audio.LastCues)
                    {
                        Require(cue.Sound!="Collapse","a part of the farm brought the whole house down");
                        if (cue.Sound is not ("Brick" or "Loose" or "Timber" or "Plate")) continue;
                        Require(hits.Take(count).Any(h=>h.at==cue.At && Mathf.Ceil(start.Value+h.time/Skirmish.Step)==now),
                            "partial break missed its slab or landed on the wrong frame");
                        heard++;
                    }
                    if (now>start.Value+hits[count-1].time/Skirmish.Step+1) break;
                    Frame();
                }
                Require(heard==count,"the first break lost or repeated a slab");
            }
            finally { rig.Detach(); AudioListener.pause=paused; }
        }

        // A bomb on a roof is a bomb plus that roof. It is the same bomb whether or not anyone saw the tube,
        // and one that finds the hole goes off in the room.
        static void RoofHits()
        {
            bool paused=AudioListener.pause;
            var host=new GameObject("Roof hits");
            FieldCamera rig=null;
            try
            {
                AudioListener.pause=false;
                var game=new Skirmish(Vale.Load(District.Foundry));
                var farm=game.Map.Structures.First(b=>b.Model=="Farm" && !b.HasTerrace);
                var lens=host.AddComponent<Camera>();
                lens.enabled=false;
                rig=new FieldCamera(lens,game.Map);
                rig.Frame(farm.Center,FieldCamera.Opening);
                var audio=new FieldAudio(game,host.transform) { Ear=new FieldAcoustics() };
                var bus=host.GetComponentInChildren<BattleBus>();
                bus.Configure(48000,2400);
                var block=new float[4800];
                var tube=farm.Center+Vector2.right*200;
                void Listen(System.Action change=null)
                {
                    game.AdvancePoseClock();
                    change?.Invoke();
                    audio.Ear.Listen(game.Map,rig.SoundFocus,rig.SoundRight,rig.SoundSpan,false);
                    audio.Listen(rig,1,0,null);
                    bus.Mix(block,2);
                }
                (FieldAudio.Heard[] cues,string[] clips) Hit(Vector3 landing,bool launch,Role source=Role.Mortar)
                {
                    var round=new Shell(tube.World(1),landing,-1,game.Ticks+1,40,launch,true,false,++game.nextAudioId,source:source);
                    game.shells.Add(round);
                    var cues=new System.Collections.Generic.List<FieldAudio.Heard>();
                    var clips=new System.Collections.Generic.HashSet<string>();
                    // Four seconds outlast the longest slide and drop from any eave.
                    while (game.Ticks<round.Explosion+80)
                    {
                        Listen();
                        if (game.Ticks<round.Explosion) continue;
                        cues.AddRange(audio.LastCues.Where(c=>c.Gain>0));
                        foreach (var v in audio.PlayingSounds)
                            clips.Add(v.Sound.Clip.name.TrimEnd('0','1','2','3','4','5','6','7','8','9').Replace("Far",""));
                    }
                    return (cues.ToArray(),clips.ToArray());
                }
                bool Sighted(Person p)
                {
                    var seen=new System.Collections.Generic.List<VisibleEnemy>();
                    game.VisibleEnemies(1,seen);
                    return seen.Any(e=>e.Key==p.Key);
                }
                int Count(FieldAudio.Heard[] cues,string sound) => cues.Count(c=>c.Sound==sound);

                var at=farm.ToWorld(new Vector2(-1.3f,-1.4f));
                var top=game.ShellLanding(at,out var struck);
                Require(struck==farm && FieldAudio.OnRoof(farm,top.y),"the bomb never met the farm's roof");
                foreach (bool launch in new[]{true,false})
                {
                    var (cues,clips)=Hit(top,launch);
                    var burst=cues.Single(c=>c.Sound is "MortarBlast" or "RocketHit");
                    Require(burst.Charge==BlastCharge.Mortar && burst.Debris=="Brick" && burst.Path.Room==null && clips.Contains("MortarLight"),
                        $"launch seen {launch}: the burst on the tiles was {burst.Sound} over {burst.Debris}, playing {string.Join(" ",clips)}");
                    Require(Count(cues,"Brick")==1 && Count(cues,"MasonrySlide")==1 && Count(cues,"MasonryScatter")==1 && !clips.Contains("Grit"),
                        "the tiles did not break, slide and land once, or fell as earth: "+string.Join(" ",clips));
                    var landing=cues.Single(c=>c.Sound=="MasonryScatter");
                    Require(!farm.Contains(landing.At) && farm.Contains(landing.At,1),"the tiles did not drop from the eaves");
                }
                var rocket=Hit(top,true,Role.Katyusha);
                Require(rocket.cues.Single(c=>c.Sound is "MortarBlast" or "RocketHit").Debris=="Brick" && Count(rocket.cues,"MasonryScatter")==1 && !rocket.clips.Contains("Grit"),
                    "a rocket on the same roof answered differently");

                farm.BuiltBy=-1;
                var secret=Hit(top,true);
                farm.BuiltBy=0;
                Require(secret.cues.Single(c=>c.Sound=="MortarBlast").Debris==null && Count(secret.cues,"Brick")+Count(secret.cues,"MasonryScatter")==0,
                    "the sound of a burst gave away works nobody had found");

                var room=Hit(at.World(farm.Foundation+farm.Floor),true);
                var inside=room.cues.Single(c=>c.Sound is "MortarBlast" or "RocketHit");
                Require(inside.Path.Room==farm && inside.Scale<1 && Count(room.cues,"Pressure")==1 && Count(room.cues,"MasonrySlide")==0,
                    "a bomb through the hole went off on the roof");

                var open=Enumerable.Range(0,16).Select(i=>farm.Center+new Vector2(Mathf.Cos(i*.3927f),Mathf.Sin(i*.3927f))*17)
                    .First(q=>game.Map.StructureAt(q,2)==null);
                var ground=Hit(open.World(game.Map.Natural(open)),true);
                Require(ground.cues.Single(c=>c.Sound is "MortarBlast" or "RocketHit").Debris==null && ground.clips.Contains("Grit") && Count(ground.cues,"MasonryScatter")==0,
                    "a bomb beside the farm broke its roof or threw no earth");
                var drone=Hit(open.World(game.Map.Natural(open)),true,Role.Drone);
                Require(drone.clips.Contains("MortarLight") && !drone.clips.Contains("MortarBlast"),"a drone was heavier than a mortar bomb");

                // A vehicle answers only the side that can see it. The rules hold a hidden one's landing down on the ground.
                var tank=game.StageCheck(1,Role.Tank,open).Leader;
                tank.Position=open;
                var steel=Hit(open.World(game.Map.Natural(open)+2),true);
                Require(steel.cues.Single(c=>c.Sound=="MortarBlast").Debris=="Plate" && Count(steel.cues,"Clank")==1 && !steel.clips.Contains("Grit"),
                    "a bomb on our tank fell on earth: "+string.Join(" ",steel.clips));
                tank.Position=open+Vector2.right*60;
                var foe=game.StageCheck(-1,Role.Tank,open).Leader;
                foe.Position=open;
                Require(!Sighted(foe),"the hidden tank was in sight");
                var masked=Hit(open.World(game.Map.Natural(open)),true);
                Require(masked.cues.Single(c=>c.Sound=="MortarBlast").Debris==null && Count(masked.cues,"Clank")==0,
                    "the sound of a burst gave away a hidden tank");

                // The belt is heard coming off once, and a deck once when it lands.
                rig.Frame(tank.Position,FieldCamera.Opening);
                FieldAudio.Heard[] After(System.Action change)
                {
                    Listen();
                    var cues=new System.Collections.Generic.List<FieldAudio.Heard>();
                    for (int i=0;i<60;i++) { Listen(i==0 ? change : null); cues.AddRange(audio.LastCues.Where(c=>c.Gain>0)); }
                    return cues.ToArray();
                }
                // A shell breaks the wall it hits, and the pieces reach the foot when they have fallen that far.
                rig.Frame(farm.Center,FieldCamera.Opening);
                const float high=2.2f;
                var gate=farm.ToWorld(new Vector2(0,-60)).World(farm.Foundation+high);
                var struckAt=ShotPath.First(game.Map,gate,farm.Center.World(gate.y),false,new(){farm});
                Require(struckAt.Wall==farm,"the shell missed the farm");
                Shot Shell(Weapon weapon) => new(gate,struckAt.Point,1,game.Ticks,false,true,weapon,Strike.Wall,wallId:farm.Id,blastRound:weapon==Weapon.Cannon,path:struckAt);
                float Broken(Weapon weapon)
                {
                    var shot=Shell(weapon);
                    var cues=After(()=> { game.AllShots.Add(shot); if (!ReferenceEquals(game.AllShots,game.Picture(1).Shots)) game.Picture(1).Shots.Add(shot); });
                    var fallen=cues.Where(c=>c.Sound=="MasonryScatter").ToArray();
                    Require(Count(cues,"Burst")==(weapon==Weapon.Autocannon ? 0 : 1) && fallen.Length==(weapon==Weapon.Autocannon ? 0 : 1) &&
                        fallen.All(c=>!farm.Contains(c.At) && (c.At-struckAt.Point.Ground()).magnitude<1),$"a {weapon} hit on the wall let its masonry fall {fallen.Length} times or somewhere else");
                    return cues.Where(c=>c.Sound=="Brick").Max(c=>c.Gain);
                }
                Require(Broken(Weapon.Cannon)>Broken(Weapon.Autocannon) && Broken(Weapon.Launcher)>0,"a tank shell broke the wall more quietly than an autocannon");
                rig.Frame(tank.Position,FieldCamera.Opening);
                Require(Count(After(()=>game.StopDrive(tank,HullPart.LeftTrack)),"Clank")==2,"a broken track made no sound, or kept on");
                var span=game.Map.Bridges.First(b=>b.Open);
                rig.Frame(span.Center,FieldCamera.Opening);
                var sapper=game.StageCheck(1,Role.Line,span.Center+span.Axis*30).Leader;
                Require(Count(After(()=>
                {
                    (span.Charge,span.Demolitionist,span.Fuse)=(span.Center.World(span.Height(span.Center)),sapper,game.Ticks);
                    game.StepBridge();
                }),"Collapse")==1 && span.Ruined,"a bridge fell in silence or more than once");
            }
            finally
            {
                rig?.Detach();
                AudioListener.pause=paused;
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void FlattenedCues(FieldAudio audio,Vale.Prop wall,Vale.Prop rail)
        {
            void Once(string name,Vale.Prop p) => Require(audio.LastCues.Count(c=>c.Sound==name &&
                c.At==Battlefield.Run(p).at && c.Gain>0)==1,"missing or misplaced "+name+" at flattened cover");
            Once("Chip",wall);
            Once("Loose",wall);
            Once("Timber",rail);
        }

        static void Wrecks(Skirmish game,FieldCamera rig,FieldAudio audio)
        {
            var at=game.Teams(1)[0].Leader.Position;
            int start=game.Ticks, before=audio.Scheduled;
            int Heard(int offset,float speed=1)
            {
                while (game.Ticks<start+offset) game.AdvancePoseClock();
                audio.Listen(rig,speed,0,null);
                return audio.Scheduled-before;
            }
            int Count(string sound) => audio.LastCues.Count(c=>c.Sound==sound && c.Gain>0);
            void Strike(Person hull,Weapon weapon)
            {
                game.AdvancePoseClock();
                start=game.Ticks;
                before=audio.Scheduled;
                hull.Wound(false,start,hull.Team.Durability);
                hull.ImpactWeapon=weapon;
                hull.LoadedSideLoss=true;
            }
            Strike(game.StageCheck(1,Role.Tank,at).Leader,Weapon.Autocannon);
            Heard(0);
            Require(Count("Flare")+Count("MortarBlast")+Count("Pressure")==0,"a stopped hull exploded");
            int rung=Count("Armour");
            Heard(1);
            Require(rung+Count("Armour")==1,"a hull was lost without a sound");
            Heard(180);
            Require(Count("Flare")+Count("MortarBlast")+Count("Pressure")+Count("Armour")==0,"a stopped hull exploded later");
            Strike(game.StageCheck(1,Role.Tank,at).Leader,Weapon.Launcher);
            Require(Heard(0)==2 && Count("MortarBlast")==1 && Count("Flare")==1,"panelled tank lost its initial blast");
            Heard(12);
            Require(Count("Vent")==1 && Count("Flare")==1,"blow-out panel opened without a roar");
            Heard(180);
            Require(Count("Vent")==2 && Count("Flare")==2 && Count("MortarBlast")==0,"rounds did not vent separately");

            // The fuel of one truck goes up in a ball, of another it only catches fire.
            Person Truck(bool slow) => Enumerable.Range(0,64).Select(_=>game.StageCheck(1,Role.Hauler,at).Leader).First(p=>
                FieldEffects.Slow(FieldEffects.Aboard.Fuel,FieldView.WreckOf(p.Team.Vehicle.Build,Weapon.Cannon,true,p.Key).seed)==slow);
            Strike(Truck(false),Weapon.Cannon);
            Require(Heard(0)==2 && Count("Pressure")==1 && Count("Flare")==1,"truck lost its fuel fire");
            Heard(180);
            Require(Count("Vent")==0 && Count("MortarBlast")==0,"truck cooked off ammunition");
            Strike(Truck(true),Weapon.Cannon);
            Heard(0);
            Require(Count("Pressure")+Count("Flare")==0,"a truck that only caught fire went up in a ball");
            Heard(180);
            Require(Count("Vent")==1 && Count("Flare")+Count("MortarBlast")==0,"a truck caught fire without a sound, or cooked off ammunition");

            var tank=Enumerable.Range(0,8).Select(_=>game.StageCheck(-1,Role.Tank,at).Leader)
                .First(p=>FieldView.WreckOf(p.Team.Vehicle.Build,Weapon.Launcher,true,p.Key).thrown);
            Strike(tank,Weapon.Launcher);
            game.RecordWrecks();
            Require(game.WitnessedLoss(tank.Key,start),"no witness for the turret test");
            float seed=FieldView.WreckOf(tank.Team.Vehicle.Build,tank.ImpactWeapon,true,tank.Key).seed;
            float fuse=FieldEffects.TossAt(seed);
            int blast=Mathf.CeilToInt(fuse/Skirmish.Step);
            int down=Mathf.CeilToInt((fuse+FieldEffects.TossFlight(seed))/Skirmish.Step);
            Require(Heard(0)==1 && Count("Flare")==1 && Heard(blast-1,4)==4 && Count("Vent")==3,
                "hatches did not catch fire before the magazine went up");
            Heard(blast,4);
            Require(Count("MortarBlast")==1 && Count("Flare")==1,"turret blast out of time");
            Heard(down-1);
            Require(Count("Pressure")+Count("Plate")+Count("Crash")==0,"turret struck early");
            Heard(down);
            Require(Count("Pressure")==1,"missing thud at first turret contact");
            int plate=Count("Plate"), crash=Count("Crash");
            int landed=Heard(down+1);
            Require(crash+Count("Crash")==1 && plate+Count("Plate")==1 && Count("Pressure")==0 && Heard(down+1)==landed,
                "turret struck late or twice");
            Heard(210);

            // A belly landing can break the gear without igniting fuel. The rules
            // already put the hull at rest, but the bang belongs where it touched.
            var pilot=game.StageCheck(1,Role.Apache,at+Vector2.right*9).Leader;
            Strike(pilot,Weapon.Autocannon);
            pilot.Flight.VerticalSpeed=-2*Laws.GearLimit;
            pilot.Flight.Skid=12;
            pilot.Flight.Slid=pilot.Position-at;
            Heard(0);
            Require(Count("Crash")==1 && Count("Plate")==1 && Count("Flare")==0 &&
                audio.LastCues.Single(c=>c.Sound=="Crash").At==at,"crashed at the end of the skid or ignited a stopped hull");
            Heard(40);
            Require(Count("Crash")==0 && audio.LastCues.Any(c=>(c.Sound is "Grit" or "Clank") && c.At.x>at.x && c.At.x<pilot.Position.x),
                "missing moving scrape between first contact and rest");
            Require(Heard(100)==Heard(101) && audio.LastCues.Count==0,"skid continued after the wreck stopped");

            var glide=game.StageCheck(1,Role.Apache,at).Leader;
            float floor=game.Map.Natural(at);
            glide.Flight.SetLevel(floor+10,floor);
            glide.Flight.Fuel=0;
            glide.LosePower(game.Ticks,default);
            Heard(102);
            Require(Count("Thud")==0,"glide hit the ground while still aloft");
            glide.Flight.VerticalSpeed=-Laws.GearLimit;
            glide.Flight.SetLevel(floor,floor);
            Heard(103);
            Require(Count("Thud")==1 && Count("Crash")==0 && Count("Flare")==0,"a controlled touchdown crashed or went silent");
            Heard(104);
            Require(Count("Thud")==0,"glide touched down twice");

            void Flatten(Vector2 point)
            {
                game.Map.Fence(Works.Sandbags,point-Vector2.right*2,point+Vector2.right*2);
                game.Map.Crush(point,Vector2.up,Vector2.one,Vector2.up,game.Ticks);
            }
            Flatten(at);
            Flatten(game.Map.Size.Mirror(at));
            Heard(105);
            Require(Count("Thud")==1 && (audio.LastCues.Single(c=>c.Sound=="Thud").At-at).magnitude<=1,
                "lost a visible wall or heard an unseen breach");
            Heard(106);
            Require(Count("Thud")==0,"old sandbags fell twice");

            // A local menu hides a live match. The later jets must not play on return.
            Strike(game.StageCheck(1,Role.Tank,at).Leader,Weapon.Cannon);
            int opening=Heard(12);
            Require(Count("Vent")==1,"missing first vent");
            AudioListener.pause=true;
            Heard(180);
            AudioListener.pause=false;
            Require(Heard(180)==opening,"returning to an old wreck replayed its fire");
        }

        static void SmokeScreen(Skirmish game,FieldCamera rig,FieldAudio audio)
        {
            var hull=game.StageCheck(1,Role.Tank,rig.SoundFocus).Leader;
            var point=hull.Position.World(game.Map.Natural(hull.Position)+2);
            var round=new Grenade(point,point+Vector3.right*10,1,game.Ticks,smokeTube:-1);
            game.SmokeThrows.Add((hull,round));
            game.SmokeThrows.Add((hull,new Grenade(point,round.Landing,1,round.Tick,smokeTube:2)));
            game.SmokeThrows.Add((hull,new Grenade(point,round.Landing,1,round.Tick)));
            var remote=game.Map.Size.Mirror(game.Teams(1)[0].Leader.Position);
            var hidden=remote.World(game.Map.Natural(remote)+2);
            var enemy=game.StageCheck(-1,Role.Tank,remote).Leader;
            Require(!game.SeenBlast(hidden,game.Viewer),"the hidden launcher has an observer");
            game.SmokeThrows.Add((enemy,new Grenade(hidden,hidden,-1,round.Tick,smokeTube:-1)));
            int before=audio.Requested;
            int Through(int tick)
            {
                while (game.Ticks<tick) game.AdvancePoseClock();
                audio.Listen(rig,1,0,null);
                return audio.Requested-before;
            }
            Require(Through(round.Release-1)==0 && Through(round.Release)==2 && Through(round.Release)==2,
                "the screen fired before release, doubled a tube or fired a hand grenade");
            game.SmokeThrows.Clear();
            int vent=round.Release+Production.TicksPerSecond;
            foreach (int tube in new[]{-1,2,0}) game.Map.AddSmoke(round.Landing,vent,1,tube);
            game.Map.AddSmoke(hidden,vent,-1,-1);
            game.Map.AdvanceSmoke(vent);
            Require(Through(vent)==7 && Through(vent+1)==7,
                "each witnessed canister needs one burst and hiss, other clouds only hiss");
        }

        static void Reports()
        {
            var round=new Shot(Vector3.zero,Vector3.right*42,1,722,false,true,Weapon.Autocannon,Strike.Ground,offsetMs:30);
            Require(!FieldAudio.Crossing(round,round.Tick,round.Muzzle,Vector2.right,out var tip,out _,out _) &&
                tip==round.Muzzle,"travel began before the second barrel fired");
            float phase=round.Fraction(.020f/round.Flight*round.FlightTicks);
            Require(FieldAudio.Crossing(round,round.Tick+1,round.Muzzle,Vector2.right,out tip,out _,out _) &&
                (tip-FieldEffects.RocketPoint(round,phase)).sqrMagnitude<.00001f,"pass ran ahead of its tracer");
            Require(FieldAudio.Crossing(round,round.LandingTick,round.Muzzle,Vector2.right,out tip,out _,out _) &&
                tip==round.Impact,"sub-tick release shifted the confirmed contact");

            // Two times the speed of sound. The wave leaves 10 m before
            // closest approach and travels 20 m through the air.
            var segment=Vector3.right*100;
            var listener=new Vector3(70,Mathf.Sqrt(300),0);
            float flight=FieldAudio.TravelDelay(50);
            Require(FieldAudio.Shock(segment,listener,flight,out float along) &&
                Mathf.Abs(along-.6f)<.0001f,"shock did not come from the tangent of the passing wave");
            float arrival=along*flight+FieldAudio.TravelDelay((listener-segment*along).magnitude);
            Require(Mathf.Abs(arrival-flight)<.0001f && arrival<FieldAudio.TravelDelay(listener.magnitude),
                "the crack did not lead the muzzle report");
            Require(!FieldAudio.Shock(segment,listener,flight*3,out _) &&
                !FieldAudio.Shock(segment,-listener,flight,out _) &&
                !FieldAudio.Shock(segment,listener*2,flight,out _) &&
                !FieldAudio.Shock(Vector3.zero,listener,flight,out _),"crack on a slow or missing segment");
            var line=Vector2.right*50;
            Require(FieldAudio.ClosePass(line,new Vector2(30,0))==1 &&
                FieldAudio.ClosePass(line,new Vector2(30,1))==1 &&
                FieldAudio.ClosePass(line,new Vector2(30,2))==Laws.PassWeight(2) &&
                FieldAudio.ClosePass(line,new Vector2(30,3))==0 &&
                FieldAudio.ClosePass(line,new Vector2(14,1))==.5f &&
                FieldAudio.ClosePass(line,new Vector2(30,10))==0 && FieldAudio.ClosePass(line,Vector2.left)==0 &&
                FieldAudio.ClosePass(line,Vector2.right*51)==0 && FieldAudio.ClosePass(default,Vector2.right)==0,
                "close crack ignored the finite segment or the miss distance");

            var pass=new FieldAudio.Heard { Segment=Vector2.right*12, Along=.25f };
            pass.Sweep(Vector2.up,12,0);
            Require(pass.Pan==0 && pass.EndPan==0,"a pass straight ahead moved sideways");
            pass.Sweep(Vector2.right,12,0);
            float approach=pass.Pan, depart=pass.EndPan;
            pass.Sweep(Vector2.left,12,0);
            Require(approach<0 && depart>-approach && pass.Pan==-approach && pass.EndPan==-depart,
                "turning before arrival lost the direction or length of a pass");
            pass.Sweep(Vector2.left,80,0);
            Require(pass.Pan>0 && pass.Pan<-approach,"a wider view kept the close stereo sweep");
            pass.Segment=default;
            pass.Sweep(Vector2.left,12,.3f);
            Require(pass.Pan==pass.EndPan && pass.Pan==pass.CenterPan,"a hidden source acquired a direction");

            BattleBus.Sound Load(string name) => BattleBus.Decode(Resources.Load<AudioClip>("Field/Sounds/"+name));
            foreach (Weapon weapon in Enum.GetValues(typeof(Weapon)))
            {
                var reports=new System.Collections.Generic.HashSet<(string,float)>();
                foreach (Faction army in Enum.GetValues(typeof(Faction)))
                {
                    FieldAudio.GunSound Gun(bool seen,VehicleMount mount=VehicleMount.Main) =>
                        FieldAudio.Report(new Shot(Vector3.zero,Vector3.right,1,1,false,seen,weapon,Strike.Ground,
                            shooter:0,sniper:weapon==Weapon.Marksman,slot:weapon==Weapon.Launcher ? 0 : -1,mount:mount,
                            launcher:weapon==Weapon.Launcher ? InfantryKit.For(army).Launcher : null),army);
                    var gun=Gun(true);
                    Require(reports.Add((gun.Bank,gun.Pitch)) && Load(gun.Bank+"0").Length>0 && Load(gun.Bank+"Far0").Length>0 &&
                        Load(gun.Action+"0").Length>0,$"missing or shared {army} {weapon} report");
                    if (weapon is Weapon.Machinegun or Weapon.Rifle or Weapon.Marksman)
                        Require(gun.Action!="Plate","infantry weapon rang like an armour strike");
                    if (weapon==Weapon.Launcher)
                    {
                        Require(gun.Action==(InfantryKit.For(army).Launcher.LightsAfter>0 ? "Rocket" : "Pressure") &&
                            Load("LauncherFar0").Crack>0,
                            "shoulder launch lost its backblast or the delayed motor");
                    }
                    var hidden=Gun(false);
                    string family=weapon==Weapon.MountedGun ? "HeavyMG" : weapon.ToString();
                    Require(hidden.Bank==family && hidden.Action==null && hidden.Pitch==1 && Load(family+"Far0").Length>0,
                        "an unseen gun lost its family or disclosed its equipment");
                    if (weapon==Weapon.MountedGun)
                    {
                        Require(Gun(true,VehicleMount.Coax).Bank=="Coax" && gun.Bank=="HeavyMG",
                            "heavy and coaxial guns shared a recording");
                        Require(Gun(true,VehicleMount.Coax).Pitch!=gun.Pitch,"the coax used the heavy gun");
                    }
                }
            }
            string Rifle(int side,Faction faction,bool seen) => FieldAudio.Report(new Shot(Vector3.zero,Vector3.right,
                side,20,false,seen,Weapon.Rifle,Strike.Ground),faction).Bank;
            // The rifle voice belongs to the faction, whichever side fires it.
            string union=Rifle(1,Faction.Union,true), frontier=Rifle(1,Faction.Frontier,true);
            foreach (int side in new[]{1,-1})
                Require(Rifle(side,Faction.Union,true)=="Rifle" && Rifle(side,Faction.Frontier,true)=="RifleAK" &&
                    Rifle(side,Faction.Union,false)=="Rifle" && Rifle(side,Faction.Frontier,false)=="Rifle",
                    "visible rifles need faction voices and hidden shots need the anonymous cue");
            string Sniper(Faction faction,bool seen) => FieldAudio.Report(new Shot(Vector3.zero,Vector3.right,
                -1,20,false,seen,Weapon.Marksman,Strike.Ground,sniper:true),faction).Bank;
            Require(Sniper(Faction.Frontier,true)=="Sniper" && Sniper(Faction.Union,true)=="Sniper" &&
                Sniper(Faction.Frontier,false)=="Marksman" && Sniper(Faction.Union,false)=="Marksman","hidden sniper cue");
            for (int i=0;i<3;i++)
            {
                var sweep=Load("SniperPass"+i);
                var snap=Load("Snap"+i);
                Require(sweep.Samples.Length>snap.Samples.Length && sweep.Rate==snap.Rate,
                    "missing extended sniper pass");
            }
            var tube=new Shot(Vector3.zero,Vector3.right,1,20,false,true,Weapon.Launcher,Strike.Ground,shooter:0,tubeIndex:7);
            var spg=new Shot(Vector3.zero,Vector3.right,1,20,false,true,Weapon.Cannon,Strike.Ground,shooter:0,caliber:73);
            Require(FieldAudio.Report(tube,Faction.China).Action=="Rocket" &&
                FieldAudio.Report(spg,Faction.FreeTowns).Bank=="Launcher","rack and recoilless weapons lost their reports");
            float previousReport=float.NegativeInfinity;
            Require(FieldAudio.Opening(5,22,ref previousReport)==1 &&
                FieldAudio.Opening(5.1f,22,ref previousReport)==0 &&
                FieldAudio.Opening(6.5f,99,ref previousReport) is >0 and <1 &&
                FieldAudio.Opening(9,500,ref previousReport)==0 &&
                FieldAudio.Opening(9,99,ref previousReport)==1,
                "a burst kept the opening boost or distant fire masked the next local shot");
            const int rifleTakes=10;
            foreach (int count in new[]{1,2,3,rifleTakes})
            {
                var order=new FieldAudio.TakeOrder(count);
                int last=-1;
                for (int cycle=0;cycle<5;cycle++)
                {
                    var used=new bool[count];
                    for (int i=0;i<count;i++)
                    {
                        float roll=cycle==0 ? 0 : cycle==1 ? .999999f : (i*7+cycle)%13/13f;
                        int take=order.Next(roll);
                        Require(!used[take] && (count==1 || last!=take),"repeated take in the shuffle or across its boundary");
                        used[take]=true;
                        last=take;
                    }
                }
            }
            var rapid=new FieldAudio.TakeOrder(3);
            int firstTake=rapid.Next(0,1);
            rapid.Next(.5f,5);
            rapid.Next(0,8);
            Require(rapid.Next(0,11)==firstTake,"fresh bag repeated a recent shot");
            uint Shooter(int slot,bool seen=true) => FieldAudio.GunIdentity(new Shot(Vector3.zero,Vector3.right,
                1,20,false,seen,Weapon.Rifle,Strike.Ground,shooter:4,slot:slot));
            Require(Shooter(0)!=Shooter(1) && Shooter(0,false)==0,"lost the individual or exposed a hidden shooter");
            foreach (int count in new[]{11,12,20,42})
            {
                var order=new FieldAudio.TakeOrder(count);
                var history=new int[count];
                for (int i=1;i<=count*8;i++)
                {
                    int index=order.Next((i*19%31)/31f,i*.075f,Shooter(i%6));
                    Require(history[index]==0 || i-history[index]>10,"repeat within ten rounds across shuffles");
                    history[index]=i;
                }
            }
            foreach (string bank in new[]{union,frontier})
            for (int take=0;take<rifleTakes;take++)
            {
                var close=Load(bank+take);
                var distant=Load(bank+"Far"+take);
                Require(close.Attack>0 && distant.Attack>0,$"missing attack for {bank} take {take}");
                Require(close.Clip!=distant.Clip && close.Rate==distant.Rate && close.Samples.Length==distant.Samples.Length,
                    $"unmatched rifle perspectives for {bank} take {take}");
            }
            // Start after a complete silent block. The next block must
            // contain the authored attack, even when the onset is delayed.
            var rifle=Load(union+"0");
            var shot=new BattleBus.Voice { Sound=rifle, Gain=1, Playing=true, Delay=559 };
            var block=new float[512];
            shot.Mix(block,1,rifle.Rate);
            Require(!shot.Started && block[511]==0,"early report");
            shot.Mix(block,1,rifle.Rate);
            float source=0, rendered=0;
            for (int i=0;i<rifle.Rate*3/1000;i++)
            {
                float x=rifle.Samples[i]*rifle.Trim*BattleBus.Reference;
                source+=x*x;
                rendered+=block[47+i]*block[47+i];
            }
            Require(source>0 && rendered>source*.72f && block[46]==0,"lost the opening crack");

            // The distant recording lasts longer. Both layers must start
            // together, with one logical voice until the final sample.
            foreach (string family in new[]{"Howitzer","BurstEarth","BurstArmour","MortarLight"})
            for (int take=0;take<6;take++)
                Require(Load(family+take).Attack>0 && Load(family+"Far"+take).Attack>0,
                    $"missing {family} report or distant take {take}");
            Require(Load("Flare0").Length>2,"lost the fuel burn after the flash");
            var near=Load("Autocannon0");
            var far=Load("AutocannonFar0");
            // Same microphone and take. Only the pressure duration changes.
            float Decay(FieldAudio.Wave wave)
            {
                const int rate=48000;
                var radius=Laws.MuzzleRadius(.001f*FieldAudio.Grams(wave),FieldAudio.SoundSpeed);
                var pulse=Laws.Loudness(radius,FieldAudio.ReferenceRange,FieldAudio.SoundSpeed);
                var voice=new BattleBus.Voice
                {
                    Sound=near, Playing=true, Report=true, Duration=pulse.seconds, Bass=1, Gain=.1f
                };
                var samples=new float[rate/4];
                voice.Mix(samples,1,rate);
                float start=0,end=0;
                for (int i=0;i<rate/20;i++)
                {
                    start+=samples[i]*samples[i];
                    end+=samples[i+rate/5]*samples[i+rate/5];
                }
                Require(start>0 && end>0 && end<start,"heavy shot lost its attack or decay");
                return end/start;
            }
            Require(Decay(FieldAudio.Wave.Tank)>1.5f*Decay(FieldAudio.Wave.Cannon30),
                "the tank and autocannon lost their different pressure durations");
            // Measure consecutive 50 ms windows. A valley followed by a
            // second bang must fail even if the last second is quiet.
            var report=new BattleBus.Voice
            {
                Sound=near, Playing=true, Report=true, Duration=.0027f, Bass=1, Gain=.1f,
                Return=new BattleBus.Send(new FieldAcoustics.Path { Distance=40 },1,48000)
            };
            var slice=new float[480];
            float floor=float.PositiveInfinity;
            for (int window=0;window<26;window++)
            {
                float power=0;
                for (int j=0;j<5;j++)
                {
                    System.Array.Clear(slice,0,slice.Length);
                    report.Mix(slice,1,48000);
                    foreach (float x in slice) power+=x*x;
                }
                if (window<2) continue;
                Require(power>0 && power<=floor*1.9952624f,"report swelled by more than 3 dB at "+window*50+" ms");
                floor=Mathf.Min(power,floor);
            }
            var openField=new FieldAcoustics.Path { Distance=300 };
            Require(new BattleBus.Send(openField,.12f,48000).FarScatter<new BattleBus.Send(openField,1,48000).FarScatter,
                "distant return bypassed the send level");
            VoiceCommands(near,far);
            Hush(near,Load("EngineTruck"));
            OutputCeiling();
            float amount=FieldAudio.Perspective(48,12);
            Require(amount>0 && amount<1 && FieldAudio.Perspective(8,80)>amount,"missing middle distance");
            BattleBus.Voice Play(BattleBus.Sound sound) => new BattleBus.Voice {
                Sound=sound, Gain=.23f, Playing=true, Pan=.32f, Delay=171, Pitch=1.07f, Cutoff=5310
            };
            var direct=Play(near);
            var remote=Play(far);
            var pair=Play(near);
            pair.Far=far;
            pair.Perspective=amount;
            var x1=new float[1024];
            var x2=new float[1024];
            var mix=new float[1024];
            bool tail=false;
            for (int k=0;k<220 && pair.Playing;k++)
            {
                Array.Clear(x1,0,x1.Length); Array.Clear(x2,0,x2.Length); Array.Clear(mix,0,mix.Length);
                if (direct.Playing) direct.Mix(x1,2,48000);
                if (remote.Playing) remote.Mix(x2,2,48000);
                pair.Mix(mix,2,48000);
                tail|=!direct.Playing && remote.Playing;
                Require(pair.Playing==(direct.Playing || remote.Playing),"lost the longer tail");
                for (int i=0;i<mix.Length;i++)
                    Require(Mathf.Abs(mix[i]-Mathf.Sqrt(1-amount)*x1[i]-Mathf.Sqrt(amount)*x2[i])<.00001f,
                        "unaligned distance mix");
            }
            Require(tail && !pair.Playing,"distance mix did not finish");
            pair.Reset();
            Require(pair.Far==null && !pair.Started,"pooled voice retained previous layer");
        }

        static void Slabs(Structure farm,Battlefield map)
        {
            System.Span<(float time,Vector2 at)> hits=stackalloc (float,Vector2)[12];
            // Largest first, as received from the model. The last two share one impact.
            var pieces=new FieldEffects.Slab[] {
                new(){Start=.15f,Fall=1.1f,To=Vector3.left},
                new(){Start=.08f,Fall=.9f,To=Vector3.right},
                new(){Start=.1f,Fall=1.44f,To=Vector3.zero},
                new(){Start=.13f,Fall=1.46f,To=Vector3.forward}
            };
            Require(FieldAudio.Landings(farm,pieces,hits)==3 && hits[0].at==Vector2.right &&
                hits[1].at==Vector2.left && hits[2].at==Vector2.up && Mathf.Abs(hits[2].time-1.59f)<.001f,
                "the fall lost its visible slab times, positions or final dust contact");
            var tower=new Structure(0,"Slab",null,map.Size.Center,0,4,map.Routes);
            var grounded=new FieldEffects.Slab[] { new(){To=Vector3.right} };
            Require(FieldAudio.Landings(tower,grounded,hits)==1 && hits[0]==(0f,Vector2.right),
                "a grounded slab lost its immediate contact");
            int count=FieldAudio.Landings(tower,null,hits);
            Require(count>=8 && count<=12 && hits[1].time-hits[0].time>hits[count-1].time-hits[count-2].time &&
                Mathf.Abs(hits[count-1].time-Mathf.Sqrt(2*tower.Height/Shell.Gravity))<.001f,
                "the unseen tower lost its falling floors");
        }

        static void HullContact()
        {
            var timber=FieldAudio.StrikeSound(Strike.Wall,CoverMaterial.Timber);
            var stone=FieldAudio.StrikeSound(Strike.Wall,CoverMaterial.Stone);
            var steel=FieldAudio.StrikeSound(Strike.Wall,CoverMaterial.Metal);
            var fabric=FieldAudio.StrikeSound(Strike.Wall,CoverMaterial.Fabric);
            var sacks=FieldAudio.StrikeSound(Strike.Wall,CoverMaterial.Sandbag);
            Require(timber.sound!=stone.sound && timber.pitch<stone.pitch && steel.sound!=stone.sound && fabric.gain<sacks.gain &&
                sacks.gain<timber.gain,"the target material was lost behind a generic wall hit");
            var cues=new System.Collections.Generic.List<FieldAudio.Heard>(3);
            var point=new Vector2(23,7);
            var at=new FieldAudio.Heard { At=point, Pan=.4f, ListenerGain=.8f, Delay=.03f };
            void Land(Weapon weapon,bool seen,bool hit,float span=12)
            {
                cues.Clear();
                var shot=new Shot(Vector3.zero,point.World(1),-1,20,hit,seen,weapon,hit ? Strike.Armor : Strike.Ground);
                FieldAudio.HeavyLanding(shot,at,span,cues);
            }

            var guided=new Shot(Vector3.zero,point.World(1),1,20,true,true,Weapon.Launcher,Strike.Armor);
            FieldAudio.HeavyLanding(new Shot(guided,dud:true),at,12,cues);
            Require(cues.Count==2 && cues[0].Sound=="Plate" && cues[1].Sound=="Armour" && cues[1].Delay==at.Delay && cues[0].PitchShift<0,
                "an inert missile exploded or only ticked on the plate");
            float clang=cues[1].Gain;
            cues.Clear();
            FieldAudio.HeavyLanding(new Shot(guided,dud:true),at,150,cues);
            Require(cues[1].Gain==clang,"the clang of an inert missile was lost from high up");
            cues.Clear();
            FieldAudio.HeavyLanding(guided,at,12,cues);
            Require(cues.Count==3 && cues[2].Sound=="Burst","a dud quieted the next live missile");

            foreach (var weapon in new[]{Weapon.Cannon,Weapon.Autocannon,Weapon.Launcher})
            {
                Land(weapon,true,false);
                Require(cues.Count==1 && cues[0].Sound=="Burst","miss sounded like a vehicle hit");
                Land(weapon,false,false);
                float hiddenLevel=cues[0].Gain;
                Land(Weapon.Cannon,false,false);
                Require(cues[0].Gain==hiddenLevel,"unseen source identified by burst level");
                cues.Clear();
                var stopped=new Shot(Vector3.zero,point.World(1),-1,20,false,true,weapon,Strike.Armor);
                FieldAudio.HeavyLanding(stopped,at,12,cues);
                Require(cues[0].Sound=="Plate" && cues[0].Delay==at.Delay &&
                    cues[1].Delay==at.Delay && cues.All(c=>c.At==point && c.Sound is not ("Flare" or "MortarBlast")) &&
                    (weapon==Weapon.Launcher || cues.All(c=>c.Sound!="Burst")),
                    "a stopped shell rang late, left the plate or started a wreck blast");
                cues.Clear();
                FieldAudio.HeavyLanding(stopped,at,12,cues,target:VehicleLibrary.For("Tank"));
                float tank=cues[1].PitchShift;
                cues.Clear();
                FieldAudio.HeavyLanding(stopped,at,12,cues,target:VehicleLibrary.For("IFV"));
                Require(tank<cues[1].PitchShift,"the heavier plate did not ring lower");
                Land(weapon,true,true);
                bool rapid=weapon==Weapon.Autocannon;
                Require(cues[0].Sound=="Plate" && cues[1].Sound==(rapid ? "Clank" : "Armour") &&
                    cues[1].Delay==at.Delay && (rapid ? cues.Count==2 : cues.Count==3 && cues[2].Sound==(weapon==Weapon.Launcher ? "Burst" : "Pressure")),
                    "wrong detonation or missing metal attack on a surviving plate");
                var ring=cues[0];
                var body=cues[^1];
                Require(ring.Delay==at.Delay && (rapid ? body.Delay==ring.Delay : body.Delay>ring.Delay) && body.Delay-ring.Delay<Skirmish.Step &&
                      ring.At==point && body.At==point && ring.Pan==at.Pan && body.Pan==at.Pan,"detached hull impact");
                // Exercise the real cuts and the PCM onset, including the
                // propagation gap and the metal attack before the body.
                const int rate=48000;
                var block=new float[rate/10];
                foreach (var cue in cues)
                {
                    var voice=new BattleBus.Voice {
                        Sound=BattleBus.Decode(Resources.Load<AudioClip>("Field/Sounds/"+cue.Sound+"0")),
                        Gain=cue.Gain, Delay=Mathf.RoundToInt(cue.Delay*rate), Pitch=1+cue.PitchShift, Playing=true
                    };
                    voice.Mix(block,1,rate);
                }
                int start=Mathf.RoundToInt(ring.Delay*rate), low=start+rate/100;
                float Power(int from,int to)
                {
                    float sum=0;
                    for (int i=from;i<to;i++) sum+=block[i]*block[i];
                    return sum/(to-from);
                }
                Require(Power(0,start)==0 && Power(start,low)>.01f && Power(low,block.Length)>.01f,"silent or premature hull impact");
                Land(weapon,true,true,150);
                Require(cues[0].Gain>0 && cues[0].Gain<ring.Gain && (rapid ? cues[1].Gain<body.Gain : cues[2].Gain==body.Gain),"distant hull detail");
                Land(weapon,false,true);
                var hidden=cues[1];
                Land(Weapon.Cannon,false,true);
                Require(cues[1].Gain==hidden.Gain && cues[1].PitchShift==hidden.PitchShift &&
                      cues[1].Delay==hidden.Delay,"unseen source identified by hull impact");
            }
        }

        static void FirstReport(Battlefield map)
        {
            var ear=new FieldAcoustics();
            var centre=new Vector2(460,320);
            var east=centre+Vector2.right*210;
            var west=centre-Vector2.right*210;
            void Listen(int tick,Vector2 focus,bool silent=false) =>
                ear.Listen(map,focus,Vector2.right,48,silent,weather:(null,tick*Skirmish.Step,tick));
            Listen(0,east);
            Require(ear.FirstReport(east,0),"a fight close by opened like any other shot");
            Listen(1,centre);
            Require(!ear.FirstReport(east,.65f),"panning away reopened the same burst");
            Require(ear.FirstReport(west,.7f),"a separate quiet area lost its first report");
            ear.UpdateBackground(.65f,1);
            Require(ear.Background==1,"the air faded before the sound arrived");
            ear.UpdateBackground(.8f,1);
            Require(ear.Background is >.3f and <.4f,"the first report failed to clear the wind");
            ear.UpdateBackground(1.2f,1);
            Require(ear.Background==1,"the wind did not return after half a second");
            int wait=CommandPost.FightQuiet;
            Listen(wait,centre);
            Require(!ear.FirstReport(east,30),"a lull in a fight opened it again");
            Listen(2*wait-1,centre);
            Require(!ear.FirstReport(east,59.9f),"the shot after the lull did not keep the fight going");
            Listen(3*wait-1,centre);
            Require(ear.FirstReport(east,89.9f),"the next fight did not rearm after half a minute of quiet");
            Listen(0,centre,true);
            Require(!ear.FirstReport(west,.7f),"a silent listener opened a fight");
            Listen(1,centre);
            Require(ear.FirstReport(west,.75f),"rewinding retained the previous fight");
        }

        static void FieldReturn(Battlefield map)
        {
            var listener=new FieldAcoustics();
            // Keep both pre-existing relay buildings beyond the 1.5 s survey.
            var muzzle=new Vector2(460,320);
            void Shell(Vector2 dir)
            {
                map.Structures.Add(new Structure(map.Structures.Count,"Farm",null,muzzle+dir*11,0,4,map.Routes));
                listener.Listen(map,muzzle+Vector2.right*28,Vector2.right,15,false);
            }
            int initial=map.Structures.Count;
            Shell(Vector2.up);
            Require(listener.Surroundings(muzzle,1)==FieldAcoustics.Space.Open,"one wall enclosed a street");
            Shell(-Vector2.up);
            Require(listener.Surroundings(muzzle,1)==FieldAcoustics.Space.Street,"missed opposing facades");
            // A blast behind a house reaches the camera that hangs above it whole. Down at the houses it doesn't, nor does anything small.
            var behind=(muzzle+Vector2.up*22).World(1.4f);
            listener.Listen(map,muzzle,Vector2.up,60,false);
            var above=listener.Trace(behind);
            listener.Listen(map,muzzle,Vector2.up,7,false);
            Require(above.Pressure>.99f && above.Gain<.9f && listener.Trace(behind).Pressure<.9f,"a house between the picture's middle and a blast");
            listener.Listen(map,muzzle,Vector2.up,15,false);
            listener.Disturb(muzzle+Vector2.up*210);
            Require(!listener.Startled && !listener.Bark,"remote fire silenced the street");
            listener.Disturb(muzzle+Vector2.right*94);
            Require(listener.Startled && listener.Bark,"approaching fire did not stir the dogs");
            listener.Disturb(muzzle);
            Require(listener.Firing && !listener.Bark,"nearby fire left dogs barking");
            listener.Listen(map,muzzle,Vector2.up,15,false,weather:(null,2,40));
            Require(!listener.Firing && listener.Startled,"the wind stayed down until the birds returned");
            listener.Listen(map,muzzle,Vector2.up,15,false,weather:(null,21,420));
            Require(!listener.Startled && !listener.Bark,"the street never settled");
            // From high up nobody hears a dog, but the wind makes room for the fight all the same.
            listener.Listen(map,muzzle,Vector2.up,FieldAudio.FarSpan,false,weather:(null,30,600));
            listener.Disturb(muzzle+Vector2.right*94);
            Require(listener.Firing && !listener.Bark,"a fight seen from high up left the wind blowing");
            listener.Listen(map,muzzle,Vector2.up,15,false,weather:(null,60,1200));
            var street=new FieldAcoustics.Path { Distance=1 };
            listener.FieldReturn((muzzle+Vector2.up).World(1.15f),Vector3.right,1.15f,1,ref street);
            var slap=new BattleBus.Send(street,1,48000);
            Require(slap.Delay>slap.FarDelay && slap.FarDelay>0 && slap.Left>slap.Right &&
                slap.FarRight>slap.FarLeft && slap.RightDelay>slap.LeftDelay && slap.FarLeftDelay>slap.FarRightDelay,"opposite houses lost their separate arrival times or directions");
            street.ShortReport=true;
            var rifle=new BattleBus.Send(street,1,48000);
            Require(rifle.Left==slap.Left && rifle.FarRight==slap.FarRight &&
                rifle.Delay==slap.Delay && rifle.FarDelay==slap.FarDelay,
                "a light report moved the facades");
            float Tail(BattleBus.Send send)
            {
                var room=new BattleBus.Reverb(48000,480);
                room.Add(0,1,send);
                var samples=new float[960];
                float power=0;
                for (int i=0;i<60;i++)
                {
                    Array.Clear(samples,0,samples.Length);
                    room.Mix(samples,2);
                    if (i>=40) foreach (float x in samples) power+=x*x;
                }
                return power;
            }
            float roll=Tail(rifle);
            Require(roll>0 && roll<.1f*Tail(slap),"rifle left a heavy roll between the houses");
            Shell(Vector2.right);
            Require(listener.Surroundings(muzzle,1)==FieldAcoustics.Space.Court,"missed a three-sided yard");
            Require(listener.Surroundings(muzzle+Vector2.right*11,1)==FieldAcoustics.Space.Room &&
                listener.Surroundings(muzzle+Vector2.right*11,30)==FieldAcoustics.Space.Open,"room or rooftop");
            var house=map.Structures[initial+2];
            var face=house.ToWorld(new Vector2(0,house.Half.y-.03f));
            var normal=(face-house.Center).normalized.World(0);
            var contact=face.World(1);
            var strike=listener.Trace(contact,true);
            Require(strike.Room==house,"wall test must start inside the surveyed footprint");
            listener.WallContact(ref strike,contact,normal);
            Require(strike.Room==null,"the outer face trapped a shell inside the room");
            listener.WallContact(ref strike,contact,-normal);
            Require(strike.Room==house,"the inner face lost the room");
            // Even when zoomed past the local survey, each remote facade
            // returns once. The three near walls are too close for this path.
            Shell(Vector2.up*8);
            Shell(Vector2.right*9);
            Shell(-Vector2.up*10);
            listener.Listen(map,muzzle,Vector2.up,96,false);
            // A source directly below the camera still travels up to the lens.
            var distant=new FieldAcoustics.Path { Distance=80 };
            listener.Landscape(muzzle,FieldAudio.SoundSpeed,ref distant);
            Require(distant.Answers is { Count:3 } && distant.Answers.Any(a=>a.pan<0) &&
                distant.Answers.Any(a=>a.pan>0) && distant.Answers.All(a=>a.delay>=.3f && a.gain>0),
                "late field returns lost a side, repeated a facade or vanished at play zoom");
            float first=distant.Answers.Min(a=>a.delay);
            distant.Distance=60;
            listener.Landscape(muzzle,FieldAudio.SoundSpeed,ref distant);
            Require(distant.Answers.Count==3 && distant.Answers.Min(a=>a.delay)>first,
                "a lower ear should hear a later echo relative to the direct sound");
            listener.Listen(map,muzzle,Vector2.up,96,true);
            listener.Landscape(muzzle,FieldAudio.SoundSpeed,ref distant);
            Require(distant.Answers==null,"muted landscape kept an earlier return");
            map.Structures.RemoveRange(initial,6);

            var ear=new FieldAcoustics();
            var focus=new Vector2(24,70);
            var bank=focus+Vector2.right*36;
            var source=(focus-Vector2.right*12).World(1.15f);
            FieldAcoustics.Path Trace(int side)
            {
                map.Defences.Add((Works.Sandbags,bank-Vector2.up*5,bank+Vector2.up*5,side));
                ear.Listen(map,focus,Vector2.right,15,false);
                var path=new FieldAcoustics.Path();
                ear.FieldReturn(source,Vector3.right,1.15f,12,ref path);
                map.Defences.RemoveAt(map.Defences.Count-1);
                return path;
            }
            var wall=Trace(1);
            Require(wall.Return>0 && wall.ReturnPan>0 &&
                Mathf.Abs(wall.ReturnDelay-FieldAudio.TravelDelay(72))<.00001f,
                "field return missed the path across the bank");
            Require(Trace(-1).Return==0,"a hidden bank changed the report");

            var hill=new FieldAcoustics.Path();
            ear.Listen(map,new Vector2(500,500),Vector2.right,15,false);
            ear.FieldReturn(new Vector3(488,1.15f,500),Vector3.right,1.15f,12,ref hill);
            Require(hill.Return>0 && hill.ReturnPan>0 && hill.ReturnDelay>FieldAudio.TravelDelay(40),
                "the rising ground beyond the listener gave no delayed return");

            var radial=new FieldAcoustics.Path();
            ear.FieldReturn(new Vector3(488,1.15f,500),Vector3.zero,1.15f,12,ref radial);
            Require(radial.Return>0 && radial.Ridge>=radial.Return,"a burst missed the ridge behind it");
            var hillside=new BattleBus.Send(radial,1,48000);
            Require(hillside.FarDelay>0 && hillside.FarScatter>radial.Return &&
                hillside.Scatter==new BattleBus.Send(default,1,48000).Scatter,
                "slope changed the sound before its return arrived");

            const int rate=48000, frames=173;
            var outside=new BattleBus.Reverb(rate,frames);
            var control=new BattleBus.Reverb(rate,frames);
            var image=new BattleBus.Send(wall,1,rate);
            outside.Add(0,1,image);
            control.Add(0,1,new BattleBus.Send(default,1,rate));
            var a=new float[frames*2];
            var b=new float[frames*2];
            int arrival=Mathf.RoundToInt(rate*wall.ReturnDelay);
            Require(image.FarRightDelay==arrival && image.FarLeftDelay>arrival,"far bank did not reach the right ear first");
            float nearEar=0;
            for (int start=0;start<=image.FarLeftDelay;start+=frames)
            {
                Array.Clear(a,0,a.Length);
                Array.Clear(b,0,b.Length);
                outside.Mix(a,2);
                control.Mix(b,2);
                for (int i=0;i<frames && start+i<=image.FarLeftDelay;i++)
                {
                    float left=a[i*2]-b[i*2],right=a[i*2+1]-b[i*2+1];
                    int t=start+i;
                    if (t<arrival) Require(right==0,"far bank wrapped early");
                    if (t==arrival) nearEar=right;
                    Require(t<image.FarLeftDelay ? left==0 : left>0 && left<nearEar,
                        "far bank missed the delay or level difference between ears");
                }
            }
        }

        // Drive an impulse through the live voice and return path. Use
        // uneven, short blocks so the wall image crosses several callbacks.
        static void Returns(FieldAcoustics.Path wall,int rate)
        {
            const int frames=173;
            var room=new BattleBus.Reverb(rate,frames);
            var block=new float[frames*2];
            var clip=AudioClip.Create("Impulse",16,1,rate,false);
            try
            {
                var signal=new float[clip.samples];
                signal[0]=1;
                Require(clip.SetData(signal,0),"return fixture");
                var voice=new BattleBus.Voice { Sound=new BattleBus.Sound(clip), Playing=true, Gain=.8f,
                    Return=new BattleBus.Send(wall,1,rate), Delay=frames-2 };
                int arrival=voice.Delay+Mathf.RoundToInt(wall.Delay*rate);
                int otherEar=voice.Delay+voice.Return.RightDelay;
                Require(otherEar>arrival,"near wall did not reach the left ear first");
                float nearEar=0;
                float early=0, middle=0, late=0, width=0;
                float before=0, earlyEdges=0, middleEdges=0;
                for (int first=0;first<3*rate;first+=frames)
                {
                    Array.Clear(block,0,block.Length);
                    if (voice.Playing) voice.Mix(block,2,rate,room);
                    room.Mix(block,2);
                    for (int i=0;i<frames;i++)
                    {
                        float l=block[2*i], r=block[2*i+1];
                        int t=first+i;
                        if (t==frames-2) Require(l>0 && l==r,"return changed the direct impulse");
                        if (t>frames+16 && t<arrival) Require(l==0 && r==0,"premature wall image");
                        if (t==arrival) nearEar=l;
                        if (t>=arrival && t<=otherEar)
                            Require(t<otherEar ? r==0 : r>0 && r<nearEar,"reflection missed its side or delay");
                        if (t<arrival+rate/50) continue;
                        float power=l*l+r*r;
                        float edge=(l-before)*(l-before);
                        before=l;
                        if (t<rate/4) { early+=power; width+=(l-r)*(l-r); earlyEdges+=edge; }
                        if (t>=rate/2 && t<rate) { middle+=power; middleEdges+=edge; }
                        if (t>=2*rate) late+=power;
                    }
                }
                Require(early>0 && width>early*.25f && middle>early*.01f && middle<early &&
                    late>0 && late<early*.01f,"flat or unstable stereo decay");
                // Normalise out the fade. A constant-colour tail would keep the same slope power.
                Require(middleEdges/middle<.5f*earlyEdges/early,"the rolling echo kept the attack's treble");
                room.Clear();
                Array.Clear(block,0,block.Length);
                room.Mix(block,2);
                foreach (float x in block) Require(x==0,"mute left a pending reflection");
                voice.Reset();
                Require(voice.Return.Scatter==0,"pooled voice sent an anonymous sound to the room");
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }

        static void PlacementSounds()
        {
            // The key should add no hiss of its own in silence, respond to
            // a noisy fight and get out of the way again within 50 ms.
            var spring=new BattleBus.Spring(48000);
            var dry=new float[2400];
            spring.Strike(1,false);
            spring.Mix(dry,1,spring.Measure(dry,1));
            Require(Array.TrueForAll(dry,x=>x==0),"a quiet order acquired extra hiss");
            for (int i=0;i<dry.Length;i++) dry[i]=.06f*Mathf.Sin(i*.79f);
            var wet=(float[])dry.Clone();
            spring.Strike(1,false);
            spring.Mix(wet,1,spring.Measure(wet,1));
            float energy=0;
            for (int i=0;i<dry.Length;i++) energy+=(wet[i]-dry[i])*(wet[i]-dry[i]);
            Require(energy>.01f && energy/dry.Length<.0006f,"order key disappeared or overwhelmed the firefight");
            Array.Clear(wet,0,wet.Length);
            spring.Mix(wet,1,spring.Measure(wet,1));
            Require(Array.TrueForAll(wet,x=>x==0),"a key hung open into the next report");
            var keys=new InterfaceKeys(null,new Preferences());
            keys.Press(Action.Block);
            keys.Seats(3,0);
            Require(keys.Choose(0).key==KeySound.None,"a blocked button or existing seat played a cue");
            keys.Seats(7,0);
            Require(keys.Choose(1).key==KeySound.Joined,"the new seat was silent");
            keys.Seats(7,4);
            Require(keys.Choose(2).key==KeySound.Ready,"missing ready latch");
            keys.Seats(3,0);
            Require(keys.Choose(3).key==KeySound.Left,"a departure sounded like a new seat");
            keys.Press(Action.Buy);
            keys.Offer(KeySound.Queued);
            keys.Offer(KeySound.Sent);
            Require(keys.Choose(4).key==KeySound.Queued && keys.Choose(4).key==KeySound.None,
                "a purchase also sounded its button or generic order");
            keys.Offer(KeySound.Refused);
            keys.Offer(KeySound.Blocked);
            Require(keys.Choose(5).key==KeySound.Blocked,"placement gave an ordinary refusal");
            int seen=0;
            for (int i=0;i<InterfaceKeys.Takes;i++)
            {
                keys.Offer(KeySound.Sent);
                var (_,take,gain)=keys.Choose(6+i*.09);
                if (gain==0) break; // The player's orders slider may be off.
                Require((seen & 1<<take)==0,"an order reused a take before the others played");
                seen|=1<<take;
            }
            foreach (KeySound key in Enum.GetValues(typeof(KeySound)))
                if (key!=KeySound.None)
                    for (int i=0;i<InterfaceKeys.Takes;i++)
                        Require(Resources.Load<AudioClip>($"Field/Desk/{key}{i}") is { channels:1, length:>0 and <.65f },
                            "bad desk take "+key+i);
            double snap=0,turn=0;
            Require(InterfaceKeys.Detent(1,ref snap) && !InterfaceKeys.Detent(1.02,ref snap) &&
                InterfaceKeys.Detent(1.02,ref turn) && !InterfaceKeys.Detent(1.06,ref turn) &&
                InterfaceKeys.Detent(1.13,ref snap),"a noisy edge chattered, swallowed a turn or never rearmed");
            foreach (FoleyTone tone in Enum.GetValues(typeof(FoleyTone)))
            {
                if (tone<FoleyTone.Detent && !FieldFoley.Recorded(tone)) continue;
                for (int take=0;take<FieldFoley.Takes(tone);take++) Contact(tone,take);
            }

            static void Contact(FoleyTone tone,int take)
            {
                var clip=FieldFoley.Make(tone,take);
                Require(clip!=null,"missing hand or tool sound "+tone);
                try
                {
                    var pcm=new float[clip.samples];
                    Require(clip.GetData(pcm,0),"unreadable "+tone);
                    float peak=0;
                    foreach (float s in pcm) peak=Mathf.Max(peak,Mathf.Abs(s));
                    Require(peak>.02f && peak<1 && pcm[0]==0 && Mathf.Abs(pcm[^1])<.001f,
                        tone+" clipped, fell silent or lost its fade");
                    if (tone>=FoleyTone.MagazineOut)
                    {
                        float attack=0;
                        for (int i=0;i<clip.frequency/100;i++) attack=Mathf.Max(attack,Mathf.Abs(pcm[i]));
                        Require(attack>=peak*.25f,tone+" missed the hand contact in take "+take);
                    }
                }
                finally { if (!UnityEditor.EditorUtility.IsPersistent(clip)) UnityEngine.Object.DestroyImmediate(clip); }
            }
        }

        static void CheckLoop(AudioClip clip)
        {
            try
            {
                var samples=new float[clip.samples];
                Require(clip.GetData(samples,0),"unreadable "+clip.name);
                // The aircraft feed should vary without going silent.
                int window=clip.frequency/100;
                float low=float.MaxValue,high=0;
                for (int i=0;i+window<=samples.Length;i+=window)
                {
                    float energy=0;
                    for (int j=i;j<i+window;j++)
                    {
                        Require(Mathf.Abs(samples[j])<1,"clipped or invalid loop");
                        energy+=samples[j]*samples[j];
                    }
                    low=Mathf.Min(low,energy);
                    high=Mathf.Max(high,energy);
                }
                Require(low>0 && high>2*low,clip.name+" lost its background or variation");
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }

        static void OutdoorSounds()
        {
            CheckLoop(FieldAmbience.Synthesize(FieldAmbience.Sound.Feed,4));
            var quiet=FieldFoley.Footstep(FoleyTone.Boards,.41f,.1f);
            var heavy=FieldFoley.Footstep(FoleyTone.Boards,.9f,.1f);
            var wet=FieldFoley.Footstep(FoleyTone.Bank,.9f,.1f);
            var stride=FieldFoley.Footstep(FoleyTone.Bank,.9f,.8f);
            Require(quiet.gain==0 && heavy.gain>0 && quiet.sole!=heavy.sole &&
                wet.sole==FoleyTone.Bank && stride.sole==wet.sole && wet.kit!=stride.kit,
                "foot load lost the board response, wet contact or quiet kit");

            float open=FieldAmbience.WindLevel(false,.5f,1,30,1);
            float sheltered=FieldAmbience.WindLevel(false,.5f,1,30,.4f);
            Require(sheltered>0 && sheltered<open && FieldAmbience.WindLevel(true,.5f,1,30,1)<open &&
                FieldAmbience.WindLevel(false,.5f,0,160,1)<open,"wind ignored shelter, fire or zoom");
            foreach (bool crow in new[]{ false,true })
            {
                Require(FieldAmbience.BirdSong(crow,false,1,1,1)>0 && FieldAmbience.BirdSong(crow,true,1,1,1)==0 &&
                    FieldAmbience.BirdSong(crow,false,1,0,1)==0 && FieldAmbience.BirdSong(crow,false,1,1,0)==0,
                    "birds ignored gunfire, night or mute");
            }

            // A road corner lets one tyre cross before the other three.
            var flat=CheckTerrain.Flat();
            var cells=new byte[flat.Size.Width*flat.Size.Height/8];
            for (int y=70;y<90;y++)
            for (int x=24;x<40;x++)
            {
                int cell=y*flat.Size.Width+x;
                cells[cell>>3]|=(byte)(1<<(cell&7));
            }
            flat.roads=Convert.ToBase64String(cells);
            var map=new Battlefield(flat);
            var ear=new FieldAcoustics();
            ear.Listen(map,new Vector2(24,70),Vector2.right,7,false);
            var truck=VehicleLibrary.For(Profile.Roster[(int)Role.Hauler],Faction.Union);
            void Roll(float x,float y,float road)
            {
                var pose=new Motion(new Vector2(x,y),Vector2.up,4,Freight.Outbound,false);
                var contact=ear.Wheels(pose,truck,1);
                Require(contact.Road==road && contact.Soft==1-road && contact.Rubble==0,
                    $"truck at {pose.Position} lost the road edge or sounded like rubble");
            }
            Roll(20,80,0);
            Roll(24,70+truck.Axles.Rear-truck.Axles.Wheelbase*.5f,.25f);
            Roll(24,80,.5f);
            Roll(32,80,1);

            var phase=new FieldFoley.WheelPhase(.25f);
            phase.Advance(.5f,FieldFoley.DeckSpeed,.75f);
            float spray=phase.Seek(2,false), boards=phase.Seek(2,true);
            Require(spray>.25f && boards>spray,"spray and timber restarted at the same place after dry ground");
            phase.Advance(1,0,.75f);
            Require(phase.Seek(2,false)==spray && phase.Seek(2,true)==boards,"stationary wheels advanced");
            phase.Advance(2,FieldFoley.DeckSpeed,1);
            Require(Mathf.Approximately(phase.Seek(2,false),spray) && Mathf.Approximately(phase.Seek(2,true),boards),
                "re-entering the surface failed to wrap the rolling position");
        }

        static void VehicleMotors(Battlefield map)
        {
            var tank=new Section(0,-1,Role.Tank,"Motor",map.Yard,-1,map,0).Leader;
            var motor=new FieldAudio.Motor();
            void Sample(Vector2 hull,Vector2 gun,float step=Skirmish.Step)
            {
                tank.Facing=hull;
                tank.TurretFacing=gun;
                motor.Observe(tank.Team.Vehicle,new Motion(tank,1,1),step);
            }

            var left=new Vector2(-.01f,-1).normalized;
            var right=new Vector2(.01f,-1).normalized;
            tank.Previous=tank.Position;
            Sample(left,-left);
            Require(motor.Traverse==0 && motor.SpeedFraction==0,"first sight invented a turn");
            Sample(right,-right);
            Require(motor.Traverse==0 && motor.SpeedFraction>0,"locked turret sounded during a hull pivot");
            Sample(left,-right);
            float holding=motor.Traverse;
            Require(holding>0 && holding<1 && motor.SpeedFraction>0,"held bearing lost the drive or took the long way round");
            Sample(left,-left,2*Skirmish.Step);
            Require(motor.Traverse>0 && motor.Traverse<holding && motor.SpeedFraction==0,"slow traverse drove the tracks");
            tank.Turn=1;
            Sample(left,-left);
            Require(motor.Traverse==0 && motor.SpeedFraction==0,"stopped motors kept running");
            Sample(Vector2.up,left,0);
            Require(motor.Traverse==0 && motor.SpeedFraction==0,"listener cut played missed motion");
            tank.Previous=tank.Position-Vector2.up*Skirmish.Step;
            Sample(Vector2.up,right);
            Require(Mathf.Abs(motor.Traverse-holding)<.001f && motor.Load>motor.SpeedFraction && motor.SpeedFraction>0,
                "lost traverse or engine pickup on departure");
            tank.Previous=tank.Position;
            tank.GunSlope=.02f;
            Sample(Vector2.up,right);
            Require(motor.Traverse>0 && motor.Speed==0,"gun elevation did not drive the turret alone");
            Sample(Vector2.up,right);
            Require(motor.Traverse==0 && motor.Load==0,"stationary elevated gun kept its drive running");

            var turbine=VehicleLibrary.For(Profile.Roster[(int)Role.Tank],Faction.Union);
            var coast=new FieldAudio.Motor();
            void Drive(float speed,float dt,bool cut=false)
            {
                coast.Observe(turbine,new Motion(map.Yard,Vector2.up,speed,default,false),dt);
                coast.Settle(turbine,dt,cut);
            }
            Drive(turbine.Speed,0,true);
            Drive(0,.2f);
            Require(coast.Speed==0 && coast.Throttle>.6f && coast.Rolling>.5f && coast.Pull>.6f,
                "a one-tick halt cut off the turbine or tracks");
            Drive(0,1.8f);
            Require(coast.Throttle is >0 and <.05f && coast.Rolling<.02f,"parked tank stayed under load");
            Drive(0,0,true);
            Require(coast.Throttle==0 && coast.Pull==0 && coast.Rolling==0,"a camera cut kept a passing tank");

            var truck=Profile.Roster[(int)Role.Hauler];
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                var drive=VehicleLibrary.For(truck,faction);
                Require(drive.Model==truck.ModelFor(faction) && drive.Axles.Wheelbase>0,
                    faction+" delivery truck has no matching drive");
                var engine=new FieldAudio.Motor();
                void Roll(float speed,float step=Skirmish.Step) =>
                    engine.Observe(drive,new Motion(map.Yard,Vector2.up,speed,default,false),step);
                Roll(0);
                Require(engine.State==FieldAudio.Drive.Idle,"parked truck sounded loaded");
                Roll(2);
                Require(engine.State==FieldAudio.Drive.Starting,"missed first gear");
                Require(engine.Load>engine.SpeedFraction,"truck lost pickup under acceleration");
                Roll(3,0);
                Require(engine.Load==engine.SpeedFraction,"camera cut invented engine load");
                Roll(1);
                Require(engine.Load<engine.SpeedFraction && engine.Speed>0 && engine.State==FieldAudio.Drive.Coasting,
                    "coasting truck lost tyre noise or kept pulling");
                Roll(0);
                Require(engine.Brake && engine.State==FieldAudio.Drive.Stopping,"lost brake transition");
                Roll(0);
                Require(!engine.Brake,"brake replayed every frame");
                Roll(0,.5f);
                Require(engine.State==FieldAudio.Drive.Idle,"truck did not settle after braking");
                void Pass(float x) => engine.Observe(drive,new Motion(map.Yard+x*Vector2.right,Vector2.right,
                    4,default,false),.25f,map.Yard,15);
                Pass(-2);
                Pass(-1);
                Require(engine.Shift>1,"approaching motor pitch fell");
                Pass(0);
                Pass(1);
                Require(engine.Shift<1,"departing motor pitch rose");
            }
        }

        public static void Run()
        {
            PlacementSounds();
            foreach (var model in Profile.Batteries)
            {
                var dive=BattleBus.Decode(FieldFoley.Dive(model.Family).clip);
                float early=0,late=0;
                int third=dive.Samples.Length/3;
                for (int i=0;i<third;i++)
                {
                    early+=Mathf.Abs(dive.Samples[i]);
                    late+=Mathf.Abs(dive.Samples[i+2*third]);
                }
                Require(Mathf.Abs(dive.Length-FieldAudio.IncomingSeconds)<.001f && early>0 && late>4*early,
                    model.Family+" approach lost its crescendo or missed the warning window");
            }
            // Numbered takes are checked separately. Interface keys stay on AudioSource.
            var loops=VehicleLibrary.Field.SelectMany(v=>new[]{v.Engine,v.LoadedEngine,v.RunningGear}).ToHashSet();
            loops.UnionWith(new[]{"Fire","Hydraulic","Turret","Rotor","RotorSlap","RotorBlades","RollingRoad","RollingStone"});
            loops.UnionWith(new[]{"RadioReceived","RadioRefused","RadioUnderFire",
                "RadioManDown","RadioTownLost","RadioTownTaken","RadioBuilt"});
            foreach (var clip in Resources.LoadAll<AudioClip>("Field/Sounds"))
                if (!char.IsDigit(clip.name[^1])) Require(loops.Remove(clip.name),"unexpected field sound "+clip.name);
            Require(loops.Count==0,"missing field sounds "+string.Join(", ",loops));

            OutdoorSounds();
            Blades();
            QuietDetail();
            MonoPan();
            DeviceChange();
            SmallSpeakers();
            Reports();
            ListenerResume();
            BrokenCover();
            RoofHits();
            HullContact();
            var salt=Laws.Air.For(Land.Of(District.RedSalt));
            var autumn=Laws.Air.For(Land.Of(District.Foundry));
            Require(salt.Speed>autumn.Speed && autumn.Speed>330 && salt.Speed<360 &&
                salt.DbPerMetre(8000)>salt.DbPerMetre(4000) && salt.DbPerMetre(4000)>salt.DbPerMetre(1000) &&
                salt.Cutoff(300)<salt.Cutoff(22),"field air lost its temperature or treble loss");
            var rifle=Laws.Loudness(Laws.MuzzleRadius(.001f*FieldAudio.Grams(FieldAudio.Wave.Rifle),salt.Speed),FieldAudio.ReferenceRange,salt.Speed);
            var gun=Laws.Loudness(Laws.MuzzleRadius(.001f*FieldAudio.Grams(FieldAudio.Wave.Tank),salt.Speed),FieldAudio.ReferenceRange,salt.Speed);
            var farGun=Laws.Loudness(Laws.MuzzleRadius(.001f*FieldAudio.Grams(FieldAudio.Wave.Tank),salt.Speed),300,salt.Speed);
            Require(Mathf.Abs(gun.a-rifle.a-29.4f)<.35f && gun.seconds>rifle.seconds &&
                gun.bass>gun.a && rifle.bass<rifle.a && farGun.a<gun.a &&
                float.IsNegativeInfinity(Laws.Loudness(0,22,salt.Speed).a),"muzzle exposure or low-band energy");
            var closePass=FieldAudio.BowWave(2,.00762f,8,salt.Speed);
            var widePass=FieldAudio.BowWave(2,.00762f,80,salt.Speed);
            Require(closePass.exposure>widePass.exposure && closePass.duration>0 &&
                closePass.duration<widePass.duration,"bullet shock lost miss-distance dependence");
            float previous=FieldAudio.RangeGain(0);
            for (int metres=1;metres<=700;metres++)
            {
                float current=FieldAudio.RangeGain(metres);
                Require(current>0 && current<previous,"flat or gated range at "+metres);
                previous=current;
            }
            var a=new Shell(Vector3.zero,Vector3.one,1,10,40,true,false,false,1);
            var b=new Shell(Vector3.zero,Vector3.one,1,10,40,true,false,false,2);
            Require(a.Seen(true).AudioId==a.AudioId && b.Seen(true).AudioId!=a.AudioId,"coincident round identity");
            foreach (float speed in new[]{.5f,1,2,3,4})
                Require(Mathf.Abs(FieldAudio.WarningTicks(speed)*Skirmish.Step/speed-1.6f)<.001f,
                    "incoming cue ends before impact at "+speed+"x");
            float prior=FieldAudio.BlastPerspective(50).far;
            for (int m=51;m<=800;m++)
            {
                float share=FieldAudio.BlastPerspective(m).far;
                Require(share>prior && share-prior<.01f && share<1,"shell jumped to the distant take");
                prior=share;
            }
            var rush=new FieldAudio.Heard { Gain=.9f, Delay=FieldAudio.TravelDelay(10) };
            var away=FieldAudio.BlastMix(.009f,550,rush);
            Require(away.gain>.7f && away.delay==10/343f,"camera cut dropped or delayed the blast");
            rush.Gain=.09f;
            rush.Delay=FieldAudio.TravelDelay(686);
            var toward=FieldAudio.BlastMix(1.2f,10,rush);
            Require(toward.gain==1.2f && toward.delay==2,"zoom-in detached the blast from the delayed rush");
            var unpaired=FieldAudio.BlastMix(.12f,514.5f,default);
            Require(unpaired.gain==.12f && unpaired.delay==1.5f,"unheard rush changed distant blast");
            rush.Distant=true;
            rush.Delay=.6f;
            Require(FieldAudio.BlastMix(1,10,rush,true)==FieldAudio.BlastMix(1,686,rush,true) &&
                FieldAudio.BlastMix(1,686,rush).delay==2 && FieldAudio.BlastMix(1,10,rush).delay==10/343f,
                "hidden blast exposed its range or a witnessed impact kept the anonymous delay");
            foreach (float remaining in new[]{.12f,.4f,1.2f,4.8f})
            {
                var timing=FieldAudio.RushTiming(1.6f,.4f,remaining);
                Require(timing.cursor>=.4f && timing.pitch>0 && timing.pitch<=3 &&
                    Mathf.Abs((1.6f-timing.cursor)/timing.pitch-remaining)<.001f,
                    "speed change lost the end of the rush");
            }
            Require(FieldAudio.ListenerScale(.05f,1,true)>=.8f &&
                FieldAudio.ListenerScale(.05f,1,false)<.1f &&
                FieldAudio.ListenerScale(1,.05f,false)==1,"camera transition lost event priority");
            var shortShot=new Shot(Vector3.zero,Vector3.right,1,20,false,true,Weapon.Rifle,Strike.Ground);
            var longShot=new Shot(Vector3.zero,Vector3.right*80,1,20,false,true,Weapon.Rifle,Strike.Ground);
            Shot Across(Weapon weapon) => new Shot(Vector3.zero,Vector3.right*55,1,20,false,true,weapon,Strike.Ground);
            var rocket=Across(Weapon.Launcher);
            var cannon=Across(Weapon.Cannon);
            var tracer=Across(Weapon.Autocannon);
            Require(shortShot.LandingTick<longShot.LandingTick && tracer.Flight<cannon.Flight &&
                cannon.Flight<rocket.Flight && rocket.Flight<1 &&
                Mathf.Approximately(rocket.Flight,(rocket.LandingTick-rocket.Tick)*Skirmish.Step),
                "projectiles lost distinct travel times or sound and landing clocks diverged");

            // Real rotated house layouts on level ground; no audio device,
            // frame clock or playback timing required.
            var flat=CheckTerrain.Flat();
            flat.roads=null;
            flat.relays[0]=new Vector2(80,80);
            flat.relays[2]=new Vector2(145,80);
            flat.levels[500*(flat.Size.Width+1)+520]=500;
            var map=new Battlefield(flat);
            FirstReport(map);
            FieldReturn(map);
            VehicleMotors(map);
            var ear=new FieldAcoustics();
            var at=new Vector2(24,70);
            InterceptedPass(map);
            var source=(at+Vector2.right*4).World(1.38f);
            ear.Listen(map,at,Vector2.right,7,false);
            var right=ear.Trace(source,true);
            var far=ear.Trace((at+Vector2.right*14).World(1.38f));
            Require(right.Pan>.5f && right.Echo==0 && far.Gain<right.Gain && far.Cutoff<right.Cutoff,
                "open ground lost direction or distance");
            ear.Listen(map,at,Vector2.left,7,false);
            var left=ear.Trace(source);
            Require(Mathf.Abs(left.Pan+right.Pan)<.001f && left.Gain==right.Gain,"turn did not mirror stereo");
            ear.Listen(map,at,Vector2.left,7,true);
            Require(ear.Trace(source,true).Gain==0,"paused listener audible");
            ear.Listen(map,at,Vector2.left,7,false);
            Require(ear.Cut,"resume retained stale sounds");
            ear.Listen(map,at,Vector2.left,7,false);
            Require(!ear.Cut,"continuous listener reset");
            ear.Listen(map,at,Vector2.left,7,false,weather:(null,12,239));
            Require(!ear.Cut && ear.Holding(map,12,239) && !ear.Holding(map,12,240) && !ear.Holding(map,13,239),
                "shared pause and advancing weather used the same playback state");
            ear.Listen(map,at,Vector2.left,7,false,weather:(null,3,60));
            Require(ear.Cut,"rewind blended tyre noise from a later shower");
            ear.Listen(map,at,Vector2.left,150,false);
            Require(ear.Silent,"district retained local sounds");
            ear.Listen(map,at,Vector2.left,150,false);
            Require(!ear.Cut,"stationary district view kept resetting the mix");

            // The imported office is on the negative local X side of the
            // command tent. Trace parallel to it, two metres off, then remove it from sight. A wall much
            // nearer answers within two milliseconds, and that is no echo.
            var site=new Site { Type=Works.ForwardBase, Position=at, Yaw=37 };
            var sites=new System.Collections.Generic.List<Site>{site};
            Vector2 Yard(float x,float z) => Footprint.ToWorld(new Vector2(x,z),at,site.Yaw);
            const float wall=4.117f+2.447f/2;
            FieldAcoustics.Path Office(float gap=2)
            {
                ear.Listen(map,Yard(-wall-gap,1),Vector2.right,7,false,sites);
                return ear.Trace(Yard(-wall-gap,2).World(1.38f),true);
            }
            var office=Office();
            Require(Mathf.Abs(office.Delay*343-(Mathf.Sqrt(17)-1))<.0001f &&
                (office.Image-Yard(2-wall,2)).sqrMagnitude<1e-8f,"echo missed the rotated office wall");
            Require((Office(.5f).Image-Yard(.5f-wall,2)).sqrMagnitude>1,"a wall at arm's length answered with an echo of its own");
            float Door(float offset)
            {
                float x=.601f+offset;
                ear.Listen(map,Yard(x,-3),Vector2.right,7,false,sites);
                return ear.Trace(Yard(x,-1.7f).World(1.38f)).Gain;
            }
            Require(Door(0)==1 && Door(.7f)==1 && Door(.95f)<1,"the tent entrance is not as wide as it is drawn");
            site.Side=-1;
            Require(Office().Echo==0,"unseen yard contributed a reflection");

            var low=source.Ground().World(.1f);
            var mid=at+Vector2.right*2;
            ear.Listen(map,at,Vector2.right,7,false);
            float clear=ear.Trace(low).Gain;
            map.Defences.Add((Works.Sandbags,mid-Vector2.up,mid+Vector2.up,-1));
            ear.Listen(map,at,Vector2.right,7,false);
            Require(ear.Trace(low).Gain==clear,"unseen work changed the mix");
            map.Defences[0]=(Works.Sandbags,mid-Vector2.up,mid+Vector2.up,1);
            ear.Listen(map,at,Vector2.right,7,false);
            Require(ear.Trace(low).Gain<clear && ear.Trace(source).Gain==right.Gain,"low wall ignored source height");

            var farm=map.Structures[0];
            var axis=(farm.ToWorld(Vector2.right)-farm.Center).normalized;
            FieldAcoustics.Path Front(Structure b,float x,float y=1.38f)
            {
                ear.Listen(map,b.ToWorld(new Vector2(x,-4)),axis,7,false);
                return ear.Trace(b.ToWorld(new Vector2(x,-1.8f)).World(y));
            }
            var closed=Front(farm,0);
            Require(!farm.ForceDoor(1) && farm.ForceDoor(100),"door fixture did not wait for the kick");
            var open=Front(farm,0);
            Require(ear.PathsChanged && closed.Gain<open.Gain && closed.Cutoff<open.Cutoff*.05f,
                "the stationary listener heard straight through a shut door");
            var plaster=Front(farm,1.5f);
            var timber=Front(map.Structures[1],1.5f);
            var lintel=Front(farm,0,3.5f);
            Require(lintel.Gain<open.Gain && lintel.Gain>plaster.Gain,"passing the lintel switched the entire wall");
            Require(open.Gain>.6f && plaster.Gain<timber.Gain && timber.Gain<open.Gain &&
                plaster.Cutoff<timber.Cutoff && Front(farm,0,4.4f).Cutoff<lintel.Cutoff,"door, lintel or wall material lost");

            Vector2 Local(float x,float z) => farm.ToWorld(new Vector2(x,z));
            // The kitchen opens onto the front hall. Its partition runs beside the stairs.
            ear.Listen(map,Local(-1.6f,-1.7f),axis,7,false);
            var hall=ear.Trace(Local(.36f,-1.7f).World(1.84f));
            var kitchen=Local(-1.6f,1.15f);
            ear.Listen(map,kitchen,axis,7,false);
            var partition=ear.Trace(Local(.36f,1.15f).World(1.84f));
            var upstairs=ear.Trace(kitchen.World(1.84f+Structure.Upstairs));
            float slab=map.Natural(farm.Center)+farm.Floor+Structure.Upstairs;
            float floor=0;
            Require(ear.FloorBelow(kitchen,slab+1,ref floor) && Mathf.Abs(floor-slab)<.001f,
                "a case passed through the upper floor");
            var room=ear.Trace(kitchen.World(ear.Height),true);
            Require(Mathf.Abs(ear.Trace(kitchen.World(slab-.001f)).Gain-
                ear.Trace(kitchen.World(slab+.001f)).Gain)<.01f,"floor crossing snapped the filter");
            Require(hall.Gain>.95f && partition.Gain<.7f && upstairs.Gain<.7f,
                $"Farm gains at passage {hall.Gain}, partition {partition.Gain}, upstairs {upstairs.Gain}");

            float side=farm.Half.x+2;
            var beside=Local(side,0);
            ear.Listen(map,beside,axis,7,false);
            var reflection=ear.Trace(Local(side,1).World(1.38f),true);
            Require(room.Diffuse>reflection.Diffuse && reflection.Diffuse>right.Diffuse,
                "the same return filled a room, a street and open ground");
            Require(reflection.Echo>.08f && reflection.Echo<.25f && ear.Pan(reflection.Image)<-.5f &&
                Mathf.Abs(reflection.Delay-(Mathf.Sqrt(17)-1)/343)<.0001f,"return missed finite wall or extra path length");
            Returns(reflection,44100);
            Returns(reflection,48000);
            var beyond=Local(-side,0).World(1.38f);
            var intact=ear.Trace(beyond);
            farm.Fortification=Structure.Fortified;
            ear.Listen(map,beside,axis,7,false);
            Require(ear.PathsChanged && ear.Trace(beyond).Gain<intact.Gain,"stationary ear missed fortification");
            farm.Fortification=0;
            farm.Integrity=.2f;
            ear.Listen(map,beside,axis,7,false);
            var damaged=ear.Trace(beyond);
            farm.Integrity=0;
            farm.Spread(map.Routes);
            ear.Listen(map,beside,axis,7,false);
            Require(!ear.FloorBelow(kitchen,slab+1,ref floor),"a case struck a collapsed floor");
            var moving=new Motion(farm.Center,Vector2.up,4,default,false);
            var tracked=VehicleLibrary.Field.First(v=>v.Build=="Tank");
            Require(ear.Wheels(moving,tracked,1).Rubble==1,"tracks on a fallen house sounded like clear ground");
            Require(intact.Gain<plaster.Gain && damaged.Gain>intact.Gain && ear.Trace(beyond,true).Gain>.85f &&
                ear.Trace(Local(side,1).World(1.38f),true).Echo==0,"intervening walls survived collapse");

            // A new floor halfway along the path changes the sound even with both ends still.
            var crossing=at+Vector2.left*7;
            var across=(at+Vector2.left*14).World(1.38f);
            ear.Listen(map,at,Vector2.right,7,false);
            float before=ear.Trace(across).Gain;
            map.Excavate(crossing-Vector2.up,crossing+Vector2.up);
            ear.Listen(map,at,Vector2.right,7,false);
            Require(ear.PathsChanged && !ear.Cut && ear.Trace(across).Gain>before,
                "stationary listener missed the new trench floor or restarted the mix");
            ear.Listen(map,at,Vector2.right,7,false);
            Require(!ear.PathsChanged,"unchanged trench kept invalidating sound paths");

            // Fill a bank off the ray, then move the obstructing farm across
            // the bank boundary without moving either end of the sound path.
            farm.Integrity=1;
            var mill=map.Structures[1];
            map.Structures.InsertRange(0,Enumerable.Repeat(mill,64));
            ear.Reset(map);
            var between=(farm.Center+mill.Center)*.5f;
            float AcrossFarm()
            {
                ear.Listen(map,between,axis,7,false);
                return ear.Trace((farm.Center-Vector2.right*9).World(1.38f)).Gain;
            }
            float screened=AcrossFarm();
            mill.Integrity=0;
            Require(AcrossFarm()==screened,"removing off-axis buildings changed a surviving wall");
            farm.Integrity=0;
            Require(AcrossFarm()>screened,"a late wall was skipped or survived collapse");

            float crest=Mathf.PI*.5f;
            Require(FieldView.Exhale(crest-.1f,crest,.8f) && !FieldView.Exhale(crest,crest+.1f,.8f) &&
                !FieldView.Exhale(crest,crest,.8f) && !FieldView.Exhale(crest-.1f,crest,.1f) &&
                !FieldView.Exhale(6.2f,.1f,1),"duplicated or idle exhale");
        }
    }
}
