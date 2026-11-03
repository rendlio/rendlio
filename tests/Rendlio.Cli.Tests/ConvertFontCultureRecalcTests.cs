using System.Text.Json.Nodes;
using Rendlio.Engine;
using Rendlio.NumberFormats;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The five FS-10 §2 rows this front owns — <c>--culture</c>, <c>--fonts-dir</c>,
/// <c>--use-system-fonts</c>, <c>--recalculate</c> and <c>--reference-date</c> — from the value a
/// user types to the FS-10 §7.1 echo the report would carry.
/// </summary>
/// <remarks>
/// <para>
/// Two levels, deliberately. What a value <em>means</em> is asserted against
/// <see cref="ConvertOptionsReader"/> and the §7.1 form built from its result, because that form is
/// the byte string FS-07 §8.2 hashes and a row that parsed correctly into an option nobody echoed
/// would pass a command-level test. What a <em>refusal</em> reads like is asserted through
/// <see cref="CliRun"/>, because FS-10 §4's requirement is about the message on stderr and the
/// process's exit code.
/// </para>
/// <para>
/// FS-02 <b>OPEN-26</b> is the one open question here: what the engine culture does with a
/// well-formed BCP-47 tag §15.4's snapshot has no row for. The refusal below is that row's
/// documented fallback, and the row is what licenses these assertions.
/// </para>
/// </remarks>
public sealed class ConvertFontCultureRecalcTests
{
    private const int InvalidUsage = 3;

    /// <summary>A tag FS-02 §15.4 carries that is not the default, so a pass cannot be vacuous.</summary>
    private const string SnapshotTag = "de-DE";

    /// <summary>
    /// A well-formed BCP-47 tag §15.4 does not carry — a real locale, not a malformed string, so
    /// what it exercises is FS-02 OPEN-26 and not a syntax check.
    /// </summary>
    private const string UnsnapshottedTag = "en-NZ";

    [Fact]
    public void The_default_culture_is_the_one_FS10_section_2_prints()
    {
        Read().Culture.ShouldBe(
            ConvertOptions.DefaultCulture,
            "FS-10 §2's row defaults to en-US, and §7.1 echoes every row at its effective value "
            + "whether or not it was passed.");
    }

    [Fact]
    public void A_snapshotted_culture_reaches_the_options_and_the_echo()
    {
        Read(CliGrammar.CultureOption, SnapshotTag).Culture.ShouldBe(SnapshotTag);

        Echo(Read(CliGrammar.CultureOption, SnapshotTag))[CanonicalOptions.CultureKey]
            .ShouldNotBeNull()
            .GetValue<string>()
            .ShouldBe(SnapshotTag);
    }

    [Fact]
    public void A_culture_outside_the_FS02_snapshot_is_refused_and_the_accepted_set_is_the_remedy()
    {
        // FS-02 OPEN-26's documented fallback. The engine has no CultureSpec for a tag outside
        // §15.4, so the alternatives are a silent fall back to en-US — which FS-00 §3 R2 forbids —
        // or a warning code FS-02's table does not have.
        CliRun run = Convert(CliGrammar.CultureOption, UnsnapshottedTag);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(UnsnapshottedTag, Case.Sensitive);

        run.Diagnostics.ShouldContain(
            SnapshotTag,
            Case.Sensitive,
            "FS-10 §4's exit-3 row wants the remedy beside the diagnosis, and the remedy for a tag "
            + "the snapshot has no row for is the set of tags it does.");

        run.Diagnostics.ShouldContain(
            ConvertOptions.DefaultCulture,
            Case.Sensitive,
            "en-US is in the accepted set too — a message listing every tag but the default would "
            + "be a message assembled from something other than the snapshot.");
    }

    [Fact]
    public void A_culture_differing_only_in_case_is_refused_rather_than_folded()
    {
        // FS-02 §15.4 spells the 26 tags one way and pins no case-folding rule, and CultureData's
        // own lookup is ordinal. Folding invented at the CLI boundary is a rule FS-10 §9 would then
        // have to keep for ever.
        Convert(CliGrammar.CultureOption, "en-us").ExitCode.ShouldBe(InvalidUsage);
        Convert(CliGrammar.CultureOption, ConvertOptions.DefaultCulture).Diagnostics
            .ShouldNotContain("is not accepted");
    }

