using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// The shared driver for every <c>spec/fixtures/NUM/*/expected-strings.json</c> — one theory case
/// per entry. A later child of the FS-02 front adds a fixture directory and its JSON; this file does
/// not change.
/// </summary>
/// <remarks>
/// The default palette is FS-01 §6.7.1's legacy 56, taken from the real hand-off
/// (<c>IndexedPalette.LegacyValues</c>) rather than transcribed, because it is an input to these
/// tests and never an expectation. A fixture that needs a workbook override states its own.
/// </remarks>
public sealed class ExpectedStringsFixtureTests
{
    private const string Area = "NUM";

    /// <summary>Every case of every NUM fixture, as (fixture id, case index, label).</summary>
    public static TheoryData<string, int, string> Cases
    {
        get
        {
            var data = new TheoryData<string, int, string>();
            foreach (string fixture in RepoPaths.FixturesIn(Area))
            {
                if (!File.Exists(Path.Combine(RepoPaths.Fixture(fixture), ExpectedStrings.FileName)))
                {
                    continue;
                }

                ExpectedStringsFile file = ExpectedStrings.Load(fixture);
                for (int index = 0; index < file.Cases.Length; index++)
                {
                    data.Add(fixture, index, Label(file.Cases[index]));
                }
            }

            return data;
        }
    }

    /// <summary>Every fixture whose workbook this generator writes.</summary>
    public static TheoryData<string> Workbooks => Named(NumFixtures.All);

    /// <summary>Every fixture whose cases must cover its whole workbook.</summary>
    public static TheoryData<string> FullyAsserted => Named(NumFixtures.FullyAsserted);

    [Theory]
    [MemberData(nameof(Cases))]
    public void The_case_produces_what_its_fixture_states(string fixture, int index, string label)
    {
        ExpectedStringsFile file = ExpectedStrings.Load(fixture);
        ExpectedStringsCase item = file.Cases[index];
        ExpectedStringsExpectation expect = item.Expect;
        label.ShouldBe(Label(item));

        CultureSpec culture = ExpectedStrings.Culture(item.Culture ?? file.EngineCulture);
        IReadOnlyList<uint> palette = Palette(file);

        // A fresh engine per case: the §5 memo dedupes a compile-time diagnostic to one occurrence
        // per distinct key per conversion, so a shared engine would make a case's warnings depend on
        // which cases ran before it.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            item.FormatCode,
            culture,
            item.Date1904 ?? file.Date1904,
            palette);

        var raised = new List<FormatDiagnostic>(compiled.Diagnostics);
        var produced = new List<string>(compiled.Diagnostics.Select(static entry => entry.Code));

        // §5 step 6, asserted for every rejecting case in every fixture rather than case by case:
        // a rejected code compiles to the substitute program and nothing else.
        if (produced.Contains(NumberFormatWarnings.InvalidFormatCode)
            || produced.Contains(NumberFormatWarnings.FormatCodeTooLong))
        {
            ShouldBeTheGeneralSubstitute(compiled, item.FormatCode);
        }

        if (expect.Segments is not null)
        {
            FormatResult result = engine.Format(ExpectedStrings.Cell(item.Value), compiled);
            raised.AddRange(result.Diagnostics);
            produced.AddRange(result.Diagnostics.Select(static entry => entry.Code));
            AssertRendering(expect, result);
        }
        else
        {
            AssertCompileTierIsWellFormed(expect);
        }

        produced.Order(StringComparer.Ordinal).ShouldBe(
            expect.Warnings.Order(StringComparer.Ordinal),
            customMessage: $"{fixture} case {index.ToString(CultureInfo.InvariantCulture)} "
                + $"('{item.FormatCode}') produced [{string.Join(", ", produced)}] and the fixture "
                + $"states [{string.Join(", ", expect.Warnings)}]. `warnings` is the exact multiset "
                + "the case must produce; an empty array means the case must be silent.");

