using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Rendlio.Engine;
using Rendlio.Licensing;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// <c>spec/fixtures/PARSE/cli-options-echo/</c>, driven through the command: FS-10 §7's environment
/// variables, the precedence <b>flag &gt; env &gt; default</b> that orders them, and the §7.1
/// canonical form the effective values are echoed into.
/// </summary>
/// <remarks>
/// <para>
/// <b>Spawned, and most of it has to be.</b> An environment variable is a property of a process.
/// <see cref="CliHost.Environment"/> exists so that a test can state one without setting it for
/// every other test in the assembly, and that is the right instrument for asserting what the CLI
/// does with a value — it is blind to whether the variable reaches one at all. The rows below that
/// carry a precedence claim are therefore run against the built binary with the variable really
/// set, which is also the only way <c>RENDLIO_SANDBOX</c> can be observed: FS-12 §16 reads it once
/// at process start.
/// </para>
/// <para>
/// <b>The environment every spawned row runs under is scrubbed first.</b> Every name FS-10 §7
/// recognises is removed from the child and only the row's own are put back — see
/// <see cref="Environment"/>. Without that, a <c>RENDLIO_MAX_FILE_SIZE</c> an operator had exported
/// on the machine running the suite would be an arm of every one of these assertions.
/// </para>
/// <para>
/// The fixture's input is deliberately not a workbook (see its README §Intent): a run that ends in
/// a terminal condition is the only run this build writes a report for, and the report is where the
/// §7.1 echo can be read.
/// </para>
/// </remarks>
public sealed partial class CliOptionsEchoFixtureTests
{
    private const string Fixture = "PARSE/cli-options-echo";

    private static readonly int InvalidUsage = ReportStatus.InvalidInput.ToExitCode();

    /// <summary>The date the fixture's invocation anchors to, so its echo is a fixed string.</summary>
    /// <remarks>
    /// Passed as <c>--reference-date</c> rather than left at FS-10 §2's "today UTC": a spawned run
    /// resolves that default from the real clock, so the byte-exact rows below would be asserting
    /// the day the suite ran on.
    /// </remarks>
    private const string ReferenceDate = "2026-08-19";

    /// <summary>The Unix spelling of the user profile directory FS-15 §4 item 4 probes.</summary>
    private const string HomeVariable = "HOME";

    /// <summary>The Windows spelling of it. See <see cref="Launch"/> for what it does and does not buy.</summary>
    private const string UserProfileVariable = "USERPROFILE";

    /// <summary>
    /// The two directory names <c>RENDLIO_FONTS_DIR</c> carries, and their echo.
    /// </summary>
    /// <remarks>
    /// Bare names rather than rooted paths, so the array the echo carries is the same string on
    /// both platforms this repo gates on. Only the separator between them differs (FS-10 OPEN-15),
    /// and that is what <see cref="FontsDirVariable"/> composes.
    /// </remarks>
    private static readonly string[] FontDirectories = ["fonts-a", "fonts-b"];

    /// <summary>
    /// FS-10 §7.1's canonical form for the fixture's own invocation, byte for byte.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A literal, and the point of the fixture. Every other assertion here compares the report's
    /// <c>options</c> block against <see cref="CanonicalOptions"/>' own output, which pins that the
    /// two agree and would keep agreeing if the form itself were wrong. This string is the
    /// independent side: it is FS-10 §7.1's rules — every key present, ordinal-ascending, no
    /// insignificant whitespace, integers unsigned and unpadded, "not in force" written as
    /// <c>null</c> — read off the section and typed out, exactly as §7.1's own worked example is.
    /// </para>
    /// <para>
    /// Four of the values are here because nothing else in this repo pins them end to end. The
    /// ampersand in a sheet name arrives escaped, which is §7.1 rule 2's set — "the JSON minimum,
    /// the HTML-sensitive characters the playground's renderer needs escaped" — reaching the report
    /// rather than an unasserted framework default, and it is escaped in <c>ranges</c> as well,
    /// where the same name arrives through a different flag; <c>maxMemoryBytes</c> is a byte count
    /// where the flag would have been megabytes; and
    /// <c>ranges</c> is the one row echoed AS TYPED rather than re-rendered from what it denotes —
    /// two occurrences in the order given, one absolute and one relative, which is what FS-03
    /// §4.1's reading of a union's order costs and what a normalising echo would destroy.
    /// </para>
    /// </remarks>
    private const string ExpectedEcho =
        """
        {"activeSheet":false,"culture":"de-DE","deterministic":true,"dpi":200,"fontsDirs":["fonts-a","fonts-b"],"format":"pdfa","licenseMode":"evaluation","maxMemoryBytes":8589934592,"pages":"1-2,4","pngPattern":"p{page}.png","ranges":["Summary!$A$1:$H$40","Q\u0026A!A1:D200"],"recalculate":"off","referenceDate":"2026-08-19","regionalProfile":null,"sandbox":false,"sheets":["Summary","Q\u0026A"],"splitSheets":false,"timeoutSeconds":60,"title":"Quarterly report","useSystemFonts":false}
        """;

    // ---- row 1: the recognised-name set is FS-10 §7's, both ways -----------------------------

    [Fact]
    public void The_names_this_binary_recognises_are_exactly_the_ones_FS10_section_7_lists()
    {
        IReadOnlyList<string> listed = Fs10Variables();

        // §7 spells eight names and one wildcard. The wildcard is the FS-12 §5 table by reference —
        // "all RENDLIO_MAX_* limit overrides (FS-12 table)" — so it is expanded through the
        // registry rather than by prefix-matching whatever this binary happens to read.
        string[] wildcards = [.. listed.Where(static name => name.EndsWith('*'))];
        wildcards.ShouldBe(["RENDLIO_MAX_*"], "FS-10 §7 names exactly one wildcard.");

        foreach (string name in listed.Where(static name => !name.EndsWith('*')))
        {
            CliEnvironment.Names.ShouldContain(
                name,
                $"FS-10 §7 lists {name} and this binary does not read it. A variable §7 names and "
                + "nothing looks up is one an operator's CI file sets in vain.");
        }

        foreach (string name in CliEnvironment.Names)
        {
            bool matched = listed.Contains(name, StringComparer.Ordinal)
                || name.StartsWith("RENDLIO_MAX_", StringComparison.Ordinal);

            matched.ShouldBeTrue(
                $"this binary reads {name} and FS-10 §7 does not list it. §7's list is exhaustive "
                + "at M1 and FS-00 §2 makes RENDLIO_* a family contract, so a name invented here "
                + "would be one every other Rendlio engine then has to honour.");
        }

        string[] expansion = [.. CliEnvironment.Names.Where(static name =>
            name.StartsWith("RENDLIO_MAX_", StringComparison.Ordinal))];

        expansion.ShouldBe(
            [.. ResourceLimitRegistry.All
                .Select(static row => row.EnvironmentVariable)
                .Where(static name => name.StartsWith("RENDLIO_MAX_", StringComparison.Ordinal))],
            ignoreOrder: true,
            "FS-10 §7 delegates the RENDLIO_MAX_* rows to the FS-12 §5 table, which calls itself "
            + "the single source of truth for them — so the expansion has to be that table and not "
            + "a copy of it.");
    }

    [Fact]
    public void No_engine_prefixed_variable_is_read_anywhere_in_this_binary()
    {
        // FS-00 §2 sanctions RENDLIO_<ENGINE>_* as the way one engine diverges from a family name,
        // and FS-10 §7's list carries no such row. Asserted over the sources rather than over
        // CliEnvironment.Names, because the failure this guards against is a second reader put
        // somewhere else — the census above cannot see a lookup that never went through this type.
        string[] offenders =
        [
            .. Sources(Path.Combine(CliTestPaths.Root, "src"))
                .Where(static file => File.ReadAllText(file, Encoding.UTF8)
                    .Contains("RENDLIO_SHEETS_", StringComparison.Ordinal)),
        ];

        offenders.ShouldBeEmpty(
            "an engine-prefixed variable would be a contract users' CI files get written "
            + "against, and FS-10 §7's list is exhaustive at M1 (FS-00 §2).");
    }

