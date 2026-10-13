using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.NumberFormats;
using EngineValue = Rendlio.NumberFormats.CellValue;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// FS-01 §4.3's <c>e</c> row and FS-02 §13's <c>Unknown</c> row read as the one composition they
/// claim to be: the reader preserves an unrecognised error literal, and the format engine renders
/// that text.
/// </summary>
/// <remarks>
/// <para><b>Why this suite exists.</b> §4.3 says an unrecognised literal is
/// "rendered as the literal text" and §13 says <c>Unknown</c> "renders the source text preserved by
/// FS-01" — two documents describing one hand-off, and until FS-01 §4.1 gained
/// <see cref="ModelValue.Error.Literal"/> (**OPEN-30 (e)**) the hand-off had no channel. A faithful
/// integrator had nothing to pass <see cref="EngineValue.ForError"/> for that kind and got an
/// <see cref="ArgumentException"/> blaming it for dropping a datum FS-01 never published.</para>
/// <para><b>Why no other suite catches it.</b> Each side is pinned in isolation and each pin
/// passes. <c>BooleanErrorBlankTests</c> hands the engine a literal it wrote itself;
/// <c>ExpectedStringsFixtureTests</c> builds its engine value out of the fixture's own
/// <c>expected-strings.json</c> <c>text</c> field; <c>CellTypesFixtureTests</c> reads the model and
/// never formats it. The seam is only visible to a test that takes the <em>parse</em> as its only
/// input, which is what <see cref="Compose"/> below is — a deliberately dumb integrator that may
/// read nothing but the <see cref="WorkbookModel"/>.</para>
/// <para><b>Why it lives in this project.</b> FS-01's fixtures do, and so does the machinery that
/// reads a committed workbook. Same shape as this project's reach forward to <c>Rendlio.Recalc</c>:
/// the stage that consumes what FS-01 produces is called from here rather than having a second copy
/// of its rules. No <c>ProjectReference</c> was needed for it — <c>Rendlio.Ooxml</c> already
/// references <c>Rendlio.NumberFormats</c> for FS-02 §16's built-in codes and W2103 (see its
/// csproj), so stage 4 was already on this project's compile path; only nothing had used it.</para>
/// </remarks>
public sealed class Fs01Fs02ErrorLiteralCompositionTests
{
    /// <summary>
    /// <c>NUM/bool-error</c> — FS-02 §13's own fixture. Named by path rather than through
    /// <c>NumFixtures</c>, which is compiled into <c>Rendlio.NumberFormats.Tests</c> and is the
    /// generator: this suite reads the committed bytes, which is the whole point of driving it from
    /// the parse.
    /// </summary>
    private const string BoolError = "NUM/bool-error";

    /// <summary>The literal that fixture puts outside §4.3's fourteen, on <c>A19</c> and <c>A20</c>.</summary>
    private const string UnknownLiteral = "#WHAT!";

    [Theory]

    // A19 under `0.00` — §13's Unknown row.
    [InlineData("A19")]

    // A20 under `[Blue]@`, a code that would have rendered otherwise. §13's "ignoring the format
    // code entirely" has to hold for the kind whose text comes from the file too, so the colour
    // override stays null and the text stays the literal.
    [InlineData("A20")]
    public void An_unknown_error_literal_survives_the_parse_and_renders_through_the_engine(
        string reference)
    {
        // The acceptance criterion in one line: parse the committed workbook, format the cell with
        // nothing but what the parse produced, and get the characters the file wrote.
        WorksheetRunResult run = Run();
        FormatResult result = Format(run, reference);

        result.Segments.ShouldBe([new OutText(UnknownLiteral)]);
        result.Class.ShouldBe(ValueClass.Error);
        result.ColorOverride.ShouldBeNull();
        result.NumericHashEligible.ShouldBeFalse();
    }

    [Fact]
    public void The_two_cells_carry_the_literal_on_the_model_and_not_only_in_the_warning()
    {
        // The half that used to be missing, stated on its own so a regression names the cause
        // rather than the symptom: the value the reader produced is the Unknown kind *with* its
        // text. W1018 still quotes it — the diagnostics channel was never the problem — but it is
        // no longer the only place the characters exist.
        WorksheetRunResult run = Run();

        foreach (string reference in (string[])["A19", "A20"])
        {
            Cell(run, reference).Value
                .ShouldBe(new ModelValue.Error(CellError.Unknown, UnknownLiteral));
        }

        run.Count(ParseWarnings.UnknownErrorLiteral).ShouldBe(2);
    }

