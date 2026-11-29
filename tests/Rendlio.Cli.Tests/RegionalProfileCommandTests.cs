using System.Text.Json;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-10 §2's <c>--regional-profile</c> driven through <c>convert</c>: what a profile changes on the
/// page, what it changes in the report, and every way it is refused.
/// </summary>
/// <remarks>
/// <para><b>End to end, against a workbook that already has an Excel verdict.</b>
/// <c>STY/numfmt-builtin-ids</c> carries a cell on every built-in id 0–49 and is already pinned in
/// <c>spec/excel-verdicts.json</c>, so this file needs no new workbook — which matters, because a
/// new one could not carry a verdict until the FS-13 §2 rig is commissioned. What it proves that
/// <c>RegionalProfileFixtureTests</c> cannot is the <b>wiring</b>: that the value the host resolved
/// reaches FS-01 §6.3's id → code resolution, that the report says so, and that the cell prints the
/// composed code rather than FS-02 §16's pin.</para>
/// <para><b>The headline row is the compatibility report's own sentence.</b> Report §1: "Dates read
/// <c>9/11/26</c> where your Excel prints <c>9-11-26</c>." The operator's box is an <c>en-US</c>
/// machine whose short date is <c>M-d-yy</c>, `en-US-dash` is that machine written down, and
/// <see cref="A_profile_moves_the_printed_date_off_section_16_s_pin"/> is that sentence as an
/// assertion.</para>
/// </remarks>
public sealed class RegionalProfileCommandTests : IDisposable
{
    /// <summary>A cell on every built-in id 0–49, with one custom override (FS-01 §6.3).</summary>
    private const string Fixture = "STY/numfmt-builtin-ids";

    /// <summary>The operator's machine, as `spec/regional-profiles/en-US-dash.json` records it.</summary>
    private const string OperatorProfile = "en-US-dash";

    private readonly string _scratch;
    private readonly string _input;

