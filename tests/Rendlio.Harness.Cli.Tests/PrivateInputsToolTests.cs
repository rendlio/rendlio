using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>tools/private-inputs/private-inputs.ps1</c> driven as the operator drives it — four modes, a
/// staged set of real files, and the exit code each invocation returns.
/// </summary>
/// <remarks>
/// <para><strong>What this covers that the instrument's own control does not.</strong>
/// <c>-SelfTest</c> exercises the two functions that read a directory; it never runs the script's
/// mode dispatch, so nothing checked the exit codes. <c>tools/private-inputs/README.md</c> §4 says
/// as much — "what it does not cover: the exit codes of the four modes, which are a person's
/// command" — but those codes are a published contract, not a convenience:
/// <c>docs/ops/private-inputs.md</c> §3 states "Exit 0 is <em>this is the registered set</em>. Exit 1
/// names every file that differs and why. Exit 2 is the input being unusable … and is never a
/// verdict about the bytes." The 2-versus-1 half is the consequential one. An operator who mistypes
/// a path and reads back "this copy is NOT the recorded set" has been told their private inputs are
/// corrupt when in fact nothing was read at all — and that set is the one thing on this machine no
/// gate can restore. So every unusable input below asserts <c>2</c> and, in the same breath,
/// <c>not 1</c>.</para>
/// <para><strong>And that the recipe is a property of the format.</strong>
/// <c>tools/private-inputs/README.md</c> §1 claims a digest "is re-derivable the same way, by hand,
/// from a manifest — so the recipe is checkable and not a property of this script". The standing
/// check of that claim is a hard-coded constant, which cannot tell a script that changed from a
/// constant that was changed with it.
/// <see cref="The_set_digest_is_the_sha256_of_manifest_lines_this_suite_builds_itself"/> is a second
/// implementation: it hashes the files, lays the lines out and reduces them in C#, and the number
/// has to be the one the instrument prints. A registered digest identifies files that are not in
/// this repository, so the recipe behind it is worth holding from two sides.</para>
/// <para><strong>Why a culture row.</strong> The sort that orders the manifest decides the digest,
/// and this is measured history rather than a worry: the implementation record for RE-1312 states
/// the first manifest written for the registered set was ordered by <c>Sort-Object -CaseSensitive</c>,
/// which is culture-aware, and that it carried a different digest for the same bytes.
/// <see cref="The_set_digest_does_not_move_with_the_culture_the_instrument_runs_under"/> re-runs
/// <c>-Digest</c> in a child pinned to <c>cs-CZ</c> — whose collation treats <c>ch</c> as one letter
/// sorting after <c>h</c>, so <c>chi.bin</c> moves to the end of a linguistic order while an ordinal
/// one leaves it third — and carries its own must-open control, so a box whose ICU stopped tailoring
/// Czech reddens rather than passing a test that has quietly stopped testing.</para>
/// <para><strong>No private input is read here.</strong> Every set below is staged by the test from
/// bytes it writes itself, in a throwaway directory. FS-13 §1.1 keeps the real sets out of this
/// repository, so a suite that needed one could not run at all — the same arrangement
/// <see cref="TestCorpus"/> records for the corpus.</para>
/// </remarks>
public sealed class PrivateInputsToolTests
{
    /// <summary>The instrument, relative to the repo root.</summary>
    private const string Script = "tools/private-inputs/private-inputs.ps1";

    /// <summary>The register that states the exit codes asserted here.</summary>
    private const string Record = "docs/ops/private-inputs.md";

    /// <summary>
    /// A culture whose collation disagrees with an ordinal one about a name in <see cref="Staged"/>:
    /// Czech treats <c>ch</c> as one letter, sorting after <c>h</c>.
    /// </summary>
    private const string HostileCulture = "cs-CZ";

    /// <summary>Hashing four small files is not a measurement; a ceiling reached here is a diagnosis.</summary>
    private const int PatienceMilliseconds = 120_000;

    /// <summary>
    /// The staged set: name to contents. <c>Delta.bin</c> and <c>chi.bin</c> are the two ordering
    /// controls — the first moves between a case-sensitive linguistic order and an ordinal one, the
    /// second between <c>cs-CZ</c> and everywhere else — and the payloads differ in length so a
    /// verdict cannot be right about the files for the wrong reason.
    /// </summary>
    private static readonly (string Name, string Body)[] Staged =
    [
        ("alpha.bin", "alpha\n"),
        ("Delta.bin", "delta\n"),
        ("chi.bin", "chi chi chi\n"),
        ("hotel.bin", "hotel\n"),
    ];

