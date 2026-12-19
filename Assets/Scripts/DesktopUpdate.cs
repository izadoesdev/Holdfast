using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Siltline
{
    // Construct and use on Unity's main thread. Only the transfer progress is
    // shared with the worker. Await returns to Unity before publishing results.
    internal sealed class DesktopUpdate : IDisposable
    {
        internal enum Phase { Disabled, Checking, Current, Available, Downloading, Ready, Failed }
        internal Phase State { get; private set; }
        internal string Error { get; private set; }
        internal string Installed => installed ?? Application.version;
        internal string Version => offer?.Version;
        internal long Size => offer?.size ?? 0;
        internal long SavedBytes => (offer?.ZipSize ?? Size)-Size;
        internal string ArchiveFormat => offer?.name.EndsWith(".tar.xz",StringComparison.Ordinal)==true ? "xz" : "zip";
        internal (long bytes,float fraction,int percent) Progress
        {
            get
            {
                if (Size<=0) return default;
                // Read the worker once. The bar can round to full with bytes still missing.
                long bytes=State==Phase.Ready ? Size : active?.Progress ?? offer.Bytes;
                return (bytes,(float)bytes/Size,(int)(100m*bytes/Size));
            }
        }
        internal bool Verifying => active is { Stopping:false, Verifying:true };
        internal float BytesPerSecond => active is { Stopping:false } && Stopwatch.GetTimestamp()-Interlocked.Read(ref active.SampleAt)<3*Stopwatch.Frequency
            ? active.BytesPerSecond : 0;
        internal int RetrySeconds
        {
            get
            {
                if (active==null || active.Stopping) return 0;
                long left=Interlocked.Read(ref active.RetryUntil)-Stopwatch.GetTimestamp();
                return left<=0 ? 0 : (int)((left+Stopwatch.Frequency-1)/Stopwatch.Frequency);
            }
        }
        internal string ArchivePath => State==Phase.Ready ? archive : null;
        internal string Sha256 => State==Phase.Ready ? offer.Hash : null;
        internal bool NewsPending { get; private set; }
        internal bool OfferPending => Version!=seenOffer &&
            State is Phase.Available or Phase.Downloading or Phase.Ready;

        const int RangeBytes=2*1024*1024, RangeCount=3;
        const string Repository="izadoesdev/Holdfast";
        const string Latest="https://api.github.com/repos/"+Repository+"/releases/latest";
        const string Releases="https://github.com/"+Repository+"/releases/";
        internal const string ReleasePage=Releases+"latest";
        const string Downloads=Releases+"download/";
        readonly string installed, archive;
        readonly bool fixture;
        bool checkedInstall;
        string seenOffer;
        double nextCheck;
        Asset offer;
        Request active;

        sealed class Request
        {
            internal readonly CancellationTokenSource Stop=new();
            internal bool Stopping;
            long received;
            internal long Received { get => Interlocked.Read(ref received); set => Interlocked.Exchange(ref received,value); }
            internal volatile float BytesPerSecond;
            internal volatile bool Verifying;
            internal int RetryDelay;
            internal long RetryUntil, SampleAt;

            // Show bytes in flight, but pause and resume only at the saved prefix.
            long downloaded,sample,mark;
            internal long Progress => Stopping ? Received : Math.Max(Received,Interlocked.Read(ref downloaded));

            internal void StartReading()
            {
                sample=Received;
                Interlocked.Exchange(ref downloaded,sample);
                mark=Stopwatch.GetTimestamp();
            }

            internal void Advance(int count)
            {
                lock (this)
                {
                    long position=Interlocked.Add(ref downloaded,count);
                    long now=Stopwatch.GetTimestamp();
                    double elapsed=(now-mark)/(double)Stopwatch.Frequency;
                    if (elapsed<.5) return;
                    float rate=(float)((position-sample)/elapsed);
                    BytesPerSecond=BytesPerSecond>0 ? (3*BytesPerSecond+rate)/4 : rate;
                    Interlocked.Exchange(ref SampleAt,now);
                    sample=position;
                    mark=now;
                }
            }
        }

        [Serializable] sealed class Release
        {
            public string tag_name=null;
            public bool draft=false, prerelease=false;
            public Asset[] assets=null;
        }

        [Serializable] sealed class Asset
        {
            public string name=null, state=null, digest=null, browser_download_url=null;
            public long size=0;
            internal string Version { get; set; }
            internal Asset Fallback { get; set; }
            internal long ZipSize => Fallback?.ZipSize ?? size;
            internal string RejectedKey => "UpdateRejected-"+Hash;
            internal long Bytes { get; set; }
            internal long Remaining => size-Bytes;
            internal bool Verified { get; set; }
            [NonSerialized] string hash;
            internal string Hash => hash ??= digest.Substring(7).ToLowerInvariant();
        }

        string NewsKey => "UpdateNews-"+installed;

#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        // Explicit headless check with a previously packaged, read-only ZIP.
        internal DesktopUpdate(string fixture)
        {
            if (!Application.isBatchMode || !SavedOptions.Flag("-check-updates")) throw new InvalidOperationException();
            installed="0.0.0";
            archive=fixture;
            this.fixture=true;
            NewsPending=true;
            State=Phase.Current;
            Check();
        }

        // Byte 1 waits for a refill. A rejected byte 6 must cancel stalled byte 4.
        sealed class RangeReplies : HttpMessageHandler
        {
            internal readonly byte[] Bytes={1,2,3,4,5,6,7};
            internal readonly Request Request=new();
            internal bool Drained;
            internal HttpStatusCode? LastStatus;
            readonly TaskCompletionSource<bool> refill=new(TaskCreationOptions.RunContinuationsAsynchronously);

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken token)
            {
                foreach (var range in message.Headers.Range.Ranges)
                {
                    int i=(int)range.From.Value;
                    if (range.To!=i) throw new InvalidDataException("Expected a one-byte range");
                    if (i==1)
                    {
                        using var cancel=token.Register(()=>refill.TrySetCanceled());
                        await refill.Task;
                    }
                    if (i==3)
                    {
                        if (Request.Received!=1) throw new InvalidDataException("Update window advanced before saving its prefix");
                        refill.SetResult(true);
                    }
                    if (i==4 && LastStatus.HasValue)
                    {
                        try { await Task.Delay(Timeout.Infinite,token); }
                        finally { Drained=true; }
                    }
                    if (i==6 && LastStatus is HttpStatusCode status && status!=HttpStatusCode.PartialContent)
                        return new HttpResponseMessage(status);
                    var content=new ByteArrayContent(Bytes,i,1);
                    int from=i==6 && LastStatus.HasValue ? 5 : i;
                    content.Headers.ContentRange=new ContentRangeHeaderValue(from,from,Bytes.Length);
                    return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content=content };
                }
                throw new InvalidDataException("Missing update range");
            }
        }

        static async Task CheckResume()
        {
            await CheckResume(null);
            await CheckResume(HttpStatusCode.PartialContent);
            await CheckResume(HttpStatusCode.Forbidden);
            await CheckResume(HttpStatusCode.ServiceUnavailable);
        }

        static async Task CheckResume(HttpStatusCode? lastStatus)
        {
            var replies=new RangeReplies { LastStatus=lastStatus };
            var bytes=replies.Bytes;
            using var client=new HttpClient(replies);
            var request=replies.Request;
            using var stop=request.Stop;
            stop.CancelAfter(5000);
            using var output=new MemoryStream();
            using var hash=SHA256.Create();
            var first=await Get(client,new Uri(Downloads+"fixture"),0,stop.Token,0);
            bool interrupted=false;
            using (first.response)
            {
                try { await SaveRanges(client,first,output,hash,request,bytes.Length,1); }
                catch (HttpRequestException) { interrupted=true; }
            }
            if (interrupted!=(lastStatus==HttpStatusCode.ServiceUnavailable))
                throw new InvalidDataException("Range failure bypassed the download retry policy");
            int saved=lastStatus.HasValue ? 4 : bytes.Length;
            if (replies.Drained!=lastStatus.HasValue || request.Verifying==lastStatus.HasValue ||
                stop.IsCancellationRequested || output.Length!=saved || request.Progress!=saved || request.Received!=saved)
                throw new InvalidDataException("Incorrect saved update prefix");

            // Reproduce two outages during full-body fallback. The last reply crosses
            // the saved boundary inside a read.
            if (lastStatus.HasValue) foreach (int count in new[]{5,2,bytes.Length})
            {
                using var reply=new HttpResponseMessage(HttpStatusCode.OK) { Content=new ByteArrayContent(bytes,0,count) };
                reply.Content.Headers.ContentLength=bytes.Length;
                long start=BodyStart(reply,bytes.Length,output.Position);
                try { await Save(reply.Content,output,hash,new byte[3],request,bytes.Length,start); }
                catch (EndOfStreamException) when (count<bytes.Length && output.Length==5 && request.Received==5) { continue; }
                if (count<bytes.Length) throw new InvalidDataException("Premature download completion");
            }
            hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
            using var expected=SHA256.Create();
            if (!output.ToArray().AsSpan().SequenceEqual(bytes) || !hash.Hash.AsSpan().SequenceEqual(expected.ComputeHash(bytes)))
                throw new InvalidDataException("Resumed bytes or digest changed");
        }
