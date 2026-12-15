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
        internal float Progress => State==Phase.Ready ? 1 : active?.Progress ?? 0;
        internal string ArchivePath => State==Phase.Ready ? archive : null;
        internal string Sha256 => State==Phase.Ready ? offer.Hash : null;

        const string Repository="izadoesdev/Siltline";
        const string Latest="https://api.github.com/repos/"+Repository+"/releases/latest";
        const string Downloads="https://github.com/"+Repository+"/releases/download/";
        readonly string installed, archive;
        readonly bool fixture;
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
            if (State==Phase.Downloading) Stop(Phase.Available);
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
            if (!fixture) RemoveInterruptedDownloads();
            var token=request.Stop.Token;
            using var response=await client.GetAsync(Latest,token);
            response.EnsureSuccessStatusCode();
            var release=JsonUtility.FromJson<Release>(await response.Content.ReadAsStringAsync());
            var asset=Select(release,installed,Path.GetFileName(archive));
            return (asset,asset!=null && File.Exists(archive) && Verify(archive,asset,token));
        }

        // A killed process can leave its private temporary file behind.
        // Ignore recent transfers because another copy may still be running.
        void RemoveInterruptedDownloads()
        {
            string folder=Path.GetDirectoryName(archive);
            if (!Directory.Exists(folder)) return;
            try
            {
                var cutoff=DateTime.UtcNow.AddDays(-1);
                foreach (string path in Directory.EnumerateFiles(folder,Path.GetFileName(archive)+".*.part"))
                    if (File.GetLastWriteTimeUtc(path)<cutoff) File.Delete(path);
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

            Asset found=null;
            foreach (var asset in release.assets)
            {
                if (asset?.name!=name) continue;
                if (found!=null || asset.state!="uploaded" || asset.size<=0 ||
                    asset.browser_download_url!=Downloads+tag+"/"+name ||
                    asset.digest?.Length!=71 || !asset.digest.StartsWith("sha256:",StringComparison.Ordinal))
                    throw new InvalidDataException();
                foreach (char c in asset.Hash)
                    if (!Uri.IsHexDigit(c)) throw new InvalidDataException();
                found=asset;
            }
            if (found==null) throw new InvalidDataException();
            found.Version=version;
            return found;
        }

        async Task Fetch(HttpClient client,Asset asset,Request request)
        {
            var token=request.Stop.Token;
            using var first=await client.GetAsync(asset.browser_download_url,HttpCompletionOption.ResponseHeadersRead,token);
            HttpResponseMessage response=first;
            if (first.StatusCode==HttpStatusCode.Found)
            {
                // GitHub signs a short-lived URL. Never follow a redirect from
                // the API, another origin, or a second hop from the asset host.
                var target=first.Headers.Location;
                if (target==null || !target.IsAbsoluteUri || target.Scheme!="https" || !target.IsDefaultPort ||
                    target.UserInfo!="" || target.Host!="release-assets.githubusercontent.com")
                    throw new InvalidDataException();
                response=await client.GetAsync(target,HttpCompletionOption.ResponseHeadersRead,token);
            }
            using (response)
            {
                if (response.StatusCode!=HttpStatusCode.OK) throw new HttpRequestException();
                await Save(response.Content,asset,request);
            }
        }

        async Task Save(HttpContent content,Asset asset,Request request)
        {
            if (content.Headers.ContentLength is long length && length!=asset.size) throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(archive));
            string partial=archive+"."+Guid.NewGuid().ToString("N")+".part";
            var token=request.Stop.Token;
            try
            {
                using (var output=new FileStream(partial,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using (var input=await content.ReadAsStreamAsync())
                using (var idle=CancellationTokenSource.CreateLinkedTokenSource(token))
                using (idle.Token.Register(input.Dispose))
                {
                    var buffer=new byte[64*1024];
                    long total=0;
                    while (true)
                    {
                        idle.CancelAfter(30000);
                        int read=await input.ReadAsync(buffer,0,buffer.Length,idle.Token);
                        if (read==0) break;
                        total+=read;
                        if (total>asset.size) throw new InvalidDataException();
                        output.Write(buffer,0,read);
                        request.Progress=(float)total/asset.size;
                    }
                }
                if (!Verify(partial,asset,token)) throw new InvalidDataException();
                token.ThrowIfCancellationRequested();
                File.Delete(archive);
                File.Move(partial,archive);
            }
            finally { File.Delete(partial); }
        }

        static bool Verify(string path,Asset asset,CancellationToken token)
        {
            using var file=File.OpenRead(path);
            if (file.Length!=asset.size) return false;
            using var cancel=token.Register(file.Dispose);
            using var hash=SHA256.Create();
            string hex=BitConverter.ToString(hash.ComputeHash(file)).Replace("-","");
            return hex.Equals(asset.Hash,StringComparison.OrdinalIgnoreCase);
        }
    }
}
