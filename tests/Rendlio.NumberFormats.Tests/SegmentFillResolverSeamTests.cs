using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §17's "Who computes what" seam, exercised at the tier that exists today: the display
/// <see cref="INumberFormatEngine.Format"/> <em>actually</em> returns, handed to
/// <see cref="SegmentFillResolver"/> with layout's two numbers stubbed.
/// </summary>
/// <remarks>
/// <para><b>Why this file exists beside <see cref="SegmentFillResolverTests"/>.</b> That file states
/// §17's arithmetic over displays it writes by hand, which is the right shape for asserting a
/// formula — a reader checks <c>floor((A − W) / advance(ch))</c> against a segment list on the same
/// screen. What a hand-written display cannot notice is the engine ceasing to produce it:
/// <c>The_accounting_shape_resolves_to_the_segments_FS02_prints_for_it</c> would stay green if
/// <c>_($* #,##0.00_)</c> compiled to a different segment order tomorrow, because its input is a
/// literal. The fixture JSONs pin the engine's half and that file pins the resolver's half, and
/// until this one the two halves were two hand-maintained lists with nothing tying them — the same
/// drift <see cref="ExpectedStringsFixtureTests.Every_cell_binding_names_the_workbook_cell_carrying_that_code"/>
/// exists to catch between the workbook writer and the JSON.</para>
/// <para><b>What is stubbed and what is not.</b> FS-03 is the caller that closes this seam for real:
/// it computes <c>A</c>, supplies the cell font's advance function and makes §17 rules 1–3's
/// decision of which member to call. Its metrics do not exist yet, so <c>A</c> and the advance are
/// stubbed exactly as <see cref="SegmentFillResolverTests"/> stubs them — every glyph 5 pt, so a
/// count reads as <c>floor(width / 5)</c> by hand. The display is <b>not</b> stubbed, and that is
/// the whole of what this file adds.</para>
/// </remarks>
public sealed class SegmentFillResolverSeamTests
{
    /// <summary>The uniform stub: every glyph 5 pt.</summary>
    private const double Glyph = 5;

    /// <summary>
    /// A width leaving a visible run of fill beside the widest fixed segments here — <c>NUM/fill-skip</c>
    /// carries eleven characters of them, 55 pt under the stub, so 100 leaves 45 to divide.
    /// </summary>
    private const double Wide = 100;

    /// <summary>The §18 row this work item pins, and the reason <c>NUM/fill-skip</c> exists.</summary>
    private const int Row50 = 50;

    /// <summary>
    /// The table: every fixture case whose display carries a fill, with the display §17 resolves it
    /// to at the stated width. <see cref="The_table_covers_every_fill_the_two_fixtures_produce"/>
    /// keeps it complete, so a later case that gains a fill cannot skip this file.
    /// </summary>
    private static IReadOnlyList<Resolution> Table { get; } =
    [
        // `_($* #,##0.00_)` — skip, `$`, fill, `1,234.57`, skip. W = (1 + 1 + 8 + 1) × 5 = 55 pt,
        // so A = 100 leaves 45: nine spaces between the currency sign and the digits.
        new(
            NumFixtures.FillSkip,
            "Sheet1!A3",
            Wide,
            Describe(new OutSkip('('), new OutText("$" + Repeat(' ', 9) + "1,234.57"), new OutSkip(')'))),

        // `_(* #,##0.00*-_)` — §4 drops the second `*` (W2108), so the surviving fill is the FIRST
        // one and W is a glyph lighter than the row above: (1 + 8 + 1) × 5 = 50, leaving ten.
        new(
            NumFixtures.FillSkip,
            "Sheet1!A4",
            Wide,
            Describe(new OutSkip('('), new OutText(Repeat(' ', 10) + "1,234.57"), new OutSkip(')'))),

        // `_(m/d/yyyy*-_)` — §10 renders its own section, so this is a second code path to the same
        // three segment kinds. W = (1 + 8 + 1) × 5 = 50, and the fill trails the digits.
        new(
            NumFixtures.FillSkip,
            "Sheet1!A5",
            Wide,
            Describe(new OutSkip('('), new OutText("1/1/2023" + Repeat('-', 10)), new OutSkip(')'))),

        // The two displays that already ARE a fill — §6 step 1.4's no-match and §10.1 rule 1's
        // negative serial. W = 0, so the whole width divides: floor(12 / 5) = 2.
        new(NumFixtures.HashFill, "Sheet1!A9", 12, Describe(new OutText("##"))),
        new(NumFixtures.HashFill, "Sheet1!A10", 12, Describe(new OutText("##"))),
    ];

    /// <summary>The <see cref="Table"/>, as theory data.</summary>
    public static TheoryData<string, string, double, string> Resolutions
    {
        get
        {
            var data = new TheoryData<string, string, double, string>();
            foreach (Resolution row in Table)
            {
                data.Add(row.Fixture, row.Cell, row.AvailableWidth, row.Expected);
            }

            return data;
        }
    }

    private static IReadOnlyList<uint> DefaultPalette => IndexedPalette.Default.LegacyValues;

