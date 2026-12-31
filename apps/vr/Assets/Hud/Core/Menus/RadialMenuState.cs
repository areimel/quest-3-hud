using System;

namespace Hud.Core
{
    /// <summary>What one update of a radial menu did.</summary>
    public struct RadialStep
    {
        public bool Opened, Closed, PointedChanged;

        /// <summary>The slot picked by letting go, else -1.</summary>
        public int Picked;
    }

    /// <summary>One stick's radial menu: tilting opens it, letting go picks the slot last pointed at.</summary>
    public sealed class RadialMenuState
    {
        public bool IsOpen { get; private set; }

        /// <summary>The slot pointed at, or -1 while shut.</summary>
        public int Pointed { get; private set; } = -1;

        /// <summary><paramref name="allowed"/> false shuts the menu without a pick and keeps it shut.</summary>
        public RadialStep Update(float x, float y, int count, bool allowed)
        {
            var step = new RadialStep { Picked = -1 };
            var tilt = Math.Sqrt((double)x * x + (double)y * y);

            if (!IsOpen)
            {
                if (allowed && count > 0 && tilt >= RadialMenuMath.OpenAt)
                {
                    IsOpen = true;
                    Pointed = RadialMenuMath.SlotAt(x, y, count, -1);
                    step.Opened = true;
                    step.PointedChanged = true;
                }
            }
            else if (!allowed || count <= 0)
            {
                Shut(ref step);
            }
            else if (tilt < RadialMenuMath.CloseAt)
            {
                // The list may have shrunk since the slot was pointed at.
                if (Pointed < count) step.Picked = Pointed;
                Shut(ref step);
            }
            else if (tilt >= RadialMenuMath.PointAt)
            {
                var pointed = RadialMenuMath.SlotAt(x, y, count, Pointed);
                step.PointedChanged = pointed != Pointed;
                Pointed = pointed;
            }

            return step;
        }

        private void Shut(ref RadialStep step)
        {
            IsOpen = false;
            Pointed = -1;
            step.Closed = true;
        }
    }
}