    [Fact]
    public void The_write_then_verify_recipe_the_register_documents_exits_zero()
    {
        using var scratch = new TempDirectory();
        string set = Stage(scratch.Path);
        string manifest = Path.Combine(scratch.Path, "store.manifest.json");

        (int wrote, string writeOutput) = RunTool("-Write", "-Path", set, "-Manifest", manifest);
        wrote.ShouldBe(0, $"-Write exited {wrote}.\n{writeOutput}");
        File.Exists(manifest).ShouldBeTrue("-Write reported success and wrote no manifest.");

        // Both arguments together, which is the form §3 of the register prints for a registered set.
        (int verified, string verifyOutput) = RunTool(
            "-Verify", "-Path", set, "-Manifest", manifest, "-ExpectedDigest", DigestFrom(writeOutput));

        verified.ShouldBe(
            0,
            "the set that was just recorded did not verify against its own manifest and digest. "
                + $"{Record} §3 documents exactly this invocation as the one an operator runs.\n{verifyOutput}");
        verifyOutput.ShouldContain("The set on disk is the set that was recorded.", Case.Sensitive);
    }

    [Theory]
    [InlineData("a file edited to the same length", "changed  chi.bin")]
    [InlineData("a file removed", "missing  chi.bin")]
    [InlineData("a file added beside the set", "extra    zeta.bin")]
    [InlineData("a digest that is not the recorded one", "digest   set digest is")]
    public void A_difference_exits_one_and_names_what_moved(string mutation, string expected)
    {
        using var scratch = new TempDirectory();
        string set = Stage(scratch.Path);
        string manifest = Path.Combine(scratch.Path, "store.manifest.json");
        RunTool("-Write", "-Path", set, "-Manifest", manifest).Exit.ShouldBe(0);

        string[] arguments = ["-Verify", "-Path", set, "-Manifest", manifest];
        switch (mutation)
        {
            case "a file edited to the same length":
                // The case a size-only check cannot see: eleven bytes either way.
                Write(set, "chi.bin", "CHI chi chi\n");
                break;
            case "a file removed":
                File.Delete(Path.Combine(set, "chi.bin"));
                break;
            case "a file added beside the set":
                Write(set, "zeta.bin", "zeta\n");
                break;
            case "a digest that is not the recorded one":
                arguments = ["-Verify", "-Path", set, "-ExpectedDigest", new string('0', 64)];
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(mutation),
                    mutation,
                    "This row names no mutation this test performs, so it would assert against an "
                        + "untouched set and pass for the wrong reason.");
        }

        (int exit, string output) = RunTool(arguments);

