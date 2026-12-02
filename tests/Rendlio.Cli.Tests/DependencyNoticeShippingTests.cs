using System.Security.Cryptography;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Holds the notice-retention obligation of the two third-party BINARIES a self-contained publish
/// of this CLI carries: <c>libSkiaSharp</c> and <c>libHarfBuzzSharp</c>, the only ones in the
/// artefact that are not the .NET runtime itself.
/// <para>
/// Both are MIT, and MIT's one condition is that "the above copyright notice and this permission
/// notice shall be included in all copies". Their packages carry the two texts that discharge it —
/// <c>LICENSE.txt</c> and <c>THIRD-PARTY-NOTICES.txt</c> — at the package ROOT, which is in no
/// <c>lib/</c>, <c>runtimes/</c> or <c>contentFiles/</c> folder, so no part of the SDK's asset
/// resolution copies them anywhere. Measured before the <c>src/Rendlio.Cli</c> item group that
/// these rows are about: a <c>-r win-x64 --self-contained --PublishSingleFile</c> publish produced
/// 34 files, two of them those binaries, and none of them either text. The notices file is 2,716
/// lines naming 22 incorporated upstream projects, so it was the largest single attribution in the
/// artefact and the one with no text travelling with it.
/// </para>
/// <para>
/// Why this project rather than a font/profile-shaped test beside the others: the obligation is
/// the CLI's, because the publish closure is the CLI's (FS-00 §5's per-RID publish), and the
/// <c>PackageReference</c>s that bring the natives in are on this project's own csproj for that
/// exact reason. <c>Rendlio.Text.Tests.BundledAssetsTests</c> and
/// <c>Rendlio.Render.Pdf.Tests.BundledIccProfileTests</c> hold the other three texts in
/// <c>licenses/</c>, each beside the project that owns its component; §1 below is the one
/// assertion that has to see all five at once.
/// </para>
/// </summary>
public sealed class DependencyNoticeShippingTests
{
    /// <summary>The directory FS-06 §2 puts beside the binary, and every distribution carries.</summary>
    private const string Licenses = "licenses";

    /// <summary>
    /// Every third-party text a build of this project puts in <see cref="Licenses"/>, with the
    /// component each one is the licence of. Enumerated rather than probed one at a time: the
    /// argument <c>BundledIccProfileTests</c> states for putting the CC0 text there at all is that
    /// "a distribution whose <c>licenses/</c> directory enumerates some of its third-party
    /// components and not others is worse than one that enumerates all of them" — which only a
    /// set-equality assertion can hold, because a per-file <c>Exists</c> check is blind to the
    /// component that was never added.
    /// </summary>
    private static readonly (string File, string Component)[] ShippedTexts =
    [
        ("Caladea-OFL.txt", "Caladea (OFL-1.1, FS-06 §2, ADR-011)"),
        ("Carlito-OFL.txt", "Carlito (OFL-1.1, FS-06 §2, ADR-011)"),
        ("CompactIccProfiles-CC0.txt", "the bundled sRGB ICC profile (CC0-1.0, FS-07 §7, ADR-016)"),
        ("Gelasio-OFL.txt", "Gelasio (OFL-1.1, FS-06 §2, ADR-018)"),
        ("Liberation-OFL.txt", "Liberation Sans/Serif/Mono (OFL-1.1, FS-06 §2, ADR-018)"),
        ("RecalcShim-THIRD-PARTY-NOTICES.txt", "the crate tree compiled into rendlio_recalc_shim (FS-11 §5, ADR-019)"),
        ("Selawik-OFL.txt", "Selawik (OFL-1.1, FS-06 §2, ADR-018)"),
        ("SkiaSharp-HarfBuzzSharp-LICENSE.txt", "the SkiaSharp/HarfBuzzSharp wrappers (MIT)"),
        ("SkiaSharp-HarfBuzzSharp-THIRD-PARTY-NOTICES.txt", "what libSkiaSharp/libHarfBuzzSharp incorporate"),
    ];

    /// <summary>
    /// SHA-256 of <c>LICENSE.txt</c> as SkiaSharp 3.119.0 and HarfBuzzSharp 8.3.1.1 ship it, read
    /// from the restored packages when the copy items were written.
    /// </summary>
    private const string LicenceSha256 = "89101e35a8c66fd4d6dffc1763259161d35cb564c169714ec227a768c89f2938";

    /// <summary>
    /// SHA-256 of <c>THIRD-PARTY-NOTICES.txt</c> at the same two pins. This constant is the
    /// freshness gate on the whole arrangement: the file enumerates what the redistributed natives
    /// incorporate, a pin bump can change that list, and nothing else in this repo reads the file.
    /// When it moves, re-read the new text, refresh this hash, and the new notices ship with it.
    /// </summary>
    private const string NoticesSha256 = "21504c46c4c58aa64c1055bd2dcbc5f9a136b4b8c412ed3cc6740e22c5b127f5";

    /// <summary>
    /// The HarfBuzzSharp package's own copies, which this project's csproj puts in its output as
    /// test data. Not a shipped path — see that item group's remarks.
    /// </summary>
    private const string HarfBuzzTexts = "harfbuzzsharp-package-texts";

    /// <summary>The workflow that builds the release archives.</summary>
    private const string ReleaseWorkflow = ".github/workflows/release.yml";

