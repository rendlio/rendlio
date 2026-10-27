namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// What makes a profile a CLOSED set, held to one verdict on both platforms: which files count as
/// part of it, and which names count as the same name.
/// </summary>
/// <remarks>
/// <para>Three rules decide the boundary, and each is stated in a comment beside the code that
/// implements it — that names are compared ORDINALLY against a listing, that the scan is
/// NON-RECURSIVE, and that an extension is matched case-INSENSITIVELY. Two of them are deliberate
/// opposites of each other, which is exactly the shape a later edit "tidies" into agreement.</para>
/// <para>Each of the three fails in a different direction. Fold the name comparison to
/// case-insensitive and a profile bound from <c>arial.ttf</c> under a lock naming <c>Arial.ttf</c>
/// verifies on Windows and reds on the Linux runner — <c>docs/DEVELOPMENT.md</c> §6 row 2, the
/// class this project has already been bitten by. Make the scan recursive and the lock can carry a
/// face in a subdirectory that FS-06 §1 step 1 will never resolve, so the profile promises a family
/// the engine does not have. Make the extension test ordinal and an undeclared <c>INTERLOPER.TTF</c>
/// stops being seen at all — the closed set leaks, silently, in the direction where the engine
/// resolves a face nobody locked and the scoreboard reports the result as fidelity.</para>
/// </remarks>
public sealed class ClosedSetTests
{
    private static byte[] Face(string family) => SfntBuilder.Font(SfntBuilder.Windows(16, family));

    /// <summary>A tree whose ofl-only profile is materialised and correct.</summary>
    private static TestProfile Verified(out FontFile carlito)
    {
        var tree = TestProfile.Create(FontProfile.OflOnly);
        carlito = tree.Place(FontProfile.OflOnly, "Carlito-Regular.ttf", Face("Carlito"));

        tree.WriteLock(new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Carlito"],
            [new FontLockEntry("Carlito", "Carlito-Regular.ttf", carlito.Sha256, carlito.SizeBytes, [])]));

        return tree;
    }

    /// <summary>
    /// The same bytes under a name that differs only in case. Windows resolves that to the file and
    /// the Linux runner does not, so the only answer that is one answer is "this is not the locked
    /// face" — said twice, because the locked name is absent AND the present name is unlocked.
    /// </summary>
    [Fact]
    public void A_face_whose_name_differs_only_in_case_is_not_the_locked_face()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        FontFile placed = tree.Place(FontProfile.OflOnly, "carlito-regular.ttf", Face("Carlito"));
        tree.WriteLock(new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Carlito"],
            [new FontLockEntry("Carlito", "Carlito-Regular.ttf", placed.Sha256, placed.SizeBytes, [])]));

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure, stderr);
        stderr.ShouldContain("FNT004");
        stderr.ShouldContain("Carlito-Regular.ttf is locked but not in");
        stderr.ShouldContain("FNT006");
        stderr.ShouldContain("carlito-regular.ttf, which the lock does not declare");
    }

    /// <summary>
    /// The closed set leaking in its quietest direction. FS-06 §1 step 1 opens a face by extension
    /// and does not care how it is spelled, so a <c>.TTF</c> beside the locked set is a face the
    /// engine WILL resolve; a verifier that matched extensions ordinally would report the directory
    /// as the locked profile while the run rendered with a font nobody measured.
    /// </summary>
    [Theory]
    [InlineData("INTERLOPER.TTF")]
    [InlineData("Interloper.Otf")]
    [InlineData("Interloper.TTC")]
    public void An_undeclared_face_is_caught_however_its_extension_is_spelled(string fileName)
    {
        using TestProfile tree = Verified(out _);
        tree.Place(FontProfile.OflOnly, fileName, Face("Interloper"));

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT006");
        stderr.ShouldContain(fileName);
    }

    /// <summary>
    /// FS-06 §1 step 1 scans <c>--fonts-dir</c> once and non-recursively, so a face one directory
    /// down is a face the engine will never resolve. It is therefore not a substitute for the
    /// locked file that is missing — and it is not an undeclared extra either, because the scan
    /// cannot see it at all.
    /// </summary>
    [Fact]
    public void A_face_in_a_subdirectory_is_not_part_of_the_profile()
    {
        using TestProfile tree = Verified(out FontFile carlito);
        string nested = Path.Combine(tree.Materialised(FontProfile.OflOnly), "static");
        Directory.CreateDirectory(nested);
        File.Move(carlito.Path, Path.Combine(nested, carlito.FileName));

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT004");
        stderr.ShouldContain("Carlito-Regular.ttf");
        stderr.ShouldNotContain("FNT006");
    }

    /// <summary>
    /// The same rule on the resolving side. <c>bind</c> builds its candidate set by LISTING each
    /// source rather than probing names, for the same reason the verifier does — so a cache holding
    /// the right bytes under the wrong spelling resolves nothing, and nothing is copied.
    /// </summary>
    [Fact]
    public void Binding_does_not_resolve_a_source_face_whose_name_differs_only_in_case()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        string source = Path.Combine(tree.Root, "cache");
        Directory.CreateDirectory(source);
        string path = Path.Combine(source, "carlito-regular.ttf");
        File.WriteAllBytes(path, Face("Carlito"));
        FontFile cached = FontDirectory.Read(path);

        tree.WriteLock(new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Carlito"],
            [new FontLockEntry("Carlito", "Carlito-Regular.ttf", cached.Sha256, cached.SizeBytes, [])]));

        int code = tree.Run(out _, out string stderr, "bind", "--profile", FontProfile.OflOnly, "--from", source);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT004");
        Directory.EnumerateFiles(tree.Materialised(FontProfile.OflOnly))
            .ShouldBeEmpty("nothing is copied until everything resolves");
    }

    /// <summary>
    /// The set of extensions a profile is made of is not this tool's to choose: it is the set FS-06
    /// §1 step 1 opens under <c>--fonts-dir</c>. A profile that locked anything else would lock a
    /// file the engine never opens; one that locked fewer would leave a resolvable face outside the
    /// closed set.
    /// </summary>
    [Fact]
    public void The_extensions_a_profile_is_made_of_are_the_ones_fs06_1_step_1_scans()
    {
        string repo = RepoLocator.Locate(AppContext.BaseDirectory)
            ?? throw new InvalidOperationException("the suite must run from inside a checkout");
        string step = File.ReadAllText(RepoLocator.Absolute(repo, "docs/FS/FS-06-fonts-text.md"))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n')
            .Single(line => line.StartsWith("1. **User fonts directory.**", StringComparison.Ordinal));

        FontProfile.FontExtensions.Length.ShouldBe(3);
        foreach (string extension in FontProfile.FontExtensions)
        {
            step.ShouldContain("`" + extension + "`", Case.Sensitive, step);
        }

        // The other half of the same sentence, and the reason a face in a subdirectory is invisible
        // above rather than merely unlocked.
        step.ShouldContain("non-recursive");
    }
}
