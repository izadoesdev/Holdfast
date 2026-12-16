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
        internal float Progress => State==Phase.Ready ? 1 : active?.Progress ?? offer?.Resume ?? 0;
        internal bool Verifying => active?.Verifying==true;
        internal float BytesPerSecond => active!=null && Stopwatch.GetTimestamp()-Interlocked.Read(ref active.SampleAt)<3*Stopwatch.Frequency
            ? active.BytesPerSecond : 0;
        internal int RetrySeconds
        {
            get
            {
                if (active==null) return 0;
                long left=Interlocked.Read(ref active.RetryUntil)-Stopwatch.GetTimestamp();
                return left<=0 ? 0 : (int)((left+Stopwatch.Frequency-1)/Stopwatch.Frequency);
            }
        }
        internal string ArchivePath => State==Phase.Ready ? archive : null;
        internal string Sha256 => State==Phase.Ready ? offer.Hash : null;
        internal bool NewsPending { get; private set; }
        internal bool OfferPending => !fixture && Version!=seenOffer &&
            State is Phase.Available or Phase.Downloading or Phase.Ready;

        const string Repository="izadoesdev/Siltline";
        const string Latest="https://api.github.com/repos/"+Repository+"/releases/latest";
        const string Downloads="https://github.com/"+Repository+"/releases/download/";
        readonly string installed, archive;
        readonly bool fixture;
        string seenOffer;
        double nextCheck;
        Asset offer;
        Request active;

        sealed class Request
        {
            internal readonly CancellationTokenSource Stop=new();
            internal volatile float Progress, BytesPerSecond;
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
            internal long Remaining { get; set; }
            internal bool Verified { get; set; }
            internal float Resume { get; set; }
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
            State=Phase.Current;
            Check();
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
            if (name==null || !Path.IsPathRooted(Application.persistentDataPath)) return;
            installed=Application.version;
            archive=Path.Combine(Application.persistentDataPath,"Updates",name);
            NewsPending=SavedOptions.Read(NewsKey,0)==0;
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
            if (!fixture && offer==null && State is (Phase.Current or Phase.Failed) &&
                Time.realtimeSinceStartupAsDouble>=nextCheck) Check();
        }

        internal void Check()
        {
            if (State!=Phase.Disabled && active==null) _=Run(null);
        }

        internal void Download()
        {
            if (!SavedOptions.Check && State==Phase.Available) _=Run(offer);
        }

        internal void Cancel()
        {
            if (State!=Phase.Downloading) return;
            offer.Resume=Progress;
            Stop(Phase.Available);
        }

        internal void InstallFailed(string recovery)
        {
            if (recovery=="full" && offer?.Fallback!=null)
            {
                // The helper rejected these exact bytes, which can still be cached after restart.
                SavedOptions.Write(offer.RejectedKey,1);
                OfferFull();
            }
            else if (recovery=="check") Check();
        }

        void OfferFull()
        {
            offer=offer.Fallback;
            State=Phase.Available;
        }

        public void Dispose() => Stop(Phase.Disabled);

        void Stop(Phase next)
        {
            // Do not wait for a socket or a file to close on the game thread.
            active?.Stop.CancelAfter(0);
            active=null;
            State=next;
        }

        static bool Interrupted(Exception e) => e is HttpRequestException or OperationCanceledException or EndOfStreamException;

        async Task Run(Asset selected)
        {
            var request=active=new Request { Progress=selected?.Resume ?? 0 };
            using var stop=request.Stop;
            bool download=selected!=null;
            State=download ? Phase.Downloading : Phase.Checking;
            Error=null;
            offer=selected;
            try
            {
                var choices=await Task.Run(()=>Process(request,selected),stop.Token);
                if (active!=request) return;
                if (!download) offer=Choose(choices);
                State=offer==null ? Phase.Current : download || offer.Verified ? Phase.Ready : Phase.Available;
            }
            catch (Exception e)
            {
                if (active!=request) return;
                if (download && Interrupted(e))
                {
                    selected.Resume=request.Progress;
                    State=Phase.Available;
                    Error=request.Progress>0 ? "Connection interrupted. Resume when you're back online." :
                        "Could not connect. Try downloading again later.";
                    return;
                }
                if (e is InvalidDataException && selected?.Fallback!=null)
                {
                    OfferFull();
                    Error="Small update failed verification. Download the full game instead.";
                    return;
                }
                State=Phase.Failed;
                Error=e is InvalidDataException ? "Update could not be verified. Check again." :
                    e is UnauthorizedAccessException ? "Cannot write to the updates folder." :
                    download ? "Download failed. Check your connection and free space." :
                    "Could not check for updates. Try again later.";
            }
            finally
            {
                if (active==request)
                {
                    active=null;
                    if (!download) nextCheck=Time.realtimeSinceStartupAsDouble+(State==Phase.Failed ? 120 : 900);
                }
            }
        }

        async Task<Asset[]> Process(Request request,Asset selected)
        {
            using var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false }) {
                Timeout=TimeSpan.FromSeconds(15), MaxResponseContentBufferSize=1024*1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Siltline-Updater");
            if (selected!=null)
            {
                await Fetch(client,selected,request);
                return null;
            }
            var token=request.Stop.Token;
            using var response=await client.GetAsync(Latest,token);
            response.EnsureSuccessStatusCode();
            var release=JsonUtility.FromJson<Release>(await response.Content.ReadAsStringAsync());
            request.Verifying=File.Exists(archive);
            return Candidates(release,token);
        }

        Asset[] Candidates(Release release,CancellationToken token)
        {
            string name=Path.GetFileName(archive);
            var full=Select(release,installed,name);
            if (full==null) return Array.Empty<Asset>();
            string stem=Path.GetFileNameWithoutExtension(name);
            string target=full.Hash.Substring(0,16);
            bool cached=File.Exists(archive);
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
                long bytes=partial.Exists ? partial.Length : 0;
                if (bytes>asset.size) bytes=0;
                asset.Resume=(float)bytes/asset.size;
                asset.Remaining=asset.size-bytes;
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
        static async Task<IDisposable> TakeLock(string path,CancellationToken token)
        {
            // Allow a cancelled worker to close its stream before an immediate retry.
            for (int attempt=0;;attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR_OSX
                    return new MacLock(path);
#else
                    return File.Open(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
#endif
                }
                catch (IOException) when (attempt<20) { await Task.Delay(50,token); }
            }
        }

        async Task Fetch(HttpClient client,Asset asset,Request request)
        {
            var token=request.Stop.Token;
            Directory.CreateDirectory(Path.GetDirectoryName(archive));
            using var ownership=await TakeLock(archive+".lock",token);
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
                    request.Progress=(float)file.Length/asset.size;
                    request.Verifying=cached;
                    using var hash=SHA256.Create();
                    int count;
                    while ((count=file.Read(buffer,0,buffer.Length))>0)
                    {
                        token.ThrowIfCancellationRequested();
                        hash.TransformBlock(buffer,0,count,buffer,0);
                    }
                    request.Verifying=false;
                    // Keep the open file and its running digest across short outages.
                    while (file.Position<asset.size)
                    {
                        int delay=2<<retries;
                        try
                        {
                            long offset=file.Position;
                            using var response=await Get(client,asset,offset,token);
                            bool restart=offset>0 && response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable;
                            if (!restart && !response.IsSuccessStatusCode)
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
                            if (restart || BodyStart(response,asset.size,offset)==0 && offset>0)
                            {
                                file.SetLength(0);
                                hash.Initialize();
                                cached=false;
                                request.Progress=0;
                                if (restart) continue;
                            }
                            await Save(response.Content,file,hash,buffer,request,asset.size);
                        }
                        catch (Exception e) when (retries<3 && !token.IsCancellationRequested && Interrupted(e))
                        {
                            retries++;
                            request.BytesPerSecond=0;
                            Interlocked.Exchange(ref request.RetryUntil,Stopwatch.GetTimestamp()+delay*Stopwatch.Frequency);
                            await Task.Delay(delay*1000,token);
                        }
                    }
                    request.Verifying=true;
                    hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    if (Matches(hash.Hash,asset)) break;
                    file.SetLength(0);
                    if (!cached) throw new InvalidDataException();
                    // A bad prefix gets exactly one clean download.
                }
            }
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

        static async Task Save(HttpContent content,FileStream output,SHA256 hash,byte[] buffer,Request request,long size)
        {
            using var input=await content.ReadAsStreamAsync();
            using var idle=CancellationTokenSource.CreateLinkedTokenSource(request.Stop.Token);
            using var cancel=idle.Token.Register(input.Dispose);
            long start=output.Position,total=start,sample=start,mark=Stopwatch.GetTimestamp();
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
                if (read>size-total)
                {
                    output.SetLength(start);
                    throw new InvalidDataException();
                }
                output.Write(buffer,0,read);
                hash.TransformBlock(buffer,0,read,buffer,0);
                total+=read;
                request.Progress=(float)total/size;
                long now=Stopwatch.GetTimestamp();
                double elapsed=(now-mark)/(double)Stopwatch.Frequency;
                if (elapsed>=.5)
                {
                    float rate=(float)((total-sample)/elapsed);
                    float prior=request.BytesPerSecond;
                    request.BytesPerSecond=prior>0 ? (3*prior+rate)/4 : rate;
                    Interlocked.Exchange(ref request.SampleAt,now);
                    sample=total;
                    mark=now;
                }
            }
            if (total!=size) throw new EndOfStreamException();
        }

        static bool Verify(string path,Asset asset,CancellationToken token)
        {
            using var file=File.OpenRead(path);
            if (file.Length!=asset.size) return false;
            using var cancel=token.Register(file.Dispose);
            using var hash=SHA256.Create();
            return Matches(hash.ComputeHash(file),asset);
        }

        static bool Matches(byte[] digest,Asset asset) =>
            BitConverter.ToString(digest).Replace("-","").Equals(asset.Hash,StringComparison.OrdinalIgnoreCase);
    }
}
