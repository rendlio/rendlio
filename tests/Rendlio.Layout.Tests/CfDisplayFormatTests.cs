using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using EngineValue = Rendlio.NumberFormats.CellValue;
using ModelValue = Rendlio.Model.CellValue;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §6 step 3's last clause as a wiring: "<c>numFmt</c> replaces the format code used by FS-02
/// to produce the cell's display text".
/// </summary>
/// <remarks>
/// <para><b>What a code comparison cannot reach.</b> <c>DxfMergeFixtureTests</c> already asserts that
/// <see cref="CfComposition.Compose"/> puts the claimed code on the record and that the two codes
/// print different strings. What is asserted here is the <em>route</em>: that the code the display
/// production compiles is the composed one, seen from inside the format engine rather than inferred
/// from two strings differing. A paint site that read the cell's own <c>numFmtId</c> instead would
/// render every CF-formatted cell unconditionally and lose the facet in silence — the C-TEXT-NUM band
/// of this front's acceptance chain.</para>
/// <para><b>The chain past the string is FS-03's and is not asserted here.</b> A changed display
/// changes the measured width, which changes an auto row height, which changes the page count
/// (C-PAGE-COUNT). FS-03 §8's measurement and §6's pagination do not exist on this base, so what this
/// class can pin is the string and its length — and it does, because the length is the input that
/// measurement takes.</para>
/// <para><b>The fixture is <c>CF/dxf-merge</c> and its README is the map.</b> <c>B1</c> holds 1234.5
/// under a base format of <c>General</c> and a claim of <c>0.00%</c>; <c>A1</c> is the composition
/// column and carries a <c>#,##0.00</c> claim over a base of <c>0.000</c>; <c>A2</c> holds no value,
/// so no rule matches it and it keeps its base whole. All three are used below and none is
/// assumed — each is read off the parse first.</para>
/// </remarks>
public sealed class CfDisplayFormatTests
{
    /// <summary>A thousands-separated code with two decimals — FS-02 §16's built-in id 4.</summary>
    private const string ThousandsCode = "#,##0.00";

    /// <summary>An ISO date code, which turns a serial into a date and makes the display much wider.</summary>
    private const string DateCode = "yyyy-mm-dd";

    [Fact]
    public void The_code_the_engine_compiles_is_the_composed_one_and_not_the_cells_own()
    {
        // The route, watched from inside FS-02. B1's base format is General and its rule claims
        // 0.00%, so the two codes are distinguishable — and the decorator records what was handed
        // over rather than what came back, which is the difference between asserting the wiring and
        // asserting that two strings differ.
        CfRunResult run = Run();

        run.BaseAt("B1").NumberFormatCode.ShouldBe("General");
        run.ComposedAt("B1").NumberFormatCode.ShouldBe("0.00%");

        var engine = new RecordingEngine();
        Display(run, engine).CompiledFor(run.ComposedAt("B1"));
        engine.Compiled.ShouldBe(["0.00%"]);

        // And the base code is what the same wiring compiles when it is handed the base record — so
        // "0.00% was compiled" is the claim reaching it and not this type having a favourite code.
        var control = new RecordingEngine();
        Display(run, control).CompiledFor(run.BaseAt("B1"));
        control.Compiled.ShouldBe(["General"]);
    }

