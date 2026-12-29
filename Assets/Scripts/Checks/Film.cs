#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // -check-views [-views "Foundry Yard 845 330 24; Foundry China 435 694 42 army=China parade; Foundry ChinaLow @0 @0 11 low=14"]
        // Pictures anywhere on either district: map, name, x, y and span in metres, then any of:
        //   inside          post a squad in the nearest building and select it, which opens the house. inside=Shut leaves it closed,
        //                   inside=Tenement takes the nearest one of that model, inside=Tenement,1 looks at its upper floor
        //   army=China      restart with that army
        //   parade          line up all that the army fields on the nearest open ground. @x @y then count from there
        //   parade=Tank,Line  only these, with here exactly on the place named. parade=Roles stands one soldier of every infantry role beside a rifleman
        //   lost            that army's headquarters has fallen
        //   wall=Sandbags   a finished wall of that kind, or wall=Trench, that turns a corner, with a second one built onto its side
        //   build=Bunker    a finished one on the nearest open ground. With inside, a squad mans it. build=Bunker,slope takes the
        //                   steepest ground within 150 m that the game still builds it on, and logs where that is
        //   here            the squad takes the place named exactly, not the nearest open ground: in a hedge, under trees
        //   follow          the camera goes along
        //   ride            on sortie, pose or roof, use the actual Follow lens on the subject
        //   start           with walk and follow, the film begins on the frame in which the first of them moves, not a second and a half later
        //   talk            with any film, the log names what the men in the picture say to each other and when. talk=shot with rest lets a squad
        //                   beside them open fire in the middle of their first conversation
        //   signs           the interface stays on, with that squad selected
        //   contact         log the displayed running gear on course or sprint, from rest. contact=only skips the pictures.
        //   stride=3        save every third picture of a silent vehicle take. Posing and contact measurements stay at 30 Hz.
        //   grade=up        replace the shell hole with a surveyed 12 degree rise. across for crossfall, lip for a 12 cm rise in one cell.
        //   still=0,20,40   only those seconds of a film. The scene plays as it does in the whole film
        //   face=300        the camera turned to that bearing, as the player turns it. The interface and the sound turn along
        //   only=a          draws only take a, only=100-199 only those pictures. The whole film runs, so several machines can share it
        //   sound           a film at thirty pictures a second also leaves what the speakers play during it, as a .wav of its name
        //   low=14 turn=30  degrees above the ground, and round from the player's view
        //   light=320       second of the day: 0 morning, noon 160 on Foundry or 200 on Red Salt
        //                   light=200,Overcast holds a choice from the settings instead: Afternoon, Overcast, Golden or Moonlight
        //   tone=neutral    use Neutral and the old field curve for this view only
        //   walls=old       use the original atlas on the two scanned houses for this view only
        //   plate=old       the Abrams paint before the steel scan, for this view only. With plate=worn beside it, parked also at 42 and 22 m
        //   size=3200x730   pixels
        //   scale=.64       drawn at that share of the resolution and enlarged as the game does it. scale=.64,plain only stretches it
        //   -siltline-upscaler unity.auto (native), amd.fsr1, unity.stp or apple.metalfx-{spatial,temporal}. -dual-bloom tests the fused blur.
        //   png             pictures without loss
        //   clouds          after the pictures, the smoke of the last one, how far everything is and the light go into <name>.clouds
        //   parts           after the pictures, the log tells what each part of that view takes: time and triangles, first of the
        //                   whole, then without the part, then with what a fight adds drawn twice (ChipWeigh)
        //   weigh           also list what the game holds in memory, heaviest first, in name.txt
        // and at most one scene. What each scene takes stands at its method, and Scenes has the list.
        const string Survey="Foundry Overview 640 512 2000; Foundry YardGate 238 40 60; Foundry Border 60 300 120; "+
            "Foundry Meadow 70 560 18; Foundry MeadowWide 70 560 90; Foundry Park 352 655 24; Foundry Rail 174 369 18; "+
            "Foundry SouthWorks 370 300 75; Foundry SouthWorksClose 370 300 24; Foundry SouthWorksInside 370 300 20 inside; "+
            "Foundry RailYard 845 330 90; Foundry RailYardClose 858 296 24; Foundry RailYardInside 845 330 20 inside; "+
            "RedSalt Overview 640 512 2000; RedSalt Border 60 600 300; RedSalt YardGate 160 40 60; "+
            "RedSalt Quarry 395 794 75; RedSalt Kilns 885 230 75; RedSalt KilnsInside 885 230 20 inside";
        static IEnumerator Views()
        {
            District? open=null;
            var stage=Vector2.zero;
            int fog=field.Prefs.FogOfWar.Selected;
            foreach (var line in (Value("-views") ?? Survey).Split(';',StringSplitOptions.RemoveEmptyEntries))
            {
                Film film;
                do
                {
                    film=new Film(line,stage);
                    yield return film.Run(open!=film.map || Tuned.On);
                    open=film.map;
                } while (Tuned.Again());
                stage=film.stage;
            }
            field.Prefs.FogOfWar.Choose(fog);
        }

        // So many pictures a second, however long the machine takes over each.
        sealed class FilmPace : IDisposable
        {
            readonly int before=Time.captureFramerate;
            internal FilmPace(int rate=30) => Time.captureFramerate=rate;
            public void Dispose() => Time.captureFramerate=before;
        }

        // Turns something on in the shaders for one film.
        sealed class FilmSwitch : IDisposable
        {
            readonly string key;
            readonly float original;
            internal FilmSwitch(string key)
            {
                this.key=key;
                original=Shader.GetGlobalFloat(key);
                Shader.SetGlobalFloat(key,1);
            }
            public void Dispose() => Shader.SetGlobalFloat(key,original);
        }

        // Drives the picture by hand while the field stands still: three pictures to a tick, and only the clock of the rules moves.
        sealed class HandClock
        {
            internal const int Samples=3;
            float phase;

            internal HandClock(float phase) => this.phase=phase;

            // The field's own camera flies to the place first. Then the field stops and the interface is gone.
            internal static IEnumerator CloseUp(FieldGame field,FieldHud hud,Vector2 center)
            {
                field.Rig.Inspect(center,true);
                yield return Frames(90);
                field.enabled=false;
                hud.canvas.enabled=false;
            }

            // The tick, if one begins with this picture, and the draw.
            internal void Play(int frame)
            {
                if (frame%Samples==0) game.AdvancePoseClock();
                Draw(frame);
            }

            internal void Draw(int frame) => Show(frame,Skirmish.Step/Samples);
            internal void Hold(int frame) => Show(frame,0);
            void Show(int frame,float passed)
            {
                phase+=passed;
                field.View.Display(lens,passed,phase,(frame%Samples+1f)/Samples,field.Picture,field.OpenRoofs);
            }
        }

        // One film: a place, a light and a lens, and the scene that plays before it. Every scene is a method of this
        // class in the file of whoever owns it, and a row in Scenes.
        sealed partial class Film
        {
            readonly string name;
            readonly string[] part;
            readonly Dictionary<string,string> ask;
            internal readonly District map;
            internal Vector2 stage;
            float span;
            // Every new match brings its own camera rig.
            RenderTexture picture;
            readonly string upscaler=Value("-siltline-upscaler");
            int rendered=-1;
            string skipped;
            string plate;
            Vector2 near,at;
            bool signs,free,ride,roping;
            int followLine,find,stride=1,shotFrame;
            Person airborneSubject,rider;
            Camp site;
            Vector2? lastLook;

            // The first word that was asked for plays. Several scenes take another scene's word as an option,
            // so the order counts. What follows a = is how the value has to begin.
            (string word,Func<string[],IEnumerator> play)[] Scenes => new (string,Func<string[],IEnumerator>)[]
            {
                ("ambush",Ambushed), ("ride=eyes",Eyes), ("ride=check",Follow), ("ride=eyecheck",Follow), ("ride=stop,",RideUp),
                ("ride=bend,",RideUp), ("ride=park,",Parked), ("ride=",Riding), ("camp",Camping), ("units",Formation),
                ("cost",Cost), ("manpads",Manpads), ("sortie",Airborne), ("drive",Driving), ("dig",Digging),
                ("fire",Firing), ("rake",Raking), ("squad",Running), ("work",Working), ("trench",Entrenching), ("walk",Walking), ("race",Racing),
                ("file",Filing), ("zoom",Zooming), ("day",Daytime), ("round",Rounding), ("cover",FromCover),
                ("kill",Killing), ("crowd",CrowdCost), ("aloft",AloftCost),
                ("volley",Volley), ("pod",Pod), ("course",Course), ("duel",Duel), ("hit",Duel), ("sprint",Sprint),
                ("crew",Crewed), ("board",Boarding), ("late",FirstSight), ("care",Treating), ("attack",Assaulting),
                ("over",Assaulting), ("cross",OverOpen), ("creep",Creeping), ("rest",AtEase), ("drag",Dragging), ("carry",Dragging),
                ("signal",Signalling), ("reaim",Reaiming), ("pose",Posing), ("leave",Leaving), ("screen",Screening),
                ("toss",Tossing), ("pivots",Pivoting), ("gun",GunTeam), ("hold",Holding), ("fly",Flying),
                ("ruin",Ruining), ("shell",Shelled), ("track",Thrown), ("roof",OnRoof), ("porch",OnPorch), ("bearers",Bearers),
                ("fallen",InRuin), ("match",Match), ("pan",Panning), ("storm",Storming),
                ("among",Among), ("burning",Burning), ("falling",Falling), ("loads",Loads), ("opening",Opening), ("faces",Faces), ("limp",Limping), ("mines",Mining), ("rifles",Rifles), ("bombs",Bombs), ("struck",Struck), ("overrun",Overrun), ("blaze",Blazing), ("about",About), ("cart",Carting), ("floors",Floors), ("freight",Freight), ("brake",Braking), ("rockets",Rockets), ("potshots",Potshots)
            };

            // What else a film can ask for, with its value where only that one will do. Any other word stops the film.
            const string Options=" across after alert army beside build cabin captions carrier contact downed empty every eye face follow fov grade only "+
                "height here hull inside light lost low matched out parade part parts path play plate=old plate=worn plates png portrait reach "+
                "reference rider road ropes scale settle shots signs size sound start still stride support take talk tank things "+
                "tilt tone=neutral turn visit wall walls=old weigh with worn wound wreck zone ";

            internal Film(string line,Vector2 stage)
            {
                this.stage=stage;
                part=line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                ask=part.Skip(5).Select(o => o.Split('=')).ToDictionary(o => o[0],o => o[^1]);
                map=Enum.Parse<District>(part[0]);
                name=part[0]+part[1];
                span=Number(part[4]);
                foreach (var (key,wish) in ask)
                    Require(Options.Contains($" {key} ") || Options.Contains($" {key}={wish} ") || Scenes.Any(s => s.word.Split('=')[0]==key) ?
                        null : $"{name}: no film knows {key}={wish}");
            }

            internal IEnumerator Run(bool move)
            {
                using var oldLook=ask.ContainsKey("tone") ? new NeutralLook() : null;
                using var oldWalls=ask.ContainsKey("walls") ? new FilmSwitch("_OldWalls") : null;
                ask.TryGetValue("plate",out plate);
                using var paintTrial=plate=="old" ? new FilmSwitch("_OldPlate") : null;
                if (move)
                {
                    yield return Deploy(map);
                    if (!Flag("-fog")) field.Prefs.FogOfWar.Choose(0);
                }
                bool formation=ask.ContainsKey("units");
                bool fought=ask.TryGetValue("match",out var battle);
                if (fought)
                {
                    var wish=battle.Split(',');
                    FieldGame.ReplaySeed=int.Parse(wish[0]);
                    // goal4500: as the farm tools fight that seed. The computer has both seats from the start and the towns are played for that many points.
                    string goal=Array.Find(wish,w => w.StartsWith("goal",StringComparison.Ordinal));
                    bool farm=goal!=null;
                    field.Restart(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Enum.Parse<Faction>(wish[1]),thornFaction:Enum.Parse<Faction>(wish[2]),
                        aiMask:farm ? 3 : 2,townTarget:farm ? int.Parse(goal[4..]) : Town.Default));
                    FieldGame.ReplaySeed=null;
                    if (!field.Paused) field.Act(Action.Pause);
                    if (!farm) game.EnableDuel();
                    // Nobody holds the mouse. The house under its resting place would explain itself for the whole film.
                    field.Prefs.Hints.Choose(0);
                    yield return null;
                }
                else if (ask.TryGetValue("army",out var army) || formation)
                {
                    field.Restart(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:army==null ? Faction.Union : Enum.Parse<Faction>(army)));
                    // Hiding the HUD takes a frame. Start both comparisons on the same tick boundary.
                    if (ask.TryGetValue("ride",out var take) && take=="eyes" && !ask.ContainsKey("matched") && !field.Paused)
                        field.Act(Action.Pause);
                    yield return null;
                }
                signs=formation || fought || ask.ContainsKey("signs") || ask.ContainsKey("fallen");
                if (!signs) yield return CleanView();
                else if (field.Minimal) yield return PressKey(UnityEngine.InputSystem.Key.F2);
                bool scaled=ask.TryGetValue("scale",out var fraction);
                field.Video.Held=scaled ? Number(fraction.Split(',')[0]) : null;
                field.Video.Stretched=scaled && fraction.EndsWith("plain");
                if (ask.TryGetValue("face",out var toward))
                {
                    // Turned as the player turns it: interface, markers and sound turn along.
                    typeof(FieldCamera).GetProperty(nameof(FieldCamera.Bearing)).SetValue(rig,Number(toward));
                    typeof(FieldCamera).GetField("bearingGoal",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(rig,Number(toward));
                }
                if (!field.Paused) field.Act(Action.Pause);
                near=new Vector2(Number(part[2]),Number(part[3]));
                if (ask.TryGetValue("light",out var second))
                {
                    var wish=second.Split(',');
                    string choice=wish.Length>1 ? wish[1] : "Day cycle";
                    int held=Array.FindIndex(field.Prefs.Lighting.Labels,l=>l.StartsWith(choice,StringComparison.Ordinal));
                    Require(held>=0 ? null : $"{name}: no light called {choice}");
                    field.Prefs.Lighting.Choose(held);
                    field.SetPhase(Number(wish[0]));
                }
                if (ask.TryGetValue("parade",out var only)) near=stage=Parade(near,only=="parade" ? null : only.Split(','),ask.ContainsKey("here"));
                at=part[2][0]=='@' ? stage+rig.Right*near.x+rig.North*near.y : near;
                if (ask.TryGetValue("build",out var works))
                {
                    var wish=works.Split(',');
                    var type=Enum.Parse<Works>(wish[0]);
                    var plan=Blueprint.Of(type);
                    float Fall(Vector2 q)
                    {
                        var ground=Enumerable.Range(0,9).Select(i => game.Map.Natural(q+new Vector2((i%3-1)*plan.Width,(i/3-1)*plan.Depth)*.5f)).ToArray();
                        return ground.Max()-ground.Min();
                    }
                    bool Fits(Vector2 q) => game.Map.ClearPlot(q,8);
                    var middle=at;
                    at=wish.Length==1 ? Clear(game.Map,at,Fits) :
                        (from i in Enumerable.Range(0,76*76)
                        let q=new Vector2(Mathf.Round(middle.x/4)+i%76-38,Mathf.Round(middle.y/4)+i/76-38)*4
                        where game.Map.Size.Inside(q,10) && Fits(q) && game.Placement(game.Own,type,q,0,finishing:true)==null
                        orderby Fall(q) descending
                        select q).First();
                    Debug.Log($"VIEW {name}: {type} at {at.x:F0},{at.y:F0}, the ground falls {Fall(at):F2} m across it");
                    game.Complete(new Assignment { Type=type,Start=at,End=at });
                }
                if (ask.ContainsKey("lost"))
                {
                    game.Own.Sites[0].Lost=true;
                    game.Own.Sites[0].Capture=1;
                    game.Tick();
                }
                if (ask.TryGetValue("inside",out var roof))
                {
                    var room=roof.Split(',');
                    var house=game.Structures.Where(b => b.Capacity>0 && !b.Collapsed && (room[0] is "inside" or "Shut" || b.Model==room[0])).OrderBy(b => (b.Center-at).sqrMagnitude).First();
                    var squad=game.StageCheck(1,Role.Line,house.Door);
                    Require(game.Garrison(game.Groups.First(g => g.Id==squad.Id),house) ? null : $"No squad could hold {house.Name}");
                    for (int i=0;i<90*Production.TicksPerSecond && house.Inside<Mathf.Min(house.Capacity,squad.People.Length);i++) game.Tick();
                    Require(house.Inside>0 ? null : "Nobody got into "+house.Name);
                    for (int i=0;i<20*Production.TicksPerSecond && squad.People.Any(p => p.Inside && !p.AtPost);i++) game.Tick();
                    at=house.Center;
                    if (roof!="Shut") field.Act(Action.Group,squad.Id);
                    if (room.Length>1) field.View.InspectLevel(house,int.Parse(room[1]));
                    Debug.Log($"VIEW {name}: {house.Inside} soldiers in {house.Name} ({house.Model}) at {at}");
                }
                if (ask.TryGetValue("wall",out var kind))
                {
                    var type=Enum.Parse<Works>(kind);
                    at=Plot(at,8);
                    foreach (var (from,to) in new[]{ (at-rig.Right*6,at),(at,at+rig.North*6),(at-rig.Right*3,at-rig.Right*3-rig.North*4) })
                        if (type==Works.Trench) game.Map.Excavate(from,to);
                        else game.Map.Fence(type,from,to);
                }
                picture=target;
                if (ask.TryGetValue("size",out var size))
                {
                    var side=size.Split('x');
                    CaptureTarget(picture=CaptureBuffer(int.Parse(side[0]),int.Parse(side[1])));
                }
                var pose=(lens.transform.position,lens.transform.rotation,lens.orthographicSize,lens.farClipPlane,lens.fieldOfView);
                free=ask.ContainsKey("low") || ask.ContainsKey("turn") || ask.ContainsKey("fly") || ask.ContainsKey("round");
                if (ask.TryGetValue("camp",out var camped))
                {
                    site=Camp.Of(game.Map,ask.TryGetValue("visit",out var visit) ? int.Parse(visit) : 0).Copy();
                    Vector4 Spot(string text) { var n=text.Split(',').Select(Number).ToArray(); return new(n[0],n[1],n[2],n.Length>3 ? n[3] : 0); }
                    if (ask.TryGetValue("eye",out var eye)) (site.Eye,site.Bearing)=(new(Spot(eye).x,Spot(eye).y),Spot(eye).z);
                    if (ask.TryGetValue("height",out var up)) site.Height=Number(up);
                    if (ask.TryGetValue("tilt",out var down)) site.Tilt=Number(down);
                    if (ask.TryGetValue("fov",out var open2)) site.View=Number(open2);
                    if (ask.TryGetValue("tank",out var a)) site.Tank=Spot(a);
                    if (ask.TryGetValue("carrier",out var b)) site.Carrier=Spot(b);
                    if (ask.TryGetValue("support",out var c)) site.Support=Spot(c);
                    if (ask.TryGetValue("beside",out var h)) site.Beside=Spot(h);
                    (string,Vector4)[] Kit(string text) => text.Split('/').Select(w => (w.Split(':')[0],Spot(w.Split(':')[1]))).ToArray();
                    if (ask.TryGetValue("things",out var d)) site.Things=Kit(d);
                    if (ask.TryGetValue("squad",out var f)) site.Squad=f.Split('/').Select(q => (Vector3)Spot(q)).ToArray();
                }
                ride=ask.ContainsKey("ride");
                followLine=ask.TryGetValue("rider",out var ropeLine) ? int.Parse(ropeLine) : 0;
                roping=ask.ContainsKey("ropes");
                find=ask.TryGetValue("settle",out var settleTime) ? Mathf.RoundToInt(Number(settleTime)*30) : 45;
                bool wasEnabled=lens.enabled;
                if (ask.TryGetValue("stride",out var interval))
                {
                    stride=int.Parse(interval);
                    Require(stride>0 && 30%stride==0 && !ask.ContainsKey("sound") &&
                        (ask.ContainsKey("sprint") || ask.ContainsKey("course") && ask.ContainsKey("contact") ||
                         ask.ContainsKey("duel") || ask.ContainsKey("hit") || ask.ContainsKey("pod") || ask.ContainsKey("volley") ||
                         ask.ContainsKey("kill") || ask.ContainsKey("leave") || ask.ContainsKey("drive") || ask.ContainsKey("downed"))
                        ? null : $"{name} requires a silent 30 Hz vehicle take and a stride dividing 30");
                }
                // Save submits its own camera request. Avoid rendering the skipped frames to the window.
                if (Tuned.On || ask.ContainsKey("stride") || ask.ContainsKey("only") || ask.ContainsKey("still") && !ask.ContainsKey("match")) lens.enabled=false;
                if (upscaler==null) yield return Scene();
                else yield return CompareLens();
                Listen(null);
                if (ride && field.Following)
                {
                    yield return Escape();
                    for (int i=0;i<60 && rig.LowView;i++) yield return null;
                    Require(rig.OnField ? null : name+" did not release the Follow lens");
                }
                if (!free && !ride && site==null && !rig.LowView)
                {
                    Require(rig.OnField ? null : name+" lost its field lens");
                    // Unity projects the centre and edges. Steering must invert them at the held height.
                    var centre=rig.FieldCentre;
                    var middle=lens.WorldToViewportPoint(centre);
                    var edge=lens.WorldToViewportPoint(centre+lens.transform.right*(rig.Span*lens.aspect*.5f));
                    Require(Mathf.Abs(middle.x-.5f)+Mathf.Abs(middle.y-.5f)+Mathf.Abs(edge.x-1)<.001f ?
                        null : $"{name} changed the ground framing: {middle}, {edge}");
                    foreach (var uv in new[]{new Vector2(.1f,.1f),new Vector2(.9f,.9f)})
                    {
                        var ground=rig.ViewCorner(uv);
                        var held=rig.PointerPoint(lens.ViewportToScreenPoint(uv),out _);
                        var shown=lens.WorldToScreenPoint(held);
                        Require(shown.z>0 && Vector2.Distance(shown,lens.ViewportToScreenPoint(uv))<1 ?
                            null : $"{name} projected the pick at {uv} to {shown}");
                        var focus=rig.FocusFor(ground,uv,rig.Span,held.y-rig.Pivot);
                        Require((focus-rig.Focus).magnitude*lens.pixelHeight/rig.Span<1 ?
                            null : $"{name} lost the held ground at {uv} ({focus} instead of {rig.Focus})");
                    }
                    Debug.Log($"LENS {name}: vertical {lens.fieldOfView:F2}, centre width {rig.Span*lens.aspect:F2} m");
                }
                if (ask.ContainsKey("weigh")) Weigh(name);
                if (ask.ContainsKey("clouds")) SaveClouds();
                if (ask.ContainsKey("parts"))
                {
                    // The view as it stands, with nobody else drawing it.
                    bool drawing=field.enabled;
                    field.enabled=false;
                    Debug.Log("PARTS "+name);
                    foreach (var _ in ChipWeigh.Run(field.View,rig,field.Video,field,here:true)) yield return null;
                    field.enabled=drawing;
                    field.View.Effects.Storm.Stage(null);
                }
                Debug.Log($"VIEW {name}: {game.Company.Faction} at {at}, span {lens.orthographicSize*2:F1} m, "+
                    $"pitch {lens.transform.eulerAngles.x:F0}, bearing {lens.transform.eulerAngles.y:F0}, tick {game.Ticks}");
                if (free)
                {
                    lens.transform.SetPositionAndRotation(pose.position,pose.rotation);
                    (lens.orthographicSize,lens.farClipPlane,lens.fieldOfView)=(pose.orthographicSize,pose.farClipPlane,pose.fieldOfView);
                    rig.RefreshHaze();
                }
                lens.enabled=wasEnabled;
                if (picture!=target)
                {
                    CaptureTarget(target);
                    picture.Release();
                    Destroy(picture);
                }
                if (field.Paused) field.Act(Action.Pause);
            }

            // A camera stack disables STP. Keep the HUD at output resolution with the usual capture composite.
            IEnumerator CompareLens()
            {
                var data=lens.GetUniversalAdditionalCameraData();
                var stack=data.cameraStack;
                Require(stack.Count==1 && stack[0]==hud.canvas.worldCamera && data.renderPostProcessing &&
                    !lens.allowDynamicResolution && picture.antiAliasing==1 ? null : "Incompatible comparison camera");
                Require(field.Video.Held is float scale && (upscaler=="unity.auto" ? scale==1 : scale>0 && scale<.95f)
                    ? null : "Specify native scale=1 or a reduced comparison scale");
                Require(upscaler!="unity.stp" || STP.IsSupported() && UniversalRenderPipeline.asset.isStpUsed
                    ? null : "STP unavailable on this device or stripped from this build");
                Require(upscaler!="amd.fsr1" || FSRUtils.IsSupported() ? null : "FSR unavailable");
                var overlay=stack[0];
                void Finished(ScriptableRenderContext _,Camera camera)
                {
                    if (camera==lens && camera.targetTexture==picture) rendered=Time.frameCount;
                }
                // A registered MetalFX device can still reject a particular resolution.
                void Warning(string text,string _,LogType type)
                {
                    if (type==LogType.Warning && new[]{"upscal","MetalFX","STP","TAA"}.Any(word=>text.Contains(word,StringComparison.OrdinalIgnoreCase)))
                        skipped=text;
                }
                stack.RemoveAt(0);
                RenderPipelineManager.endCameraRendering+=Finished;
                Application.logMessageReceived+=Warning;
                try
                {
                    lens.enabled=!Application.isBatchMode;
                    if (!lens.enabled) comparison=picture;
                    field.Video.CompareLens(upscaler,Flag("-dual-bloom"));
                    yield return Scene();
                    Require(skipped);
                }
                finally
                {
                    comparison=null;
                    RenderPipelineManager.endCameraRendering-=Finished;
                    Application.logMessageReceived-=Warning;
                    stack.Insert(0,overlay);
                    field.Video.CompareLens(null);
                }
            }

            IEnumerator Scene()
            {
                foreach (var (word,play) in Scenes)
                {
                    int cut=word.IndexOf('=');
                    string key=cut<0 ? word : word[..cut];
                    if (ask.TryGetValue(key,out var wish) && (cut<0 || wish!=key && wish.StartsWith(word[(cut+1)..],StringComparison.Ordinal)))
                        return play(wish.Split(','));
                }
                return Still();
            }

            IEnumerator Still()
            {
                rig.Frame(at,span);
                yield return SettleSurvey();
                Aim(at);
                yield return Frames(30);
                yield return Shoot(name);
            }

            // Stands there and looks that way from the start.
            Section Squad(Role role,Vector2 post,Vector2 facing,int side=1)
            {
                var squad=game.StageCheck(side,role,post);
                squad.ReplayFace(facing);
                return squad;
            }

            // One vehicle exactly there, not on the nearest road, looking that way from the start.
            Person Hull(Role role,Vector2 post,Vector2 facing,int side=1) => Hull(Profile.Roster[(int)role],post,facing,side);
            Person Hull(Profile model,Vector2 post,Vector2 facing,int side=1)
            {
                var hull=game.StageCheck(side,model,post).Leader;
                hull.Previous=hull.Position=post;
                hull.ReplayFace(facing);
                return hull;
            }

            // The nearest place with that much open ground around it.
            Vector2 Plot(Vector2 near,float room) => Clear(game.Map,near,q => game.Map.ClearPlot(q,room));

            // Seconds of the battle that nobody films, fewer once it has happened. True if it did.
            bool Pass(float seconds,Func<bool> done=null)
            {
                for (int i=0;i<seconds*Production.TicksPerSecond && done?.Invoke()!=true;i++) game.Tick();
                return done?.Invoke()==true;
            }

            // The picture settles on that place while the battle stands still. Then it goes on.
            IEnumerator Ready(Vector2 middle,float? wide=null)
            {
                yield return Settle(middle,wide ?? span);
                field.Act(Action.Pause);
            }

            static float Number(string text) => float.Parse(text.TrimStart('@'),System.Globalization.CultureInfo.InvariantCulture);

            Section BoardSquad(Section vehicle)
            {
                var hull=vehicle.Leader;
                var squad=game.StageCheck(1,Role.Line,hull.Position-hull.Facing*9);
                game.Tick();
                Require(game.Board(game.Groups[squad.Id],game.Groups[vehicle.Id]));
                int Aboard() => squad.People.Count(p => p.Aboard);
                // Headquarters can only give the men an order once their roll call has come from inside the vehicle.
                for (int i=0;i<90*Production.TicksPerSecond && (Aboard()<squad.People.Length || game.SeatsUsed(game.Groups[vehicle.Id])==0);i++) game.Tick();
                Require(Aboard()==squad.People.Length ? null : $"{name}: only {Aboard()} got in");
                Require(game.SeatsUsed(game.Groups[vehicle.Id])>0 ? null : $"{name}: nobody reported from inside the vehicle");
                return squad;
            }

            void SelectRider(Section team,int member=-1)
            {
                field.Act(Action.Group,team.Id);
                Require(field.First==game.Groups[team.Id] ? null : name+" could not select "+team.Role);
                if (member>=0) field.Act(Action.Inspect,member);
            }

            void Aim(Vector2 subject,float height=float.NaN,float round=0)
            {
                if (ride) return;
                if (!free) { rig.Frame(subject,span); return; }
                // The field camera leaves its lens alone while its own pose doesn't change.
                bool tilted=ask.TryGetValue("low",out var low);
                var rotation=Quaternion.Euler(tilted ? Number(low) : lens.transform.eulerAngles.x,
                    rig.Bearing+round+(ask.TryGetValue("turn",out var turn) ? Number(turn) : 0),0);
                // A low lens stands just far enough back that the foot of the picture still meets the ground, in front of any house.
                // Any other keeps the game's distance, or it would cut the nearest houses open.
                float distance=tilted ? 8+span*.5f/Mathf.Tan(rotation.eulerAngles.x*Mathf.Deg2Rad) : FieldCamera.DistanceAt(span);
                lens.orthographicSize=span*.5f;
                lens.fieldOfView=FieldCamera.FieldAngle(span,distance);
                if (rider!=null)
                {
                    var slide=rider.Descent;
                    float feet=slide==null ? game.Map.PhysicalHeight(subject)+rider.FloorHeight :
                        slide.Floor+slide.Drop*(1-slide.Progress(game.Ticks,Mathf.Clamp01(field.AirTick-game.Ticks)));
                    height=feet+Skirmish.TorsoHeight(true,Stance.Stand);
                }
                else if (float.IsNaN(height))
                {
                    if (airborneSubject?.Flight is { } flight)
                    {
                        float level=Mathf.Lerp(flight.PreviousLevel,flight.Level,field.AirTick-game.Ticks);
                        // Both ends of the rope belong to the same rendered instant.
                        if (roping && !ask.ContainsKey("cabin")) level=(level+game.Helicopters.FlightGround(airborneSubject.Team,subject))*.5f;
                        height=level+1.5f;
                    }
                    else height=game.Map.Elevation(subject);
                }
                lens.transform.SetPositionAndRotation(subject.World(height)-rotation*Vector3.forward*distance,rotation);
                Landscape.Haze(lens,rotation,distance,span);
                if (!tilted) return;
                // The field's haze is measured for a steep view. A low one looks along the ground for much longer.
                RenderSettings.fogStartDistance=distance+60;
                RenderSettings.fogEndDistance=distance+500;
            }

            static bool Mine(string file,string mine,int figures)
            {
                if (mine.Split('-') is not { Length:2 } ends) return mine.Contains(file[^(figures+1)]);
                int picture=int.Parse(file[^figures..]);
                return picture>=int.Parse(ends[0]) && picture<=int.Parse(ends[1]);
            }

            // The smoke by itself can be drawn, counted and compared outside the game from this.
            void SaveClouds()
            {
                var far=new RenderTexture(picture.width,picture.height,0,RenderTextureFormat.RFloat);
                Graphics.Blit(Shader.GetGlobalTexture("_CameraDepthTexture"),far);
                var read=UnityEngine.Rendering.AsyncGPUReadback.Request(far,0);
                read.WaitForCompletion();
                using (var file=new BinaryWriter(File.Create(Path.GetFullPath(Path.Combine(Application.dataPath,"../../"+name+".clouds")))))
                {
                    file.Write(picture.width);
                    file.Write(picture.height);
                    foreach (var matrix in new[]{ lens.worldToCameraMatrix,GL.GetGPUProjectionMatrix(lens.projectionMatrix,true) })
                        for (int i=0;i<16;i++) file.Write(matrix[i]);
                    foreach (var word in new[]{ "_MainLightPosition","_MainLightColor","unity_FogColor","unity_FogParams","_ZBufferParams","_ProjectionParams",
                        "unity_SHAr","unity_SHAg","unity_SHAb","unity_SHBr","unity_SHBg","unity_SHBb","unity_SHC","_FieldSky","_FieldShade" })
                    {
                        var value=Shader.GetGlobalVector(word);
                        for (int i=0;i<4;i++) file.Write(value[i]);
                    }
                    file.Write(Shader.GetGlobalFloat("_FieldLux"));
                    foreach (var fire in Shader.GetGlobalVectorArray("_FieldFlashes") ?? new Vector4[12]) for (int i=0;i<4;i++) file.Write(fire[i]);
                    field.View.Effects.Write(file);
                    file.Write(read.GetData<byte>().ToArray());
                }
                Destroy(far);
            }

            // The light as the dust takes it, while the field's own clock stands.
            void Dusk() => field.Video.UpdateLighting(map,site?.Second ?? field.Phase,title:site!=null,storm:field.View.Effects.Storm);

            // storm=12,20     the wall of dust, or on Foundry the fog, that is there after 12 seconds, or began 60 seconds ago with -60,
            //                 filmed for 20 seconds. The battle goes on meanwhile. With camp it is seen from the camp.
            //                 storm=12,20,Line,Tank has these units of ours stand there.
            IEnumerator Storming(string[] wish)
            {
                for (int i=2;i<wish.Length;i++) game.StageCheck(1,Enum.Parse<Role>(wish[i]),Plot(at+new Vector2(14*(i%2),12*(i/2-1)),4));
                yield return Settle(at,span);
                field.View.Effects.Storm.Stage(Number(wish[0])+find/30f);
                if (field.Paused) field.Act(Action.Pause);
                yield return FindFeet(() => at,Dusk);
                yield return Roll(name,Number(wish[1]),() => at,Dusk);
                field.Act(Action.Pause);
                // What it costs is measured with the front where the film left it.
                field.View.Effects.Storm.Stage(ask.ContainsKey("parts") ? Number(wish[0])-Number(wish[1]) : null,held:true);
            }

            // Joints are only right after the pose pass, and one-frame scenery is gone by the end of the frame.
            IEnumerator Shoot(string file,System.Action settle=null,int figures=3)
            {
                Tuned.Await();
                if (shotFrame++%stride!=0) { yield return posed; yield break; }
                if (ask.ContainsKey("sound") && file.EndsWith(new string('0',figures),StringComparison.Ordinal)) Listen(file[..^figures]);
                if (ask.TryGetValue("only",out var mine) && !Mine(file,mine,figures)) { yield return posed; yield break; }
                if (Tuned.Another()) { yield return posed; yield break; }
                if (upscaler==null) yield return SavePosed(file,picture,!ask.ContainsKey("png"),settle);
                else
                {
                    // Render requests redraw a frame. Read the real camera once, with history even between sampled stills.
                    pendingStill=settle;
                    yield return posed;
                    Require(skipped);
                    Require(rendered==Time.frameCount ? null : "Missing comparison frame "+file);
                    Save(file,picture,!ask.ContainsKey("png"),rendered:true);
                }
            }

            // So many seconds or until it is done, 30 pictures a second, always on what the scene names.
            // A fixed length of more than a thousand pictures counts in four figures, so they stay in order and only= can share them out.
            IEnumerator Roll(string file,float length,Func<Vector2> subject,System.Action each=null,float round=0,Func<bool> done=null)
            {
                using var pace=new FilmPace();
                var only=ask.TryGetValue("still",out var marks) ? marks.Split(',').Select(t => Mathf.RoundToInt(Number(t)*30)).ToArray() : null;
                string said=null;
                int figures=done==null && length*30>1000 ? 4 : 3;
                Tuned.Await();
                for (int i=0;i<length*30 && done?.Invoke()!=true;i++)
                {
                    each?.Invoke();
                    Aim(subject(),round:round);
                    yield return null;
                    var talk=field.Voices.Nearby;
                    if (ask.ContainsKey("talk") && talk.Caption!=said)
                        Debug.Log($"VIEW {file} {i/30f:F1} s: {((said=talk.Caption)==null ? "they are quiet" : $"{talk.Heading}: {said}")}, {game.Shots.Count(shot => game.Ticks-shot.Tick<Production.TicksPerSecond)} shots in the last second");
                    if (only==null || only.Contains(i)) yield return Shoot(file+i.ToString("D"+figures),() => Aim(subject(),round:round),figures);
                }
            }

            // After a jump in time everybody has to find his feet. That second and a half stays off the film.
            IEnumerator FindFeet(Func<Vector2> subject,System.Action each=null,float round=0)
            {
                using var pace=new FilmPace();
                for (int i=0;i<find;i++)
                {
                    each?.Invoke();
                    Aim(subject(),round:round);
                    yield return null;
                }
            }

            Vector2 Drawn(Person p) => Vector2.Lerp(p.Previous,p.Position,field.AirTick-game.Ticks);

            // A wreck is at its place of rest at once by the rules and slides there in the picture. The camera goes along with that.
            Vector2 Trailing(Person p)
            {
                var to=Drawn(p);
                lastLook=lastLook is { } was && !p.Mobile ? Vector2.MoveTowards(was,to,Mathf.Max(.12f,Vector2.Distance(was,to)*.08f)) : to;
                return lastLook.Value;
            }

            static Vector2 Mean(IEnumerable<Vector2> places) => new(places.Average(q => q.x),places.Average(q => q.y));
            static Vector2 Middle(IEnumerable<Person> men) => Mean(men.Select(p => p.Position));
            Vector2 Amid(IEnumerable<Person> men) => Mean(men.Select(Drawn));
            Vector2 Amid(Section team) => Amid(team.People);
        }
    }
}
#endif
