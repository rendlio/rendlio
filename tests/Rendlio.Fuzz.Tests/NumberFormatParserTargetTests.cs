using System.Globalization;
using System.Reflection;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using IndexedPalette = Rendlio.Model.IndexedPalette;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// The <c>NumberFormatParser</c> target — FS-12 §14.1's <c>fuzz-numfmt</c> row. Everything here is
/// what the shared suites cannot say about it, because it is the one target whose input is a string
/// rather than bytes and whose engine refuses by returning a diagnostic rather than by throwing.
/// </summary>
/// <remarks>
/// <para><see cref="FuzzTargetReplayTests"/> proves each hostile seed reaches its guard by matching
/// the W-code in the refusal line <c>Replay</c> prints. That works for the seven byte targets and
/// cannot work here: FS-02 §5 makes <c>Compile</c> total, so every seed replays as "completed" and
/// the W2109 seed would be indistinguishable from the clean one. The equivalent assertion has to
/// read <see cref="CompiledFormat.Diagnostics"/>, which is what this suite does.</para>
/// <para>The decoder gets its own tests for the same reason: it is the only target whose byte →
/// input step is code we wrote, and its whole contract — totality over ill-formed UTF-16 — is
/// invisible to a suite that only replays committed seeds.</para>
/// </remarks>
public class NumberFormatParserTargetTests
{
    /// <summary>The FS-12 §14.1 harness name, and the seed directory.</summary>
    private const string TargetName = "NumberFormatParser";

    /// <summary>
    /// How many mutated inputs the bounded smoke run puts through the target per seed. Chosen to
    /// finish in about a second on a developer machine while still being a multiple of the fixed
    /// sweep <see cref="FuzzTargetReplayTests"/> already runs over every corpus.
    /// </summary>
    private const int SmokeIterationsPerSeed = 200;

    /// <summary>
    /// The xorshift state the smoke run starts from. A constant, because a fuzz smoke test that
    /// found something on one CI run and not the next would be untriageable — determinism is a
    /// product feature (FS-00 §3 R4) and it applies to the tests that guard it.
    /// </summary>
    private const ulong SmokeSeed = 0x9E3779B97F4A7C15;

    /// <summary>One hostile seed, the FS-02 code it was chosen to reach, and why it might stop.</summary>
    /// <param name="Seed">File name under <c>spec/fuzz-seeds/NumberFormatParser/</c>.</param>
    /// <param name="Code">The W-code the seed has to arrive at.</param>
    /// <param name="DependsOn">
    /// Appended to the failure when the seed's reach turns on data the seed does not carry, or null
    /// when the code it reaches is a property of the format code alone. Worth the field because the
    /// message is what the next reader gets: this corpus already lost its W2104 seed to a snapshot
    /// growing under it, and <em>"no longer reaches W2104. It produced []"</em> named no cause.
    /// </param>
    private sealed record HostileSeed(string Seed, string Code, string? DependsOn = null);

