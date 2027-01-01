using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Engine;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// <c>spec/fixtures/REC/calculated-cells</c>: a workbook as a program writes it, 3,673 formulas without a result,
/// calculated and compared cell by cell with Excel.
/// </summary>
/// <remarks>
/// <c>results.tsv</c> holds the formulas and Excel's results, read off by
/// <c>tools/oracle-probe/fs11-calculated-cells.ps1</c>. Nothing in it is refused, so all of it is calculated or the
/// first test fails with the reasons.
/// </remarks>
public sealed partial class CalculatedCellsTests
{
    private const string Fixture = "spec/fixtures/REC/calculated-cells";

    /// <summary>
    /// Functions that go by powers, logarithms, squares and angles, and may differ from Excel past the twelfth
    /// digit (FS-11 §7). The others give the same fifteen digits.
    /// </summary>
    private static readonly string[] Computed =
    [
        "ACOS", "ASIN", "ATAN", "ATAN2", "AVEDEV", "CORREL", "COS", "COSH", "COVAR", "CUMIPMT", "CUMPRINC", "DEVSQ",
        "EFFECT", "FORECAST", "FV", "GEOMEAN", "HARMEAN", "INTERCEPT", "IPMT", "LOG", "MIRR", "NOMINAL", "NPER", "NPV",
        "PMT", "POWER", "PPMT", "PV", "RSQ", "SIN", "SINH", "SLOPE", "STDEV", "STDEVP", "TAN", "TANH", "TRIMMEAN",
        "VAR", "VARP",
    ];

    /// <summary>These two are searched, by Excel too.</summary>
    private static readonly string[] Searched = ["IRR", "RATE"];

    [Fact]
    public void Every_cell_is_what_Excel_has()
    {
        (WorkbookModel workbook, _) = Calculated(new DateOnly(2026, 12, 30));
        List<string> wrong = [];
        int compared = 0;

        foreach ((string sheet, CellRange cells, string formula, string[] results) in Lines())
        {
            Dictionary<CellRef, CellValue> values = Values(workbook, sheet);
            int at = 0;
            for (int row = cells.From.Row1; row <= cells.To.Row1; row++)
            {
                for (int column = cells.From.Col1; column <= cells.To.Col1; column++)
                {
                    var cell = new CellRef(row, column);
                    string ours = values.TryGetValue(cell, out CellValue? value) ? Code(value) : "nothing";
                    string excel = results[at++];
                    compared++;
                    if (!IsSame(excel, ours, formula))
                    {
                        wrong.Add($"{sheet}!{cell.ToA1()} ={formula}: Excel {excel}, ours {ours}");
                    }
                }
            }
        }

        compared.ShouldBeGreaterThan(3_950);
        wrong.ShouldBeEmpty(string.Join('\n', wrong.Take(40)));
    }

    /// <summary>The published list says of each function where its results in Excel are.</summary>
    [Fact]
    public void Every_function_of_the_list_stands_in_the_row_it_names()
    {
        ILookup<int, string> rows = Lines().Where(static line => line.Sheet == "Functions")
            .ToLookup(static line => line.Cells.From.Row1, static line => line.Formula);
        List<string> wrong = [];
        foreach (ProfileFunction function in RecalcProfile.Published.Scopes[RecalcProfile.StrictV1Scope])
        {
            if (function.Name is "NOW" or "TODAY")
            {
                // No file can hold what they come to; the test below has them.
                function.CertifiedBy.ShouldStartWith("REC/format-eval-certify-date#row");
                continue;
            }

            Match named = RowName().Match(function.CertifiedBy);
            bool isThere = named.Success
                && rows[int.Parse(named.Groups[1].Value, CultureInfo.InvariantCulture)]
                    .All(formula => CallsOf(formula).Contains(function.Name));
            if (!isThere)
            {
                wrong.Add($"{function.Name}: {function.CertifiedBy}");
            }
        }

        wrong.ShouldBeEmpty();
        rows.Count.ShouldBe(RecalcProfile.Published.Scopes[RecalcProfile.StrictV1Scope].Count - 2);
    }

