using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// <c>docs/ops/private-inputs.md</c> — the register of the file sets a local acceptance run
/// measures — and <c>tools/private-inputs/private-inputs.ps1</c>, the instrument that identifies
/// one. FS-13 §1.1 keeps those files out of this repository, so no test can hash them and no gate
/// can tell you a registered set has gone. What a build CAN hold is the register's shape, its
/// redaction, and the instrument's own control.
/// </summary>
/// <remarks>
/// <para><strong>Why the redaction needs a test.</strong> The register is published and the files it
/// registers are not redistributable. FS-13 §1.6 allows confidential files to appear "only as counts
/// inside aggregate percentages, never per-file rows", and the tempting edit — pasting a manifest's
/// 36 names and hashes into the table so the record is "complete" — is exactly the one that breaks
/// it. So the aggregate is asserted to BE an aggregate: one digest per registered set and no other
/// hash, no workbook file name anywhere in the file.</para>
/// <para><strong>Scope, deliberately.</strong> This reads one document. It is not a tree-wide sweep
/// for confidential identities, and it would be a false one if it were: two merged records under
/// <c>docs/internal/design-notes/</c> already name a workbook of the registered set each, from
/// work that predates the rule, and the register says so in as many words rather than leaving a
/// sweep to discover it.</para>
/// <para><strong>The location rule is the reason the register exists.</strong> RE-1206 staged a
/// working copy of its acceptance battery in <c>%TEMP%</c>; the copy was swept and the set was
/// reported lost though the originals were untouched. A registered location that is a temporary
/// directory would re-open that hole, so it reddens here.</para>
/// <para><strong>No <see cref="Path.IsPathRooted(string)"/> below.</strong> The register names
/// Windows paths and this suite runs on Linux CI too, where <c>Path.IsPathRooted("C:/x")</c> is
/// false — <c>docs/DEVELOPMENT.md</c> §6's platform-sensitivity checklist, row 2. The shape is
/// asserted with a pattern that means the same thing on both.</para>
/// </remarks>
public sealed class PrivateInputsRecordTests
{
    /// <summary>The register.</summary>
    private const string Record = "docs/ops/private-inputs.md";

    /// <summary>The instrument — PowerShell, not a project: nothing in the solution builds it.</summary>
    private const string Script = "tools/private-inputs/private-inputs.ps1";

    /// <summary>The instrument's own documentation.</summary>
    private const string Readme = "tools/private-inputs/README.md";

    /// <summary>The heading whose table is the register itself.</summary>
    private const string RegisterHeading = "## 2. Registered sets";

    /// <summary>The manifest line, which is what a set digest is taken over.</summary>
    private const string ManifestLineShape = "<sha256>  <length>  <name>";

    /// <summary>A SHA-256 written out in hex, in either case.</summary>
    private const string HexHash = @"\b[0-9a-fA-F]{64}\b";

    /// <summary>The self-test is four small files and a few hashes; this is a diagnosis, not a measurement.</summary>
    private const int PatienceMilliseconds = 120_000;

    /// <summary>
    /// How many checks the control ran when this floor was set. A floor in the shape
    /// <c>spec/test-assemblies.json</c> uses, and for the same reason: adding a check costs nothing,
    /// and losing one has to be a deliberate edit here rather than a control that quietly got
    /// smaller.
    /// </summary>
    private const int SelfTestChecks = 13;

    /// <summary>A repo file, read whole.</summary>
    /// <param name="relative">Its forward-slashed path from the repo root.</param>
    /// <returns>The text.</returns>
    private static string Text(string relative) =>
        File.ReadAllText(Path.Combine(TestCorpus.RepoRoot, relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>The rows of the register's table, header included, as cell arrays.</summary>
    /// <returns>The header row first, then one array per registered set.</returns>
    private static List<string[]> RegisterRows()
    {
        string[] lines = Text(Record).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith(RegisterHeading, StringComparison.Ordinal));
        start.ShouldBeGreaterThanOrEqualTo(
            0,
            $"{Record} no longer has a '{RegisterHeading}' section, so this suite is reading nothing. "
                + "If the register moved, move these assertions with it rather than letting them pass "
                + "over an empty table.");

        List<string[]> rows = [];
        for (int at = start + 1; at < lines.Length; at++)
        {
            string line = lines[at].Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }

            // The separator row carries only dashes and colons; everything else that opens with a
            // pipe is a row this suite has an opinion about. MarkdownTables.IsRule is deliberately
            // not used here: it rejects the ':' alignment markers a later reformat of this table
            // could add, and would then hand the separator back as a set row.
            if (line.StartsWith('|') && !line.Trim('|', '-', ':', ' ').Equals(string.Empty, StringComparison.Ordinal))
            {
                rows.Add(MarkdownTables.Cells(line));
            }
        }

        rows.Count.ShouldBeGreaterThan(
            1,
            $"{Record}'s register holds no set. An empty register is a register that cannot be wrong, "
                + "and every assertion below would pass over it.");

        return rows;
    }

