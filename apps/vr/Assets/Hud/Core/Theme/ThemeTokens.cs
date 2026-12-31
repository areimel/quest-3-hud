namespace Hud.Core
{
    public enum CornerStyle { Rounded, Notched, Square }
    public enum EnterMotion { Fade, Sequence, Glitch, TypeOn }
    /// <summary>The one instrument detail beside the brow and sill: a fainter second line, or a degree scale.</summary>
    public enum RailDetail { None, Echo, Scale }
    /// <summary>The helmet frame at the rim of the view.</summary>
    public enum HelmetRim { None, Light, Heavy }
    /// <summary>The side of the solid tab on dialogs.</summary>
    public enum DialogTab { None, Left, Right }
    /// <summary>The fill pattern in dialog title strips.</summary>
    public enum PanelPattern { None, Halftone, Checker }
    public enum TextRole { Caption, Body, Value, Hero }

    /// <summary>
    /// Every visual decision a theme makes. Widgets read these through the UI kit and never hard-code
    /// colours, fonts or timings. One JSON file per theme in Resources/hud/themes.
    /// </summary>
    public sealed class ThemeTokens
    {
        /// <summary>Comfort floor for any text, in canvas units.</summary>
        public const float MinTextSize = 14f;
        const string DefaultGlassTint = "#8FD6D0";

        public string Id { get; set; } = "";
        public string Name { get; set; } = "";

        // Colours as #RRGGBB or #RRGGBBAA.
        public string Primary { get; set; } = "#63D8FF";
        public string Accent { get; set; } = "#EAF8FF";
        /// <summary>Used by dialogs and controls only.</summary>
        public string Backplate { get; set; } = "#0B1C2C";
        public string Alert { get; set; } = "#FF5448";
        public string Text { get; set; } = "#EAF8FF";
        public string Muted { get; set; } = "#7FA6BC";
        /// <summary>Rails, ticks and unlit gauge segments.</summary>
        public string Rail { get; set; } = "#8FD6D0";
        /// <summary>Running or selected things only; a warm contrast to the main hue.</summary>
        public string Live { get; set; } = "#F2B65A";
        /// <summary>The dark glyph outline and the soft patch behind text.</summary>
        public string Halo { get; set; } = "#0E1A1E";

        /// <summary>Font resource names under Resources/hud/fonts (without extension).</summary>
        public string Font { get; set; } = "";
        public string FontBold { get; set; } = "";
        /// <summary>Multiplier on all text sizes, to even out fonts that run large or small.</summary>
        public float FontScale { get; set; } = 1f;
        public bool UppercaseTitles { get; set; } = true;
        public float TitleSpacing { get; set; } = 6f;

        /// <summary>Used by dialogs and controls only.</summary>
        public float BackplateOpacity { get; set; } = 0.8f;
        /// <summary>Used by dialogs and controls only.</summary>
        public float StrokeWidth { get; set; } = 1.5f;
        /// <summary>Used by dialogs and controls only.</summary>
        public CornerStyle Corner { get; set; } = CornerStyle.Rounded;
        /// <summary>Used by dialogs and controls only.</summary>
        public float CornerRadius { get; set; } = 10f;
        /// <summary>Number of segments in bars; 0 draws a continuous bar.</summary>
        public int BarSegments { get; set; } = 10;

        /// <summary>Rail thickness in canvas units (mm at 1 m).</summary>
        public float RailWidth { get; set; } = 1.6f;
        public float RailOpacity { get; set; } = 0.7f;
        /// <summary>Length over which the ends of a rail narrow and fade, in canvas units; 0 cuts them square.</summary>
        public float RailTaper { get; set; } = 40f;
        /// <summary>Width of the breaks between the sections along the brow and sill.</summary>
        public float RailBreak { get; set; } = 12f;
        /// <summary>Moves the breaks right on the brow and left on the sill, for a lopsided frame.</summary>
        public float RailSkew { get; set; } = 0f;
        /// <summary>Share of the rail opacity left beside a section that is empty.</summary>
        public float RailIdle { get; set; } = 0.35f;
        public RailDetail RailDetail { get; set; } = RailDetail.Echo;
        /// <summary>
        /// TextMeshPro outline thickness of the dark halo around body text, as a share of its size.
        /// Larger text gets a smaller share, so the halo is equally thick on the glass.
        /// </summary>
        public float HaloWidth { get; set; } = 0.2f;
        public float HaloOpacity { get; set; } = 0.85f;
        /// <summary>Opacity of the soft dark patch behind text groups.</summary>
        public float PatchOpacity { get; set; } = 0.4f;
        /// <summary>How far the patch reaches beyond the text before it is gone, in canvas units.</summary>
        public float PatchFeather { get; set; } = 34f;
        /// <summary>Patch opacity when the wearer turns on "bright room".</summary>
        public float PatchOpacityBright { get; set; } = 0.8f;
        public float GlowStrength { get; set; } = 0.25f;

        // Visor effects. EffectDials combines these with the wearer's settings.
        /// <summary>Share of the font atlas room the text glow uses.</summary>
        public float GlowReach { get; set; } = 0.6f;
        /// <summary>How far bright pixels add light instead of covering.</summary>
        public float Emission { get; set; } = 0.3f;
        /// <summary>Scanline depth on sprites; text gets a quarter.</summary>
        public float ScanlineStrength { get; set; }
        /// <summary>Canvas units per scanline.</summary>
        public float ScanlinePitch { get; set; } = 4f;
        /// <summary>Noise on sprites and the text glow only.</summary>
        public float Grain { get; set; }
        /// <summary>Pixels of colour split at the rim.</summary>
        public float Fringe { get; set; }
        /// <summary>Brightness surge on an event.</summary>
        public float PulseStrength { get; set; } = 0.3f;
        /// <summary>Canvas units that bands shift during a pulse.</summary>
        public float SliceShift { get; set; }
        /// <summary>Hue of the glass and its smudges.</summary>
        public string GlassTint { get; set; } = DefaultGlassTint;
        /// <summary>Glass tint at the rim.</summary>
        public float GlassOpacity { get; set; } = 0.06f;
        /// <summary>Darkening at the rim.</summary>
        public float GlassVignette { get; set; } = 0.3f;
        /// <summary>Light of the smudges on the glass.</summary>
        public float GlassSmudge { get; set; } = 0.04f;
        public HelmetRim Rim { get; set; } = HelmetRim.None;
        /// <summary>Share of the 24 dust motes.</summary>
        public float MoteDensity { get; set; } = 0.3f;
        public DialogTab DialogTab { get; set; } = DialogTab.Left;
        public PanelPattern PanelPattern { get; set; } = PanelPattern.Halftone;
        public float PatternOpacity { get; set; } = 0.08f;
        /// <summary>How far a bar's core strip is lightened toward the text colour.</summary>
        public float BarCore { get; set; } = 0.6f;
        /// <summary>Gap between bar segments, in canvas units.</summary>
        public float SegmentGap { get; set; } = 1.6f;

        // Type sizes in canvas units, before FontScale. Read them through Size().
        public float SizeCaption { get; set; } = 14f;
        public float SizeBody { get; set; } = 17f;
        public float SizeValue { get; set; } = 26f;
        public float SizeHero { get; set; } = 44f;

        /// <summary>Minimum height of pressable controls.</summary>
        public float ControlHeight { get; set; } = 30f;
        /// <summary>Height of a list row.</summary>
        public float RowHeight { get; set; } = 24f;
        public float Gap { get; set; } = 6f;
        /// <summary>How long a centre alert is held.</summary>
        public float AlertSeconds { get; set; } = 8f;

        /// <summary>
        /// How things appear: the rails draw first, then the readouts resolve. This picks the style
        /// in which the readouts resolve.
        /// </summary>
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

            RailWidth = FollowMath.Clamp(RailWidth, 1f, 4f);
            RailOpacity = FollowMath.Clamp(RailOpacity, 0.2f, 1f);
            RailTaper = FollowMath.Clamp(RailTaper, 0f, 120f);
            RailBreak = FollowMath.Clamp(RailBreak, 4f, 60f);
            RailSkew = FollowMath.Clamp(RailSkew, -60f, 60f);
            RailIdle = FollowMath.Clamp(RailIdle, 0f, 0.6f);
            PatchFeather = FollowMath.Clamp(PatchFeather, 8f, 60f);
            HaloWidth = FollowMath.Clamp(HaloWidth, 0f, 0.4f);
            HaloOpacity = FollowMath.Clamp(HaloOpacity, 0f, 1f);
            PatchOpacity = FollowMath.Clamp(PatchOpacity, 0f, 0.8f);
            PatchOpacityBright = FollowMath.Clamp(PatchOpacityBright, 0.4f, 0.95f);
            GlowStrength = FollowMath.Clamp(GlowStrength, 0f, 1f);
            GlowReach = FollowMath.Clamp(GlowReach, 0f, 1f);
            Emission = FollowMath.Clamp(Emission, 0f, 0.8f);
            ScanlineStrength = FollowMath.Clamp(ScanlineStrength, 0f, 0.4f);
            ScanlinePitch = FollowMath.Clamp(ScanlinePitch, 3f, 10f);
            Grain = FollowMath.Clamp(Grain, 0f, 0.3f);
            Fringe = FollowMath.Clamp(Fringe, 0f, 3f);
            PulseStrength = FollowMath.Clamp(PulseStrength, 0f, 0.5f);
            SliceShift = FollowMath.Clamp(SliceShift, 0f, 12f);
            float r, g, b, a;
            if (!HexColor.TryParse(GlassTint, out r, out g, out b, out a)) GlassTint = DefaultGlassTint;
            GlassOpacity = FollowMath.Clamp(GlassOpacity, 0f, 0.2f);
            GlassVignette = FollowMath.Clamp(GlassVignette, 0f, 0.7f);
            GlassSmudge = FollowMath.Clamp(GlassSmudge, 0f, 0.15f);
            MoteDensity = FollowMath.Clamp(MoteDensity, 0f, 1f);
            PatternOpacity = FollowMath.Clamp(PatternOpacity, 0f, 0.25f);
            BarCore = FollowMath.Clamp(BarCore, 0f, 1f);
            SegmentGap = FollowMath.Clamp(SegmentGap, 0.5f, 4f);
            SizeCaption = FollowMath.Clamp(SizeCaption, MinTextSize, 20f);
            SizeBody = FollowMath.Clamp(SizeBody, MinTextSize, 24f);
            SizeValue = FollowMath.Clamp(SizeValue, 20f, 36f);
            SizeHero = FollowMath.Clamp(SizeHero, 32f, 60f);
            // A small FontScale must not take captions under the floor. 20 still suffices at 0.7.
            if (SizeCaption * FontScale < MinTextSize)
                SizeCaption = FollowMath.Clamp(MinTextSize / FontScale, MinTextSize, 20f);
            ControlHeight = FollowMath.Clamp(ControlHeight, 30f, 44f);
            RowHeight = FollowMath.Clamp(RowHeight, 20f, 36f);
            Gap = FollowMath.Clamp(Gap, 2f, 12f);
            AlertSeconds = FollowMath.Clamp(AlertSeconds, 2f, 30f);
        }

        /// <summary>The size to draw text of a role at: scaled by FontScale, never below the floor.</summary>
        public float Size(TextRole role)
        {
            float size;
            switch (role)
            {
                case TextRole.Caption: size = SizeCaption; break;
                case TextRole.Value: size = SizeValue; break;
                case TextRole.Hero: size = SizeHero; break;
                default: size = SizeBody; break;
            }
            float scaled = size * FontScale;
            return scaled < MinTextSize ? MinTextSize : scaled;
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