    [Fact]
    public void The_fourteen_spelled_literals_come_back_from_the_kind_alone()
    {
        // The control, and it is what keeps the assertion above about *preservation* rather than
        // about "the engine echoes whatever it is handed". A2 is `#DIV/0!` (FS-02 §18 row 46), and
        // its model value carries no Literal at all: the text comes from §13's table for the kind.
        // So the two rows of §4.3's `e` mapping are rendered by two different mechanisms, and a
        // reader that started attaching literals to the named kinds would fail here.
        WorksheetRunResult run = Run();

        Cell(run, "A2").Value.ShouldBe(new ModelValue.Error(CellError.Div0));
        ((OutText)Format(run, "A2").Segments.ShouldHaveSingleItem()).Text.ShouldBe("#DIV/0!");
    }

    [Theory]

    // The three this project's other culture fences use. tr-TR is the one with a live hazard on
    // this path — it is the culture whose case fold moves an ASCII letter §4.3's table spells —
    // and de-DE and ar-SA come along as breadth, the way every other fence here carries them.
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_hand_off_from_the_parse_to_the_render_never_reads_the_ambient_culture(
        string culture)
    {
        // FS-00 §3 R4: determinism is a product feature, and this seam is the one place two
        // modules meet over the same characters — the reader's ordinal lookup over §4.3's fourteen
        // and §13's bypass of the format code. Neither module's own fence can see a break here.
        // The sharp case is A2: under tr-TR a case-folding lookup stops recognising `#DIV/0!`
        // (it carries an `I`), and the cell silently becomes `Unknown` carrying its own text —
        // which still *renders* `#DIV/0!`, so only a check that reads the model beside the render
        // tells the two apart. Describe() carries both, which is why it asserts the pair.
        string invariant = Describe();

        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Describe().ShouldBe(invariant);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void A_with_expression_escapes_the_invariant_and_the_format_boundary_is_what_catches_it()
    {
        // `CellValue.Error` checks §4.3's invariant in its primary constructor, and its remarks
        // state plainly that a `with` expression still escapes it — a copy constructor does not
        // re-run a property initializer, and the generated `init` accessor assigns the backing
        // field. That paragraph is the stated reason `Rendlio.NumberFormats` keeps its own check
        // at the format boundary rather than trusting its caller, so both of its halves are
        // pinned here instead of left as prose a later change could quietly falsify.
        ModelValue.Error escaped = new ModelValue.Error(CellError.Div0) with
        {
            Value = CellError.Unknown,
        };

        escaped.Value.ShouldBe(CellError.Unknown);
        escaped.Literal.ShouldBeNull();

        // The half that matters to a consumer: §13 has nothing to print for that value and says
        // so on the argument, rather than rendering an empty cell or the kind's name. This is the
        // engine contract the WI's fifth acceptance criterion holds unchanged — asserted here
        // through the composition, where the reachable path to it actually is.
        var engine = new NumberFormatEngine();
        CompiledFormat general = engine.Compile(
            "General",
            CultureSpec.EnUs,
            date1904: false,
            IndexedPalette.Default.LegacyValues);

        Should.Throw<ArgumentException>(() => engine.Format(Compose(escaped), general))
            .ParamName.ShouldBe("value");
    }

    /// <summary>
    /// Formats one cell of a parsed workbook through the real engine, reading nothing but the
    /// model — the integrator FS-02 §1 describes, in as few lines as it can be written.
    /// </summary>
    /// <param name="run">The parse.</param>
    /// <param name="reference">Which cell, in A1 notation.</param>
    /// <returns>What FS-02 renders for it.</returns>
    private static FormatResult Format(WorksheetRunResult run, string reference)
    {
        WorkbookModel workbook = run.Workbook.ShouldNotBeNull();

        // §6's read is its own stage in this harness — WorksheetRun stops at §4 and §4.1's
        // WorkbookModel does not carry the table yet — so the styles come from StyleRun over the
        // same bytes. The engine assembles one model from both; splitting them here changes
        // nothing about what the cell resolves to, and it is what every other suite that needs a
        // number-format code off a committed workbook does.
        StyleTable styles = StyleRun.BuildFile(RepoPaths.FixtureInput(BoolError)).Table;
        Row row = Row(run, reference);
        Cell cell = row.Cells.Single(candidate =>
            string.Equals(candidate.Ref.ToA1(), reference, StringComparison.Ordinal));

        // §6.2's ladder, then §6.3's id → code lookup: the fixture states one custom numFmt per
        // distinct code, and an id it did not define would be General.
        int numberFormatId = styles
            .Resolve(StyleTable.StyleIndexFor(cell, row, run.Only.Sheet.Columns))
            .NumberFormatId;
        string code = styles.TryGetNumberFormatCode(numberFormatId, out string? stated)
            ? stated
            : "General";

        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            code,
            CultureSpec.EnUs,
            workbook.DateSystem == DateSystem.Date1904,
            styles.Palette.LegacyValues);

        return engine.Format(Compose(cell.Value), compiled);
    }