    [Fact]
    public void A_claimed_code_changes_the_rendered_string_and_the_base_code_stands_where_none_is_claimed()
    {
        // §6 step 3 end to end through the wiring, on the fixture's own claim. B1 holds 1234.5, whose
        // General rendering is "1234.5" and whose 0.00% rendering is "123450.00%" — two strings that
        // differ in every character and in length, which is what a measurement would see.
        CfRunResult run = Run();
        CfDisplayFormat display = Display(run);

        Text(display, run, "B1", run.BaseAt("B1")).ShouldBe("1234.5");
        Text(display, run, "B1", run.ComposedAt("B1")).ShouldBe("123450.00%");

        // A2 holds no value, so `notContainsBlanks` does not match it and no rule claims anything —
        // the README's own control for "unclaimed facets keep base values". Its composed code is its
        // base's, and so is its display.
        run.At("A2").IsEmpty.ShouldBeTrue();
        run.ComposedAt("A2").NumberFormatCode.ShouldBe(run.BaseAt("A2").NumberFormatCode);
        Text(display, run, "A2", run.ComposedAt("A2"))
            .ShouldBe(Text(display, run, "A2", run.BaseAt("A2")));

        // And the direction that makes that non-vacuous: A1 carries the same loud base style and IS
        // matched, so its composed code is the claim and its display moves. Two cells of one column,
        // one claimed and one not.
        run.BaseAt("A1").NumberFormatCode.ShouldBe("0.000");
        run.ComposedAt("A1").NumberFormatCode.ShouldBe(ThousandsCode);
        Text(display, run, "A1", run.ComposedAt("A1"))
            .ShouldNotBe(Text(display, run, "A1", run.BaseAt("A1")));
    }

    [Theory]
    [InlineData(ThousandsCode, "1,234.50", 8)]
    [InlineData(DateCode, "1903-05-19", 10)]
    public void A_CF_claimed_date_or_thousands_code_reaches_the_display_through_a_real_claim(
        string code,
        string expected,
        int width)
    {
        // The two codes the parent names, each arriving as a §6 claim rather than as a hand-written
        // composed record: the dxf whose claim WINS B1's numFmt facet is re-coded and the sheet
        // re-evaluated, so the claim goes through §6 step 2's first-claim-wins and step 3's
        // application exactly as the committed 0.00% does.
        //
        // The date arm renders a real date and not a pass-through. B1 holds 1234.5, and FS-02 §10.2
        // rule 2 makes the rounding unconditional — "a date-only code rounds its serial to the nearer
        // day" — so the serial is 1235 and not 1234, which is 1903-05-19 in the 1900 system. That is
        // FS-02's rule and its OPEN-20, cited here rather than restated as a number: this class
        // asserts that the claimed code REACHES the engine, not what the engine does with it.
        //
        // Ten characters against General's six, which is the width change the acceptance chain runs
        // through into row heights and page breaks.
        CfRunResult run = Reclaimed(code);
        CfCellFormat composed = run.ComposedAt("B1");

        composed.NumberFormatCode.ShouldBe(code);

        string display = Text(Display(run), run, "B1", composed);
        display.ShouldBe(expected);
        display.Length.ShouldBe(width);
        display.Length.ShouldNotBe(Text(Display(run), run, "B1", run.BaseAt("B1")).Length);
    }

    [Fact]
    public void A_claimed_code_changes_only_the_cells_the_claiming_rule_covers()
    {
        // "Only the intended cells." The re-coded claim is the fixture's own rule, so its range is the
        // fixture's — and every cell of the sheet is asked, so a claim that leaked would show up as a
        // cell outside the range whose display moved. Read as the whole per-cell vector rather than as
        // a spot check on one neighbour.
        CfRunResult plain = Run();
        CfRunResult dated = Reclaimed(DateCode);

        CfDisplayFormat before = Display(plain);
        CfDisplayFormat after = Display(dated);

        var moved = new List<string>();
        foreach (Cell cell in plain.Sheet.Rows.SelectMany(static row => row.Cells))
        {
            string reference = cell.Ref.ToA1();
            string was = CfDisplayFormat.FixedText(
                before.Format(cell.Value, before.CompiledFor(plain.ComposedAt(reference))));
            string now = CfDisplayFormat.FixedText(
                after.Format(cell.Value, after.CompiledFor(dated.ComposedAt(reference))));

            if (!string.Equals(was, now, StringComparison.Ordinal))
            {
                moved.Add(reference);
            }
        }

        // Exactly the cells whose composed code the re-coding changed — derived from the two models
        // rather than listed, so it cannot drift from the fixture. FS-02 §13's three kinds bypass the
        // code entirely, which is why the value class is part of the predicate: an error cell inside
        // the range keeps its literal whatever the code says.
        string[] expected =
        [
            .. plain.Sheet.Rows
                .SelectMany(static row => row.Cells)
                .Where(cell => !string.Equals(
                        plain.ComposedAt(cell.Ref.ToA1()).NumberFormatCode,
                        dated.ComposedAt(cell.Ref.ToA1()).NumberFormatCode,
                        StringComparison.Ordinal)
                    && cell.Value is ModelValue.Number)
                .Select(static cell => cell.Ref.ToA1()),
        ];

        expected.ShouldNotBeEmpty();
        moved.ShouldBe(expected);

        // Non-vacuity in the other direction: at least one cell of the sheet was NOT moved, so the
        // comparison is a filter and not an identity.
        moved.Count.ShouldBeLessThan(plain.Sheet.Rows.Sum(static row => row.Cells.Count));
    }

