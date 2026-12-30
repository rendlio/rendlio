using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §5's default-row-height derivation — the three lines FS-03 §3.1 consumes when
/// <c>sheetFormatPr/@defaultRowHeight</c> is absent and <c>@customHeight</c> is not set:
/// <code>
/// lineHeightPx       = ceil(lineHeightPt(normalFontSizePt) * 96 / 72)
/// defaultRowHeightPx = lineHeightPx + ROW_PADDING_PX
/// defaultRowHeightPt = defaultRowHeightPx * 0.75
/// </code>
/// </summary>
/// <remarks>
/// <para>
/// The fixture is <c>spec/fixtures/TXT/metrics-default-row-height/</c>: a workbook whose Normal
/// font is Carlito 11 pt, which states no <c>sheetFormatPr</c> at all and no <c>@customHeight</c> on
/// any row, so every input of the derivation is fixed by committed bytes rather than by a number in
/// this file. <see cref="The_fixture_workbook_states_the_inputs_the_derivation_assumes"/> holds the
/// two together. The end-to-end golden <c>expected.ir.json</c> waits on FS-01 and FS-03; until then
/// these targeted assertions are the fixture's expectations.
/// </para>
/// <para>
/// <b>FS-06 §5's acceptance anchor for OPEN-2 — "Calibri/Carlito 11pt must yield 20 px = 15 pt" —
/// is met, and this file is where that is pinned.</b> The vendored Carlito's own <c>hhea</c> yields
/// 18 px of line height at 11 pt, and the provisional <c>ROW_PADDING_PX = 2</c> reaches
/// 20 px = 15.0 pt exactly.
/// <see cref="The_derivation_reaches_FS06_5s_acceptance_anchor_FS06_OPEN13"/> computes it.
/// </para>
/// <para>
/// The padding was <c>5</c> until RE-392, which reached 17.25 pt for the same input — a
/// contradiction with §5's own anchor and with FS-03 §3.2 step 4's "1 px padding top + bottom",
/// recorded and closed as FS-06 OPEN-13. It did <b>not</b> move by tuning, and it must not move that
/// way again: 2 is fitted at a single size, and whether the padding is a constant across sizes at
/// all is FS-06 OPEN-2's eight-size sweep (RE-479).
/// </para>
/// </remarks>
public sealed class DefaultRowHeightTests
{
    /// <summary>
    /// The fixture this file is the expectation half of. Named as a constant so the string that
    /// credits it appears once (<c>FEATURE-REGISTRY-TOOLING.md</c> §6.5, REG005).
    /// </summary>
    private const string Fixture = "TXT/metrics-default-row-height";

    /// <summary>
    /// FS-03, the module on the other side of this derivation: its §3.1 sends the fixture's case
    /// (no <c>sheetFormatPr</c>) to its §3.2 step 4, whose padding has to be the same physical
    /// padding as <c>ROW_PADDING_PX</c> or one workbook has two normative row heights (FS-06
    /// OPEN-13).
    /// </summary>
    private const string Fs03Document = "docs/FS/FS-03-layout-print.md";

    /// <summary>The Normal-style face the fixture workbook declares.</summary>
    private const string NormalFontFile = "Carlito-Regular.ttf";

    /// <summary>The Normal-style size the fixture workbook declares, in points.</summary>
    private const double NormalFontSizePt = 11.0;

    /// <summary>The line height FS-06 §5's first line yields for the fixture, in whole pixels.</summary>
    private const int FixtureLineHeightPx = 18;

    /// <summary>The row height FS-06 §5's second line yields for the fixture, in whole pixels.</summary>
    private const int FixtureRowHeightPx = 20;

    /// <summary>The row height FS-06 §5's third line yields for the fixture, in points.</summary>
    private const double FixtureRowHeightPt = 15.0;

    /// <summary>
    /// FS-06 §5's acceptance anchor for OPEN-2, in pixels. Equal to <see cref="FixtureRowHeightPx"/>
    /// and kept separate from it on purpose: one is what the rule produces, the other what §5
    /// demands of it, and
    /// <see cref="The_derivation_reaches_FS06_5s_acceptance_anchor_FS06_OPEN13"/> is where the two
    /// are asserted to be the same number rather than assumed to be.
    /// </summary>
    private const int AnchorRowHeightPx = 20;

    /// <summary>FS-06 §5's acceptance anchor for OPEN-2, in points.</summary>
    private const double AnchorRowHeightPt = 15.0;

    private const string FontResourcePrefix = "Rendlio.Text.Assets.Fonts.";

    /// <summary>The SpreadsheetML main namespace the fixture's parts are written in.</summary>
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>
    /// The eight Normal-font sizes FS-06 OPEN-2's discovery task names — the sizes its oracle rig
    /// has to build a workbook at, and so the sizes the current rule is stated at here.
    /// </summary>
    private static readonly double[] Open2SizesPt = [8.0, 9.0, 10.0, 11.0, 12.0, 14.0, 18.0, 24.0];

    /// <summary>
    /// The two families whose derivations differ, for the assertions that must not be able to hold
    /// by coincidence on one em square.
    /// </summary>
    private static readonly string[] BothFamilies = ["Carlito-Regular.ttf", "Caladea-Regular.ttf"];

