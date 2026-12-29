using System;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Siltline
{
    // Keep Unity's exact blocks for this target, including every mip. Even after GPU compression
    // most of a light sheet repeats the same empty block, so pack it once more on disk.
    [ScriptedImporter(3,"burstlights")]
    sealed class BurstLightImporter : ScriptedImporter
    {
        const string films="Siltline burst films";

        // The list of films is code, which Unity does not count as a source of this asset. Without this a
        // project that has built an older version keeps its old bundle, and the player stops on a missing sheet.
        [InitializeOnLoadMethod]
        static void NoticeFilms() =>
            AssetDatabase.RegisterCustomDependency(films,Hash128.Compute(string.Join(",",Enum.GetNames(typeof(FieldEffects.Film)))));

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var relative=Path.Combine(Path.GetDirectoryName(ctx.assetPath),File.ReadAllText(ctx.assetPath).Trim());
            string folder=Path.GetRelativePath(".",relative).Replace('\\','/');
            var index=new TextAsset(folder) { name="Lights" };
            ctx.AddObjectToAsset("Lights",index);
            ctx.SetMainObject(index);
            ctx.DependsOnCustomDependency(films);
            foreach (string film in Enum.GetNames(typeof(FieldEffects.Film)))
            {
                string name=film+"Light", path=folder+"/"+name+".png";
                ctx.DependsOnArtifact(path);
                var sheet=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (!sheet || !sheet.isReadable) throw new InvalidDataException("Missing or unreadable light sheet: "+path);
                using var output=new MemoryStream();
                using var writer=new BinaryWriter(output);
                writer.Write(sheet.width);
                writer.Write(sheet.height);
                writer.Write((int)sheet.graphicsFormat);
                writer.Write(sheet.mipmapCount);
                using (var zip=new DeflateStream(output,System.IO.Compression.CompressionLevel.Fastest,true))
                    zip.Write(sheet.GetRawTextureData<byte>().AsReadOnlySpan());
                ctx.AddObjectToAsset(name,new TextAsset(output.GetBuffer().AsSpan(0,(int)output.Length)) { name=name });
            }
        }
    }
}
