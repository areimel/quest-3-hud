using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>The shipped themes, in display order.</summary>
    public sealed class ThemeStore
    {
        readonly Dictionary<string, ThemeTokens> themes = new Dictionary<string, ThemeTokens>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> order = new List<string>();

        public ThemeStore(IEnumerable<string> jsons)
        {
            foreach (string json in jsons)
            {
                ThemeTokens t;
                if (!HudJson.TryRead(json, out t) || string.IsNullOrEmpty(t.Id) || themes.ContainsKey(t.Id)) continue;
                t.Clamp();
                if (string.IsNullOrEmpty(t.Name)) t.Name = t.Id;
                themes[t.Id] = t;
                order.Add(t.Id);
            }
            if (order.Count == 0)
            {
                var fallback = new ThemeTokens { Id = "aegis", Name = "Aegis" };
                themes[fallback.Id] = fallback;
                order.Add(fallback.Id);
            }
        }

        public IReadOnlyList<string> Ids { get { return order; } }

        public ThemeTokens Get(string id)
        {
            ThemeTokens t;
            return id != null && themes.TryGetValue(id, out t) ? t : themes[order[0]];
        }

        public string Next(string id)
        {
            int i = 0;
            for (int n = 0; n < order.Count; n++)
                if (string.Equals(order[n], id, StringComparison.OrdinalIgnoreCase)) i = n;
            return order[(i + 1) % order.Count];
        }
    }
}
