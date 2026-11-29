using System.Text;

namespace Rendlio.NumberFormats;

/// <summary>
/// Composes FS-02 §16.3's machine-composed built-in codes from a <see cref="RegionalProfile"/>, by
/// the rules <c>docs/internal/oracle-probes/FS-01-open-4-10.md</c> §6 measured and only those.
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

        // §6.1: "the short date pattern, a space, then the short time pattern". Pass 1 read
        // `dd/mm/yyyy hh:mm` and pass 2 `yyyy.mm.dd h:mm`, which is exactly this concatenation of
        // the two ids beside it — and it is why id 22 carries a four-digit year under an en-US
        // profile where §16's transcription pins `m/d/yy h:mm`.
        composed[22] = shortDate + " " + shortTime;

        return composed;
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
    /// Verbatim in field order, field width and separators; the one thing that moves is the month
    /// field's case, because Windows spells month <c>M</c> and reserves <c>m</c> for minutes while
    /// Excel spells both <c>m</c> and disambiguates by neighbour (§10.3). Measured both ways:
    /// <c>dd/MM/yyyy</c> → <c>dd/mm/yyyy</c> and <c>yyyy.MM.dd</c> → <c>yyyy.mm.dd</c>.
    /// A field this method has no measured translation for is <b>refused</b> rather than dropped or
    /// guessed at — the caller turns that into a usage error naming the character.
    /// </remarks>
    private static string DateCode(string pattern, string field)
    {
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

        var code = new StringBuilder();
        code.Append('h', run).Append(profile.TimeSeparator).Append("mm");
        if (seconds)
        {
            code.Append(profile.TimeSeparator).Append("ss");
        }

        return code.ToString();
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
