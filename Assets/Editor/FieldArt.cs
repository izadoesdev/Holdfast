using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Siltline.Editor
{
    public static class FieldArt
    {
        const string Folder = "Assets/Resources/Field/";
        [Serializable] sealed class Take { public string name; public int start, end; public bool once; }
        [Serializable] sealed class Timeline { public Take[] clips; }

        [MenuItem("Siltline/Refresh field materials")]
        public static void Prepare()
        {
            foreach (string image in new[] { "Models/kit", "Rival", "Neutral", "Ground", "Canopy", "Grit", "Wear", "Icons", "Print" })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(Folder + image + ".png");
                if (importer == null) continue;
                // Block compression needs power-of-two sides here: the 2880 px
                // vale map is stored at 4096 rather than left uncompressed.
                importer.npotScale = image == "Ground" ? TextureImporterNPOTScale.ToLarger : TextureImporterNPOTScale.None;
                importer.anisoLevel = 4;
                importer.maxTextureSize = image == "Ground" || image == "Print" ? 4096 : 2048;
                if (image == "Wear") importer.textureType = TextureImporterType.NormalMap;
                if (image == "Print") importer.mipMapsPreserveCoverage = false;
                importer.alphaIsTransparency = image != "Wear" && image != "Ground" && image != "Canopy" && image != "Grit";
                // The HUD sheet keeps exact pixels. Colour atlases and the wear
                // normals take BC7: a quarter of the memory, no visible loss.
                importer.textureCompression = image == "Icons" || image == "Print"
                    ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            var main = SetMaterial("Company", "Models/kit");
            SetMaterial("Opposition", "Rival");
            SetMaterial("Unclaimed", "Neutral");
            var land = SetMaterial("Meadow", "Ground", "Siltline/Amber ground");
            land.SetTexture("_Grit", Resources.Load<Texture2D>("Field/Grit"));
            EditorUtility.SetDirty(land);

            var motion = JsonUtility.FromJson<Timeline>(
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Editor/Motions.json").text);
            // Remapped materials aren't embedded subassets. A clean import can have
            // the old remap but no generated material, leaving a magenta model.
            // Several models share each atlas. Import its team variants once per refresh.
            var materials=new Dictionary<string,Material>();
            Material Paint(string name)
            {
                if (!materials.TryGetValue(name,out var paint))
                    materials.Add(name,paint=PreparePaint(name));
                return paint;
            }
            var vehiclePaint=Paint("VehicleWorks");
            if (!vehiclePaint) throw new InvalidOperationException("Missing VehicleWorks paint");
            foreach (var id in AssetDatabase.FindAssets("t:Model", new[] { Folder + "Models" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                string model = System.IO.Path.GetFileNameWithoutExtension(path);
                if (Structure.Enterable(model)) importer.isReadable=true;
                bool rigged = Enum.TryParse(model,out Role role) && Profile.Roster[(int)role].Human;
                importer.animationType = rigged ? ModelImporterAnimationType.Legacy : ModelImporterAnimationType.None;
                importer.importAnimation = rigged;
                if (rigged)
                {
                    importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
                    importer.clipAnimations = Array.ConvertAll(motion.clips,c => new ModelImporterClipAnimation
                    {
                        name = c.name, takeName = "Scene", firstFrame = c.start, lastFrame = c.end,
                        loop = !c.once, loopTime = !c.once, wrapMode = c.once ? WrapMode.ClampForever : WrapMode.Loop
                    });
                }
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Field colors"), main);
                foreach (var slot in importer.GetExternalObjectMap().Keys)
                    if (slot.type==typeof(Material) && slot.name=="VehicleWorks")
                        importer.AddRemap(slot,vehiclePaint);
                // Any other material slot N is painted from Models/N.png (see PreparePaint below).
                foreach (var embedded in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
                    if (embedded is Material slot && slot.name != "Field colors" && Paint(slot.name) is Material own)
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot.name), own);
                importer.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
        }

        // Model art contract: an FBX material slot named N uses Models/N.png (albedo, alpha
        // as cutout) and Models/N_Normal.png when present. N_Rival.png and N_Neutral.png
        // repaint opposing and unclaimed models; the runtime falls back to N otherwise.
        // Materials land in Resources/Field/Materials as N, N_Rival and N_Neutral.
        static Material PreparePaint(string name)
        {
            const string models = Folder + "Models/", materials = Folder + "Materials/";
            if (!AssetDatabase.IsValidFolder(Folder + "Materials")) AssetDatabase.CreateFolder("Assets/Resources/Field","Materials");
            Material first = null;
            foreach (var side in new[] { "", "_Rival", "_Neutral" })
            {
                string image = models + name + side + ".png";
                if (!System.IO.File.Exists(image)) continue;
                var importer = (TextureImporter)AssetImporter.GetAtPath(image);
                // Power-of-two sides, so BC7 applies (the village sheet is 1920x1600).
                importer.npotScale = TextureImporterNPOTScale.ToLarger;
                importer.anisoLevel = 4;
                importer.alphaIsTransparency = true;
                importer.mipMapsPreserveCoverage = true;
                importer.alphaTestReferenceValue = .5f;
                // BC7 keeps leaf edges, window frames and insignia crisp at the
                // same size as DXT5.
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
                string normalPath = models + name + "_Normal.png";
                if (System.IO.File.Exists(normalPath))
                {
                    var bump = (TextureImporter)AssetImporter.GetAtPath(normalPath);
                    if (bump.textureType != TextureImporterType.NormalMap || bump.anisoLevel != 4 ||
                        bump.textureCompression != TextureImporterCompression.CompressedHQ)
                    {
                        bump.textureType = TextureImporterType.NormalMap;
                        bump.anisoLevel = 4;
                        bump.textureCompression = TextureImporterCompression.CompressedHQ;
                        bump.SaveAndReimport();
                    }
                }
                string path = materials + name + side + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name + side };
                    AssetDatabase.CreateAsset(mat, path);
                }
                if (name=="Village" || name=="VehicleWorks" || name=="Uniform")
                {
                    mat.shader = Resources.Load<Shader>("Field/Glazing");
                    mat.EnableKeyword(name=="Village" ? "_VILLAGE" : name=="VehicleWorks" ? "_VEHICLES" : "_UNIFORM");
                }
                mat.enableInstancing = true;
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(image));
                mat.SetFloat("_Smoothness", .2f);
                mat.SetFloat("_AlphaClip", 1);
                mat.SetFloat("_Cutoff", .5f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                mat.SetTexture("_BumpMap", normal);
                if (normal) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
                EditorUtility.SetDirty(mat);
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
            mat.shader = source;
            mat.enableInstancing = true;
            mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("Field/" + paint));
            if (mat.HasProperty("_Smoothness"))
            {
                mat.SetFloat("_Smoothness",.164f);
                mat.SetFloat("_AlphaClip",1);
                mat.SetFloat("_Cutoff",.34f);
                mat.SetTexture("_BumpMap",Resources.Load<Texture2D>("Field/Wear"));
                mat.SetFloat("_BumpScale",.6f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_NORMALMAP");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                mat.SetOverrideTag("RenderType","TransparentCutout");
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
