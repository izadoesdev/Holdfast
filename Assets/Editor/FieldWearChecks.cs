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
            var layout=CheckTerrain.Open();
            layout.roads=null;
            var map=new Battlefield(layout);
            var house=map.Structures[0];
            float intact=house.Overhead;
            house.Integrity=.2f;
            Check(intact>Structure.Upstairs && house.Overhead==Structure.Upstairs,
                "roof loss left the upper room dry or drenched the lower one");
            house.Integrity=0;
            Check(house.Overhead==0,"rubble still sheltered the ground");
            house.Integrity=1;
            Check(house.Overhead==intact,"a restored roof still leaked");
            var dry=new Vector2(25.5f,139.5f);
            var boards=dry+Vector2.up*12;
            map.Excavate(boards-Vector2.right*3,boards+Vector2.right*3);
            var p=new Section(0,1,Role.Line,"Sample",dry,-1,map,0).Leader;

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
            var deck=Hold(boards,Stance.Prone,Duty.Waiting);
            Check(deck.First.Grade==0,"soil transferred through the trench boards");
            var spoil=deck.First;
            spoil.Deposit(map,boards,1,true,0,1,true);
            Check(spoil.Dirt>0 && spoil.Mud>0 && deck.First.Grade==0,
                "lifting spoil left the same clean coat as standing on the boards");
            p.Stance=Stance.Stand;
            deck.First=spoil;
            Check(deck.First.Layers(.78f)!=0,"spoil on the coat never reached the shader");
            deck.Dirty=false;
            deck.Observe(map,p.Key,p.Team.Role,new Motion(p,1,0),0,26);
            Check(deck.First.Layers(.78f)==0 && deck.Dirty,"rewind kept the later spoil");
            p.Duty=Duty.Moving;
            for (int i=0;i<=40;i++)
            {
                p.Position=dry+Vector2.right*(i*.5f);
                p.Previous=p.Position-Vector2.right*.125f;
                standing.Observe(map,p.Key,p.Team.Role,new Motion(p,1,i*4+80),i*4+80,i+21);
            }
            Check(standing.Dirty && standing.First.Dust>0 && standing.First.Dirt>0,"dry travel left no visible wear");
            var wet=Hold(dry,Stance.Crouch,Duty.Assisting);
            for (int i=0;i<5;i++) wet.First.Deposit(map,dry,1,true,0,1,true);
            var stain=wet.First;
            var tint=stain.Finish(false,.78f,out float gloss);
            wet.Observe(map,p.Key,p.Team.Role,new Motion(p,1,80),80,21);
            Check(wet.First.Damp==stain.Damp && wet.First.Dirt==stain.Dirt,"paused contact advanced");
            wet.Observe(map,p.Key,p.Team.Role,new Motion(p,1,84),84,24);
            Check(wet.First.Mud==stain.Mud && wet.First.Damp<stain.Damp,"missing contact kept gathering mud");
            wet.Observe(map,p.Key,p.Team.Role,new Motion(p,1,1400),1400,26);
            var baked=wet.First.Finish(false,.78f,out float matte);
            Check(wet.First.Damp==0 && wet.First.Mud==stain.Mud && stain.Mud>0 && baked.r>tint.r && gloss>matte,
                "drying lost the stain or kept its wet sheen");
            wet.Dirty=false;
            wet.Observe(map,1_000_000,p.Team.Role,new Motion(p,1,1400),1400,27);
            Check(wet.First.Grade==0 && wet.Dirty,"replacement inherited the previous uniform");

            var run=new FieldView.FieldWear();
            void Drive(int i,Vector2 at,Freight state,int truck=0) => run.Observe(map,truck,Role.Hauler,
                new Motion(at,Vector2.up,4,state,false,idle:false,stores:0,riders:0),i*4,i,1.2f);
            // Only one set of wheels runs down the cut, the other follows
            // the untouched ground alongside it.
            var edge=dry+Vector2.up*21;
            var track=edge-Vector2.right*1.2f;
            map.Excavate(track-Vector2.up*3,track+Vector2.up*3);
            Drive(0,edge-Vector2.up,Freight.Outbound);
            Drive(1,edge,Freight.Outbound);
            Check(run.First.Dust>0 && run.First.Damp==0 && run.Second.Grade==0,
                "wheels on bare soil and trench boards picked up the same dust");
            var hull=FieldView.Coating.Across(run.First,run.Second);
            Check(hull.Dust>0 && hull.Dust<run.First.Dust,"dust on one side missed the hull or covered all of it");
            Drive(3,dry,Freight.Loading,truck:1);
            Check(run.First.Grade==0 && run.Second.Grade==0,"replacement truck inherited its predecessor's trip");

            // A tank out in the snow: white from the night, bare once it has driven, white again after a while, bare in the desert.
            var winter=new Battlefield(Vale.Load(District.Rimewater));
            var parked=new FieldView.FieldWear();
            int pass=0,second=Production.TicksPerSecond;
            void Stand(Battlefield on,int tick,Vector2 at) => parked.Observe(on,7,Role.Hauler,
                new Motion(at,Vector2.up,0,Freight.Loading,false,idle:true,stores:0,riders:0),tick,pass++,1.2f);
            var place=winter.Size.Center;
            Stand(winter,0,place);
            Check(parked.Snowed>=30 && parked.Dirty,"a night in the snow left it bare");
            for (int i=1;i<=100;i++) Stand(winter,i*second/5,place+Vector2.up*i);
            Check(parked.Snowed<=1,"snow stayed on through a hundred metres' drive");
            place+=Vector2.up*100;
            for (int i=1;i<=60*5;i++) Stand(winter,20*second+i*second/5,place);
            uint minute=parked.Snowed;
            for (int i=1;i<=120*5;i++) Stand(winter,80*second+i*second/5,place);
            Check(minute is >8 and <31 && parked.Snowed>minute,$"it gathered {minute} of 31 in a minute, then {parked.Snowed}");
            Stand(map,0,place);
            Check(parked.Snowed==0,"it snowed on another land");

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
        }
    }
}
