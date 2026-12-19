using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Keep this with the visible figure. A fading contact has no ongoing
        // feed, and a new recruit can take the same slot without its old wound.
        struct WoundTrace
        {
            public int Key, Tick, NextDrop, Soaked;
            public bool Active, Detached, Head;
            public Vector2 Last;
            public LostLimb Loss;
        }

        void ObserveWound(Figure f,in Motion pose,bool draw)
        {
            ref var w=ref f.Wound;
            if (pose.InjuryTick<0 || pose.Health is Condition.Fit or Condition.Exhausted)
            {
                if (w.Active) w=default;
                return;
            }
            var at=pose.Position;
            int age=game.Ticks-pose.InjuryTick;
            if (!w.Active || w.Key!=f.Person.Key || w.Tick!=pose.InjuryTick)
            {
                // Untimed casualties and a quiet bleed-out have no second hit.
                bool hit=pose.ImpactDirection.sqrMagnitude>.01f || pose.LimbLoss!=LostLimb.None;
                if (!hit && w.Active && w.Key==f.Person.Key && pose.Dead)
                {
                    w.Tick=pose.InjuryTick;
                    return;
                }
                w=new WoundTrace { Active=true, Key=f.Person.Key, Tick=pose.InjuryTick, Last=at,
                    Head=pose.HeadImpact, Loss=pose.LimbLoss, NextDrop=pose.InjuryTick+6 };
                if (!hit || pose.Indoors || pose.InjuryIndoors || age<0 || age>5) return;
                var along=pose.ImpactDirection==Vector2.zero ? pose.Facing : pose.ImpactDirection;
                bool down=pose.Health is Condition.Dead or Condition.Unable;
                if (draw && f.Placed && f.Missing==0)
                {
                    float height=pose.Stance==Stance.Prone || pose.Diving ? .29f :
                        pose.Stance==Stance.Crouch ? .88f : 1.25f;
                    if (w.Head) height+=.31f;
                    if (w.Loss is LostLimb.LeftLeg or LostLimb.RightLeg) height*=.43f;
                    effects.Spray(at.World(game.Map.Elevation(at)+height*f.Stature),along,w.Tick,down,w.Loss!=LostLimb.None);
                }
                effects.Stain(at,along,down ? .25f : .14f,.75f);
                return;
            }
            if (pose.Indoors || pose.Shouldered || pose.Dead || game.Ticks<w.NextDrop ||
                pose.Health!=Condition.Injured && !pose.BeingDragged) return;
            var delta=at-w.Last;
            float distanceSq=delta.sqrMagnitude;
            if (distanceSq<.045f) return;
            w.Last=at;
            w.NextDrop=game.Ticks+(pose.BeingDragged ? 3 : 8+(w.Key&3));
            // No interpolated trail through a gap in observation.
            if (distanceSq>9 || age>240 && !pose.BeingDragged) return;
            effects.Stain(at,delta.normalized,pose.BeingDragged ? .21f : .092f,.73f);
        }

        void DragSnow(Figure f,Vector3 forearm,Vector3 chest)
        {
            var axis=(forearm-chest).Ground().normalized;
            land.Snow.Stamp(SnowMark.Body,forearm.Ground(),axis,.16f,.32f,.54f);
            if (chest.y-f.Fall.Surface.Floor(chest)<.37f*f.Stature)
                land.Snow.Stamp(SnowMark.Body,chest.Ground(),axis,.48f,.74f,.68f);
        }

        // After the pose solver. The hips can come to rest on either side
        // of the logical map point, particularly on a slope or during a drag.
        void BodyContact(Figure f)
        {
            ref var w=ref f.Wound;
            if (!w.Active || f.Hit.Contact<.68f || f.Shouldered) return;
            bool pieceDue=w.Loss!=LostLimb.None && !w.Detached;
            if (!pieceDue && (w.Soaked>=5 || f.Hit.Carried)) return;
            int soak=1+Mathf.Min(4,Mathf.FloorToInt(Mathf.Max(0,f.Hit.Age-.38f)*2));
            bool poolDue=!f.Hit.Carried && w.Soaked<soak;
            if (!pieceDue && !poolDue) return;
            var bones=f.Upper.Bones;
            var hips=bones[0].parent.position;
            if (hips.y-f.Fall.Surface.Floor(hips)>.41f*f.Stature) return;
            var chest=bones[1].position;
            var axis=(chest-hips).Ground().normalized;
            if (axis.sqrMagnitude<.5f) axis=(f.Bearing*Vector3.back).Ground().normalized;
            if (pieceDue && f.Fall.DetachedContact(out var piece))
            {
                w.Detached=true;
                effects.Stain(piece.Ground(),axis,.36f,.96f);
            }
            if (!poolDue) return;
            w.Soaked=soak;
            var wound=w.Loss switch {
                LostLimb.LeftArm=>bones[6].position, LostLimb.RightArm=>bones[10].position,
                LostLimb.LeftLeg=>f.Left.knee.position, LostLimb.RightLeg=>f.Right.knee.position,
                _=>w.Head ? bones[3].position : chest
            };
            float size=(w.Loss!=LostLimb.None ? 1.09f : f.Hit.Dead ? .86f : .61f)*f.Stature;
            var origin=wound.Ground();
            effects.Stain(origin,axis,size*(.35f+.093f*soak),.96f);
            if (soak==1) return;
            // Pressure spreads the pool to one side and downhill.
            var slope=f.Fall.Surface.Normal(wound,.23f).Ground();
            var drift=Vector2.Perpendicular(axis)*(.22f*(f.Phase-.5f))+slope*.84f;
            effects.Stain(origin+size*(axis*(.074f*soak)+drift),axis,size*(.12f+.066f*soak),.76f);
        }
    }

    public sealed partial class FieldEffects
    {
        internal void Powder(Vector3 at,Vector3 direction,float tick,float force)
        {
            if (Particles<=0 || force<=0) return;
            bool heavy=force>.75f;
            for (int i=0;i<(heavy ? 6 : 1);i++)
            {
                var away=heavy ? Spread() : direction;
                Cloud(at+Vector3.up*.04f+away*(heavy ? .29f : .02f),away*(.68f+force)+Vector3.up*(.21f+force*.35f),
                    tick,.42f+force*.31f,.046f+force*.07f,.36f+force*.29f,2.6f,new Color(.87f,.93f,1,force*.72f));
                Clod(at+Vector3.up*.03f,away*(.49f+force)+Vector3.up*(.52f+force)+Scatter()*.21f,tick,at.y,
                    .015f+.017f*force,new Color(.84f,.91f,.98f,.82f),.12f);
            }
        }

        internal void Stain(Vector2 at,Vector2 axis,float width,float wet)
        {
            if (!map.Size.Inside(at,1) || map.Sheltered(at)) return;
            var p=at.World(map.Elevation(at)+.026f);
            var forward=axis.World(0);
            var side=Vector3.Cross(Vector3.up,forward);
            int sides=width>.22f ? 8 : 4;
            Mark(p,forward*1.21f,side,width*.65f,sides,new Color32(79,2,3,(byte)(246*wet)),0,true);
            if (sides==8)
                Mark(p,forward,side,width*.45f,6,new Color32(24,0,1,214),0,true);
        }

        internal void Spray(Vector3 at,Vector2 axis,float born,bool down,bool trauma)
        {
            var forward=axis.World(0);
            float force=trauma ? 1.55f : down ? 1.17f : .85f;
            var blood=new Color(.36f,.004f,.007f,.92f);
            Cloud(at,forward*force+Vector3.up*.23f,born,.29f,.085f*force,force,4.2f,new Color(.23f,.002f,.003f,.67f));
            for (int i=0;i<(trauma ? 22 : down ? 14 : 7);i++)
            {
                var velocity=(forward*(.61f+Noise()*2.2f)+Scatter()*1.16f+Vector3.up*.68f)*force;
                float width=(.006f+.018f*Noise())*force;
                ref var drop=ref Add(Kind.Drop,at,velocity,born,1.8f,width,blood);
                if (drop.Life<=0) continue;
                drop.Fall=9.8f;
                drop.Bounce=new Debris(map,impactSurface,at,velocity,drop.Fall,.006f,drop.Life,0);
                drop.Land=drop.Bounce.Hit;
            }
        }
    }
}
