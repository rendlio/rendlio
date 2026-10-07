using System.Text;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// Decides what each file in a dataset is, and keeps the tally of everything it declined to
/// hand to the parse battery.
/// </summary>
/// <remarks>
/// <para>The two datasets this tool was written for need two different answers. Apache POI's
/// <c>test-data/spreadsheet</c> names its files, so the extension is the whole story. FUSE's
/// <c>cc-binaries</c> is a Common Crawl dump keyed by GUID with no extension at all, so its
/// files have to be sniffed. One rule covers both: an extension decides when there is one, and
/// container magic decides when there is not.</para>
/// <para>The sniff deliberately stops short of anything the engine owns. It reads two magics and
/// looks for one literal entry name; it does not walk the ZIP, because the walk is the thing
/// under test and a pre-filter that shared its code could not fail independently of it.</para>
/// </remarks>
internal static class DatasetCensus
{
    /// <summary>
    /// The two bytes every ZIP signature opens with — a local file header (<c>PK 03 04</c>),
    /// the end-of-central-directory record an empty archive starts with (<c>PK 05 06</c>), or a
    /// spanning marker (<c>PK 07 08</c>). The third and fourth bytes are left to
    /// <c>FileSniffer</c>, which owns FS-01 §1.1's identity rule — this census only has to
    /// separate a ZIP from an OLE2 file and from noise.
    /// </summary>
    private static readonly byte[] ZipMagic = "PK"u8.ToArray();

    /// <summary>The OLE2 / compound-file magic: <c>D0 CF 11 E0 A1 B1 1A E1</c>.</summary>
    private static readonly byte[] Ole2Header = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>
    /// The part name every spreadsheet package holds. ZIP stores entry names uncompressed in
    /// both the local header and the central directory, so a literal byte search over the
    /// container finds it without decoding anything.
    /// </summary>
    private static readonly byte[] WorkbookPartMarker = "xl/workbook.xml"u8.ToArray();

    /// <summary>Present exactly when the package carries a macro project — the xlsx/xlsm split.</summary>
    private static readonly byte[] VbaProjectMarker = "xl/vbaProject.bin"u8.ToArray();

    /// <summary>Extensions FS-13's scope table admits.</summary>
    private static readonly string[] InScopeExtensions = [".xlsx", ".xlsm"];

