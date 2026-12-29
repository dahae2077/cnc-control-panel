/*
 * Crc32.cs - part of GrblPilot Core library
 *
 * CRC-32 / ISO-HDLC (IEEE 802.3): poly 0xEDB88320, init 0xFFFFFFFF, xorout 0xFFFFFFFF.
 * Matches agent/specs/ota_protocol_spec.md section 3 & golden vectors in section 6.
 */

namespace GrblPilot.Core.Updates;

/// <summary>Computes IEEE 802.3 CRC-32 checksums for OTA firmware chunks.</summary>
public static class Crc32
{
    private const uint Polynomial = 0xEDB88320u;
    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint crc = i;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ Polynomial : crc >> 1;
            table[i] = crc;
        }
        return table;
    }

    /// <summary>Compute the CRC-32 value of <paramref name="data"/>.</summary>
    public static uint Compute(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
            crc = (crc >> 8) ^ Table[(crc ^ b) & 0xFF];
        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>Compute the CRC-32 value formatted as lowercase 8-character zero-padded hex.</summary>
    public static string ComputeHex(ReadOnlySpan<byte> data) =>
        Compute(data).ToString("x8");
}
