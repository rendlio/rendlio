namespace Rendlio.NumberFormats;

/// <summary>
/// FS-02 §15's LCID → <see cref="CultureSpec"/> lookup: the snapshot a <c>[$…-LCID]</c> modifier
/// selects a section culture from.
/// </summary>
/// <remarks>
/// <para><b>One row today, by design.</b> §15 rule 4 lists the 26 LCIDs M1 covers, and the
/// build-time generator that snapshots them from .NET 10 into an embedded resource is the §15
/// culture child's. This module ships <c>0409 en-US</c> — the engine default, and the one row that
/// needs no generator — so every other LCID takes §15 <b>rule 3</b>: the engine culture, with
/// <see cref="NumberFormatWarnings.UnknownLocaleId"/> and no feature status. That is a documented
/// fallback and a reported one, not a silent substitution; when the snapshot lands, rows move out
/// of rule 3 and the same code path resolves them.</para>
/// <para>§15 rules 1 (high-bit stripping, W2103) and 2 (<c>F800</c>/<c>F400</c> system formats,
/// W2110) are the same child's: both are currently reached as rule-3 misses, which reports them
/// rather than guessing at an expansion §15 leaves to OPEN-9.</para>
/// </remarks>
internal static class CultureSnapshot
{
    /// <summary>LCID <c>0x0409</c> — en-US (§15 rule 4).</summary>
    internal const int EnUsLocaleId = 0x0409;

    /// <summary>Looks an LCID up in the snapshot.</summary>
    /// <param name="localeId">The LCID as written in the modifier, high bits included.</param>
    /// <param name="culture">The section culture.</param>
    /// <returns>Whether the snapshot covers the LCID.</returns>
    internal static bool TryResolve(int localeId, out CultureSpec culture)
    {
        if (localeId == EnUsLocaleId)
        {
            culture = CultureSpec.EnUs;
            return true;
        }

        culture = CultureSpec.EnUs;
        return false;
    }
}
