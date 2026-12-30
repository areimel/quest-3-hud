namespace Hud.Core
{
    /// <summary>
    /// Content and preferences shared by every profile (PRD section 6.5). Switching, resetting or
    /// deleting a profile never touches this.
    /// </summary>
    public sealed class AppState
    {
        public const int CurrentVersion = 1;
        public const float MinBrightness = 0.3f, MaxBrightness = 1f, DefaultBrightness = 1f;
        public int Version { get; set; } = CurrentVersion;

        public string ActiveProfileId { get; set; } = "workbench";
        public bool Use24Hour { get; set; } = true;
        /// <summary>The head yaw the wearer chose as "north" for the heading strip.</summary>
        public float NorthYawDegrees { get; set; }
        /// <summary>Global brightness multiplier applied to every theme, 0.3 to 1.</summary>
        public float Brightness { get; set; } = DefaultBrightness;
        /// <summary>Turns off glitch and flash effects for wearers who find them uncomfortable.</summary>
        public bool EffectsEnabled { get; set; } = true;
        public bool SoundEnabled { get; set; } = true;
        /// <summary>Darkens the patch behind text so it stays legible over a bright room.</summary>
        public bool BrightRoom { get; set; }
        public VisorSettings Visor { get; set; } = new VisorSettings();
        public ScanSettings Scan { get; set; } = new ScanSettings();

        public TimerState Timer { get; set; } = new TimerState();
        public NotesBook Notes { get; set; } = NotesBook.CreateDefault();
        public WeatherSettings Weather { get; set; } = new WeatherSettings();
        public WeatherReport WeatherCache { get; set; }

        public void Normalise()
        {
            Version = CurrentVersion;
            if (string.IsNullOrEmpty(ActiveProfileId)) ActiveProfileId = "workbench";
            Brightness = FollowMath.Clamp(Brightness, MinBrightness, MaxBrightness);
            if (Timer == null) Timer = new TimerState();
            if (Notes == null) Notes = NotesBook.CreateDefault();
            Notes.AssignIds();
            if (Notes.Lists.Count == 0) Notes = NotesBook.CreateDefault();
            if (Weather == null) Weather = new WeatherSettings();
            if (Visor == null) Visor = new VisorSettings();
            Visor.Clamp();
            if (Scan == null) Scan = new ScanSettings();
            Scan.Normalise();
        }
    }
}
