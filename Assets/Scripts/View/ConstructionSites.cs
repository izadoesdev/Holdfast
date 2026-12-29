using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // One atlas mesh for both the build and the finished station.
        // The last four courses are store stacks, drawn down from the top.
        internal const float StationReady=SiteCourses.Ready/100f;
        // The structure stays visible. Only its current owner sees the stores.
        internal static float StationState(Site post,int viewer)
        {
            if (post.Host.Collapsed) return .18f;
            if (post.Side!=viewer || post.Lost) return StationReady;
            const int layers=SiteCourses.Layers;
            int stacks=Mathf.Clamp(Mathf.CeilToInt((float)layers*post.Stock/Mathf.Max(1,post.Goal)),0,layers);
            return StationReady+stacks*(SiteCourses.Layer/100f);
        }

        // The boxes of the finished courses, for whatever leans on them.
        readonly Dictionary<(Works,Faction,bool),Bounds[]> siteSurfaces=new();
        Bounds[] SiteSurfaces(Site site,Faction faction)
        {
            bool sign=site.Host!=null && !site.Plan.Ring;
            var key=(site.Type,faction,sign);
            if (!siteSurfaces.TryGetValue(key,out var boxes))
                siteSurfaces.Add(key,boxes=SiteCourses.Surfaces(kit,site,faction,sign));
            return boxes;
        }

        // What crews put up, box by box, over the staked pad, the frame and the shell of the works models.
        internal static class SiteCourses
        {
            internal const int Layers=4, Layer=5, Ready=100-Layers*Layer;
            const int Staked=Blockwork.Staked, Frame=Blockwork.Frame, Clad=Blockwork.Clad;

            internal static CourseMesh Assemble(Blockwork kit,Transform body,Renderer[] parts,Structure repair=null,Faction faction=Faction.Union,bool upgrade=false)
            {
                kit.Start();
                if (upgrade) EncloseGun(kit);
                else if (repair!=null) Shore(kit,repair);
                else Layout(kit,body.name,faction);
                return new CourseMesh(kit,body,parts,true);
            }

            internal static Bounds[] Surfaces(Blockwork kit,Site site,Faction faction,bool sign)
            {
                kit.Start();
                int step=Clad-1;
                if (site.Plan.Ring)
                {
                    LayStation(kit,faction);
                    step=Ready;
                }
                else Layout(kit,sign ? site.Plan.Model+"Sign" : site.Plan.Model,faction);
                var boxes=new List<Bounds>();
                for (int i=0;i<kit.Courses.Count;i++)
                {
                    if (kit.Courses[i].on>step || kit.Courses[i].off<=step) continue;
                    int start=i*Blockwork.Corners;
                    var box=new Bounds(kit.Points[start],Vector3.zero);
                    for (int j=1;j<Blockwork.Corners;j++) box.Encapsulate(kit.Points[start+j]);
                    boxes.Add(box);
                }
                return boxes.ToArray();
            }

            internal static CourseMesh Station(Blockwork kit,Transform body,Faction faction=Faction.Frontier,bool animate=false)
            {
                kit.Start();
                LayStation(kit,faction);
                return new CourseMesh(kit,body,null,animate);
            }

            // The roof over the middle of an outpost: every sheet of it with its upper face.
            internal static List<(Bounds box,Plane face,CoverMaterial stuff)> StationRoof(Blockwork kit,Faction faction)
            {
                kit.Start();
                LayStation(kit,faction);
                var roof=new List<(Bounds,Plane,CoverMaterial)>();
                for (int i=0;i<kit.Courses.Count;i++)
                {
                    if (kit.Tiles[i] is not (Tile.Roof or Tile.Canvas)) continue;
                    int start=i*Blockwork.Corners, top=start;
                    var box=new Bounds(kit.Points[start],Vector3.zero);
                    for (int j=start;j<start+Blockwork.Corners;j++)
                    {
                        box.Encapsulate(kit.Points[j]);
                        if (kit.Normals[j].y>kit.Normals[top].y) top=j;
                    }
                    roof.Add((box,new Plane(kit.Normals[top],kit.Points[top]),kit.Tiles[i]==Tile.Roof ? CoverMaterial.Metal : CoverMaterial.Fabric));
                }
                return roof;
            }

            static void LayStation(Blockwork kit,Faction faction)
            {
                bool rigid=faction==Faction.Union;
                var frame=rigid ? Tile.Alloy : Tile.Log;
                void Box(int step,Tile tile,float x,float y,float z,float w,float h,float d) =>
                    kit.Block(step,tile,x,y,z,w,h,d,101);
                void Rail(int step,Tile tile,Vector3 a,Vector3 b,float h,float d) => kit.Beam(step,tile,a,b,h,d,101);

                // Short timber skids sink into the island. Leave the front
                // centre of the deck clear where the trench steps meet it.
                for (int i=-1;i<=1;i++) Box(5,Tile.Log,i*1.05f,-.44f,0,.15f,1.12f,2.18f);
                for (int i=0;i<11;i++)
                    Box(8+i, i%3==1 ? Tile.Wood : Tile.Plank,0,.16f,(i-5)*.2f,2.68f,.08f,.192f);

                // A folding desk, chart and field set, with a tucked-in stool.
                for (int s=-1;s<=1;s+=2)
                {
                    Box(23,Tile.Wood,s*.78f,.53f,.59f,.08f,.68f,.49f);
                    for (int e=-1;e<=1;e+=2)
                        Box(30+e+s,frame,s*1.18f,1.11f,.35f+e*.62f,.085f,1.87f,.085f);
                    Box(35,rigid ? Tile.Steel : Tile.Wood,s*1.18f,2.04f,.35f,.09f,.09f,1.46f);
                }
                Box(24,Tile.Plank,0,.9f,.59f,1.82f,.08f,.61f);
                kit.Block(25,Tile.Cream,new Vector3(.25f,.95f,.55f),new Vector3(.63f,.018f,.41f),Quaternion.Euler(0,-8,0),101);
                Box(26,Tile.Web,-.56f,1.08f,.65f,.4f,.28f,.31f);
                Box(26,Tile.Panel,-.56f,1.08f,.49f,.35f,.21f,.03f);
                Box(26,Tile.Steel,-.68f,1.48f,.73f,.018f,.58f,.018f);
                Box(27,Tile.Wood,-.19f,.4f,.02f,.29f,.4f,.26f);
                Box(27,Tile.Bag,-.19f,.63f,.02f,.39f,.09f,.34f);

                if (rigid)
                {
                    // Both roof halves and the fascia fit between the side rails.
                    const float panelWidth=1.34f;
                    for (int s=-1;s<=1;s+=2)
                    {
                        Box(37,Tile.Steel,0,2.09f,.35f+s*.62f,2.6f,.13f,.13f);
                        Box(43+s,Tile.Roof,s*panelWidth*.5f,2.22f,.35f,panelWidth,.13f,1.67f);
                        Box(51,Tile.Alloy,s*(panelWidth+.04f),2.18f,.35f,.08f,.24f,1.67f);
                    }
                    CommandRoof.Bars(kit,0,2.285f,-.485f,2*panelWidth,1.42f,55,101);
                    // Bolt the braced header to the two uprights.
                    for (int s=-1;s<=1;s+=2)
                    {
                        Box(62,Tile.Alloy,s*1.18f,2.99f,-.27f,.11f,1.68f,.11f);
                        Rail(68,Tile.Steel,new(s*1.18f,3.01f,-.27f),new(s*.58f,3.67f,-.27f),.105f,.1f);
                        Box(Ready,Tile.Steel,s*.21f,3.72f,-.27f,.17f,.36f,.25f);
                    }
                    Box(74,Tile.Alloy,0,3.72f,-.27f,2.66f,.34f,.22f);
                }
                else
                {
                    // Narrow pitched fly, open on all sides. The centre ridge and
                    // two slightly different slopes give the canvas a hanging fold.
                    for (int e=-1;e<=1;e+=2)
                    for (int s=-1;s<=1;s+=2)
                        Rail(37,Tile.Wood,new(s*1.18f,2.05f,.35f+e*.62f),new(0,2.49f,.35f+e*.62f),.07f,.08f);
                    Box(39,Tile.Log,0,2.49f,.35f,.08f,.07f,1.65f);
                    for (int s=-1;s<=1;s+=2)
                    {
                        var fold=new Vector3(.62f*s,2.28f,.35f);
                        var edge=new Vector3(1.39f*s,2.05f,.35f);
                        Rail(43+s,Tile.Canvas,new(0,2.55f,.35f),fold,.055f,1.61f);
                        Rail(48+s,Tile.Canvas,fold,edge,.055f,1.61f);
                        Rail(51+s,Tile.Canvas,fold+Vector3.up*.035f,edge+Vector3.up*.035f,.024f,.26f);
                        Box(53,Tile.Tarp,edge.x,1.99f,.35f,.065f,.135f,1.62f);
                        Rail(55,Tile.Web,edge,new(s*1.81f,-.75f,.96f),.02f,.02f);
                    }
                    Box(56,Tile.Web,0,2.566f,.35f,.135f,.06f,1.63f);

                    Box(64,Tile.Steel,-1.21f,2.04f,-.78f,.065f,3.68f,.065f);
                    Box(Ready,Tile.Alloy,-1.21f,3.94f,-.78f,.11f,.12f,.11f);
                }

                // Run the chests lengthwise between the landing and the mast.
                for (int i=0;i<Layers;i++)
                {
                    int step=Ready+Layer*(i+1);
                    const float z=-.7f, strapWidth=.54f;
                    const float offset=Trenchworks.LandingHalfWidth+.04f+strapWidth*.5f;
                    float x=(i%2==0 ? 1 : -1)*offset, y=.36f+i/2*.34f;
                    Box(step,Tile.Crate,x,y,z,.5f,.31f,.69f);
                    Box(step,Tile.Web,x,y+.16f,z,.53f,.04f,.72f);
                    for (int s=-1;s<=1;s+=2)
                        Box(step,Tile.Hazard,x,y+.015f,z+s*.23f,strapWidth,.34f,.044f);
                }
            }

            // Unit depth, in the same unscaled model space as the staked pad.
            // Leave the rear steps open up to the indoor route at the doorway.
            internal static Mesh Foundation(Blockwork kit,Blueprint plan)
            {
                kit.Start();
                // The core stays under the loose earth of the embankment.
                var (half,corner,bevel)=Embankment.Outline(plan);
                // Draw it in by what its own corners would reach past the round ones of the earth.
                float over=new Vector2(corner,corner-bevel).magnitude-corner, x=half.x-.1f-over, z=half.y-.1f-over;
                float door=Trenchworks.LandingHalfWidth, inset=.45f;
                kit.Block(0,Tile.Earth,0,-.5f,inset*.5f,door*2,1,2*z-inset);
                int first=kit.Points.Count;
                for (int side=-1;side<=1;side+=2)
                    kit.Block(0,Tile.Earth,side*(x+door)*.5f,-.5f,0,x-door,1,2*z);
                for (int i=first;i<kit.Points.Count;i++)
                {
                    var p=kit.Points[i];
                    if (Mathf.Abs(p.x)>door+.01f) p.z-=Mathf.Sign(p.z)*bevel;
                    kit.Points[i]=p;
                }
                return Bake(kit,"Packed earth");
            }

            // Art/works.py local metres after the FBX import mirrors X.
            static void Layout(Blockwork kit,string model,Faction faction)
            {
                if (model.EndsWith("Sign",System.StringComparison.Ordinal)) { Entrance(kit,model); return; }
                var plan=Blueprint.OfModel(model);
                if (plan?.Type==Works.Bunker) { Earthwork(kit); return; }
                if (plan?.Type==Works.MGNest) { Rim(kit); return; }
                Grade(kit,plan);
                switch (plan?.Type)
                {
                    case Works.Clinic:
                        Tent(kit,.71f,.329f,5.544f,5.533f,3.419f,Tile.Cream);
                        Pole(kit,3.943f,-2.743f,4.369f);
                        kit.Block(91,Tile.Aid,.71f,3.45f,.68f,1.94f,.07f,1.94f);
                        break;
                    case Works.ForwardBase:
                        Tent(kit,.601f,.461f,5.351f,6.614f,3.514f,Tile.Canvas);
                        Cabin(kit,-4.117f,1.419f,2.447f,5.266f,2.563f,3);
                        Mast(kit,4.656f,2.691f,6.916f);
                        Pole(kit,-2.981f,-3.173f,5.491f);
                        CommandRoof.Raise(kit,faction);
                        for (int s=-1;s<=1;s+=2)
                        for (int row=0;row<3;row++)
                            Bags(kit,65+row*9+s,new(s*3.715f,.123f+row*.246f,-4.514f),Vector3.right*1.77f,row);
                        break;
                    case Works.Depot:
                        Cabin(kit,3.491f,1.077f,2.392f,5.073f,2.479f,0);
                        Cabin(kit,.845f,1.077f,2.392f,5.073f,2.479f,3);
                        Pole(kit,-3.239f,3.411f,3.951f);
                        for (int i=0;i<3;i++)
                            kit.Block(58+8*i,Tile.Tarp,-2.667f,.23f+.35f*i,1.477f,3.79f-.5f*i,.35f,3.72f-.56f*i);
                        for (int i=0;i<2;i++)
                            kit.Block(83+5*i,Tile.Crate,-1.91f,.47f,-1.126f-1.523f*i,2.18f,.84f,1.19f);
                        break;
                    case Works.Relay:
                        Cabin(kit,1.374f,.239f,2.423f,3.526f,2.478f,0);
                        kit.Block(29,Tile.Concrete,-1.437f,.17f,.456f,1.942f,.337f,1.948f);
                        Mast(kit,-1.437f,.456f,8.893f,true);
                        break;
                    case Works.Bunkhouse:
                        Cabin(kit,-2.13f,0,4.13f,5.48f,2.51f,0);
                        Cabin(kit, 2.13f,0,4.13f,5.48f,2.51f,3);
                        Roof(kit);
                        break;
                }
            }

            // The first 40% can be ground work alone. Cast a strip at a time,
            // bedding the underside into the slope. Stock the skids bottom up;
            // draw down the top layers as frames and sheeting go in.
            static void Grade(Blockwork kit,Blueprint plan)
            {
                // The raised slab sits 15 cm inside each edge of the stakes.
                bool slab=plan?.Type==Works.Bunkhouse;
                var size=plan is { Depth: >0, Ring:false } && plan!=Blueprint.PadBay ? plan.ModelSize : new Vector2(5,5);
                if (slab) size-=new Vector2(.3f,.3f);
                float width=size.x, depth=size.y, top=slab ? .325f : .052f;
                for (int i=0;i<6;i++)
                    kit.Block(3+i*5,top>.1f ? Tile.Concrete : Tile.Gravel,0,top-.25f,depth*(i-2.5f)/6,
                        width-.06f,.5f,depth/6-.015f);
                float k=Mathf.Min(1,width/8);
                for (int s=-1;s<=1;s+=2)
                    kit.Block(14,Tile.Wood,0,top+.069f,-depth*.2f+s*k,1.15f*k,.138f,.19f,74);
                for (int i=0;i<7;i++)
                    kit.Block(15+3*i,i%2==0 ? Tile.Plank : Tile.Steel,.018f*(i%3),top+.205f+i*.131f,-depth*.2f,
                        1.04f*k,.131f,(2.79f-.05f*(i%3))*k,73-4*i);
            }

            // The real frame includes the knee braces and longitudinal members.
            // Set its uprights and paired rafters first, rear to front, then
            // exchange just those timbers for the tied frame in the same place.
            static void Portals(Blockwork kit,float x,float z,float width,float depth,float ridge,int lag)
            {
                float eave=ridge*.723f;
                for (int i=0;i<4;i++)
                for (int s=-1;s<=1;s+=2)
                {
                    float a=x+s*width*.5f, b=z+depth*(.5f-i/3f);
                    int set=Staked-1+i*3+lag;
                    kit.Block(21+i*4+lag,Tile.Concrete,a,.038f,b,.32f,.24f,.32f);
                    // Set the lower sleeves before the stakes come out. Raise
                    // one upright at a time, then tie the pair at the ridge.
                    float joint=eave*.43f;
                    kit.Block(set-6,Tile.Alloy,a,joint*.5f,b,.122f,joint,.122f,Frame);
                    kit.Block(set+(s+1)/2,Tile.Alloy,a,(joint+eave)*.5f,b,.108f,eave-joint,.108f,Frame);
                    kit.Beam(set+2,Tile.Alloy,new(a,eave,b),new(x,ridge,b),.113f,.126f,Frame);
                }
            }

            static void Tent(Blockwork kit,float x,float z,float w,float d,float h,Tile cloth)
            {
                Portals(kit,x,z,w-.17f,d-.175f,h-.12f,0);
                float front=z-d*.5f;
                kit.Block(57,cloth,x,h*.35f,z+d*.5f,.97f*w,h*.7f,.05f);
                for (int s=-1;s<=1;s+=2)
                {
                    for (int i=0;i<4;i++)
                    {
                        int hang=58+i*3+s;
                        float b=z+d*(.375f-i*.25f);
                        var eave=new Vector3(x+s*.484f*w,.69f*h,b);
                        var hip=new Vector3(x+s*.432f*w,.772f*h,b);
                        kit.Beam(hang,cloth,new(x+s*.5f*w,.04f,b),eave,.058f,d*.25f-.01f);
                        kit.Block(hang+3,Tile.Glass,x+s*.497f*w,1.39f,b,.064f,.49f,d*.128f);
                        // Wrap the canvas across the hoops one width at a time.
                        kit.Beam(hang+14,cloth,eave,hip,.05f,d*.25f);
                        kit.Beam(hang+14,cloth,hip,new(x,h,b),.06f,d*.25f);
                        kit.Beam(hang+15,Tile.Web,hip,new(x,h,b),.078f,.053f);
                    }
                    kit.Block(74,cloth,x+s*(w*.24f+.41f),h*.35f,front,w*.48f-.82f,h*.7f,.06f);
                    kit.Beam(88,cloth,new(x+s*w*.432f,.79f*h,z-.151f*d),new(x+s*w*.138f,.95f*h,z-.151f*d),
                        .047f,d*.154f);
                    kit.Block(87,cloth,x,h*.76f,z+s*d*.5f,w*.66f,h*.15f,.054f);
                    kit.Block(89,cloth,x,h*.875f,z+s*d*.5f,w*.32f,h*.08f,.054f);
                }
                kit.Block(91,Tile.Web,x,1.069f,front-.042f,1.744f,2.138f,.127f);
                kit.Block(92,cloth,x,2.15f,front-.11f,1.95f,.16f,.19f);
            }

            static void Cabin(Blockwork kit,float x,float z,float w,float d,float h,int lag)
            {
                Portals(kit,x,z,w-.07f,d-.09f,h-.05f,lag);
                kit.Block(57+lag,Tile.Rib,x,h*.5f,z+d*.5f,w,h,.09f);
                for (int i=0;i<4;i++)
                {
                    float b=z+d*(.375f-i*.25f);
                    for (int s=-1;s<=1;s+=2)
                        kit.Block(59+lag+3*i+s,Tile.Rib,x+s*w*.5f,h*.5f,b,.085f,h,d*.25f-.01f);
                    kit.Block(75+lag+4*i,Tile.Roof,x,h,b,w+.07f,.085f,d*.25f);
                }
                for (int s=-1;s<=1;s+=2)
                {
                    kit.Block(73+lag+s,Tile.Panel,x+s*w*.25f,h*.5f,z-d*.5f,w*.49f,h,.1f);
                    kit.Block(85+lag,Tile.Rib,x+s*w*.5f,h*.81f,z,.115f,.24f,d-.14f);
                }
            }

            static void Roof(Blockwork kit)
            {
                const float depth=6.05f, eave=2.53f, ridge=3.01f;
                for (int i=0;i<6;i++)
                for (int s=-1;s<=1;s+=2)
                {
                    float b=depth*(2.5f-i)/6;
                    kit.Beam(76+i*3+s,Tile.Roof,new(0,ridge,b),new(s*4.5f,eave,b),.14f,depth/6-.012f);
                }
                kit.Block(94,Tile.Steel,0,ridge+.035f,0,.31f,.15f,depth);
            }

            static void Pole(Blockwork kit,float x,float z,float height)
            {
                for (int i=0;i<3;i++)
                    kit.Block(76+6*i,Tile.Alloy,x,(i+.5f)*height/3,z,.085f,height/3,.085f);
            }

            static void Mast(Blockwork kit,float x,float z,float height,bool framed=false)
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
                                kit.Beam(46+s,Tile.Steel,new(x+s*.53f,0,z+t*.53f),new(x+s*a,foot,z+t*a),.092f,.092f,Frame);
                            kit.Beam(set,Tile.Alloy,new(x+s*a,y,z+t*a),new(x+s*b,top,z+t*b),.079f,.079f);
                        }
                        kit.Beam(set+2,Tile.Steel,new(x+s*a,y,z-s*a),new(x-s*b,top,z-s*b),.047f,.047f);
                    }
                }
                kit.Block(92,Tile.Cream,x,height,z,.52f,.31f,.52f);
                kit.Block(94,Tile.Steel,x,height+.52f,z,.06f,1.06f,.06f);
            }

            // The old gun remains live while the crew builds from the back.
            // Keep the walking lane and muzzle clear until the shelter takes over.
            static void EncloseGun(Blockwork kit)
            {
                var plan=Blueprint.Of(Works.Bunker);
                float x=plan.Width*.5f-.35f, depth=plan.Depth-.32f;
                for (int side=-1;side<=1;side+=2)
                {
                    for (int i=0;i<3;i++)
                    {
                        float z=(i-1)*(depth-.24f)*.5f;
                        kit.Block(4+5*i+side,Tile.Concrete,x*side,.1f,z,.4f,.2f,.4f,100);
                        kit.Block(17+5*i+side,Tile.Log,x*side,.84f,z,.18f,1.42f,.18f,100);
                    }
                    kit.Block(33+side,Tile.Wood,x*side,1.62f,0,.21f,.18f,depth,100);
                    for (int i=0;i<4;i++)
                        kit.Block(38+i*4+side,Tile.Earth,(x+.12f)*side,.14f+.28f*i,0,.43f,.28f,depth,100);
                }
                for (int i=0;i<10;i++)
                {
                    float z=depth*((i+.5f)/10-.5f);
                    kit.Block(55+i*3,Tile.Log,0,1.8f,z,2*x+.4f,.18f,depth*.098f,100);
                    kit.Block(84+i,Tile.Sod,0,1.95f,z,2*x+.44f,.12f,depth*.1f,100);
                }
            }

            static void Earthwork(Blockwork kit)
            {
                kit.Block(4,Tile.Earth,0,-.06f,0,3.24f,.2f,2.46f);
                for (int s=-1;s<=1;s+=2)
                {
                    for (int i=0;i<3;i++)
                    {
                        kit.Block(11+4*i+s,Tile.Log,s*1.688f,.568f,1.355f*(1-i),.176f,1.136f,.173f,Frame);
                        kit.Block(23+6*i+s,Tile.Earth,s*1.853f,.178f+.356f*i,.03f,1.22f-.25f*i,.356f,3.68f-.17f*i);
                    }
                    kit.Block(38+s,Tile.Wood,s*1.809f,.503f,0,.168f,1.006f,3.187f,Frame);
                    kit.Block(60+s,Tile.Concrete,s*1.2f,.33f,-1.44f,1.24f,.66f,.62f);
                }
                for (int i=0;i<10;i++)
                    kit.Block(43+i,Tile.Log,0,1.04f,-1.564f+i*.347f,3.78f,.28f,.315f,Frame);
                for (int i=0;i<4;i++)
                    kit.Block(62+3*i,Tile.Earth,0,.137f+.274f*i,1.52f,3.5f,.274f,.55f);
                for (int i=0;i<6;i++)
                    kit.Block(74+3*i,Tile.Sod,0,1.17f,1.49f-.54f*i,4.08f,.11f,.53f);
                kit.Block(93,Tile.Sod,0,1.23f,0,1.02f,.04f,.77f);
            }

            static void Rim(Blockwork kit)
            {
                kit.Block(3,Tile.Earth,0,-.05f,0,3.31f,.2f,3.31f);
                var a=Point(0);
                for (int i=0;i<=8;i++)
                {
                    kit.Block(9+i*4,Tile.Log,a.x,.45f,a.z,.074f,.9f,.074f,Frame);
                    if (i==8) break;
                    var b=Point(i+1);
                    for (int j=0;j<4;j++)
                    {
                        var lift=Vector3.up*(.135f+.271f*j);
                        kit.Beam(44+i+j*14,Tile.Bag,a+lift,b+lift,.26f,.43f);
                    }
                    a=b;
                }
                // Leave the entry open and fit the mount inside the rising
                // parapet. Match the final nest's local +Z firing axis.
                var pivot=new Vector3(0,.998f,.229f);
                kit.Beam(68,Tile.Alloy,new(-.597f,.06f,-.338f),pivot,.12f,.12f);
                kit.Beam(70,Tile.Alloy,new(.597f,.06f,-.338f),pivot,.12f,.12f);
                kit.Beam(72,Tile.Alloy,new(0,.06f,.938f),pivot,.12f,.12f);
                kit.Block(77,Tile.Alloy,0,1.086f,.229f,.22f,.284f,.22f);
                kit.Block(84,Tile.Steel,0,1.296f,.257f,.211f,.253f,.83f);
                kit.Block(91,Tile.Steel,0,1.295f,1.2f,.096f,.096f,1.15f);
                static Vector3 Point(int i) => new Vector3(Mathf.Sin((i-4)*.599f),0,Mathf.Cos((i-4)*.599f))*1.491f;
            }

            static void Bags(Blockwork kit,int on,Vector3 center,Vector3 halfRun,int row,int off=Clad)
            {
                int count=Mathf.Max(1,Mathf.RoundToInt(halfRun.magnitude*2/.72f));
                float stagger=(row%2)*.5f;
                for (int i=0;i<count+stagger;i++)
                {
                    float a=Mathf.Max(0,i-stagger), b=Mathf.Min(count,i+1-stagger);
                    var start=center+halfRun*(2*(a+.01f)/count-1);
                    var end=center+halfRun*(2*(b-.01f)/count-1);
                    kit.Beam(on+i/2,Tile.Bag,start,end,.233f,.42f+.025f*((i+row)%3),off);
                }
            }

            // Art/works.py conversion_mark. The sign root already includes the
            // doorway offset. Import mirrors X, putting the load on positive X.
            static void Entrance(Blockwork kit,string model)
            {
                const float grade=.34f;
                var (width,depth,mark)=model switch
                {
                    "RelaySign" => (1.4f,1.4f,Tile.Alloy),
                    "DepotSign" => (1.28f,.8f,Tile.Hazard),
                    "ClinicSign" => (.9f,.8f,Tile.Aid),
                    _ => (.9f,.8f,Tile.Alloy)
                };
                float x=1.66f+width*.5f, z=-1.54f-depth*.5f;
                kit.Block(21,Tile.Concrete,x,grade-1.8f,z,width,3.6f,depth);
                for (int s=-1;s<=1;s+=2)
                {
                    float post=s*1.5f;
                    kit.Block(9+5*s,Tile.Concrete,post,grade-1.12f,-1.7f,.26f,2.24f,.29f);
                    kit.Block(34+5*s,Tile.Steel,post,1.86f,-1.7f,.128f,3.04f,.128f);
                    kit.Block(53,Tile.Lamp,post,3.47f,-1.995f,.24f,.14f,.07f);
                }

                // The painted top climbs from the lamp rail to the back lip.
                int rail=kit.Points.Count;
                kit.Block(47,Tile.Alloy,0,3.465f,-1.74f,3.36f,.17f,.4f);
                for (int i=rail;i<kit.Points.Count;i++)
                    if (kit.Points[i].z>-1.74f && kit.Points[i].y>3.465f) kit.Points[i]+=Vector3.up*.12f;
                kit.Block(47,Tile.Cream,0,3.465f,-1.95f,3.36f,.17f,.02f);
                var front=new Vector3(0,3.55f,-1.96f);
                var back=new Vector3(0,4.04f,-.98f);
                var rise=back-front;
                var pitch=Quaternion.LookRotation(rise);
                var center=(front+back)*.5f-pitch*Vector3.up*.04f;
                int sheet=kit.Points.Count;
                for (int s=-1;s<=1;s++)
                    kit.Block(53+3*s,s==0 ? mark : Tile.Alloy,center+Vector3.right*(s*1.115f),
                        new(s==0 ? 1.1f : 1.13f,.08f,rise.magnitude),pitch,Clad);
                // Cut the back edge plumb so the underside stops at the lip.
                for (int i=sheet;i<kit.Points.Count;i++)
                    if (kit.Points[i].z>back.z) kit.Points[i]-=rise*((kit.Points[i].z-back.z)/rise.z);

                if (model=="RelaySign")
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
                                kit.Beam(step,Tile.Alloy,new(x+s*a,y,z+t*a),new(x+s*b,top,z+t*b),leg,leg);
                            int side=i%2==0 ? s : -s;
                            kit.Beam(step,Tile.Steel,new(x-s*a,y,z-side*a),new(x-s*b,top,z+side*b),.049f,.051f);
                            kit.Beam(step,Tile.Steel,new(x-side*a,y,z+s*a),new(x+side*b,top,z+s*b),.049f,.051f);
                            kit.Block(step,Tile.Alloy,x+s*a,y,z,.065f,.061f,2*a);
                            kit.Block(step,Tile.Alloy,x,y,z+s*a,2*a,.061f,.065f);
                        }
                    }
                    kit.Block(88,Tile.Alloy,x,5.468f,z,1.44f,.08f,.074f);
                    for (int s=-1;s<=1;s+=2)
                    {
                        kit.Block(88,Tile.Steel,x+s*.227f,5.468f,z,.08f,.074f,.5f);
                        float panel=x+s*.713f;
                        kit.Block(90,Tile.Cream,panel,5.547f,z,.181f,1.587f,.376f);
                        kit.Block(92,Tile.Cream,panel,5.819f,z,.191f,.266f,.39f);
                    }
                    kit.Block(92,Tile.Cream,x,head-.031f,z,.592f,.318f,.592f);
                    kit.Block(94,Tile.Steel,x,head+.595f,z,.07f,.98f,.07f);
                    kit.Block(94,Tile.Red,x,head+1.12f,z,.176f,.208f,.176f);
                }
                else if (model=="DepotSign")
                {
                    // stores() at .48 scale, including the off-centre top case.
                    void Store(int step,Tile tile,float a,float b,float c,float w,float h,float d) =>
                        kit.Block(step,tile,x-a*.48f,grade+b*.48f,z+c*.48f,w*.48f,h*.48f,d*.48f);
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
                        kit.Block(64+20*i,Tile.Cream,x,grade+.16f+i*.4f,z,.77f,.32f,.62f);
                        kit.Block(74+20*i,Tile.Steel,x,grade+.36f+i*.4f,z,.8f,.08f,.65f);
                    }
                }
                else for (int i=0;i<3;i++)
                    kit.Block(64+15*i,Tile.Bag,x,grade+.145f+i*.29f,z,.72f,.29f,.57f);
            }

            // Shore the damaged face, not an arbitrary side of the building.
            // All positions come from the public shell, never its occupants.
            static void Shore(Blockwork kit,Structure house)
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
                    kit.Beam(10+s*4,Tile.Wood,post,post+normal*1.07f,.15f,.19f,100);
                    kit.Beam(24+s*5,Tile.Log,post,post+Vector3.up*height,.16f,.16f,100);
                    kit.Beam(41+s*5,Tile.Wood,post+normal,post+Vector3.up*(height*.93f),.14f,.14f,100);
                }
                if (house.Fortification==0)
                    for (int j=0;j<3;j++) Bags(kit,52+j*5,wall+normal*.22f+Vector3.up*(.123f+.246f*j),along*span,j,100);
                for (int j=0;j<5;j++)
                {
                    var p=wall+normal*.07f+Vector3.up*((j+.5f)*height/5);
                    kit.Beam(69+6*j,Tile.Plank,p-along*span,p+along*span,Mathf.Min(.24f,height/5-.015f),.09f,100);
                }
            }
        }
    }
}
