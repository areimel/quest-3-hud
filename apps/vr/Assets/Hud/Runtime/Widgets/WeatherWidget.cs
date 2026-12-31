using System;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using HudUi = Hud.Ui;

namespace Hud
{
    /// <summary>
    /// The temperature and condition, today's range and, where there is room, wind and rain. Pressing
    /// the place name searches for another place.
    /// </summary>
    public sealed class WeatherWidget : WidgetBase
    {
        /// <summary>Height of a line of text as a multiple of its font size.</summary>
        const float LineRatio = 1.3f;
        const int MaxDetails = 3;

        /// <summary>One lesser figure: a caption over its value, or a plain line where that is too tall.</summary>
        struct Detail
        {
            public GameObject Root;
            public TMP_Text Caption, Value;    // Caption is null on a plain line
            public float Extra;                // the width a tag adds beside its text
        }

        WeatherService service;

        TMP_Text place, temperature, condition, message;
        Detail[] details;
        GameObject rule;    // between the temperature and plain lines; tags carry their own tick

        // What is on screen, so text is only rebuilt when something changes.
        bool builtLocation, builtReport;
        int builtSearch;
        long shownFetched, shownMinute;
        string shownError, shownPlace;
        bool shownFetching;

        bool Strip { get { return Ctx.Size == SlotSize.Strip; } }
        TextAlignmentOptions Align { get { return HudUi.AlignFor(Ctx.Section); } }
        TextAnchor Anchor { get { return HudUi.AnchorFor(Ctx.Section); } }
        /// <summary>The space between stacked rows, tighter than the gap between things side by side.</summary>
        float RowGap { get { return Ui.Theme.Gap * 0.5f; } }

        protected override void Build()
        {
            service = Ctx.Service<WeatherService>();
            place = temperature = condition = message = null;
            details = null;
            rule = null;
            shownMinute = -1;
            builtLocation = service.Settings.HasLocation;
            builtReport = service.Report != null;
            builtSearch = service.SearchVersion;

            if (service.PickerOpen) BuildPicker();
            else if (!builtLocation) BuildUnset();
            else if (!builtReport) BuildWaiting();
            else if (Strip) BuildStrip();
            else BuildCorner();
            Refresh(HudTime.Now);
        }

        // ---- Layouts ---------------------------------------------------------------------

        void BuildUnset()
        {
            var row = Ui.Row(Root, Ui.Theme.Gap, Anchor);
            Ui.Label(row, "No location", TextStyle.Small);
            Ui.Button(row, "Set place", service.AskForPlace);
        }

        /// <summary>Loading, or why there is nothing to show yet. Pressing it changes the place.</summary>
        void BuildWaiting()
        {
            var column = Ui.Column(Root, RowGap, Anchor);
            message = PlaceLine(column);
        }

        void BuildStrip()
        {
            var column = Ui.Column(Root, RowGap, Anchor);
            place = PlaceLine(column);

            var row = Ui.Row(column, Ui.Theme.Gap, Anchor);
            temperature = Ui.Label(row, "", TextStyle.Value, Align);
            condition = Ui.Label(row, "", TextStyle.Small, Align);

            var side = Ui.Column(row, 0f, Anchor);
            HudUi.Layout(side, flexWidth: 0f);
            bool tags = Ctx.ContentSize.y >= Ui.Theme.ControlHeight + RowGap + TagHeight;
            // Aligned left wherever the strip is, so that the tag's tick parts it from the condition.
            BuildDetails(side, 1, tags, tags ? TextAlignmentOptions.Left : Align);
        }

        void BuildCorner()
        {
            var column = Ui.Column(Root, RowGap, Anchor);
            place = PlaceLine(column);
            var row = Ui.Row(column, Ui.Theme.Gap, Anchor);

            // The temperature hugs the outer edge, with the lesser figures on its inner side.
            bool right = Ctx.Anchor == SectionAnchor.Right;
            var side = right ? Ui.Column(row, 0f, Anchor) : null;
            float height = Ctx.ContentSize.y - Ui.Theme.ControlHeight - RowGap;
            float line = Ui.FontSize(TextStyle.Small) * LineRatio;

            // Large only when it has the corner to itself and there is the height for it.
            bool alone = Ctx.Rect.Height >= SectionLayout.Get(Ctx.Section).Rect.Height - 1f;
            bool large = alone && height >= Ui.FontSize(TextStyle.Hero) * LineRatio + line;
            var readout = Ui.Readout(row, "", large ? TextStyle.Hero : TextStyle.Value, Align);
            temperature = readout.Value;
            condition = readout.Caption;

            if (side == null) side = Ui.Column(row, 0f, Anchor);
            HudUi.Layout(side, flexWidth: 0f);
            // Tags only where they hold as many figures as plain lines would.
            bool tags = height >= MaxDetails * TagHeight + (MaxDetails - 1) * RowGap;
            if (tags) side.GetComponent<VerticalLayoutGroup>().spacing = RowGap;
            int count = tags ? MaxDetails : Mathf.Clamp(Mathf.FloorToInt(height / line), 1, MaxDetails);
            BuildDetails(side, count, tags, Align);
        }

