using System;
using UnityEditor;
using UnityEngine;

namespace Siltline.Editor
{
    public static class FieldArt
    {
        const string Folder = "Assets/Resources/Field/";
        [Serializable] sealed class Take { public string name; public int start, end; }
        [Serializable] sealed class Timeline { public Take[] clips; }

        [MenuItem("Siltline/Refresh field materials")]
        public static void Prepare()
        {
            foreach (string image in new[] { "Models/kit", "Rival", "Neutral", "Ground", "Canopy", "Grit", "Wear", "Icons", "Print" })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(Folder + image + ".png");
                if (importer == null) continue;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.anisoLevel = 4;
                importer.maxTextureSize = image == "Ground" ? 4096 : 2048;
                if (image == "Wear") importer.textureType = TextureImporterType.NormalMap;
                if (image == "Print") importer.mipMapsPreserveCoverage = false;
                importer.alphaIsTransparency = image != "Wear" && image != "Ground" && image != "Canopy" && image != "Grit";
                importer.textureCompression = TextureImporterCompression.Uncompressed;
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
            foreach (var id in AssetDatabase.FindAssets("t:Model", new[] { Folder + "Models" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                string model = System.IO.Path.GetFileNameWithoutExtension(path);
                bool rigged = Enum.TryParse(model,out Role role) && Profile.Roster[(int)role].Human;
                importer.animationType = rigged ? ModelImporterAnimationType.Legacy : ModelImporterAnimationType.None;
                importer.importAnimation = rigged;
                if (rigged)
                {
                    importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
                    importer.clipAnimations = Array.ConvertAll(motion.clips,c => new ModelImporterClipAnimation
                    {
                        name = c.name, takeName = "Scene", firstFrame = c.start, lastFrame = c.end,
                        loop = true, loopTime = true, wrapMode = WrapMode.Loop
                    });
                }
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Field colors"), main);
                importer.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
        }

        static Material SetMaterial(string name, string paint, string shader = "Universal Render Pipeline/Lit")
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
