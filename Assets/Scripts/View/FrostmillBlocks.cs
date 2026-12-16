using UnityEngine;
using Fixture=Siltline.Vale.Fixture;

namespace Siltline
{
    public sealed partial class Trenchworks
    {
        void BuildBlocks()
        {
            foreach (bool yard in new[]{true,false})
            {
                foreach (var lot in Vale.Parcels)
                {
                    if ((lot.at.x<130)!=yard) continue;
                    origin=lot.at.World(field.Natural(lot.at));
                    switch (lot.type)
                    {
                        case Fixture.Logs: LogDeck(); break;
                        case Fixture.Boards: Lumber(); break;
                        case Fixture.Transformer: Transformer(); break;
                        case Fixture.Lorry: Parked(lot.type,gold); break;
                        case Fixture.Saloon: Parked(lot.type,red); break;
                        case Fixture.Estate: Parked(lot.type,lot.at.x<160?teal:ivory); break;
                        case Fixture.Stall: Market(lot.at.x<160?red:teal); break;
                    }
                }
                if (yard) Feeders();
                else Verges();
                FinishSection(yard?"West yard · sawmill":"Station road · clock market");
            }
        }

        void LogDeck()
        {
            for (int row=0;row<4;row++)
            for (int n=0;n<6-row;n++)
            {
                float z=(n-(5-row)*.5f)*.45f;
                float length=5.65f+((n*3+row)%5)*.11f;
                var center=new Vector3(0,.22f+row*.393f,z);
                Drum(center,Vector3.right,.222f,length,(n+row)%2==0?wood:new Color32(31,15,8,255),8);
                // Sapwood shows only at sawn ends.
                for (int side=-1;side<=1;side+=2)
                    Drum(center+Vector3.right*(side*length*.5f),Vector3.right,.183f,.015f,ivory,8);
                if (row==3) Box(0,center.y+.215f,z,length,.07f,.36f,frost,3);
            }
            for (int side=-1;side<=1;side+=2)
            for (int end=-1;end<=1;end+=2)
                Box(end*2,.55f,side*1.37f,.12f,1.25f,.12f,steel);
        }

        void Lumber()
        {
            for (int i=-1;i<=1;i++) Box(i*2,.08f,0,.32f,.21f,2.13f,wood,0);
            for (int layer=0;layer<8;layer++)
            for (int plank=0;plank<5;plank++)
                Box(0,.28f+layer*.166f,(plank-2)*.406f,5.94f-.05f*((layer+plank)%3),.15f,.39f,
                    (layer+plank)%3==0?ivory:new Color32(122,68,30,255),0);
            Box(0,1.56f,0,6,.1f,2.05f,frost,3);
            for (int i=-1;i<=1;i++) Box(i*2, .88f,0,.085f,1.48f,2.11f,steel);
        }

        void Transformer()
        {
            Box(0,.09f,0,2.7f,.4f,3.2f,steel);
            Box(0,1.13f,0,1.65f,1.66f,2.17f,teal);
            for (int side=-1;side<=1;side+=2)
            for (int i=-5;i<=5;i++) Box(side*.94f,1.15f,i*.19f,.43f,1.38f,.086f,steel);
            Box(0,1.99f,0,2.04f,.13f,2.25f,frost,3);
            Box(0,1.21f,-1.11f,.52f,.45f,.04f,gold);
            for (int i=-1;i<=1;i++)
            {
                Drum(new Vector3(i*.66f,2.38f,0),Vector3.up,.073f,.78f,black,8);
                for (int j=0;j<4;j++)
                    Drum(new Vector3(i*.66f,2.12f+j*.15f,0),Vector3.up,.16f,.08f,ivory,8);
            }
        }

