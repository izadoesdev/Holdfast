using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class InfantryChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Infantry: "+message);
        }

        static void Individuals()
        {
            var looks=new bool[12,6,6];
            int count=0;
            foreach (int start in new[]{0,1_000_000})
                for (int key=start;key<start+2048;key++)
                {
                    var p=new FieldView.Individual(key);
                    Check(p.Face==FieldView.Individual.Head(key),"portrait mismatch");
                    Check(p.Height>.93f && p.Height<1.07f,"scale outside rig range");
                    for (int i=1;i<6;i++)
                        Check(p.Face!=FieldView.Individual.Head(key+i),"duplicate face in a fresh squad");
                    if (looks[p.Face,p.Dress,p.Pack]) continue;
                    looks[p.Face,p.Dress,p.Pack]=true;
                    ++count;
                }
            Check(count==looks.Length,"wardrobe combinations unreachable");
        }

        static void GroundContacts(Battlefield map,Vector2 at)
        {
            var ground=new LandingSurface();
            var p=at.World(map.Natural(at));
            Check(FieldView.Tread(map,at,true)==FoleyTone.Boards,"indoor step left an outdoor print");
            Check(ground.Sample(map,p,false,0,true) && Mathf.Abs(ground.Floor(p)-p.y)<.001f,"boot above flat field");
            Check(!ground.Sample(map,p,false,0,true),"stationary support resampled");
            Check(ground.Sample(map,p,false,0),"fall reused the smaller stride patch");
            map.Excavate(at-Vector2.up*5,at+Vector2.up*5);
            Check(FieldView.Tread(map,at,false)==FoleyTone.Boards,"trench did not sound like the deck");
            Check(ground.Sample(map,p,false,map.CutWeight(at),true) &&
                Mathf.Abs(ground.Floor(p)-p.y-LandingSurface.Boards)<.001f,"boot missed the duckboards");
            p.y+=2;
            Check(ground.Sample(map,p,true,0,true) && ground.Floor(p)==p.y && ground.Wall==Vector3.zero,
                "room inherited the trench floor");
            Check(FieldView.PalmLoad("Lower",.65f,.65f)==1 && FieldView.PalmLoad("Rise",.65f,.35f)==1 &&
                FieldView.PalmLoad("Rise",.26f,.74f)==0,"reversing stance lost or retained the support hand");
            Check(FieldView.PalmLoad("Dive",0,.735f)==1 && FieldView.PalmLoad("Dive",0,1)==0 &&
                FieldView.PalmLoad("Crawl",1,.69f)==1 && FieldView.PalmLoad("Crawl",1,.21f)==0,
                "load did not follow the free glove");
        }

        static void Rhythm()
        {
            foreach (var take in new[]{"Walk","Run","Sprint","Scramble","CrouchWalk","Limp","Carry","Drag"})
            foreach (int samples in new[]{5,19,120})
            {
                int left=0,right=0;
                for (int i=1;i<=3*samples;i++)
                {
                    float now=(float)i/samples;
                    var hit=FieldView.ContactsIn(take,(float)(i-1)/samples,now);
                    if ((hit&FieldView.Beat.Left)!=0) left++;
                    if ((hit&FieldView.Beat.Right)!=0) right++;
                    Check(FieldView.ContactsIn(take,now,now)==FieldView.Beat.None,"paused boot stepped twice");
                }
                Check(left==3 && right==3,"stride contacts changed with sampling rate: "+take);
            }
            Check(FieldView.ContactsIn("Limp",.14f,.17f)==FieldView.Beat.Left &&
                FieldView.ContactsIn("Limp",.6f,.62f)==FieldView.Beat.Right,"limp lost asymmetric foot timing");
            Check(FieldView.ContactsIn("Dig",.25f,.4f)==FieldView.Beat.Dig &&
                FieldView.ContactsIn("Dig",.5f,.75f)==FieldView.Beat.Cast &&
                FieldView.ContactsIn("Help",.35f,.64f)==FieldView.Beat.None &&
                FieldView.ContactsIn("Build",.7f,.8f)==FieldView.Beat.Knock &&
                FieldView.ContactsIn("Crawl",.48f,.53f)==FieldView.Beat.Pull,"action lost its contact frame");
        }

        public static void Run()
        {
            Individuals();
            Rhythm();
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*78;

            (float distance,float fatigue) Travel(bool run)
            {
                var game=new Skirmish(flat);
                var team=game.StageCheck(1,Role.Line,start);
                var group=game.Groups[team.Id];
                game.Tick();
                Check(game.Move(group,goal,run) && group.Pending && team.RunOrder<0,"order bypassed the radio");
                bool sprint=false, reported=false;
                for (int i=0;i<180;i++)
                {
                    game.Tick();
                    foreach (var p in team.People)
                    {
                        Check(!p.Running || run && p.LastOrder==group.Issued,"pace changed before local delivery");
                        sprint |= p.Running && p.Velocity.sqrMagnitude>4.3f*4.3f;
                    }
                    foreach (var p in group.People) reported |= p.Running;
                }
                Check(sprint==run && reported==run,"missing stride or run report");
                float distance=0, fatigue=0;
                foreach (var p in team.People)
                {
                    distance+=p.Position.y-start.y;
                    fatigue+=p.Fatigue;
                }
                if (run)
                {
                    var runner=Array.Find(team.People,p=>p.Running);
                    Check(runner!=null,"no runners on open ground");
                    float effort=runner.Fatigue;
                    runner.Fatigue=.85f;
                    Check(!runner.Running,"out of breath but still running");
                    runner.Fatigue=effort;
                    runner.Health=Condition.Injured;
                    Check(!runner.Running,"injured runner");
                    runner.Health=Condition.Fit;
                    Check(game.Move(group,goal),"plain move refused");
                    for (int i=0;i<90;i++) game.Tick();
                    Check(team.LastOrder==group.Issued && team.RunOrder<0 &&
                        Array.TrueForAll(team.People,p=>!p.Running),"run outlived order");
                    var vehicle=game.Groups[1];
                    Check(game.Move(vehicle,goal,true) && vehicle.Task=="Move","vehicle inherited infantry pace");
                }
                else GroundContacts(game.Map,start);
                return (distance,fatigue);
            }
            var normal=Travel(false);
            var fast=Travel(true);
            Check(fast.distance>normal.distance*1.25f && fast.fatigue>normal.fatigue*2,
                "run should cover more ground and cost more effort");
        }
    }
}
