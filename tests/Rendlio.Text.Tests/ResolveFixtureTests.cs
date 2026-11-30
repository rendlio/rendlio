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
    public void Without_the_directory_the_same_request_falls_past_every_step_that_could_honour_it()
    {
        // The control for the case above: the family is the fixture's alone, so with no fonts
        // directory the same key falls past steps 1 to 4 and is answered by step 5b's sans class.
        // The bytes are the point — they are not the committed face's — and the step is named so
        // that a change which quietly started honouring the family from somewhere else would red
        // here rather than pass on a digest comparison against the wrong face.
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily);

        resolved.Source.ShouldBe(FontSource.FamilyClass);
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.SourceSha256.ShouldNotBe(CommittedFaceSha256());
        run.Report.Fonts.Missing.ShouldBe([TextFixtures.SansFamily]);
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

        // FS-06 §14.1's emboldening runs over this downgrade, so the entry is `approximated` per
        // FS-09 §3: the text IS drawn, in a weight no type designer drew. The flag that carries it
        // to the back-ends is pinned on this same shape by `FontResolverSyntheticStyleTests` and
        // `TXT/synthetic-bold`; what is read here is the occurrence the resolution raises.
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
        off.Resolve(face.Family).Source.ShouldBe(FontSource.FamilyClass);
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

        // The next step that has anything to say is 5b: no bundled family matches the fixture's own
        // name and §3 has no row for it either. It classifies as sans — the refused face declares
        // no sFamilyClass and no panose, and the name table has no row — so the face is Carlito and
        // the report is a fallback's.
        resolved.Source.ShouldBe(FontSource.FamilyClass);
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

/// <summary>
/// <c>spec/fixtures/TXT/resolve-metric-subst</c> — FS-06 §3's two <c>metric-substitute</c> rows:
/// Calibri → Carlito and Cambria → Caladea, each in the style the workbook asked for, each
/// reported once however many cells ask.
/// </summary>
/// <remarks>
/// The assertions resolve the <see cref="FontKey"/>s the committed workbook's style records name
/// rather than converting it: FS-01 §6 (workbook style → <see cref="FontKey"/>) and FS-03 (layout)
/// are both unmerged, so no golden <c>expected.ir.json</c> is producible yet. The keys come from
/// <see cref="TextFixtures.Runs"/>, which is what generated those records, and
/// <see cref="TextFixtureRegeneration.The_committed_bytes_are_what_the_generator_produces"/> is
/// what keeps the two the same workbook.
/// </remarks>
public sealed class ResolveMetricSubstFixtureTests
{
    /// <summary>The ten cells <see cref="Ten_Calibri_cells_still_yield_one_W5002"/> resolves from.</summary>
    private static readonly string[] TenCells =
        ["A1", "A2", "A3", "A4", "A5", "A6", "A7", "A8", "A9", "A10"];

    /// <summary>The requests the fixture's eight cells make.</summary>
    private static IReadOnlyList<FixtureRun> Runs => TextFixtures.Runs(TextFixtures.ResolveMetricSubst);

    [Fact]
    public void The_workbook_asks_for_both_families_in_several_styles()
    {
        // The premise of everything below, stated rather than assumed: this fixture is about the
        // two metric-substitute rows, and it exercises the style half of them.
        Runs.Select(static run => run.Family).Distinct(StringComparer.Ordinal)
            .ShouldBe([TextFixtures.CalibriFamily, TextFixtures.CambriaFamily]);
        Runs.Count.ShouldBe(8);
        Runs.Count(static run => run.Bold || run.Italic).ShouldBe(6);
    }

