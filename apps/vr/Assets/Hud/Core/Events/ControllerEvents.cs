namespace Hud.Core
{
    // The alignment diagnostic's poses, all in tracking space: metres and quaternions. One moment is
    // split over three events because one holds at most LogFields.MaxFields values.

    /// <summary>One controller's grip pose.</summary>
    public readonly struct ControllerPoses : IHudEvent
    {
        public readonly bool Left;
        /// <summary>The Input System's InputTrackingState bits.</summary>
        public readonly int Tracking;
        public readonly float X, Y, Z, Qx, Qy, Qz, Qw;

        public ControllerPoses(bool left, int tracking, float x, float y, float z, float qx, float qy, float qz, float qw)
        {
            Left = left;
            Tracking = tracking;
            X = x; Y = y; Z = z;
            Qx = qx; Qy = qy; Qz = qz; Qw = qw;
        }

        public string Name => "controller.poses";

        public void Describe(LogFields into)
        {
            into.Flag("left", Left);
            into.Num("tracking", Tracking);
            into.Num("x", X).Num("y", Y).Num("z", Z);
            into.Num("qx", Qx).Num("qy", Qy).Num("qz", Qz).Num("qw", Qw);
        }
    }

    /// <summary>The same controller's aim pose, logged with its grip pose.</summary>
    public readonly struct ControllerAim : IHudEvent
    {
        public readonly bool Left;
        public readonly float X, Y, Z, Qx, Qy, Qz, Qw;

        public ControllerAim(bool left, float x, float y, float z, float qx, float qy, float qz, float qw)
        {
            Left = left;
            X = x; Y = y; Z = z;
            Qx = qx; Qy = qy; Qz = qz; Qw = qw;
        }

        public string Name => "controller.aim";

        public void Describe(LogFields into)
        {
            into.Flag("left", Left);
            into.Num("x", X).Num("y", Y).Num("z", Z);
            into.Num("qx", Qx).Num("qy", Qy).Num("qz", Qz).Num("qw", Qw);
        }
    }

    /// <summary>The head's pose at the same moment.</summary>
    public readonly struct ControllerHead : IHudEvent
    {
        public readonly float X, Y, Z, Qx, Qy, Qz, Qw;

        public ControllerHead(float x, float y, float z, float qx, float qy, float qz, float qw)
        {
            X = x; Y = y; Z = z;
            Qx = qx; Qy = qy; Qz = qz; Qw = qw;
        }

        public string Name => "controller.head";

        public void Describe(LogFields into)
        {
            into.Num("x", X).Num("y", Y).Num("z", Z);
            into.Num("qx", Qx).Num("qy", Qy).Num("qz", Qz).Num("qw", Qw);
        }
    }
}
