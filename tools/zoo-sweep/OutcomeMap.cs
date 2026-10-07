using System.Globalization;
using System.Text;

namespace Rendlio.Tools.ZooSweep;

/// <summary>
/// The detailed per-file outcome map: one tab-separated row per file the battery ran, written
/// next to the dataset and never committed.
/// </summary>
/// <remarks>
/// <para>This is the only artefact that carries file paths, and it is the reason the split
/// exists. A dataset filename is not neutral text — POI's own corpus holds names like
/// <c>0-www-crossref-org.lib.rivier.edu_…xlsm</c>, and a FUSE GUID resolves back to a crawled URL
/// through the corpus index — so the map stays on the machine that produced it and the committed
/// aggregate identifies a file only by the first 16 hex of its SHA-256.</para>
/// <para>Rows are flushed as they are produced. A sweep that dies takes nothing with it, and the
/// rows already on disk are what <c>--resume</c> reads back.</para>
/// </remarks>
internal sealed class OutcomeMap : IDisposable
{
    /// <summary>The header row, which is also the schema. Any change to it invalidates a resume.</summary>
    internal const string Header =
        "sha256\tsize\tclass\tkind\tcode\tsignature\tparse_ms\tcensus_ms\t"
        + "rerun_kind\trerun_code\tflapper\t"
        + "sheets\trows\trows_no_r\trows_ooo\trows_dup\t"
        + "cells\tcells_no_r\tcells_ooo\tcells_dup\tunusable\t"
        + "warnings\tdetail\tpath";

    /// <summary>The field separator, and the one place it is spelled.</summary>
    private const char Separator = '\t';

    /// <summary>
    /// Column name to position, derived from <see cref="Header"/> so the two can never drift. A
    /// row whose field count differs was written to another schema.
    /// </summary>
    private static readonly Dictionary<string, int> Columns = Header
        .Split(Separator)
        .Select(static (name, index) => (name, index))
        .ToDictionary(static pair => pair.name, static pair => pair.index, StringComparer.Ordinal);

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly StreamWriter _writer;

    private OutcomeMap(StreamWriter writer)
    {
        _writer = writer;
    }

    /// <summary>Opens the map for writing, appending when resuming and truncating otherwise.</summary>
    /// <param name="path">Where the map lives.</param>
    /// <param name="append">Whether to keep the rows already there.</param>
    /// <returns>The open map.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static OutcomeMap Open(string path, bool append)
    {
        ArgumentNullException.ThrowIfNull(path);

        bool existed = append && File.Exists(path);
        var writer = new StreamWriter(path, append: existed, Utf8NoBom) { AutoFlush = true };
        if (!existed)
        {
            writer.Write(Header);
            writer.Write('\n');
        }

        return new OutcomeMap(writer);
    }

    /// <summary>
    /// Whether a map at this path was written by this build of the tool. A resume onto a map with
    /// different columns would append this run's rows under the earlier run's header and leave one
    /// file holding two schemas, so the caller refuses the run rather than letting that happen.
    /// </summary>
    /// <param name="path">Where the map lives.</param>
    /// <returns>Whether the file is absent (nothing to conflict with) or carries the current header.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static bool HasCurrentSchema(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        if (!File.Exists(path))
        {
            return true;
        }

