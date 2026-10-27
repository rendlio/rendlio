using System.Globalization;
using Rendlio.Tools.FontProfiles;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// Selecting the candidate font profile of FS-13 §2.5, and what that makes the engine command line
/// of §3 step 1.
/// </summary>
/// <remarks>
/// The CLI is a stub in this build, so no assertion here executes a render — the end-to-end
/// observability of <c>--fonts-dir</c> rides the pipeline children, which carry the engine-front
/// edge. What is settled and gated now is the argument vector and the refusal: which profile a run
/// is entitled to score under, and what it hands the engine when it is.
/// </remarks>
public sealed class FontProfileSelectionTests
{
    private static readonly DateOnly Reference = new(2000, 1, 1);

    private static HarnessConfig Config(params string[] profiles) => new(
        1,
        new OraclePin(null, null),
        profiles.Length == 0 ? FontProfile.All : profiles,
        new HarnessPaths("corpus", "oracle", "runs", "fonts"),
        Reference,
        new RubricAttestation("1.0.0", null));

    /// <summary>A throwaway tree with a repo marker and one profile in the committed shape.</summary>
    private sealed class Tree : IDisposable
    {
        internal Tree(string profile, FontLock committed)
        {
            Root = Path.Combine(
                Path.GetTempPath(),
                "rh-fp-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(Root);
            File.WriteAllText(Path.Combine(Root, "rendlio.sln"), string.Empty);

            string spec = Path.Combine(Root, "spec", "font-profiles", profile);
            Directory.CreateDirectory(spec);
            FontLockWriter.Write(Path.Combine(spec, FontProfile.LockFileName), committed);

            Materialised = Path.Combine(Root, "fonts", profile);
            Directory.CreateDirectory(Materialised);
        }

        internal string Root { get; }

        internal string Materialised { get; }

        internal string Place(string fileName, byte[] bytes)
        {
            string path = Path.Combine(Materialised, fileName);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A leftover temp tree is not worth failing a suite over.
            }
        }
    }

    /// <summary>
    /// A minimal font declaring one family. Written rather than collected for the reason
    /// <c>Rendlio.Harness.ZipBuilder</c> is: the assertion is about the profile mechanism, and a
    /// real face would put a licensed binary in a test tree to prove something about a hash.
    /// </summary>
    private static byte[] Face(string family)
    {
        byte[] name = System.Text.Encoding.BigEndianUnicode.GetBytes(family);
        var table = new List<byte> { 0, 0, 0, 1, 0, 18 };
        foreach (int value in new[] { 3, 1, 0x0409, 16, name.Length, 0 })
        {
            table.Add((byte)(value >> 8));
            table.Add((byte)value);
        }

        table.AddRange(name);

        var file = new List<byte> { 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        file.AddRange("name"u8.ToArray());
        foreach (uint value in new uint[] { 0, 28, (uint)table.Count })
        {
            file.Add((byte)(value >> 24));
            file.Add((byte)(value >> 16));
            file.Add((byte)(value >> 8));
            file.Add((byte)value);
        }

        file.AddRange(table);
        return [.. file];
    }

    private static FontLock LockFor(string profile, string fileName, string family, string path) =>
        new(
            1,
            profile,
            FontProfileState.Locked,
            [family],
            [
                new FontLockEntry(
                    family,
                    fileName,
                    FontDirectory.Hash(File.ReadAllBytes(path)),
                    new FileInfo(path).Length,
                    []),
            ]);

    private static Tree Verified(out ActiveFontProfile profile)
    {
        var seed = new Tree(FontProfile.OflOnly, new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Carlito"],
            []));
        string path = seed.Place("Carlito-Regular.ttf", Face("Carlito"));

        FontLockWriter.Write(
            Path.Combine(seed.Root, "spec", "font-profiles", FontProfile.OflOnly, FontProfile.LockFileName),
            LockFor(FontProfile.OflOnly, "Carlito-Regular.ttf", "Carlito", path));

        FontProfileSelector.Result result =
            FontProfileSelector.Select(seed.Root, Config(), FontProfile.OflOnly, null);
        result.Findings.ShouldBeEmpty(string.Join("; ", result.Findings));
        profile = result.Profile.ShouldNotBeNull();
        return seed;
    }

