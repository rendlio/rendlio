using System.Globalization;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §17's two width-dependent resolutions — the <c>*x</c> fill's count and rule 4's <c>#</c>
/// replacement — over a <b>stub</b> advance function.
/// </summary>
/// <remarks>
/// <para><b>Why a stub, and why that is the point rather than a shortcut.</b> §1 forbids this module
/// a font: it names no FS-03 or FS-06 type and measures no text, so the advance arrives as a
/// delegate. A stub that gives every glyph 5 pt therefore exercises exactly the arithmetic FS-02
/// owns, with the one input FS-03 owns held constant and legible — <c>floor(A / 5)</c> is a count a
/// reader can check by hand. Real Calibri advances would test FS-06's metrics through FS-02's
/// arithmetic and tell you nothing about either. The real-font, narrow-column and IR tiers belong to
/// FS-03/FS-06 and ride on <c>NUM/hash-fill</c>'s workbook once their metrics exist; that fixture's
/// README records the deferral.</para>
/// <para><see cref="VariableAdvance"/> is the second stub and it earns its place: a single-width
/// stub cannot tell "sums the advance of each character" from "multiplies a character count", and
/// those two differ on every real font. It gives the digits and the group separator different
/// widths, so a count derived from the wrong one is a different number.</para>
/// </remarks>
public sealed class SegmentFillResolverTests
{
    /// <summary>The uniform stub: every glyph 5 pt, so a count reads as <c>floor(width / 5)</c>.</summary>
    private const double Glyph = 5;

    [Theory]
    // §17 rule 4's count, `max(1, floor(A / advance('#')))`, across the boundaries the formula has.
    // A width under one glyph is the case the max exists for — a column too narrow for a single `#`
    // still shows one, clipped by FS-03 — and it is asserted from three directions: zero width, a
    // width just under one glyph, and a negative one, which is what an A of "column width minus
    // padding and indent" can come to on a very narrow column.
    [InlineData(0.0, 1)]
    [InlineData(0.1, 1)]
    [InlineData(4.999, 1)]
    [InlineData(-1.0, 1)]
    [InlineData(-1000.0, 1)]
    [InlineData(5.0, 1)]
    [InlineData(9.999, 1)]
    [InlineData(10.0, 2)]
    [InlineData(14.9, 2)]
    [InlineData(15.0, 3)]
    [InlineData(52.5, 10)]
    [InlineData(500.0, 100)]
    public void The_hash_count_is_max_of_one_and_the_glyphs_the_width_holds(double width, int expected)
    {
        IReadOnlyList<OutSegment> hashed = SegmentFillResolver.HashFill(width, UniformAdvance);

        // Rule 4 replaces "the entire cell display", so the result is that display and nothing
        // beside it: one glyph run of `#`, which is also §18's canonical form for one.
        hashed.ShouldBe([new OutText(new string('#', expected))]);
    }

    [Fact]
    public void The_hash_fill_asks_the_font_for_nothing_but_the_hash()
    {
        // §17 rule 4 divides A by `advance('#')` and by nothing else. Worth pinning because the
        // alternative — measuring the display it replaces — is a plausible misreading of rule 2's
        // neighbouring sentence, and it would make the count depend on the value being hidden.
        var asked = new List<char>();
        SegmentFillResolver.HashFill(52.5, ch =>
        {
            asked.Add(ch);
            return Glyph;
        });

        asked.Distinct().ShouldBe(['#']);
    }

    [Fact]
    public void A_display_with_no_fill_comes_back_untouched_and_unmeasured()
    {
        // Nothing in it is width-dependent, so §17's fill rule has nothing to measure for — and the
        // engine's canonical form is already the answer. The advance function is never called, which
        // is what makes this the allocation-free path FS-03 takes for almost every cell.
        IReadOnlyList<OutSegment> display = [new OutText("1234.57"), new OutSkip(')')];

        IReadOnlyList<OutSegment> resolved = SegmentFillResolver.Resolve(
            display,
            availableWidth: 40,
            static _ => throw new InvalidOperationException("Nothing here needs measuring."));

        resolved.ShouldBeSameAs(display);
    }

