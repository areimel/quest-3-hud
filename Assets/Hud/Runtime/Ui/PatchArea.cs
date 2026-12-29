using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Marks an area whose contents move, such as the heading tape. <see cref="PatchFit"/> gives the
    /// whole area one steady patch and does not follow the pieces inside it, which would otherwise
    /// smear their smoke across everywhere they had been.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class PatchArea : MonoBehaviour
    {
    }
}
