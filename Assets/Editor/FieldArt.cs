using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Siltline.Editor
{
    public static class FieldArt
    {
        const string Folder = "Assets/Resources/Field/";
        internal const string EditorModels = "Assets/Editor/Models";
        [Serializable] sealed class Take { public string name; public int start, end; public bool once; }
        [Serializable] sealed class Timeline { public Take[] clips; }

        [MenuItem("Siltline/Refresh field materials")]
        public static void Prepare()
        {
            foreach (string image in new[] { "Models/kit", "Rival", "Neutral", "Ground", "Canopy",
                                             "HollowGround", "HollowCanopy", "Grit", "Wear", "Print", "Print_Free" })
                PrepareTexture(image);
            var main = SetMaterial("Company", "Models/kit");
            SetMaterial("Opposition", "Rival");
            SetMaterial("Unclaimed", "Neutral");
            SetMaterial("Meadow", "Ground", "Siltline/Amber ground");

            var motion = JsonUtility.FromJson<Timeline>(
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Editor/Motions.json").text);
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
                    if (!materials.TryGetValue(name, out var paint))
                        materials.Add(name, paint = PreparePaint(name));
                    var key = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
                    if (remaps.TryGetValue(key, out var current) && current == paint) return;
                    importer.AddRemap(key, paint);
                    changed = true;
                }
                foreach (var slot in remaps.Keys)
                    if (slot.type == typeof(Material)) Bind(slot.name);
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

        static Texture2D PrepareTexture(string image, bool atlas = false)
        {
            string path = Folder + image + ".png";
            if (!System.IO.File.Exists(path)) return null;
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
            bool ground = image is "Ground" or "HollowGround";
            bool alpha = !normal && !ground && image is not ("Canopy" or "HollowCanopy" or "Grit");
            bool cutout = atlas && !normal;
            var scale = atlas || ground ? TextureImporterNPOTScale.ToLarger : TextureImporterNPOTScale.None;
            bool hud = image is "Print" or "Print_Free";
            var compression = hud
                ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            if ((npot && importer.npotScale != scale) || importer.maxTextureSize < size ||
                importer.anisoLevel != 4 || importer.alphaIsTransparency != alpha || importer.textureCompression != compression ||
                (normal && importer.textureType != TextureImporterType.NormalMap) ||
                (cutout && (!importer.mipMapsPreserveCoverage || importer.alphaTestReferenceValue != .5f)) ||
                (hud && (importer.mipMapsPreserveCoverage || !importer.ignoreMipmapLimit)))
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
                if (hud)
                {
                    importer.mipMapsPreserveCoverage = false;
                    importer.ignoreMipmapLimit = true;
                }
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Model art contract: an FBX material slot named N uses Models/N.png (albedo, alpha
        // as cutout) and Models/N_Normal.png when present. Optional _Rival, _Neutral and _Free
        // textures get their own materials. Other models keep the shared paint.
        static Material PreparePaint(string name)
        {
            const string materials = Folder + "Materials/";
            if (!AssetDatabase.IsValidFolder(Folder + "Materials")) AssetDatabase.CreateFolder("Assets/Resources/Field","Materials");
            string source = "Models/" + name;
            var normal = PrepareTexture(source + "_Normal", atlas: true);
            Material first = null;
            foreach (var side in new[] { "", "_Rival", "_Neutral", "_Free" })
            {
                var image = PrepareTexture(source + side, atlas: true);
                if (!image)
                {
                    if (side == "") throw new InvalidOperationException($"Missing paint: {source}.png");
                    continue;
                }
                string path = materials + name + side + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name + side };
                    AssetDatabase.CreateAsset(mat, path);
                }
                string variant = name switch
                {
                    "Village" => "_VILLAGE", "VehicleWorks" => "_VEHICLES", "Uniform" => "_UNIFORM", _ => null
                };
                var shader = name == "Grove" ? Resources.Load<Shader>("Field/Grove") :
                    variant == null ? mat.shader : Resources.Load<Shader>("Field/Glazing");
                SetAtlas(mat, shader, image, normal, .2f, .5f, variant);
                if (side == "") first = mat;
            }
            return first;
        }

        static Material SetMaterial(string name, string paint, string shader = "Siltline/Glazed atlas")
        {
            var path = Folder + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var source = Shader.Find(shader);
            if (!source || ShaderUtil.ShaderHasError(source)) throw new Exception($"Check {shader}");
            if (!mat)
            {
                mat = new Material(source) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            var atlas = Resources.Load<Texture2D>("Field/" + paint);
            if (name == "Meadow")
            {
                var grit = Resources.Load<Texture2D>("Field/Grit");
                if (mat.shader == source && mat.enableInstancing && mat.GetTexture("_BaseMap") == atlas &&
                    mat.GetTexture("_Grit") == grit) return mat;
                mat.shader = source;
                mat.enableInstancing = true;
                mat.SetTexture("_BaseMap", atlas);
                mat.SetTexture("_Grit", grit);
                EditorUtility.SetDirty(mat);
            }
            else SetAtlas(mat, source, atlas, Resources.Load<Texture2D>("Field/Wear"), .164f, .34f, bumpScale:.6f);
            return mat;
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
