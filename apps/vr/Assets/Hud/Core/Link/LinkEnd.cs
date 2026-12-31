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

        static string Broken(PeerKind peer) { return "The link to the " + PeerKinds.NameOf(peer) + " was lost."; }

        /// <param name="error">The transport's error; null when this side gave up waiting.</param>
        public static LinkEnd Unreachable(string error, PeerKind peer = PeerKind.Pc)
        {
            // A phone is only there while it shares, and may have a new address.
            string message = "Could not reach the " + PeerKinds.NameOf(peer) + ".";
            if (peer == PeerKind.Phone) message += " Turn sharing on there, or pair again.";
            LinkEnd end = Make(LinkEndKind.Unreachable, message, error ?? "connect timed out");
            end.SocketAtFault = error != null && !error.StartsWith("SocketException", StringComparison.Ordinal)
                && error != "connect timed out" && error != "closed while connecting";
            return end;
        }

        public static LinkEnd WrongPc(PeerKind peer = PeerKind.Pc)
        {
            // "Another phone" would be wrong: whatever answered at a gateway need not be one.
            string other = peer == PeerKind.Pc ? "Another PC" : "Another device";
            return Make(LinkEndKind.WrongPc, other + " answered at that address.",
                "not the expected " + PeerKinds.NameOf(peer));
        }

        /// <summary>The code or address of the other kind of peer was given.</summary>
        public static LinkEnd WrongKind(PeerKind expected)
        {
            return Make(LinkEndKind.WrongPc, PeerKinds.WrongKind(expected), "not the expected kind");
        }

        /// <summary>This side closed the link for the given <see cref="LinkErrors"/> code.</summary>
        public static LinkEnd Failed(string code, PeerKind peer = PeerKind.Pc)
        {
            return Make(LinkEndKind.Lost, Broken(peer), code);
        }

        /// <summary>What an <c>error</c> message from the peer means in this mode.</summary>
        public static LinkEnd FromError(string code, string mode, PeerKind peer = PeerKind.Pc)
        {
            string name = PeerKinds.NameOf(peer);
            switch (code)
            {
                case LinkErrors.VersionUnsupported:
                    return Make(LinkEndKind.Refused, "Update the app on the " + name + " or the headset.", code);
                case LinkErrors.PairingClosed:
                    return Make(LinkEndKind.Refused, "Start pairing on the " + name + " first.", code);
                case LinkErrors.CodeLocked:
                    return Make(LinkEndKind.Refused, "Too many tries. Show a new code on the " + name + ".", code);
                case LinkErrors.BadProof:
                    return Make(LinkEndKind.Refused, mode == LinkModes.Resume ? "Pair again." : "That code did not work.", code);
                case LinkErrors.UnknownDevice:
                    return Make(LinkEndKind.Refused, "The " + name + " no longer knows this headset. Pair again.", code);
                case LinkErrors.BadMessage:
                case LinkErrors.Timeout:
                case LinkErrors.TooLarge:
                case LinkErrors.Internal:
                    return Make(LinkEndKind.Lost, Broken(peer), code);
                default:
                    return Make(LinkEndKind.Lost, Broken(peer), "unknown error code");
            }
        }

        /// <summary>The socket closed without an <c>error</c> message.</summary>
        public static LinkEnd FromClose(int closeCode, string error, PeerKind peer = PeerKind.Pc)
        {
            string name = PeerKinds.NameOf(peer);
            string detail = "closed with " + closeCode + (error != null ? " (" + error + ")" : "");
            switch (closeCode)
            {
                case LinkClose.Refused:
                    return Make(LinkEndKind.Refused, "The " + name + " refused the link. Pair again.", detail);
                case LinkClose.VersionUnsupported:
                    return Make(LinkEndKind.Refused, "Update the app on the " + name + " or the headset.", detail);
                case LinkClose.Replaced: return Make(LinkEndKind.Refused, "A newer link took over.", detail);
                case LinkClose.Unpaired:
                    return Make(LinkEndKind.Refused, "The " + name + " ended the pairing. Pair again.", detail);
                default: return Make(LinkEndKind.Lost, Broken(peer), detail);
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