        void Feeders()
        {
            Vector3 previous=default;
            var previousArm=Vector3.right;
            for (int i=0;i<Vale.PowerLine.Length;i++)
            {
                var pole=Vale.PowerLine[i];
                var tangent=Vale.PowerLine[Mathf.Min(i+1,Vale.PowerLine.Length-1)]-Vale.PowerLine[Mathf.Max(i-1,0)];
                var arm=new Vector3(tangent.y,0,-tangent.x).normalized;
                origin=pole.World(field.Natural(pole));
                Box(0,3.65f,0,.21f,7.6f,.21f,wood,0);
                Block(origin+Vector3.up*6.98f,arm*1.08f,Vector3.up*.085f,Vector3.Cross(arm,Vector3.up)*.09f,steel,2);
                for (int wire=-1;wire<=1;wire++)
                {
                    var tip=arm*(wire*.88f)+Vector3.up*7.22f;
                    Drum(tip,Vector3.up,.103f,.35f,teal,8);
                    var start=i==0 ? new Vector3(109+wire*.66f,field.Natural(new Vector2(109,151))+2.76f,151)
                        : previous+previousArm*(wire*.88f)+Vector3.up*7.22f;
                    var end=origin+tip;
                    var a=start;
                    var width=Vector3.Cross(end-start,Vector3.up).normalized*.018f;
                    var depth=Vector3.Cross(width,end-start).normalized*.018f;
                    for (int k=1;k<=8;k++)
                    {
                        float t=k/8f;
                        var b=Vector3.Lerp(start,end,t)-Vector3.up*(t*(1-t)*2.34f);
                        Block((a+b)*.5f,(b-a)*.5f,width,depth,black,2);
                        a=b;
                    }
                }
                previous=origin;
                previousArm=arm;
            }
        }

        void Parked(Fixture type,Color32 paint)
        {
            bool truck=type==Fixture.Lorry;
            float length=truck?6:4.27f, width=truck?2.06f:1.76f;
            float axle=truck?.47f:.318f, hood=truck?1.38f:.89f;
            float cab=truck?1.89f:type==Fixture.Saloon?-.1f:-.43f;
            float top=truck?2.52f:type==Fixture.Saloon?1.39f:1.54f;
            float roof=truck?1.88f:type==Fixture.Saloon?2.2f:2.95f;
            Box(0,axle,0,length,.18f,width*.93f,black);
            Box(0,(axle+hood)*.5f,0,length,hood-axle,width,paint);
            Box(cab,(top+hood)*.5f,0,roof,top-hood,width-.16f,glass);
            Box(cab,(top+hood)*.5f,0,.094f,top-hood,width-.14f,paint);
            for (int end=-1;end<=1;end+=2)
            {
                float run=truck?.092f:end==1?.5f:type==Fixture.Saloon?.37f:.125f;
                var upper=origin+new Vector3(cab+end*roof*.5f,top,0);
                var lower=upper+new Vector3(end*run,hood-top,0);
                var half=Vector3.forward*(width*.5f-.079f);
                var axis=(upper-lower)*.5f;
                var normal=new Vector3(axis.y,-axis.x,0).normalized;
                Block((lower+upper)*.5f,axis,normal*.015f,half,glass,2);
                for (int side=-1;side<=1;side+=2)
                {
                    var lip=side*half;
                    Panel(upper+lip,lower+lip,lower+lip-Vector3.right*(end*run),upper+lip-Vector3.up*.01f,
                        glass,new Vector2(0,2),new Vector2(1,2));
                    Block((lower+upper)*.5f+lip,axis,normal*.038f,Vector3.forward*.032f,paint,2);
                }
            }
            Box(cab,top,0,roof+.06f,.11f,width-.1f,paint);
            Box(cab,top+.078f,0,roof,.066f,width-.15f,frost,3);
            Box(length*.5f,hood-.17f,0,.047f,.23f,.84f,black);
            for (int side=-1;side<=1;side+=2)
            {
                Box(side*length*.5f,axle+.09f,0,.12f,.126f,width,steel);
                Box(cab+roof*.39f,hood+.11f,side*width*.54f,.19f,.14f,.21f,steel);
                Box(0,hood-.1f,side*width*.5f,length*.96f,.046f,.028f,ivory);
                Box(cab-.22f,hood-.18f,side*(width*.5f+.015f),.23f,.045f,.045f,steel);
                for (int end=-1;end<=1;end+=2)
                {
                    var hub=new Vector3(end*length*.32f,axle,side*(width*.5f-.07f));
                    Drum(hub,Vector3.forward,axle,.24f,black);
                    Drum(hub+side*Vector3.forward*.124f,Vector3.forward,axle*.56f,.039f,steel);
                    Box(end*length*.5f,hood-.16f,side*width*.36f,.06f,.17f,.29f,end>0?ivory:red);
                }
            }
            if (!truck) return;
            for (int side=-1;side<=1;side+=2)
            {
                for (int i=0;i<3;i++) Box(-1.06f,1.48f+i*.17f,side*.96f,3.84f,.15f,.09f,wood,0);
                for (int i=0;i<4;i++) Box(-2.9f+i*1.18f,1.62f,side*1.02f,.085f,.58f,.065f,steel);
            }
            Box(-1.28f,1.73f,0,2.65f,.7f,1.64f,teal,1);
            for (int i=-1;i<=1;i++) Box(-1.28f+i,1.78f,0,.065f,.66f,1.69f,black);
        }

