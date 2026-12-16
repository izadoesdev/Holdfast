using UnityEngine;

namespace Siltline
{
    public sealed partial class Trenchworks
    {
        Transform derrick, lighter, hoist, sling;
        const float Pulley=7.8f, Rigging=1.62f, Freeboard=.68f, Bob=.038f;
        static readonly Vector3 berth=Vale.Quay.World(0)-Vector3.right*Vale.CraneReach;
        static readonly Color32 pine=new(117,69,33,255), oxide=new(75,24,13,255);

        static Vector3 Cleat(int side) => new(1.12f,.8f,side*3.47f);

        // All points in each batch are relative to its pivot. The changing
        // cable length is a transform, never a mesh rebuild.
        void Spar(Vector3 a,Vector3 b,float radius,Color32 color)
        {
            Vector3 axis=(b-a)*.5f;
            var normal=Vector3.Cross(axis,Mathf.Abs(axis.normalized.y)>.95f?Vector3.right:Vector3.up).normalized;
            Block(origin+(a+b)*.5f,axis,normal*radius,Vector3.Cross(axis,normal).normalized*radius,color,2);
        }

        void Freight(float x,float y,float z,float width)
        {
            Box(x,y+.47f,z,width,.94f,1,wood,0);
            for (int i=0;i<6;i++)
                Box(x,y+.08f+i*.157f,z,width+.02f,.14f,1.012f,i%3==0?pine:ivory,0);
            for (int s=-1;s<=1;s+=2)
            {
                Box(x+s*width*.35f,y+.48f,z,.067f,.971f,1.047f,steel);
                Box(x,y+.54f,z+s*.516f,width*.33f,.245f,.025f,frost);
                for (int i=-1;i<=1;i++)
                    Box(x+i*.073f,y+.54f,z+s*.535f,.035f,.15f,.017f,steel);
            }
        }