    /// <param name="fixture">The fixture id.</param>
    /// <param name="cell">The workbook cell the case is bound to.</param>
    /// <param name="availableWidth">§17 rule 2's <c>A</c>, which FS-03 will compute.</param>
    /// <param name="expected">The resolved display, described the way the fixture format spells one.</param>
    [Theory]
    [MemberData(nameof(Resolutions))]
    public void The_resolver_finishes_the_display_the_engine_actually_produced(
        string fixture,
        string cell,
        double availableWidth,
        string expected)
    {
        IReadOnlyList<OutSegment> display = Render(fixture, cell);

        // Non-vacuity, and the reason this case is in the table at all: §17 has something to resolve
        // only because the engine put a fill in the display. A case that stopped carrying one would
        // otherwise sail through by coming back unchanged.
        display.OfType<OutFill>().Count().ShouldBe(1, cell);

        ExpectedStrings.Describe(SegmentFillResolver.Resolve(display, availableWidth, UniformAdvance))
            .ShouldBe(expected, cell);
    }

    /// <summary>
    /// The table's completeness, in the direction that can rot: every fill the two fixtures produce
    /// has a row above.
    /// </summary>
    /// <remarks>
    /// Derived from the engine rather than from a count, so a fixture case that gains a <c>*</c>
    /// later fails here instead of quietly resolving nowhere. The converse direction is
    /// <see cref="The_resolver_finishes_the_display_the_engine_actually_produced"/>'s own
    /// <c>OfType&lt;OutFill&gt;</c> assertion: a row naming a case with no fill fails there.
    /// </remarks>
    [Fact]
    public void The_table_covers_every_fill_the_two_fixtures_produce()
    {
        List<string> carryingAFill = [];
        foreach ((ExpectedStringsFile file, ExpectedStringsCase item) in Fixtures())
        {
            if (item.Expect.Segments is not null && Render(file, item).OfType<OutFill>().Any())
            {
                // Asserted rather than suppressed: `cell` is optional on a case, and a fill-bearing
                // one that stopped naming its cell would put a null into the comparison below and
                // fail it with a message about the wrong thing.
                carryingAFill.Add(item.Cell.ShouldNotBeNull(
                    $"'{item.FormatCode}' produces a fill, so §17 resolves it and its case has to "
                    + "name the workbook cell this file's table binds a row to."));
            }
        }

        carryingAFill.Order(StringComparer.Ordinal).ShouldBe(
            Table.Select(static row => row.Cell).Order(StringComparer.Ordinal),
            customMessage: "Every display these two fixtures produce with a fill in it is a case "
                + "FS-02 §17 resolves, so it needs a row in this file's table.");
    }

    /// <summary>
    /// The other side of the same sweep: a display with no fill is returned as-is, and nothing in it
    /// is measured.
    /// </summary>
    /// <remarks>
    /// The advance function throws, so this asserts §17's fast path over every display the two
    /// fixtures really produce rather than over one hand-made list — which is what makes it a
    /// statement about the engine's output and not about the resolver alone. Reference identity
    /// rather than equality: §17 has nothing to do to these displays, so the canonical form the
    /// engine already built is the answer, and allocating a copy of it would be work FS-03 pays for
    /// on almost every cell in a workbook.
    /// </remarks>
    [Fact]
    public void Every_display_the_engine_produces_without_a_fill_comes_back_untouched_and_unmeasured()
    {
        int unchanged = 0;
        foreach ((ExpectedStringsFile file, ExpectedStringsCase item) in Fixtures())
        {
            if (item.Expect.Segments is null)
            {
                continue;
            }

            IReadOnlyList<OutSegment> display = Render(file, item);
            if (display.OfType<OutFill>().Any())
            {
                continue;
            }

            SegmentFillResolver.Resolve(
                    display,
                    Wide,
                    _ => throw new InvalidOperationException($"{item.Cell} has nothing to measure."))
                .ShouldBeSameAs(display, item.Cell);
            unchanged++;
        }

        // §17 resolves five of the fifteen cases and leaves ten alone; a sweep that found none of
        // the ten would assert nothing at all.
        unchanged.ShouldBeGreaterThanOrEqualTo(10);
    }

