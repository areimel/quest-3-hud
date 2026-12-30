using System;

namespace Hud
{
    /// <summary>The single list of resource monitor skins.</summary>
    public static class ResourceSkins
    {
        sealed class Entry
        {
            public readonly string Name;
            public readonly Func<IResourceSkin> Create;

            public Entry(string name, Func<IResourceSkin> create)
            {
                Name = name;
                Create = create;
            }
        }

        public const string DefaultName = "Bars";

        static readonly Entry[] All =
        {
            new Entry(DefaultName, () => new BarsSkin()),
            new Entry("Dials", () => new DialsSkin()),
            new Entry("Trace", () => new TraceSkin()),
        };

        /// <summary>The names, as profiles store them. Declared after the list it reads.</summary>
        public static readonly string[] Names = Array.ConvertAll(All, skin => skin.Name);

        /// <summary>A new skin of this name, ignoring case; the default one for an unknown name.</summary>
        public static IResourceSkin Create(string name)
        {
            foreach (var skin in All)
                if (string.Equals(skin.Name, name, StringComparison.OrdinalIgnoreCase)) return skin.Create();
            return All[0].Create();
        }
    }
}
