namespace Hud.Core
{
    /// <summary>
    /// Limits that only documents on the link have; the rest belong to the types they limit. Checked
    /// against the contract's <c>addedByLink</c> block.
    /// </summary>
    public static class LinkLimits
    {
        public const int MaxTimerLabelLength = 40;
        public const long MaxTimerMs = 86400000;
        public const int MaxPlaceNameLength = 120;
        public const int MaxScanLabelLength = 80;
        public const double MaxScanDistanceMetres = 1000;
        public const int MaxProfileNameLength = 64;
        public const int MaxGroups = 32;
        public const int MaxGroupWidgets = 8;
        public const int MaxOptions = 16;
        public const int MaxOptionKeyLength = 32;
        public const int MaxOptionValueLength = 80;
        public const int MaxGroupIdLength = 64;
        public const int MaxSectionNameLength = 64;
        public const int MaxWidgetIdLength = 32;
    }
}
