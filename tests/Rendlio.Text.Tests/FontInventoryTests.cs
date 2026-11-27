using Rendlio.Report;

namespace Rendlio.Text.Tests;

/// <summary>
/// <see cref="FontResolver.Inventory"/> — the enumeration FS-10 §3's <c>fonts list</c> renders:
/// the same sources FS-06 §1 resolves over, in the same order, behind the same gates.
/// </summary>
public sealed class FontInventoryTests
{
    private static readonly FixtureFace Installable =
        new("aaa-installable.ttf", "Rendlio Inventory Installable", Bold: false, Italic: false, FsType: 0);

    private static readonly FixtureFace Restricted =
        new("bbb-restricted.ttf", "Rendlio Inventory Restricted", Bold: false, Italic: false, FsType: 2);

    [Fact]
    public void The_bundled_eight_are_always_listed_and_never_gated()
    {
        // FS-06 §1 scopes the fsType gate to steps 1–2, and §2's faces are OFL.
        IReadOnlyList<FontFaceListing> listing = new ResolverRun(TestOptions.Default).Resolver.Inventory();

        listing.Count.ShouldBe(BundledFonts.Faces.Count);
        listing.ShouldAllBe(face => face.Source == FontSource.Bundled);
        listing.ShouldAllBe(face => !face.EmbeddingRestricted);

        listing.Select(static face => face.Location)
            .ShouldBe([.. BundledFonts.Faces.Select(static face => face.ResourceName)]);
    }

    [Fact]
    public void The_bundled_order_is_the_manifests_own()
    {
        // BundledFonts documents its order as part of the contract, and the resolver walks it
        // unsorted — so the table a user pastes is the order resolution would try.
        new ResolverRun(TestOptions.Default).Resolver.Inventory()
            .Select(static face => (face.Family, face.Bold, face.Italic))
            .ShouldBe([.. BundledFonts.Faces.Select(static face => (face.Family, face.Bold, face.Italic))]);
    }

    [Fact]
    public void A_user_directory_is_listed_first_and_carries_the_files_full_path()
    {
        using TempFontDirectory directory = TempFontDirectory.Create().With(Installable);

        IReadOnlyList<FontFaceListing> listing =
            new ResolverRun(TestOptions.WithFontsDirectory(directory.Path)).Resolver.Inventory();

        listing[0].Source.ShouldBe(FontSource.UserDir, "FS-06 §1 resolves step 1 before step 3.");
        listing[0].Family.ShouldBe(Installable.Family);
        listing[0].Location.ShouldBe(Path.Combine(directory.Path, Installable.FileName));

        listing.Skip(1).ShouldAllBe(face => face.Source == FontSource.Bundled);
    }

    [Fact]
    public void Two_directories_are_listed_in_the_order_they_were_given()
    {
        // The precedence between directories is the caller's order — what a repeatable
        // `--fonts-dir` means — and within one it is FS-06 §1 step 1's ordinal-case-insensitive
        // file-name sort.
        using TempFontDirectory first = TempFontDirectory.Create().With(Installable);
        using TempFontDirectory second = TempFontDirectory.Create().With(Restricted);

        IReadOnlyList<FontFaceListing> listing = new ResolverRun(
            TestOptions.Default with { FontDirectories = [first.Path, second.Path] })
            .Resolver.Inventory();

        listing[0].Location.ShouldBe(Path.Combine(first.Path, Installable.FileName));
        listing[1].Location.ShouldBe(Path.Combine(second.Path, Restricted.FileName));
    }

    [Fact]
    public void Files_in_one_directory_are_listed_in_FS06_section_1_step_1s_sort_order()
    {
        // Two faces whose names sort the other way round from the order they were written, so the
        // assertion cannot pass on enumeration order.
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With(Restricted)
            .With(Installable);

        new ResolverRun(TestOptions.WithFontsDirectory(directory.Path)).Resolver.Inventory()
            .Where(static face => face.Source == FontSource.UserDir)
            .Select(static face => Path.GetFileName(face.Location))
            .ShouldBe([Installable.FileName, Restricted.FileName]);
    }

