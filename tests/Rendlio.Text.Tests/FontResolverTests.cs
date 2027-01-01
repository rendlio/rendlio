using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §1's resolution pipeline: the six steps in order, the family and style rules that pick a
/// face inside a step, the fsType gate, the once-per-conversion warning cadence, and the dense
/// <c>IrFontId</c> sequence FS-08 §3 consumes.
/// </summary>
/// <remarks>
/// Every source these tests reach is one they built: a directory under the process's temp path, or
/// the injected step-2 seam. None of them reads the host's font set, for the reason FS-06 §1 turns
/// step 2 off by default — machine state must not reach the output, and a suite that let it reach
/// an assertion would be asserting the machine.
/// </remarks>
public sealed class FontResolverTests
{
    /// <summary>A family no source in this repo carries, so it always falls through to step 6.</summary>
    private const string UnknownFamily = "Rendlio Nowhere Sans";

    /// <summary>The family the style-preference cases ship, one face combination at a time.</summary>
    private const string StyledFamily = "Rendlio Styled";

    [Fact]
    public void A_bundled_family_resolves_from_the_bundled_set_and_reports_no_deviation()
    {
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(FontResolver.LastResortFamily);

        resolved.Source.ShouldBe(FontSource.Bundled);
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.SubstitutionReason.ShouldBeNull();
        resolved.UsedBold.ShouldBeFalse();
        resolved.UsedItalic.ShouldBeFalse();
        resolved.FontBytes.Length.ShouldBeGreaterThan(0);

        // The digest is the bytes', not the manifest's — but the manifest records the same bytes,
        // so the two must agree and this is the one place both are in reach.
        resolved.SourceSha256.ShouldBe(
            BundledFonts.Faces.Single(face =>
                face.Family == FontResolver.LastResortFamily && !face.Bold && !face.Italic).Sha256);

        CompatibilityReport report = run.Report;
        report.Warnings.ShouldBeEmpty();
        report.Fonts.Substitutions.ShouldBeEmpty();
        report.Fonts.Missing.ShouldBeEmpty();

        // Not silence: the faithful path records `rendered` like every other decision point in the
        // engine (FS-09 §6). FS-09 §3's convert-mode filter is what keeps it out of a conversion
        // report, and this run is in Diagnose mode so the filter is not what is being asserted.
        run.FeatureEntries.ShouldBe(FaithfulEntries.Bundled);
    }