    [Fact]
    public void The_licences_directory_enumerates_every_third_party_component()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, Licenses);

        Assert.True(
            Directory.Exists(directory),
            $"'{Licenses}/' is not in the build output at '{directory}'. FS-06 §2 requires the "
                + "licence texts to ship beside the binary in every distribution.");

        // Listed and compared ordinally rather than asked about file by file: on Windows
        // File.Exists answers yes to a differently-cased name and on the Linux runner it answers
        // no, so a case-only drift in a Link= path would pass every local gate and fail CI. Same
        // hazard, and the same remedy, as tools/licence-gate's own vendored-path scanner
        // (docs/DEVELOPMENT.md §6 row 2).
        string[] found = [.. Directory.EnumerateFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        string[] expected = [.. ShippedTexts.Select(row => row.File).Order(StringComparer.Ordinal)];

        Assert.Equal(expected, found);
    }

    [Fact]
    public void The_native_wrappers_texts_are_the_bytes_their_packages_carry()
    {
        // Both halves of the claim the shipped file's combined name makes. The copy items in
        // src/Rendlio.Cli read the SkiaSharp native package; these two rows are the reason that is
        // allowed to stand for HarfBuzzSharp as well — one repository (mono/SkiaSharp) publishes
        // both wrappers and both packages ship identical texts. Asserted from the HarfBuzzSharp
        // package's own bytes, so a later release that forked them would redden here instead of
        // shipping a stale notice under a name claiming to cover it.
        foreach ((string shipped, string packaged) in
                 new[] { ("SkiaSharp-HarfBuzzSharp-LICENSE.txt", "LICENSE.txt"),
                         ("SkiaSharp-HarfBuzzSharp-THIRD-PARTY-NOTICES.txt", "THIRD-PARTY-NOTICES.txt") })
        {
            string shippedPath = Path.Combine(AppContext.BaseDirectory, Licenses, shipped);
            string packagedPath = Path.Combine(AppContext.BaseDirectory, HarfBuzzTexts, packaged);

            Assert.True(File.Exists(packagedPath), $"the HarfBuzzSharp package's '{packaged}' is not at '{packagedPath}'.");
            Assert.True(File.Exists(shippedPath), $"'{Licenses}/{shipped}' is not at '{shippedPath}'.");

            Assert.Equal(File.ReadAllBytes(packagedPath), File.ReadAllBytes(shippedPath));
        }
    }

    [Fact]
    public void The_shipped_texts_are_still_the_ones_the_pinned_versions_carry()
    {
        Assert.Equal(LicenceSha256, Sha256Of("SkiaSharp-HarfBuzzSharp-LICENSE.txt"));
        Assert.Equal(NoticesSha256, Sha256Of("SkiaSharp-HarfBuzzSharp-THIRD-PARTY-NOTICES.txt"));
    }

    [Fact]
    public void The_notices_text_declares_that_it_covers_both_wrappers()
    {
        // What makes `SkiaSharp-HarfBuzzSharp-` the accurate name rather than a convenient one,
        // read from the shipped bytes: upstream states the scope in the file's own opening
        // paragraph. A `SkiaSharp-`-only name would be wrong about it, and a HarfBuzzSharp-named
        // duplicate of the same 2,716 lines would imply a second text that does not exist.
        string notices = File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, Licenses, "SkiaSharp-HarfBuzzSharp-THIRD-PARTY-NOTICES.txt"));

        Assert.Contains(
            "SkiaSharp and HarfBuzzSharp incorporate third party material",
            notices.Replace("\r\n", "\n", StringComparison.Ordinal),
            StringComparison.Ordinal);
    }

    [Fact]
    public void The_release_archives_stage_and_verify_the_repository_licence_and_notice()
    {
        // §11 of the Purpose Source License 1.0 asks that every distributed copy keep the licence
        // and the notices that came with it, and a release archive is a distributed copy.
        // No build of src/Rendlio.Cli can carry those two files — they are repository-root
        // documents, not a project's assets — so release.yml stages them per RID, and the step
        // after it reads the finished archives back.
        //
        // Pinned here because release.yml runs on a `v*` tag and on nothing else: between one
        // release and the next, this row is the only thing in the tree that notices either step
        // being dropped. It reads the workflow as text for the same reason
        // Fs00PackagingIdentityTests does — the assertion is about what the file instructs, and
        // there is no other machine-readable form of it.
        string workflow = ReadRepositoryText(ReleaseWorkflow);

        Assert.Contains("cp LICENSE.txt NOTICE \"artifacts/cli/$rid/\"", workflow, StringComparison.Ordinal);
        Assert.Contains("Verify every archive carries its licence texts", workflow, StringComparison.Ordinal);

        // And that the verification step looks for every path this suite holds the build output
        // to, so the two records cannot drift apart: a text added to `licenses/` that the archive
        // check does not know about is a text that can go missing from the asset in silence.
        foreach ((string file, string component) in ShippedTexts)
        {
            Assert.True(
                workflow.Contains(Path.GetFileNameWithoutExtension(file), StringComparison.Ordinal),
                $"{ReleaseWorkflow} does not verify '{Licenses}/{file}' — the licence of {component} — "
                    + "is in the release archives.");
        }
    }

    /// <summary>Lower-case hex SHA-256 of one shipped text.</summary>
    /// <param name="fileName">Its name inside <see cref="Licenses"/>.</param>
    /// <returns>The digest.</returns>
    private static string Sha256Of(string fileName) =>
        Convert.ToHexStringLower(
            SHA256.HashData(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, Licenses, fileName))));

    /// <summary>Reads a repo-relative text file whole.</summary>
    /// <param name="relative">Repo-relative path, with forward slashes.</param>
    /// <returns>The file's text.</returns>
    private static string ReadRepositoryText(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