    [Fact]
    public void A_verified_profile_is_selected_and_carries_its_directory()
    {
        using Tree tree = Verified(out ActiveFontProfile profile);

        profile.Name.ShouldBe(FontProfile.OflOnly);
        profile.Directory.ShouldBe(tree.Materialised);
        profile.Provides("carlito").ShouldBeTrue();
        profile.MissingFamilies().ShouldBeEmpty();
    }

    /// <summary>
    /// The whole of the plumbing this work item is measured on: the profile decides
    /// <c>--fonts-dir</c>, and the run is deterministic and culture-pinned.
    /// </summary>
    [Fact]
    public void The_engine_command_line_carries_the_profile_as_the_fonts_directory()
    {
        using Tree tree = Verified(out ActiveFontProfile profile);

        IReadOnlyList<string> args = CandidateRender.Arguments(
            profile,
            "/corpus/PUB-0001/workbook.xlsx",
            "/runs/candidate.pdf",
            "/runs/report.json",
            "fr-FR",
            Reference);

        args[0].ShouldBe("sheets");
        args[1].ShouldBe("convert");
        args[2].ShouldBe("/corpus/PUB-0001/workbook.xlsx");

        int at = args.ToList().IndexOf(CandidateRender.FontsDirOption);
        at.ShouldBeGreaterThan(-1, string.Join(" ", args));
        args[at + 1].ShouldBe(profile.Directory);

        args.ShouldContain("--deterministic");
        args.ShouldContain("--culture");
        args[args.ToList().IndexOf("--culture") + 1].ShouldBe("fr-FR");
        args[args.ToList().IndexOf("--reference-date") + 1].ShouldBe("2000-01-01");
        args[args.ToList().IndexOf("--report") + 1].ShouldBe("/runs/report.json");
        args[args.ToList().IndexOf("--output") + 1].ShouldBe("/runs/candidate.pdf");
    }

    /// <summary>
    /// FS-06 §1 step 2 turns the OS font set off by default so machine state cannot leak into
    /// output, and FS-13 §2.5's two columns differ by their font sets and by nothing else. Asserted
    /// rather than left to a reader, because the flag's absence is the entire reason a profile is a
    /// closed set.
    /// </summary>
    [Fact]
    public void The_engine_command_line_never_asks_for_system_fonts()
    {
        using Tree tree = Verified(out ActiveFontProfile profile);

        CandidateRender.Arguments(profile, "in.xlsx", "out.pdf", "report.json", "en-US", Reference)
            .ShouldNotContain(CandidateRender.SystemFontsOption);
    }

