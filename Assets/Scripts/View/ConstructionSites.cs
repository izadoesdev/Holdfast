using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal sealed partial class ConstructionKit
        {
            // Bay centres, deck heights and roof pitches follow Art/works.py.
            // These are local metres AFTER the FBX import mirrors X. The two
            // buildings at a school/lookout use their own origins, not the
            // bounding rectangle of the whole compound.
            void Layout(string model)
            {
                switch (model)
                {
                    case "Barracks":
                        Grade(12,9);
                        Tent(-2.942f,.511f,4.632f,7.018f,3.311f,Tile.Canvas,0);
                        Tent( 2.942f,.511f,4.632f,7.018f,3.311f,Tile.Canvas,3);
                        break;
                    case "Clinic":
                        Grade(9,7);
                        Tent(.71f,.329f,5.544f,5.533f,3.419f,Tile.Cream,0);
                        Pole(3.943f,-2.743f,4.369f);
                        Block(91,Tile.Aid,.71f,3.45f,.68f,1.94f,.07f,1.94f);
                        break;
                    case "Command":
                        Grade(12,10);
                        Tent(.601f,.461f,5.351f,6.614f,3.514f,Tile.Canvas,0);
                        Cabin(-4.117f,1.419f,2.447f,5.266f,2.563f,3);
                        Mast(4.656f,2.691f,6.916f);
                        Pole(-2.981f,-3.173f,5.491f);
                        for (int s=-1;s<=1;s+=2)
                        for (int row=0;row<3;row++)
                            Bags(65+row*9+s,new(s*3.715f,.123f+row*.246f,-4.514f),Vector3.right*1.77f,row);
                        break;
                    case "MotorPool":
                        Grade(14,10);
                        Portals(0,.361f,10.311f,8.518f,5.773f,0);
                        for (int s=-1;s<=1;s+=2)
                        {
                            Block(33+s,Tile.Pad,s*2.538f,.08f,0,4.728f,.06f,9.579f);
                            for (int i=0;i<4;i++)
                            {
                                Block(42+i*3,Tile.Hazard,s*5.156f,1.024f,-3.903f+2.84f*i,.217f,2.024f,.217f,Frame);
                                Block(60+3*i+s,Tile.Rib,s*(4.51f-1.29f*i),2.098f,4.639f,1.28f,4.134f,.133f);
                            }
                        }
                        Roof(0,.361f,10.94f,9.166f,4.18f,5.89f);
                        break;
                    case "Depot":
                        Grade(10,8);
                        Cabin(3.491f,1.077f,2.392f,5.073f,2.479f,0);
                        Cabin(.845f,1.077f,2.392f,5.073f,2.479f,3);
                        Pole(-3.239f,3.411f,3.951f);
                        for (int i=0;i<3;i++)
                            Block(58+8*i,Tile.Tarp,-2.667f,.23f+.35f*i,1.477f,3.79f-.5f*i,.35f,3.72f-.56f*i);
                        for (int i=0;i<2;i++)
                            Block(83+5*i,Tile.Crate,-1.91f,.47f,-1.126f-1.523f*i,2.18f,.84f,1.19f);
                        break;
                    case "Relay":
                        Grade(6,5);
                        Cabin(1.374f,.239f,2.423f,3.526f,2.478f,0);
                        Block(29,Tile.Concrete,-1.437f,.17f,.456f,1.942f,.337f,1.948f);
                        Mast(-1.437f,.456f,8.893f,true);
                        break;
                    case "Bunkhouse":
                        Grade(8.7f,5.7f,.325f);
                        Cabin(-2.13f,0,4.13f,5.48f,2.51f,0);
                        Cabin( 2.13f,0,4.13f,5.48f,2.51f,3);
                        Roof(0,0,9,6.05f,2.53f,3.01f);
                        break;
                    case "Watchtower": Tower(); break;
                    case "Bunker": Earthwork(); break;
                    case "MGNest": Rim(); break;
                    default:
                        if (model.EndsWith("Sign")) Entrance(model);
                        else Grade(5,5);
                        break;
                }
            }

            // The first 40% can be ground work alone. Cast a strip at a time,
            // bedding the underside into the slope. Stock the skids bottom up;
            // draw down the top layers as frames and sheeting go in.
            void Grade(float width,float depth,float top=.052f)
            {
                for (int i=0;i<6;i++)
                    Block(3+i*5,top>.1f ? Tile.Concrete : Tile.Gravel,0,top-.25f,depth*(i-2.5f)/6,
                        width-.06f,.5f,depth/6-.015f);
                float k=Mathf.Min(1,width/8);
                for (int s=-1;s<=1;s+=2)
                    Block(14,Tile.Wood,0,top+.069f,-depth*.2f+s*k,1.15f*k,.138f,.19f,74);
                for (int i=0;i<7;i++)
                    Block(15+3*i,i%2==0 ? Tile.Plank : Tile.Steel,.018f*(i%3),top+.205f+i*.131f,-depth*.2f,
                        1.04f*k,.131f,(2.79f-.05f*(i%3))*k,73-4*i);
            }

            // The real frame includes the knee braces and longitudinal members.
            // Set its uprights and paired rafters first, rear to front, then
            // exchange just those timbers for the tied frame in the same place.
            void Portals(float x,float z,float width,float depth,float ridge,int lag)
            {
                float eave=ridge*.723f;
                for (int i=0;i<4;i++)
                for (int s=-1;s<=1;s+=2)
                {
                    float a=x+s*width*.5f, b=z+depth*(.5f-i/3f);
                    int set=41+i*3+lag;
                    Block(21+i*4+lag,Tile.Concrete,a,.038f,b,.32f,.24f,.32f);
                    Block(set,Tile.Alloy,a,eave*.5f,b,.108f,eave,.108f,Frame);
                    Beam(set+2,Tile.Alloy,new(a,eave,b),new(x,ridge,b),.113f,.126f,Frame);
                }
            }

            void Tent(float x,float z,float w,float d,float h,Tile cloth,int lag)
            {
                Portals(x,z,w-.17f,d-.175f,h-.12f,lag);
                float front=z-d*.5f;
                Block(57+lag,cloth,x,h*.35f,z+d*.5f,.97f*w,h*.7f,.05f);
                for (int s=-1;s<=1;s+=2)
                {
                    for (int i=0;i<4;i++)
                    {
                        int hang=58+lag+i*3+s;
                        float b=z+d*(.375f-i*.25f);
                        var eave=new Vector3(x+s*.484f*w,.69f*h,b);
                        var hip=new Vector3(x+s*.432f*w,.772f*h,b);
                        Beam(hang,cloth,new(x+s*.5f*w,.04f,b),eave,.058f,d*.25f-.01f);
                        Block(hang+3,Tile.Glass,x+s*.497f*w,1.39f,b,.064f,.49f,d*.128f);
                        // Wrap the canvas across the hoops one width at a time.
                        Beam(hang+14,cloth,eave,hip,.05f,d*.25f);
                        Beam(hang+14,cloth,hip,new(x,h,b),.06f,d*.25f);
                        Beam(hang+15,Tile.Web,hip,new(x,h,b),.078f,.053f);
                    }
                    Block(74+lag,cloth,x+s*(w*.24f+.41f),h*.35f,front,w*.48f-.82f,h*.7f,.06f);
                    Beam(88+lag,Tile.Team,new(x+s*w*.432f,.79f*h,z-.151f*d),new(x+s*w*.138f,.95f*h,z-.151f*d),
                        .047f,d*.154f);
                    Block(87+lag,cloth,x,h*.76f,z+s*d*.5f,w*.66f,h*.15f,.054f);
                    Block(89+lag,cloth,x,h*.875f,z+s*d*.5f,w*.32f,h*.08f,.054f);
                }
                Block(91+lag,Tile.Web,x,1.069f,front-.042f,1.744f,2.138f,.127f);
                Block(92+lag,Tile.Team,x,2.15f,front-.11f,1.95f,.16f,.19f);
            }

            void Cabin(float x,float z,float w,float d,float h,int lag)
            {
                Portals(x,z,w-.07f,d-.09f,h-.05f,lag);
                Block(57+lag,Tile.Rib,x,h*.5f,z+d*.5f,w,h,.09f);
                for (int i=0;i<4;i++)
                {
                    float b=z+d*(.375f-i*.25f);
                    for (int s=-1;s<=1;s+=2)
                        Block(59+lag+3*i+s,Tile.Rib,x+s*w*.5f,h*.5f,b,.085f,h,d*.25f-.01f);
                    Block(75+lag+4*i,Tile.Roof,x,h,b,w+.07f,.085f,d*.25f);
                }
                for (int s=-1;s<=1;s+=2)
                {
                    Block(73+lag+s,Tile.Panel,x+s*w*.25f,h*.5f,z-d*.5f,w*.49f,h,.1f);
                    Block(85+lag,Tile.Team,x+s*w*.5f,h*.81f,z,.115f,.24f,d-.14f);
                }
            }

            void Roof(float x,float z,float w,float d,float eave,float ridge)
            {
                for (int i=0;i<6;i++)
                for (int s=-1;s<=1;s+=2)
                {
                    float b=z+d*(2.5f-i)/6;
                    Beam(76+i*3+s,Tile.Roof,new(x,ridge,b),new(x+s*w*.5f,eave,b),.14f,d/6-.012f);
                }
                Block(94,Tile.Steel,x,ridge+.035f,z,.31f,.15f,d);
            }

            void Pole(float x,float z,float height)
            {
                for (int i=0;i<3;i++)
                    Block(76+6*i,Tile.Alloy,x,(i+.5f)*height/3,z,.085f,height/3,.085f);
            }

            void Mast(float x,float z,float height,bool framed=false)
            {
                // The relay's authored frame already carries the bottom lift.
                float foot=framed ? 3.346f : 0;
                for (int i=0;i<6;i++)
                {
                    float y=foot+i*(height-foot)/6, top=foot+(i+1)*(height-foot)/6;
                    float a=framed ? .19f : .53f-i*.056f;
                    float b=framed ? .19f : a-.056f;
                    int set=58+6*i;
                    for (int s=-1;s<=1;s+=2)
                    {
                        for (int t=-1;t<=1;t+=2)
                        {
                            if (framed && i==0)
                                Beam(46+s,Tile.Steel,new(x+s*.53f,0,z+t*.53f),new(x+s*a,foot,z+t*a),.092f,.092f,Frame);
                            Beam(set,Tile.Alloy,new(x+s*a,y,z+t*a),new(x+s*b,top,z+t*b),.079f,.079f);
                        }
                        Beam(set+2,Tile.Steel,new(x+s*a,y,z-s*a),new(x-s*b,top,z-s*b),.047f,.047f);
                    }
                }
                Block(92,Tile.Team,x,height,z,.52f,.31f,.52f);
                Block(94,Tile.Steel,x,height+.52f,z,.06f,1.06f,.06f);
            }

            void Tower()
            {
                int corner=0;
                for (int s=-1;s<=1;s+=2)
                {
                    for (int t=-1;t<=1;t+=2,corner++)
                    {
                        float x=s*1.134f, z=t*1.134f;
                        Block(4+4*corner,Tile.Concrete,x,.14f,z,.414f,.49f,.417f,Frame);
                        Block(20+4*corner,Tile.Wood,x,2.287f,z,.214f,4.314f,.214f,Frame);
                        Block(58+2*corner,Tile.Log,x,5.71f,z,.116f,2.22f,.116f);
                    }
                    for (int i=0;i<2;i++)
                    {
                        float y=.35f+i*1.9f;
                        float cap=i==0 ? 2.25f : 4.4f;
                        Beam(35+i*4+s,Tile.Log,new(s*1.13f,y,-1.13f),new(s*1.13f,cap,1.13f),.13f,.13f,Frame);
                        Beam(36+i*4+s,Tile.Log,new(-1.13f,y,s*1.13f),new(1.13f,cap,s*1.13f),.13f,.13f,Frame);
                        Block(38+i*4,Tile.Wood,s*1.148f,cap,0,.202f,.192f,2.777f,Frame);
                        Block(39+i*4,Tile.Wood,0,cap,s*1.148f,2.777f,.192f,.202f,Frame);
                    }
                    for (int j=0;j<3;j++)
                        Bags(65+4*j+s,new(s*1.15f,4.725f+.246f*j,0),Vector3.forward*1.135f,j);
                }
                for (int i=0;i<10;i++)
                    Block(44+i,Tile.Plank,i*.278f-1.251f,4.522f,0,.266f,.156f,2.797f,Frame);
                Roof(0,0,3,3,6.72f,7.245f);
            }

            void Earthwork()
            {
                Block(4,Tile.Earth,0,-.06f,0,3.24f,.2f,2.46f);
                for (int s=-1;s<=1;s+=2)
                {
                    for (int i=0;i<3;i++)
                    {
                        Block(11+4*i+s,Tile.Log,s*1.688f,.568f,1.355f*(1-i),.176f,1.136f,.173f,Frame);
                        Block(23+6*i+s,Tile.Earth,s*1.853f,.178f+.356f*i,.03f,1.22f-.25f*i,.356f,3.68f-.17f*i);
                    }
                    Block(38+s,Tile.Wood,s*1.809f,.503f,0,.168f,1.006f,3.187f,Frame);
                    Block(60+s,Tile.Concrete,s*1.2f,.33f,-1.44f,1.24f,.66f,.62f);
                }
                for (int i=0;i<10;i++)
                    Block(43+i,Tile.Log,0,1.04f,-1.564f+i*.347f,3.78f,.28f,.315f,Frame);
                for (int i=0;i<4;i++)
                    Block(62+3*i,Tile.Earth,0,.137f+.274f*i,1.52f,3.5f,.274f,.55f);
                for (int i=0;i<6;i++)
                    Block(74+3*i,Tile.Sod,0,1.17f,1.49f-.54f*i,4.08f,.11f,.53f);
                Block(93,Tile.Team,0,1.23f,0,1.02f,.04f,.77f);
            }

            void Rim()
            {
                Block(3,Tile.Earth,0,-.05f,0,3.31f,.2f,3.31f);
                for (int i=0;i<=8;i++)
                {
                    var a=Point(i);
                    Block(9+i*4,Tile.Log,a.x,.45f,a.z,.074f,.9f,.074f,Frame);
                    if (i==8) break;
                    for (int j=0;j<4;j++)
                    {
                        var lift=Vector3.up*(.135f+.271f*j);
                        Beam(44+i+j*14,Tile.Bag,a+lift,Point(i+1)+lift,.26f,.43f);
                    }
                }
                static Vector3 Point(int i) => new Vector3(Mathf.Sin((i-4)*.599f),0,Mathf.Cos((i-4)*.599f))*1.491f;
            }

            void Bags(int on,Vector3 center,Vector3 halfRun,int row,int off=Clad)
            {
                int count=Mathf.Max(1,Mathf.RoundToInt(halfRun.magnitude*2/.72f));
                float stagger=(row%2)*.5f;
                for (int i=0;i<count+stagger;i++)
                {
                    float a=Mathf.Max(0,i-stagger), b=Mathf.Min(count,i+1-stagger);
                    var start=center+halfRun*(2*(a+.01f)/count-1);
                    var end=center+halfRun*(2*(b-.01f)/count-1);
                    Beam(on+i/2,Tile.Bag,start,end,.233f,.42f+.025f*((i+row)%3),off);
                }
            }

            // Existing buildings keep their real shell, damage and roof cut.
            // Install the conversion over the doorway of the existing house.
            void Entrance(string model)
            {
                for (int s=-1;s<=1;s+=2)
                {
                    Block(9+5*s,Tile.Concrete,s*1.31f,.16f,-.48f,.26f,.38f,.29f);
                    Block(30+7*s,Tile.Steel,s*1.31f,1.35f,-.48f,.1f,2.72f,.1f);
                }
                Block(47,Tile.Alloy,0,2.54f,-.48f,2.8f,.12f,.12f);
                for (int i=0;i<4;i++)
                    Block(51+6*i,Tile.Team,-1.07f+i*.715f,2.61f,-.06f,.705f,.11f,1.29f);
                if (model=="RelaySign") Mast(-1.99f,-.33f,6.2f);
                else for (int i=0;i<3;i++)
                    Block(44+i*17,model=="ClinicSign" ? Tile.Cream : Tile.Crate,model=="DepotSign" ? 2.05f : -1.84f,
                        .15f+i*.3f,-.3f,.73f,.3f,.61f);
                Block(89,Tile.Cream,0,2.34f,-.73f,2.89f,.36f,.07f);
            }

            // Shore the damaged face, not an arbitrary side of the building.
            // All positions come from the public shell, never its occupants.
            void Shore(Structure house)
            {
                var half=house.Half;
                var hit=house.Integrity<1 ? Footprint.ToLocal(house.BreakOrigin,house.Center,house.Yaw) : Vector2.right;
                bool end=Mathf.Abs(hit.y)*half.x>Mathf.Abs(hit.x)*half.y;
                var normal=end ? Vector3.forward*Mathf.Sign(hit.y) : Vector3.right*Mathf.Sign(hit.x);
                var along=end ? Vector3.right : Vector3.forward;
                float length=end ? half.x : half.y, span=Mathf.Min(1.36f,length*.69f);
                float shift=Mathf.Clamp(end ? hit.x : hit.y,span-length,length-span);
                var wall=normal*((end ? half.y : half.x)+.18f)+along*shift;
                float height=Mathf.Clamp(house.Height*(house.Damaged ? .32f : .48f),.84f,2.85f);
                for (int s=-1;s<=1;s+=2)
                {
                    var post=wall+along*(span*s);
                    Beam(10+s*4,Tile.Wood,post,post+normal*1.07f,.15f,.19f,100);
                    Beam(24+s*5,Tile.Log,post,post+Vector3.up*height,.16f,.16f,100);
                    Beam(41+s*5,Tile.Wood,post+normal,post+Vector3.up*(height*.93f),.14f,.14f,100);
                }
                if (house.Fortification==0)
                {
                    for (int j=0;j<3;j++)
                        Bags(52+j*5,wall+normal*.22f+Vector3.up*(.123f+.246f*j),along*span,j,100);
                }
                for (int j=0;j<5;j++)
                {
                    var p=wall+normal*.07f+Vector3.up*((j+.5f)*height/5);
                    Beam(69+6*j,Tile.Plank,p-along*span,p+along*span,Mathf.Min(.24f,height/5-.015f),.09f,100);
                }
            }
        }
    }
}
