using System;
using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Siltline
{
    // The map's land, painted by Art/land.py. One picture holds it at five sizes, each drawn for its
    // own scale: a road keeps its weight when the view pulls back, where an averaged copy would lose it.
    // Beside every size lies its mask: roofs above half, roads below. The texture carries it as alpha.
    [ScriptedImporter(1,"land")]
    sealed class LandImporter : ScriptedImporter
    {
        const int Width=4096, Height=2048, SheetHeight=5632;
        // Where each size starts in the sheet, counted from its upper left corner.
        static readonly (int x,int y)[] colour={(0,0),(0,4096),(0,5120),(2048,5120),(3072,5120)},
            mask={(0,2048),(2048,4096),(1024,5120),(2560,5120),(3328,5120)};

        public override void OnImportAsset(AssetImportContext ctx)
        {
            var sheet=new Texture2D(2,2,TextureFormat.RGB24,false,true);
            if (!sheet.LoadImage(File.ReadAllBytes(ctx.assetPath)) || sheet.width!=Width || sheet.height!=SheetHeight)
                throw new InvalidOperationException($"{ctx.assetPath} must be {Width} by {SheetHeight} pixels");
            var paint=sheet.GetPixels32();
            DestroyImmediate(sheet);

            // The shader mixes the colours as they look on screen, so the texture keeps them untouched.
            var land=new Texture2D(Width,Height,TextureFormat.RGBA32,true,true)
            {
                name=Path.GetFileNameWithoutExtension(ctx.assetPath),
                wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear, anisoLevel=1, ignoreMipmapLimit=true
            };
            Color32[] last=null;
            for (int size=0;size<land.mipmapCount;size++)
            {
                int width=Mathf.Max(1,Width>>size), height=Mathf.Max(1,Height>>size);
                var level=new Color32[width*height];
                for (int y=0;y<height;y++)
                for (int x=0;x<width;x++)
                    level[y*width+x]=size<colour.Length ? Painted(paint,colour[size],mask[size],x,height-1-y) : Average(last,width,height,x,y);
                land.SetPixels32(level,size);
                last=level;
            }
            land.Apply(false);
            // Browsers cannot be relied on to read BC7.
            bool web=ctx.selectedBuildTarget==BuildTarget.WebGL;
            EditorUtility.CompressTexture(land,web ? TextureFormat.DXT5 : TextureFormat.BC7,TextureCompressionQuality.Normal);
            using (var asset=new SerializedObject(land))
            {
                // No copy in main memory beside the one on the graphics card.
                asset.FindProperty("m_IsReadable").boolValue=false;
                asset.ApplyModifiedPropertiesWithoutUndo();
            }
            ctx.AddObjectToAsset("land",land);
            ctx.SetMainObject(land);
        }

        // Rows count from the top here. Unity hands the sheet over from the bottom.
        static Color32 Painted(Color32[] paint,(int x,int y) colour,(int x,int y) mask,int x,int row)
        {
            var c=paint[(SheetHeight-1-colour.y-row)*Width+colour.x+x];
            c.a=paint[(SheetHeight-1-mask.y-row)*Width+mask.x+x].g;
            return c;
        }

        static Color32 Average(Color32[] larger,int width,int height,int x,int y)
        {
            int across=width*2, up=larger.Length>across ? across : 0;
            Color32 a=larger[2*y*across+2*x], b=larger[2*y*across+2*x+1], c=larger[2*y*across+up+2*x], d=larger[2*y*across+up+2*x+1];
            return new Color32((byte)((a.r+b.r+c.r+d.r+2)/4),(byte)((a.g+b.g+c.g+d.g+2)/4),
                (byte)((a.b+b.b+c.b+d.b+2)/4),(byte)((a.a+b.a+c.a+d.a+2)/4));
        }
    }
}
