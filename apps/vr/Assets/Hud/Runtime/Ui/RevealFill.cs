using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// Holds how far a dial's filled ring and its core are filled, so that an entrance can sweep them
    /// in without knowing the value they stand for.
    /// </summary>
    public sealed class RevealFill : MonoBehaviour, IRevealable
    {
        Image ring, core;
        float amount, reveal = 1f;

        internal void Bind(Image ringImage, Image coreImage)
        {
            ring = ringImage;
            core = coreImage;
            Apply();
        }

        /// <summary>The fill amount at rest.</summary>
        internal float Amount
        {
            set
            {
                amount = value;
                Apply();
            }
        }

        public float Reveal
        {
            set
            {
                reveal = Mathf.Clamp01(value);
                Apply();
            }
        }

        void Apply()
        {
            if (ring != null) ring.fillAmount = amount * reveal;
            if (core != null) core.fillAmount = amount * reveal;
        }
    }
}
