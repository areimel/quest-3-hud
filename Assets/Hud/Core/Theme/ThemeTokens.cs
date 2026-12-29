namespace Hud.Core
{
    public enum CornerStyle { Rounded, Notched, Square }
    public enum EnterMotion { Fade, Sequence, Glitch, TypeOn }

    /// <summary>
    /// Every visual decision a theme makes. Widgets read these through the UI kit and never hard-code
    /// colours, fonts or timings. One JSON file per theme in Resources/hud/themes.
    /// </summary>
    public sealed class ThemeTokens
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";

        // Colours as #RRGGBB or #RRGGBBAA.
        public string Primary { get; set; } = "#63D8FF";
        public string Accent { get; set; } = "#EAF8FF";
        public string Backplate { get; set; } = "#0B1C2C";
        public string Alert { get; set; } = "#FF5448";
        public string Text { get; set; } = "#EAF8FF";
        public string Muted { get; set; } = "#7FA6BC";

        /// <summary>Font resource names under Resources/hud/fonts (without extension).</summary>
        public string Font { get; set; } = "";
        public string FontBold { get; set; } = "";
        /// <summary>Multiplier on all text sizes, to even out fonts that run large or small.</summary>
        public float FontScale { get; set; } = 1f;
        public bool UppercaseTitles { get; set; } = true;
        public float TitleSpacing { get; set; } = 6f;

        public float BackplateOpacity { get; set; } = 0.8f;
        public float StrokeWidth { get; set; } = 1.5f;
        public CornerStyle Corner { get; set; } = CornerStyle.Rounded;
        public float CornerRadius { get; set; } = 10f;
        /// <summary>Number of segments in bars; 0 draws a continuous bar.</summary>
        public int BarSegments { get; set; } = 10;

        public EnterMotion Enter { get; set; } = EnterMotion.Fade;
        public float EnterSeconds { get; set; } = 0.35f;
        /// <summary>Delay between widgets appearing, for a staggered start.</summary>
        public float EnterStaggerSeconds { get; set; } = 0.06f;

        public void Clamp()
        {
            BackplateOpacity = FollowMath.Clamp(BackplateOpacity, 0.3f, 1f);
            StrokeWidth = FollowMath.Clamp(StrokeWidth, 0f, 6f);
            CornerRadius = FollowMath.Clamp(CornerRadius, 0f, 30f);
            FontScale = FollowMath.Clamp(FontScale, 0.7f, 1.4f);
            EnterSeconds = FollowMath.Clamp(EnterSeconds, 0f, 2f);
            EnterStaggerSeconds = FollowMath.Clamp(EnterStaggerSeconds, 0f, 0.5f);
            if (BarSegments < 0) BarSegments = 0;
            if (BarSegments > 40) BarSegments = 40;
        }
    }

    public static class HexColor
    {
        /// <summary>Parses #RGB, #RRGGBB or #RRGGBBAA into 0..1 channels. Returns false on bad input.</summary>
        public static bool TryParse(string hex, out float r, out float g, out float b, out float a)
        {
            r = g = b = 0f; a = 1f;
            if (string.IsNullOrEmpty(hex)) return false;
            string h = hex.Trim();
            if (h.StartsWith("#")) h = h.Substring(1);
            if (h.Length == 3) h = new string(new[] { h[0], h[0], h[1], h[1], h[2], h[2] });
            if (h.Length != 6 && h.Length != 8) return false;
            int[] v = new int[4]; v[3] = 255;
            for (int i = 0; i < h.Length / 2; i++)
            {
                int hi = Nibble(h[i * 2]), lo = Nibble(h[i * 2 + 1]);
                if (hi < 0 || lo < 0) return false;
                v[i] = hi * 16 + lo;
            }
            r = v[0] / 255f; g = v[1] / 255f; b = v[2] / 255f; a = v[3] / 255f;
            return true;
        }

        static int Nibble(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }
    }
}