    [Fact]
    public void An_empty_culture_is_refused_without_reciting_the_whole_snapshot()
    {
        CliRun run = Convert(CliGrammar.CultureOption, string.Empty);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("cannot be empty");
        run.Diagnostics.ShouldNotContain(
            SnapshotTag,
            Case.Sensitive,
            "an empty value is a quoting accident rather than a wrong locale, and printing 26 tags "
            + "at it buries the one line that matters.");
    }

    [Theory]
    [InlineData(SnapshotTag, UnsnapshottedTag)]
    [InlineData(UnsnapshottedTag, SnapshotTag)]
    public void Every_culture_occurrence_is_validated_whichever_order_they_were_typed(
        string first,
        string second)
    {
        // FS-10 OPEN-5 has not settled what a repeated row means, so a command line carrying an
        // inadmissible value is refused under every candidate ruling. Both orders, because reading
        // only the winner passes one of them and not the other.
        CliRun run = Convert(
            CliGrammar.CultureOption,
            first,
            CliGrammar.CultureOption,
            second);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(UnsnapshottedTag, Case.Sensitive);
    }

    [Fact]
    public void The_same_culture_row_is_refused_the_same_way_by_diagnose()
    {
        // FS-10 §3 gives `diagnose` §2's own row — CliGrammar.DiagnoseOptionTable holds the same
        // CliOption instance — so one tag cannot be accepted by one command and refused by the
        // other.
        var run = CliRun.Of(
            "sheets",
            CliGrammar.Diagnose,
            CliTestPaths.FixtureInput("PARSE/cli-diagnose"),
            CliGrammar.CultureOption,
            UnsnapshottedTag);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(UnsnapshottedTag, Case.Sensitive);
    }

    [Fact]
    public void The_accepted_cultures_are_the_FS02_section_15_4_snapshot_and_nothing_else()
    {
        // The population behind the refusals above: what makes them a contract rather than a list
        // somebody typed. Both directions, so neither a tag added to the snapshot nor one removed
        // from it can leave this front accepting a different set from the one the engine can render.
        foreach (string tag in EngineCultures.SupportedTags)
        {
            Read(CliGrammar.CultureOption, tag).Culture.ShouldBe(tag);
        }

        EngineCultures.SupportedTags.ShouldContain(ConvertOptions.DefaultCulture);
        EngineCultures.SupportedTags.ShouldNotContain(UnsnapshottedTag);
    }

    [Fact]
    public void Repeated_fonts_dirs_keep_every_occurrence_in_the_order_they_were_typed()
    {
        // FS-10 §2 marks exactly this row repeatable, and FS-06 §1 step 1 scans the directories in
        // the order it is given them with the first hit winning — so order is the row's whole
        // content and the last-occurrence collapse every other row takes would lose it.
        ConvertOptions options = Read(
            CliGrammar.FontsDirOption,
            "alpha",
            CliGrammar.FontsDirOption,
            "beta",
            CliGrammar.FontsDirOption,
            "gamma");

        options.FontsDirs.ShouldBe(["alpha", "beta", "gamma"]);

        Echo(options)[CanonicalOptions.FontsDirsKey]
            .ShouldNotBeNull()
            .AsArray()
            .Select(static entry => entry!.GetValue<string>())
            .ShouldBe(["alpha", "beta", "gamma"]);
    }

    [Fact]
    public void No_fonts_dir_is_an_empty_array_rather_than_a_null()
    {
        // FS-10 §7.1's row: "array of strings in FS-06 §1 resolution order; `[]` when none". A null
        // would read as "the host has not resolved this row", which is what that table reserves
        // null for elsewhere.
        Read().FontsDirs.ShouldBeEmpty();
        Echo(Read())[CanonicalOptions.FontsDirsKey].ShouldNotBeNull().AsArray().Count.ShouldBe(0);
    }

    [Fact]
    public void An_empty_fonts_dir_is_refused()
    {
        CliRun run = Convert(CliGrammar.FontsDirOption, string.Empty);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(CliGrammar.FontsDirOption);
    }

    [Fact]
    public void A_fonts_dir_that_is_not_there_is_carried_as_typed_rather_than_refused()
    {
        // FS-06's ruling, not a gap this front filled in: FontResolverOptions.FontDirectories says
        // a directory that does not exist contributes nothing to step 1, and the substitutions that
        // follow carry FS-06 §3's own W5xxx codes — so nothing is silently approximated. Nor is the
        // path expanded, rooted or normalised: `~` is the shell's to expand, and path handling is
        // exactly where this repo's two gated platforms diverge (docs/DEVELOPMENT.md §6 row 2).
        string[] typed = ["~/fonts", "no-such-directory", "/absolute/nowhere"];

        Read(
            CliGrammar.FontsDirOption,
            typed[0],
            CliGrammar.FontsDirOption,
            typed[1],
            CliGrammar.FontsDirOption,
            typed[2]).FontsDirs.ShouldBe(typed);
    }

