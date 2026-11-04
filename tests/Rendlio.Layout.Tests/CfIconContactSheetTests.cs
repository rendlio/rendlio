using System.Globalization;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Renders every glyph in <c>spec/icons/cf-icons.json</c> to one inspectable page.
/// <para>
/// The suite can check that a glyph parses, validates and stays in its box; it cannot check that the
/// glyph called <c>flag-red</c> looks like a red flag. That judgement is made by looking, and this
/// is what there is to look at — the artwork is drawn from the ops
/// <see cref="CfIcon.ToFillPathOps"/> produces, so the sheet shows what the engine would paint
/// rather than what the JSON says.
/// </para>
/// <para>
/// The top band is the one that matters: 12 pt at 96 dpi is 16 CSS px, which is FS-04 §5.10's icon
/// size, so a shape that is unreadable there is unreadable in a converted workbook. The larger band
/// below it is for reading the construction when something in the small one looks wrong.
/// </para>
/// </summary>
public sealed class CfIconContactSheetTests
{
    /// <summary>
    /// FS-04 §5.10's icon side, at its cap: the box is 12 pt wide outright and
    /// <c>min(12 pt, cellHeight − 0.72 pt)</c> tall, so 12 pt square is what a row of ordinary
    /// height draws. <see cref="CfIconBox.SidePt"/> is the engine's copy; this one is the sheet's,
    /// which is a page of HTML and not a converted workbook.
    /// </summary>
    private const double IconSidePt = 12.0;

    /// <summary>FS-00 §6's pixel conversion, inverted: 1 pt = 1/0.75 px at 96 dpi.</summary>
    private const double PxPerPt = 1.0 / 0.75;

    [Fact]
    public void Every_glyph_renders_to_the_contact_sheet()
    {
        CfIconAsset asset = CfIcons.Asset;
        var html = new StringBuilder();

        html.Append(
            """
            <!doctype html>
            <meta charset="utf-8">
            <title>Rendlio Sheets — FS-04 5.10 CF icon glyphs</title>
            <style>
              body { font: 12px/1.4 "Segoe UI", system-ui, sans-serif; margin: 24px; color: #222; }
              h1 { font-size: 16px; } h2 { font-size: 13px; margin-top: 28px; }
              p { color: #555; max-width: 70em; }
              .grid { display: flex; flex-wrap: wrap; gap: 10px 6px; }
              .cell { width: 96px; text-align: center; }
              .cell .id { font-size: 9px; color: #666; word-break: break-all; margin-top: 3px; }
              .swatch { display: inline-block; padding: 4px; border: 1px solid #e2e2e2; }
              .onwhite { background: #ffffff; }
              .ongray  { background: #d9d9d9; }
              table { border-collapse: collapse; }
              td { padding: 4px 10px; border-bottom: 1px solid #eee; vertical-align: middle; }
              td.name { font-family: Consolas, monospace; font-size: 11px; }
              td.low, td.high { font-size: 9px; color: #888; }
            </style>
            <h1>FS-04 &sect;5.10 &mdash; CF icon glyphs</h1>
            <p>Original artwork, authored in-repo. Drawn from the IR fillPath ops the loader produces,
            not from the JSON text. Row 1 is FS-04 &sect;5.10's icon size (12&nbsp;pt = 16&nbsp;px at
            96&nbsp;dpi) on white and on a mid-gray cell fill; row 2 is the same glyph at 64&nbsp;px.</p>

            """);

        html.Append("<h2>All ").Append(asset.Icons.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" glyphs</h2>\n<div class=\"grid\">\n");

        foreach (CfIcon icon in asset.Icons)
        {
            html.Append("<div class=\"cell\">")
                .Append("<span class=\"swatch onwhite\">").Append(Svg(icon, 16)).Append("</span> ")
                .Append("<span class=\"swatch ongray\">").Append(Svg(icon, 16)).Append("</span>")
                .Append("<div>").Append(Svg(icon, 64)).Append("</div>")
                .Append("<div class=\"id\">").Append(icon.Id).Append("</div>")
                .Append("</div>\n");
        }

        html.Append("</div>\n<h2>The twenty built-in sets, lowest &rarr; highest</h2>\n<table>\n");

        foreach (CfIconSet set in asset.Sets)
        {
            html.Append("<tr><td class=\"name\">").Append(set.Name).Append("</td><td class=\"low\">low</td>");
            foreach (CfIcon icon in set.Icons)
            {
                html.Append("<td>").Append(Svg(icon, 16)).Append(' ').Append(Svg(icon, 40)).Append("</td>");
            }

            html.Append("<td class=\"high\">high</td></tr>\n");
        }

        html.Append("</table>\n");

        string directory = Path.Combine(RepoPaths.Artifacts, "cf-icons");
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "contact-sheet.html");
        File.WriteAllText(file, html.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        // The assertions the sheet can carry on its own; the rest is the eye's.
        new FileInfo(file).Length.ShouldBeGreaterThan(0L);
        asset.Icons.ShouldAllBe(icon => icon.Layers.Count >= 1);
        asset.Icons.Length.ShouldBe(51);
    }

    /// <summary>
    /// One glyph as an inline SVG of the given pixel side. The IR path language is an SVG subset, so
    /// the segments go straight into a <c>d</c> attribute with no translation beyond spelling.
    /// </summary>
    private static string Svg(CfIcon icon, int sidePx)
    {
        var svg = new StringBuilder();
        svg.Append(CultureInfo.InvariantCulture, $"<svg width=\"{sidePx}\" height=\"{sidePx}\" ")
            .Append(CultureInfo.InvariantCulture, $"viewBox=\"0 0 {IconSidePt} {IconSidePt}\">");

        foreach (IrFillPathOp op in icon.ToFillPathOps(new IrRect(0.0, 0.0, IconSidePt, IconSidePt)))
        {
            svg.Append("<path fill=\"")
                .Append(CultureInfo.InvariantCulture, $"#{op.Rgba >> 8:x6}")
                .Append("\" fill-opacity=\"")
                .Append(CultureInfo.InvariantCulture, $"{(op.Rgba & 0xFFu) / 255.0:0.###}")
                .Append("\" fill-rule=\"")
                .Append(op.FillRule == IrFillRule.Nonzero ? "nonzero" : "evenodd")
                .Append("\" d=\"");

            foreach (IrPathSeg segment in op.Path)
            {
                svg.Append(segment.Cmd);
                foreach (double arg in segment.Args)
                {
                    svg.Append(CultureInfo.InvariantCulture, $" {arg:0.####}");
                }

                svg.Append(' ');
            }

            svg.Append("\"/>");
        }

        return svg.Append("</svg>").ToString();
    }

    [Fact]
    public void The_sheet_is_drawn_at_the_size_FS_04_5_10_and_FS_00_6_between_them_fix()
    {
        // 12 pt is §5.10's cap on the icon side and 1 pt = 1/0.75 px is FS-00 §6's pixel rule, so
        // the band the artwork is judged in is 16 px. Stated as an assertion because the whole
        // acceptance argument for this asset rests on having looked at it at the right size.
        (IconSidePt * PxPerPt).ShouldBe(16.0);
    }
}
