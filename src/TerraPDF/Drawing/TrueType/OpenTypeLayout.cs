using System.Buffers.Binary;

namespace TerraPDF.Drawing.TrueType;

/// <summary>
/// Readers for the structures shared by the OpenType layout tables (<c>GDEF</c>,
/// <c>GSUB</c>): big-endian integers, Coverage tables and Class Definition tables.
/// All reads are bounds-checked and throw <see cref="ArgumentOutOfRangeException"/>
/// on truncated data.
/// </summary>
internal static class OpenTypeLayout
{
    internal static int U16(byte[] data, int offset) =>
        BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset, 2));

    internal static int I16(byte[] data, int offset) =>
        BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(offset, 2));

    internal static int Offset32(byte[] data, int offset) =>
        checked((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4)));

    internal static bool TagEquals(byte[] data, int offset, string tag)
    {
        ReadOnlySpan<byte> bytes = data.AsSpan(offset, 4);
        for (int i = 0; i < 4; i++)
        {
            if (bytes[i] != tag[i]) return false;
        }
        return true;
    }

    /// <summary>Returns the coverage index of <paramref name="glyph"/>, or -1 if the Coverage table omits it.</summary>
    internal static int CoverageIndex(byte[] data, int table, ushort glyph)
    {
        int format = U16(data, table);
        if (format is not (1 or 2)) return -1;

        int low = 0;
        int high = U16(data, table + 2) - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            if (format == 1)
            {
                int covered = U16(data, table + 4 + middle * 2);
                if (glyph < covered) high = middle - 1;
                else if (glyph > covered) low = middle + 1;
                else return middle;
            }
            else
            {
                int record = table + 4 + middle * 6;
                int start = U16(data, record);
                if (glyph < start) high = middle - 1;
                else if (glyph > U16(data, record + 2)) low = middle + 1;
                else return U16(data, record + 4) + glyph - start;
            }
        }
        return -1;
    }

    /// <summary>Returns the class of <paramref name="glyph"/>; glyphs the table omits are class 0.</summary>
    internal static int ClassOf(byte[] data, int table, ushort glyph)
    {
        int format = U16(data, table);
        if (format == 1)
        {
            int index = glyph - U16(data, table + 2);
            return index >= 0 && index < U16(data, table + 4) ? U16(data, table + 6 + index * 2) : 0;
        }
        if (format != 2) return 0;

        int low = 0;
        int high = U16(data, table + 2) - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            int record = table + 4 + middle * 6;
            if (glyph < U16(data, record)) high = middle - 1;
            else if (glyph > U16(data, record + 2)) low = middle + 1;
            else return U16(data, record + 4);
        }
        return 0;
    }
}
