using Unity.Collections;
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
            readonly float x,pitch,frontZ,sole;
            readonly bool rearDrive;
            // Where the hull stood when this run came off, where its links lie since, and which way the loose end points.
            Pose? dropped;
            Pose[] laid,loop;
            float work,increment,observed,pulled;
            internal bool Fitting => pulled>0;
            int laidOn;
            float way,bend;
            // How far a roller sinks to the ground without a link under it: nothing until the run is off.
            float bare;
            readonly float gap;
            internal float Bare => bare*(1-pulled);
            public readonly float Radius,DriveRadius,Length,Stroke;
            public Transform Belt => shoes[0];
            SkinnedMeshRenderer skin;
            Mesh mesh;
            Transform[] bones;
            readonly Bounds bounds;
            int slot;
            internal bool Skinned => skin is not null || bones!=null;

            public TrackRun(Transform frame,string asset,string side,int count,int links,float pitch,float stroke,float gap)
            {
                this.gap=gap;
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
                rearDrive=drive.localPosition.z>idler.localPosition.z;
                var front=(rearDrive ? idler : drive).localPosition;
                frontZ=front.z;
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
                if (belt.TryGetComponent(out skin)) bounds=skin.localBounds;
                sole=belt.localPosition.y;
                Radius=pins[0].y-sole;
                shoes=new Transform[links];
                shoes[0]=belt;
                for (int i=1;i<shoes.Length;i++) shoes[i]=Part($"Pad{side}{i:00}");
                // The opposite shoe lies on the straight upper return, even on odd runs.
                DriveRadius=shoes[links/2].localPosition.y-front.y;
                Length=pitch*shoes.Length;
            }

            // Disabling a skin leaves its private vertex buffer on the GPU.
            internal void ReleaseSkin(Renderer[] parts)
            {
                if (bones==null)
                {
                    slot=System.Array.IndexOf(parts,skin);
                    mesh=skin.sharedMesh;
                    bones=skin.bones;
                }
                parts[slot]=null;
                skin.enabled=false;
                if (Application.isPlaying) Object.Destroy(skin);
                else Object.DestroyImmediate(skin);
                skin=null;
            }

            internal SkinnedMeshRenderer RestoreSkin(Renderer[] parts,Material[] original)
            {
                skin=Belt.gameObject.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMaterial=original[slot];
                skin.sharedMesh=mesh;
                skin.bones=bones;
                skin.rootBone=frame.parent;
                skin.skinnedMotionVectors=false;
                skin.localBounds=bounds;
                parts[slot]=skin;
                return skin;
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

            // Probe the proposed pose before moving the body. A raised lip between
            // rollers bears on both ends of the span, never on one loose link.
            internal void Ground(Battlefield map,Vector3 origin,Quaternion chassis,float tread,
                bool rough,System.Span<float> levels)
            {
                var across=chassis*Vector3.right;
                var halfTread=across.Ground()*tread;
                var along=chassis*Vector3.forward;
                var start=origin+across*x;
                float Height(float z)
                {
                    var patch=start+along*z;
                    return Footing.Surface(map,patch.Ground(),halfTread)-patch.y-Bare;
                }
                float previous=0;
                for (int i=0;i<wheels.Length;i++)
                {
                    float z=pins[i].z+spans[i];
                    float end=levels[i]=Height(z);
                    // Even level rollers can straddle a crest in the metre grid.
                    if (i>0)
                    {
                        float begin=levels[i-1];
                        int steps=rough ? Mathf.CeilToInt((z-previous)/.08f) : 2;
                        for (int j=1;j<steps;j++)
                        {
                            float t=(float)j/steps,h=Height(Mathf.Lerp(previous,z,t));
                            // Support a crest at both ends. On a slope keep the
                            // higher roller planted and take up the lower arm.
                            if (h<=Mathf.Lerp(begin,end,t)) continue;
                            if (h>=Mathf.Max(begin,end)) begin=end=h;
                            else if (begin<end) begin=(h-end*t)/(1-t);
                            else end=begin+(h-begin)/t;
                        }
                        // A taut run bridges an unloaded station. It cannot
                        // pull two adjacent rollers to opposite travel stops.
                        levels[i-1]=Mathf.Max(begin,end-Stroke);
                        levels[i]=Mathf.Max(end,begin-Stroke);
                    }
                    previous=z;
                }
            }

            internal void Seat(System.ReadOnlySpan<float> travel)
            {
                for (int i=0;i<wheels.Length;i++) Suspend(i,travel[i]);
            }

            // The import merges the rollers into the belt's skin, in the frame of the hull standing on its tracks.
            // So the lowest corner of a roller there is the gap a link used to fill.
            internal static float Gap(SkinnedMeshRenderer belt,string wheel)
            {
                int roller=System.Array.FindIndex(belt.bones,bone=>bone.name==wheel);
                using var data=Mesh.AcquireReadOnlyMeshData(belt.sharedMesh);
                using var corners=new NativeArray<Vector3>(data[0].vertexCount,Allocator.Temp,NativeArrayOptions.UninitializedMemory);
                data[0].GetVertices(corners);
                // Every corner hangs on one bone.
                var weights=belt.sharedMesh.GetAllBoneWeights();
                float gap=float.PositiveInfinity;
                for (int i=0;i<corners.Length;i++)
                    if (weights[i].boneIndex==roller) gap=Mathf.Min(gap,corners[i].y);
                return gap;
            }

            internal void Throw() => bare=gap;

            internal void Refit()
            {
                bare=0;
                dropped=null;
                work=increment=pulled=0;
                if (skin) skin.localBounds=bounds;
            }

            // Leave it on the ground while the crew prepare the straight run between the end wheels.
            // Between service ticks only advance by the work seen in the last interval.
            internal bool TakeUp(float aid,float now)
            {
                if (aid!=work)
                {
                    increment=work>0 ? Mathf.Max(0,aid-work) : 0;
                    observed=now;
                    work=aid;
                }
                float progress=Mathf.Lerp(work,Mathf.Min(1,work+increment),(now-observed)/Skirmish.ServiceInterval);
                float next=Mathf.InverseLerp(-2*frontZ/Length,1,progress);
                if (pulled==next) return false;
                pulled=next;
                return true;
            }

            // The broken run walks off its wheels to the outside and lies flat, from the front idler to well past the
            // tail, over ground the hull has just crossed. It keeps its length: every link lies one pitch from the last.
            internal void Derail(Battlefield map,float tread,bool backing)
            {
                if (!dropped.HasValue)
                {
                    dropped=new Pose(frame.position,frame.rotation);
                    way=backing ? -1 : 1;
                    laid??=new Pose[shoes.Length];
                    // It swings away from the hull where there is room, and else into its lane.
                    foreach (float swing in stackalloc[]{1f,0,-1})
                    {
                        bend=swing;
                        if (Lay(map,tread)) break;
                    }
                }
                else if (laidOn!=map.GroundVersion) Lay(map,tread);
                // A tow must not drag it down the road.
                if (Fitting) ThreadBelt();
                else for (int i=0;i<shoes.Length;i++) shoes[i].SetPositionAndRotation(laid[i].position,laid[i].rotation);
                // Past the tail it would vanish with the hull at the edge of the picture.
                if (!skin) return;
                var box=bounds;
                foreach (int i in stackalloc[]{0,shoes.Length/2,shoes.Length-1}) box.Encapsulate(shoes[i].localPosition);
                skin.localBounds=box;
            }

            // Feed a pitch at a time from the loose end, across the gap, around the actual loop Draw just fitted.
            void ThreadBelt()
            {
                int n=shoes.Length,first=0;
                loop??=new Pose[n];
                var entry=frame.TransformPoint(new Vector3(x,sole,way*frontZ));
                for (int i=0;i<n;i++)
                {
                    loop[i]=new Pose(shoes[i].position,shoes[i].rotation);
                    if ((loop[i].position-entry).sqrMagnitude<(loop[first].position-entry).sqrMagnitude) first=i;
                }
                float gap=Vector3.Distance(laid[0].position,loop[first].position);
                float feed=pulled*(Length+gap);
                for (int i=0;i<n;i++)
                {
                    float s=feed-i*pitch;
                    if (s<0)
                    {
                        float u=-s/pitch;
                        int j=(int)u;
                        Place(laid[j],laid[Mathf.Min(j+1,n-1)],u-j);
                    }
                    else if (s<gap) Place(laid[0],loop[first],s/gap);
                    else
                    {
                        float u=(s-gap)/pitch;
                        int j=(int)u;
                        Place(loop[At(j)],loop[At(j+1)],u-j);
                    }
                    void Place(Pose a,Pose b,float t) => shoes[i].SetPositionAndRotation(
                        Vector3.Lerp(a.position,b.position,t),Quaternion.Slerp(a.rotation,b.rotation,t));
                }
                int At(int offset) => (first+2*n-(int)way*offset)%n;
            }

            bool Lay(Battlefield map,float tread)
            {
                laidOn=map.GroundVersion;
                var hull=dropped.Value;
                float side=Mathf.Sign(x), beside=-2*frontZ;
                var along=(hull.rotation*Vector3.forward).Ground().normalized*way;
                var across=(hull.rotation*Vector3.right).Ground().normalized;
                var at=hull.position.Ground()+across*(x+side*(2*tread+.045f))+along*frontZ;
                bool clear=true;
                for (int i=0;i<laid.Length;i++)
                {
                    laid[i].position=at.World(sole+Footing.Surface(map,at));
                    clear&=map.Routes.Free(at,Travel.Foot);
                    float s=(i+.5f)*pitch;
                    float angle=side*(.5f*bend*Mathf.Max(0,s-beside)/(Length-beside)+.03f*Mathf.Sin(1.7f*s));
                    at+=(along*Mathf.Cos(angle)+across*Mathf.Sin(angle))*pitch;
                }
                var up=hull.rotation*Vector3.up;
                for (int i=0;i<laid.Length;i++)
                {
                    var run=laid[Mathf.Min(i+1,laid.Length-1)].position-laid[Mathf.Max(i-1,0)].position;
                    laid[i].rotation=Quaternion.LookRotation(run*way,up);
                }
                return clear;
            }

            public void Draw(float travel,float roll,float turn,float slack=0)
            {
                drive.localRotation=Quaternion.Euler(turn,0,0);
                var spin=Quaternion.Euler(roll,0,0);
                ref var front=ref path[0];
                front.Hub.x=frontZ;
                foreach (var wheel in wheels) wheel.localRotation=spin;
                // Moving the idler lengthens both the upper return and the
                // final incline. Start from rest so a paused redraw is exact.
                ref var rear=ref path[path.Length-1];
                rear.Hub=new Vector2(-frontZ,front.Hub.y);
                // Add two short wraps and the concave arc tangent to both wheels.
                // Their combined length is span * angle / sin(angle).
                float bend=0,factor=1;
                if (slack>.0005f)
                {
                    float ceiling=front.Hub.y+DriveRadius-Radius-.018f;
                    for (int i=1;i<path.Length-1;i++) slack=Mathf.Min(slack,ceiling-path[i].Hub.y);
                    if (slack>.0005f)
                    {
                        bend=2*Mathf.Atan(slack/-frontZ);
                        factor=bend/Mathf.Sin(bend);
                    }
                }
                for (int i=0;i<3;i++)
                {
                    float error=Length-Measure()-(rear.Hub.x-front.Hub.x)*(factor-1);
                    if (Mathf.Abs(error)<.00001f || i==2) break;
                    if (rearDrive) front.Hub.x-=error/(factor+front.Along.x);
                    else rear.Hub.x+=error/(factor+path[path.Length-2].Along.x);
                }
                var tensioner=rearDrive ? front.Hub : rear.Hub;
                // Both end wheels follow the same pitch circle. A change in
                // return length takes up links at the sliding end of the run.
                float takeup=(rear.Line*factor+2*frontZ)*Mathf.Rad2Deg/DriveRadius;
                idler.SetLocalPositionAndRotation(new Vector3(x,tensioner.y,tensioner.x),
                    Quaternion.Euler(rearDrive ? turn+takeup : turn-takeup,0,0));

                // Start above the front hub. The bind pose puts shoe zero
                // under the hull centre. Follow each tangent and circular wrap.
                // For a rear sprocket the upper return ends at the sliding idler.
                // Keep the link phase locked to the fixed sprocket as that run changes.
                float u=Length*.5f+front.Hub.x+travel;
                if (rearDrive) u-=rear.Line*(factor-1);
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
                    if (bend>0 && i==path.Length-1)
                    {
                        float wrap=r*bend, span=segment.Line*factor;
                        float radius=span/(2*bend)-r;
                        var middle=(front.Hub+rear.Hub)*.5f+Vector2.up*(r-segment.Line*Mathf.Tan(.5f*bend)*.5f);
                        while (left>0)
                        {
                            bool hub=u<wrap || u>span-wrap;
                            float a=hub ? (u<wrap ? u : u-span)/r : (span*.5f-u)/radius;
                            float s=Mathf.Sin(a*.5f),c=Mathf.Cos(a*.5f);
                            var point=hub ? (u<wrap ? rear.Hub : front.Hub)+new Vector2(-2*s*c,1-2*s*s)*r :
                                middle+new Vector2(c,s)*(2*s*radius);
                            Place(point,new Quaternion(-c,0,0,-s));
                        }
                        break;
                    }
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
                static Vector2 Tangent(Vector2 delta,float dr,out float length)
                {
                    float squared=delta.sqrMagnitude;
                    length=Mathf.Sqrt(squared-dr*dr);
                    return (delta*length+Vector2.Perpendicular(delta)*dr)/squared;
                }
                // At a crest the ground supports the shoes from underneath.
                // Reverse the guide circle there, keeping the same contact point.
                path[0].Radius=path[path.Length-1].Radius=DriveRadius;
                path[0].Centre=path[0].Hub;
                path[path.Length-1].Centre=path[path.Length-1].Hub;
                for (int i=1;i<path.Length-1;i++)
                {
                    var a=path[i].Hub-path[i-1].Hub;
                    var b=path[i+1].Hub-path[i].Hub;
                    // At a smaller idler the hub line can turn down while the
                    // actual shoe tangent still climbs. Follow the tangent.
                    if (i==1) a=Tangent(a,DriveRadius-Radius,out _);
                    if (i==path.Length-2) b=Tangent(b,Radius-DriveRadius,out _);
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
                    segment.Along=Tangent(delta,dr,out segment.Line);
                    segment.Angle=i==path.Length-1 ? Mathf.PI : Mathf.Atan2(segment.Along.y,segment.Along.x);
                    length+=segment.Line+segment.Radius*(segment.Angle-angle);
                    angle=segment.Angle;
                }
                return length;
            }
        }
    }
}
