using UnityEngine;

namespace Siltline
{
    public sealed partial class Trenchworks
    {
        const float RopeHeight=10.6f, SupportHeight=12.8f, TrackOffset=2.04f, RopeRadius=.038f;
        const float CabinLength=2.89f, CabinWidth=1.97f, CabinDrop=3.685f, CabinBase=.15f;
        const float GripRadius=.16f, PinDrop=GripRadius+RopeRadius, MaxLean=2.5f;
        const float TerminalBack=2.74f, RollerSpacing=.62f;
        Vector3 valley, summit;
        (Transform grip,Transform body) uphill, downhill;
        AnimationCurve cableX;
        float cableSag, cableLength, carTime=-1;

        // One parabola through all three supports keeps the pitch continuous over the tower.
        Vector3 CablePoint(float x,int side,out Quaternion pitch)
        {
            float t=Mathf.InverseLerp(valley.x,summit.x,x);
            var p=Vector3.Lerp(valley,summit,t);
            p.y-=cableSag*t*(1-t);
            p.z+=side*TrackOffset;
            var tangent=summit-valley;
            tangent.y+=cableSag*(2*t-1);
            pitch=Quaternion.FromToRotation(Vector3.right,tangent);
            return p;
        }

        // Build both tracks from the same cross sections and measure the run between stops.
        void Cables()
        {
            const int sides=6, stride=2*sides;
            int first=positions.Count;
            void Ring(Vector3 at,Vector3 up)
            {
                int start=positions.Count;
                for (int i=0;i<sides;i++)
                {
                    float angle=i*(2*Mathf.PI/sides);
                    var normal=up*Mathf.Cos(angle)+Vector3.forward*Mathf.Sin(angle);
                    positions.Add(at+normal*RopeRadius);
                    normals.Add(normal);
                    colors.Add(black);
                    grains.Add(new Vector2(0,2));
                }
                if (start<first+stride) return;
                for (int i=0;i<sides;i++)
                {
                    int a=start+i,b=start+(i+1)%sides;
                    Quad(a-stride,b-stride,b,a,normals[a]);
                }
            }
            cableX=new AnimationCurve();
            cableLength=0;
            var previous=valley;
            void Pair(float x,float tail=0)
            {
                var at=CablePoint(x,0,out var pitch);
                var along=pitch*Vector3.right;
                var up=pitch*Vector3.up;
                if (tail==0)
                {
                    // The unit tangent gives dx per metre of rope, including over the saddle.
                    cableLength+=Vector3.Distance(previous,at);
                    cableX.AddKey(new Keyframe(cableLength,x,along.x,along.x));
                    previous=at;
                }
                else at+=along*(tail/along.x);
                Ring(at-Vector3.forward*TrackOffset,up);
                Ring(at+Vector3.forward*TrackOffset,up);
            }
            // Carry the tangent past each parked grip into the rear wall.
            Pair(valley.x,-TerminalBack);
            for (float x=valley.x;x<=summit.x;x++)
            {
                if (x==Vale.LiftTower.x) Pair(x-RollerSpacing);
                Pair(x);
                if (x==Vale.LiftTower.x) Pair(x+RollerSpacing);
            }
            Pair(summit.x,TerminalBack);
        }

        // Hang each roller from its own axle height, including on the sloping saddle.
        void Sheave(float x,int side,float radius,float beam,Color32 paint)
        {
            var contact=CablePoint(origin.x+x,side,out var pitch)-origin;
            var axle=contact+pitch*Vector3.up*(radius+RopeRadius);
            // Turn a rim vertex onto the rope so a flat of the drum cannot leave a gap.
            int first=positions.Count;
            Drum(axle,Vector3.forward,radius,.26f,paint);
            var centre=origin+axle;
            for (int i=first;i<positions.Count;i++)
            {
                positions[i]=centre+pitch*(positions[i]-centre);
                normals[i]=pitch*normals[i];
            }
            Box(axle.x,(beam+axle.y)*.5f,axle.z-side*.165f,.15f,beam-axle.y,.12f,steel);
        }