    /// <summary>
    /// §18 row 50 — <c>1234.567</c> under <c>0.00_);(0.00)</c> → <c>1234.57</c> + <c>⌴())</c> — is
    /// what layout draws at <em>every</em> width, because its second segment is a skip and §17 never
    /// turns a skip into glyphs.
    /// </summary>
    /// <remarks>
    /// <para>The row this work item pins, asserted through the resolver as well as through the
    /// engine. <see cref="Fs02WorkedExamplesTests"/> ties the case to §18's table and
    /// <see cref="ExpectedStringsFixtureTests"/> ties it to the engine; what neither says is that
    /// the row survives §17. It matters because row 50's expected output <em>contains</em> a
    /// width-resolved segment: a reader could reasonably expect the row to be the width-dependent
    /// one, and it is not — the accounting idiom reserves the width of the <c>)</c> the negative
    /// section spends on a real one, and reserving is all it ever does.</para>
    /// <para>Found by its <c>row</c> claim rather than by cell, so the assertion follows the row if
    /// the fixture reorders.</para>
    /// </remarks>
    [Fact]
    public void FS02_row_50_survives_resolution_at_every_width_because_a_skip_is_not_a_fill()
    {
        (ExpectedStringsFile file, ExpectedStringsCase item) = Fixtures()
            .Single(static entry => entry.Item.Row == Row50);

        item.Cell.ShouldBe("Sheet1!A1");
        IReadOnlyList<OutSegment> display = Render(file, item);
        ExpectedStrings.Describe(display).ShouldBe("text(1234.57) skip())");

        // Wide, exact, too narrow for a single glyph, and negative — the four shapes §17 rule 2's
        // `A` can take. The display is the same object every time.
        foreach (double width in new[] { Wide, Glyph, 0.5, -40 })
        {
            SegmentFillResolver.Resolve(display, width, UniformAdvance).ShouldBeSameAs(
                display,
                customMessage: $"§18 row 50 is width-independent; A = {width} changed it.");
        }
    }

    /// <summary>
    /// §17's two counts, where they visibly disagree, driven off the engine's own output: a display
    /// that <em>is</em> a fill resolves through the Fill paragraph and may vanish, while rule 4's
    /// replacement display always shows at least one <c>#</c>.
    /// </summary>
    /// <remarks>
    /// <see cref="SegmentFillResolverTests.A_hash_fill_display_resolves_through_the_fill_rule_and_not_rule_4s_floor"/>
    /// states the same thing over a hand-written <c>[OutFill('#')]</c>. This one establishes that the
    /// engine really does emit that display for §6 step 1.4 and §10.1 rule 1 — which is the premise
    /// the whole distinction rests on, and the premise §17 spells out rather than leaving derived.
    /// What Excel prints for either path, character and count both, is OPEN-3.
    /// </remarks>
    /// <param name="cell">The fixture cell.</param>
    /// <param name="clause">The FS clause that display comes from.</param>
    [Theory]
    [InlineData("Sheet1!A9", "§6 step 1.4, no conditional section matched")]
    [InlineData("Sheet1!A10", "§10.1 rule 1, negative serial under 1900")]
    public void An_engine_produced_hash_fill_resolves_through_the_fill_rule_not_rule_4s_floor(
        string cell,
        string clause)
    {
        IReadOnlyList<OutSegment> display = Render(NumFixtures.HashFill, cell);
        ExpectedStrings.Describe(display).ShouldBe("fill(#)", clause);

        // W = 0, so the Fill paragraph divides the whole of A — and its floor is zero, not one.
        double underOneGlyph = Glyph - 0.001;
        SegmentFillResolver.Resolve(display, underOneGlyph, UniformAdvance).ShouldBeEmpty(clause);

        // Rule 4's replacement display at the same width shows one, "clipped to the cell" by FS-03.
        ExpectedStrings.Describe(SegmentFillResolver.HashFill(underOneGlyph, UniformAdvance))
            .ShouldBe("text(#)", clause);
    }

    /// <summary>Every case of both §17 fixtures, with the file its defaults come from.</summary>
    private static IEnumerable<(ExpectedStringsFile File, ExpectedStringsCase Item)> Fixtures()
    {
        foreach (string fixture in new[] { NumFixtures.FillSkip, NumFixtures.HashFill })
        {
            ExpectedStringsFile file = ExpectedStrings.Load(fixture);
            foreach (ExpectedStringsCase item in file.Cases)
            {
                yield return (file, item);
            }
        }
    }

    /// <summary>The engine's display for the case bound to one cell.</summary>
    private static IReadOnlyList<OutSegment> Render(string fixture, string cell)
    {
        ExpectedStringsFile file = ExpectedStrings.Load(fixture);
        return Render(
            file,
            file.Cases.Single(item => string.Equals(item.Cell, cell, StringComparison.Ordinal)));
    }

    /// <summary>
    /// The engine's display for one case, compiled and formatted the way the fixture driver does it.
    /// </summary>
    private static IReadOnlyList<OutSegment> Render(ExpectedStringsFile file, ExpectedStringsCase item)
    {
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            item.FormatCode,
            ExpectedStrings.Culture(item.Culture ?? file.EngineCulture),
            item.Date1904 ?? file.Date1904,
            file.Palette is null ? DefaultPalette : [.. file.Palette.Select(ExpectedStrings.Color)]);

        return engine.Format(ExpectedStrings.Cell(item.Value), compiled).Segments;
    }

    private static double UniformAdvance(char ch) => Glyph;

    private static string Describe(params OutSegment[] segments) => ExpectedStrings.Describe(segments);

    private static string Repeat(char ch, int count) => new(ch, count);

    /// <summary>One row of <see cref="Table"/>.</summary>
    /// <param name="Fixture">The fixture id.</param>
    /// <param name="Cell">The workbook cell the case is bound to.</param>
    /// <param name="AvailableWidth">§17 rule 2's <c>A</c>.</param>
    /// <param name="Expected">The resolved display, described.</param>
    private sealed record Resolution(
        string Fixture,
        string Cell,
        double AvailableWidth,
        string Expected);
}
