using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>What a slot of a radial menu stands for.</summary>
    public enum MenuSlotKind { Mode, Profile, ComingSoon }

    /// <summary>One wedge of a radial menu.</summary>
    public sealed class MenuSlot
    {
        public MenuSlotKind Kind;
        public string Id, Label;
        /// <summary>A disabled slot is shown greyed and picking it does nothing.</summary>
        public bool Enabled, Current;
    }

    /// <summary>Builds the slots of each radial menu, slot 0 first.</summary>
    public static class MenuSlots
    {
        public const int MaxSlots = 8;

        /// <summary>The fixed mode slots, with the label each has until its mode is registered.</summary>
        private static readonly (string Id, string Label, MenuSlotKind Kind)[] FixedModes =
        {
            (VisorModeIds.Standard, "Standard", MenuSlotKind.Mode),
            (VisorModeIds.Scan, "Scan", MenuSlotKind.Mode),
            (VisorModeIds.Highlight, "Tracking", MenuSlotKind.Mode),
            (VisorModeIds.Thermal, "Thermal", MenuSlotKind.ComingSoon),
            (VisorModeIds.NightVision, "Night vision", MenuSlotKind.ComingSoon),
        };

        /// <summary>
        /// The five fixed mode slots, then any other registered mode, cut at <see cref="MaxSlots"/>.
        /// The two lists are parallel.
        /// </summary>
        public static List<MenuSlot> Modes(IReadOnlyList<string> registeredIds, IReadOnlyList<string> registeredNames,
            string currentId)
        {
            var slots = new List<MenuSlot>(MaxSlots);
            foreach (var mode in FixedModes)
            {
                var at = IndexOf(registeredIds, mode.Id);
                // Highlight mode is shown as "Tracking" whatever it calls itself.
                var label = at < 0 || mode.Id == VisorModeIds.Highlight
                    ? mode.Label
                    : NameAt(registeredNames, at, mode.Label);
                slots.Add(new MenuSlot
                {
                    Kind = mode.Kind,
                    Id = mode.Id,
                    Label = label,
                    Enabled = mode.Kind == MenuSlotKind.Mode && at >= 0,
                    Current = mode.Id == currentId
                });
            }

            for (var i = 0; i < registeredIds.Count && slots.Count < MaxSlots; i++)
            {
                var id = registeredIds[i];
                if (Holds(slots, id)) continue;

                slots.Add(new MenuSlot
                {
                    Kind = MenuSlotKind.Mode,
                    Id = id,
                    Label = NameAt(registeredNames, i, id),
                    Enabled = true,
                    Current = id == currentId
                });
            }

            return slots;
        }

        /// <summary>One slot for each profile in order, cut at <see cref="MaxSlots"/>. The two lists are parallel.</summary>
        public static List<MenuSlot> Profiles(IReadOnlyList<string> ids, IReadOnlyList<string> names, string currentId)
        {
            var slots = new List<MenuSlot>(MaxSlots);
            for (var i = 0; i < ids.Count && i < MaxSlots; i++)
            {
                slots.Add(new MenuSlot
                {
                    Kind = MenuSlotKind.Profile,
                    Id = ids[i],
                    Label = NameAt(names, i, ids[i]),
                    Enabled = true,
                    Current = ids[i] == currentId
                });
            }

            return slots;
        }

        static string NameAt(IReadOnlyList<string> names, int i, string fallback)
        {
            return i < names.Count && !string.IsNullOrEmpty(names[i]) ? names[i] : fallback;
        }

        static int IndexOf(IReadOnlyList<string> ids, string id)
        {
            for (var i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id) return i;
            }

            return -1;
        }

        static bool Holds(List<MenuSlot> slots, string id)
        {
            foreach (var slot in slots)
            {
                if (slot.Id == id) return true;
            }

            return false;
        }
    }
}
