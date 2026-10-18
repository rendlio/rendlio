using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <c>spec/fixtures/TXT/resolve-fonts-dir</c> — FS-06 §1 step 1 answering a request the bundled set
/// cannot, the style-preference order firing inside the family it answered with, and step 2 staying
/// shut until the flag opens it.
/// </summary>
/// <remarks>
/// The assertions drive <see cref="FontResolver"/> against the fixture's own <c>fonts/</c>
/// directory rather than converting its workbook: FS-01 §6 (workbook style → <see cref="FontKey"/>)
/// and FS-03 (layout) are both unmerged, so no golden <c>expected.ir.json</c> is producible yet.
/// The fixture's <c>README.md</c> says so, and these targeted assertions are what satisfy the
/// registry's REG005 in the meantime.
/// </remarks>
public sealed class ResolveFontsDirFixtureTests
{
    private static string FontsDirectory =>
        TextRepoPaths.FixtureFile(TextFixtures.ResolveFontsDir, TextFixtures.FontsDirectory);

    [Fact]
    public void The_fixture_face_answers_the_request_and_no_deviation_is_reported()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedFamily.ShouldBe(TextFixtures.SansFamily);
        resolved.UsedBold.ShouldBeFalse();
        resolved.UsedItalic.ShouldBeFalse();
        resolved.SubstitutionReason.ShouldBeNull();
        resolved.IrFontId.ShouldBe(0);

        // The user font's own hash, not a bundled face's — which is what "step 1 beats the rest"
        // looks like in the IR (FS-08 §3 fonts[].sourceSha256).
        resolved.SourceSha256.ShouldBe(CommittedFaceSha256());
        resolved.FontBytes.ShouldBe(CommittedFaceBytes());

        CompatibilityReport report = run.Report;
        report.Warnings.ShouldBeEmpty();
        report.Fonts.Substitutions.ShouldBeEmpty();
        report.Fonts.Missing.ShouldBeEmpty();

        // What backs this fixture's F-TXT-fonts-dir claim in spec/features.yaml: the faithful path
        // records `rendered` at the decision point, which is the whole of that feature's visible
        // surface. FS-09 §3's convert filter drops it from a conversion report; this run is
        // Diagnose, so the entry is the pipeline's and not the filter's.
        run.FeatureEntries.ShouldBe(FaithfulEntries.UserDirectory);
    }

    [Fact]
    public void Without_the_directory_the_same_request_ends_at_the_last_resort()
    {
        // The control for the case above: the family is the fixture's alone, so with no fonts
        // directory the same key falls all the way to step 6.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily);

        resolved.Source.ShouldBe(FontSource.LastResort);
        resolved.SourceSha256.ShouldNotBe(CommittedFaceSha256());
    }

    [Fact]
    public void A_bundled_family_still_resolves_from_the_bundled_set_silently()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(FontResolver.LastResortFamily);

        resolved.Source.ShouldBe(FontSource.Bundled);
        resolved.SubstitutionReason.ShouldBeNull();
        run.Report.Warnings.ShouldBeEmpty();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe(FaithfulEntries.Bundled);
    }

    [Fact]
    public void The_family_ships_only_regular_so_a_bold_request_is_W5009()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily, bold: true);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedFamily.ShouldBe(TextFixtures.SansFamily);
        resolved.UsedBold.ShouldBeFalse();

        // The family was honoured, so this is not a substitution — FS-06 §1 keeps the reason null
        // and the compat report's fonts block empty.
        resolved.SubstitutionReason.ShouldBeNull();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();

        ReportWarning warning = run.Warnings(TextWarnings.StyleFaceMissing).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe($"Style bold of '{TextFixtures.SansFamily}' not available; used 'regular'.");

        // The OUT feature's honest-flagging entry: a synthetic-bold renderer would have run exactly
        // here, and this engine never synthesises one.
        FeatureEntry entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated)
            .ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([TestLocations.Cell]);
    }

    [Fact]
    public void System_fonts_stay_shut_until_the_flag_opens_them()
    {
        // The deterministic half of F-TXT-system-fonts: a family only the platform knows. Through
        // the seam, never the host's real set — the fixture's README says why.
        var face = new FixtureFace("PlatformOnly-Regular.ttf", "Rendlio Platform Only", false, false, 0);
        FakeSystemFontSource platform = new FakeSystemFontSource().With(face);

        var off = new ResolverRun(
            TestOptions.WithFontsDirectory(FontsDirectory) with { SystemFonts = platform });
        off.Resolve(face.Family).Source.ShouldBe(FontSource.LastResort);
        platform.Enumerations.ShouldBe(0);

        var on = new ResolverRun(
            TestOptions.WithFontsDirectory(FontsDirectory) with
            {
                SystemFonts = platform,
                UseSystemFonts = true,
            });
        on.Resolve(face.Family).Source.ShouldBe(FontSource.System);

        // The flag's own entry, which is what this fixture's F-TXT-system-fonts claim rests on: off
        // it records the fall-through's approximation, on it records the platform set as the source.
        off.FeatureEntries.ShouldBe([(Features.F_TXT_Resolution, FeatureStatus.Approximated)]);
        on.FeatureEntries.ShouldBe(FaithfulEntries.SystemFonts);
    }

    [Fact]
    public void Two_scans_of_the_committed_directory_resolve_identically()
    {
        FontKey[] requests =
        [
            new(TextFixtures.SansFamily, false, false),
            new(TextFixtures.SansFamily, true, false),
            new(FontResolver.LastResortFamily, false, true),
            new("Rendlio Absent", false, false),
        ];

        string first = Trace(requests, out CompatibilityReport firstReport);
        string second = Trace(requests, out CompatibilityReport secondReport);

        second.ShouldBe(first);
        CompatibilityReportSerializer.ToJson(secondReport)
            .ShouldBe(CompatibilityReportSerializer.ToJson(firstReport));
    }

    private static string Trace(IReadOnlyList<FontKey> requests, out CompatibilityReport report)
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));
        string trace = string.Join(
            '\n',
            requests.Select(key =>
            {
                ResolvedFont resolved = run.Resolver.Resolve(key, TestLocations.Cell);
                return string.Join(
                    '|',
                    resolved.IrFontId,
                    resolved.UsedFamily,
                    resolved.UsedBold,
                    resolved.UsedItalic,
                    resolved.Source,
                    resolved.SubstitutionReason ?? "-",
                    resolved.SourceSha256);
            }));

        report = run.Report;
        return trace;
    }

    private static byte[] CommittedFaceBytes() =>
        File.ReadAllBytes(Path.Combine(FontsDirectory, TextFixtures.SansRegular.FileName));

    private static string CommittedFaceSha256() =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(CommittedFaceBytes()))
            .ToLowerInvariant();
}

