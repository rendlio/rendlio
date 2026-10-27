namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// The check FS-13 §2.5 exists for: before any run under a profile, every locked file must be
/// present and hash-match, and anything else is an infrastructure error rather than a score.
/// </summary>
/// <remarks>
/// Every test here drives the tool end to end through <see cref="Program.Run"/> over a real
/// directory, because the claim being made is about exit codes: a scoring run reads this tool's
/// exit status and a mistake in the plumbing between "found a finding" and "returned 2" would let
/// a tampered profile score while every unit assertion stayed green.
/// </remarks>
public sealed class FontLockVerifierTests
{
    private static byte[] Face(string family) => SfntBuilder.Font(SfntBuilder.Windows(16, family));

    /// <summary>A tree whose ofl-only profile is materialised and correct.</summary>
    private static TestProfile Verified(out FontFile carlito, out FontFile caladea)
    {
        var tree = TestProfile.Create(FontProfile.OflOnly);
        carlito = tree.Place(FontProfile.OflOnly, "Carlito-Regular.ttf", Face("Carlito"));
        caladea = tree.Place(FontProfile.OflOnly, "Caladea-Regular.ttf", Face("Caladea"));

        tree.WriteLock(new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Caladea", "Carlito"],
            [
                new FontLockEntry("Carlito", "Carlito-Regular.ttf", carlito.Sha256, carlito.SizeBytes, []),
                new FontLockEntry("Caladea", "Caladea-Regular.ttf", caladea.Sha256, caladea.SizeBytes, []),
            ]));

