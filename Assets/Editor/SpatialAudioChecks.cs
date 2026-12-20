using System;
using System.Linq;
using UnityEngine;

namespace Siltline.Editor
{
    public static class SpatialAudioChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Spatial audio: "+message);
        }

        // The same recording imported as mono or identical stereo channels
        // must pan identically, including across blocks and loop boundaries.
        static void MonoPan()
        {
            var mono=AudioClip.Create("Mono check",257,1,44100,false);
            var stereo=AudioClip.Create("Stereo reference",257,2,44100,false);
            try
            {
                var signal=new float[mono.samples];
                var pair=new float[signal.Length*2];
                for (int i=0;i<signal.Length;i++)
                    pair[2*i]=pair[2*i+1]=signal[i]=Mathf.Sin(i*.12f);
                Check(mono.SetData(signal,0) && stereo.SetData(pair,0),"audio fixture");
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
                    Check(Mathf.Abs(a[^2])+Mathf.Abs(a[^1])>0,"silent pan");
                    for (int i=0;i<a.Length;i++) Check(a[i]==b[i],"mono filter changed the stereo image");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mono);
                UnityEngine.Object.DestroyImmediate(stereo);
            }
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
                bus.StartVoice(voice,loop.Clip,0,0,true);
                bus.StopVoice(voice);
                Check(!voice.Playing,"stopped loop still reserved");
                var direct=new BattleBus.Voice { Sound=take, Playing=true, Delay=frames, Seek=.2f,
                    Gain=.04f, Pan=.36f, Cutoff=3100 };
                voice.Gain=direct.Gain;
                voice.Pan=direct.Pan;
                voice.Cutoff=direct.Cutoff;
                bus.StartVoice(voice,take.Clip,frames/(float)rate,direct.Seek,false);
                Check(voice.Playing && !voice.Started,"pending voice available for reuse");
                var actual=new float[2*frames];
                var expected=new float[actual.Length];
                void Compare()
                {
                    Array.Clear(expected,0,expected.Length);
                    direct.Mix(expected,2,rate);
                    bus.Mix(actual,2);
                    Check(voice.Started==direct.Started && bus.Rendered==(direct.Started ? 1 : 0),"wrong onset count");
                    for (int i=0;i<actual.Length;i++)
                        if (actual[i]!=expected[i])
                            throw new InvalidOperationException($"Voice command sample {i}: {actual[i]:R} vs {expected[i]:R}, "+
                                $"cursor {voice.Source.Cursor:R} vs {direct.Cursor:R}, pitch {voice.Pitch:R} vs {direct.Pitch:R}, "+
                                $"seek {voice.Source.Seek:R} vs {direct.Seek:R}, rate {rate} Hz, length {take.Length:R}");
                }
                Compare(); // one block of delay
                Compare();
                Check(Array.Exists(actual,x=>x!=0),"silent replacement voice");
                bus.Suspended=true;
                bus.Mix(actual,2);
                Check(Array.TrueForAll(actual,x=>x==0) && voice.Playing,"pause lost the voice or played audio");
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
                Check(voice.Source.FilterHz>980 && voice.Source.FilterHz<3100,"wall cutoff jumped across the block");
                var pending=bus.Create();
                var fresh=bus.Create();
                var wall=new FieldAcoustics.Path { Echo=.12f, Delay=.01f };
                bus.StartVoice(pending,take,.15f,0,false,path:wall,send:1);
                bus.ListenerCut();
                bus.StartVoice(fresh,take,.15f,0,false,path:wall,send:1);
                voice.Cutoff=4200;
                bus.Mix(actual,2);
                Check(voice.Source.FilterHz==4200,"camera cut kept the previous filter");
                Check(pending.Playing && !pending.Started && pending.Source.Return.Scatter==0 &&
                    fresh.Source.Return.Scatter>0,"camera cut replayed a former wall or erased a new one");
                bus.StopVoice(pending);
                bus.StopVoice(fresh);
                bus.StopVoice(voice);
                bus.Mix(actual,2);
                Check(!voice.Playing && Array.TrueForAll(actual,x=>x==0),"stopped voice leaked into the next block");
                bus.StartVoice(voice,take,0,take.Length-.01f,false);
                bus.Mix(actual,2);
                Check(!voice.Playing && bus.Finished==1,"the mixer did not retire just the completed tail");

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
                Check(bus.SampleClock==emission+rate && !voice.Started && !fresh.Started,
                    "long path sounded early or advanced during pause");
                bus.Mix(actual,2);
                Check(voice.Started && fresh.Started && voice.Source.Cursor==fresh.Source.Cursor &&
                    voice.Source.Cursor==frames,"distant layers missed their shared DSP frame");
                bus.StartVoice(pending,take,.6f,0,false);
                bus.Retime(pending,.01f);
                bus.Mix(actual,2);
                Check(!pending.Playing,"a pending warning played after the public blast");

                // Grow across a non-zero read head without dropping or replaying a start.
                int before=bus.Rendered;
                for (int i=0;i<80;i++)
                {
                    var burst=bus.Create();
                    bus.StartVoice(burst,take,0,0,false);
                }
                bus.Mix(actual,2);
                Check(bus.Rendered==before+80,"lost or duplicated a voice across a mixer queue resize");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        static void InterceptedPass(Battlefield map)
        {
            var from=new Vector3(24,.2f,70);
            var aim=from+Vector3.right*50;
            var shot=new Shot(from,aim,1,20,false,true,Weapon.Launcher,Strike.Ground);
            var wall=new Structure(0,"Ruin","Rubble",from.Ground()+Vector2.right*25,0,4,map.Routes);
            var path=ShotPath.First(map,from,aim,true,new(){wall});
            var listener=from.Ground()+Vector2.right*40;
            Check(!FieldAudio.Crossing(shot,22,from,listener,out var previous,out _,out _) && path.Wall==wall,
                "flyby ran ahead of the rocket");
            var hit=new Shot(shot,path,Strike.Wall,-1,2,shot.Fraction(2),false);
            Check(!FieldAudio.Crossing(hit,hit.LandingTick,previous,listener,out _,out _,out _) &&
                FieldAudio.Crossing(shot,shot.LandingTick,previous,listener,out _,out _,out _),
                "downrange pass ignored an interception or failed to return on a clear lane");
            var near=FieldEffects.RocketPoint(shot,.35f);
            Check(FieldAudio.Crossing(hit,hit.LandingTick,previous,near.Ground(),out var tip,out _,out float y) &&
                tip==hit.Impact && Mathf.Abs(y-near.y)<.001f,"late flyby lost the confirmed arc or swept past the wall");
        }

        static void Market(Battlefield map)
        {
            // A dense block followed by a live overlay used to exhaust the wall list.
            var market=new FieldAcoustics();
            market.Reset(map);
            var yard=new System.Collections.Generic.List<Site> { new Site { Type=Works.ForwardBase,
                Position=new Vector2(410,847), Side=1 } };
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
                Check(market.TileCount==81920 && market.PanelCount>96 && market.Trace(low).Gain<clear,
                    "dense market dropped a late sandbag panel");
                CompareRays(market,map);
                map.Defences.RemoveAt(map.Defences.Count-1);
            }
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
                if (moving.Transmission!=fresh.Transmission || moving.Gain!=fresh.Gain || moving.Cutoff!=fresh.Cutoff)
                    throw new InvalidOperationException($"Gliding changed direct sound from {at} to {ear.Focus}");
            }
        }

        static void ListenerResume()
        {
            bool paused=AudioListener.pause;
            float effects=FieldAudio.EffectsVolume;
            var chatter=SquadVoices.Chatter;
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
                for (int i=0;i<start;i++) game.Tick();
                Listen(false);
                int scheduled=audio.Scheduled;
                Listen(true);
                Listen(false);
                Check(audio.ActiveWarnings==2 && audio.Scheduled==scheduled,"shared pause lost or repeated audio");

                game.Tick();
                Listen(true);
                Check(audio.ActiveWarnings==0 && audio.ActiveMachines==0,"local menu kept stale audio");
                Listen(false);
                Check(audio.ActiveWarnings==2 && audio.PlayingSounds.Count(v=>v.Seek==Skirmish.Step)==2,
                    "current sounds did not resume at their elapsed time");
                scheduled=audio.Scheduled;
                // The event is still retained at +80 and gone on the next tick.
                for (int i=game.Ticks;i<end+81;i++) game.Tick();
                Listen(true);
                Listen(false);
                Check(game.Shells.Count==0 && audio.ActiveWarnings==0 && audio.ActivePaths==0 && !audio.PlayingSounds.Any() &&
                    audio.Scheduled==scheduled,"expired events replayed on menu close");
                game.AudioCheckPair(rig.SoundFocus);
                game.Tick();
                Listen(false);
                Check(audio.Scheduled==scheduled+2,"new audio lost after menu close");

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
                Check(audio.ActivePaths==paths+2,"coincident reports and impacts did not share one path per floor");
                Move(inside);
                var report=audio.PlayingSounds.Single(v=>v.Sound.Clip.name.StartsWith("Rifle",StringComparison.Ordinal));
                float open=report.Cutoff;
                var pair=audio.PlayingSounds.Where(v=>v.Sound.Clip.name.StartsWith("Machinegun",StringComparison.Ordinal)).ToArray();
                Check(pair.Length==2 && pair.Max(v=>v.Cutoff)==open && pair.Min(v=>v.Cutoff)<open,
                    "pending layers lost a voice or shared a path across floors");
                var blasts=audio.PlayingSounds.Where(v=>v.Sound.Clip.name.StartsWith("Burst",StringComparison.Ordinal)).ToArray();
                Check(blasts.Length==2 && blasts.Max(v=>v.Cutoff)==open && blasts.Min(v=>v.Cutoff)<open,
                    "moving the listener put both shell bursts on the ground floor");
                double cursor=report.Cursor;
                scheduled=audio.Scheduled;
                Move(outside);
                Check(report.Cutoff<open,"a moving listener bypassed the wall");
                Move(inside);
                Check(report.Cutoff==open && report.Cursor>cursor && report.Playing && audio.Scheduled==scheduled,
                    "crossing back lost, restarted or muffled the report");
                cursor=report.Cursor;
                Listen(true);
                Check(report.Cursor==cursor,"shared pause advanced the report");
                Move(inside-rig.SoundRight*3);
                Check(report.Pan>0 && report.Cursor>cursor && audio.Scheduled==scheduled,
                    "resumed on the old side or restarted the report");

                // Compare a zoom through the wall with a fresh approach at that same zoom.
                Move(outside,mix:false,span:28);
                float close=report.Cutoff;
                Move(outside,mix:false,span:42);
                float zoomed=report.Cutoff;
                Move(inside,mix:false,span:42);
                Move(outside,mix:false,span:42);
                Check(zoomed!=close && report.Cutoff==zoomed && audio.Scheduled==scheduled,
                    "zoom changed the wall path or restarted a report");
                Move(outside);
                float intact=report.Cutoff;
                farm.Integrity=.2f;
                Move(outside);
                float damaged=report.Cutoff;
                farm.Integrity=0;
                Move(outside);
                Check(intact<damaged && damaged<report.Cutoff && audio.Scheduled==scheduled+1,
                    "a stationary listener kept the old wall or repeated the collapse");

                // Cross the centreline during propagation, before the first audible block.
                var middle=new Vector2(FieldSize.Standard.Width/2,FieldSize.Standard.Height/2);
                var far=(middle+rig.North*52).World(1);
                game.AudioCheckShot(far,far,Weapon.Marksman);
                game.AdvancePoseClock();
                Move(middle-rig.SoundRight*3);
                bool Distant(BattleBus.Voice v) => v.Sound.Clip.name.StartsWith("Marksman",StringComparison.Ordinal);
                Check(!audio.PlayingSounds.Any(Distant),"distant report skipped its propagation delay");
                scheduled=audio.Scheduled;
                Move(middle+rig.SoundRight*3);
                Check(audio.PlayingSounds.Single(Distant).Pan<0 && audio.Scheduled==scheduled,
                    "delayed report arrived on the old side or repeated after a move");

                game.AdvancePoseClock();
                Move(middle); // Drain the marksman landing before counting the next launch.
                var across=rig.SoundRight*25;
                game.AudioCheckShot((middle-across).World(1),(middle+across).World(1),Weapon.Launcher);
                var flight=game.Shots[^1];
                int requested=audio.Requested;
                game.AdvancePoseClock();
                Move(middle);
                Check(audio.Requested==requested+1,"launcher scheduled a pass on its predicted path");
                while (game.Ticks<flight.LandingTick-2) game.AdvancePoseClock();
                Move(middle);
                Check(audio.PlayingSounds.Any(v=>v.Sound.Clip.name.StartsWith("Trail",StringComparison.Ordinal)),
                    "a late frame waited a second time for the already visible crossing");
                requested=audio.Requested;
                game.AdvancePoseClock();
                Move(middle+rig.SoundRight*18);
                Check(audio.Requested==requested,"moving ahead of a passing rocket repeated its trail");

                var radio=host.GetComponentsInChildren<AudioSource>()
                    .Single(s=>!s.ignoreListenerPause && !s.GetComponent<BattleBus>());
                AudioClip Dispatch(bool urgent=false)
                {
                    radio.Stop();
                    radio.clip=null;
                    game.OwnDesk.LogAt(game.Ticks,"Update",urgent);
                    Listen(false);
                    return radio.clip;
                }
                FieldAudio.EffectsVolume=1;
                SquadVoices.Chatter=Chatter.Reduced;
                Check(!Dispatch() && Dispatch(true),"reduced net keyed a routine update or muted an alert");
                SquadVoices.Chatter=Chatter.Full;
                var first=Dispatch();
                Check(first && Dispatch()!=first,"same-tick dispatch missed or repeated its squelch");
                FieldAudio.EffectsVolume=0;
                Listen(true);
                Check(radio.volume==0,"paused squelch ignored effects mute");
                FieldAudio.EffectsVolume=1;
                Listen(false);
                Check(radio.volume>0,"squelch stayed muted on resume");

                // Finish the crossing above. Keep both launches well ahead
                // of the public incoming warning, with the same listener.
                game.AdvancePoseClock();
                Move(middle);
                var rack=game.StageCheck(-1,Role.Katyusha,middle);
                var muzzle=middle.World(game.Map.Natural(middle)+6);
                var target=middle+Vector2.up*320;
                void Fire(bool witnessed)
                {
                    game.AdvancePoseClock();
                    game.QueueShell(rack,new FireMission { Effect=true },muzzle,target,140,witnessed,true);
                    Move(middle);
                }
                requested=audio.Requested;
                Fire(false);
                Check(audio.Requested==requested,"an unseen rocket rack announced its launch");
                Fire(true);
                Move(middle);
                Check(audio.Requested==requested+1 &&
                    audio.PlayingSounds.Count(v=>v.Sound.Clip==FieldFoley.RocketRush())==1,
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
                Check(audio.PlayingSounds.Count(v=>v.Sound.Clip.name.StartsWith("MortarIncoming",StringComparison.Ordinal) &&
                    v.Pan==0)>=2 && audio.PlayingSounds.Count(v=>v.Sound.Clip==FieldFoley.Dive(Role.Badger).clip)==1 &&
                    !audio.PlayingSounds.Any(v=>v.Sound.Clip==FieldFoley.Dive(Role.Katyusha).clip),
                    "a battery warning identified an unseen approach or lost a known dive");
            }
            finally
            {
                rig?.Detach();
                AudioListener.pause=paused;
                FieldAudio.EffectsVolume=effects;
                SquadVoices.Chatter=chatter;
                (RenderSettings.fog,RenderSettings.fogMode,RenderSettings.fogColor,
                    RenderSettings.fogStartDistance,RenderSettings.fogEndDistance)=fog;
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        static void Reports()
        {
            var pass=new FieldAudio.Heard { Segment=Vector2.right*12, Along=.25f };
            pass.Sweep(Vector2.up,12,0);
            Check(pass.Pan==0 && pass.EndPan==0,"a pass straight ahead moved sideways");
            pass.Sweep(Vector2.right,12,0);
            float approach=pass.Pan, depart=pass.EndPan;
            pass.Sweep(Vector2.left,12,0);
            Check(approach<0 && depart>-approach && pass.Pan==-approach && pass.EndPan==-depart,
                "turning before arrival lost the direction or length of a pass");
            pass.Sweep(Vector2.left,80,0);
            Check(pass.Pan>0 && pass.Pan<-approach,"a wider view kept the close stereo sweep");
            pass.Segment=default;
            pass.Sweep(Vector2.left,12,.3f);
            Check(pass.Pan==pass.EndPan && pass.Pan==pass.CenterPan,"a hidden source acquired a direction");

            BattleBus.Sound Load(string name) => BattleBus.Decode(Resources.Load<AudioClip>("Field/Sounds/"+name));
            string Rifle(int side,Faction faction,bool seen) => FieldAudio.Report(new Shot(Vector3.zero,Vector3.right,
                side,20,false,seen,Weapon.Rifle,Strike.Ground),faction);
            // The rifle voice belongs to the faction, whichever side fires it.
            string union=Rifle(1,Faction.Union,true), frontier=Rifle(1,Faction.Frontier,true);
            foreach (int side in new[]{1,-1})
                Check(Rifle(side,Faction.Union,true)=="Rifle" && Rifle(side,Faction.Frontier,true)=="RifleAK" &&
                    Rifle(side,Faction.Union,false)=="Rifle" && Rifle(side,Faction.Frontier,false)=="Rifle",
                    "visible rifles need faction voices and hidden shots need the anonymous cue");
            string Sniper(Faction faction,bool seen) => FieldAudio.Report(new Shot(Vector3.zero,Vector3.right,
                -1,20,false,seen,Weapon.Marksman,Strike.Ground,sniper:true),faction);
            Check(Sniper(Faction.Frontier,true)=="Sniper" && Sniper(Faction.Union,true)=="Sniper" &&
                Sniper(Faction.Frontier,false)=="Rifle" && Sniper(Faction.Union,false)=="Rifle","hidden sniper cue");
            for (int i=0;i<3;i++)
            {
                var sweep=Load("SniperPass"+i);
                var snap=Load("Snap"+i);
                Check(sweep.Samples.Length>snap.Samples.Length && sweep.Rate==snap.Rate,
                    "missing extended sniper pass");
            }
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
                        Check(!used[take] && (count==1 || last!=take),"repeated take in the shuffle or across its boundary");
                        used[take]=true;
                        last=take;
                    }
                }
            }
            foreach (string bank in new[]{union,frontier})
            for (int take=0;take<rifleTakes;take++)
            {
                var close=Load(bank+take);
                var distant=Load(bank+"Far"+take);
                Check(close.Clip!=distant.Clip && close.Rate==distant.Rate && close.Samples.Length==distant.Samples.Length,
                    $"unmatched rifle perspectives for {bank} take {take}");
            }
            // Start after a complete silent block. The next block must
            // contain the authored attack, even when the onset is delayed.
            var rifle=Load(union+"0");
            var shot=new BattleBus.Voice { Sound=rifle, Gain=1, Playing=true, Delay=559 };
            var block=new float[512];
            shot.Mix(block,1,rifle.Rate);
            Check(!shot.Started && block[511]==0,"early report");
            shot.Mix(block,1,rifle.Rate);
            float source=0, rendered=0;
            for (int i=0;i<rifle.Rate*3/1000;i++)
            {
                float x=rifle.Samples[i]*rifle.Trim;
                source+=x*x;
                rendered+=block[47+i]*block[47+i];
            }
            Check(source>0 && rendered>source*.72f && block[46]==0,"lost the opening crack");

            // The distant recording lasts longer. Both layers must start
            // together, with one logical voice until the final sample.
            var near=Load("Autocannon0");
            var far=Load("AutocannonFar0");
            VoiceCommands(near,far);
            float amount=FieldAudio.Perspective(48,12);
            Check(amount>0 && amount<1 && FieldAudio.Perspective(8,80)>amount,"missing middle distance");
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
                Check(pair.Playing==(direct.Playing || remote.Playing),"lost the longer tail");
                for (int i=0;i<mix.Length;i++)
                    Check(Mathf.Abs(mix[i]-Mathf.Sqrt(1-amount)*x1[i]-Mathf.Sqrt(amount)*x2[i])<.00001f,
                        "unaligned distance mix");
            }
            Check(tail && !pair.Playing,"distance mix did not finish");
            pair.Reset();
            Check(pair.Far==null && !pair.Started,"pooled voice retained previous layer");
        }

        static void HullContact()
        {
            var cues=new System.Collections.Generic.List<FieldAudio.Heard>(2);
            var point=new Vector2(23,7);
            var at=new FieldAudio.Heard { At=point, Pan=.4f, ListenerGain=.8f, Delay=.03f };
            void Land(Weapon weapon,bool seen,bool hit,float span=12)
            {
                cues.Clear();
                var shot=new Shot(Vector3.zero,point.World(1),-1,20,hit,seen,weapon,hit ? Strike.Armor : Strike.Ground);
                FieldAudio.HeavyLanding(shot,at,span,cues);
            }

            foreach (var weapon in new[]{Weapon.Cannon,Weapon.Autocannon,Weapon.Launcher})
            {
                Land(weapon,true,false);
                Check(cues.Count==1 && cues[0].Sound=="Burst","miss sounded like a vehicle hit");
                Land(weapon,false,false);
                float hiddenLevel=cues[0].Gain;
                Land(Weapon.Cannon,false,false);
                Check(cues[0].Gain==hiddenLevel,"unseen source identified by burst level");
                Land(weapon,true,true);
                Check(cues.Count==2 && cues[0].Sound=="Plate" && cues[1].Sound=="Crush","missing hull layers");
                var ring=cues[0];
                var body=cues[1];
                Check(ring.Delay==at.Delay && body.Delay>ring.Delay && body.Delay-ring.Delay<Skirmish.Step &&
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
                int start=Mathf.RoundToInt(ring.Delay*rate), low=Mathf.RoundToInt(body.Delay*rate);
                float Power(int from,int to)
                {
                    float sum=0;
                    for (int i=from;i<to;i++) sum+=block[i]*block[i];
                    return sum/(to-from);
                }
                Check(Power(0,start)==0 && Power(start,low)>.01f && Power(low,block.Length)>.01f,"silent or premature hull impact");
                Land(weapon,true,true,150);
                Check(cues[0].Gain>0 && cues[0].Gain<ring.Gain && cues[1].Gain==body.Gain,"distant hull detail");
                Land(weapon,false,true);
                var hidden=cues[1];
                Land(Weapon.Cannon,false,true);
                Check(cues[1].Gain==hidden.Gain && cues[1].PitchShift==hidden.PitchShift &&
                      cues[1].Delay==hidden.Delay,"unseen source identified by hull impact");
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
                Check(clip.SetData(signal,0),"return fixture");
                var voice=new BattleBus.Voice { Sound=new BattleBus.Sound(clip), Playing=true, Gain=.8f,
                    Return=new BattleBus.Send(wall,1,rate), Delay=frames-2 };
                int arrival=voice.Delay+Mathf.RoundToInt(wall.Delay*rate);
                float early=0, late=0, width=0;
                for (int first=0;first<rate;first+=frames)
                {
                    Array.Clear(block,0,block.Length);
                    if (voice.Playing) voice.Mix(block,2,rate,room);
                    room.Mix(block,2);
                    for (int i=0;i<frames;i++)
                    {
                        float l=block[2*i], r=block[2*i+1];
                        int t=first+i;
                        if (t==frames-2) Check(l>0 && l==r,"return changed the direct impulse");
                        if (t>frames+16 && t<arrival) Check(l==0 && r==0,"premature wall image");
                        if (t==arrival) Check(l>r && r>0,"reflection missed its side or delay");
                        if (t<arrival+rate/50) continue;
                        float power=l*l+r*r;
                        if (t<rate/4) { early+=power; width+=(l-r)*(l-r); }
                        if (t>rate/2) late+=power;
                    }
                }
                Check(early>0 && width>early*.25f && late>0 && late<early*.01f,"flat or unstable stereo decay");
                room.Clear();
                Array.Clear(block,0,block.Length);
                room.Mix(block,2);
                foreach (float x in block) Check(x==0,"mute left a pending reflection");
                voice.Reset();
                Check(voice.Return.Scatter==0,"pooled voice sent an anonymous sound to the room");
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }

        static void PlacementSounds()
        {
            double snap=0,turn=0;
            Check(FieldAudio.Detent(1,ref snap) && !FieldAudio.Detent(1.02,ref snap) &&
                FieldAudio.Detent(1.02,ref turn) && !FieldAudio.Detent(1.06,ref turn) &&
                FieldAudio.Detent(1.13,ref snap),"a noisy edge chattered, swallowed a turn or never rearmed");
            foreach (FoleyTone tone in Enum.GetValues(typeof(FoleyTone)))
            {
                if (tone<FoleyTone.Tab) continue;
                var clip=FieldFoley.Make(tone);
                try
                {
                    var pcm=new float[clip.samples];
                    Check(clip.GetData(pcm,0),"unreadable "+tone);
                    float peak=0;
                    foreach (float s in pcm) peak=Mathf.Max(peak,Mathf.Abs(s));
                    Check(peak>.02f && peak<1 && pcm[0]==0 && Mathf.Abs(pcm[^1])<.001f,
                        tone+" clipped, fell silent or lost its fade");
                }
                finally { UnityEngine.Object.DestroyImmediate(clip); }
            }
        }

        static void WaterLoop(AudioClip clip)
        {
            try
            {
                var samples=new float[clip.samples];
                Check(clip.GetData(samples,0),"unreadable "+clip.name);
                // Short impacts stand above a continuous, unclipped wash.
                int window=clip.frequency/100;
                float low=float.MaxValue,high=0;
                for (int i=0;i+window<=samples.Length;i+=window)
                {
                    float energy=0;
                    for (int j=i;j<i+window;j++)
                    {
                        Check(Mathf.Abs(samples[j])<1,"clipped or invalid water sound");
                        energy+=samples[j]*samples[j];
                    }
                    low=Mathf.Min(low,energy);
                    high=Mathf.Max(high,energy);
                }
                Check(low>0 && high>2*low,clip.name+" lost its background or distinct drops");
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }

        static void Rain()
        {
            WaterLoop(FieldAmbience.Synthesize(FieldAmbience.Sound.Rain,6));
            WaterLoop(FieldFoley.Make(FoleyTone.Bank,true));

            var storm=new Color(1,1,1);
            var puddles=new Color(0,1,1);
            var outside=FieldAmbience.RainMix(storm,storm,1,1);
            var inside=FieldAmbience.RainMix(storm,Color.clear,1,1);
            Check(inside.gain>0 && inside.gain<outside.gain && inside.cutoff<outside.cutoff,
                "roof did not soften rain");
            Check(FieldAmbience.RainMix(puddles,puddles,1,1).gain==0,"puddles kept the shower playing");
            Check(FieldAmbience.RainMix(storm,storm,1,0).gain==0 &&
                FieldAmbience.RainMix(storm,storm,0,1).gain==0,"muted or distant rain still audible");
            Check(FieldAmbience.BirdSong(1)==0 && FieldAmbience.BirdSong(.3f)>0 &&
                FieldAmbience.BirdSong(.3f)<FieldAmbience.BirdSong(0),"birds ignored the passing shower");

            // The shower has passed. Only the right wheel is in a rut.
            var wheels=new FieldAcoustics.WheelContact();
            wheels.Ground(FoleyTone.Grit,Color.clear,0,.5f,-.7f);
            Check(wheels.Soft==0 && wheels.Spray==0,"dry gravel sounded wet");
            var raised=wheels;
            raised.Ground(FoleyTone.Grit,puddles,0,.5f,.7f);
            wheels.Ground(FoleyTone.Grit,puddles,1,.5f,.7f);
            Check(raised.Soft==wheels.Soft && raised.Spray>0 && raised.Spray<wheels.Spray,
                "damp gravel sounded like a deep rut under the same shower");
            Check(wheels.Soft>0 && wheels.Soft<1 && wheels.Spray>0 && wheels.SprayPan>0,
                "water on one side softened the whole axle or lost direction");
            var drying=new FieldAcoustics.WheelContact();
            drying.Ground(FoleyTone.Grit,new Color(0,.15f,0),0,.5f,0);
            Check(drying.Soft>0 && drying.Soft<raised.Soft && drying.Spray<raised.Spray,
                "gravel did not return as the road dried");

            var phase=new FieldFoley.WheelPhase(.25f);
            phase.Advance(.5f,FieldFoley.DeckSpeed,.75f);
            float spray=phase.Seek(2,false), boards=phase.Seek(2,true);
            Check(spray>.25f && boards>spray,"spray and timber restarted at the same place after dry ground");
            phase.Advance(1,0,.75f);
            Check(phase.Seek(2,false)==spray && phase.Seek(2,true)==boards,"stationary wheels advanced");
            phase.Advance(2,FieldFoley.DeckSpeed,1);
            Check(Mathf.Approximately(phase.Seek(2,false),spray) && Mathf.Approximately(phase.Seek(2,true),boards),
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
            Check(motor.Traverse==0 && motor.SpeedFraction==0,"first sight invented a turn");
            Sample(right,-right);
            Check(motor.Traverse==0 && motor.SpeedFraction>0,"locked turret sounded during a hull pivot");
            Sample(left,-right);
            float holding=motor.Traverse;
            Check(holding>0 && holding<1 && motor.SpeedFraction>0,"held bearing lost the drive or took the long way round");
            Sample(left,-left,2*Skirmish.Step);
            Check(motor.Traverse>0 && motor.Traverse<holding && motor.SpeedFraction==0,"slow traverse drove the tracks");
            tank.Turn=1;
            Sample(left,-left);
            Check(motor.Traverse==0 && motor.SpeedFraction==0,"stopped motors kept running");
            Sample(Vector2.up,left,0);
            Check(motor.Traverse==0 && motor.SpeedFraction==0,"listener cut played missed motion");
            tank.Previous=tank.Position-Vector2.up*Skirmish.Step;
            Sample(Vector2.up,right);
            Check(Mathf.Abs(motor.Traverse-holding)<.001f && motor.Load>motor.SpeedFraction && motor.SpeedFraction>0,
                "lost traverse or engine pickup on departure");

            var truck=Profile.Roster[(int)Role.Hauler];
            foreach (var faction in new[]{Faction.Union,Faction.Frontier,Faction.FreeTowns})
            {
                var drive=VehicleLibrary.For(truck,faction);
                Check(drive.Model==truck.ModelFor(faction) && drive.Axles.Wheelbase>0,
                    faction+" delivery truck has no matching drive");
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
                Check(Mathf.Abs(dive.Length-FieldAudio.IncomingSeconds)<.001f && early>0 && late>4*early,
                    model.Family+" approach lost its crescendo or missed the warning window");
            }
            // FieldAudio decodes every clip at startup. Numbered takes are checked separately.
            var loops=VehicleLibrary.Field.SelectMany(v=>new[]{v.Engine,v.RunningGear}).ToHashSet();
            loops.UnionWith(new[]{"Fire","Hydraulic","Turret"});
            foreach (var clip in Resources.LoadAll<AudioClip>("Field/Sounds"))
                if (!char.IsDigit(clip.name[^1])) Check(loops.Remove(clip.name),"unexpected field loop "+clip.name);
            Check(loops.Count==0,"missing field loops "+string.Join(", ",loops));

            Rain();
            MonoPan();
            Reports();
            ListenerResume();
            HullContact();
            float previous=FieldAudio.RangeGain(0);
            for (int metres=1;metres<=700;metres++)
            {
                float current=FieldAudio.RangeGain(metres);
                Check(current>0 && current<previous,"flat or gated range at "+metres);
                previous=current;
            }
            var a=new Shell(Vector3.zero,Vector3.one,1,10,40,true,false,false,1);
            var b=new Shell(Vector3.zero,Vector3.one,1,10,40,true,false,false,2);
            Check(a.Seen(true).AudioId==a.AudioId && b.Seen(true).AudioId!=a.AudioId,"coincident round identity");
            foreach (float speed in new[]{.5f,1,2,3,4})
                Check(Mathf.Abs(FieldAudio.WarningTicks(speed)*Skirmish.Step/speed-1.6f)<.001f,
                    "incoming cue ends before impact at "+speed+"x");
            var rush=new FieldAudio.Heard { Gain=.9f, Delay=FieldAudio.TravelDelay(10) };
            var away=FieldAudio.BlastMix(.009f,550,rush);
            Check(away.gain>.7f && away.delay==10/343f,"camera cut dropped or delayed the blast");
            rush.Gain=.09f;
            rush.Delay=FieldAudio.TravelDelay(686);
            var toward=FieldAudio.BlastMix(1.2f,10,rush);
            Check(toward.gain==1.2f && toward.delay==2,"zoom-in detached the blast from the delayed rush");
            var unpaired=FieldAudio.BlastMix(.12f,514.5f,default);
            Check(unpaired.gain==.12f && unpaired.delay==1.5f,"unheard rush changed distant blast");
            rush.Distant=true;
            rush.Delay=.6f;
            Check(FieldAudio.BlastMix(1,10,rush,true)==FieldAudio.BlastMix(1,686,rush,true) &&
                FieldAudio.BlastMix(1,686,rush).delay==2 && FieldAudio.BlastMix(1,10,rush).delay==10/343f,
                "hidden blast exposed its range or a witnessed impact kept the anonymous delay");
            foreach (float remaining in new[]{.12f,.4f,1.2f,4.8f})
            {
                var timing=FieldAudio.RushTiming(1.6f,.4f,remaining);
                Check(timing.cursor>=.4f && timing.pitch>0 && timing.pitch<=3 &&
                    Mathf.Abs((1.6f-timing.cursor)/timing.pitch-remaining)<.001f,
                    "speed change lost the end of the rush");
            }
            Check(FieldAudio.ListenerScale(.05f,1,true)>=.8f &&
                FieldAudio.ListenerScale(.05f,1,false)<.1f &&
                FieldAudio.ListenerScale(1,.05f,false)==1,"camera transition lost event priority");
            var shortShot=new Shot(Vector3.zero,Vector3.right,1,20,false,true,Weapon.Rifle,Strike.Ground);
            var longShot=new Shot(Vector3.zero,Vector3.right*80,1,20,false,true,Weapon.Rifle,Strike.Ground);
            Shot Across(Weapon weapon) => new Shot(Vector3.zero,Vector3.right*55,1,20,false,true,weapon,Strike.Ground);
            var rocket=Across(Weapon.Launcher);
            var cannon=Across(Weapon.Cannon);
            var tracer=Across(Weapon.Autocannon);
            Check(shortShot.LandingTick<longShot.LandingTick && tracer.Flight<cannon.Flight &&
                cannon.Flight<rocket.Flight && rocket.Flight<1 &&
                Mathf.Approximately(rocket.Flight,(rocket.LandingTick-rocket.Tick)*Skirmish.Step),
                "projectiles lost distinct travel times or sound and landing clocks diverged");

            // Real rotated house layouts on level ground; no audio device,
            // frame clock or playback timing required.
            var flat=CheckTerrain.Flat();
            flat.roads=null;
            flat.relays[0]=new Vector2(80,80);
            flat.relays[2]=new Vector2(145,80);
            var map=new Battlefield(flat);
            VehicleMotors(map);
            var ear=new FieldAcoustics();
            var at=new Vector2(24,70);
            InterceptedPass(map);
            var source=(at+Vector2.right*4).World(1.38f);
            ear.Listen(map,at,Vector2.right,7,false);
            var right=ear.Trace(source,true);
            var far=ear.Trace((at+Vector2.right*14).World(1.38f));
            Check(right.Pan>.5f && right.Echo==0 && far.Gain<right.Gain && far.Cutoff<right.Cutoff,
                "open ground lost direction or distance");
            ear.Listen(map,at,Vector2.left,7,false);
            var left=ear.Trace(source);
            Check(Mathf.Abs(left.Pan+right.Pan)<.001f && left.Gain==right.Gain,"turn did not mirror stereo");
            ear.Listen(map,at,Vector2.left,7,true);
            Check(ear.Trace(source,true).Gain==0,"paused listener audible");
            ear.Listen(map,at,Vector2.left,7,false);
            Check(ear.Cut,"resume retained stale sounds");
            ear.Listen(map,at,Vector2.left,7,false);
            Check(!ear.Cut,"continuous listener reset");
            ear.Listen(map,at,Vector2.left,7,false,weather:(null,12,239));
            Check(!ear.Cut && ear.Holding(map,12,239) && !ear.Holding(map,12,240) && !ear.Holding(map,13,239),
                "shared pause and advancing weather used the same playback state");
            ear.Listen(map,at,Vector2.left,7,false,weather:(null,3,60));
            Check(ear.Cut,"rewind blended tyre noise from a later shower");
            ear.Listen(map,at,Vector2.left,150,false);
            Check(ear.Silent,"district retained local sounds");
            ear.Listen(map,at,Vector2.left,150,false);
            Check(!ear.Cut,"stationary district view kept resetting the mix");

            // The imported office is on the negative local X side of the
            // command tent. Trace parallel to it, then remove it from sight.
            var site=new Site { Type=Works.ForwardBase, Position=at, Yaw=37 };
            var sites=new System.Collections.Generic.List<Site>{site};
            Vector2 Yard(float x,float z) => Footprint.ToWorld(new Vector2(x,z),at,site.Yaw);
            FieldAcoustics.Path Office()
            {
                ear.Listen(map,Yard(-6,1),Vector2.right,7,false,sites);
                return ear.Trace(Yard(-6,2).World(1.38f),true);
            }
            var office=Office();
            float gap=6-site.Plan.Scale*(4.117f+2.447f/2);
            float extra=Mathf.Sqrt(1+4*gap*gap)-1;
            Check(Mathf.Abs(office.Delay*343-extra)<.0001f &&
                (office.Image-Yard(-6+2*gap,2)).sqrMagnitude<1e-8f,"echo missed the rotated office wall");
            float Door(float offset)
            {
                float x=.601f*site.Plan.Scale+offset;
                ear.Listen(map,Yard(x,-3),Vector2.right,7,false,sites);
                return ear.Trace(Yard(x,-1.7f).World(1.38f)).Gain;
            }
            Check(Door(0)==1 && Door(.75f)<1,"tent entrance did not scale with the yard");
            site.Side=-1;
            Check(Office().Echo==0,"unseen yard contributed a reflection");

            var low=source.Ground().World(.1f);
            var mid=at+Vector2.right*2;
            ear.Listen(map,at,Vector2.right,7,false);
            float clear=ear.Trace(low).Gain;
            map.Defences.Add((Works.Sandbags,mid-Vector2.up,mid+Vector2.up,-1));
            ear.Listen(map,at,Vector2.right,7,false);
            Check(ear.Trace(low).Gain==clear,"unseen work changed the mix");
            map.Defences[0]=(Works.Sandbags,mid-Vector2.up,mid+Vector2.up,1);
            ear.Listen(map,at,Vector2.right,7,false);
            Check(ear.Trace(low).Gain<clear && ear.Trace(source).Gain==right.Gain,"low wall ignored source height");

            var farm=map.Structures[0];
            var axis=(farm.ToWorld(Vector2.right)-farm.Center).normalized;
            FieldAcoustics.Path Front(Structure b,float x,float y=1.38f)
            {
                ear.Listen(map,b.ToWorld(new Vector2(x,-4)),axis,7,false);
                return ear.Trace(b.ToWorld(new Vector2(x,-1.8f)).World(y));
            }
            var open=Front(farm,0);
            var plaster=Front(farm,1.5f);
            var timber=Front(map.Structures[1],1.5f);
            var lintel=Front(farm,0,3.5f);
            Check(lintel.Gain<open.Gain && lintel.Gain>plaster.Gain,"passing the lintel switched the entire wall");
            Check(open.Gain>.95f && plaster.Gain<timber.Gain && timber.Gain<open.Gain &&
                plaster.Cutoff<timber.Cutoff && Front(farm,0,4.4f).Gain<.5f,"door, lintel or wall material lost");

            Vector2 Local(float x,float z) => farm.ToWorld(new Vector2(x,z));
            ear.Listen(map,Local(0,-1.7f),axis,7,false);
            var hall=ear.Trace(Local(1.8f,-1.7f).World(1.84f));
            ear.Listen(map,farm.Center,axis,7,false);
            var partition=ear.Trace(Local(1.8f,0).World(1.84f));
            var upstairs=ear.Trace(farm.Center.World(1.84f+Structure.Upstairs));
            float slab=map.Natural(farm.Center)+farm.Floor+Structure.Upstairs;
            Check(Mathf.Abs(ear.Trace(farm.Center.World(slab-.001f)).Gain-
                ear.Trace(farm.Center.World(slab+.001f)).Gain)<.01f,"floor crossing snapped the filter");
            Check(hall.Gain>.95f && partition.Gain<.7f && upstairs.Gain<.7f,"partition, passage or floor lost");

            float side=farm.Half.x+2;
            var beside=Local(side,0);
            ear.Listen(map,beside,axis,7,false);
            var reflection=ear.Trace(Local(side,1).World(1.38f),true);
            Check(reflection.Echo>.08f && reflection.Echo<.25f && ear.Pan(reflection.Image)<-.5f &&
                Mathf.Abs(reflection.Delay-(Mathf.Sqrt(17)-1)/343)<.0001f,"return missed finite wall or extra path length");
            Returns(reflection,44100);
            Returns(reflection,48000);
            var beyond=Local(-side,0).World(1.38f);
            var intact=ear.Trace(beyond);
            farm.Fortification=Structure.Fortified;
            ear.Listen(map,beside,axis,7,false);
            Check(ear.PathsChanged && ear.Trace(beyond).Gain<intact.Gain,"stationary ear missed fortification");
            farm.Fortification=0;
            farm.Integrity=.2f;
            ear.Listen(map,beside,axis,7,false);
            var damaged=ear.Trace(beyond);
            farm.Integrity=0;
            ear.Listen(map,beside,axis,7,false);
            Check(intact.Gain<plaster.Gain && damaged.Gain>intact.Gain && ear.Trace(beyond,true).Gain>.85f &&
                ear.Trace(Local(side,1).World(1.38f),true).Echo==0,"intervening walls survived collapse");

            // A new floor halfway along the path changes the sound even with both ends still.
            var crossing=at+Vector2.left*7;
            var across=(at+Vector2.left*14).World(1.38f);
            ear.Listen(map,at,Vector2.right,7,false);
            float before=ear.Trace(across).Gain;
            map.Excavate(crossing-Vector2.up,crossing+Vector2.up);
            ear.Listen(map,at,Vector2.right,7,false);
            Check(ear.PathsChanged && !ear.Cut && ear.Trace(across).Gain>before,
                "stationary listener missed the new trench floor or restarted the mix");
            ear.Listen(map,at,Vector2.right,7,false);
            Check(!ear.PathsChanged,"unchanged trench kept invalidating sound paths");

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
            Check(AcrossFarm()==screened,"removing off-axis buildings changed a surviving wall");
            farm.Integrity=0;
            Check(AcrossFarm()>screened,"a late wall was skipped or survived collapse");

            float crest=Mathf.PI*.5f;
            Check(FieldView.Exhale(crest-.1f,crest,.8f) && !FieldView.Exhale(crest,crest+.1f,.8f) &&
                !FieldView.Exhale(crest,crest,.8f) && !FieldView.Exhale(crest-.1f,crest,.1f) &&
                !FieldView.Exhale(6.2f,.1f,1),"duplicated or idle exhale");
        }
    }
}
