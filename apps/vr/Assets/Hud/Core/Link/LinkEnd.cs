using System;

namespace Hud.Core
{
    public enum LinkEndKind
    {
        /// <summary>No connection was made: the PC is off, elsewhere, or not listening.</summary>
        Unreachable,
        /// <summary>Something answered that is not the paired PC, or could not prove that it is.</summary>
        WrongPc,
        /// <summary>The link broke or a step failed. Trying again may help.</summary>
        Lost,
        /// <summary>The PC said no. Trying again does not help until the wearer does something.</summary>
        Refused
    }

    /// <summary>Why a connection, or an attempt at one, is over (protocol 4.5).</summary>
    public sealed class LinkEnd
    {
        const string Offline = "Could not reach the PC.";
        const string Broken = "The link to the PC was lost.";

        public LinkEndKind Kind { get; private set; }

        /// <summary>A sentence for the wearer.</summary>
        public string Message { get; private set; }

        /// <summary>For the log: a code or the name of a socket error, never anything the peer worded.</summary>
        public string Detail { get; private set; }

        /// <summary>
        /// True when the socket class itself seems to be at fault rather than the network, so that the
        /// other <see cref="ILinkTransport"/> is worth trying at once.
        /// </summary>
        public bool SocketAtFault { get; private set; }

        static LinkEnd Make(LinkEndKind kind, string message, string detail)
        {
            return new LinkEnd { Kind = kind, Message = message, Detail = detail };
        }

        /// <param name="error">The transport's error; null when this side gave up waiting.</param>
        public static LinkEnd Unreachable(string error)
        {
            LinkEnd end = Make(LinkEndKind.Unreachable, Offline, error ?? "connect timed out");
            end.SocketAtFault = error != null && !error.StartsWith("SocketException", StringComparison.Ordinal)
                && error != "connect timed out" && error != "closed while connecting";
            return end;
        }

        public static LinkEnd WrongPc()
        {
            return Make(LinkEndKind.WrongPc, "Another PC answered at that address.", "not the expected PC");
        }

        /// <summary>This side closed the link for the given <see cref="LinkErrors"/> code.</summary>
        public static LinkEnd Failed(string code) { return Make(LinkEndKind.Lost, Broken, code); }

        /// <summary>What an <c>error</c> message from the PC means in this mode.</summary>
        public static LinkEnd FromError(string code, string mode)
        {
            switch (code)
            {
                case LinkErrors.VersionUnsupported:
                    return Make(LinkEndKind.Refused, "Update the app on the PC or the headset.", code);
                case LinkErrors.PairingClosed:
                    return Make(LinkEndKind.Refused, "Start pairing on the PC first.", code);
                case LinkErrors.CodeLocked:
                    return Make(LinkEndKind.Refused, "Too many tries. Show a new code on the PC.", code);
                case LinkErrors.BadProof:
                    return Make(LinkEndKind.Refused, mode == LinkModes.Resume ? "Pair again." : "That code did not work.", code);
                case LinkErrors.UnknownDevice:
                    return Make(LinkEndKind.Refused, "The PC no longer knows this headset. Pair again.", code);
                case LinkErrors.BadMessage:
                case LinkErrors.Timeout:
                case LinkErrors.TooLarge:
                case LinkErrors.Internal:
                    return Make(LinkEndKind.Lost, Broken, code);
                default:
                    return Make(LinkEndKind.Lost, Broken, "unknown error code");
            }
        }

        /// <summary>The socket closed without an <c>error</c> message.</summary>
        public static LinkEnd FromClose(int closeCode, string error)
        {
            string detail = "closed with " + closeCode + (error != null ? " (" + error + ")" : "");
            switch (closeCode)
            {
                case LinkClose.Refused: return Make(LinkEndKind.Refused, "The PC refused the link. Pair again.", detail);
                case LinkClose.VersionUnsupported:
                    return Make(LinkEndKind.Refused, "Update the app on the PC or the headset.", detail);
                case LinkClose.Replaced: return Make(LinkEndKind.Refused, "A newer link took over.", detail);
                case LinkClose.Unpaired: return Make(LinkEndKind.Refused, "The PC ended the pairing. Pair again.", detail);
                default: return Make(LinkEndKind.Lost, Broken, detail);
            }
        }

        /// <summary>The close code that goes with an <c>error</c> code.</summary>
        public static int CloseCodeOf(string code)
        {
            switch (code)
            {
                case LinkErrors.BadMessage: return LinkClose.BadMessage;
                case LinkErrors.Timeout: return LinkClose.Timeout;
                case LinkErrors.TooLarge: return LinkClose.TooLarge;
                default: return LinkClose.Internal;
            }
        }
    }
}
