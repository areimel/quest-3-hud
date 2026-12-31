using System;
using System.Collections.Generic;
using Hud.Core;

namespace Hud
{
    /// <summary>
    /// The settings panel's page for the visor's effects (the master switch and each one's strength),
    /// and for the controllers' haptics.
    /// </summary>
    public sealed class EffectsSettingsPage : ISettingsPage
    {
        static readonly string[] RowLabels = { "Effects", "Glow", "Display texture", "Glass", "Motes", "Haptics" };
        static readonly string[] CycledNames = { "Off", "Low", "Full" };

        readonly HudApp app;

        public EffectsSettingsPage(HudApp app)
        {
            this.app = app;
        }

        public string Title { get { return "Effects"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return CycledNames; } }
        public IEnumerable<string> SliderValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        /// <summary>Nothing here takes two presses.</summary>
        public void Disarm() { }

        public List<Action<SettingsRows>> Rows()
        {
            var state = app.State;
            return new List<Action<SettingsRows>>
            {
                rows => rows.Toggle("Effects", state.EffectsEnabled, () =>
                {
                    state.EffectsEnabled = !state.EffectsEnabled;
                    CommitState();
                }),
                rows => Level(rows, "Glow", state.Glow, level => state.Glow = level),
                rows => Level(rows, "Display texture", state.DisplayTexture, level => state.DisplayTexture = level),
                rows => Level(rows, "Glass", state.Glass, level => state.Glass = level),
                rows => Level(rows, "Motes", state.Motes, level => state.Motes = level),
                rows => rows.Toggle("Haptics", state.HapticsEnabled, () =>
                {
                    state.HapticsEnabled = !state.HapticsEnabled;
                    CommitState();
                })
            };
        }

        /// <summary>Off, Low, Full in turn. Kept but dimmed while effects are off altogether.</summary>
        void Level(SettingsRows rows, string label, EffectLevel level, Action<EffectLevel> set)
        {
            rows.Cycle(label, CycledNames[(int)level], () =>
            {
                set((EffectLevel)(((int)level + 1) % CycledNames.Length));
                CommitState();
            }, enabled: app.State.EffectsEnabled);
        }

        /// <summary>Saves shared content and rebuilds, which also refreshes the panel.</summary>
        void CommitState()
        {
            app.MarkStateDirty();
            app.Rebuild();
        }
    }
}