    /// <summary>The reference date is the config's pin, rendered ISO and culture-free.</summary>
    [Theory]
    [InlineData("de-DE")]
    [InlineData("tr-TR")]
    public void The_reference_date_is_iso_whatever_the_current_culture_is(string culture)
    {
        using Tree tree = Verified(out ActiveFontProfile profile);

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            CandidateRender.Arguments(profile, "in.xlsx", "out.pdf", "r.json", "en-US", new DateOnly(2000, 1, 1))
                .ShouldContain("2000-01-01");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void A_profile_fs13_does_not_define_is_refused()
    {
        using Tree tree = Verified(out _);

        FontProfileSelector.Result result = FontProfileSelector.Select(tree.Root, Config(), "suite", null);

        result.Profile.ShouldBeNull();
        result.Findings.ShouldContain(finding => finding.StartsWith("FNT008", StringComparison.Ordinal));
    }

    /// <summary>
    /// The config's list is the set of profiles THIS rig runs, and it is legitimately narrower than
    /// the two §2.5 defines — the Linux runner has no Microsoft fonts. Asking for one it does not
    /// name is a configuration error, and it must say which list the name is missing from.
    /// </summary>
    [Fact]
    public void A_profile_the_config_does_not_run_is_refused_by_the_config()
    {
        using Tree tree = Verified(out _);

        FontProfileSelector.Result result = FontProfileSelector.Select(
            tree.Root,
            Config(FontProfile.OflOnly),
            FontProfile.MsFonts,
            null);

        result.Profile.ShouldBeNull();
        result.Findings.ShouldContain(finding => finding.Contains("fontProfiles", StringComparison.Ordinal));
    }

    /// <summary>
    /// An unregistered profile has no rows, so an EMPTY directory would verify against it and the
    /// run would proceed with no font at all — every workbook rendered in the last-resort face and
    /// the result published as fidelity. The refusal must come from the lock, before the directory
    /// is looked at.
    /// </summary>
    [Fact]
    public void An_unregistered_profile_yields_no_selection_even_with_an_empty_directory()
    {
        using var tree = new Tree(FontProfile.MsFonts, new FontLock(
            1,
            FontProfile.MsFonts,
            FontProfileState.Unregistered,
            ["Arial"],
            []));

        FontProfileSelector.Result result =
            FontProfileSelector.Select(tree.Root, Config(), FontProfile.MsFonts, null);

        result.Profile.ShouldBeNull();
        result.Findings.ShouldContain(finding => finding.StartsWith("FNT003", StringComparison.Ordinal));
    }

    [Fact]
    public void A_tampered_profile_yields_no_selection_so_no_argument_vector_can_be_built()
    {
        using Tree tree = Verified(out ActiveFontProfile profile);
        byte[] tampered = File.ReadAllBytes(Path.Combine(profile.Directory, "Carlito-Regular.ttf"));
        tampered[^1] ^= 0x01;
        File.WriteAllBytes(Path.Combine(profile.Directory, "Carlito-Regular.ttf"), tampered);

        FontProfileSelector.Result result =
            FontProfileSelector.Select(tree.Root, Config(), FontProfile.OflOnly, null);

        result.Profile.ShouldBeNull();
        result.Findings.ShouldContain(finding => finding.StartsWith("FNT005", StringComparison.Ordinal));
    }

    [Fact]
    public void A_profile_that_was_never_materialised_yields_no_selection()
    {
        using Tree tree = Verified(out ActiveFontProfile profile);
        Directory.Delete(profile.Directory, recursive: true);

        FontProfileSelector.Result result =
            FontProfileSelector.Select(tree.Root, Config(), FontProfile.OflOnly, null);

        result.Profile.ShouldBeNull();
        result.Findings.ShouldContain(finding => finding.Contains("not materialised", StringComparison.Ordinal));
    }

    /// <summary>
    /// <c>paths.fonts</c> is what joins the configuration to the profile directory. A run that
    /// pointed at the wrong root would verify a directory that is not the one the render is given.
    /// </summary>
    [Fact]
    public void The_profile_directory_comes_from_paths_fonts()
    {
        using Tree tree = Verified(out _);
        string moved = Path.Combine(tree.Root, "elsewhere", FontProfile.OflOnly);
        Directory.CreateDirectory(Path.Combine(tree.Root, "elsewhere"));
        Directory.Move(tree.Materialised, moved);

        HarnessConfig config = Config() with
        {
            Paths = new HarnessPaths("corpus", "oracle", "runs", "elsewhere"),
        };

        FontProfileSelector.Result result =
            FontProfileSelector.Select(tree.Root, config, FontProfile.OflOnly, null);

        result.Findings.ShouldBeEmpty(string.Join("; ", result.Findings));
        result.Profile!.Directory.ShouldBe(moved);
    }

    [Fact]
    public void An_explicit_directory_overrides_the_configured_root()
    {
        using Tree tree = Verified(out _);

        FontProfileSelector.Result result = FontProfileSelector.Select(
            tree.Root,
            Config(),
            FontProfile.OflOnly,
            tree.Materialised);

        result.Findings.ShouldBeEmpty();
        result.Profile!.Directory.ShouldBe(tree.Materialised);
    }
}
