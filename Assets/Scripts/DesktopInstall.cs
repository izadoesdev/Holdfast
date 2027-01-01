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
        string stage, ready, finished;
        IDisposable archiveLock;
        const int StallSeconds=180;
        double deadline,nextPoll;
        FileInfo progress;
        // Each byte records one preparation step. Only a confirmed quit authorizes a swap.
        static readonly string[] steps={"Checking the download","Unpacking the update","Preparing game data",
            "Preparing media files","Verifying the new game","Restarting Holdfast"};
        int step;
        internal string Status => closingUpdate==null ? steps[step] : "Waiting for Holdfast to close";
        internal float Progress => (float)step/(steps.Length-1);
        internal bool Restarting => step==steps.Length-1;
        internal bool Busy => stage!=null || Restarting;
        internal string Error { get; private set; }=!SavedOptions.Check && SavedOptions.Flag("-siltline-update-restored")
            ? "The update failed. You're running the previous version." : null;
        internal bool Auto { get; private set; }=SavedOptions.Read("DownloadUpdates",0)==1;
        bool started;
        DesktopUpdate closingUpdate;
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        int worker;
        bool WorkerExited => worker>0 && Wait(worker,NoHang);
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
        System.Diagnostics.Process worker;
        bool WorkerExited => worker.HasExited;
#else
        bool WorkerExited => false;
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

        void CreateStage(string path)
        {
            stage=path;
            ready=Path.Combine(stage,"ready");
            finished=Path.Combine(stage,"finished");
            Directory.CreateDirectory(stage);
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
                archiveLock=update.LockArchive();
                CreateStage(Path.Combine(folder,".siltline-"+Guid.NewGuid().ToString("N")));
                Start(root,update);
                deadline=Time.realtimeSinceStartupAsDouble+StallSeconds;
            }
            catch (DesktopUpdate.ArchiveBusy e) { Abort(e.Message,true); }
            catch (Exception)
            {
                Abort("Could not start the installer. Move the game to a folder you can change, or get the ZIP.",true);
            }