    [Fact]
    public void Both_families_are_substituted_by_their_metric_compatible_face()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs)
        {
            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            resolved.Source.ShouldBe(FontSource.MetricSubstitute);
            resolved.SubstitutionReason.ShouldBe("metric-substitute");
            resolved.UsedFamily.ShouldBe(Substitute(requested.Family));

            // "(matching style)": the substitute family's face for the style that was asked for,
            // and the vendored bytes for it — SourceSha256 is what reaches IR fonts[].sourceSha256.
            resolved.UsedBold.ShouldBe(requested.Bold);
            resolved.UsedItalic.ShouldBe(requested.Italic);
            resolved.SourceSha256.ShouldBe(
                BundledSha256(resolved.UsedFamily, requested.Bold, requested.Italic));
        }

        // Two rows, one per requested family, whatever the styles were.
        run.Report.Fonts.Substitutions.ShouldBe(
        [
            new FontSubstitution(
                TextFixtures.CalibriFamily,
                Substitute(TextFixtures.CalibriFamily),
                FontSubstitutionReason.MetricSubstitute),
            new FontSubstitution(
                TextFixtures.CambriaFamily,
                Substitute(TextFixtures.CambriaFamily),
                FontSubstitutionReason.MetricSubstitute),
        ]);

        // W5002 ×2 — once per (requested family, reason), which is FS-06 §1's cadence.
        run.Warnings(TextWarnings.MetricCompatibleSubstitution)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Font 'Calibri' substituted by metric-compatible 'Carlito'.",
                "Font 'Cambria' substituted by metric-compatible 'Caladea'.",
            ]);
        run.Report.Warnings.Count.ShouldBe(2);

        // §3's status column, on §3's id: eight occurrences, one per cell that asked. `rendered`
        // rather than `approximated` because these are §3's two metric-compatible rows and §3.1
        // grades a substitution by what it changed — the advances are the requested families' and
        // only the outlines are not, which the substitutions rows above are what report.
        FeatureEntry entry = run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Rendered)
            .ShouldNotBeNull();
        entry.Count.ShouldBe(Runs.Count);
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull();

        // A step-4 hit found a substitute, so nothing is missing (FS-06 §1: step 5/6 only).
        run.Report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void Ten_Calibri_cells_still_yield_one_W5002()
    {
        // The dedup, driven the way a workbook drives it: the same key from ten different cells.
        var run = new ResolverRun(TestOptions.Default);

        foreach (string cell in TenCells)
        {
            run.Resolver.Resolve(
                new FontKey(TextFixtures.CalibriFamily, Bold: false, Italic: false),
                ReportLocation.ForCell("Fonts", cell));
        }

        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldHaveSingleItem();
        run.Report.Fonts.Substitutions.ShouldHaveSingleItem();

        // The memo bounds the feature entry too: one key resolved once, however many cells asked.
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Rendered)
            .ShouldNotBeNull().Count.ShouldBe(1);
    }

    [Fact]
    public void Four_styles_of_one_family_share_one_warning_and_take_four_font_ids()
    {
        // The other side of the same cadence: four distinct keys are four faces and four IR font
        // ids — the substitution is reported once, the embedding is not folded.
        var run = new ResolverRun(TestOptions.Default);

        int[] ids =
        [
            .. Runs.Where(static requested => string.Equals(
                    requested.Family,
                    TextFixtures.CalibriFamily,
                    StringComparison.Ordinal))
                .Select(requested => run.Resolve(requested.Family, requested.Bold, requested.Italic).IrFontId),
        ];

        ids.ShouldBe([0, 1, 2, 3]);
        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldHaveSingleItem();
        run.Resolver.ToIrFonts().Select(static font => font.Family).Distinct(StringComparer.Ordinal)
            .ShouldBe([FontResolver.LastResortFamily]);
    }

    /// <summary>The family FS-06 §3 substitutes for one of this fixture's two.</summary>
    /// <param name="requested">The requested family.</param>
    /// <returns>The substitute family.</returns>
    private static string Substitute(string requested) =>
        MetricSubstitutionTable.Instance.Map(requested).ShouldNotBeNull(requested).UsedFamily;

    /// <summary>The digest <c>Assets/manifest.json</c> records for one bundled face.</summary>
    /// <param name="family">The bundled family.</param>
    /// <param name="bold">Whether the face is bold.</param>
    /// <param name="italic">Whether the face is italic.</param>
    /// <returns>The lowercase hex SHA-256.</returns>
    internal static string BundledSha256(string family, bool bold, bool italic) =>
        BundledFonts.Faces.Single(face =>
            string.Equals(face.Family, family, StringComparison.Ordinal)
            && face.Bold == bold
            && face.Italic == italic).Sha256;
}

/// <summary>
/// <c>spec/fixtures/TXT/resolve-aptos</c> — FS-06 §3's two <c>missing-default</c> rows. Aptos and
/// Aptos Narrow have no metric-compatible open substitute at all, so the substitution is honest
/// about the drift (W5001, warn) rather than reassuring (W5002, info) — and the family still does
/// not reach <c>fonts.missing[]</c>, because step 4 answered.
/// </summary>
/// <remarks>
/// Driven the same way, and for the same reason, as <see cref="ResolveMetricSubstFixtureTests"/>:
/// no golden IR is producible until FS-01 §6 and FS-03 land.
/// </remarks>
public sealed class ResolveAptosFixtureTests
{
    /// <summary>The requests the fixture's four cells make.</summary>
    private static IReadOnlyList<FixtureRun> Runs => TextFixtures.Runs(TextFixtures.ResolveAptos);

