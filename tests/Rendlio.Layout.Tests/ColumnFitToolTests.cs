using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>tools/column-fit/column-fit.ps1</c> — the instrument RE-1206 committed to answer "does the
/// leftmost printed column still fit the page?" — keeps two of this engine's numbers in its own
/// source, and nothing in the solution runs it: it is no member of <c>rendlio.sln</c>, no workflow
/// hands it to <c>pwsh</c>, and no gate calls it. Its own <c>-SelfTest</c> is the control that would
/// catch either number going stale, and a control only a person can start says nothing on the day
/// the number moves. These two facts are what a build can see.
/// </summary>
/// <remarks>
/// <para>
/// <b>What can move under it.</b> The script recovers a column's width from a clipped cell's box as
/// <c>clipRect.w + 2 × 1.5</c>, where the 1.5 is FS-03 §8.1's horizontal text inset — a copy of
/// <see cref="LayoutConstants.HorizontalTextInsetPt"/> that no compiler can see. And its
/// <c>-SelfTest</c> expects <c>LAY/col-width-mdw</c> to read 56.25 pt and 48.00 pt: FS-03 §2.2's
/// worked example and §2.3's derivation for a defaulted column, which that fixture's README works
/// through by hand.
/// </para>
/// <para>
/// <b>Why the golden is the oracle rather than a third copy of the two numbers.</b>
/// <see cref="LayGoldenTests"/> already holds <c>expected.ir.json</c> to the canonical IR of the
/// committed workbook, so reading the widths back out of it measures the script against what the
/// engine draws. Restating 56.25 and 48.00 here instead would only make the script agree with this
/// file, and both could be wrong together — the shape CONTRIBUTING.md's "no silent approximation" rule is
/// about.
/// </para>
/// <para>
/// <b>What each fact reaches.</b> The two constant facts read the source as text; the third runs
/// <c>pwsh</c> over the shipped <c>-LimitPt</c> block itself, so that block's control flow — the
/// per-sheet verdict — is held by a build rather than by a person's command.
/// </para>
/// <para>
/// <b>What none of them reaches.</b> No fact here converts a workbook, so the script's exit codes,
/// the CLI invocation it builds and <c>Measure-Workbook</c>'s reading of the IR are still exercised
/// only by running <c>-SelfTest</c>, which needs a CLI build and is a person's command.
/// </para>
/// </remarks>
public sealed class ColumnFitToolTests
{
    /// <summary>The instrument, read as text — it is PowerShell, not a project.</summary>
    private const string Script = "tools/column-fit/column-fit.ps1";

    /// <summary>The fixture the script's <c>-SelfTest</c> control converts.</summary>
    private const string SelfTestFixture = "LAY/col-width-mdw";

    /// <summary>
    /// The script compares its readings with a tolerance of 0.005 pt, which is the tolerance to
    /// hold it to: a stricter one here would fail on a difference the script itself accepts.
    /// </summary>
    private const double TolerancePt = 0.005;

    /// <summary>
    /// The script adds its own inset back on both sides of a clipped cell to recover the column,
    /// so an <see cref="LayoutConstants.HorizontalTextInsetPt"/> that moved in the engine and not
    /// in the script would report every column width wrong by twice the difference — quietly, and
    /// in the one reading FS-03 §2.1's acceptance is taken from.
    /// </summary>
    [Fact]
    public void The_scripts_inset_is_the_engines_horizontal_text_inset()
    {
        Match inset = Regex.Match(
            RepoPaths.Text(Script),
            @"^\$InsetPt = (?<pt>[0-9]+(?:\.[0-9]+)?)$",
            RegexOptions.Multiline);

        inset.Success.ShouldBeTrue(
            $"{Script} has to state its inset as one assignment on its own line, which is where "
            + "this test reads it back. A spelling this pattern cannot see is a constant nothing "
            + "checks.");

        double.Parse(inset.Groups["pt"].Value, CultureInfo.InvariantCulture).ShouldBe(
            LayoutConstants.HorizontalTextInsetPt,
            customMessage: $"{Script} spells FS-03 §8.1's inset itself, because PowerShell cannot "
                + "reach a C# constant. The two have to agree.");
    }

