using System;
using System.Threading.Tasks;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// "Pair with PC" or "Pair with phone": reads the QR code on the other device's screen through the
    /// camera and hands it to the link service. Not in <see cref="VisorModeRegistry"/>; the settings
    /// enter it, and it goes back to the mode it was entered from.
    /// </summary>
    public sealed class PairMode : IVisorMode
    {
        readonly string previousId;
        readonly PeerKind peer;
        readonly Func<HudApp, Func<bool>, PairSources> createSources;

        HudApp app;
        PairSources sources;
        PairOverlay overlay;
        PairScanRules rules;
        Task<string> decode;        // at most one, kept until it ends even if its result is unwanted
        byte[] pixels;              // reused between decodes; the worker reads it while one runs
        Texture2D decodedFrame;     // the frame last handed to a decode
        int generation;             // moves on at every interruption
        int decodeGeneration;
        string attempted;           // the code being paired with; null when not connecting
        long messageSinceMs;
        bool suspended = true;

        /// <param name="previousId">The mode to return to.</param>
        /// <param name="createSources">Called on each <see cref="Enter"/> with a test for "no decode is
        /// running"; see <see cref="PairSources.Create"/>.</param>
        /// <param name="peer">What is being paired; a code of the other kind is refused.</param>
        public PairMode(string previousId, Func<HudApp, Func<bool>, PairSources> createSources,
            PeerKind peer = PeerKind.Pc)
        {
            this.peer = peer;
            this.previousId = previousId;
            this.createSources = createSources;
        }

        public string Id { get { return VisorModeIds.Pair; } }

        public string Name { get { return "Pair with " + PeerKinds.NameOf(peer); } }

        /// <summary>What the status line is saying.</summary>
        public PairState State { get; private set; }

        /// <summary>The words that came with <see cref="State"/>; null for the usual ones.</summary>
        public string Message { get; private set; }

        public void Enter(HudApp app)
        {
            this.app = app;
            generation++;
            suspended = true;
            attempted = null;
            decodedFrame = null;
            State = PairState.Starting;
            Message = null;
            rules = new PairScanRules(peer);
            overlay = new PairOverlay(app, Cancel, peer);
            sources = createSources(app, () => decode == null);
        }

        public void Exit()
        {
            generation++;
            if (overlay != null) overlay.Hide();
            if (sources != null)
            {
                if (attempted != null && sources.Abort != null) sources.Abort();
                if (sources.Feed != null)
                {
                    sources.Feed.Stop();
                    sources.Feed.Dispose();
                }
            }
            // A decode still running holds its own references; its result is never looked at.
            decode = null;
            pixels = null;
            decodedFrame = null;
            attempted = null;
            app = null;
            sources = null;
            overlay = null;
            rules = null;
            suspended = true;
        }

        public void SetSuspended(bool suspended)
        {
            this.suspended = suspended;
            ICameraFeed feed = sources != null ? sources.Feed : null;
            if (!suspended)
            {
                if (feed != null) feed.Start();
                return;
            }

            generation++;
            decodedFrame = null;
            if (feed != null) feed.Stop();
            if (overlay != null) overlay.Hide();
        }

        public void Redraw()
        {
            if (app == null || suspended) return;
            overlay.Draw();
            overlay.Show(State, Message);
        }

        public void Tick(HudTime now)
        {
            if (app == null || suspended) return;
            if (attempted != null)
            {
                FollowAttempt(now);
                return;
            }

            ICameraFeed feed = sources.Feed;
            if (feed == null)
            {
                Set(PairState.CameraUnavailable, null);
                return;
            }
            feed.Tick(now);
            // A feed fetches only while no decode is set, so the next one waits until the feed has had
            // a tick like that. Starting it here would read the same image for ever.
            if (TakeResult(now)) return;

            if (feed.Problem != null)
            {
                Set(PairState.CameraUnavailable, feed.Problem);
                return;
            }

            // A failure stays up until another code is read, and the other message for a few seconds.
            bool held = State == PairState.Failed || (State == PairState.NotHudCode
                && PairScanRules.Within(messageSinceMs, now.UtcMs, PairScanRules.MessageMs));
            if (!held) Set(feed.IsReady ? PairState.Looking : PairState.Starting, null);
            if (feed.IsReady) StartDecode(feed, now);
        }

        /// <summary>Reads the frame on a worker. Only the copy is made on the main thread.</summary>
        void StartDecode(ICameraFeed feed, HudTime now)
        {
            if (decode != null || !rules.MayDecode(now.UtcMs)) return;
            var frame = feed.Frame as Texture2D;
            if (frame == null || ReferenceEquals(frame, decodedFrame)) return;
            decodedFrame = frame;

            var data = frame.GetRawTextureData<byte>();
            if (pixels == null || pixels.Length != data.Length) pixels = new byte[data.Length];
            data.CopyTo(pixels);

            byte[] buffer = pixels;
            int width = frame.width, height = frame.height;
            var read = sources.Decode;
            rules.DecodeStarted(now.UtcMs);
            decodeGeneration = generation;
            // Upright in a texture means the first row of the bytes is the bottom one.
            decode = Task.Run(() => read(buffer, width, height, true));
        }

        /// <summary>True if a decode has ended, whatever came of it.</summary>
        bool TakeResult(HudTime now)
        {
            if (decode == null || !decode.IsCompleted) return false;
            Task<string> finished = decode;
            decode = null;
            if (finished.IsFaulted)
            {
                Debug.LogWarning("[HUD] A QR decode failed: " + finished.Exception.GetBaseException().GetType().Name);
                return true;
            }
            if (decodeGeneration != generation) return true;

            string text = finished.Result;
            switch (rules.Classify(text, now.UtcMs))
            {
                case PairCodeKind.Pair:
                    attempted = text;
                    Set(PairState.Connecting, null);
                    sources.Pair(text);
                    break;

                case PairCodeKind.NotHudCode:
                    messageSinceMs = now.UtcMs;
                    Set(PairState.NotHudCode, null);
                    break;

                case PairCodeKind.OtherVersion:
                    messageSinceMs = now.UtcMs;
                    Set(PairState.NotHudCode, "That code needs a newer HUD or " + PeerKinds.NameOf(peer) + " app");
                    break;

                case PairCodeKind.WrongPeer:
                    messageSinceMs = now.UtcMs;
                    Set(PairState.NotHudCode, PeerKinds.WrongKind(peer));
                    break;
            }
            return true;
        }

        void FollowAttempt(HudTime now)
        {
            PairStatus status = sources.Status();
            switch (status.Stage)
            {
                case PairStage.Connecting:
                    Set(PairState.Connecting, status.Message);
                    break;

                case PairStage.Failed:
                    rules.Reject(attempted, now.UtcMs);
                    attempted = null;
                    Set(PairState.Failed, status.Message);
                    break;

                case PairStage.Paired:
                    attempted = null;
                    // Exit runs inside Leave, so nothing may follow.
                    Leave(string.IsNullOrEmpty(status.Message)
                        ? "Paired with your " + PeerKinds.NameOf(peer) : status.Message);
                    break;
            }
        }

        void Cancel()
        {
            if (app != null) Leave(null);
        }

        void Leave(string notice)
        {
            HudApp owner = app;
            owner.Modes.Set(previousId);
            // After Set, whose own notice would otherwise replace this one.
            if (notice != null) owner.Alerts.Notify(notice);
        }

        void Set(PairState state, string message)
        {
            if (state == State && message == Message) return;
            State = state;
            Message = message;
            overlay.Show(state, message);
        }
    }
}
