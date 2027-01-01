using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if !UNITY_EDITOR
using UnityEngine.Shaders;
#endif

namespace Siltline
{
    // The first time Metal meets a shader variant it compiles it inside the frame
    // that needs it: 40-150 ms each when the system shader cache doesn't have it
    // yet (a new machine, or a shader or material changed since the last build).
    // The first trench, a fading figure, the first wide view of the district:
    // each asks for a few variants at once, so one frame stalls for 50-700 ms.
    //
    // Field.graphicsstate lists every pipeline state camera tours used
    // (PlayerCheck -siltline-hitch -hitch-trace, in a window on Metal), plus the
    // twins of keywords that follow the moment rather than the material (see
    // PlayerCheck.Twins). They are all built before the first frame: 5.1 s for 170
    // states on an M4 Max when macOS meets them for the first time and 55 ms in
    // later sessions, so the system keeps them until a shader or the driver changes.
    // After a shader or material change, trace again, merging the old list (-hitch-merge).
    //
    // What the list misses is caught twice. Look draws what stands in the battle, and every
    // material there is, while the loading page still covers the screen. And on a Mac the game
    // writes down by name what it had to build (Learn), to build that ahead at the next start.
    // Headless runs and -no-warmup skip the graphics collection.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class FieldWarmup
    {
#if UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX || UNITY_EDITOR
        const string File = "Field.graphicsstate";
        static GraphicsStateCollection states;
        static Unity.Jobs.JobHandle? warmup;
        static double begun;
        static string sum;
        internal static bool TraceMisses;
        internal static GraphicsStateCollection Misses =>
            states is { isWarmedUp:true, isTracingCacheMisses:true } ? states.cacheMissCollection : null;
#else
        // Nothing is warmed up on Windows and the Web, so nothing can be missed there.
        internal static bool TraceMisses;
        internal static GraphicsStateCollection Misses => null;
#endif

#if ENABLE_MONO || UNITY_EDITOR
        // Resolve managed entry points once per assembly. Mono's PrepareMethod
        // is a no-op. Generic instantiations still need the scripted warm-up.
        static bool compiled;
        internal static void Compile()
        {
            if (compiled) return;
#if UNITY_EDITOR
            foreach (var part in new[]{ typeof(Skirmish).Assembly,typeof(FieldView).Assembly })
                foreach (var type in part.GetTypes())
                    if (!type.ContainsGenericParameters) Compile(type);
#else
            // Prepare first reports, connected builds, combat and the overview
            // alongside the first move, before any of them interrupt a frame.
            Compile(typeof(Skirmish));
            Compile(typeof(TrenchHub));
            Compile(typeof(Commander));
            Compile(typeof(Radio));
            Compile(typeof(CommandPost));
            Compile(typeof(RadioNet));
            Compile(typeof(RoadUser));
            Compile(typeof(Routes));
            Compile(typeof(Landscape));
            Compile(typeof(Trenchworks));
            Compile(typeof(Motion));
            Compile(typeof(FieldPosePass));
            Compile(typeof(LandingSurface));
            Compile(typeof(Footing));
            Compile(typeof(FieldView));
            // The pose, step and casualty solvers are private nested types.
            foreach (var type in typeof(FieldView).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                if (!type.ContainsGenericParameters) Compile(type);
            Compile(typeof(FieldAudio));
            Compile(typeof(FieldFoley));
            Compile(typeof(FieldEffects));
            Compile(typeof(FieldHud));
            Compile(typeof(FieldMarks));
#endif
            compiled = true;
        }

        static void Compile(System.Type type)
        {
            const BindingFlags flags = BindingFlags.DeclaredOnly |
                BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Static | BindingFlags.Instance;
            foreach (var method in type.GetMethods(flags)) Prepare(method);
            // Motion samples do their work in the constructors.
            foreach (var constructor in type.GetConstructors(flags)) Prepare(constructor);
        }

        static void Prepare(MethodBase method)
        {
            // Filter native and runtime entry points without materialising each IL body.
            const MethodImplAttributes skip=MethodImplAttributes.CodeTypeMask | MethodImplAttributes.ManagedMask |
                MethodImplAttributes.InternalCall | MethodImplAttributes.ForwardRef;
            if (method.IsAbstract || method.ContainsGenericParameters ||
                (method.Attributes & MethodAttributes.PinvokeImpl)!=0 || (method.GetMethodImplementationFlags() & skip)!=0) return;
            method.MethodHandle.GetFunctionPointer();
        }
#endif

        // Ask only for shaders. The Field folder also contains every map, army and source sheet.
        // FieldChecks verifies this set against the folder when building the player.
        internal static Shader[] FieldShaders() => System.Array.ConvertAll(new[] {
            "AirFeed","AmberGround","Billows","City","Crater","Dust","Earthworks","Glazing","Grove","Ink","Marks",
            "Orders","Preview","River","Ruts","SightGlass","Sky","ThroughHouses","Weather","Wire"
        }, name => Resources.Load<Shader>("Field/"+name) ?? throw new System.InvalidOperationException("Missing shader "+name));

        // A shader unloaded with its last material forgets every variant it has built.
        // Hold on to all of them while a map's models and pictures are cleared out.
        static Shader[] kept;
        internal static AsyncOperation Unload()
        {
            kept=Resources.FindObjectsOfTypeAll<Shader>();
            return Resources.UnloadUnusedAssets();
        }

#if UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX || UNITY_EDITOR
        // The last full-screen pass has one variant per tone curve. A list traced
        // under the neutral curve also prepares the same states under AgX.
        static void FollowTone(GraphicsStateCollection list)
        {
            var variants=new List<GraphicsStateCollection.ShaderVariant>();
            list.GetVariants(variants);
            foreach (var v in variants)
            {
                if (v.shader==null || !System.Array.Exists(v.keywords,k => k.name==ShaderKeywordStrings.TonemapNeutral)) continue;
                var agx=v.shader.keywordSpace.FindKeyword(ShaderKeywordStrings.TonemapAgX);
                if (!agx.isValid) continue;
                var keys=System.Array.ConvertAll(v.keywords,k => k.name==ShaderKeywordStrings.TonemapNeutral ? agx : k);
                if (list.ContainsVariant(v.shader,v.passId,keys)) continue;
                list.AddVariant(v.shader,v.passId,keys);
                list.CopyGraphicsStatesForVariant(v.shader,v.passId,v.keywords,v.shader,v.passId,keys);
            }
        }
#endif

        // Everything this player's battles ever had to build, by name: shader, subshader, pass and keywords, a line each,
        // beside the settings. Only a Mac reads it back, so only a Mac writes it. Unity records whole pipeline states only in
        // development players and tells a release the names alone. A name holds for every version and driver, and after a new
        // one is when it is needed most: only then has the system nothing kept. A name that no longer exists is passed over.
        const string Learned="Shaders.txt";
        static readonly HashSet<string> known=new();

        // What the last picture had to build, and how long that took. Once a frame.
        internal static (int count,double ms) Learn()
        {
            int count=0;
            double ms=0;
#if !UNITY_EDITOR
            uint built=VariantsUploadedToGpuLastFrame.count;
#if UNITY_STANDALONE_OSX
            StringBuilder news=null;
#endif
            for (uint i=0;i<built;++i)
            {
                if (!VariantsUploadedToGpuLastFrame.TryGetUploadData(i,out var one)) continue;
                ++count;
                ms+=one.uploadTimeInMilliseconds;
#if UNITY_STANDALONE_OSX
                // The half that places the points names only the keywords it knows itself. The one that paints them names all.
                if (!one.shader || (one.stages&ShaderStageFlags.Fragment)==0) continue;
                var line=new StringBuilder(one.shader.name).Append('\t').Append(one.passIdentifier.SubshaderIndex).Append('\t')
                    .Append(one.passIdentifier.PassIndex).Append('\t');
                for (int k=0;k<one.keywords.Length;++k) line.Append(k>0 ? " " : "").Append(one.keywords[k].name);
                string name=line.ToString();
                if (known.Add(name)) (news??=new()).Append(name).Append('\n');
#endif
            }
#if UNITY_STANDALONE_OSX
            // Written at once, so a game that is ended by force has learned it too. The picture that built it was slow anyway.
            if (news!=null && SavedOptions.File(Learned) is { } path)
                try { System.IO.File.AppendAllText(path,news.ToString()); }
                catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) { }
#endif
#endif
            return (count,ms);
        }

#if UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX || UNITY_EDITOR
        // The names say nothing about the state of the pipeline, so each takes over those of its nearest relative in the list.
        static int AddLearned(GraphicsStateCollection list)
        {
            string[] lines;
            try { lines=SavedOptions.File(Learned) is { } path && System.IO.File.Exists(path) ? System.IO.File.ReadAllLines(path) : System.Array.Empty<string>(); }
            catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException) { return 0; }
            if (lines.Length>0) FieldShaders();
            var listed=new List<GraphicsStateCollection.ShaderVariant>();
            list.GetVariants(listed);
            int added=0;
            foreach (string line in lines)
            {
                if (!known.Add(line)) continue;
                var part=line.Split('\t');
                if (part.Length!=4 || !uint.TryParse(part[1],out uint subshader) || !uint.TryParse(part[2],out uint pass)) continue;
                var shader=Shader.Find(part[0]);
                if (!shader || subshader>=shader.subshaderCount || pass>=shader.GetPassCountInSubshader((int)subshader)) continue;
                var keys=System.Array.ConvertAll(part[3].Split(' ',System.StringSplitOptions.RemoveEmptyEntries),shader.keywordSpace.FindKeyword);
                if (System.Array.Exists(keys,static k => !k.isValid)) continue;
                var place=new PassIdentifier(subshader,pass);
                if (list.ContainsVariant(shader,place,keys) || !list.AddVariant(shader,place,keys)) continue;
                ++added;
                int nearest=-1, best=int.MinValue;
                for (int i=0;i<listed.Count;++i)
                {
                    var other=listed[i];
                    if (other.shader!=shader || other.passId!=place) continue;
                    int same=0;
                    foreach (var k in other.keywords) if (System.Array.Exists(keys,mine => mine.name==k.name)) ++same;
                    int near=2*same-other.keywords.Length;
                    if (near>best) (nearest,best)=(i,near);
                }
                if (nearest>=0) list.CopyGraphicsStatesForVariant(shader,place,listed[nearest].keywords,shader,place,keys);
            }
            return added;
        }
#endif

