using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §7's render steps where two of them meet: the places one step's output is the next step's
/// input, and the extremes at which the arithmetic has to stay exact.
/// </summary>
/// <remarks>
/// <para><c>NumberSectionRenderingTests</c> takes the steps one at a time and the three
/// <c>NUM/*</c> fixtures carry §18's rows. This file is the seam between them — a rounding carry
/// that lengthens the digit run <em>before</em> step 7 counts it, a literal wedged between two
/// placeholders that step 7's separators have to step over, a scaling exponent at §5's format-code
/// length limit, an integer field that emits nothing at all, and the shared-<see cref="CompiledFormat"/>
/// concurrency FS-02 §5's memo makes routine. None of these is a second reading of the text: each
/// one is what §7's own words produce when two steps compose, so a regression here is a step that
/// stopped reading its neighbour's output.</para>
/// <para>Every expectation is read off §7's text, never off an Excel observation. Where the text has
/// two readings the case names the OPEN row that owns it, as
/// <c>NumberSectionRenderingTests</c> does.</para>
/// </remarks>
public sealed class NumberSectionRenderingBoundaryTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void Step_7_counts_the_digit_run_the_rounding_carry_left_behind()
    {
        // Step 5 runs before step 7, so a carry that adds a seventh integer digit adds a second
        // separator with it. A grouping computed from the unrounded value renders `999,999.99` +
        // carry as `1000,000.00` — one separator short, in the position the pre-carry run had.
        Render("#,##0.00", 999999.999).Segments.ShouldBe([new OutText("1,000,000.00")]);
        Render("#,##0", 999.5).Segments.ShouldBe([new OutText("1,000")]);
        Render("#,##0.0", 99999.99).Segments.ShouldBe([new OutText("100,000.0")]);

        // And with the sign, which step 8 places against the same post-carry run.
        Render("#,##0.00", -999999.999).Segments.ShouldBe([new OutText("-1,000,000.00")]);
    }

    [Fact]
    public void A_literal_between_two_integer_placeholders_does_not_move_the_separators()
    {
        // Step 7 counts positions "from the right over the full digit run", and step 10 puts the
        // literal where its token sits — so the separators fall at three and six digits from the
        // right whichever slot those digits were assigned to. 1,234,5|67 is the two steps composed:
        // a separator inside the surplus run, one at a slot boundary, and the literal between them.
        Render("#,#\"|\"#0", 1234567).Segments.ShouldBe([new OutText("1,234,5|67")]);

        // The same value with the literal one placeholder further right, so the second separator and
        // the literal swap order.
        Render("#,##\"|\"0", 1234567).Segments.ShouldBe([new OutText("1,234,56|7")]);
    }

    [Fact]
    public void An_integer_field_with_no_digit_and_no_forced_pad_emits_nothing()
    {
        // Step 6's "no integer digit is emitted" over a value with no integer part at all, and step
        // 9's `#` drop over a fraction that rounded to nothing: between them the section emits no
        // segment whatsoever. §18 row 12 is the FS's own precedent for an empty rendering, so an
        // empty list is a shape it models rather than a hole — the layout tier has to carry it.
        Render("#", 0).Segments.ShouldBeEmpty();
        Render("#", 0.4).Segments.ShouldBeEmpty();
        Render("#,###", 0.4).Segments.ShouldBeEmpty();

        // With a decimal point in the code the point is all that survives, because step 10 emits it
        // at its token position whether a digit reaches either side of it or not.
        Render("#.##", 0).Segments.ShouldBe([new OutText(".")]);
        Render("#.#", 0.04).Segments.ShouldBe([new OutText(".")]);
    }

    [Fact]
    public void A_pad_only_field_emits_only_pads()
    {
        // `?` is the placeholder that occupies its position without a digit in it (§4), so a value
        // with nothing to put there renders the width and no glyphs. OPEN-1 owns the pad's width;
        // the character is §4's own word for it, a space.
        Render("???", 0).Segments.ShouldBe([new OutText("   ")]);
        Render("?.??", 0).Segments.ShouldBe([new OutText(" .  ")]);
        Render("??,??0", -5).Segments.ShouldBe([new OutText("    -5")]);
    }

    [Fact]
    public void The_sign_goes_after_a_leading_skip_and_a_leading_fill_too()
    {
        // Step 8 places the minus "after any leading literals". A skip and a fill are not literals,
        // but they are emitted at their token positions (step 10) and they sit left of the numeric
        // core just as `"x"` does — and both break the run, so the minus cannot drift into the
        // segment before it.
        Render("_(\"x\"0.0", -5).Segments.ShouldBe([new OutSkip('('), new OutText("x-5.0")]);
        Render("*-\"x\"0.0", -5).Segments.ShouldBe([new OutFill('-'), new OutText("x-5.0")]);

        // A skip between the literal and the digits, so the minus's segment starts with it.
        Render("\"x\"_(0.0", -5).Segments.ShouldBe(
        [
            new OutText("x"),
            new OutSkip('('),
            new OutText("-5.0"),
        ]);
    }

    [Fact]
    public void A_section_with_no_integer_placeholder_scales_and_pads_like_any_other()
    {
        // OPEN-18 names three spellings — `.00`, `.0%` and `.0,`. The fixtures carry the first two;
        // this is the third, where the ÷1000 of step 2 and the digit emission of step 6 both apply
        // to a section that has no integer placeholder for either of them to land on.
        Render(".0,", 12345678).Segments.ShouldBe([new OutText("12345.7")]);

        // Zero through the same shape: no integer digits to preserve, and step 9's forced zeros.
        Render(".00", 0).Segments.ShouldBe([new OutText(".00")]);
    }

    [Fact]
    public void The_scaling_shift_stays_exact_at_the_format_code_length_limit()
    {
        // §5 caps a format code at 255 characters, so the largest scaling a single section can ask
        // for is bounded — and both ends of it must land on a rendered number rather than an
        // overflow, a hang, or a wrong one. 1e300 ÷ 10^756 is far below half of `0`'s last place.
        string commas = "0" + new string(',', NumberFormatLimits.FormatCodeLengthLimit - 3);
        string percents = "0.0" + new string('%', 126);

        commas.Length.ShouldBeLessThanOrEqualTo(NumberFormatLimits.FormatCodeLengthLimit);
        percents.Length.ShouldBeLessThanOrEqualTo(NumberFormatLimits.FormatCodeLengthLimit);

        FormatResult scaled = Render(commas, 1e300);
        scaled.Diagnostics.ShouldBeEmpty();
        scaled.Segments.ShouldBe([new OutText("0")]);

        // ×10^252 on 1e-300 is 1e-48, still below half of `0.0`'s last place — and each `%` prints.
        Render(percents, 1e-300).Segments.ShouldBe([new OutText("0.0" + new string('%', 126))]);
    }

    [Fact]
    public void The_widest_and_narrowest_doubles_render_their_own_digits()
    {
        // The kernel is 15 significant digits and the emission is right-to-left over however many
        // integer digits the value has, so the double range's ends are ordinary inputs: 1e308 is one
        // digit and 308 zeros, and every one of them is emitted at the leftmost placeholder as one
        // surplus run.
        Render("0", 1e308).Segments.ShouldBe([new OutText("1" + new string('0', 308))]);

        // The same run under grouping, so step 7 walks a separator into a 22-digit surplus.
        Render("#,##0", 1e21).Segments.ShouldBe([new OutText("1,000,000,000,000,000,000,000")]);

        // The smallest positive double is not zero, and `0.00` says so by rounding it to zero
        // rather than by refusing it.
        Render("0.00", double.Epsilon).Segments.ShouldBe([new OutText("0.00")]);
    }

    [Fact]
    public void The_group_sizes_repeat_over_a_run_that_is_not_a_whole_number_of_groups()
    {
        // hi-IN's [3,2] with the last entry repeating: the widths consume 3, then 2, then 2 … so a
        // run that ends mid-group takes its separators where the widths already fell, and no
        // separator lands left of every digit.
        CultureSpec india = ExpectedStrings.Culture("hi-IN");

        Render("#,##0", 12345, india).Segments.ShouldBe([new OutText("12,345")]);
        Render("#,##0", 123456, india).Segments.ShouldBe([new OutText("1,23,456")]);
        Render("#,##0", 1234, india).Segments.ShouldBe([new OutText("1,234")]);
        Render("#,##0", 100, india).Segments.ShouldBe([new OutText("100")]);

        // en-US's single repeating width over the same runs, for the contrast.
        Render("#,##0", 12345).Segments.ShouldBe([new OutText("12,345")]);
        Render("#,##0", 123456).Segments.ShouldBe([new OutText("123,456")]);
    }

    [Fact]
    public void Rendering_the_same_value_twice_produces_the_same_segments()
    {
        // FS-00 §3 R4: determinism is a product feature, and §7 is a pure function of the value, the
        // section and the culture. Two renders through one compiled program, and two through
        // separately compiled ones, must agree — a renderer that kept per-call state between them
        // would be the failure this catches.
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile("#,##0.00", CultureSpec.EnUs, date1904: false, Palette);

        FormatResult first = engine.Format(CellValue.ForNumber(1234.567), compiled);
        FormatResult second = engine.Format(CellValue.ForNumber(1234.567), compiled);

        second.Segments.ShouldBe(first.Segments);
        second.Segments.ShouldBe([new OutText("1,234.57")]);

        // A different value through the same program, then the first value again: the program is
        // shared and memoised (§5), so a renderer that wrote into it would show up here.
        engine.Format(CellValue.ForNumber(-98765.4321), compiled).Segments
            .ShouldBe([new OutText("-98,765.43")]);
        engine.Format(CellValue.ForNumber(1234.567), compiled).Segments.ShouldBe(first.Segments);
        Render("#,##0.00", 1234.567).Segments.ShouldBe(first.Segments);
    }

    [Fact]
    public void One_compiled_program_renders_the_same_strings_from_many_threads()
    {
        // §5's memo hands the same CompiledFormat instance to every render thread and FS-02 §1 makes
        // the engine thread-safe, so §7 has to be re-entrant over a shared section. The existing
        // concurrency sweep (CacheDeterminismFixtureTests) gives each thread its own code and every
        // code is a quoted literal, so no test drove the numeric renderer this way before.
        const int Workers = 256;
        var engine = new NumberFormatEngine();
        CompiledFormat compiled = engine.Compile(
            "#,##0.00",
            CultureSpec.EnUs,
            date1904: false,
            Palette);

        string[] sequential = new string[Workers];
        for (int index = 0; index < Workers; index++)
        {
            sequential[index] = Text(engine, compiled, Value(index));
        }

        string[] concurrent = new string[Workers];
        Parallel.For(0, Workers, index => concurrent[index] = Text(engine, compiled, Value(index)));

        concurrent.ShouldBe(sequential);

        // Not merely equal to each other — right. Index 0 is 0.5, which rounds half away from zero.
        sequential[0].ShouldBe("text(0.50)");
        sequential[Workers - 1].ShouldBe("text(255,000.50)");
    }

    private static double Value(int index) => (index * 1000) + 0.5;

    private static string Text(NumberFormatEngine engine, CompiledFormat compiled, double value) =>
        ExpectedStrings.Describe(engine.Format(CellValue.ForNumber(value), compiled).Segments);

    private static FormatResult Render(string code, double value, CultureSpec? culture = null)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(
            CellValue.ForNumber(value),
            engine.Compile(code, culture ?? CultureSpec.EnUs, date1904: false, Palette));
    }
}