        void BuildLift()
        {
            valley=Vale.LowerLift.World(field.Natural(Vale.LowerLift)+RopeHeight);
            summit=Vale.UpperLift.World(field.Natural(Vale.UpperLift)+RopeHeight);
            var saddle=Vale.LiftTower.World(field.Natural(Vale.LiftTower)+SupportHeight);
            float tower=Mathf.InverseLerp(valley.x,summit.x,saddle.x);
            cableSag=(Mathf.Lerp(valley.y,summit.y,tower)-saddle.y)/(tower*(1-tower));
            Debug.Assert((CablePoint(saddle.x,0,out _)-saddle).sqrMagnitude<.000001f);
            Terminal(valley,1,teal);
            Terminal(summit,-1,oxide);
            origin=saddle;
            Box(0,-SupportHeight,0,2,1.5f,2,steel);
            Box(0,.12f,0,1.29f,1.47f,1.29f,teal);
            Box(0,.93f,0,.52f,.32f,5.56f,steel);
            const float leg=.58f, post=.15f;
            for (int s=-1;s<=1;s+=2)
            {
                for (int d=-1;d<=1;d+=2)
                    Box(leg*s,-6.46f,d*leg,post,12.32f,post,steel);
                for (int j=0;j<8;j++)
                {
                    float h=-12.19f+j*1.46f;
                    float w=j%2==0?leg:-leg;
                    Spar(new Vector3(w,h,s*leg),new Vector3(-w,h+1.46f,s*leg),.051f,teal);
                    Spar(new Vector3(s*leg,h,w),new Vector3(s*leg,h+1.46f,-w),.051f,teal);
                }
                const float beam=.88f;
                Box(0,beam,s*TrackOffset,2.35f,.22f,1.03f,gold);
                for (int k=-1;k<=1;k++) Sheave(k*RollerSpacing,s,.245f,beam,black);
            }
            for (int k=0;k<32;k++) Box(0,-12+k*.36f,-leg-post*.5f,2*leg,.05f,.07f,ivory);
            origin=Vector3.zero;
            Cables();
            FinishSection("East ridge · lift cables");
            uphill=Cabin("Ridge car 1",red,1);
            downhill=Cabin("Ridge car 2",gold,2);
            LiftTime(0);
        }

        void Terminal(Vector3 anchor,int direction,Color32 paint)
        {
            origin=anchor;
            const float halfLength=3.5f, clearance=.1f, halfBay=CabinWidth*.5f+clearance, wall=1.25f;
            const float halfWidth=4, wing=halfWidth-TrackOffset-halfBay;
            // Only the pin follows the rope pitch. Board at the top of the level cabin base.
            CablePoint(anchor.x,0,out var parked);
            float boarding=CabinBase-CabinDrop+PinDrop*(1-(parked*Vector3.up).y);
            // Bound both ends of a swinging cabin, including the pin's sideways reach.
            float lean=Mathf.Sin(MaxLean*Mathf.Deg2Rad);
            float reach=PinDrop+CabinLength*.5f+(CabinDrop-PinDrop)*lean;
            Debug.Assert(reach+clearance<TerminalBack-wall*.5f,"Swinging cabin reaches the back wall");
            float approach=anchor.x+direction*(halfLength+reach);
            float well=-CabinDrop-CabinLength*.5f*lean-clearance+Mathf.Min(0,CablePoint(approach,0,out _).y-anchor.y);
            void Platform(float z,float width,float top,float overhang=0)
            {
                const float bottom=-10.675f, planks=.22f;
                Box(0,(bottom+top-planks)*.5f,z-Mathf.Sign(z)*overhang*.5f,6.74f,top-planks-bottom,width-overhang,paint,0);
                Box(0,top-planks*.5f,z,2*halfLength,planks,width,wood,0);
            }
            Platform(0,2*(TrackOffset-halfBay),boarding);
            Box(0,-9.98f,0,6.94f,1.42f,7.98f,steel);
            const float lintel=.835f, roof=1.61f, run=2.24f, pitch=.75f/run;
            Box(-direction*TerminalBack,(well+lintel)*.5f,0,wall,lintel-well,7.81f,paint,0);
            Box(-direction*TerminalBack,(lintel+roof)*.5f,0,wall,roof-lintel,2*run,paint,0);
            for (int side=-1;side<=1;side+=2)
            {
                Platform(side*TrackOffset,2*halfBay,well);
                Platform(side*(halfWidth-wing*.5f),wing,boarding,.075f);
                for (int i=-3;i<=3;i++)
                {
                    Box(i,-6.62f,side*3.94f,.84f,1.83f,.12f,i%3==0?gold:glass);
                    Box(i,-6.66f,side*4.02f,.88f,.064f,.047f,ivory);
                    Box(i,-8.5f,side*3.96f,.78f,1.35f,.08f,wood,0);
                }
                for (int i=-1;i<=1;i++) Box(i*3.28f,-1.59f,side*3.83f,.2f,4.85f,.22f,wood,0);
                for (int j=0;j<2;j++) Box(0,boarding+.36f+j*.54f,side*3.83f,6.92f,.09f,.11f,ivory);
                Box(0,.7f,side*3.93f,7.4f,.37f,.23f,paint);
                Box(0,boarding-.33f,side*3.91f,7.27f,.23f,.36f,ivory);
                Box(side*3.4f,-9.21f,0,.12f,2.86f,2.43f,wood);
                Box(side*3.51f,-7.66f,0,.89f,.15f,3.01f,frost,3);
                var slope=new Vector3(0,-pitch*run,side*run);
                var normal=new Vector3(0,1,side*pitch).normalized;
                var centre=origin+new Vector3(0,roof,side*run);
                Block(centre,Vector3.right*3.94f,slope,normal*.16f,steel,2);
                Block(centre+normal*.21f,Vector3.right*3.99f,slope,normal*.101f,frost,3);
                Sheave(0,side,.32f,roof+pitch*(run-TrackOffset),steel);
            }
            Box(0,2.59f,0,8,.17f,.19f,paint);
            Box(-1.42f,2.27f,2.94f,.57f,2.4f,.56f,wood);
            Box(-1.42f,3.51f,2.94f,.71f,.18f,.67f,steel);
            FinishSection(direction>0?"East ridge · valley stop":"East ridge · summit stop");
        }

