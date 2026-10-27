namespace Rendlio.Tools.FontProfiles.Tests;

/// <summary>
/// The procedure <c>spec/font-profiles/ms-fonts/README.md</c> hands an operator, driven end to end:
/// refuse, record, bind, verify — and the one value that has to survive all four.
/// </summary>
/// <remarks>
/// <para>Every step of this has its own test elsewhere in this suite. The SEQUENCE does not, and the
/// sequence is what the rig runbook references: an operator commissions a machine by running these
/// verbs in this order, committing what the second one writes, and pasting the hash it printed into
/// the machine's row in <c>docs/ops/oracle-rig.md</c> (FS-13 §2.1). A step that is individually
/// correct and does not compose with the next one is a checklist that fails on a rig, at the moment
/// there is nothing to compare against.</para>
/// <para>The hash is the part with two ends far apart. <c>record</c> prints it on the rig; §2.2's
/// <c>oracle.json</c> sidecars cross-check every later baseline against the registered value, and
/// <c>verify</c> prints it before each run. Computed even slightly differently at either end, the
/// registered row would never match again and the mismatch would look like a font set that had
/// changed.</para>
/// </remarks>
public sealed class CommissioningTests
{
    private static byte[] Face(string family) => SfntBuilder.Font(SfntBuilder.Windows(16, family));

    /// <summary>
    /// The rig's whole commissioning path. The lock starts in the state this repository commits it
    /// in — <c>unregistered</c>, no rows — and nothing may be scored under it until a machine has
    /// been measured.
    /// </summary>
    [Fact]
    public void The_commissioning_sequence_is_refuse_then_record_bind_and_verify()
    {
        using var tree = TestProfile.Create(FontProfile.MsFonts);
        tree.WriteLock(new FontLock(
            1,
            FontProfile.MsFonts,
            FontProfileState.Unregistered,
            ["Arial", "Segoe UI"],
            []));

        tree.Run(out _, out string unregistered, "verify", "--profile", FontProfile.MsFonts)
            .ShouldBe(Program.ExitInfrastructure);
        unregistered.ShouldContain("FNT003");

        // The two directories the checklist passes, in the order it passes them: a per-user install
        // shadows a machine-wide one on Windows, so which of the two a run used is the operator's
        // decision. ARIALN.TTF is the face whose file name looks like one §2.5 asks for and whose
        // `name` table does not; seguisb.ttf is the one whose ID 16 says it is.
        string perUser = Directory.CreateDirectory(Path.Combine(tree.Root, "user-fonts")).FullName;
        string machine = Directory.CreateDirectory(Path.Combine(tree.Root, "windows-fonts")).FullName;
        File.WriteAllBytes(Path.Combine(machine, "arial.ttf"), Face("Arial"));
        File.WriteAllBytes(Path.Combine(machine, "ARIALN.TTF"), Face("Arial Narrow"));
        File.WriteAllBytes(
            Path.Combine(perUser, "seguisb.ttf"),
            SfntBuilder.Font(SfntBuilder.Windows(1, "Segoe UI Semibold"), SfntBuilder.Windows(16, "Segoe UI")));

        tree.Run(out string recorded, out string recordErr, "record", "--profile", FontProfile.MsFonts,
            "--from", perUser, "--from", machine)
            .ShouldBe(Program.ExitOk, recordErr);
        recorded.ShouldContain("recorded 2 fonts");
        recorded.ShouldContain("covering Arial, Segoe UI");

        // Registered, and still not materialised: the lock now describes files the run directory
        // does not have, which is FNT004 and no longer FNT003.
        tree.Run(out _, out string unbound, "verify", "--profile", FontProfile.MsFonts)
            .ShouldBe(Program.ExitInfrastructure);
        unbound.ShouldContain("FNT004");
        unbound.ShouldNotContain("FNT003");

        tree.Run(out string bound, out string bindErr, "bind", "--profile", FontProfile.MsFonts,
            "--from", perUser, "--from", machine)
            .ShouldBe(Program.ExitOk, bindErr);
        bound.ShouldContain("2 fonts materialised");

        tree.Run(out string verified, out string verifyErr, "verify", "--profile", FontProfile.MsFonts)
            .ShouldBe(Program.ExitOk, verifyErr);
        verified.ShouldContain("2 fonts verified");

        // The value the operator pastes into the machine's row is the value every later run reports.
        HashIn(verified).ShouldBe(
            HashIn(recorded),
            "the fontListHash recorded at commissioning is what §2.2's sidecars cross-check against");

        // And the committed half of the profile still carries nothing but the record.
        Directory.EnumerateFiles(tree.Spec(FontProfile.MsFonts))
            .Select(Path.GetFileName)
            .ShouldBe([FontProfile.LockFileName]);
    }

    /// <summary>
    /// Three routes to the same value: the lock a run is pinned to, the directory an operator can
    /// point at, and the line <c>verify</c> prints. §2.5 gives the form one definition precisely so
    /// that a rig's installed set and a candidate profile are hashed by one implementation.
    /// </summary>
    [Fact]
    public void Every_route_to_a_profiles_font_list_hash_gives_one_value()
    {
        using var tree = TestProfile.Create(FontProfile.OflOnly);
        FontFile carlito = tree.Place(FontProfile.OflOnly, "Carlito-Regular.ttf", Face("Carlito"));
        FontFile caladea = tree.Place(FontProfile.OflOnly, "Caladea-Regular.ttf", Face("Caladea"));
        tree.WriteLock(new FontLock(
            1,
            FontProfile.OflOnly,
            FontProfileState.Locked,
            ["Caladea", "Carlito"],
            [
                new FontLockEntry("Carlito", carlito.FileName, carlito.Sha256, carlito.SizeBytes, []),
                new FontLockEntry("Caladea", caladea.FileName, caladea.Sha256, caladea.SizeBytes, []),
            ]));

        tree.Run(out string verified, out string verifyErr, "verify", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitOk, verifyErr);
        string expected = HashIn(verified);

        tree.Run(out string fromLock, out _, "hash-list", "--profile", FontProfile.OflOnly)
            .ShouldBe(Program.ExitOk);
        tree.Run(out string fromDirectory, out _, "hash-list", "--dir", tree.Materialised(FontProfile.OflOnly))
            .ShouldBe(Program.ExitOk);

        fromLock.Trim().ShouldBe(expected);
        fromDirectory.Trim().ShouldBe(expected, "a directory that verified against its lock hashes with it");
    }

    /// <summary>The <c>fontListHash</c> a verdict line ends with.</summary>
    /// <param name="verdict">The line the tool printed.</param>
    /// <returns>The 64 lower-case hex characters.</returns>
    private static string HashIn(string verdict)
    {
        const string Marker = "fontListHash ";

        int at = verdict.IndexOf(Marker, StringComparison.Ordinal);
        at.ShouldBeGreaterThan(-1, verdict);

        string hash = verdict[(at + Marker.Length)..].Trim();
        FontLockReader.IsSha256(hash).ShouldBeTrue(hash);
        return hash;
    }
}
