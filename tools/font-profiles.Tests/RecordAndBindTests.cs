namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// Recording a lock from a machine's installs, and materialising a locked profile from them —
/// the two halves of FS-13 §2.5's <c>ms-fonts</c> story, whose faces are never committed here.
/// </summary>
public sealed class RecordAndBindTests
{
    private static byte[] Face(string family) => SfntBuilder.Font(SfntBuilder.Windows(16, family));

    private static string Installs(TestProfile tree, params (string File, string Family)[] faces)
    {
        string directory = Path.Combine(tree.Root, "installs-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(directory);
        foreach ((string file, string family) in faces)
        {
            File.WriteAllBytes(Path.Combine(directory, file), Face(family));
        }

        return directory;
    }

    private static void WriteUnregistered(TestProfile tree, params string[] required) =>
        tree.WriteLock(new FontLock(1, FontProfile.MsFonts, FontProfileState.Unregistered, required, []));

    [Fact]
    public void Recording_writes_a_locked_file_for_exactly_the_required_families()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial", "Calibri");
        string installs = Installs(
            tree,
            ("arial.ttf", "Arial"),
            ("calibri.ttf", "Calibri"),
            ("comic.ttf", "Comic Sans MS"));

        int code = tree.Run(out string stdout, out string stderr, "record", "--profile", FontProfile.MsFonts, "--from", installs);

        code.ShouldBe(Program.ExitOk, stderr);
        stdout.ShouldContain("2 fonts");

        FontLockReader.Result read = FontLockReader.Load(tree.Root, FontProfile.MsFonts);
        read.Findings.ShouldBeEmpty();
        read.Lock!.State.ShouldBe(FontProfileState.Locked);
        read.Lock.Fonts.Select(static font => font.File).ShouldBe(["arial.ttf", "calibri.ttf"]);
        read.Lock.Provides("Comic Sans MS").ShouldBeFalse("a face nobody asked for is not part of the closed set");
    }

    /// <summary>
    /// The required families survive the recording. They are the profile's contract with FS-13
    /// §2.5, so a rig whose installs happened to be complete must not be able to erase the list
    /// that would have caught it if they were not.
    /// </summary>
    [Fact]
    public void Recording_keeps_the_required_families_the_unregistered_lock_declared()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial");
        string installs = Installs(tree, ("arial.ttf", "Arial"));

        tree.Run(out _, out string stderr, "record", "--profile", FontProfile.MsFonts, "--from", installs)
            .ShouldBe(Program.ExitOk, stderr);

