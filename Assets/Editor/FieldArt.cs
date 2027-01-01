using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Siltline.Editor
{
    public sealed class FieldArt : AssetPostprocessor
    {
        const string Folder = "Assets/Resources/Field/";
        internal const string EditorModels = "Assets/Editor/Models";
        [Serializable] sealed class Take { public string name; public int start; }
        [Serializable] sealed class Timeline { public Take[] clips; }

        public override uint GetVersion() => 14;

        static readonly string[] Moving={ "_Wheel","_Rotor","_MainRotor","_Turret" };

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(Folder+"Models/",StringComparison.Ordinal)) return;
            string model = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            var detail = root.transform.Find(model+"_Turret_Detail");
            if (detail && detail.TryGetComponent(out MeshFilter fittings)) FreeFittings(fittings,false);
            if (model=="Himars") FreeFittings(root.transform.Find(model+"_Cradle").GetComponent<MeshFilter>(),true);
            var belt = root.transform.Find(model + "_BeltL_Detail");
            if (belt && belt.TryGetComponent<MeshRenderer>(out var track) && track.sharedMaterial &&
                track.sharedMaterial.name.StartsWith("Finish", StringComparison.Ordinal))
            {
                SkinTrack(root.transform, model, "L");
                SkinTrack(root.transform, model, "R");
            }
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh=skin.sharedMesh;
                if (!mesh || FieldView.Individual.Shape(mesh,"Face1")<0) continue;
                CompactUniform(mesh);
                if (model.EndsWith("Specialist")) WeaponParts(skin,true);
                else if (model.EndsWith("Line") || model.EndsWith("Guard") && model!="FreeGuard" || model==Profile.LightGunSkin ||
                    model.EndsWith("Sniper") && model!="RivalSniper") WeaponParts(skin,false);
            }
            // Of men and vehicles the engine draws the lightest version that still looks like the full one. They share its
            // corners and must come last, since they do not follow when a shape is rewritten. Houses lose windows and
            // roofs that way, and have distant models of their own.
            var filters=root.GetComponentsInChildren<MeshFilter>(true);
            var skins=root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool vehicle=filters.Any(part=>Moving.Any(kind=>part.name.StartsWith(model+kind,StringComparison.Ordinal)));
            if (!vehicle && skins.Length==0) return;
            var shapes=new HashSet<Mesh>(filters.Select(part=>part.sharedMesh));
            shapes.UnionWith(skins.Select(part=>part.sharedMesh));
            var made=new List<UnityEngine.Object>();
            context.GetObjects(made);
            shapes.UnionWith(made.OfType<Mesh>());
            foreach (var shape in shapes)
            {
                if (!shape || shape.vertexCount==0) continue;
                MeshLodUtility.GenerateMeshLods(shape,-1);
                if (!vehicle || shape.lodCount<2) continue;
                // Steel takes twice the error before it shows. At four times a hatch is a hole, and at twice a man has shrunk.
                var curve=shape.lodSelectionCurve;
                shape.lodSelectionCurve=new(curve.lodSlope,curve.lodBias+curve.lodSlope);
            }
        }

        // Gunners carry a rifle too, and raiders take the regular squad weapons. Separate only
        // the islands on Prop, retaining their moving magazine, sight and bipod.
        void WeaponParts(SkinnedMeshRenderer skin,bool coat)
        {
            var source=skin.sharedMesh;
            int prop=Array.FindIndex(skin.bones,b=>b && b.name=="Prop");
            var weights=source.boneWeights;
            var ids=Enumerable.Range(0,weights.Length).Where(i=>weights[i].boneIndex0==prop).ToArray();
            if (prop<0 || ids.Length==0) throw new InvalidOperationException(source.name+" has no held weapon");
            if (coat)
            {
                var fold=new ShapeFrame(weights.Length);
                var points=source.vertices;
                foreach (int i in ids) fold.Position[i]=points[ids[0]]-points[i];
                fold.Add(source,"RifleOff");
                return;
            }
            T[] Cut<T>(T[] data) => Array.ConvertAll(ids,i=>data[i]);
            var mesh=new Mesh { name=skin.name.EndsWith("_LOD1") ? "Weapon_LOD1" : "Weapon",
                vertices=Cut(source.vertices), normals=Cut(source.normals), tangents=Cut(source.tangents),
                uv=Cut(source.uv), bindposes=source.bindposes, boneWeights=Cut(weights) };
            var map=new int[weights.Length];
            for (int i=0;i<ids.Length;i++) map[ids[i]]=i;
            mesh.triangles=source.triangles.Where(i=>weights[i].boneIndex0==prop).Select(i=>map[i]).ToArray();
            var frame=new ShapeFrame(weights.Length);
            for (int i=0;i<source.blendShapeCount;i++)
            {
                source.GetBlendShapeFrameVertices(i,0,frame.Position,frame.Normal,frame.Tangent);
                if (ids.Any(v=>frame.Position[v]!=Vector3.zero))
                    mesh.AddBlendShapeFrame(source.GetBlendShapeName(i),source.GetBlendShapeFrameWeight(i,0),
                        Cut(frame.Position),Cut(frame.Normal),Cut(frame.Tangent));
            }
            context.AddObjectToAsset(mesh.name,mesh);
        }

        // These parts are welded into the same draw in the FBX. Release whole
        // islands once at import, including the back faces across UV seams.
        void FreeFittings(MeshFilter filter,bool hoist)
        {
            var source=filter.sharedMesh;
            var vertices=source.vertices;
            var triangles=source.triangles;
            var frame=filter.transform.parent.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var links=new int[vertices.Length];
            var seams=new Dictionary<Vector3,int>();
            for (int i=0;i<vertices.Length;i++)
            {
                seams.TryAdd(vertices[i],i);
                links[i]=seams[vertices[i]];
            }
            int Root(int i)
            {
                while (links[i]!=i) i=links[i]=links[links[i]];
                return i;
            }
            for (int i=0;i<triangles.Length;i+=3)
            {
                int root=Root(triangles[i]);
                links[Root(triangles[i+1])]=root;
                links[Root(triangles[i+2])]=root;
            }
            var bounds=new Dictionary<int,Bounds>();
            for (int i=0;i<vertices.Length;i++)
            {
                int root=Root(i);
                var point=frame.MultiplyPoint3x4(vertices[i]);
                if (!bounds.TryGetValue(root,out var box)) box=new Bounds(point,Vector3.zero);
                box.Encapsulate(point);
                bounds[root]=box;
            }

            // Two aerials can share a rear corner. Label them relative to
            // one another, keeping the hull centre for a single aerial.
            static bool Shaft(Bounds b) => b.min.y>1.78f && b.max.y>2.72f &&
                b.size.y>.55f && b.size.x<.15f && b.size.z<.38f;
            float left=float.PositiveInfinity,right=float.NegativeInfinity;
            if (!hoist)
                foreach (var b in bounds.Values)
                    if (Shaft(b))
                    {
                        left=Mathf.Min(left,b.center.x);
                        right=Mathf.Max(right,b.center.x);
                    }
            float divider=left<right ? (left+right)*.5f : 0;
            var keep=new List<int>();
            var moving=new Dictionary<string,List<int>>();
            for (int i=0;i<triangles.Length;i+=3)
            {
                var b=bounds[Root(triangles[i])];
                var group=keep;
                // Only the slim shafts above a radio spring, or the load
                // beam and its end brackets forward of the guide rails.
                if (hoist ? b.max.z< -1.02f : Shaft(b))
                {
                    string name=hoist ? "Hoist" : b.center.x<divider ? "WhipL" : "WhipR";
                    if (!moving.TryGetValue(name,out group)) moving.Add(name,group=new());
                }
                for (int j=0;j<3;j++) group.Add(triangles[i+j]);
            }
            if (moving.Count==0) return;
            var normals=source.normals;
            var tangents=source.tangents;
            var uv=source.uv;
            source.SetTriangles(keep,0);
            foreach (var (name,indices) in moving)
            {
                var ids=new List<int>();
                var remap=new Dictionary<int,int>();
                for (int i=0;i<indices.Count;i++)
                {
                    int id=indices[i];
                    if (remap.TryAdd(id,ids.Count)) ids.Add(id);
                    indices[i]=remap[id];
                }
                // Use the centre of the first ring, not the centre of the rod.
                float low=float.MaxValue;
                foreach (int i in ids) low=Mathf.Min(low,frame.MultiplyPoint3x4(vertices[i]).y);
                var foot=new Bounds();
                bool first=true;
                foreach (int i in ids)
                    if (frame.MultiplyPoint3x4(vertices[i]).y<low+.01f)
                    {
                        if (first) foot.center=vertices[i];
                        first=false;
                        foot.Encapsulate(vertices[i]);
                    }
                var hinge=hoist ? Vector3.zero : foot.center;
                var mesh=new Mesh { name=source.name+"_"+name };
                mesh.SetVertices(ids.ConvertAll(i=>vertices[i]-hinge));
                mesh.SetNormals(ids.ConvertAll(i=>normals[i]));
                mesh.SetTangents(ids.ConvertAll(i=>tangents[i]));
                mesh.SetUVs(0,ids.ConvertAll(i=>uv[i]));
                mesh.SetTriangles(indices,0);
                context.AddObjectToAsset(mesh.name,mesh);
                var part=new GameObject(name);
                part.transform.SetParent(filter.transform,false);
                part.transform.localPosition=hinge;
                part.AddComponent<MeshFilter>().sharedMesh=mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial=filter.GetComponent<MeshRenderer>().sharedMaterial;
            }
        }

        // A rigid weight per link lets the suspension keep its authored pivots.
        // Build one shared mesh per side at import, never per tank or per frame.
        void SkinTrack(Transform body, string model, string side)
        {
            Transform Part(string tag) => body.Find(model + "_" + tag + "_Detail");
            var belt = Part("Belt" + side);
            var bones = new List<Transform> { belt, Part("Drive" + side), Part("Idler" + side) };
            for (int i = 0; Part("Arm" + side + i); i++)
            {
                bones.Add(Part("Arm" + side + i));
                bones.Add(Part((side == "L" ? "Roll" : "RollR") + i));
            }
            for (int i = 1; Part($"Pad{side}{i:00}"); i++) bones.Add(Part($"Pad{side}{i:00}"));

            var paint = belt.GetComponent<MeshRenderer>().sharedMaterial;
            // CombineMeshes requires runtime read/write access. Copy the rigid
            // sections here while the editor can still access the imported data.
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            var bind = new Matrix4x4[bones.Count];
            var weights = new List<BoneWeight>();
            for (int i = 0; i < bones.Count; i++)
            {
                var joint = bones[i];
                var filter = joint.GetComponent<MeshFilter>();
                var renderer = joint.GetComponent<MeshRenderer>();
                var source = filter.sharedMesh;
                if (source.subMeshCount != 1 || renderer.sharedMaterial != paint)
                    throw new InvalidOperationException($"Inconsistent track finish on {joint.name}");
                var local = body.worldToLocalMatrix * joint.localToWorldMatrix;
                bind[i] = joint.worldToLocalMatrix * body.localToWorldMatrix;
                var weight = new BoneWeight { boneIndex0 = i, weight0 = 1 };
                int first = vertices.Count;
                foreach (var point in source.vertices) vertices.Add(local.MultiplyPoint3x4(point));
                foreach (var normal in source.normals) normals.Add(local.MultiplyVector(normal).normalized);
                foreach (var tangent in source.tangents)
                {
                    Vector4 direction = local.MultiplyVector(tangent).normalized;
                    direction.w = tangent.w;
                    tangents.Add(direction);
                }
                uv.AddRange(source.uv);
                foreach (int index in source.triangles) triangles.Add(first+index);
                for (int j = 0; j < source.vertexCount; j++) weights.Add(weight);
            }
            if (vertices.Count != weights.Count || normals.Count != weights.Count ||
                tangents.Count != weights.Count || uv.Count != weights.Count || triangles.Count == 0)
                throw new InvalidOperationException($"Missing running gear for {belt.name}");
            // Imported shoes can be read in this callback but cannot be rewritten.
            var mesh = new Mesh { name = model+"_Running"+side };
            if (weights.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(triangles,0);
            mesh.bindposes = bind;
            mesh.boneWeights = weights.ToArray();
            if (mesh.vertexCount != weights.Count || mesh.GetIndexCount(0) != triangles.Count)
                throw new InvalidOperationException($"Incomplete track mesh for {belt.name}");
            // The wreck uses the same rigid sections in their authored rest positions.
            mesh.UploadMeshData(false);
            context.AddObjectToAsset(mesh.name,mesh);
            // The merged track replaces its pieces. A mesh left in the file would still ship.
            foreach (var joint in bones)
            {
                var filter = joint.GetComponent<MeshFilter>();
                UnityEngine.Object.DestroyImmediate(joint.GetComponent<MeshRenderer>());
                UnityEngine.Object.DestroyImmediate(filter.sharedMesh);
                UnityEngine.Object.DestroyImmediate(filter);
            }
            var skin = belt.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMaterial = paint;
            skin.sharedMesh = mesh;
            skin.bones = bones.ToArray();
            skin.rootBone = body;
            skin.skinnedMotionVectors = false;
            var bounds = mesh.bounds;
            bounds.Expand(2 * Mathf.Abs(body.Find(model + "_TrackSpec").localPosition.z));
            skin.localBounds = bounds;
        }

        sealed class ShapeFrame
        {
            public readonly Vector3[] Position,Normal,Tangent;
            public ShapeFrame(int n) => (Position,Normal,Tangent)=(new Vector3[n],new Vector3[n],new Vector3[n]);

            public void Add(Mesh mesh,string name,float weight=100) => mesh.AddBlendShapeFrame(name,weight,Position,Normal,Tangent);

            // Move only whole, identical rows. A vertex belongs to either the common
            // frame or the individual frame, so the renderer never sums two deltas.
            public bool Extract(ShapeFrame[] group)
            {
                bool any=false;
                var first=group[0];
                for (int i=0;i<Position.Length;i++)
                {
                    var p=first.Position[i]; var n=first.Normal[i]; var t=first.Tangent[i];
                    if (p.Equals(Vector3.zero) && n.Equals(Vector3.zero) && t.Equals(Vector3.zero)) continue;
                    int j=1;
                    while (j<group.Length && group[j].Position[i].Equals(p) &&
                        group[j].Normal[i].Equals(n) && group[j].Tangent[i].Equals(t)) j++;
                    if (j!=group.Length) continue;
                    Position[i]=p; Normal[i]=n; Tangent[i]=t;
                    foreach (var face in group) face.Position[i]=face.Normal[i]=face.Tangent[i]=default;
                    any=true;
                }
                return any;
            }
        }

        // Keep all face channels together, before dress and gear, in the original
        // order of application. Crew meshes with fewer faces keep their own frames.
        static void AddFaces(Mesh mesh,Mesh source,ShapeFrame[] faces)
        {
            for (int slot=1;slot<=FieldView.Individual.Outfits;slot++)
            {
                var group=faces.Where((_,i)=>FieldView.Individual.Outfit(i+1)==slot).ToArray();
                var shared=new ShapeFrame(mesh.vertexCount);
                if (group.Length>1 && shared.Extract(group)) shared.Add(mesh,"FacePart"+slot);
            }
            for (int i=0;i<faces.Length;i++) faces[i].Add(mesh,source.GetBlendShapeName(i));
        }

        // The FBX importer recalculates tangents even on untouched islands. Applying
        // face, coat and pack together used to turn the same rifle tangent three times.
        static void CompactUniform(Mesh mesh)
        {
            int n=mesh.vertexCount;
            var triangles=mesh.triangles;
            var buffer=new ShapeFrame(n);
            var moved=new bool[n];
            var keep=new bool[n];
            var source=UnityEngine.Object.Instantiate(mesh);
            try
            {
                mesh.ClearBlendShapes();
                int count=FieldView.Individual.Faces-1;
                bool complete=Enumerable.Range(0,count).All(i=>FieldView.Individual.Shape(source,"Face"+(i+1))==i &&
                    source.GetBlendShapeFrameCount(i)==1 && source.GetBlendShapeFrameWeight(i,0)==100);
                var faces=new ShapeFrame[complete ? count : 0];
                for (int shape=0;shape<source.blendShapeCount;shape++)
                for (int frame=0;frame<source.GetBlendShapeFrameCount(shape);frame++)
                {
                    var delta=shape<faces.Length ? faces[shape]=new ShapeFrame(n) : buffer;
                    var positions=delta.Position;
                    var normals=delta.Normal;
                    var tangents=delta.Tangent;
                    source.GetBlendShapeFrameVertices(shape,frame,positions,normals,tangents);
                    for (int i=0;i<n;i++)
                    {
                        moved[i]=!positions[i].Equals(Vector3.zero);
                        // Re-normalizing untouched normals leaves float noise that can
                        // otherwise keep a full tangent rotation on a stationary rifle.
                        keep[i]=moved[i] || normals[i]!=Vector3.zero;
                    }
                    // A stationary corner still needs its tangent if either neighbour moved.
                    for (int t=0;t<triangles.Length;t+=3)
                    {
                        int a=triangles[t],b=triangles[t+1],c=triangles[t+2];
                        if (moved[a] || moved[b] || moved[c]) keep[a]=keep[b]=keep[c]=true;
                    }
                    for (int i=0;i<n;i++) if (!keep[i]) normals[i]=tangents[i]=default;
                    if (shape>=faces.Length) delta.Add(mesh,source.GetBlendShapeName(shape),source.GetBlendShapeFrameWeight(shape,frame));
                    else if (shape==faces.Length-1) AddFaces(mesh,source,faces);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(source); }
        }

        [MenuItem("Holdfast/Refresh field materials")]
        public static void Prepare()
        {
            // Builds can run without CheckArt. Reject old bakes before shipping both copies.
            foreach (var name in new[] { "Chart", "SnowChart", "Portraits", "Print_Free" })
                if (Resources.LoadAll<Texture2D>("Field/" + name).Length != 0)
                    throw new InvalidOperationException($"Loose HUD source in player resources: {name}");
            // A land that goes takes its files along, and an older art bake can put some back.
            foreach (var kind in new[] { "*.json", "*Heights.bytes", "*Land.land", "*Ground.png", "*Cover.png", "*Canopy.png", "*Beyond.png", "*Streets.png", "*Traffic.png" })
            foreach (var file in new System.IO.DirectoryInfo(Folder).GetFiles(kind))
                if (file.Name is not ("Architecture.json" or "Masonry.json" or "Widths.json" or "Tuning.json") && !Array.Exists(Land.All,land=>file.Name.StartsWith(land.Id.ToString())))
                    throw new InvalidOperationException("Remove what no land uses before building: "+file.Name);
            PrepareTexture("Print");
            PrepareTexture("Glyphs");
            PrepareGround();
            var glazing = Load<Shader>(Folder + "Glazing.shader");

            var motion = JsonUtility.FromJson<Timeline>(Load<TextAsset>("Assets/Editor/Motions.json").text);
            // Keep only the grip, sling and controller references. The body plays Field/Takes.
            var grips=Array.FindAll(motion.clips,c=>c.name is "Aim" or "Drag" or "Stand");
            if (grips.Length!=3) throw new InvalidOperationException("Incomplete soldier grip poses");
            // Remapped materials aren't embedded subassets. A clean import can have
            // the old remap but no generated material, leaving a magenta model.
            // Several models share each atlas. Import its team variants once per refresh.
            // Only editor models still wear the first swatch sheet.
            var materials = new Dictionary<string,Material> { ["Field colors"] = Load<Material>(EditorModels + "/Company.mat") };
            var armies=(Faction[])Enum.GetValues(typeof(Faction));
            foreach (var id in AssetDatabase.FindAssets("t:Model", new[] { Folder + "Models", EditorModels }))
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                if (path.StartsWith(EditorModels + "/", StringComparison.Ordinal) &&
                    System.IO.File.Exists(Folder + "Models/" + System.IO.Path.GetFileName(path)))
                    throw new InvalidOperationException($"Editor model also present in player resources: {path}");
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                string model = System.IO.Path.GetFileNameWithoutExtension(path);
                // The far soldier is bent into his poses at load (FieldView.DistantSoldiers).
                bool readable = (HasWreck(model) || model.EndsWith("Falls") || model.EndsWith("DistantPerson") ||
                    model.EndsWith("Far") && Structure.Enterable(model[..^3]) && Architecture.Find(model[..^3])==null ||
                    Structure.Enterable(model) || model.StartsWith("Salt") && Structure.DesertHouses.Contains(model[4..])) && !importer.isReadable;
                bool rigged=model==FieldView.SoldierRig;
                // None flattens a skinned model into static geometry. Import
                // alternate bind poses, but keep takes on the shared rig only.
                bool uniform=model==Profile.LightGunSkin || Array.Exists(armies,army=>FieldView.CrewSkin(army)==model ||
                    Enumerable.Range(0,InfantryKit.RaidSeats).Any(slot=>Profile.RaidSkin(army,slot)==model) ||
                    Array.Exists(Profile.Roster,p=>p.Human && (p.SkinFor(army)==model || p.SkinFor(army,true)==model ||
                        p.UniformFor(army,p.Family,0).skin==model)));
                var animation = rigged || uniform ? ModelImporterAnimationType.Legacy : ModelImporterAnimationType.None;
                bool changed = readable || importer.animationType != animation || importer.importAnimation != rigged;
                if (readable) importer.isReadable = true;
                if (changed)
                {
                    importer.animationType = animation;
                    importer.importAnimation = rigged;
                }
                if (rigged && (changed || importer.animationCompression != ModelImporterAnimationCompression.KeyframeReduction ||
                    !Matches(importer.clipAnimations, grips)))
                {
                    changed = true;
                    importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
                    importer.clipAnimations = Array.ConvertAll(grips,c => new ModelImporterClipAnimation
                    {
                        name = c.name, takeName = "Scene", firstFrame = c.start, lastFrame = c.start+1,
                        loop = false, loopTime = false, wrapMode = WrapMode.ClampForever
                    });
                }
                var remaps = importer.GetExternalObjectMap();
                void Bind(string name)
                {
                    // Blender numbered these duplicate slots. Unity still needs the literal FBX key.
                    var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
                    if (name is "VehicleWorks.001" or "Field colors.001") name = name[..^4];
                    if (!materials.TryGetValue(name, out var paint))
                        materials.Add(name, paint = PreparePaint(name, glazing));
                    if (remaps.TryGetValue(key, out var current) && current == paint) return;
                    importer.AddRemap(key, paint);
                    changed = true;
                }
                foreach (var slot in remaps.Keys)
                    if (slot.type == typeof(Material)) Bind(slot.name);
                // A rebake can add a slot alongside valid remaps. Only enumerate
                // the meshes and clips if there's still an embedded material.
                if (AssetDatabase.LoadAssetAtPath<Material>(path))
                    foreach (var embedded in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
                        if (embedded is Material slot) Bind(slot.name);
                if (changed) importer.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
        }

        // Unity assigns internal clip IDs on import. Compare the authored timeline,
        // so preparing an unchanged character never regenerates its subassets.
        static bool Matches(ModelImporterClipAnimation[] clips, Take[] takes) =>
            clips.Select(c => (c.name,c.takeName,c.firstFrame,c.lastFrame,c.loop,c.loopTime,c.wrapMode)).SequenceEqual(
            takes.Select(t => (t.name,"Scene",(float)t.start,t.start+1f,false,false,WrapMode.ClampForever)));

        // Saving an unchanged asset rewrites its YAML and starts an import worker again the next
        // time we stage the project. Report only settings that really came out different.
        static bool Changes(UnityEngine.Object asset, System.Action set)
        {
            string before = EditorJsonUtility.ToJson(asset);
            set();
            if (EditorJsonUtility.ToJson(asset) == before)
            {
                EditorUtility.ClearDirty(asset);
                return false;
            }
            EditorUtility.SetDirty(asset);
            return true;
        }

        // A bake can finish before the editor refreshes. Never create a
        // replacement material over a saved one that hasn't imported yet.
        static T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!asset && System.IO.File.Exists(path))
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                asset = AssetDatabase.LoadAssetAtPath<T>(path);
            }
            if (!asset) throw new InvalidOperationException($"Could not load {path}");
            return asset;
        }

        static bool HasWreck(string model) => System.IO.File.Exists(Folder+"Models/"+model+"Stopped.bytes");

        static Texture2D PrepareTexture(string image, bool atlas = false, bool optional = false)
        {
            string path = Folder + image + ".png";
            if (!System.IO.File.Exists(path))
            {
                if (optional) return null;
                throw new InvalidOperationException($"Missing texture: {path}");
            }
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer)
            {
                // A freshly baked sheet can be on disk before Unity has imported it.
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!importer) throw new InvalidOperationException($"Could not import {path}");
            }

            // Keep the source resolution. Both sides of a non-square swatch
            // sheet must scale the same way for its colour and normal maps.
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            int size = Mathf.NextPowerOfTwo(Mathf.Max(width, height));
            bool npot = !Mathf.IsPowerOfTwo(width) || !Mathf.IsPowerOfTwo(height);
            bool normal = image.EndsWith("_Normal", StringComparison.Ordinal);
            bool ground = image is "RedSaltGround" or "FallujahGround";
            const string finish = "Models/Finish", maskSuffix = "_Mask";
            bool mask = image.EndsWith(maskSuffix, StringComparison.Ordinal);
            bool alpha = !mask && !normal && !ground;
            bool cutout = atlas && !normal && !mask;
            // Unity leaves a sheet with mip levels uncompressed unless both sides are powers of two.
            bool enlarge = ground || atlas;
            var scale = enlarge ? TextureImporterNPOTScale.ToLarger : TextureImporterNPOTScale.None;
            bool print = image == "Print", glyphs = image == "Glyphs";
            if (Changes(importer, () =>
            {
                if (print || glyphs) SetPrint(importer, glyphs);
                if (mask) importer.sRGBTexture = false;
                if (normal) importer.textureType = TextureImporterType.NormalMap;
                if (npot) importer.npotScale = scale;
                importer.maxTextureSize = Mathf.Max(importer.maxTextureSize, size);
                importer.anisoLevel = 4;
                importer.alphaIsTransparency = alpha && !glyphs;
                importer.textureCompression = glyphs ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                if (mask && image.StartsWith(finish, StringComparison.Ordinal))
                {
                    // Burnt distinguishes rubber by hard thresholds in the roughness and metal channels.
                    if (!HasWreck(image[finish.Length..^maskSuffix.Length]))
                        SetSettings(importer, s => s.alphaSource = TextureImporterAlphaSource.None, TextureImporterFormat.DXT1, size);
                    else if (importer.GetPlatformTextureSettings("Standalone") is { overridden: true, format: TextureImporterFormat.DXT1 })
                    {
                        importer.ClearPlatformTextureSettings("Standalone");
                        importer.alphaSource = TextureImporterAlphaSource.FromInput;
                    }
                }
                if (!cutout) return;
                importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = .5f;
            })) importer.SaveAndReimport();
            return Load<Texture2D>(path);
        }

        static void SetPrint(TextureImporter importer, bool glyphs)
        {
            SetSettings(importer, settings =>
            {
                settings.textureType = glyphs ? TextureImporterType.SingleChannel : TextureImporterType.Default;
                settings.sRGBTexture = settings.mipmapEnabled = !glyphs;
                settings.mipMapsPreserveCoverage = false;
                settings.wrapMode = TextureWrapMode.Clamp;
                if (glyphs) settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
            }, glyphs ? TextureImporterFormat.R8 : TextureImporterFormat.BC7, 4096);
            if (!glyphs) importer.ignoreMipmapLimit = true;
        }

        static void SetSettings(TextureImporter importer, System.Action<TextureImporterSettings> set, TextureImporterFormat format, int size = 0)
        {
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            set(settings);
            importer.SetTextureSettings(settings);
            var desktop = importer.GetPlatformTextureSettings("Standalone");
            desktop.overridden = true;
            desktop.format = format;
            desktop.maxTextureSize = Mathf.Max(desktop.maxTextureSize, size);
            importer.SetPlatformTextureSettings(desktop);
        }

        internal static string FinishKeyword(string name) => name switch
        {
            "Village" or "VillageWalls" => "_VILLAGE", "Bazaar" or "BazaarWalls" => "_BAZAAR", "VehicleWorks" => "_VEHICLES",
            _ when name.StartsWith("Finish", StringComparison.Ordinal) => "_ARMOUR",
            _ => null
        };

        // Model art contract: an FBX material slot named N uses Models/N.png (albedo, alpha
        // as cutout). Missing parts of a faction bake mustn't erase normals
        // or leave FieldView.Team silently falling back to Union colours.
        static Material PreparePaint(string name, Shader glazing)
        {
            // A material variant inherits the grove atlas, wind and shadows with culling off.
            if (name == "GroveSheet")
            {
                var sheet = Load<Material>(Folder + "Materials/GroveSheet.mat");
                if (sheet.GetFloat("_Cull") != 0 || !sheet.GetTexture("_BaseMap") || !sheet.enableInstancing)
                    throw new InvalidOperationException("GroveSheet needs both faces, the grove atlas and instancing");
                return sheet;
            }
            string source = "Models/" + name;
            string variant = FinishKeyword(name);
            var normal = PrepareTexture(source + "_Normal", atlas: true, optional: variant == null);
            if (variant != null)
            {
                var colour = PrepareTexture(source, atlas: true);
                var mask = PrepareTexture(source + "_Mask", atlas: true);
                // A colour sheet may be twice as fine as its relief and finish, for the edges of mud and chips.
                int finer = colour.width == normal.width * 2 ? 2 : 1;
                if (colour.width != normal.width * finer || colour.height != normal.height * finer ||
                    mask.width != normal.width || mask.height != normal.height)
                    throw new InvalidOperationException($"Mismatched finish maps for {name}");
                var paint = MaterialAt("Materials/" + name, glazing);
                SetAtlas(paint, glazing, colour, normal, variant, mask);
                return paint;
            }
            var variants = new[] { "", "_Rival", "_Free", "_China" };
            var paints = Array.ConvertAll(variants, side =>
                (side, PrepareTexture(source + side, atlas: true, optional: side!="")));

            if (!AssetDatabase.IsValidFolder(Folder + "Materials")) AssetDatabase.CreateFolder("Assets/Resources/Field","Materials");
            var shader = name == "Grove" ? Load<Shader>(Folder + "Grove.shader") : Shader.Find("Universal Render Pipeline/Lit");
            Material first = null;
            foreach (var (side, image) in paints)
            {
                if (!image) continue;
                var mat = MaterialAt("Materials/" + name + side, shader);
                SetAtlas(mat, name == "Grove" ? shader : mat.shader, image, normal);
                if (side == "") first = mat;
            }
            return first;
        }

        static Material MaterialAt(string name, Shader shader)
        {
            var path = Folder + name + ".mat";
            if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException($"Check shader for {name}");
            if (System.IO.File.Exists(path)) return Load<Material>(path);
            var mat = new Material(shader) { name = System.IO.Path.GetFileName(name) };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // A picture that holds one number per place: gravel, or the shade under the crowns.
        static void PrepareMask(string image, TextureImporterFormat format)
        {
            string path = Folder + image + ".png";
            Load<Texture2D>(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            // A legacy RGBA bake has solid red, so importing it as R8 would gravel the whole map.
            if (importer.DoesSourceTextureHaveAlpha())
                throw new InvalidOperationException($"Rebake the grayscale mask: {path}");
            if (Changes(importer, () => SetSettings(importer, settings =>
            {
                settings.textureType = TextureImporterType.SingleChannel;
                settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
                settings.sRGBTexture = false;
                settings.mipmapEnabled = true;
                settings.npotScale = TextureImporterNPOTScale.None;
            }, format))) importer.SaveAndReimport();
        }

        static void PrepareGround()
        {
            // Landscape binds each map's pictures, so Meadow must not hold any.
            PrepareTexture("RedSaltGround");
            PrepareTexture("FallujahGround");
            foreach (string town in new[]{"Fallujah","Foundry","Rimewater"}) PrepareMask(town + "Traffic", TextureImporterFormat.BC4);
            foreach (var map in Land.All.Select(land=>land.Id.ToString()))
            {
                PrepareMask(map + "Cover", TextureImporterFormat.R8);
                PrepareMask(map + "Canopy", TextureImporterFormat.BC4);
            }
            var shader = Load<Shader>(Folder + "AmberGround.shader");
            var mat = MaterialAt("Meadow", shader);
            Changes(mat, () =>
            {
                mat.shader = shader;
                mat.enableInstancing = true;
                foreach (string slot in mat.GetTexturePropertyNames()) mat.SetTexture(slot, null);
            });
        }

        static void SetAtlas(Material mat, Shader shader, Texture atlas, Texture normal, string variant = null, Texture finish = null)
        {
            // A chip can't leave out what is hidden behind a surface before it knows where that has holes. Only a sheet with
            // see-through parts has any, and the canvas of a camp where something hit it (Tears.hlsl).
            bool holes = mat.name == "VehicleWorks" ||
                AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(atlas)) is TextureImporter sheet && sheet.DoesSourceTextureHaveAlpha();
            Changes(mat, () =>
            {
                mat.shader = shader;
                mat.enableInstancing = true;
                mat.SetTexture("_BaseMap", atlas);
                mat.SetTexture("_BumpMap", normal);
                if (finish) mat.SetTexture("_FinishMap", finish);
                mat.SetFloat("_Smoothness", .2f);
                mat.SetFloat("_AlphaClip", holes ? 1 : 0);
                mat.SetFloat("_Cutoff", .5f);
                // By eye: men's folds are darker than the sky makes them, or they would be lost on shaded ground (Glazing.shader).
                bool man = new[] { "FinishInfantry", "FinishCrew", "FinishTeam" }.Any(n => mat.name.StartsWith(n, StringComparison.Ordinal));
                mat.SetFloat("_OcclusionStrength", man ? 3.5f : 1);
                if (variant != null) mat.EnableKeyword(variant);
                if (holes) mat.EnableKeyword("_ALPHATEST_ON"); else mat.DisableKeyword("_ALPHATEST_ON");
                if (normal) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
                mat.renderQueue = (int)(holes ? UnityEngine.Rendering.RenderQueue.AlphaTest : UnityEngine.Rendering.RenderQueue.Geometry);
                mat.SetOverrideTag("RenderType", holes ? "TransparentCutout" : "Opaque");
            });
        }
    }
}
