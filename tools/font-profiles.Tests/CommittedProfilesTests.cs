using System.Text.Json;

namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// <c>spec/font-profiles/</c> held against the records that describe it.
/// </summary>
/// <remarks>
/// <para>The deliberate exception to this suite's temp-tree rule — the arrangement
/// <c>tools/test-gate.Tests/RealRepositoryTests</c> uses for the same reason. Those two profiles
/// ARE the deliverable of FS-13 §2.5; a suite that only exercised synthetic ones would stay green
/// on a tree where the real lock had drifted from its fetch manifest, its licence texts, or the
/// dependency policy that puts them in a bill of materials.</para>
/// <para>None of it needs the network or the fonts. Every assertion here is about committed bytes,
/// so it holds on a runner that has never fetched the profile — which is the whole point of
/// separating the lock from the files it locks.</para>
/// </remarks>
public sealed class CommittedProfilesTests
{
    private const string PolicyPath = "spec/dependency-policy.json";

    private static string Repo =>
        RepoLocator.Locate(AppContext.BaseDirectory)
        ?? throw new InvalidOperationException("the suite must run from inside a checkout");

    private static FontLock Load(string profile)
    {
        FontLockReader.Result result = FontLockReader.Load(Repo, profile);
        result.Findings.ShouldBeEmpty(string.Join("; ", result.Findings.Select(static f => f.Text)));
        return result.Lock!;
    }

    [Fact]
    public void Both_profiles_of_fs13_2_5_have_a_committed_lock_and_no_others_do()
    {
        string root = RepoLocator.Absolute(Repo, FontProfile.SpecRoot);

        Directory.EnumerateDirectories(root)
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ShouldBe(FontProfile.All.Order(StringComparer.Ordinal));

        foreach (string profile in FontProfile.All)
        {
            File.Exists(RepoLocator.Absolute(Repo, FontProfile.LockPath(profile))).ShouldBeTrue(profile);
        }
    }

    /// <summary>
    /// The lock files are written by <see cref="FontLockWriter"/> and must stay in the form it
    /// emits. A hand-edit that reordered rows or reflowed the indentation would still parse, and
    /// the next recording on a rig would then produce a diff that is entirely formatting.
    /// </summary>
    [Theory]
    [InlineData(FontProfile.MsFonts)]
    [InlineData(FontProfile.OflOnly)]
    public void A_committed_lock_is_in_the_canonical_form_the_writer_emits(string profile)
    {
        byte[] committed = File.ReadAllBytes(RepoLocator.Absolute(Repo, FontProfile.LockPath(profile)));

        committed.ShouldBe(System.Text.Encoding.UTF8.GetBytes(FontLockWriter.Render(Load(profile))));
    }

    /// <summary>
    /// FS-13 §2.5's stock Microsoft set, as the licensed Windows rig (§2.1) has it. What is committed
    /// is the record: names, sizes and hashes. Those faces are Microsoft's, and no Microsoft font
    /// binary is ever added here.
    /// </summary>
    [Fact]
    public void Ms_fonts_is_locked_and_provides_every_family_2_5_asks_for()
    {
        FontLock msFonts = Load(FontProfile.MsFonts);

        msFonts.State.ShouldBe(FontProfileState.Locked);
        msFonts.RequiredFamilies.ShouldBe(
            ["Aptos", "Arial", "Calibri", "Cambria", "Segoe UI", "Times New Roman"]);
        msFonts.MissingRequiredFamilies().ShouldBeEmpty();
        FontLockVerifier.VerifyLock(msFonts).ShouldBeEmpty();
    }

    /// <summary>
    /// Regular, bold, italic and bold italic of every family. Office downloads the four files of Aptos
    /// one by one, so a machine can have the family and not its bold.
    /// </summary>
    [Fact]
    public void Ms_fonts_locks_at_least_the_four_faces_of_every_family()
    {
        FontLock msFonts = Load(FontProfile.MsFonts);

        foreach (string family in msFonts.RequiredFamilies)
        {
            msFonts.Fonts.Count(font => string.Equals(font.Family, family, StringComparison.Ordinal))
                .ShouldBeGreaterThanOrEqualTo(4, family);
        }
    }