    /// <summary>Each hostile seed and the FS-02 code it was chosen to reach.</summary>
    /// <remarks>
    /// Measured against the compiler, not asserted from the FS text: the point of a seed is that it
    /// actually arrives somewhere, and the pairing is what stops a refactor from quietly leaving the
    /// corpus reaching nothing but W2101.
    /// </remarks>
    private static readonly HostileSeed[] Hostile =
    [
        new("bracket-not-letters.fmt", NumberFormatWarnings.InvalidFormatCode),
        new("cjk-era.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("color-out-of-range.fmt", NumberFormatWarnings.InvalidFormatCode),
        new("condition-on-section-3.fmt", NumberFormatWarnings.InvalidFormatCode),
        new("five-sections.fmt", NumberFormatWarnings.InvalidFormatCode),
        new("lang-modifier.fmt", NumberFormatWarnings.UnsupportedModifier),

        // §15's three reporting rules, one seed per code and one per composition. The two high-bit
        // seeds are a pair: rule 1 strips both, and what separates them is whether rule 4 then
        // resolves the low 16 bits (0409, en-US) or rule 3 misses them (0463) — so between them they
        // name W2103 and the W2104 that can follow it.
        new(
            "locale-high-bits.fmt",
            NumberFormatWarnings.BuiltInApproximated,
            "Its LCID 0x04010409 is above FS-02 §15 rule 1's 0xFFFF, which is the only path to W2103 "
                + "inside Compile — §16's half of the code fires upstream, at id → code resolution. "
                + "So either rule 1 stopped stripping, or '[$-…]' stopped scanning as a locale "
                + "modifier at all."),
        new("locale-high-bits-unknown.fmt", NumberFormatWarnings.UnknownLocaleId),
        new(
            "locale-outside-snapshot.fmt",
            NumberFormatWarnings.UnknownLocaleId,
            "Its LCID 0x0463 (ps-AF) is outside FS-02 §15.4's 26, so rule 3 is the only path it has "
                + "— and it can expire the way currency-locale.fmt did, by a §15.4 snapshot row "
                + "claiming that LCID (src/Rendlio.NumberFormats/CultureData.g.cs)."),
        new("lone-surrogate.fmt", NumberFormatWarnings.InvalidFormatCode),
        new("over-255-units.fmt", NumberFormatWarnings.FormatCodeTooLong),
        new("subsecond-overlong.fmt", NumberFormatWarnings.SubSecondClamped),
        new(
            "system-long-date.fmt",
            NumberFormatWarnings.SystemFormatExpanded,
            "Its LCID 0xF800 is FS-02 §15 rule 2's system long date, and rule 2 is the only path to "
                + "W2110. A §15.4 snapshot row claiming 0xF800 would shadow the rule and take this "
                + "seed with it, which is what CultureSnapshotRenderingTests' 16-bit sweep guards."),
        new("system-long-date-high-bits.fmt", NumberFormatWarnings.SystemFormatExpanded),
        new("system-long-date-with-pattern.fmt", NumberFormatWarnings.SystemFormatExpanded),
        new("system-time.fmt", NumberFormatWarnings.SystemFormatExpanded),
        new("text-at-after-digit.fmt", NumberFormatWarnings.InvalidFormatCode),
        new("thai-calendar-bare.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("thai-calendar-date.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("two-fill-tokens.fmt", NumberFormatWarnings.ExtraFillIgnored),
        new("two-fills-with-skips.fmt", NumberFormatWarnings.ExtraFillIgnored),
        new(
            "unknown-locale.fmt",
            NumberFormatWarnings.UnknownLocaleId,
            "Its LCID 0x0FFF is unassigned, so FS-02 §15 rule 3 is the only path it has: either a "
                + "§15.4 snapshot row now claims that LCID "
                + "(src/Rendlio.NumberFormats/CultureData.g.cs, written from the real .NET culture "
                + "list in tools/gen-cultures), or '[$-…]' stopped scanning as a locale modifier at "
                + "all. The seed this one replaced, currency-locale.fmt, expired the first way."),
        new("unterminated-quote.fmt", NumberFormatWarnings.InvalidFormatCode),

        // spec/fixtures/NUM/cjk-era-detect's sixteen own codes. All of them arrive at the same
        // W2102, which is the point: §4's modifier rows are one warning over three feature ids
        // and eleven spellings, and a corpus reaching that code from one spelling would have AFL
        // mutating from one starting point for all of them.
        new("bracket-typo-letters.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("dbnum-repeated-with-thai.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("dbnum1-number.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("dbnum2-grouping.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("dbnum3-forced-fraction.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("dbnum4-date.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-and-thai-calendar.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-bare.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-ee-literal.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-g-e-date.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-gg-e-date.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-ggg-e-date.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-ggg-ee-date.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-overlong-run.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("era-with-colour.fmt", NumberFormatWarnings.UnsupportedModifier),
        new("thai-calendar-b1-iso.fmt", NumberFormatWarnings.UnsupportedModifier),
    ];

    /// <summary>The seeds that compile with no diagnostic at all.</summary>
    private static readonly string[] Clean =
    [
        "literal-c0.fmt",
        "literal-c5000.fmt",
        "literal-c10000.fmt",
        "four-section-numeric.fmt",
        "date-elapsed-fraction.fmt",

        // FS-02 §11's algorithm, reached the way §16 reaches it — numFmtId 0's code, and the only
        // seed whose section is General because the code says so rather than because §5 step 6
        // substituted one. Every rejected seed above compiles to the same shape, so without this
        // one nothing separates "General was asked for" from "General was fallen back to".
        "general.fmt",

        // The one seed that changed sides. Its LCID 0x0407 was outside FS-02 §15.4's snapshot until
        // that snapshot landed, and a resolving locale modifier is the only path here nothing else
        // reaches: `unknown-locale.fmt` takes rule 3's miss and carries an empty currency literal,
        // this one takes rule 4's hit and carries a non-empty one.
        "currency-locale.fmt",

        // FS-02 §15's fixture, its clean half. What these add over the reporting seeds above is the
        // §15 syntax AFL can mutate *from*: a multi-character currency literal, a bare `$` that is
        // not a modifier at all, and both ends of §15.4's 26-culture set. `locale-long-date-de.fmt`
        // is the only seed in this corpus whose date section renders through a culture other than
        // the engine's, which is the §10-through-§15 path no other seed touches.
        "locale-long-date-de.fmt",
        "locale-engine-default.fmt",
        "currency-literal-multichar.fmt",
        "dollar-sign-literal.fmt",
        "locale-last-snapshot-row.fmt",

        // FS-02 §7's three rendering fixtures, quoted code for code. Every one of them compiles to
        // a single Number section with no diagnostic — measured against the compiler, not assumed
        // from the fixtures, because a fixture asserts a rendered string and this table asserts what
        // Compile says on the way there. They are what makes the §4 numeric token grammar reachable
        // from more than the two multi-section codes above: the scale comma, the percent scale, and
        // the `0`/`#`/`?` pads each now have a seed AFL can mutate from.
        "grouping-only.fmt",
        "scale-thousands.fmt",
        "grouping-and-scale-millions.fmt",
        "scale-millions-after-fraction.fmt",
        "grouping-with-forced-pad.fmt",
        "percent-trailing.fmt",
        "percent-after-fraction.fmt",
        "percent-twice.fmt",
        "percent-quoted.fmt",
        "percent-leading.fmt",
        "one-forced-digit.fmt",
        "forced-digit-and-fraction.fmt",
        "grouping-two-fraction-digits.fmt",
        "optional-digits-only.fmt",
        "no-integer-placeholder.fmt",
        "space-pads-both-sides.fmt",
        "space-pads-left-of-digit.fmt",
        "forced-pads-both-sides.fmt",
        "eight-forced-digits.fmt",
        "literal-before-digits.fmt",
        "literal-between-digits.fmt",

        // FS-02 §10's fixture, the same way: twenty-one clean Date sections, which are the corpus's
        // whole reach into §4's date tokens. Worth their bytes beyond the token table, because a date
        // code is the one place §4's characters change meaning by neighbour — `mm` is a month in
        // `yyyy-mm-dd` and a minute in `h:mm`, a `/` and a `.` are literals here and operators three
        // seeds up, and a `0` next to any of them is a rejection (OPEN-15). A byte flip inside one of
        // these lands on all of that at once.
        "date-iso.fmt",
        "date-time-12-hour.fmt",
        "month-initial.fmt",
        "date-us.fmt",
        "time-seconds.fmt",
        "time-hour-minute.fmt",
        "minute-second.fmt",
        "date-time-24-hour.fmt",
        "hour-only.fmt",
        "overlong-runs.fmt",
        "overlong-name-runs.fmt",
        "weekday-abbr.fmt",
        "weekday-full.fmt",
        "weekday-and-date-abbr.fmt",
        "weekday-and-date-full.fmt",
        "long-date-us.fmt",
        "time-hour-minute-padded.fmt",
        "time-12-hour.fmt",
        "designator-upper-short.fmt",
        "designator-lower-short.fmt",
        "designator-lower-long.fmt",

        // FS-02 §6's two section-selection fixtures and §14's colour fixture, quoted code for code.
        // Every one compiles clean, which is the whole of what this table can say about them: §6
        // selects a section from a *value*, so which branch a code takes — and the one W-code §6
        // owns, W2105 on FormatResult — is invisible to Compile and is asserted by the fixtures
        // themselves. What the corpus gains is the compiled shape behind three token classes no
        // clean seed reached before: a condition (`condition-on-section-3.fmt` carries one and §4
        // rejects it), a `[ColorN]` index resolved against the palette Compile is handed
        // (`color-out-of-range.fmt` carries one and §14 rejects its operand), and the empty section.
        "negative-parens-red.fmt",
        "grouping-one-fraction-digit.fmt",
        "three-sections-zero-literal.fmt",
        "empty-sections-hide-value.fmt",
        "negative-section-no-minus.fmt",
        "negative-section-literal-minus.fmt",
        "three-literal-sections.fmt",
        "red-number-and-text-section.fmt",
        "text-section-after-zero-section.fmt",
        "unconditional-second-section.fmt",
        "two-conditions-literal-sections.fmt",
        "condition-on-first-section-only.fmt",
        "conditions-on-both-sections.fmt",
        "unconditional-third-section.fmt",
        "coloured-conditions-no-match.fmt",
        "condition-equals-zero.fmt",
        "condition-not-equal-zero.fmt",
        "condition-with-scale-comma.fmt",
        "condition-with-percent-scale.fmt",
        "condition-on-second-section-only.fmt",
        "blue-with-trailing-literal.fmt",
        "colorn-off-by-one.fmt",
        "colorn-lowercase.fmt",
        "named-colour-mixed-case.fmt",
        "colorn-lower-bound.fmt",
        "colorn-upper-bound.fmt",

        // FS-02 §12's and §13's fixtures, quoted code for code like §7's above. Every one compiles
        // clean, and together they are this corpus's only Text sections — `four-section-numeric.fmt`
        // carries an `@` in a section nothing selects, so until these landed no seed reached the
        // §12 renderer at all. The three coloured ones are also the only seeds where §14's
        // `[Red]`/`[Blue]` sits on a section that is not a Number one.
        "text-at-in-fourth-section.fmt",
        "text-at-after-literal.fmt",
        "text-at-twice.fmt",
        "fourth-section-literal-only.fmt",
        "text-at-inside-colored-literals.fmt",
        "text-at-then-fill.fmt",
        "skip-width-then-text-at.fmt",
        "text-at-alone.fmt",
        "two-fraction-digits.fmt",
        "text-at-after-colored-literal.fmt",
        "text-at-with-color.fmt",
        "colored-literal-only.fmt",

        // FS-02 §10.5 and §10.6's fixtures: seven clean Elapsed sections and four Date ones. They
        // are the corpus's reach into §4's bracketed elapsed tokens and its legal subsecond runs —
        // `date-elapsed-fraction.fmt` above has the only other elapsed section and it is
        // hand-authored, `subsecond-overlong.fmt` the only other subsecond run and it is the clamped
        // one. Clean, because §10.5's own rejection (rule 6's calendar field) needs a token none of
        // these carries: what a byte flip inside them reaches is ScanBracket's five branches and the
        // `.0` run's two, not a diagnostic.
        "elapsed-hour-minute.fmt",
        "elapsed-minute-second.fmt",
        "elapsed-hour-minute-second.fmt",
        "elapsed-hour-literals.fmt",
        "elapsed-hour-padded.fmt",
        "elapsed-minute-only.fmt",
        "elapsed-second-only.fmt",
        "subsecond-two-digits.fmt",
        "subsecond-one-digit.fmt",
        "elapsed-subsecond.fmt",
        "date-time-padded.fmt",

        // FS-02 §8's and §9's rendering fixtures, quoted code for code the same way. Every one
        // compiles to a single Scientific or Fraction section with no diagnostic — which is the
        // claim worth pinning here, because §5 step 6 substitutes General for a code it rejects and
        // a General section renders every value these codes were written for. They are also what
        // makes the exponent marker and the fraction slash reachable from a single-section seed:
        // `date-elapsed-fraction.fmt` carried both, but only beside an Elapsed section.
        "scientific-normalised.fmt",
        "scientific-engineering-snap.fmt",
        "scientific-single-exponent-digit.fmt",
        "scientific-minus-marker.fmt",
        "scientific-three-exponent-digits.fmt",
        "fraction-one-digit.fmt",
        "fraction-two-digits.fmt",
        "fraction-fixed-sixteenths.fmt",
        "fraction-forced-placeholders.fmt",
        "fraction-improper.fmt",
        "fraction-fixed-halves-forced.fmt",
        "fraction-fixed-halves.fmt",

        // FS-02 §17's fixture. Three of its four codes compile clean; the fourth carries a second
        // `*` and is in Hostile above, beside the bare `*x0*y` whose W2108 it reaches by a different
        // route. What these bring the corpus is a fill and a skip inside a section that *renders* —
        // every earlier clean seed carrying either put it in a text section — and, in the last one,
        // the only fill or skip here inside a Date section, whose token walk is DateRenderer's
        // rather than §7's.
        "skip-then-paren-negative.fmt",
        "accounting-currency-fill.fmt",
        "date-with-fill-and-skips.fmt",

        // FS-02 §16's fixture — the sixteen codes only it carries, all clean. That they compile
        // without a diagnostic is not a choice this table made: all sixteen are codes §16 itself
        // publishes (ids 5, 6, 7, 8, 10, 15, 16, 17, 19, 21, 22, 37, 38, 39, 40 and 47 — none of
        // them hand-authored), and FS-02 publishing a code Rendlio then rejects would be a defect
        // in one of the two. `BuiltInFormatCodesTests.Every_pinned_code_compiles_without_a_diagnostic`
        // asserts that for the whole table; these rows are the same claim reached through the seed
        // bytes, which is what makes the corpus half of it falsifiable.
        //
        // The eight accounting ones are the corpus's first two-section codes whose second section
        // is a live branch — `four-section-numeric.fmt` is hand-authored and four sections deep —
        // so §3's 2-section rule, §4's `_)` skip and §14's modifier finally sit in a code with one
        // section boundary for a byte flip to move. Four pairs differ by the `[Red]` alone and two
        // by a single literal space, which gives AFL adjacent seeds to walk between.
        // The four `accounting-full-*` seeds are ids 41–44, pinned when RE-777 read them out of the
        // oracle: the corpus's only four-section fixture codes, and its only ones putting a `_(`
        // skip, a `*` fill, a quoted literal and an `@` section in one code.
        // `minute-second-subsecond-unseparated.fmt` is the one code here with no separator between
        // two date fields, so `mmss` is four letters the tokenizer has to split unaided; it is
        // seeded beside `minute-second-subsecond.fmt`, which is what §16 pins for id 47 now.
        "accounting-currency.fmt",
        "accounting-currency-red.fmt",
        "accounting-currency-cents.fmt",
        "accounting-currency-cents-red.fmt",
        "percent-two-fraction-digits.fmt",
        "date-day-month-year-abbrev.fmt",
        "date-day-month-abbrev.fmt",
        "date-month-year-abbrev.fmt",
        "time-12-hour-seconds.fmt",
        "time-hour-minute-second.fmt",
        "date-us-short-year-time.fmt",
        "accounting-plain.fmt",
        "accounting-plain-red.fmt",
        "accounting-plain-cents.fmt",
        "accounting-plain-cents-red.fmt",
        "accounting-full-plain.fmt",
        "accounting-full-currency.fmt",
        "accounting-full-plain-cents.fmt",
        "accounting-full-currency-cents.fmt",
        "minute-second-subsecond.fmt",
        "minute-second-subsecond-unseparated.fmt",
    ];

    /// <summary><see cref="Hostile"/> as xUnit sees it.</summary>
    public static TheoryData<string, string> HostileSeeds
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (HostileSeed row in Hostile)
            {
                data.Add(row.Seed, row.Code);
            }

            return data;
        }
    }

    /// <summary><see cref="Clean"/> as xUnit sees it.</summary>
    public static TheoryData<string> CleanSeeds
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (string seed in Clean)
            {
                data.Add(seed);
            }

            return data;
        }
    }

    /// <summary>
    /// The compile-time diagnostics no seed reaches — all three because they are not compile-time
    /// diagnostics at all.
    /// </summary>
    /// <remarks>
    /// FS-02 §5's carrier table puts W2105, W2106 and W2111 on
    /// <see cref="FormatResult.Diagnostics"/>, which no format code can produce on its own. §10's
    /// two have emitters (§10.1 rules 1 and 6) and are still out of this target's reach, because it
    /// is the <em>value</em> that decides them and the battery in <c>NumberFormatParse.Exercise</c>
    /// is fixed at 1234.5 — a serial with a perfectly good date. The list is two shorter than it
    /// was: §15 rules 1 and 2 landed their emitters, and <c>locale-high-bits.fmt</c> and
    /// <c>system-long-date.fmt</c> are the seeds that now reach them. Listing the set rather than
    /// deriving it is what made that a failing test on the day those rules landed.
    /// </remarks>
    private static readonly DiagnosticKind[] NotYetEmittable =
    [
        DiagnosticKind.NoConditionalSectionMatched, // W2105 — FormatResult carrier, §6 child
        DiagnosticKind.NegativeDateUnder1900,       // W2106 — FormatResult carrier, §10.1 rule 1
        DiagnosticKind.DateSerialOutOfRange,        // W2111 — FormatResult carrier, §10.1 rule 6
    ];

    private static IReadOnlyList<uint> Palette => IndexedPalette.Default.LegacyValues;

    [Fact]
    public void The_decoder_reads_byte_pairs_as_little_endian_UTF16_code_units()
    {
        // 0x0030 '0', 0x002E '.', 0x0030 '0' — the shape every committed seed has.
        NumberFormatParse.Decode([0x30, 0x00, 0x2E, 0x00, 0x30, 0x00]).ShouldBe("0.0");

        // And the other order is a different string, which is what "little-endian" has to mean for
        // AFL's byte-granularity mutations to reach the whole code-unit space.
        NumberFormatParse.Decode([0x00, 0x30]).ShouldBe("\u3000");
    }

    [Fact]
    public void The_decoder_zero_extends_an_odd_trailing_byte_rather_than_dropping_it()
    {
        // Dropping it would make AFL's single-byte append a no-op at every odd length — a dead
        // mutation the fuzzer would keep spending its budget on.
        NumberFormatParse.Decode([0x30]).ShouldBe("0");
        NumberFormatParse.Decode([0x30, 0x00, 0x2E]).ShouldBe("0.");
        NumberFormatParse.Decode([]).ShouldBe(string.Empty);
    }

    [Theory]
    // A lone high surrogate, a lone low surrogate, a reversed pair, and bytes that are not a
    // scalar value at all. Encoding.Unicode would rewrite every one of these to U+FFFD, which is
    // why the decoder reinterprets rather than transcodes.
    [InlineData(new byte[] { 0x00, 0xD8 }, 1)]
    [InlineData(new byte[] { 0x00, 0xDC }, 1)]
    [InlineData(new byte[] { 0x00, 0xDC, 0x00, 0xD8 }, 2)]
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, 2)]
    [InlineData(new byte[] { 0x00, 0x00, 0x00, 0x00 }, 2)]
    public void The_decoder_is_total_over_ill_formed_UTF16(byte[] bytes, int expectedLength)
    {
        string code = NumberFormatParse.Decode(bytes);

        code.Length.ShouldBe(expectedLength);
        code.ShouldNotContain("\uFFFD", customMessage: "The decoder substituted a replacement character.");
    }

    [Fact]
    public void An_unpaired_surrogate_survives_the_decode_and_the_compile()
    {
        // The property FS-12 §14.1's "Format code strings" input turns on: a .NET string is a
        // sequence of UTF-16 code units with no well-formedness guarantee, so an unpaired surrogate
        // in a format code is input to be classified, not a crash.
        string code = NumberFormatParse.Decode([0x00, 0xD8, 0x30, 0x00]);

        char.IsHighSurrogate(code[0]).ShouldBeTrue();
        char.IsLowSurrogate(code[0]).ShouldBeFalse();

        CompiledFormat compiled = Compile(code);

        compiled.Sections.ShouldNotBeEmpty();
        Codes(compiled).ShouldContain(NumberFormatWarnings.InvalidFormatCode);
    }

    [Fact]
    public void An_oversized_input_is_rejected_on_its_length_alone()
    {
        // FS-02 §4's hostile limit, from the fuzzer's side: a megabyte of input decodes to half a
        // megabyte of char and costs one length read, not a parse. One diagnostic and no others is
        // the observable form of "checked before tokenizing".
        CompiledFormat compiled = Compile(NumberFormatParse.Decode(new byte[1024 * 1024]));

        compiled.Diagnostics.Count.ShouldBe(1);
        compiled.Diagnostics[0].Code.ShouldBe(NumberFormatWarnings.FormatCodeTooLong);
        compiled.Sections.Length.ShouldBe(1);
        compiled.Sections[0].Kind.ShouldBe(SectionKind.General);
    }

    [Theory]
    [MemberData(nameof(HostileSeeds))]
    public void A_hostile_seed_reaches_the_FS02_code_it_was_chosen_for(string seed, string warningCode)
    {
        CompiledFormat compiled = Compile(Code(seed));
        string? dependsOn = Hostile
            .Single(row => string.Equals(row.Seed, seed, StringComparison.Ordinal))
            .DependsOn;

        Codes(compiled).ShouldContain(
            warningCode,
            $"'{TargetName}/{seed}' no longer reaches {warningCode}. It produced "
                + $"[{string.Join(", ", Codes(compiled))}]. A seed that stops arriving anywhere is "
                + "a seed AFL spends its budget re-deriving."
                + (dependsOn is null ? string.Empty : " " + dependsOn));
    }

    [Theory]
    [MemberData(nameof(CleanSeeds))]
    public void A_clean_seed_compiles_with_no_diagnostic(string seed)
    {
        // The other half of the seeds README's rule 2. A corpus of nothing but rejects never
        // reaches the code past the validation, and for this target "past the validation" is the
        // whole §4 token grammar — the two multi-section seeds and §7's fixture codes are the inputs
        // that get there.
        CompiledFormat compiled = Compile(Code(seed));

        Codes(compiled).ShouldBeEmpty($"'{TargetName}/{seed}' is listed as a clean seed.");
    }

    [Fact]
    public void Every_seed_is_classified_as_hostile_or_clean()
    {
        // Self-check on the two tables above: a seed added to the directory without a row here
        // would otherwise be asserted about by nothing in this file.
        string[] classified = [.. Hostile.Select(row => row.Seed), .. Clean];
        string[] committed = [.. RepoTree.Seeds(TargetName).Select(Path.GetFileName).Select(name => name!)];

        committed.ShouldNotBeEmpty();
        classified.Order(StringComparer.Ordinal).ShouldBe(
            committed.Order(StringComparer.Ordinal),
            $"The seed tables in this file and {RepoTree.SeedsDirectory}/{TargetName}/ have diverged.");
    }

    [Fact]
    public void The_corpus_reaches_every_compile_time_diagnostic_the_module_can_emit()
    {
        // What makes this corpus worth its bytes. FS-02 §5's carrier table splits the W21xx codes
        // between CompiledFormat.Diagnostics and FormatResult.Diagnostics; every kind on the
        // compile side whose emitter has landed is reachable from a format code alone, so a seed
        // should reach it. The exceptions are enumerated with their reasons, not derived.
        var reached = new HashSet<DiagnosticKind>();
        foreach (string seed in RepoTree.Seeds(TargetName))
        {
            foreach (FormatDiagnostic diagnostic in Compile(Code(Path.GetFileName(seed))).Diagnostics)
            {
                reached.Add(diagnostic.Kind);
            }
        }

        foreach (DiagnosticKind kind in Enum.GetValues<DiagnosticKind>().Except(NotYetEmittable))
        {
            reached.ShouldContain(
                kind,
                $"No seed in {RepoTree.SeedsDirectory}/{TargetName}/ reaches {kind}. Either add one "
                    + "— AFL is far better at mutating an input that already arrives than at "
                    + "inventing one — or, if its emitter has not landed yet, move it into this "
                    + "file's NotYetEmittable list with the child that owns it.");
        }
    }

    [Fact]
    public void The_target_declares_nothing_at_all()
    {
        // FuzzTarget's remarks make the declared set a per-target review decision, and this target's
        // is empty: FS-02 answers hostile input by returning — §5 step 6's W2101 with the
        // substituted General program, §4's 255-unit limit under W2109 — so every exception out of
        // Compile or Format is a finding with nothing in front of it. The set is not merely unused;
        // it is empty, and those differ. An unused set still absorbs the day something reaches it.
        //
        // It held exactly one entry while the renderers were landing a section kind at a time: a
        // NotImplementedException carrying NumberFormatEngine's staged marker, re-anchored twice as
        // §8 and then §10.5 landed. The front's closing work item retired the engine's throw and
        // this tolerance together, so the FIRST case below is the one that changed — it read
        // ShouldBeTrue until then.
        FuzzTarget target = Target();

        target.Declares(new NotImplementedException(
            "Rendering a Elapsed section is not implemented yet: FS-02 §10.5 lands it.")).ShouldBeFalse();
        target.Declares(new NotImplementedException()).ShouldBeFalse();
        target.Declares(new InvalidOperationException("Unhandled scan kind Literal.")).ShouldBeFalse();
        target.Declares(new ArgumentException("bad palette")).ShouldBeFalse();

        // And the one the part-bytes targets DO declare — the only targets in the registry that do
        // — which is the point FuzzTarget's remarks make about stating the set per target: an
        // XmlException is ordinary behaviour for a target that reads XML and a finding here,
        // because this one parses no XML. Stated by what the targets are rather than by how many
        // there are: the registry grows a row at a time and a count here would go stale silently.
        target.Declares(new System.Xml.XmlException("unexpected end of file")).ShouldBeFalse();
    }

    [Fact]
    public void No_staged_format_path_is_reachable_from_the_engine_any_more()
    {
        // This is the premise the empty declared set above rests on: §7, §8, §9, §10, §11, §12 and
        // §13 have all landed, so no section kind makes the engine throw at all — which is what
        // makes "declare nothing" safe rather than reckless. Two rebases re-anchored this test on a
        // kind that had not landed yet (§8, then §10.5); the third had nowhere left to move it, and
        // the front's closing work item retired the tolerance instead. The test outlives it: with
        // nothing absorbed, an escape here is now a finding rather than a tolerated return.
        //
        // One single-section code per kind §6 can select, and then `[<0]0;@;@`, which is not one of
        // those and is here for the opposite reason. A text-ONLY code is still left out on purpose
        // — §12 rule 4 selects its section without reaching §6 at all — but a program that merely
        // *holds* text sections has to be covered, because the reading under which only the first
        // left §6's positional list put the second one INTO that list and through this dispatch
        // (RE-309, fixed).
        //
        // Why that entry carries a condition, when the defect needs none in general. This test
        // formats one value and one only — 1234.5, the fuzz battery's first entry, which is the
        // point of it — and at a positive the two readings do not differ for `0;@;@`: the old one
        // gives it k = 2, so §6 step 2.2's `v ≥ 0` arm takes `S[0]` = `0` and renders. A condition
        // routes what no sign can. 1234.5 fails `[<0]`, and under the old reading the second `@`
        // was step 1.3's "first later unconditional section" and reached this dispatch. Measured
        // both ways, with SectionSelector.cs and NumberFormatEngine.cs restored from 81f6f1f5:
        // `0;@;@` passes on the broken tree, `[<0]0;@;@` fails on it with the message below. Here
        // both `@` leave the list, so k = 1 and step 1.4 hashes — a display rather than a throw,
        // which is the whole of what NotThrow asks.
        string[] codes =
        [
            "0.00", "0.00E+00", "# ?/?", "yyyy-mm-dd", "[h]:mm", "General", "\"n/a\"", "[<0]0;@;@",
        ];

        var engine = new NumberFormatEngine();

        foreach (string code in codes)
        {
            CompiledFormat compiled = Compile(code);

            Should.NotThrow(
                () => engine.Format(CellValue.ForNumber(1234.5), compiled),
                $"'{code}' throws out of Format. The target declares nothing, so this escapes to "
                    + "AFL as a crash: either a staged path is reachable again, or §6 selected a "
                    + "section the dispatch has no arm for — which is RE-309's shape.");
        }
    }

    [Fact]
    public void Formatting_every_value_kind_is_attempted_in_one_iteration()
    {
        // One iteration drives all five of FS-01 §4.3's value kinds against the same compiled
        // program, so coverage of the format side is not bought one value kind per input.
        // `literal-c0` compiles to a literal-only section, which renders for all five, so a run
        // over it reaches every kind and completes. (This test used to explain why a staged-path
        // catch sat inside the exercise rather than in FuzzTarget's predicate — a throw for one
        // kind would otherwise have ended the iteration for the rest. Nothing is caught here now;
        // what survives is the claim that the loop runs to the end.)
        FuzzTarget target = Target();
        using FileStream input = File.OpenRead(SeedPath("literal-c0.fmt"));

        // Every kind ran and nothing escaped: either failure fails this outright.
        target.Replay(input, ResourceLimits.Defaults)
            .ShouldBe($"{TargetName}: completed — 8 input byte(s), no refusal.");
    }

    [Fact]
    public void A_bounded_smoke_run_of_mutated_seeds_stays_inside_the_declared_exception_set()
    {
        // A stand-in for the nightly, sized for a PR: a fixed number of pseudo-random mutations per
        // seed, from a constant state, so the run is reproducible. It complements
        // FuzzTargetReplayTests' fixed truncations and flips — those are shallow by design and hit
        // the same offsets on every corpus, while this walks the whole input and also grows it,
        // which is how a format code gains a section or an unbalanced bracket.
        FuzzTarget target = Target();
        ulong state = SmokeSeed;
        int executed = 0;

        foreach (string seed in RepoTree.Seeds(TargetName))
        {
            byte[] original = File.ReadAllBytes(seed);
            string label = TargetName + "/" + Path.GetFileName(seed);

            for (int iteration = 0; iteration < SmokeIterationsPerSeed; iteration++)
            {
                byte[] mutated = Mutate(original, ref state);
                using var input = new MemoryStream(mutated, writable: false);

                try
                {
                    target.Run(input, ResourceLimits.Defaults);
                }
                catch (Exception ex)
                {
                    Assert.Fail(
                        $"{label} [iteration {iteration.ToString(CultureInfo.InvariantCulture)}, "
                            + $"{mutated.Length.ToString(CultureInfo.InvariantCulture)} bytes] escaped as an "
                            + $"undeclared {ex.GetType().FullName}:{Environment.NewLine}"
                            + $"input (hex): {Convert.ToHexString(mutated)}{Environment.NewLine}{ex}");
                }

                executed++;
            }
        }

        executed.ShouldBe(RepoTree.Seeds(TargetName).Count * SmokeIterationsPerSeed);
    }

    [Fact]
    public void The_decoder_rejects_a_null_input()
    {
        // The documented `<exception>` on Decode. Not reachable from the fuzzer — FuzzTarget always
        // hands over a buffered stream — but Decode is the entry point the two provenance suites and
        // this file call directly, and an argument contract nothing exercises is a contract that
        // quietly degrades into a NullReferenceException.
        Should.Throw<ArgumentNullException>(() => NumberFormatParse.Decode(null!));
    }

    [Fact]
    public void The_target_body_holds_no_static_mutable_state()
    {
        // NumberFormatParse's remarks rest the fresh-engine-per-iteration decision on two hazards,
        // and both are invisible to every other test in this suite:
        //
        //   1. AFL calibrates an input by executing it several times and calls an edge that differs
        //      between those executions unstable. A memo hoisted to a static field would make the
        //      first execution of every input compile and the rest hit the cache — the harness would
        //      still be correct, every assertion here would still pass, and AFL's stability metric
        //      would fall with nothing to point at.
        //   2. Under a sharpfuzz-instrumented build, engine code reached before Fuzzer.Run aims the
        //      coverage pointer dereferences null. A static field initialiser on this class runs
        //      wherever the runtime chooses to initialise the type, which for the registry's
        //      delegate is outside the callback — a NullReferenceException two hours into a nightly,
        //      filed against whichever input happened to be in flight.
        //
        // Neither surfaces as a failing assertion, a wrong diagnostic or an escaped exception, so
        // the only place to catch them is the shape of the type. Declared statics only: a
        // non-capturing lambda's cached delegate lives on a compiler-generated nested type, which
        // is not somewhere an engine or a memo gets written by hand.
        string[] mutable =
        [
            .. typeof(NumberFormatParse)
                .GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(field => !field.IsLiteral)
                .Select(field => field.FieldType.Name + " " + field.Name)
                .Order(StringComparer.Ordinal),
        ];

        mutable.ShouldBeEmpty(
            $"{nameof(NumberFormatParse)} now declares static state: [{string.Join(", ", mutable)}]. "
                + "Everything the engine touches is constructed inside Exercise, per that file's "
                + "remarks — a static engine costs AFL's stability metric, and a static initialiser "
                + "runs outside Fuzzer.Run, where the instrumented coverage pointer is still null.");
    }

    /// <summary>
    /// One token class repeated to FS-02 §4's limit, and one unit past it.
    /// </summary>
    /// <remarks>
    /// The worst case at the §4 boundary, over the classes this corpus does not repeat.
    /// <c>over-255-units.fmt</c> is 300 <c>0</c>s and truncating any other seed yields at most a few
    /// units of any one character — none of them is longer than a dozen — so <c>0</c> is the only
    /// class anything currently drives to the limit — a scan that went quadratic in a run of
    /// <c>[</c>, <c>"</c> or <c>;</c>
    /// would be reached by neither the smoke run above nor <c>FuzzTargetReplayTests</c>' fixed
    /// truncations. A hang fails as a test timeout, which is the signal the rest of this suite
    /// relies on too.
    /// </remarks>
    /// <param name="token">One character standing for a §4 token class.</param>
    [Theory]
    // The two closers are in the list on purpose: a scan that runs off the end is the interesting
    // direction, so an unopened `]`, a quote that never closes, a fill or a skip with nothing to
    // fill or skip, and an escape in final position all belong here.
    [InlineData('[')]
    [InlineData(']')]
    [InlineData('"')]
    [InlineData('*')]
    [InlineData('_')]
    [InlineData('\\')]
    [InlineData('?')]
    [InlineData('#')]
    [InlineData('0')]
    [InlineData(';')]
    [InlineData('/')]
    [InlineData('.')]
    [InlineData(',')]
    [InlineData('%')]
    [InlineData('@')]
    [InlineData('E')]
    [InlineData('m')]
    [InlineData('g')]
    public void One_token_repeated_to_the_length_limit_stays_inside_the_declared_set(char token)
    {
        int limit = NumberFormatLimits.FormatCodeLengthLimit;

        Exercise(new string(token, limit), $"{limit} × '{token}'");
        Exercise(new string(token, limit - 1) + '0', $"{limit - 1} × '{token}' then '0'");

        // One past the limit: §4 rejects on the length read before tokenizing, so the outcome does
        // not depend on what the characters are — exactly one W2109 and the General substitute, for
        // every class above. NumberFormatCompilerTests pins the boundary itself, on '0' alone.
        CompiledFormat over = Compile(new string(token, limit + 1));

        Codes(over).ShouldBe(
            [NumberFormatWarnings.FormatCodeTooLong],
            $"{limit + 1} × '{token}' produced [{string.Join(", ", Codes(over))}]. FS-02 §4 checks "
                + "the length before tokenizing, so no token class can add a diagnostic of its own.");
        over.Sections.Length.ShouldBe(1);
        over.Sections[0].Kind.ShouldBe(SectionKind.General);
    }

    /// <summary>
    /// One mutation of a seed: a byte flip, a truncation, or an append. Deliberately crude — the
    /// value is in the volume and in being reproducible, not in modelling AFL's havoc stage.
    /// </summary>
    /// <param name="original">The seed bytes.</param>
    /// <param name="state">The xorshift state, advanced in place.</param>
    /// <returns>The mutated input.</returns>
    private static byte[] Mutate(byte[] original, ref ulong state)
    {
        return (Next(ref state) % 3) switch
        {
            0 when original.Length > 0 => Flip(original, ref state),
            1 => original[..(int)(Next(ref state) % (ulong)(original.Length + 1))],
            _ => [.. original, (byte)Next(ref state), (byte)Next(ref state)],
        };

        static byte[] Flip(byte[] source, ref ulong state)
        {
            byte[] flipped = [.. source];
            flipped[(int)(Next(ref state) % (ulong)source.Length)] ^= (byte)(1 << (int)(Next(ref state) % 8));
            return flipped;
        }
    }

    /// <summary>xorshift64*, so the sequence is fixed by <see cref="SmokeSeed"/> and by nothing else.</summary>
    /// <param name="state">The state, advanced in place.</param>
    /// <returns>The next value.</returns>
    private static ulong Next(ref ulong state)
    {
        state ^= state >> 12;
        state ^= state << 25;
        state ^= state >> 27;
        return state * 0x2545F4914F6CDD1D;
    }

    private static FuzzTarget Target()
    {
        FuzzTargets.TryGet(TargetName, out FuzzTarget? target).ShouldBeTrue($"No target named '{TargetName}'.");
        return target!;
    }

    private static string SeedPath(string seed)
    {
        string path = RepoTree.Absolute($"{RepoTree.SeedsDirectory}/{TargetName}/{seed}");
        File.Exists(path).ShouldBeTrue($"Seed '{TargetName}/{seed}' is missing — this test names it explicitly.");
        return path;
    }

    /// <summary>The format code a committed seed decodes to, through the target's own decoder.</summary>
    /// <param name="seed">The seed file name.</param>
    /// <returns>The format code.</returns>
    private static string Code(string seed) => NumberFormatParse.Decode(File.ReadAllBytes(SeedPath(seed)));

    /// <summary>Compiles a code the way the target does, on a fresh engine.</summary>
    /// <param name="formatCode">The code.</param>
    /// <returns>The program.</returns>
    private static CompiledFormat Compile(string formatCode) =>
        new NumberFormatEngine().Compile(formatCode, CultureSpec.EnUs, date1904: false, Palette);

    private static string[] Codes(CompiledFormat compiled) =>
        [.. compiled.Diagnostics.Select(diagnostic => diagnostic.Code)];

    /// <summary>
    /// Puts one format code through the real target, as bytes, and fails on anything the FS does
    /// not declare.
    /// </summary>
    /// <param name="formatCode">The code to encode and feed in.</param>
    /// <param name="label">What to call it in a failure.</param>
    private static void Exercise(string formatCode, string label)
    {
        using var input = new MemoryStream(Encode(formatCode), writable: false);

        try
        {
            Target().Run(input, ResourceLimits.Defaults);
        }
        catch (Exception ex)
        {
            Assert.Fail(
                $"{label} escaped {TargetName} as an undeclared {ex.GetType().FullName}:"
                    + $"{Environment.NewLine}{ex}");
        }
    }

    /// <summary>
    /// The exact inverse of <see cref="NumberFormatParse.Decode"/> — each code unit as two bytes,
    /// little-endian.
    /// </summary>
    /// <remarks>
    /// Hand-written rather than <see cref="System.Text.Encoding.Unicode"/>, for the same reason the
    /// decoder is: that encoder's default fallback rewrites an unpaired surrogate to U+FFFD, so a
    /// round trip through it would not be one. Nothing above needs a surrogate today; a helper that
    /// silently could not carry one would be a trap for whatever is added next.
    /// </remarks>
    /// <param name="formatCode">The code.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Encode(string formatCode)
    {
        byte[] bytes = new byte[formatCode.Length * 2];
        for (int index = 0; index < formatCode.Length; index++)
        {
            bytes[index * 2] = (byte)(formatCode[index] & 0xFF);
            bytes[(index * 2) + 1] = (byte)(formatCode[index] >> 8);
        }

        return bytes;
    }
}
