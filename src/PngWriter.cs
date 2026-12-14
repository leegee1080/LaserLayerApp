// PngWriter.cs - OWNER: agent A. Writes opaque 8-bit greyscale PNGs with DPI metadata.
using System;
using System.IO;
using System.IO.Compression;

namespace LaserLayer
{
    public static class PngWriter
    {
        private static readonly uint[] CrcTable = MakeCrcTable();

        private static uint[] MakeCrcTable()
        {
            uint[] table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }
            return table;
        }

        private static uint Crc32(byte[] type, byte[] data)
        {
            uint c = 0xFFFFFFFFu;
            for (int i = 0; i < type.Length; i++) c = CrcTable[(c ^ type[i]) & 0xFF] ^ (c >> 8);
            for (int i = 0; i < data.Length; i++) c = CrcTable[(c ^ data[i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }

        private static void WriteU32(Stream s, uint v)
        {
            s.WriteByte((byte)(v >> 24));
            s.WriteByte((byte)(v >> 16));
            s.WriteByte((byte)(v >> 8));
            s.WriteByte((byte)v);
        }

        private static void WriteChunk(Stream s, string type, byte[] data)
        {
            byte[] t = new byte[4];
            for (int i = 0; i < 4; i++) t[i] = (byte)type[i];
            WriteU32(s, (uint)data.Length);
            s.Write(t, 0, 4);
            s.Write(data, 0, data.Length);
            WriteU32(s, Crc32(t, data));
        }

        private static byte[] U32Bytes(uint a)
        {
            return new byte[] { (byte)(a >> 24), (byte)(a >> 16), (byte)(a >> 8), (byte)a };
        }

        /// <summary>
        /// Encode img as a PNG: colour type 0 (greyscale), bit depth 8, no alpha, no interlace.
        /// Per row, filter None / Sub / Up is chosen by smallest sum of absolute (signed) values.
        /// </summary>
        public static byte[] EncodeGray8(GrayImage img, double dpi)
        {
            if (img == null) throw new ArgumentNullException("img");
            int w = img.Width, h = img.Height;
            byte[] px = img.Pixels;
            int rowLen = w + 1;
            byte[] raw = new byte[rowLen * h];

            byte[] sub = new byte[w];
            byte[] up = new byte[w];
            for (int y = 0; y < h; y++)
            {
                int src = y * w;
                long sumNone = 0, sumSub = 0, sumUp = 0;
                for (int x = 0; x < w; x++)
                {
                    int cur = px[src + x];
                    int left = x > 0 ? px[src + x - 1] : 0;
                    int above = y > 0 ? px[src - w + x] : 0;
                    byte s = (byte)(cur - left);
                    byte u = (byte)(cur - above);
                    sub[x] = s;
                    up[x] = u;
                    sumNone += cur < 128 ? cur : 256 - cur;
                    sumSub += s < 128 ? s : 256 - s;
                    sumUp += u < 128 ? u : 256 - u;
                }
                int dst = y * rowLen;
                if (sumNone <= sumSub && sumNone <= sumUp)
                {
                    raw[dst] = 0;
                    Buffer.BlockCopy(px, src, raw, dst + 1, w);
                }
                else if (sumSub <= sumUp)
                {
                    raw[dst] = 1;
                    Buffer.BlockCopy(sub, 0, raw, dst + 1, w);
                }
                else
                {
                    raw[dst] = 2;
                    Buffer.BlockCopy(up, 0, raw, dst + 1, w);
                }
            }

            // Adler-32 of the filtered data.
            uint a = 1, b = 0;
            int pos = 0;
            while (pos < raw.Length)
            {
                int n = Math.Min(5552, raw.Length - pos);
                for (int i = 0; i < n; i++)
                {
                    a += raw[pos + i];
                    b += a;
                }
                a %= 65521;
                b %= 65521;
                pos += n;
            }
            uint adler = (b << 16) | a;

            byte[] idat;
            using (MemoryStream ms = new MemoryStream())
            {
                ms.WriteByte(0x78);
                ms.WriteByte(0x9C);
                using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Compress, true))
                {
                    ds.Write(raw, 0, raw.Length);
                }
                WriteU32(ms, adler);
                idat = ms.ToArray();
            }

            byte[] ihdr = new byte[13];
            Buffer.BlockCopy(U32Bytes((uint)w), 0, ihdr, 0, 4);
            Buffer.BlockCopy(U32Bytes((uint)h), 0, ihdr, 4, 4);
            ihdr[8] = 8;   // bit depth
            ihdr[9] = 0;   // greyscale
            ihdr[10] = 0;  // deflate
            ihdr[11] = 0;  // filter method
            ihdr[12] = 0;  // no interlace

            uint ppm = (uint)Math.Round(dpi / 0.0254);
            byte[] phys = new byte[9];
            Buffer.BlockCopy(U32Bytes(ppm), 0, phys, 0, 4);
            Buffer.BlockCopy(U32Bytes(ppm), 0, phys, 4, 4);
            phys[8] = 1;

            using (MemoryStream outMs = new MemoryStream(idat.Length + 100))
            {
                byte[] sig = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
                outMs.Write(sig, 0, sig.Length);
                WriteChunk(outMs, "IHDR", ihdr);
                WriteChunk(outMs, "pHYs", phys);
                WriteChunk(outMs, "IDAT", idat);
                WriteChunk(outMs, "IEND", new byte[0]);
                return outMs.ToArray();
            }
        }

        /// <summary>EncodeGray8 then File.WriteAllBytes. Overwrites. Throws IOException on failure.</summary>
        public static void WriteGray8(string path, GrayImage img, double dpi)
        {
            byte[] data = EncodeGray8(img, dpi);
            try
            {
                File.WriteAllBytes(path, data);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new IOException(ex.Message, ex);
            }
        }
    }
}
