using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>What is pressed: labels made pressable, buttons and tick boxes.</summary>
    public sealed partial class Ui
    {
        const float ButtonPadding = 8f;
        /// <summary>Share of the live colour in the wash behind an emphasised button, at rest and under the ray.</summary>
        const float LiveWash = 0.24f, HoverLiveWash = 0.42f;
        /// <summary>How far the wash of a button under the ray shifts to the main hue, and its least opacity.</summary>
        const float HoverMix = 0.45f, HoverAlpha = 0.35f;
        const float TabWidth = 3f, TabOffset = 1.5f, SelectedTabInset = 4f, HoverTabInset = 9f;
        const float RestingOutline = 0.7f, PressedOutline = 0.45f;
        const float ControlFadeSeconds = 0.05f;

        /// <summary>
        /// The one place that makes something pressable. The button goes on <paramref name="target"/>'s
        /// own object, which then takes the ray over its whole rectangle and shows hover and press.
        /// Works on labels as well as images: give the label a height of at least a list row.
        /// </summary>
        public Button Pressable(Graphic target, Action onClick)
        {
            target.raycastTarget = true;
            var button = target.gameObject.AddComponent<Button>();
            button.targetGraphic = target;

            // Tints multiply, so they cannot brighten. Outlines rest dimmed and light up under the ray;
            // text must stay readable at rest, so it shifts to the theme's hue instead.
            bool text = target is TMP_Text;
            var colors = button.colors;
            colors.normalColor = text ? Color.white : new Color(1f, 1f, 1f, RestingOutline);
            colors.highlightedColor = text ? Primary : Color.white;
            colors.pressedColor = new Color(1f, 1f, 1f, PressedOutline);
            colors.selectedColor = colors.normalColor;
            colors.fadeDuration = ControlFadeSeconds;
            button.colors = colors;

            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        /// <summary>
        /// An outlined button. <paramref name="emphasised"/> draws it in the live colour, for the one
        /// action that is running, selected or awaiting confirmation.
        /// </summary>
        public Button Button(Transform parent, string label, Action onClick, bool emphasised = false, TextStyle style = TextStyle.Small)
        {
            var outline = AddImage(Node(parent, "Button " + label));
            var rt = outline.rectTransform;
            Shape(outline, smallOutline, emphasised ? LiveColor : Primary);
            var button = Pressable(outline, onClick);

            // Dark glass behind the label, or a wash of the live colour.
            Color wash = emphasised ? LiveColor : PatchColor;
            if (emphasised) wash.a = LiveWash;
            var fill = AddImage(Stretch(Node(rt, "Fill")));
            Shape(fill, smallFill, wash);
            fill.raycastTarget = false;

            // A solid tab down the left side marks the selected one by shape as well as by colour; on
            // the others a shorter one appears under the ray.
            var tab = Block(rt, emphasised ? LiveColor : Primary);
            var side = tab.rectTransform;
            side.anchorMin = Vector2.zero;
            side.anchorMax = new Vector2(0f, 1f);
            side.pivot = new Vector2(0f, 0.5f);
            float inset = emphasised ? SelectedTabInset : HoverTabInset;
            side.offsetMin = new Vector2(TabOffset, inset);
            side.offsetMax = new Vector2(TabOffset + TabWidth, -inset);
            outline.gameObject.AddComponent<HoverWash>().Bind(fill, tab, Hovered(wash, emphasised), emphasised);

            var text = Label(rt, label, style, TextAlignmentOptions.Center, emphasised ? LiveColor : Text);
            if (emphasised) SetFont(text, true, style);
            Stretch(text.rectTransform, ButtonPadding * 0.5f, 0f, ButtonPadding * 0.5f, 0f);

            float height = Mathf.Max(Theme.ControlHeight, FontSize(style) + ButtonPadding);
            Layout(rt, width: Mathf.Max(height, text.GetPreferredValues(label).x + 2f * ButtonPadding), height: height);
            return button;
        }

        Color Hovered(Color wash, bool emphasised)
        {
            var hover = emphasised ? wash : Color.Lerp(wash, Primary, HoverMix);
            hover.a = emphasised ? HoverLiveWash : Mathf.Max(wash.a, HoverAlpha);
            return hover;
        }

        /// <summary>
        /// A tick box. Returns the button; call <see cref="SetChecked"/> to change its mark. The box
        /// takes <paramref name="size"/> in the layout, but the ray can hit a full control's area
        /// around it, so rows of boxes should be a control's height apart.
        /// </summary>
        public Button Checkbox(Transform parent, bool on, Action onClick, float size = 14f)
        {
            // The box itself is the button, with the larger target as its child.
            var box = AddImage(Node(parent, "Checkbox"));
            var rt = box.rectTransform;
            Shape(box, smallOutline, Primary);
            var button = Pressable(box, onClick);

            float outset = -Mathf.Max(0f, (Theme.ControlHeight - size) * 0.5f);
            var hit = AddImage(Stretch(Node(rt, "Hit"), outset, outset, outset, outset));
            hit.color = Color.clear;
            float inset = Mathf.Max(Theme.StrokeWidth, 1f) * 2f;
            var mark = AddImage(Stretch(Node(rt, "Mark"), inset, inset, inset, inset));
            Shape(mark, smallFill, Primary);
            mark.raycastTarget = false;
            mark.enabled = on;

            Layout(rt, width: size, height: size);
            return button;
        }

        public static void SetChecked(Button checkbox, bool on)
        {
            var mark = checkbox.transform.Find("Mark");
            if (mark != null) mark.GetComponent<Image>().enabled = on;
        }
    }
}
