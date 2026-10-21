using System.IO.Compression;
using System.Text;

namespace Rendlio.Playground.Samples;

/// <summary>
/// An OPC package under construction: parts in the order they will be written, then one ZIP.
/// </summary>
/// <remarks>
/// <para>The whole point of this type is that the same recipe produces the same package. Entries go
/// in in a fixed order and each one carries a <b>fixed</b> last-write time — a ZIP's local headers
/// hold an MS-DOS timestamp, so a package built from the current time differs byte-for-byte on
/// every build and its <c>input.sha256</c> in the report differs with it.</para>
/// <para><see cref="Timestamp"/> is a <see cref="DateTimeOffset"/> at UTC on purpose. The ZIP
/// writer stores the offset-adjusted clock reading, so an offset of zero writes the same DOS
/// timestamp on a machine in any time zone.</para>
/// </remarks>
internal sealed class XlsxPackage
{
    /// <summary>
    /// The last-write time every entry carries. A constant, and it must stay one: the value is
    /// arbitrary, its fixity is not.
    /// </summary>
    internal static readonly DateTimeOffset Timestamp = new(2026, 8, 27, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The XML declaration every part opens with, as Excel writes it.</summary>
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private readonly List<(string Name, byte[] Content)> _parts = [];

    /// <summary>Adds one XML part.</summary>
    /// <param name="name">The part name inside the package, forward-slashed.</param>
    /// <param name="body">The part's root element and everything under it.</param>
    /// <returns>This package, for chaining.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal XlsxPackage Add(string name, string body)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(body);

        // No byte-order mark: an OPC part is UTF-8 and a BOM in front of the declaration is exactly
        // the kind of difference a strict reader trips over.
        _parts.Add((name, new UTF8Encoding(false).GetBytes(Declaration + body)));
        return this;
    }

    /// <summary>Writes the package.</summary>
    /// <returns>The <c>.xlsx</c> bytes.</returns>
    internal byte[] ToBytes()
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in _parts)
            {
                ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = Timestamp;
                using Stream stream = entry.Open();
                stream.Write(content, 0, content.Length);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>Escapes text for an XML text node or attribute value.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The escaped text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    internal static string Escape(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);
    }
}
