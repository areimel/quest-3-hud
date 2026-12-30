using System;
using Hud.Core;

namespace Hud
{
    /// <summary>How far the link service has got with a pairing attempt.</summary>
    public enum PairStage { Connecting, Paired, Failed }

    public struct PairStatus
    {
        public PairStage Stage;
        /// <summary>
        /// Worded for the wearer, or null for the usual words. While connecting, what is happening;
        /// once paired, the notice to show ("Paired with …"); once failed, the reason alone.
        /// </summary>
        public string Message;

        public PairStatus(PairStage stage, string message = null)
        {
            Stage = stage;
            Message = message;
        }
    }

    /// <summary>Everything pair mode depends on, gathered in one place so tests can pass fakes.</summary>
    public sealed class PairSources
    {
        public ICameraFeed Feed;
        /// <summary>RGBA32 bytes, width, height, bottom row first. Runs on a worker, one call at a time.</summary>
        public Func<byte[], int, int, bool, string> Decode;
        /// <summary>
        /// Starts pairing with a QR code's text; main thread. <see cref="Status"/> must already report
        /// this attempt when it returns, not the outcome of an earlier one.
        /// </summary>
        public Action<string> Pair;
        /// <summary>Asked every frame after <see cref="Pair"/>, until it stops saying Connecting.</summary>
        public Func<PairStatus> Status;
        /// <summary>
        /// The wearer left while an attempt was still connecting. May be null. Must do nothing if the
        /// attempt has since finished or the service is disposed.
        /// </summary>
        public Action Abort;

        /// <param name="decoderIdle">False while a frame is being decoded.</param>
        public static PairSources Create(Func<bool> decoderIdle, Action<string> pair, Func<PairStatus> status,
            Action abort = null)
        {
            var decoder = new QrDecoder();
            return new PairSources
            {
                // No DepthLocator, so only the camera permission is asked for.
                Feed = CameraFeeds.Create(decoderIdle),
                Decode = decoder.Read,
                Pair = pair,
                Status = status,
                Abort = abort
            };
        }
    }
}
