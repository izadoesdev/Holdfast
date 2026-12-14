using UnityEngine;

namespace Siltline
{
    public sealed partial class Trenchworks
    {
        const float RopeHeight=10.6f, SupportHeight=12.8f, TrackOffset=2.04f;
        Vector3 valley, saddle, summit;
        Transform uphill, downhill;

        // Both cars and the drawn ropes use the same two sagging spans.
        Vector3 CablePoint(float x,int side)
        {
            var a=x<saddle.x?valley:saddle;
            var b=x<saddle.x?saddle:summit;
            float t=Mathf.InverseLerp(a.x,b.x,x);
            var p=Vector3.Lerp(a,b,t);
            p.y-=3.32f*t*(1-t);
            p.z+=side*TrackOffset;
            return p;
        }

        void BuildLift()
        {
            valley=Vale.LowerLift.World(field.Natural(Vale.LowerLift)+RopeHeight);
            summit=Vale.UpperLift.World(field.Natural(Vale.UpperLift)+RopeHeight);
            saddle=Vale.LiftTower.World(field.Natural(Vale.LiftTower)+SupportHeight);
            Terminal(valley,1,teal);
            Terminal(summit,-1,oxide);
            origin=saddle;
            Box(0,-SupportHeight,0,2,1.5f,2,steel);
            Box(0,.12f,0,1.29f,1.47f,1.29f,teal);
            Box(0,.93f,0,.52f,.32f,5.56f,steel);
            for (int s=-1;s<=1;s+=2)
            {
                for (int d=-1;d<=1;d+=2)
                    Box(.58f*s,-6.46f,d*.58f,.15f,12.32f,.15f,steel);
                for (int j=0;j<8;j++)
                {
                    float h=-12.19f+j*1.46f;
                    float w=j%2==0?.58f:-.58f;
                    Spar(new Vector3(w,h,s*.58f),new Vector3(-w,h+1.46f,s*.58f),.051f,teal);
                    Spar(new Vector3(s*.58f,h,w),new Vector3(s*.58f,h+1.46f,-w),.051f,teal);
                }
                Box(0,.68f,s*TrackOffset,2.35f,.22f,1.03f,gold);
                for (int k=-1;k<=1;k++)
                    Drum(new Vector3(k*.62f,.365f,s*TrackOffset),Vector3.forward,.245f,.26f,black);
            }
            for (int k=0;k<32;k++) Box(0,-12+k*.36f,-.68f,.91f,.05f,.07f,ivory);
            origin=Vector3.zero;
            for (int side=-1;side<=1;side+=2)
            for (float x=valley.x;x<summit.x;x++)
                Spar(CablePoint(x,side),CablePoint(x+1,side),.032f,black);
            FinishSection("East ridge · lift cables");
            uphill=Cabin("Ridge car 1",red,1);
            downhill=Cabin("Ridge car 2",gold,2);
            LiftTime(0);
        }

        void Terminal(Vector3 anchor,int direction,Color32 paint)
        {
            origin=anchor;
            // Timber loading floor and glazed ticket office beneath the bays.
            Box(0,-7.41f,0,6.74f,6.53f,7.85f,paint,0);
            Box(0,-4.08f,0,7,.22f,8,wood,0);
            Box(0,-9.98f,0,6.94f,1.42f,7.98f,steel);
            Box(-direction*2.74f,-2.06f,0,1.25f,3.89f,7.81f,paint,0);
            for (int side=-1;side<=1;side+=2)
            {
                for (int i=-3;i<=3;i++)
                {
                    Box(i,-6.62f,side*3.94f,.84f,1.83f,.12f,i%3==0?gold:glass);
                    Box(i,-6.66f,side*4.02f,.88f,.064f,.047f,ivory);
                    Box(i,-8.5f,side*3.96f,.78f,1.35f,.08f,wood,0);
                }
                for (int i=-1;i<=1;i++) Box(i*3.28f,-1.59f,side*3.83f,.2f,4.85f,.22f,wood,0);
                for (int j=0;j<2;j++) Box(0,-3.61f+j*.54f,side*3.83f,6.92f,.09f,.11f,ivory);
                Box(0,.7f,side*3.93f,7.4f,.37f,.23f,paint);
                Box(0,-4.3f,side*3.91f,7.27f,.23f,.36f,ivory);
                Box(side*3.4f,-9.21f,0,.12f,2.86f,2.43f,wood);
                Box(side*3.51f,-7.66f,0,.89f,.15f,3.01f,frost);
                var slope=new Vector3(0,-.75f,side*2.24f);
                var normal=new Vector3(0,1,side*.335f).normalized;
                var centre=origin+new Vector3(0,1.61f,side*2.24f);
                Block(centre,Vector3.right*3.94f,slope,normal*.16f,steel,2);
                Block(centre+normal*.21f,Vector3.right*3.99f,slope,normal*.101f,frost,3);
                Drum(new Vector3(0,.42f,side*TrackOffset),Vector3.forward,.32f,.25f,steel);
                Box(0,.83f,side*TrackOffset,.31f,.43f,.21f,black);
            }
            Box(0,2.59f,0,8,.17f,.19f,paint);
            Box(-1.42f,2.27f,2.94f,.57f,2.4f,.56f,wood);
            Box(-1.42f,3.51f,2.94f,.71f,.18f,.67f,steel);
            FinishSection(direction>0?"East ridge · valley stop":"East ridge · summit stop");
        }

        Transform Cabin(string name,Color32 paint,int number)
        {
            origin=Vector3.zero;
            Box(0,-.02f,0,.92f,.19f,.22f,steel);
            for (int side=-1;side<=1;side+=2)
                Spar(new Vector3(side*.34f,-.09f,0),new Vector3(0,-1.29f,0),.055f,black);
            Box(0,-1.34f,0,2.89f,.17f,1.97f,frost);
            Box(0,-1.49f,0,2.84f,.18f,1.92f,paint);
            Box(0,-2.15f,0,2.68f,1.19f,1.79f,glass);
            Box(0,-3.14f,0,2.74f,.85f,1.83f,paint);
            Box(0,-2.73f,0,2.8f,.1f,1.87f,ivory);
            Box(0,-3.61f,0,2.66f,.15f,1.77f,black);
            for (int i=-2;i<=2;i++) Box(i*.66f,-2.12f,0,.068f,1.18f,1.83f,paint);
            for (int i=0;i<number;i++) Box(.14f*i,-3.15f,0,.081f,.4f,1.86f,ivory);
            return FinishSection(name);
        }

        internal void LiftTime(float time)
        {
            // Counterbalanced pair. Dwell at each platform before reversing.
            float t=Mathf.SmoothStep(0,1,Mathf.InverseLerp(2,22,Mathf.PingPong(time,24)));
            uphill.localPosition=CablePoint(Mathf.Lerp(valley.x,summit.x,t),-1);
            downhill.localPosition=CablePoint(Mathf.Lerp(summit.x,valley.x,t),1);
        }
    }
}
