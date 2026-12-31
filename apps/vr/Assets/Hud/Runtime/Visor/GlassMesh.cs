using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The colours of the visor glass: linear, with light premultiplied.</summary>
    public struct GlassLook
    {
        /// <summary>The tint at the outer edge; alpha is how much of the room it covers.</summary>
        public Color Tint;
        /// <summary>The darkening at the outer edge, 0 to 1.</summary>
        public float Vignette;
        /// <summary>Whether any of the glass shows, rather than the rim alone.</summary>
        public bool Glass;
        public HelmetRim Rim;
        /// <summary>The heavy plates, and the light of the rim's lines.</summary>
        public Color Plate, Line;
    }

    /// <summary>
    /// Builds the glass ring and the helmet rim as one mesh on a sphere of radius 1 around the eye, so
    /// it needs no bending. The middle of the view is left open, which costs no fill. Angles are in
    /// degrees; the third texture coordinate is how much of the smudge light a vertex takes.
    /// </summary>
    public sealed class GlassMesh
    {
        const int Columns = 48, Rows = 6;
        /// <summary>Degrees of view one tile of the smudge texture covers.</summary>
        const float SmudgeTile = 40f;
        const float PlateStep = 3f;

        readonly List<Vector3> positions = new List<Vector3>();
        readonly List<Vector3> uvs = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> indices = new List<int>();

        /// <summary>The unit vector from the eye; positive yaw is right, positive pitch is up.</summary>
        public static Vector3 Direction(float yaw, float pitch)
        {
            float y = yaw * Mathf.Deg2Rad, p = pitch * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(y) * Mathf.Cos(p), Mathf.Sin(p), Mathf.Cos(y) * Mathf.Cos(p));
        }

        public void Build(Mesh mesh, GlassLook look)
        {
            positions.Clear();
            uvs.Clear();
            colors.Clear();
            indices.Clear();

            // Triangles blend in this order: glass, then the plates, then their lit edges.
            if (look.Glass) Ring(look);
            if (look.Rim == HelmetRim.Light) Contours(look.Line);
            else if (look.Rim == HelmetRim.Heavy) Plates(look);

            mesh.Clear();
            mesh.SetVertices(positions);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
        }

        void Ring(GlassLook look)
        {
            int first = positions.Count;
            for (int row = 0; row <= Rows; row++)
            {
                float r = row / (float)Rows, ramp = r * r * (3f - 2f * r);
                // The darkening lies under the tint.
                float tint = look.Tint.a * ramp, dark = look.Vignette * ramp;
                var color = new Color(look.Tint.r * ramp, look.Tint.g * ramp, look.Tint.b * ramp,
                    tint + dark * (1f - tint));
                for (int column = 0; column <= Columns; column++)
                {
                    float yaw, pitch;
                    MoteField.RingPoint(column * 2f * Mathf.PI / Columns, r, out yaw, out pitch);
                    Add(yaw, pitch, color, ramp);
                }
            }
            Stitch(first, Columns + 1, Rows + 1);
        }

        // ---- Light rim -------------------------------------------------------------------

        /// <summary>Thin lines down each side that follow the edge of the visor, curving in at the ends.</summary>
        void Contours(Color line)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Contour(side, 46f, -40f, 20f, 0.18f, line);
                Contour(side, 48.5f, -26f, 4f, 0.12f, line * 0.6f);
            }
        }

        void Contour(int side, float yaw, float from, float to, float halfWidth, Color color)
        {
            const int Segments = 20;
            var points = new Vector2[Segments + 1];
            var strengths = new float[Segments + 1];
            for (int i = 0; i <= Segments; i++)
            {
                float s = i / (float)Segments, pitch = Mathf.Lerp(from, to, s);
                float bow = (pitch - MoteField.CentrePitch) / 30f;
                points[i] = new Vector2(side * (yaw - 4f * bow * bow), pitch);
                strengths[i] = Mathf.Clamp01(4f * Mathf.Min(s, 1f - s));
            }
            Line(points, strengths, halfWidth, color);
        }

        // ---- Heavy rim -------------------------------------------------------------------

        /// <summary>
        /// Chamfered plates around the opening with breaks between them. All lie beyond 34 degrees to
        /// the sides, 14 up or 34 down, so none can cover a widget.
        /// </summary>
        void Plates(GlassLook look)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                Plate(look, true, side, 45f, 51f, 2f, 20f);
                Plate(look, true, side, 45f, 51f, -34f, -14f);
                // Two plates over the brow, two under the chin.
                Plate(look, false, 1, 34f, 40f, side < 0 ? -30f : 8f, side < 0 ? -8f : 30f);
                Plate(look, false, -1, 47f, 53f, side < 0 ? -34f : 20f, side < 0 ? -20f : 34f);
            }
            Plate(look, false, -1, 47f, 53f, -6f, 6f);
        }

        /// <summary>
        /// One plate. Its inner edge runs from <paramref name="from"/> to <paramref name="to"/>; the
        /// outer edge is longer by the thickness at each end, which chamfers the corners at 45 degrees.
        /// </summary>
        /// <param name="upright">A side plate, running in pitch; otherwise it runs in yaw.</param>
        /// <param name="sign">Which side of the view: of yaw for a side plate, else of pitch.</param>
        void Plate(GlassLook look, bool upright, int sign, float inner, float outer, float from, float to)
        {
            float depth = outer - inner;
            int segments = Mathf.CeilToInt((to - from + 2f * depth) / PlateStep);
            int first = positions.Count;
            for (int row = 0; row < 2; row++)
            {
                float across = row == 0 ? inner : outer, grow = row == 0 ? 0f : depth;
                for (int i = 0; i <= segments; i++)
                {
                    float along = Mathf.Lerp(from - grow, to + grow, i / (float)segments);
                    var point = PlatePoint(upright, sign, across, along);
                    Add(point.x, point.y, look.Plate, 0f);
                }
            }
            Stitch(first, segments + 1, 2);

            var edge = new List<Vector2> { PlatePoint(upright, sign, outer, from - depth) };
            for (int i = 0; i <= segments; i++)
                edge.Add(PlatePoint(upright, sign, inner, Mathf.Lerp(from, to, i / (float)segments)));
            edge.Add(PlatePoint(upright, sign, outer, to + depth));
            Line(edge, null, 0.2f, look.Line);
        }

        static Vector2 PlatePoint(bool upright, int sign, float across, float along)
        {
            return upright ? new Vector2(sign * across, along) : new Vector2(along, sign * across);
        }

        // ---- Shapes ----------------------------------------------------------------------

        /// <summary>A soft-edged line through points of (yaw, pitch): full along the middle, gone at the sides.</summary>
        void Line(IReadOnlyList<Vector2> points, float[] strengths, float halfWidth, Color color)
        {
            int count = points.Count, first = positions.Count;
            for (int row = -1; row <= 1; row++)
            {
                for (int i = 0; i < count; i++)
                {
                    var along = (points[Mathf.Min(i + 1, count - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
                    var point = points[i] + new Vector2(-along.y, along.x) * (row * halfWidth);
                    float strength = row == 0 ? (strengths != null ? strengths[i] : 1f) : 0f;
                    Add(point.x, point.y, color * strength, 0f);
                }
            }
            Stitch(first, count, 3);
        }

        void Add(float yaw, float pitch, Color color, float smudge)
        {
            positions.Add(Direction(yaw, pitch));
            uvs.Add(new Vector3(yaw / SmudgeTile, pitch / SmudgeTile, smudge));
            colors.Add(color);
        }

        /// <summary>Joins rows of vertices, added one row after another, into quads.</summary>
        void Stitch(int first, int columns, int rows)
        {
            for (int row = 0; row < rows - 1; row++)
            {
                for (int column = 0; column < columns - 1; column++)
                {
                    int a = first + row * columns + column, b = a + columns;
                    indices.Add(a); indices.Add(b); indices.Add(a + 1);
                    indices.Add(a + 1); indices.Add(b); indices.Add(b + 1);
                }
            }
        }
    }
}
