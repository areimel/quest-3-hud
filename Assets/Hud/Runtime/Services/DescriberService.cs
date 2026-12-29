using System;
using System.Text;
using Hud.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Hud
{
    /// <summary>
    /// Asks the wearer's own server to describe a scan, tests the connection to it and holds its API
    /// key. Only the newest request of each kind may write its result. Requests finish through a
    /// completion callback rather than a coroutine on the app, as in <see cref="WeatherService"/>.
    /// The key, the picture and the request body are never logged.
    /// </summary>
    public sealed class DescriberService : IHudService, IDisposable
    {
        const int DescribeTimeoutSeconds = 90;
        const int TestTimeoutSeconds = 10;

        readonly HudApp app;
        readonly ScanSecrets secrets;
        UnityWebRequest describing, testing;    // the requests in flight
        int describeId, testId;                 // only the newest of each may write its result

        public DescriberService(HudApp app)
        {
            this.app = app;
            secrets = HudStorage.LoadSecrets();
        }

        public bool HasApiKey { get { return !string.IsNullOrEmpty(secrets.ApiKey); } }
        public string MaskedApiKey { get { return ApiKeyText.Mask(secrets.ApiKey); } }
        public bool IsTesting { get; private set; }
        /// <summary>How the last connection test went, or null if there is nothing to show.</summary>
        public string TestMessage { get; private set; }

        public void Tick(HudTime now) { }

        /// <summary>Stores the key and saves it at once; false if it could not be saved.</summary>
        public bool SetApiKey(string typed)
        {
            secrets.ApiKey = ApiKeyText.Clean(typed);
            ClearTest();
            return HudStorage.SaveSecrets(secrets);
        }

        /// <summary>
        /// Describes the scan, abandoning any description still in flight. The picture is encoded before
        /// this returns. <paramref name="changed"/> is called once, when an accepted request ends.
        /// </summary>
        public void Describe(ScanResult result, Texture2D picture, Action changed)
        {
            if (result == null) return;
            Abandon(ref describeId, ref describing);

            var settings = app.State.Scan;
            if (!settings.IsConfigured)
            {
                result.Status = DescribeStatus.None;
                return;
            }
            var jpeg = ScanPicture.Encode(picture);
            if (jpeg == null)
            {
                result.Status = DescribeStatus.Failed;
                result.Error = "The picture could not be read.";
                return;
            }

            result.Status = DescribeStatus.Pending;
            result.Error = "";
            int id = describeId;
            describing = Post(DescriberApi.Endpoint(settings.ServerUrl),
                DescriberApi.BuildRequest(settings.Model, Convert.ToBase64String(jpeg), result.Label));
            Send(describing, DescribeTimeoutSeconds, (status, body, failure) =>
            {
                if (id != describeId) return;
                describing = null;
                Apply(result, status, body, failure);
                app.Services.Get<CatalogService>().DescriptionArrived(result);
                changed?.Invoke();
            });
        }

        /// <summary>
        /// Asks the server for its models, whether or not it is switched on.
        /// <paramref name="changed"/> is called when testing starts and when it ends.
        /// </summary>
        public void TestConnection(Action changed)
        {
            ClearTest();
            var url = DescriberApi.ModelsUrl(app.State.Scan.ServerUrl);
            if (url == null)
            {
                TestMessage = "Enter the server's address first.";
                changed?.Invoke();
                return;
            }

            var model = app.State.Scan.Model;
            int id = testId;
            IsTesting = true;
            changed?.Invoke();
            if (id != testId) return;   // cleared or restarted by the callback

            testing = UnityWebRequest.Get(url);
            Send(testing, TestTimeoutSeconds, (status, body, failure) =>
            {
                if (id != testId) return;
                testing = null;
                IsTesting = false;
                string message = failure;
                if (message == null) DescriberReply.ReadModels(status, body, model, out message);
                TestMessage = message;
                changed?.Invoke();
            });
        }

        /// <summary>Forgets the last test's outcome and abandons one still running.</summary>
        public void ClearTest()
        {
            Abandon(ref testId, ref testing);
            IsTesting = false;
            TestMessage = null;
        }

        public void Dispose()
        {
            Abandon(ref describeId, ref describing);
            ClearTest();
        }

        /// <summary>A failure leaves any description the result already has.</summary>
        static void Apply(ScanResult result, long status, string body, string failure)
        {
            ScanDescription description = null;
            string error = failure;
            if (failure == null && DescriberReply.Read(status, body, out description, out error))
            {
                result.Description = description;
                result.Status = DescribeStatus.Done;
                result.Error = "";
                return;
            }
            result.Status = DescribeStatus.Failed;
            result.Error = error;
        }

        /// <summary>The id moves on first, so the aborted request's callback knows it is stale.</summary>
        static void Abandon(ref int id, ref UnityWebRequest inFlight)
        {
            id++;
            var request = inFlight;
            inFlight = null;
            if (request != null) request.Abort();
        }

        static UnityWebRequest Post(string url, string json)
        {
            var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            return request;
        }

        /// <summary>
        /// <paramref name="done"/> receives the status and body, or a sentence saying why there was no
        /// answer. It can be called before this returns.
        /// </summary>
        void Send(UnityWebRequest request, int timeoutSeconds, Action<long, string, string> done)
        {
            if (HasApiKey) request.SetRequestHeader("Authorization", "Bearer " + secrets.ApiKey);
            request.timeout = timeoutSeconds;
            request.redirectLimit = 0;      // the picture and the key go to the typed server only
            float started = Time.realtimeSinceStartup;
            try
            {
                request.SendWebRequest().completed += _ =>
                {
                    long status;
                    string body = null, failure = null;
                    using (request)
                    {
                        status = request.responseCode;
                        bool answered = request.result == UnityWebRequest.Result.Success
                            || request.result == UnityWebRequest.Result.ProtocolError;
                        if (answered) body = request.downloadHandler.text;
                        else failure = Time.realtimeSinceStartup - started >= timeoutSeconds - 0.5f
                            ? "The server took too long." : "Could not reach the server.";
                    }
                    if (app == null) return;    // destroyed while the request was in flight
                    done(status, body, failure);
                };
            }
            catch (InvalidOperationException e)     // for example plain HTTP in a build that forbids it
            {
                request.Dispose();
                Debug.LogWarning("[HUD] Request refused: " + e.Message);
                done(0, null, "The app could not use that address.");
            }
        }
    }
}