    /// <summary>
    /// Carlito's derivation at the eight sizes FS-06 OPEN-2's discovery task names. Every row is
    /// <c>ceil(2500/2048 × pt × 96/72)</c> then <c>+ 2</c> then <c>× 0.75</c>, so any of them can be
    /// checked by hand from two numbers: the em square 2048 and the summed extent 2500.
    /// </summary>
    /// <returns>Size in points, line height in pixels, row height in pixels, row height in points.</returns>
    public static TheoryData<double, int, int, double> CarlitoDerivation() => new()
    {
        { 8.0, 14, 16, 12.00 },
        { 9.0, 15, 17, 12.75 },
        { 10.0, 17, 19, 14.25 },
        { 11.0, 18, 20, 15.00 },
        { 12.0, 20, 22, 16.50 },
        { 14.0, 23, 25, 18.75 },
        { 18.0, 30, 32, 24.00 },
        { 24.0, 40, 42, 31.50 },
    };

    /// <summary>
    /// The three documents that state FS-06 §5's anchor and its padding in prose. The FS is the
    /// normative one; the other two are what a reader following its pointers opens next, and all
    /// three have to quote the same two numbers the code uses.
    /// </summary>
    /// <returns>One repo-relative path per document.</returns>
    public static TheoryData<string> Open13Documents() => new()
    {
        "docs/FS/FS-06-fonts-text.md",
        $"spec/fixtures/{Fixture}/README.md",
    };

    [Fact]
    public void The_fixture_workbook_states_the_inputs_the_derivation_assumes()
    {
        // The bytes and the arithmetic, held together. Every pinned number in this file is a
        // function of three things the committed workbook has to actually say: the Normal font is
        // Carlito, its size is 11 pt, and the sheet states neither a default row height nor a custom
        // one. A fixture that drifted from any of the three would leave the assertions below
        // measuring a font the workbook no longer asks for.
        //
        // Read as package parts rather than through the FS-01 reader on purpose: FS-01's Normal-style
        // resolution and FS-03's row model are the fronts this fixture is waiting on, so a test that
        // went through them would be asserting their behaviour, not this workbook's contents.
        using ZipArchive package = ZipFile.OpenRead(Path.Combine(FixtureDirectory(), "input.xlsx"));

        // Walked as markup, not searched as text. A substring check would be satisfied by a cell
        // whose *contents* happened to spell an element name — which is exactly how the first
        // version of this test passed for the wrong reason, against a workbook whose own prose
        // described the markup it omits.
        XElement styles = ReadPart(package, "xl/styles.xml");
        XElement font = NormalStyleFont(styles);

        Attribute(font.Element(Main + "name"), "val").ShouldBe(
            "Carlito",
            $"{Fixture}: the typeface of the font the Normal cell style resolves to (FS-01 §6.1).");
        Attribute(font.Element(Main + "sz"), "val").ShouldBe(
            "11",
            $"{Fixture}: the size of the font the Normal cell style resolves to.");

        XElement sheet = ReadPart(package, "xl/worksheets/sheet1.xml");

        sheet.Elements(Main + "sheetFormatPr").ShouldBeEmpty(
            $"{Fixture}: the element must be absent entirely. The schema makes @defaultRowHeight "
            + "required once it exists, so an empty element cannot express \"this workbook states "
            + "no default\" — only omitting it can (FS-03 §3.1).");

        foreach (XElement row in sheet.Descendants(Main + "row"))
        {
            string reference = Attribute(row, "r") ?? "?";

            Attribute(row, "ht").ShouldBeNull(
                $"{Fixture}: row {reference} states a height of its own, so FS-03 §3.1 would use it "
                + "rather than the derived default and the fixture would be inert.");
            Attribute(row, "customHeight").ShouldBeNull(
                $"{Fixture}: row {reference} fixes its height, which switches auto-height off entirely.");
        }

        sheet.Descendants(Main + "row").ShouldNotBeEmpty(
            $"{Fixture}: the sheet has to have rows for the absence of a height on them to mean anything.");
    }

    [Fact]
    public void The_fixtures_derivation_is_what_the_vendored_Carlito_yields_at_eleven_points()
    {
        // The fixture's own row, spelled out one line at a time so a failure names which of the
        // three moved. Ground truth is Carlito Regular's own tables: unitsPerEm 2048, hhea.ascender
        // 1950, hhea.descender -550, hhea.lineGap 0 — pinned independently in FontMetricsTests.
        FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(NormalFontFile));

        metrics.LineHeightPt(NormalFontSizePt).ShouldBe(
            13.427734375,
            "(1950 + 550 + 0) / 2048 × 11");

        FontMeasurement.LineHeightPx(metrics, NormalFontSizePt).ShouldBe(
            FixtureLineHeightPx,
            "ceil(13.427734375 × 96 / 72) = ceil(17.903645833…)");

        FontMeasurement.DefaultRowHeightPx(metrics, NormalFontSizePt).ShouldBe(
            FixtureRowHeightPx,
            $"18 + ROW_PADDING_PX ({FontMeasurement.RowPaddingPx})");

