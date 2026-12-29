using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Keep this with the visible figure. A fading contact has no ongoing
        // feed, and a new recruit can take the same slot without its old wound.
        internal struct WoundTrace
        {
            public int Key, Tick, NextDrop, Pool, Seen, Bled;
            public float Soaked;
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
                w=new WoundTrace { Active=true, Key=f.Person.Key, Tick=pose.InjuryTick, Seen=pose.InjuryTick, Last=at,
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
                // Under a man who goes down it pools where the wound comes to lie (BodyContact).
                if (!down) effects.Stain(at,along,.14f,.75f);
                return;
            }
            // Hands on the wound stop it.
            if (pose.Health==Condition.Dead || pose.Health==Condition.Unable && pose.Aid==0) w.Bled+=Mathf.Max(0,game.Ticks-w.Seen);
            w.Seen=game.Ticks;
            if (pose.Indoors || pose.Health!=Condition.Injured && !pose.Crawling || game.Ticks<w.NextDrop) return;
            var delta=at-w.Last;
            float distanceSq=delta.sqrMagnitude;
            if (distanceSq<.045f) return;
            w.Last=at;
            w.NextDrop=game.Ticks+8+(w.Key&3);
            // No interpolated trail through a gap in observation.
            if (distanceSq>9 || age>240) return;
            effects.Stain(at,delta.normalized,.092f,.73f);
        }

        // After the pose solver. The hips can come to rest on either side
        // of the logical map point, particularly on a slope or during a drag.
        void BodyContact(Figure f)
        {
            ref var w=ref f.Wound;
            if (!w.Active || f.Hit.Contact<.68f || f.Shouldered || f.Fall.Surface.InCab) return;
            bool pieceDue=w.Loss!=LostLimb.None && !w.Detached;
            if (!pieceDue && w.Bled==0) return;
            var hips=f.Act.At(Takes.Hips);
            if (hips.y-f.Fall.Surface.Floor(hips)>.41f*f.Stature) return;
            var chest=f.Act.At(Takes.Chest);
            var axis=(chest-hips).Ground().normalized;
            if (axis.sqrMagnitude<.5f) axis=(f.Bearing*Vector3.back).Ground().normalized;
            if (pieceDue && f.Fall.DetachedContact(out var piece))
            {
                w.Detached=true;
                effects.Stain(piece.Ground(),axis,.22f,.96f);
            }
            if (w.Bled==0) return;
            var wound=w.Loss switch {
                LostLimb.LeftArm=>f.Act.At(Takes.ForearmL), LostLimb.RightArm=>f.Act.At(Takes.ForearmR),
                LostLimb.LeftLeg=>f.Act.At(Takes.ShinL), LostLimb.RightLeg=>f.Act.At(Takes.ShinR),
                _=>w.Head ? f.Act.At(Takes.Head) : chest
            };
            var at=wound.Ground();
            if (f.Hit.Carried)
            {
                // Dragged, the wound wipes over the ground from the pool it lay in.
                float far=(at-w.Last).magnitude;
                if (far<.24f) return;
                if (far<1.5f && w.Soaked>0) effects.Smear(w.Last,at);
                w.Last=at;
                return;
            }
            w.Last=at;
            // Where no wound shows it is the commonest one, an arm, which lies beside the chest.
            var site=w.Head ? Laws.Wound.Junction : w.Loss is LostLimb.LeftLeg or LostLimb.RightLeg ? Laws.Wound.Leg : Laws.Wound.Arm;
            // A man killed outright has no pulse to drive it any more.
            float most=f.Hit.Dead ? 500 : Laws.Shed(site,Laws.LossTicks(site,Laws.FatalLoss));
            effects.Pool(ref w.Pool,ref w.Soaked,at,axis,site,Mathf.Min(most,Laws.Shed(site,w.Bled)),most);
        }
    }

    public sealed partial class FieldEffects
    {
        // Soaked into sand, half an hour old: a tenth of the sand's own light comes back, mostly red (FORMULAS.md).
        static Color32 Blood(float wet) => new(19,8,5,(byte)(255*wet));
        const int PoolSides=8, PoolCore=6;

        bool Bleeds(Vector2 at) => map.Size.Inside(at,1) && !map.Sheltered(at);

        internal void Stain(Vector2 at,Vector2 axis,float width,float wet)
        {
            if (!Bleeds(at)) return;
            Mark(GroundPoint(map,at),axis.World(0)*1.21f,-Vector2.Perpendicular(axis).World(0),width*.65f,4,Blood(wet),0,true);
        }

        // One pool, which spreads as far as Laws.PoolReach says for what has been lost by now.
        internal void Pool(ref int mark,ref float wide,Vector2 at,Vector2 axis,Laws.Wound site,float lost,float most)
        {
            bool sand=!map.Bridge(at) && Bare(at)>.5f;
            float reach=Laws.PoolReach(site,lost,sand);
            if (reach<Mathf.Max(.04f,1.04f*wide)) return;
            if (wide==0)
            {
                if (!Bleeds(at)) return;
                // Laid out at its last size, so that whatever digs here later finds all of it.
                wide=Laws.PoolReach(site,most,sand);
                mark=pocks.Written;
                var centre=GroundPoint(map,at);
                Vector3 along=axis.World(0), side=-Vector2.Perpendicular(axis).World(0);
                Mark(centre,along*1.15f,side*.87f,wide*1.2f,PoolSides,Blood(.85f),0,true);
                Mark(centre,along,side,wide*.84f,PoolCore,Blood(1),0,true);
            }
            Spread(mark,PoolSides+PoolCore,reach/wide);
            wide=reach;
        }

        // Move the rim of ground marks that still have their place in the ring.
        void Spread(int mark,int quads,float share)
        {
            if (pocks.Written-mark>PockCount) return;
            for (int q=mark;q<mark+quads;q++)
            {
                int n=q%PockCount*4;
                var centre=scarAt[n].Ground();
                for (int k=n+2;k<n+4;k++) scarAt[k]=GroundPoint(map,centre+(scarAt[k].Ground()-centre)*share);
                ScarRange(scarTints,n,4);
            }
        }

        // What a dragged wound wipes over the ground between two points: broken, now wider and now nearly dry.
        internal void Smear(Vector2 from,Vector2 to)
        {
            var way=to-from;
            var side=Vector2.Perpendicular(way.normalized);
            var middle=(from+to)*.5f+side*(.12f*(Noise()-.5f));
            if (!Bleeds(middle)) return;
            Mark(GroundPoint(map,middle),(way*(.54f+.5f*Noise())).World(0),-side.World(0)*(.05f+.06f*Noise()),1,5,Blood(.35f+.35f*Noise()),0,true);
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
