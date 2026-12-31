using System;
using System.Collections.Generic;
using Hud.Core;

namespace Hud
{
    /// <summary>What the link keeps on the headset. <see cref="HudStorage"/> in the app, memory in tests.</summary>
    public interface ILinkFiles
    {
        /// <summary>state.json was missing or unreadable when the app started.</summary>
        bool StateWasLost { get; }
        /// <summary>Null when there is no usable pairing.</summary>
        PairingRecord LoadPairing(PeerKind kind);
        bool SavePairing(PeerKind kind, PairingRecord record);
        bool DeletePairing(PeerKind kind);
        /// <summary><paramref name="index"/> is never null, and normalised.</summary>
        StoredIndex LoadIndex(out SyncIndex index);
        bool SaveIndex(SyncIndex index);
        /// <summary>Pictures still to be fetched; null for none.</summary>
        Dictionary<string, ScanPictureInfo> LoadLacking();
        bool SaveLacking(Dictionary<string, ScanPictureInfo> lacking);
    }

    /// <summary>Everything the link service depends on, gathered in one place so tests can pass fakes.</summary>
    public sealed class LinkParts
    {
        public ILinkFiles Files;
        /// <summary>True for the platform's socket, false for the plain TCP one.</summary>
        public Func<bool, ILinkTransport> CreateTransport;
        /// <summary>The network's gateway, or null: where a phone on its own hotspot is. May be null.</summary>
        public Func<string> Gateway;

        public static LinkParts Create()
        {
            return new LinkParts
            {
                Files = new StoredFiles(), CreateTransport = LinkTransports.Create, Gateway = NetworkGateway.Read
            };
        }

        sealed class StoredFiles : ILinkFiles
        {
            public bool StateWasLost { get { return HudStorage.StateWasLost; } }
            public PairingRecord LoadPairing(PeerKind kind) { return HudStorage.LoadPairing(kind); }
            public bool SavePairing(PeerKind kind, PairingRecord record) { return HudStorage.SavePairing(kind, record); }
            public bool DeletePairing(PeerKind kind) { return HudStorage.DeletePairing(kind); }
            public StoredIndex LoadIndex(out SyncIndex index) { return HudStorage.LoadSyncIndex(out index); }
            public bool SaveIndex(SyncIndex index) { return HudStorage.SaveSyncIndex(index); }
            public Dictionary<string, ScanPictureInfo> LoadLacking() { return HudStorage.LoadLackingPictures(); }
            public bool SaveLacking(Dictionary<string, ScanPictureInfo> lacking)
            {
                return HudStorage.SaveLackingPictures(lacking);
            }
        }
    }
}