    /// <summary>The set digests the register states, lower-cased.</summary>
    /// <returns>One digest per registered set, in the order the table writes them.</returns>
    private static string[] RegisteredDigests() =>
        [.. RegisterRows().Skip(1).Select(cells => MarkdownTables.Quoted(cells[4]).Single().ToLowerInvariant())];

    [Fact]
    public void The_register_states_the_columns_this_suite_reads()
    {
        string[] header = RegisterRows()[0];

        header.ShouldBe(
            ["Set", "Location", "Files", "Bytes", "Set digest"],
            "the register's columns are what every assertion here reads by index. A reordering that "
                + "went unnoticed would check the digest rule against a byte count and pass.");
    }

    [Fact]
    public void Every_registered_location_is_a_place_no_sweep_owns()
    {
        foreach (string[] cells in RegisterRows().Skip(1))
        {
            string set = cells[0];
            set.ShouldMatch(
                "^[a-z0-9][a-z0-9-]*$",
                $"'{set}' is a set name, which is quoted in commands and in records. Keep it "
                    + "lower-case, digits and hyphens.");

            string location = MarkdownTables.Quoted(cells[1]).ShouldHaveSingleItem(
                $"set '{set}' must state exactly one backtick-quoted location, so there is no "
                    + "question which of two paths is registered.");

            location.ShouldMatch(
                "^([A-Za-z]:/|/)",
                $"set '{set}' is registered at a relative path. A register is read from wherever "
                    + "somebody happens to be standing, so the location has to be absolute.");

            // The rule this whole record exists for: RE-1206's battery was staged in %TEMP%, the
            // tree was swept, and a copy's loss read as the set's loss.
            location.ShouldNotMatch(
                "(?i)(%temp%|[$]env:temp|(^|[\\\\/])(temp|tmp)([\\\\/]|$))",
                $"set '{set}' is registered inside a temporary directory. That is the one location "
                    + "this register forbids (docs/ops/private-inputs.md §1 rule 2): a sweep empties "
                    + "it without notice, and a lost copy then cannot be told from a lost set.");

            long.TryParse(cells[2], NumberStyles.None, CultureInfo.InvariantCulture, out long files)
                .ShouldBeTrue($"set '{set}' must state its file count as a plain integer.");
            files.ShouldBeGreaterThan(0, $"set '{set}' registers no file.");

            long.TryParse(cells[3], NumberStyles.None, CultureInfo.InvariantCulture, out long bytes)
                .ShouldBeTrue($"set '{set}' must state its byte total as a plain integer.");
            bytes.ShouldBeGreaterThan(0, $"set '{set}' registers no bytes.");

            MarkdownTables.Quoted(cells[4]).ShouldHaveSingleItem(
                $"set '{set}' must state exactly one set digest.")
                .ShouldMatch(
                    "^[0-9a-f]{64}$",
                    $"set '{set}'s digest is not a lower-case hex SHA-256, which is what the "
                        + "instrument writes and what -ExpectedDigest compares.");
        }
    }

