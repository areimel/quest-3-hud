namespace Hud.Core
{
    /// <summary>A thumbstick's radial menu opened.</summary>
    public readonly struct MenuOpened : IHudEvent
    {
        /// <summary>"left" or "right".</summary>
        public readonly string Hand;
        /// <summary>"modes" or "profiles".</summary>
        public readonly string Menu;

        public MenuOpened(string hand, string menu)
        {
            Hand = hand;
            Menu = menu;
        }

        public string Name => "menu.opened";

        public void Describe(LogFields into)
        {
            into.Name("hand", Hand);
            into.Name("menu", Menu);
        }
    }

    /// <summary>A slot was picked, and whether that switched anything.</summary>
    public readonly struct MenuPicked : IHudEvent
    {
        /// <summary>"left" or "right".</summary>
        public readonly string Hand;
        /// <summary>"modes" or "profiles".</summary>
        public readonly string Menu;
        /// <summary>A mode id or a profile id.</summary>
        public readonly string Id;
        public readonly bool Changed;

        public MenuPicked(string hand, string menu, string id, bool changed)
        {
            Hand = hand;
            Menu = menu;
            Id = id;
            Changed = changed;
        }

        public string Name => "menu.picked";

        public void Describe(LogFields into)
        {
            into.Name("hand", Hand);
            into.Name("menu", Menu);
            into.Id("id", Id);
            into.Flag("changed", Changed);
        }
    }
}
