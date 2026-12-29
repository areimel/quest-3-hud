using System;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    public enum TextStyle { Small, Title, Body, Value, Hero }

    /// <summary>
    /// The only place HUD elements are created. Everything it makes takes its colours, font, shapes
    /// and sizes from the current theme, so widgets never hard-code a look.
    /// Canvas units are millimetres at one metre viewing distance.
    /// </summary>
    public sealed class Ui
    {
        public const float MetresPerUnit = 0.001f;
        public const float Padding = 10f;
        public const float Spacing = 5f;

        public readonly ThemeTokens Theme;
        public readonly Color Primary, Accent, Backplate, Alert, Text, Muted;

        readonly TMP_FontAsset font, fontBold;
        readonly Sprite fillSprite, outlineSprite, smallFill, smallOutline;

        public Ui(ThemeTokens theme, float brightness)
        {
            Theme = theme;
            brightness = Mathf.Clamp(brightness, 0.3f, 1f);
            Primary = ToColor(theme.Primary, Color.cyan, brightness);
            Accent = ToColor(theme.Accent, Color.white, brightness);
            Alert = ToColor(theme.Alert, Color.red, brightness);
            Text = ToColor(theme.Text, Color.white, brightness);
            Muted = ToColor(theme.Muted, Color.gray, brightness);
            Backplate = ToColor(theme.Backplate, Color.black, 1f);
            Backplate.a = theme.BackplateOpacity;

            font = FontLibrary.Get(theme.Font);
            fontBold = string.IsNullOrEmpty(theme.FontBold) ? font : FontLibrary.Get(theme.FontBold);

            fillSprite = ShapeSprites.Fill(theme.Corner, theme.CornerRadius);
            outlineSprite = ShapeSprites.Outline(theme.Corner, theme.CornerRadius, theme.StrokeWidth);
            float small = Mathf.Min(theme.CornerRadius, 4f);
            smallFill = ShapeSprites.Fill(theme.Corner, small);
            smallOutline = ShapeSprites.Outline(theme.Corner, small, Mathf.Max(1f, theme.StrokeWidth));
        }

        public static Color ToColor(string hex, Color fallback, float brightness = 1f)
        {
            float r, g, b, a;
            if (!HexColor.TryParse(hex, out r, out g, out b, out a)) return fallback;
            return new Color(r * brightness, g * brightness, b * brightness, a);
        }

        public float FontSize(TextStyle style)
        {
            float size;
            switch (style)
            {
                case TextStyle.Small: size = 11f; break;
                case TextStyle.Title: size = 11f; break;
                case TextStyle.Value: size = 24f; break;
                case TextStyle.Hero: size = 42f; break;
                default: size = 14f; break;
            }
            return size * Theme.FontScale;
        }

        // ---- Structure -------------------------------------------------------------------

        public static RectTransform Node(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Makes <paramref name="rt"/> fill its parent, inset by the given margins.</summary>
        public static RectTransform Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Removes everything under <paramref name="parent"/>.</summary>
        public static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(child);
            }
        }

        /// <summary>The themed backplate and outline. Returns the padded area to put content in.</summary>
        public RectTransform Panel(RectTransform parent, float padding = Padding)
        {
            var plate = Stretch(Node(parent, "Backplate"));
            var plateImage = AddImage(plate);
            Shape(plateImage, fillSprite, Backplate);

            if (Theme.StrokeWidth > 0f)
            {
                var outline = Stretch(Node(parent, "Outline"));
                var outlineImage = AddImage(outline);
                Shape(outlineImage, outlineSprite, Primary);
                outlineImage.raycastTarget = false;
            }
            return Stretch(Node(parent, "Content"), padding, padding, padding, padding);
        }

        /// <summary>A vertical stack. Fills its parent unless the parent is itself a row or column.</summary>
        public RectTransform Column(Transform parent, float spacing = Spacing, TextAnchor align = TextAnchor.UpperLeft)
        {
            var rt = Node(parent, "Column");
            var group = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            Configure(group, spacing, align);
            group.childForceExpandWidth = true;
            if (parent.GetComponent<LayoutGroup>() == null) Stretch(rt);
            return rt;
        }

        /// <summary>A horizontal run of elements.</summary>
        public RectTransform Row(Transform parent, float spacing = Spacing, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = Node(parent, "Row");
            var group = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            Configure(group, spacing, align);
            group.childForceExpandWidth = false;
            if (parent.GetComponent<LayoutGroup>() == null) Stretch(rt);
            return rt;
        }

        static void Configure(HorizontalOrVerticalLayoutGroup group, float spacing, TextAnchor align)
        {
            group.spacing = spacing;
            group.childAlignment = align;
            group.childControlWidth = true;
            group.childControlHeight = true;
            group.childForceExpandHeight = false;
        }

        /// <summary>Sizes an element inside a row or column. Pass -1 to leave a value alone.</summary>
        public static LayoutElement Layout(Component element, float width = -1f, float height = -1f, float flexWidth = -1f, float flexHeight = -1f)
        {
            var le = element.GetComponent<LayoutElement>();
            if (le == null) le = element.gameObject.AddComponent<LayoutElement>();
            if (width >= 0f) { le.minWidth = width; le.preferredWidth = width; }
            if (height >= 0f) { le.minHeight = height; le.preferredHeight = height; }
            if (flexWidth >= 0f) le.flexibleWidth = flexWidth;
            if (flexHeight >= 0f) le.flexibleHeight = flexHeight;
            return le;
        }

        /// <summary>An empty stretchy gap that pushes its neighbours apart in a row or column.</summary>
        public static RectTransform Spacer(Transform parent, float flex = 1f)
        {
            var rt = Node(parent, "Spacer");
            Layout(rt, flexWidth: flex, flexHeight: flex);
            return rt;
        }

        // ---- Elements --------------------------------------------------------------------

        public TMP_Text Label(Transform parent, string text, TextStyle style = TextStyle.Body,
            TextAlignmentOptions align = TextAlignmentOptions.Left, Color? color = null)
        {
            var rt = Node(parent, "Label");
            var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
            bool heavy = style == TextStyle.Title || style == TextStyle.Value || style == TextStyle.Hero;
            label.font = heavy ? fontBold : font;
            label.fontSize = FontSize(style);
            label.alignment = align;
            label.color = color ?? (style == TextStyle.Title ? Primary : (style == TextStyle.Small ? Muted : Text));
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            label.richText = false;
            if (style == TextStyle.Title)
            {
                label.characterSpacing = Theme.TitleSpacing;
                if (Theme.UppercaseTitles) label.fontStyle = FontStyles.UpperCase;
            }
            label.text = text ?? "";
            return label;
        }

        /// <summary>A plain themed rectangle, for dividers, ticks and markers.</summary>
        public Image Block(Transform parent, Color color, bool shaped = false)
        {
            var rt = Node(parent, "Block");
            var image = AddImage(rt);
            if (shaped) Shape(image, smallFill, color); else image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>A thin line across a column.</summary>
        public Image Divider(Transform parent)
        {
            Color c = Primary;
            c.a *= 0.5f;
            var image = Block(parent, c);
            Layout(image, height: Mathf.Max(1f, Theme.StrokeWidth), flexWidth: 1f);
            return image;
        }

        public HudBar Bar(Transform parent, float height = 8f, Color? color = null)
        {
            Color c = color ?? Primary;
            var root = Node(parent, "Bar");
            Layout(root, height: height, flexWidth: 1f);

            if (Theme.BarSegments > 0)
            {
                var group = root.gameObject.AddComponent<HorizontalLayoutGroup>();
                Configure(group, 2f, TextAnchor.MiddleLeft);
                group.childForceExpandWidth = true;
                group.childForceExpandHeight = true;
                var segments = new Image[Theme.BarSegments];
                for (int i = 0; i < segments.Length; i++) segments[i] = Block(root, c, true);
                return new HudBar(root, segments, null, null, c);
            }

            var track = Block(root, c, true);
            Stretch(track.rectTransform);
            var fill = Block(root, c, true);
            Stretch(fill.rectTransform);
            return new HudBar(root, null, track, fill, c);
        }

        /// <summary>A pressable button. <paramref name="emphasised"/> fills it with the primary colour.</summary>
        public Button Button(Transform parent, string label, Action onClick, bool emphasised = false, TextStyle style = TextStyle.Small)
        {
            var rt = Node(parent, "Button " + label);
            var background = AddImage(rt);
            Color resting = emphasised ? Primary : new Color(Primary.r, Primary.g, Primary.b, 0.16f);
            Shape(background, emphasised ? smallFill : smallOutline, emphasised ? Primary : Primary);
            if (!emphasised)
            {
                // Outline plus a faint fill so the whole area reads as pressable and catches the ray.
                var fill = AddImage(Stretch(Node(rt, "Fill")));
                Shape(fill, smallFill, resting);
            }

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 1f, 1f, 0.75f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.5f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            if (onClick != null) button.onClick.AddListener(() => onClick());

            var text = Label(rt, label, style, TextAlignmentOptions.Center, emphasised ? Backplate : Accent);
            if (emphasised)
            {
                text.color = new Color(Backplate.r, Backplate.g, Backplate.b, 1f);
                text.font = fontBold;
            }
            Stretch(text.rectTransform, 4f, 1f, 4f, 1f);

            float height = FontSize(style) + 10f;
            Layout(rt, width: Mathf.Max(height, text.GetPreferredValues(label).x + 14f), height: height);
            return button;
        }

        /// <summary>A tick box. Returns the button; call <see cref="SetChecked"/> to change its mark.</summary>
        public Button Checkbox(Transform parent, bool on, Action onClick, float size = 14f)
        {
            var rt = Node(parent, "Checkbox");
            var box = AddImage(rt);
            Shape(box, smallOutline, Primary);
            var hit = AddImage(Stretch(Node(rt, "Hit"), -4f, -4f, -4f, -4f));
            hit.color = Color.clear;                         // larger invisible target for the ray
            var mark = AddImage(Stretch(Node(rt, "Mark"), 3f, 3f, 3f, 3f));
            Shape(mark, smallFill, Primary);
            mark.raycastTarget = false;
            mark.enabled = on;

            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = box;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            if (onClick != null) button.onClick.AddListener(() => onClick());
            Layout(rt, width: size, height: size);
            return button;
        }

        public static void SetChecked(Button checkbox, bool on)
        {
            var mark = checkbox.transform.Find("Mark");
            if (mark != null) mark.GetComponent<Image>().enabled = on;
        }

        /// <summary>The only way the kit makes an Image, so that every one follows the visor's curve.</summary>
        static Image AddImage(RectTransform rt)
        {
            var image = rt.gameObject.AddComponent<Image>();
            image.material = VisorMaterials.Ui;
            rt.gameObject.AddComponent<VisorMeshEffect>();
            return image;
        }

        static void Shape(Image image, Sprite sprite, Color color)
        {
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = color;
        }
    }
}
