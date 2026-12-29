using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>One widget placed in one slot, with its view options (for example which notes list).</summary>
    public sealed class WidgetPlacement
    {
        public string Widget { get; set; } = "";
        public Dictionary<string, string> Options { get; set; } = new Dictionary<string, string>();

        public string Option(string key, string fallback)
        {
            string v;
            return Options != null && Options.TryGetValue(key, out v) && !string.IsNullOrEmpty(v) ? v : fallback;
        }
    }

    /// <summary>
    /// A HUD arrangement: theme, follow behaviour and which widget sits in which slot.
    /// Holds arrangement only. Content (notes, timer, weather location) lives in <see cref="AppState"/>.
    /// </summary>
    public sealed class Profile
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string ThemeId { get; set; } = "aegis";
        public FollowSettings Follow { get; set; } = new FollowSettings();
        public Dictionary<SlotId, WidgetPlacement> Slots { get; set; } = new Dictionary<SlotId, WidgetPlacement>();

        public WidgetPlacement At(SlotId slot)
        {
            WidgetPlacement p;
            return Slots.TryGetValue(slot, out p) ? p : null;
        }

        /// <summary>Fixes anything a hand-edited or outdated file could get wrong.</summary>
        public void Normalise()
        {
            if (Follow == null) Follow = new FollowSettings();
            Follow.Clamp();
            if (Slots == null) Slots = new Dictionary<SlotId, WidgetPlacement>();
            var empty = new List<SlotId>();
            foreach (var kv in Slots)
            {
                if (kv.Value == null || string.IsNullOrEmpty(kv.Value.Widget)) empty.Add(kv.Key);
                else if (kv.Value.Options == null) kv.Value.Options = new Dictionary<string, string>();
            }
            foreach (var id in empty) Slots.Remove(id);
            if (string.IsNullOrEmpty(Name)) Name = Id;
            if (string.IsNullOrEmpty(ThemeId)) ThemeId = "aegis";
        }

        /// <summary>
        /// Moves the widget in <paramref name="from"/> to <paramref name="to"/>, swapping if occupied.
        /// <paramref name="fits"/> answers whether a widget id may sit in a slot; the move is refused
        /// if either widget would end up somewhere it cannot render.
        /// </summary>
        public bool Move(SlotId from, SlotId to, System.Func<string, SlotId, bool> fits)
        {
            if (from == to) return false;
            var moving = At(from);
            if (moving == null || !fits(moving.Widget, to)) return false;
            var displaced = At(to);
            if (displaced != null && !fits(displaced.Widget, from)) return false;
            Slots[to] = moving;
            if (displaced != null) Slots[from] = displaced; else Slots.Remove(from);
            return true;
        }

        public bool Place(SlotId slot, string widgetId, System.Func<string, SlotId, bool> fits)
        {
            if (string.IsNullOrEmpty(widgetId) || !fits(widgetId, slot)) return false;
            Slots[slot] = new WidgetPlacement { Widget = widgetId };
            return true;
        }

        public bool Clear(SlotId slot) { return Slots.Remove(slot); }
    }
}
