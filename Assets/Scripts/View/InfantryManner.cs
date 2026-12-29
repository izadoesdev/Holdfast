using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The field clock also freezes this response on pause. A brief tuck
        // of the head leads the slower return of the shoulders and hips.
        internal static float Flinch(in Motion pose,Individual person)
        {
            if (pose.FlinchAge<=0 || pose.FlinchAge>1.08f || pose.Diving || pose.Throwing || pose.Pose==Duty.Working) return 0;
            float t=pose.FlinchAge-.08f-.055f*person.Curiosity;
            return Stroke(t,0,.135f,.25f-.05f*person.Drive,.81f-.13f*person.Drive);
        }

        // A walker keeps travelling forward. Look over one shoulder, pause
        // there and release the head before the shoulders unwind. On arrival
        // the pivoting feet take over and the eyes move across a smaller arc.
        internal static void Watch(in Motion pose,Individual person,float turn,ref Vector3 torso,ref Vector3 head)
        {
            float weight=1-Mathf.InverseLerp(10,33,Mathf.Abs(turn));
            if (weight==0) return;
            float cycle=pose.WatchSeconds/(4.35f+.62f*person.Curiosity);
            float t=Mathf.Repeat(cycle,1);
            float side=(person.Key&1)==0 ? -1 : 1;
            if (pose.Pose==Duty.Moving)
            {
                if (Mathf.Repeat(cycle,2)>=1) side=-side;
                weight*=1-.38f*Mathf.InverseLerp(3.2f,5.7f,pose.Speed);
                float glance=Stroke(t,.09f,.18f,.38f,.49f)*weight;
                float follow=Stroke(t,.124f,.255f,.395f,.53f)*weight;
                torso.y=Mathf.Lerp(torso.y,side*42,follow);
                torso.x+=6*follow;
                head.y=Mathf.Lerp(head.y,side*65,glance);
                head.x+=7*glance;
            }
            else
            {
                float sweep=Stroke(t,.09f,.22f,.54f,.69f);
                head.y+=side*(6+24*sweep)*weight;
                torso.y+=side*(3+8*Stroke(t,.15f,.3f,.59f,.76f))*weight;
            }
        }
    }
}
