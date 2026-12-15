using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Siltline
{
    // A bundled helper checks and stages the new game while the current one
    // stays open. The helper needs both explicit consent and a clean exit.
    internal sealed class DesktopInstall
    {
        string stage;
        double deadline;
        internal bool Busy => stage!=null;
        internal string Error { get; private set; }
        internal bool Auto { get; private set; }=SavedOptions.Read("DownloadUpdates",0)==1;
        bool started;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        System.Diagnostics.Process worker;
#endif

        internal void Toggle()
        {
            Auto=!Auto;
            if (Auto) started=false;
            SavedOptions.Write("DownloadUpdates",Auto?1:0);
            SavedOptions.Save();
        }

        internal void CancelDownload(DesktopUpdate update)
        {
            started=true; // An explicit cancel pauses automatic downloads until the next launch.
            update.Cancel();
        }

        internal void Begin(DesktopUpdate update)
        {
            if (Busy || update.State!=DesktopUpdate.Phase.Ready || Application.isBatchMode || Application.isEditor) return;
#if (UNITY_STANDALONE_OSX || UNITY_STANDALONE_WIN) && !UNITY_EDITOR
            Error=null;
            try
            {
                var root=Directory.GetParent(Application.dataPath).FullName;
#if UNITY_STANDALONE_OSX
                if (!root.EndsWith(".app",StringComparison.OrdinalIgnoreCase) || root.Contains("/AppTranslocation/"))
                    throw new IOException();
                var folder=Directory.GetParent(root).FullName;
#else
                var folder=root;
#endif
                stage=Path.Combine(folder,".siltline-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage);
                Start(root,update);
                deadline=Time.realtimeSinceStartupAsDouble+180;
            }
            catch (Exception)
            {
                Abort("Could not start the installer. Use a writable game folder or get the ZIP.",true);
            }
#endif
        }

        internal void Tick(DesktopUpdate update,bool main)
        {
            if (!started && main && Auto && update.State==DesktopUpdate.Phase.Available)
            {
                started=true;
                update.Download();
            }
            if (!Busy) return;
            try
            {
                string failed=Path.Combine(stage,"failed"),ready=Path.Combine(stage,"ready");
                if (File.Exists(failed)) Abort(File.ReadAllText(failed).Trim());
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                else if (worker.HasExited) Abort("Windows blocked the installer. Use View releases to get the ZIP.",true);
#endif
                else if (Time.realtimeSinceStartupAsDouble>deadline || File.Exists(Path.Combine(stage,"finished")))
                    Abort("Installer timed out. Your game is unchanged.");
                else if (File.Exists(ready))
                {
                    // Claim the helper's live invitation. If it expires first,
                    // the rename fails and the current game stays open.
                    File.Move(ready,Path.Combine(stage,"apply"));
                    stage=null;
                    Application.Quit();
                }
            }
            catch (IOException) { Abort("Could not verify the update. Your game is unchanged."); }
            catch (UnauthorizedAccessException) { Abort("The game folder is read-only."); }
            // A verified download may have changed or disappeared on disk.
            if (Error!=null) update.Check();
        }

        internal void Abort(string reason=null,bool stopped=false)
        {
            Error=reason;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            worker?.Dispose();
            worker=null;
#endif
            if (!Busy) return;
            try
            {
                File.WriteAllText(Path.Combine(stage,"cancel"),"");
                // If the helper is still unwinding, it owns cleanup. Never
                // recursively delete a stage that may contain a backup.
                if (stopped || File.Exists(Path.Combine(stage,"finished")))
                {
                    foreach (var file in new[]{"cancel","failed","ready","finished"})
                        File.Delete(Path.Combine(stage,file));
                    Directory.Delete(stage);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            stage=null;
        }

#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        // Process.Start is not implemented on the Mac IL2CPP backend. Pass
        // literal argv entries to Darwin so paths never become shell input.
        [DllImport("libSystem.B.dylib")] static extern int getpid();
        [DllImport("libSystem.B.dylib")] static extern IntPtr _NSGetEnviron();
        [DllImport("libSystem.B.dylib")] static extern int posix_spawn(out int pid,string path,
            IntPtr actions,IntPtr attributes,IntPtr[] argv,IntPtr envp);

        internal string Probe(DesktopUpdate update)
        {
            if (!Application.isBatchMode || update.State!=DesktopUpdate.Phase.Ready)
                throw new InvalidOperationException();
            string folder=Path.Combine(Path.GetTempPath(),"Siltline-"+Guid.NewGuid().ToString("N"));
            stage=Path.Combine(folder,"stage");
            Directory.CreateDirectory(stage);
            var app=Path.Combine(folder,"Probe.app");
            Directory.CreateDirectory(Path.Combine(app,"Contents"));
            Start(app,update);
            return folder;
        }

        void Start(string app,DesktopUpdate update)
        {
            string[] args={"/bin/sh",Path.Combine(Application.streamingAssetsPath,"InstallMac.sh"),
                stage,app,update.ArchivePath,update.Sha256,update.Version,getpid().ToString()};
            var argv=new IntPtr[args.Length+1];
            try
            {
                for (int i=0;i<args.Length;i++) argv[i]=Marshal.StringToHGlobalAnsi(args[i]);
                int result=posix_spawn(out _,args[0],IntPtr.Zero,IntPtr.Zero,argv,Marshal.ReadIntPtr(_NSGetEnviron()));
                if (result!=0) throw new IOException();
            }
            finally { foreach (var ptr in argv) if (ptr!=IntPtr.Zero) Marshal.FreeHGlobal(ptr); }
        }
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
        void Start(string folder,DesktopUpdate update)
        {
            string system=Environment.GetFolderPath(Environment.SpecialFolder.System);
            var start=new System.Diagnostics.ProcessStartInfo
            {
                FileName=Path.Combine(system,"WindowsPowerShell","v1.0","powershell.exe"),
                UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=folder,
                Arguments="-NoLogo -NoProfile -NonInteractive -File"
            };
            using var self=System.Diagnostics.Process.GetCurrentProcess();
            foreach (string arg in new[]{Path.Combine(Application.streamingAssetsPath,"InstallWindows.ps1"),
                stage,folder,update.ArchivePath,update.Sha256,update.Version,self.Id.ToString()})
                start.Arguments+=" \""+arg+"\"";
            worker=System.Diagnostics.Process.Start(start);
            if (worker==null) throw new IOException();
        }
#endif
    }
}
