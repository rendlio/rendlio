using System.Globalization;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// The lane's one entry point to the real library — and the place it <b>fails rather than
/// skips</b> when nothing has built one.
/// </summary>
/// <remarks>
/// <para>CONTRIBUTING.md's rule for an environment-dependent suite: "the fixture fails rather than skips
/// without one". It is right here and wrong in <c>rendlio.sln</c>, which is why this assembly is
/// outside it: a skip lowers a floor silently, and a failure inside a lane whose own gate builds
/// the library first names the one command that fixes it.</para>
/// <para>Every test that needs an engine goes through <see cref="Engine"/>, so the message is one
/// message rather than one per test class.</para>
/// </remarks>
internal static class NativeShim
{
    /// <summary>
    /// The reference date every test in this lane runs under — FS-04 §5.7's <b>R</b>, resolved
    /// rather than resolvable.
    /// </summary>
    /// <remarks>
    /// <c>spec/fixtures/CF/expression-gantt</c>'s README fixes it ("The run has to state
    /// <c>--reference-date 2026-09-11</c>"), and it is the date the shim's own Rust tests pin
    /// <c>TODAY()</c> at, so one date serves the parity measurement and the clock tests alike.
    /// </remarks>
    internal static DateOnly ReferenceDate { get; } = new(2026, 9, 11);

    /// <summary>The 1900-system serial of <see cref="ReferenceDate"/> (FS-01 §4.4).</summary>
    internal const double ReferenceSerial1900 = 46_276;

    /// <summary>
    /// The same date in the 1904 system. The two epochs are a fixed 1,462 days apart for any date
    /// after 1904-01-01, so this is the row above minus that rather than a second hand computation.
    /// </summary>
    internal const double ReferenceSerial1904 = ReferenceSerial1900 - 1_462;

    /// <summary>The warning tables a read of a committed workbook composes.</summary>
    /// <remarks>
    /// FS-12's container guards, FS-01's parse codes and FS-02's number-format codes, plus FS-11's
    /// own. FS-04's are deliberately absent: this lane reads a workbook and drives the engine over
    /// it, and evaluates no conditional-formatting rule — that is <c>Rendlio.Layout</c>'s, which
    /// this project does not reference.
    /// </remarks>
    internal static WarningMessageTable Messages { get; } = SecurityWarnings.Messages
        .Combine(ParseWarnings.Messages)
        .Combine(NumberFormatMessages.Messages)
        .Combine(RecalcWarnings.Messages);

    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    /// <remarks>
    /// Walked up from the test assembly rather than taken from a compile-time source path, which
    /// CI's deterministic-path rewriting erases — the same approach <c>tests/Rendlio.Recalc.Tests</c>'
    /// <c>RepoPaths</c> uses. The marker is <c>rendlio.sln</c> even though this assembly is not in
    /// it: the file is what names the root, not what builds this project.
    /// </remarks>
    internal static string RepoRoot { get; } = Locate();

    /// <summary>
    /// The library this lane tests, or a failure naming the command that builds it.
    /// </summary>
    /// <returns>The absolute path of the shim.</returns>
    /// <exception cref="InvalidOperationException">No library is staged beside this assembly.</exception>
    internal static string Require()
    {
        if (ShimLibrary.TryResolvePath(AppContext.BaseDirectory, out string path, out string detail))
        {
            return path;
        }

        throw new InvalidOperationException(
            "This assembly is the native lane (CONTRIBUTING.md, \"Build & test\") and it FAILS rather "
            + "than skips without the shim, because the lane's own gate builds it first:\n\n"
            + "    " + ShimLibrary.BuildCommand + "\n"
            + "    dotnet test native/native.sln\n\n"
            + detail);
    }

    /// <summary>The frozen parameters FS-11 §3.5 fixes for this lane.</summary>
    /// <param name="dateSystem">The workbook's date system (FS-01 §4.4).</param>
    /// <returns>The options.</returns>
    internal static EvalOptions Options(DateSystem dateSystem = DateSystem.Date1900) =>
        EvalOptions.For(ReferenceDate, dateSystem, ResourceLimits.Defaults);

    /// <summary>One live engine, bound to <see cref="ReferenceDate"/>.</summary>
    /// <param name="dateSystem">The date system its workbooks will declare.</param>
    /// <returns>The engine; the caller disposes it.</returns>
    internal static NativeRecalcEngine Engine(DateSystem dateSystem = DateSystem.Date1900)
    {
        Require();

        if (!NativeRecalcEngine.TryCreate(Options(dateSystem), out NativeRecalcEngine? engine, out string? detail))
        {
            throw new InvalidOperationException(
                "the shim is staged and TryCreate still refused: " + detail);
        }

        return engine!;
    }

