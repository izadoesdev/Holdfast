using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Siltline.Editor
{
    public static class FieldChecks
    {
        [MenuItem("Siltline/Test FOB Alder")]
        // -check <Name> runs one field check, e.g. -check Battle.
        public static void Run()
        {
            FieldArt.Prepare();
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-check");
            if (at<0 || at+1>=args.Length) { Debug.Log(CheckArt()+" "+Verify()); return; }
            var check=typeof(FieldChecks).GetMethod(args[at+1],System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            if (check==null) throw new InvalidOperationException("No field check named "+args[at+1]);
            try { Debug.Log($"{args[at+1]} passed: "+check.Invoke(null,check.GetParameters().Length>0 ? new object[]{ Vale.Load() } : null)); }
            catch (System.Reflection.TargetInvocationException e) { throw e.InnerException; }
        }

        // unity run <project> -- -executeMethod Siltline.Editor.FieldChecks.Build
        //     -buildOutput <path.app> [-il2cpp] [-development]
        public static void Build()
        {
            var args=Environment.GetCommandLineArgs();
            FieldArt.Prepare();
            int at=Array.IndexOf(args,"-buildOutput");
            string output=at>=0 && at+1<args.Length ? args[at+1] : "Builds/Siltline.app";
            bool il2cpp=Array.IndexOf(args,"-il2cpp")>=0;
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,
                il2cpp ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x);
            PlayerSettings.enableFrameTimingStats=true;
            var scenes=Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes,s => s.enabled),s => s.path);
            var report=BuildPipeline.BuildPlayer(scenes,output,BuildTarget.StandaloneOSX,
                Array.IndexOf(args,"-development")>=0 ? BuildOptions.Development : BuildOptions.None);
            var summary=report.summary;
            Debug.Log($"Siltline build {summary.result} {(il2cpp?"IL2CPP":"Mono")} {summary.totalSize/1048576f:F0} MB in {summary.totalTime}");
            if (summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Field check failed: "+detail);
        }

        static void Advance(Skirmish game,int seconds)
        {
            for(int i=0;i<seconds*20;++i) game.Tick();
        }

        public static string Verify()
        {
            Vale vale=Vale.Load();
            string camera=Camera(vale);
            Opening(vale);
            Orders(vale);
            Intel(vale);
            Rescue(vale);
            string combat=Combat();
            Construction(vale);
            string works=Labour(vale);
            string defences=Defences(vale);
            string buildings=Buildings(vale);
            string movement=Movement(vale);
            string battle=Battle(vale);
            return $"Alder passed: {camera}, quiet opening, barracks by hand, purchases, comms, independent orders, rescue, {combat}, earthworks, {works}, {defences}, {buildings}, {movement}, {battle}.";
        }

        // The camera moves only when steered, zooms a fixed step per notch about
        // the cursor, keeps a dragged point under the cursor, never jolts over the
        // river and never sticks at the edge of the district.
        static string Camera(Vale vale)
        {
            var map=new Battlefield(vale);
            var lens=new GameObject("Check lens").AddComponent<UnityEngine.Camera>();
            try
            {
                lens.aspect=1.6f;
                var rig=new FieldCamera(lens,map);
                const float dt=1/60f;
                var center=new Vector2(lens.pixelWidth,lens.pixelHeight)*.5f;
                void Run(int frames,CameraInput input) { for (int i=0;i<frames;i++) rig.Steer(dt,input); }

                Run(120,new CameraInput{Pointer=center});
                var still=(rig.Focus,rig.Span,rig.Bearing,lens.transform.position);
                Run(600,new CameraInput{Pointer=center});
                Require(still==(rig.Focus,rig.Span,rig.Bearing,lens.transform.position),"camera moved with no input");

                float before=rig.Span;
                rig.Steer(dt,new CameraInput{Pointer=center,Wheel=1});
                Run(90,new CameraInput{Pointer=center});
                Require(Mathf.Abs(rig.Span/before-Mathf.Exp(-.18f))<.01f,$"one notch zoomed {rig.Span/before:F3}");
                float settled=rig.Span;
                Run(300,new CameraInput{Pointer=center});
                Require(rig.Span==settled,"zoom kept going after the wheel stopped");

                Vector3 Hold(Vector2 screen) => Ground(lens,screen,rig).World(PivotHeight(lens,rig));
                var screen=new Vector2(lens.pixelWidth,lens.pixelHeight);
                var corner=Vector2.Scale(screen,new Vector2(.82f,.78f));
                var held=Hold(corner);
                for (int i=0;i<4;i++) rig.Steer(dt,new CameraInput{Pointer=corner,Wheel=-1});
                Run(240,new CameraInput{Pointer=corner});
                float slip=((Vector2)lens.WorldToScreenPoint(held)-corner).magnitude;
                Require(slip<6,$"zoom slid the ground under the cursor by {slip:F1} px");

                var grab=Vector2.Scale(screen,new Vector2(.35f,.45f));
                var pull=Vector2.Scale(screen,new Vector2(.19f,.13f));
                var gripped=Hold(grab);
                rig.Steer(dt,new CameraInput{Pointer=grab,Grab=true});
                for (int i=1;i<=30;i++) rig.Steer(dt,new CameraInput{Pointer=grab+pull*(i/30f),Grab=true});
                float drag=((Vector2)lens.WorldToScreenPoint(gripped)-(grab+pull)).magnitude;
                Require(drag<3,$"dragged ground slipped {drag:F1} px from the cursor");
                Require(rig.Steered,"drag not reported as steering");
                Run(240,new CameraInput{Pointer=grab+pull});
                float after=((Vector2)lens.WorldToScreenPoint(gripped)-(grab+pull)).magnitude;
                Require(after<3,$"view drifted {after:F1} px after the drag ended");

                // Pan over the middle bridge: the picture moves the same distance
                // every frame, with no step where the ground drops to the water.
                rig.Center(new Vector2(vale.middle[108]-60,138));
                Vector3 Picture() => lens.transform.position-lens.transform.forward*Vector3.Dot(lens.transform.position,lens.transform.forward);
                var last=Picture();
                float slowest=float.MaxValue, fastest=0;
                for (int i=0;i<150;i++)
                {
                    rig.Steer(dt,new CameraInput{Pointer=center,Pan=Vector2.right});
                    var now=Picture();
                    float step=(now-last).magnitude;
                    last=now;
                    if (i<40) continue;
                    slowest=Mathf.Min(slowest,step);
                    fastest=Mathf.Max(fastest,step);
                }
                float lift=fastest/slowest-1;
                Require(lift<.05f,$"picture jolted {lift:P0} crossing the river");

                Run(900,new CameraInput{Pointer=center,Pan=Vector2.right,Fast=true});
                var edge=rig.Focus;
                Run(20,new CameraInput{Pointer=center,Pan=Vector2.left});
                Require((rig.Focus-edge).magnitude>2,"stuck at the district edge");
                return $"camera steady, {1-Mathf.Exp(-.18f):P0} zoom per notch, cursor held to {slip:F1} px, pan even to {lift:P0}";
            }
            finally { UnityEngine.Object.DestroyImmediate(lens.gameObject); }
        }

        // The level of the point the lens is centred on, and where a screen
        // point meets that level.
        static float PivotHeight(UnityEngine.Camera lens,FieldCamera rig)
        {
            var axis=lens.transform.forward;
            var origin=lens.transform.position;
            float along=Mathf.Abs(axis.x)>Mathf.Abs(axis.z) ? (rig.Focus.x-origin.x)/axis.x : (rig.Focus.y-origin.z)/axis.z;
            return origin.y+axis.y*along;
        }

        static Vector2 Ground(UnityEngine.Camera lens,Vector2 screen,FieldCamera rig)
        {
            float pivot=PivotHeight(lens,rig);
            var ray=lens.ScreenPointToRay(screen);
            return ray.GetPoint((pivot-ray.origin.y)/ray.direction.y).Ground();
        }

        public static string CheckArt()
        {
            foreach (Role role in Enum.GetValues(typeof(Role)))
            {
                var model=Resources.Load<GameObject>("Field/Models/"+role);
                Require(model && Resources.Load<Texture2D>("Field/Portraits/"+role),"missing art: "+role);
                if (!Profile.Roster[(int)role].Human) continue;
                var skin=model.GetComponentInChildren<SkinnedMeshRenderer>();
                Require(skin && skin.bones.Length>=13,role+" skin");
                var animation=model.GetComponentInChildren<Animation>();
                foreach (string clip in new[]{"Stand","Walk","Run","Limp","Crouch","Down","Help","Work","Carry","Signal","Scramble","Vault",
                    "Throw","Dive","Drag","Dead","Prone","Crawl","Aim","KneelAim","ProneAim","CrouchWalk"})
                    Require(animation && animation[clip]!=null && animation[clip].length>.3f,role+" missing "+clip);
            }
            foreach (var model in new[]{"Farm","Mill","Stores","Fir0","Command","Cut","Clinic","Hauler","Frame","Hangar","Bridge","Barn","DistantPerson"})
                Require(Resources.Load<GameObject>("Field/Models/"+model),"missing "+model);
            foreach(var shader in new[]{"Current","AmberGround","Ink","Weather"})
                Require(!ShaderUtil.ShaderHasError(Resources.Load<Shader>("Field/"+shader)),shader+" errors");
            Require(Resources.Load<Texture2D>("Field/Print").width==2048 && Resources.Load<Texture2D>("Field/Canopy"),"missing map or UI");
            return "Skin, clips, chart and river assets present.";
        }

        static void Opening(Vale vale)
        {
            var game=new Skirmish(vale);
            Require(game.Bases==1 && game.Groups.Count==3 && game.Groups[0].Role==Role.Engineer &&
                game.Groups[1].Role==Role.Mole && game.Groups[2].Role==Role.Mole,"starting roster");
            Require(game.Map.Cuts.Count==0 && game.Personnel==0,"no prebuilt trenches or recruits");
            Require(game.Deploy(Role.Line,out _)!=null && game.Supplies==100,"personnel gate");
            var positions=new List<Vector2>();
            foreach(var g in game.Groups) foreach(var p in g.People) positions.Add(p.Position);
            for(int i=1;i<=1200;i++)
            {
                game.Tick();
                int index=0;
                foreach(var g in game.Groups)
                {
                    Require(!g.ActiveOrder && g.Issued==0,"unsolicited dispatch");
                    for(int m=0;m<g.People.Length;m++)
                        Require(game.FriendlyMotion(g,m,1).Position==positions[index++],"uncommanded movement");
                }
                if(i==299) Require(game.Personnel==0,"freight credited before unloading");
                if(i==300) Require(game.Supplies==190 && game.Personnel==12,"first arrival");
            }
            Require(game.Personnel==24 && game.Supplies==280,"next arrival");
            // Platoons come from a barracks the crew builds by hand.
            Require(game.Deploy(Role.Line,out _)=="Build a barracks first","barracks gate");
            var site=ClearSite(game,Works.Barracks,vale.home+new Vector2(-4,26));
            Require(game.Commission(Works.Barracks,site,site)==null,"barracks order");
            Require(game.Supplies==190 && game.Personnel==22,"barracks price");
            var crew=game.Groups[0];
            float walked=0;
            for (int t=0;t<20*120 && game.Producer(Works.Barracks)==null;t++)
            {
                var before=crew.Position;
                game.Tick();
                walked+=(crew.Position-before).magnitude;
            }
            Require(game.Producer(Works.Barracks)!=null && game.Slots==9,"barracks built by hand");
            Require(walked>5 && (crew.Position-site).magnitude<12,$"crew walked {walked:F0} m to the site");
            float supplies=game.Supplies;
            int people=game.Personnel;
            Require(game.Deploy(Role.Line,out var recruits)==null && recruits.People.Length==12,"platoon size");
            Require(game.Personnel==people-12 && game.Supplies==supplies-100,"platoon price charged");
            Require((recruits.Position-site).magnitude<30,"platoon mustered at the barracks");
            Require(game.Deploy(Role.Warden,out _)=="Build a motor pool first","motor pool gate");
            Require(game.Prebuild(Works.MotorPool)!=null,"motor pool fixture");
            for (int t=0;t<20*60 && game.Supplies<140;t++) game.Tick();
            supplies=game.Supplies;
            people=game.Personnel;
            string bought=game.Deploy(Role.Warden,out var carrier);
            Require(bought==null,"vehicle purchase: "+bought+$" ({game.Supplies} supplies, {game.Personnel} people)");
            Require(game.Personnel==people-2 && game.Supplies==supplies-140,"vehicle price charged");
            Advance(game,10);
            Require(!recruits.ActiveOrder && !carrier.ActiveOrder,"idle recruits");
            Require(game.Supplies>=Profile.Roster[(int)Role.Mole].Cost || game.Deploy(Role.Mole,out _)!=null,"no overspending");
            game.Company.Supplies+=2000;
            game.Company.Personnel+=200;
            while (game.Count<game.Slots)
            {
                string error=game.Deploy(Role.Line,out var platoon);
                Require(error==null,"fill roster with idle units: "+error);
                Require(platoon.Number==game.Count.ToString() && !platoon.ActiveOrder,"stable company number or idle order");
            }
            int personnel=game.Personnel;
            Require(game.Deploy(Role.Scout,out _)!=null && game.Personnel==personnel,"over-cap purchase");
        }

        // Open ground for a building near a point, the way a player would pick it.
        static Vector2 ClearSite(Skirmish game,Works type,Vector2 near,Vector2 run=default,Func<Vector2,bool> also=null)
        {
            for (int i=0;i<600;i++)
            {
                float angle=i*2.39996f, reach=14+i*.2f;
                var p=near+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                if (game.CheckWork(type,p,p+run)==null && (also==null || also(p))) return p;
            }
            throw new InvalidOperationException("Field check failed: no site for "+type+": "+game.BuildError(type));
        }

        // Engineers lay a sandbag wall and wire and raise a bunker by hand.
        // Sandbags give cover and stop vehicles; wire stops people on foot;
        // a platoon then mans the bunker's five firing posts.
        static string Defences(Vale vale)
        {
            var game=new Skirmish(vale);
            Advance(game,100);
            var a=ClearSite(game,Works.Sandbags,vale.home+new Vector2(0,24),new Vector2(8,0));
            var b=a+new Vector2(8,0);
            Require(game.Commission(Works.Sandbags,a,b)==null,"sandbag order");
            int Ours() { int n=0; foreach (var line in game.Map.Defences) if (line.side>0) ++n; return n; }
            for (int t=0;t<20*90 && Ours()==0;t++) game.Tick();
            Require(Ours()>=1,"sandbag wall built");
            var middle=(a+b)*.5f;
            var beside=middle+Vector2.up*.9f;
            Require(game.Map.Sheltered(beside) && game.Map.Routes.Free(beside,Travel.Foot),"cover behind the wall");
            Require(!game.Map.Routes.Free(middle,Travel.Wheel),"vehicles stopped by sandbags");
            // The crew is free again once its report of the finished job reaches the command post.
            for (int t=0;t<20*40 && game.BuildError(Works.Wire)!=null;t++) game.Tick();
            var c=ClearSite(game,Works.Wire,vale.home+new Vector2(-6,-26),new Vector2(0,10),p => game.Map.Routes.Free(p+new Vector2(0,5),Travel.Wheel));
            var d=c+new Vector2(0,10);
            Require(game.Commission(Works.Wire,c,d)==null,"wire order");
            for (int t=0;t<20*90 && Ours()<2;t++) game.Tick();
            Require(Ours()>=2 && !game.Map.Routes.Free((c+d)*.5f,Travel.Foot) && game.Map.Routes.Free((c+d)*.5f,Travel.Wheel),
                $"wire stops people, not vehicles: {Ours()} lines, foot {game.Map.Routes.Free((c+d)*.5f,Travel.Foot)}, wheel {game.Map.Routes.Free((c+d)*.5f,Travel.Wheel)}, crew {game.Groups[0].Task} {game.Groups[0].Activity}, jobs {game.WorksInProgress.Count}");
            var spot=ClearSite(game,Works.Bunker,vale.home+new Vector2(10,20));
            Require(game.Commission(Works.Bunker,spot,spot)==null,"bunker order");
            Structure Built(Vector2 at,string model)
            {
                foreach (var b in game.Structures) if (b.Model==model && (b.Center-at).sqrMagnitude<1) return b;
                return null;
            }
            for (int t=0;t<20*150 && Built(spot,"Bunker")==null;t++) game.Tick();
            var bunker=Built(spot,"Bunker");
            Require(bunker!=null,"bunker built");
            Require(bunker.Capacity==5 && bunker.Fortification==Structure.Fortified,"bunker posts and protection");
            game.Prebuild(Works.Barracks);
            Advance(game,50);
            Require(game.Deploy(Role.Line,out var line)==null,"platoon for the bunker");
            Require(game.Garrison(line,bunker),"man the bunker");
            for (int t=0;t<20*90 && bunker.Inside<5;t++) game.Tick();
            Require(bunker.Inside==5 && bunker.Side==1,$"bunker manned by {bunker.Inside}");
            return $"sandbags, wire, {bunker.Name} manned by {bunker.Inside}";
        }

        static void Orders(Vale vale)
        {
            var game=new Skirmish(vale);
            var group=game.Groups[0];
            var initial=group.Position;
            Require(game.Move(group,new Vector2(91,108)),"move across river");
            game.Tick();
            Require(group.Pending && initial==group.Position,"instant order or reply");
            Advance(game,5);
            Require(!group.Pending && group.Position!=initial,"missing acknowledgement");
            Require(game.Groups[1].Issued==0 && game.Groups[2].Issued==0,"unselected diggers dispatched");
            game.UpdateCourse(group);
            Require(group.Course.Count>0 && group.Place=="C4","destination or planned route missing");
            Advance(game,55);
            Require(group.Position.x>86,"crew failed to cross bridge");
            Require(!game.SetRally(new Vector2(vale.middle[83],83)) && !game.HasRally,"rally in open water");
            game.SetRally(new Vector2(55,114));
            Require(game.Deploy(Role.Scout,out var team)==null && team.Pending,"explicit rally order");
            game.ClearRally();
            Require(game.Deploy(Role.Medic,out var idle)==null && !idle.Pending && team.Pending,"clearing rally affected existing orders");
        }

        static void Intel(Vale vale)
        {
            var map=new Battlefield(vale);
            Vector2 home=vale.home, at=new Vector2(51,111);
            Require(!map.ClearView(home-Vector2.right*9,1.5f,home+Vector2.right*9,1.5f),"occluded personal view");
            Require(map.ClearView(at,1.5f,at+Vector2.right*2,1.5f),"open personal view");
            var source=new Section(0,-1,Role.Scout,"Observer",at,-1,map,1);
            var first=new CommandPost();
            var second=new CommandPost();
            first.Register(source);
            second.Register(source);
            var report=new RollCall(source,0);
            first.Receive(report,0);
            second.Receive(report,0);
            var radio=new Radio(first,home);
            var sighting=new Sighting(3,1,"Observer",at+Vector2.right*7,Vector2.right,Role.Line);
            source.Leader.See(sighting);
            radio.Share(source.Leader,sighting,false);
            Require(!source.People[1].Heard.HasValue && first.Contacts.Count==0,"instant omniscience");
            radio.Advance(11);
            Require(source.People[1].Heard.HasValue && !source.People[1].Seen.HasValue && first.Contacts.Count==0,"local reports");
            var own=new Force(-1,home,"Test",0);
            string Plan(Commander c) { var text=""; foreach (var d in c.Orders) text+=d.Kind+" "+d.Point+" "+d.Reason+";"; return text; }
            var general=new Commander(own,null,vale.relays,null);
            general.Think(first,11);
            var quiet=Plan(general);
            source.Leader.Position+=new Vector2(32,-24);
            var same=new Commander(own,null,vale.relays,null);
            same.Think(second,11);
            Require(Plan(same)==quiet && first.Units[0].Position==at,"live position leak");
            radio.Advance(80);
            Require(first.Contacts.Count==1 && second.Contacts.Count==0,"shared command pictures");
            first.Receive(new Sighting(3,0,"late",Vector2.zero,Vector2.left,Role.Scout),85);
            Require(first.Contacts[3].Position==sighting.Position,"out-of-order report");
            general.Think(first,170);
            Require(Plan(general).Contains("Defend"),"commander ignored a report near its FOB: "+Plan(general));
            first.Expire(800);
            Require(first.Contacts.Count==0,"expired contact");
            var routine=new RollCall(source,801);
            source.Safe=true;
            first.Receive(new RollCall(source,801),807);
            first.Receive(routine,809);
            Require(first.Units[0].Safe,"same-tick report reversed a confirmed arrival");
        }

        static void Rescue(Vale vale)
        {
            var map=new Battlefield(vale);
            var team=new Section(0,1,Role.Line,"Lantern",new Vector2(53,106),-1,map,0);
            var member=team.People[2];
            member.Health=Condition.Injured;
            member.Strain=.58f;
            for(int i=0;i<40;i++) member.Step(map,i);
            Require(member.Duty==Duty.SeekingShelter || member.Duty==Duty.Resting || member.Sheltered ||
                member.Stance==Stance.Prone,"individual shelter");
            var medic=new Section(1,1,Role.Medic,"Field",member.Position,-1,map,20).Leader;
            medic.Assist(map,member);
            for(int i=0;i<112;i++) medic.Step(map,i);
            Require(member.Health==Condition.Fit && team.People[1].Duty==Duty.Waiting,"aid without moving everyone");
            var casualty=team.People[3];
            casualty.Health=Condition.Unable;
            casualty.Position=new Vector2(54,103);
            var buddy=team.People[4];
            buddy.Position=casualty.Position+Vector2.right;
            buddy.Assist(map,casualty);
            int experience=buddy.Experience;
            bool carried=false;
            for(int i=0;i<625;i++) { buddy.Step(map,i); carried|=casualty.Duty==Duty.Evacuated; }
            Require(carried && casualty.Health==Condition.Fit && buddy.Experience>experience,"buddy rescue");

            var alone=team.People[5];
            alone.Wound(true);
            var helped=team.People[6];
            helped.Wound(true);
            medic.Position=helped.Position;
            for (int i=1;i<=1800;i++)
            {
                if (i==1700) medic.Assist(map,helped);
                medic.Step(map,i);
                alone.Step(map,i);
                helped.Step(map,i);
                if (i==1799) Require(alone.Health==Condition.Unable,"premature bleed-out");
            }
            Require(alone.Health==Condition.Dead && !alone.Mobile,"unattended casualty survived");
            for (int i=1801;i<=2300;i++) { medic.Step(map,i); helped.Step(map,i); }
            Require(helped.Health==Condition.Fit,"late medic failed to save casualty");
            medic.Assist(map,alone);
            Require(alone.Helper==null,"rescue assigned to the dead");
        }

        static string Combat()
        {
            // A flat strip at the west edge isolates the comparison from terrain,
            // buildings, base healing and unrelated operation forces.
            var vale=Vale.Load();
            vale.props=Array.Empty<Vale.Prop>();
            Array.Clear(vale.levels,0,vale.levels.Length);
            var at=new Vector2(25,213);
            Skirmish Encounter(float gap,out Section open,out Section dug,bool excavate=true)
            {
                var game=new Skirmish(vale);
                open=game.StageCheck(1,Role.Line,at);
                dug=game.StageCheck(-1,Role.Line,at+Vector2.right*gap);
                if (excavate) game.Map.Excavate(dug.Destination-Vector2.up*10,dug.Destination+Vector2.up*10);
                for (int i=0;i<12;i++)
                {
                    var offset=Vector2.up*((i-5.5f)*1.45f);
                    foreach (var s in new[]{open,dug})
                    {
                        var p=s.People[i];
                        p.Position=p.Goal=p.Previous=s.Destination+offset;
                    }
                }
                return game;
            }
            var fight=Encounter(30,out var exposed,out var trench);
            var samples=new List<VisibleEnemy>();
            fight.VisibleEnemies(1,samples);
            Require(samples.Count==12 && fight.Headquarters.Contacts.Count==0,"direct sight depends on radio");
            Advance(fight,40);
            int Hits(Section team)
            {
                int n=0;
                foreach (var p in team.People) n+=p.Injuries;
                return n;
            }
            int losses=Hits(exposed),protectedLosses=Hits(trench);
            Require(losses>=6 && losses>=2*protectedLosses,$"trench comparison {losses} vs {protectedLosses} wounds");
            foreach (var p in exposed.People) p.Wound(true);
            fight.Tick();
            fight.VisibleEnemies(1,samples);
            Require(samples.Count==0 && fight.Headquarters.Contacts.Count>0,"reported enemies visible after loss of sight");
            Advance(fight,100);
            Require(!fight.Groups[exposed.Id].Ready && fight.Groups[exposed.Id].Present==0,"dead members counted as available");
            var equal=Encounter(30,out var a,out var b,false);
            Advance(equal,5);
            int opening=Hits(a)+Hits(b);
            Advance(equal,35);
            int sustained=Hits(a)+Hits(b);
            Require(opening<12 && sustained>opening+5,$"equal platoons: {opening} wounds at 5s, {sustained} at 40s");
            var close=Encounter(18,out _,out var defenders);
            bool thrown=false,dived=false;
            for (int i=0;i<240;i++)
            {
                close.Tick();
                foreach (var g in close.Grenades)
                    if (g.Side>0 && close.Map.Sheltered(g.Landing.Ground())) thrown=true;
                foreach (var p in defenders.People) dived|=p.DiveUntil>close.Ticks;
            }
            Require(thrown && dived,$"trench grenade thrown={thrown}, dive={dived}");
            var map=new Battlefield(vale);
            var scout=new Section(0,1,Role.Scout,"Test",at,-1,map,0).Leader;
            scout.Suppress(at+Vector2.right*25,.58f,0);
            scout.Step(map,1);
            Require(scout.Stance==Stance.Prone && scout.Health==Condition.Fit,"no cover: prone without injury");
            scout.Suppress(at+Vector2.right*25,1,2);
            scout.Accept(map,at+Vector2.right*10,1);
            scout.Step(map,2);
            Require(scout.Position==at && scout.Pinned,"advanced while pinned");
            scout.Accept(map,at-Vector2.right*10,2);
            scout.Step(map,3);
            Require(scout.Position.x<at.x,"pinned scout ignored a withdrawal");
            var carrier=new Section(0,1,Role.Warden,"Carrier",at,-1,map,5).Leader;
            carrier.Wound(false);
            carrier.Wound(false);
            Require(carrier.Mobile,"carrier disabled before third hit");
            carrier.Wound(false);
            Require(!carrier.Mobile,"carrier survived three hits");
            var wall=at+Vector2.right*5;
            map.Fence(Works.Sandbags,wall-Vector2.up*5,wall+Vector2.up*5);
            var guard=new Section(0,1,Role.Guard,"Test",at,-1,map,0).Leader;
            guard.Suppress(at+Vector2.right*25,.58f,0);
            for (int i=1;i<65;i++) guard.Step(map,i);
            Require(map.Sheltered(guard.Position) && guard.Stance==Stance.Crouch,"did not take cover behind sandbags");
            return $"open/trench wounds {losses}/{protectedLosses}, equal at 5/40s {opening}/{sustained}, cover, grenade dive, bleed-out";
        }

        // A platoon walks in through the door to the window posts, the rest take
        // cover outside; engineers sandbag and shore the building; hostile
        // fire wears it down and a collapse throws the garrison out hurt;
        // the other side's commander takes buildings near its posts.
        static string Buildings(Vale vale)
        {
            var game=new Skirmish(vale);
            game.Prebuild(Works.Barracks);
            Require(game.Structures.Count>=25,"enterable buildings on the map: "+game.Structures.Count);
            foreach (var b in game.Structures)
            {
                Require(game.Map.Routes.Reachable(b.Door,game.Structures[0].Door,Travel.Foot),b.Name+" door cut off");
                for (int i=0;i<b.Capacity;i++)
                    Require(b.Contains(b.Post(i)) && !b.Contains(b.Window(i)),b.Name+" post "+i+" not inside a window");
            }
            Advance(game,60);
            Require(game.Deploy(Role.Line,out var platoon)==null,"platoon");
            Structure house=null;
            float best=float.MaxValue;
            foreach (var b in game.Structures)
            {
                float d=(b.Door-platoon.Position).sqrMagnitude;
                if (b.Model!="Ruin" && d<best) { best=d; house=b; }
            }
            Require(game.Garrison(platoon,house),"hold order");
            Require(platoon.Target==house.Id && platoon.Pending,"order pending, roof target");
            Advance(game,70);
            Require(house.Side==1 && house.Inside==Mathf.Min(house.Capacity,12),$"{house.Name} holds {house.Inside}/{house.Capacity}");
            Require(platoon.Garrison==house.Id && platoon.Held>0 && platoon.Activity.Contains(house.Name),"garrison reported: "+platoon.Activity);
            int outside=0;
            for (int i=0;i<platoon.People.Length;i++)
            {
                var p=game.FriendlyMotion(platoon,i,1);
                if (house.Contains(p.Position)) Require(p.Pose==Duty.Holding,"posted person not holding: "+p.Pose);
                else { ++outside; Require(game.Map.Routes.Free(p.Position,Travel.Foot),"overflow stuck in a wall"); }
            }
            Require(outside==12-house.Inside,"overflow took cover outside");
            var engineers=game.Groups[0];
            Require(engineers.Role==Role.Engineer,"starting crew");
            float supplies=game.Supplies;
            Require(game.Fortify(house,engineers)==null && game.Supplies==supplies-Structure.Price,"fortify order and price");
            Advance(game,60);
            Require(house.Fortification==1,"sandbagged after one visit: "+house.Fortification);
            Require(game.Fortify(house,engineers)==null,"second visit");
            Advance(game,60);
            Require(house.Fortification==Structure.Fortified && game.FortifyError(house,engineers)!=null,"bunkered and capped");

            game.Move(platoon,house.Door+(house.Door-house.Center).normalized*12);
            Advance(game,30);
            Require(house.Inside==0 && platoon.Garrison<0,"platoon walked back out");
            foreach (var g in game.Groups)
                for (int i=0;i<g.People.Length;i++)
                    Require(game.Map.Routes.Free(game.FriendlyMotion(g,i,1).Position,Travel.Foot),"someone left inside the walls");

            // The resident commander takes a building near a post. Its garrison
            // reaches the company's map only once someone sees them at a window;
            // sustained fire then brings the building down on them.
            var siege=new Skirmish(vale);
            siege.Prebuild(Works.Barracks);
            Structure held=null;
            for (int t=0;t<20*360 && held==null;t++)
            {
                siege.Tick();
                foreach (var b in siege.Structures)
                    if (b.Side<0 && b.Inside>=3) held=b;
            }
            Require(held!=null,"resident commander occupied no building");
            bool Seen()
            {
                foreach (var c in siege.Headquarters.Contacts.Values)
                    if (held.Contains(c.Position,.5f)) return true;
                return false;
            }
            Require(!Seen(),"enemy garrison known without a sighting");
            // Engineers sent to an unseen garrison find out only when they arrive.
            // Start the crew on the work ring: a long approach through the
            // entire opposing force can now kill them before they get there.
            // Give the order time to arrive before the garrison opens fire.
            foreach (var holder in held.Holders)
                if (holder!=null) holder.NextRound=siege.Ticks+160;
            var crew=siege.Groups[siege.StageCheck(1,Role.Engineer,held.Center+Vector2.right*(held.Radius+1.3f)).Id];
            Require(siege.Fortify(held,crew)==null,"fortify order refused before anyone saw the garrison");
            for (int t=0;t<20*200 && crew.Feedback!="Enemy inside "+held.Name;t++) siege.Tick();
            Require(crew.Feedback=="Enemy inside "+held.Name,$"engineers' report: {crew.Feedback}, {crew.Present} mobile at {crew.Position}, {crew.Activity}, house {held.Side} {held.Inside}");
            foreach (var w in siege.WorksInProgress) Require(w.Building!=held,"fortify job kept after the report");
            int inside=held.Inside;
            for (int i=0;i<2;i++)
            {
                var window=held.Window(i);
                var line=siege.StageCheck(1,Role.Line,window+held.Facing(i)*14);
                foreach (var p in line.People) p.Facing=(window-p.Position).normalized;
            }
            bool spotted=false;
            for (int t=0;t<20*240 && !(spotted && held.Integrity<1);t++)
            {
                siege.Tick();
                spotted|=Seen();
            }
            Require(spotted,"enemy at the windows never reported");
            Require(held.Integrity<1 && held.Inside>0,$"{held.Name} took no fire while held ({held.Inside} inside)");
            // Bring it to the edge while still held: the next fire that lands drops it.
            var garrison=new List<Person>();
            foreach (var h in held.Holders)
                if (h!=null && h.Inside) garrison.Add(h);
            held.Integrity=.002f;
            for (int t=0;t<20*20 && !held.Collapsed;t++) siege.Tick();
            Require(held.Collapsed && held.Inside==0 && held.Capacity==0,$"{held.Name} standing, {held.Inside} inside");
            Advance(siege,5);
            int hurt=0;
            foreach (var person in garrison)
            {
                Require(!person.Inside && person.Building!=held && !held.Contains(person.Position),person.Name+" left inside the rubble");
                Require(siege.Map.Routes.Free(person.Position,Travel.Foot),person.Name+" thrown into a wall");
                if (person.Health!=Condition.Fit) ++hurt;
            }
            Require(hurt==garrison.Count && hurt>0,$"collapse hurt {hurt} of {garrison.Count} inside");
            return $"{house.Name} {house.Capacity} posts, {outside} in cover, bunkered in 2 visits, resident held {held.Name} with {inside}, collapse hurt {hurt}";

        }

        static string Movement(Vale vale)
        {
            var game=new Skirmish(vale);
            game.Prebuild(Works.Barracks);
            Advance(game,15);
            Require(game.Deploy(Role.Line,out var team)==null,"platoon recruitment");
            game.Move(team,new Vector2(149,115));
            var water=new Vector2(vale.middle[83],83);
            Require(!game.Map.Routes.Free(water,Travel.Foot) && !game.Map.Routes.Free(water,Travel.Wheel),"water passable");
            foreach(int z in vale.bridges)
            {
                var deck=new Vector2(vale.middle[z],z);
                Require(game.Map.Routes.Free(deck,Travel.Foot)&&game.Map.Routes.Free(deck,Travel.Wheel),"bridge blocked");
                var rail=deck+new Vector2(-10,3.1f);
                Require(!game.Map.Routes.Free(rail,Travel.Foot) && !game.Map.Routes.Free(rail,Travel.Wheel),"open bridge railing");
            }
            var path=new List<Vector2>();
            Vector2 prev=new Vector2(49,100);
            Require(game.Map.Routes.Plan(prev,new Vector2(121,92),Travel.Wheel,path),"east bank road");
            foreach(var point in path)
            {
                Require(game.Map.Routes.OpenSegment(prev,point,Travel.Wheel),"path through water");
                prev=point;
            }
            int stops=0;
            string stalls="";
            float variation=0;
            var started=new HashSet<int>();
            var moving=new bool[team.People.Length];
            for(int n=0;n<180;++n)
            {
                game.Tick();
                for(int i=0;i<moving.Length;++i)
                    if (!moving[i] && game.FriendlyMotion(team,i,1).Speed>.1f)
                    {
                        started.Add(n);
                        moving[i]=true;
                    }
                if(n<40) continue;
                var a=game.FriendlyMotion(team,0,0);
                var b=game.FriendlyMotion(team,0,1);
                if((a.Position-b.Position).sqrMagnitude<.00001f)
                {
                    ++stops;
                    var lead=game.Teams(1)[team.Id].Leader;
                    stalls+=$" {n}:{lead.Duty}/{lead.Walking}/{lead.Stance}";
                }
                Require((game.FriendlyMotion(team,0,.5f).Position-(a.Position+b.Position)*.5f).sqrMagnitude<.00001f,"interpolation");
                for(int i=1;i<team.Stats.Members;i++)
                    variation=Mathf.Max(variation,Mathf.Abs(game.FriendlyMotion(team,i,1).Speed-b.Speed));
            }
            Require(started.Count>=6 && variation>.85f && stops<4,$"lockstep pace or stalls: {started.Count} / {variation} / {stops}{stalls}");
            for (int n=0;n<1500;++n)
            {
                game.Tick();
                for(int i=0;i<moving.Length;++i)
                {
                    var p=game.FriendlyMotion(team,i,1).Position;
                    Require(game.Map.Routes.Free(p,Travel.Foot),"member left the walkable surface");
                }
            }
            for(int i=0;i<moving.Length;++i)
            {
                var p=game.FriendlyMotion(team,i,1).Position;
                Require((p-new Vector2(149,115)).sqrMagnitude<9*9,"member stranded: "+i+" at "+p);
            }
            var roads=new Routes();
            roads.Block(new Vector2(4.5f,5.5f),.8f,Travel.Foot);
            Require(!roads.OpenSegment(new Vector2(3,5),new Vector2(6,5),Travel.Foot),"thin obstacle");
            Require(!roads.OpenSegment(new Vector2(3.5f,5.5f),new Vector2(4.5f,6.5f),Travel.Foot),"closed corner");
            return $"bridge route {path.Count} legs, {moving.Length} walkers / {started.Count} separate starts, {stops}/140 stationary ticks";
        }

        static void Construction(Vale vale)
        {
            var game=new Skirmish(vale);
            Vector2 start=new Vector2(49,102),end=new Vector2(56,102);
            var site=new Vector2(28,66);
            Require(game.Commission(Works.ForwardBase,site,site)!=null,"base without staff");
            Require(game.CheckWork(Works.Trench,start,game.Groups[2].Position,game.Groups[1])==null,"an idle digger in the way blocks work");
            Require(game.Commission(Works.Trench,start,start)!=null,"zero length");
            Require(game.Commission(Works.Trench,start,end,game.Groups[2])==null,"dig request");
            Require(game.Groups[2].Pending && !game.Groups[1].Pending,"selected digger");
            game.Cancel(game.WorksInProgress[0]);
            Advance(game,3);
            Require(game.Supplies==100 && game.Map.Cuts.Count==0 && game.WorksInProgress.Count==0,"cancel and refund");
            Require(game.Commission(Works.Trench,start,end)==null,"new cut");
            Require(game.Commission(Works.Trench,start+Vector2.up*5,end+Vector2.up*5)==null,"parallel cut");
            for (int t=0;t<20*40 && game.WorksInProgress.Count>0;t++) game.Tick();
            string diggers="";
            foreach (var w in game.WorksInProgress) diggers+=$" job {w.Progress:P0} {w.Path.Count} points;";
            foreach (var t in game.Teams(1)) diggers+=$" {t.Role} {t.Work?.Type} '{t.Response}' stuck {t.Stuck?.Type};";
            Require(game.WorksInProgress.Count==0 && game.Map.Cuts.Count>=14,"both diggers completed: "+game.Map.Cuts.Count+diggers);
            // Trenches zigzag: test a point on the dug line itself.
            var mid=(game.Map.Cuts[3].a+game.Map.Cuts[3].b)*.5f;
            Require(game.Map.Sheltered(mid) && !game.Map.Routes.Free(mid,Travel.Wheel) && game.Map.Routes.Free(mid,Travel.Foot),"trench traversal");
            Require(game.CheckWork(Works.ForwardBase,mid,mid)!=null,"reject an excavated site");
            // The diggers can finish before the first truck: wait for the FOB's price.
            for (int t=0;t<20*60 && game.BuildError(Works.ForwardBase)!=null;t++) game.Tick();
            Require(game.BuildError(Works.ForwardBase)==null,"FOB stock: "+game.BuildError(Works.ForwardBase));
            float best=42*42;
            for(int z=63;z<147;z+=3)
            for(int x=9;x<84;x+=3)
            {
                var candidate=new Vector2(x,z);
                float d=(candidate-vale.home).sqrMagnitude;
                if(d<best && d>20*20 && game.CheckWork(Works.ForwardBase,candidate,candidate)==null)
                {
                    site=candidate;
                    best=d;
                }
            }
            Require(best<42*42,"no clear FOB site within 42 metres of home");
            float stock=game.Supplies;
            int staff=game.Personnel;
            string error=game.Commission(Works.ForwardBase,site,site);
            Require(error==null,"FOB placement: "+error);
            Require(game.Personnel==staff-4 && game.Supplies==stock-125,"FOB cost");
            for (int t=0;t<20*80 && game.Bases<2;t++) game.Tick();
            string jobs="";
            foreach (var w in game.WorksInProgress) jobs+=$"{w.Type} {w.Progress:P0} workers {w.Workers}; ";
            Require(game.Bases==2 && game.NetworkTier==1 && game.Slots==10,
                $"base progression: {game.Bases} bases, tier {game.NetworkTier}, {game.Slots} slots, crew '{game.Groups[0].Task}' {game.Groups[0].Activity}, jobs {jobs}");
            foreach(var g in game.Groups) Require(g.Radio==1,"company service");
            Require(game.Commission(Works.Clinic,site,site)!=null,"duplicate site");
            var truck=game.Sites[game.Sites.Count-1].Run;
            Advance(game,25);
            Require(truck.Deliveries>0 && truck.Linked,"base shipment at "+site);
            game.SetBase(1);
            Require(game.Deploy(Role.Medic,out var recruits)==null && recruits.Radio==1 && !recruits.ActiveOrder,"forward muster");
        }

        // Anyone can build; jobs wait in a crew's queue; planned work is taken by
        // idle crews; a trench joins the one it starts beside and zigzags; people
        // step out of a site; an excavator levels the ground for a building.
        static string Labour(Vale vale)
        {
            var game=new Skirmish(vale);
            game.Prebuild(Siltline.Works.Barracks);
            game.Company.Supplies+=2500;
            game.Company.Personnel+=80;
            Require(game.Deploy(Role.Line,out var platoon)==null,"platoon");
            Advance(game,6);
            int Ours() { int n=0; foreach (var line in game.Map.Defences) if (line.side>0) ++n; return n; }
            var a=ClearSite(game,Siltline.Works.Sandbags,platoon.Position+new Vector2(3,6),new Vector2(8,0));
            var b=a+new Vector2(8,0);
            Require(game.Commission(Siltline.Works.Sandbags,a,new List<Vector2>{a,b},0,new[]{platoon},false)==null,"sandbags for the platoon");
            for (int t=0;t<20*70 && Ours()==0;t++) game.Tick();
            Require(Ours()>0,"a rifle platoon built sandbags by hand");

            var crew=game.Groups[0];
            var nest=ClearSite(game,Siltline.Works.MGNest,vale.home+new Vector2(-2,30));
            Require(game.Commission(Siltline.Works.MGNest,nest,null,0,new[]{crew},false)==null,"first job");
            var tower=ClearSite(game,Siltline.Works.Watchtower,nest+new Vector2(8,4));
            Require(game.Commission(Siltline.Works.Watchtower,tower,null,0,new[]{crew},true)==null && game.Queued(crew)==1,"second job queued");
            Structure Built(Vector2 at,string model)
            {
                foreach (var s in game.Structures) if (s.Model==model && (s.Center-at).sqrMagnitude<1) return s;
                return null;
            }
            for (int t=0;t<20*200 && Built(tower,"Watchtower")==null;t++) game.Tick();
            Require(Built(nest,"MGNest")!=null && Built(tower,"Watchtower")!=null,"crew built both jobs in turn");

            // Planned with nobody selected: the idle crew takes it.
            var clinic=ClearSite(game,Siltline.Works.Clinic,vale.home+new Vector2(-14,-20));
            Require(game.Commission(Siltline.Works.Clinic,clinic,null,0,null,false)==null,"unassigned clinic");
            for (int t=0;t<20*10 && !crew.Pending && !crew.Busy;t++) game.Tick();
            Require(crew.Task!=null && crew.Task.Contains("clinic"),"idle crew picked up the planned clinic: "+crew.Task);

            // A digger joins a trench to an old one; the new one zigzags.
            List<Vector2> Branch(Vector2 start) { var from=start+new Vector2(10,2.5f); return new List<Vector2>{ from, from+new Vector2(6,12), from+new Vector2(2,22) }; }
            Vector2 straight=default;
            for (int i=0;i<600;i++)
            {
                var p=new Vector2(60,150)+new Vector2(Mathf.Cos(i*2.39996f),Mathf.Sin(i*2.39996f))*(14+i*.2f);
                if (game.CheckWork(Siltline.Works.Trench,p,p+new Vector2(10,0))==null && game.CheckPath(Siltline.Works.Trench,Branch(p))==null) { straight=p; break; }
            }
            Require(straight!=default,"no clear ground for the trench pair");
            string error=game.Commission(Siltline.Works.Trench,straight,straight+new Vector2(10,0),game.Groups[1]);
            Require(error==null,"first trench: "+error);
            var first=game.WorksInProgress[game.WorksInProgress.Count-1];
            for (int t=0;t<20*150 && game.WorksInProgress.Contains(first);t++) game.Tick();
            var digger=game.Teams(1)[1];
            string crews="";
            foreach (var t in game.Teams(1)) crews+=$"{t.Role} {t.Work?.Type} {t.Leader.Duty} '{t.Response}' {(t.Position-straight).magnitude:F0} m stuck {t.Stuck?.Type}; ";
            Require(!game.WorksInProgress.Contains(first),crews+
                $"first trench {first.Progress:P0} dug {(game.Groups[1].Position-straight).magnitude:F0} m from the digger: {game.Groups[1].Task} {game.Groups[1].Activity}; "+
                $"issued {game.Groups[1].Issued} acked {game.Groups[1].Acknowledged} last {digger.LastOrder} channel {digger.FreeChannel-game.Ticks} mobile {digger.Leader.Mobile} work {digger.Work?.Type} at {(digger.Position-straight).magnitude:F0} m radio {digger.Radio} isolated {digger.Isolated}");
            var branch=Branch(straight);
            error=game.Commission(Siltline.Works.Trench,branch[0],branch,0,new[]{game.Groups[1]},false);
            Require(error==null,"branch trench: "+error);
            var job=game.WorksInProgress[game.WorksInProgress.Count-1];
            float gap=float.MaxValue;
            foreach (var cut in game.Map.Cuts) gap=Mathf.Min(gap,Battlefield.DistanceToLine(job.Path[0],cut.a,cut.b));
            Require(gap<.05f && job.Path.Count>4,$"branch joined ({gap:F2} m) and zigzags ({job.Path.Count} points)");

            // Units standing where work is placed step aside; an excavator helps level it.
            var yard=ClearSite(game,Siltline.Works.MotorPool,platoon.Position+new Vector2(0,-4));
            game.Move(platoon,yard);
            Advance(game,25);
            Require(game.Commission(Siltline.Works.MotorPool,yard,null,0,new[]{game.Groups[0]},false)==null,"motor pool on the platoon");
            Advance(game,8);
            var pool=game.WorksInProgress.Find(w => w.Type==Siltline.Works.MotorPool);
            int inside=0;
            string who="";
            for (int i=0;i<platoon.People.Length;i++)
                if (pool.Away(game.FriendlyMotion(platoon,i,1).Position)<.01f)
                {
                    ++inside;
                    var person=game.Teams(1)[platoon.Id].People[i];
                    who+=$" {person.Duty} walking {person.Walking} goal {pool.Away(person.Goal):F1} m out {person.Health};";
                }
            Require(inside==0,$"{inside} still standing on the site:{who} at {game.Ticks*Skirmish.Step:F0} s");
            Require(game.Help(pool,new[]{game.Groups[2]},false),"excavator sent to level the site");
            float before=pool.Progress;
            for (int t=0;t<20*45 && pool.Progress<.35f;t++) game.Tick();
            Require(pool.Progress>before,"site work under way");
            return $"platoon sandbags, queued nest and tower, idle crew took the clinic, zigzag branch of {job.Path.Count} points joined";
        }

        // The resident force builds and recruits from its own trucks and comes for
        // the company; an FOB nobody defends falls to whoever stands in it.
        static string Battle(Vale vale)
        {
            var game=new Skirmish(vale);
            var alder=game.Company.Yard;
            int units=0;
            float nearest=float.MaxValue;
            for (int t=0;t<20*720 && game.Winner==0;t++)
            {
                game.Tick();
                if (t%20!=0) continue;
                units=Mathf.Max(units,game.ResidentDesk.Units.Count);
                foreach (var g in game.ResidentDesk.Units)
                    if (g.Role==Role.Line && g.Ready) nearest=Mathf.Min(nearest,(g.Position-alder).magnitude);
            }
            string state=$"winner {game.Winner} at {game.Ticks*Skirmish.Step:F0} s, supplies {game.Rival.Supplies:F0}, sites";
            foreach (var site in game.Rival.Sites) state+=" "+site.Type;
            state+=", works";
            foreach (var w in game.Rival.Works) state+=$" {w.Type} {w.Progress:P0} x{w.Workers}";
            state+=", crews";
            foreach (var t in game.Teams(-1)) state+=$" {t.Role} {t.Work?.Type} '{t.Response}' stuck {t.Stuck?.Type};";
            state+=" log:";
            for (int i=Mathf.Max(0,game.ResidentDesk.Log.Count-12);i<game.ResidentDesk.Log.Count;i++) state+=" | "+game.ResidentDesk.Log[i].Text;
            Require(game.Rival.Producer(Siltline.Works.Barracks)!=null,"resident force built no barracks: "+state);
            Require(units>=8,"resident force fielded only "+units+" units");
            Require(nearest<100,$"no attack came nearer than {nearest:F0} m to FOB Alder");

            var raid=new Skirmish(vale);
            foreach (var g in raid.Groups) raid.Move(g,raid.Company.Yard+new Vector2(0,40));
            Advance(raid,25);
            raid.StageCheck(-1,Role.Line,raid.Company.Yard+new Vector2(9,0));
            for (int t=0;t<20*40 && raid.Winner==0;t++) raid.Tick();
            Require(raid.Company.Sites[0].Lost && raid.Winner==-1,"an undefended FOB held out");
            return $"resident force fielded {units} units and came within {nearest:F0} m; undefended FOB taken";
        }
    }
}
