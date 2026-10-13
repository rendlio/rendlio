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

    /// <summary>
    /// The premise <see cref="SegmentFillResolver.Resolve"/>'s two-fill refusal rests on, stated to
    /// every renderer that emits a fill rather than to the compiler alone: each of FS-02 §5's eight
    /// section kinds puts its <c>*</c> where §17 can resolve it, and no display the engine produces
    /// carries a second one.
    /// </summary>
    /// <remarks>
    /// <para><b>Why this is not <see cref="SegmentFillResolverTests.A_second_fill_in_one_display_is_refused_rather_than_resolved"/>
    /// again.</b> That test states the refusal over a hand-made display. What it cannot say is that
    /// the refusal stays <em>unreachable</em>, which is what the resolver's own documentation claims
    /// — "§4 emits a token for the first <c>*</c> of a section only and §6 applies one section". That
    /// claim is about the compiler, but the segments are built by six sites across five renderers,
    /// and two of those renderers — <see cref="SectionKind.Scientific"/>'s and
    /// <see cref="SectionKind.Fraction"/>'s — landed with RE-132 on the base this branch was rebased
    /// onto, after this file was written. §9's blanking is a second fill-emitting site inside one of
    /// them. A renderer that emitted a section's fill twice would turn a documented-unreachable
    /// <see cref="ArgumentException"/> into a production throw with nothing on the §17 side to say
    /// so, and the eligibility half of this work item's audit noticed the two new kinds while this
    /// half did not.</para>
    /// <para><b>Derived, not pinned.</b> With every glyph 5 pt, §17 rule 2's <c>W</c> is the fixed
    /// characters' count times 5 — counted here off the display the engine returned, so this asserts
    /// §17's arithmetic (the fill at 0, a skip at its own width) without restating what any other
    /// work item's rendering ground truth says those characters are. The one-fill-per-kind assertion
    /// is what keeps it non-vacuous: a kind whose renderer stopped emitting its fill fails there
    /// rather than quietly resolving nothing.</para>
    /// </remarks>
    [Fact]
    public void Every_section_kind_puts_its_fill_where_section_17_resolves_it_and_never_puts_two()
    {
        var engine = new NumberFormatEngine();

        foreach (SectionKind kind in Enum.GetValues<SectionKind>())
        {
            string code = FilledCodeOf(kind);
            CompiledFormat compiled = engine.Compile(
                code,
                CultureSpec.EnUs,
                date1904: false,
                DefaultPalette);

            // The representative has to still be of its kind, or the sweep below states §17 over a
            // section FS-02 §5 classifies somewhere else.
            compiled.Sections[0].Kind.ShouldBe(kind, code);

            // Non-vacuity, per kind and in the direction that rots: the value that selects this
            // kind's own section has to produce a display with the fill in it. Eight kinds, and
            // this is the assertion a ninth one's renderer has to satisfy.
            IReadOnlyList<OutSegment> own = engine.Format(SelectingValueFor(kind), compiled).Segments;
            own.OfType<OutFill>().Count().ShouldBe(
                1,
                $"FS-02 §5's {kind} sections carry a `*` in '{code}', so §17 has one to resolve.");

            foreach (CellValue value in FillSweepValues)
            {
                Section17Resolves(
                    engine.Format(value, compiled).Segments,
                    $"'{code}' over a {value.Kind}");
            }
        }
    }

    /// <summary>
    /// §9 step 4's blanked fraction area reaches §17 as skips — the newest producer of the segment
    /// kind rule 2 subtracts, and the only one that emits a run of them for a <em>value</em> rather
    /// than for a <c>_</c> token.
    /// </summary>
    /// <remarks>
    /// §9 step 4 blanks the fraction area of <c>5</c> under <c># ?/?</c> and the renderer spends that
    /// as one <see cref="OutSkip"/> per character "so the column keeps the width the fraction would
    /// have taken (§9 step 4, §17)". §17 is where the reservation is actually paid for: rule 2's
    /// <c>W</c> counts every one of those skips, so the fill in the same display gets that much less
    /// width. The code carries no <c>_</c> at all, which is what makes the skip run the renderer's
    /// own rather than the compiler's.
    /// </remarks>
    [Fact]
    public void A_blanked_fraction_area_reaches_section_17_as_skips_and_takes_width_from_the_fill()
    {
        const string Code = "# ?/?*-";
        Code.ShouldNotContain("_");

        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            Code,
            CultureSpec.EnUs,
            date1904: false,
            DefaultPalette);
        IReadOnlyList<OutSegment> blanked = engine.Format(CellValue.ForNumber(5), compiled).Segments;

        // The premise: §9 step 4 really did blank, and it blanked into skips.
        blanked.OfType<OutSkip>().Count().ShouldBeGreaterThanOrEqualTo(
            3,
            "§9 step 4 blanks `# ?/?` on 5, and the renderer reserves the width as one skip per "
            + "character the code wrote — the numerator, the slash and the denominator at least.");
        blanked.OfType<OutFill>().Count().ShouldBe(1);

        // And the resolution, whose count is only right because those skips were measured.
        Section17Resolves(blanked, Code);
    }

    /// <summary>
    /// §17's fill rule over one display the engine really produced, with the count derived from the
    /// display rather than pinned: skips survive it, and the fill becomes exactly the glyphs the
    /// width left over holds.
    /// </summary>
    /// <remarks>
    /// The derivation is the uniform stub's whole point: every glyph is 5 pt, so rule 2's <c>W</c> is
    /// <c>5 ×</c> the fixed characters — an <see cref="OutText"/>'s length and one per
    /// <see cref="OutSkip"/>, the fill itself at 0 — and the count is <c>floor((A − W) / 5)</c>, not
    /// below zero. A resolver that measured a skip at nothing, or the fill at its own width, lands a
    /// different count here.
    /// </remarks>
    /// <param name="display">The display <see cref="INumberFormatEngine.Format"/> returned.</param>
    /// <param name="where">What produced it, for the failure message.</param>
    private static void Section17Resolves(IReadOnlyList<OutSegment> display, string where)
    {
        // The refusal's premise. Asserted before Resolve is called, so a display with two fills
        // fails as the invariant it is rather than as an ArgumentException out of the resolver.
        display.OfType<OutFill>().Count().ShouldBeLessThanOrEqualTo(
            1,
            $"{where} produced two fills. FS-02 §4 emits a token for the first `*` of a section only "
            + "(the rest are W2108) and §6 applies one section, which is the whole of why "
            + "SegmentFillResolver.Resolve is allowed to refuse a second — OPEN-8.");

        IReadOnlyList<OutSegment> resolved = SegmentFillResolver.Resolve(display, Wide, UniformAdvance);

        // §17 "Skip": no glyphs, so never expanded, never dropped, never reordered.
        resolved.OfType<OutSkip>().Select(static skip => skip.Ch).ShouldBe(
            display.OfType<OutSkip>().Select(static skip => skip.Ch),
            customMessage: where);

        if (!display.OfType<OutFill>().Any())
        {
            resolved.ShouldBeSameAs(display, where);
            return;
        }

        int text = display.OfType<OutText>().Sum(static run => run.Text.Length);
        int fixedCharacters = text + display.OfType<OutSkip>().Count();
        int expected = Math.Max(0, (int)Math.Floor((Wide - (fixedCharacters * Glyph)) / Glyph));

        resolved.OfType<OutText>().Sum(static run => run.Text.Length).ShouldBe(
            text + expected,
            customMessage: $"{where}: §17 rule 2 measures {fixedCharacters} fixed characters at "
                + $"{Glyph}pt with the fill at 0, so A = {Wide} leaves the fill {expected} copies.");
    }

    /// <summary>Each of FS-02 §5's kinds, spelled with a fill and a skip in it.</summary>
    /// <remarks>
    /// <see cref="HashEligibilityAuditTests"/>'s representatives with <c>*-</c> and <c>_)</c>
    /// appended — the same two tokens <c>NUM/fill-skip</c>'s accounting shapes carry, so a failure
    /// here reads against §4's fill and skip rows rather than against a code invented for the test.
    /// Each is asserted to still be of its own kind where it is used.
    /// </remarks>
    /// <param name="kind">§5's section kind.</param>
    /// <returns>A format code whose first section is of that kind and carries a fill and a skip.</returns>
    private static string FilledCodeOf(SectionKind kind) => kind switch
    {
        SectionKind.Number => "0.00*-_)",
        SectionKind.Scientific => "0.00E+00*-_)",
        SectionKind.Fraction => "# ?/?*-_)",
        SectionKind.Date => "yyyy-mm-dd*-_)",
        SectionKind.Elapsed => "[h]:mm*-_)",
        SectionKind.Text => "@*-_)",
        SectionKind.General => "General*-_)",
        SectionKind.LiteralOnly => "\"n/a\"*-_)",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not one of FS-02 §5's kinds."),
    };

    /// <summary>A value that selects a section of the named kind rather than routing past it.</summary>
    /// <remarks>
    /// §12 rule 1 sends a text value to a text rendering whatever the code says, so a number is the
    /// value for every kind but <see cref="SectionKind.Text"/> — which is the one kind a number
    /// reaches only through §12 rule 4, and then as class Text.
    /// </remarks>
    /// <param name="kind">§5's section kind.</param>
    /// <returns>The value whose rendering goes through that kind's renderer.</returns>
    private static CellValue SelectingValueFor(SectionKind kind) => kind switch
    {
        SectionKind.Text => CellValue.ForText("abc"),
        _ => CellValue.ForNumber(1234.567),
    };

    /// <summary>Every value each filled code above is driven with — §2's five kinds.</summary>
    /// <remarks>
    /// The point of the sweep is the paths a code does <em>not</em> select: §12 rule 1's text
    /// rendering and §13's booleans, errors and blank all reach a display from somewhere else in the
    /// engine, and a fill emitted twice there resolves no better. <c>5</c> is in the list for §9
    /// step 4's blanking, which turns the fraction representative's display into a skip run.
    /// </remarks>
    private static IReadOnlyList<CellValue> FillSweepValues =>
    [
        CellValue.ForNumber(1234.567),
        CellValue.ForNumber(5),
        CellValue.ForNumber(-1234.567),
        CellValue.ForNumber(0),
        CellValue.ForText("abc"),
        CellValue.ForBoolean(true),
        CellValue.ForError(ExcelError.Div0),
        CellValue.Blank,
    ];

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