    /// <summary>
    /// FS-13 §2.5's ofl-only list, verbatim: "Carlito, Caladea, Liberation family, Noto Sans/Serif
    /// + Noto CJK/Arabic". The CJK entry is spelled as the families the collection actually
    /// declares, because "Noto Sans CJK" is not one of them and a required family nothing can
    /// provide would fail every verification.
    /// </summary>
    [Fact]
    public void Ofl_only_is_locked_and_provides_every_family_2_5_asks_for()
    {
        FontLock oflOnly = Load(FontProfile.OflOnly);

        oflOnly.State.ShouldBe(FontProfileState.Locked);
        oflOnly.RequiredFamilies.ShouldBe(
        [
            "Caladea", "Carlito",
            "Liberation Mono", "Liberation Sans", "Liberation Serif",
            "Noto Sans", "Noto Sans Arabic",
            "Noto Sans CJK JP", "Noto Sans CJK KR", "Noto Sans CJK SC", "Noto Sans CJK TC",
            "Noto Serif",
        ]);
        oflOnly.MissingRequiredFamilies().ShouldBeEmpty();
        FontLockVerifier.VerifyLock(oflOnly).ShouldBeEmpty();
    }

    /// <summary>
    /// Four faces per family wherever the family has four. A profile carrying only Regular would
    /// answer every bold request with a style substitution (FS-06 §1, W5009) and the scoreboard
    /// would read the resulting drift as an engine result.
    /// </summary>
    [Theory]
    [InlineData("Carlito", 4)]
    [InlineData("Caladea", 4)]
    [InlineData("Liberation Sans", 4)]
    [InlineData("Liberation Serif", 4)]
    [InlineData("Liberation Mono", 4)]
    [InlineData("Noto Sans", 4)]
    [InlineData("Noto Serif", 4)]
    [InlineData("Noto Sans Arabic", 2)]
    public void Ofl_only_locks_the_faces_each_family_ships(string family, int faces)
    {
        Load(FontProfile.OflOnly).Fonts
            .Count(font => string.Equals(font.Family, family, StringComparison.Ordinal))
            .ShouldBe(faces);
    }

