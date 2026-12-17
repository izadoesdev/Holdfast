using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One segment in the building's mirrored model frame. The closest solid
    // wins even when the map lists a farther house or the far wall first.
    internal struct ShotPath
    {
        internal Structure Wall;
        internal Vector3 Normal, Point, Bend;
        internal bool Anchored;
        float time;
        Vector3 start, delta;

        internal static Vector3 Arc(Vector3 travel) =>
            Vector3.up*(4*Mathf.Min(1.65f,travel.magnitude*.06f))-.36f*travel;

        internal static Vector3 At(Vector3 from,Vector3 to,Vector3 bend,float t) =>
            Vector3.LerpUnclamped(from,to,t)+bend*(t*(1-t));

        void Trim(Vector3 from,float t)
        {
            Anchored=true;
            Point=At(from,Point,Bend,t);
            // Reparameterize just the flown portion, without a second lift.
            Bend*=t*t;
        }

        internal static bool Crosses(Battlefield map,Structure building,Vector3 start,Vector3 end,bool rocket=false)
        {
            var path=new ShotPath { time=1, Bend=rocket ? Arc(end-start) : default };
            path.Trace(map,building,start,end);
            return path.Wall!=null;
        }

        internal static float PoseRadiusSquared(Structure b) => (b.Half+Vector2.one*2).sqrMagnitude;

        internal static ShotPath First(Battlefield map,Vector3 from,Vector3 to,bool rocket=false) =>
            First(map,from,to,rocket,map.ShotCandidates(from.Ground(),to.Ground()));

        internal static ShotPath First(Battlefield map,Vector3 from,Vector3 to,bool rocket,List<Structure> candidates)
        {
            var path=new ShotPath { time=1, Point=to, Bend=rocket ? Arc(to-from) : default };
            var a=from.Ground();
            var d=to.Ground()-a;
            float inverse=1/Mathf.Max(d.sqrMagnitude,.000001f);
            foreach (var b in candidates)
            {
                var off=b.Center-a;
                var near=off-d*Mathf.Clamp01(Vector2.Dot(off,d)*inverse);
                // A posed barrel or moving hull can shift a clear line into a corner.
                if (near.sqrMagnitude<PoseRadiusSquared(b)) path.Anchored=true;
                if (near.sqrMagnitude>(b.Half+Vector2.one*.1f).sqrMagnitude) continue;
                path.Trace(map,b,from,to);
            }
            if (path.Wall!=null) path.Trim(from,path.time);
            return path;
        }

        // A miss at a window can emerge over open ground, or leave the map
        // without landing. Only follow it as far as the first wall.
        internal bool Passed(Battlefield map,Vector3 from)
        {
            float span=(Point-from).Ground().magnitude+Bend.Ground().magnitude;
            int steps=Mathf.Max(1,Mathf.CeilToInt(span*2));
            for (int i=1;i<=steps;i++)
            {
                var p=At(from,Point,Bend,(float)i/steps);
                bool outside=!map.Size.Inside(p.Ground());
                if (!outside && p.y>map.Elevation(p.Ground())) continue;
                float lo=(i-1f)/steps, hi=(float)i/steps;
                for (int n=0;n<7;n++)
                {
                    float t=(lo+hi)*.5f;
                    var q=At(from,Point,Bend,t);
                    bool offMap=!map.Size.Inside(q.Ground());
                    if (!offMap && q.y>map.Elevation(q.Ground())) lo=t;
                    else { hi=t; outside=offMap; }
                }
                Trim(from,lo);
                Wall=null;
                Normal=default;
                return outside;
            }
            return Wall==null;
        }

        void Trace(Battlefield map,Structure b,Vector3 from,Vector3 to)
        {
            if (b.Model=="Outpost") return; // Open trench ring.
            float ground=map.Natural(b.Center);
            start=b.ToLocal(from.Ground()).World(from.y-ground);
            delta=b.ToLocal(to.Ground()).World(to.y-ground)-start;
            var h=b.Half;
            if (b.Collapsed || !b.CanAdapt)
            {
                float top=b.Collapsed ? 1.1f : b.Model=="Ruin" ? 2 : b.Model=="MGNest" ? 1.08f : 1.3f;
                // The bunker gun sockets protrude beyond the 1.795 m front wall.
                float front=!b.Collapsed && b.Model=="Bunker" ? 1.795f*Blueprint.ModelScale(b.Model) : h.y;
                Box(b,-h.x,-1,-h.y,h.x,top,front);
                return;
            }

            var shell=Architecture.Shell(b.Model);
            if (shell==null)
            {
                Box(b,-h.x,-1,-h.y,h.x,b.WallHeight,h.y);
                return;
            }
            Blocks(b,b.Damaged ? shell.damaged : shell.intact);
            Blocks(b,shell.floors);
            Blocks(b,shell.rooms);
            if (b.Fortification>0) Blocks(b,shell.bags);
            if (b.Fortification>=Structure.Fortified) Blocks(b,shell.boards);
            if (b.DoorRemains)
            {
                // EntryDoor: the sliding leaves have a firing sash in each half.
                float w=b.DoorHalfWidth, z=-h.y, y=b.Floor;
                if (b.HasPorch) Box(b,-w,y,z,w,y+b.DoorHeight,z+.06f);
                else
                {
                    Box(b,-w,y,z,w,y+.88f,z+.06f);
                    Box(b,-w,y+1.78f,z,w,y+b.DoorHeight,z+.06f);
                    for (int side=-1;side<=1;side+=2)
                    {
                        float x=b.DoorSashX*side;
                        Box(b,side<0 ? -w : 0,y+.88f,z,x-.35f,y+1.78f,z+.06f);
                        Box(b,x+.35f,y+.88f,z,side<0 ? 0 : w,y+1.78f,z+.06f);
                    }
                }
            }
            if (!b.RoofRemains) return;
            float roof=b.Floor+b.Overhead;
            float eaves=b.Plan?.top ?? (b.TwoStorey ? 5.75f : b.Model=="Barn" ? 3.4285f : 3.83f);
            Box(b,-h.x,eaves,-h.y,h.x,roof,h.y);
            if (!b.HasTerrace) return;
            for (int side=-1;side<=1;side+=2)
            {
                float loss=b.Damaged && side<0 ? (b.Plan!=null ? 1.46f : 1.34f) : 0;
                Box(b,-h.x,roof,side<0 ? -h.y : h.y-.21f,h.x-loss,roof+.86f,side<0 ? -h.y+.21f : h.y);
                Box(b,side<0 ? h.x-.21f : -h.x,roof,-h.y+loss,side<0 ? h.x : -h.x+.21f,roof+.86f,h.y);
            }
        }

        void Blocks(Structure b,float[] blocks)
        {
            for (int i=0;i<blocks.Length;i+=6)
                Box(b,blocks[i],blocks[i+1],blocks[i+2],blocks[i+3],blocks[i+4],blocks[i+5]);
        }

        static bool Clip(float a,float d,float low,float high,int axis,ref float enter,ref float leave,ref int face)
        {
            if (Mathf.Abs(d)<.000001f) return a>=low && a<=high;
            float near=(low-a)/d, far=(high-a)/d;
            if (near>far) (near,far)=(far,near);
            if (near>=enter) { enter=near; face=axis; }
            leave=Mathf.Min(leave,far);
            return enter<=leave;
        }

        void Box(Structure b,float x0,float y0,float z0,float x1,float y1,float z1)
        {
            float enter=0, leave=1;
            int face=-1;
            if (!Clip(start.x,delta.x,x0,x1,0,ref enter,ref leave,ref face) ||
                !Clip(start.z,delta.z,z0,z1,2,ref enter,ref leave,ref face)) return;
            if (Bend==default)
            {
                if (!Clip(start.y,delta.y,y0,y1,1,ref enter,ref leave,ref face)) return;
            }
            else
            {
                // Horizontal progress is t*(.64+.36*t). Solve for the time
                // inside this footprint, then check both sides of the apex.
                static float Clock(float u) => 2*u/(.64f+Mathf.Sqrt(.64f*.64f+1.44f*u));
                enter=Clock(enter);
                leave=Clock(leave);
                float rise=delta.y+Bend.y;
                float height=start.y+enter*(rise-enter*Bend.y);
                if (height<y0 || height>y1)
                {
                    float gap=(height<y0 ? y0 : y1)-start.y;
                    float disc=rise*rise-4*Bend.y*gap;
                    if (disc<0) return;
                    float root=Mathf.Sqrt(disc)*(height<y0 ? 1 : -1);
                    float t=Mathf.Abs(rise+root)>Mathf.Abs(rise-root) ? 2*gap/(rise+root) : (rise-root)/(2*Bend.y);
                    if (!(t>=enter && t<=leave)) return;
                    enter=t;
                    face=1;
                }
            }
            // Equal-time contacts keep original map order across cell boundaries.
            if (enter>time || leave<=0 || enter==time && Wall!=null && Wall.Id<=b.Id) return;
            time=enter;
            Wall=b;
            if (face<0) Normal=-(b.ToWorld(delta.Ground())-b.Center).World(delta.y).normalized;
            else if (face==1) Normal=Vector3.down*Mathf.Sign(delta.y+Bend.y*(1-2*enter));
            else
            {
                var axis=face==0 ? Vector2.right : Vector2.up;
                Normal=(b.ToWorld(axis)-b.Center).normalized.World(0)*-Mathf.Sign(delta[face]);
            }
        }
    }
}
