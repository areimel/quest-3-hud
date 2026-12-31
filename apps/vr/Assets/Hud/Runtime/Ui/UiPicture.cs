using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>Pictures.</summary>
    public sealed partial class Ui
    {
        /// <summary>A picture fitted whole inside a box, or an empty dark box when there is none.</summary>
        public RectTransform Picture(Transform parent, Texture texture, float width, float height)
        {
            var frame = Node(parent, "Picture");
            frame.sizeDelta = new Vector2(width, height);
            Layout(frame, width, height, 0f, 0f);
            if (texture == null)
            {
                Stretch(Block(frame, PatchColor, true).rectTransform);
                return frame;
            }
            var rt = Node(frame, "Image");
            float scale = Mathf.Min(width / texture.width, height / texture.height);
            rt.sizeDelta = new Vector2(texture.width * scale, texture.height * scale);
            var image = rt.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            if (!bent) return frame;
            image.material = VisorMaterials.Picture;
            rt.gameObject.AddComponent<VisorMeshEffect>();
            return frame;
        }
    }
}
