using System.Text.RegularExpressions;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The evidence trail behind FS-01 §2.1.1 (SVG pictures) and ADR-020 — RE-1226's oracle run.
/// <para>
/// §2.1.1 is normative FS text whose entire justification is one document,
/// the unpublished oracle-probe record FS-01-svg-pictures, recording what licensed Excel drew for
/// sixteen SVG constructs. Unlike the OPEN-9 and OPEN-2 trails this is modelled on, the probe commits
/// <b>no fixture</b>: its inputs are authored by the driver on every run. So there are no committed
/// bytes to pin — and the pairing that has to hold instead is <b>driver ↔ record</b>. This class is
/// that double entry.
/// </para>
/// <para>Ten kinds of drift would each leave the FS citing evidence about something else:</para>
/// <list type="bullet">
/// <item>a probe cell edited in the driver without the record, so a recorded SHA-256 describes an
/// input that was never measured — the failure mode a committed fixture would have caught and that
/// nothing else here would;</item>
/// <item>a cell removed from the driver, so a row of the record can no longer be re-derived at
/// all;</item>
/// <item>§2.1.1's construct tables losing a grade, or the warning codes they name being dropped
/// from FS-01's own table;</item>
/// <item>ADR-020's licence argument going stale — a <c>Svg*</c> package appearing in the pins, or
/// MS-PL quietly joining the allow-list, either of which turns §B.1 from a decision into a
/// contradiction;</item>
/// <item>the rig's registration record moving underneath §1 of the write-up, which quotes its state
/// as the premise for deviating from FS-13 §2;</item>
/// <item>the record's stated package shape drifting from the cell list it was taken from — how a
/// sixteen-cell run came to be written up as fifteen parts, and repeated in the FS;</item>
/// <item>§2.1's SVG detection row and <see cref="MediaParts.Classify"/> parting company in either
/// direction: normative text for an arm nothing raises, or an arm that lands while the FS still
/// says nothing raises it;</item>
/// <item>§2.1.1's <c>stroke-miterlimit</c> grade inverting — it has to fire on the values that
/// deviate from the fixed limit FS-07 §4 writes, not on the one that matches it;</item>
/// <item>§2.1.1's <c>MsftOfcThm_*</c> grammar and the names it was written from parting company —
/// the rule spelled <c>_v2</c> on the wrong side of <c>_(Fill|Stroke)</c> while every name it was
/// written from spelled it last, with the grammar and the evidence pinned in separate assertions
/// that never met;</item>
/// <item>the two constants §2.1.1's arc rule borrows moving in the modules that own them — FS-05
/// §8's 90° magnitude and FS-08 §6.1 rule 6's coordinate quantum, which is what the `rendered`
/// grade on an approximation rests on.</item>
/// </list>
/// </summary>
public sealed class Fs01SvgProbeEvidenceTests
{
    private const string Driver = "tools/oracle-probe/fs01-svg-pictures.ps1";

    /// <summary>
    /// One probe cell as the driver declares it: the id it writes its <c>.svg</c> under, and the
    /// here-string body that becomes those bytes.
    /// </summary>
    /// <param name="Id">The cell id — also the worksheet name, and so the page attribution.</param>
    /// <param name="Svg">The SVG document text, exactly as the driver writes it.</param>
    private sealed record ProbeCell(string Id, string Svg);

    /// <summary>
    /// The driver's cell list: <c>Id    = '…'</c> followed by the <c>Svg   = @' … '@</c> here-string
    /// that belongs to it.
    /// </summary>
    /// <remarks>
    /// A PowerShell here-string's body is the lines between its two delimiters and carries no
    /// trailing newline, which is why the pattern anchors on <c>\n'@</c> rather than consuming it.
    /// The driver normalises CRLF to LF before writing, and the repository's format gate keeps the
    /// script LF-only, so the bytes this reconstructs are the bytes it wrote.
    /// </remarks>
    private static readonly Regex CellDeclaration = new(
        @"Id    = '(?<id>[^']+)'.*?Svg   = @'\n(?<svg>.*?)\n'@",
        RegexOptions.Singleline);

