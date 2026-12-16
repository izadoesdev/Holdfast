using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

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
        internal long SavedBytes => (offer?.Full?.size ?? Size)-Size;
        internal float Progress => State==Phase.Ready ? 1 : active?.Progress ?? offer?.Resume ?? 0;
        internal string ArchivePath => State==Phase.Ready ? archive : null;
        internal string Sha256 => State==Phase.Ready ? offer.Hash : null;

        const string Repository="izadoesdev/Siltline";
        const string Latest="https://api.github.com/repos/"+Repository+"/releases/latest";
        const string Downloads="https://github.com/"+Repository+"/releases/download/";
        readonly string installed, archive;
        readonly bool fixture;
        string rejected;
        Asset offer;
        Request active;

        sealed class Request
        {
            internal readonly CancellationTokenSource Stop=new();
            internal volatile float Progress;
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
            internal Asset Full { get; set; }
            internal float Resume { get; set; }
            internal string Hash => digest.Substring(7).ToLowerInvariant();
        }

        // Only cache a negative answer. A ZIP on disk always needs a fresh
        // digest from GitHub before the menu can offer to install it.
        string CacheKey => "UpdateChecked-"+installed;
        static int Minute => (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds()/60);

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
            int age=Minute-SavedOptions.Read(CacheKey,0);
            State=Phase.Current;
            if (age<0 || age>=15) Check();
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

        internal void InstallFailed()
        {
            if (offer?.Full!=null) OfferFull();
            else Check();
        }

        void OfferFull()
        {
            // Do not offer this same compact package again if the full download is interrupted.
            rejected=offer.Hash;
            offer=offer.Full;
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

        async Task Run(Asset selected)
        {
            var request=active=new Request();
            using var stop=request.Stop;
            bool download=selected!=null;
            State=download ? Phase.Downloading : Phase.Checking;
            Error=null;
            offer=selected;
            try
            {
                var (candidate,ready)=await Task.Run(()=>Process(request,selected),stop.Token);
                if (active!=request) return;
                offer=candidate;
                State=offer==null ? Phase.Current : ready ? Phase.Ready : Phase.Available;
                if (!download) SavedOptions.Write(CacheKey,offer==null ? Minute : 0);
            }
            catch (Exception e)
            {
                if (active!=request) return;
                if (e is InvalidDataException && selected?.Full!=null)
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
                if (active==request) active=null;
            }
        }

        async Task<(Asset,bool)> Process(Request request,Asset selected)
        {
            using var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false }) {
                Timeout=TimeSpan.FromSeconds(15), MaxResponseContentBufferSize=1024*1024
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Siltline-Updater");
            if (selected!=null)
            {
                await Fetch(client,selected,request);
                return (selected,true);
            }
            var token=request.Stop.Token;
            using var response=await client.GetAsync(Latest,token);
            response.EnsureSuccessStatusCode();
            var release=JsonUtility.FromJson<Release>(await response.Content.ReadAsStringAsync());
            return Choose(release,token);
        }

        (Asset,bool) Choose(Release release,CancellationToken token)
        {
            string name=Path.GetFileName(archive);
            var full=Select(release,installed,name);
            if (full==null) return (null,false);
            bool cached=File.Exists(archive);
            if (cached && Verify(archive,full,token)) return (full,true);
            if (fixture) return (full,false);
            string compact=Path.GetFileNameWithoutExtension(name)+"-from-"+installed+"-"+full.Hash.Substring(0,16)+".update";
            var asset=Find(release,compact);
            full.Resume=SavedProgress(full);
            if (asset!=null && asset.size<full.size && asset.Hash!=rejected && full.Resume==0)
            {
                asset.Full=full;
                asset.Version=full.Version;
                if (cached && Verify(archive,asset,token)) return (asset,true);
                asset.Resume=SavedProgress(asset);
                return (asset,false);
            }
            return (full,false);
        }

        float SavedProgress(Asset asset)
        {
            var partial=new FileInfo(PartialPath(asset));
            return partial.Exists && partial.Length<=asset.size ? (float)partial.Length/asset.size : 0;
        }

        string PartialPath(Asset asset) => archive+"."+asset.Hash+".part";

        // Only prune other transfers while holding the archive lock.
        void RemoveInterruptedDownloads(string keep)
        {
            string folder=Path.GetDirectoryName(archive);
            if (!Directory.Exists(folder)) return;
            try
            {
                var cutoff=DateTime.UtcNow.AddDays(-1);
                foreach (string path in Directory.EnumerateFiles(folder,Path.GetFileName(archive)+".*.part"))
                    if (!string.Equals(path,keep,StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTimeUtc(path)<cutoff)
                        File.Delete(path);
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
            RemoveInterruptedDownloads(partial);
            using (var file=File.Open(partial,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            {
                var buffer=new byte[128*1024];
                if (file.Length>asset.size) file.SetLength(0);
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    long offset=file.Length;
                    request.Progress=(float)offset/asset.size;
                    using var response=offset==asset.size ? null : await Get(client,asset,offset,token);
                    if (response!=null)
                    {
                        if (offset>0 && response.StatusCode==HttpStatusCode.RequestedRangeNotSatisfiable)
                        {
                            file.SetLength(0);
                            continue;
                        }
                        offset=BodyStart(response,asset.size,offset);
                        if (offset==0) file.SetLength(0);
                        request.Progress=(float)offset/asset.size;
                    }
                    using var hash=SHA256.Create();
                    int count;
                    while ((count=file.Read(buffer,0,buffer.Length))>0)
                    {
                        token.ThrowIfCancellationRequested();
                        hash.TransformBlock(buffer,0,count,buffer,0);
                    }
                    if (response!=null) await Save(response.Content,file,hash,buffer,request,asset.size);
                    hash.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    if (Matches(hash.Hash,asset)) break;
                    file.SetLength(0);
                    if (offset==0) throw new InvalidDataException();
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
                throw new HttpRequestException();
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
            long start=output.Position,total=start;
            while (true)
            {
                idle.CancelAfter(30000);
                int read=await input.ReadAsync(buffer,0,buffer.Length,idle.Token);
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
