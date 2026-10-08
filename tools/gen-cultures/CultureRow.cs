namespace Rendlio.Tools.GenCultures;

/// <summary>
/// One snapshotted culture: the ten <c>CultureSpec</c> fields FS-02 §1 declares, plus the LCID
/// §15.4 keys them by. Deliberately the same shape as the engine's record so the generator is a
/// transcription rather than a translation — a field this type does not carry is a field the
/// engine cannot have.
/// </summary>
/// <param name="LocaleId">The LCID from FS-02 §15.4.</param>
/// <param name="Bcp47">The BCP-47 tag.</param>
/// <param name="DecimalSep">The decimal separator (§4).</param>
/// <param name="GroupSep">The group separator (§7 step 7).</param>
/// <param name="GroupSizes">Group sizes counted from the right; the last entry repeats.</param>
/// <param name="MonthNames">The twelve full Gregorian month names, January first.</param>
/// <param name="MonthAbbr">The twelve abbreviated Gregorian month names, January first.</param>
/// <param name="DayNames">The seven full day names, Sunday first.</param>
/// <param name="DayAbbr">The seven abbreviated day names, Sunday first.</param>
/// <param name="AmDesignator">The AM designator (§10.4).</param>
/// <param name="PmDesignator">The PM designator (§10.4).</param>
internal sealed record CultureRow(
    int LocaleId,
    string Bcp47,
    string DecimalSep,
    string GroupSep,
    IReadOnlyList<int> GroupSizes,
    IReadOnlyList<string> MonthNames,
    IReadOnlyList<string> MonthAbbr,
    IReadOnlyList<string> DayNames,
    IReadOnlyList<string> DayAbbr,
    string AmDesignator,
    string PmDesignator);
