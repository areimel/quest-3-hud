using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// Splits an Image's quads into small cells. The visor shader can only move vertices, so without
    /// this a wide panel would stay a flat sheet cutting through the curve.
    /// </summary>
    public sealed class VisorMeshEffect : BaseMeshEffect
    {
        /// <summary>Longest cell edge in canvas units: under 0.4 units off the tightest visor curve.</summary>
        const float MaxEdge = 40f;
        /// <summary>Keeps an absurdly large Image inside UGUI's 65000-vertex mesh limit.</summary>
        const int MaxCells = 64;
        const float MinArea = 1e-6f;
        const int VerticesPerQuad = 6;

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;

            var stream = ListPool<UIVertex>.Get();
            vh.GetUIVertexStream(stream);
            vh.Clear();

            int i = 0;
            while (i + 2 < stream.Count)
            {
                if (IsQuad(stream, i))
                {
                    AddGrid(vh, stream[i], stream[i + 1], stream[i + 2], stream[i + 4]);
                    i += VerticesPerQuad;
                }
                else
                {
                    AddTriangle(vh, stream[i], stream[i + 1], stream[i + 2]);
                    i += 3;
                }
            }
            ListPool<UIVertex>.Release(stream);
        }

        /// <summary>UGUI writes a quad as the triangles (0, 1, 2) and (2, 3, 0).</summary>
        static bool IsQuad(List<UIVertex> stream, int i)
        {
            return i + VerticesPerQuad <= stream.Count
                && stream[i + 2].position == stream[i + 3].position
                && stream[i].position == stream[i + 5].position;
        }

        /// <summary>Corners in order around the quad: a, b, c, d.</summary>
        static void AddGrid(VertexHelper vh, UIVertex a, UIVertex b, UIVertex c, UIVertex d)
        {
            if (Area(a, b, c) + Area(c, d, a) < MinArea) return;

            int columns = Cells(a, d, b, c);
            int rows = Cells(a, b, d, c);
            int start = vh.currentVertCount;
            for (int row = 0; row <= rows; row++)
            {
                float t = row / (float)rows;
                var left = Mix(a, b, t);
                var right = Mix(d, c, t);
                for (int column = 0; column <= columns; column++)
                    vh.AddVert(Mix(left, right, column / (float)columns));
            }

            int stride = columns + 1;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    int corner = start + row * stride + column;
                    vh.AddTriangle(corner, corner + stride, corner + stride + 1);
                    vh.AddTriangle(corner + stride + 1, corner + 1, corner);
                }
            }
        }

        static void AddTriangle(VertexHelper vh, UIVertex a, UIVertex b, UIVertex c)
        {
            if (Area(a, b, c) < MinArea) return;
            int start = vh.currentVertCount;
            vh.AddVert(a);
            vh.AddVert(b);
            vh.AddVert(c);
            vh.AddTriangle(start, start + 1, start + 2);
        }

        /// <summary>How many cells the longer of two opposite edges needs.</summary>
        static int Cells(UIVertex from1, UIVertex to1, UIVertex from2, UIVertex to2)
        {
            float length = Mathf.Max(Vector3.Distance(from1.position, to1.position),
                Vector3.Distance(from2.position, to2.position));
            return Mathf.Clamp(Mathf.CeilToInt(length / MaxEdge), 1, MaxCells);
        }

        static float Area(UIVertex a, UIVertex b, UIVertex c)
        {
            return 0.5f * Vector3.Cross(b.position - a.position, c.position - a.position).magnitude;
        }

        static UIVertex Mix(UIVertex a, UIVertex b, float t)
        {
            // Exact at the ends, so neighbouring quads of a sliced sprite share edges without cracks.
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            var mixed = a;
            mixed.position = Vector3.Lerp(a.position, b.position, t);
            mixed.color = Color32.Lerp(a.color, b.color, t);
            mixed.uv0 = Vector4.Lerp(a.uv0, b.uv0, t);
            mixed.uv1 = Vector4.Lerp(a.uv1, b.uv1, t);
            mixed.normal = Vector3.Lerp(a.normal, b.normal, t);
            mixed.tangent = Vector4.Lerp(a.tangent, b.tangent, t);
            return mixed;
        }
    }
}