        // A new version, graphics driver or system starts over. Until then the system keeps what was built, and the names
        // that were learned are ready before the battle stands.
        static int Built => Hash128.Compute(Application.buildGUID+SystemInfo.graphicsDeviceName+SystemInfo.graphicsDeviceVersion+SystemInfo.operatingSystem).GetHashCode();
        static int looked; // one bit for each land
        // A player without a window draws nothing behind the page. Its check takes the look again, drawing each picture itself.
        internal static void LookAgain() => looked=0;
        // No lamp, camera or part of the game uses this layer.
        const int Alone=31;
        // Metres from the lower to the upper edge of the first picture. Each one after it doubles that, up to the widest there
        // is, so it goes through every step in which distant things become simpler.
        const float Nearest=5, NearTown=100;
        // As long as the shaders of a picture take less than this, the next one gets twice as many.
        const double Smooth=20;

        // What a battle needs, drawn once for each version and land behind the loading page: every material there is, and then
        // the battle from close by to far away, by its own light, also less sharp, on the supply chart and from an aircraft, and the camp of the
        // title if that comes next. What the computer has to build for it is built there and not at the first zoom. It needs
        // no list, so it can't go out of date.
        // The pictures are drawn without the game: nothing sounds, and nobody moves.
        internal static IEnumerable<object> Look(FieldGame play,VideoSettings video,Camp camp)
        {
            int land=1<<(int)play.Game.Map.Layout.Id;
            if ((looked&land)!=0 || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || SavedOptions.Flag("-no-warmup")) yield break;
            looked|=land;
            string kept="Looked"+play.Game.Map.Layout.Id;
            if (SavedOptions.Read(kept,0)==Built) yield break;
            var rig=play.Rig;
            var lens=rig.Lens;
            var (focus,span,bearing)=(rig.Focus,rig.Span,rig.Bearing);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            bool lit=lens.enabled;
            int seen=lens.cullingMask, pictures=0, shaders=0;
            double building=0, worst=0;
            var made=new List<Object>();
            var asked=new CommandBuffer { name="Passes the game asks for by number" };
            var sheet=RenderTexture.GetTemporary(8,8,24);
            try
            {
                lens.enabled=true;
                // The materials come by themselves, a few at a time, so that the page goes on moving.
                var samples=Samples(made);
                lens.cullingMask=1<<Alone;
                asked.SetRenderTarget(sheet);
                var around=new Bounds(focus.World(play.Game.Map.Elevation(focus)),Vector3.one*8);
                for (int next=0,few=4;next<samples.Count;)
                {
                    for (int i=0;i<few && next<samples.Count;++i,++next)
                    {
                        var (material,mesh)=samples[next];
                        if (!material || !mesh) continue; // thrown away since the list was made: nothing will draw it
                        var draw=new RenderParams(material) { camera=lens, layer=Alone, worldBounds=around, shadowCastingMode=ShadowCastingMode.On, receiveShadows=true };
                        Graphics.RenderMesh(draw,mesh,0,Matrix4x4.identity);
                        if (material.enableInstancing) Graphics.RenderMeshInstanced(draw,mesh,0,one);
                        // The pipeline draws the passes it knows by name, and the first without one. The others wait for the
                        // moment the game needs them, like the lines round men behind a house.
                        for (int pass=1;pass<material.passCount;++pass)
                            if (material.shader.FindPassTagValue(pass,lightMode)==ShaderTagId.none) asked.DrawMesh(mesh,Matrix4x4.identity,material,0,pass);
                    }
                    Graphics.ExecuteCommandBuffer(asked);
                    asked.Clear();
                    asked.SetRenderTarget(sheet);
                    video.Fit(-1,0,playing:false);
                    yield return null;
                    few=Count()<Smooth ? few*2 : Mathf.Max(1,few/2);
                }
                lens.cullingMask=seen;
                float widest=rig.Widest;
                var towns=play.Game.Towns;
                for (float height=Nearest;;height*=2)
                {
                    bool last=height>=widest;
                    rig.Restore(focus,height,bearing);
                    play.Unseen();
                    yield return null;
                    Count();
                    if (height<=NearTown && towns.Count>0)
                    {
                        rig.Restore(towns[0].Center,height,bearing);
                        play.Unseen();
                        yield return null;
                        Count();
                    }
                    if (last) break;
                }
                rig.Restore(focus,span,bearing);
                play.Unseen();
                video.Draw(.9f*video.Drawn);
                yield return null;
                Count();
                // The supply chart from straight above. It and the aircraft see the land without perspective, which has shaders of
                // its own: the first chart of a battle stood still for a tenth of a second.
                rig.SurveyShot(focus,NearTown);
                play.Unseen();
                yield return null;
                Count();
                // The aircraft's lens, by day and by heat, while part of its picture is still to come.
                foreach (bool heat in new[]{false,true})
                {
                    rig.SurveyShot(focus,NearTown,Quaternion.Euler(45,bearing,0),play.Game.Map.Elevation(focus));
                    play.Unseen();
                    video.AirLook(true,heat,missing:.5f);
                    yield return null;
                    Count();
                }
                video.AirLook(false,false);
                rig.EndSurveyShot();
                if (camp!=null)
                {
                    if (video.UpdateLighting(play.Game.Map.Layout.Id,camp.Second,title:true)) rig.RefreshHaze();
                    rig.CampShot(camp,0);
                    video.Focus(rig.Reach);
                    play.Unseen();
                    yield return null;
                    Count();
                }
                SavedOptions.Write(kept,Built);
                Debug.Log($"Siltline first look: {shaders} shaders built in {building:F0} ms, at most {worst:F0} ms in one picture; " +
                    $"{samples.Count} materials and {pictures} pictures in {clock.Elapsed.TotalMilliseconds:F0} ms");
            }
            finally
            {
                lens.cullingMask=seen;
                video.AirLook(false,false);
                rig.EndSurveyShot();
                if (camp!=null) rig.EndCampShot();
                rig.Restore(focus,span,bearing);
                video.Fit(-1,0,playing:false);
                lens.enabled=lit;
                asked.Release();
                RenderTexture.ReleaseTemporary(sheet);
                foreach (var thing in made) CoreUtils.Destroy(thing);
            }

            double Count()
            {
                var (count,ms)=Learn();
                ++pictures;
                shaders+=count;
                building+=ms;
                worst=System.Math.Max(worst,ms);
                return ms;
            }
        }