        float TagHeight { get { return (Ui.FontSize(TextStyle.Small) + Ui.FontSize(TextStyle.Body)) * LineRatio; } }

        void BuildDetails(RectTransform side, int count, bool tags, TextAlignmentOptions align)
        {
            details = new Detail[count];
            for (int i = 0; i < count; i++)
            {
                if (!tags)
                {
                    var label = Ui.Label(side, "", TextStyle.Small, align);
                    details[i] = new Detail { Root = label.gameObject, Value = label };
                    continue;
                }
                var tag = Ui.Tag(side, "", TextStyle.Body, align);
                var tick = tag.Root.Find("Tick").GetComponent<LayoutElement>();
                details[i] = new Detail
                {
                    Root = tag.Root.gameObject, Caption = tag.Caption, Value = tag.Value,
                    Extra = tick.preferredWidth + Ui.Theme.Gap * 0.5f
                };
            }
            if (!tags) rule = BuildRule(side);
        }

        /// <summary>A vertical tick in the gap on the temperature's side of the lines, taking no room.</summary>
        GameObject BuildRule(RectTransform side)
        {
            var tick = Ui.Tick(side, true);
            tick.GetComponent<LayoutElement>().ignoreLayout = true;
            float edge = Ctx.Anchor == SectionAnchor.Right ? 1f : 0f;
            tick.anchorMin = new Vector2(edge, 0f);
            tick.anchorMax = new Vector2(edge, 1f);
            tick.anchoredPosition = new Vector2((edge * 2f - 1f) * Ui.Theme.Gap * 0.5f, 0f);
            tick.sizeDelta = new Vector2(tick.sizeDelta.x, 0f);
            return tick.gameObject;
        }

        /// <summary>A muted line that is also the control for changing the place.</summary>
        TMP_Text PlaceLine(Transform parent)
        {
            var label = Ui.Label(parent, "", TextStyle.Small, Align);
            Ui.Pressable(label, service.AskForPlace);
            HudUi.Layout(label, height: Ui.Theme.ControlHeight);
            return label;
        }

        // ---- Picking a place -------------------------------------------------------------

        void BuildPicker()
        {
            var column = Ui.Column(Root, RowGap, Anchor);
            if (service.IsSearching || service.SearchMessage != null)
            {
                Ui.Label(column, service.IsSearching ? "Searching..." : service.SearchMessage, TextStyle.Small, Align);
                var buttons = Ui.Row(column, Ui.Theme.Gap, Anchor);
                if (!service.IsSearching) Ui.Button(buttons, "Search again", service.AskForPlace);
                Ui.Button(buttons, "Cancel", ClosePicker);
                return;
            }

            // The strip is wide and short, so it takes two to a row. One cell is kept for Cancel.
            int across = Strip ? 2 : 1;
            float rowHeight = Ui.Theme.ControlHeight + RowGap;
            int rows = Mathf.FloorToInt((Ctx.ContentSize.y + RowGap) / rowHeight);
            int count = Mathf.Clamp(rows * across - 1, 1, service.Results.Count);
            float width = (Ctx.ContentSize.x - (across - 1) * Ui.Theme.Gap) / across;

            Transform row = column;
            for (int i = 0; i <= count; i++)
            {
                if (across > 1 && i % across == 0) row = Ui.Row(column, Ui.Theme.Gap, Anchor);
                if (i < count) AddResult(row, service.Results[i], width);
                else Share(Ui.Button(row, "Cancel", ClosePicker), width);
            }
        }

        void AddResult(Transform parent, PlaceResult result, float width)
        {
            var button = Ui.Button(parent, result.Name, () =>
            {
                service.ChoosePlace(result);
                Rebuild();
            });
            Share(button, width);

            // The fullest name that fits whole.
            var label = button.GetComponentInChildren<TMP_Text>();
            float room = width - 2f * Ui.Theme.Gap;
            foreach (var name in new[] { result.DisplayName, Join(result.Name, result.Country), Join(result.Name, result.Region) })
            {
                if (label.GetPreferredValues(name).x > room) continue;
                label.text = name;
                break;
            }
        }