    /// <summary>
    /// FS-01 §4.1's five kinds mapped onto FS-02 §1's flat value, using the model and nothing else.
    /// </summary>
    /// <param name="value">The parsed value.</param>
    /// <returns>The engine's value.</returns>
    /// <remarks>
    /// <para>Total over the closed hierarchy on purpose: a sixth kind would not compile here, which
    /// is the property <c>ModelRecordTests</c> asserts from the other side. The error arm is the
    /// subject — <see cref="ModelValue.Error.Literal"/> is what it passes as the text, and it has
    /// nowhere else to get one.</para>
    /// <para>The enum cast is licensed by
    /// <c>BooleanErrorBlankTests.The_error_kinds_are_value_for_value_FS01s_own_CellError</c>, which
    /// exists precisely because <c>Rendlio.NumberFormats</c> is a leaf and cannot name
    /// <see cref="CellError"/> (FS-00 §4). Without that pin this line would be the silent-wrong-
    /// literal defect it describes.</para>
    /// </remarks>
    private static EngineValue Compose(ModelValue value) => value switch
    {
        ModelValue.Number number => EngineValue.ForNumber(number.Value),
        ModelValue.Text text => EngineValue.ForText(
            string.Concat(text.Value.Runs.Select(static textRun => textRun.Text))),
        ModelValue.Boolean boolean => EngineValue.ForBoolean(boolean.Value),
        ModelValue.Error error => EngineValue.ForError((ExcelError)(int)error.Value, error.Literal),
        _ => EngineValue.Blank,
    };

    /// <summary>
    /// The seam flattened to text: for each error cell, the model value the reader produced and
    /// the segments the engine rendered from it, side by side.
    /// </summary>
    /// <returns>One line per cell.</returns>
    /// <remarks>
    /// The records are written through their own <c>ToString()</c>, which is safe for exactly
    /// these two — <see cref="ModelValue.Error"/> is an enum and a string and
    /// <see cref="OutText"/> is a string, so neither has a member a culture can format
    /// differently. <c>DetectOnlyContentTests.Describe</c> spells the numbers by hand because its
    /// records carry <c>double</c>s; adding one here would need the same treatment, or the
    /// assertion would be testing this method instead of the seam. The colour is the one member
    /// with numbers in it, and §13 holds it null for all three of these cells — which is itself
    /// part of what the line asserts, so a non-null one has to fail here rather than be hidden.
    /// </remarks>
    private static string Describe()
    {
        WorksheetRunResult run = Run();
        var text = new StringBuilder();

        foreach (string reference in (string[])["A2", "A19", "A20"])
        {
            FormatResult result = Format(run, reference);

            text.Append(CultureInfo.InvariantCulture, $"{reference} {Cell(run, reference).Value} ");
            text.Append(CultureInfo.InvariantCulture, $"class={result.Class} colour={result.ColorOverride} ");
            text.AppendJoin('|', result.Segments);
            text.Append('\n');
        }

        return text.ToString();
    }

    private static WorksheetRunResult Run() =>
        WorksheetRun.BuildFile(RepoPaths.FixtureInput(BoolError));

    private static Cell Cell(WorksheetRunResult run, string reference) =>
        Row(run, reference).Cells.Single(cell =>
            string.Equals(cell.Ref.ToA1(), reference, StringComparison.Ordinal));

    private static Row Row(WorksheetRunResult run, string reference) =>
        run.Only.Sheet.Rows.Single(row =>
            row.Cells.Any(cell =>
                string.Equals(cell.Ref.ToA1(), reference, StringComparison.Ordinal)));
}