    /// <summary><c>TODAY</c> and <c>NOW</c> are the date the run was given, and nothing else moves with it.</summary>
    [Fact]
    public void The_date_of_the_run_is_today()
    {
        WorkbookModel book = Calculated(new DateOnly(2026, 12, 30)).Workbook;
        Sheet one = book.Sheets[0] with
        {
            Rows = [new Row(1, null, false, false, 0, false, 0, [Asks(1, "TODAY()"), Asks(2, "NOW()"), Asks(3, "YEAR(TODAY())&TEXT(A1,\"-mm-dd\")")])],
            Tables = [],
        };

        foreach ((DateOnly date, double serial, string text) in new[]
        {
            (new DateOnly(2026, 9, 11), NativeShim.ReferenceSerial1900, "2026-09-11"),
            (new DateOnly(2000, 1, 1), 36_526d, "2000-01-01"),
        })
        {
            using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
            RecalculationResult result = Recalculation.Run(
                book with { Sheets = [one], DefinedNames = [] },
                [one],
                (out string? why) =>
                {
                    NativeRecalcEngine.TryCreate(
                        EvalOptions.For(date, DateSystem.Date1900, ResourceLimits.Defaults), out NativeRecalcEngine? engine, out why);
                    return engine;
                },
                RecalcProfile.Published,
                static (value, format) => EngineValue.OfText(
                    DateTime.FromOADate(value.Number)
                        .ToString(format.Replace("mm", "MM", StringComparison.Ordinal), CultureInfo.InvariantCulture)),
                governor);

            result.Refusals.ShouldBeEmpty();
            result.Workbook!.Sheets[0].Rows[0].Cells.Select(static cell => Code(cell.Value))
                .ShouldBe([$"n:{serial}", $"n:{serial}", $"s:{text}"]);
        }

        static Cell Asks(int column, string text) => new(
            new CellRef(1, column), CellValue.Blank.Instance, null, new CellFormula(FormulaKind.Normal, false, text));
    }

    /// <summary>
    /// Two things a file can hold beside a formula and that are easily handed over wrong: a table without a header, whose first
    /// row is data, and what an array formula filled the last time, which is no cell of its own.
    /// </summary>
    [Fact]
    public void A_table_without_a_header_and_old_results_of_an_array_are_read_for_what_they_are()
    {
        WorkbookModel book = Calculated(new DateOnly(2026, 12, 30)).Workbook;
        CellRange three = new(new CellRef(1, 1), new CellRef(3, 1));
        Cell[] cells = [Holds(1, 1, 1), Holds(2, 1, 20), Holds(3, 1, 300), Holds(2, 3, 9_000), Holds(3, 3, 9_000)];
        Sheet sheet = book.Sheets[0] with
        {
            Rows = [.. cells.GroupBy(static cell => cell.Ref.Row1).Select(static row => new Row(row.Key, null, false, false, 0, false, 0, [.. row]))],
            Tables = [new SheetTable("Parts", three, HeaderRow: false, TotalRow: false, Style: null) { Columns = ["Price"] }],
        };
        (int Row, int Column, string Text, CellRange? Fills)[] formulas =
        [
            (1, 2, "SUM(Parts[Price])", null),
            (1, 3, "A1:A3*2", new CellRange(new CellRef(1, 3), new CellRef(3, 3))),
            (1, 4, "SUM(C1:C3)", null),
        ];
        using NativeRecalcEngine engine = NativeShim.Engine();
        using IFormulaCalculation calculation = engine.LoadFormulas(
            book with { Sheets = [sheet], DefinedNames = [] },
            [.. formulas.Select(static one => new FormulaCell(new SheetCell(0, new CellRef(one.Row, one.Column)), one.Text, null, one.Fills))],
            static () => { });

        calculation.Facts.Refusals.ShouldBeEmpty();
        calculation.Calculate(100, static (_, _) => null)
            .ToDictionary(static one => one.At.Cell.ToA1(), static one => one.Value.Number)
            .ShouldBe(
                new Dictionary<string, double> { ["B1"] = 321, ["C1"] = 2, ["C2"] = 40, ["C3"] = 600, ["D1"] = 642 },
                ignoreOrder: true);

        static Cell Holds(int row, int column, double value) => new(new CellRef(row, column), new CellValue.Number(value), null, null);
    }

