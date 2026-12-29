using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// Composes FS-02 §16.3's machine-composed built-in codes from a <see cref="RegionalProfile"/>, by
/// the rules the unpublished oracle-probe record FS-01-open-4-10 §6 measured and only those.
/// </summary>
/// <remarks>
/// <para><b>Every rule here reproduces both passes of the probe's lever.</b> §6's table is two
/// readings of 24 ids — pass 1 on a machine whose settings §1.1 records
/// (<c>sShortDate dd/MM/yyyy</c>, <c>sShortTime HH:mm</c>, <c>sTimeFormat HH:mm:ss</c>,
/// <c>sCurrency $</c>) and pass 2 under distinctive probe values
/// (<c>yyyy.MM.dd</c>, <c>h.mm tt</c>, <c>h.mm.ss tt</c>, <c>ZZZ</c>). A composition rule that did
/// not produce §6's pass-1 and pass-2 columns from §1.1's and §6's inputs would be an invention;
/// <c>RegionalCompositionTests</c> replays both columns.</para>
/// <para><b>Ids 15, 16 and 17 are deliberately absent.</b> Their separator moved with the lever and
/// §6.2 states in as many words that "the function from settings to separator is *not* established
/// by this probe" — pass 1 had a short date separated by <c>/</c> and those three used <c>-</c>.
/// Composing them would be guessing where the record says it does not know, so a profile leaves
/// FS-02 §16's pin standing for them and the pin is reported as one (W2112). That gap is FS-02
/// <b>OPEN-27</b>.</para>
/// </remarks>
internal static class RegionalComposer
{
    /// <summary>
    /// The six ids whose code carries the machine's currency symbol, per §6.1's first row.
    /// </summary>
    private static readonly int[] CurrencyIds = [5, 6, 7, 8, 42, 44];

    /// <summary>
    /// The <c>$</c> FS-02 §16 pins for those six, and the only thing the probe's lever replaced.
    /// </summary>
    private const string PinnedCurrencySymbol = "$";

    /// <summary>
    /// Composes the ids a profile can answer. See <see cref="BuiltInFormatCodes.Compose"/>.
    /// </summary>
    internal static Dictionary<int, string> Compose(RegionalProfile profile)
    {
        string currency = CurrencyLiteral(profile.CurrencySymbol);
        var composed = new Dictionary<int, string>();

        foreach (int id in CurrencyIds)
        {
            // Derived from §16's own row rather than re-spelled here: the probe replaced the `$`
            // in situ and moved nothing else, so one substitution over the pinned string is both
            // what was measured and what keeps a later correction to §16 flowing through.
            composed[id] = BuiltInFormatCodes.Pinned[id]
                .Replace(PinnedCurrencySymbol, currency, StringComparison.Ordinal);
        }

        string shortDate = DateCode(profile.ShortDate, nameof(RegionalProfile.ShortDate));
        string shortTime = TimeCode(profile.ShortTime, profile, seconds: false, nameof(RegionalProfile.ShortTime));

        composed[14] = shortDate;
        composed[20] = shortTime;
        composed[21] = TimeCode(profile.LongTime, profile, seconds: true, nameof(RegionalProfile.LongTime));

        // §6.1: "the short date pattern, a space, then the short time pattern".
        composed[22] = shortDate + " " + shortTime;

        return composed;
    }

    /// <summary>The machine's long date as a format code, or null when a field has no spelling.</summary>
    internal static string? SystemLongDate(RegionalProfile profile) =>
        System(profile.LongDate, nameof(RegionalProfile.LongDate), time: false);

    /// <summary>The machine's time as a format code, or null when a field has no spelling.</summary>
    internal static string? SystemTime(RegionalProfile profile) =>
        System(profile.LongTime, nameof(RegionalProfile.LongTime), time: true);