        output.ShouldContain(
            expected,
            Case.Sensitive,
            customMessage: $"a set with '{mutation}' was not reported in the shape {Record} §3 "
                + $"promises — \"exit 1 names every file that differs and why\".\n{output}");
        exit.ShouldBe(1, $"a set with '{mutation}' exited {exit} rather than 1.\n{output}");
    }

    [Theory]
    [InlineData("no mode at all")]
    [InlineData("two modes at once")]
    [InlineData("a mode with no -Path")]
    [InlineData("a directory that is not there")]
    [InlineData("a subdirectory inside the set")]
    [InlineData("an explicit -Manifest that is not there")]
    [InlineData("an -ExpectedDigest that is not a hash")]
    [InlineData("nothing to verify against")]
    public void An_unusable_input_exits_two_and_never_one(string situation)
    {
        using var scratch = new TempDirectory();
        string set = Stage(scratch.Path);

        string[] arguments = situation switch
        {
            "no mode at all" => [],
            "two modes at once" => ["-Write", "-Digest", "-Path", set],
            "a mode with no -Path" => ["-Digest"],
            "a directory that is not there" => ["-Digest", "-Path", Path.Combine(scratch.Path, "absent")],
            "a subdirectory inside the set" => ["-Digest", "-Path", Nest(set)],
            "an explicit -Manifest that is not there" =>
                ["-Verify", "-Path", set, "-Manifest", Path.Combine(scratch.Path, "absent.json")],
            "an -ExpectedDigest that is not a hash" => ["-Verify", "-Path", set, "-ExpectedDigest", "not-a-hash"],

            // No manifest was written beside this set and no digest was supplied, so -Verify has
            // nothing to compare against. Silence here would read as a clean set.
            "nothing to verify against" => ["-Verify", "-Path", set],
            _ => throw new ArgumentOutOfRangeException(
                nameof(situation),
                situation,
                "This row names no invocation this test builds, so it would run the script with no "
                    + "arguments and pass on the wrong code."),
        };

        (int exit, string output) = RunTool(arguments);

        exit.ShouldNotBe(
            1,
            $"'{situation}' exited 1, which {Record} §3 reserves for a set whose BYTES differ. An "
                + "operator reading that is told their private inputs are corrupt when nothing was "
                + $"read at all.\n{output}");
        exit.ShouldBe(2, $"'{situation}' exited {exit}; {Record} §3 makes an unusable input 2.\n{output}");
    }

    [Fact]
    public void The_digest_mode_prints_what_the_write_mode_records()
    {
        using var scratch = new TempDirectory();
        string set = Stage(scratch.Path);

        (int wrote, string writeOutput) = RunTool(
            "-Write", "-Path", set, "-Manifest", Path.Combine(scratch.Path, "store.manifest.json"));
        wrote.ShouldBe(0, writeOutput);

        (int exit, string digestOutput) = RunTool("-Digest", "-Path", set);
        exit.ShouldBe(0, digestOutput);

        digestOutput.Trim().ShouldBe(
            DigestFrom(writeOutput),
            $"{Record} §3 offers -Digest as the reading that settles a copy found with no manifest "
                + "to hand. It settles nothing unless it is the number -Write registered.");
    }

    [Fact]
    public void A_manifest_written_twice_over_an_unchanged_set_is_byte_identical()
    {
        using var scratch = new TempDirectory();
        string set = Stage(scratch.Path);
        string first = Path.Combine(scratch.Path, "first.manifest.json");
        string second = Path.Combine(scratch.Path, "second.manifest.json");

        RunTool("-Write", "-Path", set, "-Manifest", first).Exit.ShouldBe(0);
        RunTool("-Write", "-Path", set, "-Manifest", second).Exit.ShouldBe(0);

        // Bytes, not parsed content: a BOM, a CRLF or a stamped field would each leave the parsed
        // document equal and the file a different one, and it is the file a person hashes.
        File.ReadAllBytes(second).ShouldBe(
            File.ReadAllBytes(first),
            "tools/private-inputs/README.md §1 states that writing a manifest twice over an "
                + "unchanged set gives the same bytes, and that this is what makes a digest "
                + "quotable in a record. A manifest that carried a clock would re-identify nothing.");
    }

    [Fact]
    public void The_set_digest_is_the_sha256_of_manifest_lines_this_suite_builds_itself()
    {
        using var scratch = new TempDirectory();
        string set = Stage(scratch.Path);

        (int exit, string output) = RunTool("-Digest", "-Path", set);
        exit.ShouldBe(0, output);

        output.Trim().ShouldBe(
            DigestOf(set),
            "the digest the instrument prints is not the one this suite derives from the documented "
                + "recipe — lines \"<sha256>  <length>  <name>\" ordinal by name, each closed by LF, "
                + "hashed as UTF-8 without a BOM. tools/private-inputs/README.md §1 claims the recipe "
                + $"is \"checkable and not a property of this script\"; this is that check. Every digest "
                + $"in {Record} was taken with it, over files that are not in this repository and "
                + "cannot be re-measured here.");
    }

    [Fact]
    public void The_set_digest_does_not_move_with_the_culture_the_instrument_runs_under()
    {
        using var scratch = new TempDirectory();
        string set = Stage(scratch.Path);

        (int ambient, string ambientOutput) = RunTool("-Digest", "-Path", set);
        ambient.ShouldBe(0, ambientOutput);

        (int hostile, string hostileOutput) = RunUnderCulture(HostileCulture, set);
        hostile.ShouldBe(0, $"-Digest under {HostileCulture} exited {hostile}.\n{hostileOutput}");

        // The must-open control, taken inside the hostile child rather than assumed of it. An
        // ordinal comparer puts 'chi.bin' before 'hotel.bin' on the third byte; cs-CZ's collation
        // makes 'ch' one letter sorting after 'h', so the two swap. If this line ever reads back the
        // ordinal order the culture did not take — an ICU without Czech tailoring, a child that
        // ignored the assignment — and the assertion below would hold for a set with no hostile
        // ordering in it at all.
        hostileOutput.ShouldContain(
            "sortprobe=hotel.bin,chi.bin",
            Case.Sensitive,
            customMessage: $"the child did not sort differently under {HostileCulture}, so this test "
                + "is no longer varying the thing it claims to vary. Check that the culture was "
                + $"applied and that this box's ICU still tailors {HostileCulture}.\n{hostileOutput}");

        LastDigestLine(hostileOutput).ShouldBe(
            ambientOutput.Trim(),
            $"the set digest moved when the instrument ran under {HostileCulture}. The order of the "
                + "manifest's lines decides the digest, so a culture-aware sort gives one set two "
                + "identities on two boxes — which is what happened once already: the first manifest "
                + "written for the registered set was ordered that way and carried a different "
                + "number for the same bytes.");
    }

    [Fact]
    public void Write_refuses_to_replace_a_manifest_unless_it_is_forced()
    {
        using var scratch = new TempDirectory();
        string set = Stage(scratch.Path);
        string manifest = Path.Combine(scratch.Path, "store.manifest.json");

        RunTool("-Write", "-Path", set, "-Manifest", manifest).Exit.ShouldBe(0);
        byte[] before = File.ReadAllBytes(manifest);

        (int refused, string refusedOutput) = RunTool("-Write", "-Path", set, "-Manifest", manifest);
        refused.ShouldBe(
            2,
            "a second -Write over an existing manifest must be refused: a manifest is the only "
                + $"per-file identity a registered set has, and {Record} §1 rule 4 keeps it out of "
                + $"this repository, so an overwrite has nothing to be recovered from.\n{refusedOutput}");
        File.ReadAllBytes(manifest).ShouldBe(before, "the refused write still replaced the manifest.");

        RunTool("-Write", "-Path", set, "-Manifest", manifest, "-Force").Exit.ShouldBe(
            0,
            "-Force is the documented way to replace a manifest and did not.");
    }

    /// <summary>Writes the <see cref="Staged"/> set into a fresh <c>set</c> directory.</summary>
    /// <param name="scratch">The throwaway root; the manifest's default sibling path is under it.</param>
    /// <returns>The set directory.</returns>
    private static string Stage(string scratch)
    {
        string set = Path.Combine(scratch, "set");
        Directory.CreateDirectory(set);
        foreach ((string name, string body) in Staged)
        {
            Write(set, name, body);
        }

        return set;
    }

    /// <summary>Writes one file as UTF-8 without a BOM, so its length is the bytes named here.</summary>
    /// <param name="directory">Where it goes.</param>
    /// <param name="name">Its name.</param>
    /// <param name="body">Its contents, LF-terminated.</param>
    private static void Write(string directory, string name, string body) =>
        File.WriteAllBytes(Path.Combine(directory, name), new UTF8Encoding(false).GetBytes(body));

    /// <summary>Puts a directory inside the set, which a manifest cannot describe.</summary>
    /// <param name="set">The set directory.</param>
    /// <returns>The same set directory, now holding a subdirectory.</returns>
    private static string Nest(string set)
    {
        Directory.CreateDirectory(Path.Combine(set, "nested"));
        return set;
    }

    /// <summary>
    /// The documented recipe, implemented here rather than read off the instrument: each file as
    /// <c>&lt;sha256&gt;  &lt;length&gt;  &lt;name&gt;</c>, ordinal by name, LF-closed, and the
    /// SHA-256 of that text as UTF-8 without a BOM.
    /// </summary>
    /// <param name="set">The directory to identify.</param>
    /// <returns>The 64-character lower-case set digest.</returns>
    private static string DigestOf(string set)
    {
        string[] names = [.. Directory.GetFiles(set).Select(Path.GetFileName).OfType<string>()];
        Array.Sort(names, StringComparer.Ordinal);

        var manifest = new StringBuilder();
        foreach (string name in names)
        {
            byte[] bytes = File.ReadAllBytes(Path.Combine(set, name));
            manifest.Append(CultureInfo.InvariantCulture, $"{Convert.ToHexStringLower(SHA256.HashData(bytes))}  ");
            manifest.Append(CultureInfo.InvariantCulture, $"{bytes.Length}  {name}\n");
        }

        return Convert.ToHexStringLower(SHA256.HashData(new UTF8Encoding(false).GetBytes(manifest.ToString())));
    }

    /// <summary>The digest off a <c>-Write</c> run's own report.</summary>
    /// <param name="output">Everything the run wrote.</param>
    /// <returns>The 64-character digest.</returns>
    private static string DigestFrom(string output) => Field(output, "digest:");

    /// <summary>The digest a culture-pinned child printed, which also wrote the control line.</summary>
    /// <param name="output">Everything the child wrote.</param>
    /// <returns>The 64-character digest.</returns>
    private static string LastDigestLine(string output) =>
        output.Split('\n').Select(line => line.Trim()).Last(line => line.Length == 64);

    /// <summary>One <c>label: value</c> line of a run's report.</summary>
    /// <param name="output">Everything the run wrote.</param>
    /// <param name="label">The label, colon included.</param>
    /// <returns>The value.</returns>
    private static string Field(string output, string label)
    {
        string? line = output.Split('\n')
            .Select(candidate => candidate.Trim())
            .FirstOrDefault(candidate => candidate.StartsWith(label, StringComparison.Ordinal));

        line.ShouldNotBeNull($"no '{label}' line in the run's report.\n{output}");
        return line[label.Length..].Trim();
    }

    /// <summary>Runs the instrument and returns its verdict.</summary>
    /// <param name="arguments">The command line, after the script path.</param>
    /// <returns>The exit code and everything the child wrote.</returns>
    private static (int Exit, string Output) RunTool(params string[] arguments)
    {
        ProcessStartInfo startInfo = Child();
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(ScriptPath);
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return Drive(startInfo);
    }

    /// <summary>
    /// Runs <c>-Digest</c> in a child whose thread culture is <paramref name="culture"/>, and has it
    /// print a control first: how <c>Sort-Object -CaseSensitive</c> — the culture-aware sort this
    /// instrument must not be using — orders two of the staged names under that culture.
    /// </summary>
    /// <param name="culture">A named culture whose collation is not ordinal.</param>
    /// <param name="set">The set directory.</param>
    /// <returns>The exit code and everything the child wrote.</returns>
    private static (int Exit, string Output) RunUnderCulture(string culture, string set)
    {
        // -Command rather than -File: a child inherits the machine's locale, and no environment
        // variable pins .NET's culture on Windows, so the assignment has to happen inside the child
        // before the script is invoked.
        string command =
            $"[Threading.Thread]::CurrentThread.CurrentCulture = [Globalization.CultureInfo]::new('{culture}'); "
                + "Write-Host ('sortprobe=' + ((@('chi.bin','hotel.bin') | Sort-Object -CaseSensitive) -join ',')); "
                + $"& {Quote(ScriptPath)} -Digest -Path {Quote(set)}";

        ProcessStartInfo startInfo = Child();
        startInfo.ArgumentList.Add("-Command");
        startInfo.ArgumentList.Add(command);

        return Drive(startInfo);
    }

    /// <summary>A PowerShell single-quoted literal, apostrophes doubled.</summary>
    /// <param name="value">The path.</param>
    /// <returns>The quoted literal.</returns>
    private static string Quote(string value) =>
        "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>The instrument's absolute path.</summary>
    private static string ScriptPath =>
        Path.Combine(TestCorpus.RepoRoot, Script.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>A <c>pwsh</c> child in the shape the sibling suites use.</summary>
    /// <returns>The start info, awaiting its arguments.</returns>
    private static ProcessStartInfo Child()
    {
        var startInfo = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = TestCorpus.RepoRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-NonInteractive");
        return startInfo;
    }

    /// <summary>
    /// Starts a child, drains it and waits. Both pipes go to a reader BEFORE the wait: draining them
    /// in turn is the redirect deadlock, and a child that hangs hangs the test HOST — which costs a
    /// whole-solution re-run that carries no verdict at all.
    /// </summary>
    /// <param name="startInfo">The child to run.</param>
    /// <returns>Its exit code and everything it wrote, stdout first, LF-normalised.</returns>
    private static (int Exit, string Output) Drive(ProcessStartInfo startInfo)
    {
        Process process;
        try
        {
            process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Could not start 'pwsh'.");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                $"pwsh is not on PATH, so {Script} cannot be run here at all: it opens `#Requires "
                    + "-Version 7`. Install PowerShell 7 rather than deleting this test.",
                exception);
        }

        using (process)
        {
            Task<string> outDrain = process.StandardOutput.ReadToEndAsync();
            Task<string> errDrain = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(PatienceMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail(
                    $"pwsh did not exit within {PatienceMilliseconds} ms and was killed. Every "
                        + "invocation here stages four small files and hashes them, so a ceiling "
                        + "reached is a diagnosis and not a measurement.");
            }

            string stdout = outDrain.GetAwaiter().GetResult();
            string stderr = errDrain.GetAwaiter().GetResult();

            return (process.ExitCode, (stdout + stderr).Replace("\r\n", "\n", StringComparison.Ordinal));
        }
    }
}
