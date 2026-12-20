using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal sealed partial class ConstructionKit
        {
            // The finished attachment takes over from the same courses at Clad.
            internal Mesh CommandRoof(Faction faction)
            {
                ResetParts();
                Cover(faction);
                return EndDistrict("Command canopy");
            }

            internal static Masonry CommandSurvey(Faction faction)
            {
                const int canopyPieces=32;
                var kit=new ConstructionKit(canopyPieces) { surveyTiles=new(canopyPieces) };
                kit.Cover(faction);
                Faces(kit.indices,0,kit.points.Count);
                // Use the same mirrored millimetres as baked shells. No scene or mesh readback.
                var vertices=new int[kit.points.Count*3];
                for (int i=0;i<kit.points.Count;i++)
                {
                    var p=Vector3Int.RoundToInt(kit.points[i]*1000);
                    vertices[i*3]=-p.x;
                    vertices[i*3+1]=p.y;
                    vertices[i*3+2]=p.z;
                }
                // The roof finish varies by army. Its footings and timber have their own reactions.
                var impact=new int[kit.indices.Count/3];
                Debug.Assert(impact.Length==kit.surveyTiles.Count*TrianglesPerPiece);
                for (int i=0;i<kit.surveyTiles.Count;i++)
                {
                    var material=kit.surveyTiles[i] switch
                    {
                        Tile.Concrete => CoverMaterial.Stone,
                        Tile.Wood or Tile.Log => CoverMaterial.Timber,
                        _ => CoverMaterial.None
                    };
                    System.Array.Fill(impact,(int)material,i*TrianglesPerPiece,TrianglesPerPiece);
                }
                return new Masonry { vertices=vertices,faces=kit.indices.ToArray(),impact=impact };
            }

            Vector3? commandFlue;

            void Cover(Faction faction)
            {
                // Centre on the tent, leaving the office, flag and tower clear.
                const float x=.601f;
                if (faction==Faction.Union)
                {
                    for (int s=-1;s<=1;s+=2)
                    {
                        float a=x+s*2.86f;
                        for (int e=-1;e<=1;e+=2)
                        {
                            float z=.15f+e*3.75f;
                            Block(55,Tile.Concrete,a,.15f,z,.36f,.3f,.36f);
                            Block(61,Tile.Alloy,a,1.85f,z,.17f,3.5f,.17f);
                            Beam(69,Tile.Steel,new(a,2.66f,z),new(a-s*.93f,3.6f,z),.13f,.14f);
                        }
                        Block(66,Tile.Steel,a,3.6f,.15f,.2f,.24f,7.74f);
                        Block(68,Tile.Alloy,x,3.58f,.15f+s*3.75f,5.7f,.24f,.23f);
                        Block(89,Tile.Alloy,a,3.91f,.15f,.16f,.17f,7.95f);
                    }
                    for (int i=0;i<4;i++)
                        Block(76+i*4,Tile.Roof,x,3.78f,3.15f-i*2,6.06f,.16f,1.98f);
                    // Flashing where the authored stove flue passes through.
                    if (!commandFlue.HasValue)
                    {
                        var command=Resources.Load<GameObject>("Field/Models/Command");
                        if (command && Flue(command.transform,0) is Transform pipe) commandFlue=pipe.localPosition;
                    }
                    if (commandFlue is Vector3 mouth) Block(80,Tile.Steel,mouth.x,3.88f,mouth.z,.5f,.06f,.5f);
                    Bars(x,3.86f,-3.85f,6.06f,3.48f,90,Clad);
                    return;
                }

                // A tensioned rain fly over the entrance and first two bays.
                // Leave the rear bay open for the stove. The fold clears the
                // highest hoops on the authored canvas and the temporary tent.
                for (int s=-1;s<=1;s+=2)
                {
                    float a=x+s*2.83f;
                    for (int e=-1;e<=1;e+=2)
                    {
                        float z=-1.18f+e*2.86f;
                        Block(65,Tile.Wood,a,1.32f,z,.11f,2.64f,.11f);
                        Beam(72,Tile.Wood,new(a,2.58f,z),new(x+s*1.48f,3.23f,z),.09f,.11f);
                        Beam(72,Tile.Wood,new(x+s*1.48f,3.23f,z),new(x,4.32f,z),.09f,.11f);
                    }
                    Beam(69,Tile.Web,new(a,2.61f,-4.04f),new(a+s*1.16f,.07f,-3.73f),.041f,.041f);
                    var edge=new Vector3(a,2.64f,-1.18f);
                    var fold=new Vector3(x+s*1.48f,3.29f,-1.18f);
                    var ridge=new Vector3(x,4.39f,-1.18f);
                    Beam(78+s,Tile.Canvas,ridge,fold,.06f,6.12f);
                    Beam(83+s,Tile.Canvas,fold,edge,.06f,6.12f);
                    Block(86,Tile.Web,a,2.61f,-1.18f,.08f,.13f,6.14f);
                    var band=new Vector3(0,.04f,.76f);
                    Beam(89,Tile.Team,fold+band,edge+band,.034f,1.1f);
                    // Carry the band to a point across the ridge. Each leg
                    // lies in the plane of its own half of the fly.
                    var tip=ridge-Vector3.forward*.77f;
                    var tail=fold+Vector3.forward*.76f;
                    var normal=Vector3.Cross(Vector3.forward,fold-ridge).normalized*s;
                    Block(90,Tile.Team,(tip+tail)*.5f+normal*.04f,new(.48f,.035f,(tail-tip).magnitude),
                        Quaternion.LookRotation(tail-tip,normal),Clad);
                }
                Block(75,Tile.Log,x,4.32f,-1.18f,.11f,.12f,6.09f);
                // Hang from the existing aerial, just below its beacon.
                if (surveyTiles==null) Pennant(4.656f,7.55f,2.691f,-1.28f,94,Clad);
            }

            // Two light stripes over the dark roof return down the painted fascia.
            void Bars(float x,float top,float front,float width,float length,int step,int off)
            {
                Block(step,Tile.Team,x,top-.16f,front,width,.3f,.12f,off);
                for (int s=-1;s<=1;s+=2)
                {
                    float a=x+s*width*.084f;
                    Block(step+1,Tile.Cream,a,top+.021f,front+length*.5f-.07f,width*.068f,.05f,length,off);
                    Block(step+1,Tile.Cream,a,top-.15f,front-.075f,width*.068f,.3f,.04f,off);
                }
            }

            void Pennant(float x,float y,float z,float scale,int step,int off)
            {
                const int folds=12;
                Vector3 Fold(int i) => new(x+i*.108f*scale,y,z+.14f*scale*Mathf.Sin(i*.55f));
                var rise=Vector3.up*.432f;
                var cloth=Swatch((int)Tile.Flag,8,8);
                float u=cloth.width/folds;
                var start=Fold(0);
                for (int i=0;i<folds;i++)
                {
                    // One six-quad course per three folds. Keep the hoist on the pole on both sides.
                    if (i%3==0) courses.Add((step,off));
                    var end=Fold(i+1);
                    var center=(start+end)*.5f;
                    var across=(end-start)*.5f;
                    var tangent=across.normalized;
                    var normal=Vector3.Cross(tangent,Vector3.up);
                    Face(center,across,rise,normal,tangent,new(cloth.x+i*u,cloth.y,u,cloth.height));
                    Face(center,-across,rise,-normal,tangent,new(cloth.x+(i+1)*u,cloth.y,-u,cloth.height));
                    start=end;
                }
            }

            // Art/works.py local metres after the FBX import mirrors X.
            void Layout(string model,Faction faction)
            {
                switch (model)
                {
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
                        Cover(faction);
                        for (int s=-1;s<=1;s+=2)
                        for (int row=0;row<3;row++)
                            Bags(65+row*9+s,new(s*3.715f,.123f+row*.246f,-4.514f),Vector3.right*1.77f,row);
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
                    case "Bunker": Earthwork(); break;
                    case "MGNest": Rim(); break;
                    default:
                        if (model.EndsWith("Sign",System.StringComparison.Ordinal)) Entrance(model);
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
                    int set=Staked-1+i*3+lag;
                    Block(21+i*4+lag,Tile.Concrete,a,.038f,b,.32f,.24f,.32f);
                    // Set the lower sleeves before the stakes come out. Raise
                    // one upright at a time, then tie the pair at the ridge.
                    float joint=eave*.43f;
                    Block(set-6,Tile.Alloy,a,joint*.5f,b,.122f,joint,.122f,Frame);
                    Block(set+(s+1)/2,Tile.Alloy,a,(joint+eave)*.5f,b,.108f,eave-joint,.108f,Frame);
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

            // The old gun remains live while the crew builds from the back.
            // Keep the walking lane and muzzle clear until the shelter takes over.
            void EncloseGun()
            {
                var plan=Blueprint.Of(Works.Bunker);
                float x=plan.Width*.5f-.35f, depth=plan.Depth-.32f;
                for (int side=-1;side<=1;side+=2)
                {
                    for (int i=0;i<3;i++)
                    {
                        float z=(i-1)*(depth-.24f)*.5f;
                        Block(4+5*i+side,Tile.Concrete,x*side,.1f,z,.4f,.2f,.4f,100);
                        Block(17+5*i+side,Tile.Log,x*side,.84f,z,.18f,1.42f,.18f,100);
                    }
                    Block(33+side,Tile.Wood,x*side,1.62f,0,.21f,.18f,depth,100);
                    for (int i=0;i<4;i++)
                        Block(38+i*4+side,Tile.Earth,(x+.12f)*side,.14f+.28f*i,0,.43f,.28f,depth,100);
                }
                for (int i=0;i<10;i++)
                {
                    float z=depth*((i+.5f)/10-.5f);
                    Block(55+i*3,Tile.Log,0,1.8f,z,2*x+.4f,.18f,depth*.098f,100);
                    Block(84+i,Tile.Sod,0,1.95f,z,2*x+.44f,.12f,depth*.1f,100);
                }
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
                var a=Point(0);
                for (int i=0;i<=8;i++)
                {
                    Block(9+i*4,Tile.Log,a.x,.45f,a.z,.074f,.9f,.074f,Frame);
                    if (i==8) break;
                    var b=Point(i+1);
                    for (int j=0;j<4;j++)
                    {
                        var lift=Vector3.up*(.135f+.271f*j);
                        Beam(44+i+j*14,Tile.Bag,a+lift,b+lift,.26f,.43f);
                    }
                    a=b;
                }
                // Leave the entry open and fit the mount inside the rising
                // parapet. Match the final nest's local +Z firing axis.
                var pivot=new Vector3(0,.998f,.229f);
                Beam(68,Tile.Alloy,new(-.597f,.06f,-.338f),pivot,.12f,.12f);
                Beam(70,Tile.Alloy,new(.597f,.06f,-.338f),pivot,.12f,.12f);
                Beam(72,Tile.Alloy,new(0,.06f,.938f),pivot,.12f,.12f);
                Block(77,Tile.Alloy,0,1.086f,.229f,.22f,.284f,.22f);
                Block(84,Tile.Steel,0,1.296f,.257f,.211f,.253f,.83f);
                Block(91,Tile.Steel,0,1.295f,1.2f,.096f,.096f,1.15f);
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

            // Art/works.py conversion_mark. The sign root already includes the
            // doorway offset. Import mirrors X, putting the load on positive X.
            void Entrance(string model)
            {
                const float grade=.34f;
                bool relay=model=="RelaySign", depot=model=="DepotSign";
                float width=relay ? 1.4f : depot ? 1.28f : .9f, depth=relay ? 1.4f : .8f;
                float x=1.66f+width*.5f, z=-1.54f-depth*.5f;
                Block(21,Tile.Concrete,x,grade-1.8f,z,width,3.6f,depth);
                for (int s=-1;s<=1;s+=2)
                {
                    float post=s*1.5f;
                    Block(9+5*s,Tile.Concrete,post,grade-1.12f,-1.7f,.26f,2.24f,.29f);
                    Block(34+5*s,Tile.Steel,post,1.86f,-1.7f,.128f,3.04f,.128f);
                    Block(53,Tile.Lamp,post,3.47f,-1.995f,.24f,.14f,.07f);
                }

                // The painted top climbs from the lamp rail to the back lip.
                int rail=points.Count;
                Block(47,Tile.Alloy,0,3.465f,-1.74f,3.36f,.17f,.4f);
                for (int i=rail;i<points.Count;i++)
                    if (points[i].z>-1.74f && points[i].y>3.465f) points[i]+=Vector3.up*.12f;
                Block(47,Tile.Cream,0,3.465f,-1.95f,3.36f,.17f,.02f);
                var front=new Vector3(0,3.55f,-1.96f);
                var back=new Vector3(0,4.04f,-.98f);
                var rise=back-front;
                var pitch=Quaternion.LookRotation(rise);
                var center=(front+back)*.5f-pitch*Vector3.up*.04f;
                var mark=model=="ClinicSign" ? Tile.Aid : depot ? Tile.Hazard : Tile.Team;
                int sheet=points.Count;
                for (int s=-1;s<=1;s++)
                    Block(53+3*s,s==0 ? mark : Tile.Team,center+Vector3.right*(s*1.115f),
                        new(s==0 ? 1.1f : 1.13f,.08f,rise.magnitude),pitch,Clad);
                // Cut the back edge plumb so the underside stops at the lip.
                for (int i=sheet;i<points.Count;i++)
                    if (points[i].z>back.z) points[i]-=rise*((points[i].z-back.z)/rise.z);

                if (relay)
                {
                    // Eight tapered bays above the lifted foot plates. The lift
                    // shortens the legs; the head stays at the same elevation.
                    const float foot=grade-.014f+.04f, head=6.2f;
                    for (int i=0;i<8;i++)
                    {
                        int step=64+3*i;
                        float y=Mathf.Lerp(foot,head,i/8f), top=Mathf.Lerp(foot,head,(i+1)/8f);
                        float a=.529f-.042f*i, b=a-.042f, leg=.138f-.008f*i;
                        for (int s=-1;s<=1;s+=2)
                        {
                            for (int t=-1;t<=1;t+=2)
                                Beam(step,Tile.Alloy,new(x+s*a,y,z+t*a),new(x+s*b,top,z+t*b),leg,leg);
                            int side=i%2==0 ? s : -s;
                            Beam(step,Tile.Steel,new(x-s*a,y,z-side*a),new(x-s*b,top,z+side*b),.049f,.051f);
                            Beam(step,Tile.Steel,new(x-side*a,y,z+s*a),new(x+side*b,top,z+s*b),.049f,.051f);
                            Block(step,Tile.Alloy,x+s*a,y,z,.065f,.061f,2*a);
                            Block(step,Tile.Alloy,x,y,z+s*a,2*a,.061f,.065f);
                        }
                    }
                    Block(88,Tile.Alloy,x,5.468f,z,1.44f,.08f,.074f);
                    for (int s=-1;s<=1;s+=2)
                    {
                        Block(88,Tile.Steel,x+s*.227f,5.468f,z,.08f,.074f,.5f);
                        float panel=x+s*.713f;
                        Block(90,Tile.Cream,panel,5.547f,z,.181f,1.587f,.376f);
                        Block(92,Tile.Team,panel,5.819f,z,.191f,.266f,.39f);
                    }
                    Block(92,Tile.Team,x,head-.031f,z,.592f,.318f,.592f);
                    Block(94,Tile.Steel,x,head+.595f,z,.07f,.98f,.07f);
                    Block(94,Tile.Red,x,head+1.12f,z,.176f,.208f,.176f);
                }
                else if (depot)
                {
                    // stores() at .48 scale, including the off-centre top case.
                    void Store(int step,Tile tile,float a,float b,float c,float w,float h,float d) =>
                        Block(step,tile,x-a*.48f,grade+b*.48f,z+c*.48f,w*.48f,h*.48f,d*.48f);
                    for (int i=-1;i<=1;i++) Store(64,Tile.Wood,i*1.1f,.053f,0,.148f,.106f,1.44f);
                    for (int i=-2;i<=2;i++) Store(69,Tile.Plank,0,.13f,i*.29f,2.49f,.061f,.252f);
                    for (int s=-1;s<=1;s+=2)
                    {
                        Store(76+2*s,Tile.Crate,s*.59f,.514f,0,1.143f,.711f,1.253f);
                        for (int t=-1;t<=1;t+=2)
                            Store(81,Tile.Web,s*.59f+t*.41f,.517f,0,.065f,.744f,1.279f);
                        Store(94,Tile.Rope,-.38f+s*.416f,1.155f,0,.082f,.594f,1.149f);
                    }
                    Store(88,Tile.Cargo,-.38f,1.151f,0,1.389f,.563f,1.118f);
                }
                else if (model=="ClinicSign")
                {
                    for (int i=0;i<2;i++)
                    {
                        Block(64+20*i,Tile.Cream,x,grade+.16f+i*.4f,z,.77f,.32f,.62f);
                        Block(74+20*i,Tile.Team,x,grade+.36f+i*.4f,z,.8f,.08f,.65f);
                    }
                }
                else for (int i=0;i<3;i++)
                    Block(64+15*i,Tile.Bag,x,grade+.145f+i*.29f,z,.72f,.29f,.57f);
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