        FontMeasurement.DefaultRowHeightPt(metrics, NormalFontSizePt).ShouldBe(
            FixtureRowHeightPt,
            "20 × 0.75");
    }

    [Fact]
    public void The_derivation_reaches_FS06_5s_acceptance_anchor_FS06_OPEN13()
    {
        // FS-06 §5: "Acceptance anchor for OPEN-2: Calibri/Carlito 11pt must yield 20 px = 15 pt."
        // It does, and this test exists to say so in arithmetic rather than in prose — so that the
        // day OPEN-2's eight-size sweep (RE-479) refits the padding, the test that reds is the one
        // that names the anchor and not a row of numbers somebody has to notice.
        //
        // It reaches it because the padding is 2. It was 5 until RE-392, which reached 17.25 pt for
        // the same input; FS-06 OPEN-13 records that contradiction and the ruling that closed it.
        // ROW_PADDING_PX did NOT move by tuning and must not move that way again — a constant fitted
        // to one size is wrong at every other one, and this one seeds every row of every sheet that
        // states no height of its own. What settles whether it is a constant at all is the sweep.
        FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(NormalFontFile));

        int lineHeightPx = FontMeasurement.LineHeightPx(metrics, NormalFontSizePt);
        lineHeightPx.ShouldBe(FixtureLineHeightPx);

        // The padding is the whole of the distance from the line height to the anchor, computed from
        // the anchor rather than read off the constant — so a padding that stopped reaching the
        // anchor would red here with both numbers named. Two is also what FS-03 §3.2 step 4
        // independently states — "1 px padding top + bottom", whose own sanity anchor reads
        // "lineHeight ≈ 13.4 pt → need ≈ 14.9 → 15 pt = Excel's default" — so the two FS modules
        // agree on the line height, on the padding and on the 15 pt answer.
        (AnchorRowHeightPx - lineHeightPx).ShouldBe(
            FontMeasurement.RowPaddingPx,
            $"the padding that carries {lineHeightPx} px to FS-06 §5's anchor of {AnchorRowHeightPx} px");

        FontMeasurement.DefaultRowHeightPx(metrics, NormalFontSizePt).ShouldBe(
            AnchorRowHeightPx, "FS-06 §5's anchor in pixels");
        FontMeasurement.DefaultRowHeightPt(metrics, NormalFontSizePt).ShouldBe(
            AnchorRowHeightPt, "FS-06 §5's anchor in points, exactly");

        (AnchorRowHeightPx * 0.75).ShouldBe(AnchorRowHeightPt, "the anchor's two halves agree with each other");

        // The rule's numbers and the anchor's are the same numbers. Held as an assertion rather than
        // by collapsing the two pairs of constants into one, because they are two different claims:
        // what §5's three lines produce, and what §5 demands of them.
        FixtureRowHeightPx.ShouldBe(AnchorRowHeightPx, "what the rule yields is what the anchor asks for");
        FixtureRowHeightPt.ShouldBe(AnchorRowHeightPt, "in points too");
    }

    [Theory]
    [MemberData(nameof(CarlitoDerivation))]
    public void The_derivation_holds_at_every_size_OPEN2s_discovery_task_names(
        double sizePt,
        int lineHeightPx,
        int rowHeightPx,
        double rowHeightPt)
    {
        // OPEN-2's discovery task reads Excel's stored defaultRowHeight at 8/9/10/11/12/14/18/24 pt
        // and fits the padding rule to the eight readings. These are the eight the current rule
        // produces — the left-hand column of that comparison, computed rather than observed, so that
        // when the rig runs there is something concrete to hold its readings against.
        //
        // Only the 11 pt row is corroborated: it is the one size either FS module states an
        // expectation for, and the padding is fitted there. The other seven are predictions, and any
        // of them the sweep contradicts is a finding about the rule rather than about this table.
        FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(NormalFontFile));

        FontMeasurement.LineHeightPx(metrics, sizePt).ShouldBe(lineHeightPx, $"{sizePt} pt: lineHeightPx");
        FontMeasurement.DefaultRowHeightPx(metrics, sizePt).ShouldBe(rowHeightPx, $"{sizePt} pt: defaultRowHeightPx");
        FontMeasurement.DefaultRowHeightPt(metrics, sizePt).ShouldBe(rowHeightPt, $"{sizePt} pt: defaultRowHeightPt");
    }

    [Fact]
    public void The_padding_is_the_one_named_constant_and_nothing_else_separates_the_two_pixel_counts()
    {
        // FS-06 §5's second line, isolated: whatever the line height turns out to be, the row height
        // is that plus ROW_PADDING_PX and nothing more. Asserted across the eight sizes and both
        // families so it cannot hold by coincidence at one of them, and so that a second padding
        // term added anywhere in the chain would show up here rather than as a quietly different
        // page break.
        foreach (string file in BothFamilies)
        {
            FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(file));

            foreach (double sizePt in Open2SizesPt)
            {
                int lineHeightPx = FontMeasurement.LineHeightPx(metrics, sizePt);
                int rowHeightPx = FontMeasurement.DefaultRowHeightPx(metrics, sizePt);

                (rowHeightPx - lineHeightPx).ShouldBe(
                    FontMeasurement.RowPaddingPx,
                    $"'{file}' at {sizePt} pt");
            }
        }
    }

    [Fact]
    public void The_row_height_in_points_is_always_a_whole_number_of_96_dpi_pixels()
    {
        // A property of the formula rather than a rounding applied to it: the third line scales a
        // whole pixel count by 0.75, so the result is an exact multiple of 0.75 pt. FS-03 §3.1
        // stores row heights in points and clamps them to [0, 409.5], and a default that was not on
        // the pixel grid would put every un-sized row half a pixel off it.
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(face.ResourceName[FontResourcePrefix.Length..]));

            foreach (double sizePt in Open2SizesPt)
            {
                double pt = FontMeasurement.DefaultRowHeightPt(metrics, sizePt);

                (pt / 0.75).ShouldBe(
                    Math.Round(pt / 0.75),
                    $"'{face.ResourceName}' at {sizePt} pt derived {pt} pt, which is not a whole pixel.");
            }
        }
    }

    [Fact]
    public void The_derivation_is_read_from_the_resolved_face_so_two_families_differ()
    {
        // FS-03 takes the Normal style's *resolved* font, so a workbook asking for Calibri and a
        // workbook asking for Cambria get different default row heights — 20 px against 19 at 11 pt,
        // because Caladea's summed extent is 1.15 em against Carlito's 1.220703125. A derivation
        // keyed on anything but the face's own tables would collapse the two.
        FontMetrics carlito = FontMeasurement.ReadMetrics(Resolved(NormalFontFile));
        FontMetrics caladea = FontMeasurement.ReadMetrics(Resolved("Caladea-Regular.ttf"));

        FontMeasurement.DefaultRowHeightPx(carlito, NormalFontSizePt).ShouldBe(20);
        FontMeasurement.DefaultRowHeightPx(caladea, NormalFontSizePt).ShouldBe(19);

        FontMeasurement.DefaultRowHeightPt(caladea, NormalFontSizePt).ShouldBe(14.25, "19 × 0.75");
    }

    [Fact]
    public void A_null_metrics_record_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => FontMeasurement.DefaultRowHeightPt(null!, NormalFontSizePt))
            .ParamName.ShouldBe("metrics");

        Should.Throw<ArgumentNullException>(() => FontMeasurement.LineHeightPx(null!, NormalFontSizePt))
            .ParamName.ShouldBe("metrics");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0.0)]
    [InlineData(-11.0)]
    public void A_normal_font_size_that_is_not_a_positive_finite_number_is_refused(double sizePt)
    {
        // NaN is the one that matters: it is neither negative nor zero, so a positivity check alone
        // lets it through, and ceil(NaN) cast to int is 0 on this runtime — every un-sized row
        // ROW_PADDING_PX tall, with nothing reported.
        //
        // ParamName is this method's own parameter, not FontMetrics.LineHeightPt's `sizePt`. The
        // guard used to be delegated, which read tidier and gave a public consumer of
        // DefaultRowHeightPt an exception naming a parameter that method does not declare — so
        // `when (e.ParamName == "normalFontSizePt")`, the name their call site and the IntelliSense
        // both show, silently did not match.
        FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(NormalFontFile));

        Should.Throw<ArgumentOutOfRangeException>(() => FontMeasurement.DefaultRowHeightPt(metrics, sizePt))
            .ParamName.ShouldBe("normalFontSizePt");

        Should.Throw<ArgumentOutOfRangeException>(() => FontMeasurement.LineHeightPx(metrics, sizePt))
            .ParamName.ShouldBe("normalFontSizePt");

        // FontMetrics.LineHeightPt still reports its own name when called directly, which is right:
        // it is that method's parameter. The two names are not in conflict — each member reports
        // the one it declares.
        Should.Throw<ArgumentOutOfRangeException>(() => metrics.LineHeightPt(sizePt))
            .ParamName.ShouldBe("sizePt");
    }

    [Fact]
    public void A_line_height_the_derivation_cannot_carry_is_refused_rather_than_narrowed()
    {
        // The failure this forecloses is a *silent wrong answer*, not a large one. Casting a double
        // above int.MaxValue saturates on this runtime, the padding then wraps in the default
        // unchecked context, and the derivation returns a large NEGATIVE row height — which
        // FS-03 §3.1's [0, 409.5] clamp would absorb into a zero-height row, with nothing reported
        // anywhere. CONTRIBUTING.md's "no silent approximation" is what rules that out.
        //
        // Neither argument is out of range on its own, which is why the product is what gets judged:
        // a workbook whose Normal font states sz="1e30" is admitted by FS-01 §6.4 (OPEN-32 (b)) —
        // that row drops only a `sz` that is not a positive finite xsd:double — and nothing on the
        // path clamps it.
        FontMetrics carlito = FontMeasurement.ReadMetrics(Resolved(NormalFontFile));

        Should.Throw<ArgumentOutOfRangeException>(() => FontMeasurement.DefaultRowHeightPt(carlito, 1e30))
            .ParamName.ShouldBe("normalFontSizePt");

        // The arithmetic the guard replaces, computed here rather than asserted as prose — the shape
        // Fs06SubsetContractTests uses for FS-06 §11.5's foreclosed operands. Every step is what the
        // unguarded line did, and the last number is what a consumer would have received. The numbers are
        // those of .NET 9 and later; .NET 8 leaves the conversion of such a double to the processor.
        double unguardedPx = Math.Ceiling(carlito.LineHeightPt(1e30) * 96.0 / 72.0);
        unguardedPx.ShouldBe(1.6276041666666667E+30);

#if NET9_0_OR_GREATER
        int saturated = (int)unguardedPx;
        saturated.ShouldBe(int.MaxValue, "the double -> int conversion saturates rather than throwing");

        int wrapped = saturated + FontMeasurement.RowPaddingPx;
        wrapped.ShouldBe(-2147483647, "adding the padding then wraps in the default unchecked context");

        (wrapped * 0.75).ShouldBe(
            -1610612735.25, "which is the row height DefaultRowHeightPt would return without the guard");
#endif
    }

    [Fact]
    public void Metrics_that_derive_no_usable_line_height_are_refused_rather_than_narrowed()
    {
        // FontMetrics is public and its own remarks say it "validates nothing and normalises
        // nothing", so a caller — FS-03 included — can hand in ratios no font could produce. Each
        // of these reaches the same narrowing cast by a different route, and each used to come back
        // as a plausible-looking number:
        //
        //   NaN      -> ceil(NaN) is NaN, (int)NaN is 0    -> a 2 px row, silently
        //   negative -> a negative pixel count survives     -> a negative row height, silently
        //   huge     -> saturate then wrap                  -> a large negative row height
        //
        // The guard is written as a negated range for the first of the three: NaN compares false to
        // everything, so an upper-bound test alone would wave it through.
        foreach ((string label, FontMetrics metrics) in UnusableMetrics())
        {
            Should.Throw<ArgumentOutOfRangeException>(
                    () => FontMeasurement.DefaultRowHeightPt(metrics, NormalFontSizePt),
                    customMessage: label)
                .ParamName.ShouldBe("normalFontSizePt", label);
        }

        // And the readings each of them used to produce, so "silently wrong" is a measurement here
        // rather than a claim. The first is .NET 9's and later; .NET 8 leaves it to the processor.
#if NET9_0_OR_GREATER
        ((int)Math.Ceiling(double.NaN)).ShouldBe(0, "a NaN line height narrowed to a zero-height row");
#endif
        ((int)Math.Ceiling(-100.0 * 11.0 * 96.0 / 72.0) + FontMeasurement.RowPaddingPx).ShouldBe(-1464);
    }

    [Fact]
    public void The_four_unusable_metrics_are_refused_for_four_different_readings()
    {
        // Every row of UnusableMetrics() reaches the same negated-range guard, so "it threw with
        // that ParamName" is one observation made four times and says nothing about which reading
        // provoked it. The set's whole value is that the four readings differ — and one of them
        // silently stopped differing: Extent(1e308) derives +Infinity at 11 pt, which is the
        // infinite row a second time rather than the finite-but-too-large row its label names, so
        // the upper bound went untested while the suite stayed green. The call site records the
        // reason for 1e29 in a comment; a comment is not run, and the test above passes either way.
        // This is the assertion a change back to 1e308 has to answer for.
        double bound = int.MaxValue - FontMeasurement.RowPaddingPx;

        var derived = UnusableMetrics().ToDictionary(
            row => row.Label,
            row => Math.Ceiling(row.Metrics.LineHeightPt(NormalFontSizePt) * 96.0 / 72.0));

        derived.Count.ShouldBe(4, "four rows, four readings");
        foreach (string label in new[]
        {
            "a NaN ascent",
            "an infinite ascent",
            "a negative ascent",
            "an ascent past what the derivation can carry",
        })
        {
            derived.ShouldContainKey(
                label,
                customMessage:
                    $"UnusableMetrics() no longer has a row labelled '{label}'. If a row was "
                    + "renamed, rename it here too — this test is what keeps the four routes four.");
        }

        double.IsNaN(derived["a NaN ascent"])
            .ShouldBeTrue("refused for deriving no number at all");
        double.IsPositiveInfinity(derived["an infinite ascent"])
            .ShouldBeTrue("refused for deriving an unbounded line height");
        derived["a negative ascent"]
            .ShouldBeLessThan(0.0, "refused by the guard's lower bound");

        // The fourth, stated as the two facts that distinguish it from the second.
        double tooLarge = derived["an ascent past what the derivation can carry"];
        double.IsFinite(tooLarge).ShouldBeTrue(
            "the fourth row must derive a FINITE line height, or it is the infinite row twice and "
            + "the finite-but-too-large route — the one the upper bound exists for — is untested");
        tooLarge.ShouldBeGreaterThan(
            bound, "and it must still land past what the derivation can carry, or it would not throw");
    }

    [Fact]
    public void The_largest_line_height_the_derivation_can_carry_is_accepted()
    {
        // The boundary, from both sides, one pixel apart — so the guard is pinned as a range and not
        // merely as "big things throw". Metrics summing to exactly 1.0 em make the arithmetic
        // legible: lineHeightPx is ceil(sizePt × 96 / 72), so the size that lands exactly on
        // int.MaxValue − ROW_PADDING_PX is (int.MaxValue − 2) × 0.75 = 1 610 612 733.75 pt, and the
        // next whole point is one pixel past it. Both operands are exact in binary — 0.75 and a
        // 31-bit integer — so neither side of the boundary depends on a rounding.
        FontMetrics oneEm = new(
            Ascent: 1.0,
            Descent: 0.0,
            LineGap: 0.0,
            CapHeight: 0.7,
            XHeight: 0.5,
            UnderlinePos: -0.1,
            UnderlineThickness: 0.05,
            StrikePos: 0.25,
            StrikeThickness: 0.05);

        FontMeasurement.LineHeightPx(oneEm, 1610612733.75).ShouldBe(
            int.MaxValue - FontMeasurement.RowPaddingPx,
            "ceil(1610612733.75 × 96 / 72) = ceil(2147483645) = 2147483645");

        // The whole derivation still completes on it: the addition lands exactly on int.MaxValue,
        // which is the bound MaxLineHeightPx was chosen to make unreachable-by-one.
        FontMeasurement.DefaultRowHeightPx(oneEm, 1610612733.75).ShouldBe(int.MaxValue);
        FontMeasurement.DefaultRowHeightPt(oneEm, 1610612733.75).ShouldBe(1610612735.25);

        Should.Throw<ArgumentOutOfRangeException>(() => FontMeasurement.LineHeightPx(oneEm, 1610612734.0))
            .ParamName.ShouldBe("normalFontSizePt", "one whole point further is one pixel too many");
    }

    /// <summary>
    /// Metrics no font can produce but any caller can construct, each deriving a line height the
    /// narrowing cast would have turned into a plausible-looking wrong answer.
    /// </summary>
    /// <returns>A label for the failure message and the metrics.</returns>
    private static IEnumerable<(string Label, FontMetrics Metrics)> UnusableMetrics()
    {
        yield return ("a NaN ascent", Extent(double.NaN));
        yield return ("an infinite ascent", Extent(double.PositiveInfinity));
        yield return ("a negative ascent", Extent(-100.0));
        // 1e29, not 1e308: the sum times 11 pt has to stay finite for this to be the fourth
        // direction rather than the second one twice. 1e308 × 11 overflows to +Infinity and
        // re-runs the line above; 1e29 × 11 × 96/72 is 1.4666666666666666E+30 — finite, and
        // far above MaxLineHeightPx, which is the route this label names.
        yield return ("an ascent past what the derivation can carry", Extent(1e29));
    }

    /// <summary>Metrics whose whole vertical extent is one value, the rest ordinary.</summary>
    /// <param name="ascent">The ascent in ems.</param>
    /// <returns>The metrics.</returns>
    private static FontMetrics Extent(double ascent) =>
        new(
            Ascent: ascent,
            Descent: 0.0,
            LineGap: 0.0,
            CapHeight: 0.7,
            XHeight: 0.5,
            UnderlinePos: -0.1,
            UnderlineThickness: 0.05,
            StrikePos: 0.25,
            StrikeThickness: 0.05);

    [Fact]
    public void The_provisional_padding_is_two_pixels()
    {
        // Pinned so that moving it is a deliberate act with a failing test attached, and so the
        // number FS-06 §5 writes and the number the code uses cannot drift apart silently. It moved
        // 5 -> 2 under RE-392 (FS-06 OPEN-13); when OPEN-2's eight-size sweep refits the padding
        // rule, this line and FS-06 §5 move together again.
        FontMeasurement.RowPaddingPx.ShouldBe(2);
    }

    [Theory]
    [MemberData(nameof(Open13Documents))]
    public void The_anchor_each_document_records_is_the_one_the_derivation_reaches(string path)
    {
        // FS-06 OPEN-2 is a measurement handed to a human who will not run this suite: whoever
        // builds its oracle rig reads these three documents and fits a padding rule to what they
        // say. A number that is wrong in the prose is therefore not a typo, it is a wrong
        // instruction — and it is wrong in a place the compiler, the format gate and every other
        // test are blind to. This holds all three documents to the two numbers the code uses.
        //
        // Whitespace-normalised because the documents wrap these sentences across lines, and the
        // claim is the words, not the line breaks.
        string text = Normalised(Document(path));

        string anchor = FormattableString.Invariant($"{AnchorRowHeightPx} px = {AnchorRowHeightPt} pt");
        string padding = FormattableString.Invariant($"ROW_PADDING_PX = {FontMeasurement.RowPaddingPx}");

        text.ShouldContain(
            anchor,
            customMessage: $"{path} no longer states what FS-06 §5's anchor asks for ('{anchor}').");
        text.ShouldContain(
            padding,
            customMessage:
                $"{path} no longer states the padding the code uses ('{padding}'). The three "
                + "documents are the rig's instructions; a stale constant in them sends it after a "
                + "number this derivation does not produce.");

        // Stated as an absence, because that is the failure mode this front actually produced: the
        // prose kept a measurement the arithmetic had moved past, in four places at once, and the
        // compiler could not see any of them. OPEN-13's whole content was a gap between the rule
        // and the anchor; there is none now, so a document still stating one is out of date.
        text.ShouldNotContain(
            " pt out",
            customMessage:
                $"{path} still states a gap between the derivation and FS-06 §5's anchor. There is "
                + $"none — {nameof(The_derivation_reaches_FS06_5s_acceptance_anchor_FS06_OPEN13)} "
                + "computes the anchor exactly. If the sentence is a historical note about the "
                + "padding that used to be 5, word it without \"pt out\".");
    }

    [Fact]
    public void FS03_states_the_same_physical_row_padding_this_module_derives()
    {
        // FS-06 OPEN-13's resolution rests on a claim about ANOTHER module's normative text: that
        // FS-03 §3.2 step 4's "1 px padding top + bottom" is the same physical padding as
        // ROW_PADDING_PX. Four sites state it — FS-06 §5, this file's remarks, the probe doc and the
        // fixture README — and until this test nothing read FS-03. That is the shape of the defect
        // OPEN-13 itself was: one constant agreed across prose and checked by nothing. It is also a
        // text expected to move, because FS-03 §3.2 step 4 is marked provisional under FS-03's own
        // OPEN-3.
        //
        // Matched against ROW_PADDING_PX × 0.75 rather than against the literal 1.5, so that a
        // padding refitted on either side without the other moving in lockstep reds here instead of
        // quietly re-opening the disagreement.
        string text = Normalised(Document(Fs03Document));

        string step4 = FormattableString.Invariant(
            $"need = RoundUpToMultipleOf((contentH + {FontMeasurement.RowPaddingPx * 0.75}), 0.75)");

        text.ShouldContain(
            step4,
            customMessage:
                $"{Fs03Document} no longer states the row padding FS-06 §5 is reconciled with "
                + $"('{step4}' — ROW_PADDING_PX × 0.75 pt). FS-06 OPEN-13 was closed by making the "
                + "two modules one formula; if either padding moves alone, one workbook has two "
                + "normative row heights again — the exact defect OPEN-13 closed. When OPEN-2's "
                + "sweep (RE-479) refits ROW_PADDING_PX, FS-03 §3.2 step 4 moves with it.");
    }

    [Fact]
    public void FS03_step_4_and_FS06_5_derive_one_row_height_at_every_size()
    {
        // The claim above, executed rather than argued. FS-03 §3.1 sends a workbook that states no
        // sheetFormatPr — this fixture's case — to "§3.2 step 4 with lines=1", so one workbook is
        // governed by both modules at once and they had better agree:
        //
        //   FS-03 §3.2 step 4:  need = RoundUpToMultipleOf((contentH + 1.5), 0.75), contentH = lineHeightPt
        //   FS-06 §5:           (ceil(lineHeightPt × 96/72) + ROW_PADDING_PX) × 0.75
        //
        // They are the same function of the line height, for every font and every size, because
        // 1.5 / 0.75 = 2 = ROW_PADDING_PX exactly and ceil(y + n) = ceil(y) + n for integer n. Not
        // two formulas that happen to meet at Carlito 11 pt: with the padding at 5 they differed by
        // 2.25 pt at every size, and the anchor was merely where that was visible.
        //
        // Held across both em squares and all eight OPEN-2 sizes so it cannot pass by coincidence at
        // the one size either module states an expectation for.
        foreach (string file in BothFamilies)
        {
            FontMetrics metrics = FontMeasurement.ReadMetrics(Resolved(file));

            foreach (double sizePt in Open2SizesPt)
            {
                double contentH = metrics.LineHeightPt(sizePt);
                double need = RoundUpToMultipleOf(contentH + (FontMeasurement.RowPaddingPx * 0.75), 0.75);

                need.ShouldBe(
                    FontMeasurement.DefaultRowHeightPt(metrics, sizePt),
                    $"{file} at {sizePt} pt: FS-03 §3.2 step 4 and FS-06 §5 must derive one row "
                    + $"height from one line height ({contentH} pt), not two.");
            }
        }
    }

    [Fact]
    public void The_out_of_range_message_spells_its_numbers_the_same_under_any_culture()
    {
        // FS-00 §3 R4, on the one string in this front a consumer reads rather than computes.
        // LineHeightPx builds its message with FormattableString.Invariant on purpose — the three
        // numbers in it are a font's em sum, a derived pixel count and the bound they broke, and an
        // exception that spelled them "1,220703125" on a comma-decimal host would make the same
        // defect two bug reports. Nothing else asserts that choice, so removing the Invariant is a
        // change no gate would have caught.
        FontMetrics carlito = FontMeasurement.ReadMetrics(Resolved(NormalFontFile));

        string message = InCommaDecimalCulture(
            () => Should.Throw<ArgumentOutOfRangeException>(
                () => FontMeasurement.DefaultRowHeightPt(carlito, 1e30)).Message);

        // Carlito's summed extent, 2500/2048, and the line height 1e30 pt derives from it.
        message.ShouldContain("1.220703125");
        message.ShouldContain("1.6276041666666667E+30");

        message.ShouldNotContain(
            "1,220703125",
            customMessage: "the summed extent was formatted with the host's culture.");
        message.ShouldNotContain(
            "1,6276041666666667E+30",
            customMessage: "the line height was formatted with the host's culture.");
    }

    [Fact]
    public void Metrics_with_no_vertical_extent_derive_the_padding_alone()
    {
        // The guard's lower bound is `>= 0`, not `> 0`, and this is that boundary stated rather
        // than left to be inferred from the tests either side of it: a face whose three vertical
        // ratios are all zero derives a row height of ROW_PADDING_PX alone — 2 px, 1.5 pt — and is
        // accepted. FS-06 §5 states no floor, so refusing here would be this reader's rule; the
        // reachable route to it is pinned in FontMetricsTests
        // (An_OS2_window_of_zero_is_read_as_no_extent_rather_than_refused), where a rule-2 font
        // whose OS/2 window is 0/0 produces exactly these metrics from committed bytes.
        FontMetrics flat = new(
            Ascent: 0.0,
            Descent: 0.0,
            LineGap: 0.0,
            CapHeight: 0.7,
            XHeight: 0.5,
            UnderlinePos: -0.1,
            UnderlineThickness: 0.05,
            StrikePos: 0.25,
            StrikeThickness: 0.05);

        flat.LineHeightPt(NormalFontSizePt).ShouldBe(0.0);
        FontMeasurement.LineHeightPx(flat, NormalFontSizePt).ShouldBe(0);
        FontMeasurement.DefaultRowHeightPx(flat, NormalFontSizePt).ShouldBe(FontMeasurement.RowPaddingPx);
        FontMeasurement.DefaultRowHeightPt(flat, NormalFontSizePt).ShouldBe(1.5, "2 × 0.75");
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it. Same
    /// technique and same reason as <c>FontMetricsTests</c> and <c>MaxDigitWidthTests</c>: the repo
    /// builds with <c>InvariantGlobalization</c>, so a hostile clone of the invariant culture
    /// stands in for de-DE. <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution
    /// context only, so a concurrently running test collection is unaffected.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run under the hostile culture.</param>
    /// <returns>The body's result.</returns>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            CultureInfo.CurrentCulture = culture;

            // Self-check: if the culture ever stops being hostile this test becomes a no-op.
            0.75.ToString(CultureInfo.CurrentCulture).ShouldBe("0,75");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>
    /// FS-03 §3.2's <c>RoundUpToMultipleOf</c>, spelled the way FS-03 spells it so that
    /// <see cref="FS03_step_4_and_FS06_5_derive_one_row_height_at_every_size"/> compares FS-06 §5
    /// against that module's own formula rather than against a rearrangement of it.
    /// </summary>
    /// <param name="value">The value to round up.</param>
    /// <param name="multiple">The multiple to round up to.</param>
    /// <returns>The smallest multiple of <paramref name="multiple"/> that is not less than <paramref name="value"/>.</returns>
    private static double RoundUpToMultipleOf(double value, double multiple) =>
        Math.Ceiling(value / multiple) * multiple;

    /// <summary>One repo document's text.</summary>
    /// <param name="relative">Repo-relative path, forward-slashed.</param>
    /// <returns>The file's text.</returns>
    private static string Document(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>
    /// A document with every run of whitespace collapsed to one space, so a claim can be matched as
    /// the words it is made of rather than as the line breaks a Markdown wrap happened to put in it.
    /// </summary>
    /// <param name="text">The document text.</param>
    /// <returns>The normalised text.</returns>
    private static string Normalised(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>One part of a package, as its root element.</summary>
    /// <param name="package">The opened package.</param>
    /// <param name="partName">The part's name inside it.</param>
    /// <returns>The part's root element.</returns>
    /// <exception cref="InvalidOperationException">The package carries no such part.</exception>
    private static XElement ReadPart(ZipArchive package, string partName)
    {
        ZipArchiveEntry entry = package.GetEntry(partName)
            ?? throw new InvalidOperationException($"{Fixture}: the package carries no '{partName}' part.");

        using Stream content = entry.Open();
        return XElement.Load(content);
    }

    /// <summary>
    /// The <c>font</c> record the <c>Normal</c> cell style resolves to, walked the way FS-01 §6.1
    /// resolves it: <c>cellStyles/cellStyle[@name='Normal']/@xfId</c> indexes <c>cellStyleXfs</c>,
    /// whose <c>@fontId</c> indexes <c>fonts</c>.
    /// </summary>
    /// <remarks>
    /// Three hops rather than "the first font", because the first font being the Normal one is a
    /// property of how this fixture happens to be written and not of what the derivation is keyed
    /// to. A fixture that grew a second font would still satisfy a first-font check while measuring
    /// the wrong face.
    /// </remarks>
    /// <param name="styles">The style part's root element.</param>
    /// <returns>The Normal style's font record.</returns>
    private static XElement NormalStyleFont(XElement styles)
    {
        XElement normal = styles.Element(Main + "cellStyles")!
            .Elements(Main + "cellStyle")
            .Single(style => Attribute(style, "name") == "Normal");

        int styleXfIndex = int.Parse(Attribute(normal, "xfId")!, CultureInfo.InvariantCulture);
        XElement styleXf = styles.Element(Main + "cellStyleXfs")!.Elements(Main + "xf").ElementAt(styleXfIndex);

        int fontIndex = int.Parse(Attribute(styleXf, "fontId")!, CultureInfo.InvariantCulture);
        return styles.Element(Main + "fonts")!.Elements(Main + "font").ElementAt(fontIndex);
    }

    /// <summary>One attribute's value, or <see langword="null"/> when the element does not state it.</summary>
    /// <param name="element">The element, or <see langword="null"/> when it is absent.</param>
    /// <param name="name">The attribute's local name — none of these are namespaced.</param>
    /// <returns>The value, or <see langword="null"/>.</returns>
    private static string? Attribute(XElement? element, string name) => element?.Attribute(name)?.Value;

    /// <summary>The fixture's directory under <c>spec/fixtures/</c>.</summary>
    /// <returns>The absolute path.</returns>
    private static string FixtureDirectory() =>
        Path.Combine(RepoRoot(), "spec", "fixtures", Fixture.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// The repo root, identified by <c>rendlio.sln</c>. Walked up from the test assembly rather than
    /// taken from a compile-time source path, which CI's deterministic-path rewriting would break.
    /// </summary>
    /// <returns>The absolute path of the repo root.</returns>
    /// <exception cref="InvalidOperationException">No <c>rendlio.sln</c> above the test assembly.</exception>
    private static string RepoRoot()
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

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }

    /// <summary>One of the twenty-six bundled faces, as FS-06 §1 would have resolved it.</summary>
    /// <param name="file">The face's file name under <c>Assets/Fonts</c>.</param>
    /// <returns>The resolved font.</returns>
    private static ResolvedFont Resolved(string file)
    {
        BundledFontFace face = BundledFonts.Faces.Single(
            candidate => candidate.ResourceName == FontResourcePrefix + file);

        return new ResolvedFont(
            IrFontId: 0,
            Requested: new FontKey(face.Family, face.Bold, face.Italic),
            UsedFamily: face.Family,
            UsedBold: face.Bold,
            UsedItalic: face.Italic,
            Source: FontSource.Bundled,
            SubstitutionReason: null,
            FontBytes: face.ReadBytes(),
            SourceSha256: face.Sha256,
            Synthetic: SyntheticStyle.None);
    }
}
