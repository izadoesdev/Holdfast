using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // Dust impressions are a bounded ring of decals. No per-footstep scene objects.
    public sealed class FieldEffects
    {
        const int Count = 2400;
        readonly Battlefield map;
        readonly Vector3[] imprints = new Vector3[Count*4];
        readonly Mesh tracks, clouds, fire;
        readonly Material dust, smoke;
        readonly List<Vector3> sparks = new List<Vector3>(256);
        readonly List<Color> sparkTint = new List<Color>(256);
        readonly List<Vector3> vents = new List<Vector3>();
        readonly List<Vector3> vertices = new List<Vector3>(512);
        readonly List<Vector2> tex = new List<Vector2>(512);
        readonly List<Color> shades = new List<Color>(512);
        readonly List<int> faces = new List<int>(768);
        const int PuffCount = 12;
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
            tracks.bounds = new Bounds(new Vector3(160,0,128),new Vector3(335,45,270));
            var home = map.Layout.home;
            vents.Add(home.World(map.Natural(home)) + Quaternion.Euler(0,-17,0)*new Vector3(2.48f,5.24f,2.83f));
            foreach (var prop in map.Layout.props)
            {
                if (prop.model=="Ruin") vents.Add(prop.Point.World(map.Natural(prop.Point)+.24f));
                if (prop.model=="Farm" || prop.model=="Mill")
                    vents.Add(prop.Point.World(map.Natural(prop.Point))+Quaternion.Euler(0,prop.yaw,0)*new Vector3(-1.84f,8.37f,1));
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

        public void Print(Vector2 point,Quaternion direction,bool truck)
        {
            if (map.Sheltered(point)) return;
            var side = (direction*Vector3.right).Ground();
            var along = (direction*Vector3.back).Ground()*(truck ? .361f : .149f);
            float size = truck ? .225f : .079f;
            for (int i=0; i<(truck ? 2 : 1); ++i)
            {
                var p = point+side*(truck ? (i*2-1)*1.176f : cursor%2==0 ? .112f : -.112f);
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

        public void Render(Camera camera,float time,Skirmish game,float fraction)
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
            foreach (var origin in vents)
            {
                ++index;
                var v = camera.WorldToViewportPoint(origin);
                if (v.x < -.49f || v.x > 1.4f || v.y < -.63f || v.y > 1.1f) continue;
                if (vertices.Count==0)
                {
                    for (int i=0; i<PuffCount; ++i)
                    {
                        float spin=i*2.17f+time*.182f;
                        float cos=Mathf.Cos(spin),sin=Mathf.Sin(spin);
                        puffRight[i]=right*cos+up*sin;
                        puffUp[i]=up*cos-right*sin;
                    }
                }
                bool chimney = origin.y > 3.1f;
                var color=chimney ? new Color(.681f,.688f,.679f,.213f) : new Color(.105f,.091f,.076f,.42f);
                float opacity=color.a;
                for (int i=0; i<PuffCount; ++i)
                {
                    float t=Mathf.Repeat(time*.144f+(float)i/PuffCount+index*.3f,1);
                    var point=origin+new Vector3(t*t*9,t*6+Mathf.Sin(t*5)*.467f,t*1.75f);
                    float size = (.23f + t*2.65f)*(chimney ? 1 : 1.72f);
                    var u=puffRight[i]*size;
                    var w=puffUp[i]*size;
                    color.a = opacity*((1-t)*Mathf.Clamp01(t*18));
                    Puff(point,u,w,color);
                }
            }
            // Impacts also add smoke. Clear the last streaks once when firing stops.
            bool firing=game.Shots.Count!=0 || game.Grenades.Count!=0;
            if (firing || sparks.Count!=0)
            {
                sparks.Clear(); sparkTint.Clear();
                if (firing) Gunfire(camera,game,game.Ticks+fraction,view.forward,right,up);
                Upload(fire,sparks,sparkTint,false);
            }
            Upload(clouds,vertices,shades,true);
        }

        // Both layers use the same quad topology. Only positions and colours
        // change while the number of quads stays constant.
        void Upload(Mesh mesh,List<Vector3> points,List<Color> colors,bool textured)
        {
            int count=points.Count;
            bool resize=mesh.vertexCount!=count;
            if (resize) mesh.Clear();
            if (count==0) return;
            mesh.SetVertices(points);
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
                float flight=Mathf.Clamp(length/140,.08f,.42f);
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
            for (int j=0;j<10;j++)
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
