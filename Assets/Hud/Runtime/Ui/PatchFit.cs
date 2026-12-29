using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// Sizes the soft patch to the text and marks in a readout, so empty glass stays clear instead of
    /// showing the whole section as a dark card. Within one build of the content the patch only grows:
    /// a patch that pulsed with every changing digit would draw the eye.
    /// </summary>
    public sealed class PatchFit : MonoBehaviour
    {
        /// <summary>Frames between measurements; content changes about five times a second.</summary>
        const int PollFrames = 15;
        /// <summary>Frames to wait after a rebuild, because layout runs at the end of the frame.</summary>
        const int SettleFrames = 2;
        const float InvisibleAlpha = 0.02f;

        static readonly List<Graphic> Graphics = new List<Graphic>();

        RectTransform content;
        Image patch;
        float feather;
        Transform firstChild;
        int wait;
        bool fresh;
        Vector2 min, max;

        public void Follow(RectTransform contentArea, Image patchImage, float featherWidth)
        {
            content = contentArea;
            patch = patchImage;
            feather = featherWidth;
            patch.enabled = false;
        }

        void LateUpdate()
        {
            if (content == null) return;
            if (content.childCount == 0)
            {
                patch.enabled = false;
                firstChild = null;
                return;
            }

            // A widget rebuilds by replacing everything under its content area.
            var first = content.GetChild(0);
            if (first != firstChild)
            {
                firstChild = first;
                fresh = true;
                wait = SettleFrames;
            }
            if (--wait > 0) return;
            wait = PollFrames;
            // The rig has no size until the headset is tracked, and then nothing can be measured.
            if (Mathf.Approximately(content.lossyScale.x, 0f)) return;
            Measure();
        }

        void Measure()
        {
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = new Vector2(float.MinValue, float.MinValue);
            var toContent = content.worldToLocalMatrix;
            content.GetComponentsInChildren(false, Graphics);
            for (int i = 0; i < Graphics.Count; i++)
            {
                Rect rect;
                if (!TryGetInk(Graphics[i], out rect)) continue;
                var matrix = toContent * Graphics[i].transform.localToWorldMatrix;
                for (int corner = 0; corner < 4; corner++)
                {
                    Vector2 point = matrix.MultiplyPoint3x4(new Vector3(
                        (corner & 1) == 0 ? rect.xMin : rect.xMax, (corner & 2) == 0 ? rect.yMin : rect.yMax, 0f));
                    low = Vector2.Min(low, point);
                    high = Vector2.Max(high, point);
                }
            }
            Graphics.Clear();
            if (low.x > high.x) return;

            if (!fresh)
            {
                low = Vector2.Min(low, min);
                high = Vector2.Max(high, max);
                if (low == min && high == max) return;
            }
            fresh = false;
            min = low;
            max = high;

            // The patch and the content area share a parent. The soft edge lies outside the content.
            var rt = patch.rectTransform;
            rt.sizeDelta = high - low + Vector2.one * (2f * feather);
            rt.localPosition = content.localPosition + (Vector3)((low + high) * 0.5f);
            patch.enabled = true;
        }

        /// <summary>The part of an element that is actually drawn; labels are often far wider than their text.</summary>
        static bool TryGetInk(Graphic graphic, out Rect rect)
        {
            rect = default(Rect);
            // Sub-meshes hold fallback glyphs, which their parent label already counts.
            if (!graphic.isActiveAndEnabled || graphic.color.a < InvisibleAlpha || graphic is TMP_SubMeshUI) return false;

            var text = graphic as TMP_Text;
            if (text == null)
            {
                rect = graphic.rectTransform.rect;
                return true;
            }
            if (string.IsNullOrWhiteSpace(text.text) || text.textInfo.characterCount == 0) return false;
            var bounds = text.textBounds;
            if (bounds.size.x <= 0f || bounds.size.y <= 0f) return false;    // only invisible characters
            rect = new Rect(bounds.min, bounds.size);
            return true;
        }
    }
}
