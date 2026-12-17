using UnityEngine;

namespace Siltline
{
    // Static sections, built during map load with the same timber, steel
    // and shadow pass used by the field works. Dimensions are in metres.
    public sealed partial class Trenchworks
    {
        readonly System.Collections.Generic.List<Mesh> railway=new();

        Transform FinishSection(string name)
        {
            var mesh=new Mesh{name=name};
            Upload(mesh);
            railway.Add(mesh);
            var body=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            body.transform.SetParent(parent,false);
            body.GetComponent<MeshFilter>().sharedMesh=mesh;
            body.GetComponent<MeshRenderer>().sharedMaterial=material;
            positions.Clear(); normals.Clear(); colors.Clear(); grains.Clear(); triangles.Clear();
            return body.transform;
        }

        static readonly Color32 steel=new(24,33,40,255), black=new(8,11,15,255),
            red=new(88,11,7,255), ivory=new(167,132,79,255), gold=new(149,77,18,255),
            frost=new(157,187,218,255), wood=new(46,28,19,255), teal=new(8,36,43,255), glass=new(25,52,67,255);
        Vector3 origin;
        void Box(float a,float b,float c,float w,float h,float d,Color32 color,int grain=2)
            => Block(origin+new Vector3(a,b,c),Vector3.right*(w*.5f),Vector3.up*(h*.5f),Vector3.forward*(d*.5f),color,grain);

        // Wheels, boiler jackets, hoops and circular dials.
        void Drum(Vector3 at,Vector3 axis,float radius,float length,Color32 color,int sides=12,int grain=2)
        {
                var x=Vector3.right;
                var y=Vector3.up;
                var u=axis==y?x:y;
                var v=Vector3.Cross(axis,u);
                var end=axis*(length*.5f);
                var centre=origin+at;
                var prev=u*radius;
                for (int i=1;i<=sides;i++)
                {
                    float angle=2*Mathf.PI*i/sides;
                    var next=(u*Mathf.Cos(angle)+v*Mathf.Sin(angle))*radius;
                    var mid=(prev+next)*.5f;
                    Face(centre+mid,(next-prev)*.5f,end,mid,color,grain);
                    int start=positions.Count;
                    for (int side=-1;side<=1;side+=2)
                    {
                        var cap=centre+side*end;
                        positions.Add(cap); positions.Add(cap+prev); positions.Add(cap+next);
                        for (int k=0;k<3;k++)
                        {
                            normals.Add(axis*side);
                            colors.Add(color);
                            grains.Add(new Vector2(0,grain));
                        }
                        triangles.Add(start); triangles.Add(start+(side<0?2:1)); triangles.Add(start+(side<0?1:2));
                        start+=3;
                    }
                    prev=next;
                }
        }

        void Crossing(RectInt street)
        {
            // Follow the curve at each post so the gates clear the freight road.
            var y=Vector3.up;
            var z=Vector3.forward;
            for (int side=-1;side<=1;side+=2)
            {
                float x=street.center.x-side*(street.width*.5f+1.15f);
                var p=new Vector2(x,Vale.Railway(x).z-side*Vale.CrossingSetback);
                origin=p.World(field.Natural(p));
                Box(0,1.34f,0,.12f,2.88f,.12f,steel);
                Box(0,.33f,0,.48f,.72f,.43f,black);
                for (int stripe=0;stripe<8;stripe++)
                    Box(side*.27f,.8f+stripe*.41f,0,.13f,.41f,.13f,stripe%2==0?red:ivory);
                foreach (int dir in new[]{-1,1})
                {
                    Block(origin+y*2.47f-z*(side*.13f),new Vector3(.57f,.36f*dir,0),
                        new Vector3(-.04f*dir,.066f,0),z*.03f,ivory,2);
                    Drum(new Vector3(.2f*dir,1.74f,0),z,.18f,.26f,black);
                    Drum(new Vector3(.2f*dir,1.74f,-side*.14f),z,.114f,.036f,red);
                }
            }
        }

