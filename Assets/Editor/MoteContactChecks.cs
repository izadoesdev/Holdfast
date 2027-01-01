using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Siltline.Editor
{
    public static class MoteContactChecks
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Loose debris: "+reason);
        }

        static void SpriteLayers()
        {
            var mesh=new Mesh();
            var smoke=new Mesh();
            try
            {
                var indices=new List<ushort>();
                var points=new List<FieldEffects.TintVertex>();
                var clouds=new List<FieldEffects.CloudVertex>();
                var glow=new Color(3,.2f,.1f,.75f);
                void Fill(int count)
                {
                    points.Clear();
                    for (int i=0;i<count;i++) points.Add(new(new Vector3(i%2,(i>>1)%2,count),glow));
                    FieldEffects.Upload(mesh,points,indices);
                }
                FieldEffects.Upload(mesh,points,indices);
                FieldEffects.Upload(smoke,clouds,indices);
                const int reserve=4*FieldEffects.WorkingQuads;
                Check(mesh.vertexCount==reserve && smoke.vertexCount==reserve &&
                    mesh.GetIndexCount(0)==0 && smoke.GetIndexCount(0)==0,"effect layers drew their reserve on load");
                // Grow across a buffer boundary, shrink to one quad, clear,
                // then repopulate on the opposite side of the field.
                foreach (int count in new[]{0,4,512,516,8192,8196,12288,32772,60000,4,0,0,8})
                {
                    int capacity=mesh.vertexCount;
                    Fill(count);
                    Check((count<=capacity ? mesh.vertexCount==capacity : mesh.vertexCount>=Math.Min(capacity*2,60000)) &&
                        mesh.vertexCount<=ushort.MaxValue && mesh.indexFormat==IndexFormat.UInt16 &&
                        mesh.GetIndexCount(0)==count/4*6,"wrong effect buffer growth, index format or active draw range");
                    if (count==0) continue;
                    var tris=mesh.triangles;
                    Check(tris[^1]==count-1 && mesh.colors[count-1]==glow && mesh.bounds.center==new Vector3(.5f,.5f,count)
                        && mesh.bounds.size==new Vector3(1,1,0),"stale sprite bounds, tint or topology");
                }
                foreach (var point in points) clouds.Add(new(point.Position,glow,new Vector4(1,0,4,.25f)));
                FieldEffects.Upload(smoke,clouds,indices);
                var uv=new List<Vector4>();
                smoke.GetUVs(0,uv);
                Check(smoke.bounds==mesh.bounds && smoke.colors[0]==glow && uv[7]==new Vector4(1,0,4,.25f),
                    "smoke lost its position, tint, radius or phase");

                // Once the mesh grows past 16-bit quads, reuse its wide indices even on quiet frames.
                foreach (int count in new[]{65532,65536,4,0,8})
                {
                    Fill(count);
                    Check(mesh.vertexCount>=count && mesh.GetIndexCount(0)==count/4*6 &&
                        mesh.indexFormat==(count==65532 ? IndexFormat.UInt16 : IndexFormat.UInt32) &&
                        (count==0 || mesh.triangles[^1]==count-1),"lost live quads or narrowed the effect index buffer");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); UnityEngine.Object.DestroyImmediate(smoke); }
        }

        static void WallOpacity()
        {
            var colors=new Color32[20];
            var runs=new List<(int start,int end)>();
            void Set(int q,byte alpha) => FieldEffects.WallAlpha(colors,q*4,alpha,runs);
            Set(1,0);
            Check(runs.Count==0,"an invisible scar queued another upload");
            Set(1,230); Set(2,150); Set(4,210); Set(0,90);
            Check(runs.Count==3 && runs[0]==(4,10) && runs[1]==(16,18) && runs[2]==(0,2) &&
                colors[4].a==230 && colors[5].a==230 && colors[6].a==0 && colors[8].a==150,
                "wall tint crossed a clean quad, wrapped through the ring or colored its rim");
            runs.Clear();
            Set(1,230); Set(2,0); Set(2,0);
            Check(runs.Count==1 && runs[0]==(8,10) && colors[8].a==0 && colors[9].a==0,
                "a changed wall hid an unrelated mark or resent an unchanged one");
            runs.Clear();
            FieldEffects.ScarRange(runs,8,4);
            FieldEffects.ScarRange(runs,12,4);
            Set(4,0); Set(0,0);
            Check(runs.Count==2 && runs[0]==(8,18) && runs[1]==(0,2),
                "an excavation lost the outer ground tint or wrapped a wall upload through clean marks");
        }

        static void FrameEvents()
        {
            const int end=500;
            var pending=new Shell(Vector3.up,Vector3.zero,1,end-40,40,true,false,false);
            var visible=pending.Seen(true);
            var instant=new Shell(Vector3.zero,Vector3.zero,1,end,0,false,true,false);
            Check(FieldEffects.BurstScale(FieldEffects.ShellSize(instant),true)>FieldEffects.BurstScale(BlastCharge.Tank.Scale,true) &&
                FieldEffects.BurstScale(1,true)>FieldEffects.BurstScale(1,false) && FieldEffects.ShellSize(visible)==BlastCharge.Mortar.Scale,
                "the Reaper lost its larger burst, a hand grenade grew to a shell or a mortar burst changed");
            foreach (var role in new[] { Role.Branik,Role.Katyusha })
            {
                var muzzle=new Vector3(90,6,85);
                var mark=muzzle+Vector3.forward*320;
                var rocket=new Shell(muzzle,mark,1,end,135,true,false,false,source:role);
                var rear=FieldEffects.Exhaust(rocket,out var axis);
                var flash=new Shell(muzzle,default,-1,end,135,true,false,false,source:role);
                var blast=new Shell(default,mark,-1,end,135,false,true,false,source:role);
                Check(rear.y<muzzle.y && rear.z<muzzle.z && rear.y>0 && Mathf.Abs(axis.sqrMagnitude-1)<.001f &&
                    FieldEffects.ShellTrace(rocket,end) && FieldEffects.ShellTrace(rocket,rocket.Explosion-.1f) &&
                    !FieldEffects.ShellTrace(rocket,rocket.Explosion) && !FieldEffects.ShellTrace(rocket,end-1) &&
                    !FieldEffects.ShellTrace(flash,end) && !FieldEffects.ShellTrace(blast,end),
                    role+" exhaust missed the rails or the trail revealed an unreported flight");
            }
            var reported=new Grenade(Vector3.zero,Vector3.zero,0,end-Grenade.Life);
            static FieldEffects.FrameEvents Between(int previous,float from,int now,float to) =>
                new(previous,previous+from,now,now+to);

            var first=Between(-1,0,end,0);
            Check(first.Changed && first.Launch(end) && !first.Burst(visible,false) && !first.Landing(end),
                "first display replayed an impact or missed a new launch");
            var rewind=Between(end,0,end-1,.5f);
            Check(rewind.Changed && !rewind.Published(end-1) && !rewind.Landing(end-1),"rewind replayed an impact");
            var edge=Between(end-1,.5f,end-1,1);
            Check(edge.Changed && edge.Landing(end) && !edge.Burst(pending,true) && !edge.Published(reported.Explosion) &&
                FieldEffects.BurstAge(reported.Explosion,end-1,end)<0,
                "interpolation must finish a known flight without consuming the next tick's bursts");
            var handoff=Between(end-1,1,end,0);
            Check(handoff.Changed && handoff.Launch(end) && !handoff.Landing(end) &&
                handoff.Burst(visible,false) && handoff.Burst(instant,false) && handoff.Published(reported.Explosion) &&
                !handoff.Burst(pending,false) && handoff.Burst(pending,true) &&
                FieldEffects.ImpactHeat(FieldEffects.BurstAge(reported.Explosion,end,end))>0,
                "equal display time lost a newly visible event, repeated a landing or bypassed visibility");
            var pause=Between(end,0,end,0);
            var resume=Between(end,0,end,.5f);
            Check(!pause.Changed && !resume.Changed && !Between(end,.5f,end,.99f).Changed &&
                !pause.Burst(visible,false) && !resume.Burst(visible,true) && !resume.Landing(end),
                "pause, resume or reveal repeated an effect");
            var replay=Between(end-1,.5f,end,.25f);
            Check(replay.Landing(end) && replay.Burst(visible,false) && !Between(end,.25f,end+1,0).Burst(visible,false),
                "ordinary playback after rewinding must emit exactly once");
            var skipped=Between(end-1,1,end+1,.25f);
            Check(skipped.Burst(visible,false) && !skipped.Landing(end) && !skipped.Published(end+2),
                "catch-up lost the published burst, repeated a landing or emitted a future event");
        }

        static void Excavation(Battlefield map,LandingSurface surface)
        {
            var work=new Assignment { Type=Works.Trench, Side=2, LastWorkTick=103 };
            Check(FieldEffects.Advanced(work,2,100,104) && !FieldEffects.Advanced(work,2,104,104) &&
                !FieldEffects.Advanced(work,1,100,104) && !FieldEffects.Advanced(work,2,-1,104) &&
                !FieldEffects.Advanced(work,2,105,104),"work repeated on pause, rewind, first sight or another army");
            work.LastWorkTick=107;
            Check(FieldEffects.Advanced(work,2,104,108),"work did not resume at fast speed");

            var start=FieldEffects.GroundPoint(map,new Vector2(46,144))+Vector3.up*.86f;
            var bank=FieldEffects.GroundPoint(map,new Vector2(46,145.45f));
            var toss=FieldEffects.BankThrow(start,bank,.56f);
            var arc=new FieldEffects.Debris(map,surface,start,toss,9.8f,.025f,1);
            Check(arc.Hit<1 && arc.Contact.z>145 &&
                arc.Where(start,toss,9.8f,.32f).y>bank.y,"soil failed to clear the excavation and land on the parapet");
        }

        static void TracerCadence()
        {
            var muzzle=new Vector3(21,2,34);
            bool Lit(Weapon weapon,int shot,int shooter=3) => FieldEffects.TracerRound(new Shot(
                muzzle,muzzle+Vector3.forward*42,2,101+shot*Person.BurstInterval,false,true,
                weapon,Strike.Ground,shooter,slot:2));
            int rifle=0,gun=0,mounted=0;
            for (int i=0;i<15;i++)
            {
                if (Lit(Weapon.Rifle,i)) rifle++;
                if (Lit(Weapon.Machinegun,i)) gun++;
                var round=new Shot(muzzle,muzzle+Vector3.forward*42,1,101+i*2,true,true,Weapon.MountedGun,Strike.Armor);
                if (FieldEffects.TracerRound(round)) mounted++;
                Check(round.Travelling && !FieldEffects.HeavyRound(round),"Roof gun produced a shell blast");
                Check(Lit(Weapon.Rifle,i)==Lit(Weapon.Rifle,i+5,19) &&
                    Lit(Weapon.Machinegun,i)==Lit(Weapon.Machinegun,i+5,19) && Lit(Weapon.Autocannon,i),
                    "a replay handle changed the tracer interval or hid a heavy round");
            }
            Check(rifle==3 && gun==3 && mounted==3 && !Lit(Weapon.Marksman,0),"small arms lost their cadence, or a marksman fired tracer");
            foreach (Faction army in System.Enum.GetValues(typeof(Faction)))
            {
                var hot=FieldEffects.Tracer(army);
                Check(hot.r>hot.g==(army==Faction.Union),army+" fires another army's tracer");
            }
            Shot Missile(LauncherSpec launcher) => new(muzzle,muzzle+Vector3.forward*150,1,101,true,true,Weapon.Launcher,Strike.Armor,
                3,slot:2,missileTicksAt150:launcher.TicksAt150,launcher:launcher);
            var javelin=Missile(LauncherSpec.Javelin);
            var kornet=Missile(LauncherSpec.Kornet);
            var grenade=Missile(LauncherSpec.RPG7);
            float lights=FieldEffects.Lights(javelin);
            Check(lights>javelin.LaunchTime && lights<javelin.LandingTick && FieldEffects.Lights(kornet)==kornet.LaunchTime &&
                FieldEffects.Lights(grenade)>grenade.LaunchTime && !FieldEffects.SoftLaunch(grenade),
                "the wrong launchers push their missile out before its motor lights");
            var hidden=new Shot(javelin);
            Check(FieldEffects.SoftLaunch(new Shot(javelin,Vector3.zero)) && hidden.Launcher==null &&
                !FieldEffects.SoftLaunch(hidden) && FieldEffects.Lights(hidden)==hidden.LaunchTime,
                "a launch seen without its target changed its launcher, or a hidden one gave it away");
            // Picture and sound read one clock, for every tube a man can carry.
            foreach (Faction army in System.Enum.GetValues(typeof(Faction)))
            {
                var kit=InfantryKit.For(army);
                foreach (var launcher in new[]{kit.Launcher,kit.LightLauncher,kit.IssuedLauncher(Role.AirDefense)})
                {
                    var shot=Missile(launcher);
                    var sound=FieldAudio.Report(shot,army);
                    float seen=(FieldEffects.Lights(shot)-shot.LaunchTime)*Skirmish.Step;
                    Check((sound.Action=="Rocket")==seen>0 && Mathf.Abs(sound.Lag-seen)<.001f,
                        launcher.Name+" is heard to light at another moment than it is seen to");
                }
            }
        }

        static void BlastPersistence()
        {
            const int pocks=FieldEffects.PockCount, craters=FieldEffects.CraterCount;
            var ground=new FieldEffects.ScarRing(pocks,craters);
            var small=new FieldEffects.ScarRing(0,pocks);
            int first=ground.Next();
            bool distinct=first==pocks;
            for (int i=0;i<3*pocks;i++) distinct&=small.Next()<first;
            for (int i=1;i<craters;i++) distinct&=ground.Next()==first+i;
            Check(distinct && craters%FieldEffects.CraterQuads==0 && craters/FieldEffects.CraterQuads>=200 &&
                ground.Pending==craters && small.Pending==pocks && ground.Next()==first,
                "bullet hits evicted a shell crater or a wrapped blast left a partial rim");
            Check(Laws.WreckHeat(.5f,0)==1 && Laws.WreckHeat(12,0)==0 &&
                Laws.WreckHeat(40,1)>0 && Laws.WreckHeat(FieldEffects.SmokeSeconds,1)==0,
                "a dry wreck lost its initial flash or kept burning like a full fuel tank");
        }

        static void SmokeRelief()
        {
            float Detail(int quality,float zoom,float pixels,float used=0) =>
                FieldEffects.SmokeDetail(pixels,8,FieldEffects.SmokeFade(quality,zoom),ref used,10000);
            Check(FieldEffects.SmokeSteps(4)>0 && Detail(4,10,20)==0,
                "low smoke lost contact depth or requested volume integration");
            Check(Detail(12,65,20)==0 && Detail(12,20,7)==0,"unresolved smoke requested volume integration");
            Check(Detail(12,42,16)>Detail(12,45,16) && Detail(12,45,16)>Detail(12,60,16) &&
                Detail(12,60,16)>0 && Detail(12,30,10)>0 && Detail(12,30,10)<Detail(12,30,16),
                "smoke lost the zoom or projected-size blend");
            Check(Detail(12,30,16,9000)<1 && Detail(12,30,16,9900)==0,"smoke overdraw escaped the screen budget");
            float Following(float area)
            {
                float used=6000;
                FieldEffects.SmokeDetail(Mathf.Sqrt(area),8,1,ref used,10000);
                return Detail(12,30,16,used);
            }
            Check(Following(3990)==Following(4010),"a fading plume gave the next one a sudden detail jump");
        }

        static void SmokeOrder()
        {
            // Compare every emitted quad's place in the draw against a
            // back-to-front reference, reusing buffers across camera turns.
            var order=new FieldEffects.Depth[2049];
            var scratch=new FieldEffects.Depth[order.Length];
            var offsets=new int[256];
            var distances=new float[order.Length];
            var expected=new int[order.Length];
            var compare=Comparer<int>.Create((a,b) =>
            {
                int depth=distances[b].CompareTo(distances[a]);
                return depth!=0 ? depth : a-b;
            });
            foreach (int count in new[]{1389,1,255,256,2048,2049,513,0,1389})
            foreach (float sign in new[]{1f,-1f})
            {
                for (int i=0;i<count;i++)
                {
                    float distance=i%11<2 ? (i%2==0 ? 0f : -0f) : i%3==0 ? 11 : Mathf.Sin(i)*430;
                    distances[i]=sign*distance;
                    expected[i]=i;
                    order[i]=new FieldEffects.Depth(distances[i],i);
                }
                Array.Sort(expected,0,count,compare);
                FieldEffects.Depth.Sort(order,count,scratch,offsets);
                for (int i=0;i<count;i++)
                    Check(order[i].Index==expected[i],"smoke or debris changed depth order during a turn");
            }
        }

        static void BurstMotion()
        {
            float grenade=BlastCharge.Grenade.PressureRadius, mortar=BlastCharge.Mortar.PressureRadius;
            float close=FieldEffects.ShakeStrength(.25f,grenade,1,grenade);
            Check(close>0 && close<FieldEffects.ShakeStrength(.25f,grenade,1,mortar) &&
                FieldEffects.ShakeStrength(.25f,grenade*2,1,grenade)==0 &&
                FieldEffects.ShakeStrength(.25f,mortar*2,1,mortar)==0 &&
                FieldEffects.ShakeStrength(0,mortar*2,1,grenade)==1,
                "camera shake escaped the pressure front or lost its centre kick at map zoom");
            // The pitched underside of a roof can turn an otherwise clear jet back into the room.
            var normal=new Vector3(.8f,-.6f,0);
            bool uneven=false;
            for (int i=0;i<16;i++)
            {
                var ray=FieldEffects.Fan(.37f,i,normal);
                var thrown=FieldEffects.FragmentVelocity(ray,5)-normal*2;
                var chip=FieldEffects.Outward(thrown,normal);
                Check(Vector3.Dot(ray,normal)>=-.0001f && Vector3.Dot(chip,normal)>=-.0001f &&
                    Mathf.Abs(thrown.magnitude-chip.magnitude)<.0001f,"a jet of earth or a returning chip started behind the eave");
                var free=FieldEffects.Fan(.37f,i,default);
                var next=FieldEffects.Fan(.37f,i+1,default);
                uneven|=free.y!=next.y && free.Ground().sqrMagnitude!=next.Ground().sqrMagnitude;
            }
            Check(uneven,"all the earth reached the same height or radius");
            float Light(float size,float seconds) => FieldEffects.BurstCandela(FieldEffects.FireRadius(size),seconds);
            float radius=FieldEffects.FireRadius(BlastCharge.Mortar.Scale);
            Check(Mathf.Approximately(Laws.FlameCandela(2*radius,.5f),2*Laws.FlameCandela(radius,1)) &&
                Laws.FlameCandela(radius,0)==0,"flame light did not follow the bright area or go out with the fire");
            Check(Laws.CoreCandela(1,0,102000)>1000*Laws.FlameCandela(1,1) && Laws.CoreCandela(1,.1f,102000)<.1f*Laws.CoreCandela(1,0,102000) &&
                Mathf.Approximately(Laws.CoreCandela(1,0,51000),.5f*Laws.CoreCandela(1,0,102000)) && Laws.CoreCandela(1,-.01f,102000)==0,
                "the core of a hit did not outshine flames, die within three pictures or follow the light of the hour");
            Check(Mathf.Approximately(Laws.MoltenLight(0,.02f),1) && Laws.MoltenLight(.033f,.02f)<.01f && Laws.MoltenLight(.033f,1)>.5f,
                "fine drops of steel did not start white and go dark before coarse ones");
            foreach (float lux in new[] { Laws.Moon,10,Laws.Noon })
            foreach (var land in new[] { District.RedSalt,District.Foundry })
            {
                // Sand under 20 lux of fire at night: as much darker than the flame as the cube root of their luminances.
                float kept=Laws.Kept(Land.Of(land).GroundShare);
                float all=Laws.FireLens(lux,1e6f,kept), some=Laws.FireLens(lux,2,kept), sand=Laws.GivenBack*Laws.Lamplit(lux,kept)*Mathf.Pow(2,all)*Mathf.Pow(20/lux,1/3f);
                Check(all<=some && some<=0 && Laws.FireLens(lux,1,kept)==0 && (lux<Laws.Noon ? all<0 : all==0),"the lens opened for a fire, or closed for one by day");
                Check(lux==Laws.Noon || Mathf.Abs(Mathf.Pow(Laws.FlameDrawn/sand,3)-648*Mathf.PI/(Laws.GivenBack*20))<5,"ground beside a fire is not drawn as an eye held by the flame sees it");
            }
            float near=FieldEffects.LightRank(100,1,2,0,24,10000);
            Check(near>FieldEffects.LightRank(1000,1,2,900,24,100000) &&
                near<FieldEffects.LightRank(1000,1,2,0,24,100000),"a distant flash displaced stronger light in the picture");
            Check(FieldEffects.LightRank(100,1,2,81,24,100)>0 && FieldEffects.LightRank(100,1,2,100,24,100)==0,
                "a flash disappeared just outside the picture or lit it from beyond its reach");
            Check(Light(BlastCharge.Tank.Scale,0)>Light(BlastCharge.Mortar.Scale,0) && Light(1,0)>Light(1,.1f) && Light(1,.1f)>0 &&
                Light(1,1)==0 && FieldEffects.ImpactHeat(-.05f)==0,"a burst lit the street before contact, or kept lighting it");
            var axis=new Vector3(.3f,.9f,.2f).normalized;
            var across=Vector3.Cross(axis,Vector3.right).normalized;
            float depth=FieldEffects.FlashDepth(across,axis*.1f,.5f);
            Check(depth>0 && depth==FieldEffects.FlashDepth(axis*.1f,across,.5f) &&
                FieldEffects.FlashDepth(across,axis,float.PositiveInfinity)==0 &&
                FieldEffects.FlashDepth(across*.1f,axis*.1f,.5f)==0 &&
                FieldEffects.FlashDepth(across*12,axis,.5f)<1,
                "a wide flash clipped, faded through cover or requested depth on the flat particle path");
            for (int i=0;i<16;i++)
            {
                var spin=Quaternion.AngleAxis(i*22.5f,Vector3.forward)*Vector3.right;
                var edge=FieldEffects.ClodEdge(Vector3.forward,spin*.09f,.1f,spin.x);
                Check(edge.magnitude>.05f && edge.magnitude<.1f && Mathf.Abs(Vector3.Dot(spin,edge))<.0001f,
                    "a tumbling chunk lost its thickness or skewed across its path");
            }
        }

        // A reel hands each moment to two neighbouring pictures, ends when its cloud has gone and
        // starts over only if it was made to.
        static void BurstPictures()
        {
            var reel=new FieldEffects.Reel { columns=2, times=new[]{0,.1f,.4f,1}, spans=new[]{1f,2,3,4} };
            (int picture,float blend) Moment(float seconds) => reel.At(seconds,out int n,out float blend) ? (n,blend) : (-1,0);
            var half=Moment(.25f);
            var last=Moment(.9999f);
            Check(Moment(0)==(0,0) && half.picture==1 && Mathf.Abs(half.blend-.5f)<.001f &&
                last.picture==2 && last.blend<1 && Moment(1).picture<0,
                "a burst skipped a picture, blended into the next one's number or outlived its last");
            reel.loop=true;
            var again=Moment(1.25f);
            Check(again.picture==1 && Mathf.Abs(again.blend-half.blend)<.001f && Moment(40).picture>=0,
                "a burning wreck went out at the end of its reel");
            // The sheets are gathered into one array each, so they must share a format. Unity leaves one with
            // smaller copies uncompressed unless both of its sides are powers of two.
            foreach (string kind in new[]{"Light","Body","Drift"})
            {
                var formats=new HashSet<GraphicsFormat>();
                using var lights=kind=="Light" ? new FieldEffects.LightSheets() : null;
                string folder=lights==null ? null : Resources.Load<TextAsset>("Field/Bursts/Lights").text;
                foreach (string film in Enum.GetNames(typeof(FieldEffects.Film)))
                {
                    string name=film+kind;
                    var sheet=lights==null ? Resources.Load<Texture2D>("Field/Bursts/"+name) : lights.Read(name);
                    formats.Add(sheet.graphicsFormat);
                    if (lights==null) continue;
                    var source=UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(folder+"/"+name+".png");
                    Check(sheet.width==source.width && sheet.height==source.height && sheet.graphicsFormat==source.graphicsFormat &&
                        sheet.mipmapCount==source.mipmapCount &&
                        sheet.GetRawTextureData<byte>().AsReadOnlySpan().SequenceEqual(source.GetRawTextureData<byte>().AsReadOnlySpan()),
                        name+" changed in storage");
                }
                foreach (var format in formats)
                    Check(formats.Count==1 && GraphicsFormatUtility.IsCompressedFormat(format),
                        "the "+kind+" sheets of the clouds came out as "+string.Join(" and ",formats));
            }
            // The vertex shader splits each number back into three bytes.
            int packed=(int)FieldEffects.Packed(new Color(1,.5f,0));
            Check((packed>>16,packed>>8&255,packed&255)==(255,128,0),"a cloud changed colour on the way to the graphics card");
            Check(FieldEffects.BlowStrength(1.45f,5.7f)>1.5f*FieldEffects.BlowStrength(.56f,1.3f) &&
                FieldEffects.BlowStrength(1.45f,3)>FieldEffects.BlowStrength(1.45f,5.7f),
                "launch dust ignored the charge or the height of the muzzle");
        }

        static void ContactShade(Battlefield map)
        {
            // The chassis is still level as the leading wheel reaches the
            // grade. Turning across it must bring contact back under the hub.
            var at=new Vector2(37,144);
            float floor=map.Natural(at);
            var hub=at.World(floor+.6f);
            var climb=Footing.TyreContact(map,hub,Vector3.back,Vector3.up,.6f,out var run);
            var across=Footing.TyreContact(map,hub,Vector3.right,Vector3.up,.6f,out _);
            Check(climb.x>hub.x && Mathf.Abs(run.y/run.x-.25f)<.001f &&
                Mathf.Abs((hub-climb).magnitude-.6f)<.001f && across==at.World(floor) &&
                Footing.TyreContact(map,hub,Vector3.back,Vector3.up,.6f,out _)==climb,
                "tyre contact missed the grade or drifted after steering back");

            var up=Vector3.Cross(run,Vector3.back);
            float stroke=Footing.SeatTyre(map,hub,Vector3.back,Vector3.up,up,.6f,out var sole,out _);
            Check(stroke>0 && Mathf.Abs(sole.y-map.Natural(sole.Ground()))<.001f &&
                Mathf.Abs((hub+up*stroke-sole).magnitude-.6f)<.001f,"suspension lost the tyre tangent on a grade");
            // Only the sidecar climbs the bank. Its wheel is aft of centre,
            // so a symmetric fit would pitch both bike wheels off the flat.
            var edge=new Vector2(33,144);
            Vector3[] bike={new(-.4f,0,-.7f),new(-.4f,0,.7f),new(.5f,0,.2f)};
            var bed=new WheelBed(bike).Fit(map,edge,Vector2.down,true);
            var tilt=Quaternion.FromToRotation(Vector3.up,new Vector3(-bed.Slope.x,1,-bed.Slope.y).normalized);
            foreach (var wheel in bike)
            {
                var patch=edge.World(bed.Height)+tilt*wheel;
                Check(Mathf.Abs(patch.y-map.Natural(patch.Ground()))<.003f,"sidecar lifted a wheel at the bank");
            }

            var heel=at.World(floor);
            var front=at+Vector2.right*.2f;
            var toe=front.World(map.Natural(front));
            float top=toe.y;
            Check(FieldView.SoleContact(ref heel,ref toe,floor,top,1)==1 && heel!=toe,
                "a boot planted along the slope lost one end");
            Check(FieldView.SoleContact(ref heel,ref toe,floor,top+.23f,1)==1 && toe==heel,
                "a higher tread took weight through the toe before it landed");
            heel.y+=.06f;
            toe.y=heel.y;
            float lift=FieldView.SoleContact(ref heel,ref toe,floor,floor,1);
            heel.y=toe.y=floor+.15f;
            Check(lift>0 && lift<1 && FieldView.SoleContact(ref heel,ref toe,floor,floor,1)==0,
                "a lifting boot kept a full shadow or failed to release");
        }

        static void VehicleBed(Battlefield map)
        {
            // Dig under a parked truck. A shot follows the front axle immediately,
            // but only observers who discover the shell hole see the truck dip.
            var at=new Vector2(26,144);
            var truck=new Section(99,1,Role.Hauler,"Truck",at,-1,map,900).Leader;
            truck.Position=at;
            truck.Facing=Vector2.down;
            var spec=truck.Team.Vehicle;
            spec.LoadPlates();
            var axle=spec.Axles;
            var front=at+truck.Facing*(axle.Wheelbase-axle.Rear);
            var tyre=front+Vector2.right*axle.HalfTrack;
            map.ViewedCraters=map.KnownCraters(1);
            var before=truck.PhysicalBed(map);
            float underside=Strike();
            var hole=new CraterBed.Hole(front,4);
            Check(map.StampCrater(hole),"truck crater did not change the apron");
            var after=truck.PhysicalBed(map);
            var support=spec.Plates.Support;
            var blind=support.Fit(map,at,truck.Facing,true);
            Check(after.Height<before.Height && Vector2.Dot(after.Slope,truck.Facing)<0 &&
                Strike()<underside-.2f && blind==before,"vehicle missed a dip or revealed it under fog");
            map.ViewedCraters.Stamp(hole);
            var visible=support.Fit(map,at,truck.Facing,true);
            Check(visible==after && truck.PhysicalBed(map)==after,"discovering the dip moved the hitbox or left the wheels behind");
            truck.Facing=Vector2.up;
            Check(Vector2.Dot(truck.PhysicalBed(map).Slope,truck.Facing)>0,"turning failed to refresh the wheelbase");
            truck.Position+=Vector2.up*4;
            Check(truck.PhysicalBed(map).Height>after.Height,"vehicle failed to climb off the lip");

            float Strike()
            {
                Check(ShotPath.Crosses(map,truck,tyre.World(-1),tyre.World(5),out var t),"vertical ray missed the front tyre");
                return -1+6*t;
            }
        }

        // The ring of dust a heavy gun throws up is there after its fire has gone.
        static void LaunchDust()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Profile.BatteryFaction(Role.Sokol)));
            var spot=new Vector2(210,211);
            var gun=game.StageCheck(1,Role.Sokol,spot);
            gun.Leader.Facing=Vector2.left;
            Check(game.FireMission(game.Groups[gun.Id],spot+Vector2.right*300)==null,"howitzer refused its mission");
            for (int i=0;i<2000 && (gun.LaidAt<0 || game.Ticks<gun.LaidAt-2);i++) game.Tick();
            using var stage=new CheckView(game,spot.World(game.Map.Natural(spot)),42);
            stage.Frame();
            int calm=stage.View.EffectSprites, fired=0;
            for (int i=0;i<200 && fired==0;i++)
            {
                stage.Frame();
                foreach (var shell in game.Shells) if (shell.Launch && shell.Source==Role.Sokol) fired=shell.Tick;
            }
            Check(fired>0,"howitzer never fired");
            while (game.Ticks<fired+40) stage.Frame();
            Check(stage.View.EffectSprites>calm,"nothing was left two seconds after a howitzer fired");
        }

        static void VehicleContact()
        {
            var model=Profile.Roster[(int)Role.Hauler];
            var copy=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Field/Models/"+model.FreeModel));
            try
            {
                var rig=new FieldView.VehicleRig(copy.transform,model,Faction.FreeTowns);
                var corner=rig.Axles[0];
                var turn=Quaternion.Euler(0,45,0);
                rig.FacingStep=(turn*Vector3.back-Vector3.back).Ground();
                Check(rig.Rolling && (corner.Ground()+rig.PatchStep(corner.x,corner.z)-(turn*corner).Ground()).sqrMagnitude<.000001f,
                    "a pivot left the contact at the previous corner");
                rig.FacingStep=Vector2.zero;
                Check(!rig.Rolling && rig.PatchStep(corner.x,corner.z)==Vector2.zero,"a stopped wheel still swept the ground");
                Check(Mathf.Abs(Laws.PackedEarth.DustTorn(62,10.7f)-4.39f)<.02f && Mathf.Abs(Laws.PackedEarth.DustTorn(2.5f,10.7f)-1.04f)<.02f &&
                    Laws.Pavement.DustTorn(62,10.7f)<.2f && Laws.Field.DustTorn(62,0)==0,
                    "a tank, a pickup, a paved street or a stopped wheel raised another weight of dust than was measured");
                Check(Laws.SnowThrown(1.2f,2.7f)==0 && Laws.SnowThrown(1.2f,4.2f)>0 && Laws.SnowThrown(1.2f,8.3f)>2*Laws.SnowThrown(1.2f,4.2f),
                    "a wheel in snow threw it up at a walk, or no more of it the faster it went");
                Check(Laws.Breath(30).Gone==0 && Laws.Breath(-15).Gone>4*Laws.Breath(12).Gone &&
                    Laws.Idling("EngineTruck",246,-15).Fumes.Gone>0 && Laws.Idling("EngineTruck",246,12).Fumes.Gone==0 &&
                    Laws.Idling("EngineTurbine",1119,-15).Fumes.Gone==0,
                    "breath or exhaust showed in the heat, or not in a frost");
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }

        static void DeckSupport(Battlefield map)
        {
            var span=map.Bridges[0];
            var model=VehicleLibrary.For(Profile.Roster[(int)Role.Hauler],Faction.Union);
            var bed=model.Plates.Support.Fit(map,span.Center,span.Axis,false);
            Check(Mathf.Abs(bed.Height-span.Height(span.Center)-BridgeSpan.TrackLift)<.001f &&
                Mathf.Abs(bed.Height+Vector2.Dot(bed.Slope,span.B-span.Center)-span.Height(span.B)-BridgeSpan.TrackLift)<.001f,
                "truck did not follow both wheel boards and their grade");

            var tank=VehicleLibrary.For(Profile.Roster[(int)Role.Tank],Faction.Union);
            tank.LoadPlates();
            var across=Vector2.Perpendicular(span.Axis);
            var edge=span.Center+across*tank.HalfTrack;
            var shoe=across*tank.Ride.Tread;
            var support=tank.Plates.Support.Fit(map,span.Center,span.Axis,false);
            float bare=Footing.Surface(map,edge);
            float lift=Footing.Surface(map,edge,shoe)-bare;
            Check(Mathf.Abs(bare-span.Height(edge))<.00001f &&
                Mathf.Abs(lift-BridgeSpan.TrackLift)<.00001f &&
                Mathf.Abs(support.Height-span.Height(span.Center)-BridgeSpan.TrackLift)<.001f,
                "a track wider than the bridge boards dropped through them");
        }

        static void InterruptedFreight()
        {
            FieldView.FreightPose Return(float age) => new(1,false,false,age,retained:1);
            Check(Return(0).Weight==0 && Return(.3f).Weight is >0 and <1 && Return(1).Weight==1 &&
                Return(1).BackAcross==1,"a retained skid loaded the suspension before returning or counted the delivered skid");
            var split=new FieldView.FreightStop { Pose=Return(.3f) };
            Check(split.Coupled,"a returning skid could be culled between lift and bed");
            split.Pose=Return(1);
            Check(!split.Coupled,"a stowed skid kept the truck attached to the lift");

            var game=new Skirmish(Vale.Load(District.RedSalt));
            DeckSupport(game.Map);
            game.Sites[0].Ammo=720;
            var site=game.Prebuild(Works.ForwardBase);
            Check(site!=null,"no yard pickup for the paused road");
            var truck=game.OwnTruck(site);
            var pickup=new FieldView.FreightStop();
            void Look() => pickup.Serve(new Motion(truck.Leader,1,game.Ticks,forView:true,friendly:true),truck,game.Ticks+1);
            Check(game.Wait(()=>
            {
                Look();
                return pickup.Handling && pickup.Pose.Weight is >0 and <1;
            },120),"no skid between the lift and the bed");
            float weight=pickup.Pose.Weight;
            Look();
            Check(pickup.Handling && pickup.Pose.Weight==weight,"a second look at the same moment moved the skid");
            // The road is called off. The skid stands whole for half a second and fades over the next one.
            game.CancelSupply(game.Groups[truck.Id]);
            site.TruckDue=int.MaxValue;
            site.Truck=null;
            Look();
            Check(pickup.Active && pickup.Pose.CartFade==0,"a called-off pickup vanished at once");
            for (int i=0;i<14;i++) { game.Tick(); Look(); }
            Check(pickup.Active && pickup.Pose.CartFade is >0 and <1,"a called-off pickup never faded");
            for (int i=0;i<16;i++) { game.Tick(); Look(); }
            Check(!pickup.Active,"cancelled pickup left a phantom cart");

            // The first delivery from the edge of the map, a moment before it is handed over.
            game=new Skirmish(Vale.Load(District.RedSalt));
            var stop=new FieldView.FreightStop();
            for (int i=0;i<DeliverySchedule.First*Production.TicksPerSecond-10;i++) game.Tick();
            stop.Arrival(game,game.Own,1);
            var held=stop.Pose;
            game.Sites[0].Lost=true;
            game.Tick();
            stop.Arrival(game,game.Own,.5f);
            Check(!stop.Handling && !stop.Received && stop.Active && held.FrontAcross is >0 and <1 &&
                held.FrontAcross==stop.Pose.FrontAcross && held.Weight==stop.Pose.Weight,
                "blocked handover reloaded the truck or dropped the lift");
            game.Sites[0].Lost=false;
            game.Tick();
            stop.Arrival(game,game.Own,0);
            Check(stop.Handling && held.FrontAcross==stop.Pose.FrontAcross,"resumed handover skipped a skid position");
            stop.Arrival(game,game.Own,1);
            Check(stop.Pose.FrontAcross>held.FrontAcross,"resumed handover never advanced");
        }

        public static void Run()
        {
            WallOpacity();
            FrameEvents();
            BurstMotion();
            BurstPictures();
            TracerCadence();
            BlastPersistence();
            SmokeRelief();
            SmokeOrder();
            SpriteLayers();
            var near=Vector2.right;
            Check(Landscape.Deflection(near,.13f,5).x>0 && Landscape.Deflection(near*4,.13f,5)==Vector2.zero &&
                Landscape.Deflection(near,.44f,5).x<0 && Landscape.Deflection(near,.7f,5)==Vector2.zero,
                "foliage must bend outwards, travel, spring back and settle");
            // A Black Hawk in the hover: peak 13.1 m out, 22 m/s there.
            Check(Landscape.Lay(near*13,13.1f,22,0).x>.8f && Landscape.Lay(near*40,13.1f,22,0).x is >0 and <.5f &&
                Landscape.Lay(near,13.1f,22,0)==Vector2.zero && Landscape.Lay(near*60,13.1f,22,0)==Vector2.zero &&
                Landscape.Lay(near*13,13.1f,4,0)==Vector2.zero,
                "foliage must lie away from a rotor, less with distance, and stand under its middle and beyond its reach");
            var layout=Vale.Load(District.RedSalt);
            layout.props=Array.Empty<Vale.Prop>();
            // Keep the apron loose and give falling scrap a hard road and
            // a depression below sea level, both on the dry survey.
            int stride=layout.Size.Width+1;
            var roads=new byte[layout.Size.Width*layout.Size.Height/8];
            int roadCell=144*layout.Size.Width+29;
            roads[roadCell/8]=(byte)(1<<(roadCell%8));
            layout.roads=Convert.ToBase64String(roads);
            // A flat apron, an uphill grade and a second flat for a fresh cut.
            for (int z=137;z<=151;z++)
            for (int x=20;x<=53;x++)
                layout.levels[z*stride+x]=checked((short)(150+25*Mathf.Clamp(x-33,0,8)));
            for (int z=142;z<=146;z++)
            for (int x=58;x<=62;x++) layout.levels[z*stride+x]=-50;
            var map=new Battlefield(layout);
            var graze=new Vector3(31,2.5f,144);
            var acrossBank=Vector3.right*60;
            float Across(Vector3 start) => .15f*ShotPath.Remaining(map,start,start+acrossBank*.15f,false,0,0).Time;
            float blocked=Across(graze);
            Check(Mathf.Abs((graze+acrossBank*blocked).x-37)<.01f &&
                Across(graze+Vector3.up*2)==.15f,
                "a ricochet passed through the rising bank or stopped over open ground");
            ContactShade(map);
            VehicleContact();
            InterruptedFreight();
            var surface=new LandingSurface();
            const float g=9.8f,r=.05f;
            FieldEffects.Debris Drop(Vector3 at,Vector3 velocity,float life=5) =>
                new(map,surface,at,velocity,g,r,life);

            var impact=new Vector3(23,1.73f,144);
            var launch=FieldEffects.FragmentVelocity(new Vector3(.85f,.55f,0),6);
            var clod=Drop(impact,launch);
            const float clear=.45f;
            Check(clod.Hit>clear && clod.Where(impact,launch,g,clear).x>impact.x+3,
                "low debris landed or stayed inside the cloud as it rose");

            var start=new Vector3(23,3.55f,144);
            var speed=Vector3.right*3;
            var dry=Drop(start,speed);
            Vector3 Dry(float age) => dry.Where(start,speed,g,age);
            float t=Mathf.Sqrt(4/g);
            Check(Mathf.Abs(dry.Hit-t)<.002f && dry.Stop>dry.Hit,
                "missed the apron or failed to rebound");
            var settled=Dry(dry.Stop);
            var midpoint=Dry((dry.Hit+dry.Stop)*.5f);
            float drift=settled.x-Dry(dry.Hit).x;
            Check(midpoint.y>settled.y+.03f && drift>0 && drift<speed.x*(dry.Stop-dry.Hit) &&
                  Mathf.Abs(settled.y-1.55f)<.001f,"bounce lost lift, friction, or radius");
            Check(Dry(dry.Stop+1)==settled && Dry((dry.Hit+dry.Stop)*.5f)==midpoint &&
                  Dry(.1f)==start+speed*.1f-Vector3.up*(.005f*g),"settled chip moved or rewinding changed the arc");
            Check(!dry.Settled(dry.Hit,out _) && dry.Settled(dry.Stop,out var markAt) && markAt==settled &&
                  dry.Settled(dry.Stop+1,out var skipped) && skipped==markAt,
                  "fragment left a mark before its last bounce or away from its landing");
            var shortFlight=Drop(start,speed,.08f);
            Check(float.IsPositiveInfinity(shortFlight.Hit) && shortFlight.Normal==Vector3.up && !shortFlight.Settled(1,out _),
                "a short spark hit or tilted toward a surface after expiry");

            var metal=new FieldEffects.TumblingPiece(map,surface,start,speed,.64f);
            var rubber=new FieldEffects.TumblingPiece(map,surface,start,speed,1.8f);
            float touch=metal.Flight.Hit;
            Check(metal.At(touch)==rubber.At(touch) && metal.At(touch)==metal.Flight.Contact &&
                rubber.At(metal.Flight.Stop).y>metal.At(metal.Flight.Stop).y+.1f &&
                rubber.At(2)==rubber.At(rubber.Flight.Stop),"fragment changed its first contact or lost material response");

            start=new Vector3(37,4.6f,144);
            var slope=Drop(start,Vector3.zero);
            var end=slope.Where(start,Vector3.zero,g,4);
            Check(end.x<start.x-.04f && Mathf.Abs(end.y-map.Bed(end.Ground())-r*Mathf.Sqrt(1.0625f))<.002f,
                "slope did not turn the bounce downhill and support its radius");
            var bank=slope.Normal;
            var loose=FieldEffects.DirtJet(Vector3.right,bank,false,4,out var skim);
            var packed=FieldEffects.DirtJet(Vector3.right,bank,true,4,out _);
            var square=FieldEffects.DirtJet(-bank,bank,false,4,out var driftAlongBank);
            Check(skim.y>0 && Vector3.Dot(packed-loose,skim)>0 && Vector3.Dot(packed,bank)>0 &&
                Vector3.Dot(packed-loose,bank)<0 && driftAlongBank.sqrMagnitude<.000001f &&
                Vector3.Dot(square.normalized,bank)>.999f,
                "ground spray cut through the bank, lost its road skid or slipped sideways at normal incidence");
            var frame=slope.RestingFrame(Vector3.zero,g);
            var downhill=frame*Vector3.right;
            Check(downhill.x<0 && downhill.y<0 && Vector3.Dot(frame*Vector3.back,slope.Normal)>.999f,
                "a vertical drop ignored the downhill skip or rolled into the grade");
            var rebound=Drop(start,Vector3.zero,(slope.Hit+slope.Stop)*.5f);
            surface.Support(rebound.Contact,r,out var normal);
            Check(rebound.Hit<slope.Stop && float.IsPositiveInfinity(rebound.Stop) && rebound.Normal==normal,
                "expiring in mid-bounce lost the slope of the first contact");
            start=new Vector3(32,2.15f,144);
            var uphill=Drop(start,Vector3.right*6);
            Check(uphill.Hit<Mathf.Sqrt(1.2f/g)-.016f,"carried the launch floor through rising ground");

            var road=new Vector3(29.5f,3.55f,144.5f);
            var hard=Drop(road,Vector3.zero);
            Check(hard.Stop-hard.Hit>dry.Stop-dry.Hit &&
                Vector3.Dot(hard.RestingFrame(Vector3.zero,g)*Vector3.back,Vector3.up)>.999f &&
                Mathf.Abs(hard.Where(road,Vector3.zero,g,4).y-1.55f)<.002f,
                "road failed to return a harder bounce than loose soil");
            var low=new Vector3(60,1,144);
            var basin=Drop(low,Vector3.zero);
            Check(basin.Stop>basin.Hit && Mathf.Abs(basin.Contact.y+.5f-r)<.001f,
                "a dry depression swallowed debris at the waterline");

            var over=new Vector3(46,4,144);
            Check(FieldEffects.BlowStrength(.065f,.3f)>FieldEffects.LeastBlow && FieldEffects.BlowStrength(.065f,1.4f)<FieldEffects.LeastBlow,
                "a rifle fired lying down raised no dust, or one fired standing did");
            var before=Drop(over,Vector3.zero);
            Check(!before.GroundMoved(map,surface,r),"a settled chip lost its untouched backing");
            map.Excavate(new Vector2(43,144),new Vector2(50,144));
            Excavation(map,surface);
            var after=Drop(over,Vector3.zero);
            Check(before.GroundMoved(map,surface,r) && !after.GroundMoved(map,surface,r) &&
                !after.Settled(before.Stop,out _) && after.Settled(after.Stop,out _),
                "a cut under falling debris left it suspended over the new trench");
            Check(after.Hit>before.Hit && Mathf.Abs(after.Where(over,Vector3.zero,g,4).y-
                  (map.Natural(over.Ground())+LandingSurface.Boards+r))<.002f,
                "freshly excavated ground did not land debris on the boardwalk");

            // Compare the fragment's entire search bracket to the full pose
            // patch across a slope, undisturbed ground, the lip and the floor.
            var pose=new LandingSurface();
            // The centre misses the brush, but the contact patch crosses its raised lip.
            var edge=new Vector2(46,146.5f);
            var lip=edge-Vector2.up*.25f;
            pose.Sample(map,edge.World(0),false,map.CutWeight(edge),true);
            surface.SampleImpact(map,edge,map.CutWeight(edge));
            float expected=map.DugHeight(lip,true);
            Check(map.CutWeight(edge)==0 && Mathf.Abs(pose.Floor(lip.World(0))-expected)<.0001f &&
                Mathf.Abs(surface.Floor(lip.World(0))-expected)<.0001f,"contact patch lost the outer trench bank");
            foreach (float x in new[]{37f,41f,43f,46f})
            for (int j=-24;j<=24;j++)
            {
                var q=new Vector2(x,j*.125f+144);
                float weight=map.CutWeight(q);
                pose.Sample(map,q.World(0),false,weight,true);
                surface.SampleImpact(map,q,weight);
                for (int k=0;k<8;k++)
                {
                    float angle=k*Mathf.PI/4;
                    var p=(q+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*.29f).World(0);
                    float height=pose.Support(p,r,out var poseNormal);
                    float chip=surface.Support(p,r,out var actual);
                    Check(Mathf.Abs(height-chip)<.00001f && poseNormal==actual,"fragment support differs from occupied ground");
                }
            }

            var scene=new FieldView.ContactScenery();
            var at=start.Ground();
            map.Fence(Works.Sandbags,at,at);
            scene.Sync(map);
            Check(scene.Near(at,false,1).Radius==0 && scene.Near(at,true,1).Radius==0,
                "an empty wall segment became scenery");
            var face=(at-Vector2.right*Battlefield.BagHalfWidth).World(map.Natural(at)+.12f);
            float Skim() => .04f*ShotPath.Remaining(map,face-Vector3.right,face+Vector3.right,false,0,0).Time;
            Check(Skim()==.04f,"an empty wall shortened a reflected streak");
            float floor=map.ImpactFloor(at);
            var truck=at.World(floor+2.4f);
            Check(FieldEffects.LiftsDust(map,truck,floor,true) && !FieldEffects.LiftsDust(map,truck,floor,false) &&
                !FieldEffects.LiftsDust(map,truck+Vector3.up*4,floor,true),"vehicle strike and high airburst displaced the same dust");
            map.Fence(Works.Sandbags,at-Vector2.up,at+Vector2.up);
            Check(!FieldEffects.LiftsDust(map,truck,floor,true),"the strike swept dust through solid cover");
            scene.Sync(map);
            Check(Mathf.Abs(Skim()*50-1)<.002f,"a reflected streak missed the near face of completed sandbags");
            Check(scene.Near(at,true,1).Radius>0 && scene.Near(at,false,1).Radius==0,
                "a real wall after an empty segment should support a vault without making people duck");
            VehicleBed(map);
            LaunchDust();
        }
    }
}
