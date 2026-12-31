using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// Strengthens a button's fill and shows its side tab while a pointer is over it. It works only on
    /// pointer events, so a button at rest costs nothing.
    /// </summary>
    public sealed class HoverWash : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        Image fill, tab;
        Color rest, hover;
        bool tabAtRest;

        /// <param name="keepTab">True for the selected button, whose tab always shows.</param>
        internal void Bind(Image fillImage, Image tabImage, Color hoverColor, bool keepTab)
        {
            fill = fillImage;
            tab = tabImage;
            rest = fillImage.color;
            hover = hoverColor;
            tabAtRest = keepTab;
            Show(false);
        }

        public void OnPointerEnter(PointerEventData eventData) { Show(true); }

        public void OnPointerExit(PointerEventData eventData) { Show(false); }

        /// <summary>A hidden button gets no exit event.</summary>
        void OnDisable() { Show(false); }

        void Show(bool over)
        {
            if (fill == null || tab == null) return;
            fill.color = over ? hover : rest;
            tab.enabled = over || tabAtRest;
        }
    }
}
