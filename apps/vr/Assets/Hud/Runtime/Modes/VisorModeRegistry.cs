namespace Hud
{
    /// <summary>The one list of visor modes, in the order they are cycled. The first is the default.</summary>
    public static class VisorModeRegistry
    {
        public static IVisorMode[] CreateAll()
        {
            return new IVisorMode[] { new StandardMode(), new ScanMode() };
        }
    }
}
