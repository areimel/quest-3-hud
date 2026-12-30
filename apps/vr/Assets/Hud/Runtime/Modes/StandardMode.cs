using Hud.Core;

namespace Hud
{
    /// <summary>The plain HUD: the widgets alone, so there is nothing to add.</summary>
    public sealed class StandardMode : IVisorMode
    {
        public string Id { get { return VisorModeIds.Standard; } }
        public string Name { get { return "Standard"; } }

        public void Enter(HudApp app) { }
        public void Exit() { }
        public void Tick(HudTime now) { }
        public void Redraw() { }
        public void SetSuspended(bool suspended) { }
    }
}
