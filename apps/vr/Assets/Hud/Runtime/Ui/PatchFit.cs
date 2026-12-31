using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// Draws the soft dark patch behind a readout as smoke that hugs each piece of text, so there is no
    /// box to notice and empty glass stays clear. Every piece darkens its own surroundings; where they
    /// meet they blend, and nowhere is darker than the patch colour. Within one build of the content the
    /// smoke only grows: a patch that pulsed with every changing digit would draw the eye.
    /// </summary>
    public sealed class PatchFit : BaseMeshEffect
    {
        /// <summary>Frames between measurements; content changes about five times a second.</summary>
        const int PollFrames = 15;
        /// <summary>Frames to wait after a rebuild, because layout runs at the end of the frame.</summary>
        const int SettleFrames = 2;
        const float InvisibleAlpha = 0.02f;
        /// <summary>Growth in canvas units too small to redraw for.</summary>
        const float Tolerance = 0.5f;
        /// <summary>Grid cells across the soft edge; enough for the fade to look smooth.</summary>
        const float CellsPerFeather = 5f;
        /// <summary>The fade starts this far inside the text, as a share of the feather, to round off corners.</summary>
        const float CoreInset = 0.2f;
        const int MaxVertices = 8000;
        /// <summary>Marks are solid and bright, so they need less smoke than text.</summary>
        const float MarkFeather = 0.5f;

        struct Ink
        {
            public Rect Rect;
            public float Feather;
        }

        static readonly List<Graphic> Graphics = new List<Graphic>();
        static readonly List<Component> Gone = new List<Component>();
        static readonly List<PatchArea> Areas = new List<PatchArea>();
        static float[] clear = new float[0];      // per grid point: the share of glass left clear
        static int[] indices = new int[0];

        readonly Dictionary<Component, Ink> inks = new Dictionary<Component, Ink>();
        RectTransform content;
        Image patch;
        float feather;
        Transform firstChild;
        int wait;
        bool fresh;

        /// <summary>Must be added after the image's other mesh effects, because it replaces their mesh.</summary>
        public void Follow(RectTransform contentArea, Image patchImage, float featherWidth)
        {
            content = contentArea;
            patch = patchImage;
            feather = Mathf.Max(1f, featherWidth);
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

        // ---- Measuring -------------------------------------------------------------------

        void Measure()
        {
            bool changed = fresh;
            if (fresh) inks.Clear();
            fresh = false;

            // Hidden pieces keep their smoke, so a sliding tape does not flicker; destroyed ones do not.
            foreach (var piece in inks.Keys) if (piece == null) Gone.Add(piece);
            foreach (var piece in Gone) inks.Remove(piece);
            changed |= Gone.Count > 0;
            Gone.Clear();

            var toContent = content.worldToLocalMatrix;
            content.GetComponentsInChildren(false, Graphics);
            for (int i = 0; i < Graphics.Count; i++)
            {
                Rect rect;
                if (!TryGetInk(Graphics[i], out rect)) continue;
                rect = Transformed(rect, toContent * Graphics[i].transform.localToWorldMatrix);

                Ink known;
                if (inks.TryGetValue(Graphics[i], out known))
                {
                    if (Contains(known.Rect, rect)) continue;
                    rect = Union(known.Rect, rect);
                }
                float reach = Graphics[i] is TMP_Text ? feather : feather * MarkFeather;
                inks[Graphics[i]] = new Ink { Rect = rect, Feather = reach };
                changed = true;
            }
            Graphics.Clear();

            // An area is one steady ink however its pieces move; it grows only if the area itself does.
            content.GetComponentsInChildren(false, Areas);
            for (int i = 0; i < Areas.Count; i++)
            {
                var area = (RectTransform)Areas[i].transform;
                var rect = Transformed(area.rect, toContent * area.localToWorldMatrix);
                Ink known;
                if (inks.TryGetValue(Areas[i], out known))
                {
                    if (Contains(known.Rect, rect)) continue;
                    rect = Union(known.Rect, rect);
                }
                inks[Areas[i]] = new Ink { Rect = rect, Feather = feather };
                changed = true;
            }
            Areas.Clear();

            patch.enabled = inks.Count > 0;
            // The mesh is in the content area's own coordinates; the two share a parent.
            patch.rectTransform.localPosition = content.localPosition;
            if (changed) patch.SetVerticesDirty();
        }

        /// <summary>The part of an element that is actually drawn; labels are often far wider than their text.</summary>
        static bool TryGetInk(Graphic graphic, out Rect rect)
        {
            rect = default(Rect);
            // Sub-meshes hold fallback glyphs, which their parent label already counts.
            if (!graphic.isActiveAndEnabled || graphic.color.a < InvisibleAlpha || graphic is TMP_SubMeshUI) return false;
            if (graphic.GetComponentInParent<PatchArea>() != null) return false;

            // Buttons bring their own dark glass. A label that is itself the button has none.
            var button = graphic.GetComponentInParent<Button>();
            var text = graphic as TMP_Text;
            if (button != null && (text == null || button.gameObject != graphic.gameObject)) return false;

            if (text == null)
            {
                // Lines and shapes have a sprite and their own edge; plain blocks are gauges and markers.
                var image = graphic as Image;
                if (image == null || image.sprite != null) return false;
                rect = graphic.rectTransform.rect;
                return true;
            }
            if (string.IsNullOrWhiteSpace(text.text) || text.textInfo.characterCount == 0) return false;
            var bounds = text.textBounds;
            if (bounds.size.x <= 0f || bounds.size.y <= 0f) return false;    // only invisible characters
            rect = new Rect(bounds.min, bounds.size);
            return true;
        }

        static Rect Transformed(Rect rect, Matrix4x4 matrix)
        {
            var low = new Vector2(float.MaxValue, float.MaxValue);
            var high = new Vector2(float.MinValue, float.MinValue);
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 point = matrix.MultiplyPoint3x4(new Vector3(
                    (corner & 1) == 0 ? rect.xMin : rect.xMax, (corner & 2) == 0 ? rect.yMin : rect.yMax, 0f));
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        static bool Contains(Rect outer, Rect inner)
        {
            return inner.xMin >= outer.xMin - Tolerance && inner.xMax <= outer.xMax + Tolerance
                && inner.yMin >= outer.yMin - Tolerance && inner.yMax <= outer.yMax + Tolerance;
        }

        static Rect Union(Rect a, Rect b)
        {
            return Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin),
                Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
        }

        // ---- Drawing ---------------------------------------------------------------------

        /// <summary>
        /// Replaces the image's quad with a fine grid whose vertex alpha is the smoke. The grid is far
        /// finer than the visor's curve needs, so it also bends correctly.
        /// </summary>
        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || content == null) return;
            vh.Clear();
            if (inks.Count == 0) return;

            bool any = false;
            var area = default(Rect);
            foreach (var ink in inks.Values)
            {
                var reach = Grown(ink);
                area = any ? Union(area, reach) : reach;
                any = true;
            }

            float cell = Mathf.Max(feather / CellsPerFeather, Mathf.Sqrt(area.width * area.height / MaxVertices));
            int columns = Mathf.CeilToInt(area.width / cell) + 1, rows = Mathf.CeilToInt(area.height / cell) + 1;
            int count = columns * rows;
            if (clear.Length < count)
            {
                clear = new float[count];
                indices = new int[count];
            }
            for (int i = 0; i < count; i++)
            {
                clear[i] = 1f;
                indices[i] = -1;
            }
            foreach (var ink in inks.Values) Darken(ink, area.min, cell, columns, rows);

            for (int y = 0; y + 1 < rows; y++)
            {
                for (int x = 0; x + 1 < columns; x++)
                {
                    int i = y * columns + x;
                    if (clear[i] >= 1f && clear[i + 1] >= 1f && clear[i + columns] >= 1f && clear[i + columns + 1] >= 1f) continue;
                    int a = Vertex(vh, i, columns, area.min, cell), b = Vertex(vh, i + columns, columns, area.min, cell);
                    int c = Vertex(vh, i + columns + 1, columns, area.min, cell), d = Vertex(vh, i + 1, columns, area.min, cell);
                    vh.AddTriangle(a, b, c);
                    vh.AddTriangle(c, d, a);
                }
            }
        }

        static Rect Grown(Ink ink)
        {
            var r = ink.Rect;
            return Rect.MinMaxRect(r.xMin - ink.Feather, r.yMin - ink.Feather, r.xMax + ink.Feather, r.yMax + ink.Feather);
        }

        static void Darken(Ink ink, Vector2 origin, float cell, int columns, int rows)
        {
            var reach = Grown(ink);
            float inset = Mathf.Min(ink.Feather * CoreInset, Mathf.Min(ink.Rect.width, ink.Rect.height) * 0.5f);
            var core = Rect.MinMaxRect(ink.Rect.xMin + inset, ink.Rect.yMin + inset, ink.Rect.xMax - inset, ink.Rect.yMax - inset);
            int left = Mathf.Max(0, Mathf.FloorToInt((reach.xMin - origin.x) / cell));
            int right = Mathf.Min(columns - 1, Mathf.CeilToInt((reach.xMax - origin.x) / cell));
            int bottom = Mathf.Max(0, Mathf.FloorToInt((reach.yMin - origin.y) / cell));
            int top = Mathf.Min(rows - 1, Mathf.CeilToInt((reach.yMax - origin.y) / cell));
            for (int y = bottom; y <= top; y++)
            {
                float py = origin.y + y * cell;
                float dy = Mathf.Max(0f, Mathf.Max(core.yMin - py, py - core.yMax));
                for (int x = left; x <= right; x++)
                {
                    float px = origin.x + x * cell;
                    float dx = Mathf.Max(0f, Mathf.Max(core.xMin - px, px - core.xMax));
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    // Weighted towards the text: a long thin tail has no edge for the eye to find.
                    float near = Mathf.Clamp01(1f - distance / (ink.Feather + inset));
                    clear[y * columns + x] *= 1f - near * Mathf.SmoothStep(0f, 1f, near);
                }
            }
        }

        /// <summary>Adds a grid point the first time a cell uses it.</summary>
        int Vertex(VertexHelper vh, int i, int columns, Vector2 origin, float cell)
        {
            if (indices[i] >= 0) return indices[i];
            Color color = patch.color;
            color.a *= 1f - clear[i];
            indices[i] = vh.currentVertCount;
            vh.AddVert(new Vector3(origin.x + i % columns * cell, origin.y + i / columns * cell), color, Vector4.zero);
            return indices[i];
        }
    }
}
