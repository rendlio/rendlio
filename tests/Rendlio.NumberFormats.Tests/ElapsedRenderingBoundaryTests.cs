using Rendlio.Model;

namespace Rendlio.NumberFormats.Tests;

/// <summary>
/// FS-02 §10.5 and §10.6 at the seams the three <c>NUM/*</c> fixtures and
/// <see cref="ElapsedRenderingTests"/> leave: the whole §4 vocabulary rule 5's rejection has to make
/// <see cref="DateRenderer"/> total over, the sign in front of a §10.6 field, and a shared <see cref="CompiledFormat"/> driven from every thread.
/// </summary>
/// <remarks>
/// <para>Nothing here is a second copy of an expectation the fixtures already carry — §18 rows 32,
/// 33, 34 and 36 and rules 1–4 are theirs. Each test below is a claim the shipped code makes that no
/// single value can check: a <em>totality</em> over a vocabulary, an <em>identity</em> between two
/// renderers.</para>
/// </remarks>
public sealed class ElapsedRenderingBoundaryTests
{
    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    // ---- what §10.5 rule 5 buys: the renderer is total over what a section can hold ----

    /// <summary>
    /// <see cref="DateRenderer"/> switches over five token kinds and throws on the rest, and the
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

                        // Uncaught, deliberately. §8's scientific and §9's fraction renderings were
                        // the two the FS-02 front had not landed when this sweep was written, and a
                        // composition reaches one of them whenever the section §6 selects carries
                        // no elapsed token — `[h];0E+0` on a negative value is the shape. Both have
                        // landed, and the front's closing work item removed the engine's staged
                        // throw with them, so a NotImplementedException here is no longer a
                        // tolerated outcome to classify: it is an escape, and it fails the sweep.
                        FormatResult result = engine.Format(CellValue.ForNumber(value), compiled);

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
}
