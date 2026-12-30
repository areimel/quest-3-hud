namespace Hud
{
    /// <summary>The headset's own readings, or off it made-up ones.</summary>
    public static class ResourceSources
    {
        public static IResourceSource Create()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new QuestResourceSource();
#else
            return new SimulatedResourceSource();
#endif
        }
    }
}