    /// <summary>
    /// How the roots are walked. <c>IgnoreInaccessible</c> is the whole reason this is spelled out
    /// rather than left to <see cref="SearchOption.AllDirectories"/>, whose compatibility default
    /// is <see langword="false"/>: one subdirectory the process cannot list would otherwise throw
    /// out of the enumeration, out of the sweep, and out of the process — before the outcome map
    /// even has a header row, so a 55-minute walk would lose everything to a single ACL. The
    /// per-file case is already survivable (the <see cref="FileClass.Unreadable"/> bucket), and
    /// this makes the per-directory case survivable the same way: those files were not seen,
    /// rather than the run did not happen.
    /// </summary>
    private static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
    };

    /// <summary>
    /// Every file under the roots, in a run order that does not depend on the file system's
    /// enumeration order.
    /// </summary>
    /// <param name="roots">Dataset roots, walked recursively.</param>
    /// <returns>Absolute paths, sorted ordinally.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="roots"/> is null.</exception>
    internal static IReadOnlyList<string> Enumerate(IReadOnlyList<string> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);

        var paths = new List<string>();
        foreach (string root in roots)
        {
            paths.AddRange(Directory.EnumerateFiles(root, "*", Walk));
        }

        // Ordinal, not the OS collation: the sweep's run order, its resume point and its
        // "first N files" slice all have to mean the same thing on every host.
        paths.Sort(StringComparer.Ordinal);
        return paths;
    }

    /// <summary>
    /// Classifies one file from its extension and, when that says nothing, its first bytes and
    /// its entry names.
    /// </summary>
    /// <param name="path">Absolute path of the file.</param>
    /// <param name="bytes">The file's bytes, already read.</param>
    /// <returns>The census verdict.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="bytes"/> is null.</exception>
    internal static FileClass Classify(string path, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(bytes);

        // The extension decides first and unconditionally. A named file is taken at its name: a
        // .xlsx whose bytes are not a ZIP, or are three bytes long, is precisely the input FS-01
        // §1.1 exists to refuse, so it belongs in the battery rather than in a skip bucket — and a
        // short .csv is out of scope because of what it is called, not because of its length.
        string extension = Path.GetExtension(path);
        if (extension.Length > 0)
        {
            return InScopeExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
                ? SpreadsheetClass(bytes, extension)
                : FileClass.OutOfScopeExtension;
        }

        // Nothing but the bytes to go on from here, so a file too short to hold a magic is as far
        // as the sniff gets.
        if (bytes.Length < Ole2Header.Length)
        {
            return FileClass.Empty;
        }

        if (StartsWith(bytes, Ole2Header))
        {
            return FileClass.Ole2;
        }

        if (!StartsWith(bytes, ZipMagic))
        {
            return FileClass.UnknownBinary;
        }

        return Contains(bytes, WorkbookPartMarker)
            ? SpreadsheetClass(bytes, extension: null)
            : FileClass.ZipNonSpreadsheet;
    }

    /// <summary>Whether a class is one the battery parses.</summary>
    /// <param name="value">The census verdict.</param>
    /// <returns>Whether the file is in scope.</returns>
    internal static bool IsInScope(FileClass value) => value is FileClass.Xlsx or FileClass.Xlsm;

    /// <summary>The census bucket names, in the fixed order the aggregate prints them.</summary>
    /// <returns>Every declared <see cref="FileClass"/>, in declaration order.</returns>
    internal static IReadOnlyList<FileClass> AllClasses() => Enum.GetValues<FileClass>();

    /// <summary>
    /// Splits an in-scope package into the macro-free and macro-enabled rows. For a named file
    /// the extension is authoritative even when the bytes disagree — a <c>.xlsx</c> carrying a
    /// <c>vbaProject.bin</c> is a real shape, and one FS-13's scope table counts as <c>.xlsx</c>.
    /// </summary>
    private static FileClass SpreadsheetClass(byte[] bytes, string? extension) => extension switch
    {
        not null when extension.Equals(".xlsm", StringComparison.OrdinalIgnoreCase) => FileClass.Xlsm,
        not null => FileClass.Xlsx,
        _ => Contains(bytes, VbaProjectMarker) ? FileClass.Xlsm : FileClass.Xlsx,
    };

    private static bool StartsWith(byte[] bytes, byte[] magic) =>
        bytes.Length >= magic.Length && bytes.AsSpan(0, magic.Length).SequenceEqual(magic);

    private static bool Contains(byte[] bytes, byte[] needle) =>
        bytes.AsSpan().IndexOf(needle) >= 0;

    /// <summary>A one-line description of a class, for the census table.</summary>
    /// <param name="value">The class.</param>
    /// <returns>What the bucket means.</returns>
    internal static string Describe(FileClass value) => value switch
    {
        FileClass.Xlsx => "in scope — macro-free spreadsheet package",
        FileClass.Xlsm => "in scope — macro-enabled spreadsheet package",
        FileClass.Ole2 => "skipped — OLE2/compound file (the .xls family), FS-13 scope table: OUT",
        FileClass.ZipNonSpreadsheet => "skipped — ZIP container with no xl/workbook.xml entry",
        FileClass.OutOfScopeExtension => "skipped — extension outside FS-13's scope table",
        FileClass.UnknownBinary => "skipped — no extension and no recognised container magic",
        FileClass.Empty => "skipped — unnamed and shorter than a container magic",
        FileClass.Unreadable => "skipped — the file could not be opened or read",
        FileClass.Oversize => "skipped — past the FS-12 W8001 file-size cap; refused unread, as §3.1 step 1 does",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, "Undeclared file class."),
    };

    /// <summary>
    /// The extension tally the work item asks for: what was seen, and how often, spelled
    /// lowercase with the empty extension written <c>(none)</c>.
    /// </summary>
    /// <param name="paths">Every path the sweep enumerated.</param>
    /// <returns>Extension to count, ordered by descending count then by extension.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paths"/> is null.</exception>
    internal static IReadOnlyList<KeyValuePair<string, int>> ExtensionTally(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var tally = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            string extension = Path.GetExtension(path);
            string key = extension.Length == 0 ? "(none)" : extension.ToLowerInvariant();
            tally[key] = tally.TryGetValue(key, out int count) ? count + 1 : 1;
        }

        return [.. tally
            .OrderByDescending(static pair => pair.Value)
            .ThenBy(static pair => pair.Key, StringComparer.Ordinal)];
    }

    /// <summary>
    /// A fingerprint of the population a report was produced from: the ordinally-sorted list of
    /// (size, SHA-256) pairs, hashed. Two runs over the same dataset print the same value, and a
    /// dataset that has since changed prints a different one — without the report ever naming a
    /// file.
    /// </summary>
    /// <param name="files">The files the sweep read, in any order.</param>
    /// <returns>Lowercase hex SHA-256, or <c>"-"</c> for an empty population.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="files"/> is null.</exception>
    internal static string PopulationHash(IReadOnlyList<SweptFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        if (files.Count == 0)
        {
            return "-";
        }

        var builder = new StringBuilder();
        foreach (SweptFile file in files.OrderBy(static f => f.Sha256, StringComparer.Ordinal))
        {
            builder.Append(file.Sha256).Append(':').Append(file.SizeBytes).Append('\n');
        }

        return Hashing.Hex(Encoding.UTF8.GetBytes(builder.ToString()));
    }
}
