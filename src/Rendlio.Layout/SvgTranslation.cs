using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>What the translator did with one SVG picture.</summary>
/// <remarks>
/// <para><b>This is the translator's vocabulary, not the report's.</b> The caller turns it into
/// FS-09's status, and for one of the three values the mapping is not the identity:
/// <see cref="Unsupported"/> means "this picture is not carried as vector", which FS-01 §2.1.1
/// answers by drawing <b>the package's own PNG fallback blip</b> — status <c>approximated</c>,
/// W4105 — and only when there is no usable blip does it become status <c>unsupported</c>, W4104,
/// exit 2. The translator cannot tell those two apart, because it never sees the blip.</para>
/// </remarks>
internal enum SvgOutcome
{
    /// <summary>Every construct was carried exactly. <see cref="SvgTranslation.Findings"/> is empty.</summary>
    Rendered,

    /// <summary>
    /// Drawn as vector, with at least one documented deviation — FS-01 §2.1.1's middle table.
    /// </summary>
    Approximated,

    /// <summary>
    /// Not carried as vector. <see cref="SvgTranslation.Ops"/> is <b>empty</b> and
    /// <see cref="SvgTranslation.Findings"/> holds <b>exactly one</b> entry, naming the first
    /// not-carried construct: "the whole picture is replaced, so no further construct is examined
    /// and none of the in-place rows above can fire beside it".
    /// </summary>
    Unsupported,
}

/// <summary>
/// One construct the translator did not carry as written — the raw material of FS-01 §2.1.1's
/// <b>W4105</b>.
/// </summary>
/// <remarks>
/// <b>One per picture and distinct construct</b>, which is §2.1.1's own rule: "an icon whose four
/// hundred joins all deviate is one entry, not four hundred". The translator de-duplicates on
/// <paramref name="Construct"/> and keeps the first occurrence, so
/// <paramref name="ElementPath"/> names where the construct was first met rather than everywhere
/// it appears.
/// </remarks>
/// <param name="Construct">
/// The construct's name — an element or property's own name where the markup spells it, otherwise
/// one of <see cref="SvgConstructs"/>'. Stable across releases.
/// </param>
/// <param name="ElementPath">
/// Where it was first met: <c>/svg/g[1]/path[3]</c>. For the caller's diagnostics; FS-09 §2's
/// report location is the picture's, not the element's.
/// </param>
/// <param name="Grade">
/// <see cref="FeatureStatus.Approximated"/> for §2.1.1's middle table and
/// <see cref="FeatureStatus.Unsupported"/> for its not-carried one. The second is the translator's
/// grade for the construct in isolation and not the picture's final status — see
/// <see cref="SvgOutcome"/>.
/// </param>
internal sealed record SvgFinding(string Construct, string ElementPath, FeatureStatus Grade);

/// <summary>One SVG picture, translated.</summary>
/// <param name="Ops">
/// The IR ops, in the caller's coordinate space with the viewport already placed inside the frame,
/// wrapped <c>save</c> / <c>clipRect</c> / … / <c>restore</c>. Empty when
/// <paramref name="Outcome"/> is <see cref="SvgOutcome.Unsupported"/>.
/// </param>
/// <param name="Findings">The deviations, de-duplicated by construct, in first-met order.</param>
/// <param name="Outcome">What happened to the picture as a whole.</param>
internal sealed record SvgTranslation(
    IReadOnlyList<IrOp> Ops,
    IReadOnlyList<SvgFinding> Findings,
    SvgOutcome Outcome);
