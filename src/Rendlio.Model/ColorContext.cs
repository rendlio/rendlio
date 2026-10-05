namespace Rendlio.Model;

/// <summary>
/// Which default a colour element falls back to when it resolves to nothing (FS-01 §6.7 rule 1
/// and rule 5). The two defaults are the only thing about colour resolution that depends on
/// <em>where</em> the element sits, so the dependency is one argument rather than a family of
/// resolver methods.
/// </summary>
public enum ColorContext
{
    /// <summary>
    /// A font colour, a border-side colour, or a fill's <c>fgColor</c> — default opaque black
    /// <c>FF000000</c>.
    /// </summary>
    /// <remarks>
    /// §6.7 rule 1 spells the class as "text/border"; §6.5 puts a pattern fill's omitted
    /// <c>fgColor</c> on the same default, which is why a <c>solid</c> fill carrying only a
    /// <c>bgColor</c> prints black. A <c>dxf</c> colour and a rich-run colour are text colours.
    /// </remarks>
    TextOrBorder,

    /// <summary>A fill's <c>bgColor</c> — default opaque white <c>FFFFFFFF</c> (§6.7 rule 1, §6.5).</summary>
    /// <remarks>
    /// This context also moves palette index 64 (system foreground), which §6.7.1 resolves to
    /// black everywhere else and to white here.
    /// </remarks>
    FillBackground,
}
