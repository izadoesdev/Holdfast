#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Timing=Siltline.Timings.Part;
using Profiler=UnityEngine.Profiling.Profiler;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static IEnumerator FrameCost()
        {
            const int seed=6101, tries=6;
            bool timed=Timings.On;
            using var counter=AllocationCheck.TryCreateForPlayer();
            try
            {
                yield return Deploy(District.Foundry);
                void StartBattle(MatchRules rules,int luck=seed)
                {
                    FieldGame.ReplaySeed=luck;
                    field.Restart(rules);
                    FieldGame.ReplaySeed=null;
                }

                Timings.On=true;
                StartBattle(new MatchRules(BattleMode.TownControl));
                yield return Measure("opening");

                var game=field.Game;
                var town=game.StageWorst(24);
                foreach (int side in new[]{1,-1})
                    for (int i=0;i<22;i++)
                        game.StageCheck(side,i%3==0 ? Role.Tank : Role.IFV,
                            town+new Vector2(-side*(68+9*(i%4)),(i/4-2.5f)*16));
                rig.Frame(town,140);
                yield return Measure("town");
                field.Act(Action.All);
                Require(field.Selection.Count>1 ? null : "No company to select");
                yield return Measure("selected");
                yield return Measure("sweep",true);

                Timings.On=false;
                const int late=45*60*Production.TicksPerSecond;
                // Four armies can settle it before then. The next luck is asked, and the log says how long each match took.
                for (int luck=seed;;luck++)
                {
                    StartBattle(new MatchRules(BattleMode.Conquest,teamCount:4,aiMask:14),luck);
                    game=field.Game;
                    game.EnableDuel();
                    if (!field.Paused) field.Act(Action.Pause);
                    while (game.Ticks<late && game.Winner==0)
                    {
                        game.Tick();
                        if (game.Ticks%1200==0) yield return null;
                    }
                    Debug.Log($"FRAME four-army match {luck}: {(game.Winner==0 ? "undecided" : "decided")} after {game.Seconds/60:F1} minutes");
                    if (game.Winner==0) break;
                    if (luck==seed+tries-1) throw new InvalidOperationException($"{tries} four-army matches in a row were decided within 45 minutes");
                }
                Timings.On=true;
                field.SetPhase(game.Seconds);
                rig.Frame(game.Map.Size.Center,rig.Widest);
                field.Act(Action.Pause);
                yield return null;
                // The own headquarters may have fallen by then. The battle asks first and stands still, and who stays goes on watching it.
                if (field.Menu==Panel.Eliminated) field.Act(Action.Back);
                yield return Measure("four45");
            }
            finally
            {
                Timings.On=timed;
                FieldGame.ReplaySeed=null;
            }

            IEnumerator Measure(string name,bool sweep=false)
            {
                const int frames=360;
                var game=field.Game;
                var peak=new double[(int)Timing.Counters+1];
                var costs=new Timings.Distribution[peak.Length];
                for (int i=0;i<costs.Length;i++) costs[i]=new Timings.Distribution();
                var from=game.Own.Yard;
                var to=game.Foe.Yard;
                if (sweep) rig.Frame(from,260);
                // Update closes the previous frame. Keep the first draw apart from steady play.
                yield return null;
                yield return null;
                double first=Timings.Last(Timing.View);
                for (int i=0;i<120;i++) yield return null;
                int tick=game.Ticks, gc=GC.CollectionCount(0);
                long heap=Profiler.GetMonoUsedSizeLong();
                long? events=0;
                void Record()
                {
                    bool worst=Timings.Last(Timing.View)>peak[(int)Timing.View];
                    for (var p=Timing.View;p<=Timing.Counters;p++)
                    {
                        costs[(int)p].Record(Timings.LastNanoseconds(p));
                        if (worst) peak[(int)p]=Timings.Last(p);
                    }
                }
                for (int i=0;i<frames;i++)
                {
                    if (sweep) rig.Frame(Vector2.Lerp(from,to,i/(float)frames),260);
                    counter?.Start();
                    yield return null;
                    events+=counter?.StopFrame();
                    if (i>0) Record();
                }
                long change=Profiler.GetMonoUsedSizeLong()-heap;
                int collections=GC.CollectionCount(0)-gc;
                int end=game.Ticks;
                ulong hash=game.StateHash();
                yield return null;
                Record();
                Require(costs[(int)Timing.View].Count==frames && peak[(int)Timing.View]>0 && end>tick &&
                    game.Winner==0 ? null : $"{name} lost timing samples or stopped at tick {game.Ticks}");
                int people=game.People.Count(p=>p.Team.Stats.Human);
                Debug.Log($"FRAME {name} ticks={tick}..{end} soldiers={people} vehicles={game.People.Count-people} "+
                    $"selected={field.Selection.Count} first_ms={first:F3} collections={collections} net_heap_bytes={change} "+
                    $"gc_events_{frames}_frames={events?.ToString() ?? "unavailable"} hash={hash:X16}");
                var report=new System.Text.StringBuilder($"FRAME {name} mean/p99/max/at-view-peak ms");
                for (var p=Timing.View;p<=Timing.Counters;p++)
                {
                    var d=costs[(int)p];
                    if (d.Max>0) report.Append($" {p} {d.Mean:F3}/{d.Percentile(.99):F2}/{d.Max:F2}/{peak[(int)p]:F3}");
                }
                Debug.Log(report.ToString());
            }
        }

        // -check-chip [-map Foundry,Rimewater] [-chip-rounds 9] [-chip-spans 60,130] [-chip-hunt [VehicleWorks]]: what each part of the picture costs the graphics chip, without a window.
        // The same still moment is drawn once in every frame, as in play, and the clock stops when the chip has handed back its last
        // pixel. Every part takes its turn beside the whole picture, so a chip that changes its pace changes it for both. The picture is kept, to lay
        // two builds side by side. The hunt leaves out everything but land and houses and brings back one kind of thing at a time. What
        // hangs the chip is the last one named.
        static IEnumerator ChipCost()
        {
            const int width=3024, height=1834;
            int rounds=int.Parse(Value("-chip-rounds") ?? "9");
            var maps=(Value("-map") ?? "Foundry,RedSalt,Rimewater").Split(',').Select(name => Enum.Parse<District>(name)).ToArray();
            var spans=Value("-chip-spans")?.Split(',').Select(text => float.Parse(text,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            // -chip-paint <file>: shaders built alone (Tools/paint.py) against the ones this player has, by turns on the same picture.
            var paints=Value("-chip-paint") is { } file ? AssetBundle.LoadFromFile(file).LoadAllAssets<Shader>().OrderBy(paint => paint.name).ToArray() : null;
            var told=new System.Collections.Generic.HashSet<float>();
            using var pace=new FilmPace();
            foreach (var map in maps)
            {
                yield return Deploy(map);
                var game=Fresh(new MatchRules(BattleMode.Conquest),17);
                game.AdvanceSeconds(240);
                var front=game.StageWorst(12);
                // The picture takes in the new squads before the fight goes on.
                field.Act(Action.Pause);
                yield return Frames(4);
                if (!field.Paused) field.Act(Action.Pause);
                game.AdvanceSeconds(20);
                foreach (var (light,hour) in new[]{ ("day",10f), ("night",1f) })
                foreach (float span in light=="day" ? spans ?? new[]{ 24f,60,130,475 } : new[]{ 60f })
                {
                    field.SetPhase(Vale.SecondOf(map,hour));
                    yield return ActFor(Action.Pause,frames:12);
                    field.Act(Action.Pause);
                    var picture=BeginCapture(width,height);
                    yield return FrameAfterSurvey(front,span);
                    rig.Frame(front,span);
                    yield return Frames(12);
                    yield return new WaitForEndOfFrame();
                    Require(Mathf.Abs(rig.Span-span)<.5f && lens.targetTexture==picture ? null : $"The lens stands at {rig.Span} m, not {span}");
                    var pixels=new Texture2D(width,height,TextureFormat.RGB24,false);
                    Capture(picture,pixels);
                    SavePixels(pixels,$"Chip{map}{light}{span:0}");
                    Destroy(pixels);
                    using var lacking=new Lacking(field.View,rig,field.Video);
                    while (lacking.Look()) { }
                    const int free=(int)ChipWeigh.Part.Pixels+1;
                    var costs=Enumerable.Range(0,free+2).Select(_ => new System.Collections.Generic.List<double>()).ToArray();
                    double main=0;
                    double Draw(int part)
                    {
                        lacking.Without=part is >=0 and <free ? part : ChipWeigh.Whole;
                        field.Video.InOrder=part==free ? VideoSettings.Order.Free : VideoSettings.Usual;
                        long began=System.Diagnostics.Stopwatch.GetTimestamp();
                        lens.Render();
                        main=(System.Diagnostics.Stopwatch.GetTimestamp()-began)*1000d/System.Diagnostics.Stopwatch.Frequency;
                        var last=UnityEngine.Rendering.AsyncGPUReadback.Request(picture,0,0,1,0,1,0,1);
                        last.WaitForCompletion();
                        Require(last.hasError ? "The chip handed nothing back" : null);
                        return (System.Diagnostics.Stopwatch.GetTimestamp()-began)*1000d/System.Diagnostics.Stopwatch.Frequency;
                    }
                    var next=new WaitForEndOfFrame();
                    if (told.Add(span))
                    {
                        var planes=GeometryUtility.CalculateFrustumPlanes(lens);
                        foreach (var kind in FindObjectsByType<SkinnedMeshRenderer>().Where(skin => skin.enabled && !skin.forceRenderingOff && skin.sharedMesh)
                            .GroupBy(skin => (LayerMask.LayerToName(skin.gameObject.layer)+skin.gameObject.layer,skin.sharedMesh.blendShapeCount>0 ? "men" : "bands",(lens.cullingMask>>skin.gameObject.layer&1)>0 ? "drawn layer" : "other layer",
                                GeometryUtility.TestPlanesAABB(planes,skin.bounds) ? "in the picture" : "outside",skin.isVisible ? "seen" : "unseen")))
                            Debug.Log($"CHIP bodies {span:0} m: {kind.Key}: {kind.Count()} bodies, {kind.Sum(skin => (long)skin.sharedMesh.vertexCount)} points, {kind.Sum(skin => (long)skin.sharedMesh.GetIndexCount(0)/3)} faces, "+
                                $"{kind.Sum(skin => Enumerable.Range(0,skin.sharedMesh.blendShapeCount).Count(i => skin.GetBlendShapeWeight(i)>0))} shapes on");
                    }
                    if (paints!=null)
                    {
                        var (usual,other)=(new Texture2D(width,height,TextureFormat.RGB24,false),new Texture2D(width,height,TextureFormat.RGB24,false));
                        foreach (var paint in paints)
                        {
                            string own=paint.name.Substring(0,paint.name.IndexOf('@'));
                            var worn=Resources.FindObjectsOfTypeAll<Material>().Where(material => material.shader && material.shader.name==own).ToArray();
                            var was=worn.Select(material => material.shader).ToArray();
                            void Wear(bool trial) { for (int i=0;i<worn.Length;i++) { int queue=worn[i].renderQueue; worn[i].shader=trial ? paint : was[i]; worn[i].renderQueue=queue; } }
                            var (olds,news)=(new System.Collections.Generic.List<double>(),new System.Collections.Generic.List<double>());
                            for (int i=0;i<2*rounds+8;i++)
                            {
                                bool trial=(i&1)>0;
                                Wear(trial);
                                double took=Draw(-1);
                                if (i==6) Capture(picture,usual);
                                if (i==7) Capture(picture,other);
                                if (i>=8) (trial ? news : olds).Add(took);
                                yield return next;
                            }
                            Wear(false);
                            var (a,b)=(usual.GetRawTextureData<byte>(),other.GetRawTextureData<byte>());
                            long sum=0; int most=0, over=0;
                            for (int i=0;i<a.Length;i++) { int d=Math.Abs(a[i]-b[i]); sum+=d; if (d>most) most=d; if (d>8) over++; }
                            SavePixels(other,$"Chip{map}{light}{span:0}{paint.name.Substring(paint.name.IndexOf('@')+1)}");
                            olds.Sort(); news.Sort();
                            Debug.Log($"PAINT {map} {light} {span:0} m, {paint.name} on {worn.Length}: {olds[olds.Count/2]:F2} > {news[news.Count/2]:F2} ms, fastest {olds[0]:F2} > {news[0]:F2}; saves {olds[olds.Count/2]-news[news.Count/2]:F2}; "+
                                $"differs {(double)sum/a.Length:F3} of 255 on average, at most {most}, {100d*over/a.Length:F2} % by more than 8");
                        }
                        Destroy(usual);
                        Destroy(other);
                        EndCapture(picture);
                        continue;
                    }
                    if (Value("-chip-sizes") is { } sizes)
                    {
                        // person:14 the finer models of men, held back until the lens is as near as that.
                        // lod:0 the engine's lighter versions of each model, by how many pixels they may be off. 0 draws none.
                        var (usual,other)=(new Texture2D(width,height,TextureFormat.RGB24,false),new Texture2D(width,height,TextureFormat.RGB24,false));
                        using var counter=Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Triangles Count");
                        foreach (string size in sizes.Split(','))
                        {
                            float at=float.Parse(size.Split(':')[1],System.Globalization.CultureInfo.InvariantCulture);
                            var (olds,news)=(new System.Collections.Generic.List<double>(),new System.Collections.Generic.List<double>());
                            var faces=new long[2];
                            for (int turn=0;turn<6;turn++)
                            {
                                float was=Held(size);
                                if ((turn&1)>0) Hold(size,at);
                                for (int i=0;i<10;i++) { double took=Draw(-1); if (i>=5) ((turn&1)>0 ? news : olds).Add(took); yield return next; }
                                faces[turn&1]=counter.LastValue;
                                if (turn is 0 or 1) Capture(picture,turn==0 ? usual : other);
                                Hold(size,was);
                            }
                            var (a,b)=(usual.GetRawTextureData<byte>(),other.GetRawTextureData<byte>());
                            long sum=0; int over=0;
                            for (int i=0;i<a.Length;i++) { int d=Math.Abs(a[i]-b[i]); sum+=d; if (d>8) over++; }
                            SavePixels(other,$"Chip{map}{light}{span:0}{size.Replace(':','-')}");
                            SavePixels(usual,$"Chip{map}{light}{span:0}usual");
                            olds.Sort(); news.Sort();
                            Debug.Log($"SIZES {map} {light} {span:0} m, near edge {FieldCamera.NearSize(lens):F1}, {size}: {olds[olds.Count/2]:F2} > {news[news.Count/2]:F2} ms, fastest {olds[0]:F2} > {news[0]:F2}, {faces[0]/1000} > {faces[1]/1000} k; differs {(double)sum/a.Length:F3} on average, {100d*over/a.Length:F2} % by more than 8");
                        }
                        Destroy(usual);
                        Destroy(other);

                        static float Held(string kind) => kind[0]=='p' ? FieldView.PersonSize : QualitySettings.meshLodThreshold;
                        static void Hold(string kind,float size)
                        {
                            if (kind[0]=='p') FieldView.PersonSize=size;
                            else QualitySettings.meshLodThreshold=Mathf.Max(size,1e-4f);
                        }
                    }
                    if (Flag("-chip-faces"))
                    {
                        using var counter=Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,"Triangles Count");
                        var line=new System.Text.StringBuilder($"FACES {map} {light} {span:0} m: ");
                        foreach (int part in new[]{ -1,(int)ChipWeigh.Part.Shadows,(int)ChipWeigh.Part.City,(int)ChipWeigh.Part.Ground,(int)ChipWeigh.Part.Plants,(int)ChipWeigh.Part.Army,(int)ChipWeigh.Part.All })
                        {
                            long most=0;
                            for (int i=0;i<4;i++) { Draw(part); yield return next; most=Math.Max(most,counter.LastValue); }
                            line.Append($"{(part<0 ? "whole" : ChipWeigh.Names[part])} {most/1000} k, ");
                        }
                        Debug.Log(line.ToString());
                        Draw(-1); yield return next; Draw(-1); yield return next;
                        var planes=GeometryUtility.CalculateFrustumPlanes(lens);
                        var all=FindObjectsByType<Renderer>().Where(thing => thing.enabled && !thing.forceRenderingOff && (lens.cullingMask>>thing.gameObject.layer&1)>0)
                            .Select(thing => (thing,mesh: thing is SkinnedMeshRenderer skin ? skin.sharedMesh : thing.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null)).Where(pair => pair.mesh)
                            .Select(pair => (pair.thing,pair.mesh,inside: GeometryUtility.TestPlanesAABB(planes,pair.thing.bounds),
                                faces: Enumerable.Range(0,pair.mesh.subMeshCount).Sum(i => (long)(pair.mesh.lodCount>1 && pair.thing.forceMeshLod>0 ? pair.mesh.GetLod(i,pair.thing.forceMeshLod).indexCount : pair.mesh.GetLod(i,0).indexCount)/3))).ToArray();
                        foreach (var kind in all.GroupBy(one => (one.thing.sharedMaterial ? one.thing.sharedMaterial.shader.name : "bare",System.Text.RegularExpressions.Regex.Replace(one.mesh.name,@"[\d/ x-]+.*$",""),one.inside,one.thing.shadowCastingMode))
                            .OrderByDescending(kind => kind.Sum(one => one.faces)).Take(45))
                            Debug.Log($"FACES {map} {light} {span:0} m: {kind.Sum(one => one.faces)/1000} k in {kind.Count()} of {kind.Key}");
                    }
                    if (Flag("-chip-bodies"))
                    {
                        // Long enough in each state that the bodies are bent the usual way again before the clock counts.
                        var skins=FindObjectsByType<SkinnedMeshRenderer>().Where(skin => skin.enabled && !skin.forceRenderingOff && skin.sharedMesh && (lens.cullingMask>>skin.gameObject.layer&1)>0).ToArray();
                        var men=skins.Where(skin => skin.sharedMesh.blendShapeCount>0).ToArray();
                        var bands=skins.Except(men).ToArray();
                        var cast=skins.Select(skin => skin.shadowCastingMode).ToArray();
                        var bent=men.Select(skin => Enumerable.Range(0,skin.sharedMesh.blendShapeCount).Select(skin.GetBlendShapeWeight).ToArray()).ToArray();
                        void Hide(SkinnedMeshRenderer[] some,bool off) { foreach (var skin in some) skin.forceRenderingOff=off; }
                        void Shade(SkinnedMeshRenderer[] some,bool off) { foreach (var skin in some) skin.shadowCastingMode=off ? UnityEngine.Rendering.ShadowCastingMode.Off : cast[Array.IndexOf(skins,skin)]; }
                        void Flat(bool off) { for (int i=0;i<men.Length;i++) for (int j=0;j<bent[i].Length;j++) if (bent[i][j]>0) men[i].SetBlendShapeWeight(j,off ? 0 : bent[i][j]); }
                        foreach (var (name,put) in new (string,Action<bool>)[]{ ("men",off => Hide(men,off)),("bands",off => Hide(bands,off)),("shadows of men",off => Shade(men,off)),("shadows of bands",off => Shade(bands,off)),("shapes",Flat) })
                        {
                            var (with,bare)=(new System.Collections.Generic.List<double>(),new System.Collections.Generic.List<double>());
                            for (int i=0;i<8;i++)
                            {
                                put((i&1)>0);
                                for (int k=0;k<12;k++) { double took=Draw(-1); if (k>=6) ((i&1)>0 ? bare : with).Add(took); yield return next; }
                            }
                            put(false);
                            with.Sort(); bare.Sort();
                            Debug.Log($"CHIP bodies {map} {light} {span:0} m: {with[with.Count/2]:F2} ms, {bare[bare.Count/2]:F2} without {name}");
                        }
                    }
                    if (Flag("-chip-hunt"))
                    {
                        var kinds=FindObjectsByType<Renderer>().Where(thing => thing.enabled && !thing.forceRenderingOff)
                            .GroupBy(thing => $"{thing.GetType().Name} {(thing.sharedMaterial ? thing.sharedMaterial.shader.name+" "+thing.sharedMaterial.name : "bare")}")
                            .OrderBy(kind => kind.Count()).ToArray();
                        foreach (var kind in kinds) foreach (var thing in kind) thing.forceRenderingOff=true;
                        for (int i=0;i<4;i++) { Draw(-1); yield return next; }
                        // Of the kinds that are named each thing stands alone: whole, without its shadow and at half the width.
                        foreach (var kind in Value("-chip-hunt") is { } named ? kinds.Where(kind => named.Split(',').Any(kind.Key.Contains)) : Enumerable.Empty<IGrouping<string,Renderer>>())
                            foreach (var thing in kind)
                            {
                                thing.forceRenderingOff=false;
                                double first=Draw(-1); yield return next;
                                double second=Draw(-1); yield return next;
                                double bare=Draw((int)ChipWeigh.Part.Shadows); yield return next;
                                double half=Draw((int)ChipWeigh.Part.Pixels); yield return next;
                                thing.forceRenderingOff=true;
                                var mesh=thing is SkinnedMeshRenderer skin ? skin.sharedMesh : thing.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                                Debug.Log($"HUNT ONE {map} {light} {span:0} m: {first:F1} {second:F1} ms, {bare:F1} without shadows, {half:F1} at half scale, {(thing.isVisible ? "seen" : "unseen")}: {thing.name} under {(thing.transform.parent ? thing.transform.parent.name : "nothing")}, "+
                                    (mesh ? $"mesh {mesh.name}, {mesh.vertexCount} points, {Enumerable.Range(0,mesh.subMeshCount).Sum(i => (long)mesh.GetIndexCount(i))} corners, {mesh.subMeshCount} parts, box {mesh.bounds}" : "no mesh")+
                                    $", stands {thing.bounds}, {string.Join(" + ",thing.sharedMaterials.Select(paint => paint ? paint.name : "bare"))}, shade {thing.shadowCastingMode}, says {(thing is MeshRenderer still ? still.GetShaderUserValue() : 0):x}");
                            }
                        foreach (var kind in kinds)
                        {
                            foreach (var thing in kind) thing.forceRenderingOff=false;
                            double first=Draw(-1); yield return next;
                            double second=Draw(-1); yield return next;
                            Debug.Log($"HUNT {map} {light} {span:0} m: {first:F1} {second:F1} ms with {kind.Count()} of {kind.Key}, like {kind.First().name}");
                        }
                    }
                    if (Flag("-chip-short")) { EndCapture(picture); continue; }
                    for (int part=-1;part<=free;part++)
                    {
                        double took=Draw(part);
                        if (took>40) Debug.Log($"CHIP slow picture, {took:F0} ms: {(part<0 ? "whole" : part==free ? "free" : ChipWeigh.Names[part])}");
                        yield return next;
                    }
                    for (int i=0;i<30;i++) { Draw(-1); yield return next; }
                    var mains=new System.Collections.Generic.List<double>();
                    double before=Draw(-1);
                    for (int round=0;round<rounds;round++)
                        for (int part=0;part<=free;part++)
                        {
                            if (part==(int)ChipWeigh.Part.Blur) continue;
                            yield return next;
                            double less=Draw(part);
                            yield return next;
                            double after=Draw(-1);
                            mains.Add(main);
                            costs[free+1].Add(after);
                            costs[part].Add((before+after)*.5-less);
                            before=after;
                        }
                    static double Middle(System.Collections.Generic.List<double> all) { all.Sort(); return all.Count>0 ? all[all.Count/2] : 0; }
                    var text=new System.Text.StringBuilder($"CHIP {map} {light} {span:0} m: whole {Middle(costs[free+1]):F2} ms, fastest {costs[free+1][0]:F2}, main thread {Middle(mains):F2}; saved ");
                    for (int part=0;part<=free;part++)
                        if (costs[part].Count>0) text.Append(part>0 ? ", " : "").Append(part==free ? "with the depth left to the chip" : ChipWeigh.Names[part])
                            .Append($" {Middle(costs[part]):F2}");
                    Debug.Log(text.ToString());
                    EndCapture(picture);
                }
            }
        }
    }
}
#endif
