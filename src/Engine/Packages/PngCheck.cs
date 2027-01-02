// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026, 2027 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
//
// This file is part of RGB Manager for MSI Laptops.
//
// RGB Manager for MSI Laptops is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, version 3.
//
// RGB Manager for MSI Laptops is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with RGB Manager for MSI Laptops.  If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-only

using System.Globalization;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// A strict look at a PNG file's structure, made before anything decodes it: the
    /// signature; every chunk's length (within the file), type (four letters) and CRC; the header (IHDR: the first chunk,
    /// 13 bytes, 1..MaxSide pixels a side and MaxPixels in all, a bit depth its color type takes, compression and filter
    /// method 0, interlace 0 or 1); a palette (PLTE) where the color type needs one and never where it takes none; the
    /// transparency (tRNS) of the length its color type gives it, before the image data; the image data (IDAT) in one run
    /// that starts as a deflate stream does (its zlib header); no critical chunk but those and IEND; IEND last, empty, and
    /// nothing after it; the file within the package rules' 4 MB (PackageValidator.MaxImageBytes). The pixel data is not
    /// decompressed. Pure, any thread.
    ///
    /// Why: with "Run as administrator" on, the app starts with administrator rights at sign-in without asking (its
    /// launch task), and the pictures of the user's packages lie in a folder every program of the user can write (the
    /// data folder's "packages"). The decoder (Windows' own then, SkiaSharp's) read such a file in the
    /// administrator's process after no look beyond the package rules' - its first bytes and the header's size -: a flaw
    /// of the decoder away from code that runs with those rights. The views ask Refusal before they decode.
    /// </summary>
    public static class PngCheck
    {
        /// <summary>The widest and the tallest picture taken, in pixels.</summary>
        const int MaxSide = 16384;
        /// <summary>The most pixels a picture may have in all (decoded at 4 bytes each: 256 MB).</summary>
        const long MaxPixels = 64000000;

        static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        static readonly uint[] CrcTable = MakeCrcTable();

        /// <summary>
        /// Why a picture of a package is not to be decoded (a phrase for the log), or null to decode it: a picture of a
        /// package of the user's (PackageSource.User: the packages folder, an import, the LED mapping tool's) is decoded
        /// while the app runs with administrator rights (elevated: the app's to say) only once Problem finds its file
        /// sound. The pictures of the built-in packages are the exe's own, and without those rights a decoder's flaw
        /// gains nothing a program of the user does not have already.
        /// </summary>
        public static string Refusal(Package package, byte[] png, bool elevated)
        {
            if (!elevated || png == null || package == null || package.Source != PackageSource.User) return null;
            string why = Problem(png);
            return why == null ? null : "the app runs with administrator rights, and it decodes a picture of a package of the user's only as a sound PNG file - " + why;
        }

        /// <summary>What is wrong with the file (not null) as a PNG file - a phrase for the log -, or null when its structure is sound.</summary>
        static string Problem(byte[] png)
        {
            if (png.Length > PackageValidator.MaxImageBytes) return "the file is larger than 4 MB";
            if (png.Length < Signature.Length) return "the file is too short for a PNG file";
            for (int i = 0; i < Signature.Length; i++) if (png[i] != Signature[i]) return "it does not start with the PNG signature";
            int at = Signature.Length, colorType = -1, paletteEntries = 0;
            bool header = false, palette = false, transparency = false, data = false, dataDone = false;
            int zlibHad = 0, cmf = 0, flg = 0;   // the first two bytes of the image data: its zlib header (RFC 1950)
            while (true)
            {
                if (at == png.Length) return "it ends without an IEND chunk";
                if (png.Length - at < 12) return "the chunk at byte " + at + " is cut short";
                long length = Read32(png, at);
                if (length > png.Length - at - 12) return "the chunk at byte " + at + " says it holds " + length + " bytes, past the end of the file";
                string type = ChunkType(png, at + 4);
                if (type == null) return "the chunk at byte " + at + " has a type that is not four letters";
                int body = at + 8, size = (int)length;
                if (Crc(png, at + 4, size + 4) != (uint)Read32(png, body + size)) return "the CRC of the " + type + " chunk at byte " + at + " is wrong";
                if (!header && type != "IHDR") return "its first chunk is " + type + ", not IHDR";
                bool critical = (png[at + 4] & 0x20) == 0;   // a capital first letter: a chunk a decoder must understand
                if (data && type != "IDAT") dataDone = true;
                switch (type)
                {
                    case "IHDR":
                        {
                            if (header) return "it has a second IHDR chunk";
                            header = true;
                            string why = Header(png, body, size, out colorType);
                            if (why != null) return why;
                            break;
                        }
                    case "PLTE":
                        if (palette) return "it has a second PLTE chunk";
                        if (data) return "its PLTE chunk comes after the image data";
                        if (transparency) return "its tRNS chunk comes before its PLTE chunk";
                        if (colorType == 0 || colorType == 4) return "it has a palette (PLTE), which a picture of color type " + colorType + " takes none of";
                        if (size == 0 || size % 3 != 0 || size > 256 * 3) return "its PLTE chunk holds " + size + " bytes, not 1 to 256 colors of 3 bytes";
                        palette = true;
                        paletteEntries = size / 3;
                        break;
                    case "tRNS":
                        {
                            if (transparency) return "it has a second tRNS chunk";
                            if (data) return "its tRNS chunk comes after the image data";
                            if (colorType == 3)
                            {
                                if (!palette) return "its tRNS chunk comes before its palette (PLTE)";
                                if (size < 1 || size > paletteEntries) return "its tRNS chunk holds " + size + " values for a palette of " + paletteEntries + " colors";
                            }
                            else
                            {
                                int wanted = colorType == 0 ? 2 : colorType == 2 ? 6 : -1;
                                if (wanted < 0) return "it has a tRNS chunk, which a picture of color type " + colorType + " takes none of";
                                if (size != wanted) return "its tRNS chunk holds " + size + " bytes, not " + wanted;
                            }
                            transparency = true;
                            break;
                        }
                    case "IDAT":
                        if (dataDone) return "its image data is not one run of IDAT chunks";
                        if (colorType == 3 && !palette) return "it has indexed colors and no palette (PLTE) before its image data";
                        data = true;
                        for (int i = 0; i < size && zlibHad < 2; i++)
                        {
                            if (zlibHad == 0) cmf = png[body + i]; else flg = png[body + i];
                            zlibHad++;
                        }
                        break;
                    case "IEND":
                        if (size != 0) return "its IEND chunk is not empty";
                        if (!data) return "it has no image data (IDAT)";
                        if (body + 4 != png.Length) return "the file goes on for " + (png.Length - body - 4) + " bytes after its IEND chunk";
                        if (zlibHad < 2) return "its image data is too short for a deflate stream";
                        // deflate (method 8) with a window of at most 32 KB, the header's check bits, no preset dictionary
                        if ((cmf & 0x0F) != 8 || (cmf >> 4) > 7 || ((cmf << 8) | flg) % 31 != 0 || (flg & 0x20) != 0)
                            return "its image data does not start as a deflate stream does (zlib header " + cmf.ToString("X2", CultureInfo.InvariantCulture) + " " + flg.ToString("X2", CultureInfo.InvariantCulture) + ")";
                        return null;
                    default:
                        if (critical) return "it has a critical chunk no PNG decoder knows (" + type + ")";
                        break;
                }
                at = body + size + 4;
            }
        }

        /// <summary>The header's 13 bytes: why they are not a picture's this check takes, or null; colorType = its color type.</summary>
        static string Header(byte[] png, int body, int size, out int colorType)
        {
            colorType = -1;
            if (size != 13) return "its IHDR chunk holds " + size + " bytes, not 13";
            long w = Read32(png, body), h = Read32(png, body + 4);
            if (w < 1 || h < 1 || w > MaxSide || h > MaxSide) return "it is " + w + " × " + h + " pixels: a side has 1 to " + MaxSide;
            if (w * h > MaxPixels) return "it is " + w + " × " + h + " pixels: more than " + MaxPixels + " in all";
            int depth = png[body + 8];
            colorType = png[body + 9];
            bool depthOk;
            switch (colorType)
            {
                case 0: depthOk = depth == 1 || depth == 2 || depth == 4 || depth == 8 || depth == 16; break;   // gray
                case 3: depthOk = depth == 1 || depth == 2 || depth == 4 || depth == 8; break;                  // indexed
                case 2: case 4: case 6: depthOk = depth == 8 || depth == 16; break;                             // RGB, gray + alpha, RGBA
                default: return "its color type " + colorType + " is none of PNG's (0, 2, 3, 4, 6)";
            }
            if (!depthOk) return "color type " + colorType + " takes no bit depth of " + depth;
            if (png[body + 10] != 0 || png[body + 11] != 0) return "its compression or filter method is not PNG's (0)";
            if (png[body + 12] > 1) return "its interlace method " + png[body + 12] + " is none of PNG's (0, 1)";
            return null;
        }

        /// <summary>A chunk's type: four ASCII letters, or null.</summary>
        static string ChunkType(byte[] b, int at)
        {
            var c = new char[4];
            for (int i = 0; i < 4; i++)
            {
                byte x = b[at + i];
                if (!((x >= 0x41 && x <= 0x5A) || (x >= 0x61 && x <= 0x7A))) return null;
                c[i] = (char)x;
            }
            return new string(c);
        }

        /// <summary>A big-endian 32-bit number at a place of the file, 0 .. 2^32 - 1.</summary>
        static long Read32(byte[] b, int at) { return ((long)b[at] << 24) | ((long)b[at + 1] << 16) | ((long)b[at + 2] << 8) | b[at + 3]; }

        /// <summary>The CRC-32 a PNG chunk carries (ISO 3309, the one of zip and zlib), over its type and its data.</summary>
        static uint Crc(byte[] b, int at, int count)
        {
            uint c = 0xFFFFFFFFu;
            for (int i = at; i < at + count; i++) c = CrcTable[(c ^ b[i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }

        static uint[] MakeCrcTable()
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[n] = c;
            }
            return t;
        }
    }
}