/// <summary>
/// <c>spec/fixtures/TXT/resolve-fstype-restricted</c> — FS-06 §1's fsType gate: the face is skipped,
/// W5008 is emitted, and resolution continues to the next source.
/// </summary>
public sealed class ResolveFsTypeRestrictedFixtureTests
{
    private static string FontsDirectory =>
        TextRepoPaths.FixtureFile(TextFixtures.ResolveFsTypeRestricted, TextFixtures.FontsDirectory);

    [Fact]
    public void The_committed_face_declares_restricted_embedding()
    {
        // The premise of every assertion below, read off the bytes rather than assumed: fsType has
        // the restricted bit and no editable one.
        string path = Path.Combine(FontsDirectory, TextFixtures.RestrictedRegular.FileName);
        var face = FontCandidate.Read(TextFixtures.RestrictedRegular.FileName, () => File.ReadAllBytes(path));

        face.Flags.EmbeddingRestricted.ShouldBeTrue();
        face.MatchesFamily(TextFixtures.RestrictedFamily).ShouldBeTrue();
    }

    [Fact]
    public void The_restricted_face_is_skipped_and_the_next_source_answers()
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(FontsDirectory));

        ResolvedFont resolved = run.Resolve(TextFixtures.RestrictedFamily);

        // The next source that has anything to say is step 6: no bundled family matches, and the
        // FS-06 §3 table is empty until its own change lands.
        resolved.Source.ShouldBe(FontSource.LastResort);
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.SubstitutionReason.ShouldBe("fallback");

        ReportWarning warning = run.Warnings(TextWarnings.EmbeddingRestricted).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe(
            $"Font '{TextFixtures.RestrictedFamily}' forbids embedding (fsType); not used.");
        warning.Location.ShouldBe(TestLocations.Cell);

        // And the fall-through is reported as one, rather than the gate swallowing it.
        run.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();
        run.Report.Fonts.Missing.ShouldBe([TextFixtures.RestrictedFamily]);
    }

    [Fact]
    public void The_gate_is_the_only_reason_the_face_was_skipped()
    {
        // The control: the same directory, the same scan, a face whose fsType is the only thing
        // standing between it and the request. Cleared of that one bit, it resolves.
        byte[] permitted = TextFixtures.Font(
            TextFixtures.RestrictedRegular with { FsType = TextFixtures.FsTypeInstallable });

        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(TextFixtures.RestrictedRegular.FileName, permitted);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(TextFixtures.RestrictedFamily).Source.ShouldBe(FontSource.UserDir);
        run.Report.Warnings.ShouldBeEmpty();
    }
}
