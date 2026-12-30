namespace Hud.Core
{
    /// <summary>
    /// Reads the pixel size a JPEG declares without decoding it, so a small file that would unpack
    /// into a huge texture is refused before anything loads it.
    /// </summary>
    public static class JpegSize
    {
        /// <summary>True if the bytes declare a size, and neither side is zero or longer than the limit.</summary>
        public static bool Fits(byte[] jpeg, int maxSide)
        {
            return TryRead(jpeg, out int width, out int height)
                && width > 0 && height > 0 && width <= maxSide && height <= maxSide;
        }

        /// <summary>Finds the first frame header (a start-of-frame marker) and reads its size.</summary>
        public static bool TryRead(byte[] jpeg, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (jpeg == null || jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return false;

            int at = 2;
            while (at + 3 < jpeg.Length)
            {
                if (jpeg[at] != 0xFF) return false;
                int marker = jpeg[at + 1];
                if (marker == 0xFF) { at++; continue; }                  // padding before a marker
                if (marker == 0xD9 || marker == 0xDA) return false;      // image data began with no frame header
                if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) { at += 2; continue; } // no length

                int length = (jpeg[at + 2] << 8) | jpeg[at + 3];
                if (length < 2) return false;
                if (IsFrameHeader(marker))
                {
                    if (length < 7 || at + 8 >= jpeg.Length) return false;
                    height = (jpeg[at + 5] << 8) | jpeg[at + 6];
                    width = (jpeg[at + 7] << 8) | jpeg[at + 8];
                    return true;
                }
                at += 2 + length;
            }
            return false;
        }

        // SOF0..SOF15, except DHT (C4), JPG (C8) and DAC (CC), which share the range.
        private static bool IsFrameHeader(int marker)
        {
            return marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
        }
    }
}
