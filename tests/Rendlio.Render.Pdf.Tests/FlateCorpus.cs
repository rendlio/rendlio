using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// The four buffers FS-07 §8.4 is measured and pinned on.
/// </summary>
/// <remarks>
/// <para>
/// They are not stand-ins. Two of them are the shapes a PDF actually carries — a page content
/// stream, which is long runs of ASCII operator text, and an ICC profile, which is a structured
/// binary header over a high-entropy tail — and the other two are the degenerate cases every
/// compressor gets wrong differently: one short stream and no stream at all.
/// </para>
/// <para>
/// <b>These are byte-for-byte the buffers the ADR's probe compressed.</b>
/// <c>docs/adr/015-in-tree-flate.md</c> §A reads the platform compressor over exactly these four,
/// and <see cref="Digests"/> pins their content so that the two records cannot drift apart: a
/// generator edited here would move the input digest before it moved any conclusion drawn from it.
/// </para>
/// <para>
/// Every byte is a function of the constants in this file — no clock, no <c>Random</c>, no ambient
/// culture — because a corpus that is not reproducible cannot pin anything.
/// </para>
/// </remarks>
internal static class FlateCorpus
{
    /// <summary>SHA-256 of each buffer, keyed by name. The pin on the corpus itself.</summary>
    internal static IReadOnlyDictionary<string, string> Digests { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["content"] = "3f91f515e1cdabd54a2b35a7062d19c182b7b0d722ce1093b1b9c2104f613838",
        ["icc"] = "4fab8ad9ad2f621fcd15a23ba1154e7460c89183c2cd2efb937213a9b07be93e",
        ["tiny"] = "62cf6cd642198b84452e0bf79b94c903e49b71bac86bf77e173d1976d42d4970",
        ["empty"] = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
    };

    /// <summary>The named buffers, in the order the ADR's tables list them.</summary>
    /// <returns>Name and bytes for each of the four.</returns>
    internal static IEnumerable<(string Name, byte[] Bytes)> All()
    {
        yield return ("content", ContentStream());
        yield return ("icc", IccProfile());
        yield return ("tiny", Tiny());
        yield return ("empty", []);
    }

    /// <summary>Lower-case hex SHA-256, the form every constant in this suite is written in.</summary>
    /// <param name="bytes">The bytes to digest.</param>
    /// <returns>64 hex characters.</returns>
    internal static string Sha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>
    /// A page content stream: 220 banded rows of rules, fills and text-showing runs, in the raw
    /// operator text FS-07 §2 says the engine generates itself.
    /// </summary>
    /// <returns>102 728 bytes of ASCII.</returns>
    internal static byte[] ContentStream()
    {
        StringBuilder builder = new();
        builder.Append("1 0 0 -1 0 841.89 cm\n");

        for (int row = 0; row < 220; row++)
        {
            double y = 20 + (row * 3.5);
            builder.Append(CultureInfo.InvariantCulture, $"0.8 0.8 0.8 rg\n");
            builder.Append(CultureInfo.InvariantCulture, $"20 {y:0.##} 555.28 3.5 re f\n");
            builder.Append("0 0 0 rg\nBT\n");

            for (int column = 0; column < 8; column++)
            {
                double x = 22 + (column * 69);
                builder.Append(CultureInfo.InvariantCulture, $"/F1 9 Tf 1 0 0 1 {x:0.##} {y + 2.6:0.##} Tm\n");
                builder.Append(CultureInfo.InvariantCulture, $"<{(row * 8) + column:X4}0043{column:X4}> Tj\n");
            }

            builder.Append("ET\n");
            builder.Append(CultureInfo.InvariantCulture, $"0.5 w 20 {y:0.##} m 575.28 {y:0.##} l S\n");
        }

        return Encoding.ASCII.GetBytes(builder.ToString());
    }

    /// <summary>
    /// An ICC profile's shape: the 128-byte header, a nine-entry tag table, and payloads with no
    /// exploitable structure. Not a real sRGB profile — this repository ships none yet (FS-07 §7
    /// row 3) — but the same thing to a compressor.
    /// </summary>
    /// <returns>3 144 bytes.</returns>
    internal static byte[] IccProfile()
    {
        byte[] bytes = new byte[3144];

        void WriteU32(int offset, uint value)
        {
            bytes[offset] = (byte)(value >> 24);
            bytes[offset + 1] = (byte)(value >> 16);
            bytes[offset + 2] = (byte)(value >> 8);
            bytes[offset + 3] = (byte)value;
        }

        WriteU32(0, (uint)bytes.Length);
        Encoding.ASCII.GetBytes("ADBE").CopyTo(bytes, 4);
        WriteU32(8, 0x02100000);
        Encoding.ASCII.GetBytes("mntrRGB XYZ ").CopyTo(bytes, 12);
        Encoding.ASCII.GetBytes("acspAPPL").CopyTo(bytes, 36);
        Encoding.ASCII.GetBytes("sRGB").CopyTo(bytes, 52);

        const int TagCount = 9;
        WriteU32(128, TagCount);
        string[] tags = ["desc", "wtpt", "bkpt", "rXYZ", "gXYZ", "bXYZ", "rTRC", "gTRC", "bTRC"];

        int cursor = 132 + (TagCount * 12);
        for (int i = 0; i < TagCount; i++)
        {
            int entry = 132 + (i * 12);
            Encoding.ASCII.GetBytes(tags[i]).CopyTo(bytes, entry);
            WriteU32(entry + 4, (uint)cursor);
            WriteU32(entry + 8, 300);
            cursor += 300;
        }

        // A fixed linear congruential sequence fills the payloads: reproducible, and high-entropy
        // enough that the encoder has to make real choices rather than emit one long match.
        uint state = 0x9E3779B9u;
        for (int i = 132 + (TagCount * 12); i < bytes.Length; i++)
        {
            state = (state * 1664525u) + 1013904223u;
            bytes[i] = (byte)(state >> 19);
        }

        return bytes;
    }

    /// <summary>The small stream every document has: one text object.</summary>
    /// <returns>44 bytes of ASCII.</returns>
    internal static byte[] Tiny() =>
        Encoding.ASCII.GetBytes("BT /F1 12 Tf 1 0 0 1 72 720 Tm <0024> Tj ET\n");
}