    /// <summary>What a person gets of a workbook a program wrote: a document with the numbers in it, and nothing to report.</summary>
    [Fact]
    public void The_report_says_that_it_was_calculated()
    {
        (_, CompatibilityReport report) = Calculated(new DateOnly(2026, 12, 30));

        int cells = Lines().Sum(static line => line.Results.Length);
        report.Formulas.RecalcMode.ShouldBe(RecalcMode.StrictV1);
        report.Formulas.ClosureSize.ShouldBe(cells);
        report.Warnings.Single(static one => one.Code == RecalcWarnings.FormulasCalculated).Severity
            .ShouldBe(WarningSeverity.Info);
        report.Warnings.ShouldNotContain(static one => one.Code == RecalcWarnings.MissingCachedResult);
    }

    /// <summary>
    /// One formula of 7,500 characters shared by 20,000 cells: 90 kilobytes of a file, and minutes to read them.
    /// The caller is asked again and again whether it still wants them.
    /// </summary>
    [Fact]
    public void Reading_formulas_ends_when_the_caller_says_so()
    {
        WorkbookModel book = Calculated(new DateOnly(2026, 12, 30)).Workbook;
        string text = string.Concat(Enumerable.Repeat("A1+", 2_500)) + "1";
        FormulaCell[] formulas =
        [
            new FormulaCell(new SheetCell(0, new CellRef(1, 9)), text),
            .. Enumerable.Range(2, 20_000).Select(static row => new FormulaCell(new SheetCell(0, new CellRef(row, 9)), null, 0)),
        ];
        using var stop = new CancellationTokenSource();
        using NativeRecalcEngine engine = NativeShim.Engine();
        int looks = 0;

        Should.Throw<OperationCanceledException>(() => engine.LoadFormulas(
            book,
            formulas,
            () =>
            {
                if (++looks == 5)
                {
                    stop.Cancel();
                }

                stop.Token.ThrowIfCancellationRequested();
            }));

        looks.ShouldBe(5);
    }

    /// <summary>A calculation does not need the engine any more that read its formulas, and once it is closed it is gone.</summary>
    [Fact]
    public void A_calculation_outlives_its_engine_and_ends_once()
    {
        WorkbookModel book = Calculated(new DateOnly(2026, 12, 30)).Workbook;
        var at = new SheetCell(0, new CellRef(1, 200));
        NativeRecalcEngine engine = NativeShim.Engine();
        IFormulaCalculation calculation = engine.LoadFormulas(book, [new FormulaCell(at, "SUM(40,2)")], static () => { });
        TextFunction none = static (_, _) => null;

        Should.Throw<ArgumentOutOfRangeException>(() => calculation.Calculate(0, none));
        Should.Throw<ArgumentNullException>(() => calculation.Calculate(1, null!));
        engine.Dispose();
        calculation.Calculate(10, none).ShouldBe([new CalculatedCell(at, EngineValue.OfNumber(42))]);
        calculation.Calculate(10, none).ShouldBeEmpty();

        calculation.Dispose();
        calculation.Dispose();
        Should.Throw<ObjectDisposedException>(() => calculation.Calculate(10, none));
    }