        void BuildStation()
        {
            var x=Vector3.right;
            var y=Vector3.up;
            var z=Vector3.forward;
            origin=Vector3.zero;
            // Continue into the fog off both map edges. Offset each pair of
            // rail heads perpendicular to the curve to maintain the gauge.
            Vector3 Across(float a)
            {
                return Vector3.Cross(Vale.Railway(a+.25f)-Vale.Railway(a-.25f),y).normalized;
            }
            int sleepers=Mathf.CeilToInt((FieldSize.Standard.Width+2*Battlefield.Border)/.75f);
            for (int i=0;i<sleepers;i++)
            {
                float a=-Battlefield.Border+i*.75f;
                var from=Vale.Railway(a);
                var to=Vale.Railway(a+.75f);
                var along=(to-from)*.5f;
                var across=Across(a);
                var next=Across(a+.75f);
                bool bridge=a>=Vale.WestPier && a<Vale.EastPier;
                bool crossing=!bridge && field.OnRoad(from.Ground());
                if (!bridge)
                    Block(from+along-y*.068f,along*1.08f,y*.091f,across*1.54f,steel,3);
                Block(from,along.normalized*(crossing?.395f:.112f),y*(crossing?.084f:.047f),across*1.28f,
                    i%5==0?black:wood,0);
                for (int side=-1;side<=1;side+=2)
                {
                    var first=from+across*(side*.74f);
                    var last=to+next*(side*.74f);
                    Block((first+last)*.5f+y*.084f,(last-first)*.505f,y*.047f,across*.052f,black,2);
                    Face((first+last)*.5f+y*.133f,(last-first)*.505f,across*.052f,y,
                         new Color32(111,113,109,255),2);
                }
                if (i%64==63 || i==sleepers-1) FinishSection("Frostmill line "+i/64);
            }

            // Riveted through truss. Keep the middle span clear for launches.
            origin=Vale.Railway(Vale.WestPier);
            var masonry=new Color32(73,77,82,255);
            float span=Vale.EastPier-Vale.WestPier;
            Box(span*.5f,-.26f,0,span,.4f,3.7f,wood,0);
            foreach (int pier in new[]{1,6,18,23})
            {
                Box(pier,-2.98f,0,1.32f,5,3.85f,masonry,3);
                Box(pier,-.57f,0,1.68f,.43f,4.12f,steel);
                for (int course=1;course<=5;course++)
                    Box(pier,-.8f-course*.51f,0,1.34f,.047f,3.9f,steel);
            }
            for (int side=-1;side<=1;side+=2)
            {
                float edge=side*1.75f;
                Box(12,-.15f,edge,24,.59f,.23f,teal);
                Box(12,4.95f,edge,24,.28f,.25f,teal);
                Box(12,5.13f,edge,24,.09f,.29f,frost,3);
                for (int bay=0;bay<=8;bay++)
                {
                    float at=bay*3;
                    Box(at,2.44f,edge,.2f,5,.2f,teal);
                    Box(at,.23f,edge,.44f,.49f,.27f,steel);
                    Box(at,4.79f,edge,.43f,.42f,.27f,steel);
                    if (side==1) Box(at,4.95f,0,.19f,.2f,3.54f,teal);
                    if (bay==8) continue;
                    float rise=bay%2==0?2.42f:-2.42f;
                    Block(origin+new Vector3(at+1.5f,2.44f,edge),new Vector3(1.5f,rise,0),
                        new Vector3(-rise,1.5f,0)*.033f,z*.079f,teal,2);
                }
            }
            FinishSection("Alder rail viaduct");

            foreach (var street in Vale.StationCrossings) Crossing(street);
            origin=Vale.Train.World(field.Natural(Vale.Train));
            // Scarlet postal coach with a clerestory and four sprung axles.
            Box(-4.65f,1,0,8.45f,.41f,2.38f,black);
            Box(-4.65f,2.16f,0,8.18f,2.19f,2.47f,red);
            Box(-4.65f,2.57f,0,8.2f,1.04f,2.49f,ivory);
            for (int i=0;i<9;i++)
            {
                float bay=-8.1f+i*.86f;
                Box(bay,2.59f,0,.67f,.78f,2.515f,i%3==0?gold:glass);
                Box(bay,2.77f,0,.68f,.047f,2.53f,wood);
                Box(bay,1.47f,0,.79f,.62f,2.49f,wood);
                Box(bay,1.47f,0,.72f,.55f,2.51f,red);
            }
            for (int side=-1;side<=1;side+=2)
            {
                Box(-8.14f,1.14f,side*1.32f,.95f,.13f,.27f,black);
                Box(-8.14f,.85f,side*1.4f,.95f,.1f,.24f,steel);
                Box(-4.65f,3.14f,side*1.3f,8.44f,.08f,.08f,black);
                Box(1.42f,2.12f,side*1.23f,.83f,.41f,.06f,ivory);
                Box(1.42f,2.12f,side*1.27f,.73f,.32f,.03f,red);
                Box(.46f,2.2f,side*1.28f,.057f,1.4f,.057f,gold);
                Drum(new Vector3(8.72f,1,side*.81f),x,.22f,.47f,steel);
            }
            Box(-4.65f,1.84f,0,8.23f,.055f,2.52f,gold);
            Box(-4.65f,3.34f,0,8.55f,.22f,2.67f,steel);
            Box(-4.65f,3.49f,0,8.61f,.12f,2.72f,frost,3);
            Box(-4.65f,3.63f,0,6.86f,.24f,1.36f,teal);
            Box(-4.65f,3.8f,0,7,.12f,1.55f,frost,3);
            for (int i=0;i<5;i++) Drum(new Vector3(-7.3f+i*1.32f,3.94f,0),y,.14f,.19f,steel);
            for (int i=0;i<4;i++)
                Drum(new Vector3(-8+(i/2)*5.5f+(i%2)*1.12f,.54f,0),z,.425f,1.96f,steel);
            // Tank engine, brass bands, cab, stack and outside connecting rods.
            Box(4.2f,1.13f,0,9,.43f,2.26f,black);
            Box(4.3f,1.39f,0,8.9f,.14f,2.48f,red);
            Box(1.45f,2.52f,0,2.53f,2.32f,2.42f,teal);
            Box(1.42f,2.98f,0,1.77f,.89f,2.45f,glass);
            Box(1.42f,2.98f,0,.11f,.91f,2.47f,ivory);
            Box(1.46f,3.77f,0,2.9f,.19f,2.64f,steel);
            Box(1.46f,3.92f,0,2.95f,.12f,2.68f,frost,3);
            Drum(new Vector3(5.45f,2.34f,0),x,.91f,5.64f,steel,16);
            for (int i=0;i<4;i++) Drum(new Vector3(3+i*1.52f,2.34f,0),x,.933f,.09f,i==3?black:gold,16);
            Drum(new Vector3(8.29f,2.34f,0),x,.74f,.14f,black);
            Drum(new Vector3(8.4f,2.34f,0),x,.22f,.13f,ivory);
            Drum(new Vector3(4.57f,3.34f,0),y,.4f,.6f,gold);
            Drum(new Vector3(7,3.63f,0),y,.31f,1.14f,black);
            Drum(new Vector3(7,4.17f,0),y,.44f,.21f,steel);
            for (int i=0;i<4;i++)
            {
                var hub=new Vector3(1.6f+i*1.83f,.9f,0);
                Drum(hub,z,.78f,2,black,16);
                Drum(hub,z,.65f,2.07f,red,16);
                Drum(hub,z,.2f,2.12f,gold);
            }
            for (int side=-1;side<=1;side+=2)
            {
                Box(4.35f,.72f,1.12f*side,5.72f,.14f,.1f,ivory);
                Box(5.42f,2.04f,side*.96f,5.7f,.07f,.07f,gold);
            }
            // Station canopy, benches, departure board and clock.
            origin=Vale.Platform.World(field.Natural(Vale.Platform));
            Box(0,.32f,0,13,.78f,2.55f,wood,0);
            Box(0,.74f,0,13,.09f,2.59f,frost,3);
            Box(0,.77f,-1.12f,13,.06f,.12f,gold);
            for (int i=-2;i<=2;i++)
            {
                Box(3*i,2.39f,0,.16f,3.48f,.16f,teal);
                Box(3*i,3.99f,0,.19f,.21f,2.75f,teal);
            }
            Box(0,4.18f,0,13.33f,.23f,2.91f,teal);
            Box(0,4.35f,0,13.39f,.14f,2.98f,frost,3);
            for (int i=-5;i<=5;i++) Box(i*1.16f,4.42f,0,.039f,.036f,2.96f,steel);
            Box(-4.5f,2.74f,0,2.4f,1.29f,.12f,black);
            for (int i=0;i<5;i++) Box(-4.7f,3.14f-i*.2f,0,1.53f,.055f,.15f,ivory);
            Drum(new Vector3(0,3.24f,-1.36f),z,.62f,.26f,black,16);
            Drum(new Vector3(0,3.24f,-1.36f),z,.53f,.28f,ivory,16);
            Box(0,3.42f,-1.51f,.06f,.39f,.04f,black);
            Box(.14f,3.24f,-1.51f,.31f,.06f,.04f,black);
            for (int i=0;i<2;i++)
            {
                Box(1.5f+i*3,1.21f,0,2,.13f,.58f,wood,0);
                for (int side=-1;side<=1;side+=2) Box(1.5f+i*3+side*.72f,1,0,.12f,.45f,.42f,steel);
            }

            // Water supply for the line: cross-braced legs, banded tank,
            // snow cap and a maintenance ladder facing the main street.
            origin=Vale.Tower.World(field.Natural(Vale.Tower));
            for (int i=0;i<4;i++)
            {
                var rot=Quaternion.Euler(0,90*i,0);
                Box((rot*(x+z)).x*1.32f,3.12f,(rot*(x+z)).z*1.32f,.33f,7,.33f,wood,0);
                for (int j=0;j<2;j++)
                {
                    var axis=new Vector3(1.32f,j==0?1.48f:-1.48f,0);
                    Block(origin+y*3+rot*z*1.32f,rot*axis,rot*new Vector3(-axis.y,axis.x,0)*.052f,rot*z*.075f,wood,0);
                }
            }
            Box(0,6.23f,0,4.48f,.3f,4.48f,steel);
            Drum(y*8.27f,y,2.08f,3.84f,red,20);
            for (int i=0;i<5;i++) Drum(y*(6.57f+.85f*i),y,2.13f,.12f,steel,20);
            Drum(y*10.25f,y,2.37f,.28f,teal,20);
            for (int i=0;i<20;i++)
            {
                var a=Quaternion.Euler(0,18*i,0)*x;
                var b=Quaternion.Euler(0,18*(i+1),0)*x;
                Panel(origin+y*10.4f+a*2.44f,origin+y*10.4f+b*2.44f,
                    origin+y*11.52f+b*.19f,origin+y*11.52f+a*.19f,frost,new Vector2(0,3),new Vector2(1,3));
            }
            Drum(y*11.57f,y,.22f,.2f,steel);
            for (int side=-1;side<=1;side+=2) Box(side*.34f,5.24f,-2.24f,.08f,10.6f,.08f,steel);
            for (int i=0;i<25;i++) Box(0,.46f+i*.4f,-2.24f,.68f,.055f,.06f,steel);

            FinishSection("Frostmill station");
            BuildBlocks();
            BuildHarbor();
            BuildLift();
        }
    }
}
