using System.Globalization;
using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The parts of the FS-12 §16 sandbox contract <see cref="SandboxPolicyTests"/> does not reach.
/// That class pins the deny-list against itself, which is what §16.4 asks for; these tests pin
/// it against the FS modules that own the options, against the shape a row added later has to
/// have, and against the three properties a security refusal has to keep whatever the host
/// machine is doing — it is deterministic, it does not read the ambient culture, and it happens
/// before the container is parsed.
/// </summary>
public sealed class SandboxPolicyContractTests
{
    private const string Fs06 = "docs/FS/FS-06-fonts-text.md";
    private const string Fs10 = "docs/FS/FS-10-cli.md";
    private const string Fs11 = "docs/FS/FS-11-recalculation.md";
    private const string Fs12 = "docs/FS/FS-12-security-hostile-files.md";

    [Fact]
    public void Every_denied_option_is_an_option_the_owning_FS_module_defines()
    {
        // The deny-list is pinned to itself by SandboxPolicyTests, so on its own a row typed
        // `--font-dir` — or a row for an option FS-10 later renames — would stay green while
        // silently guarding nothing. FS-10 §2 is the option table and §7 the environment list;
        // between them they spell every row of this table.
        string cli = Doc(Fs10);
        string fonts = Doc(Fs06);

        foreach (SandboxDenial row in SandboxPolicy.DenyList)
        {
            bool defined = cli.Contains("`" + row.Option + "`", StringComparison.Ordinal)
                || fonts.Contains("`" + row.Option + "`", StringComparison.Ordinal);

            defined.ShouldBeTrue(
                $"deny-list row '{row.Option}' is spelled in neither {Fs10} nor {Fs06} — "
                + "either the row is a typo or the option was renamed without the deny-list following");
        }
    }

    [Fact]
    public void The_one_denied_value_is_the_value_its_own_FS_module_defines()
    {
        // Same argument one level down: `strict-v1` is FS-11 §3.8's spelling, and a sandbox that
        // refused some other string would refuse nothing at all.
        string quoted = "`" + SandboxPolicy.StrictV1 + "`";

        Doc(Fs11).ShouldContain(quoted);
        Doc(Fs10).ShouldContain(quoted);

        foreach (SandboxDenial row in SandboxPolicy.DenyList.Where(static r => r.DeniedValue is not null))
        {
            row.DeniedValue.ShouldBe(SandboxPolicy.StrictV1, row.Option);
        }
    }

    [Fact]
    public void FS12_section_16_still_names_every_obligation_the_deny_list_carries()
    {
        // The pairing in the other direction. If §16 is edited to drop an item, the code that
        // implements it has to be part of that edit rather than left behind as a row nothing
        // asks for any more.
        string section = Section(Doc(Fs12), "## 16. Sandbox mode");

        section.ShouldContain("Read once at process start");
        section.ShouldContain("fonts-dir");
        section.ShouldContain("system font enumeration");
        section.ShouldContain("`--recalculate=strict-v1`");
        section.ShouldContain("deny-list is in code next to the flag");
        section.ShouldContain("W8112");
        section.ShouldContain("exit 3");
        section.ShouldContain("timeout 60 s");
    }

    [Fact]
    public void Each_of_the_three_option_obligations_has_at_least_one_row()
    {
        // §16 items 1-3. Asserted as coverage rather than as an exact set: a row *added* is
        // already caught by SandboxPolicyTests.The_deny_list_is_the_FS12_section_16_table, and
        // §16.4 exists precisely so a network-adjacent row can be added later; a row *deleted*
        // is what nothing else would notice.
        SandboxDenialReason[] required =
        [
            SandboxDenialReason.UserFontDirectory,
            SandboxDenialReason.SystemFonts,
            SandboxDenialReason.RecalculationEngine,
        ];

        foreach (SandboxDenialReason reason in required)
        {
            SandboxPolicy.DenyList.ShouldContain(row => row.Reason == reason, reason.ToString());
        }
    }

    [Fact]
    public void Every_row_is_spelled_as_a_flag_or_as_an_environment_variable_and_as_nothing_else()
    {
        // Validate compares ordinally against whatever is in this column, so a row carrying a
        // stray space, a single dash or a lower-case environment name is a row that can never
        // match the canonical spelling a caller resolves — a deny-list entry that denies nothing.
        foreach (SandboxDenial row in SandboxPolicy.DenyList)
        {
            row.Option.ShouldNotBeNullOrWhiteSpace();
            row.Option.Trim().ShouldBe(row.Option, row.Option);

            if (row.DeniedValue is not null)
            {
                row.DeniedValue.ShouldNotBeNullOrEmpty();
                row.DeniedValue.Trim().ShouldBe(row.DeniedValue, row.Option);
            }

            if (row.Option.StartsWith("--", StringComparison.Ordinal))
            {
                IsCliFlag(row.Option).ShouldBeTrue(row.Option);
            }
            else
            {
                IsEnvironmentVariable(row.Option).ShouldBeTrue(row.Option);
            }
        }
    }

