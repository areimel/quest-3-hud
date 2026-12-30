using System;
using Hud.Core;
using NUnit.Framework;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Hud.Tests
{
    public class QrDecoderTests
    {
        const string Payload =
            "q3hud://pair?v=1&h=192.168.1.20&p=47800&i=pc_0123456789abcdef&n=Workbench-PC&s=AAAAAAAAAAAAAAAAAAAAAA";

        const byte White = 255;
        const byte MidGrey = 128;

        /// <summary>One pixel per module, with the writer's white quiet zone around it.</summary>
        static BitMatrix Code()
        {
            return new QRCodeWriter().encode(Payload, BarcodeFormat.QR_CODE, 0, 0);
        }

        /// <summary>A top-down RGBA32 frame of one grey, with the code (if any) painted into it.</summary>
        static byte[] Frame(int width, int height, byte background, BitMatrix code = null,
            int left = 0, int top = 0, int scale = 1)
        {
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    byte value = background;
                    int u = x - left, v = y - top;
                    if (code != null && u >= 0 && v >= 0 && u < code.Width * scale && v < code.Height * scale)
                        value = code[u / scale, v / scale] ? (byte)0 : White;

                    int at = (y * width + x) * 4;
                    rgba[at] = rgba[at + 1] = rgba[at + 2] = value;
                    rgba[at + 3] = 255;
                }
            return rgba;
        }

        static byte[] FullFrame(out int size)
        {
            BitMatrix code = Code();
            size = code.Width * 6;
            return Frame(size, size, White, code, 0, 0, 6);
        }

        static byte[] FlipRows(byte[] rgba, int width, int height)
        {
            var flipped = new byte[rgba.Length];
            int row = width * 4;
            for (int y = 0; y < height; y++)
                Buffer.BlockCopy(rgba, y * row, flipped, (height - 1 - y) * row, row);
            return flipped;
        }

        [Test]
        public void ReadsATopDownFrame()
        {
            int size;
            byte[] frame = FullFrame(out size);

            Assert.AreEqual(Payload, QrDecoder.Decode(frame, size, size, false));
        }

        [Test]
        public void ReadsABottomUpFrame()
        {
            int size;
            byte[] frame = FlipRows(FullFrame(out size), size, size);

            Assert.AreEqual(Payload, QrDecoder.Decode(frame, size, size, true));
        }

        [Test]
        public void NeverMisreadsAMirroredFrame()
        {
            int size;
            byte[] frame = FlipRows(FullFrame(out size), size, size);

            string read = QrDecoder.Decode(frame, size, size, false);

            Assert.That(read, Is.Null.Or.EqualTo(Payload));
        }

        [Test]
        public void ReadsASmallCodeOffCentreInACameraFrame()
        {
            BitMatrix code = Code();
            int scale = 200 / (code.Width - 8); // about 200 px of code, not counting the quiet zone
            byte[] frame = Frame(1280, 960, MidGrey, code, 820, 130, scale);

            Assert.AreEqual(Payload, QrDecoder.Decode(frame, 1280, 960, false));
        }

        [Test]
        public void FindsNothingInAFrameWithoutACode()
        {
            Assert.IsNull(QrDecoder.Decode(Frame(320, 240, MidGrey), 320, 240, true));
        }

        [Test]
        public void RefusesABufferOfTheWrongLength()
        {
            Assert.IsNull(QrDecoder.Decode(new byte[320 * 240 * 4 - 1], 320, 240, true));
            Assert.IsNull(QrDecoder.Decode(null, 320, 240, true));
        }

        [Test]
        public void ReadsAgainWithTheSameBuffer()
        {
            int size;
            byte[] frame = FullFrame(out size);
            var decoder = new QrDecoder();

            Assert.AreEqual(Payload, decoder.Read(frame, size, size, false));
            Assert.AreEqual(Payload, decoder.Read(FlipRows(frame, size, size), size, size, true));
        }
    }
}