        return tree;
    }

    [Fact]
    public void A_profile_that_matches_its_lock_verifies_and_exits_zero()
    {
        using TestProfile tree = Verified(out _, out _);

        int code = tree.Run(out string stdout, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitOk, stderr);
        stderr.ShouldBeEmpty();
        stdout.ShouldContain("2 fonts verified");
    }

    /// <summary>
    /// The tamper case, and the reason a lock is worth having. One byte inside the font's own name
    /// string — not the length, not the header — so the file still parses, still declares a family,
    /// and is still the same size. Only the hash can tell.
    /// </summary>
    [Fact]
    public void A_single_flipped_byte_is_caught_and_refuses_the_run()
    {
        using TestProfile tree = Verified(out FontFile carlito, out _);
        byte[] tampered = File.ReadAllBytes(carlito.Path);
        int at = IndexOfName(tampered);
        tampered[at] ^= 0x01;
        File.WriteAllBytes(carlito.Path, tampered);

        FontFile reread = FontDirectory.Read(carlito.Path);
        reread.SizeBytes.ShouldBe(carlito.SizeBytes, "the tamper must not change the size");
        reread.Sha256.ShouldNotBe(carlito.Sha256);

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT005");
        stderr.ShouldContain("Carlito-Regular.ttf");
        stderr.ShouldContain(carlito.Sha256);
    }

    /// <summary>
    /// Swapping one locked face for another that is itself legitimate: the directory is full, every
    /// name is right, and the profile is not the one the baseline was measured against.
    /// </summary>
    [Fact]
    public void A_substituted_file_is_caught_even_though_it_is_a_valid_font()
    {
        using TestProfile tree = Verified(out FontFile carlito, out _);
        File.WriteAllBytes(carlito.Path, Face("Carlito Substitute"));

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT005");
    }

    [Fact]
    public void A_truncated_file_is_reported_as_a_size_mismatch_as_well_as_a_hash_one()
    {
        using TestProfile tree = Verified(out FontFile carlito, out _);
        File.WriteAllBytes(carlito.Path, File.ReadAllBytes(carlito.Path)[..10]);

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("expected " + carlito.SizeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes");
        stderr.ShouldContain("FNT005");
    }

    [Fact]
    public void A_missing_file_refuses_the_run()
    {
        using TestProfile tree = Verified(out FontFile carlito, out _);
        File.Delete(carlito.Path);

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT004");
        stderr.ShouldContain("Carlito-Regular.ttf");
    }

    /// <summary>
    /// The closed set leaking. An extra face in the directory is a face the engine will resolve and
    /// nobody locked, so the two profile columns would stop differing only by their font sets.
    /// </summary>
    [Fact]
    public void An_undeclared_extra_font_refuses_the_run()
    {
        using TestProfile tree = Verified(out _, out _);
        tree.Place(FontProfile.OflOnly, "Interloper-Regular.ttf", Face("Interloper"));

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT006");
        stderr.ShouldContain("Interloper-Regular.ttf");
    }

    /// <summary>
    /// A non-font file beside the faces is not an interloper: FS-06 §1 step 1 opens only
    /// <c>.ttf</c>, <c>.otf</c> and <c>.ttc</c>, so the licence texts <c>fetch.ps1</c> writes
    /// beside them change nothing the engine can resolve.
    /// </summary>
    [Fact]
    public void A_non_font_file_in_the_directory_is_ignored()
    {
        using TestProfile tree = Verified(out _, out _);
        File.WriteAllText(Path.Combine(tree.Materialised(FontProfile.OflOnly), "README.txt"), "not a font");

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitOk, stderr);
    }

    [Fact]
    public void An_unregistered_profile_refuses_the_run_however_full_its_directory_is()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        tree.Place(FontProfile.MsFonts, "arial.ttf", Face("Arial"));
        tree.WriteLock(new FontLock(
            1,
            FontProfile.MsFonts,
            FontProfileState.Unregistered,
            ["Arial"],
            []));

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.MsFonts);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT003");
        stderr.ShouldContain("unregistered");
    }

    [Fact]
    public void A_locked_profile_with_no_rows_refuses_the_run()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        tree.WriteLock(new FontLock(1, FontProfile.OflOnly, FontProfileState.Locked, [], []));

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT003");
    }

    /// <summary>
    /// A lock recorded on a machine that did not have everything §2.5 asks for. Every file matches,
    /// so the bytes are fine — and the profile still cannot produce a comparable score, because a
    /// family it lacks becomes a substitution in every workbook that requests it.
    /// </summary>
    [Fact]
    public void A_lock_missing_a_required_family_refuses_the_run()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        FontFile carlito = tree.Place(FontProfile.OflOnly, "Carlito-Regular.ttf", Face("Carlito"));
        tree.WriteLock(new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Carlito", "Noto Sans"],
            [new FontLockEntry("Carlito", "Carlito-Regular.ttf", carlito.Sha256, carlito.SizeBytes, [])]));

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT007");
        stderr.ShouldContain("Noto Sans");
    }

    [Fact]
    public void A_profile_that_was_never_materialised_refuses_the_run()
    {
        using TestProfile tree = Verified(out _, out _);
        Directory.Delete(tree.Materialised(FontProfile.OflOnly), recursive: true);

        int code = tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT001");
        stderr.ShouldContain("not materialised");
    }

    /// <summary>
    /// A collection satisfies every family it declares. Without this the CJK half of
    /// <c>ofl-only</c> would report four required families as missing while carrying all of them.
    /// </summary>
    [Fact]
    public void A_collection_satisfies_every_family_it_declares()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        FontFile collection = tree.Place(
            FontProfile.OflOnly,
            "NotoSansCJK-Regular.ttc",
            SfntBuilder.Collection(
                [SfntBuilder.Windows(16, "Noto Sans CJK JP")],
                [SfntBuilder.Windows(16, "Noto Sans CJK KR")]));

        tree.WriteLock(new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Noto Sans CJK JP", "Noto Sans CJK KR"],
            [
                new FontLockEntry(
                    "Noto Sans CJK JP",
                    "NotoSansCJK-Regular.ttc",
                    collection.Sha256,
                    collection.SizeBytes,
                    ["Noto Sans CJK JP", "Noto Sans CJK KR"]),
            ]));

        tree.Run(out _, out string stderr, "verify", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitOk, stderr);
    }

    /// <summary>Offset of the first byte of the first name string in a builder-written font.</summary>
    private static int IndexOfName(byte[] font)
    {
        // sfnt header (12) + one table record (16) + name header (6) + one record (12).
        const int NameStringStart = 12 + 16 + 6 + 12;
        NameStringStart.ShouldBeLessThan(font.Length);
        return NameStringStart;
    }
}
