using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // Dust impressions are a bounded ring of decals. No per-footstep scene objects.
    public sealed partial class FieldEffects
    {
        const int Count = 2400;
        internal int Particles=12;
        readonly Battlefield map;
        readonly Vector3[] imprints = new Vector3[Count*4];
        readonly Mesh tracks, clouds, fire;
        readonly Material dust, smoke;
        readonly List<Vector3> sparks = new List<Vector3>(256);
        readonly List<Color> sparkTint = new List<Color>(256);
        readonly List<(Vector3 origin,bool ruin,Structure house)> vents = new();
        readonly List<(Vector3 origin,int tick,float radius)> collapses=new(16);
        internal int Sprites => (vertices.Count+sparks.Count)/4;
        readonly List<Vector3> vertices = new List<Vector3>(512);
        readonly List<Vector2> tex = new List<Vector2>(512);
        readonly List<Color> shades = new List<Color>(512);
        readonly List<int> faces = new List<int>(768);
        const int PuffCount = 16;
        readonly Vector3[] puffRight = new Vector3[PuffCount], puffUp = new Vector3[PuffCount];
        int cursor, pending;
        float last;

        public FieldEffects(Battlefield map,Transform parent)
        {
            this.map = map;
            dust = new Material(Resources.Load<Shader>("Field/Orders"));
            smoke = new Material(Resources.Load<Shader>("Field/Weather"));
            smoke.mainTexture = Resources.Load<Texture2D>("Field/Vapour");
            tracks = Layer("Tracks",parent,dust);
            clouds = Layer("Chimneys",parent,smoke);
            fire = Layer("Gunfire",parent,dust);
            // Keep static colours separate so a print updates only its four positions.
            tracks.SetVertexBufferParams(imprints.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3,0),
                new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4,1));
            tracks.SetVertexBufferData(imprints,0,0,imprints.Length);
            var triangles = new int[Count*6];
            var colors = new Color32[Count*4];
            for (int i=0; i<Count; ++i)
            {
                int a=i*4, t=i*6;
                triangles[t]=a; triangles[t+1]=a+1; triangles[t+2]=a+2;
                triangles[t+3]=a; triangles[t+4]=a+2; triangles[t+5]=a+3;
                for (int j=0;j<4;j++) colors[a+j] = new Color32(24,21,19,(byte)(j<2 ? 76 : 47));
            }
            tracks.SetVertexBufferData(colors,0,0,colors.Length,1);
            tracks.triangles=triangles;
            tracks.bounds = new Bounds(new Vector3(Battlefield.Width*.5f,0,Battlefield.Height*.5f),
                new Vector3(Battlefield.Width+15,45,Battlefield.Height+14));
            var home = map.Layout.home;
            vents.Add((home.World(map.Natural(home)) + Quaternion.Euler(0,-17,0)*new Vector3(2.48f,5.24f,2.83f),false,null));
            foreach (var prop in map.Layout.props)
                if (prop.model=="Ruin") vents.Add((prop.Point.World(map.Natural(prop.Point)+.24f),true,null));
            foreach (var house in map.Structures)
            {
                if (house.Model!="Farm" && house.Model!="Mill") continue;
                var roof=house.Center.World(map.Natural(house.Center))+Quaternion.Euler(0,house.Yaw,0)*new Vector3(-1.84f,8.37f,1);
                vents.Add((roof,false,house));
            }
        }

        static Mesh Layer(string name,Transform parent,Material mat)
        {
            var o = new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            o.transform.SetParent(parent,false);
            var mesh = new Mesh {name=name};
            mesh.MarkDynamic();
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = o.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return mesh;
        }

        public void Print(Vector2 point,Quaternion direction,bool truck,float track=1.176f,float halfWidth=.225f)
        {
            if (map.Sheltered(point)) return;
            var side = (direction*Vector3.right).Ground();
            var along = (direction*Vector3.back).Ground()*(truck ? .361f : .149f);
            float size = truck ? halfWidth : .079f;
            for (int i=0; i<(truck ? 2 : 1); ++i)
            {
                var p = point+side*(truck ? (i*2-1)*track : cursor%2==0 ? .112f : -.112f);
                float y = map.Elevation(p)+.044f;
                var n = cursor*4;
                imprints[n]=(p+along+side*size).World(y);
                imprints[n+1]=(p+along-side*size).World(y);
                imprints[n+2]=(p-along-side*size).World(y);
                imprints[n+3]=(p-along+side*size).World(y);
                cursor=(cursor+1)%Count;
                if (pending<Count) ++pending;
            }
        }

        public void Render(Camera camera,float time,Skirmish game,float fraction,HashSet<int> openRoofs)
        {
            if (pending>0 && time-last > .081f)
            {
                // Split only when the dirty interval crosses the end of the ring.
                int start=pending==Count ? 0 : (cursor+Count-pending)%Count;
                int first=Mathf.Min(pending,Count-start);
                tracks.SetVertexBufferData(imprints,start*4,start*4,first*4,0,MeshUpdateFlags.DontRecalculateBounds);
                if (pending>first)
                    tracks.SetVertexBufferData(imprints,0,0,(pending-first)*4,0,MeshUpdateFlags.DontRecalculateBounds);
                last=time;
                pending=0;
            }
            vertices.Clear(); shades.Clear();
            var view = camera.transform;
            var right = view.right;
            var up = view.up;
            int index=0;
            foreach (var vent in vents)
            {
                ++index;
                var origin=vent.origin;
                var house=vent.house;
                bool chimney=!vent.ruin;
                if (house!=null)
                {
                    if (house.Collapsed)
                    {
                        chimney=false;
                        origin=house.Center.World(map.Natural(house.Center)+.24f);
                    }
                    else if (house.Stage>=3 || openRoofs.Contains(house.Id)) continue;
                    else if (house.Damaged) origin.y-=1.2f;
                }
                var v = camera.WorldToViewportPoint(origin);
                if (v.x < -.49f || v.x > 1.4f || v.y < -.63f || v.y > 1.1f) continue;
                if (vertices.Count==0)
                {
                    for (int i=0; i<Particles; ++i)
                    {
                        float spin=i*2.17f+time*.182f;
                        float cos=Mathf.Cos(spin),sin=Mathf.Sin(spin);
                        puffRight[i]=right*cos+up*sin;
                        puffUp[i]=up*cos-right*sin;
                    }
                }
                var color=chimney ? new Color(.681f,.688f,.679f,.213f) : new Color(.105f,.091f,.076f,.42f);
                float opacity=color.a;
                float wind=.72f+.55f*Landscape.Gust(time,origin.x,origin.z);
                for (int i=0; i<Particles; ++i)
                {
                    float t=Mathf.Repeat(time*.144f+(float)i/Particles+index*.3f,1);
                    var point=origin+new Vector3(t*t*9*wind,t*6+Mathf.Sin(t*5)*.467f,t*1.75f*wind);
                    float size = (.23f + t*2.65f)*(chimney ? 1 : 1.72f);
                    var u=puffRight[i]*size;
                    var w=puffUp[i]*size;
                    color.a = opacity*((1-t)*Mathf.Clamp01(t*18));
                    Puff(point,u,w,color);
                }
            }
            // Impacts also add smoke. Clear the last streaks once when firing stops.
            bool firing=game.Shots.Count!=0 || game.Grenades.Count!=0;
            bool clearing=map.Cleared.Count>0 && game.Ticks-map.Cleared[^1].tick<42;
            float wildlife=1-Mathf.InverseLerp(14,32,camera.orthographicSize);
            if (firing || sparks.Count!=0 || fleet.Count!=0 || clearing || wildlife>0 || collapses.Count!=0)
            {
                sparks.Clear(); sparkTint.Clear();
                if (wildlife>0) BirdFlight(camera,time,wildlife);
                if (camera.orthographicSize<20) Washing(camera,time);
                if (camera.orthographicSize<14) Seeds(camera,time,right,up);
                if (clearing) Clearing(camera,game.Ticks+fraction,time,right,up);
                if (collapses.Count!=0) Rubble(camera,game.Ticks+fraction,right,up);
                if (fleet.Count!=0) Fleet(camera,time,right,up);
                if (firing) Gunfire(camera,game,game.Ticks+fraction,view.forward,right,up);
                if (fire.vertexCount!=0 || sparks.Count!=0) Upload(fire,sparks,sparkTint,false);
            }
            Upload(clouds,vertices,shades,true);
        }

        // Washing is strung between two wall brackets. The pins stay on the
        // sagging line; the loose hems move with the same gust as nearby grass.
        void Washing(Camera camera,float time)
        {
            float opacity=1-Mathf.InverseLerp(13,20,camera.orthographicSize);
            foreach (var house in map.Structures)
            {
                if (house.Model!="Farm" || house.Damaged || house.Fortification>0 || house.Id%4==3) continue;
                var origin=house.Center.World(map.Natural(house.Center)+2.68f);
                var rotation=Quaternion.Euler(0,house.Yaw,0);
                var outward=rotation*Vector3.left*(house.Id%3==1 ? -1 : 1);
                var along=rotation*Vector3.forward;
                var center=origin+outward*3.43f;
                var screen=camera.WorldToViewportPoint(center);
                if (screen.x<-.4f || screen.x>1.4f || screen.y<-.4f || screen.y>1.4f) continue;
                var down=Vector3.down;
                var cord=new Color(.11f,.086f,.058f,opacity);
                Vector3 Line(float x) => center+along*x+down*(.21f-.038f*x*x);
                for (int end=-1;end<=1;end+=2)
                {
                    var p=Line(2.32f*end);
                    var q=p-outward*.61f;
                    Quad(q,q+down*.072f,p+down*.072f,p,cord,cord);
                    Quad(q-along*.032f,q+along*.032f,p+along*.032f,p-along*.032f,cord,cord);
                }
                for (int i=0;i<8;i++)
                {
                    var p=Line((i-4)*.58f);
                    var q=Line((i-3)*.58f);
                    Quad(p,q,q+down*.021f,p+down*.021f,cord,cord);
                }
                for (int i=0;i<5;i++)
                {
                    int cloth=(house.Id+i*3)%5;
                    float width=cloth==0 ? .85f : .61f;
                    float height=.56f+.145f*cloth;
                    var tint=cloth switch {
                        1=>new Color(.27f,.38f,.45f,opacity),
                        3=>new Color(.47f,.246f,.16f,opacity),
                        _=>new Color(.79f,.732f,.586f,opacity)
                    };
                    Vector3 top=default,hem=default;
                    for (int j=0;j<=6;j++)
                    {
                        float x=(i-2)*.87f+width*(j/6f-.5f);
                        var a=Line(x);
                        float wave=Mathf.Sin(time*4.2f+x*9+house.Id);
                        float gust=Landscape.Gust(time,a.x,a.z);
                        var b=a+down*(height-.1f*gust)+outward*(.15f+.22f*gust+.087f*wave);
                        if (j>0)
                        {
                            var shade=tint*(.63f+.18f*wave);
                            shade.a=opacity;
                            Quad(top,a,b,hem,tint,shade);
                        }
                        top=a; hem=b;
                    }
                }
            }
        }

        // Low river groups and higher swifts circling the fields in loose pairs.
        // All flight paths use the game clock, including the staggered wingbeats.
        void BirdFlight(Camera camera,float time,float opacity)
        {
            const float length=Battlefield.Height+80;
            const int columns=Battlefield.Width/80, rows=Battlefield.Height/84;
            for (int i=0;i<9+2*columns*rows;i++)
            {
                float t=time-i%3*.42f;
                float bend=t*.97f+i*1.7f;
                Vector3 p,ahead;
                float fade=opacity;
                if (i<9)
                {
                    float z=Mathf.Repeat(t*6.4f+(i/3)*length/3,length)-40;
                    if (z<0 || z>=Battlefield.Height) continue;
                    int row=(int)z;
                    var river=map.Layout.middle;
                    float x=Mathf.Lerp(river[row],river[row+1],z-row)+3.4f*Mathf.Sin(bend);
                    p=new Vector3(x,6.8f+1.6f*Mathf.Sin(t*.72f+i),z);
                    ahead=new Vector3(river[row+1]-river[row]+.52f*Mathf.Cos(bend),0,1).normalized;
                    fade*=Mathf.Clamp01(Mathf.Min(z,Battlefield.Height-z)*.08f);
                }
                else
                {
                    int pair=(i-9)/2;
                    float orbit=time*(.19f+.022f*(pair%4))+pair*4.7f+(i%2)*.18f;
                    float a=Mathf.Cos(orbit),b=Mathf.Sin(orbit);
                    p=new Vector3(39+80*(pair%columns)+a*(32+i%2*4),
                        17+3*Mathf.Sin(t*.53f+i),(pair/columns+.5f)*Battlefield.Height/rows+b*29+5*Mathf.Cos(bend*.27f));
                    ahead=new Vector3(-b,0,a).normalized;
                }
                var screen=camera.WorldToViewportPoint(p);
                if (screen.x<-.05f || screen.x>1.05f || screen.y<-.05f || screen.y>1.05f) continue;
                var side=Vector3.Cross(Vector3.up,ahead);
                float flap=.22f+.88f*Mathf.Sin(t*26+i)*Mathf.Clamp01(Mathf.Sin(t*2.4f+i)*2);
                var back=new Color(.044f,.052f,.066f,.9f*fade);
                var edge=new Color(.21f,.196f,.16f,.88f*fade);
                Quad(p-ahead*.23f,p-side*.06f,p+ahead*.15f,p+side*.06f,back,back);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    float lift=flap+sign*.44f*Mathf.Sin(bend);
                    var elbow=p+side*(sign*.19f)+Vector3.up*(lift*.105f);
                    var tip=p+side*(sign*.38f)-ahead*.14f+Vector3.up*(lift*.29f);
                    Quad(p-ahead*.09f,p+ahead*.074f,elbow+ahead*.09f,elbow-ahead*.047f,back,back);
                    Quad(elbow-ahead*.047f,elbow+ahead*.09f,tip+ahead*.013f,tip,back,edge);
                }
            }
        }

        // World-anchored cells keep floating seed heads still when the camera
        // pans on pause. Fade to zero before recycling at the upwind edge.
        void Seeds(Camera camera,float time,Vector3 right,Vector3 up)
        {
            var view=camera.transform;
            var center=view.position-view.forward*(view.position.y/view.forward.y);
            float reach=camera.orthographicSize*(camera.aspect+1)+5;
            float opacity=1-Mathf.InverseLerp(5,14,camera.orthographicSize);
            const int step=4;
            for (int x=Mathf.FloorToInt((center.x-reach)/step)*step;x<center.x+reach;x+=step)
            for (int z=Mathf.FloorToInt((center.z-reach)/step)*step;z<center.z+reach;z+=step)
            {
                float seed=x*.197f+z*.463f;
                float age=Mathf.Repeat(time*.146f+Mathf.Sin(seed)*8,1);
                var at=new Vector2(x+age*4.8f,z+1.7f*age+1.6f*Mathf.Cos(seed*5));
                if (!Battlefield.Inside(at)) continue;
                float gust=Landscape.Gust(time,at.x,at.y);
                float height=1.32f+.76f*Mathf.Sin(seed*13+time*1.37f)+.56f*gust;
                var p=at.World(Mathf.Max(0,map.Elevation(at))+height);
                var screen=camera.WorldToViewportPoint(p);
                if (screen.x<0 || screen.x>1 || screen.y<0 || screen.y>1) continue;
                float alpha=opacity*Mathf.Sin(age*Mathf.PI)*(.24f+.45f*gust);
                Puff(p,right*.047f,up*.042f,new Color(1.54f,1.31f,.79f,alpha));
                if (x%12==0 && z%8==0 && map.Shore(at)>1)
                {
                    // Small, erratic flights between nearby plants. Vary both
                    // the heading and wing angle so the wings catch the light.
                    float a=time*2.6f+seed;
                    var heading=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var span=Vector3.Cross(Vector3.up,heading);
                    float beat=.52f+.46f*Mathf.Sin(37*time+seed*13);
                    var body=p+span*.18f-Vector3.up*(height*.48f);
                    var wing=seed%1>.5f ? new Color(1,.51f,.094f,alpha*1.5f) :
                        new Color(1,.94f,.71f,alpha*1.5f);
                    for (int sign=-1;sign<=1;sign+=2)
                    {
                        var tip=body+span*(sign*(.095f-.054f*beat))+Vector3.up*(beat*.082f);
                        Quad(body-heading*.037f,body+heading*.031f,tip+heading*.062f,
                            tip-heading*.03f,new Color(.17f,.082f,.033f,alpha),wing);
                    }
                }
            }
        }

        // Keep clearing chips and drifting soil on the existing effect meshes.
        internal void Collapse(Structure house,int tick)
        {
            if (collapses.Count==16) collapses.RemoveAt(0);
            collapses.Add((house.Center.World(map.Natural(house.Center)+.24f),tick,house.Radius));
        }

        // The permanent ruin belongs to FieldView. Only its short dust front
        // and fragments live here, using the existing weather and mark meshes.
        void Rubble(Camera camera,float tick,Vector3 right,Vector3 up)
        {
            for (int i=collapses.Count-1;i>=0;i--)
            {
                var c=collapses[i];
                float t=(tick-c.tick)*Skirmish.Step/2.4f;
                if (t>=1) { collapses.RemoveAt(i); continue; }
                var v=camera.WorldToViewportPoint(c.origin);
                if (v.x<-.3f || v.x>1.3f || v.y<-.3f || v.y>1.3f) continue;
                for (int j=0;j<10;j++)
                {
                    float a=j*2.4f+c.origin.x;
                    var dir=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    var drift=dir*(c.radius*(.35f+t)) + Vector3.up*(.3f+t*(1+j%3));
                    float size=c.radius*(.34f+.62f*t);
                    Puff(c.origin+drift,right*size,up*(size*.8f),new Color(.55f,.44f,.32f,.6f*(1-t)));
                    float u=t*2.8f;
                    if (u>=1 || camera.orthographicSize>52) continue;
                    var p=c.origin+dir*c.radius*(.6f+u)+Vector3.up*(u*(1-u)*(4+j%4));
                    var tint=new Color(.26f,.19f,.13f,1-u);
                    Quad(p-right*.18f,p+up*.13f,p+right*.12f,p-up*.09f,tint,tint);
                }
            }
        }

        // No particle objects, and no cues for unseen opposing work orders.
        void Clearing(Camera camera,float tick,float phase,Vector3 right,Vector3 up)
        {
            int budget=32;
            for (int i=map.Cleared.Count-1;i>=0 && budget>0;i--)
            {
                var item=map.Cleared[i];
                float t=(tick-item.tick)/42;
                if (t>=1) break;
                if (item.side<0 || item.prop.model=="Tuft") continue;
                var at=item.prop.Point;
                var origin=at.World(map.Natural(at)+.08f);
                var screen=camera.WorldToViewportPoint(origin);
                if (screen.x<-.1f || screen.x>1.1f || screen.y<-.15f || screen.y>1.1f) continue;
                --budget;
                float wind=Landscape.Gust(phase,at.x,at.y);
                float radius=.37f+1.42f*t;
                var drift=(new Vector3(.65f+wind,.93f,.31f)+item.direction.World(0))*t;
                Puff(origin+drift,right*radius,up*(radius*.7f),new Color(.62f,.49f,.32f,.58f*(1-t)));
                bool leaves=item.prop.model!="SplitRail";
                for (int j=0;j<10;j++)
                {
                    float a=i*1.73f+j*2.4f;
                    float u=t*(1.16f+j*.086f);
                    if (u>=1) continue;
                    var point=origin+drift*u+new Vector3(Mathf.Cos(a)*1.5f,
                        (1-u)*(leaves ? 4.8f : 2.5f),Mathf.Sin(a)*1.5f)*u;
                    float spin=a+u*11;
                    var edge=(right*Mathf.Cos(spin)+up*Mathf.Sin(spin))*.054f;
                    var side=(up*Mathf.Cos(spin)-right*Mathf.Sin(spin))*.021f;
                    sparks.Add(point-edge-side); sparks.Add(point-edge+side);
                    sparks.Add(point+edge+side); sparks.Add(point+edge-side);
                    var tint=leaves && j%2==0 ? new Color(.38f,.43f,.15f,1-u) : new Color(.69f,.49f,.26f,1-u);
                    for (int k=0;k<4;k++) sparkTint.Add(tint);
                }
            }
        }

        // Both layers use the same quad topology. Only positions and colours
        // change while the number of quads stays constant.
        void Upload(Mesh mesh,List<Vector3> points,List<Color> colors,bool textured)
        {
            int count=points.Count;
            bool resize=mesh.vertexCount!=count;
            if (resize) mesh.Clear();
            if (count==0) return;
            mesh.SetVertices(points,0,count,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetColors(colors);
            if (!resize)
            {
                mesh.RecalculateBounds();
                return;
            }
            if (textured)
            {
                while (tex.Count<count)
                {
                    tex.Add(Vector2.zero); tex.Add(Vector2.up); tex.Add(Vector2.one); tex.Add(Vector2.right);
                }
                mesh.SetUVs(0,tex,0,count);
            }
            int indices=count/4*6;
            while (faces.Count<indices)
            {
                int k=faces.Count/6*4;
                faces.Add(k); faces.Add(k+1); faces.Add(k+2); faces.Add(k); faces.Add(k+2); faces.Add(k+3);
            }
            mesh.SetTriangles(faces,0,indices,0);
        }

        void Puff(Vector3 point,Vector3 u,Vector3 w,Color color)
        {
            vertices.Add(point-u-w); vertices.Add(point-u+w);
            vertices.Add(point+u+w); vertices.Add(point+u-w);
            for(int j=0;j<4;j++) shades.Add(color);
        }

        void Gunfire(Camera camera,Skirmish game,float tick,Vector3 toward,Vector3 right,Vector3 up)
        {
            // Keep tracers at least a pixel and a half wide and flashes a few
            // pixels across however far out the view is, so a firefight reads
            // at the zoom it is played at, without enlarging whole bursts up close.
            float pixel=2*camera.orthographicSize/Mathf.Max(1,camera.pixelHeight);
            float stroke=Mathf.Clamp(pixel*1.6f,.034f,.3f);
            float scale=Mathf.Clamp(pixel*24,1,3.5f);
            for (int i=0; i<game.Shots.Count; ++i)
            {
                var shot=game.Shots[i];
                Vector3 from=shot.Muzzle,to=shot.Impact;
                bool friendly=shot.Side>0;
                float age=(tick-shot.Tick)*Skirmish.Step;
                float length = Vector3.Distance(from,to);
                // Reactions begin on the event tick. Keep the streak inside the
                // initial flinch, with identical timing for hits and misses.
                float flight=Mathf.Clamp(length/140,Skirmish.Step,2*Skirmish.Step);
                if (age<0 || age>=flight+.36f) continue;
                // From out of sight: only where it lands.
                if (!shot.Seen)
                {
                    if (age>=flight) Impact(to,(age-flight)/.36f,right,up,scale);
                    continue;
                }
                // A little above 1: bright after tonemapping without bleaching to white.
                var hot = friendly ? new Color(1.9f,1.18f,.3f,1) : new Color(2,.62f,.2f,1);
                if (age < flight)
                {
                    var along = (to-from)/Mathf.Max(.01f,length);
                    float travel=length*age/flight;
                    var head=from+along*travel;
                    var tail=head-along*Mathf.Min(travel,Mathf.Min(length*.32f,3.6f));
                    var side=Vector3.Cross(along,toward).normalized*stroke;
                    hot.a=.88f;
                    Quad(tail-side*.32f,tail+side*.32f,head+side,head-side,new Color(hot.r*.6f,hot.g*.5f,hot.b*.5f,0),hot);
                }
                if (age < .085f)
                {
                    float fade=1-age/.085f;
                    float size=(.08f+.1f*fade)*scale;
                    var flash=new Color(2,1.28f,.46f,fade);
                    Quad(from-right*size,from+up*size*.68f,from+right*size,from-up*size*.68f,flash,flash);
                    hot.a=.48f*fade;
                    Puff(from,right*size*2.4f,up*size*2.4f,hot);
                }
                if (age>=flight) Impact(to,(age-flight)/.36f,right,up,scale);
            }
            for (int i=0;i<game.Grenades.Count;i++)
                Explosion(game.Grenades[i],tick,right*scale,up*scale);
        }

        bool InRiver(Vector3 point)
        {
            var p=point.Ground();
            // River mesh is at y=0; Natural includes the raised bridge decks.
            return point.y<.25f && map.Shore(p)<1.28f && map.Natural(p)<0;
        }

        void Impact(Vector3 point,float t,Vector3 right,Vector3 up,float scale)
        {
            float fade=(1-t)*(1-t);
            float spread=(.16f+.48f*(1-fade))*scale;
            if (InRiver(point))
            {
                point.y=.05f;
                var foam=new Color(.78f,.92f,.96f,.8f*fade);
                Puff(point,right*spread,up*(spread*.32f),foam);
                float rise=.14f+1.6f*t*(1-t);
                Puff(point+Vector3.up*rise,right*(.12f*scale),up*rise,foam);
                return;
            }
            var p=point.Ground();
            bool hard=map.Bridge(p) || point.y>map.Elevation(p)+.25f;
            var dustColor=hard ? new Color(.67f,.64f,.57f,.42f*fade) : new Color(.61f,.47f,.31f,.68f*fade);
            if (hard) spread*=.68f;
            Puff(point+new Vector3(.18f*t,.08f+.38f*t,0),right*spread,up*(spread*.8f),dustColor);
        }

        void Explosion(Grenade round,float tick,Vector3 right,Vector3 up)
        {
            float age=(tick-round.Explosion)*Skirmish.Step;
            if (age>=1.55f) return;
            var center=round.At(tick);
            if (age<0)
            {
                var trail=round.At(tick-2);
                var rim=new Color(1.7f,.99f,.28f,1);
                Quad(trail-up*.025f,trail+up*.025f,center+up*.048f,center-up*.048f,Color.clear,rim);
                Quad(center-right*.16f,center+up*.16f,center+right*.16f,center-up*.16f,rim,rim);
                Quad(center-right*.11f,center+up*.11f,center+right*.11f,center-up*.11f,Color.black,Color.black);
                return;
            }
            bool water=InRiver(center);
            if (water) center.y=0;
            center+=Vector3.up*.38f;
            float flash=Mathf.Clamp01(1-age/.17f);
            float fade=Mathf.Clamp01(1-age/(water ? .72f : 1.55f));
            if (fade<=0) return;
            right.Normalize();
            up.Normalize();
            var cloud=water ? new Color(.72f,.86f,.91f,.56f) : new Color(.26f,.21f,.16f,.51f);
            var tint=Color.Lerp(cloud,new Color(2.2f,.91f,.22f,.8f),flash);
            tint.a*=fade*fade;
            for (int j=0;j<Particles*5/6;j++)
            {
                float a=j*2.4f+round.Tick;
                var radial=new Vector3(Mathf.Cos(a),.32f+j%5*.3f,Mathf.Sin(a));
                var point=center+radial*(.23f+Mathf.Min(1,age*2.6f)*(1+j%3*.4f));
                float size=(.5f+age*.96f)*(1+j%4*.18f);
                point+=new Vector3(age*age*.67f,age*.86f,0);
                Puff(point,right*size,up*size,tint);
                if (age>.46f) continue;
                var grit=center+radial*(age*(5+j%6))-Vector3.up*(age*age*12);
                var c=water ? cloud : Color.Lerp(new Color(.12f,.08f,.05f,1),new Color(3,1.71f,.44f,1),flash);
                c.a*=1-age/.46f;
                Quad(grit-right*.052f,grit+up*.071f,grit+right*.052f,grit-radial*.33f,c,c);
            }
            if (flash>0)
                Puff(center+up*.37f,right*1.54f,up*1.54f,new Color(4,2.86f,1.13f,flash));
        }

        // a and b take the first colour, c and d the second: a streak fades to its tail.
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color first,Color second)
        {
            sparks.Add(a); sparks.Add(b); sparks.Add(c); sparks.Add(d);
            sparkTint.Add(first); sparkTint.Add(first); sparkTint.Add(second); sparkTint.Add(second);
        }

        public void Dispose()
        {
            Object.Destroy(tracks); Object.Destroy(clouds); Object.Destroy(fire);
            Object.Destroy(dust); Object.Destroy(smoke);
        }
    }
}
