using Hud.Core;

namespace Hud
{
    /// <summary>
    /// One way of using the visor, on top of the widgets. <see cref="VisorModeHost"/> makes every call,
    /// and only one mode is entered at a time.
    /// </summary>
    public interface IVisorMode
    {
        string Id { get; }
        string Name { get; }

        /// <summary>Sets up. The mode starts suspended, so this must not start the camera or draw.</summary>
        void Enter(HudApp app);

        /// <summary>Must leave nothing behind.</summary>
        void Exit();

        /// <summary>Runs every frame, never while suspended.</summary>
        void Tick(HudTime now);

        /// <summary>Draws again after a rebuild and after resuming; never called while suspended.</summary>
        void Redraw();

        /// <summary>True hides everything and stops the camera.</summary>
        void SetSuspended(bool suspended);
    }
}