    /// <summary>
    /// The two widths the <c>-SelfTest</c> control expects are read back out of the fixture's
    /// golden IR the way the script reads them out of a live conversion — the first clip on the
    /// page is the body, the rest are cells, and a column is a cell's box plus twice the inset.
    /// </summary>
    [Fact]
    public void The_self_tests_two_expectations_are_what_the_fixtures_golden_states()
    {
        Match expected = Regex.Match(
            RepoPaths.Text(Script),
            @"^\s*\$expected = @\((?<values>[^)]+)\)$",
            RegexOptions.Multiline);

        expected.Success.ShouldBeTrue(
            $"{Script}'s -SelfTest has to state its expectations as one array literal, which is "
            + "where this test reads them back.");

        double[] stated =
        [
            .. expected.Groups["values"].Value
                .Split(',')
                .Select(value => double.Parse(value.Trim(), CultureInfo.InvariantCulture)),
        ];

        double[] golden = GoldenBandWidthsPt();

        stated.Length.ShouldBe(
            golden.Length,
            $"{SelfTestFixture} states {golden.Length} clipped cell(s) and the control expects "
            + $"{stated.Length}. A count that drifted would leave a cell unmeasured, or would fail "
            + "the control for a fixture that changed honestly.");

        stated.ShouldBe(
            golden,
            TolerancePt,
            customMessage: $"the -SelfTest control's expectations are FS-03 §2.2's worked example "
                + $"and §2.3's derivation, and {SelfTestFixture}'s golden is where this engine "
                + "states them. If the fixture moves, the control has to move with it — otherwise "
                + "the one run that needs no corpus starts failing for a reason that is not a "
                + "defect, or passing on numbers the engine no longer draws.");
    }

    /// <summary>
    /// <c>-LimitPt</c>'s verdict is taken PER SHEET, and that is the one thing about this script a
    /// reader is most likely to get wrong: a sheet no page of which states a band is not a sheet
    /// that passed, it is a sheet the flag did not measure, and it fails the run — while a single
    /// silent PAGE on a sheet that states a band elsewhere does not.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The distinction is why this exists. Both of those inputs read <c>Bands 0</c> on the page,
    /// so a test that only checked "no band ⇒ fail" would pass against a script that failed the
    /// whole run on the first silent page, and a test that only checked "some band ⇒ pass" would
    /// pass against one that let a wholly unmeasured sheet through. Those are the two ways this
    /// block has already been wrong, and the acceptance FS-03 §2.1 is taken with is the second:
    /// the About sheet of RE-1206's workbook states no band on either page, so a run that reported
    /// success over it would be reporting success over an empty input set.
    /// </para>
    /// <para>
    /// <b>Why PowerShell reads it.</b> The block is extracted with PowerShell's own parser and run
    /// against synthetic rows, rather than restated here — restating it would only make this file
    /// agree with itself. Nothing is converted: the rows are four hand-written pairs, so the fact
    /// costs one short child and needs neither a CLI build nor a workbook. <c>BLOCKS</c> guards the
    /// extraction, because a <see langword="null"/> match would make every case below vacuous.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_limit_flags_verdict_is_taken_per_sheet_and_not_per_page()
    {
        Dictionary<string, string> read = RunLimitBlock();

        read["BLOCKS"].ShouldBe(
            "1",
            $"this fact runs {Script}'s own `if ($LimitPt -gt 0)` block, and it found "
            + $"{read["BLOCKS"]} of them. None means the block was renamed or its condition "
            + "respelled and every case below is measuring nothing; more than one means the "
            + "verdict is no longer decided in a single place and this reads an arbitrary one.");

        read["ALL_WITHIN"].ShouldBe(
            "False",
            "two sheets, each stating a band inside the limit, is the case the flag exists to "
            + "pass. A failure here would fail every honest run.");

        read["ONE_WIDER"].ShouldBe(
            "True",
            "a sheet stating a band wider than the limit is the defect -LimitPt names, and the "
            + "one FS-03 §2.1's acceptance would be read through.");

        read["SHEET_SILENT"].ShouldBe(
            "True",
            "a sheet no page of which states a band was not measured, and a run that exits 0 "
            + "over it reports success about a measurement nobody took. One clipped cell on some "
            + "OTHER sheet is not an answer about this one — which is exactly the shape the "
            + "acceptance workbook has, its second sheet stating no band on either page.");

        read["PAGE_SILENT"].ShouldBe(
            "False",
            "a single silent page on a sheet that states a band elsewhere is NOT the same defect: "
            + "that sheet was measured. Failing here would make the flag unusable on any "
            + "multi-page sheet whose clipped cell falls on one page only.");
    }

