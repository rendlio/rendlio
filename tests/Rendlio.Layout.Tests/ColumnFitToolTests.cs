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
/// <b>What this does not do.</b> It runs neither the script nor <c>pwsh</c>: it reads the source as
/// text. So it holds the two constants and the model they are used in, and says nothing about the
/// script's control flow, its exit codes, or the CLI invocation it builds — those are exercised by
/// running <c>-SelfTest</c>, which needs a CLI build and is a person's command.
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
