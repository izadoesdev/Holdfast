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

        public static void Run()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.bridges=new[]{108};
            var map=new Battlefield(layout);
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
            Check(Hold(bridge,Stance.Prone,Duty.Waiting).First.Grade==0,"water through the bridge deck");
            p.Stance=Stance.Stand;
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

            var edgeOfCut=dry+Vector2.right*3;
            var scar=new[] { dry,dry+Vector2.up,edgeOfCut,dry+Vector2.down };
            var points=Array.ConvertAll(scar,point=>FieldEffects.GroundPoint(map,point));
            Check(!FieldEffects.Displaced(map,points,0),"new impact lost its ground");
            map.Excavate(edgeOfCut-Vector2.up,edgeOfCut+Vector2.up);
            Check(FieldEffects.Displaced(map,points,0),"old impact floated over a fresh trench");
            points[2]=FieldEffects.GroundPoint(map,edgeOfCut);
            Check(!FieldEffects.Displaced(map,points,0),"new mark on the trench floor lost its backing");
        }
    }
}