    [Fact]
    public void The_register_carries_one_aggregate_digest_per_set_and_no_per_file_identity()
    {
        string text = Text(Record);

        string[] hashes =
        [
            .. Regex.Matches(text, HexHash)
                .Select(match => match.Value.ToLowerInvariant())
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        hashes.ShouldBe(
            [.. RegisteredDigests().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            "every SHA-256 in the register must be a registered set's own digest. FS-13 §1.6 lets a "
                + "confidential file appear as a count inside an aggregate and never as a per-file "
                + "row, and this file is published — so a manifest's hashes pasted in here would "
                + "publish the identities the manifest exists to keep in the store.");

        // A name is an identity too, and the more tempting of the two to write "just for clarity".
        // The pattern spares a bare extension — `.xlsx` as prose — and catches anything attached to
        // one. The backtick is excluded so a quoted extension is prose rather than a file name.
        string[] workbooks =
        [
            .. Regex.Matches(text, "[^\\s|`]+\\.(xlsx|xlsm)")
                .Select(match => match.Value)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        workbooks.ShouldBeEmpty(
            "the register names a workbook. The files it registers are not redistributable and their "
                + "names are identities: they belong in the manifest, in the store, with the bytes.");
    }

    [Fact]
    public void The_manifest_line_the_register_describes_is_the_line_the_instrument_writes()
    {
        Text(Record).ShouldContain(
            ManifestLineShape,
            Case.Sensitive,
            customMessage: $"{Record} must state the manifest line a set digest is taken over, or the "
                + "digests it registers are numbers nobody can re-derive.");

        Text(Readme).ShouldContain(
            ManifestLineShape,
            Case.Sensitive,
            customMessage: $"{Readme} is the instrument's documentation and must state the same line.");

        // The documents describe a format; this is the one place it is produced. Two spaces between
        // the columns, and the columns in that order: a change to either silently re-bases every
        // digest the register states, and the sets it identifies are not in this repository to
        // re-measure.
        Text(Script).ShouldContain(
            "'{0}  {1}  {2}' -f $entry.sha256, $entry.length, $entry.name",
            Case.Sensitive,
            customMessage: $"{Script} no longer writes the manifest line the documents describe.");
    }

    [Fact]
    public void The_instruments_self_test_constant_is_the_digest_its_readme_derives_by_hand()
    {
        Match constant = Regex.Match(Text(Script), @"^\$SelfTestDigest = '(?<hex>[0-9a-f]{64})'$", RegexOptions.Multiline);

        constant.Success.ShouldBeTrue(
            $"{Script} states its control digest as a constant so the recipe cannot move under it "
                + "unnoticed. This suite reads that constant by name.");

        Text(Readme).ShouldContain(
            constant.Groups["hex"].Value,
            Case.Sensitive,
            customMessage: $"{Readme} works the control digest out by hand from four known files — "
                + "the one derivation of this recipe that needs no PowerShell. If it no longer "
                + "carries the constant the script holds itself to, the by-hand check has stopped "
                + "checking the script.");
    }

    [Fact]
    public void The_instrument_passes_its_own_self_test()
    {
        (int exit, string output) = RunSelfTest();

        output.ShouldContain(
            "SELF-TEST PASSED",
            Case.Sensitive,
            customMessage: $"{Script}'s control did not pass.\n{output}");

        exit.ShouldBe(0, $"{Script} -SelfTest exited {exit}.\n{output}");

        // A control that ran NO check still prints that banner and still exits 0, so the two
        // assertions above hold over an empty self-test. Count what it reported.
        output.Split('\n')
            .Count(line => line.TrimStart().StartsWith("PASS ", StringComparison.Ordinal))
            .ShouldBeGreaterThanOrEqualTo(
                SelfTestChecks,
                $"{Script}'s control reported fewer than the {SelfTestChecks} checks it held when "
                    + "this floor was set. The instrument has no other control — the sets it "
                    + $"identifies are not in this repository — so a shrinking one is the failure.\n{output}");
    }

    /// <summary>
    /// Runs the instrument's own control as a <c>pwsh</c> child. The script opens
    /// <c>#Requires -Version 7</c>, so a box without PowerShell 7 cannot run the instrument at all:
    /// this fails rather than skipping, exactly as <c>ColumnFitToolTests</c> does for the other
    /// PowerShell instrument in this repository.
    /// </summary>
    /// <returns>The child's exit code and everything it wrote.</returns>
    private static (int Exit, string Output) RunSelfTest()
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
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(Path.Combine(TestCorpus.RepoRoot, Script.Replace('/', Path.DirectorySeparatorChar)));
        startInfo.ArgumentList.Add("-SelfTest");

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
            // Both pipes go to a reader BEFORE the wait. Draining them in turn is the redirect
            // deadlock, and a child that hangs hangs the test HOST — TRN003/004/005, a whole-solution
            // re-run carrying no verdict at all.
            Task<string> outDrain = process.StandardOutput.ReadToEndAsync();
            Task<string> errDrain = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(PatienceMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail(
                    $"pwsh did not exit within {PatienceMilliseconds} ms and was killed. The control "
                        + "stages four small files and hashes them, so a ceiling reached here is a "
                        + "diagnosis and not a measurement.");
            }

            string stdout = outDrain.GetAwaiter().GetResult();
            string stderr = errDrain.GetAwaiter().GetResult();

            return (process.ExitCode, stdout + stderr);
        }
    }
}