    [Fact]
    public void A_restricted_face_is_listed_and_flagged_rather_than_dropped()
    {
        // FS-06 §1's fsType gate keeps it out of resolution; FS-10 §3 makes this command a support
        // tool, and silence about a file the user can see on disk is the one unusable answer.
        using TempFontDirectory directory = TempFontDirectory.Create().With(Restricted);

        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        FontFaceListing listed = run.Resolver.Inventory()
            .Where(static face => face.Source == FontSource.UserDir)
            .ToList()
            .ShouldHaveSingleItem();

        listed.EmbeddingRestricted.ShouldBeTrue();

        // And the gate is the same one: a resolution of that family does not use the face.
        run.Resolve(Restricted.Family).Source.ShouldNotBe(FontSource.UserDir);
    }

    [Fact]
    public void System_fonts_are_listed_only_behind_the_flag()
    {
        FakeSystemFontSource source = new FakeSystemFontSource().With(Installable);

        new ResolverRun(TestOptions.Default with { SystemFonts = source }).Resolver.Inventory()
            .ShouldAllBe(face => face.Source == FontSource.Bundled);
        source.Enumerations.ShouldBe(0, "step 2 is not touched while the flag is off.");

        IReadOnlyList<FontFaceListing> withFlag = new ResolverRun(
            TestOptions.Default with { SystemFonts = source, UseSystemFonts = true })
            .Resolver.Inventory();

        withFlag[0].Source.ShouldBe(FontSource.System);
        withFlag[0].Family.ShouldBe(Installable.Family);
    }

    [Fact]
    public void The_sandbox_skips_steps_1_and_2_from_the_capability_and_not_from_the_options()
    {
        // FS-12 §16.1–2, §12.4: a sandboxed run reaches bundled fonts only, even when the options
        // name a directory and ask for the platform's set.
        using TempFontDirectory directory = TempFontDirectory.Create().With(Installable);

        IReadOnlyList<FontFaceListing> listing = new ResolverRun(TestOptions.Sandboxed() with
        {
            FontDirectories = [directory.Path],
            SystemFonts = new FakeSystemFontSource().With(Installable),
            UseSystemFonts = true,
        }).Resolver.Inventory();

        listing.ShouldAllBe(face => face.Source == FontSource.Bundled);
        listing.Count.ShouldBe(BundledFonts.Faces.Count);
    }

    [Fact]
    public void A_file_the_scan_cannot_read_is_absent_from_the_listing_and_reported_as_W5007()
    {
        using TempFontDirectory directory = TempFontDirectory.Create()
            .With("broken.ttf", [0x00, 0x01, 0x02, 0x03]);

        var run = new ResolverRun(TestOptions.WithFontsDirectory(directory.Path));

        run.Resolver.Inventory().ShouldAllBe(face => face.Source == FontSource.Bundled);
        run.Warnings(TextWarnings.FontFileUnreadable).ShouldHaveSingleItem()
            .Message.ShouldContain("broken.ttf");
    }

    [Fact]
    public void Enumerating_reports_nothing_about_resolution()
    {
        // It answers no FontKey, so it records no substitution, no F-TXT-* occurrence and no
        // fonts.missing[] row. A `fonts list` that quietly recorded a resolution would put entries
        // in a report describing a conversion that never happened.
        var run = new ResolverRun(TestOptions.Default);

        run.Resolver.Inventory().ShouldNotBeEmpty();

        CompatibilityReport report = run.Report;
        report.Features.ShouldBeEmpty();
        report.Warnings.ShouldBeEmpty();
        report.Fonts.Substitutions.ShouldBeEmpty();
        report.Fonts.Missing.ShouldBeEmpty();
    }

    [Fact]
    public void The_listing_is_a_snapshot_the_scans_are_memoised_behind()
    {
        // Two calls read the same memoised scans, so a support paste and a resolution in the same
        // process describe one set of files rather than two reads of a directory that can change
        // between them.
        var run = new ResolverRun(TestOptions.Default);

        run.Resolver.Inventory().ShouldBe(run.Resolver.Inventory());
    }

    [Fact]
    public void The_published_metric_table_is_the_table_Map_answers_from()
    {
        // `fonts list` prints MetricSubstitutionTable.Published; a second copy could disagree with
        // the one FS-06 §1 step 4 resolves through.
        foreach (MetricSubstitutionRow row in MetricSubstitutionTable.Published)
        {
            foreach (string requested in row.RequestedFamilies)
            {
                MetricSubstitution mapped = MetricSubstitutionTable.Instance.Map(requested).ShouldNotBeNull();
                mapped.UsedFamily.ShouldBe(row.UsedFamily);
                mapped.Reason.ShouldBe(row.Reason);
            }
        }

        MetricSubstitutionTable.Published.Count.ShouldBe(11, "FS-06 §3 publishes eleven rows.");
    }
}
