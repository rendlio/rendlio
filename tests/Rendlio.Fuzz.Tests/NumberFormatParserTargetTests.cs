using System.Globalization;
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

    /// <summary>Each hostile seed and the FS-02 code it was chosen to reach.</summary>
    /// <remarks>
    /// Measured against the compiler, not asserted from the FS text: the point of a seed is that it
    /// actually arrives somewhere, and the pairing is what stops a refactor from quietly leaving the
    /// corpus reaching nothing but W2101.
    /// </remarks>
    private static readonly (string Seed, string Code)[] Hostile =
    [
        ("bracket-not-letters.fmt", NumberFormatWarnings.InvalidFormatCode),
        ("cjk-era.fmt", NumberFormatWarnings.UnsupportedModifier),
        ("color-out-of-range.fmt", NumberFormatWarnings.InvalidFormatCode),
        ("condition-on-section-3.fmt", NumberFormatWarnings.InvalidFormatCode),
        ("currency-locale.fmt", NumberFormatWarnings.UnknownLocaleId),
        ("five-sections.fmt", NumberFormatWarnings.InvalidFormatCode),
        ("lang-modifier.fmt", NumberFormatWarnings.UnsupportedModifier),
        ("lone-surrogate.fmt", NumberFormatWarnings.InvalidFormatCode),
        ("over-255-units.fmt", NumberFormatWarnings.FormatCodeTooLong),
        ("subsecond-overlong.fmt", NumberFormatWarnings.SubSecondClamped),
        ("text-at-after-digit.fmt", NumberFormatWarnings.InvalidFormatCode),
        ("thai-calendar-bare.fmt", NumberFormatWarnings.UnsupportedModifier),
        ("thai-calendar-date.fmt", NumberFormatWarnings.UnsupportedModifier),
        ("two-fill-tokens.fmt", NumberFormatWarnings.ExtraFillIgnored),
        ("unterminated-quote.fmt", NumberFormatWarnings.InvalidFormatCode),
    ];

    /// <summary>The seeds that compile with no diagnostic at all.</summary>
    private static readonly string[] Clean =
    [
        "literal-c0.fmt",
        "literal-c5000.fmt",
        "literal-c10000.fmt",
        "four-section-numeric.fmt",
        "date-elapsed-fraction.fmt",
    ];

    /// <summary><see cref="Hostile"/> as xUnit sees it.</summary>
    public static TheoryData<string, string> HostileSeeds
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach ((string seed, string code) in Hostile)
            {
                data.Add(seed, code);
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
    /// The compile-time diagnostics no seed reaches, each because nothing emits it yet.
    /// </summary>
    /// <remarks>
    /// Two of the four are not compile-time diagnostics at all — FS-02 §5's carrier table puts
    /// W2105 and W2106 on <see cref="FormatResult.Diagnostics"/>, which no format code can produce
    /// on its own — and the other two need the §15 culture child's LCID snapshot. When either
    /// emitter lands, the coverage test below fails and the corpus grows a seed; that is the whole
    /// point of listing them rather than deriving the set.
    /// </remarks>
    private static readonly DiagnosticKind[] NotYetEmittable =
    [
        DiagnosticKind.LocaleHighBitsStripped,      // W2103, §15 rule 1 — emitter not landed
        DiagnosticKind.NoConditionalSectionMatched, // W2105 — FormatResult carrier, §6 child
        DiagnosticKind.NegativeDateUnder1900,       // W2106 — FormatResult carrier, §10 child
        DiagnosticKind.SystemFormatExpanded,        // W2110, §15 rule 2 — emitter not landed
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

        Codes(compiled).ShouldContain(
            warningCode,
            $"'{TargetName}/{seed}' no longer reaches {warningCode}. It produced "
                + $"[{string.Join(", ", Codes(compiled))}]. A seed that stops arriving anywhere is "
                + "a seed AFL spends its budget re-deriving.");
    }

    [Theory]
    [MemberData(nameof(CleanSeeds))]
    public void A_clean_seed_compiles_with_no_diagnostic(string seed)
    {
        // The other half of the seeds README's rule 2. A corpus of nothing but rejects never
        // reaches the code past the validation, and for this target "past the validation" is the
        // whole §4 token grammar — the two multi-section seeds are the only inputs that get there.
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
    public void The_target_declares_FS02_staged_paths_and_nothing_else()
    {
        // FuzzTarget's remarks make the declared set a per-target review decision, and this one is
        // narrower than a type check: NotImplementedException from anywhere but NumberFormatEngine's
        // staged throws is a finding, and tolerating the bare type would swallow it.
        NumberFormatParse
            .IsStagedFormatPath(new NotImplementedException("Rendering a Number section is not implemented yet: FS-02 §7 lands it."))
            .ShouldBeTrue();

        NumberFormatParse.IsStagedFormatPath(new NotImplementedException()).ShouldBeFalse();
        NumberFormatParse.IsStagedFormatPath(new NotImplementedException("something else")).ShouldBeFalse();
        NumberFormatParse.IsStagedFormatPath(new InvalidOperationException("Unhandled scan kind Literal.")).ShouldBeFalse();
        NumberFormatParse.IsStagedFormatPath(new ArgumentException("bad palette")).ShouldBeFalse();
    }

    [Fact]
    public void The_staged_message_this_target_matches_is_still_the_one_the_engine_throws()
    {
        // The predicate above is only as good as its anchor. §12 has not landed, so formatting a
        // text value is a staged throw today — and if its wording moves, every fuzz iteration
        // reports a crash. Better to fail here, with the new message in the failure, than at 21:00
        // UTC on the first armed night.
        CompiledFormat compiled = Compile("0.00");

        NotImplementedException staged = Should.Throw<NotImplementedException>(
            () => new NumberFormatEngine().Format(CellValue.ForText("text"), compiled));

        NumberFormatParse.IsStagedFormatPath(staged).ShouldBeTrue(
            $"NumberFormatEngine's staged throw now reads '{staged.Message}', which "
                + $"{nameof(NumberFormatParse)}.{nameof(NumberFormatParse.IsStagedFormatPath)} no longer matches.");
    }

    [Fact]
    public void Formatting_every_value_kind_is_attempted_rather_than_stopping_at_the_first_staged_one()
    {
        // Why the staged catch sits inside the exercise instead of in FuzzTarget's predicate. Four
        // of FS-01 §4.3's five kinds are unconditional staged throws today; absorbing them at the
        // target level would end the iteration at the first, so Boolean, Error and Blank would stay
        // unreachable even after §12 lands the text path. `literal-c0` is the one seed whose Number
        // rendering completes, so it is the input that can tell the two arrangements apart.
        FuzzTarget target = Target();
        using FileStream input = File.OpenRead(SeedPath("literal-c0.fmt"));

        // Every kind ran and every staged throw was absorbed: an escape would fail this outright.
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
}
