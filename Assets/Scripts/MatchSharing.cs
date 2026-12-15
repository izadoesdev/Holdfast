using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Siltline
{
    // The public client ID accepts events only. No credentials, cookies, persistent
    // identifiers, event log, or saved match history travel with a report.
    internal sealed class MatchSharing : IDisposable
    {
        const string Endpoint="https://basket.databuddy.cc/track?website_id=98b1eaa3-c87b-41f0-851f-7282db23d34b";

        [Serializable]
        sealed class Envelope
        {
            public string name="match_closed", @namespace="siltline", source="desktop";
            public bool anonymizeVisitorIds=true;
            public MatchReport properties;
        }

        [Serializable]
        sealed class Receipt
        {
            public string status="";
            public int count=0;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int FieldSharingAllowed();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void FieldShareMatch(string endpoint,string message);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void FieldStopSharing();
        internal static bool Allowed => FieldSharingAllowed()!=0;
#else
        internal static bool Allowed => true;
#endif

        CancellationTokenSource consent;

        internal void SetEnabled(bool share)
        {
            if (!share || SavedOptions.Check || Application.isEditor || !Allowed)
                Dispose();
            else consent ??= new CancellationTokenSource();
        }

        internal void Close(MatchReport report)
        {
            if (consent==null) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Allowed) FieldShareMatch(Endpoint,JsonUtility.ToJson(new Envelope { source="web", properties=report }));
#else
            _=Submit(report,consent.Token);
#endif
        }

#if !UNITY_WEBGL || UNITY_EDITOR
        async Task Submit(MatchReport report,CancellationToken token)
        {
            try
            {
                var message=JsonUtility.ToJson(new Envelope { properties=report });
                // Never wait for DNS or a TLS handshake on the game thread. A failed
                // receipt may already have been counted, so don't replay it.
                var response=await Task.Run(()=>Post(Endpoint,message,token),token);
                if (!token.IsCancellationRequested && !Accepted(response))
                    Debug.LogWarning("Databuddy did not accept the match summary.");
            }
            catch (Exception)
            {
                if (!token.IsCancellationRequested)
                    Debug.LogWarning("Couldn't send the match summary. Local diagnostics are unchanged.");
            }
        }

#if UNITY_EDITOR
        // The editor and automated players cannot opt in, even if a test cycles
        // through every setting. Only the named DatabuddyLive check sends a probe.
        internal static string Verify(bool live)
        {
            using var sharing=new MatchSharing();
            sharing.SetEnabled(true);
            if (sharing.consent!=null) throw new InvalidOperationException("Editor upload enabled");
            var probe=new Envelope { name="integration_check", properties=new MatchReport {
                build=Application.version, platform="editor", session="test", outcome="check" } };
            string json=JsonUtility.ToJson(probe);
            var copy=JsonUtility.FromJson<Envelope>(json);
            if (copy?.properties.session!="test" || !copy.anonymizeVisitorIds ||
                Accepted(null) || Accepted("{}") || Accepted("{\"status\":\"success\",\"count\":0}"))
                throw new InvalidOperationException("Incorrect match summary or receipt");
            if (!live) return "automated sessions offline, aggregate format verified";
            var response=Task.Run(()=>Post(Endpoint,json,CancellationToken.None)).GetAwaiter().GetResult();
            if (!Accepted(response)) throw new InvalidOperationException("No Databuddy receipt");
            return "received one integration_check event";
        }
#endif

        static bool Accepted(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            var receipt=JsonUtility.FromJson<Receipt>(json);
            return receipt?.status=="success" && receipt.count==1;
        }

        static async Task<string> Post(string address,string message,CancellationToken token)
        {
            using var client=new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false })
                { Timeout=TimeSpan.FromSeconds(10), MaxResponseContentBufferSize=8192 };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Siltline");
            using var body=new StringContent(message,Encoding.UTF8,"application/json");
            using var reply=await client.PostAsync(address,body,token).ConfigureAwait(false);
            return reply.IsSuccessStatusCode ? await reply.Content.ReadAsStringAsync().ConfigureAwait(false) : null;
        }

#endif

        public void Dispose()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (consent!=null) FieldStopSharing();
#endif
            consent?.Cancel();
            consent?.Dispose();
            consent=null;
        }
    }
}
