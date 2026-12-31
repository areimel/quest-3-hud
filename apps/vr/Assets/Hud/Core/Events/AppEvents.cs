namespace Hud.Core
{
    /// <summary>The app has started; the header of a session.</summary>
    public readonly struct AppStarted : IHudEvent
    {
        public readonly string Version;
        public readonly bool Dev;
        public readonly string Device;
        public readonly string Os;
        public readonly string Model;
        public readonly int Layers;
        public readonly double Ms;

        public AppStarted(string version, bool dev, string device, string os, string model, int layers, double ms)
        {
            Version = version;
            Dev = dev;
            Device = device;
            Os = os;
            Model = model;
            Layers = layers;
            Ms = ms;
        }

        public string Name => "app.started";

        public void Describe(LogFields into)
        {
            into.Name("version", Version);
            into.Flag("dev", Dev);
            into.Name("device", Device);
            into.Name("os", Os);
            into.Name("model", Model);
            into.Num("layers", Layers);
            into.Num("ms", Ms);
        }
    }

    /// <summary>The app was paused or resumed.</summary>
    public readonly struct AppPaused : IHudEvent
    {
        public readonly bool Paused;

        public AppPaused(bool paused)
        {
            Paused = paused;
        }

        public string Name => "app.paused";

        public void Describe(LogFields into) => into.Flag("paused", Paused);
    }

    /// <summary>The HUD was built again from a profile and a theme.</summary>
    public readonly struct AppRebuilt : IHudEvent
    {
        public readonly string Profile;
        public readonly string Theme;
        public readonly bool Animated;
        public readonly bool ThemeChanged;

        public AppRebuilt(string profile, string theme, bool animated, bool themeChanged)
        {
            Profile = profile;
            Theme = theme;
            Animated = animated;
            ThemeChanged = themeChanged;
        }

        public string Name => "app.rebuilt";

        public void Describe(LogFields into)
        {
            into.Id("profile", Profile);
            into.Id("theme", Theme);
            into.Flag("animated", Animated);
            into.Flag("themeChanged", ThemeChanged);
        }
    }

    /// <summary>Another profile became the current one.</summary>
    public readonly struct ProfileChanged : IHudEvent
    {
        public readonly string Profile;

        public ProfileChanged(string profile)
        {
            Profile = profile;
        }

        public string Name => "app.profile";

        public void Describe(LogFields into) => into.Id("profile", Profile);
    }

    /// <summary>Something could not be saved: "state" or "profile".</summary>
    public readonly struct SaveFailed : IHudEvent
    {
        public readonly string What;

        public SaveFailed(string what)
        {
            What = what;
        }

        public string Name => "app.save-failed";

        public void Describe(LogFields into) => into.Name("what", What);
    }

    /// <summary>A button was pressed.</summary>
    public readonly struct ButtonPressed : IHudEvent
    {
        public readonly string Button;

        public ButtonPressed(string button)
        {
            Button = button;
        }

        public string Name => "input.button";

        public void Describe(LogFields into) => into.Name("button", Button);
    }

    /// <summary>Edit mode was turned on or off.</summary>
    public readonly struct EditModeChanged : IHudEvent
    {
        public readonly bool On;

        public EditModeChanged(bool on)
        {
            On = on;
        }

        public string Name => "edit.changed";

        public void Describe(LogFields into) => into.Flag("on", On);
    }

    /// <summary>An alert was raised. Its text is not recorded.</summary>
    public readonly struct AlertRaised : IHudEvent
    {
        public readonly bool Urgent;

        public AlertRaised(bool urgent)
        {
            Urgent = urgent;
        }

        public string Name => "alert.raised";

        public void Describe(LogFields into) => into.Flag("urgent", Urgent);
    }

    /// <summary>An alert was acknowledged. Its text is not recorded.</summary>
    public readonly struct AlertAcknowledged : IHudEvent
    {
        public readonly bool Urgent;

        public AlertAcknowledged(bool urgent)
        {
            Urgent = urgent;
        }

        public string Name => "alert.acknowledged";

        public void Describe(LogFields into) => into.Flag("urgent", Urgent);
    }

    /// <summary>A widget threw and was stopped.</summary>
    public readonly struct WidgetFailed : IHudEvent
    {
        public readonly string Widget;

        public WidgetFailed(string widget)
        {
            Widget = widget;
        }

        public string Name => "widget.failed";

        public void Describe(LogFields into) => into.Id("widget", Widget);
    }
}
