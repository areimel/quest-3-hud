using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Hud
{
    /// <summary>
    /// Moves scan pictures over signed HTTP requests, one at a time (protocol 2.3). Requests finish
    /// through a completion callback, as in <see cref="DescriberService"/>. A header, a signature or a
    /// picture is never logged.
    /// </summary>
    public sealed class LinkPictures
    {
        const int TimeoutSeconds = 30;
        const int MaxErrorBytes = 4096;

        readonly CatalogService catalog;
        readonly PictureQueue queue;
        readonly Action<string> stored;
        UnityWebRequest inFlight;
        string root, deviceId;      // root is null without a link
        byte[] httpKey;
        int session;                // moves on with every link, so a late reply knows it is stale
        long clock;                 // the PC's time at the last tick

        /// <param name="stored">Told the id of a scan whose picture has just been saved.</param>
        public LinkPictures(CatalogService catalog, PictureQueue queue, Action<string> stored)
        {
            this.catalog = catalog;
            this.queue = queue;
            this.stored = stored;
            queue.IsKnown = id => catalog.Find(id) != null;
        }

        public void LinkUp(string address, int port, string asDevice, byte[] deviceSecret)
        {
            LinkDown();
            root = "http://" + address + ":" + port;
            deviceId = asDevice;
            httpKey = LinkProof.HttpKey(deviceSecret);
            queue.LinkUp();
        }

        public void LinkDown()
        {
            session++;
            root = null;
            httpKey = null;
            queue.LinkDown();
            UnityWebRequest request = inFlight;
            inFlight = null;
            if (request != null) request.Abort();
        }

        /// <param name="linkNow">The PC's clock, which signatures are made in.</param>
        public void Tick(long linkNow)
        {
            string id;
            bool upload;
            clock = linkNow;
            if (root == null || inFlight != null || !queue.TryNext(linkNow, out id, out upload)) return;
            if (upload) Upload(id, linkNow);
            else Download(id, linkNow);
        }

        void Upload(string id, long linkNow)
        {
            byte[] jpeg = catalog.ReadPicture(id);
            if (!ScanCatalogStore.IsPicture(jpeg)) return;      // no longer here: the PC asks again another time
            Send(UnityWebRequest.kHttpVerbPUT, id, jpeg, linkNow, (status, _) =>
            {
                if (status == 204 || status == 200) queue.Sent(id);
                else Report(id, "was not accepted", status);
            }, () => queue.RetryUpload(id, clock));
        }

        void Download(string id, long linkNow)
        {
            if (catalog.Find(id) == null || catalog.ReadPicture(id) != null)
            {
                queue.Forget(id);
                return;
            }
            Send(UnityWebRequest.kHttpVerbGET, id, null, linkNow, (status, jpeg) =>
            {
                switch (PictureQueue.Judge(status))
                {
                    case PictureAnswer.Gone:
                        queue.Forget(id);
                        Report(id, "is not on the PC", status);
                        break;
                    case PictureAnswer.TryAgain:
                        queue.Retry(id, clock);
                        Report(id, "was not sent", status);
                        break;
                    default:
                        Take(id, jpeg, status);
                        break;
                }
            }, () => queue.Retry(id, clock));
        }

        void Take(string id, byte[] jpeg, long status)
        {
            // Bytes that are not the promised picture, or no picture at all, would be no better next time.
            if (!queue.IsExpected(id, jpeg) || !ScanCatalogStore.IsPicture(jpeg))
            {
                queue.Forget(id);
                Report(id, "is not the one its scan names", status);
            }
            else if (catalog.SetPicture(id, jpeg))
            {
                queue.Forget(id);
                stored(id);
            }
            else
            {
                queue.Retry(id, clock); // a full disk, for example
                Report(id, "could not be stored", status);
            }
        }

        static void Report(string id, string what, long status)
        {
            Debug.LogWarning("[HUD] Link: the picture of scan " + id + " " + what + " (" + status + ")");
        }

        /// <summary>
        /// <paramref name="done"/> gets the status and body of an answer; <paramref name="failed"/> is called
        /// instead when none came.
        /// </summary>
        void Send(string method, string id, byte[] body, long linkNow, Action<long, byte[]> done, Action failed)
        {
            string path = "/v1/scans/" + id + "/picture";
            var request = new UnityWebRequest(root + path, method);
            if (body != null)
            {
                request.uploadHandler = new UploadHandlerRaw(body);
                request.SetRequestHeader("Content-Type", "image/jpeg");
            }
            SignedRequest signed = LinkProof.SignRequest(httpKey, method, path, deviceId, linkNow, body);
            request.SetRequestHeader(SignedRequest.DeviceHeader, signed.Device);
            request.SetRequestHeader(SignedRequest.TimeHeader, signed.Time);
            request.SetRequestHeader(SignedRequest.NonceHeader, signed.Nonce);
            request.SetRequestHeader(SignedRequest.SignatureHeader, signed.Signature);
            var reply = new CappedDownload(body == null ? LinkProtocol.MaxPictureBytes : MaxErrorBytes);
            request.downloadHandler = reply;
            request.timeout = TimeoutSeconds;
            request.redirectLimit = 0;

            int mine = session;
            inFlight = request;
            try
            {
                request.SendWebRequest().completed += _ =>
                {
                    long status;
                    byte[] received;
                    bool answered;
                    using (request)
                    {
                        status = request.responseCode;
                        answered = request.result == UnityWebRequest.Result.Success
                            || request.result == UnityWebRequest.Result.ProtocolError || reply.Overflowed;
                        received = reply.Bytes;
                    }
                    if (mine != session) return;        // the link it belonged to is gone
                    inFlight = null;
                    if (answered) done(status, received);
                    else
                    {
                        failed();                       // this one is tried again; the rest stay queued
                        Report(id, "did not get through", status);
                    }
                };
            }
            catch (InvalidOperationException e)     // for example plain HTTP in a build that forbids it
            {
                request.Dispose();
                inFlight = null;
                queue.LinkDown();       // every request would be refused the same way
                Debug.LogWarning("[HUD] Link: picture request refused: " + e.GetType().Name);
            }
        }
    }
}