        static void Share(Component button, float width)
        {
            var layout = HudUi.Layout(button, flexWidth: 0f);
            layout.minWidth = layout.preferredWidth = width;
        }

        static string Join(string name, string part)
        {
            return string.IsNullOrWhiteSpace(part) ? name : name + ", " + part;
        }

        void ClosePicker()
        {
            service.ClosePicker();
            Rebuild();
        }

        // ---- Refreshing ------------------------------------------------------------------

        public override void Tick(HudTime now)
        {
            if (builtSearch != service.SearchVersion || builtLocation != service.Settings.HasLocation
                || builtReport != (service.Report != null)) Rebuild();
            else Refresh(now);
        }

        void Refresh(HudTime now)
        {
            if (service.PickerOpen || !builtLocation) return;

            var report = service.Report;
            long fetched = report != null ? report.FetchedUtcMs : 0L;
            long minute = now.UtcMs / 60000;    // covers the age text and hours passing
            if (minute == shownMinute && fetched == shownFetched && service.LastError == shownError
                && service.IsFetching == shownFetching && service.Settings.PlaceName == shownPlace) return;
            shownMinute = minute;
            shownFetched = fetched;
            shownError = service.LastError;
            shownFetching = service.IsFetching;
            shownPlace = service.Settings.PlaceName;

            if (report == null)
            {
                message.text = shownFetching || shownError == null ? "Loading weather..." : shownError;
                return;
            }

            place.text = ShortName(shownPlace);
            temperature.text = WeatherApi.FormatTemperature(report.Temperature, report.Unit);
            condition.text = WeatherCodes.Describe(report.Code);
            ShowDetails(report, now);
        }

        /// <summary>The lesser figures, most important first. Any that would be cut off are left out.</summary>
        void ShowDetails(WeatherReport report, HudTime now)
        {
            float room = Ctx.ContentSize.x - Ui.Theme.Gap;
            float main = WidthOf(temperature);
            if (Strip) room -= main + WidthOf(condition) + Ui.Theme.Gap;
            else room -= Mathf.Max(main, WidthOf(condition));

            int used = 0;
            if (shownError != null || now.UtcMs - report.FetchedUtcMs > WeatherApi.RefreshIntervalMs)
            {
                string age = WeatherApi.FormatAge(report.FetchedUtcMs, now.UtcMs);
                AddDetail(ref used, "Updated", age, "Updated " + age, room);
            }
            string high = Degrees(report.High, report.Unit), low = Degrees(report.Low, report.Unit);
            AddDetail(ref used, "H / L", high + " / " + low, "H " + high + "  L " + low, room);
            string wind = Math.Round(report.WindSpeed) + " km/h";
            AddDetail(ref used, "Wind", wind, "Wind " + wind, room);
            foreach (var hour in report.NextHours)
            {
                if (hour.TimeUtcMs <= now.UtcMs) continue;    // an old cache holds past hours
                string rain = hour.PrecipitationChance + "%";
                AddDetail(ref used, "Rain", rain, "Rain " + rain, room);
                break;
            }
            for (int i = used; i < details.Length; i++) details[i].Root.SetActive(false);
            if (rule != null) rule.SetActive(used > 0);
        }

        /// <summary>Fills the next slot, if there is one and the figure fits it whole.</summary>
        void AddDetail(ref int used, string caption, string value, string line, float room)
        {
            if (used >= details.Length) return;
            var detail = details[used];
            bool tag = detail.Caption != null;
            string text = tag ? value : line;
            float width = detail.Value.GetPreferredValues(text).x;
            if (tag) width = Mathf.Max(width, detail.Caption.GetPreferredValues(caption).x) + detail.Extra;
            if (width > room) return;
            if (tag) detail.Caption.text = caption;
            detail.Value.text = text;
            detail.Root.SetActive(true);
            used++;
        }

        static float WidthOf(TMP_Text label) { return label.GetPreferredValues(label.text).x; }

        /// <summary>A temperature without its unit letter, for the secondary figures.</summary>
        static string Degrees(double value, TemperatureUnit unit)
        {
            return WeatherApi.FormatTemperature(value, unit).TrimEnd('C', 'F');
        }

        static string ShortName(string placeName)
        {
            if (string.IsNullOrEmpty(placeName)) return "Change place";
            int comma = placeName.IndexOf(',');
            return comma > 0 ? placeName.Substring(0, comma).Trim() : placeName;
        }
    }
}