        void BuildHarbor()
        {
            origin=Vale.Quay.World(Vale.WharfDeck);
            for (int i=0;i<48;i++)
            {
                Box(0,-.09f,i*.25f-5.875f,5,.18f,.241f,i%5==0?pine:wood,0);
                if (i%2==0)
                    for (int s=-1;s<=1;s+=2) Box(s*2.09f,.009f,i*.25f-5.875f,.05f,.023f,.05f,black);
            }
            for (int i=0;i<10;i++) Box(-2.37f,-1.23f+i*.22f,-1.39f,.09f,.049f,.55f,steel);
            for (int side=-1;side<=1;side+=2)
                Box(-2.37f,-.34f,-1.39f+side*.28f,.084f,2.27f,.077f,gold);
            // Flood gauges and edge stripes beside the mooring cleats.
            for (int i=0;i<9;i++)
            {
                Box(-2.42f,.015f,1.22f+i*.43f,.12f,.029f,.32f,gold);
                Box(-2.32f,-1.44f+.19f*i,-5.64f,.23f,.19f,.08f,i%2==0?red:ivory);
            }
            for (int side=-1;side<=1;side+=2)
            {
                Box(side*2.27f,-.35f,0,.33f,.45f,12,wood,0);
                const float pitch=2.72f, postX=2.3f;
                for (int i=-2;i<=2;i++)
                {
                    float at=i*pitch;
                    Drum(new Vector3(side*postX,-1.55f,at),Vector3.up,.174f,3.72f,wood,8);
                    Drum(new Vector3(side*postX,.25f,at),Vector3.up,.19f,.14f,steel,8);
                    Drum(new Vector3(side*postX,.35f,at),Vector3.up,.182f,.065f,frost,8,3);
                }
                // The line stays inside the tall cleat throughout the lighter's bob.
                var post=new Vector3(-postX,.2f,side*2*pitch);
                Spar(post,berth-origin+Cleat(side),.035f,ivory);
                for (int i=0;i<3;i++)
                    Drum(post+Vector3.up*(-.14f+i*.051f),Vector3.up,.206f,.047f,ivory);
            }
            Freight(.8f,0,-4.9f,2.1f);
            Freight(.8f,0,-3.75f,2.1f);
            Freight(1.35f,.99f,-4.43f,1);
            for (int i=0;i<3;i++)
            {
                var basePoint=new Vector3(-1.4f,.46f,-4.77f+i*.82f);
                Drum(basePoint,Vector3.up,.37f,.92f,teal);
                for (int k=-1;k<=1;k++) Drum(basePoint+Vector3.up*(k*.37f),Vector3.up,.384f,.049f,steel);
            }
            // Pedestal and alternating warning bands around the turntable.
            Drum(Vector3.up*.22f,Vector3.up,1.21f,.46f,steel,16);
            for (int i=0;i<4;i++)
                Drum(Vector3.up*(.64f+i*.39f),Vector3.up,.77f,.39f,i%2==0?black:gold,16);
            Drum(Vector3.up*2.11f,Vector3.up,1.05f,.21f,steel,16);
            Warehouse();
            FinishSection("North quay · bonded warehouse");

            origin=Vector3.zero;
            Box(0,.09f,0,2.53f,.91f,8.2f,oxide);
            Box(0,.527f,0,2.62f,.265f,8.24f,teal);
            Box(0,Freeboard-.05f,0,2.41f,.1f,8,wood,0);
            for (int i=-10;i<=10;i++) Box(0,Freeboard-.008f,i*.38f,2.36f,.022f,.35f,i%3==0?wood:pine,0);
            for (int s=-1;s<=1;s+=2)
            {
                Box(s*1.27f,.72f,0,.105f,.16f,8.2f,steel);
                var cleat=Cleat(s);
                Box(cleat.x,cleat.y,cleat.z,.13f,.26f,.4f,black);
                for (int i=-2;i<=2;i++)
                    Drum(new Vector3(s*1.32f,.48f,i*1.63f),Vector3.right,.235f,.15f,black);
            }
            Freight(0,Freeboard,-2.05f,1.82f);
            Freight(0,Freeboard,1.96f,1.82f);
            Box(0,1.31f,3.31f,2.14f,1.37f,1.22f,ivory);
            Box(0,1.64f,3.31f,2.16f,.46f,1.25f,glass);
            for (int i=-1;i<=1;i++) Box(i*.68f,1.64f,3.31f,.054f,.49f,1.28f,teal);
            for (int side=-1;side<=1;side+=2)
            {
                Box(side*1.13f,1,0,.052f,.063f,5.21f,ivory);
                for (int i=-3;i<=3;i++) Box(side*1.13f,.85f,i*.84f,.045f,.35f,.045f,steel);
            }
            Box(0,2.02f,3.31f,2.34f,.105f,1.4f,red);
            Box(0,2.1f,3.31f,2.3f,.08f,1.35f,frost,3);
            lighter=FinishSection("Timber lighter");

            // The jib points down local -X. Both ropes pass over the head
            // sheave, so the hook stays vertical while the carriage slews.
            Box(0,2.41f,0,2.83f,.42f,1.98f,gold);
            Box(1.04f,3.02f,0,1.17f,.96f,1.76f,steel);
            Box(-.42f,3.48f,.53f,1.48f,1.81f,1.04f,gold);
            Box(-.42f,3.79f,.53f,1.53f,.91f,1.08f,glass);
            Box(-.42f,4.43f,.53f,1.69f,.14f,1.24f,frost,3);
            Box(-.44f,3.8f,.53f,.058f,.92f,1.1f,steel);
            for (int s=-1;s<=1;s+=2)
            {
                // Both feet land on the exposed side of the turntable beside the cab.
                Vector3 a=new(-1.26f,2.55f,s*.32f-.58f), b=new(-Vale.CraneReach,Pulley,s*.23f);
                Vector3 rib=new(.48f,.32f,0);
                Spar(a,a+rib,.08f,gold);
                Spar(a,b,.08f,gold);
                Spar(a+rib,b+rib,.072f,gold);
                for (int i=0;i<10;i++)
                    Spar(Vector3.Lerp(a,b,i*.1f)+(i%2)*rib,Vector3.Lerp(a,b,(i+1)*.1f)+(1-i%2)*rib,.043f,oxide);
                var crown=new Vector3(.72f,6.34f,s*.33f);
                Spar(crown,new Vector3(1.41f,3.39f,s*.48f),.076f,gold);
                Spar(crown,new Vector3(.38f,3.1f,s*.48f),.058f,steel);
                Spar(crown,b+rib,.029f,black);
            }
            Drum(new Vector3(-Vale.CraneReach,Pulley,0),Vector3.forward,.28f,.61f,steel);
            derrick=FinishSection("Quay derrick");
            derrick.localPosition=Vale.Quay.World(Vale.WharfDeck);
            for (int s=-1;s<=1;s+=2) Box(0,-.5f,s*.09f,.034f,1,.034f,black);
            hoist=FinishSection("Quay cable");
            Freight(0,0,0,1.86f);
            for (int s=-1;s<=1;s+=2)
                Spar(new Vector3(s*.66f,.96f,0),Vector3.up*Rigging,.028f,black);
            Drum(Vector3.up*Rigging,Vector3.forward,.148f,.28f,gold);
            sling=FinishSection("Quay cargo");
            HarborTime(0);
        }