    [Fact]
    public void A_name_outside_the_recognised_set_is_never_looked_up()
    {
        // The FS-00 §2 ignore-unknown disposition, from the inside: it is not a branch that
        // declines to act on an unknown name, it is that no unknown name is ever asked for. The
        // guard is what makes that structural — a future lookup of a name nobody added to §7's
        // list fails here rather than shipping a variable no document describes.
        Should.Throw<ArgumentOutOfRangeException>(
            static () => CliEnvironment.Value(CliRun.Host, "RENDLIO_FUTURE_KNOB"));

        Should.Throw<ArgumentNullException>(
            static () => CliEnvironment.Value(null!, CliEnvironment.CultureVariable));
        Should.Throw<ArgumentNullException>(
            static () => CliEnvironment.Value(CliRun.Host, null!));
    }

    [Fact]
    public void Every_environment_read_in_this_binary_goes_through_the_one_recognised_set()
    {
        // The row above proves CliEnvironment.Value refuses a name FS-10 §7 does not list. What it
        // cannot see is a read that never went through it — and three of this fixture's claims rest
        // on there being none:
        //
        //   * FS-12 §16 reads RENDLIO_SANDBOX **once** at process start, so a second reader
        //     anywhere in this binary is a second answer to whether the run is sandboxed;
        //   * FS-00 §2's ignore-unknown disposition is structural rather than a branch only while
        //     every lookup is of a name on the closed set — a direct read of RENDLIO_FUTURE_KNOB
        //     has no CliEnvironment.Value to be refused by;
        //   * every spawned row here scrubs §7's names from the child, which buys nothing against
        //     a read that spells a name of its own.
        //
        // Over the sources, because a bypass is visible from no other side, and one file per half
        // rather than a count — so a failure says which file the second reader went into.
        (string Name, string Text)[] sources = CliSources();

        Carrying(sources, ".Environment(").ShouldBe(
            ["CliEnvironment.cs"],
            "CliEnvironment.Value is the one place CliHost.Environment is asked for a name, and "
            + "that is what makes the recognised set closed. A command that calls host.Environment "
            + "itself reads a name nothing held against FS-10 §7's list.");

        Carrying(sources, "GetEnvironmentVariable").ShouldBe(
            ["CliHost.cs"],
            "CliHost binds the real process environment in exactly one place, which is what lets a "
            + "test state a value without setting it for the assembly. A direct read bypasses that "
            + "and reads RENDLIO_SANDBOX a second time, which FS-12 §16's 'once' forbids.");

        Carrying(sources, "\"RENDLIO_", "\"NO_COLOR").ShouldBe(
            ["CliEnvironment.cs"],
            "each §7 name is spelled once, in the type that holds the set — RENDLIO_LICENSE is not "
            + "even spelled there, it is taken from LicenseProbe.EnvironmentVariable so that the "
            + "recognised name and the probed name cannot come apart. A name a message has to "
            + "carry takes the constant rather than a second literal.");
    }

    // ---- row 2: env beats default, at process level, one variable at a time ------------------

