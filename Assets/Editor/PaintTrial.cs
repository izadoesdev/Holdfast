using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Siltline.Editor
{
    // Builds the shaders under Assets/Trial alone, for -chip-paint of the check player (Tools/paint.py).
    static class PaintTrial
    {
        static void Build()
        {
            var args=Environment.GetCommandLineArgs();
            string to=args[Array.IndexOf(args,"-paint-out")+1];
            AssetDatabase.Refresh();
            var paints=AssetDatabase.FindAssets("t:Shader",new[]{ "Assets/Trial" }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
            string folder=Path.Combine(Path.GetDirectoryName(to),"bundle");
            Directory.CreateDirectory(folder);
            var made=BuildPipeline.BuildAssetBundles(folder,new[]{ new AssetBundleBuild { assetBundleName="paint", assetNames=paints } },
                BuildAssetBundleOptions.UncompressedAssetBundle|BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneOSX);
            if (!made || paints.Length==0) throw new InvalidOperationException("No trial shaders built");
            File.Copy(Path.Combine(folder,"paint"),to,true);
            Debug.Log($"Paint trial passed: {string.Join(", ",paints)}");
        }
    }
}
