// EVERY SVG IN THESE Svg*Tests FILES IS WRITTEN HERE, FOR THIS SUITE.
//
// None is a copy of, or an extract from, a Microsoft Office template's icon or any other
// third-party file. The constructs they exercise are the ones RE-1226's census found in that
// population -- a <style> block with MsftOfcThm_* class selectors, nested g transforms, ellipses
// and rounded rects, a dash array, fill-opacity, evenodd -- but the markup is ours, so nothing in
// this repository carries somebody else's artwork or its licence. ADR-020 makes the same
// commitment for the production code: it is written from the W3C SVG 1.1 Second Edition and SVG 2
// recommendations and from CSS Selectors Level 3, and no non-permissive project's source was read.
using System.Text;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout.Tests;

/// <summary>Runs <c>SvgTranslator</c> over hand-authored markup, for the FS-01 §2.1.1 suites.</summary>
internal static class SvgHarness
{
    /// <summary>The part name the guard quotes, and the conventional one for an SVG blip.</summary>
    internal const string PartName = "xl/media/image1.svg";

    /// <summary>A 100 pt square anchor rectangle at the origin — the default frame for these tests.</summary>
    internal static IrRect UnitFrame { get; } = new(0, 0, 100, 100);

    /// <summary>Wraps <paramref name="body"/> in a root <c>svg</c> with the given viewBox.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <param name="viewBox">The root's <c>viewBox</c>.</param>
    /// <param name="rootAttributes">Extra attributes on the root, already spelled as markup.</param>
    /// <returns>The document source.</returns>
    internal static string Document(string body, string viewBox = "0 0 100 100", string rootAttributes = "") =>
        $"""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="{viewBox}"{rootAttributes}>{body}</svg>""";

    /// <summary>Translates one hand-authored part.</summary>
    /// <param name="svg">The document source.</param>
    /// <param name="frame">The anchor rectangle; <see cref="UnitFrame"/> by default.</param>
    /// <param name="limits">The caps; <c>SvgLimits.Defaults</c> by default.</param>
    /// <param name="theme">The workbook theme, or null.</param>
    /// <returns>The translation.</returns>
    internal static SvgTranslation Translate(
        string svg,
        IrRect? frame = null,
        SvgLimits? limits = null,
        ResolvedTheme? theme = null)
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);

        return SvgTranslator.Translate(
            Encoding.UTF8.GetBytes(svg),
            frame ?? UnitFrame,
            limits ?? SvgLimits.Defaults,
            theme,
            governor,
            PartName);
    }

    /// <summary>Translates a body wrapped in the default root.</summary>
    /// <param name="body">The markup inside the root.</param>
    /// <param name="viewBox">The root's <c>viewBox</c>.</param>
    /// <param name="theme">The workbook theme, or null.</param>
    /// <returns>The translation.</returns>
    internal static SvgTranslation Body(string body, string viewBox = "0 0 100 100", ResolvedTheme? theme = null) =>
        Translate(Document(body, viewBox), theme: theme);

    /// <summary>The path of the one <c>fillPath</c> the translation emitted.</summary>
    /// <param name="translation">The translation.</param>
    /// <returns>The segments.</returns>
    internal static IReadOnlyList<IrPathSeg> OneFill(SvgTranslation translation) =>
        translation.Ops.OfType<IrFillPathOp>().Single().Path;

    /// <summary>A theme whose twelve slots are all set, so a hook resolves to a recognisable colour.</summary>
    /// <param name="accent1">What <c>accent1</c> resolves to.</param>
    /// <returns>The theme.</returns>
    internal static ResolvedTheme Theme(uint accent1 = 0x1309A8u)
    {
        Rgba?[] slots =
        [
            Rgba.FromRgb(0x000000u),      // dk1  -- Text1
            Rgba.FromRgb(0xFFFFFFu),      // lt1  -- Background1
            Rgba.FromRgb(0x44546Au),      // dk2  -- Text2
            Rgba.FromRgb(0xE7E6E6u),      // lt2  -- Background2
            Rgba.FromRgb(accent1),        // accent1
            Rgba.FromRgb(0xED7D31u),
            Rgba.FromRgb(0xA5A5A5u),
            Rgba.FromRgb(0xFFC000u),
            Rgba.FromRgb(0x5B9BD5u),
            Rgba.FromRgb(0x70AD47u),
            Rgba.FromRgb(0x0563C1u),      // hlink
            Rgba.FromRgb(0x954F72u),      // folHlink
        ];

        return new ResolvedTheme(slots, majorLatinTypeface: null, minorLatinTypeface: null);
    }

    /// <summary>The one deviation the translation reported, asserted to be the only one.</summary>
    /// <param name="translation">The translation.</param>
    /// <returns>The finding.</returns>
    internal static SvgFinding OnlyFinding(SvgTranslation translation) => translation.Findings.Single();
}
