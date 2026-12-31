namespace Hud.Core
{
    /// <summary>What a thumbstick's radial menu holds.</summary>
    public enum StickMenu { Off, Modes, Profiles }

    /// <summary>Which menu is on which stick, saved with the rest of <see cref="AppState"/>.</summary>
    public sealed class MenuSettings
    {
        public StickMenu Left { get; set; } = StickMenu.Modes;
        public StickMenu Right { get; set; } = StickMenu.Profiles;

        /// <summary>A number in the saved file can name no menu; it goes back to that side's default.</summary>
        public void Normalise()
        {
            Left = Known(Left, StickMenu.Modes);
            Right = Known(Right, StickMenu.Profiles);
        }

        static StickMenu Known(StickMenu menu, StickMenu fallback)
        {
            return menu >= StickMenu.Off && menu <= StickMenu.Profiles ? menu : fallback;
        }
    }
}
