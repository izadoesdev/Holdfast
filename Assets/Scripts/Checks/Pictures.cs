#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Key=UnityEngine.InputSystem.Key;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static IEnumerator SaveAfter(int count,string name,RenderTexture buffer=null)
        {
            yield return Frames(count);
            Save(name,buffer);
        }

        static WaitForEndOfFrame SavePosed(string name,RenderTexture buffer=null,
            bool jpg=false,System.Action settle=null,int quality=92)
        {
            pendingStill=()=>
            {
                settle?.Invoke();
                Save(name,buffer,jpg,quality:quality);
            };
            return posed;
        }

        static void CaptureAudioFrame(List<float> samples,int channels)
        {
            using var buffer=new NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame()*channels,Allocator.Temp);
            // Render only into the offline recorder. Live output stays muted between frames.
            Require(AudioListener.volume==0 ? null : "Test audio reached the listener");
            try
            {
                AudioListener.volume=FieldAudio.MasterVolume;
                Require(AudioRenderer.Render(buffer) ? null : "Lost offline audio capture");
            }
            finally { AudioListener.volume=0; }
            samples.AddRange(buffer);
        }

        static void Wave(string path,List<float> samples,int rate,int channels)
        {
            using var file=new BinaryWriter(File.Create(path));
            file.Write("RIFF".ToCharArray()); file.Write(36+samples.Count*2); file.Write("WAVE".ToCharArray());
            file.Write("fmt ".ToCharArray()); file.Write(16); file.Write((short)1); file.Write((short)channels);
            file.Write(rate); file.Write(rate*channels*2); file.Write((short)(channels*2)); file.Write((short)16);
            file.Write("data".ToCharArray()); file.Write(samples.Count*2);
            foreach (float v in samples) file.Write((short)Mathf.RoundToInt(Mathf.Clamp(v,-1,1)*32767));
        }

        // What the speakers play for `frames` frames at 30 a second, written as
        // name.wav next to the app, and a picture every `every` frames
        // (name000.jpg...; 1 films it). `each` runs once a frame.
        static IEnumerator Recording(string name,int frames,int every,System.Action each=null,DetailFilm film=null,bool afterPose=false)
        {
            int channels=AudioSettings.speakerMode==AudioSpeakerMode.Mono ? 1 : 2;
            var sound=new List<float>(AudioSettings.outputSampleRate*channels*(frames/30+1));
            using var pace=new FilmPace();
            bool hearing=AudioRenderer.Start();
            try
            {
                for (int i=0;i<frames;i++)
                {
                    yield return null;
                    if (film!=null) yield return film.Record(everyFrame:true);
                    else if (every>0 || afterPose) yield return posed;
                    each?.Invoke();
                    if (hearing) CaptureAudioFrame(sound,channels);
                    if (every>0 && i%every==0) Save($"{name}{i/every:000}",jpg:true);
                }
            }
            finally
            {
                if (hearing) AudioRenderer.Stop();
            }
            if (hearing)
                Wave(Path.GetFullPath(Path.Combine(Application.dataPath,$"../../{name}.wav")),sound,AudioSettings.outputSampleRate,channels);
            float peak=0;
            foreach (float v in sound) peak=Mathf.Max(peak,Mathf.Abs(v));
            Debug.Log($"RECORDED {name}: {frames/30f:F0} s, audio {(hearing ? $"{sound.Count/channels/(float)AudioSettings.outputSampleRate:F1} s, peak {peak:F3}" : "unavailable")}");
            if (film!=null || Flag("-check-distant") || Flag("-check-radio") || Flag("-check-mortar") && Flag("-clip"))
                Require(hearing && channels==2 && peak>0 && peak<1 ? null : "Invalid stereo output: "+name);
        }

        static IEnumerator ResizeSurvey()
        {
            var original=lens.targetTexture;
            var compact=CaptureBuffer(844,390);
            var scale=field.Prefs.HudScale;
            int previous=scale.Selected;
            bool air=field.InAir;
            var control=air ? Action.AirStrike : Action.Map;
            int id=air ? field.AirSelection : 0;
            try
            {
                field.Act(Action.Menu);
                field.Act(Action.Options);
                Point(lens.pixelRect.center,middle:true);
                yield return HoldKeys(1,Key.D);
                scale.Choose(air ? 0 : scale.Labels.Length-1);
                yield return ActFor(Action.Back);
                CaptureTarget(compact);
                field.Act(Action.Back);
                yield return PointFor(lens.pixelRect.center,middle:true);
                Canvas.ForceUpdateCanvases();
                Require(!field.Modal && (air ? field.InAir : hud.SupplyOpen) && hud.HasPanelControl(control,id) ?
                    null : "Lost the resized survey control");
                if (!air)
                {
                    var center=hud.ControlCenter(Action.Map);
                    Require(Vector2.Distance(center,lens.WorldToScreenPoint(hud.ToMap(center).World(0)))<.01f ?
                        null : "Supply picked a different point on the first resized frame");
                }
                var resized=SteadyField();
                yield return PointFor(lens.pixelRect.center+Vector2.right*50,middle:true);
                resized("Held drag and pan after closing resized options");
            }
            finally
            {
                SendKeys();
                Point(Vector2.zero);
                scale.Choose(previous);
                EndCapture(compact);
            }
            Require(!hud.HasPanelControl(control,id) ? null : "Compact survey control still active before redraw");
            yield return Laid();
            Require(hud.HasPanelControl(control,id) ? null : "Survey control did not recover after redraw");
        }

        static IEnumerator CompactStation(string name,Action action,int id,int width=844,int height=390,IEnumerator exercise=null)
        {
            var original=lens.targetTexture;
            var compact=CaptureBuffer(width,height);
            CaptureTarget(compact);
            yield return Frames(5);
            Require(hud.canvas.pixelRect.size==new Vector2(width,height) ? null : "HUD retained the previous resolution / "+name);
            Require(hud.ButtonHit(action,id,out _) ? null : "Compact control unavailable / "+name);
            Save(name,compact);
            if (exercise!=null) yield return exercise;
            EndCapture(compact);
            yield return Frames(5);
        }

        static FieldHud captureHud;

        // URP inherits the target for lighting. Match its packed HDR blend support and fallback order.
        internal static RenderTexture CaptureBuffer(int width,int height)
        {
            var format=GraphicsFormat.B10G11R11_UFloatPack32;
            if (!SystemInfo.IsFormatSupported(format,GraphicsFormatUsage.Blend))
                format=SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat,GraphicsFormatUsage.Blend)
                    ? GraphicsFormat.R16G16B16A16_SFloat : SystemInfo.GetGraphicsFormat(DefaultFormat.HDR);
            return new RenderTexture(width,height,24,format) { antiAliasing=UniversalRenderPipeline.asset.msaaSampleCount };
        }

        // A render texture misses ScreenSpaceOverlay. Keep the HUD after the
        // field grade, otherwise infrared also recolors the timer and controls.
        internal static void SetupCapture(RenderTexture buffer)
        {
            var overlay=new GameObject("Capture HUD",typeof(Camera)).GetComponent<Camera>();
            overlay.transform.SetParent(lens.transform,false);
            overlay.orthographic=true;
            var data=overlay.GetUniversalAdditionalCameraData();
            data.renderType=CameraRenderType.Overlay;
            data.renderShadows=false;
            data.renderPostProcessing=false;
            int layer=LayerMask.NameToLayer("UI");
            hud.canvas.gameObject.layer=hud.gameObject.layer=layer;
            overlay.cullingMask=1<<layer;
            lens.cullingMask&=~overlay.cullingMask;
            lens.GetUniversalAdditionalCameraData().cameraStack.Add(overlay);
            CaptureTarget(buffer);
            hud.canvas.renderMode=RenderMode.ScreenSpaceCamera;
            hud.canvas.worldCamera=overlay;
            hud.canvas.planeDistance=1;
            captureHud=hud;
        }

        internal static void CaptureTarget(RenderTexture buffer)
        {
            lens.targetTexture=buffer;
            // Canvas layout reads its own camera's pixel rect on compact shots.
            foreach (var overlay in lens.GetUniversalAdditionalCameraData().cameraStack)
                overlay.targetTexture=buffer;
        }

        // The player filters every texture at a slant, which Enable never does by itself. Textures arrive while a scene runs.
        static int filtered;

        static void GroundFilter()
        {
            if (QualitySettings.anisotropicFiltering!=AnisotropicFiltering.Enable || Time.frameCount<filtered) return;
            filtered=Time.frameCount+30;
            foreach (var texture in Resources.FindObjectsOfTypeAll<Texture>()) if (texture.anisoLevel is >1 and <8) texture.anisoLevel=1;
        }

        internal static void Capture(RenderTexture buffer,Texture2D pixels=null,bool rendered=false)
        {
            GroundFilter();
            Canvas.ForceUpdateCanvases();
            var stack=lens.GetUniversalAdditionalCameraData().cameraStack;
            var overlay=pixels && captureHud ? captureHud.CaptureOverlay() : null;
            int mask=overlay ? overlay.cullingMask : 0;
            bool submitted=false;
            void SubmitHud(ScriptableRenderContext _,Camera camera)
            {
                if (camera.targetTexture!=buffer) return;
                // Temporal comparisons detach the overlay and composite the HUD at readback.
                if (buffer==comparison) { submitted|=camera==lens; return; }
                if (!stack.Contains(camera)) return;
                if (overlay && camera!=overlay) return;
                if (!overlay) ScriptableRenderContext.EmitGeometryForCamera(camera);
                submitted=true;
            }
            var previous=RenderTexture.active;
            bool srgb=GL.sRGBWrite;
            RenderTexture still=null;
            // This render comes before Unity brings the skins up to the joints of this frame. Without
            // asking for it a film shows every soldier and what he holds one picture late.
            var skins=!rendered && (pixels || buffer==comparison) ? FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None) : Array.Empty<SkinnedMeshRenderer>();
            foreach (var skin in skins) skin.forceMatrixRecalculationPerRender=true;
            RenderPipelineManager.beginCameraRendering+=SubmitHud;
            try
            {
                // Batch URP can visit the overlay without drawing its canvas.
                // Composite once after grading for both stills and film frames.
                if (!rendered)
                {
                    if (overlay) overlay.cullingMask=0;
                    RenderPipeline.SubmitRenderRequest(lens,new RenderPipeline.StandardRequest { destination=buffer });
                    Require(submitted ? null : "Camera missed the capture target");
                }
                if (!pixels) return;
                still=RenderTexture.GetTemporary(buffer.width,buffer.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                GL.sRGBWrite=still.sRGB;
                Graphics.Blit(buffer,still);
                RenderTexture.active=still;
                if (overlay) captureHud.DrawCapture(still);
                pixels.ReadPixels(new Rect(0,0,buffer.width,buffer.height),0,0,false);
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering-=SubmitHud;
                foreach (var skin in skins) skin.forceMatrixRecalculationPerRender=false;
                if (overlay) overlay.cullingMask=mask;
                GL.sRGBWrite=srgb;
                RenderTexture.active=previous;
                if (still) RenderTexture.ReleaseTemporary(still);
            }
        }

        // At most one PNG is in flight. Wait before reusing its bytes, and
        // propagate encoder and file errors before a check can claim success.
        static Task writing=Task.CompletedTask;
        static byte[] rgb;

        internal static void Save(string name,RenderTexture buffer=null,bool jpg=false,System.Action<Texture2D> inspect=null,int quality=92,bool rendered=false)
        {
            buffer=buffer ? buffer : target;
            var pixels=new Texture2D(buffer.width,buffer.height,TextureFormat.RGB24,false);
            try
            {
                Capture(buffer,pixels,rendered);
                inspect?.Invoke(pixels);
                SavePixels(pixels,name,jpg,quality);
            }
            finally { Destroy(pixels); }
        }

        static void SavePixels(Texture2D pixels,string name,bool jpg=false,int quality=92)
        {
            string dest=Path.GetFullPath(Path.Combine(Application.dataPath,"../../"+name+(jpg ? ".jpg" : ".png")));
            if (jpg) { File.WriteAllBytes(dest,pixels.EncodeToJPG(quality)); return; }

            // Only native rendering and the readback need the Unity thread.
            var data=pixels.GetRawTextureData<byte>();
            var format=pixels.graphicsFormat;
            uint w=(uint)pixels.width,h=(uint)pixels.height;
            writing.GetAwaiter().GetResult();
            if (rgb==null || rgb.Length!=data.Length) rgb=new byte[data.Length];
            data.CopyTo(rgb);
            var bytes=rgb;
            writing=Task.Run(()=>File.WriteAllBytes(dest,ImageConversion.EncodeArrayToPNG(bytes,format,w,h)));
        }
    }
}
#endif
