using System;
using System.Collections.Generic;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Hud.Core
{
    /// <summary>
    /// Reads a QR code from an RGBA32 camera frame. An instance keeps its grey buffer between calls,
    /// so it serves one decode at a time; it may run on a worker thread.
    /// </summary>
    public sealed class QrDecoder
    {
        readonly QRCodeReader reader = new QRCodeReader();
        readonly Dictionary<DecodeHintType, object> hints =
            new Dictionary<DecodeHintType, object> { { DecodeHintType.TRY_HARDER, true } };

        GreyImage grey;

        /// <summary>One-off form of <see cref="Read"/>. Keep an instance to decode frame after frame.</summary>
        public static string Decode(byte[] rgba, int width, int height, bool bottomUp)
        {
            return new QrDecoder().Read(rgba, width, height, bottomUp);
        }

        /// <summary>The code's text, or null when there is none or the frame is unusable.</summary>
        /// <param name="bottomUp">True when the first row is the bottom one, as in a Unity texture.</param>
        public string Read(byte[] rgba, int width, int height, bool bottomUp)
        {
            if (rgba == null || width <= 0 || height <= 0 || rgba.Length != 4L * width * height) return null;

            if (grey == null || grey.Width != width || grey.Height != height) grey = new GreyImage(width, height);
            grey.Fill(rgba, bottomUp);

            try
            {
                Result result = reader.decode(new BinaryBitmap(new HybridBinarizer(grey)), hints);
                return result == null ? null : result.Text;
            }
            catch (Exception)
            {
                // ZXing also reports "nothing readable here" by throwing, and not only ReaderException.
                return null;
            }
        }

        /// <summary>
        /// A luminance source that is written in place. ZXing's RGBLuminanceSource copies what it is
        /// given into a new array, which would be over a megabyte for every camera frame.
        /// </summary>
        sealed class GreyImage : BaseLuminanceSource
        {
            public GreyImage(int width, int height) : base(width, height) { }

            public void Fill(byte[] rgba, bool bottomUp)
            {
                for (int y = 0; y < Height; y++)
                {
                    int from = (bottomUp ? Height - 1 - y : y) * Width * 4;
                    int to = y * Width;
                    for (int x = 0; x < Width; x++, from += 4)
                        luminances[to + x] = (byte)((77 * rgba[from] + 150 * rgba[from + 1] + 29 * rgba[from + 2]) >> 8);
                }
            }

            protected override LuminanceSource CreateLuminanceSource(byte[] newLuminances, int width, int height)
            {
                var copy = new GreyImage(width, height);
                Buffer.BlockCopy(newLuminances, 0, copy.luminances, 0, width * height);
                return copy;
            }
        }
    }
}