    /// <summary>
    /// The fetch manifest and the lock are two records of one profile, and they must describe the
    /// same files. There is only one SHA-256 — the lock's — so this is the join that keeps a URL
    /// from pointing at a file nothing verifies, and a locked file from having no way to be
    /// obtained.
    /// </summary>
    [Fact]
    public void The_fetch_manifest_and_the_lock_describe_the_same_file_set()
    {
        SourcesLockReader.Result sources = SourcesLockReader.Load(Repo, FontProfile.OflOnly);
        sources.Findings.ShouldBeEmpty(string.Join("; ", sources.Findings.Select(static f => f.Text)));

        sources.Sources!.Files.Select(static file => file.File).Order(StringComparer.Ordinal)
            .ShouldBe(Load(FontProfile.OflOnly).Fonts.Select(static font => font.File).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_fetched_file_names_a_licence_text_that_is_in_the_tree()
    {
        SourcesLock sources = SourcesLockReader.Load(Repo, FontProfile.OflOnly).Sources!;

        foreach (SourceFile file in sources.Files)
        {
            file.Licence.ShouldBe("OFL-1.1", file.File);

            string path = file.LicenceFile.StartsWith("licenses/", StringComparison.Ordinal)
                ? RepoLocator.Absolute(Repo, FontProfile.SpecDirectory(FontProfile.OflOnly) + "/" + file.LicenceFile)
                : RepoLocator.Absolute(Repo, file.LicenceFile);

            File.Exists(path).ShouldBeTrue(file.File + " -> " + file.LicenceFile);
        }
    }

    /// <summary>
    /// Read from the text actually vendored, not from a memory of what these fonts are licensed
    /// under — the ADR-011 discipline. It exists because the trap is real: the Noto project's own
    /// repository root carries an APACHE-2.0 <c>LICENSE</c> for its build tooling, and vendoring
    /// that file as the fonts' licence would have looked exactly like doing this properly.
    /// </summary>
    [Fact]
    public void Every_vendored_licence_text_says_sil_open_font_license_1_1()
    {
        string directory = RepoLocator.Absolute(
            Repo,
            FontProfile.SpecDirectory(FontProfile.OflOnly) + "/licenses");

        List<string> texts = [.. Directory.EnumerateFiles(directory, "*.txt")];
        texts.Count.ShouldBe(4);

        foreach (string path in texts)
        {
            string text = File.ReadAllText(path);
            text.ShouldContain("SIL Open Font License", Case.Insensitive, Path.GetFileName(path));
            text.ShouldContain("Version 1.1", Case.Insensitive, Path.GetFileName(path));
            text.ShouldNotContain("Apache License", Case.Insensitive, Path.GetFileName(path));
        }
    }

    /// <summary>Every licence text's bytes are the bytes its provenance manifest records.</summary>
    [Fact]
    public void Every_vendored_licence_text_matches_its_provenance_row()
    {
        foreach (JsonElement row in ManifestRows())
        {
            string file = row.GetProperty("file").GetString()!;
            string path = RepoLocator.Absolute(
                Repo,
                FontProfile.SpecDirectory(FontProfile.OflOnly) + "/" + file);

            File.Exists(path).ShouldBeTrue(file);
            byte[] bytes = File.ReadAllBytes(path);
            FontDirectory.Hash(bytes).ShouldBe(row.GetProperty("sha256").GetString(), file);
            bytes.LongLength.ShouldBe(row.GetProperty("sizeBytes").GetInt64(), file);
            row.GetProperty("licence").GetString().ShouldBe("OFL-1.1", file);
        }
    }

    /// <summary>
    /// The profile's vendored half is declared where <c>docs/DEVELOPMENT.md</c> §5 requires it
    /// — in <c>spec/dependency-policy.json</c>, so <c>licence-gate</c> polices it and
    /// <c>sbom-merge</c> splices it into the bill of materials. The gate itself checks these in
    /// both directions (DEP014/DEP016); this asserts the profile's own side, so a reader of this
    /// suite can see what the profile claims without running another tool.
    /// </summary>
    [Fact]
    public void Every_vendored_licence_text_is_declared_in_the_dependency_policy()
    {
        string manifestPath = FontProfile.SpecDirectory(FontProfile.OflOnly) + "/manifest.json";
        using var policy = JsonDocument.Parse(File.ReadAllText(RepoLocator.Absolute(Repo, PolicyPath)));

        List<JsonElement> declared =
        [
            .. policy.RootElement
                .GetProperty("vendoredAssets")
                .EnumerateArray()
                .Where(asset => asset.GetProperty("manifest").GetString() == manifestPath),
        ];

        declared.ShouldNotBeEmpty($"{PolicyPath} must declare the profile's vendored licence texts");

        List<string> policyPaths =
        [
            .. declared
                .SelectMany(asset => asset.GetProperty("paths").EnumerateArray())
                .Select(path => path.GetString()!)
                .Order(StringComparer.Ordinal),
        ];

        List<string> manifestPaths =
        [
            .. ManifestRows()
                .Select(row => FontProfile.SpecDirectory(FontProfile.OflOnly) + "/" + row.GetProperty("file").GetString())
                .Order(StringComparer.Ordinal),
        ];

        policyPaths.ShouldBe(manifestPaths);

        foreach (JsonElement asset in declared)
        {
            asset.GetProperty("licence").GetString().ShouldBe("OFL-1.1");
        }
    }

    /// <summary>
    /// The rail this whole design exists to respect: no font binary is committed under
    /// <c>spec/font-profiles/</c>. The <c>ms-fonts</c> faces are Microsoft's, and the
    /// <c>ofl-only</c> set is 50 MB fetched against the lock — so a <c>.ttf</c> appearing here is
    /// either a licence problem or a repository nobody wants to clone, and both are worth a red
    /// build.
    /// </summary>
    [Fact]
    public void No_font_binary_is_committed_under_the_profile_tree()
    {
        string root = RepoLocator.Absolute(Repo, FontProfile.SpecRoot);

        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(path => FontProfile.IsFontFile(path))
            .Select(path => RepoLocator.Display(Repo, path))
            .ShouldBeEmpty();
    }

    private static List<JsonElement> ManifestRows()
    {
        string path = RepoLocator.Absolute(
            Repo,
            FontProfile.SpecDirectory(FontProfile.OflOnly) + "/manifest.json");

        // The document is kept alive by cloning each row: JsonDocument frees its buffers on
        // dispose, and an element read afterwards would throw rather than fail an assertion.
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return [.. document.RootElement.GetProperty("components").EnumerateArray().Select(static row => row.Clone())];
    }
}