    [Fact]
    public void The_wiring_reads_the_render_culture_and_never_an_ambient_one()
    {
        // FS-00 §3 R4. The culture is FS-02 §1's snapshot and arrives as an argument, so two
        // instances over two cultures print two strings for one code and one value — and neither
        // depends on the host. #,##0.00 is the code that shows it: only its separators move.
        CfRunResult run = Run();
        CfCellFormat composed = run.BaseAt("B1") with { NumberFormatCode = ThousandsCode };
        ModelValue value = ValueAt(run, "B1");

        CultureSpec swapped = CultureSpec.EnUs with { DecimalSep = ",", GroupSep = "." };

        CfDisplayFormat enUs = Display(run);
        var other = new CfDisplayFormat(run.Styles, swapped, DateSystem.Date1900);

        CfDisplayFormat.FixedText(enUs.Format(value, enUs.CompiledFor(composed))).ShouldBe("1,234.50");
        CfDisplayFormat.FixedText(other.Format(value, other.CompiledFor(composed))).ShouldBe("1.234,50");
    }

    [Fact]
    public void The_workbooks_date_system_reaches_the_engines_memo_key()
    {
        // FS-02 §5 keys the compile memo on (formatCode, culture.Bcp47, date1904) because the flag
        // changes what an ELAPSED section may render (§10.5 rule 4). It is the workbook's fact, not
        // the options', so it travels as a constructor argument — asserted through the decorator,
        // since a leap-cycle's difference is not something every rendering can show.
        CfRunResult run = Run();

        var engine = new RecordingEngine();
        new CfDisplayFormat(run.Styles, CultureSpec.EnUs, DateSystem.Date1904, engine)
            .CompiledFor(run.BaseAt("B1"));
        engine.Date1904.ShouldBe([true]);

        var other = new RecordingEngine();
        new CfDisplayFormat(run.Styles, CultureSpec.EnUs, DateSystem.Date1900, other)
            .CompiledFor(run.BaseAt("B1"));
        other.Date1904.ShouldBe([false]);
    }

    [Fact]
    public void The_workbooks_own_indexed_palette_is_what_a_ColorN_modifier_resolves_against()
    {
        // FS-02 §14 needs the 56-entry legacy palette before [ColorN] can resolve, and FS-01 §6.7.1
        // applies a workbook's own `indexedColors` override to it — so the palette handed over is
        // StyleTable.Palette's and not IndexedPalette.Default's. Asserted through the decorator
        // because the two agree for every fixture that states no override, which is every one of
        // them: a test that compared rendered colours could not tell them apart.
        CfRunResult run = Run();
        var engine = new RecordingEngine();

        Display(run, engine).CompiledFor(run.BaseAt("B1"));

        engine.Palettes.ShouldHaveSingleItem().ShouldBeSameAs(run.Styles.Palette.LegacyValues);
    }

