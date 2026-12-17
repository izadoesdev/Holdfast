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
        internal const float BunkerBack=1.68f, BunkerFace=1.795f;
        internal Person Contact;
        internal bool Anchored, Ground, Outside;
        internal bool Hull => Contact!=null && !Contact.Team.Stats.Human;
        internal bool Blocked => Wall!=null || Ground;
        internal bool Passed => !Blocked && Contact==null;
        internal float Time;
        float after;
        Vector3 start, delta;

        internal static Vector3 Arc(Vector3 travel) =>
            Vector3.up*(4*Mathf.Min(1.65f,travel.magnitude*.06f))-.36f*travel;

        internal static Vector3 At(Vector3 from,Vector3 to,Vector3 bend,float t) =>
            Vector3.LerpUnclamped(from,to,t)+bend*(t*(1-t));

        internal static float Clock(float u,float acceleration=.36f)
        {
            float initial=1-acceleration;
            return 2*u/(initial+Mathf.Sqrt(initial*initial+4*acceleration*u));
        }

        void Trim(Vector3 from,float t)
        {
            Anchored=true;
            Point=At(from,Point,Bend,t);
            // Reparameterize just the flown portion, without a second lift.
            Bend*=t*t;
        }

        internal static bool Crosses(Battlefield map,Structure building,Vector3 start,Vector3 end,bool rocket=false)
        {
            var path=new ShotPath { Time=1, Bend=rocket ? Arc(end-start) : default };
            path.Trace(map,building,start,end);
            return path.Wall!=null;
        }

        internal static bool Crosses(Battlefield map,Person vehicle,Vector3 start,Vector3 end,out float time)
        {
            var path=new ShotPath { Time=1 };
            path.CheckHull(map,vehicle,start,end);
            time=path.Time;
            return path.Hull;
        }

        internal static float PoseRadiusSquared(Structure b) => (b.Half+Vector2.one*2).sqrMagnitude;

        internal static ShotPath Toss(Battlefield map,Vector3 from,Vector3 to,Vector3 bend,
            List<Structure> candidates=null,List<Person> hulls=null)
        {
            var path=new ShotPath { Time=1, Point=to, Bend=bend };
            if (hulls!=null)
                foreach (var vehicle in hulls) path.CheckHull(map,vehicle,from,to);
            path.Find(map,from,to,candidates ?? map.ShotCandidates(from.Ground(),to.Ground()),from,to);
            return path;
        }

        internal static ShotPath First(Battlefield map,Vector3 from,Vector3 to,bool rocket=false,List<Structure> candidates=null) =>
            Toss(map,from,to,rocket ? Arc(to-from) : default,candidates);

        // Keep the launch curve. Only the part ahead of the round can hit a
        // rebuilt wall. A vacated aim point can be passed on that same curve.
        internal static ShotPath Remaining(Battlefield map,Vector3 from,Vector3 aim,bool rocket,
            float after,float range,Skirmish game=null,Person shooter=null,Person target=null,bool checkTarget=false)
        {
            var travel=aim-from;
            float end=Mathf.Max(1,range/Mathf.Max(.01f,travel.magnitude));
            var path=new ShotPath { after=after, Time=rocket ? Clock(end) : end,
                Point=aim, Bend=rocket ? Arc(travel) : default };
            if (checkTarget)
            {
                if (target.Team.Stats.Human) path.CheckBody(map,target,from,aim);
                else path.CheckHull(map,target,from,aim);
            }
            var a=At(from,aim,path.Bend,after);
            var b=At(from,aim,path.Bend,path.Time);
            // The accuracy roll already decided a miss on the intended target.
            // Other chassis can physically intercept either a hit or a miss.
            if (game!=null)
                foreach (var vehicle in game.ShotHulls(a.Ground(),b.Ground()))
                    if (vehicle!=shooter && vehicle!=target) path.CheckHull(map,vehicle,from,aim);
            if (path.Hull) b=At(from,aim,path.Bend,path.Time);
            path.Find(map,from,aim,map.ShotCandidates(a.Ground(),b.Ground()),a,b);
            return path;
        }

        void Find(Battlefield map,Vector3 from,Vector3 to,List<Structure> candidates,Vector3 begin,Vector3 end)
        {
            var a=begin.Ground();
            var d=end.Ground()-a;
            float inverse=1/Mathf.Max(d.sqrMagnitude,.000001f);
            foreach (var b in candidates)
            {
                var off=b.Center-a;
                var near=off-d*Mathf.Clamp01(Vector2.Dot(off,d)*inverse);
                // A posed barrel or moving hull can shift a clear line into a corner.
                if (near.sqrMagnitude<PoseRadiusSquared(b)) Anchored=true;
                if (near.sqrMagnitude>(b.Half+Vector2.one*.1f).sqrMagnitude) continue;
                Trace(map,b,from,to);
            }
            foreach (var bag in map.Sandbags)
            {
                var off=bag.at-a;
                var near=off-d*Mathf.Clamp01(Vector2.Dot(off,d)*inverse);
                if (near.sqrMagnitude>(bag.half+2)*(bag.half+2)) continue;
                Anchored=true;
                if (!OrientedBox(from,to,bag.at,bag.axis,bag.ground,bag.half,.228f,Battlefield.BagHeight)) continue;
                Ground=true;
                Wall=null;
                Contact=null;
            }
            if (Surface(map,from,to,after,Time,begin,At(from,to,Bend,Time)))
            {
                Ground=!Outside;
                Wall=null;
                Contact=null;
                Normal=Outside ? default : Vector3.up;
            }
            if (Blocked || Outside || Time!=1) Trim(from,Time);
        }

        // Arcs are above their chords. Skip every clear interval, splitting
        // only a possible contact, in flight order, down to a millimetre.
        bool Surface(Battlefield map,Vector3 from,Vector3 to,float lo,float hi,Vector3 a,Vector3 b)
        {
            bool inside=map.Size.Inside(a.Ground()), exits=!map.Size.Inside(b.Ground());
            if (inside && !exits && map.AboveGround(a,b)) return false;
            if (!inside && exits && (Mathf.Max(a.x,b.x)<0 || Mathf.Min(a.x,b.x)>=map.Width ||
                Mathf.Max(a.z,b.z)<0 || Mathf.Min(a.z,b.z)>=map.Height)) return false;
            float mid=(lo+hi)*.5f;
            if (mid<=lo || mid>=hi || (b-a).sqrMagnitude<.000001f && Bend.sqrMagnitude*(hi-lo)*(hi-lo)<.000001f)
            {
                if (!inside) return false;
                Time=lo;
                Outside=exits;
                return true;
            }
            var m=At(from,to,Bend,mid);
            return Surface(map,from,to,lo,mid,a,m) || Surface(map,from,to,mid,hi,m,b);
        }

        void CheckBody(Battlefield map,Person p,Vector3 from,Vector3 aim)
        {
            // ResolveBodies uses the same shoulder spacing and prone reach.
            const float radius=Skirmish.BodyGap*.5f;
            const float prone=(Skirmish.ProneRear+Skirmish.ProneFront)*.5f;
            bool low=p.Stance==Stance.Prone;
            var center=low ? p.Position-p.Facing*(prone-Skirmish.ProneFront) : p.Position;
            float top=Skirmish.BodyHeight(map,p)+(low ? .15f : .32f);
            if (OrientedBox(from,aim,center,p.Facing,map.Elevation(p.Position),low ? prone : radius,radius,top))
                Contact=p;
        }

        void CheckHull(Battlefield map,Person vehicle,Vector3 from,Vector3 aim)
        {
            var half=Routes.WreckSize(vehicle.Team.Role);
            float top=Mathf.Max(vehicle.Team.Stats.Eye,Skirmish.BodyHeight(map,vehicle));
            if (OrientedBox(from,aim,vehicle.Position,vehicle.Facing,map.SightBase(vehicle.Position,null),half.x,half.y,top))
                Contact=vehicle;
        }

        bool OrientedBox(Vector3 from,Vector3 aim,Vector2 center,Vector2 axis,float ground,float halfLength,float halfWidth,float top)
        {
            var across=Vector2.Perpendicular(axis);
            Vector3 Local(Vector3 p) => new(Vector2.Dot(p.Ground()-center,axis),p.y-ground,
                Vector2.Dot(p.Ground()-center,across));
            start=Local(from);
            delta=Local(aim)-start;
            if (!Intersects(-halfLength,0,-halfWidth,halfLength,top,halfWidth,out float enter,out int face)) return false;
            Time=enter;
            if (face<0) Normal=-(aim-from+Bend*(1-2*enter)).normalized;
            else if (face==1) Normal=VerticalNormal(enter);
            else Normal=(face==0 ? axis : across).World(0)*-Mathf.Sign(delta[face]);
            return true;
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
                if (!b.Collapsed && b.Model=="Bunker")
                {
                    // The slits recess into the earth return in Art/works.py.
                    float k=Blueprint.ModelScale(b.Model), back=BunkerBack*k, face=BunkerFace*k;
                    Box(b,-h.x,-1,-h.y,h.x,top,back);
                    Box(b,-h.x,-1,back,h.x,.68f,face);
                    Box(b,-h.x,.88f,back,h.x,top,face);
                    float left=-h.x;
                    for (int i=0;i<3;i++)
                    {
                        float x=(i-1)*1.05f*k, w=b.PortHalfWidth(i);
                        Box(b,left,.68f,back,x-w,.88f,face);
                        left=x+w;
                    }
                    Box(b,left,.68f,back,h.x,.88f,face);
                }
                else Box(b,-h.x,-1,-h.y,h.x,top,h.y);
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
            if (!b.HasTerrace)
            {
                Box(b,-h.x,eaves,-h.y,h.x,roof,h.y);
                return;
            }

            // Both terrace kits repeat the upper storey's stairwell. The
            // generated residential slab projects nine centimetres beyond it.
            var well=shell.Stairwell;
            var deck=b.Plan==null ? h+Vector2.one*.09f : h;
            float baseY=b.Plan==null ? roof-.3f : eaves;
            Box(b,-deck.x,baseY,-deck.y,well.xMin,roof,deck.y);
            Box(b,well.xMax,baseY,-deck.y,deck.x,roof,deck.y);
            Box(b,well.xMin,baseY,-deck.y,well.xMax,roof,well.yMin);
            Box(b,well.xMin,baseY,well.yMax,well.xMax,roof,deck.y);
            // DistrictArchitecture.Flight leaves the underside open.
            if (Intersects(well.xMin,roof-Structure.Upstairs,well.yMin,well.xMax,roof+.025f,well.yMax,out _,out _))
            {
                const int steps=11;
                float run=well.height/steps;
                for (int i=0;i<steps;i++)
                {
                    float front=well.yMin+i*run, y=roof-i*(Structure.Upstairs/steps);
                    Box(b,well.xMin,y-.132f,front,well.xMax,y+.025f,front+run);
                }
            }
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

        bool Intersects(float x0,float y0,float z0,float x1,float y1,float z1,out float enter,out int face)
        {
            enter=after;
            float leave=Mathf.Max(1,Time);
            bool rocket=Bend.x!=0 || Bend.z!=0;
            if (rocket)
            {
                enter*=.64f+.36f*enter;
                leave*=.64f+.36f*leave;
            }
            face=-1;
            if (!Clip(start.x,delta.x,x0,x1,0,ref enter,ref leave,ref face) ||
                !Clip(start.z,delta.z,z0,z1,2,ref enter,ref leave,ref face)) return false;
            if (Bend==default)
            {
                if (!Clip(start.y,delta.y,y0,y1,1,ref enter,ref leave,ref face)) return false;
            }
            else
            {
                // Only rockets accelerate horizontally. A toss has vertical lift only.
                if (rocket)
                {
                    enter=Clock(enter);
                    leave=Clock(leave);
                }
                float rise=delta.y+Bend.y;
                float height=start.y+enter*(rise-enter*Bend.y);
                if (height<y0 || height>y1)
                {
                    float gap=(height<y0 ? y0 : y1)-start.y;
                    float disc=rise*rise-4*Bend.y*gap;
                    if (disc<0) return false;
                    float root=Mathf.Sqrt(disc)*(height<y0 ? 1 : -1);
                    float t=Mathf.Abs(rise+root)>Mathf.Abs(rise-root) ? 2*gap/(rise+root) : (rise-root)/(2*Bend.y);
                    if (!(t>=enter && t<=leave)) return false;
                    enter=t;
                    face=1;
                }
            }
            return enter<=Time && leave>after;
        }

        Vector3 VerticalNormal(float t) => Vector3.down*Mathf.Sign(delta.y+Bend.y*(1-2*t));

        void Box(Structure b,float x0,float y0,float z0,float x1,float y1,float z1)
        {
            if (!Intersects(x0,y0,z0,x1,y1,z1,out float enter,out int face)) return;
            // Equal-time contacts keep original map order across cell boundaries.
            if (enter==Time && Wall!=null && Wall.Id<=b.Id) return;
            Time=enter;
            Contact=null;
            Wall=b;
            if (face<0) Normal=-(b.ToWorld(delta.Ground())-b.Center).World(delta.y).normalized;
            else if (face==1) Normal=VerticalNormal(enter);
            else
            {
                var axis=face==0 ? Vector2.right : Vector2.up;
                Normal=(b.ToWorld(axis)-b.Center).normalized.World(0)*-Mathf.Sign(delta[face]);
            }
        }
    }
}
