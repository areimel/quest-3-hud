using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// The quads the kit's own meshes are built from. Each is written as UGUI writes its quads, so
    /// <see cref="VisorMeshEffect"/> can subdivide the long ones. A box is given by its centre, the
    /// direction of its first axis and its half size along that axis and across it.
    /// </summary>
    static class MeshQuads
    {
        /// <summary>Where the light's falloff bends, as shares of its reach and of its opacity.</summary>
        const float GlowKnee = 0.35f, GlowKneeAlpha = 0.4f;

        static readonly UIVertex[] Corners = new UIVertex[4];
        static readonly Vector2[] Inner = new Vector2[4], Outer = new Vector2[4];

        /// <summary>Corners in order around the quad, a and d in one colour, b and c in the other.</summary>
        public static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color near, Color far)
        {
            Corners[0] = Vertex(a, near);
            Corners[1] = Vertex(b, far);
            Corners[2] = Vertex(c, far);
            Corners[3] = Vertex(d, near);
            vh.AddUIVertexQuad(Corners);
        }

        public static void Box(VertexHelper vh, Vector2 centre, Vector2 axis, Vector2 half, Color tint)
        {
            Fill(Inner, centre, axis, half);
            Quad(vh, Inner[0], Inner[1], Inner[2], Inner[3], tint, tint);
        }

        /// <summary>A border outside the box, from <paramref name="tint"/> at its edge to nothing.</summary>
        public static void Fade(VertexHelper vh, Vector2 centre, Vector2 axis, Vector2 half, float reach, Color tint)
        {
            var clear = tint;
            clear.a = 0f;
            Ring(vh, centre, axis, half, 0f, reach, tint, clear);
        }

        /// <summary>Soft light around the box: bright close by, with a long faint tail.</summary>
        public static void Glow(VertexHelper vh, Vector2 centre, Vector2 axis, Vector2 half, float reach, Color tint)
        {
            Color knee = tint, clear = tint;
            knee.a *= GlowKneeAlpha;
            clear.a = 0f;
            Ring(vh, centre, axis, half, 0f, reach * GlowKnee, tint, knee);
            Ring(vh, centre, axis, half, reach * GlowKnee, reach, knee, clear);
        }

        static void Ring(VertexHelper vh, Vector2 centre, Vector2 axis, Vector2 half, float from, float to, Color near, Color far)
        {
            Fill(Inner, centre, axis, half + new Vector2(from, from));
            Fill(Outer, centre, axis, half + new Vector2(to, to));
            for (int i = 0; i < 4; i++)
            {
                int next = (i + 1) % 4;
                Quad(vh, Inner[i], Outer[i], Outer[next], Inner[next], near, far);
            }
        }

        static void Fill(Vector2[] into, Vector2 centre, Vector2 axis, Vector2 half)
        {
            Vector2 along = axis * half.x, across = new Vector2(-axis.y, axis.x) * half.y;
            into[0] = centre - along - across;
            into[1] = centre - along + across;
            into[2] = centre + along + across;
            into[3] = centre + along - across;
        }

        static UIVertex Vertex(Vector2 position, Color tint)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = position;
            vertex.color = tint;
            return vertex;
        }
    }
}