    [Fact]
    public void Three_of_FS_02s_five_value_kinds_bypass_the_claimed_code_entirely()
    {
        // FS-02 §13: a boolean renders the invariant TRUE/FALSE, an error renders its canonical
        // literal, and a blank renders nothing — all three "entirely" bypassing the format. So a
        // CF-claimed numFmt over such a cell changes nothing, and it does so through FS-02's rule
        // rather than through a branch here. Asserted against a code that would change a number
        // beyond recognition, so an implementation that applied it would be visible.
        CfRunResult run = Run();
        CfDisplayFormat display = Display(run);

        CompiledFormat dated = display.CompiledFor(run.BaseAt("B1") with { NumberFormatCode = DateCode });
        CompiledFormat general = display.CompiledFor(run.BaseAt("B1") with { NumberFormatCode = "General" });

        foreach (ModelValue value in (ModelValue[])
        [
            new ModelValue.Boolean(true),
            new ModelValue.Error(CellError.Div0, null),
            ModelValue.Blank.Instance,
        ])
        {
            CfDisplayFormat.FixedText(display.Format(value, dated)).ShouldBe(
                CfDisplayFormat.FixedText(display.Format(value, general)),
                customMessage: value.GetType().Name);
        }

        // And the control, so the silence above is the value kind and not a code that does nothing:
        // the same claimed code moves a Number.
        CfDisplayFormat.FixedText(display.Format(new ModelValue.Number(1234.5), dated))
            .ShouldNotBe(CfDisplayFormat.FixedText(display.Format(new ModelValue.Number(1234.5), general)));
    }

    [Fact]
    public void FixedText_takes_the_OutText_segments_and_leaves_a_fill_for_FS_03_to_expand()
    {
        // FS-02 §17 expands a code's `*` fills and `_` skips against the MEASURED cell width, which
        // is FS-03 §8's measurement — so the display this wiring produces carries them unresolved and
        // FixedText is the fixed characters. A wiring that silently dropped the segment would leave
        // FS-03 nothing to expand; one that rendered a placeholder would print a character the file
        // does not state.
        CfRunResult run = Run();
        CfDisplayFormat display = Display(run);

        FormatResult result = display.Format(
            new ModelValue.Number(7.0),
            display.CompiledFor(run.BaseAt("B1") with { NumberFormatCode = "0*-" }));

        result.Segments.OfType<OutFill>().ShouldHaveSingleItem().Ch.ShouldBe('-');
        CfDisplayFormat.FixedText(result).ShouldBe("7");
    }

    [Fact]
    public void A_code_FS_02s_grammar_refuses_reaches_the_caller_as_a_compile_diagnostic()
    {
        // The reason CompiledFor and Format are two calls. FS-02 §1 has diagnostics travel out in the
        // return values, and a code the §4 grammar refuses compiles to the General substitute with a
        // diagnostic on the PROGRAM — not on the occurrence. A wiring that compiled internally and
        // returned only a FormatResult would drop it, and a substituted format code changes a numeric
        // token: exactly the silent approximation FS-00 §3 R2 forbids.
        CfRunResult run = Run();
        CfDisplayFormat display = Display(run);

        CompiledFormat refused = display.CompiledFor(
            run.BaseAt("B1") with { NumberFormatCode = "0.00;0.00;0.00;@;0.00" });

        refused.Diagnostics.ShouldNotBeEmpty();

        // Its control: a well-formed code compiles clean, so a non-empty list above is the code and
        // not this engine reporting on every compile.
        display.CompiledFor(run.BaseAt("B1") with { NumberFormatCode = ThousandsCode })
            .Diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void The_constructors_CompiledFor_and_Format_refuse_a_null_argument()
    {
        CfRunResult run = Run();

        Should.Throw<ArgumentNullException>(() =>
            new CfDisplayFormat(null!, CultureSpec.EnUs, DateSystem.Date1900)).ParamName.ShouldBe("styles");
        Should.Throw<ArgumentNullException>(() =>
            new CfDisplayFormat(run.Styles, null!, DateSystem.Date1900)).ParamName.ShouldBe("culture");
        Should.Throw<ArgumentNullException>(() =>
            new CfDisplayFormat(run.Styles, CultureSpec.EnUs, DateSystem.Date1900, null!))
            .ParamName.ShouldBe("engine");

        CfDisplayFormat display = Display(run);

        Should.Throw<ArgumentNullException>(() => display.CompiledFor(null!)).ParamName.ShouldBe("composed");
        Should.Throw<ArgumentNullException>(() =>
            display.Format(null!, display.CompiledFor(run.BaseAt("B1")))).ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => display.Format(ValueAt(run, "B1"), null!))
            .ParamName.ShouldBe("format");
        Should.Throw<ArgumentNullException>(() => CfDisplayFormat.FixedText(null!))
            .ParamName.ShouldBe("result");
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.DxfMerge);