        void Warehouse()
        {
            origin=Vale.BondStore.World(Vale.WharfDeck);
            Box(0,1.79f,0,4.78f,3.87f,7.56f,oxide,0);
            for (int i=-4;i<=4;i++)
            {
                Box(0,1.88f,.91f*i,4.89f,3.79f,.088f,wood,0);
                Box(0,3,.91f*i,4.928f,.73f,.69f,i%3==1?glass:gold);
                Box(0,3,.91f*i,4.96f,.78f,.045f,steel);
            }
            for (int side=-1;side<=1;side+=2)
            {
                var slope=new Vector3(side*1.34f,-.65f,0);
                var normal=new Vector3(side*.49f,1,0).normalized;
                var middle=origin+new Vector3(side*1.34f,4.31f,0);
                Block(middle,slope,normal*.1f,Vector3.forward*4.03f,steel,2);
                Block(middle+normal*.148f,slope,normal*.059f,Vector3.forward*4.06f,frost,3);
                for (int row=0;row<13;row++)
                    Box(0,3.72f+row*.1f,side*3.75f,4.81f-row*.39f,.12f,.14f,oxide,0);
                Box(0,1.4f,side*3.815f,3,2.82f,.11f,teal,0);
                Box(0,1.4f,side*3.89f,.08f,2.82f,.064f,steel);
                for (int i=-1;i<=1;i+=2)
                    Spar(new Vector3(i*1.44f,.1f,side*3.9f),new Vector3(0,2.74f,side*3.9f),.058f,ivory);
                Box(0,3.19f,side*3.85f,3.23f,.18f,.32f,steel);
            }
            Box(0,5,0,.18f,.17f,8.21f,steel);
            Box(.88f,4.89f,2.24f,.46f,1.48f,.53f,wood);
            Box(.88f,5.67f,2.24f,.56f,.12f,.63f,black);
            for (int i=-3;i<=3;i++)
            {
                Box(0,1.35f,i*.92f,4.96f,.12f,.83f,wood);
                Box(0,3,i*.91f,4.96f,.059f,.72f,black);
            }
            for (int i=-5;i<=5;i++)
            {
                Spar(new Vector3(0,5.17f,i*.69f),new Vector3(-2.72f,3.86f,i*.69f),.026f,steel);
                Spar(new Vector3(0,5.17f,i*.69f),new Vector3(2.72f,3.86f,i*.69f),.026f,steel);
            }
            for (int side=-1;side<=1;side+=2)
            {
                Box(side*2.67f,3.72f,0,.12f,.14f,8.1f,steel);
                Drum(new Vector3(side*2.51f,1.82f,-3.55f),Vector3.up,.071f,3.74f,steel,8);
                Box(0,2.91f,side*3.98f,5.1f,.16f,.13f,black);
                Box(-1.91f,2.32f,side*3.89f,.36f,.64f,.15f,steel);
                Box(-1.91f,2.32f,side*3.98f,.22f,.43f,.09f,gold);
            }
            Box(-2.48f,1.94f,0,.12f,1.04f,3.16f,teal);
            // Painted dock number 02, facing the river.
            for (int i=-1;i<=1;i++)
            {
                Box(-2.56f,1.94f+.35f*i,-.43f,.05f,.093f,.49f,ivory);
                if (i==0) continue;
                Box(-2.56f,1.94f+.35f*i,.43f,.05f,.093f,.49f,ivory);
                Box(-2.56f,1.94f,.43f+i*.21f,.05f,.71f,.085f,ivory);
                Box(-2.56f,1.94f+i*.17f,-.43f-i*.21f,.05f,.36f,.085f,ivory);
            }
        }

        internal void HarborTime(float time)
        {
            float bob=Bob*Mathf.Sin(time*1.84f);
            lighter.localPosition=berth+Vector3.up*bob;
            float t=Mathf.PingPong(time,12);
            float turn=Mathf.SmoothStep(0,1,Mathf.InverseLerp(3,9,t));
            float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.7f,3.5f,Mathf.Min(t,12-t)));
            // Pay out to the lowest waterline. Only a load resting on the deck follows its motion.
            float floor=Mathf.Lerp(Freeboard-Bob,Vale.WharfDeck,turn);
            float height=Mathf.Max(Freeboard+bob,Mathf.Lerp(floor,3.94f,lift));
            var rotation=Quaternion.Euler(0,90*turn,0);
            derrick.localRotation=rotation;
            var offset=rotation*Vector3.left*Vale.CraneReach;
            sling.SetLocalPositionAndRotation(Vale.Quay.World(height)+offset,rotation);
            hoist.SetLocalPositionAndRotation(Vale.Quay.World(Vale.WharfDeck+Pulley)+offset,rotation);
            hoist.localScale=new Vector3(1,Vale.WharfDeck+Pulley-height-Rigging,1);
        }
    }
}
