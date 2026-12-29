namespace Rendlio.NumberFormats;

/// <summary>
/// One machine's regional settings, carried as a <b>value</b> — the input FS-02 §16.3's thirteen
/// machine-composed built-in <c>numFmtId</c>s need in order to be composed rather than pinned.
/// </summary>
/// <remarks>
/// <para><b>Why a value and not a reading.</b> FS-00 §3 R4 forbids engine code a machine to read, so
/// <see cref="BuiltInFormatCodes"/> pins one string per machine-composed id and reports the choice
/// (W2112). A profile does not lift that rule — it satisfies it: the host resolves the settings
/// once, outside the engine, and hands them in. Two runs with the same profile compose the same
/// codes on every box, which is what a pinned string was protecting and what a
/// <c>CultureInfo</c> lookup inside the engine would have destroyed.</para>
/// <para><b>A profile is not a culture.</b> <see cref="CultureSpec"/> answers what a
/// <c>mmmm</c> token prints and where the decimal point goes; a profile answers what the
/// <em>format code itself</em> is on the machine that authored the workbook. Excel composes those
/// from settings a locale tag does not determine — the operator's box is <c>en-US</c> with a short
/// date of <c>M-d-yy</c> (the unpublished oracle-probe record FS-01-open-4-10 §1.1 records the same
/// shape: an <c>en-US</c> machine whose short date is <c>dd/MM/yyyy</c>), which is exactly why
/// <c>--culture</c> cannot reach this and a second input is needed.</para>
/// <para><b>Which fields compose today, and which are recorded.</b>
/// <see cref="BuiltInFormatCodes.Compose"/> reads <see cref="CurrencySymbol"/>,
/// <see cref="ShortDate"/>, <see cref="ShortTime"/>, <see cref="LongTime"/> and
/// <see cref="TimeSeparator"/> — the settings the probe put on a lever and watched move. The rest
/// are carried because a profile is a record of a machine and a partial record is one nobody can
/// re-take a reading against: <see cref="ListSeparator"/>, <see cref="DateSeparator"/>,
/// <see cref="FirstDayOfWeek"/>, the two currency patterns and the two designators reach no composed
/// id under FS-02 §16.3's measurement, and the OPEN rows that would give them one name them by
/// field. <see cref="LongDate"/> and <see cref="LongTime"/> are also what <c>[$-F800]</c> and
/// <c>[$-F400]</c> print (FS-02 §15 rule 2).</para>
/// <para><b>Patterns are effective, not templated.</b> <see cref="ShortDate"/> and the two time
/// patterns carry the separators they display with — <c>M-d-yy</c>, not <c>M/d/yy</c> with a
/// separate substitution step. Windows stores the pattern and the separator apart and substitutes
/// <c>/</c> at display time; a profile records what the machine <em>shows</em>, so a reader of one
/// never has to know which of the two spellings it is looking at.</para>
/// </remarks>
/// <param name="Name">
/// The profile's identity, and what FS-10 §7.1's <c>regionalProfile</c> key is built from. A preset
/// carries its file stem (<c>de-CH</c>, <c>en-US-dash</c>); a host-derived profile carries
/// <c>windows-default:&lt;culture&gt;</c>; a profile read from a file carries the <c>name</c> the
/// file declares.
/// </param>
/// <param name="Culture">
/// The BCP-47 tag the profile implies for <c>--culture</c> when the command line gives none
/// (FS-10 §2). A tag <see cref="EngineCultures"/> has no row for is refused by the host rather than
/// approximated.
/// </param>
/// <param name="Lcid">The Windows LCID of <paramref name="Culture"/>, as the machine reports it.</param>
/// <param name="ShortDate">
/// The effective short-date pattern in Windows/.NET spelling (<c>M/d/yyyy</c>, <c>dd.MM.yyyy</c>).
/// Built-in id 14 is composed from this verbatim, and id 22 from it and
/// <paramref name="ShortTime"/>.
/// </param>
/// <param name="LongDate">The effective long-date pattern — what <c>[$-F800]</c> prints. Composes no id.</param>
/// <param name="ShortTime">The effective short-time pattern. Built-in id 20 is composed from it.</param>
/// <param name="LongTime">The effective long-time pattern. Built-in id 21 is composed from it.</param>
/// <param name="DateSeparator">The machine's date separator. Recorded; composes no id (see remarks).</param>
/// <param name="TimeSeparator">
/// The machine's time separator — the separator ids 20 and 21 are composed with.
/// </param>
/// <param name="ListSeparator">The machine's list separator. Recorded; composes no id.</param>
/// <param name="DecimalSeparator">The machine's decimal separator. Recorded; <see cref="CultureSpec"/> is what the engine formats through.</param>
/// <param name="GroupSeparator">The machine's digit-group separator. Recorded, as above.</param>
/// <param name="CurrencySymbol">
/// The machine's currency symbol — what ids 5–8, 42 and 44 are composed with, in place of the
/// <c>$</c> FS-02 §16 pins.
/// </param>
/// <param name="CurrencyPositivePattern">.NET's positive-currency pattern index. Recorded; composes no id.</param>
/// <param name="CurrencyNegativePattern">.NET's negative-currency pattern index. Recorded; composes no id.</param>
/// <param name="Am">The machine's AM designator. Recorded; composes no id.</param>
/// <param name="Pm">The machine's PM designator. Recorded; composes no id.</param>
/// <param name="FirstDayOfWeek">The machine's first day of the week, Sunday = 0. Recorded; composes no id.</param>
public sealed record RegionalProfile(
    string Name,
    string Culture,
    int Lcid,
    string ShortDate,
    string LongDate,
    string ShortTime,
    string LongTime,
    string DateSeparator,
    string TimeSeparator,
    string ListSeparator,
    string DecimalSeparator,
    string GroupSeparator,
    string CurrencySymbol,
    int CurrencyPositivePattern,
    int CurrencyNegativePattern,
    string Am,
    string Pm,
    int FirstDayOfWeek);