    /// <summary>
    /// The three cells added mid-run are still there. They are not decoration: cells 15 and 16 are
    /// the ones that turned <c>MsftOfcThm_*</c> from an anomaly on page 1 into §2.1.1's normative
    /// theme-hook rule, and cell 14 is the control that separates "Excel ignores
    /// <c>&lt;style&gt;</c>" from "Excel substitutes for this class name".
    /// </summary>
    /// <remarks>
    /// Cells are numbered by grid <b>position</b> here and in the record — §4's <c>#</c> column,
    /// which is also §5's <c>page</c> column and the convention §4 states where the grid is
    /// introduced. The ids do not line up with it: three cells were added mid-run, so the ids
    /// beginning <c>13-</c>, <c>14-</c> and <c>15-</c> sit at positions 14, 15 and 16, and a
    /// remark that said "cell 13" meaning <c>13-style-plain-selectors</c> sent a reader to
    /// <c>12b-preserve-slice</c> instead.
    /// </remarks>
    [Fact]
    public void The_theme_hook_rule_keeps_its_control_and_its_two_probes_FS01_2_1_1()
    {
        string[] ids = [.. Cells().Select(cell => cell.Id)];

        ids.ShouldContain("13-style-plain-selectors");
        ids.ShouldContain("14-msft-theme-class");
        ids.ShouldContain("15-msft-theme-grammar");

        string control = Cells().Single(cell => cell.Id == "13-style-plain-selectors").Svg;
        control.ShouldNotContain(
            "MsftOfcThm",
            Case.Sensitive,
            "cell 14 is the control: its selectors must be ordinary ones, or it cannot tell a "
            + "theme substitution apart from a <style> block being ignored.");

        string substitution = Cells().Single(cell => cell.Id == "14-msft-theme-class").Svg;
        substitution.ShouldContain(
            "MsftOfcThm_Accent1_Fill",
            Case.Sensitive,
            "cell 15 must declare the same class name cell 1 does, or the two readings do not pair.");
        substitution.ShouldContain(
            "#FF0000",
            Case.Sensitive,
            "cell 15's declared colours have to be ones the theme cannot contain — that is the "
            + "whole argument that the declared value is ignored rather than coincidentally equal.");

        string grammar = Cells().Single(cell => cell.Id == "15-msft-theme-grammar").Svg;
        foreach (string segment in (string[])["_lumMod_60_lumOff_40_", "_lumMod_75_", "_Fill_v2", "Nonesuch"])
        {
            grammar.ShouldContain(
                segment,
                Case.Sensitive,
                $"cell 16 measured '{segment}' and FS-01 §2.1.1's grammar rule cites that reading.");
        }
    }

    /// <summary>
    /// §2.1's SVG detection row and <see cref="MediaParts.Classify"/> say the same thing about an
    /// SVG part: it has an arm of its own, the graph stage leaves it to the picture that embeds it,
    /// and the per-part W4104 is for a part no anchored picture embeds.
    /// </summary>
    /// <remarks>
    /// RE-1226 wrote the row and, deliberately, no engine code; this test was its interlock, failing
    /// the moment the arm landed so the FS text had to move with it. RE-1254 landed the arm, the
    /// reader and the translator call, and the interlock is now a pin from the other side: the FS
    /// may not drift back to describing an arm nothing raises, nor stop saying who reports what.
    /// </remarks>
    [Fact]
    public void An_SVG_part_is_classified_as_one()
    {
        MediaParts.Classify("image/svg+xml", "xl/media/logo.svg").ShouldBe((MediaFormat.Svg, MediaParts.SvgCodec));
    }

    private static ProbeCell[] Cells() =>
    [
        .. CellDeclaration
            .Matches(Doc(Driver))
            .Select(match => new ProbeCell(match.Groups["id"].Value, match.Groups["svg"].Value)),
    ];

    private static string Doc(string relative) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, relative.Replace('/', Path.DirectorySeparatorChar)));
}
