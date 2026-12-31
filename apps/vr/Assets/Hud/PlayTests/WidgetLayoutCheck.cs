using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud.PlayTests
{
    /// <summary>
    /// What every widget layout must keep to: no graphic leaves the widget, and no label is cut or
    /// lies on top of another.
    /// </summary>
    internal static class WidgetLayoutCheck
    {
        /// <summary>Canvas units of float error and rounding that are let pass.</summary>
        internal const float Tolerance = 1f;

        internal static void Check(Transform widget, string what)
        {
            var bounds = ((RectTransform)widget).rect;
            var labels = new List<TMP_Text>();
            var rects = new List<Rect>();
            foreach (var graphic in widget.GetComponentsInChildren<Graphic>())
            {
                // The smoke reaches past the widget on purpose.
                if (graphic.GetComponent<PatchFit>() != null || graphic is TMP_SubMeshUI) continue;
                var image = graphic as Image;
                // A dial's ring is a turned square; the face that holds it is what must fit.
                var turned = image != null && image.type == Image.Type.Filled;
                var rect = In(widget, (RectTransform)(turned ? graphic.transform.parent : graphic.transform));
                Assert.IsTrue(rect.xMin >= bounds.xMin - Tolerance && rect.xMax <= bounds.xMax + Tolerance
                    && rect.yMin >= bounds.yMin - Tolerance && rect.yMax <= bounds.yMax + Tolerance,
                    what + ": " + graphic.name + " at " + rect + " leaves the widget " + bounds);

                var label = graphic as TMP_Text;
                if (label == null) continue;
                Assert.LessOrEqual(label.GetPreferredValues(label.text).x, rect.width + Tolerance,
                    what + ": '" + label.text + "' is wider than " + label.name);
                for (int i = 0; i < rects.Count; i++)
                {
                    bool apart = rect.xMin >= rects[i].xMax - Tolerance || rects[i].xMin >= rect.xMax - Tolerance
                        || rect.yMin >= rects[i].yMax - Tolerance || rects[i].yMin >= rect.yMax - Tolerance;
                    Assert.IsTrue(apart, what + ": " + label.name + " overlaps " + labels[i].name);
                }
                labels.Add(label);
                rects.Add(rect);
            }
        }

        /// <summary>
        /// An element's rectangle in the widget's coordinates, from local transforms, which hold even
        /// while the rig has no size.
        /// </summary>
        internal static Rect In(Transform widget, RectTransform element)
        {
            var matrix = Matrix4x4.identity;
            for (Transform t = element; t != widget; t = t.parent)
                matrix = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * matrix;
            var own = element.rect;
            Vector2 low = matrix.MultiplyPoint3x4(own.min), high = matrix.MultiplyPoint3x4(own.max);
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }
    }
}