    [Fact]
    public void System_fonts_are_off_unless_the_flag_is_passed()
    {
        // FS-06 §1 step 2 and FS-10 §2: off by default because determinism is a product promise,
        // and machine state must never leak into output unless the user opts in.
        Read().UseSystemFonts.ShouldBeFalse();
        Read(CliGrammar.UseSystemFontsOption).UseSystemFonts.ShouldBeTrue();

        Echo(Read(CliGrammar.UseSystemFontsOption))[CanonicalOptions.UseSystemFontsKey]
            .ShouldNotBeNull()
            .GetValue<bool>()
            .ShouldBeTrue();
    }

    [Fact]
    public void Recalculate_defaults_to_off_and_accepts_its_own_token()
    {
        Read().Recalculate.ShouldBe(RecalcMode.Off);
        Read(CliGrammar.RecalculateOption, RecalcMode.Off.ToToken()).Recalculate.ShouldBe(RecalcMode.Off);

        Echo(Read())[CanonicalOptions.RecalculateKey]
            .ShouldNotBeNull()
            .GetValue<string>()
            .ShouldBe(RecalcMode.Off.ToToken());
    }

    [Theory]
    [InlineData("on")]
    [InlineData("OFF")]
    [InlineData("strict")]
    [InlineData("strict_v1")]
    public void A_recalculate_value_FS11_section_3_8_does_not_admit_is_a_usage_error(string value)
    {
        // FS-11 §3.8: "accepts exactly `off` and `strict-v1`; any other value is a usage error,
        // exit 3". `OFF` is in the list because §3.8 spells two tokens and no case-folding rule.
        CliRun run = Convert(CliGrammar.RecalculateOption, value);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(RecalcMode.Off.ToToken(), Case.Sensitive);
        run.Diagnostics.ShouldContain(RecalcMode.StrictV1.ToToken(), Case.Sensitive);

        run.Diagnostics.ShouldNotContain(
            "not available in this build",
            Case.Sensitive,
            "a value §3.8 never admitted is a usage error, not a mode this build happens to lack.");
    }

    [Fact]
    public void Strict_v1_is_refused_as_not_available_in_this_build_and_writes_no_document()
    {
        // FS-10 §2's own row for the mode, which FS-11 §3.8 restates with the milestone named, and
        // FS-10 §4's exit-2 row records the consequence: "a `--recalculate=strict-v1` refusal
        // produces no document" — the one stated exception to the scripting contract that exit <= 2
        // means the document exists. Driven with a workbook this engine ACCEPTS, so a pass cannot
        // come from the input being refused first.
        using ScratchOutput output = Scratch();

        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            CliTestPaths.FixtureInput("PARSE/workbook-sheets"),
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.RecalculateOption,
            RecalcMode.StrictV1.ToToken());

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("not available in this build", Case.Sensitive);
        run.Diagnostics.ShouldContain(RecalcMode.StrictV1.ToToken(), Case.Sensitive);

        run.Diagnostics.ShouldNotContain(
            "usage: rendlio",
            Case.Sensitive,
            "nothing the user typed was wrong, so the usage block is not the remedy — the same "
            + "reading every other 'not available in this build' refusal takes.");