#endif
        }

        internal void Tick(DesktopUpdate update,bool main)
        {
            if (main && !Busy) update.Refresh();
            if (!started && main && Auto && update.State==DesktopUpdate.Phase.Available)
            {
                started=true;
                update.Download();
            }
            if (stage==null) return;
            double now=Time.realtimeSinceStartupAsDouble;
            if ((!Restarting || closingUpdate!=null) && now<nextPoll) return;
            nextPoll=now+.1;
            bool stopped=WorkerExited;
            try
            {
                // Both helpers close the error file before signalling finished.
                // An early exit can leave no files at all.
                if (stopped || File.Exists(finished))
                {
                    string failed=Path.Combine(stage,"failed");
                    var lines=File.Exists(failed) ? File.ReadAllLines(failed) : Array.Empty<string>();
                    Abort(lines.Length>0 ? lines[0] : "Could not run the installer. Use View releases to get the ZIP.",stopped);
                    // Only a rejected input invalidates the download. Local errors can retry installation offline.
                    if (lines.Length>1) update.InstallFailed(lines[1]);
                    if (update.State==DesktopUpdate.Phase.Checking) Error=null;
                    return;
                }
                if (step<steps.Length-2)
                {
                    progress??=new FileInfo(Path.Combine(stage,"progress"));
                    progress.Refresh();
                    if (progress.Exists && progress.Length>step)
                    {
                        step=(int)Math.Min(progress.Length,steps.Length-2);
                        deadline=now+StallSeconds;
                    }
                }
                if (now>deadline)
                    Abort("Installer timed out. Your game is unchanged.");
                else if (closingUpdate!=null) return;
                else if (Restarting)
                {
                    // Claim the helper's live invitation. If it expires first,
                    // the rename fails and the current game stays open.
                    File.Move(ready,Path.Combine(stage,"closing"));
                    closingUpdate=update;
                    Application.quitting+=Quitting;
                    Application.Quit();
                }
                else if (File.Exists(ready))
                {
                    // Draw the handoff before quitting. Back can still cancel on the next frame.
                    step=steps.Length-1;
                }
            }
            catch (IOException) { Abort("Could not verify the update. Your game is unchanged.",stopped); }
            catch (UnauthorizedAccessException) { Abort("The game folder is read-only.",stopped); }
        }

        // A declined quit followed by a crash must never authorize replacement.
        void Quitting()
        {
            Application.quitting-=Quitting;
            try
            {
                File.Move(Path.Combine(stage,"closing"),Path.Combine(stage,"apply"));
                stage=ready=finished=null;
                closingUpdate.RecordInstall();
                closingUpdate=null;
            }
            catch (IOException) { Abort(); }
            catch (UnauthorizedAccessException) { Abort(); }
        }

        internal void Abort(string reason=null,bool stopped=false)
        {
            if (closingUpdate!=null) Application.quitting-=Quitting;
            closingUpdate=null;
            archiveLock?.Dispose();
            archiveLock=null;
            Error=reason;
            step=0;
            progress=null;
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            // Reap a cancelled helper off the game thread. After a restart
            // claim the helper needs us to exit, so never wait for it there.
            if (Busy && !stopped && worker>0)
            {
                int pid=worker;
                _=System.Threading.Tasks.Task.Run(()=>Wait(pid,0));
            }
            worker=0;
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
            worker?.Dispose();
            worker=null;
#endif
            if (!Busy) return;
            try
            {
                var cancel=Path.Combine(stage,"cancel");
                var closing=Path.Combine(stage,"closing");
                if (File.Exists(closing)) File.Move(closing,cancel);
                else File.WriteAllText(cancel,"");
                // If the helper is still unwinding, it owns cleanup. Never
                // recursively delete a stage that may contain a backup.
                if (stopped || File.Exists(finished))
                {
                    foreach (var file in new[]{"cancel","failed","ready","closing","apply","progress","finished"})
                        File.Delete(Path.Combine(stage,file));
                    Directory.Delete(stage);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            stage=ready=finished=null;
        }

#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        // Process.Start is not implemented on the Mac IL2CPP backend. Pass
        // literal argv entries to Darwin so paths never become shell input.
        [DllImport("libSystem.B.dylib")] static extern int getpid();
        [DllImport("libSystem.B.dylib")] static extern IntPtr _NSGetEnviron();
        [DllImport("libSystem.B.dylib")] static extern int posix_spawn(out int pid,string path,
            IntPtr actions,IntPtr attributes,IntPtr[] argv,IntPtr envp);
        [DllImport("libSystem.B.dylib",SetLastError=true)] static extern int waitpid(int pid,IntPtr status,int options);
        const int NoHang=1,Interrupted=4; // Darwin WNOHANG and EINTR

        static bool Wait(int pid,int options)
        {
            int result;
            do result=waitpid(pid,IntPtr.Zero,options);
            while (result<0 && Marshal.GetLastWin32Error()==Interrupted);
            return result!=0;
        }

        internal string Probe(DesktopUpdate update)
        {
            if (!Application.isBatchMode || update.State!=DesktopUpdate.Phase.Ready)
                throw new InvalidOperationException();
            string folder=Path.Combine(Path.GetTempPath(),"Siltline-"+Guid.NewGuid().ToString("N"));
            CreateStage(Path.Combine(folder,"stage"));
            var app=Path.Combine(folder,"Probe.app");
            Directory.CreateDirectory(Path.Combine(app,"Contents"));
            Start(app,update);
            return folder;
        }

        void Start(string app,DesktopUpdate update)
        {
            string[] args={"/bin/sh",Path.Combine(Application.streamingAssetsPath,"InstallMac.sh"),
                stage,app,update.ArchivePath,update.Sha256,update.Version,getpid().ToString(),update.ArchiveFormat};
            var argv=new IntPtr[args.Length+1];
            try
            {
                for (int i=0;i<args.Length;i++) argv[i]=Marshal.StringToHGlobalAnsi(args[i]);
                int result=posix_spawn(out worker,args[0],IntPtr.Zero,IntPtr.Zero,argv,Marshal.ReadIntPtr(_NSGetEnviron()));
                if (result!=0) throw new IOException();
            }
            finally { foreach (var ptr in argv) if (ptr!=IntPtr.Zero) Marshal.FreeHGlobal(ptr); }
        }
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
        void Start(string folder,DesktopUpdate update)
        {
            string system=Environment.GetFolderPath(Environment.SpecialFolder.System);
            using var self=System.Diagnostics.Process.GetCurrentProcess();
            // Stock Windows runs no script file. This lets the one bundled here run, unless a Group Policy forbids it.
            var start=new System.Diagnostics.ProcessStartInfo
            {
                FileName=Path.Combine(system,"WindowsPowerShell","v1.0","powershell.exe"),
                UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=folder,
                ArgumentList={"-NoLogo","-NoProfile","-NonInteractive","-ExecutionPolicy","Bypass","-File",
                    Path.Combine(Application.streamingAssetsPath,"InstallWindows.ps1"),
                    stage,folder,update.ArchivePath,update.Sha256,update.Version,self.Id.ToString(),update.ArchiveFormat}
            };
            worker=System.Diagnostics.Process.Start(start);
            if (worker==null) throw new IOException();
        }
#endif
    }
}