    /// <summary>
    /// Runs the shipped <c>-LimitPt</c> block against four synthetic row sets in one
    /// <c>pwsh -NoProfile -NonInteractive -File</c> child, and returns what it reported.
    /// </summary>
    /// <returns><c>BLOCKS</c>, plus one <c>$failed</c> verdict per named case.</returns>
    private static Dictionary<string, string> RunLimitBlock()
    {
        // Single-quoted in PowerShell, so a Windows path's backslashes are literal; a quote in the
        // checkout path would end the string, so it is doubled the way PowerShell escapes its own.
        string scriptPath = RepoPaths.File(Script).Replace("'", "''", StringComparison.Ordinal);

        // `. $block 6>$null` — Write-Host writes to the information stream in PowerShell 7, and the
        // block narrates. Dot-sourcing at script scope (never inside a function) is what makes the
        // $failed it assigns the $failed read back on the next line.
        // A raw string literal, NOT an interpolated one: braces are literal in it, and this harness
        // is mostly PowerShell braces. The one substitution is a placeholder no PowerShell token
        // could be mistaken for.
        string harness = """
            $ErrorActionPreference = 'Stop'

            $tokens = $null
            $errors = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseFile(
                '__SCRIPT_PATH__', [ref] $tokens, [ref] $errors)
            if ($errors.Count -gt 0) { throw "column-fit.ps1 does not parse: $($errors[0].Message)" }

            $blocks = @($ast.FindAll({
                        param($node)
                        $node -is [System.Management.Automation.Language.IfStatementAst] -and
                        $node.Clauses[0].Item1.Extent.Text -match '\$LimitPt\s+-gt\s+0'
                    }, $true))

            Write-Output "BLOCKS=$($blocks.Count)"
            if ($blocks.Count -ne 1) { exit 0 }

            $text = $blocks[0].Clauses[0].Item2.Extent.Text
            $block = [scriptblock]::Create($text.Substring(1, $text.Length - 2))

            # Band1WidthPt and Sheet are the only two members the block reads.
            $a48 = [pscustomobject] @{ Sheet = 'A'; Band1WidthPt = 48.0 }
            $b56 = [pscustomobject] @{ Sheet = 'B'; Band1WidthPt = 56.25 }
            $bNone = [pscustomobject] @{ Sheet = 'B'; Band1WidthPt = $null }
            $aNone = [pscustomobject] @{ Sheet = 'A'; Band1WidthPt = $null }

            $rows = @($a48, $b56); $LimitPt = 100.0; $failed = $false
            . $block 6>$null
            Write-Output "ALL_WITHIN=$failed"

            $rows = @($a48, $b56); $LimitPt = 50.0; $failed = $false
            . $block 6>$null
            Write-Output "ONE_WIDER=$failed"

            $rows = @($a48, $bNone); $LimitPt = 100.0; $failed = $false
            . $block 6>$null
            Write-Output "SHEET_SILENT=$failed"

            $rows = @($a48, $aNone); $LimitPt = 100.0; $failed = $false
            . $block 6>$null
            Write-Output "PAGE_SILENT=$failed"
            """.Replace("__SCRIPT_PATH__", scriptPath, StringComparison.Ordinal);

        string stdout = RunPwsh(harness);

        Dictionary<string, string> read = new(StringComparer.Ordinal);
        foreach (string line in stdout.Split('\n'))
        {
            string[] halves = line.Trim().Split('=', 2);
            if (halves.Length == 2 && halves[0].Length > 0)
            {
                read[halves[0]] = halves[1];
            }
        }

        foreach (string key in (string[])
            ["BLOCKS", "ALL_WITHIN", "ONE_WIDER", "SHEET_SILENT", "PAGE_SILENT"])
        {
            read.ContainsKey(key).ShouldBeTrue(
                $"the child did not report {key}. It wrote:\n{stdout}");
        }

        return read;
    }

