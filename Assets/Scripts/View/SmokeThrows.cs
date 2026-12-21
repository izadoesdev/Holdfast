using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal Vector3? SmokeHand(int key)
        {
            foreach (var f in gesturing)
            {
                if (f.Person.Key!=key || !f.Shown || f.ClipName!="Throw" || HeldContact(f)) continue;
                var wrist=f.Upper.Bones[11];
                return wrist.position+wrist.up*(.072f*f.Stature);
            }
            return null;
        }
    }

    public sealed partial class FieldEffects
    {
        // Leave the posed palm, then converge on the simulated arc before its apex.
        internal static Vector3 SmokePoint(in Grenade round,float tick,Vector3? hand)
        {
            GrenadePoint(round,tick,out var point);
            return hand is Vector3 palm ?
                point+(palm-round.From)*Mathf.SmoothStep(1,0,(tick-round.Release)/3) : point;
        }

        void DrawSmokeThrows(Camera camera,Skirmish game,float tick,Vector3 right,Vector3 up,float pixel,FieldView field)
        {
            float size=Mathf.Clamp(pixel*32,1,6);
            float marker=Mathf.InverseLerp(.018f,.06f,pixel);
            foreach (var (_,round) in game.SmokeThrows)
            {
                bool tracked=field.RevealEnemies || !field.AirFeed && round.Side==game.Viewer;
                var hand=tracked && tick<round.Release+5 ? field.SmokeHand(round.ThrowerKey) : null;
                if (game.Ticks<round.Release && !hand.HasValue) continue;
                var point=SmokePoint(round,tick,hand);
                if (!InView(camera,point) || !tracked && !field.ShowsBlast(point)) continue;

                // A white band distinguishes smoke from the gold frag marker at command zoom.
                var (u,v)=GrenadeAxes(tick-round.Tick,right,up,.048f*size,.095f*size);
                var band=new Color(.91f,.96f,1);
                if (tracked && tick>round.Release && tick<round.Tick+Grenade.Flight)
                {
                    var tail=SmokePoint(round,tick-Mathf.Min(1.45f,.42f*size),hand);
                    var glint=band;
                    glint.a=.56f;
                    Streak(tail,point,smokeForward,.017f*size,Color.clear,glint);
                }
                Quad(point-u-v,point+u-v,point+u+v,point-u+v,new Color(.04f,.05f,.04f),new Color(.24f,.28f,.22f));
                v*=Mathf.Lerp(.21f,.42f,marker);
                var shade=Color.Lerp(new Color(.35f,.39f,.39f),band,marker);
                Quad(point-u-v,point+u-v,point+u+v,point-u+v,shade,band);

                // The first jet bends into the wind as the canister settles.
                float age=(tick-round.Tick-Grenade.Flight)*Skirmish.Step;
                if (age<=0) continue;
                float jet=1-Mathf.SmoothStep(0,1,age/(Skirmish.Step*(Grenade.Fuse-Grenade.Flight)));
                var rise=(Vector3.up+Wind*(.7f*age))*age;
                Vapour(point,right*.04f,point+rise,right*(.04f+age*.37f),
                    new Color(.7f,.71f,.68f,.8f*jet),new Color(.76f,.76f,.74f,0),
                    phase:-FlashDepth(right*.04f,rise,minRadius)*.35f);
            }
        }
    }
}
