using System.Text;

namespace Rendlio.Ooxml;

/// <summary>What the first bytes of the input say it is (FS-01 §1.1).</summary>
public enum ContainerFormat
{
    /// <summary>Neither a ZIP nor a compound file — W1001.</summary>
    Unknown,

    /// <summary>A ZIP/OPC container: <c>PK\x03\x04</c> or the empty-archive marker <c>PK\x05\x06</c>.</summary>
    Zip,

    /// <summary>An OLE compound file: an encrypted workbook, a legacy <c>.xls</c>, or neither — W1002.</summary>
    CompoundFile,
}

/// <summary>
/// FS-01 §1.1 file sniffing: the first thing that touches the input, and the only thing that
/// decides whether the guarded ZIP walk gets to run at all. Leading garbage is not tolerated —
/// a self-extracting archive with a workbook inside it is not a workbook.
/// </summary>
public static class FileSniffer
{
    /// <summary>Bytes read before any other processing (FS-01 §1.1).</summary>
    public const int SniffLength = 8;

    /// <summary>Bytes of a compound file scanned for the stream names that refine W1002.</summary>
    public const int CompoundFileScanLength = 4 * 1024 * 1024;

    private static ReadOnlySpan<byte> LocalFileHeader => [0x50, 0x4B, 0x03, 0x04];

    private static ReadOnlySpan<byte> EmptyArchiveMarker => [0x50, 0x4B, 0x05, 0x06];

    private static ReadOnlySpan<byte> CompoundFileMagic => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Classifies the input by its first bytes.</summary>
    /// <param name="prefix">At least the first <see cref="SniffLength"/> bytes, or fewer for a short file.</param>
    /// <returns>What the container is.</returns>
    public static ContainerFormat Classify(ReadOnlySpan<byte> prefix)
    {
        if (prefix.StartsWith(CompoundFileMagic))
        {
            return ContainerFormat.CompoundFile;
        }

        return prefix.StartsWith(LocalFileHeader) || prefix.StartsWith(EmptyArchiveMarker)
            ? ContainerFormat.Zip
            : ContainerFormat.Unknown;
    }

    /// <summary>
    /// Classifies a seekable stream and refuses anything that is not a ZIP container, leaving
    /// the stream positioned at zero.
    /// </summary>
    /// <param name="stream">The input, positioned anywhere; it is rewound before and after.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot seek.</exception>
    /// <exception cref="InvalidContainerException">
    /// The input is a compound file (W1002) or is neither (W1001) — <c>invalid-input</c>, exit 3.
    /// </exception>
    public static void RequireZipContainer(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("The container stream must be seekable.", nameof(stream));
        }

        stream.Position = 0;
        Span<byte> prefix = stackalloc byte[SniffLength];
        int read = stream.ReadAtLeast(prefix, SniffLength, throwOnEndOfStream: false);
        stream.Position = 0;

        switch (Classify(prefix[..read]))
        {
            case ContainerFormat.Zip:
                return;
            case ContainerFormat.CompoundFile:
                throw InvalidContainerException.Identity(
                    ParseWarnings.OleCompoundFile,
                    DescribeCompoundFile(stream));
            case ContainerFormat.Unknown:
            default:
                throw InvalidContainerException.Identity(ParseWarnings.NotAZipArchive);
        }
    }

    /// <summary>
    /// Refines the W1002 message per FS-01 §1.1 by scanning the first
    /// <see cref="CompoundFileScanLength"/> bytes for the UTF-16LE stream names a CFB directory
    /// holds. The directory itself is never parsed — a bounded byte scan cannot be led
    /// anywhere by a forged sector chain.
    /// </summary>
    /// <param name="stream">The compound file, rewound by the caller afterwards.</param>
    /// <returns>The detail that completes the W1002 template.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    public static string DescribeCompoundFile(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        long resume = stream.CanSeek ? stream.Position : 0L;
        try
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }

            byte[] window = new byte[Math.Min(CompoundFileScanLength, checked((int)Math.Min(
                stream.CanSeek ? stream.Length : CompoundFileScanLength,
                CompoundFileScanLength)))];
            int read = stream.ReadAtLeast(window, window.Length, throwOnEndOfStream: false);
            var scanned = new ReadOnlySpan<byte>(window, 0, read);

            // FS-01 §1.1 orders the refinements: encryption first, because an encrypted OOXML
            // package also carries a "Workbook"-shaped payload and the password message is the
            // more actionable of the two.
            if (Contains(scanned, "EncryptedPackage"))
            {
                return ParseWarnings.EncryptedDetail;
            }

            return Contains(scanned, "Workbook") || Contains(scanned, "Book")
                ? ParseWarnings.LegacyWorkbookDetail
                : ParseWarnings.UnknownCompoundFileDetail;
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = resume;
            }
        }
    }

    private static bool Contains(ReadOnlySpan<byte> haystack, string name) =>
        haystack.IndexOf(Encoding.Unicode.GetBytes(name)) >= 0;
}
