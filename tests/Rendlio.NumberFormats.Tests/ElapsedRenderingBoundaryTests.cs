using System.Globalization;
using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §10.5 and §10.6 at the seams the three <c>NUM/*</c> fixtures and
/// <see cref="ElapsedRenderingTests"/> leave: the whole §4 vocabulary rule 6's rejection has to make
/// <see cref="ElapsedRenderer"/> total over, rule 5's cross-renderer identity as a sweep rather than
/// as one value, the sign in front of a §10.6 field, the exactness rule 7's bound is chosen for, and
/// a shared <see cref="CompiledFormat"/> driven from every thread.
/// </summary>
/// <remarks>
/// <para>Nothing here is a second copy of an expectation the fixtures already carry — §18 rows 32,
/// 33, 34 and 36 and rules 1–4 are theirs. Each test below is a claim the shipped code makes that no
/// single value can check: a <em>totality</em> over a vocabulary, an <em>identity</em> between two
/// renderers, and the <em>bound</em> §10.5 rule 7 states its own arithmetic over.</para>
/// <para>Every expectation is read off §10.5, §10.6 and §10.2, never off an Excel observation; the
/// readings rules 5–7 ship while <b>OPEN-22</b> is owed are named where they are exercised.</para>
/// </remarks>
public sealed class ElapsedRenderingBoundaryTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    // ---- what §10.5 rule 6 buys: the renderer is total over what a section can hold ----

    /// <summary>
    /// <see cref="ElapsedRenderer"/> switches over five token kinds and throws on the rest, and the
    /// claim that the rest are unreachable rests on five separate compiler rejections — <c>@</c>,
    /// <c>General</c>, a digit placeholder, an exponent marker and §10.5 rule 6's calendar field —
    /// spread across <see cref="NumberFormatCompiler"/>. <see cref="ElapsedRenderingTests"/>'
    /// sweep walks the date fields, which is rule 6's half; this one walks the <em>whole</em> §4
    /// vocabulary in four positions, over both date systems and a value on each side of zero, so
    /// the other four rejections are covered by the same argument they justify.
    /// </summary>
    /// <remarks>
    /// A composition escaping with anything other than a rejection or a rendering is the failure
    /// this exists to catch: the default arm of the renderer's switch is an
    /// <see cref="InvalidOperationException"/>, which at FS-03's call site would be a crashed
    /// conversion rather than a reported one.
    /// </remarks>
    [Fact]
    public void No_composition_of_the_S4_vocabulary_reaches_the_elapsed_renderers_default_arm()
    {
        var engine = new NumberFormatEngine();
        int throughTheElapsedRenderer = 0;
        int throughSomethingElse = 0;

        foreach (string construct in Vocabulary)
        {
            foreach (string code in Compositions(construct))
            {
                foreach (double value in new[] { 1.5, -1.5, 0d, 3_000_000d })
                {
                    foreach (bool date1904 in new[] { false, true })
                    {
                        CompiledFormat compiled =
                            engine.Compile(code, CultureSpec.EnUs, date1904, Palette);
                        FormatResult result;
                        try
                        {
                            result = engine.Format(CellValue.ForNumber(value), compiled);
                        }
                        catch (NotImplementedException staged)
                        {
                            // §8's scientific and §9's fraction renderings are the two the FS-02
                            // front has not landed. A composition here reaches one only when the
                            // section §6 selects carries no elapsed token at all — `[h];0E+0` on a
                            // negative value is the shape. Any other escape is the defect.
                            Staged(staged.Message).ShouldBeTrue(code);
                            continue;
                        }

                        result.Segments.ShouldNotBeNull(code);
                        if (compiled.Sections[0].Kind == SectionKind.Elapsed)
                        {
                            throughTheElapsedRenderer++;
                        }
                        else
                        {
                            throughSomethingElse++;
                        }
                    }
                }
            }
        }

        // A sweep whose codes all compiled to General would pass while covering nothing, and one
        // where none did would say the rejections never fire.
        throughTheElapsedRenderer.ShouldBeGreaterThan(0);
        throughSomethingElse.ShouldBeGreaterThan(0);
    }

    // ---- §10.5 rule 5: one arithmetic behind two renderers ----

    /// <summary>
    /// Rule 5's substance: a plain <c>hh</c>, <c>mm</c> and <c>ss</c> beside an elapsed token are
    /// §10.2 step 4's own fields, "because 24·floor(t), 1440·floor(t) and 86400·floor(t) are
    /// multiples of 24, 60 and 60". That is an identity between two renderers reached through two
    /// different decompositions — <see cref="DateSerial.Decompose"/> splits a serial off first,
    /// <see cref="DateSerial.DecomposeElapsed"/> never does — so one value agreeing proves very
    /// little and a sweep proves the construction.
    /// </summary>
    /// <remarks>
    /// Non-negative and inside FS-01 §4.4's calendar bound throughout, because that is the only
    /// range where both renderers produce a rendering to compare: §10.1 rule 1 hashes a negative
    /// serial and rule 6 hashes one past the bound, where §10.5 rules 1–3 keep counting (rule 7).
    /// </remarks>
    [Fact]
    public void Rule_5s_reduced_fields_are_the_date_renderers_own_across_the_sweep()
    {
        int crossedADay = 0;
        int carriedAMinute = 0;

        foreach (double value in Sweep)
        {
            string where = value.ToString("R", CultureInfo.InvariantCulture);
            string[] elapsed = Fields("[h]:mm:ss", value, where);
            string[] plain = Fields("hh:mm:ss", value, where);

            long hours = long.Parse(elapsed[0], CultureInfo.InvariantCulture);
            long minutes = long.Parse(elapsed[1], CultureInfo.InvariantCulture);
            long seconds = long.Parse(elapsed[2], CultureInfo.InvariantCulture);

            // Rule 2, the two fields it names: after `[h]`, `mm` and `ss` are the same digits the
            // date renderer prints for the same value — and the absorbing count modulo the day is
            // that renderer's hour.
            Pad2(hours % 24).ShouldBe(plain[0], where);
            elapsed[1].ShouldBe(plain[1], where);
            elapsed[2].ShouldBe(plain[2], where);

            // Rule 5's own sentence, which rule 2's spellings cannot reach: a plain `hh`, `mm` and
            // `ss` INSIDE an elapsed section are §10.2 step 4's fields. Same three digits again,
            // now produced by the elapsed renderer's plain-token arms rather than by its bracket
            // ones — the two arms are what rule 5 says agree.
            string[] mixed = Fields("[s]:hh:mm:ss", value, where);
            long.Parse(mixed[0], CultureInfo.InvariantCulture)
                .ShouldBe((hours * 3600) + (minutes * 60) + seconds, where);
            mixed[1..].ShouldBe(plain, where);

            // Rule 1 at its other two units over the same displayed unit — `[s]` and `[m]:ss` round
            // at the second exactly as `[h]:mm:ss` does (§10.2 step 1), so the three counts are one
            // number read at three scales and not three roundings that nearly agree.
            long.Parse(Text("[s]", value, date1904: false), CultureInfo.InvariantCulture)
                .ShouldBe((hours * 3600) + (minutes * 60) + seconds, where);
            long.Parse(Fields("[m]:ss", value, where)[0], CultureInfo.InvariantCulture)
                .ShouldBe((hours * 60) + minutes, where);

            crossedADay += hours >= 24 ? 1 : 0;
            carriedAMinute += minutes > 0 ? 1 : 0;
        }

        // The identity is trivially true for a value under an hour, so the sweep has to contain the
        // values that make it say something.
        crossedADay.ShouldBeGreaterThan(0);
        carriedAMinute.ShouldBeGreaterThan(0);
    }

    // ---- §10.5 rule 4 in front of a §10.6 field ----

    /// <summary>
    /// Rule 4 emits its <c>-</c> ahead of the whole rendering, and §10.6's field is part of that
    /// rendering: the fraction belongs to <c>|t|</c> like every other field, so a negative duration
    /// prints one minus and a positive-looking magnitude behind it. The fixture's 1904 minus is on
    /// <c>[h]:mm</c>, which has no subsecond field to get this wrong.
    /// </summary>
    /// <param name="code">A code carrying both an elapsed token and a §10.6 field.</param>
    /// <param name="value">A negative value.</param>
    /// <param name="expected">What rules 1–4 and §10.6 render under 1904.</param>
    [Theory]
    [InlineData("[ss].0", -0.00003125, "-02.7")]
    [InlineData("[h]:mm:ss.0", -0.00003125, "-0:00:02.7")]
    [InlineData("[ss].00", -0.75001, "-64800.86")]
    [InlineData("[hh]:mm:ss.000", -1.5, "-36:00:00.000")]
    public void The_1904_minus_precedes_a_subsecond_field_too(
        string code,
        double value,
        string expected)
    {
        Text(code, value, date1904: true).ShouldBe(expected, code);

        // Rule 4's other half does not vary with what the section displays: under 1900 the same
        // value is §10.1 rule 1's hash fill and W2106, subsecond field or not.
        FormatResult under1900 = Render(code, value, date1904: false);

        under1900.Segments.ShouldBe([new OutFill('#')], code);
        under1900.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.NegativeDateUnder1900, code);
    }

    // ---- §10.5 rule 7: the bound, at the unit it is chosen for ----

    /// <summary>
    /// Rule 7 puts the bound at <c>|v| &lt; 10⁷</c> and gives one reason for it: at the finest unit
    /// (10⁻³ s) §10.2 step 2 counts <c>|v| × 86 400 000</c> milliseconds, and 10⁷ is the largest
    /// power of ten that keeps that product inside an exact fifteen-digit decimal.
    /// <see cref="ElapsedRenderingTests.Rule_7_bounds_an_elapsed_section_by_magnitude_not_by_the_calendar"/>
    /// holds the edge under <c>[h]</c>, the <em>coarsest</em> unit — where 10⁷ is nowhere near what
    /// the arithmetic could count. This is the same edge at the unit the bound is actually about,
    /// so the reason is checked and not only the number.
    /// </summary>
    /// <param name="value">A value just inside the bound.</param>
    /// <param name="expected">The count, exact to the millisecond.</param>
    [Theory]
    [InlineData(9_999_999, "239999976:00:00.000")]
    [InlineData(9_999_999.5, "239999988:00:00.000")]
    // The millisecond itself, at the top of the range: 0.00001 days is 864 ms, and losing it here
    // is exactly the inexactness the bound is placed to prevent.
    [InlineData(9_999_999.00001, "239999976:00:00.864")]
    public void The_finest_unit_is_still_exact_at_the_top_of_rule_7s_range(
        double value,
        string expected) =>
        Text("[h]:mm:ss.000", value, date1904: false).ShouldBe(expected);

    /// <summary>
    /// And the bound is the same one at that unit — "the step does not vary it by section", so the
    /// first value past 10⁷ is §10.1 rule 6's hash fill and W2111 under <c>[h]:mm:ss.000</c> exactly
    /// as it is under <c>[h]</c>. A unit-dependent ceiling would make this value render here and
    /// hash there, which rule 7 says it does not.
    /// </summary>
    /// <param name="code">An elapsed code, at its coarsest and finest displayed unit.</param>
    [Theory]
    [InlineData("[h]")]
    [InlineData("[h]:mm:ss.000")]
    public void Rule_7s_bound_does_not_move_with_the_displayed_unit(string code)
    {
        FormatResult past = Render(code, 10_000_000, date1904: false);

        past.Segments.ShouldBe([new OutFill('#')], code);
        past.Diagnostics.ShouldHaveSingleItem().Code
            .ShouldBe(NumberFormatWarnings.DateSerialOutOfRange, code);
    }

    // ---- §10.6's separator, and the host the engine must not read ----

    /// <summary>
    /// §10.6's separator is the <see cref="CultureSpec"/>'s, and the pair below is what says so:
    /// under one hostile ambient culture an en-US section still emits a dot and a comma-separator
    /// section still emits a comma. <c>NumberFormatCultureInvarianceTests</c> sweeps the fixture
    /// cases for the first half; the second — a spec that <em>agrees</em> with the hostile host —
    /// is what rules out a renderer that happens to be reading the thread.
    /// </summary>
    [Fact]
    public void The_subsecond_separator_is_the_specs_under_a_hostile_ambient_culture() =>
        HostileCultures.InCommaDecimalCulture(() =>
        {
            Text("[ss].00", 0.75001, date1904: false).ShouldBe("64800.86");
            TextIn(Comma(), "[ss].00", 0.75001).ShouldBe("64800,86");
            return 0;
        });

    // ---- FS-02 §1: one program, every thread ----

    /// <summary>
    /// §5's memo hands one <see cref="CompiledFormat"/> to every render thread and FS-02 §1 makes
    /// the engine thread-safe, so §10.5 has to be re-entrant over a shared section — including over
    /// rule 4, whose branch differs per value. The existing concurrency sweeps drive quoted literals
    /// and §7's numeric renderer; neither reaches this one.
    /// </summary>
    [Fact]
    public void One_compiled_elapsed_program_renders_identically_from_every_thread()
    {
        const int Workers = 256;
        var engine = new NumberFormatEngine();

        // 1904, so both halves of rule 4 render rather than half of them hashing: the alternating
        // sign then exercises the signed and unsigned paths against one another in parallel.
        CompiledFormat compiled = engine.Compile(
            "[h]:mm:ss.00",
            CultureSpec.EnUs,
            date1904: true,
            Palette);

        string[] sequential = new string[Workers];
        for (int index = 0; index < Workers; index++)
        {
            sequential[index] = Describe(engine, compiled, Value(index));
        }

        string[] concurrent = new string[Workers];
        Parallel.For(0, Workers, index => concurrent[index] = Describe(engine, compiled, Value(index)));

        concurrent.ShouldBe(sequential);

        // Not merely equal to each other — right. Index 0 is +0.001 days (86.40 s) and index 1 is
        // −0.251 days, so the pair pins rule 4's sign and §10.6's already-rounded hundredths.
        sequential[0].ShouldBe("text(0:01:26.40)");
        sequential[1].ShouldBe("text(-6:01:26.40)");
    }

    /// <summary>
    /// The concurrency sweep's values: quarter-days apart so the arithmetic stays exact, offset by a
    /// millisecond-scale amount so the subsecond field is never zero, and alternating in sign.
    /// </summary>
    /// <param name="index">The worker index.</param>
    /// <returns>The value, in days.</returns>
    private static double Value(int index) =>
        ((index * 0.25) + 0.001) * (index % 2 == 0 ? 1 : -1);

    /// <summary>Whether a staged-renderer message names one of the two kinds FS-02 has not landed.</summary>
    /// <param name="message">The exception message.</param>
    /// <returns>Whether it names §8 or §9.</returns>
    private static bool Staged(string message) =>
        message.Contains("§8", StringComparison.Ordinal)
        || message.Contains("§9", StringComparison.Ordinal);

    /// <summary>The four positions the vocabulary sweep puts a construct in around an elapsed token.</summary>
    /// <param name="construct">One entry of <see cref="Vocabulary"/>.</param>
    /// <returns>The codes.</returns>
    private static IEnumerable<string> Compositions(string construct) =>
    [
        "[h]" + construct,
        construct + "[h]",
        "[h]:" + construct,
        "[m]" + construct + "[s]",
    ];

    private static string Pad2(long value) =>
        value.ToString(CultureInfo.InvariantCulture).PadLeft(2, '0');

    /// <summary>A rendering split on its colons, for a code whose fields are colon-separated.</summary>
    /// <param name="code">The format code.</param>
    /// <param name="value">The cached value.</param>
    /// <param name="where">The failure message.</param>
    /// <returns>The fields.</returns>
    private static string[] Fields(string code, double value, string where)
    {
        string[] parts = Text(code, value, date1904: false).Split(':');

        // A hash fill has no colons, so this is where a value that left one renderer's domain but
        // not the other's fails, naming itself.
        parts.Length.ShouldBe(
            code.Count(static character => character == ':') + 1,
            customMessage: $"'{code}' on {where} rendered no fields to compare.");
        return parts;
    }

    private static string Describe(NumberFormatEngine engine, CompiledFormat compiled, double value) =>
        ExpectedStrings.Describe(engine.Format(CellValue.ForNumber(value), compiled).Segments);

    /// <summary>The one glyph run these codes render, for a code that renders exactly one.</summary>
    /// <param name="code">The format code.</param>
    /// <param name="value">The cached value.</param>
    /// <param name="date1904">The date system.</param>
    /// <returns>The text.</returns>
    private static string Text(string code, double value, bool date1904) =>
        Run(Render(code, value, date1904), code);

    private static string TextIn(CultureSpec culture, string code, double value)
    {
        var engine = new NumberFormatEngine();
        return Run(
            engine.Format(
                CellValue.ForNumber(value),
                engine.Compile(code, culture, date1904: false, Palette)),
            code);
    }

    private static string Run(FormatResult result, string code) =>
        result.Segments.ShouldHaveSingleItem(code).ShouldBeOfType<OutText>(code).Text;

    private static FormatResult Render(string code, double value, bool date1904)
    {
        var engine = new NumberFormatEngine();
        return engine.Format(
            CellValue.ForNumber(value),
            engine.Compile(code, CultureSpec.EnUs, date1904, Palette));
    }

    /// <summary>
    /// en-US with a comma decimal separator, so §10.6's separator can be seen coming from the spec.
    /// The tag is still <c>en-US</c>, which is why every render through it takes a fresh engine —
    /// §5 keys the memo on the tag.
    /// </summary>
    /// <returns>The spec.</returns>
    private static CultureSpec Comma() => CultureSpec.EnUs with { DecimalSep = "," };

    /// <summary>
    /// §4's whole vocabulary outside the date fields <see cref="ElapsedRenderingTests"/> already
    /// sweeps: §7's placeholders and numeric punctuation, §8's marker, §9's slash forms, §11's
    /// <c>General</c>, §12's <c>@</c>, the literal/escape/fill/skip family, §14 and §15's bracket
    /// modifiers and two §4 does not recognise, §3's separator, and the date fields a rule-6
    /// rejection has to let through.
    /// </summary>
    private static IReadOnlyList<string> Vocabulary =>
    [
        "0", "#", "?", "0.0", ".0", "#,##0", "0,", "%", "00000000",
        "E+0", "0E+00", "?/?", "# ??/??", "?/16", "0/0",
        "General", "@",
        "\"lit\"", "\\-", "-", "+", "$", "(", ")", ":", " ", "*x", "_)", "/", ".", ",", "e", "5",
        "[Red]", "[Color3]", "[$-407]", "[$€-407]", "[ENG]", "[123]", "[Color99]", "[hhh]", "[]",
        "[>=1]", ";",
        "hh", "mm", "ss", "ss.0", "AM/PM", "a/p", "yyyy", "d", "mmm", "ddd",
    ];

    /// <summary>
    /// The values <see cref="Rule_5s_reduced_fields_are_the_date_renderers_own_across_the_sweep"/>
    /// compares the two renderers over: exact quarter days, values that round across a minute and
    /// across midnight, both fictitious 1900 dates' neighbourhood, and the last serial FS-01 §4.4
    /// maps.
    /// </summary>
    private static IReadOnlyList<double> Sweep =>
    [
        0,
        0.5,
        0.75,
        1.5,
        1.3628125,
        1.99999537037037,
        2.7182818,
        3.14159265,
        59.9999,
        60.5,
        61.0000116,
        365.4375,
        1000.123456,
        44927.75,
        44927.999994,
        123456.789,
        2_958_465.5,
    ];
}