        using var reader = new StreamReader(path, Utf8NoBom);
        return string.Equals(reader.ReadLine(), Header, StringComparison.Ordinal);
    }

    /// <summary>
    /// Reads back what a previous run recorded, so a resumed sweep neither redoes those files nor
    /// leaves them out of its aggregate. A resume that reported only its own tail would describe
    /// a slice of the dataset under the dataset's name, which is worse than having no resume.
    /// </summary>
    /// <param name="path">Where the map lives.</param>
    /// <returns>The recorded files; empty when the map is absent or was written to another schema.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static IReadOnlyList<SweptFile> ReadAll(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var recorded = new List<SweptFile>();
        if (!File.Exists(path))
        {
            return recorded;
        }

        using var reader = new StreamReader(path, Utf8NoBom);
        string? header = reader.ReadLine();
        if (!string.Equals(header, Header, StringComparison.Ordinal))
        {
            // Unreachable through the tool: HasCurrentSchema refuses the run first. Kept so this
            // method is safe on its own terms rather than only in the one order it is called in.
            return recorded;
        }

        while (reader.ReadLine() is string line)
        {
            if (TryParse(line, out SweptFile? file))
            {
                recorded.Add(file);
            }
        }

        return recorded;
    }

    /// <summary>Appends one file's row and flushes it.</summary>
    /// <param name="file">The file the battery ran.</param>
    /// <exception cref="ArgumentNullException"><paramref name="file"/> is null.</exception>
    internal void Write(SweptFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        FileOutcome outcome = file.First;
        OrderCensus census = outcome.Order;
        var row = new StringBuilder();
        Append(row, file.Sha256);
        Append(row, Number(file.SizeBytes));
        Append(row, file.Class.ToString());
        Append(row, outcome.Kind.ToString());
        Append(row, outcome.Code ?? Absent);
        Append(row, outcome.Signature ?? Absent);
        Append(row, outcome.ParseMs.ToString("F1", CultureInfo.InvariantCulture));
        Append(row, outcome.CensusMs.ToString("F1", CultureInfo.InvariantCulture));
        Append(row, file.Second?.Kind.ToString() ?? Absent);
        Append(row, file.Second?.Code ?? Absent);
        Append(row, file.IsFlapper ? Flapper : Absent);
        Append(row, Number(census.SheetsScanned));
        Append(row, Number(census.Rows));
        Append(row, Number(census.RowsWithoutR));
        Append(row, Number(census.RowsOutOfOrder));
        Append(row, Number(census.RowsDuplicate));
        Append(row, Number(census.Cells));
        Append(row, Number(census.CellsWithoutR));
        Append(row, Number(census.CellsOutOfOrder));
        Append(row, Number(census.CellsDuplicate));
        Append(row, Number(census.UnusableRefs));
        Append(row, Codes(outcome.WarningCodes));
        Append(row, outcome.Detail ?? Absent);

        // The path is last and sanitised rather than quoted, so a fixed column index and a
        // tail-of-line read both find it whatever a dataset filename contains.
        row.Append(Sanitise(file.Path));

        _writer.Write(row.ToString());
        _writer.Write('\n');
    }

    /// <summary>Closes the map.</summary>
    public void Dispose() => _writer.Dispose();

    /// <summary>How an absent optional field is spelled.</summary>
    private const string Absent = "-";

    /// <summary>How a file whose two runs disagreed is marked.</summary>
    private const string Flapper = "FLAPPER";

    /// <summary>
    /// Turns one recorded row back into a <see cref="SweptFile"/>.
    /// </summary>
    /// <remarks>
    /// <para>The confirmation run's signature is not a column — only its kind and code are — so a
    /// restored second run is given whichever signature reproduces the recorded
    /// <see cref="SweptFile.IsFlapper"/> verdict. That verdict is what the aggregate acts on, and
    /// deriving it fresh from two-thirds of the key would silently reclassify a flapper.</para>
    /// <para>The per-sheet flags are not columns either: they are per-sheet sums, and one row
    /// holds a whole file. They are rebuilt from the element counters, which is exact for a
    /// one-sheet workbook and a floor for the rest — so a resumed run's §8 sheet column can
    /// undercount where its file column and its element counters cannot.</para>
    /// </remarks>
    private static bool TryParse(string line, out SweptFile file)
    {
        file = null!;
        string[] fields = line.Split(Separator);
        if (fields.Length != Columns.Count)
        {
            return false;
        }

        // Read by column NAME, never by literal index. Adding `census_ms` in the middle of the
        // schema shifted sixteen positional reads at once, and every one of them would have
        // compiled and silently mis-restored a resumed run. The header is the schema; this reads it.
        if (!long.TryParse(Field(fields, "size"), CultureInfo.InvariantCulture, out long size)
            || !Enum.TryParse(Field(fields, "class"), out FileClass fileClass)
            || !Enum.TryParse(Field(fields, "kind"), out OutcomeKind kind)
            || !double.TryParse(Field(fields, "parse_ms"), CultureInfo.InvariantCulture, out double parseMs)
            || !double.TryParse(Field(fields, "census_ms"), CultureInfo.InvariantCulture, out double censusMs))
        {
            return false;
        }

        long rowsOutOfOrder = Count(Field(fields, "rows_ooo"));
        long rowsWithoutR = Count(Field(fields, "rows_no_r"));
        long cellsOutOfOrder = Count(Field(fields, "cells_ooo"));
        long cellsWithoutR = Count(Field(fields, "cells_no_r"));

        var census = new OrderCensus(
            SheetsScanned: Count(Field(fields, "sheets")),
            SheetsWithOutOfOrderRows: rowsOutOfOrder > 0 ? 1 : 0,
            SheetsWithOutOfOrderCells: cellsOutOfOrder > 0 ? 1 : 0,
            SheetsWithImplicitRows: rowsWithoutR > 0 ? 1 : 0,
            SheetsWithImplicitCells: cellsWithoutR > 0 ? 1 : 0,
            Rows: Count(Field(fields, "rows")),
            RowsWithoutR: rowsWithoutR,
            RowsOutOfOrder: rowsOutOfOrder,
            Cells: Count(Field(fields, "cells")),
            CellsWithoutR: cellsWithoutR,
            CellsOutOfOrder: cellsOutOfOrder,
            RowsDuplicate: Count(Field(fields, "rows_dup")),
            CellsDuplicate: Count(Field(fields, "cells_dup")),
            UnusableRefs: Count(Field(fields, "unusable")));

        string? signature = Optional(Field(fields, "signature"));
        var first = new FileOutcome(
            kind,
            Optional(Field(fields, "code")),
            signature,
            Optional(Field(fields, "detail")),
            ParseCodes(Field(fields, "warnings")),
            census,
            parseMs,
            censusMs);

        bool flapper = string.Equals(Field(fields, "flapper"), Flapper, StringComparison.Ordinal);
        FileOutcome? second = Enum.TryParse(Field(fields, "rerun_kind"), out OutcomeKind rerun)
            ? first with
            {
                Kind = rerun,
                Code = Optional(Field(fields, "rerun_code")),
                Signature = flapper ? "(restored: the two runs disagreed)" : signature,
            }
            : null;

        file = new SweptFile(
            Field(fields, "sha256"),
            Field(fields, "path"),
            size,
            fileClass,
            first,
            second);
        return true;
    }

    /// <summary>One named field of a row.</summary>
    /// <param name="fields">The row, already split and length-checked against the header.</param>
    /// <param name="column">The header name.</param>
    /// <returns>That column's value.</returns>
    private static string Field(string[] fields, string column) => fields[Columns[column]];

    private static void Append(StringBuilder row, string value) => row.Append(Sanitise(value)).Append('\t');

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string? Optional(string field) =>
        string.Equals(field, Absent, StringComparison.Ordinal) ? null : field;

    private static long Count(string field) =>
        long.TryParse(field, CultureInfo.InvariantCulture, out long value) ? value : 0;

    private static string Codes(IReadOnlyDictionary<string, int> warnings) => warnings.Count == 0
        ? Absent
        : string.Join(
            ',',
            warnings.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                .Select(static pair => pair.Key + "=" + pair.Value.ToString(CultureInfo.InvariantCulture)));

    private static Dictionary<string, int> ParseCodes(string field)
    {
        var codes = new Dictionary<string, int>(StringComparer.Ordinal);
        if (string.Equals(field, Absent, StringComparison.Ordinal))
        {
            return codes;
        }

        foreach (string pair in field.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split('=');
            if (parts.Length == 2 && int.TryParse(parts[1], CultureInfo.InvariantCulture, out int count))
            {
                codes[parts[0]] = count;
            }
        }

        return codes;
    }

    /// <summary>
    /// One row is one line and one field is one column, whatever the input contained. Tabs,
    /// newlines and carriage returns become spaces; nothing else is touched, because the map is
    /// read by an operator who needs the original text.
    /// </summary>
    private static string Sanitise(string value) =>
        value.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
}