    [Fact]
    public void The_workbook_asks_for_both_Aptos_families()
    {
        Runs.Select(static run => run.Family).Distinct(StringComparer.Ordinal)
            .ShouldBe([TextFixtures.AptosFamily, TextFixtures.AptosNarrowFamily]);
    }

    [Fact]
    public void Both_families_resolve_to_Carlito_as_missing_default()
    {
        var run = new ResolverRun(TestOptions.Default);

        foreach (FixtureRun requested in Runs)
        {
            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            resolved.Source.ShouldBe(FontSource.MetricSubstitute);
            resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
            resolved.SubstitutionReason.ShouldBe("missing-default");
            resolved.UsedBold.ShouldBe(requested.Bold);
            resolved.UsedItalic.ShouldBe(requested.Italic);
            resolved.SourceSha256.ShouldBe(
                ResolveMetricSubstFixtureTests.BundledSha256(
                    FontResolver.LastResortFamily,
                    requested.Bold,
                    requested.Italic));
        }

        run.Report.Fonts.Substitutions.ShouldBe(
        [
            new FontSubstitution(
                TextFixtures.AptosFamily,
                FontResolver.LastResortFamily,
                FontSubstitutionReason.MissingDefault),
            new FontSubstitution(
                TextFixtures.AptosNarrowFamily,
                FontResolver.LastResortFamily,
                FontSubstitutionReason.MissingDefault),
        ]);

        // W5001 once per family, and its message says what the reader will actually see. Since
        // 2026-11-28 that is glyph shapes and line breaks, and NOT column widths: FS-03 OPEN-1's
        // sweep measured Excel's own MDW for both of these families, so an Aptos Normal style now
        // gets Excel's column grid out of FS-03 §2.1's table while Carlito draws the letters.
        run.Warnings(TextWarnings.NoMetricCompatibleSubstitute)
            .Select(static warning => warning.Message)
            .ShouldBe(
            [
                "Font 'Aptos' has no metric-compatible substitute; used 'Carlito'. Glyph shapes "
                + "differ from Excel and line breaks may drift; column widths follow Excel's own "
                + "metrics for 'Aptos' where they have been measured.",
                "Font 'Aptos Narrow' has no metric-compatible substitute; used 'Carlito'. Glyph "
                + "shapes differ from Excel and line breaks may drift; column widths follow Excel's "
                + "own metrics for 'Aptos Narrow' where they have been measured.",
            ]);
        run.Warnings(TextWarnings.NoMetricCompatibleSubstitute)
            .Select(static warning => warning.Severity)
            .ShouldBe([WarningSeverity.Warn, WarningSeverity.Warn]);
        run.Report.Warnings.Count.ShouldBe(2);

        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated)
            .ShouldNotBeNull().Count.ShouldBe(Runs.Count);

        // The assertion this fixture exists for as much as the warning: a step-4 hit is not a
        // step-5/6 one, so neither family appears in fonts.missing[] (FS-06 §1's reporting
        // contract). `missing-default` names what happened to the request, not to the chain.
        run.Report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void Without_step_4_the_same_workbook_would_report_the_families_as_missing()
    {
        // The control that gives the assertion above its edge: with §3's table removed, the very
        // same requests fall past step 4 to step 5b, which is one of the steps §1 fills
        // fonts.missing[] from — and the face it lands on is the same Carlito the Aptos rows name,
        // so what §3's rows are worth here is the REPORT and not the pixels. That is the whole
        // point of the pairing: W5001 saying "no metric-compatible substitute" and an empty
        // fonts.missing[], against W5003 saying "not available" and the families listed.
        var run = new ResolverRun(
            TestOptions.Default with { MetricSubstitutions = NoMetricSubstitutions.Instance });

        foreach (FixtureRun requested in Runs)
        {
            ResolvedFont resolved = run.Resolve(requested.Family, requested.Bold, requested.Italic);

            resolved.Source.ShouldBe(FontSource.FamilyClass);
            resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        }

        run.Report.Fonts.Missing.ShouldBe([TextFixtures.AptosFamily, TextFixtures.AptosNarrowFamily]);
        run.Warnings(TextWarnings.NoMetricCompatibleSubstitute).ShouldBeEmpty();
        run.Warnings(TextWarnings.FontNotAvailable).Count.ShouldBe(2);
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull();
    }
}
