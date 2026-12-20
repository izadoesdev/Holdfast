using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Siltline.Editor
{
    public sealed class FieldArt : AssetPostprocessor
    {
        const string Folder = "Assets/Resources/Field/";
        internal const string EditorModels = "Assets/Editor/Models";
        [Serializable] sealed class Take { public string name; public int start, end; public bool once; }
        [Serializable] sealed class Timeline { public Take[] clips; }

        public override uint GetVersion() => 2;

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(Folder+"Models/",StringComparison.Ordinal)) return;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh=skin.sharedMesh;
                if (mesh && FieldView.Individual.Shape(mesh,"Face1")>=0) CompactUniform(mesh);
            }
        }

        // The FBX importer recalculates tangents even on untouched islands. Applying
        // face, coat and pack together used to turn the same rifle tangent three times.
        static void CompactUniform(Mesh mesh)
        {
            int n=mesh.vertexCount;
            var triangles=mesh.triangles;
            var positions=new Vector3[n];
            var normals=new Vector3[n];
            var tangents=new Vector3[n];
            var moved=new bool[n];
            var keep=new bool[n];
            var source=UnityEngine.Object.Instantiate(mesh);
            try
            {
                mesh.ClearBlendShapes();
                for (int shape=0;shape<source.blendShapeCount;shape++)
                for (int frame=0;frame<source.GetBlendShapeFrameCount(shape);frame++)
                {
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
                    mesh.AddBlendShapeFrame(source.GetBlendShapeName(shape),source.GetBlendShapeFrameWeight(shape,frame),
                        positions,normals,tangents);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(source); }
        }

        [MenuItem("Holdfast/Refresh field materials")]
        public static void Prepare()
        {
            // Builds can run without CheckArt. Reject old bakes before shipping both copies.
            foreach (var name in new[] { "Icons", "Chart", "SnowChart", "Portraits", "Print_Free" })
                if (Resources.LoadAll<Texture2D>("Field/" + name).Length != 0)
                    throw new InvalidOperationException($"Loose HUD source in player resources: {name}");
            // Older art bakes can put entire retired surveys back in Resources.
            foreach (var file in new[] { "Vale.json", "Frostmill.json", "DryHollow.json", "WhiteBasin.json",
                "Ground.png", "Cover.png", "Canopy.png", "HollowGround.png", "HollowCover.png", "HollowCanopy.png",
                "BasinCover.png", "SnowCover.png" })
                if (System.IO.File.Exists(Folder + file))
                    throw new InvalidOperationException($"Remove retired survey asset before building: {Folder}{file}");
            PrepareTexture("Print");
            PrepareTexture("RedSaltDistrict");
            PrepareTexture("Glyphs");
            PrepareGround();
            var wear = PrepareTexture("Wear");
            var glazing = Load<Shader>(Folder + "Glazing.shader");
            Material Kit(string name, string image)
            {
                var atlas = PrepareTexture(image);
                var mat = MaterialAt(name, glazing);
                SetAtlas(mat, glazing, atlas, wear, .164f, .34f, bumpScale:.6f);
                return mat;
            }
            var main = Kit("Company", "Models/kit");
            Kit("Opposition", "Rival");
            Kit("Unclaimed", "Neutral");

            var motion = JsonUtility.FromJson<Timeline>(Load<TextAsset>("Assets/Editor/Motions.json").text);
            // Remapped materials aren't embedded subassets. A clean import can have
            // the old remap but no generated material, leaving a magenta model.
            // Several models share each atlas. Import its team variants once per refresh.
            var materials = new Dictionary<string,Material> { ["Field colors"] = main };
            foreach (var id in AssetDatabase.FindAssets("t:Model", new[] { Folder + "Models", EditorModels }))
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                if (path.StartsWith(EditorModels + "/", StringComparison.Ordinal) &&
                    System.IO.File.Exists(Folder + "Models/" + System.IO.Path.GetFileName(path)))
                    throw new InvalidOperationException($"Editor model also present in player resources: {path}");
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                string model = System.IO.Path.GetFileNameWithoutExtension(path);
                bool readable = Structure.Enterable(model) && !importer.isReadable;
                bool rigged = Enum.TryParse(model,out Role role) && Profile.Roster[(int)role].Human;
                // None flattens a skinned model into static geometry. Import
                // alternate bind poses, but keep takes on the shared rig only.
                bool uniform=Array.Exists(Profile.Roster,p=>p.Human && (p.RivalModel==model || p.FreeModel==model));
                var animation = rigged || uniform ? ModelImporterAnimationType.Legacy : ModelImporterAnimationType.None;
                bool changed = readable || importer.animationType != animation || importer.importAnimation != rigged;
                if (readable) importer.isReadable = true;
                if (changed)
                {
                    importer.animationType = animation;
                    importer.importAnimation = rigged;
                }
                if (rigged && (changed || importer.animationCompression != ModelImporterAnimationCompression.KeyframeReduction ||
                    !Matches(importer.clipAnimations, motion.clips)))
                {
                    changed = true;
                    importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
                    importer.clipAnimations = Array.ConvertAll(motion.clips,c => new ModelImporterClipAnimation
                    {
                        name = c.name, takeName = "Scene", firstFrame = c.start, lastFrame = c.end,
                        loop = !c.once, loopTime = !c.once, wrapMode = c.once ? WrapMode.ClampForever : WrapMode.Loop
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
        static bool Matches(ModelImporterClipAnimation[] clips, Take[] takes)
        {
            if (clips.Length != takes.Length) return false;
            for (int i = 0; i < clips.Length; ++i)
            {
                var clip = clips[i];
                var take = takes[i];
                if (clip.name != take.name || clip.takeName != "Scene" || clip.firstFrame != take.start ||
                    clip.lastFrame != take.end || clip.loop != !take.once || clip.loopTime != !take.once ||
                    clip.wrapMode != (take.once ? WrapMode.ClampForever : WrapMode.Loop)) return false;
            }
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
            bool normal = image == "Wear" || image.EndsWith("_Normal", StringComparison.Ordinal);
            bool ground = image is "RedSaltGround" or "RedSaltDistrict";
            bool alpha = !normal && !ground && image is not ("RedSaltCanopy" or "Grit");
            bool cutout = atlas && !normal;
            var scale = atlas || ground ? TextureImporterNPOTScale.ToLarger : TextureImporterNPOTScale.None;
            bool print = image is "Print" or "RedSaltDistrict", glyphs = image == "Glyphs";
            if (glyphs) alpha = false;
            var compression = glyphs ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            bool changed = (print || glyphs) && PreparePrint(importer, glyphs);
            if ((npot && importer.npotScale != scale) || importer.maxTextureSize < size ||
                importer.anisoLevel != 4 || importer.alphaIsTransparency != alpha || importer.textureCompression != compression ||
                (normal && importer.textureType != TextureImporterType.NormalMap) ||
                (cutout && (!importer.mipMapsPreserveCoverage || importer.alphaTestReferenceValue != .5f)) ||
                changed)
            {
                if (normal) importer.textureType = TextureImporterType.NormalMap;
                if (npot) importer.npotScale = scale;
                if (importer.maxTextureSize < size) importer.maxTextureSize = size;
                importer.anisoLevel = 4;
                importer.alphaIsTransparency = alpha;
                importer.textureCompression = compression;
                if (cutout)
                {
                    importer.mipMapsPreserveCoverage = true;
                    importer.alphaTestReferenceValue = .5f;
                }
                importer.SaveAndReimport();
            }
            return Load<Texture2D>(path);
        }

        static bool PreparePrint(TextureImporter importer, bool glyphs)
        {
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            var type = glyphs ? TextureImporterType.SingleChannel : TextureImporterType.Default;
            var desktop = importer.GetPlatformTextureSettings("Standalone");
            var format = glyphs ? TextureImporterFormat.R8 : TextureImporterFormat.BC7;
            if (settings.textureType == type && settings.sRGBTexture == !glyphs &&
                settings.mipmapEnabled == !glyphs && !settings.mipMapsPreserveCoverage &&
                settings.wrapMode == TextureWrapMode.Clamp &&
                (glyphs ? settings.singleChannelComponent == TextureImporterSingleChannelComponent.Red : importer.ignoreMipmapLimit) &&
                desktop.overridden && desktop.format == format && desktop.maxTextureSize >= 4096)
                return false;

            settings.textureType = type;
            settings.sRGBTexture = !glyphs;
            settings.mipmapEnabled = !glyphs;
            settings.mipMapsPreserveCoverage = false;
            settings.wrapMode = TextureWrapMode.Clamp;
            if (glyphs) settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
            importer.SetTextureSettings(settings);
            if (!glyphs) importer.ignoreMipmapLimit = true;
            desktop.overridden = true;
            desktop.format = format;
            desktop.maxTextureSize = 4096;
            importer.SetPlatformTextureSettings(desktop);
            return true;
        }

        // Model art contract: an FBX material slot named N uses Models/N.png (albedo, alpha
        // as cutout). Missing parts of a faction bake mustn't erase normals
        // or leave FieldView.Team silently falling back to Union colours.
        static Material PreparePaint(string name, Shader glazing)
        {
            string source = "Models/" + name;
            string variant = name switch
            {
                "Village" => "_VILLAGE", "VehicleWorks" => "_VEHICLES", "Uniform" => "_UNIFORM", _ => null
            };
            var normal = PrepareTexture(source + "_Normal", atlas: true, optional: variant == null);
            var paints = Array.ConvertAll(new[] { "", "_Rival", "_Neutral", "_Free", "_China" }, side =>
            {
                bool required = side == "" || name == "VehicleWorks" || (name == "Uniform" && side != "_Neutral");
                return (side, PrepareTexture(source + side, atlas: true, optional: !required));
            });

            if (!AssetDatabase.IsValidFolder(Folder + "Materials")) AssetDatabase.CreateFolder("Assets/Resources/Field","Materials");
            bool custom = variant == null && name != "Grove";
            var shader = custom ? Shader.Find("Universal Render Pipeline/Lit") :
                name == "Grove" ? Load<Shader>(Folder + "Grove.shader") : glazing;
            Material first = null;
            foreach (var (side, image) in paints)
            {
                if (!image) continue;
                var mat = MaterialAt("Materials/" + name + side, shader);
                SetAtlas(mat, custom ? mat.shader : shader, image, normal, .2f, .5f, variant);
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

        static Texture2D PrepareCover()
        {
            const string path = Folder + "RedSaltCover.png";
            var cover = Load<Texture2D>(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            // A legacy RGBA bake has solid red, so importing it as R8 would gravel the whole map.
            if (importer.DoesSourceTextureHaveAlpha())
                throw new InvalidOperationException($"Rebake the grayscale gravel mask: {path}");
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            var desktop = importer.GetPlatformTextureSettings("Standalone");
            if (settings.textureType != TextureImporterType.SingleChannel ||
                settings.singleChannelComponent != TextureImporterSingleChannelComponent.Red ||
                settings.sRGBTexture || !settings.mipmapEnabled ||
                !desktop.overridden || desktop.format != TextureImporterFormat.R8)
            {
                settings.textureType = TextureImporterType.SingleChannel;
                settings.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
                settings.sRGBTexture = false;
                settings.mipmapEnabled = true;
                importer.SetTextureSettings(settings);
                desktop.overridden = true;
                desktop.format = TextureImporterFormat.R8;
                importer.SetPlatformTextureSettings(desktop);
                importer.SaveAndReimport();
                cover = Load<Texture2D>(path);
            }
            if (cover.format != TextureFormat.R8 || cover.isDataSRGB || cover.mipmapCount <= 1)
                throw new InvalidOperationException($"Expected a linear R8 gravel mask with mipmaps: {path}");
            return cover;
        }

        static void PrepareGround()
        {
            // Resolve all authored maps before changing Meadow. Cover and the
            // detail tiles keep their own colour space and compression settings.
            var maps = new[]
            {
                ("_BaseMap", PrepareTexture("RedSaltGround")), ("_Grit", PrepareTexture("Grit")),
                ("_Canopy", PrepareTexture("RedSaltCanopy")), ("_Cover", PrepareCover()),
                ("_Pasture", Load<Texture2D>(Folder + "Pasture.png")), ("_Straw", Load<Texture2D>(Folder + "Straw.png")),
                ("_Loam", Load<Texture2D>(Folder + "Loam.png")), ("_Shingle", Load<Texture2D>(Folder + "Shingle.png"))
            };
            var shader = Load<Shader>(Folder + "AmberGround.shader");
            var mat = MaterialAt("Meadow", shader);
            bool changed = mat.shader != shader || !mat.enableInstancing;
            if (changed)
            {
                mat.shader = shader;
                mat.enableInstancing = true;
            }
            foreach (var (slot, image) in maps)
            {
                if (mat.GetTexture(slot) == image) continue;
                mat.SetTexture(slot, image);
                changed = true;
            }
            if (changed) EditorUtility.SetDirty(mat);
        }

        // Saving an unchanged material rewrites its YAML and starts an import
        // worker again the next time we stage the original project.
        static void SetAtlas(Material mat, Shader shader, Texture atlas, Texture normal, float smoothness,
            float cutoff, string variant = null, float? bumpScale = null)
        {
            const int queue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            if (mat.shader == shader && mat.enableInstancing && mat.GetTexture("_BaseMap") == atlas &&
                mat.GetTexture("_BumpMap") == normal && mat.GetFloat("_Smoothness") == smoothness &&
                mat.GetFloat("_AlphaClip") == 1 && mat.GetFloat("_Cutoff") == cutoff &&
                (!bumpScale.HasValue || mat.GetFloat("_BumpScale") == bumpScale.Value) &&
                (variant == null || mat.IsKeywordEnabled(variant)) && mat.IsKeywordEnabled("_ALPHATEST_ON") &&
                mat.IsKeywordEnabled("_NORMALMAP") == (normal != null) && mat.rawRenderQueue == queue &&
                mat.GetTag("RenderType",false) == "TransparentCutout") return;
            mat.shader = shader;
            mat.enableInstancing = true;
            mat.SetTexture("_BaseMap", atlas);
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_AlphaClip", 1);
            mat.SetFloat("_Cutoff", cutoff);
            if (bumpScale.HasValue) mat.SetFloat("_BumpScale", bumpScale.Value);
            if (variant != null) mat.EnableKeyword(variant);
            mat.EnableKeyword("_ALPHATEST_ON");
            if (normal) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
            mat.renderQueue = queue;
            mat.SetOverrideTag("RenderType", "TransparentCutout");
            EditorUtility.SetDirty(mat);
        }
    }
}