        AssertReport(fixture, index, item, raised);
    }

    /// <summary>
    /// The <c>cell</c> binding is only worth carrying if it names the code and the value it claims
    /// to. The workbook writer and the JSON are two hand-maintained lists, so this is the double
    /// entry that keeps them from drifting before the end-to-end tier that will read the workbook
    /// exists.
    /// </summary>
    /// <remarks>
    /// The value half runs through the cell's own kind, because FS-02 §12 and §13 vary the kind as
    /// well as the code: a case that named the right code against the wrong kind of value would be
    /// green on the code alone and wrong at the end-to-end tier.
    /// </remarks>
    /// <param name="fixture">The fixture id.</param>
    [Theory]
    [MemberData(nameof(Workbooks))]
    public void Every_cell_binding_names_the_workbook_cell_carrying_that_code(string fixture)
    {
        IReadOnlyList<NumFixtureCell> cells = NumFixtures.Cells(fixture);
        int bound = 0;
        foreach (ExpectedStringsCase item in ExpectedStrings.Load(fixture).Cases)
        {
            if (item.Cell is null)
            {
                continue;
            }

            string[] parts = item.Cell.Split('!');
            parts.Length.ShouldBe(2, item.Cell);
            parts[0].ShouldBe("Sheet1", item.Cell);

            int index = Row(parts[1]) - 1;
            (index >= 0 && index < cells.Count).ShouldBeTrue(
                $"{item.Cell} is not a cell {fixture}'s generator writes.");
            NumFixtures.CellReference(index).ShouldBe(parts[1], item.Cell);
            cells[index].Code.ShouldBe(
                item.FormatCode,
                customMessage: $"{item.Cell} carries '{cells[index].Code}' in NumFixtures but the "
                    + $"case states '{item.FormatCode}'.");

            // The value is half of what a §7 case asserts and all of what a §13 case asserts, so
            // it is bound as tightly as the code: a case rendering a different value from the one
            // the workbook holds would be green here and wrong at the end-to-end tier.
            AssertValueBinding(cells[index], item, item.Cell);
            bound++;
        }

        bound.ShouldBeGreaterThan(0, fixture);
    }

    /// <summary>
    /// A code in one of the fully-asserted workbooks that no case reaches is a cell nothing is
    /// about. (<see cref="NumFixtures.CacheDeterminism"/> is deliberately the other way round: ten
    /// thousand codes, a handful of them spot-checked here and all of them swept by
    /// <see cref="CacheDeterminismFixtureTests"/>.)
    /// </summary>
    /// <param name="fixture">The fixture id.</param>
    [Theory]
    [MemberData(nameof(FullyAsserted))]
    public void Every_code_a_fully_asserted_fixture_carries_is_reached_by_a_case(string fixture)
    {
        // Distinct, because one cell may carry more than one case: NUM/grouping-scaling asserts its
        // `#,##0` cell twice, under two cultures, which is what makes the culture the only variable.
        ExpectedStrings.Load(fixture).Cases
            .Select(static item => item.Cell)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
                Enumerable.Range(0, NumFixtures.Cells(fixture).Count)
                    .Select(static index => "Sheet1!" + NumFixtures.CellReference(index))
                    .Order(StringComparer.Ordinal),
                customMessage: fixture);
    }

    /// <summary>
    /// <see cref="NumFixtures.General11Char"/> is the mirror image of the grammar fixture: one code
    /// — numFmtId 0, which FS-02 §16 pins to <c>General</c> — over many values, rather than one
    /// value over many codes. So the double entry that keeps its JSON and its workbook from drifting
    /// is over the <em>values</em>, and it runs in both directions: every cell the generator writes
    /// is asserted by the case bound to it, and no case claims a cell or a value the workbook does
    /// not carry.
    /// </summary>
    [Fact]
    public void Every_cell_of_the_General_fixture_is_asserted_against_the_value_it_carries()
    {
        IReadOnlyList<double> values = NumFixtures.General11CharValues;
        ExpectedStringsCase[] cases = ExpectedStrings.Load(NumFixtures.General11Char).Cases;

        cases.Length.ShouldBe(
            values.Count,
            customMessage: "Every cell NumFixtures writes for this fixture is one case, in order.");

        for (int index = 0; index < cases.Length; index++)
        {
            ExpectedStringsCase item = cases[index];
            item.Cell.ShouldBe("Sheet1!" + NumFixtures.CellReference(index));

            // §16: the workbook declares no numFmt at all, so the code the cell carries is the one
            // the built-in table resolves id 0 to. That resolution is FS-01 §6.3's, which is why the
            // case states the code rather than the id.
            item.FormatCode.ShouldBe("General", item.Cell);
            item.Value.Kind.ShouldBe("number", item.Cell);
            item.Value.Number.ShouldBe(values[index], item.Cell);
        }
    }

    /// <summary>
    /// <see cref="NumFixtures.Colors"/> is the one NUM workbook that declares its own palette, so
    /// its JSON's <c>palette</c> field and its styles part's <c>colors/indexedColors</c> are two
    /// hand-maintained lists of the same thing. This is the double entry between them, and it runs
    /// through the real FS-01 §6.7.1 hand-off rather than re-implementing the override rule: what
    /// the driver passes to <c>Compile</c> has to be what a conversion of these bytes would pass.
    /// </summary>
    [Fact]
    public void The_colour_fixtures_palette_is_the_one_its_own_workbook_declares()
    {
        // `@rgb` is ARGB as the styles part writes it (`FF0A0202`); Rgba is FS-00 §6's 0xRRGGBBAA,
        // and WithOverride forces every entry opaque, so only the low 24 bits carry.
        var resolved = IndexedPalette.WithOverride(
        [
            .. NumFixtures.ColorsPaletteOverride.Select(static rgb => Rgba.FromRgb(
                uint.Parse(rgb[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture))),
        ]);

        ExpectedStringsFile file = ExpectedStrings.Load(NumFixtures.Colors);
        string[] stated = file.Palette.ShouldNotBeNull(
            "NUM/colors asserts colours against a workbook palette, so its JSON has to state one.");

        stated.Select(ExpectedStrings.Color).ShouldBe(
            resolved.LegacyValues,
            customMessage: "The JSON's `palette` and NumFixtures.ColorsPaletteOverride describe the "
                + "same 56 entries; one of the two moved.");
    }

    /// <summary>
    /// A guard on the driver itself: a <see cref="Cases"/> that silently found nothing would make
    /// every theory above vacuous and the suite would still be green. Driven off
    /// <see cref="NumFixtures.All"/> so a fixture the generator gains is covered without an edit
    /// here.
    /// </summary>
    [Fact]
    public void The_driver_finds_every_fixture_the_generator_owns()
    {
        var fixtures = RepoPaths.FixturesIn(Area).ToList();

        foreach (string fixture in NumFixtures.All)
        {
            fixtures.ShouldContain(fixture);
        }

        // At least one case per cell of every fully-asserted workbook, plus every cell of the
        // General fixture: a driver that found only some of the JSON files would leave the rest of
        // the front's fixtures silently unrun.
        Cases.Count.ShouldBeGreaterThanOrEqualTo(
            NumFixtures.FullyAsserted.Sum(static fixture => NumFixtures.Cells(fixture).Count)
            + NumFixtures.General11CharValues.Count);
    }

    /// <summary>
    /// The value half of a <c>cell</c> binding: the kind the JSON spells for that cell, then the
    /// member of that kind. FS-02 §13 ignores the format code entirely, so for a boolean, an error
    /// or a blank the value is the <em>whole</em> of what the case is about.
    /// </summary>
    private static void AssertValueBinding(
        NumFixtureCell cell,
        ExpectedStringsCase item,
        string where)
    {
        item.Value.Kind.ShouldBe(JsonKind(cell.Kind), where);

        switch (cell.Kind)
        {
            case NumFixtureCellKind.Number:
                item.Value.Number.ShouldBe(
                    cell.Number,
                    customMessage: $"{where} carries {cell.Number} in NumFixtures but the case "
                        + $"states {item.Value.Number}.");
                break;

            case NumFixtureCellKind.Text:
                item.Value.Text.ShouldBe(cell.Text, where);
                break;

            case NumFixtureCellKind.Boolean:
                item.Value.Value.ShouldBe(cell.Boolean, where);
                break;

            case NumFixtureCellKind.Error:
                // The workbook carries the literal and the case carries the kind, so the two are
                // tied through what §13 renders: an error cell displays its literal, so the segment
                // the case states IS the literal the workbook wrote. No mapping table on either
                // side, which is what keeps this from agreeing with the engine's own.
                SoleText(item).ShouldBe(cell.Text, where);
                if (string.Equals(item.Value.Error, nameof(ExcelError.Unknown), StringComparison.Ordinal))
                {
                    item.Value.Text.ShouldBe(cell.Text, where);
                }

                break;

            default:
                item.Value.Text.ShouldBeNull(where);
                item.Value.Number.ShouldBeNull(where);
                item.Value.Value.ShouldBeNull(where);
                break;
        }
    }

    /// <summary>
    /// The other half of "no silent approximation": what the compat report will <em>say</em> about
    /// the case, not only what the engine returned. FS-02 §1's seam is executed by
    /// <see cref="Fs02ReportAdapter"/> and the resulting <c>features</c> array is compared against
    /// the fixture's, exhaustively — a case stating none must record none.
    /// </summary>
    /// <param name="fixture">The fixture id, for the failure message.</param>
    /// <param name="index">The case index, for the failure message.</param>
    /// <param name="item">The case.</param>
    /// <param name="raised">Every diagnostic the case produced, compile-time and per-occurrence.</param>
    private static void AssertReport(
        string fixture,
        int index,
        ExpectedStringsCase item,
        IReadOnlyList<FormatDiagnostic> raised)
    {
        ExpectedStringsFeature[] stated = item.Expect.Features ?? [];
        foreach (ExpectedStringsFeature entry in stated)
        {
            Features.IsRegistered(entry.Id).ShouldBeTrue(
                customMessage: $"'{entry.Id}' is not in spec/features.yaml; a fixture may only name "
                    + "an id the registry carries.");
            entry.Count.ShouldBeGreaterThan(0, entry.Id);
        }

        CompatibilityReport report = Fs02ReportAdapter.BuildReport(item.FormatCode, raised);

        report.Features.Select(static entry => Describe(entry.Id, entry.Status.ToString(), entry.Count))
            .ShouldBe(
                stated.Select(static entry => Describe(entry.Id, entry.Status, entry.Count)),
                customMessage: $"{fixture} case {index.ToString(CultureInfo.InvariantCulture)} "
                    + $"('{item.FormatCode}') reports "
                    + $"[{string.Join(", ", report.Features.Select(static e => Describe(e.Id, e.Status.ToString(), e.Count)))}] "
                    + "through FS-02 §1's seam and the fixture states "
                    + $"[{string.Join(", ", stated.Select(static e => Describe(e.Id, e.Status, e.Count)))}]. "
                    + "`features` is the exact set, ordered by (id, status); absent means none.");

        // FS-09 §4's ladder, as the report itself resolves it. An `unsupported` occurrence outranks
        // every warning, and FS-00 §8 maps that verdict to exit code 2 — the consequence the
        // detect-and-report contract exists to produce, asserted wherever a case records one rather
        // than in one place that could stop covering the cases.
        bool unsupported = report.Features.Any(
            static entry => entry.Status == FeatureStatus.Unsupported);
        if (unsupported)
        {
            report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent, item.FormatCode);
            report.Result.ExitCode.ShouldBe(2, item.FormatCode);
        }
        else
        {
            report.Result.Status.ShouldNotBe(ReportStatus.UnsupportedContent, item.FormatCode);
            report.Result.ExitCode.ShouldNotBe(2, item.FormatCode);
        }
    }

    private static string Describe(string id, string status, int count) =>
        $"{id} {status} x{count.ToString(CultureInfo.InvariantCulture)}";

    private static void AssertRendering(ExpectedStringsExpectation expect, FormatResult result)
    {
        ExpectedStringsSegment[] segments = expect.Segments!;
        ExpectedStrings.Describe(result.Segments).ShouldBe(ExpectedStrings.Describe(segments));
        result.Segments.Count.ShouldBe(segments.Length);
        for (int index = 0; index < segments.Length; index++)
        {
            switch (segments[index])
            {
                case { Text: string text }:
                    result.Segments[index].ShouldBe(new OutText(text));
                    break;

                case { Fill: string fill }:
                    fill.Length.ShouldBe(1, fill);
                    result.Segments[index].ShouldBe(new OutFill(fill[0]));
                    break;

                case { Skip: string skip }:
                    skip.Length.ShouldBe(1, skip);
                    result.Segments[index].ShouldBe(new OutSkip(skip[0]));
                    break;

                default:
                    throw new InvalidOperationException(
                        "A segment names exactly one of text, fill or skip.");
            }
        }

        if (expect.Class is string valueClass)
        {
            result.Class.ShouldBe(Enum.Parse<ValueClass>(valueClass, ignoreCase: false));
        }

        if (expect.NumericHashEligible is bool eligible)
        {
            result.NumericHashEligible.ShouldBe(eligible);
        }

        if (expect.ColorOverrideStated)
        {
            result.ColorOverride.ShouldBe(
                expect.ColorOverride is null ? null : ExpectedStrings.Color(expect.ColorOverride));
        }
    }

    /// <summary>
    /// A compile-tier case states no rendering, so stating half of one is a case whose author meant
    /// to assert something the driver never checks.
    /// </summary>
    private static void AssertCompileTierIsWellFormed(ExpectedStringsExpectation expect)
    {
        expect.Class.ShouldBeNull(
            "A case with no `segments` is compile tier and asserts no rendering; drop `class` or add `segments`.");
        expect.NumericHashEligible.ShouldBeNull(
            "A case with no `segments` is compile tier; drop `numericHashEligible` or add `segments`.");
        expect.ColorOverrideStated.ShouldBeFalse(
            "A case with no `segments` is compile tier; drop `colorOverride` or add `segments`.");
    }

    private static void ShouldBeTheGeneralSubstitute(CompiledFormat compiled, string formatCode)
    {
        compiled.Sections.Length.ShouldBe(1, formatCode);
        compiled.Sections[0].Kind.ShouldBe(SectionKind.General, formatCode);
        compiled.Sections[0].Tokens.ShouldBe([GeneralToken.Instance], formatCode);
        compiled.Sections[0].Condition.ShouldBeNull(formatCode);
        compiled.Sections[0].Number.ShouldBeNull(formatCode);
        compiled.Sections[0].Color.ShouldBeNull(formatCode);
        compiled.HasConditions.ShouldBeFalse(formatCode);
        compiled.TextSectionIndex.ShouldBe(CompiledFormat.NoTextSection, formatCode);
        compiled.Diagnostics.Count.ShouldBe(
            1,
            customMessage: $"'{formatCode}' was rejected, and §5 step 6's substitute carries only "
                + "the rejection: the decisions the tokenizer recorded describe sections the "
                + "program does not have.");
    }

    /// <summary>The <c>value.kind</c> string the JSON spells a generator kind as.</summary>
    private static string JsonKind(NumFixtureCellKind kind) => kind switch
    {
        NumFixtureCellKind.Number => "number",
        NumFixtureCellKind.Text => "text",
        NumFixtureCellKind.Boolean => "boolean",
        NumFixtureCellKind.Error => "error",
        _ => "blank",
    };

    /// <summary>The one glyph run a case expects, for a case that expects exactly one.</summary>
    private static string? SoleText(ExpectedStringsCase item) =>
        item.Expect.Segments is [{ Text: string text }] ? text : null;

    private static IReadOnlyList<uint> Palette(ExpectedStringsFile file) =>
        file.Palette is null
            ? IndexedPalette.Default.LegacyValues
            : [.. file.Palette.Select(ExpectedStrings.Color)];

    private static TheoryData<string> Named(IEnumerable<string> fixtures)
    {
        var data = new TheoryData<string>();
        foreach (string fixture in fixtures)
        {
            data.Add(fixture);
        }

        return data;
    }

    private static int Row(string reference)
    {
        reference[0].ShouldBe('A', reference);
        return int.Parse(reference[1..], CultureInfo.InvariantCulture);
    }

    private static string Label(ExpectedStringsCase item)
    {
        string row = item.Row is int number
            ? "§18 row " + number.ToString(CultureInfo.InvariantCulture) + ": "
            : string.Empty;
        string code = item.FormatCode.Length <= 40 ? item.FormatCode : item.FormatCode[..40] + "…";
        return row + "'" + code + "'";
    }
}