    [Fact]
    public void No_row_is_listed_twice_and_no_blanket_row_shadows_a_value_scoped_one()
    {
        // A second row for an option already denied outright is dead code; a *blanket* row added
        // beside `--recalculate=strict-v1` would be worse than dead — it would refuse
        // `--recalculate=off`, the only M1 mode, and so refuse every sandboxed conversion.
        SandboxPolicy.DenyList.Select(static row => row.Denied).ShouldBeUnique();

        foreach (SandboxDenial row in SandboxPolicy.DenyList.Where(static r => r.DeniedValue is not null))
        {
            SandboxPolicy.DenyList.ShouldNotContain(
                other => other.DeniedValue == null
                    && string.Equals(other.Option, row.Option, StringComparison.Ordinal),
                row.Denied);
        }
    }

    [Fact]
    public void A_refusal_is_the_same_fault_and_the_same_report_bytes_every_time()
    {
        // FS-00 §3 R4: the report is an output, so two runs of one refusal have to serialise
        // identically. Nothing else asserts that about the W8112 path.
        GuardFault first = SandboxPolicy.On.Validate("--fonts-dir", "/tmp/fonts").ShouldNotBeNull();
        GuardFault again = SandboxPolicy.FromEnvironment(Sandbox(SandboxPolicy.EnabledValue))
            .Validate("--fonts-dir", "/tmp/fonts")
            .ShouldNotBeNull();

        // Field-wise and through the report, not `again.ShouldBe(first)`: GuardFault is a record
        // whose MessageArgs is an IReadOnlyList, so its generated equality compares that member
        // by reference and two structurally identical faults are never ==.
        (again.Code, again.Severity, again.Terminal, again.ExitCode)
            .ShouldBe((first.Code, first.Severity, first.Terminal, first.ExitCode));
        again.Format(SecurityWarnings.Messages).ShouldBe(first.Format(SecurityWarnings.Messages));

        CompatibilityReportSerializer.ToJson(Refuse(again))
            .ShouldBe(CompatibilityReportSerializer.ToJson(Refuse(first)));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public void The_flag_the_deny_list_and_the_message_ignore_the_ambient_culture(string culture)
    {
        // tr-TR is the one that matters: an ignore-case comparison would fold `DIR` and `dir`
        // through the dotless-i rule and stop agreeing with itself across machines. de-DE and
        // ar-SA come along because the W8112 text must read the same on all three (FS-09 §6).
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            string invariant = SandboxPolicy.On
                .Validate("--recalculate", SandboxPolicy.StrictV1)
                .ShouldNotBeNull()
                .Format(SecurityWarnings.Messages);

            CultureInfo.CurrentCulture = new CultureInfo(culture);

            SandboxPolicy.FromEnvironment(Sandbox(SandboxPolicy.EnabledValue)).IsEnabled.ShouldBeTrue(culture);
            SandboxPolicy.FromEnvironment(Sandbox("I")).IsEnabled.ShouldBeFalse(culture);

            SandboxPolicy.On.Validate("--fonts-dir", "/fonts").ShouldNotBeNull(culture);
            SandboxPolicy.On.Validate("RENDLIO_FONTS_DIR", "/fonts").ShouldNotBeNull(culture);

            // Near misses stay near misses: nothing is denied for looking similar in a casing
            // rule this table never consults.
            SandboxPolicy.On.Validate("--FONTS-DIR", "/fonts").ShouldBeNull(culture);
            SandboxPolicy.On.Validate("rendlio_fonts_dir", "/fonts").ShouldBeNull(culture);

            SandboxPolicy.On.Validate("--recalculate", SandboxPolicy.StrictV1)
                .ShouldNotBeNull(culture)
                .Format(SecurityWarnings.Messages)
                .ShouldBe(invariant, culture);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("STRICT-V1")]
    [InlineData("Strict-V1")]
    [InlineData("strict_v1")]
    [InlineData(" strict-v1")]
    [InlineData("strict-v1 ")]
    public void A_variant_spelling_of_strict_v1_is_a_usage_error_and_not_a_sandbox_refusal(string value)
    {
        // The deny-list matches the value ordinally, which is only safe while FS-11 §3.8 accepts
        // `off` and `strict-v1` *exactly* — an option parser that started folding case or
        // trimming would hand `STRICT-V1` straight past this table and into the external engine
        // the sandbox exists to keep out. If that ever changes, this test is the alarm: it is a
        // statement about the coupling, not a preference for letting these through.
        SandboxPolicy.On.Validate("--recalculate", value).ShouldBeNull(value);
        SandboxPolicy.On.Validate("RENDLIO_RECALCULATE", value).ShouldBeNull(value);
    }

    [Fact]
    public void An_option_refusal_stops_the_run_before_a_hostile_container_is_parsed()
    {
        // §16's ordering: the refusal precedes the conversion. The container here is the
        // zip-slip fixture, so the run that was skipped is a run that would have failed on the
        // traversal — the absence of W8005 is the short circuit, not a harmless input.
        byte[] hostile = File.ReadAllBytes(RepoPaths.FixtureInput(HostileFileFactory.ZipSlip));
        GuardFault refusal = SandboxPolicy.On.Validate("--fonts-dir", "/tmp/fonts").ShouldNotBeNull();

        CompatibilityReport report = Refuse(refusal, hostile);

        report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(SecurityWarnings.SandboxOptionDisabled);
        report.Result.ExitCode.ShouldBe(3);
        report.Result.Status.ShouldBe(ReportStatus.InvalidInput);

        GuardedRun.Walk(hostile).WarningCode.ShouldBe(SecurityWarnings.InvalidPartName);
    }

    [Fact]
    public void Resolving_the_limits_reads_the_sandbox_flag_exactly_once()
    {
        // §16 reads the flag once. The limits registry and the deny-list now share one reader,
        // and a resolution that consulted it twice would be one edit away from consulting two
        // different values.
        List<string> reads = [];

        ResourceLimits.FromEnvironment(Reading(reads)).Timeout.ShouldBe(TimeSpan.FromSeconds(60));

        reads.Count(static name =>
                string.Equals(name, ResourceLimitRegistry.SandboxVariable, StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public void The_process_policy_is_the_policy_of_the_process_environment()
    {
        // SandboxPolicyTests pins that Current is memoised and is one of On/Off, which a
        // hard-wired `=> Off` would also satisfy. This pins that it came from the variable:
        // FromEnvironment hands back the singletons, so reference equality can only hold if
        // Current read RENDLIO_SANDBOX and read it the same way.
        //
        // Its reach depends on the environment it runs in, and honestly so: `=> Off` is caught
        // only on a host with RENDLIO_SANDBOX=1 set, `=> On` only on a host without it. Setting
        // the variable here is not an option — the flag is read once per process and other tests
        // in this assembly read it too. The unconditional version of this assertion needs a child
        // process, which arrives with the FS-10 CLI the deny-list is not wired into yet.
        var fromEnvironment =
            SandboxPolicy.FromEnvironment(static name => Environment.GetEnvironmentVariable(name));

        ReferenceEquals(SandboxPolicy.Current, fromEnvironment).ShouldBeTrue();
    }

    [Fact]
    public void Many_threads_reading_the_process_policy_all_get_the_one_instance()
    {
        // FS-12 §9 runs the pipeline stages concurrently, so "read once at process start" has to
        // survive first contact being parallel — two stages disagreeing about whether they are
        // sandboxed is the one failure mode this promise exists to rule out.
        var observed = new SandboxPolicy[64];

        Parallel.For(0, observed.Length, index => observed[index] = SandboxPolicy.Current);

        observed.Distinct().ShouldHaveSingleItem().ShouldBe(SandboxPolicy.Current);
    }

    private static Func<string, string?> Sandbox(string value) =>
        name => string.Equals(name, ResourceLimitRegistry.SandboxVariable, StringComparison.Ordinal)
            ? value
            : null;

    /// <summary>A lookup that enables the sandbox and records every name it was asked for.</summary>
    private static Func<string, string?> Reading(List<string> reads) =>
        name =>
        {
            reads.Add(name);
            return string.Equals(name, ResourceLimitRegistry.SandboxVariable, StringComparison.Ordinal)
                ? SandboxPolicy.EnabledValue
                : null;
        };

    /// <summary>The report a run refused by <paramref name="fault"/> ends with.</summary>
    private static CompatibilityReport Refuse(GuardFault fault, byte[]? container = null)
    {
        var builder = new ReportBuilder(GuardedRun.Messages);
        fault.Report(builder);
        return builder.Build(GuardedRun.Envelope(container ?? [], TerminalCondition.InvalidInput));
    }

    private static bool IsCliFlag(string option) =>
        option.Length > 2
        && option[2] != '-'
        && option[2..].All(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');

    private static bool IsEnvironmentVariable(string name) =>
        name.StartsWith("RENDLIO_", StringComparison.Ordinal)
        && name.All(static c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_');

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));

    private static string Section(string markdown, string heading)
    {
        int start = markdown.IndexOf(heading, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, heading);

        int end = markdown.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        return end < 0 ? markdown[start..] : markdown[start..end];
    }
}
