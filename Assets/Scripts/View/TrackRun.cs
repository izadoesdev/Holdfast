using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // One independent run in the longitudinal (Z, Y) plane of the running gear.
        internal sealed class TrackRun
        {
            readonly Transform frame,drive,idler;
            readonly Transform[] arms,wheels,shoes;
            readonly Vector3[] pins;
            readonly float[] spans;
            struct Guide
            {
                public Vector2 Hub,Centre,Along;
                public float Angle,Radius,Line;
            }
            readonly Guide[] path;
            readonly float x,pitch;
            public readonly float Radius,Length,Stroke;
            public Transform Belt => shoes[0];

            public TrackRun(Transform frame,string asset,string side,int count,int links,float pitch,float stroke)
            {
                this.frame=frame;
                var body=frame.parent;
                Transform Part(string name)
                {
                    var part=body.Find(asset+"_"+name+"_Detail");
                    part.SetParent(frame,false);
                    return part;
                }
                this.pitch=pitch;
                Stroke=stroke;
                drive=Part("Drive"+side);
                idler=Part("Idler"+side);
                var front=drive.localPosition;
                x=front.x;
                arms=new Transform[count];
                wheels=new Transform[count];
                pins=new Vector3[count];
                spans=new float[count];
                path=new Guide[count+2];
                path[0].Hub=new Vector2(front.z,front.y);
                for (int i=0;i<count;i++)
                {
                    arms[i]=Part("Arm"+side+i);
                    wheels[i]=Part((side=="L" ? "Roll" : "RollR")+i);
                    pins[i]=arms[i].localPosition;
                    var hub=wheels[i].localPosition;
                    spans[i]=hub.z-pins[i].z;
                    path[i+1].Hub=new Vector2(hub.z,hub.y);
                }
                var belt=Part("Belt"+side);
                Radius=pins[0].y-belt.localPosition.y;
                shoes=new Transform[links];
                shoes[0]=belt;
                for (int i=1;i<shoes.Length;i++) shoes[i]=Part($"Pad{side}{i:00}");
                Length=pitch*shoes.Length;
            }

            internal void Suspend(int i,float lift)
            {
                lift=Mathf.Clamp(lift,-Stroke,Stroke);
                float reach=Mathf.Sqrt(spans[i]*spans[i]-lift*lift);
                arms[i].localRotation=Quaternion.Euler(-Mathf.Atan2(lift,reach)*Mathf.Rad2Deg,0,0);
                var hub=pins[i]+new Vector3(0,lift,reach);
                wheels[i].localPosition=hub;
                path[i+1].Hub=new Vector2(hub.z,hub.y);
            }

            public void Seat(Battlefield map,float tread=0)
            {
                var up=frame.up;
                var halfTread=frame.right.Ground()*tread;
                for (int i=0;i<wheels.Length;i++)
                {
                    var patch=frame.TransformPoint(x,0,pins[i].z+spans[i]);
                    Suspend(i,(Footing.Surface(map,patch.Ground(),halfTread)-patch.y)/up.y);
                }
            }

            public void Draw(float travel,float roll,float turn)
            {
                drive.localRotation=Quaternion.Euler(turn,0,0);
                var spin=Quaternion.Euler(roll,0,0);
                idler.localRotation=spin;
                var front=path[0].Hub;
                foreach (var wheel in wheels) wheel.localRotation=spin;
                // Moving the idler lengthens both the upper return and the
                // final incline. Start from rest so a paused redraw is exact.
                ref var rear=ref path[path.Length-1];
                rear.Hub=new Vector2(-front.x,front.y);
                for (int i=0;i<3;i++)
                {
                    float error=Length-Measure();
                    if (Mathf.Abs(error)<.00001f || i==2) break;
                    rear.Hub.x+=error/(1+path[path.Length-2].Along.x);
                }
                idler.localPosition=new Vector3(x,rear.Hub.y,rear.Hub.x);

                // Start at the top of the drive. The bind pose puts shoe zero
                // under the hull centre. Follow each tangent and circular wrap.
                float u=Length*.5f+front.x+travel;
                int whole=Mathf.FloorToInt(u/pitch);
                u-=whole*pitch;
                int index=(shoes.Length-whole%shoes.Length)%shoes.Length;
                int left=shoes.Length;
                float angle=-Mathf.PI;
                for (int i=0;i<path.Length;i++)
                {
                    ref var segment=ref path[i];
                    float r=segment.Radius;
                    var centre=segment.Centre;
                    float arc=(segment.Angle-angle)*r;
                    while (left>0 && u<arc)
                    {
                        float a=angle+u/r;
                        Place(centre+new Vector2(Mathf.Sin(a),-Mathf.Cos(a))*r,Quaternion.Euler(-a*Mathf.Rad2Deg,0,0));
                    }
                    u-=arc;
                    angle=segment.Angle;
                    var start=centre+Out(segment.Along)*r;
                    var rotation=Quaternion.Euler(-angle*Mathf.Rad2Deg,0,0);
                    while (left>0 && (u<segment.Line || i==path.Length-1)) Place(start+segment.Along*u,rotation);
                    u-=segment.Line;
                }

                static Vector2 Out(Vector2 v) => new Vector2(v.y,-v.x);

                void Place(Vector2 at,Quaternion rotation)
                {
                    shoes[index].SetLocalPositionAndRotation(new Vector3(x,at.y,at.x),rotation);
                    index=(index+1)%shoes.Length;
                    --left;
                    u+=pitch;
                }
            }

            float Measure()
            {
                // At a crest the ground supports the shoes from underneath.
                // Reverse the guide circle there, keeping the same contact point.
                path[0].Radius=path[path.Length-1].Radius=Radius;
                path[0].Centre=path[0].Hub;
                path[path.Length-1].Centre=path[path.Length-1].Hub;
                for (int i=1;i<path.Length-1;i++)
                {
                    var a=path[i].Hub-path[i-1].Hub;
                    var b=path[i+1].Hub-path[i].Hub;
                    bool crest=a.y*b.x>b.y*a.x;
                    path[i].Radius=crest ? -Radius : Radius;
                    path[i].Centre=path[i].Hub;
                    if (crest) path[i].Centre-=Vector2.Perpendicular((a.normalized+b.normalized).normalized)*(2*Radius);
                }
                float length=0, angle=-Mathf.PI;
                for (int i=0;i<path.Length;i++)
                {
                    ref var segment=ref path[i];
                    ref var next=ref path[(i+1)%path.Length];
                    float dr=segment.Radius-next.Radius;
                    var delta=next.Centre-segment.Centre;
                    // Common tangent of two guides with signed radii.
                    float squared=delta.sqrMagnitude;
                    segment.Line=Mathf.Sqrt(squared-dr*dr);
                    segment.Along=(delta*segment.Line+Vector2.Perpendicular(delta)*dr)/squared;
                    segment.Angle=i==path.Length-1 ? Mathf.PI : Mathf.Atan2(segment.Along.y,segment.Along.x);
                    length+=segment.Line+segment.Radius*(segment.Angle-angle);
                    angle=segment.Angle;
                }
                return length;
            }
        }
    }
}
