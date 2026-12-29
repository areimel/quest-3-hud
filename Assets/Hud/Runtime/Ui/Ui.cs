using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    public enum TextStyle { Small, Title, Body, Value, Hero }

    /// <summary>
    /// The only place HUD elements are created. Everything it makes takes its colours, font, shapes
    /// and sizes from the current theme, so widgets never hard-code a look. This file holds colours,
    /// type and structure; UiElements.cs the text and controls; UiVisor.cs the line work.
    /// Canvas units are millimetres at one metre viewing distance.
    /// </summary>
    public sealed partial class Ui
    {
        public const float MetresPerUnit = 0.001f;
        public const float Padding = 10f;
        public const float Spacing = 5f;

        public readonly ThemeTokens Theme;
        public readonly Color Primary, Accent, Backplate, Alert, Text, Muted;
        /// <summary>For running or selected things only.</summary>
        public readonly Color LiveColor;
        /// <summary>Rails, ticks and brackets, at the theme's rail opacity.</summary>
        public readonly Color RailColor;
        /// <summary>The soft patch behind readouts. Never lightened by brightness.</summary>
        public readonly Color PatchColor;

        readonly bool bent;
        readonly TMP_FontAsset font, fontBold;
        readonly Sprite fillSprite, outlineSprite, smallFill, smallOutline;

        /// <param name="brightRoom">Uses the theme's stronger patch behind readouts.</param>
        /// <param name="bent">False draws with stock flat materials, for canvases off the visor.</param>
        public Ui(ThemeTokens theme, float brightness, bool brightRoom = false, bool bent = true)
        {
            this.bent = bent;
            Theme = theme;
            brightness = Mathf.Clamp(brightness, 0.3f, 1f);
            Primary = ToColor(theme.Primary, Color.cyan, brightness);
            Accent = ToColor(theme.Accent, Color.white, brightness);
            Alert = ToColor(theme.Alert, Color.red, brightness);
            Text = ToColor(theme.Text, Color.white, brightness);
            Muted = ToColor(theme.Muted, Color.gray, brightness);
            Backplate = ToColor(theme.Backplate, Color.black, 1f);
            Backplate.a = theme.BackplateOpacity;
            LiveColor = ToColor(theme.Live, Color.yellow, brightness);
            RailColor = ToColor(theme.Rail, Color.cyan, brightness);
            RailColor.a = theme.RailOpacity;
            PatchColor = ToColor(theme.Halo, Color.black);
            PatchColor.a = brightRoom ? theme.PatchOpacityBright : theme.PatchOpacity;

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
            switch (style)
            {
                case TextStyle.Small:
                case TextStyle.Title: return Theme.Size(TextRole.Caption);
                case TextStyle.Value: return Theme.Size(TextRole.Value);
                case TextStyle.Hero: return Theme.Size(TextRole.Hero);
                default: return Theme.Size(TextRole.Body);
            }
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
            for (int i = parent.childCount - 1; i >= 0; i--) Remove(parent.GetChild(i));
        }

        /// <summary>
        /// Destroys a node, detaching it first so that its parent's layout and child count drop it at
        /// once rather than at the end of the frame. Does nothing for a null or destroyed node.
        /// </summary>
        public static void Remove(Transform node)
        {
            if (node == null) return;
            node.SetParent(null, false);
            UnityEngine.Object.Destroy(node.gameObject);
        }

        /// <summary>
        /// A readout area drawn straight on the glass: no card and no border, only soft dark smoke
        /// that hugs each piece of text put inside. Returns the padded area to put content in.
        /// </summary>
        public RectTransform Panel(RectTransform parent, float padding = Padding)
        {
            var patch = AddImage(Node(parent, "Patch"));
            patch.color = PatchColor;
            patch.raycastTarget = false;
            var content = Stretch(Node(parent, "Content"), padding, padding, padding, padding);
            patch.gameObject.AddComponent<PatchFit>().Follow(content, patch, Theme.PatchFeather);
            return content;
        }

        /// <summary>
        /// The themed opaque plate and outline, for what is read and pressed over everything else:
        /// settings, edit overlays and a visor mode's panels. It stops the ray reaching what is
        /// underneath. Returns the padded area to put content in.
        /// </summary>
        public RectTransform Dialog(RectTransform parent, float padding = Padding)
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

        // ---- Images ----------------------------------------------------------------------

        /// <summary>The only way the kit makes an Image, so that every one follows the visor's curve.</summary>
        Image AddImage(RectTransform rt)
        {
            var image = rt.gameObject.AddComponent<Image>();
            if (!bent) return image;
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
