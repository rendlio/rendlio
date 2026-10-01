using Rendlio.Report;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The committed hostile fixtures under <c>spec/fixtures/SEC/</c> (FS-12 §Fixtures). Each one
/// asserts what FS-12 calls the common abort contract: the right code, the right exit code,
/// the right <c>result.status</c>, and no output anywhere.
/// </summary>
[Collection(SerialWorkingDirectory.Name)]
public sealed class SecFixtureTests
{
    public static TheoryData<string, string, int, ReportStatus> Expectations => new()
    {
        // fixture, W-code, exit code, result.status
        { HostileFixtures.ZipSlip, SecurityWarnings.InvalidPartName, 3, ReportStatus.InvalidInput },
        { HostileFixtures.Xxe, SecurityWarnings.DtdProhibited, 3, ReportStatus.InvalidInput },
        { HostileFixtures.RatioBomb, SecurityWarnings.CompressionRatioExceeded, 4, ReportStatus.ResourceLimit },
        { HostileFixtures.DeepXml, SecurityWarnings.XmlDepthExceeded, 4, ReportStatus.ResourceLimit },
    };

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_fixture_is_refused_with_its_code_and_exit_code(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        GuardedRunResult result = GuardedRun.WalkFile(RepoPaths.FixtureInput(fixture));

        result.WarningCode.ShouldBe(code, fixture);
        result.ExitCode.ShouldBe(exitCode, fixture);
        result.Status.ShouldBe(status, fixture);
    }

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_report_names_the_cause_at_error_severity(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        _ = exitCode;
        _ = status;

        // FS-12 §10.4: the report survives the rejection and says what stopped the run.
        ReportWarning warning = GuardedRun.WalkFile(RepoPaths.FixtureInput(fixture))
            .Warnings.ShouldHaveSingleItem();

        warning.Code.ShouldBe(code);
        warning.Severity.ShouldBe(WarningSeverity.Error);
        warning.Message.ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_fixture_produces_no_output_of_any_kind(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        _ = code;
        _ = exitCode;
        _ = status;

        // "No partial output, ever" (FS-12 §10) begins here: the guarded walk never writes,
        // so there is nothing to clean up and no `.rendlio-partial` to leave behind.
        using var sandbox = new CurrentDirectorySandbox("rendlio-sec-");

        GuardedRun.WalkFile(RepoPaths.FixtureInput(fixture)).Fault.ShouldNotBeNull();

        sandbox.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Expectations))]
    public void The_committed_fixture_still_matches_its_generator(
        string fixture,
        string code,
        int exitCode,
        ReportStatus status)
    {
        _ = code;
        _ = exitCode;
        _ = status;

        // The committed bytes are what the tests above read, so the generator is provenance
        // rather than the source of truth. Comparing structure — not bytes — keeps this
        // honest without pinning the fixtures to one deflate implementation's output.
        byte[] regenerated = HostileFixtures.Build(fixture);
        byte[] committed = File.ReadAllBytes(RepoPaths.FixtureInput(fixture));

        PartNames(committed).ShouldBe(PartNames(regenerated), fixture);
    }

    [Fact]
    public void Every_generated_fixture_is_committed()
    {
        foreach (string fixture in HostileFixtures.All)
        {
            File.Exists(RepoPaths.FixtureInput(fixture)).ShouldBeTrue(fixture);
            File.Exists(Path.Combine(RepoPaths.Fixture(fixture), "README.md")).ShouldBeTrue(fixture);
        }
    }

    [Fact]
    public void The_zip_slip_fixture_carries_both_the_literal_and_the_encoded_traversal()
    {
        // A walker that only refuses one of these is a walker that can be talked into the
        // other, so the fixture has to contain both for the assertion above to mean anything.
        IReadOnlyList<string> names = PartNames(File.ReadAllBytes(RepoPaths.FixtureInput(HostileFixtures.ZipSlip)));

        names.ShouldContain("../../evil.xml");
        names.ShouldContain("%2e%2e%2f%2e%2e%2fevil2.xml");
    }

    [Fact]
    public void The_ratio_bomb_fixture_really_is_over_the_cap()
    {
        // If the committed bytes ever stopped inflating past 200:1 the fixture would pass for
        // the wrong reason, so the ratio itself is asserted rather than assumed.
        using var archive = new System.IO.Compression.ZipArchive(
            File.OpenRead(RepoPaths.FixtureInput(HostileFixtures.RatioBomb)),
            System.IO.Compression.ZipArchiveMode.Read);

        System.IO.Compression.ZipArchiveEntry bomb = archive.GetEntry("xl/sharedStrings.xml").ShouldNotBeNull();
        bomb.Length.ShouldBe(HostileFixtures.RatioBombBytes);
        bomb.Length.ShouldBeGreaterThan(ResourceLimits.CompressionRatioFloorBytes);
        (bomb.Length / bomb.CompressedLength).ShouldBeGreaterThan(ResourceLimits.Defaults.MaxCompressionRatio);
    }

    [Fact]
    public void A_structurally_sound_package_walks_all_the_way_through()
    {
        // The control case. Without it, a guard that refused everything would pass every test
        // above and still be useless.
        GuardedRunResult result = GuardedRun.Walk(HostileFixtures.BuildBenign());

        result.Fault.ShouldBeNull();
        result.ExitCode.ShouldBe(0);
        result.Status.ShouldBe(ReportStatus.Success);
        result.PartsRead.Count.ShouldBe(5);
    }

    private static IReadOnlyList<string> PartNames(byte[] container)
    {
        using var archive = new System.IO.Compression.ZipArchive(
            new MemoryStream(container, writable: false),
            System.IO.Compression.ZipArchiveMode.Read);

        return [.. archive.Entries.Select(static entry => entry.FullName)];
    }
}
