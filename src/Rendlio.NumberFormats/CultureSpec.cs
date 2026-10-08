namespace Rendlio.NumberFormats;

/// <summary>
/// The culture data the format engine needs, snapshotted (FS-02 §1). The engine never reads
/// OS/ICU culture data at run time: determinism is a product feature (FS-00 §3 R4), and an
/// engine that consulted <c>CultureInfo</c> would render the same workbook differently on a
/// different host or a different ICU version.
/// </summary>
/// <remarks>
/// <para>The engine culture comes from the CLI's <c>--culture</c> (default <c>en-US</c>); a
/// section's <c>[$…-LCID]</c> modifier can override it for that section (§15).</para>
/// <para><b>One row of the snapshot ships today.</b> <see cref="EnUs"/> is the hard-coded en-US
/// instance. §15 rule 4's full 26-LCID snapshot — and the build-time generator that produces it
/// from .NET 10 into an embedded resource — is the §15 culture child's. Until it lands, every
/// other LCID takes §15 rule 3's documented path: the engine culture, with
/// <see cref="NumberFormatWarnings.UnknownLocaleId"/>.</para>
/// </remarks>
/// <param name="Bcp47">The BCP-47 tag, e.g. <c>en-US</c>. Part of the compile cache key (§5).</param>
/// <param name="DecimalSep">The decimal separator a <c>.</c> token emits (§4).</param>
/// <param name="GroupSep">The group separator grouping inserts (§7 step 7).</param>
/// <param name="GroupSizes">
/// Group sizes counted from the right, e.g. <c>[3]</c> for en-US and <c>[3,2]</c> for hi-IN. The
/// last entry repeats, as it does in <c>NumberFormatInfo</c>.
/// </param>
/// <param name="MonthNames">The twelve full month names, January first (<c>mmmm</c>).</param>
/// <param name="MonthAbbr">The twelve abbreviated month names, January first (<c>mmm</c>).</param>
/// <param name="DayNames">The seven full day names, Sunday first (<c>dddd</c>).</param>
/// <param name="DayAbbr">The seven abbreviated day names, Sunday first (<c>ddd</c>).</param>
/// <param name="AmDesignator">The AM designator (§10.4).</param>
/// <param name="PmDesignator">The PM designator (§10.4).</param>
public sealed record CultureSpec(
    string Bcp47,
    string DecimalSep,
    string GroupSep,
    int[] GroupSizes,
    string[] MonthNames,
    string[] MonthAbbr,
    string[] DayNames,
    string[] DayAbbr,
    string AmDesignator,
    string PmDesignator)
{
    /// <summary>
    /// The engine's default culture: <c>en-US</c>, LCID <c>0409</c> (§1, §15 rule 4).
    /// </summary>
    /// <remarks>
    /// <para>Hard-coded rather than read from <c>CultureInfo.GetCultureInfo("en-US")</c>: the whole
    /// point of the snapshot is that the values do not come from the host. Sunday-first day order
    /// and January-first month order match the <c>ddd</c>/<c>mmm</c> indexing §10 uses.</para>
    /// <para><b>Do not mutate the arrays this instance holds.</b> It is one shared instance for the
    /// whole process, so writing through <see cref="MonthNames"/>, <see cref="DayNames"/>,
    /// <see cref="GroupSizes"/> or their siblings would move the engine culture underneath every
    /// render in flight — in the one module whose premise is that culture data cannot move. The
    /// member types are arrays because FS-02 §1 declares them that way and this surface is a
    /// published contract; defensive copies are not an option either, because a record compares
    /// array members by reference and per-call copies would make two instances of the same culture
    /// unequal. A caller needing a variant constructs its own <see cref="CultureSpec"/>.</para>
    /// </remarks>
    public static CultureSpec EnUs { get; } = new(
        Bcp47: "en-US",
        DecimalSep: ".",
        GroupSep: ",",
        GroupSizes: [3],
        MonthNames:
        [
            "January", "February", "March", "April", "May", "June",
            "July", "August", "September", "October", "November", "December",
        ],
        MonthAbbr: ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"],
        DayNames: ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"],
        DayAbbr: ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"],
        AmDesignator: "AM",
        PmDesignator: "PM");
}