    public RegionalProfileCommandTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cli-regional-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);

        _input = Path.Combine(_scratch, "input.xlsx");
        File.Copy(CliTestPaths.FixtureInput(Fixture), _input);
    }

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    /// <summary>
    /// The wiring, stated as a difference: the same workbook and the same command line, once with
    /// the profile and once without, and id 14's code moves.
    /// </summary>
    /// <remarks>
    /// Asserted as a <b>pair</b> rather than as one absolute string, because a single assertion
    /// could pass on a build where the profile did nothing and FS-02 §16 happened to pin
    /// <c>m-d-yy</c>. It does not, but the pair is what makes that irrelevant.
    /// </remarks>
    [Fact]
    public void A_profile_moves_the_printed_date_off_section_16_s_pin()
    {
        Convert("pinned.json").ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());
        Convert("composed.json", "--regional-profile", OperatorProfile)
            .ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());

        // Without a profile id 14 is FS-02 §16's pin and W2112 says so; with one it is the
        // operator's own short date and W2113 says that instead. `m-d-yy` on 2026-11-27 prints
        // `9-11-26`, which is the string the compatibility report asked for.
        Warning(Read("pinned.json"), NumberFormatWarnings.BuiltInMachineComposed, 14)
            .ShouldContain(BuiltInFormatCodes.ReservedDateFallback);
        Warning(Read("composed.json"), NumberFormatWarnings.BuiltInProfileComposed, 14)
            .ShouldContain("m-d-yy");

        // And the two codes are different, which no amount of message-matching says on its own.
        BuiltInFormatCodes.ReservedDateFallback.ShouldNotBe("m-d-yy");
    }

    /// <summary>
    /// A run with no profile is what it was: <c>null</c> in the echo, W2112 where the ids are
    /// pinned, and no W2113 anywhere.
    /// </summary>
    [Fact]
    public void Without_a_profile_nothing_is_composed_and_nothing_is_echoed()
    {
        JsonElement report = Read(Convert("plain.json"), "plain.json");

        report.GetProperty("options").GetProperty("regionalProfile").ValueKind
            .ShouldBe(JsonValueKind.Null);
        Codes(report).ShouldNotContain(NumberFormatWarnings.BuiltInProfileComposed);
        Codes(report).ShouldContain(NumberFormatWarnings.BuiltInMachineComposed);
    }

    /// <summary>
    /// The echo carries the profile's canonical id — its name and a digest of its content
    /// (FS-10 §7.1).
    /// </summary>
    /// <remarks>
    /// The second half is the claim the digest exists for, and it needs two <b>files</b> to make:
    /// two presets differ in their names too, so an id built from the name alone would separate
    /// them and the assertion would pass on a constant digest. Same name, different content ⇒
    /// different id is what justifies §7.1 letting the profile into the FS-07 §8.2 document ID.
    /// </remarks>
    [Fact]
    public void The_echo_carries_the_profiles_name_and_a_digest_of_its_content()
    {
        Convert("echo.json", "--regional-profile", OperatorProfile);

        string echoed = Read("echo.json").GetProperty("options")
            .GetProperty("regionalProfile").GetString()!;

        echoed.ShouldStartWith(OperatorProfile + "@");
        echoed.Length.ShouldBe(OperatorProfile.Length + 1 + 16);
        echoed[(OperatorProfile.Length + 1)..].ShouldAllBe(static c => char.IsAsciiHexDigitLower(c));

        // One name, two short dates: the pair that would render differently and, without the
        // digest, report the same id and take the same document ID.
        string first = EchoedIdOfFile("shared-name-a", shortDate: "dd.MM.yyyy");
        string second = EchoedIdOfFile("shared-name-b", shortDate: "M-d-yy");

        first.ShouldStartWith("customer@");
        second.ShouldStartWith("customer@");
        first.ShouldNotBe(second);
    }

    /// <summary>
    /// Writes a profile file that differs from its siblings in <paramref name="shortDate"/> and
    /// nothing else — the <c>name</c> is deliberately shared — and returns the id its run echoed.
    /// </summary>
    /// <param name="stem">The scratch file names to use, unique per call and outside the digest.</param>
    /// <param name="shortDate">The one field that moves.</param>
    /// <returns>The run's <c>options.regionalProfile</c>.</returns>
    private string EchoedIdOfFile(string stem, string shortDate)
    {
        string path = Path.Combine(_scratch, stem + ".profile.json");
        File.WriteAllText(
            path,
            $$"""
            {
              "name": "customer", "culture": "de-CH", "lcid": 2055,
              "shortDate": "{{shortDate}}", "longDate": "dddd, d. MMMM yyyy",
              "shortTime": "HH:mm", "longTime": "HH:mm:ss",
              "dateSeparator": ".", "timeSeparator": ":", "listSeparator": ";",
              "decimalSeparator": ".", "groupSeparator": "'", "currencySymbol": "CHF",
              "currencyPositivePattern": 2, "currencyNegativePattern": 2,
              "am": "AM", "pm": "PM", "firstDayOfWeek": 1
            }
            """);

        Convert(stem + ".json", "--regional-profile", path);

        return Read(stem + ".json").GetProperty("options")
            .GetProperty("regionalProfile").GetString()!;
    }

    /// <summary>
    /// A profile implies its culture only where nothing else stated one — FS-10 §2's row and §7's
    /// <b>flag &gt; env &gt; default</b> ladder, which a derived value may not climb.
    /// </summary>
    /// <remarks>
    /// The environment arm is the one worth having. A profile that outranked
    /// <c>RENDLIO_CULTURE</c> would put a value nobody typed above one somebody exported, which
    /// inverts §7 — and it would do it silently, because both end up in the same echoed key.
    /// </remarks>
    [Fact]
    public void A_profile_implies_its_culture_only_where_nothing_else_stated_one()
    {
        Convert("implied.json", "--regional-profile", "de-CH");
        Read("implied.json").GetProperty("options").GetProperty("culture").GetString()
            .ShouldBe("de-CH");

        Convert("explicit.json", "--regional-profile", "de-CH", "--culture", "en-GB");
        Read("explicit.json").GetProperty("options").GetProperty("culture").GetString()
            .ShouldBe("en-GB");

        CliRun.With(
            CliRun.Host with
            {
                Environment = name => string.Equals(
                        name,
                        CliEnvironment.CultureVariable,
                        StringComparison.Ordinal)
                    ? "en-GB"
                    : null,
            },
            [
                "sheets",
                "convert",
                _input,
                "-o",
                Path.Combine(_scratch, "env.pdf"),
                "--report",
                Path.Combine(_scratch, "env.json"),
                "--regional-profile",
                "de-CH",
            ]);

        Read("env.json").GetProperty("options").GetProperty("culture").GetString()
            .ShouldBe("en-GB");
    }

    /// <summary>
    /// A profile read from a file, which is how a user matches one particular machine.
    /// </summary>
    [Fact]
    public void A_profile_file_is_read_and_composes_like_a_preset()
    {
        string path = Path.Combine(_scratch, "customer.json");
        File.WriteAllText(
            path,
            """
            {
              "name": "acme-zurich",
              "culture": "de-CH",
              "lcid": 2055,
              "shortDate": "dd.MM.yy",
              "longDate": "dddd, d. MMMM yyyy",
              "shortTime": "HH:mm",
              "longTime": "HH:mm:ss",
              "dateSeparator": ".",
              "timeSeparator": ":",
              "listSeparator": ";",
              "decimalSeparator": ".",
              "groupSeparator": "'",
              "currencySymbol": "SFr.",
              "currencyPositivePattern": 2,
              "currencyNegativePattern": 2,
              "am": "AM",
              "pm": "PM",
              "firstDayOfWeek": 1
            }
            """);

        Convert("file.json", "--regional-profile", path);
        JsonElement report = Read("file.json");

        report.GetProperty("options").GetProperty("regionalProfile").GetString()
            .ShouldStartWith("acme-zurich@");

        // The two-digit year and the full-stop currency symbol the preset does not carry — the
        // point of a file being a supported input at all. `SFr.` is quoted because FS-02 §4's
        // unquoted-literal set has no full stop; unquoted it would be read as a decimal point.
        //
        // Id 7 rather than id 5 for the currency half, and the workbook is why: this fixture
        // declares a `numFmt` for id 5 (its README's "custom override of id 5"), so §16's override
        // sentence takes it off this path entirely and no profile can reach it. Which is itself
        // worth pinning — the line below does.
        Warning(report, NumberFormatWarnings.BuiltInProfileComposed, 14).ShouldContain("dd.mm.yy");
        Warning(report, NumberFormatWarnings.BuiltInProfileComposed, 7).ShouldContain("\"SFr.\"");

        Codes(report).Count(code => string.Equals(
                code,
                NumberFormatWarnings.BuiltInProfileComposed,
                StringComparison.Ordinal))
            .ShouldBeGreaterThan(0);
        report.GetProperty("warnings").EnumerateArray()
            .Select(static entry => entry.GetProperty("message").GetString()!)
            .ShouldNotContain(
                message => message.Contains("numFmtId 5 composed", StringComparison.Ordinal),
                "the workbook declares its own numFmt for id 5, so §16 never answers for it.");
    }

    /// <summary>
    /// Every refusal FS-10 §2's row states, each exit 3 and each naming what was typed.
    /// </summary>
    /// <remarks>
    /// Spelled as rows rather than one assertion per case so the set is legible as the set it is:
    /// an unknown name, a neutral culture, a culture the host does not know, a file that is not
    /// there, a file that is not a profile, and a pattern FS-02 §16.4 cannot translate. The
    /// alternative to refusing any of them is rendering dates composed from something nobody
    /// stated (FS-00 §3 R2).
    /// </remarks>
    [Theory]
    [InlineData("de_CH", "the shipped profiles are")]
    [InlineData("windows-default:de-CH", "no locale database")]
    [InlineData("windows-default:zz-ZZ", "no locale database")]
    [InlineData("./no-such-profile.json", "could not be read")]
    public void An_inadmissible_profile_is_exit_3_naming_the_value(string value, string fragment)
    {
        CliRun run = Convert("refused.json", "--regional-profile", value);

        run.ExitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());
        run.Diagnostics.ShouldContain(CliGrammar.RegionalProfileOption);
        run.Diagnostics.ShouldContain(fragment);
    }

    /// <summary>
    /// A file that parses but carries a pattern §16.4 has no measured translation for is refused at
    /// the boundary, before a workbook is opened.
    /// </summary>
    [Fact]
    public void A_pattern_the_measurement_cannot_translate_is_refused_naming_the_field()
    {
        string path = Path.Combine(_scratch, "era.json");
        File.WriteAllText(
            path,
            """
            {
              "name": "era", "culture": "ja-JP", "lcid": 1041,
              "shortDate": "ggyy/MM/dd", "longDate": "ggy'年'M'月'd'日'",
              "shortTime": "H:mm", "longTime": "H:mm:ss",
              "dateSeparator": "/", "timeSeparator": ":", "listSeparator": ",",
              "decimalSeparator": ".", "groupSeparator": ",", "currencySymbol": "¥",
              "currencyPositivePattern": 0, "currencyNegativePattern": 1,
              "am": "AM", "pm": "PM", "firstDayOfWeek": 0
            }
            """);

        CliRun run = Convert("era-refused.json", "--regional-profile", path);

        run.ExitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());
        run.Diagnostics.ShouldContain("ShortDate");
        File.Exists(Path.Combine(_scratch, "era-refused.json")).ShouldBeFalse(
            "the run was refused before it started, so there is no report to write.");
    }

    /// <summary>
    /// A preset whose culture FS-02 §15.4's snapshot has no row for is refused rather than
    /// approximated — and is usable with an explicit <c>--culture</c>.
    /// </summary>
    /// <remarks>
    /// <c>ro-RO</c> is the one shipped preset in that position, and the README beside the presets
    /// says so. The refusal is the same one <c>--culture ro-RO</c> earns; what this pins is that
    /// the *implication* does not get a softer rule than the flag, because the alternative is
    /// rendering month names from a culture nobody asked for.
    /// </remarks>
    [Fact]
    public void A_preset_whose_culture_is_not_snapshotted_is_refused_without_an_explicit_culture()
    {
        EngineCultures.IsSupported("ro-RO").ShouldBeFalse(
            "this row is about a preset the snapshot has no culture for; add ro-RO to "
            + "CultureData and this test is describing nothing.");

        CliRun refused = Convert("ro.json", "--regional-profile", "ro-RO");
        refused.ExitCode.ShouldBe(ReportStatus.InvalidInput.ToExitCode());
        refused.Diagnostics.ShouldContain("ro-RO");
        refused.Diagnostics.ShouldContain("implies culture");

        Convert("ro-ok.json", "--regional-profile", "ro-RO", "--culture", "en-GB")
            .ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());
        Read("ro-ok.json").GetProperty("options").GetProperty("regionalProfile").GetString()
            .ShouldStartWith("ro-RO@");
    }

    private CliRun Convert(string reportName, params string[] extra) => CliRun.Of(
        [
            "sheets",
            "convert",
            _input,
            "-o",
            Path.Combine(_scratch, Path.ChangeExtension(reportName, ".pdf")),
            "--report",
            Path.Combine(_scratch, reportName),
            .. extra,
        ]);

    private JsonElement Read(string name)
    {
        string path = Path.Combine(_scratch, name);
        File.Exists(path).ShouldBeTrue(path);

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }

    private JsonElement Read(CliRun run, string name)
    {
        run.ExitCode.ShouldBe(ReportStatus.Warnings.ToExitCode());
        return Read(name);
    }

    /// <summary>The message of the one warning with this code naming this id.</summary>
    private static string Warning(JsonElement report, string code, int id) =>
        report.GetProperty("warnings")
            .EnumerateArray()
            .Where(entry => string.Equals(entry.GetProperty("code").GetString(), code, StringComparison.Ordinal))
            .Select(static entry => entry.GetProperty("message").GetString()!)
            .Where(message => message.Contains($"numFmtId {id} ", StringComparison.Ordinal))
            .ShouldHaveSingleItem();

    private static IReadOnlyList<string> Codes(JsonElement report) =>
    [
        .. report.GetProperty("warnings")
            .EnumerateArray()
            .Select(static entry => entry.GetProperty("code").GetString()!),
    ];
}
