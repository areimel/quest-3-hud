using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>What a skin is given to build with.</summary>
    public sealed class ResourceSkinContext
    {
        public Ui Ui;
        /// <summary>The widget's content area. A skin places everything in it by hand.</summary>
        public RectTransform Root;
        public SectionId Section;
        /// <summary>The section's form: corner, edge or strip.</summary>
        public SlotSize Size;
        public Vector2 ContentSize;
        /// <summary>The readings wanted, in order. Ids from <see cref="ResourceCatalog"/>.</summary>
        public IReadOnlyList<string> Ids;
    }

    /// <summary>
    /// One way of drawing the resource feed. A skin is one file plus one line in
    /// <see cref="ResourceSkins"/>. It holds element references only; the widget rebuilds it from
    /// scratch.
    /// </summary>
    public interface IResourceSkin
    {
        /// <summary>
        /// Creates the elements. Readings that do not fit are left out from the end; at least one
        /// always shows.
        /// </summary>
        void Build(ResourceSkinContext context);

        /// <summary>Writes a snapshot into the elements. Unchanged readings cost no relayout.</summary>
        void Show(ResourceSnapshot snapshot);
    }
}