    [Fact]
    public void A_bundled_family_resolves_its_bold_and_italic_faces_exactly()
    {
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont boldItalic = run.Resolve(FontResolver.LastResortFamily, bold: true, italic: true);

        boldItalic.Source.ShouldBe(FontSource.Bundled);
        boldItalic.UsedBold.ShouldBeTrue();
        boldItalic.UsedItalic.ShouldBeTrue();
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_family_no_source_carries_ends_at_the_bundled_sans_face()
    {
        // FS-06 §1 step 5b. The face at the end of the chain for an unmapped family is unchanged —
        // Carlito, the sans class's target and step 6's last resort — and so is every line of the
        // report: reason `fallback`, W5003, the family in fonts.missing[]. What moved is which step
        // put it there, and the step matters because 5b honours the requested STYLE where step 6
        // always hands back Regular (A_bold_request_for_an_unmapped_family_keeps_its_weight below).
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont resolved = run.Resolve(UnknownFamily);

        resolved.Source.ShouldBe(FontSource.FamilyClass);
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.UsedBold.ShouldBeFalse();
        resolved.UsedItalic.ShouldBeFalse();
        resolved.SubstitutionReason.ShouldBe("fallback");
        resolved.Requested.Family.ShouldBe(UnknownFamily);

        CompatibilityReport report = run.Report;
        report.Fonts.Substitutions.ShouldBe(
            [new FontSubstitution(UnknownFamily, FontResolver.LastResortFamily, FontSubstitutionReason.Fallback)]);
        report.Fonts.Missing.ShouldBe([UnknownFamily]);

        ReportWarning warning = run.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe($"Font '{UnknownFamily}' not available; fell back to 'Carlito'.");
        warning.Location.ShouldBe(TestLocations.Cell);

        // §3's id is deliberately absent: step 5b substituted nothing, it fell back — so
        // F-TXT-resolution carries the approximation and F-TXT-metric-subst does not.
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull();

        FeatureEntry entry = run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([TestLocations.Cell]);
        entry.Detail.ShouldNotBeNull();
    }

    [Fact]
    public void The_last_resort_warns_once_per_requested_family_and_reason()
    {
        var run = new ResolverRun(TestOptions.Default);

        // Two distinct keys of one family: memoisation cannot collapse them, so only the ledger can.
        run.Resolve(UnknownFamily);
        run.Resolve(UnknownFamily, bold: true);

        run.Warnings(TextWarnings.FontNotAvailable).Count.ShouldBe(1);

        // The substitution row is the same pair twice and collapses; the feature entry counts both
        // occurrences, because FS-09 §6 aggregates rather than deduplicates.
        run.Report.Fonts.Substitutions.Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(2);
    }

    [Fact]
    public void Two_requested_families_each_warn_once()
    {
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(UnknownFamily);
        run.Resolve("Rendlio Elsewhere Serif");

        run.Warnings(TextWarnings.FontNotAvailable).Count.ShouldBe(2);
        run.Report.Fonts.Missing.Count.ShouldBe(2);
    }

    [Fact]
    public void The_same_key_twice_is_the_same_instance_and_reports_once()
    {
        var run = new ResolverRun(TestOptions.Default);
        var key = new FontKey(UnknownFamily, Bold: false, Italic: false);

        ResolvedFont first = run.Resolver.Resolve(key, TestLocations.Cell);
        ResolvedFont second = run.Resolver.Resolve(key, TestLocations.OtherCell);

        second.ShouldBeSameAs(first);
        run.Warnings(TextWarnings.FontNotAvailable).Count.ShouldBe(1);
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated).ShouldNotBeNull().Count.ShouldBe(1);

        // The second location never reaches the report: the resolution it would have described did
        // not happen.
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Approximated)
            .ShouldNotBeNull().Locations.ShouldBe([TestLocations.Cell]);
    }

    [Fact]
    public void A_fonts_directory_face_beats_the_bundled_set()
    {
        // The one shape that can pin step 1 above step 3 rather than merely above step 6: a face in
        // the directory that declares a family the bundled set also carries. Written for this test
        // and never committed — a file named Carlito that is not Carlito has no business sitting
        // beside the vendored ones (SIL OFL Reserved Font Name).
        byte[] shadow = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(
                TextFixtures.WindowsName(1, FontResolver.LastResortFamily),
                TextFixtures.WindowsName(16, FontResolver.LastResortFamily)));

        using TempFontDirectory directory = TempFontDirectory.Create().With("shadow.ttf", shadow);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(FontResolver.LastResortFamily);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.SourceSha256.ShouldBe(Sha256(shadow));
        resolved.FontBytes.ShouldBe(shadow);
        resolved.SubstitutionReason.ShouldBeNull();
        run.Report.Warnings.ShouldBeEmpty();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe(FaithfulEntries.UserDirectory);
    }

    [Fact]
    public void The_step_that_answered_is_what_the_faithful_path_records()
    {
        // F-TXT-fonts-dir and F-TXT-system-fonts have no other visible surface: neither emits a
        // warning, neither substitutes anything, and --diagnose is where an operator reads whether
        // the directory or the platform set they opened was the source of a face
        // (docs/FEATURE-REGISTRY-TOOLING.md §6 step 6). One entry per distinct FontKey, because the
        // memo answers the rest.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(TextFixtures.SansRegular)
            .With(new FixtureFace("Styled-Regular.ttf", StyledFamily, false, false, 0));
        var fromDirectory = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));
        fromDirectory.Resolve(TextFixtures.SansFamily);
        fromDirectory.Resolve(StyledFamily);
        fromDirectory.FeatureEntries.ShouldBe(FaithfulEntries.UserDirectory);
        fromDirectory.Feature(Features.F_TXT_FontsDir, FeatureStatus.Rendered)
            .ShouldNotBeNull().Count.ShouldBe(2);

        FakeSystemFontSource platform = new FakeSystemFontSource().With(TextFixtures.SansRegular);
        var fromPlatform = new ResolverRun(
            TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });
        fromPlatform.Resolve(TextFixtures.SansFamily);
        fromPlatform.FeatureEntries.ShouldBe(FaithfulEntries.SystemFonts);

        // Step 3 records the pipeline and nothing else: F-TXT-bundled is FS-06 §2's own change's id.
        var fromBundled = new ResolverRun(TestOptions.Default);
        fromBundled.Resolve(FontResolver.LastResortFamily);
        fromBundled.FeatureEntries.ShouldBe(FaithfulEntries.Bundled);
        fromBundled.FeatureEntries.ShouldNotContain((Features.F_TXT_Bundled, FeatureStatus.Rendered));
    }

    [Fact]
    public void A_substituted_resolution_records_the_approximation_and_not_a_rendered_one()
    {
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(UnknownFamily);

        // Step 6 honoured no family, so nothing here is `rendered` — the one entry is the
        // approximation FS-06 §1's reporting contract already pins from the other side.
        run.FeatureEntries.ShouldBe([(Features.F_TXT_Resolution, FeatureStatus.Approximated)]);
    }

    [Fact]
    public void The_fonts_directory_scan_is_ordinal_case_insensitive_by_file_name()
    {
        // "B.ttf" and "a.ttf" is the pair where ordinal and ordinal-case-insensitive disagree:
        // ordinal puts 'B' (0x42) first, the FS's comparer puts 'a' first. Both faces declare the
        // same family and style, so the winner is the sort's answer and nothing else.
        var face = new FixtureFace("unused", "Rendlio Sorted", Bold: false, Italic: false, 0);
        byte[] bytes = TextFixtures.Font(face);
        byte[] other = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(
                TextFixtures.WindowsName(1, "Rendlio Sorted"),
                TextFixtures.WindowsName(2, "Regular")));

        bytes.ShouldNotBe(other, "the two faces must be distinguishable by digest");

        using TempFontDirectory directory = TempFontDirectory.Create().With("B.ttf", bytes).With("a.ttf", other);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve("Rendlio Sorted").SourceSha256.ShouldBe(Sha256(other));
    }

    [Fact]
    public void An_unparseable_file_in_the_fonts_directory_is_W5007_and_skipped()
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("broken.ttf", "this is not a font"u8.ToArray())
            .With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.UserDir);

        ReportWarning warning = run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Font file 'broken.ttf' in fonts directory could not be read; ignored.");

        // Workbook-wide: the file is a fact about the run, not about the cell whose resolution
        // happened to trigger the scan.
        warning.Location.ShouldBeNull();
    }

    [Fact]
    public void Only_the_three_stated_extensions_are_scanned()
    {
        byte[] bytes = TextFixtures.Font(TextFixtures.SansRegular);
        using TempFontDirectory directory = TempFontDirectory.Create().With("face.dat", bytes).With("face.woff2", bytes);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.FamilyClass);

        // Not scanned, so not reported either: a file the scan never looked at cannot be one it
        // could not read.
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("face.TTF")]
    [InlineData("face.Otf")]
    public void The_extension_match_is_case_insensitive(string fileName)
    {
        // A case-sensitive filesystem happily holds either spelling; a scan that matched only the
        // lowercase one would find the user's font on Windows and not on the CI runner.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(fileName, TextFixtures.Font(TextFixtures.SansRegular));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.UserDir);
    }

    [Fact]
    public void Directories_are_scanned_in_the_order_given()
    {
        byte[] first = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, "Rendlio Twice")));
        byte[] second = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(
                TextFixtures.WindowsName(1, "Rendlio Twice"),
                TextFixtures.WindowsName(2, "Regular")));

        using TempFontDirectory earlier = TempFontDirectory.Create().With("z.ttf", first);
        using TempFontDirectory later = TempFontDirectory.Create().With("a.ttf", second);

        var run = new ResolverRun(
            TestOptions.Default with { FontDirectories = [earlier.Path, later.Path] });

        // 'a.ttf' sorts before 'z.ttf', but they are in different directories: the caller's order
        // is the precedence between directories, and the FS's sort orders each one on its own.
        run.Resolve("Rendlio Twice").SourceSha256.ShouldBe(Sha256(first));
    }

    [Fact]
    public void A_fonts_directory_that_does_not_exist_contributes_nothing()
    {
        using var directory = TempFontDirectory.Create();
        string absent = Path.Combine(directory.Path, "no-such-directory");

        var run = new ResolverRun(TestOptions.WithFontsDirectory(absent));

        run.Resolve(UnknownFamily).Source.ShouldBe(FontSource.FamilyClass);
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldBeEmpty();
    }

    [Fact]
    public void Sandbox_mode_skips_the_fonts_directory()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(
            TestOptions.Sandboxed() with { FontDirectories = [directory.Path] });

        // FS-12 §12.4 admits no route to a non-bundled font under the sandbox, and the policy is
        // read rather than inferred from the options — which is the whole point, because
        // RENDLIO_FONTS_DIR arrives from the environment. Step 5b is where the request lands
        // instead, and it reaches only the bundled set, so the sandbox promise holds through it.
        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.FamilyClass);
    }

    [Fact]
    public void System_fonts_are_not_read_unless_the_flag_is_passed()
    {
        FakeSystemFontSource platform = new FakeSystemFontSource().With(TextFixtures.SansRegular);

        var off = new ResolverRun(TestOptions.Default with { SystemFonts = platform });
        off.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.FamilyClass);

        // Zero enumerations is the load-bearing half, and it covers step 5b too: 5b may read a
        // face's own OS/2 to classify it, and it reads that only from the sources this conversion
        // was allowed to consult — so a platform set behind a closed flag is not opened to answer
        // "is this family a serif" either (FS-00 §3 R4).
        platform.Enumerations.ShouldBe(0);

        var on = new ResolverRun(
            TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });
        ResolvedFont resolved = on.Resolve(TextFixtures.SansFamily);

        resolved.Source.ShouldBe(FontSource.System);
        resolved.SubstitutionReason.ShouldBeNull();
        on.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Sandbox_mode_skips_the_system_fonts_even_behind_the_flag()
    {
        FakeSystemFontSource platform = new FakeSystemFontSource().With(TextFixtures.SansRegular);
        var run = new ResolverRun(
            TestOptions.Sandboxed() with { SystemFonts = platform, UseSystemFonts = true });

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.FamilyClass);
        platform.Enumerations.ShouldBe(0);
    }

    [Fact]
    public void An_unreadable_platform_face_is_skipped_without_a_warning()
    {
        // FS-06 §1 gives step 1 W5007 and step 2 no code at all, and W5007's message names a fonts
        // directory the user did not pass.
        FakeSystemFontSource platform = new FakeSystemFontSource()
            .WithUnreadable("broken#0")
            .With(TextFixtures.SansRegular);
        var run = new ResolverRun(
            TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.System);
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_platform_face_that_opens_to_no_bytes_is_skipped()
    {
        // The failure the real step-2 source actually produces. SkiaSystemFontSource.Read answers
        // an empty array — not an exception — when CreateTypeface or OpenStream declines a face the
        // platform listed, so an empty file is the shape the scan has to survive. It reaches
        // SfntFont.Read as zero bytes, which is shorter than an offset table.
        FakeSystemFontSource platform = new FakeSystemFontSource()
            .WithNoBytes("aaa-empty#0")
            .With(TextFixtures.SansRegular);
        var run = new ResolverRun(
            TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.System);
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_platform_set_of_nothing_but_unopenable_faces_falls_through_to_the_bundled_set()
    {
        // Both step-2 failure shapes at once, and nothing else in the set: the step contributes no
        // candidate and resolution continues rather than ending on whichever one was read first.
        FakeSystemFontSource platform = new FakeSystemFontSource()
            .WithNoBytes("empty#0")
            .WithUnreadable("broken#0");
        var run = new ResolverRun(
            TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });

        run.Resolve(FontResolver.LastResortFamily).Source.ShouldBe(FontSource.Bundled);
        run.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Each_source_is_scanned_once_however_many_keys_are_resolved()
    {
        FakeSystemFontSource platform = new FakeSystemFontSource().With(TextFixtures.SansRegular);
        var run = new ResolverRun(
            TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });

        run.Resolve(TextFixtures.SansFamily);
        run.Resolve(TextFixtures.SansFamily, bold: true);
        run.Resolve(UnknownFamily);

        platform.Enumerations.ShouldBe(1);
    }

    /// <summary>What is only measured is resolved as what is drawn, with ids of its own, and the run's report does not hear of it.</summary>
    [Fact]
    public void A_resolver_that_reports_elsewhere_finds_the_same_and_looks_for_no_source_again()
    {
        FakeSystemFontSource platform = new FakeSystemFontSource().With(TextFixtures.SansRegular);
        var run = new ResolverRun(
            TestOptions.Default with { SystemFonts = platform, UseSystemFonts = true });
        ResolvedFont drawn = run.Resolve(TextFixtures.SansFamily);
        var elsewhere = new ReportBuilder(TextWarnings.Messages);

        FontResolver other = run.Resolver.ReportingTo(elsewhere);
        other.Resolve(new FontKey(UnknownFamily, false, false), TestLocations.Cell).UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        other.Resolve(new FontKey(TextFixtures.SansFamily, false, false), TestLocations.Cell).SourceSha256.ShouldBe(drawn.SourceSha256);

        other.Faces.Count.ShouldBe(2);
        platform.Enumerations.ShouldBe(1);
        run.Resolver.Faces.ShouldHaveSingleItem();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Warnings(TextWarnings.FontNotAvailable).ShouldBeEmpty();
        run.Resolve(UnknownFamily);
        run.Report.Fonts.Missing.ShouldBe([UnknownFamily], "it is told as soon as something is drawn in it");
        Should.Throw<ArgumentNullException>(() => run.Resolver.ReportingTo(null!));
    }

    [Fact]
    public void The_scan_keeps_no_face_the_workbook_did_not_ask_for()
    {
        // The scan opens every file to learn its family and keeps none of their bytes; the face a
        // resolution chooses is read again at that moment. Deleting a file the first resolution did
        // not need is what tells the two designs apart — a scan that had retained it would answer
        // from memory and the second request would resolve from the directory.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(TextFixtures.SansRegular)
            .With(new FixtureFace("Styled-Regular.ttf", StyledFamily, false, false, 0));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.UserDir);
        File.Delete(Path.Combine(directory.Path, "Styled-Regular.ttf"));

        run.Resolve(StyledFamily).Source.ShouldBe(FontSource.FamilyClass);

        // And the file that went missing is FS-06 §1 step 1's own outcome, reported where the read
        // failed rather than swallowed by the fall-through.
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem().Message
            .ShouldBe("Font file 'Styled-Regular.ttf' in fonts directory could not be read; ignored.");
    }

    [Fact]
    public void A_face_a_resolution_chose_is_read_once_and_then_held()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont first = run.Resolve(TextFixtures.SansFamily);
        File.Delete(Path.Combine(directory.Path, TextFixtures.SansRegular.FileName));

        // A second key onto the same face, with the file gone: anything but the array the first
        // resolution read would have meant a second read.
        ResolvedFont again = run.Resolve(TextFixtures.SansFamily, bold: true);

        again.Source.ShouldBe(FontSource.UserDir);
        again.FontBytes.ShouldBeSameAs(first.FontBytes);
        again.SourceSha256.ShouldBe(first.SourceSha256);
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldBeEmpty();
    }

    [Fact]
    public void A_file_that_stops_being_a_font_between_the_scan_and_the_read_is_W5007_and_skipped()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));
        string path = Path.Combine(directory.Path, TextFixtures.SansRegular.FileName);

        // The scan has not run yet; it runs on the first resolve, and the overwrite happens in
        // between only in the sense that matters — what the second read finds is not an sfnt.
        run.Resolve(FontResolver.LastResortFamily).Source.ShouldBe(FontSource.Bundled);
        File.WriteAllBytes(path, "this is no longer a font"u8.ToArray());

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.FamilyClass);
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem();
    }

    [Fact]
    public void One_unreadable_file_is_one_W5007_however_many_reads_found_it()
    {
        // The family has two faces; the Bold one is deleted after the scan, so both the Bold and
        // the BoldItalic request reach it and both fail to read it. FS-06 §1's cadence is one
        // warning per fact, and the fact is the file.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(new FixtureFace("Styled-Regular.ttf", StyledFamily, false, false, 0))
            .With(new FixtureFace("Styled-Bold.ttf", StyledFamily, true, false, 0));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(StyledFamily).Source.ShouldBe(FontSource.UserDir);
        File.Delete(Path.Combine(directory.Path, "Styled-Bold.ttf"));

        // Both fall back to the Regular face of the same family, which is either preference order's
        // answer once Bold cannot be read — so W5009 fires too, and W5007 exactly once.
        run.Resolve(StyledFamily, bold: true).UsedBold.ShouldBeFalse();
        run.Resolve(StyledFamily, bold: true, italic: true).UsedBold.ShouldBeFalse();

        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem();
    }

    [Fact]
    public void A_restricted_face_is_skipped_with_W5008_and_the_next_step_is_used()
    {
        byte[] restricted = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, FontResolver.LastResortFamily)),
            TextFixtures.FsTypeRestricted);

        using TempFontDirectory directory = TempFontDirectory.Create().With("restricted.ttf", restricted);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(FontResolver.LastResortFamily);

        // Rejected for resolution, and resolution continued: step 3 answered instead.
        resolved.Source.ShouldBe(FontSource.Bundled);
        resolved.SourceSha256.ShouldNotBe(Sha256(restricted));

        ReportWarning warning = run.Warnings(TextWarnings.EmbeddingRestricted).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldBe("Font 'Carlito' forbids embedding (fsType); not used.");
        warning.Location.ShouldBe(TestLocations.Cell);

        // The family was still honoured, by another face — so nothing was substituted.
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
    }

    [Fact]
    public void An_editable_embedding_face_is_not_rejected()
    {
        // FS-06 §1 rejects the restricted bit only when no installable or editable bit sits beside
        // it, so 0x000A — restricted plus editable — is eligible.
        byte[] editable = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, TextFixtures.SansFamily)),
            fsType: 0x000A);

        using TempFontDirectory directory = TempFontDirectory.Create().With("editable.ttf", editable);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(TextFixtures.SansFamily).Source.ShouldBe(FontSource.UserDir);
        run.Warnings(TextWarnings.EmbeddingRestricted).ShouldBeEmpty();
    }

    [Fact]
    public void W5008_fires_once_per_requested_family()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.RestrictedRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(TextFixtures.RestrictedFamily);
        run.Resolve(TextFixtures.RestrictedFamily, bold: true);

        run.Warnings(TextWarnings.EmbeddingRestricted).Count.ShouldBe(1);
    }

    [Fact]
    public void A_restricted_face_nobody_asked_for_is_not_reported()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.RestrictedRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(FontResolver.LastResortFamily);

        // FS-06 §1 puts the gate inside resolution: a font that matched no request was rejected
        // for nothing, so telling the user about it would be noise.
        run.Warnings(TextWarnings.EmbeddingRestricted).ShouldBeEmpty();
    }

    [Fact]
    public void A_restricted_face_leaves_the_rest_of_its_family_to_the_style_order()
    {
        // The two rules of Select meeting: the gate takes the exact-style face out of the family's
        // candidates, and the style-preference order then answers from what is left. The family is
        // still honoured — the gate removed a face, not a family — so FS-06 §1's reason stays null
        // and both warnings are about the same run rather than one replacing the other.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(new FixtureFace("Styled-Bold.ttf", StyledFamily, true, false, TextFixtures.FsTypeRestricted))
            .With(new FixtureFace("Styled-Regular.ttf", StyledFamily, false, false, TextFixtures.FsTypeInstallable));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(StyledFamily, bold: true);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedFamily.ShouldBe(StyledFamily);
        resolved.UsedBold.ShouldBeFalse();
        resolved.SubstitutionReason.ShouldBeNull();

        run.Warnings(TextWarnings.EmbeddingRestricted).ShouldHaveSingleItem()
            .Message.ShouldBe($"Font '{StyledFamily}' forbids embedding (fsType); not used.");
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldHaveSingleItem()
            .Message.ShouldBe($"Style bold of '{StyledFamily}' not available; used 'regular'.");

        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated).ShouldNotBeNull();
    }

    [Fact]
    public void A_family_whose_every_face_is_restricted_is_not_a_family_the_step_carries()
    {
        // The gate emptying a family entirely is the case FS-06 §1 states outright — rejected, and
        // resolution continues to the next step. No W5009 with it: the style order never ran,
        // because there was nothing of that family left for it to choose from, and a downgrade
        // reported against a family this step did not use would be a sentence about nothing.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(new FixtureFace("R-Bold.ttf", TextFixtures.RestrictedFamily, true, false, TextFixtures.FsTypeRestricted))
            .With(TextFixtures.RestrictedRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(TextFixtures.RestrictedFamily, bold: true);

        resolved.Source.ShouldBe(FontSource.FamilyClass);
        resolved.SubstitutionReason.ShouldBe(FontSubstitutionReason.Fallback.ToToken());

        // Step 5b read the refused face's own OS/2 and got nothing out of it — the fixture faces
        // state sFamilyClass 0 and an all-zero panose — so the name table answered, and it has no
        // row for this family either: sans, which is Carlito. The requested weight survives,
        // because 5b matches the class's family at the requested style.
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.UsedBold.ShouldBeTrue();

        run.Warnings(TextWarnings.EmbeddingRestricted).ShouldHaveSingleItem();
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated).ShouldBeNull();
        run.Report.Fonts.Missing.ShouldBe([TextFixtures.RestrictedFamily]);
    }

    [Fact]
    public void Every_bundled_face_is_eligible_for_embedding()
    {
        // FS-06 §1: "Bundled fonts are OFL (installable embedding) and always eligible." Read off
        // the faces themselves rather than exempted in code, so the claim is falsifiable.
        foreach (BundledFontFace face in BundledFonts.Faces)
        {
            var candidate = FontCandidate.Read(face.ResourceName, face.ReadBytes);
            candidate.Flags.EmbeddingRestricted.ShouldBeFalse(face.ResourceName);
        }
    }

    [Fact]
    public void A_missing_style_face_takes_the_preference_order_and_reports_it()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(TextFixtures.SansFamily, bold: true);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedFamily.ShouldBe(TextFixtures.SansFamily);
        resolved.UsedBold.ShouldBeFalse();
        resolved.UsedItalic.ShouldBeFalse();

        // The family was honoured, so nothing was substituted — FS-06 §1 says so in as many words.
        resolved.SubstitutionReason.ShouldBeNull();
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
        run.Report.Fonts.Missing.ShouldBeEmpty();

        ReportWarning warning = run.Warnings(TextWarnings.StyleFaceMissing).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe($"Style bold of '{TextFixtures.SansFamily}' not available; used 'regular'.");

        FeatureEntry entry = run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated)
            .ShouldNotBeNull();
        entry.Count.ShouldBe(1);
        entry.Locations.ShouldBe([TestLocations.Cell]);
        entry.Detail.ShouldNotBeNull();

        // The resolution itself stays `rendered`: FS-06 §1 says the family was honoured and the
        // reason is null, so nothing was substituted, and the deviation the downgrade does carry is
        // the entry just asserted.
        run.FeatureEntries.ShouldBe(
        [
            (Features.F_TXT_FontsDir, FeatureStatus.Rendered),
            (Features.F_TXT_Resolution, FeatureStatus.Rendered),
            (Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated),
        ]);

        // And it claims only what it did. The face that ran here is regular where the request was
        // bold, so its advances are not the request's — a `rendered` detail saying the page is the
        // one the request would have produced would contradict the `approximated` entry above it in
        // the same report. FS-06 §3.1 puts the geometry claim at the family and names this id for
        // the face; the entry list alone cannot see that, which is why the sentence is read here.
        run.Feature(Features.F_TXT_Resolution, FeatureStatus.Rendered).ShouldNotBeNull()
            .Detail.ShouldNotBeNull()
            .ShouldContain(
                Features.F_TXT_SyntheticStyle,
                customMessage: "the resolution detail covers downgraded occurrences too, so it must "
                    + "name the id that carries the style deviation");
    }

    [Fact]
    public void W5009_distinguishes_two_missing_styles_of_one_family()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(TextFixtures.SansFamily, bold: true);
        run.Resolve(TextFixtures.SansFamily, italic: true);
        run.Resolve(TextFixtures.SansFamily, bold: true, italic: true);

        // Three different sentences, so three warnings — the ledger's subject carries the style
        // because the message does.
        run.Warnings(TextWarnings.StyleFaceMissing).Select(static warning => warning.Message).ShouldBe(
        [
            $"Style bold italic of '{TextFixtures.SansFamily}' not available; used 'regular'.",
            $"Style bold of '{TextFixtures.SansFamily}' not available; used 'regular'.",
            $"Style italic of '{TextFixtures.SansFamily}' not available; used 'regular'.",
        ], ignoreOrder: true);

        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated)
            .ShouldNotBeNull().Count.ShouldBe(3);
    }

    [Fact]
    public void The_warning_ledger_keys_on_the_requested_spelling()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolver.Resolve(new FontKey(TextFixtures.SansFamily, true, false), TestLocations.Cell);
        run.Resolver.Resolve(
            new FontKey(TextFixtures.SansFamily.ToUpperInvariant(), true, false),
            TestLocations.OtherCell);

        // Two spellings are two sentences: the message names the family as the workbook wrote it,
        // so folding them would show the user one spelling they used and hide another. Ordinal
        // throughout, which is what ReportBuilder's own fonts.missing[] set and its substitution
        // deduplication already are.
        run.Warnings(TextWarnings.StyleFaceMissing).Select(static warning => warning.Message).ShouldBe(
        [
            $"Style bold of '{TextFixtures.SansFamily}' not available; used 'regular'.",
            $"Style bold of '{TextFixtures.SansFamily.ToUpperInvariant()}' not available; used 'regular'.",
        ], ignoreOrder: true);
    }

    [Theory]
    [InlineData("RB", true, false)]
    [InlineData("RI", false, true)]
    [InlineData("RBI", true, false)]
    [InlineData("R", false, false)]
    public void A_bold_italic_request_takes_the_bold_face_then_the_italic_one_then_the_regular(
        string shipped,
        bool usedBold,
        bool usedItalic)
    {
        // Excel's order, printed with the families of this kind that Windows and Office bring: Tahoma has no
        // italic, Calibri Light no bold, Garamond only no bold italic (FS-06 §1).
        using var directory = TempFontDirectory.Create();
        foreach (char style in shipped)
        {
            directory.With(new FixtureFace($"Styled-{style}.ttf", StyledFamily, style == 'B', style == 'I', 0));
        }

        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(StyledFamily, bold: true, italic: true);

        resolved.UsedBold.ShouldBe(usedBold);
        resolved.UsedItalic.ShouldBe(usedItalic);

        // What the face lacks is drawn, and nothing it has already.
        resolved.Synthetic.ShouldBe(
            (usedBold ? SyntheticStyle.None : SyntheticStyle.Bold)
            | (usedItalic ? SyntheticStyle.None : SyntheticStyle.Oblique));
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldHaveSingleItem().Message.ShouldBe(
            $"Style bold italic of '{StyledFamily}' not available; used "
            + $"'{TextWarnings.DescribeStyle(usedBold, usedItalic)}'.");
    }

    [Fact]
    public void Bold_answers_when_regular_is_absent()
    {
        // The family ships all three non-Regular faces, so a Regular request misses its exact face
        // and the order has Bold, Italic and BoldItalic to choose from. Bold wins.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(new FixtureFace("Styled-Bold.ttf", StyledFamily, true, false, 0))
            .With(new FixtureFace("Styled-Italic.ttf", StyledFamily, false, true, 0))
            .With(new FixtureFace("Styled-BoldItalic.ttf", StyledFamily, true, true, 0));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(StyledFamily);

        resolved.Source.ShouldBe(FontSource.UserDir);
        resolved.UsedBold.ShouldBeTrue();
        resolved.UsedItalic.ShouldBeFalse();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void Italic_answers_when_regular_and_bold_are_both_absent(bool bold, bool italic)
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(new FixtureFace("Styled-Italic.ttf", StyledFamily, false, true, 0))
            .With(new FixtureFace("Styled-BoldItalic.ttf", StyledFamily, true, true, 0));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(StyledFamily, bold, italic);

        resolved.UsedBold.ShouldBeFalse();
        resolved.UsedItalic.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Bold_italic_answers_when_it_is_the_only_face(bool bold, bool italic)
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(new FixtureFace("Styled-BoldItalic.ttf", StyledFamily, true, true, 0));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(StyledFamily, bold, italic);

        resolved.UsedBold.ShouldBeTrue();
        resolved.UsedItalic.ShouldBeTrue();
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldHaveSingleItem();
    }

    [Fact]
    public void An_exact_style_match_reports_nothing()
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(new FixtureFace("Styled-Regular.ttf", StyledFamily, false, false, 0))
            .With(new FixtureFace("Styled-Bold.ttf", StyledFamily, true, false, 0));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve(StyledFamily, bold: true).UsedBold.ShouldBeTrue();
        run.Report.Warnings.ShouldBeEmpty();
        run.FeatureEntries.ShouldBe(FaithfulEntries.UserDirectory);
    }

    [Fact]
    public void An_exact_style_face_wins_even_when_it_sorts_after_another_face_of_its_family()
    {
        // The case above cannot tell the exact-style pass from "first family match wins": its Bold
        // face is also first in scan order. Here the two answers differ — "Alpha-Regular.ttf" sorts
        // first and "Zulu-Bold.ttf" is the exact match — so only one of them can produce this.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(new FixtureFace("Alpha-Regular.ttf", StyledFamily, false, false, 0))
            .With(new FixtureFace("Zulu-Bold.ttf", StyledFamily, true, false, 0));
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(StyledFamily, bold: true);

        resolved.UsedBold.ShouldBeTrue();
        run.Warnings(TextWarnings.StyleFaceMissing).ShouldBeEmpty();
        run.Feature(Features.F_TXT_SyntheticStyle, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Theory]
    [InlineData("rendlio fixture sans")]
    [InlineData("RENDLIO FIXTURE SANS")]
    [InlineData("  Rendlio Fixture Sans  ")]
    public void Family_matching_folds_case_and_trims(string requested)
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont resolved = run.Resolve(requested);

        resolved.Source.ShouldBe(FontSource.UserDir);

        // The requested spelling reaches the IR with its case intact and its padding gone: FS-06
        // §1 matches trimmed, so the padding was never part of the family, and FS-08 §3 calls
        // fonts[].family "resolved family actually used". Case is untouched, because §1's reporting
        // contract turns on UsedFamily != Requested.Family and the font's own spelling would make a
        // case difference read as a substitution.
        resolved.UsedFamily.ShouldBe(requested.Trim());
        resolved.Requested.Family.ShouldBe(requested.Trim());
        FontResolver.ToIrFont(resolved).Family.ShouldBe(requested.Trim());
        run.Report.Fonts.Substitutions.ShouldBeEmpty();
    }

    [Fact]
    public void A_padded_spelling_and_a_bare_one_are_one_row()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont bare = run.Resolve(TextFixtures.SansFamily);
        ResolvedFont padded = run.Resolve("  " + TextFixtures.SansFamily + " ");

        // Two FontKeys, so two memo entries — but one family, so one fonts[] row and one id. The
        // padding is the only thing separating the two requests, and §1 already decided it does not
        // separate families.
        padded.IrFontId.ShouldBe(bare.IrFontId);
        run.Resolver.ToIrFonts().ShouldHaveSingleItem().Family.ShouldBe(TextFixtures.SansFamily);
    }

    [Fact]
    public void A_family_named_only_in_name_id_16_matches()
    {
        byte[] face = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(
                TextFixtures.WindowsName(1, "Rendlio Legacy Family"),
                TextFixtures.WindowsName(16, "Rendlio Typographic Family")));

        using TempFontDirectory directory = TempFontDirectory.Create().With("typographic.ttf", face);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve("Rendlio Typographic Family").Source.ShouldBe(FontSource.UserDir);
        run.Resolve("Rendlio Legacy Family").Source.ShouldBe(FontSource.UserDir);
    }

    [Fact]
    public void A_family_named_only_in_a_Macintosh_record_matches()
    {
        // Mac OS Roman agrees with ASCII below U+0080, so an all-ASCII Macintosh record is read.
        byte[] face = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(TextFixtures.MacintoshName(1, "Rendlio Mac Only")));

        using TempFontDirectory directory = TempFontDirectory.Create().With("mac.ttf", face);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolve("Rendlio Mac Only").Source.ShouldBe(FontSource.UserDir);
    }

    [Fact]
    public void A_font_is_found_by_its_Macintosh_name_too_until_another_one_has_that_name_for_Windows()
    {
        // Candara Light: "Candara Light" in its Windows records, "Candara" in its Macintosh one.
        byte[] light = TextFixtures.FaceNamed(SyntheticSfnt.NameTable(
            TextFixtures.MacintoshName(1, "Rendlio Sans"),
            TextFixtures.WindowsName(1, "Rendlio Sans Light")));
        byte[] regular = TextFixtures.FaceNamed(
            SyntheticSfnt.NameTable(TextFixtures.WindowsName(1, "Rendlio Sans")));

        using TempFontDirectory directory = TempFontDirectory.Create().With("a-light.ttf", light);
        var alone = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        alone.Resolve("Rendlio Sans").FontBytes.ShouldBe(light);
        alone.Resolve("Rendlio Sans Light").FontBytes.ShouldBe(light);
        alone.Report.Warnings.ShouldBeEmpty();

        directory.With("b-regular.ttf", regular);
        var both = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        both.Resolve("Rendlio Sans").FontBytes.ShouldBe(regular);
        both.Resolve("Rendlio Sans Light").FontBytes.ShouldBe(light);
        both.Report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Step_4_runs_before_step_6_and_reports_its_own_reason()
    {
        FakeMetricSubstitutionTable table = new FakeMetricSubstitutionTable()
            .With("Calibri", FontResolver.LastResortFamily, FontSubstitutionReason.MetricSubstitute);
        var run = new ResolverRun(TestOptions.Default with { MetricSubstitutions = table });

        ResolvedFont resolved = run.Resolve("Calibri", bold: true);

        resolved.Source.ShouldBe(FontSource.MetricSubstitute);
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.UsedBold.ShouldBeTrue();
        resolved.SubstitutionReason.ShouldBe("metric-substitute");

        run.Report.Fonts.Substitutions.ShouldBe(
            [new FontSubstitution("Calibri", FontResolver.LastResortFamily, FontSubstitutionReason.MetricSubstitute)]);

        // Only step 5 and step 6 append to fonts.missing[] — a metric substitute was found.
        run.Report.Fonts.Missing.ShouldBeEmpty();

        ReportWarning warning = run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldHaveSingleItem();
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Font 'Calibri' substituted by metric-compatible 'Carlito'.");
    }

    [Theory]
    [InlineData(FontSubstitutionReason.MissingDefault, TextWarnings.NoMetricCompatibleSubstitute, WarningSeverity.Warn)]
    [InlineData(FontSubstitutionReason.Fallback, TextWarnings.FontNotAvailable, WarningSeverity.Warn)]
    [InlineData(FontSubstitutionReason.MetricSubstitute, TextWarnings.MetricCompatibleSubstitution, WarningSeverity.Info)]
    public void Each_substitution_reason_carries_the_code_and_severity_FS_06_pairs_with_it(
        FontSubstitutionReason reason,
        string code,
        WarningSeverity severity)
    {
        FakeMetricSubstitutionTable table = new FakeMetricSubstitutionTable().With("Aptos", FontResolver.LastResortFamily, reason);
        var run = new ResolverRun(TestOptions.Default with { MetricSubstitutions = table });

        run.Resolve("Aptos");

        run.Warnings(code).ShouldHaveSingleItem().Severity.ShouldBe(severity);
    }

    [Theory]
    [InlineData(FontSubstitutionReason.MissingDefault, FeatureStatus.Approximated)]
    [InlineData(FontSubstitutionReason.Fallback, FeatureStatus.Approximated)]
    [InlineData(FontSubstitutionReason.MetricSubstitute, FeatureStatus.Rendered)]
    public void Each_substitution_reason_carries_the_compat_grade_FS_06_section_3_1_gives_it(
        FontSubstitutionReason reason,
        FeatureStatus grade)
    {
        // The companion of the warning table above, over the same column and the whole of it. FS-06
        // §3.1 grades a substitution by what it changed and reads the answer off `Reason`, so the
        // mapping is a table with one row per declared reason — and the suite otherwise pins it three
        // times by example, in three assemblies, each through one family that happens to take that
        // reason. That leaves the rule itself unstated: a fourth reason added to the enum, or a
        // narrowing of §3.1 to some subset of `metric-substitute`, is a silent edit to every one of
        // those examples' premise and to none of their assertions.
        //
        // Driven through the fake §3 table for the reason the real one cannot produce at step 4:
        // `fallback` reaches `F-TXT-metric-subst` only from a §3 row that declares it, and the
        // bundled table declares none, so this is the one place that write is exercised at all.
        FakeMetricSubstitutionTable table = new FakeMetricSubstitutionTable().With("Aptos", FontResolver.LastResortFamily, reason);
        var run = new ResolverRun(TestOptions.Default with { MetricSubstitutions = table });

        run.Resolve("Aptos").Source.ShouldBe(FontSource.MetricSubstitute);

        // Both ids, because §3.1 moves both and a rule that reached only §1's would put a
        // `rendered` resolution beside an `approximated` mapping of the same substitution — one
        // report contradicting itself, which FS-09 §6 forbids.
        run.FeatureEntries.ShouldBe(
            [
                (Features.F_TXT_MetricSubst, grade),
                (Features.F_TXT_Resolution, grade),
            ],
            "the whole features[] block, so the grade is pinned as the only one recorded rather "
            + "than as one present among others");

        // And the detail moves with it: FS-09 §6 makes `detail` the rule that fired, and after
        // §3.1 the two grades are two rules. Read as "a sentence is there and it cites the section
        // that chose it", not as a literal, so the wording stays the implementer's to edit.
        foreach (string id in new[] { Features.F_TXT_MetricSubst, Features.F_TXT_Resolution })
        {
            run.Feature(id, grade).ShouldNotBeNull(id).Detail.ShouldNotBeNull(id)
                .ShouldContain("fonts.substitutions[]", customMessage: id);
        }
    }

    [Fact]
    public void A_step_4_row_whose_family_no_source_carries_falls_past_step_4()
    {
        // A §3 row may only name a family §2 bundles, and this is what happens when one does not:
        // step 4 finds the row, fails to match its substitute through step 3, and the request
        // carries on down the chain as though the row were not there — reported as the fall-past it
        // is, with no metric-substitute claim anywhere in the report.
        FakeMetricSubstitutionTable table = new FakeMetricSubstitutionTable()
            .With("Calibri", "Rendlio Not Bundled", FontSubstitutionReason.MetricSubstitute);
        var run = new ResolverRun(TestOptions.Default with { MetricSubstitutions = table });

        ResolvedFont resolved = run.Resolve("Calibri");

        resolved.Source.ShouldBe(FontSource.FamilyClass);
        resolved.SubstitutionReason.ShouldBe("fallback");
        run.Report.Fonts.Missing.ShouldBe(["Calibri"]);
        run.Feature(Features.F_TXT_MetricSubst, FeatureStatus.Approximated).ShouldBeNull();
    }

    [Fact]
    public void The_empty_step_4_table_declines_every_family()
    {
        // The opt-out, not the default: FS-06 §1 lists step 4 as a step of the pipeline, so
        // FontResolverOptions defaults to the §3 table (MetricSubstitutionTableTests) and this one
        // is how a suite asks what the other five steps do on their own.
        NoMetricSubstitutions.Instance.Map("Calibri").ShouldBeNull();

        var run = new ResolverRun(
            TestOptions.Default with { MetricSubstitutions = NoMetricSubstitutions.Instance });

        ResolvedFont resolved = run.Resolve("Calibri");

        // Step 5b catches it, and — because no source carries Calibri and the name table has no row
        // for it — answers with the sans class, which is the very face §3's Calibri row would have
        // named. Same bytes, different claim: `fallback` and W5003 with the family in
        // fonts.missing[], where step 4 would have said `metric-substitute` and W5002 and left the
        // list empty. That difference is the whole of what step 4 is worth.
        resolved.Source.ShouldBe(FontSource.FamilyClass);
        resolved.UsedFamily.ShouldBe(FontResolver.LastResortFamily);
        resolved.SubstitutionReason.ShouldBe(FontSubstitutionReason.Fallback.ToToken());
        run.Report.Fonts.Missing.ShouldBe(["Calibri"]);
        run.Warnings(TextWarnings.MetricCompatibleSubstitution).ShouldBeEmpty();
    }

    [Fact]
    public void IrFontIds_are_dense_zero_based_and_in_first_use_order()
    {
        var run = new ResolverRun(TestOptions.Default);

        run.Resolve(FontResolver.LastResortFamily, bold: true).IrFontId.ShouldBe(0);
        run.Resolve(FontResolver.LastResortFamily).IrFontId.ShouldBe(1);
        run.Resolve("Caladea", italic: true).IrFontId.ShouldBe(2);

        run.Resolver.Faces.Select(static face => face.IrFontId).ShouldBe([0, 1, 2]);
        run.Resolver.ToIrFonts().Select(static font => font.Id).ShouldBe([0, 1, 2]);
    }

    [Fact]
    public void Two_families_that_end_at_the_same_face_share_one_id()
    {
        var run = new ResolverRun(TestOptions.Default);

        ResolvedFont first = run.Resolve(UnknownFamily);
        ResolvedFont second = run.Resolve("Rendlio Elsewhere Serif");

        // Both are Carlito Regular by step 6, and IrFont carries the used family — so one row.
        second.IrFontId.ShouldBe(first.IrFontId);
        run.Resolver.Faces.Count.ShouldBe(1);
        run.Resolver.ToIrFonts().Count.ShouldBe(1);
    }

    [Fact]
    public void Two_spellings_of_one_honoured_family_are_two_rows()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(TextFixtures.SansRegular);
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        ResolvedFont exact = run.Resolve(TextFixtures.SansFamily);
        ResolvedFont shouted = run.Resolve(TextFixtures.SansFamily.ToUpperInvariant());

        // Same bytes, different IrFont.Family — and fonts[] describes what will be drawn, so the
        // two rows are the honest answer rather than an accident of the memo key.
        exact.SourceSha256.ShouldBe(shouted.SourceSha256);
        shouted.IrFontId.ShouldNotBe(exact.IrFontId);
        run.Resolver.ToIrFonts().Select(static font => font.Family)
            .ShouldBe([TextFixtures.SansFamily, TextFixtures.SansFamily.ToUpperInvariant()]);
    }

    [Fact]
    public void GetFace_returns_the_face_behind_an_id()
    {
        var run = new ResolverRun(TestOptions.Default);
        ResolvedFont resolved = run.Resolve(FontResolver.LastResortFamily, bold: true);

        // The accessor FS-07 §11 names for the fontId lookup: an IR TextRun's fontId back to bytes.
        ResolvedFont face = run.Resolver.GetFace(resolved.IrFontId);
        face.ShouldBeSameAs(resolved);
        face.FontBytes.ShouldBeSameAs(resolved.FontBytes);
    }

    [Fact]
    public void GetFace_refuses_an_id_resolution_has_not_assigned()
    {
        var run = new ResolverRun(TestOptions.Default);
        run.Resolve(FontResolver.LastResortFamily);

        Should.Throw<ArgumentOutOfRangeException>(() => run.Resolver.GetFace(1));
        Should.Throw<ArgumentOutOfRangeException>(() => run.Resolver.GetFace(-1));
    }

    [Fact]
    public void The_face_list_is_a_snapshot_and_not_a_view()
    {
        var run = new ResolverRun(TestOptions.Default);
        run.Resolve(FontResolver.LastResortFamily);

        IReadOnlyList<ResolvedFont> taken = run.Resolver.Faces;
        run.Resolve(FontResolver.LastResortFamily, bold: true);

        // FS-08 §3's fonts[] is read once layout has finished naming fontIds, and a caller holding
        // the live list while another sheet resolves a new family would be iterating a list being
        // mutated. What Faces hands out is a copy, so the second resolution cannot reach it.
        taken.ShouldHaveSingleItem();
        run.Resolver.Faces.Count.ShouldBe(2);
    }

    [Fact]
    public void ToIrFont_carries_the_used_family_weight_italic_and_digest()
    {
        var run = new ResolverRun(TestOptions.Default);
        ResolvedFont regular = run.Resolve(FontResolver.LastResortFamily);
        ResolvedFont boldItalic = run.Resolve(FontResolver.LastResortFamily, bold: true, italic: true);

        FontResolver.ToIrFont(regular).ShouldBe(
            new IrFont(regular.IrFontId, "Carlito", 400, Italic: false, regular.SourceSha256));
        FontResolver.ToIrFont(boldItalic).ShouldBe(
            new IrFont(boldItalic.IrFontId, "Carlito", 700, Italic: true, boldItalic.SourceSha256));
    }

    [Fact]
    public void ToIrFont_of_a_substituted_face_names_the_used_family()
    {
        var run = new ResolverRun(TestOptions.Default);
        ResolvedFont resolved = run.Resolve(UnknownFamily);

        // fonts[] describes what will be drawn and embedded; what was asked for is in the compat
        // report's fonts.substitutions[].
        FontResolver.ToIrFont(resolved).Family.ShouldBe(FontResolver.LastResortFamily);
    }

    [Fact]
    public void Two_resolvers_over_the_same_directory_produce_identical_faces_and_ids()
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(TextFixtures.SansRegular)
            .With(new FixtureFace("Styled-Bold.ttf", StyledFamily, true, false, 0))
            .With(new FixtureFace("Styled-Italic.ttf", StyledFamily, false, true, 0));

        FontKey[] requests =
        [
            new(TextFixtures.SansFamily, false, false),
            new(StyledFamily, false, false),
            new(UnknownFamily, true, false),
            new(TextFixtures.SansFamily, true, false),
            new(StyledFamily, true, false),
        ];

        (IReadOnlyList<ResolvedFont> First, CompatibilityReport FirstReport) = Run(directory.Path, requests);
        (IReadOnlyList<ResolvedFont> Second, CompatibilityReport SecondReport) = Run(directory.Path, requests);

        for (int index = 0; index < requests.Length; index++)
        {
            ResolvedFont first = First[index];
            ResolvedFont second = Second[index];

            second.IrFontId.ShouldBe(first.IrFontId);
            second.Requested.ShouldBe(first.Requested);
            second.UsedFamily.ShouldBe(first.UsedFamily);
            second.UsedBold.ShouldBe(first.UsedBold);
            second.UsedItalic.ShouldBe(first.UsedItalic);
            second.Source.ShouldBe(first.Source);
            second.SubstitutionReason.ShouldBe(first.SubstitutionReason);
            second.SourceSha256.ShouldBe(first.SourceSha256);
            second.FontBytes.ShouldBe(first.FontBytes);
        }

        // The whole report, serialized: byte-identical is what FS-00 §3 R4 claims, and the canonical
        // writer is the only thing that can check all of it at once — warnings, substitutions,
        // missing families, feature counts and every ordering rule that applies to them.
        CompatibilityReportSerializer.ToJson(SecondReport)
            .ShouldBe(CompatibilityReportSerializer.ToJson(FirstReport));
    }

    [Fact]
    public void Concurrent_resolutions_of_one_key_are_one_face_one_id_and_one_report_entry()
    {
        // The resolver synchronises because FS-09 OPEN-3 names FS-03's per-sheet layout as the
        // likely first concurrent recorder, and ReportBuilder is thread-safe for the same reason.
        // Without the lock the memo hands two threads two faces for one key — and, worse, Create
        // reads and appends to _faces unsynchronised, so one face takes two IrFontIds and FS-08
        // §3's fonts[] carries a duplicate row.
        var run = new ResolverRun(TestOptions.Default);
        var key = new FontKey(UnknownFamily, false, false);
        var resolved = new ResolvedFont[Workers];

        Parallel.For(0, resolved.Length, index =>
            resolved[index] = run.Resolver.Resolve(key, TestLocations.Cell));

        foreach (ResolvedFont face in resolved)
        {
            face.ShouldBeSameAs(resolved[0]);
        }

        run.Resolver.Faces.ShouldHaveSingleItem();
        run.Resolver.ToIrFonts().ShouldHaveSingleItem().Id.ShouldBe(0);

        // The once-per-conversion cadence is the ledger's, and the ledger is inside the same lock:
        // one W5003, one substitutions[] row and one missing[] entry however many threads asked.
        run.Warnings(TextWarnings.FontNotAvailable).ShouldHaveSingleItem();
        run.Report.Fonts.Substitutions.ShouldHaveSingleItem();
        run.Report.Fonts.Missing.ShouldHaveSingleItem();
    }

    [Fact]
    public void Concurrent_resolutions_of_distinct_keys_produce_a_dense_id_sequence()
    {
        // Every face of the bundled set, asked for from every worker at once. Which face takes
        // which id is not asserted and cannot be: FS-06 §1 assigns ids in first-use order, and
        // first use across threads is a race — a sequential caller is what makes the order a
        // stated one. What must hold under contention is the shape FS-08 §3 defines: dense,
        // 0-based, one id per distinct face and no id twice.
        var run = new ResolverRun(TestOptions.Default);
        FontKey[] keys =
        [
            .. BundledFonts.Faces.Select(face => new FontKey(face.Family, face.Bold, face.Italic)),
        ];

        Parallel.For(0, Workers, index =>
        {
            foreach (FontKey key in keys)
            {
                run.Resolver.Resolve(key, TestLocations.Cell);
            }
        });

        IReadOnlyList<IrFont> fonts = run.Resolver.ToIrFonts();
        fonts.Count.ShouldBe(keys.Length);
        fonts.Select(static font => font.Id).ShouldBe(Enumerable.Range(0, keys.Length));
        fonts.Select(static font => font.SourceSha256).Distinct(StringComparer.Ordinal)
            .Count().ShouldBe(keys.Length);

        // The accessor FS-07 §11 calls has to answer for every id the run assigned.
        foreach (IrFont font in fonts)
        {
            run.Resolver.GetFace(font.Id).SourceSha256.ShouldBe(font.SourceSha256);
        }
    }

    /// <summary>How many threads the concurrency cases resolve from.</summary>
    private const int Workers = 32;

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("	  ")]
    public void A_request_with_no_family_is_refused(string family)
    {
        // Whitespace counts as none: FS-06 §1 matches trimmed, so a family padded down to nothing can
        // match nothing, and the producer that built the key is where that is a defect.
        var run = new ResolverRun(TestOptions.Default);

        Should.Throw<ArgumentException>(() =>
            run.Resolver.Resolve(new FontKey(family, false, false), TestLocations.Cell));
    }

    [Fact]
    public void Resolve_refuses_a_null_key_or_location()
    {
        var run = new ResolverRun(TestOptions.Default);

        Should.Throw<ArgumentNullException>(() => run.Resolver.Resolve(null!, TestLocations.Cell));
        Should.Throw<ArgumentNullException>(() =>
            run.Resolver.Resolve(new FontKey("Carlito", false, false), null!));
    }

    [Fact]
    public void The_resolver_refuses_null_construction_arguments()
    {
        Should.Throw<ArgumentNullException>(() =>
            new FontResolver(null!, new ReportBuilder(TextWarnings.Messages)));
        Should.Throw<ArgumentNullException>(() => new FontResolver(TestOptions.Default, null!));
        Should.Throw<ArgumentNullException>(() => FontResolver.ToIrFont(null!));
    }

    [Fact]
    public void A_font_file_handle_refuses_a_nameless_or_readerless_construction()
    {
        // Public and therefore forever: FontFileHandle is what a host implementing
        // ISystemFontSource builds, and both members are load-bearing — the name is W5007's
        // argument and the key FS-06 §1 step 1 sorts on, so a source offering an unnamed handle
        // would make the scan order depend on nothing.
        Should.Throw<ArgumentNullException>(() => new FontFileHandle(null!, static () => []));
        Should.Throw<ArgumentException>(() => new FontFileHandle(string.Empty, static () => []));
        Should.Throw<ArgumentNullException>(() => new FontFileHandle("face.ttf", null!));
    }

    private static (IReadOnlyList<ResolvedFont> Faces, CompatibilityReport Report) Run(
        string directory,
        IReadOnlyList<FontKey> requests)
    {
        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory));
        List<ResolvedFont> resolved = [.. requests.Select(key => run.Resolver.Resolve(key, TestLocations.Cell))];
        return (resolved, run.Report);
    }

    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
}