    [Fact]
    public void A_fill_becomes_the_glyphs_the_width_left_over_holds()
    {
        // §17: W is measured with the fill at 0, then n = floor((A − W) / advance(ch)). Here
        // W = 2 glyphs = 10 pt of `ab`, A = 40, so 30 pt buys 6 copies of `-`.
        Resolve([new OutText("ab"), new OutFill('-')], 40).ShouldBe([new OutText("ab------")]);
    }

    [Fact]
    public void The_expanded_fill_joins_the_runs_either_side_of_it()
    {
        // §18's canonical form has no two adjacent OutText runs, and expanding a fill is the one
        // operation that can create a pair. One glyph run is also what layout draws either way:
        // §14 puts one colour over the whole cell text, "fills and the # hash fill included".
        Resolve([new OutText("<"), new OutFill('.'), new OutText(">")], 30)
            .ShouldBe([new OutText("<....>")]);
    }

    [Theory]
    // The count's own boundaries, with two fixed glyphs in front of the fill: A − W = A − 10.
    [InlineData(0.0, 0)]
    [InlineData(10.0, 0)]
    [InlineData(14.999, 0)]
    [InlineData(15.0, 1)]
    [InlineData(19.999, 1)]
    [InlineData(20.0, 2)]
    [InlineData(-50.0, 0)]
    public void A_fill_the_width_cannot_hold_disappears_rather_than_going_negative(
        double width,
        int expected)
    {
        // §17's `n ≥ 0`. At n = 0 the fill leaves no segment at all — §18's canonical form carries
        // no empty OutText, so "the fill emitted nothing" and "there was no fill" are one display.
        IReadOnlyList<OutSegment> resolved = Resolve([new OutText("ab"), new OutFill('-')], width);

        resolved.ShouldBe(
            expected == 0 ? [new OutText("ab")] : [new OutText("ab" + new string('-', expected))],
            customMessage: width.ToString("R", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_skip_stays_a_segment_and_is_never_expanded_into_glyphs()
    {
        // §17 "Skip": layout advances the pen and draws nothing — "no glyphs, no underline/
        // strikethrough coverage". Expanding it into spaces would draw an underline where Excel
        // draws none, so the segment survives resolution even though a fill beside it does not.
        //
        // The display carries a fill deliberately. Without one, §17 has nothing to resolve and
        // `Resolve` returns the list untouched on its fast path, never reaching the segment loop at
        // all — so a fill-free display would make this assertion true of a resolver that expanded
        // every skip it ever looked at. W = 5 + 5 + 5 = 15, leaving 25 of A = 40 for the fill.
        Resolve([new OutSkip('('), new OutText("x"), new OutFill('-'), new OutSkip(')')], 40)
            .ShouldBe([new OutSkip('('), new OutText("x-----"), new OutSkip(')')]);

        // And on the fast path beside it, so both routes through the member are stated rather than
        // one standing in for the other.
        Resolve([new OutSkip('('), new OutText("x"), new OutSkip(')')], 40)
            .ShouldBe([new OutSkip('('), new OutText("x"), new OutSkip(')')]);
    }

    [Fact]
    public void A_skip_takes_width_from_the_fill_even_though_it_draws_nothing()
    {
        // The consequence of §17's two paragraphs read together: a skip's advance is part of rule
        // 2's W, so it is width the fill cannot have. Two skips and one glyph is W = 15, leaving
        // 25 of A = 40 — five copies — where dropping the skips from W would have bought seven.
        Resolve([new OutSkip('('), new OutFill('-'), new OutText("x"), new OutSkip(')')], 40)
            .ShouldBe([new OutSkip('('), new OutText("-----x"), new OutSkip(')')]);
    }

    [Fact]
    public void The_accounting_shape_resolves_to_the_segments_FS02_prints_for_it()
    {
        // §18 row 50's neighbour, and NUM/fill-skip's third cell: `_($* #,##0.00_)` over 1234.567.
        // The engine emits skip, run, fill, run, skip; W = 1 + 1 + 8 + 1 = 11 glyphs = 55 pt, so an
        // A of 100 leaves 45 — nine spaces between the currency sign and the digits.
        IReadOnlyList<OutSegment> display =
        [
            new OutSkip('('),
            new OutText("$"),
            new OutFill(' '),
            new OutText("1,234.57"),
            new OutSkip(')'),
        ];

        Resolve(display, 100).ShouldBe(
        [
            new OutSkip('('),
            new OutText("$         1,234.57"),
            new OutSkip(')'),
        ]);
    }

    [Fact]
    public void The_width_is_the_sum_of_each_characters_advance_and_not_a_character_count()
    {
        // A count-times-width reading of W is the plausible wrong one, so the display is chosen to
        // make the two readings give different answers: `1,234.5` is seven characters, and with `,`
        // and `.` at 2 pt its real width is 29 pt rather than 35. An A of 50 therefore leaves 21,
        // which buys FOUR copies of a 5 pt fill where the wrong reading's 15 would have bought three.
        // Nothing about the fill character's own advance changes: §4 admits one code unit for it.
        Resolve([new OutText("1,234.5"), new OutFill('-')], 50, VariableAdvance)
            .ShouldBe([new OutText("1,234.5----")]);

        // And the fill's own advance is read from the same function rather than assumed: with `1.5`
        // at 12 pt, an A of 40 leaves 28, so a 2 pt `.` fills fourteen slots — where the wrong
        // reading's 25 would have shown twelve.
        Resolve([new OutText("1.5"), new OutFill('.')], 40, VariableAdvance)
            .ShouldBe([new OutText("1.5..............")]);
    }

    [Fact]
    public void A_hash_fill_display_resolves_through_the_fill_rule_and_not_rule_4s_floor()
    {
        // The one place §17's two counts visibly disagree, so it is asserted rather than left to be
        // discovered. §6 step 1.4 and §10.1 rules 1 and 6 make the display `[OutFill('#')]` — a
        // fill, which §17's Fill paragraph resolves at `floor(A / advance('#'))` with W = 0 and no
        // lower bound but zero. Rule 4's `max(1, …)` is for the display it *replaces*, and
        // HashFill is the member that carries it. What Excel prints for step 1.4's path — fill
        // character and count both — is OPEN-3.
        Resolve([new OutFill('#')], 12).ShouldBe([new OutText("##")]);
        Resolve([new OutFill('#')], 4).ShouldBeEmpty();

        // Same width, the other member: rule 4 shows one.
        SegmentFillResolver.HashFill(4, UniformAdvance).ShouldBe([new OutText("#")]);
    }

    [Fact]
    public void An_empty_display_resolves_to_an_empty_display()
    {
        // §13's blank cell and §3's empty section both render nothing, and nothing is what a
        // too-narrow column does to it: rule 2's W is 0, so rule 3 renders it normally.
        SegmentFillResolver.Resolve([], 40, UniformAdvance).ShouldBeEmpty();
    }

    [Fact]
    public void Resolution_is_deterministic_and_holds_no_state_between_calls()
    {
        // FS-00 §3 R4. Asserted over the member that builds a list, because a cached builder or a
        // static StringBuilder is the shape that would pass a single call and fail a repeated one.
        IReadOnlyList<OutSegment> display = [new OutText("ab"), new OutFill('-'), new OutSkip(')')];

        string first = ExpectedStrings.Describe(Resolve(display, 40));
        for (int repeat = 0; repeat < 3; repeat++)
        {
            ExpectedStrings.Describe(Resolve(display, 40)).ShouldBe(first);
        }

        // And a different width is a different answer from the same input, which is what makes the
        // repetition above a statement about state rather than about a constant.
        ExpectedStrings.Describe(Resolve(display, 100)).ShouldNotBe(first);
    }

    [Fact]
    public void A_second_fill_in_one_display_is_refused_rather_than_resolved()
    {
        // §17 words n against "remaining cell width" and says nothing about how two fills divide
        // it — OPEN-8 is the probe that would settle it — so this module does not invent a rule.
        // Unreachable from the engine: §4 emits a token for the first `*` of a section only and
        // records W2108 for each of the rest (asserted end to end by NUM/fill-skip), and §6
        // applies exactly one section.
        ArgumentException error = Should.Throw<ArgumentException>(() => Resolve(
            [new OutFill('-'), new OutText("x"), new OutFill('=')],
            40));

        error.ParamName.ShouldBe("segments");
        error.Message.ShouldContain("OPEN-8");
    }

    [Fact]
    public void The_arguments_neither_member_can_work_from_are_refused_at_the_boundary()
    {
        Should.Throw<ArgumentNullException>(
            () => SegmentFillResolver.Resolve(null!, 40, UniformAdvance));
        Should.Throw<ArgumentNullException>(
            () => SegmentFillResolver.Resolve([new OutFill('-')], 40, null!));
        Should.Throw<ArgumentNullException>(() => SegmentFillResolver.HashFill(40, null!));

        // A width that is not a number is not a measurement: §17's floor of a NaN is not a count,
        // and the `n ≥ 0` and `max(1, …)` clamps would otherwise answer 0 and 1 for it silently.
        foreach (double width in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            string label = width.ToString("R", CultureInfo.InvariantCulture);

            Should.Throw<ArgumentOutOfRangeException>(
                () => Resolve([new OutFill('-')], width), customMessage: label);
            Should.Throw<ArgumentOutOfRangeException>(
                () => SegmentFillResolver.HashFill(width, UniformAdvance), customMessage: label);

            // …and on the fast path too, which reads no width at all: an argument contract that held
            // only for some displays would make the same bad call throw or not depending on the data
            // it was handed, which is the one thing a validating boundary must not do.
            Should.Throw<ArgumentOutOfRangeException>(
                () => Resolve([new OutText("ab")], width), customMessage: label);
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void An_advance_that_is_not_a_positive_width_is_refused(double advance)
    {
        // Not defensive scaffolding: §17 divides by this, so a zero makes the count no int holds
        // and a negative makes it run the wrong way. Named as the argument it belongs to, the way
        // Compile names a wrong-sized palette.
        Should.Throw<ArgumentOutOfRangeException>(
            () => Resolve([new OutText("ab"), new OutFill('-')], 40, _ => advance))
            .ParamName.ShouldBe("advance");
        Should.Throw<ArgumentOutOfRangeException>(
            () => SegmentFillResolver.HashFill(40, _ => advance))
            .ParamName.ShouldBe("advance");
    }

    [Fact]
    public void A_width_asking_for_more_glyphs_than_a_string_holds_is_refused_not_clamped()
    {
        // §17 puts no ceiling on the count and FS-12 §5's registry has no row for one, so capping
        // it here would be this module inventing a limit — which NumberFormatLimits says is an
        // FS-12 edit and a work item, never a silent addition. What is left is the arithmetic's own
        // bound, and it refuses rather than truncating: a silently shortened fill is precisely the
        // silent approximation FS-00 §3 forbids.
        double width = (int.MaxValue + 1024.0) * Glyph;

        Should.Throw<ArgumentOutOfRangeException>(
            () => SegmentFillResolver.HashFill(width, UniformAdvance))
            .ParamName.ShouldBe("availableWidth");
        Should.Throw<ArgumentOutOfRangeException>(
            () => Resolve([new OutFill('-')], width))
            .ParamName.ShouldBe("availableWidth");

        // The refusal is the far end of the range and nothing nearer: an ordinary width beside it
        // still resolves normally, so what is asserted above is the arithmetic running out rather
        // than a ceiling this module imposes. The exact boundary — a count of `int.MaxValue`, which
        // `Count` admits — cannot be asserted at all, because reaching the assertion would allocate
        // a ~4 GB string; a width that far out is 1.07e10 pt, which is not a column.
        Resolve([new OutText("ab"), new OutFill('-')], (10.0 * Glyph) + 10)
            .ShouldBe([new OutText("ab" + new string('-', 10))]);
    }

    [Fact]
    public void A_surrogate_pair_is_measured_as_the_two_code_units_it_is()
    {
        // The contract `Resolve`'s `advance` parameter states: "Called per UTF-16 code unit, so the
        // two halves of a surrogate pair are two calls whose advances sum." A quoted literal (§4)
        // admits any character, so an astral one reaches here. Pinned because the plausible
        // alternative — enumerating runes and asking once — is a different W and therefore a
        // different count: 3 + 4 = 7 pt of W leaves 33 of A = 40 and buys six copies, where asking
        // for the high surrogate alone would leave 37 and buy seven.
        var asked = new List<char>();
        double Advance(char ch)
        {
            asked.Add(ch);
            return ch switch { '\uD83D' => 3, '\uDE00' => 4, _ => Glyph };
        }

        Resolve([new OutText("😀"), new OutFill('-')], 40, Advance)
            .ShouldBe([new OutText("😀" + new string('-', 6))]);

        // Both halves were asked about, which is what makes the count above a statement about the
        // sum rather than a coincidence of the widths chosen.
        asked.ShouldContain('\uD83D');
        asked.ShouldContain('\uDE00');
    }

    [Fact]
    public void Both_members_are_safe_to_call_from_many_threads_at_once()
    {
        // The type documents itself "Pure, deterministic and thread-safe", and FS-03 will call it
        // once per cell across a sheet. Both members are static, so the shape that would break this
        // is shared state — a cached builder or a static StringBuilder — which
        // Resolution_is_deterministic_and_holds_no_state_between_calls catches only in sequence. A
        // torn shared buffer shows up as a wrong or a duplicated run, so the results are compared
        // rather than merely awaited.
        IReadOnlyList<OutSegment> display = [new OutText("ab"), new OutFill('-'), new OutSkip(')')];
        string[] resolved = new string[64];
        string[] hashed = new string[64];

        Parallel.For(0, resolved.Length, index =>
        {
            resolved[index] = ExpectedStrings.Describe(Resolve(display, 40));
            hashed[index] = ExpectedStrings.Describe(SegmentFillResolver.HashFill(52.5, UniformAdvance));
        });

        // W = "ab" + the skip = 15 pt, so A = 40 leaves 25 and buys five; HashFill divides the whole
        // 52.5 and buys ten.
        resolved.Distinct(StringComparer.Ordinal).ShouldBe(["text(ab-----) skip())"]);
        hashed.Distinct(StringComparer.Ordinal).ShouldBe(["text(##########)"]);
    }

    /// <summary>Every glyph 5 pt — see the class remarks.</summary>
    private static double UniformAdvance(char ch) => Glyph;

    /// <summary>
    /// A stub whose widths differ by character: the group separator and the decimal point at 2 pt,
    /// everything else at 5. Enough to tell a per-character sum from a character count.
    /// </summary>
    private static double VariableAdvance(char ch) => ch is '.' or ',' ? 2 : Glyph;

    private static IReadOnlyList<OutSegment> Resolve(
        IReadOnlyList<OutSegment> segments,
        double availableWidth,
        Func<char, double>? advance = null) =>
        SegmentFillResolver.Resolve(segments, availableWidth, advance ?? UniformAdvance);
}
