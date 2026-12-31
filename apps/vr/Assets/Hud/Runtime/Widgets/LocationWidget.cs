using Hud.Core;
using TMPro;

namespace Hud
{
    /// <summary>Where the paired phone is: coordinates, altitude and how sure it is.</summary>
    public sealed class LocationWidget : PhoneReadingsWidget
    {
        TMP_Text latitude, longitude, coordinates, altitude;    // a strip has one line of coordinates

        protected override void BuildReadings()
        {
            latitude = longitude = coordinates = null;
            if (Ctx.Size == SlotSize.Strip)
            {
                var strip = Ui.Column(Root, 0f, Anchor);
                coordinates = ValueLabel(strip, "coordinates", TextStyle.Body);
                altitude = ValueLabel(strip, "altitude", TextStyle.Small);
                return;
            }
            var column = Ui.Column(Root, Ui.Theme.Gap, Anchor);
            var pair = Ui.Column(column, 0f, Anchor);
            latitude = ValueLabel(pair, "latitude", TextStyle.Body);
            longitude = ValueLabel(pair, "longitude", TextStyle.Body);
            altitude = ValueLabel(column, "altitude", TextStyle.Small);
        }

        protected override void Show(PhoneSnapshot latest, HudTime now)
        {
            var location = PhoneMonitor.IsFixOld(latest.Location, now.UtcMs) ? null : latest.Location;
            if (coordinates != null) coordinates.text = PhoneFormat.Coordinates(location);
            else
            {
                latitude.text = PhoneFormat.Latitude(location != null ? location.Lat : null);
                longitude.text = PhoneFormat.Longitude(location != null ? location.Lon : null);
            }
            altitude.text = PhoneFormat.AltitudeLine(location);
        }
    }
}
