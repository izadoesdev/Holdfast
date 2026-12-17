using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class FieldWearChecks
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Field wear: "+reason);
        }

        static void RainPlayback(Battlefield map)
        {
            // A slot reused across a pan, pause and rewind must give the same
            // fall as arriving at that point for the first time.
            var cell=new FieldEffects.RainCell();
            foreach (var (x,z) in new[]{(0,0),(64,0),(64,-64),(0,0)})
            for (int i=0;i<48;i++)
            {
                float time=7+Mathf.Min(i,47-i)/16f;
                int quality=i%3==0 ? 4 : 16;
                var fresh=new FieldEffects.RainCell();
                bool active=cell.Sample(x,z,time,quality,out float age);
                Check(active==fresh.Sample(x,z,time,quality,out float first),"particle quality reused a stale drop");
                if (!active) continue;
                var landing=cell.Trace(map,time,age);
                Check(age==first && cell.Rate==fresh.Rate && landing.Equals(fresh.Trace(map,time,first)) &&
                    cell.StartWind.Equals(fresh.StartWind) && cell.EndWind.Equals(fresh.EndWind),
                    "revisiting a shower changed a drop's path");
            }
            Check(cell.Sample(12,91,7,16,out float held),"missing drop over the cut");
            var before=cell.Trace(map,7,held);
            map.Excavate(cell.At-Vector2.up,cell.At+Vector2.up);
            var after=cell.Trace(map,7,held);
            Check(after.y<before.y && after.y==map.Elevation(cell.At),"a new trench left a drop on the old ground");
        }

        public static void Run()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.bridges=new[]{108};
            var map=new Battlefield(layout);
            var house=map.Structures[0];
            float intact=FieldEffects.RainCover(house);
            house.Integrity=.2f;
            Check(intact>Structure.Upstairs && FieldEffects.RainCover(house)==Structure.Upstairs,
                "roof loss left the upper room dry or drenched the lower one");
            house.Integrity=0;
            Check(FieldEffects.RainCover(house)==0,"rubble still sheltered the ground");
            house.Integrity=1;
            Check(FieldEffects.RainCover(house)==intact,"a restored roof still leaked");
            var dry=new Vector2(25.5f,139.5f);
            var bank=new Vector2(layout.middle[80]+layout.halfWidth[80]+.7f,80);
            var bridge=new Vector2(layout.middle[108],108);
            var p=new Section(0,1,Role.Engineer,"Sample",dry,-1,map,0).Leader;

            FieldView.FieldWear Hold(Vector2 at,Stance stance,Duty duty)
            {
                p.Position=p.Previous=at;
                p.Stance=stance;
                p.Duty=duty;
                var wear=new FieldView.FieldWear();
                for (int i=0;i<=20;i++)
                    wear.Observe(map,p.Key,p.Team.Role,new Motion(p,1,i*4),i*4,i);
                return wear;
            }

            var standing=Hold(dry,Stance.Stand,Duty.Waiting);
            var knee=Hold(dry,Stance.Crouch,Duty.Waiting);
            var prone=Hold(dry,Stance.Prone,Duty.Waiting);
            Check(!standing.Dirty && knee.First.Dirt>0 && prone.First.Dirt>knee.First.Dirt,
                "pressure did not follow stance, or a clean uniform needed a property block");
            var deck=Hold(bridge,Stance.Prone,Duty.Waiting);
            Check(deck.First.Grade==0,"water through the bridge deck");
            p.Stance=Stance.Stand;
            var shower=new Color(1,.8f,.4f);
            for (int i=0;i<20;i++)
                deck.First.Deposit(map,bridge,.2f,true,0,0,false,shower);
            var soaked=deck.First;
            Check(soaked.Rain>0 && soaked.Layers(.78f)!=0 && soaked.Damp==0 && soaked.Mud==0 && soaked.Dirt==0,
                "standing in rain on the deck stayed dry or picked up soil");
            deck.Observe(map,p.Key,p.Team.Role,new Motion(p,1,80),80,21);
            Check(deck.First.Rain==soaked.Rain,"a paused shower changed the uniform");
            deck.Observe(map,p.Key,p.Team.Role,new Motion(p,1,100),100,25);
            Check(deck.First.Rain>0 && deck.First.Rain<soaked.Rain,"lost sight did not drain the film gradually");
            deck.Dirty=false;
            deck.Observe(map,p.Key,p.Team.Role,new Motion(p,1,0),0,26);
            Check(deck.First.Layers(.78f)==0 && deck.Dirty,"rewind kept the previous shower");
            p.Duty=Duty.Moving;
            for (int i=0;i<=40;i++)
            {
                p.Position=dry+Vector2.right*(i*.5f);
                p.Previous=p.Position-Vector2.right*.125f;
                standing.Observe(map,p.Key,p.Team.Role,new Motion(p,1,i*4+80),i*4+80,i+21);
            }
            Check(standing.Dirty && standing.First.Dust>0 && standing.First.Dirt>0,"dry travel left no visible wear");
            p.Team.Work=new Assignment { Type=Works.Trench, Start=dry };
            var digging=Hold(dry,Stance.Stand,Duty.Working);
            Check(digging.First.Dirt>prone.First.Dirt && digging.First.Mud>0,"no lifted spoil");
            var wet=Hold(bank,Stance.Crouch,Duty.Assisting);
            var stain=wet.First;
            var tint=stain.Finish(false,.78f,out float gloss);
            wet.Observe(map,0,p.Team.Role,new Motion(p,1,80),80,21);
            Check(wet.First.Damp==stain.Damp && wet.First.Dirt==stain.Dirt,"paused contact advanced");
            wet.Observe(map,0,p.Team.Role,new Motion(p,1,84),84,24);
            Check(wet.First.Mud==stain.Mud && wet.First.Damp<stain.Damp,"missing contact kept gathering mud");
            wet.Observe(map,0,p.Team.Role,new Motion(p,1,1400),1400,26);
            var baked=wet.First.Finish(false,.78f,out float matte);
            Check(wet.First.Damp==0 && wet.First.Mud==stain.Mud && stain.Mud>0 && baked.r>tint.r && gloss>matte,
                "drying lost the stain or kept its wet sheen");
            wet.Dirty=false;
            wet.Observe(map,1_000_000,p.Team.Role,new Motion(p,1,1400),1400,27);
            Check(wet.First.Grade==0 && wet.Dirty,"replacement inherited the previous uniform");

            var run=new FieldView.FieldWear();
            void Drive(int i,Vector2 at,Freight state) => run.Observe(map,0,Role.Hauler,
                new Motion(at,Vector2.up,4,state,false,state==Freight.Wrecked ? i*4 : -1),i*4,i,1.2f);
            var edge=bank+Vector2.right*1.2f;
            Drive(0,edge-Vector2.up,Freight.Outbound);
            Drive(1,edge,Freight.Outbound);
            Check(run.First.Dust>0 && run.First.Damp==0 && run.Second.Mud>0 && run.Second.Damp>0,
                "dry and muddy sides of a truck picked up the same soil");
            var sheltered=run.First;
            sheltered.Deposit(map,dry,1,true,0,0,false,Color.clear);
            run.First.Deposit(map,dry,1,true,0,0,false,shower);
            var hull=FieldView.Coating.Across(run.First,run.Second);
            Check(run.First.Dust<sheltered.Dust && hull.Rain>0 && hull.Rain<run.First.Rain && run.Second.Rain==0,
                "rain on one side failed to rinse dust or soaked the sheltered side");
            Drive(2,edge,Freight.Wrecked);
            Drive(3,dry,Freight.Loading);
            Check(run.First.Grade==0 && run.Second.Grade==0,"replacement truck inherited its predecessor's trip");

            var machine=new Section(1,1,Role.Mole,"Excavator",dry,-1,map,12).Leader;
            machine.Previous=machine.Position=bank+Vector2.right*4;
            machine.Facing=machine.PreviousFacing=Vector2.up;
            machine.Duty=Duty.Working;
            machine.Team.Work=new Assignment { Type=Works.Trench, Start=bank };
            var digger=new FieldView.FieldWear();
            for (int i=0;i<=10;i++)
                digger.Observe(map,machine.Key,Role.Mole,new Motion(machine,1,i*4),i*4,i,1.127f);
            Check(digger.Bucket.Mud>0 && digger.First.Grade==0 && digger.Second.Grade==0,
                "bucket missed the wet cut or transferred mud to stationary tracks");

            var edgeOfCut=dry+Vector2.right*4;
            var scar=new[] { dry,dry+Vector2.up,edgeOfCut,dry+Vector2.down };
            var points=Array.ConvertAll(scar,point=>FieldEffects.GroundPoint(map,point));
            int first=map.Cuts.Count;
            var block=new FieldEffects.ScarBlock();
            var ring=new Vector3[FieldEffects.ScarBlock.Size*4];
            int last=ring.Length-4;
            Array.Copy(points,0,ring,last,4);
            block.Write(ring,last,true);
            var far=dry-Vector2.up*16;
            map.Excavate(far+Vector2.right,far-Vector2.right);
            Check(!block.Near(map,first),"a distant trench woke the impact block");
            Check(!FieldEffects.Displaced(map,points,0),"new impact lost its ground");
            map.Excavate(edgeOfCut-Vector2.up,edgeOfCut+Vector2.up);
            Check(block.Near(map,first) && FieldEffects.Displaced(map,points,0),"old impact floated over a fresh trench");
            for (int i=0;i<4;i++) ring[i]=FieldEffects.GroundPoint(map,far);
            block.Write(ring,0,true);
            Check(block.Near(map,first+1),"a wrapped impact lost the older end of its block");
            for (int i=4;i<=last;i+=4) block.Write(ring,i,false);
            Check(block.Near(map,first) && !block.Near(map,first+1),"a wall retained the overwritten ground footprint");
            points[2]=FieldEffects.GroundPoint(map,edgeOfCut);
            Check(!FieldEffects.Displaced(map,points,0) && !FieldEffects.Displaced(map,points,0,true),
                "new mark on the trench floor lost its backing");
            points[3].y+=Battlefield.BoardLevel;
            Check(FieldEffects.Displaced(map,points,0,true),"a reset left a mark under restored terrain");
            RainPlayback(map);
        }
    }
}