    /// <summary>One cell's display through a composed format, in one call.</summary>
    private static string Text(
        CfDisplayFormat display,
        CfRunResult run,
        string reference,
        CfCellFormat composed) =>
        CfDisplayFormat.FixedText(display.Format(ValueAt(run, reference), display.CompiledFor(composed)));

    /// <summary>
    /// The fixture, re-evaluated with the dxf whose claim wins <c>B1</c>'s <c>numFmt</c> facet stating
    /// a different code — so the claim reaches §6 step 3 by the route the committed <c>0.00%</c> does.
    /// </summary>
    /// <remarks>
    /// The dxf is found through the winning <em>claim</em> and not by scanning the table for the first
    /// one that states a <c>numFmt</c>: this fixture has two, and the A-column's is a different rule
    /// over a different range (its README's composition table). Re-coding the wrong one changes a
    /// column the assertion is not about and leaves B1 untouched.
    /// </remarks>
    private static CfRunResult Reclaimed(string code)
    {
        CfRunResult run = Run();
        CfFacetClaim claim = run.At("B1").Claim(CfFacet.NumberFormat).ShouldNotBeNull();
        int id = claim.Rule.DxfId ?? throw new InvalidOperationException(
            "A numFmt claim comes from a dxf, so the rule that made it states a @dxfId.");

        DxfRecord[] dxfs = [.. run.Styles.DifferentialFormats];
        dxfs[id] = dxfs[id] with { NumberFormat = new DxfNumberFormat(null, code) };

        var styles = new StyleTable(
            run.Styles.CellFormats,
            run.Styles.NamedFormats,
            run.Styles.NamedStyles,
            run.Styles.NumberFormats,
            run.Styles.Fonts,
            run.Styles.Fills,
            run.Styles.Borders,
            dxfs,
            run.Styles.TableStyleCount,
            run.Styles.Palette);

        var report = new ReportBuilder(CfRun.Messages);

        return run with
        {
            Styles = styles,
            Evaluator = CfEvaluator.Create(run.Sheet, styles, report, CfRun.Context, CfRun.Limits),
            Builder = report,
        };
    }

    private static CfDisplayFormat Display(CfRunResult run, INumberFormatEngine? engine = null) =>
        engine is null
            ? new CfDisplayFormat(run.Styles, CultureSpec.EnUs, DateSystem.Date1900)
            : new CfDisplayFormat(run.Styles, CultureSpec.EnUs, DateSystem.Date1900, engine);

    /// <summary>The cell's own cached value, off the model rather than restated in the test.</summary>
    private static ModelValue ValueAt(CfRunResult run, string reference)
    {
        CellRef at = A1.Parse(reference);

        return run.Sheet.Rows
            .Single(candidate => candidate.Index1 == at.Row1)
            .Cells
            .Single(candidate => candidate.Ref == at)
            .Value;
    }

    /// <summary>
    /// The real engine with a note of every <see cref="INumberFormatEngine.Compile"/> argument.
    /// </summary>
    /// <remarks>
    /// A decorator rather than a stand-in: what is being asserted is which code, culture, date system
    /// and palette the wiring hands over, and the rendering has to stay FS-02's or the display
    /// assertions elsewhere in this class would be about a fake.
    /// </remarks>
    private sealed class RecordingEngine : INumberFormatEngine
    {
        private readonly NumberFormatEngine _engine = new();

        internal List<string> Compiled { get; } = [];

        internal List<bool> Date1904 { get; } = [];

        internal List<IReadOnlyList<uint>> Palettes { get; } = [];

        public CompiledFormat Compile(
            string formatCode,
            CultureSpec culture,
            bool date1904,
            IReadOnlyList<uint> palette)
        {
            Compiled.Add(formatCode);
            Date1904.Add(date1904);
            Palettes.Add(palette);
            return _engine.Compile(formatCode, culture, date1904, palette);
        }

        public FormatResult Format(in EngineValue value, CompiledFormat format) =>
            _engine.Format(value, format);
    }
}
