using System.Text.Json;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-01 §2.1's M1 media-detection table read back out of a report a real run wrote:
/// <c>sheets diagnose --report</c> over the two committed <c>IMG/</c> fixtures.
/// </summary>
/// <remarks>
/// <para><b>Why here rather than beside the stage.</b> <c>MediaPartsTests</c> and
/// <c>ImageFixtureTests</c> both drive <c>MediaParts.Report</c> through
/// <c>Rendlio.Ooxml.Tests</c>' own pipeline replica, which calls the stage directly. Neither
/// crosses <c>WorkbookInspection</c> — where the shipping pipeline calls it — so the whole suite
/// stayed green with the stage present, correct, and reachable by nothing a user runs. This class
/// is the assertion that it is <em>wired</em>: CLI → <c>ConversionEngine</c> →
/// <c>WorkbookInspection</c> → <c>MediaParts</c>, end to end.</para>
/// <para><b>And it is the measurement the gap was reported with.</b> RE-801 established the hole by
/// running <c>rendlio sheets diagnose --report</c> over the corpus and reading the <c>features[]</c>
/// each file produced; the same verb over the two fixtures that stand in for those corpus arms is
/// what makes the closure durable rather than a number in a notes file. The corpus mirror itself is
/// not checked out here (<c>corpus/</c> is absent from the worktree), so these two packages are the
/// in-tree population.</para>
/// <para>The part names below are transcribed rather than imported —
/// <c>Rendlio.Ooxml.Tests.ImageFixtures</c> is another assembly — so a fixture that gains or loses a
/// media part reds this class on purpose, which is the same device the fixtures' own READMEs
/// describe.</para>
/// </remarks>
public sealed class CliImageFlaggingTests : IDisposable
{
    private static readonly int UnsupportedContent = ReportStatus.UnsupportedContent.ToExitCode();

    /// <summary>
    /// The statuses <c>docs/RUBRIC.md</c> §8 admits for a tag beyond the release under test:
    /// "never <c>rendered</c>, never absent".
    /// </summary>
    private static readonly string[] BeyondThisRelease =
    [
        FeatureStatus.Approximated.ToToken(),
        FeatureStatus.Unsupported.ToToken(),
        FeatureStatus.Skipped.ToToken(),
    ];

    private readonly string _scratch;

