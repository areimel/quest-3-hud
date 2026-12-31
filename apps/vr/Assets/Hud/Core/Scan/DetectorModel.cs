namespace Hud.Core
{
    /// <summary>
    /// What the object detector needs to know about one network. Each instance is also the key of
    /// the compiled network's cache.
    /// </summary>
    public sealed class DetectorModel
    {
        private const int BoxValues = 4;

        public static readonly DetectorModel YoloxTiny =
            new DetectorModel("hud/scan/detector", 416, 255f, true, 80, true);

        public static readonly DetectorModel Yolo11n =
            new DetectorModel("hud/scan/detector-yolo11n", 416, 1f, false, 80, false);

        /// <summary>The model both visor modes use. Must stay below the models it can name.</summary>
        public static readonly DetectorModel Shared = Yolo11n;

        private DetectorModel(
            string resource, int inputSize, float pixelScale, bool bgr, int classCount, bool yoloxHead)
        {
            Resource = resource;
            InputSize = inputSize;
            PixelScale = pixelScale;
            Bgr = bgr;
            ClassCount = classCount;
            YoloxHead = yoloxHead;
        }

        /// <summary>Path under Resources, without extension.</summary>
        public string Resource { get; }

        /// <summary>Side of the square input, in pixels.</summary>
        public int InputSize { get; }

        /// <summary>What the 0..1 input texture is multiplied by.</summary>
        public float PixelScale { get; }

        /// <summary>True if the network wants blue first.</summary>
        public bool Bgr { get; }

        public int ClassCount { get; }

        /// <summary>
        /// True for a YOLOX output: boxes first, each with objectness, needing
        /// <see cref="Hud.Core.YoloxHead.Expand"/>. False for an output that is already decoded and
        /// laid out channels first.
        /// </summary>
        public bool YoloxHead { get; }

        /// <summary>Both kinds of head predict on the same grids.</summary>
        public int BoxCount => Hud.Core.YoloxHead.BoxCount(InputSize);

        /// <summary>The length of the network's flattened output.</summary>
        public int RawValues => BoxCount * (BoxValues + (YoloxHead ? 1 : 0) + ClassCount);
    }

    /// <summary>How much of a detector pass one frame may do.</summary>
    public struct DetectorBudget
    {
        public int Layers;

        public double Milliseconds;

        public DetectorBudget(int layers, double milliseconds)
        {
            Layers = layers;
            Milliseconds = milliseconds;
        }

        /// <summary>From the lightest to the heaviest.</summary>
        public static readonly DetectorBudget[] Presets =
        {
            new DetectorBudget(12, 2.0),
            new DetectorBudget(24, 4.0),
            new DetectorBudget(48, 6.0)
        };

        /// <summary>The budget in force; the detector reads it on every slice.</summary>
        public static DetectorBudget Shared = Presets[0];
    }
}
