using System;
using System.Collections.Generic;

namespace Hud
{
    /// <summary>
    /// One page of the settings panel. Besides its rows, a page lists every text it can show, so
    /// that the panel is as wide on one page as on the next.
    /// </summary>
    public interface ISettingsPage
    {
        /// <summary>The name in the panel's title strip.</summary>
        string Title { get; }

        /// <summary>The row labels.</summary>
        IEnumerable<string> Labels { get; }

        /// <summary>Values a cycle button may have to show.</summary>
        IEnumerable<string> CycleValues { get; }

        /// <summary>The widest each slider's value can get.</summary>
        IEnumerable<string> SliderValues { get; }

        /// <summary>Names of buttons sharing a line of three.</summary>
        IEnumerable<string> ButtonNames { get; }

        /// <summary>The rows as they are now.</summary>
        List<Action<SettingsRows>> Rows();

        /// <summary>Cancels a half-made two-press action.</summary>
        void Disarm();
    }
}