    public CliImageFlaggingTests()
    {
        _scratch = Path.Combine(
            Path.GetTempPath(),
            "rendlio-cli-images-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_scratch);
    }

    /// <summary>Fixture, the §2.1 arm its pictures fall in, and the media parts it carries.</summary>
    public static TheoryData<string, string, string, string[]> Fixtures => new()
    {
        {
            "IMG/raster-transcode",
            ParseWarnings.MediaNotRendered,
            Features.F_IMG_Transcode,
            ["xl/media/image1.bmp", "xl/media/image2.gif", "xl/media/image3.tif"]
        },
        {
            "IMG/vector-metafile",
            ParseWarnings.MetafileNotRendered,
            Features.F_IMG_Metafile,
            ["xl/media/image1.emf", "xl/media/image2.wmf"]
        },
    };

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Every_anchored_picture_reaches_the_report_the_command_wrote(
        string fixture,
        string code,
        string featureId,
        string[] parts)
    {
        JsonElement report = Diagnose(fixture, out int exitCode);

        exitCode.ShouldBe(
            UnsupportedContent,
            "FS-01 §7 band 2: a picture that would change printed output and is not drawn is "
            + "`unsupported`, and the ladder's exit code follows the status.");
        report.GetProperty("result").GetProperty("status").GetString()
            .ShouldBe(ReportStatus.UnsupportedContent.ToToken());

        // One sentence per part, each naming the part it is about — the reason §2.1's two codes
        // carry {name} and {codec} where the §2.2 detect-only codes collapse to one.
        IReadOnlyList<JsonElement> warnings = Warnings(report, code);

        warnings.Count.ShouldBe(parts.Length, $"{fixture} carries {parts.Length} media parts.");
        warnings.Select(static warning =>
                warning.GetProperty("location").GetProperty("objectId").GetString())
            .ShouldBe(parts);

        foreach ((JsonElement warning, string part) in warnings.Zip(parts))
        {
            warning.GetProperty("message").GetString().ShouldNotBeNull().ShouldContain(part);
            warning.GetProperty("severity").GetString().ShouldBe(WarningSeverity.Warn.ToToken());
        }

        // And the compat-report entry, which is the half RE-801 measured as absent: one occurrence
        // per picture, located on the part, never collapsed to "an image is present".
        JsonElement entry = FeatureEntries(report, featureId).ShouldHaveSingleItem();

        entry.GetProperty("status").GetString().ShouldBe(FeatureStatus.Unsupported.ToToken());
        entry.GetProperty("count").GetInt32().ShouldBe(parts.Length);
        entry.GetProperty("locations").EnumerateArray()
            .Select(static location => location.GetProperty("objectId").GetString())
            .ShouldBe(parts);
        entry.GetProperty("detail").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void The_rubric_gate_the_gap_was_filed_against_is_satisfied_for_this_tag(
        string fixture,
        string code,
        string featureId,
        string[] parts)
    {
        // `docs/RUBRIC.md` §8, stated as it is written rather than as this stage happens to
        // implement it: for every tag beyond the release under test the report carries a
        // `features[]` entry with a status in {approximated, unsupported, skipped} and a count of
        // at least one — "never `rendered`, never absent". §8 makes that a release blocker at every
        // gate regardless of visual scores, which is why RE-801 was filed as a defect rather than
        // held behind the milestone that would draw these pictures.
        //
        // Deliberately not a restatement of the test above: that one pins the arm this release
        // chose, this one pins the property that must hold whichever arm a later release moves to.
        // A codec landing flips `unsupported` to `rendered` for F-IMG-transcode and reds this on
        // purpose — at which point the tag is no longer beyond the release and §8 stops applying.
        JsonElement report = Diagnose(fixture, out _);
        List<JsonElement> entries = FeatureEntries(report, featureId);

        entries.ShouldNotBeEmpty($"RUBRIC §8: {featureId} is absent from {fixture}'s report.");
        entries.ShouldAllBe(entry => entry.GetProperty("count").GetInt32() >= 1);
        entries.Select(static entry => entry.GetProperty("status").GetString())
            .ShouldAllBe(status => BeyondThisRelease.Contains(status));

        // W4101 is the code that would claim the transcode happened. Nothing decodes a media part
        // in this release, so nothing may say it — the reason §2.1's M1 table needed W4103 instead
        // of reusing it, asserted here on the shipped path as well as on the stage's own.
        Warnings(report, ParseWarnings.ImageTranscoded).ShouldBeEmpty(
            "W4101's sentence is a claim about work that was done.");

        // Non-vacuity: the report really is populated, and the codes above are the only thing
        // these packages say. A stray W1xxx would mean the parse found something else to complain
        // about and the counts above were measuring the wrong thing.
        Warnings(report, code).Count.ShouldBe(parts.Length);
        report.GetProperty("warnings").EnumerateArray()
            .Select(static warning => warning.GetProperty("code").GetString())
            .Distinct(StringComparer.Ordinal)
            .ShouldBe([code]);
    }

    private static IReadOnlyList<JsonElement> Warnings(JsonElement report, string code) =>
    [
        .. report.GetProperty("warnings").EnumerateArray().Where(warning =>
            string.Equals(warning.GetProperty("code").GetString(), code, StringComparison.Ordinal)),
    ];

    /// <summary>Every <c>features[]</c> entry carrying one id.</summary>
    private static List<JsonElement> FeatureEntries(JsonElement report, string featureId) =>
    [
        .. report.GetProperty("features").EnumerateArray().Where(feature =>
            string.Equals(feature.GetProperty("id").GetString(), featureId, StringComparison.Ordinal)),
    ];

    /// <summary>Runs <c>sheets diagnose --report</c> over a fixture and reads the report back.</summary>
    private JsonElement Diagnose(string fixture, out int exitCode)
    {
        string path = Path.Combine(_scratch, fixture.Replace('/', '-') + ".json");
        var run = CliRun.Of(
            "sheets",
            "diagnose",
            CliTestPaths.FixtureInput(fixture),
            "--report",
            path);

        exitCode = run.ExitCode;
        File.Exists(path).ShouldBeTrue($"{fixture}: no report at {path}. {run.Diagnostics}");

        // Cloned so the document can be disposed and the element still read, as
        // CliDiagnoseFixtureTests does for the same reason.
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.Clone();
    }
}
