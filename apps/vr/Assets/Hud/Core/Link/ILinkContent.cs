namespace Hud.Core
{
    /// <summary>
    /// The HUD as the sync engine sees it: what there is, and how to put an arriving document in place.
    /// Every value has been validated already. A method that returns a bool says false when nothing was
    /// changed because it could not be saved.
    /// </summary>
    public interface ILinkContent
    {
        /// <summary>The present content. <see cref="HudContent.PictureOf"/> may be left unset.</summary>
        HudContent Content { get; }

        /// <summary>Metadata of a scan's picture file, or null. May read the file.</summary>
        ScanPictureInfo PictureOf(ScanEntry entry);

        bool SaveProfile(Profile profile);

        /// <summary>The arriving body is the shipped arrangement, so no copy of the wearer's is kept.</summary>
        bool ResetProfile(string id);

        /// <summary>Also chooses another active profile if it was this one.</summary>
        bool DeleteProfile(string id);

        /// <summary>
        /// The list as stored, null if it cannot be stored. Its name is as sent, so it may clash until the
        /// caller has run <see cref="NotesBook.MakeNamesUnique"/>.
        /// </summary>
        NoteList ApplyNotes(NoteList list);
        bool DeleteNotes(string id);

        void ApplyTimer(TimerState timer);
        void ApplyWeather(WeatherSettings weather);

        /// <summary>False if there is no such profile to make active; the rest is applied then too.</summary>
        bool ApplyPrefs(PrefsBody prefs);

        bool ApplyScan(ScanEntry entry);
        bool DeleteScan(string id);

        /// <summary>
        /// After the last document of a message: saves what <see cref="ApplyScan"/> and
        /// <see cref="DeleteScan"/> changed, all at once, and redraws once if anything needs it. False if
        /// that save failed; the message's scan changes have been taken back then.
        /// </summary>
        bool EndMessage();
    }
}