    /// <summary>
    /// What <paramref name="ask"/> answers on a computer that writes <c>1,5</c> and <c>!1</c>. A clone,
    /// because under the repo-wide invariant globalization a culture's name brings no such settings.
    /// </summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="ask">The question.</param>
    /// <returns>The answer.</returns>
    internal static T WhereACommaIsTheDecimalPoint<T>(Func<T> ask)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "!";
        try
        {
            CultureInfo.CurrentCulture = culture;
            (-1.5).ToString(CultureInfo.CurrentCulture).ShouldBe("!1,5");
            return ask();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>
    /// A committed one-sheet fixture, read through the ordinary FS-01 parse — the same reader
    /// every conversion uses, not a second one written for a test.
    /// </summary>
    /// <param name="fixture">The repo-relative path, with forward slashes.</param>
    /// <returns>The model, carrying the one worksheet's cells.</returns>
    /// <remarks>
    /// <see cref="WorkbookReader"/> alone returns the <em>declared</em> sheets — names, ids and
    /// visibility — and no cells; the cells come from <see cref="WorksheetReader"/> over the part
    /// the graph resolves for that sheet. Both halves are here because a test that needs Excel's
    /// saved values needs the second one, and every caller in this lane wants the same pair.
    /// </remarks>
    internal static WorkbookModel Read(string fixture)
    {
        ArgumentNullException.ThrowIfNull(fixture);

        string path = Path.Combine(RepoRoot, fixture.Replace('/', Path.DirectorySeparatorChar));
        File.Exists(path).ShouldBeTrue(fixture + " is missing");

        var report = new ReportBuilder(Messages);
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var bytes = new MemoryStream(File.ReadAllBytes(path), writable: false);
        using var package = GuardedPackage.Open(bytes, governor);

        var graph = OpcPartGraph.Build(package, governor, report);
        WorkbookParts read = WorkbookReader.ReadWithParts(package, graph, governor, report);
        WorkbookModel workbook = read.Workbook;
        ResolvedTheme theme = ThemeReader.Read(package, graph, governor, report, read.DefaultThemeVersion);

        var strings = new RichTextReader(report, theme, IndexedPalette.Default);
        IReadOnlyList<RichText> shared = SharedStringReader.Read(package, graph, governor, report, strings);

        Sheet declared = workbook.Sheets.ToList().ShouldHaveSingleItem();
        OpcPart part = graph.OfRole(PartRole.Worksheet)
            .Select(static entry => entry.Part)
            .OfType<OpcPart>()
            .ToList()
            .ShouldHaveSingleItem();

        Sheet sheet = WorksheetReader.Read(
            package,
            graph,
            governor,
            report,
            UsedRangeBudget.For(ResourceLimits.Defaults),
            declared,
            part,
            theme,
            palette: null,
            shared,
            strings,
            workbook.DateSystem);

        return workbook with { Sheets = [sheet] };
    }

    /// <summary>Every cell a sheet carries, by address.</summary>
    /// <param name="sheet">The parsed sheet.</param>
    /// <returns>The map.</returns>
    internal static Dictionary<CellRef, CellValue> Cells(Sheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);

        Dictionary<CellRef, CellValue> cells = [];
        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                cells[cell.Ref] = cell.Value;
            }
        }

        return cells;
    }

    /// <summary>
    /// A one-sheet values-only model, for the tests that need an engine rather than a fixture.
    /// </summary>
    /// <param name="name">The sheet name.</param>
    /// <param name="dateSystem">The workbook's date system.</param>
    /// <param name="cells">The cells, 1-based.</param>
    /// <returns>The model.</returns>
    internal static WorkbookModel Workbook(
        string name,
        DateSystem dateSystem,
        params (int Row, int Column, CellValue Value)[] cells) =>
        new(dateSystem, [Worksheet(0, 1, name, cells)], [], null, WorkbookDetections.None);

    /// <summary>
    /// A workbook of several sheets, with its defined names — the shape
    /// <see cref="NativeRecalcEngine.LoadWorkbook"/>'s snapshot writer has more than one branch
    /// for.
    /// </summary>
    /// <param name="dateSystem">The workbook's date system.</param>
    /// <param name="sheets">The sheets, in the order the snapshot's sheet plane carries them.</param>
    /// <param name="names">The defined names.</param>
    /// <returns>The model.</returns>
    internal static WorkbookModel Workbook(
        DateSystem dateSystem,
        IReadOnlyList<Sheet> sheets,
        IReadOnlyList<DefinedName> names) =>
        new(dateSystem, sheets, names, null, WorkbookDetections.None);

    /// <summary>
    /// One values-only sheet.
    /// </summary>
    /// <param name="index">
    /// <see cref="Sheet.Index"/> — the position in <c>workbook.xml</c>'s own <c>sheets</c> element,
    /// which FS-01 OPEN-20 says need not be the position in <see cref="WorkbookModel.Sheets"/>.
    /// A test that wants the two to differ says so by passing a number of its own.
    /// </param>
    /// <param name="sheetId">The <c>sheetId</c> attribute.</param>
    /// <param name="name">The sheet name.</param>
    /// <param name="cells">The cells, 1-based. An empty list is a sheet with no cells at all.</param>
    /// <returns>The sheet.</returns>
    internal static Sheet Worksheet(
        int index,
        int sheetId,
        string name,
        IReadOnlyList<(int Row, int Column, CellValue Value)> cells)
    {
        List<Row> rows =
        [
            .. cells
                .GroupBy(static cell => cell.Row)
                .OrderBy(static group => group.Key)
                .Select(static group => new Row(
                    group.Key,
                    null,
                    Hidden: false,
                    CustomHeight: false,
                    StyleXf: 0,
                    CustomFormat: false,
                    OutlineLevel: 0,
                    [
                        .. group
                            .OrderBy(static cell => cell.Column)
                            .Select(static cell => new Cell(
                                new CellRef(cell.Row, cell.Column),
                                cell.Value,
                                XfIndex: null,
                                Formula: null))
                    ])),
        ];

        return new Sheet(
            index,
            sheetId,
            name,
            SheetKind.Worksheet,
            SheetVisibility.Visible,
            RightToLeft: false,
            SheetFormat.Unspecified,
            Columns: [],
            rows,
            Merges: [],
            Hyperlinks: [],
            ConditionalFormatting: [],
            ConditionalFormattingExtensions: [],
            SparklineGroups: [],
            Print: null,
            SheetDetections.None,
            Drawings: []);
    }

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
