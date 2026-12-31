using UnityEngine;

namespace Hud
{
    /// <summary>
    /// A thin gauge created by <see cref="Ui.Bar"/> or <see cref="Ui.Gauge"/>: segmented or continuous
    /// per theme, filling from the left or the bottom. The unlit part is a hairline and the lit part is
    /// full thickness, so the level reads without relying on colour. <see cref="HudBarMesh"/> draws it.
    /// </summary>
    public sealed class HudBar
    {
        readonly HudBarMesh mesh;

        public RectTransform Root { get; }

        internal HudBar(RectTransform root, HudBarMesh mesh)
        {
            Root = root;
            this.mesh = mesh;
        }

        public void SetColor(Color c) { mesh.color = c; }

        /// <summary>Sets the filled fraction, 0 to 1.</summary>
        public void Set(float value01) { mesh.Value = value01; }
    }
}