#endif
        internal DesktopUpdate()
        {
            if (Application.isEditor || SavedOptions.Check) return;
            string name=Application.platform switch {
                RuntimePlatform.OSXPlayer => "Siltline-mac.zip",
                RuntimePlatform.WindowsPlayer => "Siltline-windows.zip",
                _ => null
            };
            if (name==null) return;
            installed=Application.version;
            NewsPending=SavedOptions.Read(NewsKey,0)==0;
            string folder=Application.persistentDataPath;
            if (!Path.IsPathRooted(folder)) return;
            archive=Path.Combine(folder,"Updates",name);
            State=Phase.Current;
            Check();
        }

        internal void MarkNewsSeen()
        {
            if (!NewsPending) return;
            NewsPending=false;
            SavedOptions.Write(NewsKey,1);
            SavedOptions.Save();
        }

        internal void MarkOfferSeen()
        {
            if (OfferPending) seenOffer=Version;
        }

        // A fresh launch always checks. At the title retry a failed lookup
        // sooner, without replacing a paused transfer or a verified download.
        internal void Refresh()
        {
            if (fixture || offer!=null || State is not (Phase.Current or Phase.Failed)) return;
            if (!checkedInstall)
            {
                checkedInstall=true;
                string expected=InstallPrefix(installed);
                _=Task.Run(()=>ClearInstalledDownload(expected));
            }
            if (Time.realtimeSinceStartupAsDouble>=nextCheck) Check();
        }

        // Launch Services and Start-Process can succeed before the new player crashes.
        // Only the target version reaching its menu may clear this exact download.
        string Receipt => archive+".installed";
        static string InstallPrefix(string version) => version+"\n"+Application.dataPath+"\n";

        internal void RecordInstall()
        {
            try
            {
                File.Delete(Receipt);
                using var writer=new StreamWriter(File.Open(Receipt,FileMode.CreateNew,FileAccess.Write));
                writer.Write(InstallPrefix(Version)+Sha256);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        void ClearInstalledDownload(string prefix)
        {
            try
            {
                if (!File.Exists(Receipt)) return;
                using var ownership=LockArchive();
                if (new FileInfo(Receipt).Length!=System.Text.Encoding.UTF8.GetByteCount(prefix)+64) return;
                string receipt=File.ReadAllText(Receipt);
                if (!receipt.StartsWith(prefix,StringComparison.Ordinal)) return;
                if (File.Exists(archive))
                {
                    using var hash=SHA256.Create();
                    byte[] digest;
                    using (var file=File.OpenRead(archive)) digest=hash.ComputeHash(file);
                    if (Matches(digest,receipt.Substring(prefix.Length))) File.Delete(archive);
                }
                File.Delete(Receipt);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        internal void Check()
        {
            if (State!=Phase.Disabled && active==null) _=Run(null);
        }

        internal void Download()
        {
            if (SavedOptions.Check || State!=Phase.Available) return;
            // If a pause is still unwinding, resume once that worker has released the file.
            if (active!=null) State=Phase.Downloading;
            else _=Run(offer);
        }

        internal void Cancel()
        {
            if (State!=Phase.Downloading) return;
            State=Phase.Available;
            active.Stopping=true;
            active.Stop.CancelAfter(0);
        }

        internal void InstallFailed(string recovery)
        {
            if (recovery=="full" && offer?.Fallback!=null)
            {
                // The helper rejected these exact bytes, which can still be cached after restart.
                SavedOptions.Write(offer.RejectedKey,1);
                SavedOptions.Save();
                OfferFull();
            }
            else if (recovery=="check") Check();
        }

        void OfferFull()
        {
            offer=offer.Fallback;
            State=Phase.Available;
        }

        public void Dispose()
        {
            // Do not wait for a socket or a file to close on the game thread.
            active?.Stop.CancelAfter(0);
            active=null;
            State=Phase.Disabled;
        }

        static bool Interrupted(Exception e) => e is HttpRequestException or OperationCanceledException or EndOfStreamException;

        async Task Run(Asset selected)
        {
            var request=active=new Request { Received=selected?.Bytes ?? 0 };
            using var stop=request.Stop;
            bool download=selected!=null;
            State=download ? Phase.Downloading : Phase.Checking;
            Error=null;
            offer=selected;
            try
            {
                var choices=await Task.Run(()=>Process(request,selected),stop.Token);
                if (active!=request) return;
                if (download)
                {
                    Debug.Assert(request.Received==selected.size,"Incomplete transfer reported as ready");
                    selected.Verified=true;
                }
                else
                {
                    offer=Choose(choices);
                    // A quit between the last write and the rename can leave a whole file in .part.
                    // Verify only the chosen candidate. A corrupt one must not win on cost again.
                    while (!fixture && offer is { Verified:false, Remaining:0 })
                    {
                        request.Verifying=true;
                        var candidate=offer;
                        bool recovered=await Task.Run(()=>Recover(candidate,stop.Token),stop.Token);
                        if (active!=request) return;
                        if (recovered) { candidate.Verified=true; break; }
                        candidate.Bytes=0;
                        offer=Choose(choices);
                    }
                }
                State=offer==null ? Phase.Current : offer.Verified ? Phase.Ready : Phase.Available;
            }
            catch (Exception e)
            {
                if (active!=request) return;
                if (fixture && !download) Debug.LogWarning("Release lookup failed: "+e.GetBaseException().GetType().Name);
                if (download && e is ArchiveBusy)
                {
                    // No bytes changed here. Resume can reuse the same trusted offer.
                    State=Phase.Available;
                    Error=e.Message;
                    return;
                }
                if (download && (Interrupted(e) || request.Stopping && e is ObjectDisposedException))
                {
                    selected.Bytes=request.Received;
                    if (request.Stopping)
                    {
                        if (State==Phase.Downloading) _=Run(selected);
                        else if (selected.Remaining==0) Error="Download saved. Resume to finish verification.";
                        return;
                    }
                    State=Phase.Available;
                    Error=selected.Bytes>0 ? "Connection interrupted. Resume when you're back online." :
                        "Could not connect. Try downloading again later.";
                    return;
                }
                if (e is InvalidDataException && selected?.Fallback!=null)
                {
                    OfferFull();
                    Error="Small update failed verification. Download the full game instead.";
                    return;
                }
                offer=null;
                State=Phase.Failed;
                Error=e is ArchiveBusy ? e.Message :
                    e is InvalidDataException ? "Update could not be verified. Check again." :
                    e is UnauthorizedAccessException ? "Cannot write to the updates folder." :
                    download ? "Download failed. Check your connection and free space." :
                    "Could not check for updates. Try again later.";
            }
            finally
            {
                if (active==request)
                {
                    active=null;
                    if (!download || State==Phase.Failed)
                        nextCheck=Time.realtimeSinceStartupAsDouble+(State==Phase.Failed ? 120 : 900);
                }
            }
        }

        async Task<Asset[]> Process(Request request,Asset selected)
        {
            // SaveRanges bounds concurrency. Unity's native Mac player throws on MaxConnectionsPerServer.
            using var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false }) {
                Timeout=TimeSpan.FromSeconds(15), MaxResponseContentBufferSize=1024*1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Siltline-Updater");
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            if (fixture)
            {
                await CheckResume();
                // A missing or invalid snapshot must fail the offline check, never fall back to GitHub.
                if (SavedOptions.Flag("-update-metadata"))
                    return Candidates(File.ReadAllText(PlayerCheck.Value("-update-metadata")),request);
            }
#endif
            if (selected!=null)
            {
                await Fetch(client,selected,request);
                return null;
            }
            using var response=await client.GetAsync(Latest,request.Stop.Token);
            response.EnsureSuccessStatusCode();
            return Candidates(await response.Content.ReadAsStringAsync(),request);
        }

        Asset[] Candidates(string json,Request request)
        {
            var token=request.Stop.Token;
            var release=JsonUtility.FromJson<Release>(json);
            string name=Path.GetFileName(archive);
            var full=Select(release,installed,name);
            if (full==null) return Array.Empty<Asset>();
            bool cached=request.Verifying=File.Exists(archive);
            full.Verified=cached && Verify(archive,full,token);
            if (full.Verified || fixture) return new[]{full};
            string stem=Path.GetFileNameWithoutExtension(name);
            string target=full.Hash.Substring(0,16);
            var small=Find(release,stem+"-"+target+".tar.xz");
#if UNITY_STANDALONE_WIN
            if (small!=null && !CanUnpackXz()) small=null;
#endif
            var compact=Find(release,stem+"-from-"+installed+"-"+target+".update");
            var choices=new[]{full,small,compact};
            foreach (var asset in choices)
            {
                if (asset==null) continue;
                asset.Version=full.Version;
                asset.Verified=cached && asset!=full && Verify(archive,asset,token);
                var partial=new FileInfo(PartialPath(asset));
                if (partial.Exists && partial.Length<=asset.size) asset.Bytes=partial.Length;
            }
            return choices;
        }

        // Read preferences back on the game thread. Prefer a complete game on ties.
        static Asset Choose(Asset[] choices)
        {
            Asset best=null;
            foreach (var asset in choices)
            {
                if (asset==null) continue;
                if (best!=null && (asset.size>=best.ZipSize || SavedOptions.Read(asset.RejectedKey,0)!=0 ||
                    !asset.Verified && asset.Remaining>=best.Remaining)) continue;
                asset.Fallback=best;
                if (asset.Verified) return asset;
                best=asset;
            }
            return best;
        }

#if UNITY_STANDALONE_WIN
        // Some Windows tar versions need an external xz program. Only use built-in support.
        static bool CanUnpackXz()
        {
            try
            {
                using var tar=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName=Path.Combine(Environment.SystemDirectory,"tar.exe"), Arguments="--version",
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true
                });
                return tar.WaitForExit(2000) && tar.ExitCode==0 && tar.StandardOutput.ReadToEnd().Contains("liblzma/");
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or NotSupportedException)
            {
                return false;
            }
        }
#endif

        string PartialPath(Asset asset) => archive+"."+asset.Hash+".part";

        // Only prune other transfers while holding the archive lock.
        void RemoveInterruptedDownloads(Asset selected)
        {
            string folder=Path.GetDirectoryName(archive);
            if (!Directory.Exists(folder)) return;
            try
            {
                var cutoff=DateTime.UtcNow.AddDays(-1);
                var keep=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var asset=selected;asset!=null;asset=asset.Fallback) keep.Add(PartialPath(asset));
                foreach (string path in Directory.EnumerateFiles(folder,Path.GetFileName(archive)+".*.part"))
                    if (!keep.Contains(path) && File.GetLastWriteTimeUtc(path)<cutoff) File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }

        static Asset Select(Release release,string installed,string name)
        {
            string tag=release?.tag_name;
            if (string.IsNullOrEmpty(tag) || release.draft || release.prerelease || release.assets==null)
                throw new InvalidDataException();
            string version=tag[0]=='v' ? tag.Substring(1) : tag;
            if (!System.Version.TryParse(version,out var latest) || latest.ToString()!=version ||
                !System.Version.TryParse(installed,out var current)) throw new InvalidDataException();
            if (latest<=current) return null;
            var full=Find(release,name) ?? throw new InvalidDataException();
            full.Version=version;
            return full;
        }

        static Asset Find(Release release,string name)
        {
            Asset found=null;
            foreach (var asset in release.assets)
            {
                if (asset?.name!=name) continue;
                if (found!=null || asset.state!="uploaded" || asset.size<=0 ||
                    asset.browser_download_url!=Downloads+release.tag_name+"/"+name ||
                    asset.digest?.Length!=71 || !asset.digest.StartsWith("sha256:",StringComparison.Ordinal))
                    return null;
                foreach (char c in asset.Hash)
                    if (!Uri.IsHexDigit(c)) return null;
                found=asset;
            }
            return found;
        }

        // Unity's Mac backends enforce FileShare only inside this process.
        // Darwin releases the exclusive lock even if the game is killed.
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
        sealed class MacLock : IDisposable
        {
            [System.Runtime.InteropServices.DllImport("libSystem.B.dylib")] static extern int open(string path,int flags);
            [System.Runtime.InteropServices.DllImport("libSystem.B.dylib")] static extern int close(int fd);
            readonly int fd;

            internal MacLock(string path)
            {
                using (File.Open(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite)) { }
                const int Exclusive=0x20,NonBlocking=4,CloseOnExec=0x1000000;
                fd=open(path,Exclusive|NonBlocking|CloseOnExec);
                if (fd<0) throw new IOException();
            }

            public void Dispose() => close(fd);
        }
#endif
        internal sealed class ArchiveBusy : IOException
        {
            internal ArchiveBusy(IOException cause) :
                base("Close other copies of Holdfast and check the updates folder permissions.",cause) { }
        }

        // The helper reopens the archive after hashing it. Keep other copies from
        // replacing it between that check and extraction.
        internal IDisposable LockArchive()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(archive));
            string path=archive+".lock";
            try
            {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
                return new MacLock(path);
#else
                return File.Open(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
#endif
            }
            catch (IOException e) { throw new ArchiveBusy(e); }
        }

        bool Recover(Asset asset,CancellationToken token)
        {
            using var ownership=LockArchive();
            string partial=PartialPath(asset);
            var file=new FileInfo(partial);
            if (!file.Exists) return File.Exists(archive) && Verify(archive,asset,token);
            if (file.Length!=asset.size) return false;
            if (!Verify(partial,asset,token))
            {
                token.ThrowIfCancellationRequested();
                File.Delete(partial);
                return false;
            }
            Publish(partial,token);
            return true;
        }

        async Task Fetch(HttpClient client,Asset asset,Request request)
        {
            var token=request.Stop.Token;
            using var ownership=LockArchive();
            // A different copy can finish between the release check and Resume.
            if (File.Exists(archive))
            {
                request.Verifying=true;
                if (Verify(archive,asset,token))
                {
                    request.Received=asset.size;
                    return;
                }
            }
            token.ThrowIfCancellationRequested();
            string partial=PartialPath(asset);
            RemoveInterruptedDownloads(asset);
            using (var file=File.Open(partial,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            {
                var buffer=new byte[128*1024];
                if (file.Length>asset.size) file.SetLength(0);
                var url=new Uri(asset.browser_download_url);
                bool parallel=asset.size-file.Length>=2*RangeCount*RangeBytes;
                int retries=0;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    bool cached=file.Length>0;
                    request.Received=file.Length;
                    request.Verifying=cached;
                    using var hash=SHA256.Create();
                    int count;
                    while ((count=file.Read(buffer,0,buffer.Length))>0)
                    {
                        token.ThrowIfCancellationRequested();
                        hash.TransformBlock(buffer,0,count,buffer,0);
                    }
                    request.Verifying=file.Position==asset.size;
                    // Keep the open file and its running digest across short outages.
                    bool useRange=true;
                    while (file.Position<asset.size)
                    {
                        request.RetryDelay=2<<retries;
                        try
                        {
                            long offset=useRange ? file.Position : 0;
                            long? end=parallel ? offset+RangeBytes-1 : (long?)null;
                            parallel=false; // After any range failure, resume with one stream.
                            var reply=await Get(client,url,offset,token,end);
                            using var response=reply.response;
                            if (!CheckStatus(response,request))
                            {
                                if (offset>0 && response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable) useRange=false;
                                else if (!end.HasValue) throw new IOException();
                                continue;
                            }
                            if (end.HasValue && response.StatusCode==HttpStatusCode.PartialContent)
                            {
                                await SaveRanges(client,reply,file,hash,request,asset.size,RangeBytes);
                                continue;
                            }
                            long start;
                            try { start=BodyStart(response,asset.size,offset); }
                            catch (InvalidDataException) when (offset>0 || end.HasValue)
                            {
                                useRange=false;
                                continue;
                            }
                            useRange=true;
                            await Save(response.Content,file,hash,buffer,request,asset.size,start);
                        }
                        catch (Exception e) when (!token.IsCancellationRequested && Interrupted(e))
                        {
                            // All expected bytes arrived before the disconnect. Only the digest is left.
                            if (file.Position==asset.size) break;
                            if (retries>=3) throw;
                            retries++;
                            request.BytesPerSecond=0;
                            int delay=request.RetryDelay;
                            Interlocked.Exchange(ref request.RetryUntil,Stopwatch.GetTimestamp()+delay*Stopwatch.Frequency);
                            await Task.Delay(delay*1000,token);
                        }
                    }
                    hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    if (Matches(hash.Hash,asset.Hash)) break;
                    file.SetLength(0);
                    request.Received=0;
                    request.StartReading();
                    request.BytesPerSecond=0;
                    if (!cached) throw new InvalidDataException();
                    // A bad prefix gets exactly one clean download.
                }
            }
            Publish(partial,token);
        }

        void Publish(string partial,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (File.Exists(archive)) File.Replace(partial,archive,null);
            else File.Move(partial,archive);
        }

        // A rejected range or expired CDN link gets one ordinary request via GitHub.
        static bool CheckStatus(HttpResponseMessage response,Request request)
        {
            if (response.IsSuccessStatusCode) return true;
            if ((int)response.StatusCode is not (408 or 429 or 500 or 502 or 503 or 504)) return false;
            var after=response.Headers.RetryAfter;
            var wait=after?.Delta ?? (after?.Date-DateTimeOffset.UtcNow);
            if (wait?.TotalSeconds>30) throw new IOException();
            lock (request)
                if (wait?.TotalSeconds>request.RetryDelay) request.RetryDelay=(int)Math.Ceiling(wait.Value.TotalSeconds);
            throw new HttpRequestException("Download interrupted");
        }

        static async Task<(Uri url,HttpResponseMessage response)> Get(HttpClient client,Uri url,long offset,CancellationToken token,long? end=null)
        {
            while (true)
            {
                using var get=new HttpRequestMessage(HttpMethod.Get,url);
                if (offset>0 || end.HasValue) get.Headers.Range=new RangeHeaderValue(offset,end);
                var response=await client.SendAsync(get,HttpCompletionOption.ResponseHeadersRead,token);
                if (url.Host!="github.com" || response.StatusCode!=HttpStatusCode.Found) return (url,response);
                using (response)
                {
                    url=response.Headers.Location;
                    if (url==null || !url.IsAbsoluteUri || url.Scheme!="https" || !url.IsDefaultPort ||
                        url.UserInfo!="" || url.Host!="release-assets.githubusercontent.com")
                        throw new InvalidDataException();
                }
            }
        }

        static bool ExactRange(HttpResponseMessage response,long size,long offset,long end)
        {
            if (response.StatusCode!=HttpStatusCode.PartialContent || response.Content==null) return false;
            var headers=response.Content.Headers;
            var range=headers.ContentRange;
            return range!=null &&
                string.Equals(range.Unit,"bytes",StringComparison.OrdinalIgnoreCase) &&
                range.From==offset && range.To==end && range.Length==size &&
                (!headers.Contains("Content-Length") || headers.ContentLength==end-offset+1);
        }

        static long BodyStart(HttpResponseMessage response,long size,long offset)
        {
            if (offset>0 && ExactRange(response,size,offset,size-1)) return offset;
            if (response.StatusCode!=HttpStatusCode.OK || response.Content==null) throw new InvalidDataException();
            var headers=response.Content.Headers;
            if (headers.Contains("Content-Range") ||
                headers.Contains("Content-Length") && headers.ContentLength!=size) throw new InvalidDataException();
            return 0; // The server may ignore Range and send the entire ZIP.
        }

        static async Task<int> Read(Stream input,byte[] buffer,int offset,CancellationTokenSource idle)
        {
            idle.CancelAfter(30000);
            int read;
            try { read=await input.ReadAsync(buffer,offset,buffer.Length-offset,idle.Token); }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                throw new HttpRequestException("Download interrupted",e);
            }
            idle.Token.ThrowIfCancellationRequested();
            return read;
        }

        // Reuse the validated CDN URL. A buffer is free only once its bytes are saved in order.
        static async Task SaveRanges(HttpClient client,(Uri url,HttpResponseMessage response) first,
            Stream output,SHA256 hash,Request request,long size,int chunk)
        {
            long start=output.Position,nextOffset=start;
            if (!ExactRange(first.response,size,start,start+chunk-1)) return;
            using var ranges=CancellationTokenSource.CreateLinkedTokenSource(request.Stop.Token);
            var token=ranges.Token;
            var queue=new Queue<(byte[] buffer,Task<int> read)>(RangeCount);
            var pending=new List<Task<int>>(RangeCount);
            request.StartReading();
            try
            {
                while (queue.Count<RangeCount && nextOffset<size) Enqueue(new byte[chunk+1]);
                while (queue.Count>0)
                {
                    // A failed later range must interrupt a stalled head. Keep completed
                    // bytes in the queue, but never wait on an out-of-order reply twice.
                    var (buffer,head)=queue.Peek();
                    var ready=head.IsCompleted ? head : await Task.WhenAny(pending);
                    pending.Remove(ready);
                    int count=await ready;
                    token.ThrowIfCancellationRequested();
                    if (count==0)
                    {
                        // A concurrent HTTP fault still needs Fetch's retry delay.
                        foreach (var peer in pending) if (peer.IsFaulted) await peer;
                        return;
                    }
                    if (ready!=head) continue;
                    queue.Dequeue();
                    output.Write(buffer,0,count);
                    hash.TransformBlock(buffer,0,count,buffer,0);
                    request.Received=output.Position;
                    if (nextOffset<size) Enqueue(buffer);
                }
                request.Verifying=true;
            }
            finally
            {
                try
                {
                    if (pending.Count>0)
                    {
                        try { ranges.Cancel(); }
                        finally { await Task.WhenAll(pending); }
                    }
                }
                // Closing a peer's socket must not replace the original failure.
                catch (Exception e) when (Interrupted(e) || e is ObjectDisposedException) { }
                finally { request.StartReading(); }
            }

            void Enqueue(byte[] buffer)
            {
                token.ThrowIfCancellationRequested();
                int count=(int)Math.Min(chunk,size-nextOffset);
                var read=ReadRange(nextOffset,count,buffer);
                queue.Enqueue((buffer,read));
                pending.Add(read);
                nextOffset+=count;
            }

            async Task<int> ReadRange(long offset,int count,byte[] buffer)
            {
                long end=offset+count-1;
                using var next=offset==start ? null : (await Get(client,first.url,offset,token,end)).response;
                if (next!=null && (!CheckStatus(next,request) || !ExactRange(next,size,offset,end))) return 0;
                using var input=await (next ?? first.response).Content.ReadAsStreamAsync();
                using var idle=CancellationTokenSource.CreateLinkedTokenSource(token);
                using var cancel=idle.Token.Register(input.Dispose);
                int total=0,read;
                while ((read=await Read(input,buffer,total,idle))>0)
                {
                    total+=read;
                    if (total>count) return 0;
                    request.Advance(read);
                }
                if (total!=count) throw new EndOfStreamException();
                return total;
            }
        }

        static async Task Save(HttpContent content,Stream output,SHA256 hash,byte[] buffer,Request request,long size,long position)
        {
            using var input=await content.ReadAsStreamAsync();
            using var idle=CancellationTokenSource.CreateLinkedTokenSource(request.Stop.Token);
            using var cancel=idle.Token.Register(input.Dispose);
            long start=output.Position;
            request.StartReading();
            if (position<start) request.BytesPerSecond=0;
            while (true)
            {
                int read=await Read(input,buffer,0,idle);
                if (read==0) break;
                if (read>size-position)
                {
                    output.SetLength(start);
                    request.Received=start;
                    throw new InvalidDataException();
                }
                // A 200 can replay a saved prefix and disconnect before catching up.
                int skip=(int)Math.Min(read,output.Position-position);
                position+=read;
                if (skip==read) { request.StartReading(); continue; }
                output.Write(buffer,skip,read-skip);
                hash.TransformBlock(buffer,skip,read-skip,buffer,skip);
                request.Received=position;
                request.Verifying=position==size;
                request.Advance(read-skip);
            }
            Debug.Assert(output.Position==Math.Max(start,position) && request.Received==output.Position,
                "Resumed update lost or repeated saved bytes");
            if (position!=size) throw new EndOfStreamException();
        }

        static bool Verify(string path,Asset asset,CancellationToken token)
        {
            using var file=File.OpenRead(path);
            if (file.Length!=asset.size) return false;
            using var cancel=token.Register(file.Dispose);
            using var hash=SHA256.Create();
            return Matches(hash.ComputeHash(file),asset.Hash);
        }

        static bool Matches(byte[] digest,string expected) =>
            BitConverter.ToString(digest).Replace("-","").Equals(expected,StringComparison.OrdinalIgnoreCase);
    }
}