        void Market(Color32 stripe)
        {
            Box(0,.46f,0,3.25f,.96f,1.42f,wood,0);
            for (int i=-6;i<=6;i++) Box(i*.245f,.46f,-.72f,.225f,.88f,.04f,i%3==0?wood:stripe,0);
            Box(0,.92f,-.76f,3.35f,.092f,.21f,ivory,0);
            Box(0,.56f,-.78f,1.34f,.47f,.068f,black);
            for (int i=0;i<3;i++) Box(-.12f,.71f-.14f*i,-.819f,.88f-.14f*i,.033f,.024f,ivory);
            for (int side=-1;side<=1;side+=2)
            for (int end=-1;end<=1;end+=2) Box(side*1.56f,1.08f,end*.68f,.084f,2.25f,.084f,wood);
            for (int i=0;i<11;i++)
            {
                var color=i%2==0?stripe:ivory;
                Block(origin+new Vector3((i-5)*.31f,2.29f,0),Vector3.right*.155f,
                    new Vector3(0,.049f,-.012f),new Vector3(0,.23f,.92f),color,1);
                Box((i-5)*.31f,1.94f,-.9f,.309f,.26f,.063f,color,1);
            }
            for (int i=-1;i<=1;i++)
            {
                Box(i,1.01f,0,.89f,.19f,1,ivory,0);
                for (int row=-1;row<=1;row++)
                    Box(i+row*.24f,1.14f,0,.21f,.15f,.85f,i==0?gold:stripe);
            }
        }

        void Verges()
        {
            // Drainage grates lie flush with the ploughed side of the curb.
            // Broken banks leave clear gaps for the door paths.
            foreach (int road in new[]{148,162})
            for (int side=-1;side<=1;side+=2)
            for (int a=141;a<183;a+=3)
            {
                var p=new Vector2(a,road+side*1.73f);
                if (field.OnRoad(p+Vector2.up*side*1.7f)) continue;
                if (a%9==0)
                {
                    origin=p.World(field.Natural(p));
                    Box(0,.017f,0,.8f,.046f,.42f,black);
                    for (int j=-4;j<=4;j++) Box(j*.083f,.048f,0,.042f,.026f,.41f,steel);
                }
                // Join uneven triangular ridges and taper them into the
                // ground at each opening rather than piling up square curbs.
                (Vector3 crest,Vector3 inner,Vector3 outer) Ridge(float u)
                {
                    float offset=.59f+.11f*Mathf.Sin(2.1f*u);
                    float radius=.39f+.091f*Mathf.Sin(4.36f*u);
                    var q=new Vector2(u,p.y+side*offset);
                    var inner=new Vector2(u,p.y+side*(offset-radius));
                    var outer=new Vector2(u,p.y+side*(offset+radius));
                    float lift=.21f+.062f*Mathf.Sin(u*2.4f)+.043f*Mathf.Sin(u*7);
                    lift*=Mathf.Clamp01((1.5f-Mathf.Abs(u-a))*2);
                    foreach (var house in field.Structures)
                        if ((house.Door-q).sqrMagnitude<3) { lift=0; break; }
                    return (q.World(field.Natural(q)+(lift-.016f)),
                        inner.World(field.Natural(inner)-.067f),outer.World(field.Natural(outer)-.067f));
                }
                var start=Ridge(a-1.5f);
                for (int j=-2;j<=3;j++)
                {
                    var end=Ridge(a+.5f*j);
                    Panel(start.crest,end.crest,end.inner,start.inner,frost,new Vector2(0,3),new Vector2(.5f,3));
                    Panel(start.crest,end.crest,end.outer,start.outer,frost,new Vector2(0,3),new Vector2(.5f,3));
                    start=end;
                }
            }
        }
    }
}
