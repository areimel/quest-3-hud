namespace Hud
{
    public static class PhoneSources
    {
        /// <summary>
        /// The paired phone, over its link, on every platform. Off the headset nothing is paired, so
        /// there is no phone; tests pass a <see cref="SimulatedPhoneSource"/> to the service instead.
        /// </summary>
        public static IPhoneSource Create(HudApp app)
        {
            // Asked later: the link service is made after the source.
            return new LinkPhoneSource(() => app.Link != null ? app.Link.Phone : null);
        }
    }
}
