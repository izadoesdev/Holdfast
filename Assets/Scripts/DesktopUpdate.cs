using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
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
                long bytes=State==Phase.Ready ? Size : active?.Received ?? offer.Bytes;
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

        const string Repository="izadoesdev/Siltline";
        const string Latest="https://api.github.com/repos/"+Repository+"/releases/latest";
        const string Downloads="https://github.com/"+Repository+"/releases/download/";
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
            internal long RetryUntil, SampleAt;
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
            internal string Hash => digest.Substring(7).ToLowerInvariant();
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

        // Reproduce two outages, the second while the server is replaying the
        // prefix. The third reply crosses the saved boundary inside a read.
        static async Task CheckResume()
        {
            byte[] bytes={1,2,3,4,5,6,7};
            var request=new Request();
            using var stop=request.Stop;
            using var output=new MemoryStream();
            using var hash=SHA256.Create();
            foreach (int count in new[]{4,2,bytes.Length})
            {
                using var reply=new HttpResponseMessage(HttpStatusCode.OK) { Content=new ByteArrayContent(bytes,0,count) };
                reply.Content.Headers.ContentLength=bytes.Length;
                long start=BodyStart(reply,bytes.Length,output.Position);
                try { await Save(reply.Content,output,hash,new byte[3],request,bytes.Length,start); }
                catch (EndOfStreamException) when (count<bytes.Length && output.Length==4 && request.Received==4) { continue; }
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
            if (!Path.IsPathRooted(Application.persistentDataPath)) return;
            archive=Path.Combine(Application.persistentDataPath,"Updates",name);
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
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
            if (fixture)
            {
                await CheckResume();
                // A missing or invalid snapshot must fail the offline check, never fall back to GitHub.
                if (SavedOptions.Flag("-update-metadata"))
                    return Candidates(File.ReadAllText(PlayerCheck.Value("-update-metadata")),request);
            }
#endif
            using var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false }) {
                Timeout=TimeSpan.FromSeconds(15), MaxResponseContentBufferSize=1024*1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Siltline-Updater");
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
            string stem=Path.GetFileNameWithoutExtension(name);
            string target=full.Hash.Substring(0,16);
            bool cached=request.Verifying=File.Exists(archive);
            full.Verified=cached && Verify(archive,full,token);
            if (full.Verified || fixture) return new[]{full};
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
                base("Close other copies of Siltline and check the updates folder permissions.",cause) { }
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
                        int delay=2<<retries;
                        try
                        {
                            long offset=useRange ? file.Position : 0;
                            using var response=await Get(client,asset,offset,token);
                            if (offset>0 && response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable)
                            {
                                useRange=false;
                                continue;
                            }
                            if (!response.IsSuccessStatusCode)
                            {
                                // Refresh release metadata on permanent failures instead of retrying a stale URL.
                                if ((int)response.StatusCode is not (408 or 429 or 500 or 502 or 503 or 504))
                                    throw new IOException();
                                var after=response.Headers.RetryAfter;
                                var wait=after?.Delta ?? (after?.Date-DateTimeOffset.UtcNow);
                                if (wait?.TotalSeconds>30) throw new IOException();
                                if (wait?.TotalSeconds>delay) delay=(int)Math.Ceiling(wait.Value.TotalSeconds);
                                response.EnsureSuccessStatusCode();
                            }
                            long start=BodyStart(response,asset.size,offset);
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
                            Interlocked.Exchange(ref request.RetryUntil,Stopwatch.GetTimestamp()+delay*Stopwatch.Frequency);
                            await Task.Delay(delay*1000,token);
                        }
                    }
                    hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    if (Matches(hash.Hash,asset.Hash)) break;
                    file.SetLength(0);
                    request.Received=0;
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

        static async Task<HttpResponseMessage> Get(HttpClient client,Asset asset,long offset,CancellationToken token)
        {
            var url=new Uri(asset.browser_download_url);
            for (int hop=0;;hop++)
            {
                using var get=new HttpRequestMessage(HttpMethod.Get,url);
                if (offset>0) get.Headers.Range=new System.Net.Http.Headers.RangeHeaderValue(offset,null);
                var response=await client.SendAsync(get,HttpCompletionOption.ResponseHeadersRead,token);
                if (hop!=0 || response.StatusCode!=HttpStatusCode.Found) return response;
                using (response)
                {
                    url=response.Headers.Location;
                    if (url==null || !url.IsAbsoluteUri || url.Scheme!="https" || !url.IsDefaultPort ||
                        url.UserInfo!="" || url.Host!="release-assets.githubusercontent.com")
                        throw new InvalidDataException();
                }
            }
        }

        static long BodyStart(HttpResponseMessage response,long size,long offset)
        {
            if (response.StatusCode!=HttpStatusCode.OK && response.StatusCode!=HttpStatusCode.PartialContent)
                throw new InvalidDataException();
            var headers=response.Content.Headers;
            if (response.StatusCode==HttpStatusCode.OK)
            {
                if (headers.Contains("Content-Range")) throw new InvalidDataException();
                offset=0; // The server may ignore Range and send the entire ZIP.
            }
            else
            {
                var range=headers.ContentRange;
                if (offset==0 || range==null || !string.Equals(range.Unit,"bytes",StringComparison.OrdinalIgnoreCase) ||
                    range.From!=offset || range.To!=size-1 || range.Length!=size) throw new InvalidDataException();
            }
            if (headers.Contains("Content-Length") && headers.ContentLength!=size-offset) throw new InvalidDataException();
            return offset;
        }

        static async Task Save(HttpContent content,Stream output,SHA256 hash,byte[] buffer,Request request,long size,long position)
        {
            using var input=await content.ReadAsStreamAsync();
            using var idle=CancellationTokenSource.CreateLinkedTokenSource(request.Stop.Token);
            using var cancel=idle.Token.Register(input.Dispose);
            long start=output.Position,sample=start,mark=Stopwatch.GetTimestamp();
            if (position<start) request.BytesPerSecond=0;
            while (true)
            {
                idle.CancelAfter(30000);
                int read;
                try { read=await input.ReadAsync(buffer,0,buffer.Length,idle.Token); }
                catch (Exception e) when (e is IOException or ObjectDisposedException)
                {
                    throw new HttpRequestException("Download interrupted",e);
                }
                idle.Token.ThrowIfCancellationRequested();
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
                if (skip==read) { mark=Stopwatch.GetTimestamp(); continue; }
                output.Write(buffer,skip,read-skip);
                hash.TransformBlock(buffer,skip,read-skip,buffer,skip);
                request.Received=position;
                request.Verifying=position==size;
                long now=Stopwatch.GetTimestamp();
                double elapsed=(now-mark)/(double)Stopwatch.Frequency;
                if (elapsed>=.5)
                {
                    float rate=(float)((position-sample)/elapsed);
                    float prior=request.BytesPerSecond;
                    request.BytesPerSecond=prior>0 ? (3*prior+rate)/4 : rate;
                    Interlocked.Exchange(ref request.SampleAt,now);
                    sample=position;
                    mark=now;
                }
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