        static readonly Matrix4x4[] one={Matrix4x4.identity};
        internal const string Unlit="UNLIT_BY_LAMPS"; // AmberGround.shader
        static readonly ShaderTagId lightMode=new("LightMode");
        static readonly int[] fixedStates=System.Array.ConvertAll(new[]{"_Cull","_ZWrite","_ZTest","_SrcBlend","_DstBlend","_SrcBlendAlpha","_DstBlendAlpha","_AlphaToMask"},
            Shader.PropertyToID);

        // One material of every kind that is loaded, on a triangle without any area: the graphics chip gets everything it needs to
        // build, and nothing is ever to be seen. What has a place in the battle, shown or not yet, brings the layout of
        // its own points: smoke, sparks, stains, craters, ruts, signs, previews. The others get the usual one.
        static List<(Material,Mesh)> Samples(List<Object> made)
        {
            var all=new List<(Material,Mesh)>();
            var kinds=new HashSet<(Shader,string)>();
            var meshes=new Dictionary<string,Mesh>();
            var usual=new[]
            {
                new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.Tangent,dimension:4),
                new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0,dimension:2), new VertexAttributeDescriptor(VertexAttribute.TexCoord1,dimension:2)
            };
            foreach (var part in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            {
                var mesh=part is SkinnedMeshRenderer skin ? skin.sharedMesh : part.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                if (!mesh) continue;
                foreach (var material in part.sharedMaterials) Add(material,mesh.GetVertexAttributes(),mesh.subMeshCount>0 ? mesh.GetTopology(0) : MeshTopology.Triangles);
            }
            Resources.Load<Material>("Field/Leaving"); // nobody goes before the battle begins
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
            {
                Add(material,usual,MeshTopology.Triangles);
                if (!material.shader.keywordSpace.FindKeyword(Unlit).isValid) continue;
                // The other of the two comes with the first flash, or once the last is out.
                var other=new Material(material) { hideFlags=HideFlags.HideAndDontSave };
                made.Add(other);
                if (material.IsKeywordEnabled(Unlit)) other.DisableKeyword(Unlit);
                else other.EnableKeyword(Unlit);
                Add(other,usual,MeshTopology.Triangles);
            }
            foreach (var shader in FieldShaders())
            {
                var material=new Material(shader) { hideFlags=HideFlags.HideAndDontSave };
                made.Add(material);
                Add(material,usual,MeshTopology.Triangles);
            }
            return all;

            void Add(Material material,VertexAttributeDescriptor[] points,MeshTopology shape)
            {
                if (!material || !material.shader || !(material.shader.name.StartsWith("Siltline/",System.StringComparison.Ordinal) ||
                    material.shader.name.StartsWith("Universal Render Pipeline/",System.StringComparison.Ordinal))) return;
                if (points.Length==0) points=usual;
                var layout=new StringBuilder().Append(shape);
                foreach (var p in points) layout.Append(' ').Append(p.attribute).Append(p.format).Append(p.dimension).Append(p.stream);
                string form=layout.ToString();
                var keys=material.shaderKeywords;
                System.Array.Sort(keys,System.StringComparer.Ordinal);
                layout.Append('|').Append(string.Join(' ',keys)).Append('|').Append(material.enableInstancing);
                foreach (int state in fixedStates) if (material.HasFloat(state)) layout.Append(' ').Append(material.GetFloat(state));
                if (!kinds.Add((material.shader,layout.ToString()))) return;
                if (!meshes.TryGetValue(form,out var mesh))
                {
                    mesh=new Mesh { name="Nothing", hideFlags=HideFlags.HideAndDontSave };
                    mesh.SetVertexBufferParams(3,points);
                    mesh.SetIndexBufferParams(3,IndexFormat.UInt16);
                    mesh.SetIndexBufferData(new ushort[3],0,0,3);
                    mesh.SetSubMesh(0,new SubMeshDescriptor(0,shape==MeshTopology.Lines ? 2 : 3,shape is MeshTopology.Lines or MeshTopology.Points ? shape : MeshTopology.Triangles),
                        MeshUpdateFlags.DontRecalculateBounds);
                    made.Add(mesh);
                    meshes.Add(form,mesh);
                }
                all.Add((material,mesh));
            }
        }

        // Begun as soon as the page is up: other threads build the list while the battle is made. The computer that meets a
        // version for the first time took 12 s over it, and nothing else went on in that time.
        internal static void Run()
        {
#if ENABLE_MONO && !UNITY_EDITOR
            Compile();
#endif
#if UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX || UNITY_EDITOR
            if (states != null || Application.isEditor || Application.isBatchMode ||
                System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-no-warmup") >= 0)
                return;
            string path = System.IO.Path.Combine(Application.streamingAssetsPath,File);
            if (!System.IO.File.Exists(path))
            {
                Debug.Log($"Siltline warmup skipped: missing {File}");
                return;
            }
            // One try. A list that can't be read or built never holds up the second way in.
            states = new GraphicsStateCollection();
            if (!states.LoadFromFile(path))
            {
                Debug.Log($"Siltline warmup skipped: could not load {File}");
                return;
            }
            if (states.graphicsDeviceType != SystemInfo.graphicsDeviceType)
            {
                Debug.Log($"Siltline warmup skipped: {File} is for {states.graphicsDeviceType}, not {SystemInfo.graphicsDeviceType}");
                return;
            }
            int listed=states.variantCount;
            FollowTone(states);
            int learned=AddLearned(states);
            sum=$"{states.variantCount} variants, {listed} listed and {learned} learned";
            begun=Time.realtimeSinceStartupAsDouble;
            warmup=states.WarmUp(default,traceCacheMisses:TraceMisses);
            // Hand the jobs to the worker threads now, not at the next sync point.
            Unity.Jobs.JobHandle.ScheduleBatchedJobs();
#else
            // The traced collection is Metal-only. StreamingAssets on Web is a URL.
#endif
        }

        // Whatever is drawn next would have to build what isn't ready yet by itself, in its own picture.
        internal static IEnumerable<object> Finish()
        {
#if UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX || UNITY_EDITOR
            if (warmup is not { } jobs) yield break;
            double asked=Time.realtimeSinceStartupAsDouble;
            while (!jobs.IsCompleted) yield return null;
            jobs.Complete();
            warmup=null;
            double now=Time.realtimeSinceStartupAsDouble;
            Debug.Log($"Siltline warmup: {states.completedWarmupCount}/{states.totalGraphicsStateCount} pipeline states ({sum}) " +
                $"built {(now-begun)*1000:F0} ms after they were begun, the page waited {(now-asked)*1000:F0} ms for them, {now:F1} s after launch");
#else
            yield break;
#endif
        }
    }
}
