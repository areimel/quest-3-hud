namespace Hud.Core
{
    public enum WeatherIcon
    {
        Clear, ClearNight, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Snow, Showers, Thunder, Unknown
    }

    /// <summary>WMO weather interpretation codes as used by Open-Meteo.</summary>
    public static class WeatherCodes
    {
        /// <summary>Short label that fits a corner widget.</summary>
        public static string Describe(int wmoCode)
        {
            switch (wmoCode)
            {
                case 0: return "Clear";
                case 1: return "Mostly clear";
                case 2: return "Partly cloudy";
                case 3: return "Overcast";
                case 45:
                case 48: return "Fog";
                case 51:
                case 53:
                case 55: return "Drizzle";
                case 56:
                case 57: return "Icy drizzle";
                case 61:
                case 63: return "Rain";
                case 65: return "Heavy rain";
                case 66:
                case 67: return "Freezing rain";
                case 71:
                case 73: return "Snow";
                case 75: return "Heavy snow";
                case 77: return "Snow grains";
                case 80:
                case 81: return "Showers";
                case 82: return "Heavy showers";
                case 85:
                case 86: return "Snow showers";
                case 95:
                case 97: return "Thunderstorm";
                case 96:
                case 99: return "Hail storm";
                default: return "Unknown";
            }
        }

        /// <summary>Icon for a code. Only clear skies have a separate night icon.</summary>
        public static WeatherIcon Icon(int wmoCode, bool isDay)
        {
            switch (wmoCode)
            {
                case 0:
                case 1: return isDay ? WeatherIcon.Clear : WeatherIcon.ClearNight;
                case 2: return WeatherIcon.PartlyCloudy;
                case 3: return WeatherIcon.Cloudy;
                case 45:
                case 48: return WeatherIcon.Fog;
                case 51:
                case 53:
                case 55:
                case 56:
                case 57: return WeatherIcon.Drizzle;
                case 61:
                case 63:
                case 65:
                case 66:
                case 67: return WeatherIcon.Rain;
                case 71:
                case 73:
                case 75:
                case 77:
                case 85:
                case 86: return WeatherIcon.Snow;
                case 80:
                case 81:
                case 82: return WeatherIcon.Showers;
                case 95:
                case 96:
                case 97:
                case 99: return WeatherIcon.Thunder;
                default: return WeatherIcon.Unknown;
            }
        }
    }
}