    [Theory]
    [InlineData(CliEnvironment.CultureVariable, "de-DE", CanonicalOptions.CultureKey, "\"de-DE\"")]
    [InlineData("RENDLIO_TIMEOUT", "99", CanonicalOptions.TimeoutSecondsKey, "99")]
    [InlineData("RENDLIO_MAX_MEMORY", "8589934592", CanonicalOptions.MaxMemoryBytesKey, "8589934592")]
    [InlineData(ResourceLimitRegistry.SandboxVariable, "1", CanonicalOptions.SandboxKey, "true")]
    public void A_variable_on_its_own_beats_the_default_and_reaches_the_echo(
        string variable,
        string value,
        string key,
        string echoed)
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(scratch, Argv(scratch), Environment((variable, value)));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        Echoed(scratch, key).ShouldBe(
            echoed,
            $"FS-10 §7 makes {variable} outrank the default, and 'the effective values are echoed "
            + "into report.options'. Got: " + run.Diagnostics);
    }

    [Fact]
    public void The_fonts_dir_variable_beats_the_default_and_reaches_the_echo_as_a_list()
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            Argv(scratch),
            Environment((CliEnvironment.FontsDirVariable, FontsDirVariable())));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        // FS-10 §7's "(path-list)" and FS-06 §1 step 1's ordered scan, in one value: the array is
        // the entries in the order the host wrote them. The separator is FS-10 OPEN-15's fallback.
        Echoed(scratch, CanonicalOptions.FontsDirsKey)
            .ShouldBe("[\"fonts-a\",\"fonts-b\"]", run.Diagnostics);
    }

    [Fact]
    public void A_max_variable_with_no_flag_beats_its_default_and_is_read_off_the_run()
    {
        // The seventeen FS-12 §5 rows that have no §2 flag are the ones §7.1 keeps OUT of the echo:
        // "a ceiling becomes observable only by firing — at which point it appears in warnings under
        // its own W80xx code". So their half of §7's precedence is read there instead. One byte is
        // under this fixture's 79, which is what makes the ceiling fire rather than the workbook
        // sniff refuse — a different exit code and a different code, from the same input.
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            Argv(scratch),
            Environment((ResourceLimitRegistry.For(LimitKind.FileSize).EnvironmentVariable, "1")));

        run.ExitCode.ShouldBe(
            ReportStatus.ResourceLimit.ToExitCode(),
            "FS-12 §5's file-size row is exit 4 on breach, and the default is 500 MB — so a run "
            + "that refused this 79-byte file read the variable. Got: " + run.Diagnostics);

        run.Diagnostics.ShouldContain(SecurityWarnings.FileTooLarge, Case.Sensitive);

        Options(scratch).Select(static property => property.Key).ShouldNotContain(
            "maxFileSizeBytes",
            "FS-10 §7.1 admits only the two RENDLIO_MAX_* rows that have a §2 flag; the rest are "
            + "the FS-12 §5 registry's and appear in warnings when they fire.");
    }

    [Fact]
    public void The_recalculate_variable_reaches_the_run_where_it_cannot_reach_the_echo()
    {
        // The one §7 row whose non-default value this build cannot echo: FS-11 §3.8 and FS-10 §2
        // refuse `strict-v1` outright before M4, so a run that resolved it writes no report to read
        // an echo out of. The precedence is observed on the refusal instead, which is the same
        // evidence and the stronger one — the variable did not merely arrive somewhere, it decided
        // the run.
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            Argv(scratch),
            Environment((CliEnvironment.RecalculateVariable, SandboxPolicy.StrictV1)));

        run.ExitCode.ShouldBe(InvalidUsage);
        run.Diagnostics.ShouldContain(
            $"'{CliGrammar.RecalculateOption}={SandboxPolicy.StrictV1}' is not available in this build",
            Case.Sensitive,
            "RENDLIO_RECALCULATE=strict-v1 has to reach the run exactly as --recalculate strict-v1 "
            + "does (FS-11 §3.8: 'same values; CLI flag wins').");

        File.Exists(ReportPath(scratch)).ShouldBeFalse(
            "FS-10 §4's exit-2 row makes a strict-v1 refusal the one that writes no document, and "
            + "ConvertCommand writes no report for it either.");
    }

    // ---- row 3: a flag beats its variable ----------------------------------------------------

    [Theory]
    [InlineData(CliEnvironment.CultureVariable, "de-DE", CliGrammar.CultureOption, "fr-FR", CanonicalOptions.CultureKey, "\"fr-FR\"")]
    [InlineData("RENDLIO_TIMEOUT", "99", "--timeout", "60", CanonicalOptions.TimeoutSecondsKey, "60")]
    [InlineData("RENDLIO_MAX_MEMORY", "1048576", "--max-memory", "8192", CanonicalOptions.MaxMemoryBytesKey, "8589934592")]
    [InlineData(CliEnvironment.FontsDirVariable, "env-a", CliGrammar.FontsDirOption, "flag-a", CanonicalOptions.FontsDirsKey, "[\"flag-a\"]")]
    public void A_flag_beats_its_variable_in_the_echo(
        string variable,
        string exported,
        string flag,
        string typed,
        string key,
        string echoed)
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            [.. Argv(scratch), flag, typed],
            Environment((variable, exported)));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        // FS-10 §7: "Precedence: flag > env > default." Read as a value rather than inferred from
        // a behaviour, which is what makes the memory row's unit crossing visible too — the
        // variable counts bytes and --max-memory counts megabytes (FS-12 §5 against FS-10 §2), so
        // 8192 beating 1048576 arrives as 8 589 934 592 rather than as either operand.
        Echoed(scratch, key).ShouldBe(echoed, run.Diagnostics);
    }

    [Fact]
    public void The_recalculate_flag_beats_its_variable_and_the_run_proceeds()
    {
        // The control arm for the row above, and the one place `--recalculate off` is load-bearing:
        // with the variable alone the run is refused before it starts, so a build that ignored the
        // flag here would refuse this too. It gets as far as the engine's own verdict instead.
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            [.. Argv(scratch), CliGrammar.RecalculateOption, "off"],
            Environment((CliEnvironment.RecalculateVariable, SandboxPolicy.StrictV1)));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldNotContain("is not available in this build", Case.Sensitive);

        Echoed(scratch, CanonicalOptions.RecalculateKey).ShouldBe("\"off\"");
    }

    // ---- row 4: the fixture's own invocation, byte for byte ----------------------------------

    [Fact]
    public void The_echo_of_the_fixtures_invocation_is_the_canonical_form_byte_for_byte()
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(scratch, FixtureArgv(scratch), FixtureEnvironment());

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        // FS-10 §7.1 rule 6: the report's `options` block and the byte string FS-07 §8.2 hashes are
        // "the same object rendered by the FS-09 §2 report form instead, so the two differ in
        // indentation and in nothing else". Re-rendering the block through the byte form is what
        // makes the claim testable; comparing the result against a literal is what keeps this row
        // from passing on a form that is internally consistent and wrong.
        CanonicalOptions.ToJson(Options(scratch)).ShouldBe(ExpectedEcho);
    }

    [Fact]
    public void Every_section_7_1_key_is_present_including_the_ones_left_at_their_defaults()
    {
        using var scratch = new Scratch();
        Spawn(scratch, FixtureArgv(scratch), FixtureEnvironment());

        JsonObject echoed = Options(scratch);

        echoed.Select(static property => property.Key).ShouldBe(
            CanonicalOptions.Keys,
            "FS-10 §7.1's key set is fixed: 'every form carries every key, so two reports are "
            + "diffable and a missing key is a defect rather than a default'.");

        // Two rows the invocation deliberately does not touch, so the claim above is about keys
        // that really were left alone rather than about keys that all happened to be set.
        echoed[CanonicalOptions.UseSystemFontsKey]?.ToJsonString().ShouldBe("false");
        echoed[CanonicalOptions.RecalculateKey]?.ToJsonString().ShouldBe("\"off\"");
        echoed[CanonicalOptions.LicenseModeKey]?.ToJsonString().ShouldBe("\"evaluation\"");
    }

    // ---- row 5: two runs of that invocation echo the same bytes ------------------------------

    [Fact]
    public void Two_runs_of_the_fixtures_invocation_echo_the_same_bytes()
    {
        using var first = new Scratch();
        using var second = new Scratch();

        Spawn(first, FixtureArgv(first), FixtureEnvironment()).ExitCode.ShouldBe(InvalidUsage);
        Spawn(second, FixtureArgv(second), FixtureEnvironment()).ExitCode.ShouldBe(InvalidUsage);

        // Two processes, two temp directories, the same bytes. FS-07 §8.2 derives a --deterministic
        // document ID from this string, so an echo that varied between runs would give one command
        // line two document IDs — and FS-00 §3 R4 is the rule behind it.
        CanonicalOptions.ToJson(Options(second)).ShouldBe(CanonicalOptions.ToJson(Options(first)));
    }

    // ---- row 6: an unrecognised RENDLIO_* name is ignored (RE-231) ---------------------------

    [Fact]
    public void An_unrecognised_rendlio_variable_changes_nothing_about_the_run()
    {
        using var without = new Scratch();
        using var with = new Scratch();

        BinaryRun plain = Spawn(without, FixtureArgv(without), FixtureEnvironment());
        BinaryRun extra = Spawn(
            with,
            FixtureArgv(with),
            FixtureEnvironment(("RENDLIO_FUTURE_KNOB", "1")));

        // FS-00 §2: "an unrecognised RENDLIO_* variable is ignored, never an error". All four halves
        // of that: no error, no warning, no report entry, and a run that is otherwise the same run.
        extra.ExitCode.ShouldBe(plain.ExitCode);
        Narration(extra, with).ShouldBe(Narration(plain, without));
        extra.StandardOutput.ShouldBeEmpty();

        string report = File.ReadAllText(ReportPath(with), Encoding.UTF8);
        report.ShouldNotContain("RENDLIO_FUTURE_KNOB", Case.Sensitive);
        extra.Diagnostics.ShouldNotContain("RENDLIO_FUTURE_KNOB", Case.Sensitive);

        CanonicalOptions.ToJson(Options(with)).ShouldBe(CanonicalOptions.ToJson(Options(without)));

        // The ignore-unknown half has to ship inside binaries that cannot be amended afterwards
        // (Fs00EnvNamespaceTests states why), so the variable is also given a name shaped like a
        // limit override — the family a prefix match would most plausibly have swept up.
        using var lookalike = new Scratch();
        Spawn(
            lookalike,
            FixtureArgv(lookalike),
            FixtureEnvironment(("RENDLIO_MAX_FUTURE_KNOB", "nope")))
            .ExitCode.ShouldBe(plain.ExitCode);
    }

    // ---- row 7: a known name carrying a value its row does not admit is exit 3 (RE-234) ------

    [Theory]
    [InlineData("RENDLIO_TIMEOUT", "1.5")]
    [InlineData("RENDLIO_TIMEOUT", "+3")]
    [InlineData("RENDLIO_TIMEOUT", " 3")]
    [InlineData("RENDLIO_TIMEOUT", "0")]
    [InlineData("RENDLIO_TIMEOUT", "-1")]
    [InlineData("RENDLIO_TIMEOUT", "0x10")]
    [InlineData("RENDLIO_TIMEOUT", "1,000")]
    [InlineData("RENDLIO_MAX_MEMORY", "1.5")]
    [InlineData("RENDLIO_MAX_FILE_SIZE", "nope")]
    [InlineData(CliEnvironment.CultureVariable, "xx-XX")]
    [InlineData(CliEnvironment.CultureVariable, "EN-US")]
    [InlineData(CliEnvironment.RecalculateVariable, "Off")]
    [InlineData(CliEnvironment.RecalculateVariable, "strict-v2")]
    public void A_known_name_carrying_an_inadmissible_value_is_exit_3_and_names_it(
        string variable,
        string value)
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(scratch, Argv(scratch), Environment((variable, value)));

        // FS-12 §5, for the limit rows: "an unparseable override value is a usage error, exit 3 …
        // values are never clamped, rounded, or partially honoured, because a limit silently weaker
        // than the operator asked for is worse than a refusal". FS-11 §3.8 and FS-02 §15.4 say the
        // same of the two rows that are not limits, and FS-10 OPEN-16 records that §7 states the
        // rule for neither and that this is the fallback.
        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(variable, Case.Sensitive);
        run.Diagnostics.ShouldContain(value.Trim(), Case.Sensitive);

        File.Exists(ReportPath(scratch)).ShouldBeFalse(
            "the run was refused before it began, so there is no conversion for a report to "
            + "describe — and a report would be the one place a silently-defaulted limit could hide.");
    }

    [Fact]
    public void An_inadmissible_variable_is_refused_although_a_flag_would_have_overridden_it()
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            [.. Argv(scratch), CliGrammar.CultureOption, "en-US"],
            Environment((CliEnvironment.CultureVariable, "xx-XX")));

        // The fail-closed half of FS-10 §7's precedence, and the shipped FS-12 §5 behaviour it is
        // taken from: ResourceLimits.FromEnvironment throws on an unreadable RENDLIO_TIMEOUT before
        // WithTimeoutFlag is applied over it. Ignoring the variable on the runs that pass the flag
        // would leave a host's misconfiguration biting only on the runs that do not.
        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(CliEnvironment.CultureVariable, Case.Sensitive);
    }

    [Fact]
    public void A_refused_variable_does_not_print_the_option_table()
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            Argv(scratch),
            Environment((CliEnvironment.CultureVariable, "xx-XX")));

        // Nothing the user typed is misspelled, so FS-10 §4's "exactly what and the remedy" is the
        // message alone: the variable, its value and what the row accepts. The twenty-row option
        // table would bury it, which is the reason SandboxRefusal and ConvertCommand's limit
        // refusal both omit it too.
        run.Diagnostics.ShouldNotContain($"{CliGrammar.Convert} options:", Case.Sensitive);
        run.Diagnostics.ShouldContain(
            "the engine cultures are",
            Case.Sensitive,
            "the row's own accepted set is the remedy, and the message already carries it.");
    }

    // ---- row 8: a known name set to the empty string is not an override ----------------------

    [Fact]
    public void Every_recognised_name_set_to_the_empty_string_is_not_an_override()
    {
        // The whole recognised set at once, in process: FS-12 §5's carve-out is "a variable that is
        // unset OR SET TO THE EMPTY STRING is not an override", and its reason — that on Windows
        // the two states are indistinguishable — is a platform fact rather than a property of a
        // limit, so it has to hold for every name §7 gives this binary (FS-10 OPEN-16).
        foreach (string name in CliEnvironment.Names)
        {
            CliEnvironment.Value(Host((name, string.Empty)), name).ShouldBeNull(
                $"{name} set to the empty string is how a host removes it.");
        }
    }

    [Theory]
    [InlineData("RENDLIO_TIMEOUT")]
    [InlineData("RENDLIO_MAX_MEMORY")]
    [InlineData(CliEnvironment.CultureVariable)]
    [InlineData(CliEnvironment.RecalculateVariable)]
    [InlineData(CliEnvironment.FontsDirVariable)]
    [InlineData(ResourceLimitRegistry.SandboxVariable)]
    [InlineData(CliEnvironment.NoColorVariable)]
    public void A_variable_cleared_to_the_empty_string_runs_as_though_it_were_unset(string variable)
    {
        using var cleared = new Scratch();
        using var unset = new Scratch();

        // The control arm is the fixture's environment with the variable *removed*, not the fixture's
        // environment as it stands: four of the seven rows below are ones the fixture itself sets, so
        // comparing against that would be asserting that clearing a variable leaves its old value in
        // force. The claim is the other one — cleared and absent are the same state.
        Dictionary<string, string?> blank = FixtureEnvironment((variable, string.Empty));
        Dictionary<string, string?> removed = FixtureEnvironment();
        removed[variable] = null;

        BinaryRun blanked = Spawn(cleared, FixtureArgv(cleared), blank);
        BinaryRun plain = Spawn(unset, FixtureArgv(unset), removed);

        blanked.ExitCode.ShouldBe(plain.ExitCode, blanked.Diagnostics);
        CanonicalOptions.ToJson(Options(cleared)).ShouldBe(CanonicalOptions.ToJson(Options(unset)));
    }

    // ---- row 9: NO_COLOR stays out of the echo ----------------------------------------------

    [Fact]
    public void No_color_is_recognised_and_enters_neither_the_echo_nor_the_run()
    {
        CliEnvironment.Names.ShouldContain(CliEnvironment.NoColorVariable);

        CliVerbosity.From(Parse(), Host((CliEnvironment.NoColorVariable, "1"))).Colour.ShouldBeFalse();
        CliVerbosity.From(Parse(), Host((CliEnvironment.NoColorVariable, "0"))).Colour.ShouldBeFalse(
            "the convention is that the variable's presence disables colour whatever it is set to; "
            + "a host that wants colour unsets it.");
        CliVerbosity.From(Parse(), CliRun.Host).Colour.ShouldBeTrue();

        // FS-10 §7.1 exclusion class 3 names NO_COLOR beside the three presentation flags: "how a
        // run narrates itself on stderr cannot change the document it writes", and a key here would
        // move the FS-07 §8.2 document ID of a --deterministic run.
        CanonicalOptions.Keys.ShouldNotContain("noColor");

        using var with = new Scratch();
        using var without = new Scratch();
        Spawn(with, FixtureArgv(with), FixtureEnvironment((CliEnvironment.NoColorVariable, "1")));
        Spawn(without, FixtureArgv(without), FixtureEnvironment());

        CanonicalOptions.ToJson(Options(with)).ShouldBe(CanonicalOptions.ToJson(Options(without)));
    }

    [Fact]
    public void The_license_variable_is_an_explicit_source_so_a_broken_one_refuses_the_run()
    {
        CliEnvironment.LicenseVariable.ShouldBe(
            LicenseProbe.EnvironmentVariable,
            "the recognised name and the FS-15 §4 item 2 probe read one string, so they cannot "
            + "come apart.");

        using var with = new Scratch();
        using var without = new Scratch();

        BinaryRun refused = Spawn(
            with,
            FixtureArgv(with),
            FixtureEnvironment((CliEnvironment.LicenseVariable, "not-a-licence")));
        BinaryRun plain = Spawn(without, FixtureArgv(without), FixtureEnvironment());

        // FS-15 §4 item 2 is an EXPLICIT source, so §5 step 9's asymmetry falls on this variable
        // exactly as it falls on --license: an Invalid outcome from one is "a hard error: W9002
        // error + exit 3 in the CLI", and §12 adds "no conversion attempted". The leniency that
        // degrades a broken licence to evaluation mode with W9003 is for §4 items 3–4, the files
        // nobody named.
        //
        // Both arms exit 3, and for unrelated reasons — this one before the input is opened, the
        // other because the input is not a workbook — so the exit codes are what this row must
        // NOT compare. What differs is the cause, and the two halves of it are observable: a
        // refusal writes no report, and the run that proceeds carries the licence outcome in one.
        refused.ExitCode.ShouldBe(InvalidUsage, refused.Diagnostics);
        refused.Diagnostics.ShouldContain(LicenseWarnings.ExplicitLicenceInvalid, Case.Sensitive);
        File.Exists(ReportPath(with)).ShouldBeFalse(
            "FS-15 §12: an invalid explicit licence attempts no conversion, so there is no run "
            + "for a report to describe.");

        plain.ExitCode.ShouldBe(InvalidUsage, plain.Diagnostics);

        string[] warnings = Warnings(without);
        warnings.ShouldContain(ParseWarnings.NotAZipArchive);
        warnings.ShouldContain(
            LicenseWarnings.NoLicenceFound,
            "with the variable unset the same command line reaches FS-15 §4 item 5 instead.");
        Options(without)[CanonicalOptions.LicenseModeKey]?.ToJsonString().ShouldBe("\"evaluation\"");
    }

    // ---- row 10: the path-list, and FS-10 OPEN-15's fallback ---------------------------------

    [Fact]
    public void The_fonts_dir_variable_is_split_on_the_hosts_path_separator()
    {
        CliEnvironment.PathListSeparator.ShouldBe(
            Path.PathSeparator,
            "FS-10 OPEN-15's documented fallback is the host's own PATH separator.");

        CliEnvironment.PathList(FontsDirVariable()).ShouldBe(FontDirectories);
        CliEnvironment.PathList(null).ShouldBeEmpty();
        CliEnvironment.PathList(string.Empty).ShouldBeEmpty();

        // Empty entries are dropped rather than carried: a trailing separator is how a path-list
        // gets composed by concatenation, and an empty entry names no directory at all — which is
        // the one value --fonts-dir itself refuses, because §7.1 would echo it as a directory this
        // run scanned.
        char separator = CliEnvironment.PathListSeparator;
        CliEnvironment.PathList($"a{separator}{separator}b{separator}").ShouldBe(["a", "b"]);
    }

    [Fact]
    public void The_fonts_dir_flag_replaces_the_variables_list_rather_than_extending_it()
    {
        // FS-06 §1 step 1 spells this row's precedence itself — "--fonts-dir (CLI) or
        // RENDLIO_FONTS_DIR (env; CLI flag wins)" — and "wins" is what FS-10 §7's flag > env means
        // everywhere else: the flag's value IS the effective value. Appending would make this the
        // one row a host could not override, only add to.
        Read(Host((CliEnvironment.FontsDirVariable, FontsDirVariable())))
            .FontsDirs.ShouldBe(FontDirectories);

        Read(
            Host((CliEnvironment.FontsDirVariable, FontsDirVariable())),
            CliGrammar.FontsDirOption,
            "flag-a",
            CliGrammar.FontsDirOption,
            "flag-b")
            .FontsDirs.ShouldBe(["flag-a", "flag-b"]);

        Read(CliRun.Host).FontsDirs.ShouldBeEmpty();
    }

    // ---- row 11: the FS-12 §16 deny-list reaches the environment halves ----------------------

    [Fact]
    public void The_deny_list_variables_this_front_checks_are_the_ones_FS12_section_16_names()
    {
        // The deny-list rows that are variables rather than flags, from the side that can see both.
        // A §16 row added for a new variable would otherwise be a security rule nothing enforces:
        // SandboxRefusal walks a list of its own, because a row of the deny-list is a string and
        // nothing about it says which kind it is.
        string[] variables =
        [
            .. SandboxPolicy.DenyList
                .Select(static row => row.Option)
                .Where(static option => !option.StartsWith('-'))
                .Distinct(StringComparer.Ordinal),
        ];

        SandboxRefusal.DeniedVariables.ShouldBe(variables, ignoreOrder: true);

        foreach (string variable in variables)
        {
            CliEnvironment.Names.ShouldContain(
                variable,
                $"FS-12 §16 denies {variable} and FS-10 §7 has to be the reason this binary can "
                + "read it at all.");
        }
    }

    [Theory]
    [InlineData(CliEnvironment.FontsDirVariable, "fonts", "RENDLIO_FONTS_DIR")]
    [InlineData(CliEnvironment.RecalculateVariable, SandboxPolicy.StrictV1, "RENDLIO_RECALCULATE=strict-v1")]
    public void A_denied_variable_is_refused_with_W8112_at_exit_3(
        string variable,
        string value,
        string named)
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            Argv(scratch),
            Environment((ResourceLimitRegistry.SandboxVariable, "1"), (variable, value)));

        // FS-12 §16's deny-list carries both spellings of each capability, and SandboxPolicy's own
        // remarks say why the variable is on it: "a host can reach a font directory without passing
        // an option — RENDLIO_FONTS_DIR is read from the environment (FS-06 §1 step 1) — and §12.4
        // admits no route to a non-bundled font under the sandbox".
        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(SecurityWarnings.SandboxOptionDisabled, Case.Sensitive);
        run.Diagnostics.ShouldContain($"Option '{named}' is disabled in sandbox mode", Case.Sensitive);
        run.Diagnostics.ShouldContain(SandboxRefusal.Remedy, Case.Sensitive);
    }

    [Fact]
    public void The_recalculate_variable_at_off_is_not_refused_by_the_sandbox()
    {
        // §16.3's row is value-scoped: `off` is the one M1 mode (FS-11 §3.8) and stays available,
        // so a sandboxed host that set the variable to it has asked for nothing the sandbox takes
        // away. Without this arm the row above would pass on a build that refused the variable
        // whatever it held.
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            Argv(scratch),
            Environment(
                (ResourceLimitRegistry.SandboxVariable, "1"),
                (CliEnvironment.RecalculateVariable, "off")));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldNotContain(SecurityWarnings.SandboxOptionDisabled, Case.Sensitive);
        Echoed(scratch, CanonicalOptions.SandboxKey).ShouldBe("true");
    }

    [Fact]
    public void A_variable_and_its_flag_are_two_refusals_because_they_are_two_deny_list_rows()
    {
        using var scratch = new Scratch();
        BinaryRun run = Spawn(
            scratch,
            [.. Argv(scratch), CliGrammar.FontsDirOption, "fonts"],
            Environment(
                (ResourceLimitRegistry.SandboxVariable, "1"),
                (CliEnvironment.FontsDirVariable, "more-fonts")));

        run.Diagnostics
            .Split('\n')
            .Count(static line => line.Contains(SecurityWarnings.SandboxOptionDisabled, StringComparison.Ordinal))
            .ShouldBe(
                2,
                "§16 refuses each option on its own, and the variable and the flag are two rows: a "
                + "host that fixed one and re-ran would meet the other.");
    }

    // ---- row 12: the licence outcome, and the hermeticity the canonical bytes rest on --------

    [Fact]
    public void The_canonical_bytes_are_read_off_a_run_that_discovered_no_licence()
    {
        using var scratch = new Scratch();

        // FS-15 §4 has four discovery inputs and any of them can move ExpectedEcho's licenseMode.
        // This row is that literal's precondition, one assertion per §4 step.
        FixtureArgv(scratch).ShouldNotContain(
            LicenseProbe.CommandLineOption,
            "§4 item 1: the fixture's invocation names no licence.");

        Dictionary<string, string?> environment = FixtureEnvironment();
        environment.ShouldContainKey(CliEnvironment.LicenseVariable);
        environment[CliEnvironment.LicenseVariable].ShouldBeNull(
            "§4 item 2: CliBinary reads a null as 'remove this name from the child', so the "
            + "variable is scrubbed rather than merely unset on the machine running the suite.");

        File.Exists(Path.Combine(scratch.Path, LicenseProbe.FileName)).ShouldBeFalse(
            "§4 item 3: Launch spawns in this run's own directory, which is empty.");
        File.Exists(
            Path.Combine(scratch.Home, LicenseProbe.HomeDirectoryName, LicenseProbe.FileName))
            .ShouldBeFalse("§4 item 4: the user profile directory the child is pointed at.");

        Spawn(scratch, FixtureArgv(scratch), environment);

        // And the outcome — which is the assertion that holds on BOTH platforms. Launch's remarks
        // record the measurement: the item 4 redirect is real on Unix and inert on Windows, where
        // the profile directory comes from the Win32 shell folder rather than %USERPROFILE%. So
        // what says no licence reached this run is the run's own verdict. W9001 is FS-15 §4 item
        // 5 — "discovery found nothing" — and it is what makes licenseMode "evaluation" a property
        // of the fixture rather than of the home directory the suite happened to run under.
        Warnings(scratch).ShouldContain(
            LicenseWarnings.NoLicenceFound,
            "a licence reached this run from one of FS-15 §4's four inputs, so ExpectedEcho's "
            + "licenseMode would be this machine's rather than the fixture's.");
        Options(scratch)[CanonicalOptions.LicenseModeKey]?.ToJsonString().ShouldBe("\"evaluation\"");
    }

    // ---- row 13: every command that reads any of the layer reads all of it -------------------

    [Fact]
    public void The_diagnose_echo_carries_every_environment_row_and_not_only_the_one_with_a_flag()
    {
        using var scratch = new Scratch();
        string reportPath = ReportPath(scratch);

        var run = CliRun.With(
            Host(
                (CliEnvironment.CultureVariable, "de-DE"),
                (CliEnvironment.FontsDirVariable, FontsDirVariable()),
                (CliEnvironment.RecalculateVariable, SandboxPolicy.StrictV1)),
            "sheets",
            CliGrammar.Diagnose,
            CliTestPaths.FixtureInput(Fixture),
            CliGrammar.ReportOption,
            reportPath);

        JsonObject echoed = Options(scratch);

        // FS-10 §7.1 decides membership "per option row, once … Membership is a property of the
        // row, not of the value", and settles the inert case outright: `--dpi` under `--format pdf`
        // enters anyway. So "a diagnose resolves no font and recalculates nothing" cannot make `[]`
        // and `off` its effective values while the host has set the variables — the three rows
        // below have to move together or the one report object states two different things about
        // what FS-10 §7 means.
        echoed[CanonicalOptions.CultureKey]?.ToJsonString().ShouldBe("\"de-DE\"", run.Diagnostics);
        echoed[CanonicalOptions.FontsDirsKey]?.ToJsonString()
            .ShouldBe("[\"fonts-a\",\"fonts-b\"]", run.Diagnostics);
        echoed[CanonicalOptions.RecalculateKey]?.ToJsonString()
            .ShouldBe($"\"{SandboxPolicy.StrictV1}\"", run.Diagnostics);

        // And the run is not refused for holding that value. FS-10 §2's "not available in this
        // build" and FS-11 §3.8's milestone rejection are both written about a *conversion* asking
        // for the strict-v1 engine; a diagnose is structure-only (FS-09 §5) and asks for nothing.
        // A refusal here would be a rule no FS states, in the command §3 exists to have people run
        // when something is already wrong.
        run.Diagnostics.ShouldNotContain("is not available in this build", Case.Sensitive);
    }

    [Fact]
    public void The_diagnose_echo_is_the_defaults_when_the_environment_holds_nothing()
    {
        // The control arm. Without it the row above would pass on a build that hard-coded those
        // three values, and it is also what says the three keys are present-and-default rather
        // than absent — FS-10 §7.1's fixed key set.
        using var scratch = new Scratch();

        CliRun.Of(
            "sheets",
            CliGrammar.Diagnose,
            CliTestPaths.FixtureInput(Fixture),
            CliGrammar.ReportOption,
            ReportPath(scratch));

        JsonObject echoed = Options(scratch);

        echoed[CanonicalOptions.CultureKey]?.ToJsonString().ShouldBe("\"en-US\"");
        echoed[CanonicalOptions.FontsDirsKey]?.ToJsonString().ShouldBe("[]");
        echoed[CanonicalOptions.RecalculateKey]?.ToJsonString().ShouldBe("\"off\"");
    }

    [Fact]
    public void The_diagnose_echo_carries_the_limit_variables_although_section_3_gives_it_no_flag()
    {
        using var set = new Scratch();
        using var control = new Scratch();

        BinaryRun run = Launch(
            set,
            DiagnoseArgv(set),
            Environment(("RENDLIO_TIMEOUT", "77"), ("RENDLIO_MAX_MEMORY", "8589934592")));

        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);

        // The observation the three rows above rest on, asserted rather than measured once and
        // written down. FS-10 §3 gives `diagnose` exactly two option rows — `--report` and
        // `--culture` — so neither of these variables has a flag on this command line to arrive
        // through, and both reach the echo anyway because `host.Limits()` resolves the FS-12 §5
        // registry for whichever command asks. That is what makes carrying `fontsDirs` and
        // `recalculate` the consistent reading of §7.1 rather than a rule invented for this front:
        // two §7 variables were already in this report object with no §3 flag behind them. A build
        // that stopped resolving limits here would take that argument away without reddening
        // anything else in the tree — every other echo assertion of these two keys is a `convert`.
        Echoed(set, CanonicalOptions.TimeoutSecondsKey).ShouldBe("77", run.Diagnostics);
        Echoed(set, CanonicalOptions.MaxMemoryBytesKey).ShouldBe("8589934592", run.Diagnostics);

        // The control arm, so the row above is about the variables winning rather than about the
        // two keys holding those values however the run was configured.
        Launch(control, DiagnoseArgv(control), Environment());

        Echoed(control, CanonicalOptions.TimeoutSecondsKey).ShouldBe(
            "300",
            "FS-10 §7.1's own worked example carries 300, and a diagnose has no --timeout to move it.");
        Options(control)[CanonicalOptions.MaxMemoryBytesKey].ShouldBeNull(
            "FS-10 OPEN-3's ruling is that an unset RENDLIO_MAX_MEMORY is no cap at all, and §7.1 "
            + "rule 4 writes 'not in force' as an explicit null rather than as a number.");
    }

    [Fact]
    public void The_diagnose_echo_carries_every_section_7_1_key_as_the_convert_echo_does()
    {
        using var scratch = new Scratch();

        Launch(scratch, DiagnoseArgv(scratch), FixtureEnvironment());

        // §7.1 decides membership "per option row, once, here — never per run", and `DiagnoseCommand`
        // is the second place in the tree that builds one of these objects: it assembles its own
        // ConvertOptions rather than sharing ConvertCommand's, which is exactly where a row can go
        // missing — it is where `fontsDirs` and `recalculate` were missing. A form that is "one
        // definition, two consumers" needs both consumers asserted, and the convert side of this
        // claim is Every_section_7_1_key_is_present_including_the_ones_left_at_their_defaults.
        //
        // The key set rather than the bytes: FS-10 §3 gives `diagnose` no `--reference-date`, so its
        // `referenceDate` is the host's own day (FS-10 §2's "today UTC") and a byte-exact literal
        // here would assert the date the suite ran on.
        Options(scratch).Select(static property => property.Key).ShouldBe(
            CanonicalOptions.Keys,
            "FS-10 §7.1's key set is fixed for every form, so a key this command omits is a defect "
            + "rather than a default — whichever command wrote the report.");
    }

    [Theory]
    [InlineData(CliEnvironment.FontsDirVariable, "fonts", "RENDLIO_FONTS_DIR")]
    [InlineData(CliEnvironment.RecalculateVariable, SandboxPolicy.StrictV1, "RENDLIO_RECALCULATE=strict-v1")]
    public void A_sandboxed_diagnose_refuses_the_denied_variables_its_echo_would_otherwise_carry(
        string variable,
        string value,
        string named)
    {
        using var scratch = new Scratch();
        BinaryRun run = Launch(
            scratch,
            [
                "sheets",
                CliGrammar.Diagnose,
                CliTestPaths.FixtureInput(Fixture),
                CliGrammar.ReportOption,
                ReportPath(scratch),
            ],
            Environment((ResourceLimitRegistry.SandboxVariable, "1"), (variable, value)));

        // The other half of the row above. Once a diagnose's echo carries these two rows, a
        // sandboxed diagnose that did not refuse them would write a report saying the run used a
        // capability FS-12 §12.4 admits no route to — so the deny-list has to reach this command
        // as well, and §3's two option rows are not on it, which is why only the environment can
        // trip it here.
        run.ExitCode.ShouldBe(InvalidUsage, run.Diagnostics);
        run.Diagnostics.ShouldContain(SecurityWarnings.SandboxOptionDisabled, Case.Sensitive);
        run.Diagnostics.ShouldContain($"Option '{named}' is disabled in sandbox mode", Case.Sensitive);

        File.Exists(ReportPath(scratch)).ShouldBeFalse(
            "the run was refused before the input was opened, so there is no conversion for a "
            + "report to describe.");
    }

    [Fact]
    public void Fonts_list_validates_the_whole_environment_and_not_only_the_row_it_spends()
    {
        // FS-10 §7's set is validated by whichever command reads any of it —
        // ConvertOptionsReader's "a variable the host set wrong is wrong for every invocation".
        // `fonts list` reads RENDLIO_FONTS_DIR, so RENDLIO_CULTURE has to refuse it too: a table
        // printed at exit 0 under a variable the operator's next conversion will refuse is the
        // one answer FS-10 §3's support purpose cannot afford to give.
        var refused = CliRun.With(
            Host((CliEnvironment.CultureVariable, "xx-XX")),
            "sheets",
            CliGrammar.Fonts,
            CliGrammar.ListSubcommand);

        refused.ExitCode.ShouldBe(InvalidUsage, refused.Diagnostics);
        refused.Diagnostics.ShouldContain(CliEnvironment.CultureVariable, Case.Sensitive);

        // The control arm: an admissible value leaves the command doing its job, so the row above
        // is about the value rather than about the variable being set at all.
        CliRun.With(
            Host((CliEnvironment.CultureVariable, "de-DE")),
            "sheets",
            CliGrammar.Fonts,
            CliGrammar.ListSubcommand)
            .ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Fonts_list_still_scans_the_directories_the_variable_names()
    {
        // The half the validation above must not have cost: the variable still reaches the table,
        // which is the reason this command reads it at all (FS-06 §1 step 1, FS-10 §3's "run it
        // and paste the output").
        var listed = CliRun.With(
            Host((CliEnvironment.FontsDirVariable, FontsDirVariable())),
            "sheets",
            CliGrammar.Fonts,
            CliGrammar.ListSubcommand);

        listed.ExitCode.ShouldBe(0, listed.Diagnostics);
        foreach (string directory in FontDirectories)
        {
            listed.Diagnostics.ShouldContain(directory, Case.Sensitive);
        }
    }

    // ---- the fixture README, held against this file ------------------------------------------

    [Fact]
    public void The_assertions_this_readme_names_are_all_real_test_methods()
    {
        // ConvertDeterminismLimitsTests' guard, for this fixture's README: a name in the
        // §Assertions list that no longer resolves is a silent zero for the next reader who greps
        // it rather than a failure.
        string[] named =
        [
            .. Section(ReadmeText(), "## Assertions")
                .Split('`')

                // Odd indices are the backticked spans: `a `x` b `y` c` splits to [a, x, b, y, c].
                .Where(static (span, index) => index % 2 == 1)
                .Where(static span => MethodName().IsMatch(span))
                .Distinct(StringComparer.Ordinal),
        ];

        named.Length.ShouldBeGreaterThan(
            15,
            "the §Assertions section names every row's tests; a handful would mean the extraction "
            + "stopped matching rather than that the list shrank.");

        string[] declared =
        [
            .. Declarations().Matches(File.ReadAllText(ThisFile(), Encoding.UTF8))
                .Select(static match => match.Groups[1].Value),
        ];

        string[] missing = [.. named.Where(name => !declared.Contains(name, StringComparer.Ordinal))];

        missing.ShouldBeEmpty(
            $"spec/fixtures/{Fixture}/README.md §Assertions names {missing.Length} method(s) this "
            + $"file does not declare: {string.Join(", ", missing)}.");
    }

    [Fact]
    public void The_readme_names_the_variables_this_fixture_actually_exercises()
    {
        string readme = ReadmeText();

        foreach (string variable in CliEnvironment.Names.Where(static name =>
            !name.StartsWith("RENDLIO_MAX_", StringComparison.Ordinal)
            || string.Equals(name, "RENDLIO_MAX_MEMORY", StringComparison.Ordinal)))
        {
            readme.ShouldContain(
                variable,
                Case.Sensitive,
                "this fixture's subject is FS-10 §7's variable set, so a name the set carries and "
                + "the README does not mention is a row nobody wrote down.");
        }
    }

    [Fact]
    public void The_FS10_rows_this_fixture_pins_the_fallback_of_are_readable_text()
    {
        string fs10 = File.ReadAllText(
            Path.Combine(CliTestPaths.Root, "docs", "FS", "FS-10-cli.md"),
            Encoding.UTF8);

        // OPEN-15 and OPEN-16 are this fixture's own subject — its README §Open decisions names
        // both — and OPEN-15 argues its ruling from a Windows path written inline: "':' cannot
        // express a Windows path, because `C:\fonts` splits into `C` and `fonts`". Written through
        // a route that expands backslash escapes, that example reaches the file as `C:` + U+000C +
        // `onts`, and the row then argues from a path that is not one.
        //
        // Nothing else in the tree catches it. The format gate reads only files a project contains,
        // so no markdown at all; and a token census over the prose matches either way, because the
        // byte occupies no columns and greps as a word boundary. FS text IS the requirement
        // (CONTRIBUTING.md), so a character a reader cannot see is a requirement nobody can check.
        char[] control =
        [
            .. fs10.Where(static character =>
                char.IsControl(character) && character is not ('\n' or '\r' or '\t')),
        ];

        control.ShouldBeEmpty(
            $"docs/FS/FS-10-cli.md carries {control.Length} raw control character(s): "
            + string.Join(", ", control.Select(static character => $"U+{(int)character:X4}"))
            + ".");
    }

    // ---- helpers -----------------------------------------------------------------------------

    /// <summary>A backticked span that looks like an xUnit method name: PascalCase with underscores.</summary>
    /// <remarks>
    /// The lookahead is <c>ConvertDeterminismLimitsTests</c>' and is load-bearing for the same
    /// reason: without it <c>RENDLIO_MAX_MEMORY</c> matches, and this README cannot name the
    /// variables it is about without failing the guard.
    /// </remarks>
    [GeneratedRegex(@"^(?=[A-Za-z0-9_]*[a-z])[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$")]
    private static partial Regex MethodName();

    /// <summary>Every backticked span of a markdown paragraph.</summary>
    [GeneratedRegex(@"`([^`\n]+)`")]
    private static partial Regex Backticked();

    /// <summary>Every <c>public void Name(</c> this file declares.</summary>
    [GeneratedRegex(@"public\s+void\s+([A-Za-z0-9_]+)\s*\(")]
    private static partial Regex Declarations();

    /// <summary>One <c>## </c> section of a markdown file, without its heading.</summary>
    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no '{heading}' heading in the fixture README.");

        start += heading.Length;
        int end = markdown.IndexOf("\n## ", start, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }

    private static string ThisFile() => Path.Combine(
        CliTestPaths.Root,
        "tests",
        "Rendlio.Cli.Tests",
        "CliOptionsEchoFixtureTests.cs");

    private static string ReadmeText() => File.ReadAllText(
        Path.Combine(
            CliTestPaths.Root,
            "spec",
            "fixtures",
            Fixture.Replace('/', Path.DirectorySeparatorChar),
            "README.md"),
        Encoding.UTF8);

    /// <summary>Every committed source of the CLI project, by file name and text.</summary>
    private static (string Name, string Text)[] CliSources() =>
    [
        .. Sources(Path.Combine(CliTestPaths.Root, "src", "Rendlio.Cli"))
            .Select(static file => (Path.GetFileName(file), File.ReadAllText(file, Encoding.UTF8))),
    ];

    /// <summary>The files carrying any of the given source shapes, ordinal-ascending by name.</summary>
    private static string[] Carrying((string Name, string Text)[] sources, params string[] shapes) =>
    [
        .. sources
            .Where(source => shapes.Any(
                shape => source.Text.Contains(shape, StringComparison.Ordinal)))
            .Select(static source => source.Name)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>A project's committed C#, without the two build trees the compiler writes into.</summary>
    private static IEnumerable<string> Sources(string project) => Directory
        .EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
        .Where(static file =>
            !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
            && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The backticked environment-variable names of FS-10 §7's own paragraph, §7.1 excluded.
    /// </summary>
    /// <remarks>
    /// §7.1 is part of §7's body and mentions most of the same names in a different role — as rows
    /// of the canonical form rather than as the recognised set — so the census above reads the
    /// paragraph that makes the claim rather than the section that follows it.
    /// </remarks>
    private static IReadOnlyList<string> Fs10Variables()
    {
        string section = CliTestPaths.Fs10Section(7);
        int subsection = section.IndexOf("### 7.1", StringComparison.Ordinal);
        string paragraph = subsection < 0 ? section : section[..subsection];

        // The prefix itself, which §7's last sentence quotes — "Unrecognised `RENDLIO_*` names are
        // ignored (FS-00 §2)". It is the namespace rather than a recognised name, and dropping it
        // silently would hide the sentence going missing, so the sentence is asserted instead.
        paragraph.ShouldContain(
            "Unrecognised `RENDLIO_*` names are ignored",
            Case.Sensitive,
            "the ignore-unknown half of FS-00 §2 is what makes §7's list exhaustive rather than "
            + "merely current, and it ships inside binaries that cannot be amended afterwards.");

        return
        [
            .. Backticked().Matches(paragraph)
                .Select(static match => match.Groups[1].Value)
                .Where(static token =>
                    token.StartsWith("RENDLIO_", StringComparison.Ordinal)
                    || string.Equals(token, CliEnvironment.NoColorVariable, StringComparison.Ordinal))
                .Where(static token => !string.Equals(token, "RENDLIO_*", StringComparison.Ordinal))

                // §7 writes the sandbox row as `RENDLIO_SANDBOX=1`, which names the variable and
                // the one value that turns the mode on. The name is what a recognised set holds.
                .Select(static token => token.Split('=')[0])
                .Distinct(StringComparer.Ordinal),
        ];
    }

    /// <summary>The value <c>RENDLIO_FONTS_DIR</c> carries: two names, host-separated.</summary>
    private static string FontsDirVariable() =>
        string.Join(CliEnvironment.PathListSeparator, FontDirectories);

    /// <summary>A host whose environment holds the stated variables and nothing else.</summary>
    private static CliHost Host(params (string Name, string Value)[] variables) =>
        CliRun.Host with
        {
            Environment = name => variables
                .Where(variable => string.Equals(variable.Name, name, StringComparison.Ordinal))
                .Select(static variable => variable.Value)
                .FirstOrDefault(),
        };

    /// <summary>A <c>convert</c> command line that matched the grammar, read against a host.</summary>
    private static ConvertOptions Read(CliHost host, params string[] options)
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            ["in.xlsx", CliGrammar.ShortOutputOption, "out.pdf", .. options],
            out ParsedCommandLine? commandLine,
            out UsageError? parse).ShouldBeTrue(parse?.Message);

        ConvertOptionsReader.TryRead(
            commandLine!,
            host,
            out ConvertOptions? read,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return read!;
    }

    /// <summary>A parsed <c>convert</c> command line with no options, for the rows that need one.</summary>
    private static ParsedCommandLine Parse()
    {
        CommandLineParser.TryParse(
            CliGrammar.Convert,
            CliGrammar.ConvertOptionTable,
            ["in.xlsx", CliGrammar.ShortOutputOption, "out.pdf"],
            out ParsedCommandLine? commandLine,
            out UsageError? error).ShouldBeTrue(error?.Message);

        return commandLine!;
    }

    /// <summary>The smallest convert invocation that writes a report: input, output, destination.</summary>
    private static string[] Argv(Scratch scratch) =>
    [
        "sheets",
        CliGrammar.Convert,
        CliTestPaths.FixtureInput(Fixture),
        CliGrammar.ShortOutputOption,
        Path.Combine(scratch.Path, "out.pdf"),
        CliGrammar.ReportOption,
        ReportPath(scratch),
    ];

    /// <summary>The smallest diagnose invocation that writes a report: input and destination.</summary>
    /// <remarks>
    /// FS-10 §3 gives this command two option rows, and neither is one of the flags
    /// <see cref="FixtureArgv"/> spends — so every §7 value in the report it writes arrived from the
    /// environment or is a default, which is what the rows using it are about.
    /// </remarks>
    private static string[] DiagnoseArgv(Scratch scratch) =>
    [
        "sheets",
        CliGrammar.Diagnose,
        CliTestPaths.FixtureInput(Fixture),
        CliGrammar.ReportOption,
        ReportPath(scratch),
    ];

    /// <summary>
    /// The fixture's own invocation: many flags set, several rows left at their defaults.
    /// </summary>
    /// <remarks>
    /// One of each exclusion class is in here on purpose — the output path (class 1), the report
    /// destination (class 2) and <c>--quiet</c> (class 3) — so that <see cref="ExpectedEcho"/> is a
    /// statement about what §7.1 keeps out as well as what it lets in.
    /// </remarks>
    private static string[] FixtureArgv(Scratch scratch) =>
    [
        .. Argv(scratch),
        "--format", "pdfa",
        "--pages", "1-2,4",
        "--sheets", "Summary,Q&A",

        // Two occurrences, because `ranges` is the one row of §7.1 echoed AS TYPED and IN ORDER —
        // FS-03 §4.1 reads a union's order — so a single occurrence could not tell an echo that
        // preserves the order from one that happens to have nothing to reorder. They also carry
        // both spellings §4.6's grammar admits, absolute and relative, which a normalising echo
        // would collapse, and the second re-uses the ampersand sheet name so that §7.1 rule 2's
        // escape set is pinned on a second row rather than on one.
        CliGrammar.RangeOption, "Summary!$A$1:$H$40",
        CliGrammar.RangeOption, "Q&A!A1:D200",
        "--dpi", "200",
        "--png-pattern", "p{page}.png",
        "--title", "Quarterly report",
        "--deterministic",
        "--reference-date", ReferenceDate,
        "--timeout", "60",
        CliGrammar.QuietOption,
    ];

    /// <summary>
    /// The variables the fixture's invocation runs under, plus any the row adds.
    /// </summary>
    /// <remarks>
    /// Three shapes at once: one variable a flag then beats (<c>RENDLIO_TIMEOUT</c> under
    /// <c>--timeout 60</c>), three that beat their defaults because no flag names them, and — in
    /// the rows that pass one — a name FS-10 §7 does not list at all.
    /// </remarks>
    private static Dictionary<string, string?> FixtureEnvironment(
        params (string Name, string Value)[] extra) =>
        Environment(
        [
            ("RENDLIO_TIMEOUT", "99"),
            (CliEnvironment.CultureVariable, "de-DE"),
            ("RENDLIO_MAX_MEMORY", "8589934592"),
            (CliEnvironment.FontsDirVariable, FontsDirVariable()),
            .. extra,
        ]);

    /// <summary>
    /// A child environment scrubbed of every name FS-10 §7 recognises, with the stated ones set.
    /// </summary>
    /// <remarks>
    /// <see cref="CliBinary.Spawn"/> hands the child this process's block plus these entries, so
    /// the scrub is what keeps a variable exported on the machine running the suite from becoming
    /// an unrecorded arm of every row here. It is <c>CliEnvironment.Names</c> and not a hand-written
    /// list precisely so that a name added to §7 is scrubbed in the same edit.
    /// </remarks>
    private static Dictionary<string, string?> Environment(
        params (string Name, string Value)[] variables)
    {
        Dictionary<string, string?> environment = new(StringComparer.Ordinal);

        foreach (string name in CliEnvironment.Names)
        {
            environment[name] = null;
        }

        foreach ((string name, string value) in variables)
        {
            environment[name] = value;
        }

        return environment;
    }

    /// <summary>
    /// One run of the binary with every FS-15 §4 discovery input neutralised.
    /// </summary>
    /// <param name="scratch">The run's directories.</param>
    /// <param name="args">The command line, without the executable name.</param>
    /// <param name="environment">The row's own variables, over the FS-10 §7 scrub.</param>
    /// <returns>The run.</returns>
    private static BinaryRun Launch(
        Scratch scratch,
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string?> environment) =>
        CliBinary.Spawn(
            args,
            new Dictionary<string, string?>(environment, StringComparer.Ordinal)
            {
                [HomeVariable] = scratch.Home,
                [UserProfileVariable] = scratch.Home,
            },
            workingDirectory: scratch.Path);

    private static BinaryRun Spawn(
        Scratch scratch,
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string?> environment)
    {
        BinaryRun run = Launch(scratch, args, environment);

        run.StandardOutput.ShouldBeEmpty(
            "FS-10 §1 reserves stdout for document bytes under '-o -', and none of these "
            + "invocations writes a document.");

        File.Exists(Path.Combine(scratch.Path, "out.pdf")).ShouldBeFalse(
            "this fixture's input is 79 bytes of ASCII prose, so FS-01 §1.1's sniff ends every run "
            + "here at W1001 and FS-10 §4's exit-3 row writes nothing — anything at the output path "
            + "is a partial nobody deleted (FS-12 §10). The reason is the input's and not the "
            + "build's: `convert` writes documents as of RE-992.");

        return run;
    }

    private static string ReportPath(Scratch scratch) => Path.Combine(scratch.Path, "report.json");

    /// <summary>One key of the echo, as the JSON text the report carries for it.</summary>
    private static string Echoed(Scratch scratch, string key)
    {
        JsonNode? value = Options(scratch)[key];
        Assert.True(
            value is not null,
            $"the echo carries no '{key}'. FS-10 §7.1's key set is fixed, so a missing key is a "
            + "defect rather than a default.");

        return value!.ToJsonString();
    }

    /// <summary>The report a run wrote.</summary>
    private static JsonObject ReportJson(Scratch scratch)
    {
        string path = ReportPath(scratch);
        File.Exists(path).ShouldBeTrue(
            $"no report at '{path}': the run has to reach a terminal condition for FS-09 to "
            + "describe it, which is why this fixture's input is not a workbook.");

        return JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
    }

    /// <summary>The <c>options</c> block of the report a run wrote.</summary>
    private static JsonObject Options(Scratch scratch) => ReportJson(scratch)["options"]!.AsObject();

    /// <summary>The warning codes the report a run wrote carries.</summary>
    private static string[] Warnings(Scratch scratch) =>
    [
        .. ReportJson(scratch)["warnings"]!.AsArray()
            .Select(static entry => entry!["code"]!.GetValue<string>()),
    ];

    /// <summary>
    /// A run's stderr with its own scratch directory elided, so two runs in two directories can be
    /// compared as text.
    /// </summary>
    /// <remarks>
    /// The FS-10 §4 footer names the report the run wrote, and every row here writes to a directory
    /// of its own — so the one difference between two otherwise identical runs is a path that is
    /// different by construction. Eliding it is what keeps
    /// <see cref="An_unrecognised_rendlio_variable_changes_nothing_about_the_run"/> a claim about
    /// the variable rather than about the temp directory each process was handed.
    /// </remarks>
    private static string Narration(BinaryRun run, Scratch scratch) =>
        run.Diagnostics.Replace(scratch.Path, "<scratch>", StringComparison.Ordinal);

    /// <summary>A directory of its own, so "nothing was written" is a statement about all of it.</summary>
    private sealed class Scratch : IDisposable
    {
        internal Scratch()
        {
            Directory.CreateDirectory(Home);
        }

        /// <summary>
        /// The run's own directory: its output path, its report, and the working directory it is
        /// spawned in — FS-15 §4 item 3's probe target.
        /// </summary>
        internal string Path { get; } =
            Directory.CreateTempSubdirectory("rendlio-options-echo-").FullName;

        /// <summary>
        /// The user profile directory the child is pointed at — FS-15 §4 item 4's probe target.
        /// </summary>
        /// <remarks>
        /// A directory of its own rather than <see cref="Path"/> itself, so that "no
        /// <c>.rendlio/</c> under the home" and "no <c>Rendlio.Sheets.license</c> in the working
        /// directory" stay two assertions about two places, as §4 makes them two probes.
        /// </remarks>
        internal string Home => System.IO.Path.Combine(Path, "home");

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