        (Transform grip,Transform body) Cabin(string name,Color32 paint,int number)
        {
            origin=Vector3.zero;
            var pin=Vector3.down*PinDrop;
            Drum(pin,Vector3.forward,GripRadius,.22f,steel);
            var grip=FinishSection(name);
            origin=-pin;
            for (int side=-1;side<=1;side+=2)
                Spar(pin,new Vector3(side*.34f,-1.29f,0),.055f,black);
            Box(0,-1.34f,0,CabinLength,.17f,CabinWidth,frost,3);
            Box(0,-1.49f,0,2.84f,.18f,1.92f,paint);
            Box(0,-2.15f,0,2.68f,1.19f,1.79f,glass);
            Box(0,-3.14f,0,2.74f,.85f,1.83f,paint);
            Box(0,-2.73f,0,2.8f,.1f,1.87f,ivory);
            Box(0,-CabinDrop+CabinBase*.5f,0,2.66f,CabinBase,1.77f,black);
            for (int i=-2;i<=2;i++) Box(i*.66f,-2.12f,0,.068f,1.18f,1.83f,paint);
            Box(0,-2.12f,0,2.71f,1.18f,.068f,paint);
            for (int i=0;i<number;i++) Box(.14f*i,-3.15f,0,.081f,.4f,1.86f,ivory);
            var body=FinishSection(name+" cabin");
            origin=Vector3.zero;
            body.SetParent(grip,false);
            body.localPosition=pin;
            return (grip,body);
        }

        void HangCabin((Transform grip,Transform body) car,float x,int side,Quaternion swing)
        {
            var point=CablePoint(x,side,out var pitch);
            car.grip.SetLocalPositionAndRotation(point,pitch);
            car.body.localRotation=Quaternion.Inverse(pitch)*swing;
            Debug.Assert((car.body.position-parent.TransformPoint(point-pitch*Vector3.up*PinDrop)).sqrMagnitude<.000001f,
                "Cabin swing pulled the grip pin off the cable normal");
        }

        internal void LiftTime(float time)
        {
            const float trip=20, ramp=3, dwell=4;
            float t=Mathf.Clamp(Mathf.PingPong(time,trip+dwell)-dwell*.5f,0,trip);
            if (t==carTime) return;
            carTime=t;

            // Reversing time flips velocity but keeps the same acceleration and lean.
            float edge=Mathf.Min(t,trip-t);
            float travel=edge-ramp*.5f, lean=0;
            if (edge<ramp)
            {
                float u=edge/ramp;
                travel=ramp*u*u*u*u*(2.5f+u*(u-3));
                float acceleration=4*u*(1-u);
                lean=MaxLean*acceleration*acceleration;
            }
            float progress=travel/(trip-ramp);
            if (t>trip*.5f) { progress=1-progress; lean=-lean; }
            var swing=lean==0 ? Quaternion.identity : Quaternion.AngleAxis(lean,Vector3.forward);
            float metres=cableLength*progress;
            HangCabin(uphill,cableX.Evaluate(metres),-1,Quaternion.Inverse(swing));
            HangCabin(downhill,cableX.Evaluate(cableLength-metres),1,swing);
        }
    }
}
