namespace Hud.Core
{
    /// <summary>The link to a peer, "pc" or "phone", went up or down.</summary>
    public readonly struct LinkChanged : IHudEvent
    {
        public readonly string Peer;
        public readonly bool Up;

        public LinkChanged(string peer, bool up)
        {
            Peer = peer;
            Up = up;
        }

        public string Name => "link.changed";

        public void Describe(LogFields into)
        {
            into.Name("peer", Peer);
            into.Flag("up", Up);
        }
    }

    /// <summary>Items were synced with a peer.</summary>
    public readonly struct LinkSynced : IHudEvent
    {
        public readonly string Peer;
        public readonly int Count;

        public LinkSynced(string peer, int count)
        {
            Peer = peer;
            Count = count;
        }

        public string Name => "link.synced";

        public void Describe(LogFields into)
        {
            into.Name("peer", Peer);
            into.Num("count", Count);
        }
    }

    /// <summary>A peer was paired or unpaired.</summary>
    public readonly struct LinkPaired : IHudEvent
    {
        public readonly string Peer;
        public readonly bool Paired;

        public LinkPaired(string peer, bool paired)
        {
            Peer = peer;
            Paired = paired;
        }

        public string Name => "link.paired";

        public void Describe(LogFields into)
        {
            into.Name("peer", Peer);
            into.Flag("paired", Paired);
        }
    }

    /// <summary>A group of the phone's data became fresh or stale.</summary>
    public readonly struct PhoneFeedChanged : IHudEvent
    {
        public readonly string Group;
        public readonly bool Fresh;

        public PhoneFeedChanged(string group, bool fresh)
        {
            Group = group;
            Fresh = fresh;
        }

        public string Name => "phone.feed";

        public void Describe(LogFields into)
        {
            into.Name("group", Group);
            into.Flag("fresh", Fresh);
        }
    }
}