    /// <summary>
    /// Runs <paramref name="source"/> as a <c>pwsh</c> child and returns its stdout. The script
    /// this measures opens <c>#Requires -Version 7</c>, so a box without PowerShell 7 cannot run
    /// the instrument either: this fails rather than skipping.
    /// </summary>
    /// <param name="source">The harness to run.</param>
    /// <returns>Everything the child wrote to stdout.</returns>
    private static string RunPwsh(string source)
    {
        string harness = Path.Combine(
            Path.GetTempPath(),
            $"rendlio-column-fit-limit-{Guid.NewGuid():N}.ps1");

        File.WriteAllText(harness, source);

        try
        {
            var startInfo = new ProcessStartInfo("pwsh")
            {
                WorkingDirectory = RepoPaths.Root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-NonInteractive");
            startInfo.ArgumentList.Add("-File");
            startInfo.ArgumentList.Add(harness);

            Process process;
            try
            {
                process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Could not start 'pwsh'.");
            }
            catch (Win32Exception exception)
            {
                throw new InvalidOperationException(
                    $"pwsh is not on PATH, so {Script}'s own -LimitPt block cannot be read here — "
                        + "and neither can the script be run at all: it opens `#Requires -Version "
                        + "7`. Install PowerShell 7 rather than deleting this test.",
                    exception);
            }

            using (process)
            {
                // Both pipes are handed to a reader BEFORE the wait: draining them in turn is the
                // redirect-deadlock shape, and a child that hangs hangs the TEST HOST — which is
                // TRN003/004/005, a whole-solution re-run carrying no verdict at all.
                Task<string> outDrain = process.StandardOutput.ReadToEndAsync();
                Task<string> errDrain = process.StandardError.ReadToEndAsync();

                if (!process.WaitForExit(PatienceMilliseconds))
                {
                    process.Kill(entireProcessTree: true);
                    Assert.Fail(
                        $"pwsh did not exit within {PatienceMilliseconds} ms and was killed. It "
                        + "parses one file and runs four comparisons, so the ceiling is a "
                        + "diagnosis and not a measurement of anything.");
                }

                string stdout = outDrain.GetAwaiter().GetResult();
                string stderr = errDrain.GetAwaiter().GetResult();

                process.ExitCode.ShouldBe(
                    0,
                    $"the harness that reads {Script}'s -LimitPt block failed.\n"
                    + $"stdout:\n{stdout}\nstderr:\n{stderr}");

                return stdout;
            }
        }
        finally
        {
            File.Delete(harness);
        }
    }

    /// <summary>
    /// How long the child gets. It parses one file and runs four comparisons — well under a second
    /// on both platforms this suite runs on — so this is a diagnosis, not a measurement.
    /// </summary>
    private const int PatienceMilliseconds = 600_000;

    /// <summary>
    /// The fixture's clipped cell widths, in the script's own units: every <c>clipRect</c> on the
    /// page after the body's, plus twice FS-03 §8.1's inset.
    /// </summary>
    /// <returns>One width per clipped cell, left to right as the golden states them.</returns>
    private static double[] GoldenBandWidthsPt()
    {
        using var document = JsonDocument.Parse(
            File.ReadAllText(RepoPaths.FixtureFile(SelfTestFixture, "expected.ir.json")));

        JsonElement[] clips =
        [
            .. document.RootElement
                .GetProperty("pages")[0]
                .GetProperty("ops")
                .EnumerateArray()
                .Where(op => op.GetProperty("op").GetString() == "clipRect"),
        ];

        clips.Length.ShouldBeGreaterThan(
            1,
            $"{SelfTestFixture} is the control because both of its cells overflow their columns "
            + "and so carry a clip. A golden with only the body's clip would make the control "
            + "measure nothing.");

        JsonElement body = clips[0].GetProperty("rect");
        double bodyLeft = body.GetProperty("x").GetDouble();
        double bodyRight = bodyLeft + body.GetProperty("w").GetDouble();

        foreach (JsonElement clip in clips.Skip(1))
        {
            JsonElement cell = clip.GetProperty("rect");
            double left = cell.GetProperty("x").GetDouble();

            (left >= bodyLeft && left + cell.GetProperty("w").GetDouble() <= bodyRight).ShouldBeTrue(
                "the script reads the first clip on a page as the printable body and every later "
                + "one as a cell inside it. A cell that is not inside the first clip means that "
                + "model no longer describes what FS-03 §12 emits, and band 1 would then be some "
                + "other rectangle.");
        }

        return
        [
            .. clips.Skip(1).Select(clip =>
                clip.GetProperty("rect").GetProperty("w").GetDouble()
                + (2 * LayoutConstants.HorizontalTextInsetPt)),
        ];
    }
}
