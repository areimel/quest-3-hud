using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Hud
{
    /// <summary>
    /// A slider for a controller ray, created by <see cref="Ui.Slider"/>: the value above a thin track.
    /// Dragging moves only the handle and the text, and the value is handed over on release, because
    /// applying it may rebuild the row or move the panel under the ray. The stock slider is not used:
    /// it reads screen positions on the flat plane, which is wrong on the curved visor.
    /// </summary>
    public sealed class HudSlider : MonoBehaviour, IInitializePotentialDragHandler,
        IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        float min, max, step, committed;
        Func<float, string> format;
        Action<float> commit;
        TMP_Text text;
        RectTransform track, fill, handle;
        bool dragging;
        int pointer;

        /// <summary>The value shown, which during a drag has not yet been committed.</summary>
        public float Value { get; private set; }

        /// <summary>The line the handle runs along; its left end is the minimum.</summary>
        public RectTransform Track { get { return track; } }

        internal void Bind(float minimum, float maximum, float stepSize, float value, Func<float, string> formatter,
            Action<float> onCommit, TMP_Text label, RectTransform trackRect, RectTransform fillRect, RectTransform handleRect)
        {
            min = minimum;
            max = maximum;
            step = stepSize;
            format = formatter;
            commit = onCommit;
            text = label;
            track = trackRect;
            fill = fillRect;
            handle = handleRect;
            committed = Mathf.Clamp(value, min, max);
            Show(committed);
        }

        /// <summary>
        /// The nearest step from <paramref name="min"/>. <paramref name="max"/> is a stop too, even when
        /// it is not a whole number of steps away.
        /// </summary>
        public static float Snap(float raw, float min, float max, float step)
        {
            raw = Mathf.Clamp(raw, min, max);
            if (step <= 0f) return raw;
            float stepped = min + Mathf.Round((raw - min) / step) * step;
            stepped = Mathf.Round(stepped * 1000f) / 1000f;       // no float drift in what is saved
            if (stepped >= max || max - raw < Mathf.Abs(stepped - raw)) return max;
            return Mathf.Max(min, stepped);
        }

        /// <summary>The ray moves little in a short drag, so there is no threshold to cross.</summary>
        public void OnInitializePotentialDrag(PointerEventData eventData) { eventData.useDragThreshold = false; }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (dragging || eventData.button != PointerEventData.InputButton.Left) return;
            dragging = true;
            pointer = eventData.pointerId;
            Follow(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (dragging && eventData.pointerId == pointer) Follow(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!dragging || eventData.pointerId != pointer) return;
            dragging = false;
            if (Mathf.Approximately(Value, committed)) return;
            committed = Value;
            commit(Value);
        }

        void OnDisable() { Cancel(); }

        /// <summary>A rebuild detaches a row before destroying it, and events may still arrive.</summary>
        void OnTransformParentChanged() { Cancel(); }

        void Cancel()
        {
            if (!dragging) return;
            dragging = false;
            Show(committed);
        }

        /// <summary>Keeps the last value while the ray is on nothing.</summary>
        void Follow(PointerEventData eventData)
        {
            var hit = eventData.pointerCurrentRaycast;
            if (!hit.isValid) return;
            // Only a hit on the curved glass needs unbending; a flat canvas reports the flat point.
            var point = hit.module is VisorRaycaster ? VisorRaycaster.ToFlatWorld(hit.worldPosition) : hit.worldPosition;
            var rect = track.rect;
            if (rect.width <= 0f) return;
            float along = (track.InverseTransformPoint(point).x - rect.xMin) / rect.width;
            Show(Snap(Mathf.Lerp(min, max, along), min, max, step));
        }

        void Show(float value)
        {
            Value = value;
            float along = max > min ? Mathf.InverseLerp(min, max, value) : 0f;
            fill.anchorMax = new Vector2(along, 1f);
            handle.anchorMin = handle.anchorMax = new Vector2(along, 0.5f);
            text.text = format(value);
        }
    }
}
