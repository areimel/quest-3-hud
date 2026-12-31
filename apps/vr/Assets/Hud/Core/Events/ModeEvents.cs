namespace Hud.Core
{
    /// <summary>The current mode changed.</summary>
    public readonly struct ModeChanged : IHudEvent
    {
        public readonly string From;
        public readonly string To;

        public ModeChanged(string from, string to)
        {
            From = from;
            To = to;
        }

        public string Name => "mode.changed";

        public void Describe(LogFields into)
        {
            into.Id("from", From);
            into.Id("to", To);
        }
    }

    /// <summary>A mode was suspended or resumed, and whether edit mode or an alert was up.</summary>
    public readonly struct ModeSuspended : IHudEvent
    {
        public readonly string Mode;
        public readonly bool Suspended;
        public readonly bool Edit;
        public readonly bool Alert;

        public ModeSuspended(string mode, bool suspended, bool edit, bool alert)
        {
            Mode = mode;
            Suspended = suspended;
            Edit = edit;
            Alert = alert;
        }

        public string Name => "mode.suspended";

        public void Describe(LogFields into)
        {
            into.Id("mode", Mode);
            into.Flag("suspended", Suspended);
            into.Flag("edit", Edit);
            into.Flag("alert", Alert);
        }
    }

    /// <summary>A mode threw. The error is the exception's type name only.</summary>
    public readonly struct ModeFailed : IHudEvent
    {
        public readonly string Mode;
        public readonly string Error;

        public ModeFailed(string mode, string error)
        {
            Mode = mode;
            Error = error;
        }

        public string Name => "mode.failed";

        public void Describe(LogFields into)
        {
            into.Id("mode", Mode);
            into.Name("error", Error);
        }
    }
}