        output.ShouldBeEmpty();
    }

    [Fact]
    public void The_recalculate_modes_are_one_set_wherever_the_repo_spells_them()
    {
        // Three spellings of two values, none of them derived from another on purpose: the FS-10 §2
        // option table's choices, the FS-09 report schema's tokens, and the FS-12 §16.3 deny-list's
        // value — which SandboxPolicy keeps separate so a schema revision cannot move what a
        // sandbox refuses. Separate ownership is only safe while something checks they agree.
        string[] tokens = [.. Enum.GetValues<RecalcMode>().Select(static mode => mode.ToToken())];

        CliGrammar.FindConvertOption(CliGrammar.RecalculateOption)
            .ShouldNotBeNull()
            .Choices
            .ShouldBe(tokens);

        tokens.ShouldContain(SandboxPolicy.StrictV1);
        tokens.ShouldBe(["off", "strict-v1"], "FS-11 §3.8 admits exactly these two.");
    }

    [Fact]
    public void The_reference_date_defaults_to_the_hosts_own_UTC_date()
    {
        // FS-10 §7.1's row: §2's "default = today UTC" is resolved by the host, before the form is
        // built, because engine code may not read a clock (FS-00 §3 R4) — "`null` therefore means
        // only 'the host has not resolved it'; in the report of a completed conversion it is a
        // defect".
        Read().ReferenceDate.ShouldBe(CliRun.Today);

        Echo(Read())[CanonicalOptions.ReferenceDateKey]
            .ShouldNotBeNull()
            .GetValue<string>()
            .ShouldBe("2026-08-19");
    }

    [Fact]
    public void One_run_has_one_reference_date_however_far_it_straddles_midnight()
    {
        // The property FS-10 §7.1 needs and the reason CliHost carries a date rather than reading
        // one: a run that read the clock per consumer could anchor its FS-04 timePeriod rules to
        // one day and echo another. Two hosts a midnight apart, each answering with its own date
        // and neither drifting inside a run.
        DateOnly before = new(2026, 8, 19);
        DateOnly after = before.AddDays(1);

        ReadOn(before).ReferenceDate.ShouldBe(before);
        ReadOn(after).ReferenceDate.ShouldBe(after);
    }

    [Fact]
    public void Only_CliHost_reads_the_clock_this_binary_anchors_a_run_to()
    {
        // The source-level half, for the reason StreamDisciplineTests scans for Console.Out: a
        // behavioural test can only show the date was stable for the invocations it thought to try,
        // while the contract is that there is exactly one read per process. A second UtcNow added
        // to a future command would reintroduce the drift above with nothing to catch it.
        // Authored sources only: obj/ holds SDK-generated files whose content is not this repo's.
        // Same two clauses, and the same reason, as StreamDisciplineTests' scan of this project —
        // without them the sweep reads three generated files it has no claim over, and stays green
        // only for as long as none of them happens to mention a clock.
        string[] sources =
        [
            .. Directory
                .EnumerateFiles(
                    Path.Combine(CliTestPaths.Root, "src", "Rendlio.Cli"),
                    "*.cs",
                    SearchOption.AllDirectories)
                .Where(static path => !path.Contains(
                    Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal))
                .Where(static path => !path.Contains(
                    Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal)),
        ];

        sources.ShouldNotBeEmpty("a sweep that found no source to read proves nothing.");

        string[] elsewhere =
        [
            .. sources
                .Where(static file => File.ReadAllText(file).Contains("UtcNow", StringComparison.Ordinal))
                .Select(Path.GetFileName)
                .OfType<string>(),
        ];

        elsewhere.ShouldBe(
            [nameof(CliHost) + ".cs"],
            "FS-10 §2's 'today UTC' is resolved once, at the CLI boundary, and passed inward as "
            + "data.");
    }

    [Fact]
    public void An_explicit_reference_date_wins_over_the_hosts()
    {
        ConvertOptions options = Read("--reference-date", "2001-02-03");

        options.ReferenceDate.ShouldBe(new DateOnly(2001, 2, 3));
        Echo(options)[CanonicalOptions.ReferenceDateKey]
            .ShouldNotBeNull()
            .GetValue<string>()
            .ShouldBe("2001-02-03");
    }

    [Theory]
    [InlineData("2026-8-19")]
    [InlineData("19-08-2026")]
    [InlineData("2026/08/19")]
    [InlineData("2026-08-19T00:00:00Z")]
    [InlineData("today")]
    [InlineData("2026-02-30")]
    [InlineData("")]
    public void A_reference_date_that_is_not_an_ISO_date_is_a_usage_error(string value)
    {
        // Exact and invariant: the echo writes this row as `yyyy-MM-dd` (FS-10 §7.1) and the value
        // reaches the byte string FS-07 §8.2 hashes, so a lenient parse would accept a spelling the
        // form cannot round-trip. 2026-02-30 is in the list because a date can be well formed and
        // still not exist.
        CliRun run = Convert("--reference-date", value);

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain("--reference-date");
        run.Diagnostics.ShouldContain("yyyy-mm-dd");
    }

    [Fact]
    public void The_sandbox_mode_the_process_is_in_reaches_the_echo()
    {
        // FS-10 §7.1 gives RENDLIO_SANDBOX a key of its own: "it is not a ceiling but a mode, and
        // it changes which options are honoured at all". A sandboxed run that is *not* refused —
        // every deny-list row absent — still has to say so, or two reports of two materially
        // different runs would be identical.
        Echo(ReadIn(SandboxPolicy.On))[CanonicalOptions.SandboxKey]
            .ShouldNotBeNull()
            .GetValue<bool>()
            .ShouldBeTrue();

        Echo(ReadIn(SandboxPolicy.Off))[CanonicalOptions.SandboxKey]
            .ShouldNotBeNull()
            .GetValue<bool>()
            .ShouldBeFalse();
    }

    [Fact]
    public void This_fronts_rows_are_rows_of_the_FS10_section_2_table()
    {
        // A row renamed on one side would leave the reader looking for a flag the parser no longer
        // knows — and an option nobody reads is at its default, silently, which is exactly the
        // failure the §7.1 echo cannot show because the value it reports would still be a legal one.
        string[] mine =
        [
            CliGrammar.CultureOption,
            CliGrammar.FontsDirOption,
            CliGrammar.UseSystemFontsOption,
            CliGrammar.RecalculateOption,
            "--reference-date",
        ];

        foreach (string option in mine)
        {
            CliGrammar.FindConvertOption(option).ShouldNotBeNull(
                $"'{option}' is read by ConvertOptionsReader and is not a row of FS-10 §2's table.");
        }

        CliGrammar.FindConvertOption(CliGrammar.FontsDirOption)
            .ShouldNotBeNull()
            .Repeatable
            .ShouldBeTrue("FS-10 §2 marks exactly this row repeatable.");
    }

    [Fact]
    public void The_entry_points_this_front_added_check_their_arguments()
    {
        // `TryRead`'s host and both of `ForCulture`'s are this front's, and each is a documented
        // `<exception>` on a member of a public type: ConvertOptionsReader ships, so its preconditions
        // are a consumer's contract and not an internal courtesy. The command-line half of `TryRead`
        // is ConvertOptionsReaderTests' row; this is the half that arrived with these five rows.
        ParsedCommandLine commandLine = Parse();

        Should.Throw<ArgumentNullException>(
            () => ConvertOptionsReader.TryRead(commandLine, null!, out _, out _));

        Should.Throw<ArgumentNullException>(
            () => ConvertOptionsReader.ForCulture(null!, commandLine));

        Should.Throw<ArgumentNullException>(
            static () => ConvertOptionsReader.ForCulture(CliGrammar.Diagnose, null!));
    }

    /// <summary>
    /// The options a <c>convert</c> command line resolves to, on <see cref="CliRun.Host"/>.
    /// </summary>
    private static ConvertOptions Read(params string[] options) => ReadWith(CliRun.Host, options);

    /// <summary>The same, on a host whose UTC date is <paramref name="today"/>.</summary>
    private static ConvertOptions ReadOn(DateOnly today, params string[] options) =>
        ReadWith(CliRun.Host with { Today = today }, options);

    /// <summary>The same, under a stated FS-12 §16 policy.</summary>
    private static ConvertOptions ReadIn(SandboxPolicy sandbox, params string[] options) =>
        ReadWith(CliRun.Host with { Sandbox = sandbox }, options);

    private static ConvertOptions ReadWith(CliHost host, params string[] options)
    {
        ConvertOptionsReader.TryRead(
            Parse(options),
            host,
            out ConvertOptions? read,
            out UsageError? refusal).ShouldBeTrue(refusal?.Message);

        return read!;
    }

    /// <summary>A <c>convert</c> command line that matched the grammar.</summary>
    private static ParsedCommandLine Parse(params string[] options)
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            ["in.xlsx", CliGrammar.ShortOutputOption, "out.pdf", .. options],
            out ParsedCommandLine? commandLine,
            out UsageError? grammar).ShouldBeTrue(grammar?.Message);

        return commandLine!;
    }

    /// <summary>
    /// The FS-10 §7.1 form for a run with these options — the object the FS-09 §2 report carries
    /// and the byte string FS-07 §8.2 hashes, which are the same value.
    /// </summary>
    private static JsonObject Echo(ConvertOptions options) =>
        CanonicalOptions.From(options, ResourceLimits.Defaults);

    /// <summary>
    /// One <c>convert</c> invocation whose input is never opened, so what it reports is the option
    /// under test.
    /// </summary>
    private static CliRun Convert(params string[] options) => CliRun.Of(
        ["sheets", CliGrammar.Convert, "in.xlsx", CliGrammar.ShortOutputOption, "out.pdf", .. options]);

    /// <summary>The destination the strict-v1 refusal must leave empty.</summary>
    private static ScratchOutput Scratch() => new(
        "rendlio-recalc-",
        "FS-10 §4's exit-2 row records that a strict-v1 refusal produces no document, and FS-12 §10 "
        + "leaves no .rendlio-partial behind either.");
}
