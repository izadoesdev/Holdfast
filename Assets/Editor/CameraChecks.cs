using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    public static class CameraChecks
    {
        const float Dt = 1f/60;
        static readonly Vector2 Middle = new Vector2(FieldSize.Standard.Width,FieldSize.Standard.Height)*.5f;

        static void GroundMesh()
        {
            var mesh=new Mesh();
            try
            {
                var data=Landscape.GroundBuffer();
                foreach (var fine in new[]{false,true})
                {
                    int edges=Landscape.Size*(fine ? 2 : 1);
                    int side=edges+1;
                    for (int i=0;i<side*side;i++)
                    {
                        data[i].Position=new Vector3(i%side,3,i/side);
                        data[i].Normal=Vector3.up;
                        data[i].Mask=new Color32(1,2,3,4);
                    }
                    Landscape.UploadGround(mesh,data,fine);
                    var corner=mesh.vertices[side*side-1];
                    Require(mesh.GetIndexCount(0)==edges*edges*6 && corner==new Vector3(edges,3,edges) &&
                        mesh.bounds.size==new Vector3(edges,0,edges) && mesh.normals[0]==Vector3.up && mesh.colors32[0].g==2,
                        $"Ground upload at {edges}: {mesh.vertexCount} vertices, {mesh.GetIndexCount(0)} indices, " +
                        $"corner {corner}, normal {mesh.normals[0]}, color {mesh.colors32[0]}, bounds {mesh.bounds}");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        static void PowderRelief()
        {
            float previous=Landscape.PowderRelief(3,900);
            float field=Landscape.PowderRelief(21,900);
            Require(previous>field && field>0 && field<Landscape.PowderRelief(21,1800) &&
                Mathf.Approximately(field,Landscape.PowderRelief(42,1800)) &&
                Landscape.PowderRelief(21,900*.6f)<field,
                "Snow grain should soften as each pixel covers more ground");
            for (float size=3.25f;size<=52;size+=.25f)
            {
                float weight=Landscape.PowderRelief(size,900);
                Require(weight>=0 && weight<=previous && previous-weight<.01f,
                    "Snow grain jumped or sharpened while zooming out");
                previous=weight;
            }
            Require(previous==0,"Unresolved snow grain survived at wide zoom");
        }

        public static void Run()
        {
            GroundMesh();
            PowderRelief();
            var map = new Battlefield(Vale.Load());
            var fog = RenderSettings.fog;
            var color = RenderSettings.fogColor;
            var mode = RenderSettings.fogMode;
            float start = RenderSettings.fogStartDistance, end = RenderSettings.fogEndDistance;
            var lens = new GameObject("Camera stability check").AddComponent<Camera>();
            var target = new RenderTexture(1280,800,0);
            try
            {
                lens.enabled = false;
                lens.targetTexture = target;
                lens.aspect = 1.6f;
                FieldCamera Rig() => new FieldCamera(lens,map);
                foreach (District district in Enum.GetValues(typeof(District)))
                {
                    var field=district==District.Alder ? map : new Battlefield(Vale.Load(district));
                    foreach (var building in field.Structures)
                    {
                        var corner=building.ToWorld(building.Half+Vector2.one*.49f);
                        Require(building.Contains(corner,.5f) && field.ShotCandidates(corner,corner).Contains(building),
                            $"{district} lost a garrison report by the corner of {building.Name}");
                    }
                    var rig=new FieldCamera(lens,field);
                    var home=field.Layout.home;
                    var enemy=field.Size.Mirror(home);
                    void CheckOpening()
                    {
                        var own=lens.WorldToViewportPoint(home.World(field.Elevation(home)));
                        var rival=lens.WorldToViewportPoint(enemy.World(field.Elevation(enemy)));
                        Require(own.x>0 && own.x<1 && own.y>0 && own.y<1 &&
                            Mathf.Abs(own.x-rival.x)<.001f && rival.y>own.y,
                            district+" should open over the home base looking toward its opponent");
                    }
                    CheckOpening();
                    rig.TitleShot(1);
                    rig.EndTitleShot();
                    RunFrames(rig,60);
                    CheckOpening();
                    Approach(rig);
                    Canopy(rig,field.Layout);
                    River(field);
                    // No nearer ground can hide the highest point of the survey.
                    var crest=Vector3.negativeInfinity;
                    for (int z=0;z<=field.Size.Height;z++)
                    for (int x=0;x<=field.Size.Width;x++)
                    {
                        var at=new Vector2(x,z);
                        float height=field.Elevation(at);
                        if (height>crest.y) crest=at.World(height);
                    }
                    foreach (int side in new[]{1,-1})
                        Relief(new FieldCamera(lens,field,side),field,crest);
                }
                ZoomTransitions(Rig());
                ReaperOrbit(Rig());
                Impact(Rig());
                Motion(Rig());
                Response(Rig());
                Momentum(Rig());
                Commands(Rig());
                Drag(Rig());
                StaticView(Rig(),map);
                Atmosphere(lens);
                Debug.Log("Camera stability checks passed");
            }
            finally
            {
                lens.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(lens.gameObject);
                RenderSettings.fog = fog;
                RenderSettings.fogColor = color;
                RenderSettings.fogMode = mode;
                RenderSettings.fogStartDistance = start;
                RenderSettings.fogEndDistance = end;
            }
        }

        static void ZoomTransitions(FieldCamera rig)
        {
            var levels=new FieldView.ZoomLevels();
            var lens=rig.Lens;
            int original=lens.cullingMask;
            const int count=8,all=(1<<count)-1;
            int Frame(float size,float tick=1,bool survey=false,bool air=false)
            {
                rig.Frame(Middle,2*size);
                levels.Apply(lens,tick,air,survey);
                return lens.cullingMask;
            }
            int Squads()
            {
                int mask=0;
                for (int i=0;i<count;i++) if (levels.Overview(i)) mask|=1<<i;
                return mask;
            }

            // Reverse small trackpad steps while paused, then cross back fully.
            int close=Frame(23);
            Require(Frame(23.8f)==close && levels.FineBlend(7)==0,"fine pose survived the skin transition");
            int far=Frame(24);
            lens.cullingMask=original;
            Require(close!=far && Frame(23.8f)==far && levels.FineBlend(7)==0 &&
                Frame(23.4f)==close && levels.FineBlend(7)>0,
                "uniform changed twice at a shallow zoom reversal");
            int wide=Frame(32);
            Require(wide!=far && Frame(31.8f)==wide && !levels.Detail && levels.DetailForward==Vector3.zero &&
                Frame(31.4f)==far && levels.Detail && levels.DetailForward==lens.transform.forward,
                "building, glass and vehicle detail separated during zoom");

            Frame(44.5f);
            int split=Squads();
            Require(split!=0 && split!=all,"all squads switched to overview together");
            Frame(44.3f);
            Require(Squads()==split,"squads flickered on a small zoom reversal");
            Frame(45);
            Frame(44.75f);
            Require(Squads()==all,"animated squads returned before leaving the margin");
            Frame(44.5f,tick:.5f);
            Require(Squads()==split,"rewind inherited overview detail");
            Frame(43.4f);
            Require(Squads()==0,"a squad stayed in overview after zooming in");

            Frame(32);
            Require(Frame(31.8f,survey:true)==far,"survey inherited the field cutoff");
            Frame(32,survey:true);
            Require(Frame(31.8f,survey:true,air:true)==far,"Air View inherited the survey cutoff");
            Frame(32);
            rig.Frame(Vector2.zero,63.6f);
            levels.Apply(lens,1,false,false);
            Require(lens.cullingMask==far,"map jump inherited detail from the previous location");
            lens.cullingMask=original;
        }

        static void Approach(FieldCamera rig)
        {
            // Project an outpost and its approach on level ground, separately
            // from the changing slopes beneath the real cursor in Relief.
            var lens=rig.Lens;
            var aspect=lens.aspect;
            float Row(float metres) => lens.WorldToViewportPoint((rig.Focus+rig.North*metres).World(rig.Pivot)).y;
            foreach (float ratio in new[]{1.6f,844f/390})
            {
                lens.aspect=ratio;
                rig.Center(Middle,true);
                var post=lens.WorldToViewportPoint(Middle.World(rig.Pivot));
                Require(Mathf.Abs(post.x-.5f)<.001f && post.y>.35f && post.y<.45f &&
                    Row(27)<.85f && Row(-20)>.08f,"field zoom cropped the approach or left no room behind the post");
                rig.ZoomOnFocus=true;
                for (int i=0;i<3;i++) rig.Steer(Dt,new CameraInput{Wheel=-1});
                Require(Row(45)<.85f && Row(-30)>.08f && rig.Focus==Middle,
                    "zooming out above a post did not open up the ground ahead");
                rig.ZoomOnFocus=false;
            }
            lens.aspect=aspect;
            rig.Center(Middle,true);
        }

        static void Canopy(FieldCamera rig,Vale layout)
        {
            rig.Overview();
            RunFrames(rig,120);
            float widest=rig.Lens.orthographicSize;
            var seen=new HashSet<(string,string)>();
            var roots=new List<Matrix4x4>();
            foreach (var p in layout.props)
            {
                if (p.model=="Brush" && seen.Add((p.model,p.variety)))
                {
                    var bush=new Landscape.Kind(p);
                    Require(bush.Far && bush.InRange(52) && !bush.InRange(widest) &&
                        bush.Far.GetIndexCount(0)<bush.Mesh.GetIndexCount(0),
                        "brush should thin out between field view and overview");
                }
                if (!Battlefield.Tree(p.model) || !layout.Size.Inside(p.Point)) continue;
                roots.Add(Matrix4x4.TRS(p.Point.World(0),Quaternion.Euler(0,p.yaw,0),Vector3.one*p.size));
                if (!seen.Add((p.model,p.variety))) continue;
                var tree=new Landscape.Kind(p);
                Require(tree.Tree && tree.InRange(widest/.6f) && tree.Far && tree.Crown,
                    $"{layout.Name} loses {p.model} {p.variety} in overview");
                var crown=tree.Crown;
                Require(crown.GetIndexCount(0)*3<tree.Far.GetIndexCount(0) &&
                    crown.bounds.size.x>tree.Mesh.bounds.size.x*.5f &&
                    Mathf.Abs(crown.bounds.max.y-tree.Mesh.bounds.max.y)<.7f &&
                    crown.bounds.min.y<=0 && tree.Material.enableInstancing,
                    $"{crown.name} must keep the silhouette and root on a cheaper instanced mesh");
            }
            Require(roots.Count>0 && Landscape.TreeLevel(widest/1.25f)==2,
                layout.Name+" failed to reach overview trees");
            rig.Frame(rig.Focus);
            RunFrames(rig,120);
            Require(Landscape.TreeLevel(rig.Lens.orthographicSize)==0,"tree detail did not return at field zoom");

            // Wind changes between frames, but every root must stay in the
            // same draw at a given zoom, even in a partial final batch.
            var poses=roots.ToArray();
            var batch=new Matrix4x4[Landscape.BatchSize];
            var later=new Matrix4x4[batch.Length];
            var pending=new HashSet<Vector3>();
            foreach (float detail in new[]{26f,68f})
            {
                float level=Landscape.TreeLevel(detail);
                int first=0;
                for (int start=0;start<poses.Length;start+=batch.Length)
                {
                    int n=Math.Min(batch.Length,poses.Length-start);
                    for (int i=start;i<start+n;i++) pending.Add(poses[i].GetColumn(3));
                    int split=Landscape.TreeBatch(poses,start,n,batch,level,0);
                    first+=split;
                    Require(split==Landscape.TreeBatch(poses,start,n,later,level,7),"wind changed tree level");
                    for (int i=0;i<n;i++)
                        Require(batch[i].GetColumn(3)==later[i].GetColumn(3) && pending.Remove(batch[i].GetColumn(3)),
                            "zoom moved or duplicated a trunk");
                }
                Require(first>0 && first<poses.Length,"whole stand changed detail at once");
            }
        }

        static void River(Battlefield field)
        {
            if (!field.Layout.HasRiver)
            {
                RiverExits(field,Array.Empty<Vector3>(),Array.Empty<int>());
                return;
            }
            var mesh=Landscape.RiverMesh(field);
            try
            {
                var flow=new List<Vector4>();
                mesh.GetUVs(0,flow);
                var points=mesh.vertices;
                Require(flow.Count==points.Length,"missing river data");
                var wakes=new HashSet<int>();
                for (int i=0;i<points.Length;i++)
                {
                    var p=points[i].Ground();
                    int row=Mathf.RoundToInt(p.y);
                    if (row<0 || row>field.Height) continue;
                    Require(Mathf.Abs(flow[i].y-Mathf.Max(0,-field.Bed(p)))<.001f,"river depth left the bed");
                    Require(Mathf.Abs(p.x-flow[i].w-field.Layout.middle[row])<.001f,"piers left the channel");
                    if (flow[i].z>0) wakes.Add(row);
                }
                foreach (int bridge in field.Layout.bridges)
                {
                    Require(wakes.Contains(bridge) && wakes.Contains(bridge-6) && !wakes.Contains(bridge+6),
                        "bridge turbulence missing or flowing upstream");
                    wakes.RemoveWhere(row=>Mathf.Abs(row-bridge)<12);
                }
                Require(wakes.Count==0,"river turbulence without a crossing");
                RiverExits(field,points,mesh.triangles);
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }

        // Sample inside the metre strips, clear of waterlines at whole or half metres.
        const float AcrossOffset=.25f;
        static void ApronProfile(Vector3[] points,int[] indices,float z,float[] heights)
        {
            // A gap or a back face must not count as water at height zero.
            Array.Fill(heights,float.NaN);
            for (int i=0;i<indices.Length;i+=3)
            {
                var a=points[indices[i]];
                var b=points[indices[i+1]];
                var c=points[indices[i+2]];
                if ((a.z<z && b.z<z && c.z<z) || (a.z>z && b.z>z && c.z>z)) continue;
                var u=b-a;
                var v=c-a;
                float area=Vector3.Cross(u,v).y;
                if (area<=0) continue;
                int first=Mathf.Max(0,Mathf.FloorToInt(Vector3.Min(a,Vector3.Min(b,c)).x));
                float end=Mathf.Min(heights.Length,Vector3.Max(a,Vector3.Max(b,c)).x);
                for (int x=first;x<end;x++)
                {
                    var d=new Vector3(x+AcrossOffset-a.x,0,z-a.z);
                    float s=Vector3.Cross(d,v).y,t=Vector3.Cross(u,d).y;
                    if (s>=0 && t>=0 && s+t<=area) heights[x]=a.y+(s*u.y+t*v.y)/area;
                }
            }
        }

        static void RiverExits(Battlefield field,Vector3[] points,int[] indices)
        {
            const int size=Landscape.Size;
            var layout=field.Layout;
            var data=Landscape.GroundBuffer();
            var ground=new float[field.Width];
            var water=new float[field.Width];
            var tile=new Mesh();
            try
            {
                foreach (int edge in new[]{0,field.Height})
                {
                    int direction=edge==0 ? -1 : 1;
                    for (int row=0;row<Landscape.ApronRows;row++)
                    {
                        int tileZ=edge==0 ? -1-row : edge/size+row;
                        int rim=edge+direction*(row+1)*size;
                        // Cut inside a water cell near the tile centre (where
                        // a fan can bury the river), then right at the far rim.
                        Section(edge,tileZ,rim-direction*(size-1)*.5f);
                        Section(edge,tileZ,rim);
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(tile); }

            void Section(int edge,int tileZ,float z)
            {
                float centre=layout.HasRiver ? layout.middle[edge] : field.Size.Center.x;
                float width=layout.HasRiver ? layout.halfWidth[edge] : 0;
                ApronProfile(points,indices,z,water);
                bool left=false,right=false;
                for (int col=(int)(centre-width)/size;col<=(int)(centre+width)/size;col++)
                {
                    Landscape.Border(field,new Vector2Int(col,tileZ),tile,data);
                    ApronProfile(tile.vertices,tile.triangles,z,ground);
                    for (int x=col*size;x<(col+1)*size;x++)
                    {
                        var p=new Vector2(x+AcrossOffset,z);
                        if (field.Bed(p)>=0)
                        {
                            Require(ground[x]>=0,$"{layout.Name} apron lost dry ground at {p}");
                            continue;
                        }
                        Require(water[x]==0,$"{layout.Name} missing river water at {p}");
                        Require(ground[x]<0,$"{layout.Name} apron hides the river at {p}, ground {ground[x]}");
                        left|=p.x<centre;
                        right|=p.x>centre;
                    }
                }
                Require(!layout.HasRiver || left && right,$"{layout.Name} expected a channel on both sides at z={z}");
            }
        }

        static void Atmosphere(Camera lens)
        {
            var previous=RenderSettings.sun;
            var light=new GameObject("Haze check").AddComponent<Light>();
            try
            {
                light.type=LightType.Directional;
                light.transform.rotation=Quaternion.Euler(32,0,0);
                RenderSettings.sun=light;
                Landscape.Haze(lens,Quaternion.Euler(40,180,0),60,16);
                float facingSun=lens.backgroundColor.r;
                Require(RenderSettings.fogStartDistance>60,"haze obscured focus");
                Landscape.Haze(lens,Quaternion.Euler(40,0,0),60,16);
                Require(lens.backgroundColor.r<facingSun,"haze ignored sun direction");
                Landscape.Haze(lens,Quaternion.Euler(60,0,0),180,200);
                var wide=lens.backgroundColor;
                Landscape.Haze(lens,Quaternion.Euler(60,180,0),180,200);
                Require(lens.backgroundColor==wide,"overview changed tint on rotation");
            }
            finally
            {
                RenderSettings.sun=previous;
                UnityEngine.Object.DestroyImmediate(light.gameObject);
            }
        }

        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Camera: "+message);
        }

        static void ReaperOrbit(FieldCamera rig)
        {
            var lens=rig.Lens;
            var before=lens.transform.position;
            var drag=new Vector2(337,-155);
            var previous=Vector2.zero;
            for (int i=0;i<=8;i++)
            {
                rig.SurveyShot(Middle,68,FieldGame.AirRotation(rig.Bearing,i/8f));
                var direction=lens.transform.forward.Ground();
                Require(Vector2.Dot(rig.SoundRight,rig.Right)>.97f &&
                    (i==0 || Mathf.Abs(Vector2.SignedAngle(previous,direction)+45)<.01f),
                    "Reaper orbit stalled or turned the map with it");
                previous=direction;
                var point=Middle+FieldGame.AirShift(lens,drag)*rig.SoundSpan;
                var pixel=(Vector2)lens.WorldToScreenPoint(point.World(0));
                Require(Vector2.Distance(pixel,lens.pixelRect.center+drag)<.05f,"Reaper drag slipped off the ground");
            }
            rig.EndSurveyShot();
            Require(!rig.AirCenter.HasValue && lens.transform.position==before && rig.SoundSpan==rig.Span,
                "Reaper orbit carried over to the field");
        }

        static void Impact(FieldCamera rig)
        {
            rig.Frame(Middle,22);
            var before=rig.Lens.transform.position;
            var focus=rig.Focus;
            rig.Shake(1);
            var peak=rig.RenderOffset.magnitude;
            Require(peak>.01f*rig.Span && peak<.02f*rig.Span,"Missing or excessive close impact");
            for (int i=0;i<30;i++)
            {
                rig.Settle(Dt);
                Require(rig.Lens.transform.position==before && rig.Focus==focus &&
                    rig.RenderOffset.magnitude<=.02f*rig.Span,"Impact moved the command camera");
            }
            Require(rig.RenderOffset==Vector3.zero,"Camera failed to settle");
            rig.Frame(Middle,80);
            rig.Shake(1);
            Require(rig.RenderOffset==Vector3.zero,"Overview shook");
        }

        static void RunFrames(FieldCamera rig,int frames,CameraInput input = default)
        {
            for (int i=0;i<frames;i++) rig.Steer(Dt,input);
        }

        static void Still(FieldCamera rig)
        {
            var before = (rig.Focus,rig.Bearing,rig.Span,rig.Lens.transform.position);
            RunFrames(rig,240,new CameraInput { Wheel = .004f });
            Require(before == (rig.Focus,rig.Bearing,rig.Span,rig.Lens.transform.position),
                "idle drift or residual scroll");
        }

        static void Response(FieldCamera rig)
        {
            const float frame=1f/120;
            rig.Center(Middle);
            Vector2 Project() => rig.Lens.WorldToScreenPoint(Middle.World(0));
            var origin=Project();
            var right=new CameraInput { Pan=Vector2.right };
            rig.Steer(frame,right);
            var first=Project();
            rig.Steer(frame,right);
            var second=Project();
            Require((first-origin).magnitude>6 && ((second-first)-(first-origin)).magnitude<.02f,
                "pan didn't reach full speed on its first frame");
            rig.Steer(frame,new CameraInput { Pan=Vector2.left });
            Require((Project()-first).magnitude<.02f,"reverse input inherited velocity");
            rig.Center(Middle);
            rig.Steer(frame,new CameraInput { Pan=Vector2.up });
            Require(Mathf.Abs((Project()-origin).magnitude-(first-origin).magnitude)<.02f,
                "panning along the approach was slower than panning across it");
            float span=rig.Span;
            rig.Steer(frame,new CameraInput { Wheel=1,Pointer=new Vector2(450,270) });
            Require(Mathf.Abs(rig.Span-span*Mathf.Exp(-.18f))<.001f,"wheel input left queued motion");
            Still(rig);
            rig.Overview();
            RunFrames(rig,100);
            float aspect=rig.Lens.aspect, wide=rig.Span;
            rig.Lens.aspect=1.2f;
            rig.Steer(Dt,default);
            var edge=new Vector2(FieldSize.Standard.Width,Middle.y).World(rig.Pivot);
            Require(rig.Span>wide && rig.Lens.pixelRect.Contains(rig.Lens.WorldToScreenPoint(edge)),
                "narrowing the window failed to refit the district");
            rig.Lens.aspect=aspect;
            rig.Steer(Dt,default);
            Require(rig.Span==wide,"overview did not refit after widening the window");
            foreach (bool survey in new[]{false,true})
            {
                rig.Lens.aspect=1.2f;
                rig.Frame(Middle,float.MaxValue);
                rig.Halt();
                if (survey) rig.SurveyShot(Middle,64);
                rig.Lens.aspect=aspect;
                if (survey) rig.EndSurveyShot(); else rig.RefitField();
                Require(rig.Span==wide && rig.Lens.orthographicSize==wide*.5f,
                    "resuming after resize showed the old zoom limit for one frame");
                Still(rig);
            }
            rig.SurveyShot(Middle,64);
            rig.Look(Middle+Vector2.right*6);
            rig.EndSurveyShot();
            Require(rig.Gliding,"leaving the map cancelled Locate");
            rig.Center(Middle,true);
            Require(rig.Focus==Middle && rig.Span==span,"minimap failed to center immediately");
            Still(rig);
            Debug.Log($"Camera 120 Hz: first frame {(first-origin).magnitude:F2}px; next {(second-first).magnitude:F2}px; no pan or zoom tail");
        }

        static void Momentum(FieldCamera rig)
        {
            float wheel=0;
            for (int i=0;i<24;i++)
            {
                wheel=.2f*Mathf.Pow(.9f,i);
                rig.Classify(ref wheel,Dt);
            }
            Require(wheel==0,"momentum kept zooming");
            for (int i=0;i<5;i++)
            {
                wheel=.015f;
                rig.Classify(ref wheel,Dt);
            }
            Require(wheel>0,"a steady trackpad gesture stayed stuck behind a fading one");
            rig.Overview();
            rig.Steer(Dt,new CameraInput{Wheel=.02f,Tail=true});
            Require(rig.Gliding && rig.AppliedWheel==0,"trackpad momentum cancelled overview");
            rig.Steer(Dt,new CameraInput{Wheel=.02f,Pointer=new Vector2(500,400)});
            Require(!rig.Gliding && rig.AppliedWheel>0,"deliberate scroll failed to take over");
        }

        static void Motion(FieldCamera rig)
        {
            // Project out depth so differences in terrain compensation don't
            // count as differences in the distance travelled on screen.
            var lens = rig.Lens;
            var pan = new CameraInput { Pan = Vector2.one, Fast = true };
            Vector2 Picture() => lens.WorldToScreenPoint(Middle.World(0));
            rig.Center(Middle);
            RunFrames(rig,60,pan);
            var regular = Picture();
            Still(rig);
            rig.Center(Middle);
            for (int i=0;i<30;i++)
            {
                rig.Steer(1f/120,pan);
                rig.Steer(1f/40,pan);
            }
            Require(Vector2.Distance(regular,Picture()) < .1f,"pan depends on frame cadence");
            rig.Center(Middle);
            rig.Steer(0,pan);
            Require(!rig.Steered && rig.Focus == Middle,"zero duration moved the lens");
            rig.Steer(4,pan);
            var stalled = Picture();
            rig.Center(Middle);
            rig.Steer(.05f,pan);
            Require(Vector2.Distance(stalled,Picture()) < .01f,"replayed a stalled frame");
            rig.Steer(Dt,new CameraInput { Spin = 1, KeyZoom = 1 });
            rig.Halt();
            Require(!rig.Grabbing && !rig.Steered,"halt left input active");
            Still(rig);
            rig.SpinLocked = true;
            float bearing = rig.Bearing;
            RunFrames(rig,30,new CameraInput { Spin = -1 });
            Require(!rig.Steered && rig.Bearing == bearing,"locked rotation leaked");
        }

        static void Commands(FieldCamera rig)
        {
            rig.Center(Middle);
            rig.Overview();
            RunFrames(rig,4);
            float bearing = rig.Bearing, span = rig.Span;
            rig.Steer(Dt,new CameraInput { Pan = Vector2.left });
            Require(rig.Steered && rig.Span == span && rig.Bearing == bearing,"overview fought steering");
            Still(rig);
            rig.Inspect(Middle,true);
            rig.Steer(Dt,default);
            Require(rig.Gliding && rig.Span < span && !rig.ManuallyZoomed,"inspect counted as manual zoom");
            RunFrames(rig,179);
            Require(rig.Focus == Middle && rig.Span == 6.7f,"inspect did not settle");
            rig.ZoomOnFocus = true;
            rig.Follow(Middle);
            rig.Steer(Dt,new CameraInput { Wheel = -1, Pointer = new Vector2(960,700) });
            Require(rig.Gliding && rig.ManuallyZoomed && !rig.Steered,"missed wheel zoom while following");
            RunFrames(rig,120);
            Require(rig.Focus == Middle && Mathf.Abs(rig.Span-6.7f*Mathf.Exp(.18f)) < .001f,
                "follow zoom pulled off target");
            span = rig.Span;
            rig.Follow(Middle);
            rig.Steer(Dt,new CameraInput { KeyZoom = 1 });
            Require(rig.Gliding && rig.ManuallyZoomed && !rig.Steered && rig.AppliedWheel == 0 && rig.Span < span,
                "missed keyboard zoom while following");
            rig.Steer(Dt,default);
            Require(!rig.ManuallyZoomed,"manual zoom carried into an idle frame");
            span = rig.Span;
            rig.Steer(Dt,new CameraInput { Wheel = .02f, Tail = true });
            Require(rig.Span < span && !rig.ManuallyZoomed,"momentum counted as manual zoom");
            rig.ZoomOnFocus = false;
            RunFrames(rig,30,new CameraInput { KeyZoom = -1 });
            RunFrames(rig,120);
            Require(rig.Focus == Middle,"keyboard zoom drifted toward the sidebar");
            Still(rig);
            rig.Frame(Middle,0);
            span = rig.Span;
            rig.Steer(Dt,new CameraInput { KeyZoom = 1 });
            Require(rig.Span == span && !rig.ManuallyZoomed,"zoom counted at the near limit");
            rig.Steer(Dt,new CameraInput { KeyZoom = -1 });
            Require(rig.Span > span && rig.ManuallyZoomed,"zoom did not resume off the limit");
            rig.Halt();
            Require(!rig.ManuallyZoomed,"manual zoom survived a halt");
        }

        static void Relief(FieldCamera rig,Battlefield map,Vector3 point)
        {
            // Keep the crest off axis so zoom has to hold both coordinates.
            rig.Center(point.Ground()-rig.Right*10,true);
            var lens=rig.Lens;
            Vector2 cursor=lens.WorldToScreenPoint(point);
            var hit=rig.Intersect(cursor);
            float error=Vector2.Distance(lens.WorldToScreenPoint(hit.World(map.Elevation(hit))),cursor);
            Require(lens.pixelRect.Contains(cursor) && Mathf.Abs(point.y-rig.Pivot)>.5f,
                $"{map.Layout.Name} crest {point} is off screen or too close to the pivot");
            Require(Vector2.Distance(hit,point.Ground())<.001f && error<.03f,
                $"{map.Layout.Name} crest {point} at {rig.Bearing}°: picked {hit}, missed by {error:F4}px");
            foreach (float x in new[]{1f,.8f,.72f,1f})
            {
                var corner=rig.ViewCorner(new Vector2(x,1));
                Vector2 projected=lens.WorldToScreenPoint(corner.World(map.Elevation(corner)));
                Require(Mathf.Abs(lens.pixelWidth*x-projected.x)<.03f && Mathf.Abs(lens.pixelHeight-projected.y)<.03f,
                    $"{map.Layout.Name} exposed corner at {x} projected to {projected}");
            }
            for (int i=0;i<180;i++)
            {
                rig.Steer(Dt,new CameraInput { Pointer = cursor, Wheel = i<10 ? 1 : 0 });
                float slip = Vector2.Distance(lens.WorldToScreenPoint(point),cursor);
                Require(slip < .25f,$"relief slipped {slip:F3}px at frame {i}");
            }
            Require(rig.Span < 7,"did not traverse pitch transition");
            Still(rig);
            var pull = new Vector2(90,40);
            var p0 = rig.Intersect(cursor);
            var grip = p0.World(map.Elevation(p0));
            rig.Steer(Dt,new CameraInput { Pointer = cursor, Grab = true });
            rig.Steer(Dt,new CameraInput { Pointer = cursor+pull, Grab = true, Wheel = -3 });
            RunFrames(rig,120,new CameraInput { Pointer = cursor-pull });
            Require(Vector2.Distance(lens.WorldToScreenPoint(grip),cursor+pull) < .25f,
                "releasing a drag lost the active zoom anchor");
        }

        static void StaticView(FieldCamera rig,Battlefield map)
        {
            var lens = rig.Lens;
            rig.Center(map.Layout.home);
            var cursor = lens.pixelRect.center;
            var before = rig.Intersect(cursor);
            lens.transform.hasChanged = false;
            RunFrames(rig,10);
            Require(!lens.transform.hasChanged && before.Equals(rig.Intersect(cursor)),
                "idle frames rewrote the lens or moved the pointer");

            map.Excavate(before-rig.North*4,before+rig.North*4);
            var after = rig.Intersect(cursor);
            Require(Vector2.Distance(before,after) > .1f,"stationary pointer missed an excavation");

            lens.aspect = 1.2f;
            rig.Steer(Dt,default);
            Vector2 center = lens.WorldToScreenPoint(rig.Focus.World(0));
            Require(Mathf.Abs(center.x-cursor.x) < .05f,"aspect change lost field centering");
            RunFrames(rig,12,new CameraInput { Pan = Vector2.right, Spin = 1, KeyZoom = 1 });
            var hit = rig.Intersect(cursor);
            Require(Vector2.Distance(lens.WorldToScreenPoint(hit.World(map.Elevation(hit))),cursor) < .1f,
                "pointer retained the previous camera pose");
        }

        static void Drag(FieldCamera rig)
        {
            rig.Center(Middle);
            RunFrames(rig,12,new CameraInput { Pan = Vector2.right });
            var start = new Vector2(500,400);
            var grab = new CameraInput { Grab = true, Pointer = start, Pan = Vector2.one, Spin = 1 };
            var before = (rig.Focus,rig.Bearing);
            RunFrames(rig,15,grab);
            Require(rig.Grabbing && before == (rig.Focus,rig.Bearing),"stationary drag inherited motion");
            rig.Steer(Dt,default);
            Still(rig);
            rig.Center(Vector2.zero);
            rig.Steer(Dt,grab);
            float towardWest = Mathf.Sign(rig.Right.x);
            grab.Pointer.x += 300*towardWest;
            rig.Steer(Dt,grab);
            Require(rig.Focus.x == 0,"drag passed map boundary");
            grab.Pointer.x -= 10*towardWest;
            rig.Steer(Dt,grab);
            Require(rig.Focus.x > .1f,"drag stuck after reversing at edge");
            rig.Halt();
            Require(!rig.Grabbing && !rig.Steered,"grab survived focus loss");
            Still(rig);
        }
    }
}
