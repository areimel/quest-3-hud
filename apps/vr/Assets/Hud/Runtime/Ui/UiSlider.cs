using System;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>The slider.</summary>
    public sealed partial class Ui
    {
        const float SliderHandleWidth = 6f, SliderHandleHeight = 12f, SliderTrackThickness = 3f;
        /// <summary>Opacity of the part of a slider's track above the value.</summary>
        const float SliderRestingTrack = 0.35f;

        /// <summary>
        /// A value above a thin track, taking the ray over a control's whole height.
        /// <paramref name="commit"/> receives the new value when a drag is released.
        /// </summary>
        public HudSlider Slider(Transform parent, float min, float max, float step, float value,
            Func<float, string> format, Action<float> commit)
        {
            // Invisible, and the only thing here that takes the ray.
            var hit = AddImage(Node(parent, "Slider"));
            hit.color = Color.clear;
            var root = hit.rectTransform;
            Layout(root, height: Theme.ControlHeight);

            var text = Label(root, "", TextStyle.Body, TextAlignmentOptions.Center);
            text.overflowMode = TextOverflowModes.Overflow;
            Stretch(text.rectTransform, 0f, 0f, 0f, SliderHandleHeight);

            // Inset by half a handle, so that it stays inside at both ends.
            var track = Node(root, "Track");
            track.anchorMin = Vector2.zero;
            track.anchorMax = new Vector2(1f, 0f);
            track.offsetMin = new Vector2(SliderHandleWidth * 0.5f, (SliderHandleHeight - SliderTrackThickness) * 0.5f);
            track.offsetMax = new Vector2(-SliderHandleWidth * 0.5f, (SliderHandleHeight + SliderTrackThickness) * 0.5f);

            var resting = Primary;
            resting.a *= SliderRestingTrack;
            Stretch(Block(track, resting).rectTransform);
            var fill = Stretch(Block(track, Primary).rectTransform);

            var handle = Block(track, LiveColor, true).rectTransform;
            handle.pivot = new Vector2(0.5f, 0.5f);
            handle.sizeDelta = new Vector2(SliderHandleWidth, SliderHandleHeight);

            var slider = root.gameObject.AddComponent<HudSlider>();
            slider.Bind(min, max, step, value, format, commit, text, track, fill, handle);
            return slider;
        }
    }
}
