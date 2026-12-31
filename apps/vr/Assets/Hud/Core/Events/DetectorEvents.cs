namespace Hud.Core
{
    /// <summary>One detector pass and its top two boxes. A box with a null label is absent.</summary>
    public readonly struct DetectorResult : IHudEvent
    {
        public readonly int Id;
        public readonly int Boxes;
        public readonly float PassMs;
        public readonly string L0;
        public readonly float C0;
        public readonly float X0;
        public readonly float Y0;
        public readonly string L1;
        public readonly float C1;
        public readonly float X1;
        public readonly float Y1;

        public DetectorResult(int id, int boxes, float passMs,
            string label0, float confidence0, float x0, float y0,
            string label1, float confidence1, float x1, float y1)
        {
            Id = id;
            Boxes = boxes;
            PassMs = passMs;
            L0 = label0;
            C0 = confidence0;
            X0 = x0;
            Y0 = y0;
            L1 = label1;
            C1 = confidence1;
            X1 = x1;
            Y1 = y1;
        }

        public string Name => "detector.result";

        public void Describe(LogFields into)
        {
            into.Num("id", Id);
            into.Num("boxes", Boxes);
            into.Num("passMs", PassMs);
            if (L0 != null)
            {
                into.Name("l0", L0);
                into.Num("c0", C0);
                into.Num("x0", X0);
                into.Num("y0", Y0);
            }

            if (L1 != null)
            {
                into.Name("l1", L1);
                into.Num("c1", C1);
                into.Num("x1", X1);
                into.Num("y1", Y1);
            }
        }
    }

    /// <summary>How fast the detector and the frames ran over the last few seconds.</summary>
    public readonly struct DetectorSpeedSummary : IHudEvent
    {
        public readonly float PerSecond;
        public readonly float FrameMs;
        public readonly float WorstMs;
        public readonly int LongFrames;
        public readonly int Layers;
        public readonly double Ms;

        public DetectorSpeedSummary(float perSecond, float frameMs, float worstMs, int longFrames, int layers, double ms)
        {
            PerSecond = perSecond;
            FrameMs = frameMs;
            WorstMs = worstMs;
            LongFrames = longFrames;
            Layers = layers;
            Ms = ms;
        }

        public string Name => "detector.speed";

        public void Describe(LogFields into)
        {
            into.Num("perSecond", PerSecond);
            into.Num("frameMs", FrameMs);
            into.Num("worstMs", WorstMs);
            into.Num("longFrames", LongFrames);
            into.Num("layers", Layers);
            into.Num("ms", Ms);
        }
    }

    /// <summary>The detector's share of each frame changed.</summary>
    public readonly struct DetectorBudgetChanged : IHudEvent
    {
        public readonly int Layers;
        public readonly double Ms;

        public DetectorBudgetChanged(int layers, double ms)
        {
            Layers = layers;
            Ms = ms;
        }

        public string Name => "detector.budget";

        public void Describe(LogFields into)
        {
            into.Num("layers", Layers);
            into.Num("ms", Ms);
        }
    }

    /// <summary>The detector could not do its work.</summary>
    public readonly struct DetectorProblem : IHudEvent
    {
        public readonly string Problem;

        public DetectorProblem(string problem)
        {
            Problem = problem;
        }

        public string Name => "detector.problem";

        public void Describe(LogFields into) => into.Name("problem", Problem);
    }

    /// <summary>The camera was "opened", "restarted", had a "problem" or was "denied".</summary>
    public readonly struct CameraChanged : IHudEvent
    {
        public readonly string State;
        public readonly int Width;
        public readonly int Height;

        public CameraChanged(string state, int width, int height)
        {
            State = state;
            Width = width;
            Height = height;
        }

        public string Name => "camera.changed";

        public void Describe(LogFields into)
        {
            into.Name("state", State);
            into.Num("width", Width);
            into.Num("height", Height);
        }
    }
}