        FontLockReader.Load(tree.Root, FontProfile.MsFonts).Lock!.RequiredFamilies.ShouldBe(["Arial"]);
    }

    /// <summary>
    /// A rig missing half of §2.5's stock set would substitute for those families in every score,
    /// and the substitution would read as an engine result. Refused, not warned.
    /// </summary>
    [Fact]
    public void Recording_refuses_when_the_machine_lacks_a_required_family()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial", "Aptos");
        string installs = Installs(tree, ("arial.ttf", "Arial"));

        int code = tree.Run(out _, out string stderr, "record", "--profile", FontProfile.MsFonts, "--from", installs);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT007");
        stderr.ShouldContain("Aptos");

        FontLockReader.Load(tree.Root, FontProfile.MsFonts).Lock!.State
            .ShouldBe(FontProfileState.Unregistered, "a refused recording must not have written the lock");
    }

    /// <summary>
    /// A per-user install shadowing a machine-wide one is a real arrangement on Windows. Which of
    /// the two a run used must be decided by the order the operator passed, not by whichever
    /// directory the filesystem happened to enumerate first.
    /// </summary>
    [Fact]
    public void The_first_source_directory_wins_for_a_repeated_file_name()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial");
        string user = Installs(tree, ("arial.ttf", "Arial"));
        string machine = Path.Combine(tree.Root, "machine");
        Directory.CreateDirectory(machine);
        File.WriteAllBytes(Path.Combine(machine, "arial.ttf"), SfntBuilder.Font(
            SfntBuilder.Windows(16, "Arial"),
            SfntBuilder.Windows(4, "a different build of the same family")));

        string expected = FontDirectory.Read(Path.Combine(user, "arial.ttf")).Sha256;

        tree.Run(out _, out string stderr, "record", "--profile", FontProfile.MsFonts, "--from", user, "--from", machine)
            .ShouldBe(Program.ExitOk, stderr);

        FontLockReader.Load(tree.Root, FontProfile.MsFonts).Lock!.Fonts.Single().Sha256.ShouldBe(expected);
    }

    /// <summary>
    /// The example the rig commissioning checklist turns on, asserted rather than described. The
    /// two faces point opposite ways: <c>ARIALN.TTF</c> declares Arial Narrow, which §2.5 does not
    /// ask for, and stays out however much its file name looks like Arial's; <c>seguisb.ttf</c>
    /// declares ID 1 "Segoe UI Semibold" and ID 16 "Segoe UI", and FS-06 §1 reads ID 16 first, so
    /// it IS recorded — under Segoe UI. An operator who finds it in the lock is looking at the rule
    /// working, and the README says so because this test says so.
    /// </summary>
    [Fact]
    public void A_semibold_face_whose_id_16_is_the_required_family_is_recorded_under_it()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Segoe UI");
        string installs = Path.Combine(tree.Root, "windows-fonts");
        Directory.CreateDirectory(installs);
        File.WriteAllBytes(Path.Combine(installs, "seguisb.ttf"), SfntBuilder.Font(
            SfntBuilder.Windows(1, "Segoe UI Semibold"),
            SfntBuilder.Windows(16, "Segoe UI")));
        File.WriteAllBytes(Path.Combine(installs, "ARIALN.TTF"), SfntBuilder.Font(
            SfntBuilder.Windows(1, "Arial Narrow"),
            SfntBuilder.Windows(16, "Arial Narrow")));

        tree.Run(out _, out string stderr, "record", "--profile", FontProfile.MsFonts, "--from", installs)
            .ShouldBe(Program.ExitOk, stderr);

        FontLockEntry row = FontLockReader.Load(tree.Root, FontProfile.MsFonts).Lock!.Fonts.Single();
        row.File.ShouldBe("seguisb.ttf");
        row.Family.ShouldBe("Segoe UI");
    }

    [Fact]
    public void An_unreadable_font_is_named_rather_than_skipped_in_silence()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial");
        string installs = Installs(tree, ("arial.ttf", "Arial"));
        File.WriteAllBytes(Path.Combine(installs, "corrupt.ttf"), [0, 1, 2, 3]);

        tree.Run(out _, out string stderr, "record", "--profile", FontProfile.MsFonts, "--from", installs)
            .ShouldBe(Program.ExitOk, stderr);

        stderr.ShouldContain("skipped corrupt.ttf");
    }

    [Fact]
    public void Recording_twice_over_an_unchanged_machine_writes_identical_bytes()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial");
        string installs = Installs(tree, ("arial.ttf", "Arial"));
        string lockPath = Path.Combine(tree.Spec(FontProfile.MsFonts), FontProfile.LockFileName);

        tree.Run(out _, out _, "record", "--profile", FontProfile.MsFonts, "--from", installs);
        byte[] first = File.ReadAllBytes(lockPath);
        tree.Run(out _, out _, "record", "--profile", FontProfile.MsFonts, "--from", installs);

        File.ReadAllBytes(lockPath).ShouldBe(first);
    }

    [Fact]
    public void A_recorded_collection_carries_every_family_it_declares()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        tree.WriteLock(new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Unregistered,
            ["Noto Sans CJK JP"],
            []));
        string installs = Path.Combine(tree.Root, "cache");
        Directory.CreateDirectory(installs);
        File.WriteAllBytes(
            Path.Combine(installs, "NotoSansCJK-Regular.ttc"),
            SfntBuilder.Collection(
                [SfntBuilder.Windows(16, "Noto Sans CJK JP")],
                [SfntBuilder.Windows(16, "Noto Sans CJK KR")]));

        tree.Run(out _, out string stderr, "record", "--profile", FontProfile.OflOnly, "--from", installs)
            .ShouldBe(Program.ExitOk, stderr);

        FontLockEntry row = FontLockReader.Load(tree.Root, FontProfile.OflOnly).Lock!.Fonts.Single();
        row.Family.ShouldBe("Noto Sans CJK JP");
        row.CollectionFamilies.ShouldBe(["Noto Sans CJK JP", "Noto Sans CJK KR"]);
    }

    [Fact]
    public void Binding_materialises_the_locked_set_and_the_result_verifies()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial", "Calibri");
        string installs = Installs(tree, ("arial.ttf", "Arial"), ("calibri.ttf", "Calibri"), ("other.ttf", "Other"));
        tree.Run(out _, out _, "record", "--profile", FontProfile.MsFonts, "--from", installs);

        int code = tree.Run(out string stdout, out string stderr, "bind", "--profile", FontProfile.MsFonts, "--from", installs);

        code.ShouldBe(Program.ExitOk, stderr);
        stdout.ShouldContain("2 fonts materialised");
        Directory.EnumerateFiles(tree.Materialised(FontProfile.MsFonts))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["arial.ttf", "calibri.ttf"]);

        tree.Run(out _, out string verifyErr, "verify", "--profile", FontProfile.MsFonts)
            .ShouldBe(Program.ExitOk, verifyErr);
    }

    /// <summary>
    /// A half-materialised profile is the worst outcome available: its absent faces become
    /// substitutions the scoreboard would attribute to the engine. So one bad file stops the whole
    /// bind before the first byte is written.
    /// </summary>
    [Fact]
    public void Binding_copies_nothing_when_one_locked_file_cannot_be_resolved()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial", "Calibri");
        string installs = Installs(tree, ("arial.ttf", "Arial"), ("calibri.ttf", "Calibri"));
        tree.Run(out _, out _, "record", "--profile", FontProfile.MsFonts, "--from", installs);
        File.Delete(Path.Combine(installs, "calibri.ttf"));

        int code = tree.Run(out _, out string stderr, "bind", "--profile", FontProfile.MsFonts, "--from", installs);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT004");
        Directory.EnumerateFiles(tree.Materialised(FontProfile.MsFonts)).ShouldBeEmpty();
    }

    [Fact]
    public void Binding_refuses_a_source_file_whose_bytes_do_not_match_the_lock()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial");
        string installs = Installs(tree, ("arial.ttf", "Arial"));
        tree.Run(out _, out _, "record", "--profile", FontProfile.MsFonts, "--from", installs);
        File.WriteAllBytes(Path.Combine(installs, "arial.ttf"), SfntBuilder.Font(
            SfntBuilder.Windows(16, "Arial"),
            SfntBuilder.Windows(4, "an update that moved the bytes")));

        int code = tree.Run(out _, out string stderr, "bind", "--profile", FontProfile.MsFonts, "--from", installs);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT005");
        Directory.EnumerateFiles(tree.Materialised(FontProfile.MsFonts)).ShouldBeEmpty();
    }

    /// <summary>
    /// A bind that reported "materialised" and left the very next <c>verify</c> red was the defect:
    /// the locked set was copied in and nothing was ever taken out, so a face that left the lock
    /// stayed in the directory as FNT006. Refused rather than deleted — nothing here repairs what
    /// it checks, and a mistyped <c>--dir</c> is not a directory to start removing font files from.
    /// </summary>
    [Fact]
    public void Binding_over_a_directory_holding_a_face_the_lock_dropped_is_refused()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial", "Calibri");
        string both = Installs(tree, ("arial.ttf", "Arial"), ("calibri.ttf", "Calibri"));
        tree.Run(out _, out _, "record", "--profile", FontProfile.MsFonts, "--from", both);
        tree.Run(out _, out _, "bind", "--profile", FontProfile.MsFonts, "--from", both);

        // Calibri leaves the profile: re-recorded against a contract, and a machine, without it.
        WriteUnregistered(tree, "Arial");
        string one = Installs(tree, ("arial.ttf", "Arial"));
        tree.Run(out _, out _, "record", "--profile", FontProfile.MsFonts, "--from", one);

        int code = tree.Run(out _, out string stderr, "bind", "--profile", FontProfile.MsFonts, "--from", one);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT006");
        stderr.ShouldContain("calibri.ttf");
        stderr.ShouldContain("fonts/ms-fonts", Case.Sensitive, "a finding names the directory repo-relatively");
    }

    /// <summary>
    /// The other side of the same rule: re-binding an unchanged lock over the directory it already
    /// wrote is not "an undeclared extra", it is the normal before-a-run step FS-13 §2.5 asks for.
    /// </summary>
    [Fact]
    public void Binding_twice_over_an_unchanged_lock_is_allowed()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial");
        string installs = Installs(tree, ("arial.ttf", "Arial"));
        tree.Run(out _, out _, "record", "--profile", FontProfile.MsFonts, "--from", installs);
        tree.Run(out _, out _, "bind", "--profile", FontProfile.MsFonts, "--from", installs);

        tree.Run(out string stdout, out string stderr, "bind", "--profile", FontProfile.MsFonts, "--from", installs)
            .ShouldBe(Program.ExitOk, stderr);

        stdout.ShouldContain("1 font materialised");
        tree.Run(out _, out string verifyErr, "verify", "--profile", FontProfile.MsFonts)
            .ShouldBe(Program.ExitOk, verifyErr);
    }

    [Fact]
    public void Binding_an_unregistered_profile_is_refused()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        WriteUnregistered(tree, "Arial");
        string installs = Installs(tree, ("arial.ttf", "Arial"));

        int code = tree.Run(out _, out string stderr, "bind", "--profile", FontProfile.MsFonts, "--from", installs);

        code.ShouldBe(Program.ExitInfrastructure);
        stderr.ShouldContain("FNT003");
    }
}
