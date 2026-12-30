using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Fuzz;

/// <summary>
/// FS-12 §14.1's <c>fuzz-svg</c> row: FS-01 §2.1.1's first-party SVG-subset → IR translator
/// (ADR-020), over one <c>xl/media/*.svg</c> part's bytes.
/// </summary>
/// <remarks>
/// <para><b>Why this is a target at all</b>, when §14.3 makes image codecs an explicit non-target:
/// it is first-party code reading attacker-controlled markup, which is the category every other row
/// here is in, and it is the only one whose input is a <em>vector</em> document — a path grammar
/// with unbounded coordinate counts, a CSS cascade, and <c>use</c>/<c>symbol</c> references that can
/// be made to point at each other. ADR-020 §B.1 declined a third-party SVG library, so there is no
/// upstream fuzzing programme standing behind this parser.</para>
/// <para><b>The declared refusal set is the guard's alone.</b> The translator catches an
/// <see cref="System.Xml.XmlException"/> itself and answers with FS-01 §2.1.1's
/// not-carried path, so an <see cref="System.Xml.XmlException"/> escaping here means malformed
/// markup reached a caller the subsection promises will never see one — a finding, not a refusal.
/// What stays declared is <see cref="ContainerGuardException"/>: a <c>DOCTYPE</c> is W8009, a depth
/// breach W8010, and the 32 767-unit string cap W8102, and §2.1.1 states that last one "applies as
/// written" to a <c>path/@d</c> past it.</para>
/// <para><b>The theme is supplied rather than null</b>, unlike <c>ChartPartParse</c>'s. The
/// arm worth reaching here is the opposite one: §2.1.1's <c>MsftOfcThm_*</c> rule only resolves a
/// colour when there <em>is</em> a theme, so a null one would leave the whole slot table, the
/// luminance arithmetic and the two fall-throughs as dead code under the fuzzer.</para>
/// </remarks>
internal static class SvgTranslate
{
    /// <summary>The part name the guard quotes in its warnings, and FS-01 §2.1.1's conventional one.</summary>
    internal const string PartName = "xl/media/image1.svg";

    /// <summary>The anchor rectangle the picture is placed in — one 96 pt square (FS-03 §14).</summary>
    private static readonly IrRect Frame = new(0, 0, 96, 96);

    /// <summary>Translates one candidate SVG part.</summary>
    /// <param name="part">The part bytes, seekable and rewound.</param>
    /// <param name="limits">The FS-12 §5 registry resolved for this process.</param>
    internal static void Exercise(Stream part, ResourceLimits limits)
    {
        byte[] bytes = Read(part);

        // Fresh per iteration -- see the note in ContainerWalk.Exercise.
        using var governor = new ResourceGovernor(limits, CancellationToken.None);

        SvgTranslation translation = SvgTranslator.Translate(
            bytes,
            Frame,
            SvgLimits.Defaults,
            Theme(),
            governor,
            PartName);

        // What the translator gives out goes onto a page, and a conversion does not ask again: a number
        // no page can hold, or a path whose segments and arguments disagree, would end it as an internal
        // error. So it has to be a page here already.
        IrValidationResult page = IrValidator.Validate(new DocumentIr(
            IrJson.IrVersion,
            new IrMeta("0.0.0", new string('0', 64), Deterministic: true, Title: null),
            Fonts: [],
            Images: [],
            Pages: [new IrPage(612.0, 792.0, translation.Ops)]));
        if (!page.IsValid)
        {
            throw new InvalidOperationException($"The translated picture is no page: {page.Errors[0]}");
        }

        _ = translation.Findings.Count;
    }

    /// <summary>
    /// A theme with all twelve slots set, so every <c>MsftOfcThm_*</c> arm is reachable. The values
    /// are arbitrary and constant: what matters is that no slot is null.
    /// </summary>
    private static ResolvedTheme Theme()
    {
        var slots = new Rgba?[ResolvedTheme.SlotCount];
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i] = Rgba.FromRgb((uint)(0x112233 + (i * 0x010101)));
        }

        return new ResolvedTheme(slots, majorLatinTypeface: null, minorLatinTypeface: null);
    }

    private static byte[] Read(Stream part)
    {
        using var buffer = new MemoryStream();
        part.CopyTo(buffer);
        return buffer.ToArray();
    }
}