    private static (WorkbookModel Workbook, CompatibilityReport Report) Calculated(DateOnly date)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(File("input.xlsx"), governor);
        var report = new ReportBuilder(EngineWarnings.Messages);
        try
        {
            LoadedWorkbook loaded = WorkbookLoading.Load(
                package, governor, report, calculation: new WorkbookCalculationRequest(RecalcMode.StrictV1, date));
            return (loaded.Workbook, Sealed(report, loaded.Formulas));
        }
        catch (FormulasRefusedException)
        {
            throw new InvalidOperationException(string.Join(
                '\n',
                Sealed(report, FormulaReport.None).Warnings.Where(static one => one.Code.StartsWith("W61", StringComparison.Ordinal))
                    .Select(static one => $"{one.Message} [{one.Location?.Sheet}!{one.Location?.Ref}]")));
        }
    }

    private static string File(string name) => Path.Combine(NativeShim.RepoRoot, Fixture, name);

    private static CompatibilityReport Sealed(ReportBuilder report, FormulaReport formulas) =>
        report.Build(new ReportEnvelope(
            RendlioBuild.Engine, new InputInfo(new string('0', 64), 0, null), [], ReportMode.Diagnose, 0, formulas, Timings.Zero));

    private static IEnumerable<(string Sheet, CellRange Cells, string Formula, string[] Results)> Lines()
    {
        string formula = string.Empty;
        foreach (string line in System.IO.File.ReadLines(File("results.tsv")))
        {
            string[] parts = line.Split('\t');
            formula = parts[2] == "^" ? formula : parts[2];
            DefinedNameGrammar.TryParse("S!" + parts[1], out IReadOnlyList<NameArea>? area).ShouldBeTrue(line);
            yield return (parts[0], area![0].Range, formula, parts[3..]);
        }
    }

    private static readonly Dictionary<(WorkbookModel, string), Dictionary<CellRef, CellValue>> Read = [];

    private static Dictionary<CellRef, CellValue> Values(WorkbookModel workbook, string sheet)
    {
        lock (Read)
        {
            if (!Read.TryGetValue((workbook, sheet), out Dictionary<CellRef, CellValue>? values))
            {
                values = workbook.Sheets.Single(one => one.Name == sheet).Rows.SelectMany(static row => row.Cells)
                    .ToDictionary(static cell => cell.Ref, static cell => cell.Value);
                Read[(workbook, sheet)] = values;
            }

            return values;
        }
    }

    private static string Code(CellValue value) => value switch
    {
        CellValue.Number number => "n:" + number.Value.ToString("R", CultureInfo.InvariantCulture),
        CellValue.Boolean truth => truth.Value ? "b:1" : "b:0",
        CellValue.Error error => "e:" + error.Value,
        CellValue.Text text => "s:" + string.Concat(text.Value.Runs.Select(static run => run.Text))
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal),
        _ => "nothing",
    };

    private static bool IsSame(string excel, string ours, string formula)
    {
        if (excel == ours)
        {
            return true;
        }

        if (!excel.StartsWith("n:", StringComparison.Ordinal) || !ours.StartsWith("n:", StringComparison.Ordinal))
        {
            return false;
        }

        double theirs = double.Parse(excel[2..], CultureInfo.InvariantCulture);
        double mine = double.Parse(ours[2..], CultureInfo.InvariantCulture);
        if (theirs.ToString("E14", CultureInfo.InvariantCulture) == mine.ToString("E14", CultureInfo.InvariantCulture))
        {
            return true;
        }

        HashSet<string> calls = CallsOf(formula);
        double allowed = calls.Overlaps(Searched) ? 1e-9
            : calls.Overlaps(Computed) || formula.Contains('^', StringComparison.Ordinal) ? 1e-12
            : 0;
        return Math.Abs(theirs - mine) <= allowed * Math.Abs(theirs);
    }

    private static HashSet<string> CallsOf(string formula) =>
        [.. Call().Matches(formula).Select(static match => match.Groups[1].Value)];

    [GeneratedRegex(@"(?:_xlfn\.)?([A-Z][A-Z0-9.]*)\(")]
    private static partial Regex Call();

    [GeneratedRegex(@"^REC/calculated-cells#row([0-9]+)$")]
    private static partial Regex RowName();
}