    /// <summary>
    /// A pattern that does not translate leaves the pinned system format standing, which is
    /// reported (W2110), rather than refusing a profile whose other fields are all usable.
    /// </summary>
    private static string? System(string pattern, string field, bool time)
    {
        try
        {
            return DateCode(pattern, field, time);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The currency symbol as a format-code literal: verbatim where FS-02 §4's grammar already
    /// reads it as one, quoted where it does not.
    /// </summary>
    /// <remarks>
    /// <para><b>The test is FS-02 §4's own unquoted-literal set</b>
    /// (<see cref="FormatSectionScanner.UnquotedLiterals"/>), asked of the scanner rather than
    /// restated: a symbol every character of which that set holds needs no quotes, and everything
    /// else does. <c>$</c> is in it, so ids 5–8 under an <c>en-US</c> profile reproduce §16's own
    /// rows character for character — the property that makes that preset falsifiable against the
    /// table. <b>Letters are not in it, and that is not a nicety</b>: §10.3 classifies a section by
    /// the field letters in it, so an unquoted <c>CHF</c> puts an <c>h</c> — an hour field — into a
    /// number section and the whole code is read as a time. That is not hypothetical; it is what
    /// this method did before the rule was anchored to §4, and it printed <c>1.5</c> where the
    /// cell should have read <c>CHF1.50</c>.</para>
    /// <para><b>So the composed string can differ from Excel's object-model spelling, and that is
    /// the right trade.</b> The probe read <c>ZZZ#,##0_);(ZZZ#,##0)</c> off a machine whose
    /// <c>sCurrency</c> was <c>ZZZ</c> (§6, pass 2), where this composes
    /// <c>"ZZZ"#,##0_);("ZZZ"#,##0)</c>. The two print the same glyphs — §4 emits a quoted literal
    /// as exactly its text — and only one of them compiles to a number. Excel's own <em>file</em>
    /// spelling quotes the symbol unconditionally (§16.1's <c>_("$"* #,##0_)</c>), so the quoted
    /// form is a spelling Excel itself writes rather than one invented here.</para>
    /// </remarks>
    private static string CurrencyLiteral(string symbol)
    {
        if (symbol.Contains('"', StringComparison.Ordinal))
        {
            // §4 has no escape for a double quote inside a quoted literal, so a symbol carrying one
            // can be spelled neither way. Refused rather than stripped: a currency symbol that is
            // not the one the machine states is a wrong number on a page.
            throw Refused(
                nameof(RegionalProfile.CurrencySymbol),
                symbol,
                "a double quote, which FS-02 §4 cannot escape inside a literal");
        }

        bool literal = symbol.Length > 0 && symbol.All(static c =>
            FormatSectionScanner.UnquotedLiterals.Contains(c, StringComparison.Ordinal));

        return literal ? symbol : "\"" + symbol + "\"";
    }

    /// <summary>
    /// Translates a Windows/.NET date pattern into an FS-02 §10 date code — id 14's rule, "the
    /// short date pattern, verbatim".
    /// </summary>
    /// <remarks>
    /// Verbatim in field order, field width and separators. A character that a format code gives a
    /// meaning — a <c>*</c>, a <c>_</c>, a digit — is escaped, so that it prints as itself. The one
    /// thing that moves is the month field's case, because Windows spells month <c>M</c> and reserves <c>m</c> for minutes while
    /// Excel spells both <c>m</c> and disambiguates by neighbour (§10.3). Measured both ways:
    /// <c>dd/MM/yyyy</c> → <c>dd/mm/yyyy</c> and <c>yyyy.MM.dd</c> → <c>yyyy.mm.dd</c>.
    /// A field this method has no measured translation for is <b>refused</b> rather than dropped or
    /// guessed at — the caller turns that into a usage error naming the character.
    /// <para><b>Why the year width is checked and the day and month widths are not.</b> A year run
    /// is refused outside <c>yy</c>/<c>yyyy</c> because §10 has those two and nothing else to
    /// translate a <c>yyy</c> into. Day and month runs need no such gate: §4's grammar table
    /// already defines every width including the over-long ones — "runs ≥5 behave as
    /// <c>dddd</c>", "runs ≥6 behave as <c>mmmm</c>" — so a run this copies through is a run the
    /// compiler has a normative answer for, and refusing it would refuse a pattern §4 can render.
    /// Verbatim is the rule; the gate exists only where verbatim has no target.</para>
    /// </remarks>
    private static string DateCode(string pattern, string field, bool time = false)
    {
        // What stands for itself in a machine's pattern and means something in a format code.
        const string meaningful = "_*\"[];@#?%0123456789" + FormatSectionScanner.RefusedLetters;

        var code = new StringBuilder(pattern.Length);

        for (int i = 0; i < pattern.Length;)
        {
            char c = pattern[i];

            switch (c)
            {
                case 'd':
                case 'y':
                    {
                        int run = Run(pattern, i);
                        if (c == 'y' && run is not (2 or 4))
                        {
                            throw Refused(
                                field,
                                pattern,
                                $"a year field of {run} character(s); FS-02 §10 has 'yy' and 'yyyy'");
                        }

                        code.Append(pattern, i, run);
                        i += run;
                        break;
                    }

                case 'M':
                    {
                        int run = Run(pattern, i);
                        code.Append('m', run);
                        i += run;
                        break;
                    }

                case 'H' or 'h' or 'm' or 's' when time:
                    {
                        int run = Run(pattern, i);
                        code.Append(char.ToLowerInvariant(c), run);
                        i += run;
                        break;
                    }

                case 't' when time:
                    code.Append("AM/PM");
                    i += Run(pattern, i);
                    break;

                case '\'':
                    {
                        int end = pattern.IndexOf('\'', i + 1);
                        if (end < 0)
                        {
                            throw Refused(field, pattern, "an unterminated quoted literal");
                        }

                        // .NET quotes a literal with apostrophes and FS-02 §4 with double quotes; the
                        // text between them is the same text. A quote inside the text cannot be
                        // re-quoted, so it is refused rather than silently dropped.
                        string text = pattern[(i + 1)..end];
                        if (text.Contains('"', StringComparison.Ordinal))
                        {
                            throw Refused(field, pattern, "a quoted literal containing a double quote");
                        }

                        code.Append('"').Append(text).Append('"');
                        i = end + 1;
                        break;
                    }

                case '\\':
                    {
                        if (i + 1 >= pattern.Length)
                        {
                            throw Refused(field, pattern, "a trailing escape");
                        }

                        // Both grammars escape the next character with a backslash.
                        code.Append('\\').Append(pattern[i + 1]);
                        i += 2;
                        break;
                    }

                default:
                    {
                        if (char.IsAsciiLetter(c))
                        {
                            throw Refused(
                                field,
                                pattern,
                                $"the field '{c}', which FS-02 §16.3's measurement does not translate");
                        }

                        if (meaningful.Contains(c, StringComparison.Ordinal))
                        {
                            code.Append('\\');
                        }

                        code.Append(c);
                        i++;
                        break;
                    }
            }
        }

        return code.ToString();
    }

    /// <summary>
    /// Composes id 20 or id 21 from a time pattern — the hour field's width, the profile's time
    /// separator, and the minute (and second) fields.
    /// </summary>
    /// <remarks>
    /// <para><b>What the probe established, and what it did not.</b> Four readings agree with this
    /// rule and nothing contradicts it: <c>HH:mm</c> → <c>hh:mm</c> and <c>h.mm tt</c> →
    /// <c>h:mm</c> for id 20, <c>HH:mm:ss</c> → <c>hh:mm:ss</c> and <c>h.mm.ss tt</c> →
    /// <c>h:mm:ss</c> for id 21. So the hour width follows the pattern, the designator is dropped,
    /// and the separator does <b>not</b> follow the pattern — pass 2's patterns separate with
    /// <c>.</c> and both ids came back separated with <c>:</c>.</para>
    /// <para>Where the separator <em>does</em> come from is the residual. The probe varied
    /// <c>sShortTime</c> and <c>sTimeFormat</c> and never varied <c>sTime</c>, the machine's time
    /// separator, which sat at <c>:</c> for all three passes — so "the separator is
    /// <c>sTime</c>" and "the separator is fixed at <c>:</c>" are both consistent with every
    /// reading. This composes from <see cref="RegionalProfile.TimeSeparator"/>, which is the
    /// hypothesis a profile can express and a fixed colon is the one it cannot; FS-02
    /// <b>OPEN-27</b> carries the discovery task that separates them, and every preset in the tree
    /// carries <c>:</c> anyway, so no shipped preset turns on the answer.</para>
    /// <para><b>The minute and second widths are checked, not assumed.</b> All four readings used
    /// <c>mm</c> and <c>ss</c>, so 2 is the only width §6 measured for either — and emitting
    /// <c>mm</c> for a pattern that said <c>m</c> would be composing a machine's time from a width
    /// that machine did not state. An absent or differently-wide field is refused exactly as an
    /// unmeasured hour width is, which is the same answer §16.4 gives everywhere it has no
    /// measurement: a usage error naming the field, not a guess. Every shipped preset and every
    /// <c>windows-default:</c> pattern in the tree is <c>mm</c>/<c>ss</c>, so nothing shipped
    /// reaches these arms.</para>
    /// </remarks>
    private static string TimeCode(string pattern, RegionalProfile profile, bool seconds, string field)
    {
        int hour = pattern.IndexOfAny(['h', 'H']);
        if (hour < 0)
        {
            throw Refused(field, pattern, "no hour field");
        }

        int run = Run(pattern, hour);
        if (run is not (1 or 2))
        {
            throw Refused(field, pattern, $"an hour field of {run} characters; §6 measured 1 and 2");
        }

        // Every field is checked before any of the code is built, so a refusal cannot depend on how
        // far the builder happened to get, and the composed half below stays the straight-line
        // statement of the rule that it was.
        int minute = MeasuredTwo(pattern, hour + run, 'm', "minute", field);
        if (seconds)
        {
            MeasuredTwo(pattern, minute, 's', "second", field);
        }

        var code = new StringBuilder();
        code.Append('h', run).Append(profile.TimeSeparator).Append("mm");
        if (seconds)
        {
            code.Append(profile.TimeSeparator).Append("ss");
        }

        return code.ToString();
    }

    /// <summary>
    /// Checks that the next <paramref name="letter"/> field after <paramref name="from"/> is the
    /// two-character one §6 measured, and returns the index just past it.
    /// </summary>
    /// <param name="pattern">The profile's time pattern.</param>
    /// <param name="from">Where to start looking — just past the field already consumed.</param>
    /// <param name="letter">The field character: <c>m</c> for minutes, <c>s</c> for seconds.</param>
    /// <param name="name">The field's name, for the refusal message.</param>
    /// <param name="field">The <see cref="RegionalProfile"/> field being translated.</param>
    /// <returns>The index just past the run, so the next field is searched for after it.</returns>
    private static int MeasuredTwo(string pattern, int from, char letter, string name, string field)
    {
        int at = pattern.IndexOf(letter, from);
        if (at < 0)
        {
            throw Refused(field, pattern, $"no {name} field");
        }

        int run = Run(pattern, at);
        if (run != 2)
        {
            throw Refused(field, pattern, $"a {name} field of {run} character(s); §6 measured 2");
        }

        return at + run;
    }

    private static int Run(string pattern, int start)
    {
        int end = start;
        while (end < pattern.Length && pattern[end] == pattern[start])
        {
            end++;
        }

        return end - start;
    }

    // The offending value is the profile as a whole, which is BuiltInFormatCodes.Compose's own
    // `profile` parameter and not one of this method's — so the message names the field rather than
    // the constructor's paramName slot naming a parameter that is not here (CA2208).
    private static ArgumentException Refused(string field, string pattern, string why) =>
        new($"Regional profile field '{field}' ('{pattern}') carries {why}.");
}
