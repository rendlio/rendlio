using System.Xml;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-01 §2.1.1's SVG-subset → IR translator: one <c>asvg:svgBlip</c> part's bytes in, a list of
/// FS-08 §3.1 ops and a graded list of deviations out. First-party by <b>ADR-020</b>.
/// </summary>
/// <remarks>
/// <para><b>A pure function, and that is load-bearing three times over.</b> It reads no clock, no
/// environment and no network (RENDLIO001/002); it never writes to a <c>ReportBuilder</c>, so the
/// caller owns every report entry and the same part translated twice is the same list; and it has
/// no state between calls, which is what makes it fuzzable (FS-12 §14.1, target <c>SvgTranslate</c>)
/// and its golden IR reproducible (FS-00 §3 R4).</para>
/// <para><b>What the caller still owns</b>, and why none of it is here: the anchor rectangle is
/// FS-03 §14's and arrives as <c>frame</c>; the PNG fallback blip is the package's and is drawn by
/// the caller when the outcome is <see cref="SvgOutcome.Unsupported"/>; W4104, W4105 and the single
/// <c>F-IMG-svg</c> occurrence are the caller's to emit, at the worst grade any construct took.
/// §2.1.1's report location is the picture's <c>(sheet, ref, objectId)</c>, which nothing in an SVG
/// part knows.</para>
/// <para><b>Hostile input never throws.</b> Every content failure — malformed markup, a path
/// command that is not one, a <c>use</c> cycle, a limit — is <see cref="SvgOutcome.Unsupported"/>
/// with one finding. The exceptions that do escape are <c>GuardedXml</c>'s own refusals, which are
/// run-level rather than picture-level and are documented on <see cref="Translate"/>.</para>
/// </remarks>
internal static class SvgTranslator
{
    /// <summary>
    /// How many distinct deviations one picture may report. §2.1.1 already collapses W4105 to one
    /// per distinct construct, which bounds the list for every real icon; this bounds it for a part
    /// written to defeat that — a thousand distinct <c>MsftOfcThm_*</c> class names, whose construct
    /// name is the class itself. Past the cap the picture is already comprehensively reported and a
    /// longer list tells a reader nothing more.
    /// </summary>
    internal const int MaximumFindings = 64;

    /// <summary>Translates one SVG part into IR ops placed inside <paramref name="frame"/>.</summary>
    /// <param name="svgUtf8">The SVG part's bytes, as the package stores them.</param>
    /// <param name="frame">
    /// The anchor rectangle, pt, in the caller's coordinate space (FS-03 §14). The emitted ops are
    /// already in that space: the viewport transform is composed into every coordinate.
    /// </param>
    /// <param name="limits">The translator's caps — <see cref="SvgLimits.Defaults"/> unless a host has moved them.</param>
    /// <param name="theme">
    /// The workbook's resolved theme, or <see langword="null"/> when the package has none. Required
    /// by §2.1.1's <c>MsftOfcThm_*</c> rule and by nothing else; ADR-020 §C names it in the
    /// translator's own signature ("a pure function from part bytes <em>and a resolved theme</em>").
    /// </param>
    /// <param name="governor">
    /// The run's FS-12 §5 governor, which <c>GuardedXml</c> takes the depth and string caps from.
    /// </param>
    /// <param name="partName">The OPC part name, which the guard's own warnings quote.</param>
    /// <returns>The ops, the deviations, and what happened to the picture as a whole.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="governor"/> or <paramref name="partName"/> is null.</exception>
    /// <exception cref="ContainerGuardException">
    /// <c>GuardedXml</c> refused the part for the run: a <c>DOCTYPE</c> (W8009, exit 3), the deadline or
    /// the memory cap. Its two size limits are not among them: a value past the string cap and an
    /// element past the depth cap say how large one picture is, so they are findings like the
    /// translator's own four.
    /// </exception>
    internal static SvgTranslation Translate(
        ReadOnlySpan<byte> svgUtf8,
        IrRect frame,
        SvgLimits limits,
        ResolvedTheme? theme,
        ResourceGovernor governor,
        string partName)
    {
        ArgumentNullException.ThrowIfNull(governor);
        ArgumentNullException.ThrowIfNull(partName);

        SvgDocument? document;

        // ToArray() rather than a span-backed stream: GuardedXml.CreateReader takes ownership of a
        // Stream and closes it (XmlReaderSettings.CloseInput, FS-12 §4), and a ref struct cannot be
        // captured by one. The copy is bounded by the part, which the container walk has already
        // sized.
        using (var stream = new MemoryStream(svgUtf8.ToArray(), writable: false))
        using (XmlReader reader = GuardedXml.CreateReader(stream, governor, partName))
        {
            try
            {
                if (!SvgDocumentReader.TryRead(reader, limits, out document, out string refusal))
                {
                    return NotCarried(refusal, RootPath);
                }
            }
            catch (XmlException)
            {
                // Markup that is not well-formed is CONTENT, and content is never an exception out
                // of this front.
                return NotCarried(SvgConstructs.MalformedXml, RootPath);
            }
            catch (ResourceLimitException limit) when (limit.Kind is LimitKind.StringLength or LimitKind.XmlDepth)
            {
                // Content too, and content Excel writes: a detailed outline is one path/@d of 40 000
                // characters and a logo with a bitmap inside it one href of 140 000. The guard has
                // stopped reading, which is all it is for, and the picture has a PNG beside it. Every
                // other refusal is about the run and carries its exit code out of here.
                return NotCarried(
                    limit.Kind == LimitKind.StringLength ? SvgConstructs.StringLimit : SvgConstructs.DepthLimit,
                    RootPath);
            }
        }

        return new SvgWalker(document!, limits, theme).Run(frame);
    }

    /// <summary>The <c>ElementPath</c> of a finding about the part rather than about an element.</summary>
    internal const string RootPath = "/";

    /// <summary>The whole-picture fallback: no ops, one finding, nothing else examined.</summary>
    /// <param name="construct">The first not-carried construct.</param>
    /// <param name="elementPath">Where it was met.</param>
    /// <returns>The translation.</returns>
    internal static SvgTranslation NotCarried(string construct, string elementPath) =>
        new(
            [],
            [new SvgFinding(construct, elementPath, FeatureStatus.Unsupported)],
            SvgOutcome.Unsupported);
}
